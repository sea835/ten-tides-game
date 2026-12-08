// Vector đối chiếu cho Core/MapGen (C#, TenTides.Core.MapGen): RNG exact, subSeed, và kết quả rải cây/cỏ/mìn/đồ vặt
// của 7 bản đồ chiến trường + đảo sinh tồn theo vài seed (gồm seed lớn uint32). Ghi apps/unity/CoreTests~/Vectors/mapgen.json.
// Kèm terrain.json: độ cao giải tích (heightAt) của 7 bản đồ, đảo và hải chiến tại ~420 điểm cố định.
// Chạy: npx tsx scripts/unity/vectors/mapgen.ts  (không nằm trong package.json)
import { mkdirSync, writeFileSync } from "node:fs";
import { dirname, join, resolve } from "node:path";
import { fileURLToPath } from "node:url";
import { nextFloat } from "../../../packages/rules/src/rng.ts";
import { makeRand, subSeed } from "../../../packages/content/src/worldgen.ts";
import { battleMap } from "../../../packages/content/src/battle.ts";
import { NAVAL_HALF, navalMap } from "../../../packages/content/src/naval.ts";
import { WAR_MAP_LIST, warMapById } from "../../../packages/content/src/warMaps.ts";
import { scatterClutter } from "../../../packages/content/src/clutter.ts";
import type { BattleBox, BattleMap } from "../../../packages/content/src/battle.ts";

const here = dirname(fileURLToPath(import.meta.url));
const repoRoot = resolve(here, "../../..");
const outPath = join(repoRoot, "apps/unity/CoreTests~/Vectors/mapgen.json");

/** Làm tròn 1e-6 cho đầu ra rải (đủ cho so sánh 0,05 m); RNG giữ nguyên. */
const r6 = (v: number) => Math.round(v * 1e6) / 1e6;
/** Làm tròn như scripts/unity/export.ts (toạ độ 1 mm, góc 1e-5 rad). */
const r3 = (v: number) => Math.round(v * 1000) / 1000;
const r5 = (v: number) => Math.round(v * 1e5) / 1e5;

/** Đầu vào như Unity nạp từ placements.json: khối, cờ, đồ rơi, hòm tiếp tế đã làm tròn. Chỉ áp cho đồ vặt chiến trường. */
function shippedInputs(map: BattleMap): BattleMap {
  return {
    ...map,
    boxes: map.boxes.map((b) => ({ ...b, x: r3(b.x), y: r3(b.y), z: r3(b.z), w: r3(b.w), h: r3(b.h), d: r3(b.d), rot: r5(b.rot), pitch: r5(b.pitch) })),
    flags: (map.flags ?? []).map((f) => ({ ...f, x: r3(f.x), z: r3(f.z) })),
    loot: map.loot.map((l) => ({ ...l, x: r3(l.x), z: r3(l.z) })),
    supplies: (map.supplies ?? []).map((s) => ({ ...s, x: r3(s.x), z: r3(s.z) })),
  };
}

/** Seed đối chiếu: 1 (mặc định của server dev), số bất kỳ, và các số uint32 lớn. */
const SEEDS = [1, 2026, 3735928559, 4294967295];

// ---------------------------------------------------------------- RNG
/** Seed giả ngẫu nhiên nhưng cố định (Knuth nhân), gồm cả biên 0, 1, 2^31, 2^32-1. */
function rngSeeds(count: number): number[] {
  const out: number[] = [0, 1, 2, 0x7fffffff, 0x80000000, 0xdeadbeef, 0xffffffff];
  for (let k = 1; out.length < count; k++) out.push(Math.imul(k, 2654435761) >>> 0);
  return out;
}

const LABELS = ["war", "battle", "mines", "islets", "reefs", "pois", "trees", "clutter:frontier", "clutter:island", "alamein:mines", "frontier", "dienbien", "normandy", "verdun", "stalingrad", "phadin", "", "a", "Tân Cảng", "x".repeat(40)];

function buildRng() {
  const seeds = rngSeeds(40);
  const next = seeds.map((seed) => {
    let state = seed;
    const vals: number[] = [];
    for (let i = 0; i < 8; i++) {
      const r = nextFloat(state);
      vals.push(r.value);
      state = r.rng;
    }
    return { seed, next: vals };
  });
  const rand = seeds.map((seed) => {
    const r = makeRand(seed);
    const ints = [r.int(2, 5), r.int(2, 5), r.int(0, 100), r.int(-3, 3)];
    const shuffle = r.shuffle([0, 1, 2, 3, 4, 5, 6, 7]);
    return { seed, ints, shuffle };
  });
  const sub: { seed: number; label: string; value: number }[] = [];
  for (let i = 0; i < 120; i++) {
    const seed = seeds[i % seeds.length]!;
    const label = LABELS[i % LABELS.length]!;
    sub.push({ seed, label, value: subSeed(seed, label) });
  }
  return { next, rand, subSeed: sub };
}

// ---------------------------------------------------------------- bản đồ
function boxJson(b: BattleBox) {
  return [b.x, b.y, b.z, b.w, b.h, b.d, b.rot, b.pitch, b.mat, b.solid ? 1 : 0, b.prop ?? null];
}

function scatterJson(map: BattleMap, shipped = false) {
  const world = map.world;
  // Đồ vặt đọc khối/cờ/đồ rơi từ placements.json (đã làm tròn) ở phía Unity: tham chiếu theo đầu vào đó.
  const clutter = scatterClutter(shipped ? shippedInputs(map) : map);
  return {
    trees: world.trees.map((t) => [t.id, t.kind, r6(t.x), r6(t.z), r6(t.height), r6(t.lean)]),
    palms: world.palms.length,
    tallGrass: world.tallGrass.map((g) => [r6(g.x), r6(g.z), r6(g.radius)]),
    clutter: clutter.map((c) => [c.prop, r6(c.x), r6(c.y), r6(c.z), r6(c.yaw), r6(c.tilt), r6(c.scale)]),
    mines: map.mines.map((m) => [r6(m.x), r6(m.z)]),
  };
}

function layoutJson(map: BattleMap) {
  return {
    sites: map.sites.map((s) => [s.id, s.x, s.z, s.rx, s.rz, s.rot]),
    emplacements: (map.war?.emplacements ?? []).map((e) => [e.kind, e.x, e.z, e.rotY]),
    bases: map.war ? [map.war.bases.blue.x, map.war.bases.blue.z, map.war.bases.red.x, map.war.bases.red.z] : null,
    helipads: map.war ? [map.war.helipads.blue.x, map.war.helipads.blue.z, map.war.helipads.red.x, map.war.helipads.red.z] : null,
  };
}

function build() {
  const maps: Record<string, unknown> = {};
  for (const info of WAR_MAP_LIST) {
    const perSeed: Record<string, unknown> = {};
    let layout: unknown = null;
    for (const seed of SEEDS) {
      const m = warMapById(info.id, seed);
      perSeed[String(seed)] = scatterJson(m, true);
      if (!layout) layout = layoutJson(m);
    }
    maps[info.id] = { ...(layout as object), seeds: perSeed };
  }
  const island: Record<string, unknown> = {};
  for (const seed of SEEDS) island[String(seed)] = scatterJson(battleMap(seed));
  const isl = battleMap(1);
  maps.island = {
    ...layoutJson(isl),
    boxes: isl.boxes.map(boxJson),
    loot: isl.loot.map((l) => [l.x, l.z]),
    seeds: island,
  };
  return maps;
}

const payload = {
  note: "Sinh bởi scripts/unity/vectors/mapgen.ts. RNG: giá trị exact; đầu ra rải làm tròn 1e-6 m.",
  seeds: SEEDS,
  rng: buildRng(),
  maps: build(),
};

mkdirSync(dirname(outPath), { recursive: true });
const text = JSON.stringify(payload) + "\n";
writeFileSync(outPath, text, "utf8");
console.log(`Ghi ${outPath}: ${(text.length / 1024).toFixed(0)} KiB, ${payload.rng.subSeed.length} subSeed, ${payload.rng.next.length} RNG seed.`);

// ---------------------------------------------------------------- độ cao giải tích (terrain.json)
const terrainPath = join(repoRoot, "apps/unity/CoreTests~/Vectors/terrain.json");

/** Điểm cố định của mỗi bản đồ: lưới 15×15, 125 điểm LCG cố định (phủ hào, mép nước, vách), và 8 điểm quanh mỗi khu (trong và ngoài mép). */
function terrainPoints(half: number, sites: readonly { x: number; z: number; rx: number; rz: number }[]): [number, number][] {
  const pts: [number, number][] = [];
  const n = 15;
  for (let i = 0; i < n; i++) for (let j = 0; j < n; j++) pts.push([-half + (2 * half * (i + 0.5)) / n, -half + (2 * half * (j + 0.5)) / n]);
  let s = 20260101;
  const rnd = () => {
    s = (Math.imul(s, 1664525) + 1013904223) >>> 0;
    return s / 4294967296;
  };
  for (let k = 0; k < 125; k++) pts.push([-half + 2 * half * rnd(), -half + 2 * half * rnd()]);
  for (const site of sites)
    for (const [a, b] of [[1.05, 0], [-1.05, 0], [0, 1.05], [0, -1.05], [0.5, 0.5], [-0.5, -0.5], [1.4, 1.4], [-1.4, 0.2]])
      pts.push([site.x + a * site.rx, site.z + b * site.rz]);
  return pts;
}

function buildTerrain() {
  const maps: Record<string, { half: number; points: number[][] }> = {};
  const sample = (id: string, half: number, sites: readonly { x: number; z: number; rx: number; rz: number }[], heightAt: (x: number, z: number) => number) => {
    maps[id] = { half, points: terrainPoints(half, sites).map(([x, z]) => [x, z, heightAt(x, z)]) };
  };
  for (const info of WAR_MAP_LIST) {
    const m = warMapById(info.id, 1);
    sample(info.id, m.half ?? 0, m.sites, (x, z) => m.world.heightAt(x, z));
  }
  const isl = battleMap(1);
  sample("island", isl.half ?? 0, isl.sites, (x, z) => isl.world.heightAt(x, z));
  const nav = navalMap(1);
  sample("naval", NAVAL_HALF, [], (x, z) => nav.world.heightAt(x, z));
  return maps;
}

const terrainText = JSON.stringify({ note: "Sinh bởi scripts/unity/vectors/mapgen.ts. Độ cao giải tích TS (heightAt), float64 đầy đủ.", maps: buildTerrain() }) + "\n";
writeFileSync(terrainPath, terrainText, "utf8");
console.log(`Ghi ${terrainPath}: ${(terrainText.length / 1024).toFixed(0)} KiB.`);
