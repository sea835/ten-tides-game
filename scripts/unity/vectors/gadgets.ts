// Sinh vector đối chiếu cho Core/Gadgets (C#): lớp lính, khí tài, snap.ts, ném lựu đạn/bom khói/bom choáng, mìn, dao,
// M203, bờ bao cát. Ghi apps/unity/CoreTests~/Vectors/gadgets.json (sai số 1e-9 bên C#).
// Chạy tay: npx tsx scripts/unity/vectors/gadgets.ts (không nằm trong package.json).
//
// Cách làm: phần thuần (classes.ts, snap.ts, battleItems.ts, battle.ts) import thẳng. Phần nằm trong closure React hay
// class server (Shooter.tsx, gadgets.ts client, BattleRoom.ts, server gadgets.ts) được cắt đúng đoạn dòng cần theo neo
// chuỗi duy nhất (in lỗi nếu không thấy), bỏ kiểu bằng esbuild rồi chạy với đầu vào cố định. Phần không cắt được (dao
// phía server, tiếp tế, sửa xe, ống nhòm, khí tài đếm lượt) kiểm tay trong CoreTests~/GadgetsTests.cs.
import { readFileSync, writeFileSync, mkdirSync } from "node:fs";
import { createRequire } from "node:module";
import { dirname, join, resolve } from "node:path";
import { fileURLToPath } from "node:url";
import { CLASSES, GADGETS, GADGET_ID_LIST, SOLDIER_CLASS_IDS, ADRENALINE, M203, SPOT, AMMO_BOX, SANDBAG, REPAIR, AT_MINE, classOfRole, classSight, gadgetIn, launcherExtras } from "../../../packages/content/src/classes.ts";
import { SNAP_MAX_LEVEL, snapPiece, snapOffset, snapFromRecord, snapProblem, snapY, snapCell, snapBase, snapReach, snapDirRot, dirFromYaw, snapTerrain, type SnapPiece, type SnapTerrain, type SnapKind } from "../../../packages/content/src/snap.ts";
import { THROWABLES, FRAG, SMOKE, FLASH, MELEE, MINE, SMOKE_SIGHT, SMOKE_CLEAR, BULLET_GRAVITY } from "../../../packages/content/src/battleItems.ts";
import { buildIndex, insideBox, floorBelow, type BattleBox, type BattleMap } from "../../../packages/content/src/battle.ts";

const REPO_ROOT = resolve(dirname(fileURLToPath(import.meta.url)), "../../..");
const OUT = join(REPO_ROOT, "apps/unity/CoreTests~/Vectors/gadgets.json");
const CLIENT_DIR = join(REPO_ROOT, "apps/client/src/game/battle");
const SERVER_DIR = join(REPO_ROOT, "apps/server/src/battle");
const SHOOTER = readFileSync(join(CLIENT_DIR, "Shooter.tsx"), "utf8");
const CLIENT_GADGETS = readFileSync(join(CLIENT_DIR, "gadgets.ts"), "utf8");
const BATTLE_ROOM = readFileSync(join(SERVER_DIR, "BattleRoom.ts"), "utf8");
const SERVER_GADGETS = readFileSync(join(SERVER_DIR, "gadgets.ts"), "utf8");
// three chỉ có bản CJS trong node_modules của client: lấy đúng Vector3 mà Shooter dùng.
const { Vector3 } = createRequire(join(REPO_ROOT, "apps/client/package.json"))("three") as typeof import("three");

// ---- PRNG mulberry32, hạt giống cố định.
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
const R = rng(20260614);
const pick = <T,>(xs: readonly T[]): T => xs[Math.floor(R() * xs.length)]!;
const int = (lo: number, hi: number) => lo + Math.floor(R() * (hi - lo + 1));
const num = (lo: number, hi: number) => lo + R() * (hi - lo);
const r6 = (x: number) => Math.round(x * 1e6) / 1e6;
const unit3 = () => {
  const a = [num(-1, 1), num(-1, 1), num(-1, 1)];
  const l = Math.hypot(a[0]!, a[1]!, a[2]!) || 1;
  return { x: a[0]! / l, y: a[1]! / l, z: a[2]! / l };
};

// ---- Địa hình và hộp dùng chung: hàm cao đa thức (chỉ + − × ÷ nên C# khớp từng bit).
const heightAt = (x: number, z: number) => 0.5 + 0.04 * x - 0.03 * z + 0.002 * x * z + 0.0005 * x * x;
function randomBoxes(n: number) {
  return Array.from({ length: n }, () => ({
    x: num(-20, 20), y: num(0.5, 3), z: num(-20, 20), w: num(1, 4), h: num(1, 3), d: num(1, 4),
    rot: num(0, Math.PI), pitch: 0, mat: "concrete", solid: true, part: "wall",
  }));
}
const asBattleBox = (b: ReturnType<typeof randomBoxes>[number]): BattleBox => ({ ...b, mat: b.mat as BattleBox["mat"], part: b.part as BattleBox["part"] });
function mapOf(boxes: ReturnType<typeof randomBoxes>): BattleMap {
  const index = buildIndex(boxes.map(asBattleBox));
  return { world: { heightAt } as unknown as BattleMap["world"], index } as unknown as BattleMap;
}

// ---- Cắt đoạn mã từ TS gốc.
function between(src: string, startMarker: string, endMarker: string, what: string, inclusiveEnd = true): string {
  const i = src.indexOf(startMarker);
  if (i < 0 || src.indexOf(startMarker, i + 1) >= 0) throw new Error(`${what}: neo đầu không duy nhất "${startMarker.slice(0, 50)}"`);
  const j = src.indexOf(endMarker, i);
  if (j < 0) throw new Error(`${what}: không thấy neo cuối "${endMarker.slice(0, 50)}"`);
  return src.slice(i, inclusiveEnd ? j + endMarker.length : j);
}
function transpile(body: string): string {
  const esbuild = createRequire(join(REPO_ROOT, "node_modules/tsx/package.json"))("esbuild") as typeof import("esbuild");
  return esbuild.transformSync(body, { loader: "ts" }).code;
}
function fn(params: string[], body: string): (...args: unknown[]) => any {
  return new Function(...params, transpile(body)) as (...args: unknown[]) => any;
}

// Lớp Shooter.tsx: ném (vận tốc, điểm xuất phát) và chọn người bị đâm.
const THROW_SLICE = between(SHOOTER, "      const eye = new Vector3(localPosition.x", "addScaledVector(fwd, 0.5);\n", "ném", true) +
  between(SHOOTER, "      const v = fwd.clone().multiplyScalar(underhand", "new Vector3(0, underhand ? 2 : 3.5, 0));", "ném v", true);
const throwFn = fn(["Vector3", "localPosition", "underhand", "fwd"], `${THROW_SLICE}\nreturn { eye, v };`);
const MELEE_SLICE = between(SHOOTER, `    let target = "";\n    let best = MELEE.range;`, `      target = id;\n    }`, "dao client");
const meleeFn = fn(["bodies", "enemy", "myId", "room", "localPosition", "fx", "fz", "MELEE"], `let fn0 = 0;\n${MELEE_SLICE}\nreturn target;`);
// Lớp gadgets.ts (client): M203 (điểm nhắm, đầu nòng, ngóc nòng).
const M203_SLICE = between(CLIENT_GADGETS, "      const cx = camera.position.x;", "      dy = Math.tan(pitch);", "m203 client");
const m203Fn = fn(["camera", "_dir", "physicsProbe", "localPosition", "stance", "M203", "BULLET_GRAVITY"], `${M203_SLICE}\nreturn { o, d: [dx, dy, dz] };`);
// BattleRoom.ts: bước bay của quả ném (tickThrown) và đếm ngòi.
const STEP_SLICE = between(BATTLE_ROOM, "      g.fuse -= dt;", "      const ps = this.state.projectiles.get(g.id);", "tickThrown").replace("      const ps = this.state.projectiles.get(g.id);", "");
const stepFn = fn(["g", "dt", "index", "heightAt", "insideBox", "GRAVITY"], `${STEP_SLICE.replace(/this\.map\.index/g, "index").replace(/this\.map\.world\.heightAt\(/g, "heightAt(")}\nreturn g;`);
// BattleRoom.ts: điều kiện ném (khoảng cách tay), kẹp vận tốc 24 m/s.
const PLACE_LINE = between(BATTLE_ROOM, "    if (Math.hypot(o[0] - p.x, o[2] - p.z) > 3", "return;", "ném kiểm tra").replace(/return;$/, "return false;");
const placeFn = fn(["p", "o"], `${PLACE_LINE}\nreturn true;`);
const CLAMP_SLICE = between(BATTLE_ROOM, "    const speed = Math.hypot(...v);", "    const k = speed > 24 ? 24 / speed : 1;", "kẹp vận tốc");
const clampFn = fn(["v"], `${CLAMP_SLICE}\nreturn [v[0] * k, v[1] * k, v[2] * k];`);
// BattleRoom.ts: bom choáng, loá (đoạn từ cp đến seconds).
const FLASH_SLICE = between(BATTLE_ROOM, "      const cp = Math.cos(p.aimPitch);", "      const seconds = FLASH.seconds * near * facing;", "bom choáng");
const flashFn = fn(["p", "dir", "d", "FLASH"], `${FLASH_SLICE}\nreturn seconds;`);
// BattleRoom.ts: mineY (mặt sàn để cài mìn).
const MINEY_SLICE = between(BATTLE_ROOM, "  mineY(x: number, y: number, z: number): number | null {", "\n  }\n", "mineY").replace("this.map", "map");
const mineYFn = fn(["map", "x", "y", "z", "floorBelow"], `${MINEY_SLICE.replace("  mineY(x: number, y: number, z: number): number | null {", "")}`.replace(/\n  \}\n?$/, "\n"));
// server gadgets.ts: bờ bao cát (chỗ đặt, không kể slot và danh sách).
const SAND_SLICE = between(SERVER_GADGETS, "    const fx = Math.sin(p.rotY);", "    for (const v of this.room.state.vehicles.values()) if (Math.hypot(v.x - x, v.z - z) < 4.5) return false;", "bờ bao")
  .replaceAll("this.room.state", "room.state")
  .replace(/return false;/g, "return null;");
const sandbagFn = fn(["p", "map", "index", "room", "SANDBAG", "insideBox", "floorBelow", "BattleBox"], `${SAND_SLICE}\nreturn { x, z, ground, box };`);

// ---- Các mẫu ngẫu nhiên có hạt giống.
const tables = {
  gadgets: Object.fromEntries(GADGET_ID_LIST.map((id) => [id, { id, name: GADGETS[id].name, icon: GADGETS[id].icon, charges: GADGETS[id].charges, cooldown: GADGETS[id].cooldown, info: GADGETS[id].info }])),
  classes: SOLDIER_CLASS_IDS.map((id) => ({ id, name: CLASSES[id].name, icon: CLASSES[id].icon, info: CLASSES[id].info, role: CLASSES[id].role, guns: CLASSES[id].guns, sight: CLASSES[id].sight, sightFor: CLASSES[id].sightFor ?? null, outfit: CLASSES[id].outfit ?? null, extras: CLASSES[id].extras, gadgets: CLASSES[id].gadgets })),
  throwables: THROWABLES,
  consts: { ADRENALINE, M203, SPOT, AMMO_BOX, SANDBAG, REPAIR, AT_MINE, FRAG, SMOKE, FLASH, MELEE, MINE, SMOKE_SIGHT, SMOKE_CLEAR, BULLET_GRAVITY, SNAP_MAX_LEVEL },
};

const v: Record<string, unknown[]> = {};

// 1) Lớp lính và khí tài (classes.ts).
v.roles = ["rifle", "sniper", "support", "antitank", "tanker", "anything"].map((role) => ({ role, out: classOfRole(role) }));
v.classSight = [];
for (const cls of SOLDIER_CLASS_IDS) for (const gun of [...CLASSES[cls].guns, "unknown-gun"]) v.classSight.push({ cls, gun, out: classSight(CLASSES[cls], gun) });
v.launcherExtras = [];
for (const cls of ["engineer", "assault"] as const) for (const aa of [false, true]) v.launcherExtras.push({ cls, aa, out: launcherExtras(CLASSES[cls].extras, aa) });
v.gadgetIn = [];
for (const cls of [...SOLDIER_CLASS_IDS, "", "bogus"]) for (const slot of ["gadget1", "gadget2", "gadget3"]) v.gadgetIn.push({ cls, slot, out: gadgetIn(cls, slot) });

// 2) Snap (snap.ts).
const KINDS: SnapKind[] = ["floor", "wall", "stairs", "tower"];
v.dirFromYaw = Array.from({ length: 16 }, () => { const yaw = num(-12, 12); return { yaw, out: dirFromYaw(yaw) }; });
v.snapDirRot = [0, 1, 2, 3].map((dir) => ({ dir, out: snapDirRot(dir) }));
v.snapPiece = Array.from({ length: 24 }, () => {
  const kind = pick(KINDS), dx = num(-20, 20), dz = num(-20, 20), level = num(-1, 5), rot = num(-7, 7);
  return { kind, dx, dz, level, rot, out: snapPiece(kind, dx, dz, level, rot) };
});
v.snapOffset = Array.from({ length: 12 }, () => {
  const p: SnapPiece = { kind: pick(KINDS), i: int(-5, 5), j: int(-5, 5), level: int(0, 3), side: int(0, 1) as 0 | 1, dir: int(0, 3) as 0 | 1 | 2 | 3 };
  return { piece: p, out: snapOffset(p) };
});
v.snapFromRecord = Array.from({ length: 12 }, () => {
  const kind = pick(KINDS), dx = num(-20, 20), dz = num(-20, 20), rot = num(-7, 7), level = int(0, 3);
  return { kind, dx, dz, rot, level, out: snapFromRecord(kind, dx, dz, rot, level) };
});
v.snapY = Array.from({ length: 6 }, () => { const base = num(-1, 4), level = int(0, 3); return { base, level, out: snapY(base, level) }; });
v.snapCell = Array.from({ length: 10 }, () => { const cx = num(-30, 30), cz = num(-30, 30), i = int(-4, 4), j = int(-4, 4); return { cx, cz, i, j, out: snapCell(heightAt, cx, cz, i, j) }; });
v.snapBase = Array.from({ length: 6 }, () => {
  const kind = pick(KINDS), cx = num(-30, 30), cz = num(-30, 30);
  const p = snapPiece(kind, num(-15, 15), num(-15, 15), int(0, 2), num(-3, 3));
  return { cx, cz, piece: p, out: snapBase(heightAt, cx, cz, p) };
});
v.snapReach = [4.5, 9, 12, 15, 20.5].map((buildRadius) => ({ buildRadius, out: snapReach(buildRadius) }));

// Địa hình lưới có bảng cố định (i, j) ∈ [−6, 6]: nền, độ dốc, ô vướng.
const GRID = 6;
const terrainCells: { i: number; j: number; base: number; slope: number; blocked: boolean }[] = [];
for (let i = -GRID; i <= GRID; i++) for (let j = -GRID; j <= GRID; j++) terrainCells.push({ i, j, base: r6(num(0, 1.6)), slope: r6(num(0, 2.2)), blocked: R() < 0.12 });
const terrainFor = (table: typeof terrainCells): SnapTerrain => ({
  cell: (i, j) => { const c = table.find((t) => t.i === i && t.j === j)!; return { base: c.base, slope: c.slope }; },
  blocked: (i, j) => table.find((t) => t.i === i && t.j === j)!.blocked,
});
v.snapProblem = [];
for (let n = 0; n < 40; n++) {
  // Dựng một trại ngẫu nhiên: thêm từng mảnh nếu luật cho phép, rồi thử một mảnh ứng viên.
  const reach = int(2, 4);
  const terrain = terrainFor(terrainCells);
  const pieces: SnapPiece[] = [];
  for (let k = 0; k < int(0, 10); k++) {
    const cand = snapPiece(pick(KINDS), num(-12, 12), num(-12, 12), int(0, 2), num(-3, 3));
    if (snapProblem(pieces, cand, terrain, reach) === null) pieces.push(cand);
  }
  const p = snapPiece(pick(KINDS), num(-12, 12), num(-12, 12), int(0, 3), num(-3, 3));
  v.snapProblem.push({ pieces, p, reach, terrain: n === 0 ? terrainCells : undefined, out: snapProblem(pieces, p, terrain, reach) });
}
// Lần đầu mọi trường hợp dùng chung bảng địa hình ở đầu tệp.
v.snapTerrainCells = Array.from({ length: 6 }, () => {
  const cx = num(-30, 30), cz = num(-30, 30), waterline = num(-0.5, 0.5);
  const obstacles = Array.from({ length: int(0, 3) }, () => ({ x: num(cx - 8, cx + 8), z: num(cz - 8, cz + 8), r: num(0.5, 2) }));
  const structure = Array.from({ length: int(0, 2) }, () => ({ i: int(-3, 3), j: int(-3, 3) }));
  const hasStructure = (x: number, z: number) => structure.some((s) => Math.abs(cx + s.i * 3 - x) < 1e-9 && Math.abs(cz + s.j * 3 - z) < 1e-9);
  const terrain = snapTerrain({ heightAt, structureAt: hasStructure } as never, cx, cz, obstacles, waterline);
  const queries = Array.from({ length: 4 }, () => { const i = int(-3, 3), j = int(-3, 3); const c = terrain.cell(i, j); return { i, j, base: c.base, slope: c.slope, blocked: terrain.blocked(i, j) }; });
  return { cx, cz, waterline, obstacles, structure, queries };
});

// 3) Ném (BattleRoom.ts / Shooter.tsx / battleItems.ts).
v.clientThrow = Array.from({ length: 12 }, () => {
  const local = { x: num(-30, 30), y: num(0, 3), z: num(-30, 30) };
  const fwd = unit3();
  const underhand = R() < 0.5;
  const out = throwFn(Vector3, local, underhand, new Vector3(fwd.x, fwd.y, fwd.z));
  return { local, fwd, underhand, out: { eye: [out.eye.x, out.eye.y, out.eye.z], v: [out.v.x, out.v.y, out.v.z] } };
});
v.placeOk = Array.from({ length: 12 }, () => {
  const p = { x: num(-5, 5), y: num(0, 3), z: num(-5, 5) };
  const o = { x: p.x + num(-4, 4), y: p.y + 1.4 + num(-2.5, 2.5), z: p.z + num(-4, 4) };
  return { p, o, out: placeFn(p, [o.x, o.y, o.z]) as boolean };
});
v.clampSpeed = Array.from({ length: 8 }, () => {
  const s = num(3, 40) / Math.hypot(1, 1, 1);
  const vv = [num(-1, 1) * s, num(-1, 1) * s, num(-1, 1) * s];
  return { v: vv, out: clampFn(vv) as number[] };
});
v.flight = [];
for (let n = 0; n < 10; n++) {
  const boxes = randomBoxes(int(2, 5));
  const index = buildIndex(boxes.map(asBattleBox));
  const kind = pick(["frag", "smoke", "flash"]);
  const o = [num(-5, 5), num(1, 3), num(-5, 5)];
  const dir = unit3();
  const speed = num(4, 30);
  const vv = [dir.x * speed, dir.y * speed + 3, dir.z * speed];
  const cap = Math.hypot(vv[0]!, vv[1]!, vv[2]!);
  const k = cap > 24 ? 24 / cap : 1;
  const g = { kind, x: o[0], y: o[1], z: o[2], vx: vv[0]! * k, vy: vv[1]! * k, vz: vv[2]! * k, fuse: kind === "frag" ? FRAG.fuse : kind === "flash" ? FLASH.fuse : SMOKE.fuse, bounced: 0 };
  const frames: unknown[] = [];
  const dt = num(0.02, 0.05);
  for (let f = 0; f < 6; f++) {
    stepFn(g, dt, index, heightAt, insideBox, 20);
    frames.push({ x: g.x, y: g.y, z: g.z, vx: g.vx, vy: g.vy, vz: g.vz, fuse: g.fuse, bounced: g.bounced });
  }
  v.flight.push({ kind, o, v: vv, dt, boxes, frames });
}

// Bom choáng: loá theo khoảng cách và hướng nhìn (chỉ phần tính, không kiểm tra che khuất).
v.flash = Array.from({ length: 10 }, () => {
  const blast = { x: num(-10, 10), y: num(0, 2), z: num(-10, 10) };
  const p = { x: num(-15, 15), y: num(0, 2), z: num(-15, 15), rotY: num(-3, 3), aimPitch: num(-0.8, 0.8), prone: R() < 0.3, crouching: R() < 0.3 };
  const ey = p.y + (p.prone ? 0.35 : p.crouching ? 1.1 : 1.6);
  const d = Math.hypot(p.x - blast.x, ey - blast.y, p.z - blast.z);
  const dd = d || 1;
  const dir = [(p.x - blast.x) / dd, (ey - blast.y) / dd, (p.z - blast.z) / dd];
  const seconds = d > FLASH.radius ? 0 : flashFn({ rotY: p.rotY, aimPitch: p.aimPitch }, dir, d, FLASH);
  return { blast, player: p, eyeY: ey, out: seconds > 0.3 ? seconds : 0 };
});

// Mìn: mặt sàn để cài (mineY) với bản đồ thật (battle.ts floorBelow).
v.mineY = [];
{
  const boxes = randomBoxes(6);
  const map = mapOf(boxes);
  for (let n = 0; n < 12; n++) {
    const x = num(-18, 18), y = num(0, 4), z = num(-18, 18);
    v.mineY.push({ boxes, pos: { x, y, z }, out: mineYFn(map, x, y, z, floorBelow) as number | null });
  }
}

// Dao: người bị đâm gần nhất ở phía trước (client), dựa vào đoạn Shooter.tsx.
v.meleePick = [];
for (let n = 0; n < 8; n++) {
  const local = { x: 0, y: num(0, 1), z: 0 };
  const yaw = num(-3, 3);
  const fx = -Math.sin(yaw), fz = -Math.cos(yaw);
  const bodies = new Map<string, { x: number; y: number; z: number; enemy: boolean }>();
  for (let k = 0; k < int(1, 5); k++) {
    const a = num(-Math.PI, Math.PI), d = num(0.5, 3.2);
    bodies.set(`b${k}`, { x: Math.cos(a) * d, y: local.y + num(-2, 2), z: Math.sin(a) * d, enemy: R() < 0.8 });
  }
  const out = meleeFn(bodies, (_id: string, b: { enemy: boolean }) => b.enemy, () => "me", { state: { players: new Map([["me", { team: "" }]]) } }, local, fx, fz, MELEE);
  v.meleePick.push({ bodies: [...bodies].map(([id, b]) => ({ id, ...b })), local, yaw, out });
}

// Ống nhòm và M203 phía máy mình: điểm nhắm và hướng bắn.
v.m203Aim = Array.from({ length: 10 }, () => {
  const camera = { position: { x: num(-5, 5), y: num(1, 3), z: num(-5, 5) } };
  const dir = unit3();
  const hitT = R() < 0.6 ? num(2, 150) : null;
  const local = { x: camera.position.x + num(-0.5, 0.5), y: num(0, 2), z: camera.position.z + num(-0.5, 0.5) };
  const prone = R() < 0.2, crouching = !prone && R() < 0.3;
  const out = m203Fn(camera, { x: dir.x, y: dir.y, z: dir.z }, { cast: () => (hitT === null ? null : { t: hitT }) }, local, { prone, crouching }, M203, BULLET_GRAVITY);
  return { camera: camera.position, dir, hitT, local, prone, crouching, out };
});

// Bờ bao cát: chỗ đặt và kiểm tra (server gadgets.ts placeSandbag).
v.sandbag = [];
for (let n = 0; n < 12; n++) {
  const boxes = randomBoxes(int(3, 7));
  const map = mapOf(boxes);
  const index = map.index;
  const p = { x: num(-15, 15), y: num(0, 2), z: num(-15, 15), rotY: num(-3.2, 3.2), alive: true, vehicle: "" };
  const people = Array.from({ length: int(0, 2) }, () => ({ x: p.x + num(-4, 4), y: p.y + num(-1, 1), z: p.z + num(-4, 4), alive: R() < 0.8, vehicle: "" }));
  const vehicles = Array.from({ length: int(0, 1) }, () => ({ x: p.x + num(-8, 8), z: p.z + num(-8, 8) }));
  const room = { state: { players: new Map(people.map((q, k) => [`q${k}`, q])), vehicles: new Map(vehicles.map((q, k) => [`v${k}`, q])) } };
  const out = sandbagFn(p, map, index, room, SANDBAG, insideBox, floorBelow, undefined);
  v.sandbag.push({ p, boxes, people, vehicles, out: out === null ? null : { x: out.x, z: out.z, ground: out.ground } });
}

// ---- Ghi file.
const count = Object.values(v).reduce((n, xs) => n + xs.length, 0);
const doc = { generator: "scripts/unity/vectors/gadgets.ts", seed: 20260614, count, tables, terrainCells, ...v };
const bad: string[] = [];
const walk = (x: unknown, path: string) => {
  if (typeof x === "number" && !Number.isFinite(x)) bad.push(path);
  else if (x && typeof x === "object") for (const [k, y] of Object.entries(x)) walk(y, `${path}.${k}`);
};
walk(doc, "gadgets");
if (bad.length) throw new Error(`giá trị không hữu hạn: ${bad.slice(0, 5).join(", ")}`);
mkdirSync(dirname(OUT), { recursive: true });
writeFileSync(OUT, JSON.stringify(doc, null, 1) + "\n");
console.log(`ghi ${count} vector vào ${OUT}`);
