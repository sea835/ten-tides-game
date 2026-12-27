using UnityEngine;

namespace TenTides.Map
{
    /// <summary>
    /// Atlas lá/thân vẽ bằng mã lúc nạp (RGB là màu thật, alpha = hình lá). Ba tấm 512×512: tre (bốn cành lá + dải thân có đốt),
    /// chuối (lá xanh, lá khô rách + dải bẹ) và lau (hai khóm). Điểm trong suốt mang cùng tông nên mip không sẫm mép.
    /// </summary>
    public static class TropicalArt
    {
        public const int Size = 512;
        public const float CulmU0 = 0.77f;
        public const float CulmU1 = 0.932f;
        public const float DeadU0 = 0.945f;
        public const float DeadU1 = 0.99f;
        /// <summary>Số đốt vẽ trên dải thân (v 0..1).</summary>
        public const int CulmNodes = 16;
        public const float BananaStemU0 = 0.77f;
        public const float BananaStemU1 = 0.985f;
        private const float Inset = 0.004f;

        /// <summary>Ô cành tre 0..3 (lưới 2×2 trên ba phần tư bên trái).</summary>
        public static void BambooCell(int cell, out float u0, out float v0, out float u1, out float v1)
        {
            u0 = (cell % 2) * 0.375f + Inset;
            u1 = (cell % 2 + 1) * 0.375f - Inset;
            v0 = (cell / 2) * 0.5f + Inset;
            v1 = (cell / 2 + 1) * 0.5f - Inset;
        }

        /// <summary>u dọc sống lá, v ngang phiến; lá xanh nửa trên, lá khô nửa dưới.</summary>
        public static void BananaLeafUv(float u, float v, bool dead, out float tu, out float tv)
        {
            tu = Mathf.Lerp(Inset, 0.75f - Inset, u);
            tv = (dead ? 0f : 0.5f) + Mathf.Lerp(Inset, 0.5f - Inset, v);
        }

        /// <summary>Albedo lục tuyến tính mục tiêu của lá (lá thật 0,05–0,12); lau giữ thấp để không sáng hơn cỏ cạnh.</summary>
        public const float LeafGreen = 0.07f;
        public const float ReedGreen = 0.065f;

        /// <summary>
        /// Hệ số tuyến tính cho _BaseColor để phần lá (cột &lt; <paramref name="width"/>, hàng ≥ fromRow, không trong suốt) có lục trung bình đúng mục tiêu.
        /// Nét vẽ là màu sRGB sáng; để nguyên (trắng) thì lá sáng gấp 4–10 lần cây rừng và cọ.
        /// </summary>
        public static Vector4 Tint(Color32[] px, int width, float targetGreen, int fromRow = 0)
        {
            double sum = 0;
            int n = 0;
            for (int i = fromRow * Size; i < px.Length; i++)
            {
                if (i % Size >= width || px[i].a < 128) continue;
                float v = px[i].g / 255f;
                sum += v <= 0.04045f ? v / 12.92f : Mathf.Pow((v + 0.055f) / 1.055f, 2.4f);
                n++;
            }
            float k = n > 0 ? targetGreen / (float)(sum / n) : 1f;
            return new Vector4(k, k, k, 1f);
        }

        private static float Range(System.Random rng, float a, float b) => a + (b - a) * (float)rng.NextDouble();

        private static Color32 Rgb(float r, float g, float b, byte a = 255) =>
            new Color32((byte)Mathf.Clamp(r, 0f, 255f), (byte)Mathf.Clamp(g, 0f, 255f), (byte)Mathf.Clamp(b, 0f, 255f), a);

        private static Color32[] Blank(Color32 clear)
        {
            var px = new Color32[Size * Size];
            for (int i = 0; i < px.Length; i++) px[i] = clear;
            return px;
        }

        private static void Put(Color32[] px, int x, int y, Color32 c)
        {
            if (x >= 0 && y >= 0 && x < Size && y < Size) px[y * Size + x] = c;
        }

        /// <summary>Nét thuôn từ p0 đến p1 (cong <paramref name="bow"/> px): lá hẹp, cuống, cọng lau.</summary>
        private static void Blade(Color32[] px, Vector2 p0, Vector2 p1, float bow, float half, Vector3 colour, bool midrib)
        {
            Vector2 d = p1 - p0;
            float len = d.magnitude;
            var side = new Vector2(-d.y / len, d.x / len);
            int steps = Mathf.CeilToInt(len * 1.5f);
            for (int s = 0; s <= steps; s++)
            {
                float t = s / (float)steps;
                Vector2 c = p0 + d * t + side * (bow * 4f * t * (1f - t));
                float w = half * Mathf.Pow(Mathf.Max(0.04f, Mathf.Sin(Mathf.PI * Mathf.Pow(t, 0.7f))), 0.8f);
                for (float o = -w; o <= w; o += 0.6f)
                {
                    float light = midrib && Mathf.Abs(o) < 0.9f ? 1.28f : (o < 0f ? 0.84f : 1f) * (0.88f + 0.2f * t);
                    Vector2 q = c + side * o;
                    Put(px, (int)q.x, (int)q.y, Rgb(colour.x * light, colour.y * light, colour.z * light));
                }
            }
        }

        // Nhiễu giá trị mượt 0..1 cho đốm không lặp hàng lối.
        private static float Noise(float x, float y)
        {
            int ix = (int)x, iy = (int)y;
            float fx = x - ix, fy = y - iy;
            fx = fx * fx * (3f - 2f * fx);
            fy = fy * fy * (3f - 2f * fy);
            return Mathf.Lerp(Mathf.Lerp(Hash(ix, iy), Hash(ix + 1, iy), fx), Mathf.Lerp(Hash(ix, iy + 1), Hash(ix + 1, iy + 1), fx), fy);
        }

        private static float Hash(int x, int y)
        {
            unchecked
            {
                uint h = (uint)x * 374761393u + (uint)y * 668265263u;
                h = (h ^ (h >> 13)) * 1274126177u;
                return (h ^ (h >> 16)) / 4294967296f;
            }
        }

        public static Color32[] Bamboo()
        {
            var px = Blank(Rgb(104, 124, 52, 0));
            var rng = new System.Random(83);
            for (int cell = 0; cell < 4; cell++)
            {
                float x0 = (cell % 2) * 192f, y0 = (cell / 2) * 256f;
                // Cành ngắn từ giữa mép trên rủ xuống, lá dài hẹp buông theo.
                for (int twig = 0; twig < 3; twig++)
                {
                    var root = new Vector2(x0 + 96f, y0 + 250f);
                    var tip = new Vector2(x0 + 50f + twig * 46f + Range(rng, -12f, 12f), y0 + Range(rng, 90f, 140f));
                    float bow = (twig - 1) * -14f;
                    Blade(px, root, tip, bow, 1.3f, new Vector3(132, 128, 66), false);
                    for (int l = 0; l < 8; l++)
                    {
                        float t = 0.2f + 0.8f * l / 7f;
                        Vector2 d = tip - root;
                        var side = new Vector2(-d.y, d.x).normalized;
                        Vector2 at = root + d * t + side * (bow * 4f * t * (1f - t));
                        float lean = (l % 2 == 0 ? 1f : -1f) * Range(rng, 0.25f, 0.95f);
                        float len = Range(rng, 62f, 105f);
                        var end = at + new Vector2(Mathf.Sin(lean), -Mathf.Cos(lean)) * len;
                        end.x = Mathf.Clamp(end.x, x0 + 8f, x0 + 184f);
                        end.y = Mathf.Max(end.y, y0 + 8f);
                        float warm = Range(rng, 0f, 1f);
                        var colour = Vector3.Lerp(new Vector3(72, 110, 40), new Vector3(152, 160, 60), warm * warm) * Range(rng, 0.85f, 1.12f);
                        Blade(px, at, end, Range(rng, -6f, 6f), Range(rng, 4f, 5.8f), colour, true);
                    }
                }
            }
            // Dải thân: xanh vàng, sọc dọc mảnh, 16 đốt (mấu sẫm + viền phấn trắng), bẹ khô ôm vài đốt.
            var streak = new float[128];
            for (int i = 0; i < streak.Length; i++) streak[i] = Range(rng, 0.9f, 1.08f);
            for (int y = 0; y < Size; y++)
            {
                int node = y % 32;
                int joint = y / 32;
                for (int x = 0; x < 128; x++)
                {
                    float light = streak[x] * (0.9f + 0.1f * node / 32f);
                    var c = joint % 3 == 0 ? new Vector3(154, 142, 66) : new Vector3(122, 138, 58);
                    if (node < 2) c = new Vector3(82, 84, 40);
                    else if (node < 4) c = new Vector3(158, 162, 104);
                    else if (joint < 7 && node < 14 + (x * 7 + joint * 13) % 9 && (x + joint * 37) % 128 < 56) c = new Vector3(146, 118, 78);
                    // Phần phải của dải: thân chết màu rơm.
                    if (x >= 96) c = node < 3 ? new Vector3(104, 84, 52) : new Vector3(186, 162, 108);
                    Put(px, 384 + x, y, Rgb(c.x * light, c.y * light, c.z * light));
                }
            }
            return px;
        }

        public static Color32[] Banana()
        {
            var px = Blank(Rgb(96, 130, 52, 0));
            var rng = new System.Random(89);
            for (int row = 0; row < 2; row++)
            {
                bool dead = row == 0;
                float mid = row * 256f + 128f;
                // Vết rách: khe hẹp từ mép vào tới gần sống lá, xiên theo gân.
                int tears = dead ? 16 : 9;
                var at = new float[tears];
                var deep = new float[tears];
                var side = new int[tears];
                for (int i = 0; i < tears; i++)
                {
                    at[i] = Range(rng, 50f, 350f);
                    deep[i] = Range(rng, 0.35f, 0.93f);
                    side[i] = i % 2 == 0 ? 1 : -1;
                }
                for (int x = 0; x < 384; x++)
                {
                    float t = x / 383f;
                    // Cuống trần ở gốc, phiến bầu dài, ngọn tù.
                    float half = t < 0.1f ? 7f : 118f * Mathf.Pow(Mathf.Max(0f, Mathf.Sin(Mathf.PI * Mathf.Pow((t - 0.1f) / 0.9f, 0.75f))), 0.55f);
                    for (int y = -(int)half; y <= (int)half; y++)
                    {
                        float edge = Mathf.Abs(y) / Mathf.Max(1f, half);
                        float vein = x - Mathf.Abs(y) * 0.45f;
                        bool torn = false;
                        for (int i = 0; i < tears; i++)
                        {
                            if (side[i] != (y >= 0 ? 1 : -1) || edge < 1f - deep[i]) continue;
                            if (Mathf.Abs(vein - at[i]) < (dead ? 9f : 4.5f) * (edge - (1f - deep[i]))) torn = true;
                        }
                        if (torn) continue;
                        Vector3 c = dead ? new Vector3(142, 108, 60) : Vector3.Lerp(new Vector3(74, 122, 44), new Vector3(122, 156, 56), t * 0.6f + edge * 0.25f);
                        float light = 0.93f + 0.07f * Mathf.Sin(vein * 0.7f) + 0.16f * Noise(vein * 0.09f, y * 0.012f + row * 7f);
                        if (y < 0) light *= 0.88f;
                        if (dead) light *= 0.85f + 0.3f * Mathf.Abs(Mathf.Sin(x * 0.047f + y * 0.031f));
                        // Mép héo nâu vàng.
                        if (edge > 0.9f) c = Vector3.Lerp(c, new Vector3(160, 128, 62), (edge - 0.9f) * (dead ? 4f : 9f));
                        if (Mathf.Abs(y) < 7f * (1f - t * 0.7f)) { c = dead ? new Vector3(176, 146, 90) : new Vector3(170, 184, 92); light = 1f; }
                        Put(px, x, (int)mid + y, Rgb(c.x * light, c.y * light, c.z * light));
                    }
                }
            }
            // Dải bẹ: xanh vàng nhạt, mép bẹ xiên chồng nhau, đốm nâu loang, vỏ khô ở gốc.
            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < 128; x++)
                {
                    float sheath = (y + x * 0.55f + 26f * Noise(x * 0.03f, y * 0.006f)) % 128f;
                    float light = 0.86f + 0.2f * sheath / 128f + 0.1f * Noise(x * 0.35f, y * 0.02f);
                    var c = new Vector3(122, 134, 72);
                    float blot = Noise(x * 0.07f, y * 0.025f) * 0.7f + Noise(x * 0.2f, y * 0.09f) * 0.3f;
                    if (blot > 0.55f) c = Vector3.Lerp(c, new Vector3(94, 72, 46), (blot - 0.55f) * 3f);
                    if (sheath < 3f) c = new Vector3(92, 76, 46);
                    float dry = Mathf.Clamp01((170f - y - 80f * Noise(x * 0.08f, 3f)) / 50f);
                    c = Vector3.Lerp(c, new Vector3(104, 84, 54), dry);
                    Put(px, 384 + x, y, Rgb(c.x * light, c.y * light, c.z * light));
                }
            }
            return px;
        }

        public static Color32[] Reed()
        {
            var px = Blank(Rgb(140, 146, 72, 0));
            var rng = new System.Random(97);
            for (int half = 0; half < 2; half++)
            {
                float x0 = half * 256f;
                for (int i = 0; i < 26; i++)
                {
                    var root = new Vector2(x0 + Range(rng, 80f, 176f), 0f);
                    var tip = new Vector2(x0 + Range(rng, 22f, 234f), Range(rng, 240f, 460f));
                    float dry = Range(rng, 0f, 1f);
                    var colour = Vector3.Lerp(new Vector3(90, 112, 76), new Vector3(140, 136, 100), dry * dry) * Range(rng, 0.85f, 1.1f);
                    Blade(px, root, tip, Range(rng, -18f, 18f), Range(rng, 3.5f, 5.5f), colour, false);
                }
                // Bông lau phơ trên vài cọng cao.
                for (int i = 0; i < 4 + half * 2; i++)
                {
                    var root = new Vector2(x0 + Range(rng, 100f, 156f), 0f);
                    var head = new Vector2(x0 + Range(rng, 50f, 206f), Range(rng, 400f, 446f));
                    Blade(px, root, head, Range(rng, -8f, 8f), 2f, new Vector3(128, 124, 92), false);
                    for (int f = 0; f < 34; f++)
                    {
                        float u = Range(rng, 0f, 1f);
                        var from = head + new Vector2(Range(rng, -3f, 3f), u * 46f - 10f);
                        var to = from + new Vector2(Range(rng, 6f, 22f) * (1f - u * 0.6f), Range(rng, -10f, 14f));
                        Blade(px, from, to, Range(rng, -2f, 2f), 1.8f, new Vector3(132, 122, 102) * Range(rng, 0.85f, 1.1f), false);
                    }
                }
            }
            return px;
        }
    }
}
