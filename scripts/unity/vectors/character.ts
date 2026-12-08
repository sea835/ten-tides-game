// Sinh vector đối chiếu cho TenTides.Core.Character (C#): chạy hàm TS gốc với đầu vào ngẫu nhiên có seed cố định rồi ghi
// JSON. Chạy: npx tsx scripts/unity/vectors/character.ts  →  apps/unity/CoreTests~/Vectors/character.json
import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";
import * as gait from "../../../apps/client/src/game/character/gait.ts";
import * as loco from "../../../apps/client/src/game/character/locomotion.ts";
import * as rag from "../../../apps/client/src/game/character/ragdoll.ts";
import { LEAN, leanShift } from "../../../packages/content/src/squad.ts";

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
  return { next, range: (lo: number, hi: number) => lo + (hi - lo) * next() };
}

const r = rng(20260701);
const MODES = ["stand", "crouch", "prone"] as const;
const pick = <T>(xs: readonly T[]): T => xs[Math.floor(r.next() * xs.length)]!;
const EDGE_SPEEDS = [0, 0.2, 1.4, 2.0, 3.2, 5.5, 8.6, 16, 20];

/** Tốc độ: một nửa là mốc đặc biệt, còn lại ngẫu nhiên (có cả âm để kiểm chặn 0). */
const speed = (i: number) => (i % 2 === 0 ? EDGE_SPEEDS[(i / 2) % EDGE_SPEEDS.length]! : r.range(-1, 20));

const cadenceCases = Array.from({ length: 20 }, (_, i) => {
  const v = speed(i);
  const mode = pick(MODES);
  return { v, mode, out: gait.cadence(v, mode) };
});
const strideCases = Array.from({ length: 12 }, (_, i) => {
  const v = speed(i + 1);
  const mode = pick(MODES);
  return { v, mode, out: gait.strideLen(v, mode) };
});
const phaseCases = Array.from({ length: 12 }, (_, i) => {
  const v = speed(i);
  const mode = pick(MODES);
  return { v, mode, out: gait.phaseRate(v, mode) };
});
const swingCases = Array.from({ length: 10 }, (_, i) => {
  const v = speed(i);
  return { v, out: gait.swingAmp(v) };
});
const dutyCases = Array.from({ length: 10 }, (_, i) => {
  const v = speed(i + 1);
  const mode = pick(MODES);
  return { v, mode, out: gait.duty(v, mode) };
});
const runBlendCases = Array.from({ length: 8 }, (_, i) => {
  const v = speed(i);
  return { v, out: gait.runBlend(v) };
});
const moveAngleCases = Array.from({ length: 8 }, () => {
  const lx = r.range(-3, 3);
  const lz = r.range(-3, 3);
  return { lx, lz, out: gait.moveAngle(lx, lz) };
});
const foldCases = Array.from({ length: 8 }, () => {
  const a = r.range(-10, 10);
  return { a, out: gait.foldAngle(a) };
});
const contactCases = Array.from({ length: 10 }, (_, i) => {
  const v = speed(i + 1);
  const mode = pick(MODES);
  return { v, mode, out: gait.contactLen(v, mode) };
});

const footCases = Array.from({ length: 30 }, (_, i) => {
  const u = i < 6 ? [0, 0.0001, 0.5, 1, 1.25, -0.3][i]! : r.range(-1, 3);
  const len = r.range(0.2, 1.2);
  const dutyK = r.range(0.2, 0.85);
  const lift = r.range(0.05, 0.3);
  const run = i % 3 === 0 ? 0 : i % 3 === 1 ? 1 : r.next();
  const out = { z: 0, lift: 0, toe: 0, stance: false, k: 0 };
  gait.footPath(u, len, dutyK, lift, run, out);
  return { u, len, dutyK, lift, run, out: { z: out.z, lift: out.lift, toe: out.toe, stance: out.stance, k: out.k } };
});
const liftCases = Array.from({ length: 8 }, (_, i) => {
  const v = speed(i);
  const mode = pick(MODES);
  return { v, mode, out: gait.liftHeight(v, mode) };
});
const weightCases = Array.from({ length: 12 }, () => {
  const t = r.range(0, 60);
  return { t, out: gait.weightShift(t) };
});
const idleCases = Array.from({ length: 8 }, () => {
  const t = r.range(0, 50);
  const period = r.range(1, 12);
  return { t, period, out: gait.idleNoise(t, period) };
});
const approachCases = Array.from({ length: 8 }, () => {
  const v = r.range(-2, 2);
  const target = r.range(-1, 2);
  const step = r.range(0.001, 0.5);
  return { v, target, step, out: loco.approach(v, target, step) };
});
const smoothCases = Array.from({ length: 6 }, () => {
  const k = r.range(-0.5, 1.5);
  return { k, out: loco.smooth01(k) };
});
const impactCases = Array.from({ length: 6 }, () => {
  const fallSpeed = r.range(-1, 30);
  return { fallSpeed, out: loco.landImpact(fallSpeed) };
});
const landCases = Array.from({ length: 8 }, () => {
  const t = r.range(-0.1, 1);
  return { t, out: loco.landCurve(t) };
});
const jumpCases = Array.from({ length: 8 }, () => {
  const t = r.range(-0.1, 0.5);
  const o = loco.jumpCurve(t);
  return { t, wind: o.wind, ext: o.ext };
});
const ankleCases = Array.from({ length: 10 }, () => {
  const thigh = r.range(-1.5, 1.2);
  const knee = r.range(0, 2.4);
  const o = loco.ankleAt(thigh, knee, { z: 0, y: 0 });
  return { thigh, knee, z: o.z, y: o.y };
});
const solveCases = Array.from({ length: 10 }, (_, i) => {
  const z = i < 2 ? [0, 0.05][i]! : r.range(-0.6, 0.6);
  const y = i < 2 ? [-0.2, -1.0][i]! : r.range(-1.2, -0.1);
  const o = loco.solveLeg(z, y, { thigh: 0, knee: 0 });
  return { z, y, thigh: o.thigh, knee: o.knee };
});
const leanCases = Array.from({ length: 6 }, () => {
  const lean = r.range(-1, 1);
  const h = loco.leanHead(lean);
  return { lean, side: h.side, drop: h.drop, pivot: h.pivot };
});

// Dáng đứng yên, quay tại chỗ, lò xo: chuỗi bước, mỗi bước ghi lại kết quả.
const springScenarios = [
  { x0: 0.5, v0: 0, dt: 1 / 60, stiff: undefined, damp: undefined },
  { x0: -0.2, v0: 3, dt: 1 / 30, stiff: undefined, damp: undefined },
  { x0: 0.1, v0: -1, dt: 1 / 120, stiff: 40, damp: 4 },
].map((sc) => {
  const s = { x: sc.x0, v: sc.v0 };
  const steps = [];
  for (let i = 0; i < 40; i++) {
    gait.springStep(s, sc.dt, sc.stiff, sc.damp);
    steps.push({ x: s.x, v: s.v });
  }
  return { ...sc, steps };
});

const turnScenarios = Array.from({ length: 6 }, (_, sc) => {
  let yaw = r.range(-Math.PI, Math.PI);
  const init = yaw;
  const st = gait.turnState(yaw);
  const out = { offset: 0, step: 0 };
  const steps = [];
  for (let i = 0; i < 80; i++) {
    const roll = r.next();
    if (roll < 0.12) yaw += r.range(-2, 2); // giật chuột
    else if (roll < 0.4) yaw += r.range(-0.05, 0.05); // lắc nhẹ
    const moving = (sc + i) % 7 === 0 && r.next() < 0.5;
    const dt = r.range(0.008, 0.03);
    gait.updateTurn(st, yaw, moving, dt, out);
    steps.push({ yaw, moving, dt, offset: out.offset, step: out.step, feet: st.feet, from: st.from, t: st.t });
  }
  return { initYaw: init, steps };
});

// Math.hypot phải khớp từng bit với V8 (JsMath.cs): seed riêng để không đổi các mục trên.
const hr = rng(777);
const hypotCases = [
  { args: [0, 0, 0] },
  { args: [3, 4] },
  { args: [1e200, 1e200, 1e200] },
  ...Array.from({ length: 16 }, () => ({ args: [hr.range(-3, 3), hr.range(-3, 3), hr.range(-3, 3)] })),
  ...Array.from({ length: 8 }, () => ({ args: [hr.range(-3, 3), hr.range(-3, 3)] })),
].map((c) => ({ args: c.args, out: (Math.hypot as (...a: number[]) => number)(...c.args) }));

// Ngã khi chết: hình nộm từ dáng đứng có nhiễu, vài mặt đất (phẳng và dốc).
const STAND = [
  0, 1.67, 0.02, 0, 1.52, 0, 0, 0.93, 0, 0.195, 1.44, 0, -0.195, 1.44, 0, 0.22, 0.9, 0.05, -0.22, 0.9, 0.05, 0.095, 0.93, 0,
  -0.095, 0.93, 0, 0.095, 0.5, 0.01, -0.095, 0.5, 0.01, 0.095, 0.09, 0, -0.095, 0.09, 0,
];
const ragdollScenarios = Array.from({ length: 4 }, (_, sc) => {
  const pts = STAND.map((v) => v + r.range(-0.02, 0.02));
  const build = { thigh: 0.43, shin: 0.41, arm: r.range(0.5, 0.6) };
  const tilt = sc === 0 ? 0 : r.range(-0.4, 0.4);
  const nlen = Math.hypot(tilt, 1);
  const ground = { x: 0, y: 0, z: 0, nx: tilt / nlen, ny: 1 / nlen, nz: 0 };
  const vel = [r.range(-0.5, 0.5), r.range(-0.5, 0.5), r.range(-2, 0)];
  const dt = 1 / 60;
  const rd = rag.makeRagdoll(pts, vel[0]!, vel[1]!, vel[2]!, build, ground, dt);
  const acquired = rag.acquireSim(rd);
  const frames: { step: number; p: number[]; sleeping: boolean; still: number; slot: boolean }[] = [];
  const steps = 300;
  for (let i = 1; i <= steps; i++) {
    rag.stepRagdoll(rd, dt);
    if (i % 25 === 0) frames.push({ step: i, p: Array.from(rd.p), sleeping: rd.sleeping, still: rd.still, slot: rd.slot });
  }
  rag.releaseSim(rd);
  return { pts, vel, build, ground, dt, acquired, frames, activeAfter: rag.activeSims() };
});

const settleCases = Array.from({ length: 2 }, (_, i) => {
  const pts = STAND.map((v) => v + r.range(-0.02, 0.02));
  const rd = rag.makeRagdoll(pts, 0, 0, -1.5 * (i + 1), { thigh: 0.43, shin: 0.41, arm: 0.55 }, { x: 0, y: 0, z: 0, nx: 0, ny: 1, nz: 0 });
  rag.settleRagdoll(rd, 240);
  return { pts, vel: [0, 0, -1.5 * (i + 1)], p: Array.from(rd.p), sleeping: rd.sleeping, slot: rd.slot, activeAfter: rag.activeSims() };
});

// Pool xác: xin đến MAX_SIMS + 2 chỗ, rồi trả hết.
const pool = (() => {
  const rds = Array.from({ length: rag.MAX_SIMS + 2 }, () =>
    rag.makeRagdoll(STAND, 0, 0, 0, { thigh: 0.43, shin: 0.41, arm: 0.55 }, { x: 0, y: 0, z: 0, nx: 0, ny: 1, nz: 0 }),
  );
  const got = rds.map((x) => rag.acquireSim(x));
  const during = rag.activeSims();
  rds.forEach((x) => rag.releaseSim(x));
  return { got, during, after: rag.activeSims() };
})();

// Nghiêng người theo packages/content (LEAN và leanShift) để kiểm tra khớp hộp trúng đạn.
const leanRef = {
  side: LEAN.side,
  drop: LEAN.drop,
  hipYStand: LEAN.hipY.stand,
  hipYCrouch: LEAN.hipY.crouch,
  shifts: [1, -1, 0.5].map((l) => ({ lean: l, out: leanShift(0, l, false, 1.62) })),
};

const here = path.dirname(fileURLToPath(import.meta.url));
const repoRoot = path.resolve(here, "../..", "..");
const outPath = path.join(repoRoot, "apps/unity/CoreTests~/Vectors/character.json");

const payload = {
  constants: {
    gait: { FOOT_TOE: gait.FOOT_TOE, TURN_DEADZONE: gait.TURN_DEADZONE, TURN_TIME: gait.TURN_TIME },
    locomotion: { THIGH: loco.THIGH, SHIN: loco.SHIN, LEAN_HIP: loco.LEAN_HIP, LEAN_TORSO: loco.LEAN_TORSO, LEAN_HEAD: loco.LEAN_HEAD },
    ragdoll: {
      MAX_SIMS: rag.MAX_SIMS,
      POINTS: rag.POINTS,
      HEAD: rag.HEAD,
      NECK: rag.NECK,
      PELVIS: rag.PELVIS,
      SH_L: rag.SH_L,
      SH_R: rag.SH_R,
      HAND_L: rag.HAND_L,
      HAND_R: rag.HAND_R,
      HIP_L: rag.HIP_L,
      HIP_R: rag.HIP_R,
      KNEE_L: rag.KNEE_L,
      KNEE_R: rag.KNEE_R,
      FOOT_L: rag.FOOT_L,
      FOOT_R: rag.FOOT_R,
    },
  },
  leanRef,
  cadence: cadenceCases,
  strideLen: strideCases,
  phaseRate: phaseCases,
  swingAmp: swingCases,
  duty: dutyCases,
  runBlend: runBlendCases,
  moveAngle: moveAngleCases,
  foldAngle: foldCases,
  contactLen: contactCases,
  footPath: footCases,
  liftHeight: liftCases,
  weightShift: weightCases,
  idleNoise: idleCases,
  approach: approachCases,
  smooth01: smoothCases,
  landImpact: impactCases,
  landCurve: landCases,
  jumpCurve: jumpCases,
  ankleAt: ankleCases,
  solveLeg: solveCases,
  leanHead: leanCases,
  springSteps: springScenarios,
  turnScenarios,
  ragdollScenarios,
  settleCases,
  pool,
  hypot: hypotCases,
};

fs.mkdirSync(path.dirname(outPath), { recursive: true });
fs.writeFileSync(outPath, JSON.stringify(payload, null, 1) + "\n", "utf8");
const cases = [cadenceCases, strideCases, phaseCases, swingCases, dutyCases, runBlendCases, moveAngleCases, foldCases, contactCases, footCases, liftCases, weightCases, idleCases, approachCases, smoothCases, impactCases, landCases, jumpCases, ankleCases, solveCases, leanCases];
console.log(`Wrote ${outPath} (${cases.reduce((n, c) => n + c.length, 0)} point cases, ${turnScenarios.length + ragdollScenarios.length + springScenarios.length} scenarios)`);
