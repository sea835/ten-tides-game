// Mô phỏng thuần (không server, giờ ảo) để so các cách chọn đồng hồ gói (PatchClock) và ước lượng rtt của server: nhanh, nhiều hạt giống,
// cùng mô hình mạng với headless.ts (LinkSim kiểu TCP). Không thay phép đo bot thật; dùng để chọn tham số rồi kiểm lại bằng headless.ts.
//   npx tsx ../../scripts/unity/netsim/clockSim.ts --profile p150 --seeds 40 --secs 60
import { parseArgs } from "node:util";
import { LinkSim, SimPipe, parseProfile } from "./linkSim.ts";
import { Track } from "../../../apps/client/src/game/netInterp.ts";
import { LAG_SLACK, LagComp } from "../../../apps/server/src/battle/lagComp.ts";
import { FAST, LEGACY, PatchClock, type ClockOptions } from "./patchClock.ts";

const { values } = parseArgs({
  args: process.argv.slice(2).filter((a) => a !== "--"),
  options: { profile: { type: "string", default: "p150" }, seeds: { type: "string", default: "40" }, secs: { type: "string", default: "60" }, slack: { type: "string", default: "ring" } },
});
const profile = parseProfile(values.profile!);
const SECS = Number(values.secs);
const FIXED_SLACK = values.slack === "ring" ? null : Number(values.slack);
const TARGET_R = 8;
const TARGET_SPEED = 5.6;
const targetAt = (t: number) => {
  const a = (TARGET_SPEED / TARGET_R) * t;
  return { x: TARGET_R * Math.cos(a), z: TARGET_R * Math.sin(a) };
};

type Msg = { k: "state"; s: number } | { k: "rtt"; t: number } | { k: "echo"; t: number } | { k: "move" } | { k: "fire"; claim: { x: number; z: number }; sentAt: number; seenS: number; claimT?: number };

export interface Variant {
  name: string;
  clock: ClockOptions;
  /** true: tin fire mang giờ bắn `t` (giờ server ước lượng từ gói rtt, như Net/ServerClock.cs) và server tua lại bằng `LagComp.rewindTime`. */
  fireT?: boolean;
}

/** Đồng hồ máy lệch so với server chừng này giây: giờ `t` khai phải không phụ thuộc số này (ServerClock chỉ dùng hiệu R − S). */
const CLIENT_OFFSET = 1234.5;
/** Số mẫu rtt giữ lại, như ServerClock.Samples. */
const SERVER_CLOCK_SAMPLES = 8;

export function simulate(variant: Variant, seed: number) {
  const down = new SimPipe<Msg>(new LinkSim(profile, seed, "reliable"));
  const up = new SimPipe<Msg>(new LinkSim(profile, (seed ^ 0x9e3779b9) >>> 0, "reliable"));
  const clock = new PatchClock(variant.clock);
  const track = new Track();
  const lag = new LagComp();
  let accepted = 0;
  let fired = 0;
  const FRAME = 1 / 60;
  let nextState = 0;
  let nextRtt = 0.5;
  let nextMove = 0;
  let nextShot = 5;
  const warm = 5;
  const rewinds: number[] = [];
  // ServerClock (Net/ServerClock.cs): min của (giờ máy lúc nhận gói rtt − giờ server lúc gửi) trên vài mẫu gần nhất.
  const offsets: number[] = [];
  const diag: { rw: number; need: number; down: number; up: number; ok: boolean }[] = [];
  for (let f = 0; f < warm + SECS; f += FRAME) {
    // server gửi (liên tục theo giờ ảo, trước khung hình này)
    while (nextState <= f) {
      const tp = targetAt(nextState);
      lag.record([["tgt", { x: tp.x, y: 0, z: tp.z, rotY: 0, crouching: false, prone: false }]], nextState * 1000);
      down.enqueue(nextState, { k: "state", s: nextState });
      nextState += 0.05;
    }
    while (nextRtt <= f) {
      down.enqueue(nextRtt, { k: "rtt", t: nextRtt });
      nextRtt += 1;
    }
    // client nhận (theo khung hình), rồi gửi
    down.drain(f, (m) => {
      if (m.k === "rtt") {
        offsets.push(f + CLIENT_OFFSET - m.t);
        if (offsets.length > SERVER_CLOCK_SAMPLES) offsets.shift();
      }
      if (m.k === "state") {
        const t = clock.tick(f);
        const p = targetAt(m.s);
        track.push(t, p.x, m.s, p.z, 0);
      } else if (m.k === "rtt") up.enqueue(f, { k: "echo", t: m.t });
    });
    while (nextMove <= f) {
      up.enqueue(nextMove, { k: "move" });
      nextMove += 1 / 15;
    }
    const out = { x: 0, y: 0, z: 0, rotY: 0 };
    if (f >= nextShot && track.sample(f - 0.1, out)) {
      nextShot = f + 0.25;
      const claimT = variant.fireT && offsets.length > 0 ? f + CLIENT_OFFSET - Math.min(...offsets) : undefined;
      up.enqueue(f, { k: "fire", claim: { x: out.x, z: out.z }, sentAt: f, seenS: out.y, claimT });
      if (f > warm) fired++;
    }
    // server nhận: xử lý theo đúng giờ tới của từng gói (giờ ảo của gói, không bị làm tròn theo khung hình)
    up.drain(f, (m, due) => {
      if (m.k === "echo") lag.noteRtt("me", (due - m.t) * 1000);
      else if (m.k === "fire") {
        // Có giờ khai `t`: tua lại theo lagComp.rewindTime (đã kẹp); không thì cách cũ `giờ nhận − rtt − LAG_INTERP`.
        const at = lag.rewindTime("me", due, m.claimT);
        const rw = due - at;
        const g = lag.poseAt("tgt", at) ?? targetAt(at);
        const miss = Math.hypot(g.x - m.claim.x, g.z - m.claim.z);
        const SLACK = FIXED_SLACK ?? (lag.poseAt("tgt", at) ? lag.slackAt("tgt", at) : LAG_SLACK);
        if (f > warm) {
          rewinds.push(rw);
          diag.push({ rw, need: due - m.seenS, down: m.sentAt - m.seenS, up: due - m.sentAt, ok: miss < SLACK });
          if (miss < SLACK) accepted++;
        }
      }
    });
  }
  return { accepted, fired, rewinds, diag };
}

const variants: Variant[] = [
  { name: "legacy", clock: LEGACY },
  { name: "fast", clock: FAST },
  { name: "fast+t", clock: FAST, fireT: true },
  { name: "legacy+t", clock: LEGACY, fireT: true },
];
for (const v of variants) {
  let a = 0;
  let n = 0;
  const rw: number[] = [];
  const dg: { rw: number; need: number; down: number; up: number; ok: boolean }[] = [];
  for (let s = 1; s <= Number(values.seeds); s++) {
    const r = simulate(v, s);
    a += r.accepted;
    n += r.fired;
    rw.push(...r.rewinds);
    dg.push(...r.diag);
  }
  const q = (xs: number[], ...ps: number[]) => { const a = [...xs].sort((x, y) => x - y); return ps.map((p) => (a[Math.min(a.length - 1, Math.floor(p * a.length))]! * 1000).toFixed(0)).join('/'); };
  console.log('  need-rw p5/25/50/75/95:', q(dg.map((d) => d.need - d.rw), 0.05, 0.25, 0.5, 0.75, 0.95), ' down(seen age) p5/50/95:', q(dg.map((d) => d.down), 0.05, 0.5, 0.95), ' up p5/50/95:', q(dg.map((d) => d.up), 0.05, 0.5, 0.95));
  rw.sort((x, y) => x - y);
  console.log(`${profile.name} ${v.name.padEnd(8)} nhận ${a}/${n} = ${((100 * a) / n).toFixed(1)}%  tua lại p50/p95/max ${[0.5, 0.95, 1].map((q) => (rw[Math.min(rw.length - 1, Math.floor(q * rw.length))]! * 1000).toFixed(0)).join("/")} ms`);
}
