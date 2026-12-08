// Vector đối chiếu cho TenTides.Core.Protocol (server → client): với mỗi payload ghi mô tả field (tên, kiểu C#, optional,
// nullable, enum, biến thể) và MỘT mẫu thực tế. Mẫu dựng từ kiểu TS; với payload mà server dựng bằng hàm thuần thì gọi
// đúng hàm đó (private: privateView; volcano: Survival.step). Mọi mẫu được kiểm với mô tả trước khi ghi.
// Chạy: npx tsx scripts/unity/vectors/serverMessages.ts  →  apps/unity/CoreTests~/Vectors/serverMessages.json
import fs from "node:fs";
import path from "node:path";
import { fileURLToPath, pathToFileURL } from "node:url";
import { loadServerModel, repoRoot, type CsField, type CsType, type CsVariants, type MessageModel } from "../serverMessages.ts";
import { createGame } from "../../../packages/rules/src/game/index.ts";
import { join } from "../../../packages/rules/src/game/lobby.ts";
import { privateView } from "../../../packages/rules/src/game/private.ts";
import { gameConfig, generateWorld, CAMP } from "../../../packages/content/src/index.ts";
import { Survival, type SurvivalEvent } from "../../../apps/server/src/survival.ts";

const outPath = path.join(repoRoot, "apps/unity/CoreTests~/Vectors/serverMessages.json");

type Json = null | boolean | number | string | Json[] | { [k: string]: Json };

/** Mô tả một kiểu/field, đủ để C# kiểm tra kiểu và để dựng mẫu. */
export interface Desc {
  name?: string;
  kind: "string" | "number" | "int" | "boolean" | "enum" | "object" | "array" | "dictionary";
  csharp?: string; // string/double/int/long/bool/kiểu base của enum; với object: đường dẫn lớp từ namespace
  optional?: boolean;
  nullable?: boolean;
  values?: (string | number)[]; // enum
  valuesClass?: string; // tên lớp hằng lồng trong lớp chứa field
  tuple?: number; // mảng tuple: số phần tử
  item?: Desc; // array / dictionary
  fields?: Desc[]; // object
  variants?: CsVariants;
}

function descType(t: CsType): Pick<Desc, "kind" | "csharp" | "values" | "valuesClass" | "tuple" | "item" | "fields" | "variants"> {
  switch (t.k) {
    case "string": return { kind: "string", csharp: "string" };
    case "double": return { kind: "number", csharp: "double" };
    case "int": return { kind: "int", csharp: t.cs };
    case "bool": return { kind: "boolean", csharp: "bool" };
    case "enum": return { kind: "enum", csharp: t.base, values: t.cls.values, valuesClass: t.cls.name };
    case "obj": return { kind: "object", csharp: t.cls.path, fields: t.cls.fields.map(descField), variants: t.cls.variants };
    case "arr": return { kind: "array", item: descOf(t.item), tuple: t.len };
    case "dict": return { kind: "dictionary", item: descOf(t.value) };
  }
}

function descOf(t: CsType): Desc {
  return descType(t) as Desc;
}

function descField(f: CsField): Desc {
  return { name: f.name, ...descOf(f.type), optional: f.optional, nullable: f.nullable };
}

/** Mô tả của payload: field của lớp (hoặc phần tử của mảng khi root là array). */
function describe(m: MessageModel): Desc {
  return { csharp: m.cls.path, kind: "object", fields: m.cls.fields.map(descField), variants: m.cls.variants };
}

// ---------------------------------------------------------------- mẫu

const NAME_STR: Record<string, string> = { id: "b1", uid: "u1", from: "p1", playerId: "p1", target: "p2", name: "An", text: "Chào cả nhà.", reason: "Đứng quá xa điểm này.", title: "Có gì đó dưới cát", vid: "v1", team: "blue", item: "armor:3", itemId: "ration", role: "rifle", w: "ak47", weapon: "ak47", ship: "s1", part: "hull" };
const NAME_NUM: Record<string, number> = { x: 12.5, y: 1.75, z: -3.25, amount: 8, t: 1.5, ttl: 6000, speed: 3.2, dx: 0.6, dz: -0.8, force: 10, budget: 40, weightKg: 3.5, capacityKg: 20, total: 5, rank: 1, match: 120, day: 2, count: 3, seconds: 4, flight: 2.5, duration: 3.2, strength: 0.6, r: 6, h: 3, px: 12, py: 1.5, pz: -3, vx: 4, vy: 1, vz: -2, dmg: 12 };

/** Dựng một giá trị mẫu cho mô tả. Biến thể: lấy biến thể đầu tiên (discriminant = giá trị đầu, field khác biến thể bỏ qua). */
function sampleOf(d: Desc, name = d.name ?? ""): Json {
  switch (d.kind) {
    case "string": return NAME_STR[name] ?? "mẫu";
    case "number": return NAME_NUM[name] ?? 1.5;
    case "int": {
      if (d.csharp === "long") return 1717000000000; // Date.now() (ms)
      const n = NAME_NUM[name];
      return n !== undefined && Number.isInteger(n) ? n : 1;
    }
    case "boolean": return true;
    case "enum": return d.values![0] as Json;
    case "object": return objectSample(d);
    case "array": {
      if (d.tuple !== undefined) return Array.from({ length: d.tuple }, (_, i) => [1.5, 2, -3.25][i % 3]!);
      return [sampleOf(d.item!, name)];
    }
    case "dictionary": return { sample: sampleOf(d.item!, name) };
  }
}

/** Các field được phép xuất hiện với một giá trị discriminant (hoặc mọi field nếu không có biến thể). */
function allowedFields(d: Desc, kind?: string): Desc[] {
  const all = d.fields ?? [];
  if (!d.variants) return all;
  const v = d.variants;
  const inAny = new Set(Object.values(v.members).flat());
  const mine = new Set(v.members[kind ?? v.values[0]!] ?? []);
  return all.filter((f) => f.name === v.field || mine.has(f.name) || !inAny.has(f.name!));
}

function objectSample(d: Desc): Json {
  const out: { [k: string]: Json } = {};
  const kind = d.variants ? d.variants.values[0]! : undefined;
  if (d.variants) out[d.variants.field] = kind!;
  for (const f of allowedFields(d, kind)) {
    if (f.name === d.variants?.field) continue;
    out[f.name!] = sampleOf(f, f.name);
  }
  return out;
}

// ---------------------------------------------------------------- kiểm mẫu với mô tả

/** Trả về danh sách lỗi: khoá lạ, field bắt buộc thiếu, sai kiểu. Mẫu phải sạch trước khi ghi vào vector. */
function conforms(d: Desc, v: unknown, where: string, errs: string[] = []): string[] {
  const type = (x: unknown) => (x === null ? "null" : Array.isArray(x) ? "array" : typeof x);
  switch (d.kind) {
    case "string":
    case "enum":
      if (typeof v !== "string" && !(d.kind === "enum" && typeof v === "number")) errs.push(`${where}: phải là chuỗi, là ${type(v)}`);
      if (d.kind === "enum" && !d.values!.includes(v as never)) errs.push(`${where}: ${JSON.stringify(v)} không thuộc ${d.values!.join("|")}`);
      break;
    case "number":
    case "int":
      if (typeof v !== "number" || !Number.isFinite(v)) errs.push(`${where}: phải là số hữu hạn, là ${type(v)}`);
      else if (d.kind === "int" && !Number.isInteger(v)) errs.push(`${where}: ${v} không phải số nguyên`);
      break;
    case "boolean":
      if (typeof v !== "boolean") errs.push(`${where}: phải là boolean`);
      break;
    case "array":
      if (!Array.isArray(v)) errs.push(`${where}: phải là mảng`);
      else if (d.tuple !== undefined && v.length !== d.tuple) errs.push(`${where}: tuple cần ${d.tuple} phần tử`);
      else v.forEach((x, i) => conforms(d.item!, x, `${where}[${i}]`, errs));
      break;
    case "dictionary":
      if (typeof v !== "object" || v === null || Array.isArray(v)) errs.push(`${where}: phải là object`);
      else for (const [k, x] of Object.entries(v)) conforms(d.item!, x, `${where}.${k}`, errs);
      break;
    case "object": {
      if (typeof v !== "object" || v === null || Array.isArray(v)) { errs.push(`${where}: phải là object, là ${type(v)}`); break; }
      const obj = v as Record<string, unknown>;
      const kind = d.variants ? obj[d.variants.field] : undefined;
      if (d.variants && !d.variants.values.includes(kind as string)) errs.push(`${where}.${d.variants.field}: ${JSON.stringify(kind)} không hợp lệ`);
      const allowed = allowedFields(d, kind as string | undefined);
      const names = new Set(allowed.map((f) => f.name!));
      for (const k of Object.keys(obj)) if (!names.has(k)) errs.push(`${where}: khoá lạ ${k}`);
      for (const f of allowed) {
        if (!(f.name! in obj)) { if (!f.optional && f.name !== d.variants?.field) errs.push(`${where}: thiếu ${f.name}`); continue; }
        const x = obj[f.name!];
        if (x === null && !f.nullable) errs.push(`${where}.${f.name}: null không được phép`);
        else if (x !== null) conforms(f, x, `${where}.${f.name}`, errs);
      }
      break;
    }
  }
  return errs;
}

// ---------------------------------------------------------------- mẫu từ hàm thuần của server

/** privateView của rules (đúng cái IslandRoom gửi), thêm story như IslandRoom.sendPrivate. */
function privateSample(): Json {
  const state = join(createGame(7), "p1", "An");
  const view = privateView(state, "p1", gameConfig);
  if (!view) throw new Error("privateView trả null cho người vừa vào ván");
  return JSON.parse(JSON.stringify({ ...view, story: [{ day: 1, text: "Đêm đầu tiên trên đảo, tiếng sóng rất gần." }] })) as Json;
}

/** Một bom/quake thật từ Survival.step: chạy đồng hồ núi lửa cao đến khi có sự kiện, lấy bom đầu tiên nếu có. */
function volcanoSample(): Json {
  const world = generateWorld(777);
  const s = new Survival(world, 777);
  const clock = { mode: "story", phase: "explore", timeLeft: 90, phaseDuration: 180, day: 9, volcano: 90 };
  let picked: SurvivalEvent | undefined;
  for (let t = 0; t < 400 && !picked; t += 0.1) {
    const events = s.step(0.1, { ...clock, timeLeft: 90 - t }, [], true, CAMP);
    picked = events.find((e) => e.kind === "volcano" && e.message.kind === "bomb") ?? events.find((e) => e.kind === "volcano");
  }
  if (!picked || picked.kind !== "volcano") throw new Error("Survival.step không phát sự kiện núi lửa");
  return JSON.parse(JSON.stringify(picked.message)) as Json;
}

// ---------------------------------------------------------------- ghi file

export function build(): { out: Record<string, unknown>; errors: string[] } {
  const model = loadServerModel();
  const errors: string[] = [];
  const overrides: Record<string, () => Json> = { private: privateSample, volcano: volcanoSample };
  const messages: Record<string, unknown> = {};
  for (const m of [...model.messages].sort((a, b) => a.wire.localeCompare(b.wire))) {
    const d = describe(m);
    const element = overrides[m.wire]?.() ?? objectSample(d); // một phần tử (payload object)
    errors.push(...conforms(d, element, m.wire));
    const sampleForRoot: Json = m.root === "array" ? [element] : element;
    messages[m.wire] = {
      class: m.cls.name,
      root: m.root,
      ...(d.variants ? { variants: d.variants } : {}),
      fields: d.fields,
      sample: sampleForRoot,
    };
  }
  const names: Record<string, string> = {};
  for (const m of model.messages) names[m.constName] = m.wire;
  return {
    out: {
      generator: "scripts/unity/vectors/serverMessages.ts",
      note: "Mô tả và một mẫu cho mỗi payload server → client. sample là đúng thứ server gửi (JSON, khớp msgpack). root array: sample là mảng và class là lớp phần tử. Sinh từ kiểu TS, mẫu đã kiểm với mô tả.",
      names,
      messages,
    },
    errors,
  };
}

function main(): void {
  const { out, errors } = build();
  if (errors.length) throw new Error(`mẫu không khớp mô tả:\n${errors.join("\n")}`);
  fs.mkdirSync(path.dirname(outPath), { recursive: true });
  fs.writeFileSync(outPath, JSON.stringify(out, null, 1) + "\n");
  console.log(`ghi ${path.relative(repoRoot, outPath)}: ${Object.keys(out.messages as object).length} payload`);
}

if (process.argv[1] && pathToFileURL(path.resolve(process.argv[1])).href === import.meta.url) main();
