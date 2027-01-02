using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using S = TenTides.AirView.JetSwatch;

namespace TenTides.AirView
{
    /// <summary>
    /// Dựng lưới thủ tục tiêm kích một động cơ hư cấu (15 m × 9,6 m × 4,8 m, gốc ở trọng tâm, mũi +Z).
    /// Toàn bộ phần đục (thân, cánh, đuôi, bề mặt điều khiển, càng 3 chân, tên lửa, bom) gộp vào một lưới có xương
    /// (<see cref="SkinnedMeshRenderer"/>) để giữ ≤ 3 draw call khi đỗ mà vẫn xoay/ẩn từng nút độc lập.
    /// </summary>
    public sealed class JetMeshes
    {
        public const float Length = 15.0f;
        public const float Wingspan = 9.6f;
        public const float Height = 4.8f;
        public const int MaxTriangles = 14000;

        public const int BoneHull = 0;
        public const int BoneAileronLeft = 1;
        public const int BoneAileronRight = 2;
        public const int BoneElevonLeft = 3;
        public const int BoneElevonRight = 4;
        public const int BoneRudder = 5;
        public const int BoneNoseGear = 6;
        public const int BoneLeftGear = 7;
        public const int BoneRightGear = 8;
        public const int BoneMissileLeft = 9;
        public const int BoneMissileRight = 10;
        public const int BoneBombLeft = 11;
        public const int BoneBombRight = 12;
        public const int BoneCount = 13;

        public static readonly string[] BoneNames =
        {
            "Hull",
            "AileronLeft",
            "AileronRight",
            "ElevonLeft",
            "ElevonRight",
            "Rudder",
            "NoseGear",
            "LeftMainGear",
            "RightMainGear",
            "MissileLeft",
            "MissileRight",
            "BombLeft",
            "BombRight",
        };

        public static readonly Vector3[] BoneRestPositions =
        {
            Vector3.zero,
            new Vector3(-3.30f, 0.00f, -2.15f),
            new Vector3( 3.30f, 0.00f, -2.15f),
            new Vector3(-0.72f, -0.02f, -5.45f),
            new Vector3( 0.72f, -0.02f, -5.45f),
            new Vector3( 0.00f,  1.65f, -6.28f),
            new Vector3( 0.00f, -0.20f,  4.35f),
            new Vector3(-0.64f, -0.24f, -1.15f),
            new Vector3( 0.64f, -0.24f, -1.15f),
            new Vector3(-4.70f, -0.12f, -1.65f),
            new Vector3( 4.70f, -0.12f, -1.65f),
            new Vector3(-2.15f, -0.38f, -0.95f),
            new Vector3( 2.15f, -0.38f, -0.95f),
        };

        public static readonly Vector3 RudderHingeAxis = new Vector3(0f, 2.03f, -0.76f).normalized;

        public Mesh BodySkinned;
        /// <summary>Lưới dùng khi ngồi trong khoang: bỏ thân và càng để vỏ mũi không tràn vào khoang.</summary>
        public Mesh BodyCockpit;
        public Mesh CanopyGlass;
        public Mesh TeamStripe;
        public Mesh AfterburnerCone;
        public Mesh AfterburnerCore;
        public int TotalTriangles;

        private struct PartMesh
        {
            public Mesh Mesh;
            public int Bone;
            public bool HideInCockpit;
        }

        // Tiết diện thân: z, nửa rộng, đỉnh, đáy (dương, tính xuống).
        private static readonly Vector4[] Stations =
        {
            new Vector4(-6.85f, 0.56f, 0.55f, 0.55f), new Vector4(-6.00f, 0.65f, 0.58f, 0.57f), new Vector4(-4.50f, 0.80f, 0.64f, 0.58f),
            new Vector4(-2.50f, 0.96f, 0.72f, 0.60f), new Vector4(-0.50f, 1.00f, 0.80f, 0.62f), new Vector4( 0.60f, 0.93f, 0.86f, 0.62f),
            new Vector4( 1.30f, 0.82f, 0.84f, 0.60f), new Vector4( 1.90f, 0.72f, 0.58f, 0.58f), new Vector4( 3.00f, 0.65f, 0.50f, 0.55f),
            new Vector4( 4.20f, 0.56f, 0.47f, 0.49f), new Vector4( 5.20f, 0.46f, 0.40f, 0.40f), new Vector4( 6.20f, 0.30f, 0.27f, 0.28f),
            new Vector4( 7.00f, 0.13f, 0.12f, 0.13f), new Vector4( 7.50f, 0.004f, 0.004f, 0.004f),
        };

        private static Vector4 SampleStation(float z)
        {
            int n = Stations.Length;
            if (z <= Stations[0].x) return Stations[0];
            if (z >= Stations[n - 1].x) return Stations[n - 1];
            int i = 0;
            while (z > Stations[i + 1].x) i++;
            Vector4 a = Stations[Mathf.Max(0, i - 1)], b = Stations[i], c = Stations[i + 1], d = Stations[Mathf.Min(n - 1, i + 2)];
            float h = c.x - b.x, t = (z - b.x) / h, t2 = t * t, t3 = t2 * t;
            var r = new Vector4(z, 0f, 0f, 0f);
            for (int k = 1; k < 4; k++)
            {
                // Hermite với tiếp tuyến theo z thật để trạm không cách đều vẫn trơn.
                float m1 = (c[k] - a[k]) / Mathf.Max(0.01f, c.x - a.x) * h;
                float m2 = (d[k] - b[k]) / Mathf.Max(0.01f, d.x - b.x) * h;
                r[k] = Mathf.Max(0.003f, (2 * t3 - 3 * t2 + 1) * b[k] + (t3 - 2 * t2 + t) * m1 + (-2 * t3 + 3 * t2) * c[k] + (t3 - t2) * m2);
            }
            return r;
        }

        public static JetMeshes Create(List<Object> owned)
        {
            var parts = new List<PartMesh>(24);
            var b = new JetSurf();

            void Part(string name, int bone, System.Action build, bool hideInCockpit = false)
            {
                b.Clear();
                build();
                parts.Add(new PartMesh { Mesh = b.ToMesh(name), Bone = bone, HideInCockpit = hideInCockpit });
            }

            Part("Jet_PartFuselage", BoneHull, () => { BuildFuselage(b); BuildIntake(b); BuildNozzle(b); BuildCockpitExterior(b); }, true);
            Part("Jet_PartWings", BoneHull, () => { BuildWings(b); BuildFin(b); BuildPylons(b); });
            for (int s = -1; s <= 1; s += 2)
            {
                int side = s;
                bool left = s < 0;
                Part("Jet_PartAileron", left ? BoneAileronLeft : BoneAileronRight, () => BuildAileron(b, side));
                Part("Jet_PartElevon", left ? BoneElevonLeft : BoneElevonRight, () => BuildHorizontalTail(b, side));
                Part("Jet_PartMainGear", left ? BoneLeftGear : BoneRightGear, () => BuildMainGear(b, side), true);
                Part("Jet_PartMissile", left ? BoneMissileLeft : BoneMissileRight, () => BuildWingtipMissile(b, side));
                Part("Jet_PartBomb", left ? BoneBombLeft : BoneBombRight, () => BuildUnderwingBomb(b, side));
            }
            Part("Jet_PartRudder", BoneRudder, () => BuildRudder(b));
            Part("Jet_PartNoseGear", BoneNoseGear, () => BuildNoseGear(b), true);

            Mesh bodySkinned = AssembleSkinnedMesh(parts, "Jet_BodySkinned");
            Mesh bodyCockpit = AssembleSkinnedMesh(parts.FindAll(p => !p.HideInCockpit), "Jet_BodyCockpit");
            owned.Add(bodySkinned);
            owned.Add(bodyCockpit);
            for (int i = 0; i < parts.Count; i++) DestroyTempMesh(parts[i].Mesh);

            b.Clear();
            BuildCanopyGlass(b);
            Mesh canopyGlass = b.ToMesh("Jet_CanopyGlass");
            owned.Add(canopyGlass);

            b.Clear();
            BuildTeamStripes(b);
            Mesh teamStripe = b.ToMesh("Jet_TeamStripe");
            owned.Add(teamStripe);

            Mesh flameOuter = BuildFlame("Jet_AfterburnerOuter", 0.46f, 5.0f);
            Mesh flameCore = BuildFlame("Jet_AfterburnerCore", 0.27f, 3.2f);
            owned.Add(flameOuter);
            owned.Add(flameCore);

            return new JetMeshes
            {
                BodySkinned = bodySkinned,
                BodyCockpit = bodyCockpit,
                CanopyGlass = canopyGlass,
                TeamStripe = teamStripe,
                AfterburnerCone = flameOuter,
                AfterburnerCore = flameCore,
                TotalTriangles = (bodySkinned.triangles.Length + canopyGlass.triangles.Length + teamStripe.triangles.Length) / 3,
            };
        }

        /// <summary>
        /// Điểm có nằm trong biên bao thân (cộng lề <paramref name="margin"/>) hay không; dùng để xác minh càng đã thu.
        /// </summary>
        public static bool IsPointInsideFuselageEnvelope(Vector3 localPos, float margin = 0.05f)
        {
            if (localPos.z < -6.85f - margin || localPos.z > 7.50f + margin) return false;
            Vector4 s = SampleStation(localPos.z);
            // Bụng có cửa hút gió nên đáy ở khoảng giữa thấp hơn thân.
            float bottom = localPos.z > -2.6f && localPos.z < 3.1f ? 1.05f : s.w;
            return Mathf.Abs(localPos.x) <= s.y + margin && localPos.y <= s.z + margin && localPos.y >= -bottom - margin;
        }

        private static Vector3[] SuperRing(float z, float hw, float yc, float up, float down, int segs, float power)
        {
            var r = new Vector3[segs];
            for (int i = 0; i < segs; i++)
            {
                float a = (float)i / segs * Mathf.PI * 2f;
                float sx = Mathf.Sin(a), cy = -Mathf.Cos(a);
                float x = Mathf.Sign(sx) * Mathf.Pow(Mathf.Abs(sx), 2f / power);
                float y = Mathf.Sign(cy) * Mathf.Pow(Mathf.Abs(cy), 2f / power);
                r[i] = new Vector3(x * hw, yc + y * (y >= 0f ? up : down), z);
            }
            return r;
        }

        private static void BuildFuselage(JetSurf b)
        {
            const int rings = 60;
            var hull = new Vector3[rings][];
            for (int k = 0; k < rings; k++)
            {
                Vector4 s = SampleStation(Mathf.Lerp(-6.85f, 7.50f, (float)k / (rings - 1)));
                hull[k] = SuperRing(s.x, s.y, 0f, s.z, s.w, 40, 2.25f);
            }
            b.Loft(hull, true, S.Paint, capStart: true);
        }

        private static void BuildIntake(JetSurf b)
        {
            const int segs = 32;
            Vector3[] R(float z, float yc, float hw, float hh) => SuperRing(z, hw, yc, hh, hh, segs, 2.7f);
            Vector3[] lipOuter = R(3.05f, -0.80f, 0.47f, 0.25f);
            // Thân hút gió ăn liền vào bụng: đỉnh các vòng nằm sâu trong thân, sườn nở gần bằng thân.
            b.Loft(new[] { R(-3.4f, -0.34f, 0.40f, 0.20f), R(-2.0f, -0.40f, 0.62f, 0.34f), R(-0.4f, -0.52f, 0.72f, 0.42f), R(1.4f, -0.66f, 0.62f, 0.38f), lipOuter }, true, S.Paint);
            // Môi miệng hút tròn, sáng hơn sơn để đọc được miệng từ xa.
            Vector3[] lipNose = R(3.16f, -0.805f, 0.435f, 0.222f);
            Vector3[] lipInner = R(3.09f, -0.81f, 0.39f, 0.185f);
            b.Loft(new[] { lipOuter, lipNose, lipInner }, true, S.Bare);
            b.Loft(new[] { lipInner, R(2.2f, -0.78f, 0.34f, 0.17f), R(1.3f, -0.70f, 0.22f, 0.12f) }, true, S.Dark, capEnd: true, inward: true);
            // Tấm tách lớp biên giữa miệng hút và bụng.
            b.Slab(new Vector3(-0.30f, -0.54f, 3.10f), new Vector3(0.30f, -0.54f, 3.10f), new Vector3(0.30f, -0.54f, 1.9f), new Vector3(-0.30f, -0.54f, 1.9f), Vector3.up * 0.03f, S.Paint);
        }

        private static void BuildNozzle(JetSurf b)
        {
            const int segs = 40;
            Vector3[] Ring(float z, float r, float petal)
            {
                var v = new Vector3[segs];
                for (int i = 0; i < segs; i++)
                {
                    float a = (float)i / segs * Mathf.PI * 2f;
                    float k = r * ((i % 4) == 0 ? 1f - petal : 1f);
                    v[i] = new Vector3(Mathf.Sin(a) * k, -Mathf.Cos(a) * k, z);
                }
                return v;
            }
            // Vành đai, rồi lá loe xếp cánh: khe sâu mỗi 4 đỉnh để thấy từng lá.
            b.Loft(new[] { Ring(-6.75f, 0.575f, 0f), Ring(-6.95f, 0.575f, 0f) }, true, S.Steel);
            b.Loft(new[] { Ring(-6.95f, 0.555f, 0.06f), Ring(-7.22f, 0.52f, 0.07f), Ring(-7.50f, 0.455f, 0.06f) }, true, S.Burnt);
            b.Loft(new[] { Ring(-7.50f, 0.455f, 0.06f), Ring(-7.50f, 0.40f, 0f) }, true, S.Steel, faceBack: true);
            b.Loft(new[] { Ring(-7.50f, 0.40f, 0f), Ring(-6.90f, 0.36f, 0.08f), Ring(-6.30f, 0.34f, 0f) }, true, S.Dark, capEnd: true, inward: true);
            // Vòng giữ lửa và chóp trục.
            b.Loft(new[] { Ring(-6.48f, 0.24f, 0f), Ring(-6.48f, 0.20f, 0f) }, true, S.Burnt, faceBack: true);
            b.Lathe(new Vector3(0f, 0f, -6.31f), Vector3.back, new[] { new Vector2(0f, 0.13f), new Vector2(0.18f, 0.08f), new Vector2(0.30f, 0.005f) }, 16, S.Burnt);
        }

        private static float CanopyTop(float z) => SampleCurve(z, new[] { 1.30f, 1.80f, 2.40f, 3.00f, 3.60f, 4.20f, 4.75f }, new[] { 0.86f, 1.08f, 1.22f, 1.22f, 1.07f, 0.80f, 0.46f });
        private static float CanopyHalfWidth(float z) => SampleCurve(z, new[] { 1.30f, 1.80f, 2.40f, 3.00f, 3.60f, 4.20f, 4.75f }, new[] { 0.28f, 0.42f, 0.47f, 0.46f, 0.40f, 0.28f, 0.04f });

        private static float SampleCurve(float x, float[] xs, float[] ys)
        {
            if (x <= xs[0]) return ys[0];
            for (int i = 0; i < xs.Length - 1; i++)
            {
                if (x <= xs[i + 1]) return Mathf.Lerp(ys[i], ys[i + 1], (x - xs[i]) / (xs[i + 1] - xs[i]));
            }
            return ys[ys.Length - 1];
        }

        private static Vector3[] CanopyArc(float z, int points, float grow)
        {
            Vector4 s = SampleStation(z);
            float hw = CanopyHalfWidth(z);
            // Chân kính đặt đúng trên mặt thân tại mép bên (siêu elip p = 2,25).
            float q = Mathf.Clamp01(hw / s.y);
            float baseY = s.z * Mathf.Pow(1f - Mathf.Pow(q, 2.25f), 1f / 2.25f) - 0.03f;
            float top = Mathf.Max(CanopyTop(z), s.z + 0.01f);
            var v = new Vector3[points];
            for (int i = 0; i < points; i++)
            {
                float a = Mathf.Lerp(-Mathf.PI * 0.5f, Mathf.PI * 0.5f, (float)i / (points - 1));
                v[i] = new Vector3(Mathf.Sin(a) * (hw + grow), baseY + (top - baseY + grow) * Mathf.Pow(Mathf.Max(0f, Mathf.Cos(a)), 0.8f), z);
            }
            return v;
        }

        private static void BuildCanopyGlass(JetSurf b)
        {
            const int rings = 22;
            var r = new Vector3[rings][];
            for (int k = 0; k < rings; k++) r[k] = CanopyArc(Mathf.Lerp(1.30f, 4.75f, (float)k / (rings - 1)), 21, 0f);
            b.Loft(r, false, S.Paint);
        }

        private static void BuildCockpitExterior(JetSurf b)
        {
            // Hai gọng kính và mép khung chạy dọc thân.
            foreach (float z in new[] { 2.05f })
            {
                Vector3[] arc = CanopyArc(z, 17, 0.008f);
                b.Tube(arc, 0.026f, 8, S.Frame);
            }
            const int n = 14;
            var left = new Vector3[n + 1];
            var right = new Vector3[n + 1];
            for (int k = 0; k <= n; k++)
            {
                Vector3[] a = CanopyArc(Mathf.Lerp(1.30f, 4.75f, (float)k / n), 3, 0.005f);
                left[k] = a[0];
                right[k] = a[2];
            }
            b.Tube(left, 0.032f, 8, S.Frame);
            b.Tube(right, 0.032f, 8, S.Frame);
            // Ghế phóng và đầu phi công nhìn qua kính.
            b.Slab(new Vector3(-0.16f, 0.48f, 2.25f), new Vector3(0.16f, 0.48f, 2.25f), new Vector3(0.14f, 0.98f, 2.05f), new Vector3(-0.14f, 0.98f, 2.05f), Vector3.forward * 0.12f, S.Dark);
            b.Slab(new Vector3(-0.24f, 0.50f, 2.42f), new Vector3(0.24f, 0.50f, 2.42f), new Vector3(0.20f, 0.82f, 2.34f), new Vector3(-0.20f, 0.82f, 2.34f), Vector3.forward * 0.18f, S.Olive);
            b.Lathe(new Vector3(0f, 0.80f, 2.38f), Vector3.up, new[] { new Vector2(0f, 0.08f), new Vector2(0.05f, 0.13f), new Vector2(0.14f, 0.14f), new Vector2(0.22f, 0.10f), new Vector2(0.26f, 0.005f) }, 14, S.Frame);
            b.Slab(new Vector3(-0.22f, 0.50f, 3.75f), new Vector3(0.22f, 0.50f, 3.75f), new Vector3(0.18f, 0.66f, 3.55f), new Vector3(-0.18f, 0.66f, 3.55f), Vector3.forward * 0.10f, S.Dark);
        }

        // ---------------- Cánh ----------------

        private static readonly float[] FoilFrac = { 0f, 0.015f, 0.05f, 0.12f, 0.25f, 0.42f, 0.62f, 0.82f, 1f };
        private static readonly float[] FoilThick = { 0f, 0.30f, 0.52f, 0.76f, 0.95f, 1f, 0.78f, 0.42f, 0.05f };

        private struct Sec
        {
            public float X, Lead, Trail, Thick;
            public Sec(float x, float lead, float trail, float thick) { X = x; Lead = lead; Trail = trail; Thick = thick; }
        }

        // LERX: mép trước cong từ sườn thân ra gốc cánh.
        private static readonly Sec[] InnerWing =
        {
            new Sec(0.45f, 4.70f, -3.05f, 0.22f), new Sec(0.62f, 3.90f, -3.05f, 0.22f), new Sec(0.82f, 3.15f, -3.02f, 0.22f),
            new Sec(1.02f, 2.55f, -2.98f, 0.21f), new Sec(1.22f, 2.00f, -2.95f, 0.21f), new Sec(1.40f, 1.72f, -2.92f, 0.20f),
            new Sec(2.16f, 0.95f, -2.78f, 0.17f),
        };

        private static readonly Sec[] OuterWing =
        {
            new Sec(2.16f, 0.95f, -2.12f, 0.17f), new Sec(3.30f, -0.22f, -2.12f, 0.12f), new Sec(4.45f, -1.40f, -2.12f, 0.08f),
            new Sec(4.66f, -1.62f, -2.45f, 0.05f),
        };

        private static void Foil(JetSurf b, Sec[] secs, int s, float y, int swatch, bool capStart = true, bool capEnd = true)
        {
            int n = FoilFrac.Length;
            var up = new Vector3[secs.Length][];
            var down = new Vector3[secs.Length][];
            for (int k = 0; k < secs.Length; k++)
            {
                up[k] = new Vector3[n];
                down[k] = new Vector3[n];
                Sec c = secs[k];
                for (int i = 0; i < n; i++)
                {
                    float z = Mathf.Lerp(c.Lead, c.Trail, FoilFrac[i]);
                    float h = c.Thick * 0.5f * FoilThick[i];
                    up[k][i] = new Vector3(s * c.X, y + h, z);
                    down[k][i] = new Vector3(s * c.X, y - h * 0.8f, z);
                }
            }
            b.Loft(up, false, swatch, faceUp: 1);
            b.Loft(down, false, swatch, faceUp: -1);
            if (capStart) b.Rib(up[0], down[0], new Vector3(-s, 0f, 0f), swatch);
            if (capEnd) b.Rib(up[secs.Length - 1], down[secs.Length - 1], new Vector3(s, 0f, 0f), swatch);
        }

        private static void BuildWings(JetSurf b)
        {
            for (int s = -1; s <= 1; s += 2)
            {
                Foil(b, InnerWing, s, 0f, S.Paint, capStart: false);
                Foil(b, OuterWing, s, 0f, S.Paint, capStart: false);
                // Ray treo tên lửa đầu cánh: mép ngoài đúng |x| = 4,80 m (sải cánh 9,6 m).
                b.Slab(new Vector3(s * 4.64f, -0.06f, -0.80f), new Vector3(s * 4.80f, -0.06f, -0.90f), new Vector3(s * 4.80f, -0.06f, -2.60f), new Vector3(s * 4.64f, -0.06f, -2.60f), Vector3.up * 0.08f, S.Bare);
            }
        }

        private static void BuildAileron(JetSurf b, int s)
        {
            Foil(b, new[] { new Sec(2.19f, -2.15f, -2.76f, 0.10f), new Sec(4.43f, -2.15f, -2.55f, 0.06f) }, s, 0f, S.Paint);
        }

        private static void BuildHorizontalTail(JetSurf b, int s)
        {
            Foil(b, new[] { new Sec(0.66f, -4.45f, -6.55f, 0.13f), new Sec(1.85f, -5.20f, -6.62f, 0.08f), new Sec(2.75f, -5.85f, -6.70f, 0.045f) }, s, -0.02f, S.Paint);
        }

        // ---------------- Đuôi đứng: cánh và bánh lái cắt từ cùng một biên dạng nên liền mặt ----------------

        private static float FinLead(float y) => SampleCurve(y, new[] { 0.40f, 0.70f, 0.95f, 2.95f }, new[] { -2.40f, -3.05f, -3.65f, -5.75f });
        private static float FinTrail(float y) => SampleCurve(y, new[] { 0.40f, 0.75f, 2.70f, 2.95f }, new[] { -6.55f, -6.70f, -7.08f, -7.05f });
        private static float FinHinge(float y) => -6.28f - (y - 1.65f) * 0.374f;
        private static float FinThick(float y) => Mathf.Lerp(0.17f, 0.055f, Mathf.InverseLerp(0.40f, 2.95f, y));

        private static float FinHalf(float y, float z)
        {
            float lead = FinLead(y);
            return FinThick(y) * 0.5f * SampleCurve((lead - z) / (lead - FinTrail(y)), FoilFrac, FoilThick);
        }

        private static void FinBlock(JetSurf b, float[] ys, System.Func<float, float> front, System.Func<float, float> back)
        {
            const int n = 9;
            var frontR = new Vector3[ys.Length];
            var frontL = new Vector3[ys.Length];
            var backR = new Vector3[ys.Length];
            var backL = new Vector3[ys.Length];
            for (int k = 0; k < ys.Length; k++)
            {
                float y = ys[k], a = front(y), c = back(y);
                frontR[k] = new Vector3(FinHalf(y, a), y, a);
                frontL[k] = new Vector3(-frontR[k].x, y, a);
                backR[k] = new Vector3(FinHalf(y, c), y, c);
                backL[k] = new Vector3(-backR[k].x, y, c);
            }
            b.Rib(frontR, frontL, Vector3.forward, S.Paint);
            b.Rib(backR, backL, Vector3.back, S.Paint);
            for (int side = -1; side <= 1; side += 2)
            {
                var g = new Vector3[ys.Length][];
                for (int k = 0; k < ys.Length; k++)
                {
                    g[k] = new Vector3[n];
                    float y = ys[k], a = front(y), c = back(y);
                    for (int i = 0; i < n; i++)
                    {
                        float t = (float)i / (n - 1);
                        float z = Mathf.Lerp(a, c, t * t * 0.35f + t * 0.65f);
                        g[k][i] = new Vector3(side * FinHalf(y, z), y, z);
                    }
                }
                b.Loft(g, false, S.Paint, faceSide: side);
            }
            foreach (int k in new[] { 0, ys.Length - 1 })
            {
                float y = ys[k], a = front(y), c = back(y);
                var left = new Vector3[n];
                var right = new Vector3[n];
                for (int i = 0; i < n; i++)
                {
                    float z = Mathf.Lerp(a, c, (float)i / (n - 1));
                    right[i] = new Vector3(FinHalf(y, z), y, z);
                    left[i] = new Vector3(-right[i].x, y, z);
                }
                b.Rib(right, left, k == 0 ? Vector3.down : Vector3.up, S.Paint);
            }
        }

        private static void BuildFin(JetSurf b)
        {
            FinBlock(b, new[] { 0.40f, 0.55f, 0.70f, 0.75f }, FinLead, FinTrail);
            FinBlock(b, new[] { 0.75f, 0.95f, 1.35f, 1.80f, 2.25f, 2.70f }, FinLead, FinHinge);
            FinBlock(b, new[] { 2.70f, 2.86f, 2.95f }, FinLead, FinTrail);
            for (int s = -1; s <= 1; s += 2)
            {
                // Vây bụng.
                b.Slab(new Vector3(s * 0.42f, -0.46f, -4.55f), new Vector3(s * 0.40f, -0.48f, -6.25f), new Vector3(s * 0.54f, -0.90f, -6.20f), new Vector3(s * 0.54f, -0.90f, -5.35f), new Vector3(s * 0.04f, 0f, 0f), S.Paint);
            }
        }

        private static void BuildRudder(JetSurf b)
        {
            FinBlock(b, new[] { 0.751f, 0.95f, 1.35f, 1.80f, 2.25f, 2.699f }, y => FinHinge(y) - 0.004f, FinTrail);
        }

        private static void BuildPylons(JetSurf b)
        {
            for (int s = -1; s <= 1; s += 2)
            {
                float x = s * 2.15f;
                b.Slab(new Vector3(x, -0.04f, -0.05f), new Vector3(x, -0.04f, -1.90f), new Vector3(x, -0.31f, -1.65f), new Vector3(x, -0.31f, -0.45f), new Vector3(0.08f, 0f, 0f), S.Bare);
            }
        }

        // ---------------- Càng ----------------

        private static void Wheel(JetSurf b, Vector3 hub, float r, float w)
        {
            Vector3 o = hub - new Vector3(w * 0.5f, 0f, 0f);
            b.Lathe(o, Vector3.right, new[]
            {
                new Vector2(0f, r * 0.58f), new Vector2(w * 0.02f, r * 0.84f), new Vector2(w * 0.20f, r * 0.97f), new Vector2(w * 0.5f, r),
                new Vector2(w * 0.80f, r * 0.97f), new Vector2(w * 0.98f, r * 0.84f), new Vector2(w, r * 0.58f),
            }, 28, S.Rubber);
            for (int s = -1; s <= 1; s += 2)
            {
                Vector3 face = hub + Vector3.right * (s * w * 0.40f);
                b.Lathe(face, Vector3.right * s, new[] { new Vector2(0f, r * 0.59f), new Vector2(0.012f, r * 0.50f) }, 20, S.Bare);
                b.Lathe(face + Vector3.right * (s * 0.012f), Vector3.right * s, new[] { new Vector2(0f, r * 0.50f), new Vector2(0f, r * 0.20f) }, 20, S.Steel);
                b.Lathe(face + Vector3.right * (s * 0.012f), Vector3.right * s, new[] { new Vector2(0f, r * 0.20f), new Vector2(0.045f, r * 0.12f), new Vector2(0.05f, 0.005f) }, 12, S.Bare);
            }
        }

        private static void BuildNoseGear(JetSurf b)
        {
            var hub = new Vector3(0f, -1.59f, 4.35f);
            b.Rod(new Vector3(0f, -0.24f, 4.35f), new Vector3(0f, -0.98f, 4.35f), 0.065f, 12, S.Bare);
            b.Rod(new Vector3(0f, -0.98f, 4.35f), new Vector3(0f, -1.30f, 4.35f), 0.042f, 12, S.Chrome);
            b.Rod(new Vector3(-0.11f, -1.30f, 4.35f), new Vector3(0.11f, -1.30f, 4.35f), 0.035f, 8, S.Bare);
            for (int s = -1; s <= 1; s += 2) b.Rod(new Vector3(s * 0.10f, -1.30f, 4.35f), hub + new Vector3(s * 0.10f, 0f, 0f), 0.028f, 8, S.Bare);
            b.Rod(hub - new Vector3(0.12f, 0f, 0f), hub + new Vector3(0.12f, 0f, 0f), 0.025f, 8, S.Chrome);
            // Giằng kéo, càng kéo xoắn, đèn lăn.
            b.Rod(new Vector3(0f, -0.40f, 3.85f), new Vector3(0f, -0.92f, 4.33f), 0.028f, 8, S.Bare);
            b.Rod(new Vector3(0f, -0.92f, 4.28f), new Vector3(0f, -1.08f, 4.16f), 0.018f, 6, S.Steel);
            b.Rod(new Vector3(0f, -1.08f, 4.16f), new Vector3(0f, -1.27f, 4.28f), 0.018f, 6, S.Steel);
            b.Lathe(new Vector3(0f, -0.78f, 4.40f), Vector3.forward, new[] { new Vector2(0f, 0.04f), new Vector2(0.05f, 0.06f), new Vector2(0.065f, 0.005f) }, 12, S.White);
            Wheel(b, hub, 0.26f, 0.14f);
            // Cửa khoang càng mở.
            for (int s = -1; s <= 1; s += 2)
            {
                b.Slab(new Vector3(s * 0.20f, -0.44f, 4.75f), new Vector3(s * 0.20f, -0.50f, 3.85f), new Vector3(s * 0.27f, -0.92f, 3.92f), new Vector3(s * 0.27f, -0.88f, 4.65f), new Vector3(s * 0.02f, 0f, 0f), S.Bare);
            }
        }

        private static void BuildMainGear(JetSurf b, int s)
        {
            var pivot = new Vector3(s * 0.64f, -0.30f, -1.15f);
            var knee = new Vector3(s * 0.90f, -1.05f, -1.15f);
            var axle = new Vector3(s * 0.96f, -1.49f, -1.15f);
            var hub = new Vector3(s * 1.10f, -1.49f, -1.15f);
            b.Rod(pivot, knee, 0.085f, 12, S.Bare);
            b.Rod(knee, axle, 0.052f, 12, S.Chrome);
            b.Rod(axle, hub, 0.04f, 10, S.Steel);
            b.Rod(new Vector3(s * 0.55f, -0.42f, -0.45f), Vector3.Lerp(pivot, knee, 0.85f), 0.035f, 8, S.Bare);
            b.Rod(new Vector3(s * 0.40f, -0.55f, -1.15f), Vector3.Lerp(pivot, knee, 0.6f), 0.028f, 8, S.Steel);
            b.Rod(knee + Vector3.back * 0.06f, new Vector3(s * 0.93f, -1.25f, -1.36f), 0.02f, 6, S.Steel);
            b.Rod(new Vector3(s * 0.93f, -1.25f, -1.36f), axle + Vector3.back * 0.05f, 0.02f, 6, S.Steel);
            Wheel(b, hub, 0.36f, 0.20f);
            b.Slab(new Vector3(s * 0.86f, -0.44f, -0.62f), new Vector3(s * 0.84f, -0.44f, -1.72f), new Vector3(s * 0.94f, -0.98f, -1.52f), new Vector3(s * 0.95f, -0.98f, -0.78f), new Vector3(s * 0.025f, 0f, 0f), S.Bare);
        }

        // ---------------- Vũ khí ----------------

        private static void BuildWingtipMissile(JetSurf b, int s)
        {
            float x = s * 4.70f;
            const float y = -0.13f;
            var tail = new Vector3(x, y, -2.85f);
            b.Lathe(tail, Vector3.forward, new[] { new Vector2(0f, 0.045f), new Vector2(0.06f, 0.062f), new Vector2(2.20f, 0.062f) }, 14, S.White);
            b.Lathe(tail + Vector3.forward * 2.20f, Vector3.forward, new[] { new Vector2(0f, 0.062f), new Vector2(0.14f, 0.052f), new Vector2(0.24f, 0.034f), new Vector2(0.29f, 0.003f) }, 14, S.Frame);
            b.Lathe(tail + Vector3.forward * 1.75f, Vector3.forward, new[] { new Vector2(0f, 0.064f), new Vector2(0.07f, 0.064f) }, 14, S.Yellow);
            for (int k = 0; k < 4; k++)
            {
                Vector3 d = Quaternion.Euler(0f, 0f, 45f + 90f * k) * Vector3.up;
                Vector3 n = Vector3.Cross(d, Vector3.forward) * 0.012f;
                var c = new Vector3(x, y, 0f);
                b.Slab(c + d * 0.05f + Vector3.forward * -2.30f, c + d * 0.05f + Vector3.forward * -2.80f, c + d * 0.135f + Vector3.forward * -2.80f, c + d * 0.135f + Vector3.forward * -2.55f, n, S.White);
                b.Slab(c + d * 0.05f + Vector3.forward * -0.85f, c + d * 0.05f + Vector3.forward * -1.10f, c + d * 0.12f + Vector3.forward * -1.10f, c + d * 0.12f + Vector3.forward * -1.03f, n, S.White);
            }
        }

        private static void BuildUnderwingBomb(JetSurf b, int s)
        {
            float x = s * 2.15f;
            const float y = -0.48f;
            var tail = new Vector3(x, y, -2.05f);
            b.Lathe(tail, Vector3.forward, new[]
            {
                new Vector2(0f, 0.005f), new Vector2(0.02f, 0.07f), new Vector2(0.40f, 0.13f), new Vector2(0.75f, 0.17f), new Vector2(1.35f, 0.17f),
                new Vector2(1.70f, 0.14f), new Vector2(1.95f, 0.08f), new Vector2(2.05f, 0.03f), new Vector2(2.10f, 0.004f),
            }, 18, S.Olive);
            b.Lathe(tail + Vector3.forward * 1.42f, Vector3.forward, new[] { new Vector2(0f, 0.172f), new Vector2(0.07f, 0.171f) }, 18, S.Yellow);
            for (int k = 0; k < 4; k++)
            {
                Vector3 d = Quaternion.Euler(0f, 0f, 45f + 90f * k) * Vector3.up;
                var c = new Vector3(x, y, 0f);
                b.Slab(c + d * 0.08f + Vector3.forward * -1.55f, c + d * 0.07f + Vector3.forward * -2.10f, c + d * 0.24f + Vector3.forward * -2.14f, c + d * 0.24f + Vector3.forward * -1.92f, Vector3.Cross(d, Vector3.forward) * 0.015f, S.Olive);
            }
        }

        /// <summary>Một quả bom rời (cùng khối với bom treo), gốc ở giữa thân, mũi +Z.</summary>
        public static Mesh BuildBombMesh()
        {
            var b = new JetSurf();
            BuildUnderwingBomb(b, 0);
            Mesh m = b.ToMesh("Jet_Bomb");
            Vector3[] v = m.vertices;
            for (int i = 0; i < v.Length; i++) v[i] += new Vector3(0f, 0.48f, 1f);
            m.vertices = v;
            m.RecalculateBounds();
            return m;
        }

        // ---------------- Dải phe: bám sát mặt cánh và đuôi ----------------

        private static void BuildTeamStripes(JetSurf b)
        {
            const int n = 6;
            for (int s = -1; s <= 1; s += 2)
            {
                // Dải trên cánh ngoài (hai mặt).
                for (int face = -1; face <= 1; face += 2)
                {
                    var g = new Vector3[2][];
                    float[] xs = { 2.35f, 3.95f };
                    for (int k = 0; k < 2; k++)
                    {
                        g[k] = new Vector3[n];
                        float x = xs[k];
                        int i0 = x < OuterWing[1].X ? 0 : 1;
                        Sec a = OuterWing[i0], c = OuterWing[i0 + 1];
                        float t = (x - a.X) / (c.X - a.X);
                        float lead = Mathf.Lerp(a.Lead, c.Lead, t), trail = Mathf.Lerp(a.Trail, c.Trail, t), thick = Mathf.Lerp(a.Thick, c.Thick, t);
                        for (int i = 0; i < n; i++)
                        {
                            float f = Mathf.Lerp(0.06f, 0.74f, (float)i / (n - 1));
                            float h = thick * 0.5f * SampleCurve(f, FoilFrac, FoilThick) * (face > 0 ? 1f : 0.8f);
                            g[k][i] = new Vector3(s * x, face * (h + 0.012f), Mathf.Lerp(lead, trail, f));
                        }
                    }
                    b.Loft(g, false, S.Paint, faceUp: face);
                }

                // Dải trên đuôi đứng.
                var fin = new Vector3[3][];
                float[] ys = { 1.75f, 2.17f, 2.60f };
                for (int k = 0; k < 3; k++)
                {
                    fin[k] = new Vector3[n];
                    float y = ys[k];
                    for (int i = 0; i < n; i++)
                    {
                        float z = Mathf.Lerp(FinLead(y) - 0.10f, FinHinge(y) + 0.04f, (float)i / (n - 1));
                        fin[k][i] = new Vector3(s * (FinHalf(y, z) + 0.010f), y, z);
                    }
                }
                b.Loft(fin, false, S.Paint, faceSide: s);
            }
        }

        /// <summary>
        /// Lửa: ba tấm chéo nhau dọc trục (texture vẽ lõi, vòng sốc, rìa tan) cộng một đĩa mềm ở miệng ống xả.
        /// UV: u = dọc lửa 0..1, v = ngang. Gốc ở miệng ống, lửa đi về -Z.
        /// </summary>
        private static Mesh BuildFlame(string name, float radius, float length)
        {
            var v = new List<Vector3>();
            var uv = new List<Vector2>();
            var tris = new List<int>();
            void Quad(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector2 u0, Vector2 u1, Vector2 u2, Vector2 u3)
            {
                int i = v.Count;
                v.Add(p0); v.Add(p1); v.Add(p2); v.Add(p3);
                uv.Add(u0); uv.Add(u1); uv.Add(u2); uv.Add(u3);
                tris.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
            }
            for (int k = 0; k < 4; k++)
            {
                Vector3 d = Quaternion.Euler(0f, 0f, k * 45f) * Vector3.right * radius;
                var end = new Vector3(0f, 0f, -length);
                Quad(-d, d, d + end, -d + end, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f));
            }
            // Đĩa tại miệng: lấy lát đầu của texture theo hai chiều để nhìn từ sau vẫn có quầng.
            float r = radius * 0.85f;
            Quad(new Vector3(-r, -r, -0.02f), new Vector3(-r, r, -0.02f), new Vector3(r, r, -0.02f), new Vector3(r, -r, -0.02f),
                new Vector2(0.06f, 0f), new Vector2(0.06f, 1f), new Vector2(0.06f, 1f), new Vector2(0.06f, 0f));
            var colors = new Color32[v.Count];
            for (int i = 0; i < colors.Length; i++) colors[i] = new Color32(255, 255, 255, 255);
            var m = new Mesh { name = name };
            m.SetVertices(v);
            m.SetUVs(0, uv);
            m.colors32 = colors;
            m.SetTriangles(tris, 0);
            m.RecalculateBounds();
            return m;
        }

        public static void AddOrientedQuad(AirMeshBuilder b, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector3 outwardNormal, AirAtlasRect uv)
        {
            Vector3 cross = Vector3.Cross(p1 - p0, p2 - p0);
            if (Vector3.Dot(cross, outwardNormal) >= 0f) b.AddQuad(p0, p1, p2, p3, uv);
            else b.AddQuad(p0, p3, p2, p1, uv);
        }

        private static Mesh AssembleSkinnedMesh(List<PartMesh> parts, string name)
        {
            var verts = new List<Vector3>(4096);
            var norms = new List<Vector3>(4096);
            var uvs = new List<Vector2>(4096);
            var weights = new List<BoneWeight>(4096);
            var tris = new List<int>(8192);

            for (int p = 0; p < parts.Count; p++)
            {
                Mesh m = parts[p].Mesh;
                int bone = parts[p].Bone;
                Vector3[] pv = m.vertices;
                Vector3[] pn = m.normals;
                Vector2[] pu = m.uv;
                int[] pt = m.triangles;
                int baseIdx = verts.Count;

                for (int i = 0; i < pv.Length; i++)
                {
                    verts.Add(pv[i]);
                    norms.Add(i < pn.Length ? pn[i] : Vector3.up);
                    uvs.Add(i < pu.Length ? pu[i] : Vector2.zero);
                    weights.Add(new BoneWeight { boneIndex0 = bone, weight0 = 1f });
                }

                for (int i = 0; i < pt.Length; i++) tris.Add(baseIdx + pt[i]);
            }

            var mesh = new Mesh
            {
                name = name,
                indexFormat = verts.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16,
            };
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            mesh.boneWeights = weights.ToArray();
            mesh.SetTriangles(tris, 0);

            var bindposes = new Matrix4x4[BoneCount];
            for (int i = 0; i < BoneCount; i++) bindposes[i] = Matrix4x4.Translate(-BoneRestPositions[i]);
            mesh.bindposes = bindposes;

            mesh.RecalculateBounds();
            if (verts.Count > 0) mesh.RecalculateTangents();
            return mesh;
        }

        private static void DestroyTempMesh(Mesh m)
        {
            if (m == null) return;
            if (Application.isPlaying) Object.Destroy(m);
            else Object.DestroyImmediate(m);
        }
    }
}
