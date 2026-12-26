using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using TenTides.Localization;

namespace TenTides.UI
{
    /// <summary>
    /// Binds a <see cref="HudModel"/> to a UI Toolkit <see cref="UIDocument"/> (BattleHud.uxml)
    /// without per-frame heap allocations (dirty-checked labels, pooled killfeed/flags/squad rows).
    /// </summary>
    public sealed partial class HudView : MonoBehaviour
    {
        private const int CompassMarkCount = 13;
        private const float ReticleBoxHalf = 80f;
        private const float CompassHalfWidth = 210f;
        private const float CompassLabelHalfWidth = 15f;

        private static readonly string[] DegreeStrings = BuildDegreeStrings();
        private static readonly string[] CompassCardinals = BuildCompassMarkStrings();
        private static readonly string[] IntStrings = BuildIntStrings(301);

        [Header("UI Toolkit")]
        [SerializeField] private UIDocument uiDocument;
        [SerializeField] private VisualTreeAsset hudLayout;
        [SerializeField] private PanelSettings panelSettings;
        [SerializeField] private bool tickModelTimers = true;

        private sealed class KillfeedRowRefs
        {
            public VisualElement Root;
            public Label Killer;
            public Label Weapon;
            public Label Victim;
            public bool LastVisible;
            public bool LastIsMe;
            public bool LastTeamkill;
            public string LastKiller;
            public string LastWeapon;
            public string LastVictim;
        }

        private sealed class FlagBadgeRefs
        {
            public VisualElement Root;
            public Label Letter;
            public VisualElement ProgressFill;
            public bool LastVisible;
            public TeamSide LastOwner;
            public bool LastOurs;
            public string LastId;
            public VisualElement Lock;
            public bool LastLocked;
            public int LastOpensIn;
            public float LastProgress = float.NaN;
        }

        private sealed class SquadRowRefs
        {
            public VisualElement Root;
            public Label Role;
            public Label Name;
            public Label HpText;
            public VisualElement HpFill;
            public bool LastVisible;
            public bool LastAlive = true;
            public string LastRole;
            public string LastName;
            public int LastHpInt = -1;
        }

        private HudModel _model;
        private HudOverlays _overlays;
        private bool _isBound;
        private Font _uiFont;
        private PanelSettings _runtimePanelSettings;

        // Bound UI elements
        private VisualElement _hudRoot;
        private VisualElement _lowHpVignette;
        private VisualElement _outsideTint;

        // Compass
        private readonly Label[] _compassMarks = new Label[CompassMarkCount];
        private readonly string[] _lastMarkText = new string[CompassMarkCount];
        private readonly bool[] _lastMarkCard = new bool[CompassMarkCount];
        private Label _compassReadout;
        private float _lastCompassHeading = float.NaN;
        private int _lastCompassReadoutInt = -1;

        // Top bar (War & Battle)
        private VisualElement _warTop;
        private VisualElement _ticketsBlueBox;
        private VisualElement _ticketsBlueFill;
        private Label _ticketsBlueVal;
        private VisualElement _warFlagsContainer;
        private Label _matchClockWar;
        private VisualElement _ticketsRedBox;
        private VisualElement _ticketsRedFill;
        private Label _ticketsRedVal;
        private readonly List<FlagBadgeRefs> _flagPool = new List<FlagBadgeRefs>(HudModel.MaxFlags);

        private VisualElement _battleTop;
        private Label _aliveCountLabel;
        private Label _killsCountLabel;
        private Label _matchClockBattle;
        private Label _zoneLabel;
        private VisualElement _zonePill;

        // Capture bar
        private VisualElement _captureBar;
        private Label _captureBadge;
        private Label _captureTitle;
        private VisualElement _captureRedFill;
        private VisualElement _captureBlueFill;
        private Label _captureCount;

        // Alerts
        private VisualElement _outsideNotice;
        private Label _outsideText;
        private VisualElement _toastBox;
        private Label _toastLabel;
        private VisualElement _actionProgressBox;
        private Label _actionProgressLabel;
        private VisualElement _killerBanner;
        private Label _killerNameLabel;
        private Label _killerSubLabel;

        // Right column
        private MinimapElement _minimap;
        private VisualElement _killfeedContainer;
        private readonly List<KillfeedRowRefs> _killfeedPool = new List<KillfeedRowRefs>(8);

        // Squad
        private VisualElement _squadPanel;
        private Label _squadTitle;
        private VisualElement _squadList;
        private readonly List<SquadRowRefs> _squadPool = new List<SquadRowRefs>(HudModel.MaxSquadMembers);

        // Center reticle & hitmarker
        private VisualElement _crosshair;
        private VisualElement _crossTop;
        private VisualElement _crossBottom;
        private VisualElement _crossLeft;
        private VisualElement _crossRight;
        private HitmarkerElement _hitmarker;
        private Label _damageLabel;

        // Bottom Vitals / Weapons / Money
        private VisualElement _vitalsBox;
        private VisualElement _armorBadge;
        private Label _armorLabel;
        private VisualElement _armorBarFill;
        private VisualElement _helmetBadge;
        private Label _helmetLabel;
        private VisualElement _helmetBarFill;
        private VisualElement _hpBarFill;
        private Label _hpLabel;
        private readonly Label[] _itemPills = new Label[6];
        private VisualElement _weaponsBox;
        private readonly VisualElement[] _slotBoxes = new VisualElement[3];
        private readonly Label[] _slotLabels = new Label[3];
        private VisualElement _ammoBox;
        private Label _ammoMag;
        private Label _ammoReserve;
        private Label _ammoMeta;
        private VisualElement _moneyBox;
        private Label _moneyValue;

        // Dirty-check cache
        private int _lastCombatHudState = -1;
        private int _lastModeState = -1;
        private int _lastHpInt = -1;
        private float _lastHpRatio = float.NaN;
        private int _lastLowHpState = -1;
        private int _lastArmorLevel = -1;
        private float _lastArmorRatio = float.NaN;
        private int _lastHelmetLevel = -1;
        private float _lastHelmetRatio = float.NaN;
        private int _lastFrag = -1;
        private int _lastSmoke = -1;
        private int _lastFlash = -1;
        private int _lastMine = -1;
        private int _lastBandage = -1;
        private int _lastMedkit = -1;
        private int _lastActiveItem = -1;
        private int _lastMoney = -1;
        private readonly string[] _lastSlotTexts = new string[3];
        private readonly bool[] _lastSlotActive = new bool[3];
        private int _lastMag = -1;
        private int _lastReserve = -1;
        private string _lastWeaponMeta = string.Empty;
        private bool _lastMagEmpty;
        private int _lastHasWeaponState = -1;
        private TeamSide _lastMySide = (TeamSide)(-1);
        private int _lastTicketsBlue = -1;
        private int _lastTicketsRed = -1;
        private int _lastMaxTickets = -1;
        private int _lastTimeSecondsInt = -1;
        private int _lastShowClockState = -1;
        private int _lastAliveCount = -1;
        private int _lastKills = -1;
        private bool _lastZoneShrinking;
        private int _lastZoneTimeInt = -1;
        private MatchPhase _lastPhase = (MatchPhase)(-1);
        private float _lastGapPx = float.NaN;
        private bool _lastShowCrosshair = true;
        private bool _lastAdsDim;
        private int _lastHitDamage = -1;
        private HitmarkerKind _lastDamageKind;
        private bool _lastDamageArmor;
        private string _lastToastText;
        private string _lastActionProgressText;
        private int _lastOutsideDistInt = -1;
        private bool _lastKillerActive;
        private string _lastKillerName;
        private string _lastKillerSub;
        private bool _lastCaptureActive;
        private bool _lastCaptureContested;
        private string _lastCaptureId;
        private string _lastCaptureTitle;
        private float _lastCaptureProgress = float.NaN;
        private int _lastCaptureBlue = -1;
        private int _lastCaptureRed = -1;
        private int _lastKillfeedVersion = -1;
        private string _lastSquadTitle;
        private int _lastSquadCount = -1;

        public HudModel Model
        {
            get
            {
                if (_model == null)
                {
                    _model = new HudModel();
                }

                return _model;
            }
            set => Bind(value);
        }

        public bool IsBound => _isBound;
        /// <summary>Lớp phủ dựng bằng mã (ống ngắm, áp chế, mũi tên hướng bị bắn, đầu lâu, cửa hàng); null khi chưa gắn UXML.</summary>
        public HudOverlays Overlays => _overlays;
        public int KillfeedPoolCount => _killfeedPool.Count;

        public VisualElement GetKillfeedRowElement(int index)
        {
            return index >= 0 && index < _killfeedPool.Count ? _killfeedPool[index].Root : null;
        }

        private void OnEnable()
        {
            EnsureInitialized();
            Refresh();
        }

        private void OnDisable()
        {
            _isBound = false;
        }

        private void OnDestroy()
        {
            UnbindTactical();
            if (_runtimePanelSettings != null)
            {
                if (Application.isPlaying)
                {
                    Destroy(_runtimePanelSettings);
                }
                else
                {
                    DestroyImmediate(_runtimePanelSettings);
                }

                _runtimePanelSettings = null;
            }

            if (_uiFont != null)
            {
                if (Application.isPlaying)
                {
                    Destroy(_uiFont);
                }
                else
                {
                    DestroyImmediate(_uiFont);
                }

                _uiFont = null;
            }
        }

        private void Update()
        {
            if (uiDocument != null)
            {
                EnsureInitialized();
            }

            if (!_isBound)
            {
                return;
            }

            if (tickModelTimers && Application.isPlaying && _model != null)
            {
                _model.TickTimers(Time.unscaledDeltaTime);
            }

            Refresh();
        }

        public void Bind(HudModel model)
        {
            _model = model ?? new HudModel();
            ResetCache();
            EnsureInitialized();
            Refresh();
        }

        /// <summary>
        /// Binds an already-cloned UXML root (useful for unit tests without a full scene UIDocument).
        /// </summary>
        public void BindRoot(VisualElement root, HudModel model = null)
        {
            if (model != null)
            {
                _model = model;
            }
            else if (_model == null)
            {
                _model = new HudModel();
            }

            ResetCache();
            CacheElements(root);
            Refresh();
        }

        public void EnsureInitialized()
        {
            if (uiDocument == null)
            {
                uiDocument = GetComponent<UIDocument>();
            }

            if (uiDocument == null)
            {
                uiDocument = gameObject.AddComponent<UIDocument>();
            }

            if (uiDocument.panelSettings == null)
            {
                if (panelSettings != null)
                {
                    uiDocument.panelSettings = panelSettings;
                }
                else
                {
                    _runtimePanelSettings = ScriptableObject.CreateInstance<PanelSettings>();
                    TacticalUi.EnsureTheme(_runtimePanelSettings);
                    _runtimePanelSettings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
                    _runtimePanelSettings.referenceResolution = new Vector2Int(1920, 1080);
                    _runtimePanelSettings.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
                    _runtimePanelSettings.match = 0.5f;
                    uiDocument.panelSettings = _runtimePanelSettings;
                }
            }

            if (uiDocument.visualTreeAsset == null && hudLayout != null)
            {
                uiDocument.visualTreeAsset = hudLayout;
            }

            VisualElement root = uiDocument.rootVisualElement;
            if (root == null)
            {
                return;
            }

            VisualElement existingHudRoot = root.Q<VisualElement>("hud-root");
            if (_isBound && _hudRoot != null && existingHudRoot == _hudRoot)
            {
                return;
            }

            if (existingHudRoot == null && hudLayout != null)
            {
                root.Clear();
                hudLayout.CloneTree(root);
                existingHudRoot = root.Q<VisualElement>("hud-root");
            }

            if (existingHudRoot != null)
            {
                ResetCache();
                CacheElements(root);
            }
        }

        private void CacheElements(VisualElement root)
        {
            root.pickingMode = PickingMode.Ignore;
            _hudRoot = root.Q<VisualElement>("hud-root") ?? root;
            _hudRoot.pickingMode = PickingMode.Ignore;

            EnsureVietnameseFont(_hudRoot);

            _lowHpVignette = _hudRoot.Q<VisualElement>("lowhp-vignette");
            _outsideTint = _hudRoot.Q<VisualElement>("outside-tint");

            // Compass
            VisualElement compass = _hudRoot.Q<VisualElement>("compass");
            VisualElement marksContainer = _hudRoot.Q<VisualElement>("compass-marks");
            if (marksContainer != null)
            {
                marksContainer.Clear();
                for (int i = 0; i < CompassMarkCount; i++)
                {
                    var mark = new Label();
                    mark.pickingMode = PickingMode.Ignore;
                    mark.AddToClassList("b-compass-mark");
                    marksContainer.Add(mark);
                    _compassMarks[i] = mark;
                    _lastMarkText[i] = null;
                    _lastMarkCard[i] = false;
                }
            }

            _compassReadout = _hudRoot.Q<Label>("compass-readout");
            if (compass != null)
            {
                compass.pickingMode = PickingMode.Ignore;
            }

            // Top bar (War)
            _warTop = _hudRoot.Q<VisualElement>("war-top");
            _ticketsBlueBox = _hudRoot.Q<VisualElement>("tickets-blue");
            _ticketsBlueFill = _hudRoot.Q<VisualElement>("tickets-blue-fill");
            _ticketsBlueVal = _hudRoot.Q<Label>("tickets-blue-val");
            _warFlagsContainer = _hudRoot.Q<VisualElement>("war-flags");
            _matchClockWar = _hudRoot.Q<Label>("match-clock-war");
            _ticketsRedBox = _hudRoot.Q<VisualElement>("tickets-red");
            _ticketsRedFill = _hudRoot.Q<VisualElement>("tickets-red-fill");
            _ticketsRedVal = _hudRoot.Q<Label>("tickets-red-val");

            BuildFlagPool();

            // Top bar (Battle)
            _battleTop = _hudRoot.Q<VisualElement>("battle-top");
            _aliveCountLabel = _hudRoot.Q<Label>("alive-count");
            _killsCountLabel = _hudRoot.Q<Label>("kills-count");
            _matchClockBattle = _hudRoot.Q<Label>("match-clock-battle");
            _zonePill = _hudRoot.Q<VisualElement>("zone-pill");
            _zoneLabel = _hudRoot.Q<Label>("zone-label");

            // Capture bar
            _captureBar = _hudRoot.Q<VisualElement>("capture-bar");
            _captureBadge = _hudRoot.Q<Label>("capture-badge");
            _captureTitle = _hudRoot.Q<Label>("capture-title");
            _captureRedFill = _hudRoot.Q<VisualElement>("capture-bar-red");
            _captureBlueFill = _hudRoot.Q<VisualElement>("capture-bar-blue");
            _captureCount = _hudRoot.Q<Label>("capture-count");

            // Alerts
            _outsideNotice = _hudRoot.Q<VisualElement>("outside-notice");
            _outsideText = _hudRoot.Q<Label>("outside-text");
            _toastBox = _hudRoot.Q<VisualElement>("toast-box");
            _toastLabel = _hudRoot.Q<Label>("toast-label");
            _actionProgressBox = _hudRoot.Q<VisualElement>("action-progress");
            _actionProgressLabel = _hudRoot.Q<Label>("action-progress-label");
            _killerBanner = _hudRoot.Q<VisualElement>("killer-banner");
            _killerNameLabel = _hudRoot.Q<Label>("killer-name");
            _killerSubLabel = _hudRoot.Q<Label>("killer-sub");

            // Minimap
            VisualElement minimapFrame = _hudRoot.Q<VisualElement>("minimap-frame");
            if (minimapFrame != null)
            {
                minimapFrame.Clear();
                _minimap = new MinimapElement();
                minimapFrame.Add(_minimap);
            }

            // Killfeed pool
            _killfeedContainer = _hudRoot.Q<VisualElement>("killfeed");
            EnsureKillfeedPool(Model.MaxKillfeed);

            // Squad pool
            _squadPanel = _hudRoot.Q<VisualElement>("squad-panel");
            _squadTitle = _hudRoot.Q<Label>("squad-title");
            _squadList = _hudRoot.Q<VisualElement>("squad-list");
            BuildSquadPool();

            // Reticle & hitmarker
            _crosshair = _hudRoot.Q<VisualElement>("crosshair");
            _crossTop = _hudRoot.Q<VisualElement>("cross-top");
            _crossBottom = _hudRoot.Q<VisualElement>("cross-bottom");
            _crossLeft = _hudRoot.Q<VisualElement>("cross-left");
            _crossRight = _hudRoot.Q<VisualElement>("cross-right");

            VisualElement hitmarkerFrame = _hudRoot.Q<VisualElement>("hitmarker-frame");
            if (hitmarkerFrame != null)
            {
                hitmarkerFrame.Clear();
                _hitmarker = new HitmarkerElement();
                hitmarkerFrame.Add(_hitmarker);
            }

            _damageLabel = _hudRoot.Q<Label>("damage-label");

            // Bottom vitals / weapons / money
            _vitalsBox = _hudRoot.Q<VisualElement>("vitals-box");
            _armorBadge = _hudRoot.Q<VisualElement>("armor-badge");
            _armorLabel = _hudRoot.Q<Label>("armor-label");
            _armorBarFill = _hudRoot.Q<VisualElement>("armor-bar-fill");
            _helmetBadge = _hudRoot.Q<VisualElement>("helmet-badge");
            _helmetLabel = _hudRoot.Q<Label>("helmet-label");
            _helmetBarFill = _hudRoot.Q<VisualElement>("helmet-bar-fill");
            _hpBarFill = _hudRoot.Q<VisualElement>("hp-bar-fill");
            _hpLabel = _hudRoot.Q<Label>("hp-label");

            _itemPills[0] = _hudRoot.Q<Label>("item-frag");
            _itemPills[1] = _hudRoot.Q<Label>("item-smoke");
            _itemPills[2] = _hudRoot.Q<Label>("item-flash");
            _itemPills[3] = _hudRoot.Q<Label>("item-mine");
            _itemPills[4] = _hudRoot.Q<Label>("item-bandage");
            _itemPills[5] = _hudRoot.Q<Label>("item-medkit");

            _weaponsBox = _hudRoot.Q<VisualElement>("weapons-box");
            _slotBoxes[0] = _hudRoot.Q<VisualElement>("slot-1");
            _slotBoxes[1] = _hudRoot.Q<VisualElement>("slot-2");
            _slotBoxes[2] = _hudRoot.Q<VisualElement>("slot-3");
            _slotLabels[0] = _hudRoot.Q<Label>("slot-1-label");
            _slotLabels[1] = _hudRoot.Q<Label>("slot-2-label");
            _slotLabels[2] = _hudRoot.Q<Label>("slot-3-label");

            _ammoBox = _hudRoot.Q<VisualElement>("ammo-box");
            _ammoMag = _hudRoot.Q<Label>("ammo-mag");
            _ammoReserve = _hudRoot.Q<Label>("ammo-reserve");
            _ammoMeta = _hudRoot.Q<Label>("ammo-meta");

            _moneyBox = _hudRoot.Q<VisualElement>("money-box");
            _moneyValue = _hudRoot.Q<Label>("money-value");

            _overlays = new HudOverlays();
            _overlays.Attach(_hudRoot);
            BuildXpFeed();
            BuildMountHeat(); // HudView.MountHeat.cs
            BuildKillFeel(); // W23 (HudView.KillFeel.cs)
            BindTactical(root);
            BuildAccess(); // U4-ACCESS (HudView.Access.cs)

            _isBound = true;
        }

        private void EnsureVietnameseFont(VisualElement root)
        {
            if (_uiFont == null)
            {
                _uiFont = Font.CreateDynamicFontFromOSFont(
                    new[] { "Helvetica Neue", "Arial", "Segoe UI", "Liberation Sans", "DejaVu Sans" },
                    14);
            }

            if (_uiFont != null)
            {
                root.style.unityFontDefinition = new StyleFontDefinition(_uiFont);
            }
        }

        private void BuildFlagPool()
        {
            _flagPool.Clear();
            if (_warFlagsContainer == null)
            {
                return;
            }

            _warFlagsContainer.Clear();
            for (int i = 0; i < HudModel.MaxFlags; i++)
            {
                var badge = new VisualElement();
                badge.pickingMode = PickingMode.Ignore;
                badge.AddToClassList("w-flag");
                badge.AddToClassList("neutral");
                badge.style.display = DisplayStyle.None;

                var letter = new Label();
                letter.pickingMode = PickingMode.Ignore;
                letter.AddToClassList("w-flag-letter");

                var barTrack = new VisualElement();
                barTrack.pickingMode = PickingMode.Ignore;
                barTrack.AddToClassList("w-flag-prog-track");

                var barFill = new VisualElement();
                barFill.pickingMode = PickingMode.Ignore;
                barFill.AddToClassList("w-flag-prog-fill");

                barTrack.Add(barFill);
                badge.Add(letter);
                badge.Add(barTrack);
                var lockIcon = new VisualElement();
                lockIcon.pickingMode = PickingMode.Ignore;
                lockIcon.AddToClassList("w-flag-lock");
                lockIcon.style.position = Position.Absolute;
                lockIcon.style.right = -3f;
                lockIcon.style.top = -5f;
                lockIcon.style.width = 12f;
                lockIcon.style.height = 14f;
                lockIcon.style.display = DisplayStyle.None;
                lockIcon.generateVisualContent += c => MinimapElement.DrawLock(c.painter2D, 6f, 7f, 5f);
                badge.Add(lockIcon);
                _warFlagsContainer.Add(badge);

                _flagPool.Add(new FlagBadgeRefs
                {
                    Root = badge,
                    Letter = letter,
                    ProgressFill = barFill,
                    Lock = lockIcon,
                    LastVisible = false,
                    LastOwner = TeamSide.None,
                    LastOurs = false
                });
            }
        }

        private void EnsureKillfeedPool(int requiredCount)
        {
            if (_killfeedContainer == null)
            {
                return;
            }

            int target = Mathf.Max(HudModel.DefaultMaxKillfeed, requiredCount);
            if (_killfeedPool.Count >= target)
            {
                return;
            }

            while (_killfeedPool.Count < target)
            {
                var row = new VisualElement();
                row.pickingMode = PickingMode.Ignore;
                row.AddToClassList("b-feed-row");
                row.style.display = DisplayStyle.None;

                var killer = new Label();
                killer.pickingMode = PickingMode.Ignore;
                killer.AddToClassList("b-feed-killer");

                var weapon = new Label();
                weapon.pickingMode = PickingMode.Ignore;
                weapon.AddToClassList("b-feed-weapon");

                var victim = new Label();
                victim.pickingMode = PickingMode.Ignore;
                victim.AddToClassList("b-feed-victim");

                row.Add(killer);
                row.Add(weapon);
                row.Add(victim);
                _killfeedContainer.Add(row);

                _killfeedPool.Add(new KillfeedRowRefs
                {
                    Root = row,
                    Killer = killer,
                    Weapon = weapon,
                    Victim = victim,
                    LastVisible = false
                });
            }
        }

        private void BuildSquadPool()
        {
            _squadPool.Clear();
            if (_squadList == null)
            {
                return;
            }

            _squadList.Clear();
            for (int i = 0; i < HudModel.MaxSquadMembers; i++)
            {
                var row = new VisualElement();
                row.pickingMode = PickingMode.Ignore;
                row.AddToClassList("b-mate-row");
                row.style.display = DisplayStyle.None;

                var topLine = new VisualElement();
                topLine.pickingMode = PickingMode.Ignore;
                topLine.AddToClassList("b-mate-top");

                var role = new Label();
                role.pickingMode = PickingMode.Ignore;
                role.AddToClassList("b-mate-role");

                var nameLbl = new Label();
                nameLbl.pickingMode = PickingMode.Ignore;
                nameLbl.AddToClassList("b-mate-name");

                var hpText = new Label();
                hpText.pickingMode = PickingMode.Ignore;
                hpText.AddToClassList("b-mate-hp-text");

                topLine.Add(role);
                topLine.Add(nameLbl);
                topLine.Add(hpText);

                var track = new VisualElement();
                track.pickingMode = PickingMode.Ignore;
                track.AddToClassList("b-mate-track");

                var fill = new VisualElement();
                fill.pickingMode = PickingMode.Ignore;
                fill.AddToClassList("b-mate-fill");
                track.Add(fill);

                row.Add(topLine);
                row.Add(track);
                _squadList.Add(row);

                _squadPool.Add(new SquadRowRefs
                {
                    Root = row,
                    Role = role,
                    Name = nameLbl,
                    HpText = hpText,
                    HpFill = fill,
                    LastVisible = false,
                    LastAlive = true
                });
            }
        }

        public void Refresh()
        {
            if (!_isBound || _hudRoot == null || _model == null)
            {
                return;
            }

            HudModel m = _model;
            UpdateCompass(m);
            UpdateTopBar(m);
            UpdateCaptureBar(m);
            UpdateKillfeed(m);
            UpdateMinimap(m);
            UpdateSquad(m);
            UpdateReticleAndHitmarker(m);
            UpdateVitalsAndWeapons(m);
            UpdateAlerts(m);
            UpdateXpFeed(m);
            UpdateMountHeat(); // HudView.MountHeat.cs
            UpdateKillFeel(m); // W23 (HudView.KillFeel.cs)
            UpdateTactical(m);
            UpdateAccess(m); // U4-ACCESS (HudView.Access.cs)
            if (_overlays != null)
            {
                Rect hudRect = _hudRoot.layout;
                _overlays.Update(m, Application.isPlaying ? Time.unscaledDeltaTime : 0.016f, hudRect.width, hudRect.height);
            }
        }

        private void UpdateCompass(HudModel m)
        {
            float heading = HudModel.ComputeCompassHeadingDegrees(m.CompassYawRad);
            if (!float.IsNaN(_lastCompassHeading) && Mathf.Abs(heading - _lastCompassHeading) < 0.05f)
            {
                return;
            }

            _lastCompassHeading = heading;

            for (int n = 0; n < CompassMarkCount; n++)
            {
                Label el = _compassMarks[n];
                if (el == null)
                {
                    continue;
                }

                float d = -90f + n * 15f;
                int stepIndex = Mathf.RoundToInt((((heading + d + 360f) % 360f) / 15f)) % 24;
                if (stepIndex < 0)
                {
                    stepIndex += 24;
                }

                float deg = stepIndex * 15f;
                float off = ((deg - heading + 540f) % 360f) - 180f;
                float leftPx = CompassHalfWidth + (off / 90f) * CompassHalfWidth - CompassLabelHalfWidth;
                el.style.left = leftPx;

                string label = CompassLabel(stepIndex);
                if (!string.Equals(_lastMarkText[n], label, StringComparison.Ordinal))
                {
                    _lastMarkText[n] = label;
                    el.text = label;
                    bool isCard = label.Length == 1 && label != "·";
                    if (isCard != _lastMarkCard[n])
                    {
                        _lastMarkCard[n] = isCard;
                        el.EnableInClassList("card", isCard);
                    }
                }
            }

            if (_compassReadout != null)
            {
                int rounded = Mathf.Clamp(Mathf.RoundToInt(heading), 0, 360);
                if (rounded != _lastCompassReadoutInt)
                {
                    _lastCompassReadoutInt = rounded;
                    _compassReadout.text = DegreeStrings[rounded];
                }
            }
        }

        private void UpdateTopBar(HudModel m)
        {
            int modeState = m.IsNavalMode ? 2 : m.IsWarMode ? 1 : 0;
            if (modeState != _lastModeState)
            {
                _lastModeState = modeState;
                if (_warTop != null)
                {
                    _warTop.style.display = modeState == 1 ? DisplayStyle.Flex : DisplayStyle.None;
                }

                if (_battleTop != null)
                {
                    _battleTop.style.display = modeState == 0 ? DisplayStyle.Flex : DisplayStyle.None;
                }
            }

            int showClockState = m.HasTimeLimit ? 1 : 0;
            if (showClockState != _lastShowClockState)
            {
                _lastShowClockState = showClockState;
                DisplayStyle clockDisplay = m.HasTimeLimit ? DisplayStyle.Flex : DisplayStyle.None;
                SetClockVisible(_matchClockWar, clockDisplay);
                SetClockVisible(_matchClockBattle, clockDisplay);
            }

            int timeInt = Mathf.Max(0, Mathf.FloorToInt(m.TimeLeftSeconds));
            if (timeInt != _lastTimeSecondsInt)
            {
                _lastTimeSecondsInt = timeInt;
                string timeText = HudModel.FormatTimeMmSs(m.TimeLeftSeconds);
                if (_matchClockWar != null)
                {
                    _matchClockWar.text = timeText;
                }

                if (_matchClockBattle != null)
                {
                    _matchClockBattle.text = timeText;
                }
            }

            if (m.IsWarMode)
            {
                if (m.MySide != _lastMySide)
                {
                    _lastMySide = m.MySide;
                    _ticketsBlueBox?.EnableInClassList("mine", m.MySide == TeamSide.Blue);
                    _ticketsRedBox?.EnableInClassList("mine", m.MySide == TeamSide.Red);
                }

                int maxTickets = Mathf.Max(1, Mathf.Max(m.MaxTickets, Mathf.Max(m.TicketsBlue, m.TicketsRed)));
                if (m.TicketsBlue != _lastTicketsBlue || maxTickets != _lastMaxTickets)
                {
                    _lastTicketsBlue = m.TicketsBlue;
                    if (_ticketsBlueVal != null)
                    {
                        _ticketsBlueVal.text = m.TicketsBlue.ToString();
                    }

                    if (_ticketsBlueFill != null)
                    {
                        float pct = Mathf.Clamp01((float)m.TicketsBlue / maxTickets) * 100f;
                        _ticketsBlueFill.style.width = new Length(pct, LengthUnit.Percent);
                    }
                }

                if (m.TicketsRed != _lastTicketsRed || maxTickets != _lastMaxTickets)
                {
                    _lastTicketsRed = m.TicketsRed;
                    if (_ticketsRedVal != null)
                    {
                        _ticketsRedVal.text = m.TicketsRed.ToString();
                    }

                    if (_ticketsRedFill != null)
                    {
                        float pct = Mathf.Clamp01((float)m.TicketsRed / maxTickets) * 100f;
                        _ticketsRedFill.style.width = new Length(pct, LengthUnit.Percent);
                    }
                }

                _lastMaxTickets = maxTickets;
                UpdateFlagBar(m);
            }
            else
            {
                if (m.AliveCount != _lastAliveCount)
                {
                    _lastAliveCount = m.AliveCount;
                    if (_aliveCountLabel != null)
                    {
                        _aliveCountLabel.text = Loc.Tr("{0} còn sống", m.AliveCount);
                    }
                }

                if (m.Kills != _lastKills)
                {
                    _lastKills = m.Kills;
                    if (_killsCountLabel != null)
                    {
                        _killsCountLabel.text = Loc.Tr("{0} hạ gục", m.Kills);
                    }
                }

                int zTime = Mathf.Max(0, Mathf.FloorToInt(m.ZoneTimeLeftSeconds));
                if (m.Phase != _lastPhase || m.ZoneShrinking != _lastZoneShrinking || zTime != _lastZoneTimeInt)
                {
                    _lastPhase = m.Phase;
                    _lastZoneShrinking = m.ZoneShrinking;
                    _lastZoneTimeInt = zTime;

                    if (_zonePill != null)
                    {
                        _zonePill.EnableInClassList("shrinking", m.Phase == MatchPhase.Battle && m.ZoneShrinking);
                        _zonePill.EnableInClassList("prep", m.Phase == MatchPhase.Prep);
                    }

                    if (_zoneLabel != null)
                    {
                        if (m.Phase == MatchPhase.Prep)
                        {
                            _zoneLabel.text = Loc.Tr("Chuẩn bị · {0}s · B cửa hàng", timeInt);
                        }
                        else if (m.ZoneShrinking)
                        {
                            _zoneLabel.text = Loc.Tr("Vùng an toàn đang thu hẹp · {0}s", zTime);
                        }
                        else
                        {
                            _zoneLabel.text = Loc.Tr("Vùng thu hẹp sau {0}s", zTime);
                        }
                    }
                }
            }
        }

        private void UpdateFlagBar(HudModel m)
        {
            int count = Mathf.Min(m.Flags.Count, _flagPool.Count);
            for (int i = 0; i < _flagPool.Count; i++)
            {
                FlagBadgeRefs badge = _flagPool[i];
                bool visible = i < count;
                if (visible != badge.LastVisible)
                {
                    badge.LastVisible = visible;
                    badge.Root.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
                }

                if (!visible)
                {
                    continue;
                }

                FlagState flag = m.Flags[i];
                string id = flag.Id ?? string.Empty;
                if (!string.Equals(badge.LastId, id, StringComparison.Ordinal) || flag.OpensIn != badge.LastOpensIn)
                {
                    badge.LastId = id;
                    badge.LastOpensIn = flag.OpensIn;
                    badge.Letter.text = flag.OpensIn > 0 ? id + " " + flag.OpensIn : id;
                }

                if (flag.Locked != badge.LastLocked)
                {
                    badge.LastLocked = flag.Locked;
                    badge.Lock.style.display = flag.Locked ? DisplayStyle.Flex : DisplayStyle.None;
                    badge.Root.EnableInClassList("locked", flag.Locked);
                    badge.Root.style.opacity = flag.Locked ? 0.5f : 1f;
                    badge.Root.style.scale = new Scale(flag.Locked ? new Vector3(0.85f, 0.85f, 1f) : Vector3.one);
                }

                if (flag.Owner != badge.LastOwner)
                {
                    badge.LastOwner = flag.Owner;
                    badge.Root.EnableInClassList("blue", flag.Owner == TeamSide.Blue);
                    badge.Root.EnableInClassList("red", flag.Owner == TeamSide.Red);
                    badge.Root.EnableInClassList("neutral", flag.Owner == TeamSide.None);
                }

                bool ours = flag.Owner != TeamSide.None && flag.Owner == m.MySide;
                if (ours != badge.LastOurs)
                {
                    badge.LastOurs = ours;
                    badge.Root.EnableInClassList("ours", ours);
                }

                float quantizedProg = Mathf.Round(flag.Progress * 20f) * 0.05f;
                if (!Mathf.Approximately(quantizedProg, badge.LastProgress))
                {
                    badge.LastProgress = quantizedProg;
                    bool showProg = flag.Owner == TeamSide.None && Mathf.Abs(quantizedProg) > 0.01f;
                    badge.ProgressFill.style.display = showProg ? DisplayStyle.Flex : DisplayStyle.None;
                    if (showProg)
                    {
                        badge.ProgressFill.style.width = new Length(Mathf.Clamp01(Mathf.Abs(quantizedProg)) * 100f, LengthUnit.Percent);
                        badge.ProgressFill.EnableInClassList("blue", quantizedProg > 0f);
                        badge.ProgressFill.EnableInClassList("red", quantizedProg < 0f);
                    }
                }
            }
        }

        private void UpdateCaptureBar(HudModel m)
        {
            if (_captureBar == null)
            {
                return;
            }

            CaptureState cap = m.Capture;
            bool show = m.IsAlive && cap.Active;
            if (show != _lastCaptureActive)
            {
                _lastCaptureActive = show;
                _captureBar.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            }

            if (!show)
            {
                return;
            }

            bool contested = cap.BlueCount > 0 && cap.RedCount > 0;
            if (contested != _lastCaptureContested)
            {
                _lastCaptureContested = contested;
                _captureBar.EnableInClassList("contested", contested);
            }

            if (!string.Equals(_lastCaptureId, cap.FlagId, StringComparison.Ordinal))
            {
                _lastCaptureId = cap.FlagId;
                if (_captureBadge != null)
                {
                    _captureBadge.text = cap.FlagId ?? string.Empty;
                }
            }

            string statusText;
            if (cap.IsSupplyNearby && string.IsNullOrEmpty(cap.FlagId))
            {
                statusText = Loc.Tr("Hòm đạn dã chiến · đang tiếp đạn");
            }
            else if (contested)
            {
                statusText = Loc.Tr("{0} · Đang giằng co!", cap.FlagName);
            }
            else if (cap.Owner == m.MySide && Mathf.Abs(cap.Progress) >= 0.99f)
            {
                statusText = Loc.Tr("{0} · Phe mình đang giữ", cap.FlagName);
            }
            else if (cap.Owner != TeamSide.None && cap.Owner != m.MySide)
            {
                statusText = Loc.Tr("{0} · Đang hạ cờ địch…", cap.FlagName);
            }
            else
            {
                statusText = Loc.Tr("{0} · Đang chiếm…", cap.FlagName);
            }

            if (!string.Equals(_lastCaptureTitle, statusText, StringComparison.Ordinal))
            {
                _lastCaptureTitle = statusText;
                if (_captureTitle != null)
                {
                    _captureTitle.text = statusText;
                }
            }

            if (!Mathf.Approximately(cap.Progress, _lastCaptureProgress))
            {
                _lastCaptureProgress = cap.Progress;
                float redPct = Mathf.Clamp01(Mathf.Max(0f, -cap.Progress)) * 50f;
                float bluePct = Mathf.Clamp01(Mathf.Max(0f, cap.Progress)) * 50f;
                if (_captureRedFill != null)
                {
                    _captureRedFill.style.width = new Length(redPct, LengthUnit.Percent);
                }

                if (_captureBlueFill != null)
                {
                    _captureBlueFill.style.width = new Length(bluePct, LengthUnit.Percent);
                }
            }

            if (cap.BlueCount != _lastCaptureBlue || cap.RedCount != _lastCaptureRed)
            {
                _lastCaptureBlue = cap.BlueCount;
                _lastCaptureRed = cap.RedCount;
                if (_captureCount != null)
                {
                    _captureCount.text = Loc.Tr("{0} xanh · {1} đỏ", cap.BlueCount, cap.RedCount);
                }
            }
        }

        private void UpdateKillfeed(HudModel m)
        {
            if (_killfeedContainer == null)
            {
                return;
            }

            if (m.MaxKillfeed > _killfeedPool.Count)
            {
                EnsureKillfeedPool(m.MaxKillfeed);
            }

            if (m.KillfeedVersion == _lastKillfeedVersion)
            {
                return;
            }

            _lastKillfeedVersion = m.KillfeedVersion;

            IReadOnlyList<KillfeedEntry> feed = m.Killfeed;
            int visibleCount = Mathf.Min(feed.Count, _killfeedPool.Count);

            for (int i = 0; i < _killfeedPool.Count; i++)
            {
                KillfeedRowRefs row = _killfeedPool[i];
                bool visible = i < visibleCount;
                if (visible != row.LastVisible)
                {
                    row.LastVisible = visible;
                    row.Root.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
                }

                if (!visible)
                {
                    continue;
                }

                KillfeedEntry entry = feed[i];
                if (entry.IsLocalInvolved != row.LastIsMe)
                {
                    row.LastIsMe = entry.IsLocalInvolved;
                    row.Root.EnableInClassList("me", entry.IsLocalInvolved);
                }

                string killerText = entry.KillerName ?? string.Empty;
                if (!string.Equals(row.LastKiller, killerText, StringComparison.Ordinal))
                {
                    row.LastKiller = killerText;
                    row.Killer.text = killerText;
                    row.Killer.style.display = string.IsNullOrEmpty(killerText) ? DisplayStyle.None : DisplayStyle.Flex;
                }

                string baseWeapon = string.IsNullOrEmpty(entry.WeaponLabel) ? "—" : entry.WeaponLabel;
                string weaponText = entry.IsHeadshot
                    ? $"{baseWeapon}{TrHud("hud.comms.headshotSuffix", " · vào đầu", " · headshot")}"
                    : baseWeapon;
                if (entry.IsTeamkill)
                {
                    weaponText += $" · {TrHud("hud.killfeed.teamkill", "nhầm đồng đội", "team kill")}";
                }
                if (entry.IsTeamkill != row.LastTeamkill)
                {
                    row.LastTeamkill = entry.IsTeamkill;
                    row.Weapon.style.color = entry.IsTeamkill ? new StyleColor(new Color(1f, 0.36f, 0.3f)) : new StyleColor(StyleKeyword.Null);
                    row.Victim.style.color = entry.IsTeamkill ? new StyleColor(new Color(1f, 0.36f, 0.3f)) : new StyleColor(StyleKeyword.Null);
                }
                if (!string.Equals(row.LastWeapon, weaponText, StringComparison.Ordinal))
                {
                    row.LastWeapon = weaponText;
                    row.Weapon.text = weaponText;
                }

                string victimText = entry.VictimName ?? string.Empty;
                if (!string.Equals(row.LastVictim, victimText, StringComparison.Ordinal))
                {
                    row.LastVictim = victimText;
                    row.Victim.text = victimText;
                }
            }
        }

        private void UpdateMinimap(HudModel m)
        {
            _minimap?.Sync(m);
        }

        private void UpdateSquad(HudModel m)
        {
            if (_squadPanel == null)
            {
                return;
            }

            int count = Mathf.Min(m.SquadMembers.Count, _squadPool.Count);
            bool showPanel = count > 0;
            if (showPanel != (_lastSquadCount > 0))
            {
                _squadPanel.style.display = showPanel ? DisplayStyle.Flex : DisplayStyle.None;
            }

            _lastSquadCount = count;
            if (!showPanel)
            {
                return;
            }

            string title = m.SquadTitle ?? string.Empty;
            if (!string.Equals(_lastSquadTitle, title, StringComparison.Ordinal))
            {
                _lastSquadTitle = title;
                if (_squadTitle != null)
                {
                    _squadTitle.text = title;
                }
            }

            for (int i = 0; i < _squadPool.Count; i++)
            {
                SquadRowRefs row = _squadPool[i];
                bool visible = i < count;
                if (visible != row.LastVisible)
                {
                    row.LastVisible = visible;
                    row.Root.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
                }

                if (!visible)
                {
                    continue;
                }

                SquadMemberState mate = m.SquadMembers[i];
                if (mate.Alive != row.LastAlive)
                {
                    row.LastAlive = mate.Alive;
                    row.Root.EnableInClassList("dead", !mate.Alive);
                }

                string roleTag = mate.RoleTag ?? string.Empty;
                if (!string.Equals(row.LastRole, roleTag, StringComparison.Ordinal))
                {
                    row.LastRole = roleTag;
                    row.Role.text = roleTag;
                }

                string mateName = mate.Name ?? string.Empty;
                if (!string.Equals(row.LastName, mateName, StringComparison.Ordinal))
                {
                    row.LastName = mateName;
                    row.Name.text = mateName;
                }

                int hpInt = Mathf.Clamp(Mathf.RoundToInt(mate.Hp), 0, 100);
                if (hpInt != row.LastHpInt)
                {
                    row.LastHpInt = hpInt;
                    row.HpText.text = mate.InVehicle ? Loc.Tr("TĂNG") : IntStrings[hpInt];
                    row.HpFill.style.width = new Length(hpInt, LengthUnit.Percent);
                }
            }
        }

        private void UpdateReticleAndHitmarker(HudModel m)
        {
            bool canShowReticle = m.IsAlive && !m.InVehicle;
            bool showCrosshair = canShowReticle && !m.IsScoped && !(m.IsAiming && m.IsFirstPerson);

            if (_crosshair != null)
            {
                if (showCrosshair != _lastShowCrosshair)
                {
                    _lastShowCrosshair = showCrosshair;
                    _crosshair.style.display = showCrosshair ? DisplayStyle.Flex : DisplayStyle.None;
                }

                if (showCrosshair)
                {
                    bool adsDim = m.IsAiming;
                    if (adsDim != _lastAdsDim)
                    {
                        _lastAdsDim = adsDim;
                        _crosshair.EnableInClassList("ads", adsDim);
                    }

                    float viewportH = _hudRoot.layout.height > 1f ? _hudRoot.layout.height : 1080f;
                    float gap = HudModel.ComputeCrosshairGapPx(m.SpreadRad, m.FovDeg, viewportH);
                    if (float.IsNaN(_lastGapPx) || Mathf.Abs(gap - _lastGapPx) >= 0.05f)
                    {
                        _lastGapPx = gap;
                        if (_crossTop != null)
                        {
                            _crossTop.style.top = ReticleBoxHalf - gap - 10f;
                        }

                        if (_crossBottom != null)
                        {
                            _crossBottom.style.top = ReticleBoxHalf + gap;
                        }

                        if (_crossLeft != null)
                        {
                            _crossLeft.style.left = ReticleBoxHalf - gap - 10f;
                        }

                        if (_crossRight != null)
                        {
                            _crossRight.style.left = ReticleBoxHalf + gap;
                        }
                    }
                }
            }

            if (_hitmarker != null)
            {
                if (canShowReticle && m.HitKind != HitmarkerKind.None && m.HitmarkerRemaining > 0f)
                {
                    float duration = Mathf.Max(0.01f, m.HitmarkerDuration);
                    float opacity = Mathf.Clamp01(m.HitmarkerRemaining / duration);
                    _hitmarker.SetState(m.HitKind, m.HitArmor, opacity, HitmarkerAge(m), m.HitDamage, HitFriendly);
                }
                else
                {
                    _hitmarker.SetState(HitmarkerKind.None, false, 0f);
                }
            }

            if (_damageLabel != null)
            {
                bool showDmg = canShowReticle && m.HitDamage > 0 && m.DamageTextRemaining > 0f && m.HitKind != HitmarkerKind.Kill;
                DisplayStyle dmgDisplay = showDmg ? DisplayStyle.Flex : DisplayStyle.None;
                if (_damageLabel.style.display != dmgDisplay)
                {
                    _damageLabel.style.display = dmgDisplay;
                }

                if (showDmg)
                {
                    float fade = m.DamageTextRemaining < 0.30f ? Mathf.Clamp01(m.DamageTextRemaining / 0.30f) : 1f;
                    _damageLabel.style.opacity = fade;

                    if (m.HitDamage != _lastHitDamage)
                    {
                        _lastHitDamage = m.HitDamage;
                        _damageLabel.text = m.HitDamage.ToString();
                    }

                    if (m.HitKind != _lastDamageKind || m.HitArmor != _lastDamageArmor)
                    {
                        _lastDamageKind = m.HitKind;
                        _lastDamageArmor = m.HitArmor;
                        _damageLabel.EnableInClassList("head", m.HitKind == HitmarkerKind.Headshot && !m.HitArmor);
                        _damageLabel.EnableInClassList("armor", m.HitArmor);
                    }
                }
            }
        }

        private void UpdateVitalsAndWeapons(HudModel m)
        {
            bool showCombatHud = m.IsAlive && !m.InVehicle;
            int combatHudState = showCombatHud ? 1 : 0;
            if (combatHudState != _lastCombatHudState)
            {
                _lastCombatHudState = combatHudState;
                DisplayStyle combatDisplay = showCombatHud ? DisplayStyle.Flex : DisplayStyle.None;
                if (_vitalsBox != null) _vitalsBox.style.display = combatDisplay;
                if (_weaponsBox != null) _weaponsBox.style.display = combatDisplay;
                if (_moneyBox != null) _moneyBox.style.display = combatDisplay;
            }

            // Low HP vignette
            bool lowHp = m.IsAlive && m.Hp > 0f && m.Hp < 30f;
            int lowHpState = lowHp ? 1 : 0;
            if (lowHpState != _lastLowHpState)
            {
                _lastLowHpState = lowHpState;
                if (_lowHpVignette != null)
                {
                    _lowHpVignette.style.display = lowHp ? DisplayStyle.Flex : DisplayStyle.None;
                }

                _hpBarFill?.EnableInClassList("low", lowHp);
            }

            if (!showCombatHud)
            {
                return;
            }

            // HP bar
            float maxHp = Mathf.Max(1f, m.MaxHp);
            float clampedHp = Mathf.Clamp(m.Hp, 0f, maxHp);
            int hpInt = Mathf.CeilToInt(clampedHp);
            float hpPct = (clampedHp / maxHp) * 100f;

            if (hpInt != _lastHpInt)
            {
                _lastHpInt = hpInt;
                if (_hpLabel != null)
                {
                    _hpLabel.text = hpInt < IntStrings.Length ? IntStrings[hpInt] : hpInt.ToString();
                }
            }

            if (float.IsNaN(_lastHpRatio) || Mathf.Abs(hpPct - _lastHpRatio) >= 0.1f)
            {
                _lastHpRatio = hpPct;
                if (_hpBarFill != null)
                {
                    _hpBarFill.style.width = new Length(hpPct, LengthUnit.Percent);
                }
            }

            // Armor & helmet
            if (m.ArmorLevel != _lastArmorLevel)
            {
                _lastArmorLevel = m.ArmorLevel;
                if (_armorBadge != null)
                {
                    _armorBadge.EnableInClassList("on", m.ArmorLevel > 0);
                    _armorBadge.EnableInClassList("lv3", m.ArmorLevel >= 3);
                }

                if (_armorLabel != null)
                {
                    _armorLabel.text = m.ArmorLevel > 0 ? Loc.Tr("GIÁP Lv.{0}", m.ArmorLevel) : Loc.Tr("GIÁP –");
                }
            }

            float armorPct = m.ArmorLevel > 0 ? Mathf.Clamp01(m.ArmorRatio) * 100f : 0f;
            if (float.IsNaN(_lastArmorRatio) || Mathf.Abs(armorPct - _lastArmorRatio) >= 0.2f)
            {
                _lastArmorRatio = armorPct;
                if (_armorBarFill != null)
                {
                    _armorBarFill.style.display = m.ArmorLevel > 0 ? DisplayStyle.Flex : DisplayStyle.None;
                    _armorBarFill.style.width = new Length(armorPct, LengthUnit.Percent);
                }
            }

            if (m.HelmetLevel != _lastHelmetLevel)
            {
                _lastHelmetLevel = m.HelmetLevel;
                if (_helmetBadge != null)
                {
                    _helmetBadge.EnableInClassList("on", m.HelmetLevel > 0);
                    _helmetBadge.EnableInClassList("lv3", m.HelmetLevel >= 3);
                }

                if (_helmetLabel != null)
                {
                    _helmetLabel.text = m.HelmetLevel > 0 ? Loc.Tr("MŨ Lv.{0}", m.HelmetLevel) : Loc.Tr("MŨ –");
                }
            }

            float helmetPct = m.HelmetLevel > 0 ? Mathf.Clamp01(m.HelmetRatio) * 100f : 0f;
            if (float.IsNaN(_lastHelmetRatio) || Mathf.Abs(helmetPct - _lastHelmetRatio) >= 0.2f)
            {
                _lastHelmetRatio = helmetPct;
                if (_helmetBarFill != null)
                {
                    _helmetBarFill.style.display = m.HelmetLevel > 0 ? DisplayStyle.Flex : DisplayStyle.None;
                    _helmetBarFill.style.width = new Length(helmetPct, LengthUnit.Percent);
                }
            }

            // Throwable / heal counts
            UpdateItemPill(0, Loc.Tr("4 NỔ"), m.FragCount, ref _lastFrag, m.ActiveItemSlot == 4);
            UpdateItemPill(1, Loc.Tr("5 KHÓI"), m.SmokeCount, ref _lastSmoke, m.ActiveItemSlot == 5);
            UpdateItemPill(2, Loc.Tr("6 CHOÁNG"), m.FlashCount, ref _lastFlash, m.ActiveItemSlot == 6);
            UpdateItemPill(3, Loc.Tr("7 MÌN"), m.MineCount, ref _lastMine, m.ActiveItemSlot == 7);
            UpdateItemPill(4, Loc.Tr("8 BĂNG"), m.BandageCount, ref _lastBandage, false);
            UpdateItemPill(5, Loc.Tr("9 TÚI Y TẾ"), m.MedkitCount, ref _lastMedkit, false);
            _lastActiveItem = m.ActiveItemSlot;

            // Weapon slots 1..3
            for (int i = 0; i < 3; i++)
            {
                WeaponSlotData slot = m.WeaponSlots[i];
                string text = string.IsNullOrEmpty(slot.Label) ? "—" : slot.Label;
                if (!string.Equals(_lastSlotTexts[i], text, StringComparison.Ordinal))
                {
                    _lastSlotTexts[i] = text;
                    if (_slotLabels[i] != null)
                    {
                        _slotLabels[i].text = text;
                    }

                    _slotBoxes[i]?.EnableInClassList("empty", string.IsNullOrEmpty(slot.Label));
                }

                bool activeSlot = i == m.ActiveWeaponIndex || slot.IsActive;
                if (activeSlot != _lastSlotActive[i])
                {
                    _lastSlotActive[i] = activeSlot;
                    _slotBoxes[i]?.EnableInClassList("on", activeSlot);
                }
            }

            // Active ammo readout
            bool hasWeapon = !string.IsNullOrEmpty(m.WeaponName);
            int hasWeaponState = hasWeapon ? 1 : 0;
            if (hasWeaponState != _lastHasWeaponState)
            {
                _lastHasWeaponState = hasWeaponState;
                if (_ammoBox != null)
                {
                    _ammoBox.style.display = hasWeapon ? DisplayStyle.Flex : DisplayStyle.None;
                }
            }

            if (hasWeapon)
            {
                if (m.MagAmmo != _lastMag)
                {
                    _lastMag = m.MagAmmo;
                    if (_ammoMag != null)
                    {
                        _ammoMag.text = m.MagAmmo >= 0 && m.MagAmmo < IntStrings.Length
                            ? IntStrings[m.MagAmmo]
                            : m.MagAmmo.ToString();
                    }

                    bool emptyMag = m.MagAmmo <= 0;
                    if (emptyMag != _lastMagEmpty)
                    {
                        _lastMagEmpty = emptyMag;
                        _ammoMag?.EnableInClassList("empty", emptyMag);
                    }
                }

                if (m.ReserveAmmo != _lastReserve)
                {
                    _lastReserve = m.ReserveAmmo;
                    if (_ammoReserve != null)
                    {
                        _ammoReserve.text = $"/ {m.ReserveAmmo}";
                    }
                }

                string modeLabel = HudModel.FireModeLabel(m.FireMode);
                // Chỉ dựng chuỗi khi tên súng/chế độ/loại đạn đổi (trước đây nối chuỗi mỗi khung: 1–2 lần cấp phát/khung, wave-l perf-gfx).
                if (!ReferenceEquals(_metaWeaponName, m.WeaponName) || !ReferenceEquals(_metaModeLabel, modeLabel)
                    || !ReferenceEquals(_metaAmmoName, m.AmmoTypeName) || _lastWeaponMeta == null)
                {
                    _metaWeaponName = m.WeaponName;
                    _metaModeLabel = modeLabel;
                    _metaAmmoName = m.AmmoTypeName;
                    _metaBuilt = string.IsNullOrEmpty(m.AmmoTypeName)
                        ? $"{m.WeaponName} · {modeLabel}"
                        : $"{m.WeaponName} · {modeLabel} · {m.AmmoTypeName}";
                }

                string meta = _metaBuilt;
                if (!string.Equals(_lastWeaponMeta, meta, StringComparison.Ordinal))
                {
                    _lastWeaponMeta = meta;
                    if (_ammoMeta != null)
                    {
                        _ammoMeta.text = meta;
                    }
                }
            }

            // Money
            if (m.Money != _lastMoney)
            {
                _lastMoney = m.Money;
                if (_moneyValue != null)
                {
                    _moneyValue.text = $"{m.Money:N0}$";
                }
            }
        }

        private string _metaWeaponName;
        private string _metaModeLabel;
        private string _metaAmmoName;
        private string _metaBuilt;

        private void UpdateItemPill(int index, string prefix, int count, ref int cachedCount, bool isOn)
        {
            Label pill = _itemPills[index];
            if (pill == null)
            {
                return;
            }

            if (count != cachedCount)
            {
                cachedCount = count;
                pill.text = $"{prefix} ×{count}";
            }

            if (_lastActiveItem != _model.ActiveItemSlot)
            {
                pill.EnableInClassList("on", isOn);
            }
        }

        private void UpdateAlerts(HudModel m)
        {
            // Toast
            string toast = m.ToastText ?? string.Empty;
            if (!string.Equals(_lastToastText, toast, StringComparison.Ordinal))
            {
                _lastToastText = toast;
                bool show = !string.IsNullOrEmpty(toast);
                if (_toastBox != null)
                {
                    _toastBox.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
                }

                if (_toastLabel != null && show)
                {
                    _toastLabel.text = toast;
                }
            }

            // Action progress (reloading / healing)
            string progress = m.ActionProgressText ?? string.Empty;
            if (!string.Equals(_lastActionProgressText, progress, StringComparison.Ordinal))
            {
                _lastActionProgressText = progress;
                bool show = !string.IsNullOrEmpty(progress) && m.IsAlive;
                if (_actionProgressBox != null)
                {
                    _actionProgressBox.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
                }

                if (_actionProgressLabel != null && show)
                {
                    _actionProgressLabel.text = progress;
                }
            }

            // Outside zone warning
            int outsideDist = m.IsAlive && m.OutsideZoneDistanceMeters > 0.5f
                ? Mathf.RoundToInt(m.OutsideZoneDistanceMeters)
                : 0;
            if (outsideDist != _lastOutsideDistInt)
            {
                _lastOutsideDistInt = outsideDist;
                bool show = outsideDist > 0;
                DisplayStyle disp = show ? DisplayStyle.Flex : DisplayStyle.None;
                if (_outsideNotice != null) _outsideNotice.style.display = disp;
                if (_outsideTint != null) _outsideTint.style.display = disp;
                if (_outsideText != null && show)
                {
                    _outsideText.text = Loc.Tr("Bạn đang ở ngoài vùng an toàn · cách {0} m · chạy vào trong vòng!", outsideDist);
                }
            }

            // Killer banner
            bool showKiller = m.KillerBanner.Active && !m.IsAlive;
            if (showKiller != _lastKillerActive)
            {
                _lastKillerActive = showKiller;
                if (_killerBanner != null)
                {
                    _killerBanner.style.display = showKiller ? DisplayStyle.Flex : DisplayStyle.None;
                }
            }

            if (showKiller)
            {
                string killerName = m.KillerBanner.KillerName ?? "?";
                if (!string.Equals(_lastKillerName, killerName, StringComparison.Ordinal))
                {
                    _lastKillerName = killerName;
                    if (_killerNameLabel != null)
                    {
                        _killerNameLabel.text = killerName;
                    }
                }

                string sub = m.KillerBanner.WeaponLabel ?? string.Empty;
                if (m.KillerBanner.IsHeadshot)
                {
                    sub = string.IsNullOrEmpty(sub) ? Loc.Tr("Phát vào đầu") : Loc.Tr("{0} · phát vào đầu", sub);
                }

                if (!string.IsNullOrEmpty(m.KillerBanner.RankName))
                {
                    sub = string.IsNullOrEmpty(sub) ? m.KillerBanner.RankName : $"{sub} · {m.KillerBanner.RankName}";
                }

                if (!string.Equals(_lastKillerSub, sub, StringComparison.Ordinal))
                {
                    _lastKillerSub = sub;
                    if (_killerSubLabel != null)
                    {
                        _killerSubLabel.text = sub;
                    }
                }
            }
        }

        private void ResetCache()
        {
            _lastCompassHeading = float.NaN;
            _lastCompassReadoutInt = -1;
            _lastCombatHudState = -1;
            _lastModeState = -1;
            _lastHpInt = -1;
            _lastHpRatio = float.NaN;
            _lastLowHpState = -1;
            _lastArmorLevel = -1;
            _lastArmorRatio = float.NaN;
            _lastHelmetLevel = -1;
            _lastHelmetRatio = float.NaN;
            _lastFrag = -1;
            _lastSmoke = -1;
            _lastFlash = -1;
            _lastMine = -1;
            _lastBandage = -1;
            _lastMedkit = -1;
            _lastActiveItem = -1;
            _lastMoney = -1;
            _lastSlotTexts[0] = null;
            _lastSlotTexts[1] = null;
            _lastSlotTexts[2] = null;
            _lastSlotActive[0] = false;
            _lastSlotActive[1] = false;
            _lastSlotActive[2] = false;
            _lastMag = -1;
            _lastReserve = -1;
            _lastWeaponMeta = null;
            _lastMagEmpty = false;
            _lastHasWeaponState = -1;
            _lastMySide = (TeamSide)(-1);
            _lastTicketsBlue = -1;
            _lastTicketsRed = -1;
            _lastMaxTickets = -1;
            _lastTimeSecondsInt = -1;
            _lastShowClockState = -1;
            _lastAliveCount = -1;
            _lastKills = -1;
            _lastZoneShrinking = false;
            _lastZoneTimeInt = -1;
            _lastPhase = (MatchPhase)(-1);
            _lastGapPx = float.NaN;
            _lastShowCrosshair = true;
            _lastAdsDim = false;
            _lastHitDamage = -1;
            _lastDamageKind = HitmarkerKind.None;
            _lastDamageArmor = false;
            _lastToastText = null;
            _lastActionProgressText = null;
            _lastOutsideDistInt = -1;
            _lastKillerActive = false;
            _lastKillerName = null;
            _lastKillerSub = null;
            _lastCaptureActive = false;
            _lastCaptureContested = false;
            _lastCaptureId = null;
            _lastCaptureTitle = null;
            _lastCaptureProgress = float.NaN;
            _lastCaptureBlue = -1;
            _lastCaptureRed = -1;
            _lastKillfeedVersion = -1;
            _lastSquadTitle = null;
            _lastSquadCount = -1;
        }

        private static string[] BuildDegreeStrings()
        {
            var arr = new string[361];
            for (int i = 0; i <= 360; i++)
            {
                arr[i] = $"{i}°";
            }

            return arr;
        }

        private static void SetClockVisible(Label clock, DisplayStyle display)
        {
            if (clock == null) return;
            clock.style.display = display;
            if (clock.parent != null && clock.parent.ClassListContains("b-clock-pill"))
            {
                clock.parent.style.display = display;
            }
        }

        private static string TrHud(string key, string vi, string en)
        {
            if (TenTides.Localization.Loc.TryGet(key, out string byKey)) return byKey;
            string tr = TenTides.Localization.Loc.Tr(vi);
            return TenTides.Localization.Loc.IsEnglish && string.Equals(tr, vi, StringComparison.Ordinal) ? en : tr;
        }

        private static string[] BuildCompassMarkStrings()
        {
            var arr = new string[24];
            for (int i = 0; i < 24; i++)
            {
                int deg = i * 15;
                switch (deg)
                {
                    case 0:
                        arr[i] = "B";
                        break;
                    case 90:
                        arr[i] = "Đ";
                        break;
                    case 180:
                        arr[i] = "N";
                        break;
                    case 270:
                        arr[i] = "T";
                        break;
                    default:
                        arr[i] = deg % 45 == 0 ? deg.ToString() : "·";
                        break;
                }
            }

            return arr;
        }

        private static string[] BuildIntStrings(int count)
        {
            var arr = new string[count];
            for (int i = 0; i < count; i++)
            {
                arr[i] = i.ToString();
            }

            return arr;
        }
    }
}
