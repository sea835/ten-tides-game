// Công cụ đo nhịp độ trận chiến (War mode, chạy tại chỗ không qua mạng, thời gian mô phỏng nhanh tối đa).
// Chạy: pnpm --filter @tentides/server pace -- --map dienbien --bots 99 --minutes 10 --seed 1 --runs 3

import { mkdir, writeFile } from "node:fs/promises";
import { join, resolve } from "node:path";
import { parseArgs } from "node:util";
import { TANK, WAR_MAP_LIST, WEAPON, makeRand, warMapId } from "@tentides/content";
import type { PlayerState } from "@tentides/protocol";
import { BattleRoom } from "../battle/BattleRoom.ts";
import { Bots } from "../battle/bots.ts";
import { Openness } from "../battle/danger.ts";
import { BARE, GAP } from "../battle/squadTactics.ts";
import { clampBots } from "../battle/settings.ts";
import { Vehicles } from "../battle/vehicles.ts";
import { WAR_TICKETS, War } from "../battle/war.ts";
import {
  FlagTracker,
  GridHeatmap,
  PaceTracker,
  aggregateFlags,
  summarizeLives,
  type DistributionSummary,
  type FlagRef,
  type FlagTrackerSummary,
  type GridCellRank,
  type LifeRecord,
  type LivesSummary,
} from "./paceStats.ts";

const TICK_DT = 0.05;
const LOS_RANGE_SQ = 60 * 60;
const BASE_EPOCH_MS = 1_700_000_000_000;

interface CliConfig {
  map: string;
  mapName: string;
  bots: number;
  perSide: number;
  minutes: number;
  seed: number;
  runs: number;
  out: string | null;
  /** Đối chứng: đổi căn cứ (kéo theo cờ cho sẵn) hai phe, để biết lệch theo phía bản đồ hay theo tên phe. */
  swap: boolean;
  /** Nhật ký một tổ (vd "blue:3") theo thời gian, chỉ trận đầu. */
  squad: string;
}

function parseCli(): CliConfig {
  const { values } = parseArgs({
    args: process.argv.slice(2).filter((a) => a !== "--"),
    options: {
      map: { type: "string", default: "dienbien" },
      bots: { type: "string", default: "99" },
      minutes: { type: "string", default: "10" },
      seed: { type: "string", default: "1" },
      runs: { type: "string", default: "3" },
      out: { type: "string" },
      swap: { type: "boolean", default: false },
      squad: { type: "string", default: "" },
    },
  });

  const mapRaw = values.map;
  if (!WAR_MAP_LIST.some((m) => m.id === mapRaw)) {
    throw new Error(`--map phải là một trong: ${WAR_MAP_LIST.map((m) => m.id).join(", ")}`);
  }
  const map = warMapId(mapRaw);
  const mapName = WAR_MAP_LIST.find((m) => m.id === map)?.name ?? map;

  const bots = Number(values.bots);
  const minutes = Number(values.minutes);
  const seed = Number(values.seed);
  const runs = Number(values.runs);
  if (!Number.isFinite(bots) || bots < 1) throw new Error("--bots phải là số dương");
  if (!Number.isFinite(minutes) || minutes <= 0) throw new Error("--minutes phải > 0");
  if (!Number.isInteger(seed) || seed < 1) throw new Error("--seed phải là số nguyên >= 1");
  if (!Number.isInteger(runs) || runs < 1) throw new Error("--runs phải là số nguyên >= 1");

  const perSide = clampBots("war", Math.ceil(bots / 2));
  return {
    map,
    mapName,
    bots: Math.round(bots),
    perSide,
    minutes,
    seed,
    runs,
    out: values.out ? resolve(values.out) : null,
    swap: values.swap,
    squad: values.squad,
  };
}

/** Đổi mọi thứ của bản đồ gắn theo màu phe (căn cứ, khoảng tiến ra khi hồi sinh, sân đỗ); gọi lần nữa là trả lại. */
function swapSides(room: BattleRoom) {
  const war = room.map.war;
  for (const o of [war?.bases, war?.ahead, war?.helipads] as ({ blue?: unknown; red?: unknown } | undefined)[])
    if (o) Object.assign(o, { blue: o.red, red: o.blue });
}

/** Nguồn hạ gục / mất chi để cân bằng. */
const SOURCES = ["nổ", "bắn tỉa", "shotgun", "súng máy", "đại liên", "jet", "heli", "xe tăng", "khác"] as const;
function sourceOf(room: BattleRoom, weapon: string, by: string): (typeof SOURCES)[number] {
  if (weapon.startsWith("jet")) return "jet";
  const ride = room.state.vehicles.get(room.state.players.get(by)?.vehicle ?? "")?.kind;
  if (weapon === "hydra" || ride === "heli") return "heli";
  if (weapon === "tank") return "xe tăng";
  if (weapon === "hmg") return "đại liên";
  const def = WEAPON.get(weapon);
  if (def?.explosive || /frag|mine|shell|mortar|c4|claymore|tow|artillery|cruise|grenade|igla/.test(weapon)) return "nổ";
  if (def?.class === "sniper") return "bắn tỉa";
  if (def?.class === "shotgun") return "shotgun";
  if (def?.class === "lmg") return "súng máy";
  return "khác";
}

function eyeOf(room: BattleRoom, p: PlayerState): [number, number, number] {
  if (p.vehicle) {
    const v = room.state.vehicles.get(p.vehicle);
    if (v && v.kind === "tank") return [v.x, v.y + TANK.gunY + 0.4, v.z];
  }
  return [p.x, p.y + (p.prone ? 0.35 : p.crouching ? 1.05 : 1.55), p.z];
}

function bodyYOf(p: PlayerState): number {
  return p.y + (p.vehicle ? 1.6 : p.prone ? 0.3 : p.crouching ? 0.8 : 1.2);
}

function isEnemy(a: PlayerState | undefined, b: PlayerState | undefined, aId: string, bId: string): boolean {
  if (!a || !b || aId === bId) return false;
  return !(a.team && a.team === b.team);
}

function hasEnemyInLos(room: BattleRoom, selfId: string, self: PlayerState): boolean {
  const eye = eyeOf(room, self);
  for (const [oid, o] of room.state.players) {
    if (!o.alive || !isEnemy(self, o, selfId, oid)) continue;
    const dx = o.x - self.x;
    const dy = o.y - self.y;
    const dz = o.z - self.z;
    if (dx * dx + dy * dy + dz * dz > LOS_RANGE_SQ) continue;
    if (room.bots.visible(eye, o.x, bodyYOf(o), o.z)) return true;
  }
  return false;
}

/** Thống kê theo phía bản đồ (W: căn cứ phía tây, x < 0; E: phía đông), để tìm nguyên nhân lệch bất kể tên phe. */
interface SideStats {
  /** Vé còn lại; vé mất vì gục (phần còn lại là vì ít cờ hơn). */
  tickets: number;
  deaths: number;
  /** Theo cờ: giây giữ, số lần chiếm được, số lần gục của phe này trong 40 m. */
  hold: Record<string, number>;
  captures: Record<string, number>;
  deathsAt: Record<string, number>;
  /** Hạ gục do phe này, theo nguồn (SOURCES). */
  killsBy: Record<string, number>;
  /** Tổng giây từ hồi sinh tới phát bắn đầu, và số lượt có bắn. */
  shotWait: number;
  shots: number;
}

interface RunResult {
  sides: Record<"W" | "E", SideStats>;
  runIndex: number;
  seed: number;
  durationMinutes: number;
  endedEarly: boolean;
  winner: string;
  ticketsBlue: number;
  ticketsRed: number;
  startTickets: number;
  wallMs: number;
  livesSummary: LivesSummary;
  flags: FlagTrackerSummary;
  /** Số lần gục, và số lần gục cách một cờ đang mở dưới 40 m. */
  deaths: number;
  deathsNearOpen: number;
  /** Phe thắng; hết giờ thì phe còn nhiều vé hơn ("" là hoà). */
  leader: string;
  /** Theo cờ: giây được mở, tổng (người × giây) mỗi phe đứng trong vòng khi mở. */
  open: Record<string, { sec: number; blue: number; red: number }>;
  /** Theo phe: số mẫu (mỗi giây) máy còn sống ở từng trạng thái, và theo cự ly tới cờ được giao. */
  states: Record<string, Record<string, number>>;
  /** Lượt máy băng chỗ trống > 20 m khi có địch gần, và số lượt có đồng đội cùng tổ đứng bắn hay khói cùng tổ ném. */
  crossings: number;
  crossingsCovered: number;
  /** Thời gian mỗi bước server (ms). */
  tickMs: number[];
  /** Vết thương: lần trúng (mỗi lần một tin `wound`), còn sống, mất chi; số tin nhiều nhất trong một giây. */
  wounds: { hits: number; survived: number; severed: number; peakPerSec: number };
  /** Hạ gục và mất chi theo nguồn (SOURCES). */
  killsBy: Record<string, number>;
  severedBy: Record<string, number>;
}

/** Máy đang làm gì (để thấy mắc ở đâu): trong vòng cờ mở, ngoài vòng thì đi / đứng bắn / nấp chờ / đứng không. */
function botState(room: BattleRoom, id: string, p: PlayerState): string[] {
  if (p.vehicle) return ["xe"];
  const brain = (room.bots as unknown as { brains: Map<string, { goal: string; sees: boolean; target: string }> }).brains.get(id);
  const f = brain?.goal ? room.state.flags.get(brain.goal) : undefined;
  const out: string[] = [];
  if (f) {
    const d = Math.hypot(f.x - p.x, f.z - p.z);
    out.push(d <= f.r ? "cự ly: trong vòng" : d < 40 ? "cự ly: r–40 m" : d < 100 ? "cự ly: 40–100 m" : "cự ly: >100 m");
  } else out.push("cự ly: không có cờ");
  if ([...room.state.flags.values()].some((o) => o.open && Math.hypot(o.x - p.x, o.z - p.z) <= o.r)) out.push("trong vòng");
  else if (p.moving) out.push(brain?.sees ? "vừa đi vừa bắn" : "đang đi");
  else if (brain?.sees) out.push("đứng bắn");
  else if (p.crouching || p.prone) out.push("nấp/canh");
  else out.push("đứng không");
  return out;
}

function runSingleMatch(cfg: CliConfig, runIndex: number): {
  result: RunResult;
  tracker: PaceTracker;
  flags: FlagRef[];
} {
  const runSeed = (cfg.seed + runIndex) >>> 0;
  const origRandom = Math.random;
  const origNow = Date.now;
  let simTime = 0;
  let simNowMs = BASE_EPOCH_MS + runIndex * 10_000_000;

  Math.random = makeRand(runSeed);
  Date.now = () => simNowMs;

  const room = new BattleRoom();
  try {
    room.broadcast = (() => {}) as typeof room.broadcast;
    room.state.battleMode = "war";
    room.state.settings.warMap = cfg.map;
    room.bots = new Bots(room);
    room.vehicles = new Vehicles(room);
    room.war = new War(room);
    (room as unknown as { setupMap: (seed: number) => void }).setupMap(runSeed);
    if (cfg.swap) swapSides(room);
    room.state.bots = cfg.perSide;
    (room as unknown as { startMatch: () => void }).startMatch();
    (room as unknown as { beginBattle: () => void }).beginBattle();

    if (cfg.squad && runIndex === 0)
      room.bots.team.log = (squad, text) => {
        if (squad === cfg.squad) console.log(`  [${String(Math.floor(simTime / 60)).padStart(2, "0")}:${fmt(simTime % 60).padStart(4, "0")}] tổ ${squad}: ${text}`);
      };
    const cover = new Openness(room.map);
    /** Máy đang băng chỗ trống: chỗ bắt đầu, có địch ≤150 m, có khói / yểm trợ. */
    const runs = new Map<string, { x: number; z: number; enemy: boolean; covered: boolean }>();
    const firedAt = new Map<string, number>();
    /** Ai ném quả khói nào (id đạn = id màn khói). */
    const smokeBy = new Map<string, string>();
    const origThrow = room.throwGrenade.bind(room);
    room.throwGrenade = ((id, kind, o, v) => {
      origThrow(id, kind, o, v);
      const g = (room as unknown as { thrown: { id: string; owner: string }[] }).thrown.at(-1);
      if (kind === "smoke" && g?.owner === id) smokeBy.set(g.id, id);
    }) as typeof room.throwGrenade;
    let crossings = 0;
    let crossingsCovered = 0;
    const tickMs: number[] = [];

    const tracker = new PaceTracker();
    const flagTracker = new FlagTracker();
    flagTracker.init(room.state.flags.entries());

    const flags: FlagRef[] = [...room.state.flags.entries()].map(([id, f]) => ({
      id,
      name: f.name,
      x: f.x,
      z: f.z,
    }));

    const firedThisTick = new Set<string>();
    const hurtThisTick = new Set<string>();
    const steppedThisTick = new Set<string>();

    // Ghi nhận phát bắn (súng cầm tay, đại liên trên xe/công sự, pháo/rocket, IGLA) mà không đổi hành vi game.
    const origShootRays = room.shootRays.bind(room);
    room.shootRays = ((id, def, o, rays, hits, suppressed, skipVehicle, claimedT) => {
      if (room.state.phase === "battle") firedThisTick.add(id);
      return origShootRays(id, def, o, rays, hits, suppressed, skipVehicle, claimedT);
    }) as typeof room.shootRays;

    const origLaunch = room.vehicles.launch.bind(room.vehicles);
    room.vehicles.launch = ((...args) => {
      if (room.state.phase === "battle") firedThisTick.add(args[0]);
      return origLaunch(...args);
    }) as typeof room.vehicles.launch;

    const origFireMissile = room.vehicles.air.fireMissile.bind(room.vehicles.air);
    room.vehicles.air.fireMissile = ((...args) => {
      if (room.state.phase === "battle") firedThisTick.add(args[0]);
      return origFireMissile(...args);
    }) as typeof room.vehicles.air.fireMissile;

    const killsBy: Record<string, number> = {};
    const severedBy: Record<string, number> = {};
    const origHit = room.wounding.hit.bind(room.wounding);
    room.wounding.hit = ((id, h) => {
      const before = room.wounding.stats.severed;
      origHit(id, h);
      if (room.wounding.stats.severed > before) {
        const k = sourceOf(room, h.weapon, h.by);
        severedBy[k] = (severedBy[k] ?? 0) + 1;
      }
    }) as typeof room.wounding.hit;

    // Ghi nhận sát thương từ địch (lính và xe có người ngồi).
    let woundSec = 0;
    let woundNow = 0;
    let woundPeak = 0;
    const origWound = room.sendWound.bind(room);
    room.sendWound = ((m) => {
      if (Math.floor(simTime) !== woundSec) [woundSec, woundNow] = [Math.floor(simTime), 0];
      woundPeak = Math.max(woundPeak, ++woundNow);
      origWound(m);
    }) as typeof room.sendWound;

    const origDamage = room.damage.bind(room);
    room.damage = ((id, raw, part, attacker, weapon, from, headKill) => {
      const res = origDamage(id, raw, part, attacker, weapon, from, headKill);
      if (res && room.state.phase === "battle" && attacker) {
        const vic = room.state.players.get(id);
        const atk = room.state.players.get(attacker);
        if (isEnemy(vic, atk, id, attacker)) hurtThisTick.add(id);
      }
      return res;
    }) as typeof room.damage;

    const origVehicleDamage = room.vehicles.damage.bind(room.vehicles);
    room.vehicles.damage = ((vid, amount, attacker, weapon) => {
      const v = room.state.vehicles.get(vid);
      const aliveBefore = !!v && v.hp > 0;
      const crew = aliveBefore ? room.vehicles.occupants(v) : [];
      origVehicleDamage(vid, amount, attacker, weapon);
      if (aliveBefore && room.state.phase === "battle" && attacker) {
        const atk = room.state.players.get(attacker);
        for (const pid of crew) {
          const occ = room.state.players.get(pid);
          if (isEnemy(occ, atk, pid, attacker)) hurtThisTick.add(pid);
        }
      }
    }) as typeof room.vehicles.damage;

    // Ghi nhận hồi sinh sau mỗi nhịp War.tick.
    const origWarTick = room.war.tick.bind(room.war);
    room.war.tick = ((dt) => {
      origWarTick(dt);
      for (const [id, p] of room.state.players) {
        if (p.alive && !tracker.isActive(id)) {
          tracker.onSpawn(id, simTime, p.x, p.z);
          spawnedAt.set(id, simTime);
        }
      }
    }) as typeof room.war.tick;

    const blueWest = room.war.base("blue").x < 0;
    const sideOf = (team: string) => ((team === "blue") === blueWest ? "W" : "E");
    const blank = (): SideStats => ({ tickets: 0, deaths: 0, hold: {}, captures: {}, deathsAt: {}, killsBy: {}, shotWait: 0, shots: 0 });
    const sides: RunResult["sides"] = { W: blank(), E: blank() };
    const add = (o: Record<string, number>, k: string, n = 1) => (o[k] = (o[k] ?? 0) + n);
    const owners = new Map([...room.state.flags].map(([id, f]) => [id, f.owner]));
    const spawnedAt = new Map<string, number>([...room.state.players.keys()].map((id) => [id, 0]));
    let deaths = 0;
    let deathsNearOpen = 0;
    const open: RunResult["open"] = {};
    const states: RunResult["states"] = { blue: {}, red: {} };

    // Ghi nhận gục ngay trước khi BattleRoom.kill đặt alive=false và xoá xe.
    const origKill = room.kill.bind(room);
    room.kill = ((id, killer, weapon, headshot) => {
      const p = room.state.players.get(id);
      if (p && p.alive && room.state.phase === "battle") {
        const atk = killer ? room.state.players.get(killer) : undefined;
        if (isEnemy(p, atk, id, killer)) hurtThisTick.add(id);
        const inContact = firedThisTick.has(id) || hurtThisTick.has(id) || hasEnemyInLos(room, id, p);
        tracker.onStep(id, simTime, TICK_DT, p.x, p.z, { onFoot: !p.vehicle, inContact });
        tracker.onDeath(id, simTime, p.x, p.z);
        deaths++;
        const own = sides[sideOf(p.team)];
        own.deaths++;
        for (const [fid, f] of room.state.flags) if (Math.hypot(f.x - p.x, f.z - p.z) < 40) add(own.deathsAt, fid);
        if (atk && atk.team !== p.team) add(sides[sideOf(atk.team)].killsBy, sourceOf(room, weapon, killer));
        if (killer && killer !== id) {
          const k = sourceOf(room, weapon, killer);
          killsBy[k] = (killsBy[k] ?? 0) + 1;
        }
        if ([...room.state.flags.values()].some((f) => f.open && Math.hypot(f.x - p.x, f.z - p.z) < 40)) deathsNearOpen++;
        steppedThisTick.add(id);
      }
      return origKill(id, killer, weapon, headshot);
    }) as typeof room.kill;

    // Ghi nhận toàn bộ lượt sống ban đầu ở t = 0.
    for (const [id, p] of room.state.players) {
      if (p.alive) tracker.onSpawn(id, 0, p.x, p.z);
    }

    const maxTicks = Math.round((cfg.minutes * 60) / TICK_DT);
    const tickRoom = room as unknown as { tick: (dt: number) => void };
    const t0 = performance.now();

    for (let tickIdx = 0; tickIdx < maxTicks && room.state.phase === "battle"; tickIdx++) {
      firedThisTick.clear();
      hurtThisTick.clear();
      steppedThisTick.clear();
      simTime += TICK_DT;
      simNowMs += TICK_DT * 1000;

      const before = performance.now();
      tickRoom.tick(TICK_DT);
      tickMs.push(performance.now() - before);

      if (room.state.phase !== "battle") break;

      for (const id of firedThisTick) {
        firedAt.set(id, simTime);
        const t = spawnedAt.get(id);
        const q = room.state.players.get(id);
        if (t === undefined || !q) continue;
        spawnedAt.delete(id);
        sides[sideOf(q.team)].shotWait += simTime - t;
        sides[sideOf(q.team)].shots++;
      }
      for (const [fid, f] of room.state.flags) {
        if (f.owner) add(sides[sideOf(f.owner)].hold, fid, TICK_DT);
        if (f.owner && f.owner !== owners.get(fid)) add(sides[sideOf(f.owner)].captures, fid);
        owners.set(fid, f.owner);
      }
      // Mỗi 0,5 s: đoạn đi liền không vật che dài hơn 20 m tính là một lượt băng chỗ trống.
      if (tickIdx % 10 === 0)
        for (const [id, p] of room.state.players) {
          if (!p.bot) continue;
          const bare = p.alive && !p.vehicle && cover.dist(p.x, p.z) > BARE;
          let run = runs.get(id);
          if (bare) {
            if (!run) runs.set(id, (run = { x: p.x, z: p.z, enemy: false, covered: false }));
            run.enemy ||= [...room.state.players.values()].some((o) => o.alive && o.team !== p.team && Math.hypot(o.x - p.x, o.z - p.z) < 150);
            if (!run.covered) {
              const mates = room.bots.team.mates(id);
              run.covered =
                [...room.state.smokes].some(([sid, m]) => Math.hypot(m.x - p.x, m.z - p.z) < 12 && (smokeBy.get(sid) === id || mates.includes(smokeBy.get(sid) ?? ""))) ||
                // Đứng lại mà bắn trong 1,5 s qua mới là chế áp cho mình; vừa chạy vừa bắn thì không.
                mates.some((m) => simTime - (firedAt.get(m) ?? -99) < 1.5 && room.state.players.get(m)?.moving === false);
            }
          }
          if (run && (!bare || !p.moving)) {
            if (run.enemy && Math.hypot(p.x - run.x, p.z - run.z) > GAP) {
              crossings++;
              if (run.covered) crossingsCovered++;
            }
            runs.delete(id);
          }
        }

      if (tickIdx % 20 === 0)
        for (const [id, p] of room.state.players) {
          const c = states[p.team];
          if (p.alive && p.bot && c) for (const k of botState(room, id, p)) c[k] = (c[k] ?? 0) + 1;
        }

      flagTracker.onTick(TICK_DT, room.state.flags.entries());
      for (const [id, f] of room.state.flags) {
        const o = (open[id] ??= { sec: 0, blue: 0, red: 0 });
        if (!f.open) continue;
        o.sec += TICK_DT;
        o.blue += f.blue * TICK_DT;
        o.red += f.red * TICK_DT;
      }

      // Thu thập lính đang sống để kiểm tra tầm nhìn <= 60 m theo hai phe.
      const blues: [string, PlayerState][] = [];
      const reds: [string, PlayerState][] = [];
      const inContact = new Set<string>();
      for (const [id, p] of room.state.players) {
        if (!p.alive) continue;
        if (firedThisTick.has(id) || hurtThisTick.has(id)) inContact.add(id);
        if (p.team === "blue") blues.push([id, p]);
        else if (p.team === "red") reds.push([id, p]);
      }

      for (const [bid, b] of blues) {
        const bEye = eyeOf(room, b);
        const bBodyY = bodyYOf(b);
        for (const [rid, r] of reds) {
          const needB = !inContact.has(bid);
          const needR = !inContact.has(rid);
          if (!needB && !needR) continue;
          const dx = r.x - b.x;
          const dy = r.y - b.y;
          const dz = r.z - b.z;
          if (dx * dx + dy * dy + dz * dz > LOS_RANGE_SQ) continue;
          if (needB && room.bots.visible(bEye, r.x, bodyYOf(r), r.z)) inContact.add(bid);
          if (needR && room.bots.visible(eyeOf(room, r), b.x, bBodyY, b.z)) inContact.add(rid);
        }
      }

      for (const [id, p] of room.state.players) {
        if (!p.alive || steppedThisTick.has(id)) continue;
        tracker.onStep(id, simTime, TICK_DT, p.x, p.z, { onFoot: !p.vehicle, inContact: inContact.has(id) });
      }
    }

    const wallMs = performance.now() - t0;
    const endedEarly = room.state.phase !== "battle";
    tracker.closeRemaining(simTime, Math.min(15, simTime * 0.25));
    sides[sideOf("blue")].tickets = room.state.ticketsBlue;
    sides[sideOf("red")].tickets = room.state.ticketsRed;

    return {
      result: {
        sides,
        runIndex: runIndex + 1,
        seed: runSeed,
        durationMinutes: simTime / 60,
        endedEarly,
        winner: room.state.winner,
        ticketsBlue: room.state.ticketsBlue,
        ticketsRed: room.state.ticketsRed,
        startTickets: room.state.settings.warTickets || WAR_TICKETS,
        wallMs,
        livesSummary: summarizeLives(tracker.lives),
        flags: flagTracker.summary(),
        deaths,
        deathsNearOpen,
        open,
        states,
        crossings,
        crossingsCovered,
        tickMs,
        wounds: { ...room.wounding.stats, peakPerSec: woundPeak },
        killsBy,
        severedBy,
        leader: room.state.winner || (room.state.ticketsBlue === room.state.ticketsRed ? "" : room.state.ticketsBlue > room.state.ticketsRed ? "blue" : "red"),
      },
      tracker,
      flags,
    };
  } finally {
    // Bản đồ dùng chung giữa các trận: trả căn cứ về chỗ cũ.
    if (cfg.swap) swapSides(room);
    room.onDispose();
    Math.random = origRandom;
    Date.now = origNow;
  }
}

const fmt = (n: number, d = 1) => n.toFixed(d);
const padL = (s: string, w: number) => s.padStart(w);
const padR = (s: string, w: number) => s.padEnd(w);

function printDistRow(label: string, d: DistributionSummary, unit: string) {
  console.log(
    `  ${padR(label, 42)} ${padL(fmt(d.p25), 7)} ${padL(fmt(d.median), 8)} ${padL(fmt(d.p75), 7)} ${padL(fmt(d.p90), 7)} ${padL(fmt(d.mean), 7)}  ${unit} (n=${d.count})`,
  );
}

function printHeatmap(title: string, unitLabel: string, cells: readonly GridCellRank[], digits = 0) {
  console.log(`\n${title}`);
  console.log(`  ${padR("#", 3)} ${padR("Tâm ô (x, z)", 18)} ${padR("Ô lưới", 11)} ${padL(unitLabel, 10)}  Cờ gần nhất`);
  if (cells.length === 0) {
    console.log("  (không có dữ liệu)");
    return;
  }
  cells.forEach((c, i) => {
    const coord = `(${c.x}, ${c.z})`;
    const cell = `[${c.gx},${c.gz}]`;
    const flag = c.nearestFlagId ? `${c.nearestFlagId} - ${c.nearestFlagName} (${Math.round(c.nearestFlagDist)} m)` : "-";
    console.log(`  ${padR(String(i + 1), 3)} ${padR(coord, 18)} ${padR(cell, 11)} ${padL(fmt(c.value, digits), 10)}  ${flag}`);
  });
}

async function main() {
  const cfg = parseCli();
  const allLives: LifeRecord[] = [];
  const allDeathsGrid = new GridHeatmap();
  const allIdleGrid = new GridHeatmap();
  const allContactsGrid = new GridHeatmap();
  const runResults: RunResult[] = [];
  let flagsRef: FlagRef[] = [];

  console.log(`\nĐo nhịp độ chiến trường · bản đồ ${cfg.mapName} (${cfg.map}) · ${cfg.perSide} vs ${cfg.perSide} (${cfg.perSide * 2} máy) · tối đa ${cfg.minutes} phút/trận · ${cfg.runs} trận · seed gốc ${cfg.seed}`);

  for (let r = 0; r < cfg.runs; r++) {
    const { result, tracker, flags } = runSingleMatch(cfg, r);
    if (flagsRef.length === 0) flagsRef = flags;
    runResults.push(result);
    allLives.push(...tracker.lives);
    allDeathsGrid.merge(tracker.deathsGrid);
    allIdleGrid.merge(tracker.idleGrid);
    allContactsGrid.merge(tracker.contactsGrid);

    const endNote = result.endedEarly ? `kết thúc sớm (${result.winner} thắng)` : "hết giờ";
    console.log(
      `  Trận ${result.runIndex} (seed ${result.seed}): ${fmt(result.durationMinutes, 2)} phút (${endNote}) · vé ${result.ticketsBlue}/${result.ticketsRed} · ${result.livesSummary.totalLives} lượt sống · chạy ${fmt(result.wallMs / 1000, 2)} s`,
    );
  }

  const livesSummary = summarizeLives(allLives);
  const deathsTop10 = allDeathsGrid.topCells(10, flagsRef);
  const idleTop10 = allIdleGrid.topCells(10, flagsRef);
  const contactsTop10 = allContactsGrid.topCells(10, flagsRef);
  const flagAgg = aggregateFlags(runResults.map((r) => r.flags));

  console.log("\n=== 1–3. NHỊP ĐỘ SINH MẠNG ===");
  console.log(
    `  Tổng lượt sống: ${livesSummary.totalLives} (gục: ${livesSummary.completedLives}, có chạm trán: ${livesSummary.contactedLives}, không chạm trán: ${livesSummary.noContactLives} = ${fmt(livesSummary.noContactPct, 1)}%)`,
  );
  console.log(`  ${padR("Chỉ số", 42)} ${padL("p25", 7)} ${padL("Trung vị", 8)} ${padL("p75", 7)} ${padL("p90", 7)} ${padL("TB", 7)}`);
  printDistRow("Thời gian tới chạm trán đầu tiên", livesSummary.firstContactSec, "giây");
  printDistRow("Thời gian sống tới lúc gục", livesSummary.timeToDeathSec, "giây");
  printDistRow("Quãng đường đi bộ trước chạm trán", livesSummary.distanceBeforeContactM, "m");
  printDistRow("Khoảng lặng dài nhất / phút sống", livesSummary.longestNoContactPerMin, "giây/phút");
  printDistRow("Khoảng lặng dài nhất tuyệt đối", livesSummary.longestNoContactSec, "giây");

  const early = allLives.filter((l) => l.firstContactSec !== null && l.firstContactSec < 2.2).length;
  console.log(`  Thấy địch trong 2,2 s đầu: ${fmt(allLives.length ? (early * 100) / allLives.length : 0, 1)}% (${early}/${allLives.length} lượt)`);

  console.log("\n=== 4. BẢN ĐỒ NHIỆT LƯỚI 20 m (TOP 10 Ô) ===");
  printHeatmap(`Số lần gục (tổng ${Math.round(allDeathsGrid.total())})`, "Số lần", deathsTop10, 0);
  printHeatmap(`Thời gian đứng yên < 1 m trong 5 s (tổng ${fmt(allIdleGrid.total(), 1)} s)`, "Giây", idleTop10, 1);
  printHeatmap(`Số lần chạm trán (tổng ${Math.round(allContactsGrid.total())})`, "Số lần", contactsTop10, 0);

  console.log("\n=== 5. CỨ ĐIỂM ===");
  console.log(`  Số cứ điểm giằng co đồng thời (trung bình): ${fmt(flagAgg.meanSimultaneousContested, 2)}`);
  console.log(
    `  ${padR("Cờ", 4)} ${padR("Tên cứ điểm", 24)} ${padL("Chiếm/trận", 11)} ${padL("Giằng co (phút/trận)", 21)} ${padL("Tổng chiếm", 11)} ${padL("Tổng giằng co (phút)", 21)}`,
  );
  for (const f of flagAgg.flags) {
    console.log(
      `  ${padR(f.id, 4)} ${padR(f.name, 24)} ${padL(fmt(f.capturesMeanPerRun, 2), 11)} ${padL(fmt(f.contestedMinutesMeanPerRun, 2), 21)} ${padL(String(f.capturesTotal), 11)} ${padL(fmt(f.contestedMinutesTotal, 2), 21)}`,
    );
  }
  console.log();

  const deaths = runResults.reduce((n, r) => n + r.deaths, 0);
  const near = runResults.reduce((n, r) => n + r.deathsNearOpen, 0);
  const wins = (side: string) => runResults.filter((r) => r.leader === side).length;
  console.log("=== 6. MẶT TRẬN ===");
  console.log(`  Gục cách cờ đang mở dưới 40 m: ${fmt(deaths ? (near * 100) / deaths : 0, 1)}% (${near}/${deaths})`);
  console.log(`  Bên thắng (hết giờ tính theo vé): Xanh ${wins("blue")} · Đỏ ${wins("red")} · hoà ${wins("")}`);
  const mean = (get: (r: RunResult) => number) => runResults.reduce((n, r) => n + get(r), 0) / runResults.length;
  console.log(`  Vé còn trung bình: Xanh ${fmt(mean((r) => r.ticketsBlue))} · Đỏ ${fmt(mean((r) => r.ticketsRed))}`);
  console.log("  Cờ   Phút mở/trận   Xanh trong vòng   Đỏ trong vòng   (trung bình khi cờ mở)");
  for (const { id } of flagsRef) {
    const sum = (k: "sec" | "blue" | "red") => runResults.reduce((n, r) => n + (r.open[id]?.[k] ?? 0), 0);
    const sec = sum("sec");
    console.log(`  ${padR(id, 4)} ${padL(fmt(sec / 60 / runResults.length, 2), 12)} ${padL(fmt(sec ? sum("blue") / sec : 0, 2), 17)} ${padL(fmt(sec ? sum("red") / sec : 0, 2), 15)}`);
  }
  const crossed = runResults.reduce((n, r) => n + r.crossings, 0);
  const covered = runResults.reduce((n, r) => n + r.crossingsCovered, 0);
  console.log(`  Băng chỗ trống > 20 m có địch gần: ${covered}/${crossed} lượt có đồng đội cùng tổ đứng bắn hay khói cùng tổ (${fmt(crossed ? (covered * 100) / crossed : 0, 1)}%)`);
  const inRing = runResults.flatMap((r) => Object.values(r.open));
  const openSec = inRing.reduce((n, o) => n + o.sec, 0);
  console.log(`  Trung bình số người đứng trong vòng mỗi cờ mở (hai phe): ${fmt(openSec ? inRing.reduce((n, o) => n + o.blue + o.red, 0) / openSec : 0, 2)}`);
  const ticks = runResults.flatMap((r) => r.tickMs).sort((a, b) => a - b);
  console.log(`  Bước server: p95 ${fmt(ticks[Math.floor(ticks.length * 0.95)] ?? 0, 2)} ms · trung bình ${fmt(ticks.reduce((n, t) => n + t, 0) / (ticks.length || 1), 2)} ms`);
  const w = (k: "hits" | "survived" | "severed") => runResults.reduce((n, r) => n + r.wounds[k], 0);
  const simSec = runResults.reduce((n, r) => n + r.durationMinutes * 60, 0);
  console.log(`  Mất chi: ${w("severed")}/${w("survived")} lần trúng còn sống (${fmt((w("severed") * 100) / (w("survived") || 1), 2)}%) · tin wound ${fmt(w("hits") / (simSec || 1), 1)}/s, đỉnh ${Math.max(...runResults.map((r) => r.wounds.peakPerSec))}/s`);
  for (const [title, key] of [["Hạ gục", "killsBy"], ["Mất chi", "severedBy"]] as const) {
    const total = SOURCES.map((s) => [s, runResults.reduce((n, r) => n + (r[key][s] ?? 0), 0)] as const);
    const sum = total.reduce((n, [, v]) => n + v, 0);
    console.log(`  ${title} theo nguồn (${sum}): ${total.map(([s, v]) => `${s} ${v} (${fmt(sum ? (v * 100) / sum : 0, 1)}%)`).join(" · ")}`);
  }
  console.log("\n=== THEO PHÍA BẢN ĐỒ (trung bình mỗi trận; Tây | Đông) ===");
  const pair = (get: (s: SideStats) => number) => (["W", "E"] as const).map((k) => fmt(mean((r) => get(r.sides[k])))).join(" | ");
  const start = runResults[0]!.startTickets;
  console.log(`  Vé còn: ${pair((s) => s.tickets)} · mất vì gục: ${pair((s) => s.deaths)} · mất vì ít cờ: ${pair((s) => Math.max(0, start - s.tickets - s.deaths))}`);
  console.log(`  Giây từ hồi sinh tới phát bắn đầu: ${pair((s) => s.shotWait / (s.shots || 1))}`);
  for (const { id } of flagsRef) console.log(`  Cờ ${id}: % thời gian giữ ${pair((s) => s.hold[id] ?? 0).split(" | ").map((v) => fmt((Number(v) * 100) / mean((r) => r.durationMinutes * 60))).join(" | ")} · chiếm ${pair((s) => s.captures[id] ?? 0)} · gục trong 40 m ${pair((s) => s.deathsAt[id] ?? 0)}`);
  for (const k of SOURCES) console.log(`  Hạ gục bằng ${k}: ${pair((s) => s.killsBy[k] ?? 0)}`);
  console.log("\n=== 7. MÁY ĐANG LÀM GÌ (% mẫu máy còn sống) ===");
  for (const side of ["blue", "red"]) {
    const total: Record<string, number> = {};
    for (const r of runResults) for (const [k, n] of Object.entries(r.states[side]!)) total[k] = (total[k] ?? 0) + n;
    for (const far of [true, false]) {
      const rows = Object.entries(total).filter(([k]) => k.startsWith("cự ly") === far);
      const sum = rows.reduce((n, [, v]) => n + v, 0);
      console.log(`  ${side === "blue" ? "Xanh" : "Đỏ  "}: ${rows.sort((a, b) => b[1] - a[1]).map(([k, v]) => `${k.replace("cự ly: ", "")} ${fmt((v * 100) / sum, 1)}`).join(" · ")}`);
    }
  }
  console.log();

  if (cfg.out) {
    await mkdir(cfg.out, { recursive: true });
    const outPath = join(cfg.out, `pace-${cfg.map}-seed${cfg.seed}.json`);
    const payload = {
      config: cfg,
      runs: runResults.map(({ tickMs: _, ...r }) => r),
      aggregate: {
        lives: livesSummary,
        heatmaps: {
          cellSizeM: 20,
          deathsTotal: allDeathsGrid.total(),
          deathsTop10,
          idleSecTotal: allIdleGrid.total(),
          idleTop10,
          contactsTotal: allContactsGrid.total(),
          contactsTop10,
        },
        flags: flagAgg,
      },
    };
    await writeFile(outPath, JSON.stringify(payload, null, 2), "utf8");
    console.log(`Đã ghi JSON: ${outPath}\n`);
  }
}

await main();
