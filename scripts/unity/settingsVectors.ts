import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { DEFAULT_SETTINGS } from "../../apps/client/src/game/settings.ts";
import { DEFAULT_VOLUME } from "../../apps/client/src/game/sound/engine.ts";

function webSensitivityScale(
  sensitivity: number,
  adsSensitivity: number,
  scopeSensitivity: number,
  aimZoom: number,
): number {
  const zoomed = aimZoom > 1.01;
  return sensitivity * (zoomed ? (aimZoom >= 3 ? scopeSensitivity : adsSensitivity) / aimZoom : 1);
}

function webSmoothingTau(smoothing: number): number {
  return smoothing <= 0.001 ? 0 : 0.008 + smoothing * 0.037;
}

const here = path.dirname(fileURLToPath(import.meta.url));
const repoRoot = path.resolve(here, "../..");
const outPath = path.join(repoRoot, "apps/unity/Assets/Tests/EditMode/Data/settings.json");
fs.mkdirSync(path.dirname(outPath), { recursive: true });

const payload = {
  defaultSettings: DEFAULT_SETTINGS,
  defaultVolume: {
    ...DEFAULT_VOLUME,
    ui: 1,
  },
  bounds: {
    sensitivity: { min: 0.1, max: 3.0 },
    adsSensitivity: { min: 0.1, max: 2.0 },
    scopeSensitivity: { min: 0.1, max: 3.0 },
    fov: { min: 55.0, max: 100.0 },
    smoothing: { min: 0.0, max: 1.0 },
    headBob: { min: 0.0, max: 1.0 },
    volume: { min: 0.0, max: 1.0 },
  },
  sensitivityScaleSamples: [1.0, 1.3, 2.5, 4.0, 8.0].map((aimZoom) => ({
    aimZoom,
    scale: webSensitivityScale(
      DEFAULT_SETTINGS.sensitivity,
      DEFAULT_SETTINGS.adsSensitivity,
      DEFAULT_SETTINGS.scopeSensitivity,
      aimZoom,
    ),
  })),
  smoothingTauSamples: [0, 0.001, DEFAULT_SETTINGS.smoothing, 1.0].map((smoothing) => ({
    smoothing,
    tau: webSmoothingTau(smoothing),
  })),
};

fs.writeFileSync(outPath, JSON.stringify(payload, null, 2) + "\n", "utf8");
console.log(`Wrote ${outPath}`);
