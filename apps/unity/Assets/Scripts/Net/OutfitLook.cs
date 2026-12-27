using System;
using System.Collections.Generic;
using UnityEngine;

namespace TenTides.Net
{
    /// <summary>
    /// Ánh xạ (phe, trang phục đã mua) → khoá vật liệu bộ đồ &amp; tay áo góc 1, nạp từ Resources và nhớ cache.
    /// Trang phục mặc định ("woodland", rỗng, lạ) giữ nguyên bộ theo phe ("blue" / "red");
    /// 5 bộ còn lại giữ hoạ tiết nhưng độ sáng kéo về đúng phe (Xanh tối, Đỏ sáng).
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

        // Độ sáng tuyến tính trung bình của PNG đã bake, theo thứ tự BakedOutfits (texture không đọc được lúc chạy).
        // Đổi bảng màu rồi bake lại thì đo lại; OutfitLookTests bắt số lệch.
        private static readonly float[] SuitLum = { 0.373f, 0.247f, 0.115f, 0.613f, 0.071f };
        private static readonly float[] SleeveLum = { 0.402f, 0.242f, 0.130f, 0.654f, 0.076f };

        /// <summary>Độ sáng đích = bộ mặc định của phe: trang phục mua giữ hoạ tiết và màu, không giữ độ sáng.</summary>
        public const float BlueSuitLum = 0.032f, RedSuitLum = 0.313f, BlueSleeveLum = 0.037f, RedSleeveLum = 0.335f;

        /// <summary>Khoá có kèm phe: "blue" / "red" (mặc định) hoặc "snow@blue" / "snow@red".</summary>
        public static string TeamKey(string team, string outfit)
        {
            string key = SuitKey(team, outfit);
            if (key == "blue" || key == "red") return key;
            return key + (string.Equals(team, "red", StringComparison.Ordinal) ? "@red" : "@blue");
        }

        public static bool IsRedKey(string key) => key == "red" || (key != null && key.EndsWith("@red", StringComparison.Ordinal));

        public static Material SuitMaterial(string key)
        {
            if (string.IsNullOrEmpty(key)
                || string.Equals(key, "blue", StringComparison.Ordinal)
                || string.Equals(key, "red", StringComparison.Ordinal))
            {
                return null;
            }

            return Load(s_suitMats, "Soldier_Suit_", key, SuitLum, BlueSuitLum, RedSuitLum);
        }

        public static Material SleeveMaterial(string key) =>
            string.IsNullOrEmpty(key) ? null : Load(s_sleeveMats, "Soldier_Sleeve_", key, SleeveLum, BlueSleeveLum, RedSleeveLum);

        // Một bản sao cho mỗi (trang phục, phe), dùng chung mọi lính (giữ SRP batching). Khoá không có "@": vật liệu gốc.
        private static Material Load(Dictionary<string, Material> cache, string prefix, string key, float[] lum, float blue, float red)
        {
            if (cache.TryGetValue(key, out Material cached) && ((object)cached == null || cached != null))
            {
                return cached;
            }

            int at = key.IndexOf('@');
            string outfit = at < 0 ? key : key.Substring(0, at);
            Material mat = Resources.Load<Material>(prefix + outfit);
            int i = Array.IndexOf(BakedOutfits, outfit);
            if (mat != null && at >= 0 && i >= 0)
            {
                // _BaseColor là thuộc tính Color: Unity đổi sRGB → tuyến tính, nên đặt .gamma của hệ số (hệ số > 1 vẫn ăn, URP Lit không kẹp).
                float g = Mathf.LinearToGammaSpace((IsRedKey(key) ? red : blue) / lum[i]);
                mat = new Material(mat) { name = mat.name + key.Substring(at), hideFlags = HideFlags.DontSave };
                mat.SetColor("_BaseColor", new Color(g, g, g, 1f));
            }

            cache[key] = mat;
            return mat;
        }
    }
}
