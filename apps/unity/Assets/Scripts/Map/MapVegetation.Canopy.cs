using System.Collections.Generic;
using UnityEngine;

namespace TenTides.Map
{
    /// <summary>
    /// Bốn dáng cây lá rộng nhiệt đới. Thiết kế theo mét cho cây cao <see cref="RefHeight"/> m, lean = 1, rồi chia y cho RefHeight:
    /// thân, cành và tán cùng một không gian (y = phần chiều cao) nên dùng chung một ma trận instance và không bao giờ rời nhau.
    /// Tán là 6–7 cụm lá tách nhau (hở trời, viền không đều); UV1 mỗi đỉnh = (khoảng cách tới tâm cụm, độ cao trong cụm) cho bóng trong tán.
    /// Tầng xa dùng đúng các cụm và cành đó với ít thẻ/cạnh hơn nên không nhảy hình.
    /// </summary>
    public static class TreeCanopyMeshes
    {
        public const int ArchCount = 4;
        public const float RefHeight = 10f;
        public const int CanopyCardCount = 220;
        public const int LodCardCount = 52;
        /// <summary>UV cách mép ô tối thiểu để shader floor() ra đúng ô.</summary>
        public const float UvInset = 0.004f;
        private const int Cells = VegetationMeshes.LeafCells;
        private const float ClumpSquash = 0.82f;
        /// <summary>Kéo các cụm về tâm tán và nới rộng để chồng nhau thành một tán liền, không thành từng quả bông rời.</summary>
        private const float ClumpPull = 0.85f;
        private const float ClumpGrow = 1.15f;

        private sealed class Arch
        {
            /// <summary>Cụm lá: x, y, z (m), bán kính.</summary>
            public Vector4[] Clumps;
            /// <summary>Ngọn thân chính (m).</summary>
            public float Top;
            /// <summary>Độ lệch ngang của ngọn thân (m); đoạn dưới 2,5 m luôn thẳng để khớp va chạm.</summary>
            public Vector2 Bend;
            /// <summary>Chạc đôi: ngọn hai thân phụ tách ở <see cref="Top"/>; null = một thân.</summary>
            public Vector3[] Leaders;
        }

        private static readonly Arch[] Archs =
        {
            // Thấp, xoè rộng.
            new Arch { Top = 7.6f, Bend = new Vector2(0.15f, 0.1f), Clumps = new[] {
                new Vector4(0f, 9f, 0f, 1.5f), new Vector4(2.7f, 7f, 0.3f, 1.35f), new Vector4(-2.5f, 6.8f, -0.8f, 1.4f), new Vector4(0.6f, 7.4f, 2.6f, 1.25f),
                new Vector4(-0.5f, 7.1f, -2.7f, 1.2f), new Vector4(1.6f, 8.6f, -1.4f, 1.1f), new Vector4(-1.7f, 8.4f, 1.5f, 1.1f) } },
            // Cao, nhiều tầng.
            new Arch { Top = 10.4f, Bend = new Vector2(0.25f, -0.15f), Clumps = new[] {
                new Vector4(0.2f, 11f, 0f, 1.15f), new Vector4(-0.7f, 9.5f, 0.6f, 1.3f), new Vector4(1.8f, 8.3f, -0.3f, 1.15f), new Vector4(-2f, 7.3f, -0.4f, 1.3f),
                new Vector4(1.6f, 6.1f, 1.2f, 1.15f), new Vector4(-0.3f, 5.7f, -1.9f, 1.05f) } },
            // Chạc đôi.
            new Arch { Top = 4.3f, Bend = Vector2.zero, Leaders = new[] { new Vector3(-1.9f, 8.2f, 0f), new Vector3(1.9f, 9.3f, 0.4f) }, Clumps = new[] {
                new Vector4(-2.2f, 8.7f, 0f, 1.45f), new Vector4(-3.1f, 7.1f, 1.2f, 1.05f), new Vector4(-0.9f, 9.6f, -1.3f, 1.05f),
                new Vector4(2.2f, 9.9f, 0.4f, 1.45f), new Vector4(3.2f, 8.2f, -0.8f, 1.05f), new Vector4(1.2f, 8.6f, 1.8f, 1f) } },
            // Thân nghiêng, tán lệch thưa.
            new Arch { Top = 8.6f, Bend = new Vector2(1.3f, 0.2f), Clumps = new[] {
                new Vector4(1.6f, 9.8f, 0f, 1.4f), new Vector4(3.3f, 8f, 0.8f, 1.2f), new Vector4(2.4f, 6.9f, -1.8f, 1.15f),
                new Vector4(-0.9f, 8.8f, -0.6f, 1f), new Vector4(-1.9f, 6f, 0.7f, 0.85f), new Vector4(1f, 8.1f, 2.1f, 1f) } },
        };

        static TreeCanopyMeshes()
        {
            foreach (Arch arch in Archs)
            {
                Vector3 mid = Vector3.zero;
                foreach (Vector4 c in arch.Clumps) mid += (Vector3)c;
                mid /= arch.Clumps.Length;
                for (int i = 0; i < arch.Clumps.Length; i++)
                {
                    Vector4 c = arch.Clumps[i];
                    Vector3 p = mid + ((Vector3)c - mid) * ClumpPull;
                    arch.Clumps[i] = new Vector4(p.x, p.y, p.z, c.w * ClumpGrow);
                }
            }
        }

        public static Mesh Canopy(int arch) => BuildCards("VegCanopyCards" + arch, arch, 41 + arch, CanopyCardCount, 1.05f, false);

        public static Mesh CanopyLod(int arch) => BuildCards("VegCanopyCardsLod" + arch, arch, 43 + arch, LodCardCount, 2.0f, true);

        /// <summary>Thân thuôn hơi cong + cành chính lộ ra trong tán (một lưới, vật liệu vỏ).</summary>
        public static Mesh Bark(int arch) => BuildBark("VegTreeBark" + arch, arch, false);

        public static Mesh BarkLod(int arch) => BuildBark("VegTreeBarkLod" + arch, arch, true);

        /// <summary>
        /// Bạnh gốc chỉ cao ~0,8 m, tầm người giữ ~0,35 m (đúng collider), trên đó thuôn nhanh về ngọn. Đơn điệu giảm, không thắt.
        /// </summary>
        private static float TrunkRadiusAt(float y, float top)
        {
            if (y <= 0.9f) return Mathf.Lerp(0.56f, 0.37f, Mathf.InverseLerp(0f, 0.9f, y));
            if (y <= 2.2f) return Mathf.Lerp(0.37f, 0.33f, Mathf.InverseLerp(0.9f, 2.2f, y));
            return Mathf.Lerp(0.33f, 0.07f, Mathf.Pow(Mathf.InverseLerp(2.2f, top, y), 0.6f));
        }

        private static Vector3 TrunkAt(Arch arch, float y)
        {
            float t = Mathf.Clamp01((y - 2.5f) / Mathf.Max(0.1f, arch.Top - 2.5f));
            return new Vector3(arch.Bend.x * t * t, y, arch.Bend.y * t * t);
        }

        private static Mesh BuildBark(string name, int index, bool isLod)
        {
            Arch arch = Archs[index];
            var a = new TreeMeshAcc();
            var rng = new System.Random(57 + index);

            float[] ys = isLod
                ? new[] { -1.5f, 0.9f, 3f, arch.Top }
                : new[] { -1.5f, 0.2f, 0.9f, 2.2f, Mathf.Lerp(2.2f, arch.Top, 0.25f), Mathf.Lerp(2.2f, arch.Top, 0.5f), Mathf.Lerp(2.2f, arch.Top, 0.75f), arch.Top };
            // Chạc đôi: thân chính còn to ở chỗ tách, không thuôn về 7 cm.
            float taperTop = arch.Leaders != null ? 8f : arch.Top;
            var c = new Vector3[ys.Length];
            var r = new float[ys.Length];
            for (int i = 0; i < ys.Length; i++)
            {
                c[i] = TrunkAt(arch, ys[i]);
                r[i] = TrunkRadiusAt(ys[i], taperTop);
            }
            TreeFootMeshes.Tube(a, c, r, isLod ? 6 : 10, 1f);

            if (arch.Leaders != null)
            {
                Vector3 fork = TrunkAt(arch, arch.Top - 0.3f);
                foreach (Vector3 end in arch.Leaders)
                {
                    Vector3 mid = Vector3.Lerp(fork, end, 0.45f) + new Vector3((end.x - fork.x) * 0.2f, -0.3f, 0f);
                    TreeFootMeshes.Tube(a, new[] { fork, mid, end }, new[] { 0.19f, 0.13f, 0.06f }, isLod ? 4 : 7, 0.95f);
                }
            }

            foreach (Vector4 clump in arch.Clumps)
            {
                var centre = new Vector3(clump.x, clump.y, clump.z);
                // Cành rời thân dưới cụm lá (chạc đôi: rời thân phụ gần nhất), không thấp hơn 4,2 m.
                Vector3 start;
                if (arch.Leaders != null)
                {
                    Vector3 end = arch.Leaders[clump.x < 0f ? 0 : 1];
                    start = Vector3.Lerp(TrunkAt(arch, arch.Top - 0.3f), end, 0.55f);
                }
                else start = TrunkAt(arch, Mathf.Clamp(clump.y - 2.2f, 4.2f, arch.Top));
                Vector3 tip = Vector3.Lerp(start, centre, 0.95f);
                Vector3 elbow = Vector3.Lerp(start, tip, 0.55f);
                elbow.y = Mathf.Lerp(start.y, tip.y, 0.38f);
                float root = arch.Leaders != null ? 0.1f : TrunkRadiusAt(start.y, arch.Top + 1f) * 0.6f;
                Vector3 near = Vector3.Lerp(elbow, tip, 0.5f) + Vector3.up * 0.15f;
                if (isLod) TreeFootMeshes.Tube(a, new[] { start, elbow, tip }, new[] { root, root * 0.6f, 0.04f }, 3, 0.9f);
                else TreeFootMeshes.Tube(a, new[] { start, elbow, near, tip }, new[] { root, root * 0.65f, root * 0.4f, 0.03f }, 5, 0.9f);

                Vector3 dir = Quaternion.AngleAxis(((float)rng.NextDouble() - 0.5f) * 150f, Vector3.up) * new Vector3(tip.x - start.x, 0f, tip.z - start.z).normalized;
                float len = clump.w * (0.7f + 0.3f * (float)rng.NextDouble());
                if (!isLod) TreeFootMeshes.Tube(a, new[] { elbow, elbow + (dir + Vector3.up * 0.4f) * (len * 0.55f), elbow + (dir + Vector3.up * 0.8f) * len }, new[] { 0.05f, 0.03f, 0.012f }, 3, 0.9f);
            }
            return ToUnitHeight(a.Build(name));
        }

        /// <summary>y mét → phần chiều cao; pháp tuyến nhân ngược để sau ma trận (co y = chiều cao) vẫn đúng hướng.</summary>
        internal static Mesh ToUnitHeight(Mesh mesh, float height = RefHeight)
        {
            Vector3[] v = mesh.vertices;
            Vector3[] n = mesh.normals;
            for (int i = 0; i < v.Length; i++)
            {
                v[i].y /= height;
                n[i] = new Vector3(n[i].x, n[i].y * height, n[i].z).normalized;
            }
            mesh.vertices = v;
            mesh.normals = n;
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh BuildCards(string name, int index, int seed, int total, float leafLen, bool isLod)
        {
            Arch arch = Archs[index];
            var a = new TreeMeshAcc();
            var crown = new List<Vector2>(total * 4);
            var rng = new System.Random(seed);
            float area = 0f, done = 0f;
            foreach (Vector4 b in arch.Clumps) area += b.w * b.w;
            int used = 0;
            foreach (Vector4 b in arch.Clumps)
            {
                done += b.w * b.w;
                int upto = Mathf.RoundToInt(total * done / area);
                Cards(a, crown, new Vector3(b.x, b.y, b.z), b.w, upto - used, leafLen, rng, isLod);
                used = upto;
            }
            Mesh mesh = a.Build(name);
            mesh.SetUVs(1, crown);
            return ToUnitHeight(mesh);
        }

        private static void Cards(TreeMeshAcc mb, List<Vector2> crown, Vector3 centre, float r, int count, float leafLen, System.Random rng, bool isLod)
        {
            // Mỗi cụm méo một kiểu nên không thành hình cầu/đĩa đều.
            var stretch = new Vector2(0.8f + 0.45f * (float)rng.NextDouble(), 0.8f + 0.45f * (float)rng.NextDouble());
            for (int k = 0; k < count; k++)
            {
                // Đáy cụm thưa: hướng chúc xuống bị bỏ bớt (bốc lại, tối đa 8 lần) nên số thẻ không đổi nhưng dồn lên sườn và đỉnh.
                float z, ang;
                int tries = 0;
                do
                {
                    z = (float)(rng.NextDouble() * 2.0 - 1.0);
                    ang = (float)(rng.NextDouble() * Mathf.PI * 2.0);
                }
                while (++tries < 8 && z < -0.15f && rng.NextDouble() > Mathf.Lerp(1f, 0.15f, Mathf.InverseLerp(-0.15f, -0.7f, z)));
                float rr = Mathf.Sqrt(Mathf.Max(0f, 1f - z * z));
                var d = new Vector3(rr * Mathf.Cos(ang), z, rr * Mathf.Sin(ang));
                float under = Mathf.Clamp01((-z - 0.15f) / 0.6f);
                // Thẻ hướng xuống thì dựng đứng, không thành tấm ngang lòi ra đáy tán.
                Vector3 f = d;
                if (under > 0f)
                {
                    var flat = new Vector3(d.x, 0f, d.z);
                    flat = flat.sqrMagnitude > 1e-4f ? flat.normalized : Vector3.right;
                    f = Vector3.Lerp(d, flat, Mathf.Min(1f, under * 1.4f) * 0.9f).normalized;
                }

                // 72 % thẻ ở vỏ ngoài, 28 % lớp trong thưa và tối để thấy sâu vào cụm.
                bool outer = isLod || k >= count * 28 / 100;
                float shell = outer ? 0.75f + 0.4f * (float)rng.NextDouble() : 0.25f + 0.45f * (float)rng.NextDouble();
                // Một phần năm là chùm nhỏ chìa ra ngoài làm viền tơi (chỉ ở sườn và đỉnh: dưới đáy sẽ thành mảnh lơ lửng).
                bool sprig = !isLod && k % 5 == 0 && z > -0.1f;
                if (sprig) shell = 1.1f + 0.25f * (float)rng.NextDouble();
                if (z < -0.15f) shell = Mathf.Min(shell, 0.85f);

                Vector3 seedAxis = Mathf.Abs(f.y) < 0.9f ? Vector3.up : Vector3.right;
                Vector3 t = Vector3.Cross(f, seedAxis).normalized;
                Vector3 b = Vector3.Cross(f, t);
                float spin = (float)(rng.NextDouble() * Mathf.PI * 2.0);
                Vector3 e1 = (t * Mathf.Cos(spin) + b * Mathf.Sin(spin)).normalized;
                Vector3 e2 = Vector3.Cross(f, e1).normalized;
                float tilt = (0.12f + 0.38f * (float)rng.NextDouble()) * (rng.NextDouble() < 0.5 ? 1f : -1f);
                e2 = (e2 * Mathf.Cos(tilt) + f * Mathf.Sin(tilt)).normalized;

                float len = leafLen * (sprig ? 0.5f + 0.25f * (float)rng.NextDouble() : 0.75f + 0.6f * (float)rng.NextDouble());
                Vector3 ax = e1 * (len * 0.5f);
                Vector3 ay = e2 * (len * 0.45f);
                // Kéo vào một nửa phần thẻ nhô ra: viền lởm chởm nhưng không chĩa que.
                Vector3 off = d * Mathf.Max(0f, r * shell - (Mathf.Abs(Vector3.Dot(ax, d)) + Mathf.Abs(Vector3.Dot(ay, d))) * 0.5f);
                off = new Vector3(off.x * stretch.x, off.y * ClumpSquash, off.z * stretch.y);
                Vector3 c = centre + off;

                int cell = rng.Next(Cells);
                float u0 = (cell % 4) / 4f + UvInset, u1 = (cell % 4 + 1) / 4f - UvInset;
                float v1 = 1f - (cell / 4) / 3f - UvInset, v0 = 1f - (cell / 4 + 1) / 3f + UvInset;
                float wind = (outer ? 0.75f : 0.45f) + 0.25f * (float)rng.NextDouble();

                // Cụm thấp trong tán tối hơn cụm ngọn.
                float ao = (outer ? 0.92f : 0.70f) + 0.14f * (float)rng.NextDouble() + Mathf.Clamp((centre.y - 8f) * 0.05f, -0.12f, 0.12f);
                // Sắc từng thẻ: ~18 % vàng úa, ~15 % xám lục, còn lại trung tính; độ đậm lệch ±12 %.
                float pick = (float)rng.NextDouble();
                Vector3 tint = pick < 0.18f ? new Vector3(1.00f, 0.96f, 0.72f) : pick < 0.33f ? new Vector3(0.90f, 0.96f, 0.92f) : Vector3.one;
                ao *= (0.88f + 0.24f * (float)rng.NextDouble()) * (1f - 0.4f * under);
                // Ngọn non vàng sáng hơn, lõi và đáy ngả lục sẫm.
                tint = Vector3.Scale(tint, Vector3.Lerp(new Vector3(0.86f, 0.90f, 0.92f), new Vector3(1.14f, 1.10f, 0.86f), Mathf.Clamp01(off.y / r * 0.8f + 0.45f)));
                ao = Mathf.Max(ao, 0.62f);
                Color32 col = new Color32(Ch(ao * tint.x), Ch(ao * tint.y), Ch(ao * tint.z), Ch(wind));

                // Pháp tuyến không chúc hẳn xuống: nếu không, thẻ đáy chỉ nhận ánh đất và ra đen.
                Vector3 n = new Vector3(d.x, Mathf.Max(d.y + 0.45f, 0.1f), d.z).normalized;
                var shade = new Vector2(off.magnitude / r, Mathf.Clamp(off.y / (r * ClumpSquash), -1f, 1f));
                int i0 = mb.Add(c - ax - ay, n, col, new Vector2(u0, v0));
                mb.Add(c + ax - ay, n, col, new Vector2(u1, v0));
                mb.Add(c + ax + ay, n, col, new Vector2(u1, v1));
                mb.Add(c - ax + ay, n, col, new Vector2(u0, v1));
                mb.Quad(i0, i0 + 1, i0 + 2, i0 + 3);
                for (int q = 0; q < 4; q++) crown.Add(shade);
            }
        }

        private static byte Ch(float v) => (byte)Mathf.Clamp(Mathf.RoundToInt(v * 255f), 0, 255);
    }
}
