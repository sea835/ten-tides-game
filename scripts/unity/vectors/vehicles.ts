// Sinh vector đối chiếu cho Core/Vehicles (C#): apps/unity/CoreTests~/Vectors/vehicles.json. Chạy tay:
// `npx tsx scripts/unity/vectors/vehicles.ts` (không nằm trong package.json).
//
// Phần nào import được thì dùng thẳng từ packages/content/src (xe tăng, jeep, thuyền, RHIB, giáp, cối, đạn đạo, dốc).
// Phần nằm trong class máy chủ (server) thì cắt đúng thân hàm bằng neo "  tên(" rồi chạy với `this` giả (launch,
// exitSpot của Vehicles; stepShell, fire của Emplacements). Math.random được thay bằng dãy cố định theo thứ tự gọi.
// Mặt đất: địa hình giải tích của bản đồ frontier (mapForState, worldSeed cố định), KHÔNG có khối (buildIndex([])),
// cây bỏ (world.trees rỗng). Thuyền / RHIB chạy trên biển giả: h(x, z) = −2.5 + 0.05·x (mép bờ ở x = 50). Khối tường
// có các ca riêng trong NUnit. Phần không cắt được (luật damage, move, driveAI, tickBot, aim của client) kiểm tay trong
// CoreTests~/VehiclesTests.cs, ghi dòng TS.
import { readFileSync, writeFileSync, mkdirSync } from "node:fs";
import { createRequire } from "node:module";
import { dirname, join, resolve } from "node:path";
import { fileURLToPath } from "node:url";
import { mapForState } from "../../../packages/content/src/warMaps.ts";
import { buildIndex, insideBox, raycastBoxes, raycastTerrain, raycastTrunks } from "../../../packages/content/src/battle.ts";
import { projectileAt, flightTime, bulletSteps, BULLET_GRAVITY } from "../../../packages/content/src/battleItems.ts";
import { TANK, cannonMuzzle, cannonPitch, rayBody, tankFits, tankGround } from "../../../packages/content/src/squad.ts";
import { armorFactor, boatFits, jeepFits, mountMuzzle, rayVehicle, seatPos, trackHit, vehicleFits, vehicleSpec, vehicleStep, vehicleY, isBoat, BOAT, RHIB, JEEP, MOUNT, HULL_ARMOR, TRACKS_SECONDS, WRECK_SECONDS } from "../../../packages/content/src/vehicles.ts";
import { MORTAR, NEST, clampElevation, clampTraverse, inTraverse, mortarDir, mortarElevationFor, mortarFlightTime, mortarImpact, mortarMuzzle, mortarRange } from "../../../packages/content/src/emplacements.ts";
import { HYDRA, heliGround } from "../../../packages/content/src/aircraft.ts";

const REPO_ROOT = resolve(dirname(fileURLToPath(import.meta.url)), "../../..");
const OUT = join(REPO_ROOT, "apps/unity/CoreTests~/Vectors/vehicles.json");
const SERVER_VEHICLES = join(REPO_ROOT, "apps/server/src/battle/vehicles.ts");
const SERVER_EMPLACEMENTS = join(REPO_ROOT, "apps/server/src/battle/emplacements.ts");

// PRNG mulberry32, hạt cố định (như fire.ts).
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
const R = rng(20260708);
const num = (lo: number, hi: number) => lo + R() * (hi - lo);
const int = (lo: number, hi: number) => lo + Math.floor(R() * (hi - lo + 1));
const pick = <T,>(xs: readonly T[]): T => xs[Math.floor(R() * xs.length)]!;

const DT = 1 / 30;
const TICKS = 200;

// ---------------------------------------------------------------------------- bản đồ

const frontier = mapForState({ battleMode: "war", worldSeed: 4242, settings: { warMap: "frontier" } });
const landWorld = { heightAt: (x: number, z: number) => frontier.world.heightAt(x, z), trees: [] as unknown[] };
const LAND: any = { world: landWorld, index: buildIndex([]), half: 240 };
const seaWorld = { heightAt: (x: number, _z: number) => -2.5 + 0.05 * x, trees: [] as unknown[] };
const SEA: any = { world: seaWorld, index: buildIndex([]), half: 240 };

// ---------------------------------------------------------------------------- cắt hàm từ máy chủ

const esbuild = createRequire(join(REPO_ROOT, "node_modules/tsx/package.json"))("esbuild") as typeof import("esbuild");

/** Thân hàm (class method) từ dòng "  [private ]name(" tới "\n  }" đầu tiên, rồi đổi thành function khai báo. */
function sliceMethod(file: string, name: string, deps: string[]): (...args: any[]) => any {
  const src = readFileSync(file, "utf8");
  const m = new RegExp(`^  (?:private )?${name}\\(`, "m").exec(src);
  if (!m) throw new Error(`không thấy method ${name} trong ${file}`);
  if (new RegExp(`^  (?:private )?${name}\\(`, "m").exec(src.slice(m.index + 1))) throw new Error(`neo ${name} không duy nhất`);
  const end = src.indexOf("\n  }\n", m.index);
  if (end < 0) throw new Error(`không thấy đóng hàm ${name}`);
  const text = src.slice(m.index, end + "\n  }".length).replace(/^  (?:private )?/, "function ");
  const js = esbuild.transformSync(text, { loader: "ts" }).code;
  const vals = deps.map((d) => DEP[d]);
  return new Function(...deps, `${js}\nreturn ${name};`)(...vals);
}

const DEP: Record<string, unknown> = {
  BULLET_GRAVITY, MORTAR, HYDRA, raycastBoxes, raycastTerrain, raycastTrunks, rayVehicle, rayBody, projectileAt, bulletSteps, flightTime,
  heliGround, vehicleSpec, isBoat, tankGround, insideBox, clampElevation, mortarMuzzle,
  Messages: { shot: "shot", mortarFx: "mortarFx", vehicleFx: "vehicleFx" },
};

// `this` giả cho launch (xe) và exitSpot.
function vehicleStub(map: any, vehicles: Map<string, any>) {
  const events: any[] = [];
  return {
    events,
    shells: [] as any[],
    room: {
      map,
      state: { players: new Map(), vehicles },
      broadcast: (...a: unknown[]) => events.push(["broadcast", ...a]),
    },
  };
}

const launchFn = sliceMethod(SERVER_VEHICLES, "launch", ["projectileAt", "bulletSteps", "flightTime", "raycastBoxes", "raycastTerrain", "raycastTrunks", "rayVehicle", "rayBody", "HYDRA", "Messages", "BULLET_GRAVITY"]);
const exitFn = sliceMethod(SERVER_VEHICLES, "exitSpot", ["heliGround", "vehicleSpec", "isBoat", "tankGround", "insideBox"]);
const stepFn = sliceMethod(SERVER_EMPLACEMENTS, "stepShell", ["BULLET_GRAVITY", "MORTAR", "raycastBoxes", "raycastTerrain", "raycastTrunks", "rayVehicle", "rayBody", "Messages"]);
const emplaceFireFn = sliceMethod(SERVER_EMPLACEMENTS, "fire", ["MORTAR", "clampElevation", "mortarMuzzle", "Messages"]);

// ---------------------------------------------------------------------------- tiện ích ghi vector

const round = (x: number) => (Number.isFinite(x) ? x : null);
const pose = (p: any) => ({ x: round(p.x), y: round(p.y), z: round(p.z), rotY: round(p.rotY) });

/** Tìm điểm đứng được cho xe `kind` trên bản đồ (rejection sampling có giới hạn). */
function findSpot(kind: string, map: any, rMax: number, ok: (x: number, z: number) => boolean = () => true): { x: number; z: number; rotY: number } {
  for (let k = 0; k < 20000; k++) {
    const x = num(-rMax, rMax);
    const z = num(-rMax, rMax);
    const rotY = num(0, Math.PI * 2);
    if (!ok(x, z)) continue;
    if (vehicleFits(kind, map, x, z, rotY)) return { x, z, rotY };
  }
  throw new Error(`không tìm được chỗ cho ${kind}`);
}

// ---------------------------------------------------------------------------- nhóm 1: lái xe nhiều nhịp

type DriveRun = { kind: string; map: "land" | "sea"; start: { x: number; y: number; z: number; rotY: number; speed: number }; ticks: number[][]; out: number[][] };

function driveRun(kind: string, mapKind: "land" | "sea", speed0: number, ticks: number[][]): DriveRun {
  const map = mapKind === "land" ? LAND : SEA;
  const s = findSpot(kind, map, mapKind === "land" ? 200 : 120, mapKind === "sea" ? (x) => x < 40 && x > -120 : () => true);
  const start = { x: s.x, y: vehicleY(kind, map, s.x, s.z), z: s.z, rotY: s.rotY, speed: speed0 };
  let p: any = { x: start.x, y: start.y, z: start.z, rotY: start.rotY };
  let speed = speed0;
  const out: number[][] = [];
  for (const [throttle, steer, drive] of ticks) {
    const r = vehicleStep(kind, map, p, throttle!, steer!, speed, DT, drive! > 0.5);
    p = r.pose;
    speed = r.speed;
    out.push([p.x, p.y, p.z, p.rotY, speed, r.blocked ? 1 : 0]);
  }
  return { kind, map: mapKind, start, ticks, out };
}

/** Điều khiển ngẫu nhiên giữ mỗi đoạn 15–40 nhịp: ga, lái, cờ lái (xích lành). */
function controls(n: number, driveAlways: boolean): number[][] {
  const out: number[][] = [];
  let th = 1;
  let st = 0;
  let hold = 0;
  for (let i = 0; i < n; i++) {
    if (hold <= 0) {
      th = pick([-1, -0.5, 0, 0.5, 1, 1]);
      st = pick([-1, -0.3, 0, 0, 0.4, 1]);
      hold = int(15, 40);
    }
    hold--;
    out.push([th, st, driveAlways || R() < 0.9 ? 1 : 0]);
  }
  return out;
}

const driveRuns: DriveRun[] = [];
for (let k = 0; k < 10; k++) driveRuns.push(driveRun("tank", "land", num(0, 8), controls(TICKS, k % 4 !== 3)));
for (let k = 0; k < 8; k++) driveRuns.push(driveRun("jeep", "land", num(0, 21), controls(TICKS, true)));
for (let k = 0; k < 6; k++) driveRuns.push(driveRun("boat", "sea", num(0, 15), controls(TICKS, true)));
for (let k = 0; k < 4; k++) driveRuns.push(driveRun("rhib", "sea", num(0, 26), controls(TICKS, true)));

// ---------------------------------------------------------------------------- nhóm 2: dò vị trí đứng được

const fitsCases: any[] = [];
for (let k = 0; k < 40; k++) {
  const x = num(-200, 200);
  const z = num(-200, 200);
  const rotY = num(0, Math.PI * 2);
  fitsCases.push({ fn: "tankFits", x, z, rotY, out: tankFits(LAND, x, z, rotY) });
}
for (let k = 0; k < 20; k++) {
  const x = num(-200, 200);
  const z = num(-200, 200);
  const rotY = num(0, Math.PI * 2);
  fitsCases.push({ fn: "jeepFits", x, z, rotY, out: jeepFits(LAND, x, z, rotY) });
}
for (let k = 0; k < 20; k++) {
  const x = num(-120, 60);
  const z = num(-120, 120);
  const rotY = num(0, Math.PI * 2);
  fitsCases.push({ fn: "boatFits", x, z, rotY, out: boatFits(SEA, x, z, rotY, BOAT) });
}
// Tank tiền tố: độ cao bản đồ tại các điểm (để C# kiểm địa hình giải tích khớp TS).
const heightSamples: number[][] = [];
for (let k = 0; k < 60; k++) {
  const x = num(-240, 240);
  const z = num(-240, 240);
  heightSamples.push([x, z, frontier.world.heightAt(x, z)]);
}

// ---------------------------------------------------------------------------- nhóm 3: chỗ ngồi, nòng, súng gắn

const kinds = ["tank", "jeep", "boat", "rhib", "hmg_nest", "mortar"];
const seatCases: any[] = [];
for (let k = 0; k < 30; k++) {
  const kind = pick(kinds);
  const seats = vehicleSpec(kind).seats;
  const seat = int(0, seats - 1);
  const p = { x: num(-50, 50), y: num(0, 3), z: num(-50, 50), rotY: num(-4, 4) };
  seatCases.push({ kind, seat, x: p.x, y: p.y, z: p.z, rotY: p.rotY, out: seatPos(kind, p, seat) });
}
const muzzleCases: any[] = [];
for (let k = 0; k < 20; k++) {
  const p = { x: num(-50, 50), y: num(0, 3), z: num(-50, 50), rotY: num(-4, 4) };
  const turret = num(-4, 4);
  const pitch = num(-0.3, 0.5);
  const m = cannonMuzzle(p, turret, pitch);
  muzzleCases.push({ kind: "tank", x: p.x, y: p.y, z: p.z, rotY: p.rotY, turret, pitch, o: m.o, d: m.d });
}
for (let k = 0; k < 10; k++) {
  const p = { x: num(-50, 50), y: num(0, 3), z: num(-50, 50), rotY: num(-4, 4) };
  const yaw = num(-4, 4);
  const pitch = num(-0.5, 0.5);
  const kind = pick(["jeep", "boat", "rhib"]);
  const m = mountMuzzle(kind, p, yaw, pitch);
  muzzleCases.push({ kind, x: p.x, y: p.y, z: p.z, rotY: p.rotY, yaw, pitch, pivot: m.pivot, o: m.o, d: m.d });
}
const pitchCases: any[] = [];
for (let k = 0; k < 30; k++) {
  const d = num(1, 500);
  const dy = num(-30, 40);
  pitchCases.push({ d, dy, out: cannonPitch(d, dy) });
}
const clampCases: any[] = [];
for (let k = 0; k < 20; k++) {
  const rotY = num(-4, 4);
  const yaw = num(-4, 4);
  clampCases.push({ kind: "hmg_nest", rotY, yaw, clamp: clampTraverse("hmg_nest", rotY, yaw), inside: inTraverse("hmg_nest", rotY, yaw, 0.1) });
}
for (let k = 0; k < 10; k++) {
  const e = num(-0.5, 1.8);
  clampCases.push({ kind: "mortar", elev: e, clampElev: clampElevation(e) });
}

// ---------------------------------------------------------------------------- nhóm 4: tia trúng vỏ, giáp, đứt xích

const rayCases: any[] = [];
for (let k = 0; k < 60; k++) {
  const kind = pick(["tank", "jeep", "boat", "rhib"]);
  const v = { kind, x: num(-10, 10), y: num(0, 1), z: num(-10, 10), rotY: num(-4, 4) };
  const o: [number, number, number] = [num(-25, 25), num(-2, 6), num(-25, 25)];
  const dir = [num(-1, 1), num(-1, 1), num(-1, 1)] as [number, number, number];
  const l = Math.hypot(...dir) || 1;
  const d: [number, number, number] = [dir[0] / l, dir[1] / l, dir[2] / l];
  const max = num(5, 60);
  const h = rayVehicle(v, o, d, max);
  rayCases.push({ ...v, o, d, max, hit: !!h, t: h ? h.t : null, face: h ? h.face : null, cos: h ? h.cos : null });
}
const faces = ["front", "side", "rear", "top"] as const;
const armorCases: any[] = [];
for (let k = 0; k < 40; k++) {
  const kind = pick(["tank", "jeep", "boat"]);
  const face = pick(faces);
  const cos = num(0, 1);
  const roll = R();
  const a = armorFactor(kind, face, cos, roll);
  armorCases.push({ kind, face, cos, roll, mult: a.mult, ricochet: a.ricochet });
}
const trackCases: any[] = [];
for (let k = 0; k < 30; k++) {
  const v = { kind: pick(["tank", "tank", "jeep"]), x: 0, y: 0, z: 0, rotY: num(-4, 4) };
  const x = num(-4, 4);
  const y = num(-1, 2);
  const z = num(-4, 4);
  const weapon = pick(["frag", "mine", "rpg", "tank"]);
  trackCases.push({ kind: v.kind, rotY: v.rotY, x, y, z, weapon, out: trackHit(v, x, y, z, weapon) });
}

// ---------------------------------------------------------------------------- nhóm 5: cối

const mRange: any[] = [];
const mFlight: any[] = [];
const mElev: any[] = [];
for (let k = 0; k < 20; k++) {
  const elev = num(0.7, 1.5);
  const drop = num(-20, 20);
  mRange.push({ elev, drop, out: mortarRange(elev, drop) });
  mFlight.push({ elev, drop, out: mortarFlightTime(elev, drop) });
}
for (let k = 0; k < 20; k++) {
  const range = num(20, 200);
  const drop = num(-10, 10);
  mElev.push({ range, drop, out: mortarElevationFor(range, drop) });
}
const mMuzzle: any[] = [];
for (let k = 0; k < 10; k++) {
  const v = { x: num(-50, 50), y: num(0, 2), z: num(-50, 50) };
  const az = num(-3, 3);
  const elev = num(0.8, 1.45);
  const m = mortarMuzzle(v, az, elev);
  mMuzzle.push({ x: v.x, y: v.y, z: v.z, az, elev, pivot: m.pivot, o: m.o, d: m.d, dir: mortarDir(az, elev) });
}
const mImpact: any[] = [];
for (let k = 0; k < 20; k++) {
  const m0 = { x: num(-100, 100), y: num(1, 4), z: num(-100, 100) };
  const az = num(-3, 3);
  const elev = num(0.8, 1.45);
  const m = mortarMuzzle(m0, az, elev);
  const im = mortarImpact(LAND, m.o, m.d, MORTAR.velocity, 0.05);
  mImpact.push({ o: m.o, d: m.d, x: im.x, y: im.y, z: im.z, t: im.t });
}

// Đạn cối từng nhịp: bắn từ cối, đi qua server stepShell (cắt), kèm cả điểm nổ và tiếng rít.
const shellCases: any[] = [];
for (let k = 0; k < 8; k++) {
  const v = { kind: "mortar", x: num(-60, 60), y: 0, z: num(-60, 60), rotY: num(-3, 3), turret: 0, pitch: 0, hp: MORTAR.hp };
  v.y = LAND.world.heightAt(v.x, v.z);
  const turret = num(-3, 3);
  const elev = num(0.8, 1.45);
  const r1 = R();
  const r2 = R();
  const az = turret + (r1 - 0.5) * 2 * MORTAR.spread;
  const el = clampElevation(elev) + (r2 - 0.5) * 2 * MORTAR.spread;
  const m = mortarMuzzle(v, az, el);
  const sh = { x: m.o[0], y: m.o[1], z: m.o[2], vx: m.d[0] * MORTAR.velocity, vy: m.d[1] * MORTAR.velocity, vz: m.d[2] * MORTAR.velocity, age: 0, owner: "p1", from: "e1", whistled: false };
  const vehicles = new Map<string, any>();
  const stub: any = {
    room: {
      map: LAND,
      state: { vehicles, players: new Map() },
      explode: (...a: unknown[]) => stub.events.push(["explode", ...a]),
      broadcast: (...a: unknown[]) => stub.events.push(["broadcast", ...a]),
    },
    vehicles: { damage: (...a: unknown[]) => stub.events.push(["damage", ...a]) },
    exposed: () => false,
    events: [] as unknown[][],
  };
  // Đạn bay từng khung 1/30 s cho đến khi nổ / hết giờ (tối đa 25 s).
  const trace: number[][] = [];
  let done = false;
  let status = "flying";
  for (let f = 0; f < 900 && !done; f++) {
    const before = stub.events.length;
    done = stepFn.call(stub, sh, DT);
    trace.push([sh.x, sh.y, sh.z, sh.vx, sh.vy, sh.vz, sh.age]);
    const ev = stub.events.slice(before);
    if (done) {
      const exploded = ev.find((e: any[]) => e[0] === "explode");
      status = exploded ? "exploded" : "gone";
      shellCases.push({ turret, elev, r1, r2, o: m.o, d: m.d, status, frame: f, explode: exploded ? exploded.slice(1, 4) : null, direct: exploded ? exploded[9] : null, whistle: ev.filter((e: any[]) => e[0] === "broadcast").length > 0 });
    }
  }
  if (!done) throw new Error("đạn cối không nổ trong 30 s");
  void trace;
}

// Bắn cối qua server fire (lệch ngẫu nhiên, kẹp góc ngẩng, đạn đầu ra).
const fireCases: any[] = [];
for (let k = 0; k < 10; k++) {
  const v = { kind: "mortar", x: num(-40, 40), y: num(0, 2), z: num(-40, 40), rotY: 0, turret: 0, pitch: 0, hp: MORTAR.hp, driver: "p1" };
  const turret = num(-3, 3);
  const elev = num(0.2, 1.7);
  const r1 = R();
  const r2 = R();
  const vehicles = new Map<string, any>([["e1", v]]);
  const shells: any[] = [];
  const stub: any = {
    room: {
      fighting: () => true,
      state: { players: new Map([["p1", { alive: true, vehicle: "e1", rotY: 0 }]]), vehicles, battleMode: "war" },
      broadcast: () => {},
      bots: { onShot: () => {} },
    },
    readyAt: new Map<string, number>(),
    shells,
    seq: 0,
  };
  const draws = [r1, r2];
  const origRandom = Math.random;
  let i = 0;
  Math.random = () => draws[i++]!;
  try {
    emplaceFireFn.call(stub, "p1", turret, elev);
  } finally {
    Math.random = origRandom;
  }
  const sh = shells[0];
  fireCases.push({ x: v.x, y: v.y, z: v.z, turret, elev, r1, r2, vx: sh?.vx ?? null, vy: sh?.vy ?? null, vz: sh?.vz ?? null, ox: sh?.x ?? null, oy: sh?.y ?? null, oz: sh?.z ?? null, v: v.turret, pitch: v.pitch });
}

// ---------------------------------------------------------------------------- nhóm 6: đạn xe tăng (server launch) và thoát xe

const launchCases: any[] = [];
for (let k = 0; k < 15; k++) {
  const from = { x: num(-40, 40), y: 0, z: num(-40, 40) };
  const turret = num(-3, 3);
  const pitch = num(-0.1, 0.3);
  const muzzle = cannonMuzzle({ x: from.x, y: from.y + tankGround(LAND, from.x, from.z), z: from.z, rotY: 0 } as any, turret, pitch);
  // Xe khác trên đường đạn đi qua, chỉ có ở ca chẵn.
  const vehicles = new Map<string, any>();
  if (k % 2 === 0) {
    const dist = num(20, 60);
    vehicles.set("v9", { kind: "tank", x: muzzle.o[0] + muzzle.d[0] * dist, y: 0, z: muzzle.o[2] + muzzle.d[2] * dist, rotY: num(-3, 3), hp: 1000, seats: new Map(), driver: "" });
    (vehicles.get("v9") as any).y = tankGround(LAND, (vehicles.get("v9") as any).x, (vehicles.get("v9") as any).z);
  }
  const stub = vehicleStub(LAND, vehicles);
  launchFn.call(stub, "p1", muzzle.o, muzzle.d, TANK.velocity, { radius: TANK.radius, damage: TANK.damage, armor: TANK.armorDamage }, "tank", "", undefined);
  const s = stub.shells[0];
  const other = vehicles.get("v9") as any;
  const veh = other ? { x: other.x, y: other.y, z: other.z, rotY: other.rotY } : null;
  launchCases.push({ o: muzzle.o, d: muzzle.d, veh, left: s.left, ex: s.x, ey: s.y, ez: s.z, direct: s.direct, face: s.face, cos: s.cos });
}

const exitCases: any[] = [];
for (let k = 0; k < 20; k++) {
  const kind = pick(["tank", "jeep", "boat", "rhib"]);
  const sp = findSpot(kind, LAND, 150, (x, z) => (kind === "boat" || kind === "rhib" ? x < 30 && x > -100 : true));
  const v = { kind, x: sp.x, y: vehicleY(kind, LAND, sp.x, sp.z), z: sp.z, rotY: sp.rotY };
  const stub = { room: { map: LAND } };
  const at = exitFn.call(stub, v);
  exitCases.push({ kind, x: v.x, y: v.y, z: v.z, rotY: v.rotY, out: at });
}

// ---------------------------------------------------------------------------- ghi file

const runs = driveRuns.map((r) => ({ kind: r.kind, map: r.map, start: r.start, ticks: r.ticks, out: r.out }));
const doc = {
  meta: {
    generator: "scripts/unity/vectors/vehicles.ts",
    dt: DT,
    ticks: TICKS,
    terrain: "frontier worldSeed 4242 (analytic heightAt), no boxes, no trees; sea h = -2.5 + 0.05 x",
    note: "bỏ qua khối và cây: ca có khối riêng trong VehiclesTests.cs; damage, move, driveAI, client aim kiểm tay",
  },
  heightSamples,
  drive: runs,
  fits: fitsCases,
  seats: seatCases,
  muzzles: muzzleCases,
  pitch: pitchCases,
  clamps: clampCases,
  rays: rayCases,
  armor: armorCases,
  tracks: trackCases,
  mortarRange: mRange,
  mortarFlight: mFlight,
  mortarElev: mElev,
  mortarMuzzle: mMuzzle,
  mortarImpact: mImpact,
  shellStep: shellCases,
  emplaceFire: fireCases,
  launch: launchCases,
  exit: exitCases,
  constants: { TRACKS_SECONDS, WRECK_SECONDS, JEEP_FORWARD: JEEP.forward, BOAT_FORWARD: BOAT.forward, RHIB_FORWARD: RHIB.forward, MOUNT_BARREL: MOUNT.barrel, HULL_FRONT: HULL_ARMOR.front, NEST_ARC: NEST.arc },
};

const count = runs.length + fitsCases.length + seatCases.length + muzzleCases.length + pitchCases.length + clampCases.length + rayCases.length + armorCases.length + trackCases.length + mRange.length + mFlight.length + mElev.length + mMuzzle.length + mImpact.length + shellCases.length + fireCases.length + launchCases.length + exitCases.length;
mkdirSync(dirname(OUT), { recursive: true });
writeFileSync(OUT, JSON.stringify(doc));
console.log(`ghi ${OUT}: ${count} ca (${runs.length} lượt lái nhiều nhịp × ${TICKS} nhịp)`);
