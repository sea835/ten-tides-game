using System;
using System.Collections.Generic;
using TenTides.Core.Protocol;
using TenTides.Voice;
using UnityEngine;

namespace TenTides.Tests.EditMode.Voice
{
    /// <summary>Kết nối giọng nói giả: ghi lại mọi lời gọi và trả SDP giả đồng bộ.</summary>
    internal sealed class FakeLink : IVoiceLink
    {
        public readonly string Owner;
        public readonly string Peer;
        public readonly bool Initiator;
        public bool Disposed;
        public Action<VoiceIceCandidate> OnIce;
        public Action OnFailed;
        public readonly List<VoiceIceCandidate> RemoteCandidates = new List<VoiceIceCandidate>();
        public readonly List<VoiceMix> Mixes = new List<VoiceMix>();
        public string RemoteSdp;
        public string RemoteAnswer;
        public bool RemoteSet;
        /// <summary>Đặt true để lời gọi bắt tay báo lỗi thay vì thành công.</summary>
        public bool FailHandshake;
        /// <summary>Giữ lại các gọi lại để test chạy chúng sau (mô phỏng bất đồng bộ).</summary>
        public bool Defer;
        public readonly List<Action> Deferred = new List<Action>();
        /// <summary>SDP offer tuỳ ý (vd quá lớn) thay cho SDP giả mặc định.</summary>
        public string OfferOverride;

        public FakeLink(string owner, string peer, bool initiator)
        {
            Owner = owner;
            Peer = peer;
            Initiator = initiator;
        }

        public void SetHandlers(Action<VoiceIceCandidate> onLocalIce, Action onFailed)
        {
            OnIce = onLocalIce;
            OnFailed = onFailed;
        }

        private void Do(Action a)
        {
            if (Defer) Deferred.Add(a);
            else a();
        }

        public void RunDeferred()
        {
            var copy = new List<Action>(Deferred);
            Deferred.Clear();
            foreach (Action a in copy) a();
        }

        public void CreateOffer(Action<string> onOffer, Action onError)
        {
            Do(() =>
            {
                if (FailHandshake) onError();
                else onOffer(OfferOverride ?? "offer:" + Owner + ">" + Peer);
            });
        }

        public void AcceptOffer(string sdp, Action onRemoteSet, Action<string> onAnswer, Action onError)
        {
            Do(() =>
            {
                if (FailHandshake)
                {
                    onError();
                    return;
                }
                RemoteSdp = sdp;
                RemoteSet = true;
                onRemoteSet();
                onAnswer("answer:" + Owner + ">" + Peer);
            });
        }

        public void AcceptAnswer(string sdp, Action onDone, Action onError)
        {
            Do(() =>
            {
                if (FailHandshake)
                {
                    onError();
                    return;
                }
                RemoteAnswer = sdp;
                RemoteSet = true;
                onDone();
            });
        }

        public void AddRemoteCandidate(VoiceIceCandidate candidate) => RemoteCandidates.Add(candidate);

        public void ApplyMix(in VoiceMix mix) => Mixes.Add(mix);

        public void Dispose() => Disposed = true;
    }

    internal sealed class FakeTransport : IVoiceTransport
    {
        public readonly string Owner;
        public readonly List<FakeLink> Links = new List<FakeLink>();
        public bool Sending;
        public int Pushed;
        public bool ThrowOnCreate;
        public bool FailNewLinks;
        public bool DeferNewLinks;
        public string OfferOverride;

        public FakeTransport(string owner) { Owner = owner; }

        public IVoiceLink CreateLink(string peerId, bool initiator)
        {
            if (ThrowOnCreate) throw new InvalidOperationException("webrtc không có");
            var l = new FakeLink(Owner, peerId, initiator) { FailHandshake = FailNewLinks, Defer = DeferNewLinks, OfferOverride = OfferOverride };
            Links.Add(l);
            return l;
        }

        public FakeLink LinkTo(string peer)
        {
            for (int i = Links.Count - 1; i >= 0; i--) if (Links[i].Peer == peer) return Links[i];
            return null;
        }

        public void SetSending(bool on) => Sending = on;
        public void PushMic(float[] samples, int count, int sampleRate) => Pushed += count;
        public void Dispose() { }
    }

    /// <summary>Phòng giả: danh sách người chơi, vị trí, và nơi gửi gói đi.</summary>
    internal sealed class FakeRoom : IVoiceRoomPort
    {
        public string Me;
        public readonly Dictionary<string, VoicePlayer> Players = new Dictionary<string, VoicePlayer>();
        public readonly List<string> Order = new List<string>();
        public readonly Dictionary<string, Vector3> Bodies = new Dictionary<string, Vector3>();
        public readonly List<VoiceSignalMessage> Signals = new List<VoiceSignalMessage>();
        public readonly List<VoiceTalkMessage> Talks = new List<VoiceTalkMessage>();
        public Action<VoiceSignalMessage> OnSignal;

        public FakeRoom(string me) { Me = me; }

        public string MyId => Me;

        public void Add(string id, string team = "", bool bot = false, bool connected = true, bool alive = true, double x = 0, double z = 0, string name = null)
        {
            Players[id] = new VoicePlayer(id, name ?? id, team, bot, connected, alive, x, z);
            if (!Order.Contains(id)) Order.Add(id);
            Bodies[id] = new Vector3((float)-x, 0f, (float)z);
        }

        public bool TryGetPlayer(string id, out VoicePlayer player) => Players.TryGetValue(id ?? "", out player);

        public void GetPlayers(List<VoicePlayer> into)
        {
            into.Clear();
            foreach (string id in Order) into.Add(Players[id]);
        }

        public bool TryGetBodyPosition(string id, out Vector3 position) => Bodies.TryGetValue(id, out position);

        public void SendSignal(VoiceSignalMessage m)
        {
            Signals.Add(m);
            OnSignal?.Invoke(m);
        }

        public void SendTalk(VoiceTalkMessage m) => Talks.Add(m);

        public int CountSignals(string kind, string to = null)
        {
            int n = 0;
            foreach (VoiceSignalMessage m in Signals) if (m.kind == kind && (to == null || m.to == to)) n++;
            return n;
        }
    }

    /// <summary>Một người chơi giả đầy đủ: phòng + cài đặt + transport + phiên.</summary>
    internal sealed class Peer
    {
        public readonly string Id;
        public readonly FakeRoom Room;
        public readonly FakeTransport Transport;
        public readonly VoiceSettingsStore Settings;
        public readonly VoiceSession Session;
        public readonly Clock Time;

        public Peer(string id, Clock clock)
        {
            Id = id;
            Time = clock;
            Room = new FakeRoom(id);
            Transport = new FakeTransport(id);
            Settings = new VoiceSettingsStore(new MemoryVoiceStorage());
            Session = new VoiceSession(Room, () => Transport, Settings, () => clock.Ms);
        }
    }

    internal sealed class Clock
    {
        public double Ms = 1_000_000;
        public void Advance(double ms) => Ms += ms;
    }

    /// <summary>Server giả đúng luật battle/voice.ts: chỉ chuyển cho người thật đang nối mạng, thêm from, không gửi cho chính mình.</summary>
    internal sealed class FakeServer
    {
        public readonly Dictionary<string, Peer> Peers = new Dictionary<string, Peer>();
        public readonly List<string> Log = new List<string>();
        /// <summary>Số gói đã bị server bỏ (người nhận không tồn tại / là máy / mất kết nối).</summary>
        public int Dropped;

        public Peer Join(string id, Clock clock, string team = "", double x = 0, double z = 0)
        {
            var p = new Peer(id, clock);
            Peers[id] = p;
            foreach (Peer other in Peers.Values)
            {
                if (other == p) continue;
                p.Room.Add(other.Id, other.Room.Players[other.Id].Team, false, true, true, other.Room.Players[other.Id].X, other.Room.Players[other.Id].Z);
            }
            p.Room.Add(id, team, false, true, true, x, z);
            foreach (Peer other in Peers.Values)
            {
                if (other != p) other.Room.Add(id, team, false, true, true, x, z);
            }
            p.Room.OnSignal = m => Relay(id, m);
            return p;
        }

        /// <summary>Đổi cờ nối mạng / còn sống của một người trong mọi phòng giả.</summary>
        public void Set(string id, bool? connected = null, bool? alive = null)
        {
            foreach (Peer peer in Peers.Values)
            {
                VoicePlayer p = peer.Room.Players[id];
                peer.Room.Players[id] = new VoicePlayer(p.Id, p.Name, p.Team, p.Bot, connected ?? p.Connected, alive ?? p.Alive, p.X, p.Z, p.Prone, p.Crouching);
            }
        }

        public static VoiceSignalRelay ToRelay(string from, VoiceSignalMessage m)
        {
            return new VoiceSignalRelay
            {
                kind = m.kind,
                from = from,
                sdp = m.sdp,
                candidate = m.candidate,
                sdpMid = m.sdpMid,
                sdpMLineIndex = m.sdpMLineIndex.HasValue ? (double?)m.sdpMLineIndex.Value : null,
            };
        }

        private void Relay(string from, VoiceSignalMessage m)
        {
            Log.Add(from + " -> " + m.to + ": " + m.kind);
            if (m.to == from || !Peers.TryGetValue(m.to, out Peer target) || !target.Room.Players[target.Id].Connected)
            {
                Dropped++;
                return;
            }
            target.Session.OnSignal(ToRelay(from, m));
        }

        public void BroadcastTalk(string from, bool on, bool radio)
        {
            foreach (Peer p in Peers.Values)
            {
                if (p.Id == from) continue;
                p.Session.OnTalk(new VoiceTalkBroadcast { from = from, on = on, radio = on && radio });
            }
        }
    }
}
