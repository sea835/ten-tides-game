import { readFileSync } from "node:fs";
import { join } from "node:path";
import { describe, expect, it } from "vitest";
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
  HELMETS,
  HITBOX,
  RARITY,
  REPAIR,
  SANDBAG,
  SIGHTS,
  SKIN,
  SKINS,
  SPOT,
  STREAK_WEAPONS,
  THROWABLES,
  WAR_MAP_LIST,
  WEAPON,
  WEAPONS,
} from "../../packages/content/src/index.ts";
import {
  TABLE_SPECS,
  TABLES_DIR,
  buildTables,
  normalizeForJson,
  sha1Of,
  type TableIndex,
} from "./tables.ts";

/** Nguồn sau đúng phép làm tròn của bản xuất (12 chữ số có nghĩa, xem normalizeNode trong tables.ts). */
const rounded = (v: unknown) => JSON.parse(JSON.stringify(v, (_k, x) => (typeof x === "number" ? Number(x.toPrecision(12)) : x)));

function assertAllFinite(val: unknown, path = "root") {
  if (typeof val === "number") {
    expect(Number.isFinite(val), `Non-finite number at ${path}: ${val}`).toBe(true);
    return;
  }
  if (Array.isArray(val)) {
    for (let i = 0; i < val.length; i++) assertAllFinite(val[i], `${path}[${i}]`);
    return;
  }
  if (val && typeof val === "object") {
    for (const [k, v] of Object.entries(val)) assertAllFinite(v, `${path}.${k}`);
  }
}

function assertUniqueIds(items: readonly { id: string }[], label: string) {
  const seen = new Set<string>();
  for (const item of items) {
    expect(typeof item.id, `${label} missing string id`).toBe("string");
    expect(item.id.length, `${label} empty id`).toBeGreaterThan(0);
    expect(seen.has(item.id), `${label} duplicate id "${item.id}"`).toBe(false);
    seen.add(item.id);
  }
}

describe("export:unity-tables", () => {
  const { index: builtIndex } = buildTables();
  const diskIndexRaw = readFileSync(join(TABLES_DIR, "index.json"), "utf8");
  const diskIndex = JSON.parse(diskIndexRaw) as TableIndex;

  it("index.json khớp danh sách bảng và sha1 của mọi tệp JSON trên đĩa", () => {
    expect(diskIndex).toEqual(builtIndex);
    expect(diskIndex.tables.map((t) => t.name)).toEqual(TABLE_SPECS.map((s) => s.name));
    for (const entry of diskIndex.tables) {
      const raw = readFileSync(join(TABLES_DIR, entry.file), "utf8");
      expect(sha1Of(raw)).toBe(entry.sha1);
      expect(Buffer.byteLength(raw, "utf8")).toBe(entry.bytes);
    }
  });

  it.each(TABLE_SPECS.map((spec) => [spec.name, spec] as const))(
    "bảng %s khớp nguồn sau chuẩn hoá JSON và không có NaN/Infinity",
    (_name, spec) => {
      const raw = readFileSync(join(TABLES_DIR, spec.file), "utf8");
      expect(raw).not.toMatch(/\b(?:NaN|Infinity|-Infinity)\b/);
      const parsed = JSON.parse(raw) as unknown;
      assertAllFinite(parsed, spec.file);

      const { data, skipped } = normalizeForJson(spec.source());
      if (skipped.length > 0 && parsed && typeof parsed === "object" && !Array.isArray(parsed)) {
        const { _skipped, ...rest } = parsed as Record<string, unknown>;
        expect(_skipped).toEqual(skipped);
        expect(rest).toEqual(data);
      } else {
        expect(parsed).toEqual(data);
      }
    },
  );

  it("khớp trực tiếp các hằng nguồn chính từ packages/content", () => {
    const readJson = (file: string) => JSON.parse(readFileSync(join(TABLES_DIR, file), "utf8"));

    expect(readJson("weapons.json")).toEqual({
      weapons: rounded(WEAPONS),
      streakWeapons: rounded(STREAK_WEAPONS),
    });
    expect(readJson("ammo.json")).toEqual(rounded(AMMO));
    expect(readJson("sights.json")).toEqual(rounded(SIGHTS));
    expect(readJson("attachments.json")).toEqual(rounded(ATTACHMENTS));
    expect(readJson("throwables.json")).toEqual(rounded(THROWABLES));
    expect(readJson("armor.json")).toEqual(rounded(ARMOR));
    expect(readJson("helmets.json")).toEqual(rounded(HELMETS));
    expect(readJson("hitbox.json")).toEqual(rounded(HITBOX));
    expect(readJson("ballistics.json").BULLET_GRAVITY).toBe(BULLET_GRAVITY);
    expect(readJson("classes.json")).toEqual(rounded(CLASSES));

    const gadgets = readJson("gadgets.json");
    expect(gadgets.GADGETS).toEqual(rounded(GADGETS));
    expect(gadgets.ADRENALINE).toEqual(rounded(ADRENALINE));
    expect(gadgets.SPOT).toEqual(rounded(SPOT));
    expect(gadgets.AMMO_BOX).toEqual(rounded(AMMO_BOX));
    expect(gadgets.SANDBAG).toEqual(rounded(SANDBAG));
    expect(gadgets.REPAIR).toEqual(rounded(REPAIR));
    expect(gadgets.AT_MINE).toEqual(rounded(AT_MINE));

    expect(readJson("skins.json")).toEqual(rounded(SKINS));
    expect(readJson("rarity.json")).toEqual(rounded(RARITY));
    expect(readJson("gacha.json")).toEqual(rounded(GACHA));
    expect(readJson("war_maps.json")).toEqual(rounded(WAR_MAP_LIST));
  });

  it("mọi id trong các bảng đều duy nhất", () => {
    const readJson = (file: string) => JSON.parse(readFileSync(join(TABLES_DIR, file), "utf8"));

    const weapons = readJson("weapons.json") as { weapons: { id: string }[]; streakWeapons: { id: string }[] };
    assertUniqueIds([...weapons.weapons, ...weapons.streakWeapons], "weapons");

    for (const [file, label] of [
      ["sights.json", "sights"],
      ["attachments.json", "attachments"],
      ["classes.json", "classes"],
    ] as const) {
      const rec = readJson(file) as Record<string, { id: string }>;
      assertUniqueIds(Object.values(rec), label);
      for (const [k, v] of Object.entries(rec)) expect(v.id).toBe(k);
    }

    const gadgets = readJson("gadgets.json") as { GADGETS: Record<string, { id: string }> };
    assertUniqueIds(Object.values(gadgets.GADGETS), "GADGETS");
    for (const [k, v] of Object.entries(gadgets.GADGETS)) expect(v.id).toBe(k);

    const streaks = readJson("streaks.json") as { STREAKS: Record<string, { id: string }> };
    assertUniqueIds(Object.values(streaks.STREAKS), "STREAKS");
    for (const [k, v] of Object.entries(streaks.STREAKS)) expect(v.id).toBe(k);

    assertUniqueIds(readJson("skins.json") as { id: string }[], "skins");
    assertUniqueIds(readJson("war_maps.json") as { id: string }[], "war_maps");

    const ships = readJson("naval_ships.json") as {
      ships: Record<string, { id: string; parts: { id: string }[] }>;
    };
    assertUniqueIds(Object.values(ships.ships), "naval_ships");
    for (const ship of Object.values(ships.ships)) {
      assertUniqueIds(ship.parts, `naval_ships.${ship.id}.parts`);
    }

    for (const file of ["armor.json", "helmets.json"]) {
      const arr = readJson(file) as { level: number }[];
      expect(new Set(arr.map((x) => x.level)).size).toBe(arr.length);
    }
  });

  it("normalizeForJson đổi Map/Set, bỏ hàm vào _skipped và chặn NaN/Infinity", () => {
    const sample = {
      weaponMap: WEAPON,
      skinMap: SKIN,
      tags: new Set(["a", "b"]),
      fn: () => 1,
      nested: { keep: 42, drop: () => 2 },
    };
    const { data, skipped } = normalizeForJson(sample);
    const out = data as { weaponMap: Record<string, unknown>; skinMap: Record<string, unknown>; tags: string[]; nested: { keep: number } };
    expect(out.weaponMap.akm).toEqual(rounded(WEAPON.get("akm")));
    expect(out.skinMap.gold).toEqual(rounded(SKIN.get("gold")));
    expect(out.tags).toEqual(["a", "b"]);
    expect(out.nested).toEqual({ keep: 42 });
    expect(skipped).toEqual(["fn", "nested.drop"]);

    expect(() => normalizeForJson({ bad: Number.NaN })).toThrow();
    expect(() => normalizeForJson({ bad: Number.POSITIVE_INFINITY })).toThrow();
  });
});
