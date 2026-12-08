// Sinh vector kiểm tra VoiceLimiter từ bản TS gốc (apps/client/src/game/sound/voices.ts) → Assets/Tests/EditMode/Data/voices.json (P1.4).
// Chạy: npx tsx scripts/unity/voiceVectors.ts
import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";
import {
  DISTANT_GUNFIRE,
  INAUDIBLE,
  MAX_VOICES,
  VoiceLimiter,
  defaultPriority,
  type VoicePriority,
  type VoiceSlot,
} from "../../apps/client/src/game/sound/voices.ts";

interface DefaultPriorityCase {
  bus: string;
  hasDistance: boolean;
  distance: number;
  expected: VoicePriority;
}

interface LimiterStepInput {
  op: "admit_add" | "admit_only" | "remove";
  id: number;
  prio: VoicePriority;
  level: number;
  now: number;
  duration: number;
}

interface LimiterStepExpectation {
  op: string;
  id: number;
  prio: VoicePriority;
  level: number;
  now: number;
  duration: number;
  ok: boolean;
  victimId: number;
  count: number;
  stolen: number;
  dropped: number;
  killedIds: number[];
}

interface LimiterScenario {
  name: string;
  cap: number;
  steps: LimiterStepExpectation[];
}

interface TrackedSlot extends VoiceSlot {
  readonly id: number;
  killed: boolean;
}

function makeSlot(id: number, prio: VoicePriority, level: number, now: number, duration: number, onKill: (id: number) => void): TrackedSlot {
  const end = now + duration;
  const s: TrackedSlot = {
    id,
    prio,
    level,
    end,
    killed: false,
    score: (t: number) => level * Math.max(0, Math.min(1, (end - t) / duration)),
    kill: () => {
      s.killed = true;
      onKill(id);
    },
  };
  return s;
}

function runScenario(name: string, cap: number, inputs: LimiterStepInput[]): LimiterScenario {
  const lim = new VoiceLimiter(cap);
  const byId = new Map<number, TrackedSlot>();
  const steps: LimiterStepExpectation[] = [];
  let currentKilledBatch: number[] = [];

  for (const inp of inputs) {
    currentKilledBatch = [];
    let ok = false;
    let victimId = -1;

    if (inp.op === "remove") {
      const target = byId.get(inp.id);
      if (target) {
        lim.remove(target);
        byId.delete(inp.id);
        ok = true;
      }
    } else {
      const adm = lim.admit(inp.prio, inp.level, inp.now);
      ok = adm.ok;
      if (adm.ok && adm.victim) {
        victimId = (adm.victim as TrackedSlot).id;
      }
      if (inp.op === "admit_add" && adm.ok) {
        const slot = makeSlot(inp.id, inp.prio, inp.level, inp.now, inp.duration, (killedId) => {
          currentKilledBatch.push(killedId);
        });
        byId.set(inp.id, slot);
        lim.add(slot, adm.victim);
      }
    }

    steps.push({
      op: inp.op,
      id: inp.id,
      prio: inp.prio,
      level: inp.level,
      now: inp.now,
      duration: inp.duration,
      ok,
      victimId,
      count: lim.count,
      stolen: lim.stolen,
      dropped: lim.dropped,
      killedIds: currentKilledBatch,
    });
  }

  return { name, cap, steps };
}

function buildDefaultPriorityCases(): DefaultPriorityCase[] {
  const cases: Array<[string, number | null]> = [
    ["ambience", null],
    ["ambience", 0],
    ["ambience", 5],
    ["ambience", 200],
    ["sfx", null],
    ["sfx", 0],
    ["sfx", 20],
    ["sfx", DISTANT_GUNFIRE],
    ["sfx", DISTANT_GUNFIRE + 0.01],
    ["sfx", 250],
    ["music", null],
    ["music", 10],
    ["ui", null],
  ];

  return cases.map(([bus, d]) => ({
    bus,
    hasDistance: d !== null,
    distance: d ?? 0,
    expected: defaultPriority(bus, d),
  }));
}

function buildScenarios(): LimiterScenario[] {
  // 1. Self gunfire (prio 0) steals distant gunfire (prio 3)
  const s1: LimiterStepInput[] = [];
  for (let i = 1; i <= 4; i++) {
    s1.push({ op: "admit_add", id: i, prio: 3, level: 0.5, now: 0, duration: 2 });
  }
  s1.push({ op: "admit_add", id: 5, prio: 0, level: 0.2, now: 0, duration: 2 });

  // 2. Lower priority rejected without stealing
  const s2: LimiterStepInput[] = [];
  for (let i = 1; i <= 3; i++) {
    s2.push({ op: "admit_add", id: i, prio: 1, level: 0.3, now: 0, duration: 2 });
  }
  s2.push({ op: "admit_add", id: 4, prio: 3, level: 1.0, now: 0, duration: 2 });
  s2.push({ op: "admit_add", id: 5, prio: 2, level: 1.0, now: 0, duration: 2 });

  // 3. Same priority steals lowest score only when victimScore <= level * 1.5
  const s3: LimiterStepInput[] = [
    { op: "admit_add", id: 1, prio: 2, level: 0.8, now: 0, duration: 2 },
    { op: "admit_add", id: 2, prio: 2, level: 0.1, now: 0, duration: 2 },
    // 0.1 > 0.05 * 1.5 (0.075) => rejected
    { op: "admit_add", id: 3, prio: 2, level: 0.05, now: 0, duration: 2 },
    // 0.1 > 0.066 * 1.5 (0.099) => rejected
    { op: "admit_add", id: 4, prio: 2, level: 0.066, now: 0, duration: 2 },
    // 0.1 <= 0.1 * 1.5 (0.15) => steals id=2
    { op: "admit_add", id: 5, prio: 2, level: 0.1, now: 0, duration: 2 },
    // 0.1 <= 0.5 * 1.5 => steals id=5
    { op: "admit_add", id: 6, prio: 2, level: 0.5, now: 0, duration: 2 },
  ];

  // 4. Picks worst priority first even if louder than higher-priority sound
  const s4: LimiterStepInput[] = [
    { op: "admit_add", id: 1, prio: 2, level: 0.01, now: 0, duration: 2 },
    { op: "admit_add", id: 2, prio: 3, level: 0.9, now: 0, duration: 2 },
    { op: "admit_add", id: 3, prio: 1, level: 0.2, now: 0, duration: 2 },
  ];

  // 5. Inaudible filtering, prune boundary (end + 0.1 < now), and explicit remove
  const s5: LimiterStepInput[] = [
    { op: "admit_add", id: 1, prio: 0, level: 0.00399, now: 0, duration: 2 },
    { op: "admit_add", id: 2, prio: 0, level: 0.0, now: 0, duration: 2 },
    { op: "admit_add", id: 3, prio: 0, level: INAUDIBLE, now: 0, duration: 2 },
    // At now = 2.09: end + 0.1 = 2.10, NOT < 2.09 => still occupied, prio 3 rejected
    { op: "admit_add", id: 4, prio: 3, level: 0.1, now: 2.09, duration: 1 },
    // At now = 2.11: end + 0.1 = 2.10 < 2.11 => pruned, prio 3 admitted freely
    { op: "admit_add", id: 5, prio: 3, level: 0.1, now: 2.11, duration: 1 },
    { op: "remove", id: 5, prio: 3, level: 0, now: 2.2, duration: 0 },
    { op: "admit_add", id: 6, prio: 2, level: 0.4, now: 2.2, duration: 1 },
  ];

  // 6. Full MAX_VOICES = 32 combat burst with time-decaying score
  const s6: LimiterStepInput[] = [];
  let nextId = 1;
  for (let i = 0; i < 64; i++) {
    const prio = ([0, 1, 2, 2, 3, 3, 2, 1] as const)[i % 8]!;
    const level = Number((0.05 + ((i * 17) % 10) * 0.09).toFixed(4));
    const now = Number((i * 0.04).toFixed(4));
    const duration = Number((0.5 + (i % 5) * 0.45).toFixed(4));
    s6.push({ op: "admit_add", id: nextId++, prio, level, now, duration });
  }
  // Advance past short sounds and test admit_only followed by admit_add
  s6.push({ op: "admit_only", id: nextId++, prio: 1, level: 0.6, now: 3.1, duration: 1.0 });
  s6.push({ op: "admit_add", id: nextId++, prio: 1, level: 0.6, now: 3.1, duration: 1.0 });

  return [
    runScenario("fill_and_steal_by_priority", 4, s1),
    runScenario("reject_lower_priority", 3, s2),
    runScenario("same_priority_steal_threshold", 2, s3),
    runScenario("worst_priority_first_then_score", 2, s4),
    runScenario("inaudible_prune_and_remove", 1, s5),
    runScenario("combat_burst_max_voices", MAX_VOICES, s6),
  ];
}

const here = path.dirname(fileURLToPath(import.meta.url));
const repoRoot = path.resolve(here, "../..");
const outPath = path.join(repoRoot, "apps/unity/Assets/Tests/EditMode/Data/voices.json");
fs.mkdirSync(path.dirname(outPath), { recursive: true });

const payload = {
  maxVoices: MAX_VOICES,
  distantGunfire: DISTANT_GUNFIRE,
  inaudible: INAUDIBLE,
  defaultPriorities: buildDefaultPriorityCases(),
  scenarios: buildScenarios(),
};

fs.writeFileSync(outPath, JSON.stringify(payload, null, 2) + "\n", "utf8");
console.log(
  `[voiceVectors.ts] Wrote ${path.relative(repoRoot, outPath)} (${payload.defaultPriorities.length} priority cases, ${payload.scenarios.length} scenarios)`,
);
