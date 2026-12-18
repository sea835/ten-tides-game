using System;
using System.Collections.Generic;
using NUnit.Framework;
using TenTides.Core.Character;
using TenTides.Core.Comms;

namespace TenTides.Core.Tests
{
    /// <summary>
    /// Wave M perf-gc2: Radio.Prune (gọi mỗi khung) và KillcamBuffer.Record (20 Hz) không cấp phát. Ở đây dùng
    /// GC.GetAllocatedBytesForCurrentThread (đúng trên .NET 8; trong Unity/Mono hàm này luôn trả 0 nên bản kiểm trong Unity dùng Recorder).
    /// </summary>
    public class PerfGc2Tests
    {
        private static long Bytes(Action a, int reps)
        {
            for (int i = 0; i < 50; i++) a();
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < reps; i++) a();
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        [Test]
        public void Meter_SeesAllocation()
        {
            object sink = null;
            Assert.That(Bytes(() => sink = new byte[1024], 10), Is.GreaterThan(10_000), "bộ đo phải thấy cấp phát thật");
            Assert.NotNull(sink);
        }

        private static RadioFeed Feed(params double[] ats)
        {
            var f = new RadioFeed();
            for (int i = 0; i < ats.Length; i++) f.Entries.Add(new RadioFeedEntry { Key = i + 1, At = ats[i] });
            return f;
        }

        [Test]
        public void RadioPrune_NothingExpired_AllocatesNothing()
        {
            RadioFeed f = Feed(100, 101, 102);
            Assert.AreEqual(0, Bytes(() => f.Prune(102.5, 6000), 1000));
            Assert.AreEqual(3, f.Entries.Count);
        }

        [Test]
        public void RadioPrune_Expiring_AllocatesNothing_AndKeepsOrder()
        {
            long bytes = 0;
            RadioFeed f = null;
            for (int i = 0; i < 200; i++)
            {
                f = Feed(1, 2, 90, 91, 3, 95);
                long before = GC.GetAllocatedBytesForCurrentThread();
                f.Prune(100, 12);
                bytes += GC.GetAllocatedBytesForCurrentThread() - before;
            }
            Assert.AreEqual(0, bytes);
            Assert.AreEqual(new[] { 3, 4, 6 }, f.Entries.ConvertAll(e => e.Key).ToArray());
        }

        [Test]
        public void RadioPrune_AllExpired_EmptiesFeed()
        {
            RadioFeed f = Feed(1, 2, 3);
            f.Prune(100, 12);
            Assert.AreEqual(0, f.Entries.Count);
        }

        [Test]
        public void RadioPrune_FirstEntryFresh_KeepsEverything_EvenIfLaterOnesAreOld()
        {
            // Giữ đúng hành vi cũ: chỉ nhìn dòng đầu để thoát sớm.
            RadioFeed f = Feed(99, 1, 2);
            f.Prune(100, 12);
            Assert.AreEqual(3, f.Entries.Count);
        }

        [Test]
        public void KillcamRecord_AllocatesNothing_OnceTracksExist()
        {
            var buf = new KillcamBuffer();
            IList<ReplayPlayer> players = new List<ReplayPlayer>();
            for (int i = 0; i < 31; i++) players.Add(new ReplayPlayer { Id = "p" + i, X = i, Alive = true, KitActive = "primary1", Primary1 = "m416" });
            double now = 500;
            // Làm nóng đủ để JIT/tier-up xong (mỗi 100 lần ghi có một lượt dọn băng cũ).
            for (int i = 0; i < 300; i++)
            {
                now += KillcamBuffer.Rate;
                buf.Record(now, players);
            }
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1000; i++)
            {
                now += KillcamBuffer.Rate;
                buf.Record(now, players);
            }
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before; // tính trước khi Assert đóng hộp đối số (đóng hộp cũng cấp phát)
            Assert.AreEqual(0L, bytes);
            Assert.IsTrue(buf.HasTrack("p7"));
        }

        [Test]
        public void FootSurfaceClassify_AllocatesNothing()
        {
            FootFxKind sink = FootFxKind.None;
            Assert.AreEqual(0, Bytes(() =>
            {
                sink = FootSurface.Classify("SNOW", 2, 0, false, 0);
                sink = FootSurface.Classify("Desert", 2, 0, false, 0);
                sink = FootSurface.Classify(null, 2, 0, false, 0);
                sink = FootSurface.Classify("jungle", 2, 0, false, 0);
            }, 1000));
            Assert.AreEqual(FootFxKind.None, sink);
        }
    }
}
