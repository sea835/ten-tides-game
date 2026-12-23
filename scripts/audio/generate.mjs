#!/usr/bin/env node
// Sinh kho mẫu âm thanh tự làm cho Unity (NEXT-PLAN B-AUD-17): WAV 48 kHz 16 bit mono vào apps/unity/Assets/Audio/Sfx,
// cập nhật apps/unity/Assets/Audio/sample_index.json, ghi scripts/audio/manifest.json (sha256 từng tệp).
//
//   node scripts/audio/generate.mjs            sinh lại mọi tệp, cập nhật index + manifest
//   node scripts/audio/generate.mjs --check    dựng trong bộ nhớ, so sha256 với tệp trên đĩa (không ghi gì); lỗi thì thoát 1
//   node scripts/audio/generate.mjs --only ui_ chỉ dựng các nhóm bắt đầu bằng tiền tố (vẫn giữ mục index của nhóm khác)
//
// Tiếng tổng hợp chỉ cần Node. Biến thể dẫn xuất (derive.mjs) cần ffmpeg để giải mã mp3 nguồn.
// Quy ước: generator sở hữu mọi mục `.wav` trong sample_index.json; mục `.mp3` (Freesound, pnpm sfx) giữ nguyên.
import { createHash } from "node:crypto";
import { existsSync, readFileSync, writeFileSync } from "node:fs";
import { dirname, join, resolve } from "node:path";
import { fileURLToPath } from "node:url";
import { dbToLin, finish, fnv, makeLoop, makeRng, Render, SR } from "./dsp.mjs";
import { DERIVED, transform } from "./derive.mjs";
import { RECIPES as BASE_RECIPES } from "./recipes.mjs";
import { MUSIC_RECIPES } from "./recipes.music.mjs";
import { STEP_RECIPES } from "./recipes.steps.mjs";
import { VEHICLE_GROUPS } from "./vehicles.mjs";
import { decodeMono, encodeWav, ffmpegVersion } from "./wav.mjs";

const HERE = dirname(fileURLToPath(import.meta.url));
const ROOT = resolve(HERE, "../..");
const AUDIO = join(ROOT, "apps/unity/Assets/Audio");
const SFX = join(AUDIO, "Sfx");
const INDEX = join(AUDIO, "sample_index.json");
const MANIFEST = join(HERE, "manifest.json");

const args = process.argv.slice(2);
const check = args.includes("--check");
const onlyIdx = args.indexOf("--only");
const only = onlyIdx >= 0 ? args[onlyIdx + 1] : null;

// Công thức nằm ở nhiều tệp (mỗi mảng việc một tệp recipes.<việc>.mjs, nối vào đây).
const RECIPES = [...BASE_RECIPES, ...STEP_RECIPES, ...MUSIC_RECIPES];

const sha = (buf) => createHash("sha256").update(buf).digest("hex");

/** Dựng mọi tệp: trả về [{ group, id, file, buf, kind, desc, need, seconds }]. */
function buildAll() {
  const out = [];
  for (const R of RECIPES) {
    if (only && !R.group.startsWith(only)) continue;
    for (let i = 0; i < R.count; i++) {
      const seed = fnv(`${R.group}#${i}`);
      const rng = makeRng(seed);
      const r = new Render(R.dur + (R.loop ?? 0), rng);
      R.render(r, rng, i, R.count);
      let x = r.buf;
      if (R.loop) x = makeLoop(x, R.loop);
      // seamless: công thức đã tự dựng đúng một chu kỳ (nhạc nền): giữ nguyên độ dài, không mờ cuối, không chặn DC (sẽ làm gãy mối nối).
      x = finish(x, { peakDb: -1, keepLength: !!(R.loop || R.seamless), fadeMs: R.loop || R.seamless ? 0 : 8, dc: !R.seamless });
      const file = `${R.group}_${R.id}_${i + 1}.wav`;
      out.push({ group: R.group, id: R.id, file, buf: encodeWav([x], { seed }), kind: "synth", desc: R.desc, need: R.need, seconds: x.length / SR });
    }
  }
  const counters = new Map();
  for (const D of DERIVED) {
    if (only && !D.group.startsWith(only)) continue;
    const srcPath = join(SFX, D.from);
    if (!existsSync(srcPath)) throw new Error(`Thiếu tệp nguồn ${D.from}`);
    const src = decodeMono(srcPath);
    let peak = 0;
    for (const v of src) peak = Math.max(peak, Math.abs(v));
    const peakDb = 20 * Math.log10(Math.min(dbToLin(-0.5), peak));
    for (const v of D.v) {
      const key = `${D.group}_${D.id}`;
      const n = (counters.get(key) ?? 0) + 1;
      counters.set(key, n);
      const file = `${key}_v${n}.wav`;
      const seed = fnv(file);
      const x = finish(transform(src, v), { peakDb, keepLength: true, dc: false, fadeMs: 8 });
      const parts = [v.rate !== 1 && v.rate ? `tốc độ ×${v.rate}` : null, v.eq?.length ? `EQ ${v.eq.map((e) => `${e[0]} ${e[1]} Hz ${e[2] > 0 ? "+" : ""}${e[2]} dB`).join(", ")}` : null, v.keep ? `giữ ${Math.round(v.keep * 100)}% độ dài` : null].filter(Boolean).join("; ");
      out.push({ group: D.group, id: D.id, file, buf: encodeWav([x], { seed }), kind: "derived", from: D.from, desc: parts, need: D.need, seconds: x.length / SR });
    }
  }
  return out;
}

/** Ghép mục mới vào index: bỏ mọi mục .wav cũ (của generator), thêm mục mới; nhóm mới nối cuối theo thứ tự dựng. */
function mergeIndex(index, items) {
  const keepWav = only ? (e, group) => !group.startsWith(only) : () => false;
  const next = {};
  for (const [group, list] of Object.entries(index)) {
    // Nhóm của generate-vehicles.mjs: giữ nguyên.
    if (VEHICLE_GROUPS.has(group)) {
      next[group] = list;
      continue;
    }
    const kept = list.filter((e) => !e.file.endsWith(".wav") || keepWav(e, group));
    next[group] = kept;
  }
  for (const it of items) {
    (next[it.group] ??= []).push({ file: it.file, id: it.id });
  }
  for (const g of Object.keys(next)) if (next[g].length === 0) delete next[g];
  return next;
}

const items = buildAll();
const files = new Set(items.map((i) => i.file));
if (files.size !== items.length) throw new Error("Trùng tên tệp sinh ra");

if (check) {
  let bad = 0;
  for (const it of items) {
    const p = join(SFX, it.file);
    if (!existsSync(p)) {
      console.error(`THIẾU  ${it.file}`);
      bad++;
    } else if (sha(readFileSync(p)) !== sha(it.buf)) {
      console.error(`KHÁC   ${it.file}`);
      bad++;
    }
  }
  const index = JSON.parse(readFileSync(INDEX, "utf8"));
  const indexed = Object.entries(index).filter(([g]) => !VEHICLE_GROUPS.has(g)).flatMap(([, l]) => l).filter((e) => e.file.endsWith(".wav")).map((e) => e.file);
  for (const f of indexed) if (!only && !files.has(f)) { console.error(`THỪA TRONG INDEX  ${f}`); bad++; }
  for (const f of files) if (!indexed.includes(f)) { console.error(`CHƯA VÀO INDEX  ${f}`); bad++; }
  console.log(bad ? `${bad} lỗi trên ${items.length} tệp` : `OK: ${items.length} tệp giống hệt bản dựng lại`);
  process.exit(bad ? 1 : 0);
}

let written = 0;
for (const it of items) {
  const p = join(SFX, it.file);
  if (existsSync(p) && sha(readFileSync(p)) === sha(it.buf)) continue;
  writeFileSync(p, it.buf);
  written++;
}
const index = JSON.parse(readFileSync(INDEX, "utf8"));
writeFileSync(INDEX, JSON.stringify(mergeIndex(index, items), null, 2) + "\n");

const manifest = {
  note: "Sinh bởi scripts/audio/generate.mjs. Không sửa tay. Kiểm: node scripts/audio/generate.mjs --check",
  sampleRate: SR,
  bits: 16,
  node: process.version,
  ffmpeg: ffmpegVersion(),
  files: items.map((it) => ({ file: it.file, group: it.group, id: it.id, kind: it.kind, ...(it.from ? { from: it.from } : {}), seconds: Math.round(it.seconds * 1000) / 1000, bytes: it.buf.length, sha256: sha(it.buf) })),
};
if (!only) writeFileSync(MANIFEST, JSON.stringify(manifest, null, 2) + "\n");

const bytes = items.reduce((s, it) => s + it.buf.length, 0);
console.log(`${items.length} tệp (${(bytes / 1048576).toFixed(2)} MB), ghi mới/đổi ${written}; index: ${Object.keys(index).length} → ${Object.keys(mergeIndex(index, items)).length} nhóm`);
