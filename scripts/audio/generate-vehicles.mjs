#!/usr/bin/env node
// Sinh mẫu tiếng phương tiện (NEXT-PLAN B-AUD-4, B-AUD-5): WAV 48 kHz 16 bit mono vào apps/unity/Assets/Audio/Sfx (phẳng: AudioSystemTests tìm Assets/Audio/Sfx/<tệp>),
// cập nhật apps/unity/Assets/Audio/sample_index.json (chỉ các nhóm của vehicles.mjs), ghi scripts/audio/manifest-vehicles.json.
//
//   node scripts/audio/generate-vehicles.mjs            sinh lại, cập nhật index + manifest
//   node scripts/audio/generate-vehicles.mjs --check    dựng trong bộ nhớ, so sha256 với tệp trên đĩa; lỗi thì thoát 1
//
// Tách khỏi generate.mjs để việc song song không đụng nhau; generate.mjs giữ nguyên mục index của các nhóm này (VEHICLE_GROUPS).
import { createHash } from "node:crypto";
import { existsSync, readFileSync, writeFileSync } from "node:fs";
import { dirname, join, resolve } from "node:path";
import { fileURLToPath } from "node:url";
import { finish, fnv, makeRng, SR } from "./dsp.mjs";
import { renderVehicle, VEHICLE_RECIPES } from "./vehicles.mjs";
import { encodeWav } from "./wav.mjs";

const HERE = dirname(fileURLToPath(import.meta.url));
const ROOT = resolve(HERE, "../..");
const AUDIO = join(ROOT, "apps/unity/Assets/Audio");
const OUT = join(AUDIO, "Sfx");
const INDEX = join(AUDIO, "sample_index.json");
const MANIFEST = join(HERE, "manifest-vehicles.json");
const check = process.argv.includes("--check");

const sha = (buf) => createHash("sha256").update(buf).digest("hex");

function buildAll() {
  const out = [];
  for (const R of VEHICLE_RECIPES) {
    for (let i = 0; i < R.count; i++) {
      const seed = fnv(`${R.group}#${i}`);
      const rng = makeRng(seed);
      const raw = renderVehicle(R, rng, i, seed);
      // Vòng lặp: bỏ DC bằng trừ trung bình (lọc cao IIR sẽ phá tính tuần hoàn của đầu/đuôi).
      if (R.loop) {
        let mean = 0;
        for (let k = 0; k < raw.length; k++) mean += raw[k];
        mean /= raw.length;
        for (let k = 0; k < raw.length; k++) raw[k] -= mean;
      }
      const x = finish(raw, { peakDb: -1, keepLength: !!R.loop, fadeMs: R.loop ? 0 : 8, dc: !R.loop });
      const file = `${R.group}_${R.id}_${i + 1}.wav`;
      out.push({ group: R.group, id: R.id, file, buf: encodeWav([x], { seed }), desc: R.desc, need: R.need, seconds: x.length / SR, loop: !!R.loop });
    }
  }
  return out;
}

const items = buildAll();
const groups = new Set(items.map((i) => i.group));

if (check) {
  let bad = 0;
  for (const it of items) {
    const p = join(OUT, it.file);
    if (!existsSync(p)) {
      console.error(`THIẾU  ${it.file}`);
      bad++;
    } else if (sha(readFileSync(p)) !== sha(it.buf)) {
      console.error(`KHÁC   ${it.file}`);
      bad++;
    }
  }
  const index = JSON.parse(readFileSync(INDEX, "utf8"));
  for (const it of items) {
    if (!(index[it.group] ?? []).some((e) => e.file === it.file && e.id === it.id)) {
      console.error(`CHƯA VÀO INDEX  ${it.file}`);
      bad++;
    }
  }
  console.log(bad ? `${bad} lỗi trên ${items.length} tệp` : `OK: ${items.length} tệp giống hệt bản dựng lại`);
  process.exit(bad ? 1 : 0);
}

let written = 0;
for (const it of items) {
  const p = join(OUT, it.file);
  if (existsSync(p) && sha(readFileSync(p)) === sha(it.buf)) continue;
  writeFileSync(p, it.buf);
  written++;
}

const index = JSON.parse(readFileSync(INDEX, "utf8"));
for (const g of groups) delete index[g];
for (const it of items) (index[it.group] ??= []).push({ file: it.file, id: it.id });
writeFileSync(INDEX, JSON.stringify(index, null, 2) + "\n");

const manifest = {
  note: "Sinh bởi scripts/audio/generate-vehicles.mjs. Không sửa tay. Kiểm: node scripts/audio/generate-vehicles.mjs --check",
  sampleRate: SR,
  bits: 16,
  node: process.version,
  files: items.map((it) => ({ file: it.file, group: it.group, id: it.id, loop: it.loop, seconds: Math.round(it.seconds * 1000) / 1000, bytes: it.buf.length, sha256: sha(it.buf), need: it.need, desc: it.desc })),
};
writeFileSync(MANIFEST, JSON.stringify(manifest, null, 2) + "\n");

const bytes = items.reduce((s, it) => s + it.buf.length, 0);
console.log(`${items.length} tệp (${(bytes / 1048576).toFixed(2)} MB), ghi mới/đổi ${written}; ${groups.size} nhóm vào index`);
