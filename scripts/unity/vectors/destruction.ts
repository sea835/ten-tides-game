// Sinh vector đối chiếu cho Core/Destruction (C#): apps/unity/CoreTests~/Vectors/destruction.json. Chạy tay:
// `npx tsx scripts/unity/vectors/destruction.ts` (không nằm trong package.json).
//
// Bản đồ: chiến trường Frontier (seed 1), đủ mọi khối và cây (JSON nhỏ gọn, mảng theo thứ tự khối). Math.random được thay
// bằng dãy ghi lại (tape): server chỉ lấy số ngẫu nhiên qua tape, C# đọc lại đúng thứ tự và kiểm số lượt dùng.
// Phần nằm trong class máy chủ (apps/server/src/battle/destruction.ts, airdrops.ts, streaks.ts) được nạp bằng cách bỏ
// import, bỏ export, biên dịch bằng esbuild rồi chạy với các phụ thuộc giả (không cần @tentides/*). Phần thuần
// (battle.ts, airdrop.ts, streaks.ts, battleItems.ts, killStreak.ts) import thẳng. Debris.tsx không import được (three,
// react), nên công thức spawnDebris và shader debrisPosition được chép nguyên văn (ghi dòng TS) và bỏ phần vệt bụi (visual).
import { readFileSync, writeFileSync, mkdirSync } from "node:fs";
import { createRequire } from "node:module";
import { dirname, join, resolve } from "node:path";
import { fileURLToPath } from "node:url";
import * as BATTLE from "../../../packages/content/src/battle.ts";
import * as AIRDROP from "../../../packages/content/src/airdrop.ts";
import * as STREAKS from "../../../packages/content/src/streaks.ts";
import * as ITEMS from "../../../packages/content/src/battleItems.ts";
import * as VEH from "../../../packages/content/src/vehicles.ts";
import { warMapById } from "../../../packages/content/src/warMaps.ts";
import * as KS from "../../../apps/client/src/game/battle/killStreak.ts";
import { rejection, REJECTS } from "../../../apps/server/src/battle/rejects.ts";

const REPO_ROOT = resolve(dirname(fileURLToPath(import.meta.url)), "../../..");
const OUT = join(REPO_ROOT, "apps/unity/CoreTests~/Vectors/destruction.json");
const SRV = (f: string) => join(REPO_ROOT, "apps/server/src/battle", f);
const esbuild = createRequire(join(REPO_ROOT, "node_modules/tsx/package.json"))("esbuild") as typeof import("esbuild");

// ---------------------------------------------------------------- PRNG: bộ sinh của script (G) và tape cho server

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
const G = rng(20261208);
const gnum = (lo: number, hi: number) => lo + G() * (hi - lo);
const gint = (lo: number, hi: number) => Math.floor(gnum(lo, hi + 1));
const gpick = <T,>(xs: readonly T[]): T => xs[Math.floor(G() * xs.length)]!;

let TAPE_R = rng(77031);
let tape: number[] = [];
/** Số ngẫu nhiên cho server: ghi vào tape để C# dùng lại đúng dãy. */
const rec = (): number => {
  const v = TAPE_R();
  tape.push(v);
  return v;
};
const takeTape = (): number[] => {
  const t = tape;
  tape = [];
  return t;
};

// ---------------------------------------------------------------- nạp class máy chủ

class ArrayWithClear extends Array {
  clear() {
    this.length = 0;
  }
}

const MODS: Record<string, Record<string, unknown>> = {
  "@tentides/content": { ...BATTLE, ...AIRDROP, ...STREAKS, ...ITEMS, ...VEH },
  "@tentides/protocol": {
    Messages: { collapse: "collapse", fx: "fx", points: "points", rejected: "rejected", streakFx: "streakFx", shot: "shot", airdrops: "airdrops" },
    ProjectileState: class {},
    TrapState: class {},
    AirdropState: class {
      x = 0;
      y = 0;
      z = 0;
      ground = 0;
      fallLeft = 0;
      landed = false;
      smoke = 0;
    },
  },
  "./kit.ts": { GUN_SLOTS: ["primary1", "primary2", "pistol"], addAmmo: () => {}, giveWeapon: () => [], setMag: () => {} },
  "./rejects.ts": { rejection, REJECTS },
};

/** Nạp một file server: bỏ import (ghi tên đã lấy), bỏ export, biên dịch, trả về các hàm/class được chỉ định. */
function loadServer(file: string, exportsWanted: string[]): Record<string, any> {
  const deps: Record<string, unknown> = {};
  let src = readFileSync(file, "utf8");
  src = src.replace(/^import[\s\S]*?from\s+"([^"]+)";\n/gm, (whole: string, mod: string) => {
    const m = /\{([\s\S]*?)\}/.exec(whole);
    const names = m ? m[1]!.split(",").map((s) => s.trim()).filter(Boolean) : [];
    const lib = MODS[mod] ?? {};
    for (const n0 of names) {
      const n = n0.replace(/^type\s+/, "");
      deps[n] = (lib as Record<string, unknown>)[n];
    }
    return "";
  });
  src = src.replace(/^export /gm, "");
  const code = esbuild.transformSync(src, { loader: "ts" }).code;
  const keys = Object.keys(deps);
  const fn = new Function(...keys, `${code}\nreturn { ${exportsWanted.join(", ")} };`);
  return fn(...keys.map((k) => deps[k]));
}

const SD = loadServer(SRV("destruction.ts"), ["Destruction", "distToBox", "COLLAPSE_RATIO", "COLLAPSE_DAMAGE", "BROKEN"]);
const SA = loadServer(SRV("airdrops.ts"), ["Airdrops"]);
const SS = loadServer(SRV("streaks.ts"), ["Streaks"]);

// ---------------------------------------------------------------- mã hoá JSON

const enc = (x: number) => (Number.isNaN(x) ? "NaN" : x === Infinity ? "Inf" : x === -Infinity ? "-Inf" : x);
const plain = (o: unknown): unknown => JSON.parse(JSON.stringify(o, (_k, v) => (typeof v === "number" && !Number.isFinite(v) ? String(v) : v)));

// ---------------------------------------------------------------- bản đồ thật: Frontier, seed 1

const war = warMapById("frontier", 1);
const boxes = war.index.boxes;
const bx = boxes.map((b) => [b.x, b.y, b.z, b.w, b.h, b.d, b.rot, b.pitch, b.mat, b.solid, b.building ?? -1, b.part ?? "", b.deck ? 1 : 0]);
const trees = war.world.trees.map((t) => ({ id: t.id, kind: t.kind, x: t.x, z: t.z, height: t.height, lean: t.lean }));
const MAP_JSON = { id: "frontier", seed: 1, half: war.half ?? 240, boxes: bx, trees };

/** Bản đồ mới cho một phòng: có mặt nạ vỡ và cây đổ riêng (TS: withDestruction). */
const freshMap = () => BATTLE.withDestruction(war);

/** Phòng giả cho Destruction: state (players, groundItems, broken, stumps), nhật ký mọi việc đã xảy ra. */
function destructionHost(map: any) {
  const log: any[] = [];
  const state = { players: new Map<string, any>(), groundItems: new Map<string, any>(), broken: new Map<string, number>(), stumps: new ArrayWithClear() };
  const host = {
    state,
    map,
    broadcast(type: string, msg: unknown) {
      log.push({ t: type, m: plain(msg) });
    },
    crush(id: string, amount: number, by: string) {
      log.push({ t: "crush", id, amount, by });
    },
    dynamic(i: number, left: number) {
      log.push({ t: "dynamic", i, left: enc(left) });
    },
  };
  return { host, state, log };
}

/** Trạng thái phòng sau một chuỗi việc: mức vỡ, khối chết, cây chết, gốc cây. */
function snapshotState(d: any, map: any, state: any) {
  const n = map.index.boxes.length;
  const dead: number[] = [];
  for (let i = 0; i < n; i++) if (map.index.dead?.[i]) dead.push(i);
  const hpChanged: [number, number][] = [];
  for (let i = 0; i < n; i++) if ((d.hp[i] ?? 0) !== (d.full[i] ?? 0)) hpChanged.push([i, d.hp[i]]);
  const treeDead: number[] = [];
  map.treeDead?.forEach((v: number, i: number) => v && treeDead.push(i));
  const broken: Record<string, number> = {};
  for (const [k, v] of state.broken) broken[k] = v;
  return { broken, dead, hpChanged, treeDead, stumps: [...state.stumps] };
}

// ---------------------------------------------------------------- 1. độ bền khối, khoảng cách, cây

const durability: any[] = [];
{
  const solid = boxes.map((b, i) => i).filter((i) => BATTLE.boxDurability(boxes[i]!) > 0);
  for (let k = 0; k < 30; k++) {
    const i = solid[Math.floor((k * solid.length) / 30)]!;
    durability.push({ i, mat: boxes[i]!.mat, hp: BATTLE.boxDurability(boxes[i]!) });
  }
  // Khối không phá được (móng, mái, kim loại): 0.
  for (const i of [0, 1, 2, 3, 4]) durability.push({ i, mat: boxes[i]!.mat, hp: BATTLE.boxDurability(boxes[i]!) });
}

const distCases: any[] = [];
{
  const index = freshMap().index;
  for (let k = 0; k < 30; k++) {
    const i = gint(0, boxes.length - 1);
    const b = boxes[i]!;
    const r = Math.hypot(b.w, b.h, b.d) / 2 + 3;
    const x = b.x + gnum(-r, r);
    const y = b.y + gnum(-r, r);
    const z = b.z + gnum(-r, r);
    distCases.push({ i, x, y, z, d: SD.distToBox(index.boxes[i], index.axes, i, x, y, z) });
  }
}

const treeCases: any[] = [];
{
  for (let k = 0; k < 15; k++) {
    const i = Math.floor((k * trees.length) / 15);
    const t = war.world.trees[i]!;
    treeCases.push({ i, kind: t.kind, lean: t.lean, hp: BATTLE.treeDurability(t) });
  }
}

// ---------------------------------------------------------------- 2. dãy đạn đến khi nhà sập

/** Các khối tường (solid, phá được) của một toà nhà. */
const wallsOf = (bid: number) =>
  boxes.map((b, i) => i).filter((i) => boxes[i]!.building === bid && boxes[i]!.part === "wall" && BATTLE.boxDurability(boxes[i]!) > 0);
const buildingIds = [...new Set(boxes.map((b) => b.building).filter((x): x is number => x !== undefined))];
const richBuildings = buildingIds.filter((bid) => wallsOf(bid).length >= 6);

const hitCases: any[] = [];
for (let c = 0; c < 35; c++) {
  const bid = richBuildings[c % richBuildings.length]!;
  const walls = wallsOf(bid);
  const map = freshMap();
  const { host, state, log } = destructionHost(map);
  const d = new SD.Destruction(host);
  d.reset();
  const people = c % 5 === 0 ? [{ id: "p" + c, x: boxes[walls[0]!]!.x, y: boxes[walls[0]!]!.y, z: boxes[walls[0]!]!.z, alive: true, vehicle: undefined }] : [];
  state.players = new Map(people.map((p) => [p.id, p]));
  const steps: any[] = [];
  let collapseStep = -1;
  const steps_n = 150;
  for (let s = 0; s < steps_n; s++) {
    const i = gpick(walls);
    const amount = gint(15, 80);
    const before = log.length;
    d.hitBox(i, amount, "shooter");
    const ev = log.slice(before);
    if (ev.some((e) => e.t === "collapse") && collapseStep < 0) collapseStep = s;
    steps.push([i, amount, d.hp[i], map.index.dead[i] ? 1 : 0, ev.length]);
    if (collapseStep >= 0) break;
  }
  hitCases.push({
    building: bid,
    people: people.map((p) => ({ id: p.id, x: p.x, y: p.y, z: p.z })),
    steps,
    collapseStep,
    events: log.filter((e) => e.t !== "dynamic"),
    final: snapshotState(d, map, state),
  });
}

// ---------------------------------------------------------------- 3. nổ: khối và cây (nhiều phát)

const blastCases: any[] = [];
for (let c = 0; c < 25; c++) {
  const bid = richBuildings[c % richBuildings.length]!;
  const walls = wallsOf(bid);
  const map = freshMap();
  const { host, state, log } = destructionHost(map);
  const d = new SD.Destruction(host);
  d.reset();
  const near = boxes[gpick(walls)]!;
  const shots: any[] = [];
  const shotN = gint(1, 3);
  for (let s = 0; s < shotN; s++) {
    const radius = gpick([1.5, 3, 5, 7, 12]);
    const power = gpick([20, 50, 150]);
    shots.push({ x: near.x + gnum(-2, 2), y: near.y + gnum(-1, 1), z: near.z + gnum(-2, 2), radius, power });
  }
  // Cây gần điểm nổ đầu: gãy đổ theo hướng ra từ điểm nổ.
  const tb = war.world.trees.findIndex((t) => Math.hypot(t.x - shots[0].x, t.z - shots[0].z) < 25);
  if (c % 4 === 0 && tb >= 0) {
    const t = war.world.trees[tb]!;
    shots[0] = { x: t.x + 1, y: 1, z: t.z, radius: 7, power: 150 };
  }
  const events: any[] = [];
  for (const sh of shots) {
    const before = log.length;
    d.blast(sh.x, sh.y, sh.z, sh.radius, sh.power, "shooter");
    events.push(...log.slice(before));
  }
  blastCases.push({ shots, events, final: snapshotState(d, map, state) });
}

// ---------------------------------------------------------------- 4. công sự dựng giữa trận (chỗ trống dynamic)

const dynCases: any[] = [];
for (let c = 0; c < 8; c++) {
  const base = freshMap();
  const map = BATTLE.withDynamicSlots(base, 4);
  const from = map.index.dynamicFrom!;
  const { host, state, log } = destructionHost(map);
  const d = new SD.Destruction(host);
  d.reset();
  const slot = from + (c % 4);
  const box = { x: gnum(-150, 150), y: 2, z: gnum(-150, 150), w: 1.2, h: 0.8, d: 0.5, rot: gnum(0, 3), pitch: 0, mat: "sandbag", solid: true };
  BATTLE.setDynamicBox(map.index, slot, box);
  const dur = BATTLE.boxDurability(box);
  // Host báo độ bền khi dựng (TS: setDurability sau setDynamicBox).
  d.setDurability(slot, dur);
  const steps: any[] = [];
  for (let s = 0; s < 12; s++) {
    const amount = gint(40, 110);
    const before = log.length;
    d.hitBox(slot, amount, "p");
    steps.push({ amount, hp: d.hp[slot], dead: map.index.dead[slot] ? 1 : 0, ev: log.slice(before).map((e) => plain(e)) });
    if (map.index.dead[slot]) break;
  }
  // Dỡ công sự: chỗ trống lại, không còn trong lưới.
  BATTLE.setDynamicBox(map.index, slot, null);
  void state;
  dynCases.push({ from, slot, box, dur, steps, afterRemove: { dead: map.index.dead[slot] ? 1 : 0, inside: BATTLE.insideBox(map.index, box.x, box.y, box.z, 0) ? 1 : 0 } });
}

// ---------------------------------------------------------------- 5. đất đá văng (Debris.tsx, chép nguyên văn)

/** spawnDebris (Debris.tsx 55–115) bỏ vệt bụi; floorAt chỉ có địa hình (không có dò vật lý). */
function spawnDebrisJs(x: number, y: number, z: number, big: boolean, quality: "high" | "medium" | "low") {
  const G9 = 9.8;
  const PER_BLAST = { high: 22, medium: 15, low: 8 } as const;
  const floorAt = (fx: number, fz: number, _top: number) => war.world.heightAt(fx, fz);
  const out: any[] = [];
  const n = Math.round(PER_BLAST[quality] * (big ? 1.4 : 1));
  for (let k = 0; k < n; k++) {
    const a = rec() * Math.PI * 2;
    const outV = (3 + rec() * 7) * (big ? 1.3 : 1);
    const x0 = x + Math.cos(a) * 0.5;
    const y0 = y + 0.3;
    const z0 = z + Math.sin(a) * 0.5;
    const vx = Math.cos(a) * outV;
    const vy = (6 + rec() * 9) * (big ? 1.25 : 1);
    const vz = Math.sin(a) * outV;
    const size = (0.07 + rec() * rec() * 0.22) * (big ? 1.2 : 1);
    const life = 3 + rec() * 1.5;
    const hit = (ground: number) => {
      const c = y0 - (ground + size * 0.5);
      return (vy + Math.sqrt(vy * vy + 2 * G9 * Math.max(0, c))) / G9;
    };
    let tHit = hit(floorAt(x0, z0, y0));
    const ground = floorAt(x0 + vx * tHit, z0 + vz * tHit, y0 + 0.4);
    tHit = hit(ground);
    const vHit = G9 * tHit - vy;
    const bounce = vHit > 1.5 ? vHit * 0.28 : 0;
    const spin = 4 + rec() * 10;
    const shade = rec();
    const r1 = rec() * 6;
    const r2 = rec() * 6;
    out.push({ start: [x0, y0, z0], vel: [vx, vy, vz, life], land: [tHit, ground + size * 0.5, bounce, spin], shape: [size, shade, r1, r2] });
  }
  return out;
}

/** debrisPosition (Debris.tsx 141–151, TSL) chép thành JS: vị trí đỉnh tâm khối khi đã sống `age` giây. */
function debrisPosJs(c: any, age: number): [number, number, number] {
  const [x0, y0, z0] = c.start;
  const [vx, vy, vz, life] = c.vel;
  const [tHit, ground, bounce] = c.land;
  const size = c.shape[0];
  const flyP = [x0 + vx * age, y0 + vy * age - age * age * 4.9, z0 + vz * age];
  const landX = x0 + vx * tHit;
  const landZ = z0 + vz * tHit;
  const tb = (bounce * 2) / 9.8;
  const s = age - tHit;
  const u = s - tb;
  const bX = landX + vx * 0.55 * s;
  const bY = ground + bounce * s - s * s * 4.9;
  const bZ = landZ + vz * 0.55 * s;
  const sX = landX + vx * 0.55 * tb + ((vx * 0.3) * (1 - Math.exp(u * -6))) / 6;
  const sZ = landZ + vz * 0.55 * tb + ((vz * 0.3) * (1 - Math.exp(u * -6))) / 6;
  const inB = s < tb;
  const gP: [number, number, number] = [inB ? bX : sX, inB ? bY : ground, inB ? bZ : sZ];
  const p = age < tHit ? flyP : gP;
  const sink = Math.max(0, age - (life - 0.8)) / 0.8;
  return [p[0], p[1] - sink * size, p[2]];
}

const debrisCases: any[] = [];
for (let c = 0; c < 15; c++) {
  const x = gnum(-200, 200);
  const z = gnum(-200, 200);
  const y = war.world.heightAt(x, z);
  const big = c % 3 === 0;
  const quality = gpick(["high", "medium", "low"] as const);
  const chunks = spawnDebrisJs(x, y, z, big, quality);
  const t = takeTape();
  const pos = chunks.map((ch) => {
    const tH = ch.land[0];
    const ages = [0, 0.2, tH - 0.01, tH + 0.05, tH + 0.3, ch.vel[3] - 0.5, ch.vel[3] - 0.1].map((a) => Math.max(0, a));
    return ages.map((a) => [a, ...debrisPosJs(ch, a)]);
  });
  debrisCases.push({ x, y, z, big, quality, tape: t, chunks, pos });
}

// ---------------------------------------------------------------- 6. thùng thính: chỗ, đồ, độ cao, sim của phòng

const CTX_MAP = war;

const clearCases: any[] = [];
for (let c = 0; c < 30; c++) {
  const x = gnum(-320, 320);
  const z = gnum(-320, 320);
  clearCases.push({ x, z, ok: AIRDROP.airdropClear(CTX_MAP as any, x, z) ? 1 : 0, h: war.world.heightAt(x, z) });
}

const spotCases: any[] = [];
for (let c = 0; c < 15; c++) {
  const zone = { x: gnum(-200, 200), z: gnum(-200, 200), r: gpick([20, 40, 80, 150]) };
  const res = AIRDROP.airdropSpot(CTX_MAP as any, zone, rec);
  spotCases.push({ zone, res, tape: takeTape() });
}

const lootAmmo = { awm: ITEMS.WEAPON.get("awm")!.ammo, m249: ITEMS.WEAPON.get("m249")!.ammo };
const lootCases: any[] = [];
for (let c = 0; c < 15; c++) {
  const items = AIRDROP.airdropLoot(rec);
  lootCases.push({ items, tape: takeTape() });
}

const altCases = [0, 0.1, 0.25, 0.5, 0.6, 0.75, 0.9, 0.99, 1, 1.2, -0.3, 0.33].map((k) => ({ k, alt: AIRDROP.airdropAltitude(k) }));

const SIM_MODES = ["war", "squad", "naval", "island"] as const;
const simCases: any[] = [];
for (let c = 0; c < 8; c++) {
  const battleMode = SIM_MODES[c % SIM_MODES.length];
  const state: any = {
    phase: "battle",
    battleMode,
    zone: { x: 0, z: 0, r: 200, nx: c % 2 ? 40 : 0, nz: c % 2 ? -30 : 0, nr: c % 3 === 0 ? 0 : 120 },
    airdrops: new Map(),
  };
  const placed: any[] = [];
  const host = {
    state,
    map: war,
    random: rec,
    putItem(id: string, x: number, y: number, z: number) {
      placed.push({ id, x, y, z });
    },
  };
  const A = new SA.Airdrops(host);
  const drops: any[] = [];
  const lands: any[] = [];
  const dt = 0.5;
  let landedSeen = 0;
  for (let k = 0; k < 800; k++) {
    const before = A.count;
    A.tick(dt);
    if (A.count > before) drops.push({ k, x: [...state.airdrops.values()].at(-1).x, z: [...state.airdrops.values()].at(-1).z });
    let nl = 0;
    for (const a of state.airdrops.values()) if (a.landed) nl++;
    if (nl > landedSeen) {
      lands.push({ k, placed: placed.map((p) => ({ ...p })) });
      landedSeen = nl;
    }
  }
  // Thùng chi viện (điểm chiến thuật) thả thẳng: đồ định sẵn.
  const special = A.dropAt(10, 3, -12, ["jugg"]);
  for (let k = 0; k < 140; k++) A.tick(dt);
  const crates = [...state.airdrops.entries()].map(([id, a]: [string, any]) => ({ id, x: a.x, z: a.z, ground: a.ground, y: a.y, fallLeft: a.fallLeft, landed: a.landed, smoke: a.smoke }));
  simCases.push({ battleMode, zone: state.zone, drops, lands, placedCount: placed.length, specialOk: special != null, crates, tape: takeTape() });
}

// ---------------------------------------------------------------- 7. chi viện: điểm, gọi, pháo, UAV

/** Phòng giả cho class Streaks / Airdrops (server): state đầy đủ, nhật ký fx, nổ, tin nhắn. */
function streakRoom(battleMode: string, phase = "battle") {
  const log: any[] = [];
  const map = freshMap();
  const state: any = {
    players: new Map<string, any>(),
    traps: new Map<string, any>(),
    projectiles: new Map<string, any>(),
    vehicles: new Map<string, any>(),
    airdrops: new Map<string, any>(),
    battleMode,
    phase,
    zone: { x: 0, z: 0, r: 200, nx: 0, nz: 0, nr: 0 },
  };
  const room: any = {
    state,
    map,
    clientOf: (id: string) => ({ send: (type: string, msg: unknown) => log.push({ t: "send", to: id, type, m: plain(msg) }) }),
    broadcast: (type: string, msg: unknown) => log.push({ t: "bcast", type, m: plain(msg) }),
    explode: (x: number, y: number, z: number, kind: string, owner: string, radius: number, damage: number, weapon: string) =>
      log.push({ t: "explode", x, y, z, kind, owner, radius, damage, weapon }),
    crush: () => {},
    damage: () => 0,
    vehicles: { damage: () => {}, blast: () => {} },
  };
  const airHost = { state, map, random: rec, putItem: (id: string, x: number, y: number, z: number) => log.push({ t: "item", id, x, y, z }) };
  room.airdrops = new SA.Airdrops(airHost);
  return { room, state, log, map };
}

function addPlayer(state: any, id: string, o: Partial<{ x: number; z: number; tp: number; team: string; alive: boolean; bot: boolean }> = {}) {
  const p = { id, name: "N" + id, x: o.x ?? 0, y: 0, z: o.z ?? 0, rotY: 0, alive: o.alive ?? true, bot: o.bot ?? false, team: o.team ?? "", vehicle: "", crouching: false, prone: false, lean: 0, gear: { tp: o.tp ?? 0, jugg: false }, kit: { active: "primary1", primary1: "m4", primary2: "", pistol: "" } };
  state.players.set(id, p);
  return p;
}

const earnCases: any[] = [];
for (let c = 0; c < 15; c++) {
  const { room, state, log } = streakRoom(gpick(["war", "squad"] as const));
  const p = addPlayer(state, "a", { tp: gint(0, 4500), team: "red" });
  const start = p.gear.tp;
  const S = new SS.Streaks(room);
  S.now = () => 0;
  S.random = rec;
  const steps: any[] = [];
  const kinds = ["kill", "headshot", "capture", "resupply", "repair", "revive", "vehicle"] as const;
  for (let s = 0; s < 6; s++) {
    const kind = gpick(kinds);
    const times = gint(0, 3);
    const before = log.length;
    const amount = S.earn("a", kind, times);
    steps.push({ kind, times, amount, tp: p.gear.tp, sent: log.slice(before).length });
  }
  earnCases.push({ start, steps });
}

const gateCases: any[] = [];
for (let c = 0; c < 35; c++) {
  const mode = gpick(["war", "squad", "island"] as const);
  const { room, state, log, map } = streakRoom(mode);
  const tp0 = gint(0, 3000);
  const p = addPlayer(state, "a", { x: gnum(-150, 150), z: gnum(-150, 150), tp: tp0, team: gpick(["", "red", "blue"]) });
  if (c % 7 === 0) p.alive = false;
  // Có người khác đang gọi UAV cùng phe để thử đúng luật một UAV mỗi phe.
  const S = new SS.Streaks(room);
  let nowMs = gint(0, 60000);
  S.now = () => nowMs;
  S.random = rec;
  let preReady: any = null;
  let preUav: string | null = null;
  if (c % 5 === 1) {
    const key = `a|${gpick(["uav", "artillery", "airdrop"])}`;
    preReady = { key, value: nowMs + 10000 };
    (S as any).ready.set(key, nowMs + 10000);
  }
  if (c % 6 === 2) {
    addPlayer(state, "z", { team: "red" });
    S.uav("z", "red"); // phe đỏ đã có UAV
    preUav = "red";
  }
  const kind = gpick(["uav", "artillery", "airdrop"] as const);
  const sx = gpick([gnum(-10, 10), gnum(-150, 150), gnum(-400, 400), undefined]);
  const sz = gpick([gnum(-10, 10), gnum(-150, 150), gnum(-400, 400), undefined]);
  const x = c % 9 === 0 ? undefined : sx;
  const z = c % 9 === 0 ? undefined : sz;
  const pick = gpick(["jugg", "tow", undefined] as const);
  const before = log.length;
  const callNow = nowMs;
  const ok = S.call("a", { kind, x, z, pick } as any);
  nowMs += gint(0, 2) * 1000;
  gateCases.push({
    mode,
    tp0,
    preReady,
    preUav,
    alive: p.alive,
    team: p.team,
    player: [p.x, p.z],
    kind,
    x: x ?? null,
    z: z ?? null,
    pick: pick ?? null,
    now: callNow,
    ok: ok ? 1 : 0,
    tpAfter: p.gear.tp,
    rejects: log.slice(before).filter((e) => e.t === "send" && e.type === "rejected").map((e) => e.m.reason),
    announced: log.slice(before).filter((e) => e.t === "bcast" && e.type === "streakFx").map((e) => e.m),
    traps: [...state.traps.entries()].map(([k, t]: [string, any]) => ({ k, defId: t.defId, team: t.team, hp: t.hp, x: t.x ?? 0, y: t.y ?? 0, z: t.z ?? 0 })),
    tape: takeTape(),
  });
}

const artyCases: any[] = [];
for (let c = 0; c < 12; c++) {
  const { room, state, log } = streakRoom("war");
  const p = addPlayer(state, "a", { x: 0, z: 0, tp: 5000, team: "red" });
  const S = new SS.Streaks(room);
  let nowMs = 0;
  S.now = () => nowMs;
  S.random = rec;
  const tx = gnum(-120, 120);
  const tz = gnum(40, 140);
  const ok = S.call("a", { kind: "artillery", x: tx, z: tz } as any);
  const callTape = takeTape();
  const fx: any[] = [];
  const hpLog: any[] = [];
  for (let k = 0; k < 120; k++) {
    const before = log.length;
    S.tick(0.1);
    for (const e of log.slice(before)) if (e.t === "explode" || (e.t === "bcast" && e.type === "streakFx")) fx.push({ k, ...e });
    if (k % 10 === 9) hpLog.push({ k, traps: [...state.traps.values()].map((t: any) => t.hp) });
  }
  artyCases.push({ target: [tx, tz], ok: ok ? 1 : 0, tpAfter: p.gear.tp, callTape, fx, hpLog, trapsLeft: state.traps.size, tape: takeTape() });
}

const uavCases: any[] = [];
for (let c = 0; c < 8; c++) {
  const { room, state, log } = streakRoom("war");
  addPlayer(state, "a", { tp: 3000, team: "red" });
  addPlayer(state, "b", { tp: 3000, team: c % 2 ? "red" : "blue" });
  const S = new SS.Streaks(room);
  let nowMs = 0;
  S.now = () => nowMs;
  S.random = rec;
  const r1 = S.call("a", { kind: "uav" } as any);
  nowMs = 100;
  const r2 = S.call("b", { kind: "uav" } as any);
  const hp: any[] = [];
  for (let k = 0; k < 230; k++) {
    S.tick(0.1);
    if (k % 25 === 24) hp.push([...state.traps.values()].map((t: any) => t.hp));
  }
  uavCases.push({ first: r1 ? 1 : 0, second: r2 ? 1 : 0, rejects: log.filter((e) => e.t === "send" && e.type === "rejected").map((e) => e.m.reason), hp, left: state.traps.size });
}

const soakCases = [
  [true, 90],
  [false, 90],
  [true, 0],
  [true, 1],
].map(([jugg, amount]) => {
  const S0 = new SS.Streaks(streakRoom("war").room);
  return { jugg, amount, out: S0.soak({ gear: { jugg } }, amount) };
});

const killCases: any[] = [];
for (let c = 0; c < 15; c++) {
  let st = KS.newStreak();
  const steps: any[] = [];
  let at = 0;
  for (let s = 0; s < 14; s++) {
    at += gint(0, 5) * 1000;
    const n = gpick([1, 1, 1, 2, 3]);
    const res = KS.registerKill(st, at, n);
    st = res.state;
    steps.push({ at, n, state: { last: st.last, chain: st.chain, life: st.life }, callout: res.callout ? { ...res.callout } : null });
    if (s === 9 && c % 2) {
      st = KS.resetLife(st);
      steps.push({ reset: true, state: { last: st.last, chain: st.chain, life: st.life } });
    }
  }
  killCases.push(steps);
}
const chainTable = Array.from({ length: 12 }, (_, i) => ({ n: i + 1, callout: KS.chainCallout(i + 1) }));
const lifeTable = Array.from({ length: 25 }, (_, i) => ({ n: i + 1, callout: KS.lifeCallout(i + 1) }));

// ---------------------------------------------------------------- ghi file

const out = {
  format: "tentides-core-vectors",
  version: 1,
  source: "scripts/unity/vectors/destruction.ts",
  map: MAP_JSON,
  durability,
  distToBox: distCases,
  treeDurability: treeCases,
  hitToCollapse: hitCases,
  blast: blastCases,
  dynamicSlots: dynCases,
  debris: debrisCases,
  airdropClear: clearCases,
  airdropSpot: spotCases,
  airdropLoot: { ammo: lootAmmo, cases: lootCases },
  constants: {
    AIRDROP: AIRDROP.AIRDROP,
    STREAKS: STREAKS.STREAKS,
    TACTICAL_POINTS: STREAKS.TACTICAL_POINTS,
    MAX_POINTS: STREAKS.MAX_POINTS,
    ARTILLERY: STREAKS.ARTILLERY,
    SPECIAL_DROP: STREAKS.SPECIAL_DROP,
    SPECIAL_LOOT: STREAKS.SPECIAL_LOOT,
    JUGGERNAUT: STREAKS.JUGGERNAUT,
    UAV: STREAKS.UAV,
    CHAIN_WINDOW: KS.CHAIN_WINDOW,
  },
  airdropAltitude: altCases,
  airdropSim: simCases,
  earn: earnCases,
  streakGate: gateCases,
  artillery: artyCases,
  uav: uavCases,
  juggSoak: soakCases,
  killStreak: killCases,
  chainCallout: chainTable,
  lifeCallout: lifeTable,
};
const text = JSON.stringify(plain(out));
mkdirSync(dirname(OUT), { recursive: true });
writeFileSync(OUT, text + "\n");
const count = durability.length + distCases.length + treeCases.length + hitCases.length + blastCases.length + dynCases.length + debrisCases.length + clearCases.length + spotCases.length + lootCases.length + altCases.length + simCases.length + earnCases.length + gateCases.length + artyCases.length + uavCases.length + soakCases.length + killCases.length;
console.log(`wrote ${OUT}: ${count} cases, ${text.length} bytes`);
