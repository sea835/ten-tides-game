// Thống kê thuần cho công cụ đo nhịp độ trận chiến (pace.ts): phân vị, lưới nhiệt 20 m, theo dõi từng lượt sống và cứ điểm.

export const GRID_CELL_SIZE = 20;
export const IDLE_WINDOW_SEC = 5;
export const IDLE_DISTANCE_M = 1;
export const CONTACT_EPISODE_COOLDOWN_SEC = 2;

export interface FlagRef {
  id: string;
  name: string;
  x: number;
  z: number;
}

export interface DistributionSummary {
  count: number;
  mean: number;
  min: number;
  p25: number;
  median: number;
  p75: number;
  p90: number;
  max: number;
}

export interface GridCellRank {
  gx: number;
  gz: number;
  /** Toạ độ tâm ô lưới (m). */
  x: number;
  z: number;
  value: number;
  nearestFlagId: string;
  nearestFlagName: string;
  nearestFlagDist: number;
}

export interface LifeRecord {
  soldierId: string;
  spawnTime: number;
  endTime: number;
  durationSec: number;
  died: boolean;
  /** Thời gian từ lúc hồi sinh tới lần chạm trán địch đầu tiên (giây), null nếu không chạm trán. */
  firstContactSec: number | null;
  /** Quãng đường đi bộ trước lần chạm trán đầu tiên (m), null nếu không chạm trán. */
  distanceBeforeContactM: number | null;
  totalDistanceWalkedM: number;
  /** Khoảng liên tục dài nhất không chạm trán địch trong đời (giây). */
  longestNoContactSec: number;
  /** Khoảng lặng dài nhất quy đổi trên mỗi phút sống (giây/phút). */
  longestNoContactPerMin: number;
}

export interface LivesSummary {
  totalLives: number;
  completedLives: number;
  contactedLives: number;
  noContactLives: number;
  noContactPct: number;
  firstContactSec: DistributionSummary;
  timeToDeathSec: DistributionSummary;
  distanceBeforeContactM: DistributionSummary;
  longestNoContactPerMin: DistributionSummary;
  longestNoContactSec: DistributionSummary;
}

/** Tính phân vị p trong [0, 1] trên mảng ĐÃ sắp xếp tăng dần bằng nội suy tuyến tính. */
export function percentile(sortedAsc: readonly number[], p: number): number {
  if (sortedAsc.length === 0) return 0;
  if (sortedAsc.length === 1) return sortedAsc[0]!;
  const clamped = Math.max(0, Math.min(1, p));
  const idx = clamped * (sortedAsc.length - 1);
  const lo = Math.floor(idx);
  const hi = Math.ceil(idx);
  const frac = idx - lo;
  return sortedAsc[lo]! * (1 - frac) + sortedAsc[hi]! * frac;
}

/** Tóm tắt phân phối của một tập số thực. */
export function summarize(values: readonly number[]): DistributionSummary {
  if (values.length === 0) {
    return { count: 0, mean: 0, min: 0, p25: 0, median: 0, p75: 0, p90: 0, max: 0 };
  }
  const sorted = [...values].sort((a, b) => a - b);
  let sum = 0;
  for (const v of sorted) sum += v;
  return {
    count: sorted.length,
    mean: sum / sorted.length,
    min: sorted[0]!,
    p25: percentile(sorted, 0.25),
    median: percentile(sorted, 0.5),
    p75: percentile(sorted, 0.75),
    p90: percentile(sorted, 0.9),
    max: sorted[sorted.length - 1]!,
  };
}

export function gridCoord(v: number, cellSize = GRID_CELL_SIZE): number {
  return Math.floor(v / cellSize);
}

export function gridCenter(g: number, cellSize = GRID_CELL_SIZE): number {
  return (g + 0.5) * cellSize;
}

/** Tìm cứ điểm gần toạ độ (x, z) nhất. */
export function nearestFlag(x: number, z: number, flags: readonly FlagRef[]): { id: string; name: string; dist: number } {
  if (flags.length === 0) return { id: "", name: "-", dist: 0 };
  let best = flags[0]!;
  let bestD = Math.hypot(x - best.x, z - best.z);
  for (let i = 1; i < flags.length; i++) {
    const f = flags[i]!;
    const d = Math.hypot(x - f.x, z - f.z);
    if (d < bestD) {
      bestD = d;
      best = f;
    }
  }
  return { id: best.id, name: best.name, dist: bestD };
}

/** Bản đồ nhiệt dạng lưới ô vuông (mặc định 20 × 20 m). */
export class GridHeatmap {
  private cells = new Map<string, { gx: number; gz: number; value: number }>();

  constructor(readonly cellSize = GRID_CELL_SIZE) {}

  add(x: number, z: number, amount = 1): void {
    if (!Number.isFinite(x) || !Number.isFinite(z) || amount === 0) return;
    const gx = gridCoord(x, this.cellSize);
    const gz = gridCoord(z, this.cellSize);
    const key = `${gx},${gz}`;
    const cur = this.cells.get(key);
    if (cur) cur.value += amount;
    else this.cells.set(key, { gx, gz, value: amount });
  }

  get(gx: number, gz: number): number {
    return this.cells.get(`${gx},${gz}`)?.value ?? 0;
  }

  total(): number {
    let sum = 0;
    for (const c of this.cells.values()) sum += c.value;
    return sum;
  }

  merge(other: GridHeatmap): void {
    for (const c of other.cells.values()) {
      const key = `${c.gx},${c.gz}`;
      const cur = this.cells.get(key);
      if (cur) cur.value += c.value;
      else this.cells.set(key, { gx: c.gx, gz: c.gz, value: c.value });
    }
  }

  topCells(limit = 10, flags: readonly FlagRef[] = []): GridCellRank[] {
    const sorted = [...this.cells.values()].sort((a, b) => b.value - a.value || a.gx - b.gx || a.gz - b.gz);
    return sorted.slice(0, Math.max(0, limit)).map((c) => {
      const x = gridCenter(c.gx, this.cellSize);
      const z = gridCenter(c.gz, this.cellSize);
      const nf = nearestFlag(x, z, flags);
      return {
        gx: c.gx,
        gz: c.gz,
        x,
        z,
        value: c.value,
        nearestFlagId: nf.id,
        nearestFlagName: nf.name,
        nearestFlagDist: nf.dist,
      };
    });
  }
}

interface PosSample {
  t: number;
  x: number;
  z: number;
}

interface ActiveLife {
  soldierId: string;
  spawnTime: number;
  lastX: number;
  lastZ: number;
  distanceWalked: number;
  firstContactAt: number | null;
  distanceBeforeContact: number | null;
  currentDryStretch: number;
  longestDryStretch: number;
  lastContactEpisodeAt: number;
  history: PosSample[];
  head: number;
}

export interface TrackerOptions {
  cellSize?: number;
  idleWindowSec?: number;
  idleDistanceM?: number;
  contactCooldownSec?: number;
}

/** Theo dõi từng lượt sống của lính: chạm trán đầu tiên, khoảng lặng, đi bộ, đứng yên và bản đồ nhiệt 20 m. */
export class PaceTracker {
  private readonly idleWindowSec: number;
  private readonly idleDistanceM: number;
  private readonly contactCooldownSec: number;
  private active = new Map<string, ActiveLife>();
  readonly lives: LifeRecord[] = [];
  readonly deathsGrid: GridHeatmap;
  readonly idleGrid: GridHeatmap;
  readonly contactsGrid: GridHeatmap;

  constructor(opts: TrackerOptions = {}) {
    const cellSize = opts.cellSize ?? GRID_CELL_SIZE;
    this.idleWindowSec = opts.idleWindowSec ?? IDLE_WINDOW_SEC;
    this.idleDistanceM = opts.idleDistanceM ?? IDLE_DISTANCE_M;
    this.contactCooldownSec = opts.contactCooldownSec ?? CONTACT_EPISODE_COOLDOWN_SEC;
    this.deathsGrid = new GridHeatmap(cellSize);
    this.idleGrid = new GridHeatmap(cellSize);
    this.contactsGrid = new GridHeatmap(cellSize);
  }

  isActive(soldierId: string): boolean {
    return this.active.has(soldierId);
  }

  onSpawn(soldierId: string, time: number, x: number, z: number): void {
    this.active.set(soldierId, {
      soldierId,
      spawnTime: time,
      lastX: x,
      lastZ: z,
      distanceWalked: 0,
      firstContactAt: null,
      distanceBeforeContact: null,
      currentDryStretch: 0,
      longestDryStretch: 0,
      lastContactEpisodeAt: -Infinity,
      history: [{ t: time, x, z }],
      head: 0,
    });
  }

  onStep(soldierId: string, time: number, dt: number, x: number, z: number, opts: { onFoot: boolean; inContact: boolean }): void {
    const life = this.active.get(soldierId);
    if (!life) return;

    if (opts.onFoot) {
      life.distanceWalked += Math.hypot(x - life.lastX, z - life.lastZ);
    }
    life.lastX = x;
    life.lastZ = z;

    life.history.push({ t: time, x, z });
    while (life.head + 1 < life.history.length && time - life.history[life.head + 1]!.t >= this.idleWindowSec - 1e-9) {
      life.head++;
    }
    if (life.head > 128) {
      life.history = life.history.slice(life.head);
      life.head = 0;
    }
    const anchor = life.history[life.head]!;
    if (time - anchor.t >= this.idleWindowSec - 1e-9 && Math.hypot(x - anchor.x, z - anchor.z) < this.idleDistanceM) {
      this.idleGrid.add(x, z, dt);
    }

    if (opts.inContact) {
      if (life.firstContactAt === null) {
        life.firstContactAt = time;
        life.distanceBeforeContact = life.distanceWalked;
      }
      life.currentDryStretch = 0;
      if (time - life.lastContactEpisodeAt >= this.contactCooldownSec) {
        this.contactsGrid.add(x, z, 1);
      }
      life.lastContactEpisodeAt = time;
    } else {
      life.currentDryStretch += dt;
      if (life.currentDryStretch > life.longestDryStretch) {
        life.longestDryStretch = life.currentDryStretch;
      }
    }
  }

  onDeath(soldierId: string, time: number, x: number, z: number): LifeRecord | null {
    this.deathsGrid.add(x, z, 1);
    const life = this.active.get(soldierId);
    if (!life) return null;
    this.active.delete(soldierId);
    return this.finalizeLife(life, time, true);
  }

  /** Chốt các lượt sống còn dang dở khi hết trận (không tính vào thời gian tới khi gục). */
  closeRemaining(endTime: number, minUncensoredSec = 0): void {
    for (const life of this.active.values()) {
      if (life.firstContactAt !== null || endTime - life.spawnTime >= minUncensoredSec) {
        this.finalizeLife(life, endTime, false);
      }
    }
    this.active.clear();
  }

  private finalizeLife(life: ActiveLife, endTime: number, died: boolean): LifeRecord {
    const durationSec = Math.max(0, endTime - life.spawnTime);
    const longestNoContactPerMin = durationSec > 0 ? (life.longestDryStretch / durationSec) * 60 : 0;
    const rec: LifeRecord = {
      soldierId: life.soldierId,
      spawnTime: life.spawnTime,
      endTime,
      durationSec,
      died,
      firstContactSec: life.firstContactAt !== null ? Math.max(0, life.firstContactAt - life.spawnTime) : null,
      distanceBeforeContactM: life.distanceBeforeContact,
      totalDistanceWalkedM: life.distanceWalked,
      longestNoContactSec: life.longestDryStretch,
      longestNoContactPerMin,
    };
    this.lives.push(rec);
    return rec;
  }
}

export function summarizeLives(lives: readonly LifeRecord[]): LivesSummary {
  const completed = lives.filter((l) => l.died);
  const contacted = lives.filter((l) => l.firstContactSec !== null);
  const noContact = lives.length - contacted.length;
  return {
    totalLives: lives.length,
    completedLives: completed.length,
    contactedLives: contacted.length,
    noContactLives: noContact,
    noContactPct: lives.length > 0 ? (noContact / lives.length) * 100 : 0,
    firstContactSec: summarize(contacted.map((l) => l.firstContactSec!)),
    timeToDeathSec: summarize(completed.map((l) => l.durationSec)),
    distanceBeforeContactM: summarize(contacted.map((l) => l.distanceBeforeContactM!)),
    longestNoContactPerMin: summarize(lives.map((l) => l.longestNoContactPerMin)),
    longestNoContactSec: summarize(lives.map((l) => l.longestNoContactSec)),
  };
}

export interface FlagRunStats {
  id: string;
  name: string;
  captures: number;
  blueCaptures: number;
  redCaptures: number;
  contestedSec: number;
  contestedMinutes: number;
}

export interface FlagTrackerSummary {
  battleSec: number;
  meanSimultaneousContested: number;
  flags: FlagRunStats[];
}

export interface FlagAggregateStats {
  id: string;
  name: string;
  capturesTotal: number;
  capturesMeanPerRun: number;
  blueCapturesTotal: number;
  redCapturesTotal: number;
  contestedMinutesTotal: number;
  contestedMinutesMeanPerRun: number;
}

export interface FlagAggregateSummary {
  totalBattleSec: number;
  meanSimultaneousContested: number;
  flags: FlagAggregateStats[];
}

interface FlagStateEntry {
  id: string;
  name: string;
  lastOwner: string;
  captures: number;
  blueCaptures: number;
  redCaptures: number;
  contestedSec: number;
}

/** Theo dõi chiếm cứ điểm và thời gian giằng co (cả hai phe cùng đứng trong vùng). */
export class FlagTracker {
  private entries = new Map<string, FlagStateEntry>();
  private battleSec = 0;
  private totalContestedFlagSec = 0;

  init(flags: Iterable<[string, { name: string }]>) {
    this.entries.clear();
    this.battleSec = 0;
    this.totalContestedFlagSec = 0;
    for (const [id, f] of flags) {
      this.entries.set(id, { id, name: f.name, lastOwner: "", captures: 0, blueCaptures: 0, redCaptures: 0, contestedSec: 0 });
    }
  }

  onTick(dt: number, flags: Iterable<[string, { name: string; owner: string; blue: number; red: number }]>) {
    this.battleSec += dt;
    let contestedNow = 0;
    for (const [id, f] of flags) {
      let e = this.entries.get(id);
      if (!e) {
        e = { id, name: f.name, lastOwner: "", captures: 0, blueCaptures: 0, redCaptures: 0, contestedSec: 0 };
        this.entries.set(id, e);
      }
      if (f.owner !== e.lastOwner) {
        if (f.owner === "blue") {
          e.captures++;
          e.blueCaptures++;
        } else if (f.owner === "red") {
          e.captures++;
          e.redCaptures++;
        }
        e.lastOwner = f.owner;
      }
      if (f.blue > 0 && f.red > 0) {
        e.contestedSec += dt;
        contestedNow++;
      }
    }
    this.totalContestedFlagSec += contestedNow * dt;
  }

  summary(): FlagTrackerSummary {
    return {
      battleSec: this.battleSec,
      meanSimultaneousContested: this.battleSec > 0 ? this.totalContestedFlagSec / this.battleSec : 0,
      flags: [...this.entries.values()].map((e) => ({
        id: e.id,
        name: e.name,
        captures: e.captures,
        blueCaptures: e.blueCaptures,
        redCaptures: e.redCaptures,
        contestedSec: e.contestedSec,
        contestedMinutes: e.contestedSec / 60,
      })),
    };
  }
}

export function aggregateFlags(runs: readonly FlagTrackerSummary[]): FlagAggregateSummary {
  const n = Math.max(1, runs.length);
  let totalBattleSec = 0;
  let totalContestedFlagSec = 0;
  const byFlag = new Map<string, FlagAggregateStats>();

  for (const run of runs) {
    totalBattleSec += run.battleSec;
    totalContestedFlagSec += run.meanSimultaneousContested * run.battleSec;
    for (const f of run.flags) {
      let agg = byFlag.get(f.id);
      if (!agg) {
        agg = {
          id: f.id,
          name: f.name,
          capturesTotal: 0,
          capturesMeanPerRun: 0,
          blueCapturesTotal: 0,
          redCapturesTotal: 0,
          contestedMinutesTotal: 0,
          contestedMinutesMeanPerRun: 0,
        };
        byFlag.set(f.id, agg);
      }
      agg.capturesTotal += f.captures;
      agg.blueCapturesTotal += f.blueCaptures;
      agg.redCapturesTotal += f.redCaptures;
      agg.contestedMinutesTotal += f.contestedMinutes;
    }
  }

  for (const agg of byFlag.values()) {
    agg.capturesMeanPerRun = agg.capturesTotal / n;
    agg.contestedMinutesMeanPerRun = agg.contestedMinutesTotal / n;
  }

  return {
    totalBattleSec,
    meanSimultaneousContested: totalBattleSec > 0 ? totalContestedFlagSec / totalBattleSec : 0,
    flags: [...byFlag.values()],
  };
}
