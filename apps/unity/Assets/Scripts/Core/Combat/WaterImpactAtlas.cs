using System;

namespace TenTides.Core.Combat
{
    public enum WaterSprite { Clump, Spray, Lace, Needle, Silt, Hoop }

    /// <summary>
    /// Công tắc A/B của phần giảm giá dưới nước (W29), để ở Core vì Bench, WaterView và Weapons đều thấy. Bản chơi luôn bật;
    /// `-tt-ab dive:xxx` tắt riêng từng tối ưu (trở về cách W28).
    /// </summary>
    public static class DiveOpt
    {
        /// <summary>Camera chìm sâu thì không tính mép sóng cho từng điểm ảnh.</summary>
        public static bool FlatSurface = true;
        /// <summary>Mặt nước nhìn từ dưới rẽ sớm trong shader.</summary>
        public static bool UnderSide = true;
        /// <summary>Chỉ để đo: tắt hẳn pass trong nước (hình đổi).</summary>
        public static bool Pass = true;

        public static bool Set(string name, bool off)
        {
            switch (name)
            {
                case "dive:flat": FlatSurface = !off; return true;
                case "dive:under": UnderSide = !off; return true;
                case "dive:pass": Pass = !off; return true;
                default: return false;
            }
        }
    }

    /// <summary>
    /// Nướng alpha cho atlas hạt nước lúc tải (thuần, tất định): mỗi hàng một biến thể, mỗi cột một mức xói (hạt chạy qua các
    /// cột theo tuổi nên tan bằng cách rách ra, không chỉ mờ đi). Viền mỗi ô luôn trong suốt.
    /// </summary>
    public static class WaterImpactAtlas
    {
        public const int Columns = 8;
        public const int Rows = 4;

        public static byte[] Bake(WaterSprite kind, int cell)
        {
            var alpha = new byte[cell * Columns * cell * Rows];
            var density = new float[cell * cell];
            for (int row = 0; row < Rows; row++)
            {
                int seed = 17 + row * 101 + (int)kind * 1009;
                Density(kind, cell, seed, density);
                for (int col = 0; col < Columns; col++)
                {
                    float k = col / (float)(Columns - 1);
                    float cut = kind == WaterSprite.Silt ? 0.02f + 0.25f * k : 0.06f + 0.55f * k;
                    float gain = kind == WaterSprite.Silt ? 1.3f : 3.5f;
                    for (int y = 0; y < cell; y++)
                    {
                        for (int x = 0; x < cell; x++)
                        {
                            float a = Clamp01((density[y * cell + x] - cut) * gain);
                            alpha[(row * cell + y) * cell * Columns + col * cell + x] = (byte)(a * 255f + 0.5f);
                        }
                    }
                }
            }
            return alpha;
        }

        private static void Density(WaterSprite kind, int cell, int seed, float[] into)
        {
            var dots = new float[40 * 3];
            for (int i = 0; i < 40; i++)
            {
                float a = Hash(i, 1, seed) * 6.2832f, r = (float)Math.Sqrt(Hash(i, 2, seed)) * 0.78f;
                dots[i * 3] = (float)Math.Cos(a) * r;
                dots[i * 3 + 1] = (float)Math.Sin(a) * r;
                dots[i * 3 + 2] = 0.03f + 0.1f * Hash(i, 3, seed) * Hash(i, 4, seed);
            }

            for (int y = 0; y < cell; y++)
            {
                float v = (y + 0.5f) / cell * 2f - 1f;
                for (int x = 0; x < cell; x++)
                {
                    float u = (x + 0.5f) / cell * 2f - 1f;
                    float wu = u + (Fbm(u * 2.3f, v * 2.3f, seed) - 0.5f) * 0.9f;
                    float wv = v + (Fbm(u * 2.3f, v * 2.3f, seed + 7) - 0.5f) * 0.9f;
                    float r = (float)Math.Sqrt(wu * wu + wv * wv);
                    float grain = Fbm(u * 6f, v * 6f, seed + 13);
                    float d;
                    switch (kind)
                    {
                        case WaterSprite.Clump:
                            d = Clamp01(1.15f - r * 1.35f) * (0.1f + 0.8f * grain + 0.95f * Fbm(u * 13f, v * 13f, seed + 19)) * 0.85f;
                            break;
                        case WaterSprite.Spray:
                            d = Clamp01(1f - r * 1.6f) * grain * 0.9f;
                            for (int i = 0; i < 40; i++)
                            {
                                float dx = u - dots[i * 3], dy = v - dots[i * 3 + 1];
                                float q = 1f - (float)Math.Sqrt(dx * dx + dy * dy) / dots[i * 3 + 2];
                                if (q * 1.4f > d) d = q * 1.4f;
                            }
                            break;
                        case WaterSprite.Lace:
                            float edge = Cell((u + (wu - u) * 0.6f) * 6.5f, (v + (wv - v) * 0.6f) * 6.5f, seed);
                            d = Clamp01(1f - edge * 2.4f) * Clamp01(1.2f - r * 1.35f) * Clamp01(grain * 2.6f - 0.6f);
                            break;
                        case WaterSprite.Hoop: // gờ bọt mảnh, đứt quãng theo nhiễu
                            float rr = (float)Math.Sqrt(u * u + v * v) + (grain - 0.5f) * 0.1f;
                            d = Clamp01(1f - Math.Abs(rr - 0.8f) * 14f) * Clamp01(Fbm(u * 4f, v * 4f, seed + 23) * 2.6f - 0.75f);
                            break;
                        case WaterSprite.Needle:
                            float t = (v + 1f) * 0.5f; // 0 gốc → 1 ngọn
                            float half = 0.55f - 0.45f * t;
                            float off = u + (Fbm(u, v * 4f, seed + 3) - 0.5f) * 0.45f * t;
                            d = Clamp01(1f - Math.Abs(off) / half) * (0.55f + 0.9f * grain) * Clamp01((1f - t) * 3f);
                            break;
                        default:
                            d = Clamp01(1.05f - r * 1.15f) * (0.35f + 0.8f * grain);
                            break;
                    }
                    float border = Clamp01((1f - Math.Max(Math.Abs(u), Math.Abs(v))) * 7f - 0.3f);
                    into[y * cell + x] = d * border;
                }
            }
        }

        private static float Clamp01(float x) => x < 0f ? 0f : x > 1f ? 1f : x;

        private static float Hash(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1442695041);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xFFFFFF) / 16777216f;
            }
        }

        private static float Noise(float x, float y, int seed)
        {
            int xi = (int)Math.Floor(x), yi = (int)Math.Floor(y);
            float fx = x - xi, fy = y - yi;
            fx = fx * fx * (3f - 2f * fx);
            fy = fy * fy * (3f - 2f * fy);
            float a = Hash(xi, yi, seed), b = Hash(xi + 1, yi, seed), c = Hash(xi, yi + 1, seed), d = Hash(xi + 1, yi + 1, seed);
            return a + (b - a) * fx + (c - a) * fy + (a - b - c + d) * fx * fy;
        }

        private static float Fbm(float x, float y, int seed) =>
            Noise(x, y, seed) * 0.55f + Noise(x * 2.1f, y * 2.1f, seed + 1) * 0.3f + Noise(x * 4.3f, y * 4.3f, seed + 2) * 0.15f;

        /// <summary>Khoảng cách F2 − F1 của nhiễu ô: gần 0 ở mép ô (sợi bọt).</summary>
        private static float Cell(float x, float y, int seed)
        {
            int xi = (int)Math.Floor(x), yi = (int)Math.Floor(y);
            float f1 = 9f, f2 = 9f;
            for (int j = yi - 1; j <= yi + 1; j++)
            {
                for (int i = xi - 1; i <= xi + 1; i++)
                {
                    float dx = i + Hash(i, j, seed + 31) - x, dy = j + Hash(i, j, seed + 57) - y;
                    float d = (float)Math.Sqrt(dx * dx + dy * dy);
                    if (d < f1) { f2 = f1; f1 = d; }
                    else if (d < f2) f2 = d;
                }
            }
            return f2 - f1;
        }
    }

    /// <summary>Đoán hướng và tốc độ người lội từ các điểm Wake liên tiếp (WaterHit không mang vận tốc).</summary>
    public sealed class WaterWakeTracker
    {
        private struct Slot { public float X, Z; public double At; public bool Used; }
        private readonly Slot[] _slots = new Slot[24];

        public bool Step(float x, float z, double now, out float dirX, out float dirZ, out float speed)
        {
            dirX = dirZ = speed = 0f;
            int best = -1, oldest = 0;
            float bestSq = 1.5f * 1.5f;
            for (int i = 0; i < _slots.Length; i++)
            {
                if (!_slots[i].Used || _slots[i].At < _slots[oldest].At) oldest = i;
                double age = now - _slots[i].At;
                if (!_slots[i].Used || age <= 0.02 || age > 0.7) continue;
                float dx = x - _slots[i].X, dz = z - _slots[i].Z, sq = dx * dx + dz * dz;
                if (sq < bestSq) { bestSq = sq; best = i; }
            }

            bool moving = best >= 0 && bestSq > 0.01f;
            if (moving)
            {
                float len = (float)Math.Sqrt(bestSq);
                dirX = (x - _slots[best].X) / len;
                dirZ = (z - _slots[best].Z) / len;
                speed = len / (float)(now - _slots[best].At);
            }
            _slots[best >= 0 ? best : oldest] = new Slot { X = x, Z = z, At = now, Used = true };
            return moving;
        }
    }
}
