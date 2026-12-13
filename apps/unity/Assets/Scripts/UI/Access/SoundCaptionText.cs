using System.Globalization;
using TenTides.Localization;
using UnityEngine;

namespace TenTides.UI
{
    /// <summary>
    /// Chữ phụ đề âm thanh. Khoá <c>hud.access.*</c> nằm ở Localization/pending/u4-access.csv cho tới khi người gộp nhập vào strings.csv;
    /// chưa có khoá thì dùng chữ dự phòng theo ngôn ngữ (như XpText), nên đúng cả trước và sau khi nhập. "Trực thăng" dùng lại khoá hud.air.title.
    /// </summary>
    public static class SoundCaptionText
    {
        private struct Entry
        {
            public string Key;
            public string Vi;
            public string En;
        }

        private static Entry Of(SoundCaptionKind kind)
        {
            switch (kind)
            {
                case SoundCaptionKind.GunshotNear: return new Entry { Key = "hud.access.gunNear", Vi = "Tiếng súng gần", En = "Gunfire nearby" };
                case SoundCaptionKind.GunshotFar: return new Entry { Key = "hud.access.gunFar", Vi = "Tiếng súng xa", En = "Distant gunfire" };
                case SoundCaptionKind.GunshotSuppressed: return new Entry { Key = "hud.access.gunSuppressed", Vi = "Tiếng súng giảm thanh", En = "Suppressed gunshot" };
                case SoundCaptionKind.Explosion: return new Entry { Key = "hud.access.explosion", Vi = "Tiếng nổ", En = "Explosion" };
                case SoundCaptionKind.Flashbang: return new Entry { Key = "hud.access.flashbang", Vi = "Lựu đạn choáng nổ", En = "Flashbang" };
                case SoundCaptionKind.MortarWhistle: return new Entry { Key = "hud.access.mortar", Vi = "Đạn cối đang rơi", En = "Incoming mortar" };
                case SoundCaptionKind.BulletWhiz: return new Entry { Key = "hud.access.whiz", Vi = "Đạn sượt qua", En = "Bullet whizzing by" };
                case SoundCaptionKind.Vehicle: return new Entry { Key = "hud.access.vehicle", Vi = "Xe đang chạy", En = "Vehicle" };
                case SoundCaptionKind.Helicopter: return new Entry { Key = "hud.air.title", Vi = "Trực thăng", En = "Helicopter" };
                case SoundCaptionKind.Footsteps: return new Entry { Key = "hud.access.footsteps", Vi = "Tiếng bước chân", En = "Footsteps" };
                default: return new Entry { Key = "hud.access.gunNear", Vi = "Tiếng súng", En = "Gunshot" };
            }
        }

        /// <summary>Khoá chuỗi của loại âm thanh.</summary>
        public static string KeyOf(SoundCaptionKind kind) => Of(kind).Key;

        /// <summary>Tên loại ở ngôn ngữ hiện tại.</summary>
        public static string Label(SoundCaptionKind kind)
        {
            Entry e = Of(kind);
            return Loc.TryGet(e.Key, out string t) ? t : Loc.IsEnglish ? e.En : e.Vi;
        }

        /// <summary>Tên loại ở ngôn ngữ chỉ định (test): "vi" hoặc "en".</summary>
        public static string Fallback(SoundCaptionKind kind, string lang)
        {
            Entry e = Of(kind);
            return lang == Loc.En ? e.En : e.Vi;
        }

        /// <summary>Một dòng đầy đủ: "Tiếng súng gần · 45 m ×3" (không có "×" khi chỉ một lần).</summary>
        public static string Format(CaptionLine line)
        {
            if (line == null) return string.Empty;
            string s = Label(line.Kind) + " · " + Mathf.RoundToInt(line.Distance).ToString(CultureInfo.InvariantCulture) + " m";
            if (line.Count > 1) s += " ×" + Mathf.Min(line.Count, 99).ToString(CultureInfo.InvariantCulture);
            return s;
        }
    }
}
