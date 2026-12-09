import { ServerError } from "@colyseus/core";

/**
 * Lỗi vào phòng Battleground (onAuth / tạo phòng). `message` giữ nguyên tiếng Việt (client web đóng băng hiện nó);
 * `num` là mã số ổn định nằm trong `ServerError.code`: SDK Colyseus C# đưa nó ra ở `MatchMakeException.Code`, client Unity
 * đổi sang `code` chuỗi rồi tra khoá `server.<code>` (cùng kiểu `rejects.ts`). Thêm mã mới thì thêm `server.<code>` (vi + en)
 * vào apps/unity/Localization/strings.csv (hoặc pending/*.csv) và bảng ánh xạ trong apps/unity/Assets/Scripts/Net/JoinErrorText.cs.
 *
 * Dải mã 4230–4249 dành cho lỗi vào phòng. Tránh: 520–526 và 4217 (mã lỗi Colyseus), 4000–4010 (mã đóng kết nối Colyseus),
 * 4021 (KICKED_CLOSE_CODE của protocol).
 */
export const JOIN_ERRORS = {
  kicked: { num: 4230, code: "room.kicked", message: "Chủ phòng đã mời bạn ra khỏi phòng này." },
  full: { num: 4231, code: "room.full", message: "Phòng đã đủ người." },
  noCode: { num: 4232, code: "room.noCode", message: "Không tạo được mã phòng mới" },
} as const;

export type JoinErrorDef = { readonly num: number; readonly code: string; readonly message: string };

/** Dựng lỗi vào phòng: `message` tiếng Việt như cũ, `code` là mã số ổn định cho client Unity. */
export function joinError(def: JoinErrorDef): ServerError {
  return new ServerError(def.num, def.message);
}
