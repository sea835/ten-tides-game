// Màn vào game (tên, tạo phòng, vào bằng mã, vào lại phòng cũ) và sảnh trong phòng (chủ phòng chỉnh chế độ, bản đồ,
// số máy, thời tiết, giờ, vé, xe, bắt đầu; người khác xem). Ẩn khi trận đã sang prep/battle. Mọi gói gửi server đi qua
// MessageValidator.Validate trước khi Send.
using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using Colyseus;
using TenTides.Account;
using TenTides.Core.Gadgets;
using TenTides.Core.Protocol;
using TenTides.Core.Rooms;
using TenTides.Localization;
using TenTides.Net;
using TenTides.Net.Schema;
using UnityEngine;
using UnityEngine.UIElements;

namespace TenTides.Lobby
{
    public sealed class LobbyView : MonoBehaviour
    {
        private const string NameKey = "tentides.name";
        private const float RefreshInterval = 0.1f;
        private const int BotStep = 5;
        private const int TicketStep = 50;

        [SerializeField] private UIDocument uiDocument;
        [SerializeField] private NetClient netClient;

        private VisualElement _root;
        private VisualElement _entry;
        private VisualElement _room;
        private TextField _nameInput;
        private TextField _codeInput;
        private Button _create;
        private Button _join;
        private Button _resume;
        private Label _entryStatus;
        private Label _entryError;
        private Button _roomCode;
        private Label _roomNote;
        private Label _playerTitle;
        private Label _roomError;
        private Label _hostNote;
        private VisualElement _playerList;
        private VisualElement _mapSection;
        private VisualElement _botsSection;
        private VisualElement _ticketsSection;
        private VisualElement _sideSection;
        private VisualElement _modeRow;
        private VisualElement _mapRow;
        private VisualElement _weatherRow;
        private VisualElement _timeRow;
        private VisualElement _sideRow;
        private VisualElement _classRow;
        private Label _botsLabel;
        private Label _botsValue;
        private Button _botsMinus;
        private Button _botsPlus;
        private Label _ticketsValue;
        private Button _ticketsMinus;
        private Button _ticketsPlus;
        private Toggle _vehicles;
        private Button _start;
        private Button _leave;

        private readonly Dictionary<string, Button> _modeChips = new Dictionary<string, Button>();
        private readonly Dictionary<string, Button> _mapChips = new Dictionary<string, Button>();
        private readonly Dictionary<string, Button> _weatherChips = new Dictionary<string, Button>();
        private readonly Dictionary<string, Button> _timeChips = new Dictionary<string, Button>();
        private readonly Dictionary<string, Button> _sideChips = new Dictionary<string, Button>();
        private readonly Dictionary<string, Button> _classChips = new Dictionary<string, Button>();
        private readonly StringBuilder _playerKey = new StringBuilder();

        private AccountLobbyBinder _account;
        private bool _busy;
        private float _nextRefresh;
        private string _renderedPlayers = "";

        /// <summary>Màn đang hiện (để kiểm trong Play mode).</summary>
        public LobbyScreen Screen { get; private set; } = LobbyScreen.Entry;

        private void Awake()
        {
            if (uiDocument == null) uiDocument = GetComponent<UIDocument>();
            if (netClient == null) netClient = FindFirstObjectByType<NetClient>();
            // Tài khoản (HTTP) và phòng (ws) dùng chung một server.
            if (netClient != null) AccountConfig.SetBaseUrl(netClient.ServerUrl);
        }

        private void OnEnable()
        {
            if (netClient != null) netClient.OnRejectedReceived += HandleRejected;
        }

        private void OnDisable()
        {
            if (netClient != null) netClient.OnRejectedReceived -= HandleRejected;
        }

        private void OnDestroy()
        {
            _account?.Dispose();
        }

        private void Start()
        {
            VisualElement doc = uiDocument.rootVisualElement;
            _root = doc.Q<VisualElement>("lobby-root");
            _entry = Q<VisualElement>("entry-panel");
            _room = Q<VisualElement>("room-panel");
            _nameInput = Q<TextField>("name-input");
            _codeInput = Q<TextField>("code-input");
            _create = Q<Button>("create-btn");
            _join = Q<Button>("join-btn");
            _resume = Q<Button>("resume-btn");
            _entryStatus = Q<Label>("entry-status");
            _entryError = Q<Label>("entry-error");
            _roomCode = Q<Button>("room-code");
            _roomNote = Q<Label>("room-note");
            _playerTitle = Q<Label>("player-title");
            _roomError = Q<Label>("room-error");
            _hostNote = Q<Label>("host-note");
            _playerList = Q<VisualElement>("player-list");
            _mapSection = Q<VisualElement>("map-section");
            _botsSection = Q<VisualElement>("bots-section");
            _ticketsSection = Q<VisualElement>("tickets-section");
            _sideSection = Q<VisualElement>("side-section");
            _modeRow = Q<VisualElement>("mode-row");
            _mapRow = Q<VisualElement>("map-row");
            _weatherRow = Q<VisualElement>("weather-row");
            _timeRow = Q<VisualElement>("time-row");
            _sideRow = Q<VisualElement>("side-row");
            _classRow = Q<VisualElement>("class-row");
            _botsLabel = Q<Label>("bots-label");
            _botsValue = Q<Label>("bots-value");
            _botsMinus = Q<Button>("bots-minus");
            _botsPlus = Q<Button>("bots-plus");
            _ticketsValue = Q<Label>("tickets-value");
            _ticketsMinus = Q<Button>("tickets-minus");
            _ticketsPlus = Q<Button>("tickets-plus");
            _vehicles = Q<Toggle>("vehicles-toggle");
            _start = Q<Button>("start-btn");
            _leave = Q<Button>("leave-btn");

            if (_root == null || _entry == null || _room == null)
            {
                Debug.LogError("[Lobby] UI thiếu lobby-root, entry-panel hoặc room-panel");
                enabled = false;
                return;
            }

            LobbyTactical.Decorate(doc);
            _nameInput.value = PlayerPrefs.GetString(NameKey, "");
            // Tài khoản (nút góc phải, màn đăng nhập/đăng ký, tên khoá khi đã đăng nhập, tiếng giao diện): Assets/Scripts/Account.
            _account = AccountLobbyBinder.Attach(doc, _nameInput);
            _create.clicked += () => _ = CreateRoomAsync(_nameInput.value);
            _join.clicked += () => _ = JoinRoomAsync(_codeInput.value);
            _resume.clicked += () => _ = ResumeRoomAsync();
            _leave.clicked += () => _ = LeaveRoomAsync();
            _start.clicked += StartMatch;
            _roomCode.clicked += CopyRoomCode;
            _botsMinus.clicked += () => StepBots(-1);
            _botsPlus.clicked += () => StepBots(1);
            _ticketsMinus.clicked += () => StepTickets(-1);
            _ticketsPlus.clicked += () => StepTickets(1);
            _vehicles.RegisterValueChangedCallback(e => { if (CanEditNow()) SetVehicles(e.newValue); });

            foreach (string mode in LobbyRules.Modes)
            {
                string id = mode;
                _modeChips[id] = AddChip(_modeRow, LobbyRules.ModeTitle(id), () => SetMode(id));
            }

            foreach (string map in LobbyRules.MapIds)
            {
                string id = map;
                _mapChips[id] = AddChip(_mapRow, LobbyRules.MapName(id), () => SetMap(id));
            }

            foreach (string weather in LobbyRules.Weathers)
            {
                string id = weather;
                _weatherChips[id] = AddChip(_weatherRow, LobbyRules.WeatherName(id), () => SetWeather(id));
            }

            foreach (string time in LobbyRules.Times)
            {
                string id = time;
                _timeChips[id] = AddChip(_timeRow, LobbyRules.TimeName(id), () => SetTime(id));
            }

            foreach (string side in new[] { "blue", "red" })
            {
                string id = side;
                _sideChips[id] = AddChip(_sideRow, Loc.Tr("Vào ") + LobbyRules.SideName(id), () => PickSide(id));
            }

            foreach (string cls in ClassCatalog.SoldierClassIds)
            {
                string id = cls;
                _classChips[id] = AddChip(_classRow, LobbyRules.ClassName(id), () => PickClass(id));
            }

            Refresh();
        }

        private void Update()
        {
            if (_root == null || Time.unscaledTime < _nextRefresh) return;
            _nextRefresh = Time.unscaledTime + RefreshInterval;
            Refresh();
        }

        // ------------------------------------------------------------------ hành động (cũng là điểm test gọi vào)

        /// <summary>Tạo phòng mới, máy này làm chủ phòng.</summary>
        public Task CreateRoomAsync(string rawName)
        {
            if (!LobbyRules.TryNormalizeName(rawName, out string name))
            {
                ShowEntryError(Loc.Tr("Tên phải từ 1 đến 20 ký tự."));
                return Task.CompletedTask;
            }

            PlayerPrefs.SetString(NameKey, name);
            PlayerPrefs.Save();
            netClient.SetPlayerName(name);
            return RunEntryAsync(Loc.Tr("Đang tạo phòng..."), () => netClient.Create());
        }

        /// <summary>Vào phòng theo mã 4 ký tự.</summary>
        public Task JoinRoomAsync(string rawCode)
        {
            if (!RoomCode.TryNormalize(rawCode, out string code))
            {
                ShowEntryError(Loc.Tr("Mã phòng gồm 4 ký tự (chữ và số, không có O, 0, I, 1, L)."));
                return Task.CompletedTask;
            }

            if (!LobbyRules.TryNormalizeName(_nameInput.value, out string name))
            {
                ShowEntryError(Loc.Tr("Nhập tên trước khi vào phòng."));
                return Task.CompletedTask;
            }

            netClient.SetPlayerName(name);
            return RunEntryAsync(Loc.Tr("Đang vào phòng ") + code + "...", () => netClient.JoinById(code));
        }

        /// <summary>Vào lại phòng cũ bằng phiên đã lưu; không có thì tự báo lỗi, không tạo phòng mới.</summary>
        public Task ResumeRoomAsync()
        {
            return RunEntryAsync(Loc.Tr("Đang vào lại phòng cũ..."), async () =>
            {
                if (!await netClient.ResumeSavedSession())
                {
                    throw new InvalidOperationException(Loc.Tr("Phòng cũ đã đóng hoặc không còn chỗ."));
                }
            });
        }

        public async Task LeaveRoomAsync()
        {
            _roomError.text = "";
            await netClient.Leave();
        }

        public void SetMode(string mode) => SendSettings(LobbyRules.ModeMessage(mode));

        public void SetMap(string map) => SendSettings(LobbyRules.MapMessage(map));

        public void SetWeather(string weather) => SendSettings(LobbyRules.WeatherMessage(weather));

        public void SetTime(string time) => SendSettings(LobbyRules.TimeMessage(time));

        public void SetVehicles(bool on) => SendSettings(LobbyRules.VehiclesMessage(on));

        public void SetBots(int bots)
        {
            IslandState s = CurrentState();
            if (s != null) SendSettings(LobbyRules.BotsMessage(s.battleMode, bots));
        }

        public void SetTickets(int tickets) => SendSettings(LobbyRules.TicketsMessage(tickets));

        public void PickSide(string side)
        {
            Room<IslandState> room = netClient.Room;
            if (room == null || room.State?.phase != LobbyRules.PhaseLobby) return;
            var msg = LobbyRules.SideMessage(side);
            string err = MessageValidator.Validate(msg);
            if (err != null)
            {
                Debug.LogError($"[Lobby] pickSide invalid, not sent: {err}");
                return;
            }

            _ = room.Send(MessageNames.PickSide, msg.ToWire());
        }

        public void PickClass(string cls)
        {
            Room<IslandState> room = netClient.Room;
            if (room == null || room.State?.phase != LobbyRules.PhaseLobby) return;
            var msg = LobbyRules.ClassMessage(cls);
            string err = MessageValidator.Validate(msg);
            if (err != null)
            {
                Debug.LogError($"[Lobby] pickClass invalid, not sent: {err}");
                return;
            }

            _ = room.Send(MessageNames.PickClass, msg.ToWire());
        }

        public void StartMatch()
        {
            IslandState s = CurrentState();
            if (s == null || !LobbyRules.CanStart(IsHostNow(s), s.phase)) return;
            _ = netClient.Room.Send(MessageNames.Start);
        }

        private void StepBots(int dir)
        {
            IslandState s = CurrentState();
            if (s == null || !CanEditNow()) return;
            int next = LobbyRules.ClampBots(s.battleMode, s.bots + dir * BotStep);
            if (next != s.bots) SetBots(next);
        }

        private void StepTickets(int dir)
        {
            IslandState s = CurrentState();
            if (s == null || !CanEditNow()) return;
            int next = LobbyRules.ClampTickets(s.settings.warTickets + dir * TicketStep);
            if (next != s.settings.warTickets) SetTickets(next);
        }

        private void CopyRoomCode()
        {
            Room<IslandState> room = netClient.Room;
            if (room == null) return;
            GUIUtility.systemCopyBuffer = room.RoomId;
            _roomNote.text = Loc.Tr("Đã chép mã phòng ") + room.RoomId + Loc.Tr(". Gửi cho bạn bè để họ vào.");
        }

        // ------------------------------------------------------------------ gửi (đều qua MessageValidator)

        private void SendSettings(BattleSettingsMessage msg)
        {
            if (!CanEditNow()) return;
            string err = MessageValidator.Validate(msg);
            if (err != null)
            {
                Debug.LogError($"[Lobby] battleSettings invalid, not sent: {err}");
                return;
            }

            _ = netClient.Room.Send(MessageNames.BattleSettings, msg.ToWire());
        }

        // ------------------------------------------------------------------ vào phòng

        private async Task RunEntryAsync(string status, Func<Task> action)
        {
            _busy = true;
            _entryError.text = "";
            _entryStatus.text = status;
            Refresh();
            try
            {
                await action();
                _entryStatus.text = "";
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Lobby] vào phòng lỗi: {NetLog.Scrub(e.Message)}");
                _entryStatus.text = "";
                _entryError.text = LobbyRules.ErrorText(JoinErrorText.CodeOf(e), e.Message);
            }
            finally
            {
                _busy = false;
                Refresh();
            }
        }

        private void ShowEntryError(string text)
        {
            _entryStatus.text = "";
            _entryError.text = text;
        }

        private void HandleRejected(RejectedMessage m)
        {
            if (m != null && _roomError != null) _roomError.text = Loc.Tr("Server từ chối: ") + m.reason;
        }

        // ------------------------------------------------------------------ hiển thị

        private void Refresh()
        {
            Room<IslandState> room = netClient != null ? netClient.Room : null;
            IslandState s = room?.State;
            LobbyScreen screen = LobbyRules.ScreenFor(room != null, _busy, netClient != null && netClient.IsResuming, s != null, s != null ? s.phase : "");
            Screen = screen;

            SetShown(_entry, screen == LobbyScreen.Entry);
            SetShown(_room, screen == LobbyScreen.Room);
            _root.pickingMode = screen == LobbyScreen.None ? PickingMode.Ignore : PickingMode.Position;

            bool hasSession = netClient != null && netClient.HasSavedSession;
            _create.SetEnabled(!_busy);
            _join.SetEnabled(!_busy);
            SetShown(_resume, hasSession);
            _resume.SetEnabled(!_busy && hasSession);

            if (screen == LobbyScreen.Room && s != null) RefreshRoom(room, s);
        }

        private void RefreshRoom(Room<IslandState> room, IslandState s)
        {
            // Gói trạng thái đầu có thể chưa kịp có settings (gặp khi bản build vào phòng rất nhanh): bỏ lượt này, lượt sau vẽ.
            if (s == null || s.settings == null) return;
            bool host = IsHostNow(s);
            bool edit = LobbyRules.CanStart(host, s.phase);
            string mode = s.battleMode;
            bool war = mode == LobbyRules.ModeWar;
            bool naval = mode == LobbyRules.ModeNaval;
            PlayerState me = MyPlayer(s);

            _roomCode.text = Loc.Tr("Mã phòng  ") + room.RoomId;
            _hostNote.text = host
                ? Loc.Tr("Bạn là chủ phòng: chọn chế độ và cấu hình, rồi bấm Bắt đầu trận.")
                : Loc.Tr("Chờ chủ phòng chọn chế độ và bắt đầu trận. Bạn có thể chọn phe và lớp lính.");

            SetChips(_modeChips, id => id == mode, edit);
            SetShown(_mapSection, war);
            SetChips(_mapChips, id => id == s.settings.warMap, edit);
            SetChips(_weatherChips, id => id == s.settings.weatherPick, edit);
            SetChips(_timeChips, id => id == s.settings.timePick, edit);

            _botsLabel.text = war ? Loc.Tr("Số máy mỗi phe") : Loc.Tr("Số máy");
            _botsValue.text = s.bots.ToString();
            _botsMinus.SetEnabled(edit && s.bots > LobbyRules.BotMin(mode));
            _botsPlus.SetEnabled(edit && s.bots < LobbyRules.BotMax(mode));

            SetShown(_ticketsSection, war);
            _ticketsValue.text = s.settings.warTickets.ToString();
            _ticketsMinus.SetEnabled(edit && s.settings.warTickets > LobbyRules.WarTicketsMin);
            _ticketsPlus.SetEnabled(edit && s.settings.warTickets < LobbyRules.WarTicketsMax);

            _vehicles.SetValueWithoutNotify(s.settings.vehiclesEnabled);
            _vehicles.SetEnabled(edit);

            bool sides = war || naval;
            SetShown(_sideSection, sides);
            string myTeam = me != null ? me.team : "";
            foreach (KeyValuePair<string, Button> kv in _sideChips)
            {
                kv.Value.SetEnabled(myTeam != kv.Key);
                kv.Value.EnableInClassList("on", myTeam == kv.Key);
            }

            string myClass = me != null && me.gear != null ? me.gear.cls : "";
            foreach (KeyValuePair<string, Button> kv in _classChips)
            {
                kv.Value.SetEnabled(true);
                kv.Value.EnableInClassList("on", myClass == kv.Key);
            }

            _start.SetEnabled(LobbyRules.CanStart(host, s.phase));
            RenderPlayers(s);
        }

        private void RenderPlayers(IslandState s)
        {
            _playerKey.Clear();
            _playerKey.Append(s.hostId).Append('|').Append(netClient.MyPlayerId);
            if (s.players != null)
            {
                foreach (KeyValuePair<string, PlayerState> kv in s.players)
                {
                    PlayerState p = kv.Value;
                    if (p == null) continue;
                    _playerKey.Append('|').Append(kv.Key).Append(p.name).Append(p.team).Append(p.bot).Append(p.connected)
                        .Append(p.gear != null ? p.gear.cls : "").Append(Loc.Language);
                }
            }

            string key = _playerKey.ToString();
            if (key == _renderedPlayers) return;
            _renderedPlayers = key;

            _playerList.Clear();
            if (s.players == null) return;
            int humans = 0;
            foreach (KeyValuePair<string, PlayerState> kv in s.players)
            {
                PlayerState p = kv.Value;
                if (p == null) continue;
                if (!p.bot) humans++;
                var parts = new List<string> { string.IsNullOrEmpty(p.name) ? Loc.Tr("Chiến sĩ") : p.name };
                if (kv.Key == s.hostId) parts.Add(Loc.Tr("chủ phòng"));
                if (kv.Key == netClient.MyPlayerId) parts.Add(Loc.Tr("bạn"));
                if (p.bot) parts.Add(Loc.Tr("máy"));
                if (!p.connected) parts.Add(Loc.Tr("mất kết nối"));
                if (!string.IsNullOrEmpty(p.team)) parts.Add(LobbyRules.SideName(p.team));
                var label = new Label(string.Join(" · ", parts));
                label.AddToClassList("lb-player");
                if (p.team == "blue") label.AddToClassList("blue-text");
                if (p.team == "red") label.AddToClassList("red-text");
                _playerList.Add(label);
            }

            _playerTitle.text = s.players.Count > humans
                ? Loc.Tr("Người chơi ({0} người, {1} máy)", humans, s.players.Count - humans)
                : Loc.Tr("Người chơi ({0} người)", humans);
        }

        private IslandState CurrentState() => netClient != null && netClient.Room != null ? netClient.Room.State : null;

        private bool IsHostNow(IslandState s) => s != null && netClient != null && LobbyRules.IsHost(s.hostId, netClient.MyPlayerId);

        private bool CanEditNow()
        {
            IslandState s = CurrentState();
            return s != null && LobbyRules.CanStart(IsHostNow(s), s.phase);
        }

        private PlayerState MyPlayer(IslandState s)
        {
            if (s.players == null || netClient == null || string.IsNullOrEmpty(netClient.MyPlayerId)) return null;
            return s.players.TryGetValue(netClient.MyPlayerId, out PlayerState p) ? p : null;
        }

        private static void SetChips(Dictionary<string, Button> chips, Func<string, bool> isOn, bool enabled)
        {
            foreach (KeyValuePair<string, Button> kv in chips)
            {
                kv.Value.SetEnabled(enabled);
                kv.Value.EnableInClassList("on", isOn(kv.Key));
            }
        }

        private static Button AddChip(VisualElement parent, string text, Action onClick)
        {
            var b = new Button(onClick) { text = text };
            b.AddToClassList("lb-chip");
            parent.Add(b);
            return b;
        }

        private static void SetShown(VisualElement e, bool shown)
        {
            if (e != null) e.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private T Q<T>(string name) where T : VisualElement
        {
            return uiDocument.rootVisualElement.Q<T>(name);
        }
    }
}
