using System;
using System.Collections.Generic;
using TenTides.Settings;
using UnityEngine;

namespace TenTides.Character
{
    /// <summary>
    /// Đổi vật liệu lính bị thương sang TenTides/Soldier/Wound (một bản sao cho mỗi vật liệu gốc, dùng chung → giữ SRP Batcher).
    /// Lính lành lặn giữ nguyên URP Lit nên không tốn gì thêm.
    /// </summary>
    public static class SoldierWoundMaterials
    {
        public const string ShaderName = "TenTides/Soldier/Wound";

        private static readonly Dictionary<Material, Material> s_wrapped = new Dictionary<Material, Material>();
        private static readonly List<Material> s_list = new List<Material>();
        private static Shader s_shader;
        private static Material s_gore;

        public static Shader Shader => s_shader != null ? s_shader : s_shader = ShaderLibrary.Find(ShaderName);

        public static void SetValue(Renderer r, uint value)
        {
            if (r is SkinnedMeshRenderer smr) smr.SetShaderUserValue(value);
            else if (r is MeshRenderer mr) mr.SetShaderUserValue(value);
        }

        public static void Wrap(Renderer r)
        {
            if (r == null || Shader == null) return;
            r.GetSharedMaterials(s_list);
            bool changed = false;
            for (int i = 0; i < s_list.Count; i++)
            {
                Material w = Wrapped(s_list[i]);
                if (ReferenceEquals(w, s_list[i])) continue;
                s_list[i] = w;
                changed = true;
            }
            if (changed) r.sharedMaterials = s_list.ToArray();
        }

        private static Material Wrapped(Material m)
        {
            if (m == null || m.shader == Shader) return m;
            // Tra cache trước: shader.name cấp phát chuỗi, hàm này chạy lại mỗi 0,5 s.
            if (s_wrapped.TryGetValue(m, out Material w) && w != null) return w;
            bool lit = m.shader.name == ShaderLibrary.LitName;
            // Da dùng shader glTF; tóc, lông mày (cắt alpha) để nguyên.
            bool gltf = !lit && m.HasProperty("baseColorTexture") && !m.IsKeywordEnabled("_ALPHATEST_ON");
            if (!lit && !gltf) return s_wrapped[m] = m;

            // shortcut: bản sao chụp một lần; tay áo góc 1 đang ướt mưa giữ độ ướt lúc bị thương.
            w = new Material(m) { shader = Shader, name = m.name, hideFlags = HideFlags.DontSave };
            if (gltf)
            {
                w.SetTexture("_BaseMap", m.GetTexture("baseColorTexture"));
                w.SetTextureScale("_BaseMap", m.GetTextureScale("baseColorTexture"));
                w.SetTextureOffset("_BaseMap", m.GetTextureOffset("baseColorTexture"));
                w.SetColor("_BaseColor", m.HasProperty("baseColorFactor") ? m.GetColor("baseColorFactor") : Color.white);
                w.SetFloat("_Smoothness", m.HasProperty("roughnessFactor") ? 1f - m.GetFloat("roughnessFactor") : 0.4f);
                w.SetFloat("_Metallic", 0f);
            }
            s_wrapped[m] = w;
            return w;
        }

        // Bảng màu (sRGB) của thịt và garô: một vật liệu cho mọi mảnh không phải vải → một submesh, một lượt vẽ.
        public const int FleshColor = 0, StrapColor = 1, EdgeColor = 2, RodColor = 3, TipColor = 4;

        private static readonly Color32[] Palette =
        {
            new Color32(88, 16, 12, 255), new Color32(18, 18, 17, 255), new Color32(226, 205, 150, 255),
            new Color32(158, 164, 170, 255), new Color32(190, 38, 24, 255),
        };

        public static Vector2 Texel(int color) => new Vector2((color + 0.5f) / Palette.Length, 0.5f);

        /// <summary>URP Lit thường (không phải shader vết thương) nên vùng máu thấm quanh mỏm không nhuộm dây garô.</summary>
        public static Material Gore
        {
            get
            {
                if (s_gore == null)
                {
                    var tex = new Texture2D(Palette.Length, 1, TextureFormat.RGBA32, false)
                    { name = "TT_GorePalette", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
                    tex.SetPixels32(Palette);
                    tex.Apply(false, true);
                    s_gore = new Material(ShaderLibrary.ResolveLit()) { name = "TT_Gore", hideFlags = HideFlags.DontSave };
                    s_gore.SetTexture("_BaseMap", tex);
                    s_gore.SetFloat("_Smoothness", 0.3f);
                }
                return s_gore;
            }
        }

        /// <summary>Vật liệu của thân có tên chứa một trong hai chuỗi (quân phục, găng, bốt); thiếu thì vật liệu đầu.</summary>
        public static Material Find(Renderer body, string a, string b = null)
        {
            if (body == null) return null;
            body.GetSharedMaterials(s_list);
            for (int i = 0; i < s_list.Count; i++)
            {
                string n = s_list[i] != null ? s_list[i].name : "";
                if (n.IndexOf(a, StringComparison.OrdinalIgnoreCase) >= 0 || (b != null && n.IndexOf(b, StringComparison.OrdinalIgnoreCase) >= 0))
                    return s_list[i];
            }
            return s_list.Count > 0 ? s_list[0] : null;
        }
    }
}
