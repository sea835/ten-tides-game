// Sinh vector đối chiếu cho Core/Air (C#): apps/unity/CoreTests~/Vectors/air.json. Chạy tay:
// `npx tsx scripts/unity/vectors/air.ts` (không nằm trong package.json).
//
// Phần thuần import thẳng từ packages/content/src/aircraft.ts và streaks.ts.
// Phần nằm trong class máy chủ (apps/server/src/battle/air.ts, streaks.ts) cắt đúng thân hàm bằng neo "  [private ]tên("
// qua esbuild rồi chạy với `this` giả; Date.now và Math.random thay bằng đồng hồ / dãy ghi lại (tape) cố định.
// Địa hình: giải tích frontier (mapForState, worldSeed 4242) + tập khối cố định (tường, nóc nhà, cầu deck, dốc nghiêng,
// hàng rào) + cây (cho heliFits) + biển giả h(x, z) = -2.5 + 0.05 x.
// Phần không cắt được (Heli.tsx, AirDefense.tsx, HeliHud.tsx, heliPilot.ts) kiểm tay trong AirVectorTests.cs, ghi dòng TS.
import { readFileSync, writeFileSync, mkdirSync } from "node:fs";
import { createRequire } from "node:module";
import { dirname, join, resolve } from "node:path";
import { fileURLToPath } from "node:url";
import { mapForState } from "../../../packages/content/src/warMaps.ts";
import { buildIndex, raycastBoxes, raycastTerrain, type BattleBox } from "../../../packages/content/src/battle.ts";
import {
  DOOR_ARC,
  DOOR_PITCH,
  FLARES,
  HELI,
  HELI_PODS,
  HYDRA,
  IGLA_LOCK,
  MISSILE,
  POD_DROOP,
  ROCKET_CONE,
  advanceLock,
  clampDoor,
  clampRocketAim,
  doorCenter,
  flareDecoys,
  heliCrashDamage,
  heliFits,
  heliGround,
  heliMoveOk,
  heliProbe,
  heliStep,
  heliRocketAim,
  heliRocketMuzzle,
  inDoorArc,
  lockReady,
  missileStep,
  obbOverlap,
  rocketLead,
  turnToward,
  type HeliInput,
  type HeliMotion,
  type HeliPose,
  type LockState,
  type MissileState,
} from "../../../packages/content/src/aircraft.ts";
import { TOW, UAV, towSteer } from "../../../packages/content/src/streaks.ts";
import { REJECTS } from "../../../apps/server/src/battle/rejects.ts";

const REPO_ROOT = resolve(dirname(fileURLToPath(import.meta.url)), "../../..");
const OUT = join(REPO_ROOT, "apps/unity/CoreTests~/Vectors/air.json");
const SERVER_AIR = join(REPO_ROOT, "apps/server/src/battle/air.ts");
const SERVER_STREAKS = join(REPO_ROOT, "apps/server/src/battle/streaks.ts");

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
const R = rng(20261208);
const num = (lo: number, hi: number) => lo + R() * (hi - lo);
const int = (lo: number, hi: number) => lo + Math.floor(R() * (hi - lo + 1));
const pick = <T,>(xs: readonly T[]): T => xs[Math.floor(R() * xs.length)]!;

const TAPE_R = rng(88421);
let tape: number[] = [];
const recRand = (): number => {
  const v = TAPE_R();
  tape.push(v);
  return v;
};
const takeTape = (): number[] => {
  const out = tape;
  tape = [];
  return out;
};

const DT = 1 / 30;
const STEP_TICKS = 300;

// ---------------------------------------------------------------------------- bản đồ, khối, cây

const frontier = mapForState({ battleMode: "war", worldSeed: 4242, settings: { warMap: "frontier" } });
const hAt = (x: number, z: number) => frontier.world.heightAt(x, z);

// Tập khối cố định đặt trên Frontier (cả tường, nóc nhà phẳng để đậu, tháp cao, dốc nghiêng, cầu deck, hàng rào).
const BOXES: BattleBox[] = [
  // Tường chắn trục +x
  { x: 18, y: hAt(18, 0) + 2.5, z: 0, w: 2, h: 5, d: 14, rot: 0, pitch: 0, mat: "concrete", solid: true, part: "wall" },
  // Bệ / nóc nhà phẳng ở (40, 20): mặt trên cao hơn đất 4 m để đậu hoặc đâm ngang.
  { x: 40, y: hAt(40, 20) + 2, z: 20, w: 14, h: 4, d: 14, rot: 0, pitch: 0, mat: "concrete", solid: true, part: "roof" },
  // Toà nhà xoay chéo ở (-30, 35)
  { x: -30, y: hAt(-30, 35) + 4, z: 35, w: 10, h: 8, d: 8, rot: 0.6, pitch: 0, mat: "brick", solid: true, part: "wall" },
  // Khối nghiêng (mái dốc) ở (0, -35)
  { x: 0, y: hAt(0, -35) + 2.5, z: -35, w: 12, h: 2, d: 10, rot: 0.3, pitch: 0.35, mat: "roof", solid: true, part: "roof" },
  // Tháp cao ở (-55, -25) để test chạm đĩa cánh quạt hoặc chắn đường ngắm AA
  { x: -55, y: hAt(-55, -25) + 7, z: -25, w: 6, h: 14, d: 6, rot: 0.2, pitch: 0, mat: "metal", solid: true, part: "wall" },
  // Mặt cầu / deck ở (85, -40) nhô lên trên đất thấp
  { x: 85, y: hAt(85, -40) + 1.5, z: -40, w: 16, h: 1, d: 10, rot: 0.4, pitch: 0, mat: "road", solid: true, part: "floor", deck: true },
  // Hàng rào lưới thép ở (60, 0): solid=true nhưng tia bullet=true xuyên qua (canLock/flyMissiles dùng bullet=true)
  { x: 60, y: hAt(60, 0) + 2, z: 0, w: 1, h: 4, d: 12, rot: 0, pitch: 0, mat: "fence", solid: true, part: "wall" },
  // Sàn cao (bottom > rotorHigh khi bay sát đất): khối treo trên cao ở (-10, -10)
  { x: -10, y: hAt(-10, -10) + 12, z: -10, w: 8, h: 2, d: 8, rot: 0, pitch: 0, mat: "concrete", solid: true, part: "roof" },
  // Khối không solid (bỏ qua bởi index)
  { x: 10, y: hAt(10, 10) + 2, z: 10, w: 6, h: 4, d: 6, rot: 0, pitch: 0, mat: "wood", solid: false, part: "prop" },
];

const landWorld = { heightAt: hAt, trees: [] as { x: number; z: number }[] };
const LAND: any = { world: landWorld, index: buildIndex([]), half: 240 };
const LAND_BOXES: any = { world: landWorld, index: buildIndex(BOXES), half: 240 };
const seaWorld = { heightAt: (x: number, _z: number) => -2.5 + 0.05 * x, trees: [] as { x: number; z: number }[] };
const SEA: any = { world: seaWorld, index: buildIndex([]), half: 240 };

const TREES = [
  { x: 5, z: 5 },
  { x: -20, z: 15 },
  { x: 45, z: -20 },
  { x: -60, z: -50 },
];
const TREE_DEAD = [false, true, false, false];
const LAND_TREES: any = { world: { heightAt: hAt, trees: TREES }, index: buildIndex(BOXES), treeDead: TREE_DEAD, half: 240 };

// ---------------------------------------------------------------------------- cắt hàm từ máy chủ

const esbuild = createRequire(join(REPO_ROOT, "node_modules/tsx/package.json"))("esbuild") as typeof import("esbuild");

function sliceMethod(file: string, name: string, deps: string[], depMap: Record<string, unknown>): (...args: any[]) => any {
  const src = readFileSync(file, "utf8");
  const m = new RegExp(`^  (?:private )?${name}\\(`, "m").exec(src);
  if (!m) throw new Error(`không thấy method ${name} trong ${file}`);
  if (new RegExp(`^  (?:private )?${name}\\(`, "m").exec(src.slice(m.index + 1))) throw new Error(`neo ${name} không duy nhất`);
  const end = src.indexOf("\n  }\n", m.index);
  if (end < 0) throw new Error(`không thấy đóng hàm ${name}`);
  const text = src.slice(m.index, end + "\n  }".length).replace(/^  (?:private )?/, "function ");
  const js = esbuild.transformSync(text, { loader: "ts" }).code;
  const vals = deps.map((d) => depMap[d]);
  return new Function(...deps, `${js}\nreturn ${name};`)(...vals);
}

const clamp = (v: number, a: number, b: number) => Math.max(a, Math.min(b, v));

const AIR_DEPS: Record<string, unknown> = {
  FLARES,
  HELI,
  HYDRA,
  IGLA_LOCK,
  MISSILE,
  MISSILE_SEND: 0.1,
  advanceLock,
  flareDecoys,
  heliCrashDamage,
  heliGround,
  heliMoveOk,
  heliProbe,
  heliStep,
  heliRocketAim,
  lockReady,
  missileStep,
  raycastBoxes,
  raycastTerrain,
  clamp,
  Messages: { airFx: "airFx", correct: "correct" },
};

const airArmFn = sliceMethod(SERVER_AIR, "arm", ["HELI"], AIR_DEPS);
const airMoveFn = sliceMethod(SERVER_AIR, "move", ["heliMoveOk", "Messages", "heliGround", "HELI", "clamp", "heliCrashDamage"], AIR_DEPS);
const airRocketFn = sliceMethod(SERVER_AIR, "rocket", ["HELI", "heliRocketAim", "HYDRA"], AIR_DEPS);
const airFlareFn = sliceMethod(SERVER_AIR, "flare", ["HELI", "FLARES", "Messages"], AIR_DEPS);
const airTryDecoyFn = sliceMethod(SERVER_AIR, "tryDecoy", ["flareDecoys"], AIR_DEPS);
const airLockFn = sliceMethod(SERVER_AIR, "lock", ["advanceLock"], AIR_DEPS);
const airCanLockFn = sliceMethod(SERVER_AIR, "canLock", ["IGLA_LOCK", "heliGround", "raycastTerrain", "raycastBoxes"], AIR_DEPS);
const airFireMissileFn = sliceMethod(SERVER_AIR, "fireMissile", ["lockReady", "MISSILE", "Messages"], AIR_DEPS);
const airUpdateAlertFn = sliceMethod(SERVER_AIR, "updateAlert", ["IGLA_LOCK"], AIR_DEPS);
const airTickFn = sliceMethod(SERVER_AIR, "tick", ["heliGround", "heliProbe", "HELI", "heliCrashDamage", "IGLA_LOCK"], AIR_DEPS);
const airFlyMissilesFn = sliceMethod(SERVER_AIR, "flyMissiles", ["missileStep", "raycastTerrain", "raycastBoxes", "MISSILE", "clamp", "Messages", "MISSILE_SEND"], AIR_DEPS);

const STREAK_DEPS: Record<string, unknown> = {
  REJECTS,
  UAV,
  TOW,
  Messages: { streakFx: "streakFx" },
  TrapState: class {
    defId = "";
    team = "";
    owner = "";
    y = 0;
    hp = 0;
  },
};

const streakUavFn = sliceMethod(SERVER_STREAKS, "uav", ["UAV", "TrapState", "REJECTS"], STREAK_DEPS);
const streakTickFn = sliceMethod(SERVER_STREAKS, "tick", [], STREAK_DEPS);
const streakWiredFn = sliceMethod(SERVER_STREAKS, "wired", ["TOW"], STREAK_DEPS);

// Chạy hàm với Date.now cố định = now và Math.random = recRand.
function withEnv<T>(now: number, fn: () => T): T {
  const origNow = Date.now;
  const origRand = Math.random;
  Date.now = () => now;
  Math.random = recRand;
  try {
    return fn();
  } finally {
    Date.now = origNow;
    Math.random = origRand;
  }
}

function createAirStub(map: any, solo: boolean, fighting: boolean) {
  const events: any[] = [];
  const vehicles = new Map<string, any>();
  const players = new Map<string, any>();
  const stub: any = {
    seq: 0,
    missiles: [] as any[],
    locks: new Map<string, LockState>(),
    flareAt: new Map<string, number>(),
    flareBurn: new Map<string, number>(),
    rocketAt: new Map<string, number>(),
    pod: new Map<string, number>(),
    moveAt: new Map<string, number>(),
    rearmLeft: new Map<string, number>(),
    home: new Map<string, { x: number; z: number }>(),
    events,
    room: {
      map,
      fighting: () => stub._fighting,
      state: {
        battleMode: solo ? "solo" : "war",
        vehicles,
        players,
      },
      clientOf: (pid: string) => ({
        send: (_msg: string, body: any) => events.push(["correct", pid, body.x, body.y, body.z]),
      }),
      broadcast: (msg: string, body: any) => {
        if (msg === "airFx") {
          events.push(["airFx", body.kind, body.id, body.x, body.y, body.z, body.px, body.py, body.pz, body.speed]);
        }
      },
      explode: (x: number, y: number, z: number, kind: string, owner: string, radius: number, damage: number, weapon: string, hitVid: string) => {
        events.push(["explode", x, y, z, kind, owner, radius, damage, weapon, hitVid]);
      },
      bots: { onShot: () => {} },
    },
    _fighting: fighting,
    vehicles: {
      damage: (vid: string, amount: number, attacker: string, weapon: string) => {
        const v = vehicles.get(vid);
        if (!v || v.hp <= 0 || !stub._fighting) return;
        v.hp = Math.max(0, Math.round(v.hp - amount));
        events.push(["damage", vid, amount, attacker, weapon]);
      },
      launch: (pid: string, o: number[], d: number[], velocity: number, explosive: any, id: string, vid: string, boost: any) => {
        events.push([
          "launch",
          pid,
          o[0],
          o[1],
          o[2],
          d[0],
          d[1],
          d[2],
          velocity,
          explosive.radius,
          explosive.damage,
          explosive.armor,
          id,
          vid,
          boost.vmax,
          boost.accel,
        ]);
      },
    },
  };
  stub.arm = (vid: string, v: any) => airArmFn.call(stub, vid, v);
  stub.move = (pid: string, vid: string, v: any, m: any) => airMoveFn.call(stub, pid, vid, v, m);
  stub.rocket = (pid: string, vid: string, v: any, yaw: number, pitch: number) => airRocketFn.call(stub, pid, vid, v, yaw, pitch);
  stub.flare = (pid: string) => airFlareFn.call(stub, pid);
  stub.tryDecoy = (m: any, v: any, roll?: number) => (roll === undefined ? airTryDecoyFn.call(stub, m, v) : airTryDecoyFn.call(stub, m, v, roll));
  stub.lock = (pid: string, vid: string) => airLockFn.call(stub, pid, vid);
  stub.canLock = (pid: string, vid: string) => airCanLockFn.call(stub, pid, vid);
  stub.fireMissile = (pid: string, o: any, dir: any) => airFireMissileFn.call(stub, pid, o, dir);
  stub.updateAlert = (vid: string, v: any, now: number) => airUpdateAlertFn.call(stub, vid, v, now);
  stub.tick = (dt: number) => airTickFn.call(stub, dt);
  stub.flyMissiles = (dt: number) => airFlyMissilesFn.call(stub, dt);
  return stub;
}

// ---------------------------------------------------------------------------- nhóm 1: hằng số AirSpec

const constants = {
  heli: {
    hp: HELI.hp,
    half: [...HELI.half],
    enter: HELI.enter,
    bulletFactor: HELI.bulletFactor,
    blastFactor: HELI.blastFactor,
    maxSpeed: HELI.maxSpeed,
    climb: HELI.climb,
    sink: HELI.sink,
    vAccel: HELI.vAccel,
    tiltMax: HELI.tiltMax,
    rollMax: HELI.rollMax,
    tiltRate: HELI.tiltRate,
    thrust: HELI.thrust,
    yawRate: HELI.yawRate,
    ceiling: HELI.ceiling,
    rotor: HELI.rotor,
    rotorLow: HELI.rotorLow,
    rotorHigh: HELI.rotorHigh,
    bodyHw: HELI.bodyHw,
    bodyHl: HELI.bodyHl,
    bodyTop: HELI.bodyTop,
    groundEffect: HELI.groundEffect,
    safeSink: HELI.safeSink,
    crashSpeed: HELI.crashSpeed,
    rockets: HELI.rockets,
    rocketGap: HELI.rocketGap,
    flares: HELI.flares,
    flareCooldown: HELI.flareCooldown,
    safeRadius: HELI.safeRadius,
    rearmRadius: HELI.rearmRadius,
    rearmEvery: HELI.rearmEvery,
    drown: HELI.drown,
  },
  hydra: {
    velocity: HYDRA.velocity,
    hipSpread: HYDRA.hipSpread,
    range: HYDRA.range,
    explosiveRadius: HYDRA.explosive!.radius,
    explosiveDamage: HYDRA.explosive!.damage,
    explosiveArmor: HYDRA.explosive!.armor,
    boostVmax: HYDRA.boost!.vmax,
    boostAccel: HYDRA.boost!.accel,
    id: HYDRA.id,
  },
  pods: HELI_PODS.map((p) => [...p]),
  droop: POD_DROOP,
  rocketCone: { ...ROCKET_CONE },
  door: { arc: DOOR_ARC, pitchUp: DOOR_PITCH.up, pitchDown: DOOR_PITCH.down },
  iglaLock: { ...IGLA_LOCK },
  missile: { ...MISSILE, send: 0.1 },
  flares: { ...FLARES },
  uav: { ...UAV },
  tow: { ...TOW },
};

// ---------------------------------------------------------------------------- nhóm 2: obb, ground, probe, fits, crashDamage

const obbCases: any[] = [];
for (let k = 0; k < 40; k++) {
  const ax = num(-10, 10);
  const az = num(-10, 10);
  const ar = num(-Math.PI, Math.PI);
  const ahu = num(0.5, 4);
  const ahv = num(0.5, 6);
  const bx = ax + num(-7, 7);
  const bz = az + num(-7, 7);
  const br = num(-Math.PI, Math.PI);
  const bhu = num(0.5, 5);
  const bhv = num(0.5, 5);
  obbCases.push({ ax, az, ar, ahu, ahv, bx, bz, br, bhu, bhv, out: obbOverlap(ax, az, ar, ahu, ahv, bx, bz, br, bhu, bhv) });
}

const groundCases: any[] = [];
for (let k = 0; k < 50; k++) {
  const mapKind = k < 20 ? "land" : k < 35 ? "landBoxes" : "sea";
  const map = mapKind === "land" ? LAND : mapKind === "landBoxes" ? LAND_BOXES : SEA;
  const x = mapKind === "landBoxes" && k % 2 === 0 ? 85 + num(-10, 10) : num(-200, 200);
  const z = mapKind === "landBoxes" && k % 2 === 0 ? -40 + num(-8, 8) : num(-200, 200);
  groundCases.push({ map: mapKind, x, z, out: heliGround(map, x, z) });
}

const probeCases: any[] = [];
const probeCenters: [number, number][] = [
  [18, 0],
  [40, 20],
  [-30, 35],
  [0, -35],
  [-55, -25],
  [85, -40],
  [60, 0],
  [-10, -10],
];
for (let k = 0; k < 60; k++) {
  const mapKind = k < 45 ? "landBoxes" : "land";
  const map = mapKind === "landBoxes" ? LAND_BOXES : LAND;
  let x: number;
  let z: number;
  let y: number;
  if (mapKind === "landBoxes" && k < 35) {
    const c = probeCenters[k % probeCenters.length]!;
    x = c[0] + num(-8, 8);
    z = c[1] + num(-8, 8);
    y = hAt(x, z) + num(-0.5, 15);
  } else {
    x = num(-200, 200);
    z = num(-200, 200);
    y = hAt(x, z) + num(-1, 12);
  }
  const rotY = num(-Math.PI, Math.PI);
  const pr = heliProbe(map, x, y, z, rotY);
  probeCases.push({ map: mapKind, x, y, z, rotY, floor: pr.floor, hit: pr.hit });
}

const fitsCases: any[] = [];
for (let k = 0; k < 60; k++) {
  const withTrees = k >= 40;
  const map = withTrees ? LAND_TREES : k < 20 ? LAND_BOXES : LAND;
  const mapKind = withTrees ? "landTrees" : k < 20 ? "landBoxes" : "land";
  let x = num(-242, 242);
  let z = num(-242, 242);
  if (withTrees && k < 52) {
    const tr = TREES[k % TREES.length]!;
    x = tr.x + num(-8, 8);
    z = tr.z + num(-8, 8);
  } else if (k >= 10 && k < 20) {
    const c = probeCenters[k % probeCenters.length]!;
    x = c[0] + num(-7, 7);
    z = c[1] + num(-7, 7);
  }
  const rotY = num(-Math.PI, Math.PI);
  fitsCases.push({ map: mapKind, x, z, rotY, out: heliFits(map, x, z, rotY) });
}

const crashDamageCases: any[] = [];
const crashFixed = [0, 2.5, 5.49, 5.5, 5.51, 8, 11.25, 16.99, 17, 17.01, 25, 40];
for (const impact of crashFixed) crashDamageCases.push({ impact, out: heliCrashDamage(impact) });
for (let k = 0; k < 18; k++) {
  const impact = num(4.5, 19.5);
  crashDamageCases.push({ impact, out: heliCrashDamage(impact) });
}

// ---------------------------------------------------------------------------- nhóm 3: heliStep nhiều chuỗi (24 × 300)

type StepRun = {
  name: string;
  map: "land" | "landBoxes" | "sea";
  start: { x: number; y: number; z: number; rotY: number; tilt: number; roll: number; vx: number; vy: number; vz: number };
  ticks: number[][];
  out: number[][];
};

function genControls(n: number, mode: "random" | "land" | "wall" | "roof" | "ceiling" | "edge" | "sea" | "fast"): number[][] {
  const out: number[][] = [];
  let p = 0;
  let y = 0;
  let s = 0;
  let l = 0;
  let hold = 0;
  for (let i = 0; i < n; i++) {
    if (mode === "land") {
      if (i < 110) {
        p = 0.2;
        s = 0;
        y = 0.1;
        l = -0.8;
      } else if (i < 200) {
        p = 0;
        s = 0;
        y = i < 160 ? 0.6 : -0.6;
        l = 0;
      } else {
        p = 0.6;
        s = 0.3;
        y = 0.2;
        l = 1;
      }
      out.push([p, y, s, l]);
      continue;
    }
    if (mode === "wall") {
      p = i < 180 ? 1 : -0.8;
      y = i >= 120 && i < 180 ? 0.8 : 0;
      s = i >= 150 && i < 220 ? 0.5 : 0;
      l = 0;
      out.push([p, y, s, l]);
      continue;
    }
    if (mode === "roof") {
      if (i < 130) {
        p = 0;
        y = 0;
        s = 0;
        l = -0.7;
      } else if (i < 210) {
        p = 0;
        y = 0.4;
        s = 0;
        l = 0;
      } else {
        p = 0.4;
        y = 0;
        s = 0;
        l = 1;
      }
      out.push([p, y, s, l]);
      continue;
    }
    if (mode === "ceiling") {
      out.push([0.8, 0.3, -0.4, 1]);
      continue;
    }
    if (mode === "edge") {
      out.push([1, 0, 0, 0.1]);
      continue;
    }
    if (mode === "sea") {
      out.push([0.3, 0.2, 0, i < 150 ? -0.9 : 0.7]);
      continue;
    }
    if (mode === "fast") {
      out.push([1, 0, 1, -0.4]);
      continue;
    }
    if (hold <= 0) {
      p = pick([-1, -0.5, 0, 0.5, 1, 1]);
      y = pick([-1, -0.4, 0, 0, 0.4, 1]);
      s = pick([-1, -0.5, 0, 0, 0.5, 1]);
      l = pick([-1, -0.5, 0, 0, 0.4, 1]);
      hold = int(10, 35);
    }
    hold--;
    out.push([p, y, s, l]);
  }
  return out;
}

function runHeliStep(
  name: string,
  mapKind: "land" | "landBoxes" | "sea",
  start: StepRun["start"],
  ticks: number[][],
): StepRun {
  const map = mapKind === "land" ? LAND : mapKind === "landBoxes" ? LAND_BOXES : SEA;
  let pose: HeliPose = { x: start.x, y: start.y, z: start.z, rotY: start.rotY, tilt: start.tilt, roll: start.roll };
  let motion: HeliMotion = { vx: start.vx, vy: start.vy, vz: start.vz };
  const out: number[][] = [];
  for (const [pitch, yaw, strafe, lift] of ticks) {
    const input: HeliInput = { pitch: pitch!, yaw: yaw!, strafe: strafe!, lift: lift! };
    const r = heliStep(map, pose, motion, input, DT);
    pose = r.pose;
    motion = r.motion;
    out.push([pose.x, pose.y, pose.z, pose.rotY, pose.tilt, pose.roll, motion.vx, motion.vy, motion.vz, r.grounded ? 1 : 0, r.impact]);
  }
  return { name, map: mapKind, start, ticks, out };
}

const stepRuns: StepRun[] = [];
// 0..9: 10 chuỗi bay tự do trên frontier
for (let k = 0; k < 10; k++) {
  const x = num(-120, 120);
  const z = num(-120, 120);
  const g = heliGround(LAND, x, z);
  const onG = k % 3 === 0;
  stepRuns.push(
    runHeliStep(
      `frontier_${k}`,
      "land",
      {
        x,
        y: onG ? g : g + num(5, 60),
        z,
        rotY: num(-Math.PI, Math.PI),
        tilt: onG ? 0 : num(-0.2, 0.2),
        roll: onG ? 0 : num(-0.2, 0.2),
        vx: onG ? 0 : num(-15, 15),
        vy: onG ? 0 : num(-3, 3),
        vz: onG ? 0 : num(-15, 15),
      },
      genControls(STEP_TICKS, "random"),
    ),
  );
}
// 10..15: 6 chuỗi tương tác khối (đâm tường, đậu nóc nhà, chạm đĩa quạt, xoay kẹt tường, bay quanh khối)
stepRuns.push(
  runHeliStep(
    "wall_crash_and_turn",
    "landBoxes",
    { x: 2, y: hAt(18, 0) + 2, z: 0, rotY: Math.PI / 2, tilt: 0, roll: 0, vx: 12, vy: 0, vz: 0 },
    genControls(STEP_TICKS, "wall"),
  ),
);
stepRuns.push(
  runHeliStep(
    "roof_landing_pad",
    "landBoxes",
    { x: 40, y: hAt(40, 20) + 14, z: 20, rotY: 0.2, tilt: 0.1, roll: -0.1, vx: 0, vy: -1, vz: 0 },
    genControls(STEP_TICKS, "roof"),
  ),
);
stepRuns.push(
  runHeliStep(
    "rotor_clip_tower",
    "landBoxes",
    { x: -70, y: hAt(-55, -25) + 12.5, z: -25, rotY: Math.PI / 2, tilt: 0.2, roll: 0, vx: 16, vy: 0, vz: 0 },
    genControls(STEP_TICKS, "wall"),
  ),
);
stepRuns.push(
  runHeliStep(
    "pitched_roof_approach",
    "landBoxes",
    { x: 0, y: hAt(0, -35) + 6, z: -50, rotY: 0, tilt: 0.1, roll: 0, vx: 0, vy: -1, vz: 10 },
    genControls(STEP_TICKS, "random"),
  ),
);
for (let k = 0; k < 2; k++) {
  const x = num(-60, 60);
  const z = num(-60, 60);
  stepRuns.push(
    runHeliStep(
      `boxes_free_${k}`,
      "landBoxes",
      { x, y: hAt(x, z) + num(3, 25), z, rotY: num(-Math.PI, Math.PI), tilt: 0, roll: 0, vx: num(-10, 10), vy: 0, vz: num(-10, 10) },
      genControls(STEP_TICKS, "random"),
    ),
  );
}
// 16..19: 4 chuỗi đáp đất, đệm khí, đậu yên, cất cánh
for (let k = 0; k < 4; k++) {
  const x = num(-80, 80);
  const z = num(-80, 80);
  const g = heliGround(LAND, x, z);
  stepRuns.push(
    runHeliStep(
      `landing_seq_${k}`,
      "land",
      { x, y: g + 14 + k * 2, z, rotY: num(-2, 2), tilt: 0.1, roll: -0.05, vx: 4, vy: -2, vz: 2 },
      genControls(STEP_TICKS, "land"),
    ),
  );
}
// 20..23: 4 chuỗi biên (trần bay, mép bản đồ, mặt biển, tốc độ tối đa)
stepRuns.push(
  runHeliStep(
    "ceiling_cap",
    "land",
    { x: 0, y: 135, z: 0, rotY: 0.4, tilt: 0, roll: 0, vx: 5, vy: 5, vz: 5 },
    genControls(STEP_TICKS, "ceiling"),
  ),
);
stepRuns.push(
  runHeliStep(
    "map_boundary",
    "land",
    { x: 0, y: 50, z: 210, rotY: 0, tilt: 0.3, roll: 0, vx: 0, vy: 0, vz: 38 },
    genControls(STEP_TICKS, "edge"),
  ),
);
stepRuns.push(
  runHeliStep(
    "sea_touch_and_lift",
    "sea",
    { x: -80, y: 12, z: 0, rotY: 0.5, tilt: 0, roll: 0, vx: 3, vy: -2, vz: 3 },
    genControls(STEP_TICKS, "sea"),
  ),
);
stepRuns.push(
  runHeliStep(
    "max_speed_clamp",
    "land",
    { x: -180, y: 70, z: -180, rotY: 0.7, tilt: 0.4, roll: 0.35, vx: 20, vy: 0, vz: 20 },
    genControls(STEP_TICKS, "fast"),
  ),
);

// ---------------------------------------------------------------------------- nhóm 4: heliMoveOk

const moveOkCases: any[] = [];
for (let k = 0; k < 50; k++) {
  const from = { x: num(-120, 120), y: 0, z: num(-120, 120) };
  from.y = heliGround(LAND_BOXES, from.x, from.z) + num(1, 50);
  const elapsed = pick([0.05, 0.1, 0.2, 0.5, 1.0]);
  let to = { x: from.x + num(-4, 4), y: from.y + num(-1.5, 1.5), z: from.z + num(-4, 4), rotY: num(-Math.PI, Math.PI) };
  if (k % 7 === 1) to.x = from.x + HELI.maxSpeed * 1.6 * elapsed + 2; // quá nhanh ngang
  else if (k % 7 === 2) to.y = from.y + HELI.sink * 2 * elapsed + 2; // quá nhanh dọc
  else if (k % 7 === 3) to.y = HELI.ceiling + 2; // vượt trần
  else if (k % 7 === 4) {
    to.x = 300;
    to.z = 100;
  } // ngoài biên
  else if (k % 7 === 5) to.y = heliGround(LAND_BOXES, to.x, to.z) - 1.2; // dưới đất
  else if (k % 7 === 6) {
    // chui vào tường (18, 0)
    to = { x: 18, y: hAt(18, 0) + 1.5, z: 0, rotY: 0 };
    from.x = 15;
    from.y = to.y;
    from.z = 0;
  }
  moveOkCases.push({ from, to, elapsed, out: heliMoveOk(LAND_BOXES, from, to, elapsed) });
}

// ---------------------------------------------------------------------------- nhóm 5: HeliWeapons + server Air.rocket

const rocketLeadCases: any[] = [];
for (let k = 0; k < 25; k++) {
  const o: [number, number, number] = [num(-50, 50), num(10, 80), num(-50, 50)];
  const p: [number, number, number] = [num(-200, 200), num(0, 30), num(-200, 200)];
  rocketLeadCases.push({ o, p, out: rocketLead(o[0], o[1], o[2], p[0], p[1], p[2]) });
}

const clampRocketCases: any[] = [];
for (let k = 0; k < 30; k++) {
  const rotY = num(-Math.PI, Math.PI);
  const yaw = num(-Math.PI * 1.5, Math.PI * 1.5);
  const pitch = num(-1.5, 1.0);
  clampRocketCases.push({ rotY, yaw, pitch, out: clampRocketAim(rotY, yaw, pitch) });
}

const rocketMuzzleCases: any[] = [];
for (let k = 0; k < 30; k++) {
  const pose: HeliPose = { x: num(-50, 50), y: num(5, 50), z: num(-50, 50), rotY: num(-Math.PI, Math.PI), tilt: num(-0.42, 0.42), roll: num(-0.36, 0.36) };
  const podIdx = k % 4;
  const yaw = num(-Math.PI, Math.PI);
  const pitch = num(-1.2, 0.6);
  const m = heliRocketMuzzle(pose, podIdx);
  const a = heliRocketAim(pose, podIdx, yaw, pitch);
  rocketMuzzleCases.push({ pose, k: podIdx, yaw, pitch, mo: m.o, md: m.d, ao: a.o, ad: a.d });
}

const doorCases: any[] = [];
for (let k = 0; k < 30; k++) {
  const seat = k % 2 === 0 ? 1 : 2;
  const rotY = num(-Math.PI, Math.PI);
  const yaw = num(-Math.PI * 1.5, Math.PI * 1.5);
  const slack = k % 3 === 0 ? 0.15 : 0;
  doorCases.push({
    seat,
    rotY,
    yaw,
    slack,
    center: doorCenter(seat, rotY),
    clamp: clampDoor(seat, rotY, yaw),
    inside: inDoorArc(seat, rotY, yaw, slack),
  });
}

// Chuỗi gọi server Air.rocket (kiểm tra hồi chiêu, luân phiên ống, tản Rand, hết đạn, sai lái)
const serverRocketRun = (() => {
  const stub = createAirStub(LAND, false, true);
  const v = { id: "h1", team: "red", kind: "heli", driver: "p1", x: 10, y: 25, z: -5, rotY: 0.4, tilt: 0.1, roll: -0.05, hp: 1000, rockets: 4, flares: 6, alert: 0, moving: true };
  stub.room.state.vehicles.set("h1", v);
  const calls: any[] = [];
  const cmds = [
    { now: 1000, pid: "p1", yaw: 0.4, pitch: -0.1, fighting: true },
    { now: 1100, pid: "p1", yaw: 0.5, pitch: -0.1, fighting: true }, // hồi chiêu
    { now: 1187, pid: "p1", yaw: 0.5, pitch: -0.2, fighting: true }, // 1000 + 220*0.85 = 1187 -> bắn được!
    { now: 1500, pid: "other", yaw: 0.4, pitch: 0, fighting: true }, // không phải driver
    { now: 1600, pid: "p1", yaw: 0.4, pitch: 0, fighting: false }, // !fighting
    { now: 1700, pid: "p1", yaw: 1.8, pitch: -0.5, fighting: true }, // nón ngắm kẹp lại
    { now: 2000, pid: "p1", yaw: 0.1, pitch: 0.1, fighting: true }, // quả thứ 4 -> hết rocket
    { now: 2500, pid: "p1", yaw: 0.1, pitch: 0.1, fighting: true }, // hết đạn -> bỏ qua
  ];
  for (const c of cmds) {
    stub._fighting = c.fighting;
    const beforeEv = stub.events.length;
    withEnv(c.now, () => stub.rocket(c.pid, "h1", v, c.yaw, c.pitch));
    calls.push({
      ...c,
      rand: takeTape(),
      rocketsAfter: v.rockets,
      events: stub.events.slice(beforeEv),
    });
  }
  return { start: { x: 10, y: 25, z: -5, rotY: 0.4, tilt: 0.1, roll: -0.05, rockets: 4 }, calls };
})();

// ---------------------------------------------------------------------------- nhóm 6: Missile

const lockCases: any[] = [];
for (let k = 0; k < 30; k++) {
  const hasPrev = k % 5 !== 0;
  const prev: LockState | null = hasPrev ? { vid: k % 7 === 0 ? "h2" : "h1", held: num(0, 2.5), at: 1000 } : null;
  const dtMs = pick([50, 200, 499, 500, 501, 800]);
  const now = 1000 + dtMs;
  const next = advanceLock(prev, "h1", now);
  const checkAt = now + pick([0, 400, 500, 501]);
  lockCases.push({ prev, vid: "h1", now, next, checkAt, ready: lockReady(next, checkAt) });
}

const turnTowardCases: any[] = [];
for (let k = 0; k < 30; k++) {
  let dx = num(-1, 1);
  let dy = num(-1, 1);
  let dz = num(-1, 1);
  const dl = Math.hypot(dx, dy, dz) || 1;
  const d: [number, number, number] = [dx / dl, dy / dl, dz / dl];
  let want: [number, number, number] = [num(-1, 1), num(-1, 1), num(-1, 1)];
  if (k === 0) want = [0, 0, 0]; // wl < 1e-6
  if (k === 1) want = [-d[0], -d[1], -d[2]]; // ngược chiều hoàn toàn
  const maxAngle = k % 4 === 0 ? 3.5 : num(0.02, 0.5);
  turnTowardCases.push({ d, want, maxAngle, out: turnToward(d, want, maxAngle) });
}

const flareDecoyCases: any[] = [];
for (const [dist, roll] of [
  [0, 0],
  [420, 0.9499],
  [420, 0.95],
  [420.01, 0.1],
  [100, 0.95],
  [300, 0.5],
]) {
  flareDecoyCases.push({ dist, roll, out: flareDecoys(dist, roll) });
}
for (let k = 0; k < 14; k++) {
  const dist = num(50, 500);
  const roll = num(0, 1);
  flareDecoyCases.push({ dist, roll, out: flareDecoys(dist, roll) });
}

const missileStepRuns: any[] = [];
for (let k = 0; k < 6; k++) {
  const guided = k < 4;
  const m: MissileState = {
    x: num(-20, 20),
    y: num(5, 30),
    z: num(-20, 20),
    dx: 1,
    dy: 0.2,
    dz: 0,
    speed: MISSILE.speed,
    age: 0,
    target: guided ? "h1" : "",
    decoy: null,
  };
  const dl = Math.hypot(m.dx, m.dy, m.dz);
  m.dx /= dl;
  m.dy /= dl;
  m.dz /= dl;
  const start = { ...m };
  const steps: any[] = [];
  for (let i = 0; i < 100; i++) {
    const aim = guided ? { x: 180 + Math.sin(i * 0.08) * 30, y: 40 + (k % 2) * 15, z: Math.cos(i * 0.08) * 40 } : null;
    const len = missileStep(m, aim, DT);
    steps.push({ aim, len, x: m.x, y: m.y, z: m.z, dx: m.dx, dy: m.dy, dz: m.dz, speed: m.speed, age: m.age });
  }
  missileStepRuns.push({ start, steps });
}

// ---------------------------------------------------------------------------- nhóm 7: AirSim (cắt từ apps/server/src/battle/air.ts)

type AirSimCmd =
  | { op: "arm"; vid: string; now: number }
  | { op: "lock"; pid: string; vid: string; now: number }
  | { op: "fireMissile"; pid: string; o: [number, number, number]; dir: [number, number, number]; now: number }
  | { op: "flare"; pid: string; now: number }
  | { op: "move"; pid: string; vid: string; msg: { x: number; y: number; z: number; rotY: number; tilt?: number; roll?: number; impact?: number; moving: boolean }; now: number }
  | { op: "rocket"; pid: string; vid: string; yaw: number; pitch: number; now: number }
  | { op: "tick"; dt: number; now: number }
  | { op: "setPilot"; vid: string; driver: string }
  | { op: "setActive"; pid: string; item: string }
  | { op: "setPlayerPos"; pid: string; x: number; y: number; z: number }
  | { op: "setHeliFlares"; vid: string; flares: number }
  | { op: "setHeliAmmo"; vid: string; rockets: number; flares: number };

function runAirSimScenario(name: string, mapKind: "landBoxes" | "sea", solo: boolean, initVehicles: any[], initPlayers: any[], cmds: AirSimCmd[]) {
  const map = mapKind === "landBoxes" ? LAND_BOXES : SEA;
  const stub = createAirStub(map, solo, true);
  for (const v of initVehicles) stub.room.state.vehicles.set(v.id, { ...v });
  for (const p of initPlayers) stub.room.state.players.set(p.id, { ...p });

  const trace: any[] = [];
  for (const c of cmds) {
    const beforeEv = stub.events.length;
    let ret: any = null;
    if (c.op === "arm") stub.arm(c.vid, stub.room.state.vehicles.get(c.vid));
    else if (c.op === "lock") withEnv(c.now, () => stub.lock(c.pid, c.vid));
    else if (c.op === "fireMissile") withEnv(c.now, () => stub.fireMissile(c.pid, c.o, c.dir));
    else if (c.op === "flare") withEnv(c.now, () => stub.flare(c.pid));
    else if (c.op === "move") ret = withEnv(c.now, () => stub.move(c.pid, c.vid, stub.room.state.vehicles.get(c.vid), c.msg));
    else if (c.op === "rocket") withEnv(c.now, () => stub.rocket(c.pid, c.vid, stub.room.state.vehicles.get(c.vid), c.yaw, c.pitch));
    else if (c.op === "tick") withEnv(c.now, () => stub.tick(c.dt));
    else if (c.op === "setPilot") stub.room.state.vehicles.get(c.vid).driver = c.driver;
    else if (c.op === "setActive") {
      const pl = stub.room.state.players.get(c.pid);
      pl.kit = { active: "slot", slot: c.item };
    } else if (c.op === "setPlayerPos") {
      const pl = stub.room.state.players.get(c.pid);
      pl.x = c.x;
      pl.y = c.y;
      pl.z = c.z;
    } else if (c.op === "setHeliFlares") stub.room.state.vehicles.get(c.vid).flares = c.flares;
    else if (c.op === "setHeliAmmo") {
      const hv = stub.room.state.vehicles.get(c.vid);
      hv.rockets = c.rockets;
      hv.flares = c.flares;
    }
    const rand = takeTape();
    const evs = stub.events.slice(beforeEv);
    if (c.op === "move" || c.op === "fireMissile" || c.op === "flare" || c.op === "rocket" || c.op === "tick" || c.op === "lock") {
      trace.push({
        op: c.op,
        ret,
        rand,
        events: evs,
        vehicles: [...stub.room.state.vehicles.values()].map((v: any) => ({
          id: v.id,
          x: v.x,
          y: v.y,
          z: v.z,
          rotY: v.rotY,
          tilt: v.tilt,
          roll: v.roll,
          hp: v.hp,
          rockets: v.rockets,
          flares: v.flares,
          alert: v.alert,
          moving: v.moving,
        })),
        missiles: stub.missiles.length,
        locks: [...stub.locks.entries()].map(([k, l]: [string, LockState]) => ({ pid: k, vid: l.vid, held: l.held, at: l.at })),
        flareBurn: [...stub.flareBurn.entries()].map(([k, v]: [string, number]) => ({ vid: k, left: v })),
      });
    }
  }
  return { name, map: mapKind, solo, initVehicles, initPlayers, cmds, trace };
}

const airSimRuns: any[] = [];

// Kịch bản A: heli không người lái rơi chạm đất (đất khô) + rơi lên nóc khối + xác rơi + nạp đạn sân đỗ
{
  const gDry = heliGround(LAND_BOXES, 25, 25);
  const roofTop = hAt(40, 20) + 4;
  const cmds: AirSimCmd[] = [
    { op: "arm", vid: "hHome", now: 0 },
    { op: "setHeliAmmo", vid: "hHome", rockets: 28, flares: 4 },
  ];
  let now = 0;
  for (let i = 0; i < 60; i++) {
    now += 50;
    cmds.push({ op: "tick", dt: 0.05, now });
  }
  airSimRuns.push(
    runAirSimScenario(
      "unmanned_roof_wreck_rearm",
      "landBoxes",
      false,
      [
        { id: "hFall", team: "red", kind: "heli", driver: "", x: 25, y: gDry + 10.1, z: 25, rotY: 0.2, tilt: 0.3, roll: -0.2, hp: 1000, rockets: 32, flares: 6, alert: 0, moving: false },
        { id: "hRoof", team: "red", kind: "heli", driver: "", x: 40, y: roofTop + 6.1, z: 20, rotY: 0, tilt: 0.2, roll: 0.2, hp: 1000, rockets: 32, flares: 6, alert: 0, moving: false },
        { id: "hWreck", team: "red", kind: "heli", driver: "", x: -20, y: hAt(-20, 0) + 18, z: 0, rotY: 0, tilt: 0, roll: 0, hp: 0, rockets: 0, flares: 0, alert: 2, moving: false },
        { id: "hHome", team: "blue", kind: "heli", driver: "", x: 70, y: heliGround(LAND_BOXES, 70, 70), z: 70, rotY: 0, tilt: 0, roll: 0, hp: 1000, rockets: 32, flares: 6, alert: 0, moving: false },
      ],
      [],
      cmds,
    ),
  );
}

// Kịch bản B: ngập nước dưới biển
{
  const cmds: AirSimCmd[] = [];
  let now = 0;
  for (let i = 0; i < 20; i++) {
    now += 50;
    cmds.push({ op: "tick", dt: 0.05, now });
  }
  airSimRuns.push(
    runAirSimScenario(
      "sea_drown",
      "sea",
      false,
      [{ id: "hSea", team: "red", kind: "heli", driver: "p1", x: -80, y: 0.1, z: 0, rotY: 0, tilt: 0, roll: 0, hp: 1000, rockets: 32, flares: 6, alert: 0, moving: false }],
      [{ id: "p1", alive: true, vehicle: "hSea", x: -80, y: 0.1, z: 0, team: "red", kit: { active: "slot", slot: "" } }],
      cmds,
    ),
  );
}

// Kịch bản C: khoá AA (tường chắn, đồng đội, ngắt quãng), bắn tên lửa, tự thả pháo sáng mồi, lần 2 trúng trực thăng
{
  const gS = hAt(-40, 0);
  const gH = hAt(60, 0);
  const cmds: AirSimCmd[] = [
    { op: "arm", vid: "h1", now: 0 },
    // sWall bị tường ở (18, 0) chặn; sMate cùng phe; s1 ngắm hợp lệ
    { op: "lock", pid: "sWall", vid: "h1", now: 100 },
    { op: "lock", pid: "sMate", vid: "h1", now: 100 },
    { op: "lock", pid: "s1", vid: "h1", now: 100 },
    { op: "lock", pid: "s1", vid: "h1", now: 500 },
    { op: "lock", pid: "s1", vid: "h1", now: 1100 }, // ngắt 600 ms > 500 ms -> khoá lại từ 0
  ];
  let now = 1100;
  for (let i = 0; i < 7; i++) {
    now += 400;
    cmds.push({ op: "lock", pid: "s1", vid: "h1", now });
  }
  // Khoá đã chín ở now=3900 -> bắn từ (-40, gS+2, 0) hướng về h1; đồng thời s2 bắn không khoá (bay thẳng)
  cmds.push({ op: "fireMissile", pid: "s1", o: [-40, gS + 2, 0], dir: [0.95, 0.25, 0.1], now: 3950 });
  cmds.push({ op: "fireMissile", pid: "s2", o: [-40, gS + 2, 10], dir: [0.9, 0.05, 0.2], now: 3960 });
  // Mô phỏng tới khi tên lửa s1 vào <220m, h1 tự thả pháo sáng mồi, tên lửa nổ theo mồi hoặc chạm đất
  for (let i = 0; i < 110; i++) {
    now += 50;
    cmds.push({ op: "tick", dt: 0.05, now });
  }
  // Hết pháo sáng (số lượng = 0), s1 khoá lại và bắn phát trúng đích
  cmds.push({ op: "setHeliFlares", vid: "h1", flares: 0 });
  for (let i = 0; i < 8; i++) {
    now += 400;
    cmds.push({ op: "lock", pid: "s1", vid: "h1", now });
  }
  cmds.push({ op: "fireMissile", pid: "s1", o: [-40, gS + 2, 0], dir: [0.92, 0.35, 0.05], now: now + 50 });
  now += 50;
  for (let i = 0; i < 60; i++) {
    now += 50;
    cmds.push({ op: "tick", dt: 0.05, now });
  }
  airSimRuns.push(
    runAirSimScenario(
      "aa_lock_flare_decoy_hit",
      "landBoxes",
      false,
      [{ id: "h1", team: "red", kind: "heli", driver: "p1", x: 60, y: gH + 38, z: 0, rotY: 0, tilt: 0, roll: 0, hp: 1000, rockets: 32, flares: 1, alert: 0, moving: false }],
      [
        { id: "p1", alive: true, vehicle: "h1", x: 60, y: gH + 38, z: 0, team: "red", kit: { active: "slot", slot: "" } },
        { id: "s1", alive: true, vehicle: "", x: -40, y: gS, z: 0, team: "blue", kit: { active: "slot", slot: "igla" } },
        { id: "s2", alive: true, vehicle: "", x: -40, y: gS, z: 10, team: "blue", kit: { active: "slot", slot: "igla" } },
        { id: "sWall", alive: true, vehicle: "", x: 10, y: hAt(10, 0), z: 0, team: "blue", kit: { active: "slot", slot: "igla" } },
        { id: "sMate", alive: true, vehicle: "", x: -40, y: gS, z: 5, team: "red", kit: { active: "slot", slot: "igla" } },
      ],
      cmds,
    ),
  );
}

// Kịch bản D: AirSim.move (hợp lệ, dịch chuyển tức thời bị correct, rơi mạnh sát đất tự tính va chạm, clamp tilt/roll) + rocket + manual flare
{
  const g0 = heliGround(LAND_BOXES, -80, 40);
  airSimRuns.push(
    runAirSimScenario(
      "pilot_move_and_rocket",
      "landBoxes",
      false,
      [{ id: "h1", team: "red", kind: "heli", driver: "p1", x: -80, y: g0 + 2, z: 40, rotY: 0, tilt: 0, roll: 0, hp: 1000, rockets: 32, flares: 6, alert: 0, moving: false }],
      [{ id: "p1", alive: true, vehicle: "h1", x: -80, y: g0 + 2, z: 40, team: "red", kit: { active: "slot", slot: "" } }],
      [
        { op: "arm", vid: "h1", now: 0 },
        { op: "move", pid: "p1", vid: "h1", msg: { x: -80, y: g0 + 1.8, z: 40.5, rotY: 0.2, tilt: 0.6, roll: -0.7, impact: 0, moving: true }, now: 1000 },
        { op: "move", pid: "p1", vid: "h1", msg: { x: 40, y: g0 + 1.8, z: 40.5, rotY: 0.2, moving: true }, now: 1100 },
        // elapsed = 0.2s (do lần 1100 bị reject), dy = -1.5 -> vy = -7.5 < -5.5 -> server tự tính impact = 7.5
        { op: "move", pid: "p1", vid: "h1", msg: { x: -80, y: g0 + 0.3, z: 40.6, rotY: 0.2, tilt: 0.1, roll: 0, impact: 2, moving: true }, now: 1200 },
        { op: "rocket", pid: "p1", vid: "h1", yaw: 0.2, pitch: -0.1, now: 1400 },
        { op: "rocket", pid: "p1", vid: "h1", yaw: 0.2, pitch: -0.1, now: 1450 },
        { op: "rocket", pid: "p1", vid: "h1", yaw: 0.4, pitch: -0.3, now: 1650 },
        { op: "flare", pid: "p1", now: 4100 },
        { op: "flare", pid: "p1", now: 5000 }, // cooldown
        { op: "move", pid: "p1", vid: "h1", msg: { x: -80, y: g0 + 0.4, z: 40.7, rotY: 0.2, impact: 85, moving: false }, now: 5200 },
      ],
    ),
  );
}

// ---------------------------------------------------------------------------- nhóm 8: AirStreaks (TOW + UAV)

const towSteerCases: any[] = [];
for (let k = 0; k < 30; k++) {
  const dl = [num(-1, 1), num(-0.5, 0.5), num(-1, 1)];
  const dlLen = Math.hypot(dl[0]!, dl[1]!, dl[2]!) || 1;
  const dir: [number, number, number] = [dl[0]! / dlLen, dl[1]! / dlLen, dl[2]! / dlLen];
  const pos: [number, number, number] = [num(-50, 50), num(1, 20), num(-50, 50)];
  const eye: [number, number, number] = [num(-50, 50), num(1, 10), num(-50, 50)];
  const al = [num(-1, 1), num(-0.4, 0.6), num(-1, 1)];
  const alLen = Math.hypot(al[0]!, al[1]!, al[2]!) || 1;
  const aim: [number, number, number] = [al[0]! / alLen, al[1]! / alLen, al[2]! / alLen];
  const maxTurn = k % 5 === 0 ? 5 : num(0.02, 0.3);
  towSteerCases.push({ dir, pos, eye, aim, maxTurn, out: towSteer(dir, pos, eye, aim, maxTurn) });
}

const towWiredCases: any[] = [];
{
  const players = new Map<string, any>();
  const sStub: any = {
    clock: 10.0,
    room: { state: { players } },
  };
  for (let k = 0; k < 20; k++) {
    const alive = k % 5 !== 0;
    const vehicle = k % 6 === 0 ? "v1" : "";
    const active = pick(["primary1", "primary2", "pistol", "gadget"] as const);
    const held = k % 4 === 0 ? "igla" : "tow";
    const wireAt = 10.0 - pick([0.0, 0.2, 0.45, 0.46, 0.9]);
    players.set("p1", { alive, vehicle, kit: { active, primary1: held, primary2: held, pistol: held, gadget: held } });
    const out = streakWiredFn.call(sStub, { owner: "p1", wireAt });
    const heldArg = active === "primary1" || active === "primary2" || active === "pistol" ? held : "";
    towWiredCases.push({ ownerAlive: alive, ownerInVehicle: !!vehicle, heldItem: heldArg, clock: sStub.clock, wireAt, out });
  }
}

// UAV countdown & one-per-team từ server streaks.ts (uav + tick)
const uavRun = (() => {
  const traps = new Map<string, any>();
  const players = new Map<string, any>([
    ["pB", { name: "B", team: "blue" }],
    ["pR", { name: "R", team: "red" }],
  ]);
  const sStub: any = {
    seq: 0,
    clock: 0,
    uavs: new Map<string, { team: string; left: number }>(),
    strikes: [],
    missiles: [],
    announce: () => {},
    reject: () => {},
    tickStrikes: () => {},
    tickMissiles: () => {},
    room: { state: { traps, players } },
  };
  const ok1 = streakUavFn.call(sStub, "pB", "blue");
  const okDup = streakUavFn.call(sStub, "pB", "blue");
  const okRed = streakUavFn.call(sStub, "pR", "red");
  const ticks: any[] = [];
  for (let i = 0; i < 610; i++) {
    streakTickFn.call(sStub, DT);
    const blueEntry = [...sStub.uavs.entries()].find(([, u]: [string, any]) => u.team === "blue");
    const trap = blueEntry ? traps.get(blueEntry[0]) : undefined;
    if (i < 5 || i > 595 || i % 60 === 0) {
      ticks.push({
        step: i,
        alive: !!blueEntry,
        left: blueEntry ? blueEntry[1].left : null,
        hpShown: trap ? trap.hp : null,
      });
    }
  }
  return { ok1, okDup, okRed, ticks };
})();

// ---------------------------------------------------------------------------- ghi JSON

const doc = {
  meta: {
    generator: "scripts/unity/vectors/air.ts",
    dt: DT,
    stepTicks: STEP_TICKS,
    terrain: "frontier worldSeed 4242 (analytic heightAt) + 9 boxes + 4 trees; sea h = -2.5 + 0.05 x",
  },
  boxes: BOXES.map((b) => ({
    x: b.x,
    y: b.y,
    z: b.z,
    w: b.w,
    h: b.h,
    d: b.d,
    rot: b.rot,
    pitch: b.pitch,
    mat: b.mat,
    solid: b.solid,
    part: b.part ?? "none",
    deck: !!b.deck,
  })),
  trees: TREES.map((t, i) => ({ x: t.x, z: t.z, dead: TREE_DEAD[i]! })),
  constants,
  obb: obbCases,
  ground: groundCases,
  probe: probeCases,
  fits: fitsCases,
  crashDamage: crashDamageCases,
  heliStep: stepRuns,
  moveOk: moveOkCases,
  rocketLead: rocketLeadCases,
  clampRocketAim: clampRocketCases,
  rocketMuzzle: rocketMuzzleCases,
  door: doorCases,
  serverRocket: serverRocketRun,
  lock: lockCases,
  turnToward: turnTowardCases,
  flareDecoys: flareDecoyCases,
  missileStep: missileStepRuns,
  airSim: airSimRuns,
  towSteer: towSteerCases,
  towWired: towWiredCases,
  uav: uavRun,
};

const totalCases =
  obbCases.length +
  groundCases.length +
  probeCases.length +
  fitsCases.length +
  crashDamageCases.length +
  stepRuns.length +
  moveOkCases.length +
  rocketLeadCases.length +
  clampRocketCases.length +
  rocketMuzzleCases.length +
  doorCases.length +
  serverRocketRun.calls.length +
  lockCases.length +
  turnTowardCases.length +
  flareDecoyCases.length +
  missileStepRuns.length +
  airSimRuns.length +
  towSteerCases.length +
  towWiredCases.length +
  uavRun.ticks.length;

mkdirSync(dirname(OUT), { recursive: true });
writeFileSync(OUT, JSON.stringify(doc));
console.log(`ghi ${OUT}: ${totalCases} ca (${stepRuns.length} chuỗi heliStep × ${STEP_TICKS} tick)`);
