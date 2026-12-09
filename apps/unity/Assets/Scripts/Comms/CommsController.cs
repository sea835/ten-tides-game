using System;
using System.Collections.Generic;
using Colyseus;
using TenTides.Core.Comms;
using TenTides.Core.Protocol;
using TenTides.Input;
using TenTides.Map;
using TenTides.Net;
using TenTides.Net.Schema;
using TenTides.Player;
using UnityEngine;
using UnityEngine.InputSystem;
using Cursor = UnityEngine.Cursor;
using TenTides.Localization;

namespace TenTides.CommsView
{
    public struct CommsControlInput
    {
        public bool PingDown;
        public bool PingHeld;
        public bool PingUp;
        public bool RadioDown;
        public bool RadioHeld;
        public bool RadioUp;
        public bool ChatTogglePressed;
        public bool ChatCancelPressed;
        public bool SubmitChatPressed;
        public bool ScoreboardHeld;
        /// <summary>Delta chuột theo quy ước InputSystem (+x phải, +y lên).</summary>
        public Vector2 LookDelta;
        public string ChatDraft;
        public bool TypingElsewhere;
    }

    /// <summary>
    /// Điều khiển liên lạc trong trận (ping chuột giữa + vòng chọn, vòng radio phím ~,
    /// chat đội Enter, bảng điểm Tab) bằng Comms.inputactions. Mọi gói gửi lên server
    /// đều kiểm tra qua MessageValidator.Validate trước khi Room.Send.
    /// </summary>
    [DefaultExecutionOrder(55)]
    public sealed class CommsController : MonoBehaviour
    {
        private const int MaxChatEntries = 8;
        private const double ChatDisplayMs = 12000.0;

        [Header("References")]
        [SerializeField] private NetClient netClient;
        [SerializeField] private PlayerMotor playerMotor;
        [SerializeField] private LookController lookController;
        [SerializeField] private RoomMapLoader roomMapLoader;
        [SerializeField] private CommsWorld commsWorld;
        [SerializeField] private CommsHudController hudController;
        [SerializeField] private KillcamController killcamController;
        [SerializeField] private SpectatorController spectatorController;
        [SerializeField] private Camera mainCamera;

        private CommsInput _input;
        private bool _ownsInput;
        private Room<IslandState> _boundRoom;
        private Action _offPing;
        private Action _offRadio;
        private Action _offChat;

        private readonly CommsHudSnapshot _snapshot = new CommsHudSnapshot();
        private readonly RadioFeed _radioFeed = new RadioFeed();
        private readonly CommsScoreboard _scoreboard = new CommsScoreboard();
        private readonly List<(int Key, double AtMs, string Name, string Text, string Channel, bool Mine)> _chatEntries =
            new List<(int, double, string, string, string, bool)>(MaxChatEntries);
        private readonly Dictionary<string, int> _pingById = new Dictionary<string, int>(StringComparer.Ordinal);
        private int _chatSeq;
        private MatchSummaryMessage _matchSummary;

        // Trạng thái vòng ping (chuột giữa)
        private bool _holdingPing;
        private double _holdPingStartMs;
        private PingMessage _holdPingMsg;
        private bool _pingWheelOpen;
        private int _pingWheelPick = -1;
        private double _pingDx;
        private double _pingDy;
        private bool _hasPendingPing;
        private PingMessage _pendingPingMsg;
        private double _pendingPingFlushAtMs;

        // Trạng thái vòng bộ đàm (~)
        private bool _radioWheelOpen;
        private int _radioWheelPick = -1;
        private double _radioDx;
        private double _radioDy;

        // Trạng thái chat
        private bool _chatOpen;
        private double _lastChatSentMs = double.NegativeInfinity;
        private bool _prevScoreboardOpen;
        private double _nextScoreRefreshMs;

        // Ghi đè cho kiểm thử EditMode
        private bool _hasScriptedInput;
        private CommsControlInput _scriptedInput;
        private IslandState _manualState;
        private string _manualMyId;
        private double? _manualPingRangeT;
        private Func<double, double, double> _manualHeightAt;

        public CommsHudSnapshot Snapshot => _snapshot;
        public CommsScoreboard Scoreboard => _scoreboard;
        public bool IsChatOpen => _chatOpen;
        public bool IsRadioWheelOpen => _radioWheelOpen;
        public bool IsPingWheelOpen => _pingWheelOpen;
        public int RadioWheelPick => _radioWheelPick;
        public int PingWheelPick => _pingWheelPick;

        /// <summary>Gọi mỗi khi một message outbound đã vượt qua MessageValidator.Validate (hữu ích cho test EditMode).</summary>
        public event Action<string, object> OnOutboundMessageValidated;

        private void Awake()
        {
            if (netClient == null) netClient = FindFirstObjectByType<NetClient>();
            if (playerMotor == null) playerMotor = FindFirstObjectByType<PlayerMotor>();
            if (lookController == null) lookController = playerMotor != null ? playerMotor.LookController : FindFirstObjectByType<LookController>();
            if (roomMapLoader == null) roomMapLoader = FindFirstObjectByType<RoomMapLoader>();
            if (commsWorld == null) commsWorld = GetComponent<CommsWorld>() ?? FindFirstObjectByType<CommsWorld>();
            if (hudController == null) hudController = GetComponent<CommsHudController>() ?? FindFirstObjectByType<CommsHudController>();
            if (killcamController == null) killcamController = GetComponent<KillcamController>() ?? FindFirstObjectByType<KillcamController>();
            if (spectatorController == null) spectatorController = GetComponent<SpectatorController>() ?? FindFirstObjectByType<SpectatorController>();
            if (mainCamera == null) mainCamera = Camera.main;

            // U3b: bản đồ chỉ huy war (phím M) và tường vùng an toàn tự gắn lúc chạy game, không cần sửa cảnh.
            WarCommandController.EnsureExists(gameObject, this);
            ZoneWallView.EnsureExists(gameObject);
        }

        public void SetReferences(
            NetClient net,
            PlayerMotor motor,
            RoomMapLoader loader,
            CommsWorld world,
            CommsHudController hud,
            KillcamController killcam = null,
            SpectatorController spectate = null,
            Camera cam = null)
        {
            netClient = net;
            playerMotor = motor;
            lookController = motor != null ? motor.LookController : null;
            roomMapLoader = loader;
            commsWorld = world;
            hudController = hud;
            killcamController = killcam;
            spectatorController = spectate;
            if (cam != null) mainCamera = cam;
        }

        public void SetPlayerPingMs(string playerId, int pingMs)
        {
            if (!string.IsNullOrEmpty(playerId))
            {
                _pingById[playerId] = pingMs;
            }
        }

        public void SetManualContext(
            IslandState state,
            string myId,
            double? overrideProbePhysicsT = null,
            Func<double, double, double> overrideHeightAt = null)
        {
            _manualState = state;
            _manualMyId = myId;
            _manualPingRangeT = overrideProbePhysicsT;
            _manualHeightAt = overrideHeightAt;
        }

        public void SetScriptedInput(in CommsControlInput input)
        {
            _scriptedInput = input;
            _hasScriptedInput = true;
        }

        public void ClearScriptedInput()
        {
            _hasScriptedInput = false;
            _scriptedInput = default;
        }

        private void OnEnable()
        {
            EnsureInput();
            _input.EnableComms();

            if (hudController != null)
            {
                hudController.OnChatSubmitted += HandleHudChatSubmitted;
                hudController.OnChatCancelled += HandleHudChatCancelled;
                hudController.OnKillcamSkipClicked += HandleHudKillcamSkip;
            }

            if (netClient != null)
            {
                netClient.OnRoomReady += HandleRoomReady;
                netClient.OnRoomLeft += HandleRoomLeft;
                netClient.OnMatchSummaryReceived += HandleMatchSummary;
                if (netClient.Room != null)
                {
                    BindRoom(netClient.Room);
                }
            }
        }

        private void OnDisable()
        {
            if (_ownsInput && _input != null)
            {
                _input.DisableComms();
            }

            if (hudController != null)
            {
                hudController.OnChatSubmitted -= HandleHudChatSubmitted;
                hudController.OnChatCancelled -= HandleHudChatCancelled;
                hudController.OnKillcamSkipClicked -= HandleHudKillcamSkip;
            }

            if (netClient != null)
            {
                netClient.OnRoomReady -= HandleRoomReady;
                netClient.OnRoomLeft -= HandleRoomLeft;
                netClient.OnMatchSummaryReceived -= HandleMatchSummary;
            }

            UnbindRoom();
            CloseWheels(send: false);
            SetChatOpen(false);
        }

        private void OnDestroy()
        {
            if (_ownsInput && _input != null)
            {
                _input.Dispose();
                _input = null;
                _ownsInput = false;
            }
        }

        private void Update()
        {
            IslandState state = _boundRoom?.State ?? _manualState;
            string myId = CommsUtils.ResolveLocalId(netClient, state, _manualMyId);
            CommsControlInput input = _hasScriptedInput ? _scriptedInput : ReadInput();
            double nowMs = Time.realtimeSinceStartupAsDouble * 1000.0;
            StepFrame(state, myId, in input, nowMs);
        }

        /// <summary>
        /// Thực thi một khung logic comms + đồng bộ CommsHudSnapshot. Có thể gọi trực tiếp trong EditMode test.
        /// </summary>
        public void StepFrame(IslandState state, string myId, in CommsControlInput input, double nowMs)
        {
            if (state != null && state.phase != "ended")
            {
                _matchSummary = null;
            }

            PlayerState me = null;
            if (state?.players != null && !string.IsNullOrEmpty(myId))
            {
                state.players.TryGetValue(myId, out me);
            }

            string phase = state?.phase ?? "lobby";
            bool fighting = CommsUtils.IsFightingPhase(phase);
            bool alive = me != null && me.alive;

            // 1. Chat (Tab / Enter / Esc)
            if (_chatOpen)
            {
                if (input.ChatCancelPressed)
                {
                    SetChatOpen(false);
                }
                else if (input.SubmitChatPressed || input.ChatTogglePressed)
                {
                    string draft = !string.IsNullOrEmpty(input.ChatDraft)
                        ? input.ChatDraft
                        : (hudController != null ? hudController.ChatInputText : "");
                    TrySendChat(draft, nowMs);
                    SetChatOpen(false);
                }
            }
            else if (!input.TypingElsewhere && input.ChatTogglePressed && state != null)
            {
                SetChatOpen(true);
            }

            // 2. Bộ đàm (~)
            if (!fighting || !alive || _chatOpen || input.TypingElsewhere)
            {
                if (_radioWheelOpen)
                {
                    CloseRadioWheel(send: false);
                }
            }
            else
            {
                if (input.RadioDown && !_radioWheelOpen && !_pingWheelOpen)
                {
                    _radioWheelOpen = true;
                    _radioWheelPick = -1;
                    _radioDx = 0;
                    _radioDy = 0;
                    lookController?.SetLookLocked(true);
                }

                if (_radioWheelOpen)
                {
                    // Đổi dấu Y: InputSystem +y lên, Core RadioRules -y lên (giống DOM).
                    (_radioDx, _radioDy) = RadioRules.ClampLook(_radioDx + input.LookDelta.x, _radioDy - input.LookDelta.y);
                    _radioWheelPick = RadioRules.WheelPick(_radioDx, _radioDy, _radioWheelPick);

                    if (input.RadioUp || !input.RadioHeld)
                    {
                        CloseRadioWheel(send: true);
                    }
                }
            }

            // 3. Đánh dấu Ping (chuột giữa)
            if (!fighting || !alive || _chatOpen || input.TypingElsewhere)
            {
                if (_holdingPing || _pingWheelOpen)
                {
                    ClosePingWheel(send: false);
                }
            }
            else
            {
                if (input.PingDown && !_holdingPing && !_radioWheelOpen)
                {
                    if (_hasPendingPing)
                    {
                        // Bấm đúp trong DoubleMs -> đổi thành dấu "danger".
                        _hasPendingPing = false;
                        _pendingPingMsg.kind = PingMessage.KindValues.Danger;
                        _pendingPingMsg.target = null;
                        _pendingPingMsg.item = null;
                        SendValidatedPing(_pendingPingMsg);
                        _pendingPingMsg = null;
                    }
                    else
                    {
                        bool inVehicle = !string.IsNullOrEmpty(me.vehicle);
                        Camera cam = mainCamera != null ? mainCamera : Camera.main;
                        PingMessage probed = commsWorld != null
                            ? commsWorld.ProbePing(state, myId, cam, inVehicle, _manualPingRangeT, _manualHeightAt, playerMotor != null ? playerMotor.transform : null)
                            : null;
                        if (probed == null)
                        {
                            probed = new PingMessage
                            {
                                kind = PingMessage.KindValues.Spot,
                                x = me.x,
                                y = me.y,
                                z = me.z,
                            };
                        }

                        _holdingPing = true;
                        _holdPingStartMs = nowMs;
                        _holdPingMsg = probed;
                        _pingWheelOpen = false;
                        _pingWheelPick = -1;
                        _pingDx = 0;
                        _pingDy = 0;
                    }
                }

                if (_holdingPing)
                {
                    if (!_pingWheelOpen && input.PingHeld && (nowMs - _holdPingStartMs) >= CommsRules.PingHoldMs && !_radioWheelOpen)
                    {
                        _pingWheelOpen = true;
                        _pingWheelPick = -1;
                        _pingDx = 0;
                        _pingDy = 0;
                        lookController?.SetLookLocked(true);
                    }

                    if (_pingWheelOpen)
                    {
                        (_pingDx, _pingDy) = RadioRules.ClampLook(_pingDx + input.LookDelta.x, _pingDy - input.LookDelta.y);
                        _pingWheelPick = PingRules.WheelSlice(_pingDx, _pingDy, CommsRules.PingWheel.Length, CommsRules.WheelDead);
                    }

                    if (input.PingUp || !input.PingHeld)
                    {
                        ClosePingWheel(send: true, nowMs);
                    }
                }
            }

            if (_hasPendingPing && nowMs >= _pendingPingFlushAtMs)
            {
                _hasPendingPing = false;
                SendValidatedPing(_pendingPingMsg);
                _pendingPingMsg = null;
            }

            // 4. Dọn bảng tin bộ đàm & chat
            _radioFeed.Prune(nowMs, CommsRules.FeedMs);
            PruneChat(nowMs);

            // 5. Cập nhật Snapshot cho HUD (marker ping, radio, chat, killcam, spectator, bảng điểm Tab)
            if (commsWorld != null)
            {
                Vector3 localUnityPos = playerMotor != null
                    ? playerMotor.transform.position
                    : (me != null ? NetClient.WebToUnityPosition(me.x, me.y, me.z) : Vector3.zero);
                float pw = hudController != null ? hudController.PanelWidth : 1920f;
                float ph = hudController != null ? hudController.PanelHeight : 1080f;
                Camera cam = mainCamera != null ? mainCamera : Camera.main;
                commsWorld.StepMarkers(state, myId, cam, pw, ph, localUnityPos, nowMs, _snapshot.Markers);
            }
            else
            {
                _snapshot.Markers.Clear();
            }

            _snapshot.RadioFeed.Clear();
            foreach (RadioFeedEntry e in _radioFeed.Entries)
            {
                _snapshot.RadioFeed.Add(new RadioFeedHudItem
                {
                    Key = e.Key,
                    Name = e.Name,
                    Text = Loc.Tr(e.Text),
                    Mine = e.Mine,
                });
            }

            _snapshot.ChatFeed.Clear();
            foreach (var c in _chatEntries)
            {
                _snapshot.ChatFeed.Add(new ChatFeedHudItem
                {
                    Key = c.Key,
                    Name = c.Name,
                    Text = c.Text,
                    Channel = c.Channel,
                    Mine = c.Mine,
                });
            }

            _snapshot.RadioWheelOpen = _radioWheelOpen;
            _snapshot.RadioWheelPick = _radioWheelPick;
            _snapshot.PingWheelOpen = _pingWheelOpen;
            _snapshot.PingWheelPick = _pingWheelPick;
            _snapshot.ChatOpen = _chatOpen;
            _snapshot.ChatChannelLabel = (state != null && state.battleMode != "solo" && fighting) ? Loc.Tr("Đội / Trận") : Loc.Tr("Phòng");

            _snapshot.Killcam = killcamController != null ? killcamController.CurrentHudSnapshot : default;
            _snapshot.Spectator = spectatorController != null ? spectatorController.CurrentHudSnapshot : default;

            // Bảng điểm Tab (giữ Tab hoặc khi hết trận chưa có summary)
            _scoreboard.IngestState(state);
            bool scoreOpen = (input.ScoreboardHeld && !_chatOpen && !input.TypingElsewhere)
                || (phase == "ended" && _matchSummary == null);
            _snapshot.Scoreboard.Visible = scoreOpen;
            if (scoreOpen && (!_prevScoreboardOpen || nowMs >= _nextScoreRefreshMs))
            {
                _nextScoreRefreshMs = nowMs + 250.0;
                _scoreboard.BuildSnapshot(state, myId, _pingById, _matchSummary, _snapshot.Scoreboard);
            }
            _prevScoreboardOpen = scoreOpen;

            if (hudController != null)
            {
                hudController.SetSnapshot(_snapshot);
                hudController.Refresh();
            }
        }

        /// <summary>Gọi khi nhận PingBroadcast (cả trong game thật lẫn test giả).</summary>
        public void ReceivePing(PingBroadcast msg, string myId, double nowMs)
        {
            if (msg == null) return;
            commsWorld?.AddPing(msg, myId, nowMs);
            // Bíp theo loại ping. TS: CommsHud.tsx dòng 27–30.
            RadioAudio.PlayPing(msg.kind);
        }

        /// <summary>Gọi khi nhận RadioBroadcast (cả trong game thật lẫn test giả).</summary>
        public void ReceiveRadio(RadioBroadcast msg, string myId, double nowMs)
        {
            if (msg == null) return;
            if (string.IsNullOrEmpty(msg.line) || !CommsRules.RadioText.ContainsKey(msg.line)) return;
            _radioFeed.Push(msg, myId ?? "", nowMs);
            // Qua RadioChannel (lọc bộ đàm, xè bấm/nhả) thay vì mẫu "radio" thẳng ra bus UI. TS: CommsHud.tsx dòng 33–34.
            RadioAudio.PlayRadioLine();
        }

        /// <summary>Gọi khi nhận ChatBroadcast (cả trong game thật lẫn test giả).</summary>
        public void ReceiveChat(ChatBroadcast msg, string myId, double nowMs)
        {
            if (msg == null || string.IsNullOrEmpty(msg.text)) return;
            if (_chatEntries.Count >= MaxChatEntries)
            {
                _chatEntries.RemoveAt(0);
            }
            _chatEntries.Add((
                ++_chatSeq,
                nowMs,
                string.IsNullOrEmpty(msg.name) ? (msg.from ?? "") : msg.name,
                msg.text,
                msg.channel ?? "room",
                !string.IsNullOrEmpty(myId) && msg.from == myId));
        }

        public bool TrySendChat(string rawText, double nowMs)
        {
            string trimmed = ChatRules.Trimmed(rawText ?? "");
            if (string.IsNullOrEmpty(trimmed)) return false;
            if (!ChatRules.RateOk(nowMs, _lastChatSentMs)) return false;

            var msg = new ChatMessage { text = trimmed };
            string err = MessageValidator.Validate(msg);
            if (err != null)
            {
                Debug.LogWarning($"[Comms] chat invalid, not sent: {err}");
                return false;
            }

            _lastChatSentMs = nowMs;
            OnOutboundMessageValidated?.Invoke(MessageNames.Chat, msg);
            if (_boundRoom != null && netClient != null && netClient.IsConnected)
            {
                _ = _boundRoom.Send(MessageNames.Chat, msg.ToWire());
            }
            return true;
        }

        private bool SendValidatedPing(PingMessage msg)
        {
            if (msg == null) return false;
            if (string.IsNullOrEmpty(msg.target)) msg.target = null;
            if (string.IsNullOrEmpty(msg.item)) msg.item = null;

            string err = MessageValidator.Validate(msg);
            if (err != null)
            {
                Debug.LogWarning($"[Comms] ping invalid, not sent: {err}");
                return false;
            }

            OnOutboundMessageValidated?.Invoke(MessageNames.Ping, msg);
            if (_boundRoom != null && netClient != null && netClient.IsConnected)
            {
                _ = _boundRoom.Send(MessageNames.Ping, msg.ToWire());
            }
            return true;
        }

        private bool SendValidatedRadio(string line)
        {
            if (string.IsNullOrEmpty(line)) return false;
            var msg = new RadioMessage { line = line };
            string err = MessageValidator.Validate(msg);
            if (err != null)
            {
                Debug.LogWarning($"[Comms] radio invalid, not sent: {err}");
                return false;
            }

            OnOutboundMessageValidated?.Invoke(MessageNames.Radio, msg);
            if (_boundRoom != null && netClient != null && netClient.IsConnected)
            {
                _ = _boundRoom.Send(MessageNames.Radio, msg.ToWire());
            }
            return true;
        }

        private void CloseRadioWheel(bool send)
        {
            if (!_radioWheelOpen) return;
            int pick = _radioWheelPick;
            _radioWheelOpen = false;
            _radioWheelPick = -1;
            lookController?.SetLookLocked(false);

            if (send && pick >= 0 && pick < CommsRules.RadioWheel.Length)
            {
                SendValidatedRadio(CommsRules.RadioWheel[pick]);
            }
        }

        private void ClosePingWheel(bool send, double nowMs = 0.0)
        {
            bool wasWheel = _pingWheelOpen;
            int pick = _pingWheelPick;
            PingMessage probed = _holdPingMsg;

            _holdingPing = false;
            _pingWheelOpen = false;
            _pingWheelPick = -1;
            _holdPingMsg = null;

            if (wasWheel)
            {
                lookController?.SetLookLocked(false);
                if (send && pick >= 0 && pick < CommsRules.PingWheel.Length && probed != null)
                {
                    SendValidatedPing(new PingMessage
                    {
                        kind = CommsRules.PingWheel[pick],
                        x = probed.x,
                        y = probed.y,
                        z = probed.z,
                    });
                }
                return;
            }

            if (send && probed != null)
            {
                _hasPendingPing = true;
                _pendingPingMsg = probed;
                _pendingPingFlushAtMs = nowMs + CommsRules.DoubleMs;
            }
        }

        private void CloseWheels(bool send)
        {
            CloseRadioWheel(send);
            ClosePingWheel(send);
            _hasPendingPing = false;
            _pendingPingMsg = null;
        }

        private void SetChatOpen(bool open)
        {
            if (_chatOpen == open) return;
            _chatOpen = open;
            if (open)
            {
                CloseWheels(send: false);
                lookController?.SetLookLocked(true);
                if (playerMotor != null && playerMotor.Input != null)
                {
                    playerMotor.Input.Player.Disable();
                }
                if (Application.isPlaying)
                {
                    Cursor.lockState = CursorLockMode.None;
                    Cursor.visible = true;
                }
                hudController?.FocusChatInput();
            }
            else
            {
                lookController?.SetLookLocked(false);
                if (playerMotor != null && playerMotor.Input != null)
                {
                    playerMotor.Input.Player.Enable();
                }
                if (Application.isPlaying && hudController != null)
                {
                    hudController.ClearChatInput();
                }
            }
        }

        private void PruneChat(double nowMs)
        {
            if (_chatOpen || _chatEntries.Count == 0) return;
            for (int i = _chatEntries.Count - 1; i >= 0; i--)
            {
                if (nowMs - _chatEntries[i].AtMs >= ChatDisplayMs)
                {
                    _chatEntries.RemoveAt(i);
                }
            }
        }

        private void HandleRoomReady(Room<IslandState> room) => BindRoom(room);

        private void HandleRoomLeft(int code)
        {
            UnbindRoom();
            commsWorld?.ClearPings();
            _radioFeed.Entries.Clear();
            _chatEntries.Clear();
            _scoreboard.Reset();
            _matchSummary = null;
        }

        private void HandleMatchSummary(MatchSummaryMessage summary)
        {
            _matchSummary = summary;
        }

        private void BindRoom(Room<IslandState> room)
        {
            if (_boundRoom == room) return;
            UnbindRoom();
            _boundRoom = room;
            if (room == null) return;

            _offPing = room.OnMessage<PingBroadcast>(ServerMessageNames.Ping, m =>
            {
                string id = CommsUtils.ResolveLocalId(netClient, _boundRoom?.State, _manualMyId);
                ReceivePing(m, id, Time.realtimeSinceStartupAsDouble * 1000.0);
            });
            _offRadio = room.OnMessage<RadioBroadcast>(ServerMessageNames.Radio, m =>
            {
                string id = CommsUtils.ResolveLocalId(netClient, _boundRoom?.State, _manualMyId);
                ReceiveRadio(m, id, Time.realtimeSinceStartupAsDouble * 1000.0);
            });
            _offChat = room.OnMessage<ChatBroadcast>(ServerMessageNames.Chat, m =>
            {
                string id = CommsUtils.ResolveLocalId(netClient, _boundRoom?.State, _manualMyId);
                ReceiveChat(m, id, Time.realtimeSinceStartupAsDouble * 1000.0);
            });
        }

        private void UnbindRoom()
        {
            _offPing?.Invoke();
            _offPing = null;
            _offRadio?.Invoke();
            _offRadio = null;
            _offChat?.Invoke();
            _offChat = null;
            _boundRoom = null;
        }

        private void HandleHudChatSubmitted(string text)
        {
            TrySendChat(text, Time.realtimeSinceStartupAsDouble * 1000.0);
            SetChatOpen(false);
        }

        private void HandleHudChatCancelled()
        {
            SetChatOpen(false);
        }

        private void HandleHudKillcamSkip()
        {
            killcamController?.RequestSkip();
        }

        private CommsControlInput ReadInput()
        {
            EnsureInput();
            bool chatTypingElsewhere = false;
            return new CommsControlInput
            {
                PingDown = _input.Ping.WasPressedThisFrame(),
                PingHeld = _input.Ping.IsPressed(),
                PingUp = _input.Ping.WasReleasedThisFrame(),
                RadioDown = _input.RadioWheel.WasPressedThisFrame(),
                RadioHeld = _input.RadioWheel.IsPressed(),
                RadioUp = _input.RadioWheel.WasReleasedThisFrame(),
                ChatTogglePressed = _input.Chat.WasPressedThisFrame(),
                ChatCancelPressed = _input.ChatCancel.WasPressedThisFrame(),
                ScoreboardHeld = _input.Scoreboard.IsPressed(),
                LookDelta = _input.CommsLook.ReadValue<Vector2>(),
                TypingElsewhere = chatTypingElsewhere,
            };
        }

        private void EnsureInput()
        {
            if (_input == null)
            {
                _input = new CommsInput();
                _ownsInput = true;
            }
        }
    }
}
