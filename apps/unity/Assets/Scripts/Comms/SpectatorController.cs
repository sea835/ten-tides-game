using System;
using System.Collections.Generic;
using TenTides.CameraSystem;
using TenTides.Core;
using TenTides.Core.Comms;
using TenTides.Input;
using TenTides.Map;
using TenTides.Net;
using TenTides.Net.Schema;
using TenTides.Settings;
using TenTides.Weapons;
using UnityEngine;

namespace TenTides.CommsView
{
    public struct SpectateControlInput
    {
        public bool NextPressed;
        public bool PrevPressed;
        public bool FreeCamTogglePressed;
        public Vector2 FlyMove;
        public bool FlyFast;
        public Vector2 LookDelta;
        public bool BlockedByUi;
    }

    /// <summary>
    /// Xem trận sau khi chết (khi Killcam đã xong, ở chế độ Solo/Squad theo Core Spectate):
    /// Q/E hoặc chuột trái/phải xoay vòng đồng đội (hoặc người còn sống nếu hết đồng đội),
    /// Space bật camera tự do (WASD + Shift + chuột, kẹp biên bản đồ và mặt đất) cho đến khi hồi sinh.
    /// </summary>
    [DefaultExecutionOrder(65)]
    public sealed class SpectatorController : MonoBehaviour
    {
        private const float FollowDistance = 3.6f;
        private const float FollowHeight = 1.65f;
        private const float MinPitchDeg = -75f;
        private const float MaxPitchDeg = 75f;

        [Header("References")]
        [SerializeField] private NetClient netClient;
        [SerializeField] private RoomMapLoader roomMapLoader;
        [SerializeField] private KillcamController killcamController;
        [SerializeField] private CommsController commsController;
        [SerializeField] private WeaponDatabase weaponDatabase;
        [SerializeField] private Camera mainCamera;
        [SerializeField] private CameraDirector cameraDirector;

        private CommsInput _input;
        private bool _ownsInput;
        private readonly List<CommsPlayer> _commsPlayers = new List<CommsPlayer>(64);

        private bool _isWatching;
        private bool _freeCam;
        private bool _everAlive;
        private string _spectatingId;
        private float _unityYawDeg;
        private float _unityPitchDeg = 12f;
        private V3 _freeCamPosWeb;
        private V3 _camWeb;
        private V3 _camLookWeb;
        private bool _hasLastCamera;
        private Vector3 _lastCameraUnityPos;
        private Vector3 _lastLookUnityPos;
        private SpectatorHudSnapshot _hudSnapshot;

        private IslandState _manualState;
        private string _manualMyId;
        private bool _hasScriptedInput;
        private SpectateControlInput _scriptedInput;

        public bool IsWatching => _isWatching;
        public bool FreeCam => _freeCam;
        public bool EverAlive => _everAlive;
        public string SpectatingId => _spectatingId;
        public Vector3 CurrentCameraUnityPos => _lastCameraUnityPos;
        public Vector3 CurrentLookUnityPos => _lastLookUnityPos;
        public V3 FreeCamWebPos => _freeCamPosWeb;
        public SpectatorHudSnapshot CurrentHudSnapshot => _hudSnapshot;

        private void Awake()
        {
            if (netClient == null) netClient = FindFirstObjectByType<NetClient>();
            if (roomMapLoader == null) roomMapLoader = FindFirstObjectByType<RoomMapLoader>();
            if (killcamController == null) killcamController = GetComponent<KillcamController>() ?? FindFirstObjectByType<KillcamController>();
            if (commsController == null) commsController = GetComponent<CommsController>() ?? FindFirstObjectByType<CommsController>();
            if (mainCamera == null) mainCamera = Camera.main;
            if (cameraDirector == null) cameraDirector = CameraDirector.ResolveInstance();
        }

        public void SetReferences(
            NetClient net,
            RoomMapLoader loader,
            KillcamController killcam = null,
            CommsController comms = null,
            WeaponDatabase db = null,
            Camera cam = null)
        {
            netClient = net;
            roomMapLoader = loader;
            killcamController = killcam;
            commsController = comms;
            if (db != null) weaponDatabase = db;
            if (cam != null) mainCamera = cam;
        }

        public void SetManualContext(IslandState state, string myId)
        {
            _manualState = state;
            _manualMyId = myId;
        }

        public void SetScriptedInput(in SpectateControlInput input)
        {
            _scriptedInput = input;
            _hasScriptedInput = true;
        }

        public void ClearScriptedInput()
        {
            _hasScriptedInput = false;
            _scriptedInput = default;
        }

        public void ResetState()
        {
            _isWatching = false;
            _freeCam = false;
            _everAlive = false;
            _spectatingId = null;
            _hasLastCamera = false;
            _hudSnapshot = default;
            (cameraDirector ?? CameraDirector.ResolveInstance())?.ClearMode(CameraMode.Spectator);
        }

        private void OnEnable()
        {
            EnsureInput();
            _input.EnableSpectate();
            if (netClient != null)
            {
                netClient.OnRoomReady += HandleRoomChanged;
                netClient.OnRoomLeft += HandleRoomLeft;
            }
        }

        private void OnDisable()
        {
            if (_ownsInput && _input != null)
            {
                _input.DisableSpectate();
            }
            if (netClient != null)
            {
                netClient.OnRoomReady -= HandleRoomChanged;
                netClient.OnRoomLeft -= HandleRoomLeft;
            }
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
            IslandState state = netClient?.Room?.State ?? _manualState;
            if (state == null) return;
            string myId = CommsUtils.ResolveLocalId(netClient, state, _manualMyId);
            bool killcamActive = killcamController != null && killcamController.IsActive;
            SpectateControlInput input = _hasScriptedInput ? _scriptedInput : ReadInput();
            Camera cam = mainCamera != null ? mainCamera : Camera.main;
            StepFrame(state, myId, Time.deltaTime, cam, killcamActive, in input);
        }

        private void LateUpdate()
        {
            if (!_isWatching || !_hasLastCamera) return;
            CameraDirector dir = cameraDirector ?? CameraDirector.ResolveInstance();
            if (dir != null)
            {
                dir.SetRig(CameraMode.Spectator, new CameraRigPose
                {
                    Position = _lastCameraUnityPos,
                    LookAt = _lastLookUnityPos,
                    FollowPivot = _lastLookUnityPos,
                    FovDeg = GameSettings.Current.fov,
                    ZoomFactor = 1f,
                    Deocclude = !_freeCam,
                    DeoccludeMinDistance = 0.5f,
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
        /// Thực thi một khung Spectator theo Core Spectate.Watching / Cycle / FreeCamStep.
        /// Có thể gọi trực tiếp trong EditMode test.
        /// </summary>
        public void StepFrame(
            IslandState state,
            string myId,
            float dt,
            Camera cam,
            bool killcamActive,
            in SpectateControlInput input,
            Func<double, double, double> overrideHeightAt = null,
            double? overrideMapHalf = null)
        {
            if (state == null)
            {
                ClearWatching();
                return;
            }

            PlayerState me = null;
            bool exists = state.players != null && !string.IsNullOrEmpty(myId) && state.players.TryGetValue(myId, out me) && me != null;

            if (exists && me.alive)
            {
                _everAlive = true;
                _freeCam = false;
                _spectatingId = null;
                ClearWatching();
                return;
            }

            bool watching = Spectate.Watching(exists, exists && me.alive, state.battleMode ?? "", state.phase ?? "");
            if (!watching || killcamActive)
            {
                ClearWatching();
                return;
            }

            _isWatching = true;
            BuildCommsPlayers(state);

            if (!input.BlockedByUi)
            {
                float sens = LookController.WebMouseSensitivityDeg * GameSettings.ComputeSensitivityScale(GameSettings.Current, 1f);
                float invertSign = GameSettings.Current.invertY ? 1f : -1f;
                if (Mathf.Abs(input.LookDelta.x) <= LookController.MaxMouseDeltaSpikePx
                    && Mathf.Abs(input.LookDelta.y) <= LookController.MaxMouseDeltaSpikePx)
                {
                    _unityYawDeg += input.LookDelta.x * sens;
                    _unityPitchDeg = Mathf.Clamp(_unityPitchDeg + input.LookDelta.y * sens * invertSign, MinPitchDeg, MaxPitchDeg);
                }

                if (input.FreeCamTogglePressed)
                {
                    _freeCam = !_freeCam;
                    if (_freeCam)
                    {
                        V3 startFrom = cam != null ? CommsUtils.UnityToWebV3(cam.transform.position) : _camWeb;
                        _freeCamPosWeb = Spectate.FlyStart(startFrom);
                    }
                }

                if (input.NextPressed)
                {
                    _spectatingId = Spectate.Cycle(_commsPlayers, myId, _spectatingId, +1);
                    _freeCam = false;
                }
                else if (input.PrevPressed)
                {
                    _spectatingId = Spectate.Cycle(_commsPlayers, myId, _spectatingId, -1);
                    _freeCam = false;
                }
            }

            // Đảm bảo luôn bám một người còn sống nếu chưa có hoặc người đó vừa gục.
            if (!_freeCam && !IsPlayerAlive(state, _spectatingId))
            {
                _spectatingId = Spectate.Cycle(_commsPlayers, myId, _spectatingId, +1);
            }

            var heightAt = overrideHeightAt ?? CommsUtils.BuildHeightLookup(roomMapLoader);
            double half = overrideMapHalf ?? CommsUtils.ResolveMapHalf(roomMapLoader);

            if (_freeCam)
            {
                CommsUtils.UnityLookToWebSpectateAngles(_unityYawDeg, _unityPitchDeg, out double yawRad, out double pitchRad);
                bool fwd = input.FlyMove.y > 0.2f;
                bool back = input.FlyMove.y < -0.2f;
                bool right = input.FlyMove.x > 0.2f;
                bool left = input.FlyMove.x < -0.2f;
                (_freeCamPosWeb, _camLookWeb) = Spectate.FreeCamStep(
                    _freeCamPosWeb,
                    yawRad,
                    pitchRad,
                    fwd,
                    back,
                    right,
                    left,
                    input.FlyFast,
                    dt,
                    half,
                    heightAt);
                _camWeb = _freeCamPosWeb;
                ApplyCamera(cam);
            }
            else if (!string.IsNullOrEmpty(_spectatingId) && state.players.TryGetValue(_spectatingId, out PlayerState target) && target != null)
            {
                double tx = target.x;
                double ty = target.y;
                double tz = target.z;
                if (netClient != null && netClient.TrySamplePlayer(_spectatingId, out NetPose pose))
                {
                    tx = pose.x;
                    ty = pose.y;
                    tz = pose.z;
                }

                Vector3 targetUnity = NetClient.WebToUnityPosition(tx, ty + FollowHeight, tz);
                Quaternion orbitRot = Quaternion.Euler(_unityPitchDeg, _unityYawDeg, 0f);
                Vector3 camUnity = targetUnity - (orbitRot * Vector3.forward) * FollowDistance;
                V3 camWeb = CommsUtils.UnityToWebV3(camUnity);
                double ground = heightAt(camWeb.X, camWeb.Z);
                if (camWeb.Y < ground + 0.6)
                {
                    camWeb = new V3(camWeb.X, ground + 0.6, camWeb.Z);
                }
                _camWeb = camWeb;
                _camLookWeb = new V3(tx, ty + FollowHeight, tz);
                ApplyCamera(cam);
            }

            UpdateHudSnapshot(state);
        }

        private void ApplyCamera(Camera cam)
        {
            _lastCameraUnityPos = NetClient.WebToUnityPosition(_camWeb.X, _camWeb.Y, _camWeb.Z);
            _lastLookUnityPos = NetClient.WebToUnityPosition(_camLookWeb.X, _camLookWeb.Y, _camLookWeb.Z);
            _hasLastCamera = true;
            if (cam != null && (cameraDirector ?? CameraDirector.ResolveInstance()) == null)
            {
                cam.transform.position = _lastCameraUnityPos;
                cam.transform.LookAt(_lastLookUnityPos);
            }
        }

        private void UpdateHudSnapshot(IslandState state)
        {
            PlayerState target = null;
            if (!_freeCam && !string.IsNullOrEmpty(_spectatingId) && state.players != null)
            {
                state.players.TryGetValue(_spectatingId, out target);
            }

            WeaponTables tables = weaponDatabase != null ? weaponDatabase.Tables : CommsUtils.DefaultTables;
            _hudSnapshot = new SpectatorHudSnapshot
            {
                Active = true,
                FreeCam = _freeCam,
                EverAlive = _everAlive,
                SquadMode = state.battleMode == "squad",
                TargetName = target != null ? (target.name ?? _spectatingId) : "",
                Hp = target != null ? Mathf.Max(0, target.hp) : 0f,
                MaxHp = target != null && target.maxHp > 0 ? target.maxHp : 100f,
                WeaponLabel = target != null ? CommsUtils.ActiveWeaponLabel(target, tables) : "",
                ArmorLevel = target?.kit != null ? target.kit.armor : 0,
                HelmetLevel = target?.kit != null ? target.kit.helmet : 0,
            };
        }

        private void ClearWatching()
        {
            _isWatching = false;
            _hasLastCamera = false;
            _hudSnapshot = default;
            (cameraDirector ?? CameraDirector.ResolveInstance())?.ClearMode(CameraMode.Spectator);
        }

        private void BuildCommsPlayers(IslandState state)
        {
            _commsPlayers.Clear();
            if (state?.players == null) return;
            foreach (KeyValuePair<string, PlayerState> kv in state.players)
            {
                PlayerState p = kv.Value;
                if (p == null) continue;
                _commsPlayers.Add(new CommsPlayer
                {
                    Id = kv.Key,
                    Name = p.name ?? "",
                    Team = p.team ?? "",
                    Role = p.role ?? "",
                    Vehicle = p.vehicle ?? "",
                    Bot = p.bot,
                    Alive = p.alive,
                    Prone = p.prone,
                    Crouch = p.crouching,
                    X = p.x,
                    Y = p.y,
                    Z = p.z,
                });
            }
        }

        private static bool IsPlayerAlive(IslandState state, string id)
        {
            return !string.IsNullOrEmpty(id)
                && state?.players != null
                && state.players.TryGetValue(id, out PlayerState p)
                && p != null
                && p.alive;
        }

        private void HandleRoomChanged(Colyseus.Room<IslandState> room) => ResetState();
        private void HandleRoomLeft(int code) => ResetState();

        private SpectateControlInput ReadInput()
        {
            EnsureInput();
            bool blocked = commsController != null && (commsController.IsChatOpen || commsController.IsRadioWheelOpen || commsController.IsPingWheelOpen);
            return new SpectateControlInput
            {
                NextPressed = _input.NextTarget.WasPressedThisFrame(),
                PrevPressed = _input.PrevTarget.WasPressedThisFrame(),
                FreeCamTogglePressed = _input.FreeCamToggle.WasPressedThisFrame(),
                FlyMove = _input.FlyMove.ReadValue<Vector2>(),
                FlyFast = _input.FlyFast.IsPressed(),
                LookDelta = _input.SpectateLook.ReadValue<Vector2>(),
                BlockedByUi = blocked,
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
