// List boxes near (x,z) within r, plus nav cell map (# blocked, . open) around it.
import { seedRandom } from "./rng.ts";
import { BattleRoom } from "../../apps/server/src/battle/BattleRoom.ts";
import { Bots } from "../../apps/server/src/battle/bots.ts";
import { Vehicles } from "../../apps/server/src/battle/vehicles.ts";
import { War } from "../../apps/server/src/battle/war.ts";
const [mapId, seedS, xs, zs, rs] = process.argv.slice(2);
seedRandom(1);
const room = new BattleRoom(); room.broadcast = (() => {}) as any;
room.state.battleMode = "war"; room.state.settings.warMap = mapId!;
room.bots = new Bots(room); room.vehicles = new Vehicles(room); room.war = new War(room);
(room as any).setupMap(Number(seedS));
const x = +xs!, z = +zs!, r = +(rs ?? 8);
const map = room.map, nav = (room.bots as any).nav();
map.boxes.forEach((b, i) => { if (b.solid && Math.hypot(b.x - x, b.z - z) < r + Math.max(b.w, b.d) / 2) console.log(`#${i} ${b.mat}/${b.part ?? "-"} c(${b.x.toFixed(2)},${b.y.toFixed(2)},${b.z.toFixed(2)}) ${b.w}x${b.h}x${b.d} rot${b.rot.toFixed(2)} pitch${b.pitch.toFixed(2)}`); });
console.log("war bases", JSON.stringify(map.war?.bases));
for (let zz = z + r; zz >= z - r; zz -= 1.5) { let s = ""; for (let xx = x - r; xx <= x + r; xx += 1.5) s += nav.walkable(xx, zz) ? "." : "#"; console.log(zz.toFixed(1).padStart(7), s); }
