import { describe, expect, it } from "vitest";
import { BATTLE_SITES, battleMap, boxAt, insideBox, toWorld, trunkRadius, type BattleBox, type BattleMap } from "./battle.ts";
import { WAR_MAP_LIST, warMapById } from "./warMaps.ts";

// Hình học công trình (cầu thang, cửa, container...) dựng bằng `tower` và các hàm `build*` của battle.ts, dùng chung cho
// đảo Battleground và mọi chiến trường: kiểm bằng số liệu thật của từng bản đồ.

const WALL_T = 0.25;
const maps: [string, BattleMap][] = [["battle", battleMap(1)], ...WAR_MAP_LIST.map((m) => [m.id, warMapById(m.id, 1)] as [string, BattleMap])];

/** Điểm (u, v) trong khung riêng của toà nhà (gốc ở tâm móng, quay theo móng) → thế giới. */
function toBuilding(base: BattleBox, u: number, v: number) {
  const c = Math.cos(base.rot);
  const s = Math.sin(base.rot);
  return { x: base.x + u * c + v * s, z: base.z - u * s + v * c };
}
/** Toạ độ v (theo chiều sâu toà nhà) của một điểm thế giới. */
function vOf(base: BattleBox, x: number, z: number) {
  return (x - base.x) * Math.sin(base.rot) + (z - base.z) * Math.cos(base.rot);
}

/** Mỗi toà nhà: móng, các khối cầu thang (rộng 1,45: vế dốc hay bậc), sàn đặc phủ kín toà. */
function buildings(map: BattleMap) {
  const out = new Map<number, { base: BattleBox; stairs: BattleBox[]; floors: BattleBox[]; hasRoof: boolean }>();
  for (const b of map.boxes) {
    if (b.building === undefined) continue;
    if (b.part === "base") out.set(b.building, { base: b, stairs: [], floors: [], hasRoof: false });
    const e = out.get(b.building);
    if (!e) continue;
    if (b.part === "roof") e.hasRoof = true;
    if (b.part === "floor" && b.w === 1.45) e.stairs.push(b);
    if (b.part === "floor" && b.w === e.base.w - 0.4 && b.d === e.base.d - 0.4) e.floors.push(b);
  }
  return [...out.values()];
}

describe("cầu thang trong nhà", () => {
  for (const [name, map] of maps) {
    it(`${name}: mọi vế nằm gọn trong toà, chừa chiếu nghỉ ≥ 1,1 m hai đầu`, () => {
      let n = 0;
      for (const { base, stairs } of buildings(map)) {
        const D = base.d - 0.4;
        for (const s of stairs) {
          // Vế dốc: đầu +v ở d/2·cos(pitch); bậc thang: d/2.
          const half = (s.d / 2) * Math.cos(s.pitch);
          const v = vOf(base, s.x, s.z);
          n++;
          expect(v - half - (-D / 2 + WALL_T)).toBeGreaterThanOrEqual(1.1 - 0.02);
          expect(D / 2 - WALL_T - (v + half)).toBeGreaterThanOrEqual(1.1 - 0.02);
        }
      }
      expect(n).toBeGreaterThan(0);
    });

    it(`${name}: dốc không quá 50° (nhân vật leo tối đa 55°, trượt từ 50°), bậc cao ≤ 0,5 m`, () => {
      for (const { stairs } of buildings(map))
        for (const s of stairs) {
          if (Math.abs(s.pitch) > 0.01) expect(Math.abs(s.pitch)).toBeLessThanOrEqual((50 * Math.PI) / 180 + 1e-6);
          else expect(s.h).toBeLessThanOrEqual(0.5);
        }
    });

    it(`${name}: không có vế thang đâm vào tầng áp mái kín dưới mái dốc`, () => {
      for (const { stairs, floors, hasRoof } of buildings(map)) {
        if (!hasRoof || !floors.length) continue;
        const lid = Math.max(...floors.map((f) => f.y + f.h / 2));
        // Vế cao nhất chỉ được lên tới tầng ngay dưới tầng áp mái.
        for (const s of stairs) expect(s.y + (s.h / 2) * Math.cos(s.pitch) + (s.d / 2) * Math.abs(Math.sin(s.pitch))).toBeLessThanOrEqual(lid - 3.2 + 0.1);
      }
    });
  }
});

describe("cửa chính tầng trệt", () => {
  for (const [name, map] of maps)
    it(`${name}: không khối đặc nào chắn lối từ cửa vào tới chiếu nghỉ`, () => {
      let doors = 0;
      for (const { base } of buildings(map)) {
        const D = base.d - 0.4;
        const floorY = base.y + base.h / 2;
        // Chỉ xét toà còn nguyên cửa (phế tích có thể đã bị phá tường trước): tìm lanh tô cửa.
        const lintel = map.boxes.find((b) => b.building === base.building && b.part === "wall" && b.h > 0.5 && b.h < 0.62 && Math.abs(b.y - b.h / 2 - (floorY + 2.45)) < 0.05);
        if (!lintel) continue;
        doors++;
        for (const u of [-0.6, 0, 0.6])
          for (const v of [-D / 2 + 0.5, -D / 2 + 1.0, -D / 2 + 1.5, -D / 2 + 2.0, -D / 2 + 2.4]) {
            const p = toBuilding(base, u, v);
            for (const dy of [0.5, 1.2]) {
              const hit = boxAt(map.index, p.x, floorY + dy, p.z);
              // Đảo Battleground (battle.ts) kiểm chặt; chiến trường chỉ kiểm đồ của chính toà (vách, thùng): công sự đặt đè từ war*.ts không thuộc phần này.
              const bad = name === "battle" ? hit : hit?.building === base.building ? hit : null;
              expect(bad, `${name} toà ${base.building} u=${u} v=${v.toFixed(1)} dy=${dy}`).toBeNull();
            }
          }
      }
      expect(doors).toBeGreaterThan(0);
    });
});

describe("cảng và tàu hàng (đảo Battleground)", () => {
  const map = battleMap(1);
  const port = BATTLE_SITES.find((s) => s.kind === "port")!;
  const deckY = port.h + 2.25;

  it("container xếp liền từ boong hay mặt đất, không lơ lửng", () => {
    const containers = map.boxes.filter((b) => b.mat === "container");
    expect(containers.length).toBeGreaterThan(30);
    for (const b of containers) {
      const bottom = b.y - b.h / 2;
      const grounded = bottom - map.world.heightAt(b.x, b.z) < 0.15 || boxAt(map.index, b.x, bottom - 0.1, b.z) !== null;
      expect(grounded, `container (${b.x.toFixed(1)}, ${b.y.toFixed(1)}, ${b.z.toFixed(1)})`).toBe(true);
    }
  });

  it("cabin cần cẩu chạm dầm ngang", () => {
    const cabins = map.boxes.filter((b) => b.mat === "metal" && b.w === 3 && b.h === 3 && b.d === 3);
    expect(cabins.length).toBe(2);
    for (const c of cabins) expect(boxAt(map.index, c.x, c.y + 1.5 + 0.05, c.z)).not.toBeNull();
  });

  it("đài chỉ huy đứng trên boong, không chìm trong thân tàu", () => {
    const at = toWorld(port, 188 - port.x + 9.5, -9 - 20);
    const bridge = buildings(map).find((e) => Math.hypot(e.base.x - at.x, e.base.z - at.z) < 0.5);
    expect(bridge).toBeDefined();
    expect(bridge!.base.y + bridge!.base.h / 2).toBeGreaterThanOrEqual(deckY);
  });

  it("cầu lên tàu: lan can mạn có lối rộng 2,4 m ngay đầu cầu", () => {
    const gang = map.boxes.find((b) => b.mat === "metal" && b.tint === "#555a5e")!;
    expect(gang).toBeDefined();
    // Hướng +v của khối trên mặt bằng; pitch âm ⇒ đầu +v ngóc lên (đầu cao của cầu).
    const dir = [Math.sin(gang.rot), Math.cos(gang.rot)] as const;
    const up = gang.pitch < 0 ? 1 : -1;
    const hx = gang.x + dir[0] * up * (gang.d / 2) * Math.cos(gang.pitch);
    const hz = gang.z + dir[1] * up * (gang.d / 2) * Math.cos(gang.pitch);
    for (const k of [0.3, 0.5, 0.7]) for (const lat of [-1, 0, 1]) expect(insideBox(map.index, hx + dir[0] * up * k + dir[1] * lat, deckY + 0.6, hz + dir[1] * up * k - dir[0] * lat)).toBe(false);
  });

  it("không cây nào mọc dưới nước hay xuyên công trình", () => {
    for (const seed of [1, 2, 3]) {
      const m = battleMap(seed);
      for (const t of m.world.trees) {
        const h = m.world.heightAt(t.x, t.z);
        expect(h, `cây ${t.id} seed ${seed}`).toBeGreaterThanOrEqual(0.8);
        for (const dy of [0.4, 1.2, 2.5]) expect(insideBox(m.index, t.x, h + dy, t.z, trunkRadius(t) + 0.2), `cây ${t.id} seed ${seed}`).toBe(false);
      }
    }
  });
});

describe("kho vũ khí: dốc lên tháp canh", () => {
  it("đầu cao của dốc chạm sàn tháp, đầu thấp ở ngoài tháp", () => {
    const map = battleMap(1);
    const site = BATTLE_SITES.find((s) => s.kind === "armory")!;
    const ramp = map.boxes.find((b) => b.mat === "wood" && b.w === 1.2 && Math.abs(b.pitch) > 0.1)!;
    expect(ramp).toBeDefined();
    // Trục +v của khối (xem Structures.tsx, quay YXZ): (sin rot·cos pitch, −sin pitch, cos rot·cos pitch).
    const ends = [-1, 1].map((k) => ({
      x: ramp.x + Math.sin(ramp.rot) * Math.cos(ramp.pitch) * k * (ramp.d / 2),
      y: ramp.y - Math.sin(ramp.pitch) * k * (ramp.d / 2),
      z: ramp.z + Math.cos(ramp.rot) * Math.cos(ramp.pitch) * k * (ramp.d / 2),
    }));
    const lo = ends[0]!.y < ends[1]!.y ? ends[0]! : ends[1]!;
    const hi = ends[0]!.y < ends[1]!.y ? ends[1]! : ends[0]!;
    // Mặt sàn tháp cao 6,225 m so với mặt nền khu: đầu cao của dốc phải ngang đó và sát chân tháp (sàn tháp chứa điểm ngay sau đầu dốc).
    expect(hi.y).toBeGreaterThan(site.h + 6.0);
    const dirX = (hi.x - lo.x) / Math.hypot(hi.x - lo.x, hi.z - lo.z);
    const dirZ = (hi.z - lo.z) / Math.hypot(hi.x - lo.x, hi.z - lo.z);
    expect(boxAt(map.index, hi.x + dirX * 0.4, hi.y, hi.z + dirZ * 0.4)).not.toBeNull();
    expect(lo.y).toBeLessThan(site.h + 0.4);
  });
});
