import { describe, expect, it } from "vitest";
import { floorBelow, insideBox } from "./battle.ts";
import { heliGround } from "./aircraft.ts";
import { WAR_JET, jetPark, warJetMoveOk, warJetRoll, warJetStep } from "./warJet.ts";
import type { UnitPose } from "./naval.ts";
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

describe("Lòng Chảo Điện Biên: đường băng và sân đỗ", () => {
  it("dải ±7 m quanh tim đường băng không có khối, cây, cỏ từ đầu bắc tới chân đồi phía nam", () => {
    const { x, z1 } = map.war!.airfield!;
    const bad = new Set<string>();
    // Lấy mẫu 0,5 m, khối nâng 0,2 m trên đất (bỏ sơn kẻ sát đất).
    for (let z = -80; z <= z1; z += 0.5) {
      for (let dx = -7; dx <= 7; dx += 0.5) {
        const g = w.heightAt(x + dx, z);
        for (let dy = 0.2; dy <= 12; dy += 0.4) if (insideBox(map.index, x + dx, g + dy, z, 0.25)) bad.add(`${x + dx},${z}`);
      }
    }
    expect([...bad]).toEqual([]);
    expect(w.trees.filter((t) => Math.abs(t.x - x) < 7)).toEqual([]);
    expect(w.tallGrass.filter((p) => Math.abs(p.x - x) < 7 + p.radius && p.z > -80 && p.z < z1)).toEqual([]);
  });

  it("chạy đà từ đầu bắc rồi cất cánh được trên bản đồ thật", () => {
    const park = jetPark(map, "blue", true);
    expect(park.runway).toBe(true);
    let p: UnitPose = { x: park.x, y: park.y, z: park.z, yaw: park.rotY, pitch: 0, roll: 0, speed: 0 };
    for (let k = 0, climb = 0; climb < 150; k++) {
      expect(k).toBeLessThan(600);
      let n: UnitPose;
      if (climb === 0 && p.speed < WAR_JET.liftSpeed) {
        n = warJetRoll(p, 1, 0, 1 / 30);
        n.y = heliGround(map, n.x, n.z);
      } else {
        n = warJetStep(p, park.rotY, 0.4, 1, 1 / 30);
        climb++;
      }
      expect(warJetMoveOk(map, p, n, 1 / 30)).toBe(true);
      p = n;
    }
    expect(p.y).toBeGreaterThan(park.y + 30);
  });

  it("nền công trình sân bay phẳng và không có cây", () => {
    const bases = map.boxes.filter((b) => b.part === "base" && b.mat === "concrete" && b.x < -134 && b.x > -164 && b.z > -80 && b.z < 18);
    expect(bases.length).toBeGreaterThanOrEqual(3);
    for (const b of bases) {
      for (const dx of [-4, 0, 4]) for (const dz of [-4, 0, 4]) expect(Math.abs(w.heightAt(b.x + dx, b.z + dz) - 2)).toBeLessThan(0.05);
    }
    expect(w.trees.filter((t) => t.x > -164 && t.x < -134 && t.z > -80 && t.z < 18)).toEqual([]);
  });
});
