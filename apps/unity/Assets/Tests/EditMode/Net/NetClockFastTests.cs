using System;
using System.IO;
using NUnit.Framework;
using TenTides.Net;
using UnityEngine;

namespace TenTides.Tests.EditMode
{
    /// <summary>
    /// PatchClock chế độ bám nhanh (NetClient dùng <c>new PatchClock(true)</c>): khớp bản TS (scripts/unity/netsim/patchClock.ts, vector
    /// netClockVector.json) và vẫn đúng bản web khi để mặc định (vector netInterp.json do NetInterpTests kiểm).
    /// </summary>
    public class NetClockFastTests
    {
        private const double Tolerance = 1e-9;

        [Serializable]
        private sealed class StepDto
        {
            public double time;
            public double interval;
        }

        [Serializable]
        private sealed class CaseDto
        {
            public string name;
            public double[] nows;
            public StepDto[] fast;
            public StepDto[] legacy;
        }

        [Serializable]
        private sealed class VectorDto
        {
            public CaseDto[] cases;
        }

        private static VectorDto Load()
        {
            string path = Path.Combine(Application.dataPath, "Tests/EditMode/Net/netClockVector.json");
            Assert.IsTrue(File.Exists(path), $"Thiếu {path}. Chạy: npx tsx scripts/unity/netsim/clockVector.ts");
            VectorDto v = JsonUtility.FromJson<VectorDto>(File.ReadAllText(path));
            Assert.IsNotNull(v);
            Assert.IsNotNull(v.cases);
            Assert.GreaterOrEqual(v.cases.Length, 3);
            return v;
        }

        [Test]
        public void FastClock_MatchesTypeScript_OnEveryCase()
        {
            foreach (CaseDto c in Load().cases)
            {
                Assert.Greater(c.nows.Length, 20, c.name);
                var clock = new PatchClock(true);
                for (int i = 0; i < c.nows.Length; i++)
                {
                    double t = clock.Tick(c.nows[i]);
                    Assert.AreEqual(c.fast[i].time, t, Tolerance, $"{c.name} nhanh Tick[{i}].time");
                    Assert.AreEqual(c.fast[i].interval, clock.Interval, Tolerance, $"{c.name} nhanh Tick[{i}].interval");
                }
            }
        }

        [Test]
        public void DefaultClock_StaysTheWebVersion_OnTheSameData()
        {
            foreach (CaseDto c in Load().cases)
            {
                var clock = new PatchClock();
                Assert.IsFalse(clock.FastCatchUp);
                for (int i = 0; i < c.nows.Length; i++)
                {
                    double t = clock.Tick(c.nows[i]);
                    Assert.AreEqual(c.legacy[i].time, t, Tolerance, $"{c.name} cũ Tick[{i}].time");
                    Assert.AreEqual(c.legacy[i].interval, clock.Interval, Tolerance, $"{c.name} cũ Tick[{i}].interval");
                }
            }
        }

        [Test]
        public void AfterABurst_FastClockReturnsToRealTimeSooner_ThanTheWebClock()
        {
            // 20 Hz đều tới t = 1,0; nghẽn 0,2 s; rồi 4 gói dồn cục cách nhau 1 ms; rồi lại 20 Hz đều. Đồng hồ không bao giờ được đi sau giờ đến thật
            // quá nhiều (hình vẽ cũ), và sau dồn cục phải về sát giờ thật nhanh hơn bản web.
            double[] nows = BurstStream();
            var web = new PatchClock();
            var fast = new PatchClock(true);
            double webLead = 0.0;
            double fastLead = 0.0;
            for (int i = 0; i < nows.Length; i++)
            {
                web.Tick(nows[i]);
                fast.Tick(nows[i]);
                if (i >= nows.Length - 10)
                {
                    // Đồng hồ chạy trước giờ đến bao nhiêu (dương = nhãn gói muộn hơn thực tế).
                    webLead = Math.Max(webLead, web.Time - nows[i]);
                    fastLead = Math.Max(fastLead, fast.Time - nows[i]);
                }
            }

            Assert.LessOrEqual(fastLead, webLead + 1e-12, "đồng hồ nhanh không được chạy trước giờ thật hơn bản web");
            Assert.Less(fastLead, 0.02, "10 gói sau đợt dồn cục: nhãn thời gian phải về sát giờ đến");
        }

        [Test]
        public void SteadyTraffic_IsNotDisturbed_ByTheFastGain()
        {
            // Mạng êm (jitter ± 4 ms): hai đồng hồ cho nhãn lệch nhau chỉ vài ms, không làm hình rung thêm.
            var web = new PatchClock();
            var fast = new PatchClock(true);
            var rng = new System.Random(5);
            double maxDiff = 0.0;
            for (int i = 0; i < 400; i++)
            {
                double now = i * 0.05 + (rng.NextDouble() * 2.0 - 1.0) * 0.004;
                double a = web.Tick(now);
                double b = fast.Tick(now);
                if (i > 20) maxDiff = Math.Max(maxDiff, Math.Abs(a - b));
            }

            Assert.Less(maxDiff, 0.01);
        }

        [Test]
        public void FastClock_LateGainAndSnapAreUnchanged()
        {
            // Gói muộn hơn dự đoán: vẫn kéo 10% (cùng bản web), và lệch > 0,25 s thì đặt thẳng về giờ đến.
            var web = new PatchClock();
            var fast = new PatchClock(true);
            foreach (double now in new[] { 1.0, 1.05, 1.10, 1.17, 1.22, 1.5, 1.55 })
            {
                Assert.AreEqual(web.Tick(now), fast.Tick(now), Tolerance, $"now={now}");
            }
        }

        [Test]
        public void EarlyGain_IsHalf_AndOnlyWhenPacketIsEarly()
        {
            var fast = new PatchClock(true);
            fast.Tick(1.0);
            // Gói thứ hai cách 30 ms: nhịp ước lượng 0,05 + (0,03 − 0,05) × 0,05 = 0,049, dự đoán 1,049; gói tới 1,03 (sớm 19 ms): kéo 50%.
            Assert.AreEqual(1.049 + (1.03 - 1.049) * 0.5, fast.Tick(1.03), 1e-9);
            // Gói muộn hơn dự đoán: kéo 10%.
            double predicted = fast.Time + fast.Interval + (0.1 - fast.Interval) * 0.05;
            Assert.AreEqual(predicted + (1.13 - predicted) * 0.1, fast.Tick(1.13), 1e-9);
        }

        private static double[] BurstStream()
        {
            var list = new System.Collections.Generic.List<double>();
            double t = 0.0;
            for (; t < 1.0; t += 0.05) list.Add(t);
            double after = t + 0.2;
            for (int i = 0; i < 4; i++) list.Add(after + i * 0.001);
            double n = after + 0.05;
            for (int i = 0; i < 40; i++, n += 0.05) list.Add(n);
            return list.ToArray();
        }
    }
}
