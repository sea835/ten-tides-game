import { describe, expect, it } from "vitest";
import { assetUrl, parseManifest, pickTier } from "./assetManifest.ts";

const tier = (n: string) => ({ color: `${n}-c.ktx2`, normal: `${n}-n.ktx2`, orm: `${n}-o.ktx2`, bytes: 10 });

describe("manifest tài nguyên", () => {
  it("nhận manifest đúng, bỏ mục hỏng thay vì bỏ cả tệp", () => {
    const m = parseManifest({
      version: 1,
      textures: { concrete: { tiers: { "1k": tier("a"), "2k": { color: "x" } }, meters: 2.7 }, odd: { tiers: { "1k": tier("o") }, meters: -1 }, broken: { tiers: {} } },
      models: {
        crate: { file: "crate.glb", bytes: 5, triangles: 100, bounds: [[0, 0, 0], [1, 1, 1]], anchors: { top: [0, 1, 0], bad: [1] } },
        nobounds: { file: "x.glb", bytes: 1, triangles: 1 },
      },
    });
    expect(m).not.toBeNull();
    expect(Object.keys(m!.textures)).toEqual(["concrete", "odd"]);
    expect(m!.textures.concrete!.meters).toBe(2.7);
    expect(m!.textures.odd!.meters).toBeUndefined();
    expect(m!.textures.concrete!.tiers["2k"]).toBeUndefined();
    expect(Object.keys(m!.models)).toEqual(["crate"]);
    expect(m!.models.crate!.anchors).toEqual({ top: [0, 1, 0] });
  });

  it("từ chối sai phiên bản, sai kiểu, đường dẫn leo thư mục", () => {
    expect(parseManifest(null)).toBeNull();
    expect(parseManifest({ version: 2, textures: {}, models: {} })).toBeNull();
    const m = parseManifest({ version: 1, textures: { t: { tiers: { "1k": { ...tier("a"), color: "../secret" } } } }, models: {} });
    expect(m!.textures).toEqual({});
  });

  it("chọn mức gần nhất có sẵn; off thì không dùng", () => {
    const both = { "1k": tier("a"), "2k": tier("b") };
    expect(pickTier("2k", both)!.color).toBe("b-c.ktx2");
    expect(pickTier("1k", both)!.color).toBe("a-c.ktx2");
    expect(pickTier("2k", { "1k": tier("a") })!.color).toBe("a-c.ktx2");
    expect(pickTier("1k", { "2k": tier("b") })!.color).toBe("b-c.ktx2");
    expect(pickTier("off", both)).toBeNull();
    expect(pickTier("1k", {})).toBeNull();
  });

  it("sprites: tuỳ chọn, bỏ ô hỏng, bỏ tấm không còn ô nào", () => {
    expect(parseManifest({ version: 1, textures: {}, models: {} })!.sprites).toEqual({});
    const m = parseManifest({
      version: 1,
      textures: {},
      models: {},
      sprites: { leaves: { file: "sprites/leaves.webp", bytes: 9, rects: [[0, 0, 256, 100], [1, 2], [0, 0, 0, 5]] }, empty: { file: "e.webp", bytes: 1, rects: [[1]] }, up: { file: "../x.webp", bytes: 1, rects: [[0, 0, 1, 1]] } },
    });
    expect(Object.keys(m!.sprites)).toEqual(["leaves"]);
    expect(m!.sprites.leaves!.rects).toEqual([[0, 0, 256, 100]]);
  });

  it("ghép đường dẫn", () => {
    expect(assetUrl("/assets/", "tex/a.ktx2")).toBe("/assets/tex/a.ktx2");
    expect(assetUrl("https://cdn.example/x", "a.glb")).toBe("https://cdn.example/x/a.glb");
  });
});
