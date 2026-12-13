using System.Globalization;
using TenTides.Localization;

namespace TenTides.UI
{
    /// <summary>
    /// Chuỗi mới của UI ngoài trận (khoá ui.hint.* và ui.col.*; vi/en ở Localization/pending/ui-game-meta.csv cho tới khi người gộp nhập vào strings.csv):
    /// tra khoá, chưa có thì dùng chữ dự phòng theo ngôn ngữ, nên đúng cả trước và sau khi nhập bảng.
    /// </summary>
    public static class UiText
    {
        public static string T(string key, string vi, string en, params object[] args)
        {
            string f = Loc.TryGet(key, out string t) ? t : Loc.IsEnglish ? en : vi;
            return args == null || args.Length == 0 ? f : string.Format(CultureInfo.InvariantCulture, f, args);
        }

        public static string SwitchField => T("ui.hint.switchField", "Chuyển ô", "Next field");
        public static string Select => T("ui.hint.select", "Chọn", "Select");
        public static string ColDeaths => T("ui.col.deaths", "GỤC", "D");
        public static string ColScore => T("hud.comms.colScore", "ĐIỂM", "SCORE");
        public static string ColPing => T("ui.col.ping", "PING", "PING");
        public static string BuyClose => T("common.action.close", "Đóng", "Close");
        public static string BuyOutside => T("ui.hint.buyOutside", "bấm ra ngoài để điều khiển tiếp", "click outside to resume control");
    }
}
