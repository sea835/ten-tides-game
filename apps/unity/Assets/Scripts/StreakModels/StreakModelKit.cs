// Bộ dựng mô hình chi viện dùng chung cho AirView (UAV/TOW) và DestructionView (UAV/TOW/thùng dù): một bản duy nhất trong asmdef
// TenTides.StreakModels (trước đây hai bản sao giống hệt ở Air/Models và Destruction/Models).
// Hình dáng/kích thước theo bản web — TS: apps/client/src/game/battle/StreakWorld.tsx dòng 72–95 (UAV), 152–179 (TOW);
// apps/client/src/game/battle/Airdrops.tsx (thùng thả dù).
using System.Collections.Generic;
using TenTides.Settings;
using UnityEngine;
using UnityEngine.Rendering;

namespace TenTides.StreakModels
{
    /// <summary>Vùng UV trong atlas PBR 512x512 của mô hình chi viện (UAV, TOW, thùng dù).</summary>
    public readonly struct StreakModelRect
    {
        public readonly float UMin, VMin, UMax, VMax;

        public StreakModelRect(float uMin, float vMin, float uMax, float vMax)
        {
            UMin = uMin; VMin = vMin; UMax = uMax; VMax = vMax;
        }

        public Vector2 Map(float u, float v) => new Vector2(Mathf.Lerp(UMin, UMax, u), Mathf.Lerp(VMin, VMax, v));
    }

    /// <summary>Bảng vùng atlas: sơn UAV xám có đường ghép tấm, xám đậm, ô liu TOW, thép, gỗ ván, sơn đỏ tróc, dây đai,
    /// vải dù đỏ/trắng, vạch vàng, ống kính, bảng chữ in và dây dù.</summary>
    public static class StreakModelRegions
    {
        public static readonly StreakModelRect UavPaint = new StreakModelRect(0.01f, 0.01f, 0.99f, 0.21f);
        public static readonly StreakModelRect UavDark = new StreakModelRect(0.01f, 0.23f, 0.99f, 0.33f);
        public static readonly StreakModelRect Olive = new StreakModelRect(0.01f, 0.35f, 0.99f, 0.45f);
        public static readonly StreakModelRect Steel = new StreakModelRect(0.01f, 0.47f, 0.99f, 0.55f);
        public static readonly StreakModelRect Wood = new StreakModelRect(0.01f, 0.57f, 0.99f, 0.75f);
        public static readonly StreakModelRect RedPaint = new StreakModelRect(0.01f, 0.77f, 0.99f, 0.83f);
        public static readonly StreakModelRect Webbing = new StreakModelRect(0.01f, 0.85f, 0.99f, 0.90f);
        public static readonly StreakModelRect CanopyRed = new StreakModelRect(0.01f, 0.92f, 0.19f, 0.99f);
        public static readonly StreakModelRect CanopyWhite = new StreakModelRect(0.21f, 0.92f, 0.39f, 0.99f);
        public static readonly StreakModelRect Yellow = new StreakModelRect(0.41f, 0.92f, 0.53f, 0.99f);
        public static readonly StreakModelRect Lens = new StreakModelRect(0.55f, 0.92f, 0.65f, 0.99f);
        public static readonly StreakModelRect Stencil = new StreakModelRect(0.67f, 0.92f, 0.85f, 0.99f);
        public static readonly StreakModelRect Cord = new StreakModelRect(0.87f, 0.92f, 0.99f, 0.99f);
    }

    /// <summary>
    /// Dựng mesh UAV, tên lửa TOW và thùng thả dù bằng code (vát cạnh, mặt cắt cánh, thân lofted, dù nhiều múi hai mặt),
    /// tất cả dùng chung một vật liệu atlas PBR (albedo + normal + metallic/smoothness/AO) → SRP Batcher gộp được.
    /// Mỗi vật ≤ 3 draw call: UAV = thân + đĩa cánh quạt mờ + đèn nháy; TOW = thân + lửa đuôi; thùng dù = thùng + tán dù + dây.
    /// Giữ đúng tên điểm gắn cũ (Beacon, CrateGroup, ChuteGroup, LinesGroup); collider do nơi gọi tạo như trước.
    /// </summary>
    public sealed class StreakModelKit
    {
        public const string BeaconName = "Beacon";
        public const string FlameName = "MissileFlame";

        /// <summary>Đỉnh khung thùng so với tâm CrateGroup (thùng cao 1,0 m, tâm ở giữa).</summary>
        private const float CrateHalf = 0.5f;
        private const int CanopyGores = 16;

        private readonly List<Object> _owned;
        private Material _bodyMat;
        private Material _discMat;
        private Material _beaconMat;
        private Material _flameMat;

        private Mesh _uavBody;
        private Mesh _uavDisc;
        private Mesh _uavBeacon;
        private Mesh _towBody;
        private Mesh _towFlame;
        private Mesh _crate;
        private Mesh _canopy;
        private Mesh _lines;
        private float _linesChuteY = float.NaN;

        private StreakModelKit(List<Object> owned)
        {
            _owned = owned;
        }

        /// <summary>Tạo bộ dựng; mọi mesh/vật liệu tạo ra được thêm vào <paramref name="ownedAssets"/> để chủ sở hữu tự huỷ.
        /// Texture atlas dùng chung trong cả phiên (sinh một lần, xem StreakModelAtlas).</summary>
        public static StreakModelKit Create(List<Object> ownedAssets) => new StreakModelKit(ownedAssets ?? new List<Object>());

        public Material BodyMaterial
        {
            get { EnsureMaterials(); return _bodyMat; }
        }

        // ───────────────────────────── UAV ─────────────────────────────

        /// <summary>Gắn mô hình UAV (thân + cánh thẳng 9 m + đuôi chữ V + cánh quạt đẩy + cụm cảm biến) vào <paramref name="root"/>.
        /// Mũi theo +Z. Trả GameObject đèn đỏ nháy (tên "Beacon", ở (0, -0,4, 0) như bản web).</summary>
        public GameObject BuildUavInto(Transform root)
        {
            EnsureMaterials();
            if (_uavBody == null)
            {
                _uavBody = Own(CreateUavBodyMesh());
                _uavDisc = Own(CreatePropDiscMesh(0.62f, 24));
                _uavBeacon = Own(CreateBeaconMesh(0.16f));
            }

            AddPart("UavBody", root, Vector3.zero, _uavBody, _bodyMat, ShadowCastingMode.On);
            AddPart("PropDisc", root, new Vector3(0f, 0f, -2.56f), _uavDisc, _discMat, ShadowCastingMode.Off);
            MeshRenderer beacon = AddPart(BeaconName, root, new Vector3(0f, -0.40f, 0f), _uavBeacon, _beaconMat, ShadowCastingMode.Off);
            return beacon.gameObject;
        }

        // ───────────────────────────── TOW ─────────────────────────────

        /// <summary>Gắn tên lửa TOW (thân ô liu Ø15 cm dài 1,1 m, đầu dò, 4 cánh giữa thân, 4 cánh lái đuôi, ống phụt phóng,
        /// cuộn dây đuôi) vào <paramref name="root"/>, mũi theo +Z; lửa đuôi ở z = -0,6 như bản web.</summary>
        public void BuildTowInto(Transform root)
        {
            EnsureMaterials();
            if (_towBody == null)
            {
                _towBody = Own(CreateTowBodyMesh());
                _towFlame = Own(CreateFlameMesh());
            }

            AddPart("MissileBody", root, Vector3.zero, _towBody, _bodyMat, ShadowCastingMode.On);
            AddPart(FlameName, root, new Vector3(0f, 0f, -0.52f), _towFlame, _flameMat, ShadowCastingMode.Off);
        }

        // ─────────────────────────── Thùng dù ───────────────────────────

        /// <summary>
        /// Gắn thùng gỗ bọc khung thép (pallet, đai đỏ, dây chằng, khoen móc) vào <paramref name="crateGroup"/> (tâm thùng),
        /// tán dù 16 múi đỏ/trắng hai mặt có lỗ thông hơi vào <paramref name="chuteGroup"/> (gốc tán), và 16 dây dù + 4 dây đai
        /// treo vào <paramref name="linesGroup"/> (toạ độ gốc thùng, mặt đất y = 0). <paramref name="chuteY"/> là độ cao
        /// ChuteGroup khi dù mở hết (so với gốc), <paramref name="crateCenterY"/> là độ cao CrateGroup.
        /// </summary>
        public void BuildAirdropInto(Transform crateGroup, Transform chuteGroup, Transform linesGroup, float chuteY, float crateCenterY)
        {
            EnsureMaterials();
            if (_crate == null)
            {
                _crate = Own(CreateCrateMesh());
                _canopy = Own(CreateCanopyMesh());
            }
            if (_lines == null || !Mathf.Approximately(_linesChuteY, chuteY))
            {
                _lines = Own(CreateLinesMesh(chuteY, crateCenterY));
                _linesChuteY = chuteY;
            }

            if (crateGroup != null) AddPart("CrateBody", crateGroup, Vector3.zero, _crate, _bodyMat, ShadowCastingMode.On);
            if (chuteGroup != null) AddPart("Canopy", chuteGroup, Vector3.zero, _canopy, _bodyMat, ShadowCastingMode.On);
            if (linesGroup != null) AddPart("Lines", linesGroup, Vector3.zero, _lines, _bodyMat, ShadowCastingMode.Off);
        }

        // ───────────────────────────── Mesh ─────────────────────────────

        private static Mesh CreateUavBodyMesh()
        {
            var b = new StreakModelMeshBuilder();
            StreakModelRect paint = StreakModelRegions.UavPaint;
            StreakModelRect dark = StreakModelRegions.UavDark;

            // Thân lofted: mũi tròn, gù ăng-ten vệ tinh phía trên mũi, thuôn dần về đuôi (dài ~5 m, Ø ~0,56 m như bản web).
            float[,] st =
            {
                // z,     nửa rộng, nóc,  đáy,  lệch y
                { 2.50f, 0.03f, 0.03f, 0.03f, -0.03f },
                { 2.44f, 0.13f, 0.12f, 0.12f, -0.03f },
                { 2.32f, 0.20f, 0.19f, 0.17f, -0.02f },
                { 2.12f, 0.26f, 0.27f, 0.22f, -0.01f },
                { 1.85f, 0.29f, 0.35f, 0.25f, 0f },
                { 1.45f, 0.30f, 0.43f, 0.27f, 0f },
                { 1.00f, 0.30f, 0.39f, 0.28f, 0f },
                { 0.40f, 0.29f, 0.31f, 0.28f, 0f },
                { -0.40f, 0.27f, 0.28f, 0.26f, 0f },
                { -1.20f, 0.23f, 0.24f, 0.22f, 0.01f },
                { -1.90f, 0.17f, 0.19f, 0.16f, 0.02f },
                { -2.25f, 0.13f, 0.15f, 0.12f, 0.03f },
                { -2.40f, 0.10f, 0.11f, 0.09f, 0.03f },
            };
            int n = st.GetLength(0);
            var rings = new Vector3[n][];
            for (int i = 0; i < n; i++)
            {
                rings[i] = SuperEllipseRing(st[i, 0], st[i, 1], st[i, 2], st[i, 3], st[i, 4], 18, 0.82f);
            }
            b.AddLoft(rings, paint, capStart: true, capEnd: true, dark);

            // Cánh chính thẳng, sải 9 m, dây cung 0,95 → 0,55 m, có góc nhị diện nhẹ.
            for (int side = -1; side <= 1; side += 2)
            {
                b.AddWing(new Vector3(0.18f * side, 0.17f, 0.20f), new Vector3(4.42f * side, 0.26f, 0.08f),
                    0.95f, 0.55f, 0.11f, 0.05f, Vector3.up, paint, paint);
                // Đầu mút cánh bo tròn nhỏ.
                b.AddWing(new Vector3(4.42f * side, 0.26f, 0.08f), new Vector3(4.50f * side, 0.265f, 0.06f),
                    0.55f, 0.40f, 0.05f, 0.03f, Vector3.up, dark, dark);
            }

            // Đuôi chữ V (hai mặt nghiêng 40°) + vây bụng nhỏ; mút đuôi ~±1,05 m ngang, ~0,95 m cao như vây bản web.
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 rootC = new Vector3(0.06f * side, 0.14f, -2.05f);
                Vector3 tipC = new Vector3(1.04f * side, 0.95f, -2.28f);
                Vector3 thickAxis = Vector3.Cross(tipC - rootC, Vector3.forward).normalized * side;
                b.AddWing(rootC, tipC, 0.56f, 0.30f, 0.07f, 0.035f, thickAxis, paint, paint);
            }
            b.AddWing(new Vector3(0f, -0.10f, -2.05f), new Vector3(0f, -0.48f, -2.20f), 0.42f, 0.24f, 0.05f, 0.03f, Vector3.right, paint, paint);

            // Chóp cánh quạt đẩy + cổ trục.
            b.AddCylinder(new Vector3(0f, 0.03f, -2.46f), 0.10f, 0.085f, 0.12f, 14, Quaternion.Euler(-90f, 0f, 0f), dark, dark);
            b.AddCylinder(new Vector3(0f, 0.03f, -2.60f), 0.085f, 0.015f, 0.16f, 14, Quaternion.Euler(-90f, 0f, 0f), paint, paint);

            // Cụm cảm biến quang điện dưới mũi: chân đế, quả cầu, ống kính.
            b.AddCylinder(new Vector3(0f, -0.24f, 1.90f), 0.08f, 0.08f, 0.10f, 12, Quaternion.identity, dark, dark);
            b.AddSphere(new Vector3(0f, -0.36f, 1.90f), 0.15f, 14, 9, dark);
            b.AddCylinder(new Vector3(0f, -0.37f, 2.03f), 0.065f, 0.065f, 0.05f, 14, Quaternion.Euler(90f, 0f, 0f), dark, StreakModelRegions.Lens);

            // Hốc gió động cơ trên lưng, hai ống xả hai bên đuôi, ăng-ten lưỡi và ống pitot.
            b.AddBeveledBox(new Vector3(0f, 0.26f, -1.45f), new Vector3(0.22f, 0.10f, 0.46f), 0.03f, Quaternion.Euler(4f, 0f, 0f), dark, paint);
            b.AddBeveledBox(new Vector3(0f, 0.29f, -1.21f), new Vector3(0.16f, 0.05f, 0.02f), 0.008f, Quaternion.identity, StreakModelRegions.Lens, dark);
            for (int side = -1; side <= 1; side += 2)
            {
                b.AddCylinder(new Vector3(0.16f * side, 0.04f, -2.00f), 0.028f, 0.024f, 0.26f, 8, Quaternion.Euler(-90f, 0f, 0f), StreakModelRegions.Steel, dark);
            }
            b.AddBeveledBox(new Vector3(0f, 0.49f, 1.25f), new Vector3(0.025f, 0.12f, 0.16f), 0.008f, Quaternion.Euler(-12f, 0f, 0f), dark, dark);
            b.AddBeveledBox(new Vector3(0f, 0.33f, -0.70f), new Vector3(0.025f, 0.10f, 0.13f), 0.008f, Quaternion.Euler(-12f, 0f, 0f), dark, dark);
            b.AddBeveledBox(new Vector3(0f, -0.31f, -0.80f), new Vector3(0.025f, 0.08f, 0.12f), 0.008f, Quaternion.Euler(12f, 0f, 0f), dark, dark);
            b.AddCylinder(new Vector3(0.09f, -0.03f, 2.50f), 0.012f, 0.008f, 0.18f, 6, Quaternion.Euler(90f, 0f, 0f), StreakModelRegions.Steel, StreakModelRegions.Steel);

            // Đế đèn nháy dưới bụng (đèn là renderer riêng để nháy).
            b.AddCylinder(new Vector3(0f, -0.29f, 0f), 0.055f, 0.07f, 0.06f, 12, Quaternion.identity, dark, dark);

            return b.ToMesh("Streak_UavBody");
        }

        private static Mesh CreatePropDiscMesh(float radius, int segs)
        {
            // Đĩa cánh quạt quay mờ: hai mặt (trước/sau) để nhìn được từ mọi phía với vật liệu cull back.
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            for (int face = 0; face < 2; face++)
            {
                int c = verts.Count;
                Vector3 nrm = face == 0 ? Vector3.back : Vector3.forward;
                verts.Add(new Vector3(0f, 0.03f, 0f)); norms.Add(nrm); uvs.Add(new Vector2(0.5f, 0.5f));
                for (int i = 0; i <= segs; i++)
                {
                    float a = (float)i / segs * Mathf.PI * 2f;
                    verts.Add(new Vector3(Mathf.Cos(a) * radius, Mathf.Sin(a) * radius + 0.03f, 0f));
                    norms.Add(nrm);
                    uvs.Add(new Vector2(0.5f + Mathf.Cos(a) * 0.5f, 0.5f + Mathf.Sin(a) * 0.5f));
                }
                for (int i = 0; i < segs; i++)
                {
                    if (face == 0) { tris.Add(c); tris.Add(c + 1 + i); tris.Add(c + 2 + i); }
                    else { tris.Add(c); tris.Add(c + 2 + i); tris.Add(c + 1 + i); }
                }
            }
            var mesh = new Mesh { name = "Streak_UavPropDisc" };
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh CreateBeaconMesh(float radius)
        {
            var b = new StreakModelMeshBuilder();
            b.AddSphere(Vector3.zero, radius, 12, 8, StreakModelRegions.RedPaint);
            return b.ToMesh("Streak_UavBeacon", recalculateTangents: false);
        }

        private static Mesh CreateTowBodyMesh()
        {
            var b = new StreakModelMeshBuilder();
            StreakModelRect olive = StreakModelRegions.Olive;
            StreakModelRect dark = StreakModelRegions.UavDark;
            StreakModelRect steel = StreakModelRegions.Steel;
            Quaternion alongZ = Quaternion.Euler(90f, 0f, 0f);

            // Thân chính Ø15 cm, dài 1,1 m từ đuôi -0,5 đến mũi +0,6 (bản web: trụ r 0,075 dài 1,1).
            b.AddCylinder(new Vector3(0f, 0f, -0.04f), 0.075f, 0.075f, 0.88f, 18, alongZ, olive, dark, capBot: false, capTop: false);
            // Đầu nổ thuôn, mũi tù, đầu dò kéo dài (TOW-2).
            b.AddCylinder(new Vector3(0f, 0f, 0.435f), 0.075f, 0.060f, 0.07f, 18, alongZ, olive, olive, capBot: false, capTop: false);
            b.AddCylinder(new Vector3(0f, 0f, 0.49f), 0.060f, 0.030f, 0.04f, 18, alongZ, olive, dark, capBot: false, capTop: true);
            b.AddCylinder(new Vector3(0f, 0f, 0.545f), 0.018f, 0.016f, 0.07f, 10, alongZ, dark, dark, capBot: false, capTop: false);
            b.AddCylinder(new Vector3(0f, 0f, 0.59f), 0.016f, 0.004f, 0.02f, 10, alongZ, steel, steel, capBot: false, capTop: true);
            // Vạch vàng (đầu nổ) và vạch nâu chia khoang.
            b.AddCylinder(new Vector3(0f, 0f, 0.30f), 0.0765f, 0.0765f, 0.04f, 18, alongZ, StreakModelRegions.Yellow, StreakModelRegions.Yellow, false, false);
            b.AddCylinder(new Vector3(0f, 0f, -0.18f), 0.0765f, 0.0765f, 0.012f, 18, alongZ, dark, dark, false, false);
            // Đuôi: nắp tối + hai cuộn dây dẫn hướng + ống phụt bay.
            b.AddCylinder(new Vector3(0f, 0f, -0.49f), 0.075f, 0.070f, 0.02f, 18, alongZ, dark, dark, capBot: true, capTop: false);
            b.AddCylinder(new Vector3(0f, 0f, -0.505f), 0.040f, 0.032f, 0.03f, 12, alongZ, steel, StreakModelRegions.Lens, capBot: true, capTop: false);
            for (int s = -1; s <= 1; s += 2)
            {
                b.AddCylinder(new Vector3(0f, 0.058f * s, -0.47f), 0.020f, 0.020f, 0.09f, 8, alongZ, StreakModelRegions.Cord, dark);
            }

            // 4 cánh giữa thân (bung ra khi bay) chéo 45°, 4 cánh lái đuôi chữ thập.
            for (int k = 0; k < 4; k++)
            {
                Quaternion roll = Quaternion.Euler(0f, 0f, 45f + 90f * k);
                Vector3 radial = roll * Vector3.right;
                b.AddBeveledBox(radial * 0.145f + new Vector3(0f, 0f, 0.06f), new Vector3(0.14f, 0.008f, 0.11f), 0.003f, roll, olive, dark);
                Quaternion roll2 = Quaternion.Euler(0f, 0f, 90f * k);
                Vector3 radial2 = roll2 * Vector3.right;
                b.AddBeveledBox(radial2 * 0.11f + new Vector3(0f, 0f, -0.42f), new Vector3(0.075f, 0.008f, 0.07f), 0.003f, roll2, olive, dark);
            }
            // Hai ống phụt động cơ phóng ở hông, nghiêng ra ngoài.
            for (int s = -1; s <= 1; s += 2)
            {
                Quaternion tilt = Quaternion.Euler(0f, 0f, -90f * s) * Quaternion.Euler(-25f, 0f, 0f);
                b.AddCylinder(new Vector3(0.078f * s, 0f, 0.0f), 0.022f, 0.026f, 0.05f, 10, tilt, steel, StreakModelRegions.Lens);
            }
            return b.ToMesh("Streak_TowBody");
        }

        private static Mesh CreateFlameMesh()
        {
            // Lửa đuôi hình giọt nước kéo về -Z (dài ~0,3 m, rộng ~0,24 m, khớp quả cầu 0,28 m của bản web).
            var b = new StreakModelMeshBuilder();
            float[,] prof = { { 0.02f, 0.03f }, { -0.02f, 0.10f }, { -0.08f, 0.12f }, { -0.15f, 0.10f }, { -0.22f, 0.06f }, { -0.30f, 0.0f } };
            int n = prof.GetLength(0);
            var rings = new Vector3[n][];
            for (int i = 0; i < n; i++)
            {
                rings[i] = SuperEllipseRing(prof[i, 0], Mathf.Max(0.002f, prof[i, 1]), Mathf.Max(0.002f, prof[i, 1]), Mathf.Max(0.002f, prof[i, 1]), 0f, 12, 1f);
            }
            b.AddLoft(rings, StreakModelRegions.Yellow, capStart: true, capEnd: false, StreakModelRegions.Yellow);
            return b.ToMesh("Streak_TowFlame", recalculateTangents: false);
        }

        private static Mesh CreateCrateMesh()
        {
            var b = new StreakModelMeshBuilder();
            StreakModelRect wood = StreakModelRegions.Wood;
            StreakModelRect steel = StreakModelRegions.Steel;
            StreakModelRect web = StreakModelRegions.Webbing;
            Quaternion id = Quaternion.identity;
            const float h = CrateHalf;

            // Pallet: 3 thanh đế + sàn.
            for (int i = -1; i <= 1; i++)
            {
                b.AddBeveledBox(new Vector3(0f, -h + 0.05f, i * 0.48f), new Vector3(1.18f, 0.10f, 0.14f), 0.015f, id, wood, wood);
            }
            b.AddBeveledBox(new Vector3(0f, -h + 0.12f, 0f), new Vector3(1.20f, 0.04f, 1.20f), 0.01f, id, wood, wood);

            // Hộp gỗ ván + nắp.
            b.AddBeveledBox(new Vector3(0f, 0.05f, 0f), new Vector3(1.12f, 0.82f, 1.12f), 0.02f, id, wood, wood);
            b.AddBeveledBox(new Vector3(0f, h - 0.03f, 0f), new Vector3(1.16f, 0.05f, 1.16f), 0.015f, id, wood, wood);

            // Khung thép: 4 cột góc, viền trên/dưới.
            for (int sx = -1; sx <= 1; sx += 2)
            {
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    b.AddBeveledBox(new Vector3(0.56f * sx, 0.06f, 0.56f * sz), new Vector3(0.08f, 0.88f, 0.08f), 0.012f, id, steel, steel);
                }
            }
            for (int s = -1; s <= 1; s += 2)
            {
                b.AddBeveledBox(new Vector3(0f, h - 0.03f, 0.57f * s), new Vector3(1.20f, 0.06f, 0.06f), 0.01f, id, steel, steel);
                b.AddBeveledBox(new Vector3(0.57f * s, h - 0.03f, 0f), new Vector3(0.06f, 0.06f, 1.08f), 0.01f, id, steel, steel);
                b.AddBeveledBox(new Vector3(0f, -h + 0.17f, 0.57f * s), new Vector3(1.20f, 0.06f, 0.06f), 0.01f, id, steel, steel);
                b.AddBeveledBox(new Vector3(0.57f * s, -h + 0.17f, 0f), new Vector3(0.06f, 0.06f, 1.08f), 0.01f, id, steel, steel);
            }

            // Đai đỏ quanh thân (bản web: dải đỏ 0,22 m ở giữa).
            b.AddBeveledBox(new Vector3(0f, 0.02f, 0f), new Vector3(1.14f, 0.20f, 1.14f), 0.01f, id, StreakModelRegions.RedPaint, StreakModelRegions.RedPaint);

            // Bảng chữ in hai bên (trên đai đỏ).
            for (int s = -1; s <= 1; s += 2)
            {
                // Đặt lệch sang phải dây chằng giữa; thứ tự đỉnh cho pháp tuyến hướng ra ngoài, chữ đọc xuôi từ ngoài nhìn vào.
                StreakModelRect st = StreakModelRegions.Stencil;
                float z = 0.561f * s, x0 = 0.47f * s, x1 = 0.07f * s;
                b.AddQuadUv(new Vector3(x0, 0.20f, z), new Vector3(x1, 0.20f, z), new Vector3(x1, 0.40f, z), new Vector3(x0, 0.40f, z),
                    st.Map(0f, 0f), st.Map(1f, 0f), st.Map(1f, 1f), st.Map(0f, 1f));
                float x = 0.561f * s, z0 = 0.07f * s, z1 = 0.47f * s;
                b.AddQuadUv(new Vector3(x, 0.20f, z0), new Vector3(x, 0.20f, z1), new Vector3(x, 0.40f, z1), new Vector3(x, 0.40f, z0),
                    st.Map(0f, 0f), st.Map(1f, 0f), st.Map(1f, 1f), st.Map(0f, 1f));
            }

            // Dây chằng hàng chữ thập qua nắp, xuống hai bên, có khoá thép.
            b.AddBeveledBox(new Vector3(0f, h + 0.002f, 0f), new Vector3(1.19f, 0.012f, 0.08f), 0.004f, id, web, web);
            b.AddBeveledBox(new Vector3(0f, h + 0.004f, 0f), new Vector3(0.08f, 0.012f, 1.19f), 0.004f, id, web, web);
            for (int s = -1; s <= 1; s += 2)
            {
                b.AddBeveledBox(new Vector3(0.589f * s, 0.07f, 0f), new Vector3(0.012f, 0.86f, 0.08f), 0.004f, id, web, web);
                b.AddBeveledBox(new Vector3(0f, 0.07f, 0.589f * s), new Vector3(0.08f, 0.86f, 0.012f), 0.004f, id, web, web);
                b.AddBeveledBox(new Vector3(0.597f * s, -0.18f, 0f), new Vector3(0.014f, 0.07f, 0.10f), 0.004f, id, steel, steel);
                b.AddBeveledBox(new Vector3(0f, -0.18f, 0.597f * s), new Vector3(0.10f, 0.07f, 0.014f), 0.004f, id, steel, steel);
            }

            // Khoen móc dù ở 4 góc nắp (dây đai buộc vào đây).
            for (int sx = -1; sx <= 1; sx += 2)
            {
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    Quaternion face = Quaternion.LookRotation(new Vector3(sx, 0f, sz).normalized, Vector3.up);
                    b.AddTorus(new Vector3(0.50f * sx, h + 0.045f, 0.50f * sz), 0.04f, 0.009f, 10, 6, face, steel);
                    b.AddBeveledBox(new Vector3(0.50f * sx, h + 0.008f, 0.50f * sz), new Vector3(0.07f, 0.016f, 0.07f), 0.004f, face, steel, steel);
                }
            }
            return b.ToMesh("Streak_Crate");
        }

        /// <summary>Điểm trên tán dù (gốc ChuteGroup) ở góc cực phi, góc phương vị theta; seamFrac 0..1 trong múi để phồng giữa múi.</summary>
        private static Vector3 CanopyPoint(float phi, float theta, float seamFrac)
        {
            const float radius = 3.4f;
            const float squash = 0.62f;
            float bulge = 1f + 0.035f * Mathf.Sin(Mathf.PI * seamFrac);
            float r = Mathf.Sin(phi) * radius * bulge;
            float y = Mathf.Cos(phi) * radius * squash;
            return new Vector3(Mathf.Cos(theta) * r, y, Mathf.Sin(theta) * r);
        }

        private const float CanopyPhiVent = Mathf.PI * 0.05f;
        private const float CanopyPhiRim = Mathf.PI * 0.44f;

        private static Mesh CreateCanopyMesh()
        {
            var b = new StreakModelMeshBuilder();
            const int rows = 9;
            const int cols = 5;
            for (int g = 0; g < CanopyGores; g++)
            {
                StreakModelRect uv = (g & 1) == 0 ? StreakModelRegions.CanopyRed : StreakModelRegions.CanopyWhite;
                float t0 = (float)g / CanopyGores * Mathf.PI * 2f;
                float t1 = (float)(g + 1) / CanopyGores * Mathf.PI * 2f;
                var grid = new Vector3[rows + 1, cols + 1];
                for (int r = 0; r <= rows; r++)
                {
                    float fr = (float)r / rows;
                    float phi = Mathf.Lerp(CanopyPhiVent, CanopyPhiRim, fr);
                    for (int c = 0; c <= cols; c++)
                    {
                        float fc = (float)c / cols;
                        Vector3 p = CanopyPoint(phi, Mathf.Lerp(t0, t1, fc), fc);
                        // Mép dưới hình vỏ sò: giữa múi trĩu xuống, đường may nhô lên.
                        if (r == rows) p.y -= 0.12f * Mathf.Sin(Mathf.PI * fc);
                        grid[r, c] = p;
                    }
                }
                b.AddDoubleSidedGrid(grid, uv);
            }
            // Vành gia cố lỗ thông hơi và viền mép tán.
            float ventR = Mathf.Sin(CanopyPhiVent) * 3.4f;
            float ventY = Mathf.Cos(CanopyPhiVent) * 3.4f * 0.62f;
            b.AddTorus(new Vector3(0f, ventY, 0f), ventR, 0.03f, 20, 6, Quaternion.LookRotation(Vector3.up, Vector3.forward), StreakModelRegions.Webbing);
            return b.ToMesh("Streak_Canopy");
        }

        private static Mesh CreateLinesMesh(float chuteY, float crateCenterY)
        {
            var b = new StreakModelMeshBuilder();
            float ringY = crateCenterY + CrateHalf + 0.045f;
            Vector3 confluence = new Vector3(0f, crateCenterY + CrateHalf + 1.35f, 0f);

            // 4 dây đai từ khoen góc thùng lên điểm tụ.
            for (int sx = -1; sx <= 1; sx += 2)
            {
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    Vector3 a = new Vector3(0.50f * sx, ringY, 0.50f * sz);
                    b.AddTube(a, confluence, 0.02f, 5, StreakModelRegions.Webbing);
                }
            }
            // 16 dây dù từ điểm tụ lên các đường may ở mép tán.
            for (int g = 0; g < CanopyGores; g++)
            {
                float theta = (float)g / CanopyGores * Mathf.PI * 2f;
                Vector3 rim = CanopyPoint(CanopyPhiRim, theta, 0f) + new Vector3(0f, chuteY, 0f);
                b.AddTube(confluence, rim, 0.011f, 4, StreakModelRegions.Cord);
            }
            // Khoá nối ở điểm tụ.
            b.AddSphere(confluence, 0.05f, 8, 6, StreakModelRegions.Steel);
            return b.ToMesh("Streak_AirdropLines", recalculateTangents: false);
        }

        private static Vector3[] SuperEllipseRing(float z, float halfW, float top, float bottom, float yOff, int segs, float exponent)
        {
            var ring = new Vector3[segs];
            for (int i = 0; i < segs; i++)
            {
                float a = (float)i / segs * Mathf.PI * 2f;
                float c = Mathf.Cos(a);
                float s = Mathf.Sin(a);
                float x = Mathf.Sign(c) * Mathf.Pow(Mathf.Abs(c), exponent) * halfW;
                float y = Mathf.Sign(s) * Mathf.Pow(Mathf.Abs(s), exponent) * (s >= 0f ? top : bottom);
                ring[i] = new Vector3(x, y + yOff, z);
            }
            return ring;
        }

        // ─────────────────────────── Vật liệu ───────────────────────────

        private void EnsureMaterials()
        {
            if (_bodyMat != null) return;
            Shader lit = ShaderLibrary.ResolveLit();
            Shader unlit = ShaderLibrary.ResolveUnlit() ?? lit;
            StreakModelAtlas.Ensure();

            _bodyMat = new Material(lit) { name = "Streak_BodyAtlas", enableInstancing = true };
            if (_bodyMat.HasProperty("_BaseColor")) _bodyMat.SetColor("_BaseColor", Color.white);
            if (_bodyMat.HasProperty("_BaseMap")) _bodyMat.SetTexture("_BaseMap", StreakModelAtlas.Albedo);
            if (_bodyMat.HasProperty("_MainTex")) _bodyMat.SetTexture("_MainTex", StreakModelAtlas.Albedo);
            if (_bodyMat.HasProperty("_BumpMap"))
            {
                _bodyMat.SetTexture("_BumpMap", StreakModelAtlas.Normal);
                _bodyMat.SetFloat("_BumpScale", 1f);
                _bodyMat.EnableKeyword("_NORMALMAP");
            }
            if (_bodyMat.HasProperty("_MetallicGlossMap"))
            {
                _bodyMat.SetTexture("_MetallicGlossMap", StreakModelAtlas.Mask);
                _bodyMat.SetFloat("_Metallic", 1f);
                _bodyMat.SetFloat("_Smoothness", 1f);
                _bodyMat.SetFloat("_SmoothnessTextureChannel", 0f);
                _bodyMat.EnableKeyword("_METALLICSPECGLOSSMAP");
            }
            if (_bodyMat.HasProperty("_OcclusionMap"))
            {
                _bodyMat.SetTexture("_OcclusionMap", StreakModelAtlas.Mask);
                _bodyMat.SetFloat("_OcclusionStrength", 0.9f);
                _bodyMat.EnableKeyword("_OCCLUSIONMAP");
            }
            Own(_bodyMat);

            _discMat = new Material(unlit) { name = "Streak_PropDisc" };
            if (_discMat.HasProperty("_BaseMap")) _discMat.SetTexture("_BaseMap", StreakModelAtlas.PropDisc);
            if (_discMat.HasProperty("_MainTex")) _discMat.SetTexture("_MainTex", StreakModelAtlas.PropDisc);
            if (_discMat.HasProperty("_BaseColor")) _discMat.SetColor("_BaseColor", Color.white);
            MakeTransparent(_discMat);
            Own(_discMat);

            // Đèn nháy và lửa đuôi: màu HDR > 1 để bloom bắt sáng.
            _beaconMat = new Material(unlit) { name = "Streak_Beacon" };
            SetColor(_beaconMat, new Color(2.6f, 0.36f, 0.22f, 1f));
            Own(_beaconMat);

            _flameMat = new Material(unlit) { name = "Streak_TowFlame" };
            SetColor(_flameMat, new Color(3.2f, 1.9f, 0.75f, 1f));
            Own(_flameMat);
        }

        private static void SetColor(Material m, Color c)
        {
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            else m.color = c;
        }

        private static void MakeTransparent(Material mat)
        {
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
            if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);
            if (mat.HasProperty("_SrcBlend")) mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend")) mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.renderQueue = (int)RenderQueue.Transparent;
        }

        private T Own<T>(T obj) where T : Object
        {
            _owned.Add(obj);
            return obj;
        }

        private static MeshRenderer AddPart(string name, Transform parent, Vector3 localPos, Mesh mesh, Material mat, ShadowCastingMode shadows)
        {
            var go = new GameObject(name);
            go.layer = parent.gameObject.layer;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = shadows;
            mr.receiveShadows = shadows != ShadowCastingMode.Off;
            return mr;
        }
    }

    /// <summary>Trình dựng mesh thủ tục tối giản (hộp vát, trụ, cầu, xuyến, loft, cánh mặt cắt, lưới hai mặt, ống).</summary>
    public sealed class StreakModelMeshBuilder
    {
        private readonly List<Vector3> _verts = new List<Vector3>(2048);
        private readonly List<Vector3> _norms = new List<Vector3>(2048);
        private readonly List<Vector2> _uvs = new List<Vector2>(2048);
        private readonly List<int> _tris = new List<int>(4096);

        public int VertexCount => _verts.Count;

        public Mesh ToMesh(string name, bool recalculateTangents = true)
        {
            var mesh = new Mesh { name = name, indexFormat = _verts.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(_verts);
            mesh.SetNormals(_norms);
            mesh.SetUVs(0, _uvs);
            mesh.SetTriangles(_tris, 0);
            mesh.RecalculateBounds();
            if (recalculateTangents && _verts.Count > 0) mesh.RecalculateTangents();
            return mesh;
        }

        private int Vert(Vector3 p, Vector3 n, Vector2 uv)
        {
            _verts.Add(p); _norms.Add(n); _uvs.Add(uv);
            return _verts.Count - 1;
        }

        public void AddQuadUv(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector2 uv0, Vector2 uv1, Vector2 uv2, Vector2 uv3)
        {
            // Quy ước đỉnh p0→p3 như AirMeshBuilder (mặt ngoài = -Cross(p1-p0, p2-p0)); Unity coi tam giác thuận chiều kim
            // đồng hồ là mặt trước nên quấn ngược lại để mặt trước và pháp tuyến cùng hướng ra ngoài.
            Vector3 n = -Vector3.Cross(p1 - p0, p2 - p0).normalized;
            if (n.sqrMagnitude < 1e-8f) n = -Vector3.Cross(p2 - p0, p3 - p0).normalized;
            int i = Vert(p0, n, uv0); Vert(p1, n, uv1); Vert(p2, n, uv2); Vert(p3, n, uv3);
            _tris.Add(i); _tris.Add(i + 2); _tris.Add(i + 1);
            _tris.Add(i); _tris.Add(i + 3); _tris.Add(i + 2);
        }

        public void AddQuad(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, StreakModelRect uv)
        {
            AddQuadUv(p0, p1, p2, p3, uv.Map(0f, 0f), uv.Map(0f, 1f), uv.Map(1f, 1f), uv.Map(1f, 0f));
        }

        public void AddTriangle(Vector3 a, Vector3 b, Vector3 c, StreakModelRect uv)
        {
            Vector3 n = -Vector3.Cross(b - a, c - a).normalized;
            int i = Vert(a, n, uv.Map(0f, 0f)); Vert(b, n, uv.Map(0.5f, 1f)); Vert(c, n, uv.Map(1f, 0f));
            _tris.Add(i); _tris.Add(i + 2); _tris.Add(i + 1);
        }

        /// <summary>Hộp vát cạnh: 6 mặt chính, 12 dải vát, 8 góc tam giác.</summary>
        public void AddBeveledBox(Vector3 center, Vector3 size, float bevel, Quaternion rot, StreakModelRect mainUv, StreakModelRect bevelUv)
        {
            float b = Mathf.Min(bevel, Mathf.Min(size.x, Mathf.Min(size.y, size.z)) * 0.28f);
            float hx = size.x * 0.5f, hy = size.y * 0.5f, hz = size.z * 0.5f;
            float ix = hx - b, iy = hy - b, iz = hz - b;
            Vector3 T(float x, float y, float z) => center + rot * new Vector3(x, y, z);

            // UV mặt chính theo kích thước thật để vân không bị kéo giãn.
            AddFace(T(-ix, -iy, hz), T(-ix, iy, hz), T(ix, iy, hz), T(ix, -iy, hz), mainUv, size.x, size.y);
            AddFace(T(ix, -iy, -hz), T(ix, iy, -hz), T(-ix, iy, -hz), T(-ix, -iy, -hz), mainUv, size.x, size.y);
            AddFace(T(hx, -iy, iz), T(hx, iy, iz), T(hx, iy, -iz), T(hx, -iy, -iz), mainUv, size.z, size.y);
            AddFace(T(-hx, -iy, -iz), T(-hx, iy, -iz), T(-hx, iy, iz), T(-hx, -iy, iz), mainUv, size.z, size.y);
            AddFace(T(-ix, hy, iz), T(-ix, hy, -iz), T(ix, hy, -iz), T(ix, hy, iz), mainUv, size.x, size.z);
            AddFace(T(-ix, -hy, -iz), T(-ix, -hy, iz), T(ix, -hy, iz), T(ix, -hy, -iz), mainUv, size.x, size.z);
            if (b <= 0.0005f) return;

            AddQuad(T(-ix, iy, hz), T(-ix, hy, iz), T(ix, hy, iz), T(ix, iy, hz), bevelUv);
            AddQuad(T(ix, iy, -hz), T(ix, hy, -iz), T(-ix, hy, -iz), T(-ix, iy, -hz), bevelUv);
            AddQuad(T(hx, iy, iz), T(ix, hy, iz), T(ix, hy, -iz), T(hx, iy, -iz), bevelUv);
            AddQuad(T(-hx, iy, -iz), T(-ix, hy, -iz), T(-ix, hy, iz), T(-hx, iy, iz), bevelUv);
            AddQuad(T(ix, -iy, hz), T(ix, -hy, iz), T(-ix, -hy, iz), T(-ix, -iy, hz), bevelUv);
            AddQuad(T(-ix, -iy, -hz), T(-ix, -hy, -iz), T(ix, -hy, -iz), T(ix, -iy, -hz), bevelUv);
            AddQuad(T(hx, -iy, -iz), T(ix, -hy, -iz), T(ix, -hy, iz), T(hx, -iy, iz), bevelUv);
            AddQuad(T(-hx, -iy, iz), T(-ix, -hy, iz), T(-ix, -hy, -iz), T(-hx, -iy, -iz), bevelUv);
            AddQuad(T(ix, -iy, hz), T(ix, iy, hz), T(hx, iy, iz), T(hx, -iy, iz), bevelUv);
            AddQuad(T(-hx, -iy, iz), T(-hx, iy, iz), T(-ix, iy, hz), T(-ix, -iy, hz), bevelUv);
            AddQuad(T(hx, -iy, -iz), T(hx, iy, -iz), T(ix, iy, -hz), T(ix, -iy, -hz), bevelUv);
            AddQuad(T(-ix, -iy, -hz), T(-ix, iy, -hz), T(-hx, iy, -iz), T(-hx, -iy, -iz), bevelUv);

            AddTriangle(T(ix, iy, hz), T(ix, hy, iz), T(hx, iy, iz), bevelUv);
            AddTriangle(T(-ix, iy, hz), T(-hx, iy, iz), T(-ix, hy, iz), bevelUv);
            AddTriangle(T(ix, iy, -hz), T(hx, iy, -iz), T(ix, hy, -iz), bevelUv);
            AddTriangle(T(-ix, iy, -hz), T(-ix, hy, -iz), T(-hx, iy, -iz), bevelUv);
            AddTriangle(T(ix, -iy, hz), T(hx, -iy, iz), T(ix, -hy, iz), bevelUv);
            AddTriangle(T(-ix, -iy, hz), T(-ix, -hy, iz), T(-hx, -iy, iz), bevelUv);
            AddTriangle(T(ix, -iy, -hz), T(ix, -hy, -iz), T(hx, -iy, -iz), bevelUv);
            AddTriangle(T(-ix, -iy, -hz), T(-hx, -iy, -iz), T(-ix, -hy, -iz), bevelUv);
        }

        /// <summary>Mặt phẳng có UV theo mét (1 vùng atlas ≈ 1,2 m ngang), lặp lại không vượt vùng.</summary>
        private void AddFace(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, StreakModelRect uv, float w, float h)
        {
            float su = Mathf.Clamp01(w / 1.2f);
            float sv = Mathf.Clamp01(h / 1.2f);
            AddQuadUv(p0, p1, p2, p3, uv.Map(0f, 0f), uv.Map(0f, sv), uv.Map(su, sv), uv.Map(su, 0f));
        }

        public void AddCylinder(Vector3 center, float radiusBot, float radiusTop, float length, int segs, Quaternion rot,
            StreakModelRect sideUv, StreakModelRect capUv, bool capBot = true, bool capTop = true)
        {
            float hy = length * 0.5f;
            Vector3 dir = rot * Vector3.up;
            Vector3 right = rot * Vector3.right;
            Vector3 fwd = rot * Vector3.forward;
            int baseIdx = _verts.Count;
            for (int i = 0; i <= segs; i++)
            {
                float a = (float)i / segs * Mathf.PI * 2f;
                Vector3 radial = right * Mathf.Cos(a) + fwd * Mathf.Sin(a);
                Vector3 pb = center - dir * hy + radial * radiusBot;
                Vector3 pt = center + dir * hy + radial * radiusTop;
                Vector3 n = (radial * length + dir * (radiusBot - radiusTop)).normalized;
                float u = (float)i / segs;
                Vert(pb, n, sideUv.Map(u, 0f));
                Vert(pt, n, sideUv.Map(u, 1f));
            }
            for (int i = 0; i < segs; i++)
            {
                int i0 = baseIdx + i * 2;
                _tris.Add(i0); _tris.Add(i0 + 1); _tris.Add(i0 + 3);
                _tris.Add(i0); _tris.Add(i0 + 3); _tris.Add(i0 + 2);
            }
            if (capBot && radiusBot > 1e-4f) AddDisc(center - dir * hy, -dir, right, fwd, radiusBot, segs, capUv);
            if (capTop && radiusTop > 1e-4f) AddDisc(center + dir * hy, dir, right, fwd, radiusTop, segs, capUv);
        }

        private void AddDisc(Vector3 center, Vector3 normal, Vector3 right, Vector3 fwd, float radius, int segs, StreakModelRect uv)
        {
            int c = Vert(center, normal, uv.Map(0.5f, 0.5f));
            for (int i = 0; i <= segs; i++)
            {
                float a = (float)i / segs * Mathf.PI * 2f;
                Vert(center + (right * Mathf.Cos(a) + fwd * Mathf.Sin(a)) * radius, normal, uv.Map(0.5f + Mathf.Cos(a) * 0.45f, 0.5f + Mathf.Sin(a) * 0.45f));
            }
            bool ccw = Vector3.Dot(Vector3.Cross(right, fwd), normal) > 0f;
            for (int i = 0; i < segs; i++)
            {
                int a = c + 1 + i, b = c + 2 + i;
                if (ccw) { _tris.Add(c); _tris.Add(b); _tris.Add(a); }
                else { _tris.Add(c); _tris.Add(a); _tris.Add(b); }
            }
        }

        public void AddSphere(Vector3 center, float radius, int segs, int rings, StreakModelRect uv)
        {
            int baseIdx = _verts.Count;
            for (int r = 0; r <= rings; r++)
            {
                float phi = (float)r / rings * Mathf.PI;
                for (int s = 0; s <= segs; s++)
                {
                    float th = (float)s / segs * Mathf.PI * 2f;
                    Vector3 n = new Vector3(Mathf.Sin(phi) * Mathf.Cos(th), Mathf.Cos(phi), Mathf.Sin(phi) * Mathf.Sin(th));
                    Vert(center + n * radius, n, uv.Map((float)s / segs, 1f - (float)r / rings));
                }
            }
            int stride = segs + 1;
            for (int r = 0; r < rings; r++)
            {
                for (int s = 0; s < segs; s++)
                {
                    int a = baseIdx + r * stride + s, b = a + 1, c = a + stride, d = c + 1;
                    _tris.Add(a); _tris.Add(b); _tris.Add(d);
                    _tris.Add(a); _tris.Add(d); _tris.Add(c);
                }
            }
        }

        /// <summary>Xuyến (vòng khoen) nằm trong mặt phẳng XY của <paramref name="rot"/>.</summary>
        public void AddTorus(Vector3 center, float major, float minor, int segs, int sides, Quaternion rot, StreakModelRect uv)
        {
            int baseIdx = _verts.Count;
            for (int i = 0; i <= segs; i++)
            {
                float a = (float)i / segs * Mathf.PI * 2f;
                Vector3 radial = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
                for (int j = 0; j <= sides; j++)
                {
                    float b = (float)j / sides * Mathf.PI * 2f;
                    Vector3 n = radial * Mathf.Cos(b) + Vector3.forward * Mathf.Sin(b);
                    Vert(center + rot * (radial * major + n * minor), rot * n, uv.Map((float)i / segs, (float)j / sides));
                }
            }
            int stride = sides + 1;
            for (int i = 0; i < segs; i++)
            {
                for (int j = 0; j < sides; j++)
                {
                    int a = baseIdx + i * stride + j, b = a + 1, c = a + stride, d = c + 1;
                    _tris.Add(a); _tris.Add(d); _tris.Add(b);
                    _tris.Add(a); _tris.Add(c); _tris.Add(d);
                }
            }
        }

        /// <summary>Ống thẳng từ a đến b (dây dù, dây đai).</summary>
        public void AddTube(Vector3 a, Vector3 b, float radius, int sides, StreakModelRect uv)
        {
            Vector3 d = b - a;
            float len = d.magnitude;
            if (len < 1e-4f) return;
            Quaternion rot = Quaternion.FromToRotation(Vector3.up, d / len);
            AddCylinder((a + b) * 0.5f, radius, radius, len, sides, rot, uv, uv, capBot: false, capTop: false);
        }

        /// <summary>Loft qua các vòng cùng số điểm; pháp tuyến mượt tính theo lưới và luôn hướng ra ngoài trục loft.</summary>
        public void AddLoft(Vector3[][] rings, StreakModelRect uv, bool capStart, bool capEnd, StreakModelRect capUv)
        {
            int n = rings.Length;
            int m = rings[0].Length;
            var centers = new Vector3[n];
            for (int r = 0; r < n; r++)
            {
                Vector3 c = Vector3.zero;
                for (int i = 0; i < m; i++) c += rings[r][i];
                centers[r] = c / m;
            }

            int baseIdx = _verts.Count;
            for (int r = 0; r < n; r++)
            {
                int rp = Mathf.Max(0, r - 1), rn = Mathf.Min(n - 1, r + 1);
                for (int i = 0; i <= m; i++)
                {
                    int ii = i % m;
                    Vector3 p = rings[r][ii];
                    Vector3 du = rings[r][(ii + 1) % m] - rings[r][(ii - 1 + m) % m];
                    Vector3 dv = rings[rn][ii] - rings[rp][ii];
                    Vector3 nrm = Vector3.Cross(du, dv).normalized;
                    if (nrm.sqrMagnitude < 1e-6f) nrm = (p - centers[r]).normalized;
                    if (Vector3.Dot(nrm, p - centers[r]) < 0f) nrm = -nrm;
                    Vert(p, nrm, uv.Map((float)i / m, (float)r / (n - 1)));
                }
            }
            int stride = m + 1;
            for (int r = 0; r < n - 1; r++)
            {
                for (int i = 0; i < m; i++)
                {
                    int a = baseIdx + r * stride + i, b = a + 1, c = a + stride, d = c + 1;
                    // Chọn chiều quấn theo pháp tuyến đã tính.
                    Vector3 fn = Vector3.Cross(_verts[b] - _verts[a], _verts[d] - _verts[a]);
                    if (fn.sqrMagnitude < 1e-12f) fn = Vector3.Cross(_verts[d] - _verts[a], _verts[c] - _verts[a]);
                    if (Vector3.Dot(fn, _norms[a] + _norms[d]) >= 0f)
                    {
                        _tris.Add(a); _tris.Add(b); _tris.Add(d);
                        _tris.Add(a); _tris.Add(d); _tris.Add(c);
                    }
                    else
                    {
                        _tris.Add(a); _tris.Add(d); _tris.Add(b);
                        _tris.Add(a); _tris.Add(c); _tris.Add(d);
                    }
                }
            }
            if (capStart) AddCap(rings[0], centers[0], (centers[0] - centers[Mathf.Min(1, n - 1)]).normalized, capUv);
            if (capEnd) AddCap(rings[n - 1], centers[n - 1], (centers[n - 1] - centers[Mathf.Max(0, n - 2)]).normalized, capUv);
        }

        private void AddCap(Vector3[] ring, Vector3 center, Vector3 normal, StreakModelRect uv)
        {
            int c = Vert(center, normal, uv.Map(0.5f, 0.5f));
            for (int i = 0; i < ring.Length; i++) Vert(ring[i], normal, uv.Map(0.5f + 0.45f * Mathf.Cos(i * 6.2832f / ring.Length), 0.5f + 0.45f * Mathf.Sin(i * 6.2832f / ring.Length)));
            for (int i = 0; i < ring.Length; i++)
            {
                int a = c + 1 + i, b = c + 1 + (i + 1) % ring.Length;
                if (Vector3.Dot(Vector3.Cross(ring[i] - center, ring[(i + 1) % ring.Length] - center), normal) >= 0f) { _tris.Add(c); _tris.Add(a); _tris.Add(b); }
                else { _tris.Add(c); _tris.Add(b); _tris.Add(a); }
            }
        }

        /// <summary>
        /// Mặt cánh có mặt cắt khí động (mép trước tròn, mép sau nhọn), loft từ gốc tới mút; dây cung theo -Z,
        /// độ dày theo <paramref name="thickAxis"/>; bịt hai đầu.
        /// </summary>
        public void AddWing(Vector3 rootC, Vector3 tipC, float rootChord, float tipChord, float rootThick, float tipThick,
            Vector3 thickAxis, StreakModelRect uv, StreakModelRect capUv)
        {
            // Mặt cắt NACA đối xứng thô: (vị trí dây cung 0..1, nửa độ dày tương đối).
            float[] xs = { 0f, 0.03f, 0.10f, 0.25f, 0.45f, 0.70f, 1f };
            float[] ts = { 0f, 0.55f, 0.85f, 1f, 0.90f, 0.55f, 0.06f };
            int k = xs.Length;
            var rootRing = new Vector3[k * 2 - 1];
            var tipRing = new Vector3[k * 2 - 1];
            Vector3 up = thickAxis.normalized;
            void Fill(Vector3[] ring, Vector3 c, float chord, float thick)
            {
                int idx = 0;
                // Mặt trên từ mép trước tới mép sau, rồi mặt dưới quay về (mép sau có bề dày nhỏ).
                for (int i = 0; i < k; i++)
                {
                    float z = 0.5f * chord - xs[i] * chord;
                    ring[idx++] = c + new Vector3(0f, 0f, z) + up * (ts[i] * thick * 0.5f);
                }
                for (int i = k - 1; i > 0; i--)
                {
                    float z = 0.5f * chord - xs[i] * chord;
                    ring[idx++] = c + new Vector3(0f, 0f, z) - up * (ts[i] * thick * 0.5f);
                }
            }
            Fill(rootRing, rootC, rootChord, rootThick);
            Fill(tipRing, tipC, tipChord, tipThick);
            var midRing = new Vector3[rootRing.Length];
            for (int i = 0; i < midRing.Length; i++) midRing[i] = (rootRing[i] + tipRing[i]) * 0.5f;
            AddLoft(new[] { rootRing, midRing, tipRing }, uv, capStart: true, capEnd: true, capUv);
        }

        /// <summary>Lưới hai mặt (vải dù): mặt ngoài pháp tuyến ra xa trục Y, mặt trong ngược lại.</summary>
        public void AddDoubleSidedGrid(Vector3[,] grid, StreakModelRect uv)
        {
            int rows = grid.GetLength(0) - 1;
            int cols = grid.GetLength(1) - 1;
            for (int side = 0; side < 2; side++)
            {
                int baseIdx = _verts.Count;
                for (int r = 0; r <= rows; r++)
                {
                    for (int c = 0; c <= cols; c++)
                    {
                        Vector3 p = grid[r, c];
                        Vector3 du = grid[r, Mathf.Min(cols, c + 1)] - grid[r, Mathf.Max(0, c - 1)];
                        Vector3 dv = grid[Mathf.Min(rows, r + 1), c] - grid[Mathf.Max(0, r - 1), c];
                        Vector3 n = Vector3.Cross(du, dv).normalized;
                        Vector3 outward = new Vector3(p.x, p.y * 1.6f, p.z);
                        if (Vector3.Dot(n, outward) < 0f) n = -n;
                        if (side == 1) n = -n;
                        Vert(p + n * 0.004f, n, uv.Map((float)c / cols, 1f - (float)r / rows));
                    }
                }
                int stride = cols + 1;
                for (int r = 0; r < rows; r++)
                {
                    for (int c = 0; c < cols; c++)
                    {
                        int a = baseIdx + r * stride + c, b = a + 1, d = a + stride + 1, e = a + stride;
                        Vector3 fn = Vector3.Cross(_verts[b] - _verts[a], _verts[d] - _verts[a]);
                        if (Vector3.Dot(fn, _norms[a]) >= 0f)
                        {
                            _tris.Add(a); _tris.Add(b); _tris.Add(d);
                            _tris.Add(a); _tris.Add(d); _tris.Add(e);
                        }
                        else
                        {
                            _tris.Add(a); _tris.Add(d); _tris.Add(b);
                            _tris.Add(a); _tris.Add(e); _tris.Add(d);
                        }
                    }
                }
            }
        }
    }

    /// <summary>
    /// Atlas PBR thủ tục 512x512 cho mô hình chi viện (albedo sRGB, normal, mask: R metallic, G AO, A smoothness) và texture
    /// đĩa cánh quạt. Sinh một lần mỗi phiên rồi dùng chung (HideFlags.DontSave), không phụ thuộc AssetDatabase khi build.
    /// </summary>
    public static class StreakModelAtlas
    {
        public const int Size = 512;

        public static Texture2D Albedo { get; private set; }
        public static Texture2D Normal { get; private set; }
        public static Texture2D Mask { get; private set; }
        public static Texture2D PropDisc { get; private set; }

        /// <summary>Thời gian sinh atlas lần gần nhất (ms), để đo khựng lần đầu.</summary>
        public static double LastBuildMs { get; private set; }

        public static void Ensure()
        {
            if (Albedo != null && Normal != null && Mask != null && PropDisc != null) return;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            BuildMaps();
            PropDisc = BuildPropDisc();
            LastBuildMs = sw.Elapsed.TotalMilliseconds;
        }

        private static Texture2D NewTex(string name, bool linear, int size)
        {
            return new Texture2D(size, size, TextureFormat.RGBA32, mipChain: true, linear: linear)
            {
                name = name,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Trilinear,
                anisoLevel = 4,
                hideFlags = HideFlags.DontSave,
            };
        }

        private static void BuildMaps()
        {
            const int n = Size;
            var albedo = new Color32[n * n];
            var mask = new Color32[n * n];
            var height = new float[n * n];
            for (int y = 0; y < n; y++)
            {
                float v = (y + 0.5f) / n;
                for (int x = 0; x < n; x++)
                {
                    float u = (x + 0.5f) / n;
                    Paint(u, v, x, y, out Color c, out float h, out float metal, out float ao, out float smooth);
                    int i = y * n + x;
                    albedo[i] = (Color32)c;
                    height[i] = h;
                    mask[i] = new Color32(B(metal), B(ao), 128, B(smooth));
                }
            }

            var normal = new Color32[n * n];
            const float strength = 2.6f;
            for (int y = 0; y < n; y++)
            {
                int ym = Mathf.Max(0, y - 1), yp = Mathf.Min(n - 1, y + 1);
                for (int x = 0; x < n; x++)
                {
                    int xm = Mathf.Max(0, x - 1), xp = Mathf.Min(n - 1, x + 1);
                    float dx = (height[y * n + xp] - height[y * n + xm]) * strength;
                    float dy = (height[yp * n + x] - height[ym * n + x]) * strength;
                    Vector3 nn = new Vector3(-dx, -dy, 1f).normalized;
                    normal[y * n + x] = new Color32(B(nn.x * 0.5f + 0.5f), B(nn.y * 0.5f + 0.5f), B(nn.z * 0.5f + 0.5f), 255);
                }
            }

            Albedo = NewTex("Streak_Albedo", false, n);
            Albedo.SetPixels32(albedo);
            Albedo.Apply(true, true);
            Mask = NewTex("Streak_Mask", true, n);
            Mask.SetPixels32(mask);
            Mask.Apply(true, true);
            Normal = NewTex("Streak_Normal", true, n);
            Normal.SetPixels32(normal);
            Normal.Apply(true, true);
        }

        private static byte B(float f) => (byte)Mathf.Clamp(Mathf.RoundToInt(f * 255f), 0, 255);

        private static float Local(float t, float min, float max) => Mathf.Clamp01((t - min) / (max - min));

        private static void Paint(float u, float v, int px, int py, out Color c, out float h, out float metal, out float ao, out float smooth)
        {
            float n1 = Fbm(u * 18f, v * 18f);
            float n2 = Fbm(u * 60f + 7.3f, v * 60f + 1.9f);
            h = (n2 - 0.5f) * 0.06f;
            metal = 0.1f;
            ao = 1f;
            smooth = 0.3f;

            if (v < 0.22f)
            {
                // Sơn xám UAV: đường ghép tấm, đinh tán, vệt bẩn chảy dọc.
                float lu = Local(u, 0.01f, 0.99f), lv = Local(v, 0.01f, 0.21f);
                c = new Color(0.47f, 0.50f, 0.53f) * (0.95f + 0.08f * n1);
                float streak = Mathf.Clamp01((Fbm(u * 90f, v * 6f) - 0.55f) * 3f);
                c = Color.Lerp(c, new Color(0.36f, 0.37f, 0.37f), streak * 0.35f);
                smooth = 0.34f + 0.06f * n1 - streak * 0.10f;
                metal = 0.12f;
                if (Seam(lu, 8f, 0.006f) || Seam(lv, 3f, 0.012f)) { c *= 0.62f; h -= 0.45f; ao = 0.55f; smooth = 0.2f; }
                else if (Rivet(lu, lv, 8f, 3f)) { c *= 1.1f; h += 0.25f; metal = 0.5f; }
            }
            else if (v < 0.34f)
            {
                float lu = Local(u, 0.01f, 0.99f), lv = Local(v, 0.23f, 0.33f);
                c = new Color(0.17f, 0.18f, 0.20f) * (0.92f + 0.14f * n1);
                smooth = 0.36f + 0.08f * n2;
                metal = 0.2f;
                if (Seam(lu, 10f, 0.006f)) { c *= 0.7f; h -= 0.35f; ao = 0.6f; }
            }
            else if (v < 0.46f)
            {
                // Sơn ô liu TOW: mờ, trầy nhẹ để lộ kim loại.
                float lu = Local(u, 0.01f, 0.99f);
                c = new Color(0.29f, 0.32f, 0.21f) * (0.93f + 0.12f * n1);
                float scratch = Mathf.Clamp01((n2 - 0.70f) * 5f);
                c = Color.Lerp(c, new Color(0.52f, 0.52f, 0.48f), scratch * 0.6f);
                metal = Mathf.Lerp(0.15f, 0.8f, scratch);
                smooth = Mathf.Lerp(0.30f, 0.55f, scratch);
                if (Seam(lu, 6f, 0.004f)) { c *= 0.7f; h -= 0.3f; ao = 0.6f; }
            }
            else if (v < 0.56f)
            {
                // Thép chải xước, gỉ lấm tấm.
                float brushed = Fbm(u * 140f, v * 10f);
                c = new Color(0.40f, 0.41f, 0.43f) * (0.80f + 0.35f * brushed);
                float rust = Mathf.Clamp01((n1 - 0.66f) * 4f);
                c = Color.Lerp(c, new Color(0.36f, 0.22f, 0.12f), rust * 0.55f);
                metal = Mathf.Lerp(0.88f, 0.3f, rust);
                smooth = Mathf.Lerp(0.52f + 0.1f * brushed, 0.18f, rust);
                h += brushed * 0.05f;
            }
            else if (v < 0.76f)
            {
                // Gỗ ván: 5 tấm, vân dọc theo u, khe ván lõm, đinh ở hai đầu.
                float lu = Local(u, 0.01f, 0.99f), lv = Local(v, 0.57f, 0.75f);
                float plankF = lv * 5f;
                int plank = Mathf.Min(4, Mathf.FloorToInt(plankF));
                float inPlank = plankF - plank;
                float tint = 0.86f + 0.22f * Hash01(plank, 17);
                float grain = Mathf.Sin((lu * 38f + Fbm(lu * 6f + plank * 3.1f, inPlank * 3f) * 7f + plank * 1.7f) * 3.1f) * 0.5f + 0.5f;
                float fine = Fbm(lu * 220f, inPlank * 14f + plank * 5f);
                c = new Color(0.52f, 0.38f, 0.22f) * tint * (0.80f + 0.18f * grain + 0.10f * fine);
                float dirt = Mathf.Clamp01((n1 - 0.6f) * 2.5f);
                c = Color.Lerp(c, new Color(0.30f, 0.25f, 0.18f), dirt * 0.4f);
                smooth = 0.14f + 0.06f * grain;
                metal = 0f;
                h += grain * 0.10f + fine * 0.06f;
                float seamD = Mathf.Min(inPlank, 1f - inPlank);
                if (seamD < 0.045f) { c *= 0.45f; h -= 0.5f * (1f - seamD / 0.045f); ao = 0.45f; }
                float nailU = Mathf.Min(Mathf.Abs(lu - 0.05f), Mathf.Abs(lu - 0.95f));
                if (nailU < 0.008f && Mathf.Abs(inPlank - 0.5f) < 0.05f) { c = new Color(0.22f, 0.22f, 0.23f); metal = 0.7f; smooth = 0.4f; h += 0.2f; }
            }
            else if (v < 0.84f)
            {
                // Sơn đỏ tróc.
                c = new Color(0.68f, 0.11f, 0.08f) * (0.92f + 0.12f * n1);
                float chip = Mathf.Clamp01((n2 - 0.68f) * 6f);
                c = Color.Lerp(c, new Color(0.34f, 0.29f, 0.24f), chip);
                smooth = Mathf.Lerp(0.40f, 0.15f, chip);
                metal = 0.05f;
                h -= chip * 0.15f;
            }
            else if (v < 0.91f)
            {
                // Dây đai vải dệt ô liu sẫm.
                float weave = Weave(px, py);
                c = new Color(0.21f, 0.21f, 0.15f) * (0.85f + 0.25f * weave);
                smooth = 0.10f;
                metal = 0f;
                h += weave * 0.25f;
                ao = 0.85f + 0.15f * weave;
            }
            else if (u < 0.40f)
            {
                // Vải dù đỏ / trắng: sợi ripstop, đường may hai mép múi.
                bool red = u < 0.20f;
                float lu = red ? Local(u, 0.01f, 0.19f) : Local(u, 0.21f, 0.39f);
                float lv = Local(v, 0.92f, 0.99f);
                c = red ? new Color(0.80f, 0.19f, 0.14f) : new Color(0.88f, 0.87f, 0.83f);
                float rip = (Seam(lu, 6f, 0.02f) || Seam(lv, 6f, 0.03f)) ? 0.9f : 1f;
                c *= rip * (0.95f + 0.08f * n1);
                float seam = Mathf.Min(lu, 1f - lu);
                if (seam < 0.05f) { c *= 0.78f; h += 0.3f; ao = 0.8f; }
                h += Weave(px, py) * 0.08f;
                smooth = 0.18f;
                metal = 0f;
            }
            else if (u < 0.54f)
            {
                c = new Color(0.86f, 0.66f, 0.12f) * (0.92f + 0.12f * n1);
                smooth = 0.36f;
                metal = 0.05f;
            }
            else if (u < 0.66f)
            {
                // Ống kính: đen bóng, lớp phủ ánh tím ở giữa.
                float lu = Local(u, 0.55f, 0.65f) - 0.5f, lv = Local(v, 0.92f, 0.99f) - 0.5f;
                float r = Mathf.Sqrt(lu * lu + lv * lv) * 2f;
                c = Color.Lerp(new Color(0.10f, 0.08f, 0.16f), new Color(0.02f, 0.025f, 0.03f), Mathf.Clamp01(r * 1.3f));
                smooth = 0.93f;
                metal = 0.35f;
            }
            else if (u < 0.86f)
            {
                // Bảng chữ in: nền ô liu, mũi tên "THIS SIDE UP" và vạch chữ trắng.
                float lu = Local(u, 0.67f, 0.85f), lv = Local(v, 0.92f, 0.99f);
                c = new Color(0.27f, 0.29f, 0.19f) * (0.94f + 0.1f * n1);
                float paint = StencilMask(lu, lv) * (0.75f + 0.25f * n2);
                c = Color.Lerp(c, new Color(0.88f, 0.86f, 0.78f), paint);
                smooth = 0.25f;
                metal = 0.05f;
                h += paint * 0.05f;
            }
            else
            {
                // Dây dù xoắn.
                float twist = Mathf.Sin((u * 400f + v * 400f)) * 0.5f + 0.5f;
                c = new Color(0.13f, 0.13f, 0.12f) * (0.85f + 0.3f * twist);
                smooth = 0.2f;
                metal = 0f;
                h += twist * 0.15f;
            }
        }

        private static bool Seam(float t, float count, float width)
        {
            float f = t * count;
            float d = Mathf.Abs(f - Mathf.Round(f)) / count;
            return d < width;
        }

        private static bool Rivet(float lu, float lv, float cu, float cv)
        {
            float fu = lu * cu, fv = lv * cv * 6f;
            float du = Mathf.Abs(fu - Mathf.Round(fu)) / cu;
            float dv = Mathf.Abs(fv - Mathf.Round(fv) - 0f) / (cv * 6f);
            return du < 0.018f && du > 0.008f && dv < 0.012f;
        }

        private static float Weave(int px, int py)
        {
            int cx = (px >> 1) & 1, cy = (py >> 1) & 1;
            return (cx ^ cy) == 0 ? 0.8f : 0.3f;
        }

        private static float StencilMask(float lu, float lv)
        {
            // Hai mũi tên hướng lên ở trái, ba vạch "chữ" ở phải.
            float m = 0f;
            for (int k = 0; k < 2; k++)
            {
                float cx = 0.10f + k * 0.13f;
                float x = lu - cx, y = lv;
                bool shaft = Mathf.Abs(x) < 0.018f && y > 0.18f && y < 0.62f;
                bool head = y >= 0.58f && y < 0.86f && Mathf.Abs(x) < (0.86f - y) * 0.25f;
                if (shaft || head) m = 1f;
            }
            bool bar = lv > 0.20f && lv < 0.80f && lu > 0.36f && lu < 0.92f && (Seam(lv, 3f, 0.06f) == false) && ((lv > 0.24f && lv < 0.38f) || (lv > 0.46f && lv < 0.58f) || (lv > 0.66f && lv < 0.78f && lu < 0.74f));
            bool gaps = Seam(Local(lu, 0.36f, 0.92f), 9f, 0.012f);
            if (bar && !gaps) m = 1f;
            bool frame = (lu > 0.03f && lu < 0.97f && lv > 0.06f && lv < 0.94f) && (lu < 0.045f || lu > 0.955f || lv < 0.09f || lv > 0.91f);
            if (frame) m = 1f;
            return m;
        }

        private static Texture2D BuildPropDisc()
        {
            const int n = 128;
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
            {
                float ny = (y + 0.5f) / n * 2f - 1f;
                for (int x = 0; x < n; x++)
                {
                    float nx = (x + 0.5f) / n * 2f - 1f;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);
                    if (r > 1f || r < 0.14f) { px[y * n + x] = new Color32(30, 32, 34, 0); continue; }
                    float ang = Mathf.Atan2(ny, nx);
                    float arc = 0.5f + 0.5f * Mathf.Cos(ang * 3f);
                    float edge = Mathf.SmoothStep(1f, 0.9f, r) * Mathf.SmoothStep(0.14f, 0.3f, r);
                    float alpha = edge * (0.18f + 0.22f * arc);
                    px[y * n + x] = new Color32(40, 42, 45, B(alpha));
                }
            }
            Texture2D t = NewTex("Streak_PropDisc", false, n);
            t.SetPixels32(px);
            t.Apply(true, true);
            return t;
        }

        private static float Fbm(float x, float y)
        {
            float v = 0f, amp = 0.55f;
            for (int i = 0; i < 3; i++)
            {
                v += ValueNoise(x, y) * amp;
                x *= 2.07f; y *= 2.07f; amp *= 0.48f;
            }
            return Mathf.Clamp01(v);
        }

        private static float ValueNoise(float x, float y)
        {
            int ix = Mathf.FloorToInt(x), iy = Mathf.FloorToInt(y);
            float fx = x - ix, fy = y - iy;
            fx = fx * fx * (3f - 2f * fx);
            fy = fy * fy * (3f - 2f * fy);
            return Mathf.Lerp(Mathf.Lerp(Hash01(ix, iy), Hash01(ix + 1, iy), fx), Mathf.Lerp(Hash01(ix, iy + 1), Hash01(ix + 1, iy + 1), fx), fy);
        }

        private static float Hash01(int x, int y)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xFFFFu) / 65535f;
            }
        }
    }
}
