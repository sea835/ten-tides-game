using System;
using System.Collections.Generic;
using NUnit.Framework;
using TenTides.Voice;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TenTides.Tests.EditMode.Voice
{
    /// <summary>Cài đặt (lưu/đọc, mặc định như web), phím, cấu hình ICE, bộ lọc bộ đàm, tiếng "tách", biểu tượng.</summary>
    public sealed class VoiceSettingsDspTests
    {
        // ------------------------------------------------------------------------------------------ cài đặt

        [Test]
        public void Defaults_MatchWeb()
        {
            var s = VoiceSettings.CreateDefault();
            Assert.IsTrue(s.enabled);
            Assert.IsFalse(s.openMic);
            Assert.AreEqual("KeyL", s.pttKey);
            Assert.AreEqual("KeyU", s.radioKey);
            Assert.AreEqual(1f, s.volume);
            Assert.IsEmpty(s.muted);
        }

        [Test]
        public void Store_SavesAndReloadsEverything()
        {
            var storage = new MemoryVoiceStorage();
            var store = new VoiceSettingsStore(storage);
            int changes = 0;
            store.Changed += () => changes++;
            store.Update(s =>
            {
                s.openMic = true;
                s.pttKey = "Backquote";
                s.radioKey = "KeyB";
                s.volume = 0.75f;
                s.micDevice = "Mic X";
            });
            store.ToggleMuted("p1");
            store.SetPeerVolume("p2", 0.4f);
            Assert.AreEqual(3, changes);
            Assert.AreEqual(3, storage.Saves);

            var again = new VoiceSettingsStore(storage);
            VoiceSettings r = again.Current;
            Assert.IsTrue(r.openMic);
            Assert.AreEqual("Backquote", r.pttKey);
            Assert.AreEqual("KeyB", r.radioKey);
            Assert.AreEqual(0.75f, r.volume, 1e-6f);
            Assert.AreEqual("Mic X", r.micDevice);
            Assert.IsTrue(r.IsMuted("p1"));
            Assert.AreEqual(0.4f, r.PeerVolume("p2"), 1e-6f);
            Assert.AreEqual(1f, r.PeerVolume("nobody"));
        }

        [Test]
        public void Store_ToggleMutedTwice_Unmutes()
        {
            var store = new VoiceSettingsStore(new MemoryVoiceStorage());
            store.ToggleMuted("p");
            Assert.IsTrue(store.Current.IsMuted("p"));
            store.ToggleMuted("p");
            Assert.IsFalse(store.Current.IsMuted("p"));
            store.ToggleMuted("");
            Assert.IsEmpty(store.Current.muted);
        }

        [Test]
        public void Parse_GarbageFallsBackToDefaults_AndClampsOutOfRange()
        {
            Assert.AreEqual(1f, VoiceSettingsStore.Parse("không phải json").volume);
            Assert.AreEqual(1f, VoiceSettingsStore.Parse("").volume);
            VoiceSettings r = VoiceSettingsStore.Parse("{\"volume\":9,\"pttKey\":\"\",\"muted\":[\"a\",\"\"],\"enabled\":false}");
            Assert.AreEqual(VoiceConstants.MaxVolume, r.volume);
            Assert.AreEqual("KeyL", r.pttKey);
            CollectionAssert.AreEqual(new[] { "a" }, r.muted);
            Assert.IsFalse(r.enabled);
            Assert.AreEqual(0f, VoiceSettingsStore.Parse("{\"volume\":-3}").volume, "âm lượng âm bị kẹp về 0");
        }

        [Test]
        public void Muted_CappedAt200()
        {
            var store = new VoiceSettingsStore(new MemoryVoiceStorage());
            store.Update(s => { for (int i = 0; i < 300; i++) s.muted.Add("p" + i); });
            Assert.AreEqual(VoiceConstants.MaxMuted, store.Current.muted.Count);
        }

        [Test]
        public void ResetKeysAndVolume_KeepsMutedList()
        {
            var store = new VoiceSettingsStore(new MemoryVoiceStorage());
            store.Update(s => { s.pttKey = "KeyZ"; s.radioKey = "KeyX"; s.volume = 0.2f; s.openMic = true; s.muted.Add("p"); });
            store.ResetKeysAndVolume();
            Assert.AreEqual("KeyL", store.Current.pttKey);
            Assert.AreEqual("KeyU", store.Current.radioKey);
            Assert.AreEqual(1f, store.Current.volume);
            Assert.IsFalse(store.Current.openMic);
            Assert.IsTrue(store.Current.IsMuted("p"));
        }

        [Test]
        public void SetPeerVolume_OneRemovesEntry()
        {
            var store = new VoiceSettingsStore(new MemoryVoiceStorage());
            store.SetPeerVolume("p", 0.5f);
            Assert.AreEqual(1, store.Current.peerVolumes.Count);
            store.SetPeerVolume("p", 1f);
            Assert.AreEqual(0, store.Current.peerVolumes.Count);
        }

        // ------------------------------------------------------------------------------------------ phím

        [Test]
        public void Keys_WebCodesRoundTrip()
        {
            Assert.IsTrue(VoiceKeys.TryParse("KeyL", out Key l));
            Assert.AreEqual(Key.L, l);
            Assert.IsTrue(VoiceKeys.TryParse("KeyU", out Key u));
            Assert.AreEqual(Key.U, u);
            Assert.IsTrue(VoiceKeys.TryParse("Backquote", out Key bq));
            Assert.AreEqual(Key.Backquote, bq);
            Assert.IsTrue(VoiceKeys.TryParse("AltLeft", out Key al));
            Assert.AreEqual(Key.LeftAlt, al);
            Assert.IsTrue(VoiceKeys.TryParse("Digit5", out Key d5));
            Assert.AreEqual(Key.Digit5, d5);
            Assert.IsTrue(VoiceKeys.TryParse("F9", out Key f9));
            Assert.AreEqual(Key.F9, f9);
            Assert.IsFalse(VoiceKeys.TryParse("", out _));
            Assert.IsFalse(VoiceKeys.TryParse("KeyÄ", out _));
            Assert.IsFalse(VoiceKeys.TryParse("Key", out _));
            Assert.IsFalse(VoiceKeys.TryParse("Lalala", out _));

            foreach (string code in new[] { "KeyA", "KeyZ", "Digit0", "Digit9", "F1", "F12", "Backquote", "CapsLock", "AltLeft", "AltRight", "Backslash", "Semicolon", "Quote", "Comma", "Period", "Slash", "Space", "Tab" })
            {
                Assert.IsTrue(VoiceKeys.TryParse(code, out Key k), code);
                Assert.AreEqual(code, VoiceKeys.ToCode(k), code);
            }
            Assert.AreEqual("", VoiceKeys.ToCode(Key.Escape));
            Assert.AreEqual("", VoiceKeys.ToCode(Key.None));
        }

        [Test]
        public void Keys_LabelsMatchWeb()
        {
            Assert.AreEqual("L", VoiceKeys.Label("KeyL"));
            Assert.AreEqual("5", VoiceKeys.Label("Digit5"));
            Assert.AreEqual("`", VoiceKeys.Label("Backquote"));
            Assert.AreEqual("Caps Lock", VoiceKeys.Label("CapsLock"));
            Assert.AreEqual("Alt trái", VoiceKeys.Label("AltLeft"));
            Assert.AreEqual("Alt phải", VoiceKeys.Label("AltRight"));
            Assert.AreEqual("F8", VoiceKeys.Label("F8"));
        }

        // ------------------------------------------------------------------------------------------ ICE

        [Test]
        public void Ice_DefaultAndCommaList()
        {
            Assert.AreEqual(VoiceConstants.DefaultStun, VoiceIceConfig.Parse(null)[0].Urls[0]);
            Assert.AreEqual(VoiceConstants.DefaultStun, VoiceIceConfig.Parse("   ")[0].Urls[0]);
            List<VoiceIceServer> r = VoiceIceConfig.Parse("stun:a.example:3478, turn:b.example:3478 ,,");
            Assert.AreEqual(1, r.Count);
            CollectionAssert.AreEqual(new[] { "stun:a.example:3478", "turn:b.example:3478" }, r[0].Urls);
        }

        [Test]
        public void Ice_JsonArray_StringOrArrayUrls_WithCredentials()
        {
            List<VoiceIceServer> r = VoiceIceConfig.Parse("[{\"urls\":\"stun:a\"},{\"urls\":[\"turn:b\",\"turns:b\"],\"username\":\"u\",\"credential\":\"c\"},{\"nope\":1}]");
            Assert.AreEqual(2, r.Count);
            CollectionAssert.AreEqual(new[] { "stun:a" }, r[0].Urls);
            CollectionAssert.AreEqual(new[] { "turn:b", "turns:b" }, r[1].Urls);
            Assert.AreEqual("u", r[1].Username);
            Assert.AreEqual("c", r[1].Credential);
        }

        [Test]
        public void Ice_BrokenJson_FallsBackToDefault()
        {
            Assert.AreEqual(VoiceConstants.DefaultStun, VoiceIceConfig.Parse("[{oops")[0].Urls[0]);
            Assert.AreEqual(VoiceConstants.DefaultStun, VoiceIceConfig.Parse("[]")[0].Urls[0]);
        }

        // ------------------------------------------------------------------------------------------ DSP

        private static float Rms(float[] a, int from)
        {
            double s = 0;
            for (int i = from; i < a.Length; i++) s += a[i] * a[i];
            return (float)Math.Sqrt(s / (a.Length - from));
        }

        private static float[] Sine(double freq, int rate, int n, float amp)
        {
            var d = new float[n];
            for (int i = 0; i < n; i++) d[i] = amp * (float)Math.Sin(2 * Math.PI * freq * i / rate);
            return d;
        }

        private static float Gain(VoiceBiquad f, double freq)
        {
            const int rate = 48000;
            float[] x = Sine(freq, rate, rate / 2, 0.5f);
            var y = new float[x.Length];
            for (int i = 0; i < x.Length; i++) y[i] = f.Process(x[i]);
            return Rms(y, x.Length / 2) / Rms(x, x.Length / 2);
        }

        [Test]
        public void Biquad_HighPassCutsLows_LowPassCutsHighs_PeakingBoostsCenter()
        {
            Assert.Less(Gain(VoiceBiquad.HighPass(48000, 400, 0.9), 80), 0.1f);
            Assert.Greater(Gain(VoiceBiquad.HighPass(48000, 400, 0.9), 2000), 0.9f);
            Assert.Less(Gain(VoiceBiquad.LowPass(48000, 2800, 0.9), 10000), 0.1f);
            Assert.Greater(Gain(VoiceBiquad.LowPass(48000, 2800, 0.9), 500), 0.95f);
            float boost = Gain(VoiceBiquad.Peaking(48000, 1500, 1, 5), 1500);
            Assert.AreEqual(Mathf.Pow(10f, 5f / 20f), boost, 0.05f);
            Assert.AreEqual(1f, Gain(VoiceBiquad.Peaking(48000, 1500, 1, 5), 100), 0.05f);
        }

        [Test]
        public void RadioDsp_BandLimitsAndBoundsOutput()
        {
            const int rate = 48000;
            Func<double, float> through = f =>
            {
                var dsp = new VoiceRadioDsp(rate, 1);
                float[] x = Sine(f, rate, rate, 0.3f);
                dsp.Process(x, x.Length, 1f);
                return Rms(x, x.Length / 2);
            };
            float low = through(100), mid = through(1500), high = through(9000);
            // Bộ nén nâng tiếng nhỏ nên độ chênh nhỏ hơn riêng bộ lọc (kiểm riêng ở test Biquad), nhưng vẫn phải yếu hơn dải giữa.
            Assert.Less(low, mid * 0.8f, "cắt trầm");
            Assert.Less(high, mid * 0.8f, "cắt bổng");
            Assert.Greater(mid, 0.05f);

            var loud = new VoiceRadioDsp(rate, 2);
            float[] big = Sine(1500, rate, rate, 5f);
            loud.Process(big, big.Length, 1f);
            foreach (float s in big) Assert.LessOrEqual(Mathf.Abs(s), 1f, "bộ méo + nén giữ biên độ trong giới hạn, kể cả đầu câu");
        }

        [Test]
        public void RadioDsp_VolumeScalesOutput_AndStereoChannelsIndependent()
        {
            const int rate = 48000;
            float[] one = Sine(1500, rate, rate, 0.3f);
            float[] two = (float[])one.Clone();
            new VoiceRadioDsp(rate, 1).Process(one, one.Length, 1f);
            new VoiceRadioDsp(rate, 1).Process(two, two.Length, 0.5f);
            Assert.AreEqual(0.5f, Rms(two, rate / 2) / Rms(one, rate / 2), 0.01f);

            // Hai kênh xen kẽ: trái có tín hiệu, phải im → phải vẫn im.
            var st = new float[rate * 2];
            for (int i = 0; i < rate; i++) st[i * 2] = 0.3f * (float)Math.Sin(2 * Math.PI * 1500 * i / rate);
            new VoiceRadioDsp(rate, 2).Process(st, st.Length, 1f);
            double right = 0;
            for (int i = 0; i < rate; i++) right += Math.Abs(st[i * 2 + 1]);
            Assert.AreEqual(0.0, right, 1e-9);
        }

        [Test]
        public void RadioDsp_StaticGain_CompressesAboveThreshold()
        {
            Assert.AreEqual(1.0, VoiceRadioDsp.StaticGain(1e-6), 1e-9);
            Assert.Less(VoiceRadioDsp.StaticGain(1.0), VoiceRadioDsp.StaticGain(0.01));
            // 0 dBFS: vượt ngưỡng −28 dB 28 dB, tỉ số 8 → ra −28 + 28/8 = −24.5 dB (gain −24.5 dB).
            Assert.AreEqual(Math.Pow(10, -24.5 / 20), VoiceRadioDsp.StaticGain(1.0), 1e-6);
        }

        [Test]
        public void Squelch_ShortClicks_BoundedAndDifferentForOpenClose()
        {
            float[] open = VoiceSquelch.Render(true, 48000);
            float[] close = VoiceSquelch.Render(false, 48000);
            Assert.Greater(open.Length, 1000);
            Assert.Less(open.Length, 48000 / 4);
            Assert.Greater(close.Length, open.Length, "tiếng xì lúc thả dài hơn");
            float maxOpen = 0, maxClose = 0;
            foreach (float s in open) maxOpen = Mathf.Max(maxOpen, Mathf.Abs(s));
            foreach (float s in close) maxClose = Mathf.Max(maxClose, Mathf.Abs(s));
            Assert.Greater(maxOpen, 0.02f);
            Assert.Less(maxOpen, 0.6f);
            Assert.Less(maxClose, 0.6f);
            CollectionAssert.AreEqual(VoiceSquelch.Render(true, 48000), open, "xác định (không ngẫu nhiên giữa các lần)");
            Assert.AreEqual(0f, open[open.Length - 1], 1e-3f, "kết thúc im");
        }

        // ------------------------------------------------------------------------------------------ biểu tượng

        [Test]
        public void Icons_DrawNonEmptyTextures()
        {
            foreach (Texture2D t in new[] { VoiceIcons.Mic, VoiceIcons.Radio, VoiceIcons.Muted })
            {
                Assert.AreEqual(VoiceIcons.Size, t.width);
                Color32[] px = t.GetPixels32();
                int opaque = 0, white = 0;
                foreach (Color32 c in px)
                {
                    if (c.a > 200) opaque++;
                    if (c.a > 200 && c.r > 200) white++;
                }
                Assert.Greater(white, 80, t.name + ": có nét trắng");
                Assert.Less(opaque, px.Length, t.name + ": còn vùng trong suốt");
            }
            // Micro có nền tròn tối: góc ảnh trong suốt, tâm đặc.
            Color32 corner = VoiceIcons.Mic.GetPixel(0, 0);
            Assert.AreEqual(0, corner.a);
            Assert.Greater(VoiceIcons.Mic.GetPixel(32, 32).a, 0.5f);
        }
    }
}
