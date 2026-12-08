// Xuất địa hình + vị trí vật của một bản đồ chiến trường cho client Unity (UNITY-PORT-PLAN.md, P0.3). Chạy code TS sẵn có,
// không port logic: đổi content thì chạy lại lệnh.
// Chạy: pnpm export:unity [--map frontier | --all] [--seed 1] [--res 1025] [--out <thư mục>]
import { mkdirSync, writeFileSync } from "node:fs";
import { dirname, join, resolve } from "node:path";
import { fileURLToPath, pathToFileURL } from "node:url";
import { parseArgs } from "node:util";
import {
  MAP_HALF_SIZE,
  WAR_BRIDGE,
  WAR_FORDS,
  WAR_MAP_LIST,
  WATER_LEVEL,
  battleMap,
  emplacementSpots,
  navalMap,
  riverX,
  scatterClutter,
  warMapById,
  type BattleMap,
} from "../../packages/content/src/index.ts";
import { FINE, fieldHeight, terrainField, terrainGrids, type TerrainField } from "../../apps/client/src/game/terrainField.ts";

export const REPO_ROOT = resolve(dirname(fileURLToPath(import.meta.url)), "../..");
export const MAPS_DIR = join(REPO_ROOT, "apps/unity/Assets/StreamingAssets/Maps");
export const DEFAULT_RES = 1025;
const U16_MAX = 65535;

const r3 = (v: number) => Math.round(v * 1000) / 1000;
const r5 = (v: number) => Math.round(v * 1e5) / 1e5;

export interface ExportOptions {
  mapId: string;
  seed: number;
  /** Số mẫu mỗi cạnh lưới độ cao, dạng 2^n+1 (Unity Terrain đòi). */
  res?: number;
}

export interface MapMeta {
  format: "tentides-unity-map";
  version: 1;
  mapId: string;
  mapName: string;
  seed: number;
  biome: string;
  generatedBy: string;
  axes: Record<string, string>;
  /** Kích thước vùng bản đồ (m). */
  size: { x: number; z: number };
  half: number;
  /** Toạ độ thế giới của mẫu (i=0, j=0) trong height.r16 (góc x nhỏ nhất, z nhỏ nhất). */
  origin: { x: number; z: number };
  heightmap: {
    file: string;
    encoding: string;
    resolution: number;
    /** Khoảng cách giữa hai mẫu (m). */
    spacing: number;
    layout: string;
    decode: string;
    source: string;
    sourceGridStep: number;
  };
  minHeight: number;
  maxHeight: number;
  /** Một bậc uint16 tương ứng bao nhiêu mét. */
  quantStep: number;
  seaLevel: number;
  unity: Record<string, string | number | Record<string, number>>;
  seedDependent: Record<string, boolean>;
  counts: Record<string, number>;
}

export interface MapExport {
  meta: MapMeta;
  /** Độ cao đã lượng tử hoá, chỉ số j*res + i (j theo z, i theo x). */
  heights: Uint16Array;
  placements: Record<string, unknown>;
}

export const EXTRA_MAPS = [
  { id: "island", name: "Đảo Sinh Tồn" },
  { id: "naval", name: "Hải Chiến" },
] as const;

export const EXPORT_MAP_IDS: readonly string[] = [...WAR_MAP_LIST.map((m) => m.id), ...EXTRA_MAPS.map((m) => m.id)];

function resolveExportTarget(mapId: string): { id: string; name: string; build: (seed: number) => BattleMap } {
  const warInfo = WAR_MAP_LIST.find((m) => m.id === mapId);
  if (warInfo) return { id: warInfo.id, name: warInfo.name, build: (seed) => warMapById(warInfo.id, seed) };
  if (mapId === "island") return { id: "island", name: "Đảo Sinh Tồn", build: (seed) => battleMap(seed) };
  if (mapId === "naval") return { id: "naval", name: "Hải Chiến", build: (seed) => navalMap(seed) };
  throw new Error(`Không có bản đồ "${mapId}". Có: ${EXPORT_MAP_IDS.join(", ")}`);
}

/** Độ cao đúng như client vẽ (và như va chạm Rapier): lưới terrainGrids → heightfield → nội suy tam giác. */
export function renderedHeight(map: BattleMap): { field: TerrainField; half: number; at: (x: number, z: number) => number } {
  const half = map.world.half ?? map.half ?? MAP_HALF_SIZE;
  const field = terrainField(terrainGrids(map.world), half);
  return { field, half, at: (x, z) => fieldHeight(field, x, z) };
}

/** Tim sông của bản đồ gốc: lấy mẫu riverX từng mét rồi bỏ điểm thẳng hàng (còn đúng các đỉnh gấp khúc). */
function frontierRiver(half: number): [number, number][] {
  const pts: [number, number][] = [];
  for (let z = half; z >= -half; z--) pts.push([riverX(z), z]);
  const out: [number, number][] = [pts[0]!];
  for (let k = 1; k < pts.length - 1; k++) {
    const [ax, az] = out[out.length - 1]!;
    const [bx, bz] = pts[k]!;
    const [cx, cz] = pts[k + 1]!;
    const cross = (bx - ax) * (cz - az) - (bz - az) * (cx - ax);
    if (Math.abs(cross) > 1e-6) out.push([r3(bx), bz]);
  }
  out.push(pts[pts.length - 1]!);
  return out;
}

export function buildExport(opts: ExportOptions): MapExport {
  const target = resolveExportTarget(opts.mapId);
  const res = opts.res ?? DEFAULT_RES;
  if (res < 33 || res > 4097 || ((res - 1) & (res - 2)) !== 0) throw new Error(`--res phải là 2^n+1 trong [33, 4097], nhận ${res}`);
  if (!Number.isInteger(opts.seed) || opts.seed <= 0) throw new Error(`--seed phải là số nguyên dương, nhận ${opts.seed}`);

  const map = target.build(opts.seed);
  const { world } = map;
  const { half, at } = renderedHeight(map);
  const size = half * 2;
  const spacing = size / (res - 1);

  const raw = new Float64Array(res * res);
  let min = Infinity;
  let max = -Infinity;
  for (let j = 0; j < res; j++) {
    const z = -half + j * spacing;
    for (let i = 0; i < res; i++) {
      const h = at(-half + i * spacing, z);
      raw[j * res + i] = h;
      if (h < min) min = h;
      if (h > max) max = h;
    }
  }
  const range = max - min || 1;
  const heights = new Uint16Array(res * res);
  for (let k = 0; k < raw.length; k++) heights[k] = Math.round(((raw[k]! - min) / range) * U16_MAX);

  const war = map.war;
  const boxes = map.boxes.map((b) => ({
    x: r3(b.x),
    y: r3(b.y),
    z: r3(b.z),
    w: r3(b.w),
    h: r3(b.h),
    d: r3(b.d),
    rot: r5(b.rot),
    pitch: r5(b.pitch),
    mat: b.mat,
    ...(b.tint ? { tint: b.tint } : {}),
    solid: b.solid,
    ...(b.building !== undefined ? { building: b.building } : {}),
    ...(b.part ? { part: b.part } : {}),
    ...(b.deck ? { deck: true } : {}),
    ...(b.prop ? { prop: b.prop } : {}),
  }));
  const trees = world.trees.map((t) => ({ id: t.id, kind: t.kind, x: r3(t.x), y: r3(world.heightAt(t.x, t.z)), z: r3(t.z), height: r3(t.height), lean: r5(t.lean) }));
  const tallGrass = world.tallGrass.map((g) => ({ x: r3(g.x), z: r3(g.z), radius: r3(g.radius) }));
  const clutter = scatterClutter(map).map((c) => ({ prop: c.prop, x: r3(c.x), y: r3(c.y), z: r3(c.z), yaw: r5(c.yaw), tilt: r5(c.tilt), scale: r3(c.scale) }));
  const emplacements = emplacementSpots(map).map((e) => ({ kind: e.kind, x: r3(e.x), y: r3(world.heightAt(e.x, e.z)), z: r3(e.z), rotY: r5(e.rotY) }));
  const flags = (map.flags ?? []).map((f) => ({ id: f.id, name: f.name, x: r3(f.x), y: r3(f.y), z: r3(f.z), r: f.r }));
  const sites = map.sites.map((s) => ({ id: s.id, name: s.name, kind: s.kind, x: r3(s.x), z: r3(s.z), rx: s.rx, rz: s.rz, rot: r5(s.rot), h: s.h, ground: s.ground }));
  const bases = war
    ? Object.fromEntries((["blue", "red"] as const).map((side) => {
        const b = war.bases[side];
        return [side, { x: r3(b.x), y: r3(world.heightAt(b.x, b.z)), z: r3(b.z), face: r5(b.face) }];
      }))
    : undefined;
  const helipads = war
    ? Object.fromEntries((["blue", "red"] as const).map((side) => {
        const p = war.helipads[side];
        return [side, { x: r3(p.x), y: r3(p.y), z: r3(p.z), rotY: r5(p.rotY) }];
      }))
    : undefined;
  // Hồi sinh do server bốc ngẫu nhiên lúc chạy (apps/server/src/battle/war.ts, spawnPoint): xuất vùng hình vành khuyên.
  const spawnZones = [
    ...(war
      ? (["blue", "red"] as const).map((side) => {
          const b = war.bases[side];
          const s = Math.sin(b.face);
          const c = Math.cos(b.face);
          return { kind: "base", side, x: r3(b.x + s * 38), z: r3(b.z + c * 38), r0: 2, r1: 16, face: r5(b.face) };
        })
      : []),
    ...(map.flags ?? []).map((f) => ({ kind: "flag", flag: f.id, x: r3(f.x), z: r3(f.z), r0: r3(f.r * 0.4), r1: r3(f.r + 6) })),
  ];
  const river = target.id === "frontier"
    ? {
        rivers: [{ id: "song-xanh", centerline: frontierRiver(half), note: "Lòng sông đã khoét sẵn trong height.r16; mặt nước là mặt biển chung ở seaLevel." }],
        fords: WAR_FORDS.map((f) => ({ x: r3(f.x), z: r3(f.z) })),
        bridges: [{ x: r3(WAR_BRIDGE.x), z: r3(WAR_BRIDGE.z), len: WAR_BRIDGE.len, width: WAR_BRIDGE.width, axis: "x", note: "Khối mặt cầu nằm trong boxes (deck: true)." }],
      }
    : { rivers: [], fords: [], bridges: [], note: "Sông/cầu của bản đồ này chưa xuất riêng: lòng sông có trong height.r16, mặt cầu có trong boxes (deck: true)." };

  const placements = {
    mapId: target.id,
    seed: opts.seed,
    boxes,
    sites,
    flags,
    ...(bases ? { bases } : {}),
    spawnZones,
    ...(helipads ? { helipads } : {}),
    harbors: war ? war.harbors.map((h) => ({ x: r3(h.x), z: r3(h.z) })) : [],
    emplacements,
    supplies: (map.supplies ?? []).map((s) => ({ x: r3(s.x), y: r3(s.y), z: r3(s.z) })),
    loot: map.loot.map((l) => ({ x: r3(l.x), y: r3(l.y), z: r3(l.z), tier: l.tier, ...(l.kind ? { kind: l.kind } : {}) })),
    trees,
    tallGrass,
    clutter,
    ...river,
  };

  const meta: MapMeta = {
    format: "tentides-unity-map",
    version: 1,
    mapId: target.id,
    mapName: target.name,
    seed: opts.seed,
    biome: world.biome ?? "temperate",
    generatedBy: "scripts/unity/export.ts (pnpm export:unity)",
    axes: {
      system: "Toạ độ thế giới của game (three.js): tay phải, +Y hướng lên, đơn vị mét. Tâm bản đồ ở (0, 0); vùng bản đồ x, z ∈ [-half, half].",
      rot: "rot/rotY/face/yaw = góc quay quanh +Y (radian, như object.rotation.y của three.js). Hướng 'trước' của góc a là (sin a, cos a) trên (x, z).",
      boxLocal: "Khối: tâm (x, y, z), cỡ đủ w (trục u cục bộ), h (đứng), d (trục v cục bộ); thế giới = (x + u·cos rot + v·sin rot, z − u·sin rot + v·cos rot). pitch = nghiêng quanh trục u cục bộ, thứ tự Euler YXZ.",
      site: "Khu: tâm (x, z), nửa cỡ rx (trục u), rz (trục v), rot như khối, h = độ cao nền san phẳng.",
      y: "Trường y của cây, ụ súng, căn cứ = world.heightAt (công thức gốc); có thể lệch tối đa vài cm so với mặt Terrain (lưới 2 m).",
      rounding: "Toạ độ làm tròn 1 mm, góc 1e-5 rad.",
    },
    size: { x: size, z: size },
    half,
    origin: { x: -half, z: -half },
    heightmap: {
      file: "height.r16",
      encoding: "uint16 little-endian, không header",
      resolution: res,
      spacing,
      layout: "Hàng j theo z tăng dần, cột i theo x tăng dần; chỉ số = j*resolution + i; mẫu (i, j) ở x = origin.x + i*spacing, z = origin.z + j*spacing (gồm cả hai mép).",
      decode: "h(m) = minHeight + v / 65535 * (maxHeight - minHeight)",
      source: "fieldHeight(terrainField(terrainGrids(world))) trong apps/client/src/game/terrainField.ts: đúng mặt client vẽ và Rapier va chạm.",
      sourceGridStep: FINE,
    },
    minHeight: min,
    maxHeight: max,
    quantStep: range / U16_MAX,
    seaLevel: WATER_LEVEL,
    unity: {
      convention: "Khuyến nghị lật trục X như glTFast (glTF tay phải → Unity tay trái): Ux = −x, Uy = y, Uz = z.",
      rotation: "Quaternion.Euler(pitch·180/π, −rot·180/π, 0) cho khối; vật khác Euler(0, −rotY·180/π, 0).",
      terrainPosition: { x: -half, y: min, z: -half },
      terrainSize: { x: size, y: range, z: size },
      heightmapResolution: res,
      setHeights: "Với Ux = −x: heights[j, c] = v[j*res + (res−1−c)] / 65535 (cột Unity c tăng theo Ux, tức x giảm). Nếu giữ nguyên trục x (lật Z thay vì X) thì heights[j, i] cần lật hàng tương ứng.",
      precision: "Unity lưu heightmap 15 bit nội bộ: sai số thực tế ≈ terrainSize.y / 32767.",
    },
    seedDependent: { terrain: false, boxes: false, sites: false, flags: false, bases: false, emplacements: false, loot: false, supplies: false, trees: true, tallGrass: true, clutter: true, mines: true },
    counts: {
      boxes: boxes.length,
      buildings: new Set(map.boxes.flatMap((b) => (b.building !== undefined ? [b.building] : []))).size,
      trees: trees.length,
      tallGrass: tallGrass.length,
      clutter: clutter.length,
      flags: flags.length,
      sites: sites.length,
      emplacements: emplacements.length,
      loot: placements.loot.length,
      supplies: placements.supplies.length,
    },
  };
  return { meta, heights, placements };
}

/** Ghi height.r16, meta.json, placements.json vào `dir`. Trả về kích thước từng tệp (byte). */
export function writeExport(dir: string, data: MapExport): Record<string, number> {
  mkdirSync(dir, { recursive: true });
  // Ghi little-endian tường minh, không phụ thuộc thứ tự byte của máy.
  const buf = Buffer.alloc(data.heights.length * 2);
  for (let k = 0; k < data.heights.length; k++) buf.writeUInt16LE(data.heights[k]!, k * 2);
  const meta = JSON.stringify(data.meta, null, 2) + "\n";
  const placements = JSON.stringify(data.placements) + "\n";
  writeFileSync(join(dir, "height.r16"), buf);
  writeFileSync(join(dir, "meta.json"), meta);
  writeFileSync(join(dir, "placements.json"), placements);
  return { "height.r16": buf.length, "meta.json": Buffer.byteLength(meta), "placements.json": Buffer.byteLength(placements) };
}

function main() {
  const { values } = parseArgs({
    // pnpm run có khi chuyển cả dấu "--" xuống.
    args: process.argv.slice(2).filter((a) => a !== "--"),
    options: {
      map: { type: "string", default: "frontier" },
      seed: { type: "string", default: "1" },
      res: { type: "string", default: String(DEFAULT_RES) },
      out: { type: "string" },
      all: { type: "boolean", default: false },
    },
  });
  const seed = Number(values.seed);
  const res = Number(values.res);
  const targets = values.all ? [...EXPORT_MAP_IDS] : [values.map];
  for (const mapId of targets) {
    const t0 = performance.now();
    const data = buildExport({ mapId, seed, res });
    const dir = values.out
      ? values.all
        ? join(resolve(values.out), `${data.meta.mapId}_${seed}`)
        : resolve(values.out)
      : join(MAPS_DIR, `${data.meta.mapId}_${seed}`);
    const sizes = writeExport(dir, data);
    console.log(`Đã xuất ${data.meta.mapId} seed ${seed} → ${dir} (${Math.round(performance.now() - t0)} ms)`);
    for (const [f, n] of Object.entries(sizes)) console.log(`  ${f}: ${(n / 1024).toFixed(1)} KiB`);
    console.log(`  độ cao ${data.meta.minHeight.toFixed(3)} … ${data.meta.maxHeight.toFixed(3)} m, bậc ${(data.meta.quantStep * 1000).toFixed(3)} mm`);
    console.log(`  ${Object.entries(data.meta.counts).map(([k, v]) => `${k} ${v}`).join(", ")}`);
  }
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) main();
