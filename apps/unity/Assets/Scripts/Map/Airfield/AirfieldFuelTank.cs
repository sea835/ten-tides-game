using System.Collections.Generic;
using UnityEngine;

namespace TenTides.Map.Airfield
{
    /// <summary>
    /// Bồn nhiên liệu đứng đường kính 5 m, cao 5 m (mô hình nguyên: vỏ thép sơn trắng ngà/xám, đường hàn, rỉ chảy dọc,
    /// vạch cảnh báo, mái nón thấp, thang + lan can đỉnh; mô hình cháy vỡ: vỏ móp, mép rách lởm chởm thấy trong lòng,
    /// cháy đen trên chuyển rỉ nâu dưới, tấm thép bong nằm cạnh), kèm ống dẫn, van và bờ bao cao 1 m.
    /// </summary>
    public static class AirfieldFuelTank
    {
        public const float TankDiameter = 5.0f;
        public const float TankRadius = 2.5f;
        public const float TankHeight = 5.0f;
        public const float RoofPeakHeight = 5.52f;
        public const float WreckHeight = 3.2f;
        public const float BundOuterSize = 9.6f;
        public const float BundHeight = 1.0f;
        public const float BundThick = 0.5f;
        public const int MaxTriangles = 2500;

        private const int CylinderSides = 24;
        private const int WreckSides = 48;

        // Độ cao mép rách 48 đỉnh quanh thân bồn cháy: răng cưa bề rộng/độ cao bất đối xứng và 3 chỗ xé sâu tới giữa thân.
        private static readonly float[] WreckRimHeights =
        {
            3.10f, 3.35f, 3.40f, 2.75f, 2.15f, 1.55f, 1.40f, 2.05f,
            2.95f, 3.45f, 3.55f, 3.30f, 2.85f, 2.95f, 2.35f, 1.65f,
            1.25f, 1.15f, 1.48f, 1.20f, 1.75f, 2.45f, 3.30f, 3.62f,
            3.15f, 2.55f, 1.70f, 1.38f, 1.85f, 2.80f, 3.35f, 3.48f,
            3.42f, 3.10f, 2.45f, 2.60f, 3.25f, 3.58f, 2.90f, 2.25f,
            2.40f, 3.05f, 3.50f, 3.45f, 2.90f, 2.40f, 2.65f, 2.95f,
        };

        private static readonly BoxPlacement[] CachedBoxesIntact = BuildBoxes(false);
        private static readonly BoxPlacement[] CachedBoxesWreck = BuildBoxes(true);

        public static IReadOnlyList<BoxPlacement> Boxes => CachedBoxesIntact;
        public static IReadOnlyList<BoxPlacement> BoxesIntact => CachedBoxesIntact;
        public static IReadOnlyList<BoxPlacement> BoxesWreck => CachedBoxesWreck;

        private static BoxPlacement[] BuildBoxes(bool destroyed)
        {
            var list = new List<BoxPlacement>(16);
            const string conc = "concrete";
            const string metal = "metal";
            const string rust = "rust";
            string tankMat = destroyed ? rust : metal;
            string tankTint = destroyed ? "#322822" : "#d8d5cc";
            string bundTint = destroyed ? "#59554e" : "#969289";

            // Nền bê tông chống tràn (mặt trên ở y = 0).
            list.Add(AirfieldMeshBuilder.Box(0f, -0.1f, 0f, BundOuterSize, 0.2f, BundOuterSize, conc, bundTint, part: "base"));

            // Bờ bao quanh cao 1 m làm chỗ nấp (4 cạnh).
            float bHalf = BundOuterSize * 0.5f - BundThick * 0.5f;
            list.Add(AirfieldMeshBuilder.Box(0f, BundHeight * 0.5f, -bHalf, BundOuterSize, BundHeight, BundThick, conc, bundTint, part: "wall"));
            list.Add(AirfieldMeshBuilder.Box(0f, BundHeight * 0.5f, bHalf, BundOuterSize, BundHeight, BundThick, conc, bundTint, part: "wall"));
            list.Add(AirfieldMeshBuilder.Box(-bHalf, BundHeight * 0.5f, 0f, BundThick, BundHeight, BundOuterSize - BundThick * 2f, conc, bundTint, part: "wall"));
            list.Add(AirfieldMeshBuilder.Box(bHalf, BundHeight * 0.5f, 0f, BundThick, BundHeight, BundOuterSize - BundThick * 2f, conc, bundTint, part: "wall"));

            // Bậc bước qua bờ bao phía +Z (mỗi bậc ≤ 0,34 m để lính bước qua bờ vào sân bồn).
            for (int s = 0; s < 3; s++)
            {
                float h = (s + 1) * 0.33f;
                float zOut = BundOuterSize * 0.5f + 0.9f - s * 0.32f;
                float zIn = BundOuterSize * 0.5f - BundThick - 0.80f + s * 0.32f;
                list.Add(AirfieldMeshBuilder.Box(-2.4f, h * 0.5f, zOut, 1.4f, h, 0.36f, conc, bundTint, part: "floor"));
                list.Add(AirfieldMeshBuilder.Box(-2.4f, h * 0.5f, zIn, 1.4f, h, 0.38f, conc, bundTint, part: "floor"));
            }

            // Thân bồn trụ đứng: 3 khối xoay 0°, 60°, 120° ôm khít bán kính 2,5 m (lệch tối đa 0,24 m ≤ 0,3 m).
            float th = destroyed ? WreckHeight : TankHeight;
            for (int k = 0; k < 3; k++)
            {
                list.Add(AirfieldMeshBuilder.Box(0f, th * 0.5f, 0f, 4.86f, th, 2.52f, tankMat, tankTint, rot: k * Mathf.PI / 3f, part: "wall"));
            }

            // Cụm ống và van phía +Z (nấp thấp bên trong bờ bao).
            list.Add(AirfieldMeshBuilder.Box(1.1f, 0.45f, 3.3f, 1.2f, 0.9f, 1.6f, rust, "#6a4834", part: "prop"));

            return list.ToArray();
        }

        public static GameObject Build(
            Transform parent,
            bool destroyed = false,
            IReadOnlyDictionary<string, Material> surfaceMaterials = null,
            LoadedMap loaded = null,
            bool withColliders = false)
        {
            var mats = new AirfieldMaterials(AirfieldMaterials.Wrap(surfaceMaterials), loaded);
            int layer = parent != null ? parent.gameObject.layer : 0;

            var root = new GameObject(destroyed ? "AirfieldFuelTank_Wreck" : "AirfieldFuelTank");
            root.layer = layer;
            if (parent != null) root.transform.SetParent(parent, false);

            var mb = new AirfieldMeshBuilder();
            int concSlot = mb.AddSlot(mats.Surface("concrete", destroyed ? "#59554e" : "#969289"));
            int metalSlot = mb.AddSlot(mats.Surface("metal", destroyed ? "#3d3935" : "#62686b"));
            int rustSlot = mb.AddSlot(mats.Surface("rust", destroyed ? "#5c3720" : "#6d452c"));

            Texture2D shellTex = destroyed ? PaintWreckShellTex(loaded) : PaintIntactShellTex(loaded);
            Material shellMat = mats.CreatePaintedSurface(
                destroyed ? "FuelTank_WreckShell" : "FuelTank_PaintedShell",
                "metal",
                shellTex,
                Color.white,
                smoothness: destroyed ? 0.16f : 0.30f,
                metallic: destroyed ? 0.08f : 0.14f,
                macroStrength: destroyed ? 0.10f : 0.06f,
                dirtStrength: destroyed ? 0.25f : 0.28f,
                streakStrength: destroyed ? 0.12f : 0.16f,
                mossStrength: 0f,
                edgeWear: 0.08f);
            int shellSlot = mb.AddSlot(shellMat);

            IReadOnlyList<BoxPlacement> boxes = destroyed ? CachedBoxesWreck : CachedBoxesIntact;
            for (int i = 0; i < boxes.Count; i++)
            {
                BoxPlacement b = boxes[i];
                if (b.mat == "concrete") mb.AddContentBox(concSlot, b, (i * 0.21f) % 1f);
            }

            if (destroyed) BuildWreckTank(mb, shellSlot, metalSlot, rustSlot);
            else BuildIntactTank(mb, shellSlot, metalSlot, rustSlot);

            BuildPipesAndValves(mb, metalSlot, rustSlot, destroyed);

            mb.Emit(root.transform, destroyed ? "FuelTankWreckMesh" : "FuelTankMesh", loaded, layer);
            if (withColliders) AirfieldMeshBuilder.CreateColliders(root.transform, boxes, layer);
            return root;
        }

        private static void BuildIntactTank(AirfieldMeshBuilder mb, int shellSlot, int metalSlot, int rustSlot)
        {
            int metalKind = MapLoader.WeatherKind("metal");
            int rustKind = MapLoader.WeatherKind("rust");

            // Thân bồn thép sơn trắng ngà/xám (UV 0..1 theo chiều cao để hiện đường hàn, vạch cảnh báo và rỉ dọc).
            for (int i = 0; i < CylinderSides; i++)
            {
                float a0 = i * Mathf.PI * 2f / CylinderSides;
                float a1 = (i + 1) * Mathf.PI * 2f / CylinderSides;
                float u0 = (i / (float)CylinderSides) * 2f;
                float u1 = ((i + 1) / (float)CylinderSides) * 2f;
                Vector3 b0 = new Vector3(Mathf.Cos(a0) * TankRadius, 0f, Mathf.Sin(a0) * TankRadius);
                Vector3 b1 = new Vector3(Mathf.Cos(a1) * TankRadius, 0f, Mathf.Sin(a1) * TankRadius);
                Vector3 t0 = b0 + Vector3.up * TankHeight;
                Vector3 t1 = b1 + Vector3.up * TankHeight;
                mb.AddQuadUV(shellSlot, b0, t0, t1, b1,
                    new Vector2(u0, 0f), new Vector2(u0, 1f), new Vector2(u1, 1f), new Vector2(u1, 0f),
                    metalKind, (i * 0.13f) % 1f);
            }

            // Vòng gân gia cường quanh thân bồn + vành mép trên.
            float[] ringYs = { 0.04f, 1.66f, 3.32f, 4.94f };
            for (int r = 0; r < ringYs.Length; r++)
            {
                mb.AddCylinder(metalSlot, new Vector3(0f, ringYs[r], 0f),
                    TankRadius + 0.055f, TankRadius + 0.055f, 0.09f, CylinderSides, metalKind, 0.25f + r * 0.12f,
                    capTop: false, capBot: false);
            }

            // Mái nón thấp (5,00..5,52 m) dùng vỏ sơn sáng + cổ nắp kiểm tra + ống thông hơi.
            float eaveR = TankRadius + 0.09f;
            float peakR = 0.22f;
            for (int i = 0; i < CylinderSides; i++)
            {
                float a0 = i * Mathf.PI * 2f / CylinderSides;
                float a1 = (i + 1) * Mathf.PI * 2f / CylinderSides;
                float u0 = (i / (float)CylinderSides) * 2f;
                float u1 = ((i + 1) / (float)CylinderSides) * 2f;
                Vector3 e0 = new Vector3(Mathf.Cos(a0) * eaveR, TankHeight, Mathf.Sin(a0) * eaveR);
                Vector3 e1 = new Vector3(Mathf.Cos(a1) * eaveR, TankHeight, Mathf.Sin(a1) * eaveR);
                Vector3 p0 = new Vector3(Mathf.Cos(a0) * peakR, RoofPeakHeight, Mathf.Sin(a0) * peakR);
                Vector3 p1 = new Vector3(Mathf.Cos(a1) * peakR, RoofPeakHeight, Mathf.Sin(a1) * peakR);
                mb.AddQuadUV(shellSlot, e0, p0, p1, e1,
                    new Vector2(u0, 0.88f), new Vector2(u0, 0.96f), new Vector2(u1, 0.96f), new Vector2(u1, 0.88f),
                    metalKind, 0.41f);
            }
            mb.AddCylinder(metalSlot, new Vector3(0f, RoofPeakHeight, 0f), peakR + 0.04f, peakR + 0.04f, 0.14f, 10, metalKind, 0.55f);
            mb.AddCylinder(rustSlot, new Vector3(-0.7f, TankHeight + 0.28f, 0.5f), 0.36f, 0.36f, 0.26f, 10, rustKind, 0.61f);
            mb.AddCylinder(rustSlot, new Vector3(0.45f, TankHeight + 0.36f, -0.35f), 0.09f, 0.09f, 0.68f, 8, rustKind, 0.72f);

            // Thang leo bảo trì ở cạnh -X (Unity x = -2,65 m, hướng nhìn rõ trong ảnh và gần bậc bờ bao).
            float lx = -(TankRadius + 0.15f);
            mb.AddBeam(metalSlot, new Vector3(lx, 0f, -0.22f), new Vector3(lx, TankHeight + 1.04f, -0.22f), 0.055f, 0.055f, metalKind, 0.3f);
            mb.AddBeam(metalSlot, new Vector3(lx, 0f, 0.22f), new Vector3(lx, TankHeight + 1.04f, 0.22f), 0.055f, 0.055f, metalKind, 0.3f);
            for (int r = 1; r <= 12; r++)
            {
                float ry = r * 0.40f;
                mb.AddBeam(metalSlot, new Vector3(lx, ry, -0.22f), new Vector3(lx, ry, 0.22f), 0.04f, 0.04f, metalKind, 0.4f);
            }
            // Thanh giằng neo thang vào thân bồn + tay vịn lối lên đỉnh.
            mb.AddBeam(metalSlot, new Vector3(lx, 2.0f, -0.22f), new Vector3(-TankRadius + 0.02f, 2.0f, -0.22f), 0.05f, 0.05f, metalKind, 0.42f);
            mb.AddBeam(metalSlot, new Vector3(lx, 2.0f, 0.22f), new Vector3(-TankRadius + 0.02f, 2.0f, 0.22f), 0.05f, 0.05f, metalKind, 0.42f);
            mb.AddBeam(metalSlot, new Vector3(lx, TankHeight + 1.04f, -0.22f), new Vector3(-2.36f, TankHeight + 1.04f, -0.22f), 0.05f, 0.05f, metalKind, 0.45f);
            mb.AddBeam(metalSlot, new Vector3(lx, TankHeight + 1.04f, 0.22f), new Vector3(-2.36f, TankHeight + 1.04f, 0.22f), 0.05f, 0.05f, metalKind, 0.45f);

            // Lan can bảo vệ quanh mép đỉnh bồn (chừa khe 0,44 m tại lối thang ở góc 180°).
            const int railPosts = 16;
            const float railR = TankRadius - 0.10f;
            float baseRailY = TankHeight + 0.02f;
            for (int i = 0; i < railPosts; i++)
            {
                float a0 = (i + 0.5f) * Mathf.PI * 2f / railPosts;
                float a1 = (i + 1.5f) * Mathf.PI * 2f / railPosts;
                Vector3 p0 = new Vector3(Mathf.Cos(a0) * railR, baseRailY, Mathf.Sin(a0) * railR);
                Vector3 p1 = new Vector3(Mathf.Cos(a1) * railR, baseRailY, Mathf.Sin(a1) * railR);
                mb.AddBeam(metalSlot, p0, p0 + Vector3.up * 1.02f, 0.05f, 0.05f, metalKind, 0.5f);
                // Chừa khe giữa trụ 7 và 8 (góc 180°, phía -X là lối vào thang).
                if (i == 7) continue;
                mb.AddBeam(metalSlot, p0 + Vector3.up * 0.52f, p1 + Vector3.up * 0.52f, 0.04f, 0.04f, metalKind, 0.55f);
                mb.AddBeam(metalSlot, p0 + Vector3.up * 1.02f, p1 + Vector3.up * 1.02f, 0.045f, 0.045f, metalKind, 0.6f);
            }
        }

        private static void BuildWreckTank(AirfieldMeshBuilder mb, int shellSlot, int metalSlot, int rustSlot)
        {
            int rustKind = MapLoader.WeatherKind("rust");
            int metalKind = MapLoader.WeatherKind("metal");
            const int rings = 4;

            var topH = new float[WreckSides + 1];
            var rimPush = new float[WreckSides + 1];
            for (int i = 0; i < WreckSides; i++)
            {
                float a = i * Mathf.PI * 2f / WreckSides;
                topH[i] = WreckRimHeights[i];
                // Móp sâu vào trong ở hai mảng hông/trước; mép rách uốn lượn nhẹ (≤ +0,05 m để bám khít khối va chạm).
                float dentA = Mathf.Exp(-Mathf.Pow(Mathf.DeltaAngle(a * Mathf.Rad2Deg, 102f) / 22f, 2f));
                float dentB = Mathf.Exp(-Mathf.Pow(Mathf.DeltaAngle(a * Mathf.Rad2Deg, 200f) / 20f, 2f));
                float lipNoise = Hash2(i, 19) * 0.12f - 0.07f;
                rimPush[i] = lipNoise - dentA * 0.40f - dentB * 0.34f;
            }
            topH[WreckSides] = topH[0];
            rimPush[WreckSides] = rimPush[0];

            // Vỏ bồn móp méo hai mặt (thấy cả trong lòng bị cháy đen ở trên, rỉ nâu cam và mảng sơn phồng ở dưới).
            for (int i = 0; i < WreckSides; i++)
            {
                float a0 = i * Mathf.PI * 2f / WreckSides;
                float a1 = (i + 1) * Mathf.PI * 2f / WreckSides;
                float u0 = (i / (float)WreckSides) * 2f;
                float u1 = ((i + 1) / (float)WreckSides) * 2f;
                Vector3 dir0 = new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0));
                Vector3 dir1 = new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1));

                for (int r = 0; r < rings; r++)
                {
                    float t0 = r / (float)rings;
                    float t1 = (r + 1) / (float)rings;
                    float y00 = topH[i] * t0;
                    float y01 = topH[i] * t1;
                    float y10 = topH[i + 1] * t0;
                    float y11 = topH[i + 1] * t1;

                    float r00 = TankRadius + rimPush[i] * Mathf.SmoothStep(0.15f, 1f, t0);
                    float r01 = TankRadius + rimPush[i] * Mathf.SmoothStep(0.15f, 1f, t1);
                    float r10 = TankRadius + rimPush[i + 1] * Mathf.SmoothStep(0.15f, 1f, t0);
                    float r11 = TankRadius + rimPush[i + 1] * Mathf.SmoothStep(0.15f, 1f, t1);

                    Vector3 p00 = dir0 * r00 + Vector3.up * y00;
                    Vector3 p01 = dir0 * r01 + Vector3.up * y01;
                    Vector3 p11 = dir1 * r11 + Vector3.up * y11;
                    Vector3 p10 = dir1 * r10 + Vector3.up * y10;

                    float v00 = Mathf.Clamp01(y00 / 3.5f);
                    float v01 = Mathf.Clamp01(y01 / 3.5f);
                    float v11 = Mathf.Clamp01(y11 / 3.5f);
                    float v10 = Mathf.Clamp01(y10 / 3.5f);

                    mb.AddQuadUV(shellSlot, p00, p01, p11, p10,
                        new Vector2(u0, v00), new Vector2(u0, v01), new Vector2(u1, v11), new Vector2(u1, v10),
                        rustKind, (i * 0.17f + r * 0.11f) % 1f, doubleSided: true);
                }
            }

            // Đáy bồn cháy rỉ + mảnh xà gồ/mái sập nghiêng trong lòng bồn (nhìn thấy qua vết xé).
            mb.AddCylinder(rustSlot, Vector3.zero, TankRadius - 0.06f, TankRadius - 0.06f, 0.14f, 16, rustKind, 0.91f);
            mb.AddBox(metalSlot, new Vector3(0.35f, 1.05f, -0.35f), new Vector3(2.8f, 0.09f, 2.3f), Quaternion.Euler(32f, 22f, -18f), metalKind, 0.66f);
            mb.AddBox(rustSlot, new Vector3(-0.55f, 0.62f, 0.45f), new Vector3(1.7f, 0.10f, 1.5f), Quaternion.Euler(-22f, 48f, 14f), rustKind, 0.77f);
            mb.AddBeam(metalSlot, new Vector3(-1.3f, 0.2f, -1.0f), new Vector3(1.1f, 2.2f, 0.9f), 0.10f, 0.10f, metalKind, 0.82f);

            // Tấm thép bong ra treo lửng ở mép rách và 2 tấm thép cong nằm cạnh trên nền bê tông trong bờ bao.
            AddCurvedDebrisPlate(mb, shellSlot, new Vector3(-1.68f, 1.35f, 1.48f), Quaternion.Euler(46f, -42f, 12f), 0.85f, 0.62f, 0.10f, rustKind, 0.72f);
            AddCurvedDebrisPlate(mb, shellSlot, new Vector3(-2.35f, 0.03f, 2.95f), Quaternion.Euler(3f, 28f, -4f), 1.45f, 0.95f, 0.09f, rustKind, 0.35f);
            AddCurvedDebrisPlate(mb, shellSlot, new Vector3(-0.45f, 0.03f, 3.35f), Quaternion.Euler(-3f, -52f, 5f), 1.20f, 0.80f, 0.08f, rustKind, 0.55f);
        }

        private static void AddCurvedDebrisPlate(
            AirfieldMeshBuilder mb, int slot, Vector3 center, Quaternion rot,
            float width, float length, float bend, int kind, float vBase)
        {
            const int segs = 3;
            for (int s = 0; s < segs; s++)
            {
                float t0 = s / (float)segs - 0.5f;
                float t1 = (s + 1) / (float)segs - 0.5f;
                float z0 = t0 * length;
                float z1 = t1 * length;
                float y0 = (t0 * t0) * bend * 4f;
                float y1 = (t1 * t1) * bend * 4f;

                Vector3 a = center + rot * new Vector3(-width * 0.5f, y0, z0);
                Vector3 b = center + rot * new Vector3(-width * 0.5f, y1, z1);
                Vector3 c = center + rot * new Vector3(width * 0.5f, y1, z1);
                Vector3 d = center + rot * new Vector3(width * 0.5f, y0, z0);
                mb.AddQuadUV(slot, a, b, c, d,
                    new Vector2(0f, vBase), new Vector2(0f, Mathf.Clamp01(vBase + 0.25f)),
                    new Vector2(0.5f, Mathf.Clamp01(vBase + 0.25f)), new Vector2(0.5f, vBase),
                    kind, 0.44f, doubleSided: true);
            }
        }

        private static void BuildPipesAndValves(AirfieldMeshBuilder mb, int metalSlot, int rustSlot, bool destroyed)
        {
            int metalKind = MapLoader.WeatherKind("metal");
            int rustKind = MapLoader.WeatherKind("rust");
            float[] xs = { -0.85f, -1.35f }; // content +0,85 / +1,35 -> Unity -0,85 / -1,35

            for (int i = 0; i < xs.Length; i++)
            {
                float x = xs[i];
                float endZ = destroyed ? 3.55f : 4.45f;
                mb.AddBeam(rustSlot, new Vector3(x, 0.42f, 2.35f), new Vector3(x, 0.42f, endZ), 0.22f, 0.22f, rustKind, 0.2f + i * 0.3f);
                float vz = destroyed ? 3.35f : 3.65f;
                mb.AddCylinder(metalSlot, new Vector3(x, 0.42f, vz), 0.10f, 0.10f, 0.52f, 8, metalKind, 0.4f);
                mb.AddCylinder(rustSlot, new Vector3(x, 0.94f, vz), 0.24f, 0.24f, 0.06f, 8, rustKind, 0.5f);
                mb.AddBox(metalSlot, new Vector3(x, 0.18f, 3.0f), new Vector3(0.32f, 0.36f, 0.28f), Quaternion.identity, metalKind, 0.6f);
            }
        }

        private static float Hash2(int x, int y)
        {
            float v = Mathf.Sin(x * 127.1f + y * 311.7f) * 43758.545f;
            return v - Mathf.Floor(v);
        }

        /// <summary>Vỏ thép sơn trắng ngà/xám, đường hàn ngang-dọc, vạch cảnh báo và vết rỉ chảy dọc.</summary>
        private static Texture2D PaintIntactShellTex(LoadedMap loaded)
        {
            const int w = 512, h = 256;
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                float v = (y + 0.5f) / h;
                int course = Mathf.Min(3, Mathf.FloorToInt(v * 4f));
                float seamDistV = Mathf.Min(Mathf.Abs(v - 0.25f), Mathf.Min(Mathf.Abs(v - 0.50f), Mathf.Abs(v - 0.75f)));
                bool hSeam = seamDistV < 0.008f || v > 0.985f;
                bool hazardRed = v >= 0.70f && v <= 0.79f;
                bool hazardTrim = (v >= 0.682f && v < 0.70f) || (v > 0.79f && v <= 0.808f);

                for (int x = 0; x < w; x++)
                {
                    float u = (x + 0.5f) / w;
                    float sheetU = (u * 4f + (course % 2 == 1 ? 0.5f : 0f)) % 1f;
                    int sheetIdx = Mathf.FloorToInt(u * 4f + (course % 2 == 1 ? 0.5f : 0f));
                    bool vSeam = sheetU < 0.014f || sheetU > 0.986f;

                    // Nền thép sơn trắng ngà / xám nhạt với biến thiên nhẹ giữa từng tấm tôn.
                    float sheetTone = 0.95f + 0.07f * Hash2(sheetIdx, course);
                    float grain = (Hash2(x, y) - 0.5f) * 0.025f;
                    Color c = new Color(0.84f * sheetTone + grain, 0.83f * sheetTone + grain, 0.79f * sheetTone + grain, 1f);

                    if (hazardRed) c = new Color(0.76f + grain, 0.19f, 0.13f, 1f);
                    else if (hazardTrim) c = new Color(0.86f + grain, 0.63f, 0.14f, 1f);

                    if (hSeam || vSeam)
                        c *= new Color(0.62f, 0.61f, 0.59f, 1f);

                    // Vệt rỉ nâu cam chảy dọc từ các đường hàn ngang và mép trên.
                    float dripSeed = Mathf.Sin(u * 62.83f) * 0.5f + Mathf.Sin(u * 157.08f + 1.3f) * 0.35f + Mathf.Sin(u * 314.16f + 2.1f) * 0.15f;
                    float rust = 0f;
                    foreach (float sy in new[] { 0.98f, 0.75f, 0.50f, 0.25f })
                    {
                        if (v <= sy)
                        {
                            float len = 0.05f + 0.16f * Mathf.Clamp01(dripSeed * 0.8f + 0.5f);
                            float d = (sy - v) / len;
                            if (d < 1f)
                            {
                                float colMask = Mathf.SmoothStep(0.18f, 0.72f, dripSeed * 0.5f + 0.5f);
                                rust = Mathf.Max(rust, (1f - d) * colMask * 0.75f);
                            }
                        }
                    }
                    if (v < 0.07f) rust = Mathf.Max(rust, (1f - v / 0.07f) * 0.45f);
                    if (rust > 0.01f)
                        c = Color.Lerp(c, new Color(0.45f, 0.22f, 0.11f, 1f), rust);

                    px[y * w + x] = c;
                }
            }
            return BuildTexture("Airfield_FuelTankIntactTex", w, h, px, TextureWrapMode.Repeat, TextureWrapMode.Clamp, loaded);
        }

        private static float Hash3(int x, int y, int seed)
        {
            unchecked
            {
                int h = x * 374761393 + y * 668265263 + seed * 1442695041;
                h = (h ^ (h >> 13)) * 1274126177;
                return ((h ^ (h >> 16)) & 0xffffff) / 16777215f;
            }
        }

        private static float PeriodicNoiseU(float x, float y, int periodX, int seed)
        {
            int x0 = Mathf.FloorToInt(x);
            int y0 = Mathf.FloorToInt(y);
            float fx = x - x0;
            float fy = y - y0;
            fx = fx * fx * (3f - 2f * fx);
            fy = fy * fy * (3f - 2f * fy);
            int wx0 = ((x0 % periodX) + periodX) % periodX;
            int wx1 = (wx0 + 1) % periodX;
            float a = Hash3(wx0, y0, seed);
            float b = Hash3(wx1, y0, seed);
            float c = Hash3(wx0, y0 + 1, seed);
            float d = Hash3(wx1, y0 + 1, seed);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
        }

        private static float FbmPeriodicU(float u, float v, int basePeriodU, float basePeriodV, int octaves, int seed)
        {
            float sum = 0f, amp = 0.5f, norm = 0f;
            int pu = basePeriodU;
            float pv = basePeriodV;
            for (int o = 0; o < octaves; o++)
            {
                sum += amp * PeriodicNoiseU(u * pu, v * pv, pu, seed + o * 53);
                norm += amp;
                amp *= 0.5f;
                pu *= 2;
                pv *= 2f;
            }
            return sum / norm;
        }

        /// <summary>Vỏ bồn cháy vỡ: rỉ nâu cam không đều, mảng sơn phồng loang nhiều tầng, muội đen loang xuống và vệt nước.</summary>
        private static Texture2D PaintWreckShellTex(LoadedMap loaded)
        {
            const int w = 512, h = 256;
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                float v = (y + 0.5f) / h;
                for (int x = 0; x < w; x++)
                {
                    float u = (x + 0.5f) / w;
                    float grain = (Hash3(x, y, 7) - 0.5f) * 0.035f;

                    // 1. Nền rỉ nâu cam không đều nhiều tầng (thép cháy sẫm pha rỉ đỏ nâu và rỉ cam sáng).
                    float rustMacro = FbmPeriodicU(u, v, 5, 3f, 5, 11);
                    float rustMicro = FbmPeriodicU(u, v, 14, 8f, 4, 29);
                    Color c = Color.Lerp(new Color(0.24f, 0.12f, 0.07f, 1f), new Color(0.45f, 0.18f, 0.08f, 1f), rustMacro);
                    float orangeMask = Mathf.SmoothStep(0.48f, 0.78f, rustMicro);
                    c = Color.Lerp(c, new Color(0.58f, 0.27f, 0.09f, 1f), orangeMask * 0.72f);

                    // Đường hàn hơi lượn mờ.
                    float seamWarp = (FbmPeriodicU(u, v, 6, 2f, 2, 43) - 0.5f) * 0.012f;
                    if (Mathf.Abs(v - 0.33f + seamWarp) < 0.008f || Mathf.Abs(v - 0.66f + seamWarp) < 0.008f)
                        c *= 0.72f;

                    // 2. Mảng sơn phồng loang không đều (nhiễu nhiều tầng méo miền, chủ yếu vùng dưới-giữa thân).
                    float wu = u + (FbmPeriodicU(u, v, 4, 3f, 3, 71) - 0.5f) * 0.16f;
                    float wv = v + (FbmPeriodicU(u, v, 4, 3f, 3, 89) - 0.5f) * 0.16f;
                    float paintField = FbmPeriodicU(wu, wv, 4, 3f, 5, 103);
                    float paintHeightFade = 1f - Mathf.SmoothStep(0.45f, 0.78f, v + (FbmPeriodicU(u, v, 5, 2f, 3, 121) - 0.5f) * 0.20f);
                    float paintScore = paintField * (0.45f + 0.65f * paintHeightFade);
                    if (paintScore > 0.50f)
                    {
                        float blister = FbmPeriodicU(u, v, 24, 14f, 3, 137);
                        float edgeDark = Mathf.SmoothStep(0.50f, 0.555f, paintScore);
                        Color scorchedRim = new Color(0.20f, 0.15f, 0.12f, 1f);
                        Color blisterPaint = new Color(0.48f + (blister - 0.5f) * 0.18f, 0.45f + (blister - 0.5f) * 0.16f, 0.39f + (blister - 0.5f) * 0.14f, 1f);
                        Color paintCol = Color.Lerp(scorchedRim, blisterPaint, edgeDark);
                        c = Color.Lerp(c, paintCol, Mathf.SmoothStep(0.50f, 0.56f, paintScore));
                    }

                    // 3. Vệt nước chảy dọc từ đường hàn và phần trên xuống (độ phân giải ngang cao, dọc kéo dài).
                    float streakCol = FbmPeriodicU(u, v * 0.18f, 20, 2f, 4, 251);
                    float streakVar = FbmPeriodicU(u, v, 10, 5f, 3, 277);
                    float streak = Mathf.SmoothStep(0.56f, 0.80f, streakCol) * (0.35f + 0.65f * streakVar);
                    if (streak > 0.01f)
                        c = Color.Lerp(c, new Color(c.r * 0.56f, c.g * 0.54f, c.b * 0.52f, 1f), streak * 0.68f);

                    // 4. Muội đen ở trên loang xuống thành từng vạt/lưỡi khói không đều.
                    float sootEdge = 0.36f
                        + (FbmPeriodicU(u, 0.5f, 4, 1f, 4, 173) - 0.5f) * 0.32f
                        - FbmPeriodicU(u, v * 0.30f, 12, 2f, 4, 199) * 0.22f;
                    float sootMask = Mathf.SmoothStep(sootEdge - 0.12f, sootEdge + 0.20f, v);
                    float sootBreakup = 0.68f + 0.48f * FbmPeriodicU(u, v, 7, 4f, 4, 223);
                    sootMask = Mathf.Clamp01(sootMask * sootBreakup);
                    Color sootCol = new Color(0.085f + grain * 0.4f, 0.075f + grain * 0.4f, 0.070f + grain * 0.4f, 1f);
                    c = Color.Lerp(c, sootCol, sootMask);

                    c.r = Mathf.Clamp01(c.r + grain);
                    c.g = Mathf.Clamp01(c.g + grain * 0.8f);
                    c.b = Mathf.Clamp01(c.b + grain * 0.6f);
                    px[y * w + x] = c;
                }
            }
            return BuildTexture("Airfield_FuelTankWreckTex", w, h, px, TextureWrapMode.Repeat, TextureWrapMode.Clamp, loaded);
        }

        private static Texture2D BuildTexture(
            string name, int w, int h, Color32[] px, TextureWrapMode wrapU, TextureWrapMode wrapV, LoadedMap loaded)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, true)
            {
                name = name,
                wrapModeU = wrapU,
                wrapModeV = wrapV,
                filterMode = FilterMode.Bilinear,
                anisoLevel = 4,
            };
            tex.SetPixels32(px);
            tex.Apply(true, true);
            loaded?.TrackAsset(tex);
            return tex;
        }
    }
}
