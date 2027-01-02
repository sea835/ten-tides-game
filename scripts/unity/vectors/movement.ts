// Vector đối chiếu cho TenTides.Core.Movement (C#): isPlausibleMove, sanitizeGait và hằng số chuyển động.
// Chạy: npx tsx scripts/unity/vectors/movement.ts  (ghi apps/unity/CoreTests~/Vectors/movement.json)
// Hằng số trong LocalPlayer.tsx không export được nên được đọc thẳng từ mã nguồn (dòng `const NAME = ...;` ở mức đầu).
import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";
// Import theo đường dẫn tương đối: thư mục gốc không link @tentides/* (chỉ apps/server có).
import { GAIT, MAX_RUN_SPEED, MAX_SPEED_BOOST, type MoveMessage } from "../../../packages/protocol/src/index.ts";
import { ADRENALINE, CAMP_RADIUS, DIVE, JUGGERNAUT, LEAN, MAP_HALF_SIZE, PRONE_SPEED, PRONE_TIME } from "../../../packages/content/src/index.ts";
import { isPlausibleMove, sanitizeGait, type Position } from "../../../apps/server/src/movement.ts";

const here = path.dirname(fileURLToPath(import.meta.url));
const repoRoot = path.resolve(here, "../..", "..");
const outPath = path.join(repoRoot, "apps/unity/CoreTests~/Vectors/movement.json");

// PRNG xác định (mulberry32): cùng seed thì cùng vector mỗi lần chạy.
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

// Địa hình thử: e + a·sin(b·x) + c·cos(d·z). C# dùng đúng công thức này (không dùng heightAt của content).
type Ground = { e: number; a: number; b: number; c: number; d: number };
const GROUNDS: Ground[] = [
  { e: 0, a: 0, b: 0, c: 0, d: 0 },
  { e: 0.5, a: 2, b: 0.05, c: 1.5, d: 0.04 },
  { e: -3, a: 4, b: 0.11, c: 2.5, d: 0.07 },
];
const groundOf = (g: Ground) => (x: number, z: number) => g.e + g.a * Math.sin(g.b * x) + g.c * Math.cos(g.d * z);

// Hằng số: phần export sẵn, rồi phần đọc từ mã nguồn (movement.ts và LocalPlayer.tsx).
const constants: Record<string, number> = {
  MAX_RUN_SPEED,
  MAX_SPEED_BOOST,
  GAIT_SLIDE: GAIT.slide,
  GAIT_DIVE: GAIT.dive,
  GAIT_KIND: GAIT.kind,
  GAIT_AIR: GAIT.air,
  GAIT_LIGHT: GAIT.light,
  MAP_HALF_SIZE,
  CAMP_RADIUS,
  ADRENALINE_SPEED: ADRENALINE.speed,
  JUGGERNAUT_SPEED: JUGGERNAUT.speed,
  DIVE_LIFT: DIVE.lift,
  DIVE_BOOST: DIVE.boost,
  DIVE_SLIDE: DIVE.slide,
  DIVE_SLIDE_SPEED: DIVE.slideSpeed,
  DIVE_TIME: DIVE.time,
  LEAN_SIDE: LEAN.side,
  LEAN_DROP: LEAN.drop,
  LEAN_ROLL: LEAN.roll,
  PRONE_SPEED,
  PRONE_TIME,
};

// Đọc các dòng `const NAME = biểu_thức;` ở mức đầu, tính theo thứ tự có sẵn; bỏ qua dòng không phải số học.
function extractConsts(file: string): void {
  const lines = fs.readFileSync(file, "utf8").split("\n");
  for (const line of lines) {
    const m = /^const ([A-Z][A-Z0-9_]*) = (.+);\s*$/.exec(line);
    if (!m) continue;
    try {
      const names = Object.keys(constants);
      const v = new Function(...names, "Math", `return (${m[2]});`)(...names.map((n) => constants[n]), Math);
      if (typeof v === "number" && Number.isFinite(v)) constants[m[1]!] = v;
    } catch {
      // Không phải hằng số số học (new Vector3(), ...): bỏ qua.
    }
  }
}
extractConsts(path.join(repoRoot, "apps/server/src/movement.ts"));
extractConsts(path.join(repoRoot, "apps/client/src/game/LocalPlayer.tsx"));

const SPEED_TOLERANCE = constants.SPEED_TOLERANCE!;
const MIN_WINDOW_MS = constants.MIN_WINDOW_MS!;
if (SPEED_TOLERANCE === undefined || MIN_WINDOW_MS === undefined) throw new Error("không đọc được SPEED_TOLERANCE/MIN_WINDOW_MS");

// Ngưỡng vận tốc của server (đúng công thức trong isPlausibleMove), dùng để chọn các bước sát ngưỡng.
const limit = (elapsedMs: number, boost: number, carry: number): number => {
  const seconds = Math.max(elapsedMs, MIN_WINDOW_MS) / 1000;
  return (MAX_RUN_SPEED * MAX_SPEED_BOOST * SPEED_TOLERANCE * Math.max(1, boost) + carry * 1.5) * seconds + (carry > 0 ? 1.5 : 0);
};

type Vec3 = { x: number; y: number; z: number };
type MoveCase = {
  id: string;
  group: string;
  from: Vec3;
  to: Vec3;
  elapsedMs: number;
  half: number;
  boost: number;
  carry: number;
  ground: Ground;
  expected: boolean;
};

const HALF = MAP_HALF_SIZE;
const rand = rng(0x7e57c0de);
const between = (lo: number, hi: number) => lo + (hi - lo) * rand();
const pick = <T,>(xs: T[]): T => xs[Math.floor(rand() * xs.length)]!;

// Bỏ các ca nằm sát ngưỡng (sai số dấu phẩy động giữa JS và .NET có thể lật kết quả).
// Mép map (so sánh |x| > half) là so sánh chính xác nên không cần loại.
function nearBoundary(from: Vec3, to: Vec3, elapsedMs: number, g: Ground, boost: number, carry: number): boolean {
  const ground = groundOf(g)(to.x, to.z);
  if (Math.abs(to.y - (ground - 2)) < 1e-6) return true;
  const h = Math.hypot(to.x - from.x, to.z - from.z);
  return Math.abs(h - limit(elapsedMs, boost, carry)) < 1e-6;
}

const moves: MoveCase[] = [];
// 9 nhóm xoay vòng; mỗi nhóm 32 ca (288 ca), chọn ngẫu nhiên có seed, bỏ ca sát ngưỡng.
const GROUPS = ["walk", "sprint_edge", "too_fast", "boost", "carry", "teleport", "vertical", "window", "map_edge"] as const;
const PER_GROUP = 32;
for (const group of GROUPS) {
  let made = 0;
  let guard = 0;
  while (made < PER_GROUP) {
    if (++guard > 100000) throw new Error(`không sinh đủ ca cho ${group}`);
    const g = pick(GROUNDS);
    const half = HALF;
    let from: Vec3 = { x: between(-HALF * 0.9, HALF * 0.9), y: between(-5, 20), z: between(-HALF * 0.9, HALF * 0.9) };
    const elapsedMs = Math.round(between(16, 400));
    let boost = 1;
    let carry = 0;
    let elapsed = elapsedMs;
    let step: number;
    let to: Vec3;
    const angle = between(0, Math.PI * 2);
    const dirTo = (len: number): Vec3 => ({ x: from.x + Math.cos(angle) * len, y: 0, z: from.z + Math.sin(angle) * len });
    switch (group) {
      case "walk":
        step = between(0, 0.9) * limit(elapsed, 1, 0);
        to = dirTo(step);
        to.y = groundOf(g)(to.x, to.z) + between(-1.5, 3);
        break;
      case "sprint_edge":
        elapsed = Math.round(between(100, 300));
        step = between(0.9, 1.0) * limit(elapsed, 1, 0);
        to = dirTo(step);
        to.y = groundOf(g)(to.x, to.z) + between(-0.5, 2);
        break;
      case "too_fast":
        elapsed = Math.round(between(100, 300));
        step = between(1.05, 2.5) * limit(elapsed, 1, 0);
        to = dirTo(step);
        to.y = groundOf(g)(to.x, to.z) + between(-0.5, 2);
        break;
      case "boost":
        boost = pick([0.5, 1, 1.25, 1.5, 2]);
        elapsed = Math.round(between(100, 300));
        step = between(0.9, 1.1) * limit(elapsed, boost, 0);
        to = dirTo(step);
        to.y = groundOf(g)(to.x, to.z) + between(-0.5, 2);
        break;
      case "carry":
        carry = pick([0, 5, 9.5, 20]);
        elapsed = Math.round(between(100, 500));
        step = between(0.9, 1.1) * limit(elapsed, 1, carry);
        to = dirTo(step);
        to.y = groundOf(g)(to.x, to.z) + between(-0.5, 2);
        break;
      case "teleport":
        to = { x: between(-HALF, HALF), y: between(-5, 20), z: between(-HALF, HALF) };
        elapsed = Math.round(between(100, 2000));
        break;
      case "vertical":
        elapsed = Math.round(between(16, 400));
        step = between(0, 0.5) * limit(elapsed, 1, 0);
        to = dirTo(step);
        // Chui xuống dưới mặt đất hay chỉ cao hơn: độ sâu quanh ngưỡng 2 m (mốc tránh sát ngưỡng ở nearBoundary).
        to.y = groundOf(g)(to.x, to.z) - pick([1.5, 1.9, 2.1, 2.5, 3, 6]);
        break;
      case "window":
        elapsed = Math.round(between(0, 99));
        step = between(0.5, 1.1) * limit(100, 1, 0);
        to = dirTo(step);
        to.y = groundOf(g)(to.x, to.z) + between(-0.5, 2);
        break;
      default:
        // map_edge: đích nằm ngay mép hoặc vượt mép một chút (mép đúng bằng half là hợp lệ).
        elapsed = Math.round(between(100, 300));
        // Xuất phát sát mép, đích đúng mép hoặc vượt mép một chút (mép đúng bằng half là hợp lệ).
        if (rand() < 0.5) {
          from = { ...from, x: pick([1, -1]) * (HALF - between(0.5, 3)) };
          to = { x: pick([HALF, -HALF, HALF + 0.001, -HALF - 0.5]), y: 0, z: from.z + between(-1, 1) };
        } else {
          from = { ...from, z: pick([1, -1]) * (HALF - between(0.5, 3)) };
          to = { x: from.x + between(-1, 1), y: 0, z: pick([HALF, -HALF, HALF + 0.001, -HALF - 0.5]) };
        }
        to.y = groundOf(g)(to.x, to.z) + between(-0.5, 2);
    }
    if (nearBoundary(from, to, elapsed, g, boost, carry)) continue;
    const pos: Position = { x: from.x, y: from.y, z: from.z };
    const msg = { x: to.x, y: to.y, z: to.z, rotY: 0, moving: true, sitting: false } as MoveMessage;
    const expected = isPlausibleMove(pos, msg, elapsed, groundOf(g), half, boost, carry);
    moves.push({ id: `${group}-${String(made).padStart(2, "0")}`, group, from, to, elapsedMs: elapsed, half, boost, carry, ground: g, expected });
    made++;
  }
}

// Ca biên cố định: đứng yên, không di chuyển; đích đúng mép; cửa sổ 0 ms.
const fixed: MoveCase[] = [
  { id: "fixed-stay", group: "fixed", from: { x: 10, y: 0, z: 10 }, to: { x: 10, y: 0, z: 10 }, elapsedMs: 0, half: HALF, boost: 1, carry: 0, ground: GROUNDS[0]!, expected: true },
  { id: "fixed-edge-x", group: "fixed", from: { x: HALF - 1, y: 0, z: 0 }, to: { x: HALF, y: 0, z: 0 }, elapsedMs: 1000, half: HALF, boost: 1, carry: 0, ground: GROUNDS[0]!, expected: true },
  { id: "fixed-over-x", group: "fixed", from: { x: HALF - 1, y: 0, z: 0 }, to: { x: HALF + 0.001, y: 0, z: 0 }, elapsedMs: 1000, half: HALF, boost: 1, carry: 0, ground: GROUNDS[0]!, expected: false },
];
for (const c of fixed) {
  const msg = { x: c.to.x, y: c.to.y, z: c.to.z, rotY: 0, moving: true, sitting: false } as MoveMessage;
  c.expected = isPlausibleMove(c.from, msg, c.elapsedMs, groundOf(c.ground), c.half, c.boost, c.carry);
}
moves.push(...fixed);

// sanitizeGait: mọi giá trị 0..15 với có/không nằm sấp.
const gaits: { gait: number; prone: boolean; expected: number }[] = [];
for (let gait = 0; gait < 16; gait++)
  for (const prone of [false, true]) gaits.push({ gait, prone, expected: sanitizeGait(gait, prone) });

const payload = {
  source: "scripts/unity/vectors/movement.ts",
  constants,
  isPlausible: moves,
  sanitizeGait: gaits,
};
fs.mkdirSync(path.dirname(outPath), { recursive: true });
fs.writeFileSync(outPath, JSON.stringify(payload, null, 2) + "\n", "utf8");
console.log(`movement vectors: ${moves.length} isPlausible, ${gaits.length} sanitizeGait, ${Object.keys(constants).length} constants -> ${outPath}`);
