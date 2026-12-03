import { seedRandom } from "./rng.ts";
// Trace one bot near a location: per-tick position, steer dir, unstick state.
import { PlayerState } from "../../packages/protocol/src/index.ts";
import { BattleRoom } from "../../apps/server/src/battle/BattleRoom.ts";
import { Bots } from "../../apps/server/src/battle/bots.ts";
import { Vehicles } from "../../apps/server/src/battle/vehicles.ts";
import { War } from "../../apps/server/src/battle/war.ts";
const [mapId, seedS, botId, fromS, toS] = process.argv.slice(2);
seedRandom(Number(seedS) * 7919 + mapId!.length);
const room = new BattleRoom();
room.broadcast = (() => {}) as any;
room.state.battleMode = "war";
room.state.settings.warMap = mapId!;
room.bots = new Bots(room); room.vehicles = new Vehicles(room); room.war = new War(room);
(room as any).setupMap(Number(seedS)); room.state.bots = 50; (room as any).startMatch(); (room as any).beginBattle();
const P = Bots.prototype as any;
const oS = P.steer, oM = P.stepMove;
let log = false;
P.steer = function (p: any, b: any, gx: number, gz: number) { const r = oS.call(this, p, b, gx, gz); if (log && room.state.players.get(botId!) === p) console.log(`  steer goal(${gx.toFixed(1)},${gz.toFixed(1)}) pg(${b.pgx.toFixed(1)},${b.pgz.toFixed(1)}) path=${JSON.stringify(b.path?.slice(b.pathI, b.pathI + 3).map((q: any) => [+q.x.toFixed(1), +q.z.toFixed(1)]))} unstick=${b.unstick.toFixed(2)} u(${b.ux.toFixed(1)},${b.uz.toFixed(1)}) dir=${r ? r.map((v: number) => v.toFixed(2)) : null}`); return r; };
P.stepMove = function (p: any, b: any, mx: number, mz: number, speed: number, dt: number) { const x = p.x, z = p.z; oM.call(this, p, b, mx, mz, speed, dt); if (log && room.state.players.get(botId!) === p) console.log(`  move m(${mx.toFixed(2)},${mz.toFixed(2)}) sp=${speed} (${x.toFixed(2)},${z.toFixed(2)})->(${p.x.toFixed(2)},${p.z.toFixed(2)}) y=${p.y.toFixed(2)} stuckN=${b.stuckN}`); };
const from = Number(fromS), to = Number(toS);
for (let k = 0; k * 0.05 < to; k++) { log = k * 0.05 >= from && k % 4 === 0; if (log) console.log(`t=${(k * 0.05).toFixed(2)}`); (room as any).tick(0.05); }
