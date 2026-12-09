using System.Collections.Generic;
using TenTides.Core;
using TenTides.Core.Air;
using TenTides.Core.Vehicles;
using UnityEngine;

namespace TenTides.AirView
{
    /// <summary>
    /// Bộ mesh chi tiết sinh bằng code cho trực thăng vũ trang hạng nhẹ (Little Bird) và ụ phòng không AA.
    /// </summary>
    public static class AirVehicleMeshes
    {
        public sealed class HeliSet
        {
            public Mesh Hull;
            public Mesh Glass;
            public Mesh Team;
            public Mesh MainRotor;
            public Mesh TailRotor;
            public Mesh DoorGun;
            public Mesh RotorDisc;
        }

        public sealed class AaSet
        {
            public Mesh Base;
            public Mesh Turret;
            public Mesh Team;
            public Mesh Launcher;
            public Mesh OpticGlass;
        }

        public static HeliSet CreateHeli(List<Object> owned)
        {
            var b = new AirMeshBuilder();

            // 1. Thân trực thăng thuôn mượt, buồng lái có khung kính & nội thất, gù turbine, đuôi vuốt thon, càng đáp cong, 2 ống rocket.
            b.Clear();

            // Thân dưới & bụng thuôn từ đuôi khoang (-1.35) đến mũi cằm (+2.02).
            Vector3[][] bellySections =
            {
                new[]
                {
                    new Vector3( 0.00f, 0.62f, -1.35f),
                    new Vector3(-0.52f, 0.76f, -1.35f),
                    new Vector3(-0.62f, 1.18f, -1.35f),
                    new Vector3(-0.46f, 1.54f, -1.35f),
                    new Vector3( 0.46f, 1.54f, -1.35f),
                    new Vector3( 0.62f, 1.18f, -1.35f),
                    new Vector3( 0.52f, 0.76f, -1.35f),
                },
                new[]
                {
                    new Vector3( 0.00f, 0.54f, -0.35f),
                    new Vector3(-0.88f, 0.66f, -0.35f),
                    new Vector3(-1.02f, 0.94f, -0.35f),
                    new Vector3(-0.86f, 1.04f, -0.35f),
                    new Vector3( 0.86f, 1.04f, -0.35f),
                    new Vector3( 1.02f, 0.94f, -0.35f),
                    new Vector3( 0.88f, 0.66f, -0.35f),
                },
                new[]
                {
                    new Vector3( 0.00f, 0.54f, 0.75f),
                    new Vector3(-0.86f, 0.68f, 0.75f),
                    new Vector3(-0.98f, 0.98f, 0.75f),
                    new Vector3(-0.82f, 1.08f, 0.75f),
                    new Vector3( 0.82f, 1.08f, 0.75f),
                    new Vector3( 0.98f, 0.98f, 0.75f),
                    new Vector3( 0.86f, 0.68f, 0.75f),
                },
                new[]
                {
                    new Vector3( 0.00f, 0.72f, 1.68f),
                    new Vector3(-0.62f, 0.82f, 1.68f),
                    new Vector3(-0.68f, 1.06f, 1.68f),
                    new Vector3(-0.56f, 1.14f, 1.68f),
                    new Vector3( 0.56f, 1.14f, 1.68f),
                    new Vector3( 0.68f, 1.06f, 1.68f),
                    new Vector3( 0.62f, 0.82f, 1.68f),
                },
                new[]
                {
                    new Vector3( 0.00f, 0.96f, 2.04f),
                    new Vector3(-0.28f, 1.02f, 2.04f),
                    new Vector3(-0.30f, 1.16f, 2.04f),
                    new Vector3(-0.22f, 1.22f, 2.04f),
                    new Vector3( 0.22f, 1.22f, 2.04f),
                    new Vector3( 0.30f, 1.16f, 2.04f),
                    new Vector3( 0.28f, 1.02f, 2.04f),
                },
            };
            ReverseRings(bellySections);
            b.AddLoftedHull(
                bellySections,
                new[] { AirAtlasRegions.Armor, AirAtlasRegions.Armor, AirAtlasRegions.Armor, AirAtlasRegions.Armor },
                capStart: true,
                capEnd: true,
                AirAtlasRegions.EdgeWear);

            // Vách khoang sau + nóc cabin + gù động cơ turbine thuôn hai tầng + 2 ống xả.
            Vector3[][] cowlingSections =
            {
                new[]
                {
                    new Vector3(-0.48f, 1.38f, -1.48f),
                    new Vector3(-0.54f, 1.88f, -1.48f),
                    new Vector3(-0.34f, 2.16f, -1.48f),
                    new Vector3( 0.34f, 2.16f, -1.48f),
                    new Vector3( 0.54f, 1.88f, -1.48f),
                    new Vector3( 0.48f, 1.38f, -1.48f),
                },
                new[]
                {
                    new Vector3(-0.62f, 1.72f, -0.65f),
                    new Vector3(-0.68f, 2.16f, -0.65f),
                    new Vector3(-0.46f, 2.42f, -0.65f),
                    new Vector3( 0.46f, 2.42f, -0.65f),
                    new Vector3( 0.68f, 2.16f, -0.65f),
                    new Vector3( 0.62f, 1.72f, -0.65f),
                },
                new[]
                {
                    new Vector3(-0.78f, 1.98f, 0.35f),
                    new Vector3(-0.76f, 2.22f, 0.35f),
                    new Vector3(-0.46f, 2.38f, 0.35f),
                    new Vector3( 0.46f, 2.38f, 0.35f),
                    new Vector3( 0.76f, 2.22f, 0.35f),
                    new Vector3( 0.78f, 1.98f, 0.35f),
                },
                new[]
                {
                    new Vector3(-0.66f, 1.98f, 0.78f),
                    new Vector3(-0.62f, 2.10f, 0.78f),
                    new Vector3(-0.34f, 2.18f, 0.78f),
                    new Vector3( 0.34f, 2.18f, 0.78f),
                    new Vector3( 0.62f, 2.10f, 0.78f),
                    new Vector3( 0.66f, 1.98f, 0.78f),
                },
            };
            ReverseRings(cowlingSections);
            b.AddLoftedHull(
                cowlingSections,
                new[] { AirAtlasRegions.Armor, AirAtlasRegions.EdgeWear, AirAtlasRegions.EdgeWear },
                capStart: true,
                capEnd: true,
                AirAtlasRegions.EdgeWear);

            // Vách khoang sau ngăn giữa buồng lái/cửa hông và đuôi + 2 cửa hút gió + 2 ống xả turbine.
            b.AddBeveledBox(new Vector3(0f, 1.44f, -0.92f), new Vector3(1.42f, 0.84f, 0.42f), 0.06f, Quaternion.identity, AirAtlasRegions.Armor, AirAtlasRegions.EdgeWear);
            for (int s = -1; s <= 1; s += 2)
            {
                // Cửa hút gió động cơ hai bên trên nóc.
                b.AddTaperedBox(new Vector3(s * 0.56f, 2.14f, 0.10f), new Vector3(0.24f, 0.24f, 0.52f), new Vector3(0.20f, 0.20f, 0.46f), Quaternion.identity, AirAtlasRegions.EdgeWear, AirAtlasRegions.EdgeWear, AirAtlasRegions.EdgeWear);
                b.AddBox(new Vector3(s * 0.56f, 2.14f, 0.36f), new Vector3(0.18f, 0.18f, 0.04f), Quaternion.identity, AirAtlasRegions.Rubber);
                // Ống xả turbine phía sau.
                b.AddCylinder(new Vector3(s * 0.26f, 1.96f, -1.52f), 0.12f, 0.10f, 0.28f, 10, Quaternion.Euler(82f, s * 10f, 0f), AirAtlasRegions.Steel, AirAtlasRegions.Rubber);
                // Cột B đỡ mái khoang hông (chừa cửa rộng cho xạ thủ).
                b.AddBox(new Vector3(s * 0.86f, 1.54f, -0.68f), new Vector3(0.11f, 0.96f, 0.14f), Quaternion.Euler(0f, 0f, s * 8f), AirAtlasRegions.EdgeWear);
                b.AddBox(new Vector3(s * 0.82f, 1.54f, 0.56f), new Vector3(0.10f, 0.96f, 0.12f), Quaternion.Euler(0f, 0f, s * 8f), AirAtlasRegions.EdgeWear);
                // Đòn treo súng máy cửa hông từ sàn ra chốt cửa.
                b.AddCylinder(new Vector3(s * 1.15f, 1.18f, 0.35f), 0.032f, 0.032f, 0.68f, 8, Quaternion.Euler(0f, 0f, -s * 55f), AirAtlasRegions.Steel, AirAtlasRegions.Steel);
            }

            // Nội thất buồng lái: bảng đồng hồ + 2 ghế phi công + cần lái.
            b.AddBeveledBox(new Vector3(0f, 1.16f, 1.48f), new Vector3(1.12f, 0.28f, 0.34f), 0.03f, Quaternion.Euler(14f, 0f, 0f), AirAtlasRegions.EdgeWear, AirAtlasRegions.Rubber);
            for (int s = -1; s <= 1; s += 2)
            {
                b.AddBeveledBox(new Vector3(s * 0.40f, 0.98f, 1.10f), new Vector3(0.38f, 0.10f, 0.38f), 0.02f, Quaternion.identity, AirAtlasRegions.Rubber, AirAtlasRegions.EdgeWear);
                b.AddBeveledBox(new Vector3(s * 0.40f, 1.24f, 0.92f), new Vector3(0.36f, 0.48f, 0.10f), 0.02f, Quaternion.Euler(-12f, 0f, 0f), AirAtlasRegions.Rubber, AirAtlasRegions.EdgeWear);
                b.AddCylinder(new Vector3(s * 0.40f, 1.08f, 1.28f), 0.02f, 0.02f, 0.26f, 6, Quaternion.Euler(18f, 0f, 0f), AirAtlasRegions.Steel, AirAtlasRegions.Steel);
            }

            // Khung kính buồng lái (trụ A nghiêng + sống mũi giữa + viền mái) để kính nhìn sắc nét như thật.
            b.AddSweptTube(
                new[]
                {
                    new Vector3(0f, 1.18f, 2.02f),
                    new Vector3(0f, 1.56f, 1.82f),
                    new Vector3(0f, 1.98f, 1.24f),
                    new Vector3(0f, 2.15f, 0.68f),
                },
                new[] { 0.038f, 0.036f, 0.036f, 0.042f },
                8,
                capEnds: true,
                AirAtlasRegions.EdgeWear);
            for (int s = -1; s <= 1; s += 2)
            {
                b.AddSweptTube(
                    new[]
                    {
                        new Vector3(s * 0.66f, 1.10f, 1.66f),
                        new Vector3(s * 0.78f, 1.56f, 1.38f),
                        new Vector3(s * 0.76f, 1.96f, 0.92f),
                        new Vector3(s * 0.72f, 2.08f, 0.58f),
                    },
                    new[] { 0.038f, 0.035f, 0.035f, 0.040f },
                    8,
                    capEnds: true,
                    AirAtlasRegions.EdgeWear);
            }

            // Đuôi thuôn mượt + cánh đuôi đứng vát + cánh đuôi ngang có winglets + càng bảo vệ đuôi.
            b.AddSweptTube(
                new[]
                {
                    new Vector3(0f, 1.58f, -1.10f),
                    new Vector3(0f, 1.62f, -2.50f),
                    new Vector3(0f, 1.66f, -3.90f),
                    new Vector3(0f, 1.72f, -5.02f),
                },
                new[] { 0.28f, 0.22f, 0.16f, 0.12f },
                12,
                capEnds: true,
                AirAtlasRegions.Armor);
            // Cánh đuôi đứng (vertical fin) vát cạnh + skeg bụng đuôi.
            b.AddTaperedBox(new Vector3(0f, 2.18f, -4.92f), new Vector3(0.08f, 1.02f, 0.72f), new Vector3(0.05f, 1.02f, 0.42f), Quaternion.Euler(-22f, 0f, 0f), AirAtlasRegions.Armor, AirAtlasRegions.EdgeWear, AirAtlasRegions.EdgeWear, topOffsetZ: -0.14f);
            b.AddTaperedBox(new Vector3(0f, 1.40f, -4.80f), new Vector3(0.06f, 0.56f, 0.42f), new Vector3(0.07f, 0.56f, 0.54f), Quaternion.Euler(20f, 0f, 0f), AirAtlasRegions.EdgeWear, AirAtlasRegions.EdgeWear, AirAtlasRegions.Steel);
            // Cánh đuôi ngang + 2 cánh nhỏ đầu mút.
            b.AddBeveledBox(new Vector3(0f, 1.66f, -4.55f), new Vector3(1.64f, 0.06f, 0.42f), 0.015f, Quaternion.identity, AirAtlasRegions.Armor, AirAtlasRegions.EdgeWear);
            for (int s = -1; s <= 1; s += 2)
            {
                b.AddBeveledBox(new Vector3(s * 0.82f, 1.70f, -4.55f), new Vector3(0.05f, 0.34f, 0.40f), 0.01f, Quaternion.identity, AirAtlasRegions.EdgeWear, AirAtlasRegions.EdgeWear);
            }

            // Càng đáp ống cong hai bên (ski cong vểnh mũi + 4 thanh chống ống + vòng kẹp).
            for (int s = -1; s <= 1; s += 2)
            {
                b.AddSweptTube(
                    new[]
                    {
                        new Vector3(s * 0.95f, 0.06f, -1.42f),
                        new Vector3(s * 0.95f, 0.06f,  0.00f),
                        new Vector3(s * 0.95f, 0.06f,  1.45f),
                        new Vector3(s * 0.95f, 0.14f,  1.82f),
                        new Vector3(s * 0.95f, 0.28f,  2.02f),
                    },
                    new[] { 0.052f, 0.052f, 0.052f, 0.050f, 0.045f },
                    10,
                    capEnds: true,
                    AirAtlasRegions.Steel);

                // Thanh chống trước & sau từ càng lên bụng.
                Vector3 fBot = new Vector3(s * 0.95f, 0.08f, 1.05f);
                Vector3 fTop = new Vector3(s * 0.68f, 0.72f, 0.95f);
                b.AddCylinder((fBot + fTop) * 0.5f, 0.036f, 0.038f, (fTop - fBot).magnitude, 8, Quaternion.FromToRotation(Vector3.up, (fTop - fBot).normalized), AirAtlasRegions.Steel, AirAtlasRegions.Steel);

                Vector3 rBot = new Vector3(s * 0.95f, 0.08f, -0.65f);
                Vector3 rTop = new Vector3(s * 0.68f, 0.72f, -0.58f);
                b.AddCylinder((rBot + rTop) * 0.5f, 0.036f, 0.038f, (rTop - rBot).magnitude, 8, Quaternion.FromToRotation(Vector3.up, (rTop - rBot).normalized), AirAtlasRegions.Steel, AirAtlasRegions.Steel);
            }

            // Hai giá phóng rocket 7 nòng theo đúng vị trí HeliPods.Pods.
            for (int i = 0; i < HeliPods.Pods.Length; i++)
            {
                double[] pod = HeliPods.Pods[i];
                Vector3 uPod = AirUtils.WebToUnityLocal(pod[0], pod[1], pod[2]);
                float signX = Mathf.Sign(uPod.x);
                // Cánh phụ treo pod.
                b.AddBeveledBox(new Vector3(uPod.x - signX * 0.28f, uPod.y + 0.14f, uPod.z), new Vector3(0.56f, 0.06f, 0.34f), 0.015f, Quaternion.Euler(0f, 0f, -signX * 14f), AirAtlasRegions.EdgeWear, AirAtlasRegions.Steel);
                // Thân ống phóng rocket + chóp mũi 7 lỗ.
                b.AddCylinder(uPod, 0.175f, 0.175f, 1.24f, 12, Quaternion.Euler(90f, 0f, 0f), AirAtlasRegions.EdgeWear, AirAtlasRegions.Steel);
                b.AddCylinder(uPod + new Vector3(0f, 0f, 0.66f), 0.175f, 0.135f, 0.14f, 12, Quaternion.Euler(90f, 0f, 0f), AirAtlasRegions.Steel, AirAtlasRegions.Rubber);
                b.AddCylinder(uPod + new Vector3(0f, 0f, -0.64f), 0.15f, 0.175f, 0.10f, 12, Quaternion.Euler(90f, 0f, 0f), AirAtlasRegions.Steel, AirAtlasRegions.Rubber);
            }

            // Trục cánh quạt chính trên nóc.
            b.AddCylinder(new Vector3(0f, 2.58f, -0.15f), 0.11f, 0.09f, 0.50f, 12, Quaternion.identity, AirAtlasRegions.Steel, AirAtlasRegions.Steel);
            b.AddCylinder(new Vector3(0f, 2.66f, -0.15f), 0.18f, 0.16f, 0.06f, 12, Quaternion.identity, AirAtlasRegions.EdgeWear, AirAtlasRegions.Steel);

            // Decal sao quân sự ở sườn sau thân.
            b.AddQuad(new Vector3(-0.625f, 1.26f, -1.18f), new Vector3(-0.625f, 1.56f, -1.18f), new Vector3(-0.625f, 1.56f, -0.78f), new Vector3(-0.625f, 1.26f, -0.78f), AirAtlasRegions.DecalStar);
            b.AddQuad(new Vector3( 0.625f, 1.26f, -0.78f), new Vector3( 0.625f, 1.56f, -0.78f), new Vector3( 0.625f, 1.56f, -1.18f), new Vector3( 0.625f, 1.26f, -1.18f), AirAtlasRegions.DecalStar);

            Mesh hullMesh = b.ToMesh("Heli_Hull");
            owned.Add(hullMesh);

            // 2. Kính buồng lái đa diện cong khớp khung A-pillar.
            b.Clear();
            Vector3[][] glassSections =
            {
                new[]
                {
                    new Vector3(-0.74f, 1.12f, 0.78f),
                    new Vector3(-0.70f, 2.06f, 0.62f),
                    new Vector3( 0.00f, 2.13f, 0.70f),
                    new Vector3( 0.70f, 2.06f, 0.62f),
                    new Vector3( 0.74f, 1.12f, 0.78f),
                },
                new[]
                {
                    new Vector3(-0.74f, 1.12f, 1.48f),
                    new Vector3(-0.64f, 1.88f, 1.14f),
                    new Vector3( 0.00f, 1.96f, 1.24f),
                    new Vector3( 0.64f, 1.88f, 1.14f),
                    new Vector3( 0.74f, 1.12f, 1.48f),
                },
                new[]
                {
                    new Vector3(-0.52f, 1.16f, 1.86f),
                    new Vector3(-0.42f, 1.50f, 1.72f),
                    new Vector3( 0.00f, 1.55f, 1.80f),
                    new Vector3( 0.42f, 1.50f, 1.72f),
                    new Vector3( 0.52f, 1.16f, 1.86f),
                },
                new[]
                {
                    new Vector3(-0.24f, 1.20f, 2.02f),
                    new Vector3(-0.18f, 1.32f, 1.98f),
                    new Vector3( 0.00f, 1.34f, 2.01f),
                    new Vector3( 0.18f, 1.32f, 1.98f),
                    new Vector3( 0.24f, 1.20f, 2.02f),
                },
            };
            // Chỉ tạo mặt kính vòm trên hướng ra ngoài (không nối đáy qua cabin để nhìn xuyên vào ghế lái).
            for (int s = 0; s < glassSections.Length - 1; s++)
            {
                Vector3[] r0 = glassSections[s];
                Vector3[] r1 = glassSections[s + 1];
                for (int i = 0; i < r0.Length - 1; i++)
                {
                    b.AddQuad(r0[i], r1[i], r1[i + 1], r0[i + 1], AirAtlasRegions.Armor);
                }
            }
            Mesh glassMesh = b.ToMesh("Heli_Glass", recalculateTangents: false);
            owned.Add(glassMesh);

            // 3. Dải màu đội (vòng trên đuôi + hai bên khoang thân).
            b.Clear();
            b.AddCylinder(new Vector3(0f, 1.63f, -2.90f), 0.218f, 0.205f, 0.45f, 12, Quaternion.Euler(90f, 0f, 0f), AirAtlasRegions.Armor, AirAtlasRegions.Armor, false, false);
            for (int s = -1; s <= 1; s += 2)
            {
                b.AddBox(new Vector3(s * 0.89f, 0.84f, -0.05f), new Vector3(0.03f, 0.14f, 0.62f), Quaternion.identity, AirAtlasRegions.Armor);
            }
            Mesh teamMesh = b.ToMesh("Heli_Team", recalculateTangents: false);
            owned.Add(teamMesh);

            // 4. Cánh quạt chính (4 lá dạng airfoil thuôn có độ dày, gốc cánh & đầu cánh vạch vàng).
            b.Clear();
            b.AddCylinder(Vector3.zero, 0.23f, 0.20f, 0.16f, 14, Quaternion.identity, AirAtlasRegions.Steel, AirAtlasRegions.EdgeWear);
            b.AddCylinder(new Vector3(0f, 0.11f, 0f), 0.13f, 0.08f, 0.08f, 12, Quaternion.identity, AirAtlasRegions.EdgeWear, AirAtlasRegions.Steel);
            float bladeLen = (float)HeliSpec.Rotor;
            for (int k = 0; k < 4; k++)
            {
                Quaternion rot = Quaternion.Euler(0f, k * 90f, 0f);
                // Cổ kẹp gốc cánh.
                b.AddCylinder(rot * new Vector3(0f, 0f, 0.34f), 0.055f, 0.045f, 0.42f, 8, rot * Quaternion.Euler(90f, 0f, 0f), AirAtlasRegions.Steel, AirAtlasRegions.Steel);
                // Thân lá cánh chính thuôn airfoil (nhiều tiết diện để thấy độ dày và cạnh vát).
                b.AddTaperedBox(rot * new Vector3(0f, 0f, bladeLen * 0.48f), new Vector3(0.28f, 0.052f, bladeLen * 0.78f), new Vector3(0.18f, 0.038f, bladeLen * 0.78f), rot, AirAtlasRegions.Steel, AirAtlasRegions.Steel, AirAtlasRegions.Steel);
                // Đoạn đầu cánh vạch cảnh báo vàng.
                b.AddTaperedBox(rot * new Vector3(0f, 0f, bladeLen * 0.92f), new Vector3(0.24f, 0.045f, bladeLen * 0.13f), new Vector3(0.14f, 0.032f, bladeLen * 0.13f), rot, AirAtlasRegions.BladeTip, AirAtlasRegions.BladeTip, AirAtlasRegions.BladeTip);
            }
            Mesh mainRotorMesh = b.ToMesh("Heli_MainRotor");
            owned.Add(mainRotorMesh);

            // 5. Cánh quạt đuôi (2 lá đối xứng có độ dày và vạch vàng đầu cánh).
            b.Clear();
            b.AddCylinder(Vector3.zero, 0.075f, 0.065f, 0.14f, 10, Quaternion.Euler(0f, 0f, 90f), AirAtlasRegions.Steel, AirAtlasRegions.EdgeWear);
            for (int s = -1; s <= 1; s += 2)
            {
                b.AddTaperedBox(new Vector3(0f, s * 0.42f, 0f), new Vector3(0.045f, 0.72f, 0.13f), new Vector3(0.032f, 0.72f, 0.09f), Quaternion.identity, AirAtlasRegions.Steel, AirAtlasRegions.Steel, AirAtlasRegions.Steel);
                b.AddBox(new Vector3(0f, s * 0.88f, 0f), new Vector3(0.038f, 0.22f, 0.10f), Quaternion.identity, AirAtlasRegions.BladeTip);
            }
            Mesh tailRotorMesh = b.ToMesh("Heli_TailRotor");
            owned.Add(tailRotorMesh);

            // 6. Súng máy cửa hông (M134/M240).
            b.Clear();
            float gunBarrel = (float)MountSpec.Barrel;
            b.AddBeveledBox(new Vector3(0f, 0.01f, 0.08f), new Vector3(0.16f, 0.18f, 0.50f), 0.02f, Quaternion.identity, AirAtlasRegions.Steel, AirAtlasRegions.Steel);
            b.AddCylinder(new Vector3(0f, 0.01f, 0.42f), 0.056f, 0.052f, 0.36f, 10, Quaternion.Euler(90f, 0f, 0f), AirAtlasRegions.EdgeWear, AirAtlasRegions.Steel);
            b.AddCylinder(new Vector3(0f, 0.01f, gunBarrel * 0.5f + 0.04f), 0.036f, 0.032f, gunBarrel, 10, Quaternion.Euler(90f, 0f, 0f), AirAtlasRegions.Steel, AirAtlasRegions.Steel);
            b.AddBox(new Vector3(0f, -0.02f, -0.22f), new Vector3(0.12f, 0.14f, 0.04f), Quaternion.identity, AirAtlasRegions.Steel);
            Mesh doorGunMesh = b.ToMesh("Heli_DoorGun");
            owned.Add(doorGunMesh);

            // 7. Đĩa mờ cánh quạt quay nhanh (quad tròn mỏng dùng _RotorDiscTex).
            b.Clear();
            const int dSegs = 28;
            Vector3 c = Vector3.zero;
            for (int i = 0; i < dSegs; i++)
            {
                float a0 = (float)i / dSegs * Mathf.PI * 2f;
                float a1 = (float)(i + 1) / dSegs * Mathf.PI * 2f;
                // Hướng nhìn từ +Y xuống: p(a) đi từ +Z sang +X -> (c, p1, p0) ngược? Kiểm tra Cross(p0, p1): (+Z x +X) = +Y!
                Vector3 p0 = new Vector3(Mathf.Sin(a0) * bladeLen, 0f, Mathf.Cos(a0) * bladeLen);
                Vector3 p1 = new Vector3(Mathf.Sin(a1) * bladeLen, 0f, Mathf.Cos(a1) * bladeLen);
                // AddTriangle(c, p0, p1) -> Cross(+Z, +X) = +Y (hướng lên). Để nhìn rõ cả từ dưới lên thêm mặt dưới:
                b.AddTriangle(c, p0, p1, new AirAtlasRect(0.5f, 0.5f, 0.5f, 0.5f));
                b.AddTriangle(c, p1, p0, new AirAtlasRect(0.5f, 0.5f, 0.5f, 0.5f));
            }
            // Gán UV phẳng (0..1) cho đĩa mờ thay vì UV atlas.
            Mesh discMesh = b.ToMesh("Heli_RotorDiscMesh", recalculateTangents: false);
            Vector3[] dv = discMesh.vertices;
            var duv = new Vector2[dv.Length];
            for (int i = 0; i < dv.Length; i++)
            {
                duv[i] = new Vector2(dv[i].x / (bladeLen * 2f) + 0.5f, dv[i].z / (bladeLen * 2f) + 0.5f);
            }
            discMesh.SetUVs(0, duv);
            owned.Add(discMesh);

            return new HeliSet
            {
                Hull = hullMesh,
                Glass = glassMesh,
                Team = teamMesh,
                MainRotor = mainRotorMesh,
                TailRotor = tailRotorMesh,
                DoorGun = doorGunMesh,
                RotorDisc = discMesh,
            };
        }

        public static AaSet CreateAa(List<Object> owned)
        {
            var b = new AirMeshBuilder();

            // 1. Vòng bao cát hình gối 2 lớp quanh bệ thép bắt bu-lông.
            b.Clear();
            b.AddBeveledBox(new Vector3(0f, 0.06f, 0f), new Vector3(1.28f, 0.12f, 1.28f), 0.02f, Quaternion.identity, AirAtlasRegions.Steel, AirAtlasRegions.EdgeWear);
            for (int s = -1; s <= 1; s += 2)
            {
                for (int t = -1; t <= 1; t += 2)
                {
                    b.AddCylinder(new Vector3(s * 0.52f, 0.12f, t * 0.52f), 0.045f, 0.045f, 0.04f, 8, Quaternion.identity, AirAtlasRegions.EdgeWear, AirAtlasRegions.Steel);
                }
            }
            // Xếp bao cát 2 tầng so le quanh chu vi r = 1.28m.
            for (int row = 0; row < 2; row++)
            {
                const int n = 10;
                for (int k = 0; k < n; k++)
                {
                    float a = ((k + (row % 2) * 0.5f) / n) * Mathf.PI * 2f;
                    Vector3 pos = AirUtils.WebToUnityLocal(Mathf.Sin(a) * 1.22f, 0.18f + row * 0.32f, Mathf.Cos(a) * 1.22f);
                    Quaternion rot = Quaternion.Euler(0f, -a * Mathf.Rad2Deg, 0f);
                    bool dark = (k + row) % 3 == 0;
                    b.AddPillowBag(pos, new Vector3(0.76f, 0.36f, 0.42f), rot, dark ? AirAtlasRegions.SandbagDark : AirAtlasRegions.SandbagLight);
                }
            }
            Mesh baseMesh = b.ToMesh("Aa_Base");
            owned.Add(baseMesh);

            // 2. Trụ xoay pháo phòng không có gân gia cường & chạc xoay.
            b.Clear();
            b.AddCylinder(new Vector3(0f, 0.58f, 0f), 0.20f, 0.15f, 1.16f, 12, Quaternion.identity, AirAtlasRegions.Steel, AirAtlasRegions.Steel);
            for (int f = 0; f < 4; f++)
            {
                Quaternion fq = Quaternion.Euler(0f, f * 90f, 0f);
                b.AddTaperedBox(fq * new Vector3(0f, 0.24f, 0.22f), new Vector3(0.05f, 0.44f, 0.22f), new Vector3(0.05f, 0.44f, 0.06f), fq, AirAtlasRegions.EdgeWear, AirAtlasRegions.Steel, AirAtlasRegions.Steel);
            }
            b.AddBeveledBox(new Vector3(0f, 1.20f, 0f), new Vector3(0.62f, 0.22f, 0.42f), 0.03f, Quaternion.identity, AirAtlasRegions.EdgeWear, AirAtlasRegions.Steel);
            b.AddBox(new Vector3(0f, 0.44f, -0.45f), new Vector3(0.46f, 0.06f, 0.44f), Quaternion.identity, AirAtlasRegions.Steel);
            Mesh turretMesh = b.ToMesh("Aa_Turret");
            owned.Add(turretMesh);

            // 3. Dải màu đội trước mặt tháp AA.
            b.Clear();
            b.AddBox(new Vector3(0f, 1.22f, 0.22f), new Vector3(0.44f, 0.12f, 0.03f), Quaternion.identity, AirAtlasRegions.Armor);
            Mesh teamMesh = b.ToMesh("Aa_Team", recalculateTangents: false);
            owned.Add(teamMesh);

            // 4. Cụm ống phóng IGLA đôi + vòng kẹp + hộp kính ngắm.
            b.Clear();
            b.AddBeveledBox(new Vector3(0f, 0f, 0.05f), new Vector3(0.64f, 0.16f, 0.56f), 0.02f, Quaternion.identity, AirAtlasRegions.EdgeWear, AirAtlasRegions.Steel);
            for (int side = -1; side <= 1; side += 2)
            {
                float tx = side * 0.23f;
                b.AddCylinder(new Vector3(tx, 0.09f, 0.26f), 0.082f, 0.082f, 1.56f, 12, Quaternion.Euler(90f, 0f, 0f), AirAtlasRegions.Armor, AirAtlasRegions.Steel);
                b.AddCylinder(new Vector3(tx, 0.09f, 1.07f), 0.088f, 0.098f, 0.12f, 12, Quaternion.Euler(90f, 0f, 0f), AirAtlasRegions.Steel, AirAtlasRegions.Rubber);
                b.AddCylinder(new Vector3(tx, 0.09f, -0.54f), 0.092f, 0.080f, 0.10f, 12, Quaternion.Euler(90f, 0f, 0f), AirAtlasRegions.Steel, AirAtlasRegions.Rubber);
                // Vòng kẹp ống phóng.
                b.AddCylinder(new Vector3(tx, 0.09f, 0.45f), 0.092f, 0.092f, 0.06f, 12, Quaternion.Euler(90f, 0f, 0f), AirAtlasRegions.EdgeWear, AirAtlasRegions.EdgeWear);
            }
            b.AddBeveledBox(new Vector3(0f, 0.24f, 0.12f), new Vector3(0.20f, 0.16f, 0.34f), 0.02f, Quaternion.identity, AirAtlasRegions.Steel, AirAtlasRegions.EdgeWear);
            Mesh launcherMesh = b.ToMesh("Aa_Launcher");
            owned.Add(launcherMesh);

            // 5. Kính ngắm quang học.
            b.Clear();
            b.AddBox(new Vector3(0f, 0.24f, 0.30f), new Vector3(0.14f, 0.10f, 0.03f), Quaternion.identity, AirAtlasRegions.Armor);
            Mesh opticMesh = b.ToMesh("Aa_OpticGlass", recalculateTangents: false);
            owned.Add(opticMesh);

            return new AaSet
            {
                Base = baseMesh,
                Turret = turretMesh,
                Team = teamMesh,
                Launcher = launcherMesh,
                OpticGlass = opticMesh,
            };
        }

        private static void ReverseRings(Vector3[][] sections)
        {
            for (int i = 0; i < sections.Length; i++) System.Array.Reverse(sections[i]);
        }
    }
}
