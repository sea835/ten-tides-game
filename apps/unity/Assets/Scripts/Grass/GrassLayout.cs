using System;
using TenTides.Settings;
using UnityEngine;

namespace TenTides.GrassView
{
    /// <summary>
    /// Một vòng cỏ: lưới G×G điểm cố định trong ô T×T lặp quanh camera (cùng ý với web Grass.tsx: không lưu vị trí
    /// từng lá, không cấp phát khi camera đi). Vòng gần dày, vòng xa thưa; mờ dần bằng dither ở mép.
    /// </summary>
    public readonly struct GrassRing
    {
        public readonly string Name;
        /// <summary>Cạnh ô lặp (m). Vòng vẽ mọi điểm trong ô quanh camera, nên T/2 ≥ bán kính phủ.</summary>
        public readonly float Tile;
        /// <summary>Mật độ điểm cỏ trên m² trước khi trừ theo bản đồ (lá/m²).</summary>
        public readonly float Density;
        public readonly float FadeInFrom, FadeInTo, FadeOutFrom, FadeOutTo;

        public GrassRing(string name, float tile, float density, float fadeInFrom, float fadeInTo, float fadeOutFrom, float fadeOutTo)
        {
            Name = name;
            Tile = tile;
            Density = density;
            FadeInFrom = fadeInFrom;
            FadeInTo = fadeInTo;
            FadeOutFrom = fadeOutFrom;
            FadeOutTo = fadeOutTo;
        }

        /// <summary>Số điểm (instance) của vòng: G² với G = round(T·√density).</summary>
        public int Grid => Math.Max(1, (int)Math.Round(Tile * Math.Sqrt(Density)));
        public int Count => Grid * Grid;

        /// <summary>Hệ số hiện (0..1) theo khoảng cách ngang tới camera; đúng công thức shader Grass.</summary>
        public float Fade(float distance)
        {
            float fi = GrassLayout.Smooth(FadeInFrom, FadeInTo, distance);
            float fo = 1f - GrassLayout.Smooth(FadeOutFrom, FadeOutTo, distance);
            return fi * fo;
        }
    }

    /// <summary>
    /// Bố trí cỏ theo mức chất lượng (wave L): hai vòng + số lá mỗi khóm (mỗi instance là một khóm 1–3 lá, mỗi lá
    /// 8 đỉnh). Thấp giữ đúng bố trí cũ (1 lá/khóm, 140 725 instance); Cao ít instance hơn nhưng mỗi khóm nhiều lá.
    /// </summary>
    public readonly struct GrassTierLayout
    {
        public readonly GrassRing Near;
        public readonly GrassRing Far;
        /// <summary>Số lá mỗi khóm của vòng gần/xa.</summary>
        public readonly int NearBlades;
        public readonly int FarBlades;

        public GrassTierLayout(GrassRing near, int nearBlades, GrassRing far, int farBlades)
        {
            Near = near;
            Far = far;
            NearBlades = Math.Max(1, nearBlades);
            FarBlades = Math.Max(1, farBlades);
        }

        public int TotalInstances => Near.Count + Far.Count;
        /// <summary>Tổng số đỉnh vertex shader chạy mỗi khung (8 đỉnh/lá).</summary>
        public long TotalVertices => (long)Near.Count * NearBlades * GrassLayout.VerticesPerBlade + (long)Far.Count * FarBlades * GrassLayout.VerticesPerBlade;
        /// <summary>Số lá/m² ở vùng gần.</summary>
        public float NearBladeDensity => Near.Density * NearBlades;
    }

    /// <summary>Hằng số vòng cỏ và bảng màu theo cảnh quan (mẫu web Grass.tsx, màu đọc từ biome của bản đồ).</summary>
    public static class GrassLayout
    {
        /// <summary>Trần tổng số điểm cỏ (đệm GPU và số đỉnh mỗi khung đều bị chặn ở đây).</summary>
        public const int MaxInstances = 150000;

        public static readonly GrassRing Near = new GrassRing("near", tile: 44f, density: 28f,
            fadeInFrom: -2f, fadeInTo: -1f, fadeOutFrom: 18f, fadeOutTo: 22f);

        public static readonly GrassRing Far = new GrassRing("far", tile: 120f, density: 6f,
            fadeInFrom: 16f, fadeInTo: 20f, fadeOutFrom: 50f, fadeOutTo: 56f);

        public static int TotalInstances => Near.Count + Far.Count;

        /// <summary>Số đỉnh mỗi lá (2 cột × 4 hàng).</summary>
        public const int VerticesPerBlade = 8;

        /// <summary>Thấp: đúng bố trí trước wave L (Near/Far, 1 lá mỗi khóm).</summary>
        public static readonly GrassTierLayout Low = new GrassTierLayout(Near, 1, Far, 1);

        /// <summary>
        /// Trung bình (wave M): khóm 3 lá gần (mật độ 14 khóm/m², ≈ 42 lá/m²), xa như cũ. Trước: 20 khóm × 2 lá; số tam giác
        /// đổi +2,5 % nhưng khóm chụm hơn nên đồng giống mảng cỏ hơn là gai rời.
        /// </summary>
        public static readonly GrassTierLayout Medium = new GrassTierLayout(
            new GrassRing("near", tile: 44f, density: 14f, fadeInFrom: -2f, fadeInTo: -1f, fadeOutFrom: 18f, fadeOutTo: 22f), 3,
            Far, 1);

        /// <summary>
        /// Cao (wave M): khóm 5 lá gần (12 khóm/m² ≈ 60 lá/m², bằng trước) và khóm 2 lá xa. Ít instance hơn (23 104 so
        /// với 38 809), cùng số lá và số tam giác (−0,4 %) nhưng chụm thành khóm dày thay vì 3 lá rời.
        /// </summary>
        public static readonly GrassTierLayout High = new GrassTierLayout(
            new GrassRing("near", tile: 44f, density: 12f, fadeInFrom: -2f, fadeInTo: -1f, fadeOutFrom: 18f, fadeOutTo: 22f), 5,
            new GrassRing("far", tile: 120f, density: 4.5f, fadeInFrom: 16f, fadeInTo: 20f, fadeOutFrom: 50f, fadeOutTo: 56f), 2);

        /// <summary>Bố trí theo mức chất lượng (mức lạ dưới Thấp dùng Thấp).</summary>
        public static GrassTierLayout For(GraphicsQuality quality)
        {
            switch (quality)
            {
                case GraphicsQuality.High: return High;
                case GraphicsQuality.Medium: return Medium;
                default: return Low;
            }
        }

        /// <summary>Hermite smoothstep như HLSL, có kẹp; to ≤ from thì coi như bước nhảy.</summary>
        public static float Smooth(float from, float to, float x)
        {
            if (to <= from) return x >= to ? 1f : 0f;
            float t = Mathf.Clamp01((x - from) / (to - from));
            return t * t * (3f - 2f * t);
        }

        /// <summary>Mật độ hiệu dụng (lá/m²) ở khoảng cách d: tổng hai vòng nhân hệ số hiện.</summary>
        public static float EffectiveDensity(float distance) => Near.Density * Near.Fade(distance) + Far.Density * Far.Fade(distance);

        /// <summary>Màu (sRGB) lúc xanh và lúc khô cho từng cảnh quan; biome lạ rơi về bảng mặc định.</summary>
        public static void PaletteFor(string biome, out Color lush, out Color dry)
        {
            switch ((biome ?? "").ToLowerInvariant())
            {
                case "desert":
                    lush = Hex("#7d7a46"); dry = Hex("#b09c60"); return;
                case "snow":
                    lush = Hex("#8a9184"); dry = Hex("#d2d5cf"); return;
                case "mud":
                    lush = Hex("#5a6a32"); dry = Hex("#8a7448"); return;
                case "jungle":
                    lush = Hex("#3a6e28"); dry = Hex("#7a8a3a"); return;
                case "temperate":
                    lush = Hex("#5a7d30"); dry = Hex("#958d52"); return;
                default:
                    lush = Hex("#557a32"); dry = Hex("#8f8150"); return;
            }
        }

        /// <summary>Mật độ cỏ mặc định khi không có kênh cỏ trong vân đất (sa mạc thưa, tuyết gần trống).</summary>
        public static float DefaultDensityFor(string biome)
        {
            switch ((biome ?? "").ToLowerInvariant())
            {
                case "desert": return 0.35f;
                case "snow": return 0.05f;
                case "mud": return 0.15f;
                default: return 0.6f;
            }
        }

        /// <summary>Độ khô nền theo cảnh quan (0 = xanh, 1 = rơm).</summary>
        public static float DrynessFor(string biome)
        {
            switch ((biome ?? "").ToLowerInvariant())
            {
                case "desert": return 0.85f;
                case "snow": return 0.25f;
                case "mud": return 0.5f;
                default: return 0f;
            }
        }

        /// <summary>Màu sRGB trung bình của từng lớp vân đất Poly Haven (khớp TerrainBiomeSets), dùng khi trộn màu gốc cỏ.</summary>
        public static Color LayerMeanColor(string layerName)
        {
            switch (layerName ?? "")
            {
                case "terrain_sand": return new Color(0.423f, 0.377f, 0.309f);
                case "terrain_grass": return new Color(0.311f, 0.241f, 0.083f);
                case "terrain_rock": return new Color(0.513f, 0.412f, 0.315f);
                case "terrain_dirt": return new Color(0.388f, 0.322f, 0.244f);
                case "terrain_sandstone": return new Color(0.820f, 0.631f, 0.453f);
                case "terrain_snow": return new Color(0.648f, 0.647f, 0.655f);
                case "terrain_mud": return new Color(0.325f, 0.288f, 0.232f);
                case "terrain_mud_leaves": return new Color(0.395f, 0.329f, 0.201f);
                case "terrain_forest_ground": return new Color(0.416f, 0.352f, 0.265f);
                case "terrain_forest_leaves": return new Color(0.556f, 0.440f, 0.229f);
                case "terrain_mud_rocks": return new Color(0.319f, 0.276f, 0.210f);
                case "terrain_burned": return new Color(0.385f, 0.335f, 0.286f);
                case "terrain_dry_rocks": return new Color(0.583f, 0.452f, 0.307f);
                case "terrain_forest_floor": return new Color(0.631f, 0.501f, 0.343f);
                case "terrain_leaf_litter": return new Color(0.448f, 0.303f, 0.204f);
                case "terrain_path": return new Color(0.554f, 0.505f, 0.388f);
                case "terrain_meadow": return new Color(0.446f, 0.381f, 0.143f);
                case "terrain_gravel": return new Color(0.314f, 0.244f, 0.172f);
                default: return new Color(0.45f, 0.45f, 0.35f);
            }
        }

        private static Color Hex(string hex)
        {
            ColorUtility.TryParseHtmlString(hex, out Color c);
            return c;
        }
    }
}
