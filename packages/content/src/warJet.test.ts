import { describe, expect, it } from "vitest";
import { buildIndex } from "./battle.ts";
import { mapForMode } from "./warMaps.ts";
import { WAR_JET, jetEntry, jetPark, warJetBlocked, warJetMoveOk, warJetRoll, warJetStep } from "./warJet.ts";
import { heliGround } from "./aircraft.ts";
import type { UnitPose } from "./naval.ts";

describe("máy bay phản lực chiến trường", () => {
  const map = mapForMode("war", 1, "dienbien");

  // Bản đồ phẳng giả: đường băng Điện Biên còn xác C-47 và dốc gỗ nằm trên đó, dọn ở chặng luật (kèm test bản đồ thật).
  it("chạy đà từ đầu đường băng rồi cất cánh, không chúi mũi", () => {
    const flat = { world: { heightAt: () => 2, trees: [] }, index: buildIndex([]), war: { airfield: { flag: "e", x: 0, z0: -140, z1: 100 } } } as any;
    const park = jetPark(flat, "blue", true);
    expect(park.runway).toBe(true);
    let p: UnitPose = { x: park.x, y: park.y, z: park.z, yaw: park.rotY, pitch: 0, roll: 0, speed: 0 };
    while (p.speed < WAR_JET.liftSpeed) {
      const n = warJetRoll(p, 1, 0, 1 / 30);
      n.y = heliGround(flat, n.x, n.z);
      expect(warJetMoveOk(flat, p, n, 1 / 30)).toBe(true);
      p = n;
    }
    for (let k = 0; k < 90; k++) {
      const n = warJetStep(p, park.rotY, 0.4, 1, 1 / 30);
      expect(n.y).toBeGreaterThanOrEqual(p.y - 1e-9);
      expect(warJetMoveOk(flat, p, n, 1 / 30)).toBe(true);
      p = n;
    }
    expect(p.y).toBeGreaterThan(park.y + 15);
  });

  it("đường băng vướng vật cản thì đỗ cạnh sân trực thăng", () => {
    const box = { x: 0, y: 3, z: 20, w: 30, h: 2, d: 2, rot: 0, pitch: 0, mat: "metal", solid: true };
    const pad = { x: 40, y: 2, z: 0, rotY: 0 };
    const blocked = { world: { heightAt: () => 2, trees: [] }, index: buildIndex([box as any]), war: { airfield: { flag: "e", x: 0, z0: -140, z1: 100 }, helipads: { blue: pad } } } as any;
    expect(jetPark(blocked, "blue", true).runway).toBe(false);
  });

  it("kẹp trần bay", () => {
    let p: UnitPose = { x: 0, y: 250, z: 0, yaw: 0, pitch: 0, roll: 0, speed: 100 };
    for (let k = 0; k < 90; k++) p = warJetStep(p, 0, 1, 1, 1 / 30);
    expect(p.y).toBeLessThanOrEqual(WAR_JET.ceiling);
  });

  it("không giữ sân bay thì đỗ cạnh sân trực thăng, vào trận từ rìa phía nhà", () => {
    for (const team of ["blue", "red"] as const) {
      const park = jetPark(map, team, false);
      expect(park.runway).toBe(false);
      expect(warJetBlocked(map, park.x, park.y, park.z)).toBe(false);
      const e = jetEntry(map, team);
      expect(e.x * map.war!.bases[team].x).toBeGreaterThan(0);
      expect(Math.hypot(e.x, e.z)).toBeCloseTo(WAR_JET.entry.range);
      expect(warJetBlocked(map, e.x, e.y, e.z)).toBe(false);
      expect(e.y).toBeGreaterThan(heliGround(map, e.x, e.z) + 30);
    }
  });
});
