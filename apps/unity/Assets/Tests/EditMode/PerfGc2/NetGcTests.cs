using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using Colyseus;
using GameDevWare.Serialization;
using NUnit.Framework;
using TenTides.Core.Protocol;
using TenTides.Net;
using TenTides.Net.Schema;
using TenTides.Net.Sim;
using UnityEngine;

namespace TenTides.Tests.PerfGc2
{
    /// <summary>
    /// Đường mạng mỗi khung: gửi `move` 15 Hz (trước ≈ 99 lần cấp phát, ≈ 5 KB mỗi lần), khoá chống gửi trùng, bộ giả lập mạng (Pump mỗi khung),
    /// và khung `move` dựng tay phải CÙNG byte với Room.Send của SDK (server giải mã như cũ).
    /// </summary>
    public sealed class NetGcTests
    {
        private GameObject _go;
        private NetClient _net;
        private readonly List<byte[]> _sent = new List<byte[]>();

        [SetUp]
        public void SetUp()
        {
            _sent.Clear();
            _go = new GameObject("NetGcTests");
            _net = _go.AddComponent<NetClient>();
            var room = new Room<IslandState>("battle");
            room.Connection = new Connection("ws://127.0.0.1:9", null)
            {
                IsOpen = true,
                Transmit = data =>
                {
                    _sent.Add(data);
                    return Task.CompletedTask;
                },
            };
            typeof(NetClient).GetField("_room", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(_net, room);
        }

        [TearDown]
        public void TearDown()
        {
            UnityEngine.Object.DestroyImmediate(_go);
        }

        private static MoveSample Sample(double x, double z) => new MoveSample
        {
            x = x, y = 2.5, z = z, rotY = 0.75, moving = true, sitting = false, swimming = false, crouching = true, prone = false, aiming = true,
            aimPitch = -0.3, lean = 0.5, gait = 1,
        };

        // ------------------------------------------------------------------ cấp phát

        [Test]
        public void FlushMove_AllocatesFewObjects_NotHundreds()
        {
            _net.FlushMoveNow(Sample(0, 0)); // làm nóng (khởi tạo tĩnh MoveWire, JIT)
            int worst = 0;
            for (int i = 1; i <= 40; i++)
            {
                MoveSample s = Sample(i * 0.25, i * 0.1);
                worst = Math.Max(worst, GcMeter.Count(() => _net.FlushMoveNow(s)));
            }
            Assert.That(_sent.Count, Is.EqualTo(41), "mỗi mẫu khác nhau phải gửi đúng một khung");
            // Còn lại: mảng khung 145 byte + Task/continuation của Connection.Send. Trước khi sửa: 99 lần.
            Assert.That(worst, Is.LessThanOrEqualTo(6), "FlushMove vẫn cấp phát nhiều (Dictionary/MsgPack/FormattableString?)");
        }

        [Test]
        public void FlushMove_UnchangedSample_ZeroAllocations_AndNothingSent()
        {
            MoveSample s = Sample(3, 4);
            _net.FlushMoveNow(s);
            int sentBefore = _sent.Count;
            Assert.AreEqual(0, GcMeter.Total(() => _net.FlushMoveNow(s)), "mẫu trùng phải thoát ở khoá so sánh, không cấp phát");
            Assert.AreEqual(sentBefore, _sent.Count, "mẫu trùng không được gửi lại");
        }

        [Test]
        public void MoveKey_TwoDecimalResolution_LikeOldFormatString()
        {
            MoveSample a = Sample(1.001, 2.002);
            MoveSample sameAt2dp = Sample(1.004, 2.0049);
            MoveSample differs = Sample(1.02, 2.002);
            Assert.IsTrue(new MoveKey(in a).Equals(new MoveKey(in sameAt2dp)), "khác dưới 0,005 vẫn coi là trùng (F2)");
            Assert.IsFalse(new MoveKey(in a).Equals(new MoveKey(in differs)), "khác 0,02 phải coi là khác");
            MoveSample flag = a;
            flag.prone = true;
            Assert.IsFalse(new MoveKey(in a).Equals(new MoveKey(in flag)), "đổi cờ tư thế phải gửi");
            MoveSample gait = a;
            gait.gait = 4;
            Assert.IsFalse(new MoveKey(in a).Equals(new MoveKey(in gait)));
        }

        // ------------------------------------------------------------------ cùng byte với SDK

        private static byte[] ViaSdk(Room<IslandState> room, List<byte[]> sink, in MoveSample m)
        {
            sink.Clear();
            var move = new MoveMessage
            {
                x = m.x, y = m.y, z = m.z, rotY = m.rotY, moving = m.moving, sitting = m.sitting, swimming = m.swimming, crouching = m.crouching,
                prone = m.prone, aiming = m.aiming, aimPitch = m.aimPitch, lean = m.lean, gait = (int)m.gait,
            };
            _ = room.Send("move", move.ToWire());
            Assert.AreEqual(1, sink.Count, "Room.Send phải phát đúng một khung");
            return sink[0];
        }

        [Test]
        public void MoveWire_EncodesTheSameBytesAsRoomSend()
        {
            var sdkSent = new List<byte[]>();
            var room = new Room<IslandState>("battle")
            {
                Connection = new Connection("ws://127.0.0.1:9", null)
                {
                    IsOpen = true,
                    Transmit = d =>
                    {
                        sdkSent.Add(d);
                        return Task.CompletedTask;
                    },
                },
            };
            var rng = new System.Random(11);
            for (int i = 0; i < 60; i++)
            {
                var m = new MoveSample
                {
                    x = i == 0 ? 0.0 : (rng.NextDouble() - 0.5) * 480.0,
                    y = i == 1 ? 1.0 : rng.NextDouble() * 30.0,
                    z = (rng.NextDouble() - 0.5) * 480.0,
                    rotY = i == 2 ? 0.0 : (rng.NextDouble() - 0.5) * 12.0,
                    moving = rng.Next(2) == 0,
                    sitting = rng.Next(2) == 0,
                    swimming = rng.Next(2) == 0,
                    crouching = rng.Next(2) == 0,
                    prone = rng.Next(2) == 0,
                    aiming = rng.Next(2) == 0,
                    aimPitch = (rng.NextDouble() - 0.5) * 3.0,
                    lean = (rng.NextDouble() - 0.5) * 2.0,
                    gait = (byte)rng.Next(8),
                };
                byte[] expect = ViaSdk(room, sdkSent, in m);
                byte[] mine = MoveWire.Encode(in m);
                CollectionAssert.AreEqual(expect, mine, "khung dựng tay khác khung của SDK ở mẫu " + i);
            }
            Assert.AreEqual(145, MoveWire.FrameLength);
        }

        [Test]
        public void MoveWire_FrameDecodesBackToTheSameFields()
        {
            MoveSample m = Sample(-12.5, 99.25);
            byte[] f = MoveWire.Encode(in m);
            // [ROOM_DATA][fixstr "move"][map…]: bỏ 6 byte đầu rồi đọc phần còn lại bằng MsgPack của SDK.
            Assert.AreEqual(Colyseus.Protocol.ROOM_DATA, f[0]);
            using (var ms = new System.IO.MemoryStream(f, 6, f.Length - 6, false))
            {
                var d = MsgPack.Deserialize<Dictionary<string, object>>(ms);
                Assert.AreEqual(13, d.Count);
                Assert.AreEqual(-12.5, Convert.ToDouble(d["x"]), 1e-12);
                Assert.AreEqual(99.25, Convert.ToDouble(d["z"]), 1e-12);
                Assert.AreEqual(true, d["crouching"]);
                Assert.AreEqual(1, Convert.ToInt32(d["gait"]));
            }
        }

        // ------------------------------------------------------------------ bộ giả lập mạng

        [Test]
        public void NetSimPump_EmptyQueues_ZeroAllocations_AndStillDelivers()
        {
            double now = 0.0;
            var received = new List<byte[]>();
            var conn = new Connection("ws://localhost:1", null);
            conn.OnMessage += b => received.Add(b);
            conn.Transmit = _ => Task.CompletedTask;
            var t = new NetSimTransport(() => now, 5);
            t.Attach(conn);
            t.SetProfile(new NetSimProfile("t", 200, 0, 0));

            Assert.AreEqual(0, GcMeter.Total(() => t.Pump()), "Pump khi hàng đợi rỗng cấp phát (list + closure mỗi khung)");

            conn.Dispatch(ConnectionEvent.Received(new byte[] { 7 }));
            now = 0.05;
            t.Pump();
            Assert.AreEqual(0, received.Count, "chưa tới hạn");
            now = 0.1;
            t.Pump();
            Assert.AreEqual(1, received.Count, "gói tới hạn phải giao (đường rút gọn không được nuốt gói)");
            Assert.AreEqual(7, received[0][0]);
        }

        [Test]
        public void NetSimPump_BusyQueue_ReusesListsAndKeepsOrder()
        {
            double now = 0.0;
            var received = new List<byte>();
            var conn = new Connection("ws://localhost:1", null);
            conn.OnMessage += b => received.Add(b[0]);
            conn.Transmit = _ => Task.CompletedTask;
            var t = new NetSimTransport(() => now, 5);
            t.Attach(conn);
            t.SetProfile(new NetSimProfile("t", 100, 0, 0));
            for (byte i = 1; i <= 5; i++) conn.Dispatch(ConnectionEvent.Received(new[] { i }));
            now = 1.0;
            t.Pump();
            CollectionAssert.AreEqual(new byte[] { 1, 2, 3, 4, 5 }, received, "thứ tự giao phải giữ nguyên");
            // Lần Pump thứ hai (rỗng) lại 0 cấp phát: danh sách tái dùng đã được dọn.
            Assert.AreEqual(0, GcMeter.Count(() => t.Pump()));
        }
    }
}
