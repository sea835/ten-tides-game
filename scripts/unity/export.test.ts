import { existsSync, readFileSync, statSync } from "node:fs";
import { join } from "node:path";
import { describe, expect, it } from "vitest";
import { DEFAULT_RES, EXPORT_MAP_IDS, MAPS_DIR, buildExport, renderedHeight, type MapMeta } from "./export.ts";
import { battleMap, navalMap, warMapById } from "../../packages/content/src/index.ts";

function sourceMap(mapId: string, seed: number) {
  if (mapId === "island") return battleMap(seed);
  if (mapId === "naval") return navalMap(seed);
  return warMapById(mapId, seed);
}

/** Đọc lại độ cao (m) từ lưới đã lượng tử hoá, nội suy song tuyến như Unity Terrain. */
function decodeAt(meta: MapMeta, heights: Uint16Array, x: number, z: number): number {
  const res = meta.heightmap.resolution;
  const fi = (x - meta.origin.x) / meta.heightmap.spacing;
  const fj = (z - meta.origin.z) / meta.heightmap.spacing;
  const i = Math.min(res - 2, Math.floor(fi));
  const j = Math.min(res - 2, Math.floor(fj));
  const u = fi - i;
  const v = fj - j;
  const at = (a: number, b: number) => meta.minHeight + (heights[b * res + a]! / 65535) * (meta.maxHeight - meta.minHeight);
  return at(i, j) * (1 - u) * (1 - v) + at(i + 1, j) * u * (1 - v) + at(i, j + 1) * (1 - u) * v + at(i + 1, j + 1) * u * v;
}

describe("export:unity", () => {
  const res = 257;
  const data = buildExport({ mapId: "frontier", seed: 1, res });
  const { meta, heights } = data;
  const decoded = (x: number, z: number) => decodeAt(meta, heights, x, z);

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

  describe.each(EXPORT_MAP_IDS.map((id) => [id]))("mọi bản đồ (%s)", (mapId) => {
    const fastRes = 129;
    const d1 = buildExport({ mapId, seed: 1, res: fastRes });

    it("mẫu nút lưới (res 129) khớp độ cao gốc trong một bậc lượng tử", () => {
      const { at } = renderedHeight(sourceMap(mapId, 1));
      for (let k = 0; k < 100; k++) {
        const i = (k * 37) % fastRes;
        const j = (k * 73) % fastRes;
        const x = d1.meta.origin.x + i * d1.meta.heightmap.spacing;
        const z = d1.meta.origin.z + j * d1.meta.heightmap.spacing;
        expect(Math.abs(decodeAt(d1.meta, d1.heights, x, z) - at(x, z))).toBeLessThanOrEqual(d1.meta.quantStep);
      }
    });

    it("địa hình và bố cục cố định không phụ thuộc seed", () => {
      const d7 = buildExport({ mapId, seed: 7, res: fastRes });
      expect(d1.meta.seedDependent.terrain).toBe(false);
      expect(Array.from(d7.heights)).toEqual(Array.from(d1.heights));
      expect(d7.placements.boxes).toEqual(d1.placements.boxes);
      expect(d7.placements.flags).toEqual(d1.placements.flags);
      expect(d7.placements.sites).toEqual(d1.placements.sites);
      expect(d7.placements.bases).toEqual(d1.placements.bases);
    });

    it("đã xuất đủ tệp seed 1 trên đĩa", () => {
      const dir = join(MAPS_DIR, `${mapId}_1`);
      expect(existsSync(join(dir, "height.r16"))).toBe(true);
      expect(existsSync(join(dir, "meta.json"))).toBe(true);
      expect(existsSync(join(dir, "placements.json"))).toBe(true);
      expect(statSync(join(dir, "height.r16")).size).toBe(DEFAULT_RES * DEFAULT_RES * 2);
      const diskMeta = JSON.parse(readFileSync(join(dir, "meta.json"), "utf8")) as MapMeta;
      expect(diskMeta.mapId).toBe(mapId);
      expect(diskMeta.seed).toBe(1);
    });
  });
});
