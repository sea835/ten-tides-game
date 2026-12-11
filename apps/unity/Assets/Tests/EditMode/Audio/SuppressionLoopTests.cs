using System;
using System.Text;
using NUnit.Framework;
using TenTides.Audio;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;

namespace TenTides.Tests.EditMode.Audio
{
    /// <summary>B-GUN-7 (phần loop): loop trên bus chịu giảm cũng bị nhân hệ số áp chế, khớp bản web (engine.ts dòng 99–110, 198–230).</summary>
    public class SuppressionLoopTests
    {
        private const string MixerAssetPath = "Assets/Audio/TenTides.mixer";
        private const float Tol = 1e-6f;
        private const float Dt = 0.02f;

        private GameObject _go;
        private AudioEngine _engine;
        private double _now;

        [SetUp]
        public void SetUp()
        {
            SampleLibrary library = Resources.Load<SampleLibrary>(AudioDefaults.SampleLibraryResourcePath);
            AudioMixer mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerAssetPath);
            Assert.IsNotNull(library);
            _go = new GameObject("TestSuppressionLoopEngine");
            _engine = _go.AddComponent<AudioEngine>();
            _now = 10.0;
            _engine.Clock = () => _now;
            _engine.InitializeForTesting(library, mixer, new System.Random(5));
        }

        [TearDown]
        public void TearDown()
        {
            if (_go != null) UnityEngine.Object.DestroyImmediate(_go);
        }

        private void Step(float dt)
        {
            _now += dt;
            _engine.Tick(_now, dt);
        }

        private SampleLoop MakeLoop(Bus bus, float level = 1f)
        {
            SampleLoop loop = _engine.CreateLoop("eng_tank", bus);
            Assert.IsNotNull(loop);
            loop.Set(level);
            loop.Snap();
            return loop;
        }

        /// <summary>Cho gain loop và hệ số áp chế ổn định rồi trả về hệ số (gain đã ở đáy duck).</summary>
        private float RunIntoDuck()
        {
            _engine.NotifySuppressed(0.5f, 0f);
            for (int i = 0; i < 25; i++) Step(Dt); // 0,5 s: vượt trễ 0,04 s + attack, đang giữ đỉnh
            return _engine.SuppressionGain;
        }

        [Test]
        public void SfxAndAmbienceLoops_AreScaledByGainTimesSuppression()
        {
            SampleLoop sfx = MakeLoop(Bus.Sfx, 0.8f);
            SampleLoop amb = MakeLoop(Bus.Ambience, 0.6f);
            SampleLoop wpn = MakeLoop(Bus.Weapons, 0.5f);
            _engine.NotifySuppressed(0.5f, 0f);
            for (int i = 0; i < 12; i++)
            {
                Step(Dt);
                float s = _engine.SuppressionGain;
                Assert.AreEqual(sfx.CurrentGain * s, sfx.Source.volume, Tol);
                Assert.AreEqual(amb.CurrentGain * s, amb.Source.volume, Tol);
                Assert.AreEqual(wpn.CurrentGain * s, wpn.Source.volume, Tol);
            }

            float g = _engine.SuppressionGain;
            Assert.Less(g, 0.9f, "Gain áp chế phải đã giảm rõ.");
            Assert.AreEqual(0.8f * g, sfx.Source.volume, Tol);
            Assert.AreEqual(0.6f * g, amb.Source.volume, Tol);
        }

        [Test]
        public void UiAndMusicLoops_AreUnaffected()
        {
            SampleLoop ui = MakeLoop(Bus.Ui, 0.7f);
            SampleLoop music = MakeLoop(Bus.Music, 0.4f);
            float g = RunIntoDuck();
            Assert.Less(g, 0.9f);
            Assert.AreEqual(0.7f, ui.Source.volume, Tol);
            Assert.AreEqual(0.4f, music.Source.volume, Tol);
        }

        [Test]
        public void NoDuck_VolumeIdenticalToPlainGain()
        {
            SampleLoop loop = MakeLoop(Bus.Sfx, 1f);
            loop.Set(0.3f);
            // Mô phỏng đường cũ: volume ← ExpApproach(volume, target, dt, 0,08), không nhân gì.
            float expected = 1f;
            expected = 1f; // loop đã Snap tới 1
            for (int i = 0; i < 40; i++)
            {
                float alpha = 1f - Mathf.Exp(-Dt / 0.08f);
                expected = Mathf.Lerp(expected, 0.3f, alpha);
                Step(Dt);
                Assert.AreEqual(1f, _engine.SuppressionGain, 0f);
                Assert.AreEqual(expected, loop.Source.volume, Tol);
                Assert.AreEqual(loop.CurrentGain, loop.Source.volume, 0f);
            }
        }

        [Test]
        public void StopWhileDucked_FadesOutWithinHalfSecond()
        {
            SampleLoop loop = MakeLoop(Bus.Sfx, 1f);
            Assert.Less(RunIntoDuck(), 0.9f);
            loop.Stop();
            int steps = 0;
            while (!loop.IsDisposed && steps < 100)
            {
                Step(Dt);
                steps++;
            }

            Assert.IsTrue(loop.IsDisposed);
            Assert.LessOrEqual(steps * Dt, 0.5f + Dt + 1e-4f, "Fade phải xong trong ≈ 0,5 s.");
        }

        [Test]
        public void StopWhileDucked_DoesNotEndEarlierThanUnducked()
        {
            // Hai engine cùng điều kiện: một có duck, một không. Số khung tới lúc loop bị huỷ phải bằng nhau.
            int unducked = StepsToDisposeAfterStop(duck: false);
            int ducked = StepsToDisposeAfterStop(duck: true);
            Assert.Greater(unducked, 5, "Fade-out không được dừng ngay.");
            Assert.AreEqual(unducked, ducked);
        }

        private int StepsToDisposeAfterStop(bool duck)
        {
            _engine.Tick(_now + 30.0, 0.1f); // đảm bảo không còn duck từ lần chạy trước
            _now += 30.0;
            for (int i = 0; i < 40; i++) Step(0.1f);
            SampleLoop loop = MakeLoop(Bus.Sfx, 1f);
            if (duck)
            {
                Assert.Less(RunIntoDuck(), 0.9f);
            }
            else
            {
                for (int i = 0; i < 25; i++) Step(Dt);
            }

            // Đếm khung từ lúc Stop trong khi duck còn giữ đáy (≤ 0,5 s), nên duck vẫn tác động suốt đoạn đầu fade.
            loop.Stop();
            int steps = 0;
            while (!loop.IsDisposed && steps < 200)
            {
                Step(Dt);
                steps++;
            }

            Assert.IsTrue(loop.IsDisposed);
            return steps;
        }

        [Test]
        public void AfterEnoughTime_VolumeReturnsToUnduckedLevel()
        {
            SampleLoop loop = MakeLoop(Bus.Sfx, 0.9f);
            Assert.Less(RunIntoDuck(), 0.9f);
            for (int i = 0; i < 75; i++) Step(Dt); // 1,5 s sau đỉnh duck: hằng thời gian hồi 0,2 s, còn sót dưới 0,5%
            Assert.AreEqual(0.9f, loop.Source.volume, 0.005f);
            for (int i = 0; i < 175; i++) Step(Dt); // thêm 3,5 s: đủ để gain về đúng 1
            Assert.AreEqual(1f, _engine.SuppressionGain, 0f);
            Assert.AreEqual(0.9f, loop.Source.volume, Tol);
        }

        [Test]
        public void NullEngine_FactorIsOneAndDoesNotThrow()
        {
            float f = -1f;
            Assert.DoesNotThrow(() => f = SampleLoop.SuppressionFactorFor(null, Bus.Sfx));
            Assert.AreEqual(1f, f, 0f);
            Assert.AreEqual(1f, SampleLoop.SuppressionFactorFor(null, Bus.Ui), 0f);
        }

        [Test]
        public void Factor_FollowsBusFilter()
        {
            RunIntoDuck();
            float g = _engine.SuppressionGain;
            Assert.Less(g, 0.9f);
            Assert.AreEqual(g, SampleLoop.SuppressionFactorFor(_engine, Bus.Sfx), 0f);
            Assert.AreEqual(g, SampleLoop.SuppressionFactorFor(_engine, Bus.Weapons), 0f);
            Assert.AreEqual(g, SampleLoop.SuppressionFactorFor(_engine, Bus.Ambience), 0f);
            Assert.AreEqual(1f, SampleLoop.SuppressionFactorFor(_engine, Bus.Ui), 0f);
            Assert.AreEqual(1f, SampleLoop.SuppressionFactorFor(_engine, Bus.Music), 0f);
            Assert.AreEqual(1f, SampleLoop.SuppressionFactorFor(_engine, Bus.Voice), 0f);
        }

        [Test]
        public void Table_SfxLoopLevelOne_AfterOneSnap()
        {
            SampleLoop loop = MakeLoop(Bus.Sfx, 1f);
            _engine.NotifySuppressed(0.5f, 0f);
            double t0 = _now;
            var sb = new StringBuilder("Âm lượng loop Sfx mức 1,0 sau một lần sượt (delay 0):");
            double[] marks = { 0.0, 0.1, 0.3, 0.5, 1.0 };
            int mi = 0;
            const float step = 0.01f;
            for (int i = 0; i <= 110 && mi < marks.Length; i++)
            {
                if (_now - t0 >= marks[mi] - 1e-6)
                {
                    sb.Append($"\n  t={marks[mi]:0.0} s  volume={loop.Source.volume:0.0000}  suppressionGain={_engine.SuppressionGain:0.0000}");
                    mi++;
                }

                Step(step);
            }

            TestContext.WriteLine(sb.ToString());
            Assert.AreEqual(marks.Length, mi);
        }
    }
}
