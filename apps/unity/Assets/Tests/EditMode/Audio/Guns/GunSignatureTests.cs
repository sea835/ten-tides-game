using System;
using NUnit.Framework;
using TenTides.Audio;
using TenTides.Core.Audio;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;

namespace TenTides.Tests.EditMode.Audio.Guns
{
    /// <summary>
    /// 1E.2: sáu khẩu của lát cắt phải khác nhau đo được, ở gần và ở xa. Đặc trưng không phụ thuộc độ to: tỉ lệ năng lượng 4 dải
    /// (giây đầu) và độ dài tới khi tắt 30 dB. Khoảng cách ≈ 1 nghĩa là "một nét khác rõ" (6 dB ở mỗi dải, hoặc đuôi dài gấp 1,5).
    /// </summary>
    public sealed class GunSignatureTests
    {
        private const float MinNear = 0.8f; // đo trên tệp nguồn: nhỏ nhất 0,97 (m416–sks, 50 m)
        private const float MinFar = 1.0f;  // đo trên tệp nguồn: nhỏ nhất 1,22 (m416–p92, 200 m)

        private static readonly string[] Guns = { "m416", "akm", "ump45", "sks", "awm", "p92" };

        private GameObject _go;
        private AudioEngine _engine;

        [SetUp]
        public void SetUp()
        {
            _go = new GameObject("GunSignatureTests");
            _engine = _go.AddComponent<AudioEngine>();
            _engine.InitializeForTesting(Resources.Load<SampleLibrary>(AudioDefaults.SampleLibraryResourcePath),
                AssetDatabase.LoadAssetAtPath<AudioMixer>("Assets/Audio/TenTides.mixer"), new System.Random(7));
        }

        [TearDown]
        public void TearDown() => UnityEngine.Object.DestroyImmediate(_go);

        [TestCase(0f)]
        [TestCase(50f)]
        [TestCase(200f)]
        public void SliceGuns_EveryPairIsDistinct(float distance)
        {
            var feats = new (double[] db, double tail)[Guns.Length];
            for (int i = 0; i < Guns.Length; i++)
            {
                GunSampleChoice c = GunSampleTable.For(Guns[i], null);
                bool far = distance > GunSound.CrossfadeStart;
                AudioClip clip = _engine.Bank.PickNamed(far ? GunSampleTable.FarGroup : c.BodyGroup, far ? c.FarClip : c.BodyClip);
                Assert.IsNotNull(clip, Guns[i] + ": thiếu mẫu (chạy AudioLibrarySync)");
                feats[i] = Features(clip, distance > 0f ? AudioMath.DistantGunCutoff(distance) : 0f);
            }
            for (int a = 0; a < Guns.Length; a++)
            {
                for (int b = a + 1; b < Guns.Length; b++)
                {
                    double bands = 0;
                    for (int k = 0; k < 4; k++) bands += Math.Pow((feats[a].db[k] - feats[b].db[k]) / 6, 2);
                    double tail = Math.Log(feats[a].tail / feats[b].tail, 2) / 0.6;
                    double d = Math.Sqrt(bands / 2 + tail * tail);
                    Assert.GreaterOrEqual(d, distance > GunSound.CrossfadeStart ? MinFar : MinNear, $"{Guns[a]} ~ {Guns[b]} ở {distance} m");
                }
            }
        }

        [Test]
        public void Valley_IsDetected_OnlyInABowl()
        {
            var bowl = new AcousticMap { HeightAt = (x, z) => Math.Sqrt(x * x + z * z) * 0.1 };
            var flat = new AcousticMap { HeightAt = (x, z) => 0 };
            Assert.IsTrue(AudioEngine.IsValley(bowl, 0, 0));
            Assert.IsFalse(AudioEngine.IsValley(bowl, 400, 0), "trên sườn: phía dưới dốc mở");
            Assert.IsFalse(AudioEngine.IsValley(flat, 0, 0));
            Assert.IsFalse(AudioEngine.IsValley(null, 0, 0));
            Assert.IsNotNull(_engine.Bank.PickIndex(GunSampleTable.TailValley, 0));
        }

        private static (double[] db, double tail) Features(AudioClip clip, float lowpass)
        {
            clip.LoadAudioData();
            var raw = new float[clip.samples * clip.channels];
            Assert.IsTrue(clip.GetData(raw, 0), clip.name);
            var x = new double[clip.samples];
            double peak = 0;
            for (int i = 0; i < x.Length; i++)
            {
                x[i] = raw[i * clip.channels];
                peak = Math.Max(peak, Math.Abs(x[i]));
            }
            int start = 0;
            while (Math.Abs(x[start]) < 0.02 * peak) start++;
            var y = new double[x.Length - start];
            Array.Copy(x, start, y, 0, y.Length);
            int sr = clip.frequency;
            if (lowpass > 0f) y = Biquad(y, sr, 0, lowpass, 0.7071);

            int head = Math.Min(y.Length, sr);
            var e = new[]
            {
                Energy(Biquad(y, sr, 0, 250, 0.7071), head), Energy(Biquad(y, sr, 2, 700, 1), head),
                Energy(Biquad(y, sr, 2, 2000, 1), head), Energy(Biquad(y, sr, 1, 4000, 0.7071), head),
            };
            double sum = e[0] + e[1] + e[2] + e[3];
            var db = new double[4];
            for (int k = 0; k < 4; k++) db[k] = 10 * Math.Log10(e[k] / sum + 1e-6);

            int win = sr / 50;
            var rms = new double[y.Length / win];
            double max = 0;
            for (int w = 0; w < rms.Length; w++)
            {
                double s = 0;
                for (int i = 0; i < win; i++) s += y[w * win + i] * y[w * win + i];
                rms[w] = Math.Sqrt(s / win);
                max = Math.Max(max, rms[w]);
            }
            int last = rms.Length - 1;
            while (last > 0 && rms[last] <= max * 0.0316) last--;
            return (db, (last + 1) * 0.02);
        }

        private static double Energy(double[] x, int n)
        {
            double s = 0;
            for (int i = 0; i < n; i++) s += x[i] * x[i];
            return s;
        }

        /// <summary>RBJ: 0 lọc thấp, 1 lọc cao, 2 thông dải.</summary>
        private static double[] Biquad(double[] x, int sr, int type, double f, double q)
        {
            double w = 2 * Math.PI * f / sr, c = Math.Cos(w), a = Math.Sin(w) / (2 * q);
            double b0 = type == 0 ? (1 - c) / 2 : type == 1 ? (1 + c) / 2 : a;
            double b1 = type == 0 ? 1 - c : type == 1 ? -(1 + c) : 0;
            double b2 = type == 2 ? -a : b0;
            var y = new double[x.Length];
            double x1 = 0, x2 = 0, y1 = 0, y2 = 0;
            for (int i = 0; i < x.Length; i++)
            {
                double v = (b0 * x[i] + b1 * x1 + b2 * x2 + 2 * c * y1 - (1 - a) * y2) / (1 + a);
                x2 = x1; x1 = x[i]; y2 = y1; y1 = v;
                y[i] = v;
            }
            return y;
        }
    }
}
