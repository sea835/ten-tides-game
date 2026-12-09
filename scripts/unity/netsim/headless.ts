// Kịch bản headless B-NET-3: MỘT bot client + server local (BattleRoom thật, WebSocket thật, chạy trong cùng tiến trình),
// bot đi qua bộ giả lập mạng xấu (cùng thuật toán với Unity: NetLinkSim, bọc ở mức gói byte của kết nối), chạy N giây rồi ghi số liệu.
//
// Bot bắt chước client Unity (NetClient): gửi `move` 15 Hz, dội `rtt`, xử lý `correct` bằng cách đặt thẳng về chỗ server, nội suy người
// khác bằng Track của client web + PatchClock của Unity (patchClock.ts; cả hai đã đối chiếu vector với bản C#), bắn vào chỗ NHÌN THẤY (đã nội suy) mỗi 0,25 s.
// Đối thủ là một người chơi "dummy" do harness lái theo vòng tròn ở độ cao 260 m (không tường, không đồi chắn đạn),
// cập nhật ngay trước mỗi tick của phòng nên vị trí thật tại mọi tick biết chính xác (đúng như một máy chạy server-side).
//
// Chạy (Node ≥ 22; dùng Node 24):  cd apps/server && npx tsx ../../scripts/unity/netsim/headless.ts --profile p150 --secs 60
//   --profile off|p50|p100|p150|p200|p200l5|RTT/jitter/mất%   --secs 60   --seed 1   --warmup 5   --clock fast|legacy   --json out.json
import { randomBytes } from "node:crypto";
import fs from "node:fs";
import path from "node:path";
import { performance } from "node:perf_hooks";
import { fileURLToPath, pathToFileURL } from "node:url";
import { parseArgs } from "node:util";
import { LinkSim, SimPipe, parseProfile, type NetSimProfile } from "./linkSim.ts";
import { BATTLE_ROOM_NAME, IslandState, Messages } from "../../../packages/protocol/src/index.ts";
import { BattleRoom } from "../../../apps/server/src/battle/BattleRoom.ts";
import { receive, setMag } from "../../../apps/server/src/battle/kit.ts";
import { PlayerState } from "../../../packages/protocol/src/index.ts";
import { INTERP_DELAY, Track } from "../../../apps/client/src/game/netInterp.ts";
import { FAST, LEGACY, PatchClock } from "./patchClock.ts";

const here = path.dirname(fileURLToPath(import.meta.url));
// @colyseus/* nằm trong apps/server/node_modules: nạp bản ESM đúng đường dẫn thật để dùng chung một thể hiện với BattleRoom.ts.
const COLY = path.resolve(here, "../../../apps/server/node_modules/@colyseus");
const load = (rel: string) => import(pathToFileURL(path.join(COLY, rel)).href);
const { defineRoom, defineServer, matchMaker } = await load("core/build/index.mjs");
const { WebSocketTransport } = await load("ws-transport/build/index.mjs");
const { Client } = await load("sdk/build/index.mjs");

const { values } = parseArgs({
  args: process.argv.slice(2).filter((a) => a !== "--"),
  options: {
    profile: { type: "string", default: "p150" },
    secs: { type: "string", default: "60" },
    warmup: { type: "string", default: "5" },
    seed: { type: "string", default: "1" },
    json: { type: "string", default: "" },
    "self-speed": { type: "string", default: "8.6" },
    "target-speed": { type: "string", default: "5.6" },
    // Đồng hồ gói của client: fast = Unity mới (mặc định), legacy = bản web cũ (để so trước/sau).
    clock: { type: "string", default: "fast" },
  },
});
const profile: NetSimProfile = parseProfile(values.profile!);
const SECS = Number(values.secs);
const WARMUP = Number(values.warmup);
const SEED = Number(values.seed) >>> 0;
const SELF_SPEED = Number(values["self-speed"]);
const TARGET_SPEED = Number(values["target-speed"]);

const nowS = () => (performance.timeOrigin + performance.now()) / 1000;
const sleep = (ms: number) => new Promise<void>((r) => setTimeout(r, ms));

// ------------------------------------------------------------------ hình học của kịch bản
const Y = 260; // cao hơn mọi địa hình
const TARGET_R = 8;
const SELF_R = 25;
const CIRCLE_TARGET = { cx: 0, cz: 0 };
let T0 = 0; // gốc thời gian (giây) của đường đi mục tiêu
const targetAt = (t: number) => {
  const a = ((TARGET_SPEED / TARGET_R) * (t - T0)) % (Math.PI * 2);
  return { x: CIRCLE_TARGET.cx + TARGET_R * Math.cos(a), z: CIRCLE_TARGET.cz + TARGET_R * Math.sin(a), rotY: a + Math.PI / 2 };
};

// ------------------------------------------------------------------ server local
const PORT = 33_000 + Math.floor(Math.random() * 2000);
const server = defineServer({ transport: new WebSocketTransport(), rooms: { [BATTLE_ROOM_NAME]: defineRoom(BattleRoom) } });
await server.listen(PORT);

const serverStats = { fireCalls: 0, shootRays: 0, damaged: 0 };
const stats = {
  patches: 0,
  corrects: [] as { t: number; snap: number }[],
  hitsConfirmed: 0,
  shotsFired: 0,
  ownDev: [] as number[],
  interpErr: [] as number[],
  starved: 0,
  frames: 0,
  rttServerMs: [] as number[],
  rewindMs: [] as number[],
  /** Chẩn đoán từng phát: tua lại đã dùng, tua lại lý tưởng (khớp chỗ khai trúng nhất), sai lệch ngang ở tua lại đã dùng. */
  diag: [] as { used: number; ideal: number; missM: number; accepted: boolean }[],
  unknownMsgs: new Map<string, number>(),
};

function pct(xs: number[], p: number) {
  if (!xs.length) return 0;
  const s = [...xs].sort((a, b) => a - b);
  return s[Math.min(s.length - 1, Math.max(0, Math.ceil(p * s.length) - 1))]!;
}
const mean = (xs: number[]) => (xs.length ? xs.reduce((a, b) => a + b, 0) / xs.length : 0);
const max = (xs: number[]) => xs.reduce((a, b) => Math.max(a, b), 0);

try {
  const client = new Client(`ws://localhost:${PORT}`);
  const token = randomBytes(16).toString("hex");
  const room: any = await client.create(BATTLE_ROOM_NAME, { name: "NetSimBot", token }, IslandState);
  const sr: any = matchMaker.getLocalRoomById(room.roomId);

  // ---- bộ giả lập: bọc kết nối của client ở mức gói byte (mọi tin vào/ra đều qua)
  const pipeIn = new SimPipe<{ data: ArrayBuffer }>(new LinkSim(profile, SEED, "reliable"));
  const pipeOut = new SimPipe<Uint8Array>(new LinkSim(profile, (SEED ^ 0x9e3779b9) >>> 0, "reliable"));
  const conn = room.connection;
  const origOnMessage = conn.events.onmessage;
  const origSend = conn.send.bind(conn);
  let simOn = true;
  conn.events.onmessage = (ev: { data: ArrayBuffer }) => {
    if (simOn) pipeIn.enqueue(nowS(), { data: ev.data });
    else origOnMessage(ev);
  };
  conn.send = (data: Uint8Array) => {
    if (simOn) pipeOut.enqueue(nowS(), new Uint8Array(data));
    else origSend(data);
  };
  const pump = () => {
    const t = nowS();
    pipeIn.drain(t, (e) => origOnMessage({ data: e.data }));
    pipeOut.drain(t, (d) => origSend(d));
  };

  // ---- đặt sân: một trận solo không máy, phòng ở pha "battle", mục tiêu giả "dummy"
  sr.state.bots = 0;
  sr.startMatch();
  sr.state.phase = "battle";
  sr.phaseLeft = 1e9;
  let myId = "";
  for (const [id, p] of sr.state.players) if (p.sessionId === room.sessionId) myId = id;
  if (!myId) throw new Error("không tìm thấy người chơi của bot trong phòng server");
  const me: PlayerState = sr.state.players.get(myId);
  receive(me.kit, "m416", []);
  me.kit.active = "primary1";
  me.team = "";

  const dummy = new PlayerState();
  dummy.name = "dummy";
  dummy.created = true;
  dummy.alive = true;
  dummy.connected = true;
  dummy.hp = 100;
  dummy.maxHp = 100;
  sr.state.players.set("dummy", dummy);
  sr.stats?.track?.("dummy");

  let selfAngle = 0;
  const selfPos = () => ({ x: SELF_R * Math.cos(selfAngle), z: SELF_R * Math.sin(selfAngle), rotY: selfAngle + Math.PI / 2 });
  const place = () => {
    const s = selfPos();
    me.x = s.x;
    me.y = Y;
    me.z = s.z;
    me.rotY = s.rotY;
  };
  place();
  const origTick = sr.tick.bind(sr);
  sr.tick = (dt: number) => {
    const tg = targetAt(nowS());
    dummy.x = tg.x;
    dummy.y = Y;
    dummy.z = tg.z;
    dummy.rotY = tg.rotY;
    dummy.alive = true;
    dummy.hp = 100;
    setMag(me.kit, "primary1", 30);
    return origTick(dt);
  };
  const origFire = sr.fire.bind(sr);
  sr.fire = (...a: unknown[]) => {
    if (a[0] === myId) {
      serverStats.fireCalls++;
      if (measuring) {
        stats.rewindMs.push(sr.lag.rewind(myId) * 1000);
        const o = a[2] as number[];
        const ray = (a[3] as number[][])[0]!;
        const d = (a[4] as { d: number }[])[0]!.d;
        const claim = { x: o[0]! + ray[0]! * d, z: o[2]! + ray[2]! * d };
        const used = sr.lag.rewind(myId);
        const now = nowS();
        const miss = (tau: number) => {
          const g = targetAt(now - tau);
          return Math.hypot(g.x - claim.x, g.z - claim.z);
        };
        let best = 0;
        let bestM = Infinity;
        for (let tau = 0; tau <= 1.2; tau += 0.005) {
          const m = miss(tau);
          if (m < bestM) {
            bestM = m;
            best = tau;
          }
        }
        const before = serverStats.damaged;
        const r = origFire(...a);
        stats.diag.push({ used, ideal: best, missM: miss(used), accepted: serverStats.damaged > before });
        return r;
      }
    }
    return origFire(...a);
  };
  const origShoot = sr.shootRays.bind(sr);
  sr.shootRays = (...a: unknown[]) => {
    if (a[0] === myId) serverStats.shootRays++;
    return origShoot(...a);
  };
  const origDamage = sr.damage.bind(sr);
  sr.damage = (...a: unknown[]) => {
    if (a[0] === "dummy" && a[3] === myId) serverStats.damaged++;
    return origDamage(...a);
  };

  // ---- client: nhận tin
  const clock = new PatchClock(values.clock === "legacy" ? LEGACY : FAST);
  const track = new Track();
  let measuring = false;
  let selfX = selfPos().x;
  let selfZ = selfPos().z;
  room.onStateChange(() => {
    stats.patches++;
    const t = clock.tick(nowS());
    const d = room.state.players?.get("dummy");
    if (d) track.push(t, d.x, d.y, d.z, d.rotY);
  });
  room.onMessage(Messages.correct, (m: { x: number; z: number }) => {
    if (!measuring) {
      // Server đặt vị trí lúc vào trận (startMatch): client đi theo.
      selfX = m.x;
      selfZ = m.z;
      selfAngle = Math.atan2(selfZ, selfX);
      return;
    }
    const snap = Math.hypot(selfX - m.x, selfZ - m.z);
    stats.corrects.push({ t: nowS(), snap });
    selfX = m.x;
    selfZ = m.z;
    selfAngle = Math.atan2(selfZ, selfX);
  });
  room.onMessage(Messages.rtt, (m: { t: number }) => {
    room.send(Messages.rtt, { t: m.t });
  });
  room.onMessage(Messages.hit, () => {
    if (measuring) stats.hitsConfirmed++;
  });
  room.onMessage("*", (type: unknown) => {
    const k = String(type);
    stats.unknownMsgs.set(k, (stats.unknownMsgs.get(k) ?? 0) + 1);
  });

  // ---- vòng khung hình 60 Hz
  const FRAME = 1000 / 60;
  const MOVE_DT = 1 / 15;
  const SHOT_DT = 0.25;
  let lastF = nowS();
  let nextMove = lastF;
  let nextShot = 0;
  T0 = nowS();
  const startAt = performance.now();
  const measureFrom = startAt + WARMUP * 1000;
  const endAt = measureFrom + SECS * 1000;
  let frame = 0;
  let measureStartS = 0;
  me.x = selfX;
  me.z = selfZ;

  while (performance.now() < endAt + 3000) {
    const f = nowS();
    pump();
    const dt = Math.min(0.1, f - lastF);
    lastF = f;
    const inMeasure = performance.now() >= measureFrom && performance.now() < endAt;
    if (inMeasure && !measuring) {
      measuring = true;
      measureStartS = f;
    }

    if (performance.now() < endAt) {
      // chuyển động của chính mình: vòng tròn bán kính SELF_R ở tốc độ SELF_SPEED
      selfAngle += (SELF_SPEED / SELF_R) * dt;
      selfX = SELF_R * Math.cos(selfAngle);
      selfZ = SELF_R * Math.sin(selfAngle);
      const rotY = selfAngle + Math.PI / 2;
      if (f >= nextMove) {
        nextMove += MOVE_DT;
        if (nextMove < f) nextMove = f + MOVE_DT;
        room.send(Messages.move, { x: selfX, y: Y, z: selfZ, rotY, moving: true, sitting: false, swimming: false, crouching: false, prone: false, aiming: false, aimPitch: 0, lean: 0, gait: 0 });
      }

      if (measuring) {
        stats.frames++;
        const srvMe = sr.state.players.get(myId);
        if (srvMe) stats.ownDev.push(Math.hypot(selfX - srvMe.x, selfZ - srvMe.z));
        const rt = f - INTERP_DELAY;
        const out = { x: 0, y: 0, z: 0, rotY: 0 };
        if (track.sample(rt, out)) {
          const ref = targetAt(rt - profile.rttMs / 2000);
          stats.interpErr.push(Math.hypot(out.x - ref.x, out.z - ref.z));
          if (rt > clock.time) stats.starved++;
          if (f >= nextShot) {
            nextShot = f + SHOT_DT;
            const o: [number, number, number] = [selfX, Y + 1.6, selfZ];
            const aim: [number, number, number] = [out.x, out.y + 1.0, out.z];
            const v: [number, number, number] = [aim[0] - o[0], aim[1] - o[1], aim[2] - o[2]];
            const d = Math.hypot(...v);
            room.send(Messages.fire, { weapon: "m416", o, rays: [[v[0] / d, v[1] / d, v[2] / d]], hits: [{ target: "dummy", part: "body", d, ray: 0 }] });
            stats.shotsFired++;
          }
        }
        if (frame % 30 === 0) stats.rttServerMs.push((sr.lag.rttOf ? sr.lag.rttOf(myId) : (sr.lag.rtt.get(myId) ?? 0.1)) * 1000);
      }
    }

    frame++;
    const wait = startAt + frame * FRAME - performance.now();
    if (wait > 0) await sleep(wait);
    else if (wait < -200) frame = Math.floor((performance.now() - startAt) / FRAME);
  }

  void measureStartS;
  simOn = false;
  const measuredSeconds = SECS;
  const result = {
    profile,
    seed: SEED,
    seconds: measuredSeconds,
    selfSpeed: SELF_SPEED,
    targetSpeed: TARGET_SPEED,
    correct: { count: stats.corrects.length, perMinute: (stats.corrects.length * 60) / measuredSeconds, snapMeanM: mean(stats.corrects.map((c) => c.snap)), snapMaxM: max(stats.corrects.map((c) => c.snap)) },
    ownPositionDeviationM: { mean: mean(stats.ownDev), p95: pct(stats.ownDev, 0.95), max: max(stats.ownDev) },
    remoteInterpErrorM: { mean: mean(stats.interpErr), p95: pct(stats.interpErr, 0.95), max: max(stats.interpErr), starvedFraction: stats.frames ? stats.starved / stats.frames : 0 },
    shots: {
      fired: stats.shotsFired,
      serverReceived: serverStats.fireCalls,
      serverPassedChecks: serverStats.shootRays,
      accepted: serverStats.damaged,
      confirmedToClient: stats.hitsConfirmed,
      acceptRatio: stats.shotsFired ? serverStats.damaged / stats.shotsFired : 0,
      droppedBeforeHitTest: serverStats.fireCalls - serverStats.shootRays,
      rejectedByLagComp: serverStats.shootRays - serverStats.damaged,
    },
    serverRttEstimateMs: { mean: mean(stats.rttServerMs), max: max(stats.rttServerMs) },
    diag: stats.diag,
    serverRewindMs: { mean: mean(stats.rewindMs), p95: pct(stats.rewindMs, 0.95), max: max(stats.rewindMs) },
    link: { inRetransmitted: pipeIn.link.retransmitted, outRetransmitted: pipeOut.link.retransmitted, inSent: pipeIn.link.sent, outSent: pipeOut.link.sent },
    patches: stats.patches,
    otherMessages: Object.fromEntries(stats.unknownMsgs),
  };
  const text = JSON.stringify(result, null, 2);
  if (values.json) {
    fs.mkdirSync(path.dirname(path.resolve(values.json)), { recursive: true });
    fs.writeFileSync(values.json, text + "\n");
  }
  console.log(text);
  await room.leave();
} finally {
  await server.gracefullyShutdown(false);
}
process.exit(0);
