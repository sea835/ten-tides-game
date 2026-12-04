import { describe, expect, it } from "vitest";
import { FOOT_L, HEAD, HIP_L, KNEE_L, MAX_SIMS, POINTS, acquireSim, activeSims, makeRagdoll, releaseSim, settleRagdoll, stepRagdoll } from "./ragdoll.ts";

/** Người đứng thẳng ở gốc toạ độ, nhìn theo +z (+x là bên trái), đúng thứ tự 13 điểm. */
const STAND = [
  [0, 1.67, 0.02], // đầu
  [0, 1.52, 0], // cổ
  [0, 0.93, 0], // hông
  [0.195, 1.44, 0], // vai trái
  [-0.195, 1.44, 0], // vai phải
  [0.22, 0.9, 0.05], // tay trái
  [-0.22, 0.9, 0.05], // tay phải
  [0.095, 0.93, 0], // khớp hông trái
  [-0.095, 0.93, 0], // khớp hông phải
  [0.095, 0.5, 0.01], // gối trái
  [-0.095, 0.5, 0.01], // gối phải
  [0.095, 0.09, 0], // cổ chân trái
  [-0.095, 0.09, 0], // cổ chân phải
].flat();
const BUILD = { thigh: 0.43, shin: 0.41, arm: 0.55 };
const FLAT = { x: 0, y: 0, z: 0, nx: 0, ny: 1, nz: 0 };

describe("ngã khi chết (verlet)", () => {
  it("ngã xuống nằm trên đất, giữ ràng buộc, rồi nằm yên", () => {
    const r = makeRagdoll(STAND, 0, 0, -1.5, BUILD, FLAT);
    expect(acquireSim(r)).toBe(true);
    let t = 0;
    while (!r.sleeping && t < 8) {
      stepRagdoll(r, 1 / 60);
      t += 1 / 60;
    }
    expect(r.sleeping).toBe(true);
    expect(t).toBeLessThan(6);
    // Nằm xuống: đầu sát đất, không điểm nào chui xuống đất.
    expect(r.p[HEAD * 3 + 1]!).toBeLessThan(0.35);
    for (let i = 0; i < POINTS; i++) expect(r.p[i * 3 + 1]!).toBeGreaterThan(0.02);
    // Đùi, cẳng chân giữ đúng độ dài (±3 cm).
    const d = (a: number, b: number) => Math.hypot(r.p[a * 3]! - r.p[b * 3]!, r.p[a * 3 + 1]! - r.p[b * 3 + 1]!, r.p[a * 3 + 2]! - r.p[b * 3 + 2]!);
    expect(Math.abs(d(HIP_L, KNEE_L) - BUILD.thigh)).toBeLessThan(0.03);
    expect(Math.abs(d(KNEE_L, FOOT_L) - BUILD.shin)).toBeLessThan(0.03);
    // Ngủ thì đã trả chỗ mô phỏng.
    expect(r.slot).toBe(false);
  });

  it("giới hạn số xác mô phỏng cùng lúc; hết chỗ thì giải ngay cho nằm yên", () => {
    const base = activeSims();
    const held = Array.from({ length: MAX_SIMS }, () => makeRagdoll(STAND, 0, 0, 0, BUILD, FLAT)).filter((r) => acquireSim(r));
    expect(activeSims()).toBe(MAX_SIMS);
    const extra = makeRagdoll(STAND, 0, 0, 0, BUILD, FLAT);
    expect(acquireSim(extra)).toBe(false);
    settleRagdoll(extra);
    expect(extra.sleeping).toBe(true);
    expect(extra.p[HEAD * 3 + 1]!).toBeLessThan(0.5);
    held.forEach(releaseSim);
    expect(activeSims()).toBe(base);
  });
});
