using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using TenTides.Net;
using TenTides.Net.Sim;
using UnityEngine;

namespace TenTides.Tests.EditMode.NetSim
{
    /// <summary>
    /// Nội suy, đo trúng có tua lại (lag comp) và nhận `move` (nguồn của `correct`) dưới mạng xấu: 50/100/150/200 ms RTT,
    /// jitter, mất gói 0–5%. Chạy mã sản xuất (PatchClock/Track, HitBody, PlausibleMove) qua NetLinkSim, 60 s mô phỏng mỗi lần,
    /// 5 hạt giống cố định (kết quả xác định, không chập chờn). Ngưỡng là NGƯỠNG CHẶN HỒI QUY lấy từ số đo (có biên), không phải
    /// yêu cầu thiết kế: bảng số đầy đủ in ra ở TestContext và ghi trong docs/NET-REAL.md.
    /// </summary>
    public class NetSimNetworkTests
    {
        private static readonly uint[] Seeds = { 1, 2, 3, 4, 5 };

        [Serializable]
        private sealed class LagVectorDto
        {
            public double lagInterp;
        }

        /// <summary>LAG_INTERP của server, đọc từ vector netLag.json (cùng nguồn với NetInterpLockTests).</summary>
        private static double ServerLagInterp()
        {
            string path = Path.Combine(Application.dataPath, "Tests/EditMode/Data/netLag.json");
            Assert.IsTrue(File.Exists(path), $"Thiếu netLag.json ({path}). Chạy: npx tsx scripts/unity/vectors/netLag.ts");
            return JsonUtility.FromJson<LagVectorDto>(File.ReadAllText(path)).lagInterp;
        }

        private static List<NetSimRunResult> RunSeeds(NetSimProfile profile, double? lagInterp = null, NetSimLossMode mode = NetSimLossMode.Reliable, double selfSpeed = 8.6,
            bool legacyClock = false, bool legacyServer = false)
        {
            var list = new List<NetSimRunResult>();
            foreach (uint seed in Seeds)
            {
                list.Add(NetSimScenario.Run(new NetSimRunConfig
                {
                    Profile = profile,
                    Seed = seed,
                    PatchMode = mode,
                    SelfSpeed = selfSpeed,
                    ServerLagInterp = lagInterp ?? ServerLagInterp(),
                    LegacyClock = legacyClock,
                    LegacyServer = legacyServer,
                }));
            }

            return list;
        }

        private static double Avg(List<NetSimRunResult> rs, Func<NetSimRunResult, double> f)
        {
            double s = 0;
            foreach (NetSimRunResult r in rs) s += f(r);
            return s / rs.Count;
        }

        private static double Worst(List<NetSimRunResult> rs, Func<NetSimRunResult, double> f)
        {
            double m = double.NegativeInfinity;
            foreach (NetSimRunResult r in rs) m = Math.Max(m, f(r));
            return m;
        }

        [Test]
        public void ClientInterpDelay_IsTheServerLagInterp_ThroughTheNetLagVector()
        {
            Assert.AreEqual(ServerLagInterp(), NetInterp.INTERP_DELAY, 1e-9);
        }

        [Test]
        public void NoNetworkSim_ShotsAllAccepted_InterpolationTight()
        {
            List<NetSimRunResult> rs = RunSeeds(NetSimProfile.Off);
            Assert.AreEqual(0.0, Worst(rs, r => 1.0 - r.AcceptRatio), 1e-12, "mọi phát bắn phải được nhận khi không có trễ");
            Assert.Less(Worst(rs, r => r.InterpMax), 0.12);
            Assert.AreEqual(0.0, Worst(rs, r => r.StarvedFraction));
            Assert.AreEqual(0, Worst(rs, r => r.Rejected));
        }

        [Test]
        public void Rtt50_StillNearPerfect()
        {
            List<NetSimRunResult> rs = RunSeeds(NetSimProfile.P50);
            Assert.GreaterOrEqual(Avg(rs, r => r.AcceptRatio), 0.99);
            Assert.Less(Worst(rs, r => r.InterpP95), 0.1);
            Assert.AreEqual(0.0, Worst(rs, r => r.StarvedFraction));
        }

        [Test]
        public void InterpolationError_StaysBounded_AtEveryProfile()
        {
            // Số đo (5 hạt giống, 60 s, PatchClock nhanh): TB 0,01 / 0,05 / 0,05 / 0,09 / 0,14 / 0,30 m; max mọi ca ≤ 4,9 m (nghẽn gói mất kéo dài).
            // Bản web cũ: TB 0,04 / 0,05 / 0,17 / 0,34 / 0,55 / 0,91 m. Khung ngoại suy tăng (5% → 12% ở 200 ms/5%) vì đồng hồ không còn chạy trước giờ thật:
            // trong lúc nghẽn thật sự hết gói thì băng cạn, và sai số TB / p95 giảm nhiều so với trước.
            double[] meanLimit = { 0.08, 0.08, 0.12, 0.20, 0.30, 0.55 };
            for (int i = 0; i < NetSimProfile.Presets.Count; i++)
            {
                NetSimProfile p = NetSimProfile.Presets[i];
                List<NetSimRunResult> rs = RunSeeds(p);
                Assert.Less(Worst(rs, r => r.InterpMean), meanLimit[i], $"{p.Name} nội suy TB");
                Assert.Less(Worst(rs, r => r.InterpMax), 6.0, $"{p.Name} nội suy max");
                Assert.Less(Worst(rs, r => r.StarvedFraction), 0.20, $"{p.Name} khung ngoại suy");
                foreach (NetSimRunResult r in rs)
                {
                    Assert.IsFalse(double.IsNaN(r.InterpMean) || double.IsInfinity(r.InterpMax), p.Name);
                }
            }
        }

        [Test]
        public void ShotAcceptance_DegradesMonotonically_AndStaysAboveGuard()
        {
            // Số đo TB 5 hạt giống (server mới + PatchClock nhanh): 100% / 100% / 99,1% / 97,4% / 95,2% / 89,0%. Trước khi sửa: 100% / 100% / 91,1% / 78,4% / 63,6% / 30,8%.
            double[] guard = { 0.999, 0.99, 0.96, 0.94, 0.92, 0.85 };
            double prev = 2.0;
            for (int i = 0; i < NetSimProfile.Presets.Count; i++)
            {
                NetSimProfile p = NetSimProfile.Presets[i];
                double acc = Avg(RunSeeds(p), r => r.AcceptRatio);
                Assert.GreaterOrEqual(acc, guard[i], $"{p.Name} tỉ lệ bắn được nhận");
                Assert.LessOrEqual(acc, prev + 1e-9, $"{p.Name} phải không tốt hơn mức nhẹ hơn");
                prev = acc;
            }
        }

        [Test]
        public void ServerLagFix_MeetsTheTargets_AtP150AndP200()
        {
            // Mục tiêu SERVER-LAG: ≥ 95% ở 150 ms/2%, ≥ 85% ở 200 ms/3% (số đo mô hình ghi ở PrintResultTable).
            Assert.GreaterOrEqual(Avg(RunSeeds(NetSimProfile.P150), r => r.AcceptRatio), 0.95, "p150");
            Assert.GreaterOrEqual(Avg(RunSeeds(NetSimProfile.P200), r => r.AcceptRatio), 0.85, "p200");
        }

        [Test]
        public void LegacyServerAndClock_ReproduceTheBug_SoTheFixIsMeasuredAgainstSomething()
        {
            // Server cũ (rtt trung bình trượt, dung sai cố định, nhịp bắn cứng) + PatchClock bản web: số cũ trong docs/NET-REAL.md §3.1.
            double p150 = Avg(RunSeeds(NetSimProfile.P150, legacyClock: true, legacyServer: true), r => r.AcceptRatio);
            double p200 = Avg(RunSeeds(NetSimProfile.P200, legacyClock: true, legacyServer: true), r => r.AcceptRatio);
            Assert.Less(p150, 0.85, "p150 cũ");
            Assert.Less(p200, 0.70, "p200 cũ");
            Assert.Greater(Avg(RunSeeds(NetSimProfile.P150), r => r.AcceptRatio), p150 + 0.10);
            Assert.Greater(Avg(RunSeeds(NetSimProfile.P200), r => r.AcceptRatio), p200 + 0.15);
        }

        [Test]
        public void EachFixHelpsOnItsOwn_AtP200()
        {
            double legacy = Avg(RunSeeds(NetSimProfile.P200, legacyClock: true, legacyServer: true), r => r.AcceptRatio);
            double serverOnly = Avg(RunSeeds(NetSimProfile.P200, legacyClock: true, legacyServer: false), r => r.AcceptRatio);
            double clockOnly = Avg(RunSeeds(NetSimProfile.P200, legacyClock: false, legacyServer: true), r => r.AcceptRatio);
            double both = Avg(RunSeeds(NetSimProfile.P200), r => r.AcceptRatio);
            Assert.Greater(serverOnly, legacy + 0.05, "chỉ sửa server");
            Assert.Greater(clockOnly, legacy + 0.05, "chỉ sửa đồng hồ client");
            Assert.GreaterOrEqual(both, Math.Max(serverOnly, clockOnly) - 0.01, "sửa cả hai không tệ hơn sửa một");
        }

        [Test]
        public void Rewind_NeverExceedsTheCap_AtAnyProfile_EvenAfterCongestionSpikes()
        {
            // Không cho bắn xuyên thời gian vô lý: tua lại tối đa 0,6 s như cũ; trung vị còn chặt hơn (mẫu nghẽn bị bỏ) nên thực tế thấp hơn.
            foreach (NetSimProfile p in NetSimProfile.Presets)
            {
                List<NetSimRunResult> rs = RunSeeds(p);
                Assert.LessOrEqual(Worst(rs, r => r.RewindMaxMs), NetSimScenario.LagMaxRewind * 1000.0 + 1e-9, p.Name);
                List<NetSimRunResult> old = RunSeeds(p, legacyClock: true, legacyServer: true);
                // Có mất gói: trung vị không bao giờ tua lùi hơn trung bình trượt cũ. Không mất gói: hai cách ngang nhau (lệch vài ms do mẫu).
                double tolerance = p.LossPercent > 0 ? 1e-9 : 5.0;
                Assert.LessOrEqual(Worst(rs, r => r.RewindMaxMs), Worst(old, r => r.RewindMaxMs) + tolerance, $"{p.Name}: tua lại tối đa không lớn hơn server cũ");
            }
        }

        [Test]
        public void LegitMovement_IsNeverRejected_AtAnyProfile_WithWideSafetyMargin()
        {
            // Server cho phép 16 × 1,5 × 1,5 = 36 m/s × max(elapsed, 100 ms); chạy nước rút 8,6 m/s chỉ dùng ≤ 20% dù gói dồn cục sau nghẽn.
            foreach (NetSimProfile p in NetSimProfile.Presets)
            {
                List<NetSimRunResult> rs = RunSeeds(p);
                Assert.AreEqual(0, Worst(rs, r => r.Rejected), $"{p.Name} không được sinh `correct` khi đi đúng tốc độ");
                Assert.Less(Worst(rs, r => r.MoveMarginMax), 0.5, $"{p.Name} dư địa move");
            }
        }

        [Test]
        public void SpeedCheat_IsStillRejected_SoTheModelCanSeeCorrect()
        {
            NetSimRunResult r = NetSimScenario.Run(new NetSimRunConfig { Profile = NetSimProfile.P100, SelfSpeed = 60.0, Seed = 1, ServerLagInterp = ServerLagInterp() });
            Assert.Greater(r.Rejected, r.Moves / 2, "60 m/s vượt 36 m/s của server: phần lớn move phải bị từ chối");
            Assert.Greater(r.CorrectsPerMinute, 100.0);
        }

        [Test]
        public void OwnPositionDeviation_GrowsWithRtt_AndShotOriginRuleNeverTrips()
        {
            // Số đo TB: 0,22 / 0,50 / 0,76 / 1,02 / 1,32 / 1,49 m (max từng khung tới 13 m khi nghẽn dài ở 200 ms + 5%).
            // Server bỏ phát bắn khi gốc tia cách chỗ nó biết > 4 m; phát bắn đi cùng hàng đợi với move nên server luôn biết chỗ mới nhất.
            double prev = 0.0;
            foreach (NetSimProfile p in NetSimProfile.Presets)
            {
                List<NetSimRunResult> rs = RunSeeds(p);
                double mean = Avg(rs, r => r.OwnDevMean);
                Assert.GreaterOrEqual(mean, prev - 1e-9, $"{p.Name} lệch TB không giảm theo mức mạng xấu hơn");
                prev = mean;
                Assert.Less(mean, 2.0, $"{p.Name} lệch vị trí TB");
                Assert.AreEqual(0, Worst(rs, r => r.OriginRejected), $"{p.Name} bỏ phát vì gốc tia");
            }
        }

        [Test]
        public void MismatchedLagInterp_BreaksHitDetection_WhichIsWhyTheConstantIsLocked()
        {
            double server = ServerLagInterp();
            double baseMiss = Avg(RunSeeds(NetSimProfile.P50, server), r => r.MissMean);
            double offBy50ms = Avg(RunSeeds(NetSimProfile.P50, server + 0.05), r => r.MissMean);
            double offBy200ms = Avg(RunSeeds(NetSimProfile.P50, server + 0.2), r => r.AcceptRatio);
            // 5,6 m/s × 50 ms = 0,28 m thêm vào độ lệch; 200 ms = 1,1 m, vượt hẳn dung sai 0,5 m.
            Assert.Greater(offBy50ms - baseMiss, 0.2);
            Assert.Less(offBy200ms, 0.2);
        }

        [Test]
        public void LossyDatagramStream_DoesNotBreakTrack_NoNaN_BoundedError()
        {
            // Track chịu được gói mất hẳn (UDP/WebTransport sau này): sai số vẫn có hạn, không NaN.
            var profile = new NetSimProfile("100/10/5", 100, 10, 5);
            List<NetSimRunResult> rs = RunSeeds(profile, null, NetSimLossMode.Datagram);
            foreach (NetSimRunResult r in rs)
            {
                Assert.IsFalse(double.IsNaN(r.InterpMean));
                Assert.Less(r.InterpMax, 1.5);
                Assert.Less(r.InterpMean, 0.2);
            }
        }

        [Test]
        public void PrintResultTable_ForDocs()
        {
            var rows = new List<NetSimRunResult>();
            foreach (NetSimProfile p in NetSimProfile.Presets)
            {
                List<NetSimRunResult> rs = RunSeeds(p);
                // Gộp 5 hạt giống: TB của các số trung bình, max của các số max.
                rows.Add(new NetSimRunResult
                {
                    Name = p.Name,
                    InterpMean = Avg(rs, r => r.InterpMean),
                    InterpP95 = Avg(rs, r => r.InterpP95),
                    InterpMax = Worst(rs, r => r.InterpMax),
                    StarvedFraction = Avg(rs, r => r.StarvedFraction),
                    Shots = (int)Avg(rs, r => r.Shots),
                    ShotsAccepted = (int)Math.Round(Avg(rs, r => r.ShotsAccepted)),
                    RateRejected = (int)Math.Round(Avg(rs, r => r.RateRejected)),
                    OriginRejected = (int)Math.Round(Avg(rs, r => r.OriginRejected)),
                    MissMean = Avg(rs, r => r.MissMean),
                    MissP95 = Avg(rs, r => r.MissP95),
                    MissMax = Worst(rs, r => r.MissMax),
                    RttEstimateMeanMs = Avg(rs, r => r.RttEstimateMeanMs),
                    RewindMaxMs = Worst(rs, r => r.RewindMaxMs),
                    Rejected = (int)Worst(rs, r => r.Rejected),
                    Moves = (int)Avg(rs, r => r.Moves),
                    MoveMarginMax = Worst(rs, r => r.MoveMarginMax),
                    OwnDevMean = Avg(rs, r => r.OwnDevMean),
                    OwnDevP95 = Avg(rs, r => r.OwnDevP95),
                    OwnDevMax = Worst(rs, r => r.OwnDevMax),
                });
            }

            TestContext.WriteLine("NETSIM-TABLE-BEGIN");
            TestContext.WriteLine(NetSimScenario.FormatTable(rows));
            TestContext.WriteLine("NETSIM-TABLE-END");
            Assert.AreEqual(NetSimProfile.Presets.Count, rows.Count);
        }
    }
}
