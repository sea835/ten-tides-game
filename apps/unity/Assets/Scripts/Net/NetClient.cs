using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Colyseus;
using TenTides.Core.Protocol;
using TenTides.Core.Rooms;
using TenTides.Net.Schema;
using UnityEngine;

namespace TenTides.Net
{
    [Serializable]
    public class CorrectDeckMessage
    {
        public string ship;
        public double x;
        public double y;
        public double z;
    }

    [Serializable]
    public class CorrectMessage
    {
        public double x;
        public double y;
        public double z;
        public CorrectDeckMessage deck;
    }

    public struct MoveSample
    {
        public double x;
        public double y;
        public double z;
        public double rotY;
        public bool moving;
        public bool sitting;
        public bool swimming;
        public bool crouching;
        public bool prone;
        public bool aiming;
        public double aimPitch;
        public double lean;
        public byte gait;
    }

    /// <summary>
    /// Kết nối thật tới phòng "battle" của Colyseus: token khách lưu PlayerPrefs,
    /// tự kết nối lại bằng ReconnectionToken, gửi MoveMessage 15 Hz, nhận CorrectMessage,
    /// và cập nhật Track nội suy cho mọi người chơi khác.
    /// </summary>
    public partial class NetClient : MonoBehaviour
    {
        public const string BattleRoomName = "battle";
        public const string MoveMessageName = "move";
        public const string CorrectMessageName = "correct";
        public const float MoveSendInterval = 1f / 15f;
        public const int KickedCloseCode = 4021;
        public const int ReplacedCloseCode = 4020;

        private const string PrefGuestToken = "tentides.net.guestToken";
        private const string PrefReconnectRoomId = "tentides.net.reconnectRoomId";
        private const string PrefReconnectToken = "tentides.net.reconnectToken";

        [Header("Connection")]
        [SerializeField] private string serverUrl = "ws://localhost:2567";
        public string ServerUrl => serverUrl;
        [SerializeField] private string playerName = "Unity";
        [SerializeField] private bool connectOnStart = true;
        [SerializeField] private bool tryResumeSavedSession = true;
        [SerializeField] private int maxReconnectRetries = 15;
        [SerializeField] private float logIntervalSeconds = 1f;

        // Bám giờ thật nhanh sau đợt gói dồn cục (PatchClock chế độ nhanh): dò trúng có tua lại cần hình người khác đúng giờ.
        private readonly PatchClock _clock = new PatchClock(true);
        // Giờ server ước lượng từ gói rtt: để tin `fire` khai giờ bắn `t` (xem ServerClock, docs/NET-REAL.md §7).
        private readonly ServerClock _serverClock = new ServerClock();
        private readonly Dictionary<string, Track> _playerTracks = new Dictionary<string, Track>();
        private readonly List<string> _pruneBuffer = new List<string>();
        private readonly CancellationTokenSource _lifetimeCts = new CancellationTokenSource();

        private Client _client;
        private Room<IslandState> _room;
        private ReconnectionToken _savedReconnectToken;
        private Action _unbindCorrect;
        private Action _unbindRtt;
        private Action _unbindMyMines;
        private Action _unbindShot;
        private Action _unbindHit;
        private Action _unbindHurt;
        private Action _unbindXp;
        private Action _unbindRejected;
        private readonly List<Action> _unbindExtra = new List<Action>();
        private bool _quitting;
        private bool _reconnecting;
        private float _sendTimer;
        // Khoá chống gửi trùng (MoveKey) thay cho chuỗi nội suy: không cấp phát mỗi lần gửi `move`.
        private MoveKey _lastKey;
        private bool _hasLastKey;
        private readonly MoveMessage _moveScratch = new MoveMessage();
        private MoveSample _pendingMove;
        private bool _hasPendingMove;
        private MoveSample _lastSentMove;
        private bool _hasSentMove;
        private float _nextStatusLogTime;

        public readonly struct MapInfo : IEquatable<MapInfo>
        {
            public readonly string Mode;
            public readonly string BattleMode;
            public readonly string WarMap;
            public readonly uint WorldSeed;

            public MapInfo(string mode, string battleMode, string warMap, uint worldSeed)
            {
                Mode = mode ?? "";
                BattleMode = battleMode ?? "";
                WarMap = warMap ?? "";
                WorldSeed = worldSeed;
            }

            public bool Equals(MapInfo other)
            {
                return Mode == other.Mode
                    && BattleMode == other.BattleMode
                    && WarMap == other.WarMap
                    && WorldSeed == other.WorldSeed;
            }

            public override bool Equals(object obj) => obj is MapInfo other && Equals(other);

            public override int GetHashCode() => HashCode.Combine(Mode, BattleMode, WarMap, WorldSeed);
        }

        public Room<IslandState> Room => _room;
        public string MyPlayerId { get; private set; } = "";
        public string GuestToken { get; private set; } = "";
        public bool IsConnected => _room != null && _room.Connection != null && _room.Connection.IsOpen;
        public IReadOnlyDictionary<string, Track> PlayerTracks => _playerTracks;
        /// <summary>Số liệu mạng cho netgraph (F3): ping, `correct`/phút, tuổi gói nội suy.</summary>
        public NetGraphStats Graph { get; } = new NetGraphStats();
        public bool HasSentMove => _hasSentMove;
        public MoveSample LastSentMove => _lastSentMove;
        public bool HasMapInfo { get; private set; }
        public MapInfo CurrentMapInfo { get; private set; }
        public bool HasSavedSession => _savedReconnectToken != null;
        /// <summary>Đang tự nối lại sau khi rớt mạng (sảnh nhường màn hình cho trạng thái kết nối).</summary>
        public bool IsResuming => _reconnecting;

        public event Action<MapInfo> OnMapInfo;
        public event Action<Room<IslandState>> OnRoomReady;
        public event Action<IslandState, bool> OnStateUpdated;
        public event Action<CorrectMessage> OnCorrectReceived;
        public event Action<ShotMessage> OnShotReceived;
        public event Action<HitMessage> OnHitReceived;
        public event Action<HurtMessage> OnHurtReceived;
        public event Action<XpMessage> OnXpReceived;
        public event Action<RejectedMessage> OnRejectedReceived;
        public event Action<BoomMessage> OnBoomReceived;
        public event Action<VehicleFxMessage> OnVehicleFxReceived;
        public event Action<MortarFxMessage> OnMortarFxReceived;
        public event Action<FxMessage> OnFxReceived;
        public event Action<FlagPayload> OnFlagReceived;
        public event Action<SpawnOptionsMessage> OnSpawnOptionsReceived;
        public event Action<MatchSummaryMessage> OnMatchSummaryReceived;
        public event Action<int> OnRoomLeft;

        private void Awake()
        {
            UndefinedAwareExtensionHandler.Install();
            serverUrl = ServerAddress.Resolve(serverUrl);
        }

        private async void Start()
        {
            GuestToken = GetOrCreateGuestToken();
            _savedReconnectToken = LoadSavedReconnectToken();
            if (connectOnStart)
            {
                await ConnectAsync();
            }
        }

        private void Update()
        {
            NetSimPump();
            if (!_hasPendingMove || !IsConnected)
            {
                return;
            }

            _sendTimer += Time.unscaledDeltaTime;
            if (_sendTimer >= MoveSendInterval)
            {
                // Trừ chứ không đặt 0 (giống LocalPlayer.tsx: SEND_INTERVAL = 1/15).
                _sendTimer -= MoveSendInterval;
                if (_sendTimer > MoveSendInterval * 2f)
                {
                    _sendTimer = MoveSendInterval;
                }
                FlushMoveIfChanged(_pendingMove);
            }

            LogServerPositionPeriodic();
        }

        private void OnApplicationQuit()
        {
            _quitting = true;
            _ = LeaveCleanlyAsync();
        }

        private void OnDestroy()
        {
            _quitting = true;
            _lifetimeCts.Cancel();
            _ = LeaveCleanlyAsync();
            _lifetimeCts.Dispose();
        }

        public async Task ConnectAsync()
        {
            if (_room != null || _quitting)
            {
                return;
            }

            if (string.IsNullOrEmpty(GuestToken))
            {
                GuestToken = GetOrCreateGuestToken();
            }

            _client ??= new Client(serverUrl);

            try
            {
                Room<IslandState> joined = null;
                if (tryResumeSavedSession && _savedReconnectToken != null)
                {
                    joined = await TryReconnectAsync(_savedReconnectToken);
                    if (joined == null)
                    {
                        ClearSavedReconnectToken();
                    }
                }

                if (joined == null)
                {
                    var options = BuildJoinOptions();
                    joined = await _client.JoinOrCreate<IslandState>(BattleRoomName, options);
                }

                await FinishJoinAsync(joined);
            }
            catch (Exception e)
            {
                Debug.LogError($"[Net] join failed: {NetLog.Scrub(e.Message, GuestToken)}");
            }
        }

        /// <summary>Tạo phòng battle mới, máy này làm chủ phòng. Ném lỗi để sảnh hiện thông báo.</summary>
        public Task Create()
        {
            return JoinFreshAsync(() => _client.Create<IslandState>(BattleRoomName, BuildJoinOptions()));
        }

        /// <summary>Vào phòng theo mã 4 ký tự. Ném lỗi nếu mã sai hoặc không vào được.</summary>
        public Task JoinById(string code)
        {
            if (!RoomCode.TryNormalize(code, out string id))
            {
                throw new ArgumentException("room code invalid");
            }

            return JoinFreshAsync(() => _client.JoinById<IslandState>(id, BuildJoinOptions()));
        }

        /// <summary>Vào lại phòng cũ bằng ReconnectionToken đã lưu. False nếu phòng đã đóng hoặc không còn phiên.</summary>
        public async Task<bool> ResumeSavedSession()
        {
            if (_room != null || _quitting || _savedReconnectToken == null)
            {
                return false;
            }

            EnsureClient();
            Room<IslandState> joined = await TryReconnectAsync(_savedReconnectToken);
            if (joined == null)
            {
                ClearSavedReconnectToken();
                return false;
            }

            await FinishJoinAsync(joined);
            return true;
        }

        /// <summary>Rời phòng và xoá phiên đã lưu (nút Rời phòng ở sảnh).</summary>
        public Task Leave()
        {
            return LeaveCleanlyAsync();
        }

        public void SetPlayerName(string name)
        {
            playerName = name ?? "";
        }

        private async Task JoinFreshAsync(Func<Task<Room<IslandState>>> join)
        {
            if (_room != null)
            {
                throw new InvalidOperationException("already in a room");
            }

            if (_quitting)
            {
                return;
            }

            EnsureClient();
            Room<IslandState> joined = await join();
            await FinishJoinAsync(joined);
        }

        private async Task FinishJoinAsync(Room<IslandState> joined)
        {
            if (_quitting)
            {
                await joined.Leave(true);
                return;
            }

            AttachRoom(joined);
            await joined.WaitForFirstState();
            ResolveMyPlayerId(joined.State);
            PublishMapInfoIfChanged(joined.State, !HasMapInfo);
            Debug.Log($"[Net] joined room {joined.RoomId} session {NetLog.Hide(joined.SessionId)} playerId '{MyPlayerId}' token {NetLog.Hide(GuestToken)}");
            OnRoomReady?.Invoke(joined);
        }

        private void EnsureClient()
        {
            if (string.IsNullOrEmpty(GuestToken))
            {
                GuestToken = GetOrCreateGuestToken();
            }

            _client ??= new Client(serverUrl);
        }

        private Dictionary<string, object> BuildJoinOptions()
        {
            var options = new Dictionary<string, object>
            {
                ["name"] = SanitizePlayerName(playerName),
                ["token"] = GuestToken,
            };
            // TS: net.ts joinOptions gửi session tài khoản để trận cộng xu/XP. Khoá = PlayerPrefsTokenStore.SessionKey (Net không tham chiếu AccountView).
            string session = PlayerPrefs.GetString("tentides.session", "");
            if (!string.IsNullOrEmpty(session)) options["session"] = session;
            return options;
        }

        public async Task LeaveCleanlyAsync()
        {
            ClearSavedReconnectToken();
            Room<IslandState> room = _room;
            if (room == null)
            {
                return;
            }

            _room = null;
            DetachRoomEvents(room);
            MyPlayerId = "";
            HasMapInfo = false;
            CurrentMapInfo = default;
            _playerTracks.Clear();
            _clock.Reset();
            _serverClock.Reset();

            try
            {
                await room.Leave(true);
            }
            catch (Exception e)
            {
                if (!_quitting)
                {
                    Debug.LogWarning($"[Net] leave warning: {NetLog.Scrub(e.Message, GuestToken)}");
                }
            }
        }

        /// <summary>
        /// Ghi nhận tư thế hiện tại của người chơi cục bộ; NetClient sẽ gửi theo nhịp 15 Hz nếu có thay đổi.
        /// </summary>
        public void SubmitLocalMove(in MoveSample sample)
        {
            _pendingMove = sample;
            _hasPendingMove = true;
        }

        /// <summary>
        /// Gửi ngay nếu khác mẫu gần nhất (dùng trong test hoặc khi cần cưỡng bức).
        /// </summary>
        public void FlushMoveNow(in MoveSample sample)
        {
            _pendingMove = sample;
            _hasPendingMove = true;
            _sendTimer = 0f;
            FlushMoveIfChanged(sample);
        }

        public void ResetMoveDedup()
        {
            _hasLastKey = false;
        }

        public bool TrySamplePlayer(string playerId, out NetPose pose)
        {
            return NetInterp.SampleTrack(_playerTracks, playerId, NetInterp.RenderTime(Time.realtimeSinceStartupAsDouble), out pose);
        }

        public bool TryGetMyServerPlayer(out PlayerState player)
        {
            IslandState s = _room?.State;
            if (s?.players != null && !string.IsNullOrEmpty(MyPlayerId) && s.players.TryGetValue(MyPlayerId, out player))
            {
                return true;
            }

            player = null;
            return false;
        }

        public static Vector3 WebToUnityPosition(double x, double y, double z)
        {
            return new Vector3((float)-x, (float)y, (float)z);
        }

        public static Quaternion WebToUnityRotation(double rotYRad)
        {
            return Quaternion.Euler(0f, (float)(-rotYRad * Mathf.Rad2Deg), 0f);
        }

        public static void UnityToWebPose(Vector3 unityPos, float unityYawDeg, out double x, out double y, out double z, out double rotYRad)
        {
            x = -unityPos.x;
            y = unityPos.y;
            z = unityPos.z;
            rotYRad = -unityYawDeg * Mathf.Deg2Rad;
        }

        [Serializable]
        private class RttMessage
        {
            public double t;
        }

        /// <summary>
        /// Giờ server (giây) của khung đang xem lúc <paramref name="localSec"/> (đồng hồ máy, Time.realtimeSinceStartupAsDouble);
        /// dùng làm trường <c>t</c> của tin fire. false = chưa đo được (chưa nhận gói rtt): bỏ trường <c>t</c>, server chạy như cũ.
        /// </summary>
        public bool TryEstimateServerTime(double localSec, out double serverSec) => _serverClock.TryServerTime(localSec, out serverSec);

        /// <summary>Gửi một gói ping của Colyseus (server tự dội lại) và ghi kết quả vào Graph. Không làm gì nếu chưa kết nối.</summary>
        public void RequestPing()
        {
            if (!IsConnected)
            {
                return;
            }

            _room.Ping(ms => Graph.RecordPing(ms));
        }

        private void AttachRoom(Room<IslandState> room)
        {
            _room = room;
            NetSimAttach(room);
            _clock.Reset();
            _serverClock.Reset();
            Graph.Reset(Time.realtimeSinceStartupAsDouble);
            _playerTracks.Clear();
            _hasLastKey = false;
            HasMapInfo = false;
            CurrentMapInfo = default;

            room.Reconnection.Enabled = true;
            room.Reconnection.MaxRetries = maxReconnectRetries;

            SaveReconnectToken(room.ReconnectionToken);

            room.OnStateChange += HandleStateChange;
            room.OnDrop += HandleRoomDrop;
            room.OnReconnect += HandleRoomReconnect;
            room.OnLeave += HandleRoomLeave;
            room.OnError += HandleRoomError;

            _unbindCorrect = room.OnMessage<CorrectMessage>(CorrectMessageName, HandleCorrectMessage);
            _unbindRtt = room.OnMessage<RttMessage>("rtt", m =>
            {
                if (m != null && IsConnected)
                {
                    _serverClock.Note(m.t, Time.realtimeSinceStartupAsDouble);
                    _ = _room.Send("rtt", new Dictionary<string, object> { ["t"] = m.t });
                }
            });
            _unbindMyMines = room.OnMessage<object>("myMines", _ => { });
            _unbindShot = room.OnMessage<ShotMessage>("shot", m => { if (m != null) OnShotReceived?.Invoke(m); });
            _unbindHit = room.OnMessage<HitMessage>("hit", m => { if (m != null) OnHitReceived?.Invoke(m); });
            _unbindHurt = room.OnMessage<HurtMessage>("hurt", m => { if (m != null) OnHurtReceived?.Invoke(m); });
            _unbindXp = room.OnMessage<XpMessage>(ServerMessageNames.Xp, m => { if (m != null) OnXpReceived?.Invoke(m); });
            _unbindRejected = room.OnMessage<RejectedMessage>("rejected", m =>
            {
                if (m != null)
                {
                    Debug.LogWarning($"[Net] rejected: {NetLog.Scrub(m.reason, GuestToken)}");
                    m.reason = RejectedText.Resolve(m) ?? m.reason; // LOC-3: các màn đọc m.reason đã theo ngôn ngữ hiện tại
                    OnRejectedReceived?.Invoke(m);
                }
            });
            _unbindExtra.Add(room.OnMessage<BoomMessage>(ServerMessageNames.Boom, m => { if (m != null) OnBoomReceived?.Invoke(m); }));
            _unbindExtra.Add(room.OnMessage<VehicleFxMessage>(ServerMessageNames.VehicleFx, m => { if (m != null) OnVehicleFxReceived?.Invoke(m); }));
            _unbindExtra.Add(room.OnMessage<MortarFxMessage>(ServerMessageNames.MortarFx, m => { if (m != null) OnMortarFxReceived?.Invoke(m); }));
            _unbindExtra.Add(room.OnMessage<FxMessage>(ServerMessageNames.Fx, m => { if (m != null) OnFxReceived?.Invoke(m); }));
            _unbindExtra.Add(room.OnMessage<FlagPayload>(ServerMessageNames.Flag, m => { if (m != null) OnFlagReceived?.Invoke(m); }));
            _unbindExtra.Add(room.OnMessage<SpawnOptionsMessage>(ServerMessageNames.SpawnOptions, m => { if (m != null) OnSpawnOptionsReceived?.Invoke(m); }));
            _unbindExtra.Add(room.OnMessage<MatchSummaryMessage>(ServerMessageNames.MatchSummary, m => { if (m != null) OnMatchSummaryReceived?.Invoke(m); }));
        }

        private void DetachRoomEvents(Room<IslandState> room)
        {
            if (room == null)
            {
                return;
            }

            room.OnStateChange -= HandleStateChange;
            room.OnDrop -= HandleRoomDrop;
            room.OnReconnect -= HandleRoomReconnect;
            room.OnLeave -= HandleRoomLeave;
            room.OnError -= HandleRoomError;
            _unbindCorrect?.Invoke();
            _unbindCorrect = null;
            _unbindRtt?.Invoke();
            _unbindRtt = null;
            _unbindMyMines?.Invoke();
            _unbindMyMines = null;
            _unbindShot?.Invoke();
            _unbindShot = null;
            _unbindHit?.Invoke();
            _unbindHit = null;
            _unbindHurt?.Invoke();
            _unbindHurt = null;
            _unbindXp?.Invoke();
            _unbindXp = null;
            _unbindRejected?.Invoke();
            _unbindRejected = null;
            foreach (Action unbind in _unbindExtra)
            {
                unbind();
            }
            _unbindExtra.Clear();
        }

        private void HandleStateChange(IslandState state, bool isFirstState)
        {
            if (state == null)
            {
                return;
            }

            ResolveMyPlayerId(state);
            PublishMapInfoIfChanged(state, isFirstState);

            Graph.RecordPatch(Time.realtimeSinceStartupAsDouble);
            double t = _clock.Tick(Time.realtimeSinceStartupAsDouble);
            if (state.players != null)
            {
                foreach (KeyValuePair<string, PlayerState> kv in state.players)
                {
                    if (kv.Key == MyPlayerId)
                    {
                        continue;
                    }

                    RecordPlayerTrack(kv.Key, t, kv.Value);
                }

                if (_clock.Count % 200 == 0)
                {
                    PruneMissingTracks(state);
                }
            }

            OnStateUpdated?.Invoke(state, isFirstState);
        }

        private void RecordPlayerTrack(string id, double t, PlayerState p)
        {
            if (p == null)
            {
                return;
            }

            if (!_playerTracks.TryGetValue(id, out Track track))
            {
                track = new Track();
                _playerTracks[id] = track;
            }

            track.Push(t, p.x, p.y, p.z, p.rotY);
        }

        private void PruneMissingTracks(IslandState state)
        {
            _pruneBuffer.Clear();
            foreach (string id in _playerTracks.Keys)
            {
                if (id == MyPlayerId || state.players == null || !state.players.ContainsKey(id))
                {
                    _pruneBuffer.Add(id);
                }
            }

            for (int i = 0; i < _pruneBuffer.Count; i++)
            {
                _playerTracks.Remove(_pruneBuffer[i]);
            }
        }

        private void ResolveMyPlayerId(IslandState state)
        {
            if (state?.players == null || _room == null)
            {
                return;
            }

            if (!string.IsNullOrEmpty(MyPlayerId) &&
                state.players.TryGetValue(MyPlayerId, out PlayerState cur) &&
                cur.sessionId == _room.SessionId)
            {
                return;
            }

            foreach (KeyValuePair<string, PlayerState> kv in state.players)
            {
                if (kv.Value != null && kv.Value.sessionId == _room.SessionId)
                {
                    MyPlayerId = kv.Key;
                    _playerTracks.Remove(MyPlayerId);
                    return;
                }
            }
        }

        private void HandleCorrectMessage(CorrectMessage msg)
        {
            if (msg == null)
            {
                return;
            }

            ResetMoveDedup();
            Graph.RecordCorrection(Time.realtimeSinceStartupAsDouble);
            NetLog.Verbose($"[Net] correct ({msg.x:F2}, {msg.y:F2}, {msg.z:F2})");
            OnCorrectReceived?.Invoke(msg);
        }

        private void HandleRoomDrop(int code)
        {
            Debug.LogWarning($"[Net] connection dropped code {code}, reconnecting...");
        }

        private void HandleRoomReconnect()
        {
            if (_room != null)
            {
                SaveReconnectToken(_room.ReconnectionToken);
                Debug.Log($"[Net] reconnected room {_room.RoomId} session {NetLog.Hide(_room.SessionId)}");
            }
        }

        private void HandleRoomError(int code, string message)
        {
            Debug.LogError($"[Net] room error {code}: {NetLog.Scrub(message, GuestToken)}");
        }

        private void HandleRoomLeave(int code)
        {
            Debug.Log($"[Net] left room code {code}");
            Room<IslandState> leftRoom = _room;
            if (leftRoom != null)
            {
                DetachRoomEvents(leftRoom);
                _room = null;
            }

            OnRoomLeft?.Invoke(code);

            bool permanent = _quitting ||
                             code == (int)CloseCode.CONSENTED ||
                             code == (int)CloseCode.NORMAL_CLOSURE ||
                             code == KickedCloseCode ||
                             code == ReplacedCloseCode;

            if (permanent)
            {
                ClearSavedReconnectToken();
                return;
            }

            if (!_reconnecting && _savedReconnectToken != null)
            {
                _ = ReconnectAfterLeaveAsync();
            }
        }

        private async Task ReconnectAfterLeaveAsync()
        {
            if (_reconnecting || _quitting || _savedReconnectToken == null)
            {
                return;
            }

            _reconnecting = true;
            try
            {
                for (int attempt = 1; attempt <= 5 && !_quitting; attempt++)
                {
                    int delayMs = Math.Min(5000, attempt * 1000);
                    await Task.Delay(delayMs, _lifetimeCts.Token);
                    if (_quitting || _room != null)
                    {
                        return;
                    }

                    Room<IslandState> reconnected = await TryReconnectAsync(_savedReconnectToken);
                    if (reconnected != null)
                    {
                        AttachRoom(reconnected);
                        await reconnected.WaitForFirstState();
                        ResolveMyPlayerId(reconnected.State);
                        PublishMapInfoIfChanged(reconnected.State, !HasMapInfo);
                        Debug.Log($"[Net] resumed room {reconnected.RoomId} via Client.Reconnect");
                        OnRoomReady?.Invoke(reconnected);
                        return;
                    }
                }

                ClearSavedReconnectToken();
            }
            catch (OperationCanceledException)
            {
            }
            finally
            {
                _reconnecting = false;
            }
        }

        private async Task<Room<IslandState>> TryReconnectAsync(ReconnectionToken token)
        {
            if (token == null || string.IsNullOrEmpty(token.RoomId) || string.IsNullOrEmpty(token.Token) || _client == null)
            {
                return null;
            }

            try
            {
                Task<Room<IslandState>> pending = _client.Reconnect<IslandState>(token);
                Task completed = await Task.WhenAny(pending, Task.Delay(8000, _lifetimeCts.Token));
                if (completed != pending)
                {
                    _ = pending.ContinueWith(t =>
                    {
                        if (t.Status == TaskStatus.RanToCompletion && t.Result != null)
                        {
                            _ = t.Result.Leave(false);
                        }
                    }, TaskScheduler.Default);
                    return null;
                }

                return await pending;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Net] reconnect failed: {NetLog.Scrub(e.Message, GuestToken)}");
                return null;
            }
        }

        private void FlushMoveIfChanged(in MoveSample m)
        {
            if (!IsConnected)
            {
                return;
            }

            var key = new MoveKey(in m);
            if (_hasLastKey && key.Equals(_lastKey))
            {
                return;
            }

            _lastKey = key;
            _hasLastKey = true;
            _lastSentMove = m;
            _hasSentMove = true;

            // Mẫu dùng lại một MoveMessage (không `new` mỗi lần gửi); chỉ để kiểm hợp lệ trước khi gửi.
            MoveMessage move = _moveScratch;
            move.x = m.x;
            move.y = m.y;
            move.z = m.z;
            move.rotY = m.rotY;
            move.moving = m.moving;
            move.sitting = m.sitting;
            move.swimming = m.swimming;
            move.crouching = m.crouching;
            move.prone = m.prone;
            move.aiming = m.aiming;
            move.aimPitch = m.aimPitch;
            move.lean = m.lean;
            move.gait = (int)m.gait;

            // Gói sai làm server ngắt kết nối: kiểm tra trước khi gửi.
            string err = MessageValidator.Validate(move);
            if (err != null)
            {
                Debug.LogError($"[Net] move invalid, not sent: {err}");
                return;
            }

            // Khung dựng tay (MoveWire) cùng byte với Room.Send("move", ToWire()) nhưng không qua Dictionary/MsgPack phản chiếu của SDK.
            // Connection.Send đi qua Transmit nên bộ giả lập mạng (Net/Sim) vẫn bọc được.
            Connection conn = _room.Connection;
            if (conn != null && conn.IsOpen && MoveWire.CanEncode(in m))
            {
                _ = conn.Send(MoveWire.Encode(in m));
            }
            else
            {
                _ = _room.Send(MoveMessageName, move.ToWire());
            }
        }

        private void LogServerPositionPeriodic()
        {
            if (Time.unscaledTime < _nextStatusLogTime)
            {
                return;
            }

            _nextStatusLogTime = Time.unscaledTime + logIntervalSeconds;
            if (!TryGetMyServerPlayer(out PlayerState me))
            {
                return;
            }

            if (_hasSentMove)
            {
                NetLog.Verbose($"[Net] me '{MyPlayerId}' sent=({_lastSentMove.x:F2},{_lastSentMove.y:F2},{_lastSentMove.z:F2},rotY={_lastSentMove.rotY:F2}) server=({me.x:F2},{me.y:F2},{me.z:F2},rotY={me.rotY:F2}) players={_room.State.players.Count}");
            }
            else
            {
                NetLog.Verbose($"[Net] me '{MyPlayerId}' server=({me.x:F2},{me.y:F2},{me.z:F2},rotY={me.rotY:F2}) players={_room.State.players.Count}");
            }
        }

        private void SaveReconnectToken(ReconnectionToken token)
        {
            if (token == null || string.IsNullOrEmpty(token.RoomId) || string.IsNullOrEmpty(token.Token))
            {
                return;
            }

            _savedReconnectToken = token;
            PlayerPrefs.SetString(PrefReconnectRoomId, token.RoomId);
            PlayerPrefs.SetString(PrefReconnectToken, token.Token);
            PlayerPrefs.Save();
        }

        private static ReconnectionToken LoadSavedReconnectToken()
        {
            string roomId = PlayerPrefs.GetString(PrefReconnectRoomId, "");
            string token = PlayerPrefs.GetString(PrefReconnectToken, "");
            if (string.IsNullOrEmpty(roomId) || string.IsNullOrEmpty(token))
            {
                return null;
            }

            return new ReconnectionToken { RoomId = roomId, Token = token };
        }

        private void ClearSavedReconnectToken()
        {
            _savedReconnectToken = null;
            PlayerPrefs.DeleteKey(PrefReconnectRoomId);
            PlayerPrefs.DeleteKey(PrefReconnectToken);
            PlayerPrefs.Save();
        }

        public static string GetOrCreateGuestToken()
        {
            string existing = PlayerPrefs.GetString(PrefGuestToken, "");
            if (IsValidHex32(existing))
            {
                return existing;
            }

            byte[] bytes = new byte[16];
            using (RandomNumberGenerator rng = RandomNumberGenerator.Create())
            {
                rng.GetBytes(bytes);
            }

            var sb = new StringBuilder(32);
            for (int i = 0; i < bytes.Length; i++)
            {
                sb.Append(bytes[i].ToString("x2", CultureInfo.InvariantCulture));
            }

            string created = sb.ToString();
            PlayerPrefs.SetString(PrefGuestToken, created);
            PlayerPrefs.Save();
            return created;
        }

        public static bool IsValidHex32(string s)
        {
            if (string.IsNullOrEmpty(s) || s.Length != 32)
            {
                return false;
            }

            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                bool isHex = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f');
                if (!isHex)
                {
                    return false;
                }
            }

            return true;
        }

        private void PublishMapInfoIfChanged(IslandState state, bool force)
        {
            if (state == null)
            {
                return;
            }

            var info = new MapInfo(
                state.mode ?? "",
                state.battleMode ?? "",
                state.settings != null ? (state.settings.warMap ?? "") : "",
                state.worldSeed);

            if (!force && HasMapInfo && info.Equals(CurrentMapInfo))
            {
                return;
            }

            CurrentMapInfo = info;
            HasMapInfo = true;
            Debug.Log($"[Net] mapInfo mode='{info.Mode}' battleMode='{info.BattleMode}' warMap='{info.WarMap}' seed={info.WorldSeed} force={force}");
            OnMapInfo?.Invoke(info);
        }

        private static string SanitizePlayerName(string raw)
        {
            string trimmed = string.IsNullOrWhiteSpace(raw) ? "Unity" : raw.Trim();
            return trimmed.Length > 20 ? trimmed[..20] : trimmed;
        }
    }
}
