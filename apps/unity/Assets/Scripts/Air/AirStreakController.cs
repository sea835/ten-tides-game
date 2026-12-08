using System;
using System.Collections.Generic;
using Colyseus;
using TenTides.Core;
using TenTides.Core.Air;
using TenTides.Core.Protocol;
using TenTides.Net;
using TenTides.Net.Schema;
using TenTides.Player;
using UnityEngine;

namespace TenTides.AirView
{
    public struct AirStreakControlInput
    {
        public bool ToggleMenuPressed;
        public bool Call1Pressed;
        public bool Call2Pressed;
        public bool Call3Pressed;
        public bool CancelPressed;
        public bool HoldFire;
        public bool Typing;
    }

    /// <summary>
    /// Điều khiển killstreak trên không: UAV trinh sát, mưa pháo kích, thùng tiếp tế siêu cấp (StreakMessage),
    /// dẫn đường tên lửa TOW bằng dây (TowSteerMessage 16.7 Hz), nhận StreakFxMessage và PointsMessage.
    /// </summary>
    public sealed class AirStreakController : MonoBehaviour
    {
        public const double TowSteerIntervalMs = 60.0;
        public const int UavCost = 500;
        public const int ArtilleryCost = 1200;
        public const int AirdropCost = 2000;

        [Header("References")]
        [SerializeField] private NetClient netClient;
        [SerializeField] private PlayerMotor playerMotor;
        [SerializeField] private AirHudController hudController;
        [SerializeField] private Camera mainCamera;

        private AirInput _input;
        private bool _ownsInput;
        private Room<IslandState> _boundRoom;
        private Action _offStreakFx;
        private Action _offPoints;

        private bool _menuOpen;
        private double _towLaunchMs = -1e9;
        private double _nextTowSteerMs;
        private string _alertText = "";
        private bool _alertBad;
        private double _alertUntilMs;

        private bool _hasScriptedInput;
        private AirStreakControlInput _scriptedInput;

        public bool IsMenuOpen => _menuOpen;
        public string ActiveAlertText => _alertText;
        public event Action<string, string> OnOutboundMessageValidated;

        private void Awake()
        {
            if (netClient == null) netClient = FindFirstObjectByType<NetClient>();
            if (playerMotor == null) playerMotor = FindFirstObjectByType<PlayerMotor>();
            if (hudController == null) hudController = FindFirstObjectByType<AirHudController>();
            if (mainCamera == null) mainCamera = Camera.main;
        }

        private void OnEnable()
        {
            EnsureInput();
            _input.StreakMap.Enable();
            if (netClient != null)
            {
                netClient.OnRoomReady += HandleRoomReady;
                netClient.OnRoomLeft += HandleRoomLeft;
                if (netClient.Room != null) BindRoom(netClient.Room);
            }
            if (playerMotor != null) playerMotor.OnFired += HandleLocalWeaponFired;
        }

        private void OnDisable()
        {
            if (_ownsInput && _input != null) _input.StreakMap.Disable();
            if (netClient != null)
            {
                netClient.OnRoomReady -= HandleRoomReady;
                netClient.OnRoomLeft -= HandleRoomLeft;
            }
            if (playerMotor != null) playerMotor.OnFired -= HandleLocalWeaponFired;
            UnbindRoom();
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
            _input.StreakMap.Enable();
        }

        public void SetReferences(NetClient net, PlayerMotor motor, AirHudController hud = null, Camera cam = null)
        {
            netClient = net;
            playerMotor = motor;
            hudController = hud;
            mainCamera = cam;
        }

        public void SetScriptedInput(in AirStreakControlInput input)
        {
            _hasScriptedInput = true;
            _scriptedInput = input;
        }

        public void ClearScriptedInput()
        {
            _hasScriptedInput = false;
            _scriptedInput = default;
        }

        public void NotifyTowLaunched(double nowMs)
        {
            _towLaunchMs = nowMs;
        }

        private void Update()
        {
            IslandState state = netClient?.Room?.State;
            PlayerState me = null;
            bool hasMe = netClient != null && netClient.TryGetMyServerPlayer(out me) && me != null;
            if (state == null || !hasMe)
            {
                _menuOpen = false;
                hudController?.SetStreakSnapshot(default);
                return;
            }

            AirStreakControlInput input = ReadControlInput();
            GetCameraRayWeb(me, out V3 eyeWeb, out V3 dirWeb);
            StepFrame(state, netClient.MyPlayerId, me, in input, eyeWeb, dirWeb, Time.realtimeSinceStartupAsDouble * 1000.0);
        }

        public void StepFrame(
            IslandState state,
            string myId,
            PlayerState me,
            in AirStreakControlInput input,
            in V3 eyeWeb,
            in V3 dirWeb,
            double nowMs)
        {
            bool enabled = state != null && (state.battleMode == "war" || state.battleMode == "squad");
            if (!enabled || state.phase != "battle" || me == null || !me.alive)
            {
                _menuOpen = false;
                hudController?.SetStreakSnapshot(new AirStreakHudSnapshot { Enabled = enabled });
                return;
            }

            if (!input.Typing)
            {
                if (input.ToggleMenuPressed) _menuOpen = !_menuOpen;
                else if (input.CancelPressed && _menuOpen) _menuOpen = false;

                if (_menuOpen)
                {
                    if (input.Call1Pressed)
                    {
                        _menuOpen = false;
                        TrySendStreakUav();
                    }
                    else if (input.Call2Pressed)
                    {
                        _menuOpen = false;
                        double tx = me.x + dirWeb.X * 60.0;
                        double tz = me.z + dirWeb.Z * 60.0;
                        TrySendStreakArtillery(tx, tz);
                    }
                    else if (input.Call3Pressed)
                    {
                        _menuOpen = false;
                        double tx = me.x + dirWeb.X * 25.0;
                        double tz = me.z + dirWeb.Z * 25.0;
                        TrySendStreakAirdrop(tx, tz, StreakMessage.PickValues.Tow);
                    }
                }
            }

            // Dẫn đường TOW khi đang cầm TOW, còn bay trong TowSpec.Life, và giữ chuột trái.
            bool towFlying = _towLaunchMs > 0.0 && nowMs - _towLaunchMs < TowSpec.Life * 1000.0 + 200.0;
            if (towFlying && input.HoldFire && string.IsNullOrEmpty(me.vehicle) && AirUtils.GetHeldWeaponId(me) == "tow" && nowMs >= _nextTowSteerMs)
            {
                _nextTowSteerMs = nowMs + TowSteerIntervalMs;
                TrySendTowSteer(eyeWeb, dirWeb);
            }

            if (nowMs > _alertUntilMs)
            {
                _alertText = "";
            }

            int tp = me.gear != null ? me.gear.tp : 0;
            int uavSec = GetMyTeamUavSeconds(state, myId);
            hudController?.SetStreakSnapshot(new AirStreakHudSnapshot
            {
                Enabled = true,
                TacticalPoints = tp,
                UavSecondsLeft = uavSec,
                MenuOpen = _menuOpen,
                AlertText = _alertText,
                AlertBad = _alertBad,
            });
        }

        public void HandleStreakFx(StreakFxMessage msg, IslandState state, string myId, double nowMs)
        {
            if (msg == null) return;
            string mySide = AirUtils.SideOf(state, myId);
            bool mine = msg.team == mySide;
            if (msg.kind == StreakFxMessage.KindValues.Uav)
            {
                _alertBad = !mine;
                _alertText = mine
                    ? $"UAV của {msg.name}: thấy địch trên bản đồ {UavSpec.Seconds:F0}s"
                    : "Địch đã phóng UAV — vị trí của bạn bị lộ!";
                _alertUntilMs = nowMs + 4500.0;
            }
            else if (msg.kind == StreakFxMessage.KindValues.Artillery)
            {
                _alertBad = !mine;
                _alertText = mine
                    ? $"Mưa pháo của {msg.name} sắp rơi"
                    : "CẢNH BÁO PHÁO KÍCH!";
                _alertUntilMs = nowMs + 4500.0;
            }
            else if (msg.kind == StreakFxMessage.KindValues.Airdrop)
            {
                _alertBad = !mine;
                _alertText = mine
                    ? $"Hòm tiếp tế siêu cấp của {msg.name} đang rơi"
                    : "Địch thả hòm tiếp tế siêu cấp!";
                _alertUntilMs = nowMs + 4500.0;
            }
        }

        public bool TrySendStreakUav()
        {
            var msg = new StreakMessage { kind = StreakMessage.KindValues.Uav };
            return ValidateAndSend(MessageNames.Streak, MessageValidator.Validate(msg), msg.ToWire());
        }

        public bool TrySendStreakArtillery(double x, double z)
        {
            var msg = new StreakMessage { kind = StreakMessage.KindValues.Artillery, x = x, z = z };
            return ValidateAndSend(MessageNames.Streak, MessageValidator.Validate(msg), msg.ToWire());
        }

        public bool TrySendStreakAirdrop(double x, double z, string pick = StreakMessage.PickValues.Tow)
        {
            var msg = new StreakMessage { kind = StreakMessage.KindValues.Airdrop, x = x, z = z, pick = pick };
            return ValidateAndSend(MessageNames.Streak, MessageValidator.Validate(msg), msg.ToWire());
        }

        public bool TrySendTowSteer(in V3 eyeWeb, in V3 dirWeb)
        {
            double l = JsMath.Hypot(dirWeb.X, dirWeb.Y, dirWeb.Z);
            if (l < 1e-6) l = 1.0;
            var msg = new TowSteerMessage
            {
                o = new[] { eyeWeb.X, eyeWeb.Y, eyeWeb.Z },
                d = new[] { dirWeb.X / l, dirWeb.Y / l, dirWeb.Z / l },
            };
            return ValidateAndSend(MessageNames.TowSteer, MessageValidator.Validate(msg), msg.ToWire());
        }

        private bool ValidateAndSend(string msgName, string validationErr, Dictionary<string, object> wire)
        {
            if (validationErr != null)
            {
                Debug.LogError($"[AirStreak] Invalid '{msgName}' blocked: {validationErr}");
                return false;
            }
            OnOutboundMessageValidated?.Invoke(msgName, msgName);
            if (netClient != null && netClient.IsConnected)
            {
                _ = netClient.Room.Send(msgName, wire);
            }
            return true;
        }

        private static int GetMyTeamUavSeconds(IslandState state, string myId)
        {
            if (state?.traps == null) return 0;
            string side = AirUtils.SideOf(state, myId);
            int best = 0;
            foreach (TrapState t in state.traps.Values)
            {
                if (t != null && t.defId == "uav" && t.team == side && t.hp > best)
                {
                    best = t.hp;
                }
            }
            return best;
        }

        private void HandleLocalWeaponFired()
        {
            if (netClient != null && netClient.TryGetMyServerPlayer(out PlayerState me) && AirUtils.GetHeldWeaponId(me) == "tow")
            {
                _towLaunchMs = Time.realtimeSinceStartupAsDouble * 1000.0;
            }
        }

        private void HandleRoomReady(Room<IslandState> room) => BindRoom(room);

        private void HandleRoomLeft(int code) => UnbindRoom();

        private void BindRoom(Room<IslandState> room)
        {
            if (_boundRoom == room) return;
            UnbindRoom();
            _boundRoom = room;
            if (room == null) return;

            _offStreakFx = room.OnMessage<StreakFxMessage>(ServerMessageNames.StreakFx, msg =>
            {
                HandleStreakFx(msg, room.State, netClient?.MyPlayerId ?? "", Time.realtimeSinceStartupAsDouble * 1000.0);
            });
            _offPoints = room.OnMessage<PointsMessage>(ServerMessageNames.Points, msg =>
            {
                if (msg != null && msg.amount > 0 && msg.total >= UavCost && msg.total - msg.amount < UavCost)
                {
                    _alertBad = false;
                    _alertText = "UAV Trinh Sát sẵn sàng · bấm K";
                    _alertUntilMs = Time.realtimeSinceStartupAsDouble * 1000.0 + 3500.0;
                }
            });
        }

        private void UnbindRoom()
        {
            _offStreakFx?.Invoke();
            _offStreakFx = null;
            _offPoints?.Invoke();
            _offPoints = null;
            _boundRoom = null;
        }

        private void GetCameraRayWeb(PlayerState me, out V3 eyeWeb, out V3 dirWeb)
        {
            if (mainCamera != null)
            {
                Vector3 p = mainCamera.transform.position;
                Vector3 f = mainCamera.transform.forward.normalized;
                eyeWeb = new V3(-p.x, p.y, p.z);
                dirWeb = new V3(-f.x, f.y, f.z);
                return;
            }
            double yaw = me != null ? me.rotY : 0.0;
            eyeWeb = me != null ? new V3(me.x, me.y + 1.55, me.z) : new V3(0, 1.55, 0);
            dirWeb = new V3(Math.Sin(yaw), 0.0, Math.Cos(yaw));
        }

        public AirStreakControlInput ReadControlInput()
        {
            if (_hasScriptedInput) return _scriptedInput;
            EnsureInput();
            return new AirStreakControlInput
            {
                ToggleMenuPressed = _input.StreakToggleMenu.WasPressedThisFrame(),
                Call1Pressed = _input.StreakCallUav.WasPressedThisFrame(),
                Call2Pressed = _input.StreakCallArtillery.WasPressedThisFrame(),
                Call3Pressed = _input.StreakCallAirdrop.WasPressedThisFrame(),
                CancelPressed = _input.StreakCancel.WasPressedThisFrame(),
                HoldFire = playerMotor != null && playerMotor.IsHoldFire,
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
}
