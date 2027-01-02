// Sinh vector đối chiếu cho Core/Combat (ballistics.ts, battle.ts phần khối hộp, battleItems.ts phần đường đạn,
// wounds.ts sát thương theo bộ phận và năng lượng — luật 09/12, docs/SERVER-RULES-1209.md).
// Chạy: npx tsx scripts/unity/vectors/combat.ts  →  apps/unity/CoreTests~/Vectors/combat.json
// Ngẫu nhiên có hạt giống cố định (mulberry32), không dùng Math.random: chạy lại cho ra đúng file này.
import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { warMapById } from "../../../packages/content/src/index.ts";
import {
  buildIndex,
  boxAt,
  boxDurability,
  boxSpan,
  boxesNear,
  bulletPasses,
  bulletThrough,
  bulletWallFactor,
  deckTop,
  insideBox,
  penetrable,
  pointInBox,
  raycastBoxes,
  raycastBoxesHit,
  PEN_MAX,
  PEN_DAMAGE,
  type BattleBox,
  type BoxIndex,
} from "../../../packages/content/src/battle.ts";
import {
  PEN_MAT,
  PEN_THICK,
  RICOCHET,
  penCost,
  SHEET_METAL,
  boxNormalAt,
  caliberOf,
  penetrableBy,
  penetration,
  ricochet,
  ricochetLimit,
  type Caliber,
} from "../../../packages/content/src/ballistics.ts";
import {
  BULLET_DRAG,
  BULLET_GRAVITY,
  HITBOX,
  WEAPON,
  bulletAt,
  bulletDragOf,
  bulletEnergy,
  bulletSpeed,
  bulletTime,
  bulletDrop,
  bulletSteps,
  flightDistance,
  flightTime,
  hitPart,
  hitboxHeight,
  projectileAt,
  weaponDrop,
  type Boost,
} from "../../../packages/content/src/battleItems.ts";
import { ENERGY_FULL, HIT_ZONES, ZONE_GEOMETRY, ZONE_MULT, damageAt, energyFactor, hitZone, shotDamage, zoneArmor, zoneMult, bleedLevel, canClimb, canJump, canSprint, canTwoHand, hitSide, woundReload, woundSpeed, woundSway, WOUND } from "../../../packages/content/src/wounds.ts";
import type { BodyPose } from "../../../packages/content/src/squad.ts";

type V3 = [number, number, number];

// ---------------------------------------------------------------- PRNG (mulberry32, hạt giống cố định)
function mulberry32(seed: number): () => number {
  let a = seed >>> 0;
  return () => {
    a = (a + 0x6d2b79f5) >>> 0;
    let t = a;
    t = Math.imul(t ^ (t >>> 15), t | 1);
    t ^= t + Math.imul(t ^ (t >>> 7), t | 61);
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}
const rnd = mulberry32(20261208);
const between = (a: number, b: number) => a + (b - a) * rnd();
const pick = <T>(xs: readonly T[]): T => xs[Math.floor(rnd() * xs.length)]!;

// ---------------------------------------------------------------- vector nhỏ
const add = (a: V3, b: V3): V3 => [a[0] + b[0], a[1] + b[1], a[2] + b[2]];
const sub = (a: V3, b: V3): V3 => [a[0] - b[0], a[1] - b[1], a[2] - b[2]];
const mul = (a: V3, k: number): V3 => [a[0] * k, a[1] * k, a[2] * k];
const len = (a: V3) => Math.hypot(a[0], a[1], a[2]);
const norm = (a: V3): V3 => {
  const l = len(a) || 1;
  return [a[0] / l, a[1] / l, a[2] / l];
};
const dot = (a: V3, b: V3) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
const randUnit = (): V3 => {
  const z = between(-1, 1);
  const t = between(0, 2 * Math.PI);
  const r = Math.sqrt(1 - z * z);
  return [r * Math.cos(t), z, r * Math.sin(t)];
};
/** Điểm thế giới của toạ độ cục bộ l trong khối i (trục lấy từ index.axes). */
function localToWorld(index: BoxIndex, i: number, l: V3): V3 {
  const b = index.boxes[i]!;
  const k = i * 9;
  const a = index.axes;
  let p: V3 = [b.x, b.y, b.z];
  for (let j = 0; j < 3; j++) {
    const ax: V3 = [a[k + j * 3]!, a[k + j * 3 + 1]!, a[k + j * 3 + 2]!];
    p = add(p, mul(ax, l[j]!));
  }
  return p;
}
const halves = (b: BattleBox): V3 => [b.w / 2, b.h / 2, b.d / 2];
/** Điểm cục bộ ngẫu nhiên trong khối, mỗi trục lấy tỉ lệ riêng (k: biên độ tỉ lệ nửa cạnh). */
const randLocal = (b: BattleBox, lo: number, hi: number): V3 => {
  const h = halves(b);
  return [h[0] * between(lo, hi), h[1] * between(lo, hi), h[2] * between(lo, hi)];
};

// ---------------------------------------------------------------- JSON: Infinity không biểu diễn được, ghi chuỗi
const enc = (v: unknown): unknown => {
  if (typeof v === "number") return Number.isFinite(v) ? v : String(v);
  if (Array.isArray(v)) return v.map(enc);
  if (v && typeof v === "object") return Object.fromEntries(Object.entries(v).map(([k, x]) => [k, enc(x)]));
  return v;
};

function boxJson(b: BattleBox) {
  const o: Record<string, unknown> = { x: b.x, y: b.y, z: b.z, w: b.w, h: b.h, d: b.d, rot: b.rot, pitch: b.pitch, mat: b.mat, solid: b.solid };
  if (b.part) o.part = b.part;
  if (b.deck) o.deck = true;
  return o;
}

// ---------------------------------------------------------------- bản đồ thật + các chỉ mục
const map = warMapById("frontier", 1);
const boxes = map.boxes;
const mapIdx = buildIndex(boxes);
const deadList: number[] = [];
const deadIdx = buildIndex(boxes);
deadIdx.dead = new Uint8Array(boxes.length);
for (let i = 0; i < boxes.length; i++) if (rnd() < 0.08) {
  deadIdx.dead[i] = 1;
  deadList.push(i);
}
// Khối cầu (deck) tổng hợp: bản đồ hiện không có, dựng riêng để kiểm deckTop.
const deckBoxes: BattleBox[] = Array.from({ length: 14 }, () => ({
  x: between(-60, 60),
  y: between(1, 6),
  z: between(-60, 60),
  w: between(2, 9),
  h: between(0.2, 0.6),
  d: between(2, 9),
  rot: between(-Math.PI, Math.PI),
  pitch: 0,
  mat: "road" as const,
  solid: true,
  deck: true,
  part: "base" as const,
}));
const deckIdx = buildIndex(deckBoxes);

const b0 = (i: number) => boxes[i]!;
const solids = boxes.map((b, i) => i).filter((i) => boxes[i]!.solid);
const penetrables = solids.filter((i) => penetrableBy(boxes[i]!, "rifle") || penetrableBy(boxes[i]!, "light") || penetrableBy(boxes[i]!, "heavy"));
const ricochetables = solids.filter((i) => ricochetLimit(boxes[i]!.mat) > 0);
console.error(`boxes=${boxes.length} solid=${solids.length} penetrable=${penetrables.length} ricochetable=${ricochetables.length} deck(map)=${boxes.filter((b) => b.deck).length}`);

type Kind = "hit" | "miss" | "graze" | "vertical";
const stats: Record<string, { n: number; hits: number }> = {};
const note = (fn: string, hit: boolean) => {
  const s = (stats[fn] ??= { n: 0, hits: 0 });
  s.n++;
  if (hit) s.hits++;
};
// Thống kê theo loại tia (hit/miss/graze/vertical), in ra để kiểm độ phủ.
const kindStats: Record<string, { n: number; hits: number }> = {};

type Case = Record<string, unknown>;
const cases: Case[] = [];
const IDX = { map: "map", mapDead: "mapDead", deck: "deck" } as const;
const idxOf = (name: string): BoxIndex => (name === "mapDead" ? deadIdx : name === "deck" ? deckIdx : mapIdx);

// ---------------------------------------------------------------- tia: hit / miss / graze / vertical
/** Tia trúng khối i: đi từ điểm xa tới một điểm trong khối. */
function rayHit(i: number): { o: V3; d: V3; max: number } {
  const b = boxes[i]!;
  const target = localToWorld(mapIdx, i, randLocal(b, -0.8, 0.8));
  const dist = between(4, 40);
  const o = add(target, mul(randUnit(), dist));
  return { o, d: norm(sub(target, o)), max: dist + 6 };
}
/** Tia lướt mép khối: nhắm ra ngoài một mép một chút. */
function rayGraze(i: number): { o: V3; d: V3; max: number } {
  const b = boxes[i]!;
  const h = halves(b);
  const l: V3 = [between(-1, 1) * h[0], between(-1, 1) * h[1], between(-1, 1) * h[2]];
  const axis = Math.floor(rnd() * 3);
  l[axis] = (rnd() < 0.5 ? -1 : 1) * (h[axis]! + between(0.002, 0.06));
  const target = localToWorld(mapIdx, i, l);
  const dist = between(4, 40);
  const o = add(target, mul(randUnit(), dist));
  return { o, d: norm(sub(target, o)), max: dist + 6 };
}

// Số lượng từng nhóm (xem tổng cuối file).
for (let n = 0; n < 60; n++) {
  const kinds: Kind[] = ["hit", "hit", "miss", "graze", "vertical"];
  const kind = pick(kinds);
  const i = pick(solids);
  let o: V3;
  let d: V3;
  let max: number;
  if (kind === "hit") ({ o, d, max } = rayHit(i));
  else if (kind === "graze") ({ o, d, max } = rayGraze(i));
  else if (kind === "vertical") {
    const b = boxes[i]!;
    const top = b.y + b.h / 2;
    const down = rnd() < 0.7;
    const x = b.x + between(-0.4, 0.4) * b.w;
    const z = b.z + between(-0.4, 0.4) * b.d;
    o = [x, down ? top + between(2, 25) : b.y - b.h / 2 - between(2, 25), z];
    d = [0, down ? -1 : 1, 0];
    max = 60;
  } else {
    // Gần khối nhưng hướng ngẫu nhiên: phần lớn trượt.
    o = [b0(i).x + between(-25, 25), between(0.5, 8), b0(i).z + between(-25, 25)];
    d = randUnit();
    max = between(3, 15);
  }
  d = norm(d);
  const bullet = rnd() < 0.5;
  const withDead = rnd() < 0.2;
  const skip = rnd() < 0.15 ? pick(solids) : -1;
  const idxName = withDead ? IDX.mapDead : IDX.map;
  const r = raycastBoxesHit(idxOf(idxName), o, d, max, bullet, skip);
  note("raycastBoxesHit", r.i >= 0);
  const ks = (kindStats[kind] ??= { n: 0, hits: 0 });
  ks.n++;
  if (r.i >= 0) ks.hits++;
  cases.push({ fn: "raycastBoxesHit", kind, idx: idxName, o, d, max, bullet, skip, expect: enc({ t: r.t, i: r.i }) });
  if (n % 8 === 0) {
    // Vỏ bọc raycastBoxes: chỉ trả khoảng cách.
    const t = raycastBoxes(idxOf(idxName), o, d, max, bullet);
    cases.push({ fn: "raycastBoxes", kind, idx: idxName, o, d, max, bullet, expect: enc(t) });
  }
}

// ---------------------------------------------------------------- đạn xuyên tường mỏng (bulletThrough)
const CALS: Caliber[] = ["heavy", "rifle", "light", "pellet"];
for (let n = 0; n < 30; n++) {
  // Đi qua tấm mỏng (gỗ, vữa, tôn...) rồi tới khối khác; có khi bị bê tông chặn.
  const i = pick(n % 4 === 0 ? solids : penetrables);
  const b = boxes[i]!;
  const c: V3 = [b.x, b.y, b.z];
  // Nửa số lần bắn vuông góc mặt tấm (đi qua mỏng nhất), nửa còn lại hướng ngẫu nhiên.
  const ax = Math.floor(rnd() * 3);
  const d = norm(rnd() < 0.5 ? [mapIdx.axes[i * 9 + ax * 3]!, mapIdx.axes[i * 9 + ax * 3 + 1]!, mapIdx.axes[i * 9 + ax * 3 + 2]!] : randUnit());
  const dist = between(3, 30) + Math.max(...halves(b));
  const o = sub(c, mul(d, dist));
  const cal = pick(CALS);
  const maxPens = pick([1, 1, 2, 3]);
  const max = dist + between(1, 40);
  const withDead = rnd() < 0.15;
  const idxName = withDead ? IDX.mapDead : IDX.map;
  const r = bulletThrough(idxOf(idxName), o, d, max, maxPens, cal);
  note("bulletThrough", Number.isFinite(r.t));
  note("bulletThroughPassed", r.pens.length > 0);
  cases.push({
    fn: "bulletThrough",
    kind: "through",
    idx: idxName,
    o,
    d,
    max,
    maxPens,
    cal,
    expect: enc({ t: r.t, i: r.i, pens: r.pens, mult: r.mult }),
  });
}

// ---------------------------------------------------------------- boxSpan
for (let n = 0; n < 15; n++) {
  const i = pick(solids);
  const b = boxes[i]!;
  const d = randUnit();
  const o = add([b.x, b.y, b.z], mul(randUnit(), between(0, 4) + Math.max(...halves(b))));
  const target = localToWorld(mapIdx, i, randLocal(b, -0.6, 0.6));
  const dd = n % 3 !== 0 ? norm(sub(target, o)) : d;
  const span = boxSpan(mapIdx, i, o, dd);
  note("boxSpan", Number.isFinite(span[0]));
  cases.push({ fn: "boxSpan", idx: IDX.map, i, o, d: dd, expect: enc(span) });
}

// ---------------------------------------------------------------- phản xạ và pháp tuyến mặt
for (let n = 0; n < 28; n++) {
  const i = n < 20 ? pick(ricochetables.length ? ricochetables : solids) : pick(solids);
  const b = boxes[i]!;
  const h = halves(b);
  // Điểm trên một mặt: một trục ép về ±nửa cạnh, hai trục còn lại rải trên mặt.
  const axis = Math.floor(rnd() * 3);
  const l: V3 = [between(-1, 1) * h[0], between(-1, 1) * h[1], between(-1, 1) * h[2]];
  l[axis] = (rnd() < 0.5 ? -1 : 1) * h[axis]! * (rnd() < 0.9 ? 1 : 0.5);
  const p = localToWorld(mapIdx, i, l);
  // Pháp tuyến mặt đó (từ index.axes) để dựng hướng bắn sượt.
  const nrm = boxNormalAt(mapIdx, i, p);
  note("boxNormalAt", true);
  cases.push({ fn: "boxNormalAt", idx: IDX.map, i, p, expect: enc(nrm) });
  if (n < 20) {
    // Góc sượt rải từ rất nhỏ tới gần đâm thẳng, để vượt và dưới giới hạn đều có.
    const phi = n < 4 ? between(0.02, 0.12) : n < 12 ? between(0.12, 0.3) : between(0.3, 1.4);
    // Tiếp tuyến vuông góc với pháp tuyến: u − n·(u·n).
    const u = randUnit();
    const t0 = norm(sub(u, mul(nrm as V3, dot(u, nrm as V3))));
    const d = norm(add(mul(nrm as V3, -Math.sin(phi)), mul(t0, Math.cos(phi))));
    const r = ricochet(mapIdx, i, p, d);
    note("ricochet", r !== null);
    cases.push({ fn: "ricochet", idx: IDX.map, i, p, d, expect: enc(r) });
  }
}

// ---------------------------------------------------------------- tra khối theo điểm
const aroundBox = (i: number): V3 => localToWorld(mapIdx, i, randLocal(boxes[i]!, -1.4, 1.4));
for (let n = 0; n < 10; n++) {
  const p: V3 = n % 2 === 0 ? aroundBox(pick(solids)) : [between(-170, 170), between(-2, 25), between(-170, 170)];
  const pad = pick([0, 0, 0.1, 0.3]);
  const idxName = n % 4 === 3 ? IDX.mapDead : IDX.map;
  // boxAt trả khối; ghi chỉ số khối để C# so sánh (−1: không có).
  const hit = boxAt(idxOf(idxName), p[0], p[1], p[2], pad);
  const v = hit ? idxOf(idxName).boxes.indexOf(hit) : -1;
  note("boxAt", v >= 0);
  cases.push({ fn: "boxAt", idx: idxName, p, pad, expect: v });
}
for (let n = 0; n < 6; n++) {
  const p = aroundBox(pick(solids));
  const pad = pick([0, 0.2]);
  const r = insideBox(mapIdx, p[0], p[1], p[2], pad);
  note("insideBox", r);
  cases.push({ fn: "insideBox", idx: IDX.map, p, pad, expect: r });
}
for (let n = 0; n < 8; n++) {
  const i = pick(solids);
  const b = boxes[i]!;
  const p: V3 = n % 2 === 0 ? aroundBox(i) : [b.x + between(-2, 2), b.y, b.z + between(-2, 2)];
  const pad = pick([0, 0.05, 0.4]);
  const r = pointInBox(b, p[0], p[1], p[2], pad);
  note("pointInBox", r);
  cases.push({ fn: "pointInBox", box: boxJson(b), p, pad, expect: r });
}
for (let n = 0; n < 8; n++) {
  const x = between(-160, 160);
  const z = between(-160, 160);
  const r = between(0.5, 20);
  const idxName = n % 4 === 3 ? IDX.mapDead : IDX.map;
  const list = boxesNear(idxOf(idxName), x, z, r).map((b) => idxOf(idxName).boxes.indexOf(b));
  note("boxesNear", list.length > 0);
  cases.push({ fn: "boxesNear", idx: idxName, x, z, r, expect: list });
}
for (let n = 0; n < 6; n++) {
  const d = deckBoxes[Math.floor(rnd() * deckBoxes.length)]!;
  const x = n < 4 ? d.x + between(-1, 1) * d.w : between(-70, 70);
  const z = n < 4 ? d.z + between(-1, 1) * d.d : between(-70, 70);
  const t = deckTop(deckIdx, x, z);
  note("deckTop", Number.isFinite(t));
  cases.push({ fn: "deckTop", idx: IDX.deck, x, z, expect: enc(t) });
}

// ---------------------------------------------------------------- vật liệu, xuyên, độ bền (theo khối)
// Mỗi vật liệu được thử ít nhất một lần cho từng hàm theo vật liệu (không để sót nhánh nào), cộng vài case ngẫu nhiên.
const MATS = ["concrete", "plaster", "brick", "metal", "container", "wood", "stone", "sandbag", "road", "hull", "rust", "sign", "fence", "roof"] as const;
type Opt = { thin?: number; solid?: boolean; part?: BattleBox["part"] | "none" };
const PARTS: (BattleBox["part"])[] = ["base", "wall", "floor", "roof", "prop", undefined];
/** Khối tổng hợp: thin (nếu có) đặt độ dày trục d, các cạnh còn lại 2 m; không thì ngẫu nhiên. */
function synthBox(mat: BattleBox["mat"], o: Opt = {}): BattleBox {
  const part = o.part === "none" ? undefined : o.part ?? pick(PARTS);
  return {
    x: 0,
    y: 0,
    z: 0,
    w: o.thin === undefined ? between(0.02, 1.4) : 2,
    h: o.thin === undefined ? between(0.02, 3) : 2,
    d: o.thin ?? between(0.02, 1.4),
    rot: 0,
    pitch: 0,
    mat,
    solid: o.solid ?? rnd() < 0.9,
    ...(part ? { part } : {}),
  };
}
for (const mat of MATS) {
  const box = synthBox(mat, { solid: true, part: "wall" });
  const cal = pick(CALS);
  const thick = between(0, 0.9);
  const v = penetration(box, cal, thick);
  note("penetration", v > 0);
  cases.push({ fn: "penetration", box: boxJson(box), cal, thick, expect: v });
}
// Tôn: kim loại mỏng (dưới SHEET_METAL) xuyên được, cùng kim loại dày thì không; mọi cỡ đạn.
for (const mat of ["metal", "rust", "container"] as const) {
  for (const cal of CALS) {
    const box = synthBox(mat, { thin: between(0.02, 0.1), solid: true, part: "wall" });
    const thick = between(0, 0.5);
    cases.push({ fn: "penetration", box: boxJson(box), cal, thick, expect: penetration(box, cal, thick) });
    cases.push({ fn: "penetrableBy", box: boxJson(box), cal, expect: penetrableBy(box, cal) });
  }
  const thickBox = synthBox(mat, { thin: 0.5, solid: true, part: "wall" });
  cases.push({ fn: "penetrableBy", box: boxJson(thickBox), cal: "rifle", expect: penetrableBy(thickBox, "rifle") });
}
for (const mat of MATS) {
  const box = synthBox(mat, { solid: true });
  const cal = pick(CALS);
  const v = penetrableBy(box, cal);
  note("penetrableBy", v);
  cases.push({ fn: "penetrableBy", box: boxJson(box), cal, expect: v });
  cases.push({ fn: "penetrable", box: boxJson(box), expect: penetrable(box) });
  cases.push({ fn: "bulletPasses", box: boxJson(box), expect: bulletPasses(box) });
}
// Thêm: lưới thép (fence) chỉ đạn bỏ qua; khối không đặc vẫn kiểm được.
cases.push({ fn: "bulletPasses", box: boxJson(synthBox("fence", { solid: false })), expect: true });
for (const mat of MATS) {
  const box = synthBox(mat, { thin: 0.3, solid: true, part: "wall" });
  const v = boxDurability(box);
  note("boxDurability", v > 0);
  cases.push({ fn: "boxDurability", box: boxJson(box), expect: v });
  cases.push({ fn: "bulletWallFactor", box: boxJson(box), expect: bulletWallFactor(box) });
}
// Độ bền: khối bị loại (móng, sàn, mái, không đặc, quá dày) và khối ngẫu nhiên.
for (const o of [{ part: "base" }, { part: "floor" }, { part: "roof" }, { solid: false }, { thin: 1.2 }] as Opt[]) {
  const box = synthBox("brick", { solid: true, part: "wall", ...o });
  cases.push({ fn: "boxDurability", box: boxJson(box), expect: boxDurability(box) });
}
for (let n = 0; n < 4; n++) {
  const box = synthBox(pick(MATS));
  const v = boxDurability(box);
  note("boxDurability", v > 0);
  cases.push({ fn: "boxDurability", box: boxJson(box), expect: v });
}
for (const mat of MATS) cases.push({ fn: "ricochetLimit", mat, expect: ricochetLimit(mat) });

// ---------------------------------------------------------------- đường đạn (battleItems.ts)
const WEAPON_LIST = [...WEAPON.values()];
for (let n = 0; n < 8; n++) {
  const o: V3 = [between(-50, 50), between(0, 3), between(-50, 50)];
  const d = randUnit();
  const v = between(60, 950);
  const s = between(0, 300);
  cases.push({ fn: "bulletAt", o, d, v, s, expect: bulletAt(o, d, v, s) });
}
for (let n = 0; n < 6; n++) {
  const v = between(60, 950);
  const s = between(0, 400);
  cases.push({ fn: "bulletDrop", v, s, expect: bulletDrop(v, s) });
}
for (let n = 0; n < 5; n++) {
  const v = between(60, 950);
  const max = between(1, 400);
  cases.push({ fn: "bulletSteps", v, max, expect: bulletSteps(v, max) });
}
const randBoost = (v: number): Boost | undefined => {
  const r = rnd();
  if (r < 0.35) return undefined;
  // Có khi vmax ≤ v (nhánh không tăng tốc), có khi accel ≤ 0.
  return { vmax: r < 0.45 ? v - 20 : v + between(20, 500), accel: r < 0.9 ? between(20, 400) : 0 };
};
for (let n = 0; n < 10; n++) {
  const v = between(60, 950);
  const s = between(0, 400);
  const boost = randBoost(v);
  cases.push({ fn: "flightTime", v, s, boost: boost ?? null, expect: flightTime(v, s, boost) });
}
for (let n = 0; n < 8; n++) {
  const v = between(60, 950);
  const t = between(0, 3);
  const boost = randBoost(v);
  cases.push({ fn: "flightDistance", v, t, boost: boost ?? null, expect: flightDistance(v, t, boost) });
}
for (let n = 0; n < 8; n++) {
  const o: V3 = [between(-50, 50), between(0, 3), between(-50, 50)];
  const d = randUnit();
  const v = between(60, 950);
  const s = between(0, 300);
  const boost = randBoost(v);
  cases.push({ fn: "projectileAt", o, d, v, s, boost: boost ?? null, expect: projectileAt(o, d, v, s, boost) });
}
for (const def of WEAPON_LIST) {
  const s = between(0, 300);
  cases.push({ fn: "weaponDrop", velocity: def.velocity, boost: def.boost ?? null, s, expect: weaponDrop(def, s) });
}
for (let n = 0; n < 2; n++) cases.push({ fn: "hitboxHeight", crouch: n === 1, expect: hitboxHeight(n === 1) });
for (let n = 0; n < 4; n++) {
  const claim = rnd() < 0.7 ? "head" : "body";
  const targetY = between(0, 2);
  const py = targetY + between(0.5, 2.1);
  const crouch = rnd() < 0.5;
  cases.push({ fn: "hitPart", claimHead: claim === "head", py, targetY, crouch, expect: hitPart(claim, py, targetY, crouch) });
}

// ---------------------------------------------------------------- lực cản (battleItems.ts, luật 09/12)
for (let n = 0; n < 12; n++) {
  const v = n < 2 ? [200, 1200][n]! : between(60, 1100);
  const s = between(0, 600);
  cases.push({ fn: "bulletDragOf", v, expect: bulletDragOf(v) });
  cases.push({ fn: "bulletSpeed", v, s, expect: bulletSpeed(v, s) });
  cases.push({ fn: "bulletTime", v, s, expect: bulletTime(v, s) });
  cases.push({ fn: "bulletEnergy", v, s, expect: bulletEnergy(v, s) });
}

// ---------------------------------------------------------------- sức xuyên theo vật liệu: tường 0,25 m mỗi vật liệu × cỡ đạn
for (const mat of MATS) {
  const wall = synthBox(mat, { thin: 0.25, solid: true, part: "wall" });
  const thin = synthBox(mat, { thin: 0.08, solid: true, part: "wall" });
  for (const box of [wall, thin]) {
    cases.push({ fn: "penCost", box: boxJson(box), thick: box.d, expect: enc(penCost(box, box.d)) });
    for (const cal of CALS) {
      cases.push({ fn: "penetration", box: boxJson(box), cal, thick: box.d, expect: penetration(box, cal, box.d) });
      cases.push({ fn: "penetrableBy", box: boxJson(box), cal, expect: penetrableBy(box, cal) });
    }
  }
}

// ---------------------------------------------------------------- bộ phận trúng (wounds.ts hitZone)
for (let n = 0; n < 160; n++) {
  const kind = n % 4;
  const b: BodyPose = {
    x: between(-50, 50),
    y: between(0, 20),
    z: between(-50, 50),
    rotY: between(-Math.PI, Math.PI),
    crouch: kind === 1,
    prone: kind === 3,
    lean: kind === 2 ? between(-1, 1) : 0,
  };
  const h = b.prone ? between(0, 0.6) : between(0, b.crouch ? 1.3 : 1.8);
  const r = between(0, 0.45);
  const a = between(-Math.PI, Math.PI);
  const reach = b.prone ? between(-1.1, 1) : 0;
  const p: V3 = [b.x + Math.cos(a) * r + Math.sin(b.rotY) * reach, b.y + h, b.z + Math.sin(a) * r + Math.cos(b.rotY) * reach];
  const head = rnd() < 0.15;
  const z = hitZone(p, b, head);
  note("hitZone:" + z, true);
  cases.push({ fn: "hitZone", p, pose: b, head, expect: z, side: hitSide(p, b, z) });
}

// Vết thương: mọi tổ hợp 12 bit → [tốc độ, rung, thay đạn, chạy, nhảy, hai tay, leo, mức chảy máu].
cases.push({
  fn: "woundState",
  wound: WOUND,
  expect: Array.from({ length: 4096 }, (_, b) => [woundSpeed(b), woundSway(b), woundReload(b), +canSprint(b), +canJump(b), +canTwoHand(b), +canClimb(b), bleedLevel(b)]),
});

// ---------------------------------------------------------------- hệ số bộ phận, năng lượng, sát thương (wounds.ts)
const weaponJson = (d: (typeof WEAPON_LIST)[number]) => ({ id: d.id, class: d.class, ammo: d.ammo, pellets: d.pellets, headshot: d.headshot, damage: d.damage, range: d.range, velocity: d.velocity });
for (const def of WEAPON_LIST) {
  for (const zone of HIT_ZONES) cases.push({ fn: "zoneMult", weapon: weaponJson(def), zone, expect: zoneMult(def, zone) });
  for (let n = 0; n < 3; n++) {
    const s = between(0, 650);
    const zone = pick(HIT_ZONES);
    const through = rnd() < 0.5 ? 1 : between(0.2, 1);
    cases.push({ fn: "energyFactor", v: def.velocity, s, expect: energyFactor(def.velocity, s) });
    cases.push({ fn: "damageAt", weapon: weaponJson(def), s, expect: damageAt(def, s) });
    cases.push({ fn: "shotDamage", weapon: weaponJson(def), s, zone, through, expect: shotDamage(def, s, zone, through) });
  }
}
for (const zone of HIT_ZONES) cases.push({ fn: "zoneArmor", zone, expect: zoneArmor(zone) ?? "none" });

// ---------------------------------------------------------------- ghi file
const constants = {
  bulletDrag: BULLET_DRAG,
  penMat: PEN_MAT,
  zoneMult: ZONE_MULT,
  zoneGeometry: ZONE_GEOMETRY,
  energyFull: ENERGY_FULL,
  penThick: PEN_THICK,
  sheetMetal: SHEET_METAL,
  penMax: PEN_MAX,
  penDamage: PEN_DAMAGE,
  ricochet: RICOCHET,
  bulletGravity: BULLET_GRAVITY,
  hitbox: HITBOX,
};

const payload = {
  note: "Sinh bởi scripts/unity/vectors/combat.ts. Không sửa tay. Infinity ghi thành chuỗi \"Infinity\"/\"-Infinity\".",
  constants: enc(constants),
  boxes: boxes.map(boxJson),
  dead: deadList,
  deck: deckBoxes.map(boxJson),
  cases,
};

const here = path.dirname(fileURLToPath(import.meta.url));
const outPath = path.resolve(here, "../../../apps/unity/CoreTests~/Vectors/combat.json");
fs.mkdirSync(path.dirname(outPath), { recursive: true });
fs.writeFileSync(outPath, JSON.stringify(payload));

const byFn: Record<string, number> = {};
for (const c of cases) byFn[c.fn as string] = (byFn[c.fn as string] ?? 0) + 1;
console.error(`wrote ${cases.length} cases to ${outPath}`);
console.error(JSON.stringify(byFn));
console.error(JSON.stringify(stats));
console.error("ray kinds (n, hits):", JSON.stringify(kindStats));
