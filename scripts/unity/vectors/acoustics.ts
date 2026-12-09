// Sinh vector đối chiếu cho Core/Audio (C#): apps/unity/CoreTests~/Vectors/acoustics.json. Chạy tay:
// `npx tsx scripts/unity/vectors/acoustics.ts` (không nằm trong package.json). Chạy hai lần phải ra cùng tệp.
//
// Import thẳng apps/client/src/game/sound/acoustics.ts (hàm thuần) và environment.ts (lưới ô 6 m, TTL 15 s) rồi gọi với đầu
// vào cố định (PRNG mulberry32, không Math.random). environment.ts đọc đồng hồ qua performance.now() nên script thay bằng
// đồng hồ giả (giây × 1000); bản đồ là BattleMap giả chỉ có world.heightAt (giải tích, cộng/nhân thuần), world.trees, treeDead
// và index khối thật (buildIndex của packages/content), nên C# dựng cùng bản đồ từ cùng danh sách khối bằng Boxes.BuildIndex.
// Infinity ghi thành null (JSON.stringify làm sẵn).
import { writeFileSync } from "node:fs";
import { dirname, join, resolve } from "node:path";
import { fileURLToPath } from "node:url";
import {
  CRACK_RANGE, ENV_SHAPE, MAX_SOUND_DELAY, PROBE_DIRS, PROBE_REACH, SNAP_RANGE, SPEED_OF_SOUND, WHIZ_RANGE,
  classifyEnvironment, closestApproach, duckAt, echoTaps, flybyTiming,
} from "../../../apps/client/src/game/sound/acoustics.ts";
import { acousticAt, setAcousticMap } from "../../../apps/client/src/game/sound/environment.ts";
import { buildIndex, type BattleBox, type BattleMap } from "../../../packages/content/src/battle.ts";

const REPO_ROOT = resolve(dirname(fileURLToPath(import.meta.url)), "../../..");
const OUT = join(REPO_ROOT, "apps/unity/CoreTests~/Vectors/acoustics.json");

// PRNG mulberry32, hạt cố định.
function rng(seed: number): () => number {
  let a = seed >>> 0;
  return () => {
    a = (a + 0x6d2b79f5) >>> 0;
    let t = a;
    t = Math.imul(t ^ (t >>> 15), t | 1);
    t ^= t + Math.imul(t ^ (t >>> 7), t | 61);
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}
const R = rng(20260901);
const num = (lo: number, hi: number) => lo + R() * (hi - lo);
const int = (lo: number, hi: number) => lo + Math.floor(R() * (hi - lo + 1));
const pick = <T,>(xs: readonly T[]): T => xs[Math.floor(R() * xs.length)]!;
const r3 = (v: number) => Math.round(v * 1000) / 1000;
const rnum = (lo: number, hi: number) => r3(num(lo, hi));

// Đồng hồ giả cho performance.now (environment.ts đọc lúc gọi).
let fakeNow = 0;
Object.defineProperty(globalThis, "performance", { value: { now: () => fakeNow }, configurable: true, writable: true });

// ---------------------------------------------------------------------------- closestApproach

const approachCases: unknown[] = [];
for (let i = 0; i < 80; i++) {
  const o = [rnum(-40, 40), rnum(0, 6), rnum(-40, 40)];
  const len = i % 10 === 0 ? 0 : rnum(5, 300);
  const dir = [num(-1, 1), num(-0.3, 0.3), num(-1, 1)];
  const dl = Math.hypot(dir[0]!, dir[1]!, dir[2]!);
  const e = [r3(o[0]! + (dir[0]! / dl) * len), r3(o[1]! + (dir[1]! / dl) * len), r3(o[2]! + (dir[2]! / dl) * len)];
  // Tai: có khi sau đầu nòng, có khi quá điểm cuối, có khi sát đường đạn.
  const l = [rnum(-60, 60), rnum(0, 4), rnum(-60, 60)];
  const out = closestApproach(o[0]!, o[1]!, o[2]!, e[0]!, e[1]!, e[2]!, l[0]!, l[1]!, l[2]!);
  approachCases.push({ o, e, l, out });
}

// ---------------------------------------------------------------------------- flybyTiming

const flybyCases: unknown[] = [];
const velocities = [120, 280, 343, 343.5, 380, 500, 700, 900, 1200];
for (let i = 0; i < 160; i++) {
  const along = i % 9 === 0 ? pick([4, 0, -3, 2]) : rnum(0, 250);
  const miss = pick([0, 0.999, 1, 3.999, 4, 11.999, 12, rnum(0, 20), rnum(0, 20), rnum(0, 20)]);
  const passes = R() < 0.7;
  const shooterDist = i % 11 === 0 ? pick([-5, 0, 800]) : rnum(0, 500);
  const velocity = i % 13 === 0 ? pick([0, 0.5]) : pick(velocities);
  const suppressed = R() < 0.25;
  const useMin = i % 4 === 0;
  const minAlong = useMin ? pick([0, 1, 8]) : null;
  const out = minAlong === null
    ? flybyTiming(along, miss, passes, shooterDist, velocity, suppressed)
    : flybyTiming(along, miss, passes, shooterDist, velocity, suppressed, minAlong);
  flybyCases.push({ along, miss, passes, shooterDist, velocity, suppressed, minAlong, out });
}

// ---------------------------------------------------------------------------- classifyEnvironment

const wallVal = (): number | typeof Infinity => {
  const r = R();
  if (r < 0.25) return Infinity;
  if (r < 0.35) return pick([11.999, 12, 29.999, 30, 1.5]);
  return rnum(1, 40);
};
const classifyCases: unknown[] = [];
for (let i = 0; i < 200; i++) {
  const n = i % 17 === 0 ? pick([0, 1, 4, 5, 10]) : PROBE_DIRS;
  const mode = i % 4;
  const walls: number[] = [];
  for (let k = 0; k < n; k++) {
    // mode 0: kín gần (trong nhà), 1: vách lưng chừng (phố), 2+: thưa.
    walls.push(mode === 0 ? (R() < 0.8 ? rnum(2, 11.9) : wallVal()) : mode === 1 ? (R() < 0.6 ? rnum(12, 29.9) : wallVal()) : (R() < 0.15 ? wallVal() : R() < 0.5 ? Infinity : rnum(30, 40)));
  }
  const roof = pick([Infinity, 3, 7.999, 8, rnum(1, 12), rnum(1, 12)]);
  const trees = pick([0, 7, 8, 9, int(0, 14)]);
  const rise = pick([0, 6, 6.001, 9, 12, rnum(-5, 12)]);
  classifyCases.push({ walls, roof, trees, rise, out: classifyEnvironment({ walls, roof, trees, rise }) });
}

// ---------------------------------------------------------------------------- echoTaps

const echoCases: unknown[] = [];
for (let i = 0; i < 150; i++) {
  const n = i % 15 === 0 ? pick([0, 3, 5]) : PROBE_DIRS;
  const walls: number[] = [];
  for (let k = 0; k < n; k++) {
    const r = R();
    walls.push(r < 0.2 ? Infinity : r < 0.3 ? pick([1.4, 1.5, 0, -2]) : r < 0.4 && k > 0 ? r3(walls[k - 1]! + 1) : rnum(1, 40));
  }
  const yaw = rnum(-7, 7);
  const strength = i % 12 === 0 ? pick([0, -1]) : rnum(0.1, 1.5);
  const max = i % 3 === 0 ? pick([1, 2, 5, 8]) : null;
  const minDist = i % 5 === 0 ? pick([0, 3, 10]) : null;
  let out;
  if (max === null && minDist === null) out = echoTaps(walls, yaw, strength);
  else if (minDist === null) out = echoTaps(walls, yaw, strength, max!);
  else out = echoTaps(walls, yaw, strength, max ?? 3, minDist);
  echoCases.push({ walls, yaw, strength, max, minDist, out });
}

// ---------------------------------------------------------------------------- duckAt

const duckCases: unknown[] = [];
for (let i = 0; i < 160; i++) {
  const seconds = pick([0.05, 0.5, 2, 4, rnum(0.2, 8)]);
  const attack = pick([0.05, 0.2, 0.5, 1.5, 3, rnum(0.01, 2)]);
  const d = { start: rnum(-2, 10), seconds, depth: rnum(0.1, 1), attack };
  const now = i % 5 === 0 ? pick([d.start, d.start + attack, d.start + seconds, d.start + seconds * 0.3, d.start - 0.5]) : d.start + rnum(-1, seconds + 1);
  duckCases.push({ duck: d, now, out: duckAt(d, now) });
}

// ---------------------------------------------------------------------------- lưới ô acousticAt

// Mặt đất giải tích (chỉ + − × ÷ và max, để C# khớp từng bit): dốc nhẹ theo x cộng một ngọn đồi tại (50, −50) bán kính 40.
function heightAt(x: number, z: number): number {
  const dx = x - 50;
  const dz = z + 50;
  const hill = Math.max(0, 1 - (dx * dx + dz * dz) / 1600);
  return 0.01 * x + 12 * hill;
}
const MATS = ["concrete", "plaster", "brick", "metal", "container", "wood", "stone"] as const;
const box = (x: number, y: number, z: number, w: number, h: number, d: number, rot = 0, mat: BattleBox["mat"] = "concrete", solid = true): BattleBox =>
  ({ x, y, z, w, h, d, rot, pitch: 0, mat, solid });

function makeBoxes(seed: number): BattleBox[] {
  const rr = rng(seed);
  const rn = (lo: number, hi: number) => r3(lo + rr() * (hi - lo));
  const boxes: BattleBox[] = [];
  // Căn phòng kín quanh (0, 0): bốn tường cao 4 m, mái ở y 3,2.
  boxes.push(box(4, 2, 0, 0.3, 4, 8.3), box(-4, 2, 0, 0.3, 4, 8.3), box(0, 2, 4, 8.3, 4, 0.3), box(0, 2, -4, 8.3, 4, 0.3), box(0, 3.2, 0, 8.6, 0.3, 8.6, 0, "wood"));
  // Dãy nhà phố quanh (−40, −40): tường sát nhau.
  for (let i = 0; i < 6; i++) boxes.push(box(-40 + (i % 3) * 14 - 14, 3, -40 + Math.floor(i / 3) * 14 - 7, rn(6, 12), 6, rn(6, 12), rn(0, 1.5), pick2(rr, MATS)));
  // Hộp rải rác, có hộp không đặc (đường kẻ) và hàng rào.
  for (let i = 0; i < 16; i++) boxes.push(box(rn(-70, 70), rn(0.5, 3), rn(-70, 70), rn(1, 8), rn(1, 6), rn(1, 8), rn(0, 3), pick2(rr, MATS), rr() > 0.15));
  boxes.push(box(20, 1, 0, 6, 2, 0.1, 0, "fence"));
  return boxes;
}
function pick2<T>(rr: () => number, xs: readonly T[]): T {
  return xs[Math.floor(rr() * xs.length)]!;
}

const boxesA = makeBoxes(777);
const boxesB = makeBoxes(4242).slice(5);
// Cây: rải rác cộng một cụm 12 cây quanh (−50, 50); vài cây đã đổ.
const treesA: { x: number; z: number }[] = [];
for (let i = 0; i < 40; i++) treesA.push({ x: rnum(-80, 80), z: rnum(-80, 80) });
for (let i = 0; i < 12; i++) treesA.push({ x: rnum(-56, -44), z: rnum(44, 56) });
const treeDeadA = new Uint8Array(treesA.length);
for (let i = 0; i < treesA.length; i++) if (i % 9 === 4) treeDeadA[i] = 1;
// Cụm cây thứ hai (dùng cho bản đồ B): không cây đổ, không mảng treeDead.
const treesB = treesA.slice(40).map((t) => ({ x: t.x + 3, z: t.z - 2 }));

const makeMap = (boxes: BattleBox[], trees: { x: number; z: number }[], dead: Uint8Array | undefined): BattleMap => ({
  world: { heightAt, trees } as unknown as BattleMap["world"],
  index: buildIndex(boxes),
  treeDead: dead,
} as unknown as BattleMap);

let mapA = makeMap(boxesA, treesA, treeDeadA);
const mapB = makeMap(boxesB, treesB, undefined);
let current: BattleMap | null = mapA;
setAcousticMap(() => current);

type Step =
  | { op: "query"; x: number; y: number; z: number; now: number; out: unknown }
  | { op: "kill"; map: "A" | "B"; box: number }
  | { op: "use"; map: "A" | "B" | null }
  | { op: "sweep"; count: number; now: number };

const steps: Step[] = [];
const query = (x: number, y: number, z: number, now: number) => {
  fakeNow = now * 1000;
  const c = acousticAt(x, y, z);
  steps.push({ op: "query", x, y, z, now, out: c === null ? null : { kind: c.kind, walls: Array.from(c.walls) } });
};
const kill = (map: "A" | "B", i: number) => {
  const m = map === "A" ? mapA : mapB;
  m.index.dead ??= new Uint8Array(m.index.boxes.length);
  m.index.dead[i] = 1;
  steps.push({ op: "kill", map, box: i });
};
const use = (map: "A" | "B" | null) => {
  current = map === "A" ? mapA : map === "B" ? mapB : null;
  steps.push({ op: "use", map });
};

let t = 100;
// Điểm chọn sẵn cho từng loại môi trường.
query(0.5, 1.5, 0.5, t);     // trong phòng kín: indoor
query(50, 12, -50, t);       // đỉnh đồi: hilltop
query(-50, 1.5, 50, t);      // cụm cây: forest
query(-40, 1.5, -40, t);     // giữa dãy nhà: urban
query(90, 1.5, 90, t);       // trống: open
query(-300, 1.5, 300, t);    // ngoài bản đồ (ô khoá âm)
// Bộ nhớ ô: cùng ô, điểm khác → dùng chung kết quả; phá tường rồi hỏi lại trong TTL vẫn cũ, tới 15 s mới dò lại.
query(1.5, 1.5, 1.5, t + 5);
kill("A", 0);
kill("A", 4);
query(2.5, 1.5, 2.5, t + 10);
query(0.5, 1.5, 0.5, t + 14.75);
query(0.5, 1.5, 0.5, t + 15);          // đúng 15 s: không còn "< TTL", dò lại
query(0.5, 1.5, 0.5, t + 15.25);
// Tầng (y) khác cho ra ô khác; y thấp hơn mặt đất 1,4 m vẫn dò ở tầm tai.
query(0.5, 5, 0.5, t + 16);
query(0.5, 9, 0.5, t + 16);
query(0.5, -3, 0.5, t + 16);
// Đổi bản đồ: ô cũ bị xoá; về lại bản đồ cũ thì dò lại; null thì không có gì.
use("B");
query(0.5, 1.5, 0.5, t + 20);
query(-50, 1.5, 50, t + 20);
use(null);
query(0.5, 1.5, 0.5, t + 21);
use("B");
kill("B", 2);
query(0.5, 1.5, 0.5, t + 22);          // còn trong bộ nhớ (cùng bản đồ B, ô chưa quá hạn dù đã null)
use("A");
query(0.5, 1.5, 0.5, t + 23);
// Đầy 2048 ô thì xoá hết: quét 2049 ô mới, rồi hỏi lại ô đã nhớ sau khi phá thêm tường.
query(-50, 1.5, 50, t + 24);
kill("A", 8);
kill("A", 9);
// Ô thứ i: x = ((i % 900) − 450)·6 + 3, y = 1,5, z = (200 + ⌊i / 900⌋)·6 + 3.
steps.push({ op: "sweep", count: 2049, now: t + 25 });
fakeNow = (t + 25) * 1000;
for (let i = 0; i < 2049; i++) acousticAt(((i % 900) - 450) * 6 + 3, 1.5, (200 + Math.floor(i / 900)) * 6 + 3);
query(-50, 1.5, 50, t + 26);
// Ngẫu nhiên: 150 điểm trên cả bản đồ, thời gian tăng dần.
let tt = t + 100;
for (let i = 0; i < 150; i++) {
  if (i === 50) kill("A", int(0, boxesA.length - 1));
  if (i === 100) kill("A", int(0, boxesA.length - 1));
  tt += pick([0, 0.25, 1, 3, 8, 16]);
  query(rnum(-85, 85), pick([0, 1.5, 4, 9, 13]), rnum(-85, 85), tt);
}

// Chép bản đồ cho C# dựng lại.
const dumpBox = (b: BattleBox) => ({ x: b.x, y: b.y, z: b.z, w: b.w, h: b.h, d: b.d, rot: b.rot, pitch: b.pitch, mat: b.mat, solid: b.solid });

const doc = {
  generator: "scripts/unity/vectors/acoustics.ts",
  source: ["apps/client/src/game/sound/acoustics.ts", "apps/client/src/game/sound/environment.ts"],
  consts: {
    speedOfSound: SPEED_OF_SOUND, maxSoundDelay: MAX_SOUND_DELAY, crackRange: CRACK_RANGE, snapRange: SNAP_RANGE,
    whizRange: WHIZ_RANGE, probeDirs: PROBE_DIRS, probeReach: PROBE_REACH,
  },
  envShape: ENV_SHAPE,
  closestApproach: approachCases,
  flybyTiming: flybyCases,
  classify: classifyCases,
  echoTaps: echoCases,
  duckAt: duckCases,
  grid: {
    cell: 6, floor: 4, ttl: 15, maxCells: 2048,
    hill: { cx: 50, cz: -50, r2: 1600, height: 12, slope: 0.01 },
    maps: {
      A: { boxes: boxesA.map(dumpBox), trees: treesA, treeDead: Array.from(treeDeadA) },
      B: { boxes: boxesB.map(dumpBox), trees: treesB, treeDead: null },
    },
    steps,
  },
};
const counts = {
  closestApproach: approachCases.length, flybyTiming: flybyCases.length, classify: classifyCases.length,
  echoTaps: echoCases.length, duckAt: duckCases.length, gridSteps: steps.length,
};
(doc as Record<string, unknown>).count = Object.values(counts).reduce((a, b) => a + b, 0);

writeFileSync(OUT, JSON.stringify(doc, null, 1) + "\n");
console.log(`ghi ${OUT}`);
console.log(JSON.stringify(counts));
