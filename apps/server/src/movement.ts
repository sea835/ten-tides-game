import { MAP_HALF_SIZE, heightAt as islandHeightAt } from "@tentides/content";
import { GAIT, MAX_RUN_SPEED, MAX_SPEED_BOOST, type MoveMessage } from "@tentides/protocol";

export interface Position {
  x: number;
  y: number;
  z: number;
}

/** Sai số cho phép: độ trễ mạng làm các gói đến dồn cục. */
const SPEED_TOLERANCE = 1.5;
const MIN_WINDOW_MS = 100;

/**
 * Server không chạy vật lý; client tự di chuyển rồi báo vị trí.
 * Server chỉ nhận vị trí nếu nó hợp lý: không vượt tốc độ chạy (tính cả đà trượt và nhảy thỏ), không ra ngoài map,
 * không chui xuống dưới mặt đất (hay đáy biển) quá sâu.
 * `ground` là độ cao địa hình của thế giới đang chơi (có đảo nhỏ, hang, hầm theo seed).
 * `boost`: hệ số tốc độ thêm (bơm Adrenaline của lính Đột Kích: 1,25).
 */
export function isPlausibleMove(
  from: Position,
  to: MoveMessage,
  elapsedMs: number,
  ground: (x: number, z: number) => number = islandHeightAt,
  half: number = MAP_HALF_SIZE,
  boost = 1,
  /** Tốc độ (m/s) của tàu, xe đang chở người này đi (hải chiến: đứng trên boong tàu đang chạy). */
  carry = 0,
  /** Hệ số chậm vì vết thương, kéo người (≤ 1). */
  wound = 1,
): boolean {
  if (Math.abs(to.x) > half || Math.abs(to.z) > half) return false;
  if (to.y < ground(to.x, to.z) - 2) return false;

  const seconds = Math.max(elapsedMs, MIN_WINDOW_MS) / 1000;
  const horizontal = Math.hypot(to.x - from.x, to.z - from.z);
  return horizontal <= (MAX_RUN_SPEED * MAX_SPEED_BOOST * SPEED_TOLERANCE * Math.max(1, boost) * wound + carry * 1.5) * seconds + (carry > 0 ? 1.5 : 0);
}

/** Trần ngân sách (m): đủ cho gói bị nghẽn hơn 1 s rồi tới dồn cục. */
export const BUDGET_CAP = 14;
/** Dư trên tốc độ hợp lệ (lệch đồng hồ, làm tròn). Nhỏ hơn thì bắt chạy nhanh sớm hơn. */
export const BUDGET_MARGIN = 1.08;
/** Đà (trượt, lao người, nhảy thỏ) còn tính bao lâu sau gói cuối có cờ đó (ms). */
const MOMENTUM_MS = 1000;
// Số của client (Core/Movement/MoveProtocol.cs): chạy, khom, nằm, bơi nước rút, nhảy thỏ tối đa.
const RUN = 8.6;
const CROUCH = 3.2;
const PRONE = 1.25;
const SWIM = 6.3;
const HOP = 1.3;

export interface Pace {
  crouching: boolean;
  prone: boolean;
  swimming: boolean;
  gait: number;
  /** Hệ số tốc độ của súng đang cầm. */
  gun: number;
  /** Adrenaline, giáp nặng. */
  boost: number;
  /** Tốc độ (m/s) của tàu đang chở. */
  carry: number;
  /** Hệ số vết thương, kéo người (thiếu là 1). */
  wound?: number;
}

/**
 * Ngân sách quãng đường ngang: tích theo đồng hồ server với tốc độ hợp lệ của tư thế / súng, có trần; mỗi gói trừ quãng
 * đã đi. Chạy nhanh hơn thật thì cạn dần rồi bị kéo lại; mạng nghẽn thì quỹ bù. Server tự dời người (hồi sinh, lên
 * xuống xe, dịch chuyển) thì `from` khác chỗ đã nhận: nạp đầy lại.
 */
export class MoveBudget {
  private x = NaN;
  private z = NaN;
  private at = 0;
  private left = BUDGET_CAP;
  private momentumUntil = 0;

  allows(from: { x: number; z: number }, to: { x: number; z: number }, now: number, s: Pace): boolean {
    // shortcut: tin cờ dáng client báo (khai "trên không" liên tục thì được tốc độ nhảy thỏ); siết hơn cần server mô phỏng nhảy.
    if (s.gait & (GAIT.kind | GAIT.air)) this.momentumUntil = now + MOMENTUM_MS;
    const momentum = now < this.momentumUntil;
    const stance = s.swimming ? SWIM : momentum ? RUN * s.gun * HOP : s.prone ? PRONE : s.crouching ? CROUCH * HOP * s.gun : RUN * s.gun;
    const rate = stance * s.boost * (s.wound ?? 1) * BUDGET_MARGIN + s.carry * 1.5;
    if (!(Math.hypot(from.x - this.x, from.z - this.z) <= 0.05)) this.left = BUDGET_CAP;
    else if (this.left < BUDGET_CAP) this.left = Math.min(BUDGET_CAP, this.left + (rate * Math.max(0, now - this.at)) / 1000);
    this.at = now;
    this.x = from.x;
    this.z = from.z;
    const d = Math.hypot(to.x - from.x, to.z - from.z);
    if (d > this.left) return false;
    this.left -= d;
    this.x = to.x;
    this.z = to.z;
    return true;
  }

  /** Bị nổ hất: cho thêm `m` mét. */
  grant(m: number) {
    this.left = Math.min(BUDGET_CAP * 2, this.left + m);
  }
}

/**
 * Dáng di chuyển nhất thời client báo lên (trượt, lao người, trên không — chỉ để máy khác diễn lại): bỏ bit lạ, lao
 * người mà không nằm sấp thì không tính (lao người luôn kết thúc ở tư thế nằm, hộp trúng đạn là hộp nằm).
 */
export function sanitizeGait(gait: number, prone: boolean): number {
  const g = gait & (GAIT.kind | GAIT.air);
  const kind = g & GAIT.kind;
  if (kind === GAIT.kind || (kind === GAIT.dive && !prone)) return g & GAIT.air;
  return g;
}
