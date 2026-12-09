using System;
using System.Collections.Generic;
using NUnit.Framework;
using TenTides.CommsView;
using TenTides.Map;
using TenTides.Net.Schema;
using UnityEngine;

namespace TenTides.Tests.EditMode.War
{
    /// <summary>Tường vùng an toàn và vòng kế tiếp: điều kiện hiện, làm mượt bán kính, toạ độ, mesh, ZoneWallView.Step.</summary>
    public sealed class ZoneTests
    {
        private readonly List<UnityEngine.Object> _created = new List<UnityEngine.Object>();

        [TearDown]
        public void TearDown()
        {
            for (int i = _created.Count - 1; i >= 0; i--)
            {
                if (_created[i] != null) UnityEngine.Object.DestroyImmediate(_created[i]);
            }
            _created.Clear();
        }

        private static IslandState State(string phase, string mode, double x, double z, double r, double nx = 0, double nz = 0, double nr = 0)
        {
            return new IslandState
            {
                phase = phase,
                battleMode = mode,
                zone = new ZoneState { x = x, z = z, r = r, nx = nx, nz = nz, nr = nr },
            };
        }

        // ------------------------------------------------------------------ điều kiện hiện

        [TestCase("battle", "solo", 120.0, true)]
        [TestCase("battle", "squad", 400.0, true)]
        [TestCase("battle", "war", 120.0, false)]
        [TestCase("battle", "war", 2000.0, false)]
        [TestCase("battle", "solo", 2000.0, false)]
        [TestCase("battle", "solo", 1000.0, false)]
        [TestCase("battle", "solo", 999.0, true)]
        [TestCase("battle", "solo", 0.5, false)]
        [TestCase("battle", "solo", 0.6, true)]
        [TestCase("prep", "solo", 120.0, false)]
        [TestCase("ended", "solo", 120.0, false)]
        public void WallVisible_MatchesWebConditions(string phase, string mode, double r, bool expected)
        {
            Assert.AreEqual(expected, ZoneMath.WallVisible(phase, mode, r));
        }

        [TestCase("battle", 100.0, 60.0, true)]
        [TestCase("battle", 100.0, 100.3, false)]
        [TestCase("battle", 100.0, 100.6, true)]
        [TestCase("battle", 100.0, 0.0, false)]
        [TestCase("battle", 100.0, 0.5, false)]
        [TestCase("prep", 100.0, 60.0, false)]
        public void RingVisible_NeedsNextZoneDifferentFromCurrent(string phase, double r, double nr, bool expected)
        {
            Assert.AreEqual(expected, ZoneMath.RingVisible(phase, r, nr));
        }

        // ------------------------------------------------------------------ toạ độ

        [Test]
        public void WebToUnity_FlipsXOnly()
        {
            Vector3 u = ZoneMath.WebToUnity(12.0, 3.0, -40.0);
            Assert.AreEqual(-12f, u.x, 1e-5f);
            Assert.AreEqual(3f, u.y, 1e-5f);
            Assert.AreEqual(-40f, u.z, 1e-5f);
        }

        [Test]
        public void RingPoint_WalksCounterClockwiseFromPlusX()
        {
            ZoneMath.RingPoint(0, 160, 10, 20, 50, out double x0, out double z0);
            Assert.AreEqual(60.0, x0, 1e-9);
            Assert.AreEqual(20.0, z0, 1e-9);
            ZoneMath.RingPoint(40, 160, 10, 20, 50, out double x1, out double z1);
            Assert.AreEqual(10.0, x1, 1e-9);
            Assert.AreEqual(70.0, z1, 1e-9);
            ZoneMath.RingPoint(80, 160, 10, 20, 50, out double x2, out double z2);
            Assert.AreEqual(-40.0, x2, 1e-9);
            Assert.AreEqual(20.0, z2, 1e-9);
        }

        [Test]
        public void RingKey_RoundsToOneDecimalLikeWeb()
        {
            Assert.AreEqual(ZoneMath.RingKey(1.04, 2.0, 3.0), ZoneMath.RingKey(1.0, 2.0, 3.0));
            Assert.AreNotEqual(ZoneMath.RingKey(1.2, 2.0, 3.0), ZoneMath.RingKey(1.0, 2.0, 3.0));
        }

        // ------------------------------------------------------------------ nội suy bán kính

        [Test]
        public void Smoother_FirstStepSnapsToTarget()
        {
            var s = new ZoneSmoother();
            Assert.IsFalse(s.Initialized);
            s.Step(5, -7, 300, 0.016);
            Assert.IsTrue(s.Initialized);
            Assert.AreEqual(300.0, s.R, 1e-9);
            Assert.AreEqual(5.0, s.X, 1e-9);
            Assert.AreEqual(-7.0, s.Z, 1e-9);
        }

        [Test]
        public void Smoother_ShrinkApproachesTargetMonotonicallyWithoutOvershoot()
        {
            var s = new ZoneSmoother();
            s.Step(0, 0, 100, 0.016);
            double prev = s.R;
            for (int i = 0; i < 200; i++)
            {
                s.Step(0, 0, 90, 0.016);
                Assert.LessOrEqual(s.R, prev + 1e-12);
                Assert.GreaterOrEqual(s.R, 90.0);
                prev = s.R;
            }
            Assert.AreEqual(90.0, s.R, 1e-6);
        }

        [Test]
        public void Smoother_IsFrameRateIndependent()
        {
            var a = new ZoneSmoother();
            var b = new ZoneSmoother();
            a.Step(0, 0, 100, 0.016);
            b.Step(0, 0, 100, 0.016);
            a.Step(0, 0, 80, 0.032);
            b.Step(0, 0, 80, 0.016);
            b.Step(0, 0, 80, 0.016);
            Assert.AreEqual(a.R, b.R, 1e-9);
            Assert.Less(a.R, 100.0);
            Assert.Greater(a.R, 80.0);
        }

        [Test]
        public void Smoother_BlendIsZeroWithoutTimeAndBelowOneWithTime()
        {
            Assert.AreEqual(0.0, ZoneSmoother.Blend(0.0));
            Assert.AreEqual(0.0, ZoneSmoother.Blend(-1.0));
            Assert.Greater(ZoneSmoother.Blend(0.016), 0.0);
            Assert.Less(ZoneSmoother.Blend(10.0), 1.0 + 1e-12);
            // Sau 0,25 s đi được ~95% khoảng cách.
            Assert.AreEqual(0.95, ZoneSmoother.Blend(0.25), 0.01);
        }

        [Test]
        public void Smoother_BigJumpSnapsInsteadOfSliding()
        {
            var s = new ZoneSmoother();
            s.Step(0, 0, 300, 0.016);
            s.Step(0, 0, 200, 0.016);
            Assert.AreEqual(200.0, s.R, 1e-9, "Lệch hơn SnapMeters thì đặt thẳng");
            s.Step(0, 0, 195, 0.016);
            Assert.Greater(s.R, 195.0);
            Assert.Less(s.R, 200.0);
        }

        [Test]
        public void Smoother_ResetForgetsPreviousZone()
        {
            var s = new ZoneSmoother();
            s.Step(0, 0, 100, 0.016);
            s.Reset();
            s.Step(0, 0, 98, 0.016);
            Assert.AreEqual(98.0, s.R, 1e-9);
        }

        // ------------------------------------------------------------------ mesh

        [Test]
        public void BuildWallMesh_IsOpenUnitCylinderFromZeroToOne()
        {
            Mesh m = Track(ZoneWallView.BuildWallMesh(ZoneMath.WallSegments));
            Assert.AreEqual((ZoneMath.WallSegments + 1) * 2, m.vertexCount);
            Assert.AreEqual(ZoneMath.WallSegments * 6, m.triangles.Length);
            Vector3[] v = m.vertices;
            Vector2[] uv = m.uv;
            for (int i = 0; i < v.Length; i++)
            {
                Assert.AreEqual(1f, new Vector2(v[i].x, v[i].z).magnitude, 1e-4f);
                Assert.IsTrue(Mathf.Approximately(v[i].y, 0f) || Mathf.Approximately(v[i].y, 1f));
                Assert.AreEqual(v[i].y, uv[i].y, 1e-6f, "uv.y là độ cao chuẩn hoá cho fadeTop trong shader");
            }
            Assert.AreEqual(0f, m.bounds.min.y, 1e-4f);
            Assert.AreEqual(1f, m.bounds.max.y, 1e-4f);
        }

        // ------------------------------------------------------------------ ZoneWallView.Step

        private ZoneWallView NewView()
        {
            var go = Track(new GameObject("ZoneWallViewTest"));
            return go.AddComponent<ZoneWallView>();
        }

        [Test]
        public void ShaderResources_AreFoundByName()
        {
            Assert.IsNotNull(Resources.Load<Shader>("TenTidesZoneWall"), "Thiếu TenTidesZoneWall trong Resources (bản build cần nó)");
            Assert.IsNotNull(Resources.Load<Shader>("TenTidesZoneLine"), "Thiếu TenTidesZoneLine trong Resources");
            Assert.IsNotNull(Shader.Find("TenTides/ZoneWall"));
            Assert.IsNotNull(Shader.Find("TenTides/ZoneLine"));
        }

        [Test]
        public void Step_SoloBattle_PlacesWallAtMirroredCenterWithRadiusScale()
        {
            ZoneWallView v = NewView();
            v.Step(State("battle", "solo", 40, -25, 150), 0.016, null);
            Assert.IsTrue(v.WallActive);
            Assert.IsFalse(v.RingActive, "nr = 0 thì không có vòng kế");
            Vector3 p = v.WallTransform.position;
            Assert.AreEqual(-40f, p.x, 1e-3f, "x web đảo dấu sang Unity");
            Assert.AreEqual(ZoneMath.WallBaseY, p.y, 1e-3f);
            Assert.AreEqual(-25f, p.z, 1e-3f);
            Vector3 s = v.WallTransform.localScale;
            Assert.AreEqual(150f, s.x, 1e-3f);
            Assert.AreEqual(ZoneMath.WallHeight, s.y, 1e-3f);
            Assert.AreEqual(150f, s.z, 1e-3f);
            Assert.IsNotNull(v.WallMaterial);
            Assert.AreEqual("TenTides/ZoneWall", v.WallMaterial.shader.name);
        }

        [Test]
        public void Step_HiddenInWarPrepAndHugeZone()
        {
            ZoneWallView v = NewView();
            v.Step(State("battle", "war", 0, 0, 2000), 0.016, null);
            Assert.IsFalse(v.WallActive, "chiến trường không vẽ tường");
            v.Step(State("prep", "solo", 0, 0, 200), 0.016, null);
            Assert.IsFalse(v.WallActive);
            v.Step(State("battle", "solo", 0, 0, 1500), 0.016, null);
            Assert.IsFalse(v.WallActive);
            v.Step(State("battle", "solo", 0, 0, 200), 0.016, null);
            Assert.IsTrue(v.WallActive);
            v.Step(null, 0.016, null);
            Assert.IsFalse(v.WallActive);
        }

        [Test]
        public void Step_ShrinkingWall_InterpolatesBetweenPackets()
        {
            ZoneWallView v = NewView();
            IslandState s = State("battle", "squad", 0, 0, 200);
            v.Step(s, 0.016, null);
            Assert.AreEqual(200f, v.WallTransform.localScale.x, 1e-3f);
            s.zone.r = 190;
            v.Step(s, 0.016, null);
            float mid = v.WallTransform.localScale.x;
            Assert.Less(mid, 200f);
            Assert.Greater(mid, 190f, "một khung chỉ đi một phần đường");
            for (int i = 0; i < 120; i++) v.Step(s, 0.016, null);
            Assert.AreEqual(190f, v.WallTransform.localScale.x, 0.01f);
        }

        [Test]
        public void Step_NextRing_HugsGroundWithLiftAndClampsSea()
        {
            ZoneWallView v = NewView();
            // Mặt đất cao 5 m ở x web > 0, dưới biển (−10 m) ở x web ≤ 0.
            Func<double, double, double> h = (x, z) => x > 0 ? 5.0 : -10.0;
            v.Step(State("battle", "solo", 0, 0, 200, nx: 20, nz: 30, nr: 80), 0.016, h);
            Assert.IsTrue(v.RingActive);
            Assert.AreEqual(ZoneMath.RingSegments, v.RingPointCount);
            // Điểm 0: web (100, 30) → Unity (−100, 5,6, 30).
            Vector3 p0 = v.GetRingPoint(0);
            Assert.AreEqual(-100f, p0.x, 1e-3f);
            Assert.AreEqual(5f + ZoneMath.RingLift, p0.y, 1e-3f);
            Assert.AreEqual(30f, p0.z, 1e-3f);
            // Điểm 80: web (−60, 30), dưới biển → kẹp về 0 + lift.
            Vector3 p80 = v.GetRingPoint(80);
            Assert.AreEqual(60f, p80.x, 1e-3f);
            Assert.AreEqual(ZoneMath.RingLift, p80.y, 1e-3f);
            // Mọi điểm cách tâm vòng kế đúng nr.
            for (int i = 0; i < v.RingPointCount; i += 7)
            {
                Vector3 p = v.GetRingPoint(i);
                Assert.AreEqual(80f, new Vector2(p.x - (-20f), p.z - 30f).magnitude, 1e-2f);
            }
        }

        [Test]
        public void Step_RingHidesWhenNextEqualsCurrentOrOutsideBattle()
        {
            ZoneWallView v = NewView();
            v.Step(State("battle", "solo", 0, 0, 100, nx: 0, nz: 0, nr: 100), 0.016, null);
            Assert.IsFalse(v.RingActive);
            v.Step(State("battle", "solo", 0, 0, 100, nx: 0, nz: 0, nr: 60), 0.016, null);
            Assert.IsTrue(v.RingActive);
            v.Step(State("prep", "solo", 0, 0, 100, nx: 0, nz: 0, nr: 60), 0.016, null);
            Assert.IsFalse(v.RingActive);
        }

        private T Track<T>(T o) where T : UnityEngine.Object
        {
            _created.Add(o);
            return o;
        }
    }
}
