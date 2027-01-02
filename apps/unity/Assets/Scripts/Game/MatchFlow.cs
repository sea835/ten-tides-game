// Vòng đời trận như web: sảnh (chủ phòng bắt đầu trận, chọn chế độ, lớp), chơi, gục → Deploy (chọn lớp, chỗ hồi sinh,
// gửi "respawn") hoặc màn gục (solo), kết thúc → tổng kết "matchSummary". Esc tạm dừng, Tab bảng điểm, khóa chuột theo màn.
// Mọi payload gửi lên đi qua MessageValidator.Validate trước khi Send.
using System;
using System.Collections.Generic;
using Colyseus;
using TenTides.Account.Meta;
using TenTides.CommsView;
using TenTides.Core.Gadgets;
using TenTides.Core.Protocol;
using TenTides.Input;
using TenTides.Net;
using TenTides.Net.Schema;
using TenTides.Player;
using TenTides.Settings;
using TenTides.UI;
using TenTides.Weapons;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;
using Cursor = UnityEngine.Cursor;
using TenTides.Localization;

namespace TenTides.Game
{
    [DefaultExecutionOrder(-90)]
    public sealed class MatchFlow : MonoBehaviour
    {
        private const float RefreshInterval = 0.1f;
        private const float ScoreRefreshInterval = 0.25f;
        private static readonly ProfilerMarker StartMarker = new ProfilerMarker("TT.Flow.Start");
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
        private string _spawnChoice = "";
        private SpawnOptionsMessage _spawnOptions;
        private float _nextRefresh;
        private float _nextScoreRefresh;
        private readonly List<ScoreRow> _rows = new List<ScoreRow>(40);
        private readonly List<ScoreboardRowData> _boardRows = new List<ScoreboardRowData>(40);
        private readonly Dictionary<string, ScoreboardRow> _commsById = new Dictionary<string, ScoreboardRow>(StringComparer.Ordinal);
        private CommsController _comms;
        private bool _boardGate;
        // XP trận này của mình (message xp mang tổng của trận) cho màn cuối trận. TS: apps/client/src/progress/matchXp.ts dòng 1–19.
        private int _matchXp;
        private int _matchXpRank;
        private readonly System.Text.StringBuilder _spawnKey = new System.Text.StringBuilder(128);

        private VisualElement _scorePanel;
        private VisualElement _scoreBody;
        private Label _scoreMeta;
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
        private MatchSummaryView _summaryView;
        private KillerCardView _killerCard;
        private Label _killerKicker;
        private Label _killerSub;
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
            if (_scorePanel != null) SetBoardGate(true);
            if (netClient == null) return;
            netClient.OnMatchSummaryReceived += HandleSummary;
            netClient.OnFlagReceived += HandleFlag;
            netClient.OnSpawnOptionsReceived += HandleSpawnOptions;
            netClient.OnXpReceived += HandleMatchXp;
        }

        private void OnDisable()
        {
            SetBoardGate(false);
            if (netClient == null) return;
            netClient.OnMatchSummaryReceived -= HandleSummary;
            netClient.OnFlagReceived -= HandleFlag;
            netClient.OnSpawnOptionsReceived -= HandleSpawnOptions;
            netClient.OnXpReceived -= HandleMatchXp;
        }

        private void Start()
        {
            using var mark = StartMarker.Auto();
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
            // Bảng điểm Tab của MatchFlow là bảng duy nhất: bảng Comms thôi hiện (chỉ còn cấp số liệu).
            SetBoardGate(true);
        }

        /// <summary>Đăng ký/gỡ bảng điểm này làm bảng chính ở <see cref="ScoreboardGate"/> (idempotent).</summary>
        private void SetBoardGate(bool on)
        {
            if (on == _boardGate) return;
            _boardGate = on;
            if (on) ScoreboardGate.RegisterPrimary();
            else ScoreboardGate.UnregisterPrimary();
        }

        private void OnDestroy()
        {
            SetBoardGate(false);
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

            // Sang trận mới (sảnh, chuẩn bị): xoá XP trận cũ (TS: BattleProgress.tsx dòng 74–77).
            if (phase == MatchRules.PhaseLobby || phase == MatchRules.PhasePrep)
            {
                _matchXp = 0;
                _matchXpRank = 0;
            }

            HandleMusicKey(); // A10: Alt+N bật/tắt nhạc nền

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
            else if (gameplay && !TenTides.CommsView.WarCommandController.AnyOpen && !HudModal.BlocksGameplayInput && Cursor.lockState != CursorLockMode.Locked && Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
            {
                // Bấm vào cảnh để khóa chuột lại (sau Esc hay khi đổi cửa sổ). Cửa hàng mở thì chuột là để bấm mua, không khoá.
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

        /// <summary>Alt+N bật/tắt nhạc nền (web: Soundscape.tsx dòng 548). Ghi GameSettings.musicEnabled nên AudioEngine và màn Cài đặt tự theo. Không bắt phím khi đang gõ chữ hay gán phím.</summary>
        private void HandleMusicKey()
        {
            Keyboard kb = Keyboard.current;
            if (kb == null || !kb.nKey.wasPressedThisFrame || !kb.altKey.isPressed) return; // N trơn là đèn súng
            if (SettingsMenuBridge.IsOpen || SettingsMenuBridge.IsRebinding) return;
            if (_comms == null) _comms = FindFirstObjectByType<CommsController>();
            if (_comms != null && _comms.IsChatOpen) return;
            if (_root?.panel?.focusController?.focusedElement is TextField) return;
            bool on = !GameSettings.Current.musicEnabled;
            GameSettings.Update((ref GameSettingsData d) => d.musicEnabled = on);
            hudView?.Model.ShowToast(on ? Loc.Tr("Nhạc: bật") : Loc.Tr("Nhạc: tắt"));
        }

        // ------------------------------------------------------------------ màn và chuột/phím

        private void OnScreenChanged(MatchScreen next, PlayerState me)
        {
            using var mark = new ProfilerMarker("TT.Flow." + next).Auto();
            TenTides.Core.HitchLog.Mark(next == MatchScreen.Playing ? "screen.playing" : next == MatchScreen.Deploy ? "screen.deploy" : "screen.other");
            Debug.Log($"[Game] t={Time.realtimeSinceStartup:F3}s frame={Time.frameCount} screen={next}");
            if (next == MatchScreen.Deploy && _screen != MatchScreen.Deploy)
            {
                _role = MatchRules.RoleForClass(me != null && me.gear != null ? me.gear.cls : "");
                _spawnAt = "hq";
                _spawnSig = _spawnChoice = "";
                _spawnOptions = null;
                _spawns?.Clear();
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

            int step = kb.rightArrowKey.wasPressedThisFrame || kb.eKey.wasPressedThisFrame ? 1
                : kb.leftArrowKey.wasPressedThisFrame || kb.qKey.wasPressedThisFrame ? -1 : 0;
            if (step != 0) _spawnChoice = _spawnAt = MatchRules.CycleSpawn(_spawnOptions, _spawnAt, step);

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

        private void HandleSpawnOptions(SpawnOptionsMessage m) => _spawnOptions = m;

        /// <summary>Server cộng XP: ghi tổng XP trận (m.match) và quân hàm cho màn cuối trận.</summary>
        private void HandleMatchXp(XpMessage m)
        {
            if (m == null) return;
            _matchXp = Mathf.Max(0, (int)m.match);
            _matchXpRank = (int)m.rank;
        }

        private void HandleFlag(FlagPayload f)
        {
            if (f == null || hudView == null) return;
            bool mine = netClient != null && netClient.TryGetMyServerPlayer(out PlayerState me) && me != null && me.team == f.side;
            string text = mine ? Loc.Tr("Phe mình chiếm {0}", f.name) : Loc.Tr("{0} chiếm {1}", MatchRules.SideName(f.side), f.name);
            hudView.Model.ShowToast(text);
        }

        // ------------------------------------------------------------------ dựng UI

        private void BindElements()
        {
            _scorePanel = Q<VisualElement>("match-score");
            _scoreBody = Q<VisualElement>("score-body");
            _scoreMeta = _root.Q<Label>("score-meta");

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
            // Bảng điểm cuối trận kiểu bản web: ba thẻ MVP + bảng có phù hiệu quân hàm (Account/Meta/MatchSummaryView.cs); cuộn được khi xem cả 100 người.
            MetaUi.ApplyStyle(_root);
            var summaryScroll = new ScrollView { name = "summary-scroll" };
            summaryScroll.style.maxHeight = 520;
            _summaryBody.parent.Insert(_summaryBody.parent.IndexOf(_summaryBody), summaryScroll);
            summaryScroll.Add(_summaryBody);
            _summaryView = new MatchSummaryView(_summaryBody);
            // Khung vát + font số + màu phe cho phần tử mới mỗi lần bảng tổng kết dựng lại (AccountView không tham chiếu TenTides.UI).
            _summaryView.Rebuilt += () => TacticalFrame.StyleTree(_summaryBody);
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

            // Băng rôn "Bạn bị hạ bởi": HUD lo hiện/ẩn, ở đây chèn thẻ tên của kẻ hạ (KillerCardView).
            VisualElement killerBanner = _hudRoot.Q<VisualElement>("killer-banner");
            if (killerBanner != null)
            {
                MetaUi.ApplyStyle(_hudRoot);
                _killerKicker = killerBanner.Q<Label>(className: "b-killer-kicker");
                _killerSub = killerBanner.Q<Label>("killer-sub");
                _killerCard = new KillerCardView(killerBanner, _killerKicker, killerBanner.Q<Label>("killer-name"), _killerSub);
            }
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
                    _statusText.text = Loc.Tr("Đang vào phòng…");
                    break;
                case MatchScreen.Disconnected:
                    _statusText.text = Loc.Tr("Đã rời phòng");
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

            RefreshKillerCard(s, me, hasMe);
        }

        /// <summary>
        /// Thẻ tên của kẻ vừa hạ mình trong băng rôn "Bạn bị hạ bởi" (huy hiệu, quân hàm, thẻ lấy từ PlayerState.badge). Kẻ hạ không có
        /// người chơi (vùng độc, đã rời phòng) thì giữ băng rôn chữ cũ. HUD (HudView) vẫn quyết lúc nào hiện băng rôn.
        /// TS: apps/client/src/progress/BattleProgress.tsx dòng 26–59
        /// </summary>
        private void RefreshKillerCard(IslandState s, PlayerState me, bool hasMe)
        {
            if (_killerCard == null) return;
            bool active = hasMe && !me.alive && hudView != null && hudView.Model.KillerBanner.Active;
            KillState kill = active ? LastKillOnMe(s) : null;
            PlayerState killer = null;
            if (kill == null || s.players == null || !s.players.TryGetValue(kill.killer, out killer) || killer == null)
            {
                _killerCard.Hide();
                return;
            }

            int rank = killer.badge != null ? killer.badge.rank : 0;
            string weaponLine = _killerSub != null ? _killerSub.text : "";
            _killerCard.Show(
                _killerKicker != null ? _killerKicker.text : "",
                MatchSummaryView.CleanName(killer.name),
                rank,
                killer.badge != null ? killer.badge.card : "",
                killer.badge != null ? killer.badge.emblem : "",
                KillerCardView.SubLine(weaponLine, rank));
        }

        /// <summary>Lần hạ gần nhất có mình là nạn nhân và kẻ hạ là người khác (n lớn nhất trong feed).</summary>
        private KillState LastKillOnMe(IslandState s)
        {
            string me = netClient != null ? netClient.MyPlayerId : "";
            if (s?.feed == null || string.IsNullOrEmpty(me)) return null;
            KillState best = null;
            foreach (KillState k in s.feed)
            {
                if (k == null || k.victim != me || string.IsNullOrEmpty(k.killer) || k.killer == me) continue;
                if (best == null || k.n > best.n) best = k;
            }

            return best;
        }

        private void RefreshLobby(IslandState s)
        {
            if (s == null) return;
            bool host = IsHost(s);
            string hostName = HudBinder.NameOf(s, s.hostId);
            _lobbyInfo.text = Loc.Tr("Chế độ: {0} · Chủ phòng: {1}", MatchRules.ModeName(s.battleMode), hostName);
            _lobbyWait.text = host ? "" : Loc.Tr("Chờ chủ phòng bắt đầu trận");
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
            _deployTitle.text = ready ? Loc.Tr("Chọn chỗ hồi sinh") : Loc.Tr("Hồi sinh sau {0}s", wait);
            for (int i = 0; i < _roleButtons.Length; i++)
            {
                string role = MatchRules.RoleIds[i];
                _roleButtons[i].text = $"{i + 1}. {MatchRules.RoleName(role)}";
                _roleButtons[i].EnableInClassList("on", _role == role);
            }

            _deployRoleInfo.text = MatchRules.RoleInfo(_role);
            RebuildSpawns(s);
            _deployGo.SetEnabled(ready);
            _deployGo.text = ready ? Loc.Tr("Xuất kích (Enter)") : Loc.Tr("Chờ {0}s…", wait);
            _deployHint.text = Loc.Tr("Chuột hoặc ← → để đổi chỗ. Không chọn thì ra chỗ gần mặt trận nhất.");
        }

        /// <summary>Điểm hồi sinh do server liệt kê; chỗ đang đóng thì xám kèm lý do.</summary>
        private void RebuildSpawns(IslandState s)
        {
            _spawnAt = MatchRules.EffectiveSpawn(_spawnOptions, _spawnChoice);

            _spawnKey.Clear();
            if (_spawnOptions?.options != null)
            {
                foreach (SpawnOptionsMessage.OptionsItem o in _spawnOptions.options)
                    _spawnKey.Append(o.at).Append(':').Append(o.why).Append(':').Append(o.name).Append(',');
            }

            string sig = _spawnKey.ToString();
            if (sig != _spawnSig || _spawns.childCount == 0)
            {
                _spawnSig = sig;
                _spawns.Clear();
                if (_spawnOptions?.options == null) AddSpawn("hq", Loc.Tr("Căn cứ"), "");
                else
                {
                    foreach (SpawnOptionsMessage.OptionsItem o in _spawnOptions.options) AddSpawn(o.at, SpawnLabel(s, o), o.why);
                }
            }

            foreach (VisualElement b in _spawns.Children()) b.EnableInClassList("on", (string)b.userData == _spawnAt);
        }

        private static string SpawnLabel(IslandState s, SpawnOptionsMessage.OptionsItem o)
        {
            if (o.at == "hq") return Loc.Tr("Căn cứ");
            if (o.at == "mate") return string.IsNullOrEmpty(o.name) ? Loc.Tr("Cạnh đồng đội") : Loc.Tr("Cạnh {0}", o.name);
            return s.flags != null && s.flags.TryGetValue(o.at, out TenTides.Net.Schema.FlagState f) ? $"{o.at} {f.name}" : o.at;
        }

        private void AddSpawn(string id, string label, string why)
        {
            string reason = MatchRules.SpawnWhyText(why);
            var b = new Button { text = reason.Length > 0 ? $"{label}\n{reason}" : label, userData = id };
            b.AddToClassList("m-btn");
            b.SetEnabled(reason.Length == 0);
            b.clicked += () => { _spawnChoice = _spawnAt = id; };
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
                ? Loc.Tr("{0} đã hạ bạn · {1}. Chờ hết trận hoặc rời phòng.", HudBinder.NameOf(s, killer.killer), HudBinder.WeaponLabel(killer.weapon, weapon != null ? weapon.Tables : null))
                : Loc.Tr("Chờ hết trận hoặc rời phòng.");
        }

        private void RebuildScore(IslandState s)
        {
            MatchRules.BuildScoreRows(s, netClient.MyPlayerId, _rows);
            bool teamMode = s.battleMode != MatchRules.ModeSolo;
            IndexCommsRows();
            _boardRows.Clear();
            for (int i = 0; i < _rows.Count; i++)
            {
                ScoreRow r = _rows[i];
                // Phù hiệu quân hàm cạnh tên (bản web: RankBadge trong bảng điểm); 0 là khách hay máy: không vẽ.
                int rank = s.players != null && s.players.TryGetValue(r.Id, out PlayerState rp) && rp?.badge != null ? rp.badge.rank : 0;
                var row = new ScoreboardRowData
                {
                    Id = r.Id,
                    Name = r.Name + (r.IsMe ? Loc.Tr(" (bạn)") : ""),
                    Team = r.Team,
                    ClassName = r.ClassName,
                    Kills = r.Kills,
                    Alive = r.Alive,
                    IsMe = r.IsMe,
                    Rank = rank,
                    StatusText = MatchRules.StatusText(r.Alive),
                };
                // Gộp số liệu của bảng Comms (Gục, Điểm, Ping, giọng nói) vào cùng dòng: một bảng, đủ cột.
                if (_commsById.TryGetValue(r.Id, out ScoreboardRow cr))
                {
                    row.HasStats = true;
                    row.Deaths = cr.Deaths;
                    row.Score = cr.Score;
                    row.PingMs = cr.PingMs;
                    row.Bot = cr.Bot;
                    row.VoiceIcon = ScoreVoiceMarks.IconOf(cr.Voice);
                }

                _boardRows.Add(row);
            }

            ScoreboardView.Build(_scoreBody, _boardRows, teamMode, MatchRules.SideName);
            if (_scoreMeta != null)
            {
                string clock = hudView != null && hudView.Model.HasTimeLimit && HudModel.ModeHasTimeLimit(s.battleMode) ? HudModel.FormatTimeMmSs(hudView.Model.TimeLeftSeconds) : "";
                _scoreMeta.text = (string.IsNullOrEmpty(clock) ? MatchRules.ModeName(s.battleMode) : MatchRules.ModeName(s.battleMode) + "  ·  " + clock).ToUpperInvariant();
            }
        }

        /// <summary>Lập chỉ mục dòng của bảng Comms theo Id (chỉ có khi Comms đang dựng bảng, tức đang giữ Tab).</summary>
        private void IndexCommsRows()
        {
            _commsById.Clear();
            if (_comms == null) _comms = FindFirstObjectByType<CommsController>();
            if (_comms == null) return;
            ScoreboardSnapshot sb = _comms.Snapshot.Scoreboard;
            for (int i = 0; i < sb.BlueRows.Count; i++) _commsById[sb.BlueRows[i].Id] = sb.BlueRows[i];
            for (int i = 0; i < sb.RedRows.Count; i++) _commsById[sb.RedRows[i].Id] = sb.RedRows[i];
        }

        private void BuildSummary()
        {
            if (_summaryBody == null) return;
            _summaryBody.Clear();
            if (_summary == null)
            {
                _summaryWinner.text = Loc.Tr("Đang tổng kết…");
                _summaryMvp.text = "";
                return;
            }

            _summaryWinner.text = MatchRules.WinnerText(_summary.winner, SummaryName);
            // Người đạt MVP nay nằm trên bục (thẻ tên), không còn dòng chữ.
            _summaryMvp.text = "";
            SetShown(_summaryMvp, false);
            _summaryView.SetMatchXp(_matchXp, _matchXpRank);
            _summaryView.Set(_summary, netClient != null ? netClient.MyPlayerId : "");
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

        private static void SetShown(VisualElement el, bool shown)
        {
            if (el == null) return;
            el.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
        }
    }
}
