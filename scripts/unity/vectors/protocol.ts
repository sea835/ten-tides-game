// Vector đối chiếu cho TenTides.Core.Protocol (C#): với mỗi payload ghi (a) mô tả field (tên, kiểu, optional, ràng buộc)
// và (b) mẫu hợp lệ / không hợp lệ do zod safeParse phân loại (không tự gán nhãn). Chỉ ghi mẫu C# biểu diễn được
// (đúng kiểu, không null vào field optional hay vào số/bool), vì client không bao giờ gửi thứ đó.
// Chạy: npx tsx scripts/unity/vectors/protocol.ts  →  apps/unity/CoreTests~/Vectors/protocol.json
// Ngẫu nhiên có hạt giống cố định (mulberry32): chạy lại ra đúng file này.
import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { intCs, isValueType, loadModel, numRange, type CsField, type CsType, type Field, type IR, type MessageModel } from "../messages.ts";

const repoRoot = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "../../..");
const outPath = path.join(repoRoot, "apps/unity/CoreTests~/Vectors/protocol.json");

// PRNG mulberry32: cùng seed thì cùng dãy số trên mọi máy.
function rng(seed: number) {
  let a = seed >>> 0;
  const next = (): number => {
    a = (a + 0x6d2b79f5) >>> 0;
    let t = a;
    t = Math.imul(t ^ (t >>> 15), t | 1);
    t ^= t + Math.imul(t ^ (t >>> 7), t | 61);
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
  return { next, int: (lo: number, hi: number) => lo + Math.floor(next() * (hi - lo + 1)) };
}

const INT32_MIN = -2147483648, INT32_MAX = 2147483647, SAFE = 9007199254740991;
const CP_TOKENS = ["a", "Z", "0", " ", "_", "ă", "ệ", "😀", "-", "#"]; // mỗi token là đúng 1 code point (😀 là 2 đơn vị UTF-16)
const LETTERS = ["a", "b", "Q", "7", "ô", "😀"];
const JS_SPACE = ["\t", " ", " ", "　", "﻿", " "]; // khoảng trắng của JS
const ODD_SPACE = ["\u0085", "᠎", "​"]; // không phải khoảng trắng của JS (dùng để kiểm trim không quá tay)

const isRef = (ir: IR) => ir.k === "string" || ir.k === "object" || ir.k === "array" || ir.k === "tuple" || ir.k === "union";

/** Sinh giá trị cho một IR. bad: đôi khi cố tình sinh giá trị sai (zod sẽ phân loại). */
function genValue(ir: IR, r: ReturnType<typeof rng>, bad: boolean): any {
  switch (ir.k) {
    case "string": {
      const trimIdx = ir.checks.findIndex((c) => c.op === "trim");
      const minLen = Math.max(0, ...ir.checks.filter((c) => c.op === "minLen").map((c) => (c as { n: number }).n));
      const maxCands = ir.checks.filter((c) => c.op === "maxLen").map((c) => (c as { n: number }).n);
      const maxLen = maxCands.length ? Math.min(...maxCands) : undefined;
      if (bad && r.next() < 0.3) {
        if (maxLen !== undefined && r.next() < 0.6) return "x".repeat(maxLen + 1);
        if (trimIdx >= 0 && r.next() < 0.5) return [" ", "\t", "\u0085", "﻿", " "].slice(0, r.int(1, 5)).join("");
        if (minLen >= 1) return "";
        if (maxLen !== undefined) return "x".repeat(maxLen + 1);
      }
      const lo = Math.max(minLen, trimIdx >= 0 ? 1 : 0);
      const hi = maxLen ?? lo + 10;
      const n = r.next() < 0.2 ? (r.next() < 0.5 ? lo : hi) : r.int(lo, Math.min(hi, lo + 12));
      const pool = trimIdx >= 0 ? LETTERS : CP_TOKENS;
      const body: string[] = [];
      for (let i = 0; i < n; i++) body.push(pool[r.int(0, pool.length - 1)]!);
      if (n > 0 && trimIdx >= 0 && (maxLen === undefined || maxIsAfterTrim(ir))) {
        // đệm khoảng trắng JS quanh chuỗi: trim phải bỏ đi, độ dài sau trim vẫn đúng
        if (r.next() < 0.3) body.unshift(JS_SPACE[r.int(0, JS_SPACE.length - 1)]!);
        if (r.next() < 0.3) body.push(JS_SPACE[r.int(0, JS_SPACE.length - 1)]!);
      }
      return body.join("");
    }
    case "number": {
      const { lo, hi, loInc, hiInc } = numRange(ir);
      const cs = ir.int ? intCs(ir) : "double";
      const L = lo ?? (hi !== undefined ? hi - 1000 : -1000);
      const H = hi ?? L + 1000;
      if (bad && lo !== undefined && r.next() < 0.3) {
        const v = loInc ? lo - 1 : lo; // ngoài khoảng dưới
        if (cs !== "int" || (v >= INT32_MIN && v <= INT32_MAX)) return v;
      }
      if (bad && hi !== undefined && r.next() < 0.3) {
        const v = hiInc ? hi + 1 : hi;
        if (cs !== "int" || (v >= INT32_MIN && v <= INT32_MAX)) return v;
      }
      if (ir.int) {
        if (r.next() < 0.2) return r.next() < 0.5 ? L : H;
        return r.int(L, H);
      }
      if (r.next() < 0.1) return r.next() < 0.5 ? L : H;
      const v = L + (H - L) * (0.000001 + 0.999998 * r.next());
      return v === 0 ? 0 : v;
    }
    case "boolean": return r.next() < 0.5;
    case "enum": {
      if (bad && r.next() < 0.3) {
        if (typeof ir.values[0] === "string") return `zz_${r.int(0, 99)}`;
        const max = Math.max(...(ir.values as number[]));
        return max + r.int(1, 5);
      }
      return ir.values[r.int(0, ir.values.length - 1)];
    }
    case "object": {
      const obj: Record<string, any> = {};
      genFields(ir.fields, r, bad, obj);
      return obj;
    }
    case "array": {
      const minLen = Math.max(0, ...ir.checks.filter((c) => c.op === "minLen").map((c) => (c as { n: number }).n));
      const maxCands = ir.checks.filter((c) => c.op === "maxLen").map((c) => (c as { n: number }).n);
      const maxLen = maxCands.length ? Math.min(...maxCands) : undefined;
      let n = r.int(minLen, Math.min(maxLen ?? minLen + 4, minLen + 4));
      if (bad && r.next() < 0.3) {
        if (maxLen !== undefined) n = maxLen + 1;
        else if (minLen > 0) n = minLen - 1;
      }
      const out: any[] = [];
      for (let i = 0; i < n; i++) out.push(genValue(ir.item, r, bad));
      return out;
    }
    case "tuple": {
      let n = ir.items.length;
      if (bad && r.next() < 0.3) n += r.next() < 0.5 ? -1 : 1; // C# double[] nhận mọi độ dài
      const out: number[] = [];
      for (let i = 0; i < n; i++) out.push(genValue(ir.items[i] ?? { k: "number", int: false, checks: [] }, r, false));
      return out;
    }
    case "union": throw new Error("union lồng nhau");
  }
}

/** trim đứng trước mọi maxLen (thì đệm khoảng trắng không làm vượt độ dài). */
function maxIsAfterTrim(ir: Extract<IR, { k: "string" }>): boolean {
  const t = ir.checks.findIndex((c) => c.op === "trim");
  return ir.checks.every((c, i) => c.op !== "maxLen" || i > t);
}

function genFields(fields: Field[], r: ReturnType<typeof rng>, bad: boolean, obj: Record<string, any>): void {
  for (const f of fields) {
    if (f.optional && r.next() < 0.3) continue; // vắng mặt, không bao giờ là null
    if (f.nullable && !f.optional && r.next() < 0.15) { obj[f.name] = null; continue; }
    if (bad && !f.optional && !f.nullable && isRef(f.ir) && r.next() < 0.08) { obj[f.name] = null; continue; }
    obj[f.name] = genValue(f.ir, r, bad);
  }
}

// ---------------------------------------------------------------- mô tả (descriptor) cho bộ kiểm C#

function typeNode(t: CsType): Record<string, unknown> {
  switch (t.k) {
    case "string": return { kind: "string", csharp: "string" };
    case "num": return { kind: t.cs === "double" ? "number" : "int", csharp: t.cs };
    case "bool": return { kind: "boolean", csharp: "bool" };
    case "enum": return { kind: "enum", csharp: t.cs, valuesClass: t.ref, values: t.values };
    case "obj": return { kind: "object", csharp: t.ref, fields: t.cls.fields.map(fieldNode) };
    case "arr": return { kind: "array", csharp: `${typeNode(t.item).csharp}[]`, item: typeNode(t.item) };
    case "tuple": return { kind: "tuple", csharp: "double[]", length: t.len };
  }
}

function fieldNode(f: CsField): Record<string, unknown> {
  return { name: f.name, ...typeNode(f.type), optional: f.optional, nullable: f.nullable, constraints: f.constraints };
}

// ---------------------------------------------------------------- mẫu: ứng viên → zod phân loại

/** Số đếm ở mỗi message: mẫu hợp lệ và không hợp lệ tối đa. */
const MAX_VALID = 6, MAX_INVALID = 10, ATTEMPTS = 400;

function samplesOf(m: MessageModel, seed: number): { valid: any[]; invalid: any[] } {
  const r = rng(seed);
  const valid: any[] = [], invalid: any[] = [];
  const seen = new Set<string>();
  for (let i = 0; i < ATTEMPTS && (valid.length < MAX_VALID || invalid.length < MAX_INVALID); i++) {
    const bad = i % 2 === 1;
    let cand: Record<string, any>;
    if (m.unionOptions) {
      const opt = m.unionOptions[r.int(0, m.unionOptions.length - 1)]!;
      cand = { [m.disc!]: opt.value };
      genFields(opt.fields, r, bad, cand);
      if (bad && r.next() < 0.2) cand[m.disc!] = r.next() < 0.5 ? null : "zz";
    } else {
      cand = {};
      genFields(m.fields, r, bad, cand);
    }
    const key = JSON.stringify(cand);
    if (seen.has(key)) continue;
    seen.add(key);
    if (m.schema.safeParse(cand).success) {
      if (valid.length < MAX_VALID) valid.push(cand);
    } else if (invalid.length < MAX_INVALID) invalid.push(cand);
  }
  if (valid.length === 0) throw new Error(`${m.className}: không sinh được mẫu hợp lệ`);
  return { valid, invalid };
}

/** Kiểm tra zod thật sự coi NaN là sai (C# không ghi được NaN vào JSON, nên chỉ kiểm bằng zod ở đây). */
function nanRejected(m: MessageModel, sample: Record<string, any>): number {
  let n = 0;
  for (const f of m.fields) {
    if (f.ir.k !== "number" || sample[f.name] === undefined || sample[f.name] === null) continue;
    const bad = { ...sample, [f.name]: Number.NaN };
    if (m.schema.safeParse(bad).success) throw new Error(`${m.className}.${f.name}: zod nhận NaN`);
    n++;
  }
  return n;
}

function main(): void {
  const { messages, names } = loadModel();
  const out: Record<string, unknown> = {
    generator: "scripts/unity/vectors/protocol.ts",
    note: "valid/invalid do zod safeParse phân loại. Số NaN/Infinity không ghi được vào JSON: zod từ chối chúng (kiểm ở generator, C# kiểm trong ProtocolTests).",
    names,
    messages: {} as Record<string, unknown>,
  };
  const report: string[] = [];
  let nanChecks = 0;
  messages.forEach((m, idx) => {
    const { valid, invalid } = samplesOf(m, 20260801 + idx);
    for (const v of valid) nanChecks += nanRejected(m, v);
    const fields = m.cls.fields.map(fieldNode);
    const entry: Record<string, unknown> = { wire: m.wire, fields, valid, invalid };
    if (m.unionOptions) entry.union = { discriminator: m.disc, options: m.unionOptions.map((o) => ({ value: o.value, fields: o.fields.map((f) => f.name) })) };
    (out.messages as Record<string, unknown>)[m.className] = entry;
    if (invalid.length === 0) report.push(`${m.className}: không có mẫu sai biểu diễn được (kiểu bool/ràng buộc)`);
  });
  fs.mkdirSync(path.dirname(outPath), { recursive: true });
  fs.writeFileSync(outPath, JSON.stringify(out, null, 1) + "\n");
  console.log(`protocol vectors: ${messages.length} message, NaN bị zod từ chối ${nanChecks} lần`);
  for (const line of report) console.log(`  note: ${line}`);
}

main();
