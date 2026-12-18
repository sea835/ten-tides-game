using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using TenTides.Bench;
using TenTides.Map;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TenTides.Tests.PerfGc2
{
    /// <summary>Khựng đầu trận: bàn mẫu làm nóng có đủ shader giữa trận; máy đo "start" đưa ra kết luận theo ngưỡng.</summary>
    public sealed class StartupTests
    {
        [Test]
        public void MapPrewarm_ExtraMaterials_CoverMidMatchShaders()
        {
            var owned = new List<Object>();
            try
            {
                List<Material> mats = MapPrewarm.BuildExtraMaterials(owned);
                var names = new HashSet<string>();
                foreach (Material m in mats) names.Add(m.shader.name);
                foreach (string expect in new[]
                         {
                             "TenTides/Weapons/BarrelHeat", "TenTides/ZoneLine", "TenTides/ZoneWall", "TenTides/Weapons/SkinSurface",
                             "TenTides/Surfaces/PuddleLit", "TenTides/Water/River",
                         })
                {
                    Assert.Contains(expect, new List<string>(names), "bàn mẫu thiếu shader " + expect + " (lần đầu thấy giữa trận sẽ khựng)");
                }
            }
            finally
            {
                foreach (Object o in owned) Object.DestroyImmediate(o);
            }
        }

        [Test]
        public void MatchGraphicsState_IsStillAValidCollectionFile()
        {
            // Ghi chú: tệp chưa có 9 shader wave K/L (không ghi được trong Edit mode, xem PsoRecord); test này chỉ giữ tệp không bị hỏng.
            string path = Path.Combine(Application.dataPath, "Settings/TenTidesMatch.graphicsstate");
            Assert.IsTrue(File.Exists(path));
            string text = File.ReadAllText(path);
            Assert.That(text, Does.Contain("m_"), "tệp graphicsstate phải là JSON serialize của Unity");
            Assert.That(new FileInfo(path).Length, Is.GreaterThan(100_000));
        }

        [Test]
        public void StartVerdict_PassesWithOneHitch_FailsWithBigOrManyHitches()
        {
            float[] ms = new float[300];
            long[] gc = new long[300];
            float[] at = new float[300];
            for (int i = 0; i < 300; i++)
            {
                ms[i] = 8f;
                gc[i] = 1024;
                at[i] = i * 0.02f;
            }
            ms[40] = 70f;
            Assert.That(LivePerfProbe.VerdictOf(ms, gc, at, 300, true), Does.StartWith("PASS"), "1 khung 70 ms vẫn đạt");
            ms[41] = 60f;
            Assert.That(LivePerfProbe.VerdictOf(ms, gc, at, 300, true), Does.StartWith("FAIL"), "2 khung > 50 ms là trượt");
            ms[41] = 8f;
            ms[40] = 120f;
            string v = LivePerfProbe.VerdictOf(ms, gc, at, 300, true);
            Assert.That(v, Does.StartWith("FAIL"), "khung 120 ms là trượt");
            Assert.That(v, Does.Contain("#40"), "phải liệt kê khung khựng");
        }

        [Test]
        public void RoomMapLoader_Prewarming_FiresBeforeFinishLoad_AndWorldsSubscribe()
        {
            string loaderSrc = File.ReadAllText(Path.Combine(Application.dataPath, "Scripts/Map/RoomMapLoader.cs"));
            StringAssert.Contains("public static event Action Prewarming;", loaderSrc);

            int routineIdx = loaderSrc.IndexOf("private IEnumerator LoadRoutine(", StringComparison.Ordinal);
            int finishDeclIdx = loaderSrc.IndexOf("private void FinishLoad()", routineIdx, StringComparison.Ordinal);
            Assert.Greater(routineIdx, 0);
            Assert.Greater(finishDeclIdx, routineIdx);
            int invokeIdx = loaderSrc.IndexOf("InvokePrewarming();", routineIdx, StringComparison.Ordinal);
            int mapPrewarmIdx = loaderSrc.IndexOf("MapPrewarm.Run(", routineIdx, StringComparison.Ordinal);
            int finishIdx = loaderSrc.LastIndexOf("FinishLoad();", finishDeclIdx, finishDeclIdx - routineIdx, StringComparison.Ordinal);
            Assert.Greater(invokeIdx, routineIdx, "LoadRoutine phải gọi InvokePrewarming()");
            Assert.Greater(mapPrewarmIdx, invokeIdx, "InvokePrewarming() phải chạy trước MapPrewarm.Run");
            Assert.Greater(finishIdx, mapPrewarmIdx, "InvokePrewarming() và MapPrewarm.Run phải chạy trước FinishLoad() (trước khi tắt màn tải)");

            MethodInfo invokePrewarm = typeof(RoomMapLoader).GetMethod("InvokePrewarming", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.IsNotNull(invokePrewarm);
            int calls = 0;
            Action handler = () => calls++;
            RoomMapLoader.Prewarming += handler;
            try
            {
                invokePrewarm.Invoke(null, null);
                Assert.AreEqual(1, calls);
            }
            finally
            {
                RoomMapLoader.Prewarming -= handler;
            }

            foreach (string rel in new[] { "Scripts/Vehicles/VehicleWorld.cs", "Scripts/Air/AirWorld.cs" })
            {
                string src = File.ReadAllText(Path.Combine(Application.dataPath, rel));
                int onEnable = src.IndexOf("private void OnEnable()", StringComparison.Ordinal);
                int onDisable = src.IndexOf("private void OnDisable()", StringComparison.Ordinal);
                int onDestroy = src.IndexOf("private void OnDestroy()", StringComparison.Ordinal);
                Assert.Greater(onEnable, 0, rel);
                Assert.Greater(onDisable, onEnable, rel);
                Assert.Greater(onDestroy, onDisable, rel);

                StringAssert.Contains("RoomMapLoader.Prewarming += Prewarm;", src.Substring(onEnable, onDisable - onEnable), rel);
                StringAssert.Contains("RoomMapLoader.Prewarming -= Prewarm;", src.Substring(onDisable, onDestroy - onDisable), rel);
            }
        }
    }
}
