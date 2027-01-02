using System;
using TenTides.Map.Airfield;
using UnityEngine;
using Random = System.Random;

namespace TenTides.Map.Harbour
{
    /// <summary>
    /// Hình của bến cảng: một lưới, 4 draw call (sơn thép dùng chung một dải màu, gỗ, bê tông, kính).
    /// Toạ độ vào là (u, y, v) của <see cref="HarbourLayout"/>; Unity = (-u, y, v).
    /// </summary>
    public static class HarbourMeshes
    {
        public const int MaxTriangles = 30000, MaxCraneTriangles = 7000;

        public const int Red = 0, Blue = 1, Green = 2, Ochre = 3, Grey = 4, Teal = 5,
            Sheet = 6, Rust = 7, Plaster = 8, Yellow = 9, Dark = 10, Rubber = 11;

        private static readonly string[] Tints =
        {
            "#9c4a38", "#3f6488", "#567552", "#b58236", "#b4b0a4", "#47807e",
            "#93968f", "#77503a", "#d6c9a6", "#c4992c", "#45433f", "#2a2826",
        };

        // Màu vẽ bạc nắng, khác Tints (Tints nằm trong Boxes, không đổi).
        private static readonly string[] Paints =
        {
            "#8e4a3c", "#46607a", "#5c7056", "#a8844a", "#a9a498", "#557673",
            "#8d908a", "#6e4d3a", "#cbbd9a", "#b38f36", "#45433f", "#2a2826",
            "#a9796a", "#7d93a3", "#8d9c83", "#bea878",
        };

        private const int Stripes = 16;
        private const float TileU = 2.4f, TileV = 4f; // mét trên một ô dải màu
        private const float Pitch = 0.76f, Rib = 0.07f;

        public static string Tint(int color) => Tints[color];

        public static int LastCraneTriangles { get; private set; }

        private sealed class Ctx
        {
            public readonly AirfieldMeshBuilder Mb = new AirfieldMeshBuilder();
            public int Paint, Wood, Concrete, Glass;
            public int Tris;
            public float VScale = 1f; // vách cao hơn container: ép dải màu để vệt rỉ mép trên/dưới rơi đúng mép
            public float VBase; // chân container đang dựng: vệt rỉ trong dải màu tính theo thân, không theo độ cao thế giới
        }

        public static GameObject Build(Transform parent, LoadedMap loaded = null,
            System.Collections.Generic.IReadOnlyDictionary<string, Material> surfaceMaterials = null)
        {
            var mats = new AirfieldMaterials(AirfieldMaterials.Wrap(surfaceMaterials), loaded);
            Texture2D atlas = Atlas();
            loaded?.TrackAsset(atlas);
            var c = new Ctx();
            c.Paint = c.Mb.AddSlot(mats.CreatePaintedSurface("harbour_paint", "metal", atlas, Color.white,
                smoothness: 0.3f, metallic: 0.1f, macroStrength: 0.08f, dirtStrength: 0.3f, streakStrength: 0.1f, edgeWear: 0f));
            c.Wood = c.Mb.AddSlot(mats.Surface("wood", "#8a6a42"));
            c.Concrete = c.Mb.AddSlot(mats.Surface("concrete", "#8f8c82"));
            c.Glass = c.Mb.AddSlot(mats.Glass());

            var rand = new Random(32);
            foreach (HarbourLayout.Container box in HarbourLayout.Containers) Stack(c, box, rand);
            int before = c.Tris;
            Crane(c);
            LastCraneTriangles = c.Tris - before;
            Warehouse(c);
            Office(c);
            Props(c);

            var root = new GameObject("HarbourVisual");
            root.transform.SetParent(parent, false);
            c.Mb.Emit(root.transform, "HarbourMesh", loaded, parent != null ? parent.gameObject.layer : 0);
            return root;
        }

        // ------------------------------------------------------------------ hình cơ bản

        private static Vector3 P(float u, float y, float v) => new Vector3(-u, y, v);

        /// <summary>Quad theo vòng a-b-c-d (toạ độ Unity), lật chiều để mặt trước quay về <paramref name="n"/>.</summary>
        private static void Quad(Ctx c, int slot, Vector3 a, Vector3 b, Vector3 cc, Vector3 d, Vector3 n,
            Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud)
        {
            if (Vector3.Dot(Vector3.Cross(b - a, cc - a), n) < 0f)
                c.Mb.AddQuadUV(slot, a, d, cc, b, ua, ud, uc, ub, 7, 0.3f);
            else
                c.Mb.AddQuadUV(slot, a, b, cc, d, ua, ub, uc, ud, 7, 0.3f);
            c.Tris += 2;
        }

        private static Vector2 Uv(int color, float s, float y) =>
            new Vector2((color + 0.05f + 0.68f * Mathf.PingPong(s / TileU, 1f)) / Stripes, y / TileV);

        private static Vector2 Groove(int color, float y) => new Vector2((color + 0.9f) / Stripes, y / TileV);

        /// <summary>Quad sơn: cạnh a→d nằm ngang, cắt khúc ≤ 2,4 m để vân không bị kéo giãn.</summary>
        private static void Face(Ctx c, int color, Vector3 a, Vector3 b, Vector3 cc, Vector3 d, Vector3 n)
        {
            float len = Vector3.Distance(a, d);
            float h = Vector3.Distance(a, b);
            // Thanh mảnh kéo giãn vân không ai thấy, khỏi cắt.
            int parts = h < 0.7f ? 1 : Mathf.Max(1, Mathf.CeilToInt(len / TileU - 0.01f));
            bool flat = Mathf.Abs(n.y) > 0.7f;
            for (int i = 0; i < parts; i++)
            {
                float t0 = i / (float)parts, t1 = (i + 1) / (float)parts;
                Vector3 a0 = Vector3.Lerp(a, d, t0), a1 = Vector3.Lerp(a, d, t1);
                Vector3 b0 = Vector3.Lerp(b, cc, t0), b1 = Vector3.Lerp(b, cc, t1);
                float y0 = flat ? 0.5f : a.y - c.VBase, y1 = flat ? 0.5f + h : b.y - c.VBase;
                float w = len / parts;
                // Mỗi khúc dùng trọn một lượt ô màu (đi rồi về) nên không lệch mép.
                float s0 = i % 2 == 0 ? 0f : w, s1 = i % 2 == 0 ? w : 0f;
                Quad(c, c.Paint, a0, b0, b1, a1, n, Uv(color, s0, y0), Uv(color, s0, y1), Uv(color, s1, y1), Uv(color, s1, y0));
            }
        }

        /// <summary>Khối hộp sơn (tâm, cỡ, xoay theo toạ độ Unity). Bỏ mặt đáy khi chạm đất.</summary>
        private static void Block(Ctx c, int color, Vector3 center, Vector3 size, Quaternion rot)
        {
            Vector3 x = rot * new Vector3(size.x * 0.5f, 0f, 0f), y = rot * new Vector3(0f, size.y * 0.5f, 0f), z = rot * new Vector3(0f, 0f, size.z * 0.5f);
            bool grounded = center.y - size.y * 0.5f < 0.01f;
            void Side(Vector3 n, Vector3 t, Vector3 up) =>
                Face(c, color, center + n - t - up, center + n - t + up, center + n + t + up, center + n + t - up, n.normalized);
            Side(x, z, y);
            Side(-x, z, y);
            Side(z, x, y);
            Side(-z, x, y);
            if (size.x >= size.z) Side(y, x, z); else Side(y, z, x);
            if (!grounded) { if (size.x >= size.z) Side(-y, x, z); else Side(-y, z, x); }
        }

        private static void Box(Ctx c, int color, float u, float y, float v, float w, float h, float d) =>
            Block(c, color, P(u, y, v), new Vector3(w, h, d), Quaternion.identity);

        private static void Beam(Ctx c, int color, Vector3 from, Vector3 to, float thick)
        {
            Vector3 d = to - from;
            Block(c, color, (from + to) * 0.5f, new Vector3(thick, thick, d.magnitude),
                Quaternion.LookRotation(d.normalized, Mathf.Abs(d.normalized.y) > 0.95f ? Vector3.forward : Vector3.up));
        }

        private static void Wood(Ctx c, float u, float y, float v, float w, float h, float d)
        {
            c.Mb.AddBox(c.Wood, P(u, y, v), new Vector3(w, h, d), Quaternion.identity, 4, 0.4f);
            c.Tris += 12;
        }

        /// <summary>Vách tôn sóng: từ <paramref name="o"/> (chân, đầu vách) chạy theo t, mặt ngoài quay về n.</summary>
        private static void Corrugated(Ctx c, int color, Vector3 o, Vector3 t, Vector3 n, float len, float height, Random rand)
        {
            int count = Mathf.Max(1, Mathf.RoundToInt(len / Pitch));
            float p = len / count;
            // Vài vách bị móp: thêm một hàng đỉnh giữa rồi ấn lõm quanh một điểm.
            bool dented = rand != null && rand.NextDouble() < 0.22;
            float dentS = dented ? (float)rand.NextDouble() * len : 0f;
            float dentY = dented ? height * (0.3f + 0.4f * (float)rand.NextDouble()) : height;

            Vector3 At(float s, float y, float depth)
            {
                if (dented && Mathf.Abs(y - dentY) < 0.01f) depth += 0.13f * Mathf.Max(0f, 1f - Mathf.Abs(s - dentS) / 1.1f);
                return o + t * s + Vector3.up * y - n * Mathf.Min(depth, 0.095f);
            }

            void Strip(float s0, float d0, float s1, float d1)
            {
                bool slope = d0 != d1;
                Vector2 Tex(float s, float y)
                {
                    float row = (o.y + y - c.VBase) * c.VScale;
                    return slope ? Groove(color, row) : Uv(color, s, row);
                }
                void Row(float y0, float y1) => Quad(c, c.Paint, At(s0, y0, d0), At(s0, y1, d0), At(s1, y1, d1), At(s1, y0, d1), n,
                    Tex(s0, y0), Tex(s0, y1), Tex(s1, y1), Tex(s1, y0));
                if (dented) { Row(0f, dentY); Row(dentY, height); }
                else Row(0f, height);
            }

            for (int i = 0; i < count; i++)
            {
                float s = i * p;
                Strip(s, 0f, s + 0.34f * p, 0f);
                Strip(s + 0.34f * p, 0f, s + 0.5f * p, Rib);
                Strip(s + 0.5f * p, Rib, s + 0.84f * p, Rib);
                Strip(s + 0.84f * p, Rib, s + p, 0f);
            }
        }

        // ------------------------------------------------------------------ container

        private static void Stack(Ctx c, HarbourLayout.Container box, Random rand)
        {
            for (int level = 0; level < box.Levels; level++)
            {
                int color = level == 0 ? box.Color : (box.Color + level * 2 + rand.Next(2)) % 6;
                // Một phần bạc hẳn: bốn màu đầu có biến thể phai ở dải 12..15.
                if (color < 4 && rand.NextDouble() < 0.45) color += 12;
                c.VBase = level * HarbourLayout.ContainerHeight;
                One(c, box, level, color, level == 0 && box.Open, rand);
            }
            c.VBase = 0f;
        }

        /// <summary>Góc đúc: chỉ vẽ ba mặt lộ ra ngoài.</summary>
        private static void Casting(Ctx c, Vector3 at, Vector3 outA, Vector3 outS, Vector3 outY)
        {
            const float h = 0.1f;
            foreach ((Vector3 n, Vector3 t, Vector3 up) in new[] { (outA, outS, outY), (outS, outA, outY), (outY, outA, outS) })
            {
                Vector3 o = at + n * h;
                Face(c, Rust, o - t * h - up * h, o - t * h + up * h, o + t * h + up * h, o + t * h - up * h, n);
            }
        }

        /// <summary>Số hiệu vô nghĩa: ô vuông trắng xếp khối, không phải chữ của hãng nào.</summary>
        private static void Code(Ctx c, Vector3 corner, Vector3 t, Vector3 n, Random rand)
        {
            for (int glyph = 0; glyph < 5; glyph++)
            {
                Vector3 g = corner + t * (glyph * 0.17f + (glyph > 2 ? 0.1f : 0f));
                int skip = rand.Next(6);
                for (int cell = 0; cell < 6; cell += 2)
                {
                    float x = cell == skip / 2 * 2 ? 0.05f : 0f, w = x > 0f ? 0.07f : 0.12f;
                    Vector3 l = g + t * x + Vector3.up * (cell * 0.04f), r = l + t * w;
                    Face(c, Plaster, l, l + Vector3.up * 0.055f, r + Vector3.up * 0.055f, r, n);
                }
            }
        }

        private static void One(Ctx c, HarbourLayout.Container box, int level, int color, bool open, Random rand)
        {
            float len = box.Length, w = HarbourLayout.ContainerWidth, h = HarbourLayout.ContainerHeight;
            float y0 = level * h, halfL = len * 0.5f, halfW = w * 0.5f;
            Vector3 mid = P(box.U, y0, box.V);
            Vector3 a = box.AlongV ? Vector3.forward : Vector3.right; // dọc thân
            Vector3 s = box.AlongV ? Vector3.right : Vector3.forward; // ngang thân
            Vector3 up = Vector3.up;

            void Post(float along, float across) =>
                Block(c, color, mid + a * along + s * across + up * (h * 0.5f), new Vector3(0.14f, h, 0.14f), Quaternion.identity);
            void Rail(float y, float across) =>
                Block(c, color, mid + s * across + up * y, box.AlongV ? new Vector3(0.1f, 0.14f, len) : new Vector3(len, 0.14f, 0.1f), Quaternion.identity);
            void End(float y, float along) =>
                Block(c, color, mid + a * along + up * y, box.AlongV ? new Vector3(w, 0.14f, 0.1f) : new Vector3(0.1f, 0.14f, w), Quaternion.identity);

            foreach (float sa in new[] { -1f, 1f })
            {
                foreach (float ss in new[] { -1f, 1f }) Post(sa * (halfL - 0.07f), ss * (halfW - 0.07f));
                Rail(0.07f, sa * (halfW - 0.05f));
                Rail(h - 0.07f, sa * (halfW - 0.05f));
                End(h - 0.07f, sa * (halfL - 0.05f));
                // Hai vách dài, sóng lõm vào trong.
                Vector3 n = s * sa;
                Corrugated(c, color, mid - a * (halfL - 0.14f) + n * (halfW - 0.01f), a, n, len - 0.28f, h, rand);
            }

            foreach (float sa in new[] { -1f, 1f })
                foreach (float ss in new[] { -1f, 1f })
                    foreach (float sy in new[] { -1f, 1f })
                        Casting(c, mid + a * (sa * (halfL - 0.085f)) + s * (ss * (halfW - 0.085f)) + up * (h * 0.5f + sy * (h * 0.5f - 0.1f)),
                            a * sa, s * ss, up * sy);
            // Số hiệu trên một vách dài, sát mép trên.
            {
                float ss = rand.Next(2) * 2 - 1;
                Vector3 t = a * (-ss);
                if (box.AlongV) t = -t; // chiều đọc từ trái sang phải nhìn từ ngoài
                Code(c, mid + s * (ss * (halfW + 0.006f)) + up * (h - 0.6f) + a * (ss * halfL * 0.5f) - t * 0.55f, t, s * ss, rand);
            }

            // Nóc.
            Vector3 top = mid + up * (h - 0.01f);
            Face(c, color, top - a * halfL - s * halfW, top - a * halfL + s * halfW, top + a * halfL + s * halfW, top + a * halfL - s * halfW, up);

            if (open)
            {
                float inner = halfW - HarbourLayout.ContainerWall;
                float roof = h - HarbourLayout.ContainerWall;
                foreach (float sa in new[] { -1f, 1f })
                {
                    Vector3 o = mid + s * (sa * inner);
                    Face(c, color, o - a * halfL, o - a * halfL + up * roof, o + a * halfL + up * roof, o + a * halfL, -s * sa);
                }
                Vector3 ceil = mid + up * roof;
                Face(c, color, ceil - a * halfL - s * inner, ceil - a * halfL + s * inner, ceil + a * halfL + s * inner, ceil + a * halfL - s * inner, -up);
                // Sàn gỗ ván.
                c.Mb.AddBox(c.Wood, mid + up * 0.055f, box.AlongV ? new Vector3(2f * inner, 0.02f, len) : new Vector3(len, 0.02f, 2f * inner),
                    Quaternion.identity, 4, 0.4f);
                c.Tris += 12;
                return;
            }

            // Đầu kín: sóng. Đầu cửa: hai cánh phẳng, khe giữa và bốn thanh khoá.
            Corrugated(c, color, mid - a * (halfL - 0.01f) - s * (halfW - 0.14f), s, -a, w - 0.28f, h - 0.14f, null);
            Vector3 door = mid + a * (halfL - 0.04f);
            Face(c, color, door - s * halfW, door - s * halfW + up * h, door + s * halfW + up * h, door + s * halfW, a);
            foreach (float at in new[] { -0.8f, -0.34f, 0.34f, 0.8f })
            {
                Bar(c, Grey, door + s * at + a * 0.035f, s, a, 0.045f, h - 0.2f);
                // Tay gạt và hai ngàm khoá.
                float side = at < 0f ? 1f : -1f;
                Vector3 hand = door + s * (at + side * 0.17f) + a * 0.05f + up * 1.15f;
                Face(c, Rust, hand - s * 0.18f, hand - s * 0.18f + up * 0.06f, hand + s * 0.18f + up * 0.06f, hand + s * 0.18f, a);
                foreach (float y in new[] { 0.14f, h - 0.24f })
                {
                    Vector3 cam = door + s * at + a * 0.045f + up * y;
                    Face(c, Rust, cam - s * 0.07f, cam - s * 0.07f + up * 0.1f, cam + s * 0.07f + up * 0.1f, cam + s * 0.07f, a);
                }
            }
            Bar(c, Dark, door + a * 0.02f, s, a, 0.035f, h - 0.1f);
            // Bản lề rỉ ở hai mép ngoài.
            foreach (float edge in new[] { -1f, 1f })
                foreach (float y in new[] { 0.35f, 1.0f, 1.65f, 2.25f })
                {
                    Vector3 hinge = door + s * (edge * (halfW - 0.2f)) + a * 0.025f + up * y;
                    Face(c, Rust, hinge - s * 0.09f, hinge - s * 0.09f + up * 0.11f, hinge + s * 0.09f + up * 0.11f, hinge + s * 0.09f, a);
                }
        }

        private static void Bar(Ctx c, int color, Vector3 foot, Vector3 s, Vector3 n, float width, float height)
        {
            Vector3 l = foot - s * (width * 0.5f) + Vector3.up * 0.1f, r = l + s * width;
            Face(c, color, l, l + Vector3.up * height, r + Vector3.up * height, r, n);
        }

        // ------------------------------------------------------------------ cần cẩu

        private static void Crane(Ctx c)
        {
            float u0 = HarbourLayout.LegU0, u1 = HarbourLayout.LegU1, lv = HarbourLayout.LegV;
            float deck = HarbourLayout.DeckY, du = HarbourLayout.DeckU, half = HarbourLayout.CabinHalf;

            foreach (float u in new[] { u0, u1 })
            {
                foreach (float v in new[] { -lv, lv })
                {
                    Box(c, Yellow, u, 8.3f, v, 0.6f, 16.6f, 0.6f);
                    Box(c, Dark, u, 0.48f, v, 0.75f, 0.44f, 1.6f);
                    foreach (float s in new[] { -0.5f, 0.5f }) Box(c, Rubber, u, 0.26f, v + s, 0.9f, 0.5f, 0.5f);
                    for (int i = 0; i < 4; i++) Box(c, i % 2 == 0 ? Dark : Yellow, u, 1f + i * 0.24f, v, 0.64f, 0.24f, 0.64f);
                }
                Box(c, Yellow, u, 16.1f, 0f, 0.5f, 1f, 34f);
                Box(c, Dark, u, 16.65f, 0f, 0.14f, 0.12f, 34f);
                // Giằng chữ X giữa hai chân cùng phía, trên đầu người.
                Beam(c, Yellow, P(u, 8f, -lv), P(u, 15.6f, -4f), 0.16f);
                Beam(c, Yellow, P(u, 8f, lv), P(u, 15.6f, 4f), 0.16f);
            }
            float um = (u0 + u1) * 0.5f, span = u1 - u0;
            foreach (float v in new[] { -lv, lv })
            {
                Box(c, Yellow, um, deck - 0.4f, v, span, 0.5f, 0.35f);
                Box(c, Yellow, um, 15.4f, v, span, 0.4f, 0.4f);
                Beam(c, Yellow, P(u0, 12.2f, v + Mathf.Sign(v) * 0.4f), P(u1, 15.2f, v + Mathf.Sign(v) * 0.4f), 0.14f);
            }
            // Đỉnh: hai khung chữ A, thanh giằng và đèn báo.
            foreach (float v in new[] { -lv, lv })
            {
                Vector3 tip = P(um, HarbourLayout.CraneTop - 0.15f, v);
                Beam(c, Yellow, P(u0, 16.6f, v), tip, 0.22f);
                Beam(c, Yellow, P(u1, 16.6f, v), tip, 0.22f);
                Box(c, Red, um, HarbourLayout.CraneTop - 0.1f, v, 0.25f, 0.25f, 0.25f);
            }
            Beam(c, Dark, P(um, 17.8f, -lv), P(um, 17.8f, lv), 0.08f);

            // Xe con, cáp và khung móc.
            const float tv = 7f;
            Box(c, Red, um, 16.95f, tv, span + 0.8f, 0.5f, 1.8f);
            Box(c, Dark, um, 17.35f, tv, 1.6f, 0.4f, 1.2f);
            foreach (float u in new[] { um - 1f, um + 1f })
                Beam(c, Dark, P(u, 16.7f, tv), P(u, 13.9f, tv), 0.06f);
            Box(c, Yellow, um, 13.75f, tv, 2.6f, 0.3f, 0.8f);

            // Sàn cầu, sàn cabin, thanh treo sàn lên dầm.
            Box(c, Dark, du, deck - 0.1f, 0f, HarbourLayout.DeckHalfU * 2f, 0.2f, HarbourLayout.DeckHalfV * 2f);
            float sideW = half - HarbourLayout.DeckHalfU;
            foreach (float s in new[] { -1f, 1f })
            {
                Box(c, Dark, du + s * (HarbourLayout.DeckHalfU + sideW * 0.5f), deck - 0.1f, 0f, sideW, 0.2f, half * 2f);
                Box(c, Yellow, um, deck - 0.35f, s * half, span, 0.25f, 0.18f);
                Beam(c, Yellow, P(du - 1f, deck + 2.6f, s * half), P(u0, 15.9f, s * half), 0.1f);
                Beam(c, Yellow, P(du + 1f, deck + 2.6f, s * half), P(u1, 15.9f, s * half), 0.1f);
            }
            // Cabin: lưng tôn phía +u, mái, hai cột trước; bàn điều khiển.
            float back = du + half - 0.08f;
            Corrugated(c, Yellow, P(back - 0.08f, deck, -half), Vector3.forward, Vector3.right, half * 2f, 2.4f, null);
            Corrugated(c, Yellow, P(back + 0.08f, deck, -half), Vector3.forward, Vector3.left, half * 2f, 2.4f, null);
            Box(c, Yellow, du, deck + 2.5f, 0f, half * 2f + 0.4f, 0.2f, half * 2f + 0.4f);
            foreach (float s in new[] { -1f, 1f }) Box(c, Yellow, du - half + 0.08f, deck + 1.2f, s * (half - 0.08f), 0.16f, 2.4f, 0.16f);
            Box(c, Dark, back - 0.3f, deck + 0.45f, 1.4f, 0.4f, 0.9f, 1.2f);

            // Lan can khớp đúng các thanh va chạm trong bảng.
            var boxes = HarbourLayout.Boxes;
            for (int i = 0; i < boxes.Count; i++)
            {
                BoxPlacement b = boxes[i];
                if (b.part != "prop" || Mathf.Abs(b.y - deck - HarbourLayout.RailY) > 0.01f) continue;
                Box(c, Yellow, b.x, b.y, b.z, b.w, b.h, b.d);
                bool alongV = b.d > b.w;
                float length = alongV ? b.d : b.w;
                int posts = Mathf.Max(1, Mathf.CeilToInt(length / 2f));
                for (int k = 0; k <= posts; k++)
                {
                    float t = (k / (float)posts - 0.5f) * (length - 0.08f);
                    Box(c, Yellow, b.x + (alongV ? 0f : t), deck + 0.5f, b.z + (alongV ? t : 0f), 0.06f, 1f, 0.06f);
                }
                Box(c, Yellow, b.x, deck + 0.55f, b.z, alongV ? 0.04f : b.w, 0.04f, alongV ? b.d : 0.04f);
            }

            // Hai thang: mặt bậc, dầm thang, tay vịn.
            foreach (int side in new[] { -1, 1 })
            {
                Vector3 first = HarbourLayout.StairStep(side, 0), last = HarbourLayout.StairStep(side, HarbourLayout.StairSteps - 1);
                for (int i = 0; i < HarbourLayout.StairSteps; i++)
                {
                    Vector3 s = HarbourLayout.StairStep(side, i);
                    Box(c, Dark, s.x, s.y - 0.03f, s.z, HarbourLayout.StairRun + 0.02f, 0.06f, HarbourLayout.StairWidth);
                }
                foreach (float edge in new[] { -0.62f, 0.62f })
                {
                    float v = first.z + edge;
                    Beam(c, Yellow, P(first.x, first.y - 0.17f, v), P(last.x, last.y - 0.17f, v), 0.12f);
                    Beam(c, Yellow, P(first.x, first.y + 1f, v), P(last.x, last.y + 1f, v), 0.07f);
                    for (int i = 0; i < HarbourLayout.StairSteps; i += 6)
                    {
                        Vector3 s = HarbourLayout.StairStep(side, i);
                        Box(c, Yellow, s.x, s.y + 0.5f, v, 0.06f, 1f, 0.06f);
                    }
                }
                // Cột chống giữa thang.
                Vector3 m = HarbourLayout.StairStep(side, 14);
                foreach (float edge in new[] { -0.62f, 0.62f }) Box(c, Yellow, m.x, (m.y - 0.3f) * 0.5f, m.z + edge, 0.16f, m.y - 0.3f, 0.16f);
            }
        }

        // ------------------------------------------------------------------ nhà kho, văn phòng

        /// <summary>Mọi mảnh tường của một công trình trong bảng, vẽ tôn sóng (hoặc phẳng) cả hai mặt.</summary>
        private static void Walls(Ctx c, Rect r, string mat, int color, bool corrugated)
        {
            foreach (BoxPlacement b in HarbourLayout.Boxes)
            {
                if (b.mat != mat || b.part != "wall" || !r.Contains(new Vector2(b.x, b.z))) continue;
                Box(c, color, b.x, b.y, b.z, b.w - (corrugated && b.w < b.d ? 0.14f : 0f), b.h, b.d - (corrugated && b.d <= b.w ? 0.14f : 0f));
                if (!corrugated) continue;
                bool alongV = b.d > b.w;
                float len = alongV ? b.d : b.w;
                foreach (float s in new[] { -1f, 1f })
                {
                    Vector3 n = (alongV ? Vector3.right : Vector3.forward) * s;
                    Vector3 t = alongV ? Vector3.forward : Vector3.right;
                    Vector3 o = P(b.x, b.y - b.h * 0.5f, b.z) - t * (len * 0.5f) + n * (HarbourLayout.HouseWall * 0.5f);
                    Corrugated(c, color, o, t, n, len, b.h, null);
                }
            }
        }

        private static void Warehouse(Ctx c)
        {
            Rect r = HarbourLayout.Warehouse;
            float h = HarbourLayout.WarehouseHeight, cu = r.center.x;
            c.VScale = HarbourLayout.ContainerHeight / h;
            Walls(c, r, "metal", Sheet, true);
            c.VScale = 1f;
            // Mái hai dốc, nóc chạy dọc v.
            float over = 0.25f, eave = h, ridge = h + 0.5f;
            float vS = r.yMin - over, vN = r.yMax + over;
            foreach (float s in new[] { -1f, 1f })
            {
                float ue = cu + s * (r.width * 0.5f + over);
                Vector3 e0 = P(ue, eave, vS), e1 = P(ue, eave, vN), m0 = P(cu, ridge, vS), m1 = P(cu, ridge, vN);
                Vector3 n = Vector3.Cross(e1 - e0, m0 - e0).normalized;
                if (n.y < 0f) n = -n;
                Face(c, Rust, e0, m0, m1, e1, n);
                Face(c, Rust, e0 - Vector3.up * 0.04f, m0 - Vector3.up * 0.04f, m1 - Vector3.up * 0.04f, e1 - Vector3.up * 0.04f, -n);
                Box(c, Dark, ue, eave, r.center.y, 0.08f, 0.14f, vN - vS);
            }
            foreach (float v in new[] { r.yMin, r.yMax })
            {
                Vector3 n = v < r.center.y ? Vector3.back : Vector3.forward;
                // Nóc để một đoạn nhỏ: quad suy biến thành tam giác bị bỏ qua.
                Vector3 l = P(r.xMin, h, v), ml = P(cu - 0.05f, ridge, v), mr = P(cu + 0.05f, ridge, v), rr = P(r.xMax, h, v);
                foreach (Vector3 face in new[] { n, -n })
                    Quad(c, c.Paint, l, ml, mr, rr, face, Uv(Sheet, 0f, 0f), Uv(Sheet, 2f, 0.5f), Uv(Sheet, 2f, 0.5f), Uv(Sheet, 0f, 0f));
            }
            // Khung cửa lớn, ray cửa lùa và kèo thép trong nhà.
            float dw = HarbourLayout.WarehouseDoorWidth * 0.5f, dh = HarbourLayout.WarehouseDoorHeight;
            foreach (float s in new[] { -1f, 1f })
            {
                Box(c, Yellow, r.xMax - 0.12f, dh * 0.5f, HarbourLayout.WarehouseEastDoorV + s * (dw + 0.06f), 0.34f, dh, 0.14f);
                Box(c, Yellow, HarbourLayout.WarehouseSouthDoorU + s * (dw + 0.06f), dh * 0.5f, r.yMin + 0.12f, 0.14f, dh, 0.34f);
            }
            Box(c, Dark, r.xMax + 0.06f, dh + 0.1f, HarbourLayout.WarehouseEastDoorV, 0.1f, 0.14f, dw * 4f);
            Box(c, Dark, HarbourLayout.WarehouseSouthDoorU, dh + 0.1f, r.yMin - 0.06f, dw * 4f, 0.14f, 0.1f);
            for (float v = r.yMin + 2.6f; v < r.yMax - 1f; v += 2.6f)
                Box(c, Dark, cu, h - 0.12f, v, r.width - 0.4f, 0.14f, 0.1f);

            // Kệ hàng dọc tường tây và bàn thợ dọc tường bắc (sâu ≤ 0,5 m nên không cần khối).
            float west = r.xMin + HarbourLayout.HouseWall + 0.24f, north = r.yMax - HarbourLayout.HouseWall - 0.24f;
            for (int bay = 0; bay < 3; bay++) Shelf(c, west, r.yMin + 2.2f + bay * 3.4f, true, bay);
            Wood(c, cu + 1.5f, 0.86f, north, 3.4f, 0.08f, 0.46f);
            foreach (float s in new[] { -1.6f, 0f, 1.6f }) Box(c, Dark, cu + 1.5f + s, 0.41f, north, 0.07f, 0.82f, 0.4f);
            Box(c, Red, cu + 0.6f, 1.04f, north, 0.5f, 0.28f, 0.3f);
            Box(c, Dark, cu + 2.3f, 0.98f, north, 0.35f, 0.16f, 0.25f);
            Box(c, Dark, cu + 1.5f, 1.8f, north + 0.2f, 2.6f, 0.9f, 0.05f); // bảng treo dụng cụ
            for (int i = 0; i < 6; i++)
                Box(c, Grey, cu + 0.5f + i * 0.4f, 1.8f + (i % 2) * 0.1f, north + 0.15f, 0.07f, 0.4f + (i % 3) * 0.1f, 0.03f);
            // Đèn hỏng và dây trễ dưới kèo.
            Lamp(c, cu - 2f, h - 0.2f, r.yMin + 2.6f, 0.5f, 0f);
            Lamp(c, cu + 2f, h - 0.2f, r.yMin + 5.2f, 1f, 35f);
            Lamp(c, cu - 2f, h - 0.2f, r.yMin + 7.8f, 0.5f, 0f);
            Cable(c, P(r.xMin + 0.4f, h - 0.2f, r.yMin + 5.2f), P(cu + 2f, h - 0.25f, r.yMin + 5.2f), 0.45f);
            Cable(c, P(cu - 2f, h - 0.25f, r.yMin + 7.8f), P(r.xMax - 0.4f, h - 0.3f, r.yMax - 0.5f), 0.7f);
        }

        /// <summary>Kệ thép ba tầng dài 2,4 m, vài thùng và can trên kệ.</summary>
        private static void Shelf(Ctx c, float u, float v, bool alongV, int seed)
        {
            foreach (float s in new[] { -1.17f, 1.17f })
                foreach (float d in new[] { -0.2f, 0.2f })
                    Box(c, Dark, u + (alongV ? d : s), 1.05f, v + (alongV ? s : d), 0.05f, 2.1f, 0.05f);
            for (int level = 0; level < 3; level++)
            {
                float y = 0.35f + level * 0.75f;
                Box(c, Blue, u, y, v, alongV ? 0.46f : 2.4f, 0.04f, alongV ? 2.4f : 0.46f);
                for (int k = 0; k < 3; k++)
                {
                    int pick = (seed * 5 + level * 3 + k) % 5;
                    if (pick == 0) continue;
                    float s = -0.75f + k * 0.75f, hh = 0.2f + pick * 0.06f;
                    float bu = u + (alongV ? 0f : s), bv = v + (alongV ? s : 0f);
                    if (pick % 2 == 0) Wood(c, bu, y + 0.02f + hh * 0.5f, bv, 0.38f, hh, 0.5f);
                    else Box(c, pick == 1 ? Green : Ochre, bu, y + 0.02f + hh * 0.5f, bv, 0.3f, hh, 0.36f);
                }
            }
        }

        /// <summary>Máng đèn vỡ treo bằng hai dây; nghiêng khi đứt một bên.</summary>
        private static void Lamp(Ctx c, float u, float top, float v, float drop, float tilt)
        {
            Vector3 mid = P(u, top - drop, v);
            Quaternion q = Quaternion.Euler(0f, 0f, tilt);
            Block(c, Grey, mid, new Vector3(1.2f, 0.07f, 0.22f), q);
            Block(c, Dark, mid - q * new Vector3(0.2f, 0.06f, 0f), new Vector3(0.6f, 0.05f, 0.08f), q);
            Vector3 end = mid + q * new Vector3(0.5f, 0.03f, 0f);
            Beam(c, Dark, end, new Vector3(end.x, top, end.z), 0.02f);
            if (tilt == 0f) Beam(c, Dark, mid - new Vector3(0.5f, -0.03f, 0f), P(u, top, v) - new Vector3(0.5f, 0f, 0f), 0.02f);
        }

        private static void Cable(Ctx c, Vector3 from, Vector3 to, float sag)
        {
            Vector3 last = from;
            for (int i = 1; i <= 6; i++)
            {
                float t = i / 6f;
                Vector3 next = Vector3.Lerp(from, to, t) + Vector3.down * (sag * 4f * t * (1f - t));
                Beam(c, Rubber, last, next, 0.035f);
                last = next;
            }
        }

        private static void Office(Ctx c)
        {
            Rect r = HarbourLayout.Office;
            float h = HarbourLayout.OfficeHeight;
            Walls(c, r, "plaster", Plaster, false);
            Box(c, Grey, r.center.x, h + 0.15f, r.center.y, r.width + 0.4f, 0.3f, r.height + 0.4f);
            Box(c, Blue, r.center.x, h - 0.2f, r.yMin - 0.03f, r.width, 0.22f, 0.06f);
            Box(c, Blue, r.xMin - 0.03f, h - 0.2f, r.center.y, 0.06f, 0.22f, r.height);

            // Cửa sổ: ô tối + kính + khung, hai mặt tường.
            void Window(float u, float v, bool alongV, float outward)
            {
                foreach (float s in new[] { outward, -outward })
                {
                    float off = s * (HarbourLayout.HouseWall * 0.5f + 0.015f);
                    float wu = u + (alongV ? off : 0f), wv = v + (alongV ? 0f : off);
                    float w = alongV ? 0.02f : 1.2f, d = alongV ? 1.2f : 0.02f;
                    Box(c, Dark, wu, 1.65f, wv, w, 1f, d);
                    c.Mb.AddBox(c.Glass, P(wu + (alongV ? s * 0.015f : 0f), 1.65f, wv + (alongV ? 0f : s * 0.015f)), new Vector3(w, 0.96f, d), Quaternion.identity, 0, 0.2f);
                    c.Tris += 12;
                    Box(c, Grey, wu, 1.12f, wv, alongV ? 0.14f : 1.36f, 0.08f, alongV ? 1.36f : 0.14f);
                    Box(c, Grey, wu, 2.18f, wv, alongV ? 0.08f : 1.36f, 0.06f, alongV ? 1.36f : 0.08f);
                    Box(c, Grey, wu, 1.65f, wv, alongV ? 0.08f : 0.06f, 1f, alongV ? 0.06f : 0.08f);
                }
            }
            float e = HarbourLayout.HouseWall * 0.5f;
            Window(r.xMin + 1.7f, r.yMin + e, false, -1f);
            Window(r.xMin + e, r.yMax - 1.3f, true, -1f);
            Window(r.xMax - e, r.center.y, true, 1f);
            Window(r.center.x, r.yMax - e, false, 1f);

            Wood(c, r.xMax - 1.2f, 0.76f, r.yMax - 1.6f, 0.9f, 0.08f, 1.8f);
            foreach (float s in new[] { -0.8f, 0.8f }) Box(c, Dark, r.xMax - 1.2f, 0.36f, r.yMax - 1.6f + s, 0.8f, 0.72f, 0.08f);
            // Kệ hồ sơ, bảng bản đồ, ghế đổ, đèn đứt dây.
            Shelf(c, r.center.x - 0.6f, r.yMax - HarbourLayout.HouseWall - 0.24f, false, 4);
            Box(c, Dark, r.xMax - HarbourLayout.HouseWall - 0.03f, 1.7f, r.yMin + 1.7f, 0.04f, 1.1f, 1.7f);
            Box(c, Plaster, r.xMax - HarbourLayout.HouseWall - 0.06f, 1.7f, r.yMin + 1.7f, 0.02f, 0.95f, 1.55f);
            Block(c, Rust, P(r.xMax - 2.4f, 0.25f, r.yMax - 1.9f), new Vector3(0.45f, 0.06f, 0.45f), Quaternion.Euler(0f, 20f, 100f));
            Block(c, Rust, P(r.xMax - 2.15f, 0.08f, r.yMax - 1.9f), new Vector3(0.5f, 0.05f, 0.45f), Quaternion.Euler(0f, 20f, 8f));
            Lamp(c, r.center.x, h - 0.02f, r.center.y - 0.5f, 0.35f, 28f);
            Cable(c, P(r.center.x, h - 0.05f, r.center.y - 0.5f), P(r.xMax - 0.4f, h - 0.1f, r.yMax - 0.5f), 0.4f);
            // Đầu ống và thùng điều hoà trên mái.
            Box(c, Grey, r.center.x + 1.5f, h + 0.55f, r.center.y + 1f, 1.1f, 0.5f, 0.8f);
        }

        // ------------------------------------------------------------------ đồ vật

        private static void Props(Ctx c)
        {
            foreach (Vector2 b in HarbourLayout.Bollards)
            {
                c.Mb.AddCylinder(c.Concrete, P(b.x, 0f, b.y), 0.17f, 0.14f, 0.45f, 10, 2, 0.2f, false, false);
                c.Mb.AddCylinder(c.Concrete, P(b.x, 0.45f, b.y), 0.23f, 0.2f, 0.15f, 10, 2, 0.2f, true, false);
                c.Tris += 50;
            }
            foreach (Vector2 r in HarbourLayout.Ropes)
                for (int i = 0; i < 3; i++)
                {
                    float radius = 0.4f - i * 0.05f;
                    for (int k = 0; k < 10; k++)
                    {
                        Vector3 At(int n) => P(r.x, 0.05f + i * 0.09f, r.y) + Quaternion.Euler(0f, n * 36f + i * 13f, 0f) * new Vector3(radius, 0f, 0f);
                        Beam(c, Ochre, At(k), At(k + 1), 0.09f);
                    }
                }

            // Lốp chống va treo ngoài hai mép cầu tàu (dưới mặt cầu, không va chạm).
            for (float v = 21f; v <= 49f; v += 4f)
                foreach (float u in new[] { 5.86f, 14.14f })
                    Tyre(c, P(u, -0.55f, v));

            foreach (Vector3 p in HarbourLayout.Pallets)
            {
                for (int i = 0; i < (int)p.z; i++)
                {
                    float jitter = ((i * 37) % 5 - 2) * 0.012f;
                    Wood(c, p.x + jitter, i * 0.3f + 0.26f, p.y - jitter, 1.18f, 0.08f, HarbourLayout.PalletDepth - 0.03f);
                    foreach (float s in new[] { -0.52f, 0f, 0.52f }) Wood(c, p.x + jitter, i * 0.3f + 0.11f, p.y + s * HarbourLayout.PalletDepth * 0.9f, 1.18f, 0.22f, 0.12f);
                }
            }

            foreach (Vector2 k in HarbourLayout.Crates)
            {
                Vector3 size = HarbourLayout.CrateSize;
                // Hai tầng thùng hàng, đai thép.
                for (int i = 0; i < 2; i++)
                {
                    float h = size.y * 0.5f;
                    foreach (float s in new[] { -0.25f, 0.25f })
                    {
                        float v = k.y + s * size.z, y = i * h + h * 0.5f;
                        Wood(c, k.x + (i == 1 ? s * 0.08f : 0f), y, v, size.x - 0.04f - i * 0.06f, h - 0.02f, size.z * 0.5f - 0.04f);
                        foreach (float z in new[] { -0.3f, 0.3f })
                            Box(c, Dark, k.x + (i == 1 ? s * 0.08f : 0f), y, v + z, size.x - 0.01f - i * 0.06f, h, 0.06f);
                    }
                }
            }

            float fu = HarbourLayout.Forklift.x, fv = HarbourLayout.Forklift.y;
            Box(c, Yellow, fu, 0.75f, fv - 0.1f, 1.25f, 0.8f, 1.7f);
            Box(c, Dark, fu, 1.0f, fv - 0.95f, 1.3f, 0.9f, 0.3f);
            foreach (float s in new[] { -0.55f, 0.55f })
            {
                foreach (float z in new[] { -0.7f, 0.6f }) Tyre(c, P(fu + s * 1.05f, 0.34f, fv + z), 0.34f);
                foreach (float z in new[] { -0.9f, 0.2f }) Box(c, Dark, fu + s, 1.6f, fv + z, 0.08f, 0.95f, 0.08f);
                Box(c, Dark, fu + s * 0.8f, 1.3f, fv + 1.2f, 0.1f, 2.6f, 0.14f);
                Box(c, Dark, fu + s * 0.5f, 0.1f, fv + 1.65f, 0.12f, 0.06f, 0.9f);
            }
            Box(c, Dark, fu, 2.12f, fv - 0.35f, 1.2f, 0.08f, 1.2f);
            Box(c, Rubber, fu, 1.35f, fv - 0.55f, 0.5f, 0.4f, 0.4f);
            Box(c, Dark, fu, 2.4f, fv + 1.2f, 1.1f, 0.1f, 0.12f);
        }

        /// <summary>Lốp đứng, trục theo u: tám đoạn cao su.</summary>
        private static void Tyre(Ctx c, Vector3 center, float radius = 0.45f)
        {
            float side = 2f * radius * Mathf.Tan(Mathf.PI / 8f);
            for (int i = 0; i < 8; i++)
            {
                Quaternion q = Quaternion.Euler(i * 45f, 0f, 0f);
                Block(c, Rubber, center + q * new Vector3(0f, radius * 0.78f, 0f), new Vector3(0.26f, radius * 0.44f, side), q);
            }
        }

        // ------------------------------------------------------------------ vân sơn

        /// <summary>
        /// Dải màu sơn bạc: loang nắng, rỉ dọc mép trên, mép dưới, vệt chảy mép mềm. Sinh bằng mã, cố định theo seed.
        /// Hàng y = 0 là chân vách; thân container cao <see cref="HarbourLayout.ContainerHeight"/> / <see cref="TileV"/> dải.
        /// </summary>
        private static Texture2D Atlas()
        {
            const int cell = 64, height = 512, width = cell * Stripes;
            int topRow = (int)(height * HarbourLayout.ContainerHeight / TileV);
            var px = new Color32[width * height];
            var rand = new Random(1942);
            var rust = new Color(0.36f, 0.2f, 0.11f);
            var drip = new float[cell * height];
            for (int s = 0; s < Stripes; s++)
            {
                ColorUtility.TryParseHtmlString(Paints[s], out Color paint);
                bool rusty = s != Rubber && s != Plaster;
                Array.Clear(drip, 0, drip.Length);
                // Vệt chảy: tiết diện Gauss, loang rộng và nhạt dần xuống, đầu vệt mềm.
                for (int k = 0; rusty && k < 12; k++)
                {
                    float x0 = 3f + (float)rand.NextDouble() * (cell - 20);
                    int y0 = k < 7 ? topRow - rand.Next(16) : rand.Next(40, topRow);
                    int len = rand.Next(60, 240);
                    float wide = 0.8f + (float)rand.NextDouble() * 1.8f, strength = 0.35f + (float)rand.NextDouble() * 0.45f;
                    for (int i = -8; i < len; i++)
                    {
                        int y = y0 - i;
                        if (y < 0 || y >= height) continue;
                        float t = Mathf.Clamp01(i / (float)len);
                        float fade = i < 0 ? 1f + i / 8f : (1f - t) * (1f - t);
                        float sigma = wide * (1f + t * 0.8f);
                        float mid = x0 + (Mathf.PerlinNoise(k * 1.7f + s, y / 24f) - 0.5f) * 2.5f;
                        for (int x = Mathf.Max(0, (int)(mid - 3f * sigma)); x < Mathf.Min(cell, mid + 3f * sigma + 1f); x++)
                        {
                            float d = (x - mid) / sigma;
                            drip[y * cell + x] = Mathf.Max(drip[y * cell + x], strength * fade * Mathf.Exp(-d * d));
                        }
                    }
                }
                for (int y = 0; y < height; y++)
                    for (int x = 0; x < cell; x++)
                    {
                        float bleach = Mathf.PerlinNoise(s * 7.3f + x / 30f, y / 110f) - 0.5f;
                        float grain = Mathf.PerlinNoise(x / 3f + s * 13f, y / 5f) - 0.5f;
                        Color col = paint * (1f + grain * 0.1f);
                        col = Color.Lerp(col, new Color(0.72f, 0.7f, 0.65f), Mathf.Clamp01(bleach * 0.9f + (y > topRow * 0.6f ? 0.05f : 0f)));
                        if (bleach < 0f) col *= 1f + bleach * 0.25f;
                        if (rusty)
                        {
                            // Rỉ bám mép dưới và mép trên, loang theo nhiễu.
                            float n = Mathf.PerlinNoise(x / 7f + s * 5f, y / 16f);
                            float edge = Mathf.Max(1f - y / 55f, 1f - Mathf.Abs(topRow - y) / 22f);
                            float crust = Mathf.Clamp01(edge * 1.6f * Mathf.SmoothStep(0f, 1f, (n - 0.28f) * 2.6f));
                            col = Color.Lerp(col, rust, Mathf.Max(crust * 0.85f, drip[y * cell + x]));
                        }
                        if (x > cell * 0.78f) col *= 0.72f; // cột bóng cho sườn sóng
                        col.a = 1f;
                        px[y * width + s * cell + x] = col;
                    }
            }
            var tex = new Texture2D(width, height, TextureFormat.RGBA32, true, false) { name = "Harbour_Paint", wrapMode = TextureWrapMode.Repeat };
            tex.SetPixels32(px);
            tex.Apply(true, true);
            return tex;
        }
    }
}
