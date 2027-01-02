using System;
using System.Collections.Generic;
using TenTides.Map.Airfield;
using UnityEngine;

namespace TenTides.Map.Harbour
{
    /// <summary>
    /// Bến cảng container (Cảng Mersa, Alamein). <see cref="Boxes"/> là nguồn duy nhất cho va chạm, server chép sang content.
    /// Toạ độ riêng của khu: x = u, z = v (biển ở +v), y = 0 là mặt sân; Unity = (-x, y, z).
    /// </summary>
    public static class HarbourLayout
    {
        public const string MapId = "alamein";
        public const float SiteX = 170f, SiteZ = 196f; // tâm nền (toạ độ content), rot = 0
        public const float HalfU = 28f, HalfV = 18f;
        public const float FlagU = -6f, FlagV = -6f; // giữ nguyên cờ G của dữ liệu hiện có

        public const float ContainerWidth = 2.44f, ContainerHeight = 2.6f, ContainerWall = 0.1f;

        public readonly struct Container
        {
            public readonly float U, V;
            public readonly int Feet, Levels, Color;
            public readonly bool AlongV, Open;

            public Container(float u, float v, int feet, bool alongV, int levels, bool open, int color)
            {
                U = u; V = v; Feet = feet; AlongV = alongV; Levels = levels; Open = open; Color = color;
            }

            public float Length => Feet == 40 ? 12.2f : 6.1f;
        }

        // Vị trí tìm bằng máy: lối đi ≥ 2,6 m, không đường ngắm tầm mắt dài quá giới hạn (HarbourTests kiểm lại).
        public static readonly Container[] Containers =
        {
            new Container(-21.9f, -5.5f, 40, false, 2, false, HarbourMeshes.Red),
            new Container(-0f, -7f, 40, true, 1, false, HarbourMeshes.Blue),
            new Container(11f, -1.5f, 40, false, 2, false, HarbourMeshes.Green),
            new Container(13.5f, 10.5f, 40, true, 1, false, HarbourMeshes.Ochre),
            new Container(-12f, 5.65f, 40, true, 1, false, HarbourMeshes.Grey),
            new Container(26.5f, -10.95f, 20, true, 2, false, HarbourMeshes.Teal),
            new Container(-2f, 3f, 20, false, 3, false, HarbourMeshes.Red),
            new Container(5.62f, 2.77f, 20, true, 2, false, HarbourMeshes.Blue),
            new Container(7f, -7f, 20, false, 1, false, HarbourMeshes.Ochre),
            new Container(-12f, 14.8f, 20, true, 3, false, HarbourMeshes.Teal),
            new Container(22.23f, -12.89f, 20, false, 2, false, HarbourMeshes.Grey),
            new Container(-16.5f, -11.5f, 20, false, 1, false, HarbourMeshes.Green),
            new Container(1.77f, 9.79f, 20, false, 1, true, HarbourMeshes.Green),
            new Container(-22.45f, -3.06f, 20, false, 2, true, HarbourMeshes.Blue),
            new Container(23f, 16.5f, 20, false, 1, true, HarbourMeshes.Ochre),
            new Container(13.1f, -7f, 20, false, 2, false, HarbourMeshes.Grey),
            new Container(-9.56f, 2.6f, 20, true, 1, false, HarbourMeshes.Teal),
            new Container(-10.4f, -11.5f, 20, false, 2, false, HarbourMeshes.Red),
            new Container(-11.5f, -3.5f, 20, true, 1, false, HarbourMeshes.Blue),
            new Container(21f, -4f, 20, true, 1, false, HarbourMeshes.Green),
            new Container(7.5f, -14f, 20, true, 1, false, HarbourMeshes.Teal),
            new Container(-6.5f, -16.78f, 20, false, 2, true, HarbourMeshes.Ochre),
            new Container(-4.3f, -11.5f, 20, false, 1, false, HarbourMeshes.Grey),
            new Container(-23.5f, -13f, 20, true, 2, false, HarbourMeshes.Teal),
            new Container(-15.5f, -16.78f, 20, false, 1, false, HarbourMeshes.Blue),
            new Container(16.13f, -12.39f, 20, false, 2, false, HarbourMeshes.Red),
        };

        // ---- nhà kho, văn phòng (u0, v0, u1, v1) ----
        public static readonly Rect Warehouse = Rect.MinMaxRect(-27.5f, 2f, -16f, 15f);
        public static readonly Rect Office = Rect.MinMaxRect(19f, 4f, 26f, 11f);
        public const float HouseWall = 0.25f;
        public const float WarehouseHeight = 4.5f, OfficeHeight = 3f;
        public const float WarehouseDoorWidth = 4f, WarehouseDoorHeight = 3.5f, OfficeDoorWidth = 1.9f, OfficeDoorHeight = 2.4f;
        public const float WarehouseEastDoorV = 8f, WarehouseSouthDoorU = -21.5f, OfficeWestDoorV = 7.5f, OfficeSouthDoorU = 22.5f;

        // ---- cần cẩu ----
        public const float LegU0 = 4.5f, LegU1 = 11.5f, LegV = 14f;
        public const float DeckY = 12f, DeckU = 8f, DeckHalfU = 0.8f, DeckHalfV = 16.15f;
        public const float CabinHalf = 2.5f, CraneTop = 18f, RailY = 1f;
        public const int StairSteps = 40;
        public const float StairRise = DeckY / StairSteps, StairRun = 0.35f, StairWidth = 1.3f, StairV = 15.5f;

        /// <summary>Đỉnh bậc thứ i (0 = sát sàn cầu). Thang side = -1 ở v âm đi về +u, side = +1 ở v dương đi về -u.</summary>
        public static Vector3 StairStep(int side, int i)
        {
            float u = DeckU - side * (DeckHalfU + (i + 0.5f) * StairRun);
            return new Vector3(u, DeckY - i * StairRise, side * StairV);
        }

        // ---- đồ vật ---- (u, v)
        internal static readonly Vector2[] Bollards =
        {
            new Vector2(6.4f, 22f), new Vector2(6.4f, 32f), new Vector2(6.4f, 42f), new Vector2(13.6f, 27f),
            new Vector2(13.6f, 37f), new Vector2(13.6f, 47f),
        };
        internal static readonly Vector2[] Ropes = { new Vector2(7.4f, 23.5f), new Vector2(12.6f, 38.5f), new Vector2(7.4f, 43.5f) };
        /// <summary>u, v, số tầng.</summary>
        internal static readonly Vector3[] Pallets =
        {
            new Vector3(3f, -4f, 2f), new Vector3(10.5f, -11.5f, 3f), new Vector3(-20.5f, -8.5f, 2f), new Vector3(-26.5f, 0f, 3f),
            new Vector3(17f, 11.5f, 2f), new Vector3(-25f, 12.5f, 4f), new Vector3(-24.6f, 9f, 2f), new Vector3(-19f, 12.5f, 2f),
        };
        internal static readonly Vector2 Forklift = new Vector2(9f, 3f);
        internal const float PalletDepth = 1.15f;
        /// <summary>Hai chồng thùng hàng cao quá tầm mắt, chặn nốt hai khe ngắm dài giữa các container.</summary>
        internal static readonly Vector2[] Crates = { new Vector2(-4f, 8.5f), new Vector2(25f, -0.5f) };
        internal static readonly Vector3 CrateSize = new Vector3(1.3f, 2.1f, 2.3f);

        private static BoxPlacement[] _boxes;
        public static IReadOnlyList<BoxPlacement> Boxes => _boxes ?? (_boxes = BuildBoxes());

        private static BoxPlacement[] BuildBoxes()
        {
            var list = new List<BoxPlacement>(240);
            void Add(float u, float y, float v, float w, float h, float d, string mat, string tint, string part) =>
                list.Add(AirfieldMeshBuilder.Box(u, y, v, w, h, d, mat, tint, part: part));

            foreach (Container c in Containers)
            {
                float w = c.AlongV ? ContainerWidth : c.Length, d = c.AlongV ? c.Length : ContainerWidth;
                string tint = HarbourMeshes.Tint(c.Color);
                for (int level = 0; level < c.Levels; level++)
                {
                    float y = level * ContainerHeight + ContainerHeight * 0.5f;
                    if (level == 0 && c.Open)
                    {
                        float off = (ContainerWidth - ContainerWall) * 0.5f;
                        foreach (float s in new[] { -off, off })
                            Add(c.U + (c.AlongV ? s : 0f), y, c.V + (c.AlongV ? 0f : s), c.AlongV ? ContainerWall : w, ContainerHeight,
                                c.AlongV ? d : ContainerWall, "container", tint, "wall");
                        Add(c.U, ContainerHeight - ContainerWall * 0.5f, c.V, w, ContainerWall, d, "container", tint, "roof");
                    }
                    else Add(c.U, y, c.V, w, ContainerHeight, d, "container", tint, "wall");
                }
            }

            House(Add, Warehouse, WarehouseHeight, "metal", HarbourMeshes.Tint(HarbourMeshes.Sheet), WarehouseDoorWidth, WarehouseDoorHeight,
                east: WarehouseEastDoorV, south: WarehouseSouthDoorU, west: null);
            Add(Warehouse.center.x, WarehouseHeight + 0.25f, Warehouse.center.y, Warehouse.width + 0.3f, 0.5f, Warehouse.height + 0.3f,
                "roof", HarbourMeshes.Tint(HarbourMeshes.Rust), "roof");
            House(Add, Office, OfficeHeight, "plaster", HarbourMeshes.Tint(HarbourMeshes.Plaster), OfficeDoorWidth, OfficeDoorHeight,
                east: null, south: OfficeSouthDoorU, west: OfficeWestDoorV);
            Add(Office.center.x, OfficeHeight + 0.15f, Office.center.y, Office.width + 0.4f, 0.3f, Office.height + 0.4f,
                "concrete", "#8f8c82", "roof");
            Add(Office.xMax - 1.2f, 0.4f, Office.yMax - 1.6f, 0.9f, 0.8f, 1.8f, "wood", "#7a5a3a", "prop");

            Crane(Add);

            foreach (Vector2 b in Bollards) Add(b.x, 0.3f, b.y, 0.45f, 0.6f, 0.45f, "metal", "#3a3a38", "prop");
            foreach (Vector2 r in Ropes) Add(r.x, 0.15f, r.y, 0.9f, 0.3f, 0.9f, "wood", "#a08a5c", "prop");
            foreach (Vector3 p in Pallets) Add(p.x, p.z * 0.15f, p.y, 1.2f, p.z * 0.3f, PalletDepth, "wood", "#8a6a42", "prop");
            foreach (Vector2 k in Crates) Add(k.x, CrateSize.y * 0.5f, k.y, CrateSize.x, CrateSize.y, CrateSize.z, "wood", "#8a6a42", "prop");

            float fu = Forklift.x, fv = Forklift.y;
            Add(fu, 0.75f, fv, 1.3f, 1.1f, 2.1f, "metal", "#c89a2c", "prop");
            Add(fu, 1.75f, fv - 0.35f, 1.2f, 0.9f, 1.2f, "metal", "#3a3a38", "prop");
            Add(fu, 1.3f, fv + 1.2f, 1.1f, 2.6f, 0.2f, "metal", "#3a3a38", "prop");
            return list.ToArray();
        }

        private delegate void Adder(float u, float y, float v, float w, float h, float d, string mat, string tint, string part);

        private static void House(Adder add, Rect r, float height, string mat, string tint, float doorW, float doorH,
            float? east, float? south, float? west)
        {
            // Tường chạy dọc v (đông/tây) rồi dọc u (nam/bắc); cửa để lại khoảng trống và một lanh tô.
            void Side(bool alongV, float at, float from, float to, float? door)
            {
                void Piece(float a, float b, float y0, float y1) =>
                    add(alongV ? at : (a + b) * 0.5f, (y0 + y1) * 0.5f, alongV ? (a + b) * 0.5f : at,
                        alongV ? HouseWall : b - a, y1 - y0, alongV ? b - a : HouseWall, mat, tint, "wall");
                if (door == null) { Piece(from, to, 0f, height); return; }
                Piece(from, door.Value - doorW * 0.5f, 0f, height);
                Piece(door.Value + doorW * 0.5f, to, 0f, height);
                Piece(door.Value - doorW * 0.5f, door.Value + doorW * 0.5f, doorH, height);
            }
            float half = HouseWall * 0.5f;
            Side(true, r.xMin + half, r.yMin, r.yMax, west);
            Side(true, r.xMax - half, r.yMin, r.yMax, east);
            Side(false, r.yMin + half, r.xMin + HouseWall, r.xMax - HouseWall, south);
            Side(false, r.yMax - half, r.xMin + HouseWall, r.xMax - HouseWall, null);
        }

        private static void Crane(Adder add)
        {
            const string yellow = "#b8892c", dark = "#3a3a38";
            foreach (float u in new[] { LegU0, LegU1 })
            {
                foreach (float v in new[] { -LegV, LegV })
                {
                    add(u, 8.3f, v, 0.6f, 16.6f, 0.6f, "metal", yellow, "wall");
                    add(u, 0.35f, v, 0.9f, 0.7f, 1.6f, "metal", dark, "base"); // cụm bánh
                }
                add(u, 16.1f, 0f, 0.5f, 1f, 34f, "metal", yellow, "roof");
            }
            foreach (float v in new[] { -LegV, LegV })
                add((LegU0 + LegU1) * 0.5f, DeckY - 0.4f, v, LegU1 - LegU0, 0.5f, 0.35f, "metal", yellow, "floor");

            add(DeckU, DeckY - 0.1f, 0f, DeckHalfU * 2f, 0.2f, DeckHalfV * 2f, "metal", dark, "floor");
            // Sàn cabin: hai mảnh hai bên cầu, tường lưng phía +u, mái; ba phía còn lại hở.
            float sideW = CabinHalf - DeckHalfU;
            foreach (float s in new[] { -1f, 1f })
                add(DeckU + s * (DeckHalfU + sideW * 0.5f), DeckY - 0.1f, 0f, sideW, 0.2f, CabinHalf * 2f, "metal", dark, "floor");
            add(DeckU + CabinHalf - 0.08f, DeckY + 1.2f, 0f, 0.16f, 2.4f, CabinHalf * 2f, "metal", yellow, "wall");
            add(DeckU, DeckY + 2.5f, 0f, CabinHalf * 2f + 0.4f, 0.2f, CabinHalf * 2f + 0.4f, "metal", yellow, "roof");
            foreach (float s in new[] { -1f, 1f })
                add(DeckU - CabinHalf + 0.08f, DeckY + 1.2f, s * (CabinHalf - 0.08f), 0.16f, 2.4f, 0.16f, "metal", yellow, "wall");

            // Lan can: một thanh đặc ngang ngực, người không lọt qua, đạn đi trên dưới được.
            void RailV(float u, float v0, float v1) => add(u, DeckY + RailY, (v0 + v1) * 0.5f, 0.08f, 0.1f, v1 - v0, "metal", yellow, "prop");
            void RailU(float v, float u0, float u1) => add((u0 + u1) * 0.5f, DeckY + RailY, v, u1 - u0, 0.1f, 0.08f, "metal", yellow, "prop");
            float l = DeckU - DeckHalfU, r = DeckU + DeckHalfU, mouth = StairV - StairWidth * 0.5f;
            RailV(r, -mouth, -CabinHalf);
            RailV(r, CabinHalf, DeckHalfV);
            RailV(l, -DeckHalfV, -CabinHalf);
            RailV(l, CabinHalf, mouth);
            RailU(-DeckHalfV, l, r);
            RailU(DeckHalfV, l, r);
            RailV(DeckU - CabinHalf, -CabinHalf, CabinHalf);
            foreach (float v in new[] { -CabinHalf, CabinHalf })
            {
                RailU(v, DeckU - CabinHalf, l);
                RailU(v, r, DeckU + CabinHalf);
            }

            foreach (int side in new[] { -1, 1 })
                for (int i = 0; i < StairSteps; i++)
                {
                    Vector3 s = StairStep(side, i);
                    add(s.x, s.y - StairRise * 0.5f, s.z, StairRun + 0.04f, StairRise, StairWidth, "metal", dark, "floor");
                }
        }

        /// <summary>Dựng hình lên đúng khối của bảng trong placements (như AirfieldLayout). Trả false nếu dữ liệu chưa có bến.</summary>
        public static bool Place(Transform parent, string mapId, BoxPlacement[] boxes, bool[] propPlaced, LoadedMap loaded,
            IReadOnlyDictionary<string, Material> surfaceMaterials = null)
        {
            if (mapId != MapId || boxes == null) return false;
            var owned = new List<int>();
            AirfieldLayout.Match(boxes, SiteX, SiteZ, 0f, Boxes, owned, new List<int>());
            // shortcut: bảng và dữ liệu lệch quá nửa thì coi như bản đồ cũ, giữ khối trơn.
            if (owned.Count * 2 < Boxes.Count) return false;

            var holder = new GameObject("HarbourStructure").transform;
            holder.SetParent(parent, false);
            holder.localPosition = AirfieldMeshBuilder.ContentToUnity(SiteX, AirfieldLayout.GroundY, SiteZ);
            GameObject visual = HarbourMeshes.Build(holder, loaded, surfaceMaterials);
            // Sân để ngoài phần gắn phá huỷ: vỡ tường không được làm mất nền.
            HarbourYard.Build(holder, loaded, surfaceMaterials);
            holder.gameObject.AddComponent<AirfieldStructure>().Bind(loaded, boxes, owned, new List<int>(), visual, null);
            foreach (int i in owned) propPlaced[i] = true;
            return true;
        }
    }
}
