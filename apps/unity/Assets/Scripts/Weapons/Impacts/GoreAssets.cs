using TenTides.Core.Combat;
using TenTides.Settings;
using UnityEngine;

namespace TenTides.Weapons.Impacts
{
    /// <summary>
    /// Texture + vật liệu decal máu (W24 gore) sinh bằng mã từ <see cref="GoreShapes"/>: không cần tệp ảnh, không Shader.Find.
    /// Atlas 2×2 ô; mỗi loại (<see cref="GoreShape"/>) có bản ướt (đỏ sẫm, bóng) và bản khô (nâu sẫm), cùng bố cục ô
    /// nên đổi ướt → khô chỉ là đổi vật liệu. Sinh lười một lần (ướt và khô dùng chung độ đục).
    /// </summary>
    public static class GoreAssets
    {
        public const int Grid = 2;

        /// <summary>Cạnh một ô (px): vệt văng cần 512 để chấm vài mm còn thấy, loại khác 256 / 128.</summary>
        public static int TileOf(GoreShape shape) => shape == GoreShape.Splatter ? 512 : shape == GoreShape.Drip ? 128 : 256;

        private static readonly Material[] Mats = new Material[8]; // [shape*2 + dry]

        /// <summary>Màu theo độ dày: đỏ nâu sẫm cùng tông máu thấm trên vải (shader lính); khô thì nâu tối hơn.</summary>
        public static Color32 Shade(float a, float thickness, bool dry)
        {
            Color thin = dry ? new Color(0.17f, 0.058f, 0.038f) : new Color(0.34f, 0.055f, 0.035f);
            Color thick = dry ? new Color(0.10f, 0.036f, 0.027f) : new Color(0.20f, 0.022f, 0.016f);
            Color c = Color.Lerp(thin, thick, Mathf.Clamp01(thickness));
            return new Color32((byte)(c.r * 255f), (byte)(c.g * 255f), (byte)(c.b * 255f), (byte)(Mathf.Clamp01(a * (dry ? 0.9f : 0.97f)) * 255f));
        }

        /// <summary>Atlas pixel (RGBA32), cho test và <see cref="Build"/>. Hàng 0 ở dưới như <see cref="DecalVariants.TileUv"/>.</summary>
        public static Color32[] BuildPixels(GoreShape shape, bool dry) => Colorize(Alpha(shape), Grid * TileOf(shape), dry);

        private static readonly float[][] Alphas = new float[4][];

        private static float[] Alpha(GoreShape shape)
        {
            if (Alphas[(int)shape] != null) return Alphas[(int)shape];
            int tile = TileOf(shape), n = Grid * tile;
            var al = new float[n * n];
            for (int v = 0; v < Grid * Grid; v++)
            {
                float[] one = GoreShapes.Raster(shape, tile, v);
                for (int j = 0; j < tile; j++) System.Array.Copy(one, j * tile, al, (v / Grid * tile + j) * n + v % Grid * tile, tile);
            }
            return Alphas[(int)shape] = al;
        }

        private static Color32[] Colorize(float[] al, int n, bool dry)
        {
            var px = new Color32[n * n];
            float f = 14f / n; // cỡ mảng loang không phụ thuộc độ phân giải
            for (int j = 0; j < n; j++)
            {
                for (int i = 0; i < n; i++)
                {
                    float a = al[j * n + i];
                    float mottle = a > 0f ? Mathf.PerlinNoise(i * f, j * f) : 0f; // loang lổ dày / mỏng
                    px[j * n + i] = Shade(a, a * (0.35f + 1.1f * mottle), dry);
                }
            }
            return px;
        }

        private static Texture2D Build(GoreShape shape, bool dry)
        {
            int n = Grid * TileOf(shape);
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, true, false)
            {
                name = "GoreAtlas_" + shape + (dry ? "_Dry" : "_Wet"),
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Trilinear,
                anisoLevel = 4,
                hideFlags = HideFlags.HideAndDontSave,
            };
            tex.SetPixels32(BuildPixels(shape, dry));
            tex.Apply(true, true);
            return tex;
        }

        /// <summary>Vật liệu decal (dùng chung giữa các DecalProjector); null nếu renderer không có shader decal.</summary>
        public static Material Get(GoreShape shape, bool dry)
        {
            int k = (int)shape * 2 + (dry ? 1 : 0);
            if (Mats[k] != null) return Mats[k];

            DecalLibrary lib = DecalLibrary.Active != null ? DecalLibrary.Active : DecalLibrary.Generated;
            Material template = lib != null ? lib.Get(DecalKind.Blood) : null;
            Material m;
            if (template != null) m = new Material(template);
            else
            {
                Shader sh = ShaderLibrary.Find(ShaderLibrary.DecalName);
                if (sh == null) return null;
                m = new Material(sh);
            }
            if (!m.HasProperty("Base_Map")) { Object.Destroy(m); return null; }
            Texture2D tex = Build(shape, dry);
            m.name = tex.name;
            m.hideFlags = HideFlags.HideAndDontSave;
            m.SetTexture("Base_Map", tex);
            Mats[k] = m;
            return m;
        }
    }
}
