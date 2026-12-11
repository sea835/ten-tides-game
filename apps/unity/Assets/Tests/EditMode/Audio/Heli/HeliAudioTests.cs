using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using TenTides.Audio;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;
using Object = UnityEngine.Object;

namespace TenTides.Tests.EditMode.Audio.Heli
{
    /// <summary>
    /// AUD-HELI: tiếng trực thăng tổng hợp sau đại tu — phổ (thân 60–400 Hz, > 6 kHz thấp hơn bản wave L ≥ 12 dB), điều biến nhịp cánh
    /// theo RPM và ở xa, Doppler đúng dấu, lọc theo khoảng cách / buồng lái / che khuất, không vượt −1 dBFS, không cấp phát,
    /// vào / tắt không click, trần số trực thăng, bộ lọc Unity không để DC lọt ra.
    /// Số mốc "bản cũ" (wave L, cfe115c) đo bằng HeliAudioBench.Run: 30 m: > 6 kHz −50,9 dB, 60–400 Hz −8,5 dB, trọng tâm 76 Hz, điều biến 55 %.
    /// </summary>
    public sealed class HeliAudioTests
    {
        private const int Sr = 48000;
        private const string MixerPath = "Assets/Audio/TenTides.mixer";
        private const float Dt = 1f / 60f;

        private static float[] Render(float spin, float load, float distance, bool cockpit, float seconds = 6f, float doppler = 1f, float scale = 1f)
        {
            var s = new HeliRotorSynth(Sr, 0x1234567u);
            s.Set(spin, load, distance, cockpit, doppler, scale);
            s.Snap();
            var buf = new float[(int)(Sr * seconds)];
            s.Render(buf, 0, buf.Length);
            return buf;
        }

        private static HeliMetrics Measure(float[] x, double bladeHz = 18.4) => HeliAudioAnalysis.Analyze(x, Sr, bladeHz);

        private static double BandDb(float[] x, double lo, double hi = 1e9)
        {
            double bin;
            double[] p = HeliAudioAnalysis.Welch(x, Sr, 15, out bin);
            return HeliAudioAnalysis.BandDb(p, bin, lo, hi);
        }

        // ------------------------------------------------------------------ phổ

        [Test]
        public void Spectrum_Near30m_HighBandAtLeast12dBBelowWaveL()
        {
            HeliMetrics m = Measure(Render(1f, 0.5f, 30f, false));
            Assert.LessOrEqual(m.HighRatioDb, -50.9 - 12.0, "> 6 kHz phải thấp hơn bản wave L (−50,9 dB) ít nhất 12 dB");
            Assert.LessOrEqual(BandDb(Render(1f, 0.5f, 30f, false), 3000, 1e9), -25.0, "tua-bin mềm: > 3 kHz không nổi");
        }

        [Test]
        public void Spectrum_BodyEnergyIsInAudibleBand_NotSubBass()
        {
            HeliMetrics m = Measure(Render(1f, 0.5f, 30f, false));
            Assert.GreaterOrEqual(m.BodyRatioDb, -3.0, "≥ 50 % năng lượng ở 60–400 Hz (bản cũ −8,5 dB: 86 % dưới 60 Hz)");
            Assert.That(m.CentroidHz, Is.InRange(150.0, 700.0), "trọng tâm phổ (bản cũ 76 Hz)");
        }

        [Test]
        public void Modulation_NearAndFar_DeepAtBladePass()
        {
            HeliMetrics near = Measure(Render(1f, 0.5f, 30f, false));
            HeliMetrics far300 = Measure(Render(1f, 0.5f, 300f, false));
            HeliMetrics far800 = Measure(Render(1f, 0.5f, 800f, false));
            Assert.Greater(near.ModDepth, 0.60, "gần");
            Assert.Greater(far300.ModDepth, 0.60, "300 m");
            Assert.Greater(far800.ModDepth, 0.60, "800 m");
            Assert.AreEqual(HeliRotorSynth.BladeRate(1), far300.ModHz, 0.7);
            Assert.AreEqual(HeliRotorSynth.BladeRate(1), far800.ModHz, 0.7);
        }

        [Test]
        public void Modulation_TracksRotorRpm()
        {
            foreach (float spin in new[] { 1f, 0.85f, 0.6f })
            {
                double want = HeliRotorSynth.BladeRate(spin);
                HeliMetrics m = Measure(Render(spin, 0.5f, 100f, false), want);
                Assert.AreEqual(want, m.ModHz, 0.7, $"spin {spin}");
                Assert.Greater(m.ModDepth, 0.5, $"spin {spin}");
            }

            Assert.That(HeliRotorSynth.BladeRate(1), Is.InRange(15.0, 25.0));
        }

        // ------------------------------------------------------------------ Doppler

        [Test]
        public void Doppler_RaisesAndLowersBladeRate_AndSignMatchesGeometry()
        {
            double hi = Measure(Render(1f, 0.5f, 100f, false, 6f, 1.12f), 18.4 * 1.12).ModHz;
            double lo = Measure(Render(1f, 0.5f, 100f, false, 6f, 0.88f), 18.4 * 0.88).ModHz;
            Assert.AreEqual(HeliRotorSynth.BladeRate(1, 1.12), hi, 0.8);
            Assert.AreEqual(HeliRotorSynth.BladeRate(1, 0.88), lo, 0.8);
            Assert.Greater(hi, lo + 3.0);

            Vector3 v = new Vector3(60f, 0f, 0f);
            float approach = DopplerMath.Factor(new Vector3(-300f, 0f, 80f), v, Vector3.zero, Vector3.zero, VehicleEngineVoices.HeliDopplerAmount);
            float recede = DopplerMath.Factor(new Vector3(300f, 0f, 80f), v, Vector3.zero, Vector3.zero, VehicleEngineVoices.HeliDopplerAmount);
            Assert.Greater(approach, 1.05f, "lại gần: cao hơn");
            Assert.Less(recede, 0.95f, "rời xa: thấp hơn");
        }

        // ------------------------------------------------------------------ khoảng cách / buồng lái

        [Test]
        public void Distance_FarKeepsOnlyLowThump()
        {
            Assert.Greater(HeliRotorSynth.CutoffFor(10f, false), HeliRotorSynth.CutoffFor(300f, false) * 8);
            Assert.LessOrEqual(HeliRotorSynth.CutoffFor(300f, false), 700.0);
            Assert.AreEqual(260.0, HeliRotorSynth.CutoffFor(2000f, false), 1e-6, "sàn 260 Hz");
            double prev = double.MaxValue;
            for (float d = 0f; d <= 1200f; d += 50f)
            {
                double fc = HeliRotorSynth.CutoffFor(d, false);
                Assert.LessOrEqual(fc, prev, $"d={d}");
                prev = fc;
            }

            float[] near = Render(1f, 0.5f, 30f, false);
            float[] far = Render(1f, 0.5f, 300f, false);
            Assert.LessOrEqual(BandDb(far, 1000), -40.0, "300 m: > 1 kHz gần như hết");
            Assert.Less(Measure(far).CentroidHz, Measure(near).CentroidHz);
            Assert.GreaterOrEqual(Measure(far).BodyRatioDb, -2.0, "xa vẫn còn thân 60–400 Hz");
        }

        [Test]
        public void Cockpit_LowPassedToAbout700Hz_WithBodyRumble()
        {
            Assert.LessOrEqual(HeliRotorSynth.CutoffFor(0f, true), 700.0 + 1e-9);
            float[] outside = Render(1f, 0.5f, 0f, false);
            float[] cockpit = Render(1f, 0.5f, 0f, true);
            Assert.LessOrEqual(BandDb(cockpit, 1000), BandDb(outside, 1000) - 12.0);
            Assert.LessOrEqual(BandDb(cockpit, 1100, 1300), BandDb(outside, 1100, 1300) - 10.0, "dải tua-bin ngoài");
            Assert.LessOrEqual(BandDb(cockpit, 1400), -40.0, "trên 1,4 kHz gần như im");
            Assert.GreaterOrEqual(BandDb(cockpit, 40, 130), BandDb(outside, 40, 130) - 1.0, "rung thân vẫn còn ở dải trầm");
        }

        [Test]
        public void Occlusion_CutoffScaleDarkensSound()
        {
            var s = new HeliRotorSynth(Sr, 5u);
            s.Set(1f, 0.5f, 30f, false, 1f, 1f);
            s.Snap();
            s.Next();
            float open = s.CutoffNow;
            float[] free = Render(1f, 0.5f, 30f, false);
            float[] wall = Render(1f, 0.5f, 30f, false, 6f, 1f, 0.2f);
            Assert.Less(Measure(wall).CentroidHz, Measure(free).CentroidHz);
            var s2 = new HeliRotorSynth(Sr, 5u);
            s2.Set(1f, 0.5f, 30f, false, 1f, 0.2f);
            s2.Snap();
            s2.Next();
            Assert.AreEqual(open * 0.2f, s2.CutoffNow, open * 0.02f);
        }

        // ------------------------------------------------------------------ biên độ

        [Test]
        public void NoClip_PeakNeverAboveMinusOneDbfs_AndFinite()
        {
            double ceiling = Math.Pow(10, -1.0 / 20) + 1e-6;
            foreach (float spin in new[] { 1f, 0.7f })
            {
                foreach (float load in new[] { 0f, 1f })
                {
                    foreach (float dist in new[] { 0f, 5f, 30f, 300f })
                    {
                        foreach (bool cockpit in new[] { false, true })
                        {
                            float[] x = Render(spin, load, dist, cockpit, 3f, 1.3f);
                            double pk = 0;
                            for (int i = 0; i < x.Length; i++)
                            {
                                Assert.IsFalse(float.IsNaN(x[i]) || float.IsInfinity(x[i]));
                                pk = Math.Max(pk, Math.Abs(x[i]));
                            }

                            Assert.LessOrEqual(pk, ceiling, $"spin {spin} load {load} d {dist} cockpit {cockpit}");
                        }
                    }
                }
            }
        }

        [Test]
        public void SoftLimit_IsTransparentBelowKnee_AndBoundedAbove()
        {
            Assert.AreEqual(0.3, HeliRotorSynth.SoftLimit(0.3), 1e-12);
            Assert.AreEqual(-0.59, HeliRotorSynth.SoftLimit(-0.59), 1e-12);
            double prev = 0;
            for (double y = 0; y <= 100; y += 0.05)
            {
                double o = HeliRotorSynth.SoftLimit(y);
                Assert.GreaterOrEqual(o, prev - 1e-12, "đơn điệu");
                Assert.LessOrEqual(o, HeliRotorSynth.PeakCeiling + 1e-12);
                prev = o;
            }

            Assert.AreEqual(-HeliRotorSynth.SoftLimit(2.0), HeliRotorSynth.SoftLimit(-2.0), 1e-12, "đối xứng (không hài bậc chẵn)");
        }

        // ------------------------------------------------------------------ cấp phát

        [Test]
        public void Synth_RenderAndSet_AllocateNothing()
        {
            var s = new HeliRotorSynth(Sr, 3u);
            s.Set(1f, 0.5f, 30f, false, 1f);
            s.Snap();
            var buf = new float[Sr];
            s.Render(buf, 0, buf.Length); // khởi động JIT
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int f = 0; f < 60; f++)
            {
                s.Set(1f, 0.5f, 30f + f, f % 2 == 0, 1f + f * 0.001f, 0.9f);
                s.Render(buf, 0, 800);
            }

            s.Render(buf, 0, buf.Length);
            Assert.AreEqual(0L, GC.GetAllocatedBytesForCurrentThread() - before, "0 byte cấp phát khi render / Set");
        }

        [Test]
        public void Synth_RealtimeCost_FarBelowOneBlockBudget()
        {
            var s = new HeliRotorSynth(Sr, 3u);
            s.Set(1f, 0.5f, 30f, false, 1f);
            s.Snap();
            var buf = new float[Sr * 2];
            s.Render(buf, 0, buf.Length);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            s.Render(buf, 0, buf.Length);
            sw.Stop();
            Assert.Less(sw.Elapsed.TotalMilliseconds, 2000.0 * 0.10, "2 s âm thanh phải render dưới 10 % thời gian thật (Mono Editor)");
        }

        // ------------------------------------------------------------------ vào / tắt không click

        [Test]
        public void StartUp_FadesInFromSilence_NoClick()
        {
            var s = new HeliRotorSynth(Sr, 11u);
            s.Set(1f, 0.5f, 30f, false, 1f);
            s.Snap();
            var x = new float[Sr];
            s.Render(x, 0, x.Length);
            Assert.AreEqual(0f, x[0], 1e-4f, "mẫu đầu tiên ≈ 0");
            double steady = HeliAudioAnalysis.MaxStep(x, Sr / 2, Sr);
            double first = HeliAudioAnalysis.MaxStep(x, 0, Sr / 10);
            Assert.LessOrEqual(first, steady * 1.5, "100 ms đầu không có bước nhảy lớn hơn trạng thái đều (click thật ≥ vài lần)");
            double rmsStart = 0;
            for (int i = 0; i < Sr / 100; i++) rmsStart += x[i] * x[i];
            double rmsLater = 0;
            for (int i = Sr / 2; i < Sr / 2 + Sr / 100; i++) rmsLater += x[i] * x[i];
            Assert.Less(rmsStart, rmsLater * 0.25, "10 ms đầu nhỏ hơn hẳn lúc đã chạy");
        }

        [Test]
        public void Stop_FadesOutWithin100ms_NoClick()
        {
            var s = new HeliRotorSynth(Sr, 12u);
            s.Set(1f, 0.5f, 30f, false, 1f);
            s.Snap();
            var warm = new float[Sr];
            s.Render(warm, 0, warm.Length);
            double steady = HeliAudioAnalysis.MaxStep(warm, Sr / 2, Sr);
            s.Stop();
            var x = new float[Sr / 2];
            s.Render(x, 0, x.Length);
            Assert.LessOrEqual(HeliAudioAnalysis.MaxStep(x, 0, x.Length), steady * 1.05, "tắt không có bước nhảy lớn hơn trạng thái đều");
            Assert.IsTrue(s.Silent);
            for (int i = Sr / 10; i < x.Length; i++) Assert.AreEqual(0f, x[i], 1e-3f, $"mẫu {i} sau 100 ms phải im");
            // Bật lại.
            s.Set(1f, 0.5f, 30f, false, 1f);
            s.Snap();
            var again = new float[Sr / 10];
            s.Render(again, 0, again.Length);
            Assert.AreEqual(0f, again[0], 1e-4f);
            Assert.IsFalse(s.Silent);
        }

        [Test]
        public void SpinDown_ToZero_IsSmoothAndEndsSilent()
        {
            var s = new HeliRotorSynth(Sr, 13u);
            s.Set(1f, 0.5f, 30f, false, 1f);
            s.Snap();
            var warm = new float[Sr];
            s.Render(warm, 0, warm.Length);
            double steady = HeliAudioAnalysis.MaxStep(warm, Sr / 2, Sr);
            s.Set(0f, 0.5f, 30f, false, 1f);
            var x = new float[Sr * 2];
            s.Render(x, 0, x.Length);
            Assert.LessOrEqual(HeliAudioAnalysis.MaxStep(x, 0, x.Length), steady * 1.05);
            Assert.AreEqual(0f, x[x.Length - 1], 1e-4f);
        }

        // ------------------------------------------------------------------ Fx và voice

        [Test]
        public void Fx_FilterRead_MultipliesCarrier_AndNeverPassesDc()
        {
            var go = new GameObject("HeliFxTest");
            try
            {
                var fx = go.AddComponent<HeliRotorFx>();
                MethodInfo read = typeof(HeliRotorFx).GetMethod("OnAudioFilterRead", BindingFlags.NonPublic | BindingFlags.Instance);
                Assert.IsNotNull(read);

                // Chưa gắn: phải ra 0, không được để DC 1,0 lọt qua.
                var dc = new float[512];
                for (int i = 0; i < dc.Length; i++) dc[i] = 1f;
                read.Invoke(fx, new object[] { dc, 2 });
                for (int i = 0; i < dc.Length; i++) Assert.AreEqual(0f, dc[i]);

                fx.Attach(Sr);
                fx.Set(1f, 0.5f, 30f, false, 1f, true);
                var data = new float[2048];
                for (int i = 0; i < data.Length; i++) data[i] = 1f;
                read.Invoke(fx, new object[] { data, 2 });
                var reference = new HeliRotorSynth(Sr);
                reference.Set(1f, 0.5f, 30f, false, 1f);
                reference.Snap();
                for (int f = 0; f < 1024; f++)
                {
                    float want = reference.Next();
                    Assert.AreEqual(want, data[2 * f], 1e-6f, $"khung {f} kênh trái");
                    Assert.AreEqual(want, data[2 * f + 1], 1e-6f, $"khung {f} kênh phải");
                }

                Assert.AreEqual(1, fx.Blocks);
                Assert.Greater(fx.PeakOut, 0f);
                Assert.LessOrEqual(fx.PeakOut, (float)HeliRotorSynth.PeakCeiling);

                // Mức sau nhân với âm lượng nguồn 0,5: đúng một nửa (phép nhân tuyến tính, không méo thêm).
                var half = new float[2048];
                for (int i = 0; i < half.Length; i++) half[i] = 0.5f;
                fx.Set(1f, 0.5f, 30f, false, 1f, true);
                read.Invoke(fx, new object[] { half, 2 });
                // Fx giữ trạng thái từ lần gọi trước, nên chỉ kiểm tỷ lệ: |half| ≤ 0,5 × đỉnh tối đa.
                float pk = 0f;
                for (int i = 0; i < half.Length; i++) pk = Mathf.Max(pk, Mathf.Abs(half[i]));
                Assert.LessOrEqual(pk, 0.5f * (float)HeliRotorSynth.PeakCeiling + 1e-6f);

                fx.Detach();
                var after = new float[512];
                for (int i = 0; i < after.Length; i++) after[i] = 1f;
                read.Invoke(fx, new object[] { after, 2 });
                for (int i = 0; i < after.Length; i++) Assert.AreEqual(0f, after[i], "đã gỡ: không để DC lọt ra");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void Budget_AtMostFourHelis_NearestFirst_LocalAlwaysIn()
        {
            VehicleEngineProfile p = VehicleEngineProfile.For(EngineKind.Heli);
            EngineCandidate C(string k, float d, bool local = false) => new EngineCandidate { Key = k, Kind = EngineKind.Heli, Distance = d, Hearing = p.Hearing, Local = local };
            var list = new List<EngineCandidate>();
            for (int i = 0; i < 7; i++) list.Add(C("h" + i, 100f + 90f * i));
            VehicleEngineBudget.Plan(list);
            int sounding = 0;
            foreach (EngineCandidate c in list) if (c.Detail != EngineDetail.None) sounding++;
            Assert.AreEqual(VehicleEngineBudget.MaxHeli, sounding);
            Assert.AreEqual(4, VehicleEngineBudget.MaxHeli);
            Assert.AreNotEqual(EngineDetail.None, list.Find(c => c.Key == "h0").Detail);
            Assert.AreNotEqual(EngineDetail.None, list.Find(c => c.Key == "h3").Detail);
            Assert.AreEqual(EngineDetail.None, list.Find(c => c.Key == "h4").Detail);

            var withLocal = new List<EngineCandidate> { C("mine", 0f, true) };
            for (int i = 0; i < 6; i++) withLocal.Add(C("r" + i, 50f + 40f * i));
            VehicleEngineBudget.Plan(withLocal);
            Assert.AreNotEqual(EngineDetail.None, withLocal.Find(c => c.Key == "mine").Detail);
            sounding = 0;
            foreach (EngineCandidate c in withLocal) if (c.Detail != EngineDetail.None) sounding++;
            Assert.AreEqual(VehicleEngineBudget.MaxHeli, sounding, "tính cả xe của mình");
        }

        [Test]
        public void Voices_SixHelis_AtMostFourSynthLoops_LowPassRestoredOnRelease()
        {
            SampleLibrary library = Resources.Load<SampleLibrary>(AudioDefaults.SampleLibraryResourcePath);
            AudioMixer mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerPath);
            var go = new GameObject("HeliVoicesTest");
            try
            {
                var engine = go.AddComponent<AudioEngine>();
                double now = 100.0;
                engine.Clock = () => now;
                engine.InitializeForTesting(library, mixer, new System.Random(33));
                engine.SetWorldProbe(null);
                engine.SetListener(Vector3.zero, Vector3.forward, Vector3.right, Vector3.up);
                var voices = new VehicleEngineVoices(engine);
                for (int i = 0; i < 30; i++)
                {
                    for (int h = 0; h < 6; h++)
                    {
                        var f = new EngineFrame { Speed = 5f, Load = 0.4f, Spin = 1f };
                        voices.Submit("h" + h, EngineKind.Heli, new Vector3(80f + 60f * h, 20f, 0f), in f);
                    }

                    voices.EndFrame(Dt);
                    now += Dt;
                    engine.Tick(now, Dt);
                }

                int fxCount = 0;
                for (int h = 0; h < 6; h++) if (voices.HeliFxOf("h" + h) != null) fxCount++;
                Assert.AreEqual(4, fxCount, "tối đa 4 trực thăng có vòng tổng hợp");
                Assert.IsNotNull(voices.HeliFxOf("h0"));
                Assert.IsNull(voices.HeliFxOf("h5"));

                var loops = new List<SampleLoop>();
                voices.CopyLoops("h0", loops);
                Assert.AreEqual(1, loops.Count);
                AudioLowPassFilter lp = loops[0].LowPass;
                Assert.IsFalse(lp.enabled, "DC không cần lọc thấp của vòng");
                Assert.IsTrue(voices.HeliFxOf("h0").Active);

                voices.StopAll();
                for (int i = 0; i < 60; i++)
                {
                    now += Dt;
                    engine.Tick(now, Dt);
                }

                Assert.IsTrue(lp.enabled, "trả lại bộ lọc cho kho vòng khi vòng trực thăng kết thúc");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void Diagnostics_RpmPeakMaxAndCutoff_ReportSensibleValues()
        {
            var s = new HeliRotorSynth(Sr, 21u);
            s.Set(1f, 0.5f, 300f, false, 1.1f);
            s.Snap();
            var buf = new float[Sr];
            s.Render(buf, 0, buf.Length);
            Assert.AreEqual(276f, s.RpmNow, 1f, "4,6 Hz × 60");
            Assert.AreEqual(1f, s.SpinNow, 1e-3f);
            Assert.AreEqual(1.1f, s.DopplerNow, 1e-3f);
            Assert.AreEqual((float)HeliRotorSynth.CutoffFor(300f, false), s.CutoffNow, 2f);
            Assert.Greater(s.PeakMax, 0.01f);
            Assert.LessOrEqual(s.PeakMax, (float)HeliRotorSynth.PeakCeiling);
            s.ResetPeakMax();
            Assert.AreEqual(0f, s.PeakMax);
        }

        [Test]
        public void Synth_DeterministicForSameSeed_AndSeedsDiffer()
        {
            float[] a = Render(1f, 0.5f, 30f, false, 1f);
            float[] b = Render(1f, 0.5f, 30f, false, 1f);
            for (int i = 0; i < a.Length; i++) Assert.AreEqual(a[i], b[i]);
            var s = new HeliRotorSynth(Sr, 99u);
            s.Set(1f, 0.5f, 30f, false, 1f);
            s.Snap();
            var c = new float[a.Length];
            s.Render(c, 0, c.Length);
            int diff = 0;
            for (int i = 0; i < a.Length; i++) if (a[i] != c[i]) diff++;
            Assert.Greater(diff, a.Length / 2);
        }
    }
}
