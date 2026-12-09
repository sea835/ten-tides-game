using System.Collections.Generic;
using UnityEngine;

namespace TenTides.VehiclesView
{
    /// <summary>
    /// Texture thủ tục cho xích xe tăng (không dùng AssetDatabase nên chạy được cả trong bản build):
    /// họa tiết guốc xích lặp theo trục U (dọc xích), albedo có bùn bám và normal map suy từ bản đồ độ cao.
    /// Cuộn xích bằng cách dịch offset U của _BaseMap_ST.
    /// </summary>
    public static class TreadTextures
    {
        /// <summary>Số guốc xích trong một lần lặp texture.</summary>
        public const int LugsPerTile = 4;
        private const int SizeU = 128;
        private const int SizeV = 64;

        /// <summary>Tạo albedo và normal map của xích.</summary>
        public static void CreateTrack(List<Object> owned, out Texture2D albedo, out Texture2D normal)
        {
            float[] h = new float[SizeU * SizeV];
            var col = new Color[SizeU * SizeV];
            for (int y = 0; y < SizeV; y++)
            {
                float v = (y + 0.5f) / SizeV;
                for (int x = 0; x < SizeU; x++)
                {
                    float u = (x + 0.5f) / SizeU;
                    float ph = Mathf.Repeat(u * LugsPerTile, 1f);

                    // Guốc xích nổi giữa mỗi chu kỳ, rãnh giữa hai guốc.
                    float lug = Smooth(0.07f, 0.20f, ph) * (1f - Smooth(0.70f, 0.86f, ph));
                    // Răng dẫn hướng ở giữa bản xích nằm trong rãnh.
                    float horn = Mathf.Exp(-Mathf.Pow((v - 0.5f) / 0.08f, 2f)) * (1f - lug);
                    // Chốt nối hai mép bản xích.
                    float pinCore = (1f - Smooth(0.03f, 0.07f, Mathf.Abs(ph - 0.46f))) * (1f - Smooth(0.0f, 0.07f, Mathf.Min(v, 1f - v) - 0.04f));
                    float noise = Hash(x, y) * 0.04f;
                    float height = lug * 0.8f + horn * 0.55f + pinCore * 0.35f + noise;
                    h[y * SizeU + x] = height;

                    // Bùn bám chủ yếu trong rãnh.
                    float mudMask = Mathf.Clamp01(FbmPeriodic(u, v) * 1.6f - 0.55f) * (0.35f + 0.65f * (1f - lug));
                    Color metal = Color.Lerp(new Color(0.075f, 0.07f, 0.065f), new Color(0.25f, 0.23f, 0.20f), lug);
                    metal = Color.Lerp(metal, new Color(0.31f, 0.27f, 0.22f), pinCore * 0.5f);
                    Color mud = new Color(0.30f, 0.23f, 0.15f);
                    Color c = Color.Lerp(metal, mud, mudMask * 0.75f);
                    c.a = 1f;
                    col[y * SizeU + x] = c;
                }
            }

            albedo = new Texture2D(SizeU, SizeV, TextureFormat.RGBA32, true, false)
            {
                name = "Tread_Albedo",
                wrapModeU = TextureWrapMode.Repeat,
                wrapModeV = TextureWrapMode.Clamp,
                filterMode = FilterMode.Trilinear,
                anisoLevel = 8,
            };
            albedo.SetPixels(col);
            albedo.Apply(true, false);

            var nrm = new Color[SizeU * SizeV];
            const float strength = 4.0f;
            for (int y = 0; y < SizeV; y++)
            {
                for (int x = 0; x < SizeU; x++)
                {
                    float hl = h[y * SizeU + (x + SizeU - 1) % SizeU];
                    float hr = h[y * SizeU + (x + 1) % SizeU];
                    float hd = h[Mathf.Max(0, y - 1) * SizeU + x];
                    float hu = h[Mathf.Min(SizeV - 1, y + 1) * SizeU + x];
                    Vector3 n = new Vector3((hl - hr) * strength, (hd - hu) * strength, 1f).normalized;
                    nrm[y * SizeU + x] = new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f, 1f);
                }
            }
            normal = new Texture2D(SizeU, SizeV, TextureFormat.RGBA32, true, true)
            {
                name = "Tread_Normal",
                wrapModeU = TextureWrapMode.Repeat,
                wrapModeV = TextureWrapMode.Clamp,
                filterMode = FilterMode.Trilinear,
                anisoLevel = 8,
            };
            normal.SetPixels(nrm);
            normal.Apply(true, false);
            owned.Add(albedo);
            owned.Add(normal);
        }

        /// <summary>
        /// Texture vết xích trên đất: kênh alpha là hình vết (hai gờ ngoài đậm, các vạch ngang theo guốc xích), màu nâu sẫm.
        /// Trục V chạy dọc vết và lặp.
        /// </summary>
        public static Texture2D CreateMark(List<Object> owned)
        {
            const int w = 32, hgt = 64;
            var col = new Color[w * hgt];
            for (int y = 0; y < hgt; y++)
            {
                float v = (y + 0.5f) / hgt;
                float bar = Smooth(0.05f, 0.18f, Mathf.Repeat(v * 2f, 1f)) * (1f - Smooth(0.58f, 0.74f, Mathf.Repeat(v * 2f, 1f)));
                for (int x = 0; x < w; x++)
                {
                    float u = (x + 0.5f) / w;
                    float edge = 1f - Smooth(0.0f, 0.12f, Mathf.Min(u, 1f - u));
                    float across = Smooth(0.0f, 0.10f, Mathf.Min(u, 1f - u));
                    float a = across * (0.45f + 0.55f * bar);
                    a = Mathf.Max(a, edge * 0.25f);
                    a *= 0.85f + 0.15f * Hash(x, y);
                    col[y * w + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(a));
                }
            }
            var tex = new Texture2D(w, hgt, TextureFormat.RGBA32, true, false)
            {
                name = "TrackMark",
                wrapModeU = TextureWrapMode.Clamp,
                wrapModeV = TextureWrapMode.Repeat,
                filterMode = FilterMode.Trilinear,
            };
            tex.SetPixels(col);
            tex.Apply(true, false);
            owned.Add(tex);
            return tex;
        }

        private static float Smooth(float a, float b, float x)
        {
            float t = Mathf.Clamp01((x - a) / Mathf.Max(1e-5f, b - a));
            return t * t * (3f - 2f * t);
        }

        private static float Hash(int x, int y)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xFFFF) / 65535f;
            }
        }

        /// <summary>Nhiễu fbm tuần hoàn theo u (đi vòng tròn trong không gian nhiễu) để texture ghép liền khi lặp.</summary>
        private static float FbmPeriodic(float u, float v)
        {
            float ang = u * Mathf.PI * 2f;
            float cx = Mathf.Cos(ang);
            float cy = Mathf.Sin(ang);
            float a = 0.5f, f = 1f, sum = 0f;
            for (int i = 0; i < 4; i++)
            {
                sum += a * Mathf.PerlinNoise(cx * 1.3f * f + v * 2.5f * f + 17.3f, cy * 1.3f * f + 4.1f + i * 3.7f);
                a *= 0.5f;
                f *= 2f;
            }
            return sum / 0.9375f;
        }
    }
}
