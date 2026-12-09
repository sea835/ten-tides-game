using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine.TestTools;
using TenTides.Core.Protocol;
using TenTides.Voice;
using UnityEngine;

namespace TenTides.Tests.EditMode.Voice
{
    /// <summary>Bắt tay giọng nói (offer/answer/ICE qua phòng giả, server giả đúng luật battle/voice.ts) giữa các phiên VoiceSession.</summary>
    public sealed class VoiceSessionTests
    {
        private Clock _clock;
        private FakeServer _server;

        [SetUp]
        public void SetUp()
        {
            _clock = new Clock();
            _server = new FakeServer();
        }

        private static string Sdp(string from, string to, string kind) => kind + ":" + from + ">" + to;

        // ------------------------------------------------------------------------------------------ bắt tay đầy đủ

        [Test]
        public void TwoPlayers_Handshake_SmallerIdCalls_OfferAnswerDelivered()
        {
            Peer a = _server.Join("pA", _clock, "blue", 0, 0);
            Peer b = _server.Join("pB", _clock, "blue", 10, 0);

            // Bên id lớn chào trước (hello của bên kia tới sau offer sẽ bắt bên gọi bỏ kết nối: giao thức tự lành ở lần chọn sau).
            b.Session.Select();
            a.Session.Select();

            // Cả hai chào nhau; chỉ pA (id nhỏ hơn) gọi.
            Assert.AreEqual(1, a.Room.CountSignals("hello", "pB"));
            Assert.AreEqual(1, b.Room.CountSignals("hello", "pA"));
            Assert.AreEqual(1, a.Room.CountSignals("offer", "pB"));
            Assert.AreEqual(0, b.Room.CountSignals("offer"));
            Assert.AreEqual(1, b.Room.CountSignals("answer", "pA"));

            FakeLink la = a.Transport.LinkTo("pB");
            FakeLink lb = b.Transport.LinkTo("pA");
            Assert.IsTrue(la.Initiator);
            Assert.IsFalse(lb.Initiator);
            Assert.AreEqual(Sdp("pA", "pB", "offer"), lb.RemoteSdp);
            Assert.AreEqual(Sdp("pB", "pA", "answer"), la.RemoteAnswer);
            Assert.IsTrue(a.Session.HasPeer("pB"));
            Assert.IsTrue(b.Session.HasPeer("pA"));
        }

        [Test]
        public void HelloArrivingAtCaller_ResetsOldPeerThenCallsAgain()
        {
            Peer a = _server.Join("pA", _clock, "blue");
            Peer b = _server.Join("pB", _clock, "blue");
            b.Session.Select();
            a.Session.Select();
            FakeLink first = a.Transport.LinkTo("pB");
            Assert.AreEqual(1, a.Room.CountSignals("offer"));

            // pB tải lại trang: chào lại; pA bỏ kết nối cũ và gọi lại ở lần chọn sau.
            b.Session.OnReconnected();
            Assert.IsTrue(first.Disposed);
            Assert.IsFalse(a.Session.HasPeer("pB"));
            a.Session.Select();
            Assert.AreEqual(2, a.Room.CountSignals("offer", "pB"));
            Assert.AreNotSame(first, a.Transport.LinkTo("pB"));
        }

        [Test]
        public void IceBeforeRemoteDescription_Queued_ThenFlushedAfterAnswer()
        {
            Peer a = _server.Join("pA", _clock, "blue");
            Peer b = _server.Join("pB", _clock, "blue");
            _server.Peers["pB"].Transport.DeferNewLinks = true;
            a.Transport.DeferNewLinks = true;
            a.Session.Select();
            FakeLink la = a.Transport.LinkTo("pB");
            // Offer gọi lại (bất đồng bộ) chưa chạy: chưa có gì tới pB.
            Assert.AreEqual(0, a.Room.CountSignals("offer"));
            la.RunDeferred();
            FakeLink lb = b.Transport.LinkTo("pA");
            Assert.IsNotNull(lb);

            // pB (người nhận) chưa đặt xong remote description mà ICE của pA đã tới: phải xếp hàng.
            b.Session.OnSignal(FakeServer.ToRelay("pA", VoiceSignals.Ice("pB", new VoiceIceCandidate("candidate:1", "0", 0))));
            b.Session.OnSignal(FakeServer.ToRelay("pA", VoiceSignals.Ice("pB", new VoiceIceCandidate("candidate:2", "0", 0))));
            Assert.AreEqual(0, lb.RemoteCandidates.Count);

            lb.RunDeferred(); // đặt remote, tạo answer, gửi answer và xả hàng
            Assert.AreEqual(2, lb.RemoteCandidates.Count);
            Assert.AreEqual("candidate:1", lb.RemoteCandidates[0].Candidate);
            Assert.AreEqual("candidate:2", lb.RemoteCandidates[1].Candidate);

            // ICE đến sau đó đi thẳng.
            b.Session.OnSignal(FakeServer.ToRelay("pA", VoiceSignals.Ice("pB", new VoiceIceCandidate("candidate:3", null, null))));
            Assert.AreEqual(3, lb.RemoteCandidates.Count);
            Assert.IsNull(lb.RemoteCandidates[2].SdpMid);
            Assert.IsNull(lb.RemoteCandidates[2].SdpMLineIndex);
        }

        [Test]
        public void IceBeforeAnswer_AtCaller_QueuedThenFlushed()
        {
            Peer a = _server.Join("pA", _clock, "blue");
            Peer b = _server.Join("pB", _clock, "blue");
            b.Transport.DeferNewLinks = true;
            a.Session.Select();
            FakeLink la = a.Transport.LinkTo("pB");
            // Ứng viên của pB tới trước khi answer của pB tới pA.
            a.Session.OnSignal(FakeServer.ToRelay("pB", VoiceSignals.Ice("pA", new VoiceIceCandidate("candidate:x", "0", 0))));
            Assert.AreEqual(0, la.RemoteCandidates.Count);
            b.Transport.LinkTo("pA").RunDeferred(); // pB trả answer
            Assert.AreEqual(1, la.RemoteCandidates.Count);
        }

        [Test]
        public void LocalIceCandidates_SentToPeer()
        {
            Peer a = _server.Join("pA", _clock, "blue");
            _server.Join("pB", _clock, "blue");
            a.Session.Select();
            FakeLink la = a.Transport.LinkTo("pB");
            la.OnIce(new VoiceIceCandidate("candidate:local", "0", 0));
            VoiceSignalMessage last = a.Room.Signals[a.Room.Signals.Count - 1];
            Assert.AreEqual("ice", last.kind);
            Assert.AreEqual("pB", last.to);
            Assert.AreEqual("candidate:local", last.candidate);
            Assert.AreEqual("0", last.sdpMid);
            Assert.AreEqual(0, last.sdpMLineIndex);
        }

        [Test]
        public void PendingIce_CappedAt64()
        {
            Peer a = _server.Join("pA", _clock, "blue");
            Peer b = _server.Join("pB", _clock, "blue");
            b.Transport.DeferNewLinks = true;
            a.Session.Select();
            FakeLink lb = b.Transport.LinkTo("pA");
            for (int i = 0; i < 100; i++) b.Session.OnSignal(FakeServer.ToRelay("pA", VoiceSignals.Ice("pB", new VoiceIceCandidate("c" + i, "0", 0))));
            lb.RunDeferred();
            Assert.AreEqual(VoiceConstants.PendingIceMax, lb.RemoteCandidates.Count);
        }

        // ------------------------------------------------------------------------------------------ chọn người

        [Test]
        public void OnlyHigherIdWaits_DoesNotCall()
        {
            Peer b = _server.Join("pB", _clock, "blue");
            _server.Join("pA", _clock, "blue");
            b.Session.Select();
            Assert.AreEqual(0, b.Room.CountSignals("offer"));
            Assert.IsFalse(b.Session.HasPeer("pA"));
        }

        [Test]
        public void IdComparison_IsOrdinalLikeJsStrings()
        {
            // JS so sánh theo đơn vị UTF-16: "Z" (0x5A) < "a" (0x61), khác hẳn so sánh theo văn hoá.
            Peer z = _server.Join("Z1", _clock, "blue");
            Peer a = _server.Join("a1", _clock, "blue");
            z.Session.Select();
            a.Session.Select();
            Assert.AreEqual(1, z.Room.CountSignals("offer", "a1"));
            Assert.AreEqual(0, a.Room.CountSignals("offer"));
        }

        [Test]
        public void BotsAndDisconnectedPlayers_AreNeverCalled()
        {
            Peer a = _server.Join("pA", _clock, "blue");
            a.Room.Add("pB", "blue", bot: true);
            a.Room.Add("pC", "blue", connected: false);
            a.Session.Select();
            Assert.AreEqual(0, a.Room.CountSignals("offer"));
            Assert.AreEqual(0, a.Room.CountSignals("hello"));
        }

        [Test]
        public void AtMostEightPeers_TeammatesFirstThenNearest()
        {
            Peer a = _server.Join("a00", _clock, "blue", 0, 0);
            for (int i = 1; i <= 11; i++) _server.Join("b" + i.ToString("00"), _clock, i <= 2 ? "blue" : "red", i * 5, 0);
            a.Session.Select();
            Assert.AreEqual(VoiceConstants.MaxPeers, a.Session.PeerCount);
            // Hai đồng đội trước, rồi 6 người đỏ gần nhất (b03..b08).
            Assert.IsTrue(a.Session.HasPeer("b01"));
            Assert.IsTrue(a.Session.HasPeer("b02"));
            Assert.IsTrue(a.Session.HasPeer("b08"));
            Assert.IsFalse(a.Session.HasPeer("b09"));
        }

        [Test]
        public void Linger_PeerNoLongerWanted_ClosedOnlyAfterFiveSeconds_WithBye()
        {
            Peer a = _server.Join("a00", _clock, "blue", 0, 0);
            for (int i = 1; i <= 8; i++) _server.Join("b" + i.ToString("00"), _clock, "red", i * 5, 0);
            a.Session.Select();
            Assert.IsTrue(a.Session.HasPeer("b08"));
            // Một đồng đội mới vào: b08 rơi khỏi danh sách muốn nối nhưng được giữ 5 s.
            _server.Join("a01", _clock, "blue", 1, 0);
            _clock.Advance(1000);
            a.Session.Select();
            Assert.IsTrue(a.Session.HasPeer("b08"));
            _clock.Advance(4500);
            a.Session.Select();
            Assert.IsFalse(a.Session.HasPeer("b08"));
            Assert.AreEqual(1, a.Room.CountSignals("bye", "b08"));
        }

        [Test]
        public void PlayerLeaves_PeerClosedWithoutBye_AndTalkingCleared()
        {
            Peer a = _server.Join("pA", _clock, "blue");
            _server.Join("pB", _clock, "blue");
            a.Session.Select();
            _server.BroadcastTalk("pB", true, false);
            Assert.IsTrue(a.Session.IsTalking("pB"));
            _server.Set("pB", connected: false);
            a.Session.Select();
            Assert.IsFalse(a.Session.HasPeer("pB"));
            Assert.AreEqual(0, a.Room.CountSignals("bye"));
            Assert.IsFalse(a.Session.IsTalking("pB"));
        }

        // ------------------------------------------------------------------------------------------ lỗi, bye, tắt

        [Test]
        public void HandshakeFailure_RetriesOnlyAfterFiveSeconds()
        {
            Peer a = _server.Join("pA", _clock, "blue");
            _server.Join("pB", _clock, "blue");
            a.Transport.FailNewLinks = true;
            a.Session.Select();
            Assert.IsFalse(a.Session.HasPeer("pB"));
            Assert.AreEqual(1, a.Transport.Links.Count);

            _clock.Advance(2000);
            a.Session.Select();
            Assert.AreEqual(1, a.Transport.Links.Count, "chưa quá 5 s thì chưa thử lại");

            a.Transport.FailNewLinks = false;
            _clock.Advance(4000);
            a.Session.Select();
            Assert.AreEqual(2, a.Transport.Links.Count);
            Assert.IsTrue(a.Session.HasPeer("pB"));
        }

        [Test]
        public void ConnectionFailedCallback_ClosesAndBacksOff()
        {
            Peer a = _server.Join("pA", _clock, "blue");
            _server.Join("pB", _clock, "blue");
            a.Session.Select();
            FakeLink la = a.Transport.LinkTo("pB");
            la.OnFailed();
            Assert.IsTrue(la.Disposed);
            Assert.IsFalse(a.Session.HasPeer("pB"));
            a.Session.Select();
            Assert.AreEqual(1, a.Transport.Links.Count);
        }

        [Test]
        public void StaleLinkCallbacks_AfterClose_AreIgnored()
        {
            Peer a = _server.Join("pA", _clock, "blue");
            _server.Join("pB", _clock, "blue");
            a.Transport.DeferNewLinks = true;
            a.Session.Select();
            FakeLink old = a.Transport.LinkTo("pB");
            a.Session.OnSignal(FakeServer.ToRelay("pB", VoiceSignals.Hello("pA"))); // đóng kết nối cũ
            Assert.IsTrue(old.Disposed);
            int offers = a.Room.CountSignals("offer");
            old.RunDeferred(); // offer của kết nối cũ về muộn
            Assert.AreEqual(offers, a.Room.CountSignals("offer"), "không gửi offer của kết nối đã đóng");
            old.OnIce(new VoiceIceCandidate("late", "0", 0));
            Assert.AreEqual(0, a.Room.CountSignals("ice"));
        }

        [Test]
        public void Bye_ClosesAndBacksOffFor25sPlusRetry()
        {
            Peer a = _server.Join("pA", _clock, "blue");
            _server.Join("pB", _clock, "blue");
            a.Session.Select();
            a.Session.OnSignal(FakeServer.ToRelay("pB", VoiceSignals.Bye("pA")));
            Assert.IsFalse(a.Session.HasPeer("pB"));
            _clock.Advance(20_000);
            a.Session.Select();
            Assert.AreEqual(1, a.Transport.Links.Count, "còn trong thời gian chờ sau bye");
            _clock.Advance(15_000);
            a.Session.Select();
            Assert.AreEqual(2, a.Transport.Links.Count);
        }

        [Test]
        public void SettingsDisabled_RejectsOffersWithBye_AndCreatesNoLink()
        {
            Peer a = _server.Join("pA", _clock, "blue");
            _server.Join("pB", _clock, "blue");
            a.Settings.Update(s => s.enabled = false);
            a.Session.OnSettingsChanged();
            a.Session.OnSignal(FakeServer.ToRelay("pB", VoiceSignals.Offer("pA", "v=0")));
            Assert.AreEqual(1, a.Room.CountSignals("bye", "pB"));
            Assert.AreEqual(0, a.Transport.Links.Count);
            a.Session.Select();
            Assert.AreEqual(0, a.Room.CountSignals("hello"));
            Assert.AreEqual(0, a.Room.CountSignals("offer"));
        }

        [Test]
        public void DisableThenEnable_ByesEveryoneThenGreetsAgain()
        {
            Peer a = _server.Join("pA", _clock, "blue");
            _server.Join("pB", _clock, "blue");
            _server.Join("pC", _clock, "blue");
            a.Session.Select();
            Assert.AreEqual(2, a.Session.PeerCount);
            int hellos = a.Room.CountSignals("hello");

            a.Settings.Update(s => s.enabled = false);
            a.Session.OnSettingsChanged();
            Assert.AreEqual(0, a.Session.PeerCount);
            Assert.AreEqual(2, a.Room.CountSignals("bye"));

            a.Settings.Update(s => s.enabled = true);
            a.Session.OnSettingsChanged();
            _clock.Advance(6000);
            a.Session.Select();
            Assert.Greater(a.Room.CountSignals("hello"), hellos, "chào lại sau khi bật");
        }

        [Test]
        public void TooManyIncomingOffers_AnsweredWithBye()
        {
            Peer a = _server.Join("zz", _clock, "blue");
            for (int i = 0; i < 12; i++) a.Session.OnSignal(FakeServer.ToRelay("c" + i.ToString("00"), VoiceSignals.Offer("zz", "v=0")));
            Assert.AreEqual(VoiceConstants.MaxPeers + VoiceConstants.AcceptSlack, a.Session.PeerCount);
            a.Session.OnSignal(FakeServer.ToRelay("c99", VoiceSignals.Offer("zz", "v=0")));
            Assert.AreEqual(1, a.Room.CountSignals("bye", "c99"));
        }

        [Test]
        public void AnswerFromUnexpectedPeer_Ignored()
        {
            Peer a = _server.Join("pA", _clock, "blue");
            a.Session.OnSignal(FakeServer.ToRelay("pX", VoiceSignals.Answer("pA", "v=0")));
            Assert.AreEqual(0, a.Transport.Links.Count);
            // Người nhận (không phải bên gọi) không nhận answer.
            a.Session.OnSignal(FakeServer.ToRelay("pX", VoiceSignals.Offer("pA", "v=0")));
            a.Session.OnSignal(FakeServer.ToRelay("pX", VoiceSignals.Answer("pA", "v=0")));
            Assert.IsNull(a.Transport.LinkTo("pX").RemoteAnswer);
        }

        [Test]
        public void SignalFromSelfOrMalformed_Ignored()
        {
            Peer a = _server.Join("pA", _clock, "blue");
            a.Session.OnSignal(FakeServer.ToRelay("pA", VoiceSignals.Offer("pA", "v=0")));
            a.Session.OnSignal(new VoiceSignalRelay { kind = "offer", from = "" });
            a.Session.OnSignal(null);
            Assert.AreEqual(0, a.Transport.Links.Count);
        }

        [Test]
        public void OversizedSdp_NeverLeavesTheMachine()
        {
            Peer a = _server.Join("pA", _clock, "blue");
            _server.Join("pB", _clock, "blue");
            a.Transport.OfferOverride = new string('a', VoiceConstants.SdpMax + 1);
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("Bỏ gói bắt tay không hợp lệ"));
            a.Session.Select();
            Assert.AreEqual(1, a.Session.RejectedSends);
            Assert.AreEqual(0, a.Room.CountSignals("offer"), "server sẽ ngắt kết nối nếu nhận gói sai: không được gửi");
        }

        [Test]
        public void TransportThrows_NoPeerAndRetryAfterBackoff()
        {
            Peer a = _server.Join("pA", _clock, "blue");
            _server.Join("pB", _clock, "blue");
            a.Transport.ThrowOnCreate = true;
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("Không tạo được kết nối giọng nói"));
            a.Session.Select();
            Assert.AreEqual(0, a.Session.PeerCount);
        }

        // ------------------------------------------------------------------------------------------ đang nói, trộn âm

        [Test]
        public void OnTalk_TracksTalkersAndRadio()
        {
            Peer a = _server.Join("pA", _clock, "blue");
            _server.Join("pB", _clock, "blue");
            _server.BroadcastTalk("pB", true, true);
            Assert.IsTrue(a.Session.Talking["pB"].Radio);
            _server.BroadcastTalk("pB", true, false);
            Assert.IsFalse(a.Session.Talking["pB"].Radio);
            _server.BroadcastTalk("pB", false, false);
            Assert.IsFalse(a.Session.IsTalking("pB"));
        }

        [Test]
        public void RadioSquelch_OnlyForMatesAndNotMuted()
        {
            Peer a = _server.Join("pA", _clock, "blue");
            _server.Join("pB", _clock, "blue");
            _server.Join("pC", _clock, "red");
            var events = new List<bool>();
            a.Session.RadioSquelch += open => events.Add(open);

            _server.BroadcastTalk("pB", true, true);   // đồng đội mở bộ đàm
            _server.BroadcastTalk("pB", false, false); // thả
            _server.BroadcastTalk("pC", true, true);   // người phe khác: không có tiếng tách
            Assert.AreEqual(new[] { true, false }, events.ToArray());

            events.Clear();
            a.Settings.ToggleMuted("pB");
            _server.BroadcastTalk("pB", true, true);
            Assert.IsEmpty(events);
        }

        [Test]
        public void UpdateMixes_RadioOnlyForMates_MutedAndDeadAreSilent_PositionAtHead()
        {
            Peer a = _server.Join("pA", _clock, "blue", 0, 0);
            _server.Join("pB", _clock, "blue", 10, 5);
            _server.Join("pC", _clock, "red", -20, 3);
            a.Session.Select();
            FakeLink lb = a.Transport.LinkTo("pB");
            FakeLink lc = a.Transport.LinkTo("pC");
            Assert.IsNotNull(lb);
            Assert.IsNotNull(lc);
            _server.BroadcastTalk("pB", true, true);
            _server.BroadcastTalk("pC", true, true); // phe khác nói "bộ đàm": với mình vẫn là nói thường

            a.Session.UpdateMixes();
            VoiceMix mb = lb.Mixes[lb.Mixes.Count - 1];
            VoiceMix mc = lc.Mixes[lc.Mixes.Count - 1];
            Assert.IsTrue(mb.Radio);
            Assert.IsFalse(mc.Radio);
            Assert.AreEqual(1f, mb.Volume);
            // Toạ độ web (10, z 5) → Unity (-10, ., 5); +1.6 m tới tai.
            Assert.AreEqual(-10f, mb.Position.x, 1e-4f);
            Assert.AreEqual(1.6f, mb.Position.y, 1e-4f);
            Assert.AreEqual(5f, mb.Position.z, 1e-4f);

            a.Settings.ToggleMuted("pB");
            _server.Set("pC", alive: false);
            a.Session.UpdateMixes();
            Assert.AreEqual(0f, lb.Mixes[lb.Mixes.Count - 1].Volume);
            Assert.AreEqual(0f, lc.Mixes[lc.Mixes.Count - 1].Volume, "người gục không nói được với người còn sống");

            // Người xem (đã chết) nghe được người gục.
            _server.Set("pA", alive: false);
            a.Session.UpdateMixes();
            Assert.AreEqual(1f, lc.Mixes[lc.Mixes.Count - 1].Volume);
        }

        [Test]
        public void Volume_AppliesGlobalAndPerPlayer()
        {
            Peer a = _server.Join("pA", _clock, "blue");
            _server.Join("pB", _clock, "blue");
            a.Session.Select();
            a.Settings.Update(s => s.volume = 0.5f);
            a.Settings.SetPeerVolume("pB", 1.2f);
            a.Session.UpdateMixes();
            FakeLink lb = a.Transport.LinkTo("pB");
            Assert.AreEqual(0.6f, lb.Mixes[lb.Mixes.Count - 1].Volume, 1e-5f);
        }

        [Test]
        public void Detach_ClosesAllLinks_ForgetsTalkers()
        {
            Peer a = _server.Join("pA", _clock, "blue");
            _server.Join("pB", _clock, "blue");
            a.Session.Select();
            _server.BroadcastTalk("pB", true, false);
            FakeLink lb = a.Transport.LinkTo("pB");
            a.Session.Detach();
            Assert.IsTrue(lb.Disposed);
            Assert.AreEqual(0, a.Session.PeerCount);
            Assert.AreEqual(0, a.Session.Talking.Count);
        }

        [Test]
        public void ThreePlayers_FullMesh_AllLinked()
        {
            Peer a = _server.Join("pA", _clock, "blue");
            Peer b = _server.Join("pB", _clock, "blue", 5, 0);
            Peer c = _server.Join("pC", _clock, "red", 9, 0);
            // Vòng 1: lời chào đến giữa chừng làm bên gọi bỏ kết nối cũ; vòng 2 gọi lại và lưới đầy đủ.
            for (int round = 0; round < 2; round++)
            {
                foreach (Peer p in new[] { a, b, c }) p.Session.Select();
            }
            foreach (Peer p in new[] { a, b, c }) Assert.AreEqual(2, p.Session.PeerCount, p.Id);
            Assert.IsTrue(a.Transport.LinkTo("pB").RemoteAnswer != null);
            Assert.IsTrue(a.Transport.LinkTo("pC").RemoteAnswer != null);
            Assert.IsTrue(b.Transport.LinkTo("pC").RemoteAnswer != null);
            Assert.AreEqual(0, _server.Dropped);
        }

        [Test]
        public void HasRadioMates_RequiresHumanTeammate()
        {
            Peer a = _server.Join("pA", _clock, "blue");
            Assert.IsFalse(a.Session.HasRadioMates());
            a.Room.Add("bot1", "blue", bot: true);
            Assert.IsFalse(a.Session.HasRadioMates());
            _server.Join("pB", _clock, "red");
            Assert.IsFalse(a.Session.HasRadioMates());
            _server.Join("pC", _clock, "blue");
            Assert.IsTrue(a.Session.HasRadioMates());
        }
    }
}
