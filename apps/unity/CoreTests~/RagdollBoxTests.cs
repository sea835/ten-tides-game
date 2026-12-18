using System;
using System.Collections.Generic;
using NUnit.Framework;
using TenTides.Core.Combat;
using TenTides.Core.Character;

namespace TenTides.Core.Tests
{
    /// <summary>
    /// B-MOV-2 (mở rộng so với web, nên không có vector TS): xác bị đẩy theo hướng bắn/nổ và không xuyên hộp.
    /// Bản không có hộp phải giữ nguyên kết quả cũ (đã đối chiếu ở CharacterVectorTests.RagdollScenarios_MatchTs).
    /// </summary>
    public class RagdollBoxTests
    {
        static readonly RagdollBuild Build = new RagdollBuild(0.43, 0.41, 0.55);

        /// <summary>13 điểm lính đứng tại (x, 0, z).</summary>
        static double[] Standing(double x, double z)
        {
            var p = new double[Ragdoll.POINTS * 3];
            void Set(int i, double dx, double y, double dz) { p[i * 3] = x + dx; p[i * 3 + 1] = y; p[i * 3 + 2] = z + dz; }
            Set(Ragdoll.HEAD, 0, 1.68, 0);
            Set(Ragdoll.NECK, 0, 1.5, 0);
            Set(Ragdoll.PELVIS, 0, 0.95, 0);
            Set(Ragdoll.SH_L, 0.195, 1.44, 0);
            Set(Ragdoll.SH_R, -0.195, 1.44, 0);
            Set(Ragdoll.HAND_L, 0.22, 1.0, 0.1);
            Set(Ragdoll.HAND_R, -0.22, 1.0, 0.1);
            Set(Ragdoll.HIP_L, 0.095, 0.93, 0);
            Set(Ragdoll.HIP_R, -0.095, 0.93, 0);
            Set(Ragdoll.KNEE_L, 0.095, 0.5, 0.02);
            Set(Ragdoll.KNEE_R, -0.095, 0.5, 0.02);
            Set(Ragdoll.FOOT_L, 0.095, 0.09, 0);
            Set(Ragdoll.FOOT_R, -0.095, 0.09, 0);
            return p;
        }

        static Ragdoll Make(double x, double z)
        {
            return Ragdoll.Make(Standing(x, z), 0, 0, 0, Build, new GroundPlane { Ny = 1 });
        }

        static void AssertOutside(Ragdoll r, RagdollBox b, string ctx)
        {
            for (int i = 0; i < Ragdoll.POINTS; i++)
            {
                double d = b.DistanceTo(r.P[i * 3], r.P[i * 3 + 1], r.P[i * 3 + 2]);
                Assert.That(d, Is.GreaterThanOrEqualTo(-1e-9), ctx + " điểm " + i + " nằm trong hộp");
                // Hộp đặc: không điểm nào được lọt vào trong lõi hộp (kể cả bán kính nhỏ nhất 0,04).
                Assert.That(d, Is.GreaterThan(0.03), ctx + " điểm " + i + " chạm sát/đâm vào hộp (d=" + d + ")");
            }
        }

        static RagdollBox Wall(double x, double thick = 0.2) => RagdollBox.FromBattleBox(new BattleBox { X = x, Y = 1.5, Z = 0, W = thick, H = 3, D = 8, Solid = true });

        [Test]
        public void Kick_PushesBodyAlongDirection()
        {
            var r = Make(0, 0);
            double x0 = r.P[Ragdoll.PELVIS * 3];
            Ragdoll.Kick(r, 1, 0, 0, 4.0);
            for (int i = 0; i < 40; i++) Ragdoll.Step(r, 1.0 / 60);
            Assert.That(r.P[Ragdoll.PELVIS * 3] - x0, Is.GreaterThan(0.3), "xác phải trượt/ngã theo +X");
            Assert.That(Math.Abs(r.P[Ragdoll.PELVIS * 3 + 2]), Is.LessThan(0.2), "không lệch ngang");
        }

        [Test]
        public void Kick_OppositeDirection_MirrorsResult()
        {
            var a = Make(0, 0);
            var b = Make(0, 0);
            Ragdoll.Kick(a, 0, 0, 1, 3.0);
            Ragdoll.Kick(b, 0, 0, -1, 3.0);
            for (int i = 0; i < 60; i++) { Ragdoll.Step(a, 1.0 / 60); Ragdoll.Step(b, 1.0 / 60); }
            Assert.That(a.P[Ragdoll.HEAD * 3 + 2], Is.GreaterThan(0.1));
            Assert.That(b.P[Ragdoll.HEAD * 3 + 2], Is.LessThan(-0.1));
        }

        [Test]
        public void Kick_WakesSleepingRagdoll()
        {
            var r = Make(0, 0);
            Ragdoll.Settle(r);
            Assert.That(r.Sleeping, Is.True);
            Ragdoll.Kick(r, 1, 0, 0, 5.0);
            Assert.That(r.Sleeping, Is.False);
            Ragdoll.ReleaseSim(r);
        }

        [Test]
        public void NoBoxes_ResultUnchangedByBoxSupport()
        {
            var a = Make(0, 0);
            var b = Make(0, 0);
            Ragdoll.SetBoxes(b, new List<RagdollBox>());
            Ragdoll.Kick(a, 1, 0.2, 0, 5.0);
            Ragdoll.Kick(b, 1, 0.2, 0, 5.0);
            for (int i = 0; i < 120; i++) { Ragdoll.Step(a, 1.0 / 60); Ragdoll.Step(b, 1.0 / 60); }
            for (int i = 0; i < a.P.Length; i++) Assert.That(b.P[i], Is.EqualTo(a.P[i]), "điểm " + i);
        }

        [Test]
        public void BodyKickedAtWall_NeverEntersBox_For2Seconds()
        {
            // Tường dày 0,2 m ở x = 0,6; lính đứng ở x = 0 bị bắn từ -X nên bay về phía tường (vận tốc lớn như nổ gần).
            RagdollBox wall = Wall(0.6);
            var r = Make(0, 0);
            Ragdoll.SetBoxes(r, new[] { wall });
            Ragdoll.Kick(r, 1, 0.3, 0, 9.0);
            for (int step = 0; step < 120; step++)
            {
                Ragdoll.Step(r, 1.0 / 60);
                AssertOutside(r, wall, "bước " + step);
            }
            // Đã bị tường chặn: không điểm nào qua mặt bên kia (x > 0,7).
            for (int i = 0; i < Ragdoll.POINTS; i++)
                Assert.That(r.P[i * 3], Is.LessThan(0.6 - 0.1 + 1e-6), "điểm " + i + " đã xuyên sang bên kia tường");
            Ragdoll.ReleaseSim(r);
        }

        [Test]
        public void BodyWithoutBoxes_WouldTunnelThroughSameWall()
        {
            // Đối chứng: cùng cú đẩy mà không có hộp thì xác bay qua chỗ tường, nên test trên không vô nghĩa.
            var r = Make(0, 0);
            Ragdoll.Kick(r, 1, 0.3, 0, 9.0);
            double maxX = double.NegativeInfinity;
            for (int step = 0; step < 120; step++)
            {
                Ragdoll.Step(r, 1.0 / 60);
                for (int i = 0; i < Ragdoll.POINTS; i++) maxX = Math.Max(maxX, r.P[i * 3]);
            }
            Assert.That(maxX, Is.GreaterThan(0.7));
            Ragdoll.ReleaseSim(r);
        }

        [Test]
        public void RotatedWall_AlsoBlocks()
        {
            // Tường xoay 30°: hướng đẩy chéo vẫn không xuyên.
            var wall = RagdollBox.FromBattleBox(new BattleBox { X = 0.8, Y = 1.5, Z = 0.2, W = 0.2, H = 3, D = 8, Rot = 0.52, Solid = true });
            var r = Make(0, 0);
            Ragdoll.SetBoxes(r, new[] { wall });
            Ragdoll.Kick(r, 1, 0.2, 0.3, 8.0);
            for (int step = 0; step < 120; step++)
            {
                Ragdoll.Step(r, 1.0 / 60);
                AssertOutside(r, wall, "bước " + step);
            }
            Ragdoll.ReleaseSim(r);
        }

        [Test]
        public void BodyFallsOntoBoxTop_RestsOnTop()
        {
            // Sàn (hộp phẳng) cao 1 m: xác ngã lên trên, không chui xuống dưới.
            var floor = RagdollBox.FromBattleBox(new BattleBox { X = 0, Y = 0.5, Z = 0, W = 6, H = 1, D = 6, Solid = true });
            var pts = Standing(0, 0);
            for (int i = 0; i < Ragdoll.POINTS; i++) pts[i * 3 + 1] += 1.0;
            var r = Ragdoll.Make(pts, 0, 0, 0, Build, new GroundPlane { Ny = 1 });
            Ragdoll.SetBoxes(r, new[] { floor });
            Ragdoll.Kick(r, 0.3, 0, 1, 2.0);
            for (int step = 0; step < 240; step++) Ragdoll.Step(r, 1.0 / 60);
            for (int i = 0; i < Ragdoll.POINTS; i++)
                Assert.That(r.P[i * 3 + 1], Is.GreaterThan(1.0 + 0.03), "điểm " + i + " lọt xuống dưới mặt sàn");
            Ragdoll.ReleaseSim(r);
        }

        [Test]
        public void NearbyBoxes_PicksUpTo8Closest_FromBoxIndex()
        {
            var list = new List<BattleBox>();
            for (int i = 0; i < 12; i++)
                list.Add(new BattleBox { X = 1 + i, Y = 1, Z = 0, W = 0.5, H = 2, D = 0.5, Solid = true });
            list.Add(new BattleBox { X = 0.5, Y = 1, Z = 0, W = 0.5, H = 2, D = 0.5, Solid = false });
            BoxIndex index = Boxes.BuildIndex(list);
            var output = new List<RagdollBox>();
            Ragdoll.NearbyBoxes(index, 0, 1, 0, 20, output);
            Assert.That(output.Count, Is.EqualTo(Ragdoll.MAX_BOXES));
            Assert.That(output[0].X, Is.EqualTo(1).Within(1e-9), "gần nhất xếp đầu");
            for (int i = 1; i < output.Count; i++) Assert.That(output[i].X, Is.GreaterThan(output[i - 1].X));
            Ragdoll.NearbyBoxes(index, 0, 1, 0, 2.5, output);
            Assert.That(output.Count, Is.EqualTo(2), "chỉ hộp x=1 và x=2 trong 2,5 m (trừ nửa rộng)");
        }

        [Test]
        public void SetBoxes_CapsAtMax()
        {
            var many = new List<RagdollBox>();
            for (int i = 0; i < 12; i++) many.Add(Wall(10 + i));
            var r = Make(0, 0);
            Ragdoll.SetBoxes(r, many);
            Assert.That(r.BoxCount, Is.EqualTo(Ragdoll.MAX_BOXES));
            Ragdoll.SetBoxes(r, null);
            Assert.That(r.BoxCount, Is.EqualTo(0));
        }
    }

    public class HitReactTests
    {
        [Test]
        public void ShotFromLeft_RollIsPositive()
        {
            // Lính quay yaw 0 (mặt nhìn +Z, trái +X). Kẻ bắn ở bên trái nên đạn bay về -X.
            Assert.That(HitReact.Springs(-1, 0, 0, 1, false, out double pitch, out double roll, out _, out _), Is.True);
            Assert.That(roll, Is.GreaterThan(3.5));
            Assert.That(pitch, Is.GreaterThan(0).And.LessThan(1.0), "bắn ngang chỉ giật ra sau nhẹ");
        }

        [Test]
        public void ShotFromRight_RollIsNegative()
        {
            HitReact.Springs(1, 0, 0, 1, false, out _, out double roll, out _, out _);
            Assert.That(roll, Is.LessThan(-3.5));
        }

        [Test]
        public void ShotFromFront_LeansBack_FromBehind_LeansForward()
        {
            // Mặt nhìn +Z; kẻ bắn ở phía trước (z lớn) nên đạn bay về -Z.
            HitReact.Springs(0, -1, 0, 1, false, out double front, out double rollF, out _, out _);
            HitReact.Springs(0, 1, 0, 1, false, out double back, out double rollB, out _, out _);
            Assert.That(front, Is.EqualTo(5.0).Within(1e-9));
            Assert.That(back, Is.LessThan(-3));
            Assert.That(Math.Abs(rollF), Is.LessThan(1e-9));
            Assert.That(Math.Abs(rollB), Is.LessThan(1e-9));
        }

        [Test]
        public void YawRotatesTheSides()
        {
            // Lính quay yaw = π/2: mặt nhìn +X (sin, cos = 1, 0) nên trái là -Z. Kẻ bắn ở -Z (bên trái) thì đạn bay về +Z.
            HitReact.Springs(0, 1, Math.PI / 2, 1, false, out _, out double rollL, out _, out _);
            Assert.That(rollL, Is.GreaterThan(3.5));
            HitReact.Springs(0, -1, Math.PI / 2, 1, false, out _, out double rollR, out _, out _);
            Assert.That(rollR, Is.LessThan(-3.5));
        }

        [Test]
        public void Headshot_FlicksHeadHarderThanBody()
        {
            HitReact.Springs(-1, -1, 0, 1, false, out _, out _, out double hpBody, out double hrBody);
            HitReact.Springs(-1, -1, 0, 1, true, out _, out _, out double hpHead, out double hrHead);
            Assert.That(Math.Abs(hpHead), Is.GreaterThan(4 * Math.Abs(hpBody)));
            Assert.That(Math.Abs(hrHead), Is.GreaterThan(4 * Math.Abs(hrBody)));
        }

        [Test]
        public void VerticalShot_NoSide_FallsBackToBackFlinch()
        {
            Assert.That(HitReact.Springs(0, 0, 0, 1, false, out double pitch, out double roll, out _, out _), Is.False);
            Assert.That(pitch, Is.EqualTo(5.0));
            Assert.That(roll, Is.EqualTo(0));
        }

        [Test]
        public void Blast_StrengthFallsWithDistance_AndStopsAtRange()
        {
            Assert.That(HitReact.BlastKickSpeed(0), Is.EqualTo(HitReact.BlastKickMax).Within(1e-9));
            Assert.That(HitReact.BlastKickSpeed(5), Is.LessThan(HitReact.BlastKickSpeed(2)));
            Assert.That(HitReact.BlastKickSpeed(HitReact.BlastRange), Is.EqualTo(0));
            Assert.That(HitReact.BlastK(HitReact.BlastRange + 1), Is.EqualTo(0));
            Assert.That(HitReact.BlastK(1), Is.GreaterThan(HitReact.BlastK(10)));
        }
    }

    public class FootSurfaceTests
    {
        [Test]
        public void Classify_ByBiomeWaterAndBox()
        {
            Assert.That(FootSurface.Classify("desert", 2, 0, false, 0), Is.EqualTo(FootFxKind.Dust));
            Assert.That(FootSurface.Classify("snow", 2, 0, false, 0), Is.EqualTo(FootFxKind.Snow));
            Assert.That(FootSurface.Classify("temperate", 2, 0, false, 0.9), Is.EqualTo(FootFxKind.Snow), "tuyết phủ do thời tiết");
            Assert.That(FootSurface.Classify("temperate", 2, 0, false, 0), Is.EqualTo(FootFxKind.None));
            Assert.That(FootSurface.Classify("desert", -0.4, 0, false, 0), Is.EqualTo(FootFxKind.Splash), "nước nông");
            Assert.That(FootSurface.Classify("desert", -3, 0, false, 0), Is.EqualTo(FootFxKind.None), "nước sâu: bơi");
            Assert.That(FootSurface.Classify("desert", 2, 0, true, 0), Is.EqualTo(FootFxKind.None), "đứng trên hộp");
            Assert.That(FootSurface.Classify("snow", -0.5, 0, true, 0), Is.EqualTo(FootFxKind.Splash));
            Assert.That(FootSurface.Classify(null, 2, 0, false, 0), Is.EqualTo(FootFxKind.None));
        }

        [Test]
        public void Classify_CaseInsensitiveAndFallback()
        {
            Assert.That(FootSurface.Classify("SNOW", 2, 0, false, 0), Is.EqualTo(FootFxKind.Snow));
            Assert.That(FootSurface.Classify("Desert", 2, 0, false, 0), Is.EqualTo(FootFxKind.Dust));
            Assert.That(FootSurface.Classify(null, 2, 0, false, 0), Is.EqualTo(FootFxKind.None));
            Assert.That(FootSurface.Classify(null, 2, 0, false, 0.9), Is.EqualTo(FootFxKind.Snow));
            Assert.That(FootSurface.Classify("jungle", 2, 0, false, 0), Is.EqualTo(FootFxKind.None));
        }

        [Test]
        public void BurstCount_GrowsWithSpeed_AndIsZeroWhenWalkingOnDust()
        {
            Assert.That(FootSurface.BurstCount(FootFxKind.None, 8), Is.EqualTo(0));
            Assert.That(FootSurface.BurstCount(FootFxKind.Dust, 1.4), Is.EqualTo(0));
            int jog = FootSurface.BurstCount(FootFxKind.Dust, 3);
            int run = FootSurface.BurstCount(FootFxKind.Dust, 5.5);
            int sprint = FootSurface.BurstCount(FootFxKind.Dust, 8.6);
            Assert.That(jog, Is.GreaterThan(0));
            Assert.That(run, Is.GreaterThan(jog));
            Assert.That(sprint, Is.GreaterThan(run));
            Assert.That(FootSurface.BurstCount(FootFxKind.Splash, 1.4), Is.GreaterThan(0), "lội nước đi bộ vẫn bắn bọt");
        }

        [Test]
        public void Budget_NeverExceeds40InAnyOneSecondWindow()
        {
            var b = new ParticleBudget();
            var times = new List<double>();
            double t = 0;
            // 10 giây, mỗi 8 ms xin 3 hạt (375 hạt/s ≫ 40).
            for (int i = 0; i < 1250; i++)
            {
                t += 0.008;
                int got = b.Take(3, t);
                for (int k = 0; k < got; k++) times.Add(t);
            }
            Assert.That(times.Count, Is.GreaterThan(380), "vẫn phải phát gần đủ hạn mức (~40/s)");
            int lo = 0;
            for (int hi = 0; hi < times.Count; hi++)
            {
                while (times[hi] - times[lo] >= 1.0) lo++;
                Assert.That(hi - lo + 1, Is.LessThanOrEqualTo(FootSurface.MaxPerSecond), "cửa sổ 1 s kết thúc ở " + times[hi]);
            }
        }

        [Test]
        public void Budget_GrantsPartialAndRecovers()
        {
            var b = new ParticleBudget(5);
            Assert.That(b.Take(8, 0), Is.EqualTo(5));
            Assert.That(b.Take(1, 0.5), Is.EqualTo(0));
            Assert.That(b.Take(2, 1.01), Is.EqualTo(2));
            b.Reset();
            Assert.That(b.Take(5, 1.02), Is.EqualTo(5));
        }
    }
}
