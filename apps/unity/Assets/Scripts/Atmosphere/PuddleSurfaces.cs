using System;
using TenTides.Settings;
using UnityEngine;

namespace TenTides.AtmosphereView
{
    /// <summary>
    /// Vật liệu bản đồ nào đọng vũng nước (B-VIS-4). Chỉ mặt nằm ngang của đường, bê tông, sàn đá: mặt nạ trong shader
    /// còn lọc theo pháp tuyến nên tường của các vật liệu này không có vũng. Mái, gỗ, gạch, kim loại, bao cát… giữ URP Lit.
    /// Tên vật liệu theo MapLoader: "road" (Surfaces), "Box_road" (MapArtLibrary), "Box_road_#aabbcc" (bản tint).
    /// </summary>
    public static class PuddleSurfaces
    {
        /// <summary>Shader của bản sao ướt cho vật liệu nhận vũng (có trong ShaderLibrary.ExtraNames).</summary>
        public const string ShaderName = "TenTides/Surfaces/PuddleLit";

        /// <summary>Mã vật liệu Surfaces đọng vũng.</summary>
        public static readonly string[] Keys = { "road", "concrete", "concrete_top", "stone_top" };

        /// <summary>Vật liệu tên này có nhận vũng không (không phân biệt hoa thường, bỏ tiền tố Box_ và hậu tố tint/_Wet).</summary>
        public static bool Accepts(string materialName)
        {
            if (string.IsNullOrEmpty(materialName)) return false;
            string name = materialName;
            if (name.StartsWith("Box_", StringComparison.OrdinalIgnoreCase)) name = name.Substring(4);
            foreach (string key in Keys)
            {
                if (name.Length < key.Length || string.Compare(name, 0, key, 0, key.Length, StringComparison.OrdinalIgnoreCase) != 0) continue;
                if (name.Length == key.Length) return true;
                char next = name[key.Length];
                // "road_#aabbcc", "road_Wet", "road (Instance)": vẫn là road; "roadside" thì không.
                if (next == '_' || next == ' ') return true;
            }
            return false;
        }

        /// <summary>Shader vũng từ ShaderLibrary (null nếu thiếu: bản sao ướt giữ URP Lit, chỉ không có vũng).</summary>
        public static Shader ResolveShader() => ShaderLibrary.Find(ShaderName);
    }
}
