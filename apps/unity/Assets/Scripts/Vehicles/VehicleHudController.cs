using System;
using UnityEngine;
using UnityEngine.UIElements;
using TenTides.Localization;

namespace TenTides.VehiclesView
{
    /// <summary>
    /// Ràng buộc VehicleHudSnapshot lên các phần tử #vehicle-hud / #vehicle-prompt trong BattleHud.uxml.
    /// Không cấp phát bộ nhớ trên mỗi khung hình (dirty-check toàn bộ chuỗi/style).
    /// </summary>
    public sealed class VehicleHudController : MonoBehaviour
    {
        [SerializeField] private UIDocument uiDocument;

        private VisualElement _root;
        private VisualElement _promptBox;
        private Label _promptLabel;

        private VisualElement _vehicleHud;
        private VisualElement _crosshair;
        private VisualElement _aimRing;
        private Label _edgeWarn;

        private VisualElement _panel;
        private Label _titleLabel;
        private VisualElement _hpFill;
        private Label _hpText;
        private Label _speedLabel;

        private VisualElement _turretBox;
        private VisualElement _turretNeedle;
        private Label _turretDegLabel;

        private VisualElement _reloadRow;
        private Label _reloadLabel;
        private VisualElement _reloadFill;
        private Label _reloadText;

        private Label _tracksWarn;
        private Label _seatsLabel;
        private Label _mortarInfoLabel;
        private Label _hintLabel;

        private VehicleHudSnapshot _snapshot;
        private bool _bound;

        // Dirty-check cache
        private bool _lastPromptVis;
        private string _lastPromptText;
        private bool _lastActive;
        private bool _lastZoomed;
        private bool _lastShowReticle;
        private bool _lastAimOn;
        private bool _lastAimReady;
        private float _lastAimX = float.NaN;
        private float _lastAimY = float.NaN;
        private bool _lastEdgeWarn;
        private string _lastTitle;
        private int _lastHpInt = -1;
        private float _lastHpRatio = float.NaN;
        private int _lastSpeedKmh = -1;
        private bool _lastShowSpeed;
        private bool _lastHasTurret;
        private int _lastTurretDegInt = int.MinValue;
        private bool _lastShowReload;
        private string _lastReloadTitle;
        private float _lastReloadFrac = float.NaN;
        private string _lastReloadText;
        private int _lastTracksSec = -1;
        private string _lastSeats;
        private string _lastMortarInfo;
        private string _lastHint;

        public bool IsBound => _bound;
        public VehicleHudSnapshot CurrentSnapshot => _snapshot;

        public void SetSnapshot(in VehicleHudSnapshot snapshot)
        {
            _snapshot = snapshot;
        }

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

            bool showPrompt = !_snapshot.Active && !string.IsNullOrEmpty(_snapshot.PromptText);
            if (_promptBox != null)
            {
                if (_lastPromptVis != showPrompt)
                {
                    _lastPromptVis = showPrompt;
                    _promptBox.style.display = showPrompt ? DisplayStyle.Flex : DisplayStyle.None;
                }
                if (showPrompt && _promptLabel != null && !string.Equals(_lastPromptText, _snapshot.PromptText, StringComparison.Ordinal))
                {
                    _lastPromptText = _snapshot.PromptText;
                    _promptLabel.text = _snapshot.PromptText;
                }
            }

            if (_vehicleHud == null) return;

            if (_lastActive != _snapshot.Active)
            {
                _lastActive = _snapshot.Active;
                _vehicleHud.style.display = _snapshot.Active ? DisplayStyle.Flex : DisplayStyle.None;
            }

            if (!_snapshot.Active) return;

            if (_lastZoomed != _snapshot.Zoomed)
            {
                _lastZoomed = _snapshot.Zoomed;
                _vehicleHud.EnableInClassList("zoom", _snapshot.Zoomed);
            }

            bool showReticle = _snapshot.Kind == "tank" || _snapshot.IsGunner;
            if (_crosshair != null && _lastShowReticle != showReticle)
            {
                _lastShowReticle = showReticle;
                _crosshair.style.display = showReticle ? DisplayStyle.Flex : DisplayStyle.None;
            }

            if (_aimRing != null)
            {
                bool showAim = showReticle && _snapshot.AimOnScreen;
                if (_lastAimOn != showAim)
                {
                    _lastAimOn = showAim;
                    _aimRing.style.display = showAim ? DisplayStyle.Flex : DisplayStyle.None;
                }

                if (showAim)
                {
                    bool ready = _snapshot.Kind != "tank" || _snapshot.ReloadFraction >= 0.999f;
                    if (_lastAimReady != ready)
                    {
                        _lastAimReady = ready;
                        _aimRing.EnableInClassList("ready", ready);
                    }

                    float xPct = Mathf.Clamp(_snapshot.AimScreenX * 100f, 0f, 100f);
                    float yPct = Mathf.Clamp(_snapshot.AimScreenY * 100f, 0f, 100f);
                    if (Mathf.Abs(xPct - _lastAimX) > 0.05f || Mathf.Abs(yPct - _lastAimY) > 0.05f)
                    {
                        _lastAimX = xPct;
                        _lastAimY = yPct;
                        _aimRing.style.left = Length.Percent(xPct);
                        _aimRing.style.top = Length.Percent(yPct);
                    }
                }
            }

            if (_edgeWarn != null)
            {
                bool showEdge = _snapshot.Kind == "hmg_nest" && _snapshot.HmgClamped;
                if (_lastEdgeWarn != showEdge)
                {
                    _lastEdgeWarn = showEdge;
                    _edgeWarn.style.display = showEdge ? DisplayStyle.Flex : DisplayStyle.None;
                }
            }

            string title = VehicleUtils.DisplayName(_snapshot.Kind);
            if (_titleLabel != null && !string.Equals(_lastTitle, title, StringComparison.Ordinal))
            {
                _lastTitle = title;
                _titleLabel.text = title;
            }

            float maxHp = Mathf.Max(1f, _snapshot.MaxHp);
            float hpRatio = Mathf.Clamp01(_snapshot.Hp / maxHp);
            int hpInt = Mathf.Max(0, Mathf.RoundToInt(_snapshot.Hp));
            if (_hpFill != null && (float.IsNaN(_lastHpRatio) || Mathf.Abs(hpRatio - _lastHpRatio) > 0.002f))
            {
                _lastHpRatio = hpRatio;
                _hpFill.style.width = Length.Percent(hpRatio * 100f);
            }
            if (_hpText != null && _lastHpInt != hpInt)
            {
                _lastHpInt = hpInt;
                _hpText.text = $"{hpInt}/{Mathf.RoundToInt(maxHp)}";
            }

            bool showSpeed = !VehicleUtils.IsEmplacement(_snapshot.Kind);
            if (_speedLabel != null)
            {
                if (_lastShowSpeed != showSpeed)
                {
                    _lastShowSpeed = showSpeed;
                    _speedLabel.style.display = showSpeed ? DisplayStyle.Flex : DisplayStyle.None;
                }
                if (showSpeed)
                {
                    int kmh = Mathf.RoundToInt(Mathf.Abs(_snapshot.SpeedMps) * 3.6f);
                    if (_lastSpeedKmh != kmh)
                    {
                        _lastSpeedKmh = kmh;
                        _speedLabel.text = $"{kmh} km/h";
                    }
                }
            }

            if (_turretBox != null)
            {
                if (_lastHasTurret != _snapshot.HasTurretIndicator)
                {
                    _lastHasTurret = _snapshot.HasTurretIndicator;
                    _turretBox.style.display = _snapshot.HasTurretIndicator ? DisplayStyle.Flex : DisplayStyle.None;
                }
                if (_snapshot.HasTurretIndicator)
                {
                    int degInt = Mathf.RoundToInt(_snapshot.TurretRelativeDeg);
                    if (_lastTurretDegInt != degInt)
                    {
                        _lastTurretDegInt = degInt;
                        if (_turretNeedle != null)
                        {
                            _turretNeedle.style.rotate = new StyleRotate(new Rotate(new Angle(degInt, AngleUnit.Degree)));
                        }
                        if (_turretDegLabel != null)
                        {
                            _turretDegLabel.text = degInt == 0 ? "0°" : $"{(degInt > 0 ? "+" : "")}{degInt}°";
                        }
                    }
                }
            }

            bool showReload = _snapshot.Kind == "tank" || _snapshot.Kind == "mortar" || _snapshot.IsGunner;
            if (_reloadRow != null)
            {
                if (_lastShowReload != showReload)
                {
                    _lastShowReload = showReload;
                    _reloadRow.style.display = showReload ? DisplayStyle.Flex : DisplayStyle.None;
                }
                if (showReload)
                {
                    bool isCannonOrMortar = _snapshot.Kind == "tank" || _snapshot.Kind == "mortar";
                    string rTitle = _snapshot.Kind == "tank" ? Loc.Tr("Pháo 105mm") : _snapshot.Kind == "mortar" ? Loc.Tr("Đạn cối") : Loc.Tr("Đại liên M2");
                    if (_reloadLabel != null && !string.Equals(_lastReloadTitle, rTitle, StringComparison.Ordinal))
                    {
                        _lastReloadTitle = rTitle;
                        _reloadLabel.text = rTitle;
                    }

                    float frac = isCannonOrMortar ? Mathf.Clamp01(_snapshot.ReloadFraction) : 1f;
                    if (_reloadFill != null && (float.IsNaN(_lastReloadFrac) || Mathf.Abs(frac - _lastReloadFrac) > 0.005f))
                    {
                        _lastReloadFrac = frac;
                        _reloadFill.style.width = Length.Percent(frac * 100f);
                    }

                    string rText = !isCannonOrMortar ? "∞" : frac >= 0.999f ? Loc.Tr("Sẵn sàng") : $"{Mathf.RoundToInt(frac * 100f)}%";
                    if (_reloadText != null && !string.Equals(_lastReloadText, rText, StringComparison.Ordinal))
                    {
                        _lastReloadText = rText;
                        _reloadText.text = rText;
                    }
                }
            }

            if (_tracksWarn != null && _lastTracksSec != _snapshot.TracksSeconds)
            {
                _lastTracksSec = _snapshot.TracksSeconds;
                bool broken = _snapshot.TracksSeconds > 0;
                _tracksWarn.style.display = broken ? DisplayStyle.Flex : DisplayStyle.None;
                if (broken)
                {
                    _tracksWarn.text = Loc.Tr("⚠ Đứt xích — chỉ quay tại chỗ ({0}s)", _snapshot.TracksSeconds);
                }
            }

            if (_seatsLabel != null)
            {
                string seats = _snapshot.SeatsSummary ?? "";
                if (!string.Equals(_lastSeats, seats, StringComparison.Ordinal))
                {
                    _lastSeats = seats;
                    _seatsLabel.style.display = string.IsNullOrEmpty(seats) ? DisplayStyle.None : DisplayStyle.Flex;
                    _seatsLabel.text = seats;
                }
            }

            if (_mortarInfoLabel != null)
            {
                string info = _snapshot.Kind == "mortar"
                    ? Loc.Tr("Góc ngẩng {0}° · Hướng {1}° · Tầm {2} m · Bay {3} s", _snapshot.MortarElevDeg.ToString("F1"), Mathf.RoundToInt(_snapshot.MortarBearingDeg), Mathf.RoundToInt(_snapshot.MortarRangeMeters), _snapshot.MortarFlightSec.ToString("F1"))
                    : "";
                if (!string.Equals(_lastMortarInfo, info, StringComparison.Ordinal))
                {
                    _lastMortarInfo = info;
                    _mortarInfoLabel.style.display = string.IsNullOrEmpty(info) ? DisplayStyle.None : DisplayStyle.Flex;
                    _mortarInfoLabel.text = info;
                }
            }

            if (_hintLabel != null)
            {
                string hint = _snapshot.HintText ?? "";
                if (!string.Equals(_lastHint, hint, StringComparison.Ordinal))
                {
                    _lastHint = hint;
                    _hintLabel.text = hint;
                }
            }
        }

        private void EnsureBound()
        {
            if (_bound && _root != null && _vehicleHud != null)
            {
                return;
            }

            if (uiDocument == null)
            {
                uiDocument = FindFirstObjectByType<UIDocument>();
            }
            if (uiDocument == null || uiDocument.rootVisualElement == null)
            {
                return;
            }

            VisualElement vHud = uiDocument.rootVisualElement.Q<VisualElement>("vehicle-hud");
            if (vHud == null)
            {
                return;
            }

            CacheElements(uiDocument.rootVisualElement);
        }

        private void CacheElements(VisualElement root)
        {
            if (root == null) return;
            _root = root;
            _promptBox = root.Q<VisualElement>("vehicle-prompt");
            _promptLabel = root.Q<Label>("vehicle-prompt-label");
            _vehicleHud = root.Q<VisualElement>("vehicle-hud");
            _crosshair = root.Q<VisualElement>("vehicle-crosshair");
            _aimRing = root.Q<VisualElement>("vehicle-aim-ring");
            _edgeWarn = root.Q<Label>("vehicle-edge-warn");
            _panel = root.Q<VisualElement>("vehicle-panel");
            _titleLabel = root.Q<Label>("vehicle-title");
            _hpFill = root.Q<VisualElement>("vehicle-hp-fill");
            _hpText = root.Q<Label>("vehicle-hp-text");
            _speedLabel = root.Q<Label>("vehicle-speed");
            _turretBox = root.Q<VisualElement>("vehicle-turret-box");
            _turretNeedle = root.Q<VisualElement>("vehicle-turret-needle");
            _turretDegLabel = root.Q<Label>("vehicle-turret-deg");
            _reloadRow = root.Q<VisualElement>("vehicle-reload-row");
            _reloadLabel = root.Q<Label>("vehicle-reload-label");
            _reloadFill = root.Q<VisualElement>("vehicle-reload-fill");
            _reloadText = root.Q<Label>("vehicle-reload-text");
            _tracksWarn = root.Q<Label>("vehicle-tracks-warn");
            _seatsLabel = root.Q<Label>("vehicle-seats-label");
            _mortarInfoLabel = root.Q<Label>("vehicle-mortar-info");
            _hintLabel = root.Q<Label>("vehicle-hint-label");

            ResetCache();
            _bound = _vehicleHud != null;
        }

        private void ResetCache()
        {
            _lastPromptVis = false;
            _lastPromptText = null;
            _lastActive = false;
            _lastZoomed = false;
            _lastShowReticle = true;
            _lastAimOn = false;
            _lastAimReady = false;
            _lastAimX = float.NaN;
            _lastAimY = float.NaN;
            _lastEdgeWarn = false;
            _lastTitle = null;
            _lastHpInt = -1;
            _lastHpRatio = float.NaN;
            _lastSpeedKmh = -1;
            _lastShowSpeed = true;
            _lastHasTurret = false;
            _lastTurretDegInt = int.MinValue;
            _lastShowReload = true;
            _lastReloadTitle = null;
            _lastReloadFrac = float.NaN;
            _lastReloadText = null;
            _lastTracksSec = -1;
            _lastSeats = null;
            _lastMortarInfo = null;
            _lastHint = null;
        }
    }
}
