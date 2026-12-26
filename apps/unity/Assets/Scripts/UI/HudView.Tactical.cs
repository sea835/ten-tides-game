using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace TenTides.UI
{
    /// <summary>
    /// Phần HudView lo ngôn ngữ thị giác tactical (UI-GAME-HUD): gắn khung vát (<see cref="TacticalFrame"/>), tô màu phe
    /// theo <see cref="HudPalette"/>, và phản hồi trạng thái: máu &lt; 30 % (viền đỏ nhịp + lớp tt-hp-low), hết đạn / sắp hết / đang nạp
    /// (lớp trên ammo-box + nhãn ammo-state), loé dòng chế độ bắn khi đổi, hoạt ảnh vào (≤ 200 ms) của toast / băng rôn kẻ hạ /
    /// cảnh báo ngoài vùng và mờ dần lúc toast hết giờ. Ba hook trong HudView.cs: BindTactical, UpdateTactical, UnbindTactical.
    /// </summary>
    public sealed partial class HudView
    {
        public const string LowHpClass = "tt-hp-low";
        public const string AmmoEmptyClass = "tt-ammo-empty";
        public const string AmmoLowClass = "tt-ammo-low";
        public const string ReloadingClass = "tt-reloading";
        public const string FireModeFlashClass = "tt-flash";
        public const string EnterClass = "tt-enter";

        private const float FireModeFlashSeconds = 0.6f;
        private const float ToastFadeSeconds = 0.18f;

        private VisualElement _ttDocRoot;
        private VignetteElement _ttLowHpGlow;
        private Label _ammoState;
        private int _ttFeedFramed;
        private bool _ttPaletteHooked;
        private FireMode _ttLastFireMode;
        private bool _ttHasFireMode;
        private float _ttFlashUntil = -1f;
        private bool _ttToastShown;
        private bool _ttKillerShown;
        private bool _ttOutsideShown;
        private float _ttToastOpacity = 1f;
        private string _ttAmmoStateText;
        private readonly List<VisualElement> _ttEnterPending = new List<VisualElement>(4);
        private readonly List<VisualElement> _ttEnterNow = new List<VisualElement>(4);

        /// <summary>Nhãn trạng thái đạn ("ĐANG NẠP ĐẠN", "HẾT ĐẠN · R"); null khi chưa gắn UXML.</summary>
        public Label AmmoStateLabel => _ammoState;

        /// <summary>Quầng đỏ máu thấp (con của lowhp-vignette).</summary>
        public VignetteElement LowHpGlow => _ttLowHpGlow;

        private void BindTactical(VisualElement root)
        {
            _ttDocRoot = root;
            _ammoState = _hudRoot.Q<Label>("ammo-state");
            _ttFeedFramed = _killfeedPool.Count;
            _ttHasFireMode = false;
            _ttFlashUntil = -1f;
            _ttToastShown = false;
            _ttKillerShown = false;
            _ttOutsideShown = false;
            _ttToastOpacity = 1f;
            _ttAmmoStateText = null;
            _ttEnterPending.Clear();
            _ttEnterNow.Clear();

            TacticalFrame.AttachAll(root);
            for (int i = 0; i < _killfeedPool.Count; i++) TacticalFrame.Attach(_killfeedPool[i].Root);

            if (_lowHpVignette != null)
            {
                _ttLowHpGlow?.RemoveFromHierarchy();
                _ttLowHpGlow = NewLowHpGlow();
                _ttLowHpGlow.SetOpacity(1f);
                _lowHpVignette.Add(_ttLowHpGlow);
            }

            if (!_ttPaletteHooked)
            {
                HudPalette.Changed += OnPaletteChanged;
                _ttPaletteHooked = true;
            }

            if (!HudPalette.IsDefault) HudPalette.Paint(root);
        }

        private void UnbindTactical()
        {
            if (_ttPaletteHooked)
            {
                HudPalette.Changed -= OnPaletteChanged;
                _ttPaletteHooked = false;
            }
        }

        private static VignetteElement NewLowHpGlow()
        {
            Color k = HudPalette.Kill;
            // W24 gore: nhạt còn khoảng một nửa và dồn ra mép, giữa khung giữ nguyên màu để còn nhìn rõ địch.
            var v = new VignetteElement(
                new VignetteElement.Stop { T = 0.60f, Color = new Color(k.r, k.g, k.b, 0f) },
                new VignetteElement.Stop { T = 0.76f, Color = new Color(k.r * 0.8f, k.g * 0.45f, k.b * 0.45f, 0.10f) },
                new VignetteElement.Stop { T = 0.90f, Color = new Color(k.r * 0.65f, k.g * 0.25f, k.b * 0.25f, 0.30f) },
                new VignetteElement.Stop { T = 1.00f, Color = new Color(k.r * 0.5f, k.g * 0.12f, k.b * 0.12f, 0.52f) });
            v.name = "lowhp-glow";
            return v;
        }

        private void OnPaletteChanged()
        {
            if (_ttDocRoot == null) return;
            HudPalette.Paint(_ttDocRoot);
            if (_ttLowHpGlow != null && _lowHpVignette != null)
            {
                _ttLowHpGlow.RemoveFromHierarchy();
                _ttLowHpGlow = NewLowHpGlow();
                _ttLowHpGlow.SetOpacity(1f);
                _lowHpVignette.Add(_ttLowHpGlow);
            }
        }

        /// <summary>Tắt hoạt ảnh vào (ảnh chụp tĩnh cần thấy ngay trạng thái cuối). Mặc định bật.</summary>
        public static bool TacticalAnimations { get; set; } = true;

        private static float TacticalNow() => Application.isPlaying ? Time.unscaledTime : Time.realtimeSinceStartup;

        private void UpdateTactical(HudModel m)
        {
            float now = TacticalNow();

            // Lớp tt-enter đặt ở khung trước: gỡ bây giờ để transition USS chạy (khung trước đã vẽ trạng thái đầu).
            if (_ttEnterNow.Count > 0)
            {
                for (int i = 0; i < _ttEnterNow.Count; i++) _ttEnterNow[i].RemoveFromClassList(EnterClass);
                _ttEnterNow.Clear();
            }

            if (_ttEnterPending.Count > 0)
            {
                _ttEnterNow.AddRange(_ttEnterPending);
                _ttEnterPending.Clear();
            }

            if (_killfeedPool.Count != _ttFeedFramed)
            {
                for (int i = _ttFeedFramed; i < _killfeedPool.Count; i++) TacticalFrame.Attach(_killfeedPool[i].Root);
                _ttFeedFramed = _killfeedPool.Count;
                if (!HudPalette.IsDefault) HudPalette.Paint(_killfeedContainer);
            }

            // Máu thấp: lớp cảnh báo + quầng đỏ nhịp ~1,1 Hz, đậm hơn khi máu càng thấp.
            bool lowHp = m.IsAlive && m.Hp > 0f && m.Hp < 30f;
            if (_vitalsBox != null && _vitalsBox.ClassListContains(LowHpClass) != lowHp) _vitalsBox.EnableInClassList(LowHpClass, lowHp);
            if (_hpLabel != null && _hpLabel.ClassListContains(LowHpClass) != lowHp) _hpLabel.EnableInClassList(LowHpClass, lowHp);
            if (lowHp && _lowHpVignette != null)
            {
                float depth = 0.7f + 0.3f * Mathf.Clamp01(1f - m.Hp / 30f);
                float pulse = 0.5f + 0.5f * Mathf.Sin(now * Mathf.PI * 2f * 1.1f);
                _lowHpVignette.style.opacity = depth * (0.6f + 0.4f * pulse);
            }

            UpdateTacticalAmmo(m, now);
            UpdateTacticalAlerts(m);
        }

        private void UpdateTacticalAmmo(HudModel m, float now)
        {
            if (_ammoBox == null) return;
            bool hasWeapon = !string.IsNullOrEmpty(m.WeaponName);
            bool reloading = hasWeapon && m.IsReloading;
            bool empty = hasWeapon && !reloading && m.MagAmmo <= 0;
            int lowAt = m.MagCapacity > 0 ? Mathf.Max(1, Mathf.CeilToInt(m.MagCapacity * 0.25f)) : 0;
            bool low = hasWeapon && !reloading && !empty && lowAt > 0 && m.MagAmmo <= lowAt;
            if (_ammoBox.ClassListContains(ReloadingClass) != reloading) _ammoBox.EnableInClassList(ReloadingClass, reloading);
            if (_ammoBox.ClassListContains(AmmoEmptyClass) != empty) _ammoBox.EnableInClassList(AmmoEmptyClass, empty);
            if (_ammoBox.ClassListContains(AmmoLowClass) != low) _ammoBox.EnableInClassList(AmmoLowClass, low);

            if (_ammoState != null)
            {
                string text = reloading ? HudText.Reloading : empty ? HudText.Empty : string.Empty;
                if (!string.Equals(text, _ttAmmoStateText, System.StringComparison.Ordinal))
                {
                    _ttAmmoStateText = text;
                    _ammoState.text = text;
                }
            }

            // Đổi chế độ bắn: loé dòng chế độ.
            if (hasWeapon)
            {
                if (_ttHasFireMode && m.FireMode != _ttLastFireMode)
                {
                    _ttFlashUntil = now + FireModeFlashSeconds;
                    _ammoMeta?.AddToClassList(FireModeFlashClass);
                }

                _ttLastFireMode = m.FireMode;
                _ttHasFireMode = true;
            }

            if (_ttFlashUntil >= 0f && now >= _ttFlashUntil)
            {
                _ttFlashUntil = -1f;
                _ammoMeta?.RemoveFromClassList(FireModeFlashClass);
            }
        }

        private void UpdateTacticalAlerts(HudModel m)
        {
            bool toast = !string.IsNullOrEmpty(m.ToastText);
            if (toast && !_ttToastShown) QueueEnter(_toastBox);
            _ttToastShown = toast;
            if (_toastBox != null)
            {
                float op = toast && m.ToastRemaining > 0f && m.ToastRemaining < ToastFadeSeconds ? m.ToastRemaining / ToastFadeSeconds : 1f;
                if (Mathf.Abs(op - _ttToastOpacity) > 0.01f)
                {
                    _ttToastOpacity = op;
                    _toastBox.style.opacity = op;
                }
            }

            bool killer = m.KillerBanner.Active && !m.IsAlive;
            if (killer && !_ttKillerShown) QueueEnter(_killerBanner);
            _ttKillerShown = killer;

            bool outside = m.IsAlive && m.OutsideZoneDistanceMeters > 0.5f;
            if (outside && !_ttOutsideShown) QueueEnter(_outsideNotice);
            _ttOutsideShown = outside;
        }

        private void QueueEnter(VisualElement e)
        {
            if (e == null || !TacticalAnimations) return;
            e.AddToClassList(EnterClass);
            _ttEnterPending.Add(e);
        }
    }
}
