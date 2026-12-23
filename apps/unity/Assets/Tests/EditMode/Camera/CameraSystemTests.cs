using NUnit.Framework;
using TenTides.CameraSystem;
using TenTides.Core.Protocol;
using TenTides.Settings;
using Unity.Cinemachine;
using UnityEngine;

namespace TenTides.Tests.EditMode.Camera
{
    /// <summary>
    /// Kiểm tra logic chọn camera theo trạng thái, thời gian chuyển mượt, suy giảm rung theo khoảng cách,
    /// tôn trọng cài đặt tắt rung/nhún đầu và cấu hình Cinemachine rig của CameraDirector.
    /// </summary>
    public sealed class CameraSystemTests
    {
        private GameObject _camGo;
        private GameObject _dirGo;
        private GameSettingsData _savedSettings;

        [SetUp]
        public void SetUp()
        {
            _savedSettings = GameSettings.Current;
        }

        [TearDown]
        public void TearDown()
        {
            GameSettings.Set(_savedSettings, save: false, applyToEngine: false);
            if (_dirGo != null) Object.DestroyImmediate(_dirGo);
            if (_camGo != null) Object.DestroyImmediate(_camGo);
        }

        [Test]
        public void SelectMode_RespectsPriorityOrder()
        {
            Assert.AreEqual(CameraMode.Soldier, CameraSelectionLogic.SelectMode(false, false, false, false, false));
            Assert.AreEqual(CameraMode.Vehicle, CameraSelectionLogic.SelectMode(false, false, false, false, true));
            Assert.AreEqual(CameraMode.Naval, CameraSelectionLogic.SelectMode(false, false, false, true, true));
            Assert.AreEqual(CameraMode.Heli, CameraSelectionLogic.SelectMode(false, false, true, true, true));
            Assert.AreEqual(CameraMode.Spectator, CameraSelectionLogic.SelectMode(false, true, true, true, true));
            Assert.AreEqual(CameraMode.Killcam, CameraSelectionLogic.SelectMode(true, true, true, true, true));
        }

        [Test]
        public void ResolveBlendDuration_VehicleTransitionsBlendInExpectedWindow()
        {
            float enterVehicle = CameraSelectionLogic.ResolveBlendDuration(CameraMode.Soldier, CameraMode.Vehicle, 6f);
            float exitVehicle = CameraSelectionLogic.ResolveBlendDuration(CameraMode.Vehicle, CameraMode.Soldier, 6f);
            float enterHeli = CameraSelectionLogic.ResolveBlendDuration(CameraMode.Soldier, CameraMode.Heli, 8f);
            float exitNaval = CameraSelectionLogic.ResolveBlendDuration(CameraMode.Naval, CameraMode.Soldier, 15f);
            float sameMode = CameraSelectionLogic.ResolveBlendDuration(CameraMode.Vehicle, CameraMode.Vehicle, 0f);

            Assert.That(enterVehicle, Is.InRange(0.25f, 0.40f));
            Assert.That(exitVehicle, Is.InRange(0.25f, 0.40f));
            Assert.That(enterHeli, Is.InRange(0.25f, 0.40f));
            Assert.That(exitNaval, Is.InRange(0.25f, 0.40f));
            Assert.AreEqual(0f, sameMode, 1e-5f);
        }

        [Test]
        public void ResolveBlendDuration_DistantRespawnOrKillcamCutsImmediately()
        {
            float nearSpectate = CameraSelectionLogic.ResolveBlendDuration(CameraMode.Killcam, CameraMode.Spectator, 20f);
            float farRespawn = CameraSelectionLogic.ResolveBlendDuration(CameraMode.Spectator, CameraMode.Soldier, 250f);
            float farKillcam = CameraSelectionLogic.ResolveBlendDuration(CameraMode.Vehicle, CameraMode.Killcam, 200f);

            Assert.That(nearSpectate, Is.InRange(0.25f, 0.40f));
            Assert.AreEqual(0f, farRespawn, 1e-5f);
            Assert.AreEqual(0f, farKillcam, 1e-5f);
        }

        [Test]
        public void ExplosionStrength_DecaysWithDistance_AndIgnoresSmokeAndFlash()
        {
            GameSettingsData settings = GameSettingsData.CreateDefault();
            settings.screenShakeDisabled = false;

            float nearFrag = CameraImpulseLogic.ComputeExplosionStrength(BoomMessage.KindValues.Frag, 1f, in settings);
            float midFrag = CameraImpulseLogic.ComputeExplosionStrength(BoomMessage.KindValues.Frag, 15f, in settings);
            float farFrag = CameraImpulseLogic.ComputeExplosionStrength(BoomMessage.KindValues.Frag, 40f, in settings);
            float shellFar = CameraImpulseLogic.ComputeExplosionStrength(BoomMessage.KindValues.Shell, 40f, in settings);
            float smoke = CameraImpulseLogic.ComputeExplosionStrength(BoomMessage.KindValues.Smoke, 1f, in settings);
            float flash = CameraImpulseLogic.ComputeExplosionStrength(BoomMessage.KindValues.Flash, 1f, in settings);

            Assert.Greater(nearFrag, midFrag);
            Assert.Greater(midFrag, 0f);
            Assert.AreEqual(0f, farFrag, 1e-5f);
            Assert.Greater(shellFar, 0f, "Large shell explosions should still shake at 40m");
            Assert.AreEqual(0f, smoke, 1e-5f);
            Assert.AreEqual(0f, flash, 1e-5f);
        }

        [Test]
        public void AllShakeAndHeadBob_MuteWhenScreenShakeDisabled()
        {
            GameSettingsData enabled = GameSettingsData.CreateDefault();
            enabled.screenShakeDisabled = false;
            enabled.headBob = 0.8f;

            GameSettingsData disabled = enabled;
            disabled.screenShakeDisabled = true;

            Assert.Greater(CameraImpulseLogic.ComputeExplosionStrength(BoomMessage.KindValues.Shell, 5f, in enabled), 0f);
            Assert.Greater(CameraImpulseLogic.ComputeTankCannonStrength(0f, true, in enabled), 0f);
            Assert.Greater(CameraImpulseLogic.ComputeMortarFireStrength(0f, true, in enabled), 0f);
            Assert.Greater(CameraImpulseLogic.ComputeHurtStrength(35.0, in enabled), 0f);
            Assert.Greater(CameraImpulseLogic.ComputeHeliImpactStrength(8.0, in enabled), 0f);
            Assert.AreEqual(1f, CameraImpulseLogic.ComputeListenerGain(in enabled, 1f), 1e-5f);
            Assert.Less(CameraImpulseLogic.ComputeListenerGain(in enabled, 8f), 1f);
            Assert.AreEqual(0.8f, GameSettings.GetEffectiveHeadBob(in enabled), 1e-5f);

            Assert.AreEqual(0f, CameraImpulseLogic.ComputeExplosionStrength(BoomMessage.KindValues.Shell, 5f, in disabled), 1e-5f);
            Assert.AreEqual(0f, CameraImpulseLogic.ComputeTankCannonStrength(0f, true, in disabled), 1e-5f);
            Assert.AreEqual(0f, CameraImpulseLogic.ComputeMortarFireStrength(0f, true, in disabled), 1e-5f);
            Assert.AreEqual(0f, CameraImpulseLogic.ComputeHurtStrength(35.0, in disabled), 1e-5f);
            Assert.AreEqual(0f, CameraImpulseLogic.ComputeHeliImpactStrength(8.0, in disabled), 1e-5f);
            Assert.AreEqual(0f, CameraImpulseLogic.ComputeListenerGain(in disabled, 1f), 1e-5f);
            Assert.AreEqual(0f, GameSettings.GetEffectiveHeadBob(in disabled), 1e-5f);
        }

        [Test]
        public void CameraDirector_SwitchesRigs_TogglesDeoccluder_AndRespectsShakeSetting()
        {
            _camGo = new GameObject("TestMainCamera");
            var cam = _camGo.AddComponent<UnityEngine.Camera>();
            cam.fieldOfView = 70f;

            _dirGo = new GameObject("TestCameraDirector");
            var director = _dirGo.AddComponent<CameraDirector>();
            director.SetReferences(cam, null);
            director.EnsureSetup(activateForRuntime: true);

            Assert.IsNotNull(director.Brain);
            Assert.AreEqual(CameraMode.Soldier, director.CurrentMode);

            // Chuyển sang xe: ưu tiên CM_Vehicle, bật CinemachineDeoccluder, blend 0.25–0.4s.
            director.SetRig(CameraMode.Vehicle, new CameraRigPose
            {
                Position = new Vector3(0f, 3.5f, -8.5f),
                LookAt = new Vector3(0f, 2.4f, 0f),
                FollowPivot = new Vector3(0f, 2.4f, 0f),
                FovDeg = 70f,
                ZoomFactor = 1f,
                Deocclude = true,
                DeoccludeMinDistance = 0.5f,
            });
            director.StepCameraDirector();

            Assert.AreEqual(CameraMode.Vehicle, director.CurrentMode);
            CinemachineCamera vehCam = director.GetVirtualCamera(CameraMode.Vehicle);
            Assert.IsNotNull(vehCam);
            Assert.AreEqual(CameraDirector.ActiveRigPriority, vehCam.Priority.Value);
            var deoccluder = vehCam.GetComponent<CinemachineDeoccluder>();
            Assert.IsNotNull(deoccluder);
            Assert.IsTrue(deoccluder.AvoidObstacles.Enabled);
            Assert.That(director.Brain.DefaultBlend.Time, Is.InRange(0.25f, 0.40f));

            // Tắt rung -> listener Gain về 0 và EmitExplosion không phát impulse.
            GameSettingsData s = GameSettingsData.CreateDefault();
            s.screenShakeDisabled = false;
            GameSettings.Set(s, save: false, applyToEngine: false);
            director.StepCameraDirector();
            var listener = vehCam.GetComponent<CinemachineImpulseListener>();
            Assert.AreEqual(1f, listener.Gain, 1e-4f);

            int beforeCount = director.ImpulseCount;
            director.EmitExplosion(Vector3.zero, BoomMessage.KindValues.Frag);
            Assert.AreEqual(beforeCount + 1, director.ImpulseCount);

            s.screenShakeDisabled = true;
            GameSettings.Set(s, save: false, applyToEngine: false);
            director.StepCameraDirector();
            Assert.AreEqual(0f, listener.Gain, 1e-4f);
            director.EmitExplosion(Vector3.zero, BoomMessage.KindValues.Frag);
            Assert.AreEqual(beforeCount + 1, director.ImpulseCount, "Disabled screen shake must block new impulses");

            // Thoát xe -> quay về Soldier với blend mượt.
            director.ClearMode(CameraMode.Vehicle);
            director.StepCameraDirector();
            Assert.AreEqual(CameraMode.Soldier, director.CurrentMode);
            Assert.AreEqual(CameraDirector.InactivePriority, vehCam.Priority.Value);
            Assert.That(director.Brain.DefaultBlend.Time, Is.InRange(0.25f, 0.40f));
        }

        [Test]
        public void HurtJolt_KickScalesWithDamage_HeadIsStrongest_AndMutesWhenShakeDisabled()
        {
            GameSettingsData enabled = GameSettingsData.CreateDefault();
            enabled.screenShakeDisabled = false;
            GameSettingsData disabled = enabled;
            disabled.screenShakeDisabled = true;

            float light = HurtJolt.KickDeg(10.0, false, null, in enabled, out bool lightHead);
            float heavy = HurtJolt.KickDeg(50.0, false, null, in enabled, out _);
            float head = HurtJolt.KickDeg(90.0, false, null, in enabled, out bool isHead);
            Assert.IsFalse(lightHead);
            Assert.IsTrue(isHead);
            Assert.Less(light, heavy);
            Assert.Greater(head, heavy);
            Assert.That(head, Is.InRange(3f, 5f));
            Assert.AreEqual(0f, HurtJolt.KickDeg(90.0, false, null, in disabled, out _));
            Assert.AreEqual(0f, HurtJolt.KickDeg(0.0, false, null, in enabled, out _));
        }

        [Test]
        public void HurtJolt_SnapsThenRecoversWithin300ms_AndKicksAwayFromTheShooter()
        {
            var j = new HurtJolt();
            j.Hit(4f, head: true, side: 1f); // đạn từ bên phải
            float peak = 0f;
            for (int i = 0; i < 6; i++)
            {
                j.Step(0.01f);
                peak = Mathf.Max(peak, Mathf.Abs(j.PitchDeg));
            }

            Assert.Greater(peak, 2f, "the head snaps within ~60 ms");
            Assert.LessOrEqual(peak, HurtJolt.MaxDeg + 1e-3f);
            for (int i = 0; i < 19; i++) j.Step(0.01f); // tổng 0,25 s
            Assert.Less(Mathf.Abs(j.PitchDeg) + Mathf.Abs(j.YawDeg) + Mathf.Abs(j.RollDeg), 0.5f, "recovered by ~0.25 s");
            for (int i = 0; i < 60; i++) j.Step(0.01f);
            Assert.IsTrue(j.IsResting, "fully settled inside a second");

            var left = new HurtJolt();
            var right = new HurtJolt();
            left.Hit(4f, true, -1f);
            right.Hit(4f, true, 1f);
            for (int i = 0; i < 5; i++) { left.Step(0.01f); right.Step(0.01f); }
            Assert.Less(Mathf.Sign(left.YawDeg) * Mathf.Sign(right.YawDeg), 0f, "opposite sides give opposite yaw");
        }
    }
}
