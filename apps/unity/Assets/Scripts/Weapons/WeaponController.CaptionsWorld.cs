using System;
using System.Collections.Generic;
using TenTides.Audio;
using TenTides.Net;
using TenTides.Net.Schema;
using TenTides.UI;
using UnityEngine;

namespace TenTides.Weapons
{
    /// <summary>
    /// Nguồn sự kiện phụ đề / chỉ báo hướng âm thanh cho thế giới xung quanh (U4-ACCESS, web không có):
    /// tiếng bước chân người chơi khác đang đi/chạy, xe mặt đất / thuyền đang nổ máy và trực thăng đang hoạt động.
    /// Quét trạng thái phòng theo chu kỳ khi bật tính năng; thoát ngay với chi phí bằng 0 khi cả phụ đề lẫn chỉ hướng đều tắt.
    /// Hook trong WeaponController.cs: Update gọi <see cref="TickWorldCaptions"/>.
    /// </summary>
    public sealed partial class WeaponController
    {
        /// <summary>Khoảng cách tối đa (m) hiện phụ đề tiếng bước chân người khác.</summary>
        public const float FootstepCaptionMeters = 30f;

        /// <summary>Khoảng cách tối đa (m) hiện phụ đề xe mặt đất và thuyền đang chạy.</summary>
        public const float VehicleCaptionMeters = 150f;

        /// <summary>Khoảng cách tối đa (m) hiện phụ đề trực thăng đang hoạt động.</summary>
        public const float HeliCaptionMeters = 250f;

        /// <summary>Chu kỳ (giây) quét trạng thái phòng cho phụ đề bước chân và phương tiện.</summary>
        public const float WorldCaptionPollSeconds = 0.8f;

        private double _nextWorldCaptionPollSec;

        /// <summary>Tiếng bước chân có đủ điều kiện hiện phụ đề hay không (sống, không phải mình, không ngồi xe, đang di chuyển đứng thẳng, trong tầm).</summary>
        public static bool FootstepAudible(bool alive, bool isMe, bool inVehicle, bool moving, bool crouching, bool prone, float distance)
        {
            return alive
                && !isMe
                && !inVehicle
                && moving
                && !crouching
                && !prone
                && distance >= 0f
                && distance <= FootstepCaptionMeters;
        }

        /// <summary>Phương tiện có đủ điều kiện hiện phụ đề hay không (đang nổ máy/chạy, không phải xe mình ngồi, trong tầm theo loại).</summary>
        public static bool VehicleAudible(bool running, bool mine, bool heli, float distance)
        {
            if (!running || mine) return false;
            float range = heli ? HeliCaptionMeters : VehicleCaptionMeters;
            return distance >= 0f && distance <= range;
        }

        /// <summary>Hook trong Update: quét bước chân và phương tiện quanh người nghe tối đa mỗi 0,8 s.</summary>
        private void TickWorldCaptions(double nowMs)
        {
            if (!SoundCaptionBus.AnyEnabled) return;

            double nowSec = nowMs / 1000.0;
            if (nowSec < _nextWorldCaptionPollSec) return;
            _nextWorldCaptionPollSec = nowSec + WorldCaptionPollSeconds;

            IslandState state = netClient != null ? netClient.Room?.State : null;
            if (state == null) return;

            string myId = netClient.MyPlayerId ?? "";
            string myVehicleId = "";
            if (netClient.TryGetMyServerPlayer(out PlayerState me) && me != null)
            {
                myVehicleId = me.vehicle ?? "";
            }

            FeedWorldCaptions(state, myId, myVehicleId, SoundCaptionBus.ListenerPosition, me);
        }

        /// <summary>Quét <see cref="IslandState.players"/> và <see cref="IslandState.vehicles"/> để báo phụ đề (không cấp phát mỗi lần gọi).</summary>
        private static void FeedWorldCaptions(IslandState state, string myId, string myVehicleId, Vector3 listenerPos, PlayerState me)
        {
            // Âm liên tục: chỉ hướng báo mọi nguồn, phụ đề chỉ giữ một dòng mỗi loại theo nguồn gần nhất (không "×N" tăng mãi).
            float stepD = float.MaxValue, carD = float.MaxValue, heliD = float.MaxValue;
            Vector3 stepP = default, carP = default, heliP = default;
            if (state.players != null)
            {
                foreach (KeyValuePair<string, PlayerState> kv in state.players)
                {
                    PlayerState p = kv.Value;
                    if (p == null || p.sitting || p.swimming) continue;

                    bool isMe = string.Equals(kv.Key, myId, StringComparison.Ordinal) || ReferenceEquals(p, me);
                    bool inVehicle = !string.IsNullOrEmpty(p.vehicle);
                    Vector3 pos = NetClient.WebToUnityPosition(p.x, p.y, p.z);
                    float dist = Vector3.Distance(pos, listenerPos);

                    if (!FootstepAudible(p.alive, isMe, inVehicle, p.moving, p.crouching, p.prone, dist))
                    {
                        continue;
                    }

                    SoundCaptionBus.Sustain(SoundCaptionKind.Footsteps, pos, caption: false);
                    if (dist < stepD) { stepD = dist; stepP = pos; }
                }
            }

            if (state.vehicles != null)
            {
                bool hasMyVehicle = !string.IsNullOrEmpty(myVehicleId);
                foreach (KeyValuePair<string, VehicleState> kv in state.vehicles)
                {
                    VehicleState v = kv.Value;
                    if (v == null) continue;
                    if (!VehicleEngineProfile.TryFromVehicleKind(v.kind, out EngineKind engineKind)) continue;

                    bool heli = engineKind == EngineKind.Heli;
                    bool running = v.hp > 0 && (!string.IsNullOrEmpty(v.driver) || v.moving);
                    bool mine = hasMyVehicle && string.Equals(kv.Key, myVehicleId, StringComparison.Ordinal);
                    Vector3 pos = NetClient.WebToUnityPosition(v.x, v.y, v.z);
                    float dist = Vector3.Distance(pos, listenerPos);

                    if (!VehicleAudible(running, mine, heli, dist))
                    {
                        continue;
                    }

                    SoundCaptionBus.Sustain(heli ? SoundCaptionKind.Helicopter : SoundCaptionKind.Vehicle, pos, caption: false);
                    if (heli && dist < heliD) { heliD = dist; heliP = pos; }
                    else if (!heli && dist < carD) { carD = dist; carP = pos; }
                }
            }

            double now = SoundCaptionBus.Clock();
            if (stepD < float.MaxValue) SoundCaptionBus.Captions.Sustain(SoundCaptionKind.Footsteps, stepP, stepD, now);
            if (carD < float.MaxValue) SoundCaptionBus.Captions.Sustain(SoundCaptionKind.Vehicle, carP, carD, now);
            if (heliD < float.MaxValue) SoundCaptionBus.Captions.Sustain(SoundCaptionKind.Helicopter, heliP, heliD, now);
        }
    }
}
