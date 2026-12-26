using UnityEngine;

namespace TenTides.Map
{
    /// <summary>
    /// Tán và cành cây rừng (W23 veg, vòng 2). Không gian vật = không gian tán (gốc ở tâm khối tán, đơn vị mét, lean = 1).
    /// Khác VegetationMeshes.BroadCanopy: không còn khối lõi đặc; nhiều thẻ lá hơn nhưng UV lặp ô atlas (_LeafTiles) nên lá nhỏ,
    /// lớp trong thưa và tối để nhìn xuyên thấy cành và trời; mỗi thẻ có sắc riêng (vàng/xám/đậm) trong màu đỉnh.
    /// </summary>
    public static class TreeCanopyMeshes
    {
        /// <summary>Khối cầu tán (web Trees.tsx CANOPY_BLOBS): x, y, z, bán kính.</summary>
        private static readonly Vector4[] Blobs =
        {
            new Vector4(0f, 0f, 0f, 2.2f),
            new Vector4(1.5f, -0.4f, 0.4f, 1.6f),
            new Vector4(-1.3f, -0.3f, -0.6f, 1.7f),
            new Vector4(0.2f, 0.9f, -0.3f, 1.5f),
            new Vector4(0.3f, -0.6f, -1.3f, 1.3f),
        };

        public const int CanopyCardCount = 250;
        public const int LodCardCount = 56;
        /// <summary>Số ô atlas lá (khớp VegetationMeshes.LeafCells).</summary>
        private const int Cells = VegetationMeshes.LeafCells;
        /// <summary>UV cách mép ô tối thiểu để shader floor() ra đúng ô.</summary>
        public const float UvInset = 0.004f;

        public static Mesh Canopy() => BuildCards("VegCanopyCards", 41, new[] { 70, 44, 46, 50, 40 }, 1.45f, false);

        public static Mesh CanopyLod() => BuildCards("VegCanopyCardsLod", 43, new[] { 16, 10, 10, 10, 10 }, 2.0f, true);

        /// <summary>Cành chính từ thân (dưới tán) toả vào các khối lá, mỗi cành một nhánh nhỏ. Vật liệu vỏ + _RigidSway.</summary>
        public static Mesh Branches()
        {
            var a = new TreeMeshAcc();
            var rng = new System.Random(57);
            Vector3[] ends =
            {
                new Vector3(1.5f, -0.4f, 0.4f), new Vector3(-1.3f, -0.3f, -0.6f), new Vector3(0.3f, 0.2f, -1.3f),
                new Vector3(0.2f, 0.9f, -0.3f), new Vector3(1.0f, 0.4f, -1.0f), new Vector3(-0.9f, 0.5f, 1.0f),
            };
            for (int k = 0; k < ends.Length; k++)
            {
                // Bắt đầu cao hơn và toả ngang trước rồi mới vút lên: không còn que dựng đứng song song thân.
                Vector3 start = new Vector3(0f, -1.5f + 0.3f * k, 0f);
                Vector3 end = ends[k] * 0.95f;
                const int rings = 5;
                var c = new Vector3[rings];
                var r = new float[rings];
                for (int i = 0; i < rings; i++)
                {
                    float t = i / (rings - 1f);
                    float h = Mathf.Pow(t, 1.5f);
                    float w = Mathf.Pow(t, 0.75f);
                    // Rời thân chếch ~45° rồi vươn ngang, ngọn cong lên.
                    c[i] = new Vector3(Mathf.Lerp(start.x, end.x, w), Mathf.Lerp(start.y, end.y, h), Mathf.Lerp(start.z, end.z, w));
                    r[i] = Mathf.Lerp(0.15f - 0.01f * k, 0.03f, t);
                }
                TreeFootMeshes.Tube(a, c, r, 5, 0.9f);

                // Nhánh con ở giữa cành, chĩa ra ngoài và lên.
                Vector3 from = c[2];
                Vector3 outward = new Vector3(from.x, 0f, from.z).normalized;
                if (outward.sqrMagnitude < 0.01f) outward = Vector3.right;
                float spin = ((float)rng.NextDouble() - 0.5f) * 1.6f;
                Vector3 dir = (Quaternion.AngleAxis(spin * Mathf.Rad2Deg, Vector3.up) * outward + Vector3.up * 0.35f).normalized;
                float len = 0.8f + 0.5f * (float)rng.NextDouble();
                TreeFootMeshes.Tube(a, new[] { from, from + dir * (len * 0.5f), from + dir * len }, new[] { 0.045f, 0.03f, 0.012f }, 4, 0.9f);
            }
            return a.Build("VegCanopyBranches");
        }

        private static Mesh BuildCards(string name, int seed, int[] counts, float leafLen, bool isLod)
        {
            var a = new TreeMeshAcc();
            var rng = new System.Random(seed);
            for (int i = 0; i < Blobs.Length; i++)
            {
                Vector4 b = Blobs[i];
                Cards(a, new Vector3(b.x, b.y, b.z), b.w, counts[i], leafLen, rng, isLod);
            }
            return a.Build(name);
        }

        private static void Cards(TreeMeshAcc mb, Vector3 centre, float r, int count, float leafLen, System.Random rng, bool isLod)
        {
            for (int k = 0; k < count; k++)
            {
                // Đáy tán thưa: hướng chúc xuống bị bỏ bớt (bốc lại, tối đa 8 lần) nên số thẻ không đổi nhưng dồn lên sườn và đỉnh.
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
                // Khung thẻ: mặt hướng xuống thì dựng thẻ đứng (pháp tuyến nằm ngang) thay vì tấm ngang lòi ra đáy tán, nhìn ngược sáng thành vệt phẳng.
                Vector3 f = d;
                if (under > 0f)
                {
                    var flat = new Vector3(d.x, 0f, d.z);
                    flat = flat.sqrMagnitude > 1e-4f ? flat.normalized : Vector3.right;
                    f = Vector3.Lerp(d, flat, Mathf.Min(1f, under * 1.4f) * 0.9f).normalized;
                }

                // 72 % thẻ ở vỏ ngoài (0,95..1,12 r) tạo bề mặt tán; 28 % lớp trong thưa (0,45..0,85 r) để thấy sâu vào tán.
                bool outer = isLod || k >= count * 28 / 100;
                float shell = outer ? 0.90f + 0.10f * (float)rng.NextDouble() : 0.45f + 0.40f * (float)rng.NextDouble();
                Vector3 c = centre + d * (r * shell);

                Vector3 seedAxis = Mathf.Abs(f.y) < 0.9f ? Vector3.up : Vector3.right;
                Vector3 t = Vector3.Cross(f, seedAxis).normalized;
                Vector3 b = Vector3.Cross(f, t);
                float spin = (float)(rng.NextDouble() * Mathf.PI * 2.0);
                Vector3 e1 = (t * Mathf.Cos(spin) + b * Mathf.Sin(spin)).normalized;
                Vector3 e2 = Vector3.Cross(f, e1).normalized;
                // Nghiêng nhẹ khỏi tiếp tuyến (≤ 0,5 rad): nghiêng nhiều thì thẻ ở sườn tán nằm ngang, chĩa ra ngoài thành dải dẹt.
                float tilt = (0.12f + 0.38f * (float)rng.NextDouble()) * (rng.NextDouble() < 0.5 ? 1f : -1f);
                e2 = (e2 * Mathf.Cos(tilt) + f * Mathf.Sin(tilt)).normalized;

                float len = leafLen * (0.80f + 0.40f * (float)rng.NextDouble());
                Vector3 ax = e1 * (len * 0.5f);
                Vector3 ay = e2 * (len * 0.45f);
                // Giữ thẻ trong vỏ tán: kéo tâm vào trong đúng bằng phần thẻ nhô ra theo phương xuyên tâm.
                c -= d * ((Mathf.Abs(Vector3.Dot(ax, d)) + Mathf.Abs(Vector3.Dot(ay, d))) * 0.9f);

                int cell = rng.Next(Cells);
                float u0 = (cell % 4) / 4f + UvInset, u1 = (cell % 4 + 1) / 4f - UvInset;
                float v1 = 1f - (cell / 4) / 3f - UvInset, v0 = 1f - (cell / 4 + 1) / 3f + UvInset;
                float wind = (outer ? 0.75f : 0.45f) + 0.25f * (float)rng.NextDouble();

                float heightBoost = Mathf.Clamp((c.y + 1.5f) * 0.05f, -0.06f, 0.12f);
                float ao = (outer ? 0.92f : 0.72f) + 0.14f * (float)rng.NextDouble() + heightBoost;
                // Sắc từng thẻ: ~18 % vàng úa, ~15 % xám lục, còn lại trung tính; độ đậm lệch ±12 %.
                float pick = (float)rng.NextDouble();
                Vector3 tint = pick < 0.18f ? new Vector3(1.00f, 0.96f, 0.72f) : pick < 0.33f ? new Vector3(0.90f, 0.96f, 0.92f) : Vector3.one;
                ao *= (0.88f + 0.24f * (float)rng.NextDouble()) * (1f - 0.4f * under);
                Color32 col = new Color32(Ch(ao * tint.x), Ch(ao * tint.y), Ch(ao * tint.z), Ch(wind));

                Vector3 crownDir = (c + new Vector3(0f, 0.35f, 0f)).normalized;
                Vector3 n = (Vector3.Lerp(d, crownDir, 0.5f) + new Vector3(0f, 0.32f, 0f)).normalized;

                int i0 = mb.Add(c - ax - ay, n, col, new Vector2(u0, v0));
                mb.Add(c + ax - ay, n, col, new Vector2(u1, v0));
                mb.Add(c + ax + ay, n, col, new Vector2(u1, v1));
                mb.Add(c - ax + ay, n, col, new Vector2(u0, v1));
                mb.Quad(i0, i0 + 1, i0 + 2, i0 + 3);
            }
        }

        private static byte Ch(float v) => (byte)Mathf.Clamp(Mathf.RoundToInt(v * 255f), 0, 255);
    }
}
