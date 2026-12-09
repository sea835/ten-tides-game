using System.Text;
using NUnit.Framework;
using TenTides.Net;

namespace TenTides.Tests.EditMode
{
    /// <summary>B-UI-3: số liệu netgraph (ping, correct/phút, tuổi gói nội suy).</summary>
    public class NetGraphStatsTests
    {
        [Test]
        public void Ping_LastAverageMax_AndIgnoresNegative()
        {
            var s = new NetGraphStats();
            Assert.AreEqual(-1, s.LastPingMs);
            Assert.AreEqual(-1.0, s.AveragePingMs);
            s.RecordPing(20);
            s.RecordPing(40);
            s.RecordPing(60);
            s.RecordPing(-5);
            Assert.AreEqual(60, s.LastPingMs);
            Assert.AreEqual(40.0, s.AveragePingMs, 1e-9);
            Assert.AreEqual(60, s.MaxPingMs);
        }

        [Test]
        public void Ping_KeepsOnlyTheLastEight()
        {
            var s = new NetGraphStats();
            s.RecordPing(1000);
            for (int i = 0; i < NetGraphStats.PingCapacity; i++) s.RecordPing(10);
            Assert.AreEqual(10, s.MaxPingMs, "the old 1000 ms sample fell out of the window");
            Assert.AreEqual(10.0, s.AveragePingMs, 1e-9);
        }

        [Test]
        public void CorrectionsPerMinute_CountsLastMinute_ScaledForShortSessions()
        {
            var s = new NetGraphStats();
            s.Reset(100.0);
            s.RecordCorrection(101.0);
            s.RecordCorrection(105.0);
            // Phiên mới 10 s (cửa sổ tối thiểu 10 s): 2 lần / 10 s = 12 / phút.
            Assert.AreEqual(12.0, s.CorrectionsPerMinute(110.0), 1e-9);
            // Sau 90 s: lần ở 101 và 105 đã rơi khỏi cửa sổ 60 s tính từ 190 (cutoff 130).
            Assert.AreEqual(0.0, s.CorrectionsPerMinute(190.0), 1e-9);
            s.RecordCorrection(180.0);
            s.RecordCorrection(185.0);
            s.RecordCorrection(189.0);
            Assert.AreEqual(3.0, s.CorrectionsPerMinute(190.0), 1e-9, "3 in the last 60 s");
            Assert.AreEqual(5, s.TotalCorrections);
        }

        [Test]
        public void Reset_ClearsEverything()
        {
            var s = new NetGraphStats();
            s.RecordPing(30);
            s.RecordCorrection(1.0);
            s.RecordPatch(1.0);
            s.Reset(5.0);
            Assert.AreEqual(-1, s.LastPingMs);
            Assert.AreEqual(0, s.TotalCorrections);
            Assert.AreEqual(0, s.TotalPatches);
            Assert.AreEqual(-1.0, s.PatchAgeMs(6.0));
            Assert.AreEqual(0.0, s.CorrectionsPerMinute(6.0));
        }

        [Test]
        public void PatchAge_GapsAndInterpBuffer()
        {
            var s = new NetGraphStats();
            Assert.AreEqual(-1.0, s.PatchAgeMs(1.0));
            Assert.IsTrue(double.IsNaN(s.InterpBufferMs(1.0, 0.1)));

            s.RecordPatch(10.00);
            s.RecordPatch(10.05);
            s.RecordPatch(10.12);
            Assert.AreEqual(3, s.TotalPatches);
            Assert.AreEqual(60.0, s.AverageGapMs, 1e-6);
            Assert.AreEqual(70.0, s.MaxGapMs, 1e-6);
            Assert.AreEqual(30.0, s.PatchAgeMs(10.15), 1e-6);
            Assert.AreEqual(70.0, s.InterpBufferMs(10.15, 0.1), 1e-6, "100 ms interp delay - 30 ms old = 70 ms headroom");
            Assert.AreEqual(-30.0, s.InterpBufferMs(10.25, 0.1), 1e-6, "packet older than the delay: extrapolating");
        }

        [Test]
        public void Summary_ShowsNumbers_AndFlagsExtrapolation()
        {
            var s = new NetGraphStats();
            s.Reset(0.0);
            s.RecordPing(23);
            s.RecordPatch(10.00);
            s.RecordPatch(10.05);
            var sb = new StringBuilder();
            s.AppendSummary(sb, 10.08, 0.1);
            string ok = sb.ToString();
            StringAssert.Contains("ping 23 ms", ok);
            StringAssert.Contains("correct 0.0/min", ok);
            StringAssert.Contains("30 ms old", ok);
            StringAssert.Contains("interp buffer +70 ms", ok);
            StringAssert.DoesNotContain("EXTRAPOLATING", ok);

            sb.Clear();
            s.AppendSummary(sb, 10.30, 0.1);
            StringAssert.Contains("interp buffer -150 ms", sb.ToString());
            StringAssert.Contains("EXTRAPOLATING", sb.ToString());
        }

        [Test]
        public void Summary_BeforeAnyData_DoesNotThrow()
        {
            var s = new NetGraphStats();
            var sb = new StringBuilder();
            s.AppendSummary(sb, 1.0, 0.1);
            StringAssert.Contains("ping n/a", sb.ToString());
            StringAssert.Contains("packet n/a", sb.ToString());
        }
    }
}
