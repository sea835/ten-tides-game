// Sinh vector đối chiếu cho Core/Naval (C#): apps/unity/CoreTests~/Vectors/naval.json. Chạy tay:
// `npx tsx scripts/unity/vectors/naval.ts` (không nằm trong package.json).
//
// Phần thuần (packages/content/src: navalShips, naval, bản đồ biển, palm, mắc cạn, lái, tên lửa, ngư lôi, máy bay) import
// thẳng. Phần nằm trong class máy chủ (apps/server/src/battle/naval.ts: hitShip, sink, impact, tickShells, tickFlak,
// tickCharges, collideShips, carry, deckOf, correctOf, deckMove, carrySpeed, khối tiềm thuỷ / cháy của tickShip, khối va
// chạm của tickUnits) được cắt đúng thân hàm bằng neo rồi chạy với `this` giả (cùng kỹ thuật fire.ts, vehicles.ts).
// Math.random lấy từ hàng đợi cố định, mỗi ca ghi số lần đã dùng để C# kiểm đúng thứ tự RNG. Không có Colyseus.
import { readFileSync, writeFileSync, mkdirSync } from "node:fs";
import { createRequire } from "node:module";
import { dirname, join, resolve } from "node:path";
import { fileURLToPath } from "node:url";
import * as NAV from "../../../packages/content/src/naval.ts";
const {
  NAVAL_WEAPONS, NAVAL_STARTS, SHIPS, SHIP_CLASSES, SUB, FIRE, JET, SMALL_ARMS_SHIP, TORPEDO_DEPTH, SONAR,
  aaAimPoint, aaEye, armorOf, ballisticAt, clampMountYaw, deckAt, deckBelow, firePoint, firePointOf, halfBeamAt,
  insideShip, jetStep, mountCovers, navalMissileStep, navalMap, partAt, rayShip, shellElevation, shellTime, shipAground,
  shipClass, shipStep, shipToWorld, steerToward, torpedoStep, worldToShip,
} = NAV;
import { SHIP_DAMAGE_XP_STEP } from "../../../packages/content/src/progression.ts";

const REPO_ROOT = resolve(dirname(fileURLToPath(import.meta.url)), "../../..");
const OUT = join(REPO_ROOT, "apps/unity/CoreTests~/Vectors/naval.json");
const SERVER = join(REPO_ROOT, "apps/server/src/battle/naval.ts");
const SRC = readFileSync(SERVER, "utf8");
const esbuild = createRequire(join(REPO_ROOT, "node_modules/tsx/package.json"))("esbuild") as typeof import("esbuild");

// ---------------------------------------------------------------- PRNG và mã hoá số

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
const R = rng(20260712);
const num = (lo: number, hi: number) => lo + R() * (hi - lo);
const pick = <T,>(xs: readonly T[]): T => xs[Math.floor(R() * xs.length)]!;
const CLASSES = [...SHIP_CLASSES];
const WEAPONS = Object.keys(NAVAL_WEAPONS);
const SEEDS = [1, 2, 7, 12345, 20260710];
const SEED = 20260710;

/** Số cho JSON: NaN và ±∞ ghi thành chuỗi để C# đọc đúng. */
const enc = (x: number) => (Number.isNaN(x) ? "NaN" : x === Infinity ? "Inf" : x === -Infinity ? "-Inf" : x);
const encV = (v: readonly number[]) => v.map(enc);

// ---------------------------------------------------------------- cắt thân hàm từ server

/** Chuyển đoạn TS (có kiểu) thành JS. */
function transpile(text: string): string {
  return esbuild.transformSync(text.replace(/^export /gm, ""), { loader: "ts" }).code;
}

/** Thân method class từ dòng "  [private ]name(" tới "\n  }" đầu tiên (duy nhất), thành khai báo method trong object. */
function methodText(name: string): string {
  const re = new RegExp(`^  (?:private )?${name}\\(`, "m");
  const m = re.exec(SRC);
  if (!m) throw new Error(`không thấy method ${name}`);
  if (re.exec(SRC.slice(m.index + 1))) throw new Error(`neo ${name} không duy nhất`);
  const end = SRC.indexOf("\n  }\n", m.index);
  if (end < 0) throw new Error(`không thấy đóng ${name}`);
  return SRC.slice(m.index, end + "\n  }".length).replace(/^  (?:private )?/, "");
}

/** Đoạn giữa hai neo (không gồm neo cuối), neo phải duy nhất. */
function between(start: string, end: string): string {
  const i = SRC.indexOf(start);
  if (i < 0 || SRC.indexOf(start, i + 1) >= 0) throw new Error(`neo đầu không duy nhất: ${start}`);
  const j = SRC.indexOf(end, i);
  if (j < 0 || SRC.indexOf(end, j + 1) >= 0) throw new Error(`neo cuối không duy nhất: ${end}`);
  return SRC.slice(i, j);
}

/** Hàm top-level (function ...) từ `start` tới "\n}\n" đầu tiên, trả về hàm JS. */
function topFn(start: string, name: string): (...a: any[]) => any {
  const i = SRC.indexOf(start);
  if (i < 0) throw new Error(`không thấy ${start}`);
  const end = SRC.indexOf("\n}\n", i);
  return new Function(`${transpile(SRC.slice(i, end + 2))}\nreturn ${name};`)();
}

/** Hằng top-level `const NAME = <số>;`. */
function topConst(name: string): number {
  const m = new RegExp(`^const ${name} = (.+);$`, "m").exec(SRC);
  if (!m) throw new Error(`không thấy const ${name}`);
  return new Function(`return (${m[1]});`)();
}

const parseSeat = topFn("export function parseSeat(", "parseSeat");
const dist3 = topFn("function dist3(", "dist3");
const segPointDist = topFn("function segPointDist(", "segPointDist");
const AA_VS_MISSILE = topConst("AA_VS_MISSILE");
const AA_MISSILE_LUCKY = topConst("AA_MISSILE_LUCKY");

// ---------------------------------------------------------------- Math.random và các dep

const RQ: number[] = [];
let rqUsed = 0;
/** Math giả: random lấy từ RQ theo thứ tự; hết thì lỗi (để phát hiện lệch số lần gọi). */
const MathStub = Object.create(Math);
MathStub.random = () => {
  if (rqUsed >= RQ.length) throw new Error(`hết số ngẫu nhiên (${RQ.length})`);
  return RQ[rqUsed++]!;
};
const AWARD: string[] = [];
const DEPS: Record<string, unknown> = {
  ...NAV,
  Math: MathStub,
  armorOf, partAt, worldToShip, shipToWorld, firePoint, rayShip, ballisticAt, dist3, segPointDist, parseSeat,
  awardXp: (id: string, kind: string) => AWARD.push(`${id}:${kind}`),
  Messages: { hit: "hit", navalFx: "navalFx" },
  NAVAL_WEAPONS, FIRE, SUB, JET, SMALL_ARMS_SHIP, TORPEDO_DEPTH, SONAR, AA_VS_MISSILE, AA_MISSILE_LUCKY,
  SHIP_DAMAGE_XP_STEP, insideShip, shipClass, SHIPS,
};

// ---------------------------------------------------------------- trạng thái tàu và thế giới giả

interface ShipState {
  team: string; cls: string; x: number; y: number; z: number; rotY: number; speed: number;
  hp: number; maxHp: number; sunk: boolean; dive: boolean; depth: number; air: number; decoy: number;
  jet: string; jetWait: number; crew: Set<string>; cool: Map<string, number>; fires: Map<string, number>; parts: Map<string, number>;
  throttle: number; rudder: number;
}

function mkShip(team: string, cls: string, x: number, y: number, z: number, rotY: number, speed = 0): ShipState {
  const c = SHIPS[cls as keyof typeof SHIPS];
  return {
    team, cls, x, y, z, rotY, speed, hp: c.hp, maxHp: c.hp, sunk: false, dive: false, depth: SUB.depth, air: 100, decoy: 0,
    jet: "", jetWait: 0, crew: new Set(), cool: new Map(), fires: new Map(), parts: new Map(), throttle: 0, rudder: 0,
  };
}

/** Một thế giới giả: `this` của các method server đã cắt. */
let METHODS: Record<string, (...a: any[]) => any> | null = null;
function mkWorld(seed: number, ships: ShipState[], players: any[] = [], phase = "battle") {
  const map = navalMap(seed);
  METHODS = METHODS ?? buildMethods();
  const methods = METHODS;
  const W: any = {
    ns: { ships: new Map(ships.map((s) => [s.team, s])), units: new Map() },
    room: {
      state: { phase, battleMode: "naval", players: new Map(players.map((p) => [p.id, p])) },
      map,
      damage: (pid: string, amount: number) => { EV.push(["damage", pid, amount]); return undefined; },
      explode: (x: number, y: number, z: number, _k: string, _o: string, r: number, d: number) => EV.push(["explode", enc(r), enc(d)]),
      clientOf: () => ({ send: () => {} }),
      kill: (id: string) => EV.push(["kill", id]),
      endNaval: () => {},
      broadcast: () => {},
    },
    shells: [] as any[], flak: [] as any[], charges: [] as any[], units: new Map(),
    coolF: new Map(), fireF: new Map(), partF: new Map(), burnAcc: new Map(), air: new Map(), lastHit: new Map(),
    dealt: new Map(), prev: new Map(), brains: new Map(), ending: "", sinkTimer: 0, timer: 0,
    ship(team: string) { return this.ns.ships.get(team); },
    cls(s: ShipState) { return shipClass(s.cls); },
    pose(s: ShipState) { return { x: s.x, y: s.y, z: s.z, rotY: s.rotY }; },
    fx(msg: any) { EV.push(["fx", msg.k, msg.x ?? null, msg.y ?? null, msg.z ?? null]); },
    sweepDeck(ship: ShipState) { EV.push(["sweep", ship.team]); },
    man(id: string, _p: unknown, ship: ShipState, station: number) { EV.push(["man", id, station]); ship.crew.add(String(station)); },
    seatOf() { return null; },
    ...methods,
  };
  return W;
}

const EV: any[] = [];

/** Các method server được cắt: đều dùng `this` (gọi nhau qua W). */
function buildMethods(): Record<string, (...a: any[]) => any> {
  const texts = [
    methodText("partOk"), methodText("partHp"), methodText("setPart"), methodText("setFire"), methodText("fireOf"),
    methodText("submerged"), methodText("hitShip"), methodText("sink"), methodText("downUnit"), methodText("impact"),
    methodText("tickShells"), methodText("tickFlak"), methodText("tickCharges"), methodText("collideShips"),
    methodText("deckOf"), methodText("correctOf"), methodText("deckMove"), methodText("carrySpeed"), methodText("carry"),
    // Khối tiềm thuỷ và cháy của tickShip: cắt nguyên đoạn, bọc thành method có `cls`.
    `dive(ship, dt) {\n  const cls = this.cls(ship);\n${between("    // Tàu ngầm lặn / nổi, dưỡng khí.", "    // Lửa: lớn dần, ăn máu, lan sang bộ phận khác.")}\n}`,
    `burn(ship, dt) {\n  const cls = this.cls(ship);\n${between("      let burn = 0;", "      // Người đứng trong đám cháy bị bỏng.")}\n}`,
    // Khối va chạm của tickUnits (trước khi quyết định nổ): cắt đoạn, trả về kết quả.
    `hitTest(u) {\n  const map = this.room.map;\n${between("      // Va chạm: tàu, nước, đảo.", "      const weapon: NavalWeaponId")}\n  return { hitShip, part, ground };\n}`,
  ];
  const body = `const __o = {\n${texts.join(",\n")}\n};`;
  const names = Object.keys(DEPS);
  const js = transpile(body) + "\nreturn __o;";
  return new Function(...names, js)(...names.map((n) => DEPS[n]));
}

/** Chạy `fn` với hàng đợi RNG: trả kết quả và số lần đã dùng. */
function withRq<T>(draws: number[], fn: () => T): { out: T; used: number } {
  RQ.length = 0;
  RQ.push(...draws);
  rqUsed = 0;
  const out = fn();
  return { out, used: rqUsed };
}

/** Điểm ngẫu nhiên quanh một tàu (trong bán kính `r`). */
function nearShip(cls: string, rot: number, r: number, x0 = 0, z0 = 0): [number, number, number] {
  return [x0 + num(-r, r), num(-1, 1), z0 + num(-r, r)];
}

/** Điểm thế giới nằm trong một khối va chạm của tàu (để tia, đạn, va chạm thật sự trúng). */
function boxPointWorld(s: ShipState): [number, number, number] {
  const c = SHIPS[s.cls as keyof typeof SHIPS];
  const solid = c.boxes.filter((b) => b.solid && b.mat !== "rail");
  const b = pick(solid);
  return shipToWorld({ x: s.x, y: s.y, z: s.z, rotY: s.rotY }, b.x + num(-b.w / 2, b.w / 2) * 0.9, b.y + num(-b.h / 2, b.h / 2) * 0.9, b.z + num(-b.d / 2, b.d / 2) * 0.9);
}

/** Một hướng đơn vị ngẫu nhiên. */
function unitDir(): [number, number, number] {
  const v = [num(-1, 1), num(-1, 1), num(-1, 1)];
  const l = Math.hypot(v[0]!, v[1]!, v[2]!);
  return [v[0]! / l, v[1]! / l, v[2]! / l];
}

// ================================================================ 1. dữ liệu tàu và hình học thuần

function dumpShip(id: string) {
  const c = SHIPS[id as keyof typeof SHIPS];
  return {
    id: c.id, name: c.name, brief: c.brief, hp: c.hp, length: c.length, beam: c.beam, deck: c.deck, draft: c.draft,
    speed: c.speed, reverse: c.reverse, accel: c.accel, turn: c.turn,
    hull: { L: c.hull.L, B: c.hull.B, deck: c.hull.deck, draft: c.hull.draft, sheer: c.hull.sheer, sternSheer: c.hull.sternSheer, bowStart: c.hull.bowStart, sternStart: c.hull.sternStart, transom: c.hull.transom, round: !!c.hull.round },
    roles: c.roles.map((r) => ({ role: r.role, name: r.name, brief: r.brief, station: [...r.station], face: r.face, weapons: [...r.weapons], helm: !!r.helm })),
    parts: c.parts.map((p) => ({
      id: p.id, name: p.name, kind: p.kind, hp: p.hp, at: [...p.at], r: p.r,
      mount: p.mount ? { weapon: p.mount.weapon, pivot: [...p.mount.pivot], rest: p.mount.rest, arc: p.mount.arc, barrels: p.mount.barrels, barrel: p.mount.barrel } : null,
    })),
    // Khối: [x, y, z, w, h, d, mat, solid, part, hidden, pitch]
    boxes: c.boxes.map((b) => [b.x, b.y, b.z, b.w, b.h, b.d, b.mat, b.solid ? 1 : 0, b.part ?? null, b.hidden ? 1 : 0, b.pitch ?? null]),
    // Chi tiết vẽ: [kind, x, y, z, w, h, d, r, rot, n, mat, part] (null nếu không đặt)
    decor: c.decor.map((d) => [d.kind, d.x, d.y, d.z, d.w ?? null, d.h ?? null, d.d ?? null, d.r ?? null, d.rot ?? null, d.n ?? null, d.mat ?? null, d.part ?? null]),
  };
}

const shipsDump = Object.fromEntries(CLASSES.map((id) => [id, dumpShip(id)]));

const hullSamples = CLASSES.map((id) => {
  const h = SHIPS[id].hull;
  const pts: number[][] = [];
  for (let i = 0; i < 40; i++) {
    const z = (-h.L / 2) * 1.05 + (h.L * 1.05 * i) / 39;
    pts.push([z, halfBeamAt(h, z), deckAt(h, z)]);
  }
  return { cls: id, pts: pts.map((p) => p.map(enc)) };
});

const poseCases: any[] = [];
for (let i = 0; i < 40; i++) {
  const cls = pick(CLASSES);
  const s = { x: num(-900, 900), y: num(-2, 2), z: num(-900, 900), rotY: num(-7, 7) };
  const l = [num(-60, 60), num(-10, 20), num(-100, 100)];
  const w = shipToWorld(s, l[0]!, l[1]!, l[2]!);
  poseCases.push({ pose: [s.x, s.y, s.z, s.rotY], cls, local: l, world: encV(w), back: encV(worldToShip(s, w[0], w[1], w[2])) });
}

const mountCases: any[] = [];
for (let i = 0; i < 40; i++) {
  const cls = pick(CLASSES);
  const parts = SHIPS[cls].parts.filter((p) => p.mount);
  const part = pick(parts);
  const s = { x: num(-400, 400), y: 0, z: num(-400, 400), rotY: num(-3.2, 3.2) };
  const yaw = num(-4, 4);
  const slack = i % 3 === 0 ? 0.3 : 0;
  mountCases.push({
    pose: [s.x, s.y, s.z, s.rotY], cls, part: part.id, yaw, slack,
    covers: mountCovers(s, part.mount!, yaw, slack), clamp: clampMountYaw(s, part.mount!, yaw),
  });
}

const shellCases: any[] = [];
for (let i = 0; i < 40; i++) {
  const v = num(20, 800);
  const d = num(0, 2000);
  const dy = num(-60, 60);
  const e = shellElevation(v, d, dy);
  shellCases.push({ v, d, dy, elev: enc(e), time: Number.isNaN(e) ? "NaN" : enc(shellTime(v, e, d)) });
}

const rayCases: any[] = [];
for (let i = 0; i < 60; i++) {
  const cls = pick(CLASSES);
  const s = { x: num(-300, 300), y: num(-1, 1), z: num(-300, 300), rotY: num(-3.2, 3.2) };
  // Nửa số ca: tia nhắm vào một khối tàu (để trúng); còn lại bắn bừa.
  const ship = mkShip("blue", cls, s.x, s.y, s.z, s.rotY);
  const tgt = i % 2 === 0 ? boxPointWorld(ship) : [s.x + num(-200, 200), num(-5, 40), s.z + num(-200, 200)];
  const dist = num(20, 200);
  const dd = unitDir();
  const o = [tgt[0] - dd[0] * dist, tgt[1] - dd[1] * dist, tgt[2] - dd[2] * dist] as [number, number, number];
  const d = [dd[0], dd[1], dd[2]] as [number, number, number];
  const max = num(10, 500);
  const hit = rayShip(shipClass(cls), s, o, d, max);
  rayCases.push({ pose: [s.x, s.y, s.z, s.rotY], cls, o, d, max, hit: hit ? { t: enc(hit.t), part: hit.part } : null });
}

const insideCases: any[] = [];
for (let i = 0; i < 40; i++) {
  const cls = pick(CLASSES);
  const c = SHIPS[cls];
  const p = [num(-c.beam, c.beam), num(-c.draft - 2, c.deck + 6), num(-c.length / 2, c.length / 2)];
  const pad = [0, 0.4, 1][i % 3]!;
  insideCases.push({ cls, p, pad, inside: insideShip(c, p[0]!, p[1]!, p[2]!, pad) });
}

const partAtCases: any[] = [];
for (let i = 0; i < 40; i++) {
  const cls = pick(CLASSES);
  const c = SHIPS[cls];
  const p = [num(-c.beam / 2, c.beam / 2), num(c.deck - 8, c.deck + 22), num(-c.length / 2, c.length / 2)];
  const hint = i % 4 === 0 ? pick(c.parts).id : i % 4 === 1 ? "" : null;
  partAtCases.push({ cls, p, hint, part: partAt(c, p[0]!, p[1]!, p[2]!, hint ?? undefined) });
}

const deckCases: any[] = [];
for (let i = 0; i < 40; i++) {
  const cls = pick(CLASSES);
  const c = SHIPS[cls];
  const p = [num(-c.beam / 2 - 2, c.beam / 2 + 2), num(-c.draft - 1, c.deck + 12), num(-c.length / 2 - 2, c.length / 2 + 2)];
  deckCases.push({ cls, p, floor: enc(deckBelow(c, p[0]!, p[1]!, p[2]!)) });
}

const fireCases: any[] = [];
for (const id of CLASSES) {
  const c = SHIPS[id];
  for (const p of c.parts) fireCases.push({ cls: id, part: p.id, at: encV(firePoint(c, p)) });
  fireCases.push({ cls: id, part: "nope", at: encV(firePointOf(c, "nope")) });
}

const aaCases: any[] = [];
for (let i = 0; i < 20; i++) {
  const eye = [num(-30, 30), num(0, 30), num(-30, 30)] as [number, number, number];
  const yaw = num(-3.2, 3.2);
  const pitch = num(-0.6, 0.6);
  const n = Math.floor(R() * 4);
  const targets = [];
  for (let k = 0; k < n; k++) {
    // Mục tiêu gần tia ngắm (để trúng) và xa tia (để bỏ qua).
    const along = num(30, 500);
    const off = i % 2 === 0 ? num(-0.05, 0.05) : num(-0.6, 0.6);
    targets.push({ x: eye[0] + Math.sin(yaw) * Math.cos(pitch) * along + off * along, y: eye[1] + Math.sin(pitch) * along + off * 0.5 * along, z: eye[2] + Math.cos(yaw) * Math.cos(pitch) * along - off * along });
  }
  const at = aaAimPoint(eye, yaw, pitch, targets);
  aaCases.push({ eye: encV(eye), yaw, pitch, targets: targets.map((t) => [enc(t.x), enc(t.y), enc(t.z)]), at: encV(at) });
}
const aaEyeCases = CLASSES.map((id) => ({ cls: id, eye: encV(aaEye(SHIPS[id])) }));

const ballCases: any[] = [];
for (let i = 0; i < 20; i++) {
  const o = [num(-100, 100), num(0, 30), num(-100, 100)] as [number, number, number];
  const v = [num(-200, 200), num(-200, 200), num(-200, 200)] as [number, number, number];
  const t = num(0, 12);
  ballCases.push({ o: encV(o), v: encV(v), t, at: encV(ballisticAt(o, v, t)) });
}

const seaMap = navalMap(SEED);
const heightCases: any[] = [];
for (let i = 0; i < 60; i++) {
  const x = num(-1000, 1000);
  const z = num(-1000, 1000);
  heightCases.push({ x, z, h: enc(seaMap.world.heightAt(x, z)) });
}
// Các điểm quanh đảo (bờ, bãi cát, đá giữa đảo).
for (const it of NAVAL_ISLET_LIST()) {
  for (const f of [0.5, 0.8, 1.0, 1.3, 2.0]) {
    const x = it.x + it.r * f;
    const z = it.z;
    heightCases.push({ x, z, h: enc(seaMap.world.heightAt(x, z)) });
  }
}
function NAVAL_ISLET_LIST(): { x: number; z: number; r: number; h: number }[] {
  return [
    { x: -55, z: 215, r: 58, h: 26 },
    { x: 120, z: -255, r: 48, h: 20 },
    { x: 0, z: -25, r: 22, h: 11 },
    { x: 530, z: 430, r: 30, h: 15 },
  ];
}

const palmCases = SEEDS.map((seed) => ({
  seed,
  palms: navalMap(seed).world.trees.map((t: any) => [enc(t.x), enc(t.z), enc(t.height), enc(t.lean)]),
}));

const agroundCases: any[] = [];
for (let i = 0; i < 40; i++) {
  const cls = pick(CLASSES);
  const x = num(-1000, 1000);
  const z = num(-1000, 1000);
  const rot = num(-3.2, 3.2);
  agroundCases.push({ cls, x, z, rot, aground: shipAground(SHIPS[cls], navalMap(SEED), x, z, rot) });
}

const steerCases: any[] = [];
for (let i = 0; i < 20; i++) {
  const cur = num(-3, 3);
  const want = num(-3, 3);
  const rate = num(0.1, 2);
  const dt = 1 / 30;
  steerCases.push({ cur, want, rate, dt, out: enc(steerToward(cur, want, rate, dt)) });
}

// ================================================================ 2. đường đi nhiều nhịp

const DT = 1 / 30;

/** Lái nhiều nhịp: chuỗi (throttle, rudder) đổi theo đoạn; ghi vết mỗi 30 nhịp. */
function stepRun(cls: string, start: number[], drive: number, steer: number, ticks: number, script: (t: number) => [number, number]) {
  const c = SHIPS[cls as keyof typeof SHIPS];
  const map = navalMap(SEED);
  let m = { pose: { x: start[0]!, y: 0, z: start[1]!, rotY: start[2]! }, speed: 0 };
  const trace: number[][] = [];
  for (let t = 0; t < ticks; t++) {
    const [th, rd] = script(t);
    const next = shipStep(c, m, th, rd, DT, drive, steer, (x, z, r) => shipAground(c, map, x, z, r));
    m = next;
    if ((t + 1) % 30 === 0) trace.push([(t + 1), enc(m.pose.x), enc(m.pose.z), enc(m.pose.rotY), enc(m.speed)]);
  }
  return { cls, start, drive, steer, ticks, trace, final: [enc(m.pose.x), enc(m.pose.y), enc(m.pose.z), enc(m.pose.rotY), enc(m.speed)] };
}

const runs: any[] = [];
const SCRIPTS: [string, (t: number) => [number, number]][] = [
  ["full ahead, rudder hard right after 10 s", (t) => [1, t > 300 ? 1 : 0]],
  ["ahead 60 %, weave", (t) => [0.6, Math.sin(t / 40)]],
  ["reverse then ahead", (t) => (t < 200 ? [-0.7, -0.3] : [0.9, 0.2])],
  ["stop", () => [0, 0]],
  ["ahead, turn circle", () => [1, 1]],
  ["dead slow, rudder left", () => [0.2, -1]],
];
for (const cls of CLASSES) {
  const starts = [[NAVAL_STARTS.blue.x, NAVAL_STARTS.blue.z, NAVAL_STARTS.blue.rotY], [-600, 500, 0.3]];
  // Xuất phát: phe Xanh ở chỗ TS, hoặc một điểm trên biển.
  for (const [label, sc] of SCRIPTS) {
    const start = starts[SCRIPTS.findIndex(([l]) => l === label) % 2]!;
    const drive = label.startsWith("ahead 60") ? 0.4 : 1;
    const steer = label.startsWith("dead") ? 0.55 : 1;
    const run = stepRun(cls, start, drive, steer, 900, sc);
    runs.push({ label, ...run });
  }
}

const missileRuns: any[] = [];
for (let k = 0; k < 5; k++) {
  let u = { x: num(-100, 100), y: num(10, 60), z: num(-100, 100), yaw: num(-3, 3), pitch: num(-0.3, 0.3), roll: 0, speed: 68 } as any;
  const init = [u.x, u.y, u.z, u.yaw, u.pitch];
  const tr: number[][] = [];
  const ticks = 120;
  for (let t = 0; t < ticks; t++) {
    const wy = Math.sin(t / 25 + k);
    const wp = 0.4 * Math.cos(t / 30 + k);
    u = navalMissileStep(u, wy, wp, DT);
    if ((t + 1) % 20 === 0) tr.push([t + 1, enc(u.x), enc(u.y), enc(u.z), enc(u.yaw), enc(u.pitch), enc(u.roll), enc(u.speed)]);
  }
  missileRuns.push({ k, init: encV(init), ticks, trace: tr });
}

const torpRuns: any[] = [];
for (let k = 0; k < 5; k++) {
  let u = { x: num(-50, 50), y: -2.2, z: num(-50, 50), yaw: num(-3, 3), pitch: 0, roll: 0, speed: 25 } as any;
  const init = [u.x, u.z, u.yaw];
  const guided = k % 2 === 0;
  const tr: number[][] = [];
  for (let t = 0; t < 120; t++) {
    u = torpedoStep(u, Math.sin(t / 20 + k), guided, DT);
    if ((t + 1) % 20 === 0) tr.push([t + 1, enc(u.x), enc(u.y), enc(u.z), enc(u.yaw), enc(u.speed)]);
  }
  torpRuns.push({ k, guided, init: encV(init), ticks: 120, trace: tr });
}

const jetRuns: any[] = [];
for (let k = 0; k < 5; k++) {
  let u = { x: num(-100, 100), y: num(100, 300), z: num(-100, 100), yaw: num(-3, 3), pitch: num(-0.2, 0.2), roll: 0, speed: JET.cruise, yawRate: 0, pitchRate: 0 } as any;
  const init = [u.x, u.y, u.z, u.yaw, u.pitch];
  const tr: number[][] = [];
  for (let t = 0; t < 240; t++) {
    const th = k === 4 ? -0.8 : Math.sin(t / 50 + k);
    u = jetStep(u, Math.sin(t / 35 + k) * 2, 0.3 * Math.cos(t / 45 + k), th, DT);
    if ((t + 1) % 40 === 0) tr.push([t + 1, enc(u.x), enc(u.y), enc(u.z), enc(u.yaw), enc(u.pitch), enc(u.roll), enc(u.speed), enc(u.yawRate), enc(u.pitchRate)]);
  }
  jetRuns.push({ k, init: encV(init), ticks: 240, trace: tr });
}

// ================================================================ 3. vũ khí, giáp, va chạm, trúng đạn (server)

const armorCases = CLASSES.flatMap((c) => WEAPONS.map((w) => ({ cls: c, weapon: w, armor: armorOf(c, w as any) })));

/** Một tàu thử cho trúng đạn: hp, máu bộ phận, lửa rải ngẫu nhiên. */
let i_tiny = false;
function randomShip(team: string, cls: string): ShipState {
  const s = mkShip(team, cls, num(-300, 300), 0, num(-300, 300), num(-3, 3), num(-5, 10));
  const c = SHIPS[cls as keyof typeof SHIPS];
  s.hp = i_tiny ? Math.floor(num(1, 300)) : Math.floor(c.hp * num(0.02, 1));
  for (const p of c.parts) if (R() < 0.3) s.parts.set(p.id, Math.floor(num(1, 100)));
  for (const p of c.parts) if (R() < 0.15) s.fires.set(p.id, Math.floor(num(1, 100)));
  return s;
}

/** Máu bộ phận và cường độ lửa thực (partF / fireF) của mọi bộ phận, theo thứ tự lớp tàu. */
function partSnap(W: any, s: ShipState) {
  return SHIPS[s.cls as keyof typeof SHIPS].parts.map((p) => [p.id, enc(W.partHp(s, p.id))]);
}
function fireSnap(W: any, s: ShipState) {
  return SHIPS[s.cls as keyof typeof SHIPS].parts.map((p) => [p.id, enc(W.fireOf(s, p.id))]);
}

const hitCases: any[] = [];
for (let i = 0; i < 40; i++) {
  const cls = pick(CLASSES);
  const c = SHIPS[cls];
  const phase = i % 7 === 0 ? "prep" : "battle";
  i_tiny = i % 4 === 0;
  const s = randomShip("red", cls);
  i_tiny = false;
  const partId = i % 9 === 0 ? "nope" : pick(c.parts).id;
  const weapon = pick(WEAPONS);
  const dmg = num(0, 500);
  const fireChance = pick([0, 0.15, 0.3, 0.7, 1]);
  const at = [s.x + num(-5, 5), num(0, 8), s.z + num(-5, 5)];
  const rnd = [num(0, 1)];
  const before = { hp: s.hp, parts: [...s.parts], fires: [...s.fires] };
  const ev0 = EV.length;
  const W = mkWorld(SEED, [s], [], phase);
  const pose0 = [s.x, s.y, s.z, s.rotY];
  const { used } = withRq(rnd, () => W.hitShip(s, partId, dmg, weapon, "", at, fireChance, 0));
  hitCases.push({
    cls, phase, partId, weapon, dmg, fireChance, at: encV(at), pose: encV(pose0), rnd, draws: used,
    before: { hp: before.hp, parts: before.parts, fires: before.fires },
    after: { hp: s.hp, partHp: partSnap(W, s), fireOf: fireSnap(W, s), sunk: s.sunk, events: EV.length - ev0 },
  });
  EV.length = 0;
}

const sinkCases: any[] = [];
for (let i = 0; i < 20; i++) {
  const cls = pick(CLASSES);
  const s = randomShip("blue", cls);
  s.hp = 0;
  const c = SHIPS[cls];
  const players = [] as any[];
  for (let k = 0; k < 8; k++) {
    const ship = s;
    const onDeck = R() < 0.6;
    const lx = onDeck ? num(-c.beam / 2, c.beam / 2) : num(-c.beam, c.beam) * 2;
    const lz = onDeck ? num(-c.length / 2, c.length / 2) : num(-c.length, c.length);
    const [wx, wy, wz] = shipToWorld({ x: ship.x, y: ship.y, z: ship.z, rotY: ship.rotY }, lx, 0.5, lz);
    players.push({ id: `p${k}`, team: "blue", alive: R() < 0.9, bot: false, vehicle: R() < 0.1 ? `ship:blue:${k % 3}` : "", swimming: R() < 0.15, x: wx, y: wy, z: wz, rotY: 0 });
  }
  const W = mkWorld(SEED, [s], players, "battle");
  const ev0 = EV.length;
  W.sink(s, "red");
  const killed = EV.slice(ev0).filter((e) => e[0] === "kill").map((e) => e[1]);
  sinkCases.push({
    cls, pose: [s.x, s.y, s.z, s.rotY],
    players: players.map((p) => ({ id: p.id, alive: p.alive, seat: !!p.vehicle, swimming: p.swimming, x: enc(p.x), y: enc(p.y), z: enc(p.z) })),
    killed, sunk: s.sunk,
  });
  EV.length = 0;
}

const collideCases: any[] = [];
for (let i = 0; i < 30; i++) {
  const ca = pick(CLASSES);
  const cb = pick(CLASSES);
  const a = mkShip("blue", ca, num(-50, 50), i % 5 === 0 ? -20 : 0, num(-50, 50), num(-3, 3), num(-20, 20));
  const reach = (SHIPS[ca].length + SHIPS[cb].length) * 0.32;
  const dist = num(0, reach * 1.2);
  const ang = num(-3.2, 3.2);
  const b = mkShip("red", cb, a.x + Math.sin(ang) * dist, 0, a.z + Math.cos(ang) * dist, num(-3, 3), num(-20, 20));
  if (i % 4 === 0) a.y = -12;
  const battle = i % 3 !== 0;
  const rnd = [num(0, 1), num(0, 1), num(0, 1), num(0, 1)];
  const init = { a: [a.x, a.y, a.z, a.rotY, a.speed, a.hp], b: [b.x, b.y, b.z, b.rotY, b.speed, b.hp] };
  const W = mkWorld(SEED, [a, b], [], battle ? "battle" : "prep");
  const { used } = withRq(rnd, () => W.collideShips(DT));
  collideCases.push({
    ca, cb, init, battle, rnd, draws: used,
    out: { a: [enc(a.x), enc(a.y), enc(a.z), enc(a.rotY), enc(a.speed), enc(a.hp)], b: [enc(b.x), enc(b.y), enc(b.z), enc(b.rotY), enc(b.speed), enc(b.hp)] },
  });
  EV.length = 0;
}

const carryCases: any[] = [];
for (let i = 0; i < 30; i++) {
  const ca = pick(CLASSES);
  const cb = pick(CLASSES);
  const a = mkShip("blue", ca, num(-200, 200), 0, num(-200, 200), num(-3, 3), 0);
  const b = mkShip("red", cb, num(-300, 300), 0, num(-300, 300), num(-3, 3), 0);
  // Khung trước: tàu đã đi một đoạn ngắn.
  const prev = { blue: { x: a.x, y: a.y, z: a.z, rotY: a.rotY }, red: { x: b.x, y: b.y, z: b.z, rotY: b.rotY } };
  a.x += num(-2, 2); a.z += num(-2, 2); a.rotY += num(-0.05, 0.05);
  b.x += num(-2, 2); b.z += num(-2, 2); b.rotY += num(-0.05, 0.05);
  const ps = [] as any[];
  for (let k = 0; k < 4; k++) {
    const sh = R() < 0.5 ? a : b;
    const pv = sh.team === "blue" ? prev.blue : prev.red;
    const c = SHIPS[sh.cls];
    const onDeck = R() < 0.7;
    const lx = onDeck ? num(-c.beam / 2, c.beam / 2) : num(-c.beam, c.beam);
    const lz = onDeck ? num(-c.length / 2, c.length / 2) : num(-c.length, c.length);
    const ly = onDeck ? c.deck + num(-2, 1) : num(-5, 30);
    const [x, y, z] = shipToWorld(pv, lx, ly, lz);
    ps.push({ id: `q${k}`, x, y, z, rotY: num(-3, 3) });
  }
  const W = mkWorld(SEED, [a, b], ps.map((p) => ({ ...p, team: "blue", alive: true, bot: false, vehicle: "", swimming: false })), "battle");
  W.prev.set("blue", prev.blue);
  W.prev.set("red", prev.red);
  const corr = ps.map((p) => ({ ...p }));
  const deckOut = [] as any[];
  W.carry(DT);
  void corr;
  void deckOut;
  carryCases.push({
    ca, cb, prev, now: { blue: [a.x, a.y, a.z, a.rotY], red: [b.x, b.y, b.z, b.rotY] },
    players: ps.map((p) => [enc(p.x), enc(p.y), enc(p.z), enc(p.rotY)]),
    out: [...W.room.state.players.values()].map((p: any) => [enc(p.x), enc(p.y), enc(p.z), enc(p.rotY)]),
  });
  EV.length = 0;
}

const deckOfCases: any[] = [];
for (let i = 0; i < 30; i++) {
  const ca = pick(CLASSES);
  const cb = pick(CLASSES);
  const a = mkShip("blue", ca, num(-200, 200), 0, num(-200, 200), num(-3, 3), 0);
  const b = mkShip("red", cb, num(-300, 300), 0, num(-300, 300), num(-3, 3), 0);
  const c = SHIPS[ca];
  // Nửa số ca đứng trên boong (toạ độ riêng của tàu a), còn lại ngoài tàu hoặc dưới nước.
  const onDeck = i % 2 === 0;
  const lp = onDeck ? [num(-c.beam / 2, c.beam / 2), c.deck + num(-0.5, 0.5), num(-c.length / 2, c.length / 2)] : [num(-c.beam, c.beam), num(-3, c.deck + 6), num(-c.length / 2 - 4, c.length / 2 + 4)];
  const wp = shipToWorld({ x: a.x, y: a.y, z: a.z, rotY: a.rotY }, lp[0]!, lp[1]!, lp[2]!);
  const p = { x: wp[0], y: wp[1], z: wp[2] };
  const W = mkWorld(SEED, [a, b], [], "battle");
  const d = W.deckOf(p);
  const cor = W.correctOf(p);
  deckOfCases.push({
    ca, cb, pose: [a.x, a.y, a.z, a.rotY], bpose: [b.x, b.y, b.z, b.rotY], p: [enc(p.x), enc(p.y), enc(p.z)],
    deck: d ? { ship: d.ship.team, local: encV(d.local) } : null,
    correct: { x: enc(cor.x), y: enc(cor.y), z: enc(cor.z), deck: cor.deck ? { ship: cor.deck.ship, x: enc(cor.deck.x), y: enc(cor.deck.y), z: enc(cor.deck.z) } : null },
    speed: enc(W.carrySpeed({ x: p.x, y: p.y, z: p.z })),
  });
  EV.length = 0;
}

const moveCases: any[] = [];
for (let i = 0; i < 30; i++) {
  const ca = pick(CLASSES);
  const a = mkShip("blue", ca, num(-200, 200), 0, num(-200, 200), num(-3, 3), num(-8, 8));
  if (i % 6 === 0) a.sunk = true;
  const c = SHIPS[ca];
  const loc = { x: num(-c.beam, c.beam), y: num(-c.draft - 3, c.deck + 35), z: num(-c.length, c.length) };
  const W = mkWorld(SEED, [a], [], "battle");
  const UNSET = 1e9;
  const mv = { x: UNSET, y: UNSET, z: UNSET, deck: { ship: "blue", x: loc.x, y: loc.y, z: loc.z } as any };
  W.deckMove(mv);
  const changed = mv.x !== UNSET;
  moveCases.push({ ca, pose: [a.x, a.y, a.z, a.rotY, a.speed], sunk: a.sunk, local: [enc(loc.x), enc(loc.y), enc(loc.z)], changed, world: changed ? [enc(mv.x), enc(mv.y), enc(mv.z)] : null });
  EV.length = 0;
}

// Khối tiềm thuỷ (tickShip): lặn, nổi, dưỡng khí, cuốn người.
const diveCases: any[] = [];
for (let i = 0; i < 30; i++) {
  const s = mkShip("blue", "submarine", num(-300, 300), num(-9, 0), num(-300, 300), num(-3, 3), num(-4, 4));
  s.dive = R() < 0.7;
  const real = num(0, 100);
  s.air = Math.round(real);
  s.fires.set("engine", 40);
  const W = mkWorld(SEED, [s], [], "battle");
  W.air.set("blue", real);
  const ev0 = EV.length;
  // Chụp trạng thái trước nhịp (dive ghi đè y và trạng thái lặn).
  const pre = { pose: [s.x, s.y, s.z, s.rotY], speed: enc(s.speed), dive0: s.dive, depth: enc(s.depth), y0: enc(s.y) };
  W.dive(s, DT);
  diveCases.push({
    ...pre, airReal: enc(real), airShown: Math.round(real),
    out: { y: enc(s.y), airReal: enc(W.air.get("blue")), airShown: s.air, dive: s.dive, sweep: EV.slice(ev0).some((e) => e[0] === "sweep"), fires: [...s.fires.keys()] },
  });
  EV.length = 0;
}

// Khối cháy (tickShip): lửa lớn dần, ăn máu bộ phận, lan, đốt máu thân tàu.
const burnCases: any[] = [];
for (let i = 0; i < 30; i++) {
  const cls = pick(CLASSES);
  const c = SHIPS[cls];
  const s = mkShip("blue", cls, 0, 0, 0, 0, 0);
  s.hp = Math.floor(c.hp * num(0.001, 1));
  const ids = c.parts.map((p) => p.id);
  for (let k = 0; k < 1 + Math.floor(R() * 3); k++) s.fires.set(pick(ids), Math.floor(num(1, 100)));
  for (const id of ids) if (R() < 0.4) s.parts.set(id, num(1, 100));
  const burnAcc = i % 3 === 0 ? num(0, 0.9) : 0;
  const rnd = [num(0, 1), num(0, 1), num(0, 1)];
  const dt = i % 2 === 0 ? DT : 0.2;
  const beforeFires = [...s.fires.entries()].map(([k, v]) => [k, enc(v)]);
  const beforeParts = [...s.parts.entries()].map(([k, v]) => [k, enc(v)]);
  const W = mkWorld(SEED, [s], [], "battle");
  W.burnAcc.set("blue", burnAcc);
  const ev0 = EV.length;
  const hp0 = Math.floor(s.hp); // chụp trước nhịp
  const { used } = withRq(rnd, () => W.burn(s, dt));
  const sank = EV.slice(ev0).length;
  burnCases.push({
    cls, dt, hp: hp0, burnAcc,
    rnd, draws: used,
    before: { fires: beforeFires, parts: beforeParts },
    out: { hp: enc(s.hp), burnAcc: enc(W.burnAcc.get("blue")), partHp: partSnap(W, s), fireOf: fireSnap(W, s), sunk: s.sunk, sankCalled: EV.slice(ev0).some((e) => e[0] === "sink") },
  });
  void sank;
  EV.length = 0;
}

// ================================================================ 4. đạn pháo, đạn phòng không, bom chìm, va chạm máy bay

const shellSim: any[] = [];
for (let i = 0; i < 40; i++) {
  const cls = pick(CLASSES);
  const s = mkShip("red", cls, num(-200, 200), 0, num(-200, 200), num(-3, 3), 0);
  const team = "blue";
  const sh = {
    pos: [num(-300, 300), num(5, 200), num(-300, 300)] as number[],
    v: [num(-200, 200), num(-150, 150), num(-200, 200)] as number[],
    life: num(0.05, 8), owner: "o1", team, from: team, weapon: pick(["bbGun", "ddGun", "bomb", "missile", "torpedo"]), age: num(0, 3),
  } as any;
  // Nửa số ca: đạn bay về một khối tàu, điểm trúng nằm trên đoạn đi trong nhịp này.
  if (i % 2 === 0) {
    const tgt = boxPointWorld(s);
    const speed = num(60, 200);
    const dir = unitDir();
    sh.v = [dir[0]! * speed, dir[1]! * speed, dir[2]! * speed];
    const back = DT * num(0, 1);
    sh.pos = [tgt[0] - sh.v[0] * back, tgt[1] - sh.v[1] * back, tgt[2] - sh.v[2] * back];
  }
  const W = mkWorld(SEED, [s], [], "battle");
  W.shells = [{ ...sh }];
  const rnd = [num(0, 1), num(0, 1), num(0, 1)];
  const ev0 = EV.length;
  const { used } = withRq(rnd, () => W.tickShells(DT));
  shellSim.push({
    cls, ship: [s.x, s.y, s.z, s.rotY], shell: { pos: encV(sh.pos), v: encV(sh.v), life: enc(sh.life), age: enc(sh.age), weapon: sh.weapon },
    rnd, draws: used,
    flying: W.shells.length === 1 ? { pos: encV(W.shells[0].pos), v: encV(W.shells[0].v), life: enc(W.shells[0].life) } : null,
    hp: enc(s.hp), events: EV.slice(ev0).map((e) => e[0]),
    impact: EV.slice(ev0).filter((e) => e[0] === "fx" && e[2] !== null).map((e) => [e[1], enc(e[2]), enc(e[3]), enc(e[4])])[0] ?? null,
  });
  EV.length = 0;
}

const flakSim: any[] = [];
for (let i = 0; i < 40; i++) {
  const cls = pick(CLASSES);
  const s = mkShip("red", cls, num(-100, 100), 0, num(-100, 100), num(-3, 3), 0);
  const fv = [num(-200, 200), num(-200, 200), num(-200, 200)];
  const tgt = i % 2 === 0 ? boxPointWorld(s) : [s.x + num(-40, 40), num(2, 60), s.z + num(-40, 40)];
  const back = DT * num(0, 1);
  const f = {
    pos: [tgt[0] - fv[0]! * back, tgt[1] - fv[1]! * back, tgt[2] - fv[2]! * back] as number[],
    v: fv as number[],
    life: num(0.02, 3), owner: "b1", team: "blue", from: "blue", jet: R() < 0.3,
  } as any;
  const units: any[] = [];
  if (R() < 0.6) units.push({ id: "u1", team: "red", kind: pick(["missile", "plane"]), x: f.pos[0] + num(-3, 3), y: f.pos[1] + num(-3, 3), z: f.pos[2] + num(-3, 3), hp: num(10, 300), owner: "x", ship: "red" });
  const people: any[] = [];
  if (R() < 0.5) people.push({ id: "p1", team: "red", alive: true, bot: false, vehicle: "", swimming: false, prone: false, crouching: R() < 0.5, x: f.pos[0] + num(-1, 1), y: num(0, 0.5), z: f.pos[2] + num(-1, 1), rotY: 0, hp: 100 });
  const W = mkWorld(SEED, [s], people, "battle");
  const hp0 = units.map((u) => u.hp);
  const hpBefore = s.hp;
  for (const u of units) W.ns.units.set(u.id, u);
  // tickFlak sửa mảng v tại chỗ: chụp v trước nhịp làm đầu vào.
  const fvPre = encV(f.v);
  W.flak = [{ ...f }];
  const rnd = [num(0, 1), num(0, 1), num(0, 1), num(0, 1)];
  const ev0 = EV.length;
  const { used } = withRq(rnd, () => W.tickFlak(DT));
  // Kết quả một nhịp: đạn đã trúng gì (tên lửa / máy bay, người, tàu) hay bay tiếp, hay hết đường.
  const unitHit = units.some((u) => W.ns.units.get(u.id)?.hp !== hp0[units.indexOf(u)] || !W.ns.units.has(u.id));
  const playerHit = EV.some((e) => e[0] === "damage");
  const shipHit = s.hp !== hpBefore;
  const outcome = unitHit ? "unit" : playerHit ? "player" : shipHit ? "ship" : W.flak.length === 1 ? "flying" : "gone";
  flakSim.push({
    cls, ship: [s.x, s.y, s.z, s.rotY], flak: { pos: encV(f.pos), v: fvPre, life: enc(f.life), jet: f.jet },
    outcome,
    units: units.map((u, k) => ({ id: u.id, kind: u.kind, team: u.team, x: enc(u.x), y: enc(u.y), z: enc(u.z), hp0: enc(hp0[k]) })),
    people: people.map((p) => ({ id: p.id, team: p.team, x: enc(p.x), y: enc(p.y), z: enc(p.z), crouching: !!p.crouching })),
    rnd, draws: used,
    out: {
      flying: W.flak.length, pos: W.flak[0] ? encV(W.flak[0].pos) : null, v: W.flak[0] ? encV(W.flak[0].v) : null,
      hp: enc(s.hp), unitAlive: units.map((u) => W.ns.units.has(u.id)), unitHp: units.map((u) => enc(W.ns.units.get(u.id)?.hp ?? NaN)),
      events: EV.slice(ev0).map((e) => e[0]), damage: EV.slice(ev0).filter((e) => e[0] === "damage").map((e) => [e[1], enc(e[2])]),
    },
  });
  EV.length = 0;
}

const chargeSim: any[] = [];
for (let i = 0; i < 20; i++) {
  const cls = pick(CLASSES);
  const s = mkShip("red", cls, num(-150, 150), num(-2, 0), num(-150, 150), num(-3, 3), 0);
  const c = { x: s.x + num(-40, 40), y: num(-12, -2), z: s.z + num(-40, 40), owner: "b1", team: "blue" };
  const rnd = [num(0, 1), num(0, 1), num(0, 1)];
  const W = mkWorld(SEED, [s], [], "battle");
  // Bom chìm hết giờ ngay nhịp này: tickCharges trừ fuse và y, rồi nổ.
  W.charges = [{ x: c.x, y: c.y, z: c.z, fuse: DT / 2, owner: c.owner, team: c.team }];
  const ev0 = EV.length;
  const hp0 = s.hp; // chụp trước nhịp
  const { used } = withRq(rnd, () => W.tickCharges(DT));
  chargeSim.push({ cls, ship: [s.x, s.y, s.z, s.rotY, hp0], charge: [enc(c.x), enc(c.y), enc(c.z)], rnd, draws: used, hp: enc(s.hp), events: EV.slice(ev0).length });
  EV.length = 0;
}

const unitHits: any[] = [];
for (let i = 0; i < 30; i++) {
  const cls = pick(CLASSES);
  const s = mkShip("red", cls, num(-200, 200), 0, num(-200, 200), num(-3, 3), 0);
  const c = SHIPS[cls];
  const kind = pick(["missile", "plane", "torpedo", "gtorpedo"]);
  const ub = i % 3 === 0 ? [s.x + num(-c.beam, c.beam), num(-3, 30), s.z + num(-c.length / 2, c.length / 2)] : boxPointWorld(s);
  const u = { kind, team: "blue", owner: "b1", ship: "blue", x: ub[0], y: ub[1], z: ub[2] } as any;
  const W = mkWorld(SEED, [s], [], "battle");
  const out = W.hitTest(u);
  unitHits.push({
    cls, pose: [s.x, s.y, s.z, s.rotY], unit: { kind, x: enc(u.x), y: enc(u.y), z: enc(u.z) },
    hitTeam: out.hitShip ? out.hitShip.team : null, part: out.part || null, ground: enc(out.ground),
  });
  EV.length = 0;
}

// ================================================================ 5. ghi file

const doc = {
  note: "Sinh bởi scripts/unity/vectors/naval.ts (tsx). Số NaN/Inf được ghi thành chuỗi. Tàu/bộ phận/khối lấy từ packages/content (navalShips.ts) và server naval.ts (cắt thân hàm).",
  ships: shipsDump,
  halfBeam: hullSamples,
  pose: poseCases,
  mount: mountCases,
  shell: shellCases,
  ray: rayCases,
  inside: insideCases,
  partAt: partAtCases,
  deckBelow: deckCases,
  firePoint: fireCases,
  aaAim: aaCases,
  aaEye: aaEyeCases,
  ballistic: ballCases,
  height: heightCases,
  palms: palmCases,
  aground: agroundCases,
  steer: steerCases,
  runs,
  missile: missileRuns,
  torpedo: torpRuns,
  jet: jetRuns,
  armor: armorCases,
  hit: hitCases,
  sink: sinkCases,
  collide: collideCases,
  carry: carryCases,
  deckOf: deckOfCases,
  deckMove: moveCases,
  dive: diveCases,
  burn: burnCases,
  shells: shellSim,
  flak: flakSim,
  charges: chargeSim,
  unitHit: unitHits,
  constants: {
    AA_VS_MISSILE, AA_MISSILE_LUCKY, SMALL_ARMS_SHIP, SONAR, TORPEDO_DEPTH, SHIP_DAMAGE_XP_STEP,
    FIRE: { grow: FIRE.grow, burn: FIRE.burn, partBurn: FIRE.partBurn, spread: FIRE.spread, max: FIRE.max },
    SUB: { depth: SUB.depth, shallow: SUB.shallow, rate: SUB.rate, air: SUB.air, recharge: SUB.recharge },
  },
};
mkdirSync(dirname(OUT), { recursive: true });
writeFileSync(OUT, JSON.stringify(doc));
const total = poseCases.length + mountCases.length + shellCases.length + rayCases.length + insideCases.length + partAtCases.length + deckCases.length + fireCases.length + aaCases.length + ballCases.length + heightCases.length + palmCases.length + agroundCases.length + steerCases.length + runs.length + missileRuns.length + torpRuns.length + jetRuns.length + armorCases.length + hitCases.length + sinkCases.length + collideCases.length + carryCases.length + deckOfCases.length + moveCases.length + diveCases.length + burnCases.length + shellSim.length + flakSim.length + chargeSim.length + unitHits.length;
console.log(`ghi ${OUT}: ${total} ca`);
