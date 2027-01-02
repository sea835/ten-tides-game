import type { RejectedMessage } from "@tentides/protocol";

/**
 * Mã lỗi cho tin `rejected` của trận (Battleground). `reason` giữ nguyên tiếng Việt (client web đóng băng vẫn đọc nó);
 * `code` là mã ổn định để client Unity tra khoá `server.<code>` trong bảng chuỗi. Mẫu có `{0}`, `{1}` điền từ `args`.
 * Thêm mã mới thì thêm dòng `server.<code>` (vi + en, cùng mẫu) vào apps/unity/Localization/strings.csv (hoặc pending/*.csv).
 */
export const REJECTS = {
  hostOnly: { code: "room.hostOnly", reason: "Chỉ chủ phòng mới làm được việc này." },
  buySoloNoLauncher: { code: "buy.soloNoLauncher", reason: "Chế độ sinh tồn không có xe tăng, không bán súng chống tăng." },
  buyNotForSale: { code: "buy.notForSale", reason: "Món này không bán." },
  buyNoMoney: { code: "buy.noMoney", reason: "Không đủ tiền." },
  buyNoGunForSight: { code: "buy.noGunForSight", reason: "Chưa có súng nào lắp được ống ngắm này." },
  buyCannotCarry: { code: "buy.cannotCarry", reason: "Không mang thêm được." },
  streakNoPoints: { code: "streak.noPoints", reason: "Chưa đủ điểm chiến thuật (cần {0})." },
  streakCooldown: { code: "streak.cooldown", reason: "{0}: chờ thêm {1} giây." },
  streakOutOfMap: { code: "streak.outOfMap", reason: "Toạ độ nằm ngoài bản đồ." },
  streakUavActive: { code: "streak.uavActive", reason: "UAV của phe mình đang bay." },
  streakTooClose: { code: "streak.tooClose", reason: "Quá gần vị trí của mình (tối thiểu {0} m)." },
  streakDropTooFar: { code: "streak.dropTooFar", reason: "Chỗ thả quá xa (tối đa {0} m)." },
  streakNoDropSpace: { code: "streak.noDropSpace", reason: "Không có chỗ trống để thả dù ở đó." },
  bagUnavailable: { code: "bag.unavailable", reason: "Lúc này không dùng túi đồ được." },
  bagBusy: { code: "bag.busy", reason: "Đang lắp món khác." },
  bagOneHand: { code: "bag.oneHand", reason: "Một tay thì không lắp được phụ kiện." },
  bagCannot: { code: "bag.cannot", reason: "Không lắp được món này ở đó." },
  bagFull: { code: "bag.full", reason: "Túi đã đầy." },
  bagInterrupted: { code: "bag.interrupted", reason: "Đang lắp thì bị ngắt." },
} as const;

export type RejectDef = { readonly code: string; readonly reason: string };

/** Dựng tin `rejected`: `reason` tiếng Việt đã điền mẫu, kèm `code` và `args` (chỉ khi có đối số). */
export function rejection(def: RejectDef, ...args: (string | number)[]): RejectedMessage {
  const strs = args.map(String);
  const reason = def.reason.replace(/\{(\d+)\}/g, (_, i: string) => strs[Number(i)] ?? "");
  return strs.length ? { reason, code: def.code, args: strs } : { reason, code: def.code };
}
