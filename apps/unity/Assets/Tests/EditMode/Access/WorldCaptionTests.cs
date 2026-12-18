using NUnit.Framework;
using TenTides.UI;
using TenTides.Weapons;
using UnityEngine;

namespace TenTides.Tests.EditMode.Access
{
    /// <summary>Kiểm thử điều kiện phụ đề bước chân, phương tiện và trực thăng (U4-ACCESS).</summary>
    public class WorldCaptionTests
    {
        [TearDown]
        public void TearDown()
        {
            SoundCaptionBus.CaptionsEnabled = false;
            SoundCaptionBus.DirectionEnabled = false;
            SoundCaptionBus.Reset();
        }

        [Test]
        public void FootstepAudible_MovingEnemyWithinRange_IsTrue()
        {
            Assert.IsTrue(WeaponController.FootstepAudible(
                alive: true, isMe: false, inVehicle: false, moving: true, crouching: false, prone: false, distance: 10f));
        }

        [Test]
        public void FootstepAudible_OutOfRange_IsFalse()
        {
            Assert.IsFalse(WeaponController.FootstepAudible(
                alive: true, isMe: false, inVehicle: false, moving: true, crouching: false, prone: false, distance: 40f));
        }

        [Test]
        public void FootstepAudible_CrouchingOrProne_IsFalse()
        {
            Assert.IsFalse(WeaponController.FootstepAudible(
                alive: true, isMe: false, inVehicle: false, moving: true, crouching: true, prone: false, distance: 10f));
            Assert.IsFalse(WeaponController.FootstepAudible(
                alive: true, isMe: false, inVehicle: false, moving: true, crouching: false, prone: true, distance: 10f));
        }

        [Test]
        public void FootstepAudible_InVehicleDeadMeOrStandingStill_IsFalse()
        {
            Assert.IsFalse(WeaponController.FootstepAudible(
                alive: true, isMe: false, inVehicle: true, moving: true, crouching: false, prone: false, distance: 10f));
            Assert.IsFalse(WeaponController.FootstepAudible(
                alive: false, isMe: false, inVehicle: false, moving: true, crouching: false, prone: false, distance: 10f));
            Assert.IsFalse(WeaponController.FootstepAudible(
                alive: true, isMe: true, inVehicle: false, moving: true, crouching: false, prone: false, distance: 10f));
            Assert.IsFalse(WeaponController.FootstepAudible(
                alive: true, isMe: false, inVehicle: false, moving: false, crouching: false, prone: false, distance: 10f));
        }

        [Test]
        public void VehicleAudible_GroundVehicleAndHeliRanges()
        {
            Assert.IsTrue(WeaponController.VehicleAudible(running: true, mine: false, heli: false, distance: 100f));
            Assert.IsFalse(WeaponController.VehicleAudible(running: true, mine: false, heli: false, distance: 200f));
            Assert.IsTrue(WeaponController.VehicleAudible(running: true, mine: false, heli: true, distance: 200f));
            Assert.IsFalse(WeaponController.VehicleAudible(running: true, mine: false, heli: true, distance: 300f));
        }

        [Test]
        public void VehicleAudible_MineOrNotRunning_IsFalse()
        {
            Assert.IsFalse(WeaponController.VehicleAudible(running: true, mine: true, heli: false, distance: 10f));
            Assert.IsFalse(WeaponController.VehicleAudible(running: false, mine: false, heli: false, distance: 10f));
        }

        [Test]
        public void Bus_ReceivesFootstepsLine_WhenCaptionsEnabled()
        {
            SoundCaptionBus.Clock = () => 1.0;
            SoundCaptionBus.CaptionsEnabled = true;
            SoundCaptionBus.SetListener(Vector3.zero, 0f);

            Vector3 stepPos = new Vector3(0f, 0f, 10f);
            float dist = Vector3.Distance(stepPos, SoundCaptionBus.ListenerPosition);
            if (WeaponController.FootstepAudible(true, false, false, true, false, false, dist))
            {
                SoundCaptionBus.Report(SoundCaptionKind.Footsteps, stepPos);
            }

            Assert.AreEqual(1, SoundCaptionBus.Captions.Lines.Count);
            Assert.AreEqual(SoundCaptionKind.Footsteps, SoundCaptionBus.Captions.Lines[0].Kind);
            Assert.AreEqual(10f, SoundCaptionBus.Captions.Lines[0].Distance, 1e-3f);
        }

        [Test]
        public void Sustain_KeepsOneLineWithoutCounting_WhileReportStillCounts()
        {
            double now = 1.0;
            SoundCaptionBus.Clock = () => now;
            SoundCaptionBus.CaptionsEnabled = true;
            SoundCaptionBus.SetListener(Vector3.zero, 0f);

            for (int i = 0; i < 10; i++)
            {
                SoundCaptionBus.Sustain(SoundCaptionKind.Vehicle, new Vector3(40f + i, 0f, 0f), caption: true);
                now += 0.8;
            }

            Assert.AreEqual(1, SoundCaptionBus.Captions.Lines.Count);
            Assert.AreEqual(1, SoundCaptionBus.Captions.Lines[0].Count, "continuous sound must not grow ×N");
            Assert.AreEqual(49f, SoundCaptionBus.Captions.Lines[0].Distance, 1e-3f);

            SoundCaptionBus.Report(SoundCaptionKind.Explosion, new Vector3(5f, 0f, 0f));
            SoundCaptionBus.Report(SoundCaptionKind.Explosion, new Vector3(5f, 0f, 0f));
            int boom = -1;
            for (int i = 0; i < SoundCaptionBus.Captions.Lines.Count; i++)
                if (SoundCaptionBus.Captions.Lines[i].Kind == SoundCaptionKind.Explosion) boom = i;
            Assert.GreaterOrEqual(boom, 0);
            Assert.AreEqual(2, SoundCaptionBus.Captions.Lines[boom].Count);
        }

        [Test]
        public void Sustain_DirectionOnly_AddsNoCaptionLine()
        {
            SoundCaptionBus.Clock = () => 1.0;
            SoundCaptionBus.CaptionsEnabled = true;
            SoundCaptionBus.SetListener(Vector3.zero, 0f);
            SoundCaptionBus.Sustain(SoundCaptionKind.Footsteps, new Vector3(3f, 0f, 0f), caption: false);
            Assert.AreEqual(0, SoundCaptionBus.Captions.Lines.Count);
        }
    }
}
