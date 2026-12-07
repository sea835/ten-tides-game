// Nhịp chân chung cho mọi thứ đi theo bước: thân nhân vật (Character), lính xa (FarCrowd), nhún camera và tiếng bước
// chân (LocalPlayer, RemotePlayers), lắc súng (ViewModel). Quy ước pha: mỗi bước (một chân chạm đất) là π radian, nên
// tốc độ pha = π × nhịp. Sải (m/bước) × nhịp (bước/giây) = tốc độ: chân không lướt trên đất.
// Phần toán thuần, không đụng three, để kiểm thử được.

export type GaitMode = "stand" | "crouch" | "prone";

/**
 * Mốc nhịp khi đứng: tốc độ (m/s) → nhịp (bước/giây). Người thật: đi 1,4 m/s 115 bước/phút (sải 0,73 m); chạy 5,5 m/s
 * 175 bước/phút (1,9 m); nước rút 8,6 m/s 195 bước/phút (2,65 m). Nhanh hơn (đảo hoang, adrenaline) nhịp tăng chậm, sải dài ra.
 */
const SPEEDS = [0, 1.4, 5.5, 8.6, 16];
const CADENCE = [1.3, 115 / 60, 175 / 60, 195 / 60, 3.6];
/** Biên độ vung đùi (rad, nửa biên độ) ở các mốc tốc độ trên: đi bước nhỏ, chạy vung rộng. */
const SWING = [0.1, 0.36, 0.6, 0.72, 0.8];
/** Phần chu kỳ một chân chạm đất (duty): đi > 0,5 (có lúc hai chân cùng chạm), chạy < 0,5 (có lúc bay). */
const DUTY = [0.66, 0.62, 0.29, 0.17, 0.12];

function table(ys: readonly number[], v: number): number {
  const s = Math.max(0, v);
  for (let i = 1; i < SPEEDS.length; i++) {
    if (s <= SPEEDS[i]!) {
      const k = (s - SPEEDS[i - 1]!) / (SPEEDS[i]! - SPEEDS[i - 1]!);
      return ys[i - 1]! + (ys[i]! - ys[i - 1]!) * k;
    }
  }
  return ys[ys.length - 1]!;
}

/** Ngồi xổm: sải ngắn hơn đứng chừng này lần (bước khom, nhịp nhanh hơn). */
const CROUCH_STRIDE = 0.8;

/** Nhịp bước (bước/giây) ở tốc độ `v` (m/s). */
export function cadence(v: number, mode: GaitMode = "stand"): number {
  if (mode === "prone") {
    // Bò: mỗi nhịp tay chân đẩy người đi chừng 0,42–0,55 m.
    const s = Math.max(0, v);
    return Math.max(0.6, s / (0.42 + 0.1 * s));
  }
  const c = table(CADENCE, v);
  return mode === "crouch" ? c / CROUCH_STRIDE : c;
}

/** Sải (m mỗi bước) ở tốc độ `v`: sải × nhịp = v. */
export function strideLen(v: number, mode: GaitMode = "stand"): number {
  return Math.max(0, v) / cadence(v, mode);
}

/** Tốc độ pha (rad/giây): π mỗi bước. */
export function phaseRate(v: number, mode: GaitMode = "stand"): number {
  return Math.PI * cadence(v, mode);
}

/** Biên độ vung đùi (rad) cho dáng đi đơn giản (lính xa). */
export function swingAmp(v: number): number {
  return table(SWING, v);
}

/** Phần chu kỳ một chân chạm đất (0–1). */
export function duty(v: number, mode: GaitMode = "stand"): number {
  return mode === "crouch" ? Math.min(0.7, table(DUTY, v) + 0.12) : table(DUTY, v);
}

/** Đi (0) hay chạy (1): chuyển trong khoảng 2–3,2 m/s (người thật đổi dáng quanh 2,1 m/s). */
export function runBlend(v: number): number {
  const t = Math.min(1, Math.max(0, (v - 2) / 1.2));
  return t * t * (3 - 2 * t);
}

/**
 * Hướng đi so với hướng mặt: 0 tiến, ±π/2 sang ngang (dương là sang trái nhân vật, tức +x cục bộ), ±π lùi.
 * (lx, lz) là vận tốc trong khung nhân vật (z ra trước).
 */
export function moveAngle(lx: number, lz: number): number {
  return Math.atan2(lx, lz);
}

/** Gấp góc về [−π/2, π/2] (lùi chéo thì hông xoay theo hướng ngược lại, không vặn người ra sau). */
export function foldAngle(a: number): number {
  const w = Math.atan2(Math.sin(a), Math.cos(a));
  return w > Math.PI / 2 ? w - Math.PI : w < -Math.PI / 2 ? w + Math.PI : w;
}

/**
 * Quãng một bàn chân lướt dưới hông trong lúc chạm đất (m): đúng bằng quãng thân đi được trong lúc ấy, nên chân trụ
 * đứng yên trên đất.
 */
export function contactLen(v: number, mode: GaitMode = "stand"): number {
  return duty(v, mode) * 2 * strideLen(v, mode);
}

/** Kết quả quỹ đạo bàn chân (dùng lại, không cấp phát mỗi khung hình). */
export interface FootPath {
  /** Cổ chân trước / sau hông theo hướng đi (m). */
  z: number;
  /** Nhấc cổ chân khỏi đất (m): lúc vung chân, và gót kiễng lúc sắp rời đất. */
  lift: number;
  /** Bàn chân gập (rad, dương là mũi chúc xuống): kiễng gót lúc đẩy, ngóc mũi lúc gót chạm. */
  toe: number;
  /** Đang chạm đất. */
  stance: boolean;
  /** Đã đi được bao nhiêu phần của pha hiện tại (chạm đất hay vung), 0–1. */
  k: number;
}

/** Cổ chân tới khớp ngón (m): kiễng gót thì bàn chân xoay quanh điểm này, mũi giày ghim trên đất. */
export const FOOT_TOE = 0.15;
/** Góc kiễng gót lớn nhất lúc mũi chân rời đất (rad), theo quãng chạm đất. */
const heelUp = (len: number) => Math.min(0.9, len);

/** Phần trước hông của quãng chạm đất: gót chạm gần hông hơn chỗ mũi rời đất (phần sau do kiễng gót bù). */
const FRONT = 0.36;

/**
 * Quỹ đạo cổ chân trong chu kỳ một chân `u` (0–1, 0 là gót chạm đất): chạm đất thì lùi đều đúng quãng `len` (trụ
 * yên trên đất), rồi nhấc lên vung về trước cao `lift` (chạy thì gót đá lên sớm, gần mông).
 */
export function footPath(u: number, len: number, dutyK: number, lift: number, run: number, out: FootPath): FootPath {
  const f = u - Math.floor(u);
  if (f < dutyK) {
    const s = f / dutyK;
    // Cuối pha chạm đất thì kiễng gót: bàn chân xoay quanh khớp ngón (mũi giày ghim đất), cổ chân nhấc lên và nhích
    // về phía mũi. Đầu pha thì gót chạm, mũi ngóc lên.
    const ang = (s > 0.55 ? ((s - 0.55) / 0.45) ** 2 : 0) * heelUp(len);
    out.z = len * (FRONT - s) + FOOT_TOE * (1 - Math.cos(ang));
    out.stance = true;
    out.k = s;
    out.lift = FOOT_TOE * Math.sin(ang);
    out.toe = ang - (s < 0.15 ? (1 - s / 0.15) * 0.25 * (1 - run) : 0);
    return out;
  }
  const s = (f - dutyK) / (1 - dutyK);
  // Vung: từ chỗ mũi chân rời đất về chỗ gót chạm tới, êm hai đầu; chạy thì vung ra trước muộn hơn (gót đá lên trước).
  const a0 = heelUp(len);
  const z0 = len * (FRONT - 1) + FOOT_TOE * (1 - Math.cos(a0));
  const sz = s ** (1 + 0.6 * run);
  out.z = z0 + (len * FRONT - z0) * sz * sz * (3 - 2 * sz);
  out.stance = false;
  out.k = s;
  const top = Math.sin(Math.PI * s ** (1 - 0.35 * run));
  out.lift = FOOT_TOE * Math.sin(a0) * (1 - s) ** 2 + lift * top;
  out.toe = a0 * (1 - s) ** 2 - 0.25 * s * s * (1 - run);
  return out;
}

/** Độ nhấc chân khi vung (m): đi nhấc thấp, chạy gót đá lên cao. */
export function liftHeight(v: number, mode: GaitMode = "stand"): number {
  const r = runBlend(v);
  return (mode === "crouch" ? 0.07 : 0.08) + r * Math.min(0.28, 0.035 * v);
}

// ---------------------------------------------------------------------------- đứng yên tự nhiên

/**
 * Dồn trọng tâm khi đứng yên, −1 (dồn hết sang chân phải) … 1 (chân trái): người thật đứng lì trên một chân một lúc
 * rồi mới chuyển sang chân kia, không lắc đều như con lắc. Hai sóng chu kỳ lệch nhau (7,5 s và 11,3 s) cho nhịp không
 * lặp lại, qua tanh để dừng lâu ở hai đầu và chuyển nhanh ở giữa. `t` giây, đã cộng lệch pha riêng từng người.
 */
export function weightShift(t: number): number {
  const raw = Math.sin((t * Math.PI * 2) / 7.5) + 0.5 * Math.sin((t * Math.PI * 2) / 11.3 + 1);
  return Math.tanh(2.2 * raw) / Math.tanh(2.2 * 1.5);
}

/** Lắc nhẹ không đều (−1…1) cho đầu, thân khi đứng yên: tổng hai sóng chu kỳ lệch nhau. */
export function idleNoise(t: number, period: number): number {
  return 0.65 * Math.sin((t * Math.PI * 2) / period) + 0.35 * Math.sin((t * Math.PI * 2) / (period * 0.53) + 2.1);
}

// ---------------------------------------------------------------------------- quay tại chỗ có bước

/** Vùng chết: thân trên quay quá chừng này so với hai bàn chân thì nhấc chân bước xoay theo. */
export const TURN_DEADZONE = (50 * Math.PI) / 180;
/** Một lượt bước xoay kéo dài chừng này (giây): nhấc chân này rồi chân kia. */
export const TURN_TIME = 0.42;

/** Trạng thái hai bàn chân khi đứng yên: hướng chân (rad), đang bước xoay (thời gian đã bước, −1 là đứng yên). */
export interface TurnState {
  feet: number;
  from: number;
  t: number;
}

/** Trạng thái mới, chân nhìn cùng hướng thân. */
export function turnState(yaw: number): TurnState {
  return { feet: yaw, from: yaw, t: -1 };
}

/**
 * Cập nhật hướng chân: đang đi thì chân theo thân; đứng yên mà thân quay lệch quá vùng chết thì bước xoay về đúng hướng
 * thân trong TURN_TIME. Trả độ lệch chân so với thân (rad, để xoay hông ngược lại) và độ nhấc chân 0–1 (dương là chân
 * trái, âm là chân phải).
 */
export function updateTurn(s: TurnState, yaw: number, moving: boolean, dt: number, out: { offset: number; step: number }): { offset: number; step: number } {
  const diff = (a: number, b: number) => Math.atan2(Math.sin(a - b), Math.cos(a - b));
  out.step = 0;
  if (moving) {
    s.feet = yaw;
    s.t = -1;
  } else if (s.t >= 0) {
    s.t += dt;
    const k = Math.min(1, s.t / TURN_TIME);
    const e = k * k * (3 - 2 * k);
    s.feet = s.from + diff(yaw, s.from) * e;
    // Nửa đầu nhấc chân bên phía quay tới, nửa sau chân kia.
    const side = diff(yaw, s.from) > 0 ? 1 : -1;
    out.step = k < 0.5 ? side * Math.sin(Math.PI * k * 2) : -side * Math.sin(Math.PI * (k - 0.5) * 2);
    if (k >= 1) s.t = -1;
  } else if (Math.abs(diff(yaw, s.feet)) > TURN_DEADZONE) {
    s.from = s.feet;
    s.t = 0;
  }
  // Quay quá nhanh (giật chuột) thì chân không kịp: không để hông lệch quá vùng chết thêm chút.
  let off = diff(s.feet, yaw);
  const lim = TURN_DEADZONE * 1.3;
  if (Math.abs(off) > lim) {
    off = Math.sign(off) * lim;
    s.feet = yaw + off;
  }
  out.offset = off;
  return out;
}

// ---------------------------------------------------------------------------- lò xo (giật khi trúng đạn)

/** Lò xo tắt dần một chiều: x đuổi về 0, kick bằng cách cộng vào v. Bán định (bước nửa ẩn) nên ổn định với dt lớn. */
export function springStep(s: { x: number; v: number }, dt: number, stiff = 160, damp = 16): void {
  s.v += (-stiff * s.x - damp * s.v) * dt;
  s.x += s.v * dt;
}
