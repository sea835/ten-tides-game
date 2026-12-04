import { describe, expect, it } from "vitest";
import { Box3, Vector3, type Matrix4 } from "three";
import { fitProp } from "./propFit.ts";

type Bounds = [number[], number[]];

/** Khung bao từng bản sao mô hình sau biến đổi (8 góc). */
function copies(bounds: Bounds, w: number, h: number, d: number) {
  const ms = fitProp(bounds, w, h, d);
  if (!ms) return null;
  const [lo, hi] = bounds;
  return ms.map((m: Matrix4) => {
    const box = new Box3();
    for (const x of [lo[0]!, hi[0]!]) for (const y of [lo[1]!, hi[1]!]) for (const z of [lo[2]!, hi[2]!]) box.expandByPoint(new Vector3(x, y, z).applyMatrix4(m));
    return box;
  });
}

const TOL = 0.03;
/** Mọi bản sao nằm trong khối ± 3 cm, không chồng lên nhau, bản thấp nhất đáy sát đáy khối. */
function check(list: Box3[], w: number, h: number, d: number) {
  const all = new Box3();
  for (const b of list) all.union(b);
  expect(all.min.x).toBeGreaterThanOrEqual(-w / 2 - TOL);
  expect(all.max.x).toBeLessThanOrEqual(w / 2 + TOL);
  expect(all.min.y).toBeGreaterThanOrEqual(-h / 2 - TOL);
  expect(all.max.y).toBeLessThanOrEqual(h / 2 + TOL);
  expect(all.min.z).toBeGreaterThanOrEqual(-d / 2 - TOL);
  expect(all.max.z).toBeLessThanOrEqual(d / 2 + TOL);
  expect(Math.abs(all.min.y + h / 2)).toBeLessThan(TOL);
  for (let i = 0; i < list.length; i++)
    for (let j = i + 1; j < list.length; j++) {
      const o = list[i]!.clone().intersect(list[j]!);
      const s = o.isEmpty() ? new Vector3() : o.getSize(new Vector3());
      expect(Math.min(s.x, s.y, s.z)).toBeLessThan(0.005);
    }
}

// Khung bao thật trong assets/out/manifest.json.
const CRATE: Bounds = [[-0.265, -0.01, -0.583], [0.265, 0.454, 0.583]];
const MILITARY: Bounds = [[-0.913, 0, -0.666], [0.902, 0.301, 0.309]];
const BARREL: Bounds = [[-0.317, 0, -0.319], [0.317, 0.93, 0.319]];
const TIRE: Bounds = [[-0.3, -0.3, -0.083], [0.3, 0.3, 0.082]];
const BARRIER: Bounds = [[-0.776, -0.003, -0.254], [0.789, 1.109, 0.188]];

describe("fitProp", () => {
  it("một bản sao khớp khối cùng hướng, đáy sát đáy, trục dài theo trục dài", () => {
    const list = copies(CRATE, 0.55, 0.5, 1.2)!;
    expect(list).toHaveLength(1);
    check(list, 0.55, 0.5, 1.2);
    expect(list[0]!.max.z - list[0]!.min.z).toBeGreaterThan(list[0]!.max.x - list[0]!.min.x);
  });

  it("xoay 90° quanh Y khi trục dài của khối là x", () => {
    const list = copies(CRATE, 1.2, 0.5, 0.55)!;
    expect(list).toHaveLength(1);
    check(list, 1.2, 0.5, 0.55);
    expect(list[0]!.max.x - list[0]!.min.x).toBeGreaterThan(list[0]!.max.z - list[0]!.min.z);
  });

  it("gốc mô hình không ở đáy (lốp đứng) vẫn đặt đáy sát đáy khối", () => {
    check(copies(TIRE, 0.6, 0.6, 0.18)!, 0.6, 0.6, 0.18);
  });

  it("khối của bản đồ (packages/content): xếp nhiều bản sao khi một bản méo quá", () => {
    for (const s of [0.9, 1, 1.2]) {
      const list = copies(CRATE, s, s, s)!;
      expect(list.length).toBeGreaterThan(1);
      check(list, s, s, s);
    }
    const mil = copies(MILITARY, 1.6, 0.8, 1)!;
    expect(mil.length).toBeGreaterThan(1);
    check(mil, 1.6, 0.8, 1);
    check(copies(BARREL, 1.1, 1.2, 1.1)!, 1.1, 1.2, 1.1);
    check(copies(BARRIER, 3, 1, 0.7)!, 3, 1, 0.7);
  });

  it("không lưới nào giữ được méo trong giới hạn thì trả null", () => {
    expect(fitProp(MILITARY, 1.6, 4, 1)).toBeNull();
    expect(fitProp(BARREL, 0.6, 0.2, 0.6)).toBeNull();
    expect(fitProp(CRATE, 0, 0.5, 1.2)).toBeNull();
  });
});
