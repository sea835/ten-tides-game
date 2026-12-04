// Ngã khi chết: hình nộm verlet 13 điểm (đầu, cổ, hông, hai vai, hai bàn tay, hai khớp hông, hai gối, hai cổ chân)
// rơi theo trọng lực, kẹp trên mặt đất (một mặt phẳng dò dưới hông), có ma sát. Thân là khối cứng (giằng chéo), đùi và
// cẳng chân dài cố định, tay là dây (co được, không dãn quá tầm). Phần toán thuần, Character.tsx đọc điểm ra để dựng
// dáng nhân vật đầy đủ. Số xác mô phỏng cùng lúc có hạn (trận 100 người): hết chỗ thì giải ngay một lượt cho nằm yên.

export const HEAD = 0;
export const NECK = 1;
export const PELVIS = 2;
export const SH_L = 3;
export const SH_R = 4;
export const HAND_L = 5;
export const HAND_R = 6;
export const HIP_L = 7;
export const HIP_R = 8;
export const KNEE_L = 9;
export const KNEE_R = 10;
export const FOOT_L = 11;
export const FOOT_R = 12;
export const POINTS = 13;

/** Bán kính va chạm đất từng điểm (m). */
const RADIUS = [0.11, 0.09, 0.1, 0.07, 0.07, 0.04, 0.04, 0.08, 0.08, 0.06, 0.06, 0.05, 0.05];
const GRAVITY = 9.8;

/** Ràng buộc: hai điểm, độ dài nghỉ, kiểu (0 cứng, 1 chỉ không cho dãn quá, 2 chỉ không cho co quá). */
type Link = [number, number, number, 0 | 1 | 2];

export interface Ragdoll {
  p: Float64Array;
  q: Float64Array;
  links: Link[];
  /** Mặt đất: một điểm trên mặt và pháp tuyến đơn vị. */
  ground: { x: number; y: number; z: number; nx: number; ny: number; nz: number };
  /** Đã nằm yên bao lâu (giây); nằm yên đủ lâu thì thôi mô phỏng. */
  still: number;
  sleeping: boolean;
  /** Đang giữ một chỗ mô phỏng (trả lại khi ngủ hay khi bỏ). */
  slot: boolean;
}

/** Tầm vóc dùng để dựng ràng buộc (khớp với Character.tsx). */
export interface Build {
  thigh: number;
  shin: number;
  arm: number;
}

/** Số xác mô phỏng cùng lúc tối đa. */
export const MAX_SIMS = 8;
let sims = 0;

/** Số xác đang mô phỏng (cho kiểm thử, gỡ lỗi). */
export function activeSims(): number {
  return sims;
}

const d3 = (p: Float64Array, i: number, j: number) => Math.hypot(p[i * 3]! - p[j * 3]!, p[i * 3 + 1]! - p[j * 3 + 1]!, p[i * 3 + 2]! - p[j * 3 + 2]!);

/**
 * Dựng hình nộm từ vị trí 13 điểm lúc chết (`pts`, thế giới) và vận tốc ban đầu (m/s). Thân cứng giữ đúng hình lúc
 * chết; chân giữ dài đùi / cẳng chân thật. `ground` là mặt đất ban đầu.
 */
export function makeRagdoll(pts: ArrayLike<number>, vx: number, vy: number, vz: number, build: Build, ground: Ragdoll["ground"], dt = 1 / 60): Ragdoll {
  const p = Float64Array.from(pts);
  const q = new Float64Array(p.length);
  for (let i = 0; i < POINTS; i++) {
    q[i * 3] = p[i * 3]! - vx * dt;
    q[i * 3 + 1] = p[i * 3 + 1]! - vy * dt;
    q[i * 3 + 2] = p[i * 3 + 2]! - vz * dt;
  }
  const links: Link[] = [];
  const rigid = [NECK, PELVIS, SH_L, SH_R, HIP_L, HIP_R];
  for (let a = 0; a < rigid.length; a++) for (let b = a + 1; b < rigid.length; b++) links.push([rigid[a]!, rigid[b]!, d3(p, rigid[a]!, rigid[b]!), 0]);
  for (const s of [NECK, SH_L, SH_R]) links.push([HEAD, s, d3(p, HEAD, s), 0]);
  links.push([HIP_L, KNEE_L, build.thigh, 0], [HIP_R, KNEE_R, build.thigh, 0], [KNEE_L, FOOT_L, build.shin, 0], [KNEE_R, FOOT_R, build.shin, 0]);
  // Gối không gập hẳn (gót không chạm mông), tay không dãn quá tầm, hai gối không xuyên qua nhau.
  links.push([HIP_L, FOOT_L, 0.45, 2], [HIP_R, FOOT_R, 0.45, 2], [KNEE_L, KNEE_R, 0.14, 2], [FOOT_L, FOOT_R, 0.1, 2]);
  links.push([SH_L, HAND_L, build.arm, 1], [SH_R, HAND_R, build.arm, 1], [SH_L, HAND_L, 0.22, 2], [SH_R, HAND_R, 0.22, 2]);
  // Tay không xuyên vào thân (bàn tay cách hông, cổ một chút).
  links.push([HAND_L, PELVIS, 0.16, 2], [HAND_R, PELVIS, 0.16, 2], [HAND_L, NECK, 0.14, 2], [HAND_R, NECK, 0.14, 2]);
  return { p, q, links, ground: { ...ground }, still: 0, sleeping: false, slot: false };
}

/** Xin một chỗ mô phỏng; hết chỗ thì trả false. */
export function acquireSim(r: Ragdoll): boolean {
  if (r.slot) return true;
  if (sims >= MAX_SIMS) return false;
  sims++;
  r.slot = true;
  return true;
}

/** Trả chỗ mô phỏng (xác nằm yên, hồi sinh, hay bỏ nhân vật). */
export function releaseSim(r: Ragdoll): void {
  if (!r.slot) return;
  sims--;
  r.slot = false;
}

/** Một bước mô phỏng `dt` giây. Nằm yên đủ lâu thì ngủ (trả chỗ). */
export function stepRagdoll(r: Ragdoll, dt: number): void {
  if (r.sleeping || dt <= 0) return;
  const { p, q, links, ground: g } = r;
  const h = Math.min(dt, 1 / 30);
  let moved = 0;
  // Verlet: giữ quán tính, cản không khí nhẹ, trọng lực.
  for (let i = 0; i < POINTS * 3; i += 3) {
    for (let k = 0; k < 3; k++) {
      const v = (p[i + k]! - q[i + k]!) * 0.985;
      q[i + k] = p[i + k]!;
      p[i + k] = p[i + k]! + v - (k === 1 ? GRAVITY * h * h : 0);
    }
  }
  for (let it = 0; it < 8; it++) {
    for (const [a, b, rest, kind] of links) {
      const ax = a * 3;
      const bx = b * 3;
      const dx = p[bx]! - p[ax]!;
      const dy = p[bx + 1]! - p[ax + 1]!;
      const dz = p[bx + 2]! - p[ax + 2]!;
      const d = Math.hypot(dx, dy, dz) || 1e-6;
      if ((kind === 1 && d <= rest) || (kind === 2 && d >= rest)) continue;
      const k = (0.5 * (d - rest)) / d;
      p[ax] = p[ax]! + dx * k;
      p[ax + 1] = p[ax + 1]! + dy * k;
      p[ax + 2] = p[ax + 2]! + dz * k;
      p[bx] = p[bx]! - dx * k;
      p[bx + 1] = p[bx + 1]! - dy * k;
      p[bx + 2] = p[bx + 2]! - dz * k;
    }
    // Kẹp trên mặt đất; điểm chạm đất chịu ma sát (kéo vị trí cũ theo cho vận tốc ngang giảm mạnh).
    for (let i = 0; i < POINTS; i++) {
      const o = i * 3;
      const pen = RADIUS[i]! - ((p[o]! - g.x) * g.nx + (p[o + 1]! - g.y) * g.ny + (p[o + 2]! - g.z) * g.nz);
      if (pen <= 0) continue;
      p[o] = p[o]! + g.nx * pen;
      p[o + 1] = p[o + 1]! + g.ny * pen;
      p[o + 2] = p[o + 2]! + g.nz * pen;
      for (let k = 0; k < 3; k++) q[o + k] = q[o + k]! + (p[o + k]! - q[o + k]!) * 0.35;
    }
  }
  for (let i = 0; i < POINTS * 3; i++) moved = Math.max(moved, Math.abs(p[i]! - q[i]!));
  r.still = moved / h < 0.05 ? r.still + h : 0;
  if (r.still > 0.4) {
    r.sleeping = true;
    releaseSim(r);
  }
}

/** Giải ngay cho xác nằm yên (hết chỗ mô phỏng, hay dựng lại nhân vật khi đã chết từ trước). */
export function settleRagdoll(r: Ragdoll, maxSteps = 240): void {
  for (let i = 0; i < maxSteps && !r.sleeping; i++) stepRagdoll(r, 1 / 30);
  r.sleeping = true;
  releaseSim(r);
}
