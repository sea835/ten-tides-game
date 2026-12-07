import { describe, expect, it } from "vitest";
import { FOOT_TOE, TURN_DEADZONE, TURN_TIME, cadence, contactLen, duty, foldAngle, footPath, moveAngle, phaseRate, runBlend, springStep, strideLen, turnState, updateTurn, weightShift, type FootPath } from "./gait.ts";

describe("nhịp và sải theo tốc độ", () => {
  it("khớp người thật ở các mốc đi, chạy, nước rút", () => {
    for (const [v, perMin, stride] of [
      [1.4, 115, 0.73],
      [5.5, 175, 1.9],
      [8.6, 195, 2.65],
    ] as const) {
      expect(cadence(v) * 60).toBeCloseTo(perMin, 0);
      expect(Math.abs(strideLen(v) - stride) / stride).toBeLessThan(0.02);
    }
  });

  it("sải × nhịp = tốc độ (±2%) ở mọi tốc độ, mọi tư thế", () => {
    for (const mode of ["stand", "crouch", "prone"] as const) {
      for (let v = 0.2; v <= 16; v += 0.35) {
        expect(Math.abs(strideLen(v, mode) * cadence(v, mode) - v) / v).toBeLessThan(0.02);
        expect(phaseRate(v, mode)).toBeCloseTo(Math.PI * cadence(v, mode), 6);
      }
    }
  });

  it("nhịp tăng dần theo tốc độ, không vượt 3,6 bước/giây khi đứng", () => {
    let last = 0;
    for (let v = 0; v <= 20; v += 0.5) {
      const c = cadence(v);
      expect(c).toBeGreaterThanOrEqual(last);
      expect(c).toBeLessThanOrEqual(3.6);
      last = c;
    }
    // Ngồi xổm bước ngắn hơn nên nhanh nhịp hơn ở cùng tốc độ.
    expect(cadence(3.2, "crouch")).toBeGreaterThan(cadence(3.2));
  });

  it("đi có lúc hai chân cùng chạm, chạy có lúc bay", () => {
    expect(duty(1.4)).toBeGreaterThan(0.5);
    expect(duty(5.5)).toBeLessThan(0.5);
    expect(runBlend(1.4)).toBe(0);
    expect(runBlend(5.5)).toBe(1);
  });
});

describe("hướng đi so với hướng mặt", () => {
  it("tiến 0, sang trái +π/2, sang phải −π/2, lùi ±π", () => {
    expect(moveAngle(0, 1)).toBeCloseTo(0, 6);
    expect(moveAngle(1, 0)).toBeCloseTo(Math.PI / 2, 6);
    expect(moveAngle(-1, 0)).toBeCloseTo(-Math.PI / 2, 6);
    expect(Math.abs(moveAngle(0, -1))).toBeCloseTo(Math.PI, 6);
  });

  it("gấp góc lùi chéo về phía trước", () => {
    expect(foldAngle(Math.PI)).toBeCloseTo(0, 6);
    expect(foldAngle((3 * Math.PI) / 4)).toBeCloseTo(-Math.PI / 4, 6);
    expect(foldAngle(-Math.PI / 3)).toBeCloseTo(-Math.PI / 3, 6);
  });
});

describe("bàn chân trụ ghim trên đất", () => {
  it("điểm tì của chân trụ (gót, cả bàn, rồi mũi giày khi kiễng) đứng yên (<5 cm/s) khi thân đi đều", () => {
    const out: FootPath = { z: 0, lift: 0, toe: 0, stance: false, k: 0 };
    for (const v of [1.4, 3, 5.5, 8.6]) {
      const len = contactLen(v);
      const d = duty(v);
      const cyc = 2 / cadence(v);
      const dt = 1 / 240;
      let prev: number | null = null;
      for (let t = 0; t < cyc; t += dt) {
        footPath(t / cyc, len, d, 0.1, runBlend(v), out);
        // Điểm tì: khớp ngón (cổ chân + FOOT_TOE·cos góc kiễng); lúc gót chạm (mũi ngóc) coi như bàn phẳng.
        const world = v * t + out.z + FOOT_TOE * Math.cos(Math.max(0, out.toe));
        if (out.stance && prev !== null) expect(Math.abs(world - prev) / dt).toBeLessThan(0.05);
        prev = out.stance ? world : null;
      }
    }
  });

  it("quỹ đạo liền mạch (không giật) qua chỗ chạm đất và rời đất", () => {
    const a: FootPath = { z: 0, lift: 0, toe: 0, stance: false, k: 0 };
    const b: FootPath = { z: 0, lift: 0, toe: 0, stance: false, k: 0 };
    const d = 0.6;
    for (const u of [d, 1]) {
      footPath(u - 1e-5, 0.9, d, 0.1, 0, a);
      footPath(u + 1e-5, 0.9, d, 0.1, 0, b);
      expect(Math.abs(a.z - b.z)).toBeLessThan(1e-3);
      expect(Math.abs(a.lift - b.lift)).toBeLessThan(1e-3);
      expect(Math.abs(a.toe - b.toe)).toBeLessThan(1e-2);
    }
  });
});

describe("quay tại chỗ có bước", () => {
  it("lệch trong vùng chết thì chân đứng yên, quá thì bước xoay về đúng hướng", () => {
    const s = turnState(0);
    const o = { offset: 0, step: 0 };
    updateTurn(s, TURN_DEADZONE * 0.8, false, 0.016, o);
    expect(s.t).toBe(-1);
    expect(o.offset).toBeCloseTo(-TURN_DEADZONE * 0.8, 6);
    updateTurn(s, TURN_DEADZONE * 1.1, false, 0.016, o);
    expect(s.t).toBe(0);
    let lifted = 0;
    for (let t = 0; t < TURN_TIME + 0.1; t += 0.016) {
      updateTurn(s, TURN_DEADZONE * 1.1, false, 0.016, o);
      lifted = Math.max(lifted, Math.abs(o.step));
    }
    expect(lifted).toBeGreaterThan(0.9);
    expect(s.t).toBe(-1);
    expect(o.offset).toBeCloseTo(0, 4);
  });

  it("đang đi thì chân theo thân", () => {
    const s = turnState(0);
    const o = { offset: 0, step: 0 };
    updateTurn(s, 2, true, 0.016, o);
    expect(o.offset).toBe(0);
  });
});

describe("lò xo giật người", () => {
  it("phai về 0, không nảy mãi", () => {
    const s = { x: 0, v: 3 };
    let peak = 0;
    for (let i = 0; i < 120; i++) {
      springStep(s, 1 / 60);
      peak = Math.max(peak, Math.abs(s.x));
    }
    expect(peak).toBeGreaterThan(0.05);
    expect(Math.abs(s.x)).toBeLessThan(0.005);
  });
});

describe("đứng yên tự nhiên", () => {
  it("dồn trọng tâm nằm trong −1…1, đứng lì ở hai chân lâu hơn lúc chuyển, không lặp đều", () => {
    let held = 0;
    let lo = 0;
    let hi = 0;
    const n = 6000;
    for (let i = 0; i < n; i++) {
      const w = weightShift(i * 0.01);
      lo = Math.min(lo, w);
      hi = Math.max(hi, w);
      if (Math.abs(w) > 0.6) held++;
    }
    expect(lo).toBeGreaterThanOrEqual(-1);
    expect(hi).toBeLessThanOrEqual(1);
    expect(lo).toBeLessThan(-0.8);
    expect(hi).toBeGreaterThan(0.8);
    // Phần lớn thời gian đã dồn hẳn sang một chân (sin thuần chỉ ~40% thời gian vượt 0,6).
    expect(held / n).toBeGreaterThan(0.55);
    expect(weightShift(3)).not.toBeCloseTo(weightShift(3 + 7.5), 2);
  });
});
