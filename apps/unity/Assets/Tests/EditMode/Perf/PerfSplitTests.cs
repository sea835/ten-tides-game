using NUnit.Framework;
using TenTides.Bench;
using TenTides.Game;
using UnityEngine;

namespace TenTides.Tests.EditMode.Perf
{
    /// <summary>-tt-perfsplit: đọc cờ, gán nhóm cho renderer / lô cây, đếm tam giác.</summary>
    public sealed class PerfSplitTests
    {
        [Test]
        public void CoPerfSplitDuocDoc()
        {
            SmokeOptions o = SmokeOptions.Parse(new[] { "-tt-smoke", "-tt-perfsplit", "-tt-perfsplit-seconds", "2.5" });
            Assert.IsTrue(o.PerfSplit);
            Assert.AreEqual(2.5f, o.PerfSplitSeconds);
            Assert.IsFalse(SmokeOptions.Parse(new[] { "-tt-smoke" }).PerfSplit);
        }

        [Test]
        public void RendererDuocGanNhom()
        {
            Assert.AreEqual("guns", PerfSplitMath.ClassifyRenderer(PerfKind.Mesh, PerfSplitMath.ViewModelLayer, null, new[] { "Rifle" }));
            Assert.AreEqual("particles", PerfSplitMath.ClassifyRenderer(PerfKind.Particle, 0, null, new[] { "Smoke" }));
            Assert.AreEqual("vehicles", PerfSplitMath.ClassifyRenderer(PerfKind.Mesh, 0, null, new[] { "Wheel", "HullRoot", "Vehicle_tank_1" }));
            Assert.AreEqual("water", PerfSplitMath.ClassifyRenderer(PerfKind.Mesh, 0, "TenTides/Water/River", new[] { "Plane" }));
            Assert.AreEqual("chars", PerfSplitMath.ClassifyRenderer(PerfKind.Skinned, 0, null, new[] { "Body", "Soldier" }));
            Assert.AreEqual("sandbags", PerfSplitMath.ClassifyRenderer(PerfKind.Mesh, 0, null, new[] { "Lod1", "Sandbags", "Boxes" }));
            Assert.AreEqual("planks", PerfSplitMath.ClassifyRenderer(PerfKind.Mesh, 0, null, new[] { "Lod1", "Planks", "Boxes" }));
            Assert.AreEqual("boxes", PerfSplitMath.ClassifyRenderer(PerfKind.Mesh, 0, null, new[] { "Wall", "Boxes" }));
            Assert.AreEqual("other", PerfSplitMath.ClassifyRenderer(PerfKind.Mesh, 0, null, new[] { "Pole", "Flags" }));
        }

        [Test]
        public void LoCayDuocGanNhom()
        {
            Assert.AreEqual("trunks", PerfSplitMath.ClassifyVegBatch("VegBroadBark", "BroadTrunk"));
            Assert.AreEqual("trunks", PerfSplitMath.ClassifyVegBatch("VegBranch", "Branches"));
            Assert.AreEqual("canopy", PerfSplitMath.ClassifyVegBatch("VegBroadLeaf", "Canopy"));
            Assert.AreEqual("canopy", PerfSplitMath.ClassifyVegBatch("VegPalmFrond", "PalmCrown"));
            Assert.AreEqual("tufts", PerfSplitMath.ClassifyVegBatch("VegTallGrass", "Tuft"));
            Assert.AreEqual("litter", PerfSplitMath.ClassifyVegBatch("VegBroadBark", "VegTreeFoot"));
            Assert.AreEqual("litter", PerfSplitMath.ClassifyVegBatch("VegLeafLitter", "x"));
            Assert.AreEqual("clutter", PerfSplitMath.ClassifyVegBatch("VegTire", "Tire"));
        }

        [Test]
        public void DemTamGiacTheoSubmesh()
        {
            var m = new Mesh();
            m.vertices = new[] { Vector3.zero, Vector3.right, Vector3.up, Vector3.forward };
            m.subMeshCount = 2;
            m.SetTriangles(new[] { 0, 1, 2 }, 0);
            m.SetTriangles(new[] { 0, 1, 3, 1, 2, 3 }, 1);
            Assert.AreEqual(3, PerfSplitMath.Tris(m));
            Assert.AreEqual(0, PerfSplitMath.Tris(null));
            Object.DestroyImmediate(m);
        }
    }
}
