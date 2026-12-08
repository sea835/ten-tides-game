// Sinh C# cho client Unity từ zod schema của packages/protocol (pnpm messages:unity).
// Ra hai file trong apps/unity/Assets/Scripts/Core/Protocol/:
//  - Messages.g.cs: một lớp cho mỗi payload client→server (field đúng tên trên dây, ToWire() bỏ field optional rỗng)
//    và MessageNames (mọi hằng trong Messages, VoiceMessages, SurvivalMessages).
//  - Validate.g.cs: MessageValidator.Validate(XxxMessage) trả null nếu đúng ràng buộc zod, không thì lý do.
// Chạy: npx tsx scripts/unity/messages.ts   (không ghi giờ, không thứ tự ngẫu nhiên: chạy lại ra đúng file này)
import fs from "node:fs";
import path from "node:path";
import { fileURLToPath, pathToFileURL } from "node:url";
import * as P from "../../packages/protocol/src/index.ts";

const repoRoot = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "../..");
const protoSrc = path.join(repoRoot, "packages/protocol/src");
const outDir = path.join(repoRoot, "apps/unity/Assets/Scripts/Core/Protocol");

// ---------------------------------------------------------------- mô hình trung gian (rút từ zod 4 `_zod.def`)

export type Check =
  | { op: "trim" }
  | { op: "minLen" | "maxLen"; n: number } // chuỗi: số code point (zod đếm theo code point); mảng: số phần tử
  | { op: "min" | "max"; n: number; inc: boolean }; // số

export type IR =
  | { k: "string"; checks: Check[] }
  | { k: "number"; int: boolean; checks: Check[] }
  | { k: "boolean" }
  | { k: "enum"; values: (string | number)[] } // z.enum / z.literal / union của literal
  | { k: "object"; fields: Field[] }
  | { k: "array"; item: IR; checks: Check[] }
  | { k: "tuple"; items: IR[] }
  | { k: "union"; disc: string; values: string[]; options: { value: string; fields: Field[] }[] };

export interface Field {
  name: string;
  ir: IR;
  optional: boolean; // zod .optional(): có thể vắng mặt (không bao giờ là null)
  nullable: boolean; // zod .nullable(): có thể là null
}

const defOf = (s: any): any => s._zod.def;
const isZod = (v: unknown): boolean => typeof v === "object" && v !== null && "_zod" in (v as object);

function checksOf(d: any, where: string): Check[] {
  const out: Check[] = [];
  for (const c of d.checks ?? []) {
    const cd = c._zod.def;
    switch (cd.check) {
      case "overwrite": {
        // Chỉ chấp nhận .trim() (JS trim): các overwrite khác (toLowerCase...) thì dừng để không sinh sai.
        if (cd.tx("  a﻿ ") !== "a") throw new Error(`${where}: overwrite lạ, chưa hỗ trợ`);
        out.push({ op: "trim" });
        break;
      }
      case "min_length": out.push({ op: "minLen", n: cd.minimum }); break;
      case "max_length": out.push({ op: "maxLen", n: cd.maximum }); break;
      case "greater_than": out.push({ op: "min", n: Number(cd.value), inc: !!cd.inclusive }); break;
      case "less_than": out.push({ op: "max", n: Number(cd.value), inc: !!cd.inclusive }); break;
      case "number_format":
        if (cd.format !== "safeint") throw new Error(`${where}: số format ${cd.format} chưa hỗ trợ`);
        break; // đã ghi vào IR.int
      default: throw new Error(`${where}: zod check "${cd.check}" chưa hỗ trợ`);
    }
  }
  return out;
}

function irOf(s: any, where: string): IR {
  const d = defOf(s);
  switch (d.type) {
    case "string": return { k: "string", checks: checksOf(d, where) };
    case "number": {
      // z.int() ghi format "safeint" (hoặc check number_format); z.number().int() chỉ ghi check number_format.
      const fmts = [d.format, ...(d.checks ?? []).map((c: any) => (c._zod.def.check === "number_format" ? c._zod.def.format : undefined))];
      const bad = fmts.find((f) => f !== undefined && f !== "safeint");
      if (bad !== undefined) throw new Error(`${where}: format ${bad} chưa hỗ trợ`);
      return { k: "number", int: fmts.includes("safeint"), checks: checksOf(d, where) };
    }
    case "boolean": return { k: "boolean" };
    case "enum": return { k: "enum", values: Object.values(d.entries) as string[] };
    case "literal": {
      for (const v of d.values) if (typeof v !== "string" && typeof v !== "number") throw new Error(`${where}: literal ${typeof v} chưa hỗ trợ`);
      return { k: "enum", values: [...d.values] };
    }
    case "object": {
      if ((d.checks ?? []).length) throw new Error(`${where}: object có refine, chưa hỗ trợ`);
      return { k: "object", fields: Object.entries(d.shape).map(([n, sub]) => fieldOf(n, sub, `${where}.${n}`)) };
    }
    case "array": return { k: "array", item: irOf(d.element, `${where}[]`), checks: checksOf(d, where) };
    case "tuple": {
      if (d.rest) throw new Error(`${where}: tuple có rest, chưa hỗ trợ`);
      return { k: "tuple", items: d.items.map((it: any, i: number) => irOf(it, `${where}[${i}]`)) };
    }
    case "union": {
      if (d.discriminator !== undefined) {
        const disc: string = d.discriminator;
        const values: string[] = [];
        const options: { value: string; fields: Field[] }[] = [];
        for (const o of d.options) {
          const od = defOf(o);
          if (od.type !== "object") throw new Error(`${where}: union option không phải object`);
          const lit = defOf(od.shape[disc]);
          if (lit.type !== "literal" || lit.values.length !== 1 || typeof lit.values[0] !== "string") throw new Error(`${where}: discriminator phải là literal chuỗi`);
          values.push(lit.values[0]);
          const fields = Object.entries(od.shape).filter(([n]) => n !== disc).map(([n, sub]) => fieldOf(n, sub, `${where}.${n}`));
          options.push({ value: lit.values[0], fields });
        }
        return { k: "union", disc, values, options };
      }
      // union không phân biệt: chỉ chấp nhận union của các literal (vd. 0 | 1) → enum.
      const vals = d.options.map((o: any) => {
        const od = defOf(o);
        if (od.type !== "literal" || od.values.length !== 1) throw new Error(`${where}: union chỉ hỗ trợ literal hoặc discriminated`);
        return od.values[0];
      });
      return { k: "enum", values: vals };
    }
    default: throw new Error(`${where}: zod type "${d.type}" chưa hỗ trợ`);
  }
}

/** Gỡ .optional()/.nullable() ở mức field (có thể lồng nhau). */
function fieldOf(name: string, s: any, where: string): Field {
  let optional = false, nullable = false, cur = s;
  for (;;) {
    const d = defOf(cur);
    if (d.type === "optional") { optional = true; cur = d.innerType; }
    else if (d.type === "nullable") { nullable = true; cur = d.innerType; }
    else break;
  }
  return { name, ir: irOf(cur, where), optional, nullable };
}

/** Union có discriminator → một lớp phẳng: gộp field các option, field không có ở mọi option là optional. */
function flattenUnion(u: Extract<IR, { k: "union" }>): Field[] {
  const out: Field[] = [{ name: u.disc, ir: { k: "enum", values: u.values }, optional: false, nullable: false }];
  const seen = new Map<string, { f: Field; count: number; optional: boolean; nullable: boolean }>();
  for (const o of u.options) {
    for (const f of o.fields) {
      const cur = seen.get(f.name);
      if (!cur) { seen.set(f.name, { f, count: 1, optional: f.optional, nullable: f.nullable }); continue; }
      if (JSON.stringify(cur.f.ir) !== JSON.stringify(f.ir)) throw new Error(`union: field ${f.name} khác kiểu giữa các option`);
      cur.count++;
      cur.optional ||= f.optional;
      cur.nullable ||= f.nullable;
    }
  }
  for (const [name, c] of seen) out.push({ name, ir: c.f.ir, optional: c.optional || c.count < u.options.length, nullable: c.nullable });
  return out;
}

// ---------------------------------------------------------------- giới hạn số (dùng chung với bộ sinh vector)

/** Khoảng hợp lệ của số: lo/hi có inc; với int thì đổi ra số nguyên [lo, hi] (undefined nếu không có chặn). */
export function numRange(ir: Extract<IR, { k: "number" }>): { lo?: number; hi?: number; loInc: boolean; hiInc: boolean } {
  let lo: number | undefined, hi: number | undefined, loInc = true, hiInc = true;
  for (const c of ir.checks) {
    if (c.op === "min" && (lo === undefined || c.n > lo || (c.n === lo && !c.inc))) { lo = c.n; loInc = c.inc; }
    if (c.op === "max" && (hi === undefined || c.n < hi || (c.n === hi && !c.inc))) { hi = c.n; hiInc = c.inc; }
  }
  if (ir.int) {
    if (lo !== undefined) { lo = loInc ? Math.ceil(lo) : Math.floor(lo) + 1; loInc = true; }
    if (hi !== undefined) { hi = hiInc ? Math.floor(hi) : Math.ceil(hi) - 1; hiInc = true; }
  }
  return { lo, hi, loInc, hiInc };
}

const INT32_MIN = -2147483648, INT32_MAX = 2147483647, SAFE = 9007199254740991;

/** C# cho số nguyên: int nếu cả hai chặn nằm trong int32, không thì long (vẫn trong safe integer). */
export function intCs(ir: Extract<IR, { k: "number" }>): "int" | "long" {
  const r = numRange(ir);
  return r.lo !== undefined && r.hi !== undefined && r.lo >= INT32_MIN && r.hi <= INT32_MAX ? "int" : "long";
}

/** C# cho một tập literal/enum: chuỗi → string; số nguyên → int/long; số thực → double. */
function enumCs(values: (string | number)[], where: string): "string" | "int" | "long" | "double" {
  if (values.every((v) => typeof v === "string")) return "string";
  if (values.some((v) => typeof v !== "number")) throw new Error(`${where}: enum trộn chuỗi và số`);
  if (!values.every((v) => Number.isInteger(v as number))) return "double";
  return values.every((v) => (v as number) >= INT32_MIN && (v as number) <= INT32_MAX) ? "int" : "long";
}

// ---------------------------------------------------------------- mô hình C#

export type CsType =
  | { k: "string"; ir: Extract<IR, { k: "string" }> }
  | { k: "num"; cs: "double" | "int" | "long"; ir: Extract<IR, { k: "number" }> }
  | { k: "bool" }
  | { k: "enum"; cs: "string" | "int" | "long" | "double"; ref: string; values: (string | number)[]; ir: Extract<IR, { k: "enum" }> }
  | { k: "obj"; ref: string; cls: CsClass }
  | { k: "arr"; item: CsType; ir: Extract<IR, { k: "array" }> }
  | { k: "tuple"; len: number; ir: Extract<IR, { k: "tuple" }> };

export interface CsField {
  name: string;
  csName: string;
  optional: boolean;
  nullable: boolean;
  declNullable: boolean; // kiểu C# là T? (chỉ với kiểu giá trị)
  type: CsType;
  desc?: string;
  constraints: string[];
  declCs: string;
}

export interface CsEnum { name: string; cs: string; entries: { id: string; value: string | number }[]; }

export interface CsClass {
  name: string;
  path: string; // đường dẫn lồng, vd MoveMessage.Deck
  fields: CsField[];
  nested: CsClass[];
  enums: CsEnum[];
  disc?: { field: string; enumName: string; options: { value: string; fields: CsField[] }[] };
  desc?: string;
}

const CS_KEYWORDS = new Set(("abstract as base bool break byte case catch char checked class const continue decimal default delegate do double else enum event explicit extern false finally fixed float for foreach goto if implicit in int interface internal is lock long namespace new null object operator out override params private protected public readonly ref return sbyte sealed short sizeof stackalloc static string struct switch this throw true try typeof uint ulong unchecked unsafe ushort using virtual void volatile while").split(" "));
const csIdent = (n: string) => (CS_KEYWORDS.has(n) ? `@${n}` : n);
const pascal = (s: string) => s.charAt(0).toUpperCase() + s.slice(1);

/** Hằng số C#: số âm bọc ngoặc, long có hậu tố L. */
function csLit(n: number, cs: string): string {
  const s = Object.is(n, -0) ? "0" : String(n);
  const body = cs === "long" ? `${s}L` : s;
  return s.startsWith("-") ? `(${body})` : body;
}

function describeIR(ir: IR): string[] {
  switch (ir.k) {
    case "string":
      return ir.checks.map((c) => (c.op === "trim" ? "trimmed" : c.op === "minLen" ? `length >= ${c.n}` : c.op === "maxLen" ? `length <= ${c.n}` : "?"));
    case "number":
      return [ir.int ? "integer" : "finite", ...ir.checks.map((c) => (c.op === "min" ? `${c.inc ? ">=" : ">"} ${c.n}` : c.op === "max" ? `${c.inc ? "<=" : "<"} ${c.n}` : "?"))];
    case "boolean": return ["boolean"];
    case "enum": return [`one of ${ir.values.map((v) => JSON.stringify(v)).join(", ")}`];
    case "array": return ["array", ...ir.checks.map((c) => (c.op === "minLen" ? `length >= ${c.n}` : `length <= ${c.n}`))];
    case "tuple": return [`exactly ${ir.items.length} items`];
    case "object": return ["object"];
    case "union": return [`discriminator ${ir.disc}`];
  }
}

/** Đổi kiểu zod thành kiểu C#. Lồng object/enum vào `owner` (đặt tên theo field, không trùng nhau). */
function csTypeOf(ir: IR, owner: CsClass, base: string, where: string): CsType {
  const reserve = (name: string) => {
    const used = [...owner.fields.map((f) => f.csName), ...owner.nested.map((c) => c.name), ...owner.enums.map((e) => e.name)];
    if (used.includes(name)) throw new Error(`${where}: trùng tên lớp lồng ${name}`);
    return name;
  };
  switch (ir.k) {
    case "string": return { k: "string", ir };
    case "number": return { k: "num", cs: ir.int ? intCs(ir) : "double", ir };
    case "boolean": return { k: "bool" };
    case "enum": {
      const cs = enumCs(ir.values, where);
      const name = reserve(`${base}Values`);
      owner.enums.push({ name, cs, entries: enumEntries(ir.values) });
      return { k: "enum", cs, ref: `${owner.path}.${name}`, values: ir.values, ir };
    }
    case "object": {
      const name = reserve(base);
      const cls = makeClass(name, `${owner.path}.${name}`, ir.fields, `${where}`);
      owner.nested.push(cls);
      return { k: "obj", ref: cls.path, cls };
    }
    case "array": {
      const item = csTypeOf(ir.item, owner, ir.item.k === "object" ? `${base}Item` : base, `${where}[]`);
      if (item.k === "bool" || item.k === "string" || item.k === "num" || item.k === "enum" || item.k === "obj" || item.k === "arr" || item.k === "tuple") {
        return { k: "arr", item, ir };
      }
      throw new Error(`${where}: mảng kiểu này chưa hỗ trợ`);
    }
    case "tuple": {
      for (const it of ir.items) if (it.k !== "number" || it.int) throw new Error(`${where}: tuple chỉ hỗ trợ số thực`);
      return { k: "tuple", len: ir.items.length, ir };
    }
    case "union": throw new Error(`${where}: union lồng nhau chưa hỗ trợ`);
  }
}

/** Mỗi giá trị enum thành một hằng C# (tên không trùng, không đụng `All`). */
function enumEntries(values: (string | number)[]): { id: string; value: string | number }[] {
  const used = new Set<string>(["All"]);
  return values.map((v) => {
    const raw = typeof v === "number" ? String(v).replace("-", "Minus").replace(".", "Dot").replace("+", "Plus") : v;
    let base = raw.split(/[^A-Za-z0-9]+/).filter(Boolean).map((w) => w[0]!.toUpperCase() + w.slice(1)).join("");
    if (base === "") base = "Empty";
    if (/^[0-9]/.test(base)) base = `V${base}`;
    let id = base;
    for (let i = 2; used.has(id); i++) id = `${base}${i}`;
    used.add(id);
    return { id, value: v };
  });
}

function makeField(f: Field, owner: CsClass, where: string, declOptional = f.optional, declNullable = f.nullable): CsField {
  const type = csTypeOf(f.ir, owner, pascal(f.name), `${where}.${f.name}`);
  const isValue = type.k === "num" || type.k === "bool" || (type.k === "enum" && type.cs !== "string");
  const declNull = isValue && (declOptional || declNullable);
  const cs = csBase(type);
  return {
    name: f.name,
    csName: csIdent(f.name),
    optional: declOptional,
    nullable: declNullable,
    declNullable: declNull,
    type,
    constraints: describeIR(f.ir),
    declCs: declNull ? `${cs}?` : cs,
  };
}

function csBase(t: CsType): string {
  switch (t.k) {
    case "string": return "string";
    case "num": return t.cs;
    case "bool": return "bool";
    case "enum": return t.cs;
    case "obj": return t.cls.name;
    case "arr": return `${csBase(t.item)}[]`;
    case "tuple": return "double[]";
  }
}

export function isValueType(t: CsType): boolean {
  return t.k === "num" || t.k === "bool" || (t.k === "enum" && t.cs !== "string");
}

function makeClass(name: string, p: string, fields: Field[], where: string): CsClass {
  const cls: CsClass = { name, path: p, fields: [], nested: [], enums: [] };
  for (const f of fields) cls.fields.push(makeField(f, cls, `${where}`));
  return cls;
}

/** Lớp cho một message: union có discriminator thành một lớp phẳng kèm danh sách field của từng option. */
function makeMessageClass(name: string, shape: Field[], union: Extract<IR, { k: "union" }> | undefined, desc?: string): CsClass {
  const flat = union ? flattenUnion(union) : shape;
  const cls = makeClass(name, name, flat, name);
  cls.desc = desc;
  if (union) {
    const enumName = `${pascal(union.disc)}Values`;
    const e = cls.enums.find((x) => x.name === enumName);
    if (!e) throw new Error(`${name}: thiếu enum discriminator`);
    cls.disc = {
      field: union.disc,
      enumName,
      options: union.options.map((o) => ({
        value: o.value,
        fields: o.fields.map((f) => {
          const flatF = cls.fields.find((x) => x.name === f.name)!;
          return { ...flatF, optional: f.optional, nullable: f.nullable };
        }),
      })),
    };
  }
  return cls;
}

// ---------------------------------------------------------------- đọc chú thích tiếng Việt từ mã nguồn

const SOURCES = ["index.ts", "voice.ts", "survival.ts"].map((f) => fs.readFileSync(path.join(protoSrc, f), "utf8").split("\n"));

// Gom khối chú thích (kiểu block hoặc //) ngay trên dòng idx thành một đoạn văn.
function docAbove(lines: string[], idx: number): string | undefined {
  const out: string[] = [];
  let i = idx - 1;
  if (i >= 0 && lines[i]!.trim().endsWith("*/")) {
    while (i >= 0 && !lines[i]!.trim().startsWith("/*")) { out.unshift(lines[i]!); i--; }
    if (i < 0) return undefined;
    out.unshift(lines[i]!);
  } else {
    while (i >= 0 && lines[i]!.trim().startsWith("//")) { out.unshift(lines[i]!); i--; }
  }
  const text = out
    .map((l) => l.trim().replace(/^\/\*\*?/, "").replace(/\*\/$/, "").replace(/^\/\/\s?/, "").replace(/^\*\s?/, ""))
    .join(" ")
    .replace(/\s+/g, " ")
    .trim();
  return text || undefined;
}

/** Chú thích của khai báo `export const NAME` và của từng field (chỉ object phẳng cấp một). */
function docsOf(name: string): { desc?: string; fields: Map<string, string> } {
  for (const lines of SOURCES) {
    const at = lines.findIndex((l) => l.startsWith(`export const ${name} = `));
    if (at < 0) continue;
    const fields = new Map<string, string>();
    let depth = 0;
    for (let i = at; i < lines.length; i++) {
      const raw = lines[i]!;
      const tr = raw.trim();
      if (i > at && raw.startsWith("export ")) break;
      const isComment = tr.startsWith("//") || tr.startsWith("*") || tr.startsWith("/*");
      if (!isComment) {
        if (depth === 2) {
          const m = /^(\w+)\??\s*:/.exec(tr);
          if (m) {
            const d = docAbove(lines, i);
            if (d) fields.set(m[1]!, d);
          }
        }
        for (const ch of raw) {
          if ("([{".includes(ch)) depth++;
          else if (")]}".includes(ch)) depth--;
        }
        if (i > at && depth <= 0) break;
      }
    }
    return { desc: docAbove(lines, at), fields };
  }
  return { fields: new Map() };
}

// ---------------------------------------------------------------- danh sách message

export interface MessageModel {
  className: string; // tên export zod = tên lớp C#
  wire: string; // tên trên dây (giá trị trong Messages)
  schema: any; // schema zod gốc (bộ vector dùng safeParse)
  fields: Field[]; // field gốc (union: đã gộp)
  unionOptions?: { value: string; fields: Field[] }[];
  disc?: string;
  cls: CsClass;
}

const WIRE_OVERRIDE: Record<string, string> = { SwitchMessage: "switchSlot" };
const cap = (s: string) => s.charAt(0).toUpperCase() + s.slice(1);

export function loadModel(): { messages: MessageModel[]; names: Record<string, Record<string, string>> } {
  const groups: Record<string, Record<string, string>> = {
    MessageNames: P.Messages as Record<string, string>,
    VoiceMessageNames: P.VoiceMessages as Record<string, string>,
    SurvivalMessageNames: P.SurvivalMessages as Record<string, string>,
  };
  const names: Record<string, Record<string, string>> = {};
  for (const [g, obj] of Object.entries(groups)) {
    names[g] = {};
    for (const [key, wire] of Object.entries(obj)) names[g]![cap(key)] = wire;
  }

  const wireValues = new Set<string>();
  for (const obj of Object.values(groups)) for (const w of Object.values(obj)) wireValues.add(w);
  const zodNames = Object.keys(P).filter((k) => k.endsWith("Message") && isZod((P as any)[k]));

  const messages: MessageModel[] = [];
  for (const className of zodNames.sort()) {
    const schema = (P as any)[className];
    const wire =
      WIRE_OVERRIDE[className] ??
      [...wireValues].find((w) => `${cap(w)}Message` === className);
    if (!wire) throw new Error(`${className}: không khớp tên nào trong Messages/VoiceMessages/SurvivalMessages`);
    const d = defOf(schema);
    if (d.type !== "object" && d.type !== "union") throw new Error(`${className}: chỉ hỗ trợ object hoặc discriminated union`);
    const doc = docsOf(className);
    let root: Field[] = [];
    let union: Extract<IR, { k: "union" }> | undefined;
    if (d.type === "object") {
      root = Object.entries(d.shape).map(([n, sub]) => fieldOf(n, sub, `${className}.${n}`));
      if ((d.checks ?? []).length) throw new Error(`${className}: object có refine`);
    } else {
      const ir = irOf(schema, className);
      if (ir.k !== "union") throw new Error(`${className}: union không có discriminator`);
      union = ir;
      root = flattenUnion(ir);
    }
    const cls = makeMessageClass(className, root, union, doc.desc);
    // Gắn chú thích field (đã đọc ở trên, lưu theo tên trong CsField).
    for (const f of cls.fields) f.desc = doc.fields.get(f.name);
    if (union) for (const o of cls.disc!.options) for (const f of o.fields) f.desc = doc.fields.get(f.name);
    messages.push({
      className,
      wire,
      schema,
      fields: root,
      unionOptions: union?.options,
      disc: union?.disc,
      cls,
    });
  }
  return { messages, names };
}

// ---------------------------------------------------------------- sinh C# lớp payload

const esc = (s: string) => s.replace(/&/g, "&amp;").replace(/</g, "&lt;").replace(/>/g, "&gt;");
const ind = (lines: string[], n = 1) => lines.map((l) => (l === "" ? "" : "    ".repeat(n) + l));

/** Lớp (dòng tương đối với header; bên gọi lùi cấp khi lồng). */
function classLines(cls: CsClass, wire?: string, sendRef?: string): string[] {
  const L: string[] = [];
  const summary = cls.desc ? esc(cls.desc) : `Payload ${cls.name}.`;
  L.push(`/// <summary>${summary}</summary>`);
  if (wire && sendRef) {
    const extra = cls.disc ? ` Union theo "${cls.disc.field}".` : "";
    L.push(`/// <remarks>Message "${wire}" (zod ${cls.name}). Gửi: Room.Send(${sendRef}, m.ToWire()).${extra}</remarks>`);
  }
  L.push("[Serializable]");
  L.push(`public sealed class ${cls.name}`, "{");
  const members: string[] = [];
  for (const f of cls.fields) {
    members.push(...fieldDoc(f));
    members.push(`public ${f.declCs} ${f.csName};`);
  }
  members.push("");
  members.push("/// <summary>Dict gửi đi (MsgPack): bỏ field optional đang rỗng, giữ đúng tên trên dây. Gửi cái này, không gửi thẳng object.</summary>");
  members.push("public Dictionary<string, object> ToWire()", "{");
  members.push(...ind(["var w = new Dictionary<string, object>();", ...cls.fields.flatMap(toWireLines), "return w;"]));
  members.push("}");
  for (const e of cls.enums) {
    members.push("");
    members.push(`/// <summary>Giá trị hợp lệ của field ${e.name.replace(/Values$/, "")} (zod enum/literal).</summary>`);
    members.push(`public static class ${e.name}`, "{");
    const isStr = e.cs === "string";
    const consts = e.entries.map((en) => {
      const lit = isStr ? JSON.stringify(en.value) : csLit(en.value as number, e.cs);
      return `public const ${e.cs} ${en.id} = ${lit};`;
    });
    consts.push(`public static readonly ${e.cs}[] All = { ${e.entries.map((x) => x.id).join(", ")} };`);
    members.push(...ind(consts), "}");
  }
  for (const n of cls.nested) {
    members.push("");
    members.push(...classLines(n));
  }
  L.push(...ind(members));
  L.push("}");
  return L;
}

function fieldDoc(f: CsField): string[] {
  const tags = [...f.constraints];
  if (f.optional) tags.push("optional (bỏ khi rỗng)");
  if (f.nullable) tags.push("nullable");
  const text = [f.desc ? esc(f.desc) : esc(f.name), tags.length ? `(zod: ${esc(tags.join(", "))})` : ""].filter(Boolean).join(" ");
  return [`/// <summary>${text}</summary>`];
}

function toWireLines(f: CsField): string[] {
  const x = `this.${f.csName}`;
  const t = f.type;
  // giá trị gửi đi: obj → ToWire, mảng object → WireUtil.Each, còn lại gửi thẳng (giá trị kiểu nullable được box thành null).
  const conv = (value: string) => {
    if (t.k === "obj") return `${value}?.ToWire()`;
    if (t.k === "arr" && t.item.k === "obj") return `WireUtil.Each(${value}, e => e.ToWire())`;
    return value;
  };
  if (f.optional) {
    const has = isValueType(t) ? (f.declNullable ? `${x}.HasValue` : "true") : `${x} != null`;
    const val = f.declNullable ? `${x}.Value` : x;
    const v = t.k === "obj" ? `${val}.ToWire()` : t.k === "arr" && t.item.k === "obj" ? conv(val) : val;
    return [`if (${has}) w["${f.name}"] = ${v};`];
  }
  return [`w["${f.name}"] = ${conv(x)};`];
}

// ---------------------------------------------------------------- sinh C# kiểm (Validate)

function emitValue(L: string[], ctx: { n: number }, t: CsType, expr: string, p: string, d: number): void {
  const pad = "    ".repeat(d);
  switch (t.k) {
    case "string": {
      let cur = expr;
      for (const c of t.ir.checks) {
        if (c.op === "trim") {
          const v = `s${ctx.n++}`;
          L.push(`${pad}var ${v} = WireUtil.JsTrim(${cur});`);
          cur = v;
        } else if (c.op === "minLen") {
          L.push(`${pad}if (WireUtil.CpLength(${cur}) < ${c.n}) return WireUtil.Err(${p}, "length must be >= ${c.n}");`);
        } else if (c.op === "maxLen") {
          L.push(`${pad}if (WireUtil.CpLength(${cur}) > ${c.n}) return WireUtil.Err(${p}, "length must be <= ${c.n}");`);
        }
      }
      return;
    }
    case "num": {
      if (t.cs === "double") L.push(`${pad}if (double.IsNaN(${expr}) || double.IsInfinity(${expr})) return WireUtil.Err(${p}, "must be a finite number");`);
      if (t.cs === "long") L.push(`${pad}if (${expr} < -9007199254740991L || ${expr} > 9007199254740991L) return WireUtil.Err(${p}, "must be a safe integer");`);
      for (const c of t.ir.checks) {
        if (c.op === "min") L.push(`${pad}if (${expr} ${c.inc ? "<" : "<="} ${csLit(c.n, t.cs)}) return WireUtil.Err(${p}, "must be ${c.inc ? ">=" : ">"} ${c.n}");`);
        if (c.op === "max") L.push(`${pad}if (${expr} ${c.inc ? ">" : ">="} ${csLit(c.n, t.cs)}) return WireUtil.Err(${p}, "must be ${c.inc ? "<=" : "<"} ${c.n}");`);
      }
      return;
    }
    case "bool": return;
    case "enum":
      L.push(`${pad}if (System.Array.IndexOf(${t.ref}.All, ${expr}) < 0) return WireUtil.Err(${p}, "not one of the allowed values");`);
      return;
    case "obj": {
      const e = `e${ctx.n++}`;
      L.push(`${pad}{ var ${e} = Check_${t.ref.replace(/\./g, "_")}(${expr}, ${p}); if (${e} != null) return ${e}; }`);
      return;
    }
    case "arr": {
      for (const c of t.ir.checks) {
        if (c.op === "minLen") L.push(`${pad}if (${expr}.Length < ${c.n}) return WireUtil.Err(${p}, "must have >= ${c.n} items");`);
        if (c.op === "maxLen") L.push(`${pad}if (${expr}.Length > ${c.n}) return WireUtil.Err(${p}, "must have <= ${c.n} items");`);
      }
      const i = `i${ctx.n++}`;
      const elemP = `${p} + "[" + ${i} + "]"`;
      L.push(`${pad}for (int ${i} = 0; ${i} < ${expr}.Length; ${i}++)`, `${pad}{`);
      if (!isValueType(t.item)) L.push(`${pad}    if (${expr}[${i}] == null) return WireUtil.Err(${elemP}, "required");`);
      emitValue(L, ctx, t.item, `${expr}[${i}]`, elemP, d + 1);
      L.push(`${pad}}`);
      return;
    }
    case "tuple": {
      L.push(`${pad}if (${expr}.Length != ${t.len}) return WireUtil.Err(${p}, "must have exactly ${t.len} numbers");`);
      const num: CsType = { k: "num", cs: "double", ir: { k: "number", int: false, checks: [] } };
      for (let i = 0; i < t.len; i++) emitValue(L, ctx, num, `${expr}[${i}]`, `${p} + "[${i}]"`, d);
      return;
    }
  }
}

/** Một field: có mặt (nếu optional/nullable thì kiểm khi có), rồi kiểm giá trị. required = bắt buộc trong ngữ cảnh này. */
function emitField(L: string[], ctx: { n: number }, f: CsField, required: boolean, expr: string, p: string, d: number): void {
  const pad = "    ".repeat(d);
  const valueCs = isValueType(f.type);
  const nullableCs = valueCs && f.declNullable;
  const req = required && !f.nullable;
  let has: string | null = null;
  if (!valueCs) has = `${expr} != null`;
  else if (nullableCs) has = `${expr}.HasValue`;
  const val = nullableCs ? `${expr}.Value` : expr;
  if (has && req) {
    L.push(`${pad}if (!(${has})) return WireUtil.Err(${p}, "required");`);
    emitValue(L, ctx, f.type, val, p, d);
  } else if (has) {
    const body: string[] = [];
    emitValue(body, ctx, f.type, val, p, d + 1);
    if (body.length) L.push(`${pad}if (${has})`, `${pad}{`, ...body, `${pad}}`);
  } else {
    emitValue(L, ctx, f.type, val, p, d);
  }
}

function checkMethod(cls: CsClass): string[] {
  const ctx = { n: 0 };
  const L: string[] = [];
  L.push(`private static string Check_${cls.path.replace(/\./g, "_")}(${cls.path} m, string p)`, "{");
  L.push(`    if (m == null) return WireUtil.Err(p, "payload missing");`);
  if (cls.disc) {
    const disc = cls.fields.find((f) => f.name === cls.disc!.field)!;
    L.push(`    if (m.${disc.csName} == null) return WireUtil.Err(p + ".${disc.name}", "required");`);
    L.push(`    switch (m.${disc.csName})`, "    {");
    for (const o of cls.disc.options) {
      const en = cls.enums.find((e) => e.name === cls.disc!.enumName)!;
      const id = en.entries.find((x) => x.value === o.value)!.id;
      L.push(`        case ${cls.path}.${cls.disc.enumName}.${id}:`, "        {");
      const body: string[] = [];
      for (const f of o.fields) emitField(body, ctx, f, !f.optional, `m.${f.csName}`, `p + ".${f.name}"`, 3);
      L.push(...body, "            break;", "        }");
    }
    L.push(`        default: return WireUtil.Err(p + ".${disc.name}", "not one of the allowed values");`, "    }");
  } else {
    for (const f of cls.fields) emitField(L, ctx, f, !f.optional, `m.${f.csName}`, `p + ".${f.name}"`, 1);
  }
  L.push("    return null;", "}");
  return L;
}

function allClasses(cls: CsClass): CsClass[] {
  return [cls, ...cls.nested.flatMap(allClasses)];
}

// ---------------------------------------------------------------- ghi file

const HEADER = "// Sinh bởi scripts/unity/messages.ts (pnpm messages:unity) từ packages/protocol. Đừng sửa tay: sửa zod rồi chạy lại.";

export function renderMessages(model: ReturnType<typeof loadModel>): string {
  const body: string[] = [];
  for (const [g, obj] of Object.entries(model.names)) {
    const label = g === "MessageNames" ? "Messages (packages/protocol)" : g === "VoiceMessageNames" ? "VoiceMessages" : "SurvivalMessages";
    body.push(`/// <summary>Tên message: ${label}.</summary>`, `public static class ${g}`, "{");
    body.push(...ind(Object.entries(obj).map(([name, wire]) => `public const string ${name} = ${JSON.stringify(wire)};`)), "}", "");
  }
  const refOf = (wire: string): string => {
    for (const [g, obj] of Object.entries(model.names)) for (const [name, w] of Object.entries(obj)) if (w === wire) return `${g}.${name}`;
    throw new Error(`không có hằng cho ${wire}`);
  };
  for (const m of model.messages) body.push(...classLines(m.cls, m.wire, refOf(m.wire)), "");
  while (body.length && body[body.length - 1] === "") body.pop();
  return [HEADER, "using System;", "using System.Collections.Generic;", "", "namespace TenTides.Core.Protocol", "{", ...ind(body), "}", ""].join("\n");
}

const WIRE_HELPERS = [
  "/// <summary>Hàm tiện ích: JS trim (đúng bộ khoảng trắng của JS), đếm code point (zod đếm như vậy), bọc mảng.</summary>",
  "public static class WireUtil",
  "{",
  "    /// <summary>Đúng String.prototype.trim của JS (không gồm U+0085, có gồm U+FEFF).</summary>",
  "    public static string JsTrim(string s)",
  "    {",
  "        int a = 0, b = s.Length;",
  "        while (a < b && IsJsSpace(s[a])) a++;",
  "        while (b > a && IsJsSpace(s[b - 1])) b--;",
  "        return s.Substring(a, b - a);",
  "    }",
  "",
  "    private static bool IsJsSpace(char c)",
  "    {",
  "        return c == '\\t' || c == '\\n' || c == '\\v' || c == '\\f' || c == '\\r' || c == ' ' || c == '\\u00a0' || c == '\\u1680'",
  "            || (c >= '\\u2000' && c <= '\\u200a') || c == '\\u2028' || c == '\\u2029' || c == '\\u202f' || c == '\\u205f'",
  "            || c == '\\u3000' || c == '\\ufeff';",
  "    }",
  "",
  "    /// <summary>Số code point (surrogate pair tính 1), giống codePointLength của zod.</summary>",
  "    public static int CpLength(string s)",
  "    {",
  "        int count = s.Length;",
  "        for (int i = 0; i < s.Length - 1; i++)",
  "        {",
  "            if (char.IsHighSurrogate(s[i]) && char.IsLowSurrogate(s[i + 1])) { count--; i++; }",
  "        }",
  "        return count;",
  "    }",
  "",
  "    public static string Err(string path, string msg) => path + \": \" + msg;",
  "",
  "    /// <summary>Mảng đối tượng thành mảng dict (null giữ null).</summary>",
  "    public static object[] Each<T>(T[] items, Func<T, object> f)",
  "    {",
  "        if (items == null) return null;",
  "        var r = new object[items.Length];",
  "        for (int i = 0; i < items.Length; i++) r[i] = f(items[i]);",
  "        return r;",
  "    }",
  "}",
];

export function renderValidate(model: ReturnType<typeof loadModel>): string {
  const inner: string[] = [];
  for (const m of model.messages) {
    inner.push(`/// <summary>Kiểm ${m.className} (message "${m.wire}").</summary>`);
    inner.push(`public static string Validate(${m.cls.path} m) => Check_${m.cls.path.replace(/\./g, "_")}(m, ${JSON.stringify(m.wire)});`, "");
  }
  for (const m of model.messages) for (const c of allClasses(m.cls)) inner.push(...checkMethod(c), "");
  while (inner.length && inner[inner.length - 1] === "") inner.pop();
  const validator = [
    "/// <summary>Kiểm payload theo đúng ràng buộc zod (server ngắt client nếu sai). Trả null nếu đúng, không thì lý do.</summary>",
    "public static class MessageValidator",
    "{",
    ...ind(inner),
    "}",
  ];
  return [HEADER, "using System;", "", "namespace TenTides.Core.Protocol", "{", ...ind([...WIRE_HELPERS, "", ...validator]), "}", ""].join("\n");
}

function main(): void {
  const model = loadModel();
  fs.mkdirSync(outDir, { recursive: true });
  fs.writeFileSync(path.join(outDir, "Messages.g.cs"), renderMessages(model));
  fs.writeFileSync(path.join(outDir, "Validate.g.cs"), renderValidate(model));
  const count = model.messages.length;
  const nested = model.messages.reduce((n, m) => n + allClasses(m.cls).length - 1, 0);
  console.log(`messages: ${count} payload (${nested} lớp lồng), ${Object.values(model.names).reduce((n, o) => n + Object.keys(o).length, 0)} hằng tên`);
}

if (process.argv[1] && pathToFileURL(path.resolve(process.argv[1])).href === import.meta.url) main();
