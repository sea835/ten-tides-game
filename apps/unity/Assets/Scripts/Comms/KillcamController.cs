using System;
using System.Collections.Generic;
using TenTides.CameraSystem;
using TenTides.Core;
using TenTides.Core.Comms;
using TenTides.Core.Protocol;
using TenTides.Net;
using TenTides.Net.Schema;
using TenTides.Settings;
using TenTides.Weapons;
using UnityEngine;

namespace TenTides.CommsView
{
    /// <summary>
    /// Killcam: ghi băng tư thế 20 Hz và phát bắn vào KillcamBuffer; khi người chơi gục,
    /// mở khung phát lại từ KillcamRules.Start, điều khiển camera nhìn từ vai kẻ hạ mình
    /// theo KillcamView, dựng lại bóng người gục và phát sự kiện vệt đạn cho đến khi kết thúc hoặc Space/Bỏ qua.
    /// </summary>
    [DefaultExecutionOrder(60)]
    public sealed class KillcamController : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private NetClient netClient;
        [SerializeField] private WeaponDatabase weaponDatabase;
        [SerializeField] private Camera mainCamera;
        [SerializeField] private GameObject victimGhostPrefab;
        [SerializeField] private CameraDirector cameraDirector;

        private readonly KillcamBuffer _buffer = new KillcamBuffer();
        private readonly List<ReplayPlayer> _replayBufferPlayers = new List<ReplayPlayer>(64);

        private bool _wasAlive = true;
        private double _pendingAt;
        private uint _seenN;
        private KillcamWindow _window;
        private string _killerId = "";
        private double _lastShot;
        private bool _camInit;
        private V3 _camWeb;
        private V3 _lookWeb;
        private bool _skipRequested;
        private bool _hasLastCamera;
        private Vector3 _lastCameraUnityPos;
        private Vector3 _lastLookUnityPos;
        private KillcamHudSnapshot _hudSnapshot;

        // Kẻ giết ngồi trong xe: nhớ loại xe gần nhất của từng người (replay chỉ lưu cờ "không còn là lính đi bộ").
        private readonly Dictionary<string, string> _vehicleKindOf = new Dictionary<string, string>();
        private bool _killerInVehicle;
        private Vector3 _lastPivotUnityPos;

        private GameObject _victimGhost;
        private IslandState _manualState;
        private string _manualMyId;

        public KillcamBuffer Buffer => _buffer;
        public bool IsActive => _buffer.Active;
        public KillcamWindow ActiveWindow => _window;
        public string KillerId => _killerId;
        public Vector3 CurrentCameraUnityPos => _lastCameraUnityPos;
        public Vector3 CurrentLookUnityPos => _lastLookUnityPos;
        public KillcamHudSnapshot CurrentHudSnapshot => _hudSnapshot;
        /// <summary>Camera đang ở chế độ lùi ra sau/trên xe vì kẻ giết ngồi trong xe.</summary>
        public bool KillerInVehicle => _killerInVehicle;

        public event Action<ShotRec, bool> OnReplayShot;

        private void Awake()
        {
            if (netClient == null) netClient = FindFirstObjectByType<NetClient>();
            if (mainCamera == null) mainCamera = Camera.main;
            if (cameraDirector == null) cameraDirector = CameraDirector.ResolveInstance();
        }

        public void SetReferences(NetClient net, WeaponDatabase db = null, Camera cam = null)
        {
            netClient = net;
            if (db != null) weaponDatabase = db;
            if (cam != null) mainCamera = cam;
        }

        public void SetManualContext(IslandState state, string myId)
        {
            _manualState = state;
            _manualMyId = myId;
        }

        public void RequestSkip()
        {
            _skipRequested = true;
        }

        public ReplayPose GetReplayPose(string playerId)
        {
            return _buffer.ReplayPose(playerId);
        }

        public void RecordManualShot(ShotMessage msg, double nowSec)
        {
            HandleShot(msg, nowSec);
        }

        private void OnEnable()
        {
            if (netClient != null)
            {
                netClient.OnShotReceived += HandleNetShot;
                netClient.OnRoomReady += HandleRoomReady;
                netClient.OnRoomLeft += HandleRoomLeft;
                if (netClient.Room?.State != null)
                {
                    InitSeenFeed(netClient.Room.State, CommsUtils.ResolveLocalId(netClient, netClient.Room.State, _manualMyId));
                }
            }
        }

        private void OnDisable()
        {
            if (netClient != null)
            {
                netClient.OnShotReceived -= HandleNetShot;
                netClient.OnRoomReady -= HandleRoomReady;
                netClient.OnRoomLeft -= HandleRoomLeft;
            }
            StopKillcam();
        }

        private void OnDestroy()
        {
            DestroyVictimGhost();
        }

        private void Update()
        {
            IslandState state = netClient?.Room?.State ?? _manualState;
            if (state == null) return;
            string myId = CommsUtils.ResolveLocalId(netClient, state, _manualMyId);
            Camera cam = mainCamera != null ? mainCamera : Camera.main;
            StepFrame(state, myId, Time.realtimeSinceStartupAsDouble, Time.deltaTime, cam, skipPressed: false);
        }

        private void LateUpdate()
        {
            if (!_buffer.Active || !_hasLastCamera) return;
            CameraDirector dir = cameraDirector ?? CameraDirector.ResolveInstance();
            if (dir != null)
            {
                dir.SetRig(CameraMode.Killcam, new CameraRigPose
                {
                    Position = _lastCameraUnityPos,
                    LookAt = _lastLookUnityPos,
                    FovDeg = GameSettings.Current.fov,
                    ZoomFactor = 1f,
                    // Kẻ giết trong xe: chống xuyên tường để không nhìn từ trong đồi / nhà (CM_Killcam có Deoccluder).
                    Deocclude = _killerInVehicle,
                    FollowPivot = _killerInVehicle ? _lastPivotUnityPos : _lastLookUnityPos,
                    DeoccludeMinDistance = _killerInVehicle ? 1.5f : 0f,
                });
                return;
            }

            Camera cam = mainCamera != null ? mainCamera : Camera.main;
            if (cam != null)
            {
                cam.transform.position = _lastCameraUnityPos;
                cam.transform.LookAt(_lastLookUnityPos);
            }
        }

        /// <summary>
        /// Ghi khung vào KillcamBuffer và cập nhật trạng thái phát lại killcam.
        /// Có thể gọi trực tiếp trong EditMode test với đồng hồ giả `nowSec`.
        /// </summary>
        public void StepFrame(IslandState state, string myId, double nowSec, float dt, Camera cam, bool skipPressed)
        {
            if (state == null) return;

            CommsUtils.BuildReplayPlayers(state, _replayBufferPlayers);
            _buffer.Record(nowSec, _replayBufferPlayers);
            RememberVehicleKinds(state);

            PlayerState me = null;
            if (state.players != null && !string.IsNullOrEmpty(myId))
            {
                state.players.TryGetValue(myId, out me);
            }

            bool alive = me == null || me.alive;
            bool fighting = CommsUtils.IsFightingPhase(state.phase ?? "lobby");

            if (_wasAlive && !alive && fighting)
            {
                _pendingAt = nowSec;
            }
            _wasAlive = alive;

            if (_pendingAt > 0.0 && !_buffer.Active)
            {
                KillState entry = FindLatestMyDeath(state, myId, _seenN);
                if (entry != null)
                {
                    _seenN = entry.n;
                    _pendingAt = 0.0;
                    TryStartKillcam(state, me, entry, nowSec);
                }
                else if (KillcamRules.FeedWaitExpired(nowSec, _pendingAt))
                {
                    _pendingAt = 0.0;
                }
            }

            if (!_buffer.Active || _window == null) return;

            double rt = KillcamRules.PlayheadAt(_window, nowSec);
            bool killerPresent = state.players != null && state.players.ContainsKey(_killerId);
            if (KillcamRules.ShouldStop(alive, fighting, _skipRequested || skipPressed, rt, _window.TEnd, killerPresent))
            {
                StopKillcam();
                return;
            }

            _buffer.Seek(rt);

            double shotEnd = KillcamView.ShotCursorEnd(rt, nowSec);
            List<ShotRec> shots = _buffer.ShotsBetween(_lastShot, shotEnd);
            for (int i = 0; i < shots.Count; i++)
            {
                ShotRec s = shots[i];
                OnReplayShot?.Invoke(s, s.Id == _killerId);
            }
            _lastShot = KillcamView.ShotCursorNext(_lastShot, rt, nowSec);

            UpdateVictimGhost(_buffer.ReplayPose(myId));

            ReplayPose kp = _buffer.ReplayPose(_killerId);
            if (kp != null)
            {
                // Replay đánh dấu "không sống" cho người đang ngồi trong xe: camera sát vai sẽ nằm trong thân xe, nên lùi ra ngoài.
                bool inVehicle = !kp.Alive && _vehicleKindOf.TryGetValue(_killerId, out _);
                _killerInVehicle = inVehicle;
                V3 camWant;
                V3 lookWant;
                if (inVehicle)
                {
                    double[] half = KillcamVehicleRig.HalfOf(_vehicleKindOf[_killerId]);
                    camWant = KillcamVehicleRig.CameraWant(kp.X, kp.Y, kp.Z, kp.RotY, half);
                    lookWant = KillcamVehicleRig.LookWant(kp.X, kp.Y, kp.Z, kp.RotY, kp.AimPitch, half);
                    _lastPivotUnityPos = NetClient.WebToUnityPosition(kp.X, kp.Y + KillcamVehicleRig.EyeHeight(half), kp.Z);
                }
                else
                {
                    double eyeH = KillcamView.EyeHeight(kp.Prone, kp.Crouching);
                    camWant = KillcamView.CameraWant(kp.X, kp.Y, kp.Z, kp.RotY, eyeH);
                    lookWant = KillcamView.LookWant(kp.X, kp.Y, kp.Z, kp.RotY, kp.AimPitch, eyeH);
                }

                if (!_camInit)
                {
                    _camInit = true;
                    _camWeb = camWant;
                    _lookWeb = lookWant;
                }
                else
                {
                    _camWeb = KillcamView.Smooth(_camWeb, camWant, dt);
                    _lookWeb = KillcamView.Smooth(_lookWeb, lookWant, dt);
                }

                _lastCameraUnityPos = NetClient.WebToUnityPosition(_camWeb.X, _camWeb.Y, _camWeb.Z);
                _lastLookUnityPos = NetClient.WebToUnityPosition(_lookWeb.X, _lookWeb.Y, _lookWeb.Z);
                _hasLastCamera = true;

                if (cam != null && (cameraDirector ?? CameraDirector.ResolveInstance()) == null)
                {
                    cam.transform.position = _lastCameraUnityPos;
                    cam.transform.LookAt(_lastLookUnityPos);
                }
            }

            double dur = Math.Max(0.001, _window.Duration);
            _hudSnapshot.Progress01 = (float)Math.Clamp((rt - _window.T0) / dur, 0.0, 1.0);
        }

        public void StopKillcam()
        {
            _buffer.Active = false;
            _window = null;
            _killerId = "";
            _skipRequested = false;
            _camInit = false;
            _hasLastCamera = false;
            _killerInVehicle = false;
            _hudSnapshot = default;
            (cameraDirector ?? CameraDirector.ResolveInstance())?.ClearMode(CameraMode.Killcam);
            if (_victimGhost != null && _victimGhost.activeSelf)
            {
                _victimGhost.SetActive(false);
            }
        }

        private void TryStartKillcam(IslandState state, PlayerState me, KillState entry, double nowSec)
        {
            string killer = entry.killer ?? "";
            PlayerState kPlayer = null;
            bool killerPresent = !string.IsNullOrEmpty(killer)
                && killer != me?.sessionId
                && state.players != null
                && state.players.TryGetValue(killer, out kPlayer)
                && kPlayer != null;

            if (killer == CommsUtils.ResolveLocalId(netClient, state, _manualMyId))
            {
                killerPresent = false;
            }

            KillcamWindow w = KillcamRules.Start(nowSec, _buffer.OldestTime(), killerPresent, _buffer.HasTrack(killer));
            if (w == null) return;

            _window = w;
            _killerId = killer;
            _lastShot = w.T0;
            _camInit = false;
            _skipRequested = false;
            _buffer.Active = true;
            _buffer.Seek(w.T0);

            WeaponTables tables = weaponDatabase != null ? weaponDatabase.Tables : CommsUtils.DefaultTables;
            int dist = me != null && kPlayer != null
                ? (int)JsMath.Round(JsMath.Hypot(kPlayer.x - me.x, kPlayer.y - me.y, kPlayer.z - me.z))
                : 0;

            _hudSnapshot = new KillcamHudSnapshot
            {
                Active = true,
                KillerName = kPlayer != null ? (kPlayer.name ?? killer) : killer,
                WeaponLabel = CommsUtils.WeaponLabel(entry.weapon, tables),
                Headshot = entry.headshot,
                DistanceMeters = dist,
                Progress01 = 0f,
            };
        }

        /// <summary>Ghi nhớ loại xe của mỗi người đang ngồi trong xe (để biết cỡ xe khi chiếu lại).</summary>
        private void RememberVehicleKinds(IslandState state)
        {
            if (state.vehicles == null) return;
            for (int i = 0; i < _replayBufferPlayers.Count; i++)
            {
                ReplayPlayer rp = _replayBufferPlayers[i];
                if (string.IsNullOrEmpty(rp.Vehicle)) continue;
                if (state.vehicles.TryGetValue(rp.Vehicle, out VehicleState v) && v != null)
                {
                    _vehicleKindOf[rp.Id] = v.kind ?? "tank";
                }
            }
        }

        private static KillState FindLatestMyDeath(IslandState state, string myId, uint seenN)
        {
            if (state?.feed == null || string.IsNullOrEmpty(myId)) return null;
            KillState found = null;
            foreach (KillState k in state.feed)
            {
                if (k != null && k.victim == myId && k.n > seenN)
                {
                    found = k;
                }
            }
            return found;
        }

        private void UpdateVictimGhost(ReplayPose vp)
        {
            if (vp == null || !vp.Alive)
            {
                if (_victimGhost != null && _victimGhost.activeSelf) _victimGhost.SetActive(false);
                return;
            }

            if (_victimGhost == null && victimGhostPrefab != null)
            {
                _victimGhost = Instantiate(victimGhostPrefab, transform);
                _victimGhost.name = "KillcamVictimGhost";
            }

            if (_victimGhost != null)
            {
                if (!_victimGhost.activeSelf) _victimGhost.SetActive(true);
                _victimGhost.transform.SetPositionAndRotation(
                    NetClient.WebToUnityPosition(vp.X, vp.Y, vp.Z),
                    NetClient.WebToUnityRotation(vp.RotY));
            }
        }

        private void DestroyVictimGhost()
        {
            if (_victimGhost == null) return;
            if (Application.isPlaying) Destroy(_victimGhost);
            else DestroyImmediate(_victimGhost);
            _victimGhost = null;
        }

        private void HandleNetShot(ShotMessage m)
        {
            HandleShot(m, Time.realtimeSinceStartupAsDouble);
        }

        private void HandleShot(ShotMessage m, double nowSec)
        {
            if (m == null || m.o == null || m.o.Length < 3) return;
            _buffer.RecordShot(m.id ?? "", m.w ?? "", m.o, m.e, (m.s ?? 0) != 0, nowSec);
        }

        private void HandleRoomReady(Colyseus.Room<IslandState> room)
        {
            _buffer.Clear();
            _vehicleKindOf.Clear();
            StopKillcam();
            _wasAlive = true;
            _pendingAt = 0.0;
            _seenN = 0;
            if (room?.State != null)
            {
                string myId = CommsUtils.ResolveLocalId(netClient, room.State, _manualMyId);
                InitSeenFeed(room.State, myId);
            }
        }

        private void HandleRoomLeft(int code)
        {
            _buffer.Clear();
            StopKillcam();
            _wasAlive = true;
            _pendingAt = 0.0;
            _seenN = 0;
        }

        private void InitSeenFeed(IslandState state, string myId)
        {
            if (state?.feed == null || string.IsNullOrEmpty(myId)) return;
            foreach (KillState k in state.feed)
            {
                if (k != null && k.victim == myId && k.n > _seenN) _seenN = k.n;
            }
        }
    }
}
