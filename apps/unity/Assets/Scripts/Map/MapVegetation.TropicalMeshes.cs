using UnityEngine;

namespace TenTides.Map
{
    /// <summary>
    /// Tre mọc bụi, chuối, lau và thân gãy cháy. Tre/chuối: y = phần chiều cao (chuối: đỉnh = 1), x/z theo mét, mỗi cây một lưới một vật liệu.
    /// Phần cản đạn (bụi thân tre, bẹ chuối) nằm trong bán kính collider của dữ liệu bản đồ; lá bắt đầu cao hơn đầu người.
    /// Tầng xa dùng cùng bố cục (cùng hạt giống) với ít cạnh/thẻ hơn nên không nhảy hình.
    /// </summary>
    public static class TropicalMeshes
    {
        public const int Shapes = 3;
        /// <summary>Chiều cao thiết kế (m) ứng với y = 1.</summary>
        public const float BambooHeight = 10f;
        public const float BananaHeight = 4.5f;
        /// <summary>Lá chuối không thấp hơn mức này (m thiết kế): cây thấp nhất vẫn để lá trên đầu người.</summary>
        public const float BananaLeafFloor = 2.35f;
        /// <summary>Vành thân ngoài (m ở Lean 1): cộng bán kính thân thì phủ hết collider 0,35.</summary>
        public const float BambooBaseRadius = 0.3f;
        /// <summary>Lá tre không thấp hơn mức này (m thiết kế).</summary>
        public const float BambooLeafFloor = 3.25f;
        /// <summary>Bụi tre thấp nhất (m) để mức lá trên vẫn cao hơn đầu người.</summary>
        public const float BambooMinHeight = 7f;
        /// <summary>Chuối cao nhất còn giống chuối; cây dữ liệu cao hơn giữ dừa.</summary>
        public const float BananaMaxHeight = 6.5f;
        public const float BananaStemRadius = 0.3f;
        public const float StumpMaxHeight = 1f;
        public const float ReedHeight = 1.3f;

        private const float TwoPi = Mathf.PI * 2f;

        private static float Range(System.Random rng, float a, float b) => a + (b - a) * (float)rng.NextDouble();

        private static Color32 Col(float shade, float wind)
        {
            byte s = (byte)Mathf.Clamp(Mathf.RoundToInt(shade * 255f), 0, 255);
            return new Color32(s, s, s, (byte)Mathf.Clamp(Mathf.RoundToInt(wind * 255f), 0, 255));
        }

        private static void Quad(TreeMeshAcc a, Vector3 c, Vector3 ax, Vector3 ay, Vector3 n, Color32 col, float u0, float v0, float u1, float v1)
        {
            int i = a.Add(c - ax - ay, n, col, new Vector2(u0, v0));
            a.Add(c + ax - ay, n, col, new Vector2(u1, v0));
            a.Add(c + ax + ay, n, col, new Vector2(u1, v1));
            a.Add(c - ax + ay, n, col, new Vector2(u0, v1));
            a.Quad(i, i + 1, i + 2, i + 3);
        }

        /// <summary>Ống thân có UV trong dải thân của atlas (u0..u1); v theo vành nếu có, không thì y / height.</summary>
        private static void Stem(TreeMeshAcc a, Vector3[] c, float[] r, int sides, float u0, float u1, float height, float shade, float[] v = null)
        {
            int prev = -1;
            for (int i = 0; i < c.Length; i++)
            {
                int cur = a.Count;
                for (int s = 0; s <= sides; s++)
                {
                    float t = s * TwoPi / sides;
                    var d = new Vector3(Mathf.Cos(t), 0f, Mathf.Sin(t));
                    a.Add(c[i] + d * r[i], d, Col(shade, 0f), new Vector2(Mathf.Lerp(u0, u1, s / (float)sides), v != null ? v[i] : Mathf.Clamp01(c[i].y / height)));
                }
                // Cùng chiều lượt vòng với TreeFootMeshes.Tube (mặt trước hướng ra ngoài).
                if (prev >= 0)
                    for (int s = 0; s < sides; s++) a.Quad(prev + s, cur + s, cur + s + 1, prev + s + 1);
                prev = cur;
            }
        }

        public static Mesh Bamboo(int shape, bool far)
        {
            var a = new TreeMeshAcc();
            var rng = new System.Random(101 + shape);
            var leafRng = new System.Random(131 + shape);
            // Bụi dày, bụi xoè rộng, bụi nghiêng một phía.
            int culms = shape == 0 ? 12 : shape == 1 ? 11 : 10;
            float arch = shape == 1 ? 1.15f : 1f;
            var wind = shape == 2 ? new Vector3(0.55f, 0f, 0.2f) : Vector3.zero;
            float[] ts = far ? new[] { 0f, 0.5f, 0.8f, 1f } : new[] { 0f, 0.25f, 0.48f, 0.68f, 0.85f, 1f };
            const int steps = 40;
            // Lõi tối trong bụi (bẹ già, bóng): không còn khe nhìn/bắn xuyên giữa bụi.
            Stem(a, new[] { new Vector3(0f, -0.2f, 0f), new Vector3(0f, 2.6f, 0f) }, new[] { 0.29f, 0.25f }, far ? 4 : 6,
                TropicalArt.CulmU0, TropicalArt.CulmU1, BambooHeight, 0.3f);
            for (int k = 0; k < culms + 2; k++)
            {
                bool dead = k >= culms;
                // Một thân giữa, phần lớn ở vành ngoài, vài thân lưng chừng.
                float rad = k == 0 ? 0.05f : k % 4 == 0 ? BambooBaseRadius * 0.5f : BambooBaseRadius;
                float ang = k * 2.39996f + Range(rng, -0.2f, 0.2f);
                var dir = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                // Cao nhất ≈ 1,6 lần thấp nhất.
                float apex = BambooHeight * Mathf.Lerp(0.64f, 1.02f, (k * 0.618034f) % 1f) * (dead ? 0.7f : 1f);
                float turn = (dead ? Range(rng, 0.3f, 0.8f) : Range(rng, 2f, 2.9f) * arch);
                float thick = dead ? Range(rng, 0.028f, 0.038f) : Range(rng, 0.058f, 0.082f);
                float phase = Range(rng, 0f, 1f);
                float internode = Range(rng, 0.62f, 0.85f);
                float shade = Range(rng, 0.78f, 1f);

                // Đường cong vòi phun: gần gốc đứng thẳng, ngọn quay dần xuống. Tích phân rồi co cho đỉnh cao đúng apex.
                var path = new Vector3[steps + 1];
                float high = 0f;
                for (int i = 1; i <= steps; i++)
                {
                    float t = (i - 0.5f) / steps;
                    float e = Mathf.PI * 0.5f - turn * Mathf.Pow(t, 2.3f);
                    path[i] = path[i - 1] + (dir * Mathf.Cos(e) + Vector3.up * Mathf.Sin(e) + wind * (0.35f * t * t)) * (1f / steps);
                    high = Mathf.Max(high, path[i].y);
                }
                float length = apex / high;
                System.Func<float, Vector3> at = t =>
                {
                    float f = Mathf.Clamp01(t) * steps;
                    int i = Mathf.Min(steps - 1, (int)f);
                    Vector3 p = dir * rad + Vector3.Lerp(path[i], path[i + 1], f - i) * length;
                    p.y -= 0.2f * (1f - t);
                    return p;
                };

                if (!far || (k < 8 && !dead))
                {
                    int rings = dead && !far ? 4 : ts.Length;
                    var c = new Vector3[rings];
                    var r = new float[rings];
                    var v = new float[rings];
                    float nodes = phase, last = 0f;
                    for (int i = 0; i < rings; i++)
                    {
                        float t = dead && !far ? i / 3f : ts[i];
                        // Lóng dài ở giữa thân, ngắn ở gốc và ngọn: đếm số đốt đã qua.
                        float mid = (t + last) * 0.5f;
                        nodes += (t - last) * length / (internode * (0.6f + 0.8f * Mathf.Sin(Mathf.PI * mid)));
                        last = t;
                        c[i] = at(t);
                        r[i] = thick * Mathf.Lerp(1f, 0.22f, t * t) * (far ? 1.3f : 1f);
                        v[i] = Mathf.Min(1f, nodes / TropicalArt.CulmNodes);
                    }
                    Stem(a, c, r, far || dead ? 3 : 4, dead ? TropicalArt.DeadU0 : TropicalArt.CulmU0,
                        dead ? TropicalArt.DeadU1 : TropicalArt.CulmU1, BambooHeight, shade, v);
                }
                if (dead) continue;

                int cards = 204 / culms;
                for (int l = 0; l < cards; l++)
                {
                    // 65 % trên của thân, dày dần về ngọn.
                    float u = (l + Range(leafRng, 0f, 1f)) / cards;
                    float t = 1.02f - 0.67f * Mathf.Pow(u, 1.5f);
                    float side = ang + Range(leafRng, -2.2f, 2.2f);
                    float off = Range(leafRng, 0.1f, 0.45f);
                    float size = Range(leafRng, 1.15f, 1.75f) * (t > 0.95f ? 0.8f : 1f);
                    float light = Range(leafRng, 0.75f, 1.08f);
                    float flex = Range(leafRng, 0.3f, 0.6f);
                    int cell = leafRng.Next(4);
                    if (far && l % 5 != 1) continue;
                    if (far) size *= 1.9f;
                    var o = new Vector3(Mathf.Cos(side), 0f, Mathf.Sin(side));
                    var across = new Vector3(-o.z, 0f, o.x);
                    // Cuống ở mép trên sát thân, lá buông xuống và ra ngoài.
                    Vector3 up = (Vector3.up - o * 0.55f).normalized;
                    Vector3 centre = at(t) + o * off - up * (size * 0.42f);
                    centre.y = Mathf.Max(centre.y, BambooLeafFloor + size * 0.5f);
                    TropicalArt.BambooCell(cell, out float u0, out float v0, out float u1, out float v1);
                    Quad(a, centre, across * (size * 0.38f), up * (size * 0.5f), (o * 0.6f + Vector3.up * 0.8f).normalized, Col(light, flex), u0, v0, u1, v1);
                }
            }
            return TreeCanopyMeshes.ToUnitHeight(a.Build("VegBamboo" + (far ? "Lod" : "") + shape), BambooHeight);
        }

        public static Mesh Banana(int shape, bool far)
        {
            var a = new TreeMeshAcc();
            var rng = new System.Random(201 + shape);
            float top = shape == 0 ? 3f : shape == 1 ? 3.35f : 2.85f;
            float lean = shape == 2 ? 0.12f : 0.04f;
            Stem(a, new[] { new Vector3(0f, -0.2f, 0f), new Vector3(0f, 0.9f, 0f), new Vector3(lean * 0.5f, 2f, 0f), new Vector3(lean, top, 0f) },
                new[] { BananaStemRadius * 1.15f, BananaStemRadius, 0.21f, 0.11f }, far ? 5 : 9, TropicalArt.BananaStemU0, TropicalArt.BananaStemU1, BananaHeight, 1f);

            int leaves = shape == 0 ? 12 : shape == 1 ? 14 : 11;
            int segs = far ? 3 : 7;
            // Đỉnh tán chuẩn hoá về y = 1 để ngọn chuối chạm đúng đỉnh collider (tính cả lá tầng xa bỏ).
            float peak = top;
            for (int f = 0; f < leaves; f++)
            {
                float age = f / (leaves - 1f);
                float ang = f * 2.39996f + Range(rng, -0.35f, 0.35f) + shape;
                float length = Range(rng, 2.3f, 3f) * (age < 0.1f ? 0.8f : age > 0.84f ? 0.65f : 1f);
                float half = Range(rng, 0.46f, 0.6f) * (age < 0.1f ? 0.55f : 1f);
                // Hai lá già nhất khô, rũ sát thân.
                bool dead = age > 0.84f;
                float rise = dead ? 0.05f : Mathf.Lerp(1.2f, 0.55f, age) + Range(rng, -0.15f, 0.15f);
                float fall = dead ? 0.35f : Mathf.Lerp(0.3f, 0.75f, age);
                float reach = dead ? 0.3f : Mathf.Lerp(0.35f, 0.95f, Mathf.Min(1f, age * 1.6f));
                float shade = Range(rng, 0.85f, 1.05f);
                var dir = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                var right = new Vector3(-dir.z, 0f, dir.x);
                var start = new Vector3(lean, top - 0.25f * age, 0f);
                for (int s = 1; s <= 7; s++)
                {
                    float u = s / 7f;
                    peak = Mathf.Max(peak, start.y + (rise * u - fall * u * u) * length + half * 0.22f);
                }
                if (far && f % 2 == 1) continue;
                int first = a.Count;
                for (int s = 0; s <= segs; s++)
                {
                    float u = s / (float)segs;
                    Vector3 rib = start + dir * (length * reach * u) + Vector3.up * ((rise * u - fall * u * u) * length);
                    for (int i = -1; i <= 1; i++)
                    {
                        // Phiến gập chữ V quanh sống lá; lá khô cụp lại.
                        float w = half * (far ? 1.1f : 1f);
                        Vector3 p = rib + right * (i * w * (dead ? 0.6f : 1f)) + Vector3.up * (Mathf.Abs(i) * w * (dead ? -0.5f : 0.22f));
                        p.y = Mathf.Max(p.y, BananaLeafFloor);
                        Vector3 n = (Vector3.up + dir * 0.25f - right * (i * 0.3f)).normalized;
                        TropicalArt.BananaLeafUv(u, (i + 1) * 0.5f, dead, out float tu, out float tv);
                        a.Add(p, n, Col(shade * (i == 0 ? 1f : 0.9f), 0.15f + 0.85f * u), new Vector2(tu, tv));
                    }
                }
                for (int s = 0; s < segs; s++)
                    for (int i = 0; i < 2; i++)
                    {
                        int q = first + s * 3 + i;
                        a.Quad(q, q + 3, q + 4, q + 1);
                    }
            }
            return TreeCanopyMeshes.ToUnitHeight(a.Build("VegBanana" + (far ? "Lod" : "") + shape), peak);
        }

        /// <summary>Khóm lau ở mép nước (mét): thẻ mảnh cong ra ngoài, thưa để nhìn xuyên qua được.</summary>
        public static Mesh Reed(int shape)
        {
            var a = new TreeMeshAcc();
            var rng = new System.Random(301 + shape);
            int cards = 3 + shape;
            for (int k = 0; k < cards; k++)
            {
                float ang = k * Mathf.PI / cards + Range(rng, -0.3f, 0.3f);
                var ax = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                var fwd = new Vector3(-ax.z, 0f, ax.x);
                Vector3 foot = fwd * Range(rng, -0.25f, 0.25f) + ax * Range(rng, -0.15f, 0.15f);
                float h = ReedHeight * Range(rng, 0.72f, 1f);
                float w = Range(rng, 0.22f, 0.32f);
                float bend = Range(rng, -0.25f, 0.25f);
                float u0 = rng.Next(2) * 0.5f;
                int first = a.Count;
                for (int row = 0; row < 3; row++)
                {
                    float t = row * 0.5f;
                    for (int side = -1; side <= 1; side += 2)
                    {
                        Vector3 p = foot + ax * (side * w) + fwd * (bend * t * t) + Vector3.up * (h * t - 0.1f);
                        a.Add(p, (fwd * 0.3f + Vector3.up).normalized, Col(0.72f + 0.3f * t, t), new Vector2(u0 + (side + 1) * 0.25f, t));
                    }
                }
                for (int row = 0; row < 2; row++)
                {
                    int q = first + row * 2;
                    a.Quad(q, q + 2, q + 3, q + 1);
                }
            }
            return a.Build("VegReed" + shape);
        }

        /// <summary>Thân gãy cháy sém (mét, vật liệu vỏ): gốc đen than, ngọn toác răng cưa lộ gỗ sáng. Thấp và mảnh nên không che được người.</summary>
        public static Mesh Stump(int shape)
        {
            var a = new TreeMeshAcc();
            var rng = new System.Random(401 + shape);
            const int sides = 7;
            float r = 0.12f + 0.025f * shape;
            float tall = shape == 0 ? 0.95f : shape == 1 ? 0.7f : 0.5f;
            var lean = new Vector3(Range(rng, -0.12f, 0.12f), 0f, Range(rng, -0.12f, 0.12f));
            var tip = new float[sides];
            for (int s = 0; s < sides; s++) tip[s] = tall * (s % 2 == 0 ? Range(rng, 0.75f, 1f) : Range(rng, 0.4f, 0.65f));
            float[] radius = { r * 1.5f, r, r * 0.85f };
            float[] shade = { 0.45f, 0.55f, 1f };
            for (int row = 0; row < 3; row++)
                for (int s = 0; s <= sides; s++)
                {
                    float t = s * TwoPi / sides;
                    var d = new Vector3(Mathf.Cos(t), 0f, Mathf.Sin(t));
                    float y = row == 0 ? -0.2f : row == 1 ? tall * 0.25f : tip[s % sides];
                    a.Add(d * radius[row] + lean * Mathf.Max(0f, y) + Vector3.up * y, d, Col(shade[row] * Range(rng, 0.8f, 1f), 0f), new Vector2(s / (float)sides, y));
                }
            for (int row = 0; row < 2; row++)
                for (int s = 0; s < sides; s++)
                {
                    int q = row * (sides + 1) + s;
                    a.Quad(q, q + sides + 1, q + sides + 2, q + 1);
                }
            int centre = a.Add(lean * tall * 0.3f + Vector3.up * (tall * 0.35f), Vector3.up, Col(0.9f, 0f), new Vector2(0.5f, tall * 0.35f));
            for (int s = 0; s < sides; s++) a.Tri(centre, 2 * (sides + 1) + s + 1, 2 * (sides + 1) + s);
            return a.Build("VegStump" + shape);
        }
    }
}
