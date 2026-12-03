import { describe, expect, it } from "vitest";
import { deckTop, mapForMode, raycastBoxes } from "@tentides/content";
import { NavGrid } from "./nav.ts";
import { coverNear, freeAhead, mgSpot, overwatch, type TacticsHost } from "./tactics.ts";

const map = mapForMode("war", 99);
const height = (x: number, z: number) => Math.max(map.world.heightAt(x, z), deckTop(map.index, x, z));
const host: TacticsHost = {
  map,
  nav: new NavGrid(map, height),
  height,
  visible(eye, x, y, z) {
    const d = Math.hypot(x - eye[0], y - eye[1], z - eye[2]) || 1;
    const dir: [number, number, number] = [(x - eye[0]) / d, (y - eye[1]) / d, (z - eye[2]) / d];
    for (let t = 2.5; t < d - 0.5; t += 2.5) if (eye[1] + dir[1] * t < height(eye[0] + dir[0] * t, eye[2] + dir[2] * t) + 0.1) return false;
    return raycastBoxes(map.index, eye, dir, d - 0.5, true) === Infinity;
  },
};
/** Bốc số giả ngẫu nhiên cố định (kết quả lặp lại được). */
function seeded(seed: number) {
  let s = seed;
  return () => ((s = (s * 16807) % 2147483647) / 2147483647);
}

describe("chọn chỗ chiến thuật", () => {
  it("chỗ nấp gần: có vật chắn thân về hướng địch, trong bán kính, đi tới được", () => {
    // Quanh một bức tường nhà: đứng phía trong, địch ở phía bên kia tường.
    const walls = map.boxes.filter((b) => b.h > 1.5 && b.y - b.h / 2 < height(b.x, b.z) + 0.3 && Math.max(b.w, b.d) > 3 && Math.min(b.w, b.d) < 0.8);
    let found = 0;
    for (const w of walls.slice(0, 60)) {
      // Pháp tuyến theo trục mỏng của khối.
      const nx = w.w < w.d ? Math.cos(w.rot) : Math.sin(w.rot);
      const nz = w.w < w.d ? -Math.sin(w.rot) : Math.cos(w.rot);
      const cx = w.x - nx * 3;
      const cz = w.z - nz * 3;
      const threat = Math.atan2(nx, nz);
      const c = coverNear(host, cx, cz, threat, 8, seeded(7));
      if (!c) continue;
      found++;
      expect(Math.hypot(c.x - cx, c.z - cz)).toBeLessThanOrEqual(8.01);
      expect(host.nav.walkable(c.x, c.z)).toBe(true);
      const y = height(c.x, c.z);
      expect(raycastBoxes(map.index, [c.x, y + 0.7, c.z], [Math.sin(threat), 0, Math.cos(threat)], 2.2)).toBeLessThan(2.2);
    }
    expect(found).toBeGreaterThan(5);
    // Không rõ hướng địch thì không chọn.
    expect(coverNear(host, walls[0]!.x, walls[0]!.z, NaN)).toBeNull();
  });

  it("chỗ súng máy: cách cờ 40–80 m, thấy được cờ, khoảng bắn trước mặt thoáng", () => {
    let found = 0;
    for (const f of map.flags ?? []) {
      const spot = mgSpot(host, f.x, f.z, Math.atan2(-f.x, -f.z), seeded(3));
      if (!spot) continue;
      found++;
      const d = Math.hypot(spot.x - f.x, spot.z - f.z);
      expect(d).toBeGreaterThanOrEqual(39.9);
      expect(d).toBeLessThanOrEqual(80.1);
      const y = height(spot.x, spot.z);
      expect(host.visible([spot.x, y + 1.1, spot.z], f.x, height(f.x, f.z) + 1.2, f.z)).toBe(true);
      expect(freeAhead(host, spot.x, y + 1.1, spot.z, Math.atan2(f.x - spot.x, f.z - spot.z), 40)).toBeGreaterThan(8);
    }
    expect(found).toBeGreaterThanOrEqual(3);
  });

  it("chỗ bắn tỉa: vành 90–200 m, cách chỗ bắn tỉa khác ≥50 m", () => {
    const f = (map.flags ?? [])[0]!;
    const first = overwatch(host, f.x, f.z, Math.atan2(-f.x, -f.z), seeded(5));
    expect(first).not.toBeNull();
    const d = Math.hypot(first!.x - f.x, first!.z - f.z);
    expect(d).toBeGreaterThanOrEqual(90);
    expect(d).toBeLessThanOrEqual(200);
    const second = overwatch(host, f.x, f.z, Math.atan2(-f.x, -f.z), seeded(9), [first!]);
    if (second) expect(Math.hypot(second.x - first!.x, second.z - first!.z)).toBeGreaterThanOrEqual(50);
  });
});
