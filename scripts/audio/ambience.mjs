#!/usr/bin/env node
// Sinh mẫu nền môi trường tự làm (NEXT-PLAN B-AUD-10; CC0 vì tự làm): WAV 48 kHz 16 bit mono vào
// apps/unity/Assets/Audio/Sfx/ambience. Không đụng sample_index.json: AmbienceController tìm mẫu theo tiền tố tên tệp
// trong SampleLibrary (AudioLibrarySync gom mọi clip dưới Assets/Audio/Sfx, kể cả thư mục con).
//
//   node scripts/audio/ambience.mjs           sinh lại, ghi scripts/audio/ambience-manifest.json (sha256 từng tệp)
//   node scripts/audio/ambience.mjs --check   dựng trong bộ nhớ, so sha256 với tệp trên đĩa; lỗi thì thoát 1
//
// Tên tệp: one_* là tiếng lẻ (DecompressOnLoad theo AudioSfxPostprocessor), amb_* là vòng lặp (Streaming).
import { createHash } from "node:crypto";
import { existsSync, mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { dirname, join, resolve } from "node:path";
import { fileURLToPath } from "node:url";
import { biquadInPlace, finish, fnv, makeLoop, makeRng, Render, SR } from "./dsp.mjs";
import { encodeWav } from "./wav.mjs";

const HERE = dirname(fileURLToPath(import.meta.url));
const ROOT = resolve(HERE, "../..");
const OUT = join(ROOT, "apps/unity/Assets/Audio/Sfx/ambience");
const MANIFEST = join(HERE, "ambience-manifest.json");
const check = process.argv.includes("--check");
const sha = (buf) => createHash("sha256").update(buf).digest("hex");

/** Tiếng vang ngoài trời thưa: vài tiếng dội nhỏ dần, tối dần (chim trong rừng, hải âu trên vách). */
function outdoorTail(r, taps) {
  const dry = r.buf.slice();
  for (const [delay, gain, lp] of taps) {
    const wet = dry.slice();
    biquadInPlace(wet, "lowpass", lp, 0.7);
    r.mix(wet, gain, delay);
  }
  return r;
}

// ---------------------------------------------------------------------------- chim (chim sáng, chim ngày)

/**
 * Một câu hót. Kiểu theo biến thể: 0 huýt xuống, 1 láy (trill), 2 hai nốt lặp, 3 chuỗi chíp lên, 4 líu lo dài.
 * Gốc là tiếng chim tổng hợp của web (sound/Soundscape.tsx dòng 631–641: 2–4 nốt sine 1,8–3,4 kHz, trượt cao độ,
 * tắt trong 90 ms), ở đây thêm láy, vibrato nhanh và tiếng dội.
 */
function bird(r, rng, i) {
  const base = rng.range(2200, 3600);
  const style = i % 5;
  let t = 0.02;
  const note = (f, fEnd, dur, peak) => {
    r.tone(t, { freq: f, freqEnd: fEnd, attack: Math.min(0.01, dur * 0.25), decay: dur, peak });
    // Bậc hai rất nhỏ cho tiếng "trong".
    r.tone(t, { freq: f * 2, freqEnd: fEnd * 2, attack: Math.min(0.01, dur * 0.25), decay: dur * 0.6, peak: peak * 0.08 });
  };
  switch (style) {
    case 0: {
      for (let k = 0; k < 3; k++) {
        const f = base * rng.range(1.0, 1.15);
        note(f, f * rng.range(0.55, 0.7), rng.range(0.12, 0.18), 0.8);
        t += rng.range(0.16, 0.22);
      }
      break;
    }
    case 1: {
      const n = rng.int(10, 18);
      const f = base * 1.1;
      for (let k = 0; k < n; k++) {
        note(f * (1 + 0.03 * Math.sin(k)), f * 0.85, 0.03, 0.6 + 0.3 * Math.sin((k / n) * Math.PI));
        t += rng.range(0.038, 0.05);
      }
      break;
    }
    case 2: {
      const hi = base * 1.05;
      const lo = hi * rng.range(0.72, 0.8);
      for (let k = 0; k < rng.int(2, 3); k++) {
        note(hi, hi * 0.97, 0.14, 0.8);
        t += 0.17;
        note(lo, lo * 0.96, 0.18, 0.7);
        t += rng.range(0.32, 0.45);
      }
      break;
    }
    case 3: {
      const n = rng.int(4, 7);
      for (let k = 0; k < n; k++) {
        const f = base * (0.8 + 0.08 * k) * rng.range(0.97, 1.03);
        note(f * 0.8, f * 1.25, rng.range(0.05, 0.07), 0.7);
        t += rng.range(0.09, 0.13);
      }
      break;
    }
    default: {
      const n = rng.int(12, 20);
      for (let k = 0; k < n; k++) {
        const f = base * rng.range(0.75, 1.35);
        const up = rng() < 0.5;
        note(f, up ? f * rng.range(1.1, 1.4) : f * rng.range(0.6, 0.85), rng.range(0.035, 0.08), rng.range(0.4, 0.85));
        t += rng.range(0.06, 0.11);
      }
    }
  }
  r.filter("highpass", 900, 0.7);
  return outdoorTail(r, [[0.09, 0.18, 5000], [0.21, 0.1, 3500], [0.37, 0.05, 2500]]);
}

// ---------------------------------------------------------------------------- hải âu

/** Tiếng kêu "kee-ow" của hải âu: sóng răng cưa trượt lên rồi xuống, lọc dải mũi 1,2–2,6 kHz, 1–3 tiếng. */
function gull(r, rng) {
  const calls = rng.int(1, 3);
  let t = 0.02;
  for (let k = 0; k < calls; k++) {
    const f0 = rng.range(620, 760);
    const peak = rng.range(1.4, 1.6) * f0;
    const up = rng.range(0.05, 0.08);
    const down = rng.range(0.22, 0.32);
    const b = r.branch();
    b.tone(t, { type: "sawtooth", freq: f0, freqEnd: peak, attack: 0.02, decay: up, peak: 0.5 });
    b.tone(t + up * 0.8, { type: "sawtooth", freq: peak, freqEnd: f0 * 0.85, attack: 0.01, decay: down, peak: 0.6 });
    b.filter("bandpass", rng.range(1500, 1900), 1.6).filter("peaking", 2600, 2, 6);
    b.saturate(1.5);
    r.mix(b, 1);
    t += up + down + rng.range(0.08, 0.2);
  }
  r.filter("highpass", 400, 0.7);
  return outdoorTail(r, [[0.15, 0.2, 3000], [0.33, 0.1, 2200]]);
}

// ---------------------------------------------------------------------------- tiếng phòng

/**
 * Không khí trong nhà/hầm (im lặng không "chết"): ồn nâu rất trầm (gió lùa qua nhà, phố xa) + chút xì cao rất nhỏ,
 * dao động chậm. Vòng lặp 10 s (nối đầu–cuối 1 s).
 */
function roomTone(r, rng) {
  const n = r.buf.length;
  let last = 0;
  const low = new Float32Array(n);
  const hiss = new Float32Array(n);
  for (let i = 0; i < n; i++) {
    const w = rng() * 2 - 1;
    last = (last + 0.02 * w) / 1.02;
    low[i] = last * 3.5;
    hiss[i] = rng() * 2 - 1;
  }
  biquadInPlace(low, "lowpass", 220, 0.7);
  biquadInPlace(low, "highpass", 35, 0.7);
  biquadInPlace(hiss, "bandpass", 3500, 0.5);
  const p1 = rng.range(0, 6.28);
  const p2 = rng.range(0, 6.28);
  for (let i = 0; i < n; i++) {
    const s = i / SR;
    const swell = 0.8 + 0.2 * Math.sin(2 * Math.PI * 0.09 * s + p1) * Math.sin(2 * Math.PI * 0.037 * s + p2);
    r.buf[i] = low[i] * swell + hiss[i] * 0.012;
  }
  return r;
}

const RECIPES = [
  { file: "one_bird", count: 10, dur: 2.6, render: bird, desc: "Chim hót lẻ: huýt xuống, láy, hai nốt, chíp lên, líu lo (chim sáng / chim ngày)" },
  { file: "one_gull", count: 4, dur: 1.6, render: gull, desc: "Hải âu kêu 1–3 tiếng gần bờ biển" },
  { file: "amb_roomtone", count: 1, dur: 11, loop: 1, render: roomTone, desc: "Tiếng phòng/hầm: ồn nâu trầm dao động chậm, vòng lặp 10 s" },
];

function buildAll() {
  const out = [];
  for (const R of RECIPES) {
    for (let i = 0; i < R.count; i++) {
      const file = `${R.file}_${i + 1}.wav`;
      const seed = fnv(`ambience/${file}`);
      const rng = makeRng(seed);
      const r = new Render(R.dur, rng);
      R.render(r, rng, i, R.count);
      let x = r.buf;
      if (R.loop) x = makeLoop(x, R.loop);
      x = finish(x, { peakDb: R.loop ? -6 : -1, keepLength: !!R.loop, fadeMs: R.loop ? 0 : 20 });
      out.push({ file, buf: encodeWav([x], { seed }), desc: R.desc, seconds: x.length / SR });
    }
  }
  return out;
}

const items = buildAll();
if (check) {
  let bad = 0;
  for (const it of items) {
    const p = join(OUT, it.file);
    if (!existsSync(p)) { console.error(`THIẾU  ${it.file}`); bad++; }
    else if (sha(readFileSync(p)) !== sha(it.buf)) { console.error(`KHÁC   ${it.file}`); bad++; }
  }
  console.log(bad ? `${bad} lỗi trên ${items.length} tệp` : `OK: ${items.length} tệp giống hệt bản dựng lại`);
  process.exit(bad ? 1 : 0);
}

mkdirSync(OUT, { recursive: true });
let written = 0;
for (const it of items) {
  const p = join(OUT, it.file);
  if (existsSync(p) && sha(readFileSync(p)) === sha(it.buf)) continue;
  writeFileSync(p, it.buf);
  written++;
}
const manifest = {
  note: "Sinh bởi scripts/audio/ambience.mjs (CC0, tự làm). Không sửa tay. Kiểm: node scripts/audio/ambience.mjs --check",
  sampleRate: SR,
  bits: 16,
  node: process.version,
  files: items.map((it) => ({ file: `ambience/${it.file}`, desc: it.desc, seconds: Math.round(it.seconds * 1000) / 1000, bytes: it.buf.length, sha256: sha(it.buf) })),
};
writeFileSync(MANIFEST, JSON.stringify(manifest, null, 2) + "\n");
const bytes = items.reduce((s, it) => s + it.buf.length, 0);
console.log(`${items.length} tệp (${(bytes / 1048576).toFixed(2)} MB), ghi mới/đổi ${written}`);
