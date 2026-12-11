using System.Globalization;
using TenTides.Localization;

namespace TenTides.UI
{
    /// <summary>
    /// Chuỗi mới của HUD tactical (khoá hud.tac.*, vi/en ở Localization/pending/ui-game-hud.csv cho tới khi người gộp nhập vào strings.csv):
    /// tra khoá, chưa có thì dùng chữ dự phòng theo ngôn ngữ, nên đúng cả trước và sau khi nhập bảng.
    /// </summary>
    public static class HudText
    {
        public static string T(string key, string vi, string en, params object[] args)
        {
            string f = Loc.TryGet(key, out string t) ? t : Loc.IsEnglish ? en : vi;
            return args == null || args.Length == 0 ? f : string.Format(CultureInfo.InvariantCulture, f, args);
        }

        public static string Reloading => T("hud.tac.reloading", "ĐANG NẠP ĐẠN", "RELOADING");
        public static string Empty => T("hud.tac.empty", "HẾT ĐẠN · R", "EMPTY · R");
        public static string NotEnoughMoney => T("hud.tac.poor", "KHÔNG ĐỦ TIỀN", "NOT ENOUGH");
        public static string Owned => T("hud.tac.owned", "ĐANG DÙNG", "EQUIPPED");
        public static string ColPlayer => T("hud.tac.colPlayer", "NGƯỜI CHƠI", "PLAYER");
        public static string ColClass => T("hud.tac.colClass", "LỚP", "CLASS");
        public static string ColKills => T("hud.tac.colKills", "HẠ", "K");
    }
}
