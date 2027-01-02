using NUnit.Framework;
using TenTides.Core.Character;
using TenTides.Core.Combat;
using TenTides.Core.Movement;

namespace TenTides.Core.Tests
{
    public sealed class WoundMoveTests
    {
        private sealed class Flat : IMovementWorld
        {
            public double GroundHeight(double x, double z) => 0;
            public CollisionResult SweepCapsule(V3 d) => new CollisionResult(new V3(d.X, 0, d.Z), true);
            public void SetSnapToGround(bool enabled) { }
            public double RayDistance(V3 o, V3 d, double len) => -1;
        }

        private static (double speed, int jumps) Run(int wounds, bool dragging = false)
        {
            var s = new KinematicState { Pos = new V3(0, LocalKinematics.FEET_OFFSET, 0), Grounded = true };
            var w = new Flat();
            for (int f = 0; f < 240; f++)
            {
                MovementStep.Step(s, new MoveInput
                {
                    RawDt = 1.0 / 60, NowMs = 10000 + f * 16.7, Forward = 1, Shift = true, Space = f == 200,
                    Battle = true, GunSpeed = 1, Stamina = 100, Breath = 100, WaterLevel = -100, Wounds = wounds, Dragging = dragging,
                }, w);
                if (f == 199) break;
            }
            double speed = System.Math.Sqrt(s.Vx * s.Vx + s.Vz * s.Vz);
            MovementStep.Step(s, new MoveInput { RawDt = 1.0 / 60, NowMs = 20000, Space = true, Battle = true, GunSpeed = 1, Stamina = 100, WaterLevel = -100, Wounds = wounds, Dragging = dragging }, w);
            return (speed, s.Jumps);
        }

        [Test]
        public void WoundsScaleSpeedAndBlockSprintJump()
        {
            var healthy = Run(0);
            Assert.AreEqual(LocalKinematics.BATTLE_RUN, healthy.speed, 0.05);
            Assert.AreEqual(1, healthy.jumps);

            var hurt = Run(WoundState.Bits.LegL);
            Assert.AreEqual(LocalKinematics.BATTLE_WALK * WoundState.LegSpeed, hurt.speed, 0.05);
            Assert.AreEqual(1, hurt.jumps);

            var lost = Run(WoundState.Bits.LostLegR);
            Assert.AreEqual(LocalKinematics.BATTLE_WALK * WoundState.LostLegSpeed, lost.speed, 0.05);
            Assert.AreEqual(0, lost.jumps);

            var drag = Run(0, dragging: true);
            Assert.AreEqual(LocalKinematics.BATTLE_WALK * WoundState.DragSpeed, drag.speed, 0.05);
            Assert.AreEqual(0, drag.jumps);
        }

        [Test]
        public void ChronicLimpHoldsUntilCleared()
        {
            var l = new Limp();
            l.SetChronic(-1, 0.75);
            for (int i = 0; i < 200; i++) l.Update(0.1);
            Assert.AreEqual(0.75, l.Severity, 1e-12);
            l.Hit(1, 1.5);
            Assert.AreEqual(-1, l.Side);
            l.SetChronic(0, 0);
            l.Reset();
            Assert.IsFalse(l.Active);
        }

        [Test]
        public void KeyPriorityAndLimbBleeding()
        {
            Assert.AreEqual(WoundAct.AidSelf, WoundActRules.Pick(true, true, true, true));
            Assert.AreEqual(WoundAct.None, WoundActRules.Pick(false, true, true, true));
            Assert.AreEqual(WoundAct.AidMate, WoundActRules.Pick(false, false, true, true));
            Assert.AreEqual(WoundAct.Drag, WoundActRules.Pick(false, false, false, true));

            Assert.IsTrue(WoundActRules.CanFire("ar", 0, false));
            Assert.IsFalse(WoundActRules.CanFire("ar", WoundState.Bits.LostArmR, false));
            Assert.IsFalse(WoundActRules.CanFire("ar", 0, true));
            Assert.IsTrue(WoundActRules.CanFire("pistol", WoundState.Bits.LostArmR, true));

            int bleeding = WoundState.Bits.LostArmL | (2 << WoundState.Bits.BleedShift);
            Assert.IsTrue(WoundActRules.LimbBleeding(bleeding));
            Assert.IsFalse(WoundActRules.LimbBleeding(bleeding | WoundState.Bits.Tourniquet));
            Assert.IsFalse(WoundActRules.LimbBleeding(WoundState.Bits.Torso | (1 << WoundState.Bits.BleedShift)));
        }
    }
}
