// Vòng đời trận như web: sảnh (chủ phòng bắt đầu trận, chọn chế độ, lớp), chơi, gục → Deploy (chọn lớp, chỗ hồi sinh,
// gửi "respawn") hoặc màn gục (solo), kết thúc → tổng kết "matchSummary". Esc tạm dừng, Tab bảng điểm, khóa chuột theo màn.
// Mọi payload gửi lên đi qua MessageValidator.Validate trước khi Send.
using System;
using System.Collections.Generic;
using Colyseus;
using TenTides.Core.Gadgets;
using TenTides.Core.Protocol;
using TenTides.Input;
using TenTides.Net;
using TenTides.Net.Schema;
using TenTides.Player;
using TenTides.Settings;
using TenTides.UI;
using TenTides.Weapons;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;
using Cursor = UnityEngine.Cursor;

namespace TenTides.Game
{
    [DefaultExecutionOrder(-90)]
    public sealed class MatchFlow : MonoBehaviour
    {
        private const float RefreshInterval = 0.1f;
        private const float ScoreRefreshInterval = 0.25f;
        private static readonly Key[] DigitKeys = { Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5 };

        [SerializeField] private HudView hudView;
        [SerializeField] private UIDocument uiDocument;
        [SerializeField] private NetClient netClient;
        [SerializeField] private PlayerMotor playerMotor;
        [SerializeField] private WeaponController weapon;

        private TenTidesInput _keys;
        private VisualElement _root;
        private VisualElement _hudRoot;
        private MatchScreen _screen = MatchScreen.Connecting;
        private bool _leftByUser;
        private bool _pauseOpen;
        private bool _gameplayOn;
        private MatchSummaryMessage _summary;
        private string _role = "rifle";
        private string _spawnAt = "hq";
        private string _spawnSig = "";
        private float _nextRefresh;
        private float _nextScoreRefresh;
        private readonly List<ScoreRow> _rows = new List<ScoreRow>(40);
        private readonly List<string> _spawnIds = new List<string>(8);
        private readonly List<string> _ownedFlags = new List<string>(8);

        private VisualElement _scorePanel;
        private VisualElement _scoreBody;
        private VisualElement _deployPanel;
        private Label _deployTitle;
        private Label _deployRoleInfo;
        private Label _deployHint;
        private VisualElement _spawns;
        private Button _deployGo;
        private readonly Button[] _roleButtons = new Button[5];
        private VisualElement _deadPanel;
        private Label _deadSub;
        private VisualElement _lobbyPanel;
        private Label _lobbyInfo;
        private Label _lobbyWait;
        private Button _lobbyStart;
        private Button _lobbySolo;
        private Button _lobbyWar;
        private VisualElement _lobbyClassRow;
        private readonly Button[] _lobbyClassButtons = new Button[4];
        private VisualElement _summaryPanel;
        private Label _summaryWinner;
        private Label _summaryMvp;
        private VisualElement _summaryBody;
        private Button _summaryStart;
        private VisualElement _pausePanel;
        private VisualElement _statusPanel;
        private Label _statusText;

        /// <summary>Màn hiện tại (để kiểm trong Play mode).</summary>
        public MatchScreen Screen => _screen;
        public bool PauseOpen => _pauseOpen;
        public bool GameplayOn => _gameplayOn;
        public string SpawnAt => _spawnAt;
        public string Role => _role;

        private void Awake()
        {
            if (hudView == null) hudView = GetComponent<HudView>();
            if (uiDocument == null) uiDocument = GetComponent<UIDocument>();
            if (netClient == null) netClient = FindFirstObjectByType<NetClient>();
            if (playerMotor == null) playerMotor = FindFirstObjectByType<PlayerMotor>();
            if (weapon == null) weapon = FindFirstObjectByType<WeaponController>();
        }

        private void OnEnable()
        {
            if (netClient == null) return;
            netClient.OnMatchSummaryReceived += HandleSummary;
            netClient.OnFlagReceived += HandleFlag;
        }

        private void OnDisable()
        {
            if (netClient == null) return;
            netClient.OnMatchSummaryReceived -= HandleSummary;
            netClient.OnFlagReceived -= HandleFlag;
        }

        private void Start()
        {
            hudView.EnsureInitialized();
            VisualElement doc = uiDocument.rootVisualElement;
            _root = doc.Q<VisualElement>("match-root");
            _hudRoot = doc.Q<VisualElement>("hud-root");
            if (_root == null || _hudRoot == null)
            {
                Debug.LogError("[Game] BattleHud.uxml thiếu match-root hoặc hud-root");
                enabled = false;
                return;
            }

            _root.style.unityFontDefinition = _hudRoot.style.unityFontDefinition;
            BindElements();

            _keys = new TenTidesInput();
            InputRebindStore.ApplySavedOverrides(_keys);
            _keys.Player.Enable();
            SetGameplay(false);
            ApplyScreen(_screen);
        }

        private void OnDestroy()
        {
            _keys?.Player.Disable();
            _keys?.Dispose();
            _keys = null;
        }

        private void Update()
        {
            if (_root == null || netClient == null) return;

            bool connected = netClient.IsConnected;
            IslandState s = netClient.Room?.State;
            bool hasMe = netClient.TryGetMyServerPlayer(out PlayerState me);
            string phase = s != null ? s.phase : MatchRules.PhaseLobby;
            string mode = s != null ? s.battleMode : MatchRules.ModeSolo;
            MatchScreen next = MatchRules.ResolveScreen(connected, _leftByUser, phase, hasMe, hasMe && me.alive, mode);
            if (next != _screen)
            {
                OnScreenChanged(next, me);
            }

            if (phase != MatchRules.PhaseEnded)
            {
                _summary = null;
            }

            if (_keys.Player.Pause.WasPressedThisFrame() && MatchRules.CanPause(_screen))
            {
                if (SettingsMenuBridge.IsRebinding)
                {
                    // Đang chờ gán phím mới trong màn Cài đặt.
                }
                else if (SettingsMenuBridge.IsOpen)
                {
                    SettingsMenuBridge.RequestClose();
                }
                else
                {
                    SetPause(!_pauseOpen);
                }
            }
            else if (_pauseOpen && !MatchRules.CanPause(_screen))
            {
                SettingsMenuBridge.RequestClose();
                SetPause(false);
            }

            bool gameplay = MatchRules.IsGameplay(_screen, _pauseOpen);
            if (gameplay != _gameplayOn)
            {
                SetGameplay(gameplay);
            }
            else if (gameplay && !TenTides.CommsView.WarCommandController.AnyOpen && Cursor.lockState != CursorLockMode.Locked && Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
            {
                // Bấm vào cảnh để khóa chuột lại (sau Esc hay khi đổi cửa sổ).
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }

            if (_screen == MatchScreen.Deploy && !_pauseOpen)
            {
                HandleDeployKeys(me);
            }

            if (Time.unscaledTime >= _nextRefresh)
            {
                _nextRefresh = Time.unscaledTime + RefreshInterval;
                Refresh(s, me, hasMe);
            }

            bool tabHeld = _keys.Player.Scoreboard.IsPressed() && !_pauseOpen && MatchRules.CanPause(_screen);
            bool scoreShown = tabHeld || (phase == MatchRules.PhaseEnded && _summary == null);
            SetShown(_scorePanel, scoreShown);
            if (scoreShown && s != null && Time.unscaledTime >= _nextScoreRefresh)
            {
                _nextScoreRefresh = Time.unscaledTime + ScoreRefreshInterval;
                RebuildScore(s);
            }
        }

        // ------------------------------------------------------------------ màn và chuột/phím

        private void OnScreenChanged(MatchScreen next, PlayerState me)
        {
            if (next == MatchScreen.Deploy && _screen != MatchScreen.Deploy)
            {
                _role = MatchRules.RoleForClass(me != null && me.gear != null ? me.gear.cls : "");
                _spawnAt = "hq";
                _spawnSig = "";
            }

            _screen = next;
            ApplyScreen(next);
        }

        private void ApplyScreen(MatchScreen screen)
        {
            SetShown(_hudRoot, screen == MatchScreen.Playing || screen == MatchScreen.Deploy || screen == MatchScreen.Dead);
            SetShown(_deployPanel, screen == MatchScreen.Deploy);
            SetShown(_deadPanel, screen == MatchScreen.Dead);
            // Sảnh cũ tắt hẳn: sảnh mới (TenTides.Lobby.LobbyView) lo màn vào game, chọn chế độ, lớp, bắt đầu.
            SetShown(_lobbyPanel, false);
            SetShown(_summaryPanel, screen == MatchScreen.Summary);
            SetShown(_statusPanel, screen == MatchScreen.Connecting || screen == MatchScreen.Disconnected);
            if (screen != MatchScreen.Playing && screen != MatchScreen.Deploy && screen != MatchScreen.Dead)
            {
                SetShown(_pausePanel, false);
                _pauseOpen = false;
            }
        }

        private void SetPause(bool open)
        {
            _pauseOpen = open;
            if (!open && SettingsMenuBridge.IsOpen)
            {
                SettingsMenuBridge.RequestClose();
            }
            SetShown(_pausePanel, open);
        }

        /// <summary>Bật/tắt điều khiển nhân vật (PlayerMotor Input) và khóa chuột theo đó.</summary>
        private void SetGameplay(bool on)
        {
            _gameplayOn = on;
            TenTidesInput input = playerMotor != null ? playerMotor.Input : null;
            if (input != null)
            {
                if (on) input.Player.Enable();
                else input.Player.Disable();
            }

            Cursor.lockState = on ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !on;
        }

        private void HandleDeployKeys(PlayerState me)
        {
            Keyboard kb = Keyboard.current;
            if (kb == null) return;
            for (int i = 0; i < DigitKeys.Length; i++)
            {
                if (kb[DigitKeys[i]].wasPressedThisFrame)
                {
                    _role = MatchRules.RoleIds[i];
                }
            }

            bool ready = me != null && me.respawn <= 0;
            if (ready && (kb.enterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame))
            {
                SendRespawn();
            }
        }

        // ------------------------------------------------------------------ gửi message (đều qua MessageValidator)

        private void SendStart()
        {
            Room<IslandState> room = netClient != null ? netClient.Room : null;
            if (room == null) return;
            _ = room.Send(MessageNames.Start);
        }

        private void SendBattleSettings(string mode)
        {
            Room<IslandState> room = netClient != null ? netClient.Room : null;
            if (room == null) return;
            var msg = new BattleSettingsMessage { mode = mode };
            string err = MessageValidator.Validate(msg);
            if (err != null)
            {
                Debug.LogError($"[Game] battleSettings invalid, not sent: {err}");
                return;
            }

            _ = room.Send(MessageNames.BattleSettings, msg.ToWire());
        }

        private void SendPickClass(string cls)
        {
            Room<IslandState> room = netClient != null ? netClient.Room : null;
            if (room == null) return;
            var msg = new PickClassMessage { cls = cls };
            string err = MessageValidator.Validate(msg);
            if (err != null)
            {
                Debug.LogError($"[Game] pickClass invalid, not sent: {err}");
                return;
            }

            _ = room.Send(MessageNames.PickClass, msg.ToWire());
        }

        private void SendRespawn()
        {
            Room<IslandState> room = netClient != null ? netClient.Room : null;
            if (room == null) return;
            var msg = new RespawnMessage { at = _spawnAt, role = _role };
            string err = MessageValidator.Validate(msg);
            if (err != null)
            {
                Debug.LogError($"[Game] respawn invalid, not sent: {err}");
                return;
            }

            _ = room.Send(MessageNames.Respawn, msg.ToWire());
        }

        private async void LeaveRoom()
        {
            _leftByUser = true;
            SetPause(false);
            if (netClient != null)
            {
                await netClient.LeaveCleanlyAsync();
            }
        }

        private void Rejoin()
        {
            _leftByUser = false;
            if (netClient != null)
            {
                _ = netClient.ConnectAsync();
            }
        }

        private bool IsHost(IslandState s) => s != null && netClient != null && !string.IsNullOrEmpty(netClient.MyPlayerId) && s.hostId == netClient.MyPlayerId;

        // ------------------------------------------------------------------ sự kiện từ server

        private void HandleSummary(MatchSummaryMessage m)
        {
            _summary = m;
            BuildSummary();
        }

        private void HandleFlag(FlagPayload f)
        {
            if (f == null || hudView == null) return;
            bool mine = netClient != null && netClient.TryGetMyServerPlayer(out PlayerState me) && me != null && me.team == f.side;
            string text = mine ? $"Phe mình chiếm {f.name}" : $"{MatchRules.SideName(f.side)} chiếm {f.name}";
            hudView.Model.ShowToast(text);
        }

        // ------------------------------------------------------------------ dựng UI

        private void BindElements()
        {
            _scorePanel = Q<VisualElement>("match-score");
            _scoreBody = Q<VisualElement>("score-body");

            _deployPanel = Q<VisualElement>("deploy-panel");
            _deployTitle = Q<Label>("deploy-title");
            _deployRoleInfo = Q<Label>("deploy-role-info");
            _deployHint = Q<Label>("deploy-hint");
            _spawns = Q<VisualElement>("deploy-spawns");
            _deployGo = Q<Button>("deploy-go");
            for (int i = 0; i < _roleButtons.Length; i++)
            {
                int index = i;
                _roleButtons[i] = Q<Button>($"deploy-role-{i}");
                _roleButtons[i].clicked += () => { _role = MatchRules.RoleIds[index]; };
            }
            _deployGo.clicked += () => SendRespawn();

            _deadPanel = Q<VisualElement>("dead-panel");
            _deadSub = Q<Label>("dead-sub");
            Q<Button>("dead-leave").clicked += LeaveRoom;

            _lobbyPanel = Q<VisualElement>("lobby-panel");
            _lobbyInfo = Q<Label>("lobby-info");
            _lobbyWait = Q<Label>("lobby-wait");
            _lobbyStart = Q<Button>("lobby-start");
            _lobbySolo = Q<Button>("lobby-mode-solo");
            _lobbyWar = Q<Button>("lobby-mode-war");
            _lobbyClassRow = Q<VisualElement>("lobby-class-row");
            _lobbyStart.clicked += () => { if (IsHost(netClient?.Room?.State)) SendStart(); };
            _lobbySolo.clicked += () => { if (IsHost(netClient?.Room?.State)) SendBattleSettings(MatchRules.ModeSolo); };
            _lobbyWar.clicked += () => { if (IsHost(netClient?.Room?.State)) SendBattleSettings(MatchRules.ModeWar); };
            for (int i = 0; i < _lobbyClassButtons.Length; i++)
            {
                int index = i;
                _lobbyClassButtons[i] = Q<Button>($"lobby-cls-{i}");
                _lobbyClassButtons[i].clicked += () => SendPickClass(ClassCatalog.SoldierClassIds[index]);
            }

            _summaryPanel = Q<VisualElement>("summary-panel");
            _summaryWinner = Q<Label>("summary-winner");
            _summaryMvp = Q<Label>("summary-mvp");
            _summaryBody = Q<VisualElement>("summary-body");
            _summaryStart = Q<Button>("summary-start");
            _summaryStart.clicked += () => SendStart();
            Q<Button>("summary-leave").clicked += LeaveRoom;

            _pausePanel = Q<VisualElement>("pause-panel");
            Q<Button>("pause-resume").clicked += () => SetPause(false);
            Button pauseSettings = _root.Q<Button>("pause-settings");
            if (pauseSettings != null) pauseSettings.clicked += SettingsMenuBridge.RequestOpen;
            Q<Button>("pause-leave").clicked += LeaveRoom;

            _statusPanel = Q<VisualElement>("status-panel");
            _statusText = Q<Label>("status-text");
            Q<Button>("status-retry").clicked += Rejoin;
        }

        private T Q<T>(string name) where T : VisualElement
        {
            T el = _root.Q<T>(name);
            if (el == null) Debug.LogError($"[Game] thiếu phần tử UI '{name}' trong BattleHud.uxml");
            return el;
        }

        private void Refresh(IslandState s, PlayerState me, bool hasMe)
        {
            switch (_screen)
            {
                case MatchScreen.Connecting:
                    _statusText.text = "Đang vào phòng…";
                    break;
                case MatchScreen.Disconnected:
                    _statusText.text = "Đã rời phòng";
                    break;
                case MatchScreen.Lobby:
                    RefreshLobby(s);
                    break;
                case MatchScreen.Deploy:
                    if (hasMe) RefreshDeploy(s, me);
                    break;
                case MatchScreen.Dead:
                    if (hasMe) RefreshDead(s, me);
                    break;
                case MatchScreen.Summary:
                    _summaryStart.SetEnabled(IsHost(s));
                    break;
            }
        }

        private void RefreshLobby(IslandState s)
        {
            if (s == null) return;
            bool host = IsHost(s);
            string hostName = HudBinder.NameOf(s, s.hostId);
            _lobbyInfo.text = $"Chế độ: {MatchRules.ModeName(s.battleMode)} · Chủ phòng: {hostName}";
            _lobbyWait.text = host ? "" : "Chờ chủ phòng bắt đầu trận";
            _lobbyStart.SetEnabled(host);
            _lobbySolo.SetEnabled(host);
            _lobbyWar.SetEnabled(host);
            _lobbySolo.EnableInClassList("on", s.battleMode == MatchRules.ModeSolo);
            _lobbyWar.EnableInClassList("on", s.battleMode == MatchRules.ModeWar);

            bool teamMode = s.battleMode == MatchRules.ModeWar || s.battleMode == "squad";
            _lobbyClassRow.style.display = teamMode ? DisplayStyle.Flex : DisplayStyle.None;
            string cls = netClient != null && netClient.TryGetMyServerPlayer(out PlayerState me) && me.gear != null ? me.gear.cls : "";
            for (int i = 0; i < _lobbyClassButtons.Length; i++)
            {
                string id = ClassCatalog.SoldierClassIds[i];
                _lobbyClassButtons[i].text = MatchRules.ClassName(id);
                _lobbyClassButtons[i].EnableInClassList("on", cls == id);
            }
        }

        private void RefreshDeploy(IslandState s, PlayerState me)
        {
            int wait = Mathf.CeilToInt((float)me.respawn);
            bool ready = wait <= 0;
            _deployTitle.text = ready ? "Chọn chỗ hồi sinh" : $"Hồi sinh sau {wait}s";
            for (int i = 0; i < _roleButtons.Length; i++)
            {
                string role = MatchRules.RoleIds[i];
                _roleButtons[i].text = $"{i + 1}. {MatchRules.RoleName(role)}";
                _roleButtons[i].EnableInClassList("on", _role == role);
            }

            _deployRoleInfo.text = MatchRules.RoleInfo(_role);
            RebuildSpawns(s, me);
            _deployGo.SetEnabled(ready);
            _deployGo.text = ready ? "Xuất kích (Enter)" : $"Chờ {wait}s…";
            _deployHint.text = "Không chọn thì tự hồi sinh ở căn cứ sau ít giây.";
        }

        /// <summary>Điểm hồi sinh: căn cứ, và các cứ điểm phe mình đang giữ (web WarHud Deploy).</summary>
        private void RebuildSpawns(IslandState s, PlayerState me)
        {
            _ownedFlags.Clear();
            if (s.flags != null)
            {
                foreach (KeyValuePair<string, TenTides.Net.Schema.FlagState> kv in s.flags)
                {
                    if (kv.Value != null && kv.Value.owner == me.team && !string.IsNullOrEmpty(me.team)) _ownedFlags.Add(kv.Key);
                }
            }
            _ownedFlags.Sort(string.CompareOrdinal);

            string sig = string.Join(",", _ownedFlags);
            if (sig == _spawnSig) return;
            _spawnSig = sig;

            _spawns.Clear();
            _spawnIds.Clear();
            AddSpawn("hq", "Căn cứ");
            foreach (string id in _ownedFlags)
            {
                TenTides.Net.Schema.FlagState f = s.flags[id];
                AddSpawn(id, $"{id} {f.name}");
            }

            if (!_spawnIds.Contains(_spawnAt)) _spawnAt = "hq";
        }

        private void AddSpawn(string id, string label)
        {
            _spawnIds.Add(id);
            var b = new Button { text = label };
            b.AddToClassList("m-btn");
            b.clicked += () => { _spawnAt = id; };
            _spawns.Add(b);
        }

        private void RefreshDead(IslandState s, PlayerState me)
        {
            if (s == null)
            {
                _deadSub.text = "";
                return;
            }

            KillState killer = null;
            if (s.feed != null)
            {
                foreach (KillState k in s.feed)
                {
                    if (k != null && k.victim == netClient.MyPlayerId) killer = k;
                }
            }

            _deadSub.text = killer != null
                ? $"{HudBinder.NameOf(s, killer.killer)} đã hạ bạn · {HudBinder.WeaponLabel(killer.weapon, weapon != null ? weapon.Tables : null)}. Chờ hết trận hoặc rời phòng."
                : "Chờ hết trận hoặc rời phòng.";
        }

        private void RebuildScore(IslandState s)
        {
            _scoreBody.Clear();
            MatchRules.BuildScoreRows(s, netClient.MyPlayerId, _rows);
            bool teamMode = s.battleMode != MatchRules.ModeSolo;
            string lastTeam = null;
            for (int i = 0; i < _rows.Count; i++)
            {
                ScoreRow r = _rows[i];
                if (teamMode && r.Team != lastTeam)
                {
                    lastTeam = r.Team;
                    string title = string.IsNullOrEmpty(r.Team) ? "Không đội" : MatchRules.SideName(r.Team);
                    _scoreBody.Add(Cell(title, 0f, "m-team"));
                }

                var entry = new VisualElement();
                entry.AddToClassList("m-entry");
                if (r.IsMe) entry.AddToClassList("me");
                if (!r.Alive) entry.AddToClassList("dead");
                string name = r.Name + (r.IsMe ? " (bạn)" : "");
                entry.Add(Cell(name, 300f, "m-cell"));
                if (teamMode) entry.Add(Cell(r.ClassName, 120f, "m-cell"));
                entry.Add(Cell(MatchRules.KillsText(r.Kills), 120f, "m-cell"));
                entry.Add(Cell(MatchRules.StatusText(r.Alive), 120f, "m-cell"));
                _scoreBody.Add(entry);
            }
        }

        private void BuildSummary()
        {
            if (_summaryBody == null) return;
            _summaryBody.Clear();
            if (_summary == null)
            {
                _summaryWinner.text = "Đang tổng kết…";
                _summaryMvp.text = "";
                return;
            }

            _summaryWinner.text = MatchRules.WinnerText(_summary.winner, SummaryName);
            var mvp = new System.Text.StringBuilder();
            if (_summary.mvp != null)
            {
                foreach (MatchSummaryMessage.MvpEntry e in _summary.mvp)
                {
                    if (mvp.Length > 0) mvp.Append("   ");
                    mvp.Append($"{MatchRules.MvpKindText(e.kind)}: {SummaryName(e.id)} ({e.value:0})");
                }
            }
            _summaryMvp.text = mvp.ToString();

            var header = new VisualElement();
            header.AddToClassList("m-entry");
            header.Add(Cell("Người chơi", 260f, "m-cell"));
            header.Add(Cell("Đội", 90f, "m-cell"));
            header.Add(Cell("Hạ gục", 70f, "m-cell"));
            header.Add(Cell("Chết", 60f, "m-cell"));
            header.Add(Cell("Hỗ trợ", 70f, "m-cell"));
            header.Add(Cell("Cứ điểm", 80f, "m-cell"));
            header.Add(Cell("Tiếp tế", 80f, "m-cell"));
            header.Add(Cell("Điểm", 70f, "m-cell"));
            _summaryBody.Add(header);

            if (_summary.rows == null) return;
            foreach (MatchSummaryMessage.MatchSummaryRow r in _summary.rows)
            {
                var entry = new VisualElement();
                entry.AddToClassList("m-entry");
                entry.Add(Cell(r.name ?? r.id, 260f, "m-cell"));
                entry.Add(Cell(MatchRules.SideName(r.team), 90f, "m-cell"));
                entry.Add(Cell($"{r.kills:0}", 70f, "m-cell"));
                entry.Add(Cell($"{r.deaths:0}", 60f, "m-cell"));
                entry.Add(Cell($"{r.assists:0}", 70f, "m-cell"));
                entry.Add(Cell($"{r.captures:0}", 80f, "m-cell"));
                entry.Add(Cell($"{r.support:0}", 80f, "m-cell"));
                entry.Add(Cell($"{r.score:0}", 70f, "m-cell"));
                _summaryBody.Add(entry);
            }
        }

        private string SummaryName(string id)
        {
            if (string.IsNullOrEmpty(id)) return "";
            if (_summary?.rows != null)
            {
                foreach (MatchSummaryMessage.MatchSummaryRow r in _summary.rows)
                {
                    if (r.id == id) return r.name ?? id;
                }
            }
            return id;
        }

        private static Label Cell(string text, float width, string cls)
        {
            var l = new Label(text);
            l.AddToClassList(cls);
            if (width > 0f) l.style.width = width;
            return l;
        }

        private static void SetShown(VisualElement el, bool shown)
        {
            if (el == null) return;
            el.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
        }
    }
}
