using System;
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

        private static Color Hex(string hex)
        {
            ColorUtility.TryParseHtmlString(hex, out Color c);
            return c;
        }
    }
}
