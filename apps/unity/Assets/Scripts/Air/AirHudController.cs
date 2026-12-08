using System;
using TenTides.Core.Air;
using UnityEngine;
using UnityEngine.UIElements;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace TenTides.AirView
{
    /// <summary>
    /// Ràng buộc HeliHudSnapshot, AaHudSnapshot và AirStreakHudSnapshot lên Assets/UI/Hud/AirHud.uxml.
    /// Dirty-check toàn bộ chuỗi/style để không cấp phát trên mỗi khung hình.
    /// </summary>
    public sealed class AirHudController : MonoBehaviour
    {
        public const string DefaultUxmlPath = "Assets/UI/Hud/AirHud.uxml";

        [SerializeField] private UIDocument uiDocument;
        [SerializeField] private VisualTreeAsset hudTemplate;

        private VisualElement _root;
        private VisualElement _promptBox;
        private Label _promptLabel;

        // Heli HUD
        private VisualElement _heliHud;
        private VisualElement _heliCrosshair;
        private VisualElement _heliGunRing;
        private VisualElement _heliRocketReticle;
        private VisualElement _heliAlertBanner;
        private Label _heliAlertLabel;
        private Label _heliAltLabel;
        private Label _heliSpeedLabel;
        private Label _heliClimbLabel;
        private VisualElement _heliHpFill;
        private Label _heliHpText;
        private Label _heliRocketsLabel;
        private Label _heliFlaresLabel;
        private Label _heliSeatsLabel;
        private Label _heliHintLabel;

        // AA HUD
        private VisualElement _aaHud;
        private VisualElement _aaLockBox;
        private Label _aaLockLabel;

        // Air Streak HUD
        private VisualElement _streakHud;
        private Label _streakTpLabel;
        private Label _streakUavLabel;
        private VisualElement _streakAlertBanner;
        private Label _streakAlertLabel;
        private VisualElement _streakMenu;

        private HeliHudSnapshot _heli;
        private AaHudSnapshot _aa;
        private AirStreakHudSnapshot _streak;
        private bool _bound;

        // Dirty-check cache
        private bool _lastPromptVis;
        private string _lastPromptText;
        private bool _lastHeliActive;
        private bool _lastHeliZoom;
        private bool _lastHeliCross;
        private bool _lastGunOn;
        private float _lastGunX = float.NaN;
        private float _lastGunY = float.NaN;
        private bool _lastRocketOn;
        private bool _lastRocketEmpty;
        private float _lastRocketX = float.NaN;
        private float _lastRocketY = float.NaN;
        private int _lastAlertLevel = -1;
        private int _lastAltInt = int.MinValue;
        private int _lastSpeedKmh = int.MinValue;
        private int _lastClimbTenths = int.MinValue;
        private bool _lastShowPilotSpeed;
        private int _lastHpInt = -1;
        private float _lastHpRatio = float.NaN;
        private int _lastRockets = -1;
        private int _lastFlares = -1;
        private bool _lastFlareReady = true;
        private string _lastSeats;
        private string _lastHint;

        private bool _lastAaActive;
        private bool _lastAaBoxVis;
        private bool _lastAaLocked;
        private float _lastAaX = float.NaN;
        private float _lastAaY = float.NaN;
        private float _lastAaScale = float.NaN;
        private string _lastAaLabel;

        private bool _lastStreakEnabled;
        private int _lastTp = -1;
        private int _lastUavSec = -1;
        private bool _lastStreakMenu;
        private string _lastStreakAlert;
        private bool _lastStreakAlertBad;

        public bool IsBound => _bound;
        public HeliHudSnapshot CurrentHeliSnapshot => _heli;
        public AaHudSnapshot CurrentAaSnapshot => _aa;
        public AirStreakHudSnapshot CurrentStreakSnapshot => _streak;

        public void SetHeliSnapshot(in HeliHudSnapshot snapshot) => _heli = snapshot;
        public void SetAaSnapshot(in AaHudSnapshot snapshot) => _aa = snapshot;
        public void SetStreakSnapshot(in AirStreakHudSnapshot snapshot) => _streak = snapshot;

        public void BindDocument(UIDocument doc)
        {
            uiDocument = doc;
            _bound = false;
            EnsureBound();
        }

        public void BindRoot(VisualElement root)
        {
            _bound = false;
            CacheElements(root);
            Refresh();
        }

        private void OnEnable()
        {
            EnsureBound();
            Refresh();
        }

        private void OnDisable()
        {
            _bound = false;
        }

        private void LateUpdate()
        {
            EnsureBound();
            Refresh();
        }

        public void Refresh()
        {
            if (!_bound) return;

            RefreshHeli();
            RefreshAa();
            RefreshStreaks();
        }

        private void RefreshHeli()
        {
            bool showPrompt = !_heli.Active && !string.IsNullOrEmpty(_heli.PromptText);
            if (_promptBox != null)
            {
                if (_lastPromptVis != showPrompt)
                {
                    _lastPromptVis = showPrompt;
                    _promptBox.style.display = showPrompt ? DisplayStyle.Flex : DisplayStyle.None;
                }
                if (showPrompt && _promptLabel != null && !string.Equals(_lastPromptText, _heli.PromptText, StringComparison.Ordinal))
                {
                    _lastPromptText = _heli.PromptText;
                    _promptLabel.text = _heli.PromptText;
                }
            }

            if (_heliHud == null) return;

            if (_lastHeliActive != _heli.Active)
            {
                _lastHeliActive = _heli.Active;
                _heliHud.style.display = _heli.Active ? DisplayStyle.Flex : DisplayStyle.None;
            }
            if (!_heli.Active) return;

            if (_lastHeliZoom != _heli.Zoomed)
            {
                _lastHeliZoom = _heli.Zoomed;
                _heliHud.EnableInClassList("zoom", _heli.Zoomed);
            }

            bool showCross = _heli.IsGunner || _heli.SeatIndex == 0;
            if (_heliCrosshair != null && _lastHeliCross != showCross)
            {
                _lastHeliCross = showCross;
                _heliCrosshair.style.display = showCross ? DisplayStyle.Flex : DisplayStyle.None;
            }

            if (_heliGunRing != null)
            {
                bool showGun = _heli.IsGunner && _heli.GunAimOnScreen;
                if (_lastGunOn != showGun)
                {
                    _lastGunOn = showGun;
                    _heliGunRing.style.display = showGun ? DisplayStyle.Flex : DisplayStyle.None;
                }
                if (showGun)
                {
                    float gx = Mathf.Clamp(_heli.GunAimX * 100f, 0f, 100f);
                    float gy = Mathf.Clamp(_heli.GunAimY * 100f, 0f, 100f);
                    if (Mathf.Abs(gx - _lastGunX) > 0.05f || Mathf.Abs(gy - _lastGunY) > 0.05f)
                    {
                        _lastGunX = gx;
                        _lastGunY = gy;
                        _heliGunRing.style.left = Length.Percent(gx);
                        _heliGunRing.style.top = Length.Percent(gy);
                    }
                }
            }

            if (_heliRocketReticle != null)
            {
                bool showRocket = _heli.SeatIndex == 0 && _heli.RocketAimOnScreen;
                if (_lastRocketOn != showRocket)
                {
                    _lastRocketOn = showRocket;
                    _heliRocketReticle.style.display = showRocket ? DisplayStyle.Flex : DisplayStyle.None;
                }
                bool empty = _heli.Rockets <= 0;
                if (_lastRocketEmpty != empty)
                {
                    _lastRocketEmpty = empty;
                    _heliRocketReticle.EnableInClassList("empty", empty);
                }
                if (showRocket)
                {
                    float rx = Mathf.Clamp(_heli.RocketAimX * 100f, 0f, 100f);
                    float ry = Mathf.Clamp(_heli.RocketAimY * 100f, 0f, 100f);
                    if (Mathf.Abs(rx - _lastRocketX) > 0.05f || Mathf.Abs(ry - _lastRocketY) > 0.05f)
                    {
                        _lastRocketX = rx;
                        _lastRocketY = ry;
                        _heliRocketReticle.style.left = Length.Percent(rx);
                        _heliRocketReticle.style.top = Length.Percent(ry);
                    }
                }
            }

            if (_heliAlertBanner != null && _lastAlertLevel != _heli.AlertLevel)
            {
                _lastAlertLevel = _heli.AlertLevel;
                bool showAlert = _heli.AlertLevel > 0;
                _heliAlertBanner.style.display = showAlert ? DisplayStyle.Flex : DisplayStyle.None;
                _heliAlertBanner.EnableInClassList("lvl2", _heli.AlertLevel == 2);
                _heliAlertBanner.EnableInClassList("lvl3", _heli.AlertLevel >= 3);
                if (_heliAlertLabel != null)
                {
                    _heliAlertLabel.text = AirClient.AlertLabel(_heli.AlertLevel);
                }
            }

            int altInt = Mathf.Max(0, Mathf.RoundToInt(_heli.AltitudeMeters));
            if (_heliAltLabel != null && _lastAltInt != altInt)
            {
                _lastAltInt = altInt;
                _heliAltLabel.text = $"Độ cao {altInt} m";
            }

            bool isPilot = _heli.SeatIndex == 0;
            if (_lastShowPilotSpeed != isPilot)
            {
                _lastShowPilotSpeed = isPilot;
                if (_heliSpeedLabel != null) _heliSpeedLabel.style.display = isPilot ? DisplayStyle.Flex : DisplayStyle.None;
                if (_heliClimbLabel != null) _heliClimbLabel.style.display = isPilot ? DisplayStyle.Flex : DisplayStyle.None;
            }
            if (isPilot)
            {
                int kmh = Mathf.RoundToInt(_heli.SpeedMps * 3.6f);
                if (_heliSpeedLabel != null && _lastSpeedKmh != kmh)
                {
                    _lastSpeedKmh = kmh;
                    _heliSpeedLabel.text = $"{kmh} km/h";
                }
                int climbTenths = Mathf.RoundToInt(_heli.ClimbMps * 10f);
                if (_heliClimbLabel != null && _lastClimbTenths != climbTenths)
                {
                    _lastClimbTenths = climbTenths;
                    string arrow = climbTenths >= 0 ? "▲" : "▼";
                    _heliClimbLabel.text = $"{arrow} {Mathf.Abs(climbTenths) * 0.1f:F1} m/s";
                }
            }

            float maxHp = Mathf.Max(1f, _heli.MaxHp > 0 ? _heli.MaxHp : (float)HeliSpec.Hp);
            float hpRatio = Mathf.Clamp01(_heli.Hp / maxHp);
            int hpInt = Mathf.Max(0, Mathf.RoundToInt(_heli.Hp));
            if (_heliHpFill != null && (float.IsNaN(_lastHpRatio) || Mathf.Abs(hpRatio - _lastHpRatio) > 0.002f))
            {
                _lastHpRatio = hpRatio;
                _heliHpFill.style.width = Length.Percent(hpRatio * 100f);
            }
            if (_heliHpText != null && _lastHpInt != hpInt)
            {
                _lastHpInt = hpInt;
                _heliHpText.text = $"{hpInt}/{Mathf.RoundToInt(maxHp)}";
            }

            int maxRockets = _heli.MaxRockets > 0 ? _heli.MaxRockets : HeliSpec.Rockets;
            if (_heliRocketsLabel != null && _lastRockets != _heli.Rockets)
            {
                _lastRockets = _heli.Rockets;
                _heliRocketsLabel.text = $"Rocket {_heli.Rockets}/{maxRockets}";
            }

            int maxFlares = _heli.MaxFlares > 0 ? _heli.MaxFlares : HeliSpec.Flares;
            if (_heliFlaresLabel != null && (_lastFlares != _heli.Flares || _lastFlareReady != _heli.FlareReady))
            {
                _lastFlares = _heli.Flares;
                _lastFlareReady = _heli.FlareReady;
                string wait = (isPilot && !_heli.FlareReady) ? " (chờ)" : "";
                _heliFlaresLabel.text = $"Pháo sáng {_heli.Flares}/{maxFlares}{wait}";
            }

            if (_heliSeatsLabel != null && !string.Equals(_lastSeats, _heli.SeatsSummary, StringComparison.Ordinal))
            {
                _lastSeats = _heli.SeatsSummary;
                _heliSeatsLabel.text = _heli.SeatsSummary ?? "";
            }
            if (_heliHintLabel != null && !string.Equals(_lastHint, _heli.HintText, StringComparison.Ordinal))
            {
                _lastHint = _heli.HintText;
                _heliHintLabel.text = _heli.HintText ?? "";
            }
        }

        private void RefreshAa()
        {
            if (_aaHud == null) return;

            if (_lastAaActive != _aa.Active)
            {
                _lastAaActive = _aa.Active;
                _aaHud.style.display = _aa.Active ? DisplayStyle.Flex : DisplayStyle.None;
            }
            if (!_aa.Active) return;

            if (_aaLockBox != null)
            {
                bool showBox = _aa.HasTarget && _aa.OnScreen;
                if (_lastAaBoxVis != showBox)
                {
                    _lastAaBoxVis = showBox;
                    _aaLockBox.style.display = showBox ? DisplayStyle.Flex : DisplayStyle.None;
                }
                if (showBox)
                {
                    if (_lastAaLocked != _aa.Locked)
                    {
                        _lastAaLocked = _aa.Locked;
                        _aaLockBox.EnableInClassList("locked", _aa.Locked);
                    }
                    float xPct = Mathf.Clamp(_aa.ScreenX * 100f, 0f, 100f);
                    float yPct = Mathf.Clamp(_aa.ScreenY * 100f, 0f, 100f);
                    if (Mathf.Abs(xPct - _lastAaX) > 0.05f || Mathf.Abs(yPct - _lastAaY) > 0.05f)
                    {
                        _lastAaX = xPct;
                        _lastAaY = yPct;
                        _aaLockBox.style.left = Length.Percent(xPct);
                        _aaLockBox.style.top = Length.Percent(yPct);
                    }
                    float scale = 1.6f - Mathf.Clamp01(_aa.Progress) * 0.6f;
                    if (float.IsNaN(_lastAaScale) || Mathf.Abs(scale - _lastAaScale) > 0.005f)
                    {
                        _lastAaScale = scale;
                        _aaLockBox.style.scale = new StyleScale(new Scale(new Vector2(scale, scale)));
                    }
                }
            }

            if (_aaLockLabel != null)
            {
                string txt = !string.IsNullOrEmpty(_aa.LabelText)
                    ? _aa.LabelText
                    : _aa.Locked
                        ? "ĐÃ KHOÁ — BẮN!"
                        : _aa.HasTarget
                            ? $"Đang khoá… {Mathf.RoundToInt(Mathf.Clamp01(_aa.Progress) * 100f)}%"
                            : "Ngắm (chuột phải) giữ tâm lên trực thăng địch để khoá";
                if (!string.Equals(_lastAaLabel, txt, StringComparison.Ordinal))
                {
                    _lastAaLabel = txt;
                    _aaLockLabel.text = txt;
                }
            }
        }

        private void RefreshStreaks()
        {
            if (_streakHud == null) return;

            if (_lastStreakEnabled != _streak.Enabled)
            {
                _lastStreakEnabled = _streak.Enabled;
                _streakHud.style.display = _streak.Enabled ? DisplayStyle.Flex : DisplayStyle.None;
            }
            if (!_streak.Enabled) return;

            if (_streakTpLabel != null && _lastTp != _streak.TacticalPoints)
            {
                _lastTp = _streak.TacticalPoints;
                _streakTpLabel.text = $"⚡ {_streak.TacticalPoints} · [K] chi viện";
            }

            if (_streakUavLabel != null && _lastUavSec != _streak.UavSecondsLeft)
            {
                _lastUavSec = _streak.UavSecondsLeft;
                bool showUav = _streak.UavSecondsLeft > 0;
                _streakUavLabel.style.display = showUav ? DisplayStyle.Flex : DisplayStyle.None;
                if (showUav) _streakUavLabel.text = $"🛩 UAV {_streak.UavSecondsLeft}s";
            }

            if (_streakAlertBanner != null &&
                (!string.Equals(_lastStreakAlert, _streak.AlertText, StringComparison.Ordinal) || _lastStreakAlertBad != _streak.AlertBad))
            {
                _lastStreakAlert = _streak.AlertText;
                _lastStreakAlertBad = _streak.AlertBad;
                bool hasAlert = !string.IsNullOrEmpty(_streak.AlertText);
                _streakAlertBanner.style.display = hasAlert ? DisplayStyle.Flex : DisplayStyle.None;
                _streakAlertBanner.EnableInClassList("bad", _streak.AlertBad);
                if (_streakAlertLabel != null && hasAlert) _streakAlertLabel.text = _streak.AlertText;
            }

            if (_streakMenu != null && _lastStreakMenu != _streak.MenuOpen)
            {
                _lastStreakMenu = _streak.MenuOpen;
                _streakMenu.style.display = _streak.MenuOpen ? DisplayStyle.Flex : DisplayStyle.None;
            }
        }

        private void EnsureBound()
        {
            if (_bound && _root != null) return;
            if (uiDocument == null) uiDocument = GetComponent<UIDocument>();
            if (uiDocument == null) return;

            if (uiDocument.visualTreeAsset == null)
            {
                if (hudTemplate == null)
                {
#if UNITY_EDITOR
                    hudTemplate = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(DefaultUxmlPath);
#endif
                }
                if (hudTemplate != null) uiDocument.visualTreeAsset = hudTemplate;
            }

            if (uiDocument.rootVisualElement == null) return;
            CacheElements(uiDocument.rootVisualElement);
        }

        private void CacheElements(VisualElement root)
        {
            _root = root;
            if (_root == null) return;

            _promptBox = _root.Q<VisualElement>("air-prompt");
            _promptLabel = _root.Q<Label>("air-prompt-label");

            _heliHud = _root.Q<VisualElement>("heli-hud");
            _heliCrosshair = _root.Q<VisualElement>("heli-crosshair");
            _heliGunRing = _root.Q<VisualElement>("heli-gun-ring");
            _heliRocketReticle = _root.Q<VisualElement>("heli-rocket-reticle");
            _heliAlertBanner = _root.Q<VisualElement>("heli-alert-banner");
            _heliAlertLabel = _root.Q<Label>("heli-alert-label");
            _heliAltLabel = _root.Q<Label>("heli-alt");
            _heliSpeedLabel = _root.Q<Label>("heli-speed");
            _heliClimbLabel = _root.Q<Label>("heli-climb");
            _heliHpFill = _root.Q<VisualElement>("heli-hp-fill");
            _heliHpText = _root.Q<Label>("heli-hp-text");
            _heliRocketsLabel = _root.Q<Label>("heli-rockets");
            _heliFlaresLabel = _root.Q<Label>("heli-flares");
            _heliSeatsLabel = _root.Q<Label>("heli-seats-label");
            _heliHintLabel = _root.Q<Label>("heli-hint-label");

            _aaHud = _root.Q<VisualElement>("aa-hud");
            _aaLockBox = _root.Q<VisualElement>("aa-lock-box");
            _aaLockLabel = _root.Q<Label>("aa-lock-label");

            _streakHud = _root.Q<VisualElement>("air-streak-hud");
            _streakTpLabel = _root.Q<Label>("streak-tp-label");
            _streakUavLabel = _root.Q<Label>("streak-uav-label");
            _streakAlertBanner = _root.Q<VisualElement>("streak-alert-banner");
            _streakAlertLabel = _root.Q<Label>("streak-alert-label");
            _streakMenu = _root.Q<VisualElement>("streak-menu");

            _lastPromptVis = false;
            _lastPromptText = null;
            _lastHeliActive = false;
            _lastAlertLevel = -1;
            _lastAaActive = false;
            _lastAaBoxVis = false;
            _lastStreakEnabled = false;
            _lastTp = -1;
            _lastUavSec = -1;
            _lastStreakMenu = false;
            _bound = true;
        }
    }
}
