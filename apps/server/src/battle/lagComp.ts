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
/** Dung sai ngang khi đã tua lại (m); không có lịch sử thì dùng dung sai cũ của checkBodyPoint. */
export const LAG_SLACK = 0.5;
/** Chưa đo được rtt thì giả định chừng này giây. */
const DEFAULT_RTT = 0.1;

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
  /** rtt làm mượt (giây) của từng người chơi thật (máy không có). */
  private rtt = new Map<string, number>();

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

  /** Ghi một lần đo rtt (ms), làm mượt dần. */
  noteRtt(id: string, ms: number) {
    if (!Number.isFinite(ms) || ms < 0) return;
    const s = Math.min(1, ms / 1000);
    const prev = this.rtt.get(id);
    this.rtt.set(id, prev === undefined ? s : prev * 0.7 + s * 0.3);
  }

  forget(id: string) {
    this.rtt.delete(id);
    this.rings.delete(id);
  }

  /** Cần tua lại bao nhiêu giây cho phát bắn của `shooter`. */
  rewind(shooter: string): number {
    return Math.min(LAG_MAX_REWIND, (this.rtt.get(shooter) ?? DEFAULT_RTT) + LAG_INTERP);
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
