// Sinh vector đối chiếu bộ giả lập mạng: giờ tới của 300 gói (gửi mỗi 1/15 s) cho từng mức mạng × hạt giống × chế độ,
// và 8 số ngẫu nhiên đầu của mulberry32. Test C# (Tests/EditMode/Net/Sim/NetLinkSimTests.cs) so với NetLinkSim.cs.
// Chạy: npx tsx scripts/unity/netsim/vector.ts   (ghi apps/unity/Assets/Tests/EditMode/Net/Sim/netsimVector.json)
import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { LinkSim, PRESETS, type LossMode } from "./linkSim.ts";

const here = path.dirname(fileURLToPath(import.meta.url));
const repoRoot = path.resolve(here, "../../..");
const outPath = path.join(repoRoot, "apps/unity/Assets/Tests/EditMode/Net/Sim/netsimVector.json");

const SENDS = 300;
const SEEDS = [1, 42, 3735928559];
const MODES: LossMode[] = ["reliable", "datagram"];

const rngSeed = 12345;
const rng = new LinkSim(PRESETS[0]!, rngSeed);
const rngFirst = Array.from({ length: 8 }, () => rng.nextUnit());

const cases: { profile: string; seed: number; mode: string; dues: number[] }[] = [];
for (const profile of PRESETS) {
  for (const seed of SEEDS) {
    for (const mode of MODES) {
      const link = new LinkSim(profile, seed, mode);
      // Dropped = -1 (JSON không có NaN).
      const dues = Array.from({ length: SENDS }, (_, i) => link.schedule(i / 15) ?? -1);
      cases.push({ profile: profile.name, seed, mode, dues });
    }
  }
}

const payload = {
  source: "scripts/unity/netsim/linkSim.ts",
  sends: SENDS,
  sendStepDivisor: 15,
  rngSeed,
  rngFirst,
  profiles: PRESETS,
  cases,
};

fs.mkdirSync(path.dirname(outPath), { recursive: true });
fs.writeFileSync(outPath, JSON.stringify(payload) + "\n", "utf8");
console.log(`netsim vector: ${cases.length} ca, ${SENDS} gói mỗi ca -> ${outPath}`);
