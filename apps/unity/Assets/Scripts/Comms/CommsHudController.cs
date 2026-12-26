using System;
using System.Collections.Generic;
using TenTides.Core.Comms;
using TenTides.UI;
using UnityEngine;
using UnityEngine.UIElements;
using TenTides.Localization;

namespace TenTides.CommsView
{
    /// <summary>
    /// Ràng buộc CommsHudSnapshot lên Assets/UI/Hud/CommsHud.uxml:
    /// marker ping xuyên tường, vòng radio (~), vòng ping (chuột giữa), bảng tin radio,
    /// chat đội, nhãn killcam/spectator và bảng điểm Tab 2 đội (K/D/Điểm, Ping).
    /// </summary>
    public sealed class CommsHudController : MonoBehaviour
    {
        public const string DefaultUxmlPath = "Assets/UI/Hud/CommsHud.uxml";
        private const int MaxRadioFeedRows = 5;
        private const int MaxChatFeedRows = 6;
        private const int MaxScoreRowsPerTeam = 24;

        private static readonly Dictionary<string, string> RadioIcons = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["help"] = "✋",
            ["ammo"] = "▤",
            ["medic"] = "✚",
            ["attack"] = "⚔",
            ["defend"] = "◈",
            ["ack"] = "✔",
            ["retreat"] = "↩",
            ["thanks"] = "♥",
        };

        private static readonly Dictionary<string, string> PingIcons = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["attack"] = "⚔",
            ["defend"] = "◈",
            ["coming"] = "➜",
            ["armor"] = "✚",
            ["seen"] = "👁",
            ["careful"] = "⚠",
        };

        private sealed class MarkerSlotRefs
        {
            public VisualElement Root;
            public VisualElement Arrow;
            public Label Label;
            public Label Dist;
            public int LastKey;
            public string LastKind;
            public bool LastEdge;
            public string LastText;
            public int LastDist = -1;
        }

        private sealed class FeedRowRefs
        {
            public VisualElement Root;
            public Label Text;
            public bool LastVis;
            public bool LastMine;
            public string LastText;
        }

        private sealed class WheelSliceRefs
        {
            public VisualElement Root;
            public bool LastOn;
        }

        private sealed class ScoreRowRefs
        {
            public VisualElement Root;
            public Label Name;
            public Label Kills;
            public Label Deaths;
            public Label Score;
            public Label Ping;
            public VisualElement VoiceIcon;
            public ScoreVoiceMark LastVoice = (ScoreVoiceMark)(-1);
            public bool LastVis;
            public bool LastMe;
            public bool LastDead;
            public string LastName;
            public int LastK = -1;
            public int LastD = -1;
            public int LastS = -1;
            public int LastP = int.MinValue;
        }

        [SerializeField] private UIDocument uiDocument;

        private VisualElement _root;
        private VisualElement _panel;
        private Font _uiFont;
        private bool _bound;

        private VisualElement _marksRoot;
        private readonly MarkerSlotRefs[] _markers = new MarkerSlotRefs[CommsRules.MarkerPool];

        private VisualElement _radioFeedBox;
        private readonly FeedRowRefs[] _radioRows = new FeedRowRefs[MaxRadioFeedRows];

        private VisualElement _chatFeedBox;
        private readonly FeedRowRefs[] _chatRows = new FeedRowRefs[MaxChatFeedRows];
        private VisualElement _chatInputRow;
        private Label _chatChannelLabel;
        private TextField _chatInputField;

        private VisualElement _radioWheelOverlay;
        private Label _radioWheelHub;
        private readonly WheelSliceRefs[] _radioSlices = new WheelSliceRefs[8];

        private VisualElement _pingWheelOverlay;
        private Label _pingWheelHub;
        private readonly WheelSliceRefs[] _pingSlices = new WheelSliceRefs[6];

        private VisualElement _killcamOverlay;
        private Label _killcamWho;
        private Button _killcamSkipBtn;
        private VisualElement _killcamProgressFill;

        private VisualElement _spectateBar;
        private Label _spectateKicker;
        private Label _spectateName;
        private VisualElement _spectateHpTrack;
        private VisualElement _spectateHpFill;
        private Label _spectateHpVal;
        private Label _spectateGun;
        private Label _spectateKeys;

        private VisualElement _scoreboardOverlay;
        private Label _scoreboardMeta;
        private VisualElement _sbRedCol;
        private VisualElement _sbBlueBody;
        private VisualElement _sbRedBody;
        private Label _sbBlueTitle;
        private Label _sbBlueInfo;
        private Label _sbRedInfo;
        private readonly List<ScoreRowRefs> _blueRows = new List<ScoreRowRefs>(MaxScoreRowsPerTeam);
        private readonly List<ScoreRowRefs> _redRows = new List<ScoreRowRefs>(MaxScoreRowsPerTeam);

        private CommsHudSnapshot _snapshot = new CommsHudSnapshot();

        // Dirty-check state
        private bool _lastRadioOpen;
        private int _lastRadioPick = -2;
        private bool _lastPingOpen;
        private int _lastPingPick = -2;
        private bool _lastChatOpen;
        private string _lastChatChannel;
        private bool _lastKcActive;
        private string _lastKcWho;
        private float _lastKcProg = -1f;
        private bool _lastSpActive;
        private bool _lastSpFree;
        private string _lastSpKicker;
        private string _lastSpName;
        private int _lastSpHp = -1;
        private string _lastSpGun;
        private string _lastSpKeys;
        private bool _lastSbVisible;

        public bool IsBound => _bound;
        public string ChatInputText => _chatInputField != null ? _chatInputField.value : "";
        public float PanelWidth => _panel != null && _panel.resolvedStyle.width > 1f ? _panel.resolvedStyle.width : 1920f;
        public float PanelHeight => _panel != null && _panel.resolvedStyle.height > 1f ? _panel.resolvedStyle.height : 1080f;

        public event Action<string> OnChatSubmitted;
        public event Action OnChatCancelled;
        public event Action OnKillcamSkipClicked;

        public void SetSnapshot(CommsHudSnapshot snapshot)
        {
            _snapshot = snapshot ?? new CommsHudSnapshot();
        }

        public void BindDocument(UIDocument doc)
        {
            uiDocument = doc;
            _bound = false;
            EnsureBound();
            Refresh();
        }

        public void BindRoot(VisualElement root)
        {
            _bound = false;
            CacheElements(root);
            Refresh();
        }

        public void FocusChatInput()
        {
            if (_chatInputField == null) return;
            _chatInputField.Focus();
        }

        public void ClearChatInput()
        {
            if (_chatInputField != null)
            {
                _chatInputField.SetValueWithoutNotify("");
            }
        }

        private void OnEnable()
        {
            EnsureBound();
            Refresh();
        }

        private void OnDisable()
        {
            if (_killcamSkipBtn != null)
            {
                _killcamSkipBtn.clicked -= HandleSkipClicked;
            }
            _bound = false;
        }

        private void OnDestroy()
        {
            if (_uiFont != null)
            {
                if (Application.isPlaying) Destroy(_uiFont);
                else DestroyImmediate(_uiFont);
                _uiFont = null;
            }
        }

        private void LateUpdate()
        {
            EnsureBound();
            Refresh();
        }

        private void EnsureBound()
        {
            if (_bound && _panel != null && _panel.panel != null && (uiDocument == null || uiDocument.rootVisualElement == _root)) return;
            if (uiDocument == null) uiDocument = GetComponent<UIDocument>();
            if (uiDocument == null || uiDocument.rootVisualElement == null) return;
            VisualElement hudRoot = uiDocument.rootVisualElement.Q<VisualElement>("comms-hud-root");
            if (hudRoot == null) return;
            if (_root == uiDocument.rootVisualElement && _panel == hudRoot && _bound) return;
            CacheElements(uiDocument.rootVisualElement);
        }

        private void CacheElements(VisualElement root)
        {
            if (root == null) return;
            _root = root;
            _panel = root.Q<VisualElement>("comms-hud-root") ?? root;
            _panel.pickingMode = PickingMode.Ignore;
            EnsureVietnameseFont(_panel);

            _marksRoot = _panel.Q<VisualElement>("cm-marks");
            BuildMarkerPool();

            _radioFeedBox = _panel.Q<VisualElement>("cm-radio-feed");
            BuildFeedPool(_radioFeedBox, _radioRows, "cm-feed-row", "cm-feed-text");

            _chatFeedBox = _panel.Q<VisualElement>("cm-chat-feed");
            BuildFeedPool(_chatFeedBox, _chatRows, "cm-chat-row", "cm-chat-text");

            _chatInputRow = _panel.Q<VisualElement>("cm-chat-input-row");
            _chatChannelLabel = _panel.Q<Label>("cm-chat-channel");
            _chatInputField = _panel.Q<TextField>("cm-chat-input");
            if (_chatInputField != null)
            {
                _chatInputField.RegisterCallback<KeyDownEvent>(HandleChatFieldKeyDown);
            }

            _radioWheelOverlay = _panel.Q<VisualElement>("cm-radio-wheel");
            _radioWheelHub = _panel.Q<Label>("cm-radio-hub");
            BuildWheelSlices(
                _panel.Q<VisualElement>("cm-radio-slices"),
                CommsRules.RadioWheel,
                key => RadioIcons.TryGetValue(key, out string ic) ? ic : "📻",
                key => CommsRules.RadioText.TryGetValue(key, out string txt) ? Loc.Tr(txt) : key,
                156f,
                _radioSlices);

            _pingWheelOverlay = _panel.Q<VisualElement>("cm-ping-wheel");
            _pingWheelHub = _panel.Q<Label>("cm-ping-hub");
            BuildWheelSlices(
                _panel.Q<VisualElement>("cm-ping-slices"),
                CommsRules.PingWheel,
                key => PingIcons.TryGetValue(key, out string ic) ? ic : "◆",
                key => CommsRules.PingLabel.TryGetValue(key, out string txt) ? Loc.Tr(txt) : key,
                148f,
                _pingSlices);

            _killcamOverlay = _panel.Q<VisualElement>("cm-killcam");
            _killcamWho = _panel.Q<Label>("cm-kc-who");
            _killcamSkipBtn = _panel.Q<Button>("cm-kc-skip");
            _killcamProgressFill = _panel.Q<VisualElement>("cm-kc-progress-fill");
            if (_killcamSkipBtn != null)
            {
                _killcamSkipBtn.clicked -= HandleSkipClicked;
                _killcamSkipBtn.clicked += HandleSkipClicked;
            }

            _spectateBar = _panel.Q<VisualElement>("cm-spectate");
            _spectateKicker = _panel.Q<Label>("cm-sp-kicker");
            _spectateName = _panel.Q<Label>("cm-sp-name");
            _spectateHpTrack = _panel.Q<VisualElement>("cm-sp-hp-track");
            _spectateHpFill = _panel.Q<VisualElement>("cm-sp-hp-fill");
            _spectateHpVal = _panel.Q<Label>("cm-sp-hp-val");
            _spectateGun = _panel.Q<Label>("cm-sp-gun");
            _spectateKeys = _panel.Q<Label>("cm-sp-keys");

            _scoreboardOverlay = _panel.Q<VisualElement>("cm-scoreboard");
            _scoreboardMeta = _panel.Q<Label>("cm-sb-meta");
            _sbRedCol = _panel.Q<VisualElement>("cm-sb-col-red");
            _sbBlueBody = _panel.Q<VisualElement>("cm-sb-blue-body");
            _sbRedBody = _panel.Q<VisualElement>("cm-sb-red-body");
            _sbBlueTitle = _panel.Q<Label>("cm-sb-blue-title");
            _sbBlueInfo = _panel.Q<Label>("cm-sb-blue-info");
            _sbRedInfo = _panel.Q<Label>("cm-sb-red-info");

            BuildScorePool(_sbBlueBody, _blueRows);
            BuildScorePool(_sbRedBody, _redRows);

            ResetCaches();
            _bound = true;
        }

        public void Refresh()
        {
            if (uiDocument != null) EnsureBound();
            if (!_bound || _snapshot == null) return;

            RefreshMarkers();
            RefreshRadioFeed();
            RefreshChat();
            RefreshWheels();
            RefreshKillcam();
            RefreshSpectator();
            RefreshScoreboard();
        }

        private void RefreshMarkers()
        {
            List<PingMarkerHudItem> list = _snapshot.Markers;
            int n = Math.Min(list.Count, _markers.Length);
            for (int i = 0; i < n; i++)
            {
                PingMarkerHudItem m = list[i];
                MarkerSlotRefs slot = _markers[i];
                if (slot?.Root == null) continue;

                if (slot.LastKey != m.Key)
                {
                    slot.Root.style.display = DisplayStyle.Flex;
                    slot.LastKey = m.Key;
                }

                if (!string.Equals(slot.LastKind, m.Kind, StringComparison.Ordinal))
                {
                    if (!string.IsNullOrEmpty(slot.LastKind)) slot.Root.RemoveFromClassList(slot.LastKind);
                    slot.LastKind = m.Kind;
                    if (!string.IsNullOrEmpty(m.Kind)) slot.Root.AddToClassList(m.Kind);
                }

                if (slot.LastEdge != m.Edge)
                {
                    slot.LastEdge = m.Edge;
                    slot.Root.EnableInClassList("edge", m.Edge);
                }

                if (!string.Equals(slot.LastText, m.Text, StringComparison.Ordinal))
                {
                    slot.LastText = m.Text;
                    if (slot.Label != null) slot.Label.text = m.Text ?? "";
                }

                if (slot.LastDist != m.DistanceMeters)
                {
                    slot.LastDist = m.DistanceMeters;
                    if (slot.Dist != null) slot.Dist.text = $"{m.DistanceMeters} m";
                }

                slot.Root.style.left = m.ScreenX;
                slot.Root.style.top = m.ScreenY;
                if (m.Edge && slot.Arrow != null)
                {
                    slot.Arrow.style.rotate = new Rotate(new Angle(m.ArrowRad * Mathf.Rad2Deg, AngleUnit.Degree));
                }
            }

            for (int i = n; i < _markers.Length; i++)
            {
                MarkerSlotRefs slot = _markers[i];
                if (slot?.Root != null && slot.LastKey != 0)
                {
                    slot.LastKey = 0;
                    slot.Root.style.display = DisplayStyle.None;
                }
            }
        }

        private void RefreshRadioFeed()
        {
            List<RadioFeedHudItem> list = _snapshot.RadioFeed;
            if (_radioFeedBox != null)
            {
                _radioFeedBox.style.display = list.Count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            }

            int count = Math.Min(list.Count, _radioRows.Length);
            for (int i = 0; i < count; i++)
            {
                RadioFeedHudItem item = list[i];
                FeedRowRefs r = _radioRows[i];
                if (r?.Root == null) continue;
                if (!r.LastVis) { r.LastVis = true; r.Root.style.display = DisplayStyle.Flex; }
                if (r.LastMine != item.Mine) { r.LastMine = item.Mine; r.Root.EnableInClassList("mine", item.Mine); }
                string txt = $"📻 {item.Name}: {item.Text}";
                if (!string.Equals(r.LastText, txt, StringComparison.Ordinal))
                {
                    r.LastText = txt;
                    r.Text.text = txt;
                }
            }
            for (int i = count; i < _radioRows.Length; i++)
            {
                FeedRowRefs r = _radioRows[i];
                if (r?.Root != null && r.LastVis) { r.LastVis = false; r.Root.style.display = DisplayStyle.None; }
            }
        }

        private void RefreshChat()
        {
            List<ChatFeedHudItem> list = _snapshot.ChatFeed;
            int count = Math.Min(list.Count, _chatRows.Length);
            int start = Math.Max(0, list.Count - count);
            for (int i = 0; i < count; i++)
            {
                ChatFeedHudItem item = list[start + i];
                FeedRowRefs r = _chatRows[i];
                if (r?.Root == null) continue;
                if (!r.LastVis) { r.LastVis = true; r.Root.style.display = DisplayStyle.Flex; }
                if (r.LastMine != item.Mine) { r.LastMine = item.Mine; r.Root.EnableInClassList("mine", item.Mine); }
                string ch = item.Channel == "ghost" ? Loc.Tr("[Hồn ma]") : item.Channel == "camp" ? Loc.Tr("[Trại]") : Loc.Tr("[Đội]");
                string txt = $"{ch} {item.Name}: {item.Text}";
                if (!string.Equals(r.LastText, txt, StringComparison.Ordinal))
                {
                    r.LastText = txt;
                    r.Text.text = txt;
                }
            }
            for (int i = count; i < _chatRows.Length; i++)
            {
                FeedRowRefs r = _chatRows[i];
                if (r?.Root != null && r.LastVis) { r.LastVis = false; r.Root.style.display = DisplayStyle.None; }
            }

            if (_chatInputRow != null && _lastChatOpen != _snapshot.ChatOpen)
            {
                _lastChatOpen = _snapshot.ChatOpen;
                _chatInputRow.style.display = _snapshot.ChatOpen ? DisplayStyle.Flex : DisplayStyle.None;
            }
            if (_chatChannelLabel != null && !string.Equals(_lastChatChannel, _snapshot.ChatChannelLabel, StringComparison.Ordinal))
            {
                _lastChatChannel = _snapshot.ChatChannelLabel;
                _chatChannelLabel.text = Loc.Tr(_snapshot.ChatChannelLabel ?? "Đội");
            }
        }

        private void RefreshWheels()
        {
            if (_radioWheelOverlay != null && (_lastRadioOpen != _snapshot.RadioWheelOpen || _lastRadioPick != _snapshot.RadioWheelPick))
            {
                _lastRadioOpen = _snapshot.RadioWheelOpen;
                _lastRadioPick = _snapshot.RadioWheelPick;
                _radioWheelOverlay.style.display = _snapshot.RadioWheelOpen ? DisplayStyle.Flex : DisplayStyle.None;
                for (int i = 0; i < _radioSlices.Length; i++)
                {
                    bool on = _snapshot.RadioWheelOpen && i == _snapshot.RadioWheelPick;
                    if (_radioSlices[i] != null && _radioSlices[i].LastOn != on)
                    {
                        _radioSlices[i].LastOn = on;
                        _radioSlices[i].Root.EnableInClassList("on", on);
                    }
                }
                if (_radioWheelHub != null)
                {
                    int p = _snapshot.RadioWheelPick;
                    _radioWheelHub.text = (p >= 0 && p < CommsRules.RadioWheel.Length)
                        ? Loc.Tr(CommsRules.RadioText[CommsRules.RadioWheel[p]])
                        : Loc.Tr("Bộ đàm · thả ~ để nói");
                }
            }

            if (_pingWheelOverlay != null && (_lastPingOpen != _snapshot.PingWheelOpen || _lastPingPick != _snapshot.PingWheelPick))
            {
                _lastPingOpen = _snapshot.PingWheelOpen;
                _lastPingPick = _snapshot.PingWheelPick;
                _pingWheelOverlay.style.display = _snapshot.PingWheelOpen ? DisplayStyle.Flex : DisplayStyle.None;
                for (int i = 0; i < _pingSlices.Length; i++)
                {
                    bool on = _snapshot.PingWheelOpen && i == _snapshot.PingWheelPick;
                    if (_pingSlices[i] != null && _pingSlices[i].LastOn != on)
                    {
                        _pingSlices[i].LastOn = on;
                        _pingSlices[i].Root.EnableInClassList("on", on);
                    }
                }
                if (_pingWheelHub != null)
                {
                    int p = _snapshot.PingWheelPick;
                    _pingWheelHub.text = (p >= 0 && p < CommsRules.PingWheel.Length)
                        ? Loc.Tr(CommsRules.PingLabel[CommsRules.PingWheel[p]])
                        : Loc.Tr("Đánh dấu · thả chuột giữa");
                }
            }
        }

        private void RefreshKillcam()
        {
            KillcamHudSnapshot kc = _snapshot.Killcam;
            if (_killcamOverlay != null && _lastKcActive != kc.Active)
            {
                _lastKcActive = kc.Active;
                _killcamOverlay.style.display = kc.Active ? DisplayStyle.Flex : DisplayStyle.None;
            }
            if (!kc.Active) return;

            string who = Loc.Tr("{0} · {1}{2} · {3} m", kc.KillerName, kc.WeaponLabel, kc.Headshot ? Loc.Tr(" · vào đầu") : "", kc.DistanceMeters);
            if (_killcamWho != null && !string.Equals(_lastKcWho, who, StringComparison.Ordinal))
            {
                _lastKcWho = who;
                _killcamWho.text = who;
            }

            float p = Mathf.Clamp01(kc.Progress01);
            if (_killcamProgressFill != null && Math.Abs(_lastKcProg - p) > 0.002f)
            {
                _lastKcProg = p;
                _killcamProgressFill.style.width = Length.Percent(p * 100f);
            }
        }

        private void RefreshSpectator()
        {
            SpectatorHudSnapshot sp = _snapshot.Spectator;
            if (_spectateBar != null && _lastSpActive != sp.Active)
            {
                _lastSpActive = sp.Active;
                _spectateBar.style.display = sp.Active ? DisplayStyle.Flex : DisplayStyle.None;
            }
            if (!sp.Active) return;

            if (_lastSpFree != sp.FreeCam)
            {
                _lastSpFree = sp.FreeCam;
                if (_spectateHpTrack != null) _spectateHpTrack.style.display = sp.FreeCam || string.IsNullOrEmpty(sp.TargetName) ? DisplayStyle.None : DisplayStyle.Flex;
                if (_spectateHpVal != null) _spectateHpVal.style.display = sp.FreeCam || string.IsNullOrEmpty(sp.TargetName) ? DisplayStyle.None : DisplayStyle.Flex;
                if (_spectateGun != null) _spectateGun.style.display = sp.FreeCam ? DisplayStyle.None : DisplayStyle.Flex;
            }

            string kicker = sp.FreeCam ? "" : (string.IsNullOrEmpty(sp.TargetName) ? "" : (sp.EverAlive ? Loc.Tr("Đang xem") : Loc.Tr("Đang xem trận")));
            string name = sp.FreeCam ? Loc.Tr("Camera tự do") : (string.IsNullOrEmpty(sp.TargetName) ? Loc.Tr("Không còn ai để xem") : sp.TargetName);
            if (_spectateKicker != null && !string.Equals(_lastSpKicker, kicker, StringComparison.Ordinal))
            {
                _lastSpKicker = kicker;
                _spectateKicker.text = kicker;
                _spectateKicker.style.display = string.IsNullOrEmpty(kicker) ? DisplayStyle.None : DisplayStyle.Flex;
            }
            if (_spectateName != null && !string.Equals(_lastSpName, name, StringComparison.Ordinal))
            {
                _lastSpName = name;
                _spectateName.text = name;
            }

            if (!sp.FreeCam && !string.IsNullOrEmpty(sp.TargetName))
            {
                int hpInt = Mathf.RoundToInt(sp.Hp);
                float ratio = sp.MaxHp > 0f ? Mathf.Clamp01(sp.Hp / sp.MaxHp) : 0f;
                if (_lastSpHp != hpInt)
                {
                    _lastSpHp = hpInt;
                    if (_spectateHpVal != null) _spectateHpVal.text = hpInt.ToString();
                    if (_spectateHpFill != null) _spectateHpFill.style.width = Length.Percent(ratio * 100f);
                }
                string gun = sp.WeaponLabel ?? "";
                if (sp.ArmorLevel > 0) gun += Loc.Tr(" · giáp {0}", sp.ArmorLevel);
                if (sp.HelmetLevel > 0) gun += Loc.Tr(" · mũ {0}", sp.HelmetLevel);
                if (_spectateGun != null && !string.Equals(_lastSpGun, gun, StringComparison.Ordinal))
                {
                    _lastSpGun = gun;
                    _spectateGun.text = gun;
                }
            }

            string keys = sp.FreeCam
                ? Loc.Tr("Q/E hoặc chuột trái/phải: đổi người · Space thôi bay · WASD bay, Shift nhanh")
                : Loc.Tr("Q/E hoặc chuột trái/phải: đổi người{0} · Space camera tự do", sp.SquadMode ? Loc.Tr(" (đội mình)") : "");
            if (_spectateKeys != null && !string.Equals(_lastSpKeys, keys, StringComparison.Ordinal))
            {
                _lastSpKeys = keys;
                _spectateKeys.text = keys;
            }
        }

        private void RefreshScoreboard()
        {
            ScoreboardSnapshot sb = _snapshot.Scoreboard;
            // Một nguồn sự thật: khi MatchFlow có bảng điểm Tab riêng (ScoreboardGate) thì bảng này không hiện nữa (chỉ cấp số liệu cho nó).
            bool show = ScoreboardGate.SecondaryVisible(sb.Visible);
            if (_scoreboardOverlay != null && _lastSbVisible != show)
            {
                _lastSbVisible = show;
                _scoreboardOverlay.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            }
            if (!show) return;

            if (_scoreboardMeta != null)
            {
                string modeText = Loc.Tr(sb.ModeLabel);
                if (sb.HasTimeLimit)
                {
                    string clock = HudModel.FormatTimeMmSs(sb.TimeLeftSeconds);
                    _scoreboardMeta.text = string.IsNullOrEmpty(modeText) ? clock : $"{modeText} · {clock}";
                }
                else
                {
                    _scoreboardMeta.text = modeText;
                }
            }

            if (_sbRedCol != null)
            {
                _sbRedCol.style.display = sb.IsTeamMode ? DisplayStyle.Flex : DisplayStyle.None;
            }

            if (_sbBlueTitle != null)
            {
                _sbBlueTitle.text = Loc.Tr(sb.IsTeamMode ? "PHE XANH" : "NGƯỜI CHƠI");
            }

            if (_sbBlueInfo != null)
            {
                _sbBlueInfo.text = sb.IsTeamMode
                    ? Loc.Tr("Vé: {0} · Sống: {1}", sb.BlueTickets, sb.BlueAlive)
                    : Loc.Tr("Sống: {0}", sb.BlueAlive);
            }

            if (_sbRedInfo != null && sb.IsTeamMode)
            {
                _sbRedInfo.text = Loc.Tr("Vé: {0} · Sống: {1}", sb.RedTickets, sb.RedAlive);
            }

            ApplyScoreRows(_sbBlueBody, _blueRows, sb.BlueRows);
            ApplyScoreRows(_sbRedBody, _redRows, sb.RedRows);
        }

        private static void ApplyScoreRows(VisualElement container, List<ScoreRowRefs> pool, List<ScoreboardRow> rows)
        {
            if (container == null) return;
            while (pool.Count < rows.Count)
            {
                pool.Add(CreateScoreRow(container));
            }

            for (int i = 0; i < rows.Count; i++)
            {
                ScoreboardRow d = rows[i];
                ScoreRowRefs r = pool[i];
                if (!r.LastVis) { r.LastVis = true; r.Root.style.display = DisplayStyle.Flex; }
                if (r.LastMe != d.IsMe) { r.LastMe = d.IsMe; r.Root.EnableInClassList("me", d.IsMe); }
                bool dead = !d.Alive;
                if (r.LastDead != dead) { r.LastDead = dead; r.Root.EnableInClassList("dead", dead); }

                string displayName = string.IsNullOrEmpty(d.RoleTag) ? d.Name : $"[{d.RoleTag}] {d.Name}";
                if (d.IsMe) displayName += Loc.Tr(" (bạn)");
                if (!string.Equals(r.LastName, displayName, StringComparison.Ordinal))
                {
                    r.LastName = displayName;
                    r.Name.text = displayName;
                }
                if (r.LastK != d.Kills) { r.LastK = d.Kills; r.Kills.text = d.Kills.ToString(); }
                if (r.LastD != d.Deaths) { r.LastD = d.Deaths; r.Deaths.text = d.Deaths.ToString(); }
                if (r.LastS != d.Score) { r.LastS = d.Score; r.Score.text = d.Score.ToString(); }
                if (r.LastVoice != d.Voice)
                {
                    r.LastVoice = d.Voice;
                    Texture2D icon = ScoreVoiceMarks.IconOf(d.Voice);
                    r.VoiceIcon.style.backgroundImage = icon != null ? new StyleBackground(icon) : new StyleBackground(StyleKeyword.None);
                    r.VoiceIcon.style.display = icon != null ? DisplayStyle.Flex : DisplayStyle.None;
                }
                int pingKey = d.Bot ? -2 : d.PingMs;
                if (r.LastP != pingKey)
                {
                    r.LastP = pingKey;
                    r.Ping.text = d.Bot ? "BOT" : (d.PingMs >= 0 ? $"{d.PingMs} ms" : "—");
                }
            }

            for (int i = rows.Count; i < pool.Count; i++)
            {
                ScoreRowRefs r = pool[i];
                if (r.LastVis) { r.LastVis = false; r.Root.style.display = DisplayStyle.None; }
            }
        }

        private void BuildMarkerPool()
        {
            if (_marksRoot == null) return;
            _marksRoot.Clear();
            for (int i = 0; i < _markers.Length; i++)
            {
                var root = new VisualElement { name = $"cm-mark-{i}", pickingMode = PickingMode.Ignore };
                root.AddToClassList("cm-mark");

                var arrow = new VisualElement { pickingMode = PickingMode.Ignore };
                arrow.AddToClassList("cm-arrow");
                var tip = new VisualElement { pickingMode = PickingMode.Ignore };
                tip.AddToClassList("cm-arrow-tip");
                arrow.Add(tip);

                var icon = new VisualElement { pickingMode = PickingMode.Ignore };
                icon.AddToClassList("cm-icon");

                var label = new Label("") { pickingMode = PickingMode.Ignore };
                label.AddToClassList("cm-label");

                var dist = new Label("0 m") { pickingMode = PickingMode.Ignore };
                dist.AddToClassList("cm-dist");

                root.Add(arrow);
                root.Add(icon);
                root.Add(label);
                root.Add(dist);
                _marksRoot.Add(root);

                _markers[i] = new MarkerSlotRefs
                {
                    Root = root,
                    Arrow = arrow,
                    Label = label,
                    Dist = dist,
                };
            }
        }

        private static void BuildFeedPool(VisualElement container, FeedRowRefs[] pool, string rowCls, string textCls)
        {
            if (container == null) return;
            container.Clear();
            for (int i = 0; i < pool.Length; i++)
            {
                var row = new VisualElement { pickingMode = PickingMode.Ignore };
                row.AddToClassList(rowCls);
                var lbl = new Label("") { pickingMode = PickingMode.Ignore };
                lbl.AddToClassList(textCls);
                row.Add(lbl);
                container.Add(row);
                pool[i] = new FeedRowRefs { Root = row, Text = lbl };
            }
        }

        private static void BuildWheelSlices(
            VisualElement container,
            string[] items,
            Func<string, string> iconOf,
            Func<string, string> labelOf,
            float radiusPx,
            WheelSliceRefs[] dest)
        {
            if (container == null) return;
            container.Clear();
            int n = Math.Min(items.Length, dest.Length);
            const float center = 210f;
            const float halfW = 58f;
            const float halfH = 28f;

            for (int i = 0; i < n; i++)
            {
                float a = (i / (float)n) * Mathf.PI * 2f;
                float cx = center + Mathf.Sin(a) * radiusPx - halfW;
                float cy = center - Mathf.Cos(a) * radiusPx - halfH;

                var slice = new VisualElement { pickingMode = PickingMode.Ignore };
                slice.AddToClassList("cm-slice");
                slice.style.left = cx;
                slice.style.top = cy;

                var ic = new Label(iconOf(items[i])) { pickingMode = PickingMode.Ignore };
                ic.AddToClassList("cm-slice-icon");
                var txt = new Label(labelOf(items[i])) { pickingMode = PickingMode.Ignore };
                txt.AddToClassList("cm-slice-text");

                slice.Add(ic);
                slice.Add(txt);
                container.Add(slice);
                dest[i] = new WheelSliceRefs { Root = slice };
            }
        }

        private static void BuildScorePool(VisualElement container, List<ScoreRowRefs> pool)
        {
            pool.Clear();
            if (container == null) return;
            container.Clear();
            for (int i = 0; i < MaxScoreRowsPerTeam; i++)
            {
                pool.Add(CreateScoreRow(container));
            }
        }

        private static ScoreRowRefs CreateScoreRow(VisualElement container)
        {
            var row = new VisualElement { pickingMode = PickingMode.Ignore };
            row.AddToClassList("cm-sb-row");

            var name = new Label("") { pickingMode = PickingMode.Ignore };
            name.AddToClassList("cm-sb-cell");
            name.AddToClassList("col-name");

            var k = new Label("0") { pickingMode = PickingMode.Ignore };
            k.AddToClassList("cm-sb-cell");
            k.AddToClassList("col-num");

            var d = new Label("0") { pickingMode = PickingMode.Ignore };
            d.AddToClassList("cm-sb-cell");
            d.AddToClassList("col-num");

            var s = new Label("0") { pickingMode = PickingMode.Ignore };
            s.AddToClassList("cm-sb-cell");
            s.AddToClassList("col-score");

            var p = new Label("—") { pickingMode = PickingMode.Ignore };
            p.AddToClassList("cm-sb-cell");
            p.AddToClassList("col-ping");

            // Biểu tượng giọng nói (micro / bộ đàm / tắt tiếng) nằm sát mép phải ô tên; ẩn khi không có dấu.
            var voice = new VisualElement { name = "cm-sb-voice", pickingMode = PickingMode.Ignore };
            voice.style.position = Position.Absolute;
            voice.style.right = 2f;
            voice.style.top = 2f;
            voice.style.width = 14f;
            voice.style.height = 14f;
            voice.style.display = DisplayStyle.None;
            name.Add(voice);

            row.Add(name);
            row.Add(k);
            row.Add(d);
            row.Add(s);
            row.Add(p);
            container.Add(row);

            return new ScoreRowRefs { Root = row, Name = name, Kills = k, Deaths = d, Score = s, Ping = p, VoiceIcon = voice };
        }

        private void ResetCaches()
        {
            _lastRadioOpen = false;
            _lastRadioPick = -2;
            _lastPingOpen = false;
            _lastPingPick = -2;
            _lastChatOpen = false;
            _lastChatChannel = null;
            _lastKcActive = false;
            _lastKcWho = null;
            _lastKcProg = -1f;
            _lastSpActive = false;
            _lastSpFree = false;
            _lastSpKicker = null;
            _lastSpName = null;
            _lastSpHp = -1;
            _lastSpGun = null;
            _lastSpKeys = null;
            _lastSbVisible = false;
        }

        private void EnsureVietnameseFont(VisualElement target)
        {
            if (_uiFont == null)
            {
                _uiFont = Font.CreateDynamicFontFromOSFont(
                    new[] { "Helvetica Neue", "Arial", "Segoe UI", "Liberation Sans", "DejaVu Sans" },
                    14);
            }
            if (_uiFont != null && target != null)
            {
                target.style.unityFontDefinition = new StyleFontDefinition(_uiFont);
            }
        }

        private void HandleChatFieldKeyDown(KeyDownEvent evt)
        {
            if (evt.keyCode == KeyCode.Return || evt.keyCode == KeyCode.KeypadEnter)
            {
                evt.StopPropagation();
                OnChatSubmitted?.Invoke(_chatInputField != null ? _chatInputField.value : "");
            }
            else if (evt.keyCode == KeyCode.Escape)
            {
                evt.StopPropagation();
                OnChatCancelled?.Invoke();
            }
        }

        private void HandleSkipClicked()
        {
            OnKillcamSkipClicked?.Invoke();
        }
    }
}
