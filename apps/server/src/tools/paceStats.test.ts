import { describe, expect, it } from "vitest";
import { FlagTracker, GridHeatmap, PaceTracker, aggregateFlags, gridCenter, gridCoord, nearestFlag, percentile, summarize, summarizeLives } from "./paceStats.ts";

describe("percentile và summarize", () => {
  it("tính đúng các phân vị p25, trung vị, p75, p90", () => {
    expect(percentile([], 0.5)).toBe(0);
    expect(percentile([42], 0.9)).toBe(42);
    const data = [10, 20, 30, 40, 50];
    expect(percentile(data, 0.25)).toBe(20);
    expect(percentile(data, 0.5)).toBe(30);
    expect(percentile(data, 0.75)).toBe(40);
    expect(percentile(data, 0.9)).toBe(46);

    const s = summarize([50, 10, 40, 20, 30]);
    expect(s.count).toBe(5);
    expect(s.mean).toBe(30);
    expect(s.min).toBe(10);
    expect(s.median).toBe(30);
    expect(s.max).toBe(50);
  });
});

describe("GridHeatmap 20 m", () => {
  it("gom ô 20 m, tìm cờ gần nhất và xếp hạng top 10", () => {
    expect(gridCoord(-1, 20)).toBe(-1);
    expect(gridCenter(-1, 20)).toBe(-10);
    expect(gridCoord(25, 20)).toBe(1);
    expect(gridCenter(1, 20)).toBe(30);

    const flags = [
      { id: "A", name: "Cờ A", x: 10, z: 10 },
      { id: "B", name: "Cờ B", x: 110, z: 10 },
    ];
    expect(nearestFlag(15, 12, flags).id).toBe("A");
    expect(nearestFlag(95, 12, flags).id).toBe("B");

    const grid = new GridHeatmap(20);
    grid.add(2, 3, 1);
    grid.add(18, 19, 2); // cùng ô (0, 0)
    grid.add(105, 5, 5); // ô (5, 0) gần Cờ B
    const top = grid.topCells(10, flags);
    expect(top.length).toBe(2);
    expect(top[0]).toMatchObject({ gx: 5, gz: 0, x: 110, z: 10, value: 5, nearestFlagId: "B" });
    expect(top[1]).toMatchObject({ gx: 0, gz: 0, x: 10, z: 10, value: 3, nearestFlagId: "A" });
  });
});

describe("PaceTracker", () => {
  it("đo chạm trán đầu tiên, quãng đường đi bộ, khoảng lặng và đứng yên < 1 m / 5 s", () => {
    const tracker = new PaceTracker();
    // Lính 1: đứng yên 6 giây (từ giây 5 tới 6 tính 1 giây idle), sau đó đi 12 m rồi chạm trán lúc giây 10,
    // tiếp tục không chạm trán từ giây 11 tới 21 (khoảng lặng dài nhất 10 s), gục lúc giây 21.
    tracker.onSpawn("s1", 0, 0, 0);
    for (let t = 1; t <= 6; t++) {
      tracker.onStep("s1", t, 1, 0, 0, { onFoot: true, inContact: false });
    }
    tracker.onStep("s1", 8, 2, 6, 0, { onFoot: true, inContact: false });
    tracker.onStep("s1", 10, 2, 12, 0, { onFoot: true, inContact: true });
    // Chạm trán kéo dài tới giây 11 (trong cooldown 2 s nên chỉ tính 1 episode chạm trán).
    tracker.onStep("s1", 11, 1, 12, 0, { onFoot: true, inContact: true });
    // Không chạm trán tới giây 21 -> dry stretch 10 s.
    tracker.onStep("s1", 21, 10, 20, 0, { onFoot: true, inContact: false });
    const rec1 = tracker.onDeath("s1", 21, 20, 0)!;

    expect(rec1.durationSec).toBe(21);
    expect(rec1.firstContactSec).toBe(10);
    expect(rec1.distanceBeforeContactM).toBeCloseTo(12, 6);
    expect(rec1.longestNoContactSec).toBe(10);
    expect(rec1.longestNoContactPerMin).toBeCloseTo((10 / 21) * 60, 6);
    expect(tracker.deathsGrid.get(1, 0)).toBe(1);
    expect(tracker.contactsGrid.get(0, 0)).toBe(1);
    expect(tracker.idleGrid.get(0, 0)).toBe(2); // giây 5 và giây 6

    // Lính 2: sống 15 giây, không chạm trán, gục lúc giây 15.
    tracker.onSpawn("s2", 0, 50, 50);
    tracker.onStep("s2", 15, 15, 90, 50, { onFoot: true, inContact: false });
    tracker.onDeath("s2", 15, 90, 50);

    const summary = summarizeLives(tracker.lives);
    expect(summary.totalLives).toBe(2);
    expect(summary.completedLives).toBe(2);
    expect(summary.noContactLives).toBe(1);
    expect(summary.noContactPct).toBe(50);
    expect(summary.firstContactSec.median).toBe(10);
    expect(summary.timeToDeathSec.median).toBe(18);
  });
});

describe("FlagTracker", () => {
  it("đếm số lần chiếm, phút giằng co và trung bình số cờ giằng co đồng thời", () => {
    const f1 = new FlagTracker();
    f1.init([
      ["A", { name: "Cờ A" }],
      ["B", { name: "Cờ B" }],
    ]);
    // 30 s: A giằng co, B không; A đổi sang blue ở cuối.
    f1.onTick(30, [
      ["A", { name: "Cờ A", owner: "blue", blue: 2, red: 1 }],
      ["B", { name: "Cờ B", owner: "", blue: 1, red: 0 }],
    ]);
    // 30 s: cả A và B cùng giằng co; B đổi sang red.
    f1.onTick(30, [
      ["A", { name: "Cờ A", owner: "blue", blue: 1, red: 1 }],
      ["B", { name: "Cờ B", owner: "red", blue: 1, red: 2 }],
    ]);
    const s1 = f1.summary();
    expect(s1.battleSec).toBe(60);
    expect(s1.meanSimultaneousContested).toBeCloseTo(1.5, 6);
    expect(s1.flags[0]).toMatchObject({ id: "A", captures: 1, contestedMinutes: 1 });
    expect(s1.flags[1]).toMatchObject({ id: "B", captures: 1, contestedMinutes: 0.5 });

    const agg = aggregateFlags([s1]);
    expect(agg.meanSimultaneousContested).toBeCloseTo(1.5, 6);
    expect(agg.flags[0]!.capturesMeanPerRun).toBe(1);
  });
});
