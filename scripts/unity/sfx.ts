// Chép MP3 từ apps/client/public/sfx/ sang apps/unity/Assets/Audio/Sfx/ và xuất sample_index.json (P1.4).
// Chạy: npx tsx scripts/unity/sfx.ts
import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { SAMPLE_FILES } from "../../apps/client/src/game/sound/sampleIndex.ts";

interface SampleIndexEntry {
  file: string;
  id: number;
}

/** Id Freesound trong tên tệp `<nhóm>_<id>[_<cụm>].mp3` (khớp logic sampleId của samples.ts). */
function sampleId(group: string, file: string): number {
  return Number(file.slice(group.length + 1).split(/[_.]/)[0]) || 0;
}

function filesEqual(srcPath: string, dstPath: string): boolean {
  if (!fs.existsSync(dstPath)) return false;
  const srcStat = fs.statSync(srcPath);
  const dstStat = fs.statSync(dstPath);
  if (srcStat.size !== dstStat.size) return false;
  return fs.readFileSync(srcPath).equals(fs.readFileSync(dstPath));
}

const here = path.dirname(fileURLToPath(import.meta.url));
const repoRoot = path.resolve(here, "../..");
const srcDir = path.join(repoRoot, "apps/client/public/sfx");
const audioDir = path.join(repoRoot, "apps/unity/Assets/Audio");
const dstDir = path.join(audioDir, "Sfx");
const indexOutPath = path.join(audioDir, "sample_index.json");

if (!fs.existsSync(srcDir)) {
  throw new Error(`Missing source SFX directory: ${srcDir}`);
}

fs.mkdirSync(dstDir, { recursive: true });

const mp3Files = fs
  .readdirSync(srcDir)
  .filter((name) => name.toLowerCase().endsWith(".mp3"))
  .sort();

let copiedCount = 0;
let skippedCount = 0;
let totalBytes = 0;
let copiedBytes = 0;

for (const fileName of mp3Files) {
  const srcPath = path.join(srcDir, fileName);
  const dstPath = path.join(dstDir, fileName);
  const size = fs.statSync(srcPath).size;
  totalBytes += size;
  if (filesEqual(srcPath, dstPath)) {
    skippedCount++;
  } else {
    fs.copyFileSync(srcPath, dstPath);
    copiedCount++;
    copiedBytes += size;
  }
}

const sampleIndex: Record<string, SampleIndexEntry[]> = {};
const missingFromSrc: string[] = [];
const fileSet = new Set(mp3Files);
let groupEntryCount = 0;

for (const [group, files] of Object.entries(SAMPLE_FILES)) {
  const entries: SampleIndexEntry[] = [];
  for (const file of files) {
    if (!fileSet.has(file)) {
      missingFromSrc.push(`${group}: ${file}`);
    }
    entries.push({
      file,
      id: sampleId(group, file),
    });
    groupEntryCount++;
  }
  sampleIndex[group] = entries;
}

if (missingFromSrc.length > 0) {
  throw new Error(`Files in SAMPLE_FILES missing from ${srcDir}:\n${missingFromSrc.join("\n")}`);
}

const nextJson = JSON.stringify(sampleIndex, null, 2) + "\n";
const prevJson = fs.existsSync(indexOutPath) ? fs.readFileSync(indexOutPath, "utf8") : null;
if (prevJson !== nextJson) {
  fs.writeFileSync(indexOutPath, nextJson, "utf8");
}

const mb = (totalBytes / (1024 * 1024)).toFixed(2);
console.log(
  `[sfx.ts] Total MP3: ${mp3Files.length} (${mb} MB, ${totalBytes} bytes). Copied: ${copiedCount} (${copiedBytes} bytes), unchanged: ${skippedCount}.`,
);
console.log(
  `[sfx.ts] Index: ${Object.keys(sampleIndex).length} groups, ${groupEntryCount} entries -> ${path.relative(repoRoot, indexOutPath)}`,
);
