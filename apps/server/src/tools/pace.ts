// Công cụ đo nhịp độ trận chiến (War mode, chạy tại chỗ không qua mạng, thời gian mô phỏng nhanh tối đa).
// Chạy: pnpm --filter @tentides/server pace -- --map dienbien --bots 99 --minutes 10 --seed 1 --runs 3

import { mkdir, writeFile } from "node:fs/promises";
import { join, resolve } from "node:path";
import { parseArgs } from "node:util";
import { TANK, WAR_MAP_LIST, makeRand, warMapId } from "@tentides/content";
import type { PlayerState } from "@tentides/protocol";
import { BattleRoom } from "../battle/BattleRoom.ts";
import { Bots } from "../battle/bots.ts";
import { clampBots } from "../battle/settings.ts";
import { Vehicles } from "../battle/vehicles.ts";
import { War } from "../battle/war.ts";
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
  };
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

interface RunResult {
  runIndex: number;
  seed: number;
  durationMinutes: number;
  endedEarly: boolean;
  winner: string;
  ticketsBlue: number;
  ticketsRed: number;
  wallMs: number;
  livesSummary: LivesSummary;
  flags: FlagTrackerSummary;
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
    room.state.bots = cfg.perSide;
    (room as unknown as { startMatch: () => void }).startMatch();
    (room as unknown as { beginBattle: () => void }).beginBattle();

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
    room.vehicles.launch = ((owner, o, d, velocity, spec, weapon, skip, boost) => {
      if (room.state.phase === "battle") firedThisTick.add(owner);
      return origLaunch(owner, o, d, velocity, spec, weapon, skip, boost);
    }) as typeof room.vehicles.launch;

    const origFireMissile = room.vehicles.air.fireMissile.bind(room.vehicles.air);
    room.vehicles.air.fireMissile = ((pid, o, dir) => {
      if (room.state.phase === "battle") firedThisTick.add(pid);
      return origFireMissile(pid, o, dir);
    }) as typeof room.vehicles.air.fireMissile;

    // Ghi nhận sát thương từ địch (lính và xe có người ngồi).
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
        }
      }
    }) as typeof room.war.tick;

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

      tickRoom.tick(TICK_DT);

      if (room.state.phase !== "battle") break;

      flagTracker.onTick(TICK_DT, room.state.flags.entries());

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

    return {
      result: {
        runIndex: runIndex + 1,
        seed: runSeed,
        durationMinutes: simTime / 60,
        endedEarly,
        winner: room.state.winner,
        ticketsBlue: room.state.ticketsBlue,
        ticketsRed: room.state.ticketsRed,
        wallMs,
        livesSummary: summarizeLives(tracker.lives),
        flags: flagTracker.summary(),
      },
      tracker,
      flags,
    };
  } finally {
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

  if (cfg.out) {
    await mkdir(cfg.out, { recursive: true });
    const outPath = join(cfg.out, `pace-${cfg.map}-seed${cfg.seed}.json`);
    const payload = {
      config: cfg,
      runs: runResults,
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
