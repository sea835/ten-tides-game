using System;
using System.Collections.Generic;
using TenTides.Core;

namespace TenTides.Voice
{
    /// <summary>Chọn người để nối giọng nói và các phép kiểm đồng đội (thuần tính toán, không phụ thuộc Unity).</summary>
    public static class VoicePeerPlanner
    {
        /// <summary>
        /// Những người nên nối: người thật đang nối mạng, đồng đội trước (điểm 0 + khoảng cách), rồi người gần nhất
        /// (điểm 1e6 + khoảng cách); tối đa <paramref name="max"/>. Cùng điểm thì giữ thứ tự trong danh sách (sort ổn định như JS).
        /// </summary>
        // TS: apps/client/src/game/voice/voiceChat.ts dòng 271–285 (wanted)
        public static void Wanted(string meId, IReadOnlyList<VoicePlayer> players, int max, List<string> result)
        {
            result.Clear();
            if (string.IsNullOrEmpty(meId)) return;
            VoicePlayer me = default;
            bool found = false;
            for (int i = 0; i < players.Count; i++)
            {
                if (players[i].Id == meId)
                {
                    me = players[i];
                    found = true;
                    break;
                }
            }
            if (!found) return;

            var scored = new List<(string id, double score, int order)>(players.Count);
            for (int i = 0; i < players.Count; i++)
            {
                VoicePlayer p = players[i];
                if (p.Id == meId || p.Bot || !p.Connected) continue;
                bool mate = me.Team.Length > 0 && p.Team == me.Team;
                double d = JsMath.Hypot(p.X - me.X, p.Z - me.Z);
                scored.Add((p.Id, (mate ? 0 : 1e6) + d, scored.Count));
            }
            scored.Sort((a, b) =>
            {
                int c = a.score.CompareTo(b.score);
                return c != 0 ? c : a.order.CompareTo(b.order);
            });
            for (int i = 0; i < scored.Count && i < max; i++) result.Add(scored[i].id);
        }

        /// <summary>Có đồng đội là người thật để nói qua bộ đàm không.</summary>
        // TS: voiceChat.ts dòng 173–179 (hasRadioMates)
        public static bool HasRadioMates(string meId, IReadOnlyList<VoicePlayer> players)
        {
            string team = null;
            for (int i = 0; i < players.Count; i++)
            {
                if (players[i].Id == meId) team = players[i].Team;
            }
            if (string.IsNullOrEmpty(team)) return false;
            for (int i = 0; i < players.Count; i++)
            {
                VoicePlayer p = players[i];
                if (p.Id != meId && !p.Bot && p.Team == team) return true;
            }
            return false;
        }

        // TS: voiceChat.ts dòng 552–556 (isMate)
        public static bool IsMate(in VoicePlayer me, in VoicePlayer other) => me.Team.Length > 0 && other.Team == me.Team;
    }

    /// <summary>
    /// Quyết định có đang phát tiếng và có qua bộ đàm không (giữ phím nói / phím bộ đàm / mở micro luôn mà đang có tiếng nói).
    /// Chỉ khi <see cref="SentOn"/> bật thì track micro mới mở và mới có mẫu âm đi ra khỏi máy.
    /// </summary>
    // TS: voiceChat.ts dòng 184–190 (setPtt), 246–258 (refreshTalk)
    public sealed class VoiceTalkGate
    {
        private double _vadUntil;

        public bool PttHeld { get; private set; }
        public bool RadioHeld { get; private set; }
        /// <summary>Đã báo server là đang phát.</summary>
        public bool SentOn { get; private set; }
        public bool SentRadio { get; private set; }

        public void SetPtt(bool down, bool radio)
        {
            if (radio) RadioHeld = down;
            else PttHeld = down;
        }

        public void ReleaseAll()
        {
            PttHeld = false;
            RadioHeld = false;
        }

        /// <summary>Ghi mức âm micro (RMS); vượt ngưỡng thì giữ "đang nói" thêm <see cref="VoiceConstants.VadHangMs"/>.</summary>
        public void ObserveLevel(float rms, double nowMs)
        {
            if (rms > VoiceConstants.VadLevel) _vadUntil = nowMs + VoiceConstants.VadHangMs;
        }

        /// <summary>
        /// Tính lại trạng thái phát. Trả true nếu đổi (cần gửi VoiceTalkMessage); <paramref name="radioChanged"/> báo bộ đàm
        /// vừa bật/tắt (để phát tiếng "tách").
        /// </summary>
        public bool Refresh(bool enabled, bool openMic, bool hasMic, bool hasRadioMates, double nowMs, out bool radioChanged)
        {
            bool radio = RadioHeld && hasRadioMates;
            bool on = hasMic && enabled && (PttHeld || radio || (openMic && nowMs < _vadUntil));
            radioChanged = false;
            if (on == SentOn && (radio && on) == SentRadio) return false;
            bool wasRadio = SentRadio;
            SentOn = on;
            SentRadio = on && radio;
            radioChanged = SentRadio != wasRadio;
            return true;
        }
    }

    /// <summary>Tính cách phát tiếng của một người: chỗ đứng, bộ đàm hay thường, âm lượng.</summary>
    // TS: voiceChat.ts dòng 612–640 (updatePeer)
    public static class VoiceMixer
    {
        /// <summary>
        /// Bộ đàm chỉ có tác dụng với đồng đội; người đã gục không nói được với người còn sống (người đang xem thì nghe hết);
        /// tắt tiếng thì âm lượng 0.
        /// </summary>
        public static VoiceMix Compute(string id, in VoicePlayer me, bool meKnown, in VoicePlayer who, bool whoKnown, bool talkingRadio, UnityEngine.Vector3 position,
            VoiceSettings settings)
        {
            bool mate = meKnown && whoKnown && VoicePeerPlanner.IsMate(me, who);
            bool radio = talkingRadio && mate;
            bool silenced = meKnown && me.Alive && whoKnown && !who.Alive;
            float vol = settings.IsMuted(id) || silenced ? 0f : settings.volume * settings.PeerVolume(id);
            return new VoiceMix(position, radio, vol);
        }
    }
}
