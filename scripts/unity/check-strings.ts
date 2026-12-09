// Kiểm tra bảng chuỗi song ngữ apps/unity/Localization/strings.csv (UNITY-PORT-PLAN.md, P5.3 / K4).
// Chạy: `npx tsx scripts/unity/check-strings.ts`. Thoát mã 1 nếu có lỗi.
// Kiểm: header `key,vi,en,source`; khoá duy nhất và đúng dạng <màn>.<phần>.<mục>; vi/en không rỗng;
// tập {n} của vi và en khớp; cùng một cặp (vi, en) chỉ dùng một khoá (cùng vi nhưng en khác = hai nghĩa, vd "Hoàng hôn" Dusk/Sunset);
// tệp:dòng nguồn tồn tại.
// Parser CSV theo RFC 4180, không thư viện ngoài.
import { existsSync, readFileSync, readdirSync } from "node:fs";
import { dirname, resolve } from "node:path";
import { fileURLToPath } from "node:url";

const ROOT = resolve(dirname(fileURLToPath(import.meta.url)), "../..");
const CSV_PATH = resolve(ROOT, "apps/unity/Localization/strings.csv");
const PENDING_DIR = resolve(ROOT, "apps/unity/Localization/pending");
const HEADER = ["key", "vi", "en", "source"];
const KEY_RE = /^[a-z][a-zA-Z0-9]*(\.[a-z][a-zA-Z0-9]*){2}$/;

// Tách CSV theo RFC 4180: trường có thể nằm trong nháy kép, nháy đôi "" là một nháy, xuống dòng CRLF hoặc LF.
export function parseCsv(text: string): string[][] {
  if (text.charCodeAt(0) === 0xfeff) throw new Error("CSV có BOM UTF-8; cần lưu không BOM");
  const rows: string[][] = [];
  let row: string[] = [];
  let field = "";
  let quoted = false;
  let i = 0;
  while (i < text.length) {
    const c = text[i];
    if (quoted) {
      if (c === '"') {
        if (text[i + 1] === '"') {
          field += '"';
          i += 2;
          continue;
        }
        quoted = false;
        i++;
        continue;
      }
      field += c;
      i++;
      continue;
    }
    if (c === '"') {
      if (field !== "") throw new Error(`dòng ${rows.length + 1}: dấu nháy nằm giữa trường không nháy`);
      quoted = true;
      i++;
    } else if (c === ",") {
      row.push(field);
      field = "";
      i++;
    } else if (c === "\r" && text[i + 1] === "\n") {
      row.push(field);
      rows.push(row);
      row = [];
      field = "";
      i += 2;
    } else if (c === "\n") {
      row.push(field);
      rows.push(row);
      row = [];
      field = "";
      i++;
    } else {
      field += c;
      i++;
    }
  }
  if (quoted) throw new Error("CSV thiếu dấu nháy đóng");
  if (field !== "" || row.length > 0) {
    row.push(field);
    rows.push(row);
  }
  return rows;
}

function placeholders(s: string): string[] {
  return [...new Set([...s.matchAll(/\{(\d+)\}/g)].map((m) => m[1]))].sort();
}

// Các tệp chờ gộp Localization/pending/*.csv (chuỗi UI mới của từng việc): cùng luật với bảng chính, thêm
// "khoá đã có ở strings.csv thì vi/en phải y hệt" và "cặp (vi, en) đã có ở strings.csv thì dùng lại khoá cũ".
function checkPending(mainRows: string[][], errors: string[]): number {
  if (!existsSync(PENDING_DIR)) return 0;
  const mainByKey = new Map<string, string[]>();
  const mainByPair = new Map<string, string>();
  for (const r of mainRows.slice(1)) {
    mainByKey.set(r[0], r);
    mainByPair.set(`${r[1]}" / "${r[2]}`, r[0]);
  }
  let count = 0;
  const seen = new Map<string, string>();
  for (const file of readdirSync(PENDING_DIR).filter((f) => f.endsWith(".csv")).sort()) {
    const rows = parseCsv(readFileSync(resolve(PENDING_DIR, file), "utf8"));
    if ((rows[0] ?? []).join(",") !== HEADER.join(",")) errors.push(`pending/${file}: header sai`);
    rows.slice(1).forEach((r, idx) => {
      const where = `pending/${file} dòng ${idx + 2}`;
      if (r.length !== HEADER.length) {
        errors.push(`${where}: có ${r.length} cột, cần ${HEADER.length}`);
        return;
      }
      count++;
      const [key, vi, en, source] = r;
      if (!KEY_RE.test(key)) errors.push(`${where}: khoá "${key}" không đúng dạng <màn>.<phần>.<mục>`);
      if (seen.has(key)) errors.push(`${where}: khoá "${key}" trùng với pending/${seen.get(key)}`);
      seen.set(key, file);
      if (vi.trim() === "" || en.trim() === "" || source.trim() === "") errors.push(`${where} (${key}): có ô rỗng`);
      if (placeholders(vi).join(",") !== placeholders(en).join(",")) errors.push(`${where} (${key}): {n} không khớp`);
      const main = mainByKey.get(key);
      if (main) {
        if (main[1] !== vi || main[2] !== en) errors.push(`${where}: khoá "${key}" đã có ở strings.csv với chuỗi khác`);
      } else {
        const other = mainByPair.get(`${vi}" / "${en}`);
        if (other) errors.push(`${where}: cặp "${vi}" / "${en}" đã có ở strings.csv (khoá ${other}), dùng lại khoá cũ`);
      }
      const cut = source.lastIndexOf(":");
      const path = cut > 0 ? source.slice(0, cut) : source;
      const lineNo = Number(cut > 0 ? source.slice(cut + 1) : NaN);
      if (!existsSync(resolve(ROOT, path))) errors.push(`${where} (${key}): không thấy tệp nguồn "${path}"`);
      else {
        const total = readFileSync(resolve(ROOT, path), "utf8").split("\n").length;
        if (!Number.isInteger(lineNo) || lineNo < 1 || lineNo > total) errors.push(`${where} (${key}): dòng nguồn "${source}" nằm ngoài tệp`);
      }
    });
  }
  return count;
}

function main(): number {
  const errors: string[] = [];
  const rows = parseCsv(readFileSync(CSV_PATH, "utf8"));
  const header = rows[0] ?? [];
  if (header.join(",") !== HEADER.join(",")) {
    errors.push(`header sai: "${header.join(",")}", cần "${HEADER.join(",")}"`);
  }
  const body = rows.slice(1);
  const keyLine = new Map<string, number>();
  const viKeys = new Map<string, Set<string>>();
  const sourceLines = new Map<string, string[]>();

  body.forEach((r, idx) => {
    const line = idx + 2;
    if (r.length !== HEADER.length) {
      errors.push(`dòng ${line}: có ${r.length} cột, cần ${HEADER.length}`);
      return;
    }
    const [key, vi, en, source] = r;
    if (!KEY_RE.test(key)) errors.push(`dòng ${line}: khoá "${key}" không đúng dạng <màn>.<phần>.<mục>`);
    if (keyLine.has(key)) errors.push(`dòng ${line}: khoá "${key}" trùng dòng ${keyLine.get(key)}`);
    else keyLine.set(key, line);
    if (vi.trim() === "") errors.push(`dòng ${line} (${key}): ô vi rỗng`);
    if (en.trim() === "") errors.push(`dòng ${line} (${key}): ô en rỗng`);
    if (source.trim() === "") errors.push(`dòng ${line} (${key}): ô source rỗng`);

    if (vi.trim() !== "" && en.trim() !== "") {
      const pv = placeholders(vi).join(",");
      const pe = placeholders(en).join(",");
      if (pv !== pe) errors.push(`dòng ${line} (${key}): {n} không khớp (vi: [${pv}], en: [${pe}])`);
    }
    if (vi.trim() !== "") {
      const pair = `${vi}" / "${en}`;
      const set = viKeys.get(pair) ?? new Set<string>();
      set.add(key);
      viKeys.set(pair, set);
    }

    const cut = source.lastIndexOf(":");
    const path = cut > 0 ? source.slice(0, cut) : source;
    const lineNo = cut > 0 ? Number(source.slice(cut + 1)) : NaN;
    if (!existsSync(resolve(ROOT, path))) {
      errors.push(`dòng ${line} (${key}): không thấy tệp nguồn "${path}"`);
    } else {
      if (!sourceLines.has(path)) sourceLines.set(path, readFileSync(resolve(ROOT, path), "utf8").split("\n"));
      const total = sourceLines.get(path)!.length;
      if (!Number.isInteger(lineNo) || lineNo < 1 || lineNo > total) {
        errors.push(`dòng ${line} (${key}): dòng nguồn "${source}" nằm ngoài tệp (${total} dòng)`);
      }
    }
  });

  for (const [vi, keys] of viKeys) {
    if (keys.size > 1) errors.push(`chuỗi "${vi}" dùng nhiều khoá: ${[...keys].join(", ")}`);
  }

  const pendingCount = checkPending(rows, errors);

  if (errors.length > 0) {
    console.error(`Có ${errors.length} lỗi trong strings.csv / pending:`);
    for (const e of errors) console.error(`  - ${e}`);
    return 1;
  }
  console.log(`strings.csv: ${body.length} dòng dữ liệu, ${keyLine.size} khoá duy nhất, không lỗi.`);
  if (pendingCount > 0) console.log(`pending/*.csv: ${pendingCount} dòng, không lỗi.`);
  return 0;
}

if (process.argv[1] && fileURLToPath(import.meta.url) === resolve(process.argv[1])) {
  process.exitCode = main();
}
