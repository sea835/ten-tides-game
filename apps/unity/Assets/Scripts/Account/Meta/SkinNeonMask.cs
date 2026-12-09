// Mặt nạ phát sáng của skin neon: đường mạch điện trắng trên nền đen, lặp được, nướng sẵn thành mảng điểm ảnh 256×256.
// Cùng bộ sinh số ngẫu nhiên có seed (mulberry32) và cùng thứ tự gọi với bản web nên cùng skin ra cùng đường mạch trên mọi máy.
// Neon hai màu: kênh đỏ là màu chính, kênh xanh lá là màu phụ (shader tô theo kênh nào sáng hơn).
// TS: apps/client/src/game/skinMaterials.ts dòng 27–38 (seeded), 328–380 (drawNeonMask)
using System;
using UnityEngine;

namespace TenTides.Account.Meta
{
    public static class SkinNeonMask
    {
        public const int Size = 256;
        private const int Step = 32;

        /// <summary>Bộ sinh số mulberry32 khởi từ chuỗi (FNV-1a), trả số trong [0, 1).</summary>
        public sealed class Rng
        {
            private uint _a;

            public Rng(string text)
            {
                uint h = 2166136261u;
                foreach (char c in text) h = unchecked((h ^ c) * 16777619u);
                _a = h;
            }

            public double Next()
            {
                unchecked
                {
                    _a += 0x6d2b79f5u;
                    uint t = _a;
                    t = (t ^ (t >> 15)) * (t | 1u);
                    t ^= t + (t ^ (t >> 7)) * (t | 61u);
                    return (t ^ (t >> 14)) / 4294967296.0;
                }
            }
        }

        /// <summary>Khoá seed của skin (cùng khoá bản web: "neon:" + id skin).</summary>
        public static string SeedKey(string skinId) => "neon:" + skinId;

        /// <summary>Nướng mặt nạ: mảng Size × Size, dòng 0 ở trên. Một màu thì r = g = b; hai màu thì đỏ/xanh lá xen kẽ theo đường.</summary>
        public static Color32[] Bake(string skinId, bool twoTone)
        {
            var rng = new Rng(SeedKey(skinId));
            var r = new float[Size * Size];
            var g = new float[Size * Size];
            for (int i = 0; i < 16; i++)
            {
                float x = (float)Math.Floor(rng.Next() * 8) * Step;
                float y = (float)Math.Floor(rng.Next() * 8) * Step;
                var pts = new Vector2[5];
                pts[0] = new Vector2(x, y);
                for (int s = 0; s < 4; s++)
                {
                    // Đường mạch chỉ đi ngang, dọc hoặc chéo 45 độ.
                    int dir = (int)Math.Floor(rng.Next() * 3);
                    float len = Step * (1 + (int)Math.Floor(rng.Next() * 2));
                    if (dir == 0) x += len;
                    else if (dir == 1) y += len;
                    else { x += len; y += len; }
                    pts[s + 1] = new Vector2(x, y);
                }

                float width = 1.5f + (float)rng.Next() * 2.5f;
                // Hai màu: đường chẵn mực đỏ (#ff0000, màu chính), đường lẻ mực xanh lá (#00ff00, màu phụ).
                float[] ink = twoTone && i % 2 != 0 ? g : r;
                for (int dx = -Size; dx <= Size; dx += Size)
                {
                    for (int dy = -Size; dy <= Size; dy += Size)
                    {
                        for (int s = 0; s < 4; s++) Segment(ink, pts[s] + new Vector2(dx, dy), pts[s + 1] + new Vector2(dx, dy), width * 0.5f);
                        Dot(ink, pts[4] + new Vector2(dx, dy), width + 1.5f);
                    }
                }
            }

            var px = new Color32[Size * Size];
            for (int row = 0; row < Size; row++)
            {
                for (int col = 0; col < Size; col++)
                {
                    int k = row * Size + col;
                    byte rb = (byte)Mathf.RoundToInt(Mathf.Clamp01(r[k]) * 255f);
                    byte gb = twoTone ? (byte)Mathf.RoundToInt(Mathf.Clamp01(g[k]) * 255f) : rb;
                    px[k] = new Color32(rb, gb, twoTone ? (byte)0 : rb, 255);
                }
            }

            return px;
        }

        private static void Segment(float[] buf, Vector2 a, Vector2 b, float half)
        {
            int x0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.x, b.x) - half - 1f));
            int x1 = Mathf.Min(Size - 1, Mathf.CeilToInt(Mathf.Max(a.x, b.x) + half + 1f));
            int y0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.y, b.y) - half - 1f));
            int y1 = Mathf.Min(Size - 1, Mathf.CeilToInt(Mathf.Max(a.y, b.y) + half + 1f));
            Vector2 ab = b - a;
            float len2 = Mathf.Max(1e-6f, ab.sqrMagnitude);
            for (int y = y0; y <= y1; y++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    Vector2 p = new Vector2(x + 0.5f, y + 0.5f);
                    float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / len2);
                    float d = (p - (a + ab * t)).magnitude;
                    float cov = Mathf.Clamp01(half + 0.5f - d);
                    int k = y * Size + x;
                    if (cov > buf[k]) buf[k] = cov;
                }
            }
        }

        private static void Dot(float[] buf, Vector2 c, float radius)
        {
            int x0 = Mathf.Max(0, Mathf.FloorToInt(c.x - radius - 1f));
            int x1 = Mathf.Min(Size - 1, Mathf.CeilToInt(c.x + radius + 1f));
            int y0 = Mathf.Max(0, Mathf.FloorToInt(c.y - radius - 1f));
            int y1 = Mathf.Min(Size - 1, Mathf.CeilToInt(c.y + radius + 1f));
            for (int y = y0; y <= y1; y++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    float d = (new Vector2(x + 0.5f, y + 0.5f) - c).magnitude;
                    float cov = Mathf.Clamp01(radius + 0.5f - d);
                    int k = y * Size + x;
                    if (cov > buf[k]) buf[k] = cov;
                }
            }
        }
    }
}
