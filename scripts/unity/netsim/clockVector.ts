// Vector khoá PatchClock chế độ nhanh (C# Net/NetInterp.cs `new PatchClock(true)`) ↔ patchClock.ts (FAST), kèm bản web cũ (LEGACY) trên cùng dữ liệu.
// Dữ liệu vào: giờ tới của các bản vá trạng thái 20 Hz qua mạng giả lập TCP (p150 và p200l5, nhiều nghẽn / dồn cục) lấy mẫu theo khung 60 Hz,
// cộng một ca viết tay (bình thường, dồn cục, nghẽn dài > 0,5 s, lệch > 0,25 s).
// Chạy: npx tsx scripts/unity/netsim/clockVector.ts   (ghi apps/unity/Assets/Tests/EditMode/Net/netClockVector.json)
import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { LinkSim, PRESETS, SimPipe } from "./linkSim.ts";
import { FAST, LEGACY, PatchClock, type ClockOptions } from "./patchClock.ts";

const here = path.dirname(fileURLToPath(import.meta.url));
const repoRoot = path.resolve(here, "../../..");
const outPath = path.join(repoRoot, "apps/unity/Assets/Tests/EditMode/Net/netClockVector.json");

function streamFrom(profileName: string, seed: number, secs: number): number[] {
  const profile = PRESETS.find((p) => p.name === profileName)!;
  const pipe = new SimPipe<number>(new LinkSim(profile, seed, "reliable"));
  const nows: number[] = [];
  let next = 0;
  for (let f = 0; f < secs; f += 1 / 60) {
    while (next <= f) {
      pipe.enqueue(next, next);
      next += 0.05;
    }
    pipe.drain(f, () => nows.push(f));
  }
  return nows;
}

const hand = [1.0, 1.052, 1.098, 1.155, 1.157, 1.21, 1.255, 1.305, 1.36, 1.402, 1.403, 1.404, 1.405, 1.406, 1.61, 1.612, 1.613, 1.66, 1.71, 1.76, 2.5, 2.55, 2.6, 2.95, 2.96, 3.0, 3.05];

const cases = [
  { name: "hand", nows: hand },
  { name: "p150 seed 1", nows: streamFrom("p150", 1, 30) },
  { name: "p200l5 seed 7", nows: streamFrom("p200l5", 7, 30) },
];

const run = (nows: number[], o: ClockOptions) => {
  const c = new PatchClock(o);
  return nows.map((now) => {
    const time = c.tick(now);
    return { time, interval: c.interval };
  });
};

const payload = {
  source: "scripts/unity/netsim/patchClock.ts",
  fast: { lateGain: FAST.late, earlyGain: FAST.early, snap: FAST.snap },
  cases: cases.map((c) => ({ name: c.name, nows: c.nows, fast: run(c.nows, FAST), legacy: run(c.nows, LEGACY) })),
};

fs.mkdirSync(path.dirname(outPath), { recursive: true });
fs.writeFileSync(outPath, JSON.stringify(payload) + "\n", "utf8");
console.log(`netClock vector: ${cases.map((c) => `${c.name}=${c.nows.length}`).join(", ")} -> ${outPath}`);
