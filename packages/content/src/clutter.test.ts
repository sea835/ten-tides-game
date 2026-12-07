import { describe, expect, it } from "vitest";
import { battleMap, boxAt, buildIndex, type BattleMap } from "./battle.ts";
import { CLUTTER_MAX, CLUTTER_MAX_SCALE, scatterClutter } from "./clutter.ts";
import { WAR_MAP_LIST, warMapById } from "./warMaps.ts";

const MAPS: [string, BattleMap][] = [["island", battleMap(12345)], ...WAR_MAP_LIST.map((i) => [i.id, warMapById(i.id, 7)] as [string, BattleMap])];

describe("đồ vặt rải quanh công sự (chỉ để vẽ)", () => {
  for (const [id, map] of MAPS) {
    it(`${id}: tất định, đủ số lượng, không nằm trong khối / nước / chỗ xuất phát`, () => {
      const items = scatterClutter(map);
      expect(scatterClutter(map)).toEqual(items);
      console.log(`đồ vặt ${id}: ${items.length}`);
      expect(items.length).toBeLessThanOrEqual(CLUTTER_MAX);
      expect(items.length).toBeGreaterThan(id === "island" ? 0 : 30);
      const index = buildIndex(map.boxes);
      for (const it of items) {
        expect(it.scale).toBeLessThanOrEqual(CLUTTER_MAX_SCALE);
        expect(map.world.heightAt(it.x, it.z)).toBeGreaterThan(0.8);
        for (const dy of [0.05, 0.2, 0.4]) expect(boxAt(index, it.x, it.y + dy, it.z, 0.1)).toBeNull();
        for (const f of map.flags ?? []) expect(Math.hypot(it.x - f.x, it.z - f.z)).toBeGreaterThan(4);
        for (const b of [map.war?.bases.blue, map.war?.bases.red]) if (b) expect(Math.hypot(it.x - b.x, it.z - b.z)).toBeGreaterThan(9);
      }
    });
  }

  it("seed khác thì bố trí khác", () => {
    const a = scatterClutter(warMapById("normandy", 7));
    const b = scatterClutter(warMapById("normandy", 8));
    expect(a.length).toBeGreaterThan(0);
    expect(b).not.toEqual(a);
  });
});
