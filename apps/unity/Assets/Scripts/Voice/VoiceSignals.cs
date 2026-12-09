using System;
using System.Collections.Generic;
using TenTides.Core.Protocol;

namespace TenTides.Voice
{
    /// <summary>Một ứng viên ICE (candidate, sdpMid, sdpMLineIndex), dạng trung lập không phụ thuộc WebRTC.</summary>
    public readonly struct VoiceIceCandidate : IEquatable<VoiceIceCandidate>
    {
        public readonly string Candidate;
        public readonly string SdpMid;
        public readonly int? SdpMLineIndex;

        public VoiceIceCandidate(string candidate, string sdpMid, int? sdpMLineIndex)
        {
            Candidate = candidate ?? "";
            SdpMid = sdpMid;
            SdpMLineIndex = sdpMLineIndex;
        }

        public bool Equals(VoiceIceCandidate o) => Candidate == o.Candidate && SdpMid == o.SdpMid && SdpMLineIndex == o.SdpMLineIndex;
        public override bool Equals(object obj) => obj is VoiceIceCandidate o && Equals(o);
        public override int GetHashCode() => Candidate.GetHashCode();
    }

    /// <summary>Gói bắt tay server chuyển xuống, đã chuẩn hoá (kind hợp lệ, from không rỗng).</summary>
    public readonly struct VoiceSignal
    {
        public readonly string Kind;
        public readonly string From;
        public readonly string Sdp;
        public readonly VoiceIceCandidate Ice;

        public VoiceSignal(string kind, string from, string sdp, VoiceIceCandidate ice)
        {
            Kind = kind;
            From = from;
            Sdp = sdp;
            Ice = ice;
        }
    }

    /// <summary>
    /// Dựng và đọc gói bắt tay giọng nói đúng định dạng bản web (VoiceSignalMessage / VoiceSignalRelay) và gói báo nói
    /// (VoiceTalkMessage / VoiceTalkBroadcast). Gói gửi đi luôn qua <see cref="MessageValidator"/> trước khi ra ngoài.
    /// </summary>
    // TS: packages/protocol/src/voice.ts dòng 21–50
    public static class VoiceSignals
    {
        public static VoiceSignalMessage Offer(string to, string sdp) => new VoiceSignalMessage { kind = VoiceSignalMessage.KindValues.Offer, to = to, sdp = sdp };

        public static VoiceSignalMessage Answer(string to, string sdp) => new VoiceSignalMessage { kind = VoiceSignalMessage.KindValues.Answer, to = to, sdp = sdp };

        // TS: voiceChat.ts dòng 330 (gửi ice: candidate, sdpMid, sdpMLineIndex)
        public static VoiceSignalMessage Ice(string to, VoiceIceCandidate c) => new VoiceSignalMessage
        {
            kind = VoiceSignalMessage.KindValues.Ice,
            to = to,
            candidate = c.Candidate,
            sdpMid = c.SdpMid,
            sdpMLineIndex = c.SdpMLineIndex,
        };

        public static VoiceSignalMessage Hello(string to) => new VoiceSignalMessage { kind = VoiceSignalMessage.KindValues.Hello, to = to };

        public static VoiceSignalMessage Bye(string to) => new VoiceSignalMessage { kind = VoiceSignalMessage.KindValues.Bye, to = to };

        public static VoiceTalkMessage Talk(bool on, bool radio) => new VoiceTalkMessage { on = on, radio = radio };

        /// <summary>Lỗi của gói (null nếu hợp lệ), cùng luật với zod ở server.</summary>
        public static string Validate(VoiceSignalMessage m) => MessageValidator.Validate(m);

        /// <summary>Chuẩn hoá gói nhận từ server. Null nếu sai dạng (bản web cũng bỏ qua các gói này).</summary>
        // TS: voiceChat.ts dòng 364–372 (onSignal: kiểm m và from)
        public static bool TryParse(VoiceSignalRelay m, out VoiceSignal signal)
        {
            signal = default;
            if (m == null || string.IsNullOrEmpty(m.from) || string.IsNullOrEmpty(m.kind)) return false;
            switch (m.kind)
            {
                case VoiceSignalRelay.KindValues.Offer:
                case VoiceSignalRelay.KindValues.Answer:
                    if (string.IsNullOrEmpty(m.sdp)) return false;
                    signal = new VoiceSignal(m.kind, m.from, m.sdp, default);
                    return true;
                case VoiceSignalRelay.KindValues.Ice:
                    if (m.candidate == null) return false;
                    int? line = null;
                    if (m.sdpMLineIndex.HasValue)
                    {
                        double d = m.sdpMLineIndex.Value;
                        if (double.IsNaN(d) || d < 0 || d > int.MaxValue) return false;
                        line = (int)d;
                    }
                    signal = new VoiceSignal(m.kind, m.from, null, new VoiceIceCandidate(m.candidate, m.sdpMid, line));
                    return true;
                case VoiceSignalRelay.KindValues.Hello:
                case VoiceSignalRelay.KindValues.Bye:
                    signal = new VoiceSignal(m.kind, m.from, null, default);
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>
        /// Dict gửi lên đúng như Room.Send sẽ mã hoá msgpack (bỏ field optional rỗng). Tiện cho test đối chiếu với zod.
        /// </summary>
        public static Dictionary<string, object> ToWire(VoiceSignalMessage m) => m.ToWire();
    }
}
