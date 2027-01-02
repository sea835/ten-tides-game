using System.Collections.Generic;
using UnityEngine;

namespace TenTides.AirView
{
    /// <summary>Ô màu trong atlas; <see cref="Paint"/> là sơn chiếu theo mét, còn lại là ô màu đặc.</summary>
    public static class JetSwatch
    {
        public const int Paint = -1;
        public const int Dark = 0;
        public const int Steel = 1;
        public const int Rubber = 2;
        public const int White = 3;
        public const int Olive = 4;
        public const int Yellow = 5;
        public const int Frame = 6;
        public const int Burnt = 7;
        public const int Bare = 8;
        public const int Chrome = 9;
        public const int Count = 10;

        // Bố cục atlas (v) và phạm vi mét mà mỗi vùng sơn phủ.
        public const float TopV0 = 0.00f, TopV1 = 0.36f, BottomV1 = 0.66f, SideV1 = 0.92f, SwatchV = 0.965f;
        public const float ZMin = -7.6f, ZMax = 7.6f, XHalf = 4.9f, YMin = -1.2f, YMax = 3.1f;
    }

    /// <summary>
    /// Dựng lưới tiêm kích: mặt lưới trơn (pháp tuyến trung bình), UV chiếu theo mét nên vân sơn không bị kéo giãn.
    /// </summary>
    public sealed class JetSurf
    {
        private readonly List<Vector3> _v = new List<Vector3>(8192);
        private readonly List<Vector3> _n = new List<Vector3>(8192);
        private readonly List<Vector2> _uv = new List<Vector2>(8192);
        private readonly List<int> _t = new List<int>(24576);

        public void Clear()
        {
            _v.Clear();
            _n.Clear();
            _uv.Clear();
            _t.Clear();
        }

        public Mesh ToMesh(string name)
        {
            var m = new Mesh { name = name };
            m.SetVertices(_v);
            m.SetNormals(_n);
            m.SetUVs(0, _uv);
            m.SetTriangles(_t, 0);
            m.RecalculateBounds();
            return m;
        }

        private static Vector2 Uv(Vector3 p, Vector3 face, int swatch)
        {
            if (swatch >= 0) return new Vector2((swatch + 0.5f) / JetSwatch.Count, JetSwatch.SwatchV);
            float u = Mathf.InverseLerp(JetSwatch.ZMin, JetSwatch.ZMax, p.z);
            if (Mathf.Abs(face.y) >= Mathf.Abs(face.x))
            {
                float t = Mathf.InverseLerp(-JetSwatch.XHalf, JetSwatch.XHalf, p.x);
                return face.y >= 0f
                    ? new Vector2(u, Mathf.Lerp(JetSwatch.TopV0, JetSwatch.TopV1, t))
                    : new Vector2(u, Mathf.Lerp(JetSwatch.TopV1, JetSwatch.BottomV1, t));
            }
            return new Vector2(u, Mathf.Lerp(JetSwatch.BottomV1, JetSwatch.SideV1, Mathf.InverseLerp(JetSwatch.YMin, JetSwatch.YMax, p.y)));
        }

        private int Vert(Vector3 p, Vector3 n, Vector2 uv)
        {
            _v.Add(p);
            _n.Add(n);
            _uv.Add(uv);
            return _v.Count - 1;
        }

        private void Flat(Vector3 a, Vector3 b, Vector3 c, Vector3 outward, int swatch)
        {
            Vector3 n = Vector3.Cross(b - a, c - a);
            if (n.sqrMagnitude < 1e-12f) return;
            n.Normalize();
            if (Vector3.Dot(n, outward) < 0f)
            {
                Vector3 tmp = b; b = c; c = tmp;
                n = -n;
            }
            _t.Add(Vert(a, n, Uv(a, n, swatch)));
            _t.Add(Vert(b, n, Uv(b, n, swatch)));
            _t.Add(Vert(c, n, Uv(c, n, swatch)));
        }

        /// <summary>
        /// Nối các vòng tiết diện thành mặt trơn. Hướng mặt ngoài tự suy từ tâm vòng; tấm hở dùng <paramref name="faceUp"/>
        /// (±1), <paramref name="faceSide"/> (±1) và vành phẳng quay về sau dùng <paramref name="faceBack"/>.
        /// </summary>
        public void Loft(Vector3[][] rings, bool closed, int swatch, bool capStart = false, bool capEnd = false, bool inward = false,
            int faceUp = 0, int faceSide = 0, bool faceBack = false)
        {
            int nr = rings.Length, n = rings[0].Length, quads = closed ? n : n - 1;
            var normals = new Vector3[nr * n];
            float score = 0f;
            for (int s = 0; s < nr - 1; s++)
            {
                Vector3 axis = Vector3.zero;
                for (int i = 0; i < n; i++) axis += rings[s][i] + rings[s + 1][i];
                axis /= 2 * n;
                for (int i = 0; i < quads; i++)
                {
                    int j = (i + 1) % n;
                    Vector3 a = rings[s][i], b = rings[s][j], c = rings[s + 1][j], d = rings[s + 1][i];
                    Vector3 fn = Vector3.Cross(c - a, d - b);
                    normals[s * n + i] += fn;
                    normals[s * n + j] += fn;
                    normals[(s + 1) * n + j] += fn;
                    normals[(s + 1) * n + i] += fn;
                    Vector3 want = faceUp != 0 ? Vector3.up * faceUp
                        : faceSide != 0 ? Vector3.right * faceSide
                        : faceBack ? Vector3.back
                        : (a + b + c + d) * 0.25f - axis;
                    score += Vector3.Dot(fn, want);
                }
            }
            float sign = score < 0f ? -1f : 1f;
            if (inward) sign = -sign;

            var map = new Dictionary<int, int>();
            int Get(int s, int i, Vector3 face)
            {
                Vector3 p = rings[s][i];
                Vector2 uv = Uv(p, face, swatch);
                int region = swatch >= 0 ? 0 : Mathf.Abs(face.y) >= Mathf.Abs(face.x) ? (face.y >= 0f ? 0 : 1) : 2;
                int key = (s * n + i) * 3 + region;
                if (!map.TryGetValue(key, out int idx))
                {
                    Vector3 nn = normals[s * n + i] * sign;
                    idx = Vert(p, nn.sqrMagnitude > 1e-14f ? nn.normalized : face, uv);
                    map.Add(key, idx);
                }
                return idx;
            }

            void Tri(int s0, int i0, int s1, int i1, int s2, int i2)
            {
                Vector3 face = Vector3.Cross(rings[s1][i1] - rings[s0][i0], rings[s2][i2] - rings[s0][i0]) * sign;
                if (face.sqrMagnitude < 1e-12f) return;
                face.Normalize();
                int a = Get(s0, i0, face), b = Get(s1, i1, face), c = Get(s2, i2, face);
                _t.Add(a);
                _t.Add(sign > 0f ? b : c);
                _t.Add(sign > 0f ? c : b);
            }

            for (int s = 0; s < nr - 1; s++)
            {
                for (int i = 0; i < quads; i++)
                {
                    int j = (i + 1) % n;
                    Tri(s, i, s, j, s + 1, j);
                    Tri(s, i, s + 1, j, s + 1, i);
                }
            }

            if (capStart) Cap(rings[0], rings[0][0] - rings[1][0], swatch, inward);
            if (capEnd) Cap(rings[nr - 1], rings[nr - 1][0] - rings[nr - 2][0], swatch, inward);
        }

        private void Cap(Vector3[] ring, Vector3 along, int swatch, bool inward)
        {
            Vector3 c = Vector3.zero;
            foreach (Vector3 p in ring) c += p;
            c /= ring.Length;
            Vector3 outward = (along.z >= 0f ? Vector3.forward : Vector3.back) * (inward ? -1f : 1f);
            for (int i = 0; i < ring.Length; i++) Flat(c, ring[i], ring[(i + 1) % ring.Length], outward, swatch);
        }

        /// <summary>Bịt đầu một cánh: dải giữa đường trên và đường dưới.</summary>
        public void Rib(Vector3[] a, Vector3[] b, Vector3 outward, int swatch)
        {
            for (int i = 0; i < a.Length - 1; i++)
            {
                Flat(a[i], a[i + 1], b[i + 1], outward, swatch);
                Flat(a[i], b[i + 1], b[i], outward, swatch);
            }
        }

        /// <summary>Tấm dày: bốn góc theo vòng, bề dày <paramref name="thickness"/> chia đều hai phía.</summary>
        public void Slab(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 thickness, int swatch)
        {
            Vector3 h = thickness * 0.5f;
            Vector3[] p = { a + h, b + h, c + h, d + h, a - h, b - h, c - h, d - h };
            Vector3 mid = (a + b + c + d) * 0.25f;
            int[] f = { 0, 1, 2, 3, 4, 5, 6, 7, 0, 1, 5, 4, 1, 2, 6, 5, 2, 3, 7, 6, 3, 0, 4, 7 };
            for (int i = 0; i < f.Length; i += 4)
            {
                Vector3 p0 = p[f[i]], p1 = p[f[i + 1]], p2 = p[f[i + 2]], p3 = p[f[i + 3]];
                Vector3 outward = (p0 + p1 + p2 + p3) * 0.25f - mid;
                Flat(p0, p1, p2, outward, swatch);
                Flat(p0, p2, p3, outward, swatch);
            }
        }

        /// <summary>Tiện tròn quanh trục: profile.x = dọc trục, profile.y = bán kính.</summary>
        public void Lathe(Vector3 origin, Vector3 axis, Vector2[] profile, int segs, int swatch)
        {
            axis.Normalize();
            Vector3 right = Vector3.Cross(axis, Mathf.Abs(axis.y) < 0.9f ? Vector3.up : Vector3.forward).normalized;
            Vector3 up = Vector3.Cross(right, axis);
            var rings = new Vector3[profile.Length][];
            for (int s = 0; s < profile.Length; s++)
            {
                rings[s] = new Vector3[segs];
                for (int i = 0; i < segs; i++)
                {
                    float a = (float)i / segs * Mathf.PI * 2f;
                    rings[s][i] = origin + axis * profile[s].x + (up * -Mathf.Cos(a) + right * Mathf.Sin(a)) * profile[s].y;
                }
            }
            Loft(rings, true, swatch);
        }

        /// <summary>Ống liền theo đường gấp khúc (gọng kính), không hở ở khớp.</summary>
        public void Tube(Vector3[] path, float radius, int segs, int swatch)
        {
            var rings = new Vector3[path.Length][];
            Vector3 side = Vector3.zero;
            for (int k = 0; k < path.Length; k++)
            {
                Vector3 t = (path[Mathf.Min(k + 1, path.Length - 1)] - path[Mathf.Max(k - 1, 0)]).normalized;
                side = k == 0 ? Vector3.Cross(t, Mathf.Abs(t.z) < 0.9f ? Vector3.forward : Vector3.up) : side - t * Vector3.Dot(side, t);
                side.Normalize();
                Vector3 other = Vector3.Cross(t, side);
                rings[k] = new Vector3[segs];
                for (int i = 0; i < segs; i++)
                {
                    float a = (float)i / segs * Mathf.PI * 2f;
                    rings[k][i] = path[k] + (side * Mathf.Cos(a) + other * Mathf.Sin(a)) * radius;
                }
            }
            Loft(rings, true, swatch, capStart: false);
        }

        public void Rod(Vector3 a, Vector3 b, float radius, int segs, int swatch)
        {
            float len = (b - a).magnitude;
            if (len < 1e-4f) return;
            Lathe(a, b - a, new[] { new Vector2(0f, radius), new Vector2(len, radius) }, segs, swatch);
        }
    }
}
