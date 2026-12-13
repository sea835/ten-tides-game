using System.Collections.Generic;
using NUnit.Framework;
using TenTides.Core.Comms;
using TenTides.Core.Protocol;

namespace TenTides.Tests.PerfGc2
{
    /// <summary>Radio.Prune và KillcamBuffer.Record chạy mỗi khung/20 Hz: không cấp phát, hành vi giữ nguyên.</summary>
    public sealed class CoreCommsGcTests
    {
        private static RadioFeed FeedWith(params double[] ats)
        {
            var feed = new RadioFeed();
            for (int i = 0; i < ats.Length; i++)
            {
                feed.Entries.Add(new RadioFeedEntry { Key = i + 1, At = ats[i], Name = "n" + i, Text = "t" + i });
            }
            return feed;
        }

        [Test]
        public void RadioPrune_NothingExpired_ZeroAllocations()
        {
            RadioFeed feed = FeedWith(100, 101, 102);
            Assert.AreEqual(0, GcMeter.Total(() => feed.Prune(102.5, 6000)), "Prune khi chưa dòng nào hết hạn vẫn cấp phát (closure của RemoveAll?)");
            Assert.AreEqual(3, feed.Entries.Count);
        }

        [Test]
        public void RadioPrune_EmptyFeed_ZeroAllocations()
        {
            RadioFeed feed = new RadioFeed();
            Assert.AreEqual(0, GcMeter.Total(() => feed.Prune(1.0, 6000)));
        }

        [Test]
        public void RadioPrune_Expiring_KeepsNewerEntriesInOrder_WithoutAllocating()
        {
            // Đặt mọi dòng cũ hơn `ms` ở đầu: dòng đầu hết hạn thì mới đi tới vòng lọc.
            RadioFeed feed = FeedWith(1, 2, 90, 91, 3, 95);
            int n = GcMeter.Count(() => feed.Prune(100, 12));
            Assert.AreEqual(0, n, "vòng lọc của Prune cấp phát");
            CollectionAssert.AreEqual(new[] { 3, 4, 6 }, feed.Entries.ConvertAll(e => e.Key), "chỉ giữ dòng còn mới (now − At < ms), đúng thứ tự cũ");
        }

        private static List<ReplayPlayer> Players(int n)
        {
            var list = new List<ReplayPlayer>();
            for (int i = 0; i < n; i++)
            {
                list.Add(new ReplayPlayer { Id = "p" + i, X = i, Y = 1, Z = -i, RotY = 0.1 * i, Alive = true, Moving = i % 2 == 0, KitActive = "primary1", Primary1 = "m416", Outfit = "o", Color = "c" });
            }
            return list;
        }

        [Test]
        public void KillcamBufferRecord_ZeroAllocations_At20Hz()
        {
            var buf = new KillcamBuffer();
            IList<ReplayPlayer> players = Players(31);
            double now = 1000;
            for (int i = 0; i < 300; i++) // dựng băng từng người + chạy thử lượt dọn băng cũ (mỗi 100 khung) cho JIT xong
            {
                now += KillcamBuffer.Rate;
                buf.Record(now, players);
            }
            int total = 0;
            for (int i = 0; i < 200; i++)
            {
                now += KillcamBuffer.Rate; // đúng nhịp ghi
                total += GcMeter.Count(() => buf.Record(now, players));
            }
            Assert.AreEqual(0, total, "KillcamBuffer.Record vẫn cấp phát (foreach trên IList?)");
        }

        [Test]
        public void KillcamBufferRecord_StillRecordsEveryPlayer()
        {
            var buf = new KillcamBuffer();
            IList<ReplayPlayer> players = Players(5);
            double now = 50;
            for (int i = 0; i < 12; i++)
            {
                buf.Record(now, players);
                now += KillcamBuffer.Rate;
            }
            for (int i = 0; i < 5; i++) Assert.IsTrue(buf.HasTrack("p" + i), "thiếu băng của p" + i);
            Assert.IsFalse(buf.HasTrack("zz"));
        }
    }
}
