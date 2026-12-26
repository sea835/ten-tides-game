using System;
using System.Collections.Generic;
using UnityEngine;

namespace TenTides.Map
{
    /// <summary>
    /// Xác máy bay vận tải 2 động cơ thay phần NHÌN của các khối máy bay ở sân bay Mường Thanh (warDienBien.ts
    /// buildAirfield). Va chạm và phá huỷ vẫn theo khối; hình bám khối (lệch ≤ 0,3 m ở chỗ đứng / nấp được, trừ cánh quạt
    /// mảnh và đỉnh đuôi đứng). Lưới dựng trong hệ cục bộ của từng khối, +Z là mũi.
    /// </summary>
    public static class AircraftDress
    {
        public enum Part { None, Fuselage, Wing, Fin, Tailplane }

        private const int Skin = 0, Dark = 1, Glass = 2;

        // Nhận theo màu sơn + cỡ khối của content (không thêm nhãn để khỏi đổi dữ liệu xuất).
        public static Part Classify(BoxPlacement b)
        {
            if (b == null || b.mat != "metal") return Part.None;
            if (string.Equals(b.tint, "#7a7d72", StringComparison.OrdinalIgnoreCase))
                return Is(b, 2.6f, 2.4f, 19f) ? Part.Fuselage : Part.None;
            if (!string.Equals(b.tint, "#6f7268", StringComparison.OrdinalIgnoreCase)) return Part.None;
            if (Is(b, 28f, 0.35f, 3.4f)) return Part.Wing;
            if (Is(b, 0.3f, 3f, 2.6f)) return Part.Fin;
            return Is(b, 9f, 0.3f, 2f) ? Part.Tailplane : Part.None;
        }

        private static bool Is(BoxPlacement b, float w, float h, float d) =>
            Mathf.Abs(b.w - w) < 0.01f && Mathf.Abs(b.h - h) < 0.01f && Mathf.Abs(b.d - d) < 0.01f;

        public static int Place(Transform mapRoot, BoxPlacement[] boxes, bool[] placed, LoadedMap loaded, Material metal)
        {
            if (mapRoot == null || boxes == null || placed == null || metal == null) return 0;
            Livery livery = null;
            Transform root = null;
            int dressed = 0;
            for (int i = 0; i < Mathf.Min(boxes.Length, placed.Length); i++)
            {
                if (placed[i]) continue;
                BoxPlacement b = boxes[i];
                Part part = Classify(b);
                if (part == Part.None) continue;
                if (root == null)
                {
                    root = new GameObject("Aircraft").transform;
                    root.gameObject.layer = mapRoot.gameObject.layer;
                    root.SetParent(mapRoot, false);
                    livery = new Livery(metal, loaded);
                }

                var go = new GameObject($"{part}_{i}");
                go.layer = root.gameObject.layer;
                go.transform.SetParent(root, false);
                go.transform.localPosition = new Vector3(-b.x, b.y, b.z);
                go.transform.localRotation = MapLoader.BoxRotation(b);

                var body = new Builder();
                Builder props = null;
                Material skin = livery.Plain;
                if (part == Part.Fuselage)
                {
                    Fuselage(body);
                    skin = livery.Fuselage;
                }
                else if (part == Part.Wing)
                {
                    Wing(body, 14f, 3.4f, 0.2f, 0.35f, 21);
                    skin = livery.Wing;
                    props = new Builder();
                    for (int side = -1; side <= 1; side += 2) Engine(body, props, side * 3.5f, side > 0);
                }
                else if (part == Part.Tailplane) Wing(body, 4.5f, 2f, 0.2f, 0.3f, 9);
                else Fin(body);

                Emit(go.transform, "Body", body, loaded, new[] { skin, livery.Dark, livery.Glass }, i);
                // Cánh quạt, bộ phận tối của động cơ dùng cùng bảng vật liệu.
                if (props != null) Emit(go.transform, "Props", props, loaded, new[] { livery.Plain, livery.Dark, livery.Glass }, i);
                loaded?.SetPropGroup(i, go);
                placed[i] = true;
                dressed++;
            }
            return dressed;
        }

        private static float Hash(int a, int b)
        {
            float v = Mathf.Sin(a * 127.1f + b * 311.7f) * 43758.55f;
            return v - Mathf.Floor(v);
        }

        /// <summary>
        /// Vật liệu vỏ: bản sao vật liệu tôn của khối (giữ shader và keyword nên bản build còn biến thể), thay mọi ảnh bằng
        /// ảnh vỏ nhôm vẽ lúc nạp: đường ghép tấm, đinh tán, cửa sổ, ám khói, lỗ thủng.
        /// </summary>
        private sealed class Livery
        {
            public readonly Material Fuselage, Wing, Plain, Dark, Glass;
            private static readonly Color Aluminium = new Color(0.42f, 0.43f, 0.37f);

            public Livery(Material metal, LoadedMap loaded)
            {
                var flat = Solid(new Color(0.5f, 0.5f, 1f, 1f), true, loaded);
                var gloss = Solid(new Color(0.3f, 0.3f, 0.3f, 1f), true, loaded);
                Material Make(string name, Texture2D albedo, Color color, float smoothness)
                {
                    var m = new Material(metal) { name = "Aircraft_" + name };
                    m.SetTexture("_BaseMap", albedo);
                    m.SetTexture("_BumpMap", flat);
                    m.SetTexture("_DetailAlbedoMap", Texture2D.linearGrayTexture);
                    m.SetTexture("_MetallicGlossMap", gloss);
                    m.SetTexture("_OcclusionMap", Texture2D.whiteTexture);
                    m.SetColor("_BaseColor", color);
                    m.SetFloat("_Smoothness", smoothness);
                    // Loang mảng theo toạ độ thế giới làm vỏ máy bay giống bê tông.
                    if (m.HasProperty("_TT_MacroStrength")) m.SetFloat("_TT_MacroStrength", 0.2f);
                    if (m.HasProperty("_TT_MossStrength")) m.SetFloat("_TT_MossStrength", 0f);
                    loaded?.TrackAsset(m);
                    return m;
                }

                Fuselage = Make("fuselage", Paint("fuselage", 1024, 256, FuselagePixel, loaded), Aluminium, 0.38f);
                Wing = Make("wing", Paint("wing", 1024, 256, WingPixel, loaded), Aluminium, 0.38f);
                Plain = Make("plain", Paint("plain", 256, 256, PlainPixel, loaded), Aluminium, 0.38f);
                Dark = Make("dark", Texture2D.whiteTexture, new Color(0.09f, 0.08f, 0.07f), 0.15f);
                Glass = Make("glass", Texture2D.whiteTexture, new Color(0.07f, 0.11f, 0.15f), 0.85f);
            }

            private static Texture2D Solid(Color c, bool linear, LoadedMap loaded)
            {
                var t = new Texture2D(1, 1, TextureFormat.RGBA32, false, linear);
                t.SetPixel(0, 0, c);
                t.Apply();
                loaded?.TrackAsset(t);
                return t;
            }

            private static Texture2D Paint(string name, int w, int h, Func<float, float, Color> pixel, LoadedMap loaded)
            {
                var px = new Color[w * h];
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                        px[y * w + x] = pixel((x + 0.5f) / w, (y + 0.5f) / h);
                var t = new Texture2D(w, h, TextureFormat.RGBA32, true)
                {
                    name = "Aircraft_" + name,
                    wrapMode = TextureWrapMode.Repeat,
                    filterMode = FilterMode.Trilinear,
                    anisoLevel = 8,
                };
                t.SetPixels(px);
                t.Apply(true, true);
                loaded?.TrackAsset(t);
                return t;
            }

            // Tấm nhôm theo mét: đường ghép mỗi (pw, ph), hàng đinh tán cạnh đường ghép, mỗi tấm xỉn một kiểu.
            private static float Panels(float a, float b, float pw, float ph)
            {
                float da = Mathf.Abs(a / pw - Mathf.Round(a / pw)) * pw;
                float db = Mathf.Abs(b / ph - Mathf.Round(b / ph)) * ph;
                float v = 0.93f + 0.1f * (Hash(Mathf.FloorToInt(a / pw), Mathf.FloorToInt(b / ph)) - 0.5f);
                if (Mathf.Min(da, db) < 0.014f) return v * 0.62f;
                bool rivet = (Mathf.Abs(da - 0.055f) < 0.014f && Mathf.Repeat(b, 0.11f) < 0.028f)
                             || (Mathf.Abs(db - 0.055f) < 0.014f && Mathf.Repeat(a, 0.11f) < 0.028f);
                return rivet ? v * 0.72f : v;
            }

            private static Color Soot(Color c, float amount) =>
                Color.Lerp(c, new Color(0.13f, 0.11f, 0.09f), Mathf.Clamp01(amount));

            private static Color PlainPixel(float u, float v)
            {
                float g = Panels(u * 2f, v * 2f, 1f, 0.5f);
                return new Color(g, g, g, 1f);
            }

            // u: đuôi → mũi (19 m); v: vòng quanh thân, bắt đầu từ đáy (270°).
            private static Color FuselagePixel(float u, float v)
            {
                float z = u * 19f - 9.5f;
                float angle = Mathf.Repeat(270f + v * 360f, 360f);
                float arc = v * 7.9f;
                float g = Panels(z, arc, 1.2f, 0.79f);
                var c = new Color(g, g, g, 1f);
                if (z > 8.45f && angle > 55f && angle < 125f) c = new Color(0.22f, 0.24f, 0.17f); // tấm chống loá ô-liu

                float side = Mathf.Min(Mathf.Abs(angle - 22f), Mathf.Abs(angle - 158f));
                float wz = Mathf.Abs(Mathf.Repeat(z + 3.4f, 1.15f) - 0.575f);
                if (z > -3.4f && z < 5.8f && side < 8f && wz < 0.2f)
                    c = side < 6f && wz < 0.15f ? new Color(0.05f, 0.07f, 0.1f) : new Color(0.4f, 0.42f, 0.4f);
                if (z > -5.2f && z < -3.5f && angle > 158f && angle < 212f) // cửa hàng mở toang
                    c = z > -5.1f && z < -3.6f && angle > 161f && angle < 209f ? new Color(0.03f, 0.03f, 0.03f) : new Color(0.35f, 0.36f, 0.33f);

                float noise = Mathf.PerlinNoise(z * 1.7f + 11f, arc * 1.7f) - 0.5f;
                float fine = Mathf.PerlinNoise(z * 7f, arc * 7f + 3f) - 0.5f;
                float dz = z + 0.8f, da = Mathf.DeltaAngle(angle, 50f) / 45f;
                float burn = 1f - Mathf.Sqrt(dz * dz * 0.18f + da * da) * 0.55f + noise * 0.9f + fine * 0.3f;
                c = Soot(c, burn * 1.5f);

                // Lỗ đạn và mảnh pháo: lõi đen, viền nhôm xước.
                for (int k = 0; k < 14; k++)
                {
                    float hz = k < 7 ? -0.8f + (Hash(k, 1) - 0.5f) * 5f : (Hash(k, 1) - 0.5f) * 16f;
                    float ha = k < 7 ? 50f + (Hash(k, 2) - 0.5f) * 110f : Hash(k, 2) * 360f;
                    float r = 0.07f + 0.17f * Hash(k, 3) * Hash(k, 3);
                    float x = z - hz, y = Mathf.DeltaAngle(angle, ha) * Mathf.Deg2Rad * 1.25f;
                    float d = Mathf.Sqrt(x * x + y * y) / r + fine * 1.4f;
                    if (d < 1f) return new Color(0.02f, 0.02f, 0.02f);
                    if (d < 1.35f) return new Color(0.8f, 0.8f, 0.76f);
                }
                return c;
            }

            // u: sải cánh (28 m); v: quanh profin, 0 và 1 là mép sau, 0,5 là mép trước.
            private static Color WingPixel(float u, float v)
            {
                float x = u * 28f - 14f;
                float chord = v * 7f;
                float g = Panels(x, chord, 1.4f, 1.15f);
                var c = new Color(g, g, g, 1f);
                if (chord > 3.25f && chord < 3.75f) c = new Color(0.12f, 0.12f, 0.11f); // đệm phá băng mép trước
                float aft = Mathf.Clamp01(Mathf.Abs(v - 0.5f) * 3f - 0.15f);
                float noise = Mathf.PerlinNoise(x * 4f, chord * 0.8f) - 0.5f;
                float exhaust = 1f - Mathf.Abs(Mathf.Abs(x) - 3.5f) / 0.9f + noise * 0.8f;
                return Soot(c, Mathf.Clamp01(exhaust) * aft * 1.3f);
            }
        }

        private sealed class Builder
        {
            public readonly List<Vector3> Verts = new List<Vector3>();
            public readonly List<Vector2> Uvs = new List<Vector2>();
            public readonly List<int>[] Tris = { new List<int>(), new List<int>(), new List<int>() };

            /// <summary>
            /// Nối các vòng điểm thành vỏ kín (hai đầu bịt quạt). Vòng khép bằng cách lặp lại điểm đầu (mối UV).
            /// </summary>
            public void Loft(Vector3[][] rings, Func<int, int, Vector2> uv, Func<int, int, int> material, int capA, int capB,
                Vector3 domeA = default, Vector3 domeB = default)
            {
                int start = Verts.Count;
                int n = rings[0].Length;
                for (int r = 0; r < rings.Length; r++)
                {
                    for (int s = 0; s < n; s++)
                    {
                        Verts.Add(rings[r][s]);
                        Uvs.Add(uv(r, s));
                    }
                }
                var faces = new List<(int a, int b, int c, int mat)>();
                for (int r = 0; r < rings.Length - 1; r++)
                {
                    for (int s = 0; s < n - 1; s++)
                    {
                        int a = start + r * n + s, b = a + 1, c = b + n, d = a + n;
                        int mat = material(r, s);
                        faces.Add((a, b, c, mat));
                        faces.Add((a, c, d, mat));
                    }
                }
                Cap(faces, start, n, domeA, capA, false);
                Cap(faces, start + (rings.Length - 1) * n, n, domeB, capB, true);

                // Chiều mặt theo thể tích có dấu, khỏi phụ thuộc thứ tự vòng của từng bộ phận.
                double volume = 0;
                foreach (var f in faces) volume += Vector3.Dot(Verts[f.a], Vector3.Cross(Verts[f.b], Verts[f.c]));
                foreach (var f in faces)
                {
                    List<int> t = Tris[f.mat];
                    t.Add(f.a);
                    t.Add(volume < 0 ? f.c : f.b);
                    t.Add(volume < 0 ? f.b : f.c);
                }
            }

            private void Cap(List<(int, int, int, int)> faces, int first, int n, Vector3 dome, int mat, bool end)
            {
                Vector3 mid = Vector3.zero;
                for (int s = 0; s < n - 1; s++) mid += Verts[first + s];
                int centre = Verts.Count;
                Verts.Add(mid / (n - 1) + dome);
                Uvs.Add(Uvs[first]);
                for (int s = 0; s < n - 1; s++)
                {
                    int a = first + s, b = a + 1;
                    faces.Add(end ? (a, b, centre, mat) : (b, a, centre, mat));
                }
            }
        }

        private static void Fuselage(Builder m)
        {
            const int sides = 20;
            const float a = 1.3f, b = 1.2f;
            float[] zs =
            {
                -9.5f, -9.15f, -8.6f, -7.8f, -6.8f, -5.6f, -4.4f, -3.2f, -2f, -0.8f, 0.4f, 1.6f, 2.8f, 4f, 5.2f, 6.2f,
                7f, 7.5f, 8f, 8.5f, 8.9f, 9.2f, 9.4f, 9.5f,
            };
            var shell = new Vector3[zs.Length][];
            for (int r = 0; r < zs.Length; r++)
            {
                float z = zs[r];
                float nose = Mathf.Clamp01((z - 6f) / 3.5f);
                float tail = Mathf.Clamp01((-2f - z) / 7.5f);
                float round = Mathf.Sqrt(1f - 0.75f * nose * nose);
                float half = a * round * (1f - 0.68f * Mathf.Pow(tail, 1.3f));
                float top = b * round - 0.1f * nose * nose - 0.25f * tail * tail;
                float bottom = -b * round - 0.1f * nose * nose + 1.15f * Mathf.Pow(tail, 1.5f); // đuôi vểnh
                shell[r] = new Vector3[sides + 1];
                for (int s = 0; s <= sides; s++)
                {
                    float t = (270f + 360f * (s % sides) / sides) * Mathf.Deg2Rad;
                    float c = Mathf.Cos(t), n = Mathf.Sin(t);
                    // Siêu elip bậc 2,4: nhìn tròn, góc hụt ≈ 0,43 m so với khối va chạm.
                    float x = half * Mathf.Sign(c) * Mathf.Pow(Mathf.Abs(c), 2f / 2.4f);
                    float y = Mathf.Sign(n) * Mathf.Pow(Mathf.Abs(n), 2f / 2.4f);
                    shell[r][s] = new Vector3(x, (top + bottom) * 0.5f + y * (top - bottom) * 0.5f, z);
                }
            }
            m.Loft(shell, (r, s) => new Vector2((zs[r] + 9.5f) / 19f, s / (float)sides),
                (r, s) => zs[r] >= 7f && zs[r] < 8.5f && s >= 7 && s < 13 ? Glass : Skin,
                Skin, Skin, new Vector3(0f, 0f, -0.3f), new Vector3(0f, 0f, 0.25f));

            // Bụng đuôi rách đổ xuống đất: lấp khoảng trống dưới đuôi vểnh, nơi khối va chạm vẫn đặc.
            var heap = new Vector3[5][];
            for (int r = 0; r < heap.Length; r++)
            {
                float z = -9.3f + 0.95f * r;
                float high = Mathf.Lerp(-0.1f, -0.9f, r / 4f);
                heap[r] = new Vector3[7];
                for (int s = 0; s < 7; s++)
                {
                    float t = (s % 6) * Mathf.PI / 3f;
                    float jag = 0.65f + 0.35f * Hash(r, s % 6);
                    float y = Mathf.Lerp(-b, high, 0.5f + 0.5f * Mathf.Sin(t) * jag);
                    heap[r][s] = new Vector3(0.95f * jag * Mathf.Cos(t), y, z);
                }
            }
            m.Loft(heap, (r, s) => Vector2.zero, (r, s) => (r + s) % 3 == 0 ? Skin : Dark, Dark, Dark);
        }

        // Profin NACA 4 số: nửa bề dày theo dây cung t ∈ [0, 1] (bề dày cực đại = 1).
        private static float Airfoil(float t) =>
            5f * (0.2969f * Mathf.Sqrt(t) - 0.126f * t - 0.3516f * t * t + 0.2843f * t * t * t - 0.1015f * t * t * t * t);

        private static Vector2[] Section(float lead, float trail, float thick)
        {
            float[] t = { 1f, 0.75f, 0.5f, 0.3f, 0.15f, 0.06f, 0.015f };
            var ring = new Vector2[t.Length * 2];
            for (int i = 0; i < t.Length; i++)
            {
                float z = Mathf.Lerp(lead, trail, t[i]);
                float y = Mathf.Max(Airfoil(t[i]), 0.02f) * thick;
                ring[i] = new Vector2(z, y);
                ring[ring.Length - 1 - i] = new Vector2(z, -y);
            }
            return ring;
        }

        private static void Wing(Builder m, float halfSpan, float chord, float sweep, float thick, int count)
        {
            var rings = new Vector3[count][];
            for (int r = 0; r < count; r++)
            {
                float x = Mathf.Lerp(-halfSpan, halfSpan, r / (count - 1f));
                float k = Mathf.Abs(x) / halfSpan;
                Vector2[] sec = Section(chord * 0.5f - sweep * k, -chord * 0.5f + sweep * k, thick * (1f - 0.4f * k));
                rings[r] = new Vector3[sec.Length + 1];
                for (int s = 0; s <= sec.Length; s++) rings[r][s] = new Vector3(x, sec[s % sec.Length].y, sec[s % sec.Length].x);
            }
            int last = rings[0].Length - 1;
            m.Loft(rings, (r, s) => new Vector2(r / (count - 1f), s / (float)last), (r, s) => Skin, Skin, Skin);
        }

        private static void Engine(Builder body, Builder props, float x, bool burnt)
        {
            // Chỉ nhô 0,3 m trước mép cánh và bán kính 0,45: không tạo chỗ nấp ngoài khối va chạm.
            float[] z = { 2.0f, 1.82f, 1.3f, 0.6f, -0.2f, -0.9f };
            float[] radius = { 0.36f, 0.45f, 0.45f, 0.4f, 0.26f, 0.08f };
            const int sides = 12;
            var rings = new Vector3[z.Length][];
            for (int r = 0; r < z.Length; r++)
            {
                rings[r] = new Vector3[sides + 1];
                for (int s = 0; s <= sides; s++)
                {
                    float t = (s % sides) * Mathf.PI * 2f / sides;
                    rings[r][s] = new Vector3(x + radius[r] * Mathf.Cos(t), radius[r] * Mathf.Sin(t), z[r]);
                }
            }
            body.Loft(rings, (r, s) => new Vector2(0.02f * s, 0.02f * r), (r, s) => r == 0 || (burnt && r < 3) ? Dark : Skin, Dark, Skin);

            for (int k = 0; k < (burnt ? 2 : 3); k++)
            {
                Quaternion q = Quaternion.Euler(0f, 0f, 120f * k + (burnt ? 40f : 0f));
                var blade = new Vector3[3][];
                for (int r = 0; r < 3; r++)
                {
                    float y = 0.1f + 0.55f * r;
                    float wide = r == 2 ? 0.05f : 0.11f;
                    float bend = r == 2 ? -0.35f : 0f; // đầu cánh quật cong khi đáp bụng
                    var at = new Vector3(x, 0f, 2.06f + bend);
                    blade[r] = new[]
                    {
                        at + q * new Vector3(-wide, y, -0.02f), at + q * new Vector3(wide, y, -0.02f),
                        at + q * new Vector3(wide, y, 0.02f), at + q * new Vector3(-wide, y, 0.02f),
                        at + q * new Vector3(-wide, y, -0.02f),
                    };
                }
                props.Loft(blade, (r, s) => Vector2.zero, (r, s) => Dark, Dark, Dark);
            }
        }

        // Đuôi đứng lớn bo tròn, có vây lưng chạy dài trên thân (kiểu C-47).
        private static void Fin(Builder m)
        {
            float[] ys = { -1.5f, -0.6f, -0.3f, 0.05f, 0.65f, 1.25f, 1.7f, 1.95f };
            float[] leads = { 1.3f, 3.4f, 2.1f, 1.35f, 1.1f, 0.75f, 0.15f, -0.5f };
            float[] trails = { -1.3f, -1.3f, -1.45f, -1.6f, -1.65f, -1.55f, -1.35f, -1.05f };
            var rings = new Vector3[ys.Length][];
            for (int r = 0; r < ys.Length; r++)
            {
                Vector2[] sec = Section(leads[r], trails[r], Mathf.Lerp(0.3f, 0.1f, r / (ys.Length - 1f)));
                rings[r] = new Vector3[sec.Length + 1];
                for (int s = 0; s <= sec.Length; s++) rings[r][s] = new Vector3(sec[s % sec.Length].y, ys[r], sec[s % sec.Length].x);
            }
            m.Loft(rings, (r, s) => new Vector2(rings[r][s].z * 0.5f, ys[r] * 0.5f), (r, s) => Skin, Skin, Skin);
        }

        private static void Emit(Transform parent, string name, Builder m, LoadedMap loaded, Material[] materials, int seed)
        {
            var mesh = new Mesh { name = $"Aircraft_{parent.name}_{name}" };
            mesh.SetVertices(m.Verts);
            mesh.SetUVs(0, m.Uvs);
            // Cùng kênh với khối hộp (TenTidesBoxPass): không cạnh hộp, loại kim loại để shader chặn metallic.
            var kinds = new Vector2[m.Verts.Count];
            for (int i = 0; i < kinds.Length; i++) kinds[i] = new Vector2(MapLoader.WeatherKind("metal"), (seed * 0.618034f) % 1f);
            mesh.SetUVs(4, kinds);

            var mats = new List<Material>();
            mesh.subMeshCount = m.Tris.Length;
            int used = 0;
            for (int i = 0; i < m.Tris.Length; i++)
            {
                if (m.Tris[i].Count == 0) continue;
                mesh.SetTriangles(m.Tris[i], used++);
                mats.Add(materials[i]);
            }
            mesh.subMeshCount = used;
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            loaded?.TrackAsset(mesh);

            var go = new GameObject(name);
            go.layer = parent.gameObject.layer;
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = mats.ToArray();
        }
    }
}
