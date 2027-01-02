using System.Collections.Generic;
using UnityEngine;

namespace TenTides.Map.Airfield
{
    /// <summary>
    /// Đài chỉ huy sân bay 3 tầng cao 12 m (cột ăng-ten vươn tới 15,2 m): cầu thang trong nhà hai vế (bậc ≤ 0,30 m),
    /// phòng kính tám mặt ở đỉnh có bàn điều khiển, màn hình và ghế; ban công lan can ống thép; tường ngoài có khung kính,
    /// mái hắt, gờ tầng, ống thoát nước, hộp điện và cửa vào có mái che.
    /// </summary>
    public static class AirfieldControlTower
    {
        public const float BaseSize = 9.0f;
        public const float BalconySize = 10.4f;
        public const float GroundFloorTop = 0.08f;
        public const float FloorHeight = 3.8f;
        public const float CabHeight = 4.4f;
        public const float TotalHeight = 12.0f;
        public const float AntennaTopY = 15.2f;
        public const float DoorWidth = 1.8f;
        public const float DoorHeight = 2.5f;
        public const float BalconyDoorWidth = 1.6f;
        public const float BalconyDoorHeight = 2.35f;
        public const float StepRise = FloorHeight / StepsPerFlight; // 0,3167 m <= 0,35 m
        public const int StepsPerFlight = 12;
        public const int MaxTriangles = 9000;

        private const float WallThick = 0.35f;
        private const float SlabThick = 0.25f;
        private const float WallOverlap = 0.05f; // ăn vào sàn trên để không hở khe sáng do shadow bias
        private const float StepTread = 0.39f;
        private const float StairWidth = 1.5f;
        private const float Flight1X = -2.9f;
        private const float Flight2X = -1.2f;
        private const float StairZ0 = -2.22f;
        private const float StairZ1 = StairZ0 + StepsPerFlight * StepTread; // +2,46 m
        private const float CabApothem = 3.4f;
        private const float ParapetH = 1.05f;
        private const float FrontDoorCenterX = 1.0f;
        private const float FrontWinCenterX = -2.3f;
        private const float FrontWinWidth = 2.0f;

        private static readonly BoxPlacement[] CachedBoxes = BuildBoxes();
        public static IReadOnlyList<BoxPlacement> Boxes => CachedBoxes;

        private static BoxPlacement[] BuildBoxes()
        {
            var list = new List<BoxPlacement>(128);
            const string conc = "concrete";
            const string metal = "metal";
            const string wood = "wood";
            const string wallTint = "#a6a194";
            const string slabTint = "#8c887d";
            const string trimTint = "#484f4a";
            const string deskTint = "#6a5239";

            // Sàn trệt phủ kín lòng nhà và hiên cửa, cao hơn mặt đất 0,08 m.
            list.Add(AirfieldMeshBuilder.Box(0f, -0.11f, 0f, BaseSize + 0.6f, 0.38f, BaseSize + 0.6f, conc, slabTint, part: "base"));
            list.Add(AirfieldMeshBuilder.Box(FrontDoorCenterX, -0.11f, -5.175f, 2.6f, 0.38f, 0.75f, conc, slabTint, part: "base"));
            // Mái che cửa chính (tạo va chạm và che mưa nắng).
            list.Add(AirfieldMeshBuilder.Box(FrontDoorCenterX, 2.86f, -5.05f, 2.6f, 0.12f, 1.15f, metal, trimTint, part: "canopy"));

            // Tầng 1 (0..3,8 m) và tầng 2 (3,8..7,6 m): tường có cửa sổ bắn được; tầng 1 chừa cửa chính 1,8 × 2,5 m ở -Z.
            for (int f = 0; f < 2; f++)
            {
                float y0 = f * FloorHeight;
                float wallH = FloorHeight - SlabThick + WallOverlap;
                AddStoryWalls(list, y0, wallH, f == 0, conc, wallTint);
                float stairStartY = f == 0 ? GroundFloorTop : y0;
                float stairRise = (FloorHeight - (f == 0 ? GroundFloorTop : 0f)) / StepsPerFlight;
                AddStairFlight(list, f == 0 ? Flight1X : Flight2X, stairStartY, stairRise, f == 0, conc, slabTint);
            }

            // Sàn tầng 2 (y = 3,55..3,80): chừa ô cầu thang 1 (x in [-3,75..-2,05], z in [-2,30..2,46]).
            AddFloorWithHole(list, FloorHeight, BaseSize, -3.75f, -2.05f, -2.30f, 2.46f, conc, slabTint);

            // Sàn tầng 3 + ban công (10,4 × 10,4 m, y = 7,35..7,60): chừa ô cầu thang 2 (x in [-2,05..-0,35], z in [-2,22..2,55]).
            AddFloorWithHole(list, FloorHeight * 2f, BalconySize, -2.05f, -0.35f, -2.22f, 2.55f, conc, slabTint);

            // Lan can hố thang trên tầng 3 (3 cạnh, chừa -Z để bước ra sàn phòng kính).
            float cabY = FloorHeight * 2f;
            list.Add(AirfieldMeshBuilder.Box(-2.05f, cabY + 0.5f, 0.165f, 0.12f, 1.0f, 4.77f, metal, trimTint, part: "railing"));
            list.Add(AirfieldMeshBuilder.Box(-0.35f, cabY + 0.5f, 0.165f, 0.12f, 1.0f, 4.77f, metal, trimTint, part: "railing"));
            list.Add(AirfieldMeshBuilder.Box(-1.2f, cabY + 0.5f, 2.55f, 1.7f, 1.0f, 0.12f, metal, trimTint, part: "railing"));

            // Khối va chạm lan can ban công bao quanh (cao 1,05 m; phần hình vẽ là ống thép hở, không vẽ tường kín).
            float bHalf = BalconySize * 0.5f - 0.12f;
            list.Add(AirfieldMeshBuilder.Box(0f, cabY + ParapetH * 0.5f, -bHalf, BalconySize, ParapetH, 0.22f, metal, trimTint, part: "railing"));
            list.Add(AirfieldMeshBuilder.Box(0f, cabY + ParapetH * 0.5f, bHalf, BalconySize, ParapetH, 0.22f, metal, trimTint, part: "railing"));
            list.Add(AirfieldMeshBuilder.Box(-bHalf, cabY + ParapetH * 0.5f, 0f, 0.22f, ParapetH, BalconySize - 0.44f, metal, trimTint, part: "railing"));
            list.Add(AirfieldMeshBuilder.Box(bHalf, cabY + ParapetH * 0.5f, 0f, 0.22f, ParapetH, BalconySize - 0.44f, metal, trimTint, part: "railing"));

            // Phòng kính tám mặt ở đỉnh (y = 7,6..12,0 m): 8 cạnh chắn ngang hông cao 1,05 m (chừa cửa ra ban công ở cạnh +X),
            // trụ góc thép và mái tám mặt (y = 10,65..12,0 m).
            float sideLen = 2f * CabApothem * Mathf.Tan(Mathf.PI / 8f);
            for (int k = 0; k < 8; k++)
            {
                float a = k * Mathf.PI / 4f;
                float cx = Mathf.Sin(a) * CabApothem;
                float cz = Mathf.Cos(a) * CabApothem;
                if (k == 2)
                {
                    float segW = (sideLen - BalconyDoorWidth) * 0.5f;
                    if (segW > 0.15f)
                    {
                        float off = (BalconyDoorWidth + segW) * 0.5f;
                        list.Add(AirfieldMeshBuilder.Box(cx, cabY + ParapetH * 0.5f, cz - off, segW, ParapetH, 0.24f, conc, wallTint, rot: a, part: "wall"));
                        list.Add(AirfieldMeshBuilder.Box(cx, cabY + ParapetH * 0.5f, cz + off, segW, ParapetH, 0.24f, conc, wallTint, rot: a, part: "wall"));
                    }
                    list.Add(AirfieldMeshBuilder.Box(cx, cabY + BalconyDoorHeight + 0.35f, cz, BalconyDoorWidth, 0.7f, 0.24f, metal, trimTint, rot: a, part: "wall"));
                }
                else
                {
                    list.Add(AirfieldMeshBuilder.Box(cx, cabY + ParapetH * 0.5f, cz, sideLen + 0.14f, ParapetH, 0.24f, conc, wallTint, rot: a, part: "wall"));
                }

                float pa = a + Mathf.PI / 8f;
                float pr = CabApothem / Mathf.Cos(Mathf.PI / 8f);
                list.Add(AirfieldMeshBuilder.Box(Mathf.Sin(pa) * pr, cabY + 2.05f, Mathf.Cos(pa) * pr, 0.24f, 2.1f, 0.24f, metal, trimTint, rot: pa, part: "wall"));
            }

            // Mái phòng tám mặt (2 hộp xoay 45° tạo hình bát giác, đỉnh ở y = 12,0 m).
            float roofY = 11.325f;
            float roofH = 1.35f;
            float roofW = 7.85f;
            list.Add(AirfieldMeshBuilder.Box(0f, roofY, 0f, roofW, roofH, roofW, metal, trimTint, rot: 0f, part: "roof"));
            list.Add(AirfieldMeshBuilder.Box(0f, roofY, 0f, roofW, roofH, roofW, metal, trimTint, rot: Mathf.PI * 0.25f, part: "roof"));

            // Bàn điều khiển + 2 ghế trực ban bên trong phòng kính (cạnh -Z, chừa lối đi >= 0,94 m cạnh hố thang).
            list.Add(AirfieldMeshBuilder.Box(1.30f, cabY + 0.48f, -2.65f, 1.30f, 0.96f, 0.65f, wood, deskTint, part: "prop"));
            list.Add(AirfieldMeshBuilder.Box(1.62f, cabY + 0.42f, -2.02f, 0.52f, 0.84f, 0.52f, wood, deskTint, part: "prop"));
            list.Add(AirfieldMeshBuilder.Box(0.98f, cabY + 0.42f, -2.02f, 0.52f, 0.84f, 0.52f, wood, deskTint, part: "prop"));

            return list.ToArray();
        }

        private static void AddStoryWalls(List<BoxPlacement> list, float y0, float wallH, bool isGroundFloor, string mat, string tint)
        {
            float half = BaseSize * 0.5f - WallThick * 0.5f;
            float baseFloor = isGroundFloor ? GroundFloorTop : 0f;
            float sillH = 1.0f + baseFloor;
            float winTop = 2.4f + baseFloor;
            float lintelH = wallH - winTop;
            float lintelY = y0 + winTop + lintelH * 0.5f;

            // Tường trước (-Z): tầng trệt có cửa chính 1,8 × 2,5 m tại x = +1,0 và cửa sổ bên trái x = -2,3.
            if (isGroundFloor)
            {
                float dL = FrontDoorCenterX - DoorWidth * 0.5f;   // +0,1
                float dR = FrontDoorCenterX + DoorWidth * 0.5f;   // +1,9
                float wL = FrontWinCenterX - FrontWinWidth * 0.5f; // -3,3
                float wR = FrontWinCenterX + FrontWinWidth * 0.5f; // -1,3
                float doorTop = GroundFloorTop + DoorHeight;       // 2,58

                list.Add(AirfieldMeshBuilder.Box((-BaseSize * 0.5f + wL) * 0.5f, y0 + wallH * 0.5f, -half, wL + BaseSize * 0.5f, wallH, WallThick, mat, tint, part: "wall"));
                list.Add(AirfieldMeshBuilder.Box((wR + dL) * 0.5f, y0 + wallH * 0.5f, -half, dL - wR, wallH, WallThick, mat, tint, part: "wall"));
                list.Add(AirfieldMeshBuilder.Box((dR + BaseSize * 0.5f) * 0.5f, y0 + wallH * 0.5f, -half, BaseSize * 0.5f - dR, wallH, WallThick, mat, tint, part: "wall"));

                list.Add(AirfieldMeshBuilder.Box(FrontWinCenterX, y0 + sillH * 0.5f, -half, FrontWinWidth, sillH, WallThick, mat, tint, part: "wall"));
                list.Add(AirfieldMeshBuilder.Box(FrontWinCenterX, lintelY, -half, FrontWinWidth, lintelH, WallThick, mat, tint, part: "wall"));
                list.Add(AirfieldMeshBuilder.Box(FrontDoorCenterX, y0 + doorTop + (wallH - doorTop) * 0.5f, -half, DoorWidth, wallH - doorTop, WallThick, mat, tint, part: "wall"));
            }
            else
            {
                list.Add(AirfieldMeshBuilder.Box(-3.25f, y0 + wallH * 0.5f, -half, 2.5f, wallH, WallThick, mat, tint, part: "wall"));
                list.Add(AirfieldMeshBuilder.Box(3.25f, y0 + wallH * 0.5f, -half, 2.5f, wallH, WallThick, mat, tint, part: "wall"));
                list.Add(AirfieldMeshBuilder.Box(0f, y0 + sillH * 0.5f, -half, 4.0f, sillH, WallThick, mat, tint, part: "wall"));
                list.Add(AirfieldMeshBuilder.Box(0f, lintelY, -half, 4.0f, lintelH, WallThick, mat, tint, part: "wall"));
            }

            // Tường sau (+Z): trụ góc + cửa sổ rộng ở giữa.
            list.Add(AirfieldMeshBuilder.Box(-3.25f, y0 + wallH * 0.5f, half, 2.5f, wallH, WallThick, mat, tint, part: "wall"));
            list.Add(AirfieldMeshBuilder.Box(3.25f, y0 + wallH * 0.5f, half, 2.5f, wallH, WallThick, mat, tint, part: "wall"));
            list.Add(AirfieldMeshBuilder.Box(0f, y0 + sillH * 0.5f, half, 4.0f, sillH, WallThick, mat, tint, part: "wall"));
            list.Add(AirfieldMeshBuilder.Box(0f, lintelY, half, 4.0f, lintelH, WallThick, mat, tint, part: "wall"));

            // Hai tường bên (-X, +X): tầng 2 cạnh buồng cầu thang (-X content = +X Unity) nâng bệ lên 1,22 m để không lộ khe trời.
            float sideLen = BaseSize - WallThick * 2f;
            float pierD = (sideLen - 3.6f) * 0.5f;
            float pierOff = (3.6f + pierD) * 0.5f;
            for (int s = -1; s <= 1; s += 2)
            {
                float sx = s * half;
                float sideSill = (!isGroundFloor && s < 0) ? 1.22f : sillH;
                list.Add(AirfieldMeshBuilder.Box(sx, y0 + wallH * 0.5f, -pierOff, WallThick, wallH, pierD, mat, tint, part: "wall"));
                list.Add(AirfieldMeshBuilder.Box(sx, y0 + wallH * 0.5f, pierOff, WallThick, wallH, pierD, mat, tint, part: "wall"));
                list.Add(AirfieldMeshBuilder.Box(sx, y0 + sideSill * 0.5f, 0f, WallThick, sideSill, 3.6f, mat, tint, part: "wall"));
                list.Add(AirfieldMeshBuilder.Box(sx, lintelY, 0f, WallThick, lintelH, 3.6f, mat, tint, part: "wall"));
            }
        }

        private static void AddStairFlight(
            List<BoxPlacement> list, float cx, float startY, float rise, bool towardPosZ, string mat, string tint)
        {
            for (int i = 0; i < StepsPerFlight; i++)
            {
                float z = towardPosZ
                    ? StairZ0 + (i + 0.5f) * StepTread
                    : StairZ1 - (i + 0.5f) * StepTread;
                float y = startY + (i + 0.5f) * rise;
                list.Add(AirfieldMeshBuilder.Box(cx, y, z, StairWidth, rise, StepTread + 0.04f, mat, tint, part: "floor"));
            }
        }

        private static void AddFloorWithHole(
            List<BoxPlacement> list, float topY, float size,
            float hx0, float hx1, float hz0, float hz1, string mat, string tint)
        {
            float half = size * 0.5f;
            float cy = topY - SlabThick * 0.5f;
            if (hx0 > -half + 0.05f)
                list.Add(AirfieldMeshBuilder.Box((-half + hx0) * 0.5f, cy, 0f, hx0 + half, SlabThick, size, mat, tint, part: "floor"));
            if (hx1 < half - 0.05f)
                list.Add(AirfieldMeshBuilder.Box((hx1 + half) * 0.5f, cy, 0f, half - hx1, SlabThick, size, mat, tint, part: "floor"));
            float midW = hx1 - hx0;
            float midX = (hx0 + hx1) * 0.5f;
            if (hz0 > -half + 0.05f)
                list.Add(AirfieldMeshBuilder.Box(midX, cy, (-half + hz0) * 0.5f, midW, SlabThick, hz0 + half, mat, tint, part: "floor"));
            if (hz1 < half - 0.05f)
                list.Add(AirfieldMeshBuilder.Box(midX, cy, (hz1 + half) * 0.5f, midW, SlabThick, half - hz1, mat, tint, part: "floor"));
        }

        public static GameObject Build(
            Transform parent,
            IReadOnlyDictionary<string, Material> surfaceMaterials = null,
            LoadedMap loaded = null,
            bool withColliders = false)
        {
            var mats = new AirfieldMaterials(AirfieldMaterials.Wrap(surfaceMaterials), loaded);
            int layer = parent != null ? parent.gameObject.layer : 0;

            var root = new GameObject("AirfieldControlTower");
            root.layer = layer;
            if (parent != null) root.transform.SetParent(parent, false);

            var mb = new AirfieldMeshBuilder();
            int concSlot = mb.AddSlot(mats.Surface("concrete", "#a39e91"));
            int metalSlot = mb.AddSlot(mats.Surface("metal", "#484f4a"));
            int woodSlot = mb.AddSlot(mats.Surface("wood", "#6a5239"));
            int glassSlot = mb.AddSlot(mats.Glass());

            for (int i = 0; i < CachedBoxes.Length; i++)
            {
                BoxPlacement b = CachedBoxes[i];
                if (b.part == "roof" || b.part == "railing" || b.part == "canopy" || b.part == "prop") continue;
                int slot = b.mat == "metal" ? metalSlot : b.mat == "wood" ? woodSlot : concSlot;
                mb.AddContentBox(slot, b, (i * 0.19f) % 1f);
            }

            BuildTowerExtras(mb, concSlot, metalSlot, woodSlot, glassSlot);
            mb.Emit(root.transform, "ControlTowerMesh", loaded, layer);
            if (withColliders) AirfieldMeshBuilder.CreateColliders(root.transform, CachedBoxes, layer);
            return root;
        }

        private static void BuildTowerExtras(
            AirfieldMeshBuilder mb, int concSlot, int metalSlot, int woodSlot, int glassSlot)
        {
            int concKind = MapLoader.WeatherKind("concrete");
            int metalKind = MapLoader.WeatherKind("metal");
            int woodKind = MapLoader.WeatherKind("wood");
            float cabY = FloorHeight * 2f;

            // 1. Gờ tầng chạy quanh 4 mặt tường ngoài (chân tường, sàn tầng 2, dưới ban công tầng 3) + dầm trần bịt kín buồng thang.
            AddBeltCourse(mb, concSlot, concKind, 0.20f, BaseSize + 0.20f, 0.24f, 0.14f);
            AddBeltCourse(mb, concSlot, concKind, FloorHeight - 0.12f, BaseSize + 0.26f, 0.26f, 0.21f);
            AddBeltCourse(mb, concSlot, concKind, cabY - 0.16f, BaseSize + 0.30f, 0.24f, 0.28f);
            // Dầm viền trần tầng 1 sát buồng cầu thang (chồng nhẹ lên mép tường-trần, tránh lọt khe sáng).
            mb.AddBox(concSlot, new Vector3(4.06f, FloorHeight - 0.26f, 0f), new Vector3(0.24f, 0.18f, BaseSize - 0.7f), Quaternion.identity, concKind, 0.18f);
            mb.AddBox(concSlot, new Vector3(2.90f, FloorHeight - 0.26f, 2.46f), new Vector3(1.85f, 0.18f, 0.18f), Quaternion.identity, concKind, 0.22f);
            mb.AddBox(concSlot, new Vector3(2.90f, FloorHeight - 0.26f, -2.30f), new Vector3(1.85f, 0.18f, 0.18f), Quaternion.identity, concKind, 0.24f);

            // 2. Thanh chống chéo dưới ban công.
            for (int i = -1; i <= 1; i += 2)
            {
                for (int s = -1; s <= 1; s += 2)
                {
                    mb.AddBeam(metalSlot, new Vector3(i * 4.4f, cabY - 1.3f, s * 3.0f), new Vector3(i * 5.05f, cabY - 0.18f, s * 3.0f), 0.14f, 0.14f, metalKind, 0.25f);
                    mb.AddBeam(metalSlot, new Vector3(s * 3.0f, cabY - 1.3f, i * 4.4f), new Vector3(s * 3.0f, cabY - 0.18f, i * 5.05f), 0.14f, 0.14f, metalKind, 0.45f);
                }
            }

            // 3. Cửa sổ tầng 1–2: khung thép, đố chia ô, kính mờ, bệ cửa và mái hắt che nắng.
            float wallOut = BaseSize * 0.5f;
            // Tầng 1: mặt trước bên trái (Unity x = +2,3, z = -4,5), mặt sau (+Z), mặt trái/phải (±X).
            AddFramedWindow(mb, concSlot, metalSlot, glassSlot, new Vector3(-FrontWinCenterX, 1.08f, -wallOut), Vector3.back, FrontWinWidth, 1.40f, 1, concKind, metalKind);
            AddFramedWindow(mb, concSlot, metalSlot, glassSlot, new Vector3(0f, 1.08f, wallOut), Vector3.forward, 4.0f, 1.40f, 2, concKind, metalKind);
            AddFramedWindow(mb, concSlot, metalSlot, glassSlot, new Vector3(-wallOut, 1.08f, 0f), Vector3.left, 3.6f, 1.40f, 2, concKind, metalKind);
            AddFramedWindow(mb, concSlot, metalSlot, glassSlot, new Vector3(wallOut, 1.08f, 0f), Vector3.right, 3.6f, 1.40f, 2, concKind, metalKind);

            // Tầng 2: đủ 4 mặt (mặt +X Unity cạnh buồng thang có bệ 1,22 m -> cao 1,26 m).
            AddFramedWindow(mb, concSlot, metalSlot, glassSlot, new Vector3(0f, FloorHeight + 1.00f, -wallOut), Vector3.back, 4.0f, 1.40f, 2, concKind, metalKind);
            AddFramedWindow(mb, concSlot, metalSlot, glassSlot, new Vector3(0f, FloorHeight + 1.00f, wallOut), Vector3.forward, 4.0f, 1.40f, 2, concKind, metalKind);
            AddFramedWindow(mb, concSlot, metalSlot, glassSlot, new Vector3(-wallOut, FloorHeight + 1.00f, 0f), Vector3.left, 3.6f, 1.40f, 2, concKind, metalKind);
            AddFramedWindow(mb, concSlot, metalSlot, glassSlot, new Vector3(wallOut, FloorHeight + 1.22f, 0f), Vector3.right, 3.6f, 1.18f, 2, concKind, metalKind);

            // 4. Cửa chính: khung thép nổi, cánh cửa thép mở áp sang bên, và mái che xiên có thanh giằng.
            float doorUx = -FrontDoorCenterX;
            float doorTop = GroundFloorTop + DoorHeight;
            mb.AddBox(metalSlot, new Vector3(doorUx - DoorWidth * 0.5f - 0.05f, (GroundFloorTop + doorTop) * 0.5f, -4.42f), new Vector3(0.11f, DoorHeight, 0.42f), Quaternion.identity, metalKind, 0.12f);
            mb.AddBox(metalSlot, new Vector3(doorUx + DoorWidth * 0.5f + 0.05f, (GroundFloorTop + doorTop) * 0.5f, -4.42f), new Vector3(0.11f, DoorHeight, 0.42f), Quaternion.identity, metalKind, 0.12f);
            mb.AddBox(metalSlot, new Vector3(doorUx, doorTop + 0.06f, -4.42f), new Vector3(DoorWidth + 0.22f, 0.12f, 0.44f), Quaternion.identity, metalKind, 0.16f);
            // Cánh cửa mở hẳn sang trái (-X Unity, không chắn lối 1,8 m).
            mb.AddBox(metalSlot, new Vector3(doorUx - DoorWidth * 0.5f - 0.14f, GroundFloorTop + 1.22f, -4.96f), new Vector3(0.08f, DoorHeight - 0.08f, 0.92f), Quaternion.Euler(0f, 12f, 0f), metalKind, 0.29f);
            // Mái che cửa chính + 2 thanh giằng thép chéo.
            mb.AddBox(metalSlot, new Vector3(doorUx, 2.86f, -5.06f), new Vector3(2.65f, 0.09f, 1.15f), Quaternion.Euler(7f, 0f, 0f), metalKind, 0.34f);
            mb.AddBox(concSlot, new Vector3(doorUx, 2.91f, -5.60f), new Vector3(2.68f, 0.10f, 0.08f), Quaternion.identity, concKind, 0.36f);
            for (int s = -1; s <= 1; s += 2)
                mb.AddBeam(metalSlot, new Vector3(doorUx + s * 1.15f, 3.44f, -4.52f), new Vector3(doorUx + s * 1.15f, 2.82f, -5.50f), 0.045f, 0.045f, metalKind, 0.39f);

            // 5. Ống thoát nước đứng ở 4 góc + phễu thu + đai giữ tường + hộp điện ngoài tường.
            float pipeOff = wallOut + 0.08f;
            float pipeZ = 4.18f;
            for (int sx = -1; sx <= 1; sx += 2)
            {
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    float px = sx * pipeOff;
                    float pz = sz * pipeZ;
                    mb.AddCylinder(metalSlot, new Vector3(px, 0.22f, pz), 0.06f, 0.06f, cabY - 0.38f, 8, metalKind, 0.42f);
                    mb.AddBox(metalSlot, new Vector3(px, cabY - 0.22f, pz), new Vector3(0.20f, 0.22f, 0.20f), Quaternion.identity, metalKind, 0.44f);
                    mb.AddBox(metalSlot, new Vector3(px + sx * 0.04f, 0.18f, pz), new Vector3(0.22f, 0.10f, 0.12f), Quaternion.Euler(0f, 0f, -sx * 22f), metalKind, 0.46f);
                    for (int c = 1; c <= 4; c++)
                        mb.AddBox(metalSlot, new Vector3(px - sx * 0.04f, c * 1.65f, pz), new Vector3(0.14f, 0.06f, 0.16f), Quaternion.identity, metalKind, 0.48f);
                }
            }

            // Hộp điện mặt trước (cạnh cửa vào) và mặt bên phải (-X Unity) kèm ống gen lên trần.
            AddElectricalBox(mb, metalSlot, new Vector3(0.35f, 1.52f, -wallOut - 0.09f), Vector3.back, 0.56f, 0.74f, metalKind);
            AddElectricalBox(mb, metalSlot, new Vector3(-wallOut - 0.08f, 1.48f, -2.85f), Vector3.left, 0.46f, 0.58f, metalKind);

            // 6. Lan can ban công bằng ống thép (3 thanh ngang + cột đứng + gờ chân thấp) + lan can hố thang.
            AddTubularRailing(mb, concSlot, metalSlot, concKind, metalKind, cabY, BalconySize * 0.5f - 0.12f);
            AddStairwellRailing(mb, metalSlot, metalKind, cabY);

            // 7. Phòng kính tám mặt ở đỉnh: kính nghiêng 7°, cửa ban công, bàn điều khiển có màn hình và 2 ghế.
            float sideHalf = CabApothem * Mathf.Tan(Mathf.PI / 8f);
            float winBotY = cabY + ParapetH;
            float winTopY = cabY + 3.05f;
            float botOut = CabApothem - 0.05f;
            float topOut = CabApothem + 0.24f;

            for (int k = 0; k < 8; k++)
            {
                float a = k * Mathf.PI / 4f;
                Vector3 fwd = new Vector3(-Mathf.Sin(a), 0f, Mathf.Cos(a));
                Vector3 right = new Vector3(fwd.z, 0f, -fwd.x);
                if (k == 2)
                {
                    Vector3 bL = fwd * botOut - right * (BalconyDoorWidth * 0.5f);
                    Vector3 bR = fwd * botOut + right * (BalconyDoorWidth * 0.5f);
                    Vector3 tL = fwd * topOut - right * (BalconyDoorWidth * 0.5f);
                    Vector3 tR = fwd * topOut + right * (BalconyDoorWidth * 0.5f);
                    mb.AddQuad(glassSlot, bL + Vector3.up * (cabY + BalconyDoorHeight), tL + Vector3.up * winTopY,
                        tR + Vector3.up * winTopY, bR + Vector3.up * (cabY + BalconyDoorHeight), 0, 0.1f, doubleSided: true);
                }
                else
                {
                    Vector3 bL = fwd * botOut - right * (sideHalf - 0.06f);
                    Vector3 bR = fwd * botOut + right * (sideHalf - 0.06f);
                    Vector3 tL = fwd * topOut - right * (sideHalf - 0.06f);
                    Vector3 tR = fwd * topOut + right * (sideHalf - 0.06f);
                    mb.AddQuad(glassSlot, bL + Vector3.up * winBotY, tL + Vector3.up * winTopY,
                        tR + Vector3.up * winTopY, bR + Vector3.up * winBotY, 0, (k * 0.17f) % 1f, doubleSided: true);
                    mb.AddBeam(metalSlot, tL + Vector3.up * winTopY, tR + Vector3.up * winTopY, 0.12f, 0.12f, metalKind, 0.6f);
                }
            }

            AddCabConsoleAndChairs(mb, metalSlot, woodSlot, glassSlot, metalKind, woodKind, cabY);

            // 8. Mái tám mặt + cột ăng-ten (12,0..15,2 m).
            float roofR = 4.35f;
            float roofBotY = cabY + 3.05f;
            mb.AddCylinder(metalSlot, new Vector3(0f, roofBotY, 0f), roofR, roofR * 0.90f, 0.55f, 8, metalKind, 0.22f);
            mb.AddCylinder(concSlot, new Vector3(0f, roofBotY + 0.55f, 0f), roofR * 0.88f, roofR * 0.82f, 0.80f, 8, concKind, 0.34f);

            mb.AddCylinder(metalSlot, new Vector3(0f, TotalHeight, 0f), 0.12f, 0.05f, AntennaTopY - TotalHeight, 8, metalKind, 0.77f);
            mb.AddBox(metalSlot, new Vector3(0f, TotalHeight + 2.2f, 0f), new Vector3(2.2f, 0.08f, 0.08f), Quaternion.identity, metalKind, 0.81f);
            mb.AddBox(metalSlot, new Vector3(0f, TotalHeight + 1.3f, 0f), new Vector3(0.08f, 0.08f, 1.4f), Quaternion.identity, metalKind, 0.83f);
            mb.AddBox(metalSlot, new Vector3(0f, TotalHeight + 2.8f, 0f), new Vector3(0.9f, 0.28f, 0.12f), Quaternion.Euler(0f, 25f, 0f), metalKind, 0.89f);
        }

        private static void AddBeltCourse(
            AirfieldMeshBuilder mb, int concSlot, int concKind, float y, float outerSize, float height, float seed)
        {
            float band = 0.20f;
            float off = outerSize * 0.5f - band * 0.5f;
            mb.AddBox(concSlot, new Vector3(0f, y, -off), new Vector3(outerSize, height, band), Quaternion.identity, concKind, seed);
            mb.AddBox(concSlot, new Vector3(0f, y, off), new Vector3(outerSize, height, band), Quaternion.identity, concKind, seed + 0.05f);
            mb.AddBox(concSlot, new Vector3(-off, y, 0f), new Vector3(band, height, outerSize - band * 2f), Quaternion.identity, concKind, seed + 0.10f);
            mb.AddBox(concSlot, new Vector3(off, y, 0f), new Vector3(band, height, outerSize - band * 2f), Quaternion.identity, concKind, seed + 0.15f);
        }

        private static void AddFramedWindow(
            AirfieldMeshBuilder mb, int concSlot, int metalSlot, int glassSlot,
            Vector3 sillCenterOut, Vector3 outwardNormal, float winW, float winH, int vertMullions,
            int concKind, int metalKind)
        {
            Vector3 right = Vector3.Cross(Vector3.up, outwardNormal).normalized;
            Quaternion rot = Quaternion.LookRotation(outwardNormal, Vector3.up);
            Vector3 wallMid = sillCenterOut - outwardNormal * (WallThick * 0.5f) + Vector3.up * (winH * 0.5f);

            // Khung thép 4 cạnh nổi nhẹ ra ngoài và vào trong.
            float frameD = WallThick + 0.08f;
            mb.AddBox(metalSlot, wallMid + Vector3.up * (winH * 0.5f - 0.035f), new Vector3(winW, 0.07f, frameD), rot, metalKind, 0.21f);
            mb.AddBox(metalSlot, wallMid - Vector3.up * (winH * 0.5f - 0.035f), new Vector3(winW, 0.07f, frameD), rot, metalKind, 0.23f);
            for (int s = -1; s <= 1; s += 2)
                mb.AddBox(metalSlot, wallMid + right * (s * (winW * 0.5f - 0.035f)), new Vector3(0.07f, winH - 0.08f, frameD), rot, metalKind, 0.25f);

            // Đố dọc + đố ngang.
            for (int m = 1; m <= vertMullions; m++)
            {
                float x = Mathf.Lerp(-winW * 0.5f, winW * 0.5f, m / (float)(vertMullions + 1));
                mb.AddBox(metalSlot, wallMid + right * x, new Vector3(0.055f, winH - 0.10f, 0.09f), rot, metalKind, 0.31f);
            }
            mb.AddBox(metalSlot, wallMid + Vector3.up * (winH * 0.18f), new Vector3(winW - 0.10f, 0.045f, 0.08f), rot, metalKind, 0.33f);

            // Kính mờ ở giữa khung.
            Vector3 bL = wallMid - right * (winW * 0.5f - 0.05f) - Vector3.up * (winH * 0.5f - 0.05f);
            Vector3 bR = wallMid + right * (winW * 0.5f - 0.05f) - Vector3.up * (winH * 0.5f - 0.05f);
            Vector3 tL = bL + Vector3.up * (winH - 0.10f);
            Vector3 tR = bR + Vector3.up * (winH - 0.10f);
            mb.AddQuad(glassSlot, bL, tL, tR, bR, 0, 0.15f, doubleSided: true);

            // Bệ cửa sổ nhô ra ngoài + mái hắt che nắng có 2 tay đỡ.
            mb.AddBox(concSlot, sillCenterOut + outwardNormal * 0.04f, new Vector3(winW + 0.22f, 0.10f, 0.20f), rot, concKind, 0.41f);
            Vector3 hoodCenter = sillCenterOut + Vector3.up * (winH + 0.08f) + outwardNormal * 0.24f;
            mb.AddBox(concSlot, hoodCenter, new Vector3(winW + 0.36f, 0.10f, 0.52f), rot * Quaternion.Euler(6f, 0f, 0f), concKind, 0.47f);
            for (int s = -1; s <= 1; s += 2)
            {
                Vector3 brPos = sillCenterOut + right * (s * (winW * 0.5f - 0.06f)) + Vector3.up * (winH - 0.06f) + outwardNormal * 0.16f;
                mb.AddBox(metalSlot, brPos, new Vector3(0.06f, 0.22f, 0.32f), rot, metalKind, 0.51f);
            }
        }

        private static void AddElectricalBox(
            AirfieldMeshBuilder mb, int metalSlot, Vector3 center, Vector3 outwardNormal, float w, float h, int metalKind)
        {
            Quaternion rot = Quaternion.LookRotation(outwardNormal, Vector3.up);
            mb.AddBox(metalSlot, center, new Vector3(w, h, 0.16f), rot, metalKind, 0.61f);
            mb.AddBox(metalSlot, center + outwardNormal * 0.09f, new Vector3(w - 0.08f, h - 0.08f, 0.03f), rot, metalKind, 0.65f);
            Vector3 right = Vector3.Cross(Vector3.up, outwardNormal).normalized;
            mb.AddBox(metalSlot, center + outwardNormal * 0.11f + right * (w * 0.32f), new Vector3(0.03f, 0.14f, 0.03f), rot, metalKind, 0.69f);
            mb.AddCylinder(metalSlot, center + Vector3.up * (h * 0.5f) - outwardNormal * 0.03f, 0.025f, 0.025f, 1.45f, 6, metalKind, 0.71f);
        }

        private static void AddTubularRailing(
            AirfieldMeshBuilder mb, int concSlot, int metalSlot, int concKind, int metalKind, float cabY, float bHalf)
        {
            float span = bHalf * 2f;
            // Gờ chân thấp 0,10 m quanh mép ban công.
            mb.AddBox(concSlot, new Vector3(0f, cabY + 0.05f, -bHalf), new Vector3(span + 0.18f, 0.10f, 0.16f), Quaternion.identity, concKind, 0.21f);
            mb.AddBox(concSlot, new Vector3(0f, cabY + 0.05f, bHalf), new Vector3(span + 0.18f, 0.10f, 0.16f), Quaternion.identity, concKind, 0.23f);
            mb.AddBox(concSlot, new Vector3(-bHalf, cabY + 0.05f, 0f), new Vector3(0.16f, 0.10f, span - 0.16f), Quaternion.identity, concKind, 0.25f);
            mb.AddBox(concSlot, new Vector3(bHalf, cabY + 0.05f, 0f), new Vector3(0.16f, 0.10f, span - 0.16f), Quaternion.identity, concKind, 0.27f);

            // 3 thanh ống thép ngang chạy suốt 4 cạnh.
            float[] railYs = { cabY + 0.38f, cabY + 0.71f, cabY + ParapetH - 0.02f };
            for (int r = 0; r < railYs.Length; r++)
            {
                float ry = railYs[r];
                float th = r == 2 ? 0.065f : 0.045f;
                mb.AddBox(metalSlot, new Vector3(0f, ry, -bHalf), new Vector3(span + th, th, th), Quaternion.identity, metalKind, 0.3f + r * 0.1f);
                mb.AddBox(metalSlot, new Vector3(0f, ry, bHalf), new Vector3(span + th, th, th), Quaternion.identity, metalKind, 0.3f + r * 0.1f);
                mb.AddBox(metalSlot, new Vector3(-bHalf, ry, 0f), new Vector3(th, th, span - th), Quaternion.identity, metalKind, 0.3f + r * 0.1f);
                mb.AddBox(metalSlot, new Vector3(bHalf, ry, 0f), new Vector3(th, th, span - th), Quaternion.identity, metalKind, 0.3f + r * 0.1f);
            }

            // Cột đứng chia đều mỗi cạnh (8 khoảng = 1,27 m/khoảng).
            const int div = 8;
            for (int i = 0; i <= div; i++)
            {
                float t = Mathf.Lerp(-bHalf, bHalf, i / (float)div);
                mb.AddBox(metalSlot, new Vector3(t, cabY + ParapetH * 0.5f, -bHalf), new Vector3(0.06f, ParapetH, 0.06f), Quaternion.identity, metalKind, 0.52f);
                mb.AddBox(metalSlot, new Vector3(t, cabY + ParapetH * 0.5f, bHalf), new Vector3(0.06f, ParapetH, 0.06f), Quaternion.identity, metalKind, 0.54f);
                if (i > 0 && i < div)
                {
                    mb.AddBox(metalSlot, new Vector3(-bHalf, cabY + ParapetH * 0.5f, t), new Vector3(0.06f, ParapetH, 0.06f), Quaternion.identity, metalKind, 0.56f);
                    mb.AddBox(metalSlot, new Vector3(bHalf, cabY + ParapetH * 0.5f, t), new Vector3(0.06f, ParapetH, 0.06f), Quaternion.identity, metalKind, 0.58f);
                }
            }
        }

        private static void AddStairwellRailing(AirfieldMeshBuilder mb, int metalSlot, int metalKind, float cabY)
        {
            // Lan can ống quanh 3 cạnh hố thang tầng 3 (Unity x in [0,35..2,05], z in [-2,22..2,55]).
            float[] ys = { cabY + 0.48f, cabY + 0.96f };
            for (int r = 0; r < ys.Length; r++)
            {
                mb.AddBox(metalSlot, new Vector3(2.05f, ys[r], 0.165f), new Vector3(0.055f, 0.055f, 4.77f), Quaternion.identity, metalKind, 0.4f);
                mb.AddBox(metalSlot, new Vector3(0.35f, ys[r], 0.165f), new Vector3(0.055f, 0.055f, 4.77f), Quaternion.identity, metalKind, 0.4f);
                mb.AddBox(metalSlot, new Vector3(1.2f, ys[r], 2.55f), new Vector3(1.7f, 0.055f, 0.055f), Quaternion.identity, metalKind, 0.4f);
            }
            for (int i = 0; i <= 3; i++)
            {
                float z = Mathf.Lerp(-2.16f, 2.55f, i / 3f);
                mb.AddBox(metalSlot, new Vector3(2.05f, cabY + 0.5f, z), new Vector3(0.06f, 1.0f, 0.06f), Quaternion.identity, metalKind, 0.45f);
                mb.AddBox(metalSlot, new Vector3(0.35f, cabY + 0.5f, z), new Vector3(0.06f, 1.0f, 0.06f), Quaternion.identity, metalKind, 0.45f);
            }
        }

        private static void AddCabConsoleAndChairs(
            AirfieldMeshBuilder mb, int metalSlot, int woodSlot, int glassSlot,
            int metalKind, int woodKind, float cabY)
        {
            // Bàn điều khiển (Unity x = -1,30, z = -2,65) với hộc tủ, mặt bàn gỗ và bệ bảng mạch thép.
            float dx = -1.30f;
            float dz = -2.65f;
            mb.AddBox(woodSlot, new Vector3(dx, cabY + 0.87f, dz), new Vector3(1.30f, 0.06f, 0.65f), Quaternion.identity, woodKind, 0.14f);
            mb.AddBox(metalSlot, new Vector3(dx - 0.42f, cabY + 0.42f, dz), new Vector3(0.38f, 0.84f, 0.58f), Quaternion.identity, metalKind, 0.22f);
            mb.AddBox(metalSlot, new Vector3(dx + 0.42f, cabY + 0.42f, dz), new Vector3(0.38f, 0.84f, 0.58f), Quaternion.identity, metalKind, 0.24f);
            mb.AddBox(metalSlot, new Vector3(dx, cabY + 0.94f, dz - 0.18f), new Vector3(1.18f, 0.10f, 0.22f), Quaternion.Euler(18f, 0f, 0f), metalKind, 0.28f);

            // 2 màn hình radar / bộ đàm đặt trên mặt bàn (mặt kính phản chiếu trên thân hộp thép).
            float[] monXs = { dx - 0.34f, dx + 0.34f };
            for (int i = 0; i < monXs.Length; i++)
            {
                float mx = monXs[i];
                float mz = dz - 0.12f;
                float my = cabY + 1.08f;
                mb.AddBox(metalSlot, new Vector3(mx, my, mz), new Vector3(0.38f, 0.30f, 0.28f), Quaternion.identity, metalKind, 0.4f + i * 0.1f);
                Vector3 sBL = new Vector3(mx - 0.15f, my - 0.10f, mz + 0.145f);
                Vector3 sTL = new Vector3(mx - 0.15f, my + 0.10f, mz + 0.145f);
                Vector3 sTR = new Vector3(mx + 0.15f, my + 0.10f, mz + 0.145f);
                Vector3 sBR = new Vector3(mx + 0.15f, my - 0.10f, mz + 0.145f);
                mb.AddQuad(glassSlot, sBL, sTL, sTR, sBR, 0, 0.5f, doubleSided: true);
            }
            // Khối vô tuyến ở giữa.
            mb.AddBox(metalSlot, new Vector3(dx, cabY + 1.00f, dz - 0.14f), new Vector3(0.24f, 0.16f, 0.22f), Quaternion.identity, metalKind, 0.61f);

            // 2 ghế xoay trực ban trước bàn (Unity x = -1,62 và -0,98, z = -2,02).
            float[] chairXs = { -1.62f, -0.98f };
            for (int i = 0; i < chairXs.Length; i++)
            {
                float cx = chairXs[i];
                float cz = -2.02f;
                mb.AddBox(metalSlot, new Vector3(cx, cabY + 0.05f, cz), new Vector3(0.44f, 0.06f, 0.08f), Quaternion.Euler(0f, 45f, 0f), metalKind, 0.71f);
                mb.AddBox(metalSlot, new Vector3(cx, cabY + 0.05f, cz), new Vector3(0.44f, 0.06f, 0.08f), Quaternion.Euler(0f, -45f, 0f), metalKind, 0.73f);
                mb.AddCylinder(metalSlot, new Vector3(cx, cabY + 0.05f, cz), 0.04f, 0.04f, 0.39f, 6, metalKind, 0.75f);
                mb.AddBox(woodSlot, new Vector3(cx, cabY + 0.46f, cz), new Vector3(0.46f, 0.07f, 0.44f), Quaternion.identity, woodKind, 0.78f);
                mb.AddBox(metalSlot, new Vector3(cx, cabY + 0.64f, cz + 0.21f), new Vector3(0.06f, 0.32f, 0.04f), Quaternion.identity, metalKind, 0.81f);
                mb.AddBox(woodSlot, new Vector3(cx, cabY + 0.76f, cz + 0.19f), new Vector3(0.42f, 0.28f, 0.06f), Quaternion.identity, woodKind, 0.84f);
            }
        }
    }
}
