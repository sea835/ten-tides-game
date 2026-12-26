using TenTides.Localization;

namespace TenTides.UI
{
    /// <summary>Phần HudView lo chuỗi theo ngôn ngữ (hàm thêm cho việc LOC-CORE).</summary>
    public sealed partial class HudView
    {
        /// <summary>Bốn hướng la bàn ở tiếng Anh: Bắc, Đông, Nam, Tây. Chữ Nam ("N") trùng chữ Bắc tiếng Anh nên không đưa vào bảng chuỗi (bộ quét cây UI sẽ nhận nhầm).</summary>
        private static readonly string[] CompassCardinalsEn = { "N", "E", "S", "W" };

        /// <summary>
        /// Nhãn la bàn ở bước thứ stepIndex (mỗi bước 15°). Mảng gốc giữ chữ tiếng Việt (B, Đ, N, T); tiếng Anh thì đổi sang N, E, S, W lúc hiện,
        /// nên đổi ngôn ngữ giữa trận vẫn đúng.
        /// </summary>
        private static string CompassLabel(int stepIndex)
        {
            string s = CompassCardinals[stepIndex];
            return stepIndex % 6 == 0 && Loc.IsEnglish ? CompassCardinalsEn[stepIndex / 6] : s;
        }

        /// <summary>Nhãn la bàn theo bước 15° (0..23) cho kiểm thử và UI ngoài vòng vẽ chính.</summary>
        public static string CompassDirectionLabel(int stepIndex)
        {
            int idx = ((stepIndex % CompassCardinals.Length) + CompassCardinals.Length) % CompassCardinals.Length;
            return CompassLabel(idx);
        }
    }
}
