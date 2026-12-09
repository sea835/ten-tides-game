using NUnit.Framework;
using TenTides.AirView;
using TenTides.Core.Air;
using TenTides.Core.Vehicles;
using TenTides.NavalView;
using TenTides.VehiclesView;
using UnityEngine;

namespace TenTides.Tests.EditMode.Vehicles
{
    /// <summary>
    /// Logic thuần của phần hình ảnh xe (B-VEH-1..5): lò xo-giảm chấn, chúi/nghiêng, xích chạy, sổ vết xích,
    /// cấp hư hại, bụi theo bề mặt, phát hiện va chạm.
    /// </summary>
    public class VehicleVisualLogicTests
    {
        // ---------- B-VEH-1: treo ----------

        [Test]
        public void SpringDamper_ReturnsToEquilibriumWithinOneSecond_ForJeepAndTankWheels()
        {
            foreach (VehicleSuspensionTuning t in new[] { VehicleSuspensionTuning.Jeep, VehicleSuspensionTuning.Tank })
            {
                var s = new SpringDamper { Pos = t.TravelUp, Vel = 0f };
                for (int i = 0; i < 60; i++) s.Step(0f, t.WheelStiffness, t.WheelDamping, 1f / 60f);
                Assert.That(Mathf.Abs(s.Pos), Is.LessThan(0.005f), "Bánh phải về cân bằng sau 1 s");
                Assert.That(Mathf.Abs(s.Vel), Is.LessThan(0.05f));
            }
        }

        [Test]
        public void SpringDamper_IsStable_WithLargeAndTinyTimeSteps()
        {
            var t = VehicleSuspensionTuning.Jeep;
            var big = new SpringDamper { Pos = 0.2f };
            big.Step(0f, t.WheelStiffness, t.WheelDamping, 0.05f);
            Assert.That(float.IsNaN(big.Pos) || Mathf.Abs(big.Pos) > 0.3f, Is.False, "dt lớn không được làm lò xo nổ");

            var tiny = new SpringDamper { Pos = 0.2f };
            tiny.Step(0f, t.WheelStiffness, t.WheelDamping, 0f);
            Assert.AreEqual(0.2f, tiny.Pos, 1e-6f, "dt = 0 không đổi trạng thái");
        }

        [TestCase("jeep", 16f, 9f)]
        [TestCase("tank", 8f, 5f)]
        public void BodyMotion_SettlesBelowOneSecond_AfterStopping(string kind, float brake, float latAccel)
        {
            VehicleSuspensionTuning t = VehicleSuspensionTuning.For(kind);
            var body = new VehicleBodyMotion();

            // 1,5 s phanh gấp và cua gắt: thân chúi và nghiêng tới mức tối đa.
            for (int i = 0; i < 90; i++) body.Step(-brake, latAccel, 0.05f, t, 1f / 60f);
            Assert.Greater(body.Pitch.Pos, 0.02f, "Phanh phải làm thân chúi về trước");
            Assert.Greater(body.Roll.Pos, 0.01f, "Cua phải làm thân nghiêng ra ngoài");

            // Dừng hẳn: gia tốc về 0, bánh không còn nâng.
            for (int i = 0; i < 60; i++) body.Step(0f, 0f, 0f, t, 1f / 60f);
            Assert.That(Mathf.Abs(body.Pitch.Pos), Is.LessThan(0.005f), "Chúi phải về cân bằng sau 1 s");
            Assert.That(Mathf.Abs(body.Roll.Pos), Is.LessThan(0.005f), "Nghiêng phải về cân bằng sau 1 s");
            Assert.That(Mathf.Abs(body.Heave.Pos), Is.LessThan(0.01f), "Nảy phải về cân bằng sau 1 s");
        }

        [Test]
        public void BodyMotion_IsSettled_AfterKickDecays()
        {
            var body = new VehicleBodyMotion();
            body.KickPitch(0.8f);
            body.KickHeave(0.5f);
            Assert.IsFalse(body.IsSettled());
            for (int i = 0; i < 120; i++) body.Step(0f, 0f, 0f, VehicleSuspensionTuning.Tank, 1f / 60f);
            Assert.IsTrue(body.IsSettled(0.002f, 0.02f));
        }

        [Test]
        public void PitchAndRollTargets_FollowAccelerationDirection_AndClamp()
        {
            VehicleSuspensionTuning t = VehicleSuspensionTuning.Jeep;
            Assert.Less(VehicleSuspensionMath.PitchTarget(7f, t), 0f, "Tăng tốc: ngửa mũi (Euler X âm)");
            Assert.Greater(VehicleSuspensionMath.PitchTarget(-16f, t), 0f, "Phanh: chúi mũi (Euler X dương)");
            Assert.AreEqual(t.MaxPitch, VehicleSuspensionMath.PitchTarget(-1000f, t), 1e-6f);
            Assert.Greater(VehicleSuspensionMath.RollTarget(10f, t), 0f, "Cua phải: nghiêng trái");
            Assert.Less(VehicleSuspensionMath.RollTarget(-10f, t), 0f, "Cua trái: nghiêng phải");
            Assert.AreEqual(-t.MaxRoll, VehicleSuspensionMath.RollTarget(-1000f, t), 1e-6f);
            Assert.AreEqual(0f, VehicleSuspensionMath.PitchTarget(0f, t), 1e-6f);
        }

        [Test]
        public void Accelerations_ComeFromSpeedAndYawRate()
        {
            Assert.AreEqual(10f, VehicleSuspensionMath.LongitudinalAccel(0f, 1f, 0.1f), 1e-4f);
            Assert.AreEqual(0f, VehicleSuspensionMath.LongitudinalAccel(5f, 9f, 0f), "dt = 0 không chia 0");
            Assert.AreEqual(12f, VehicleSuspensionMath.LateralAccel(20f, 0.6f), 1e-4f);
            Assert.AreEqual(-12f, VehicleSuspensionMath.LateralAccel(20f, -0.6f), 1e-4f);
        }

        [Test]
        public void WheelTargetOffset_PushesUpOnBumps_DroopsOnDips_AndClampsToTravel()
        {
            VehicleSuspensionTuning t = VehicleSuspensionTuning.Jeep;
            const float hub = 0.45f, r = 0.45f; // tiếp xúc nghỉ ở y = 0
            Assert.AreEqual(0f, VehicleSuspensionMath.WheelTargetOffset(0f, hub, r, t), 1e-6f);
            Assert.AreEqual(0.08f, VehicleSuspensionMath.WheelTargetOffset(0.08f, hub, r, t), 1e-6f);
            Assert.AreEqual(t.TravelUp, VehicleSuspensionMath.WheelTargetOffset(2f, hub, r, t), 1e-6f);
            Assert.AreEqual(-0.1f, VehicleSuspensionMath.WheelTargetOffset(-0.1f, hub, r, t), 1e-6f);
            Assert.AreEqual(-t.TravelDown, VehicleSuspensionMath.WheelTargetOffset(-2f, hub, r, t), 1e-6f);
        }

        [Test]
        public void Tuning_OnlyJeepAndTankHaveSuspension()
        {
            Assert.IsNotNull(VehicleSuspensionTuning.For("jeep"));
            Assert.IsNotNull(VehicleSuspensionTuning.For("tank"));
            Assert.IsNull(VehicleSuspensionTuning.For("boat"));
            Assert.IsNull(VehicleSuspensionTuning.For("mortar"));
        }

        // ---------- B-VEH-2: xích ----------

        [Test]
        public void TrackSideSpeeds_StraightEqual_TurnInPlaceOpposite_RightTurnLeftFaster()
        {
            TrackKinematics.SideSpeeds(5f, 0f, TrackKinematics.TankHalfGauge, out float l0, out float r0);
            Assert.AreEqual(l0, r0, 1e-6f);
            Assert.AreEqual(5f, l0, 1e-6f);

            // Quay phải tại chỗ: xích trái chạy tiến, xích phải chạy lùi.
            TrackKinematics.SideSpeeds(0f, 0.9f, TrackKinematics.TankHalfGauge, out float l1, out float r1);
            Assert.Greater(l1, 0f);
            Assert.Less(r1, 0f);
            Assert.AreEqual(l1, -r1, 1e-6f);

            // Quay trái tại chỗ ngược lại.
            TrackKinematics.SideSpeeds(0f, -0.9f, TrackKinematics.TankHalfGauge, out float l2, out float r2);
            Assert.Less(l2, 0f);
            Assert.Greater(r2, 0f);

            // Vừa tiến vừa cua phải: xích trái nhanh hơn xích phải.
            TrackKinematics.SideSpeeds(6f, 0.4f, TrackKinematics.TankHalfGauge, out float l3, out float r3);
            Assert.Greater(l3, r3);
        }

        [Test]
        public void TrackAdvance_WrapsIntoUnitRange_AndFollowsSpeedSign()
        {
            float off = 0f;
            for (int i = 0; i < 600; i++)
            {
                off = TrackKinematics.Advance(off, 8f, 1f / 60f, 0.68f);
                Assert.That(off, Is.InRange(0f, 1f));
            }
            Assert.AreEqual(0.1f, TrackKinematics.Advance(0f, 0.68f, 0.1f, 0.68f), 1e-5f);
            Assert.AreEqual(0.9f, TrackKinematics.Advance(0f, -0.68f, 0.1f, 0.68f), 1e-5f, "Chạy lùi cuộn ngược");
            Assert.AreEqual(0.25f, TrackKinematics.Advance(0.25f, 5f, 1f, 0f), "tileLength = 0 giữ nguyên");
            Assert.AreEqual(0f, TrackKinematics.WheelAngleDelta(3f, 0.1f, 0f));
            Assert.AreEqual(1f, TrackKinematics.WheelAngleDelta(3.7f, 0.1f, 0.37f), 1e-5f);
        }

        [Test]
        public void TrackMarkLedger_CapsAt256_FadesOver30Seconds_AndExpires()
        {
            var ledger = new TrackMarkLedger();
            for (int i = 0; i < 400; i++)
            {
                ledger.Add(new Vector3(i, 0, 0), new Vector3(i + 1, 0, 0), 0.3f, 0f);
            }
            Assert.AreEqual(256, TrackMarkLedger.MaxMarks);
            Assert.AreEqual(256, ledger.ActiveCount(0f), "Tối đa 256 đoạn dù ghi 400");
            Assert.AreEqual(1f, ledger.Alpha(0, 0f), 1e-6f);
            Assert.AreEqual(0.5f, ledger.Alpha(0, 15f), 1e-5f);
            Assert.AreEqual(0f, ledger.Alpha(0, 30f), 1e-6f);
            Assert.AreEqual(0, ledger.ActiveCount(31f), "Sau 30 s không còn đoạn nào");

            // Ghi đè đoạn cũ nhất: ô 0 chứa đoạn thứ 257 (i = 256).
            Assert.AreEqual(256f, ledger[0].A.x, 1e-6f);
            ledger.Clear();
            Assert.AreEqual(0, ledger.ActiveCount(0f));
        }

        [Test]
        public void TrackMarkTrail_EmitsAfterMinStep_AndIgnoresTeleports()
        {
            var trail = new TrackMarkTrail();
            Assert.IsFalse(trail.TryStep(new Vector3(0, 0, 0), 1f, 5f, out _), "Lần đầu chỉ đặt gốc");
            Assert.IsFalse(trail.TryStep(new Vector3(0.4f, 0, 0), 1f, 5f, out _), "Chưa đủ bước");
            Assert.IsTrue(trail.TryStep(new Vector3(1.2f, 0, 0), 1f, 5f, out Vector3 from));
            Assert.AreEqual(0f, from.x, 1e-6f);
            Assert.IsFalse(trail.TryStep(new Vector3(50f, 0, 0), 1f, 5f, out _), "Dịch chuyển xa: không vẽ vệt dài");
            Assert.IsTrue(trail.TryStep(new Vector3(51.5f, 0, 0), 1f, 5f, out from));
            Assert.AreEqual(50f, from.x, 1e-6f);
        }

        // ---------- B-VEH-3: hư hại ----------

        [Test]
        public void DamageTier_GroundVehicles_SmokeBelow60_FireBelow30()
        {
            Assert.AreEqual(VehicleDamageTier.None, VehicleDamageLogic.TierOf("tank", 1000, 1000));
            Assert.AreEqual(VehicleDamageTier.None, VehicleDamageLogic.TierOf("tank", 610, 1000));
            Assert.AreEqual(VehicleDamageTier.Smoking, VehicleDamageLogic.TierOf("tank", 590, 1000));
            Assert.AreEqual(VehicleDamageTier.Smoking, VehicleDamageLogic.TierOf("tank", 300, 1000), "Đúng 30% vẫn là khói");
            Assert.AreEqual(VehicleDamageTier.Burning, VehicleDamageLogic.TierOf("tank", 290, 1000));
            Assert.AreEqual(VehicleDamageTier.Wreck, VehicleDamageLogic.TierOf("tank", 0, 1000));
            Assert.AreEqual(VehicleDamageTier.Burning, VehicleDamageLogic.TierOf("jeep", 100, JeepSpec.Hp));
            Assert.AreEqual(VehicleDamageTier.None, VehicleDamageLogic.TierOf("jeep", JeepSpec.Hp, 0), "maxHp ≤ 0 coi như đầy");
        }

        [Test]
        public void DamageTier_Helicopter_SmokeBelow40_FireBelow20()
        {
            Assert.AreEqual(VehicleDamageTier.None, VehicleDamageLogic.TierOf("heli", 410, 1000));
            Assert.AreEqual(VehicleDamageTier.Smoking, VehicleDamageLogic.TierOf("heli", 390, 1000));
            Assert.AreEqual(VehicleDamageTier.Burning, VehicleDamageLogic.TierOf("heli", 190, 1000));
            Assert.AreEqual(VehicleDamageTier.Wreck, VehicleDamageLogic.TierOf("heli", 0, 1000));
        }

        [TestCase(1000.0, 0)]
        [TestCase(410.0, 0)]
        [TestCase(390.0, 1)]
        [TestCase(190.0, 2)]
        [TestCase(0.0, 3)]
        public void AirFxPool_DamageTier_MatchesSharedLogic(double hp, int expectedTier)
        {
            Assert.AreEqual(expectedTier, AirFxPool.DamageTierOf(hp, HeliSpec.Hp));
            Assert.AreEqual((int)VehicleDamageLogic.TierOf("heli", hp, HeliSpec.Hp), expectedTier, "AirFxPool phải cùng ngưỡng VehicleDamageLogic");
        }

        [TestCase(520.0, 520.0, 0)]
        [TestCase(330.0, 520.0, 0)]
        [TestCase(300.0, 520.0, 1)]
        [TestCase(150.0, 520.0, 2)]
        public void NavalFxPool_HullDamageTier_MatchesGroundThresholds(double hp, double maxHp, int expectedTier)
        {
            Assert.AreEqual(expectedTier, NavalFxPool.HullDamageTier(hp, maxHp, sunk: false));
            Assert.AreEqual((int)VehicleDamageLogic.TierOf("boat", hp, maxHp), expectedTier);
            Assert.AreEqual(3, NavalFxPool.HullDamageTier(hp, maxHp, sunk: true), "Đã chìm");
        }

        [Test]
        public void DamageEmission_NoneIsZero_BurningHasBlackSmokeAndFire_MoreAsHpDrops()
        {
            Assert.AreEqual(0f, VehicleDamageLogic.EmissionFor("tank", VehicleDamageTier.None, 1f, 1f).WhiteSmokePerSec);

            DamageEmission smoke = VehicleDamageLogic.EmissionFor("tank", VehicleDamageTier.Smoking, 0.5f, 1f);
            Assert.Greater(smoke.WhiteSmokePerSec, 0f);
            Assert.AreEqual(0f, smoke.BlackSmokePerSec);
            Assert.AreEqual(0f, smoke.FirePerSec);

            DamageEmission fireA = VehicleDamageLogic.EmissionFor("tank", VehicleDamageTier.Burning, 0.25f, 1f);
            DamageEmission fireB = VehicleDamageLogic.EmissionFor("tank", VehicleDamageTier.Burning, 0.05f, 1f);
            Assert.AreEqual(0f, fireA.WhiteSmokePerSec, "Khói đen thay khói trắng");
            Assert.Greater(fireA.BlackSmokePerSec, 0f);
            Assert.Greater(fireA.FirePerSec, 0f);
            Assert.Greater(fireB.FirePerSec, fireA.FirePerSec, "HP càng thấp lửa càng nhiều");

            DamageEmission low = VehicleDamageLogic.EmissionFor("tank", VehicleDamageTier.Smoking, 0.55f, 1f);
            DamageEmission high = VehicleDamageLogic.EmissionFor("tank", VehicleDamageTier.Smoking, 0.32f, 1f);
            Assert.Greater(high.WhiteSmokePerSec, low.WhiteSmokePerSec);
        }

        [Test]
        public void TakeCount_AccumulatesFractionsAcrossFrames()
        {
            float acc = 0f;
            int total = 0;
            for (int i = 0; i < 60; i++) total += VehicleDamageLogic.TakeCount(ref acc, 7.5f, 1f / 60f);
            Assert.That(total, Is.InRange(7, 8), "7,5 hạt/s trong 1 s");
            acc = 0.9f;
            Assert.AreEqual(0, VehicleDamageLogic.TakeCount(ref acc, 0f, 1f));
            Assert.AreEqual(0f, acc, "Tốc độ 0 xoá phần dư");
        }

        // ---------- B-VEH-4: bụi theo bề mặt ----------

        [TestCase("terrain_sand", VehicleSurface.Sand)]
        [TestCase("terrain_snow", VehicleSurface.Snow)]
        [TestCase("terrain_grass", VehicleSurface.Grass)]
        [TestCase("terrain_meadow", VehicleSurface.Grass)]
        [TestCase("terrain_mud", VehicleSurface.Mud)]
        [TestCase("terrain_rock", VehicleSurface.Rock)]
        [TestCase("terrain_gravel", VehicleSurface.Rock)]
        [TestCase("terrain_path", VehicleSurface.Dirt)]
        [TestCase("terrain_forest_floor", VehicleSurface.Dirt)]
        [TestCase("khong_biet", VehicleSurface.Dirt)]
        public void SurfaceOfLayer_MapsTerrainLayerIdsToDustSurfaces(string layer, VehicleSurface expected)
        {
            Assert.AreEqual(expected, VehicleSurfaceLogic.SurfaceOfLayer(layer));
        }

        [Test]
        public void Classify_PicksSurfaceByBiomeChannel_AndWaterByHeight()
        {
            // Kênh 0 của mọi cảnh quan là lớp cát/tuyết (TerrainBiomeSets.For).
            Assert.AreEqual(VehicleSurface.Sand, VehicleSurfaceLogic.Classify("desert", 0, 2.0));
            Assert.AreEqual(VehicleSurface.Snow, VehicleSurfaceLogic.Classify("snow", 0, 2.0));
            Assert.AreEqual(VehicleSurface.Sand, VehicleSurfaceLogic.Classify("temperate", 0, 2.0));
            Assert.AreEqual(VehicleSurface.Grass, VehicleSurfaceLogic.Classify("temperate", 1, 2.0));
            Assert.AreEqual(VehicleSurface.Rock, VehicleSurfaceLogic.Classify("temperate", 2, 2.0));
            Assert.AreEqual(VehicleSurface.Mud, VehicleSurfaceLogic.Classify("mud", 3, 2.0));
            Assert.AreEqual(VehicleSurface.Water, VehicleSurfaceLogic.Classify("temperate", 1, -0.4), "Đất dưới mực nước là nước");
            Assert.AreEqual(VehicleSurface.Water, VehicleSurfaceLogic.Classify("desert", 0, 0.0));
        }

        [Test]
        public void DominantChannel_PicksLargestWeight_TieGoesToLowerIndex()
        {
            Assert.AreEqual(2, VehicleSurfaceLogic.DominantChannel(new[] { 0.1f, 0.2f, 0.6f, 0.1f }));
            Assert.AreEqual(0, VehicleSurfaceLogic.DominantChannel(new[] { 0.5f, 0.5f, 0f, 0f }));
        }

        [Test]
        public void DustPerSec_ZeroWhenSlow_GrowsWithSpeed_SaturatesAtFull()
        {
            Assert.AreEqual(0f, VehicleSurfaceLogic.DustPerSec(VehicleSurface.Sand, 0.5f, 18f, 15f));
            float mid = VehicleSurfaceLogic.DustPerSec(VehicleSurface.Sand, 9f, 18f, 15f);
            float full = VehicleSurfaceLogic.DustPerSec(VehicleSurface.Sand, 18f, 18f, 15f);
            float over = VehicleSurfaceLogic.DustPerSec(VehicleSurface.Sand, 40f, 18f, 15f);
            Assert.Greater(mid, 0f);
            Assert.Greater(full, mid);
            Assert.AreEqual(full, over, 1e-5f);
            Assert.AreEqual(15f, full, 1e-4f, "Cát có hệ số 1");
            Assert.Less(VehicleSurfaceLogic.DustPerSec(VehicleSurface.Grass, 18f, 18f, 15f), full, "Cỏ ít bụi hơn cát");
            Assert.Less(VehicleSurfaceLogic.DustPerSec(VehicleSurface.Mud, 18f, 18f, 15f), full, "Bùn ít bụi hơn cát");
        }

        [Test]
        public void DustProfile_SnowIsWhite_SandIsTan_WaterIsBluishWhite()
        {
            Color snow = VehicleSurfaceLogic.ProfileOf(VehicleSurface.Snow).Color;
            Color sand = VehicleSurfaceLogic.ProfileOf(VehicleSurface.Sand).Color;
            Color water = VehicleSurfaceLogic.ProfileOf(VehicleSurface.Water).Color;
            Assert.Greater(snow.r, 0.85f);
            Assert.Greater(sand.r, sand.b + 0.15f, "Cát ngả vàng");
            Assert.Greater(water.b, water.r, "Nước hơi xanh");
            Assert.Greater(water.b, 0.9f);
        }

        [Test]
        public void LeavesTracks_OnlyOnSoftGround()
        {
            Assert.IsTrue(VehicleSurfaceLogic.LeavesTracks(VehicleSurface.Sand));
            Assert.IsTrue(VehicleSurfaceLogic.LeavesTracks(VehicleSurface.Snow));
            Assert.IsTrue(VehicleSurfaceLogic.LeavesTracks(VehicleSurface.Mud));
            Assert.IsFalse(VehicleSurfaceLogic.LeavesTracks(VehicleSurface.Rock));
            Assert.IsFalse(VehicleSurfaceLogic.LeavesTracks(VehicleSurface.Water));
        }

        [Test]
        public void SurfaceMap_ReadsDominantSplatLayer_AndFallsBackWithoutSplatmap()
        {
            // 4 lớp (cát, cỏ, đá, đất) theo cảnh quan temperate; nửa trái cát, nửa phải đồng cỏ.
            var td = new TerrainData { heightmapResolution = 33, size = new Vector3(100f, 10f, 100f), alphamapResolution = 32 };
            try
            {
                td.terrainLayers = new[] { new TerrainLayer(), new TerrainLayer(), new TerrainLayer(), new TerrainLayer() };
                Assert.AreEqual(4, td.alphamapLayers);
                int res = td.alphamapResolution;
                var a = new float[res, res, 4];
                for (int j = 0; j < res; j++)
                {
                    for (int i = 0; i < res; i++)
                    {
                        a[j, i, i < res / 2 ? 0 : 1] = 1f;
                    }
                }
                td.SetAlphamaps(0, 0, a);

                VehicleSurfaceMap map = VehicleSurfaceMap.Build(td, new Vector3(-50f, 0f, -50f), "temperate");
                Assert.AreEqual(4, map.LayerCount);
                Assert.AreEqual(VehicleSurface.Sand, map.GroundAt(-30f, 0f));
                Assert.AreEqual(VehicleSurface.Grass, map.GroundAt(30f, 0f));
                Assert.AreEqual(VehicleSurface.Water, map.SurfaceAt(30f, 0f, -0.3), "Dưới mực nước là nước dù lớp vân là cỏ");
                Assert.AreEqual(VehicleSurface.Grass, map.SurfaceAt(30f, 0f, 3.0));

                // Lớp không khớp bộ vân của cảnh quan: dùng bề mặt đất mặc định.
                td.terrainLayers = new[] { new TerrainLayer() };
                VehicleSurfaceMap fallback = VehicleSurfaceMap.Build(td, Vector3.zero, "temperate");
                Assert.AreEqual(0, fallback.Resolution);
                Assert.AreEqual(VehicleSurface.Dirt, fallback.GroundAt(10f, 10f));
            }
            finally
            {
                Object.DestroyImmediate(td);
            }
        }

        // ---------- B-VEH-5: va chạm ----------

        [Test]
        public void ImpactDetector_BlockedEdgeAtSpeed_ReportsOnce_ThenCooldown()
        {
            var d = new VehicleImpactDetector();
            Assert.AreEqual(0f, d.Step(false, 10f, 10f, 1f / 60f));
            Assert.AreEqual(10f, d.Step(true, 10f, 8f, 1f / 60f), 1e-4f, "Cạnh lên của Blocked khi đang chạy 10 m/s");
            Assert.AreEqual(0f, d.Step(true, 8f, 6.4f, 1f / 60f), "Trượt dọc tường: không báo lại mỗi khung");
            Assert.AreEqual(0f, d.Step(false, 6f, 6f, 1f / 60f));
        }

        [Test]
        public void ImpactDetector_IgnoresSlowBumps_AndNormalBraking()
        {
            var d = new VehicleImpactDetector();
            Assert.AreEqual(0f, d.Step(true, 1.5f, 0f, 1f / 60f), "Chạm chậm dưới 2,5 m/s không tính");

            // Phanh gấp bình thường của jeep: 16 m/s² trong 1,2 s từ 21 m/s.
            d.Reset();
            float v = 21f;
            for (int i = 0; i < 72; i++)
            {
                float before = v;
                v = Mathf.Max(0f, v - 16f / 60f);
                Assert.AreEqual(0f, d.Step(false, before, v, 1f / 60f), $"Phanh thường không phải va chạm (khung {i})");
            }
        }

        [Test]
        public void ImpactDetector_SuddenSpeedDrop_IsReported_WithDropAsImpactSpeed()
        {
            var d = new VehicleImpactDetector();
            for (int i = 0; i < 20; i++) d.Step(false, 12f, 12f, 1f / 60f);
            float hit = d.Step(false, 12f, 2f, 1f / 60f);
            Assert.AreEqual(10f, hit, 1e-4f);
        }

        [Test]
        public void ImpactLogic_ScalesWithSpeed_AndAttenuatesWithDistance()
        {
            Assert.Less(VehicleImpactLogic.SparkCount(3f), VehicleImpactLogic.SparkCount(10f));
            Assert.Less(VehicleImpactLogic.SparkCount(10f), VehicleImpactLogic.SparkCount(20f));
            Assert.AreEqual(28, VehicleImpactLogic.SparkCount(99f));
            Assert.Less(VehicleImpactLogic.DebrisCount(3f), VehicleImpactLogic.DebrisCount(14f));
            Assert.AreEqual(0.6f, VehicleImpactLogic.PitchKick(10f), 1e-5f);
            Assert.AreEqual(0.9f, VehicleImpactLogic.PitchKick(100f), 1e-5f);
            Assert.AreEqual(10f, VehicleImpactLogic.RemoteShakeSpeed(10f, 2f));
            Assert.AreEqual(0f, VehicleImpactLogic.RemoteShakeSpeed(10f, 50f));
            Assert.That(VehicleImpactLogic.RemoteShakeSpeed(10f, 15f), Is.InRange(0.5f, 9.5f));
        }
    }
}
