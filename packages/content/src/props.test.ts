import { describe, expect, it } from "vitest";
import { PROP_IDS, battleMap, type BattleMap, type PropId } from "./battle.ts";
import { WAR_MAP_LIST, warMapById } from "./warMaps.ts";

// Khoảng kích thước khối (m) cho từng loại đồ vật: [dài, ngắn] theo phương ngang (đã sắp xếp) và cao. Client co giãn mô
// hình theo khối, nên khối lệch xa tỉ lệ thật thì mô hình méo: gắn nhãn sai cỡ là lỗi.
const SIZE: Record<PropId, { long: [number, number]; short: [number, number]; h: [number, number] }> = {
  crate: { long: [0.4, 1.3], short: [0.4, 1.3], h: [0.4, 1.3] },
  crate_military: { long: [0.8, 1.8], short: [0.4, 1.1], h: [0.3, 1.0] },
  ammo_box: { long: [0.2, 0.6], short: [0.1, 0.4], h: [0.1, 0.4] },
  barrel: { long: [0.5, 1.2], short: [0.5, 1.2], h: [0.8, 1.3] },
  tire: { long: [0.6, 1.1], short: [0.6, 1.1], h: [0.15, 0.4] },
  jerrycan: { long: [0.3, 0.5], short: [0.1, 0.25], h: [0.35, 0.55] },
  barrier: { long: [1.5, 3.5], short: [0.4, 0.9], h: [0.7, 1.2] },
};

const MAPS: [string, BattleMap][] = [["island", battleMap(12345)], ...WAR_MAP_LIST.map((i) => [i.id, warMapById(i.id, 7)] as [string, BattleMap])];

describe("nhãn đồ vật (R3.4, chỉ để vẽ)", () => {
  for (const [id, map] of MAPS) {
    it(`${id}: nhãn hợp lệ, cỡ khối hợp loại`, () => {
      const count: Partial<Record<PropId, number>> = {};
      for (const b of map.boxes) {
        if (!b.prop) continue;
        expect(PROP_IDS).toContain(b.prop);
        const s = SIZE[b.prop];
        const [long, short] = b.w >= b.d ? [b.w, b.d] : [b.d, b.w];
        const ok = long >= s.long[0] && long <= s.long[1] && short >= s.short[0] && short <= s.short[1] && b.h >= s.h[0] && b.h <= s.h[1];
        expect(ok, `${b.prop} ${b.w}x${b.h}x${b.d}`).toBe(true);
        // Đồ vật làm chỗ nấp: vẫn chặn đạn, không nghiêng.
        expect(b.solid).toBe(true);
        expect(b.pitch).toBe(0);
        count[b.prop] = (count[b.prop] ?? 0) + 1;
      }
      console.log(`đồ vật ${id}:`, JSON.stringify(count));
      // Mọi chiến trường đều có hòm đạn dã chiến; nhà nhiều tầng có thùng gỗ.
      if (map.layout === "war") expect(count.crate_military ?? 0).toBeGreaterThan(0);
      expect(count.crate ?? 0).toBeGreaterThan(0);
    });
  }

  it("các loại đã gắn đều xuất hiện", () => {
    const total = new Set(MAPS.flatMap(([, m]) => m.boxes.map((b) => b.prop)));
    for (const p of ["crate", "crate_military", "barrel", "barrier"] as const) expect(total.has(p), p).toBe(true);
  });
});
