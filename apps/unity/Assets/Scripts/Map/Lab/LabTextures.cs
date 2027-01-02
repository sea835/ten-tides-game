using UnityEngine;

namespace TenTides.Map.Lab
{
    /// <summary>Vân vẽ lúc nạp (không thêm tệp ảnh). Hạt giống cố định nên lần nào cũng giống nhau.</summary>
    internal static class LabTextures
    {
        private delegate Color32 Paint(float mx, float my);

        /// <summary>Gạch 20 cm trên ô 4 × 4 m; v = độ cao nên dải xanh xám nằm đúng 1,2 m chân tường.</summary>
        public static Texture2D Tile(LoadedMap loaded)
        {
            const int n = 1024;
            const float ppm = n / 4f;
            Color32[] px = Fill(n, ppm, (mx, my) =>
            {
                int tx = (int)(mx / 0.2f), ty = (int)(my / 0.2f);
                bool grout = mx % 0.2f < 0.008f || my % 0.2f < 0.008f;
                float v = (Hash(tx, ty) - 0.5f) * 14f;
                var c = ty < 6 ? new Vector3(108f, 128f, 134f) : new Vector3(188f, 192f, 186f);
                if (grout) c *= 0.82f; else c += Vector3.one * v;
                // Ố vàng nâu theo mảng, đậm hơn sát sàn.
                float stain = Mathf.Clamp01((Noise(mx, my, 1f, 4f) - 0.56f) * 2.6f) + Mathf.Clamp01(1f - my / 0.35f) * 0.35f;
                c = Vector3.Lerp(c, new Vector3(116f, 104f, 78f), Mathf.Clamp01(stain) * 0.55f);
                // Vài viên bong lộ vữa.
                if (Hash(tx + 31, ty + 17) > 0.992f || (Hash(tx / 3 + 5, ty / 3 + 9) > 0.972f && Hash(tx, ty + 51) > 0.5f))
                    c = Vector3.one * (112f + Noise(mx, my, 0.05f, 4f) * 40f) + new Vector3(8f, 4f, -4f);
                return Rgb(c);
            });
            Cracks(px, n, 14, new Color32(96, 94, 88, 255), 11);
            return Make(loaded, "Lab_Tile", n, px);
        }

        /// <summary>Tường ngoài: ô 8 × 8 m (v = độ cao): vệt nước, mảng vữa vỡ lộ gạch, lỗ đạn. Góc trên phải là texel tuyết.</summary>
        public static Texture2D Facade(LoadedMap loaded)
        {
            const int n = 1024;
            const float ppm = n / 8f;
            var patches = new[] // tâm x, y, bán kính x, y (m)
            {
                new Vector4(1.2f, 0.9f, 0.6f, 0.4f), new Vector4(5.6f, 2.3f, 0.3f, 0.5f), new Vector4(6.9f, 3.5f, 0.55f, 0.3f),
            };
            Color32[] px = Fill(n, ppm, (mx, my) =>
            {
                if (mx > 7.75f && my > 7.75f) return new Color32(250, 252, 255, 255);
                var c = new Vector3(172f, 174f, 170f) + Vector3.one * ((Noise(mx, my, 0.5f, 8f) - 0.5f) * 30f);
                float streak = Mathf.Clamp01((Noise(mx * 5f, my * 0.35f, 1f, 40f) - 0.55f) * 3f);
                c = Vector3.Lerp(c, new Vector3(112f, 106f, 94f), streak * 0.28f + Mathf.Clamp01(1f - my / 0.9f) * 0.45f);
                foreach (Vector4 p in patches)
                {
                    float dx = (mx - p.x) / p.z, dy = (my - p.y) / p.w;
                    float d = Mathf.Sqrt(dx * dx + dy * dy) + (Noise(mx, my, 0.2f, 8f) - 0.5f) * 0.9f;
                    if (d > 1.15f) continue;
                    if (d > 1f) return Rgb(c * 0.62f); // mép vữa
                    int row = (int)(my / 0.08f);
                    float bx = mx + (row % 2) * 0.125f;
                    if (my % 0.08f < 0.012f || bx % 0.25f < 0.014f) return new Color32(128, 120, 108, 255);
                    float v = (Hash((int)(bx / 0.25f), row) - 0.5f) * 36f;
                    return Rgb(new Vector3(134f + v, 90f + v * 0.5f, 72f + v * 0.4f));
                }
                return Rgb(c);
            });
            Cracks(px, n, 16, new Color32(104, 100, 94, 255), 23);
            var random = new System.Random(5);
            for (int i = 0; i < 7; i++) // cụm lỗ đạn
            {
                int cx = random.Next(60, n - 80), cy = random.Next(60, n - 80);
                for (int k = 0; k < 5; k++)
                    Hole(px, n, cx + random.Next(-40, 40), cy + random.Next(-22, 22), random.Next(2, 5));
            }
            return Make(loaded, "Lab_Facade", n, px);
        }

        /// <summary>Sơn xám xanh bẩn, ô 0,5 m: khung thép và sàn tầng trên.</summary>
        public static Texture2D Paint2m(LoadedMap loaded) => Make(loaded, "Lab_Paint", 512, Fill(512, 256f, (mx, my) =>
        {
            bool joint = mx % 0.5f < 0.01f || my % 0.5f < 0.01f;
            var c = new Vector3(128f, 134f, 132f) + Vector3.one * ((Hash((int)(mx * 2f), (int)(my * 2f)) - 0.5f) * 20f
                                                                 + (Noise(mx, my, 0.0625f, 2f) - 0.5f) * 22f);
            c = Vector3.Lerp(c, new Vector3(86f, 74f, 58f), Mathf.Clamp01((Noise(mx, my, 0.4f, 2f) - 0.62f) * 3f) * 0.35f);
            return Rgb(joint ? c * 0.8f : c);
        }));

        /// <summary>Sơn quân sự xanh xám đậm loang rỉ (máy phát).</summary>
        public static Texture2D Military(LoadedMap loaded) => Make(loaded, "Lab_Military", 256, Fill(256, 128f, (mx, my) =>
        {
            var c = new Vector3(76f, 90f, 96f) + Vector3.one * ((Noise(mx, my, 0.05f, 2f) - 0.5f) * 16f);
            float rust = Mathf.Clamp01((Noise(mx, my, 0.25f, 2f) - 0.62f) * 5f);
            return Rgb(Vector3.Lerp(c, new Vector3(112f, 66f, 38f), rust));
        }));

        /// <summary>
        /// Bảng đèn + màn hình: hàng dưới là ô màu đặc (<see cref="LabLamp"/>), ba hàng trên là 6 nội dung màn hình
        /// (đồ thị, cột, lưới, sơ đồ khối, vỡ, tắt). Bản mất điện chỉ còn ô đỏ sáng.
        /// </summary>
        public static Texture2D Lamps(LoadedMap loaded, bool powered)
        {
            const int n = 256;
            var none = new Color32(7, 8, 10, 255);
            var swatches = new[]
            {
                new Color32(255, 250, 235, 255), new Color32(51, 190, 216, 255), new Color32(50, 240, 90, 255),
                powered ? new Color32(56, 10, 8, 255) : new Color32(255, 20, 10, 255), new Color32(14, 13, 12, 255),
            };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    Color32 c = none;
                    if (y < 64)
                    {
                        int i = x / 32;
                        if (i < swatches.Length && (powered || i == (int)LabLamp.Red)) c = swatches[i];
                    }
                    else if (powered)
                    {
                        c = Screen((y - 64) / 64 * 2 + x / 128, x % 128, (y - 64) % 64);
                    }
                    px[y * n + x] = c;
                }
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = "Lab_Lamps", wrapMode = TextureWrapMode.Clamp };
            t.SetPixels32(px);
            t.Apply(false, true);
            loaded?.TrackAsset(t);
            return t;
        }

        private static Color32 Screen(int kind, int x, int y)
        {
            var back = new Color32(8, 26, 34, 255);
            var line = new Color32(24, 70, 82, 255);
            var ink = new Color32(80, 196, 200, 255);
            var amber = new Color32(214, 160, 60, 255);
            bool frame = y == 52 && x > 6 && x < 122;
            bool grid = x % 16 == 0 || y % 16 == 0;
            switch (kind)
            {
                case 0: // đồ thị
                    float wave = 28f + Mathf.Sin(x * 0.09f) * 11f + Mathf.Sin(x * 0.31f) * 5f;
                    float wave2 = 18f + Mathf.Sin(x * 0.05f + 2f) * 8f;
                    return Mathf.Abs(y - wave) < 1.6f ? ink : Mathf.Abs(y - wave2) < 1.2f ? amber : frame || grid ? line : back;
                case 1: // cột
                    int bar = x / 12;
                    if (x % 12 < 8 && x > 10 && x < 118 && y > 8 && y < 10 + Hash(bar, 3) * 40f) return bar == 6 ? amber : ink;
                    return y == 8 || frame ? line : back;
                case 2: // lưới ô trạng thái
                    if (x > 8 && x < 120 && y > 8 && y < 48 && x % 14 > 2 && y % 10 > 3)
                        return Hash(x / 14, y / 10) > 0.85f ? amber : Hash(x / 14, y / 10) > 0.35f ? ink : line;
                    return frame ? line : back;
                case 3: // sơ đồ khối
                    bool box = x % 40 > 6 && x % 40 < 32 && y % 28 > 6 && y % 28 < 20;
                    bool edge = box && (x % 40 == 7 || x % 40 == 31 || y % 28 == 7 || y % 28 == 19);
                    return edge ? ink : !box && (y % 28 == 13 || x % 40 == 19) ? line : back;
                case 4: // vỡ
                    float a = Mathf.Atan2(y - 40, x - 38);
                    bool crack = Mathf.Abs(Mathf.Sin(a * 4.5f + Noise(x, y, 8f, 256f) * 2f)) < 0.07f;
                    return crack ? new Color32(150, 170, 176, 255) : x > 70 && y % 9 < 3 && Hash(x / 5, y) > 0.5f ? line : new Color32(6, 9, 11, 255);
                default:
                    return new Color32(10, 13, 16, 255);
            }
        }

        private static Color32[] Fill(int n, float ppm, Paint paint)
        {
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++) px[y * n + x] = paint((x + 0.5f) / ppm, (y + 0.5f) / ppm);
            return px;
        }

        private static Texture2D Make(LoadedMap loaded, string name, int n, Color32[] px)
        {
            var t = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = name, anisoLevel = 4 };
            t.SetPixels32(px);
            t.Apply(true, true);
            loaded?.TrackAsset(t);
            return t;
        }

        private static void Cracks(Color32[] px, int n, int count, Color32 color, int seed)
        {
            var random = new System.Random(seed);
            for (int i = 0; i < count; i++)
            {
                float x = random.Next(n), y = random.Next(n), a = (float)random.NextDouble() * 6.28f;
                int length = random.Next(40, 160);
                for (int k = 0; k < length; k++)
                {
                    a += ((float)random.NextDouble() - 0.5f) * 0.7f;
                    x += Mathf.Cos(a);
                    y += Mathf.Sin(a);
                    px[((int)y % n + n) % n * n + ((int)x % n + n) % n] = color;
                }
            }
        }

        private static void Hole(Color32[] px, int n, int cx, int cy, int r)
        {
            for (int y = -r * 2; y <= r * 2; y++)
                for (int x = -r * 2; x <= r * 2; x++)
                {
                    float d = Mathf.Sqrt(x * x + y * y);
                    int at = cx + x, up = cy + y;
                    if (d > r * 2 || at < 0 || up < 0 || at >= n || up >= n) continue;
                    if (d <= r) px[up * n + at] = new Color32(38, 34, 30, 255);
                    else if (Hash(at, up) > 0.45f) px[up * n + at] = new Color32(196, 190, 178, 255);
                }
        }

        private static Color32 Rgb(Vector3 c) => new Color32((byte)Mathf.Clamp(c.x, 0f, 255f), (byte)Mathf.Clamp(c.y, 0f, 255f), (byte)Mathf.Clamp(c.z, 0f, 255f), 255);

        private static float Hash(int x, int y)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263);
                h = (h ^ (h >> 13)) * 1274126177u;
                h = (h ^ (h >> 15)) * 2246822519u; // trộn thêm: không thì ô bong xếp thành bậc thang chéo
                return (h ^ (h >> 16)) % 10000u / 10000f;
            }
        }

        /// <summary>Nhiễu giá trị lặp theo chu kỳ <paramref name="period"/> để mép ô không lộ đường nối.</summary>
        private static float Noise(float x, float y, float cell, float period)
        {
            int wrap = Mathf.Max(1, Mathf.RoundToInt(period / cell));
            float gx = x / cell, gy = y / cell;
            int x0 = Mathf.FloorToInt(gx), y0 = Mathf.FloorToInt(gy);
            float fx = Mathf.SmoothStep(0f, 1f, gx - x0), fy = Mathf.SmoothStep(0f, 1f, gy - y0);
            float H(int i, int j) => Hash(((i % wrap) + wrap) % wrap, ((j % wrap) + wrap) % wrap);
            return Mathf.Lerp(Mathf.Lerp(H(x0, y0), H(x0 + 1, y0), fx), Mathf.Lerp(H(x0, y0 + 1), H(x0 + 1, y0 + 1), fx), fy);
        }
    }
}
