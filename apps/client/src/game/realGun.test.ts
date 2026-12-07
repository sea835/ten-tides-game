import { existsSync, readFileSync } from "node:fs";
import { describe, expect, it } from "vitest";
import { anchorsFit, muzzleFits, sightFits } from "./realGunFit.ts";

// Số thủ tục (GunModel.tsx, GUNS: muzzle, sight; mặt ray = sight - 0.012 như railMount). GunModel kéo theo module chỉ chạy
// trong trình duyệt nên không import được ở đây.
type V3 = [number, number, number];
const GUNS: Record<string, { model: string; muzzle: V3; sight: number }> = {
  akm: { model: "gun_akm", muzzle: [0, 0.09, 0.68], sight: 0.145 },
  m416: { model: "gun_m416", muzzle: [0, 0.105, 0.565], sight: 0.172 },
  p92: { model: "gun_p92", muzzle: [0, 0.075, 0.165], sight: 0.094 },
  awm: { model: "gun_awm", muzzle: [0, 0.1, 0.78], sight: 0.16 },
  ump45: { model: "gun_ump45", muzzle: [0, 0.095, 0.35], sight: 0.165 },
  scar: { model: "gun_scar", muzzle: [0, 0.1, 0.51], sight: 0.178 },
  deagle: { model: "gun_deagle", muzzle: [0, 0.085, 0.215], sight: 0.108 },
  minigun: { model: "gun_minigun", muzzle: [0, 0.08, 0.78], sight: 0.2 },
  sks: { model: "gun_sks", muzzle: [0, 0.095, 0.66], sight: 0.13 },
  vector: { model: "gun_vector", muzzle: [0, 0.095, 0.355], sight: 0.16 },
};
const rail = (sight: number) => sight - 0.012;
const manifest = new URL("../../../../assets/out/manifest.json", import.meta.url);

describe("mô hình súng thật khớp số đo thủ tục", () => {
  const { muzzle: M, sight: S } = GUNS.akm!;
  it("nhận khi đầu nòng, đường ngắm trùng; từ chối khi lệch hoặc thiếu điểm gắn", () => {
    const sight: V3 = [0, S, 0.6];
    expect(anchorsFit({ muzzle: M, sight }, M, S, rail(S))).toBe(true);
    expect(anchorsFit({ muzzle: [0, 0.09, 0.7], sight }, M, S, rail(S))).toBe(false);
    expect(anchorsFit({ muzzle: M, sight: [0, S + 0.005, 0.6] }, M, S, rail(S))).toBe(false);
    expect(anchorsFit({ muzzle: M }, M, S, rail(S))).toBe(false);
  });

  it("mặt ray (nếu có) phải đúng chỗ đặt ống ngắm", () => {
    const sight: V3 = [0, S, 0.6];
    expect(anchorsFit({ muzzle: M, sight, rail: [0, rail(S), 0.2] }, M, S, rail(S))).toBe(true);
    expect(anchorsFit({ muzzle: M, sight, rail: [0, rail(S) - 0.01, 0.2] }, M, S, rail(S))).toBe(false);
  });

  // Manifest là sản phẩm của `pnpm assets` (không nằm trong git): có thì kiểm luôn số đo thật của các mô hình đã dựng.
  it.runIf(existsSync(manifest))("các mô hình súng trong manifest khớp số thủ tục", () => {
    const models = JSON.parse(readFileSync(manifest, "utf8")).models;
    for (const [id, g] of Object.entries(GUNS)) {
      if (!models[g.model]) continue; // thiếu tệp .blend lúc dựng: build bỏ qua mô hình đó
      expect(anchorsFit(models[g.model].anchors, g.muzzle, g.sight, rail(g.sight)), id).toBe(true);
    }
  });
});

// Số thủ tục của ống ngắm (GunModel.tsx: opticHeight, REAL_SIGHTS.glassZ).
const SIGHTS: Record<string, { model: string; optic: number; glassZ?: number }> = {
  reddot: { model: "gun_att_reddot", optic: 0.024, glassZ: 0.018 },
  holo: { model: "gun_att_holo", optic: 0.028, glassZ: 0.03 },
  x2: { model: "gun_att_x2", optic: 0.032 },
  x4: { model: "gun_att_x4", optic: 0.036 },
  x8: { model: "gun_att_x8", optic: 0.04 },
  x15: { model: "gun_att_x15", optic: 0.044 },
  x20: { model: "gun_att_x20", optic: 0.048 },
};

describe("mô hình ống ngắm thật khớp tâm ống thủ tục", () => {
  it("nhận khi tâm kính đúng độ cao và chỗ; từ chối khi lệch hoặc thiếu điểm gắn", () => {
    expect(sightFits({ lens: [0, 0.024, 0.018] }, 0.024, 0.018)).toBe(true);
    expect(sightFits({ lens: [0, 0.027, 0.018] }, 0.024, 0.018)).toBe(false);
    expect(sightFits({ lens: [0, 0.024, 0.025] }, 0.024, 0.018)).toBe(false);
    expect(sightFits({ lens: [0.004, 0.024, 0] }, 0.024)).toBe(false);
    expect(sightFits({}, 0.024)).toBe(false);
  });

  it("đầu nòng: đầu trước đúng độ dài thủ tục (0,055 m) trên trục nòng", () => {
    expect(muzzleFits({ tip: [0, 0, 0.055] }, 0.055)).toBe(true);
    expect(muzzleFits({ tip: [0, 0, 0.07] }, 0.055)).toBe(false);
    expect(muzzleFits({ tip: [0, 0.005, 0.055] }, 0.055)).toBe(false);
    expect(muzzleFits({}, 0.055)).toBe(false);
  });

  it.runIf(existsSync(manifest))("các đầu nòng trong manifest khớp số thủ tục", () => {
    const models = JSON.parse(readFileSync(manifest, "utf8")).models;
    for (const id of ["gun_att_comp", "gun_att_flashhider"]) if (models[id]) expect(muzzleFits(models[id].anchors, 0.055), id).toBe(true);
  });

  it.runIf(existsSync(manifest))("các mô hình ống ngắm trong manifest khớp số thủ tục", () => {
    const models = JSON.parse(readFileSync(manifest, "utf8")).models;
    for (const [id, g] of Object.entries(SIGHTS)) {
      if (!models[g.model]) continue;
      expect(sightFits(models[g.model].anchors, g.optic, g.glassZ), id).toBe(true);
    }
  });
});
