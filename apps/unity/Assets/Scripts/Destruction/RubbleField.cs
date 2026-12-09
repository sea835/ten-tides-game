using System;
using System.Collections.Generic;
using TenTides.Map;
using UnityEngine;
using UnityEngine.Rendering;

namespace TenTides.DestructionView
{
    /// <summary>Một đống vụn cần đặt (toạ độ web, mét): tâm trên mặt sàn, bán trục dài/ngắn, chiều cao, góc xoay.</summary>
    public struct RubblePile
    {
        public double X, Y, Z;
        public float HalfLong, HalfShort, Height, Yaw;
    }

    /// <summary>
    /// Logic thuần của đống vụn sau khi khối vỡ: khối nào để lại vụn, bao nhiêu đống (theo chiều dài/diện tích),
    /// cỡ đống theo thể tích khối (vụn xốp, phần lớn văng mất), và có gộp vào đống gần đó không.
    /// </summary>
    public static class RubbleLayout
    {
        /// <summary>Khối nhỏ hơn thể tích này (m³) vỡ không để lại đống (đã có mảnh vỡ bay).</summary>
        public const double MinVolume = 0.2;
        public const float MaxHeight = 0.55f;
        public const float MinHeight = 0.1f;
        /// <summary>Đống mới cách đống cũ cùng vật liệu dưới khoảng này thì gộp (đống cũ to lên) thay vì thêm.</summary>
        public const float MergeRadius = 1.6f;
        public const int MaxPilesPerBox = 6;
        private const double PileSpacing = 3.5;

        /// <summary>Vật liệu nhẹ (kim loại tấm, biển, rào) để lại đống thấp và nhỏ hơn.</summary>
        public static bool IsLight(string mat)
        {
            switch (mat)
            {
                case "metal":
                case "container":
                case "hull":
                case "rust":
                case "sign":
                case "fence":
                    return true;
                default:
                    return false;
            }
        }

        public static bool LeavesRubble(BoxPlacement b)
        {
            if (b == null) return false;
            if (string.Equals(b.mat, "road", StringComparison.Ordinal)) return false;
            if (!string.IsNullOrEmpty(b.prop)) return false; // đồ vật (thùng, phuy) không để đống gạch
            return (double)b.w * b.h * b.d >= MinVolume;
        }

        /// <summary>Số đống cho một khối vỡ: rải dọc cạnh dài mỗi 3.5 m, khối rộng (sàn, mái) thêm hàng theo cạnh ngắn.</summary>
        public static int PileCount(BoxPlacement b, string quality)
        {
            if (!LeavesRubble(b)) return 0;
            double lng = Math.Max(b.w, b.d);
            double sht = Math.Min(b.w, b.d);
            int along = (int)Math.Ceiling(lng / PileSpacing);
            int across = sht > PileSpacing ? (int)Math.Ceiling(sht / PileSpacing) : 1;
            int n = Math.Max(1, Math.Min(MaxPilesPerBox, along * across));
            if (quality == "low") n = Math.Max(1, (n + 1) / 2);
            return n;
        }

        /// <summary>
        /// Đặt các đống cho khối <paramref name="b"/>; <paramref name="floorAt"/>(x, z, yTop) trả mặt sàn/đất dưới điểm.
        /// Đống trải rộng hơn chân khối (tường đổ ra hai bên), chiều cao lấy từ thể tích: V × 0.3 ≈ ½ diện tích × cao.
        /// </summary>
        public static int Layout(BoxPlacement b, string quality, System.Random rng, Func<double, double, double, double> floorAt, RubblePile[] output)
        {
            int n = Math.Min(PileCount(b, quality), output.Length);
            if (n == 0) return 0;
            bool wAlong = b.w >= b.d;
            double lng = wAlong ? b.w : b.d;
            double sht = wAlong ? b.d : b.w;
            int across = sht > PileSpacing ? (int)Math.Ceiling(sht / PileSpacing) : 1;
            int along = Math.Max(1, (int)Math.Ceiling(n / (double)across));
            across = Math.Max(1, (int)Math.Ceiling(n / (double)along));

            double vol = (double)b.w * b.h * b.d;
            float spreadShort = (float)Math.Max(sht, Math.Min(b.h * 0.55, 2.6)); // tường cao đổ ra rộng hơn bề dày
            float cellLong = (float)(lng / along);
            float cellShort = Math.Max(spreadShort / across, 0.5f);
            float halfLong = Mathf.Max(0.45f, cellLong * 0.62f);
            float halfShort = Mathf.Max(0.4f, cellShort * 0.62f);
            float area = Mathf.PI * halfLong * halfShort;
            float keep = IsLight(b.mat) ? 0.12f : 0.3f;
            float height = Mathf.Clamp((float)(vol * keep / n) / (0.5f * area), MinHeight, IsLight(b.mat) ? 0.25f : MaxHeight);

            double cr = Math.Cos(b.rot);
            double sr = Math.Sin(b.rot);
            double bottom = b.y - b.h * 0.5 + 0.05;
            int k = 0;
            for (int ia = 0; ia < along && k < n; ia++)
            {
                for (int ic = 0; ic < across && k < n; ic++)
                {
                    double ul = ((ia + 0.5) / along - 0.5) * lng + (rng.NextDouble() - 0.5) * cellLong * 0.3;
                    double us = ((ic + 0.5) / across - 0.5) * (across > 1 ? sht : 0.0) + (rng.NextDouble() - 0.5) * 0.4;
                    double u = wAlong ? ul : us;
                    double v = wAlong ? us : ul;
                    double x = b.x + u * cr + v * sr;
                    double z = b.z - u * sr + v * cr;
                    output[k++] = new RubblePile
                    {
                        X = x,
                        Z = z,
                        Y = floorAt(x, z, bottom),
                        HalfLong = halfLong * (0.85f + (float)rng.NextDouble() * 0.3f),
                        HalfShort = halfShort * (0.85f + (float)rng.NextDouble() * 0.3f),
                        Height = height * (0.8f + (float)rng.NextDouble() * 0.4f),
                        Yaw = (float)(-b.rot * Mathf.Rad2Deg) + (wAlong ? 0f : 90f) + ((float)rng.NextDouble() - 0.5f) * 20f,
                    };
                }
            }
            return k;
        }

        /// <summary>Cỡ sau khi gộp thêm một đống vào đống cũ: thể tích cộng dồn, cao tối đa <see cref="MaxHeight"/>, phần dư trải rộng.</summary>
        public static void Merge(ref RubblePile into, in RubblePile add)
        {
            float v0 = into.HalfLong * into.HalfShort * into.Height;
            float v1 = add.HalfLong * add.HalfShort * add.Height;
            float h = Mathf.Min(MaxHeight, Mathf.Max(into.Height, add.Height) * 1.12f);
            float areaScale = Mathf.Sqrt(Mathf.Max(1f, (v0 + v1) / Mathf.Max(1e-4f, into.HalfLong * into.HalfShort * h)));
            into.HalfLong = Mathf.Min(4.5f, into.HalfLong * areaScale);
            into.HalfShort = Mathf.Min(4.5f, into.HalfShort * areaScale);
            into.Height = h;
        }
    }

    /// <summary>
    /// Đống gạch vụn còn lại sau khi khối vỡ (B-VIS-9): pool cố định <see cref="MaxPiles"/> đống, mỗi đống một MeshRenderer
    /// dùng lại vật liệu PBR của chính mảng tường (UV theo mét như hộp), 6 biến thể mesh dựng một lần (gò thấp có cục vỡ).
    /// Chỉ để nhìn: không có collider (server không biết đống vụn, lính đi xuyên đống thấp ≤ 0.55 m).
    /// Hết chỗ thì đống cũ nhất bị thay; đống mới sát đống cũ cùng vật liệu thì gộp vào nhau.
    /// </summary>
    public sealed class RubbleField : MonoBehaviour
    {
        public const int MaxPiles = 128;
        public const int MeshVariants = 6;

        private struct Slot
        {
            public bool Active;
            public int BoxIndex;
            public Material Mat;
            public RubblePile Pile;
            public GameObject Go;
            public MeshFilter Filter;
            public MeshRenderer Renderer;
            public int Order;
        }

        private readonly Slot[] _slots = new Slot[MaxPiles];
        private readonly RubblePile[] _scratch = new RubblePile[RubbleLayout.MaxPilesPerBox];
        private readonly Mesh[] _meshes = new Mesh[MeshVariants];
        private readonly Dictionary<string, Material> _fallbackMats = new Dictionary<string, Material>(StringComparer.Ordinal);
        private readonly List<UnityEngine.Object> _owned = new List<UnityEngine.Object>();
        private readonly System.Random _rng = new System.Random(9157);
        private bool _built;
        private int _order;

        public int ActivePileCount
        {
            get
            {
                int n = 0;
                for (int i = 0; i < MaxPiles; i++) if (_slots[i].Active) n++;
                return n;
            }
        }

        public int PooledCount => _built ? MaxPiles : 0;

        public bool TryGetPile(int slot, out RubblePile pile, out int boxIndex)
        {
            if (slot >= 0 && slot < MaxPiles && _slots[slot].Active)
            {
                pile = _slots[slot].Pile;
                boxIndex = _slots[slot].BoxIndex;
                return true;
            }
            pile = default;
            boxIndex = -1;
            return false;
        }

        public void EnsureBuilt()
        {
            if (_built) return;
            _built = true;
            for (int v = 0; v < MeshVariants; v++)
            {
                _meshes[v] = BuildPileMesh(1000 + v * 77);
                _owned.Add(_meshes[v]);
            }
            var root = new GameObject("Pool_Rubble").transform;
            root.SetParent(transform, false);
            for (int i = 0; i < MaxPiles; i++)
            {
                var go = new GameObject($"Rubble_{i}");
                go.transform.SetParent(root, false);
                var mf = go.AddComponent<MeshFilter>();
                mf.sharedMesh = _meshes[i % MeshVariants];
                var mr = go.AddComponent<MeshRenderer>();
                mr.shadowCastingMode = ShadowCastingMode.On;
                mr.receiveShadows = true;
                go.SetActive(false);
                _slots[i] = new Slot { Go = go, Filter = mf, Renderer = mr, BoxIndex = -1 };
            }
        }

        /// <summary>
        /// Thêm đống vụn cho khối vừa vỡ. <paramref name="surface"/> là vật liệu bề mặt của khối (chunk); null thì dùng màu
        /// mảnh vỡ theo BoxMat. Trả số đống mới (không tính đống được gộp).
        /// </summary>
        public int AddForBox(int boxIndex, BoxPlacement b, string quality, Func<double, double, double, double> floorAt, Material surface)
        {
            if (b == null || floorAt == null) return 0;
            EnsureBuilt();
            int n = RubbleLayout.Layout(b, quality, _rng, floorAt, _scratch);
            if (n == 0) return 0;
            Material mat = surface != null ? surface : FallbackMat(b.mat);
            int added = 0;
            for (int k = 0; k < n; k++)
            {
                RubblePile p = _scratch[k];
                int near = FindNear(p, mat);
                if (near >= 0)
                {
                    RubbleLayout.Merge(ref _slots[near].Pile, p);
                    ApplyTransform(ref _slots[near]);
                    continue;
                }
                int slot = TakeSlot();
                ref Slot s = ref _slots[slot];
                s.Active = true;
                s.BoxIndex = boxIndex;
                s.Mat = mat;
                s.Pile = p;
                s.Order = ++_order;
                s.Renderer.sharedMaterial = mat;
                s.Filter.sharedMesh = _meshes[_rng.Next(MeshVariants)];
                ApplyTransform(ref s);
                if (!s.Go.activeSelf) s.Go.SetActive(true);
                added++;
            }
            return added;
        }

        /// <summary>Khối được dựng lại (ván mới): bỏ các đống của nó.</summary>
        public void ClearBox(int boxIndex)
        {
            for (int i = 0; i < MaxPiles; i++)
            {
                if (_slots[i].Active && _slots[i].BoxIndex == boxIndex) Deactivate(i);
            }
        }

        public void ClearAll()
        {
            for (int i = 0; i < MaxPiles; i++)
            {
                if (_slots[i].Active) Deactivate(i);
            }
        }

        private void Deactivate(int i)
        {
            _slots[i].Active = false;
            _slots[i].BoxIndex = -1;
            if (_slots[i].Go != null) _slots[i].Go.SetActive(false);
        }

        private int FindNear(in RubblePile p, Material mat)
        {
            float r2 = RubbleLayout.MergeRadius * RubbleLayout.MergeRadius;
            for (int i = 0; i < MaxPiles; i++)
            {
                if (!_slots[i].Active || _slots[i].Mat != mat) continue;
                RubblePile q = _slots[i].Pile;
                double dx = q.X - p.X, dz = q.Z - p.Z, dy = q.Y - p.Y;
                if (dx * dx + dz * dz < r2 && Math.Abs(dy) < 0.6) return i;
            }
            return -1;
        }

        private int TakeSlot()
        {
            int oldest = 0;
            int oldestOrder = int.MaxValue;
            for (int i = 0; i < MaxPiles; i++)
            {
                if (!_slots[i].Active) return i;
                if (_slots[i].Order < oldestOrder)
                {
                    oldestOrder = _slots[i].Order;
                    oldest = i;
                }
            }
            return oldest;
        }

        private static void ApplyTransform(ref Slot s)
        {
            RubblePile p = s.Pile;
            Vector3 pos = TenTides.Net.NetClient.WebToUnityPosition(p.X, p.Y, p.Z);
            s.Go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, p.Yaw, 0f));
            s.Go.transform.localScale = new Vector3(p.HalfLong, p.Height, p.HalfShort);
        }

        private Material FallbackMat(string matKey)
        {
            string key = string.IsNullOrEmpty(matKey) ? "concrete" : matKey;
            if (!_fallbackMats.TryGetValue(key, out Material m) || m == null)
            {
                m = DestructionUtils.CreateUrpMaterial(DestructionUtils.DebrisColorOf(key) * 0.85f, 0.08f, 0f);
                m.name = "RubbleFallback_" + key;
                _fallbackMats[key] = m;
                _owned.Add(m);
            }
            return m;
        }

        private void OnDestroy()
        {
            for (int i = _owned.Count - 1; i >= 0; i--)
            {
                if (_owned[i] == null) continue;
                if (Application.isPlaying) Destroy(_owned[i]);
                else DestroyImmediate(_owned[i]);
            }
            _owned.Clear();
        }

        /// <summary>
        /// Mesh đống vụn chuẩn hoá (bán kính 1, cao 1): gò lưới cực có nhiễu cục, mép chìm xuống −0.15 để ăn vào nền dốc,
        /// cộng 14 khối vỡ góc cạnh rải trên mặt. UV theo toạ độ ngang (mét sau khi scale gần đúng) cho vân của tường.
        /// </summary>
        private static Mesh BuildPileMesh(int seed)
        {
            var rng = new System.Random(seed);
            const int rings = 7, segs = 20;
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            float[] ringNoise = new float[segs];
            for (int s = 0; s < segs; s++) ringNoise[s] = (float)rng.NextDouble();

            verts.Add(new Vector3(0f, 1f, 0f));
            uvs.Add(Vector2.zero);
            for (int r = 1; r <= rings; r++)
            {
                float t = r / (float)rings;
                for (int s = 0; s < segs; s++)
                {
                    float a = s / (float)segs * Mathf.PI * 2f;
                    float edgeJag = 1f + (ringNoise[s] - 0.5f) * 0.35f * t;
                    float rad = t * edgeJag;
                    float bump = ((float)rng.NextDouble() - 0.5f) * 0.25f * (1f - t * 0.5f);
                    float h = Mathf.Pow(1f - t * t, 1.3f) + bump * (r < rings ? 1f : 0f);
                    if (r == rings) h = -0.15f;
                    var p = new Vector3(Mathf.Cos(a) * rad, Mathf.Max(-0.15f, h), Mathf.Sin(a) * rad);
                    verts.Add(p);
                    uvs.Add(new Vector2(p.x * 1.3f, p.z * 1.3f + p.y * 0.4f));
                }
            }
            for (int s = 0; s < segs; s++)
            {
                tris.Add(0);
                tris.Add(1 + (s + 1) % segs);
                tris.Add(1 + s);
            }
            for (int r = 1; r < rings; r++)
            {
                int a0 = 1 + (r - 1) * segs, b0 = 1 + r * segs;
                for (int s = 0; s < segs; s++)
                {
                    int s1 = (s + 1) % segs;
                    tris.Add(a0 + s); tris.Add(a0 + s1); tris.Add(b0 + s);
                    tris.Add(a0 + s1); tris.Add(b0 + s1); tris.Add(b0 + s);
                }
            }

            // Các cục vỡ: khối hộp méo xoay ngẫu nhiên, phẳng mặt (đỉnh riêng mỗi mặt cho cạnh sắc).
            for (int c = 0; c < 14; c++)
            {
                float a = (float)rng.NextDouble() * Mathf.PI * 2f;
                float d = Mathf.Sqrt((float)rng.NextDouble()) * 0.85f;
                float baseH = Mathf.Pow(1f - d * d, 1.3f);
                var center = new Vector3(Mathf.Cos(a) * d, baseH * 0.9f, Mathf.Sin(a) * d);
                var size = new Vector3(0.08f + (float)rng.NextDouble() * 0.14f, 0.12f + (float)rng.NextDouble() * 0.25f, 0.08f + (float)rng.NextDouble() * 0.14f);
                Quaternion q = Quaternion.Euler((float)rng.NextDouble() * 60f - 30f, (float)rng.NextDouble() * 360f, (float)rng.NextDouble() * 60f - 30f);
                AddChunk(verts, uvs, tris, center, size, q, rng);
            }

            var mesh = new Mesh { name = "RubblePile_" + seed };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static readonly Vector3[] CubeCorners =
        {
            new Vector3(-1, -1, -1), new Vector3(1, -1, -1), new Vector3(1, 1, -1), new Vector3(-1, 1, -1),
            new Vector3(-1, -1, 1), new Vector3(1, -1, 1), new Vector3(1, 1, 1), new Vector3(-1, 1, 1),
        };

        private static readonly int[] CubeFaces =
        {
            0, 3, 2, 1, // -z
            4, 5, 6, 7, // +z
            0, 4, 7, 3, // -x
            1, 2, 6, 5, // +x
            3, 7, 6, 2, // +y
            0, 1, 5, 4, // -y
        };

        private static void AddChunk(List<Vector3> verts, List<Vector2> uvs, List<int> tris, Vector3 c, Vector3 size, Quaternion q, System.Random rng)
        {
            var corners = new Vector3[8];
            for (int i = 0; i < 8; i++)
            {
                Vector3 k = CubeCorners[i];
                var jit = new Vector3(((float)rng.NextDouble() - 0.5f) * 0.5f, ((float)rng.NextDouble() - 0.5f) * 0.5f, ((float)rng.NextDouble() - 0.5f) * 0.5f);
                corners[i] = c + q * Vector3.Scale(k + jit, size * 0.5f);
            }
            for (int f = 0; f < 6; f++)
            {
                int b = verts.Count;
                for (int j = 0; j < 4; j++)
                {
                    Vector3 p = corners[CubeFaces[f * 4 + j]];
                    verts.Add(p);
                    uvs.Add(new Vector2(p.x * 1.3f + j * 0.07f, p.z * 1.3f + p.y * 0.9f));
                }
                tris.Add(b); tris.Add(b + 1); tris.Add(b + 2);
                tris.Add(b); tris.Add(b + 2); tris.Add(b + 3);
            }
        }
    }
}
