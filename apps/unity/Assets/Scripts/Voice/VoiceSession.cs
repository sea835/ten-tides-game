using System;
using System.Collections.Generic;
using TenTides.Core.Protocol;
using UnityEngine;

namespace TenTides.Voice
{
    /// <summary>Ai đó đang nói (server báo): qua bộ đàm hay nói thường.</summary>
    public readonly struct VoiceTalkInfo
    {
        public readonly bool Radio;
        public VoiceTalkInfo(bool radio) { Radio = radio; }
    }

    /// <summary>
    /// Máy trạng thái bắt tay giọng nói (nối lưới): chọn người để nối, trao offer/answer/ICE qua phòng, dọn kết nối cũ, theo dõi ai
    /// đang nói. Không biết gì về WebRTC thật (qua <see cref="IVoiceLink"/>) hay Colyseus (qua <see cref="IVoiceRoomPort"/>) nên test
    /// được bằng phòng giả. Cùng luật bản web: bên có id nhỏ hơn (so từng ký tự UTF-16) là bên gọi.
    /// </summary>
    // TS: apps/client/src/game/voice/voiceChat.ts dòng 262–460 (sayHello, wanted, select, bắt tay, closePeer)
    public sealed class VoiceSession : IDisposable
    {
        private sealed class Peer
        {
            public string Id;
            public IVoiceLink Link;
            public bool Initiator;
            public bool RemoteSet;
            public double WantedAt;
            public readonly List<VoiceIceCandidate> PendingIce = new List<VoiceIceCandidate>();
        }

        private readonly IVoiceRoomPort _room;
        private readonly Func<IVoiceTransport> _transport;
        private readonly VoiceSettingsStore _settings;
        private readonly Func<double> _nowMs;
        private readonly Dictionary<string, Peer> _peers = new Dictionary<string, Peer>();
        private readonly Dictionary<string, double> _failedAt = new Dictionary<string, double>();
        private readonly Dictionary<string, VoiceTalkInfo> _talking = new Dictionary<string, VoiceTalkInfo>();
        private readonly List<VoicePlayer> _players = new List<VoicePlayer>();
        private readonly List<string> _wanted = new List<string>();
        private readonly List<string> _scratch = new List<string>();
        private bool _helloSent;
        private bool _wasEnabled;

        /// <summary>Số lỗi gửi gói (gói không qua kiểm hợp lệ) để chẩn đoán.</summary>
        public int RejectedSends { get; private set; }

        /// <summary>Có thay đổi mà giao diện cần vẽ lại (ai đó bắt đầu/thôi nói, kết nối đổi).</summary>
        public event Action Changed;

        /// <summary>Đồng đội bấm/thả bộ đàm: true = bắt đầu. Dùng để phát tiếng "tách".</summary>
        public event Action<bool> RadioSquelch;

        public IReadOnlyDictionary<string, VoiceTalkInfo> Talking => _talking;
        public int PeerCount => _peers.Count;

        public VoiceSession(IVoiceRoomPort room, Func<IVoiceTransport> transport, VoiceSettingsStore settings, Func<double> nowMs)
        {
            _room = room;
            _transport = transport;
            _settings = settings;
            _nowMs = nowMs;
            _wasEnabled = settings.Current.enabled;
        }

        public bool HasPeer(string id) => _peers.ContainsKey(id);

        public bool IsTalking(string id) => _talking.ContainsKey(id);

        /// <summary>Có đồng đội là người thật để nói qua bộ đàm không.</summary>
        public bool HasRadioMates()
        {
            _room.GetPlayers(_players);
            return VoicePeerPlanner.HasRadioMates(_room.MyId, _players);
        }

        // ------------------------------------------------------------------------------------------ vòng đời

        /// <summary>Nối lại sau khi rớt mạng: báo mọi người bắt tay lại từ đầu vì kết nối cũ có thể đã chết.</summary>
        // TS: voiceChat.ts dòng 83–95 (hello khi onReconnect)
        public void OnReconnected()
        {
            _helloSent = false;
            SayHello();
        }

        /// <summary>Rời phòng: đóng hết kết nối, quên người đang nói.</summary>
        // TS: voiceChat.ts dòng 113–131 (detach)
        public void Detach()
        {
            foreach (string id in new List<string>(_peers.Keys)) ClosePeer(id, false);
            _talking.Clear();
            _helloSent = false;
            Changed?.Invoke();
        }

        public void Dispose() => Detach();

        // ------------------------------------------------------------------------------------------ chọn người để nối

        // TS: voiceChat.ts dòng 262–270 (sayHello)
        private void SayHello()
        {
            if (!_settings.Current.enabled) return;
            string me = _room.MyId;
            if (string.IsNullOrEmpty(me) || _helloSent) return;
            _helloSent = true;
            ComputeWanted(me);
            for (int i = 0; i < _wanted.Count; i++) Send(VoiceSignals.Hello(_wanted[i]));
        }

        private void ComputeWanted(string me)
        {
            _room.GetPlayers(_players);
            VoicePeerPlanner.Wanted(me, _players, VoiceConstants.MaxPeers, _wanted);
        }

        /// <summary>Gọi mỗi giây: gọi người cần nối, ngắt người không còn cần hoặc đã rời, dọn dấu "đang nói" của người đã thoát.</summary>
        // TS: voiceChat.ts dòng 288–315 (select)
        public void Select()
        {
            string me = _room.MyId;
            if (string.IsNullOrEmpty(me)) return;
            double now = _nowMs();
            bool enabled = _settings.Current.enabled;
            if (enabled && !_helloSent) SayHello();
            if (enabled) ComputeWanted(me);
            else _wanted.Clear();

            for (int i = 0; i < _wanted.Count; i++)
            {
                string id = _wanted[i];
                if (_peers.TryGetValue(id, out Peer p)) p.WantedAt = now;
                else if (string.CompareOrdinal(me, id) < 0 && now - FailedAt(id) > VoiceConstants.RetryMs) Call(id);
            }

            _scratch.Clear();
            foreach (var kv in _peers) _scratch.Add(kv.Key);
            for (int i = 0; i < _scratch.Count; i++)
            {
                string id = _scratch[i];
                if (!_peers.TryGetValue(id, out Peer p)) continue;
                bool gone = !(_room.TryGetPlayer(id, out VoicePlayer who) && who.Connected);
                if (!enabled || gone || now - p.WantedAt > VoiceConstants.LingerMs) ClosePeer(id, !gone && enabled);
            }

            _scratch.Clear();
            foreach (var kv in _talking)
            {
                if (!(_room.TryGetPlayer(kv.Key, out VoicePlayer who) && who.Connected)) _scratch.Add(kv.Key);
            }
            for (int i = 0; i < _scratch.Count; i++) _talking.Remove(_scratch[i]);
            if (_scratch.Count > 0) Changed?.Invoke();
        }

        private double FailedAt(string id) => _failedAt.TryGetValue(id, out double t) ? t : -1e9;

        // ------------------------------------------------------------------------------------------ bắt tay

        private void Send(VoiceSignalMessage m)
        {
            string err = VoiceSignals.Validate(m);
            if (err != null)
            {
                RejectedSends++;
                Debug.LogWarning("[Voice] Bỏ gói bắt tay không hợp lệ: " + err);
                return;
            }
            _room.SendSignal(m);
        }

        private IVoiceLink MakeLink(string id, bool initiator, out Peer peer)
        {
            IVoiceLink link = _transport().CreateLink(id, initiator);
            Peer p = new Peer { Id = id, Link = link, Initiator = initiator, WantedAt = _nowMs() };
            peer = p;
            link.SetHandlers(
                c =>
                {
                    if (CurrentIs(id, p)) Send(VoiceSignals.Ice(id, c));
                },
                () =>
                {
                    if (!CurrentIs(id, p)) return;
                    _failedAt[id] = _nowMs();
                    ClosePeer(id, false);
                });
            _peers[id] = p;
            return link;
        }

        private bool CurrentIs(string id, Peer p) => _peers.TryGetValue(id, out Peer cur) && ReferenceEquals(cur, p);

        /// <summary>Bên id nhỏ hơn gọi: tạo offer rồi gửi.</summary>
        // TS: voiceChat.ts dòng 348–362 (call)
        private void Call(string id)
        {
            IVoiceLink link;
            Peer p;
            try
            {
                link = MakeLink(id, true, out p);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Voice] Không tạo được kết nối giọng nói: " + e.Message);
                _failedAt[id] = _nowMs();
                return;
            }
            link.CreateOffer(
                sdp =>
                {
                    if (!CurrentIs(id, p) || string.IsNullOrEmpty(sdp)) return;
                    Send(VoiceSignals.Offer(id, sdp));
                },
                () => Fail(id, p));
        }

        private void Fail(string id, Peer p)
        {
            if (!CurrentIs(id, p)) return;
            _failedAt[id] = _nowMs();
            ClosePeer(id, false);
        }

        /// <summary>Xử lý gói bắt tay server chuyển tới.</summary>
        // TS: voiceChat.ts dòng 364–432 (onSignal)
        public void OnSignal(VoiceSignalRelay relay)
        {
            if (!VoiceSignals.TryParse(relay, out VoiceSignal m)) return;
            string me = _room.MyId;
            string from = m.From;
            if (string.IsNullOrEmpty(from) || from == me) return;
            if (!_settings.Current.enabled)
            {
                // Đã tắt giọng nói: từ chối để bên kia khỏi chờ.
                if (m.Kind == VoiceSignalMessage.KindValues.Offer) Send(VoiceSignals.Bye(from));
                return;
            }

            switch (m.Kind)
            {
                case VoiceSignalMessage.KindValues.Hello:
                    // Bên kia mới vào lại: bỏ kết nối cũ; mình là bên gọi thì lần chọn sau gọi lại ngay.
                    if (_peers.ContainsKey(from)) ClosePeer(from, false);
                    _failedAt.Remove(from);
                    return;

                case VoiceSignalMessage.KindValues.Bye:
                    if (_peers.ContainsKey(from)) ClosePeer(from, false);
                    _failedAt[from] = _nowMs() + VoiceConstants.ByeBackoffMs;
                    return;

                case VoiceSignalMessage.KindValues.Offer:
                    OnOffer(from, m.Sdp);
                    return;

                case VoiceSignalMessage.KindValues.Answer:
                {
                    if (!_peers.TryGetValue(from, out Peer p) || !p.Initiator || p.RemoteSet) return;
                    p.Link.AcceptAnswer(
                        m.Sdp,
                        () =>
                        {
                            if (!CurrentIs(from, p)) return;
                            p.RemoteSet = true;
                            FlushIce(p);
                        },
                        () => { if (CurrentIs(from, p)) ClosePeer(from, false); });
                    return;
                }

                case VoiceSignalMessage.KindValues.Ice:
                {
                    if (!_peers.TryGetValue(from, out Peer p)) return;
                    if (!p.RemoteSet)
                    {
                        if (p.PendingIce.Count < VoiceConstants.PendingIceMax) p.PendingIce.Add(m.Ice);
                        return;
                    }
                    p.Link.AddRemoteCandidate(m.Ice);
                    return;
                }
            }
        }

        private void OnOffer(string from, string sdp)
        {
            if (_peers.ContainsKey(from)) ClosePeer(from, false);
            if (_peers.Count >= VoiceConstants.MaxPeers + VoiceConstants.AcceptSlack)
            {
                Send(VoiceSignals.Bye(from));
                return;
            }
            IVoiceLink link;
            Peer p;
            try
            {
                link = MakeLink(from, false, out p);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Voice] Không tạo được kết nối giọng nói: " + e.Message);
                return;
            }
            link.AcceptOffer(
                sdp,
                () =>
                {
                    if (CurrentIs(from, p)) p.RemoteSet = true;
                },
                answer =>
                {
                    if (!CurrentIs(from, p) || string.IsNullOrEmpty(answer)) return;
                    Send(VoiceSignals.Answer(from, answer));
                    FlushIce(p);
                },
                () => { if (CurrentIs(from, p)) ClosePeer(from, false); });
        }

        private void FlushIce(Peer p)
        {
            for (int i = 0; i < p.PendingIce.Count; i++) p.Link.AddRemoteCandidate(p.PendingIce[i]);
            p.PendingIce.Clear();
        }

        // TS: voiceChat.ts dòng 439–458 (closePeer)
        private void ClosePeer(string id, bool tell)
        {
            if (!_peers.TryGetValue(id, out Peer p)) return;
            _peers.Remove(id);
            if (tell) Send(VoiceSignals.Bye(id));
            try { p.Link.Dispose(); }
            catch (Exception e) { Debug.LogWarning("[Voice] Lỗi khi đóng kết nối: " + e.Message); }
            Changed?.Invoke();
        }

        // ------------------------------------------------------------------------------------------ báo đang nói

        /// <summary>Server báo ai đó bắt đầu/thôi nói.</summary>
        // TS: voiceChat.ts dòng 541–550 (onTalk)
        public void OnTalk(VoiceTalkBroadcast m)
        {
            if (m == null || string.IsNullOrEmpty(m.from)) return;
            bool before = _talking.TryGetValue(m.from, out VoiceTalkInfo prev) && prev.Radio;
            if (m.on) _talking[m.from] = new VoiceTalkInfo(m.radio);
            else _talking.Remove(m.from);
            bool nowRadio = m.on && m.radio;
            // Đồng đội bấm / thả bộ đàm: tiếng "tách" (người đã tắt tiếng thì thôi).
            if (before != nowRadio && IsMate(m.from) && !_settings.Current.IsMuted(m.from)) RadioSquelch?.Invoke(nowRadio);
            Changed?.Invoke();
        }

        private bool IsMate(string id)
        {
            return _room.TryGetPlayer(_room.MyId, out VoicePlayer me) && _room.TryGetPlayer(id, out VoicePlayer other) && VoicePeerPlanner.IsMate(me, other);
        }

        // ------------------------------------------------------------------------------------------ cài đặt

        /// <summary>Cài đặt đổi: tắt giọng nói thì ngắt hết (có báo bye), bật lại thì chào lại mọi người.</summary>
        // TS: voiceChat.ts dòng 531–539 (onSettings)
        public void OnSettingsChanged()
        {
            bool enabled = _settings.Current.enabled;
            if (!enabled)
            {
                foreach (string id in new List<string>(_peers.Keys)) ClosePeer(id, true);
            }
            else if (!_wasEnabled)
            {
                _helloSent = false;
            }
            _wasEnabled = enabled;
            Changed?.Invoke();
        }

        // ------------------------------------------------------------------------------------------ mỗi khung

        /// <summary>Đặt lại chỗ phát tiếng và âm lượng cho từng kết nối (gọi ~20 lần/giây).</summary>
        // TS: voiceChat.ts dòng 568–640 (update, updatePeer)
        public void UpdateMixes()
        {
            if (_peers.Count == 0) return;
            string meId = _room.MyId;
            bool meKnown = _room.TryGetPlayer(meId, out VoicePlayer me);
            VoiceSettings set = _settings.Current;
            foreach (var kv in _peers)
            {
                string id = kv.Key;
                bool whoKnown = _room.TryGetPlayer(id, out VoicePlayer who);
                Vector3 pos;
                if (!_room.TryGetBodyPosition(id, out pos)) pos = Vector3.zero;
                pos.y += 1.6f;
                bool radio = _talking.TryGetValue(id, out VoiceTalkInfo t) && t.Radio;
                VoiceMix mix = VoiceMixer.Compute(id, me, meKnown, who, whoKnown, radio, pos, set);
                kv.Value.Link.ApplyMix(in mix);
            }
        }
    }
}
