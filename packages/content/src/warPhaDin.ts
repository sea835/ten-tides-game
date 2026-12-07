import type { Builder } from "./battle.ts";
import { toWorld, tower } from "./battle.ts";
import { footLow } from "./warFit.ts";
import type { World } from "./worldgen.ts";
import {
  TrenchField,
  alongRot,
  ammoCrates,
  buildHq,
  flattenSites,
  grassPatches,
  groveTrees,
  heavyLoot,
  lerp,
  lineTrench,
  siteOn,
  smooth,
  wireLine,
  woodTower,
  zigzag,
  type Pt,
  type Trench,
  type WarMapDef,
} from "./warKit.ts";

// Sống núi Pha Đin (Tây Bắc, hư cấu 1954): thung lũng hẹp giữa hai sống núi đá vôi cao ~24 m chạy bắc nam ở |x| ≈ 140,
// cắt ngang bởi đèo hẹp ở z ≈ 0 (đường xe). Mỗi phe giữ một sống núi, căn cứ khuất sau lưng núi. Đáy thung lũng có
// gò A (nhà thờ tháp chuông), gò B (trạm phát sóng), bản nhà sàn C bên suối, khe cạn, tường đá bậc ruộng, dây thép gai;
// trên đỉnh có bốn mỏm đá D–G (hào vòng) và tám tổ bắn tỉa (tháp gỗ ở vai đèo, tổ đá ở sườn xa). Bản đồ cho xạ thủ:
// nhìn xa 300–400 m, nhưng giữa thung lũng vẫn có vật che (tường, hào, khe, cỏ cao) cho bộ binh.

const HALF = 336;
/** Sống núi: tim ở |x| = 140, đỉnh phẳng rộng ±16 m, chân cách tim 88 m (dốc ≤ 0,5), cao 24 m. */
const RIDGE = { x: 140, h: 24, crest: 16, foot: 88 } as const;

const HILLS = [
  // Gò A, B của thung lũng.
  { x: 0, z: 130, r: 58, h: 8 },
  { x: 0, z: -130, r: 58, h: 8 },
  // Mỏm đá vôi dưới các cứ điểm D–G và tổ đá (leo được, h ≤ 6).
  { x: -140, z: 110, r: 30, h: 5 },
  { x: -140, z: -110, r: 30, h: 5 },
  { x: 140, z: 110, r: 30, h: 5 },
  { x: 140, z: -110, r: 30, h: 5 },
  { x: -140, z: 178, r: 14, h: 3 },
  { x: -140, z: -178, r: 14, h: 3 },
  { x: 140, z: 178, r: 14, h: 3 },
  { x: 140, z: -178, r: 14, h: 3 },
];

/** Sống núi hai bên, đứt ở đèo z ≈ 0 (đáy đèo phẳng rộng ±6 m, vách dựng lên dần tới |z| = 36). */
function ridge(x: number, z: number): number {
  const d = Math.abs(Math.abs(x) - RIDGE.x);
  return RIDGE.h * (1 - smooth(RIDGE.crest, RIDGE.foot, d)) * smooth(6, 36, Math.abs(z));
}

function raw(x: number, z: number): number {
  let h = 3 + 0.45 * Math.sin(x * 0.021 + 0.3) * Math.cos(z * 0.017 + 0.8) + 0.3 * Math.sin((x + z) * 0.045);
  h += ridge(x, z);
  for (const hl of HILLS) {
    const d = Math.hypot(x - hl.x, z - hl.z);
    if (d < hl.r) h += hl.h * smooth(hl.r, hl.r * 0.2, d);
  }
  // Mép bản đồ cao dần (khỏi lộ chân trời phẳng).
  h += 10 * smooth(HALF - 50, HALF - 5, Math.max(Math.abs(x), Math.abs(z)));
  return h;
}

const S = (o: Parameters<typeof siteOn>[1]) => siteOn(raw, o);
const FACE_E = Math.PI; // khu của phe Đỏ (x > 0): trục +u quay về phía tâm bản đồ

const SITES = [
  S({ id: "hqb", name: "Căn cứ Xanh", kind: "armory", ground: "concrete", x: -262, z: 0, rx: 30, rz: 26, rot: 0, build: buildHq }),
  S({ id: "hqr", name: "Căn cứ Đỏ", kind: "armory", ground: "concrete", x: 262, z: 0, rx: 30, rz: 26, rot: FACE_E, build: buildHq }),
  S({ id: "a", name: "Gò Nhà Thờ", kind: "village", ground: "stone", x: 0, z: 130, rx: 20, rz: 18, rot: 0, flag: { u: 0, v: -9, r: 14, letter: "A" }, fort: "pole", build: buildChurch, supplies: [[14, -12]] }),
  S({ id: "b", name: "Trạm Phát Sóng", kind: "armory", ground: "concrete", x: 0, z: -130, rx: 20, rz: 18, rot: 0, flag: { u: 0, v: 9, r: 14, letter: "B" }, fort: "pole", build: buildRadio, supplies: [[14, 12]] }),
  S({ id: "c", name: "Bản Nước Lũng", ground: "dirt", x: 0, z: 0, rx: 28, rz: 24, rot: 0, flag: { u: 0, v: 0, r: 16, letter: "C" }, fort: "pole", build: buildVillage, supplies: [[-16, -2], [-16, 12]] }),
  S({ id: "d", name: "Mỏm Đá Tây Bắc", ground: "stone", x: -140, z: 110, rx: 16, rz: 16, rot: 0, flag: { u: 0, v: 0, r: 14, letter: "D" }, build: buildRockPost, supplies: [[-6, 8]] }),
  S({ id: "e", name: "Mỏm Đá Tây Nam", ground: "stone", x: -140, z: -110, rx: 16, rz: 16, rot: 0, flag: { u: 0, v: 0, r: 14, letter: "E" }, build: buildRockPost, supplies: [[-6, 8]] }),
  S({ id: "f", name: "Mỏm Đá Đông Bắc", ground: "stone", x: 140, z: 110, rx: 16, rz: 16, rot: FACE_E, flag: { u: 0, v: 0, r: 14, letter: "F" }, build: buildRockPost, supplies: [[-6, 8]] }),
  S({ id: "g", name: "Mỏm Đá Đông Nam", ground: "stone", x: 140, z: -110, rx: 16, rz: 16, rot: FACE_E, flag: { u: 0, v: 0, r: 14, letter: "G" }, build: buildRockPost, supplies: [[-6, 8]] }),
  // Tám tổ bắn tỉa (không cờ): tháp gỗ cao 9 m ở vai đèo (cầu thang gỗ chạy dọc sống núi), tổ đá ở sườn xa.
  // Tháp canh: rx 15 để nền san phẳng phủ cả dốc gỗ dài 13,5 m (chân dốc cách tâm tháp ~15,5 m dọc sống núi), không thì chân dốc lơ lửng.
  S({ id: "w1", name: "Tháp Vai Đèo Tây 1", x: -140, z: 48, rx: 15, rz: 7, rot: Math.PI / 2, build: buildLookout, supplies: [[0, 5]] }),
  S({ id: "w2", name: "Tháp Vai Đèo Tây 2", x: -140, z: -48, rx: 15, rz: 7, rot: -Math.PI / 2, build: buildLookout, supplies: [[0, 5]] }),
  S({ id: "e1", name: "Tháp Vai Đèo Đông 1", x: 140, z: 48, rx: 15, rz: 7, rot: Math.PI / 2, build: buildLookout, supplies: [[0, 5]] }),
  S({ id: "e2", name: "Tháp Vai Đèo Đông 2", x: 140, z: -48, rx: 15, rz: 7, rot: -Math.PI / 2, build: buildLookout, supplies: [[0, 5]] }),
  S({ id: "w3", name: "Tổ Đá Tây Bắc", ground: "stone", x: -140, z: 178, rx: 7, rz: 7, rot: 0, build: buildRockNest }),
  S({ id: "w4", name: "Tổ Đá Tây Nam", ground: "stone", x: -140, z: -178, rx: 7, rz: 7, rot: 0, build: buildRockNest }),
  S({ id: "e3", name: "Tổ Đá Đông Bắc", ground: "stone", x: 140, z: 178, rx: 7, rz: 7, rot: FACE_E, build: buildRockNest }),
  S({ id: "e4", name: "Tổ Đá Đông Nam", ground: "stone", x: 140, z: -178, rx: 7, rz: 7, rot: FACE_E, build: buildRockNest }),
];

// ---------------------------------------------------------------------------- suối, khe cạn

/** Suối Nậm Lũng: uốn quanh x ≈ 14, chảy qua bản C, tắt dần ở |z| ≈ 90 (trước gò A, B); lòng sâu 3,6 m bờ thoải (lội được). */
const creekX = (z: number) => 14 + 10 * Math.sin(z / 45);
const CREEK = { bed: 4, bank: 15, floor: -0.6 } as const;
/** Khoảng cách xấp xỉ (theo mặt bằng) tới tim suối. */
function creekDist(x: number, z: number): number {
  const s = (creekX(z + 1) - creekX(z - 1)) / 2;
  return Math.abs(x - creekX(z)) / Math.hypot(1, s);
}

/** Khe cạn sâu 2,6 m thành thoải (dốc ≤ 0,5), hai khe chéo mỗi bên chĩa về bản C. */
const GULLY = { bed: 1.5, bank: 10.5, depth: 2.6 } as const;
const GULLIES: readonly (readonly Pt[])[] = [
  [[-52, 66], [-44, 48], [-36, 26]],
  [[-52, -66], [-44, -48], [-36, -26]],
  [[52, 66], [44, 48], [36, 26]],
  [[52, -66], [44, -48], [36, -26]],
];

function segDist(x: number, z: number, a: Pt, b: Pt): number {
  const dx = b[0] - a[0];
  const dz = b[1] - a[1];
  const t = Math.max(0, Math.min(1, ((x - a[0]) * dx + (z - a[1]) * dz) / (dx * dx + dz * dz)));
  return Math.hypot(x - a[0] - dx * t, z - a[1] - dz * t);
}

function gullyCut(x: number, z: number): number {
  if (Math.abs(x) < 30 || Math.abs(x) > 90 || Math.abs(z) < 16 || Math.abs(z) > 78) return 0;
  let d = Infinity;
  for (const g of GULLIES) for (let i = 1; i < g.length; i++) d = Math.min(d, segDist(x, z, g[i - 1]!, g[i]!));
  return GULLY.depth * (1 - smooth(GULLY.bed, GULLY.bank, d));
}

// ---------------------------------------------------------------------------- hào

/** Chia đường gấp khúc thành các đoạn liên tiếp thoả `ok` (bỏ đoạn quá ngắn). */
function splitBy(pts: readonly Pt[], ok: (p: Pt) => boolean): Pt[][] {
  const out: Pt[][] = [];
  let cur: Pt[] = [];
  for (const p of pts) {
    if (ok(p)) cur.push(p);
    else {
      if (cur.length > 2) out.push(cur);
      cur = [];
    }
  }
  if (cur.length > 2) out.push(cur);
  return out;
}

/** Cung tròn răng cưa tâm (cx, cz), bán kính r, từ góc a0 tới a1. */
function arc(cx: number, cz: number, r: number, a0: number, a1: number, zig: number): Pt[] {
  const n = Math.max(3, Math.round(((a1 - a0) * r) / 7));
  const pts: Pt[] = [];
  for (let k = 0; k <= n; k++) {
    const a = a0 + ((a1 - a0) * k) / n;
    const rr = r + (k % 2 ? zig : -zig);
    pts.push([cx + Math.cos(a) * rr, cz + Math.sin(a) * rr]);
  }
  return pts;
}

/** Điểm (x, z) ở gần cứ điểm / khu `s` hơn `m` mét (quanh hình chữ nhật của khu). */
const nearSite = (id: string, x: number, z: number, m: number) => {
  const s = SITES.find((q) => q.id === id)!;
  return Math.abs(x - s.x) < s.rx + m && Math.abs(z - s.z) < s.rz + m;
};

const TRENCHES: Trench[] = [];
// Hai dải hào chữ chi ở |x| 100 và 118 trên sườn núi, mỗi dải đứt khúc (khe hở 12 m), chừa đèo (|z| < 40) và khe cạn.
for (const sx of [-1, 1])
  for (const ax of [100, 118])
    for (let z0 = -300; z0 < 300; z0 += 64) {
      const z1 = z0 + 52;
      if (Math.min(Math.abs(z0), Math.abs(z1)) < 40 && z0 * z1 <= 0) continue;
      if (Math.abs(z0 + 26) < 40) continue;
      TRENCHES.push({ pts: zigzag([sx * ax, z0], [sx * ax, z1], 2.2, 7) });
    }
// Hào bao cát quanh bản C (bốn cung, chừa lối ở bốn hướng, bỏ phần ra bờ suối).
for (let k = 0; k < 4; k++)
  for (const pts of splitBy(arc(0, 0, 36, (k * Math.PI) / 2 + 0.2, ((k + 1) * Math.PI) / 2 - 0.2, 1.8), (p) => creekDist(p[0], p[1]) > 20)) TRENCHES.push({ pts });
// Hào vòng quanh bốn mỏm đá D–G (hai cung, chừa lối về phía tâm và phía lưng núi).
for (const s of SITES.filter((q) => /^[defg]$/.test(q.id))) for (const a0 of [0.35, Math.PI + 0.35]) TRENCHES.push({ pts: arc(s.x, s.z, 24, a0, a0 + Math.PI - 0.7, 1.6) });
const TF = new TrenchField(TRENCHES);

// ---------------------------------------------------------------------------- địa hình cuối

/** Độ cao trước khi khoét chiến hào (để đặt bao cát trên mép hào). */
function ground(x: number, z: number): number {
  let h = flattenSites(SITES, x, z, raw(x, z), 24);
  const d = creekDist(x, z);
  if (d < CREEK.bank) {
    // Lòng suối nâng dần về mặt đất ở hai đầu (suối bắt nguồn trước gò A, B).
    const floor = lerp(CREEK.floor, h, smooth(60, 90, Math.abs(z)));
    h = Math.min(h, floor + (h - floor) * smooth(CREEK.bed, CREEK.bank, d));
  }
  return h - gullyCut(x, z);
}

function height(x: number, z: number): number {
  return ground(x, z) - TF.cut(x, z);
}

// ---------------------------------------------------------------------------- công trình

/** Tường đá thấp (cao H, dày T ≥ 0,5 m) từ a tới c, đoạn dài `seg` rồi khe hở `gap` (bậc ruộng), bám theo mặt đất. */
export function stoneWall(b: Builder, a: Pt, c: Pt, ground: (x: number, z: number) => number, o: { seg?: number; gap?: number; phase?: number; H?: number; T?: number; tint?: string } = {}) {
  const len = Math.hypot(c[0] - a[0], c[1] - a[1]);
  const ux = (c[0] - a[0]) / len;
  const uz = (c[1] - a[1]) / len;
  const { seg = 17, gap = 3, H = 0.9, T = 0.7, tint = "#8d8878" } = o;
  const rot = alongRot(ux, uz);
  for (let t = o.phase ?? 0; t < len - 1.5; t += seg + gap) {
    const t1 = Math.min(len, t + seg);
    if (t1 - t < 1.5) continue;
    // Đoạn ≤ 2,5 m, chân chìm tới chỗ đất thấp nhất dưới đoạn; đỉnh vẫn cao H − 0,15 m trên đất ở giữa đoạn (đoạn 5 m trên dốc thì lơ lửng bên thấp).
    const pieces = Math.max(1, Math.ceil((t1 - t) / 2.5));
    const piece = (t1 - t) / pieces;
    for (let k = 0; k < pieces; k++) {
      const m = t + piece * (k + 0.5);
      const px = a[0] + ux * m;
      const pz = a[1] + uz * m;
      const g = ground(px, pz);
      const bottom = Math.min(g - 0.15, footLow(ground, px, pz, piece + 0.1, T, rot) - 0.1);
      const top = g + H - 0.15;
      b.add(px, (top + bottom) / 2, pz, piece + 0.1, top - bottom, T, "stone", { rot, tint });
    }
  }
}

/** Tổ bắn tỉa đá vôi: chữ U tảng đá thấp (dày ≥ 0,6 m) mở ra sau lưng, tảng chắn mặt trước, hòm đồ trong lòng. `face` là hướng bắn (góc trong khung khu). */
function rockNest(b: Builder, u: number, v: number, face = 0) {
  const add = b.local(u, v, face);
  add(1.9, 0.6, 0, 0.9, 1.2, 3.8, "stone", { tint: "#8a867a" });
  add(0.4, 0.5, 1.9, 3, 1, 0.8, "stone", { tint: "#7f7b6f" });
  add(0.4, 0.5, -1.9, 3, 1, 0.8, "stone", { tint: "#7f7b6f" });
  add(2.6 + b.rand() * 0.4, 0.4, 2.8 - b.rand() * 5.6, 1.4 + b.rand(), 0.8, 1.2 + b.rand(), "stone", { tint: "#948f82" });
  b.lootLocal(u, v, face, 0, 0.05, 0, 2);
}

/** Cột ăng-ten: bệ bê tông, bốn chân và thanh giằng (mảnh, không chắn đạn), dây néo. */
function radioMast(b: Builder, u: number, v: number, H: number) {
  const add = b.local(u, v, 0);
  add(0, 0.3, 0, 4.6, 0.6, 4.6, "concrete", { tint: "#9c998a" });
  for (const lu of [-1.1, 1.1]) for (const lv of [-1.1, 1.1]) add(lu, H / 2, lv, 0.5, H, 0.5, "metal", { tint: "#9a2f25", solid: false });
  for (let y = 3; y < H; y += 4) {
    add(0, y, -1.1, 2.7, 0.3, 0.3, "metal", { tint: "#d8d8d0", solid: false });
    add(0, y, 1.1, 2.7, 0.3, 0.3, "metal", { tint: "#d8d8d0", solid: false });
  }
  add(0, H + 0.9, 0, 0.5, 1.8, 0.5, "metal", { tint: "#d8d8d0", solid: false });
}

/** Nhà thờ tháp chuông: tháp bốn tầng (12,8 m), gian chính một tầng mái dốc, thánh giá trên nóc tháp. */
function buildChurch(b: Builder) {
  tower(b, -10, 0, 0, { floors: 4, w: 8, d: 8, mat: "stone", tint: "#b9b2a0" });
  tower(b, 2, 0, 0, { floors: 1, w: 16, d: 10, mat: "stone", tint: "#c4bda9", pitched: true });
  // Thánh giá đá trên nóc tháp chuông.
  b.add(-10, 12.85 + 1.4, 0, 0.5, 2.8, 0.5, "stone", { tint: "#d6d0c0" });
  b.add(-10, 12.85 + 2.2, 0, 1.8, 0.5, 0.5, "stone", { tint: "#d6d0c0" });
  b.lootAt(-12, 12.9, 2, 3);
  b.lootAt(-8, 6.45, -2, 2);
  // Sân nhà thờ: tường đá thấp có cổng, bao cát chắn bắn dọc thung lũng.
  for (const [u, v, rot] of [[-12, -14, 0], [10, -14, 0], [-17, 8, Math.PI / 2], [17, -4, Math.PI / 2]] as const) b.local(u, v, rot)(0, 0.45, 0, 4.4, 0.9, 0.9, "sandbag");
  heavyLoot(b, 12, 0.05, 11);
}

/** Trạm phát sóng: nhà hai tầng bê tông (mái có đồ cấp 3), cột ăng-ten cao 20 m, bao cát. */
function buildRadio(b: Builder) {
  tower(b, -7, -2, 0, { floors: 2, w: 10, d: 8, mat: "concrete", tint: "#a3a090" });
  b.lootAt(-5, 6.45, 0, 3);
  radioMast(b, 8, -2, 20);
  for (const [u, v, rot] of [[8, -9, 0], [-10, 10, 0], [16, 4, Math.PI / 2]] as const) b.local(u, v, rot)(0, 0.45, 0, 4.4, 0.9, 0.9, "sandbag");
  ammoCrates(b, 12, 12, 0);
}

/** Nhà sàn: sàn gỗ cao 1,4 m trên sáu cột, tường ván dày 0,5 m (cửa phía +v), mái dốc, dốc gỗ lên cửa. */
function stiltHouse(b: Builder, u: number, v: number, rot: number) {
  const add = b.local(u, v, rot);
  const W = 7;
  const D = 5;
  const F = 1.4;
  const tint = "#6a5238";
  for (const lu of [-W / 2 + 0.4, 0, W / 2 - 0.4]) for (const lv of [-D / 2 + 0.4, D / 2 - 0.4]) add(lu, F / 2, lv, 0.5, F, 0.5, "wood", { tint });
  add(0, F - 0.25, 0, W, 0.5, D, "wood", { tint: "#7a6040" });
  const wy = F + 1.2;
  add(0, wy, -D / 2 + 0.25, W, 2.4, 0.5, "wood", { tint });
  add(-W / 2 + 0.25, wy, 0, 0.5, 2.4, D - 1, "wood", { tint });
  add(W / 2 - 0.25, wy, 0, 0.5, 2.4, D - 1, "wood", { tint });
  // Mặt cửa: hai mảng tường, chừa cửa rộng 1,8 m ở giữa.
  for (const s of [-1, 1]) add(s * (W / 4 + 0.45), wy, D / 2 - 0.25, W / 2 - 0.9, 2.4, 0.5, "wood", { tint });
  add(0, wy + 0.9, D / 2 - 0.25, 1.8, 0.6, 0.5, "wood", { tint });
  // Mái dốc hai phía (nghiêng dương hạ đầu +v xuống).
  const rise = 1.5;
  const half = D / 2 + 0.5;
  const ang = Math.atan2(rise, half);
  const len = Math.hypot(rise, half);
  const ry = F + 2.4 + rise / 2;
  add(0, ry, -half / 2, W + 0.8, 0.5, len, "roof", { pitch: -ang, tint: "#5a4a38" });
  add(0, ry, half / 2, W + 0.8, 0.5, len, "roof", { pitch: ang, tint: "#5a4a38" });
  // Dốc gỗ lên cửa (nghiêng 32°, rộng 1,6 m, dày 0,5 m).
  const run = 2.2;
  const p = Math.atan2(F, run);
  add(0, F / 2 - 0.25 * Math.cos(p), D / 2 + run / 2, 1.6, 0.5, Math.hypot(F, run), "wood", { pitch: p, tint: "#7a6040" });
  b.lootAt(u + 0, F + 0.1, v + 0, 1);
}

/** Tháp nước: bốn chân thép, bồn chứa trên cao, mái chóp (không lên được). */
function waterTower(b: Builder, u: number, v: number) {
  const add = b.local(u, v, 0);
  // Chân cao 7,3 m chạm đáy sàn bồn (7,3 m); trước đây cao 7 m, hở 0,3 m.
  for (const lu of [-1.6, 1.6]) for (const lv of [-1.6, 1.6]) add(lu, 3.65, lv, 0.5, 7.3, 0.5, "metal", { tint: "#6d7a6e" });
  add(0, 7.5, 0, 4.4, 0.4, 4.4, "metal", { tint: "#5d695f" });
  add(0, 9, 0, 3.8, 2.6, 3.8, "metal", { tint: "#7d8b85" });
  add(0, 10.7, 0, 4.4, 0.8, 4.4, "roof", { tint: "#5a4a38" });
}

/** Bản Nước Lũng: nhà sàn bên bờ tây suối, tháp nước, tường đá, bao cát chắn lối ra bờ suối, hòm đạn. */
function buildVillage(b: Builder) {
  for (const [u, v, rot] of [[-22, -14, 0], [-22, 14, Math.PI], [-9, -16, 0], [-8, 16, Math.PI]] as const) stiltHouse(b, u, v, rot);
  waterTower(b, -12, 0);
  for (const [u, v, rot] of [[-3, -8, Math.PI / 2], [-3, 8, Math.PI / 2], [-16, 6, 0], [-16, -7, 0]] as const) b.local(u, v, rot)(0, 0.45, 0, 4.4, 0.9, 0.9, "sandbag");
  ammoCrates(b, -26, 0, Math.PI / 2);
  heavyLoot(b, -17, 0.05, 0);
  // Móng bệ cờ chìm 0,8 m (bờ suối hạ nền ở mép khu tới 0,4 m, bệ cờ của `flagPole` lơ lửng bên đó).
  b.add(0, -0.4, 0, 1.8, 0.8, 1.8, "concrete", { tint: "#a8a596" });
  // Vòng bao cát quanh cột cờ (như `stronghold` kiểu "ring": bán kính 8,8 m, chừa bốn lối) nhưng bỏ đoạn rơi xuống bờ suối Nậm Lũng
  // (lòng suối cách cột cờ 14 m, bờ dốc bắt đầu từ x ≈ −1: sáu khối bao cát lơ lửng 2–4 m trên mặt nước).
  const ring = 16 * 0.55;
  for (let k = 0; k < 16; k++) {
    if (k % 4 === 0) continue;
    const a = (k / 16) * Math.PI * 2;
    const au = Math.cos(a) * ring;
    const av = Math.sin(a) * ring;
    const w = toWorld(b.site, au, av);
    if (Math.abs(ground(w.x, w.z) - b.site.h) > 0.4) continue;
    const len = ((2 * Math.PI * ring) / 16) * 0.95;
    const piece = b.local(au, av, -a + Math.PI / 2);
    piece(0, 0.45, 0, len, 0.9, 0.9, "sandbag");
    piece(0, 1.15, 0, len * 0.9, 0.5, 0.8, "sandbag");
  }
}

/** Mỏm đá D–G: tảng đá lớn rải quanh, vòng bao cát và lô cốt do `stronghold` dựng; đồ hạng nặng trong hốc đá. */
function buildRockPost(b: Builder) {
  for (let k = 0; k < 7; k++) {
    const a = (k / 7) * Math.PI * 2 + b.rand() * 0.4;
    b.add(Math.cos(a) * 13, 0.7, Math.sin(a) * 13, 2.4 + b.rand() * 1.4, 1.4, 1.8 + b.rand(), "stone", { tint: "#86826f", rot: a });
  }
  heavyLoot(b, 5, 0.05, -6);
  ammoCrates(b, 8, 7, 0);
}

/** Tháp gỗ bắn tỉa vai đèo: cao 9 m (sàn có lan can), dốc gỗ chạy phía sau, đồ cấp 3 trên sàn. */
function buildLookout(b: Builder) {
  woodTower(b, 0, 0, 9, 3);
  b.add(2.8, 0.45, 2.4, 3, 0.9, 0.9, "sandbag");
  b.add(2.8, 0.45, -2.4, 3, 0.9, 0.9, "sandbag");
}

function buildRockNest(b: Builder) {
  rockNest(b, 0, 0, 0);
}

// ---------------------------------------------------------------------------- tường đá, dây thép gai, hòm đạn

const CREEK_AND_GULLY = (x: number, z: number) => creekDist(x, z) < 17 || gullyCut(x, z) > 0.1;

function extra(b: Builder) {
  // Kè hào: bao cát mặt trước (mặt sau chừa trống cho bộ binh trèo ra).
  for (const t of TRENCHES) lineTrench(b, t, height, { mat: "sandbag", sides: [1] });
  // Tường đá thấp theo bậc ruộng ở |x| 76 và 126 (mỗi 20 m một khe hở), tránh đèo, khe cạn, suối và các khu.
  for (const sx of [-1, 1])
    for (const ax of [76, 126]) {
      for (let z0 = -300; z0 < 300; z0 += 40) {
        if (Math.abs(z0 + 20) < 38) continue;
        if (SITES.some((s) => s.id !== "hqb" && s.id !== "hqr" && Math.abs(s.x - sx * ax) < s.rx + 8 && Math.abs(s.z - (z0 + 20)) < s.rz + 28)) continue;
        if (CREEK_AND_GULLY(sx * ax, z0 + 20) || CREEK_AND_GULLY(sx * ax, z0)) continue;
        stoneWall(b, [sx * ax, z0], [sx * ax + 1, z0 + 40], ground, { phase: ax === 76 ? 0 : 8 });
      }
    }
  // Dây thép gai ở |x| 88 (chừa lối ở mỗi làn thứ tư, bỏ đoạn gần đèo).
  for (const sx of [-1, 1])
    for (let z = -290; z < 290; z += 30) {
      if (Math.abs(z + 12) < 36 || ((z + 300) / 30) % 4 === (sx < 0 ? 1 : 3)) continue;
      if (CREEK_AND_GULLY(sx * 88, z) || CREEK_AND_GULLY(sx * 88, z + 24)) continue;
      wireLine(b, [sx * 88, z], [sx * 88 + 2, z + 24], height);
    }
  // Hòm đạn dã chiến ở chân núi (hai bên đèo), dựng trên mặt đất.
  for (const [x, z] of [[-84, 22], [-84, -22], [84, 22], [84, -22], [-84, 96], [-84, -96], [84, 96], [84, -96]] as const) {
    // Chồng hòm nằm trên sườn núi: đáy chìm tới chỗ đất thấp nhất dưới chồng (không lơ lửng bên thấp).
    const g = footLow(ground, x, z, 3.3, 1, 0);
    b.add(x - 0.85, g + 0.4, z, 1.6, 0.8, 1.0, "wood", { tint: "#4f5a32", prop: "crate_military" });
    b.add(x + 0.85, g + 0.4, z, 1.6, 0.8, 1.0, "wood", { tint: "#55603a", prop: "crate_military" });
    b.add(x, g + 1.2, z, 1.6, 0.8, 1.0, "wood", { tint: "#4a5530", prop: "crate_military" });
  }
}

// ---------------------------------------------------------------------------- cối, ổ súng máy

const EMPLACEMENTS: NonNullable<WarMapDef["emplacements"]> = [
  // Cối sau mỗi đỉnh: bốn khẩu trên lưng sống núi mỗi bên, hai khẩu sau gò A, B, hai khẩu ở bãi trước căn cứ.
  ...[-1, 1].flatMap((sx) =>
    [70, -70, 160, -160].map((z) => ({ kind: "mortar" as const, x: sx * 156, z, rotY: sx < 0 ? Math.PI / 2 : -Math.PI / 2 })),
  ),
  { kind: "mortar", x: 0, z: 168, rotY: Math.PI },
  { kind: "mortar", x: 0, z: -168, rotY: 0 },
  { kind: "mortar", x: -226, z: 60, rotY: Math.PI / 2 },
  { kind: "mortar", x: 226, z: -60, rotY: -Math.PI / 2 },
  // Ổ súng máy nặng trên đỉnh sống núi, nhìn xuống thung lũng.
  ...[-1, 1].flatMap((sx) =>
    [72, -72, 150, -150, 210, -210].map((z) => ({ kind: "hmg_nest" as const, x: sx * 136, z, rotY: sx < 0 ? Math.PI / 2 : -Math.PI / 2 })),
  ),
];

// ---------------------------------------------------------------------------- cây, cỏ

function trees(rand: () => number, world: World) {
  const away = (x: number, z: number) => EMPLACEMENTS.every((e) => Math.hypot(e.x - x, e.z - z) > 6);
  const base = (x: number, z: number) => !TF.inside(x, z) && Math.abs(x) < HALF - 6 && Math.abs(z) < HALF - 6 && height(x, z) > 1.2 && gullyCut(x, z) < 0.1 && away(x, z);
  // Rừng thông ở lưng núi (sườn ngoài và đồng sau núi), chừa đường xe và bãi xe tăng trước căn cứ.
  const back = groveTrees(rand, world, {
    n: 290, groves: 34, spread: 46, x0: -330, z0: -330, x1: 330, z1: 330, kind: "broadleaf", height: [8, 13], lean: [0.55, 0.85], gap: 5.5,
    ok: (x, z) => base(x, z) && Math.abs(x) > 164 && !(Math.abs(z) < 22 && Math.abs(x) < 250),
  });
  // Vài lùm cây thưa dưới chân núi và quanh gò (vật che mềm, không bít tầm nhìn).
  const foot = groveTrees(rand, world, {
    n: 70, groves: 12, spread: 26, x0: -100, z0: -300, x1: 100, z1: 300, kind: "broadleaf", height: [6, 10], lean: [0.6, 0.9], gap: 7, idFrom: back.length,
    ok: (x, z) => base(x, z) && Math.abs(x) > 40 && Math.abs(x) < 100 && Math.abs(z) > 30 && creekDist(x, z) > 18,
  });
  return [...back, ...foot];
}

export const PHADIN: WarMapDef = {
  id: "phadin",
  half: HALF,
  extent: 310,
  biome: "temperate",
  layoutSeed: 19540307,
  sites: SITES,
  height,
  inland: () => 200,
  ground: (x, z) => {
    if (TF.inside(x, z)) return "dirt";
    // Đường xe qua đèo (z ≈ 0), trừ lòng suối.
    if (Math.abs(z) < 4 && Math.abs(x) < 236 && creekDist(x, z) > CREEK.bank - 4) return "dirt";
    return undefined;
  },
  extra,
  trees,
  grass: (rand, world) => grassPatches(rand, world, 40, -85, -300, 85, 300, (x, z) => Math.abs(x) < 85 && height(x, z) > 1.2 && gullyCut(x, z) < 0.1 && creekDist(x, z) > 8),
  region: (x, z) => {
    if (TF.inside(x, z)) return "Chiến hào";
    if (height(x, z) < 0.2 && creekDist(x, z) < CREEK.bed + 3) return "Suối Nậm Lũng";
    if (gullyCut(x, z) > 0.8) return "Khe cạn";
    if (Math.abs(z) < 12 && Math.abs(x) < 236) return "Đèo Pha Đin";
    const ax = Math.abs(x);
    if (ax < 70) return "Thung lũng";
    if (ax < 230) return x < 0 ? "Sống núi phía Tây" : "Sống núi phía Đông";
    return x < 0 ? "Lưng núi phía Tây" : "Lưng núi phía Đông";
  },
  emplacements: EMPLACEMENTS,
};

/** Hằng số bố cục, địa hình trước khi khoét hào (cho test). */
export const PHADIN_RIDGE = RIDGE;
export const phaDinGround = ground;
