// Bộ giả lập một hướng đường truyền (trễ + jitter + mất gói). BẢN TS TƯƠNG ĐƯƠNG của
// apps/unity/Assets/Scripts/Net/Sim/NetLinkSim.cs (cùng RNG mulberry32, cùng thứ tự rút số): vector
// apps/unity/Assets/Tests/EditMode/Net/Sim/netsimVector.json (sinh bằng vector.ts) khoá hai bản khớp nhau.
// Dùng bởi headless.ts để chạy bot thật qua mạng xấu giả lập.

export type LossMode = "reliable" | "datagram";

export interface NetSimProfile {
  name: string;
  /** RTT (ms): trễ đi cộng trễ về; mỗi hướng RTT/2. */
  rttMs: number;
  /** Jitter (ms) mỗi hướng, đều ±. */
  jitterMs: number;
  /** Tỉ lệ mất gói mỗi hướng (%). */
  lossPercent: number;
}

/** RTO tối thiểu khi gói mất (Linux 200 ms). */
export const MIN_RETRANSMIT_SECONDS = 0.2;
export const MAX_RETRIES = 4;

// Khớp NetSimProfile.cs (Off, P50, P100, P150, P200, P200Loss5).
export const PRESETS: readonly NetSimProfile[] = [
  { name: "off", rttMs: 0, jitterMs: 0, lossPercent: 0 },
  { name: "p50", rttMs: 50, jitterMs: 5, lossPercent: 0 },
  { name: "p100", rttMs: 100, jitterMs: 10, lossPercent: 1 },
  { name: "p150", rttMs: 150, jitterMs: 15, lossPercent: 2 },
  { name: "p200", rttMs: 200, jitterMs: 30, lossPercent: 3 },
  { name: "p200l5", rttMs: 200, jitterMs: 50, lossPercent: 5 },
];

/** "p150" hoặc "RTT[/jitter[/mất%]]" (vd "150/20/2"). */
export function parseProfile(text: string): NetSimProfile {
  const t = text.trim();
  const preset = PRESETS.find((p) => p.name.toLowerCase() === t.toLowerCase());
  if (preset) return preset;
  const nums = t.split(/[/,]/).filter(Boolean).map(Number);
  if (nums.length < 1 || nums.length > 3 || nums.some((n) => !Number.isFinite(n) || n < 0)) throw new Error(`Mức mạng không hợp lệ: "${text}"`);
  return { name: `${nums[0]}/${nums[1] ?? 0}/${nums[2] ?? 0}`, rttMs: nums[0]!, jitterMs: nums[1] ?? 0, lossPercent: nums[2] ?? 0 };
}

const oneWaySeconds = (p: NetSimProfile) => p.rttMs / 2000;
const jitterSeconds = (p: NetSimProfile) => p.jitterMs / 1000;
const lossProbability = (p: NetSimProfile) => p.lossPercent / 100;
const retransmitSeconds = (p: NetSimProfile) => Math.max(MIN_RETRANSMIT_SECONDS, p.rttMs / 1000);

export class LinkSim {
  private state: number;
  private lastDelivery = Number.NEGATIVE_INFINITY;
  sent = 0;
  dropped = 0;
  /** Số gói mất rồi gửi lại (reliable). */
  retransmitted = 0;
  extraDelaySum = 0;

  constructor(
    private readonly profile: NetSimProfile,
    seed: number,
    private readonly mode: LossMode = "reliable",
  ) {
    this.state = seed >>> 0;
  }

  /** Số ngẫu nhiên [0,1) kiểu mulberry32. */
  nextUnit(): number {
    this.state = (this.state + 0x6d2b79f5) >>> 0;
    const a = this.state;
    let t = Math.imul(a ^ (a >>> 15), a | 1) >>> 0;
    t = ((t + Math.imul(t ^ (t >>> 7), t | 61)) ^ t) >>> 0;
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  }

  /** Giờ tới (giây) của gói gửi lúc `sendTime`; null nếu mất (chỉ datagram). */
  schedule(sendTime: number): number | null {
    this.sent++;
    const p = this.profile;
    const jitter = jitterSeconds(p) * (2 * this.nextUnit() - 1);
    const delay = Math.max(0, oneWaySeconds(p) + jitter);
    const loss = lossProbability(p);

    if (this.mode === "datagram") {
      if (loss > 0 && this.nextUnit() < loss) {
        this.dropped++;
        return null;
      }
      return sendTime + delay;
    }

    let extra = 0;
    if (loss > 0) {
      let rto = retransmitSeconds(p);
      let tries = 0;
      while (tries < MAX_RETRIES && this.nextUnit() < loss) {
        extra += rto;
        rto *= 2;
        tries++;
      }
      if (tries > 0) this.retransmitted++;
    }

    let at = sendTime + delay + extra;
    if (at < this.lastDelivery) at = this.lastDelivery;
    this.lastDelivery = at;
    this.extraDelaySum += at - (sendTime + delay);
    return at;
  }
}

/** Hàng đợi giao gói theo giờ tới (đồng hồ truyền vào, giây). Gói tới cùng lúc giữ thứ tự gửi. */
export class SimPipe<T> {
  private items: { due: number; seq: number; item: T }[] = [];
  private seq = 0;
  constructor(readonly link: LinkSim) {}

  get length() {
    return this.items.length;
  }

  enqueue(now: number, item: T): boolean {
    const due = this.link.schedule(now);
    if (due === null) return false;
    const e = { due, seq: this.seq++, item };
    let i = this.items.length;
    while (i > 0 && this.items[i - 1]!.due > due) i--;
    this.items.splice(i, 0, e);
    return true;
  }

  drain(now: number, deliver: (item: T, due: number) => void): number {
    let n = 0;
    while (this.items.length > 0 && this.items[0]!.due <= now) {
      const e = this.items.shift()!;
      n++;
      deliver(e.item, e.due);
    }
    return n;
  }
}
