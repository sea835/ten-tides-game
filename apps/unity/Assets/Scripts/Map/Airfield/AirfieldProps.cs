using System.Collections.Generic;
using UnityEngine;

namespace TenTides.Map.Airfield
{
    /// <summary>
    /// Xe kéo bom đặt trên sân đỗ (≤ 600 tam giác, ≤ 4 draw call).
    /// </summary>
    public static class AirfieldBombCart
    {
        public const int MaxTriangles = 600;

        private static readonly BoxPlacement[] CachedBoxes =
        {
            AirfieldMeshBuilder.Box(0f, 0.44f, 0f, 1.30f, 0.88f, 2.40f, "metal", "#5a624f", part: "prop"),
        };

        public static IReadOnlyList<BoxPlacement> Boxes => CachedBoxes;

        public static GameObject Build(
            Transform parent,
            IReadOnlyDictionary<string, Material> surfaceMaterials = null,
            LoadedMap loaded = null,
            bool withColliders = false)
        {
            var mats = new AirfieldMaterials(AirfieldMaterials.Wrap(surfaceMaterials), loaded);
            int layer = parent != null ? parent.gameObject.layer : 0;
            var root = new GameObject("AirfieldBombCart");
            root.layer = layer;
            if (parent != null) root.transform.SetParent(parent, false);

            var mb = new AirfieldMeshBuilder();
            int frameSlot = mb.AddSlot(mats.Surface("metal", "#5a624f"));
            int bombSlot = mb.AddSlot(mats.Surface("metal", "#455238"));
            int darkSlot = mb.AddSlot(mats.Surface("rust", "#262523"));
            int mk = MapLoader.WeatherKind("metal");
            int rk = MapLoader.WeatherKind("rust");

            // Khung sàn xe kéo và càng kéo phía trước.
            mb.AddBox(frameSlot, new Vector3(0f, 0.36f, -0.08f), new Vector3(1.22f, 0.10f, 2.05f), Quaternion.identity, mk, 0.13f);
            mb.AddBeam(frameSlot, new Vector3(-0.35f, 0.32f, 0.92f), new Vector3(0f, 0.38f, 1.42f), 0.06f, 0.06f, mk, 0.21f);
            mb.AddBeam(frameSlot, new Vector3(0.35f, 0.32f, 0.92f), new Vector3(0f, 0.38f, 1.42f), 0.06f, 0.06f, mk, 0.22f);

            // 4 bánh cao su.
            for (int sx = -1; sx <= 1; sx += 2)
            {
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    AddWheel(mb, darkSlot, new Vector3(sx * 0.56f, 0.20f, sz * 0.72f - 0.08f), 0.20f, 0.12f, rk);
                }
            }

            // 2 quả bom nằm trên giá đỡ hình V.
            for (int sx = -1; sx <= 1; sx += 2)
            {
                float bx = sx * 0.30f;
                mb.AddBox(darkSlot, new Vector3(bx, 0.46f, -0.52f), new Vector3(0.38f, 0.12f, 0.12f), Quaternion.identity, rk, 0.31f);
                mb.AddBox(darkSlot, new Vector3(bx, 0.46f, 0.35f), new Vector3(0.38f, 0.12f, 0.12f), Quaternion.identity, rk, 0.35f);
                AddHorizontalBomb(mb, bombSlot, darkSlot, new Vector3(bx, 0.66f, -0.10f), mk, rk);
            }

            mb.Emit(root.transform, "BombCartMesh", loaded, layer);
            if (withColliders) AirfieldMeshBuilder.CreateColliders(root.transform, CachedBoxes, layer);
            return root;
        }

        private static void AddWheel(AirfieldMeshBuilder mb, int slot, Vector3 center, float radius, float width, int kind)
        {
            const int sides = 8;
            for (int i = 0; i < sides; i++)
            {
                float a0 = i * Mathf.PI * 2f / sides;
                float a1 = (i + 1) * Mathf.PI * 2f / sides;
                Vector3 cL = center + new Vector3(-width * 0.5f, 0f, 0f);
                Vector3 cR = center + new Vector3(width * 0.5f, 0f, 0f);
                Vector3 p0L = cL + new Vector3(0f, Mathf.Sin(a0) * radius, Mathf.Cos(a0) * radius);
                Vector3 p1L = cL + new Vector3(0f, Mathf.Sin(a1) * radius, Mathf.Cos(a1) * radius);
                Vector3 p0R = cR + new Vector3(0f, Mathf.Sin(a0) * radius, Mathf.Cos(a0) * radius);
                Vector3 p1R = cR + new Vector3(0f, Mathf.Sin(a1) * radius, Mathf.Cos(a1) * radius);
                mb.AddQuad(slot, p0L, p1L, p1R, p0R, kind, 0.4f);
                if (i % 2 == 0)
                {
                    float a2 = (i + 2) * Mathf.PI * 2f / sides;
                    Vector3 p2L = cL + new Vector3(0f, Mathf.Sin(a2) * radius, Mathf.Cos(a2) * radius);
                    Vector3 p2R = cR + new Vector3(0f, Mathf.Sin(a2) * radius, Mathf.Cos(a2) * radius);
                    mb.AddQuad(slot, cL, p0L, p1L, p2L, kind, 0.4f);
                    mb.AddQuad(slot, cR, p2R, p1R, p0R, kind, 0.4f);
                }
            }
        }

        private static void AddHorizontalBomb(AirfieldMeshBuilder mb, int bodySlot, int finSlot, Vector3 center, int mk, int rk)
        {
            const int sides = 8;
            float[] zs = { -0.85f, -0.55f, 0.35f, 0.68f, 0.85f };
            float[] rs = { 0.14f, 0.18f, 0.18f, 0.12f, 0.03f };
            for (int r = 0; r < zs.Length - 1; r++)
            {
                for (int s = 0; s < sides; s++)
                {
                    float a0 = s * Mathf.PI * 2f / sides;
                    float a1 = (s + 1) * Mathf.PI * 2f / sides;
                    Vector3 p00 = center + new Vector3(Mathf.Cos(a0) * rs[r], Mathf.Sin(a0) * rs[r], zs[r]);
                    Vector3 p01 = center + new Vector3(Mathf.Cos(a1) * rs[r], Mathf.Sin(a1) * rs[r], zs[r]);
                    Vector3 p11 = center + new Vector3(Mathf.Cos(a1) * rs[r + 1], Mathf.Sin(a1) * rs[r + 1], zs[r + 1]);
                    Vector3 p10 = center + new Vector3(Mathf.Cos(a0) * rs[r + 1], Mathf.Sin(a0) * rs[r + 1], zs[r + 1]);
                    mb.AddQuad(bodySlot, p00, p01, p11, p10, mk, 0.5f);
                }
            }
            // Cánh đuôi chữ thập.
            mb.AddBox(finSlot, center + new Vector3(0f, 0f, -0.78f), new Vector3(0.36f, 0.03f, 0.24f), Quaternion.identity, rk, 0.6f);
            mb.AddBox(finSlot, center + new Vector3(0f, 0f, -0.78f), new Vector3(0.03f, 0.36f, 0.24f), Quaternion.identity, rk, 0.6f);
        }
    }

    /// <summary>
    /// Thang lên khoang lái máy bay (≤ 600 tam giác, bậc ≤ 0,33 m, ≤ 4 draw call).
    /// </summary>
    public static class AirfieldCockpitLadder
    {
        public const int MaxTriangles = 600;
        private const int Steps = 7;
        private const float StepRise = 0.32f;
        private const float StepTread = 0.22f;

        private static readonly BoxPlacement[] CachedBoxes = BuildBoxes();
        public static IReadOnlyList<BoxPlacement> Boxes => CachedBoxes;

        private static BoxPlacement[] BuildBoxes()
        {
            var list = new List<BoxPlacement>(10);
            for (int i = 0; i < Steps; i++)
            {
                float y = (i + 0.5f) * StepRise;
                float z = -0.75f + i * StepTread;
                list.Add(AirfieldMeshBuilder.Box(0f, y, z, 0.86f, StepRise, StepTread + 0.04f, "metal", "#c89a2c", part: "floor"));
            }
            list.Add(AirfieldMeshBuilder.Box(0f, Steps * StepRise - 0.12f, 0.78f, 0.86f, 0.24f, 0.55f, "metal", "#c89a2c", part: "floor"));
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
            var root = new GameObject("AirfieldCockpitLadder");
            root.layer = layer;
            if (parent != null) root.transform.SetParent(parent, false);

            var mb = new AirfieldMeshBuilder();
            int frameSlot = mb.AddSlot(mats.Surface("metal", "#c89a2c"));
            int darkSlot = mb.AddSlot(mats.Surface("rust", "#2c2b29"));
            int mk = MapLoader.WeatherKind("metal");
            int rk = MapLoader.WeatherKind("rust");

            float topY = Steps * StepRise;
            // Hai thanh dọc nghiêng + hai chân sau đứng + thanh giằng ngang.
            for (int s = -1; s <= 1; s += 2)
            {
                float x = s * 0.41f;
                mb.AddBeam(frameSlot, new Vector3(x, 0.05f, -0.82f), new Vector3(x, topY, 0.62f), 0.06f, 0.06f, mk, 0.2f);
                mb.AddBeam(frameSlot, new Vector3(x, 0.05f, 0.98f), new Vector3(x, topY, 0.98f), 0.06f, 0.06f, mk, 0.3f);
                mb.AddBeam(frameSlot, new Vector3(x, 0.08f, -0.80f), new Vector3(x, 0.08f, 0.98f), 0.06f, 0.06f, mk, 0.35f);
                // Tay vịn trên đỉnh.
                mb.AddBeam(frameSlot, new Vector3(x, topY, 0.56f), new Vector3(x, topY + 0.72f, 0.56f), 0.045f, 0.045f, mk, 0.4f);
                mb.AddBeam(frameSlot, new Vector3(x, topY + 0.72f, 0.56f), new Vector3(x, topY + 0.72f, 1.00f), 0.045f, 0.045f, mk, 0.4f);
            }

            // 7 bậc thang + sàn trên.
            for (int i = 0; i < Steps; i++)
            {
                float y = (i + 1) * StepRise - 0.03f;
                float z = -0.75f + i * StepTread;
                mb.AddBox(darkSlot, new Vector3(0f, y, z), new Vector3(0.76f, 0.05f, StepTread), Quaternion.identity, rk, 0.5f);
            }
            mb.AddBox(darkSlot, new Vector3(0f, topY - 0.03f, 0.78f), new Vector3(0.82f, 0.07f, 0.52f), Quaternion.identity, rk, 0.6f);

            mb.Emit(root.transform, "CockpitLadderMesh", loaded, layer);
            if (withColliders) AirfieldMeshBuilder.CreateColliders(root.transform, CachedBoxes, layer);
            return root;
        }
    }

    /// <summary>
    /// Chồng thùng hàng quân sự / đạn dược làm chỗ nấp thấp (≤ 600 tam giác, ≤ 4 draw call).
    /// </summary>
    public static class AirfieldCrateStack
    {
        public const int MaxTriangles = 600;

        private static readonly BoxPlacement[] CachedBoxes =
        {
            AirfieldMeshBuilder.Box(0f, 0.375f, 0f, 1.65f, 0.75f, 1.50f, "wood", "#7f6340", part: "prop"),
            AirfieldMeshBuilder.Box(0.15f, 1.05f, -0.05f, 0.90f, 0.60f, 0.85f, "wood", "#735a39", rot: 0.22f, part: "prop"),
        };

        public static IReadOnlyList<BoxPlacement> Boxes => CachedBoxes;

        public static GameObject Build(
            Transform parent,
            IReadOnlyDictionary<string, Material> surfaceMaterials = null,
            LoadedMap loaded = null,
            bool withColliders = false)
        {
            var mats = new AirfieldMaterials(AirfieldMaterials.Wrap(surfaceMaterials), loaded);
            int layer = parent != null ? parent.gameObject.layer : 0;
            var root = new GameObject("AirfieldCrateStack");
            root.layer = layer;
            if (parent != null) root.transform.SetParent(parent, false);

            var mb = new AirfieldMeshBuilder();
            int woodSlot = mb.AddSlot(mats.Surface("wood", "#7f6340"));
            int strapSlot = mb.AddSlot(mats.Surface("metal", "#454a42"));
            int wk = MapLoader.WeatherKind("wood");
            int mk = MapLoader.WeatherKind("metal");

            // 3 thùng hàng tầng dưới + 1 thùng đặt chéo tầng trên.
            AddCrate(mb, woodSlot, strapSlot, new Vector3(-0.42f, 0.375f, -0.34f), new Vector3(0.78f, 0.75f, 0.78f), Quaternion.identity, wk, mk, 0.12f);
            AddCrate(mb, woodSlot, strapSlot, new Vector3(0.42f, 0.375f, -0.32f), new Vector3(0.76f, 0.75f, 0.80f), Quaternion.Euler(0f, 4f, 0f), wk, mk, 0.34f);
            AddCrate(mb, woodSlot, strapSlot, new Vector3(-0.02f, 0.34f, 0.38f), new Vector3(1.52f, 0.68f, 0.68f), Quaternion.Euler(0f, -2f, 0f), wk, mk, 0.56f);
            AddCrate(mb, woodSlot, strapSlot, new Vector3(-0.15f, 1.05f, -0.05f), new Vector3(0.88f, 0.60f, 0.82f), Quaternion.Euler(0f, -0.22f * Mathf.Rad2Deg, 0f), wk, mk, 0.78f);

            mb.Emit(root.transform, "CrateStackMesh", loaded, layer);
            if (withColliders) AirfieldMeshBuilder.CreateColliders(root.transform, CachedBoxes, layer);
            return root;
        }

        private static void AddCrate(
            AirfieldMeshBuilder mb, int woodSlot, int strapSlot,
            Vector3 center, Vector3 size, Quaternion rot, int wk, int mk, float seed)
        {
            mb.AddBox(woodSlot, center, size, rot, wk, seed);
            // Đai thép quanh hai đầu thùng.
            float xOff = size.x * 0.34f;
            for (int s = -1; s <= 1; s += 2)
            {
                mb.AddBox(strapSlot, center + rot * new Vector3(s * xOff, 0f, 0f), new Vector3(0.05f, size.y + 0.02f, size.z + 0.02f), rot, mk, seed);
            }
        }
    }

    /// <summary>
    /// Bình chữa cháy xe đẩy sân bay (≤ 600 tam giác, ≤ 4 draw call).
    /// </summary>
    public static class AirfieldExtinguisher
    {
        public const int MaxTriangles = 600;

        private static readonly BoxPlacement[] CachedBoxes =
        {
            AirfieldMeshBuilder.Box(0f, 0.625f, 0f, 0.65f, 1.25f, 0.65f, "metal", "#b22922", part: "prop"),
        };

        public static IReadOnlyList<BoxPlacement> Boxes => CachedBoxes;

        public static GameObject Build(
            Transform parent,
            IReadOnlyDictionary<string, Material> surfaceMaterials = null,
            LoadedMap loaded = null,
            bool withColliders = false)
        {
            var mats = new AirfieldMaterials(AirfieldMaterials.Wrap(surfaceMaterials), loaded);
            int layer = parent != null ? parent.gameObject.layer : 0;
            var root = new GameObject("AirfieldExtinguisher");
            root.layer = layer;
            if (parent != null) root.transform.SetParent(parent, false);

            var mb = new AirfieldMeshBuilder();
            int redSlot = mb.AddSlot(mats.Surface("metal", "#b22922"));
            int brassSlot = mb.AddSlot(mats.Surface("rust", "#a88638"));
            int darkSlot = mb.AddSlot(mats.Surface("metal", "#282828"));
            int mk = MapLoader.WeatherKind("metal");
            int rk = MapLoader.WeatherKind("rust");

            // Bình trụ đỏ + chỏm cầu vát + van đồng trên đỉnh.
            mb.AddCylinder(redSlot, new Vector3(0f, 0.14f, 0f), 0.19f, 0.19f, 0.86f, 10, mk, 0.19f);
            mb.AddCylinder(redSlot, new Vector3(0f, 1.00f, 0f), 0.19f, 0.08f, 0.14f, 10, mk, 0.25f);
            mb.AddCylinder(brassSlot, new Vector3(0f, 1.14f, 0f), 0.045f, 0.045f, 0.10f, 6, rk, 0.4f);

            // Khung đẩy phía sau và tay cầm.
            for (int s = -1; s <= 1; s += 2)
            {
                mb.AddBeam(darkSlot, new Vector3(s * 0.22f, 0.14f, -0.22f), new Vector3(s * 0.22f, 1.18f, -0.24f), 0.04f, 0.04f, mk, 0.5f);
            }
            mb.AddBeam(darkSlot, new Vector3(-0.22f, 1.18f, -0.24f), new Vector3(0.22f, 1.18f, -0.24f), 0.04f, 0.04f, mk, 0.5f);
            mb.AddBox(darkSlot, new Vector3(0f, 0.08f, 0.04f), new Vector3(0.46f, 0.05f, 0.42f), Quaternion.identity, mk, 0.6f);

            // Hai bánh xe và loa phun vòi mềm.
            for (int s = -1; s <= 1; s += 2)
            {
                mb.AddBox(darkSlot, new Vector3(s * 0.26f, 0.14f, -0.22f), new Vector3(0.06f, 0.28f, 0.28f), Quaternion.identity, mk, 0.7f);
            }
            mb.AddBeam(darkSlot, new Vector3(0.05f, 1.18f, 0.02f), new Vector3(0.22f, 0.72f, 0.14f), 0.035f, 0.035f, mk, 0.8f);
            mb.AddCylinder(darkSlot, new Vector3(0.22f, 0.56f, 0.16f), 0.055f, 0.025f, 0.18f, 6, mk, 0.8f);

            mb.Emit(root.transform, "ExtinguisherMesh", loaded, layer);
            if (withColliders) AirfieldMeshBuilder.CreateColliders(root.transform, CachedBoxes, layer);
            return root;
        }
    }
}
