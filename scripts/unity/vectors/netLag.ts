// Vector khoá hằng trễ nội suy: LAG_INTERP của server (apps/server/src/battle/lagComp.ts) để test C# so với NetInterp.INTERP_DELAY.
// Chạy: npx tsx scripts/unity/vectors/netLag.ts  (ghi apps/unity/Assets/Tests/EditMode/Data/netLag.json)
import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";
// Import theo đường dẫn tương đối: lagComp.ts chỉ có `import type`, nên nạp được mà không cần @tentides/* trong thư mục gốc.
import { LAG_INTERP } from "../../../apps/server/src/battle/lagComp.ts";

const here = path.dirname(fileURLToPath(import.meta.url));
const repoRoot = path.resolve(here, "../..", "..");
const outPath = path.join(repoRoot, "apps/unity/Assets/Tests/EditMode/Data/netLag.json");

const payload = {
  source: "apps/server/src/battle/lagComp.ts LAG_INTERP",
  lagInterp: LAG_INTERP,
};

fs.mkdirSync(path.dirname(outPath), { recursive: true });
fs.writeFileSync(outPath, JSON.stringify(payload, null, 2) + "\n", "utf8");
console.log(`netLag vector: lagInterp=${LAG_INTERP} -> ${outPath}`);
