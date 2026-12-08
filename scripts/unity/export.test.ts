import { describe, expect, it } from "vitest";
import { buildExport, renderedHeight } from "./export.ts";
import { warMapById } from "../../packages/content/src/index.ts";

describe("export:unity", () => {
  const res = 257;
  const data = buildExport({ mapId: "frontier", seed: 1, res });
  const { meta, heights } = data;

  /** Đọc lại độ cao (m) từ lưới đã lượng tử hoá, nội suy song tuyến như Unity Terrain. */
  function decoded(x: number, z: number): number {
    const fi = (x - meta.origin.x) / meta.heightmap.spacing;
    const fj = (z - meta.origin.z) / meta.heightmap.spacing;
    const i = Math.min(res - 2, Math.floor(fi));
    const j = Math.min(res - 2, Math.floor(fj));
    const u = fi - i;
    const v = fj - j;
    const at = (a: number, b: number) => meta.minHeight + (heights[b * res + a]! / 65535) * (meta.maxHeight - meta.minHeight);
    return at(i, j) * (1 - u) * (1 - v) + at(i + 1, j) * u * (1 - v) + at(i, j + 1) * (1 - u) * v + at(i + 1, j + 1) * u * v;
  }

  it("mẫu đúng nút lưới khớp độ cao client vẽ trong một bậc lượng tử", () => {
    const { at } = renderedHeight(warMapById("frontier", 1));
    for (let k = 0; k < 50; k++) {
      const i = (k * 37) % res;
      const j = (k * 91) % res;
      const x = meta.origin.x + i * meta.heightmap.spacing;
      const z = meta.origin.z + j * meta.heightmap.spacing;
      expect(Math.abs(decoded(x, z) - at(x, z))).toBeLessThanOrEqual(meta.quantStep);
    }
  });

  it("giữa các nút: sai số chỉ do lưới thưa, trung vị dưới 0,5 m", () => {
    const { at } = renderedHeight(warMapById("frontier", 1));
    const errs: number[] = [];
    for (let k = 0; k < 400; k++) {
      const x = -meta.half + ((k * 0.6180339) % 1) * meta.size.x;
      const z = -meta.half + ((k * 0.4142135) % 1) * meta.size.z;
      errs.push(Math.abs(decoded(x, z) - at(x, z)));
    }
    errs.sort((a, b) => a - b);
    expect(errs[errs.length >> 1]!).toBeLessThan(0.5);
  });

  it("đúng khẳng định seedDependent: địa hình, nhà, cờ giống nhau giữa hai seed", () => {
    const other = buildExport({ mapId: "frontier", seed: 7, res });
    expect(meta.seedDependent.terrain).toBe(false);
    expect(Array.from(other.heights)).toEqual(Array.from(heights));
    expect(other.placements.boxes).toEqual(data.placements.boxes);
    expect(other.placements.flags).toEqual(data.placements.flags);
  });

  it("từ chối độ phân giải không phải 2^n+1", () => {
    expect(() => buildExport({ mapId: "frontier", seed: 1, res: 1000 })).toThrow();
  });
});
