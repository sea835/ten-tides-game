using System;
using System.Collections.Generic;
using TenTides.Core.Protocol;
using UnityEngine;

namespace TenTides.Voice
{
    /// <summary>Phần trạng thái người chơi mà giọng nói cần (đọc từ PlayerState; toạ độ theo hệ web).</summary>
    public readonly struct VoicePlayer
    {
        public readonly string Id;
        public readonly string Name;
        public readonly string Team;
        public readonly bool Bot;
        public readonly bool Connected;
        public readonly bool Alive;
        public readonly double X;
        public readonly double Z;
        public readonly bool Prone;
        public readonly bool Crouching;

        public VoicePlayer(string id, string name, string team, bool bot, bool connected, bool alive, double x, double z, bool prone = false, bool crouching = false)
        {
            Id = id;
            Name = name ?? "";
            Team = team ?? "";
            Bot = bot;
            Connected = connected;
            Alive = alive;
            X = x;
            Z = z;
            Prone = prone;
            Crouching = crouching;
        }
    }

    /// <summary>Cách phát tiếng của một người cho khung hiện tại: chỗ họ đứng (Unity), nghe thường hay qua bộ đàm, âm lượng.</summary>
    public readonly struct VoiceMix
    {
        public readonly Vector3 Position;
        public readonly bool Radio;
        /// <summary>0 nếu bị tắt tiếng hoặc đã gục (người còn sống không nghe người chết); ngược lại âm lượng (0–1.5).</summary>
        public readonly float Volume;

        public VoiceMix(Vector3 position, bool radio, float volume)
        {
            Position = position;
            Radio = radio;
            Volume = volume;
        }
    }

    /// <summary>Cầu nối tới phòng Colyseus: ai là mình, danh sách người chơi, gửi gói. Có bản giả để test.</summary>
    public interface IVoiceRoomPort
    {
        /// <summary>Id người chơi của mình ("" nếu chưa biết).</summary>
        string MyId { get; }

        bool TryGetPlayer(string id, out VoicePlayer player);

        /// <summary>Điền toàn bộ người chơi vào <paramref name="into"/> (xoá danh sách cũ).</summary>
        void GetPlayers(List<VoicePlayer> into);

        /// <summary>Vị trí đang vẽ của người đó (chân, toạ độ Unity). False nếu không thấy thân.</summary>
        bool TryGetBodyPosition(string id, out Vector3 position);

        /// <summary>Gửi gói bắt tay (đã qua <see cref="VoiceSignals.Validate"/>).</summary>
        void SendSignal(VoiceSignalMessage m);

        void SendTalk(VoiceTalkMessage m);
    }

    /// <summary>Một kết nối giọng nói tới một người (RTCPeerConnection). Mọi gọi lại chạy trên luồng chính.</summary>
    public interface IVoiceLink : IDisposable
    {
        /// <summary>Ứng viên ICE cục bộ vừa có / kết nối hỏng hoặc đóng.</summary>
        void SetHandlers(Action<VoiceIceCandidate> onLocalIce, Action onFailed);

        /// <summary>Bên gọi: tạo offer và đặt làm local description; trả SDP qua <paramref name="onOffer"/>.</summary>
        void CreateOffer(Action<string> onOffer, Action onError);

        /// <summary>Bên nhận: đặt offer làm remote description (báo <paramref name="onRemoteSet"/>), rồi tạo và đặt answer.</summary>
        void AcceptOffer(string sdp, Action onRemoteSet, Action<string> onAnswer, Action onError);

        /// <summary>Bên gọi nhận answer.</summary>
        void AcceptAnswer(string sdp, Action onDone, Action onError);

        /// <summary>Thêm ứng viên ICE của bên kia (chỉ gọi sau khi đã đặt remote description).</summary>
        void AddRemoteCandidate(VoiceIceCandidate candidate);

        /// <summary>Đặt chỗ phát tiếng, chế độ nghe và âm lượng (gọi ~20 lần/giây).</summary>
        void ApplyMix(in VoiceMix mix);
    }

    /// <summary>Lớp truyền tải giọng nói: tạo kết nối và nhận âm thanh micro để gửi đi.</summary>
    public interface IVoiceTransport : IDisposable
    {
        IVoiceLink CreateLink(string peerId, bool initiator);

        /// <summary>Bật/tắt gửi tiếng. Tắt thì track đi im lặng và không đẩy mẫu nào lên.</summary>
        void SetSending(bool on);

        /// <summary>Đẩy mẫu micro (mono, float −1..1) lên track gửi. Chỉ được gọi khi đang gửi.</summary>
        void PushMic(float[] samples, int count, int sampleRate);
    }
}
