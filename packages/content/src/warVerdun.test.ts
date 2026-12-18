import { describe, expect, it } from "vitest";
import { floorBelow } from "./battle.ts";
import { boatFits, vehicleFits } from "./vehicles.ts";
import { polyDist } from "./warKit.ts";
import { warMapById } from "./warMaps.ts";
import { BRIDGE_X, FORDS, RIVER, RIVER_BED, TRENCHES, VERDUN, riverZ, verdunRoute } from "./warVerdun.ts";

// Địa ngục Verdun: kiểm sông Meuse sâu cho thuyền chạy, hai khúc cạn lội qua, cầu gỗ, bến thuyền, chiến hào né sông và dẫn đường qua sông.
const map = warMapById("verdun", 7);
const w = map.world;

describe("Địa ngục Verdun: sông Meuse cho thuyền chạy", () => {
  it("lòng sông sâu ≤ -2,2 m ở 3 điểm, khúc cạn trong [-0,9, -0,5] m, mặt cầu gỗ > 2 m", () => {
    for (const x of [-200, 0, 100, 200]) expect(w.heightAt(x, riverZ(x))).toBeLessThanOrEqual(-2.2);
    for (const f of FORDS) {
      const h = w.heightAt(f.x, riverZ(f.x));
      expect(h).toBeLessThanOrEqual(-0.5);
      expect(h).toBeGreaterThanOrEqual(-0.9);
    }
    expect(floorBelow(map, BRIDGE_X, 12, riverZ(BRIDGE_X))).toBeGreaterThan(2);
  });

  it("thuyền tuần tra nằm lọt trên sông cả đoạn tây lẫn đoạn đông", () => {
    const fitsAlong = (x0: number, x1: number) => {
      for (let x = x0; x <= x1; x += 4) {
        const z = riverZ(x);
        const rot = Math.atan2(4, riverZ(x + 2) - riverZ(x - 2));
        if (boatFits(map, x, z, rot) && vehicleFits("boat", map, x, z, rot)) return true;
      }
      return false;
    };
    expect(fitsAlong(-250, -150)).toBe(true);
    expect(fitsAlong(150, 250)).toBe(true);
  });

  it("có 2 bến thuyền, mỗi bến trong vòng 20 m tới điểm đặt được thuyền", () => {
    expect(VERDUN.harbors).toHaveLength(2);
    for (const h of VERDUN.harbors!) {
      expect(w.regionAt(h.x, h.z)).toBe("Bến thuyền");
      let ok = false;
      for (let dx = -20; dx <= 20 && !ok; dx += 2)
        for (let dz = -20; dz <= 20 && !ok; dz += 2) {
          if (Math.hypot(dx, dz) > 20) continue;
          for (let a = 0; a < 8 && !ok; a++) ok = boatFits(map, h.x + dx, h.z + dz, (a * Math.PI) / 4);
        }
      expect(ok).toBe(true);
    }
  });

  it("không có điểm chiến hào nào nằm trong lòng sông", () => {
    for (const t of TRENCHES) {
      for (const [tx, tz] of t.pts) expect(polyDist(RIVER, tx, tz)).toBeGreaterThanOrEqual(RIVER_BED);
    }
  });

  it("dẫn đường qua sông từ nam sang bắc chọn điểm gần cầu hoặc khúc cạn", () => {
    const crossings = [BRIDGE_X, ...FORDS.map((f) => f.x)];
    const wp = verdunRoute(0, -100, 0, 200);
    expect(crossings.some((cx) => Math.abs(wp.x - cx) < 10)).toBe(true);
  });
});
