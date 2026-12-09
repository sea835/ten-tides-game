import type { BodyPose } from "@tentides/content";

// Tua lại theo trễ mạng (lag compensation): client dò trúng theo chỗ nó THẤY người kia, tức vị trí cũ của họ
// (gói tới sau rtt/2, rồi client còn vẽ lùi INTERP_DELAY). Server giữ một vòng đệm ~1 s tư thế mỗi người, và khi kiểm
// phát bắn của người chơi thì thử ở thời điểm `now − rtt − INTERP_DELAY` thay vì chỗ họ đứng bây giờ; nhờ vậy dung sai
// ngang giảm từ 1,6 m xuống ~0,5 m mà người bắn vẫn trúng đúng cái họ đã nhắm.
// Vì sao cả rtt chứ không phải rtt/2: lúc bóp cò, hình trên màn hình là trạng thái server cách đó một chặng xuống (rtt/2) cộng
// INTERP_DELAY; gói bắn lại đi lên mất rtt/2 nữa mới tới server, tức server nhận phát bắn muộn hơn trạng thái người bắn
// thấy đúng rtt + INTERP_DELAY (cách tính của Source engine). Dùng rtt/2 thì lệch thêm rtt/2 × tốc độ chạy ≈ 0,4–0,7 m ở 100–200 ms.

/** Giữ lịch sử chừng này giây. */
export const LAG_WINDOW = 1;
/** Client vẽ người khác lùi chừng này giây (khớp INTERP_DELAY ở client/netInterp.ts). */
export const LAG_INTERP = 0.1;
/** Tua lại tối đa chừng này giây (chống khai trễ giả để bắn vào chỗ người ta đã rời đi). */
export const LAG_MAX_REWIND = 0.6;
/** Dung sai ngang khi đã tua lại (m) cho người đứng yên; không có lịch sử thì dùng dung sai cũ của checkBodyPoint. */
export const LAG_SLACK = 0.5;
/**
 * Người đang chạy được nới thêm dung sai bằng quãng họ đi trong chừng này giây: phát bắn bị nghẽn mạng (TCP gửi lại sau RTO ≥ 200 ms)
 * tới server muộn hơn rtt đã đo, và người chạy 5,6 m/s lệch 0,5 m chỉ sau 89 ms. Người đứng yên không được nới.
 */
export const LAG_SLACK_RUN_TIME = 0.1;
/** Phần nới thêm tối đa (m): chạy nước rút 8,6 m/s cũng chỉ nới tới mức này. */
export const LAG_SLACK_RUN_MAX = 0.8;
/** Đo vận tốc ngang của người bị bắn trên quãng này (giây). */
const SPEED_WINDOW = 0.1;
/**
 * Sau một quãng nghẽn mạng các phát bắn tới dồn cục. Giới hạn tốc độ bắn tính kiểu "xô token" (GCRA): một phát được tới sớm hơn
 * nhịp tối đa chừng này giây, nhưng nợ được ghi lại nên tốc độ trung bình vẫn không vượt rpm (chỉ cho thêm ~2 phát bắn dồn cục).
 */
export const LAG_FIRE_BURST = 0.15;
/**
 * Dung sai (giây) cộng vào rtt ước lượng khi kiểm giờ bắn `t` client khai (xem `rewindTime`): giờ khai chỉ được lệch khỏi cách cũ
 * (`giờ nhận − rtt − LAG_INTERP`) tối đa `rtt + LAG_FIRE_T_TOLERANCE`. 0,2 s đủ cho phát bắn bị nghẽn chiều đi 150–250 ms
 * (TCP gửi lại sau RTO ≥ 200 ms) ở mạng có rtt ≥ 100 ms mà không mở rộng cửa sổ khai giả thêm nhiều.
 */
export const LAG_FIRE_T_TOLERANCE = 0.2;
/** Chưa đo được rtt thì giả định chừng này giây. */
const DEFAULT_RTT = 0.1;
/**
 * Ước lượng rtt lấy TRUNG VỊ của chừng này mẫu gần nhất (mẫu đến mỗi giây, nên nhớ ~9 s). Một lần nghẽn (TCP gửi lại sau RTO ≥ 200 ms)
 * chỉ làm hỏng một hai mẫu; trung bình trượt cũ (0,7 / 0,3) mang số đó thêm 3–5 s, trung vị thì bỏ hẳn nó.
 */
export const LAG_RTT_SAMPLES = 9;
/** Một mẫu rtt chỉ được tính tối đa chừng này giây (khớp LAG_MAX_REWIND − LAG_INTERP): chặn mẫu khổng lồ và khai trễ giả. */
export const LAG_RTT_CAP = 0.5;

/** Phần của PlayerState dùng để dò đạn. */
export interface PlayerPose {
  x: number;
  y: number;
  z: number;
  rotY: number;
  crouching: boolean;
  prone: boolean;
  lean?: number;
}

interface Sample extends BodyPose {
  /** Giây (đồng hồ server). */
  t: number;
}

const angleLerp = (a: number, b: number, k: number) => a + Math.atan2(Math.sin(b - a), Math.cos(b - a)) * k;

export class LagComp {
  private rings = new Map<string, Sample[]>();
  /** Vài mẫu rtt gần nhất (giây, đã chặn trên) của từng người chơi thật (máy không có). */
  private rtt = new Map<string, number[]>();

  /** Ghi tư thế hiện tại của mọi người (gọi mỗi tick); bỏ người đã rời phòng. */
  record(players: Iterable<[string, PlayerPose]>, nowMs: number) {
    const t = nowMs / 1000;
    const seen = new Set<string>();
    for (const [id, p] of players) {
      seen.add(id);
      let ring = this.rings.get(id);
      if (!ring) this.rings.set(id, (ring = []));
      ring.push({ t, x: p.x, y: p.y, z: p.z, rotY: p.rotY, crouch: p.crouching, prone: p.prone, lean: p.lean ?? 0 });
      while (ring.length > 2 && ring[0]!.t < t - LAG_WINDOW) ring.shift();
    }
    for (const id of this.rings.keys()) if (!seen.has(id)) this.rings.delete(id);
  }

  /** Ghi một lần đo rtt (ms): giữ LAG_RTT_SAMPLES mẫu gần nhất, mỗi mẫu bị chặn ở LAG_RTT_CAP. */
  noteRtt(id: string, ms: number) {
    if (!Number.isFinite(ms) || ms < 0) return;
    let ring = this.rtt.get(id);
    if (!ring) this.rtt.set(id, (ring = []));
    ring.push(Math.min(LAG_RTT_CAP, ms / 1000));
    if (ring.length > LAG_RTT_SAMPLES) ring.shift();
  }

  /**
   * rtt bền (giây) của `id`: trung vị các mẫu gần nhất. Chưa đủ ba mẫu thì lấy mẫu nhỏ hơn (trung vị dưới), vì một mẫu đầu bị
   * nghẽn không được kéo tua lại ra xa; chưa có mẫu nào thì DEFAULT_RTT.
   */
  rttOf(id: string): number {
    const ring = this.rtt.get(id);
    if (!ring || ring.length === 0) return DEFAULT_RTT;
    const sorted = [...ring].sort((a, b) => a - b);
    return sorted[(sorted.length - 1) >> 1]!;
  }

  forget(id: string) {
    this.rtt.delete(id);
    this.rings.delete(id);
  }

  /** Cần tua lại bao nhiêu giây cho phát bắn của `shooter`. */
  rewind(shooter: string): number {
    return Math.min(LAG_MAX_REWIND, this.rttOf(shooter) + LAG_INTERP);
  }

  /**
   * Giây (đồng hồ server) cần tua lại tới khi dò phát bắn của `shooter`, nhận lúc `nowSec`.
   * - Không có `claimedT` (bản web không gửi), hay không phải số hữu hạn: cách cũ `nowSec − rewind(shooter)`.
   * - Có `claimedT` (giờ server client ước lượng lúc bắn): dùng `claimedT − LAG_INTERP`, tức đúng khung hình người bắn đang xem,
   *   không phụ thuộc phát bắn tới muộn bao nhiêu. Để chống khai giờ giả (bắn "từ quá khứ" vào chỗ người ta đã rời đi) kết quả bị kẹp:
   *   1. không lệch khỏi cách cũ quá `rttOf(shooter) + LAG_FIRE_T_TOLERANCE` về cả hai phía;
   *   2. không cũ hơn `nowSec − LAG_MAX_REWIND` (trần tua lại cũ, rtt khai giả đã chạm trần này nên không có thêm quyền);
   *   3. không mới hơn `nowSec` (không dò vào tương lai).
   * Giờ khai quá xa chỉ bị kéo về mép cửa sổ (không bị loại cả phát bắn): người bắn thật vẫn dò được, kẻ gian không hơn gì mép đó.
   */
  rewindTime(shooter: string, nowSec: number, claimedT?: number): number {
    const legacy = nowSec - this.rewind(shooter);
    if (typeof claimedT !== "number" || !Number.isFinite(claimedT)) return legacy;
    const band = this.rttOf(shooter) + LAG_FIRE_T_TOLERANCE;
    const lo = Math.max(nowSec - LAG_MAX_REWIND, legacy - band);
    const hi = Math.min(nowSec, legacy + band);
    return Math.min(hi, Math.max(lo, claimedT - LAG_INTERP));
  }

  /**
   * Dung sai ngang (m) khi dò phát bắn vào `id` ở giây `t`: LAG_SLACK, cộng quãng người đó đi trong LAG_SLACK_RUN_TIME giây
   * (vận tốc ngang đo trên SPEED_WINDOW quanh `t`), tối đa LAG_SLACK_RUN_MAX. Người đứng yên hay chưa đủ lịch sử: LAG_SLACK.
   */
  slackAt(id: string, t: number): number {
    const a = this.poseAt(id, t - SPEED_WINDOW);
    const b = this.poseAt(id, t);
    if (!a || !b) return LAG_SLACK;
    const speed = Math.hypot(b.x - a.x, b.z - a.z) / SPEED_WINDOW;
    return LAG_SLACK + Math.min(LAG_SLACK_RUN_MAX, speed * LAG_SLACK_RUN_TIME);
  }

  /**
   * Tư thế của `id` ở giây `t`, nội suy giữa hai mẫu. null khi không có lịch sử phủ tới `t` (người mới vào, `t` cũ hơn mẫu
   * đầu tiên): bên gọi dùng chỗ đứng hiện tại với dung sai cũ.
   */
  poseAt(id: string, t: number): BodyPose | null {
    const ring = this.rings.get(id);
    if (!ring || ring.length < 2 || t < ring[0]!.t) return null;
    const last = ring[ring.length - 1]!;
    if (t >= last.t) return last;
    let i = ring.length - 2;
    while (i > 0 && ring[i]!.t > t) i--;
    const a = ring[i]!;
    const b = ring[i + 1]!;
    const k = b.t > a.t ? (t - a.t) / (b.t - a.t) : 1;
    const near = k < 0.5 ? a : b;
    return {
      x: a.x + (b.x - a.x) * k,
      y: a.y + (b.y - a.y) * k,
      z: a.z + (b.z - a.z) * k,
      rotY: angleLerp(a.rotY, b.rotY, k),
      crouch: near.crouch,
      prone: near.prone,
      lean: (a.lean ?? 0) + ((b.lean ?? 0) - (a.lean ?? 0)) * k,
    };
  }
}
