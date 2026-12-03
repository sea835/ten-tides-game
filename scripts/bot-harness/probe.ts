// Why can't a bot step from (x,z) toward heading? Prints per-offset failure reason, and nav view.
import { seedRandom } from "./rng.ts";
import { boxAt, WATER_LEVEL } from "../../packages/content/src/index.ts";
import { BattleRoom } from "../../apps/server/src/battle/BattleRoom.ts";
import { Bots } from "../../apps/server/src/battle/bots.ts";
import { Vehicles } from "../../apps/server/src/battle/vehicles.ts";
import { War } from "../../apps/server/src/battle/war.ts";
const [mapId, seedS, xs, zs, tx, tz, ys] = process.argv.slice(2);
seedRandom(1);
const room = new BattleRoom();
room.broadcast = (() => {}) as any;
room.state.battleMode = "war"; room.state.settings.warMap = mapId!;
room.bots = new Bots(room); room.vehicles = new Vehicles(room); room.war = new War(room);
(room as any).setupMap(Number(seedS));
const bots = room.bots as any, map = room.map, nav = bots.nav();
const x = +xs!, z = +zs!;
const py = ys ? +ys : bots.height(x, z);
const base = Math.atan2(+tx! - x, +tz! - z);
console.log(`at (${x},${z}) y=${py.toFixed(2)} terrain=${map.world.heightAt(x, z).toFixed(2)} grid=${bots.height(x,z).toFixed(2)} walk=${nav.walkable(x, z)} clearLine->target=${nav.clearLine(x, z, +tx!, +tz!)}`);
for (const off of [0, 0.5, -0.5, 1.0, -1.0]) {
  const a = base + off;
  for (const step of [0.39, 0.25]) {
    const nx = x + Math.sin(a) * step, nz = z + Math.cos(a) * step, ny = bots.height(nx, nz);
    const b = boxAt(map.index, nx, ny + 0.9, nz, 0.35);
    const why = ny < WATER_LEVEL - 0.7 ? "deep" : ny - py > 0.8 ? `step ${(ny - py).toFixed(2)}` : b ? `box ${map.boxes.indexOf(b)} ${b.mat}/${b.part} c(${b.x.toFixed(1)},${b.y.toFixed(1)},${b.z.toFixed(1)}) ${b.w.toFixed(2)}x${b.h.toFixed(2)}x${b.d.toFixed(2)} rot${b.rot.toFixed(2)} pitch${b.pitch.toFixed(2)} solid${b.solid}` : "ok";
    console.log(`  off ${off} step ${step}: ${why}`);
  }
}
// height profile along the line to target
const L = Math.hypot(+tx! - x, +tz! - z);
let s = "";
for (let t = 0; t <= Math.min(L, 15); t += 0.5) s += bots.height(x + Math.sin(base) * t, z + Math.cos(base) * t).toFixed(1) + " ";
console.log("height profile 0.5m:", s);
const cur = boxAt(map.index, x, py + 0.9, z, 0.35);
console.log("current inside pad:", cur ? map.boxes.indexOf(cur) : null);
for (let k = 0; k < 16; k++) { const a = (k / 16) * Math.PI * 2; const nx = x + Math.sin(a) * 0.39, nz = z + Math.cos(a) * 0.39; const ny = bots.height(nx, nz); const b = boxAt(map.index, nx, ny + 0.9, nz, 0.35); process.stdout.write(`${(a*180/Math.PI).toFixed(0)}:${b ? "X" : ny - py > 0.8 ? "S" : "."} `); }
console.log();
