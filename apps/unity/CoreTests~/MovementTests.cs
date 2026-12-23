using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text.Json;
using NUnit.Framework;
using TenTides.Core.Movement;

namespace TenTides.Core.Tests
{
    public class MovementTests
    {
        // ---- Đối chiếu với vector TS (scripts/unity/vectors/movement.ts) ----

        private static V3 Vec(JsonElement e) => new V3(e.GetProperty("x").GetDouble(), e.GetProperty("y").GetDouble(), e.GetProperty("z").GetDouble());

        [Test]
        public void IsPlausible_MatchesTsVectors()
        {
            var failures = new List<string>();
            int n = 0;
            foreach (JsonElement c in Vectors.Load("movement.json").GetProperty("isPlausible").EnumerateArray())
            {
                n++;
                JsonElement g = c.GetProperty("ground");
                double e = g.GetProperty("e").GetDouble(), a = g.GetProperty("a").GetDouble(), b = g.GetProperty("b").GetDouble();
                double cc = g.GetProperty("c").GetDouble(), d = g.GetProperty("d").GetDouble();
                Func<double, double, double> ground = (x, z) => e + a * Math.Sin(b * x) + cc * Math.Cos(d * z);
                bool got = PlausibleMove.IsPlausible(
                    Vec(c.GetProperty("from")), Vec(c.GetProperty("to")), c.GetProperty("elapsedMs").GetDouble(),
                    ground, c.GetProperty("half").GetDouble(), c.GetProperty("boost").GetDouble(), c.GetProperty("carry").GetDouble());
                bool want = c.GetProperty("expected").GetBoolean();
                if (got != want) failures.Add($"{c.GetProperty("id").GetString()}: got {got}, want {want}");
            }
            Assert.That(failures, Is.Empty);
            Assert.That(n, Is.GreaterThanOrEqualTo(280));
        }

        [Test]
        public void SanitizeGait_MatchesTsVectors()
        {
            var failures = new List<string>();
            int n = 0;
            foreach (JsonElement c in Vectors.Load("movement.json").GetProperty("sanitizeGait").EnumerateArray())
            {
                n++;
                int got = MoveProtocol.SanitizeGait(c.GetProperty("gait").GetInt32(), c.GetProperty("prone").GetBoolean());
                int want = c.GetProperty("expected").GetInt32();
                if (got != want) failures.Add($"gait={c.GetProperty("gait")} prone={c.GetProperty("prone")}: got {got}, want {want}");
            }
            Assert.That(failures, Is.Empty);
            Assert.That(n, Is.EqualTo(32));
        }

        // Mọi hằng số C# (LocalKinematics, MoveProtocol, PlausibleMove) phải bằng giá trị đọc từ mã TS nguồn.
        [Test]
        public void Constants_MatchTsSource()
        {
            JsonElement constants = Vectors.Load("movement.json").GetProperty("constants");
            var missing = new List<string>();
            var mismatched = new List<string>();
            int checkedCount = 0;
            foreach (Type t in new[] { typeof(LocalKinematics), typeof(MoveProtocol), typeof(PlausibleMove) })
            {
                foreach (FieldInfo f in t.GetFields(BindingFlags.Public | BindingFlags.Static))
                {
                    if (!f.IsLiteral) continue;
                    string key = $"{t.Name}.{f.Name}";
                    if (!constants.TryGetProperty(f.Name, out JsonElement v)) { missing.Add(key); continue; }
                    double want = v.GetDouble();
                    double got = Convert.ToDouble(f.GetRawConstantValue());
                    if (Math.Abs(got - want) > 1e-9) mismatched.Add($"{key}: got {got}, TS {want}");
                    checkedCount++;
                }
            }
            Assert.That(missing, Is.Empty, "hằng số C# không có trong vector");
            Assert.That(mismatched, Is.Empty);
            Assert.That(checkedCount, Is.GreaterThanOrEqualTo(75), "quá ít hằng số được đối chiếu");
        }

        // ---- Kinematic: kiểm tra độ hợp lý (không có đối chiếu TS vì LocalPlayer.tsx không import được) ----

        /// <summary>Đất phẳng ở `Ground`: thân rơi xuống chạm đất thì dừng, có cờ đất và có thể cấu hình vách tia.</summary>
        private sealed class FlatWorld : IMovementWorld
        {
            public double Ground;
            /// <summary>Khoảng cách tia trả về cho mọi tia (-1 là không có vật cản).</summary>
            public double WallAt = -1;
            public V3 Body;
            public bool Snap = true;

            public double GroundHeight(double x, double z) => Ground;

            public CollisionResult SweepCapsule(V3 desired)
            {
                double floor = Ground + LocalKinematics.FEET_OFFSET;
                double dy = desired.Y;
                bool grounded = false;
                if (Body.Y + dy < floor)
                {
                    dy = floor - Body.Y;
                    grounded = true;
                }
                return new CollisionResult(new V3(desired.X, dy, desired.Z), grounded);
            }

            public void SetSnapToGround(bool enabled) => Snap = enabled;

            public double RayDistance(V3 origin, V3 dir, double len) => WallAt >= 0 && WallAt <= len ? WallAt : -1;
        }

        private static KinematicState Standing(double ground = 0)
        {
            return new KinematicState { Pos = new V3(0, ground + LocalKinematics.FEET_OFFSET, 0), Spawn = new V3(0, ground + LocalKinematics.FEET_OFFSET, 0), Grounded = true };
        }

        private static MoveInput Base(double dt = 1.0 / 60) => new MoveInput
        {
            RawDt = dt,
            Strength = 3,
            Stamina = 100,
            Breath = 100,
            GunSpeed = 1,
            AimAtMs = double.NegativeInfinity,
            WaterLevel = 0,
        };

        /// <summary>Chạy một khung: đồng bộ tâm thân với world và tăng đồng hồ `now` (ms).</summary>
        private static StepResult Frame(KinematicState s, FlatWorld w, ref double now, MoveInput inp)
        {
            w.Body = s.Pos;
            inp.NowMs = now;
            StepResult r = MovementStep.Step(s, inp, w);
            now += inp.RawDt * 1000;
            return r;
        }

        private static double Speed(KinematicState s) => Math.Sqrt(s.Vx * s.Vx + s.Vz * s.Vz);

        // ---- W23 mud: bùn/cát lầy ----

        [Test]
        public void SurfaceFactor_ZeroDragIsOne_MudSlowerThanSand_RunSlowerThanWalk()
        {
            Assert.That(MovementStep.SurfaceFactor(0, true), Is.EqualTo(1));
            Assert.That(MovementStep.SurfaceFactor(0, false), Is.EqualTo(1));
            Assert.That(MovementStep.SurfaceFactor(1, true), Is.EqualTo(0.82).Within(1e-9));
            Assert.That(MovementStep.SurfaceFactor(1, false), Is.EqualTo(0.88).Within(1e-9));
            Assert.That(MovementStep.SurfaceFactor(0.45, true), Is.EqualTo(0.919).Within(1e-3));
            Assert.That(MovementStep.SurfaceFactor(0.45, false), Is.EqualTo(0.946).Within(1e-3));
            Assert.That(MovementStep.SurfaceFactor(1, true), Is.LessThan(MovementStep.SurfaceFactor(0.45, true)));
            Assert.That(MovementStep.SurfaceFactor(5, true), Is.EqualTo(0.82).Within(1e-9), "drag chặn ở 1");
        }

        private static double RunDistance(double drag, bool swim = false, bool prone = false)
        {
            KinematicState s = swim ? Standing(-3) : Standing();
            if (swim) s.Pos = new V3(0, -1.2, 0);
            s.Prone = prone;
            var w = new FlatWorld { Ground = swim ? -3 : 0 };
            double now = 0;
            MoveInput inp = Base();
            inp.Forward = 1;
            inp.Shift = !prone;
            inp.Battle = prone; // nằm bò chỉ giữ được trong battle
            inp.GroundDrag = drag;
            double z0 = s.Pos.Z;
            for (int k = 0; k < 120; k++) Frame(s, w, ref now, inp);
            return Math.Abs(s.Pos.Z - z0);
        }

        [Test]
        public void Mud_TwoSecondsOfSprint_IsFifteenToTwentyPercentShorter()
        {
            double hard = RunDistance(0), mud = RunDistance(1);
            double cut = 1 - mud / hard;
            Assert.That(cut, Is.InRange(0.15, 0.20), $"hard={hard} mud={mud}");
        }

        [Test]
        public void Drag_IgnoredWhileSwimmingOrProne()
        {
            Assert.That(RunDistance(1, swim: true), Is.EqualTo(RunDistance(0, swim: true)).Within(1e-9));
            Assert.That(RunDistance(1, prone: true), Is.EqualTo(RunDistance(0, prone: true)).Within(1e-9));
        }

        [Test]
        public void Mud_JumpIsAboutTenPercentLower()
        {
            double Jump(double drag)
            {
                KinematicState s = Standing();
                var w = new FlatWorld();
                double now = 0;
                MoveInput inp = Base();
                inp.Battle = true;
                inp.Space = true;
                inp.GroundDrag = drag;
                Frame(s, w, ref now, inp);
                return s.Vy;
            }
            double hard = Jump(0), mud = Jump(1);
            Assert.That(hard, Is.GreaterThan(0));
            Assert.That(mud / hard, Is.EqualTo(0.9).Within(0.02));
        }

        [Test]
        public void Sprint_ReachesMaxRunSpeed()
        {
            KinematicState s = Standing();
            var w = new FlatWorld();
            double now = 0;
            MoveInput inp = Base();
            inp.Forward = 1;
            inp.Shift = true;
            for (int k = 0; k < 180; k++) Frame(s, w, ref now, inp);
            Assert.That(Speed(s), Is.EqualTo(MoveProtocol.MAX_RUN_SPEED).Within(1e-6));
        }

        [Test]
        public void Walk_ReachesWalkSpeed_AndIsSlowerThanSprint()
        {
            KinematicState s = Standing();
            var w = new FlatWorld();
            double now = 0;
            MoveInput inp = Base();
            inp.Forward = 1;
            for (int k = 0; k < 180; k++) Frame(s, w, ref now, inp);
            Assert.That(Speed(s), Is.EqualTo(LocalKinematics.WALK_SPEED).Within(1e-6));
            Assert.That(LocalKinematics.WALK_SPEED, Is.LessThan(MoveProtocol.MAX_RUN_SPEED));
        }

        [Test]
        public void Battle_StanceSpeeds_Order()
        {
            // Battle: sấp < ngồi xổm < đi bộ; ngắm thì chậm hơn (×0,68).
            double Run(bool crouch, bool prone, bool aim)
            {
                KinematicState s = Standing();
                s.Crouching = crouch;
                s.Prone = prone;
                var w = new FlatWorld();
                double now = 0;
                MoveInput inp = Base();
                inp.Battle = true;
                inp.Forward = 1;
                inp.Aiming = aim;
                for (int k = 0; k < 180; k++) Frame(s, w, ref now, inp);
                return Speed(s);
            }

            double walk = Run(false, false, false);
            double crouchSpeed = Run(true, false, false);
            double prone = Run(false, true, false);
            double aimWalk = Run(false, false, true);
            Assert.That(walk, Is.EqualTo(LocalKinematics.BATTLE_WALK).Within(1e-6));
            Assert.That(crouchSpeed, Is.EqualTo(LocalKinematics.BATTLE_CROUCH).Within(1e-6));
            Assert.That(crouchSpeed, Is.LessThan(walk));
            Assert.That(prone, Is.EqualTo(LocalKinematics.PRONE_SPEED).Within(1e-6));
            Assert.That(prone, Is.LessThan(crouchSpeed));
            Assert.That(aimWalk, Is.EqualTo(LocalKinematics.BATTLE_WALK * 0.68).Within(1e-6));
        }

        [Test]
        public void Jump_ApexMatchesGravityAndJumpSpeed()
        {
            // Nửa vận tốc nhảy bình phương chia 2g: 8²/(2·25) = 1,28 m. dt nhỏ để sai số Euler nhỏ.
            KinematicState s = Standing();
            var w = new FlatWorld();
            double now = 0;
            double dt = 1.0 / 600;
            double apex = double.NegativeInfinity;
            for (int k = 0; k < 500; k++)
            {
                MoveInput inp = Base(dt);
                inp.Space = k == 0;
                Frame(s, w, ref now, inp);
                apex = Math.Max(apex, s.Pos.Y - LocalKinematics.FEET_OFFSET);
            }
            double expected = LocalKinematics.JUMP_SPEED * LocalKinematics.JUMP_SPEED / (2 * LocalKinematics.GRAVITY);
            Assert.That(apex, Is.EqualTo(expected).Within(0.01));
            Assert.That(s.Grounded, Is.True, "phải tiếp đất sau cú nhảy");
        }

        [Test]
        public void Fall_SpeedIsCappedAtMaxFall()
        {
            KinematicState s = Standing(-1000);
            s.Pos = new V3(0, 100, 0);
            s.Grounded = false;
            var w = new FlatWorld { Ground = -1000 };
            double now = 0;
            MoveInput fall = Base();
            fall.WaterLevel = -2000; // mực nước dưới đáy: không bị coi là bơi
            for (int k = 0; k < 200; k++) Frame(s, w, ref now, fall);
            Assert.That(s.Vy, Is.EqualTo(-LocalKinematics.MAX_FALL));
        }

        [Test]
        public void Swim_EntersWhenDeepBelowWater()
        {
            KinematicState s = Standing(-3);
            s.Pos = new V3(0, -1.2, 0); // chân ở -2,1: dưới mặt nước 2,1 m
            var w = new FlatWorld { Ground = -3 };
            double now = 0;
            Frame(s, w, ref now, Base());
            Assert.That(s.Swimming, Is.True);
            Assert.That(w.Snap, Is.False, "bơi thì tắt bám đất");
        }

        [Test]
        public void Dive_SpeedFromSprintMomentum_AndProneAndSwapTime()
        {
            KinematicState s = Standing();
            var w = new FlatWorld();
            double now = 0;
            MoveInput run = Base();
            run.Battle = true;
            run.Forward = 1;
            run.Shift = true;
            for (int k = 0; k < 60; k++) Frame(s, w, ref now, run);
            double before = Speed(s);
            Assert.That(before, Is.GreaterThan(LocalKinematics.BATTLE_WALK + 0.5), "phải đang chạy nước rút để lao người");

            // Đà lao = min(TOP_SPEED, tốc độ trước khung bấm Z × DIVE_BOOST) (LocalPlayer.tsx:553).
            MoveInput z = run;
            z.ZKeyDown = true;
            Frame(s, w, ref now, z);
            Assert.That(s.Dive, Is.Not.Null);
            Assert.That(s.Prone, Is.True);
            Assert.That(s.SwapDur, Is.EqualTo(LocalKinematics.DIVE_TIME));
            Assert.That(s.Dive.Speed, Is.EqualTo(Math.Min(LocalKinematics.TOP_SPEED, before * LocalKinematics.DIVE_BOOST)).Within(1e-9));
        }

        [Test]
        public void Slide_UsesBoostedSpeedThenDecaysToStop()
        {
            KinematicState s = Standing();
            var w = new FlatWorld();
            double now = 0;
            MoveInput run = Base();
            run.Forward = 1;
            run.Shift = true;
            for (int k = 0; k < 120; k++) Frame(s, w, ref now, run);
            MoveInput slide = run;
            slide.CKeyDown = true;
            Frame(s, w, ref now, slide);
            Assert.That(s.Slide, Is.Not.Null);
            // Tốc độ chạy 16 nhân 1,25 là 20 m/s (LocalPlayer.tsx:669), trừ ma sát của chính khung đó (:714).
            double friction = LocalKinematics.SLIDE_FRICTION * (1.0 / 60);
            Assert.That(s.Slide.Speed, Is.EqualTo(MoveProtocol.MAX_RUN_SPEED * LocalKinematics.SLIDE_BOOST - friction).Within(1e-6));

            // Trượt chậm dần, hết đà thì dừng hẳn (ngưỡng SLIDE_END_SPEED).
            MoveInput none = Base();
            for (int k = 0; k < 180 && s.Slide != null; k++) Frame(s, w, ref now, none);
            Assert.That(s.Slide, Is.Null, "trượt phải dừng sau vài giây");
        }

        [Test]
        public void Lean_ShrinksAgainstWall()
        {
            KinematicState s = Standing();
            var w = new FlatWorld { WallAt = 0.3 };
            double now = 0;
            MoveInput inp = Base();
            inp.Battle = true;
            inp.LeanRight = true;
            StepResult r = Frame(s, w, ref now, inp);
            // Tường cách 0,3 m: chỗ nghiêng còn (0,3 − 0,22)/0,4 = 0,2 (LocalPlayer.tsx:962-964).
            Assert.That(s.LeanRoom, Is.EqualTo(0.2).Within(1e-9));
            for (int k = 0; k < 60; k++) r = Frame(s, w, ref now, inp);
            // Nghiêng sát tường: 0,2² × (3 − 2·0,2) = 0,104, gửi làm tròn 1/8 là 0,125.
            Assert.That(r.Msg.Lean, Is.EqualTo(0.125).Within(1e-9));
        }

        [Test]
        public void Gait_ReportsSlideAndAirborne()
        {
            KinematicState s = Standing();
            var w = new FlatWorld();
            double now = 0;
            MoveInput run = Base();
            run.Battle = true;
            run.Forward = 1;
            run.Shift = true;
            for (int k = 0; k < 60; k++) Frame(s, w, ref now, run);
            MoveInput slide = run;
            slide.CKeyDown = true;
            StepResult r = Frame(s, w, ref now, slide);
            Assert.That(s.Slide, Is.Not.Null);
            Assert.That(r.Msg.Gait, Is.EqualTo(MoveProtocol.GAIT_SLIDE));

            // Nhảy từ đứng yên: đang bay thì có bit trên không.
            KinematicState j = Standing();
            var wj = new FlatWorld();
            double now2 = 0;
            MoveInput jump = Base();
            jump.Battle = true;
            jump.Space = true;
            StepResult rj = Frame(j, wj, ref now2, jump);
            Assert.That(rj.Msg.Gait & MoveProtocol.GAIT_AIR, Is.EqualTo(MoveProtocol.GAIT_AIR));
        }

        [Test]
        public void Vault_DoesNotStartWithoutObstacle_JumpsInstead()
        {
            KinematicState s = Standing();
            var w = new FlatWorld(); // không có vật cản: tia không trúng gì
            double now = 0;
            MoveInput inp = Base();
            inp.Battle = true;
            inp.Space = true;
            Frame(s, w, ref now, inp);
            Assert.That(s.Vault, Is.Null);
            Assert.That(s.Jumps, Is.EqualTo(1));
        }

        [Test]
        public void KnockBack_DecaysToZero()
        {
            KinematicState s = Standing();
            s.KnockVx = 10;
            var w = new FlatWorld();
            double now = 0;
            for (int k = 0; k < 60; k++) Frame(s, w, ref now, Base());
            Assert.That(s.KnockVx, Is.EqualTo(0));
        }

        [Test]
        public void Sprint_OutputPassesServerCheck()
        {
            // Gói move của mình khi chạy hết tốc độ phải được server nhận (cùng isPlausibleMove).
            KinematicState s = Standing();
            var w = new FlatWorld();
            double now = 0;
            V3 prev = s.Pos;
            double prevTime = 0;
            int sends = 0;
            MoveInput inp = Base();
            inp.Forward = 1;
            inp.Shift = true;
            for (int k = 0; k < 180; k++)
            {
                StepResult r = Frame(s, w, ref now, inp);
                if (!r.Send) continue;
                sends++;
                bool ok = PlausibleMove.IsPlausible(prev, new V3(r.Msg.X, r.Msg.Y, r.Msg.Z), now - prevTime, (_, __) => 0, PlausibleMove.MAP_HALF_SIZE, 1, 0);
                Assert.That(ok, Is.True, $"gói gửi lúc {now} ms bị server từ chối");
                prev = new V3(r.Msg.X, r.Msg.Y, r.Msg.Z);
                prevTime = now;
            }
            Assert.That(sends, Is.GreaterThanOrEqualTo(35));
        }
    }
}
