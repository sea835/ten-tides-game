// Xuất mọi bảng dữ liệu tĩnh từ packages/content ra JSON cho client Unity (UNITY-PORT-PLAN.md, P1.1).
// Không chép tay số liệu: đổi packages/content thì chạy lại `pnpm export:unity-tables`.
import { createHash } from "node:crypto";
import { mkdirSync, writeFileSync } from "node:fs";
import { dirname, join, resolve } from "node:path";
import { fileURLToPath, pathToFileURL } from "node:url";
import { parseArgs } from "node:util";
import {
  ADRENALINE,
  AMMO,
  AMMO_BOX,
  ARMOR,
  AT_MINE,
  ATTACHMENTS,
  BULLET_GRAVITY,
  CLASSES,
  GACHA,
  GADGETS,
  GADGET_ID_LIST,
  HELMETS,
  HITBOX,
  M203,
  PEN_DAMAGE,
  PEN_MAX,
  RARITY,
  REPAIR,
  SANDBAG,
  SIGHTS,
  SKINS,
  SPOT,
  STREAK_WEAPONS,
  TANK,
  THROWABLES,
  WAR_MAP_LIST,
  WEAPONS,
} from "../../packages/content/src/index.ts";
import * as aircraftMod from "../../packages/content/src/aircraft.ts";
import * as ballisticsMod from "../../packages/content/src/ballistics.ts";
import * as navalShipsMod from "../../packages/content/src/navalShips.ts";
import * as streaksMod from "../../packages/content/src/streaks.ts";
import * as vehiclesMod from "../../packages/content/src/vehicles.ts";

export const REPO_ROOT = resolve(dirname(fileURLToPath(import.meta.url)), "../..");
export const TABLES_DIR = join(REPO_ROOT, "apps/unity/Assets/Data/Tables");

const SKIP = Symbol("skip");

function isPlainObject(v: unknown): v is Record<string, unknown> {
  return typeof v === "object" && v !== null && !Array.isArray(v);
}

function normalizeNode(val: unknown, path: string, skipped: string[]): unknown {
  if (typeof val === "function") {
    skipped.push(path || "<root>");
    return SKIP;
  }
  if (val === undefined) return SKIP;
  if (typeof val === "number") {
    if (!Number.isFinite(val)) throw new Error(`Giá trị số không hữu hạn tại "${path}": ${val}`);
    // 12 chữ số có nghĩa: Math.sin/cos lệch bit cuối giữa các bản V8 (Node 20 vs 24), không làm tròn thì tệp xuất đổi theo máy.
    return Number(val.toPrecision(12));
  }
  if (val === null || typeof val === "string" || typeof val === "boolean") return val;
  if (val instanceof Map) {
    const out: Record<string, unknown> = {};
    const entries = Array.from(val.entries()).sort(([a], [b]) => {
      const sa = String(a);
      const sb = String(b);
      return sa < sb ? -1 : sa > sb ? 1 : 0;
    });
    for (const [k, v] of entries) {
      const key = String(k);
      const next = path ? `${path}.${key}` : key;
      const norm = normalizeNode(v, next, skipped);
      if (norm !== SKIP) out[key] = norm;
    }
    return out;
  }
  if (val instanceof Set) {
    const out: unknown[] = [];
    let i = 0;
    for (const item of val.values()) {
      const norm = normalizeNode(item, `${path}[${i}]`, skipped);
      if (norm !== SKIP) out.push(norm);
      i++;
    }
    return out;
  }
  if (Array.isArray(val)) {
    const out: unknown[] = [];
    for (let i = 0; i < val.length; i++) {
      const norm = normalizeNode(val[i], `${path}[${i}]`, skipped);
      if (norm !== SKIP) out.push(norm);
    }
    return out;
  }
  if (typeof val === "object") {
    const out: Record<string, unknown> = {};
    const entries = Object.entries(val).sort(([a], [b]) => (a < b ? -1 : a > b ? 1 : 0));
    for (const [k, v] of entries) {
      const next = path ? `${path}.${k}` : k;
      const norm = normalizeNode(v, next, skipped);
      if (norm !== SKIP) out[k] = norm;
    }
    return out;
  }
  throw new Error(`Kiểu không hỗ trợ JSON tại "${path}": ${typeof val}`);
}

/** Chuẩn hoá giá trị JS thành JSON hợp lệ: đổi Map → object, Set → array, bỏ hàm vào `skipped`, chặn NaN/Infinity. */
export function normalizeForJson(source: unknown): { data: unknown; skipped: string[] } {
  const skipped: string[] = [];
  const norm = normalizeNode(source, "", skipped);
  skipped.sort();
  return { data: norm === SKIP ? {} : norm, skipped };
}

export interface TableSpec {
  name: string;
  file: string;
  source: () => unknown;
  countOf: (data: unknown) => number;
}

export function buildShipsFromBuilders() {
  return Object.fromEntries(
    Object.entries(navalShipsMod.SHIP_BUILDERS).map(([k, build]) => [k, build()]),
  );
}

export const TABLE_SPECS: readonly TableSpec[] = [
  {
    name: "weapons",
    file: "weapons.json",
    source: () => ({ weapons: WEAPONS, streakWeapons: STREAK_WEAPONS }),
    countOf: () => WEAPONS.length + STREAK_WEAPONS.length,
  },
  {
    name: "ammo",
    file: "ammo.json",
    source: () => AMMO,
    countOf: (d) => Object.keys(d as Record<string, unknown>).length,
  },
  {
    name: "sights",
    file: "sights.json",
    source: () => SIGHTS,
    countOf: (d) => Object.keys(d as Record<string, unknown>).length,
  },
  {
    name: "attachments",
    file: "attachments.json",
    source: () => ATTACHMENTS,
    countOf: (d) => Object.keys(d as Record<string, unknown>).length,
  },
  {
    name: "throwables",
    file: "throwables.json",
    source: () => THROWABLES,
    countOf: (d) => Object.keys(d as Record<string, unknown>).length,
  },
  {
    name: "armor",
    file: "armor.json",
    source: () => ARMOR,
    countOf: (d) => (d as unknown[]).length,
  },
  {
    name: "helmets",
    file: "helmets.json",
    source: () => HELMETS,
    countOf: (d) => (d as unknown[]).length,
  },
  {
    name: "hitbox",
    file: "hitbox.json",
    source: () => HITBOX,
    countOf: (d) => Object.keys(d as Record<string, unknown>).length,
  },
  {
    name: "ballistics",
    file: "ballistics.json",
    source: () => ({ BULLET_GRAVITY, PEN_MAX, PEN_DAMAGE, ...ballisticsMod }),
    countOf: (d) => Object.keys(d as Record<string, unknown>).length,
  },
  {
    name: "classes",
    file: "classes.json",
    source: () => CLASSES,
    countOf: (d) => Object.keys(d as Record<string, unknown>).length,
  },
  {
    name: "gadgets",
    file: "gadgets.json",
    source: () => ({ GADGETS, GADGET_ID_LIST, ADRENALINE, M203, SPOT, AMMO_BOX, SANDBAG, REPAIR, AT_MINE }),
    countOf: () => Object.keys(GADGETS).length,
  },
  {
    name: "skins",
    file: "skins.json",
    source: () => SKINS,
    countOf: (d) => (d as unknown[]).length,
  },
  {
    name: "rarity",
    file: "rarity.json",
    source: () => RARITY,
    countOf: (d) => Object.keys(d as Record<string, unknown>).length,
  },
  {
    name: "gacha",
    file: "gacha.json",
    source: () => GACHA,
    countOf: (d) => Object.keys(d as Record<string, unknown>).length,
  },
  {
    name: "vehicles",
    file: "vehicles.json",
    source: () => ({ TANK, ...vehiclesMod }),
    countOf: (d) => Object.keys(d as Record<string, unknown>).length,
  },
  {
    name: "aircraft",
    file: "aircraft.json",
    source: () => ({ ...aircraftMod }),
    countOf: (d) => Object.keys(d as Record<string, unknown>).length,
  },
  {
    name: "naval_ships",
    file: "naval_ships.json",
    source: () => ({
      ships: buildShipsFromBuilders(),
      halfBeamAt: navalShipsMod.halfBeamAt,
      deckAt: navalShipsMod.deckAt,
    }),
    countOf: (d) => Object.keys((d as { ships: Record<string, unknown> }).ships).length,
  },
  {
    name: "streaks",
    file: "streaks.json",
    source: () => ({ ...streaksMod }),
    countOf: () => Object.keys(streaksMod.STREAKS).length,
  },
  {
    name: "war_maps",
    file: "war_maps.json",
    source: () => WAR_MAP_LIST,
    countOf: (d) => (d as unknown[]).length,
  },
];

export interface BuiltTable {
  name: string;
  file: string;
  payload: unknown;
  json: string;
  sha1: string;
  bytes: number;
  count: number;
  skipped: string[];
}

export interface TableIndex {
  format: "tentides-unity-tables";
  version: 1;
  generatedBy: string;
  tables: {
    name: string;
    file: string;
    sha1: string;
    bytes: number;
    count: number;
    skipped: string[];
  }[];
}

export function sha1Of(text: string): string {
  return createHash("sha1").update(text, "utf8").digest("hex");
}

export function buildTables(): { tables: BuiltTable[]; index: TableIndex; indexJson: string } {
  const tables: BuiltTable[] = [];
  for (const spec of TABLE_SPECS) {
    const { data, skipped } = normalizeForJson(spec.source());
    const payload = skipped.length > 0
      ? isPlainObject(data)
        ? { ...data, _skipped: skipped }
        : { items: data, _skipped: skipped }
      : data;
    const json = JSON.stringify(payload, null, 2) + "\n";
    const sha1 = sha1Of(json);
    tables.push({
      name: spec.name,
      file: spec.file,
      payload,
      json,
      sha1,
      bytes: Buffer.byteLength(json, "utf8"),
      count: spec.countOf(data),
      skipped,
    });
  }
  const index: TableIndex = {
    format: "tentides-unity-tables",
    version: 1,
    generatedBy: "scripts/unity/tables.ts (pnpm export:unity-tables)",
    tables: tables.map(({ name, file, sha1, bytes, count, skipped }) => ({
      name,
      file,
      sha1,
      bytes,
      count,
      skipped,
    })),
  };
  const indexJson = JSON.stringify(index, null, 2) + "\n";
  return { tables, index, indexJson };
}

export function writeTables(dir = TABLES_DIR): { tables: BuiltTable[]; index: TableIndex } {
  mkdirSync(dir, { recursive: true });
  const { tables, index, indexJson } = buildTables();
  for (const t of tables) writeFileSync(join(dir, t.file), t.json, "utf8");
  writeFileSync(join(dir, "index.json"), indexJson, "utf8");
  return { tables, index };
}

function main() {
  const { values } = parseArgs({
    args: process.argv.slice(2).filter((a) => a !== "--"),
    options: {
      out: { type: "string" },
    },
  });
  const dir = values.out ? resolve(values.out) : TABLES_DIR;
  const t0 = performance.now();
  const { tables } = writeTables(dir);
  console.log(`Đã xuất ${tables.length} bảng dữ liệu → ${dir} (${Math.round(performance.now() - t0)} ms)`);
  for (const t of tables) {
    const skipNote = t.skipped.length ? ` (bỏ ${t.skipped.length} hàm)` : "";
    console.log(`  ${t.file}: ${t.count} mục, ${(t.bytes / 1024).toFixed(1)} KiB, sha1 ${t.sha1.slice(0, 10)}${skipNote}`);
  }
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) main();
