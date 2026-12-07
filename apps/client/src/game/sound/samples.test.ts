import { existsSync } from "node:fs";
import { describe, expect, it } from "vitest";
import { SAMPLE_FILES } from "./sampleIndex.ts";
import { sampleId, trimSilence } from "./samples.ts";

describe("tiếng mẫu", () => {
  it("mọi tệp trong sampleIndex đều có trong public/sfx", () => {
    const missing = Object.values(SAMPLE_FILES)
      .flat()
      .filter((f) => !existsSync(new URL(`../../../public/sfx/${f}`, import.meta.url)));
    expect(missing).toEqual([]);
  });

  it("đọc id Freesound từ tên tệp, kể cả nhóm có chữ số", () => {
    expect(sampleId("gun_762", "gun_762_812210.mp3")).toBe(812210);
    expect(sampleId("step_grass", "step_grass_530384_3.mp3")).toBe(530384);
    for (const [g, files] of Object.entries(SAMPLE_FILES)) for (const f of files) expect(sampleId(g, f), f).toBeGreaterThan(1000);
  });

  it("bỏ phần đệm im ở hai đầu, giữ nguyên tiếng", () => {
    const c = new Float32Array(100);
    c.fill(0.5, 30, 70);
    c[29] = 0.00001;
    expect(trimSilence([c])).toEqual([30, 70]);
  });

  it("stereo: lấy khoảng rộng nhất của các kênh; im hẳn thì giữ nguyên", () => {
    const l = new Float32Array(50);
    const r = new Float32Array(50);
    l[10] = 0.3;
    r[40] = -0.3;
    expect(trimSilence([l, r])).toEqual([10, 41]);
    expect(trimSilence([new Float32Array(8)])).toEqual([0, 8]);
  });
});
