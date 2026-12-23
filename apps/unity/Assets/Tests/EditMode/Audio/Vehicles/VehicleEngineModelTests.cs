using System.Collections.Generic;
using NUnit.Framework;
using TenTides.Audio;
using UnityEngine;

namespace TenTides.Tests.EditMode.AudioVehicles
{
    /// <summary>Mô hình vòng tua / số / tải (B-AUD-4) và bảng ngân sách vòng lặp.</summary>
    public class VehicleEngineModelTests
    {
        private const float Dt = 1f / 60f;

        private static EngineMix Run(VehicleEngineModel m, float seconds, EngineFrame f)
        {
            EngineMix last = default;
            int n = Mathf.RoundToInt(seconds / Dt);
            for (int i = 0; i < n; i++) last = m.Step(Dt, in f);
            return last;
        }

        [Test]
        public void Tank_RpmFollowsSpeed_WithLag_AndLayersCrossFadeEqualPower()
        {
            var m = new VehicleEngineModel(VehicleEngineProfile.For(EngineKind.Tank));
            EngineMix idle = Run(m, 3f, new EngineFrame { Speed = 0f });
            Assert.Less(idle.Rpm, 0.2f);
            Assert.Greater(idle.IdleLevel, idle.RevLevel * 3f, "đứng yên: idle áp đảo");
            Assert.AreEqual(0f, idle.TrackLevel, 1e-3f, "đứng yên: xích im");

            // Tăng ga: sau 0,3 s vòng tua chưa kịp lên hết (quán tính nặng), sau 6 s thì lên.
            var rise = Run(m, 0.3f, new EngineFrame { Speed = 8f, Load = 1f });
            Assert.Less(rise.Rpm, 0.6f);
            EngineMix full = Run(m, 6f, new EngineFrame { Speed = 8f, Load = 0f });
            Assert.Greater(full.Rpm, 0.8f);
            Assert.Greater(full.RevLevel, full.IdleLevel * 3f, "chạy hết ga: rev áp đảo");
            Assert.Greater(full.TrackLevel, 0.4f);
            Assert.Greater(full.TrackRate, 1.4f, "xích lách cạch nhanh theo tốc độ");
            Assert.Greater(full.BasicRate, idle.BasicRate);

            VehicleEngineModel.CrossFade(0.37f, out float i, out float r);
            Assert.AreEqual(1f, i * i + r * r, 1e-5f, "equal-power");
        }

        [Test]
        public void Tank_BasicMatchesWebFormula()
        {
            // TS: guns.ts: k = min(1, |v|/8); level (0.35 + 0.35k)·(local ? 0.7 : 1); rate 0.8 + 0.4k. rpm ở trạng thái ổn định ≈ 0.1 + 0.78k.
            var m = new VehicleEngineModel(VehicleEngineProfile.For(EngineKind.Tank));
            EngineMix a = Run(m, 20f, new EngineFrame { Speed = 8f });
            Assert.AreEqual(0.88f, a.Rpm, 0.01f);
            Assert.AreEqual(0.35f + 0.35f * a.Rpm, a.BasicLevel, 1e-4f);
            Assert.AreEqual(0.8f + 0.4f * a.Rpm, a.BasicRate, 1e-4f);
            var loc = new VehicleEngineModel(VehicleEngineProfile.For(EngineKind.Tank));
            EngineMix b = Run(loc, 20f, new EngineFrame { Speed = 8f, Local = true });
            Assert.AreEqual(a.BasicLevel * 0.7f, b.BasicLevel, 1e-3f);
        }

        [Test]
        public void Jeep_ShiftsGears_RpmDropsAfterUpshift()
        {
            Assert.AreEqual(0, VehicleEngineModel.JeepGearFor(0f));
            Assert.AreEqual(0, VehicleEngineModel.JeepGearFor(0.24f));
            Assert.AreEqual(1, VehicleEngineModel.JeepGearFor(0.26f));
            Assert.AreEqual(3, VehicleEngineModel.JeepGearFor(1f));

            var m = new VehicleEngineModel(VehicleEngineProfile.For(EngineKind.Jeep));
            float prevRpm = 0f;
            float maxDrop = 0f;
            int shifts = 0;
            float speed = 0f;
            for (int i = 0; i < 60 * 12; i++)
            {
                speed = Mathf.Min(21f, speed + 3f * Dt);
                EngineMix mix = m.Step(Dt, new EngineFrame { Speed = speed, Load = 1f });
                if (mix.Shifted) shifts++;
                maxDrop = Mathf.Max(maxDrop, prevRpm - mix.Rpm);
                prevRpm = mix.Rpm;
            }

            Assert.AreEqual(3, shifts, "đi từ 0 tới tốc độ tối đa: sang số 2, 3, 4");
            Assert.Greater(maxDrop, 0.02f, "tua phải tụt khi sang số");
            Assert.AreEqual(3, m.Gear);
        }

        [Test]
        public void Jeep_ShiftDipLowersLevelBriefly()
        {
            var m = new VehicleEngineModel(VehicleEngineProfile.For(EngineKind.Jeep));
            float speed = 0f;
            float minLevel = 99f;
            float maxLevel = 0f;
            for (int i = 0; i < 60 * 12; i++)
            {
                speed = Mathf.Min(21f, speed + 3f * Dt);
                EngineMix mix = m.Step(Dt, new EngineFrame { Speed = speed });
                if (i > 120)
                {
                    float expect = 0.3f + 0.4f * Mathf.Clamp01(speed / 21f);
                    float ratio = mix.BasicLevel / expect;
                    minLevel = Mathf.Min(minLevel, ratio);
                    maxLevel = Mathf.Max(maxLevel, ratio);
                }
            }

            Assert.Less(minLevel, 0.9f, "có chỗ lõm khi sang số");
            Assert.AreEqual(1f, maxLevel, 0.01f);
        }

        [Test]
        public void Boat_RhibRevsHigherThanBoat()
        {
            var boat = new VehicleEngineModel(VehicleEngineProfile.For(EngineKind.Boat));
            var rhib = new VehicleEngineModel(VehicleEngineProfile.For(EngineKind.Rhib));
            EngineMix b = Run(boat, 6f, new EngineFrame { Speed = 15f });
            EngineMix r = Run(rhib, 6f, new EngineFrame { Speed = 26f });
            Assert.Greater(r.BasicRate, b.BasicRate, "rhib rít cao hơn thuyền (TS: high 1.35)");
            Assert.Greater(b.RevLevel, b.IdleLevel);
        }

        [Test]
        public void Heli_SilentWhenSpinZero_BladeRateTracksSpin_LayersAdd()
        {
            var m = new VehicleEngineModel(VehicleEngineProfile.For(EngineKind.Heli));
            EngineMix off = m.Step(Dt, new EngineFrame { Spin = 0f });
            Assert.AreEqual(0f, off.BasicLevel, 1e-6f);
            Assert.AreEqual(0f, off.RevLevel, 1e-6f);

            EngineMix half = m.Step(Dt, new EngineFrame { Spin = 0.5f });
            EngineMix full = m.Step(Dt, new EngineFrame { Spin = 1f, Load = 1f });
            Assert.Greater(full.IdleLevel, half.IdleLevel);
            Assert.Greater(full.IdleRate, half.IdleRate);
            Assert.AreEqual(0.55f + 0.45f * 1f + 0.04f, full.IdleRate, 1e-4f, "TS: 0.55 + 0.45·spin");
            Assert.Greater(full.RevLevel, 0.1f, "tua-bin cộng vào nhịp cánh");
            Assert.AreEqual(full.BasicLevel, full.IdleLevel, 1e-6f);

            // TS: (0.15 + 0.55s)(0.85 + 0.25 load)·s ở s = 1, load = 1 → 0,7 × 1,1 = 0,77.
            Assert.AreEqual(0.77f, full.IdleLevel, 1e-4f);
            EngineMix loc = m.Step(Dt, new EngineFrame { Spin = 1f, Load = 1f, Local = true });
            Assert.AreEqual(0.77f * 0.55f, loc.IdleLevel, 1e-4f);
        }

        [Test]
        public void ShipAndPlane_FollowWebFormulas()
        {
            var ship = new VehicleEngineModel(VehicleEngineProfile.For(EngineKind.Ship));
            EngineMix small = ship.Step(Dt, new EngineFrame { Load = 1f, Size = 0.5f });
            EngineMix big = ship.Step(Dt, new EngineFrame { Load = 1f, Size = 2f });
            Assert.AreEqual(0.45f, big.BasicLevel, 1e-5f);
            Assert.AreEqual(1.05f / Mathf.Sqrt(2f), big.BasicRate, 1e-4f);
            Assert.Greater(small.BasicRate, big.BasicRate, "tàu lớn phát chậm hơn cho trầm");
            EngineMix aboard = ship.Step(Dt, new EngineFrame { Load = 1f, Size = 2f, Local = true });
            Assert.AreEqual(0.22f, aboard.BasicLevel, 1e-5f);

            var plane = new VehicleEngineModel(VehicleEngineProfile.For(EngineKind.Plane));
            EngineMix p = plane.Step(Dt, new EngineFrame { Load = 1f });
            Assert.AreEqual(0.5f, p.BasicLevel, 1e-5f);
            Assert.AreEqual(1.1f, p.BasicRate, 1e-5f);
            EngineMix fast = plane.Step(Dt, new EngineFrame { Load = 2f });
            Assert.AreEqual(0.8f + 0.3f * 1.3f, fast.BasicRate, 1e-5f, "kẹp 1,3");
        }

        [Test]
        public void Profiles_AllKindsDefined_WithSensibleHearing()
        {
            foreach (EngineKind k in System.Enum.GetValues(typeof(EngineKind)))
            {
                VehicleEngineProfile p = VehicleEngineProfile.For(k);
                Assert.AreEqual(k, p.Kind);
                Assert.IsNotNull(p.BasicGroup, k.ToString());
                Assert.Greater(p.Hearing, 50f);
                Assert.Greater(p.CabinCutoff, 500f);
                Assert.Less(p.CabinCutoff, 10000f);
            }

            Assert.GreaterOrEqual(VehicleEngineProfile.For(EngineKind.Tank).Hearing, 110f, "không nhỏ hơn bản web");
            Assert.AreEqual(900f, VehicleEngineProfile.For(EngineKind.Plane).Hearing);
            Assert.AreEqual(3, VehicleEngineProfile.For(EngineKind.Tank).FullLoopCost);
            Assert.IsTrue(VehicleEngineProfile.TryFromVehicleKind("rhib", out EngineKind rk) && rk == EngineKind.Rhib);
            Assert.IsFalse(VehicleEngineProfile.TryFromVehicleKind("mortar", out _));
        }

        // ------------------------------------------------------------------ ngân sách

        private static EngineCandidate Cand(string key, EngineKind kind, float dist, bool local = false, EngineDetail prev = EngineDetail.None)
        {
            return new EngineCandidate { Key = key, Kind = kind, Distance = dist, Hearing = VehicleEngineProfile.For(kind).Hearing, Local = local, Previous = prev };
        }

        [Test]
        public void Budget_NeverExceedsMaxLoops_AndNearestGetFullDetail()
        {
            var list = new List<EngineCandidate>();
            for (int i = 0; i < 40; i++) list.Add(Cand("j" + i, EngineKind.Jeep, 20f + i * 2f)); // 20–98 m, trong tầm 100 m
            VehicleEngineBudget.Plan(list);

            int loops = 0;
            int audible = 0;
            int full = 0;
            foreach (EngineCandidate c in list)
            {
                loops += c.Loops;
                if (c.Detail != EngineDetail.None) audible++;
                if (c.Detail == EngineDetail.Full) full++;
            }

            Assert.LessOrEqual(loops, VehicleEngineBudget.MaxLoops);
            Assert.AreEqual(VehicleEngineBudget.MaxLoops - full * 3, audible, "mỗi jeep Full (idle + mid + rev + lốp = 4 vòng, trong 30 m) tốn thêm 3 chỗ so với Basic");
            Assert.AreEqual(VehicleEngineBudget.MaxFull, full);
            Assert.AreEqual("j0", list[0].Key, "gần nhất xếp đầu");
            Assert.AreEqual(EngineDetail.Full, list[0].Detail);
            Assert.AreEqual(EngineDetail.None, list[list.Count - 1].Detail, "xa nhất hết chỗ thì im");
        }

        [Test]
        public void Budget_LocalAlwaysWins_BeyondHearingIsSilent_HysteresisHolds()
        {
            var list = new List<EngineCandidate>
            {
                Cand("far", EngineKind.Tank, 400f),
                Cand("keep", EngineKind.Tank, 55f, prev: EngineDetail.Full),
                Cand("new", EngineKind.Tank, 55f, prev: EngineDetail.Basic),
                Cand("mine", EngineKind.Tank, 0f, local: true),
            };
            for (int i = 0; i < 30; i++) list.Add(Cand("x" + i, EngineKind.Jeep, 60f));
            VehicleEngineBudget.Plan(list);

            EngineCandidate Find(string k) => list.Find(c => c.Key == k);
            Assert.AreEqual(0, list.IndexOf(Find("mine")), "xe của mình luôn đầu");
            Assert.AreEqual(EngineDetail.Full, Find("mine").Detail);
            Assert.AreEqual(5, Find("mine").Loops, "xe tăng của mình: idle + mid + rev + xích + xích rít");
            Assert.AreEqual(EngineDetail.None, Find("far").Detail, "ngoài tầm 160 m");
            Assert.AreEqual(EngineDetail.Full, Find("keep").Detail, "đã Full thì giữ tới 60 m");
            Assert.AreEqual(EngineDetail.Basic, Find("new").Detail, "chưa Full thì phải vào trong 45 m");
        }

        [Test]
        public void Budget_AirAndShip_SingleLoopAtLongRange()
        {
            var list = new List<EngineCandidate>
            {
                Cand("plane", EngineKind.Plane, 800f),
                Cand("ship", EngineKind.Ship, 380f),
                Cand("heli", EngineKind.Heli, 300f),
                Cand("heliNear", EngineKind.Heli, 30f),
            };
            VehicleEngineBudget.Plan(list);
            EngineCandidate Find(string k) => list.Find(c => c.Key == k);
            Assert.AreEqual(EngineDetail.Basic, Find("plane").Detail);
            Assert.AreEqual(EngineDetail.Basic, Find("ship").Detail);
            Assert.AreEqual(EngineDetail.Basic, Find("heli").Detail);
            Assert.AreEqual(EngineDetail.Full, Find("heliNear").Detail);
            Assert.AreEqual(2, Find("heliNear").Loops, "nhịp cánh + tua-bin");
        }
    }
}
