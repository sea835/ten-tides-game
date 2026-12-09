using NUnit.Framework;
using TenTides.CameraSystem;
using TenTides.Settings;
using TenTides.UI.Settings;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UIElements;

namespace TenTides.Tests.EditMode.Feel
{
    /// <summary>
    /// Hậu kỳ phản hồi (B-VIS-7) bằng URP Volume, rung vai ở CameraDirector (B-GUN-5) và mục cài đặt.
    /// Điều quan trọng nhất: hiệu ứng tắt thì Volume bị vô hiệu (URP không dựng pass nào).
    /// </summary>
    public sealed class FeelPostFxTests
    {
        private const float Dt = 1f / 60f;

        private GameObject _camGo;
        private GameObject _overlayGo;
        private GameObject _fxGo;
        private GameObject _dirGo;
        private FeelPostFx _fx;
        private Camera _cam;
        private GameSettingsData _saved;
        private float _now;

        private bool _hadMainKey;
        private string _mainKeyJson;

        [SetUp]
        public void SetUp()
        {
            _saved = GameSettings.Current;
            _hadMainKey = PlayerPrefs.HasKey(GameSettings.PlayerPrefsKey);
            _mainKeyJson = _hadMainKey ? PlayerPrefs.GetString(GameSettings.PlayerPrefsKey) : null;
            FeelBus.Reset();
            _now = 100f;
        }

        [TearDown]
        public void TearDown()
        {
            _fx?.ReleaseResources();
            if (_fxGo != null) Object.DestroyImmediate(_fxGo);
            if (_overlayGo != null) Object.DestroyImmediate(_overlayGo);
            if (_camGo != null) Object.DestroyImmediate(_camGo);
            if (_dirGo != null) Object.DestroyImmediate(_dirGo);
            GameSettings.Set(_saved, save: false, applyToEngine: false);
            if (_hadMainKey) PlayerPrefs.SetString(GameSettings.PlayerPrefsKey, _mainKeyJson);
            else PlayerPrefs.DeleteKey(GameSettings.PlayerPrefsKey);
            FeelBus.Reset();
        }

        private void Make(bool overlay = false)
        {
            _camGo = new GameObject("FeelTestCam");
            _cam = _camGo.AddComponent<Camera>();
            if (overlay)
            {
                _overlayGo = new GameObject("FeelTestOverlay");
                _overlayGo.transform.SetParent(_camGo.transform, false);
                var oc = _overlayGo.AddComponent<Camera>();
                oc.farClipPlane = 5f;
                oc.GetUniversalAdditionalCameraData().renderType = CameraRenderType.Overlay;
                _cam.GetUniversalAdditionalCameraData().cameraStack.Add(oc);
            }

            _fxGo = new GameObject("FeelTestFx");
            _fx = _fxGo.AddComponent<FeelPostFx>();
        }

        private void Pump(in GameSettingsData s, int frames, float dt = Dt)
        {
            for (int i = 0; i < frames; i++)
            {
                _now += dt;
                FeelBus.PlayerStamp = _now;
                FeelBus.WeaponStamp = _now;
                _fx.Step(dt, _now, in s, _cam);
            }
        }

        private static GameSettingsData Def() => GameSettingsData.CreateDefault();

        // ------------------------------------------------------------------ không tốn GPU khi nằm yên

        [Test]
        public void HealthyAndIdle_NoVolumeIsEnabled()
        {
            Make();
            FeelBus.Hp = 100f;
            FeelBus.MaxHp = 100f;
            GameSettingsData s = Def();
            Pump(in s, 30);
            Assert.AreEqual(0, _fx.ActiveVolumeCount, "khoẻ, đứng yên, không ngắm: không Volume nào bật");
        }

        [Test]
        public void VolumesAreGlobal_OnLayerZero_WithPriorityAboveTheDefaultOnes()
        {
            Make();
            GameSettingsData s = Def();
            Pump(in s, 2);
            foreach (var v in new[] { _fx.HurtVolume, _fx.ChromaticVolume, _fx.MotionBlurVolume, _fx.DofVolume })
            {
                Assert.IsNotNull(v);
                Assert.IsTrue(v.isGlobal);
                Assert.AreEqual(0, v.gameObject.layer, "camera chỉ nhận Volume ở layer 0 (volumeLayerMask = 1)");
                Assert.Greater(v.priority, 0f, "cao hơn Volume 'war-drab' (ưu tiên 0)");
            }
        }

        // ------------------------------------------------------------------ bị thương

        [Test]
        public void LowHealth_TurnsOnTheHurtVolume_WithVignetteAndDesaturation()
        {
            Make();
            FeelBus.Hp = 15f;
            FeelBus.MaxHp = 100f;
            GameSettingsData s = Def();
            Pump(in s, 60);
            Assert.IsTrue(_fx.HurtVolume.enabled);
            Assert.Greater(_fx.HurtVolume.weight, 0.9f, "máu 15%: đầy");
            Assert.IsTrue(_fx.VignetteComponent.intensity.overrideState);
            Assert.Greater(_fx.VignetteComponent.intensity.value, 0.3f);
            Assert.Less(_fx.ColorAdjustmentsComponent.saturation.value, -30f, "mất màu");
            Assert.IsTrue(_fx.VignetteComponent.color.value.r > _fx.VignetteComponent.color.value.g, "viền máu: thiên đỏ");
        }

        [Test]
        public void HurtSwitchOff_OrAmountZero_KeepsTheVolumeOffEvenAtOneHp()
        {
            Make();
            FeelBus.Hp = 1f;
            FeelBus.MaxHp = 100f;
            GameSettingsData off = Def();
            off.feelHurt = false;
            Pump(in off, 60);
            Assert.IsFalse(_fx.HurtVolume.enabled);

            GameSettingsData zero = Def();
            zero.feelHurtAmount = 0f;
            Pump(in zero, 60);
            Assert.IsFalse(_fx.HurtVolume.enabled);

            // Máu 1% còn rỉ chút chromatic (công tắc riêng); tắt nốt thì không Volume nào bật.
            zero.feelChromatic = false;
            Pump(in zero, 120);
            Assert.AreEqual(0, _fx.ActiveVolumeCount);
        }

        [Test]
        public void HurtAmount_ScalesTheWeight()
        {
            Make();
            FeelBus.Hp = 35f; // mức ~0,5
            FeelBus.MaxHp = 100f;
            GameSettingsData half = Def();
            half.feelHurtAmount = 0.5f;
            Pump(in half, 90);
            float w = _fx.HurtVolume.weight;
            GameSettingsData full = Def();
            Pump(in full, 90);
            Assert.Greater(_fx.HurtVolume.weight, w + 0.1f);
        }

        [Test]
        public void StaleHealthData_IsIgnored()
        {
            Make();
            FeelBus.Hp = 5f;
            FeelBus.MaxHp = 100f;
            GameSettingsData s = Def();
            Pump(in s, 20);
            Assert.IsTrue(_fx.HurtVolume.enabled);

            // Hệ ghi máu ngừng cập nhật (đổi cảnh, vào sảnh): sau 0,5 s hiệu ứng phải tự tắt.
            for (int i = 0; i < 240; i++)
            {
                _now += Dt;
                FeelBus.WeaponStamp = _now;
                _fx.Step(Dt, _now, in s, _cam);
            }

            Assert.IsFalse(_fx.HurtVolume.enabled);
        }

        [Test]
        public void Dead_DesaturatesWithoutBlackingOut()
        {
            Make();
            FeelBus.Hp = 0f;
            FeelBus.MaxHp = 100f;
            FeelBus.Alive = false;
            GameSettingsData s = Def();
            Pump(in s, 90);
            Assert.That(_fx.Current.Hurt, Is.InRange(0.7f, 0.9f));
        }

        // ------------------------------------------------------------------ chromatic

        [Test]
        public void Hit_FlashesChromatic_ThenFadesAway()
        {
            Make();
            FeelBus.Hp = 100f;
            FeelBus.MaxHp = 100f;
            GameSettingsData s = Def();
            Pump(in s, 5);
            Assert.IsFalse(_fx.ChromaticVolume.enabled);

            FeelBus.NotifyPulse(FeelMath.PulseFromDamage(40));
            Pump(in s, 1);
            Assert.IsTrue(_fx.ChromaticVolume.enabled, "trúng đạn: bật ngay");
            Assert.Greater(_fx.ChromaticVolume.weight, 0.2f);

            Pump(in s, 150);
            Assert.IsFalse(_fx.ChromaticVolume.enabled, "sau ~2,5 s tan hết");
        }

        [Test]
        public void Stun_HoldsChromaticOn_AndSwitchOffBlocksIt()
        {
            Make();
            FeelBus.Hp = 100f;
            FeelBus.MaxHp = 100f;
            FeelBus.Stun01 = 1f;
            GameSettingsData s = Def();
            Pump(in s, 60);
            Assert.IsTrue(_fx.ChromaticVolume.enabled);

            GameSettingsData off = s;
            off.feelChromatic = false;
            Pump(in off, 60);
            Assert.IsFalse(_fx.ChromaticVolume.enabled);
        }

        // ------------------------------------------------------------------ motion blur

        private void Turn(float degPerFrame, int frames, in GameSettingsData s, bool onFoot = true)
        {
            FeelBus.OnFoot = onFoot;
            for (int i = 0; i < frames; i++)
            {
                _camGo.transform.Rotate(0f, degPerFrame, 0f, Space.World);
                Pump(in s, 1);
            }
        }

        [Test]
        public void FastTurn_OnFoot_TurnsMotionBlurOn_ButStandingStillDoesNot()
        {
            Make();
            FeelBus.Hp = 100f;
            FeelBus.MaxHp = 100f;
            GameSettingsData s = Def();
            Turn(0f, 30, in s);
            Assert.IsFalse(_fx.MotionBlurVolume.enabled);

            Turn(8f, 40, in s); // 480°/s
            Assert.IsTrue(_fx.MotionBlurVolume.enabled);
            Assert.Greater(_fx.Current.MotionBlur, 0.3f);
            Assert.AreEqual(MotionBlurMode.CameraOnly, _fx.MotionBlurComponent.mode.value);

            Turn(0f, 90, in s);
            Assert.IsFalse(_fx.MotionBlurVolume.enabled, "ngừng xoay: tắt");
        }

        [Test]
        public void MotionBlur_IsOffInVehicles_WhenSwitchedOff_AndAtLowQuality()
        {
            Make();
            FeelBus.Hp = 100f;
            FeelBus.MaxHp = 100f;
            GameSettingsData s = Def();
            Turn(8f, 40, in s, onFoot: false);
            Assert.IsFalse(_fx.MotionBlurVolume.enabled, "trên xe: không");

            GameSettingsData off = s;
            off.feelMotionBlur = false;
            Turn(8f, 40, in off);
            Assert.IsFalse(_fx.MotionBlurVolume.enabled);

            GameSettingsData low = s;
            low.quality = GraphicsQuality.Low;
            Turn(8f, 40, in low);
            Assert.IsFalse(_fx.MotionBlurVolume.enabled, "đồ hoạ Thấp: tắt motion blur");
        }

        [Test]
        public void Teleport_IsNotMistakenForSpeed()
        {
            Make();
            FeelBus.Hp = 100f;
            FeelBus.MaxHp = 100f;
            GameSettingsData s = Def();
            Pump(in s, 5);
            _camGo.transform.position = new Vector3(500f, 0f, 500f);
            Pump(in s, 5);
            Assert.IsFalse(_fx.MotionBlurVolume.enabled);
        }

        // ------------------------------------------------------------------ DOF

        [Test]
        public void DofFocus_NeedsAnOverlayGunCameraInTheStack()
        {
            Make(overlay: false);
            Assert.IsFalse(FeelPostFx.TryGetDofFocus(_cam, out _), "không camera súng: không có gì để làm mờ");
            Assert.IsFalse(FeelPostFx.TryGetDofFocus(null, out _));
        }

        [Test]
        public void DofFocus_UsesTheGunCamerasFarPlane_AndStopsWhenItIsDisabled()
        {
            Make(overlay: true);
            Assert.IsTrue(FeelPostFx.TryGetDofFocus(_cam, out float focus));
            Assert.AreEqual(5f, focus, 1e-4f, "bản đồ độ sâu của camera súng đọc mọi điểm thế giới ở mặt phẳng xa của nó");

            _overlayGo.GetComponent<Camera>().enabled = false;
            Assert.IsFalse(FeelPostFx.TryGetDofFocus(_cam, out _), "camera súng tắt (súng ẩn): không DOF");
        }

        [Test]
        public void Aiming_TurnsDofOn_WithApertureThatTightensWithAds()
        {
            Make(overlay: true);
            FeelBus.GunVisible = true;
            FeelBus.AdsT = 1f;
            FeelBus.Hp = 100f;
            FeelBus.MaxHp = 100f;
            GameSettingsData s = Def();
            Pump(in s, 40);
            Assert.IsTrue(_fx.DofVolume.enabled);
            Assert.AreEqual(1f, _fx.DofVolume.weight);
            Assert.AreEqual(DepthOfFieldMode.Bokeh, _fx.DofComponent.mode.value);
            Assert.AreEqual(5f, _fx.DofComponent.focusDistance.value, 1e-4f);
            float full = _fx.DofComponent.aperture.value;
            Assert.AreEqual(FeelPostFx.DofApertureAtFull, full, 0.05f, "ngắm hết: khẩu độ đúng giá trị đã chỉnh bằng ảnh (mờ nhẹ, còn đọc được điểm ruồi)");

            FeelBus.AdsT = 0.5f;
            Pump(in s, 40);
            Assert.Greater(_fx.DofComponent.aperture.value, full, "ngắm nửa chừng: mờ ít hơn");

            GameSettingsData strong = s;
            strong.feelDofAmount = 1.5f;
            FeelBus.AdsT = 1f;
            Pump(in strong, 40);
            Assert.Less(_fx.DofComponent.aperture.value, full, "cường độ 150%: mờ hơn");
        }

        [Test]
        public void Dof_IsOffWhenHipFiring_Scoped_GunHidden_SwitchedOff_OrLowQuality()
        {
            Make(overlay: true);
            FeelBus.Hp = 100f;
            FeelBus.MaxHp = 100f;
            FeelBus.GunVisible = true;
            GameSettingsData s = Def();

            FeelBus.AdsT = 0f;
            Pump(in s, 30);
            Assert.IsFalse(_fx.DofVolume.enabled, "bắn hông");

            FeelBus.AdsT = 1f;
            FeelBus.Scoped = true;
            Pump(in s, 30);
            Assert.IsFalse(_fx.DofVolume.enabled, "qua ống ngắm phóng đại");

            FeelBus.Scoped = false;
            FeelBus.GunVisible = false;
            Pump(in s, 30);
            Assert.IsFalse(_fx.DofVolume.enabled, "súng không hiện");

            FeelBus.GunVisible = true;
            GameSettingsData off = s;
            off.feelDof = false;
            Pump(in off, 30);
            Assert.IsFalse(_fx.DofVolume.enabled, "công tắc tắt");

            GameSettingsData low = s;
            low.quality = GraphicsQuality.Low;
            Pump(in low, 30);
            Assert.IsFalse(_fx.DofVolume.enabled, "đồ hoạ Thấp");

            Pump(in s, 30);
            Assert.IsTrue(_fx.DofVolume.enabled, "đối chứng: bật lại thì chạy");
        }

        [Test]
        public void ReleaseResources_DestroysProfilesAndVolumes()
        {
            Make();
            GameSettingsData s = Def();
            Pump(in s, 2);
            AssertProfiles();
            _fx.ReleaseResources();
            Assert.IsNull(_fx.HurtVolume);
            Assert.IsNull(_fx.DofVolume);
        }

        private void AssertProfiles()
        {
            Assert.IsNotNull(_fx.HurtVolume.sharedProfile);
            Assert.IsTrue(_fx.HurtVolume.sharedProfile.Has<Vignette>());
            Assert.IsTrue(_fx.HurtVolume.sharedProfile.Has<ColorAdjustments>());
            Assert.IsTrue(_fx.ChromaticVolume.sharedProfile.Has<ChromaticAberration>());
            Assert.IsTrue(_fx.MotionBlurVolume.sharedProfile.Has<MotionBlur>());
            Assert.IsTrue(_fx.DofVolume.sharedProfile.Has<DepthOfField>());
        }

        // ------------------------------------------------------------------ CameraDirector: rung vai

        [Test]
        public void CameraDirector_EmitFire_RespectsStrengthAndShakeSetting()
        {
            _camGo = new GameObject("FeelDirCam");
            var cam = _camGo.AddComponent<Camera>();
            _dirGo = new GameObject("FeelDirector");
            var director = _dirGo.AddComponent<CameraDirector>();
            director.SetReferences(cam, null);
            director.EnsureSetup(activateForRuntime: true);

            GameSettingsData s = Def();
            GameSettings.Set(s, save: false, applyToEngine: false);
            director.StepCameraDirector();

            int before = director.ImpulseCount;
            director.EmitFire(0f);
            Assert.AreEqual(before, director.ImpulseCount, "cường độ 0 (tắt rung/tắt hiệu ứng): không phát");

            director.EmitFire(FeelMath.ComputeFireStrength("awm", "sniper", 0f, in s));
            Assert.AreEqual(before + 1, director.ImpulseCount);
            Assert.AreEqual(1, director.FireImpulseCount);
            Assert.IsNotNull(director.FireImpulseSource, "Impulse riêng cho rung vai");

            // FeelBus.FireShake là đường WeaponController gọi sang CameraDirector (asmdef Weapons không tham chiếu Camera).
            FeelBus.RaiseFireShake(0.2f);
            Assert.AreEqual(2, director.FireImpulseCount);

            // Tắt rung: strength tính ra 0 nên không còn gì để phát.
            s.screenShakeDisabled = true;
            float none = FeelMath.ComputeFireStrength("awm", "sniper", 0f, in s);
            Assert.AreEqual(0f, none);
            FeelBus.RaiseFireShake(none);
            Assert.AreEqual(2, director.FireImpulseCount);
        }

        // ------------------------------------------------------------------ Cài đặt

        [Test]
        public void SettingsUxml_HasAllSixFeelRows_AndPanelSyncsFromSettings()
        {
            var uxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/Settings/SettingsMenu.uxml");
            Assert.IsNotNull(uxml);
            var root = new VisualElement();
            uxml.CloneTree(root);

            var panel = new FeelSettingsPanel();
            panel.Bind(root, () => false);
            Assert.AreEqual(6, panel.BoundRows, "mỗi hiệu ứng cần đủ công tắc + thanh cường độ trong UXML");

            GameSettingsData d = Def();
            d.feelDof = false;
            d.feelGunKickAmount = 0.35f;
            panel.Sync(in d);
            Assert.IsFalse(root.Q<Toggle>("gfx-feel-dof").value);
            Assert.AreEqual("Tắt", root.Q<Label>("gfx-feel-dof-val").text);
            Assert.IsTrue(root.Q<VisualElement>("gfx-feel-dof-amt-row").ClassListContains("disabled"), "công tắc tắt: hàng cường độ mờ đi");
            Assert.IsTrue(root.Q<Toggle>("gfx-feel-barrelheat").value);
            Assert.AreEqual(0.35f, root.Q<Slider>("gfx-feel-gunkick-amt").value, 1e-4f);
            Assert.AreEqual("35%", root.Q<Label>("gfx-feel-gunkick-amt-val").text);
        }

        [Test]
        public void SettingsPanel_AccessorsCoverEverySixEffects_AndResetRestoresDefaults()
        {
            GameSettingsData d = Def();
            for (int i = 0; i < FeelSettingsPanel.Ids.Length; i++)
            {
                var e = (FeelEffect)i;
                FeelSettingsPanel.SetOn(ref d, e, false);
                FeelSettingsPanel.SetAmount(ref d, e, 0.25f);
                Assert.IsFalse(FeelSettingsPanel.GetOn(in d, e), e.ToString());
                Assert.AreEqual(0.25f, FeelSettingsPanel.GetAmount(in d, e), 1e-5f, e.ToString());
                Assert.AreEqual(0f, FeelMath.Amount(in d, e), e.ToString());
            }

            GameSettingsData defaults = Def();
            FeelSettingsPanel.ResetToDefaults(ref d, in defaults);
            Assert.IsTrue(d.Equals(defaults));
        }
    }
}
