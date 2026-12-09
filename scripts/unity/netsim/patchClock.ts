// Bản TS của PatchClock của client Unity (apps/unity/Assets/Scripts/Net/NetInterp.cs) để harness thử đúng thuật toán của client.
// Bản web (apps/client/src/game/netInterp.ts, chỉ đọc) là chế độ LEGACY; chế độ FAST là bản mới của Unity (NetInterp.cs, `new PatchClock(true)`).
// Vector khoá C# ↔ TS cho FAST: `npx tsx scripts/unity/netsim/clockVector.ts` → Tests/EditMode/Net/netClockFast.json.
export interface ClockOptions {
  /** Hệ số kéo khi gói đến MUỘN hơn dự đoán (err > 0): có thể chỉ là một lần nghẽn, nên kéo chậm. */
  late: number;
  /** Hệ số kéo khi gói đến SỚM hơn dự đoán (err < 0): giờ đang chạy trước giờ thật (sau một đợt gói dồn cục), phải lùi nhanh. */
  early: number;
  /** |err| quá ngưỡng này (s) thì đặt thẳng về giờ đến. */
  snap: number;
}

/** Bản web cũ: kéo 10% mỗi gói, nhảy khi lệch > 0,25 s. */
export const LEGACY: ClockOptions = { late: 0.1, early: 0.1, snap: 0.25 };
/** Bản mới của Unity: gói sớm hơn dự đoán kéo 50% mỗi gói. */
export const FAST: ClockOptions = { late: 0.1, early: 0.5, snap: 0.25 };

export class PatchClock {
  time = -Infinity;
  interval = 0.05;
  private raw = -Infinity;
  count = 0;
  constructor(readonly o: ClockOptions = FAST) {}

  tick(now: number): number {
    const gap = now - this.raw;
    this.raw = now;
    this.count++;
    if (!Number.isFinite(this.time) || gap > 0.5) {
      this.time = now;
      return now;
    }
    if (gap > 0.005) this.interval += (Math.min(0.25, gap) - this.interval) * 0.05;
    const predicted = this.time + this.interval;
    const err = now - predicted;
    this.time = Math.abs(err) > this.o.snap ? now : predicted + err * (err > 0 ? this.o.late : this.o.early);
    return this.time;
  }
}
