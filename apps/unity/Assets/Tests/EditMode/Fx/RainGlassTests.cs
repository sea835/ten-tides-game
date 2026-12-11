using System;
using System.Diagnostics;
using NUnit.Framework;
using TenTides.RainGlass;
using TenTides.Settings;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TenTides.Tests.EditMode.Fx
{
    /// <summary>Giọt mưa trên kính (A17 / B-VIS-4): mô phỏng RainGlassSim và điều kiện cắm pass của RainGlassHook.</summary>
    public sealed class RainGlassTests
    {
        private const float W = 960f, H = 540f, Dt = 1f / 30f;

        [SetUp]
        public void SetUp()
        {
            RainGlassInputs.Reset();
            RainGlassHook.Sim.Reset(7u);
            RainGlassHook.Upload();
            RainGlassHook.Target = null;
        }

        [TearDown]
        public void TearDown()
        {
            RainGlassInputs.Reset();
            RainGlassHook.Sim.Reset(7u);
            RainGlassHook.Upload();
            RainGlassHook.Target = null;
        }

        private static void Run(RainGlassSim sim, float amount, int steps)
        {
            for (int i = 0; i < steps; i++) sim.Step(Dt, amount, W, H);
        }

        [Test]
        public void NoRain_NoDrops_PassNotEnqueued()
        {
            var sim = new RainGlassSim(1u);
            Run(sim, 0f, 200);
            Assert.AreEqual(0, sim.AliveCount);
            Assert.IsTrue(sim.Idle);

            var go = new GameObject("RG_Cam");
            try
            {
                Camera cam = go.AddComponent<Camera>();
                Assert.IsTrue(RainGlassHook.Register(ShaderLibrary.Find(RainGlassHook.ShaderName)));
                RainGlassHook.Target = cam;
                for (int i = 0; i < 100; i++) RainGlassHook.StepFor(Dt, W, H);
                Assert.AreEqual(0, RainGlassHook.DrawCount);
                Assert.IsFalse(RainGlassHook.ShouldDraw(cam), "không mưa thì không cắm pass");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void Rain_SpawnsDrops_CappedAt48()
        {
            var sim = new RainGlassSim(2u);
            Run(sim, 1f, 15);
            Assert.Greater(sim.AliveCount, 0, "mưa 1 thì sau nửa giây phải có giọt");
            int max = 0;
            for (int i = 0; i < 3000; i++)
            {
                sim.Step(Dt, 1f, W, H);
                max = Math.Max(max, sim.AliveCount);
            }
            Assert.LessOrEqual(max, RainGlassSim.MaxDrops);
            Assert.Greater(max, 10);
        }

        [TestCase(1f, false, false)]
        [TestCase(0f, true, false)]
        [TestCase(0f, false, true)]
        public void IndoorUnderwaterScoped_NoNewDrops(float indoor, bool underwater, bool scoped)
        {
            float amount = RainGlassSim.Amount(1f, indoor, underwater, scoped);
            Assert.AreEqual(0f, amount);
            var sim = new RainGlassSim(3u);
            Run(sim, amount, 300);
            Assert.AreEqual(0, sim.AliveCount);
            Assert.IsTrue(sim.Idle);
            Assert.AreEqual(0.5f * 0.5f, RainGlassSim.Amount(0.5f, 0.5f, false, false), 1e-6f);
        }

        [Test]
        public void RainStops_OldDropsFinishThenIdle()
        {
            var sim = new RainGlassSim(4u);
            Run(sim, 1f, 60);
            int before = sim.AliveCount;
            Assert.Greater(before, 0);
            sim.Step(Dt, 0f, W, H);
            Assert.Greater(sim.AliveCount, 0, "tạnh thì giọt cũ vẫn chạy nốt");
            Assert.IsFalse(sim.Idle);
            int steps = 0;
            while (!sim.Idle && steps < 3000)
            {
                sim.Step(Dt, 0f, W, H);
                steps++;
            }
            Assert.IsTrue(sim.Idle, "giọt cũ phải hết dần rồi nghỉ");
            Assert.AreEqual(0, sim.AliveCount);
        }

        [Test]
        public void Drop_HoldsThenSlidesDown()
        {
            var sim = new RainGlassSim(5u);
            // Một bước đủ sinh đúng 1 giọt ở ô 0: spawn = dt × 14 ≥ 1 khi dt = 0,1 và amount = 1.
            sim.Step(0.1f, 1f, W, H);
            RainGlassSim.Drop d0 = sim.Get(0);
            Assert.IsTrue(d0.Alive);
            Assert.AreEqual(0f, d0.Vy, "giọt mới phải bám");
            Assert.GreaterOrEqual(d0.Hold, 0.4f - 0.1f);
            float y0 = d0.Y;
            float t = 0f;
            while (sim.Get(0).Vy == 0f && t < 4f)
            {
                sim.Step(Dt, 0f, W, H);
                t += Dt;
            }
            Assert.Greater(sim.Get(0).Vy, 0f, "hết thời gian bám thì trượt");
            Assert.LessOrEqual(t, 0.4f + 2.5f + Dt * 2f);
            for (int i = 0; i < 5; i++) sim.Step(Dt, 0f, W, H);
            Assert.Greater(sim.Get(0).Y, y0, "trượt xuống (y tăng)");
            Assert.Less(sim.Get(0).Tail, sim.Get(0).Y, "đuôi nằm phía trên giọt");
        }

        [Test]
        public void SameSeed_SameResult()
        {
            var a = new RainGlassSim(42u);
            var b = new RainGlassSim(42u);
            var c = new RainGlassSim(43u);
            for (int i = 0; i < 400; i++)
            {
                float amount = i < 250 ? 0.8f : 0f;
                a.Step(Dt, amount, W, H);
                b.Step(Dt, amount, W, H);
                c.Step(Dt, amount, W, H);
            }
            bool differs = false;
            for (int i = 0; i < RainGlassSim.MaxDrops; i++)
            {
                RainGlassSim.Drop x = a.Get(i), y = b.Get(i), z = c.Get(i);
                Assert.AreEqual(x.Alive, y.Alive);
                Assert.AreEqual(x.X, y.X);
                Assert.AreEqual(x.Y, y.Y);
                Assert.AreEqual(x.R, y.R);
                if (x.Alive != z.Alive || x.X != z.X) differs = true;
            }
            Assert.IsTrue(differs, "seed khác phải ra giọt khác");
        }

        [Test]
        public void Advance_StepsAbout30PerSecond()
        {
            var sim = new RainGlassSim(6u);
            int stepped = 0;
            // 120 khung/giây trong 2 giây.
            for (int i = 0; i < 240; i++) if (sim.Advance(1f / 120f, 1f, W, H)) stepped++;
            Assert.That(stepped, Is.InRange(55, 62));
        }

        [Test]
        public void Step_DoesNotAllocate_AndIsCheap()
        {
            RainGlassInputs.Rain = 1f;
            RainGlassHook.Sim.Reset(9u);
            for (int i = 0; i < 200; i++) RainGlassHook.StepFor(Dt, W, H);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 100; i++) RainGlassHook.StepFor(Dt, W, H);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.LessOrEqual(allocated, 0L, "bước mô phỏng + đẩy uniform không được cấp phát");

            var sw = Stopwatch.StartNew();
            const int n = 2000;
            for (int i = 0; i < n; i++) RainGlassHook.StepFor(Dt, W, H);
            sw.Stop();
            double ms = sw.Elapsed.TotalMilliseconds / n;
            UnityEngine.Debug.Log($"[RainGlass] CPU mỗi bước (sim + uniform, {RainGlassHook.Sim.AliveCount} giọt): {ms:F4} ms");
            Assert.Less(ms, 0.1, "CPU ≤ 0,1 ms mỗi bước");
        }

        [Test]
        public void Shader_IsInShaderLibrary()
        {
            Assert.Contains(RainGlassHook.ShaderName, ShaderLibrary.ExtraNames);
            var lib = AssetDatabase.LoadAssetAtPath<ShaderLibrary>(ShaderLibrary.AssetPath);
            Assert.IsNotNull(lib);
            Assert.IsTrue(lib.Contains(RainGlassHook.ShaderName), "asset ShaderLibrary phải giữ tham chiếu shader giọt mưa");
            Shader s = ShaderLibrary.Find(RainGlassHook.ShaderName);
            Assert.IsNotNull(s);
            Assert.IsTrue(s.isSupported);
        }

        [Test]
        public void OnlyTargetCamera_IsDrawn()
        {
            var a = new GameObject("RG_Main");
            var b = new GameObject("RG_Minimap");
            try
            {
                Camera main = a.AddComponent<Camera>();
                Camera other = b.AddComponent<Camera>();
                Assert.IsTrue(RainGlassHook.Register(ShaderLibrary.Find(RainGlassHook.ShaderName)));
                RainGlassHook.Target = main;
                RainGlassInputs.Rain = 1f;
                for (int i = 0; i < 30; i++) RainGlassHook.StepFor(Dt, W, H);
                Assert.Greater(RainGlassHook.DrawCount, 0);
                Assert.IsTrue(RainGlassHook.ShouldDraw(main));
                Assert.IsFalse(RainGlassHook.ShouldDraw(other), "camera khác (minimap, killcam phụ) không vẽ");

                RainGlassInputs.Scoped = true;
                Assert.AreEqual(0f, RainGlassInputs.Amount);
            }
            finally
            {
                Object.DestroyImmediate(a);
                Object.DestroyImmediate(b);
            }
        }
    }
}
