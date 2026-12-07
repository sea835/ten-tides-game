import { describe, expect, it } from "vitest";
import type { BattleBox, BattleMap } from "./battle.ts";
import { emplacementFits } from "./emplacements.ts";
import { WAR_MAP_LIST, warMapById } from "./warMaps.ts";

// Không khối đặc nào lơ lửng trên chiến trường: mỗi khối đặc phải chạm đất ở góc thấp nhất (≤ 0,15 m trên mặt đất thật,
// heightAt) hoặc tựa lên (chạm chuỗi) một khối đặc đã chạm đất. Đo mọi khối đặc của mọi bản đồ chiến trường, không loại trừ gì.

const FLOAT_EPS = 0.15;

function corners(b: BattleBox): [number, number, number][] {
  const cy = Math.cos(b.rot), sy = Math.sin(b.rot), cx = Math.cos(b.pitch), sx = Math.sin(b.pitch);
  const ux = [cy, 0, -sy], uy = [sy * sx, cx, cy * sx], uz = [sy * cx, -sx, cy * cx];
  const out: [number, number, number][] = [];
  for (const a of [-1, 1]) for (const c of [-1, 1]) for (const d of [-1, 1]) {
    const lu = (a * b.w) / 2, ly = (c * b.h) / 2, lv = (d * b.d) / 2;
    out.push([b.x + ux[0]! * lu + uy[0]! * ly + uz[0]! * lv, b.y + ux[1]! * lu + uy[1]! * ly + uz[1]! * lv, b.z + ux[2]! * lu + uy[2]! * ly + uz[2]! * lv]);
  }
  return out;
}

function floatingBoxes(map: BattleMap): { i: number; gap: number }[] {
  const hAt = map.world.heightAt;
  const solid: number[] = [];
  const info = new Map<number, { minX: number; maxX: number; minY: number; maxY: number; minZ: number; maxZ: number; gap: number }>();
  map.boxes.forEach((b, i) => {
    if (!b.solid || b.mat === "road" || b.mat === "sign") return;
    const c = corners(b);
    const xs = c.map((p) => p[0]), ys = c.map((p) => p[1]), zs = c.map((p) => p[2]);
    let gap: number;
    if (Math.abs(b.pitch) > 0.05) gap = Math.min(...c.map((p) => p[1] - hAt(p[0], p[2])));
    else {
      const bottom = b.y - b.h / 2;
      const pts: (readonly [number, number])[] = c.filter((p) => p[1] < b.y).map((p) => [p[0], p[2]] as const);
      const four = pts.slice(0, 4);
      pts.push([b.x, b.z]);
      // Điểm giữa cạnh: các góc đáy theo thứ tự (-,-),(-,+),(+,-),(+,+) nên cạnh là 0-1,0-2,1-3,2-3.
      for (const [p, q] of [[0, 1], [0, 2], [1, 3], [2, 3]] as const) pts.push([(four[p]![0] + four[q]![0]) / 2, (four[p]![1] + four[q]![1]) / 2]);
      gap = bottom - Math.min(...pts.map(([x, z]) => hAt(x, z)));
    }
    solid.push(i);
    info.set(i, { minX: Math.min(...xs), maxX: Math.max(...xs), minY: Math.min(...ys), maxY: Math.max(...ys), minZ: Math.min(...zs), maxZ: Math.max(...zs), gap });
  });
  const near = (a: number, b: number) => {
    const p = info.get(a)!, q = info.get(b)!;
    const e = FLOAT_EPS;
    return p.minX <= q.maxX + e && p.maxX >= q.minX - e && p.minY <= q.maxY + e && p.maxY >= q.minY - e && p.minZ <= q.maxZ + e && p.maxZ >= q.minZ - e;
  };
  const cell = 12;
  const grid = new Map<string, number[]>();
  for (const i of solid) {
    const a = info.get(i)!;
    for (let gx = Math.floor(a.minX / cell); gx <= Math.floor(a.maxX / cell); gx++) for (let gz = Math.floor(a.minZ / cell); gz <= Math.floor(a.maxZ / cell); gz++) {
      const k = `${gx},${gz}`;
      let l = grid.get(k);
      if (!l) grid.set(k, (l = []));
      l.push(i);
    }
  }
  const ok = new Set<number>();
  const queue: number[] = [];
  for (const i of solid) if (info.get(i)!.gap <= FLOAT_EPS) { ok.add(i); queue.push(i); }
  for (let h = 0; h < queue.length; h++) {
    const a = info.get(queue[h]!)!;
    for (let gx = Math.floor(a.minX / cell); gx <= Math.floor(a.maxX / cell); gx++) for (let gz = Math.floor(a.minZ / cell); gz <= Math.floor(a.maxZ / cell); gz++)
      for (const j of grid.get(`${gx},${gz}`) ?? []) if (!ok.has(j) && near(queue[h]!, j)) { ok.add(j); queue.push(j); }
  }
  return solid.filter((i) => !ok.has(i)).map((i) => ({ i, gap: info.get(i)!.gap }));
}

describe("khối đặc không lơ lửng", () => {
  for (const info of WAR_MAP_LIST)
    it(`${info.id}: mọi khối đặc chạm đất hoặc tựa lên khối chạm đất`, () => {
      const map = warMapById(info.id, 1);
      const bad = floatingBoxes(map).map(({ i, gap }) => {
        const b = map.boxes[i]!;
        return `#${i} ${b.mat} (${b.x.toFixed(1)}, ${b.y.toFixed(1)}, ${b.z.toFixed(1)}) hở ${gap.toFixed(2)} m`;
      });
      expect(bad).toEqual([]);
    });
});

describe("vũ khí cố định đã dời khỏi bao cát, mặt hồ", () => {
  for (const [id, kind, x, z] of [
    ["stalingrad", "hmg_nest", 5, 150],
    ["dienbien", "hmg_nest", 97, -14],
    ["alamein", "mortar", -110, -110],
  ] as const)
    it(`${id}: ${kind} (${x}, ${z}) đặt được ngay chỗ khai báo`, () => {
      const map = warMapById(id, 1);
      expect(map.war!.emplacements.some((e) => e.kind === kind && e.x === x && e.z === z)).toBe(true);
      expect(emplacementFits(map, kind, x, z)).toBe(true);
    });
});
