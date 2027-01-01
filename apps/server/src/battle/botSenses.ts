// Giác quan và phản xạ của máy (bot): chỉ dùng những gì một người chơi thật cảm nhận được. Thuần (không đụng phòng) nên
// test được; bots.ts nối vào. Máy nghe ra HƯỚNG tiếng súng / tiếng bước (sai số tăng theo khoảng cách, giảm thanh thì
// càng sai), đạn vèo sát thì giật mình, nấp, rồi ngó ra bắn trả về phía ƯỚC LƯỢNG — không biết chỗ thật của kẻ bắn.

type Rand = () => number;

export const SENSE = {
  /** cos nửa góc nón nhìn: 0,5 = nón 120° trước mặt. Ngoài nón chỉ thấy khi sát bên (≤5 m). */
  cone: 0.5,
  /** Đạn bay cách máy ≤ chừng này (m) là "vèo sát": giật mình. */
  whiz: 3,
  /** Chạy ≤ chừng này (m) thì nghe tiếng bước; đi bộ chậm thì ngắn hơn. */
  steps: 15,
  /** Thời gian phản ứng khi vừa thấy địch (giây): người thật 250–600 ms. */
  react: { min: 0.25, span: 0.35 },
  /** Giật mình (khựng), nấp, ngó ra bắn trả (giây): [tối thiểu, dao động]. */
  freeze: [0.2, 0.2],
  hide: [1.2, 1.3],
  peek: [1.4, 1.2],
  /** Giãn cách tối thiểu giữa hai lần giật mình (giây). */
  cooldown: 2.5,
  /** cos nửa góc đang canh: 0,87 = ±30°. Địch hiện ra ngoài góc đó (hay lúc đang chạy, nạp đạn) là bất ngờ. */
  watch: 0.87,
  /** Bất ngờ thì phản ứng chậm thêm (giây): [tối thiểu, dao động]. */
  surprise: [0.3, 0.25],
} as const;

/**
 * Dò đạn: `first` là hệ số trúng của phát đầu ở xa hẳn (≥ `far` m), tăng dần qua `shots` phát tới `top`; trong `near` m
 * thì phát đầu đã bằng 1. Nghỉ bắn quá `forget` giây thì dò lại từ đầu.
 */
export const ZERO = { near: 15, far: 70, first: 0.3, top: 1.15, shots: 6, forget: 3 } as const;

/** Số ngẫu nhiên xấp xỉ chuẩn N(0,1) (cộng 4 số đều, đủ cho sai số giác quan). */
export function gauss(rand: Rand = Math.random): number {
  return (rand() + rand() + rand() + rand() - 2) * 1.732;
}

/**
 * Ước lượng chỗ nguồn tiếng động (sx, sz) từ chỗ người nghe (lx, lz): hướng lệch theo góc, khoảng cách lệch theo tỉ lệ,
 * cả hai tăng theo khoảng cách; giảm thanh (`quiet`) thì khó định hướng hơn (sai gấp đôi).
 */
export function estimateSource(lx: number, lz: number, sx: number, sz: number, quiet = false, rand: Rand = Math.random): { x: number; z: number } {
  const d = Math.hypot(sx - lx, sz - lz);
  const q = quiet ? 2 : 1;
  const a = Math.atan2(sx - lx, sz - lz) + gauss(rand) * (0.07 + 0.002 * d) * q;
  const r = Math.max(2, d * (1 + gauss(rand) * (0.12 + 0.003 * d) * q));
  return { x: lx + Math.sin(a) * r, z: lz + Math.cos(a) * r };
}

/** Thời gian phản ứng (giây) từ lúc thấy địch tới lúc bóp cò: 250–600 ms, bắn tỉa ngắm kỹ hơn một nhịp. */
export function reactDelay(sniper: boolean, rand: Rand = Math.random): number {
  return SENSE.react.min + rand() * SENSE.react.span + (sniper ? 0.15 : 0);
}

/** Phần trễ thêm khi bị bất ngờ: đang bận (chạy, nạp đạn), hay địch ở (dx, dz) nằm ngoài hướng đang canh (fx, fz). */
export function surpriseDelay(dx: number, dz: number, fx: number, fz: number, busy: boolean, rand: Rand = Math.random): number {
  if (!busy && (dx * fx + dz * fz) / (Math.hypot(dx, dz) || 1) >= SENSE.watch) return 0;
  return SENSE.surprise[0] + rand() * SENSE.surprise[1];
}

/** Hệ số trúng khi đã bắn `shots` phát vào mục tiêu ở cách d (m): phát đầu ở xa hay trượt, các phát sau chụm dần. */
export function zeroFactor(shots: number, d: number): number {
  const far = Math.max(0, Math.min(1, (d - ZERO.near) / (ZERO.far - ZERO.near)));
  const first = 1 - (1 - ZERO.first) * far;
  return first + (ZERO.top - first) * Math.min(1, shots / ZERO.shots);
}

/** Người ở (dx, dz) cách mình d (m) có trong nón nhìn hướng (fx, fz) không; sát bên (≤5 m) thì luôn thấy. */
export function inCone(dx: number, dz: number, fx: number, fz: number): boolean {
  const d = Math.hypot(dx, dz);
  return d <= 5 || (dx * fx + dz * fz) / d >= SENSE.cone;
}

/**
 * Nghe được tiếng bước của người ở cách d (m)? Đang di chuyển đứng thẳng: tới 15 m; ngồi, nằm, đứng yên thì không.
 * Xác suất giảm dần theo khoảng cách (mỗi lần dò), để không nghe rõ như nhìn.
 * shortcut: server không biết đang chạy hay đi bộ chậm (không có cờ chạy), nên coi mọi người đang đi đứng thẳng là chạy.
 */
export function hearsSteps(d: number, mover: { moving: boolean; crouching: boolean; prone: boolean }, rand: Rand = Math.random): boolean {
  if (!mover.moving || mover.crouching || mover.prone) return false;
  return d <= SENSE.steps && rand() < 1 - d / (SENSE.steps + 4);
}

/**
 * Hệ số tầm bị phát hiện của mục tiêu (nhân vào tầm nhìn): nằm, ngồi, đứng yên, mặc ghillie đều khó thấy; nằm / ngồi trong
 * cỏ cao còn khó hơn; ban đêm đứng yên thì khó hơn nữa.
 */
export function stealthOf(o: { prone: boolean; crouching: boolean; moving: boolean; ghillie: boolean; inGrass: boolean; night: boolean }): number {
  let k = (o.prone ? 0.45 : o.crouching ? 0.7 : 1) * (o.moving ? 1 : 0.8) * (o.ghillie ? 0.3 : 1);
  if (o.inGrass && (o.prone || o.crouching)) k *= 0.45;
  if (o.night && !o.moving) k *= 0.8;
  return k;
}

/** Phản xạ khi bị bắn / đạn vèo sát: khựng → nấp → ngó ra bắn trả về phía ước lượng (ex, ez). */
export interface Reflex {
  freeze: number;
  hide: number;
  peek: number;
  /** Chỗ ước lượng của kẻ bắn. */
  ex: number;
  ez: number;
  /** Lần giật mình gần nhất (giây trận). */
  at: number;
  /** Số loạt đã bắn trả trong lần ngó này. */
  shots: number;
}

export const newReflex = (): Reflex => ({ freeze: 0, hide: 0, peek: 0, ex: 0, ez: 0, at: -99, shots: 0 });

export type Phase = "" | "freeze" | "hide" | "peek";

export function phaseOf(r: Reflex): Phase {
  return r.freeze > 0 ? "freeze" : r.hide > 0 ? "hide" : r.peek > 0 ? "peek" : "";
}

/** Giật mình lúc `now` (giây trận) với chỗ ước lượng (ex, ez); false nếu vừa giật mình xong (chưa hết giãn cách). */
export function startle(r: Reflex, ex: number, ez: number, now: number, rand: Rand = Math.random): boolean {
  if (now - r.at < SENSE.cooldown) {
    // Đang trong nhịp phản ứng: chỉ cập nhật chỗ ước lượng nếu vẫn đang nấp / ngó.
    if (phaseOf(r)) [r.ex, r.ez] = [ex, ez];
    return false;
  }
  r.at = now;
  r.freeze = SENSE.freeze[0] + rand() * SENSE.freeze[1];
  r.hide = SENSE.hide[0] + rand() * SENSE.hide[1];
  r.peek = 0;
  r.shots = 0;
  [r.ex, r.ez] = [ex, ez];
  return true;
}

/** Tiến phản xạ `dt` giây: khựng xong thì nấp, nấp xong thì ngó ra. */
export function stepReflex(r: Reflex, dt: number, rand: Rand = Math.random): void {
  if (r.freeze > 0) r.freeze -= dt;
  else if (r.hide > 0) {
    r.hide -= dt;
    if (r.hide <= 0) r.peek = SENSE.peek[0] + rand() * SENSE.peek[1];
  } else if (r.peek > 0) r.peek -= dt;
}

/** Có đồng đội (khác `me`, còn sống) trong `r` m quanh điểm (x, z) không: để khỏi ném lựu đạn / nổ lên đầu đồng đội. */
export function mateWithin(players: Iterable<{ x: number; z: number; alive: boolean; team: string }>, me: { team: string }, self: unknown, x: number, z: number, r: number): boolean {
  if (!me.team) return false;
  for (const q of players) {
    if (q === self || !q.alive || q.team !== me.team) continue;
    if (Math.hypot(q.x - x, q.z - z) < r) return true;
  }
  return false;
}
