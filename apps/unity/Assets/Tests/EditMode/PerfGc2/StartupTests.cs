using System.Collections.Generic;
using System.IO;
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
    }
}
