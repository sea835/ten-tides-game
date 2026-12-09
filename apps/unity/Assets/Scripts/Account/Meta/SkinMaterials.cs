// Vật liệu skin súng dùng chung: súng trước mặt (WeaponViewModel), súng trên lính khác (SoldierGunSkin) và xem trước Gunsmith (GunPreview3D).
// Tách từ GunPreview3D.MakeSkinMaterial. SkinLook là phần thuần dữ liệu (test không cần GPU); SkinMaterialSet dựng và giữ vật liệu theo skin
// (shader TenTides/Weapons/SkinSurface trong Resources, vân chiếu ba mặt phẳng nên mô hình không cần UV); SkinBinding nhớ vật liệu gốc để trả lại.
// Bản web chỉ thay các bộ phận kim loại, nhựa, gỗ (kính, ống kính, cao su giữ nguyên): IsSkinnable theo tên vật liệu.
// TS: apps/client/src/game/skinMaterials.ts dòng 12–15 (SKINNABLE_KEYS, TONE), 438–471 (lookOf), 540–600 (build)
using System;
using System.Collections.Generic;
using TenTides.Core.Meta;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TenTides.Account.Meta
{
    /// <summary>Thông số bề mặt của một skin, suy từ <see cref="SkinFinish"/>.</summary>
    public sealed class SkinLook
    {
        /// <summary>Số lần lặp ô vân mỗi mét (ô của <see cref="SkinArt.BakeTile"/> ứng với 48 điểm ảnh CSS của ô xem trước).</summary>
        public const float DefaultPatternScale = 13.5f;

        public Color Base = Color.white;
        public float Metallic = 0.3f;
        public float Smoothness = 0.45f;
        public bool Pattern;
        public float PatternScale = DefaultPatternScale;
        public float RoughVar;
        public bool Gradient;
        public Color GradFrom = Color.white;
        public Color GradTo = Color.white;
        public bool Neon;
        public Color NeonColor = Color.white;
        public Color NeonAccent = Color.white;
        public bool TwoTone;
        public float Glow;

        /// <summary>Kim loại, độ nhám của từng kiểu vân (bản web: PATTERN_SURFACE).</summary>
        private static void PatternSurface(SkinPattern p, out float metal, out float rough)
        {
            switch (p)
            {
                case SkinPattern.Tiger: metal = 0.2f; rough = 0.55f; break;
                case SkinPattern.Hex: metal = 0.45f; rough = 0.4f; break;
                case SkinPattern.Digital: metal = 0.1f; rough = 0.72f; break;
                case SkinPattern.Carbon: metal = 0.35f; rough = 0.32f; break;
                case SkinPattern.Damascus: metal = 0.85f; rough = 0.28f; break;
                case SkinPattern.Woodland: metal = 0.08f; rough = 0.78f; break;
                case SkinPattern.Chip: metal = 0.06f; rough = 0.8f; break;
                case SkinPattern.Marpat: metal = 0.12f; rough = 0.7f; break;
                case SkinPattern.Snow: metal = 0.05f; rough = 0.6f; break;
                default: metal = 1f; rough = 0.2f; break; // Filigree
            }
        }

        public static SkinLook Of(SkinDef skin)
        {
            var look = new SkinLook();
            SkinFinish f = skin?.Finish;
            if (f == null) return look;
            switch (f.Kind)
            {
                case SkinFinishKind.Solid:
                    look.Base = MetaColor.Hex(f.Color);
                    look.Metallic = (float)f.Metalness;
                    look.Smoothness = 1f - (float)f.Roughness;
                    break;
                case SkinFinishKind.Camo:
                    look.Metallic = 0.1f;
                    look.Smoothness = 0.25f;
                    look.Pattern = true;
                    break;
                case SkinFinishKind.Gradient:
                    look.Metallic = 0.55f;
                    look.Smoothness = 0.68f;
                    look.Gradient = true;
                    look.GradFrom = MetaColor.Hex(f.From);
                    look.GradTo = MetaColor.Hex(f.To);
                    break;
                case SkinFinishKind.Pattern:
                    PatternSurface(f.Pattern, out look.Metallic, out float rough);
                    look.Smoothness = 1f - rough;
                    look.Pattern = true;
                    look.RoughVar = f.Pattern == SkinPattern.Damascus || f.Pattern == SkinPattern.Carbon ? 0.6f : f.Pattern == SkinPattern.Filigree ? 0.8f : 0f;
                    break;
                case SkinFinishKind.Gold:
                    look.Base = new Color(0.96f, 0.76f, 0.26f);
                    look.Metallic = 1f;
                    look.Smoothness = 0.82f;
                    break;
                case SkinFinishKind.Chrome:
                    look.Base = new Color(0.9f, 0.92f, 0.95f);
                    look.Metallic = 1f;
                    look.Smoothness = 0.95f;
                    break;
                case SkinFinishKind.Neon:
                {
                    // Thân tối pha ít màu skin để còn thấy hình khối dưới ánh sáng; đường mạch và viền phát sáng.
                    Color tint = MetaColor.Hex(f.Color);
                    look.Base = new Color(tint.r * 0.06f + 0.015f, tint.g * 0.06f + 0.015f, tint.b * 0.06f + 0.02f, 1f);
                    look.Metallic = 0.55f;
                    look.Smoothness = 0.5f;
                    look.Neon = true;
                    look.NeonColor = tint;
                    look.TwoTone = !string.IsNullOrEmpty(f.Accent);
                    look.NeonAccent = look.TwoTone ? MetaColor.Hex(f.Accent) : tint;
                    look.Glow = Mathf.Max(0.3f, (float)f.Glow);
                    break;
                }
            }

            return look;
        }
    }

    /// <summary>Ô vân và mặt nạ neon của skin, nướng một lần rồi giữ (dùng chung cho mọi bộ vật liệu).</summary>
    public static class SkinTextures
    {
        private static readonly Dictionary<string, Texture2D> Tiles = new Dictionary<string, Texture2D>();
        private static readonly Dictionary<string, Texture2D> Masks = new Dictionary<string, Texture2D>();

        public static int CachedCount => Tiles.Count + Masks.Count;

        /// <summary>Ô vân lặp được (sRGB) của skin rằn ri / hoa văn.</summary>
        public static Texture2D Tile(SkinDef skin)
        {
            if (Tiles.TryGetValue(skin.Id, out Texture2D t) && t != null) return t;
            t = SkinArt.BakeTile(skin.Finish);
            t.name = "skinTile_" + skin.Id;
            Tiles[skin.Id] = t;
            return t;
        }

        /// <summary>Mặt nạ mạch điện (tuyến tính) của skin neon.</summary>
        public static Texture2D NeonMask(SkinDef skin)
        {
            if (Masks.TryGetValue(skin.Id, out Texture2D t) && t != null) return t;
            bool two = !string.IsNullOrEmpty(skin.Finish.Accent);
            t = new Texture2D(SkinNeonMask.Size, SkinNeonMask.Size, TextureFormat.RGBA32, true, true)
            {
                name = "skinNeon_" + skin.Id,
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave,
            };
            t.SetPixels32(SkinNeonMask.Bake(skin.Id, two));
            t.Apply(true, false);
            Masks[skin.Id] = t;
            return t;
        }

        /// <summary>Xoá hết ô đã nướng (test, đổi cảnh).</summary>
        public static void Clear()
        {
            foreach (Texture2D t in Tiles.Values) if (t != null) Object.DestroyImmediate(t);
            foreach (Texture2D t in Masks.Values) if (t != null) Object.DestroyImmediate(t);
            Tiles.Clear();
            Masks.Clear();
        }
    }

    /// <summary>Các renderer đã phủ skin cùng vật liệu gốc, để trả lại khi gỡ skin.</summary>
    public sealed class SkinBinding
    {
        private readonly List<Renderer> _renderers = new List<Renderer>();
        private readonly List<Material[]> _originals = new List<Material[]>();

        public string SkinId { get; internal set; } = "";

        /// <summary>Số renderer có ít nhất một vật liệu được thay.</summary>
        public int Count => _renderers.Count;

        internal void Add(Renderer r, Material[] original)
        {
            _renderers.Add(r);
            _originals.Add(original);
        }

        /// <summary>Trả vật liệu gốc cho mọi renderer còn sống.</summary>
        public void Revert()
        {
            for (int i = 0; i < _renderers.Count; i++)
                if (_renderers[i] != null) _renderers[i].sharedMaterials = _originals[i];
            _renderers.Clear();
            _originals.Clear();
            SkinId = "";
        }
    }

    /// <summary>Bộ vật liệu skin: một vật liệu cho mỗi (skin, độ sáng bộ phận). Huỷ bộ là huỷ vật liệu (renderer còn dùng sẽ mất vật liệu).</summary>
    public sealed class SkinMaterialSet : IDisposable
    {
        /// <summary>Tên shader trong Resources (không đuôi).</summary>
        public const string ShaderResource = "TenTidesSkinSurface";

        private static Shader _shader;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int MetallicId = Shader.PropertyToID("_Metallic");
        private static readonly int SmoothnessId = Shader.PropertyToID("_Smoothness");
        private static readonly int ToneId = Shader.PropertyToID("_Tone");
        private static readonly int PatternTexId = Shader.PropertyToID("_PatternTex");
        private static readonly int PatternScaleId = Shader.PropertyToID("_PatternScale");
        private static readonly int PatternOnId = Shader.PropertyToID("_PatternOn");
        private static readonly int RoughVarId = Shader.PropertyToID("_RoughVar");
        private static readonly int GradOnId = Shader.PropertyToID("_GradOn");
        private static readonly int GradFromId = Shader.PropertyToID("_GradFrom");
        private static readonly int GradToId = Shader.PropertyToID("_GradTo");
        private static readonly int NeonOnId = Shader.PropertyToID("_NeonOn");
        private static readonly int NeonColorId = Shader.PropertyToID("_NeonColor");
        private static readonly int NeonAccentId = Shader.PropertyToID("_NeonAccent");
        private static readonly int NeonTwoToneId = Shader.PropertyToID("_NeonTwoTone");
        private static readonly int NeonGlowId = Shader.PropertyToID("_NeonGlow");
        private static readonly int NeonMaskId = Shader.PropertyToID("_NeonMask");

        private readonly Dictionary<string, Material> _mats = new Dictionary<string, Material>();
        private readonly Func<Material> _fallbackTemplate;
        private bool _disposed;

        /// <param name="fallbackTemplate">Vật liệu URP Lit làm khuôn khi thiếu shader skin (null thì không có dự phòng).</param>
        public SkinMaterialSet(Func<Material> fallbackTemplate = null)
        {
            _fallbackTemplate = fallbackTemplate;
        }

        /// <summary>Bộ dùng chung cho súng trên lính (một vật liệu cho mọi lính cùng skin). Không huỷ trong lúc chạy.</summary>
        public static SkinMaterialSet Shared { get; } = new SkinMaterialSet();

        /// <summary>Shader skin; null nếu thiếu tệp trong Resources.</summary>
        public static Shader SurfaceShader
        {
            get
            {
                if (_shader == null) _shader = Resources.Load<Shader>(ShaderResource);
                return _shader;
            }
        }

        /// <summary>Số vật liệu đang giữ (cho test).</summary>
        public int MaterialCount => _mats.Count;

        /// <summary>Độ sáng theo loại bộ phận (bản web: TONE), suy từ tên vật liệu gốc ("gear:poly" → 0,86).</summary>
        public static float ToneOf(string materialName)
        {
            switch (GearKey(materialName))
            {
                case "steel": return 1.12f;
                case "poly":
                case "polymer": return 0.86f;
                case "wood": return 0.94f;
                case "darkwood": return 0.8f;
                case "bakelite": return 0.8f;
                case "tan": return 1.04f;
                case "olive": return 0.94f;
                default: return 1f;
            }
        }

        private static string GearKey(string materialName)
        {
            if (string.IsNullOrEmpty(materialName)) return "";
            string n = materialName.Replace(" (Instance)", "").Trim().ToLowerInvariant();
            return n.StartsWith("gear:") ? n.Substring(5) : n;
        }

        /// <summary>Bộ phận nhận skin? Kính, ống kính, cao su, đồng thau và vật liệu trong suốt giữ nguyên (như bản web).</summary>
        public static bool IsSkinnable(Material m)
        {
            if (m == null) return false;
            string k = GearKey(m.name);
            if (k.Contains("glass") || k.Contains("lens") || k.Contains("reflex") || k.Contains("rubber") || k.Contains("brass")) return false;
            if (m.HasProperty("_Surface") && m.GetFloat("_Surface") > 0.5f) return false;
            return true;
        }

        /// <summary>Vật liệu của skin ở độ sáng bộ phận <paramref name="tone"/>; null nếu skin lạ hay không dựng được.</summary>
        public Material Get(SkinDef skin, float tone = 1f)
        {
            if (_disposed || skin == null || skin.Finish == null) return null;
            string key = skin.Id + "|" + tone.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
            if (_mats.TryGetValue(key, out Material hit) && hit != null) return hit;
            Material m = Build(skin, tone);
            if (m != null) _mats[key] = m;
            return m;
        }

        private Material Build(SkinDef skin, float tone)
        {
            SkinLook look = SkinLook.Of(skin);
            Shader sh = SurfaceShader;
            if (sh == null) return BuildFallback(skin, look, tone);
            var m = new Material(sh) { name = "skin_" + skin.Id, hideFlags = HideFlags.HideAndDontSave };
            m.SetColor(BaseColorId, look.Base);
            m.SetFloat(MetallicId, look.Metallic);
            m.SetFloat(SmoothnessId, look.Smoothness);
            m.SetFloat(ToneId, tone);
            if (look.Pattern)
            {
                m.SetFloat(PatternOnId, 1f);
                m.SetTexture(PatternTexId, SkinTextures.Tile(skin));
                m.SetFloat(PatternScaleId, look.PatternScale);
                m.SetFloat(RoughVarId, look.RoughVar);
            }

            if (look.Gradient)
            {
                m.SetFloat(GradOnId, 1f);
                m.SetColor(GradFromId, look.GradFrom);
                m.SetColor(GradToId, look.GradTo);
            }

            if (look.Neon)
            {
                m.SetFloat(NeonOnId, 1f);
                m.SetColor(NeonColorId, look.NeonColor);
                m.SetColor(NeonAccentId, look.NeonAccent);
                m.SetFloat(NeonTwoToneId, look.TwoTone ? 1f : 0f);
                m.SetFloat(NeonGlowId, look.Glow);
                m.SetTexture(NeonMaskId, SkinTextures.NeonMask(skin));
            }

            return m;
        }

        /// <summary>Dự phòng khi thiếu shader skin: URP Lit phẳng (neon là một màu phát sáng đều).</summary>
        private Material BuildFallback(SkinDef skin, SkinLook look, float tone)
        {
            Material template = _fallbackTemplate?.Invoke();
            if (template == null) return null;
            var m = new Material(template) { name = "skin_" + skin.Id, hideFlags = HideFlags.HideAndDontSave };
            Color c = look.Base * tone;
            c.a = 1f;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", look.Metallic);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", look.Smoothness);
            if (m.HasProperty("_BumpMap")) m.SetTexture("_BumpMap", null);
            if (look.Pattern && m.HasProperty("_BaseMap"))
            {
                m.SetTexture("_BaseMap", SkinTextures.Tile(skin));
                m.SetTextureScale("_BaseMap", new Vector2(3f, 3f));
            }
            else if (m.HasProperty("_BaseMap"))
            {
                m.SetTexture("_BaseMap", null);
            }

            if (look.Neon && m.HasProperty("_EmissionColor"))
            {
                m.EnableKeyword("_EMISSION");
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                m.SetColor("_EmissionColor", look.NeonColor * Mathf.Max(0.3f, look.Glow * 0.28f));
            }
            else if (m.HasProperty("_EmissionColor"))
            {
                m.SetColor("_EmissionColor", Color.black);
            }

            return m;
        }

        /// <summary>
        /// Phủ skin lên mọi renderer dưới <paramref name="root"/> (chỉ các vật liệu nhận skin). Trả liên kết để gỡ; skin rỗng hay lạ thì
        /// liên kết rỗng (Count = 0) và không đổi gì.
        /// </summary>
        public SkinBinding Bind(Transform root, string skinId)
        {
            var binding = new SkinBinding();
            if (root == null || string.IsNullOrEmpty(skinId) || !Skins.ById.TryGetValue(skinId, out SkinDef skin)) return binding;
            foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
            {
                Material[] original = r.sharedMaterials;
                Material[] next = null;
                for (int i = 0; i < original.Length; i++)
                {
                    if (!IsSkinnable(original[i])) continue;
                    Material m = Get(skin, ToneOf(original[i].name));
                    if (m == null) continue;
                    if (next == null) next = (Material[])original.Clone();
                    next[i] = m;
                }

                if (next == null) continue;
                r.sharedMaterials = next;
                binding.Add(r, original);
            }

            binding.SkinId = binding.Count > 0 ? skinId : "";
            return binding;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            foreach (Material m in _mats.Values)
                if (m != null) Object.DestroyImmediate(m);
            _mats.Clear();
        }
    }
}
