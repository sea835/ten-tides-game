using System;
using TenTides.Core.Combat;
using TenTides.Core.Movement;
using TenTides.Core.Protocol;
using TenTides.Map.Lab;
using TenTides.Net;
using TenTides.Net.Schema;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TenTides.Player
{
    /// <summary>
    /// Giữ E: garô mình, garô đồng đội đang chảy máu trước mặt, kéo đồng đội mất chân. Server quyết; ở đây chỉ chọn mục tiêu,
    /// gửi `aid` / `drag` và đếm vòng tiến độ (HUD đọc Act, Progress). Nhả E gửi target rỗng để huỷ / thả.
    /// </summary>
    public sealed class WoundActions
    {
        /// <summary>Máu tụt từ chừng này trong một lần thì coi là trúng đạn (chảy máu chỉ trừ từng chút).</summary>
        public const int HitHp = 8;
        private const double MateConeCos = 0.7; // "nhìn đồng đội": lệch hướng nhìn không quá ~45°

        /// <summary>Đang làm hoặc có thể làm gì (None = không).</summary>
        public WoundAct Act { get; private set; }
        /// <summary>0..1 khi đang garô; 0 khi mới chỉ gợi ý.</summary>
        public float Progress { get; private set; }
        /// <summary>E đang dùng cho vết thương: không nghiêng phải.</summary>
        public bool ClaimsKey { get; private set; }
        public bool Dragging { get; private set; }

        private readonly RepairHold _repair = new RepairHold();
        private string _aidTarget;
        private double _dragSentAt = -10;

        public void Reset()
        {
            Act = WoundAct.None;
            Progress = 0f;
            ClaimsKey = false;
            Dragging = false;
            _aidTarget = null;
            _repair.Cancel();
        }

        public void Tick(NetClient net, PlayerState me, InputAction aid, InputAction drag, bool busy, bool hurt, double lookYawWeb, float dt, double now)
        {
            IslandState state = net != null && net.IsConnected ? net.Room?.State : null;
            if (state?.players == null || me == null || !me.alive || aid == null || drag == null)
            {
                Reset();
                return;
            }

            string myId = net.MyPlayerId;
            bool aidHeld = aid.IsPressed(), dragHeld = drag.IsPressed();
            double fx = Math.Sin(lookYawWeb), fz = Math.Cos(lookYawWeb);
            string dragged = null, aidMate = null, dragMate = null;
            double bestAid = WoundState.AidRange, bestDrag = WoundState.DragRange;
            PlayerState aiming = null;

            foreach (var kv in state.players)
            {
                PlayerState p = kv.Value;
                if (p == null || kv.Key == myId) continue;
                if (p.dragBy == myId) dragged = kv.Key;
                if (kv.Key == _aidTarget) aiming = p;
                if (!p.alive || string.IsNullOrEmpty(me.team) || p.team != me.team || !string.IsNullOrEmpty(p.vehicle) || Math.Abs(p.y - me.y) > 1.5) continue;
                double dx = p.x - me.x, dz = p.z - me.z, d = Math.Sqrt(dx * dx + dz * dz);
                if (d <= bestAid && WoundActRules.LimbBleeding(p.wounds) && (d < 0.3 || (dx * fx + dz * fz) / d >= MateConeCos))
                {
                    aidMate = kv.Key;
                    bestAid = d;
                }
                if (d <= bestDrag && WoundActRules.LostLegSide(p.wounds) != 0 && string.IsNullOrEmpty(p.dragBy))
                {
                    dragMate = kv.Key;
                    bestDrag = d;
                }
            }

            Dragging = dragged != null;
            if (Dragging)
            {
                _aidTarget = null;
                Act = WoundAct.Drag;
                Progress = 1f;
                ClaimsKey = dragHeld;
                // Nhả E là thả; nhắc lại thưa cho tới khi server bỏ dragBy.
                if (!dragHeld && now - _dragSentAt > 0.5) SendDrag(net, "", now);
                return;
            }

            if (_aidTarget != null)
            {
                bool self = _aidTarget == myId;
                int bits = self ? me.wounds : aiming != null ? aiming.wounds : 0;
                if (!aidHeld || busy || hurt || !WoundActRules.LimbBleeding(bits))
                {
                    if ((bits & WoundState.Bits.Tourniquet) == 0) SendAid(net, "");
                    _aidTarget = null;
                }
                else
                {
                    Progress += dt / (float)(self ? WoundState.TourniquetSelf : WoundState.TourniquetMate);
                    if (Progress >= 1f)
                    {
                        _aidTarget = null; // chờ server đặt bit; nhấn lại mới gửi lần nữa
                    }
                    else
                    {
                        Act = self ? WoundAct.AidSelf : WoundAct.AidMate;
                        ClaimsKey = true;
                        return;
                    }
                }
            }

            bool generatorNear = GeneratorNear(me);
            if (_repair.Holding)
            {
                bool? stop = _repair.Tick(false, aidHeld, generatorNear && !busy && !hurt, me.hp, dt);
                if (stop == null)
                {
                    Act = WoundAct.Repair;
                    Progress = _repair.Progress;
                    ClaimsKey = true;
                    return;
                }
                SendRepair(net, false);
            }

            bool canDrag = dragMate != null && WoundActRules.LostLegSide(me.wounds) == 0;
            Act = WoundActRules.Pick(WoundActRules.LimbBleeding(me.wounds), VehicleNear(state, me), aidMate != null, canDrag, generatorNear);
            Progress = 0f;
            ClaimsKey = Act != WoundAct.None && (aidHeld || dragHeld);
            if (busy) return;

            if ((Act == WoundAct.AidSelf || Act == WoundAct.AidMate) && aid.WasPressedThisFrame())
            {
                _aidTarget = Act == WoundAct.AidSelf ? myId : aidMate;
                SendAid(net, _aidTarget);
            }
            else if (Act == WoundAct.Repair && _repair.Tick(aid.WasPressedThisFrame(), aidHeld, true, me.hp, dt) == true)
            {
                SendRepair(net, true);
            }
            else if (Act == WoundAct.Drag && drag.WasPressedThisFrame())
            {
                SendDrag(net, dragMate, now);
            }
        }

        /// <summary>Máy phát đang hỏng và trong tầm tay.</summary>
        private static bool GeneratorNear(PlayerState me)
        {
            LabStructure lab = LabStructure.Current;
            if (lab == null || lab.Powered || !string.IsNullOrEmpty(me.vehicle)) return false;
            Vector3 d = NetClient.WebToUnityPosition(me.x, me.y, me.z) - lab.GeneratorPosition;
            return d.x * d.x + d.z * d.z <= RepairHold.Reach * RepairHold.Reach && Mathf.Abs(d.y) < 2f;
        }

        private static void SendRepair(NetClient net, bool hold)
        {
            var m = new RepairPowerMessage { hold = hold };
            if (MessageValidator.Validate(m) == null) _ = net.Room.Send(MessageNames.RepairPower, m.ToWire());
        }

        private static bool VehicleNear(IslandState state, PlayerState me)
        {
            if (state.vehicles == null) return false;
            foreach (var kv in state.vehicles)
            {
                VehicleState v = kv.Value;
                if (v == null || v.hp <= 0) continue;
                // shortcut: một tầm chung cho mọi loại xe; tra VehicleSpecs nếu kéo bị chặn oan cạnh ụ súng.
                double reach = v.kind == "heli" ? 6.0 : v.kind == "jet" ? 8.0 : 4.5, dx = v.x - me.x, dz = v.z - me.z;
                if (dx * dx + dz * dz <= reach * reach) return true;
            }
            return false;
        }

        private static void SendAid(NetClient net, string target)
        {
            var m = new AidMessage { target = target };
            if (MessageValidator.Validate(m) == null) _ = net.Room.Send(MessageNames.Aid, m.ToWire());
        }

        private void SendDrag(NetClient net, string target, double now)
        {
            _dragSentAt = now;
            var m = new DragMessage { target = target };
            if (MessageValidator.Validate(m) == null) _ = net.Room.Send(MessageNames.Drag, m.ToWire());
        }
    }
}
