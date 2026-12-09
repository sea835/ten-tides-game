using System;
using System.Collections.Generic;

namespace TenTides.Voice
{
    public enum VoiceHudRowKind
    {
        /// <summary>Mình đang nói thường.</summary>
        MeSpeaking,
        /// <summary>Mình đang nói qua bộ đàm.</summary>
        MeRadio,
        /// <summary>Lỗi micro.</summary>
        Error,
        /// <summary>Gợi ý phím.</summary>
        Hint,
        /// <summary>Người khác đang nói.</summary>
        Talker,
        /// <summary>Người khác đang nói qua bộ đàm.</summary>
        TalkerRadio,
    }

    public readonly struct VoiceHudRow
    {
        public readonly VoiceHudRowKind Kind;
        public readonly string Text;
        public readonly string Id;

        public VoiceHudRow(VoiceHudRowKind kind, string text, string id = "")
        {
            Kind = kind;
            Text = text;
            Id = id;
        }
    }

    /// <summary>Dấu cạnh tên trong bảng điểm.</summary>
    public enum VoiceMark
    {
        None,
        Speaking,
        Radio,
        Muted,
    }

    /// <summary>Dựng các dòng HUD giọng nói (góc trái: micro của mình, gợi ý phím, danh sách người đang nói).</summary>
    // TS: apps/client/src/game/voice/VoiceChat.tsx dòng 58–95 (VoiceTalkers, SpeakingMark)
    public static class VoiceHudModel
    {
        public static void Build(VoiceSettings set, bool sentOn, bool sentRadio, string micError, IReadOnlyDictionary<string, VoiceTalkInfo> talking,
            Func<string, string> nameOf, List<VoiceHudRow> rows)
        {
            rows.Clear();
            if (!set.enabled) return;
            if (sentOn)
            {
                rows.Add(new VoiceHudRow(sentRadio ? VoiceHudRowKind.MeRadio : VoiceHudRowKind.MeSpeaking,
                    VoiceText.Get(sentRadio ? "voice.hud.radio" : "voice.hud.speaking")));
            }
            else if (!string.IsNullOrEmpty(micError))
            {
                rows.Add(new VoiceHudRow(VoiceHudRowKind.Error, micError));
            }
            else
            {
                string first = set.openMic ? VoiceText.Get("voice.hud.hintOpen") : VoiceText.Format("voice.hud.hintPtt", VoiceKeys.Label(set.pttKey));
                rows.Add(new VoiceHudRow(VoiceHudRowKind.Hint, first + " · " + VoiceText.Format("voice.hud.hintRadio", VoiceKeys.Label(set.radioKey))));
            }
            foreach (var kv in talking)
            {
                string name = nameOf(kv.Key);
                if (name == null || set.IsMuted(kv.Key)) continue;
                rows.Add(new VoiceHudRow(kv.Value.Radio ? VoiceHudRowKind.TalkerRadio : VoiceHudRowKind.Talker, name, kv.Key));
            }
        }

        /// <summary>Dấu đang nói / đã tắt tiếng cạnh tên một người (kể cả mình: <paramref name="isMe"/>).</summary>
        public static VoiceMark MarkFor(string id, VoiceSettings set, IReadOnlyDictionary<string, VoiceTalkInfo> talking, bool isMe, bool sentOn, bool sentRadio)
        {
            if (set.IsMuted(id)) return VoiceMark.Muted;
            if (isMe) return sentOn ? (sentRadio ? VoiceMark.Radio : VoiceMark.Speaking) : VoiceMark.None;
            if (!talking.TryGetValue(id, out VoiceTalkInfo t)) return VoiceMark.None;
            return t.Radio ? VoiceMark.Radio : VoiceMark.Speaking;
        }
    }
}
