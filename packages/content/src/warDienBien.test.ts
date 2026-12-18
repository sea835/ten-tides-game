import { describe, expect, it } from "vitest";
import { floorBelow } from "./battle.ts";
import { boatFits, vehicleFits } from "./vehicles.ts";
import { DIENBIEN, FORDS, dienBienRoute, riverX } from "./warDienBien.ts";
import { warMapById } from "./warMaps.ts";

// Lòng Chảo Điện Biên: kiểm sông Nậm Rốm sâu cho thuyền chạy, hai khúc cạn lội qua, bến thuyền và dẫn đường qua sông.
const map = warMapById("dienbien", 7);
const w = map.world;

describe("Lòng Chảo Điện Biên: sông Nậm Rốm cho thuyền chạy", () => {
  it("lòng sông sâu ≤ -2,2 m ở hai đầu, khúc cạn trong [-0,9, -0,5] m, mặt cầu Mường Thanh > 2 m", () => {
    for (const z of [200, -260]) expect(w.heightAt(riverX(z), z)).toBeLessThanOrEqual(-2.2);
    for (const f of FORDS) {
      const h = w.heightAt(riverX(f.z), f.z);
      expect(h).toBeLessThanOrEqual(-0.5);
      expect(h).toBeGreaterThanOrEqual(-0.9);
    }
    expect(floorBelow(map, riverX(-40), 10, -40)).toBeGreaterThan(2);
  });

  it("thuyền tuần tra nằm lọt trên sông cả đoạn bắc lẫn đoạn nam", () => {
    const fitsAlong = (z0: number, z1: number) => {
      for (let z = z0; z <= z1; z += 4) {
        const x = riverX(z);
        const rot = Math.atan2(riverX(z + 2) - riverX(z - 2), 4);
        if (boatFits(map, x, z, rot) && vehicleFits("boat", map, x, z, rot)) return true;
      }
      return false;
    };
    expect(fitsAlong(150, 300)).toBe(true);
    expect(fitsAlong(-320, -200)).toBe(true);
  });

  it("có 2 bến thuyền, mỗi bến trong vòng 20 m tới điểm đặt được thuyền", () => {
    expect(DIENBIEN.harbors).toHaveLength(2);
    for (const h of DIENBIEN.harbors!) {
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

  it("dẫn đường qua sông từ tây sang đông chọn điểm gần cầu hoặc khúc cạn", () => {
    const crossings = [-40, ...FORDS.map((f) => f.z)];
    for (const [x, z, tx, tz] of [
      [-100, 100, 120, 100],
      [-100, -40, 120, -40],
      [-100, -155, 120, -155],
    ] as const) {
      const wp = dienBienRoute(x, z, tx, tz);
      expect(crossings.some((cz) => Math.abs(wp.z - cz) < 10)).toBe(true);
    }
  });
});
