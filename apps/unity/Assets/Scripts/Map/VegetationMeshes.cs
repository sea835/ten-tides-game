using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace TenTides.Map
{
    /// <summary>
    /// Mesh thủ tục cho cây, cỏ cao và đồ vặt (không dùng tài nguyên ngoài). Toạ độ theo web, đơn vị mét, gốc ở mặt đất;
    /// ma trận instance lo việc lật trục X. Vertex colour: rgb nhân vào màu vật liệu (tối hơn ở lõi tán), a = trọng số gió.
    /// </summary>
    internal static class VegetationMeshes
    {
        private const float TwoPi = Mathf.PI * 2f;

        // Tán cây rừng (web Trees.tsx CANOPY_BLOBS): x, y, z, bán kính ở lean = 1.
        private static readonly Vector4[] CanopyBlobs =
        {
            new Vector4(0f, 0f, 0f, 2.2f),
            new Vector4(1.5f, -0.4f, 0.4f, 1.6f),
            new Vector4(-1.3f, -0.3f, -0.6f, 1.7f),
            new Vector4(0.2f, 0.9f, -0.3f, 1.5f),
            new Vector4(0.3f, -0.6f, -1.3f, 1.3f),
        };

        private static readonly Vector3[] IcoVerts =
        {
            new Vector3(-1, 1.618034f, 0), new Vector3(1, 1.618034f, 0), new Vector3(-1, -1.618034f, 0), new Vector3(1, -1.618034f, 0),
            new Vector3(0, -1, 1.618034f), new Vector3(0, 1, 1.618034f), new Vector3(0, -1, -1.618034f), new Vector3(0, 1, -1.618034f),
            new Vector3(1.618034f, 0, -1), new Vector3(1.618034f, 0, 1), new Vector3(-1.618034f, 0, -1), new Vector3(-1.618034f, 0, 1),
        };

        private static readonly int[] IcoFaces =
        {
            0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11,
            1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
            3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9,
            4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
        };

        /// <summary>Thân cây rừng: ống loe gốc (web broadTrunk, bỏ cành). Đáy chìm dưới đất.</summary>
        public static Mesh BroadTrunk()
        {
            var mb = new Builder();
            const int seg = 12;
            const int rings = 5;
            int prev = -1;
            for (int k = 0; k <= rings; k++)
            {
                float t = k / (float)rings;
                float y = -0.15f + 1.15f * t;
                float r = Mathf.Lerp(0.4f, 0.2f, t) * (1f + Mathf.Max(0f, 0.25f - y) * 2.2f);
                int cur = Ring(mb, new Vector3(0f, y, 0f), r, seg, 1f, 0f, 1f);
                if (prev >= 0) Bridge(mb, prev, cur, seg);
                prev = cur;
            }
            return mb.Build("VegBroadTrunk");
        }

        /// <summary>
        /// Tán cây rừng: lá thẻ alpha trên vỏ năm khối cầu (web canopy), UV trỏ vào atlas lá (VegetationArt.leafAtlas).
        /// Dựng ở lean = 1; lõi tối đặc nằm trong BroadCanopyCore để không bị cắt alpha.
        /// </summary>
        public static Mesh BroadCanopy()
        {
            var mb = new Builder();
            var rng = new System.Random(11);
            foreach (Vector4 b in CanopyBlobs) LeafCards(mb, new Vector3(b.x, b.y, b.z), b.w, 28, 0.95f, rng);
            return mb.Build("VegBroadCanopy");
        }

        /// <summary>Khối lá đặc bên trong tán (như web canopy, không có vân lá để không bị khoét lỗ); thẻ lá phủ ngoài.</summary>
        public static Mesh BroadCanopyCore()
        {
            var mb = new Builder();
            // Thân tán sáng vừa, ngay dưới lớp thẻ lá (0.8–1.0 r): 28 thẻ/khối không phủ kín, lõi 0.6r/0.45 cũ làm tán đen khi nhìn xa.
            foreach (Vector4 b in CanopyBlobs) Blob(mb, new Vector3(b.x, b.y, b.z), b.w * 0.82f, 0.85f, 0.25f);
            return mb.Build("VegBroadCanopyCore");
        }

        /// <summary>Số ô lá trong atlas (4 cột × 3 hàng, 10 lá có dùng).</summary>
        public const int LeafCells = 10;

        /// <summary>
        /// Thẻ lá ngẫu nhiên trên vỏ khối cầu bán kính r. Mỗi thẻ là một lá trong atlas, hướng theo pháp tuyến cầu
        /// (lá bám vỏ tán) với trục dài quay ngẫu nhiên. Wind = 1 ở ngoài: lá rìa đung nhiều hơn.
        /// </summary>
        private static void LeafCards(Builder mb, Vector3 centre, float r, int count, float leafLen, System.Random rng)
        {
            for (int k = 0; k < count; k++)
            {
                float z = (float)(rng.NextDouble() * 2.0 - 1.0);
                float a = (float)(rng.NextDouble() * TwoPi);
                float rr = Mathf.Sqrt(Mathf.Max(0f, 1f - z * z));
                var d = new Vector3(rr * Mathf.Cos(a), z, rr * Mathf.Sin(a));
                Vector3 c = centre + d * (r * (0.8f + 0.2f * (float)rng.NextDouble()));

                Vector3 seedAxis = Mathf.Abs(d.y) < 0.9f ? Vector3.up : Vector3.right;
                Vector3 t = Vector3.Cross(d, seedAxis).normalized;
                Vector3 b = Vector3.Cross(d, t);
                float spin = (float)(rng.NextDouble() * TwoPi);
                Vector3 e1 = (t * Mathf.Cos(spin) + b * Mathf.Sin(spin)).normalized;
                Vector3 e2 = Vector3.Cross(d, e1).normalized;
                float len = leafLen * (0.8f + 0.4f * (float)rng.NextDouble());
                Vector3 ax = e1 * len * 0.5f;
                Vector3 ay = e2 * len * 0.35f;

                int cell = rng.Next(LeafCells);
                float u0 = (cell % 4) / 4f, u1 = (cell % 4 + 1) / 4f;
                float v1 = 1f - (cell / 4) / 3f, v0 = 1f - (cell / 4 + 1) / 3f;
                float wind = 0.7f + 0.3f * (float)rng.NextDouble();
                float shade = 0.8f + 0.25f * (float)rng.NextDouble();
                Color32 col = Shade(shade, wind);

                int i0 = mb.Add(c - ax - ay, d, col, new Vector2(u0, v0));
                int i1 = mb.Add(c + ax - ay, d, col, new Vector2(u1, v0));
                int i2 = mb.Add(c + ax + ay, d, col, new Vector2(u1, v1));
                int i3 = mb.Add(c - ax + ay, d, col, new Vector2(u0, v1));
                mb.Quad(i0, i1, i2, i3);
            }
        }

        /// <summary>Thân dừa: ống thon, cong theo 0.9·t² (web buildTrunk). Đáy y = 0, ngọn y = 1.</summary>
        public static Mesh PalmTrunk()
        {
            var mb = new Builder();
            const int seg = 10;
            const int rings = 6;
            int prev = -1;
            for (int k = 0; k <= rings; k++)
            {
                float t = k / (float)rings;
                int cur = Ring(mb, new Vector3(0.9f * t * t, t, 0f), Mathf.Lerp(0.3f, 0.17f, t), seg, 1f, 0f, 1f);
                if (prev >= 0) Bridge(mb, prev, cur, seg);
                prev = cur;
            }
            return mb.Build("VegPalmTrunk");
        }

        /// <summary>Tán dừa: chín tàu lá rủ, mỗi tàu một dải lưới (web buildCrown, bỏ chùm dừa).</summary>
        public static Mesh PalmCrown()
        {
            var mb = new Builder();
            const int count = 9;
            const int segs = 8;
            for (int f = 0; f < count; f++)
            {
                float angle = f / (float)count * TwoPi + (f % 2) * 0.2f;
                float length = 3.1f + (f % 3) * 0.35f;
                float young = f % 3 == 0 ? 0.5f : 0f;
                int first = mb.Count;
                for (int s = 0; s <= segs; s++)
                {
                    float u = s / (float)segs;
                    float along = u * length;
                    float droop = -(0.9f - young) * u * u * length * 0.45f + (0.35f + young) * u;
                    for (int side = -1; side <= 1; side += 2)
                    {
                        float width = 0.85f * side * Mathf.Min(1f, 0.3f + u * 2f);
                        var p = new Vector3(
                            Mathf.Cos(angle) * along - Mathf.Sin(angle) * width,
                            droop - Mathf.Abs(width) * 0.3f,
                            Mathf.Sin(angle) * along + Mathf.Cos(angle) * width);
                        mb.Add(p, Vector3.up, Shade(1f, 0.3f + 0.6f * u));
                    }
                }
                for (int s = 0; s < segs; s++)
                {
                    int a = first + s * 2;
                    mb.Quad(a, a + 2, a + 3, a + 1);
                }
            }
            return mb.Build("VegPalmCrown");
        }

        /// <summary>Khóm cỏ cao: sáu thẻ lá chéo, ba hàng mỗi thẻ (web grassTuft(6, 3, 0.32, 0.7)). Cao ~1 đơn vị, co theo instance.</summary>
        public static Mesh GrassTuft()
        {
            var mb = new Builder();
            const int cards = 6;
            const float spread = 0.32f;
            const float width = 0.4f;
            var rng = new System.Random(3);
            for (int k = 0; k < cards; k++)
            {
                float a = k / (float)cards * Mathf.PI + (float)rng.NextDouble() * 0.6f;
                float dx = Mathf.Cos(a);
                float dz = Mathf.Sin(a);
                float b = (float)rng.NextDouble() * TwoPi;
                float r = (float)rng.NextDouble() * spread;
                float h = 0.8f + (float)rng.NextDouble() * 0.2f;
                float lean = ((float)rng.NextDouble() - 0.5f) * 0.35f;
                int first = mb.Count;
                for (int row = 0; row < 3; row++)
                {
                    float t = row * 0.5f;
                    float bend = lean * t * t;
                    // Lá thuôn về ngọn; pháp tuyến nghiêng theo mặt thẻ để cỏ không sáng phẳng như thảm.
                    float w = width * (1f - 0.6f * t);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        float sd = side * 0.5f;
                        var p = new Vector3(
                            Mathf.Cos(b) * r + dx * sd * w - dz * bend,
                            h * t,
                            Mathf.Sin(b) * r + dz * sd * w + dx * bend);
                        var n = new Vector3(-dz * side * 0.6f, 0.8f, dx * side * 0.6f).normalized;
                        mb.Add(p, n, Shade(0.7f + 0.3f * t, t));
                    }
                }
                for (int row = 0; row < 2; row++)
                {
                    int a0 = first + row * 2;
                    mb.Quad(a0, a0 + 2, a0 + 3, a0 + 1);
                }
            }
            return mb.Build("VegGrassTuft");
        }

        /// <summary>Hộp đạn: khối 0,40 × 0,24 × 0,24 m, đáy y = 0.</summary>
        public static Mesh AmmoBox() => Box(new Vector3(-0.20f, 0f, -0.12f), new Vector3(0.20f, 0.24f, 0.12f), "VegAmmoBox");

        /// <summary>Can xăng: khối 0,20 × 0,34 × 0,14 m, đáy y = 0.</summary>
        public static Mesh Jerrycan() => Box(new Vector3(-0.10f, 0f, -0.07f), new Vector3(0.10f, 0.34f, 0.07f), "VegJerrycan");

        /// <summary>Lốp: vành phẳng ngoài 0,32 m, trong 0,16 m, dày 0,165 m, trục đứng (web FLAT đã áp sẵn).</summary>
        public static Mesh Tire()
        {
            var mb = new Builder();
            const int seg = 24;
            const float ro = 0.32f;
            const float ri = 0.16f;
            const float h = 0.165f;
            Vector3 top = new Vector3(0f, h, 0f);
            Vector3 up = Vector3.up;
            Vector3 down = Vector3.down;
            int outerTop = Ring(mb, top, ro, seg, 1f, 0f, 1f);
            int outerBottom = Ring(mb, Vector3.zero, ro, seg, 1f, 0f, 1f);
            int innerTop = Ring(mb, top, ri, seg, 1f, 0f, -1f);
            int innerBottom = Ring(mb, Vector3.zero, ri, seg, 1f, 0f, -1f);
            Bridge(mb, outerTop, outerBottom, seg);
            Bridge(mb, innerBottom, innerTop, seg);
            // Mặt trên và mặt dưới cần pháp tuyến thẳng đứng, nên dựng lại hai vành phẳng.
            int capTopOuter = Ring(mb, top, ro, seg, 1f, 0f, 1f, up);
            int capTopInner = Ring(mb, top, ri, seg, 1f, 0f, 1f, up);
            int capBotOuter = Ring(mb, Vector3.zero, ro, seg, 1f, 0f, 1f, down);
            int capBotInner = Ring(mb, Vector3.zero, ri, seg, 1f, 0f, 1f, down);
            Bridge(mb, capTopOuter, capTopInner, seg);
            Bridge(mb, capBotInner, capBotOuter, seg);
            return mb.Build("VegTire");
        }

        private static Mesh Box(Vector3 min, Vector3 max, string name)
        {
            var mb = new Builder();
            Vector3 a = min;
            Vector3 b = max;
            Face(mb, new Vector3(a.x, b.y, a.z), new Vector3(a.x, b.y, b.z), new Vector3(b.x, b.y, b.z), new Vector3(b.x, b.y, a.z), Vector3.up);
            Face(mb, new Vector3(a.x, a.y, b.z), new Vector3(a.x, a.y, a.z), new Vector3(b.x, a.y, a.z), new Vector3(b.x, a.y, b.z), Vector3.down);
            Face(mb, new Vector3(b.x, a.y, b.z), new Vector3(b.x, b.y, b.z), new Vector3(a.x, b.y, b.z), new Vector3(a.x, a.y, b.z), Vector3.forward);
            Face(mb, new Vector3(a.x, a.y, a.z), new Vector3(a.x, b.y, a.z), new Vector3(b.x, b.y, a.z), new Vector3(b.x, a.y, a.z), Vector3.back);
            Face(mb, new Vector3(b.x, a.y, a.z), new Vector3(b.x, b.y, a.z), new Vector3(b.x, b.y, b.z), new Vector3(b.x, a.y, b.z), Vector3.right);
            Face(mb, new Vector3(a.x, a.y, b.z), new Vector3(a.x, b.y, b.z), new Vector3(a.x, b.y, a.z), new Vector3(a.x, a.y, a.z), Vector3.left);
            return mb.Build(name);
        }

        private static void Face(Builder mb, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector3 n)
        {
            int i = mb.Count;
            mb.Add(p0, n, Shade(1f, 0f));
            mb.Add(p1, n, Shade(1f, 0f));
            mb.Add(p2, n, Shade(1f, 0f));
            mb.Add(p3, n, Shade(1f, 0f));
            mb.Quad(i, i + 1, i + 2, i + 3);
        }

        /// <summary>Vành tròn; nSign = -1 cho mặt trong (pháp tuyến hướng vào tâm); normal != null thì mọi đỉnh dùng pháp tuyến đó.</summary>
        private static int Ring(Builder mb, Vector3 centre, float radius, int seg, float shade, float wind, float nSign, Vector3? normal = null)
        {
            int first = mb.Count;
            for (int s = 0; s <= seg; s++)
            {
                float a = s * TwoPi / seg;
                var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                // UV: u quanh thân (0..1), v = độ cao gốc (mesh units; shader nhân chiều cao thật của instance).
                mb.Add(centre + dir * radius, normal ?? dir * nSign, Shade(shade, wind), new Vector2(s / (float)seg, centre.y));
            }
            return first;
        }

        private static void Bridge(Builder mb, int ringA, int ringB, int seg)
        {
            for (int s = 0; s < seg; s++) mb.Quad(ringA + s, ringB + s, ringB + s + 1, ringA + s + 1);
        }

        /// <summary>Khối cầu tam giác chia một lần (42 đỉnh, 80 mặt) quanh tâm, bán kính r.</summary>
        private static void Blob(Builder mb, Vector3 centre, float r, float shade, float wind)
        {
            var verts = new List<Vector3>(IcoVerts.Length);
            foreach (Vector3 v in IcoVerts) verts.Add(v.normalized);
            var faces = new List<int>();
            var mid = new Dictionary<long, int>();
            for (int f = 0; f < IcoFaces.Length; f += 3)
            {
                int a = IcoFaces[f];
                int b = IcoFaces[f + 1];
                int c = IcoFaces[f + 2];
                int ab = Midpoint(verts, mid, a, b);
                int bc = Midpoint(verts, mid, b, c);
                int ca = Midpoint(verts, mid, c, a);
                faces.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
            }
            int first = mb.Count;
            foreach (Vector3 v in verts) mb.Add(centre + v * r, v, Shade(shade, wind));
            for (int i = 0; i < faces.Count; i += 3) mb.Tri(first + faces[i], first + faces[i + 1], first + faces[i + 2]);
        }

        private static int Midpoint(List<Vector3> verts, Dictionary<long, int> cache, int a, int b)
        {
            long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
            if (cache.TryGetValue(key, out int idx)) return idx;
            idx = verts.Count;
            verts.Add(((verts[a] + verts[b]) * 0.5f).normalized);
            cache[key] = idx;
            return idx;
        }

        private static Color32 Shade(float shade, float wind)
        {
            byte s = (byte)Mathf.Clamp(Mathf.RoundToInt(shade * 255f), 0, 255);
            byte w = (byte)Mathf.Clamp(Mathf.RoundToInt(wind * 255f), 0, 255);
            return new Color32(s, s, s, w);
        }

        /// <summary>Gom đỉnh, pháp tuyến, màu và tam giác thành một Mesh (chỉ gọi lúc nạp bản đồ).</summary>
        private sealed class Builder
        {
            private readonly List<Vector3> _v = new List<Vector3>();
            private readonly List<Vector3> _n = new List<Vector3>();
            private readonly List<Color32> _c = new List<Color32>();
            private readonly List<Vector2> _uv = new List<Vector2>();
            private readonly List<int> _t = new List<int>();

            public int Count => _v.Count;

            public int Add(Vector3 p, Vector3 n, Color32 c, Vector2 uv = default)
            {
                _v.Add(p);
                _n.Add(n);
                _c.Add(c);
                _uv.Add(uv);
                return _v.Count - 1;
            }

            public void Tri(int a, int b, int c)
            {
                _t.Add(a);
                _t.Add(b);
                _t.Add(c);
            }

            public void Quad(int a, int b, int c, int d)
            {
                Tri(a, b, c);
                Tri(a, c, d);
            }

            public Mesh Build(string name)
            {
                var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
                mesh.SetVertices(_v);
                mesh.SetNormals(_n);
                mesh.SetColors(_c);
                mesh.SetUVs(0, _uv);
                mesh.SetTriangles(_t, 0);
                mesh.RecalculateBounds();
                return mesh;
            }
        }
    }
}
