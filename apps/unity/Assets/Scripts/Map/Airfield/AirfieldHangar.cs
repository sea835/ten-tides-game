using System;
using System.Collections.Generic;
using UnityEngine;

namespace TenTides.Map.Airfield
{
    /// <summary>
    /// Nhà chứa máy bay vòm: rộng 22 m, sâu 24 m, cao 9 m. Vòm tôn lượn sóng trên khung thép thấy từ trong,
    /// cửa lùa mở nửa (lọt lòng 10,2 m cho phản lực 15 × 9,6 m), lối ngách phía sau (1,8 × 2,5 m).
    /// </summary>
    public static class AirfieldHangar
    {
        public const float Width = 22f;
        public const float Depth = 24f;
        public const float Height = 9f;
        public const float WallHeight = 3.5f;
        public const float WallThick = 0.5f;
        public const float DoorClearWidth = 10.2f;
        public const float RearDoorWidth = 1.8f;
        public const float RearDoorHeight = 2.5f;
        public const int MaxTriangles = 9000;

        private const int ArchSegments = 18;
        private const int RoofBoxSegments = 8;
        private const int BayCount = 6;
        private const float HalfSpan = 10.75f;
        private const float RearDoorCenterX = -5.0f;

        private static readonly BoxPlacement[] CachedBoxes = BuildBoxes();
        public static IReadOnlyList<BoxPlacement> Boxes => CachedBoxes;

        public static float ArchY(float x)
        {
            float t = Mathf.Clamp(x / HalfSpan, -1f, 1f);
            return WallHeight + (Height - WallHeight) * (1f - t * t);
        }

        private static BoxPlacement[] BuildBoxes()
        {
            var list = new List<BoxPlacement>(32);
            const string concrete = "concrete";
            const string metal = "metal";
            const string iron = "container";
            const string concreteTint = "#9a968e";
            const string wallTint = "#8c897f";
            const string doorTint = "#4d594f";
            const string frameTint = "#494f49";

            // Sàn bê tông (mặt trên ở y = 0).
            list.Add(AirfieldMeshBuilder.Box(0f, -0.15f, 0f, Width, 0.3f, Depth, concrete, concreteTint, part: "base"));

            // Hai tường chân đế trái/phải.
            float sideX = Width * 0.5f - WallThick * 0.5f;
            list.Add(AirfieldMeshBuilder.Box(-sideX, WallHeight * 0.5f, 0f, WallThick, WallHeight, Depth, concrete, wallTint, part: "wall"));
            list.Add(AirfieldMeshBuilder.Box(sideX, WallHeight * 0.5f, 0f, WallThick, WallHeight, Depth, concrete, wallTint, part: "wall"));

            // Mặt trước (+Z): hai trụ biên + xà đỡ cửa + các băng vòm chèn đầu hồi (nằm gọn dưới đường cong vòm).
            float frontZ = Depth * 0.5f - WallThick * 0.5f;
            list.Add(AirfieldMeshBuilder.Box(-9.6f, 3.2f, frontZ, 2.8f, 6.4f, WallThick, concrete, wallTint, part: "wall"));
            list.Add(AirfieldMeshBuilder.Box(9.6f, 3.2f, frontZ, 2.8f, 6.4f, WallThick, concrete, wallTint, part: "wall"));
            list.Add(AirfieldMeshBuilder.Box(0f, 6.5f, frontZ, 16.4f, 0.6f, WallThick, metal, frameTint, part: "wall"));
            list.Add(AirfieldMeshBuilder.Box(0f, 7.20f, frontZ, 10.8f, 0.8f, WallThick, iron, doorTint, part: "gable"));
            list.Add(AirfieldMeshBuilder.Box(0f, 8.00f, frontZ, 7.0f, 0.8f, WallThick, iron, doorTint, part: "gable"));
            list.Add(AirfieldMeshBuilder.Box(0f, 8.675f, frontZ, 2.4f, 0.55f, WallThick, iron, doorTint, part: "gable"));

            // Hai cánh cửa lùa mở nửa (rộng 5,8 m, chừa khe giữa 10,2 m).
            list.Add(AirfieldMeshBuilder.Box(-8.0f, 3.05f, Depth * 0.5f + 0.15f, 5.8f, 6.1f, 0.25f, iron, doorTint, part: "wall"));
            list.Add(AirfieldMeshBuilder.Box(8.0f, 3.05f, Depth * 0.5f + 0.15f, 5.8f, 6.1f, 0.25f, iron, doorTint, part: "wall"));

            // Mặt sau (-Z): chừa lối ngách 1,8 × 2,5 m tại x = -5,0 (content).
            float rearZ = -Depth * 0.5f + WallThick * 0.5f;
            float leftEdge = -Width * 0.5f + WallThick;
            float rightEdge = Width * 0.5f - WallThick;
            float doorL = RearDoorCenterX - RearDoorWidth * 0.5f;
            float doorR = RearDoorCenterX + RearDoorWidth * 0.5f;
            float leftW = doorL - leftEdge;
            float rightW = rightEdge - doorR;
            list.Add(AirfieldMeshBuilder.Box((leftEdge + doorL) * 0.5f, WallHeight * 0.5f, rearZ, leftW, WallHeight, WallThick, concrete, wallTint, part: "wall"));
            list.Add(AirfieldMeshBuilder.Box(RearDoorCenterX, (RearDoorHeight + WallHeight) * 0.5f, rearZ, RearDoorWidth, WallHeight - RearDoorHeight, WallThick, concrete, wallTint, part: "wall"));
            list.Add(AirfieldMeshBuilder.Box((doorR + rightEdge) * 0.5f, WallHeight * 0.5f, rearZ, rightW, WallHeight, WallThick, concrete, wallTint, part: "wall"));

            // Vòm đầu hồi sau (y = 3,5..8,9 m, bậc nằm gọn trong đường cong).
            list.Add(AirfieldMeshBuilder.Box(0f, 4.40f, rearZ, 17.6f, 1.8f, WallThick, iron, doorTint, part: "gable"));
            list.Add(AirfieldMeshBuilder.Box(0f, 6.20f, rearZ, 12.6f, 1.8f, WallThick, iron, doorTint, part: "gable"));
            list.Add(AirfieldMeshBuilder.Box(0f, 7.75f, rearZ, 7.0f, 1.3f, WallThick, iron, doorTint, part: "gable"));

            // Mái vòm tôn: 8 đoạn nghiêng bám sát đường parabol.
            float stepX = (HalfSpan * 2f) / RoofBoxSegments;
            for (int i = 0; i < RoofBoxSegments; i++)
            {
                float x0 = -HalfSpan + i * stepX;
                float x1 = x0 + stepX;
                float y0 = ArchY(x0);
                float y1 = ArchY(x1);
                float dx = x1 - x0;
                float dy = y1 - y0;
                float segLen = Mathf.Sqrt(dx * dx + dy * dy);
                float pitch = -Mathf.Atan2(dy, dx);
                list.Add(AirfieldMeshBuilder.Box(
                    (x0 + x1) * 0.5f,
                    (y0 + y1) * 0.5f + 0.125f,
                    0f,
                    Depth + 0.4f,
                    0.25f,
                    segLen + 0.06f,
                    iron,
                    doorTint,
                    rot: Mathf.PI * 0.5f,
                    pitch: pitch,
                    part: "roof"));
            }

            return list.ToArray();
        }

        public static GameObject Build(
            Transform parent,
            IReadOnlyDictionary<string, Material> surfaceMaterials = null,
            LoadedMap loaded = null,
            bool withColliders = false)
        {
            var mats = new AirfieldMaterials(AirfieldMaterials.Wrap(surfaceMaterials), loaded);
            int layer = parent != null ? parent.gameObject.layer : 0;

            var root = new GameObject("AirfieldHangar");
            root.layer = layer;
            if (parent != null) root.transform.SetParent(parent, false);

            var mb = new AirfieldMeshBuilder();
            int ironSlot = mb.AddSlot(mats.Surface("container", "#4d594f"));
            int metalSlot = mb.AddSlot(mats.Surface("metal", "#494f49"));
            int concSlot = mb.AddSlot(mats.Surface("concrete", "#969289"));
            int concTopSlot = concSlot; // gộp mặt sàn để giữ ≤ 4 draw call
            int rustSlot = mb.AddSlot(mats.Surface("rust", "#6e4c36"));

            // Sàn, tường chân, trụ cửa, cửa lùa (khớp Boxes; sàn nâng +0,08 m để phủ kín lòng nhà, mái/đầu hồi dựng cong trơn bên dưới).
            for (int i = 0; i < CachedBoxes.Length; i++)
            {
                BoxPlacement b = CachedBoxes[i];
                if (b.part == "roof" || b.part == "gable" || b.part == "base") continue;
                int slot = b.mat == "concrete" ? concSlot : b.mat == "metal" ? metalSlot : ironSlot;
                mb.AddContentBox(slot, b, (i * 0.37f) % 1f);
            }

            mb.AddBox(concSlot, new Vector3(0f, -0.11f, 0f), new Vector3(Width, 0.38f, Depth), Quaternion.identity,
                MapLoader.WeatherKind("concrete"), 0.11f, concTopSlot);

            BuildArchRoofShell(mb, ironSlot, rustSlot);
            BuildCurvedGables(mb, ironSlot);
            BuildSteelTrusses(mb, metalSlot, rustSlot);
            BuildDoorDetails(mb, metalSlot, rustSlot);

            mb.Emit(root.transform, "HangarMesh", loaded, layer);
            if (withColliders) AirfieldMeshBuilder.CreateColliders(root.transform, CachedBoxes, layer);
            return root;
        }

        private static void BuildArchRoofShell(AirfieldMeshBuilder mb, int ironSlot, int rustSlot)
        {
            int ironKind = MapLoader.WeatherKind("container");
            float zMin = -Depth * 0.5f - 0.2f;
            float zMax = Depth * 0.5f + 0.2f;
            float stepZ = (zMax - zMin) / BayCount;
            float stepX = (HalfSpan * 2f) / ArchSegments;
            const float shellThick = 0.14f;

            for (int bx = 0; bx < ArchSegments; bx++)
            {
                float wx0 = -HalfSpan + bx * stepX;
                float wx1 = wx0 + stepX;
                float ux0 = -wx0;
                float ux1 = -wx1;
                float y0 = ArchY(wx0);
                float y1 = ArchY(wx1);

                Vector3 n0 = ArchNormalUnity(wx0);
                Vector3 n1 = ArchNormalUnity(wx1);

                for (int bz = 0; bz < BayCount; bz++)
                {
                    float z0 = zMin + bz * stepZ;
                    float z1 = z0 + stepZ;

                    // Mặt ngoài vòm tôn (thấy từ trên/ngoài).
                    Vector3 o00 = new Vector3(ux0, y0, z0) + n0 * shellThick;
                    Vector3 o01 = new Vector3(ux0, y0, z1) + n0 * shellThick;
                    Vector3 o11 = new Vector3(ux1, y1, z1) + n1 * shellThick;
                    Vector3 o10 = new Vector3(ux1, y1, z0) + n1 * shellThick;
                    mb.AddQuad(ironSlot, o00, o01, o11, o10, ironKind, (bx * 0.13f + bz * 0.29f) % 1f);

                    // Mặt trong vòm tôn (thấy rõ từ trong nhà chứa).
                    Vector3 i00 = new Vector3(ux0, y0, z0);
                    Vector3 i01 = new Vector3(ux0, y0, z1);
                    Vector3 i11 = new Vector3(ux1, y1, z1);
                    Vector3 i10 = new Vector3(ux1, y1, z0);
                    mb.AddQuad(ironSlot, i10, i11, i01, i00, ironKind, (bx * 0.19f + bz * 0.41f) % 1f);
                }
            }

            // Chụp thông gió đỉnh nóc + máng thoát nước hai bên.
            int rustKind = MapLoader.WeatherKind("rust");
            mb.AddBox(rustSlot, new Vector3(0f, Height + 0.28f, 0f), new Vector3(0.7f, 0.28f, Depth - 2f), Quaternion.identity, rustKind, 0.31f);
            for (int side = -1; side <= 1; side += 2)
            {
                float gx = side * (HalfSpan + 0.28f);
                mb.AddBox(rustSlot, new Vector3(gx, WallHeight + 0.05f, 0f), new Vector3(0.18f, 0.16f, Depth + 0.3f), Quaternion.identity, rustKind, 0.52f);
            }
        }

        private static void BuildCurvedGables(AirfieldMeshBuilder mb, int ironSlot)
        {
            int ironKind = MapLoader.WeatherKind("container");
            float stepX = (HalfSpan * 2f) / ArchSegments;
            float frontOut = Depth * 0.5f;
            float frontIn = Depth * 0.5f - WallThick;
            float rearOut = -Depth * 0.5f;
            float rearIn = -Depth * 0.5f + WallThick;

            for (int bx = 0; bx < ArchSegments; bx++)
            {
                float x0 = -HalfSpan + bx * stepX;
                float x1 = x0 + stepX;
                float y0 = ArchY(x0);
                float y1 = ArchY(x1);

                // Đầu hồi sau (-Z): từ y = 3,5 m tới đường cong vòm (giữ ≥ 0,02 m để đầu tam giác không bị suy biến).
                if (y0 > WallHeight + 0.01f || y1 > WallHeight + 0.01f)
                {
                    float ry0 = Mathf.Max(y0, WallHeight + 0.02f);
                    float ry1 = Mathf.Max(y1, WallHeight + 0.02f);
                    mb.AddQuad(ironSlot, new Vector3(x0, WallHeight, rearOut), new Vector3(x0, ry0, rearOut),
                        new Vector3(x1, ry1, rearOut), new Vector3(x1, WallHeight, rearOut), ironKind, 0.21f);
                    mb.AddQuad(ironSlot, new Vector3(x1, WallHeight, rearIn), new Vector3(x1, ry1, rearIn),
                        new Vector3(x0, ry0, rearIn), new Vector3(x0, WallHeight, rearIn), ironKind, 0.23f);
                }

                // Đầu hồi trước (+Z): chỉ dựng phần nằm trên xà cửa (y = 6,8 m).
                const float lintelTop = 6.8f;
                if (y0 > lintelTop + 0.01f || y1 > lintelTop + 0.01f)
                {
                    float fy0 = Mathf.Max(y0, lintelTop + 0.02f);
                    float fy1 = Mathf.Max(y1, lintelTop + 0.02f);
                    mb.AddQuad(ironSlot, new Vector3(x1, lintelTop, frontOut), new Vector3(x1, fy1, frontOut),
                        new Vector3(x0, fy0, frontOut), new Vector3(x0, lintelTop, frontOut), ironKind, 0.31f);
                    mb.AddQuad(ironSlot, new Vector3(x0, lintelTop, frontIn), new Vector3(x0, fy0, frontIn),
                        new Vector3(x1, fy1, frontIn), new Vector3(x1, lintelTop, frontIn), ironKind, 0.33f);
                }
            }
        }

        private static void BuildSteelTrusses(AirfieldMeshBuilder mb, int metalSlot, int rustSlot)
        {
            int metalKind = MapLoader.WeatherKind("metal");
            int rustKind = MapLoader.WeatherKind("rust");
            const int trussSegs = 10;
            const float trussDepth = 0.45f;
            float[] trussZs = { -11.35f, -7.55f, -3.78f, 0f, 3.78f, 7.55f, 11.35f };
            float span = HalfSpan - 0.30f;

            for (int t = 0; t < trussZs.Length; t++)
            {
                float z = trussZs[t];
                float seed = (t * 0.23f) % 1f;

                // Hai cột thép đứng ép sát tường bên, nối trực tiếp vào đầu vòm giàn.
                for (int side = -1; side <= 1; side += 2)
                {
                    float cx = side * (HalfSpan - 0.36f);
                    mb.AddBox(metalSlot, new Vector3(cx, 1.82f, z), new Vector3(0.24f, 3.64f, 0.24f), Quaternion.identity, metalKind, seed);
                    mb.AddBox(rustSlot, new Vector3(cx, 0.12f, z), new Vector3(0.36f, 0.24f, 0.36f), Quaternion.identity, rustKind, seed);
                }

                // Khung giàn vòm kép: thanh ngoài bám mái, thanh trong thu hẹp về chân tường để sát khối va chạm.
                Vector3 prevOuter = default;
                Vector3 prevInner = default;
                for (int s = 0; s <= trussSegs; s++)
                {
                    float wx = Mathf.Lerp(-span, span, s / (float)trussSegs);
                    float ux = -wx;
                    float y = ArchY(wx);
                    Vector3 n = ArchNormalUnity(wx);
                    float depth = trussDepth * (0.35f + 0.65f * Mathf.Sin(Mathf.PI * s / trussSegs));
                    Vector3 outer = new Vector3(ux, y - 0.04f, z);
                    Vector3 inner = outer - n * depth;
                    if (s > 0)
                    {
                        mb.AddBeam(metalSlot, prevOuter, outer, 0.12f, 0.12f, metalKind, seed);
                        mb.AddBeam(metalSlot, prevInner, inner, 0.11f, 0.11f, metalKind, seed);
                        mb.AddBeam(metalSlot, prevInner, outer, 0.07f, 0.07f, metalKind, seed);
                    }
                    prevOuter = outer;
                    prevInner = inner;
                }
            }

            // Xà gồ dọc nối các khung giàn.
            for (int p = -3; p <= 3; p++)
            {
                float wx = p * 2.8f;
                float y = ArchY(wx) - 0.06f;
                mb.AddBox(metalSlot, new Vector3(-wx, y, 0f), new Vector3(0.10f, 0.12f, Depth - 0.6f), Quaternion.identity, metalKind, 0.44f);
            }
        }

        private static void BuildDoorDetails(AirfieldMeshBuilder mb, int metalSlot, int rustSlot)
        {
            int metalKind = MapLoader.WeatherKind("metal");
            int rustKind = MapLoader.WeatherKind("rust");

            // Ray trượt cửa lùa phía trên cửa chính (+Z) và con lăn.
            float trackZ = Depth * 0.5f + 0.22f;
            mb.AddBox(metalSlot, new Vector3(0f, 6.32f, trackZ), new Vector3(Width + 0.4f, 0.24f, 0.32f), Quaternion.identity, metalKind, 0.19f);
            for (int side = -1; side <= 1; side += 2)
            {
                mb.AddBox(rustSlot, new Vector3(side * 6.5f, 6.18f, trackZ + 0.08f), new Vector3(0.22f, 0.32f, 0.22f), Quaternion.identity, rustKind, 0.33f);
                mb.AddBox(rustSlot, new Vector3(side * 9.8f, 6.18f, trackZ + 0.08f), new Vector3(0.22f, 0.32f, 0.22f), Quaternion.identity, rustKind, 0.67f);
            }

            // Lối ngách phía sau (-Z): khung thép, bệ cửa, mái che nhỏ và cánh cửa mở hẳn ra ngoài.
            float doorX = -RearDoorCenterX;
            float rearZ = -Depth * 0.5f;
            mb.AddBox(metalSlot, new Vector3(doorX, RearDoorHeight + 0.08f, rearZ + 0.25f), new Vector3(RearDoorWidth + 0.2f, 0.16f, 0.58f), Quaternion.identity, metalKind, 0.28f);
            mb.AddBox(metalSlot, new Vector3(doorX - RearDoorWidth * 0.5f - 0.06f, RearDoorHeight * 0.5f, rearZ + 0.25f), new Vector3(0.12f, RearDoorHeight, 0.56f), Quaternion.identity, metalKind, 0.28f);
            mb.AddBox(metalSlot, new Vector3(doorX + RearDoorWidth * 0.5f + 0.06f, RearDoorHeight * 0.5f, rearZ + 0.25f), new Vector3(0.12f, RearDoorHeight, 0.56f), Quaternion.identity, metalKind, 0.28f);
            mb.AddBox(rustSlot, new Vector3(doorX, RearDoorHeight + 0.34f, rearZ - 0.38f), new Vector3(RearDoorWidth + 0.6f, 0.08f, 0.75f), Quaternion.Euler(-12f, 0f, 0f), rustKind, 0.71f);
            // Cánh cửa mở ép sang cạnh trái ngoài (không chắn lối 1,8 m).
            mb.AddBox(metalSlot, new Vector3(doorX + RearDoorWidth * 0.5f + 0.16f, RearDoorHeight * 0.5f, rearZ - 0.55f), new Vector3(0.08f, RearDoorHeight - 0.1f, 1.0f), Quaternion.Euler(0f, -15f, 0f), metalKind, 0.55f);
        }

        private static Vector3 ArchNormalUnity(float wx)
        {
            float slopeX = -2f * (Height - WallHeight) * wx / (HalfSpan * HalfSpan);
            return new Vector3(slopeX, 1f, 0f).normalized;
        }
    }
}
