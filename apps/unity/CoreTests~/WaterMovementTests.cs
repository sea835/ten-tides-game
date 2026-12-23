using System;
using NUnit.Framework;
using TenTides.Core.Movement;

namespace TenTides.Core.Tests
{
    /// <summary>Bơi/lội: tự trèo lên bờ đứng, thôi bơi khi đứng trên sàn, chậm khi lội (W23 water).</summary>
    public class WaterMovementTests
    {
        /// <summary>
        /// Mặt nước y = 0, vực sâu −3 ở x &lt; 0. Từ x ≥ 0 là bục đặc cao `Top` (vách đứng ở x = 0); `GroundAfter` là độ cao địa hình
        /// báo cho GroundHeight bên bục (bờ đất: = Top; sàn cầu trên vực: vẫn −3).
        /// </summary>
        private sealed class LedgeWorld : IMovementWorld
        {
            public double Top;
            public double GroundAfter;
            public V3 Body;
            private const double Deep = -3;

            public double GroundHeight(double x, double z) => x >= 0 ? GroundAfter : Deep;

            public CollisionResult SweepCapsule(V3 desired)
            {
                double r = LocalKinematics.CAPSULE_RADIUS;
                double feet = Body.Y - LocalKinematics.FEET_OFFSET;
                double dx = desired.X;
                if (Body.X + dx + r > 0 && feet < Top - 0.05) dx = Math.Min(dx, Math.Max(0, -r - Body.X));
                double nx = Body.X + dx;
                double floor = (nx > 0 ? Top : Deep) + LocalKinematics.FEET_OFFSET;
                double dy = desired.Y;
                bool grounded = false;
                if (Body.Y + dy < floor)
                {
                    dy = floor - Body.Y;
                    grounded = true;
                }
                return new CollisionResult(new V3(dx, dy, desired.Z), grounded);
            }

            public void SetSnapToGround(bool enabled) { }

            public double RayDistance(V3 origin, V3 dir, double len)
            {
                if (Math.Abs(dir.Y) < 1e-9)
                {
                    if (origin.Y > Top) return -1;
                    if (origin.X >= 0) return 0;
                    if (dir.X <= 1e-9) return -1;
                    double t = -origin.X / dir.X;
                    return t <= len ? t : -1;
                }
                if (dir.Y < 0 && origin.X >= 0 && origin.Y > Top)
                {
                    double t = origin.Y - Top;
                    return t <= len ? t : -1;
                }
                return -1;
            }
        }

        private static KinematicState Swimmer(double x)
        {
            double y = -1.3 + LocalKinematics.FEET_OFFSET;
            return new KinematicState { Pos = new V3(x, y, 0), Spawn = new V3(x, y, 0) };
        }

        private static void Run(KinematicState s, LedgeWorld w, int frames, bool space = false)
        {
            double now = 1000;
            for (int f = 0; f < frames; f++)
            {
                w.Body = s.Pos;
                var input = new MoveInput
                {
                    RawDt = 1.0 / 60, NowMs = now, Battle = true, Strength = 3, Stamina = 100, Breath = 100, GunSpeed = 1,
                    AimAtMs = double.NegativeInfinity, WaterLevel = 0, Forward = 1,
                    LookYaw = -Math.PI / 2, ViewYaw = -Math.PI / 2, // web +x
                    Space = space && f == 20,
                };
                MovementStep.Step(s, input, w);
                now += 1000.0 / 60;
            }
        }

        // Nguyên nhân 1: bờ đứng/bục cao hơn mặt nước thì bơi tới đâu cũng chỉ trượt dọc vách (Vy bị chặn ở mặt nước) → kẹt vĩnh viễn.
        [Test]
        public void Swim_AgainstSheerBank_MantlesOntoIt()
        {
            var w = new LedgeWorld { Top = 0.9, GroundAfter = 0.9 };
            KinematicState s = Swimmer(-4);
            Run(s, w, 60 * 6);
            Assert.That(s.Pos.X, Is.GreaterThan(0.2), $"kẹt dưới vách ở x={s.Pos.X:F2}");
            Assert.That(s.Pos.Y - LocalKinematics.FEET_OFFSET, Is.EqualTo(0.9).Within(0.2), "phải đứng trên bờ");
            Assert.That(s.Swimming, Is.False);
        }

        [Test]
        public void Swim_PressSpaceAtBank_HeavesOutImmediately()
        {
            var w = new LedgeWorld { Top = 0.5, GroundAfter = 0.5 };
            KinematicState s = Swimmer(-1.0);
            Run(s, w, 60 * 3, space: true);
            Assert.That(s.Pos.X, Is.GreaterThan(0.2));
        }

        // Nguyên nhân 2: đứng trên sàn cầu/bục dưới có vực sâu, địa hình vẫn báo sâu → cờ bơi không tắt, đi như bơi, tư thế bơi trên cạn.
        [Test]
        public void StandingOnDeckOverDeepWater_StopsSwimming()
        {
            var w = new LedgeWorld { Top = 0.2, GroundAfter = -3 };
            KinematicState s = Swimmer(-4);
            Run(s, w, 60 * 6);
            Assert.That(s.Pos.X, Is.GreaterThan(0.2), $"kẹt ở x={s.Pos.X:F2}");
            Assert.That(s.Swimming, Is.False, "đứng trên sàn thì không còn bơi");
        }

        // Vách quá cao (> 1,4 m trên mặt nước): không trèo được, ở yên chứ không bay lên.
        [Test]
        public void Swim_AgainstTallWall_DoesNotMantle()
        {
            var w = new LedgeWorld { Top = 3.0, GroundAfter = 3.0 };
            KinematicState s = Swimmer(-4);
            Run(s, w, 60 * 6);
            Assert.That(s.Pos.X, Is.LessThan(0));
            Assert.That(s.Swimming, Is.True);
        }

        // Lội: ngập gối ~85 %, thắt lưng ~65 %.
        [TestCase(0.0, 1.0)]
        [TestCase(0.3, 1.0)]
        [TestCase(0.5, 0.85)]
        [TestCase(0.95, 0.65)]
        [TestCase(1.3, 0.65)]
        public void WadeFactor_KneeAndWaist(double submerge, double want)
        {
            Assert.That(MovementStep.WadeFactor(submerge), Is.EqualTo(want).Within(1e-9));
        }

        [Test]
        public void Wading_IsSlowerThanDryLand()
        {
            double dry = Distance(ground: 0.0);
            double wet = Distance(ground: -0.95);
            Assert.That(wet, Is.LessThan(dry * 0.75), $"khô {dry:F1} m, lội thắt lưng {wet:F1} m");
        }

        private sealed class Flat : IMovementWorld
        {
            public double Ground;
            public V3 Body;
            public double GroundHeight(double x, double z) => Ground;
            public CollisionResult SweepCapsule(V3 d)
            {
                double floor = Ground + LocalKinematics.FEET_OFFSET;
                double dy = d.Y;
                bool g = false;
                if (Body.Y + dy < floor) { dy = floor - Body.Y; g = true; }
                return new CollisionResult(new V3(d.X, dy, d.Z), g);
            }
            public void SetSnapToGround(bool enabled) { }
            public double RayDistance(V3 o, V3 d, double len) => -1;
        }

        private static double Distance(double ground)
        {
            var w = new Flat { Ground = ground };
            double y = ground + LocalKinematics.FEET_OFFSET;
            var s = new KinematicState { Pos = new V3(0, y, 0), Spawn = new V3(0, y, 0), Grounded = true };
            double now = 1000;
            for (int f = 0; f < 120; f++)
            {
                w.Body = s.Pos;
                MovementStep.Step(s, new MoveInput
                {
                    RawDt = 1.0 / 60, NowMs = now, Battle = true, Strength = 3, Stamina = 100, Breath = 100, GunSpeed = 1,
                    AimAtMs = double.NegativeInfinity, WaterLevel = 0, Forward = 1, LookYaw = Math.PI, ViewYaw = Math.PI,
                }, w);
                now += 1000.0 / 60;
            }
            return Math.Abs(s.Pos.Z);
        }
    }
}
