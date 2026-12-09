using System;
using TenTides.Core.Naval;
using UnityEngine;
using UnityEngine.UIElements;
using TenTides.Localization;

namespace TenTides.NavalView
{
    /// <summary>
    /// Ràng buộc NavalHudSnapshot lên Assets/UI/Hud/NavalHud.uxml.
    /// Kiểm tra bẩn (dirty-check) mọi chuỗi và style để tránh cấp phát rác mỗi khung hình.
    /// </summary>
    public sealed class NavalHudController : MonoBehaviour
    {
        [SerializeField] private UIDocument uiDocument;

        private VisualElement _root;
        private VisualElement _cardBlue, _blueFill;
        private Label _blueName, _blueHp, _blueTags;
        private VisualElement _cardRed, _redFill;
        private Label _redName, _redHp, _redTags;
        private Label _clockLabel;

        private VisualElement _ownPanel;
        private Label _ownHead, _ownParts, _ownWarn;

        private VisualElement _stationPanel, _helmBox, _rudderThumb, _subAirRow, _airFill;
        private Label _roleName, _roleBrief, _helmSpeed, _subDive, _ordLine, _stationLines, _stationKeys;
        private readonly Label[] _telSteps = new Label[7];

        private VisualElement _promptBox, _deadBox;
        private Label _promptText, _hintLabel, _deadTitle, _deadSub;

        private VisualElement _cross, _nose, _gunLead;
        private Label _enemyMarker;

        private NavalHudSnapshot _snapshot;
        private bool _bound;

        // Dirty-check cache
        private bool _lastActive;
        private string _lastClock = "";
        private string _lastBlueName = "", _lastBlueHp = "", _lastBlueTags = "";
        private float _lastBlueFrac = -1f;
        private bool _lastBlueMine, _lastBlueSunk, _lastBlueVis;
        private string _lastRedName = "", _lastRedHp = "", _lastRedTags = "";
        private float _lastRedFrac = -1f;
        private bool _lastRedMine, _lastRedSunk, _lastRedVis;
        private bool _lastShowOwn, _lastShowFireWarn;
        private string _lastOwnHead = "", _lastOwnParts = "";
        private string _lastPrompt = "";
        private bool _lastShowHint;
        private bool _lastShowDead;
        private string _lastDeadTitle = "", _lastDeadSub = "";
        private bool _lastStationVis, _lastShowHelm, _lastIsSub, _lastShowOrd;
        private string _lastRoleName = "", _lastRoleBrief = "", _lastHelmSpeed = "", _lastSubDive = "", _lastOrd = "", _lastLines = "", _lastKeys = "";
        private int _lastTelIdx = -2, _lastAirPct = -1;
        private float _lastRudder = float.NaN;
        private bool _lastCross, _lastNose, _lastLead, _lastLeadHit, _lastEnemy, _lastEnemyFront;
        private float _lastEnemyDist = -1f;

        public bool IsBound => _bound;
        public NavalHudSnapshot CurrentSnapshot => _snapshot;

        public void SetSnapshot(in NavalHudSnapshot snapshot)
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
            if (!_bound || _root == null) return;

            if (_lastActive != _snapshot.Active)
            {
                _lastActive = _snapshot.Active;
                _root.style.display = _snapshot.Active ? DisplayStyle.Flex : DisplayStyle.None;
            }
            if (!_snapshot.Active) return;

            string clockStr = _snapshot.IsPrep ? Loc.Tr("Chuẩn bị") : NavalDeck.Mmss(Math.Max(0f, _snapshot.TimeLeftSec));
            if (_clockLabel != null && !string.Equals(_lastClock, clockStr, StringComparison.Ordinal))
            {
                _lastClock = clockStr;
                _clockLabel.text = clockStr;
            }

            UpdateCard(in _snapshot.BlueCard, _cardBlue, _blueName, _blueFill, _blueHp, _blueTags,
                ref _lastBlueVis, ref _lastBlueMine, ref _lastBlueSunk, ref _lastBlueName, ref _lastBlueFrac, ref _lastBlueHp, ref _lastBlueTags);
            UpdateCard(in _snapshot.RedCard, _cardRed, _redName, _redFill, _redHp, _redTags,
                ref _lastRedVis, ref _lastRedMine, ref _lastRedSunk, ref _lastRedName, ref _lastRedFrac, ref _lastRedHp, ref _lastRedTags);

            // Own ship
            if (_ownPanel != null)
            {
                if (_lastShowOwn != _snapshot.ShowOwnPanel)
                {
                    _lastShowOwn = _snapshot.ShowOwnPanel;
                    _ownPanel.style.display = _snapshot.ShowOwnPanel ? DisplayStyle.Flex : DisplayStyle.None;
                }
                if (_snapshot.ShowOwnPanel)
                {
                    SetLabel(_ownHead, _snapshot.OwnHeader ?? "", ref _lastOwnHead);
                    SetLabel(_ownParts, _snapshot.OwnPartsText ?? "", ref _lastOwnParts);
                    if (_ownWarn != null && _lastShowFireWarn != _snapshot.ShowFireWarning)
                    {
                        _lastShowFireWarn = _snapshot.ShowFireWarning;
                        _ownWarn.style.display = _snapshot.ShowFireWarning ? DisplayStyle.Flex : DisplayStyle.None;
                    }
                }
            }

            // Prompt & Hint
            bool hasPrompt = !string.IsNullOrEmpty(_snapshot.PromptText);
            if (_promptBox != null)
            {
                _promptBox.style.display = hasPrompt ? DisplayStyle.Flex : DisplayStyle.None;
                if (hasPrompt) SetLabel(_promptText, _snapshot.PromptText, ref _lastPrompt);
            }
            if (_hintLabel != null && _lastShowHint != _snapshot.ShowDeckHint)
            {
                _lastShowHint = _snapshot.ShowDeckHint;
                _hintLabel.style.display = _snapshot.ShowDeckHint ? DisplayStyle.Flex : DisplayStyle.None;
            }

            // Dead banner
            bool showDead = !_snapshot.Alive && !_snapshot.IsPrep;
            if (_deadBox != null)
            {
                if (_lastShowDead != showDead)
                {
                    _lastShowDead = showDead;
                    _deadBox.style.display = showDead ? DisplayStyle.Flex : DisplayStyle.None;
                }
                if (showDead)
                {
                    string dTitle = Loc.Tr(_snapshot.OwnSunk ? "Tàu mình đã chìm" : "Bạn đã gục");
                    string dSub = _snapshot.OwnSunk ? "" : Loc.Tr("Hồi sinh trên tàu sau {0} giây", Mathf.Max(0, Mathf.CeilToInt(_snapshot.RespawnSec)));
                    SetLabel(_deadTitle, dTitle, ref _lastDeadTitle);
                    SetLabel(_deadSub, dSub, ref _lastDeadSub);
                }
            }

            // Station panel
            bool showStation = _snapshot.StationIndex >= 0 && _snapshot.Alive;
            if (_stationPanel != null)
            {
                if (_lastStationVis != showStation)
                {
                    _lastStationVis = showStation;
                    _stationPanel.style.display = showStation ? DisplayStyle.Flex : DisplayStyle.None;
                }
                if (showStation)
                {
                    SetLabel(_roleName, _snapshot.RoleName ?? "", ref _lastRoleName);
                    SetLabel(_roleBrief, _snapshot.RoleBrief ?? "", ref _lastRoleBrief);

                    if (_helmBox != null)
                    {
                        if (_lastShowHelm != _snapshot.ShowHelm)
                        {
                            _lastShowHelm = _snapshot.ShowHelm;
                            _helmBox.style.display = _snapshot.ShowHelm ? DisplayStyle.Flex : DisplayStyle.None;
                        }
                        if (_snapshot.ShowHelm)
                        {
                            int telIdx = ResolveTelegraphIndex(_snapshot.Throttle);
                            if (_lastTelIdx != telIdx)
                            {
                                _lastTelIdx = telIdx;
                                for (int i = 0; i < _telSteps.Length; i++)
                                {
                                    _telSteps[i]?.EnableInClassList("on", i == telIdx);
                                }
                            }
                            if (_rudderThumb != null && (float.IsNaN(_lastRudder) || Mathf.Abs(_snapshot.Rudder - _lastRudder) > 0.01f))
                            {
                                _lastRudder = _snapshot.Rudder;
                                _rudderThumb.style.left = Length.Percent(50f + Mathf.Clamp(_snapshot.Rudder, -1f, 1f) * 45f);
                            }
                            SetLabel(_helmSpeed, _snapshot.HelmSpeedText ?? "", ref _lastHelmSpeed);

                            if (_subAirRow != null)
                            {
                                if (_lastIsSub != _snapshot.IsSubmarine)
                                {
                                    _lastIsSub = _snapshot.IsSubmarine;
                                    _subAirRow.style.display = _snapshot.IsSubmarine ? DisplayStyle.Flex : DisplayStyle.None;
                                }
                                if (_snapshot.IsSubmarine)
                                {
                                    if (_airFill != null && _lastAirPct != _snapshot.SubAirPct)
                                    {
                                        _lastAirPct = _snapshot.SubAirPct;
                                        _airFill.style.width = Length.Percent(Mathf.Clamp(_snapshot.SubAirPct, 0, 100));
                                    }
                                    SetLabel(_subDive, _snapshot.SubDiveText ?? "", ref _lastSubDive);
                                }
                            }
                        }
                    }

                    if (_ordLine != null)
                    {
                        if (_lastShowOrd != _snapshot.IsPlane)
                        {
                            _lastShowOrd = _snapshot.IsPlane;
                            _ordLine.style.display = _snapshot.IsPlane ? DisplayStyle.Flex : DisplayStyle.None;
                        }
                        if (_snapshot.IsPlane) SetLabel(_ordLine, _snapshot.OrdSummaryText ?? "", ref _lastOrd);
                    }

                    SetLabel(_stationLines, _snapshot.StationLinesText ?? "", ref _lastLines);
                    SetLabel(_stationKeys, _snapshot.StationKeysText ?? "", ref _lastKeys);
                }
            }

            // Reticle & Markers
            if (_cross != null && _lastCross != _snapshot.ShowCrosshair)
            {
                _lastCross = _snapshot.ShowCrosshair;
                _cross.style.display = _snapshot.ShowCrosshair ? DisplayStyle.Flex : DisplayStyle.None;
            }
            if (_nose != null)
            {
                if (_lastNose != _snapshot.ShowNose)
                {
                    _lastNose = _snapshot.ShowNose;
                    _nose.style.display = _snapshot.ShowNose ? DisplayStyle.Flex : DisplayStyle.None;
                }
                if (_snapshot.ShowNose)
                {
                    _nose.style.left = Length.Percent(Mathf.Clamp01(_snapshot.NoseX) * 100f);
                    _nose.style.top = Length.Percent(Mathf.Clamp01(_snapshot.NoseY) * 100f);
                }
            }
            if (_gunLead != null)
            {
                if (_lastLead != _snapshot.ShowLead)
                {
                    _lastLead = _snapshot.ShowLead;
                    _gunLead.style.display = _snapshot.ShowLead ? DisplayStyle.Flex : DisplayStyle.None;
                }
                if (_snapshot.ShowLead)
                {
                    _gunLead.style.left = Length.Percent(Mathf.Clamp01(_snapshot.LeadX) * 100f);
                    _gunLead.style.top = Length.Percent(Mathf.Clamp01(_snapshot.LeadY) * 100f);
                    if (_lastLeadHit != _snapshot.LeadHit)
                    {
                        _lastLeadHit = _snapshot.LeadHit;
                        _gunLead.EnableInClassList("hit", _snapshot.LeadHit);
                    }
                }
            }
            if (_enemyMarker != null)
            {
                if (_lastEnemy != _snapshot.ShowEnemyMarker)
                {
                    _lastEnemy = _snapshot.ShowEnemyMarker;
                    _enemyMarker.style.display = _snapshot.ShowEnemyMarker ? DisplayStyle.Flex : DisplayStyle.None;
                }
                if (_snapshot.ShowEnemyMarker)
                {
                    float ex = Mathf.Clamp(_snapshot.EnemyX, 0.03f, 0.97f) * 100f;
                    float ey = Mathf.Clamp(_snapshot.EnemyY, 0.08f, 0.92f) * 100f;
                    _enemyMarker.style.left = Length.Percent(ex);
                    _enemyMarker.style.top = Length.Percent(ey);
                    if (_lastEnemyFront != _snapshot.EnemyFront)
                    {
                        _lastEnemyFront = _snapshot.EnemyFront;
                        _enemyMarker.EnableInClassList("edge", !_snapshot.EnemyFront);
                    }
                    int distRounded = Mathf.RoundToInt(_snapshot.EnemyDistMeters);
                    if (Mathf.Abs(distRounded - _lastEnemyDist) > 1f)
                    {
                        _lastEnemyDist = distRounded;
                        _enemyMarker.text = $"▼ {distRounded} m";
                    }
                }
            }
        }

        private static void UpdateCard(
            in NavalShipCardData d, VisualElement card, Label nameLbl, VisualElement fill, Label hpLbl, Label tagsLbl,
            ref bool lastVis, ref bool lastMine, ref bool lastSunk, ref string lastName, ref float lastFrac, ref string lastHp, ref string lastTags)
        {
            if (card == null) return;
            if (lastVis != d.Visible)
            {
                lastVis = d.Visible;
                card.style.display = d.Visible ? DisplayStyle.Flex : DisplayStyle.None;
            }
            if (!d.Visible) return;

            if (lastMine != d.IsMine) { lastMine = d.IsMine; card.EnableInClassList("mine", d.IsMine); }
            if (lastSunk != d.Sunk) { lastSunk = d.Sunk; card.EnableInClassList("sunk", d.Sunk); }

            string side = NavalUtils.TeamSideName(d.Team);
            string nameStr = d.IsMine ? Loc.Tr("{0} · {1} (tàu mình)", side, d.ClassName) : $"{side} · {d.ClassName}";
            SetLabel(nameLbl, nameStr, ref lastName);

            float max = Mathf.Max(1f, d.MaxHp);
            float frac = Mathf.Clamp01(d.Hp / max);
            if (fill != null && (lastFrac < 0f || Mathf.Abs(frac - lastFrac) > 0.002f))
            {
                lastFrac = frac;
                fill.style.width = Length.Percent(frac * 100f);
            }

            string hpStr = d.Sunk ? Loc.Tr("ĐÃ CHÌM") : $"{Mathf.Max(0, d.Hp)} / {Mathf.RoundToInt(max)}";
            SetLabel(hpLbl, hpStr, ref lastHp);

            string tags = "";
            if (d.FireCount > 0) tags += Loc.Tr("Cháy ({0})", d.FireCount);
            if (d.Diving) tags += (tags.Length > 0 ? " · " : "") + Loc.Tr("đang lặn");
            if (d.HasDecoy) tags += (tags.Length > 0 ? " · " : "") + Loc.Tr("mồi nhử");
            SetLabel(tagsLbl, tags, ref lastTags);
        }

        private static int ResolveTelegraphIndex(float throttle)
        {
            double[] steps = NavalUtils.TelegraphSteps;
            int best = 2;
            double bestD = double.MaxValue;
            for (int i = 0; i < steps.Length; i++)
            {
                double d = Math.Abs(steps[i] - throttle);
                if (d < bestD) { bestD = d; best = i; }
            }
            return best;
        }

        private static void SetLabel(Label lbl, string value, ref string cache)
        {
            if (lbl != null && !string.Equals(cache, value, StringComparison.Ordinal))
            {
                cache = value;
                lbl.text = value;
            }
        }

        private void EnsureBound()
        {
            if (_bound) return;
            if (uiDocument == null) uiDocument = GetComponent<UIDocument>();
            if (uiDocument == null || uiDocument.rootVisualElement == null) return;
            CacheElements(uiDocument.rootVisualElement);
        }

        private void CacheElements(VisualElement root)
        {
            if (root == null) return;
            _root = root.Q<VisualElement>("naval-hud-root") ?? root;
            _cardBlue = _root.Q<VisualElement>("nv-card-blue");
            _blueName = _root.Q<Label>("nv-blue-name");
            _blueFill = _root.Q<VisualElement>("nv-blue-fill");
            _blueHp = _root.Q<Label>("nv-blue-hp");
            _blueTags = _root.Q<Label>("nv-blue-tags");

            _cardRed = _root.Q<VisualElement>("nv-card-red");
            _redName = _root.Q<Label>("nv-red-name");
            _redFill = _root.Q<VisualElement>("nv-red-fill");
            _redHp = _root.Q<Label>("nv-red-hp");
            _redTags = _root.Q<Label>("nv-red-tags");

            _clockLabel = _root.Q<Label>("nv-clock");

            _ownPanel = _root.Q<VisualElement>("nv-own");
            _ownHead = _root.Q<Label>("nv-own-head");
            _ownParts = _root.Q<Label>("nv-own-parts");
            _ownWarn = _root.Q<Label>("nv-own-warn");

            _stationPanel = _root.Q<VisualElement>("nv-station");
            _roleName = _root.Q<Label>("nv-role-name");
            _roleBrief = _root.Q<Label>("nv-role-brief");
            _helmBox = _root.Q<VisualElement>("nv-helm");
            for (int i = 0; i < 7; i++) _telSteps[i] = _root.Q<Label>($"nv-tel-{i}");
            _rudderThumb = _root.Q<VisualElement>("nv-rudder-thumb");
            _helmSpeed = _root.Q<Label>("nv-helm-speed");
            _subAirRow = _root.Q<VisualElement>("nv-sub-air-row");
            _airFill = _root.Q<VisualElement>("nv-air-fill");
            _subDive = _root.Q<Label>("nv-sub-dive");
            _ordLine = _root.Q<Label>("nv-ord-line");
            _stationLines = _root.Q<Label>("nv-station-lines");
            _stationKeys = _root.Q<Label>("nv-station-keys");

            _promptBox = _root.Q<VisualElement>("nv-prompt");
            _promptText = _root.Q<Label>("nv-prompt-text");
            _hintLabel = _root.Q<Label>("nv-hint");
            _deadBox = _root.Q<VisualElement>("nv-dead");
            _deadTitle = _root.Q<Label>("nv-dead-title");
            _deadSub = _root.Q<Label>("nv-dead-sub");

            _cross = _root.Q<VisualElement>("nv-cross");
            _nose = _root.Q<VisualElement>("nv-nose");
            _gunLead = _root.Q<VisualElement>("nv-gunlead");
            _enemyMarker = _root.Q<Label>("nv-enemy");

            // UXML để hiện sẵn; ẩn ngay khi bind để snapshot đầu tiên (Active = false, ngoài chế độ naval) khớp _lastActive.
            _root.style.display = DisplayStyle.None;
            _lastActive = false;
            _bound = _cardBlue != null && _stationPanel != null;
        }
    }
}
