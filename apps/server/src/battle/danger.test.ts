import { describe, expect, it } from "vitest";
import { deckTop, mapForMode } from "@tentides/content";
import { DANGER_CELL, DangerMap, Openness } from "./danger.ts";
import { NavGrid } from "./nav.ts";

describe("bản đồ nguy hiểm của đội", () => {
  it("cộng chỗ chết, dọc đường đạn; phai ×0,97 mỗi giây (nửa đời ~23 s)", () => {
    const d = new DangerMap(240);
    d.add(10, 10, 1);
    expect(d.at(10, 10)).toBe(1);
    expect(d.at(10 + DANGER_CELL * 2, 10)).toBe(0);
    d.line(0, 50, 60, 50, 0.5);
    for (let x = 0; x <= 60; x += DANGER_CELL) expect(d.at(x, 50)).toBeCloseTo(0.5);
    expect(d.lineMax(0, 0, 20, 20)).toBeCloseTo(1);
    for (let t = 0; t < 23; t++) d.fade(1);
    expect(d.at(10, 10)).toBeGreaterThan(0.45);
    expect(d.at(10, 10)).toBeLessThan(0.55);
    // Có trần: cả chục lần thấy một chỗ không đẩy lên vô hạn.
    for (let k = 0; k < 100; k++) d.add(-30, -30, 0.3);
    expect(d.at(-30, -30)).toBeLessThanOrEqual(4);
  });

  it("đường đi tránh vùng nguy hiểm khi có đường vòng", () => {
    const map = mapForMode("war", 99);
    const height = (x: number, z: number) => Math.max(map.world.heightAt(x, z), deckTop(map.index, x, z));
    const nav = new NavGrid(map, height);
    // Tìm một khoảng trống bằng phẳng 60 m để thử: đi thẳng được từ A tới B.
    let a: { x: number; z: number } | null = null;
    for (let x = -150; x < 100 && !a; x += 13)
      for (let z = -150; z < 150 && !a; z += 11) if (nav.clearLine(x, z, x + 60, z) && nav.clearLine(x + 30, z - 25, x + 30, z + 25)) a = { x, z };
    expect(a).not.toBeNull();
    const { x, z } = a!;
    const danger = new DangerMap(map.half ?? 240);
    for (let dx = 20; dx <= 40; dx += 3) for (let dz = -6; dz <= 6; dz += 3) danger.add(x + dx, z + dz, 2);
    const cost = (px: number, pz: number) => 1 + 3 * Math.min(2, danger.at(px, pz));
    const plain = nav.findPath(x, z, x + 60, z, 8000)!;
    const safe = nav.findPath(x, z, x + 60, z, 8000, cost)!;
    const worst = (path: { x: number; z: number }[]) => {
      let m = 0;
      let px = x;
      let pz = z;
      for (const p of path) {
        m = Math.max(m, danger.lineMax(px, pz, p.x, p.z));
        px = p.x;
        pz = p.z;
      }
      return m;
    };
    expect(worst(plain)).toBeGreaterThan(1);
    expect(worst(safe)).toBeLessThan(worst(plain));
    expect(safe[safe.length - 1]!.x).toBeCloseTo(x + 60, 0);
  });

  it("lưới bãi trống: sát nhà rẻ, giữa đồng trống đắt", () => {
    const map = mapForMode("war", 99);
    const open = new Openness(map);
    const wall = map.boxes.find((b) => b.part === "wall" && b.h > 2.5)!;
    expect(open.coverDist(wall.x, wall.z)).toBeLessThan(5);
    expect(open.at(wall.x, wall.z)).toBe(0.8);
    let far = 0;
    for (let x = -200; x < 200; x += 6) for (let z = -200; z < 200; z += 6) if (open.at(x, z) === 1.4) far++;
    expect(far).toBeGreaterThan(0);
  });
});
