// Hình học thuần của các decal / vệt máu (W24 gore): mỗi hàm trả độ đục 0–1 tại (u,v) ∈ [0,1]². Unity chỉ việc lấp pixel.
// Vệt văng: lõi bụi mịn ở dưới, chấm to nhỏ toả về +v (hướng đạn). Vết đất: đốm + chấm vây quanh. Vệt chảy: sọc dọc có giọt đọng đáy.
// Vũng: viền gợn không đều. Vệt mép màn hình: mảng nhoè bám cạnh v = 0,5, lan về +v.
using System;

namespace TenTides.Core.Combat
{
    public enum GoreShape { Splatter, Puddle, Floor, Drip }

    public static class GoreShapes
    {
        public const int Variants = 4;

        private static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;
        private static float Smooth(float e0, float e1, float x) => Smooth01((x - e0) / (e1 - e0));
        private static float Smooth01(float u) { u = Clamp01(u); return u * u * (3f - 2f * u); }

        /// <summary>Số giả ngẫu nhiên ổn định 0–1 theo (variant, i).</summary>
        public static float Hash(int variant, int i)
        {
            unchecked
            {
                uint h = (uint)(variant * 73856093) ^ (uint)(i * 19349663) ^ 0x9E3779B9u;
                h ^= h >> 16; h *= 0x85EBCA6Bu; h ^= h >> 13; h *= 0xC2B2AE35u; h ^= h >> 16;
                return (h & 0xFFFFFF) / (float)0x1000000;
            }
        }

        private static float Window(float x, float y)
        {
            float m = Math.Max(Math.Abs(x), Math.Abs(y));
            return 1f - Smooth(0.86f, 0.98f, m);
        }

        private static float Ball(float x, float y, float cx, float cy, float r, float stretchY = 1f)
        {
            float dx = x - cx, dy = (y - cy) / stretchY;
            return r * r / (dx * dx + dy * dy + 1e-4f);
        }

        /// <summary>Vũng máu: bán kính theo góc có 3 hài hoà + vài giọt rơi quanh mép.</summary>
        public static float PuddleAlpha(float u, float v, int variant)
        {
            float x = (u - 0.5f) * 2f, y = (v - 0.5f) * 2f;
            float d = (float)Math.Sqrt(x * x + y * y);
            float th = (float)Math.Atan2(y, x);
            float a = Hash(variant, 1) * 6.2831853f, b = Hash(variant, 2) * 6.2831853f, c = Hash(variant, 3) * 6.2831853f;
            float r = 0.60f + 0.09f * (float)Math.Sin(2 * th + a) + 0.07f * (float)Math.Sin(3 * th + b) + 0.045f * (float)Math.Sin(5 * th + c);
            float body = 1f - Smooth(0.80f, 1.0f, d / r);
            float drops = 0f;
            for (int k = 0; k < 5; k++)
            {
                float ang = Hash(variant, 10 + k) * 6.2831853f;
                float dist = r * (1.12f + 0.2f * Hash(variant, 20 + k));
                float rr = 0.035f + 0.04f * Hash(variant, 30 + k);
                drops = Math.Max(drops, Smooth(0.8f, 1.1f, Ball(x, y, (float)Math.Cos(ang) * dist, (float)Math.Sin(ang) * dist, rr)));
            }
            return Math.Max(body, drops) * Window(x, y);
        }

        /// <summary>Ảnh độ đục size×size (hàng 0 ở dưới) của một biến thể.</summary>
        public static float[] Raster(GoreShape shape, int size, int variant)
        {
            var a = new float[size * size];
            if (shape == GoreShape.Puddle)
            {
                for (int j = 0; j < size; j++)
                    for (int i = 0; i < size; i++)
                        a[j * size + i] = PuddleAlpha((i + 0.5f) / size, (j + 0.5f) / size, variant);
                return a;
            }

            if (shape == GoreShape.Splatter) Spatter(a, size, variant);
            else if (shape == GoreShape.Floor) FloorDrops(a, size, variant);
            else Drip(a, size, variant);

            for (int j = 0; j < size; j++)
            {
                float y = (j + 0.5f) / size * 2f - 1f;
                for (int i = 0; i < size; i++) a[j * size + i] *= Window((i + 0.5f) / size * 2f - 1f, y);
            }
            return a;
        }

        // Elip mép hơi méo, khử răng cưa theo bán kính nhỏ tính bằng điểm ảnh (chấm dưới 1 px thì mờ đi chứ không mất).
        private static void Dot(float[] a, int size, float cx, float cy, float major, float minor, float angle, float alpha, float phase)
        {
            float half = size * 0.5f;
            float reach = Math.Max(major, minor) * 1.3f + 2f / size;
            int i0 = Math.Max(0, (int)((cx - reach + 1f) * half)), i1 = Math.Min(size - 1, (int)((cx + reach + 1f) * half));
            int j0 = Math.Max(0, (int)((cy - reach + 1f) * half)), j1 = Math.Min(size - 1, (int)((cy + reach + 1f) * half));
            float c = (float)Math.Cos(angle), s = (float)Math.Sin(angle);
            float minorPx = minor * half;
            for (int j = j0; j <= j1; j++)
            {
                float y = (j + 0.5f) / half - 1f - cy;
                for (int i = i0; i <= i1; i++)
                {
                    float x = (i + 0.5f) / half - 1f - cx;
                    float al = (x * c + y * s) / major, pe = (y * c - x * s) / minor;
                    float e = (float)Math.Sqrt(al * al + pe * pe);
                    if (e > 1.6f) continue;
                    float th = (float)Math.Atan2(pe, al);
                    e /= 1f + 0.08f * (float)Math.Sin(3f * th + phase) + 0.04f * (float)Math.Sin(5f * th + 2f * phase);
                    float cov = Clamp01((1f - e) * minorPx + 0.5f) * alpha;
                    int k = j * size + i;
                    if (cov > a[k]) a[k] = cov;
                }
            }
        }

        private static float Noise(float x, float y, int seed)
        {
            int xi = (int)Math.Floor(x), yi = (int)Math.Floor(y);
            float fx = Smooth01(x - xi), fy = Smooth01(y - yi);
            float n00 = Hash(seed, xi * 311 + yi), n10 = Hash(seed, (xi + 1) * 311 + yi);
            float n01 = Hash(seed, xi * 311 + yi + 1), n11 = Hash(seed, (xi + 1) * 311 + yi + 1);
            float u = n00 + (n10 - n00) * fx, w = n01 + (n11 - n01) * fx;
            return u + (w - u) * fy;
        }

        private static void Spatter(float[] a, int size, int v)
        {
            const float oy = -0.45f;
            // Quầng bụi: đậm ở giữa, tan dần, lốm đốm theo nhiễu nên không có viền.
            for (int j = 0; j < size; j++)
            {
                float y = (j + 0.5f) / size * 2f - 1f - oy;
                if (y < -0.35f || y > 0.5f) continue;
                for (int i = 0; i < size; i++)
                {
                    float x = (i + 0.5f) / size * 2f - 1f;
                    float ys = y > 0f ? y / 1.5f : y;
                    float d2 = (x * x + ys * ys) / (0.12f * 0.12f);
                    if (d2 > 6f) continue;
                    float grain = Noise(x * 70f, y * 70f, v) * 0.65f + Noise(x * 22f, y * 22f, v + 9) * 0.65f;
                    a[j * size + i] = Clamp01((float)Math.Exp(-d2) * 1.9f * grain - 0.08f);
                }
            }
            // Chấm li ti quanh lõi.
            for (int k = 0; k < 650; k++)
            {
                float r = 0.23f * (float)Math.Pow(Hash(v, 1000 + k), 0.8) + 0.004f;
                float th = Hash(v, 2000 + k) * 6.2831853f;
                float cy = (float)Math.Sin(th) * r;
                if (cy > 0f) cy *= 1.6f;
                float rr = 0.0032f + 0.006f * (float)Math.Pow(Hash(v, 3000 + k), 3);
                Dot(a, size, (float)Math.Cos(th) * r, oy + cy, rr * 1.2f, rr, th, 0.55f + 0.45f * Hash(v, 4000 + k), k);
            }
            // Vài mảng ướt dày ở tâm.
            Dot(a, size, 0f, oy, 0.055f, 0.044f, Hash(v, 1) * 6.28f, 1f, v + 1);
            for (int k = 0; k < 9; k++)
            {
                float th = Hash(v, 10 + k) * 6.2831853f, r = 0.02f + 0.07f * Hash(v, 20 + k);
                float rr = 0.012f + 0.026f * Hash(v, 30 + k);
                Dot(a, size, (float)Math.Cos(th) * r, oy + (float)Math.Sin(th) * r, rr * 1.4f, rr, th, 0.95f, k);
            }
            // Giọt bay: đa số rất nhỏ, ít giọt to; chỉ giọt ở xa mới kéo dài theo hướng bay.
            for (int k = 0; k < 330; k++)
            {
                float t = (float)Math.Pow(Hash(v, 100 + k), 1.5);
                float th = 1.5707963f + (Hash(v, 200 + k) - 0.5f) * (3.0f - 1.7f * t);
                float dist = 0.07f + 1.15f * t * (0.75f + 0.25f * Hash(v, 250 + k));
                float h = Hash(v, 300 + k);
                float rr = 0.0034f + 0.017f * (float)Math.Pow(h, 7);
                bool far = t > 0.5f;
                float stretch = 1f + 0.5f * Hash(v, 400 + k) + (far ? 3f * (t - 0.5f) * Hash(v, 500 + k) : 0f);
                float ang = far ? th : Hash(v, 600 + k) * 6.2831853f;
                Dot(a, size, (float)Math.Cos(th) * dist, oy + (float)Math.Sin(th) * dist, rr * stretch, rr, ang, 0.85f + 0.15f * Hash(v, 700 + k), k);
            }
        }

        private static void FloorDrops(float[] a, int size, int v)
        {
            float main = 0.13f + 0.12f * Hash(v, 1);
            Dot(a, size, 0f, 0f, main * 1.15f, main, Hash(v, 2) * 6.28f, 1f, v);
            for (int k = 0; k < 3; k++)
            {
                float th = Hash(v, 10 + k) * 6.2831853f;
                float rr = main * (0.35f + 0.35f * Hash(v, 20 + k));
                Dot(a, size, (float)Math.Cos(th) * main, (float)Math.Sin(th) * main, rr * 1.4f, rr, th, 1f, k);
            }
            for (int k = 0; k < 90; k++)
            {
                float th = Hash(v, 100 + k) * 6.2831853f;
                float t = Hash(v, 200 + k);
                float dist = main * 1.15f + (0.85f - main) * t * t;
                float rr = 0.012f + 0.055f * (float)Math.Pow(Hash(v, 300 + k), 4) * (1f - 0.5f * t);
                Dot(a, size, (float)Math.Cos(th) * dist, (float)Math.Sin(th) * dist, rr * (1f + 0.8f * t * Hash(v, 400 + k)), rr, th, 0.95f, k);
            }
        }

        private static void Drip(float[] a, int size, int v)
        {
            for (int k = 0; k <= 60; k++)
            {
                float t = k / 60f;
                float y = 0.88f - 1.70f * t;
                float x = 0.16f * (Noise(t * 6f, 0f, v) - 0.5f);
                float w = 0.14f + 0.10f * t + 0.09f * (Noise(t * 11f, 3f, v) - 0.5f);
                Dot(a, size, x, y, w, 0.035f, 0f, 0.92f, v);
                if (k == 60) Dot(a, size, x, y, w * 1.7f, 0.075f, 0f, 1f, v);
            }
        }

        /// <summary>Mảng máu nhoè ngoài tiêu cự bám cạnh màn hình: đậm nhất ở v = 0,5, lan không đều về +v, không có giọt rõ.</summary>
        public static float EdgeSmearAlpha(float u, float v, int variant)
        {
            float x = (u - 0.5f) * 2f, y = (v - 0.5f) * 2f;
            float reach = 0.18f + 0.42f * Noise(x * 2.3f + 5f, 0f, variant) + 0.12f * Noise(x * 7f, 2f, variant);
            float band = 1f - Smooth(0f, reach, y);
            float ends = 1f - Smooth(0.35f, 0.95f, Math.Abs(x));
            float mottle = 0.25f + 1.0f * Noise(x * 4.5f, y * 4.5f, variant + 3) + 0.35f * (Noise(x * 11f, y * 11f, variant + 7) - 0.5f);
            return Clamp01(band * ends * mottle * 1.15f) * Window(x, y);
        }
    }
}
