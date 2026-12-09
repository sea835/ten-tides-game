using System;
using System.Diagnostics;
using NUnit.Framework;
using TenTides.Audio.Mix;

namespace TenTides.Tests.EditMode.AudioMix
{
    /// <summary>AUD-MIX: limiter cuối (−1 dBFS), lọc bộ đàm 300–3400 Hz, tiếng bộ đàm tổng hợp.</summary>
    public class MixDspTests
    {
        private const int Sr = 48000;

        private static float[] Sine(float freq, float amp, int frames, int channels = 2)
        {
            var d = new float[frames * channels];
            for (int i = 0; i < frames; i++)
            {
                float v = amp * (float)Math.Sin(2 * Math.PI * freq * i / Sr);
                for (int c = 0; c < channels; c++) d[i * channels + c] = v;
            }
            return d;
        }

        private static float Peak(float[] d, int from = 0)
        {
            float p = 0f;
            for (int i = from; i < d.Length; i++) p = Math.Max(p, Math.Abs(d[i]));
            return p;
        }

        [Test]
        public void PeakLimiter_HoldsCeiling_OnHotSignal_WithoutHardClipping()
        {
            var lim = new PeakLimiter(Sr, 2);
            Assert.AreEqual(Math.Pow(10, -1 / 20.0), lim.Ceiling, 1e-5);
            // +6 dBFS (đỉnh 2,0) xử lý theo từng bộ đệm 1024 khung như luồng audio.
            for (int b = 0; b < 20; b++)
            {
                float[] buf = new float[2048];
                for (int i = 0; i < 1024; i++)
                {
                    float v = 2f * (float)Math.Sin(2 * Math.PI * 220 * (b * 1024 + i) / Sr);
                    buf[2 * i] = v;
                    buf[2 * i + 1] = -v;
                }
                lim.Process(buf, 2);
                Assert.LessOrEqual(Peak(buf), lim.Ceiling + 1e-6f);
            }
            Assert.Greater(lim.OverInput, 0);
            Assert.AreEqual(0, lim.HardClipped, "nhìn trước phải đủ để không phải kẹp cứng với sin 220 Hz");
            Assert.Less(lim.MinGain, 0.5f);
        }

        [Test]
        public void PeakLimiter_IsTransparent_BelowCeiling_AndDelaysByLookahead()
        {
            var lim = new PeakLimiter(Sr, 1);
            int la = lim.LookaheadFrames;
            Assert.AreEqual(72, la, "1,5 ms ở 48 kHz");
            float[] d = Sine(1000, 0.5f, 4096, 1);
            float[] orig = (float[])d.Clone();
            lim.Process(d, 1);
            for (int i = la; i < d.Length; i++) Assert.AreEqual(orig[i - la], d[i], 1e-6f);
            Assert.AreEqual(1f, lim.MinGain, 1e-6f);
        }

        [Test]
        public void PeakLimiter_Transient_IsCaught_AndReleases()
        {
            var lim = new PeakLimiter(Sr, 1);
            var d = new float[48000];
            for (int i = 0; i < d.Length; i++) d[i] = 0.3f;
            d[10000] = 4f; // xung +12 dBFS
            lim.Process(d, 1);
            Assert.LessOrEqual(Peak(d), lim.Ceiling + 1e-6f);
            Assert.AreEqual(0, lim.HardClipped);
            // 300 ms sau xung: đã hồi gần hết (nhả 80 ms).
            Assert.AreEqual(0.3f, d[10000 + lim.LookaheadFrames + 14400], 0.01f);
        }

        [Test]
        public void PeakLimiter_Cost_FitsAudioThreadBudget()
        {
            var lim = new PeakLimiter(Sr, 2);
            float[] buf = Sine(440, 1.5f, 1024);
            for (int w = 0; w < 50; w++) lim.Process(buf, 2);
            var sw = Stopwatch.StartNew();
            const int n = 500;
            for (int i = 0; i < n; i++) lim.Process(buf, 2);
            sw.Stop();
            double perBuffer = sw.Elapsed.TotalMilliseconds / n;
            double load = perBuffer / (1024.0 / Sr * 1000.0) * 100.0;
            UnityEngine.Debug.Log($"[AUD-MIX perf] PeakLimiter {perBuffer * 1000:F1} µs / 1024 khung stereo = {load:F2}% luồng audio");
            Assert.Less(perBuffer, 0.5, "≤ 0,5 ms cho 21 ms âm thanh");
        }

        [Test]
        public void RadioDsp_BandLimits_300_3400()
        {
            float mid = RadioDsp.MeasureGain(Sr, 1000f);
            float low = RadioDsp.MeasureGain(Sr, 80f);
            float high = RadioDsp.MeasureGain(Sr, 9000f);
            float edgeLow = RadioDsp.MeasureGain(Sr, RadioDsp.LowCutHz);
            float edgeHigh = RadioDsp.MeasureGain(Sr, RadioDsp.HighCutHz);
            Assert.AreEqual(1f, mid, 0.08f);
            Assert.Less(low, 0.08f, "80 Hz bị cắt");
            Assert.Less(high, 0.12f, "9 kHz bị cắt");
            // Ở tần số cắt: hai tầng Butterworth → −6 dB.
            Assert.AreEqual(0.5f, edgeLow, 0.08f);
            Assert.AreEqual(0.5f, edgeHigh, 0.08f);
        }

        [Test]
        public void RadioDsp_SoftClips_And_AddsHiss_MonoToAllChannels()
        {
            var dsp = new RadioDsp(Sr) { Drive = 2.2f };
            float[] loud = Sine(1000, 1.5f, 8192);
            dsp.Process(loud, 2);
            float makeup = 1f + 0.35f * (2.2f - 1f);
            Assert.LessOrEqual(Peak(loud, 4096), makeup / 2.2f + 1e-3f, "bão hoà ở 1/drive × bù");
            for (int i = 0; i < loud.Length; i += 2) Assert.AreEqual(loud[i], loud[i + 1]);

            var quiet = new RadioDsp(Sr) { HissTarget = 0.1f };
            var silence = new float[Sr * 2];
            quiet.Process(silence, 2);
            Assert.Greater(Peak(silence, Sr), 0.005f, "có xè khi bấm nút");
            var off = new RadioDsp(Sr);
            var silence2 = new float[Sr];
            off.Process(silence2, 2);
            Assert.AreEqual(0f, Peak(silence2), 1e-7f);
        }

        [Test]
        public void RadioSynth_PingsAndSquelch_AreAudible_AndDistinct()
        {
            float[] spot = RadioSynth.Ping("spot");
            float[] enemy = RadioSynth.Ping("enemy");
            float[] danger = RadioSynth.Ping("danger");
            float[] order = RadioSynth.Ping("order");
            foreach (float[] p in new[] { spot, enemy, danger, order })
            {
                Assert.Greater(Peak(p), 0.1f);
                Assert.Less(Peak(p), 1.2f);
            }
            Assert.AreNotEqual(spot[2000], enemy[2000]);
            Assert.Greater(Peak(RadioSynth.SquelchOpen()), 0.05f);
            Assert.Greater(Peak(RadioSynth.SquelchClose()), 0.05f);
            Assert.Greater(Peak(RadioSynth.RogerBeep()), 0.05f);
            // Đường bao Web Audio: đỉnh ở cuối attack, ~0 sau attack + decay.
            Assert.AreEqual(0.5f, RadioSynth.Envelope(0.005f, 0.005f, 0.5f, 0.1f), 1e-3f);
            Assert.AreEqual(0f, RadioSynth.Envelope(0.2f, 0.005f, 0.5f, 0.1f));
            Assert.Less(RadioSynth.Envelope(0.0f, 0.005f, 0.5f, 0.1f), 0.001f);
        }
    }
}
