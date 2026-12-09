// Vector dung sai dò trúng theo vận tốc: sinh từ LagComp.slackAt thật của server (apps/server/src/battle/lagComp.ts) để Core/Fire/ServerHits.SlackAt khớp.
// Chạy: npx tsx scripts/unity/vectors/netSlack.ts  (ghi apps/unity/CoreTests~/Vectors/netSlack.json)
import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { LAG_SLACK, LAG_SLACK_RUN_MAX, LAG_SLACK_RUN_TIME, LagComp } from "../../../apps/server/src/battle/lagComp.ts";

const here = path.dirname(fileURLToPath(import.meta.url));
const outPath = path.resolve(here, "../../../apps/unity/CoreTests~/Vectors/netSlack.json");

const speeds = [0, 0.5, 1.5, 3, 5.6, 8.6, 10, 15, 36, 60];
const cases = speeds.map((speed) => {
  const lag = new LagComp();
  // Hai mẫu cách 0,05 s; đi thẳng theo trục x với vận tốc `speed`; hỏi ở mép phải để cả hai điểm (t, t − SPEED_WINDOW) đều nằm trong lịch sử.
  const t0 = 1_000_000;
  for (let i = 0; i <= 8; i++) {
    lag.record([["p", { x: (speed * i * 50) / 1000, y: 0, z: 0, rotY: 0, crouching: false, prone: false }]], t0 + i * 50);
  }
  return { speed, slack: lag.slackAt("p", (t0 + 8 * 50) / 1000) };
});

fs.writeFileSync(
  outPath,
  JSON.stringify({ note: "Sinh bởi scripts/unity/vectors/netSlack.ts. Không sửa tay.", lagSlack: LAG_SLACK, runTime: LAG_SLACK_RUN_TIME, runMax: LAG_SLACK_RUN_MAX, cases }),
);
console.error(`wrote ${cases.length} cases to ${outPath}`);
