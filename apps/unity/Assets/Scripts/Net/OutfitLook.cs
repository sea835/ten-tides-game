using System;
using System.Collections.Generic;
using UnityEngine;

namespace TenTides.Net
{
    /// <summary>
    /// Ánh xạ (phe, trang phục đã mua) → khoá vật liệu bộ đồ &amp; tay áo góc 1, nạp từ Resources và nhớ cache.
    /// Trang phục mặc định ("woodland", rỗng, lạ) giữ nguyên bộ theo phe ("blue" / "red");
    /// 5 bộ còn lại dùng khoá riêng nên màu đội vẫn nhận diện qua băng mũ / băng tay / trang bị SoldierGear.
    /// </summary>
    public static class OutfitLook
    {
        public static readonly string[] BakedOutfits = { "desert", "urban", "digital", "snow", "ghillie" };

        private static readonly Dictionary<string, Material> s_suitMats = new Dictionary<string, Material>(StringComparer.Ordinal);
        private static readonly Dictionary<string, Material> s_sleeveMats = new Dictionary<string, Material>(StringComparer.Ordinal);

        public static string SuitKey(string team, string outfit)
        {
            if (!string.IsNullOrEmpty(outfit))
            {
                for (int i = 0; i < BakedOutfits.Length; i++)
                {
                    if (string.Equals(outfit, BakedOutfits[i], StringComparison.Ordinal))
                    {
                        return BakedOutfits[i];
                    }
                }
            }

            return string.Equals(team, "red", StringComparison.Ordinal) ? "red" : "blue";
        }

        public static Material SuitMaterial(string key)
        {
            if (string.IsNullOrEmpty(key)
                || string.Equals(key, "blue", StringComparison.Ordinal)
                || string.Equals(key, "red", StringComparison.Ordinal))
            {
                return null;
            }

            if (s_suitMats.TryGetValue(key, out Material cached) && ((object)cached == null || cached != null))
            {
                return cached;
            }

            Material mat = Resources.Load<Material>("Soldier_Suit_" + key);
            s_suitMats[key] = mat;
            return mat;
        }

        public static Material SleeveMaterial(string key)
        {
            if (string.IsNullOrEmpty(key))
            {
                return null;
            }

            if (s_sleeveMats.TryGetValue(key, out Material cached) && ((object)cached == null || cached != null))
            {
                return cached;
            }

            Material mat = Resources.Load<Material>("Soldier_Sleeve_" + key);
            s_sleeveMats[key] = mat;
            return mat;
        }
    }
}
