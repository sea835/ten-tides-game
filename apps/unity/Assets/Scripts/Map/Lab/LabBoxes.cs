using System.Collections.Generic;
using TenTides.Map.Airfield;

namespace TenTides.Map.Lab
{
    /// <summary>Vật liệu vẽ của một khối; None = hình dựng riêng trong LabBuilding.</summary>
    internal enum LabVis { None, Shell, Tile, Floor, Metal, Outer }

    internal enum LabProp { Bench, Cabinet, Cart, Crate, Desk, Divider, Filing }

    /// <summary>
    /// Khu nghiên cứu 40 × 24 m (toạ độ nội dung, gốc giữa nền, mặt sân y = 0): tầng trệt kín (hành lang chữ H, khoang
    /// trung tâm cao 7 m), tầng trên có cửa kính. Bảng <see cref="Boxes"/> là nguồn duy nhất cho va chạm.
    /// </summary>
    public static class LabBoxes
    {
        public const float HalfX = 20f, HalfZ = 12f;
        public const float CeilingY = 3.3f, UpperY = 3.6f, RoofY = 7f;
        public const float BayHalf = 6f;

        private const string Concrete = "#8d9194", Plaster = "#b4b8ba", Tile = "#c9d2d4", Metal = "#5b656d";

        /// <summary>Tủ nấp ở góc hành lang (tâm x, z), tránh ô cửa.</summary>
        internal static readonly (float x, float z)[] Cover = { (-12.9f, -3.2f), (12.9f, 0.8f), (-10.3f, 5.6f), (10.3f, -5.6f) };

        /// <summary>Đồ đạc cao hơn 0,5 m (khối và hình cùng sinh từ đây): tâm x, z, rộng, sâu, sàn.</summary>
        internal static readonly (LabProp kind, float x, float z, float w, float d, float y)[] Props =
        {
            // Phòng thí nghiệm phụ.
            (LabProp.Bench, -4f, 9f, 3f, 1f, 0f), (LabProp.Bench, 2f, 9f, 3f, 1f, 0f), (LabProp.Cabinet, 7.4f, 11.2f, 2.6f, 0.6f, 0f),
            (LabProp.Cabinet, -5f, 11.2f, 2.4f, 0.6f, 0f), (LabProp.Crate, -8.4f, 11f, 1.2f, 1f, 0f), (LabProp.Cart, -1f, 7f, 1f, 0.6f, 0f),
            (LabProp.Cart, 5f, 7.2f, 0.6f, 1f, 0f), (LabProp.Crate, 8.9f, 6.9f, 1.2f, 1f, 0f),
            // Phòng điều khiển và sảnh cầu thang A.
            (LabProp.Cabinet, 2.6f, -11.2f, 1.2f, 0.6f, 0f), (LabProp.Cart, 5f, -10.8f, 1f, 0.6f, 0f),
            (LabProp.Filing, -6.4f, -6.65f, 1.8f, 0.6f, 0f), (LabProp.Crate, -2.6f, -6.85f, 1f, 1f, 0f),
            // Phòng cầu thang B và kho chuẩn bị.
            (LabProp.Bench, 15.4f, -9.6f, 2.4f, 1f, 0f), (LabProp.Filing, 14.4f, -11.25f, 1.4f, 0.6f, 0f),
            (LabProp.Crate, 15.2f, -0.8f, 1.2f, 1f, 0f), (LabProp.Bench, 17f, 3.4f, 2.4f, 1f, 0f),
            (LabProp.Cabinet, 18.9f, 9.4f, 0.9f, 2.6f, 0f), (LabProp.Cart, 15.6f, 9.4f, 1f, 0.6f, 0f), (LabProp.Crate, 14.4f, 11f, 1.2f, 1f, 0f),
            // Máy chủ, phòng lạnh.
            (LabProp.Cart, -19.1f, -6.8f, 0.6f, 1f, 0f), (LabProp.Cart, -19.1f, 6f, 0.6f, 1f, 0f),
            // Tầng trên: bàn, vách thấp làm chỗ nấp, tủ hồ sơ.
            (LabProp.Desk, -16.5f, -9f, 2f, 0.9f, UpperY), (LabProp.Desk, -16.5f, 0f, 2f, 0.9f, UpperY), (LabProp.Desk, -16.5f, 9f, 2f, 0.9f, UpperY),
            (LabProp.Desk, 16.5f, -9f, 2f, 0.9f, UpperY), (LabProp.Desk, 16.5f, 0f, 2f, 0.9f, UpperY), (LabProp.Desk, 16.5f, 9f, 2f, 0.9f, UpperY),
            (LabProp.Desk, 8f, -9f, 2f, 0.9f, UpperY), (LabProp.Desk, 8f, 9f, 2f, 0.9f, UpperY),
            (LabProp.Divider, -10f, -3.5f, 0.15f, 3f, UpperY), (LabProp.Divider, -10f, 3.5f, 0.15f, 3f, UpperY),
            (LabProp.Divider, 10f, -3.5f, 0.15f, 3f, UpperY), (LabProp.Divider, 10f, 3.5f, 0.15f, 3f, UpperY),
            (LabProp.Divider, -2.5f, -8.8f, 3f, 0.15f, UpperY), (LabProp.Divider, 3.5f, -8.8f, 3f, 0.15f, UpperY),
            (LabProp.Filing, -19.25f, -4.5f, 0.6f, 2f, UpperY), (LabProp.Filing, 19.25f, 4.5f, 0.6f, 2f, UpperY),
            (LabProp.Filing, -2f, -11.25f, 2f, 0.6f, UpperY), (LabProp.Filing, 4f, 11.25f, 2f, 0.6f, UpperY),
        };

        internal static float PropHeight(LabProp kind)
        {
            switch (kind)
            {
                case LabProp.Bench: return 0.95f;
                case LabProp.Cabinet: return 2f;
                case LabProp.Cart: return 0.9f;
                case LabProp.Crate: return 1.1f;
                case LabProp.Desk: return 0.8f;
                case LabProp.Divider: return 1.2f;
                default: return 1.4f;
            }
        }

        private static readonly List<BoxPlacement> List = new List<BoxPlacement>(256);
        private static readonly List<LabVis> VisList = new List<LabVis>(256);
        private static readonly BoxPlacement[] Cached = Create();

        public static IReadOnlyList<BoxPlacement> Boxes => Cached;
        internal static LabVis Vis(int i) => VisList[i];

        private static BoxPlacement[] Create()
        {
            // Nền: khối đầu tiên cũng là dấu nhận dạng để LabLayout tìm ra chỗ đặt.
            Add(-HalfX, HalfX, -0.3f, 0f, -HalfZ, HalfZ, LabVis.None, "base");
            GroundFloor();
            Slabs();
            UpperFloor();
            Stairs();
            Furniture();
            return List.ToArray();
        }

        private static void Add(float x0, float x1, float y0, float y1, float z0, float z1, LabVis vis, string part = "wall")
        {
            string mat = vis == LabVis.Metal ? "metal" : vis == LabVis.Floor || vis == LabVis.Shell || vis == LabVis.None ? "concrete" : "plaster";
            string tint = vis == LabVis.Metal ? Metal : vis == LabVis.Tile ? Tile : vis == LabVis.Outer ? Plaster : Concrete;
            List.Add(AirfieldMeshBuilder.Box(R((x0 + x1) * 0.5f), R((y0 + y1) * 0.5f), R((z0 + z1) * 0.5f),
                R(x1 - x0), R(y1 - y0), R(z1 - z0), mat, tint, part: part));
            VisList.Add(vis);
        }

        private static float R(float v) => (float)System.Math.Round(v, 3);

        /// <summary>Tường chạy theo trục x (alongX) hoặc z, dày 0,3 m quanh <paramref name="at"/>, chừa cửa (a, b, bậu, đỉnh).</summary>
        private static void Wall(bool alongX, float at, float from, float to, params (float a, float b, float lo, float hi)[] holes)
        {
            void Piece(float a, float b, float y0, float y1)
            {
                if (b - a < 0.01f || y1 - y0 < 0.01f) return;
                if (alongX) Add(a, b, y0, y1, at - 0.15f, at + 0.15f, LabVis.Tile);
                else Add(at - 0.15f, at + 0.15f, y0, y1, a, b, LabVis.Tile);
            }

            float cursor = from;
            foreach (var h in holes)
            {
                Piece(cursor, h.a, 0f, CeilingY);
                Piece(h.a, h.b, 0f, h.lo);
                Piece(h.a, h.b, h.hi, CeilingY);
                cursor = h.b;
            }
            Piece(cursor, to, 0f, CeilingY);
        }

        private static (float, float, float, float) Door(float a, float b) => (a, b, 0f, 2.6f);

        private static void GroundFloor()
        {
            // Tường ngoài 0,4 m, ba cửa rộng 3 m: hai ở mặt −z, một ở mặt +z.
            void Outer(float x0, float x1, float y0, float y1, float z0, float z1) => Add(x0, x1, y0, y1, z0, z1, LabVis.Outer);
            Outer(-HalfX, -13.1f, 0f, CeilingY, -HalfZ, -11.6f);
            Outer(-10.1f, -1.5f, 0f, CeilingY, -HalfZ, -11.6f);
            Outer(1.5f, HalfX, 0f, CeilingY, -HalfZ, -11.6f);
            Outer(-13.1f, -10.1f, 2.6f, CeilingY, -HalfZ, -11.6f);
            Outer(-1.5f, 1.5f, 2.6f, CeilingY, -HalfZ, -11.6f);
            Outer(-HalfX, 10.1f, 0f, CeilingY, 11.6f, HalfZ);
            Outer(13.1f, HalfX, 0f, CeilingY, 11.6f, HalfZ);
            Outer(10.1f, 13.1f, 2.6f, CeilingY, 11.6f, HalfZ);
            Outer(-HalfX, -19.6f, 0f, CeilingY, -11.6f, 11.6f);
            Outer(19.6f, HalfX, 0f, CeilingY, -11.6f, 11.6f);

            // Hai nhánh đứng của chữ H: lọt lòng 3,2 m.
            Wall(false, -13.35f, -11.6f, 11.6f, Door(-8.2f, -5.8f), Door(5.8f, 8.2f));
            Wall(false, 13.35f, -11.6f, 11.6f, Door(-5f, -2.6f), Door(5.8f, 8.2f));
            Wall(false, -9.85f, -11.6f, 11.6f, Door(-9f, -6.6f), Door(-4.5f, -1.5f), Door(7.8f, 10.2f));
            Wall(false, 9.85f, -11.6f, 11.6f, Door(-10f, -7.6f), Door(1.5f, 4.5f));

            // Khoang trung tâm; hai nhánh ngang so le để không có đường bắn xuyên từ hành lang này sang hành lang kia.
            Wall(false, -6.15f, -6f, 6f, Door(-4.5f, -1.5f));
            Wall(false, 6.15f, -6f, 6f, Door(1.5f, 4.5f));
            Wall(true, 6.15f, -9.7f, 9.7f);
            Wall(true, -6.15f, -9.7f, 9.7f, Door(-1.5f, 1.5f), (2.5f, 5.5f, 1f, 2.4f));
            Wall(true, -4.65f, -9.7f, -6.3f);
            Wall(true, -1.35f, -9.7f, -6.3f);
            Wall(true, 1.35f, 6.3f, 9.7f);
            Wall(true, 4.65f, 6.3f, 9.7f);

            // Khoảng rỗng cạnh khoang trung tâm lấp đặc để lưới bot không coi là ô đi được.
            void Fill(float x0, float x1, float z0, float z1) => Add(x0, x1, 0f, CeilingY, z0, z1, LabVis.Tile, "base");
            Fill(-9.7f, -6.3f, -1.2f, 6f);
            Fill(-9.7f, -6.3f, -6f, -4.8f);
            Fill(6.3f, 9.7f, -6f, 1.2f);
            Fill(6.3f, 9.7f, 4.8f, 6f);
            // Cột mái hiên cửa chính.
            foreach (float x in new[] { -2.4f, 2.4f }) Add(x - 0.1f, x + 0.1f, 0f, 3f, -14.2f, -14f, LabVis.None, "prop");

            // Lối vào thứ ba và vách ngăn hai phòng bên.
            Wall(false, -1.65f, -11.6f, -6.3f);
            Wall(false, 1.65f, -11.6f, -6.3f);
            Wall(true, 0f, -19.6f, -13.5f);
            Wall(true, 0f, 13.5f, 19.6f);
        }

        private static void Slabs()
        {
            void S(float x0, float x1, float z0, float z1) => Add(x0, x1, CeilingY, UpperY, z0, z1, LabVis.None, "floor");
            S(-HalfX, -9f, -HalfZ, -9.6f); S(-4.2f, HalfX, -HalfZ, -9.6f);   // chừa lỗ cầu thang A
            S(-HalfX, HalfX, -9.6f, -7.8f);
            S(-HalfX, 17.6f, -7.8f, -BayHalf); S(19.6f, HalfX, -7.8f, -BayHalf); // lỗ cầu thang B
            S(-HalfX, -BayHalf, -BayHalf, -3.4f); S(BayHalf, 17.6f, -BayHalf, -3.4f); S(19.6f, HalfX, -BayHalf, -3.4f);
            S(-HalfX, -BayHalf, -3.4f, BayHalf); S(BayHalf, HalfX, -3.4f, BayHalf);
            S(-HalfX, HalfX, BayHalf, HalfZ);
            Add(-HalfX, HalfX, RoofY, RoofY + 0.3f, -HalfZ, HalfZ, LabVis.Shell, "roof");
        }

        private static void UpperFloor()
        {
            const float sill = 4.5f, head = 5.9f;
            void O(float x0, float x1, float y0, float y1, float z0, float z1) => Add(x0, x1, y0, y1, z0, z1, LabVis.Outer);

            // Bậu và lanh tô liền, trụ giữa các ô kính.
            O(-HalfX, HalfX, UpperY, sill, -HalfZ, -11.6f);
            O(-HalfX, HalfX, head, RoofY, -HalfZ, -11.6f);
            O(-HalfX, -9.2f, UpperY, sill, 11.6f, HalfZ);
            O(-6.8f, HalfX, UpperY, sill, 11.6f, HalfZ);
            O(-HalfX, HalfX, head, RoofY, 11.6f, HalfZ);
            foreach (float s in new[] { -1f, 1f })
            {
                float x0 = s < 0 ? -HalfX : 19.6f;
                O(x0, x0 + 0.4f, UpperY, sill, -11.6f, 11.6f);
                O(x0, x0 + 0.4f, head, RoofY, -11.6f, 11.6f);
                foreach (float z in new[] { -11.1f, -4f, 4f, 11.1f }) O(x0, x0 + 0.4f, sill, head, z - 0.5f, z + 0.5f);
            }
            foreach (float x in new[] { -19.5f, -12f, -4f, 4f, 12f, 19.5f }) O(x - 0.5f, x + 0.5f, sill, head, -HalfZ, -11.6f);
            foreach (float x in new[] { -19.5f, -12f, -4f, 4f, 12f, 19.5f }) O(x - 0.5f, x + 0.5f, sill, head, 11.6f, HalfZ);
            // Hai má cửa ra cầu thang ngoài (cửa 2,4 × 2,3 m).
            O(-9.6f, -9.2f, sill, head, 11.6f, HalfZ);
            O(-6.8f, -6.4f, sill, head, 11.6f, HalfZ);

            // Lan can quanh thông tầng + bốn cột góc.
            Add(-6.2f, 6.2f, UpperY, 4.7f, -6.2f, -6f, LabVis.None, "prop");
            Add(-6.2f, 6.2f, UpperY, 4.7f, 6f, 6.2f, LabVis.None, "prop");
            Add(-6.2f, -6f, UpperY, 4.7f, -6f, 6f, LabVis.None, "prop");
            Add(6f, 6.2f, UpperY, 4.7f, -6f, 6f, LabVis.None, "prop");
            foreach (float x in new[] { -6.4f, 6.4f })
                foreach (float z in new[] { -6.4f, 6.4f })
                    Add(x - 0.2f, x + 0.2f, UpperY, RoofY, z - 0.2f, z + 0.2f, LabVis.Shell);

            // Vách văn phòng lửng.
            foreach (float x in new[] { -13f, 13f })
            {
                Add(x - 0.08f, x + 0.08f, UpperY, 5.2f, -11.6f, -7f, LabVis.Shell);
                Add(x - 0.08f, x + 0.08f, UpperY, 5.2f, -3f, 3f, LabVis.Shell);
                Add(x - 0.08f, x + 0.08f, UpperY, 5.2f, 7f, 11.6f, LabVis.Shell);
            }
        }

        private static void Stairs()
        {
            // 12 bậc cao 0,3 m, mặt 0,4 m; mỗi bậc đặc tới đất nên lưới bot coi là tường.
            for (int i = 0; i < 12; i++)
            {
                float h = (i + 1) * 0.3f, a = i * 0.4f;
                Add(-4.2f - a, -3.8f - a, 0f, h, -11.6f, -9.6f, LabVis.Metal, "base");   // A: đi lên về phía −x
                Add(17.6f, 19.6f, 0f, h, -3.4f - a, -3f - a, LabVis.Metal, "base");    // B: đi lên về phía −z
                Add(-2.4f - a, -2f - a, 0f, h, 12f, 14.2f, LabVis.Shell, "base");      // ngoài nhà
            }
            Add(-9.2f, -6.8f, CeilingY, UpperY, 12f, 14.2f, LabVis.Shell, "base");
            Add(-9.2f, -6.8f, UpperY, 4.6f, 14.05f, 14.2f, LabVis.None, "prop");
            Add(-9.2f, -9.05f, UpperY, 4.6f, 12f, 14.05f, LabVis.None, "prop");
        }

        private static void Furniture()
        {
            void P(float x, float z, float w, float h, float d, float y = 0f) =>
                Add(x - w * 0.5f, x + w * 0.5f, y, y + h, z - d * 0.5f, z + d * 0.5f, LabVis.None, "prop");

            // Hai khối máy trong khoang: chắn đường nhìn chéo, cờ ở giữa trống bán kính 3,7 m.
            P(-4.4f, 0f, 1.4f, 2.2f, 5.2f);
            P(4.4f, 0f, 1.4f, 2.2f, 5.2f);

            // Tủ nấp (còn lọt 2,6 m).
            foreach (var c in Cover) P(c.x, c.z, 0.6f, 1.2f, 1.2f);

            // Phòng máy chủ và phòng lạnh.
            foreach (float z in new[] { -9.8f, -4f, -1.8f }) P(-17f, z, 3.6f, 2.2f, 0.8f);
            foreach (float z in new[] { 2f, 4.2f, 10f }) P(-17f, z, 3.6f, 2f, 0.7f);

            // Bàn điều khiển sau vách kính.
            P(4f, -6.9f, 3f, 1f, 0.8f);
            P(7.6f, -11f, 2.4f, 1.9f, 0.7f);
            P(0f, 9f, 3.4f, 1.1f, 0.8f, UpperY); // quầy tiếp đón

            foreach (var p in Props) P(p.x, p.z, p.w, PropHeight(p.kind), p.d, p.y);

            // Máy phát sát tường ngoài (hình trong LabGenerator).
            P(-20.9f, 4f, 1.4f, 1.6f, 2.6f);
        }
    }
}
