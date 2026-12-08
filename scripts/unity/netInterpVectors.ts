import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { INTERP_DELAY, PatchClock, Track } from "../../apps/client/src/game/netInterp.ts";

interface ClockStep {
  now: number;
  time: number;
  interval: number;
  count: number;
}

interface TrackPushInput {
  t: number;
  x: number;
  y: number;
  z: number;
  yaw: number;
}

interface TrackSampleExpectation {
  rt: number;
  hit: boolean;
  x: number;
  y: number;
  z: number;
  rotY: number;
}

interface TrackScenario {
  name: string;
  pushes: TrackPushInput[];
  queries: TrackSampleExpectation[];
}

function buildClockVectors(): ClockStep[] {
  const clock = new PatchClock();
  // Normal 20Hz with jitter, burst (gap <= 0.005), moderate drift, huge packet loss (gap > 0.5), big error (> 0.25)
  const inputs = [
    1.0,
    1.052,
    1.098,
    1.155,
    1.157, // coalesced burst (gap = 0.002 <= 0.005)
    1.21,
    1.255,
    1.305,
    1.36,
    1.402,
    2.1, // packet loss gap > 0.5 -> snap
    2.148,
    2.203,
    2.249,
    2.58, // err > 0.25 -> snap
    2.63,
    2.681,
  ];
  return inputs.map((now) => {
    const time = clock.tick(now);
    return { now, time, interval: clock.interval, count: clock.count };
  });
}

function runScenario(name: string, pushes: TrackPushInput[], queryTimes: number[]): TrackScenario {
  const track = new Track();
  for (const p of pushes) {
    track.push(p.t, p.x, p.y, p.z, p.yaw);
  }
  const queries: TrackSampleExpectation[] = queryTimes.map((rt) => {
    const out = { x: 0, y: 0, z: 0, rotY: 0 };
    const hit = track.sample(rt, out);
    return { rt, hit, x: out.x, y: out.y, z: out.z, rotY: out.rotY };
  });
  return { name, pushes, queries };
}

function buildTrackScenarios(): TrackScenario[] {
  // 1. Empty track
  const empty = runScenario("empty", [], [0, 1.0]);

  // 2. Single sample
  const single = runScenario(
    "single",
    [{ t: 1.0, x: 3.5, y: 1.2, z: -4.0, yaw: 0.75 }],
    [0.5, 1.0, 1.5],
  );

  // 3. Multi-sample curved motion + yaw wrapping across ±π + coalesced t<=lt + clamp/extrapolation + >CAP ring buffer
  const multiPushes: TrackPushInput[] = [];
  for (let i = 0; i < 12; i++) {
    const t = 10.0 + i * 0.05;
    const angle = Math.PI - 0.35 + i * 0.12; // crosses +π into negative when wrapped to [-π, π]
    const wrappedYaw = Math.atan2(Math.sin(angle), Math.cos(angle));
    multiPushes.push({
      t,
      x: i * 0.6 + Math.sin(i * 0.4) * 0.25,
      y: 2.0 + Math.cos(i * 0.3) * 0.4,
      z: -5.0 + i * 0.45,
      yaw: wrappedYaw,
    });
  }
  // Also test coalesced sample with t <= lt (overwrites newest at same lt)
  multiPushes.push({
    t: 10.54,
    x: 7.1,
    y: 1.9,
    z: 0.2,
    yaw: -Math.PI + 0.05,
  });
  // Ring buffer holds last CAP=8 samples: t from 10.20 to 10.55
  const multiQueries = [
    10.0, // before oldest -> clamp to oldest
    10.2, // exact oldest
    10.225, // mid segment 0-1
    10.312, // mid interior segment
    10.487, // near newest
    10.55, // exact newest
    10.6, // extrapolate within 0.12
    10.8, // extrapolate clamped at 0.12
  ];
  const multi = runScenario("multi_wrap_ring", multiPushes, multiQueries);

  // 4. Packet loss (large time gap) + yaw reverse wrap -π -> +π
  const lossPushes: TrackPushInput[] = [
    { t: 1.0, x: 0, y: 0, z: 0, yaw: -3.0 },
    { t: 1.05, x: 0.4, y: 0.1, z: 0.2, yaw: -3.1 },
    { t: 1.85, x: 4.4, y: 0.5, z: 2.2, yaw: 3.05 }, // gap 0.8s, dist ~4.9m < TELEPORT (12m), wraps across -π/+π
    { t: 1.9, x: 4.8, y: 0.6, z: 2.4, yaw: 2.95 },
  ];
  const loss = runScenario("packet_loss_yaw_wrap", lossPushes, [1.02, 1.45, 1.87, 1.95]);

  // 5. Teleport jump (> 12m resets track buffer)
  const teleportPushes: TrackPushInput[] = [
    { t: 5.0, x: 1.0, y: 2.0, z: 3.0, yaw: 0.2 },
    { t: 5.05, x: 1.5, y: 2.0, z: 3.2, yaw: 0.3 },
    { t: 5.1, x: 20.0, y: 5.0, z: 3.2, yaw: -1.2 }, // jump = 18.5m > 12m -> resets
    { t: 5.15, x: 20.5, y: 5.1, z: 3.6, yaw: -1.1 },
  ];
  const teleport = runScenario("teleport_jump", teleportPushes, [5.02, 5.1, 5.125, 5.2]);

  return [empty, single, multi, loss, teleport];
}

const here = path.dirname(fileURLToPath(import.meta.url));
const repoRoot = path.resolve(here, "../..");
const outPath = path.join(repoRoot, "apps/unity/Assets/Tests/EditMode/Data/netInterp.json");
fs.mkdirSync(path.dirname(outPath), { recursive: true });

const payload = {
  interpDelay: INTERP_DELAY,
  clockTicks: buildClockVectors(),
  scenarios: buildTrackScenarios(),
};

fs.writeFileSync(outPath, JSON.stringify(payload, null, 2) + "\n", "utf8");
console.log(`Wrote ${outPath} (${payload.clockTicks.length} clock ticks, ${payload.scenarios.length} scenarios)`);
