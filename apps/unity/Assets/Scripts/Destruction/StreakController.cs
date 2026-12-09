using System;
using System.Collections.Generic;
using Colyseus;
using TenTides.Audio.Detail;
using TenTides.Core;
using TenTides.Core.Air;
using TenTides.Core.Destruction;
using TenTides.Core.Protocol;
using TenTides.Map;
using TenTides.Net;
using TenTides.Net.Schema;
using TenTides.Player;
using UnityEngine;
using TenTides.Localization;

namespace TenTides.DestructionView
{
    public struct StreakControlInput
    {
        public bool ToggleMenuPressed;
        public bool Call1Pressed;
        public bool Call2Pressed;
        public bool Call3Pressed;
        public bool ConfirmPressed;
        public bool PickTogglePressed;
        public bool CancelPressed;
        public bool HoldFire;
        public bool Typing;
    }

    /// <summary>
    /// Điều khiển killstreak (Core KillStreak + Streaks):
    /// - Theo dõi chuỗi hạ gục qua HitMessage ("kill") và reset khi chết.
    /// - Mở bảng chi viện (K), chọn UAV (1) / Mưa pháo (2) / Hòm tiếp tế (3), chấm toạ độ, đổi Juggernaut/TOW (Tab), xác nhận (Enter/Chuột trái).
    /// - Kiểm tra mọi gói gửi qua MessageValidator.Validate trước khi Room.Send.
    /// - Lắng nghe PointsMessage và StreakFxMessage trên Room khi NetClient.OnRoomReady (và huỷ đăng ký sạch sẽ).
    /// </summary>
    public sealed class StreakController : MonoBehaviour
    {
        public const double CalloutDurationMs = 3500.0;
        public const double AlertDurationMs = 4500.0;
        public const double FeedDurationMs = 3500.0;
        public const double TowSteerIntervalMs = 60.0;

        private struct PointFeedItem
        {
            public double AtMs;
            public string Text;
        }

        [Header("References")]
        [SerializeField] private NetClient netClient;
        [SerializeField] private PlayerMotor playerMotor;
        [SerializeField] private RoomMapLoader roomMapLoader;
        [SerializeField] private StreakHudController hudController;
        [SerializeField] private Camera mainCamera;

        private DestructionInput _input;
        private bool _ownsInput;
        private Room<IslandState> _boundRoom;
        private Action _offPoints;
        private Action _offStreakFx;

        private KillStreak.State _killStreak = KillStreak.NewStreak();
        private KillStreak.Callout _activeCallout;
        private double _calloutUntilMs;

        private bool _menuOpen;
        private bool _targetMode;
        private StreakKind _targetKind;
        private SpecialPick _targetPick = SpecialPick.Jugg;

        private readonly double[] _lastUsedMs = { -1e9, -1e9, -1e9 };
        private readonly List<PointFeedItem> _feed = new List<PointFeedItem>(4);
        private string _alertText = "";
        private bool _alertBad;
        private double _alertUntilMs;

        private double _towLaunchMs = -1e9;
        private double _nextTowSteerMs;

        private bool _hasScriptedInput;
        private StreakControlInput _scriptedInput;

        public bool IsMenuOpen => _menuOpen;
        public bool IsTargetMode => _targetMode;
        public StreakKind ActiveTargetKind => _targetKind;
        public SpecialPick ActiveTargetPick => _targetPick;
        public KillStreak.State CurrentKillStreak => _killStreak;
        public KillStreak.Callout ActiveCallout => _activeCallout;
        public string ActiveAlertText => _alertText;

        /// <summary>Phát ra mỗi khi một gói tin hợp lệ qua MessageValidator.Validate(msg) == null.</summary>
        public event Action<string, Dictionary<string, object>> OnOutboundMessageValidated;

        private void Awake()
        {
            if (netClient == null) netClient = FindFirstObjectByType<NetClient>();
            if (playerMotor == null) playerMotor = FindFirstObjectByType<PlayerMotor>();
            if (roomMapLoader == null) roomMapLoader = FindFirstObjectByType<RoomMapLoader>();
            if (hudController == null) hudController = FindFirstObjectByType<StreakHudController>();
            if (mainCamera == null) mainCamera = Camera.main;
        }

        private void OnEnable()
        {
            EnsureInput();
            _input.Enable();
            if (netClient != null)
            {
                netClient.OnRoomReady += HandleRoomReady;
                netClient.OnRoomLeft += HandleRoomLeft;
                netClient.OnHitReceived += HandleHitReceived;
                netClient.OnRejectedReceived += HandleRejected;
                if (netClient.Room != null) BindRoom(netClient.Room);
            }
            if (playerMotor != null) playerMotor.OnFired += HandleLocalFired;
        }

        private void OnDisable()
        {
            if (_ownsInput && _input != null) _input.Disable();
            if (netClient != null)
            {
                netClient.OnRoomReady -= HandleRoomReady;
                netClient.OnRoomLeft -= HandleRoomLeft;
                netClient.OnHitReceived -= HandleHitReceived;
                netClient.OnRejectedReceived -= HandleRejected;
            }
            if (playerMotor != null) playerMotor.OnFired -= HandleLocalFired;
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

        public void SetReferences(
            NetClient net,
            PlayerMotor motor = null,
            RoomMapLoader mapLoader = null,
            StreakHudController hud = null,
            Camera cam = null)
        {
            netClient = net;
            playerMotor = motor;
            roomMapLoader = mapLoader;
            hudController = hud;
            mainCamera = cam;
        }

        public void SetInput(DestructionInput sharedInput)
        {
            if (sharedInput == null) return;
            if (_ownsInput && _input != null) _input.Dispose();
            _input = sharedInput;
            _ownsInput = false;
            _input.Enable();
        }

        public void SetScriptedInput(in StreakControlInput input)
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
                _targetMode = false;
                hudController?.SetSnapshot(default);
                return;
            }

            StreakControlInput input = ReadControlInput();
            GetAimRayWeb(me, out V3 eyeWeb, out V3 dirWeb);
            StepFrame(state, netClient.MyPlayerId, me, in input, eyeWeb, dirWeb, Time.realtimeSinceStartupAsDouble * 1000.0);
        }

        public void StepFrame(
            IslandState state,
            string myId,
            PlayerState me,
            in StreakControlInput input,
            in V3 eyeWeb,
            in V3 dirWeb,
            double nowMs)
        {
            bool enabled = state != null && (state.battleMode == "war" || state.battleMode == "squad");
            bool aliveInBattle = enabled && state.phase == "battle" && me != null && me.alive;
            int tp = me?.gear != null ? me.gear.tp : 0;

            if (!aliveInBattle)
            {
                _menuOpen = false;
                _targetMode = false;
                _killStreak = KillStreak.ResetLife(_killStreak);
                PruneTimers(nowMs);
                PushSnapshot(state, myId, enabled, tp, 0, 0, 0, true, "", nowMs);
                return;
            }

            if (!input.Typing)
            {
                if (input.ToggleMenuPressed)
                {
                    if (_targetMode)
                    {
                        _targetMode = false;
                    }
                    else
                    {
                        _menuOpen = !_menuOpen;
                    }
                }
                else if (input.CancelPressed)
                {
                    if (_targetMode) _targetMode = false;
                    else if (_menuOpen) _menuOpen = false;
                }

                if (_menuOpen)
                {
                    if (input.Call1Pressed) SelectStreak(StreakKind.Uav, tp, nowMs);
                    else if (input.Call2Pressed) SelectStreak(StreakKind.Artillery, tp, nowMs);
                    else if (input.Call3Pressed) SelectStreak(StreakKind.Airdrop, tp, nowMs);
                }
            }

            double targetX = me.x;
            double targetZ = me.z;
            double targetDist = 0.0;
            bool targetValid = false;
            string targetProblem = "";

            if (_targetMode)
            {
                if (!input.Typing && input.PickTogglePressed && _targetKind == StreakKind.Airdrop)
                {
                    _targetPick = _targetPick == SpecialPick.Jugg ? SpecialPick.Tow : SpecialPick.Jugg;
                }

                ComputeAimGroundPoint(me, eyeWeb, dirWeb, out targetX, out targetZ);
                double half = GetMapHalf();
                targetX = Math.Clamp(targetX, -half, half);
                targetZ = Math.Clamp(targetZ, -half, half);
                targetDist = JsMath.Hypot(targetX - me.x, targetZ - me.z);

                if (_targetKind == StreakKind.Artillery && targetDist < ArtilleryFire.MinRange)
                {
                    targetProblem = Loc.Tr("Quá gần mình (tối thiểu {0} m).", ArtilleryFire.MinRange);
                }
                else if (_targetKind == StreakKind.Airdrop && targetDist > StreakDirector.SpecialDropRange)
                {
                    targetProblem = Loc.Tr("Quá xa (tối đa {0} m).", StreakDirector.SpecialDropRange);
                }
                else
                {
                    targetValid = true;
                }

                if (!input.Typing && input.ConfirmPressed && targetValid)
                {
                    _targetMode = false;
                    if (_targetKind == StreakKind.Artillery)
                    {
                        TrySendStreakArtillery(targetX, targetZ, nowMs);
                    }
                    else
                    {
                        TrySendStreakAirdrop(targetX, targetZ, _targetPick, nowMs);
                    }
                }
            }

            // Lái tên lửa TOW nếu đang giữ chuột và cầm TOW.
            bool towFlying = _towLaunchMs > 0.0 && nowMs - _towLaunchMs < TowSpec.Life * 1000.0 + 200.0;
            string held = GetHeldWeaponId(me);
            if (towFlying && input.HoldFire && string.IsNullOrEmpty(me.vehicle) && held == "tow" && nowMs >= _nextTowSteerMs)
            {
                _nextTowSteerMs = nowMs + TowSteerIntervalMs;
                TrySendTowSteer(eyeWeb, dirWeb);
            }

            PruneTimers(nowMs);
            PushSnapshot(state, myId, enabled, tp, targetX, targetZ, targetDist, targetValid, targetProblem, nowMs);
        }

        public void RegisterKill(double nowMs, int count = 1)
        {
            var (next, callout) = KillStreak.RegisterKill(_killStreak, nowMs, count);
            _killStreak = next;
            if (callout != null)
            {
                _activeCallout = callout;
                _calloutUntilMs = nowMs + CalloutDurationMs;
                DetailSfxHooks.StreakStinger(callout.Tier); // âm thanh: tiếng nhấn chuỗi hạ (U9)
            }
        }

        public void ResetKillStreak()
        {
            _killStreak = KillStreak.ResetLife(_killStreak);
            _activeCallout = null;
            _calloutUntilMs = 0.0;
        }

        public void HandleHit(HitMessage msg, double nowMs)
        {
            if (msg == null || msg.kind != HitMessage.KindValues.Kill) return;
            int n = msg.crew ?? 1;
            RegisterKill(nowMs, n);
        }

        public void HandlePoints(PointsMessage msg, double nowMs)
        {
            if (msg == null) return;
            if (msg.amount < 0.0)
            {
                if (msg.kind == StreakMessage.KindValues.Uav) _lastUsedMs[(int)StreakKind.Uav] = nowMs;
                else if (msg.kind == StreakMessage.KindValues.Artillery) _lastUsedMs[(int)StreakKind.Artillery] = nowMs;
                else if (msg.kind == StreakMessage.KindValues.Airdrop) _lastUsedMs[(int)StreakKind.Airdrop] = nowMs;
                return;
            }

            string label = DestructionUtils.PointKindLabel(msg.kind);
            if (_feed.Count >= 3) _feed.RemoveAt(0);
            _feed.Add(new PointFeedItem
            {
                AtMs = nowMs,
                Text = $"+{Mathf.RoundToInt((float)msg.amount)} {label}",
            });

            double before = msg.total - msg.amount;
            StreakKind[] kinds = { StreakKind.Uav, StreakKind.Artillery, StreakKind.Airdrop };
            for (int i = 0; i < kinds.Length; i++)
            {
                StreakKind k = kinds[i];
                double cost = StreakTable.Cost(k);
                if (before < cost && msg.total >= cost)
                {
                    _alertBad = false;
                    _alertText = Loc.Tr("{0} sẵn sàng · bấm K", DestructionUtils.StreakName(k));
                    _alertUntilMs = nowMs + AlertDurationMs;
                    break;
                }
            }
        }

        public void HandleStreakFx(StreakFxMessage msg, IslandState state, string myId, PlayerState me, double nowMs)
        {
            if (msg == null) return;
            string mySide = DestructionUtils.SideOf(state, myId);
            bool mine = msg.team == mySide;

            if (msg.kind == StreakFxMessage.KindValues.Salvo)
            {
                return;
            }

            double d = me != null ? JsMath.Hypot(msg.x - me.x, msg.z - me.z) : 0.0;
            int dm = (int)JsMath.Round(d);

            if (msg.kind == StreakFxMessage.KindValues.Uav)
            {
                _alertBad = !mine;
                _alertText = mine
                    ? Loc.Tr("UAV của {0}: thấy mọi kẻ địch trên bản đồ {1} giây", msg.name, UavSpec.Seconds.ToString("F0"))
                    : Loc.Tr("Địch đã phóng UAV — vị trí của bạn bị lộ!");
                _alertUntilMs = nowMs + AlertDurationMs;
            }
            else if (msg.kind == StreakFxMessage.KindValues.Artillery)
            {
                bool near = d <= ArtilleryFire.Spread + ArtilleryFire.Radius + 25.0;
                if (near)
                {
                    _alertBad = true;
                    _alertText = Loc.Tr("PHÁO KÍCH! Chạy khỏi khói đỏ ngay!");
                    _alertUntilMs = nowMs + AlertDurationMs;
                }
                else if (mine)
                {
                    _alertBad = false;
                    _alertText = Loc.Tr("Mưa pháo của {0} sắp rơi (cách {1} m)", msg.name, dm);
                    _alertUntilMs = nowMs + AlertDurationMs;
                }
            }
            else if (msg.kind == StreakFxMessage.KindValues.Airdrop)
            {
                _alertBad = !mine;
                _alertText = mine
                    ? Loc.Tr("Hòm tiếp tế siêu cấp của {0} đang rơi (cách {1} m)", msg.name, dm)
                    : Loc.Tr("Địch thả hòm tiếp tế siêu cấp (cách {0} m)!", dm);
                _alertUntilMs = nowMs + AlertDurationMs;
            }
        }

        public bool TrySendStreakUav(double? nowMs = null)
        {
            var msg = new StreakMessage { kind = StreakMessage.KindValues.Uav };
            bool sent = ValidateAndSend(MessageNames.Streak, MessageValidator.Validate(msg), msg.ToWire());
            if (sent && nowMs.HasValue) _lastUsedMs[(int)StreakKind.Uav] = nowMs.Value;
            return sent;
        }

        public bool TrySendStreakArtillery(double x, double z, double? nowMs = null)
        {
            var msg = new StreakMessage { kind = StreakMessage.KindValues.Artillery, x = x, z = z };
            bool sent = ValidateAndSend(MessageNames.Streak, MessageValidator.Validate(msg), msg.ToWire());
            if (sent && nowMs.HasValue) _lastUsedMs[(int)StreakKind.Artillery] = nowMs.Value;
            return sent;
        }

        public bool TrySendStreakAirdrop(double x, double z, SpecialPick pick, double? nowMs = null)
        {
            var msg = new StreakMessage
            {
                kind = StreakMessage.KindValues.Airdrop,
                x = x,
                z = z,
                pick = pick == SpecialPick.Tow ? StreakMessage.PickValues.Tow : StreakMessage.PickValues.Jugg,
            };
            bool sent = ValidateAndSend(MessageNames.Streak, MessageValidator.Validate(msg), msg.ToWire());
            if (sent && nowMs.HasValue) _lastUsedMs[(int)StreakKind.Airdrop] = nowMs.Value;
            return sent;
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

        public StreakControlInput ReadControlInput()
        {
            if (_hasScriptedInput) return _scriptedInput;
            EnsureInput();
            return new StreakControlInput
            {
                ToggleMenuPressed = _input.ToggleMenu.WasPressedThisFrame(),
                Call1Pressed = _input.Call1.WasPressedThisFrame(),
                Call2Pressed = _input.Call2.WasPressedThisFrame(),
                Call3Pressed = _input.Call3.WasPressedThisFrame(),
                ConfirmPressed = _input.Confirm.WasPressedThisFrame(),
                PickTogglePressed = _input.PickToggle.WasPressedThisFrame(),
                CancelPressed = _input.Cancel.WasPressedThisFrame(),
                HoldFire = playerMotor != null && playerMotor.IsHoldFire,
                Typing = false,
            };
        }

        private void SelectStreak(StreakKind kind, int tp, double nowMs)
        {
            _menuOpen = false;
            double cost = StreakTable.Cost(kind);
            if (tp < cost)
            {
                _alertBad = true;
                _alertText = Loc.Tr("Chưa đủ điểm chiến thuật (cần {0}).", cost.ToString("F0"));
                _alertUntilMs = nowMs + 3000.0;
                return;
            }

            int cd = CooldownLeftSeconds(kind, nowMs);
            if (cd > 0)
            {
                _alertBad = true;
                _alertText = Loc.Tr("{0}: chờ thêm {1} giây.", DestructionUtils.StreakName(kind), cd);
                _alertUntilMs = nowMs + 3000.0;
                return;
            }

            if (!StreakTable.NeedsTarget(kind))
            {
                TrySendStreakUav(nowMs);
                return;
            }

            _targetKind = kind;
            _targetMode = true;
        }

        private int CooldownLeftSeconds(StreakKind kind, double nowMs)
        {
            double cdMs = StreakTable.Cooldown(kind) * 1000.0;
            double leftMs = cdMs - (nowMs - _lastUsedMs[(int)kind]);
            if (leftMs <= 0.0) return 0;
            return (int)Math.Ceiling(leftMs / 1000.0);
        }

        private void ComputeAimGroundPoint(PlayerState me, in V3 eyeWeb, in V3 dirWeb, out double x, out double z)
        {
            double defaultDist = _targetKind == StreakKind.Artillery ? 60.0 : 25.0;
            double hl = JsMath.Hypot(dirWeb.X, dirWeb.Z);
            if (dirWeb.Y < -0.05 && eyeWeb.Y > me.y)
            {
                double t = (eyeWeb.Y - me.y) / -dirWeb.Y;
                t = Math.Clamp(t, 5.0, 260.0);
                x = eyeWeb.X + dirWeb.X * t;
                z = eyeWeb.Z + dirWeb.Z * t;
                return;
            }

            if (hl > 1e-4)
            {
                x = me.x + (dirWeb.X / hl) * defaultDist;
                z = me.z + (dirWeb.Z / hl) * defaultDist;
                return;
            }

            double yaw = me.rotY;
            x = me.x + Math.Sin(yaw) * defaultDist;
            z = me.z + Math.Cos(yaw) * defaultDist;
        }

        private double GetMapHalf()
        {
            if (roomMapLoader != null && roomMapLoader.CurrentMap?.Meta != null && roomMapLoader.CurrentMap.Meta.half > 0f)
            {
                return roomMapLoader.CurrentMap.Meta.half;
            }
            return 240.0;
        }

        private bool ValidateAndSend(string msgName, string validationErr, Dictionary<string, object> wire)
        {
            if (validationErr != null)
            {
                Debug.LogError($"[DestructionStreak] Invalid '{msgName}' blocked: {validationErr}");
                return false;
            }

            OnOutboundMessageValidated?.Invoke(msgName, wire);
            if (netClient != null && netClient.IsConnected && netClient.Room != null)
            {
                _ = netClient.Room.Send(msgName, wire);
            }
            return true;
        }

        private void PruneTimers(double nowMs)
        {
            if (nowMs > _calloutUntilMs) _activeCallout = null;
            if (nowMs > _alertUntilMs) _alertText = "";
            for (int i = _feed.Count - 1; i >= 0; i--)
            {
                if (nowMs - _feed[i].AtMs > FeedDurationMs) _feed.RemoveAt(i);
            }
        }

        private void PushSnapshot(
            IslandState state,
            string myId,
            bool enabled,
            int tp,
            double targetX,
            double targetZ,
            double targetDist,
            bool targetValid,
            string targetProblem,
            double nowMs)
        {
            if (hudController == null) return;

            int uavCd = CooldownLeftSeconds(StreakKind.Uav, nowMs);
            int artyCd = CooldownLeftSeconds(StreakKind.Artillery, nowMs);
            int dropCd = CooldownLeftSeconds(StreakKind.Airdrop, nowMs);

            hudController.SetSnapshot(new StreakHudSnapshot
            {
                Enabled = enabled,
                TacticalPoints = tp,
                UavSecondsLeft = DestructionUtils.UavSecondsLeft(state, myId),

                UavAffordable = tp >= StreakTable.Cost(StreakKind.Uav) && uavCd == 0,
                UavCooldownSec = uavCd,
                ArtilleryAffordable = tp >= StreakTable.Cost(StreakKind.Artillery) && artyCd == 0,
                ArtilleryCooldownSec = artyCd,
                AirdropAffordable = tp >= StreakTable.Cost(StreakKind.Airdrop) && dropCd == 0,
                AirdropCooldownSec = dropCd,

                MenuOpen = _menuOpen,
                TargetMode = _targetMode,
                TargetKind = _targetKind,
                TargetPick = _targetPick,
                TargetX = targetX,
                TargetZ = targetZ,
                TargetDistanceMeters = targetDist,
                TargetValid = targetValid,
                TargetProblem = targetProblem,

                KillCalloutActive = _activeCallout != null && nowMs <= _calloutUntilMs,
                KillCalloutTitle = _activeCallout != null ? Loc.Tr(_activeCallout.Title) : "",
                KillCalloutSub = _activeCallout != null ? Loc.Tr(_activeCallout.Sub) : "",
                KillCalloutTier = _activeCallout != null ? _activeCallout.Tier : 0,
                ChainKills = _killStreak.Chain,
                LifeKills = _killStreak.Life,

                AlertText = _alertText,
                AlertBad = _alertBad,
                FeedLine0 = _feed.Count > 0 ? _feed[_feed.Count - 1].Text : "",
                FeedLine1 = _feed.Count > 1 ? _feed[_feed.Count - 2].Text : "",
                FeedLine2 = _feed.Count > 2 ? _feed[_feed.Count - 3].Text : "",
            });
        }

        private static string GetHeldWeaponId(PlayerState p)
        {
            KitState k = p?.kit;
            if (k == null) return "";
            switch (k.active)
            {
                case "primary1": return k.primary1 ?? "";
                case "primary2": return k.primary2 ?? "";
                case "pistol": return k.pistol ?? "";
                default: return "";
            }
        }

        private void GetAimRayWeb(PlayerState me, out V3 eyeWeb, out V3 dirWeb)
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

        private void HandleLocalFired()
        {
            if (netClient != null && netClient.TryGetMyServerPlayer(out PlayerState me) && GetHeldWeaponId(me) == "tow")
            {
                _towLaunchMs = Time.realtimeSinceStartupAsDouble * 1000.0;
            }
        }

        private void HandleHitReceived(HitMessage msg)
        {
            HandleHit(msg, Time.realtimeSinceStartupAsDouble * 1000.0);
        }

        private void HandleRejected(RejectedMessage msg)
        {
            if (msg == null || string.IsNullOrEmpty(msg.reason)) return;
            _alertBad = true;
            _alertText = Loc.Tr(msg.reason);
            _alertUntilMs = Time.realtimeSinceStartupAsDouble * 1000.0 + 3000.0;
        }

        private void HandleRoomReady(Room<IslandState> room) => BindRoom(room);

        private void HandleRoomLeft(int code) => UnbindRoom();

        private void BindRoom(Room<IslandState> room)
        {
            if (_boundRoom == room) return;
            UnbindRoom();
            _boundRoom = room;
            if (room == null) return;

            _offPoints = room.OnMessage<PointsMessage>(ServerMessageNames.Points, msg =>
            {
                HandlePoints(msg, Time.realtimeSinceStartupAsDouble * 1000.0);
            });
            _offStreakFx = room.OnMessage<StreakFxMessage>(ServerMessageNames.StreakFx, msg =>
            {
                PlayerState me = null;
                netClient?.TryGetMyServerPlayer(out me);
                HandleStreakFx(msg, room.State, netClient?.MyPlayerId ?? "", me, Time.realtimeSinceStartupAsDouble * 1000.0);
            });
        }

        private void UnbindRoom()
        {
            _offPoints?.Invoke();
            _offPoints = null;
            _offStreakFx?.Invoke();
            _offStreakFx = null;
            _boundRoom = null;
        }

        private void EnsureInput()
        {
            if (_input == null)
            {
                _input = new DestructionInput();
                _ownsInput = true;
            }
        }
    }
}
