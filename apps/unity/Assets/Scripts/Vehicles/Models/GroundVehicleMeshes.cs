using System.Collections.Generic;
using TenTides.Core;
using TenTides.Core.Vehicles;
using UnityEngine;

namespace TenTides.VehiclesView
{
    /// <summary>
    /// Bộ mesh chi tiết sinh bằng code cho xe tăng, jeep, thuyền tuần tra, xuồng RHIB, ổ đại liên và cối 82mm.
    /// Mỗi loại xe được cache bộ mesh dùng chung để giảm cấp phát và bật GPU instancing.
    /// </summary>
    public static class GroundVehicleMeshes
    {
        public sealed class TankSet
        {
            public Mesh Hull;
            public Mesh Turret;
            public Mesh TurretTeam;
            public Mesh Mantlet;
            public Mesh Barrel;
        }

        public sealed class JeepSet
        {
            public Mesh Hull;
            public Mesh Glass;
            public Mesh Team;
            public Mesh Wheel;
            public Mesh Gun;
        }

        public sealed class BoatSet
        {
            public Mesh Hull;
            public Mesh Glass;
            public Mesh Team;
            public Mesh Gun;
        }

        public sealed class NestSet
        {
            public Mesh Base;
            public Mesh Gun;
        }

        public sealed class MortarSet
        {
            public Mesh Base;
            public Mesh Tube;
            public Mesh Bipod;
        }

        /// <summary>
        /// Thân xe tăng (gầm vát, mũi glacis dốc hai tầng, sườn có vè chắn bùn, khoang máy sau). includeRunningGear=false bỏ
        /// 6 bánh chịu lực, bánh chủ động, bánh dẫn hướng và dải xích để <see cref="TankRunningGearBuilder"/> dựng riêng thành lưới có xương.
        /// </summary>
        public static Mesh CreateTankHull(List<Object> owned, bool includeRunningGear, string meshName = "Tank_Hull")
        {
            var b = new VehicleMeshBuilder();
            // 1. Thân xe tăng: gầm vát, mũi glacis dốc hai tầng, sườn có vè chắn bùn, khoang máy sau, 2 dải xích + bánh.
            b.Clear();
            // Thân dưới & mũi vát dốc (lower/upper glacis).
            Vector3[][] hullSections =
            {
                // Đuôi sau (-2.95)
                new[]
                {
                    new Vector3(-1.02f, 0.36f, -2.95f),
                    new Vector3(-1.45f, 0.85f, -2.95f),
                    new Vector3(-1.45f, 1.46f, -2.95f),
                    new Vector3( 1.45f, 1.46f, -2.95f),
                    new Vector3( 1.45f, 0.85f, -2.95f),
                    new Vector3( 1.02f, 0.36f, -2.95f),
                },
                // Giữa thân (-1.50)
                new[]
                {
                    new Vector3(-1.02f, 0.28f, -1.50f),
                    new Vector3(-1.45f, 0.85f, -1.50f),
                    new Vector3(-1.45f, 1.54f, -1.50f),
                    new Vector3( 1.45f, 1.54f, -1.50f),
                    new Vector3( 1.45f, 0.85f, -1.50f),
                    new Vector3( 1.02f, 0.28f, -1.50f),
                },
                // Vai trước (+2.05)
                new[]
                {
                    new Vector3(-1.02f, 0.28f, 2.05f),
                    new Vector3(-1.45f, 0.85f, 2.05f),
                    new Vector3(-1.45f, 1.54f, 2.05f),
                    new Vector3( 1.45f, 1.54f, 2.05f),
                    new Vector3( 1.45f, 0.85f, 2.05f),
                    new Vector3( 1.02f, 0.28f, 2.05f),
                },
                // Đỉnh mũi giáp nghiêng (+3.08)
                new[]
                {
                    new Vector3(-1.02f, 0.72f, 2.86f),
                    new Vector3(-1.42f, 0.96f, 3.08f),
                    new Vector3(-1.38f, 1.14f, 3.08f),
                    new Vector3( 1.38f, 1.14f, 3.08f),
                    new Vector3( 1.42f, 0.96f, 3.08f),
                    new Vector3( 1.02f, 0.72f, 2.86f),
                },
            };
            // Đổi thứ tự mỗi vòng sang CCW khi nhìn từ +Z (+Y -> -X -> -Y -> +X) để mặt ngoài đúng hướng.
            ReverseRings(hullSections);
            b.AddLoftedHull(
                hullSections,
                new[] { VehicleAtlasRegions.Armor, VehicleAtlasRegions.Armor, VehicleAtlasRegions.Armor },
                capStart: true,
                capEnd: true,
                VehicleAtlasRegions.Armor);

            // Vòng cổ tháp pháo + gờ lái xe + đèn pha + móc kéo trước.
            b.AddCylinder(new Vector3(0f, 1.55f, -0.30f), 1.06f, 1.02f, 0.08f, 18, Quaternion.identity, VehicleAtlasRegions.EdgeWear, VehicleAtlasRegions.EdgeWear);
            b.AddBeveledBox(new Vector3(-0.36f, 1.47f, 2.28f), new Vector3(0.46f, 0.14f, 0.36f), 0.03f, Quaternion.Euler(18f, 0f, 0f), VehicleAtlasRegions.EdgeWear, VehicleAtlasRegions.Steel);
            for (int s = -1; s <= 1; s += 2)
            {
                b.AddCylinder(new Vector3(s * 1.12f, 1.24f, 2.68f), 0.08f, 0.08f, 0.14f, 10, Quaternion.Euler(90f, 0f, 0f), VehicleAtlasRegions.Steel, VehicleAtlasRegions.Steel);
                b.AddBox(new Vector3(s * 0.72f, 0.88f, 3.06f), new Vector3(0.08f, 0.12f, 0.16f), Quaternion.identity, VehicleAtlasRegions.Steel);
            }

            // Khoang động cơ phía sau: lưới tản nhiệt + ống xả + 2 thùng dầu phụ.
            b.AddBeveledBox(new Vector3(0f, 1.55f, -2.28f), new Vector3(2.15f, 0.10f, 1.12f), 0.025f, Quaternion.identity, VehicleAtlasRegions.EdgeWear, VehicleAtlasRegions.Steel);
            for (int g = -2; g <= 2; g++)
            {
                b.AddBox(new Vector3(g * 0.36f, 1.60f, -2.28f), new Vector3(0.24f, 0.03f, 0.82f), Quaternion.identity, VehicleAtlasRegions.Steel);
            }
            for (int s = -1; s <= 1; s += 2)
            {
                b.AddCylinder(new Vector3(s * 0.65f, 1.40f, -3.02f), 0.18f, 0.18f, 0.62f, 12, Quaternion.Euler(0f, 0f, 90f), VehicleAtlasRegions.EdgeWear, VehicleAtlasRegions.EdgeWear);
                b.AddBox(new Vector3(s * 1.25f, 1.22f, -2.98f), new Vector3(0.28f, 0.18f, 0.18f), Quaternion.identity, VehicleAtlasRegions.Steel);
            }

            // Tấm chắn bùn hông (side skirts) + vè chắn bùn trước/sau + bánh chịu lực & bánh xích có mắt xích nổi.
            float[] roadWheelZs = { -2.25f, -1.35f, -0.45f, 0.45f, 1.35f, 2.25f };
            for (int s = -1; s <= 1; s += 2)
            {
                float tx = s * 1.38f;
                // Tấm chắn bùn dọc hông.
                b.AddBeveledBox(new Vector3(s * 1.44f, 0.92f, 0.02f), new Vector3(0.68f, 0.22f, 5.75f), 0.03f, Quaternion.identity, VehicleAtlasRegions.ArmorMudGradient, VehicleAtlasRegions.EdgeWear);
                // Nẹp gia cường dọc vè chắn bùn.
                for (int k = -2; k <= 2; k++)
                {
                    b.AddBox(new Vector3(s * 1.74f, 0.90f, k * 1.15f), new Vector3(0.05f, 0.20f, 0.10f), Quaternion.identity, VehicleAtlasRegions.EdgeWear);
                }
                // Chắn bùn nghiêng đầu/đuôi.
                b.AddBox(new Vector3(tx, 0.86f, 2.98f), new Vector3(0.66f, 0.07f, 0.42f), Quaternion.Euler(26f, 0f, 0f), VehicleAtlasRegions.Mud);
                b.AddBox(new Vector3(tx, 0.84f, -2.96f), new Vector3(0.66f, 0.07f, 0.36f), Quaternion.Euler(-22f, 0f, 0f), VehicleAtlasRegions.Mud);

                if (includeRunningGear)
                {
                    // 6 bánh chịu lực.
                    for (int i = 0; i < roadWheelZs.Length; i++)
                    {
                        b.AddWheel(new Vector3(tx, 0.41f, roadWheelZs[i]), 0.37f, 0.56f, 0.27f, 12, 6, Quaternion.identity, VehicleAtlasRegions.Rubber, VehicleAtlasRegions.Mud, VehicleAtlasRegions.EdgeWear);
                    }

                    // Bánh chủ động sau + bánh dẫn hướng trước.
                    b.AddWheel(new Vector3(tx, 0.72f, -2.80f), 0.30f, 0.54f, 0.22f, 12, 8, Quaternion.identity, VehicleAtlasRegions.Steel, VehicleAtlasRegions.EdgeWear, VehicleAtlasRegions.Steel);
                    b.AddWheel(new Vector3(tx, 0.72f, 2.82f), 0.28f, 0.54f, 0.20f, 12, 6, Quaternion.identity, VehicleAtlasRegions.EdgeWear, VehicleAtlasRegions.Mud, VehicleAtlasRegions.Steel);
                }
                // 3 con lăn đỡ xích trên.
                for (int r = -1; r <= 1; r++)
                {
                    b.AddCylinder(new Vector3(tx, 0.82f, r * 1.4f), 0.11f, 0.11f, 0.50f, 8, Quaternion.Euler(0f, 0f, 90f), VehicleAtlasRegions.Steel, VehicleAtlasRegions.Steel);
                }

                // Dải băng xích bọc quanh các bánh + mắt xích (guốc xích) nổi.
                if (includeRunningGear) AddTankTrackBelt(b, tx);
            }

            // Decal sao + số hiệu ở sườn trước thân xe.
            b.AddQuad(new Vector3(-1.462f, 1.12f, 1.35f), new Vector3(-1.462f, 1.42f, 1.35f), new Vector3(-1.462f, 1.42f, 1.75f), new Vector3(-1.462f, 1.12f, 1.75f), VehicleAtlasRegions.DecalNumber);
            b.AddQuad(new Vector3(1.462f, 1.12f, 1.75f), new Vector3(1.462f, 1.42f, 1.75f), new Vector3(1.462f, 1.42f, 1.35f), new Vector3(1.462f, 1.12f, 1.35f), VehicleAtlasRegions.DecalNumber);

            Mesh hullMesh = b.ToMesh(meshName);
            owned.Add(hullMesh);
            return hullMesh;
        }

        public static TankSet CreateTank(List<Object> owned)
        {
            var b = new VehicleMeshBuilder();
            Mesh hullMesh = CreateTankHull(owned, includeRunningGear: true);

            // 2. Tháp pháo vát cạnh + giỏ chứa đồ + nắp chỉ huy + súng máy nóc + ống phóng khói.
            b.Clear();
            Vector3[][] turretSections =
            {
                // Đuôi tháp pháo (-1.62)
                new[]
                {
                    new Vector3(-0.78f, 0.04f, -1.62f),
                    new Vector3(-0.92f, 0.22f, -1.62f),
                    new Vector3(-0.74f, 0.72f, -1.50f),
                    new Vector3( 0.74f, 0.72f, -1.50f),
                    new Vector3( 0.92f, 0.22f, -1.62f),
                    new Vector3( 0.78f, 0.04f, -1.62f),
                },
                // Thân giữa tháp pháo (-0.25)
                new[]
                {
                    new Vector3(-1.12f, 0.03f, -0.25f),
                    new Vector3(-1.18f, 0.26f, -0.25f),
                    new Vector3(-0.92f, 0.76f, -0.25f),
                    new Vector3( 0.92f, 0.76f, -0.25f),
                    new Vector3( 1.18f, 0.26f, -0.25f),
                    new Vector3( 1.12f, 0.03f, -0.25f),
                },
                // Má trước tháp pháo (+0.95)
                new[]
                {
                    new Vector3(-0.92f, 0.03f, 0.95f),
                    new Vector3(-0.96f, 0.28f, 0.95f),
                    new Vector3(-0.74f, 0.74f, 0.85f),
                    new Vector3( 0.74f, 0.74f, 0.85f),
                    new Vector3( 0.96f, 0.28f, 0.95f),
                    new Vector3( 0.92f, 0.03f, 0.95f),
                },
                // Mũi tháp pháo (+1.32)
                new[]
                {
                    new Vector3(-0.56f, 0.06f, 1.32f),
                    new Vector3(-0.58f, 0.28f, 1.32f),
                    new Vector3(-0.46f, 0.68f, 1.18f),
                    new Vector3( 0.46f, 0.68f, 1.18f),
                    new Vector3( 0.58f, 0.28f, 1.32f),
                    new Vector3( 0.56f, 0.06f, 1.32f),
                },
            };
            ReverseRings(turretSections);
            b.AddLoftedHull(
                turretSections,
                new[] { VehicleAtlasRegions.Armor, VehicleAtlasRegions.Armor, VehicleAtlasRegions.Armor },
                capStart: true,
                capEnd: true,
                VehicleAtlasRegions.EdgeWear);

            // Tấm giáp nóc + vòm chỉ huy (cupola) + nắp pháo thủ.
            b.AddBeveledBox(new Vector3(0f, 0.78f, -0.25f), new Vector3(1.56f, 0.12f, 1.88f), 0.03f, Quaternion.identity, VehicleAtlasRegions.EdgeWear, VehicleAtlasRegions.EdgeWear);
            Vector3 cupolaPos = VehicleUtils.WebToUnityLocal(0.45, 0.90, -0.48); // Unity x=-0.45
            b.AddCylinder(cupolaPos, 0.36f, 0.34f, 0.18f, 14, Quaternion.identity, VehicleAtlasRegions.EdgeWear, VehicleAtlasRegions.Armor);
            b.AddCylinder(cupolaPos + new Vector3(0f, 0.10f, 0f), 0.30f, 0.28f, 0.05f, 14, Quaternion.identity, VehicleAtlasRegions.Steel, VehicleAtlasRegions.EdgeWear);
            // Nắp nạp đạn bên phải.
            b.AddCylinder(new Vector3(0.42f, 0.85f, -0.35f), 0.28f, 0.26f, 0.07f, 12, Quaternion.identity, VehicleAtlasRegions.EdgeWear, VehicleAtlasRegions.EdgeWear);

            // Súng máy phòng không trên nóc tháp pháo.
            Vector3 mgBase = cupolaPos + new Vector3(0.18f, 0.12f, 0.28f);
            b.AddCylinder(mgBase + new Vector3(0f, 0.10f, 0f), 0.035f, 0.035f, 0.22f, 8, Quaternion.identity, VehicleAtlasRegions.Steel, VehicleAtlasRegions.Steel);
            b.AddBeveledBox(mgBase + new Vector3(0f, 0.24f, 0.08f), new Vector3(0.12f, 0.14f, 0.42f), 0.015f, Quaternion.identity, VehicleAtlasRegions.Steel, VehicleAtlasRegions.Steel);
            b.AddCylinder(mgBase + new Vector3(0f, 0.25f, 0.56f), 0.028f, 0.022f, 0.65f, 8, Quaternion.Euler(90f, 0f, 0f), VehicleAtlasRegions.Steel, VehicleAtlasRegions.Steel);
            b.AddBox(mgBase + new Vector3(0.10f, 0.22f, 0.08f), new Vector3(0.11f, 0.12f, 0.20f), Quaternion.identity, VehicleAtlasRegions.Armor);

            // Giỏ chứa đồ sau đuôi tháp pháo & ống phóng đạn khói hai bên má.
            b.AddBeveledBox(new Vector3(0f, 0.36f, -1.78f), new Vector3(1.25f, 0.32f, 0.34f), 0.02f, Quaternion.identity, VehicleAtlasRegions.EdgeWear, VehicleAtlasRegions.Steel);
            for (int s = -1; s <= 1; s += 2)
            {
                for (int k = 0; k < 3; k++)
                {
                    Quaternion sRot = Quaternion.Euler(65f, s * (22f + k * 8f), 0f);
                    b.AddCylinder(new Vector3(s * 1.02f, 0.44f, 0.62f + k * 0.10f), 0.042f, 0.045f, 0.24f, 8, sRot, VehicleAtlasRegions.Steel, VehicleAtlasRegions.Steel);
                }
            }

            // Decal sao quân sự hai bên sườn tháp pháo (đặt sát mặt nghiêng).
            b.AddQuad(new Vector3(-1.12f, 0.34f, -0.05f), new Vector3(-1.02f, 0.64f, -0.05f), new Vector3(-1.02f, 0.64f, 0.35f), new Vector3(-1.12f, 0.34f, 0.35f), VehicleAtlasRegions.DecalStar);
            b.AddQuad(new Vector3(1.12f, 0.34f, 0.35f), new Vector3(1.02f, 0.64f, 0.35f), new Vector3(1.02f, 0.64f, -0.05f), new Vector3(1.12f, 0.34f, -0.05f), VehicleAtlasRegions.DecalStar);

            Mesh turretMesh = b.ToMesh("Tank_Turret");
            owned.Add(turretMesh);

            // 3. Dải màu đội trên tháp pháo (ôm sát hai má sau tháp pháo).
            b.Clear();
            b.AddBox(new Vector3(-0.92f, 0.36f, -1.02f), new Vector3(0.04f, 0.16f, 0.74f), Quaternion.Euler(0f, 10f, -16f), VehicleAtlasRegions.Armor);
            b.AddBox(new Vector3( 0.92f, 0.36f, -1.02f), new Vector3(0.04f, 0.16f, 0.74f), Quaternion.Euler(0f, -10f, 16f), VehicleAtlasRegions.Armor);
            Mesh teamMesh = b.ToMesh("Tank_Team", recalculateTangents: false);
            owned.Add(teamMesh);

            // 4. Khiên gốc nòng (mantlet) + súng đồng trục.
            b.Clear();
            b.AddBeveledBox(Vector3.zero, new Vector3(0.84f, 0.48f, 0.56f), 0.07f, Quaternion.identity, VehicleAtlasRegions.EdgeWear, VehicleAtlasRegions.Steel);
            b.AddCylinder(new Vector3(0.28f, 0.04f, 0.45f), 0.025f, 0.022f, 0.50f, 8, Quaternion.Euler(90f, 0f, 0f), VehicleAtlasRegions.Steel, VehicleAtlasRegions.Steel);
            Mesh mantletMesh = b.ToMesh("Tank_Mantlet");
            owned.Add(mantletMesh);

            // 5. Nòng pháo chính: nòng vuốt thon, bầu hút khói (bore evacuator) và loa hãm nòng nhiều rãnh.
            b.Clear();
            float barrelLen = (float)TankSpec.Barrel; // 3.4m
            b.AddCylinder(new Vector3(0f, 0f, 0.35f), 0.145f, 0.13f, 0.55f, 14, Quaternion.Euler(90f, 0f, 0f), VehicleAtlasRegions.EdgeWear, VehicleAtlasRegions.Steel);
            b.AddCylinder(new Vector3(0f, 0f, barrelLen * 0.5f), 0.115f, 0.095f, barrelLen - 0.35f, 14, Quaternion.Euler(90f, 0f, 0f), VehicleAtlasRegions.Steel, VehicleAtlasRegions.Steel);
            // Bầu hút khói giữa nòng.
            b.AddCylinder(new Vector3(0f, 0f, 1.38f), 0.118f, 0.155f, 0.14f, 14, Quaternion.Euler(90f, 0f, 0f), VehicleAtlasRegions.EdgeWear, VehicleAtlasRegions.EdgeWear);
            b.AddCylinder(new Vector3(0f, 0f, 1.62f), 0.155f, 0.155f, 0.36f, 14, Quaternion.Euler(90f, 0f, 0f), VehicleAtlasRegions.EdgeWear, VehicleAtlasRegions.EdgeWear);
            b.AddCylinder(new Vector3(0f, 0f, 1.86f), 0.155f, 0.112f, 0.14f, 14, Quaternion.Euler(90f, 0f, 0f), VehicleAtlasRegions.EdgeWear, VehicleAtlasRegions.EdgeWear);
            // Loa hãm đầu nòng (muzzle brake).
            b.AddBeveledBox(new Vector3(0f, 0f, barrelLen - 0.18f), new Vector3(0.32f, 0.24f, 0.36f), 0.03f, Quaternion.identity, VehicleAtlasRegions.Steel, VehicleAtlasRegions.Steel);
            b.AddCylinder(new Vector3(0f, 0f, barrelLen - 0.01f), 0.135f, 0.135f, 0.05f, 12, Quaternion.Euler(90f, 0f, 0f), VehicleAtlasRegions.Steel, VehicleAtlasRegions.Rubber);
            Mesh barrelMesh = b.ToMesh("Tank_Barrel");
            owned.Add(barrelMesh);

            return new TankSet
            {
                Hull = hullMesh,
                Turret = turretMesh,
                TurretTeam = teamMesh,
                Mantlet = mantletMesh,
                Barrel = barrelMesh,
            };
        }

        private static void AddTankTrackBelt(VehicleMeshBuilder b, float tx)
        {
            // Khung vòng xích khép kín chạy quanh bánh dẫn hướng trước, 6 bánh chịu lực và bánh chủ động sau.
            var loop = new[]
            {
                new Vector3(tx, 0.04f, -2.25f),
                new Vector3(tx, 0.04f,  2.25f),
                new Vector3(tx, 0.48f,  3.06f),
                new Vector3(tx, 0.88f,  3.00f),
                new Vector3(tx, 0.96f,  2.65f),
                new Vector3(tx, 0.95f,  0.00f),
                new Vector3(tx, 0.96f, -2.65f),
                new Vector3(tx, 0.86f, -3.02f),
                new Vector3(tx, 0.48f, -3.02f),
            };
            const float w = 0.62f;
            const float thick = 0.07f;

            for (int i = 0; i < loop.Length; i++)
            {
                Vector3 a = loop[i];
                Vector3 c = loop[(i + 1) % loop.Length];
                Vector3 mid = (a + c) * 0.5f;
                Vector3 seg = c - a;
                float len = seg.magnitude;
                if (len < 0.05f) continue;

                // Hướng nghiêng trong mặt phẳng YZ.
                float pitchDeg = -Mathf.Atan2(seg.y, seg.z) * Mathf.Rad2Deg;
                Quaternion q = Quaternion.Euler(pitchDeg, 0f, 0f);
                b.AddBox(mid, new Vector3(w, thick, len + 0.05f), q, VehicleAtlasRegions.Rubber);

                // Mắt xích (grouser) nổi dọc các đoạn nhìn thấy (trước, sau, trên, dưới).
                int lugs = Mathf.Max(2, Mathf.RoundToInt(len / 0.24f));
                for (int k = 0; k < lugs; k++)
                {
                    float t = (k + 0.5f) / lugs;
                    Vector3 lp = Vector3.Lerp(a, c, t);
                    Vector3 outDir = q * Vector3.up;
                    // Đoạn đáy đi về +Z -> outDir hướng lên trong hộp, nên đảo hướng với đoạn đáy (y < 0.1).
                    if (mid.y < 0.15f) outDir = -outDir;
                    b.AddBox(lp + outDir * (thick * 0.55f), new Vector3(w + 0.03f, 0.032f, 0.075f), q, VehicleAtlasRegions.EdgeWear);
                }
            }
        }

        public static JeepSet CreateJeep(List<Object> owned)
        {
            var b = new VehicleMeshBuilder();

            // 1. Bánh xe địa hình dùng chung cho 4 Wheel_0..3 (bán kính đúng 0.45m khớp VehicleWorld.WheelRoll).
            b.Clear();
            b.AddWheel(Vector3.zero, 0.45f, 0.34f, 0.25f, 16, 5, Quaternion.identity, VehicleAtlasRegions.Rubber, VehicleAtlasRegions.Steel, VehicleAtlasRegions.EdgeWear);
            Mesh wheelMesh = b.ToMesh("Jeep_Wheel");
            owned.Add(wheelMesh);

            // 2. Thân jeep: thân bo, vè bánh xe, capo dốc + lưới tản nhiệt + đèn pha, khung kính chắn gió, ghế, bánh dự phòng, khung chống lật.
            b.Clear();
            // Khung gầm dưới + cản trước thép có ống bảo vệ (bull-bar) + cản sau.
            b.AddBeveledBox(new Vector3(0f, 0.48f, 0f), new Vector3(1.36f, 0.20f, 4.46f), 0.03f, Quaternion.identity, VehicleAtlasRegions.Mud, VehicleAtlasRegions.Mud);
            b.AddBeveledBox(new Vector3(0f, 0.64f, 2.28f), new Vector3(2.02f, 0.20f, 0.22f), 0.04f, Quaternion.identity, VehicleAtlasRegions.Steel, VehicleAtlasRegions.Steel);
            b.AddBeveledBox(new Vector3(0f, 0.88f, 2.34f), new Vector3(1.18f, 0.06f, 0.06f), 0.015f, Quaternion.identity, VehicleAtlasRegions.Steel, VehicleAtlasRegions.Steel);
            for (int s = -1; s <= 1; s += 2)
            {
                b.AddBox(new Vector3(s * 0.56f, 0.76f, 2.32f), new Vector3(0.06f, 0.24f, 0.06f), Quaternion.identity, VehicleAtlasRegions.Steel);
                b.AddBox(new Vector3(s * 0.65f, 0.62f, 2.38f), new Vector3(0.07f, 0.08f, 0.12f), Quaternion.identity, VehicleAtlasRegions.Steel);
            }
            b.AddBeveledBox(new Vector3(0f, 0.60f, -2.28f), new Vector3(2.00f, 0.18f, 0.18f), 0.03f, Quaternion.identity, VehicleAtlasRegions.Steel, VehicleAtlasRegions.Steel);

            // Sàn cabin + thùng xe sau.
            b.AddBeveledBox(new Vector3(0f, 0.72f, 0.05f), new Vector3(1.88f, 0.30f, 1.48f), 0.04f, Quaternion.identity, VehicleAtlasRegions.ArmorMudGradient, VehicleAtlasRegions.EdgeWear);
            b.AddBeveledBox(new Vector3(0f, 0.78f, -1.42f), new Vector3(1.94f, 0.34f, 1.66f), 0.04f, Quaternion.identity, VehicleAtlasRegions.ArmorMudGradient, VehicleAtlasRegions.EdgeWear);

            // Khoang máy kín dưới nắp capo + vách hốc bánh xe để đầu xe liền khối.
            b.AddBeveledBox(new Vector3(0f, 0.80f, 1.48f), new Vector3(1.42f, 0.54f, 1.46f), 0.03f, Quaternion.identity, VehicleAtlasRegions.Mud, VehicleAtlasRegions.EdgeWear);

            // Sườn dưới hai bên + vè bánh xe lồi (wheel arches) trước & sau.
            for (int s = -1; s <= 1; s += 2)
            {
                // Bệ bước chân dọc giữa hai bánh.
                b.AddBeveledBox(new Vector3(s * 0.96f, 0.62f, 0.0f), new Vector3(0.18f, 0.14f, 1.72f), 0.03f, Quaternion.identity, VehicleAtlasRegions.Mud, VehicleAtlasRegions.EdgeWear);
                // Cửa xe khoét thấp & vách thùng sau có viền vát.
                b.AddBeveledBox(new Vector3(s * 0.95f, 1.12f, 0.12f), new Vector3(0.10f, 0.46f, 1.24f), 0.025f, Quaternion.identity, VehicleAtlasRegions.Armor, VehicleAtlasRegions.EdgeWear);
                b.AddBeveledBox(new Vector3(s * 0.96f, 1.20f, -1.38f), new Vector3(0.11f, 0.56f, 1.78f), 0.025f, Quaternion.identity, VehicleAtlasRegions.Armor, VehicleAtlasRegions.EdgeWear);
                // Gương chiếu hậu hai bên cột A.
                b.AddBox(new Vector3(s * 1.06f, 1.56f, 0.72f), new Vector3(0.14f, 0.18f, 0.06f), Quaternion.Euler(0f, -s * 14f, 0f), VehicleAtlasRegions.EdgeWear);

                // Vè chắn bùn bo góc trên mỗi bánh xe (z = ±1.50), nối liền vào thân.
                float[] wheelZs = { 1.50f, -1.50f };
                foreach (float wz in wheelZs)
                {
                    b.AddBox(new Vector3(s * 0.86f, 0.99f, wz), new Vector3(0.48f, 0.08f, 0.66f), Quaternion.identity, VehicleAtlasRegions.EdgeWear);
                    b.AddBox(new Vector3(s * 0.86f, 0.86f, wz + 0.42f), new Vector3(0.48f, 0.08f, 0.34f), Quaternion.Euler(42f, 0f, 0f), VehicleAtlasRegions.Mud);
                    b.AddBox(new Vector3(s * 0.86f, 0.86f, wz - 0.42f), new Vector3(0.48f, 0.08f, 0.34f), Quaternion.Euler(-42f, 0f, 0f), VehicleAtlasRegions.Mud);
                }
            }

            // Nắp capo dốc vát cạnh + lưới tản nhiệt + đèn pha tròn (mép dưới ăn khớp vè chắn bùn).
            b.AddTaperedBox(
                new Vector3(0f, 1.15f, 1.48f),
                new Vector3(1.88f, 0.42f, 1.48f),
                new Vector3(1.72f, 0.42f, 1.38f),
                Quaternion.identity,
                VehicleAtlasRegions.Armor,
                VehicleAtlasRegions.Armor,
                VehicleAtlasRegions.EdgeWear,
                topOffsetZ: -0.05f);
            // Gờ nổi giữa nắp capo.
            b.AddTaperedBox(
                new Vector3(0f, 1.38f, 1.46f),
                new Vector3(1.18f, 0.07f, 1.30f),
                new Vector3(0.98f, 0.07f, 1.20f),
                Quaternion.identity,
                VehicleAtlasRegions.EdgeWear,
                VehicleAtlasRegions.Armor,
                VehicleAtlasRegions.Armor);
            // Mặt ca-lăng tản nhiệt (7 khe dọc) + 2 đèn pha.
            b.AddBox(new Vector3(0f, 1.08f, 2.22f), new Vector3(1.22f, 0.36f, 0.06f), Quaternion.identity, VehicleAtlasRegions.EdgeWear);
            for (int k = -3; k <= 3; k++)
            {
                b.AddBox(new Vector3(k * 0.14f, 1.08f, 2.25f), new Vector3(0.06f, 0.28f, 0.04f), Quaternion.identity, VehicleAtlasRegions.Steel);
            }
            for (int s = -1; s <= 1; s += 2)
            {
                b.AddCylinder(new Vector3(s * 0.72f, 1.08f, 2.20f), 0.11f, 0.11f, 0.08f, 12, Quaternion.Euler(90f, 0f, 0f), VehicleAtlasRegions.Steel, VehicleAtlasRegions.Deck);
            }

            // Decal sao quân sự trên nắp capo.
            b.AddQuad(
                new Vector3(-0.34f, 1.445f, 1.24f),
                new Vector3(-0.34f, 1.445f, 1.76f),
                new Vector3(0.34f, 1.445f, 1.76f),
                new Vector3(0.34f, 1.445f, 1.24f),
                VehicleAtlasRegions.DecalStar);

            // Khung kính chắn gió nghiêng 14 độ.
            Quaternion windRot = Quaternion.Euler(-14f, 0f, 0f);
            Vector3 windCenter = new Vector3(0f, 1.62f, 0.72f);
            b.AddBeveledBox(windCenter + windRot * new Vector3(0f, -0.25f, 0f), new Vector3(1.86f, 0.12f, 0.10f), 0.02f, windRot, VehicleAtlasRegions.EdgeWear, VehicleAtlasRegions.EdgeWear);
            b.AddBeveledBox(windCenter + windRot * new Vector3(0f, 0.26f, 0f), new Vector3(1.82f, 0.09f, 0.10f), 0.02f, windRot, VehicleAtlasRegions.EdgeWear, VehicleAtlasRegions.EdgeWear);
            b.AddBox(windCenter + windRot * new Vector3(-0.87f, 0f, 0f), new Vector3(0.09f, 0.56f, 0.10f), windRot, VehicleAtlasRegions.EdgeWear);
            b.AddBox(windCenter + windRot * new Vector3(0.87f, 0f, 0f), new Vector3(0.09f, 0.56f, 0.10f), windRot, VehicleAtlasRegions.EdgeWear);
            b.AddBox(windCenter, new Vector3(0.05f, 0.46f, 0.09f), windRot, VehicleAtlasRegions.Steel);

            // Cửa hậu + bánh dự phòng + can xăng dự phòng.
            b.AddBeveledBox(new Vector3(0f, 1.20f, -2.26f), new Vector3(1.90f, 0.54f, 0.10f), 0.025f, Quaternion.identity, VehicleAtlasRegions.Armor, VehicleAtlasRegions.EdgeWear);
            b.AddWheel(new Vector3(0.34f, 1.18f, -2.42f), 0.40f, 0.28f, 0.22f, 14, 5, Quaternion.Euler(0f, 90f, 0f), VehicleAtlasRegions.Rubber, VehicleAtlasRegions.Steel, VehicleAtlasRegions.EdgeWear);
            b.AddBeveledBox(new Vector3(-0.56f, 1.18f, -2.38f), new Vector3(0.32f, 0.42f, 0.18f), 0.025f, Quaternion.identity, VehicleAtlasRegions.EdgeWear, VehicleAtlasRegions.Steel);

            // 4 ghế ngồi bọc đệm (khớp toạ độ ghế JeepSeats).
            V3[] seats = VehicleGeometry.SeatsOf("jeep").Seats;
            for (int i = 0; i < seats.Length; i++)
            {
                Vector3 sp = VehicleUtils.WebToUnityLocal(seats[i].X, seats[i].Y - 0.35, seats[i].Z);
                b.AddBeveledBox(sp + new Vector3(0f, 0.08f, 0f), new Vector3(0.46f, 0.14f, 0.46f), 0.025f, Quaternion.identity, VehicleAtlasRegions.EdgeWear, VehicleAtlasRegions.Rubber);
                b.AddBeveledBox(sp + new Vector3(0f, 0.36f, -0.18f), new Vector3(0.44f, 0.46f, 0.12f), 0.025f, Quaternion.Euler(-10f, 0f, 0f), VehicleAtlasRegions.EdgeWear, VehicleAtlasRegions.Rubber);
            }
            // Vô-lăng ghế tài xế (ghế 0: Unity x=-0.45).
            b.AddCylinder(new Vector3(-0.45f, 1.32f, 0.52f), 0.17f, 0.17f, 0.04f, 12, Quaternion.Euler(60f, 0f, 0f), VehicleAtlasRegions.Rubber, VehicleAtlasRegions.Steel);
            b.AddCylinder(new Vector3(-0.45f, 1.20f, 0.62f), 0.03f, 0.03f, 0.26f, 6, Quaternion.Euler(60f, 0f, 0f), VehicleAtlasRegions.Steel, VehicleAtlasRegions.Steel);

            // Khung ống thép chống lật (roll cage) ôm thùng sau, đủ thấp ở z=-0.25 để đại liên quay trên cao không vướng.
            for (int s = -1; s <= 1; s += 2)
            {
                b.AddSweptTube(
                    new[]
                    {
                        new Vector3(s * 0.88f, 1.38f, -0.25f),
                        new Vector3(s * 0.86f, 1.94f, -0.28f),
                        new Vector3(s * 0.86f, 1.94f, -2.14f),
                        new Vector3(s * 0.88f, 1.40f, -2.18f),
                    },
                    new[] { 0.042f, 0.042f, 0.042f, 0.042f },
                    8,
                    capEnds: true,
                    VehicleAtlasRegions.Steel);
            }
            b.AddCylinder(new Vector3(0f, 1.94f, -0.28f), 0.042f, 0.042f, 1.72f, 8, Quaternion.Euler(0f, 0f, 90f), VehicleAtlasRegions.Steel, VehicleAtlasRegions.Steel);
            b.AddCylinder(new Vector3(0f, 1.94f, -2.14f), 0.042f, 0.042f, 1.72f, 8, Quaternion.Euler(0f, 0f, 90f), VehicleAtlasRegions.Steel, VehicleAtlasRegions.Steel);

            // Trụ đỡ đại liên.
            V3 mount = VehicleGeometry.SeatsOf("jeep").Mount;
            Vector3 mPos = VehicleUtils.WebToUnityLocal(mount.X, mount.Y, mount.Z);
            float pedH = (float)mount.Y - 0.90f;
            b.AddCylinder(new Vector3(mPos.x, mPos.y - pedH * 0.5f, mPos.z), 0.075f, 0.095f, pedH, 10, Quaternion.identity, VehicleAtlasRegions.Steel, VehicleAtlasRegions.Steel);
            b.AddCylinder(new Vector3(mPos.x, 0.92f, mPos.z), 0.18f, 0.14f, 0.06f, 10, Quaternion.identity, VehicleAtlasRegions.Steel, VehicleAtlasRegions.Steel);

            Mesh hullMesh = b.ToMesh("Jeep_Hull");
            owned.Add(hullMesh);

            // 3. Kính chắn gió trong suốt.
            b.Clear();
            b.AddBox(windCenter, new Vector3(1.66f, 0.44f, 0.03f), windRot, VehicleAtlasRegions.Armor);
            Mesh glassMesh = b.ToMesh("Jeep_Glass", recalculateTangents: false);
            owned.Add(glassMesh);

            // 4. Dải màu đội trên cửa hông và cửa hậu (không che sao trên capo).
            b.Clear();
            for (int s = -1; s <= 1; s += 2)
            {
                b.AddBox(new Vector3(s * 1.005f, 1.14f, 0.12f), new Vector3(0.02f, 0.14f, 0.78f), Quaternion.identity, VehicleAtlasRegions.Armor);
            }
            b.AddBox(new Vector3(-0.32f, 1.24f, -2.315f), new Vector3(0.36f, 0.14f, 0.02f), Quaternion.identity, VehicleAtlasRegions.Armor);
            Mesh teamMesh = b.ToMesh("Jeep_Team", recalculateTangents: false);
            owned.Add(teamMesh);

            // 5. Đại liên M2 trên thùng xe.
            Mesh gunMesh = BuildMountedHmgMesh(b, "Jeep_Gun", hasShield: true);
            owned.Add(gunMesh);

            return new JeepSet
            {
                Hull = hullMesh,
                Glass = glassMesh,
                Team = teamMesh,
                Wheel = wheelMesh,
                Gun = gunMesh,
            };
        }

        public static BoatSet CreateBoat(List<Object> owned)
        {
            var b = new VehicleMeshBuilder();

            // 1. Thân thuyền tuần tra chữ V mũi nhọn vươn cao, boong chống trượt, cabin bọc thép có radar và 2 máy đuôi.
            b.Clear();
            Vector3[][] hullSections =
            {
                // Đuôi (-3.70)
                new[]
                {
                    new Vector3( 0.00f, -0.32f, -3.70f),
                    new Vector3(-1.05f, -0.08f, -3.70f),
                    new Vector3(-1.32f,  0.66f, -3.70f),
                    new Vector3(-1.20f,  0.76f, -3.70f),
                    new Vector3( 1.20f,  0.76f, -3.70f),
                    new Vector3( 1.32f,  0.66f, -3.70f),
                    new Vector3( 1.05f, -0.08f, -3.70f),
                },
                // Giữa thân (-0.80)
                new[]
                {
                    new Vector3( 0.00f, -0.34f, -0.80f),
                    new Vector3(-1.12f, -0.06f, -0.80f),
                    new Vector3(-1.34f,  0.74f, -0.80f),
                    new Vector3(-1.22f,  0.80f, -0.80f),
                    new Vector3( 1.22f,  0.80f, -0.80f),
                    new Vector3( 1.34f,  0.74f, -0.80f),
                    new Vector3( 1.12f, -0.06f, -0.80f),
                },
                // Vai mũi (+2.10)
                new[]
                {
                    new Vector3( 0.00f, -0.26f, 2.10f),
                    new Vector3(-0.92f,  0.04f, 2.10f),
                    new Vector3(-1.20f,  0.84f, 2.10f),
                    new Vector3(-1.08f,  0.90f, 2.10f),
                    new Vector3( 1.08f,  0.90f, 2.10f),
                    new Vector3( 1.20f,  0.84f, 2.10f),
                    new Vector3( 0.92f,  0.04f, 2.10f),
                },
                // Chóp mũi nhọn vươn lên (+4.10)
                new[]
                {
                    new Vector3( 0.00f,  0.18f, 3.85f),
                    new Vector3(-0.14f,  0.34f, 4.02f),
                    new Vector3(-0.18f,  0.96f, 4.12f),
                    new Vector3(-0.12f,  1.00f, 4.12f),
                    new Vector3( 0.12f,  1.00f, 4.12f),
                    new Vector3( 0.18f,  0.96f, 4.12f),
                    new Vector3( 0.14f,  0.34f, 4.02f),
                },
            };
            // Thứ tự đỉnh đi qua +X -> -X nên cần giữ đúng chiều ngoài: đảo vòng.
            ReverseRings(hullSections);
            b.AddLoftedHull(
                hullSections,
                new[] { VehicleAtlasRegions.Armor, VehicleAtlasRegions.Armor, VehicleAtlasRegions.Armor },
                capStart: true,
                capEnd: true,
                VehicleAtlasRegions.EdgeWear);

            // Sàn boong chống trượt + bệ mũi vát gọn theo hình chữ V của mũi thuyền.
            b.AddBox(new Vector3(0f, 0.65f, -0.60f), new Vector3(2.26f, 0.07f, 5.95f), Quaternion.identity, VehicleAtlasRegions.Deck);
            Vector3[][] foredeckSections =
            {
                new[]
                {
                    new Vector3( 1.04f, 0.65f, 2.10f),
                    new Vector3( 1.04f, 0.78f, 2.10f),
                    new Vector3(-1.04f, 0.78f, 2.10f),
                    new Vector3(-1.04f, 0.65f, 2.10f),
                },
                new[]
                {
                    new Vector3( 0.14f, 0.72f, 3.85f),
                    new Vector3( 0.14f, 0.88f, 3.85f),
                    new Vector3(-0.14f, 0.88f, 3.85f),
                    new Vector3(-0.14f, 0.72f, 3.85f),
                },
            };
            b.AddLoftedHull(foredeckSections, new[] { VehicleAtlasRegions.Deck }, capStart: true, capEnd: true, VehicleAtlasRegions.Deck);

            // Lan can mạn thuyền + cọc buộc dây + ghế dài hai bên.
            for (int s = -1; s <= 1; s += 2)
            {
                b.AddBeveledBox(new Vector3(s * 1.24f, 0.88f, -0.70f), new Vector3(0.11f, 0.24f, 5.75f), 0.02f, Quaternion.identity, VehicleAtlasRegions.EdgeWear, VehicleAtlasRegions.Steel);
                b.AddBox(new Vector3(s * 0.88f, 0.76f, 0.45f), new Vector3(0.36f, 0.18f, 2.10f), Quaternion.identity, VehicleAtlasRegions.EdgeWear);
                b.AddCylinder(new Vector3(s * 1.18f, 0.94f, 2.35f), 0.045f, 0.045f, 0.14f, 8, Quaternion.identity, VehicleAtlasRegions.Steel, VehicleAtlasRegions.Steel);

                // Động cơ gắn ngoài đôi ở đuôi thuyền.
                b.AddBeveledBox(new Vector3(s * 0.52f, 0.76f, -3.96f), new Vector3(0.38f, 0.44f, 0.52f), 0.05f, Quaternion.identity, VehicleAtlasRegions.EdgeWear, VehicleAtlasRegions.Steel);
                b.AddBox(new Vector3(s * 0.52f, 0.28f, -3.96f), new Vector3(0.14f, 0.56f, 0.28f), Quaternion.identity, VehicleAtlasRegions.Steel);
                b.AddBox(new Vector3(s * 0.52f, 0.08f, -4.02f), new Vector3(0.30f, 0.04f, 0.26f), Quaternion.identity, VehicleAtlasRegions.Steel);
            }

            // Cabin lái có khung kính chắn gió dốc + vòm radar trên nóc.
            b.AddBeveledBox(new Vector3(0f, 1.12f, -1.86f), new Vector3(1.30f, 0.88f, 1.08f), 0.04f, Quaternion.identity, VehicleAtlasRegions.Armor, VehicleAtlasRegions.EdgeWear);
            b.AddBeveledBox(new Vector3(0f, 1.98f, -1.78f), new Vector3(1.36f, 0.08f, 1.16f), 0.02f, Quaternion.identity, VehicleAtlasRegions.EdgeWear, VehicleAtlasRegions.EdgeWear);
            Quaternion cabWindRot = Quaternion.Euler(-22f, 0f, 0f);
            b.AddBox(new Vector3(0f, 1.76f, -1.27f), new Vector3(1.28f, 0.07f, 0.07f), cabWindRot, VehicleAtlasRegions.EdgeWear);
            b.AddBox(new Vector3(0f, 1.94f, -1.35f), new Vector3(1.28f, 0.07f, 0.07f), cabWindRot, VehicleAtlasRegions.EdgeWear);
            b.AddBox(new Vector3(-0.61f, 1.76f, -1.31f), new Vector3(0.07f, 0.44f, 0.07f), cabWindRot, VehicleAtlasRegions.EdgeWear);
            b.AddBox(new Vector3(0.61f, 1.76f, -1.31f), new Vector3(0.07f, 0.44f, 0.07f), cabWindRot, VehicleAtlasRegions.EdgeWear);
            b.AddBox(new Vector3(0f, 1.76f, -1.31f), new Vector3(0.04f, 0.40f, 0.07f), cabWindRot, VehicleAtlasRegions.Steel);
            // Cột radar trên nóc cabin.
            b.AddCylinder(new Vector3(0f, 2.16f, -1.85f), 0.045f, 0.035f, 0.32f, 8, Quaternion.identity, VehicleAtlasRegions.Steel, VehicleAtlasRegions.Steel);
            b.AddBox(new Vector3(0f, 2.32f, -1.85f), new Vector3(0.72f, 0.09f, 0.12f), Quaternion.identity, VehicleAtlasRegions.EdgeWear);

            // Số hiệu quân sự ở hai bên cabin lái (áp sát mặt phẳng).
            b.AddQuad(new Vector3(-0.654f, 1.38f, -2.18f), new Vector3(-0.654f, 1.62f, -2.18f), new Vector3(-0.654f, 1.62f, -1.78f), new Vector3(-0.654f, 1.38f, -1.78f), VehicleAtlasRegions.DecalNumber);
            b.AddQuad(new Vector3( 0.654f, 1.38f, -1.78f), new Vector3( 0.654f, 1.62f, -1.78f), new Vector3( 0.654f, 1.62f, -2.18f), new Vector3( 0.654f, 1.38f, -2.18f), VehicleAtlasRegions.DecalNumber);

            V3 mount = VehicleGeometry.SeatsOf("boat").Mount;
            Vector3 mPos = VehicleUtils.WebToUnityLocal(mount.X, mount.Y, mount.Z);
            float pedH = (float)mount.Y - 0.68f;
            b.AddCylinder(new Vector3(mPos.x, mPos.y - pedH * 0.5f, mPos.z), 0.075f, 0.095f, pedH, 10, Quaternion.identity, VehicleAtlasRegions.Steel, VehicleAtlasRegions.Steel);

            Mesh hullMesh = b.ToMesh("Boat_Hull");
            owned.Add(hullMesh);

            // 2. Kính cabin.
            b.Clear();
            b.AddBox(new Vector3(0f, 1.76f, -1.31f), new Vector3(1.16f, 0.38f, 0.03f), cabWindRot, VehicleAtlasRegions.Armor);
            Mesh glassMesh = b.ToMesh("Boat_Glass", recalculateTangents: false);
            owned.Add(glassMesh);

            // 3. Dải màu đội trên cabin & mạn.
            b.Clear();
            for (int s = -1; s <= 1; s += 2)
            {
                b.AddBox(new Vector3(s * 0.66f, 1.24f, -1.86f), new Vector3(0.02f, 0.22f, 0.88f), Quaternion.identity, VehicleAtlasRegions.Armor);
            }
            Mesh teamMesh = b.ToMesh("Boat_Team", recalculateTangents: false);
            owned.Add(teamMesh);

            // 4. Súng máy mũi thuyền.
            Mesh gunMesh = BuildMountedHmgMesh(b, "Boat_Gun", hasShield: true);
            owned.Add(gunMesh);

            return new BoatSet { Hull = hullMesh, Glass = glassMesh, Team = teamMesh, Gun = gunMesh };
        }

        public static BoatSet CreateRhib(List<Object> owned)
        {
            var b = new VehicleMeshBuilder();

            // 1. Thân xuồng RHIB chữ V sắc + phao hơi chữ U liền mạch uốn quanh mũi + bảng điều khiển + khung chữ A đuôi.
            b.Clear();
            Vector3[][] rhibSections =
            {
                new[]
                {
                    new Vector3( 0.00f, -0.22f, -3.10f),
                    new Vector3(-0.76f,  0.04f, -3.10f),
                    new Vector3(-0.84f,  0.42f, -3.10f),
                    new Vector3( 0.84f,  0.42f, -3.10f),
                    new Vector3( 0.76f,  0.04f, -3.10f),
                },
                new[]
                {
                    new Vector3( 0.00f, -0.24f, 0.20f),
                    new Vector3(-0.78f,  0.04f, 0.20f),
                    new Vector3(-0.86f,  0.42f, 0.20f),
                    new Vector3( 0.86f,  0.42f, 0.20f),
                    new Vector3( 0.78f,  0.04f, 0.20f),
                },
                new[]
                {
                    new Vector3( 0.00f, -0.14f, 2.00f),
                    new Vector3(-0.56f,  0.14f, 2.00f),
                    new Vector3(-0.62f,  0.46f, 2.00f),
                    new Vector3( 0.62f,  0.46f, 2.00f),
                    new Vector3( 0.56f,  0.14f, 2.00f),
                },
                new[]
                {
                    new Vector3( 0.00f,  0.14f, 3.05f),
                    new Vector3(-0.14f,  0.28f, 3.05f),
                    new Vector3(-0.18f,  0.50f, 3.05f),
                    new Vector3( 0.18f,  0.50f, 3.05f),
                    new Vector3( 0.14f,  0.28f, 3.05f),
                },
            };
            ReverseRings(rhibSections);
            b.AddLoftedHull(
                rhibSections,
                new[] { VehicleAtlasRegions.Armor, VehicleAtlasRegions.Armor, VehicleAtlasRegions.Armor },
                capStart: true,
                capEnd: true,
                VehicleAtlasRegions.EdgeWear);

            // Sàn chống trượt.
            b.AddBox(new Vector3(0f, 0.36f, -0.40f), new Vector3(1.48f, 0.06f, 5.20f), Quaternion.identity, VehicleAtlasRegions.Deck);

            // Phao hơi cao su liên tục chạy chữ U từ đuôi trái vòng qua mũi sang đuôi phải.
            var tubePts = new List<Vector3>(17);
            var tubeRad = new List<float>(17);
            tubePts.Add(new Vector3(-0.92f, 0.43f, -3.05f)); tubeRad.Add(0.35f);
            tubePts.Add(new Vector3(-0.92f, 0.43f, -1.20f)); tubeRad.Add(0.36f);
            tubePts.Add(new Vector3(-0.92f, 0.44f,  0.80f)); tubeRad.Add(0.36f);
            // Vòng cung mũi 11 điểm.
            for (int i = 0; i <= 10; i++)
            {
                float t = (float)i / 10f;
                float ang = Mathf.Lerp(Mathf.PI, 0f, t);
                float x = Mathf.Cos(ang) * 0.92f;
                float z = 1.65f + Mathf.Sin(ang) * 1.52f;
                float y = 0.45f + Mathf.Sin(ang) * 0.13f;
                float r = Mathf.Lerp(0.36f, 0.27f, Mathf.Sin(ang));
                tubePts.Add(new Vector3(x, y, z));
                tubeRad.Add(r);
            }
            tubePts.Add(new Vector3(0.92f, 0.44f,  0.80f)); tubeRad.Add(0.36f);
            tubePts.Add(new Vector3(0.92f, 0.43f, -1.20f)); tubeRad.Add(0.36f);
            tubePts.Add(new Vector3(0.92f, 0.43f, -3.05f)); tubeRad.Add(0.35f);
            b.AddSweptTube(tubePts.ToArray(), tubeRad.ToArray(), 12, capEnds: true, VehicleAtlasRegions.Rubber);

            // Bảng điều khiển trung tâm + vô-lăng + khung kính chắn gió + tay vịn thép.
            b.AddTaperedBox(new Vector3(0f, 0.80f, -1.05f), new Vector3(0.84f, 0.84f, 0.68f), new Vector3(0.76f, 0.84f, 0.54f), Quaternion.identity, VehicleAtlasRegions.EdgeWear, VehicleAtlasRegions.EdgeWear, VehicleAtlasRegions.EdgeWear);
            b.AddCylinder(new Vector3(0f, 0.98f, -1.36f), 0.16f, 0.16f, 0.04f, 12, Quaternion.Euler(55f, 0f, 0f), VehicleAtlasRegions.Steel, VehicleAtlasRegions.Steel);
            Quaternion rWindRot = Quaternion.Euler(-24f, 0f, 0f);
            b.AddBox(new Vector3(0f, 1.24f, -0.82f), new Vector3(0.82f, 0.05f, 0.05f), rWindRot, VehicleAtlasRegions.Steel);
            b.AddBox(new Vector3(-0.39f, 1.38f, -0.88f), new Vector3(0.05f, 0.30f, 0.05f), rWindRot, VehicleAtlasRegions.Steel);
            b.AddBox(new Vector3(0.39f, 1.38f, -0.88f), new Vector3(0.05f, 0.30f, 0.05f), rWindRot, VehicleAtlasRegions.Steel);

            // Khung vòm radar chữ A phía sau.
            b.AddSweptTube(
                new[]
                {
                    new Vector3(-0.82f, 0.68f, -2.55f),
                    new Vector3(-0.68f, 1.62f, -2.72f),
                    new Vector3( 0.00f, 1.68f, -2.72f),
                    new Vector3( 0.68f, 1.62f, -2.72f),
                    new Vector3( 0.82f, 0.68f, -2.55f),
                },
                new[] { 0.045f, 0.045f, 0.045f, 0.045f, 0.045f },
                8,
                capEnds: true,
                VehicleAtlasRegions.Steel);
            b.AddBox(new Vector3(0f, 1.75f, -2.72f), new Vector3(0.46f, 0.07f, 0.14f), Quaternion.identity, VehicleAtlasRegions.EdgeWear);

            // Động cơ gắn ngoài ở đuôi xuồng.
            b.AddBeveledBox(new Vector3(0f, 0.72f, -3.35f), new Vector3(0.42f, 0.46f, 0.54f), 0.05f, Quaternion.identity, VehicleAtlasRegions.EdgeWear, VehicleAtlasRegions.Steel);
            b.AddBox(new Vector3(0f, 0.24f, -3.35f), new Vector3(0.14f, 0.52f, 0.28f), Quaternion.identity, VehicleAtlasRegions.Steel);
            b.AddBox(new Vector3(0f, 0.04f, -3.40f), new Vector3(0.32f, 0.04f, 0.28f), Quaternion.identity, VehicleAtlasRegions.Steel);

            // Trụ đại liên M2 trên mũi.
            V3 mount = VehicleGeometry.SeatsOf("rhib").Mount;
            Vector3 mPos = VehicleUtils.WebToUnityLocal(mount.X, mount.Y, mount.Z);
            float pedH = (float)mount.Y - 0.38f;
            b.AddCylinder(new Vector3(mPos.x, mPos.y - pedH * 0.5f, mPos.z), 0.075f, 0.095f, pedH, 10, Quaternion.identity, VehicleAtlasRegions.Steel, VehicleAtlasRegions.Steel);

            Mesh hullMesh = b.ToMesh("Rhib_Hull");
            owned.Add(hullMesh);

            // 2. Kính chắn gió console.
            b.Clear();
            b.AddBox(new Vector3(0f, 1.38f, -0.88f), new Vector3(0.76f, 0.28f, 0.03f), rWindRot, VehicleAtlasRegions.Armor);
            Mesh glassMesh = b.ToMesh("Rhib_Glass", recalculateTangents: false);
            owned.Add(glassMesh);

            // 3. Dải màu đội hai bên phao.
            b.Clear();
            for (int s = -1; s <= 1; s += 2)
            {
                b.AddBox(new Vector3(s * 1.29f, 0.45f, 0.35f), new Vector3(0.02f, 0.16f, 1.10f), Quaternion.identity, VehicleAtlasRegions.Armor);
            }
            Mesh teamMesh = b.ToMesh("Rhib_Team", recalculateTangents: false);
            owned.Add(teamMesh);

            // 4. Đại liên M2 mũi.
            Mesh gunMesh = BuildMountedHmgMesh(b, "Rhib_Gun", hasShield: true);
            owned.Add(gunMesh);

            return new BoatSet { Hull = hullMesh, Glass = glassMesh, Team = teamMesh, Gun = gunMesh };
        }

        public static NestSet CreateHmgNest(List<Object> owned)
        {
            var b = new VehicleMeshBuilder();

            // 1. Vòng bao cát hình gối đan dệt gộp thành 1 mesh + giá ba chân thép có chân chống.
            b.Clear();
            AppendSandbagRing(b, 1.2f, 3, 1.1f, front: 1);

            V3 m = NestSpec.Mount;
            Vector3 mPos = VehicleUtils.WebToUnityLocal(m.X, m.Y, m.Z);
            float legLen = (float)m.Y - 0.04f;
            b.AddCylinder(new Vector3(mPos.x, mPos.y - 0.06f, mPos.z), 0.08f, 0.10f, 0.14f, 10, Quaternion.identity, VehicleAtlasRegions.Steel, VehicleAtlasRegions.Steel);
            for (int i = 0; i < 3; i++)
            {
                float a = i * (Mathf.PI * 2f / 3f);
                Quaternion legRot = Quaternion.Euler(Mathf.Cos(a) * 0.45f * Mathf.Rad2Deg, 0f, Mathf.Sin(a) * 0.45f * Mathf.Rad2Deg);
                Vector3 legDir = legRot * Vector3.down;
                Vector3 top = new Vector3(mPos.x, mPos.y - 0.10f, mPos.z);
                Vector3 mid = top + legDir * (legLen * 0.5f);
                Vector3 foot = top + legDir * legLen;
                b.AddCylinder(mid, 0.026f, 0.030f, legLen, 8, legRot, VehicleAtlasRegions.Steel, VehicleAtlasRegions.Steel);
                b.AddBox(foot, new Vector3(0.11f, 0.04f, 0.11f), Quaternion.identity, VehicleAtlasRegions.EdgeWear);
            }
            Mesh baseMesh = b.ToMesh("HmgNest_Base");
            owned.Add(baseMesh);

            // 2. Thân súng đại liên có áo tản nhiệt, hộp đạn, khiên chắn vát cạnh và tay nắm đôi.
            Mesh gunMesh = BuildMountedHmgMesh(b, "HmgNest_Gun", hasShield: true);
            owned.Add(gunMesh);

            return new NestSet { Base = baseMesh, Gun = gunMesh };
        }

        public static MortarSet CreateMortar(List<Object> owned)
        {
            var b = new VehicleMeshBuilder();

            // 1. Nửa vòng bao cát + mâm đế cối có gân chống lún + hòm đạn.
            b.Clear();
            AppendSandbagRing(b, 1.05f, 2, 2.2f, front: 0);

            Vector3 cratePos = VehicleUtils.WebToUnityLocal(0.75, 0.13, -0.55);
            Quaternion crateRot = Quaternion.Euler(0f, -0.4f * Mathf.Rad2Deg, 0f);
            b.AddBeveledBox(cratePos, new Vector3(0.52f, 0.26f, 0.36f), 0.02f, crateRot, VehicleAtlasRegions.Armor, VehicleAtlasRegions.EdgeWear);
            b.AddBox(cratePos + crateRot * new Vector3(0f, 0.10f, 0f), new Vector3(0.55f, 0.06f, 0.38f), crateRot, VehicleAtlasRegions.EdgeWear);
            b.AddBox(cratePos + crateRot * new Vector3(-0.14f, 0.04f, 0.19f), new Vector3(0.05f, 0.08f, 0.02f), crateRot, VehicleAtlasRegions.Steel);
            b.AddBox(cratePos + crateRot * new Vector3( 0.14f, 0.04f, 0.19f), new Vector3(0.05f, 0.08f, 0.02f), crateRot, VehicleAtlasRegions.Steel);

            // Đế tì tròn có gân khía.
            b.AddCylinder(new Vector3(0f, 0.03f, 0f), 0.40f, 0.36f, 0.06f, 16, Quaternion.identity, VehicleAtlasRegions.Steel, VehicleAtlasRegions.EdgeWear);
            b.AddCylinder(new Vector3(0f, 0.08f, 0f), 0.13f, 0.10f, 0.06f, 10, Quaternion.identity, VehicleAtlasRegions.Steel, VehicleAtlasRegions.Steel);
            for (int r = 0; r < 6; r++)
            {
                Quaternion rq = Quaternion.Euler(0f, r * 60f, 0f);
                b.AddBox(rq * new Vector3(0f, 0.065f, 0.24f), new Vector3(0.04f, 0.03f, 0.24f), rq, VehicleAtlasRegions.Steel);
            }
            Mesh baseMesh = b.ToMesh("Mortar_Base");
            owned.Add(baseMesh);

            // 2. Ống phóng cối 82mm + vòng tản nhiệt + loa miệng nòng.
            b.Clear();
            float tubeLen = (float)MortarSpec.Tube; // 1.2m
            b.AddCylinder(new Vector3(0f, 0f, 0.05f), 0.070f, 0.065f, 0.12f, 12, Quaternion.Euler(90f, 0f, 0f), VehicleAtlasRegions.Steel, VehicleAtlasRegions.Steel);
            b.AddCylinder(new Vector3(0f, 0f, tubeLen * 0.5f), 0.056f, 0.052f, tubeLen, 14, Quaternion.Euler(90f, 0f, 0f), VehicleAtlasRegions.Steel, VehicleAtlasRegions.Steel);
            for (int c = 0; c < 4; c++)
            {
                b.AddCylinder(new Vector3(0f, 0f, 0.22f + c * 0.07f), 0.062f, 0.062f, 0.025f, 12, Quaternion.Euler(90f, 0f, 0f), VehicleAtlasRegions.EdgeWear, VehicleAtlasRegions.Steel);
            }
            b.AddCylinder(new Vector3(0f, 0f, tubeLen - 0.02f), 0.060f, 0.072f, 0.09f, 14, Quaternion.Euler(90f, 0f, 0f), VehicleAtlasRegions.EdgeWear, VehicleAtlasRegions.Rubber);
            Mesh tubeMesh = b.ToMesh("Mortar_Tube");
            owned.Add(tubeMesh);

            // 3. Giá hai chân (phải trải từ y=0 xuống y=-1.0 theo hệ BipodPivot vì VehicleWorld scale theo chiều Y).
            b.Clear();
            b.AddCylinder(Vector3.zero, 0.075f, 0.075f, 0.08f, 10, Quaternion.Euler(90f, 0f, 0f), VehicleAtlasRegions.EdgeWear, VehicleAtlasRegions.Steel);
            for (int s = -1; s <= 1; s += 2)
            {
                Vector3 top = new Vector3(s * 0.03f, -0.02f, 0f);
                Vector3 bot = new Vector3(s * 0.34f, -0.98f, 0f);
                Vector3 mid = (top + bot) * 0.5f;
                Vector3 d = bot - top;
                Quaternion q = Quaternion.FromToRotation(Vector3.up, d.normalized);
                b.AddCylinder(mid, 0.024f, 0.028f, d.magnitude, 8, q, VehicleAtlasRegions.Steel, VehicleAtlasRegions.Steel);
                b.AddBox(new Vector3(s * 0.34f, -0.98f, 0f), new Vector3(0.09f, 0.04f, 0.09f), Quaternion.identity, VehicleAtlasRegions.EdgeWear);
            }
            b.AddCylinder(new Vector3(0f, -0.52f, 0f), 0.015f, 0.015f, 0.36f, 6, Quaternion.Euler(0f, 0f, 90f), VehicleAtlasRegions.Steel, VehicleAtlasRegions.Steel);
            Mesh bipodMesh = b.ToMesh("Mortar_Bipod");
            owned.Add(bipodMesh);

            return new MortarSet { Base = baseMesh, Tube = tubeMesh, Bipod = bipodMesh };
        }

        private static Mesh BuildMountedHmgMesh(VehicleMeshBuilder b, string meshName, bool hasShield)
        {
            b.Clear();
            float barrelLen = (float)MountSpec.Barrel; // 1.15m
            // Thân súng + hộp đạn + tay nắm đôi phía sau + áo tản nhiệt + nòng + loa che tia chớp.
            b.AddBeveledBox(new Vector3(0f, 0.01f, 0.06f), new Vector3(0.18f, 0.21f, 0.56f), 0.025f, Quaternion.identity, VehicleAtlasRegions.Steel, VehicleAtlasRegions.Steel);
            b.AddCylinder(new Vector3(0f, 0.02f, 0.48f), 0.066f, 0.062f, 0.42f, 10, Quaternion.Euler(90f, 0f, 0f), VehicleAtlasRegions.EdgeWear, VehicleAtlasRegions.Steel);
            b.AddCylinder(new Vector3(0f, 0.02f, barrelLen * 0.5f + 0.05f), 0.038f, 0.034f, barrelLen, 10, Quaternion.Euler(90f, 0f, 0f), VehicleAtlasRegions.Steel, VehicleAtlasRegions.Steel);
            b.AddCylinder(new Vector3(0f, 0.02f, barrelLen + 0.04f), 0.048f, 0.040f, 0.10f, 10, Quaternion.Euler(90f, 0f, 0f), VehicleAtlasRegions.Steel, VehicleAtlasRegions.Rubber);

            // Hộp đạn bên phải (+X trong Unity = -X trong Web).
            b.AddBeveledBox(new Vector3(0.17f, -0.02f, 0.04f), new Vector3(0.16f, 0.18f, 0.26f), 0.015f, Quaternion.identity, VehicleAtlasRegions.Armor, VehicleAtlasRegions.EdgeWear);
            // Tay nắm bướm phía sau.
            b.AddBox(new Vector3(-0.06f, -0.02f, -0.26f), new Vector3(0.035f, 0.15f, 0.04f), Quaternion.identity, VehicleAtlasRegions.Steel);
            b.AddBox(new Vector3(0.06f, -0.02f, -0.26f), new Vector3(0.035f, 0.15f, 0.04f), Quaternion.identity, VehicleAtlasRegions.Steel);

            if (hasShield)
            {
                // Khiên thép vát hai cánh bên, chừa khe ngắm giữa cho xạ thủ.
                b.AddBeveledBox(new Vector3(0f, -0.04f, 0.40f), new Vector3(0.64f, 0.24f, 0.035f), 0.01f, Quaternion.identity, VehicleAtlasRegions.Armor, VehicleAtlasRegions.EdgeWear);
                b.AddBeveledBox(new Vector3(-0.22f, 0.18f, 0.39f), new Vector3(0.24f, 0.22f, 0.035f), 0.01f, Quaternion.Euler(0f, -14f, 0f), VehicleAtlasRegions.Armor, VehicleAtlasRegions.EdgeWear);
                b.AddBeveledBox(new Vector3(0.22f, 0.18f, 0.39f), new Vector3(0.24f, 0.22f, 0.035f), 0.01f, Quaternion.Euler(0f, 14f, 0f), VehicleAtlasRegions.Armor, VehicleAtlasRegions.EdgeWear);
            }

            return b.ToMesh(meshName);
        }

        private static void AppendSandbagRing(VehicleMeshBuilder b, float r, int rows, float gap, int front)
        {
            for (int row = 0; row < rows; row++)
            {
                int n = Mathf.Max(6, Mathf.RoundToInt(Mathf.PI * 2f * r / 0.74f));
                for (int k = 0; k < n; k++)
                {
                    float a = ((k + (row % 2) * 0.5f) / n) * Mathf.PI * 2f;
                    if (Mathf.Abs(Mathf.Atan2(Mathf.Sin(a - Mathf.PI), Mathf.Cos(a - Mathf.PI))) < gap * 0.5f)
                    {
                        continue;
                    }
                    if (row >= rows - front && Mathf.Cos(a) < 0.3f)
                    {
                        continue;
                    }

                    bool dark = (k + row) % 3 == 0;
                    Vector3 pos = VehicleUtils.WebToUnityLocal(Mathf.Sin(a) * r, 0.18f + row * 0.32f, Mathf.Cos(a) * r);
                    Quaternion rot = Quaternion.Euler(0f, -a * Mathf.Rad2Deg, 0f);
                    b.AddPillowBag(
                        pos,
                        new Vector3(0.78f, 0.36f, 0.44f),
                        rot,
                        dark ? VehicleAtlasRegions.SandbagDark : VehicleAtlasRegions.SandbagLight);
                }
            }
        }

        private static void ReverseRings(Vector3[][] sections)
        {
            for (int i = 0; i < sections.Length; i++)
            {
                System.Array.Reverse(sections[i]);
            }
        }
    }
}
