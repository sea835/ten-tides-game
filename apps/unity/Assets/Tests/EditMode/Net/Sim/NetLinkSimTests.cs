using System;
using System.IO;
using NUnit.Framework;
using TenTides.Net.Sim;
using UnityEngine;

namespace TenTides.Tests.EditMode.NetSim
{
    /// <summary>Bộ giả lập đường truyền: khớp bản TS (vector), đúng mô hình trễ/jitter/mất gói, đọc cờ dòng lệnh.</summary>
    public class NetLinkSimTests
    {
        [Serializable]
        private sealed class ProfileDto
        {
            public string name;
            public double rttMs;
            public double jitterMs;
            public double lossPercent;
        }

        [Serializable]
        private sealed class CaseDto
        {
            public string profile;
            public long seed;
            public string mode;
            public double[] dues;
        }

        [Serializable]
        private sealed class VectorDto
        {
            public string source;
            public int sends;
            public int sendStepDivisor;
            public long rngSeed;
            public double[] rngFirst;
            public ProfileDto[] profiles;
            public CaseDto[] cases;
        }

        private static VectorDto LoadVector()
        {
            string path = Path.Combine(Application.dataPath, "Tests/EditMode/Net/Sim/netsimVector.json");
            Assert.IsTrue(File.Exists(path), $"Thiếu netsimVector.json ({path}). Chạy: cd apps/server && npx tsx ../../scripts/unity/netsim/vector.ts");
            VectorDto v = JsonUtility.FromJson<VectorDto>(File.ReadAllText(path));
            Assert.IsNotNull(v);
            Assert.IsNotNull(v.cases);
            return v;
        }

        [Test]
        public void Rng_MatchesTypeScriptMulberry32()
        {
            VectorDto v = LoadVector();
            var link = new NetLinkSim(NetSimProfile.Off, (uint)v.rngSeed);
            for (int i = 0; i < v.rngFirst.Length; i++)
            {
                Assert.AreEqual(v.rngFirst[i], link.NextUnit(), 1e-15, $"số ngẫu nhiên thứ {i}");
            }
        }

        [Test]
        public void Presets_MatchTypeScript()
        {
            VectorDto v = LoadVector();
            Assert.AreEqual(v.profiles.Length, NetSimProfile.Presets.Count);
            for (int i = 0; i < v.profiles.Length; i++)
            {
                NetSimProfile p = NetSimProfile.Presets[i];
                Assert.AreEqual(v.profiles[i].name, p.Name);
                Assert.AreEqual(v.profiles[i].rttMs, p.RttMs, 0.0, p.Name);
                Assert.AreEqual(v.profiles[i].jitterMs, p.JitterMs, 0.0, p.Name);
                Assert.AreEqual(v.profiles[i].lossPercent, p.LossPercent, 0.0, p.Name);
            }
        }

        [Test]
        public void Schedule_MatchesTypeScriptForEveryProfileSeedAndMode()
        {
            VectorDto v = LoadVector();
            Assert.AreEqual(36, v.cases.Length);
            foreach (CaseDto c in v.cases)
            {
                NetSimProfile profile = null;
                foreach (NetSimProfile p in NetSimProfile.Presets)
                {
                    if (p.Name == c.profile) profile = p;
                }

                Assert.IsNotNull(profile, c.profile);
                NetSimLossMode mode = c.mode == "datagram" ? NetSimLossMode.Datagram : NetSimLossMode.Reliable;
                var link = new NetLinkSim(profile, (uint)c.seed, mode);
                for (int i = 0; i < v.sends; i++)
                {
                    double due = link.Schedule(i / (double)v.sendStepDivisor);
                    double want = c.dues[i];
                    if (want < 0)
                    {
                        Assert.IsTrue(double.IsNaN(due), $"{c.profile}/{c.seed}/{c.mode} gói {i} phải mất");
                    }
                    else
                    {
                        Assert.AreEqual(want, due, 1e-9, $"{c.profile}/{c.seed}/{c.mode} gói {i}");
                    }
                }
            }
        }

        [Test]
        public void Off_DeliversInstantly()
        {
            var link = new NetLinkSim(NetSimProfile.Off, 1);
            for (int i = 0; i < 100; i++)
            {
                Assert.AreEqual(i * 0.01, link.Schedule(i * 0.01), 1e-12);
            }
        }

        [Test]
        public void Reliable_NeverLoses_KeepsOrder_AndDelaysWithinBounds()
        {
            var profile = new NetSimProfile("t", 100, 20, 0);
            var link = new NetLinkSim(profile, 7);
            double prev = double.NegativeInfinity;
            for (int i = 0; i < 5000; i++)
            {
                double send = i / 15.0;
                double due = link.Schedule(send);
                Assert.IsFalse(double.IsNaN(due));
                Assert.GreaterOrEqual(due, prev, "thứ tự gói");
                prev = due;
                // một chiều 50 ms ± 20 ms (không loss: nghẽn đầu hàng chỉ kéo dài chút ít do jitter đảo thứ tự)
                Assert.GreaterOrEqual(due - send, 0.03 - 1e-9);
            }

            Assert.AreEqual(0, link.Dropped);
            Assert.AreEqual(0, link.Retransmitted);
        }

        [Test]
        public void Reliable_LossRateMatchesProfile_AndAddsRetransmitDelay()
        {
            var profile = new NetSimProfile("t", 100, 0, 5);
            var link = new NetLinkSim(profile, 99);
            const int n = 20000;
            double maxExtra = 0;
            for (int i = 0; i < n; i++)
            {
                double send = i / 15.0;
                double due = link.Schedule(send);
                maxExtra = Math.Max(maxExtra, due - send - 0.05);
            }

            double rate = link.Retransmitted / (double)n;
            Assert.AreEqual(0.05, rate, 0.01, "tỉ lệ gói phải gửi lại ≈ 5%");
            Assert.AreEqual(0, link.Dropped, "TCP không bao giờ mất tin");
            // RTO = max(200 ms, RTT) = 200 ms: gói mất tới trễ ít nhất 200 ms.
            Assert.GreaterOrEqual(maxExtra, 0.2 - 1e-9);
        }

        [Test]
        public void Datagram_DropsAtProfileRate_AndMayReorder()
        {
            var profile = new NetSimProfile("t", 100, 80, 5);
            var link = new NetLinkSim(profile, 5, NetSimLossMode.Datagram);
            const int n = 20000;
            int reordered = 0;
            double prev = double.NegativeInfinity;
            for (int i = 0; i < n; i++)
            {
                double due = link.Schedule(i / 60.0);
                if (double.IsNaN(due)) continue;
                if (due < prev) reordered++;
                prev = due;
            }

            Assert.AreEqual(0.05, link.Dropped / (double)n, 0.01);
            Assert.Greater(reordered, 0, "jitter lớn hơn khoảng cách gói phải làm gói đảo thứ tự");
        }

        [Test]
        public void SameSeed_SameResult_DifferentSeed_Differs()
        {
            var a = new NetLinkSim(NetSimProfile.P150, 3);
            var b = new NetLinkSim(NetSimProfile.P150, 3);
            var c = new NetLinkSim(NetSimProfile.P150, 4);
            bool differs = false;
            for (int i = 0; i < 200; i++)
            {
                double da = a.Schedule(i * 0.05);
                Assert.AreEqual(da, b.Schedule(i * 0.05), 0.0);
                if (c.Schedule(i * 0.05) != da) differs = true;
            }

            Assert.IsTrue(differs);
        }

        [Test]
        public void Queue_DeliversInDueOrder_AndOnlyWhenDue()
        {
            var q = new NetSimQueue<int>(new NetLinkSim(new NetSimProfile("t", 200, 0, 0), 1));
            q.Enqueue(0.0, 1);
            q.Enqueue(0.05, 2);
            var got = new System.Collections.Generic.List<int>();
            Assert.AreEqual(0, q.Drain(0.09, got.Add));
            Assert.AreEqual(1, q.Drain(0.1, got.Add));
            Assert.AreEqual(1, q.Drain(0.2, got.Add));
            CollectionAssert.AreEqual(new[] { 1, 2 }, got);
        }

        [Test]
        public void Profile_ParsesPresetsCustomAndRejectsGarbage()
        {
            Assert.IsTrue(NetSimProfile.TryParse("P150", out NetSimProfile p));
            Assert.AreSame(NetSimProfile.P150, p);
            Assert.IsTrue(NetSimProfile.TryParse("off", out p));
            Assert.IsTrue(p.IsOff);

            Assert.IsTrue(NetSimProfile.TryParse("150/20/2", out p));
            Assert.AreEqual(150, p.RttMs);
            Assert.AreEqual(20, p.JitterMs);
            Assert.AreEqual(2, p.LossPercent);
            Assert.IsTrue(NetSimProfile.TryParse("120", out p));
            Assert.AreEqual(120, p.RttMs);
            Assert.AreEqual(0, p.LossPercent);
            Assert.IsTrue(NetSimProfile.TryParse("80,5,1.5", out p));
            Assert.AreEqual(1.5, p.LossPercent);

            Assert.IsFalse(NetSimProfile.TryParse("", out _));
            Assert.IsFalse(NetSimProfile.TryParse("abc", out _));
            Assert.IsFalse(NetSimProfile.TryParse("-5", out _));
            Assert.IsFalse(NetSimProfile.TryParse("1/2/3/4", out _));
            Assert.IsFalse(NetSimProfile.TryParse("NaN", out _));
        }

        [Test]
        public void Profile_ClampsAbsurdValues_AndCyclesThroughPresets()
        {
            var p = new NetSimProfile("x", 99999, -4, 999);
            Assert.AreEqual(NetSimProfile.MaxRttMs, p.RttMs);
            Assert.AreEqual(0, p.JitterMs);
            Assert.AreEqual(NetSimProfile.MaxLossPercent, p.LossPercent);

            NetSimProfile cur = NetSimProfile.Off;
            for (int i = 0; i < NetSimProfile.Presets.Count; i++)
            {
                cur = NetSimProfile.Next(cur, 1);
            }

            Assert.AreSame(NetSimProfile.Off, cur, "đi hết vòng thì về Off");
            Assert.AreSame(NetSimProfile.P200Loss5, NetSimProfile.Next(NetSimProfile.Off, -1));
        }

        [Test]
        public void Settings_ParseArgs_ReadsFlagsEnvAndIgnoresBadFlag()
        {
            NetSimSettings.ParseArgs(new[] { "game", "-netsim", "p150", "-netsim-seed", "77" }, null, out NetSimProfile p, out uint seed);
            Assert.AreSame(NetSimProfile.P150, p);
            Assert.AreEqual(77u, seed);

            NetSimSettings.ParseArgs(new[] { "-netsim", "150/20/2" }, null, out p, out seed);
            Assert.AreEqual(150, p.RttMs);
            Assert.AreEqual(NetSimSettings.DefaultSeed, seed);

            // Cờ lỗi: giữ giá trị từ biến môi trường, không ném.
            NetSimSettings.ParseArgs(new[] { "-netsim", "rác" }, "p100", out p, out _);
            Assert.AreSame(NetSimProfile.P100, p);

            // Cờ ở cuối không có giá trị.
            NetSimSettings.ParseArgs(new[] { "-netsim" }, null, out p, out _);
            Assert.IsTrue(p.IsOff);

            NetSimSettings.ParseArgs(null, null, out p, out _);
            Assert.IsTrue(p.IsOff);
        }

        [Test]
        public void Settings_AvailableInEditor_AndSetNotifies()
        {
            NetSimSettings.ResetForTests();
            try
            {
                Assert.IsTrue(NetSimSettings.Available, "Editor/Development Build có bộ giả lập");
                NetSimProfile seen = null;
                NetSimSettings.Changed += x => seen = x;
                NetSimSettings.Set(NetSimProfile.P100);
                Assert.AreSame(NetSimProfile.P100, seen);
                Assert.AreSame(NetSimProfile.P150, NetSimSettings.Cycle(1));
            }
            finally
            {
                NetSimSettings.ResetForTests();
            }
        }
    }
}
