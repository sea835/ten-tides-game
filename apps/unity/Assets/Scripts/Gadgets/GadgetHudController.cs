using System;
using TenTides.Core.Gadgets;
using UnityEngine;
using UnityEngine.UIElements;
using TenTides.Localization;

namespace TenTides.GadgetsView
{
    /// <summary>
    /// Ràng buộc GadgetHudSnapshot lên Assets/UI/Hud/GadgetHud.uxml (ô khí tài phím 0, số lượt,
    /// thanh hồi chiêu, gợi ý phím, khung ống nhòm, thanh Adrenaline, sửa xe và tiếp tế).
    /// </summary>
    public sealed class GadgetHudController : MonoBehaviour
    {
        [SerializeField] private UIDocument uiDocument;

        private VisualElement _root;
        private VisualElement _panel;
        private Label _classLabel;

        private VisualElement _slot1;
        private Label _slot1Key;
        private Label _slot1Name;
        private Label _slot1Count;
        private VisualElement _slot1Cd;

        private VisualElement _slot2;
        private Label _slot2Key;
        private Label _slot2Name;
        private Label _slot2Count;
        private VisualElement _slot2Cd;

        private Label _hintLabel;
        private VisualElement _binocOverlay;
        private Label _binocText;
        private VisualElement _boostBox;
        private VisualElement _boostFill;
        private VisualElement _repairBox;
        private Label _repairText;
        private VisualElement _repairTrack;
        private VisualElement _repairFill;
        private VisualElement _supplyBox;
        private Label _deployHint;

        private GadgetHudSnapshot _snapshot;
        private bool _bound;

        // Dirty-check cache
        private bool _lastEnabled;
        private string _lastClassText;
        private string _lastClassId;
        private string _lastKeyLabel;
        private string _lastHintText;

        private bool _lastS1Present, _lastS1On, _lastS1Empty;
        private string _lastS1Name, _lastS1Count;
        private float _lastS1Cd = float.NaN;

        private bool _lastS2Present, _lastS2On, _lastS2Empty;
        private string _lastS2Name, _lastS2Count;
        private float _lastS2Cd = float.NaN;

        private bool _lastBinoc;
        private string _lastBinocText;
        private bool _lastBoostVis;
        private float _lastBoostRatio = float.NaN;
        private bool _lastRepairVis, _lastRepairMuted, _lastRepairTrackVis;
        private string _lastRepairText;
        private float _lastRepairRatio = float.NaN;
        private bool _lastSupplyVis;
        private bool _lastDeployVis, _lastDeployValid;
        private string _lastDeployText;

        public bool IsBound => _bound;
        public GadgetHudSnapshot CurrentSnapshot => _snapshot;

        public void SetSnapshot(in GadgetHudSnapshot snapshot)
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

            if (_panel != null && _lastEnabled != _snapshot.Enabled)
            {
                _lastEnabled = _snapshot.Enabled;
                _panel.style.display = _snapshot.Enabled ? DisplayStyle.Flex : DisplayStyle.None;
            }

            if (!_snapshot.Enabled)
            {
                HideOverlays();
                return;
            }

            if (_classLabel != null)
            {
                string clsText = string.IsNullOrEmpty(_snapshot.ClassName) ? "" : $"{_snapshot.ClassIcon} {_snapshot.ClassName}";
                if (!string.Equals(_lastClassText, clsText, StringComparison.Ordinal))
                {
                    _lastClassText = clsText;
                    _classLabel.text = clsText;
                }
                if (!string.Equals(_lastClassId, _snapshot.ClassId, StringComparison.Ordinal))
                {
                    if (!string.IsNullOrEmpty(_lastClassId)) _classLabel.RemoveFromClassList($"c-{_lastClassId}");
                    _lastClassId = _snapshot.ClassId;
                    if (!string.IsNullOrEmpty(_lastClassId)) _classLabel.AddToClassList($"c-{_lastClassId}");
                }
            }

            string keyLabel = string.IsNullOrEmpty(_snapshot.KeyLabel) ? GadgetConst.KeyLabel : _snapshot.KeyLabel;
            if (!string.Equals(_lastKeyLabel, keyLabel, StringComparison.Ordinal))
            {
                _lastKeyLabel = keyLabel;
                if (_slot1Key != null) _slot1Key.text = keyLabel;
                if (_slot2Key != null) _slot2Key.text = keyLabel;
            }

            UpdateSlot(
                _slot1, _slot1Name, _slot1Count, _slot1Cd,
                _snapshot.Slot1Present,
                _snapshot.ActiveSlot == "gadget1",
                _snapshot.Slot1Left == 0,
                _snapshot.Slot1Icon, _snapshot.Slot1Name, _snapshot.Slot1Left, _snapshot.Slot1CooldownFrac,
                ref _lastS1Present, ref _lastS1On, ref _lastS1Empty, ref _lastS1Name, ref _lastS1Count, ref _lastS1Cd);

            UpdateSlot(
                _slot2, _slot2Name, _slot2Count, _slot2Cd,
                _snapshot.Slot2Present,
                _snapshot.ActiveSlot == "gadget2",
                _snapshot.Slot2Left == 0,
                _snapshot.Slot2Icon, _snapshot.Slot2Name, _snapshot.Slot2Left, _snapshot.Slot2CooldownFrac,
                ref _lastS2Present, ref _lastS2On, ref _lastS2Empty, ref _lastS2Name, ref _lastS2Count, ref _lastS2Cd);

            if (_hintLabel != null && !string.Equals(_lastHintText, _snapshot.HintText, StringComparison.Ordinal))
            {
                _lastHintText = _snapshot.HintText;
                _hintLabel.text = _snapshot.HintText ?? "";
            }

            if (_binocOverlay != null)
            {
                if (_lastBinoc != _snapshot.BinocOpen)
                {
                    _lastBinoc = _snapshot.BinocOpen;
                    _binocOverlay.style.display = _snapshot.BinocOpen ? DisplayStyle.Flex : DisplayStyle.None;
                }
                if (_snapshot.BinocOpen && _binocText != null)
                {
                    float zoom = _snapshot.BinocZoom > 0f ? _snapshot.BinocZoom : (float)GadgetConst.SpotZoom;
                    string txt = Loc.Tr("×{0} · Chuột trái: đánh dấu địch, xe địch cho cả đội ({1} giây)", zoom.ToString("0"), GadgetConst.SpotSeconds.ToString("0"));
                    if (!string.Equals(_lastBinocText, txt, StringComparison.Ordinal))
                    {
                        _lastBinocText = txt;
                        _binocText.text = txt;
                    }
                }
            }

            bool boostVis = _snapshot.BoostRatio > 0.001f;
            if (_boostBox != null)
            {
                if (_lastBoostVis != boostVis)
                {
                    _lastBoostVis = boostVis;
                    _boostBox.style.display = boostVis ? DisplayStyle.Flex : DisplayStyle.None;
                }
                if (boostVis && _boostFill != null)
                {
                    float r = Mathf.Clamp01(_snapshot.BoostRatio);
                    if (float.IsNaN(_lastBoostRatio) || Mathf.Abs(r - _lastBoostRatio) > 0.004f)
                    {
                        _lastBoostRatio = r;
                        _boostFill.style.width = Length.Percent(r * 100f);
                    }
                }
            }

            if (_repairBox != null)
            {
                if (_lastRepairVis != _snapshot.RepairHeldVisible)
                {
                    _lastRepairVis = _snapshot.RepairHeldVisible;
                    _repairBox.style.display = _snapshot.RepairHeldVisible ? DisplayStyle.Flex : DisplayStyle.None;
                }
                if (_snapshot.RepairHeldVisible)
                {
                    bool muted = !_snapshot.RepairHasTarget;
                    if (_lastRepairMuted != muted)
                    {
                        _lastRepairMuted = muted;
                        _repairBox.EnableInClassList("muted", muted);
                    }
                    if (_repairTrack != null && _lastRepairTrackVis != _snapshot.RepairHasTarget)
                    {
                        _lastRepairTrackVis = _snapshot.RepairHasTarget;
                        _repairTrack.style.display = _snapshot.RepairHasTarget ? DisplayStyle.Flex : DisplayStyle.None;
                    }
                    string rTxt = _snapshot.RepairHasTarget
                        ? Loc.Tr(_snapshot.Repairing ? "🔧 Đang sửa xe · {0}%" : "🔧 Giữ chuột trái để sửa xe · {0}%", Mathf.RoundToInt(Mathf.Clamp01(_snapshot.RepairHpRatio) * 100f))
                        : Loc.Tr("🔧 Đứng sát xe phe mình bị hư để sửa");
                    if (_repairText != null && !string.Equals(_lastRepairText, rTxt, StringComparison.Ordinal))
                    {
                        _lastRepairText = rTxt;
                        _repairText.text = rTxt;
                    }
                    if (_snapshot.RepairHasTarget && _repairFill != null)
                    {
                        float rr = Mathf.Clamp01(_snapshot.RepairHpRatio);
                        if (float.IsNaN(_lastRepairRatio) || Mathf.Abs(rr - _lastRepairRatio) > 0.003f)
                        {
                            _lastRepairRatio = rr;
                            _repairFill.style.width = Length.Percent(rr * 100f);
                        }
                    }
                }
            }

            if (_supplyBox != null && _lastSupplyVis != _snapshot.Supplying)
            {
                _lastSupplyVis = _snapshot.Supplying;
                _supplyBox.style.display = _snapshot.Supplying ? DisplayStyle.Flex : DisplayStyle.None;
            }

            if (_deployHint != null)
            {
                if (_lastDeployVis != _snapshot.DeployPreviewActive)
                {
                    _lastDeployVis = _snapshot.DeployPreviewActive;
                    _deployHint.style.display = _snapshot.DeployPreviewActive ? DisplayStyle.Flex : DisplayStyle.None;
                }
                if (_snapshot.DeployPreviewActive)
                {
                    if (_lastDeployValid != _snapshot.DeployPreviewValid)
                    {
                        _lastDeployValid = _snapshot.DeployPreviewValid;
                        _deployHint.EnableInClassList("invalid", !_snapshot.DeployPreviewValid);
                    }
                    string dTxt = Loc.Tr(_snapshot.DeployPreviewValid ? "Chuột trái: đặt xuống" : "Vị trí đặt không hợp lệ");
                    if (!string.Equals(_lastDeployText, dTxt, StringComparison.Ordinal))
                    {
                        _lastDeployText = dTxt;
                        _deployHint.text = dTxt;
                    }
                }
            }
        }

        private void HideOverlays()
        {
            if (_binocOverlay != null && _lastBinoc) { _lastBinoc = false; _binocOverlay.style.display = DisplayStyle.None; }
            if (_boostBox != null && _lastBoostVis) { _lastBoostVis = false; _boostBox.style.display = DisplayStyle.None; }
            if (_repairBox != null && _lastRepairVis) { _lastRepairVis = false; _repairBox.style.display = DisplayStyle.None; }
            if (_supplyBox != null && _lastSupplyVis) { _lastSupplyVis = false; _supplyBox.style.display = DisplayStyle.None; }
            if (_deployHint != null && _lastDeployVis) { _lastDeployVis = false; _deployHint.style.display = DisplayStyle.None; }
        }

        private static void UpdateSlot(
            VisualElement slotEl,
            Label nameEl,
            Label countEl,
            VisualElement cdEl,
            bool present,
            bool isOn,
            bool isEmpty,
            string icon,
            string name,
            int left,
            float cdFrac,
            ref bool lastPresent,
            ref bool lastOn,
            ref bool lastEmpty,
            ref string lastName,
            ref string lastCount,
            ref float lastCd)
        {
            if (slotEl == null) return;
            if (lastPresent != present)
            {
                lastPresent = present;
                slotEl.style.display = present ? DisplayStyle.Flex : DisplayStyle.None;
            }
            if (!present) return;

            if (lastOn != isOn)
            {
                lastOn = isOn;
                slotEl.EnableInClassList("on", isOn);
            }
            if (lastEmpty != isEmpty)
            {
                lastEmpty = isEmpty;
                slotEl.EnableInClassList("empty", isEmpty);
            }

            string title = string.IsNullOrEmpty(icon) ? (name ?? "") : $"{icon} {name}";
            if (nameEl != null && !string.Equals(lastName, title, StringComparison.Ordinal))
            {
                lastName = title;
                nameEl.text = title;
            }

            string countStr = left >= 0 ? $"×{left}" : "";
            if (countEl != null && !string.Equals(lastCount, countStr, StringComparison.Ordinal))
            {
                lastCount = countStr;
                countEl.text = countStr;
            }

            if (cdEl != null)
            {
                float frac = Mathf.Clamp01(cdFrac);
                if (float.IsNaN(lastCd) || Mathf.Abs(frac - lastCd) > 0.005f)
                {
                    lastCd = frac;
                    cdEl.style.display = frac > 0.01f ? DisplayStyle.Flex : DisplayStyle.None;
                    cdEl.style.width = Length.Percent(frac * 100f);
                }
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
            _root = root;
            if (root == null) return;

            _panel = root.Q<VisualElement>("gadget-slots");
            _classLabel = root.Q<Label>("gadget-class-label");

            _slot1 = root.Q<VisualElement>("gadget-slot-1");
            _slot1Key = root.Q<Label>("gadget-slot-1-key");
            _slot1Name = root.Q<Label>("gadget-slot-1-name");
            _slot1Count = root.Q<Label>("gadget-slot-1-count");
            _slot1Cd = root.Q<VisualElement>("gadget-slot-1-cd");

            _slot2 = root.Q<VisualElement>("gadget-slot-2");
            _slot2Key = root.Q<Label>("gadget-slot-2-key");
            _slot2Name = root.Q<Label>("gadget-slot-2-name");
            _slot2Count = root.Q<Label>("gadget-slot-2-count");
            _slot2Cd = root.Q<VisualElement>("gadget-slot-2-cd");

            _hintLabel = root.Q<Label>("gadget-hint-label");
            _binocOverlay = root.Q<VisualElement>("gadget-binoc");
            _binocText = root.Q<Label>("gadget-binoc-text");
            _boostBox = root.Q<VisualElement>("gadget-boost");
            _boostFill = root.Q<VisualElement>("gadget-boost-fill");
            _repairBox = root.Q<VisualElement>("gadget-repair");
            _repairText = root.Q<Label>("gadget-repair-text");
            _repairTrack = root.Q<VisualElement>("gadget-repair-track");
            _repairFill = root.Q<VisualElement>("gadget-repair-fill");
            _supplyBox = root.Q<VisualElement>("gadget-supply");
            _deployHint = root.Q<Label>("gadget-deploy-hint");

            _bound = _panel != null;
            _lastEnabled = !_snapshot.Enabled;
            _lastClassText = null;
            _lastClassId = null;
            _lastKeyLabel = null;
            _lastHintText = null;
            _lastS1Present = _lastS1On = _lastS1Empty = false;
            _lastS1Name = _lastS1Count = null;
            _lastS1Cd = float.NaN;
            _lastS2Present = _lastS2On = _lastS2Empty = false;
            _lastS2Name = _lastS2Count = null;
            _lastS2Cd = float.NaN;
            _lastBinoc = false;
            _lastBinocText = null;
            _lastBoostVis = false;
            _lastBoostRatio = float.NaN;
            _lastRepairVis = _lastRepairMuted = _lastRepairTrackVis = false;
            _lastRepairText = null;
            _lastRepairRatio = float.NaN;
            _lastSupplyVis = false;
            _lastDeployVis = _lastDeployValid = false;
            _lastDeployText = null;
        }
    }
}
