// Sinh C# nhận cho client Unity: mọi message server → client, đúng tên trên dây (TenTides.Core.Protocol).
// Nguồn: kiểu TS trong packages/protocol (đọc bằng compiler API của TypeScript 6, cài riêng như scripts/unity/schema.sh)
// và các chỗ server gửi trong apps/server/src (quét AST: send/broadcast với Messages.X, VoiceMessages.X, SurvivalMessages.X).
// Ra apps/unity/Assets/Scripts/Core/Protocol/ServerMessages.g.cs. Chạy: pnpm messages:unity:server (không ghi giờ: chạy lại ra đúng file này).
//
// Quy tắc kiểu (msgpack của GameDevWare đọc field public theo đúng tên; số nguyên bị làm tròn im lặng, null vào kiểu
// giá trị không optional thì ném lỗi):
//  - number → double; int/long chỉ khi INT_FIELDS ghi rõ lý do (server đảm bảo nguyên) hoặc literal nguyên (vd. `1`).
//  - optional hoặc `| null` → kiểu giá trị thành T?, kiểu tham chiếu để null.
//  - union chuỗi/số literal → string (hoặc số) + lớp hằng `<Field>Values`; union của object → một lớp phẳng có field `kind`.
//  - object lồng → lớp lồng; mảng → T[]; tuple số → double[]; Record → Dictionary<string, T>.
import fs from "node:fs";
import path from "node:path";
import { createRequire } from "node:module";
import { execFileSync } from "node:child_process";
import { fileURLToPath, pathToFileURL } from "node:url";
import type * as TS from "typescript";
import * as P from "../../packages/protocol/src/index.ts";

export const repoRoot = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "../..");
const protoIndex = path.join(repoRoot, "packages/protocol/src/index.ts");
const serverSrc = path.join(repoRoot, "apps/server/src");
const outFile = path.join(repoRoot, "apps/unity/Assets/Scripts/Core/Protocol/ServerMessages.g.cs");
const existingGen = path.join(repoRoot, "apps/unity/Assets/Scripts/Core/Protocol/Messages.g.cs");

// Tên payload TS có sẵn trong packages/protocol (kiểu có tên). Mỗi message server gửi phải có trong một trong hai bảng.
const NAMED: Record<string, string> = {
  "Messages.wound": "WoundMessage",
  "Messages.bag": "BagMessage",
  "Messages.correct": "CorrectMessage",
  "Messages.fx": "FxMessage",
  "Messages.chat": "ChatBroadcast",
  "SurvivalMessages.volcano": "VolcanoMessage",
  "Messages.knock": "KnockMessage",
  "Messages.encounter": "EncounterMessage",
  "Messages.private": "PrivateMessage",
  "Messages.rejected": "RejectedMessage",
  "VoiceMessages.signal": "VoiceSignalRelay",
  "VoiceMessages.talk": "VoiceTalkBroadcast",
  "Messages.shot": "ShotMessage",
  "Messages.hit": "HitMessage",
  "Messages.hurt": "HurtMessage",
  "Messages.boom": "BoomMessage",
  "Messages.vehicleFx": "VehicleFxMessage",
  "Messages.collapse": "CollapseMessage",
  "Messages.navalFx": "NavalFxMessage",
  "Messages.ping": "PingBroadcast",
  "Messages.radio": "RadioBroadcast",
  "Messages.xp": "XpMessage",
  "Messages.matchSummary": "MatchSummaryMessage",
  "Messages.mortarFx": "MortarFxMessage",
  "Messages.airFx": "AirFxMessage",
  "Messages.points": "PointsMessage",
  "Messages.spawnOptions": "SpawnOptionsMessage",
  "Messages.streakFx": "StreakFxMessage",
};

// Payload là object literal ở chỗ gửi, không có kiểu tên: lấy kiểu suy ra từ mã server (tên <Type>Payload).
const INLINE = new Set(["Messages.starred", "Messages.flag", "Messages.rtt", "Messages.myMines", "Messages.mineClick"]);

// Số nguyên có chứng cứ từ mã server (Class.field → kiểu C#). Số khác để double: Convert.ToInt32 làm tròn im lặng
// số thực và ném lỗi với NaN, nên `Math.round(...)` (HitMessage.amount, HurtMessage.amount) vẫn để double.
const INT_FIELDS: Record<string, "int" | "long"> = {
  "WoundMessage.n": "int", // sát thương sau giáp 0–255
  "StarredPayload.count": "int", // IslandRoom.ts: số khoảnh khắc = filter(...).length
  "HitMessage.crew": "int", // battle/vehicles.ts: crew.length
  "RttPayload.t": "long", // BattleRoom.ts: Date.now() (ms từ 1970, quá int32)
};

const GROUP_OBJECTS = { Messages: P.Messages, VoiceMessages: P.VoiceMessages, SurvivalMessages: P.SurvivalMessages } as const;
type Group = keyof typeof GROUP_OBJECTS;

// ---------------------------------------------------------------- mô hình C#

export type FieldKind = "string" | "number" | "int" | "boolean" | "enum" | "object" | "array" | "dictionary";

export interface CsEnum {
  name: string; // tên lớp hằng, vd. KindValues
  base: "string" | "int" | "long" | "double";
  values: (string | number)[];
  field: string; // field dùng nó (để ghi chú)
}

export interface CsVariants {
  field: string; // field discriminant (kind)
  values: string[];
  members: Record<string, string[]>; // giá trị → tên field của biến thể đó (không gồm discriminant)
}

export interface CsClass {
  name: string;
  path: string; // đường dẫn lồng từ namespace, vd. PrivateMessage.Goal
  doc: string;
  fields: CsField[];
  nested: CsClass[];
  enums: CsEnum[];
  variants?: CsVariants;
  key?: string; // tên kiểu TS (để dùng lại lớp lồng khi cùng kiểu)
}

export type CsType =
  | { k: "string" }
  | { k: "double" }
  | { k: "int"; cs: "int" | "long" }
  | { k: "bool" }
  | { k: "enum"; base: "string" | "int" | "long" | "double"; cls: CsEnum }
  | { k: "obj"; cls: CsClass }
  | { k: "arr"; item: CsType; len?: number } // len: số phần tử của tuple (không ghi vào C#, dùng để dựng mẫu)
  | { k: "dict"; value: CsType };

export interface CsField {
  name: string;
  csName: string;
  doc: string;
  optional: boolean;
  nullable: boolean;
  type: CsType;
}

export interface MessageModel {
  wire: string; // "correct"
  constName: string; // "Correct"
  group: Group;
  key: string; // "Messages.correct"
  root: "object" | "array";
  cls: CsClass; // lớp payload (với root array: lớp của phần tử)
  sites: string[]; // "IslandRoom.ts:180" (đường dẫn tương đối apps/server/src)
  inline: boolean;
}

export interface ServerModel {
  messages: MessageModel[];
  classes: CsClass[];
}

// ---------------------------------------------------------------- tiện ích chung

const CS_KEYWORDS = new Set(("abstract as base bool break byte case catch char checked class const continue decimal default delegate do double else enum event explicit extern false finally fixed float for foreach goto if implicit in int interface internal is lock long namespace new null object operator out override params private protected public readonly ref return sbyte sealed short sizeof stackalloc static string struct switch this throw true try typeof uint ulong unchecked unsafe ushort using virtual void volatile while").split(" "));
const csIdent = (n: string) => (CS_KEYWORDS.has(n) ? `@${n}` : n);
const pascal = (s: string) => s.charAt(0).toUpperCase() + s.slice(1);
const xml = (s: string) => s.replace(/&/g, "&amp;").replace(/</g, "&lt;").replace(/>/g, "&gt;");
const INT32_MIN = -2147483648, INT32_MAX = 2147483647;

/** Tên hằng C# cho một giá trị enum (không đụng `All`). */
function enumIds(values: (string | number)[]): string[] {
  const used = new Set<string>(["All"]);
  return values.map((v) => {
    const raw = typeof v === "number" ? String(v).replace("-", "Minus").replace(".", "Dot") : v;
    let base = raw.split(/[^A-Za-z0-9]+/).filter(Boolean).map((w) => pascal(w)).join("");
    if (base === "") base = "Empty";
    if (/^[0-9]/.test(base)) base = `V${base}`;
    let id = base;
    for (let i = 2; used.has(id); i++) id = `${base}${i}`;
    used.add(id);
    return id;
  });
}

function uniqueName(taken: string[], base: string): string {
  let name = base;
  for (let i = 2; taken.includes(name); i++) name = `${base}${i}`;
  return name;
}

// ---------------------------------------------------------------- đọc kiểu TS (compiler API)

let ts: typeof TS;

/** TS 6 có compiler API; cài một lần vào node_modules/.cache như scripts/unity/schema.sh (cùng thư mục, cùng gói). */
function loadTs(): typeof TS {
  const schemaVer = JSON.parse(fs.readFileSync(path.join(repoRoot, "packages/protocol/node_modules/@colyseus/schema/package.json"), "utf8")).version as string;
  const tool = path.join(repoRoot, "node_modules/.cache", `schema-codegen-${schemaVer}`);
  if (!fs.existsSync(path.join(tool, "node_modules/typescript/package.json"))) {
    fs.mkdirSync(tool, { recursive: true });
    execFileSync("npm", ["install", "--silent", "--no-save", "--prefix", tool, `@colyseus/schema@${schemaVer}`, "typescript@6"], { stdio: "inherit" });
  }
  return createRequire(path.join(tool, "package.json"))("typescript") as typeof TS;
}

function serverFiles(dir: string): string[] {
  return fs.readdirSync(dir, { withFileTypes: true }).flatMap((e) => {
    const p = path.join(dir, e.name);
    if (e.isDirectory()) return serverFiles(p);
    return e.name.endsWith(".ts") && !e.name.endsWith(".test.ts") && !e.name.endsWith(".d.ts") ? [p] : [];
  });
}

interface Site {
  key: string; // "Messages.correct"
  file: string; // "battle/BattleRoom.ts"
  line: number;
  payload: TS.Expression;
  sf: TS.SourceFile;
}

/** Quét AST: mọi lời gọi .send(...) / .broadcast(...) có tham số `Messages.X` (hoặc VoiceMessages/SurvivalMessages). */
function findSites(program: TS.Program): Site[] {
  const out: Site[] = [];
  for (const sf of program.getSourceFiles()) {
    if (!sf.fileName.startsWith(serverSrc + path.sep)) continue;
    const visit = (node: TS.Node): void => {
      if (ts.isCallExpression(node) && ts.isPropertyAccessExpression(node.expression) && ["send", "broadcast"].includes(node.expression.name.text)) {
        const args = node.arguments;
        for (let i = 0; i < args.length - 1; i++) {
          const a = args[i]!;
          if (ts.isPropertyAccessExpression(a) && ts.isIdentifier(a.expression) && a.expression.text in GROUP_OBJECTS) {
            const line = sf.getLineAndCharacterOfPosition(node.getStart(sf)).line + 1;
            out.push({ key: `${a.expression.text}.${a.name.text}`, file: path.relative(serverSrc, sf.fileName).split(path.sep).join("/"), line, payload: args[i + 1]!, sf });
            break;
          }
        }
      }
      ts.forEachChild(node, visit);
    };
    visit(sf);
  }
  return out;
}

const docOf = (sym: TS.Symbol | undefined, checker: TS.TypeChecker): string =>
  sym ? ts.displayPartsToString(sym.getDocumentationComment(checker)).trim().replace(/\s+/g, " ") : "";

/** Tên kiểu có tên (alias hoặc interface), bỏ tên ẩn của object literal. */
function namedOf(t: TS.Type): string | undefined {
  const n = t.aliasSymbol?.getName() ?? t.getSymbol()?.getName();
  return n && !n.startsWith("__") ? n : undefined;
}

/** Một field đang gộp: các kiểu của nó qua mọi thành viên của union, và có thiếu ở thành viên nào không. */
interface Acc {
  parts: TS.Type[];
  optional: boolean;
  nullable: boolean;
  count: number;
  doc: string;
}

/** Bộ chuyển kiểu TS → mô hình C#. Mỗi lớp lồng được tạo trong đúng lớp chứa field (tên C# nằm trong phạm vi). */
class Builder {
  constructor(private readonly checker: TS.TypeChecker) {}

  /** Điền field cho `cls` từ một hoặc nhiều kiểu object (nhiều kiểu = union, gộp thành một lớp phẳng có `kind`). */
  fill(cls: CsClass, types: TS.Type[], where: string): void {
    const variant = types.length > 1 ? this.discriminant(types, where) : undefined;
    if (variant) cls.variants = { field: variant.field, values: variant.values, members: {} };
    const acc = new Map<string, Acc>();
    for (const [i, t] of types.entries()) {
      const props = this.checker.getPropertiesOfType(t);
      for (const prop of props) {
        let a = acc.get(prop.name);
        if (!a) acc.set(prop.name, (a = { parts: [], optional: false, nullable: false, count: 0, doc: docOf(prop, this.checker) }));
        const sp = this.split(this.checker.getTypeOfSymbol(prop));
        for (const p of sp.parts) if (!a.parts.includes(p)) a.parts.push(p);
        a.optional ||= sp.optional || !!(prop.flags & ts.SymbolFlags.Optional);
        a.nullable ||= sp.nullable;
        a.count++;
      }
      if (variant) cls.variants!.members[variant.values[i]!] = props.map((p) => p.name).filter((n) => n !== variant.field);
    }
    for (const [name, a] of acc) {
      const f = this.makeField(cls, name, a.parts, `${where}.${name}`, `${cls.name}.${name}`);
      f.optional = a.optional || a.count < types.length; // thiếu ở một biến thể thì cũng là optional
      f.nullable = a.nullable;
      f.doc = a.doc;
      cls.fields.push(f);
    }
  }

  /** Discriminant: prop mà mỗi kiểu mang một literal chuỗi khác nhau (vd. kind). */
  private discriminant(types: TS.Type[], where: string): { field: string; values: string[] } {
    for (const name of this.checker.getPropertiesOfType(types[0]!).map((p) => p.name)) {
      const values: string[] = [];
      for (const t of types) {
        const p = this.checker.getPropertyOfType(t, name);
        const pt = p && this.checker.getTypeOfSymbol(p);
        if (!pt || !(pt.flags & ts.TypeFlags.StringLiteral)) break;
        values.push((pt as TS.StringLiteralType).value);
      }
      if (values.length === types.length && new Set(values).size === values.length) return { field: name, values };
    }
    throw new Error(`${where}: union object không có discriminant chuỗi`);
  }

  /** Tách undefined (optional) và null (nullable) khỏi một kiểu union. */
  split(t: TS.Type): { parts: TS.Type[]; optional: boolean; nullable: boolean } {
    const all = t.isUnion() ? t.types : [t];
    const parts = all.filter((x) => !(x.flags & (ts.TypeFlags.Undefined | ts.TypeFlags.Null)));
    return { parts, optional: all.some((x) => x.flags & ts.TypeFlags.Undefined), nullable: all.some((x) => x.flags & ts.TypeFlags.Null) };
  }

  private makeField(owner: CsClass, name: string, parts: TS.Type[], where: string, intKey: string): CsField {
    return { name, csName: csIdent(name), doc: "", optional: false, nullable: false, type: this.conv(parts, owner, pascal(name), where, intKey) };
  }

  /** Đổi các phần (đã bỏ null/undefined) của một kiểu thành kiểu C#. `suggest` là tên gợi ý cho lớp/enum lồng. */
  conv(parts: TS.Type[], owner: CsClass, suggest: string, where: string, intKey = ""): CsType {
    const ck = this.checker;
    if (parts.length === 0) throw new Error(`${where}: kiểu rỗng`);
    if (parts.length > 1) {
      if (parts.every((t) => t.flags & ts.TypeFlags.BooleanLiteral)) return { k: "bool" };
      if (parts.every((t) => t.flags & ts.TypeFlags.StringLiteral)) return this.enumOf(owner, suggest, parts.map((t) => (t as TS.StringLiteralType).value), "string", where);
      if (parts.every((t) => t.flags & ts.TypeFlags.NumberLiteral)) {
        const vals = parts.map((t) => (t as TS.NumberLiteralType).value);
        const base = vals.every(Number.isInteger) ? (vals.every((v) => v >= INT32_MIN && v <= INT32_MAX) ? "int" : "long") : "double";
        return this.enumOf(owner, suggest, vals, base, where);
      }
      if (parts.every((t) => t.flags & (ts.TypeFlags.Object | ts.TypeFlags.Intersection))) {
        const cls = this.newClass(owner, suggest, parts[0]!, true);
        this.fill(cls, parts, where);
        return { k: "obj", cls };
      }
      throw new Error(`${where}: union kiểu này chưa hỗ trợ`);
    }
    const t = parts[0]!;
    if (t.flags & ts.TypeFlags.Any) throw new Error(`${where}: any (không giải được kiểu, kiểm tra import)`);
    if (t.flags & (ts.TypeFlags.Boolean | ts.TypeFlags.BooleanLiteral)) return { k: "bool" };
    if (t.flags & (ts.TypeFlags.String | ts.TypeFlags.StringLiteral)) return { k: "string" };
    if (t.flags & (ts.TypeFlags.Number | ts.TypeFlags.NumberLiteral)) {
      if (INT_FIELDS[intKey]) return { k: "int", cs: INT_FIELDS[intKey]! };
      if (t.flags & ts.TypeFlags.NumberLiteral) {
        const v = (t as TS.NumberLiteralType).value;
        if (Number.isInteger(v)) return { k: "int", cs: v >= INT32_MIN && v <= INT32_MAX ? "int" : "long" }; // literal nguyên: chắc chắn nguyên
      }
      return { k: "double" };
    }
    if (t.flags & ts.TypeFlags.Object) {
      if (ck.isTupleType(t)) {
        const elems = ck.getTypeArguments(t as TS.TypeReference);
        if (!elems.every((e) => e.flags & ts.TypeFlags.Number)) throw new Error(`${where}: tuple chỉ gồm số`);
        return { k: "arr", item: { k: "double" }, len: elems.length };
      }
      if (ck.isArrayType(t)) {
        const elem = this.split(ck.getTypeArguments(t as TS.TypeReference)[0]!);
        return { k: "arr", item: this.conv(elem.parts, owner, `${suggest}Item`, `${where}[]`, intKey) };
      }
      const idx = ck.getIndexTypeOfType(t, ts.IndexKind.String);
      if (idx && ck.getPropertiesOfType(t).length === 0) return { k: "dict", value: this.conv([idx], owner, `${suggest}Value`, `${where}{}`) };
      const cls = this.newClass(owner, suggest, t, false);
      this.fill(cls, [t], where);
      return { k: "obj", cls };
    }
    throw new Error(`${where}: kiểu ${ck.typeToString(t)} chưa hỗ trợ`);
  }

  private names(owner: CsClass): string[] {
    return [owner.name, ...owner.fields.map((f) => f.csName), ...owner.nested.map((c) => c.name), ...owner.enums.map((e) => e.name)];
  }

  /** Lớp lồng mới trong `owner`; cùng kiểu có tên đã có trong owner thì dùng lại. */
  newClass(owner: CsClass, suggest: string, t: TS.Type, isUnion: boolean): CsClass {
    const named = isUnion ? t.aliasSymbol?.getName() : namedOf(t);
    const key = named ? `${owner.path}|${named}` : undefined;
    const existing = key && owner.nested.find((c) => c.key === key);
    if (existing) return existing;
    const name = uniqueName(this.names(owner), named ?? suggest);
    const cls: CsClass = { name, path: `${owner.path}.${name}`, doc: docOf(t.aliasSymbol ?? t.getSymbol(), this.checker), fields: [], nested: [], enums: [], key };
    owner.nested.push(cls);
    return cls;
  }

  private enumOf(owner: CsClass, suggest: string, values: (string | number)[], base: CsEnum["base"], where: string): CsType {
    if (new Set(values).size !== values.length) throw new Error(`${where}: literal trùng`);
    const stem = suggest.replace(/Item$/, ""); // enum của phần tử mảng: NightActionsValues, không NightActionsItemValues
    const cls: CsEnum = { name: uniqueName(this.names(owner), `${stem}Values`), base, values, field: stem };
    owner.enums.push(cls);
    return { k: "enum", base, cls };
  }
}

// ---------------------------------------------------------------- nạp mô hình

/** Dấu vân tay hình dạng lớp (bỏ doc và key) để so các chỗ gửi inline với nhau. */
function fingerprint(cls: CsClass): string {
  return JSON.stringify(cls, (k, v) => (k === "doc" || k === "key" ? undefined : v));
}

export function loadServerModel(): ServerModel {
  ts = loadTs();
  const options: TS.CompilerOptions = {
    target: ts.ScriptTarget.ES2022,
    module: ts.ModuleKind.ESNext,
    moduleResolution: ts.ModuleResolutionKind.Bundler,
    strict: true,
    noUncheckedIndexedAccess: true,
    allowImportingTsExtensions: true,
    noEmit: true,
    skipLibCheck: true,
    types: ["node"],
  };
  const program = ts.createProgram({ rootNames: [protoIndex, ...serverFiles(serverSrc)], options });
  const checker = program.getTypeChecker();
  const builder = new Builder(checker);

  const proto = program.getSourceFile(protoIndex)!;
  const exports = new Map(checker.getExportsOfModule(checker.getSymbolAtLocation(proto)!).map((s) => [s.getName(), s]));
  const typeOfExport = (name: string): TS.Type => {
    const sym = exports.get(name);
    if (!sym) throw new Error(`packages/protocol không export ${name}`);
    return checker.getDeclaredTypeOfSymbol(sym);
  };

  const sites = findSites(program);
  const byKey = new Map<string, Site[]>();
  for (const s of sites) byKey.set(s.key, [...(byKey.get(s.key) ?? []), s]);

  for (const key of byKey.keys()) {
    if (!NAMED[key] && !INLINE.has(key)) throw new Error(`server gửi ${key} nhưng chưa có kiểu trong serverMessages.ts`);
  }
  for (const key of [...Object.keys(NAMED), ...INLINE]) {
    if (!byKey.has(key)) throw new Error(`${key} không còn chỗ gửi nào trong server: bỏ khỏi bảng`);
  }

  const messages: MessageModel[] = [];
  const warnings: string[] = [];
  for (const [key, list] of [...byKey.entries()].sort(([a], [b]) => a.localeCompare(b))) {
    const [group, prop] = key.split(".") as [Group, string];
    const wire = (GROUP_OBJECTS[group] as Record<string, string>)[prop]!;
    const constName = pascal(prop);
    list.sort((a, b) => (a.file + a.line).localeCompare(b.file + b.line));
    const sitesTxt = list.map((s) => `${s.file}:${s.line}`);
    if (NAMED[key]) {
      const t = typeOfExport(NAMED[key]!);
      const payloadCls: CsClass = { name: NAMED[key]!, path: NAMED[key]!, doc: docOf(t.aliasSymbol ?? t.getSymbol(), checker), fields: [], nested: [], enums: [] };
      // Mọi chỗ gửi phải gán được cho kiểu TS đã chọn (server đã kiểm tra, đây là chốt chặn cho bảng tay).
      for (const s of list) {
        const st = checker.getTypeAtLocation(s.payload);
        if (checker.isTypeAssignableTo(st, t)) continue;
        // Object literal không có `satisfies` và broadcast nhận unknown: literal bị widen (vd. kind: string). Cảnh báo, không chặn.
        const untyped = ts.isObjectLiteralExpression(s.payload) && !ts.isSatisfiesExpression(s.payload.parent);
        if (!untyped) throw new Error(`${key} tại ${s.file}:${s.line}: payload không khớp ${NAMED[key]}`);
        warnings.push(`${key} ${s.file}:${s.line}: literal không có kiểu (không satisfies), TS coi là widen; C# theo ${NAMED[key]}`);
      }
      const parts = t.isUnion() ? t.types.filter((x) => !(x.flags & ts.TypeFlags.Null)) : [t];
      builder.fill(payloadCls, parts, key);
      messages.push({ wire, constName, group, key, root: "object", cls: payloadCls, sites: sitesTxt, inline: false });
      continue;
    }
    // Inline: lấy kiểu suy ra của payload ở từng chỗ gửi, mọi chỗ phải cùng hình dạng.
    const name = `${pascal(prop)}Payload`;
    let first: { cls: CsClass; root: "object" | "array" } | undefined;
    for (const s of list) {
      const t = checker.getTypeAtLocation(s.payload);
      const isArr = checker.isArrayType(t);
      const elem = isArr ? checker.getTypeArguments(t as TS.TypeReference)[0]! : t;
      const cls: CsClass = { name, path: name, doc: "", fields: [], nested: [], enums: [] };
      builder.fill(cls, [elem], `${key}@${s.file}:${s.line}`);
      if (!first) first = { cls, root: isArr ? "array" : "object" };
      else if (fingerprint(first.cls) !== fingerprint(cls) || first.root !== (isArr ? "array" : "object")) {
        throw new Error(`${key}: các chỗ gửi có hình dạng payload khác nhau (${s.file}:${s.line})`);
      }
    }
    messages.push({ wire, constName, group, key, root: first!.root, cls: first!.cls, sites: sitesTxt, inline: true });
  }

  const classes = messages.map((m) => m.cls);
  const names = classes.map((c) => c.name);
  const dup = names.find((n, i) => names.indexOf(n) !== i);
  if (dup) throw new Error(`hai payload cùng tên lớp ${dup}`);
  const taken = fs.readFileSync(existingGen, "utf8").match(/public sealed class (\w+)/g)?.map((s) => s.split(" ").pop()!) ?? [];
  const clash = names.find((n) => taken.includes(n));
  if (clash) throw new Error(`lớp ${clash} trùng với Messages.g.cs (cùng namespace)`);
  for (const w of warnings) console.warn(`cảnh báo: ${w}`);
  return { messages, classes };
}

// ---------------------------------------------------------------- sinh C#

function csType(t: CsType, optional: boolean, nullable: boolean): string {
  const base = (x: CsType): string => {
    switch (x.k) {
      case "string": return "string";
      case "double": return "double";
      case "int": return x.cs;
      case "bool": return "bool";
      case "enum": return x.base;
      case "obj": return x.cls.path;
      case "arr": return `${base(x.item)}[]`;
      case "dict": return `Dictionary<string, ${base(x.value)}>`;
    }
  };
  const valueType = t.k === "double" || t.k === "int" || t.k === "bool" || (t.k === "enum" && t.base !== "string");
  return valueType && (optional || nullable) ? `${base(t)}?` : base(t);
}

function emitEnum(e: CsEnum, ind: string): string[] {
  const ctype = e.base === "string" ? "string" : e.base;
  const ids = enumIds(e.values);
  const lit = (v: string | number) => (typeof v === "string" ? JSON.stringify(v) : v < 0 ? `(${v}${e.base === "long" ? "L" : ""})` : `${v}${e.base === "long" ? "L" : ""}`);
  const out = [`${ind}/// <summary>Giá trị hợp lệ của field ${xml(e.field)} (union trong TS).</summary>`, `${ind}public static class ${e.name}`, `${ind}{`];
  e.values.forEach((v, i) => out.push(`${ind}    public const ${ctype} ${ids[i]} = ${lit(v)};`));
  out.push(`${ind}    public static readonly ${ctype}[] All = { ${ids.join(", ")} };`, `${ind}}`);
  return out;
}

function emitClass(c: CsClass, ind: string, remark: string[]): string[] {
  const out: string[] = [];
  out.push(`${ind}/// <summary>${xml(c.doc || `Payload ${c.name}.`)}</summary>`);
  for (const r of remark) out.push(`${ind}/// <remarks>${xml(r)}</remarks>`);
  out.push(`${ind}[Serializable]`, `${ind}public sealed class ${c.name}`, `${ind}{`);
  if (c.variants) {
    const v = c.variants;
    out.push(`${ind}    /// <remarks>Union TS theo field ${v.field}: ${v.values.map((x) => `${x} → ${v.members[x]!.join(", ") || "(chỉ discriminant)"}`).join("; ")}. Field của biến thể khác để null.</remarks>`);
  }
  for (const f of c.fields) {
    const doc = f.doc || f.name;
    out.push(`${ind}    /// <summary>${xml(doc)}</summary>`);
    out.push(`${ind}    public ${csType(f.type, f.optional, f.nullable)} ${f.csName};`);
  }
  for (const e of c.enums) out.push("", ...emitEnum(e, `${ind}    `));
  for (const n of c.nested) out.push("", ...emitClass(n, `${ind}    `, [`Lớp lồng của ${c.name}.`]));
  out.push(`${ind}}`);
  return out;
}

export function render(model: ServerModel): string {
  const out: string[] = [
    "// Sinh bởi scripts/unity/serverMessages.ts (pnpm messages:unity:server) từ packages/protocol và apps/server/src. Đừng sửa tay: sửa nguồn rồi chạy lại.",
    "using System;",
    "using System.Collections.Generic;",
    "",
    "namespace TenTides.Core.Protocol",
    "{",
    "    /// <summary>Tên message server → client (packages/protocol: Messages, VoiceMessages, SurvivalMessages).</summary>",
    "    public static class ServerMessageNames",
    "    {",
  ];
  for (const m of [...model.messages].sort((a, b) => a.wire.localeCompare(b.wire))) out.push(`        public const string ${m.constName} = ${JSON.stringify(m.wire)};`);
  out.push("    }", "");
  for (const m of [...model.messages].sort((a, b) => a.cls.name.localeCompare(b.cls.name))) {
    const remark = [`Message "${m.wire}" (${m.key}). Server gửi: ${m.sites.join(", ")}${m.inline ? " (payload suy từ mã server, không có kiểu tên)." : "."}`];
    if (m.root === "array") remark.push(`Payload là MẢNG: đọc bằng OnMessage<${m.cls.name}[]>.`);
    out.push(...emitClass(m.cls, "    ", remark), "");
  }
  out.pop();
  out.push("}", "");
  return out.join("\n");
}

function main(): void {
  const model = loadServerModel();
  fs.writeFileSync(outFile, render(model));
  for (const m of [...model.messages].sort((a, b) => a.wire.localeCompare(b.wire))) {
    console.log(`${m.wire.padEnd(16)} ${m.cls.name.padEnd(22)} ${m.inline ? "inline " : "named  "}${m.sites[0]}${m.sites.length > 1 ? ` (+${m.sites.length - 1})` : ""}`);
  }
  console.log(`ghi ${path.relative(repoRoot, outFile)}: ${model.messages.length} message`);
}

if (process.argv[1] && pathToFileURL(path.resolve(process.argv[1])).href === import.meta.url) main();
