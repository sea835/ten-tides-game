// Sinh vector đối chiếu cho Core/Fire (C#): chạy đoạn mã TS gốc với đầu vào cố định (PRNG hạt giống cố định) rồi ghi
// apps/unity/CoreTests~/Vectors/fire.json. Không nằm trong package.json: chạy tay `npx tsx scripts/unity/vectors/fire.ts`.
//
// Cách làm: các hàm trong Shooter.tsx nằm trong closure của React (useFrame), không import được. Script cắt đúng đoạn
// dòng cần (neo bằng chuỗi duy nhất, in ra lỗi nếu không thấy), bọc thành hàm, bỏ kiểu bằng esbuild (tsx đi kèm) rồi chạy.
// Math.random được thay bằng dãy số cố định theo thứ tự gọi, nên bên C# truyền đúng dãy đó vào `rand`.
// Phần nào không cắt được (dò tường, aim vật lý, nhánh trừ đạn của server) thì kiểm tay trong CoreTests~/FireTests.cs.
import { readFileSync, writeFileSync, mkdirSync } from "node:fs";
import { createRequire } from "node:module";
import { dirname, join, resolve } from "node:path";
import { fileURLToPath } from "node:url";
import { WEAPON, WEAPONS, STREAK_WEAPONS, falloff, weaponDrop, withAttachments, adsTime, type WeaponDef } from "../../../packages/content/src/battleItems.ts";
import { LEAN, rayBody, checkBodyPoint, leanShift, proneParts, type BodyPose } from "../../../packages/content/src/squad.ts";

const REPO_ROOT = resolve(dirname(fileURLToPath(import.meta.url)), "../../..");
const OUT = join(REPO_ROOT, "apps/unity/CoreTests~/Vectors/fire.json");
const SHOOTER = join(REPO_ROOT, "apps/client/src/game/battle/Shooter.tsx");
// three chỉ có bản CJS trong node_modules của client: lấy đúng Vector3 mà Shooter dùng.
const { Vector3 } = createRequire(join(REPO_ROOT, "apps/client/package.json"))("three") as typeof import("three");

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
const R = rng(20260613);
const pick = <T,>(xs: readonly T[]): T => xs[Math.floor(R() * xs.length)]!;
const int = (lo: number, hi: number) => lo + Math.floor(R() * (hi - lo + 1));
const num = (lo: number, hi: number) => lo + R() * (hi - lo);

const ALL: WeaponDef[] = [...WEAPONS, ...STREAK_WEAPONS];
const byId = (id: string): WeaponDef => {
  const d = WEAPON.get(id);
  if (!d) throw new Error(`không có súng ${id}`);
  return d;
};

const SRC = readFileSync(SHOOTER, "utf8");

/** Đoạn từ dòng chứa `start` tới hết dòng chứa `end` (cả hai phải duy nhất). */
function lines(start: string, end: string): string {
  const i = SRC.indexOf(start);
  if (i < 0 || SRC.indexOf(start, i + 1) >= 0) throw new Error(`neo đầu không duy nhất: "${start}"`);
  const from = SRC.lastIndexOf("\n", i) + 1;
  const j = SRC.indexOf(end, i);
  if (j < 0 || SRC.indexOf(end, j + 1) >= 0) throw new Error(`neo cuối không duy nhất: "${end}"`);
  const to = SRC.indexOf("\n", j);
  return SRC.slice(from, to === -1 ? undefined : to);
}
/** Hàm top-level từ `start` tới "\n}\n" đầu tiên (đủ cho function / const object). */
function topLevel(start: string, close = "\n}\n"): string {
  const i = SRC.indexOf(start);
  if (i < 0) throw new Error(`không thấy "${start}"`);
  const end = SRC.indexOf(close, i);
  return SRC.slice(i, end + close.length);
}

/** Bỏ kiểu và `export`, đổi `return;` ngoài ý muốn không có: đoạn cắt đã là JS hợp lệ sau esbuild. */
function transpile(body: string): string {
  const esbuild = createRequire(join(REPO_ROOT, "node_modules/tsx/package.json"))("esbuild") as typeof import("esbuild");
  return esbuild.transformSync(body.replace(/export /g, ""), { loader: "ts" }).code;
}

/** Chạy `fn` với Math.random trả lần lượt các giá trị `draws`, và kiểm tra đã dùng đúng số lượng. */
function withDraws<T>(draws: number[], fn: () => T): T {
  const orig = Math.random;
  let i = 0;
  Math.random = () => {
    if (i >= draws.length) throw new Error(`hết số ngẫu nhiên: cần nhiều hơn ${draws.length}`);
    return draws[i++]!;
  };
  try {
    const out = fn();
    if (i !== draws.length) throw new Error(`dùng ${i}/${draws.length} số ngẫu nhiên, lệch thứ tự gọi`);
    return out;
  } finally {
    Math.random = orig;
  }
}

// ---- Các đoạn cắt từ Shooter.tsx ----
const recoilBlocks = [
  // RECOIL_SCALE, weaponSeed, recoilFor: giống scripts/unity/vectors/weapons.ts.
  /const RECOIL_SCALE = [^;]+;/.exec(SRC)![0],
  topLevel("function weaponSeed("),
  topLevel("export function recoilFor("),
];
const PUNCH_BLOCK = topLevel("const PUNCH: Record<", "\n};\n");
const SPREAD_BLOCK = lines("const adsK = stance.adsT", "stance.spread = spread + bloom.current;");
const ADS_BLOCK = lines("const adsDur = def ? adsTime(def) : 0.2;", "stance.adsT = wantAim ?");
const BLOOM_DECAY_LINE = lines("bloom.current = Math.max(0, bloom.current - dt * 0.03);", "bloom.current = Math.max(0, bloom.current - dt * 0.03);");
const BLOOM_SHOT_LINE = lines("bloom.current = Math.min(def.hipSpread, bloom.current + def.recoil * 0.25);", "bloom.current = Math.min(def.hipSpread, bloom.current + def.recoil * 0.25);");
const RECOIL_FRAME_BLOCK = lines("const take = 1 - Math.exp(-dt / 0.035);", "recoil.kick = Math.max(0, recoil.kick - dt * 5);");
// Dòng 876–885: hướng một viên. Thay `rays.push` bằng `return` để lấy hướng ra.
const PELLET_BLOCK = lines("d.copy(p).sub(muzzle).normalize();", "rays.push([d.x, d.y, d.z]);").replace("rays.push([d.x, d.y, d.z]);", "return [d.x, d.y, d.z];");
// Dòng 843–845: đầu nòng (chưa tới bước kéo về tường).
const MUZZLE_BLOCK = lines("let muzzle = first", "addScaledVector(fwd, stance.prone ? 1.35 : 0.75);");
// Dòng 1056–1073: giật một phát (từ recoilFor tới bloom sau phát).
const SHOT_KICK_BLOCK = lines("const raw = recoilFor(def, recoil.shot, stance);", "bloom.current = Math.min(def.hipSpread, bloom.current + def.recoil * 0.25);");

const CTX_SRC = [
  ...recoilBlocks,
  PUNCH_BLOCK,
  `function spreadFrame(def, stance, recoil, bloom, gun, withAttachments) {\n if (def) {\n${SPREAD_BLOCK}\n }\n return stance.spread;\n}`,
  `function adsFrame(def, stance, wantAim, dt, adsTime) {\n${ADS_BLOCK}\n return stance.adsT;\n}`,
  `function bloomDecay(bloom, dt) {\n${BLOOM_DECAY_LINE}\n return bloom.current;\n}`,
  `function bloomShot(def, bloom) {\n${BLOOM_SHOT_LINE}\n return bloom.current;\n}`,
  `function pelletJitter(d, p, muzzle, right, stance, def, lift) {\n${PELLET_BLOCK}\n}`,
  `function updateRecoilFrame(dt, now, recoil, look, gun, WEAPON, clampPitch) {\n${RECOIL_FRAME_BLOCK}\n}`,
  `function shotKickFrame(def, recoil, stance, eff, bloom, PUNCH) {\n${SHOT_KICK_BLOCK}\n return { up, side };\n}`,
  `function muzzleOf(first, camPos, fwd, right, stance, localPosition, leanChest) {\n${MUZZLE_BLOCK}\n return muzzle;\n}`,
].join("\n");

// Evaluate: mọi tên ngoài (Vector3, LEAN) truyền vào; recoilFor, PUNCH nằm trong cùng ngữ cảnh.
const ctx = new Function(
  "Vector3",
  "LEAN",
  `${transpile(CTX_SRC)}\nreturn { recoilFor, PUNCH, RECOIL_SCALE, spreadFrame, adsFrame, bloomDecay, bloomShot, pelletJitter, updateRecoilFrame, shotKickFrame, muzzleOf };`,
)(Vector3, LEAN) as {
  recoilFor: (def: WeaponDef, shot: number, st: object) => { up: number; side: number };
  PUNCH: Record<string, { pitch: number; roll: number; body: number }>;
  RECOIL_SCALE: number;
  spreadFrame: (def: WeaponDef, stance: object, recoil: { shot: number }, bloom: { current: number }, gun: { atts: string }, wa: (d: WeaponDef, a: string) => { spread: number }) => number;
  adsFrame: (def: WeaponDef | undefined, stance: { adsT: number }, wantAim: boolean, dt: number, adsTime: (d: WeaponDef) => number) => number;
  bloomDecay: (bloom: { current: number }, dt: number) => number;
  bloomShot: (def: WeaponDef, bloom: { current: number }) => number;
  pelletJitter: (d: InstanceType<typeof Vector3>, p: InstanceType<typeof Vector3>, muzzle: InstanceType<typeof Vector3>, right: InstanceType<typeof Vector3>, stance: { spread: number }, def: WeaponDef, lift: number) => [number, number, number];
  updateRecoilFrame: (dt: number, now: number, recoil: Record<string, number>, look: { pitch: number; yaw: number }, gun: { weapon: string; lastShot: number }, WEAPON: { get: (id: string) => WeaponDef | undefined }, clampPitch: (p: number) => number) => void;
  shotKickFrame: (def: WeaponDef, recoil: Record<string, number>, stance: object, eff: { recoilV: number; recoilH: number; proneRecoil: number }, bloom: { current: number }, PUNCH: unknown) => { up: number; side: number };
  muzzleOf: (first: boolean, camPos: InstanceType<typeof Vector3>, fwd: InstanceType<typeof Vector3>, right: InstanceType<typeof Vector3>, stance: { prone: boolean; crouching: boolean }, localPosition: { x: number; y: number; z: number }, leanChest: number) => InstanceType<typeof Vector3>;
};

const RECOIL_FIELDS = ["pitch", "yaw", "pendPitch", "pendYaw", "punchPitch", "punchYaw", "punchRoll", "vPitch", "vYaw", "vRoll", "kick", "shot", "fired", "power"] as const;
type RecoilFields = Record<(typeof RECOIL_FIELDS)[number], number>;
const v3 = (v: { x: number; y: number; z: number }) => [v.x, v.y, v.z];
const rnd3 = () => [num(-1, 1), num(-1, 1), num(-1, 1)] as const;
const unit3 = () => {
  const a = rnd3();
  const l = Math.hypot(a[0], a[1], a[2]) || 1;
  return [a[0] / l, a[1] / l, a[2] / l] as [number, number, number];
};
const horizRight = () => {
  const a = num(0, Math.PI * 2);
  return [Math.cos(a), 0, Math.sin(a)] as [number, number, number];
};

function randomRecoil(): RecoilFields {
  return {
    pitch: num(0, 0.3),
    yaw: num(-0.2, 0.2),
    pendPitch: num(-0.1, 0.2),
    pendYaw: num(-0.05, 0.05),
    punchPitch: num(-0.2, 0.2),
    punchYaw: num(-0.1, 0.1),
    punchRoll: num(-0.05, 0.05),
    vPitch: num(-3, 3),
    vYaw: num(-2, 2),
    vRoll: num(-1, 1),
    kick: num(0, 1.2),
    shot: int(0, 12),
    fired: int(0, 40),
    power: num(0, 1.2),
  };
}

// --- người (squad.ts) ---
function randomPose(): BodyPose {
  return {
    x: num(-5, 5),
    y: num(-0.5, 2),
    z: num(-5, 5),
    rotY: num(-Math.PI, Math.PI),
    crouch: R() < 0.3,
    prone: R() < 0.2,
    lean: pick([0, 0, num(-1, 1), 1, -1]),
  };
}

/** JSON.stringify biến NaN / Infinity thành null im lặng: kiểm tay mọi số trước khi ghi. */
function assertFinite(x: unknown, where: string): void {
  if (typeof x === "number" && !Number.isFinite(x)) throw new Error(`số không hữu hạn tại ${where}`);
  if (Array.isArray(x)) x.forEach((y, i) => assertFinite(y, `${where}[${i}]`));
  else if (x && typeof x === "object") for (const [k, y] of Object.entries(x)) assertFinite(y, `${where}.${k}`);
}

function main() {
  const vectors: Record<string, unknown[]> = {};
  const W = (id: string) => byId(id);
  const LIVE = ALL.map((d) => d.id);

  // ---- 1) độ toả (Shooter.tsx 613–625) ----
  vectors.spread = Array.from({ length: 60 }, () => {
    const id = pick(LIVE);
    const def = W(id);
    const stance = {
      adsT: pick([0, 1, num(0, 1)]),
      aiming: R() < 0.5,
      moving: R() < 0.5,
      speed: num(0, 9),
      airborne: R() < 0.2,
      prone: R() < 0.2,
      crouching: R() < 0.3,
    };
    const attSpread = pick([1, 0.85, 1.15, num(0.5, 1.5)]);
    const shot = pick([0, 1, 5]);
    const bloom = num(0, def.hipSpread);
    const out = ctx.spreadFrame(def, { ...stance, spread: 0 }, { shot }, { current: bloom }, { atts: "" }, () => ({ spread: attSpread }));
    return { weapon: id, stance, attSpread, shot, bloom, out };
  });

  // ---- 2) ngắm: tiến độ đưa súng lên (dòng 587–588) ----
  vectors.ads = Array.from({ length: 20 }, () => {
    const id = pick(LIVE);
    const def = W(id);
    const adsT = num(0, 1);
    const wantAim = R() < 0.5;
    const dt = pick([1 / 240, 1 / 60, num(0.001, 0.08)]);
    return { weapon: id, adsT, wantAim, dt, out: ctx.adsFrame(def, { adsT }, wantAim, dt, adsTime) };
  });

  // ---- 3) độ toả hồi: giảm theo thời gian, cộng khi bắn (dòng 610, 1073) ----
  vectors.bloomDecay = Array.from({ length: 20 }, () => {
    const bloom = num(0, 0.1);
    const dt = pick([1 / 240, 1 / 60, num(0, 0.5)]);
    return { bloom, dt, out: ctx.bloomDecay({ current: bloom }, dt) };
  });
  vectors.bloomShot = Array.from({ length: 20 }, () => {
    const id = pick(LIVE);
    const bloom = num(0, W(id).hipSpread);
    return { weapon: id, bloom, out: ctx.bloomShot(W(id), { current: bloom }) };
  });

  // ---- 4) hướng từng viên (dòng 876–885) ----
  vectors.pellet = Array.from({ length: 30 }, () => {
    const id = pick(LIVE);
    const def = W(id);
    const aim = new Vector3(num(-50, 50), num(0, 3), num(-50, 50));
    const muzzle = new Vector3(num(-1, 1), num(1, 2), num(-1, 1));
    const rv = horizRight();
    const right = new Vector3(rv[0], rv[1], rv[2]);
    const spread = num(0, 0.08);
    const lift = num(0, 0.02);
    const multi = def.pellets > 1;
    // Thứ tự gọi TS: (1) hệ số nếu một viên, (2) góc a, (3) căn r.
    const draws = multi ? [num(0, 1), num(0, 1)] : [num(0, 1), num(0, 1), num(0, 1)];
    const d = new Vector3();
    const p = new Vector3(aim.x, aim.y, aim.z);
    const out = withDraws(draws, () => ctx.pelletJitter(d, p, muzzle, right, { spread }, def, lift));
    return { weapon: id, aim: v3(aim), muzzle: v3(muzzle), right: rv, spread, lift, draws, out };
  });

  // ---- 5) góc bắn theo lịch: giật, lượn, hồi (dòng 778–812) ----
  vectors.recoilFrame = Array.from({ length: 25 }, () => {
    const id = pick([...LIVE, ""]);
    const recoil = randomRecoil();
    const look = { pitch: num(-0.6, 0.6), yaw: num(0, 6) };
    const lastShot = num(0, 500);
    const now = lastShot + pick([0, 50, 200, num(0, 800)]);
    const dt = pick([1 / 240, 1 / 60, num(0.001, 0.06)]);
    const input = { weapon: id, dt, now, lastShot, recoil: { ...recoil }, look: { ...look } };
    const r = { ...recoil };
    const l = { ...look };
    ctx.updateRecoilFrame(dt, now, r, l, { weapon: id, lastShot }, { get: (x: string) => WEAPON.get(x) }, (p: number) => p);
    return { ...input, out: { recoil: r, look: l } };
  });

  // ---- 6) giật của một phát (dòng 1056–1073) ----
  vectors.shotKick = Array.from({ length: 25 }, () => {
    const id = pick(LIVE);
    const def = W(id);
    const stance = {
      aiming: R() < 0.5,
      crouching: R() < 0.3,
      prone: R() < 0.2,
      moving: R() < 0.4,
      airborne: R() < 0.15,
      scoped: R() < 0.3,
      zoom: pick([1, 1.5, 4, 8, num(1, 20)]),
    };
    const eff = { recoilV: pick([1, 0.8, num(0.5, 1.2)]), recoilH: pick([1, 0.9, num(0.5, 1.2)]), proneRecoil: pick([1, 0.7, num(0.5, 1)]) };
    const recoil = randomRecoil();
    const bloom = num(0, def.hipSpread);
    // 4 số: hai cho recoilFor (dọc, ngang), rồi vYaw, rồi vRoll.
    const draws = [num(0, 1), num(0, 1), num(0, 1), num(0, 1)];
    const r = { ...recoil };
    const b = { current: bloom };
    const res = withDraws(draws, () => ctx.shotKickFrame(def, r, stance, eff, b, ctx.PUNCH));
    return { weapon: id, stance, eff, recoil, bloom, draws, out: { up: res.up, side: res.side, recoil: r, bloom: b.current } };
  });

  // ---- 7) đầu nòng (dòng 843–845) ----
  vectors.muzzle = Array.from({ length: 20 }, () => {
    const first = R() < 0.3;
    const camPos = new Vector3(num(-5, 5), num(1, 3), num(-5, 5));
    const fwd = new Vector3(...unit3());
    const rv = horizRight();
    const right = new Vector3(rv[0], rv[1], rv[2]);
    const stance = { prone: R() < 0.25, crouching: R() < 0.3, lean: pick([0, num(-1, 1), 1, -1]) };
    const localPosition = { x: num(-5, 5), y: num(0, 2), z: num(-5, 5) };
    const leanChest = stance.lean * LEAN.side * 0.7;
    const out = ctx.muzzleOf(first, camPos, fwd, right, stance, localPosition, leanChest);
    return { first, camPos: v3(camPos), fwd: v3(fwd), right: rv, stance, localPosition: v3(localPosition), out: v3(out) };
  });

  // ---- 8) lift thước ngắm (dòng 868): weaponDrop / zero ----
  vectors.lift = Array.from({ length: 10 }, () => {
    const id = pick(LIVE);
    const zero = pick([50, 100, 300, num(20, 400)]);
    return { weapon: id, zero, out: weaponDrop(W(id), zero) / zero };
  });

  // ---- 9) người bị trúng: squad.ts (rayBody, checkBodyPoint, leanShift, proneParts) ----
  vectors.rayBody = Array.from({ length: 30 }, () => {
    const pose = randomPose();
    const o = [num(-6, 6), num(0, 3), num(-6, 6)];
    const d = unit3();
    const out = rayBody(o as [number, number, number], d, pose);
    return { pose, o, d, out: out ? { t: out.t, head: out.part === "head" } : null };
  });
  vectors.checkBody = Array.from({ length: 30 }, () => {
    const pose = randomPose();
    const p = [pose.x + num(-1, 1), pose.y + num(-0.6, 2.2), pose.z + num(-1, 1)] as [number, number, number];
    const claimHead = R() < 0.5;
    const slack = pick([undefined, 0.5, num(0.2, 2)]);
    const out = checkBodyPoint(p, pose, claimHead, slack);
    return { pose, p, claimHead, slack: slack ?? null, out: out ? { head: out.head } : null };
  });
  vectors.leanShift = Array.from({ length: 10 }, () => {
    const rotY = num(-Math.PI, Math.PI);
    const lean = num(-1.2, 1.2);
    const crouch = R() < 0.5;
    const h = num(0, 2);
    return { rotY, lean, crouch, h, out: leanShift(rotY, lean, crouch, h) };
  });
  vectors.proneParts = Array.from({ length: 5 }, () => {
    const pose = randomPose();
    const parts = proneParts(pose);
    return { pose, out: { head: parts.head, a: parts.a, c: parts.c } };
  });

  // ---- 10) tắt dần theo cự ly (battleItems.ts falloff) ----
  vectors.falloff = Array.from({ length: 20 }, () => {
    const id = pick(LIVE);
    const distance = num(0, 3) * W(id).range;
    return { weapon: id, distance, out: falloff(W(id), distance) };
  });

  const count = Object.values(vectors).reduce((n, xs) => n + xs.length, 0);
  const doc = {
    generator: "scripts/unity/vectors/fire.ts",
    seed: 20260613,
    count,
    weapons: LIVE,
    ...vectors,
  };
  assertFinite(doc, "fire");
  mkdirSync(dirname(OUT), { recursive: true });
  writeFileSync(OUT, JSON.stringify(doc, null, 1) + "\n");
  console.log(`ghi ${count} vector vào ${OUT}`);
}

main();
