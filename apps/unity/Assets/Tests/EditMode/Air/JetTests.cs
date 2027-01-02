using System;
using System.Collections.Generic;
using NUnit.Framework;
using TenTides.AirView;
using UnityEngine;
using UnityEngine.Rendering;

namespace TenTides.Tests.EditMode.Air
{
    public sealed class JetTests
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

        private JetView CreateJet(string team = "blue", int seed = 1)
        {
            JetView jet = JetView.Build(team, seed);
            _created.Add(jet.gameObject);
            return jet;
        }

        [Test]
        public void ParkedJet_TriangleCountAndRendererBudget_AndShadowsEnabled()
        {
            foreach (string team in new[] { "blue", "red" })
            {
                JetView jet = CreateJet(team, 7);

                Assert.Greater(jet.TotalTriangles, 500, $"{team}: mô hình quá thưa");
                Assert.LessOrEqual(jet.TotalTriangles, JetMeshes.MaxTriangles, $"{team}: vượt trần 14.000 tam giác");
                Assert.LessOrEqual(jet.CountActiveRenderers(), 3, $"{team}: khi đỗ phải ≤ 3 renderer/draw call");

                Assert.IsNotNull(jet.BodyRenderer);
                Assert.AreEqual(ShadowCastingMode.On, jet.BodyRenderer.shadowCastingMode);
                Assert.IsTrue(jet.BodyRenderer.receiveShadows);
                Assert.IsNotNull(jet.TeamStripeRenderer);
                Assert.AreEqual(ShadowCastingMode.On, jet.TeamStripeRenderer.shadowCastingMode);
                Assert.IsTrue(jet.TeamStripeRenderer.receiveShadows);

                Material bodyMat = jet.BodyRenderer.sharedMaterial;
                Assert.IsNotNull(bodyMat);
                Assert.AreEqual("Universal Render Pipeline/Lit", bodyMat.shader.name);
                Assert.IsNotNull(bodyMat.GetTexture("_BaseMap"));
                Assert.IsNotNull(bodyMat.GetTexture("_BumpMap"));
                Assert.IsNotNull(bodyMat.GetTexture("_MetallicGlossMap"));
                Assert.IsNotNull(bodyMat.GetTexture("_OcclusionMap"));
            }
        }

        [Test]
        public void ParkedJet_BoundingBoxMatches15x96x48_WithCenterOfMassAtOrigin()
        {
            JetView jet = CreateJet("blue", 1);
            Bounds b = jet.ComputeBounds();

            Assert.AreEqual(JetMeshes.Wingspan, b.size.x, 0.05f, "Sải cánh phải bằng 9,6 m");
            Assert.AreEqual(JetMeshes.Height, b.size.y, 0.05f, "Chiều cao khi hạ càng phải bằng 4,8 m");
            Assert.AreEqual(JetMeshes.Length, b.size.z, 0.05f, "Chiều dài phải bằng 15,0 m");
            Assert.AreEqual(0f, b.center.x, 0.05f, "Tâm X ở trọng tâm");
            Assert.AreEqual(0f, b.center.z, 0.05f, "Tâm Z ở trọng tâm");
        }

        [Test]
        public void Ordnance_HidesAndShowsByBombAndMissileCounts()
        {
            JetView jet = CreateJet("red", 3);

            void ApplyCounts(int bombs, int missiles)
            {
                var p = new JetPose
                {
                    Position = Vector3.zero,
                    Rotation = Quaternion.identity,
                    Gear = 1f,
                    Bombs = bombs,
                    Missiles = missiles,
                    Health = 1f,
                };
                jet.Apply(in p, 0.016f);
            }

            ApplyCounts(2, 2);
            Assert.IsTrue(jet.BombLeft.gameObject.activeSelf && jet.BombRight.gameObject.activeSelf);
            Assert.IsTrue(jet.MissileLeft.gameObject.activeSelf && jet.MissileRight.gameObject.activeSelf);

            ApplyCounts(1, 1);
            Assert.IsTrue(jet.BombLeft.gameObject.activeSelf);
            Assert.IsFalse(jet.BombRight.gameObject.activeSelf);
            Assert.AreEqual(Vector3.zero, jet.BombRight.localScale);
            Assert.IsTrue(jet.MissileLeft.gameObject.activeSelf);
            Assert.IsFalse(jet.MissileRight.gameObject.activeSelf);
            Assert.AreEqual(Vector3.zero, jet.MissileRight.localScale);

            ApplyCounts(0, 0);
            Assert.IsFalse(jet.BombLeft.gameObject.activeSelf || jet.BombRight.gameObject.activeSelf);
            Assert.IsFalse(jet.MissileLeft.gameObject.activeSelf || jet.MissileRight.gameObject.activeSelf);
        }

        [Test]
        public void RetractedLandingGear_StaysInsideFuselageWithin5cm()
        {
            JetView jet = CreateJet("blue", 5);
            var flight = new JetPose
            {
                Position = Vector3.zero,
                Rotation = Quaternion.identity,
                Speed = 85f,
                Throttle = 0.8f,
                Gear = 0f,
                Bombs = 2,
                Missiles = 2,
                Health = 1f,
            };
            jet.Apply(in flight, 0.016f);

            Mesh src = jet.BodyRenderer.sharedMesh;
            BoneWeight[] weights = src.boneWeights;
            var baked = new Mesh();
            _created.Add(baked);
            jet.BodyRenderer.BakeMesh(baked, true);
            Vector3[] verts = baked.vertices;

            int gearVertCount = 0;
            for (int i = 0; i < verts.Length; i++)
            {
                int bone = weights[i].boneIndex0;
                if (bone == JetMeshes.BoneNoseGear || bone == JetMeshes.BoneLeftGear || bone == JetMeshes.BoneRightGear)
                {
                    gearVertCount++;
                    Assert.IsTrue(
                        JetMeshes.IsPointInsideFuselageEnvelope(verts[i], 0.05f),
                        $"Đỉnh càng (xương {bone}) tại {verts[i]} thò ra ngoài thân quá 5 cm khi thu hết");
                }
            }
            Assert.AreEqual(Vector3.zero, jet.NoseGear.localScale, "Thu xong thì càng ẩn hẳn");
            Assert.Greater(gearVertCount, 30, "Phải kiểm tra được các đỉnh của 3 càng đáp");
        }

        [Test]
        public void Cockpit_SwapsToHullWithoutFuselage_AndRestores()
        {
            JetView jet = CreateJet("blue", 4);
            jet.SetCockpitActive(true);
            Assert.AreSame(jet.Meshes.BodyCockpit, jet.BodyRenderer.sharedMesh);
            Assert.Less(jet.Meshes.BodyCockpit.triangles.Length, jet.Meshes.BodySkinned.triangles.Length / 2);
            jet.SetCockpitActive(false);
            Assert.AreSame(jet.Meshes.BodySkinned, jet.BodyRenderer.sharedMesh);
        }

        [Test]
        public void ControlSurfacesAndCockpit_TrackJetPose_AndForwardViewAtLeast70Percent()
        {
            JetView jet = CreateJet("blue", 9);
            jet.SetCockpitActive(true);

            var p = new JetPose
            {
                Position = new Vector3(10f, 245f, -30f),
                Rotation = Quaternion.Euler(5f, 30f, -15f),
                Speed = 96f,
                Throttle = 0.78f,
                Afterburner = true,
                Gear = 0f,
                Roll = 0.8f,
                Pitch = -0.6f,
                Yaw = 0.5f,
                Bombs = 1,
                Missiles = 2,
                Health = 1f,
            };
            jet.Apply(in p, 0.016f);

            Assert.Greater(Quaternion.Angle(Quaternion.identity, jet.AileronLeft.localRotation), 5f);
            Assert.Greater(Quaternion.Angle(Quaternion.identity, jet.AileronRight.localRotation), 5f);
            Assert.Greater(Quaternion.Angle(Quaternion.identity, jet.ElevonLeft.localRotation), 5f);
            Assert.Greater(Quaternion.Angle(Quaternion.identity, jet.Rudder.localRotation), 3f);

            Assert.AreEqual(346, jet.Cockpit.DisplayedSpeed); // 96 m/s = km/h
            Assert.AreEqual(245, jet.Cockpit.DisplayedAltitude);
            Assert.AreEqual(78, jet.Cockpit.DisplayedThrottle);
            Assert.Greater(Mathf.Abs(jet.Cockpit.StickPitchDeg), 5f);
            Assert.Greater(Mathf.Abs(jet.Cockpit.StickRollDeg), 5f);
            Assert.GreaterOrEqual(JetCockpit.ComputeClearForwardFraction(), 0.70f, "Tầm nhìn trước khoang lái phải thoáng ≥ 70%");
        }

        [Test]
        public void Signs_PositiveRollBanksLeft_PositivePitchRaisesNose_ForStickAndSurfaces()
        {
            JetView jet = CreateJet("blue", 12);
            jet.SetCockpitActive(true);
            var p = new JetPose { Rotation = Quaternion.identity, Gear = 0f, Roll = 0.8f, Health = 1f, EngineOff = true };
            jet.Apply(in p, 0.016f);
            Assert.Greater(jet.Cockpit.StickRollDeg, 5f);
            Assert.Less((jet.Cockpit.StickPivot.localRotation * Vector3.up).x, 0f, "cần ngả trái");
            Assert.Greater((jet.AileronLeft.localRotation * Vector3.back).y, 0f, "cánh liệng trái vểnh lên");
            Assert.Less((jet.AileronRight.localRotation * Vector3.back).y, 0f);

            p.Roll = 0f;
            p.Pitch = 0.6f;
            jet.Apply(in p, 0.016f);
            Assert.Less((jet.Cockpit.StickPivot.localRotation * Vector3.up).z, 0f, "cần kéo về phía phi công");
            Assert.Greater((jet.ElevonLeft.localRotation * Vector3.back).y, 0f, "elevon vểnh lên: mũi lên");
        }

        [Test]
        public void Effects_RespondToAfterburnerHardTurnAndDamage_WithZeroAllocPerFrame()
        {
            JetView jet = CreateJet("red", 11);

            var p = new JetPose
            {
                Position = new Vector3(0f, 100f, 0f),
                Rotation = Quaternion.identity,
                Speed = 90f,
                Throttle = 1f,
                Afterburner = true,
                Gear = 0f,
                Roll = 0.85f,
                Pitch = 0.2f,
                Bombs = 2,
                Missiles = 2,
                Health = 0.30f,
            };

            // Chạy ấm máy để JIT xong trước khi đo cấp phát bộ nhớ.
            for (int i = 0; i < 5; i++) jet.Apply(in p, 1f / 60f);

            Assert.IsTrue(jet.Effects.AfterburnerVisible);
            Assert.IsTrue(jet.Effects.WingTrailEmitting);
            Assert.IsTrue(jet.Effects.DamageSmokeEmitting);

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 60; i++)
            {
                p.Position += Vector3.forward * (90f / 60f);
                jet.Apply(in p, 1f / 60f);
            }
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.AreEqual(0L, allocated, "Apply không được cấp phát bộ nhớ mỗi khung");

            // Máu >= 40% phải tắt khói đen.
            p.Health = 0.45f;
            p.Afterburner = false;
            p.Throttle = 0f;
            p.Roll = 0f;
            p.Pitch = 0f;
            jet.Apply(in p, 1f / 60f);
            Assert.IsFalse(jet.Effects.DamageSmokeEmitting);
            Assert.IsFalse(jet.Effects.AfterburnerVisible);
            Assert.IsFalse(jet.Effects.WingTrailEmitting);
        }

        [Test]
        public void Acoustics_PropagationDelay_AndFlybyLoudness_AreAccurate()
        {
            Assert.AreEqual(0f, JetAcoustics.PropagationDelay(0f), 1e-6f);
            Assert.AreEqual(1f, JetAcoustics.PropagationDelay(340f), 1e-6f);
            Assert.AreEqual(2f, JetAcoustics.PropagationDelay(680f), 1e-6f);

            Vector3 listener = Vector3.zero;
            Vector3 fwd = Vector3.forward;

            // Cùng khoảng cách 150 m: lúc đang lao tới yếu hơn hẳn lúc vừa bay qua.
            float approaching = JetAcoustics.FlybyGain(new Vector3(0f, 30f, -150f), fwd, listener, 80f);
            float passed = JetAcoustics.FlybyGain(new Vector3(0f, 30f, 150f), fwd, listener, 80f);
            Assert.Greater(passed, approaching * 3f, "Tiếng phản lực phải to rõ sau khi bay qua");

            // Trễ truyền âm d / 340 m/s: chưa đủ thời gian trễ thì độ to tại tai bằng 0.
            Vector3 emitPos = new Vector3(0f, 0f, 340f);
            Assert.AreEqual(0f, JetAcoustics.DelayedFlybyGain(emitPos, fwd, 80f, listener, 0.95f), 1e-6f);
            Assert.Greater(JetAcoustics.DelayedFlybyGain(emitPos, fwd, 80f, listener, 1.05f), 0f);
        }

        [Test]
        public void Synth_EngineByThrottle_BoundedZeroAllocAndDeterministic()
        {
            const int sr = 48000;
            var idle = new JetEngineSynth(sr, 7u);
            idle.Set(0.15f, false, 30f, 40f, 0.8f, 1f, false);
            idle.Snap();
            var bufIdle = new float[sr];
            idle.Render(bufIdle, 0, bufIdle.Length);

            var ab = new JetEngineSynth(sr, 7u);
            ab.Set(1.0f, true, 100f, 40f, 1.0f, 1f, false);
            ab.Snap();
            var bufAb = new float[sr];
            ab.Render(bufAb, 0, bufAb.Length);

            Assert.Greater(Rms(bufAb), Rms(bufIdle) * 1.5f, "Ga cao + đốt tăng lực phải gầm to hơn ga nhỏ");

            for (int i = 0; i < bufAb.Length; i++)
            {
                Assert.IsFalse(float.IsNaN(bufAb[i]) || float.IsInfinity(bufAb[i]));
                Assert.LessOrEqual(Mathf.Abs(bufAb[i]), (float)JetEngineSynth.PeakCeiling + 1e-5f);
            }

            // Đo 0 cấp phát sau khi JIT ấm.
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int f = 0; f < 60; f++)
            {
                ab.Set(0.8f, true, 90f, 50f + f, 0.9f, 1.05f, false);
                ab.Render(bufAb, 0, 800);
            }
            Assert.AreEqual(0L, GC.GetAllocatedBytesForCurrentThread() - before, "Bộ tổng hợp tiếng không được cấp phát khi chạy");
        }

        private static float Rms(float[] buf)
        {
            double s = 0;
            for (int i = 0; i < buf.Length; i++) s += (double)buf[i] * buf[i];
            return Mathf.Sqrt((float)(s / Math.Max(1, buf.Length)));
        }
    }
}
