using System;
using System.Collections.Generic;
using TenTides.Map.Airfield;
using UnityEngine;

namespace TenTides.Map.School
{
    /// <summary>
    /// Mặt bằng trường học chữ L (toạ độ content, gốc giữa nền, sân y = 0): dãy bắc z ∈ [8.4; 17.6], dãy tây
    /// x ∈ [-19.6; -10.4], sân ở góc đông nam, cờ ở gốc toạ độ.
    /// </summary>
    public static class SchoolPlan
    {
        public const float HalfX = 20f, HalfZ = 18f;
        public const float Floor0 = 0.08f;
        public const float FloorHeight = 3.3f;
        public const float Floor1 = Floor0 + FloorHeight;
        public const float SlabThick = 0.2f;
        public const float Ceiling = 6.4f;
        public const float Wall = 0.25f;
        public const float OpeningTop = 2.4f;
        public const float SillHeight = 0.9f;
        public const float DoorWidth = 2f;
        public const int Steps = 10; // bậc thứ 11 là sàn tầng hai
        public const float Rise = FloorHeight / (Steps + 1);
        public const float Tread = 0.32f;

        public const string WallTint = "#dcc37a";
        public const string DeskTint = "#8a6a45";
        public const string RailTint = "#4a6b38";

        /// <summary>Chỗ trổ trên một mảng tường: tâm theo trục tường, rộng, cửa đi hay cửa sổ.</summary>
        public readonly struct Opening
        {
            public readonly bool AlongX;
            public readonly float At, Center, Width, Floor;
            public readonly bool Door;
            public readonly int Out; // phía ngoài phòng theo trục còn lại (±1)

            public Opening(bool alongX, float at, float center, float width, float floor, bool door, int outward)
            {
                AlongX = alongX; At = at; Center = center; Width = width; Floor = floor; Door = door; Out = outward;
            }
        }

        public enum PropKind { Desk, DeskTipped, Shelf, Planter, FlagBase, FlagPole }

        public readonly struct Prop
        {
            public readonly PropKind Kind;
            public readonly BoxPlacement Box;
            public Prop(PropKind kind, BoxPlacement box) { Kind = kind; Box = box; }
        }

        private sealed class Data
        {
            public readonly List<BoxPlacement> Boxes = new List<BoxPlacement>();
            public readonly List<Opening> Openings = new List<Opening>();
            public readonly List<Prop> Props = new List<Prop>();
        }

        private static readonly Data D = Create();

        public static IReadOnlyList<BoxPlacement> Boxes => D.Boxes;
        public static IReadOnlyList<Opening> Openings => D.Openings;
        public static IReadOnlyList<Prop> Props => D.Props;

        private static BoxPlacement Add(Data d, float x0, float x1, float y0, float y1, float z0, float z1,
            string mat, string tint, string part)
        {
            BoxPlacement b = AirfieldMeshBuilder.Box((x0 + x1) * 0.5f, (y0 + y1) * 0.5f, (z0 + z1) * 0.5f,
                x1 - x0, y1 - y0, z1 - z0, mat, tint, part: part);
            d.Boxes.Add(b);
            return b;
        }

        private static void AddProp(Data d, PropKind kind, float x, float y, float z, float w, float h, float dz, string mat, string tint)
        {
            BoxPlacement b = Add(d, x - w / 2, x + w / 2, y, y + h, z - dz / 2, z + dz / 2, mat, tint, "prop");
            d.Props.Add(new Prop(kind, b));
        }

        /// <summary>
        /// Mảng tường từ a tới b trên đường <paramref name="at"/>: dải liền phía trên lỗ trổ, các trụ giữa lỗ và bậu
        /// dưới cửa sổ. Mỗi lỗ là (tâm, rộng, cửa đi).
        /// </summary>
        private static void Run(Data d, bool alongX, float at, float a, float b, float floor, float top, int outward,
            params (float c, float w, bool door)[] holes)
        {
            void Seg(float u0, float u1, float y0, float y1)
            {
                if (u1 - u0 < 0.01f) return;
                float v0 = at - Wall / 2, v1 = at + Wall / 2;
                if (alongX) Add(d, u0, u1, y0, y1, v0, v1, "brick", WallTint, "wall");
                else Add(d, v0, v1, y0, y1, u0, u1, "brick", WallTint, "wall");
            }

            if (holes.Length == 0) { Seg(a, b, floor, top); return; }
            float u = a;
            foreach (var h in holes)
            {
                Seg(u, h.c - h.w / 2, floor, floor + OpeningTop);
                if (!h.door) Seg(h.c - h.w / 2, h.c + h.w / 2, floor, floor + SillHeight);
                d.Openings.Add(new Opening(alongX, at, h.c, h.w, floor, h.door, outward));
                u = h.c + h.w / 2;
            }
            Seg(u, b, floor, floor + OpeningTop);
            Seg(a, b, floor + OpeningTop, top);
        }

        private static (float, float, bool) Door(float c, float w = DoorWidth) => (c, w, true);
        private static (float, float, bool) Win(float c, float w = 1.8f) => (c, w, false);

        private static Data Create()
        {
            var d = new Data();
            const float nFront = 11.675f, nBack = 17.475f, wFront = -13.675f, wBack = -19.475f, half = Wall / 2;

            // Bàn ghế đứng trước tường: AirfieldStructure gán tam giác cho khối đầu tiên chứa nó.
            Furniture(d);

            for (int level = 0; level < 2; level++)
            {
                float f = level == 0 ? Floor0 : Floor1;
                float top = level == 0 ? Floor1 - SlabThick : Ceiling;
                bool up = level == 1;

                // Dãy bắc: tường hành lang (lớp A, B, C). Tầng hai mỗi lớp chỉ một cửa sổ sau cho đỡ khối.
                Run(d, true, nFront, wFront + half, -4.2f, f, top, -1, Door(-11.8f), Win(-7.4f, 2.4f));
                if (up) Run(d, true, nFront, -4.2f, -1.2f, f, top, -1, Door(-2.7f));
                Run(d, true, nFront, -1.2f, 7.1f, f, top, -1, Door(0.4f), Win(4.2f, 2.4f));
                Run(d, true, nFront, 7.1f, 15.4f, f, top, -1, Door(8.7f), Win(12.5f, 2.4f));

                // Dãy bắc: tường sau.
                Run(d, true, nBack, -19.6f, wFront, f, top, 1, Win(-16.6f));
                Run(d, true, nBack, wFront, -4.2f, f, top, 1, up ? new[] { Win(-9f, 2.4f) } : new[] { Win(-11.2f), Win(-6.6f) });
                Run(d, true, nBack, -4.2f, -1.2f, f, top, 1, up ? Win(-2.7f, 1.6f) : Door(-2.7f, 2.6f)); // lối sau
                Run(d, true, nBack, -1.2f, 7.1f, f, top, 1, up ? new[] { Win(3f, 2.4f) } : new[] { Win(1.2f), Win(4.8f) });
                Run(d, true, nBack, 7.1f, 15.4f, f, top, 1, up ? new[] { Win(11.2f, 2.4f) } : new[] { Win(9.4f), Win(13.1f) });
                Run(d, true, nBack, 15.4f, 19.4f, f, top, 1);

                // Vách ngăn dãy bắc.
                foreach (float x in new[] { wFront, -4.2f, -1.2f, 7.1f, 15.4f })
                    Run(d, false, x, nFront + half, nBack - half, f, top, 0);
                // Hai đầu hồi cạnh giếng thang không có sàn che mép: tường trệt phải lên tới sàn trên (thấp 5 mm để khỏi trùng mặt).
                float endTop = up ? top : Floor1 - 0.005f;
                Run(d, false, 19.275f, nFront - half, nBack - half, f, endTop, 1); // đầu hồi đông

                // Dãy tây: tường hành lang (lớp D, thư viện).
                Run(d, false, wFront, -13.2f, -2.6f, f, top, 1, Door(-11.6f), Win(-6.6f, 2.4f));
                if (up) Run(d, false, wFront, -2.6f, 1f, f, top, 1, Door(-0.8f));
                Run(d, false, wFront, 1f, nFront - half, f, top, 1, Door(2.8f), Win(7f, 2.4f));

                // Dãy tây: tường sau và đầu hồi nam.
                Run(d, false, wBack, -17.6f, -13.2f, f, top, -1);
                Run(d, false, wBack, -13.2f, -2.6f, f, top, -1, up ? new[] { Win(-7.9f, 2.4f) } : new[] { Win(-10.4f), Win(-5.4f) });
                Run(d, false, wBack, -2.6f, 1f, f, top, -1, up ? Win(-0.8f, 1.6f) : Door(-0.8f, 2.6f)); // lối tây
                Run(d, false, wBack, 1f, nBack - half, f, top, -1, Win(5f), Win(13f));
                Run(d, true, -17.475f, wBack + half, wFront + half, f, endTop, -1);

                foreach (float z in new[] { -13.2f, -2.6f, 1f })
                    Run(d, true, z, wBack + half, wFront - half, f, top, 0);
            }

            // Cột hành lang suốt hai tầng.
            foreach (float x in new[] { -10.55f, -5.4f, 0.2f, 5.2f, 10.3f, 15.4f, 19.25f })
                Add(d, x - 0.15f, x + 0.15f, Floor0, Ceiling, 8.4f, 8.7f, "concrete", "#c9c2ae", "wall");
            foreach (float z in new[] { -17.45f, -13.2f, -8f, -2.8f, 2.6f })
                Add(d, -10.7f, -10.4f, Floor0, Ceiling, z - 0.15f, z + 0.15f, "concrete", "#c9c2ae", "wall");

            // Lan can: tầng hai liền, tầng trệt chừa nhịp làm lối ra sân.
            void RailX(float x0, float x1, float f, float z)
            {
                Add(d, x0, x1, f + 0.95f, f + 1.07f, z - 0.05f, z + 0.05f, "metal", RailTint, "wall");
            }
            void RailZ(float z0, float z1, float f, float x)
            {
                Add(d, x - 0.05f, x + 0.05f, f + 0.95f, f + 1.07f, z0, z1, "metal", RailTint, "wall");
            }
            RailX(-10.4f, 0.2f, Floor1, 8.5f);
            RailX(0.2f, 10.3f, Floor1, 8.5f);
            RailX(10.3f, 19.4f, Floor1, 8.5f);
            RailZ(-17.6f, -8f, Floor1, -10.5f);
            RailZ(-8f, 2.6f, Floor1, -10.5f);
            RailZ(2.6f, 8.4f, Floor1, -10.5f);
            RailZ(8.6f, 11.55f, Floor1, 19.35f); // đầu hở hành lang đông
            RailX(-13.6f, -10.6f, Floor1, -17.5f); // đầu hở hành lang nam
            RailX(-10.4f, -5.4f, Floor0, 8.5f);
            RailX(5.2f, 10.3f, Floor0, 8.5f);
            RailZ(-13.2f, -8f, Floor0, -10.5f);
            RailZ(2.6f, 8.4f, Floor0, -10.5f);
            // Quanh giếng thang.
            RailZ(11.8f, 15f, Floor1, 17.25f);
            RailX(17.25f, 19.15f, Floor1, 11.62f);
            RailX(-17f, -13.8f, Floor1, -15.55f);
            RailZ(-17.35f, -15.55f, Floor1, -13.75f);

            // Cầu thang đông (đi về +z) và cầu thang nam (đi về -x): mỗi bậc đặc từ sàn.
            for (int i = 0; i < Steps; i++)
            {
                float y = Floor0 + Rise * (i + 1);
                float z = 11.8f + Tread * i;
                Add(d, 17.35f, 19.15f, Floor0, y, z, z + Tread, "concrete", "#a9a293", "floor");
                float x = -13.8f - Tread * i;
                Add(d, x - Tread, x, Floor0, y, -17.35f, -15.55f, "concrete", "#a9a293", "floor");
            }

            // Sàn tầng hai, chừa giếng thang.
            void Slab(float x0, float x1, float z0, float z1, float y1, string part) =>
                Add(d, x0, x1, y1 - SlabThick, y1, z0, z1, "concrete", "#b4ac9a", part);
            Slab(-10.4f, 4.5f, 8.4f, 11.55f, Floor1, "floor");
            Slab(4.5f, 19.4f, 8.4f, 11.55f, Floor1, "floor");
            Slab(-19.6f, -4.2f, 11.55f, 17.6f, Floor1, "floor");
            Slab(-4.2f, 7.1f, 11.55f, 17.6f, Floor1, "floor");
            Slab(7.1f, 17.35f, 11.55f, 15f, Floor1, "floor");
            Slab(7.1f, 19.4f, 15f, 17.6f, Floor1, "floor");
            Slab(-19.6f, -10.4f, -13.2f, -2.6f, Floor1, "floor");
            Slab(-19.6f, -10.4f, -2.6f, 11.55f, Floor1, "floor");
            Slab(-13.8f, -10.4f, -17.6f, -13.2f, Floor1, "floor");
            Slab(-19.6f, -13.8f, -15.55f, -13.2f, Floor1, "floor");
            Slab(-19.6f, -17f, -17.6f, -15.55f, Floor1, "floor");

            // Trần tầng hai.
            float ceil = Ceiling + SlabThick;
            Slab(-19.6f, 0f, 8.4f, 17.6f, ceil, "roof");
            Slab(0f, 19.4f, 8.4f, 17.6f, ceil, "roof");
            Slab(-19.6f, -10.4f, -17.6f, 8.4f, ceil, "roof");

            Roof(d);

            // Tường rào: cổng trước (nam) và cổng sau (đông).
            void Fence(float x0, float x1, float z0, float z1) => Add(d, x0, x1, 0f, 2.2f, z0, z1, "brick", "#c9b06c", "wall");
            Fence(-10.4f, 2f, -17.6f, -17.35f);
            Fence(6f, 19.4f, -17.6f, -17.35f);
            Fence(19.15f, 19.4f, -17.35f, -5f);
            Fence(19.15f, 19.4f, -2f, 8.4f);
            foreach (float x in new[] { 1.7f, 6.3f })
                Add(d, x - 0.3f, x + 0.3f, 0f, 2.8f, -17.75f, -17.15f, "concrete", "#c9c2ae", "wall");

            // Nền: sàn hai dãy rồi tới sân lát (đứng cuối để không giành tam giác của tường).
            Add(d, -19.6f, 19.4f, -0.22f, Floor0, 8.4f, 17.6f, "concrete", "#a9a293", "base");
            Add(d, -19.6f, -10.4f, -0.22f, Floor0, -17.6f, 8.4f, "concrete", "#a9a293", "base");
            Add(d, -HalfX, HalfX, -0.27f, 0.03f, -HalfZ, HalfZ, "concrete", "#8a8578", "base");
            return d;
        }

        private static void Roof(Data d)
        {
            const float rise = 1.8f, halfSpan = 4.6f, over = 0.45f, thick = 0.14f, eaveY = Ceiling + SlabThick;
            float angle = Mathf.Atan(rise / halfSpan);
            float len = (halfSpan + over) / Mathf.Cos(angle);
            float mid = (halfSpan + over) * 0.5f; // cách đỉnh mái theo phương ngang
            float y = eaveY + rise - mid * Mathf.Tan(angle) + thick * 0.5f;
            foreach (int side in new[] { -1, 1 })
            {
                // Dãy bắc, đỉnh dọc x tại z = 13.
                d.Boxes.Add(AirfieldMeshBuilder.Box(-0.1f, y, 13f + side * mid, 39.8f, thick, len, "roof", "#9c4a32",
                    pitch: side * angle, part: "roof"));
                // Dãy tây, đỉnh dọc z tại x = -15, chạy vào tới đỉnh mái bắc; z cục bộ của khối = +x.
                d.Boxes.Add(AirfieldMeshBuilder.Box(-15f + side * mid, y, -2.55f, 31.1f, thick, len, "roof", "#9c4a32",
                    rot: Mathf.PI / 2f, pitch: side * angle, part: "roof"));
            }
        }

        private static void Furniture(Data d)
        {
            var rng = new System.Random(32);
            float J() => (float)(rng.NextDouble() - 0.5) * 0.5f;

            void Desk(float x, float z, float f, bool turned)
            {
                bool tipped = rng.Next(5) == 0;
                float w = turned ? 0.9f : 1.3f, dz = turned ? 1.3f : 0.9f;
                AddProp(d, tipped ? PropKind.DeskTipped : PropKind.Desk, x + J(), f, z + J(), w, 0.76f, dz, "wood", DeskTint);
            }

            // Lớp dãy bắc: bàn dồn về nửa đông, chừa lối từ cửa đi tới hai cửa sổ sau.
            foreach (float f in new[] { Floor0, Floor1 })
            {
                foreach (float x in new[] { -8.9f, 2.9f, 11.2f })
                {
                    Desk(x, 13.4f, f, false);
                    Desk(x, 15.6f, f, false);
                    if (f == Floor0 && x < 0f) Desk(x + 2.3f, 14.4f, f, false);
                }
                Desk(-17f, -8f, f, true);
                Desk(-15.6f, -6.4f, f, true);
                Desk(-17f, -4.6f, f, true);

                // Thư viện: giá sách đứng lệch.
                foreach (float z in new[] { 5.6f, 11.6f })
                    AddProp(d, PropKind.Shelf, -17.6f, f, z, 2.6f, 1.9f, 0.5f, "wood", DeskTint);
            }

            foreach (var p in new[] { (-6f, -9f), (8f, -10f), (12f, 1f), (-6f, 3.5f), (4f, -13f), (13.5f, -6f) })
                AddProp(d, PropKind.Planter, p.Item1, 0f, p.Item2, 2.6f, 0.65f, 1.1f, "brick", "#b9a26a");

            // Cột cờ lệch khỏi điểm chiếm (gốc toạ độ) để chỗ cắm cờ trống.
            AddProp(d, PropKind.FlagBase, 0f, 0f, 4.4f, 1.5f, 0.45f, 1.5f, "concrete", "#b4ac9a");
            AddProp(d, PropKind.FlagPole, 0f, 0.45f, 4.4f, 0.14f, 7.2f, 0.14f, "metal", RailTint);
        }
    }
}
