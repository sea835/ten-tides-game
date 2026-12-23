using System.Collections.Generic;
using NUnit.Framework;
using TenTides.Audio;
using UnityEngine;

namespace TenTides.Tests.EditMode.AudioVehicles
{
    /// <summary>W23 vaudio: ba lớp idle/mid/rev, cao độ theo tần số nổ ảo, tải, nhả ga, xích rít, rung sàn, lọc theo khoảng cách / buồng lái.</summary>
    public class VehicleEngineW23Tests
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
        public void CrossFade3_IsEqualPower_Continuous_AndNeverDipsBelowUnitAmplitude()
        {
            float prevI = 1f, prevM = 0f, prevR = 0f;
            for (int k = 0; k <= 200; k++)
            {
                float t = k / 200f;
                VehicleEngineModel.CrossFade3(t, out float i, out float m, out float r);
                Assert.AreEqual(1f, i * i + m * m + r * r, 1e-5f, "tổng công suất không thủng ở t=" + t);
                Assert.GreaterOrEqual(i + m + r, 1f - 1e-5f, "tổng biên độ không tụt dưới 1 (không có hố âm lượng)");
                Assert.LessOrEqual(Mathf.Abs(i - prevI) + Mathf.Abs(m - prevM) + Mathf.Abs(r - prevR), 0.05f, "không nhảy bậc");
                prevI = i; prevM = m; prevR = r;
            }

            VehicleEngineModel.CrossFade3(0.5f, out float i5, out float m5, out float r5);
            Assert.AreEqual(1f, m5, 1e-5f, "giữa dải: chỉ lớp giữa");
            Assert.AreEqual(0f, i5 + r5, 1e-5f);
        }

        [Test]
        public void LayerRates_FollowOneVirtualFiringFrequency_SoCrossoversStayInTune()
        {
            foreach (EngineKind kind in new[] { EngineKind.Tank, EngineKind.Jeep, EngineKind.Boat, EngineKind.Rhib })
            {
                VehicleEngineProfile p = VehicleEngineProfile.For(kind);
                var m = new VehicleEngineModel(p);
                for (float sp = 0f; sp <= p.TopSpeed; sp += p.TopSpeed / 10f)
                {
                    EngineMix mix = Run(m, 4f, new EngineFrame { Speed = sp });
                    float fv = VehicleEngineModel.FireHz(p, mix.Rpm) * p.PitchScale;
                    CheckLayer(kind, "idle", mix.IdleLevel, mix.Master, mix.IdleRate, p.IdleHz, fv, 0.7f, 1.9f);
                    CheckLayer(kind, "mid", mix.MidLevel, mix.Master, mix.MidRate, p.MidHz, fv, 0.65f, 1.6f);
                    CheckLayer(kind, "rev", mix.RevLevel, mix.Master, mix.RevRate, p.RevHz, fv, 0.6f, 1.25f);
                }
            }
        }

        private static void CheckLayer(EngineKind kind, string name, float level, float master, float rate, float hz, float fv, float lo, float hi)
        {
            if (level < 0.4f * master) return; // lớp đang nhỏ: lệch tông ít nghe
            bool clamped = rate <= lo + 1e-4f || rate >= hi - 1e-4f;
            if (clamped) return;
            Assert.AreEqual(fv, rate * hz, fv * 0.02f, kind + "/" + name + ": tần số nổ của lớp phải bằng tần số nổ ảo");
        }

        [Test]
        public void MidLayerWeightPeaksInTheMiddleOfTheRange_AndIdleRevDoNotOverlap()
        {
            var m = new VehicleEngineModel(VehicleEngineProfile.For(EngineKind.Tank));
            EngineMix idle = Run(m, 4f, new EngineFrame { Speed = 0f });
            Assert.Greater(idle.IdleLevel, idle.MidLevel * 3f);
            var m2 = new VehicleEngineModel(VehicleEngineProfile.For(EngineKind.Tank));
            EngineMix mid = Run(m2, 12f, new EngineFrame { Speed = 4.2f });
            Assert.Greater(mid.MidLevel, mid.IdleLevel);
            Assert.Greater(mid.MidLevel, mid.RevLevel);
            Assert.AreEqual(0f, Mathf.Min(mid.IdleLevel, mid.RevLevel), 1e-5f, "idle và rev không bao giờ cùng nghe: chỉ có hai lớp kề nhau");
        }

        [Test]
        public void Load_MakesEngineLouderAndRougher()
        {
            var a = new VehicleEngineModel(VehicleEngineProfile.For(EngineKind.Jeep));
            var b = new VehicleEngineModel(VehicleEngineProfile.For(EngineKind.Jeep));
            EngineMix calm = Run(a, 3f, new EngineFrame { Speed = 8f, Load = 0f });
            EngineMix hard = Run(b, 3f, new EngineFrame { Speed = 8f, Load = 1f });
            Assert.Greater(hard.Master, calm.Master * 1.15f, "ăn ga: to hơn");
            Assert.Greater(hard.Blend, calm.Blend, "ăn ga: trượt về lớp thô (rev) sớm hơn");
        }

        [Test]
        public void Jeep_DownshiftHasHysteresis_AndBlipsRpm()
        {
            var m = new VehicleEngineModel(VehicleEngineProfile.For(EngineKind.Jeep));
            EngineMix top = Run(m, 3f, new EngineFrame { Speed = 21f });
            Assert.AreEqual(3, m.Gear);
            EngineMix near = m.Step(Dt, new EngineFrame { Speed = 15.5f }); // k·4 = 2,95: trong dải trễ 0,06
            Assert.AreEqual(3, near.Gear, "chưa tụt số khi mới lọt qua ranh giới");
            float before = near.Rpm;
            EngineMix down = m.Step(Dt, new EngineFrame { Speed = 15f }); // 2,857: tụt số
            Assert.AreEqual(2, down.Gear);
            Assert.Greater(down.Rpm, before + 0.05f, "tụt số: máy rồ bù ga");
            Assert.IsFalse(down.Shifted, "Shifted chỉ báo sang số lên");
            Assert.Greater(top.Rpm, 0f);
        }

        [Test]
        public void ThrottleLift_FiresOnePopWithCooldown_NotAtSteadyState()
        {
            var m = new VehicleEngineModel(VehicleEngineProfile.For(EngineKind.Tank));
            int steady = 0;
            for (int i = 0; i < 60 * 4; i++) if (m.Step(Dt, new EngineFrame { Speed = 8f, Load = 1f }).Pop > 0f) steady++;
            Assert.AreEqual(0, steady, "đang ăn ga: không ục");
            int pops = 0;
            float intensity = 0f;
            for (int i = 0; i < 60 * 3; i++)
            {
                EngineMix mix = m.Step(Dt, new EngineFrame { Speed = 8f, Load = 0f });
                if (mix.Pop > 0f) { pops++; intensity = mix.Pop; }
            }

            Assert.AreEqual(1, pops, "nhả ga một lần → một tiếng ục");
            Assert.Greater(intensity, 0.5f, "vòng tua còn cao: ục rõ");
            int idlePops = 0;
            var calm = new VehicleEngineModel(VehicleEngineProfile.For(EngineKind.Jeep));
            for (int i = 0; i < 60 * 5; i++) if (calm.Step(Dt, new EngineFrame { Speed = 0f, Load = 0f }).Pop > 0f) idlePops++;
            Assert.AreEqual(0, idlePops);
        }

        [Test]
        public void Tank_TurningInPlace_KeepsTracksMoving_SqueaksAndStrainsTheEngine()
        {
            var still = new VehicleEngineModel(VehicleEngineProfile.For(EngineKind.Tank));
            var spin = new VehicleEngineModel(VehicleEngineProfile.For(EngineKind.Tank));
            EngineMix a = Run(still, 3f, new EngineFrame { Speed = 0f });
            EngineMix b = Run(spin, 3f, new EngineFrame { Speed = 0f, Turn = 1f });
            Assert.AreEqual(0f, a.TrackLevel, 1e-3f);
            Assert.AreEqual(0f, a.AuxLevel, 1e-4f);
            Assert.Greater(b.TrackLevel, 0.15f, "quay tại chỗ: xích vẫn lách cạch");
            Assert.Greater(b.AuxLevel, 0.2f, "xích rít kim loại");
            Assert.Greater(b.Rpm, a.Rpm + 0.1f, "máy gồng khi quay");
        }

        [Test]
        public void JeepAndBoat_AuxLayerScalesWithSpeed()
        {
            foreach (EngineKind kind in new[] { EngineKind.Jeep, EngineKind.Boat })
            {
                VehicleEngineProfile p = VehicleEngineProfile.For(kind);
                float slow = Run(new VehicleEngineModel(p), 3f, new EngineFrame { Speed = 0.1f * p.TopSpeed }).AuxLevel;
                float fast = Run(new VehicleEngineModel(p), 3f, new EngineFrame { Speed = p.TopSpeed }).AuxLevel;
                Assert.Less(slow, fast * 0.4f, kind.ToString());
                Assert.Greater(fast, 0.4f, kind.ToString());
            }
        }

        [Test]
        public void IdleWobble_IsSmall_Irregular_AndFadesWithRpm()
        {
            var m = new VehicleEngineModel(VehicleEngineProfile.For(EngineKind.Tank));
            float lo = 9f, hi = 0f;
            for (int i = 0; i < 60 * 8; i++)
            {
                float w = m.Step(Dt, new EngineFrame { Speed = 0f }).Wobble;
                lo = Mathf.Min(lo, w);
                hi = Mathf.Max(hi, w);
            }

            Assert.Greater(hi - lo, 0.02f, "không đều như đồng hồ");
            Assert.Less(hi - lo, 0.07f, "vẫn là rung nhẹ, không lạc tông");
            Assert.AreEqual(1f, Mathf.Lerp(lo, hi, 0.5f), 0.02f);
            Assert.AreEqual(1f, new VehicleEngineModel(VehicleEngineProfile.For(EngineKind.Heli)).Step(Dt, new EngineFrame { Spin = 1f }).Wobble, "heli/tàu/máy bay không rung");
        }

        [Test]
        public void PassByBass_RisesWhenCloseAndFast_FadesWithDistance()
        {
            float near = VehicleAudioMath.PassByBass(6f, 8f, 8f);
            float mid = VehicleAudioMath.PassByBass(20f, 8f, 8f);
            float far = VehicleAudioMath.PassByBass(60f, 8f, 8f);
            Assert.AreEqual(VehicleAudioMath.PassByMax, near, 1e-4f);
            Assert.Greater(near, mid);
            Assert.Greater(mid, far);
            Assert.AreEqual(0f, far, 1e-5f);
            Assert.Less(VehicleAudioMath.PassByBass(6f, 0f, 8f), near * 0.5f, "đứng yên: ít rung hơn");
            Assert.Less(VehicleAudioMath.PassByBass(6f, 8f, 8f, 0.65f), near, "xe nhẹ rung ít hơn xe tăng");
        }

        [Test]
        public void GradeLoad_OnlyWhenClimbingAndMoving()
        {
            Assert.AreEqual(0f, VehicleAudioMath.GradeLoad(0f, 10f));
            Assert.AreEqual(0f, VehicleAudioMath.GradeLoad(-0.3f, 10f), "xuống dốc: không tải");
            Assert.AreEqual(0f, VehicleAudioMath.GradeLoad(0.4f, 0.1f), "đứng yên: không tải");
            Assert.Greater(VehicleAudioMath.GradeLoad(0.2f, 10f), 0.5f);
            Assert.AreEqual(1f, VehicleAudioMath.GradeLoad(0.5f, 10f), 1e-5f);
        }

        [Test]
        public void Budget_TankBasicKeepsTrackWithinRange_AuxOnlyWhenNearOrLocal()
        {
            var near = new EngineCandidate { Key = "n", Kind = EngineKind.Tank, Distance = 50f, Hearing = 160f, Previous = EngineDetail.Basic };
            var far = new EngineCandidate { Key = "f", Kind = EngineKind.Tank, Distance = 100f, Hearing = 160f };
            // Hai xe Full cạn chỗ để cả hai về Basic.
            var list = new List<EngineCandidate> { near, far };
            VehicleEngineBudget.Plan(list, VehicleEngineBudget.MaxLoops, 0);
            Assert.AreEqual(2, near.Loops, "trong 70 m: vòng ghi âm + xích");
            Assert.AreEqual(1, far.Loops, "ngoài 70 m: chỉ vòng ghi âm");

            VehicleEngineProfile p = VehicleEngineProfile.For(EngineKind.Tank);
            Assert.IsTrue(VehicleEngineBudget.WantsAux(p, new EngineCandidate { Distance = 25f }));
            Assert.IsFalse(VehicleEngineBudget.WantsAux(p, new EngineCandidate { Distance = 40f }));
            Assert.IsTrue(VehicleEngineBudget.WantsAux(p, new EngineCandidate { Distance = 400f, Local = true }));
            Assert.IsFalse(VehicleEngineBudget.WantsAux(VehicleEngineProfile.For(EngineKind.Heli), new EngineCandidate { Distance = 5f }));
        }

        [Test]
        public void Distance_LowPassGetsDarkerWithRange_AndCabinOpensWithRpm()
        {
            float prev = 99999f;
            foreach (float d in new[] { 0f, 20f, 50f, 100f, 160f, 300f })
            {
                float c = AudioMath.LowpassCutoff(d);
                Assert.LessOrEqual(c, prev, "xa hơn thì tối hơn");
                Assert.GreaterOrEqual(c, AudioMath.MinLowpassCutoffHz);
                prev = c;
            }

            Assert.Less(AudioMath.LowpassCutoff(160f), 1500f, "xe tăng ở rìa tầm nghe: chỉ còn trầm");

            VehicleEngineProfile p = VehicleEngineProfile.For(EngineKind.Tank);
            Assert.Less(VehicleEngineVoices.CabinCutoffFor(p, 0f), VehicleEngineVoices.CabinCutoffFor(p, 1f));
            Assert.AreEqual(p.CabinCutoff * 0.75f, VehicleEngineVoices.CabinCutoffFor(p, 0f), 1e-3f);
            Assert.AreEqual(p.CabinCutoff * 1.25f, VehicleEngineVoices.CabinCutoffFor(p, 1f), 1e-3f);
        }
    }
}
