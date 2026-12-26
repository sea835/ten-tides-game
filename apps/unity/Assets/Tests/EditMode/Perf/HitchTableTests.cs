using System.Text;
using NUnit.Framework;
using TenTides.Bench;
using TenTides.EditorTools.Perf;

namespace TenTides.Tests.EditMode.Perf
{
    public class HitchTableTests
    {
        private static HitchSample S(string name, float ms, int children, long gc = 0) =>
            new HitchSample { Name = name, Ms = ms, Children = children, GcBytes = gc };

        [Test]
        public void Summarize_SelfTimeGcAndWait()
        {
            HitchThread h = HitchTable.Summarize(new[]
            {
                S("Root", 100f, 3),
                S("Load", 70f, 2),
                S("GC.Alloc", 1f, 0, 3000),
                S("GC.Alloc", 1f, 0, 2000),
                S("Gfx.WaitForPresentOnGfxThread", 20f, 1),
                S("Semaphore.WaitForSignal", 19f, 0),
                S("Small", 4f, 1),
                S("GC.Alloc", 0f, 0, 4000),
            }, top: 2);

            Assert.AreEqual(2, h.TopSelf.Count);
            Assert.AreEqual("Root > Load", h.TopSelf[0].Path);
            Assert.AreEqual(68f, h.TopSelf[0].SelfMs, 0.001f);
            Assert.AreEqual(9000, h.GcTotal);
            Assert.AreEqual("Root > Load", h.GcTop.Path);
            Assert.AreEqual(5000, h.GcTop.GcBytes);
            Assert.AreEqual(4000, h.GcMaxBytes);
            Assert.AreEqual("Root > Small", h.GcMaxPath);
            Assert.AreEqual(7, h.GcMaxSample);
            Assert.AreEqual(20f, h.GfxWaitMs, 0.001f);

            var csv = new StringBuilder();
            HitchTable.AppendCsv(csv, "a.raw", 3, 0.2, 100f, "Main", h);
            StringAssert.StartsWith("\"a.raw\",3,0.200,100.0,\"Main\",self,1,68.00,1,5000,\"Root > Load\"\n", csv.ToString());
            StringAssert.Contains("gc_max,1,,,4000,\"Root > Small\"", csv.ToString());
        }

        [Test]
        public void ChunkPath_NumbersSiblingFiles()
        {
            Assert.AreEqual("/x/m.raw", HitchWatch.ChunkPath("/x/m.raw", 0));
            Assert.AreEqual("/x/m.002.raw", HitchWatch.ChunkPath("/x/m.raw", 2));
        }
    }
}
