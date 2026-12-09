using System.Collections.Generic;
using System.Threading.Tasks;
using Colyseus;
using NUnit.Framework;
using TenTides.Net.Sim;

namespace TenTides.Tests.EditMode.NetSim
{
    /// <summary>NetSimTransport bọc Connection của Colyseus SDK: mọi gói vào/ra bị trễ, tắt thì đi thẳng.</summary>
    public class NetSimTransportTests
    {
        private double _now;
        private Connection _conn;
        private readonly List<byte[]> _received = new List<byte[]>();
        private readonly List<byte[]> _sent = new List<byte[]>();
        private int _opened;
        private int _closed;

        [SetUp]
        public void SetUp()
        {
            _now = 0.0;
            _received.Clear();
            _sent.Clear();
            _opened = _closed = 0;
            _conn = new Connection("ws://localhost:1", null);
            _conn.OnMessage += b => _received.Add(b);
            _conn.OnOpen += () => _opened++;
            _conn.OnClose += c => _closed++;
            // Thay đường ra socket bằng bộ ghi (không có WebSocket thật trong test).
            _conn.Transmit = data =>
            {
                _sent.Add(data);
                return Task.CompletedTask;
            };
        }

        private NetSimTransport Make(NetSimProfile profile)
        {
            var t = new NetSimTransport(() => _now, 5);
            t.Attach(_conn);
            t.SetProfile(profile);
            return t;
        }

        private void Inbound(byte tag) => _conn.Dispatch(ConnectionEvent.Received(new[] { tag }));

        [Test]
        public void Off_PassesThroughImmediately_InBothDirections()
        {
            NetSimTransport t = Make(NetSimProfile.Off);
            Inbound(1);
            _ = _conn.Send(new byte[] { 9 });
            Assert.AreEqual(1, _received.Count);
            Assert.AreEqual(1, _sent.Count);
            Assert.AreEqual(0, t.Pending);
        }

        [Test]
        public void Inbound_IsDelayedByHalfRtt_ThenDelivered()
        {
            NetSimTransport t = Make(new NetSimProfile("t", 200, 0, 0));
            Inbound(7);
            Assert.AreEqual(0, _received.Count, "chưa tới hạn");
            _now = 0.099;
            t.Pump();
            Assert.AreEqual(0, _received.Count);
            _now = 0.1;
            t.Pump();
            Assert.AreEqual(1, _received.Count);
            Assert.AreEqual(7, _received[0][0]);
        }

        [Test]
        public void Outbound_IsDelayedByHalfRtt_AndFullRoundTripIsRtt()
        {
            NetSimTransport t = Make(new NetSimProfile("t", 200, 0, 0));
            _ = _conn.Send(new byte[] { 5 });
            Assert.AreEqual(0, _sent.Count);
            _now = 0.1;
            t.Pump();
            Assert.AreEqual(1, _sent.Count);
            Assert.AreEqual(5, _sent[0][0]);
        }

        [Test]
        public void Order_IsPreserved_EvenWithLossStalls()
        {
            NetSimTransport t = Make(new NetSimProfile("t", 100, 30, 20));
            for (byte i = 0; i < 60; i++)
            {
                _now = i * 0.02;
                Inbound(i);
                t.Pump();
            }

            _now = 60.0;
            t.Pump();
            Assert.AreEqual(60, _received.Count, "TCP không mất tin");
            for (int i = 0; i < 60; i++)
            {
                Assert.AreEqual(i, _received[i][0], "thứ tự");
            }

            Assert.Greater(t.InboundLossEvents, 0);
        }

        [Test]
        public void InboundData_IsCopied_SoReusedBuffersDoNotCorruptQueuedMessages()
        {
            NetSimTransport t = Make(new NetSimProfile("t", 100, 0, 0));
            var buf = new byte[] { 1 };
            _conn.Dispatch(ConnectionEvent.Received(buf));
            buf[0] = 99;
            _now = 1;
            t.Pump();
            Assert.AreEqual(1, _received[0][0]);
        }

        [Test]
        public void Open_PassesImmediately_CloseKeepsOrderBehindMessages()
        {
            NetSimTransport t = Make(new NetSimProfile("t", 100, 0, 0));
            _conn.Dispatch(ConnectionEvent.Opened());
            Assert.AreEqual(1, _opened);
            Inbound(1);
            _conn.Dispatch(ConnectionEvent.Closed(1000));
            Assert.AreEqual(0, _closed, "đóng đứng sau tin còn bay");
            _now = 1;
            t.Pump();
            Assert.AreEqual(1, _received.Count);
            Assert.AreEqual(1, _closed);
        }

        [Test]
        public void SwitchingToOff_FlushesInFlightMessages_InOrder()
        {
            NetSimTransport t = Make(new NetSimProfile("t", 400, 0, 0));
            Inbound(1);
            Inbound(2);
            t.SetProfile(NetSimProfile.Off);
            t.Pump();
            Assert.AreEqual(2, _received.Count);
            Assert.AreEqual(1, _received[0][0]);
            Assert.AreEqual(2, _received[1][0]);
            // Sau đó đi thẳng.
            Inbound(3);
            Assert.AreEqual(3, _received.Count);
        }

        [Test]
        public void Detach_RestoresOriginalDelegates()
        {
            NetSimTransport t = Make(new NetSimProfile("t", 200, 0, 0));
            t.Detach();
            Inbound(1);
            _ = _conn.Send(new byte[] { 2 });
            Assert.AreEqual(1, _received.Count);
            Assert.AreEqual(1, _sent.Count);
            Assert.AreEqual(0, t.Pending);
        }

        [Test]
        public void ReattachToNewConnection_DropsStaleQueue()
        {
            NetSimTransport t = Make(new NetSimProfile("t", 200, 0, 0));
            Inbound(1);
            Assert.AreEqual(1, t.Pending);
            var other = new Connection("ws://localhost:2", null);
            var got = new List<byte[]>();
            other.OnMessage += b => got.Add(b);
            t.Attach(other);
            Assert.AreEqual(0, t.Pending);
            _now = 5;
            t.Pump();
            Assert.AreEqual(0, _received.Count, "gói của phòng cũ không được giao");
            other.Dispatch(ConnectionEvent.Received(new byte[] { 4 }));
            _now = 6;
            t.Pump();
            Assert.AreEqual(1, got.Count);
        }
    }
}
