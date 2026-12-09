using System;
using TenTides.Core.Destruction;
using UnityEngine;
using UnityEngine.UIElements;
using TenTides.Localization;

namespace TenTides.DestructionView
{
    /// <summary>
    /// Ràng buộc StreakHudSnapshot lên Assets/UI/Hud/StreakHud.uxml (chuỗi hạ gục, streak sẵn sàng, phím gọi, menu & chấm toạ độ).
    /// Dirty-check toàn bộ thuộc tính để không cấp phát bộ nhớ trên mỗi khung hình.
    /// </summary>
    public sealed class StreakHudController : MonoBehaviour
    {
        [SerializeField] private UIDocument uiDocument;

        private VisualElement _root;
        private VisualElement _killCallout;
        private Label _killTitle;
        private Label _killSub;
        private Label _killMeta;

        private VisualElement _alertBox;
        private Label _alertLabel;

        private VisualElement _tacticalRoot;
        private Label _tpLabel;
        private Label _pipUav;
        private Label _pipArty;
        private Label _pipDrop;
        private Label _uavLabel;
        private Label _feed0;
        private Label _feed1;
        private Label _feed2;

        private VisualElement _menu;
        private Label _menuTitle;
        private VisualElement _item1;
        private VisualElement _item2;
        private VisualElement _item3;
        private Label _item1Cost;
        private Label _item2Cost;
        private Label _item3Cost;

        private VisualElement _targetBox;
        private Label _targetTitle;
        private Label _targetCoords;
        private Label _targetPick;
        private Label _targetStatus;

        private StreakHudSnapshot _snapshot;
        private bool _bound;

        // Dirty-check cache
        private bool _lastCalloutActive;
        private string _lastCalloutTitle;
        private string _lastCalloutSub;
        private int _lastCalloutTier = -1;
        private int _lastChainKills = -1;
        private int _lastLifeKills = -1;

        private string _lastAlertText;
        private bool _lastAlertBad;

        private bool _lastEnabled;
        private int _lastTp = -1;
        private int _lastUavSec = -1;
        private bool _lastUavOk;
        private int _lastUavCd = -1;
        private bool _lastArtyOk;
        private int _lastArtyCd = -1;
        private bool _lastDropOk;
        private int _lastDropCd = -1;
        private string _lastFeed0;
        private string _lastFeed1;
        private string _lastFeed2;

        private bool _lastMenuOpen;
        private bool _lastTargetMode;
        private StreakKind _lastTargetKind = (StreakKind)(-1);
        private SpecialPick _lastTargetPick = (SpecialPick)(-1);
        private int _lastTargetXInt = int.MinValue;
        private int _lastTargetZInt = int.MinValue;
        private int _lastTargetDistInt = int.MinValue;
        private bool _lastTargetValid = true;
        private string _lastTargetProblem;

        public bool IsBound => _bound;
        public StreakHudSnapshot CurrentSnapshot => _snapshot;

        public void SetSnapshot(in StreakHudSnapshot snapshot)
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

            RefreshKillCallout();
            RefreshAlert();

            if (_tacticalRoot == null) return;
            if (_lastEnabled != _snapshot.Enabled)
            {
                _lastEnabled = _snapshot.Enabled;
                _tacticalRoot.style.display = _snapshot.Enabled ? DisplayStyle.Flex : DisplayStyle.None;
            }
            if (!_snapshot.Enabled) return;

            if (_lastTp != _snapshot.TacticalPoints)
            {
                _lastTp = _snapshot.TacticalPoints;
                if (_tpLabel != null) _tpLabel.text = $"⚡ {_snapshot.TacticalPoints}";
                if (_menuTitle != null) _menuTitle.text = Loc.Tr("Chi viện chiến thuật · ⚡ {0}", _snapshot.TacticalPoints);
            }

            RefreshPip(_pipUav, _item1, _item1Cost, StreakKind.Uav, "[1] UAV", 500, _snapshot.UavAffordable, _snapshot.UavCooldownSec, ref _lastUavOk, ref _lastUavCd);
            RefreshPip(_pipArty, _item2, _item2Cost, StreakKind.Artillery, Loc.Tr("[2] Pháo"), 1200, _snapshot.ArtilleryAffordable, _snapshot.ArtilleryCooldownSec, ref _lastArtyOk, ref _lastArtyCd);
            RefreshPip(_pipDrop, _item3, _item3Cost, StreakKind.Airdrop, Loc.Tr("[3] Tiếp tế"), 2000, _snapshot.AirdropAffordable, _snapshot.AirdropCooldownSec, ref _lastDropOk, ref _lastDropCd);

            if (_uavLabel != null && _lastUavSec != _snapshot.UavSecondsLeft)
            {
                _lastUavSec = _snapshot.UavSecondsLeft;
                bool showUav = _snapshot.UavSecondsLeft > 0;
                _uavLabel.style.display = showUav ? DisplayStyle.Flex : DisplayStyle.None;
                if (showUav) _uavLabel.text = Loc.Tr("UAV Trinh Sát đang bay · {0}s", _snapshot.UavSecondsLeft);
            }

            RefreshFeedLabel(_feed0, _snapshot.FeedLine0, ref _lastFeed0);
            RefreshFeedLabel(_feed1, _snapshot.FeedLine1, ref _lastFeed1);
            RefreshFeedLabel(_feed2, _snapshot.FeedLine2, ref _lastFeed2);

            if (_menu != null && _lastMenuOpen != _snapshot.MenuOpen)
            {
                _lastMenuOpen = _snapshot.MenuOpen;
                _menu.style.display = _snapshot.MenuOpen ? DisplayStyle.Flex : DisplayStyle.None;
            }

            RefreshTargetBox();
        }

        private void RefreshKillCallout()
        {
            if (_killCallout == null) return;
            if (_lastCalloutActive != _snapshot.KillCalloutActive)
            {
                _lastCalloutActive = _snapshot.KillCalloutActive;
                _killCallout.style.display = _snapshot.KillCalloutActive ? DisplayStyle.Flex : DisplayStyle.None;
            }
            if (!_snapshot.KillCalloutActive) return;

            if (_killTitle != null && !string.Equals(_lastCalloutTitle, _snapshot.KillCalloutTitle, StringComparison.Ordinal))
            {
                _lastCalloutTitle = _snapshot.KillCalloutTitle;
                _killTitle.text = _snapshot.KillCalloutTitle ?? "";
            }
            if (_killSub != null && !string.Equals(_lastCalloutSub, _snapshot.KillCalloutSub, StringComparison.Ordinal))
            {
                _lastCalloutSub = _snapshot.KillCalloutSub;
                _killSub.text = _snapshot.KillCalloutSub ?? "";
            }
            if (_killMeta != null && (_lastChainKills != _snapshot.ChainKills || _lastLifeKills != _snapshot.LifeKills))
            {
                _lastChainKills = _snapshot.ChainKills;
                _lastLifeKills = _snapshot.LifeKills;
                _killMeta.text = Loc.Tr("Chuỗi {0} · Trong mạng: {1}", _snapshot.ChainKills, _snapshot.LifeKills);
            }
            if (_lastCalloutTier != _snapshot.KillCalloutTier)
            {
                _lastCalloutTier = _snapshot.KillCalloutTier;
                for (int t = 1; t <= 5; t++)
                {
                    _killCallout.EnableInClassList($"tier-{t}", t == _snapshot.KillCalloutTier);
                }
            }
        }

        private void RefreshAlert()
        {
            if (_alertBox == null) return;
            string txt = _snapshot.AlertText ?? "";
            if (!string.Equals(_lastAlertText, txt, StringComparison.Ordinal))
            {
                _lastAlertText = txt;
                bool show = !string.IsNullOrEmpty(txt);
                _alertBox.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
                if (_alertLabel != null) _alertLabel.text = txt;
            }
            if (_lastAlertBad != _snapshot.AlertBad)
            {
                _lastAlertBad = _snapshot.AlertBad;
                _alertBox.EnableInClassList("bad", _snapshot.AlertBad);
            }
        }

        private static void RefreshPip(
            Label pip,
            VisualElement menuItem,
            Label menuCost,
            StreakKind kind,
            string pipPrefix,
            int cost,
            bool ok,
            int cdSec,
            ref bool lastOk,
            ref int lastCd)
        {
            if (lastOk == ok && lastCd == cdSec) return;
            lastOk = ok;
            lastCd = cdSec;

            if (pip != null)
            {
                pip.EnableInClassList("on", ok);
                pip.EnableInClassList("cd", cdSec > 0);
                pip.text = cdSec > 0 ? $"{pipPrefix} ({cdSec}s)" : $"{pipPrefix} {cost}";
            }
            if (menuItem != null)
            {
                menuItem.EnableInClassList("off", !ok);
            }
            if (menuCost != null)
            {
                menuCost.text = cdSec > 0 ? $"{cdSec}s" : $"{cost}";
            }
        }

        private static void RefreshFeedLabel(Label lbl, string value, ref string lastValue)
        {
            if (lbl == null) return;
            string text = value ?? "";
            if (string.Equals(lastValue, text, StringComparison.Ordinal)) return;
            lastValue = text;
            bool show = !string.IsNullOrEmpty(text);
            lbl.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            lbl.text = text;
        }

        private void RefreshTargetBox()
        {
            if (_targetBox == null) return;
            if (_lastTargetMode != _snapshot.TargetMode)
            {
                _lastTargetMode = _snapshot.TargetMode;
                _targetBox.style.display = _snapshot.TargetMode ? DisplayStyle.Flex : DisplayStyle.None;
            }
            if (!_snapshot.TargetMode) return;

            if (_lastTargetKind != _snapshot.TargetKind)
            {
                _lastTargetKind = _snapshot.TargetKind;
                if (_targetTitle != null)
                {
                    _targetTitle.text = Loc.Tr("Chấm toạ độ: {0}", DestructionUtils.StreakName(_snapshot.TargetKind));
                }
                if (_targetPick != null)
                {
                    _targetPick.style.display = _snapshot.TargetKind == StreakKind.Airdrop ? DisplayStyle.Flex : DisplayStyle.None;
                }
            }

            if (_targetPick != null && _snapshot.TargetKind == StreakKind.Airdrop && _lastTargetPick != _snapshot.TargetPick)
            {
                _lastTargetPick = _snapshot.TargetPick;
                string pickName = _snapshot.TargetPick == SpecialPick.Tow
                    ? Loc.Tr("Tên lửa TOW dẫn đường")
                    : Loc.Tr("Giáp Juggernaut + Minigun");
                _targetPick.text = Loc.Tr("[Tab] Đồ thả: {0}", pickName);
            }

            int ix = Mathf.RoundToInt((float)_snapshot.TargetX);
            int iz = Mathf.RoundToInt((float)_snapshot.TargetZ);
            int idist = Mathf.RoundToInt((float)_snapshot.TargetDistanceMeters);
            if (_targetCoords != null && (_lastTargetXInt != ix || _lastTargetZInt != iz || _lastTargetDistInt != idist))
            {
                _lastTargetXInt = ix;
                _lastTargetZInt = iz;
                _lastTargetDistInt = idist;
                _targetCoords.text = Loc.Tr("Toạ độ ({0}, {1}) · Cách {2} m", ix, iz, idist);
            }

            string problem = _snapshot.TargetProblem ?? "";
            if (_targetStatus != null && (_lastTargetValid != _snapshot.TargetValid || !string.Equals(_lastTargetProblem, problem, StringComparison.Ordinal)))
            {
                _lastTargetValid = _snapshot.TargetValid;
                _lastTargetProblem = problem;
                _targetStatus.EnableInClassList("warn", !_snapshot.TargetValid);
                _targetStatus.text = _snapshot.TargetValid ? Loc.Tr("Sẵn sàng gọi") : problem;
            }
        }

        private void EnsureBound()
        {
            if (_bound && _root != null && _tacticalRoot != null) return;
            if (uiDocument == null) uiDocument = FindFirstObjectByType<UIDocument>();
            if (uiDocument == null || uiDocument.rootVisualElement == null) return;
            if (uiDocument.rootVisualElement.Q<VisualElement>("streak-hud-root") == null) return;
            CacheElements(uiDocument.rootVisualElement);
        }

        private void CacheElements(VisualElement root)
        {
            if (root == null) return;
            _root = root;
            _killCallout = root.Q<VisualElement>("killstreak-callout");
            _killTitle = root.Q<Label>("killstreak-title");
            _killSub = root.Q<Label>("killstreak-sub");
            _killMeta = root.Q<Label>("killstreak-meta");

            _alertBox = root.Q<VisualElement>("streak-alert");
            _alertLabel = root.Q<Label>("streak-alert-label");

            _tacticalRoot = root.Q<VisualElement>("streak-tactical-root");
            _tpLabel = root.Q<Label>("streak-tp-label");
            _pipUav = root.Q<Label>("streak-pip-uav");
            _pipArty = root.Q<Label>("streak-pip-artillery");
            _pipDrop = root.Q<Label>("streak-pip-airdrop");
            _uavLabel = root.Q<Label>("streak-uav-label");
            _feed0 = root.Q<Label>("streak-feed-0");
            _feed1 = root.Q<Label>("streak-feed-1");
            _feed2 = root.Q<Label>("streak-feed-2");

            _menu = root.Q<VisualElement>("streak-menu");
            _menuTitle = root.Q<Label>("streak-menu-title");
            _item1 = root.Q<VisualElement>("streak-item-1");
            _item2 = root.Q<VisualElement>("streak-item-2");
            _item3 = root.Q<VisualElement>("streak-item-3");
            _item1Cost = root.Q<Label>("streak-item-1-cost");
            _item2Cost = root.Q<Label>("streak-item-2-cost");
            _item3Cost = root.Q<Label>("streak-item-3-cost");

            _targetBox = root.Q<VisualElement>("streak-target-box");
            _targetTitle = root.Q<Label>("streak-target-title");
            _targetCoords = root.Q<Label>("streak-target-coords");
            _targetPick = root.Q<Label>("streak-target-pick");
            _targetStatus = root.Q<Label>("streak-target-status");

            ResetCache();
            _bound = _tacticalRoot != null && _killCallout != null;
        }

        private void ResetCache()
        {
            _lastCalloutActive = false;
            _lastCalloutTitle = null;
            _lastCalloutSub = null;
            _lastCalloutTier = -1;
            _lastChainKills = -1;
            _lastLifeKills = -1;
            _lastAlertText = null;
            _lastAlertBad = false;
            _lastEnabled = false;
            _lastTp = -1;
            _lastUavSec = -1;
            _lastUavOk = false;
            _lastUavCd = -1;
            _lastArtyOk = false;
            _lastArtyCd = -1;
            _lastDropOk = false;
            _lastDropCd = -1;
            _lastFeed0 = null;
            _lastFeed1 = null;
            _lastFeed2 = null;
            _lastMenuOpen = false;
            _lastTargetMode = false;
            _lastTargetKind = (StreakKind)(-1);
            _lastTargetPick = (SpecialPick)(-1);
            _lastTargetXInt = int.MinValue;
            _lastTargetZInt = int.MinValue;
            _lastTargetDistInt = int.MinValue;
            _lastTargetValid = true;
            _lastTargetProblem = null;
        }
    }
}
