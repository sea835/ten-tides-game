// Sinh vector đối chiếu cho Core/Audio/GunSound*.cs: apps/unity/CoreTests~/Vectors/gunSound.json. Chạy tay:
// `npx tsx scripts/unity/vectors/gunSound.ts` (không nằm trong package.json). Chạy hai lần phải ra cùng tệp.
//
// guns.ts không xuất bảng và công thức (PROFILES, sharpen, blastFor, hash, GUN_SAMPLE, phần tính mức trong playGunshot và
// playBulletWhiz) và còn kéo theo Web Audio, nên script cắt nguyên văn các đoạn đó từ apps/client/src/game/sound/guns.ts
// (neo bằng chuỗi, phải duy nhất), bỏ kiểu bằng esbuild rồi chạy với đồ giả: audio.listener ở gốc, yaw 0; acousticAt trả
// môi trường cho trước; Math.random trả lần lượt số cho trước (kiểm đúng số lần gọi). Đổi guns.ts thì chạy lại script; neo
// hỏng thì script báo lỗi thay vì ra vector sai.
import { readFileSync, writeFileSync } from "node:fs";
import { createRequire } from "node:module";
import { dirname, join, resolve } from "node:path";
import { fileURLToPath } from "node:url";
import { CRACK_RANGE, ENV_SHAPE, MAX_SOUND_DELAY, SNAP_RANGE, SPEED_OF_SOUND, WHIZ_RANGE, echoTaps } from "../../../apps/client/src/game/sound/acoustics.ts";
import { STREAK_WEAPONS, WEAPON, WEAPONS } from "../../../packages/content/src/battleItems.ts";

const REPO_ROOT = resolve(dirname(fileURLToPath(import.meta.url)), "../../..");
const OUT = join(REPO_ROOT, "apps/unity/CoreTests~/Vectors/gunSound.json");
const SRC = readFileSync(join(REPO_ROOT, "apps/client/src/game/sound/guns.ts"), "utf8");

// PRNG mulberry32, hạt cố định.
function rng(seed: number): () => number {
  let a = seed >>> 0;
  return () => {
    a = (a + 0x6d2b79f5) >>> 0;
    let t = a;
    t = Math.imul(t ^ (t >>> 15), t | 1);
    t ^= t + Math.imul(t ^ (t >>> 7), t | 61);
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}
const R = rng(20261210);
const num = (lo: number, hi: number) => lo + R() * (hi - lo);
const pick = <T,>(xs: readonly T[]): T => xs[Math.floor(R() * xs.length)]!;

/** Đoạn từ dòng chứa `start` tới hết dòng chứa `end` trong `src` (cả hai phải duy nhất trong `src`). */
function lines(src: string, start: string, end: string): string {
  const i = src.indexOf(start);
  if (i < 0 || src.indexOf(start, i + 1) >= 0) throw new Error(`neo đầu không duy nhất: "${start}"`);
  const from = src.lastIndexOf("\n", i) + 1;
  const j = src.indexOf(end, i);
  if (j < 0 || src.indexOf(end, j + 1) >= 0) throw new Error(`neo cuối không duy nhất: "${end}"`);
  const to = src.indexOf("\n", j);
  return src.slice(from, to === -1 ? undefined : to);
}
/** Khối top-level từ `start` tới `close` đầu tiên. */
function topLevel(start: string, close = "\n}\n"): string {
  const i = SRC.indexOf(start);
  if (i < 0 || SRC.indexOf(start, i + 1) >= 0) throw new Error(`không thấy (hoặc trùng) "${start}"`);
  const end = SRC.indexOf(close, i);
  return SRC.slice(i, end + close.length);
}
/** Một dòng khớp regex (phải có đúng một). */
function line(re: RegExp): string {
  const all = SRC.match(new RegExp(re.source, "g"));
  if (!all || all.length !== 1) throw new Error(`regex không khớp đúng một dòng: ${re}`);
  return all[0];
}
function transpile(body: string): string {
  const esbuild = createRequire(join(REPO_ROOT, "node_modules/tsx/package.json"))("esbuild") as typeof import("esbuild");
  return esbuild.transformSync(body.replace(/export /g, ""), { loader: "ts" }).code;
}
/** Chạy `fn` với Math.random trả lần lượt `draws`, kiểm đã dùng đủ (trừ khi `fn` thoát sớm vì ngoài tầm: không dùng số nào). */
function withDraws<T>(draws: number[], fn: () => T): T {
  const orig = Math.random;
  let i = 0;
  Math.random = () => {
    if (i >= draws.length) throw new Error(`hết số ngẫu nhiên: cần nhiều hơn ${draws.length}`);
    return draws[i++]!;
  };
  try {
    const out = fn();
    if (i !== draws.length && !(i === 0 && out === undefined)) throw new Error(`dùng ${i}/${draws.length} số ngẫu nhiên, lệch thứ tự gọi`);
    return out;
  } finally {
    Math.random = orig;
  }
}

// ---------------------------------------------------------------------------- các đoạn cắt từ guns.ts

const GUNSHOT = topLevel("export const playGunshot = safe(", "\n});\n");
const WHIZ = topLevel("export const playBulletWhiz = safe(", "\n});\n");

const TABLES = [
  line(/const rand = [^\n]+/),
  line(/const clamp = [^\n]+/),
  topLevel("function spatial("),
  topLevel("const PROFILES: Record<", "\n};\n"),
  line(/const AR_762: [^\n]+/),
  line(/const PISTOL_BIG: [^\n]+/),
  topLevel("function sharpen("),
  topLevel("function blastFor("),
  topLevel("function hash("),
  line(/const GUN_LOUDNESS = [^;]+;/),
  topLevel("const GUN_SAMPLE: Record<", "\n};\n"),
  line(/const DISTANT_SAMPLE = [^;]+;/),
].join("\n");

// playGunshot dòng 830–837: súng, hồ sơ, spatial (có `return;` khi ngoài tầm), d.
const HEAD = lines(GUNSHOT, "const def = WEAPON.get(weaponId);", "const d = sp?.d ?? 0;");
// Dòng 838–856: cao độ, độ to, liên thanh, phần thẳng, phần khô, môi trường, đuôi, hồi âm.
const LEVELS = lines(GUNSHOT, "const heavy = clamp((damage - 30) / 70, 0, 1);", "const reverb = E.reverb * P.rev");
// Dòng 862: cao độ bản ghi.
const REC_RATE = lines(GUNSHOT, "const recRate = rand(0.97, 1.03)", "const recRate = rand(0.97, 1.03)");
// Dòng 866–867: mức phát bản ghi (gần / xa / giảm thanh).
const REC_LEVEL = /v\.buffer\(0, rec\.buf, recRate, (.+)\);/.exec(lines(GUNSHOT, "v.buffer(0, rec.buf, recRate,", "v.buffer(0, rec.buf, recRate,"))![1]!;
// Dòng 880–885: thump trong 40 m (đổi `const thump` thành gán cho biến ngoài).
const THUMP = lines(GUNSHOT, "const near = local ? 1 : clamp(1 - d / 40, 0, 1);", "const thump = dryLevel * weight")
  .replace("const thump =", "thump =") + "\n}";
// Dòng 893: lọc đuôi; 895: mức đuôi dựng (tham số thứ 4 của v.buffer).
const TAIL_CUT = lines(GUNSHOT, "const tailCut = Math.min(E.cut", "const tailCut = Math.min(E.cut");
const TAIL_BUF = /v\.buffer\(0\.004, pick\(bank\.tail\), Math\.sqrt\(rate\), (.+), tail\);/.exec(GUNSHOT)![1]!;
// Dòng 901: mức gốc phản xạ; 909–913: hệ số dội vách; 915: điều kiện dội đồi.
const ROOM = lines(GUNSHOT, "const roomLevel = dryLevel", "const roomLevel = dryLevel");
const SLAP_MAX = /echoTaps\(env\.walls, L\.yaw, E\.slap, (.+?)\);/.exec(GUNSHOT)![1]!;
const SLAP_CUT = /v\.branch\(Math\.min\(tailCut, (.+?)\), tap\.pan\)/.exec(GUNSHOT)![1]!;
const SLAP_SCALE = /roomLevel \* tap\.gain \* (\(local \? 1 : Math\.min\(1, 0\.4 \+ d \/ 60\)\))/.exec(GUNSHOT)![1]!;
const HILL = /if \((d > 110 && E\.hold === Infinity && \(.+?\))\) \{/.exec(GUNSHOT)![1]!;
const HILL_LEVEL = /v\.buffer\(rand\(0\.35, 0\.7\), pick\(bank\.tail\), Math\.sqrt\(rate\) \* 0\.85, (.+?), tail\);/.exec(GUNSHOT)![1]!;

// playBulletWhiz dòng 1252–1260 và hai dòng mach (1271), whizz (1284).
const WHIZ_HEAD = lines(WHIZ, "const sp = spatial(at, 30, 3);", "const level = (supersonic ?");
const MACH = lines(WHIZ, "const mach = clamp((velocity - SPEED_OF_SOUND) / 450", "const mach = clamp((velocity - SPEED_OF_SOUND) / 450");
const WHIZZ = lines(WHIZ, "const whizz = (supersonic ?", "const whizz = (supersonic ?");

const CTX = `
const audio = { listener: { x: 0, y: 0, z: 0, yaw: 0 } };
${TABLES}
function gunMix(weaponId, at, local, suppressed, envKind, wantBurst) {
  const acousticAt = () => ({ kind: envKind, walls: [] });
  const ctx = { currentTime: 100 };
  let lastLocalShot = wantBurst ? 99.9 : -10;
  const rec = { distant: false };
  ${HEAD}
  ${LEVELS}
  ${REC_RATE}
  rec.distant = !suppressed && d > DISTANT_SAMPLE;
  const recLevel = ${REC_LEVEL};
  let thump = 0;
  ${THUMP}
  ${TAIL_CUT}
  const tailBufLevel = ${TAIL_BUF};
  ${ROOM}
  const slapMax = ${SLAP_MAX};
  const slapCut = Math.min(tailCut, ${SLAP_CUT});
  const slapScale = ${SLAP_SCALE};
  const hill = ${HILL};
  const hillLevel = ${HILL_LEVEL};
  return { gain: sp ? sp.gain : 1, d, burst, heavy, rate, loud, direct, dryLevel, tailLevel, reverb, recRate,
    recDistant: rec.distant, recLevel, near, thump, tailCut, tailBufLevel, roomLevel, slapMax, slapCut, slapScale, hill, hillLevel };
}
function whizMix(at, miss, delay, velocity, supersonic) {
  ${WHIZ_HEAD}
  ${MACH}
  ${WHIZZ}
  return { gain: sp.gain, level, near, crackNear, snap, whizzes, mach, whizz };
}
return { PROFILES, blastFor, hash, GUN_SAMPLE, GUN_LOUDNESS, DISTANT_SAMPLE, spatial, gunMix, whizMix };
`;

type Dict = Record<string, unknown>;
const lib = new Function("WEAPON", "ENV_SHAPE", "SPEED_OF_SOUND", "MAX_DELAY", "SNAP_RANGE", "WHIZ_RANGE", "CRACK_RANGE", "echoTaps", transpile(CTX))(
  WEAPON, ENV_SHAPE, SPEED_OF_SOUND, MAX_SOUND_DELAY, SNAP_RANGE, WHIZ_RANGE, CRACK_RANGE, echoTaps,
) as {
  PROFILES: Dict;
  blastFor: (cls: string, ammo: string | undefined, damage: number) => Dict;
  hash: (s: string) => number;
  GUN_SAMPLE: Dict;
  GUN_LOUDNESS: number;
  DISTANT_SAMPLE: number;
  spatial: (at: { x: number; y: number; z: number }, range: number, ref?: number) => { d: number; gain: number } | null;
  gunMix: (id: string, at: { x: number; y: number; z: number }, local: boolean, suppressed: boolean, env: string, burst: boolean) => Dict | undefined;
  whizMix: (at: { x: number; y: number; z: number }, miss: number, delay: number, velocity: number, supersonic: boolean) => Dict | undefined;
};

// ---------------------------------------------------------------------------- vector

const ALL = [...WEAPONS, ...STREAK_WEAPONS];
const ENVS = ["open", "hilltop", "forest", "urban", "indoor"] as const;

const weapons = ALL.map((d) => ({ id: d.id, cls: d.class, ammo: d.ammo ?? null, damage: d.damage, hash: lib.hash(d.id), blast: lib.blastFor(d.class, d.ammo, d.damage) }));
const hashExtra = ["", "a", "Ten Tides", "m416", "ÁKM-ư", "x".repeat(40)].map((s) => ({ s, h: lib.hash(s) }));

const spatialCases: unknown[] = [];
for (let i = 0; i < 40; i++) {
  const at = { x: num(-400, 400), y: num(-30, 30), z: num(-400, 400) };
  const range = pick([345, 402.5, 437, 517.5, 575, 100.625]);
  const sp = lib.spatial(at, range, 32);
  spatialCases.push({ at: [at.x, at.y, at.z], range, out: sp ? { d: sp.d, gain: sp.gain } : null });
}

const mixCases: unknown[] = [];
for (let i = 0; i < 260; i++) {
  const def = pick(ALL);
  const local = i % 5 === 0;
  const suppressed = i % 7 === 3;
  const env = pick(ENVS);
  const burst = local && i % 2 === 0;
  const far = i % 3 === 0 ? num(100, 600) : num(0.5, 120);
  const ang = num(0, Math.PI * 2);
  const at = { x: Math.cos(ang) * far, y: num(-15, 15), z: Math.sin(ang) * far };
  const draws = [R(), R(), R()];
  const out = withDraws(draws, () => lib.gunMix(def.id, at, local, suppressed, env, burst));
  mixCases.push({ id: def.id, cls: def.class, damage: def.damage, at: [at.x, at.y, at.z], local, suppressed, env, burst, draws, out: out ?? null });
}

const whizCases: unknown[] = [];
for (let i = 0; i < 80; i++) {
  const miss = i % 4 === 0 ? num(0, 1.2) : num(0, 14);
  const ang = num(0, Math.PI * 2);
  const at = { x: Math.cos(ang) * miss, y: 0, z: Math.sin(ang) * miss };
  const velocity = pick([280, 340, 360, 380, 715, 880, 900, 945]);
  const supersonic = velocity > SPEED_OF_SOUND && i % 6 !== 1;
  const out = lib.whizMix(at, miss, 0, velocity, supersonic);
  whizCases.push({ at: [at.x, at.y, at.z], miss, velocity, supersonic, out: out ?? null });
}

const doc = {
  source: "apps/client/src/game/sound/guns.ts",
  consts: { gunLoudness: lib.GUN_LOUDNESS, distantSample: lib.DISTANT_SAMPLE },
  profiles: lib.PROFILES,
  gunSample: lib.GUN_SAMPLE,
  weapons,
  hashExtra,
  spatial: spatialCases,
  mix: mixCases,
  whiz: whizCases,
};
const counts = { weapons: weapons.length, hash: hashExtra.length, spatial: spatialCases.length, mix: mixCases.length, whiz: whizCases.length };
(doc as Record<string, unknown>).count = Object.values(counts).reduce((a, b) => a + b, 0);

writeFileSync(OUT, JSON.stringify(doc, null, 1) + "\n");
console.log(`ghi ${OUT}`);
console.log(JSON.stringify(counts));
