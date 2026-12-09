// Đổi chuỗi màu hex của bản web ("#2b3a2a", "#fff") sang Color; dùng chung cho huy hiệu, thẻ tên, skin, độ hiếm.
using System.Globalization;
using TenTides.Core.Meta;
using UnityEngine;

namespace TenTides.Account.Meta
{
    public static class MetaColor
    {
        /// <summary>"#rrggbb", "#rgb" hoặc "#rrggbbaa" thành Color (alpha nhân thêm với <paramref name="alpha"/>). Chuỗi hỏng cho màu xám.</summary>
        public static Color Hex(string hex, float alpha = 1f)
        {
            if (string.IsNullOrEmpty(hex)) return new Color(0.5f, 0.5f, 0.5f, alpha);
            string h = hex[0] == '#' ? hex.Substring(1) : hex;
            if (h.Length == 3) h = new string(new[] { h[0], h[0], h[1], h[1], h[2], h[2] });
            if (h.Length != 6 && h.Length != 8) return new Color(0.5f, 0.5f, 0.5f, alpha);
            if (!int.TryParse(h.Substring(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int r)
                || !int.TryParse(h.Substring(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int g)
                || !int.TryParse(h.Substring(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int b))
                return new Color(0.5f, 0.5f, 0.5f, alpha);
            float a = 1f;
            if (h.Length == 8 && int.TryParse(h.Substring(6, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int ai)) a = ai / 255f;
            return new Color(r / 255f, g / 255f, b / 255f, a * alpha);
        }

        /// <summary>Màu độ hiếm theo bảng của Core (Rarity.Value).</summary>
        public static Color OfRarity(SkinRarity rarity, float alpha = 1f) => Hex(Rarity.Value[rarity].Color, alpha);

        /// <summary>Độ hiếm theo chuỗi của server ("common", "rare", "epic", "legendary"); lạ thì Thường.</summary>
        public static SkinRarity ParseRarity(string id)
        {
            switch (id)
            {
                case "rare": return SkinRarity.Rare;
                case "epic": return SkinRarity.Epic;
                case "legendary": return SkinRarity.Legendary;
                default: return SkinRarity.Common;
            }
        }

        /// <summary>Tên USS cho độ hiếm ("common"…).</summary>
        public static string RarityClass(SkinRarity rarity)
        {
            switch (rarity)
            {
                case SkinRarity.Rare: return "rare";
                case SkinRarity.Epic: return "epic";
                case SkinRarity.Legendary: return "legendary";
                default: return "common";
            }
        }
    }
}
