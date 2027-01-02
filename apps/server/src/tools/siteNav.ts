// Kiểm đường vào cứ điểm bằng đúng lưới dẫn đường của máy: từ 16 hướng cách cờ 60 m tìm đường tới cờ.
// Chạy: npx tsx src/tools/siteNav.ts --map dienbien --flag D   (bỏ --flag là mọi cờ)

import { pathToFileURL } from "node:url";
import { parseArgs } from "node:util";
import { WAR_MAP_LIST, warMapId } from "@tentides/content";
import { BattleRoom } from "../battle/BattleRoom.ts";
import { Bots } from "../battle/bots.ts";

const DIRECTIONS = 16;
const FROM = 60;
/** Điểm cuối cách cờ chừng này (m) là tới: một ô lưới rưỡi. */
const ARRIVE = 2.5;

export interface SiteNavResult {
  flag: string;
  /** Số hướng có chỗ đứng để xuất phát (hướng ra biển thì không tính). */
  starts: number;
  reached: number;
  /** Chỗ tắc: hướng (độ, 0 là +z) và điểm cuối cùng đường đi tới được. */
  stuck: { deg: number; x: number; z: number }[];
}

export function siteNav(mapId: string, flag?: string, seed = 1): SiteNavResult[] {
  const room = new BattleRoom();
  try {
    room.state.battleMode = "war";
    room.state.settings.warMap = warMapId(mapId);
    room.bots = new Bots(room);
    (room as unknown as { setupMap: (seed: number) => void }).setupMap(seed);
    const nav = room.bots.nav();
    return room.map.flags!.filter((f) => !flag || f.id === flag).map((f) => {
      const out: SiteNavResult = { flag: f.id, starts: 0, reached: 0, stuck: [] };
      for (let k = 0; k < DIRECTIONS; k++) {
        const a = (k / DIRECTIONS) * Math.PI * 2;
        const from = nav.nearestWalkable(f.x + Math.sin(a) * FROM, f.z + Math.cos(a) * FROM, 8);
        if (!from) continue;
        out.starts++;
        const end = nav.findPath(from.x, from.z, f.x, f.z, 60_000)?.at(-1) ?? from;
        if (Math.hypot(end.x - f.x, end.z - f.z) <= ARRIVE) out.reached++;
        else out.stuck.push({ deg: (k * 360) / DIRECTIONS, x: Math.round(end.x), z: Math.round(end.z) });
      }
      return out;
    });
  } finally {
    room.onDispose();
  }
}

if (import.meta.url === pathToFileURL(process.argv[1] ?? "").href) {
  const { values } = parseArgs({ args: process.argv.slice(2).filter((a) => a !== "--"), options: { map: { type: "string", default: "dienbien" }, flag: { type: "string" } } });
  if (!WAR_MAP_LIST.some((m) => m.id === values.map)) throw new Error(`--map phải là một trong: ${WAR_MAP_LIST.map((m) => m.id).join(", ")}`);
  for (const r of siteNav(values.map!, values.flag?.toUpperCase())) {
    const stuck = r.stuck.map((s) => `${s.deg}° tắc ở (${s.x}, ${s.z})`).join(" · ");
    console.log(`Cờ ${r.flag}: ${r.reached}/${r.starts} đường tới được (bỏ ${DIRECTIONS - r.starts} hướng không có chỗ đứng)${stuck ? ` · ${stuck}` : ""}`);
  }
}
