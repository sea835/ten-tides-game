import type { BattleMap } from "@tentides/content";

// Bản đồ nguy hiểm mỗi đội (máy dùng để tìm đường, chọn chỗ): lưới ô 6 m. Chỗ đồng đội gục +1, dọc đường đạn từ nạn
// nhân tới kẻ bắn +0,5, chỗ thấy địch / ống nhòm đánh dấu +0,3; phai ×0,97 mỗi giây (nửa đời ~23 s). Mỗi đội chỉ đọc
// bản đồ của đội mình (không "xuyên tường"). Kèm lưới "bãi trống" tĩnh (tính lười): xa vật che thì đắt hơn, sát tường /
// rừng thì rẻ hơn.

export const DANGER_CELL = 6;
/** Hệ số phai mỗi giây. */
export const DANGER_FADE = 0.97;
/** Trần mỗi ô (cả chục máy cùng thấy một chỗ không đẩy nó lên vô hạn). */
const CAP = 4;

export class DangerMap {
  readonly n: number;
  readonly v: Float32Array;
  constructor(private readonly half: number) {
    this.n = Math.ceil((half * 2) / DANGER_CELL);
    this.v = new Float32Array(this.n * this.n);
  }

  private idx(x: number, z: number): number {
    const i = Math.floor((x + this.half) / DANGER_CELL);
    const j = Math.floor((z + this.half) / DANGER_CELL);
    return i < 0 || j < 0 || i >= this.n || j >= this.n ? -1 : j * this.n + i;
  }

  at(x: number, z: number): number {
    const k = this.idx(x, z);
    return k < 0 ? 0 : this.v[k]!;
  }

  add(x: number, z: number, amt: number) {
    const k = this.idx(x, z);
    if (k >= 0) this.v[k] = Math.min(CAP, this.v[k]! + amt);
  }

  /** Cộng `amt` vào mọi ô dọc đoạn A→B (mỗi ô một lần). */
  line(ax: number, az: number, bx: number, bz: number, amt: number) {
    const steps = Math.max(1, Math.ceil(Math.hypot(bx - ax, bz - az) / (DANGER_CELL * 0.5)));
    let last = -1;
    for (let s = 0; s <= steps; s++) {
      const k = this.idx(ax + ((bx - ax) * s) / steps, az + ((bz - az) * s) / steps);
      if (k < 0 || k === last) continue;
      last = k;
      this.v[k] = Math.min(CAP, this.v[k]! + amt);
    }
  }

  /** Nguy hiểm lớn nhất dọc đoạn A→B. */
  lineMax(ax: number, az: number, bx: number, bz: number): number {
    const steps = Math.max(1, Math.ceil(Math.hypot(bx - ax, bz - az) / DANGER_CELL));
    let m = 0;
    for (let s = 0; s <= steps; s++) m = Math.max(m, this.at(ax + ((bx - ax) * s) / steps, az + ((bz - az) * s) / steps));
    return m;
  }

  /** Phai theo thời gian (giây). */
  fade(dt: number) {
    const k = DANGER_FADE ** dt;
    const v = this.v;
    for (let i = 0; i < v.length; i++) if (v[i]) v[i] = v[i]! < 0.02 ? 0 : v[i]! * k;
  }
}

/** Khoá ô lưới khối (khớp `cellKey` của content). */
const key = (gx: number, gz: number) => (gx + 32768) * 65536 + (gz + 32768);

/**
 * Lưới "bãi trống" tĩnh (ô 6 m, tính lười): khoảng cách tới vật che gần nhất (tường, nhà, bao cát cao ≥0,7 m, thân
 * cây). Xa hơn 25 m là bãi trống (đi qua đắt ×1,4), sát vật che dưới 5 m thì rẻ (×0,8).
 */
export class Openness {
  private readonly n: number;
  private readonly half: number;
  private readonly f: Float32Array;
  private trees: Map<number, number[]> | null = null;
  constructor(private readonly map: BattleMap) {
    this.half = map.half ?? 240;
    this.n = Math.ceil((this.half * 2) / DANGER_CELL);
    this.f = new Float32Array(this.n * this.n).fill(NaN);
  }

  /** Khoảng cách (m, tối đa 30) từ (x, z) tới vật che gần nhất. */
  coverDist(x: number, z: number): number {
    const index = this.map.index;
    let best = 30;
    const c = index.cell;
    const r = Math.ceil(30 / c);
    const gx = Math.floor(x / c);
    const gz = Math.floor(z / c);
    for (let i = gx - r; i <= gx + r; i++)
      for (let j = gz - r; j <= gz + r; j++) {
        const list = index.grid.get(key(i, j));
        if (!list) continue;
        for (const b of list) {
          if (index.dead?.[b]) continue;
          const box = index.boxes[b]!;
          if (box.h < 0.7 || box.deck) continue;
          const d = Math.hypot(box.x - x, box.z - z) - Math.max(box.w, box.d) / 2;
          if (d < best) best = Math.max(0, d);
        }
      }
    if (!this.trees) {
      this.trees = new Map();
      this.map.world.trees.forEach((t, i) => {
        const k = key(Math.floor(t.x / 10), Math.floor(t.z / 10));
        const l = this.trees!.get(k);
        if (l) l.push(i);
        else this.trees!.set(k, [i]);
      });
    }
    const tx = Math.floor(x / 10);
    const tz = Math.floor(z / 10);
    for (let i = tx - 3; i <= tx + 3; i++)
      for (let j = tz - 3; j <= tz + 3; j++)
        for (const t of this.trees.get(key(i, j)) ?? []) {
          if (this.map.treeDead?.[t]) continue;
          const tr = this.map.world.trees[t]!;
          best = Math.min(best, Math.hypot(tr.x - x, tr.z - z));
        }
    return best;
  }

  /** Khoảng cách tới vật che gần nhất, tính một lần cho mỗi ô. */
  dist(x: number, z: number): number {
    const i = Math.floor((x + this.half) / DANGER_CELL);
    const j = Math.floor((z + this.half) / DANGER_CELL);
    if (i < 0 || j < 0 || i >= this.n || j >= this.n) return NaN;
    const k = j * this.n + i;
    let v = this.f[k]!;
    if (Number.isNaN(v)) v = this.f[k] = this.coverDist(-this.half + (i + 0.5) * DANGER_CELL, -this.half + (j + 0.5) * DANGER_CELL);
    return v;
  }

  /** Hệ số chi phí đi qua ô chứa (x, z): 1,4 bãi trống, 0,8 sát vật che, 1 còn lại. */
  at(x: number, z: number): number {
    const d = this.dist(x, z);
    return d > 25 ? 1.4 : d < 5 ? 0.8 : 1;
  }
}
