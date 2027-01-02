import { AIRFIELD_BOMB_CART, AIRFIELD_COCKPIT_LADDER, AIRFIELD_CONTROL_TOWER, AIRFIELD_CRATE_STACK, AIRFIELD_EXTINGUISHER, AIRFIELD_FUEL_TANK, AIRFIELD_HANGAR, type AirfieldBox } from "./airfieldBoxes.ts";
import { outside, tower, type Builder } from "./battle.ts";
import { SCHOOL_BOXES } from "./siteBoxes.ts";
import type { World } from "./worldgen.ts";
import {
  CraterField,
  TrenchField,
  ammoCrates,
  buildHq,
  flattenSites,
  grassPatches,
  groveTrees,
  heavyLoot,
  lerp,
  lineTrench,
  markDeck,
  placeTable,
  pillbox,
  polyDist,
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
import { makeRand } from "./worldgen.ts";

// Lòng chảo Điện Biên (Điện Biên Phủ, Việt Nam): thung lũng Mường Thanh phẳng rộng giữa vòng núi rừng rậm, sông Nậm
// Rốm cạn chảy từ bắc xuống nam (lội qua được), cầu thép Mường Thanh. Các cứ điểm trên đồi: Him Lam (A), Độc Lập (B),
// đồi A1 (C, hố bộc phá trên đỉnh), hầm chỉ huy Đờ Cát giữa lòng chảo (D), sân bay Mường Thanh (E), Hồng Cúm (F),
// Bản Kéo (G). Hệ thống chiến hào răng cưa bao vây, nối các cứ điểm; lô cốt, ụ pháo trên đồi; dây thép gai.

const HALF = 336;
/** Lòng chảo: elip bán trục 300 × 168 m, đáy cao 2,2 m. */
const BASIN = { ax: 300, az: 168 } as const;

const HILLS = [
  { x: 175, z: 120, r: 46, h: 13 },
  { x: -60, z: 150, r: 42, h: 14 },
  { x: 70, z: -15, r: 38, h: 11 },
  { x: 78, z: 42, r: 24, h: 6 },
  { x: 112, z: -62, r: 24, h: 6 },
  { x: -150, z: -120, r: 42, h: 10 },
  { x: 60, z: -155, r: 36, h: 9 },
  { x: -200, z: 110, r: 40, h: 7 },
  { x: 200, z: -115, r: 38, h: 7 },
];

/** Sông Nậm Rốm: chảy bắc → nam, lòng sâu cho thuyền chạy, hai khúc cạn lội qua được, bờ thoải. */
const RIVER: readonly Pt[] = [
  [40, 340],
  [30, 165],
  [14, 62],
  [24, 0],
  [10, -82],
  [26, -172],
  [16, -340],
];
const RIVER_BED = 9;
const RIVER_BANK = 18;
const RIVER_FLOOR = -2.6;
const FORD_FLOOR = -0.7;
const BRIDGE_Z = -40;
/** Hai khúc cạn để bộ binh và xe lội qua không cần cầu. */
export const FORDS: readonly { z: number }[] = [{ z: 95 }, { z: -150 }];

/** Độ cao đáy sông theo z: khúc cạn nông -0,7 m để lội qua, đoạn còn lại sâu -2,6 m cho thuyền chạy. */
function riverFloor(z: number): number {
  let dz = Infinity;
  for (const f of FORDS) dz = Math.min(dz, Math.abs(z - f.z));
  return lerp(FORD_FLOOR, RIVER_FLOOR, smooth(9, 15, dz));
}

/** Đường băng sân bay Mường Thanh (bắc nam). */
const RUNWAY = { x: -120, z0: -140, z1: 100, half: 14 } as const;
/** Sân đỗ phía tây đường băng (nền công trình): không cây, cỏ, hố bom. */
const APRON = { x0: -164, x1: -134, z0: -80, z1: 18 } as const;
const onApron = (x: number, z: number) => x > APRON.x0 && x < APRON.x1 && z > APRON.z0 && z < APRON.z1;
/** Chiều cao vỏ bồn nhiên liệu còn lại sau khi nổ. */
const FUEL_WRECK = 3.2;

function basinE(x: number, z: number): number {
  return Math.hypot(x / BASIN.ax, z / BASIN.az);
}

function raw(x: number, z: number): number {
  const e = basinE(x, z);
  let h = 2.2 + 0.35 * Math.sin(x * 0.03 + 0.4) * Math.cos(z * 0.027);
  // Vòng núi quanh lòng chảo: dốc dần rồi dựng đứng, sống núi lượn sóng.
  const up = smooth(0.96, 1.5, e);
  h += up * (30 + 7 * Math.sin(x * 0.021 + 1.3) * Math.cos(z * 0.017) + 4 * Math.sin((x + z) * 0.04));
  for (const hl of HILLS) {
    const d = Math.hypot(x - hl.x, z - hl.z);
    if (d < hl.r) h += hl.h * smooth(hl.r, hl.r * 0.18, d) * (0.9 + 0.1 * Math.sin(x * 0.2 + z * 0.15));
  }
  return h;
}

const S = (o: Parameters<typeof siteOn>[1]) => siteOn(raw, o);

const SITES = [
  S({ id: "hqb", name: "Căn cứ Xanh", kind: "armory", ground: "concrete", x: -262, z: 0, rx: 30, rz: 26, rot: 0, build: buildHq }),
  S({ id: "hqr", name: "Căn cứ Đỏ", kind: "armory", ground: "concrete", x: 262, z: 0, rx: 30, rz: 26, rot: Math.PI, build: buildHq }),
  S({ id: "a", name: "Đồi Him Lam", x: 175, z: 120, rx: 20, rz: 18, rot: 0.4, flag: { u: 0, v: 0, r: 14, letter: "A" }, fort: "ring", build: hillFort }),
  S({ id: "b", name: "Đồi Độc Lập", x: -60, z: 150, rx: 20, rz: 18, rot: -0.3, flag: { u: 0, v: 0, r: 14, letter: "B" }, fort: "ring", build: hillFort }),
  S({ id: "c", name: "Đồi A1", ground: "dirt", x: 70, z: -15, rx: 22, rz: 20, rot: 0.15, flag: { u: 0, v: -4, r: 15, letter: "C" }, fort: "ring", build: buildA1 }),
  S({ id: "d", name: "Hầm chỉ huy Đờ Cát", ground: "dirt", x: -30, z: 10, rx: 22, rz: 20, rot: 0, build: buildCommand, supplies: [[14, 12]] }),
  S({ id: "e", name: "Sân bay Mường Thanh", kind: "armory", ground: "concrete", x: RUNWAY.x, z: -30, rx: 18, rz: 34, rot: 0, flag: { u: -28, v: 0, r: 16, letter: "E" }, fort: "ring", build: buildAirfield }),
  S({ id: "f", name: "Cứ điểm Hồng Cúm", x: 60, z: -155, rx: 20, rz: 18, rot: 0.2, flag: { u: 0, v: 0, r: 14, letter: "F" }, build: hamletFort }),
  S({ id: "g", name: "Đồi Bản Kéo", x: -150, z: -120, rx: 20, rz: 18, rot: -0.5, flag: { u: 0, v: 0, r: 14, letter: "G" }, build: hamletFort }),
  // Sân trường bao quanh cứ điểm D, ngay nam hầm chỉ huy; nền cao bằng khu hầm.
  // Quay 180°: ở góc 0 phe đứng phía đông lợi hẳn ở sân D.
  S({ id: "school", name: "Trường học", x: -32, z: -17, rx: 20, rz: 18, rot: Math.PI, h: Math.max(2, Math.round(raw(-30, 10) * 2) / 2), flag: { u: 0, v: 0, r: 15, letter: "D" }, fort: "none", build: buildSchool }),
];

/** Nền trường (nới 2 m): không hố bom, cây, cỏ, bao cát hào. */
const inSchool = (x: number, z: number) => Math.abs(x + 32) < 22 && Math.abs(z + 17) < 20;

/** Chiến hào: bao quanh các cứ điểm, đường tiến từ hai căn cứ, đường giao thông hào nối cứ điểm. */
function ring(cx: number, cz: number, r: number, n: number, zig: number): Pt[] {
  const pts: Pt[] = [];
  for (let k = 0; k < n; k++) {
    const a = (k / n) * Math.PI * 2;
    const rr = r + (k % 2 ? zig : -zig);
    pts.push([cx + Math.cos(a) * rr, cz + Math.sin(a) * rr]);
  }
  pts.push(pts[0]!);
  return pts;
}

const APRON_PAD = [S({ id: "apron", name: "", h: 2, x: (APRON.x0 + APRON.x1) / 2, z: (APRON.z0 + APRON.z1) / 2, rx: (APRON.x1 - APRON.x0) / 2, rz: (APRON.z1 - APRON.z0) / 2, rot: 0, build: () => {} })];

/** Vòng hào quanh hầm chỉ huy, cắt cung nam đi ngang sân trường. */
const COMMAND_RING = ring(-30, 10, 34, 16, 2.2);
/** Hai đầu hào cắt nông dần về phía sân: lối đi vào. */
const ENTRIES: Trench[] = [
  { pts: [COMMAND_RING[14]!, [-9.1, -13.8]], depth: 1 },
  { pts: [[-9.1, -13.8], [-10.7, -15]], depth: 0.5 },
  { pts: [[-56, -9.8], [-54.4, -11]], depth: 1 },
  { pts: [[-54.4, -11], [-52.8, -12.3]], depth: 0.5 },
];

const TRENCHES: Trench[] = [
  { pts: [COMMAND_RING[14]!, COMMAND_RING[15]!, ...COMMAND_RING.slice(0, 10), [-56, -9.8]] },
  { pts: ring(70, -15, 27, 14, 2), depth: 1.4 },
  { pts: ring(175, 120, 23, 12, 1.8), depth: 1.3 },
  { pts: ring(-150, -120, 23, 12, 1.8), depth: 1.3 },
  { pts: zigzag([-226, 22], [-140, 34], 3, 7) },
  { pts: zigzag([-98, 26], [-64, 16], 2.5, 6) },
  { pts: zigzag([226, -22], [150, -34], 3, 7) },
  { pts: zigzag([150, -34], [97, -22], 2.5, 6) },
  { pts: zigzag([-58, 128], [-36, 46], 2.5, 7) },
  { pts: zigzag([62, -135], [70, -43], 2.5, 7) },
  { pts: zigzag([-170, -100], [-170, 90], 3, 8) },
  { pts: zigzag([170, -100], [182, 96], 3, 8) },
  { pts: zigzag([-200, -40], [-150, -100], 2.5, 7) },
  { pts: zigzag([195, 40], [175, 96], 2.5, 7) },
];
const TF = new TrenchField([...TRENCHES, ...ENTRIES]);

/** Hố đạn pháo quanh đồi A1, hầm Đờ Cát và sân bay. */
const CRATERS = new CraterField(
  scatterCraters(makeRand(1954), 70, -110, -90, 140, 80, 1.6, 4.2, (x, z) => polyDist(RIVER, x, z) < RIVER_BANK + 4 || Math.abs(x - RUNWAY.x) < RUNWAY.half + 4 || SITES.some((s) => s.id !== "school" && Math.hypot(s.x - x, s.z - z) < 14)),
);

/** Độ cao trước khi khoét chiến hào (để đặt bao cát trên mép hào). */
function ground(x: number, z: number): number {
  // Sân đỗ san phẳng bằng nền sân bay để sàn công trình không bị đất đội lên.
  let h = flattenSites(APRON_PAD, x, z, flattenSites(SITES, x, z, raw(x, z)), 6);
  // Sông: lòng sâu cho thuyền chạy, hai khúc cạn lội được, bờ thoải; ra xa hẳn thì thôi.
  if (x > -40 && x < 90) {
    const d = polyDist(RIVER, x, z);
    if (d < RIVER_BANK) {
      const floor = riverFloor(z);
      h = Math.min(h, floor + (h - floor) * smooth(RIVER_BED, RIVER_BANK, d));
    }
  }
  return h;
}

function height(x: number, z: number): number {
  return ground(x, z) - TF.cut(x, z) + (onApron(x, z) || inSchool(x, z) ? 0 : CRATERS.offset(x, z));
}

// ---------------------------------------------------------------------------- công trình

/** Cứ điểm trên đồi: lô cốt quay ra bốn phía, ụ súng cối bao cát, hầm ngầm mái gỗ phủ đất, dây thép gai. */
function hillFort(b: Builder, dug: readonly [number, number] = [-10, 8]) {
  for (const [u, v, rot] of [
    [-12, -9, Math.PI],
    [12, 9, 0],
    [12, -9, Math.PI / 2],
  ] as const)
    pillbox(b, u, 0, v, rot, false, "#8f8a78");
  dugout(b, dug[0], dug[1]);
  // Ụ súng cối tròn bao cát: mỗi bao xoay theo tiếp tuyến vòng (trước đây đều một hướng nên không thành vòng).
  for (let k = 0; k < 7; k++) {
    const a = (k / 8) * Math.PI * 2;
    b.local(4 + Math.cos(a) * 2.4, -12 + Math.sin(a) * 2.4, -a + Math.PI / 2)(0, 0.45, 0, 1.9, 0.9, 0.8, "sandbag");
  }
  b.lootAt(4, 0.05, -12, 2);
  woodTower(b, -15, -4, 5.5, 2);
}

/** Hầm ngầm kiểu Pháp: tường gỗ, mái gỗ phủ bao cát dày, cửa xuống phía sau. */
function dugout(b: Builder, u: number, v: number) {
  const add = b.local(u, v, 0);
  add(0, 0.9, 2.6, 7, 1.8, 0.4, "wood", { tint: "#5d4a34" });
  add(-3.4, 0.9, 0, 0.4, 1.8, 5.2, "wood", { tint: "#5d4a34" });
  add(3.4, 0.9, 0, 0.4, 1.8, 5.2, "wood", { tint: "#5d4a34" });
  add(-2, 0.9, -2.6, 3, 1.8, 0.4, "wood", { tint: "#5d4a34" });
  add(0, 2, 0, 7.6, 0.4, 5.8, "wood", { tint: "#6a5238" });
  add(0, 2.55, 0, 7.2, 0.7, 5.4, "sandbag");
  b.lootAt(u, 0.05, v, 2);
}

/** Đồi A1: hầm ngầm lớn, lô cốt, nhà chỉ huy đổ nát, hố bộc phá khổng lồ trên đỉnh (cạnh cột cờ). */
function buildA1(b: Builder) {
  // Hầm gỗ dời xuống sau đồi (trước đây chồng lên hầm bê tông ở (−6, 10)).
  hillFort(b, [-6, -16]);
  // Hầm Pháp xây bê tông dưới đỉnh đồi (hố bộc phá 1 000 kg nổ ngay trên nóc).
  const bunker = b.local(-6, 10, 0);
  bunker(0, 1.3, 3, 10, 2.6, 0.7, "concrete", { tint: "#8f8a78" });
  bunker(-5, 1.3, 0, 0.7, 2.6, 6.6, "concrete", { tint: "#8f8a78" });
  bunker(5, 1.3, 0, 0.7, 2.6, 6.6, "concrete", { tint: "#8f8a78" });
  bunker(0, 2.95, 0, 11, 0.7, 7, "concrete", { tint: "#7d7868" });
  // Tường đá đổ dựng quanh hố bộc phá.
  for (let k = 0; k < 6; k++) b.add(10 + Math.cos(k) * 7, 0.5, 6 + Math.sin(k) * 7, 2.4, 1, 1.4, "stone", { tint: "#6d6152", rot: k });
  heavyLoot(b, -6, 0.05, 10);
  ammoCrates(b, 14, -6, 0);
}

/** Hầm chỉ huy Đờ Cát: hầm lớn mái vòm (khối chồng bao cát), giao thông hào, xe tăng M24 hỏng, đài quan sát. */
function buildCommand(b: Builder) {
  const add = b.local(0, 3, 0);
  // Hầm: tường bê tông, nóc thép phủ ba lớp bao cát, hai cửa xuống.
  add(0, 1.5, 6, 18, 3, 0.8, "concrete", { tint: "#8b8676" });
  add(-9, 1.5, 0, 0.8, 3, 12.8, "concrete", { tint: "#8b8676" });
  add(9, 1.5, 0, 0.8, 3, 12.8, "concrete", { tint: "#8b8676" });
  add(-5.5, 1.5, -6, 7, 3, 0.8, "concrete", { tint: "#8b8676" });
  add(5.5, 1.5, -6, 7, 3, 0.8, "concrete", { tint: "#8b8676" });
  add(0, 3.3, 0, 19, 0.6, 13.6, "metal", { tint: "#4e4f48" });
  add(0, 3.95, 0, 18, 0.7, 12.6, "sandbag");
  add(0, 4.6, 0, 14, 0.6, 9, "sandbag");
  // Bên trong: bàn bản đồ, giường, hòm đồ hiếm.
  add(-3, 0.45, 2, 3, 0.9, 1.6, "wood", { tint: "#5e4a32" });
  b.lootAt(-3, 0.05, 6.5, 3);
  b.lootAt(4, 0.05, 1, 3);
  // Xe tăng M24 Chaffee hỏng (thân, tháp, nòng), ngoài góc tây bắc sân trường.
  const tank = b.local(-17, -2, 0.6);
  tank(0, 0.8, 0, 3, 1.4, 5.2, "metal", { tint: "#4b5032" });
  tank(0, 1.95, -0.2, 2, 0.9, 2.4, "metal", { tint: "#545a38" });
  tank(0, 2, 2.4, 0.22, 0.22, 3, "metal", { tint: "#3a3d2b" });
  // Bao cát quanh sân, hòm đạn.
  for (let k = 0; k < 6; k++) b.add(-16 + k * 6.4, 0.45, 15, 3.2, 0.9, 0.9, "sandbag");
  ammoCrates(b, 14, 12, 0);
  woodTower(b, 25, -6, 6, 2);
}

/** Trường học đã sơ tán: dãy lớp hai tầng quanh sân cờ. */
function buildSchool(b: Builder) {
  placeTable(b, SCHOOL_BOXES);
  b.lootAt(0, 0.05, 6, 2);
}

/** Sân bay Mường Thanh: đường băng bê tông (nền khu), máy bay vận tải C-47 bị bắn hỏng, ụ đất che máy bay, nhà kho. */
/**
 * Đặt một công trình theo bảng khối riêng của nó tại (u, v) của khu, quay `rot`. Khối `tank` là thân bồn nhiên liệu: tách
 * phần trên (nổ thì mất) khỏi phần vỏ cháy cao 3,2 m còn lại làm chỗ nấp.
 */
function place(b: Builder, u: number, v: number, rot: number, table: readonly AirfieldBox[], tank?: number) {
  const c = Math.cos(rot);
  const s = Math.sin(rot);
  for (const [x, y, z, w, h, d, brot, pitch, mat, tint, part] of table) {
    const at = (cy: number, ch: number) => b.add(u + x * c + z * s, cy, v - x * s + z * c, w, ch, d, mat, { rot: rot + brot, pitch, tint, part });
    if (tank === undefined || h < 5) {
      at(y, h);
      continue;
    }
    at(FUEL_WRECK / 2, FUEL_WRECK);
    b.boxes[b.boxes.length - 1]!.fuel = tank;
    at((FUEL_WRECK + h) / 2, h - FUEL_WRECK);
    Object.assign(b.boxes[b.boxes.length - 1]!, { fuel: tank, fuelTop: true });
  }
}

/**
 * Sân bay: đường băng và dải ±7 m quanh tim để trống cho máy bay chạy đà. Công trình nằm ở sân đỗ phía tây (`APRON`), xác
 * C-47 ở lề đông. Vị trí ghi theo toạ độ riêng của khu (tâm khu ở tim đường băng, z = −30).
 */
function buildAirfield(b: Builder) {
  // Máy bay vận tải hỏng nằm nghiêng (thân, cánh, đuôi): mốc nhìn thấy, sải cánh 28 m không chạm dải chạy đà.
  for (const [u, v, rot] of [
    [25, -22, 0.3],
    [25, 30, -2.6],
  ] as const) {
    const p = b.local(u, v, rot);
    p(0, 1.2, 0, 2.6, 2.4, 19, "metal", { tint: "#7a7d72" });
    p(0, 1.4, 2, 28, 0.35, 3.4, "metal", { tint: "#6f7268" });
    p(0, 2.9, -8.6, 0.3, 3, 2.6, "metal", { tint: "#6f7268" });
    p(0, 1.6, -8.6, 9, 0.3, 2, "metal", { tint: "#6f7268" });
  }
  // Ụ đất hình chữ U che máy bay (bao cát).
  for (const side of [-1, 1]) {
    const rv = b.local(side * 14, 0, 0);
    rv(0, 0.9, -6, 0.9, 1.8, 10, "sandbag");
    rv(0, 0.9, 6, 0.9, 1.8, 10, "sandbag");
    rv(side * 4, 0.9, 0, 8, 1.8, 0.9, "sandbag");
  }
  // Nhà chứa cửa quay ra đường băng, đài chỉ huy, bồn nhiên liệu, đồ lặt vặt.
  place(b, -28, 34, Math.PI / 2, AIRFIELD_HANGAR);
  place(b, -30, -26, -Math.PI / 2, AIRFIELD_CONTROL_TOWER);
  // Nhà kho mái tôn cũ (nhà có cầu thang lên sân thượng) cạnh đài.
  tower(b, -17, -26, Math.PI / 2, { floors: 1, w: 12, d: 9, mat: "metal", tint: "#7b7f74", tier: 2 });
  place(b, -26, -42, 0, AIRFIELD_FUEL_TANK, 0);
  place(b, -10, 26, 0, AIRFIELD_BOMB_CART);
  place(b, -11, 40, 0, AIRFIELD_COCKPIT_LADDER);
  place(b, -16, -18, 0, AIRFIELD_CRATE_STACK);
  place(b, -15, 42, 0, AIRFIELD_EXTINGUISHER);
  b.lootAt(-30, 7.65, -26, 3);
  b.lootAt(-32, 0.05, 34, 2);
  woodTower(b, 28, 8, 7, 2);
  heavyLoot(b, -24, 0.05, -4);
}

/** Cứ điểm làng bản: nhà sàn gỗ, hàng rào tre, lô cốt bao cát. */
function hamletFort(b: Builder) {
  for (const [u, v] of [
    [-12, -8],
    [12, -10],
    [-12, 10],
  ] as const)
    tower(b, u, v, (Math.floor(b.rand() * 4) * Math.PI) / 2, { floors: 1, w: 8, d: 7, pitched: true, tier: 1, mat: "wood" });
  dugout(b, 13, 10);
}

// ---------------------------------------------------------------------------- chiến hào, cầu, dây thép gai

function extra(b: Builder) {
  for (const t of TRENCHES) lineTrench(b, t, height, { mat: "sandbag", sides: [1] });
  // Bao cát mép hào không lấn vào sân trường.
  for (let i = b.boxes.length - 1; i >= 0; i--) if (inSchool(b.boxes[i]!.x, b.boxes[i]!.z)) b.boxes.splice(i, 1);
  // Dây thép gai trước các cứ điểm trên đồi và quanh sân bay.
  for (const [cx, cz, r] of [
    [175, 120, 30],
    [70, -15, 33],
    [-60, 150, 28],
    [-150, -120, 28],
  ] as const) {
    for (let k = 0; k < 10; k++) {
      if (k % 3 === 0) continue;
      const a0 = (k / 10) * Math.PI * 2;
      const a1 = ((k + 1) / 10) * Math.PI * 2;
      wireLine(b, [cx + Math.cos(a0) * r, cz + Math.sin(a0) * r], [cx + Math.cos(a1) * r, cz + Math.sin(a1) * r], height);
    }
  }
  // Cầu thép Mường Thanh qua sông Nậm Rốm (mặt cầu ngang bờ, xe tăng chạy được).
  const bz = BRIDGE_Z;
  const bx = riverX(bz);
  const top = 2.4;
  b.add(bx, top - 0.3, bz, 34, 0.6, 7, "concrete", { tint: "#8e8b82" });
  markDeck(b);
  // Mố cầu bê tông hai đầu cầu (lòng sông mở rộng làm dốc bờ hạ thấp dưới chân cột thép cũ).
  for (const side of [-1, 1]) b.add(bx + side * 15.5, -0.6, bz, 3, 4.8, 6.6, "concrete", { tint: "#7a776e", part: "base" });
  for (const side of [-1, 1]) {
    b.add(bx, top + 0.55, bz + side * 3.3, 34, 1.1, 0.35, "metal", { tint: "#55605c" });
    for (let k = -2; k <= 2; k++) b.add(bx + k * 7, top + 2.2, bz + side * 3.3, 0.35, 4.4, 0.35, "metal", { tint: "#55605c" });
    b.add(bx, top + 4.3, bz + side * 3.3, 30, 0.35, 0.35, "metal", { tint: "#55605c" });
  }
}

/** Hoành độ tim sông ở độ z. */
export function riverX(z: number): number {
  for (let i = 1; i < RIVER.length; i++) {
    const [x1, z1] = RIVER[i]!;
    if (z >= z1) {
      const [x0, z0] = RIVER[i - 1]!;
      return x0 + ((x1 - x0) * (z0 - z)) / (z0 - z1);
    }
  }
  return RIVER[RIVER.length - 1]![0];
}

/** Chọn điểm bến thuyền trên bờ sông gần căn cứ nhất, tránh khúc cạn, cầu và các khu ≥ 25 m để thuyền neo gọn. */
function pickHarbor(hq: { x: number; z: number }): { x: number; z: number } {
  let best = { x: 0, z: 0 };
  let bestD = Infinity;
  for (let z = -300; z <= 300; z++) {
    const rx = riverX(z);
    const side = Math.sign(hq.x - rx) || 1;
    const x = rx + side * (RIVER_BED + 6);
    if (FORDS.some((f) => Math.abs(z - f.z) < 25)) continue;
    if (Math.abs(z - BRIDGE_Z) < 25) continue;
    if (SITES.some((s) => outside(s, x, z) < 25)) continue;
    const d = Math.hypot(x - hq.x, z - hq.z);
    if (d < bestD) {
      bestD = d;
      best = { x, z };
    }
  }
  return best;
}

const HARBORS: readonly { x: number; z: number }[] = [
  pickHarbor(SITES.find((s) => s.id === "hqb")!),
  pickHarbor(SITES.find((s) => s.id === "hqr")!),
];

/** Khoảng cách hai đầu chỗ qua sông tới tim sông (ra hẳn khỏi mép bờ dốc). */
const CROSS_REACH = RIVER_BANK + 6;
/** Các chỗ qua sông (cầu Mường Thanh, hai khúc cạn) theo độ z. */
const CROSSINGS: readonly number[] = [BRIDGE_Z, ...FORDS.map((f) => f.z)];

/** Bên nào của sông: −1 phía tây, 1 phía đông, 0 đang ở lòng/bờ sông. */
function riverSide(x: number, z: number): number {
  const d = x - riverX(z);
  return Math.abs(d) < RIVER_BANK ? 0 : Math.sign(d);
}

/**
 * Máy không tự bơi qua sông sâu: khác bờ thì vòng qua cầu hay khúc cạn gần nhất rồi mới sang bờ bên kia.
 */
export function dienBienRoute(x: number, z: number, tx: number, tz: number, deck?: (x: number, z: number) => boolean): { x: number; z: number } {
  // Cầu gãy thì chỉ còn hai khúc cạn.
  const crossings = !deck || deck(riverX(BRIDGE_Z), BRIDGE_Z) ? CROSSINGS : FORDS.map((f) => f.z);
  const to = riverSide(tx, tz);
  const from = riverSide(x, z);
  if (to === 0 || from === to) return { x: tx, z: tz };
  const end = (cz: number, side: number) => ({ x: riverX(cz) + side * CROSS_REACH, z: cz });
  if (from === 0) {
    let best = crossings[0]!;
    for (const cz of crossings) if (Math.abs(cz - z) < Math.abs(best - z)) best = cz;
    return Math.abs(best - z) < 14 ? end(best, to) : { x: riverX(z) + to * CROSS_REACH, z };
  }
  let best = crossings[0]!;
  let bestD = Infinity;
  for (const cz of crossings) {
    const a = end(cz, from);
    const c = end(cz, to);
    const d = Math.hypot(a.x - x, a.z - z) + Math.hypot(tx - c.x, tz - c.z);
    if (d < bestD) {
      bestD = d;
      best = cz;
    }
  }
  const entry = end(best, from);
  // Cửa sổ 22 m: đường tìm lệch khỏi trục qua sông tới ~17 m (vòng qua chiến hào); hẹp hơn thì máy bị đổi đích qua lại, đứng lắc ở đầu khúc cạn.
  const onWay = Math.abs(z - best) < 22 && Math.abs(x - riverX(best)) < CROSS_REACH + 1;
  return onWay || Math.hypot(entry.x - x, entry.z - z) < 8 ? end(best, to) : entry;
}

function trees(rand: () => number, world: World) {
  const open = (x: number, z: number) => polyDist(RIVER, x, z) > RIVER_BANK + 3 && !TF.inside(x, z) && Math.abs(x - RUNWAY.x) > RUNWAY.half + 8 && !onApron(x, z);
  // Rừng già trên vòng núi và sườn đồi, rừng thưa trong lòng chảo, chuối dừa quanh bản.
  const forest = groveTrees(rand, world, { n: 900, groves: 70, spread: 70, x0: -HALF, z0: -HALF, x1: HALF, z1: HALF, kind: "broadleaf", height: [7, 12], lean: [0.95, 1.4], gap: 4.2, ok: (x, z) => Math.abs(x) < HALF - 6 && Math.abs(z) < HALF - 6 && basinE(x, z) > 0.9 && open(x, z) });
  const valley = groveTrees(rand, world, { n: 220, groves: 30, spread: 40, x0: -240, z0: -140, x1: 240, z1: 140, kind: "broadleaf", height: [5, 9], lean: [0.85, 1.25], gap: 5, ok: (x, z) => basinE(x, z) < 0.92 && open(x, z), idFrom: forest.length });
  const palms = groveTrees(rand, world, { n: 70, groves: 10, spread: 30, x0: -240, z0: -160, x1: 240, z1: 160, kind: "palm", height: [6, 9], lean: [-0.2, 0.2], gap: 4, ok: (x, z) => basinE(x, z) < 0.95 && open(x, z) });
  return [...forest, ...valley, ...palms].filter((t) => !inSchool(t.x, t.z));
}

export const DIENBIEN: WarMapDef = {
  id: "dienbien",
  half: HALF,
  extent: 300,
  biome: "jungle",
  layoutSeed: 19540507,
  sites: SITES,
  height,
  inland: (x, z) => (polyDist(RIVER, x, z) < RIVER_BED ? -1 : 200),
  ground: (x, z) => (Math.abs(x - RUNWAY.x) < RUNWAY.half && z > RUNWAY.z0 && z < RUNWAY.z1 ? "concrete" : TF.inside(x, z) ? "dirt" : undefined),
  extra,
  trees,
  grass: (rand, world) => grassPatches(rand, world, 90, -250, -150, 250, 150, (x, z) => basinE(x, z) < 0.9 && polyDist(RIVER, x, z) > RIVER_BANK && Math.abs(x - RUNWAY.x) > RUNWAY.half + 6 && !TF.inside(x, z) && !onApron(x, z) && !inSchool(x, z)),
  region: (x, z) => {
    if (HARBORS.some((h) => Math.hypot(x - h.x, z - h.z) < 12)) return "Bến thuyền";
    if (polyDist(RIVER, x, z) < RIVER_BANK) return "Sông Nậm Rốm";
    if (TF.inside(x, z)) return "Chiến hào";
    if (Math.abs(x - RUNWAY.x) < RUNWAY.half && z > RUNWAY.z0 && z < RUNWAY.z1) return "Đường băng";
    if (basinE(x, z) > 1.05) return z > 0 ? "Núi phía Bắc" : "Núi phía Nam";
    return "Lòng chảo Mường Thanh";
  },
  harbors: HARBORS,
  airfield: { flag: "E", x: RUNWAY.x, z0: RUNWAY.z0, z1: RUNWAY.z1 },
  route: dienBienRoute,
  // Đầu trận mở D (Đờ Cát, bờ tây) và C (đồi A1, bờ đông): một cờ mỗi bờ sông. Ba cờ thì một phe luôn được hai cờ
  // bên bờ mình và thắng áp đảo.
  front: { order: ["G", "E", "B", "D", "C", "F", "A"], width: 2, start: 3 },
  fixedDecks: true,
  // Chỗ hồi sinh ở căn cứ: tây lùi, đông tiến cho hai phe tới D gần bằng nhau và thắng thua cân (đo bằng tools/pace --swap).
  ahead: { blue: 19, red: 52 },
  emplacements: [
    { kind: "mortar", x: 160, z: 104, rotY: -2.2 },
    { kind: "mortar", x: -46, z: 136, rotY: 2.6 },
    { kind: "mortar", x: 56, z: -30, rotY: -1.6 },
    { kind: "mortar", x: -136, z: -106, rotY: 1.2 },
    { kind: "mortar", x: -48, z: 30, rotY: 1.6 },
    { kind: "hmg_nest", x: 97, z: -14, rotY: -Math.PI / 2 },
    { kind: "hmg_nest", x: -8, z: 30, rotY: Math.PI / 2 },
  ],
};
