import { seedRandom } from "./rng.ts";
// Headless bot-only war matches; detect stuck bots, cluster hotspots.
// Chạy: cd apps/server && npx tsx ../../scripts/bot-harness/harness.ts --maps frontier,dienbien --seeds 1,2 --secs 180 [--patch fixA,fixB] [--json out.json]
import { parseArgs } from "node:util";
import { PlayerState } from "../../packages/protocol/src/index.ts";
import { WAR_MAP_LIST, insideBox, boxAt, deckTop, WATER_LEVEL } from "../../packages/content/src/index.ts";
import { BattleRoom } from "../../apps/server/src/battle/BattleRoom.ts";
import { Bots } from "../../apps/server/src/battle/bots.ts";
import { Vehicles } from "../../apps/server/src/battle/vehicles.ts";
import { War } from "../../apps/server/src/battle/war.ts";
import { applyPatches } from "./patches.ts";
import { Openness } from "../../apps/server/src/battle/danger.ts";
import { NavGrid } from "../../apps/server/src/battle/nav.ts";

const { values } = parseArgs({
  args: process.argv.slice(2),
  options: {
    maps: { type: "string", default: WAR_MAP_LIST.map((m) => m.id).join(",") },
    seeds: { type: "string", default: "1,2" },
    secs: { type: "string", default: "180" },
    patch: { type: "string", default: "" },
    json: { type: "string", default: "" },
    top: { type: "string", default: "6" },
    quiet: { type: "boolean", default: false },
  },
});
const patches = values.patch ? values.patch.split(",") : [];
applyPatches(patches);

// ---- instrumentation: what each bot was trying to do this tick
interface Tick {
  steer: number; // ticks steer() called with a goal
  moving: number; // steer returned a direction
  gx: number;
  gz: number;
  rgx: number; // routed goal (after war route)
  rgz: number;
  wpx: number;
  wpz: number;
  unstick: number;
  path: number;
  stuckN: number;
  kind: string;
}
const ticks = new Map<object, Tick>(); // keyed by PlayerState
const P = Bots.prototype as any;
const origSteer = P.steer;
P.steer = function (p: PlayerState, b: any, gx: number, gz: number) {
  const r = origSteer.call(this, p, b, gx, gz);
  let t = ticks.get(p);
  if (!t) ticks.set(p, (t = { steer: 0, moving: 0, gx: 0, gz: 0, rgx: 0, rgz: 0, wpx: NaN, wpz: NaN, unstick: 0, path: 0, stuckN: 0, kind: "" }));
  t.steer++;
  if (r) t.moving++;
  t.gx = gx;
  t.gz = gz;
  t.rgx = b.pgx;
  t.rgz = b.pgz;
  const wp = b.path && b.path[Math.min(b.pathI, b.path.length - 1)];
  t.wpx = wp ? wp.x : NaN;
  t.wpz = wp ? wp.z : NaN;
  t.unstick = b.unstick > 0 ? 1 : 0;
  t.path = b.path ? b.path.length : 0;
  t.stuckN = b.stuckN;
  t.kind = b.tacKind + (b.retreat > 0 ? "/retreat" : "") + (b.target ? "/target" : "");
  return r;
};

// ---- chỉ số chiến đấu (pha 1 mục 5.8): K/D theo vai trò, thời gian sống, chết khi chạy ngoài bãi trống, số cờ chiếm,
// số vai trò trên sân, ms CPU của bots.tick.
interface Combat {
  kills: Record<string, number>;
  deaths: Record<string, number>;
  lifeSum: number;
  lifeN: number;
  openRunDeaths: number;
  captures: number;
  roleSamples: Record<string, number>;
  samples: number;
  botMs: number;
  /** Số ô A* đã duyệt (nghìn): đo khối lượng việc tìm đường, không nhiễu theo tải máy như botMs. */
  navK: number;
}
const freshCombat = (): Combat => ({ kills: {}, deaths: {}, lifeSum: 0, lifeN: 0, openRunDeaths: 0, captures: 0, roleSamples: {}, samples: 0, botMs: 0, navK: 0 });
let combat = freshCombat();
let simTime = 0;
let openness: Openness | null = null;
const spawnAt = new Map<object, number>();
const R = BattleRoom.prototype as any;
const origKill = R.kill;
R.kill = function (id: string, killer: string, weapon: string, headshot: boolean) {
  const p = this.state.players.get(id);
  if (p && p.alive && p.bot && p.role !== "tanker") {
    combat.deaths[p.role] = (combat.deaths[p.role] ?? 0) + 1;
    const k = this.state.players.get(killer);
    if (k && k !== p && k.team !== p.team) combat.kills[k.role] = (combat.kills[k.role] ?? 0) + 1;
    const t0 = spawnAt.get(p);
    if (t0 !== undefined) {
      combat.lifeSum += simTime - t0;
      combat.lifeN++;
    }
    if (p.moving && !p.vehicle && openness && openness.at(p.x, p.z) > 1.2) combat.openRunDeaths++;
  }
  return origKill.call(this, id, killer, weapon, headshot);
};
const origFlag = R.broadcastFlag;
R.broadcastFlag = function (...a: unknown[]) {
  combat.captures++;
  return origFlag.apply(this, a);
};
const origBotTick = P.tick;
P.tick = function (dt: number) {
  const t = performance.now();
  const r = origBotTick.call(this, dt);
  combat.botMs += performance.now() - t;
  return r;
};

const origFind = NavGrid.prototype.findPath;
NavGrid.prototype.findPath = function (this: NavGrid, ...a: Parameters<NavGrid["findPath"]>) {
  const before = this.expanded;
  const r = origFind.apply(this, a);
  combat.navK += (this.expanded - before) / 1000;
  return r;
};

function makeWar(mapId: string, seed: number, perSide = 50) {
  seedRandom(seed * 7919 + mapId.length);
  fakeNow = 1_800_000_000_000;
  const room = new BattleRoom();
  room.broadcast = (() => {}) as typeof room.broadcast;
  room.state.battleMode = "war";
  room.state.settings.warMap = mapId;
  room.bots = new Bots(room);
  room.vehicles = new Vehicles(room);
  room.war = new War(room);
  (room as any).setupMap(seed);
  room.state.bots = perSide;
  (room as any).startMatch();
  (room as any).beginBattle();
  return room;
}

interface Incident {
  map: string;
  seed: number;
  bot: string;
  t: number;
  x: number;
  z: number;
  y: number;
  dur: number;
  gx: number;
  gz: number;
  rgx: number;
  rgz: number;
  wpx: number;
  wpz: number;
  unstickFrac: number;
  kind: string;
  role: string;
}

const DT = 0.05;
// Đồng hồ giả theo giờ trận: phòng bốc seed thời tiết theo Date.now(), thời gian chờ khí tài, lệnh... dùng đồng hồ thật
// làm hai lần chạy cùng seed ra khác nhau. Giả đồng hồ thì kết quả lặp lại được.
let fakeNow = 1_800_000_000_000;
Date.now = () => fakeNow;
const SAMPLE = 0.5;
const WIN = 8; // seconds
const WN = WIN / SAMPLE;

function runOne(mapId: string, seed: number, secs: number) {
  const room = makeWar(mapId, seed);
  const s = room.state;
  combat = freshCombat();
  simTime = 0;
  openness = new Openness(room.map);
  spawnAt.clear();
  const wasAlive = new Map<object, boolean>();
  const hist = new Map<string, { x: number; z: number; ok: boolean; steerFrac: number; far: boolean }[]>();
  const stuckSince = new Map<string, number>();
  const incidents: Incident[] = [];
  let stuckBotSec = 0;
  let movingBotSec = 0;
  const t0 = performance.now();
  const nT = Math.round(secs / DT);
  const per = Math.round(SAMPLE / DT);
  const acc = new Map<object, { steer: number; moving: number; unstick: number }>();
  for (let k = 1; k <= nT; k++) {
    ticks.clear();
    fakeNow += DT * 1000;
    (room as any).tick(DT);
    for (const [pp, t] of ticks) {
      const a = acc.get(pp) ?? { steer: 0, moving: 0, unstick: 0 };
      a.steer += t.steer ? 1 : 0;
      a.moving += t.moving ? 1 : 0;
      a.unstick += t.unstick;
      acc.set(pp, a);
      lastTick.set(pp, t);
    }
    if (s.phase !== "battle") break;
    simTime = k * DT;
    for (const p of s.players.values()) {
      if (!p.bot) continue;
      if (p.alive && !wasAlive.get(p)) spawnAt.set(p, simTime);
      wasAlive.set(p, p.alive);
    }
    if (k % Math.round(5 / DT) === 0) {
      combat.samples++;
      for (const p of s.players.values()) if (p.bot && p.alive) combat.roleSamples[p.role] = (combat.roleSamples[p.role] ?? 0) + 1;
    }
    if (k % per) continue;
    const time = k * DT;
    for (const [id, p] of s.players) {
      if (!p.bot) continue;
      const a = acc.get(p) ?? { steer: 0, moving: 0, unstick: 0 };
      const lt = lastTick.get(p);
      const ok = p.alive && !p.vehicle;
      const steerFrac = a.steer / per;
      const far = !!lt && Math.hypot(lt.gx - p.x, lt.gz - p.z) > 3;
      let h = hist.get(id);
      if (!h) hist.set(id, (h = []));
      h.push({ x: p.x, z: p.z, ok, steerFrac, far });
      if (h.length > WN) h.shift();
      const usk = a.unstick / per;
      acc.delete(p);
      if (ok && steerFrac > 0.5) movingBotSec += SAMPLE;
      // stuck: full window alive, steering toward a far goal ≥80% of the time, displacement small
      let stuck = false;
      if (h.length === WN && h.every((e) => e.ok && e.steerFrac >= 0.8) && h[h.length - 1]!.far) {
        let mx = 0;
        for (const e of h) mx = Math.max(mx, Math.hypot(e.x - h[0]!.x, e.z - h[0]!.z));
        stuck = mx < 1.5;
      }
      if (stuck) {
        stuckBotSec += SAMPLE;
        if (!stuckSince.has(id)) {
          stuckSince.set(id, time);
          incidents.push({ map: mapId, seed, bot: id, t: time, x: p.x, z: p.z, y: p.y, dur: WIN, gx: lt!.gx, gz: lt!.gz, rgx: lt!.rgx, rgz: lt!.rgz, wpx: lt!.wpx, wpz: lt!.wpz, unstickFrac: usk, kind: lt!.kind, role: p.role });
        } else {
          const inc = [...incidents].reverse().find((i) => i.bot === id)!;
          inc.dur = WIN + (time - stuckSince.get(id)!);
          inc.unstickFrac = Math.max(inc.unstickFrac, usk);
        }
      } else stuckSince.delete(id);
    }
  }
  const ms = performance.now() - t0;
  return { room, incidents, stuckBotSec, movingBotSec, ms, combat };
}
const lastTick = new Map<object, Tick>();

// ---- describe a location
function describe(room: BattleRoom, x: number, z: number) {
  const map = room.map;
  const bots = room.bots as any;
  const nav = bots.nav();
  const h = bots.height(x, z);
  const terr = map.world.heightAt(x, z);
  const near: string[] = [];
  const seen = new Set<number>();
  for (let dx = -2; dx <= 2; dx += 0.5)
    for (let dz = -2; dz <= 2; dz += 0.5)
      for (const y of [0.3, 0.9, 1.6]) {
        const b = boxAt(map.index, x + dx, h + y, z + dz, 0);
        if (!b) continue;
        const i = map.boxes.indexOf(b);
        if (seen.has(i)) continue;
        seen.add(i);
        near.push(`#${i}:${b.mat}/${b.part ?? "-"}${b.deck ? "/deck" : ""} c(${b.x.toFixed(1)},${b.y.toFixed(1)},${b.z.toFixed(1)}) ${b.w.toFixed(1)}x${b.h.toFixed(1)}x${b.d.toFixed(1)} rot${b.rot.toFixed(2)}${b.pitch ? ` pitch${b.pitch.toFixed(2)}` : ""}`);
      }
  // slope
  let slope = 0;
  for (const [ax, az] of [[1, 0], [0, 1], [-1, 0], [0, -1]]) slope = Math.max(slope, Math.abs(bots.height(x + ax!, z + az!) - h));
  const site = map.sites.find((st) => Math.hypot(st.x - x, st.z - z) < Math.max(st.rx, st.rz) + 10);
  const flag = [...room.state.flags.values()].find((f) => Math.hypot(f.x - x, f.z - z) < f.r + 15);
  return {
    h: +h.toFixed(2),
    terr: +terr.toFixed(2),
    deck: Number.isFinite(deckTop(map.index, x, z)) ? +deckTop(map.index, x, z).toFixed(2) : null,
    water: h < WATER_LEVEL,
    slope1m: +slope.toFixed(2),
    walk: nav.walkable(x, z),
    inBox: insideBox(map.index, x, h + 0.9, z, 0.35),
    site: site ? `${site.id}(${site.kind})` : "",
    flag: flag ? `${flag.id} d=${Math.hypot(flag.x - x, flag.z - z).toFixed(0)} r=${flag.r}` : "",
    boxes: near.slice(0, 6),
  };
}

// ---- main
const maps = values.maps.split(",");
const seeds = values.seeds.split(",").map(Number);
const secs = Number(values.secs);
const all: any[] = [];
const summary: any[] = [];
const combats: Combat[] = [];
for (const mapId of maps) {
  for (const seed of seeds) {
    const r = runOne(mapId, seed, secs);
    const cl = new Map<string, Incident[]>();
    for (const i of r.incidents) {
      const key = `${Math.round(i.x / 6)}:${Math.round(i.z / 6)}`;
      (cl.get(key) ?? cl.set(key, []).get(key)!).push(i);
    }
    const hot = [...cl.values()].sort((a, b) => b.length - a.length);
    const c = r.combat;
    const deaths = Object.values(c.deaths).reduce((n, v) => n + v, 0);
    summary.push({ map: mapId, seed, incidents: r.incidents.length, stuckBotSec: r.stuckBotSec, movingBotSec: Math.round(r.movingBotSec), hot2plus: hot.filter((h) => h.length >= 2).reduce((n, h) => n + h.length, 0), ms: Math.round(r.ms), botMs: Math.round(c.botMs), navK: Math.round(c.navK), deaths, life: +(c.lifeSum / Math.max(1, c.lifeN)).toFixed(1), openRun: c.openRunDeaths, caps: c.captures, wx: `${r.room.state.weather}@${r.room.state.clock.toFixed(2)}` });
    combats.push(c);
    if (!values.quiet) {
      console.log(`\n=== ${mapId} seed ${seed}: ${r.incidents.length} incidents, ${r.stuckBotSec}s stuck-bot-time / ${Math.round(r.movingBotSec)}s moving, ${Math.round(r.ms)}ms`);
      for (const h of hot.slice(0, Number(values.top))) {
        const x = h.reduce((n, i) => n + i.x, 0) / h.length;
        const z = h.reduce((n, i) => n + i.z, 0) / h.length;
        const d = describe(r.room, x, z);
        const i0 = h[0]!;
        console.log(`  [${h.length}] @(${x.toFixed(1)},${z.toFixed(1)}) dur~${(h.reduce((n, i) => n + i.dur, 0) / h.length).toFixed(0)}s kinds=${[...new Set(h.map((i) => i.kind + ":" + i.role))].join(",")}`);
        console.log(`      goal(${i0.gx.toFixed(1)},${i0.gz.toFixed(1)}) routed(${i0.rgx.toFixed(1)},${i0.rgz.toFixed(1)}) wp(${i0.wpx.toFixed(1)},${i0.wpz.toFixed(1)}) unstick=${i0.unstickFrac.toFixed(2)}`);
        console.log(`      ${JSON.stringify(d)}`);
      }
    }
    all.push(...r.incidents);
  }
}
console.log("\nSUMMARY");
console.table(summary);
console.log("TOTAL incidents", summary.reduce((n, s) => n + s.incidents, 0), "stuck-bot-sec", summary.reduce((n, s) => n + s.stuckBotSec, 0));
{
  const sum = (f: (c: Combat) => number) => combats.reduce((n, c) => n + f(c), 0);
  const roles = [...new Set(combats.flatMap((c) => [...Object.keys(c.deaths), ...Object.keys(c.roleSamples)]))].sort();
  const deaths = sum((c) => Object.values(c.deaths).reduce((n, v) => n + v, 0));
  console.log("COMBAT life(avg s)", (sum((c) => c.lifeSum) / Math.max(1, sum((c) => c.lifeN))).toFixed(1), "deaths", deaths, "openRunDeaths", sum((c) => c.openRunDeaths), `(${((100 * sum((c) => c.openRunDeaths)) / Math.max(1, deaths)).toFixed(1)}%)`, "captures", sum((c) => c.captures), "botMs", Math.round(sum((c) => c.botMs)), "navK", Math.round(sum((c) => c.navK)));
  console.table(Object.fromEntries(roles.map((r) => [r, { kills: sum((c) => c.kills[r] ?? 0), deaths: sum((c) => c.deaths[r] ?? 0), kd: +(sum((c) => c.kills[r] ?? 0) / Math.max(1, sum((c) => c.deaths[r] ?? 0))).toFixed(2), onField: +(sum((c) => c.roleSamples[r] ?? 0) / Math.max(1, sum((c) => c.samples))).toFixed(1) }])));
}
if (values.json) (await import("node:fs")).writeFileSync(values.json, JSON.stringify({ summary, all }, null, 1));
