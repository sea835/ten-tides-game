import { describe, expect, it } from "vitest";
import { Builder, toWorld, tower, type BattleBox, type BattleSite } from "./battle.ts";
import { TrenchField, lineTrench, pillbox, ruin, woodTower, wireLine, type Trench } from "./warKit.ts";
import { makeRand } from "./worldgen.ts";
import { WAR_MAP_LIST, warMapById } from "./warMaps.ts";

const site = (rot: number, h = 2): BattleSite => ({ id: "t", name: "t", kind: "village", x: 40, z: -25, rx: 30, rz: 30, rot, h, ground: "dirt" });

/** Điểm (lu, ly, lv) trong khung riêng của khối (quy ước YXZ: nghiêng dương hạ đầu +v xuống) → toạ độ thế giới. */
function worldPt(b: BattleBox, lu: number, ly: number, lv: number): [number, number, number] {
  const cy = Math.cos(b.rot);
  const sy = Math.sin(b.rot);
  const cx = Math.cos(b.pitch);
  const sx = Math.sin(b.pitch);
  return [b.x + cy * lu + sy * sx * ly + sy * cx * lv, b.y + cx * ly - sx * lv, b.z - sy * lu + cy * sx * ly + cy * cx * lv];
}

function aabbOf(b: BattleBox) {
  const hw = b.w / 2;
  const hh = b.h / 2;
  const hd = b.d / 2;
  const ex = Math.abs(Math.cos(b.rot)) * hw + Math.abs(Math.sin(b.rot) * Math.sin(b.pitch)) * hh + Math.abs(Math.sin(b.rot) * Math.cos(b.pitch)) * hd;
  const ey = Math.abs(Math.cos(b.pitch)) * hh + Math.abs(Math.sin(b.pitch)) * hd;
  const ez = Math.abs(Math.sin(b.rot)) * hw + Math.abs(Math.cos(b.rot) * Math.sin(b.pitch)) * hh + Math.abs(Math.cos(b.rot) * Math.cos(b.pitch)) * hd;
  return { x0: b.x - ex, x1: b.x + ex, y0: b.y - ey, y1: b.y + ey, z0: b.z - ez, z1: b.z + ez };
}
type Aabb = ReturnType<typeof aabbOf>;
const touch = (a: Aabb, c: Aabb, e: number) => !(a.x0 > c.x1 + e || a.x1 < c.x0 - e || a.y0 > c.y1 + e || a.y1 < c.y0 - e || a.z0 > c.z1 + e || a.z1 < c.z0 - e);

/** Khối đặc của toà nhà nào không nối dây chuyền xuống đất (đáy ≤ `ground` + 0,45 m) thì lơ lửng. */
function floatingSolids(boxes: readonly BattleBox[], ground: (x: number, z: number) => number): BattleBox[] {
  const solid = boxes.filter((b) => b.solid && b.building !== undefined);
  const bb = solid.map(aabbOf);
  const ok = solid.map((b, i) => bb[i]!.y0 <= ground(b.x, b.z) + 0.45);
  for (let grew = true; grew; ) {
    grew = false;
    for (let i = 0; i < solid.length; i++) {
      if (ok[i]) continue;
      for (let j = 0; j < solid.length; j++)
        if (ok[j] && touch(bb[i]!, bb[j]!, 0.15)) {
          ok[i] = grew = true;
          break;
        }
    }
  }
  return solid.filter((_, i) => !ok[i]);
}

/** Dầm cửa tầng trệt (cao 0,55 m, đáy cách nền 2,5 m): vùng trước/sau cửa rộng đúng lỗ cửa, sâu 1,5 m mỗi phía. */
function blocksDoor(rubble: BattleBox, door: BattleBox): boolean {
  const dc = Math.cos(door.rot);
  const ds = Math.sin(door.rot);
  const c = Math.cos(rubble.rot);
  const s = Math.sin(rubble.rot);
  for (let i = 0; i <= 8; i++)
    for (let j = 0; j <= 8; j++) {
      const lu = (i / 8 - 0.5) * rubble.w;
      const lv = (j / 8 - 0.5) * rubble.d;
      const dx = rubble.x + lu * c + lv * s - door.x;
      const dz = rubble.z - lu * s + lv * c - door.z;
      if (Math.abs(dx * dc - dz * ds) < door.w / 2 && Math.abs(dx * ds + dz * dc) < 1.5) return true;
    }
  return false;
}
const isDoor = (b: BattleBox, s: BattleSite) => b.part === "wall" && Math.abs(b.h - 0.55) < 0.02 && Math.abs(b.y - b.h / 2 - s.h - 2.5) < 0.1;

describe("woodTower", () => {
  for (const H of [5.2, 6.5, 9]) {
    for (const rot of [0, 0.7, -2.2]) {
      it(`dốc đầu cao chạm sàn, đầu thấp chạm đất, lan can chừa khe (H=${H}, rot=${rot})`, () => {
        const s = site(rot);
        const b = new Builder(s, makeRand(1));
        woodTower(b, 3, 4, H, 2);
        const ramp = b.boxes.find((x) => x.mat === "wood" && x.pitch !== 0)!;
        expect(ramp).toBeDefined();
        const e1 = worldPt(ramp, 0, 0, ramp.d / 2);
        const e2 = worldPt(ramp, 0, 0, -ramp.d / 2);
        const [hi, lo] = e1[1] > e2[1] ? [e1, e2] : [e2, e1];
        // Đầu thấp ở mặt đất của khu, đầu cao ở độ cao sàn (+H) mép sàn phía −u của tháp.
        expect(lo[1]).toBeCloseTo(s.h, 1);
        expect(hi[1]).toBeCloseTo(s.h + H, 1);
        const edge = toWorld(s, 3, 4);
        const c = Math.cos(rot);
        const sn = Math.sin(rot);
        const edgeX = edge.x - 2 * c;
        const edgeZ = edge.z + 2 * sn;
        expect(Math.hypot(hi[0] - edgeX, hi[2] - edgeZ)).toBeLessThan(0.2);
        // Sàn gỗ 4×4 nằm ngay cạnh đầu cao.
        const deck = b.boxes.find((x) => x.mat === "wood" && x.w === 4 && x.d === 4)!;
        expect(Math.abs(deck.y - hi[1])).toBeLessThan(0.2);
        // Không khối đặc nào (lan can) chắn ngay trên chỗ dốc tới sàn.
        const arrive = [hi[0] + (edge.x - edgeX) * 0.15, hi[1] + 0.6, hi[2] + (edge.z - edgeZ) * 0.15];
        for (const x of b.boxes) {
          if (!x.solid || x === ramp) continue;
          const a = aabbOf(x);
          const inside = arrive[0]! >= a.x0 && arrive[0]! <= a.x1 && arrive[1]! >= a.y0 && arrive[1]! <= a.y1 && arrive[2]! >= a.z0 && arrive[2]! <= a.z1;
          expect(inside).toBe(false);
        }
      });
    }
  }
});

describe("lineTrench / wireLine bám mặt đất thật", () => {
  // Sườn dốc 0,3 cộng một chiến hào cắt ngang (khoét địa hình) và một hố bom.
  const cross: Trench = { pts: [[10, -40], [10, 40]], half: 1.6, depth: 1.5 };
  const TF = new TrenchField([cross]);
  const crater = (x: number, z: number) => 1.2 * Math.max(0, 1 - Math.hypot(x + 15, z - 10) / 4);
  const height = (x: number, z: number) => 0.3 * x + 0.1 * z + Math.sin(x * 0.3) * 0.3 - TF.cut(x, z) - crater(x, z);
  const own: Trench = { pts: [[-40, -20], [0, 5], [25, 30]] };

  const corners = (b: BattleBox) => {
    const out: [number, number, number][] = [];
    for (const lu of [-b.w / 2, b.w / 2, 0]) for (const lv of [-b.d / 2, b.d / 2, 0]) out.push(worldPt(b, lu, -b.h / 2, lv));
    return out;
  };

  it("parapet bao cát: đáy không hở > 0,1 m, đỉnh không thấp hơn mặt đất + 0,65 m, bỏ đoạn bắc cầu qua hào/hố bom", () => {
    const b = new Builder({ ...site(0, 0), x: 0, z: 0 }, makeRand(1));
    lineTrench(b, own, height, { mat: "sandbag", sides: [1, -1] });
    expect(b.boxes.length).toBeGreaterThan(40);
    for (const x of b.boxes) {
      for (const p of corners(x)) expect(p[1] - height(p[0], p[2])).toBeLessThan(0.1);
      expect(x.y + x.h / 2 - height(x.x, x.z)).toBeGreaterThan(0.65);
      expect(TF.cut(x.x, x.z)).toBeLessThan(0.8);
    }
  });

  it("ván gỗ và dây thép gai cũng bám đất, không bắc cầu qua hào cắt ngang", () => {
    const b = new Builder({ ...site(0, 0), x: 0, z: 0 }, makeRand(1));
    lineTrench(b, own, height, { mat: "wood", sides: [1] });
    wireLine(b, [-30, -10], [35, 20], height);
    expect(b.boxes.filter((x) => x.mat === "fence").length).toBeGreaterThan(20);
    for (const x of b.boxes) {
      if (!x.solid) continue;
      for (const p of corners(x)) expect(p[1] - height(p[0], p[2])).toBeLessThan(0.1);
      expect(TF.cut(x.x, x.z)).toBeLessThan(0.8);
    }
    // Đỉnh dây cao hơn mặt đất ≥ 0,9 m như cũ.
    for (const x of b.boxes.filter((y) => y.mat === "fence")) expect(x.y + x.h / 2 - height(x.x, x.z)).toBeGreaterThan(0.9);
  });
});

describe("ruin", () => {
  it("không còn khối đặc lơ lửng, gạch vụn không chắn cửa (nhiều seed, nhiều độ giữ)", () => {
    for (let seed = 1; seed <= 30; seed++)
      for (const keep of [0.2, 0.45, 0.7]) {
        const s = site(seed * 0.4);
        const b = new Builder(s, makeRand(seed));
        ruin(b, () => tower(b, 1, 2, 0, { floors: 3, w: 11, d: 9, mat: "brick", tier: 1 }), keep);
        expect(floatingSolids(b.boxes, () => s.h)).toEqual([]);
        const doors = b.boxes.filter((x) => isDoor(x, s));
        expect(doors.length).toBeGreaterThan(0);
        for (const r of b.boxes.filter((x) => x.mat === "brick" && x.h === 0.8 && x.building === undefined)) for (const d of doors) expect(blocksDoor(r, d)).toBe(false);
      }
  });

  for (const id of ["stalingrad", "verdun"]) {
    it(`${id}: nhà đổ nát trên bản đồ thật không lơ lửng, gạch vụn không chắn cửa`, () => {
      const map = warMapById(id, 1);
      expect(floatingSolids(map.boxes, map.world.heightAt)).toEqual([]);
      const doors = map.boxes.filter((x) => x.part === "wall" && Math.abs(x.h - 0.55) < 0.02 && Math.abs(x.y - x.h / 2 - map.world.heightAt(x.x, x.z) - 2.5) < 0.5);
      const rubble = map.boxes.filter((x) => x.mat === "brick" && x.h === 0.8 && x.building === undefined);
      for (const r of rubble) for (const d of doors) expect(blocksDoor(r, d)).toBe(false);
    });
  }
});

describe("pillbox lớn", () => {
  it("nòng pháo có bệ nối xuống sàn", () => {
    const s = site(0.3);
    const b = new Builder(s, makeRand(1));
    pillbox(b, 2, 0, 3, 1.1, true);
    const barrel = b.boxes.find((x) => x.mat === "metal" && x.w === 0.35 && x.d === 3.4)!;
    const bb = aabbOf(barrel);
    const mount = b.boxes.find((x) => x !== barrel && x.solid && touch(bb, aabbOf(x), 0.05) && aabbOf(x).y0 <= s.h + 0.05);
    expect(mount).toBeDefined();
  });

  for (const info of WAR_MAP_LIST) {
    it(`${info.id}: mọi nòng pháo lô cốt lớn chạm một khối đặc`, () => {
      const map = warMapById(info.id, 1);
      for (const barrel of map.boxes.filter((x) => x.mat === "metal" && x.w === 0.35 && x.h === 0.35 && Math.abs(x.d - 3.4) < 1e-6)) {
        const bb = aabbOf(barrel);
        expect(map.boxes.some((x) => x !== barrel && x.solid && x.mat !== "road" && touch(bb, aabbOf(x), 0.05))).toBe(true);
      }
    });
  }
});
