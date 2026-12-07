import { boxAt, buildIndex, type BattleBox, type BattleMap, type BoxIndex } from "./battle.ts";
import { makeRand, subSeed } from "./worldgen.ts";

// Đồ vặt rải quanh công sự (REALISM-R3-PLAN.md, R3.4): hộp đạn, can xăng, lốp xe. CHỈ để vẽ: không va chạm, không chặn đạn,
// không vào bất kỳ trạng thái nào của server. Vị trí tất định theo bản đồ + seed (mọi client thấy giống nhau), chỉ đọc
// khối gốc `map.boxes` (không đọc khối đã vỡ, khối dựng giữa trận) nên cũng không phụ thuộc lúc vào trận.

export type ClutterProp = "ammo_box" | "tire" | "jerrycan";

export interface ClutterItem {
  prop: ClutterProp;
  x: number;
  /** Mặt đất dưới món đồ (với lốp xếp chồng: mặt trên lốp bên dưới). Client tự nâng cho chạm đáy. */
  y: number;
  z: number;
  yaw: number;
  /** Nghiêng quanh trục ngang riêng (rad): lốp tựa tường nghiêng ~66°, còn lại 0. */
  tilt: number;
  /** Co giãn so với cỡ thật của mô hình (≤ CLUTTER_MAX_SCALE: đồ vặt không thành chỗ nấp). */
  scale: number;
}

/** Tổng số món tối đa mỗi bản đồ. */
export const CLUTTER_MAX = 240;
export const CLUTTER_MAX_SCALE = 1.15;
/** Bề dày lốp (m, mô hình thật) để xếp chồng. */
const TIRE_H = 0.165;
/** Bán kính chiếm chỗ của từng loại (m). */
const R: Record<ClutterProp, number> = { ammo_box: 0.16, jerrycan: 0.22, tire: 0.32 };

type Kind = "wall" | "depot" | "gun" | "lot" | "wreck";
interface Anchor {
  kind: Kind;
  x: number;
  z: number;
  /** Pháp tuyến hướng ra khỏi vật tựa (có khi không có). */
  nx: number;
  nz: number;
  /** Khối tựa (để kiểm tường liên tục, tránh khe cửa, đầu tường). */
  box?: BattleBox;
  /** Toạ độ dọc tường của điểm tựa. */
  along?: number;
  /** Khoảng cách từ mặt tường tới điểm tựa. */
  off?: number;
}
/** Chỉ tiêu số món mỗi loại chỗ (tổng = CLUTTER_MAX). */
const QUOTA: Record<Kind, number> = { wall: 110, depot: 40, gun: 30, lot: 40, wreck: 20 };
/** Hai cụm cách nhau ít nhất chừng này (m) để khỏi thành dải đều. */
const GAP = 7;

const sqr = (v: number) => v * v;

export function scatterClutter(map: BattleMap): ClutterItem[] {
  const { world, boxes } = map;
  const rand = makeRand(subSeed(world.seed, `clutter:${map.war?.id ?? "island"}`));
  const index: BoxIndex = buildIndex(boxes);
  const h = world.heightAt;

  // ---- Chỗ phải tránh (m): chỗ xuất phát căn cứ, sân trực thăng, cột cờ, đồ rơi, hòm tiếp tế.
  const keep: { x: number; z: number; r: number }[] = [];
  for (const b of [map.war?.bases.blue, map.war?.bases.red]) if (b) keep.push({ x: b.x, z: b.z, r: 9 });
  for (const p of [map.war?.helipads.blue, map.war?.helipads.red]) if (p) keep.push({ x: p.x, z: p.z, r: 8 });
  for (const f of map.flags ?? []) keep.push({ x: f.x, z: f.z, r: 4.5 });
  for (const l of map.loot) keep.push({ x: l.x, z: l.z, r: 1 });
  for (const s of map.supplies ?? []) keep.push({ x: s.x, z: s.z, r: 1.2 });
  // Tấm đường lớn (bãi xe, đường băng) không đặt lên, chỉ đặt ra mép.
  const slabs = boxes.filter((b) => !b.solid && b.mat === "road" && b.w * b.d >= 200);

  const ok = (x: number, z: number, r: number, wall?: Anchor): number | null => {
    const g = [h(x, z), h(x + r, z), h(x - r, z), h(x, z + r), h(x, z - r)];
    const top = Math.max(...g);
    // Trên cạn, đất phẳng (không ở mép hào, hố bom, bờ nước).
    if (Math.min(...g) < 0.9 || top - Math.min(...g) > 0.25) return null;
    for (const f of keep) if (sqr(x - f.x) + sqr(z - f.z) < sqr(f.r + r)) return null;
    for (const t of world.trees) if (sqr(x - t.x) + sqr(z - t.z) < sqr(R.tire + r)) return null;
    for (const s of slabs) {
      const dx = x - s.x;
      const dz = z - s.z;
      const c = Math.cos(s.rot);
      const sn = Math.sin(s.rot);
      if (Math.abs(dx * c - dz * sn) < s.w / 2 + r && Math.abs(dx * sn + dz * c) < s.d / 2 + r) return null;
    }
    // Không nằm trong khối đặc (sát đất tới ngang gối) và không dưới sàn, mái.
    for (const dy of [0.05, 0.25, 0.5]) if (boxAt(index, x, top + dy, z, r)) return null;
    for (const dy of [1.3, 2.3, 3.6]) if (boxAt(index, x, top + dy, z, 0)) return null;
    // Cạnh tường: hai bên vẫn còn tường (không phải đầu tường, khe hở, cửa).
    if (wall?.box && wall.along !== undefined) {
      const b = wall.box;
      const c = Math.cos(b.rot);
      const sn = Math.sin(b.rot);
      for (const a of [-1.2, 1.2]) {
        const u = wall.along + a;
        if (!boxAt(index, b.x + u * c, b.y, b.z - u * sn, 0.05)) return null;
      }
    }
    return top - 0.02;
  };

  // ---- Chỗ tựa.
  const anchors: Record<Kind, Anchor[]> = { wall: [], depot: [], gun: [], lot: [], wreck: [] };
  for (const b of boxes) {
    if (b.pitch !== 0) continue;
    const c = Math.cos(b.rot);
    const s = Math.sin(b.rot);
    const long = b.w >= b.d;
    // Trục dài, trục ngắn (thế giới).
    const [ux, uz, vx, vz] = long ? [c, -s, s, c] : [s, c, c, -s];
    const [len, thick] = long ? [b.w, b.d] : [b.d, b.w];
    const at = (side: number, along: number, off: number, kind: Kind) =>
      anchors[kind].push({ kind, x: b.x + ux * along + vx * side * (thick / 2 + off), z: b.z + uz * along + vz * side * (thick / 2 + off), nx: vx * side, nz: vz * side, box: b, along, off });
    if (b.solid && b.mat === "sandbag" && len >= 1.5) for (const side of [-1, 1]) at(side, (rand() - 0.5) * (len - 1), 0.3 + rand() * 0.5, "wall");
    else if (b.solid && b.prop && b.prop !== "barrier") for (const side of [-1, 1]) at(side, 0, 0.5 + rand() * 0.5, "depot");
    else if (b.solid && (b.mat === "rust" || b.mat === "hull") && len >= 2 && b.h <= 2.5) for (const side of [-1, 1]) at(side, (rand() - 0.5) * len * 0.6, 0.35 + rand() * 0.4, "wreck");
  }
  for (const s of slabs) {
    const c = Math.cos(s.rot);
    const sn = Math.sin(s.rot);
    for (const side of [-1, 1]) {
      // Mép dọc theo trục u và trục v của tấm.
      for (const [along, perp, hl, hp] of [
        [(rand() - 0.5) * s.w * 0.8, side * (s.d / 2 + 0.9 + rand() * 1.4), c, sn],
        [side * (s.w / 2 + 0.9 + rand() * 1.4), (rand() - 0.5) * s.d * 0.8, c, sn],
      ] as const)
        anchors.lot.push({ kind: "lot", x: s.x + along * hl + perp * hp, z: s.z - along * hp + perp * hl, nx: 0, nz: 0 });
    }
  }
  for (const e of map.war?.emplacements ?? []) anchors.gun.push({ kind: "gun", x: e.x + Math.sin(e.rotY + Math.PI) * 2.2, z: e.z + Math.cos(e.rotY + Math.PI) * 2.2, nx: 0, nz: 0 });
  for (const s of map.supplies ?? []) anchors.depot.push({ kind: "depot", x: s.x + (rand() - 0.5) * 3, z: s.z + (rand() - 0.5) * 3, nx: 0, nz: 0 });

  // ---- Dựng cụm 2–5 món quanh mỗi chỗ tựa được chọn.
  const out: ClutterItem[] = [];
  const centers: { x: number; z: number }[] = [];
  const pose = (prop: ClutterProp, x: number, z: number, a: Anchor, lean = false): ClutterItem | null => {
    // Lốp tựa tường nghiêng nên chiếm ngang hẹp hơn lốp nằm.
    const y = ok(x, z, lean ? 0.12 : R[prop], a.box ? a : undefined);
    if (y === null) return null;
    const scale = 0.95 + rand() * 0.17;
    // Lốp tựa tường: nghiêng quanh trục ngang, đỉnh ngả về phía -z riêng của món đồ, nên quay -z về phía tường.
    if (lean) return { prop, x, y, z, yaw: Math.atan2(a.nx, a.nz), tilt: 1.15, scale: Math.min(scale, 1.05) };
    return { prop, x, y, z, yaw: rand() * Math.PI * 2, tilt: 0, scale: Math.min(scale, CLUTTER_MAX_SCALE) };
  };
  for (const kind of Object.keys(QUOTA) as Kind[]) {
    let left = QUOTA[kind];
    for (const a of rand.shuffle(anchors[kind])) {
      if (left <= 0 || out.length >= CLUTTER_MAX) break;
      if (centers.some((p) => sqr(p.x - a.x) + sqr(p.z - a.z) < sqr(GAP))) continue;
      const want = rand.int(2, 5);
      const cluster: ClutterItem[] = [];
      for (let k = 0; k < want * 3 && cluster.length < want; k++) {
        const px = a.x + (rand() - 0.5) * 1.4;
        const pz = a.z + (rand() - 0.5) * 1.4;
        if (cluster.some((i) => sqr(i.x - px) + sqr(i.z - pz) < sqr(R[i.prop] + 0.3))) continue;
        const roll = rand();
        let prop: ClutterProp;
        if (kind === "lot" || kind === "wreck") prop = roll < 0.65 ? "tire" : "jerrycan";
        else if (kind === "wall") prop = roll < 0.55 ? "ammo_box" : roll < 0.85 ? "jerrycan" : "tire";
        else if (kind === "depot") prop = roll < 0.4 ? "jerrycan" : roll < 0.8 ? "ammo_box" : "tire";
        else prop = roll < 0.75 ? "ammo_box" : "jerrycan";
        // Lốp tựa vào vật có pháp tuyến: dựng nghiêng sát chân tường, không thì nằm hay xếp chồng.
        const lean = prop === "tire" && !!a.box && rand() < 0.6;
        // Lốp tựa: chân lốp cách mặt tường ~0,2 m.
        const it = lean ? pose(prop, a.x - a.nx * (a.off! - 0.2), a.z - a.nz * (a.off! - 0.2), a, true) : pose(prop, px, pz, a);
        if (!it || (lean && cluster.some((i) => sqr(i.x - it.x) + sqr(i.z - it.z) < sqr(0.45)))) continue;
        cluster.push(it);
        if (prop === "tire" && !lean && rand() < 0.4) cluster.push({ ...it, y: it.y + TIRE_H, yaw: rand() * Math.PI * 2 });
      }
      if (cluster.length < 2) continue;
      centers.push({ x: a.x, z: a.z });
      out.push(...cluster);
      left -= cluster.length;
    }
  }
  return out.slice(0, CLUTTER_MAX);
}
