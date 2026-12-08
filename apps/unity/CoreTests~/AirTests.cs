// Kiểm Core/Air: kịch bản có tính tay (trực thăng lơ lửng, không quá tốc độ, rơi xuống đất, đâm tường, khoá IGLA cần thời
// gian và đường ngắm, pháo sáng phá khoá / mồi tên lửa, máu, nạp đạn ở sân đỗ, cảnh báo, rocket, TOW, UAV). Mỗi kiểm tra ghi
// dòng TS đối chiếu. Vector JSON (Vectors/air.json, sinh bởi scripts/unity/vectors/air.ts) kiểm trong AirVectorTests.cs.
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using TenTides.Core.Combat;
using TenTides.Core.MapGen;
using TenTides.Core.Vehicles;

namespace TenTides.Core.Air.Tests
{
    public class AirTests
    {
        private const double Tol = 1e-9;
        private const double Dt = 1.0 / 30.0;

        private static VehicleMap FlatMap(IReadOnlyList<BattleBox> boxes = null) =>
            new VehicleMap(new WarTerrain((x, z) => 0), Boxes.BuildIndex(boxes ?? new List<BattleBox>()), 240);

        private static AirVehicle Heli(string id, double x, double y, double z, string team = "red", string driver = "")
        {
            return new AirVehicle(id) { X = x, Y = y, Z = z, Team = team, Driver = driver };
        }

        private static AirPlayer Shooter(string id, double x, double y, double z) =>
            new AirPlayer(id) { X = x, Y = y, Z = z, Team = "blue", ActiveItem = "igla" };

        private static AirPlayer Pilot(string id, string vid, double x, double y, double z) =>
            new AirPlayer(id) { X = x, Y = y, Z = z, Team = "red", Vehicle = vid };

        private static BattleBox Wall() => new BattleBox
        {
            X = 12, Y = 2, Z = 0, W = 4, H = 4, D = 1, Rot = 0, Pitch = 0, Mat = BoxMat.Concrete, Solid = true, Part = BoxPart.Wall,
        };

        /// <summary>Sim có trực thăng h1 (đội đỏ, phi công "pilot" đang lái) và người bắn s1 (đội xanh, cầm IGLA).</summary>
        private static AirSim Scene(double hx, double hy, double hz, bool withPilot = true, IReadOnlyList<BattleBox> boxes = null)
        {
            var sim = new AirSim(FlatMap(boxes));
            var h = Heli("h1", hx, hy, hz, "red", withPilot ? "pilot" : "");
            h.Rockets = HeliSpec.Rockets;
            h.Flares = HeliSpec.Flares;
            sim.Vehicles.Add(h);
            if (withPilot) sim.Players.Add(Pilot("pilot", "h1", hx, hy, hz));
            sim.Players.Add(Shooter("s1", 0, 1.8, 0));
            return sim;
        }

        private static IEnumerable<AirEvent> Ev(AirSim sim, string kind) => sim.Events.Where(e => e.Kind == kind);

        // ================================================================== trực thăng: bay

        [Test]
        public void HeliHoversStillWithNeutralInput()
        {
            // TS heliStep 202-290: không cần lái, không có vận tốc thì giữ nguyên độ cao, không nghiêng.
            var map = FlatMap();
            var pose = new HeliPose(0, 20, 0, 0.3, 0, 0);
            var m = new HeliMotion(0, 0, 0);
            for (int i = 0; i < 300; i++)
            {
                var r = HeliFlight.Step(map, pose, m, new HeliInput(0, 0, 0, 0), Dt);
                pose = r.Pose;
                m = r.Motion;
                Assert.IsFalse(r.Grounded);
                Assert.AreEqual(0, r.Impact, Tol);
            }
            Assert.AreEqual(20, pose.Y, Tol);
            Assert.AreEqual(0, pose.X, Tol);
            Assert.AreEqual(0, pose.Z, Tol);
            Assert.AreEqual(0, m.Vx, Tol);
            Assert.AreEqual(0, m.Vy, Tol);
            Assert.AreEqual(0, m.Vz, Tol);
            Assert.AreEqual(0, pose.Tilt, Tol);
            Assert.AreEqual(0, pose.Roll, Tol);
        }

        [Test]
        public void HeliNeverExceedsMaxSpeed()
        {
            // TS heliStep 233-237: vận tốc ngang kẹp ở maxSpeed (46 m/s). Chúc hết cỡ, bay 3 s từ mép bản đồ.
            var map = FlatMap();
            var pose = new HeliPose(-220, 20, 0, 0, 0, 0);
            var m = new HeliMotion(0, 0, 0);
            double top = 0;
            for (int i = 0; i < 90; i++)
            {
                var r = HeliFlight.Step(map, pose, m, new HeliInput(1, 0, 0, 0), Dt);
                pose = r.Pose;
                m = r.Motion;
                double sp = JsMath.Hypot(m.Vx, m.Vz);
                top = Math.Max(top, sp);
                Assert.LessOrEqual(sp, HeliSpec.MaxSpeed + 1e-9);
            }
            Assert.Greater(top, 20, "sau 3 s phải tăng tốc đáng kể");
            Assert.Greater(pose.Z, 0, "rotY 0: mũi hướng +z, bay tới trước");
        }

        [Test]
        public void HeliCeilingCapsAltitude()
        {
            // TS heliStep 254-257: không vượt trần 150 m, vận tốc đứng lên thì bằng 0.
            var map = FlatMap();
            var pose = new HeliPose(0, 148, 0, 0, 0, 0);
            var m = new HeliMotion(0, 0, 0);
            for (int i = 0; i < 120; i++)
            {
                var r = HeliFlight.Step(map, pose, m, new HeliInput(0, 0, 0, 1), Dt);
                pose = r.Pose;
                m = r.Motion;
                Assert.LessOrEqual(pose.Y, HeliSpec.Ceiling + Tol);
            }
            Assert.AreEqual(HeliSpec.Ceiling, pose.Y, Tol);
        }

        [Test]
        public void HeliStopsAtWallAndReportsImpact()
        {
            // TS heliStep 258-275: đâm ngang vào tường thì dừng ở vị trí cũ, có tốc độ va chạm > 0. Thân dài 3,4 m về
            // phía mũi, tường ở x = 10: mũi không được vượt quá x = 6,6.
            var map = FlatMap(new List<BattleBox> { Wall() });
            var pose = new HeliPose(0, 3, 0, Math.PI / 2, 0, 0); // rotY π/2: mũi hướng +x
            var m = new HeliMotion(0, 0, 0);
            double maxImpact = 0;
            for (int i = 0; i < 240; i++)
            {
                var r = HeliFlight.Step(map, pose, m, new HeliInput(1, 0, 0, 0), Dt);
                pose = r.Pose;
                m = r.Motion;
                maxImpact = Math.Max(maxImpact, r.Impact);
                Assert.LessOrEqual(pose.X, 6.6 + 1e-9);
            }
            Assert.Greater(maxImpact, 0, "phải có lúc đâm tường");
        }

        [Test]
        public void UnmannedHeliCrashesIntoGround()
        {
            // TS air.ts tick 297-307: không người lái, đang cách đất trên 0,05 m thì rơi (0,8·sink m/s); chạm đất thì chịu
            // sát thương va chạm heliCrashDamage(8) = 163 (làm tròn) và nằm trên đất. Đặt cao 0,1 m cho một nhịp chạm đất.
            var sim = Scene(0, 0.1, 0, withPilot: false);
            var v = sim.Vehicle("h1");
            sim.Tick(Dt, Dt * 1000);
            Assert.AreEqual(0, v.Y, Tol);
            var dmg = Ev(sim, "damage").Where(e => (string)e.Args[0] == "h1" && (string)e.Args[3] == "crash").ToList();
            Assert.AreEqual(1, dmg.Count);
            Assert.AreEqual(163, (double)dmg[0].Args[1], Tol);
            Assert.AreEqual(HeliSpec.Hp - 163, v.Hp, Tol);
        }

        [Test]
        public void UnmannedHeliFallStallsAboveFivecmWithoutCrash()
        {
            // Hành vi TS giữ nguyên: rơi từ 40 m, sai số làm máy dừng cách đất ~6e-14 m (dưới 0,05 m), nên nhánh chạm đất
            // không chạy và không có sát thương. Ghi nhận để đối chiếu, không phải lỗi port.
            var sim = Scene(0, 40, 0, withPilot: false);
            var v = sim.Vehicle("h1");
            double now = 0;
            for (int i = 0; i < 400; i++) { now += Dt * 1000; sim.Tick(Dt, now); }
            Assert.Less(v.Y, 0.05);
            Assert.AreEqual(0, Ev(sim, "damage").Count());
        }

        [Test]
        public void CrashDamageThresholds()
        {
            // TS heliCrashDamage 189-194: dưới 5,5 m/s không sao; từ 17 m/s nổ tung (hp·10); giữa thì tuyến tính · 0,75·hp.
            Assert.AreEqual(0, HeliFlight.CrashDamage(5.5), Tol);
            Assert.AreEqual(0, HeliFlight.CrashDamage(3), Tol);
            Assert.AreEqual(HeliSpec.Hp * 10, HeliFlight.CrashDamage(17), Tol);
            Assert.AreEqual(HeliSpec.Hp * 10, HeliFlight.CrashDamage(40), Tol);
            Assert.AreEqual(375, HeliFlight.CrashDamage(11.25), Tol);
        }

        [Test]
        public void HeliCanSitOnFlatGroundOnly()
        {
            // TS heliFits 169-187: đất khô, phẳng; ngoài mép 240 − 10 thì không đậu.
            var map = new VehicleMap(new WarTerrain((x, z) => 2), Boxes.BuildIndex(new List<BattleBox>()), 240);
            Assert.IsTrue(HeliFlight.Fits(map, 0, 0, 0));
            Assert.IsFalse(HeliFlight.Fits(map, 235, 0, 0));
            // Mặt đất ở 0 m (h < 0,5) không đậu được, như TS heliFits.
            Assert.IsFalse(HeliFlight.Fits(FlatMap(), 0, 0, 0));
            var sea = new VehicleMap(new WarTerrain((x, z) => -2), Boxes.BuildIndex(new List<BattleBox>()), 240);
            Assert.IsFalse(HeliFlight.Fits(sea, 0, 0, 0));
        }

        [Test]
        public void MoveRejectsTeleportAndSendsCorrection()
        {
            // TS air.ts move 111-115: gói vị trí vượt tốc độ cho phép thì từ chối và gửi lệnh sửa vị trí.
            var sim = Scene(0, 20, 0, withPilot: true);
            var v = sim.Vehicle("h1");
            var msg = new AirMoveMsg { X = 100, Y = 20, Z = 0, RotY = 0, Moving = true };
            bool ok = sim.Move("pilot", "h1", v, msg, 1000);
            Assert.IsFalse(ok);
            Assert.AreEqual(1, Ev(sim, "correct").Count());
            Assert.AreEqual(0, v.X, Tol, "vị trí không đổi");
        }

        [Test]
        public void MoveAcceptsSmallStep()
        {
            // TS air.ts move 111-131: bước nhỏ hợp lệ thì nhận, cập nhật vị trí và cờ moving.
            var sim = Scene(0, 20, 0, withPilot: true);
            var v = sim.Vehicle("h1");
            var msg = new AirMoveMsg { X = 0.5, Y = 20, Z = 0, RotY = 0.2, Moving = true, Tilt = 0.1, Roll = 0 };
            bool ok = sim.Move("pilot", "h1", v, msg, 1000);
            Assert.IsTrue(ok);
            Assert.AreEqual(0.5, v.X, Tol);
            Assert.AreEqual(0.2, v.RotY, Tol);
            Assert.IsTrue(v.Moving);
            Assert.AreEqual(0, Ev(sim, "correct").Count());
        }

        // ================================================================== rocket mũi, súng cửa

        [Test]
        public void RocketConeClampsAim()
        {
            // TS aircraft.ts clampRocketAim 343-347, ROCKET_CONE 340: yaw ±0,32 rad quanh mũi, ngẩng [−0,85; 0,22].
            var c = HeliWeapons.ClampRocketAim(0, 1.0, 0);
            Assert.AreEqual(0.32, c.Yaw, Tol);
            Assert.AreEqual(0, c.Pitch, Tol);
            var d = HeliWeapons.ClampRocketAim(0, 0, -2);
            Assert.AreEqual(-0.85, d.Pitch, Tol);
        }

        [Test]
        public void RocketsFromAlternatingPodsWithCadence()
        {
            // TS air.ts rocket 134-151 (kiểm bằng tay): tiếp nhịp rocketGap·0,85 s; ống luân phiên ±1,35; tản 0 khi Rand = 0,5.
            var sim = Scene(0, 20, 0, withPilot: true);
            var v = sim.Vehicle("h1");
            v.Driver = "pilot";
            sim.Rand = () => 0.5;
            sim.Rocket("pilot", "h1", v, 0, 0, 1000);
            sim.Rocket("pilot", "h1", v, 0, 0, 1100); // còn trong khoảng nghỉ: bỏ qua
            sim.Rocket("pilot", "h1", v, 0, 0, 1300);
            var launches = Ev(sim, "launch").ToList();
            Assert.AreEqual(2, launches.Count);
            Assert.AreEqual(HeliSpec.Rockets - 2, v.Rockets);
            Assert.AreEqual(1.35, (double)launches[0].Args[1], 1e-9, "ống phải trước tiên");
            Assert.AreEqual(-1.35, (double)launches[1].Args[1], 1e-9, "ống trái sau");
            Assert.AreEqual(0, (double)launches[0].Args[4], 1e-9, "bắn thẳng theo mũi (x)");
            Assert.AreEqual(0, (double)launches[0].Args[5], 1e-9, "bắn thẳng theo mũi (y)");
            Assert.AreEqual(1, (double)launches[0].Args[6], 1e-9, "bắn thẳng theo mũi (z)");
        }

        [Test]
        public void DoorGunArcRespectsCenter()
        {
            // TS aircraft.ts doorCenter 373-375, clampDoor 378-383, inDoorArc 385-388: ghế 1 nhìn trái (+π/2), ghế 2 phải.
            Assert.AreEqual(Math.PI / 2, HeliWeapons.DoorCenter(1, 0), Tol);
            Assert.AreEqual(-Math.PI / 2, HeliWeapons.DoorCenter(2, 0), Tol);
            double far = HeliWeapons.ClampDoor(1, 0, Math.PI);
            Assert.AreEqual(Math.PI / 2 + DoorSpec.Arc, far, Tol);
            Assert.IsTrue(HeliWeapons.InDoorArc(1, 0, Math.PI / 2));
            Assert.IsFalse(HeliWeapons.InDoorArc(1, 0, -Math.PI / 2));
        }

        // ================================================================== IGLA: khoá, mồi, cảnh báo

        [Test]
        public void LockNeedsTimeAndIsReadyAfterHold()
        {
            // TS aircraft.ts advanceLock 413-417, lockReady 419-422; air.ts lock 181-193: giữ đủ 2,4 s (nới 0,25 s) mới chín.
            var sim = Scene(60, 30, 0);
            for (double t = 0; t <= 2400; t += 400)
            {
                sim.Lock("s1", "h1", t);
                bool ready = sim.LockReadyFor("s1", t);
                if (t <= 2000) Assert.IsFalse(ready, $"t={t}");
                else Assert.IsTrue(ready, $"t={t}");
            }
        }

        [Test]
        public void LockBreaksOnGapAndRestartsFromZero()
        {
            // TS aircraft.ts advanceLock 413-417: quãng ngắt quá 0,5 s thì khoá lại từ đầu.
            var sim = Scene(60, 30, 0);
            sim.Lock("s1", "h1", 0);
            sim.Lock("s1", "h1", 400);
            Assert.AreEqual(0.4, sim.Locks["s1"].Held, Tol);
            sim.Lock("s1", "h1", 1000); // quãng 600 ms > 500 ms: khoá lại từ đầu
            Assert.AreEqual(0, sim.Locks["s1"].Held, Tol);
            Assert.AreEqual(0, sim.Locks["s1"].Held, Tol);
        }

        [Test]
        public void LockBlockedByWallInLineOfSight()
        {
            // TS air.ts canLock 196-216: tia từ mắt tới trực thăng bị tường chặn thì không khoá được.
            var blocked = Scene(30, 3.5, 0, boxes: new List<BattleBox> { Wall() });
            blocked.Lock("s1", "h1", 0);
            Assert.IsFalse(blocked.Locks.ContainsKey("s1"));
            var clear = Scene(30, 3.5, 0);
            clear.Lock("s1", "h1", 0);
            Assert.IsTrue(clear.Locks.ContainsKey("s1"));
        }

        [Test]
        public void LockOutOfRangeOrTooLow()
        {
            // TS air.ts canLock 204-212: quá 400 m hoặc trực thăng thấp dưới 3 m so với đất thì không khoá.
            var far = Scene(500, 30, 0);
            far.Lock("s1", "h1", 0);
            Assert.IsFalse(far.Locks.ContainsKey("s1"));
            var low = Scene(40, 2, 0);
            low.Lock("s1", "h1", 0);
            Assert.IsFalse(low.Locks.ContainsKey("s1"));
        }

        [Test]
        public void FlareBreaksLockAndCooldownApplies()
        {
            // TS air.ts flare 154-169: pháo sáng cắt mọi khoá vào trực thăng, trừ 1 pháo, chờ 4 s giữa hai lượt.
            var sim = Scene(60, 30, 0);
            for (double t = 0; t <= 2400; t += 400) sim.Lock("s1", "h1", t);
            Assert.IsTrue(sim.LockReadyFor("s1", 2400));
            sim.Flare("pilot", 5000);
            Assert.IsFalse(sim.Locks.ContainsKey("s1"));
            Assert.AreEqual(HeliSpec.Flares - 1, sim.Vehicle("h1").Flares);
            Assert.AreEqual(FlareSpec.Burn, sim.FlareBurn["h1"], Tol);
            sim.Flare("pilot", 6000); // còn trong thời gian chờ
            Assert.AreEqual(HeliSpec.Flares - 1, sim.Vehicle("h1").Flares);
            sim.Flare("pilot", 9500);
            Assert.AreEqual(HeliSpec.Flares - 2, sim.Vehicle("h1").Flares);
        }

        [Test]
        public void FlareDecoysIncomingMissile()
        {
            // TS air.ts tryDecoy 172-178, flareDecoys 491-493: tên lửa trong 420 m và roll < 0,95 thì bị mồi, bỏ trực thăng.
            var sim = Scene(60, 30, 0);
            for (double t = 0; t <= 2400; t += 400) sim.Lock("s1", "h1", t);
            sim.FireMissile("s1", new V3(0, 3.35, 0), new V3(1, 0.4, 0), 2400);
            var m = sim.Missiles.Single();
            Assert.AreEqual("h1", m.Target);
            Assert.AreEqual(3, sim.Vehicle("h1").Alert, "tổ lái nhận cảnh báo tên lửa đang tới");
            sim.Rand = () => 0.1;
            sim.Flare("pilot", 5000);
            Assert.IsTrue(m.HasDecoy);
            Assert.AreEqual("", m.Target);
        }

        [Test]
        public void FlareMissRollKeepsTarget()
        {
            // TS air.ts tryDecoy 172-178: roll 0,99 (≥ 0,95) thì pháo sáng không mồi được.
            var sim = Scene(60, 30, 0);
            for (double t = 0; t <= 2400; t += 400) sim.Lock("s1", "h1", t);
            sim.FireMissile("s1", new V3(0, 3.35, 0), new V3(1, 0.4, 0), 2400);
            var m = sim.Missiles.Single();
            sim.Rand = () => 0.99;
            sim.Flare("pilot", 5000);
            Assert.IsFalse(m.HasDecoy);
            Assert.AreEqual("h1", m.Target);
        }

        [Test]
        public void MissileHitsHelicopterForArmorDamage()
        {
            // TS air.ts flyMissiles 329-380, vehicles.damage: tên lửa trúng trực thăng mất armor 390 máu (làm tròn), nổ 70 ở
            // bán kính 3,5 m. Không có pháo sáng (flares = 0) để không bị mồi.
            var sim = Scene(60, 30, 0);
            sim.Vehicle("h1").Flares = 0;
            for (double t = 0; t <= 2400; t += 400) sim.Lock("s1", "h1", t);
            sim.FireMissile("s1", new V3(0, 3.35, 0), new V3(1, 0.4, 0), 2400);
            double now = 2400;
            for (int i = 0; i < 120 && !Ev(sim, "damage").Any(); i++)
            {
                now += Dt * 1000;
                sim.Tick(Dt, now);
            }
            var dmg = Ev(sim, "damage").ToList();
            Assert.AreEqual(1, dmg.Count);
            Assert.AreEqual("igla", (string)dmg[0].Args[3]);
            Assert.AreEqual(MissileSpec.Armor, (double)dmg[0].Args[1], Tol);
            Assert.AreEqual(HeliSpec.Hp - MissileSpec.Armor, sim.Vehicle("h1").Hp, Tol);
            Assert.AreEqual(1, Ev(sim, "explode").Count());
        }

        [TestCase(false, 0)]
        [TestCase(true, 1)]
        public void MissileFromTeammateDoesNotDamageHeliUnlessSolo(bool solo, int expectedDamage)
        {
            // TS vehicles.ts damage 585-586: cùng đội (không phải đấu đơn, không ngồi trên xe đó) thì bỏ qua sát thương.
            // Khoá khi còn là địch (khoá đồng đội bị từ chối), rồi đổi đội người bắn trước khi tên lửa tới.
            var sim = Scene(60, 30, 0);
            sim.Solo = solo;
            sim.Vehicle("h1").Flares = 0;
            for (double t = 0; t <= 2400; t += 400) sim.Lock("s1", "h1", t);
            sim.FireMissile("s1", new V3(0, 3.35, 0), new V3(1, 0.4, 0), 2400);
            sim.Player("s1").Team = "red";
            double now = 2400;
            for (int i = 0; i < 120 && !Ev(sim, "explode").Any(); i++)
            {
                now += Dt * 1000;
                sim.Tick(Dt, now);
            }
            Assert.AreEqual(1, Ev(sim, "explode").Count());
            Assert.AreEqual(expectedDamage, Ev(sim, "damage").Count());
            Assert.AreEqual(HeliSpec.Hp - expectedDamage * MissileSpec.Armor, sim.Vehicle("h1").Hp, Tol);
        }

        [Test]
        public void IncomingMissileTriggersSelfFlare()
        {
            // TS air.ts tick 284-292: trực thăng có người lái, cảnh báo 3, còn pháo, tên lửa trong 220 m thì tự thả pháo sáng.
            var sim = Scene(60, 30, 0);
            for (double t = 0; t <= 2400; t += 400) sim.Lock("s1", "h1", t);
            sim.FireMissile("s1", new V3(0, 3.35, 0), new V3(1, 0.4, 0), 2400);
            sim.Rand = () => 0.1;
            sim.Tick(Dt, 5000);
            Assert.IsTrue(sim.FlareBurn.ContainsKey("h1"));
            Assert.AreEqual(HeliSpec.Flares - 1, sim.Vehicle("h1").Flares);
        }

        [Test]
        public void AlertLevelsFollowLockAndMissiles()
        {
            // TS air.ts updateAlert 256-265: đang bị ngắm 1, đã khoá chín 2, tên lửa tới 3.
            var sim = Scene(60, 30, 0);
            sim.Lock("s1", "h1", 0);
            Assert.AreEqual(1, sim.Vehicle("h1").Alert);
            for (double t = 400; t <= 2400; t += 400) sim.Lock("s1", "h1", t);
            Assert.AreEqual(2, sim.Vehicle("h1").Alert);
        }

        [Test]
        public void LockedAgainstFriendlyHelicopterRefused()
        {
            // TS air.ts canLock 204: không khoá trực thăng cùng đội khi không đấu đơn.
            var sim = Scene(60, 30, 0);
            sim.Vehicle("h1").Team = "blue";
            sim.Lock("s1", "h1", 0);
            Assert.IsFalse(sim.Locks.ContainsKey("s1"));
            sim.Solo = true;
            sim.Lock("s1", "h1", 0);
            Assert.IsTrue(sim.Locks.ContainsKey("s1"));
        }

        // ================================================================== nạp đạn, sông biển

        [Test]
        public void RearmAtHomeAddsTwoRocketsPerInterval()
        {
            // TS air.ts tick 313-320: đậu ở sân đỗ nhà thì mỗi rearmEvery (1,2 s) nạp 2 rocket, 1 pháo sáng.
            var sim = Scene(0, 0, 0, withPilot: false);
            var v = sim.Vehicle("h1");
            sim.Arm(v);
            v.Rockets = 10;
            v.Flares = 3;
            double now = 0;
            for (int i = 0; i < 20; i++) { now += 50; sim.Tick(0.05, now); }
            Assert.AreEqual(10, v.Rockets, "chưa đủ 1,2 s");
            for (int i = 0; i < 10; i++) { now += 50; sim.Tick(0.05, now); }
            Assert.AreEqual(12, v.Rockets);
            Assert.AreEqual(4, v.Flares);
        }

        [Test]
        public void HelicopterDrownsOnSea()
        {
            // TS air.ts tick 309-310: đậu dưới biển (địa hình < −0,4) thì mất drown·dt máu mỗi nhịp.
            var sea = new VehicleMap(new WarTerrain((x, z) => -2.5 + 0.05 * x), Boxes.BuildIndex(new List<BattleBox>()), 240);
            var sim = new AirSim(sea);
            var h = Heli("h1", -60, 0, 0);
            h.Hp = HeliSpec.Hp;
            sim.Vehicles.Add(h);
            sim.Tick(Dt, Dt * 1000);
            var dmg = Ev(sim, "damage").ToList();
            Assert.AreEqual(1, dmg.Count);
            Assert.AreEqual(HeliSpec.Drown * Dt, (double)dmg[0].Args[1], Tol);
        }

        // ================================================================== client, UAV, TOW (thuần)

        [Test]
        public void IglaLockProgressAndReadiness()
        {
            // AirDefense.tsx 80, 91: tiến độ min(1, held / 2,4); khoá chín khi đủ giữ và chưa đứt quãng.
            var lk = new LockState("h1", 1.2, 0);
            Assert.AreEqual(0.5, AirClient.LockProgress(lk), Tol);
            Assert.AreEqual(1, AirClient.LockProgress(new LockState("h1", 9, 0)), Tol);
            Assert.IsFalse(AirClient.LockedNow(new LockState("h1", 2.0, 0), 0));
            Assert.IsTrue(AirClient.LockedNow(new LockState("h1", 2.4, 0), 0));
        }

        [Test]
        public void HeliAlertLabels()
        {
            // HeliHud.tsx 9, 55: mức 0 không chữ, mức 3 là chữ tên lửa tới.
            Assert.AreEqual("", AirClient.AlertLabel(0));
            Assert.AreEqual("", AirClient.AlertLabel(7));
            StringAssert.StartsWith("🚀", AirClient.AlertLabel(3));
        }

        [Test]
        public void KeysMapToControlsAndAutoYaw()
        {
            // Heli.tsx 503-516: W/S chúc, A/D quay, Space lên, Shift xuống, Q/E nghiêng; không bấm A/D thì tự quay về camera.
            var none = new HeliKeys(false, false, false, false, false, false, false, false, false, false);
            var fwd = AirClient.ControlsFromKeys(new HeliKeys(true, false, false, false, false, false, true, false, false, false), 0, 0);
            Assert.AreEqual(1, fwd.Pitch, Tol);
            Assert.AreEqual(1, fwd.Lift, Tol);
            var down = AirClient.ControlsFromKeys(new HeliKeys(false, false, false, false, false, false, false, true, true, false), 0, 0);
            Assert.AreEqual(-1, down.Lift, Tol);
            var turn = AirClient.ControlsFromKeys(none, Math.PI / 2, 0);
            Assert.Greater(Math.Abs(turn.Yaw), 0, "tự quay về camera");
            var alt = AirClient.ControlsFromKeys(new HeliKeys(false, false, false, false, false, false, false, false, false, true), Math.PI / 2, 0);
            Assert.AreEqual(0, alt.Yaw, Tol, "giữ Alt thì nhìn quanh, không tự quay");
        }

        [Test]
        public void ChaseCameraStaysAboveGround()
        {
            // Heli.tsx 548-553: camera lùi 13 m theo góc nhìn, không xuống dưới mặt đất + 0,5 m.
            var map = FlatMap();
            var cam = AirClient.ChaseCamera(map, new V3(0, 2.4, 0), 0, 0, 13);
            Assert.AreEqual(13, cam.Z, Tol);
            Assert.AreEqual(2.4, cam.Y, Tol);
            var low = AirClient.ChaseCamera(map, new V3(0, 0, 0), 0, -1.5, 13);
            Assert.GreaterOrEqual(low.Y, 0.5 - Tol);
        }

        [Test]
        public void AaPickPrefersCentreOfView()
        {
            // AirDefense.tsx 44-65: chọn trực thăng gần tâm ngắm nhất trong nón; bỏ đồng đội và trực thăng thấp.
            var map = FlatMap();
            var near = Heli("a", 0, 5, 70, "red");
            var off = Heli("b", 3, 5, 70, "red");
            var low = Heli("c", 0, 2, 40, "red");
            var fwd = new V3(0, 0, 1);
            string pick = AirClient.PickTarget(map, new V3(0, 1.6, 0), fwd, new List<AirVehicle> { off, low, near }, false, "blue");
            Assert.AreEqual("a", pick);
            string mate = AirClient.PickTarget(map, new V3(0, 1.6, 0), fwd, new List<AirVehicle> { Heli("m", 0, 5, 70, "blue") }, false, "blue");
            Assert.AreEqual("", mate);
        }

        [Test]
        public void TowSteerTurnsTowardAimAtLimitedRate()
        {
            // streaks.ts towSteer 118-140: bẻ hướng tối đa maxTurn rad về điểm ngắm (cách mắt người bắn thêm lead m).
            var r = AirStreaks.TowSteer(new V3(0, 0, 1), new V3(0, 0, 0), new V3(0, 0, 0), new V3(1, 0, 0), 0.1);
            Assert.AreEqual(Math.Sin(0.1), r.X, 1e-9);
            Assert.AreEqual(0, r.Y, 1e-9);
            Assert.AreEqual(Math.Cos(0.1), r.Z, 1e-9);
            var full = AirStreaks.TowSteer(new V3(0, 0, 1), new V3(0, 0, 0), new V3(0, 0, 0), new V3(1, 0, 0), 10);
            Assert.AreEqual(1, full.X, 1e-9);
        }

        [Test]
        public void TowWiredNeedsRecentSteerAndHeldTow()
        {
            // streaks.ts (server) wired 400-407: còn dây khi cầm TOW, không ngồi xe, lệnh lái trong 0,45 s.
            Assert.IsTrue(AirStreaks.TowWired(true, false, "tow", 1.0, 0.8));
            Assert.IsFalse(AirStreaks.TowWired(true, false, "tow", 1.5, 0.8));
            Assert.IsFalse(AirStreaks.TowWired(true, false, "igla", 1.0, 0.8));
            Assert.IsFalse(AirStreaks.TowWired(true, true, "tow", 1.0, 0.8));
        }

        [Test]
        public void UavTimerAndOnePerTeam()
        {
            // streaks.ts UAV 61, tick 268-281, uav 202-206: 20 s, hiển thị làm tròn lên, một UAV mỗi phe.
            Assert.AreEqual(20, AirStreaks.UavShown(19.2), Tol);
            Assert.IsFalse(AirStreaks.UavAlive(0));
            Assert.IsTrue(AirStreaks.UavAlive(0.01));
            Assert.IsFalse(AirStreaks.CanCallUav(new[] { "blue" }, "blue"));
            Assert.IsTrue(AirStreaks.CanCallUav(new[] { "red" }, "blue"));
        }

        [Test]
        public void MissileTurnTowardRespectsMaxAngle()
        {
            // aircraft.ts turnToward 437-466: quay không quá maxAngle, trong mặt phẳng (d, want).
            var r = MissileMath.TurnToward(new V3(1, 0, 0), new V3(0, 1, 0), 0.1);
            Assert.AreEqual(Math.Cos(0.1), r.X, 1e-9);
            Assert.AreEqual(Math.Sin(0.1), r.Y, 1e-9);
            Assert.AreEqual(0, r.Z, 1e-9);
        }

        [Test]
        public void LockHelpersMatchTs()
        {
            // aircraft.ts advanceLock 413-417, lockReady 419-422, flareDecoys 491-493.
            var first = MissileMath.AdvanceLock(null, "h1", 0);
            Assert.AreEqual(0, first.Held, Tol);
            var held = MissileMath.AdvanceLock(first, "h1", 400);
            Assert.AreEqual(0.4, held.Held, Tol);
            var gap = MissileMath.AdvanceLock(first, "h1", 600);
            Assert.AreEqual(0, gap.Held, Tol);
            Assert.IsFalse(MissileMath.LockReady(null, 0));
            Assert.IsTrue(MissileMath.FlareDecoys(420, 0.5));
            Assert.IsFalse(MissileMath.FlareDecoys(420.1, 0.5));
            Assert.IsFalse(MissileMath.FlareDecoys(100, 0.95));
        }

        // ================================================================== nối với Vehicles

        [Test]
        public void VehicleFitDelegatesHeliToAir()
        {
            // Vehicles/VehicleFit.cs: loại "heli" đi qua HeliFlight (không còn ném NotSupportedException).
            var map = FlatMap();
            Assert.AreEqual(HeliFlight.Fits(map, 0, 0, 0.4), VehicleFit.FitsOf("heli", map, 0, 0, 0.4));
            Assert.AreEqual(HeliFlight.Ground(map, 3, 4), VehicleFit.VehicleY("heli", map, 3, 4), Tol);
        }
    }
}
