using System.Collections.Generic;
using NUnit.Framework;
using TenTides.Map;
using UnityEngine;

namespace TenTides.Tests.Surfaces
{
    /// <summary>Đồ vật thật thay khối: cỡ khớp khối như apps/client/src/game/battle/propFit.test.ts.</summary>
    public class BoxPropsTests
    {
        // Khung bao thật của mô hình (đo từ prefab Assets/Prefabs/Props, khớp manifest của web).
        private static readonly Vector3 CrateLo = new Vector3(-0.265f, -0.01f, -0.583f);
        private static readonly Vector3 CrateHi = new Vector3(0.265f, 0.454f, 0.583f);
        private static readonly Vector3 MilitaryLo = new Vector3(-0.913f, 0f, -0.666f);
        private static readonly Vector3 MilitaryHi = new Vector3(0.902f, 0.301f, 0.309f);
        private static readonly Vector3 BarrelLo = new Vector3(-0.317f, 0f, -0.319f);
        private static readonly Vector3 BarrelHi = new Vector3(0.317f, 0.93f, 0.319f);
        private static readonly Vector3 BarrierLo = new Vector3(-0.776f, -0.003f, -0.254f);
        private static readonly Vector3 BarrierHi = new Vector3(0.789f, 1.109f, 0.188f);

        private const float Tol = 0.03f;

        /// <summary>Các đỉnh khung bao của một bản sao trong hệ khối, đặt bằng đúng TRS mà BoxProps.Place dùng.</summary>
        private static Vector3[] CopyCorners(Vector3 lo, Vector3 hi, BoxProps.Copy c)
        {
            Vector3 t0 = new Vector3(-(lo.x + hi.x) / 2f, -lo.y, -(lo.z + hi.z) / 2f);
            Quaternion turn = c.Turn ? Quaternion.Euler(0f, 90f, 0f) : Quaternion.identity;
            Vector3 scale = c.Turn ? new Vector3(c.Scale.z, c.Scale.y, c.Scale.x) : c.Scale;
            Vector3 pos = c.Offset + Vector3.Scale(c.Scale, turn * t0);
            var corners = new Vector3[8];
            for (int i = 0; i < 8; i++)
            {
                var p = new Vector3(
                    (i & 1) == 0 ? lo.x : hi.x,
                    (i & 2) == 0 ? lo.y : hi.y,
                    (i & 4) == 0 ? lo.z : hi.z);
                corners[i] = pos + turn * Vector3.Scale(scale, p);
            }
            return corners;
        }

        private static void AssertFits(List<BoxProps.Copy> copies, Vector3 lo, Vector3 hi, float w, float h, float d)
        {
            var all = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            var allMax = new Vector3(float.MinValue, float.MinValue, float.MinValue);
            var boxes = new List<(Vector3 min, Vector3 max)>();
            foreach (BoxProps.Copy c in copies)
            {
                Vector3[] corners = CopyCorners(lo, hi, c);
                var mn = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
                var mx = new Vector3(float.MinValue, float.MinValue, float.MinValue);
                foreach (Vector3 q in corners)
                {
                    mn = Vector3.Min(mn, q);
                    mx = Vector3.Max(mx, q);
                }
                boxes.Add((mn, mx));
                all = Vector3.Min(all, mn);
                allMax = Vector3.Max(allMax, mx);
            }

            Assert.That(all.x, Is.GreaterThanOrEqualTo(-w / 2f - Tol));
            Assert.That(allMax.x, Is.LessThanOrEqualTo(w / 2f + Tol));
            Assert.That(all.y, Is.GreaterThanOrEqualTo(-h / 2f - Tol));
            Assert.That(allMax.y, Is.LessThanOrEqualTo(h / 2f + Tol));
            Assert.That(all.z, Is.GreaterThanOrEqualTo(-d / 2f - Tol));
            Assert.That(allMax.z, Is.LessThanOrEqualTo(d / 2f + Tol));
            Assert.That(Mathf.Abs(all.y + h / 2f), Is.LessThan(Tol), "đáy sát đáy khối");

            for (int i = 0; i < boxes.Count; i++)
                for (int j = i + 1; j < boxes.Count; j++)
                {
                    float ox = Mathf.Min(boxes[i].max.x, boxes[j].max.x) - Mathf.Max(boxes[i].min.x, boxes[j].min.x);
                    float oy = Mathf.Min(boxes[i].max.y, boxes[j].max.y) - Mathf.Max(boxes[i].min.y, boxes[j].min.y);
                    float oz = Mathf.Min(boxes[i].max.z, boxes[j].max.z) - Mathf.Max(boxes[i].min.z, boxes[j].min.z);
                    float smallest = (ox > 0f && oy > 0f && oz > 0f) ? Mathf.Min(ox, Mathf.Min(oy, oz)) : 0f;
                    Assert.That(smallest, Is.LessThan(0.005f), $"bản sao {i} và {j} chồng nhau");
                }
        }

        [Test]
        public void Crate_OneCopy_LongAxisAlongZ()
        {
            List<BoxProps.Copy> list = BoxProps.Fit(CrateLo, CrateHi, 0.55f, 0.5f, 1.2f);
            Assert.AreEqual(1, list.Count);
            AssertFits(list, CrateLo, CrateHi, 0.55f, 0.5f, 1.2f);
            Assert.IsFalse(list[0].Turn);
        }

        [Test]
        public void Crate_TurnedWhenLongAxisIsX()
        {
            List<BoxProps.Copy> list = BoxProps.Fit(CrateLo, CrateHi, 1.2f, 0.5f, 0.55f);
            Assert.AreEqual(1, list.Count);
            AssertFits(list, CrateLo, CrateHi, 1.2f, 0.5f, 0.55f);
            Assert.IsTrue(list[0].Turn);
        }

        [Test]
        public void Barrel_LowOriginModel_FitsAndSitsOnFloor()
        {
            AssertFits(BoxProps.Fit(BarrelLo, BarrelHi, 1.1f, 1.2f, 1.1f), BarrelLo, BarrelHi, 1.1f, 1.2f, 1.1f);
        }

        [Test]
        public void MilitaryCrate_DistortedBox_StacksCopiesWithoutOverlap()
        {
            List<BoxProps.Copy> list = BoxProps.Fit(MilitaryLo, MilitaryHi, 1.6f, 0.8f, 1f);
            Assert.That(list.Count, Is.GreaterThan(1));
            AssertFits(list, MilitaryLo, MilitaryHi, 1.6f, 0.8f, 1f);
        }

        [Test]
        public void Barrier_FitsLongBox()
        {
            AssertFits(BoxProps.Fit(BarrierLo, BarrierHi, 3f, 1f, 0.7f), BarrierLo, BarrierHi, 3f, 1f, 0.7f);
        }

        [TestCase(0.9f)]
        [TestCase(1f)]
        [TestCase(1.2f)]
        public void CrateInCubicBox_StacksCopies(float s)
        {
            List<BoxProps.Copy> list = BoxProps.Fit(CrateLo, CrateHi, s, s, s);
            Assert.That(list.Count, Is.GreaterThan(1));
            AssertFits(list, CrateLo, CrateHi, s, s, s);
        }

        [Test]
        public void ImpossibleFit_ReturnsNull()
        {
            Assert.IsNull(BoxProps.Fit(MilitaryLo, MilitaryHi, 1.6f, 4f, 1f));
            Assert.IsNull(BoxProps.Fit(BarrelLo, BarrelHi, 0.6f, 0.2f, 0.6f));
        }

        [Test]
        public void Place_CrateBox_ModelFillsBoxInItsFrame_AndHidesWithGroup()
        {
            var parent = new GameObject("TestBoxesRoot");
            var loaded = new LoadedMap();
            try
            {
                var boxes = new[]
                {
                    new BoxPlacement { x = 2f, y = 0.25f, z = 3f, w = 0.55f, h = 0.5f, d = 1.2f, rot = 0.4f, mat = "wood", prop = "crate", solid = true },
                };
                bool[] placed = BoxProps.Place(parent.transform, boxes, loaded);
                Assert.IsTrue(placed[0]);

                Transform group = parent.transform.Find("Props/Prop_0_crate");
                Assert.IsNotNull(group);
                MeshFilter[] parts = group.GetComponentsInChildren<MeshFilter>();
                Assert.That(parts.Length, Is.GreaterThan(0));
                foreach (MeshFilter mf in parts)
                {
                    Bounds mb = mf.sharedMesh.bounds;
                    for (int c = 0; c < 8; c++)
                    {
                        var corner = new Vector3(
                            (c & 1) == 0 ? mb.min.x : mb.max.x,
                            (c & 2) == 0 ? mb.min.y : mb.max.y,
                            (c & 4) == 0 ? mb.min.z : mb.max.z);
                        Vector3 q = group.InverseTransformPoint(mf.transform.TransformPoint(corner));
                        Assert.That(Mathf.Abs(q.x), Is.LessThan(0.55f / 2f + Tol));
                        Assert.That(q.y, Is.GreaterThan(-0.5f / 2f - Tol));
                        Assert.That(q.y, Is.LessThan(0.5f / 2f + Tol));
                        Assert.That(Mathf.Abs(q.z), Is.LessThan(1.2f / 2f + Tol));
                    }
                }

                loaded.SetPropVisible(0, false);
                Assert.IsFalse(group.gameObject.activeSelf);
                loaded.SetPropVisible(0, true);
                Assert.IsTrue(group.gameObject.activeSelf);
            }
            finally
            {
                Object.DestroyImmediate(parent);
                loaded.Dispose();
            }
        }
    }
}
