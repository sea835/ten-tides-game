using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using NUnit.Framework;
using TenTides.Core.Character;

namespace TenTides.Core.Tests
{
    /// <summary>Đối chiếu TenTides.Core.Character với vector TS (scripts/unity/vectors/character.ts), sai số 1e-9.</summary>
    public class CharacterVectorTests
    {
        const double Tol = 1e-9;

        static readonly Lazy<JsonElement> Data = new Lazy<JsonElement>(() => Vectors.Load("character.json"));

        internal static double D(JsonElement e) => e.ValueKind == JsonValueKind.Null ? double.NaN : e.GetDouble();
        internal static double D(JsonElement e, string name) => D(e.GetProperty(name));
        internal static GaitMode Mode(JsonElement e, string name) => e.GetProperty(name).GetString() switch
        {
            "stand" => GaitMode.Stand,
            "crouch" => GaitMode.Crouch,
            "prone" => GaitMode.Prone,
            var s => throw new ArgumentException(s),
        };
        internal static double[] Arr(JsonElement e) => e.EnumerateArray().Select(x => D(x)).ToArray();
        static IEnumerable<JsonElement> Items(string key) => Data.Value.GetProperty(key).EnumerateArray();

        /// <summary>NaN khớp NaN (JSON ghi NaN thành null).</summary>
        internal static void Near(double expected, double actual, string ctx)
        {
            if (double.IsNaN(expected))
            {
                Assert.That(double.IsNaN(actual), Is.True, ctx + " (kỳ vọng NaN)");
                return;
            }
            Assert.That(actual, Is.EqualTo(expected).Within(Tol), ctx);
        }

        static void Each(string key, Func<JsonElement, double> actual)
        {
            foreach (var c in Items(key)) Near(D(c, "out"), actual(c), key + " " + c.GetRawText());
        }

        [Test]
        public void Constants_MatchTs()
        {
            var k = Data.Value.GetProperty("constants");
            var g = k.GetProperty("gait");
            Near(D(g, "FOOT_TOE"), Gait.FootToe, "FOOT_TOE");
            Near(D(g, "TURN_DEADZONE"), Gait.TurnDeadzone, "TURN_DEADZONE");
            Near(D(g, "TURN_TIME"), Gait.TurnTime, "TURN_TIME");
            var l = k.GetProperty("locomotion");
            Near(D(l, "THIGH"), Locomotion.THIGH, "THIGH");
            Near(D(l, "SHIN"), Locomotion.SHIN, "SHIN");
            Near(D(l, "LEAN_HIP"), Locomotion.LEAN_HIP, "LEAN_HIP");
            Near(D(l, "LEAN_TORSO"), Locomotion.LEAN_TORSO, "LEAN_TORSO");
            Near(D(l, "LEAN_HEAD"), Locomotion.LEAN_HEAD, "LEAN_HEAD");
            var r = k.GetProperty("ragdoll");
            Near(D(r, "MAX_SIMS"), Ragdoll.MAX_SIMS, "MAX_SIMS");
            Near(D(r, "POINTS"), Ragdoll.POINTS, "POINTS");
            Near(D(r, "HEAD"), Ragdoll.HEAD, "HEAD");
            Near(D(r, "NECK"), Ragdoll.NECK, "NECK");
            Near(D(r, "PELVIS"), Ragdoll.PELVIS, "PELVIS");
            Near(D(r, "SH_L"), Ragdoll.SH_L, "SH_L");
            Near(D(r, "SH_R"), Ragdoll.SH_R, "SH_R");
            Near(D(r, "HAND_L"), Ragdoll.HAND_L, "HAND_L");
            Near(D(r, "HAND_R"), Ragdoll.HAND_R, "HAND_R");
            Near(D(r, "HIP_L"), Ragdoll.HIP_L, "HIP_L");
            Near(D(r, "HIP_R"), Ragdoll.HIP_R, "HIP_R");
            Near(D(r, "KNEE_L"), Ragdoll.KNEE_L, "KNEE_L");
            Near(D(r, "KNEE_R"), Ragdoll.KNEE_R, "KNEE_R");
            Near(D(r, "FOOT_L"), Ragdoll.FOOT_L, "FOOT_L");
            Near(D(r, "FOOT_R"), Ragdoll.FOOT_R, "FOOT_R");
        }

        [Test] public void Cadence_MatchesTs() => Each("cadence", c => Gait.Cadence(D(c, "v"), Mode(c, "mode")));
        [Test] public void StrideLen_MatchesTs() => Each("strideLen", c => Gait.StrideLen(D(c, "v"), Mode(c, "mode")));
        [Test] public void PhaseRate_MatchesTs() => Each("phaseRate", c => Gait.PhaseRate(D(c, "v"), Mode(c, "mode")));
        [Test] public void SwingAmp_MatchesTs() => Each("swingAmp", c => Gait.SwingAmp(D(c, "v")));
        [Test] public void Duty_MatchesTs() => Each("duty", c => Gait.Duty(D(c, "v"), Mode(c, "mode")));
        [Test] public void RunBlend_MatchesTs() => Each("runBlend", c => Gait.RunBlend(D(c, "v")));
        [Test] public void MoveAngle_MatchesTs() => Each("moveAngle", c => Gait.MoveAngle(D(c, "lx"), D(c, "lz")));
        [Test] public void FoldAngle_MatchesTs() => Each("foldAngle", c => Gait.FoldAngle(D(c, "a")));
        [Test] public void ContactLen_MatchesTs() => Each("contactLen", c => Gait.ContactLen(D(c, "v"), Mode(c, "mode")));
        [Test] public void LiftHeight_MatchesTs() => Each("liftHeight", c => Gait.LiftHeight(D(c, "v"), Mode(c, "mode")));
        [Test] public void WeightShift_MatchesTs() => Each("weightShift", c => Gait.WeightShift(D(c, "t")));
        [Test] public void IdleNoise_MatchesTs() => Each("idleNoise", c => Gait.IdleNoise(D(c, "t"), D(c, "period")));
        [Test] public void Approach_MatchesTs() => Each("approach", c => Locomotion.Approach(D(c, "v"), D(c, "target"), D(c, "step")));
        [Test] public void Smooth01_MatchesTs() => Each("smooth01", c => Locomotion.Smooth01(D(c, "k")));
        [Test] public void LandImpact_MatchesTs() => Each("landImpact", c => Locomotion.LandImpact(D(c, "fallSpeed")));
        [Test] public void LandCurve_MatchesTs() => Each("landCurve", c => Locomotion.LandCurve(D(c, "t")));

        [Test]
        public void FootPath_MatchesTs()
        {
            foreach (var c in Items("footPath"))
            {
                var o = new FootPath();
                Gait.FootPathAt(D(c, "u"), D(c, "len"), D(c, "dutyK"), D(c, "lift"), D(c, "run"), o);
                var e = c.GetProperty("out");
                string ctx = "footPath " + c.GetRawText();
                Near(D(e, "z"), o.Z, ctx + " z");
                Near(D(e, "lift"), o.Lift, ctx + " lift");
                Near(D(e, "toe"), o.Toe, ctx + " toe");
                Near(D(e, "k"), o.K, ctx + " k");
                Assert.That(o.Stance, Is.EqualTo(e.GetProperty("stance").GetBoolean()), ctx + " stance");
            }
        }

        [Test]
        public void JumpCurve_MatchesTs()
        {
            foreach (var c in Items("jumpCurve"))
            {
                var o = Locomotion.JumpCurve(D(c, "t"));
                Near(D(c, "wind"), o.Wind, "jumpCurve wind " + c.GetRawText());
                Near(D(c, "ext"), o.Ext, "jumpCurve ext " + c.GetRawText());
            }
        }

        [Test]
        public void AnkleAt_MatchesTs()
        {
            foreach (var c in Items("ankleAt"))
            {
                var a = Locomotion.AnkleAt(D(c, "thigh"), D(c, "knee"));
                Near(D(c, "z"), a.Z, "ankleAt z " + c.GetRawText());
                Near(D(c, "y"), a.Y, "ankleAt y " + c.GetRawText());
            }
        }

        [Test]
        public void SolveLeg_MatchesTs()
        {
            foreach (var c in Items("solveLeg"))
            {
                var s = Locomotion.SolveLeg(D(c, "z"), D(c, "y"));
                Near(D(c, "thigh"), s.Thigh, "solveLeg thigh " + c.GetRawText());
                Near(D(c, "knee"), s.Knee, "solveLeg knee " + c.GetRawText());
            }
        }

        [Test]
        public void LeanHead_MatchesTs()
        {
            foreach (var c in Items("leanHead"))
            {
                var h = Locomotion.LeanHeadAt(D(c, "lean"));
                string ctx = "leanHead " + c.GetRawText();
                Near(D(c, "side"), h.Side, ctx + " side");
                Near(D(c, "drop"), h.Drop, ctx + " drop");
                Near(D(c, "pivot"), h.Pivot, ctx + " pivot");
            }
        }

        [Test]
        public void SpringSteps_MatchTs()
        {
            foreach (var sc in Items("springSteps"))
            {
                var s = new Spring { X = D(sc, "x0"), V = D(sc, "v0") };
                double dt = D(sc, "dt");
                // Vector bỏ qua stiff/damp khi TS dùng mặc định (JSON không ghi undefined).
                double stiff = sc.TryGetProperty("stiff", out var st) ? st.GetDouble() : 160;
                double damp = sc.TryGetProperty("damp", out var dm) ? dm.GetDouble() : 16;
                foreach (var step in sc.GetProperty("steps").EnumerateArray())
                {
                    Gait.SpringStep(s, dt, stiff, damp);
                    Near(D(step, "x"), s.X, "spring x " + step.GetRawText());
                    Near(D(step, "v"), s.V, "spring v " + step.GetRawText());
                }
            }
        }

        [Test]
        public void TurnScenarios_MatchTs()
        {
            foreach (var sc in Items("turnScenarios"))
            {
                var st = Gait.NewTurnState(D(sc, "initYaw"));
                var o = new TurnOut();
                foreach (var s in sc.GetProperty("steps").EnumerateArray())
                {
                    Gait.UpdateTurn(st, D(s, "yaw"), s.GetProperty("moving").GetBoolean(), D(s, "dt"), o);
                    string ctx = "turn " + s.GetRawText();
                    Near(D(s, "offset"), o.Offset, ctx + " offset");
                    Near(D(s, "step"), o.Step, ctx + " step");
                    Near(D(s, "feet"), st.Feet, ctx + " feet");
                    Near(D(s, "from"), st.From, ctx + " from");
                    Near(D(s, "t"), st.T, ctx + " t");
                }
            }
        }

        [Test]
        public void RagdollScenarios_MatchTs()
        {
            foreach (var sc in Items("ragdollScenarios"))
            {
                var vel = Arr(sc.GetProperty("vel"));
                var b = sc.GetProperty("build");
                var g = sc.GetProperty("ground");
                double dt = D(sc, "dt");
                var ground = new GroundPlane
                {
                    X = D(g, "x"), Y = D(g, "y"), Z = D(g, "z"), Nx = D(g, "nx"), Ny = D(g, "ny"), Nz = D(g, "nz"),
                };
                var rd = Ragdoll.Make(Arr(sc.GetProperty("pts")), vel[0], vel[1], vel[2], new RagdollBuild(D(b, "thigh"), D(b, "shin"), D(b, "arm")), ground, dt);
                Assert.That(Ragdoll.AcquireSim(rd), Is.EqualTo(sc.GetProperty("acquired").GetBoolean()));
                try
                {
                    int step = 0;
                    foreach (var f in sc.GetProperty("frames").EnumerateArray())
                    {
                        int target = f.GetProperty("step").GetInt32();
                        while (step < target)
                        {
                            Ragdoll.Step(rd, dt);
                            step++;
                        }
                        string ctx = "ragdoll step " + target;
                        int i = 0;
                        foreach (var pv in f.GetProperty("p").EnumerateArray()) Near(D(pv), rd.P[i++], ctx + " p[" + (i - 1) + "]");
                        Assert.That(rd.Sleeping, Is.EqualTo(f.GetProperty("sleeping").GetBoolean()), ctx + " sleeping");
                        Near(D(f, "still"), rd.Still, ctx + " still");
                        Assert.That(rd.Slot, Is.EqualTo(f.GetProperty("slot").GetBoolean()), ctx + " slot");
                    }
                }
                finally
                {
                    // Trả chỗ dù lỗi giữa chừng, để test sau không bị hết chỗ mô phỏng oan.
                    Ragdoll.ReleaseSim(rd);
                }
                Assert.That(Ragdoll.ActiveSims(), Is.EqualTo((int)D(sc, "activeAfter")));
            }
        }

        [Test]
        public void Hypot_MatchesV8Bits()
        {
            foreach (var c in Items("hypot"))
            {
                var a = Arr(c.GetProperty("args"));
                double actual = a.Length == 2 ? JsMath.Hypot(a[0], a[1]) : JsMath.Hypot(a[0], a[1], a[2]);
                Near(D(c, "out"), actual, "hypot " + c.GetRawText());
            }
        }

        [Test]
        public void Settle_MatchesTs()
        {
            foreach (var c in Items("settleCases"))
            {
                var vel = Arr(c.GetProperty("vel"));
                var rd = Ragdoll.Make(Arr(c.GetProperty("pts")), vel[0], vel[1], vel[2], new RagdollBuild(0.43, 0.41, 0.55),
                    new GroundPlane { Ny = 1 });
                Ragdoll.Settle(rd, 240);
                int i = 0;
                foreach (var pv in c.GetProperty("p").EnumerateArray()) Near(D(pv), rd.P[i++], "settle p[" + (i - 1) + "]");
                Assert.That(rd.Sleeping, Is.EqualTo(c.GetProperty("sleeping").GetBoolean()));
                Assert.That(rd.Slot, Is.EqualTo(c.GetProperty("slot").GetBoolean()));
                Assert.That(Ragdoll.ActiveSims(), Is.EqualTo((int)D(c, "activeAfter")));
            }
        }

        [Test]
        public void SimPool_MatchesTs()
        {
            var pool = Data.Value.GetProperty("pool");
            var rds = Enumerable.Range(0, Ragdoll.MAX_SIMS + 2)
                .Select(_ => Ragdoll.Make(new double[39], 0, 0, 0, new RagdollBuild(0.43, 0.41, 0.55), new GroundPlane { Ny = 1 }))
                .ToList();
            var got = rds.Select(Ragdoll.AcquireSim).ToArray();
            var expected = pool.GetProperty("got").EnumerateArray().Select(x => x.GetBoolean()).ToArray();
            Assert.That(got, Is.EqualTo(expected));
            Assert.That(Ragdoll.ActiveSims(), Is.EqualTo((int)D(pool, "during")));
            rds.ForEach(Ragdoll.ReleaseSim);
            Assert.That(Ragdoll.ActiveSims(), Is.EqualTo((int)D(pool, "after")));
        }
    }

    /// <summary>Port gait.test.ts.</summary>
    public class CharacterGaitTests
    {
        [Test]
        public void Cadence_StrideMatchesRealWalkRunSprint()
        {
            foreach (var (v, perMin, stride) in new[] { (1.4, 115.0, 0.73), (5.5, 175.0, 1.9), (8.6, 195.0, 2.65) })
            {
                Assert.That(Gait.Cadence(v) * 60, Is.EqualTo(perMin).Within(0.5));
                Assert.That(Math.Abs(Gait.StrideLen(v) - stride) / stride, Is.LessThan(0.02));
            }
        }

        [Test]
        public void StrideTimesCadence_EqualsSpeed_AllModes()
        {
            foreach (var mode in new[] { GaitMode.Stand, GaitMode.Crouch, GaitMode.Prone })
            {
                for (double v = 0.2; v <= 16; v += 0.35)
                {
                    Assert.That(Math.Abs(Gait.StrideLen(v, mode) * Gait.Cadence(v, mode) - v) / v, Is.LessThan(0.02));
                    Assert.That(Gait.PhaseRate(v, mode), Is.EqualTo(Math.PI * Gait.Cadence(v, mode)).Within(5e-7));
                }
            }
        }

        [Test]
        public void Cadence_RisesWithSpeed_CappedStanding_CrouchFaster()
        {
            double last = 0;
            for (double v = 0; v <= 20; v += 0.5)
            {
                double c = Gait.Cadence(v);
                Assert.That(c, Is.GreaterThanOrEqualTo(last));
                Assert.That(c, Is.LessThanOrEqualTo(3.6));
                last = c;
            }
            Assert.That(Gait.Cadence(3.2, GaitMode.Crouch), Is.GreaterThan(Gait.Cadence(3.2)));
        }

        [Test]
        public void Walk_HasDoubleSupport_RunHasFlight()
        {
            Assert.That(Gait.Duty(1.4), Is.GreaterThan(0.5));
            Assert.That(Gait.Duty(5.5), Is.LessThan(0.5));
            Assert.That(Gait.RunBlend(1.4), Is.EqualTo(0));
            Assert.That(Gait.RunBlend(5.5), Is.EqualTo(1));
        }

        [Test]
        public void MoveAngle_ForwardLeftRightBack()
        {
            Assert.That(Gait.MoveAngle(0, 1), Is.EqualTo(0).Within(5e-7));
            Assert.That(Gait.MoveAngle(1, 0), Is.EqualTo(Math.PI / 2).Within(5e-7));
            Assert.That(Gait.MoveAngle(-1, 0), Is.EqualTo(-Math.PI / 2).Within(5e-7));
            Assert.That(Math.Abs(Gait.MoveAngle(0, -1)), Is.EqualTo(Math.PI).Within(5e-7));
        }

        [Test]
        public void FoldAngle_FoldsBackwardDiagonals()
        {
            Assert.That(Gait.FoldAngle(Math.PI), Is.EqualTo(0).Within(5e-7));
            Assert.That(Gait.FoldAngle(3 * Math.PI / 4), Is.EqualTo(-Math.PI / 4).Within(5e-7));
            Assert.That(Gait.FoldAngle(-Math.PI / 3), Is.EqualTo(-Math.PI / 3).Within(5e-7));
        }

        [Test]
        public void PlantedFoot_StaysPinnedOnGround()
        {
            var o = new FootPath();
            foreach (double v in new[] { 1.4, 3, 5.5, 8.6 })
            {
                double len = Gait.ContactLen(v);
                double d = Gait.Duty(v);
                double cyc = 2 / Gait.Cadence(v);
                double dt = 1.0 / 240;
                double? prev = null;
                for (double t = 0; t < cyc; t += dt)
                {
                    Gait.FootPathAt(t / cyc, len, d, 0.1, Gait.RunBlend(v), o);
                    // Điểm tì: khớp ngón (cổ chân + FOOT_TOE·cos góc kiễng).
                    double world = v * t + o.Z + Gait.FootToe * Math.Cos(Math.Max(0, o.Toe));
                    if (o.Stance && prev.HasValue)
                        Assert.That(Math.Abs(world - prev.Value) / dt, Is.LessThan(0.05), $"v={v} t={t}");
                    prev = o.Stance ? world : (double?)null;
                }
            }
        }

        [Test]
        public void FootPath_ContinuousThroughTouchdownAndLiftoff()
        {
            var a = new FootPath();
            var b = new FootPath();
            const double d = 0.6;
            foreach (double u in new[] { d, 1.0 })
            {
                Gait.FootPathAt(u - 1e-5, 0.9, d, 0.1, 0, a);
                Gait.FootPathAt(u + 1e-5, 0.9, d, 0.1, 0, b);
                Assert.That(Math.Abs(a.Z - b.Z), Is.LessThan(1e-3));
                Assert.That(Math.Abs(a.Lift - b.Lift), Is.LessThan(1e-3));
                Assert.That(Math.Abs(a.Toe - b.Toe), Is.LessThan(1e-2));
            }
        }

        [Test]
        public void Turn_InsideDeadzoneFeetStill_BeyondStepsToFacing()
        {
            var s = Gait.NewTurnState(0);
            var o = new TurnOut();
            Gait.UpdateTurn(s, Gait.TurnDeadzone * 0.8, false, 0.016, o);
            Assert.That(s.T, Is.EqualTo(-1));
            Assert.That(o.Offset, Is.EqualTo(-Gait.TurnDeadzone * 0.8).Within(5e-7));
            Gait.UpdateTurn(s, Gait.TurnDeadzone * 1.1, false, 0.016, o);
            Assert.That(s.T, Is.EqualTo(0));
            double lifted = 0;
            for (double t = 0; t < Gait.TurnTime + 0.1; t += 0.016)
            {
                Gait.UpdateTurn(s, Gait.TurnDeadzone * 1.1, false, 0.016, o);
                lifted = Math.Max(lifted, Math.Abs(o.Step));
            }
            Assert.That(lifted, Is.GreaterThan(0.9));
            Assert.That(s.T, Is.EqualTo(-1));
            Assert.That(o.Offset, Is.EqualTo(0).Within(5e-5));
        }

        [Test]
        public void Turn_WhileMoving_FeetFollowBody()
        {
            var s = Gait.NewTurnState(0);
            var o = new TurnOut();
            Gait.UpdateTurn(s, 2, true, 0.016, o);
            Assert.That(o.Offset, Is.EqualTo(0));
        }

        [Test]
        public void Spring_DecaysToZeroWithoutRingingForever()
        {
            var s = new Spring { X = 0, V = 3 };
            double peak = 0;
            for (int i = 0; i < 120; i++)
            {
                Gait.SpringStep(s, 1.0 / 60);
                peak = Math.Max(peak, Math.Abs(s.X));
            }
            Assert.That(peak, Is.GreaterThan(0.05));
            Assert.That(Math.Abs(s.X), Is.LessThan(0.005));
        }

        [Test]
        public void WeightShift_HoldsOneLegLongerThanSine()
        {
            int held = 0;
            double lo = 0, hi = 0;
            const int n = 6000;
            for (int i = 0; i < n; i++)
            {
                double w = Gait.WeightShift(i * 0.01);
                lo = Math.Min(lo, w);
                hi = Math.Max(hi, w);
                if (Math.Abs(w) > 0.6) held++;
            }
            Assert.That(lo, Is.GreaterThanOrEqualTo(-1));
            Assert.That(hi, Is.LessThanOrEqualTo(1));
            Assert.That(lo, Is.LessThan(-0.8));
            Assert.That(hi, Is.GreaterThan(0.8));
            Assert.That((double)held / n, Is.GreaterThan(0.55));
            // toBeCloseTo(x, 2) không đạt khi chênh ≥ 0,005.
            Assert.That(Math.Abs(Gait.WeightShift(3) - Gait.WeightShift(3 + 7.5)), Is.GreaterThanOrEqualTo(0.005));
        }
    }

    /// <summary>Port locomotion.test.ts. Số LEAN/leanShift lấy từ vector (packages/content không port sang C#).</summary>
    public class CharacterLocomotionTests
    {
        static JsonElement Lean => Vectors.Load("character.json").GetProperty("leanRef");

        [Test]
        public void Ik_SolvesBackToPoseForWalkAndCrouch()
        {
            foreach (var (thigh, knee) in new[] { (-1.08, 2.16), (0.4, 0.3), (-0.6, 1.2), (-1.3, 2.05) })
            {
                var ank = Locomotion.AnkleAt(thigh, knee);
                var leg = Locomotion.SolveLeg(ank.Z, ank.Y);
                Assert.That(leg.Thigh, Is.EqualTo(thigh).Within(5e-5));
                Assert.That(leg.Knee, Is.EqualTo(knee).Within(5e-5));
            }
        }

        [Test]
        public void Ik_RaisedAnkleOnSlopeBendsKnee()
        {
            var ank = Locomotion.AnkleAt(0, 0);
            Assert.That(ank.Y, Is.EqualTo(-(Locomotion.THIGH + Locomotion.SHIN)).Within(5e-6));
            var leg = Locomotion.SolveLeg(0.05, ank.Y + 0.2);
            Assert.That(leg.Knee, Is.GreaterThan(0.5));
            var back = Locomotion.AnkleAt(leg.Thigh, leg.Knee);
            Assert.That(back.Z, Is.EqualTo(0.05).Within(5e-5));
            Assert.That(back.Y, Is.EqualTo(ank.Y + 0.2).Within(5e-5));
        }

        [Test]
        public void Ik_OutOfReachStraightensTowardTarget()
        {
            var leg = Locomotion.SolveLeg(0, -2);
            Assert.That(leg.Knee, Is.EqualTo(0).Within(0.05));
            Assert.That(leg.Thigh, Is.EqualTo(0).Within(0.05));
        }

        [Test]
        public void Jump_WindUpThenExtend()
        {
            Assert.That(Locomotion.JumpCurve(0).Wind, Is.EqualTo(0));
            Assert.That(Locomotion.JumpCurve(0.05).Wind, Is.EqualTo(1).Within(5e-6));
            Assert.That(Locomotion.JumpCurve(0.2).Wind, Is.EqualTo(0));
            Assert.That(Locomotion.JumpCurve(0.175).Ext, Is.EqualTo(1).Within(5e-6));
            Assert.That(Locomotion.JumpCurve(0.4).Ext, Is.EqualTo(0));
        }

        [Test]
        public void Land_ImpactGrowsWithFallSpeed()
        {
            Assert.That(Locomotion.LandImpact(1.5), Is.EqualTo(0));
            Assert.That(Locomotion.LandImpact(7), Is.GreaterThan(Locomotion.LandImpact(4)));
            Assert.That(Locomotion.LandImpact(40), Is.EqualTo(1));
            Assert.That(Locomotion.LandCurve(0.06), Is.EqualTo(1).Within(5e-6));
            Assert.That(Locomotion.LandCurve(0.8), Is.LessThan(0.05));
        }

        [Test]
        public void Approach_SmoothStepAndClampToTarget()
        {
            double v = 0;
            for (int k = 0; k < 10; k++) v = Locomotion.Approach(v, 1, 0.05 / 0.55);
            Assert.That(v, Is.GreaterThan(0.8));
            Assert.That(v, Is.LessThan(1));
            Assert.That(Locomotion.Approach(0.98, 1, 0.1), Is.EqualTo(1));
            Assert.That(Locomotion.Smooth01(0), Is.EqualTo(0));
            Assert.That(Locomotion.Smooth01(0.5), Is.EqualTo(0.5).Within(5e-6));
            Assert.That(Locomotion.Smooth01(2), Is.EqualTo(1));
        }

        [Test]
        public void LeanHead_MatchesServerHitboxLean()
        {
            var shifts = Lean.GetProperty("shifts").EnumerateArray().ToArray();
            var leans = new[] { 1.0, -1.0, 0.5 };
            for (int i = 0; i < leans.Length; i++)
            {
                double l = leans[i];
                var h = Locomotion.LeanHeadAt(l);
                var sh = shifts[i].GetProperty("out").EnumerateArray().Select(x => x.GetDouble()).ToArray();
                Assert.That(Math.Abs(h.Side - Math.Sqrt(sh[0] * sh[0] + sh[2] * sh[2]) * Math.Sign(l)), Is.LessThan(0.02));
                Assert.That(Math.Abs(h.Drop + sh[1]), Is.LessThan(0.02));
            }
            // Gốc ngả ở eo, sát độ cao hông của hộp trúng đạn.
            Assert.That(Math.Abs(Locomotion.LeanHeadAt(1).Pivot - Lean.GetProperty("hipYStand").GetDouble()), Is.LessThan(0.06));
        }
    }

    /// <summary>Port ragdoll.test.ts.</summary>
    public class CharacterRagdollTests
    {
        static readonly double[] Stand =
        {
            0, 1.67, 0.02, // đầu
            0, 1.52, 0, // cổ
            0, 0.93, 0, // hông
            0.195, 1.44, 0, // vai trái
            -0.195, 1.44, 0, // vai phải
            0.22, 0.9, 0.05, // tay trái
            -0.22, 0.9, 0.05, // tay phải
            0.095, 0.93, 0, // khớp hông trái
            -0.095, 0.93, 0, // khớp hông phải
            0.095, 0.5, 0.01, // gối trái
            -0.095, 0.5, 0.01, // gối phải
            0.095, 0.09, 0, // cổ chân trái
            -0.095, 0.09, 0, // cổ chân phải
        };
        static readonly RagdollBuild Build = new RagdollBuild(0.43, 0.41, 0.55);
        static readonly GroundPlane Flat = new GroundPlane { Ny = 1 };

        static double Dist(Ragdoll r, int a, int b) =>
            Math.Sqrt(Math.Pow(r.P[a * 3] - r.P[b * 3], 2) + Math.Pow(r.P[a * 3 + 1] - r.P[b * 3 + 1], 2) + Math.Pow(r.P[a * 3 + 2] - r.P[b * 3 + 2], 2));

        [Test]
        public void Fall_LandsOnGroundKeepsLinksThenSleeps()
        {
            var r = Ragdoll.Make(Stand, 0, 0, -1.5, Build, Flat);
            Assert.That(Ragdoll.AcquireSim(r), Is.True);
            double t = 0;
            while (!r.Sleeping && t < 8)
            {
                Ragdoll.Step(r, 1.0 / 60);
                t += 1.0 / 60;
            }
            Assert.That(r.Sleeping, Is.True);
            Assert.That(t, Is.LessThan(6));
            // Nằm xuống: đầu sát đất, không điểm nào chui xuống đất.
            Assert.That(r.P[Ragdoll.HEAD * 3 + 1], Is.LessThan(0.35));
            for (int i = 0; i < Ragdoll.POINTS; i++) Assert.That(r.P[i * 3 + 1], Is.GreaterThan(0.02));
            // Đùi, cẳng chân giữ đúng độ dài (±3 cm).
            Assert.That(Math.Abs(Dist(r, Ragdoll.HIP_L, Ragdoll.KNEE_L) - Build.Thigh), Is.LessThan(0.03));
            Assert.That(Math.Abs(Dist(r, Ragdoll.KNEE_L, Ragdoll.FOOT_L) - Build.Shin), Is.LessThan(0.03));
            // Ngủ thì đã trả chỗ mô phỏng.
            Assert.That(r.Slot, Is.False);
            Assert.That(Ragdoll.ActiveSims(), Is.EqualTo(0));
        }

        [Test]
        public void SimBudget_CapsAndSettlesOverflow()
        {
            int baseSims = Ragdoll.ActiveSims();
            var held = Enumerable.Range(0, Ragdoll.MAX_SIMS)
                .Select(_ => Ragdoll.Make(Stand, 0, 0, 0, Build, Flat))
                .Where(Ragdoll.AcquireSim)
                .ToList();
            Assert.That(Ragdoll.ActiveSims(), Is.EqualTo(baseSims + Ragdoll.MAX_SIMS));
            var extra = Ragdoll.Make(Stand, 0, 0, 0, Build, Flat);
            Assert.That(Ragdoll.AcquireSim(extra), Is.False);
            Ragdoll.Settle(extra);
            Assert.That(extra.Sleeping, Is.True);
            Assert.That(extra.P[Ragdoll.HEAD * 3 + 1], Is.LessThan(0.5));
            held.ForEach(Ragdoll.ReleaseSim);
            Assert.That(Ragdoll.ActiveSims(), Is.EqualTo(baseSims));
        }
    }

    /// <summary>Dò đất (motionFx.groundProbe). TS gốc import Effects/three nên không sinh vector được: kiểm bằng nghiệm
    /// giải tích.</summary>
    public class CharacterMotionFxTests
    {
        [Test]
        public void GroundProbe_FlatTerrain_NormalUp()
        {
            double Flat(double x, double z) => 2.0;
            double y = MotionFx.GroundProbe(null, Flat, 0.3, 2.0, -0.4, out V3 n);
            Assert.That(y, Is.EqualTo(2.0).Within(1e-12));
            Assert.That(n.X, Is.EqualTo(0).Within(1e-12));
            Assert.That(n.Y, Is.EqualTo(1).Within(1e-12));
            Assert.That(n.Z, Is.EqualTo(0).Within(1e-12));
        }

        [Test]
        public void GroundProbe_SlopeNormalTiltsAgainstSlope()
        {
            double Slope(double x, double z) => 0.3 * x;
            double y = MotionFx.GroundProbe(null, Slope, 0, 0, 0, out V3 n);
            Assert.That(y, Is.EqualTo(0).Within(1e-12));
            double gx = 0.3 * 0.25 - 0.3 * -0.25; // sai phân x ± e, e = 0,25
            double l = Math.Sqrt(gx * gx + 0.5 * 0.5);
            Assert.That(n.X, Is.EqualTo(-gx / l).Within(1e-12));
            Assert.That(n.Y, Is.EqualTo(0.5 / l).Within(1e-12));
            Assert.That(n.Z, Is.EqualTo(0).Within(1e-12));
            Assert.That(Math.Sqrt(n.X * n.X + n.Y * n.Y + n.Z * n.Z), Is.EqualTo(1).Within(1e-12));
        }

        [Test]
        public void GroundProbe_TooFarBelowOrNoTerrain_IsNaN()
        {
            double Far(double x, double z) => 0;
            Assert.That(double.IsNaN(MotionFx.GroundProbe(null, Far, 0, 5, 0, out _)), Is.True);
        }

        [Test]
        public void GroundProbe_RayCast_UsesKneeOriginAndReturnsHit()
        {
            double ox = 0, oy = 0, oz = 0, dy = 0, max = 0;
            RayCast cast = (x, y, z, dx, dyy, dz, m) =>
            {
                ox = x;
                oy = y;
                oz = z;
                dy = dyy;
                max = m;
                return new RayHit(0.5, 0.6, 0.8, 0);
            };
            double got = MotionFx.GroundProbe(cast, (x, z) => 99, 1.0, 2.0, 3.0, out V3 n);
            Assert.That(ox, Is.EqualTo(1.0));
            Assert.That(oy, Is.EqualTo(2.55));
            Assert.That(oz, Is.EqualTo(3.0));
            Assert.That(dy, Is.EqualTo(-1));
            Assert.That(max, Is.EqualTo(1.15));
            Assert.That(got, Is.EqualTo(2.0 + 0.55 - 0.5).Within(1e-12));
            Assert.That(n.Y, Is.EqualTo(0.8));
        }

        [Test]
        public void GroundProbe_RayCastMiss_IsNaN()
        {
            RayCast miss = (x, y, z, dx, dy, dz, m) => null;
            Assert.That(double.IsNaN(MotionFx.GroundProbe(miss, (x, z) => 0, 0, 0, 0, out _)), Is.True);
        }
    }
}
