using TenTides.Core.MapGen;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace TenTides.Map
{
    /// <summary>
    /// Gốc cây rừng (W23 veg): rễ nổi, cành gãy, sỏi nhỏ (một lưới, vật liệu vỏ, tối ẩm rêu theo shader) và lá mục rải quanh gốc
    /// (một lưới thẻ lá phẳng, atlas lá nâu). Mỗi cây hai instance; nghiêng theo độ dốc đất để không lơ lửng/chìm trên sườn.
    /// </summary>
    public sealed partial class MapVegetation
    {
        /// <summary>Gốc cây ngoài tầm này không vẽ (chi tiết nhỏ, sương mù che).</summary>
        public const float FootCull = 75f;
        public const float LitterCull = 55f;
        private const float MaxFootTiltDeg = 25f;

        private void AddTreeFoot(Ctx c, List<MapTree> trees, Material barkMat)
        {
            Mesh foot = TreeFootMeshes.Foot();
            c.Loaded.TrackAsset(foot);
            Mesh litter = null;
            Material litterMat = null;
            if (c.Art?.leafAtlas != null)
            {
                litter = TreeFootMeshes.LeafLitter();
                c.Loaded.TrackAsset(litter);
                litterMat = Mat(c, "VegLeafLitter", LitterColour(c.Biome), 0.45f, 0f, 1f);
                Bind(litterMat, c.Art.leafAtlas, c.Art.leafNormal, null, cutoff: 0.42f, translucency: 0.15f, barkMapping: false, shadowStrength: 0.7f, foliage: true, bumpScale: 0.5f, leafTiles: 2f);
            }

            var footCells = new Dictionary<long, List<Matrix4x4>>();
            var litterCells = new Dictionary<long, List<Matrix4x4>>();
            foreach (MapTree t in trees)
            {
                if (t.Kind == "palm") continue;
                var rng = new Mulberry32(HashId(t.Id) ^ 0xA5F00Du);
                float gy = GroundY(c, t.X, t.Z);
                Quaternion tilt = GroundTilt(c, t.X, t.Z);
                float lean = (float)t.Lean;
                long key = CellKey((int)System.Math.Floor(-t.X / TreeCell), (int)System.Math.Floor(t.Z / TreeCell));

                // Gốc đặt cùng cao độ và cùng tỉ lệ với thân (gy − 0.2) để rễ ôm sát chỗ thân loe ra.
                Quaternion footRot = tilt * Quaternion.Euler(0f, rng.Next() * 360f, 0f);
                AddCellMatrix(footCells, key, Mirror * Matrix4x4.TRS(new Vector3((float)t.X, gy - 0.2f, (float)t.Z), footRot, Vector3.one * lean));
                if (litter == null) continue;
                float s = (0.85f + 0.45f * rng.Next()) * Mathf.Max(0.8f, lean);
                Quaternion litterRot = tilt * Quaternion.Euler(0f, rng.Next() * 360f, 0f);
                AddCellMatrix(litterCells, key, Mirror * Matrix4x4.TRS(new Vector3((float)t.X, gy + 0.01f, (float)t.Z), litterRot, Vector3.one * s));
            }

            foreach (List<Matrix4x4> list in footCells.Values) AddBatches(foot, barkMat, list, castShadows: true, cull: FootCull);
            if (litter == null) return;
            foreach (List<Matrix4x4> list in litterCells.Values) AddBatches(litter, litterMat, list, castShadows: false, cull: LitterCull);
        }

        /// <summary>Nghiêng theo pháp tuyến mặt đất (lấy mẫu ±1 m), kẹp 25° để cây trên vách đá không đổ cả khối.</summary>
        private static Quaternion GroundTilt(Ctx c, double x, double z)
        {
            Vector3 n = new Vector3(
                GroundY(c, x - 1, z) - GroundY(c, x + 1, z),
                2f,
                GroundY(c, x, z - 1) - GroundY(c, x, z + 1)).normalized;
            return Quaternion.RotateTowards(Quaternion.identity, Quaternion.FromToRotation(Vector3.up, n), MaxFootTiltDeg);
        }

        /// <summary>Màu lá mục theo cảnh quan (sRGB): nâu ấm, tuyết thì nhạt, sa mạc thì rơm, rừng thì lẫn xanh úa.</summary>
        public static Color LitterColour(string biome)
        {
            Color brown = Hsl(0.105f, 0.45f, 0.55f);
            switch (biome)
            {
                case "snow": return Color.Lerp(brown, Srgb("#e4eaf0"), 0.55f);
                case "desert": return Hsl(0.12f, 0.34f, 0.58f);
                case "mud": return Hsl(0.09f, 0.32f, 0.40f);
                case "jungle": return Color.Lerp(brown, LeafColour(biome), 0.35f);
                default: return brown;
            }
        }
    }

    /// <summary>Lưới thủ tục cho gốc cây: đơn vị mét, gốc thân ở (0, 0.2, 0) (cao độ mặt đất = 0.2 như thân cây rừng).</summary>
    public static class TreeFootMeshes
    {
        /// <summary>Mặt đất trong hệ toạ độ lưới gốc (thân cây rừng chôn 0,2 m).</summary>
        public const float GroundLevel = 0.2f;
        public const int RootCount = 5;
        public const int TwigCount = 2;
        public const int PebbleCount = 3;
        public const int LitterCards = 12;
        /// <summary>Bán kính xa nhất của mọi mảnh (m), để test và culling biết phạm vi.</summary>
        public const float MaxReach = 2.75f;

        /// <summary>Rễ nổi + cành gãy + sỏi nhỏ. Vật liệu vỏ (BarkMapping): v theo độ cao nên rễ có vân dọc.</summary>
        public static Mesh Foot()
        {
            var a = new TreeMeshAcc();
            var rng = new System.Random(23);
            float g = GroundLevel;

            for (int k = 0; k < RootCount; k++)
            {
                float ang = (k + (float)rng.NextDouble() * 0.7f - 0.35f) * (Mathf.PI * 2f / RootCount);
                Vector3 dir = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                Vector3 side = new Vector3(-dir.z, 0f, dir.x);
                float reach = 0.75f + 0.3f * (float)rng.NextDouble();
                float wiggle = ((float)rng.NextDouble() - 0.5f) * 0.7f;
                const int rings = 6;
                var centres = new Vector3[rings];
                var radii = new float[rings];
                for (int i = 0; i < rings; i++)
                {
                    float t = i / (rings - 1f);
                    float along = Mathf.Lerp(0.35f, reach, t);
                    // Rễ bạnh: nhô nhẹ sát thân (đỉnh nằm trong thân loe), thuôn dần và chìm hẳn dưới đất ở đầu (không còn ván nghiêng).
                    float y = g + 0.06f * (1f - t) * (1f - t) - 0.11f * Mathf.Pow(t, 1.4f);
                    centres[i] = dir * along + side * (wiggle * Mathf.Sin(t * Mathf.PI * 0.9f)) + new Vector3(0f, y, 0f);
                    radii[i] = Mathf.Lerp(0.19f, 0.03f, Mathf.Pow(t, 0.7f));
                }
                Tube(a, centres, radii, 6, 1f, 0.5f);
            }

            for (int k = 0; k < TwigCount; k++)
            {
                float ang = (float)rng.NextDouble() * Mathf.PI * 2f;
                float dist = 0.8f + 1.0f * (float)rng.NextDouble();
                float len = 0.3f + 0.5f * (float)rng.NextDouble();
                float yaw = (float)rng.NextDouble() * Mathf.PI * 2f;
                float r = 0.022f + 0.016f * (float)rng.NextDouble();
                // Cành gãy 3 đoạn, mỗi đoạn lệch hướng ~0,5 rad; nằm bẹp và hơi lún (lưới đã nghiêng theo dốc đất), không đầu nào vênh lên.
                var pts = new Vector3[4];
                pts[0] = new Vector3(Mathf.Cos(ang) * dist, g - r * 0.35f, Mathf.Sin(ang) * dist);
                for (int s = 1; s < 4; s++)
                {
                    yaw += ((float)rng.NextDouble() - 0.5f) * 1.0f;
                    pts[s] = pts[s - 1] + new Vector3(Mathf.Cos(yaw), 0f, Mathf.Sin(yaw)) * (len / 3f);
                }
                Tube(a, pts, new[] { r, r * 1.05f, r * 0.8f, r * 0.55f }, 5, 1f);
            }

            for (int k = 0; k < PebbleCount; k++)
            {
                float ang = (float)rng.NextDouble() * Mathf.PI * 2f;
                float dist = 0.8f + 1.4f * (float)rng.NextDouble();
                float r = 0.07f + 0.07f * (float)rng.NextDouble();
                Vector3 p = new Vector3(Mathf.Cos(ang) * dist, g - r * 0.25f, Mathf.Sin(ang) * dist);
                // Sỏi dẹt: đáy rộng, một vành giữa thu nhỏ, đỉnh nhọn nhẹ (nắp tam giác quạt).
                Vector3[] c = { p, p + new Vector3(0f, r * 0.7f, 0f) };
                int ring0 = Tube(a, c, new[] { r, r * 0.8f }, 6, 1f);
                int ring1 = ring0 + 7;
                int apex = a.Add(p + new Vector3(0f, r * 1.0f, 0f), Vector3.up, 1f, new Vector2(0.5f, p.y + r));
                for (int s = 0; s < 6; s++) a.Tri(apex, ring1 + s + 1, ring1 + s);
            }
            return a.Build("VegTreeFoot");
        }

        /// <summary>Lá mục: thẻ lá phẳng, nằm sát đất (y ≈ 0), dày hơn quanh gốc. Dùng atlas lá, vật liệu foliage (pháp tuyến cố định hướng lên).</summary>
        public static Mesh LeafLitter()
        {
            var a = new TreeMeshAcc();
            var rng = new System.Random(31);
            for (int k = 0; k < LitterCards; k++)
            {
                float ang = (float)rng.NextDouble() * Mathf.PI * 2f;
                float dist = 0.55f + 1.7f * Mathf.Pow((float)rng.NextDouble(), 1.3f);
                float spin = (float)rng.NextDouble() * Mathf.PI * 2f;
                float size = 0.20f + 0.16f * (float)rng.NextDouble();
                float tilt = ((float)rng.NextDouble() - 0.5f) * 0.24f;
                Vector3 e1 = new Vector3(Mathf.Cos(spin), 0f, Mathf.Sin(spin));
                Vector3 e2 = new Vector3(-Mathf.Sin(spin), 0f, Mathf.Cos(spin));
                e2 = e2 * Mathf.Cos(tilt) + Vector3.up * Mathf.Sin(tilt);
                Vector3 c = new Vector3(Mathf.Cos(ang) * dist, 0.035f + k * 0.002f, Mathf.Sin(ang) * dist);
                Vector3 ax = e1 * (size * 0.5f);
                Vector3 ay = e2 * (size * 0.45f);

                int cell = rng.Next(VegetationMeshes.LeafCells);
                // UV cách mép ô 0,004: shader floor() ô atlas (_LeafTiles = 2); đúng mép thì đỉnh rơi sang ô bên cạnh và lá mục ra mảng đen đỏ.
                const float inset = TreeCanopyMeshes.UvInset;
                float u0 = (cell % 4) / 4f + inset, u1 = (cell % 4 + 1) / 4f - inset;
                float v1 = 1f - (cell / 4) / 3f - inset, v0 = 1f - (cell / 4 + 1) / 3f + inset;
                // Sắc từng lá: vàng úa sáng ↔ nâu ấm ↔ xám, để mảng lá không đồng một màu.
                float pick = (float)rng.NextDouble();
                float lum = 0.78f + 0.22f * (float)rng.NextDouble();
                Vector3 tint = pick < 0.35f ? new Vector3(1.0f, 0.93f, 0.62f) : pick < 0.75f ? Vector3.one : new Vector3(0.88f, 0.84f, 0.78f);
                var col = new Color32((byte)(255f * lum * tint.x), (byte)(255f * lum * tint.y), (byte)(255f * lum * tint.z), 0);
                int i0 = a.Add(c - ax - ay, Vector3.up, col, new Vector2(u0, v0));
                a.Add(c + ax - ay, Vector3.up, col, new Vector2(u1, v0));
                a.Add(c + ax + ay, Vector3.up, col, new Vector2(u1, v1));
                a.Add(c - ax + ay, Vector3.up, col, new Vector2(u0, v1));
                a.Tri(i0, i0 + 1, i0 + 2);
                a.Tri(i0, i0 + 2, i0 + 3);
            }
            return a.Build("VegLeafLitter");
        }

        /// <summary>
        /// Ống theo đường tâm, mỗi vành (sides + 1) đỉnh (đỉnh cuối trùng đỉnh đầu để UV khép). Trả về chỉ số đỉnh đầu của vành đầu.
        /// Thứ tự lượt vòng cho mặt trước hướng ra ngoài (khớp Ring/Bridge của VegetationMeshes), vì vật liệu vỏ lật pháp tuyến theo mặt.
        /// </summary>
        internal static int Tube(TreeMeshAcc a, Vector3[] centres, float[] radii, int sides, float shade, float squashY = 1f)
        {
            int first = a.Count;
            int prev = -1;
            Vector3 u = Vector3.right;
            for (int i = 0; i < centres.Length; i++)
            {
                Vector3 axis = (centres[Mathf.Min(i + 1, centres.Length - 1)] - centres[Mathf.Max(i - 1, 0)]).normalized;
                // Khung vành truyền từ vành trước: tính lại từ trục gần thẳng đứng làm hai vành lệch 90° và ống thắt như đồng hồ cát.
                u -= axis * Vector3.Dot(u, axis);
                if (u.sqrMagnitude < 1e-4f) u = Vector3.forward - axis * axis.z;
                u.Normalize();
                Vector3 v = Vector3.Cross(u, axis);
                int cur = a.Count;
                for (int s = 0; s <= sides; s++)
                {
                    float t = s * Mathf.PI * 2f / sides;
                    Vector3 d = u * Mathf.Cos(t) + v * Mathf.Sin(t);
                    a.Add(centres[i] + new Vector3(d.x, d.y * squashY, d.z) * radii[i], d, shade, new Vector2(s / (float)sides, centres[i].y));
                }
                if (prev >= 0)
                {
                    for (int s = 0; s < sides; s++) a.Quad(prev + s, cur + s, cur + s + 1, prev + s + 1);
                }
                prev = cur;
            }
            return first;
        }
    }

        internal sealed class TreeMeshAcc
        {
            private readonly List<Vector3> _v = new List<Vector3>();
            private readonly List<Vector3> _n = new List<Vector3>();
            private readonly List<Color32> _c = new List<Color32>();
            private readonly List<Vector2> _uv = new List<Vector2>();
            private readonly List<int> _t = new List<int>();

            public int Count => _v.Count;

            // Alpha = 0: không dính trọng số gió (gốc/lá mục đứng yên).
            public int Add(Vector3 p, Vector3 n, float shade, Vector2 uv)
            {
                byte s = (byte)Mathf.Clamp(Mathf.RoundToInt(shade * 255f), 0, 255);
                _v.Add(p);
                _n.Add(n);
                _c.Add(new Color32(s, s, s, 0));
                _uv.Add(uv);
                return _v.Count - 1;
            }

            /// <summary>Đỉnh có màu/trọng số gió riêng (thẻ lá: rgb = AO × sắc từng thẻ, a = trọng số gió).</summary>
            public int Add(Vector3 p, Vector3 n, Color32 col, Vector2 uv)
            {
                _v.Add(p);
                _n.Add(n);
                _c.Add(col);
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
                var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt16 };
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
