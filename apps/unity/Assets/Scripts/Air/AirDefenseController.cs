using System;
using System.Collections.Generic;
using TenTides.Core;
using TenTides.Core.Air;
using TenTides.Core.Protocol;
using TenTides.Core.Vehicles;
using TenTides.Input;
using TenTides.Net;
using TenTides.Net.Schema;
using TenTides.Player;
using UnityEngine;

namespace TenTides.AirView
{
    public struct AaControlInput
    {
        public bool AimLockHeld;
        public bool FirePressed;
        public bool EnterExitPressed;
        public bool Typing;
    }

    /// <summary>
    /// Điều khiển phòng không AA (IGLA vác vai theo AirDefense.tsx và ụ AA nếu có trong state):
    /// chọn mục tiêu bằng AirClient.PickTarget, cộng dồn khoá bằng MissileMath.AdvanceLock,
    /// gửi AaLockMessage mỗi 200 ms qua MessageValidator, cập nhật vòng khoá HUD AA.
    /// </summary>
    [DefaultExecutionOrder(46)]
    public sealed class AirDefenseController : MonoBehaviour
    {
        public const double LockSendIntervalMs = 200.0;

        [Header("References")]
        [SerializeField] private NetClient netClient;
        [SerializeField] private PlayerMotor playerMotor;
        [SerializeField] private LookController lookController;
        [SerializeField] private AirWorld airWorld;
        [SerializeField] private AirHudController hudController;
        [SerializeField] private Camera mainCamera;

        private AirInput _input;
        private bool _ownsInput;
        private readonly List<AirVehicle> _heliBuffer = new List<AirVehicle>(8);

        private LockState _lock;
        private double _nextSendMs;
        private string _activeAaVid = "";
        private double _aaTurret;
        private double _aaPitch;
        private float _aimSendTimer;
        private string _lastAimKey = "";

        private bool _hasScriptedInput;
        private AaControlInput _scriptedInput;

        public LockState CurrentLock => _lock;
        public string LockedTargetId => _lock != null ? _lock.Vid : "";
        public double LockProgress => AirClient.LockProgress(_lock);
        public bool IsInAaEmplacement => !string.IsNullOrEmpty(_activeAaVid);

        public event Action<string, string> OnOutboundMessageValidated;

        private void Awake()
        {
            if (netClient == null) netClient = FindFirstObjectByType<NetClient>();
            if (playerMotor == null) playerMotor = FindFirstObjectByType<PlayerMotor>();
            if (lookController == null) lookController = playerMotor != null ? playerMotor.LookController : FindFirstObjectByType<LookController>();
            if (airWorld == null) airWorld = FindFirstObjectByType<AirWorld>();
            if (hudController == null) hudController = FindFirstObjectByType<AirHudController>();
            if (mainCamera == null) mainCamera = Camera.main;
        }

        private void OnEnable()
        {
            EnsureInput();
            _input.AaMap.Enable();
        }

        private void OnDisable()
        {
            if (_ownsInput && _input != null) _input.AaMap.Disable();
            ExitAaEmplacement();
            _lock = null;
            hudController?.SetAaSnapshot(default);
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

        public void SetInput(AirInput sharedInput)
        {
            if (sharedInput == null) return;
            if (_ownsInput && _input != null) _input.Dispose();
            _input = sharedInput;
            _ownsInput = false;
            _input.AaMap.Enable();
        }

        public void SetReferences(NetClient net, PlayerMotor motor, LookController look, AirWorld world, AirHudController hud = null, Camera cam = null)
        {
            netClient = net;
            playerMotor = motor;
            lookController = look;
            airWorld = world;
            hudController = hud;
            mainCamera = cam;
        }

        public void SetScriptedInput(in AaControlInput input)
        {
            _hasScriptedInput = true;
            _scriptedInput = input;
        }

        public void ClearScriptedInput()
        {
            _hasScriptedInput = false;
            _scriptedInput = default;
        }

        private void Update()
        {
            IslandState state = netClient?.Room?.State;
            PlayerState me = null;
            bool hasMe = netClient != null && netClient.TryGetMyServerPlayer(out me) && me != null;
            if (state == null || !hasMe)
            {
                _lock = null;
                ExitAaEmplacement();
                hudController?.SetAaSnapshot(default);
                return;
            }

            AaControlInput input = ReadControlInput();
            GetCameraRayWeb(me, out V3 camWeb, out V3 fwdWeb);
            StepLockFrame(state, netClient.MyPlayerId, me, in input, camWeb, fwdWeb, Time.deltaTime, Time.realtimeSinceStartupAsDouble * 1000.0);
        }

        public void StepLockFrame(
            IslandState state,
            string myId,
            PlayerState me,
            in AaControlInput input,
            in V3 camPosWeb,
            in V3 camFwdWeb,
            float rawDt,
            double nowMs)
        {
            float dt = Mathf.Min(rawDt > 0f ? rawDt : (1f / 60f), 0.05f);
            string vid = (me != null && me.alive && !string.IsNullOrEmpty(me.vehicle)) ? me.vehicle : "";
            VehicleState aaVeh = (!string.IsNullOrEmpty(vid) && state?.vehicles != null && state.vehicles.TryGetValue(vid, out VehicleState fv)) ? fv : null;
            bool inAaEmplacement = aaVeh != null && aaVeh.hp > 0 && AirUtils.IsAaKind(aaVeh.kind);

            if (inAaEmplacement)
            {
                if (_activeAaVid != vid)
                {
                    _activeAaVid = vid;
                    _aaTurret = aaVeh.turret;
                    _aaPitch = aaVeh.pitch;
                }
                if (playerMotor != null) playerMotor.InVehicle = true;
                if (input.ExitPressedOrEnter(input.EnterExitPressed) && !input.Typing)
                {
                    SendExitVehicle();
                }

                double wantYaw = Math.Atan2(camFwdWeb.X, camFwdWeb.Z);
                double wantPitch = Math.Clamp(Math.Asin(Math.Clamp(camFwdWeb.Y, -1.0, 1.0)), -0.35, 1.2);
                double turn = 3.2 * dt;
                _aaTurret += Math.Clamp(AirUtils.WrapAngle(wantYaw - _aaTurret), -turn, turn);
                _aaPitch += Math.Clamp(wantPitch - _aaPitch, -turn, turn);

                airWorld?.SetLocalOverride(vid, new HeliPose(aaVeh.x, aaVeh.y, aaVeh.z, aaVeh.rotY, 0, 0), _aaTurret, _aaPitch, 0, true);

                _aimSendTimer += dt;
                if (_aimSendTimer >= 0.1f)
                {
                    _aimSendTimer -= 0.1f;
                    string key = FormattableString.Invariant($"{_aaTurret:F2},{_aaPitch:F2}");
                    if (key != _lastAimKey)
                    {
                        _lastAimKey = key;
                        TrySendVehicleAim(_aaTurret, _aaPitch);
                    }
                }
            }
            else
            {
                ExitAaEmplacement();
                if (string.IsNullOrEmpty(vid) && input.EnterExitPressed && !input.Typing && !(playerMotor != null && playerMotor.WoundKeyBusy))
                {
                    string nearAa = FindNearestEnterableAa(state, me);
                    if (!string.IsNullOrEmpty(nearAa)) SendEnterVehicle();
                }
            }

            bool holdingIgla = me != null && me.alive && string.IsNullOrEmpty(me.vehicle) && AirUtils.GetHeldWeaponId(me) == "igla";
            bool activeAa = holdingIgla || inAaEmplacement;

            if (!activeAa || !input.AimLockHeld || input.Typing || state == null || state.phase != "battle")
            {
                _lock = null;
                hudController?.SetAaSnapshot(new AaHudSnapshot
                {
                    Active = activeAa,
                    HasTarget = false,
                    OnScreen = false,
                    ScreenX = 0.5f,
                    ScreenY = 0.5f,
                    Progress = 0f,
                    Locked = false,
                });
                return;
            }

            VehicleMap map = airWorld != null ? airWorld.CurrentVehicleMap : AirUtils.BuildVehicleMap(null);
            CollectHelis(state);
            bool solo = state.battleMode == "solo";
            string myTeam = me.team ?? "";
            string best = AirClient.PickTarget(map, camPosWeb, camFwdWeb, _heliBuffer, solo, myTeam);

            if (string.IsNullOrEmpty(best))
            {
                _lock = null;
                hudController?.SetAaSnapshot(new AaHudSnapshot
                {
                    Active = true,
                    HasTarget = false,
                    OnScreen = false,
                    ScreenX = 0.5f,
                    ScreenY = 0.5f,
                    Progress = 0f,
                    Locked = false,
                });
                return;
            }

            _lock = MissileMath.AdvanceLock(_lock, best, nowMs);
            if (nowMs >= _nextSendMs)
            {
                _nextSendMs = nowMs + LockSendIntervalMs;
                TrySendAaLock(best);
            }

            bool locked = AirClient.LockedNow(_lock, nowMs);
            float progress = (float)AirClient.LockProgress(_lock);
            bool onScreen = false;
            float sx = 0.5f;
            float sy = 0.5f;

            if (state.vehicles != null && state.vehicles.TryGetValue(best, out VehicleState tv) && tv != null)
            {
                ProjectTarget(tv.x, tv.y + (tv.kind == "jet" ? 1.0 : 1.2), tv.z, out onScreen, out sx, out sy);
            }

            hudController?.SetAaSnapshot(new AaHudSnapshot
            {
                Active = true,
                HasTarget = true,
                OnScreen = onScreen,
                ScreenX = sx,
                ScreenY = sy,
                Progress = progress,
                Locked = locked,
            });
        }

        public bool TrySendAaLock(string vid)
        {
            var msg = new AaLockMessage { vid = vid ?? "" };
            return ValidateAndSend(MessageNames.AaLock, MessageValidator.Validate(msg), msg.ToWire());
        }

        public bool TrySendVehicleAim(double turret, double pitch)
        {
            var msg = new VehicleAimMessage
            {
                turret = turret,
                pitch = Math.Clamp(pitch, -1.0, 1.6),
            };
            return ValidateAndSend(MessageNames.VehicleAim, MessageValidator.Validate(msg), msg.ToWire());
        }

        public void SendEnterVehicle()
        {
            OnOutboundMessageValidated?.Invoke(MessageNames.VehicleEnter, "");
            if (netClient != null && netClient.IsConnected) _ = netClient.Room.Send(MessageNames.VehicleEnter);
        }

        public void SendExitVehicle()
        {
            OnOutboundMessageValidated?.Invoke(MessageNames.VehicleExit, "");
            if (netClient != null && netClient.IsConnected) _ = netClient.Room.Send(MessageNames.VehicleExit);
        }

        private bool ValidateAndSend(string msgName, string validationErr, Dictionary<string, object> wire)
        {
            if (validationErr != null)
            {
                Debug.LogError($"[AirDefense] Invalid '{msgName}' blocked: {validationErr}");
                return false;
            }
            OnOutboundMessageValidated?.Invoke(msgName, msgName);
            if (netClient != null && netClient.IsConnected)
            {
                _ = netClient.Room.Send(msgName, wire);
            }
            return true;
        }

        private void CollectHelis(IslandState state)
        {
            _heliBuffer.Clear();
            if (state?.vehicles == null) return;
            foreach (KeyValuePair<string, VehicleState> kv in state.vehicles)
            {
                VehicleState v = kv.Value;
                if (v == null || (v.kind != "heli" && v.kind != "jet")) continue;
                _heliBuffer.Add(new AirVehicle(kv.Key, v.hp)
                {
                    Team = v.team ?? "",
                    Kind = v.kind,
                    Driver = v.driver ?? "",
                    X = v.x,
                    Y = v.y,
                    Z = v.z,
                    RotY = v.rotY,
                    Tilt = v.tilt,
                    Roll = v.roll,
                    Alert = v.alert,
                });
            }
        }

        private string FindNearestEnterableAa(IslandState state, PlayerState me)
        {
            if (state?.vehicles == null || me == null || !me.alive || state.phase == "lobby") return "";
            string best = "";
            double bestDist = double.PositiveInfinity;
            bool solo = state.battleMode == "solo";
            string myTeam = me.team ?? "";

            foreach (var kv in state.vehicles)
            {
                VehicleState v = kv.Value;
                if (v == null || v.hp <= 0 || !AirUtils.IsAaKind(v.kind)) continue;
                double d = JsMath.Hypot(v.x - me.x, v.z - me.z);
                if (d > bestDist || d > AirGeometry.AaEmplacementSpec.Enter || Math.Abs(v.y - me.y) > 4.0) continue;
                bool hasDriver = !string.IsNullOrEmpty(v.driver);
                if (hasDriver) continue;
                if (!solo && !string.IsNullOrEmpty(v.team) && !string.IsNullOrEmpty(myTeam) && v.team != myTeam) continue;
                bestDist = d;
                best = kv.Key;
            }
            return best;
        }

        private void GetCameraRayWeb(PlayerState me, out V3 camWeb, out V3 fwdWeb)
        {
            if (mainCamera != null)
            {
                Vector3 p = mainCamera.transform.position;
                Vector3 f = mainCamera.transform.forward.normalized;
                camWeb = new V3(-p.x, p.y, p.z);
                fwdWeb = new V3(-f.x, f.y, f.z);
                return;
            }

            double yaw = me != null ? me.rotY : 0.0;
            camWeb = me != null ? new V3(me.x, me.y + 1.55, me.z) : new V3(0, 1.55, 0);
            fwdWeb = new V3(Math.Sin(yaw), 0.2, Math.Cos(yaw));
        }

        private void ProjectTarget(double wx, double wy, double wz, out bool onScreen, out float sx, out float sy)
        {
            if (mainCamera == null)
            {
                onScreen = true;
                sx = 0.5f;
                sy = 0.5f;
                return;
            }
            Vector3 vp = mainCamera.WorldToViewportPoint(NetClient.WebToUnityPosition(wx, wy, wz));
            onScreen = vp.z > 0f;
            sx = vp.x;
            sy = 1f - vp.y;
        }

        private void ExitAaEmplacement()
        {
            if (string.IsNullOrEmpty(_activeAaVid)) return;
            _activeAaVid = "";
            if (playerMotor != null) playerMotor.InVehicle = false;
            airWorld?.ClearLocalOverride();
        }

        public AaControlInput ReadControlInput()
        {
            if (_hasScriptedInput) return _scriptedInput;
            EnsureInput();
            bool aimHeld = _input.AaAimLock.IsPressed() || (playerMotor != null && playerMotor.IsAiming);
            return new AaControlInput
            {
                AimLockHeld = aimHeld,
                FirePressed = _input.AaFire.WasPressedThisFrame(),
                EnterExitPressed = _input.AaEnterExit.WasPressedThisFrame(),
                Typing = false,
            };
        }

        private void EnsureInput()
        {
            if (_input == null)
            {
                _input = new AirInput();
                _ownsInput = true;
            }
        }
    }

    internal static class AaInputExt
    {
        public static bool ExitPressedOrEnter(this AaControlInput _, bool pressed) => pressed;
    }
}
