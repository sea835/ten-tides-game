// Sinh vector đối chiếu cho Core/Comms (C#): apps/unity/CoreTests~/Vectors/comms.json. Chạy tay:
// `npx tsx scripts/unity/vectors/comms.ts` (không nằm trong package.json).
//
// Phần server (validatePing, audience, lớp Comms với nhịp gửi, bộ đàm, lệnh "Rõ") import thẳng từ apps/server/src/battle/comms.ts.
// Phần client (wheelSlice, radioText, enemyAlong, lootAlong, emptyTankAlong, pingText, bảng dấu, bảng tin bộ đàm) nằm trong
// file có import React / three nên được biên dịch riêng (esbuild, cjs) với các import giả: React giả là hàm lấy giá trị hiện
// tại, runtime.ts giả là Map các thân người, còn @tentides/content và @tentides/protocol là module thật.
// Bộ đệm killcam (client replay.ts) làm y như vậy. performance.now() được thay bằng đồng hồ giả để dấu có giờ cố định.
// Đầu vào toàn số nhị phân (0,25; 0,125…) hoặc làm tròn 3 số lẻ để C# đọc đúng từng bit. Math.random không dùng: PRNG mulberry32.
import { readFileSync, writeFileSync } from "node:fs";
import { createRequire } from "node:module";
import { dirname, join, resolve } from "node:path";
import { fileURLToPath } from "node:url";
import * as content from "../../../packages/content/src/index.ts";
import * as protocol from "../../../packages/protocol/src/index.ts";
import { squadSlots } from "../../../packages/content/src/squad.ts";
import { Comms, audience, validatePing } from "../../../apps/server/src/battle/comms.ts";

const REPO_ROOT = resolve(dirname(fileURLToPath(import.meta.url)), "../../..");
const OUT = join(REPO_ROOT, "apps/unity/CoreTests~/Vectors/comms.json");
const CLIENT_COMMS = join(REPO_ROOT, "apps/client/src/game/battle/comms.ts");
const CLIENT_REPLAY = join(REPO_ROOT, "apps/client/src/game/battle/replay.ts");

const esbuild = createRequire(join(REPO_ROOT, "node_modules/tsx/package.json"))("esbuild") as typeof import("esbuild");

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
const R = rng(20260801);
const num = (lo: number, hi: number) => lo + R() * (hi - lo);
const int = (lo: number, hi: number) => lo + Math.floor(R() * (hi - lo + 1));
const pick = <T,>(xs: readonly T[]): T => xs[Math.floor(R() * xs.length)]!;
const r3 = (v: number) => Math.round(v * 1000) / 1000;

// Đồng hồ giả cho performance.now (client addPing, pushRadio đọc lúc gọi).
let fakeNow = 0;
Object.defineProperty(globalThis, "performance", { value: { now: () => fakeNow }, configurable: true, writable: true });

function loadCjs(file: string, stubs: Record<string, unknown>): any {
  const js = esbuild.transformSync(readFileSync(file, "utf8"), { loader: "ts", format: "cjs", target: "es2022" }).code;
  const mod = { exports: {} as any };
  const req = (m: string) => {
    if (!(m in stubs)) throw new Error(`chưa có import giả ${m} (${file})`);
    return stubs[m];
  };
  new Function("require", "module", "exports", js)(req, mod, mod.exports);
  return mod.exports;
}

/** React giả: useSyncExternalStore trả về ảnh chụp hiện tại (không có đăng ký). */
const STUB_REACT = { useSyncExternalStore: (_s: unknown, get: () => unknown) => get() };

/** Một bản comms.ts phía client, module mới (trạng thái trong module như pings, feed reset). */
function loadClientComms(bodies: Map<string, any>): any {
  return loadCjs(CLIENT_COMMS, {
    react: STUB_REACT,
    "@tentides/content": content,
    "./runtime.ts": { bodies },
  });
}

// ---------------------------------------------------------------------------- trạng thái mẫu

interface PS { id: string; name: string; team: string; role: string; bot: boolean; alive: boolean; x: number; y: number; z: number; rotY: number; prone: boolean; crouch: boolean; vehicle: string }
interface VS { id: string; x: number; y: number; z: number; hp: number; driver: string; team: string }
interface GS { key: string; itemId: string; x: number; y: number; z: number }
interface FS { id: string; x: number; z: number }
interface ST { phase: string; battleMode: string; players: PS[]; vehicles: VS[]; ground: GS[]; flags: FS[] }

const ITEMS = ["armor:3", "helmet:2", "ammo:rocket:6", "frag", "bandage", "m416", "jugg", "ammo:762x39:30"];
const ROLES = ["rifle", "sniper", "tanker", "support", "antitank", "leader"];

function player(id: string, team: string, role: string, bot: boolean, alive: boolean, x: number, z: number): PS {
  return { id, name: bot ? `🤖 Bot${id.replace(/\D/g, "")}` : `P${id.replace(/\D/g, "")}`, team, role, bot, alive, x: r3(x), y: r3(num(0, 2)), z: r3(z), rotY: r3(num(-3, 3)), prone: R() < 0.15, crouch: R() < 0.2, vehicle: "" };
}

function makeStates(): ST[] {
  const out: ST[] = [];
  // s0: Đồng đội, hai người chơi (mỗi người 5 máy), một đội máy 6 người, xe tăng có và không có người lái.
  {
    const ps: PS[] = [];
    ps.push(player("human0", "human0", "leader", false, true, 0, 0));
    ps.push(player("human1", "human1", "leader", false, true, 120, -60));
    const roles5 = ["rifle", "sniper", "tanker", "support", "antitank"];
    roles5.forEach((role, k) => ps.push(player(`bot${k + 1}`, "human0", role, true, true, num(-12, 12), num(-12, 12))));
    roles5.forEach((role, k) => ps.push(player(`bot${k + 6}`, "human1", role, true, k !== 2, 120 + num(-12, 12), -60 + num(-12, 12))));
    ["leader", "rifle", "sniper", "tanker", "support", "antitank"].forEach((role, k) => ps.push(player(`bot${k + 11}`, "ai1", role, true, true, num(-200, 200), num(-200, 200))));
    ps.push(player("bot17", "human1", "rifle", true, false, num(-100, 100), num(-100, 100)));
    ps[2]!.vehicle = "v1";
    out.push({
      phase: "battle",
      battleMode: "squad",
      players: ps,
      vehicles: [
        { id: "v1", x: 1, y: 0, z: 2, hp: 1000, driver: "bot3", team: "human0" },
        { id: "v2", x: -40, y: 0, z: 90, hp: 1000, driver: "", team: "ai1" },
        { id: "v3", x: 60, y: 0, z: -10, hp: 0, driver: "", team: "" },
        { id: "v4", x: 118, y: 0, z: -58, hp: 1000, driver: "bot8", team: "human1" },
      ],
      ground: ITEMS.slice(0, 6).map((itemId, k) => ({ key: `g${k + 1}`, itemId, x: r3(num(-150, 150)), y: r3(num(0, 1)), z: r3(num(-150, 150)) })),
      flags: [],
    });
  }
  // s1: Solo, sáu người không đội, vài người đã gục, ba đồ dưới đất.
  {
    const ps: PS[] = [];
    for (let k = 0; k < 6; k++) ps.push(player(`p${k}`, "", "", false, R() < 0.7, num(-200, 200), num(-200, 200)));
    out.push({ phase: "battle", battleMode: "solo", players: ps, vehicles: [], ground: ITEMS.slice(0, 3).map((itemId, k) => ({ key: `d${k + 1}`, itemId, x: r3(num(-100, 100)), y: 0.5, z: r3(num(-100, 100)) })), flags: [] });
  }
  // s2: Chiến trường, hai phe, ba cứ điểm (câu tấn công / phòng thủ gắn tên cứ điểm gần nhất).
  {
    const ps: PS[] = [];
    for (let k = 0; k < 4; k++) ps.push(player(`blue${k}`, "blue", "rifle", k > 0, true, num(-200, 200), num(-200, 200)));
    for (let k = 0; k < 4; k++) ps.push(player(`red${k}`, "red", "rifle", k > 0, true, num(-200, 200), num(-200, 200)));
    out.push({
      phase: "battle",
      battleMode: "war",
      players: ps,
      vehicles: [],
      ground: [],
      flags: [
        { id: "A", x: r3(num(-200, 200)), z: r3(num(-200, 200)) },
        { id: "B", x: r3(num(-200, 200)), z: r3(num(-200, 200)) },
        { id: "C", x: r3(num(-200, 200)), z: r3(num(-200, 200)) },
      ],
    });
  }
  // s3: Đồng đội, giờ chuẩn bị (prep), một người chơi và năm máy, một xe tăng trống của đội.
  {
    const ps: PS[] = [player("human0", "human0", "leader", false, true, 0, 0)];
    ["rifle", "sniper", "tanker", "support", "antitank"].forEach((role, k) => ps.push(player(`bot${k + 1}`, "human0", role, true, true, num(-10, 10), num(-10, 10))));
    out.push({ phase: "prep", battleMode: "squad", players: ps, vehicles: [{ id: "v1", x: 4, y: 0, z: 6, hp: 1000, driver: "", team: "human0" }], ground: [{ key: "g1", itemId: "armor:3", x: 2, y: 0, z: 3 }], flags: [] });
  }
  return out;
}

const STATES = makeStates();

/** Đổi trạng thái mẫu thành các Map như server (PlayerState) và như client (players, vehicles, groundItems). */
function serverState(st: ST): any {
  return {
    phase: st.phase,
    battleMode: st.battleMode,
    players: new Map(st.players.map((p) => [p.id, { name: p.name, team: p.team, role: p.role, bot: p.bot, alive: p.alive, x: p.x, y: p.y, z: p.z, rotY: p.rotY, prone: p.prone, crouching: p.crouch, vehicle: p.vehicle }])),
    vehicles: new Map(st.vehicles.map((v) => [v.id, { ...v }])),
    groundItems: new Map(st.ground.map((g) => [g.key, { itemId: g.itemId, x: g.x, y: g.y, z: g.z }])),
    flags: new Map(st.flags.map((f) => [f.id, { x: f.x, z: f.z }])),
  };
}

function clientState(st: ST): any {
  return {
    players: new Map(st.players.map((p) => [p.id, { name: p.name, team: p.team, alive: p.alive, x: p.x, y: p.y, z: p.z, prone: p.prone, crouch: p.crouch, vehicle: p.vehicle }])),
    vehicles: new Map(st.vehicles.map((v) => [v.id, { x: v.x, y: v.y, z: v.z, hp: v.hp, driver: v.driver, team: v.team }])),
    groundItems: new Map(st.ground.map((g) => [g.key, { itemId: g.itemId, x: g.x, y: g.y, z: g.z }])),
  };
}

/** Thân người phía client (bodies): cùng số liệu với người chơi. */
function bodiesOf(st: ST): Map<string, any> {
  return new Map(st.players.map((p) => [p.id, { x: p.x, y: p.y, z: p.z, alive: p.alive, team: p.team, prone: p.prone, crouch: p.crouch }]));
}

// ---------------------------------------------------------------------------- sinh đầu vào ngẫu nhiên

function genPingMsg(st: ST): any {
  const ps = st.players;
  const sender = pick(ps);
  const kind = pick(protocol.PING_KINDS as readonly string[]);
  const roll = R();
  let x: number, y: number, z: number;
  if (roll < 0.4) {
    x = sender.x + num(-500, 500);
    y = sender.y + num(-5, 5);
    z = sender.z + num(-500, 500);
  } else if (roll < 0.6) {
    const other = pick(ps);
    x = other.x + num(-8, 8);
    y = other.y + num(-3, 3);
    z = other.z + num(-8, 8);
  } else if (roll < 0.75 && st.ground.length) {
    const g = pick(st.ground);
    x = g.x + num(-4, 4);
    y = g.y + num(-2, 2);
    z = g.z + num(-4, 4);
  } else if (roll < 0.85) {
    x = (R() < 0.5 ? -1 : 1) * num(240, 320);
    y = num(-80, 420);
    z = num(-240, 240);
  } else {
    x = sender.x + num(-20, 20);
    y = sender.y + num(-2, 2);
    z = sender.z + num(-20, 20);
  }
  const msg: any = { kind, x: r3(x), y: r3(y), z: r3(z) };
  const tr = R();
  if (tr < 0.5) msg.target = R() < 0.8 ? pick(ps).id : pick(["", "nobody", sender.id]);
  if (kind === "loot" || R() < 0.2) msg.item = R() < 0.7 && st.ground.length ? pick(st.ground).key : "zz";
  if (msg.target === "") delete msg.target;
  if (msg.item === undefined) delete msg.item;
  return msg;
}

const counts: Record<string, number> = {};
const bump = (k: string, n = 1) => (counts[k] = (counts[k] ?? 0) + n);

// ---------------------------------------------------------------------------- 1. validatePing / audience (server)

const validateCases: any[] = [];
for (let c = 0; c < 50; c++) {
  const si = c % STATES.length;
  const st = STATES[si]!;
  const state = serverState(st);
  const sender = pick(st.players);
  const msg = genPingMsg(st);
  const half = pick([240, 240, 240, 5000, 60]);
  const out = validatePing(state, sender.id, msg, half);
  validateCases.push({ state: si, id: sender.id, msg, half, out: out ? { from: out.from, name: out.name, kind: out.kind, x: out.x, y: out.y, z: out.z, target: out.target, ttl: out.ttl, item: out.item ?? null } : null });
}
// Người gửi không có, không đúng là chủ dấu (trường hợp "nobody").
validateCases.push({ state: 0, id: "nobody", msg: { kind: "spot", x: 0, y: 0, z: 0 }, half: 240, out: null });
bump("validatePing", validateCases.length);

const audienceCases = STATES.flatMap((st, si) => st.players.slice(0, 5).map((p) => ({ state: si, id: p.id, out: audience(serverState(st), p.id) })));
audienceCases.push({ state: 0, id: "nobody", out: [] });
bump("audience", audienceCases.length);

// ---------------------------------------------------------------------------- 2. lớp Comms (nhịp, nổ dấu, bộ đàm, lệnh Rõ)

function runServer(st: ST, ops: any[]): any[] {
  const state = serverState(st);
  const sent: { to: string; type: string; msg: unknown }[] = [];
  const room: any = {
    state,
    fighting: () => state.phase === "prep" || state.phase === "battle",
    clientOf: (id: string) => ({ send: (type: string, msg: unknown) => sent.push({ to: id, type, msg }) }),
  };
  const c = new Comms(room);
  return ops.map((op) => {
    const before = sent.length;
    let out: unknown;
    if (op.op === "ping") out = c.ping(op.id, op.msg, op.now);
    else if (op.op === "radio") out = c.radio(op.id, op.line, op.now, !!op.force);
    else out = c.acknowledge(op.team, op.now, op.prefer ?? "");
    return { out: out ?? null, sent: sent.slice(before).map((s) => ({ to: s.to, type: s.type, msg: s.msg })) };
  });
}

const serverCases: any[] = [];
for (let c = 0; c < 25; c++) {
  const si = c % STATES.length;
  const st = STATES[si]!;
  const ops: any[] = [];
  let now = 10_000;
  const n = int(6, 12);
  for (let k = 0; k < n; k++) {
    now += int(0, 900);
    const roll = R();
    if (roll < 0.5) {
      const p = pick(st.players);
      ops.push({ op: "ping", id: p.id, msg: genPingMsg(st), now });
    } else if (roll < 0.85) {
      const p = pick(st.players);
      ops.push({ op: "radio", id: p.id, line: pick(protocol.RADIO_LINES as readonly string[]), now, force: R() < 0.1 });
    } else {
      const team = pick(["human0", "human1", "ai1", "blue", "red", ""]);
      ops.push({ op: "ack", team, now, prefer: R() < 0.3 ? "bot2" : "" });
    }
  }
  serverCases.push({ state: si, ops, results: runServer(st, ops) });
}
bump("server", serverCases.length);

// ---------------------------------------------------------------------------- 3. bộ đàm: câu, vòng, wheelSlice, bảng tin

const comms0 = loadClientComms(new Map());

const wheelCases: any[] = [];
for (let c = 0; c < 30; c++) {
  const n = pick([6, 8]);
  const dx = c < 4 ? int(-10, 10) : num(-150, 150);
  const dy = c < 4 ? int(-10, 10) : num(-150, 150);
  wheelCases.push({ dx: r3(dx), dy: r3(dy), n, dead: 24, out: comms0.wheelSlice(r3(dx), r3(dy), n, 24) });
}
bump("wheelSlice", wheelCases.length);

const radioTextCases: any[] = [];
for (const line of protocol.RADIO_LINES as readonly string[]) {
  for (const flag of ["", "A"]) {
    const m = { from: "human0", name: "P0", line, flag };
    radioTextCases.push({ m, out: comms0.radioText(m) });
  }
}
bump("radioText", radioTextCases.length);

const RADIO_TEXT_TABLE: Record<string, string> = comms0.RADIO_TEXT;
const PING_LABEL_TABLE: Record<string, string> = comms0.PING_LABEL;
const PING_ICON_TABLE: Record<string, string> = comms0.PING_ICON;

// ---------------------------------------------------------------------------- 4. ngắm dấu: enemyAlong, lootAlong, emptyTankAlong

function ray(): { o: number[]; d: number[] } {
  const a = num(0, Math.PI * 2);
  const b = num(-0.45, 0.25);
  const cp = Math.cos(b);
  return { o: [r3(num(-200, 200)), r3(num(0, 3)), r3(num(-200, 200))], d: [Math.sin(a) * cp, Math.sin(b), Math.cos(a) * cp].map((v) => r3(v * 1e6) / 1e6) };
}

const enemyCases: any[] = [];
for (let c = 0; c < 22; c++) {
  const si = c % STATES.length;
  const st = STATES[si]!;
  const me = pick(st.players).id;
  // Đặt tia qua một người (ưu tiên người sống khác đội với người nhìn) để có trúng.
  const meP = st.players.find((p) => p.id === me)!;
  const pool = st.players.filter((p) => p.id !== me && p.alive && p.team !== meP.team);
  const target = pool.length ? pick(pool) : pick(st.players);
  const ro = ray();
  const k1 = num(5, 60);
  const o = [target.x - ro.d[0]! * k1, target.y + 1.2 - ro.d[1]! * k1, target.z - ro.d[2]! * k1].map(r3);
  const maxT = pick([60, 120, 300, 400]);
  const room = clientState(st);
  const bodies = bodiesOf(st);
  const mod = loadClientComms(bodies);
  enemyCases.push({ state: si, me, o, d: ro.d, maxT, out: mod.enemyAlong({ state: room }, me, o[0], o[1], o[2], ro.d[0], ro.d[1], ro.d[2], maxT) });
}
bump("enemyAlong", enemyCases.length);

const lootCases: any[] = [];
for (let c = 0; c < 14; c++) {
  const si = c % STATES.length;
  const st = STATES[si]!;
  const g = pick(st.ground.length ? st.ground : [{ key: "none", x: 0, y: 0, z: 0 } as GS]);
  const ro = ray();
  const k2 = num(2, 50);
  const o = [g.x - ro.d[0]! * k2, g.y + 0.15 - ro.d[1]! * k2, g.z - ro.d[2]! * k2].map(r3);
  const maxT = pick([40, 80, 150]);
  const mod = loadClientComms(bodiesOf(st));
  lootCases.push({ state: si, o, d: ro.d, maxT, out: mod.lootAlong({ state: clientState(st) }, o[0], o[1], o[2], ro.d[0], ro.d[1], ro.d[2], maxT) });
}
bump("lootAlong", lootCases.length);

const tankCases: any[] = [];
for (let c = 0; c < 12; c++) {
  const si = c % STATES.length;
  const st = STATES[si]!;
  const v = pick(st.vehicles.length ? st.vehicles : [{ x: 0, y: 0, z: 0 } as VS]);
  const ro = ray();
  const k3 = num(3, 40);
  const o = [v.x - ro.d[0]! * k3, v.y + 1.7 - ro.d[1]! * k3, v.z - ro.d[2]! * k3].map(r3);
  const team = R() < 0.7 ? v.team || "human0" : pick(["", "human0", "ai1", "human1"]);
  const mod = loadClientComms(bodiesOf(st));
  tankCases.push({ state: si, team, o, d: ro.d, maxT: 120, out: mod.emptyTankAlong({ state: clientState(st) }, team, o[0], o[1], o[2], ro.d[0], ro.d[1], ro.d[2], 120) });
}
bump("emptyTankAlong", tankCases.length);

// Chữ trên dấu: dấu đồ ghép tên món (lootLabel, nhãn lấy từ TS).
const pingTextCases: any[] = [];
const labelOf: Record<string, string> = {};
for (const kind of protocol.PING_KINDS as readonly string[]) {
  pingTextCases.push({ kind, item: "", out: comms0.pingText(kind, "") });
}
for (const itemId of ITEMS) {
  labelOf[itemId] = content.lootLabel(itemId as any);
  pingTextCases.push({ kind: "loot", item: itemId, out: comms0.pingText("loot", itemId) });
}
pingTextCases.push({ kind: "spotted", item: "", out: comms0.pingText("spotted", "") });
bump("pingText", pingTextCases.length);

// ---------------------------------------------------------------------------- 5. bảng dấu (addPing, updatePings)

const boardCases: any[] = [];
for (let c = 0; c < 16; c++) {
  const si = c % STATES.length;
  const st = STATES[si]!;
  const bodies = bodiesOf(st);
  const initBodies = Object.fromEntries([...bodies].map(([id, bd]) => [id, { x: bd.x, y: bd.y, z: bd.z, alive: bd.alive }]));
  const mod = loadClientComms(bodies);
  const ops: any[] = [];
  let now = 1000;
  const n = int(5, 14);
  for (let k = 0; k < n; k++) {
    now += int(100, 4000);
    if (R() < 0.7) {
      const kind = pick([...(protocol.PING_KINDS as readonly string[]), "spotted"]);
      const from = pick(st.players).id;
      const useTarget = kind === "enemy" || kind === "spotted";
      const tp = pick(st.players);
      const b: any = { from, name: pick(st.players).name, kind, x: r3(tp.x), y: r3(tp.y), z: r3(tp.z), target: useTarget && R() < 0.8 ? tp.id : "", ttl: (protocol.PING_TTL_MS as Record<string, number>)[kind] };
      if (kind === "loot") b.item = pick(ITEMS);
      const me = pick(st.players).id;
      fakeNow = now;
      ops.push({ op: "add", b, me, now });
      mod.addPing(b, me);
    } else {
      // Thân người đổi chỗ / gục giữa lúc dấu bám theo.
      for (const [id, bd] of bodies) if (R() < 0.3) { bd.x = r3(bd.x + num(-5, 5)); bd.z = r3(bd.z + num(-5, 5)); if (R() < 0.2) bd.alive = !bd.alive; void id; }
      mod.updatePings(now);
      // Ghi lại thân người sau khi đổi (C# cần đúng số liệu này để chạy lại updatePings).
      const snap: Record<string, { x: number; y: number; z: number; alive: boolean }> = {};
      for (const [id, bd] of bodies) snap[id] = { x: bd.x, y: bd.y, z: bd.z, alive: bd.alive };
      ops.push({ op: "update", now, bodies: snap });
    }
    // Dấu sau thao tác (và ẩn đi vì quá giờ đã làm trong updatePings).
    ops[ops.length - 1].pings = mod.pings.map((p: any) => ({ key: p.key, from: p.from, name: p.name, kind: p.kind, x: p.x, y: p.y, z: p.z, target: p.target, until: p.until, mine: p.mine, item: p.item }));
  }
  boardCases.push({ state: si, bodies: initBodies, ops });
}
bump("board", boardCases.length);

// ---------------------------------------------------------------------------- 6. bảng tin bộ đàm (pushRadio, pruneRadio)

const feedCases: any[] = [];
for (let c = 0; c < 10; c++) {
  const st = STATES[c % STATES.length]!;
  const mod = loadClientComms(new Map());
  const ops: any[] = [];
  let now = 5000;
  const n = int(4, 9);
  for (let k = 0; k < n; k++) {
    now += int(200, 5000);
    if (R() < 0.75) {
      const from = pick(st.players).id;
      const m = { from, name: pick(st.players).name, line: pick(protocol.RADIO_LINES as readonly string[]), flag: R() < 0.3 ? "B" : "" };
      fakeNow = now;
      const me = pick(st.players).id;
      mod.pushRadio(m, me);
      ops.push({ op: "push", m, me, now });
    } else {
      mod.pruneRadio(now, 9000);
      ops.push({ op: "prune", now, ms: 9000 });
    }
    ops[ops.length - 1].feed = mod.useRadioFeed().map((e: any) => ({ key: e.key, at: e.at, name: e.name, text: e.text, mine: e.mine }));
  }
  feedCases.push({ ops });
}
bump("feed", feedCases.length);

// ---------------------------------------------------------------------------- 7. squadSlots (ô 1–5 theo vai)

const slotCases: any[] = [];
for (let c = 0; c < 16; c++) {
  const n = int(0, 7);
  const mates = [];
  const ids = [] as string[];
  for (let k = 0; k < n; k++) ids.push(`bot${int(1, 19)}`);
  const uniq = [...new Set(ids)];
  for (const id of uniq) mates.push({ id, role: pick(ROLES.concat([""])) });
  slotCases.push({ mates, out: squadSlots(mates) });
}
slotCases.push({ mates: [{ id: "bot5", role: "antitank" }, { id: "bot2", role: "sniper" }, { id: "bot1", role: "rifle" }, { id: "bot4", role: "support" }, { id: "bot3", role: "tanker" }], out: squadSlots([{ id: "bot5", role: "antitank" }, { id: "bot2", role: "sniper" }, { id: "bot1", role: "rifle" }, { id: "bot4", role: "support" }, { id: "bot3", role: "tanker" }]) });
bump("squadSlots", slotCases.length);

// ---------------------------------------------------------------------------- 8. bộ đệm killcam (replay.ts)

// Người mẫu: số liệu dyadic (chia hết cho 1/8) để float32 không làm tròn.
function replayPlayer(k: number, i: number): any {
  const alive = !(k === 2 && i >= 300 && i < 340);
  const vehicle = k === 1 && i % 50 < 10 ? "v1" : "";
  const kit = { active: ["primary1", "primary2", "pistol", "frag", ""][(i + k) % 5], primary1: "m416", primary2: k === 1 ? "akm" : "", pistol: "p1911", outfit: k === 0 ? "ghillie" : "woodland" };
  return {
    x: k * 16 + (i % 40) / 4,
    y: k * 0.5,
    z: (i % 17) / 2 - k,
    rotY: ((i % 8) - 4) / 8,
    aimPitch: ((i % 5) - 2) / 16,
    lean: ((i % 3) - 1) / 2,
    crouching: i % 4 === 1,
    prone: i % 6 === 2,
    aiming: i % 2 === 0,
    moving: i % 3 === 0,
    shots: Math.floor(i / 2),
    alive: alive && !vehicle,
    vehicle,
    kit,
    color: k === 0 ? "#ff0000" : k === 1 ? "#00ff00" : "#0000ff",
  };
}
const REPLAY_IDS = ["p0", "p1", "p2"];
const replayOps: any[] = [];
const SAMPLES = 500;
for (let i = 0; i < SAMPLES; i++) {
  const t = i * 0.05;
  replayOps.push({ t, players: [0, 1, 2].map((k) => replayPlayer(k, i)) });
  if (i % 7 === 0) replayOps.push({ shot: true, t: t + 0.01, id: REPLAY_IDS[i % 3], w: "m416", o: [i * 0.25, 1.5, -i * 0.125], e: i % 2 === 0 ? [[i * 0.25 + 40, 1, -i * 0.125]] : [], s: i % 2 === 1 ? 1 : undefined });
}
// Chạy băng mẫu một lần trong module thật rồi ghi kết quả truy vấn.
const replay = loadCjs(CLIENT_REPLAY, { react: STUB_REACT });
replay.clearReplay();
for (const op of replayOps) {
  if (op.shot) replay.recordShot({ id: op.id, w: op.w, o: op.o, e: op.e, s: op.s }, op.t);
  else {
    const room = { state: { players: new Map(op.players.map((p: any, k: number) => [REPLAY_IDS[k]!, p])) } };
    replay.record(room, op.t);
    replay.record(room, op.t + 0.02);
  }
}
const replayCases: any[] = [];
const queries: [number, string][] = [
  [0.4, "p0"], [5.0, "p1"], [12.35, "p2"], [16.6, "p1"], [20.0, "p0"], [23.9, "p2"], [24.9, "p1"], [24.95, "p0"],
  [17.5, "p2"], [18.0, "p2"], [22.0, "zz"], [9.0, "p0"], [13.1, "p1"], [14.7, "p2"], [2.2, "p0"], [25.0, "p2"],
];
for (const [t, id] of queries) {
  replay.replay.active = true;
  replay.seek(t);
  const p = replay.replayPose(id);
  replayCases.push({
    t,
    id,
    oldest: replay.oldestTime(),
    hasTrack: replay.hasTrack(id),
    look: replay.trackLook(id),
    pose: p ? { x: p.x, y: p.y, z: p.z, rotY: p.rotY, aimPitch: p.aimPitch, lean: p.lean, crouching: p.crouching, prone: p.prone, aiming: p.aiming, moving: p.moving, shots: p.shots, alive: p.alive } : null,
  });
  replay.replay.active = false;
}
const shotWindows: any[] = [
  [0, 25],
  [5, 5.1],
  [10, 12],
  [20.1, 24.9],
].map(([a, b]) => {
  const ids: string[] = [];
  replay.shotsBetween(a, b, (s: any) => ids.push(`${s.id}@${s.t}`));
  return { from: a, to: b, ids };
});
bump("replay", replayCases.length + shotWindows.length);

// ---------------------------------------------------------------------------- 9. chat và đầu vào (zod đúng như server)

const chatTexts = ["  hi  ", "", "   ", "a".repeat(200), "a".repeat(201), " x ", "😀".repeat(100), "😀".repeat(101), "﻿see﻿", "ok\nnext", "chào các bạn", "\u0085q"];
const chatCases = chatTexts.map((text) => {
  const r = protocol.ChatMessage.safeParse({ text });
  return { text, ok: r.success, trimmed: r.success ? r.data.text : null };
});
bump("chat", chatCases.length);

const intakeMsgs: { kind: "ping" | "radio"; msg: any }[] = [
  { kind: "ping", msg: { kind: "spot", x: 1, y: 2, z: 3 } },
  { kind: "ping", msg: { kind: "spotted", x: 1, y: 2, z: 3 } },
  { kind: "ping", msg: { kind: "loot", x: 1, y: 2, z: 3, item: "g1" } },
  { kind: "ping", msg: { kind: "enemy", x: 1, y: 2, z: 3, target: "x".repeat(65) } },
  { kind: "ping", msg: { kind: "enemy", x: 1, y: 2, z: 3, target: "x".repeat(64) } },
  { kind: "ping", msg: { kind: "danger", x: "1", y: 2, z: 3 } },
  { kind: "ping", msg: { kind: "danger", y: 2, z: 3 } },
  { kind: "ping", msg: { kind: "careful", x: 0, y: 0, z: 0, item: "" } },
  { kind: "ping", msg: { kind: "attack", x: -5.5, y: 1e6, z: 0 } },
  { kind: "ping", msg: { kind: "nope", x: 1, y: 2, z: 3 } },
  { kind: "ping", msg: { kind: "coming", x: 0, y: 0, z: 0, extra: 1 } },
  { kind: "radio", msg: { line: "ammo" } },
  { kind: "radio", msg: { line: "fire" } },
  { kind: "radio", msg: { line: "ack" } },
  { kind: "radio", msg: {} },
  { kind: "radio", msg: { line: 3 } },
  { kind: "radio", msg: { line: "thanks", flag: "A" } },
];
const intakeCases = intakeMsgs.map(({ kind, msg }) => {
  const r = kind === "ping" ? protocol.PingMessage.safeParse(msg) : protocol.RadioMessage.safeParse(msg);
  return { kind, msg, ok: r.success };
});
bump("intake", intakeCases.length);

// ---------------------------------------------------------------------------- ghi file

const doc = {
  generator: "scripts/unity/vectors/comms.ts",
  seed: 20260801,
  count: Object.values(counts).reduce((a, b) => a + b, 0),
  tables: {
    pingKinds: protocol.PING_KINDS,
    pingWheel: protocol.PING_WHEEL,
    pingTtl: protocol.PING_TTL_MS,
    pingLabel: PING_LABEL_TABLE,
    pingIcon: PING_ICON_TABLE,
    radioLines: protocol.RADIO_LINES,
    radioText: RADIO_TEXT_TABLE,
    itemLabels: labelOf,
    pingConst: {
      lootSlack: protocol.PING_LOOT_SLACK,
      minIntervalMs: protocol.PING_MIN_INTERVAL_MS,
      maxDistance: protocol.PING_MAX_DISTANCE,
      radioMinIntervalMs: protocol.RADIO_MIN_INTERVAL_MS,
      chatMaxLength: protocol.CHAT_MAX_LENGTH,
      chatMinIntervalMs: protocol.CHAT_MIN_INTERVAL_MS,
    },
  },
  states: STATES,
  validatePing: validateCases,
  audience: audienceCases,
  server: serverCases,
  wheelSlice: wheelCases,
  radioText: radioTextCases,
  enemyAlong: enemyCases,
  lootAlong: lootCases,
  emptyTankAlong: tankCases,
  pingText: pingTextCases,
  board: boardCases,
  feed: feedCases,
  squadSlots: slotCases,
  replay: { queries: replayCases, shots: shotWindows },
  chat: chatCases,
  intake: intakeCases,
};

writeFileSync(OUT, JSON.stringify(doc, null, 1) + "\n");
console.log(`ghi ${OUT}`);
console.log(JSON.stringify(counts));
console.log(`tổng ${doc.count} ca`);
