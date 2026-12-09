using TenTides.Core.Protocol;
using TenTides.Localization;

namespace TenTides.Net
{
    /// <summary>
    /// Chữ hiển thị cho tin "rejected" của server (LOC-3). Server luôn gửi <c>reason</c> tiếng Việt (client web đóng băng đọc nó) và,
    /// với các lỗi đã đánh mã, thêm <c>code</c> (vd <c>buy.no_money</c>) cùng <c>args</c> cho mẫu {0}, {1}. Client Unity ưu tiên khoá
    /// <c>server.&lt;code&gt;</c> của bảng chuỗi; thiếu code hoặc thiếu khoá thì dịch <c>reason</c> qua bảng vi→en. Không có TS tương ứng
    /// (bản web không dịch).
    /// </summary>
    public static class RejectedText
    {
        /// <summary>Tiền tố khoá bảng chuỗi cho mã lỗi server.</summary>
        public const string KeyPrefix = "server.";

        /// <summary>
        /// Mã lỗi mà cặp vi+en đã có sẵn ở khoá khác trong bảng (không thêm dòng trùng cặp): tra khoá cũ thay vì <c>server.&lt;code&gt;</c>.
        /// </summary>
        private static readonly System.Collections.Generic.Dictionary<string, string> Reused = new System.Collections.Generic.Dictionary<string, string>
        {
            ["streak.noPoints"] = "hud.streak.needPoints",
            ["streak.cooldown"] = "hud.streak.cooldown",
            ["streak.outOfMap"] = "core.streak.coordinatesAreOutsideThe",
        };

        /// <summary>Khoá bảng chuỗi của một mã lỗi server.</summary>
        public static string KeyOf(string code) => Reused.TryGetValue(code, out string key) ? key : KeyPrefix + code;

        /// <summary>Chuỗi hiển thị theo ngôn ngữ hiện tại; null nếu tin rỗng.</summary>
        public static string Resolve(RejectedMessage m)
        {
            if (m == null) return null;
            if (!string.IsNullOrEmpty(m.code))
            {
                string key = KeyOf(m.code);
                if (Loc.Has(key))
                {
                    string[] raw = m.args ?? System.Array.Empty<string>();
                    // Đối số có thể là tên tiếng Việt (vd tên chi viện): dịch từng cái; số thì Tr giữ nguyên.
                    var args = new object[raw.Length];
                    for (int i = 0; i < raw.Length; i++) args[i] = Loc.Tr(raw[i]);
                    return Loc.T(key, args);
                }
            }

            return Loc.Tr(m.reason);
        }
    }
}
