using UnityEngine;

namespace TenTides.Map
{
    /// <summary>
    /// Atlas cành lá 4×3 ô vẽ lúc nạp cho tán cây rừng: mỗi ô là một chùm ~640 lá nhỏ trên 80 nhánh con, viền lởm chởm,
    /// nên thẻ lá không phải lặp ảnh (hết hàng lối ô lưới) và không có mép thẳng. RGB nhạt để màu vật liệu nhuộm.
    /// </summary>
    public static class LeafSprigAtlas
    {
        public const int CellSize = 256;
        /// <summary>Khớp _Cutoff của vật liệu lá; mip giữ tỉ lệ phủ ở ngưỡng này để tán xa không phình đặc hay tan biến.</summary>
        public const float Cutoff = 0.42f;

        public static Texture2D Build()
        {
            const int w = CellSize * 4, h = CellSize * 3;
            var px = new Color32[w * h];
            var clear = new Color32(190, 200, 150, 0); // nền cùng tông lá: mip không kéo mép về đen
            for (int i = 0; i < px.Length; i++) px[i] = clear;
            var rng = new System.Random(71);
            for (int cell = 0; cell < VegetationMeshes.LeafCells; cell++)
            {
                var centre = new Vector2((cell % 4 + 0.5f) * CellSize, (2 - cell / 4 + 0.5f) * CellSize);
                Sprig(px, w, centre, rng);
            }

            var tex = new Texture2D(w, h, TextureFormat.RGBA32, true)
            {
                name = "VegLeafSprigs",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Trilinear,
                anisoLevel = 4,
            };
            SetMips(tex, px);
            return tex;
        }

        private static float Range(System.Random rng, float a, float b) => a + (b - a) * (float)rng.NextDouble();

        /// <summary>Nhánh con ngắn rải kín ô (góc vàng), ngoài vẽ trước trong đè lên. Lá phải nhỏ: lá to dính nhau làm cả thẻ thành một chiếc lá khổng lồ.</summary>
        private static void Sprig(Color32[] px, int w, Vector2 centre, System.Random rng)
        {
            const int twigs = 80, leaves = 8;
            const float radius = 82f; // + nhánh 24 + lá 18 ≤ 125 px: không chạm mép ô
            float start = Range(rng, 0f, 6.28f);
            for (int t = twigs - 1; t >= 0; t--)
            {
                float r = radius * Mathf.Sqrt((t + 0.5f) / twigs);
                float around = start + t * 2.39996f + Range(rng, -0.3f, 0.3f);
                Vector2 origin = centre + new Vector2(Mathf.Cos(around), Mathf.Sin(around)) * r;
                float heading = around + Range(rng, -1f, 1f) * (r < radius * 0.55f ? 3.1f : 0.9f);
                var dir = new Vector2(Mathf.Cos(heading), Mathf.Sin(heading));
                var side = new Vector2(-dir.y, dir.x);
                float len = Range(rng, 16f, 24f), shade = Mathf.Lerp(0.72f, 1f, r / radius);
                for (int l = 0; l < leaves; l++)
                {
                    float u = (l + 1f) / leaves;
                    float turn = l == leaves - 1 ? 0f : (l % 2 == 0 ? 1f : -1f) * Range(rng, 0.5f, 1.2f);
                    Vector2 d = dir * Mathf.Cos(turn) + side * Mathf.Sin(turn);
                    float light = shade * Mathf.Lerp(0.75f, 1f, u) * Range(rng, 0.85f, 1.08f);
                    float warm = Range(rng, 0f, 1f);
                    var colour = new Vector3(Mathf.Lerp(0.82f, 1f, warm), Mathf.Lerp(0.93f, 0.98f, warm), Mathf.Lerp(0.78f, 0.6f, warm)) * light;
                    Leaf(px, w, origin + dir * (len * u), d, Range(rng, 12f, 18f), Range(rng, 0.45f, 0.62f), colour);
                }
            }
        }

        private static void Leaf(Color32[] px, int w, Vector2 root, Vector2 dir, float len, float aspect, Vector3 colour)
        {
            var side = new Vector2(-dir.y, dir.x);
            float half = len * aspect * 0.5f;
            Vector2 mid = root + dir * (len * 0.5f);
            int r = Mathf.CeilToInt(len * 0.5f + 1f);
            for (int y = (int)mid.y - r; y <= (int)mid.y + r; y++)
            {
                for (int x = (int)mid.x - r; x <= (int)mid.x + r; x++)
                {
                    var p = new Vector2(x + 0.5f, y + 0.5f) - root;
                    float a = Vector2.Dot(p, dir) / len;
                    if (a <= 0f || a >= 1f) continue;
                    float b = Vector2.Dot(p, side);
                    float edge = half * Mathf.Pow(Mathf.Sin(Mathf.PI * Mathf.Pow(a, 0.8f)), 0.85f);
                    if (Mathf.Abs(b) > edge) continue;
                    float v = Mathf.Abs(b) < 0.9f ? 1.18f : (b < 0f ? 0.86f : 1f) * (0.9f + 0.1f * a); // gân giữa sáng, nửa lá gập tối
                    Vector3 c = colour * v * 255f;
                    px[y * w + x] = new Color32((byte)Mathf.Min(255f, c.x), (byte)Mathf.Min(255f, c.y), (byte)Mathf.Min(255f, c.z), 255);
                }
            }
        }

        internal static void SetMips(Texture2D tex, Color32[] level0)
        {
            int cut = Mathf.RoundToInt(Cutoff * 255f);
            int covered = 0;
            foreach (Color32 c in level0) if (c.a >= cut) covered++;
            float coverage = covered / (float)level0.Length;

            Color32[] src = level0;
            int w = tex.width, h = tex.height;
            tex.SetPixels32(level0, 0);
            var histogram = new int[256];
            for (int mip = 1; mip < tex.mipmapCount; mip++)
            {
                int nw = Mathf.Max(1, w / 2), nh = Mathf.Max(1, h / 2);
                var next = new Color32[nw * nh];
                System.Array.Clear(histogram, 0, 256);
                for (int y = 0; y < nh; y++)
                {
                    for (int x = 0; x < nw; x++)
                    {
                        int x1 = Mathf.Min(w - 1, x * 2 + 1), y1 = Mathf.Min(h - 1, y * 2 + 1);
                        Color32 a = src[y * 2 * w + x * 2], b = src[y * 2 * w + x1], c = src[y1 * w + x * 2], d = src[y1 * w + x1];
                        var m = new Color32((byte)((a.r + b.r + c.r + d.r) / 4), (byte)((a.g + b.g + c.g + d.g) / 4), (byte)((a.b + b.b + c.b + d.b) / 4), (byte)((a.a + b.a + c.a + d.a) / 4));
                        next[y * nw + x] = m;
                        histogram[m.a]++;
                    }
                }
                // Ngưỡng t sao cho tỉ lệ điểm ≥ t bằng tỉ lệ phủ gốc, rồi co alpha để t rơi đúng vào cutoff.
                int t = 255, count = histogram[255];
                while (t > 1 && count < coverage * next.Length) count += histogram[--t];
                var scaled = new Color32[next.Length];
                for (int i = 0; i < next.Length; i++)
                {
                    scaled[i] = next[i];
                    scaled[i].a = (byte)Mathf.Min(255, next[i].a * cut / t);
                }
                tex.SetPixels32(scaled, mip);
                src = next;
                w = nw;
                h = nh;
            }
            tex.Apply(false);
        }
    }
}
