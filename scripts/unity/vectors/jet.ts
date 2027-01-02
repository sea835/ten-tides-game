// Sinh apps/unity/CoreTests~/Vectors/jet.json cho Core/Air/WarJet.cs từ packages/content/src/warJet.ts.
// Chạy tay: `npx tsx scripts/unity/vectors/jet.ts`
import { writeFileSync } from "node:fs";
import { dirname, join, resolve } from "node:path";
import { fileURLToPath } from "node:url";
import { buildIndex } from "../../../packages/content/src/battle.ts";
import type { UnitPose } from "../../../packages/content/src/naval.ts";
import { jetEntry, jetPark, warJetBlocked, warJetBounds, warJetMoveOk, warJetRoll, warJetStep } from "../../../packages/content/src/warJet.ts";

const OUT = join(resolve(dirname(fileURLToPath(import.meta.url)), "../../.."), "apps/unity/CoreTests~/Vectors/jet.json");

const boxes = [{ x: 100, y: 10, z: 0, w: 12, h: 20, d: 8, rot: 0.3, pitch: 0, mat: "concrete" as const, solid: true }];
const trees = [
  { x: 120, z: 30, height: 12 },
  { x: 130, z: 30, height: 3 },
];
const map: any = { world: { heightAt: (x: number) => -2.5 + 0.05 * x, trees }, index: buildIndex(boxes as any) };

const start = (y: number, speed: number): UnitPose => ({ x: 100, y, z: -300, yaw: 0.2, pitch: 0, roll: 0, speed });
const steps = [
  { from: start(100, 80), wantYaw: 1.4, wantPitch: 2, throttle: 1 },
  { from: start(255, 100), wantYaw: -2, wantPitch: 1, throttle: 0.5 },
  { from: start(100, 60), wantYaw: 0.2, wantPitch: -2, throttle: -1 },
  { from: start(4, 50), wantYaw: 0.2, wantPitch: 0.35, throttle: 1 },
].map((run) => {
  let p = run.from;
  const out: UnitPose[] = [];
  for (let k = 0; k < 60; k++) out.push((p = warJetStep(p, run.wantYaw, run.wantPitch, run.throttle, 1 / 30)));
  return { ...run, out };
});
const rolls = [
  { from: start(3, 0), throttle: 1, steer: 0.3 },
  { from: start(3, 40), throttle: -1, steer: -1 },
  { from: start(3, 10), throttle: 0, steer: 0 },
].map((run) => {
  let p = run.from;
  const out: UnitPose[] = [];
  for (let k = 0; k < 60; k++) out.push((p = warJetRoll(p, run.throttle, run.steer, 1 / 30)));
  return { ...run, out };
});
const bounds = [
  [0, 0],
  [800, 0],
  [0, -801],
  [900, 0],
  [700, 700],
].map(([x, z]) => ({ x, z, out: warJetBounds(x!, z!) }));
const blocked = [
  [100, 5, 0],
  [100, 25, 0],
  [120, 10, 30],
  [130, 10, 30],
  [100, 0, -300],
  [100, 2.5, -300],
].map(([x, y, z]) => ({ x, y, z, out: warJetBlocked(map, x!, y!, z!) }));
const v = (x: number, y: number, z: number) => ({ x, y, z });
const moves = [
  { prev: v(0, 120, 0), next: v(0, 120, 4), elapsed: 0.05 },
  { prev: v(0, 120, 0), next: v(0, 120, 40), elapsed: 0.05 },
  { prev: v(0, 120, 0), next: v(0, 120, 2), elapsed: 1 },
  { prev: v(100, 2.5, -300), next: v(100, 2.5, -298), elapsed: 1 },
  { prev: v(100, 12, -30), next: v(100, 12, 30), elapsed: 0.6 },
  { prev: v(0, 259, 0), next: v(0, 263, 6), elapsed: 0.1 },
].map((m) => ({ ...m, out: warJetMoveOk(map, m.prev, m.next, m.elapsed) }));
const entries = [
  [-262, 0],
  [228, 40],
].map(([x, z]) => {
  const e = jetEntry({ war: { bases: { blue: { x, z } } } } as any, "blue");
  return { x, z, out: e };
});

const pad = { x: -240, z: -20, rotY: 1.2 };
const war = { airfield: { flag: "e", x: -120, z0: -140, z1: 100 }, helipads: { blue: pad } };
const parks = { strip: war.airfield, pad, runway: jetPark({ ...map, war }, "blue", true), beside: jetPark({ ...map, war }, "blue", false) };

writeFileSync(OUT, JSON.stringify({ boxes, trees, steps, rolls, bounds, blocked, moves, entries, parks }));
console.log("jet.json:", blocked.map((b) => b.out).join(), moves.map((m) => m.out).join());
