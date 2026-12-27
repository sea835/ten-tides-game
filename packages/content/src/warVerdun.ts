import { tower, type Builder } from "./battle.ts";
import type { World } from "./worldgen.ts";
import { makeRand } from "./worldgen.ts";
import {
  CraterField,
  TrenchField,
  ammoCrates,
  bastionTower,
  buildHq,
  flattenSites,
  grassPatches,
  groveTrees,
  heavyLoot,
  lerp,
  lineTrench,
  markDeck,
  pillbox,
  polyDist,
  rampart,
  ruin,
  scatterCraters,
  siteOn,
  smooth,
  wireLine,
  woodTower,
  zigzag,
  type Pt,
  type Trench,
  type WarMapDef,
} from "./warKit.ts";

// Verdun (Pháp, 1916): đồi thấp bị đạn pháo cày nát thành "vùng đất không người" chi chít hố bom, rừng cháy trơ
// thân. Mỗi phe một hệ thống chiến hào Thế chiến I: hào tiền tuyến răng cưa, hào yểm trợ phía sau, hào giao thông nối
// hai tuyến, hầm trú ẩn, ổ súng máy; trước hào là các dải dây thép gai. Giữa trận địa là pháo đài Douaumont (A, tường
// bê tông đa giác, hào sâu bao quanh, tháp pháo), pháo đài Vaux (B) và làng Fleury đổ nát (C). Hai bên mỗi phe có
// một đồi (Mort-Homme, đồi 304; rừng Caures, Thiaumont).

const HALF = 330;
const HILLS = [
  { x: -170, z: 120, r: 55, h: 12 },
  { x: -160, z: -130, r: 55, h: 11 },
  { x: 170, z: 125, r: 55, h: 11 },
  { x: 165, z: -125, r: 55, h: 12 },
  { x: 0, z: 150, r: 70, h: 10 },
  { x: 15, z: -150, r: 60, h: 8 },
];

/** Sông Meuse: chảy tây → đông giữa làng Fleury và pháo đài Douaumont, sâu cho thuyền chạy, hai khúc cạn lội qua được. */
export const RIVER: readonly Pt[] = [
  [-290, 62],
  [-250, 58],
  [-180, 78],
  [-110, 70],
  [-40, 88],
  [30, 72],
  [100, 84],
  [175, 66],
  [250, 74],
  [290, 66],
];
export const RIVER_BED = 9;
const RIVER_BANK = 18;
const RIVER_FLOOR = -2.6;
const FORD_FLOOR = -0.7;
export const BRIDGE_X = 0;
/** Hai khúc cạn qua sông ở vùng đất không người để bộ binh và xe lội qua. */
export const FORDS: readonly { x: number }[] = [{ x: -60 }, { x: 60 }];

/** Độ cao đáy sông theo x: khúc cạn nông -0,7 m để lội qua, đoạn còn lại sâu -2,6 m cho thuyền chạy. */
function riverFloor(x: number): number {
  let dx = Infinity;
  for (const f of FORDS) dx = Math.min(dx, Math.abs(x - f.x));
  return lerp(FORD_FLOOR, RIVER_FLOOR, smooth(9, 15, dx));
}

function raw(x: number, z: number): number {
  let h = 4 + 2.6 * Math.sin(x * 0.017 + 0.3) * Math.cos(z * 0.014 + 0.8) + 1.4 * Math.sin((x + z) * 0.029) + 0.7 * Math.cos(x * 0.06 - z * 0.05);
  for (const hl of HILLS) {
    const d = Math.hypot(x - hl.x, z - hl.z);
    if (d < hl.r) h += hl.h * smooth(hl.r, hl.r * 0.2, d);
  }
  // Mép bản đồ cao dần (khỏi lộ chân trời phẳng).
  h += 10 * smooth(HALF - 50, HALF - 5, Math.max(Math.abs(x), Math.abs(z)));
  return h;
}

const BRIDGE_Z = riverZ(BRIDGE_X);
const BRIDGE_TOP = Math.round(((raw(BRIDGE_X, BRIDGE_Z - 19) + raw(BRIDGE_X, BRIDGE_Z + 19)) / 2) * 2) / 2;

const S = (o: Parameters<typeof siteOn>[1]) => siteOn(raw, o);

const SITES = [
  S({ id: "hqb", name: "Căn cứ Xanh", kind: "armory", ground: "concrete", x: -262, z: 0, rx: 30, rz: 26, rot: 0, build: buildHq }),
  S({ id: "hqr", name: "Căn cứ Đỏ", kind: "armory", ground: "concrete", x: 262, z: 0, rx: 30, rz: 26, rot: Math.PI, build: buildHq }),
  S({ id: "a", name: "Pháo đài Douaumont", kind: "fortress", ground: "stone", x: 0, z: 150, rx: 32, rz: 26, rot: 0, flag: { u: 0, v: 0, r: 16, letter: "A" }, fort: "pole", build: buildDouaumont }),
  S({ id: "b", name: "Pháo đài Vaux", kind: "fortress", ground: "stone", x: 15, z: -150, rx: 24, rz: 20, rot: 0.1, flag: { u: 0, v: 0, r: 15, letter: "B" }, fort: "pole", build: buildVaux }),
  S({ id: "c", name: "Làng Fleury đổ nát", kind: "city", ground: "dirt", x: 0, z: 0, rx: 28, rz: 24, rot: 0, flag: { u: 0, v: 0, r: 16, letter: "C" }, fort: "pole", build: buildFleury }),
  S({ id: "d", name: "Đồi Mort-Homme", x: -170, z: 120, rx: 20, rz: 18, rot: 0.2, flag: { u: 0, v: 0, r: 14, letter: "D" }, build: buildHillPost }),
  S({ id: "e", name: "Đồi 304", x: -160, z: -130, rx: 20, rz: 18, rot: -0.2, flag: { u: 0, v: 0, r: 14, letter: "E" }, build: buildHillPost }),
  S({ id: "f", name: "Rừng Caures", x: 170, z: 125, rx: 20, rz: 18, rot: 0.3, flag: { u: 0, v: 0, r: 14, letter: "F" }, build: buildHillPost }),
  S({ id: "g", name: "Ụ Thiaumont", x: 165, z: -125, rx: 20, rz: 18, rot: -0.3, flag: { u: 0, v: 0, r: 14, letter: "G" }, build: buildHillPost }),
];

/** Tuyến hào chạy bắc nam ở hoành độ x (răng cưa), chừa khoảng trống ở các khu và sông. */
function frontLine(x: number, amp: number): Pt[][] {
  const out: Pt[][] = [];
  let cur: Pt[] = [];
  for (let k = 0, z = -300; z <= 300; k++, z += 8) {
    const px = x + (k % 2 ? amp : -amp) + 3 * Math.sin(z * 0.02);
    const blocked =
      SITES.some((s) => Math.abs(s.x - x) < s.rx + 8 && Math.abs(s.z - z) < s.rz + 8) ||
      polyDist(RIVER, px, z) < RIVER_BANK + 4;
    if (blocked) {
      if (cur.length > 2) out.push(cur);
      cur = [];
      continue;
    }
    cur.push([px, z]);
  }
  if (cur.length > 2) out.push(cur);
  return out;
}

export const TRENCHES: Trench[] = [
  // Tiền tuyến, hào yểm trợ của hai phe.
  ...frontLine(-115, 3).map((pts) => ({ pts })),
  ...frontLine(-200, 2.5).map((pts) => ({ pts, depth: 1.6 })),
  ...frontLine(115, 3).map((pts) => ({ pts })),
  ...frontLine(200, 2.5).map((pts) => ({ pts, depth: 1.6 })),
  // Hào giao thông nối tiền tuyến với hào yểm trợ và căn cứ (bỏ tuyến z = 100 vì sát bờ sông Meuse).
  ...[-90, -30, 40, 170].flatMap((z) => [{ pts: zigzag([-197, z], [-118, z + 6], 2, 7) }, { pts: zigzag([197, z], [118, z - 6], 2, 7) }]),
  // Hào giao thông căn cứ bắt đầu ngoài bãi đậu xe tăng (x 211–229 cùng phía): hào chạy dưới tấm nhựa đường làm nó lơ lửng cao 1,46 m.
  { pts: zigzag([-207, 8], [-203, 6], 2, 6) },
  { pts: zigzag([207, -8], [203, -6], 2, 6) },
];
const TF = new TrenchField(TRENCHES);

/** Hào sâu bao quanh pháo đài Douaumont (khoét địa hình). */
const MOAT = { x: 0, z: 150, rx: 40, rz: 33, w: 4, depth: 3 } as const;
function moatCut(x: number, z: number): number {
  const dx = Math.max(0, Math.abs(x - MOAT.x) - MOAT.rx);
  const dz = Math.max(0, Math.abs(z - MOAT.z) - MOAT.rz);
  const inner = Math.max(Math.abs(x - MOAT.x) - MOAT.rx, Math.abs(z - MOAT.z) - MOAT.rz);
  const d = dx || dz ? Math.hypot(dx, dz) : -Math.min(MOAT.rx - Math.abs(x - MOAT.x), MOAT.rz - Math.abs(z - MOAT.z));
  if (inner < -MOAT.w * 2 || d > MOAT.w) return 0;
  // Lòng hào từ −w..w quanh viền hình chữ nhật, chừa cầu đất phía nam (cổng).
  if (Math.abs(x - MOAT.x) < 4 && z < MOAT.z) return 0;
  return MOAT.depth * (1 - smooth(MOAT.w * 0.4, MOAT.w, Math.abs(d)));
}

/** Vùng đất không người chi chít hố bom (dày nhất giữa hai tiền tuyến, né lòng và bờ sông). */
const CRATERS = new CraterField([
  ...scatterCraters(makeRand(1916), 380, -105, -300, 105, 300, 1.4, 5, (x, z) => polyDist(RIVER, x, z) < RIVER_BANK + 4 || SITES.some((s) => Math.abs(s.x - x) < s.rx + 4 && Math.abs(s.z - z) < s.rz + 4)),
  ...scatterCraters(makeRand(1917), 160, -240, -300, 240, 300, 1.2, 3.5, (x, z) => polyDist(RIVER, x, z) < RIVER_BANK + 4 || TF.cut(x, z) > 0 || SITES.some((s) => Math.abs(s.x - x) < s.rx + 6 && Math.abs(s.z - z) < s.rz + 6) || Math.abs(x) > 228),
]);

function ground(x: number, z: number): number {
  let h = flattenSites(SITES, x, z, raw(x, z), 16) - moatCut(x, z);
  // Hai đầu cầu gỗ: san nhẹ mặt đường dẫn ngang mặt cầu để xe chạy lên êm.
  const bx = Math.abs(x - BRIDGE_X);
  const bz = Math.abs(z - BRIDGE_Z);
  if (bx < 16 && bz < 30) h = lerp(h, BRIDGE_TOP, (1 - smooth(5, 16, bx)) * (1 - smooth(18, 30, bz)));
  // Sông Meuse: khoét lòng sâu cho thuyền chạy, hai khúc cạn lội qua, bờ thoải.
  if (z > 30 && z < 120) {
    const d = polyDist(RIVER, x, z);
    if (d < RIVER_BANK) {
      const floor = riverFloor(x);
      h = Math.min(h, floor + (h - floor) * smooth(RIVER_BED, RIVER_BANK, d));
    }
  }
  return h;
}

function height(x: number, z: number): number {
  return ground(x, z) - TF.cut(x, z) + CRATERS.offset(x, z);
}

// ---------------------------------------------------------------------------- công trình

/**
 * Pháo đài Douaumont: tường bê tông dày bao quanh (đa giác), bốn ụ góc, tháp pháo 155 ly thò lên nóc, doanh trại
 * hai tầng bên trong, hành lang ngầm (cửa xuống), cổng phía nam qua cầu đất bắc qua hào.
 */
function buildDouaumont(b: Builder) {
  const W = 28;
  const D = 22;
  const wall = "#8f8c80";
  const ring: Pt[] = [
    [-W, -D + 6],
    [-W + 6, -D],
    [W - 6, -D],
    [W, -D + 6],
    [W, D - 6],
    [W - 6, D],
    [-W + 6, D],
    [-W, D - 6],
  ];
  // Rampart dựng theo toạ độ khu (b là bộ dựng của khu nên toạ độ là toạ độ riêng).
  rampart(b, ring, 0, 3.2, 1.6, "concrete", wall, [1]);
  for (const [u, v] of [
    [-W, -D],
    [W, -D],
    [W, D],
    [-W, D],
  ] as const)
    bastionTower(b, u * 0.92, 0, v * 0.92, 3.2, 3.8, "concrete", "#86837a");
  // Doanh trại bên trong (bê tông, hai tầng, mái phủ đất).
  tower(b, 0, 8, Math.PI, { floors: 2, w: 24, d: 9, mat: "concrete", tint: "#9c998d", tier: 2 });
  // Tháp pháo thép (vòm thấp) và đài quan sát trên nóc doanh trại.
  // Đáy sát mặt mái (mặt mái cao 6,45 m trên nền khu): trước đây cao hơn 0,35 m nên lơ lửng.
  b.add(-8, 7.0, 8, 3.6, 1.2, 3.6, "metal", { tint: "#4b4e48" });
  b.add(-8, 7.2, 10.2, 0.4, 0.4, 3, "metal", { tint: "#393b36" });
  b.add(8, 6.9, 8, 2.4, 1, 2.4, "metal", { tint: "#4b4e48" });
  // Lô cốt góc nhìn ra hào.
  pillbox(b, -16, 0, -12, Math.PI, false, wall);
  pillbox(b, 16, 0, -12, Math.PI, false, wall);
  heavyLoot(b, 0, 0.05, -6);
  ammoCrates(b, 12, -4, 0);
}

/** Pháo đài Vaux: nhỏ hơn, tường đá bê tông, một tháp pháo, hầm trú ẩn, lối vào qua hào. */
function buildVaux(b: Builder) {
  const W = 20;
  const D = 15;
  const ring: Pt[] = [
    [-W, -D],
    [W, -D],
    [W, D],
    [-W, D],
  ];
  rampart(b, ring, 0, 3, 1.4, "stone", "#8a8476", [0, 2]);
  tower(b, 0, 4, 0, { floors: 2, w: 16, d: 8, mat: "stone", tint: "#958e7f", tier: 2 });
  b.add(6, 7, 4, 3, 1.1, 3, "metal", { tint: "#4b4e48" });
  for (const [u, v] of [
    [-W, -D],
    [W, D],
  ] as const)
    bastionTower(b, u, 0, v, 2.8, 3.6, "stone", "#827c6e");
  heavyLoot(b, 0, 0.05, -8);
}

/** Làng Fleury đổ nát: nhà đá sập gần hết, nhà thờ còn trơ tháp, đống gạch vụn, hầm rượu. */
function buildFleury(b: Builder) {
  for (const [u, v, rot] of [
    [-18, -14, 0],
    [-2, -16, 0],
    [16, -14, 0],
    [-18, 14, Math.PI],
    [2, 15, Math.PI],
    [18, 12, Math.PI],
  ] as const)
    ruin(b, () => tower(b, u, v, rot, { floors: 2, w: 9, d: 8, mat: "stone", tint: "#a59a86", tier: 1 }), 0.35);
  ruin(b, () => tower(b, -6, 0, 0, { floors: 3, w: 5, d: 5, mat: "stone", tint: "#b3a893", tier: 2 }), 0.6);
  for (let k = 0; k < 8; k++) b.add(-22 + k * 6, 0.45, -3 + (k % 3) * 3, 2.6, 0.9, 0.9, "sandbag");
  heavyLoot(b, 10, 0.05, 2);
}

/** Đồi: hầm trú ẩn gỗ, ổ súng máy bê tông, đài quan sát pháo binh, dây thép gai. */
function buildHillPost(b: Builder) {
  pillbox(b, 10, 0, 8, b.site.x < 0 ? Math.PI / 2 : -Math.PI / 2, false, "#8c887b");
  const add = b.local(-10, -8, 0);
  add(0, 0.9, 2.4, 7, 1.8, 0.4, "wood", { tint: "#5d4a34" });
  add(-3.4, 0.9, 0, 0.4, 1.8, 4.8, "wood", { tint: "#5d4a34" });
  add(3.4, 0.9, 0, 0.4, 1.8, 4.8, "wood", { tint: "#5d4a34" });
  add(0, 2, 0, 7.6, 0.4, 5.4, "wood", { tint: "#6a5238" });
  add(0, 2.5, 0, 7.2, 0.6, 5, "sandbag");
  b.lootAt(-10, 0.05, -8, 2);
  woodTower(b, -14, 10, 5.5, 2);
}

// ---------------------------------------------------------------------------- dây thép gai, hào

function extra(b: Builder) {
  // Kè hào: tiền tuyến kè bao cát mặt trước, hào yểm trợ, hào giao thông kè ván gỗ.
  for (const t of TRENCHES) lineTrench(b, t, height, { mat: t.depth ? "wood" : "sandbag", sides: t.depth ? [1, -1] : [1] });
  // Hai dải dây thép gai trước mỗi tiền tuyến (chừa lối đi và né sông Meuse).
  for (const x of [-98, -88, 98, 88]) {
    for (let z = -290; z < 290; z += 30) {
      if (SITES.some((s) => Math.abs(s.x - x) < s.rx + 10 && Math.abs(s.z - z) < s.rz + 10)) continue;
      if ([0, 0.5, 1].some((t) => polyDist(RIVER, x + 2 * t, z + 24 * t) < RIVER_BANK + 2)) continue;
      if (((z + 300) / 30) % 4 === (x < 0 ? 1 : 3)) continue;
      wireLine(b, [x, z], [x + 2, z + 24], height);
    }
  }
  // Cầu gỗ dã chiến bị pháo làm hư qua sông Meuse (mặt cầu cho xe qua, mố cầu cắm sâu xuống đáy sông).
  const top = BRIDGE_TOP;
  b.add(BRIDGE_X, top - 0.3, BRIDGE_Z, 6.8, 0.6, 38, "wood", { tint: "#5c4934" });
  markDeck(b);
  const abBot = -3.2;
  const abTop = top - 0.2;
  for (const side of [-1, 1]) b.add(BRIDGE_X, (abBot + abTop) / 2, BRIDGE_Z + side * 16.5, 6.4, abTop - abBot, 3, "wood", { tint: "#4a3826", part: "base" });
  for (const side of [-1, 1]) {
    for (let k = -3; k <= 3; k++) {
      if (side === 1 && k === 0) continue; // Nhịp lan can bị pháo bắn gãy để lộ dấu tích chiến tranh.
      const h = side === -1 && k === 1 ? 0.65 : 1.05;
      b.add(BRIDGE_X + side * 3.15, top + h / 2 - 0.05, BRIDGE_Z + k * 5.5, 0.28, h, 0.28, "wood", { tint: "#4a3826" });
    }
    b.add(BRIDGE_X + side * 3.15, top + 0.72, BRIDGE_Z - 11, 0.22, 0.22, 11.4, "wood", { tint: "#54402c" });
    if (side === -1) b.add(BRIDGE_X + side * 3.15, top + 0.72, BRIDGE_Z + 8.25, 0.22, 0.22, 16.8, "wood", { tint: "#54402c" });
    else b.add(BRIDGE_X + side * 3.15, top + 0.72, BRIDGE_Z + 11, 0.22, 0.22, 11.4, "wood", { tint: "#54402c" });
  }
}

/** Tung độ tim sông ở hoành độ x. */
export function riverZ(x: number): number {
  if (x <= RIVER[0]![0]) return RIVER[0]![1];
  for (let i = 1; i < RIVER.length; i++) {
    const [x1, z1] = RIVER[i]!;
    if (x <= x1) {
      const [x0, z0] = RIVER[i - 1]!;
      return z0 + ((z1 - z0) * (x - x0)) / (x1 - x0);
    }
  }
  return RIVER[RIVER.length - 1]![1];
}

/** Bến thuyền mỗi phe ở bờ sông phía căn cứ, xa cầu và khúc cạn ≥ 25 m. */
const HARBORS: readonly { x: number; z: number }[] = [-235, 235].map((x) => ({ x, z: riverZ(x) - (RIVER_BED + 6) }));

/** Khoảng cách hai đầu chỗ qua sông tới tim sông (ra hẳn khỏi mép bờ dốc). */
const CROSS_REACH = RIVER_BANK + 6;
/** Các chỗ qua sông (cầu gỗ, hai khúc cạn) theo hoành độ x. */
const CROSSINGS: readonly number[] = [BRIDGE_X, ...FORDS.map((f) => f.x)];

/** Bên nào của sông: −1 phía nam, 1 phía bắc, 0 đang ở lòng/bờ sông. */
function riverSide(x: number, z: number): number {
  const d = z - riverZ(x);
  return Math.abs(d) < RIVER_BANK ? 0 : Math.sign(d);
}

/**
 * Máy không tự bơi qua sông sâu: khác bờ thì vòng qua cầu hay khúc cạn gần nhất rồi mới sang bờ bên kia.
 */
export function verdunRoute(x: number, z: number, tx: number, tz: number): { x: number; z: number } {
  const to = riverSide(tx, tz);
  const from = riverSide(x, z);
  if (to === 0 || from === to) return { x: tx, z: tz };
  const end = (cx: number, side: number) => ({ x: cx, z: riverZ(cx) + side * CROSS_REACH });
  if (from === 0) {
    let best = CROSSINGS[0]!;
    for (const cx of CROSSINGS) if (Math.abs(cx - x) < Math.abs(best - x)) best = cx;
    return Math.abs(best - x) < 14 ? end(best, to) : { x, z: riverZ(x) + to * CROSS_REACH };
  }
  let best = CROSSINGS[0]!;
  let bestD = Infinity;
  for (const cx of CROSSINGS) {
    const a = end(cx, from);
    const c = end(cx, to);
    const d = Math.hypot(a.x - x, a.z - z) + Math.hypot(tx - c.x, tz - c.z);
    if (d < bestD) {
      bestD = d;
      best = cx;
    }
  }
  const entry = end(best, from);
  // Khúc cạn: đường tìm lệch khỏi trục qua sông tới ~17 m, cửa sổ hẹp làm máy đổi đích qua lại (như warDienBien).
  const window = best === BRIDGE_X ? 8 : 22;
  const onWay = Math.abs(x - best) < window && Math.abs(z - riverZ(best)) < CROSS_REACH + 1;
  return onWay || Math.hypot(entry.x - x, entry.z - z) < 8 ? end(best, to) : entry;
}

function trees(rand: () => number, world: World) {
  // Rừng cháy: thân cao trơ trụi, tán nhỏ lơ thơ; còn rừng sau hai tuyến hào (tránh lòng và bờ sông).
  const ok = (x: number, z: number) => polyDist(RIVER, x, z) > RIVER_BANK + 3 && !TF.inside(x, z) && Math.abs(x) < HALF - 6 && Math.abs(z) < HALF - 6;
  const burnt = groveTrees(rand, world, { n: 220, groves: 40, spread: 44, x0: -200, z0: -300, x1: 200, z1: 300, kind: "broadleaf", height: [5, 9], lean: [0.3, 0.55], gap: 5, ok });
  const woods = groveTrees(rand, world, { n: 420, groves: 26, spread: 60, x0: -320, z0: -320, x1: 320, z1: 320, kind: "broadleaf", height: [7, 11], lean: [0.85, 1.2], gap: 4.5, ok: (x, z) => ok(x, z) && Math.abs(x) > 205, idFrom: burnt.length });
  return [...burnt, ...woods];
}

export const VERDUN: WarMapDef = {
  id: "verdun",
  half: HALF,
  extent: 300,
  biome: "mud",
  layoutSeed: 19160221,
  sites: SITES,
  height,
  inland: (x, z) => (polyDist(RIVER, x, z) < RIVER_BED ? -1 : 200),
  ground: (x, z) => (TF.inside(x, z) || moatCut(x, z) > 1 ? "dirt" : undefined),
  extra,
  trees,
  grass: (rand, world) => grassPatches(rand, world, 40, -300, -300, 300, 300, (x, z) => Math.abs(x) > 210 && !TF.inside(x, z) && polyDist(RIVER, x, z) > RIVER_BANK),
  region: (x, z) => {
    if (HARBORS.some((h) => Math.hypot(x - h.x, z - h.z) < 12)) return "Bến thuyền";
    if (polyDist(RIVER, x, z) < RIVER_BANK) return "Sông Meuse";
    if (TF.inside(x, z)) return "Chiến hào";
    if (moatCut(x, z) > 1) return "Hào pháo đài";
    if (Math.abs(x) < 100) return "Vùng đất không người";
    if (polyDist([[x < 0 ? -200 : 200, -300], [x < 0 ? -200 : 200, 300]], x, z) < 30) return "Tuyến yểm trợ";
    return x < 0 ? "Trận địa phía Tây" : "Trận địa phía Đông";
  },
  harbors: HARBORS,
  route: (x, z, tx, tz) => verdunRoute(x, z, tx, tz),
  emplacements: [
    { kind: "mortar", x: -210, z: 60, rotY: Math.PI / 2 },
    { kind: "mortar", x: -210, z: -70, rotY: Math.PI / 2 },
    { kind: "mortar", x: 210, z: 60, rotY: -Math.PI / 2 },
    { kind: "mortar", x: 210, z: -70, rotY: -Math.PI / 2 },
    { kind: "mortar", x: 0, z: 168, rotY: Math.PI },
    { kind: "hmg_nest", x: -122, z: 30, rotY: Math.PI / 2 },
    { kind: "hmg_nest", x: -122, z: -60, rotY: Math.PI / 2 },
    { kind: "hmg_nest", x: 122, z: -30, rotY: -Math.PI / 2 },
    { kind: "hmg_nest", x: 122, z: 60, rotY: -Math.PI / 2 },
  ],
};
