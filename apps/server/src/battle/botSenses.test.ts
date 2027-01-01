import { describe, expect, it } from "vitest";
import { SENSE, estimateSource, hearsSteps, inCone, mateWithin, newReflex, phaseOf, reactDelay, startle, stealthOf, stepReflex, surpriseDelay, zeroFactor, ZERO } from "./botSenses.ts";

// Giác quan của máy: nghe ra hướng nhưng không biết chỗ thật, phản xạ khi đạn sát, thời gian phản ứng như người.

/** Rand tất định: dãy giả ngẫu nhiên đều trong (0,1). */
function rng(seed: number) {
  let a = seed >>> 0;
  return () => {
    a = (a + 0x6d2b79f5) >>> 0;
    let t = a;
    t = Math.imul(t ^ (t >>> 15), t | 1);
    t ^= t + Math.imul(t ^ (t >>> 7), t | 61);
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

const meanErr = (d: number, quiet: boolean) => {
  const r = rng(7);
  let sum = 0;
  const n = 400;
  for (let k = 0; k < n; k++) {
    const e = estimateSource(0, 0, d, 0, quiet, r);
    sum += Math.hypot(e.x - d, e.z);
  }
  return sum / n;
};

describe("nghe tiếng súng", () => {
  it("ước lượng không trùng chỗ thật, sai số tăng theo khoảng cách", () => {
    const near = meanErr(20, false);
    const far = meanErr(120, false);
    expect(near).toBeGreaterThan(0.5);
    expect(far).toBeGreaterThan(near * 2);
    // Vẫn đúng hướng đại khái: không lệch cả trăm mét ở 120 m.
    expect(far).toBeLessThan(60);
  });

  it("giảm thanh thì khó định hướng hơn (sai số lớn hơn)", () => {
    expect(meanErr(80, true)).toBeGreaterThan(meanErr(80, false) * 1.4);
  });

  it("không bao giờ cho đúng toạ độ kẻ bắn", () => {
    const r = rng(3);
    for (let k = 0; k < 200; k++) {
      const e = estimateSource(5, -3, 70, 40, false, r);
      expect(e.x === 70 && e.z === 40).toBe(false);
    }
  });
});

describe("tiếng bước chân", () => {
  it("chạy gần ≤15 m nghe được, xa hơn hay ngồi / nằm / đứng yên thì không", () => {
    const run = { moving: true, crouching: false, prone: false };
    const always = () => 0;
    expect(hearsSteps(8, run, always)).toBe(true);
    expect(hearsSteps(SENSE.steps + 1, run, always)).toBe(false);
    expect(hearsSteps(8, { ...run, crouching: true }, always)).toBe(false);
    expect(hearsSteps(8, { ...run, prone: true }, always)).toBe(false);
    expect(hearsSteps(8, { ...run, moving: false }, always)).toBe(false);
  });
});

describe("nhìn", () => {
  it("nón 120°: ngoài nón (sau lưng, sườn) không thấy, sát bên ≤5 m thì thấy", () => {
    expect(inCone(0, 30, 0, 1)).toBe(true);
    expect(inCone(15, 26, 0, 1)).toBe(true); // lệch 30°
    expect(inCone(26, 15, 0, 1)).toBe(false); // lệch ~60,03°: vừa ngoài mép nón
    expect(inCone(30, 0, 0, 1)).toBe(false);
    expect(inCone(0, -30, 0, 1)).toBe(false);
    expect(inCone(0, -4, 0, 1)).toBe(true);
  });

  it("nằm, ngồi, đứng yên, ghillie, trong cỏ, ban đêm đều khó thấy hơn", () => {
    const base = { prone: false, crouching: false, moving: true, ghillie: false, inGrass: false, night: false };
    expect(stealthOf(base)).toBe(1);
    expect(stealthOf({ ...base, prone: true })).toBeLessThan(stealthOf({ ...base, crouching: true }));
    expect(stealthOf({ ...base, moving: false })).toBeLessThan(1);
    expect(stealthOf({ ...base, ghillie: true })).toBeLessThan(0.5);
    expect(stealthOf({ ...base, prone: true, inGrass: true })).toBeLessThan(stealthOf({ ...base, prone: true }));
    expect(stealthOf({ ...base, moving: false, night: true })).toBeLessThan(stealthOf({ ...base, moving: false }));
    // Đứng thẳng trong cỏ thì cỏ không che.
    expect(stealthOf({ ...base, inGrass: true })).toBe(1);
  });

  it("thời gian phản ứng 250–600 ms (bắn tỉa chậm hơn một nhịp), không bao giờ dưới 250 ms", () => {
    const r = rng(11);
    for (let k = 0; k < 500; k++) {
      const t = reactDelay(false, r);
      expect(t).toBeGreaterThanOrEqual(0.25);
      expect(t).toBeLessThanOrEqual(0.6 + 1e-9);
      expect(reactDelay(true, r)).toBeGreaterThanOrEqual(0.25);
    }
  });
});

describe("phản xạ khi đạn sát", () => {
  it("khựng 0,2–0,4 s → nấp → ngó ra bắn trả → hết; có giãn cách giữa hai lần giật mình", () => {
    const r = newReflex();
    const rand = rng(5);
    expect(startle(r, 10, 20, 100, rand)).toBe(true);
    expect(phaseOf(r)).toBe("freeze");
    expect(r.freeze).toBeGreaterThanOrEqual(0.2);
    expect(r.freeze).toBeLessThanOrEqual(0.4);
    // Vừa giật mình xong: tiếng đạn tiếp theo không khựng lại, chỉ cập nhật chỗ ước lượng.
    expect(startle(r, 11, 21, 100.5, rand)).toBe(false);
    expect([r.ex, r.ez]).toEqual([11, 21]);
    const seen: string[] = [];
    for (let t = 0; t < 10; t += 0.05) {
      stepReflex(r, 0.05, rand);
      const ph = phaseOf(r);
      if (seen[seen.length - 1] !== ph) seen.push(ph);
    }
    expect(seen).toEqual(["freeze", "hide", "peek", ""]);
    expect(startle(r, 0, 0, 103, rand)).toBe(true);
  });
});

describe("đồng đội trong tầm nổ", () => {
  it("chỉ tính đồng đội còn sống khác mình trong bán kính", () => {
    const me = { x: 0, z: 0, alive: true, team: "red" };
    const mate = { x: 3, z: 0, alive: true, team: "red" };
    const enemy = { x: 1, z: 0, alive: true, team: "blue" };
    const dead = { x: 1, z: 1, alive: false, team: "red" };
    expect(mateWithin([me, enemy, dead], me, me, 0, 0, 8)).toBe(false);
    expect(mateWithin([me, mate], me, me, 0, 0, 8)).toBe(true);
    expect(mateWithin([me, mate], me, me, 40, 0, 8)).toBe(false);
    expect(mateWithin([mate], { team: "" }, null, 3, 0, 8)).toBe(false);
  });
});

describe("bị bất ngờ", () => {
  it("đúng hướng đang canh và không bận thì không trễ thêm; lệch hướng hay đang chạy, nạp đạn thì chậm rõ", () => {
    expect(surpriseDelay(0, 40, 0, 1, false)).toBe(0);
    for (const late of [surpriseDelay(30, 30, 0, 1, false), surpriseDelay(0, 40, 0, 1, true), surpriseDelay(0, -3, 0, 1, false)])
      expect(late).toBeGreaterThanOrEqual(SENSE.surprise[0]);
  });
});

describe("dò đạn", () => {
  it("phát đầu ở xa hay trượt rồi chụm dần; sát bên thì không bị trừ", () => {
    expect(zeroFactor(0, 100)).toBeCloseTo(ZERO.first);
    expect(zeroFactor(0, 40)).toBeGreaterThan(zeroFactor(0, 100));
    expect(zeroFactor(0, 10)).toBe(1);
    for (let n = 1; n <= ZERO.shots; n++) expect(zeroFactor(n, 100)).toBeGreaterThan(zeroFactor(n - 1, 100));
    expect(zeroFactor(50, 100)).toBeCloseTo(ZERO.top);
  });
});
