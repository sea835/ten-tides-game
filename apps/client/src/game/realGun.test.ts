import { existsSync, readFileSync } from "node:fs";
import { describe, expect, it } from "vitest";
import { anchorsFit } from "./realGunFit.ts";

// Số thủ tục của AKM (GunModel.tsx, GUNS.akm: muzzle, sight). GunModel kéo theo module chỉ chạy trong trình duyệt nên
// không import được ở đây.
const MUZZLE: [number, number, number] = [0, 0.09, 0.68];
const SIGHT = 0.145;

describe("mô hình súng thật khớp số đo thủ tục", () => {
  it("nhận khi đầu nòng, đường ngắm trùng; từ chối khi lệch hoặc thiếu điểm gắn", () => {
    const sight: [number, number, number] = [0, SIGHT, 0.6];
    expect(anchorsFit({ muzzle: MUZZLE, sight }, MUZZLE, SIGHT)).toBe(true);
    expect(anchorsFit({ muzzle: [0, 0.09, 0.7], sight }, MUZZLE, SIGHT)).toBe(false);
    expect(anchorsFit({ muzzle: MUZZLE, sight: [0, SIGHT + 0.005, 0.6] }, MUZZLE, SIGHT)).toBe(false);
    expect(anchorsFit({ muzzle: MUZZLE }, MUZZLE, SIGHT)).toBe(false);
  });

  // Manifest là sản phẩm của `pnpm assets` (không nằm trong git): có thì kiểm luôn số đo thật của mô hình đã dựng.
  const manifest = new URL("../../../../assets/out/manifest.json", import.meta.url);
  it.runIf(existsSync(manifest))("gun_akm trong manifest khớp akm", () => {
    const m = JSON.parse(readFileSync(manifest, "utf8")).models.gun_akm;
    expect(anchorsFit(m.anchors, MUZZLE, SIGHT)).toBe(true);
  });
});
