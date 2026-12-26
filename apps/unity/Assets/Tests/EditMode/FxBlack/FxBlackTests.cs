using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using TenTides.Core.Fire;
using TenTides.Core.Weapons;
using TenTides.DestructionView;
using TenTides.FxDiagnostics;
using TenTides.FxGuards;
using TenTides.FxEditor;
using TenTides.Map;
using TenTides.VehiclesView;
using TenTides.VFX.Editor;
using TenTides.Weapons;
using TenTides.WreckSmoke;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TenTides.Tests.EditMode.FxBlack
{
    /// <summary>
    /// FX-BLACK-FIX (wave M, bug P0 #2): khối đen của đồ vặt MapVegetation (màu bị bình phương), tràn bộ đệm vòng GPU
    /// (ma trận cho camera không thấy lớp Default, vết xích đẩy cả mesh, trần hạt, hạt quá to), khói che trắng màn hình sát camera,
    /// generator bật lại premultiply, 3 quad lửa cũ trên viewmodel.
    /// </summary>
    public class FxBlackTests
    {
        private const BindingFlags Bf = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        private readonly List<Object> _created = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            for (int i = _created.Count - 1; i >= 0; i--) if (_created[i] != null) Object.DestroyImmediate(_created[i]);
            _created.Clear();
        }

        private T Track<T>(T o) where T : Object
        {
            _created.Add(o);
            return o;
        }

        // ------------------------------------------------------------------ A. đồ vặt không đen

        private static IEnumerable<KeyValuePair<Mesh, Material>> ClutterBatches(MapVegetation veg)
        {
            var list = (IList)typeof(MapVegetation).GetField("_batches", Bf).GetValue(veg);
            foreach (object b in list)
            {
                var mesh = (Mesh)b.GetType().GetField("Mesh", Bf).GetValue(b);
                var rp = (RenderParams)b.GetType().GetField("Params", Bf).GetValue(b);
                if (mesh != null && rp.material != null && mesh.name.StartsWith("Veg") && (mesh.name == "VegTire" || mesh.name == "VegJerrycan" || mesh.name == "VegAmmoBox"))
                {
                    yield return new KeyValuePair<Mesh, Material>(mesh, rp.material);
                }
            }
        }

        [TestCase("VegTire", "#1f1d1b")]
        [TestCase("VegJerrycan", "#6b4a2e")]
        [TestCase("VegAmmoBox", "#5c6240")]
        public void Clutter_MaterialColour_IsSrgbHexNotSquared(string meshName, string hex)
        {
            ColorUtility.TryParseHtmlString(hex, out Color want);
            using (LoadedMap loaded = MapLoader.Load("alamein", 1u))
            {
                int found = 0;
                foreach (KeyValuePair<Mesh, Material> kv in ClutterBatches(loaded.Vegetation))
                {
                    if (kv.Key.name != meshName) continue;
                    found++;
                    Color got = kv.Value.GetColor("_BaseColor");
                    // Unity tự đổi sRGB → tuyến tính khi gửi thuộc tính Color; truyền .linear thêm lần nữa làm lốp thành (0,0,0).
                    Assert.AreEqual(want.r, got.r, 0.004f, meshName + " r");
                    Assert.AreEqual(want.g, got.g, 0.004f, meshName + " g");
                    Assert.AreEqual(want.b, got.b, 0.004f, meshName + " b");
                    Assert.Greater(got.r + got.g + got.b, 0.2f, meshName + " không được đen");
                }

                Assert.Greater(found, 0, "Alamein có " + meshName);
            }
        }

        [Test]
        public void Clutter_BrightestFurnitureColour_StaysAbovePerceptibleLevel()
        {
            // Lốp là màu tối nhất (#1f1d1b ≈ 0,12 sRGB). Bình phương nó (0,0148) → ~0 sau chiếu sáng: ngưỡng nhìn thấy là > 0,08.
            using (LoadedMap loaded = MapLoader.Load("alamein", 1u))
            {
                foreach (KeyValuePair<Mesh, Material> kv in ClutterBatches(loaded.Vegetation))
                {
                    Color c = kv.Value.GetColor("_BaseColor");
                    Assert.Greater(Mathf.Max(c.r, Mathf.Max(c.g, c.b)), 0.08f, kv.Key.name);
                }
            }
        }

        [Test]
        public void ClutterMeshes_HaveUnitNormals_WhiteVertexColour_NoWind_AndFiniteBounds()
        {
            foreach (Mesh m in new[] { Track(VegetationMeshes.Tire()), Track(VegetationMeshes.Jerrycan()), Track(VegetationMeshes.AmmoBox()) })
            {
                Vector3[] n = m.normals;
                Color32[] c = m.colors32;
                Assert.AreEqual(m.vertexCount, n.Length, m.name + " thiếu pháp tuyến");
                Assert.AreEqual(m.vertexCount, c.Length, m.name + " thiếu màu đỉnh");
                for (int i = 0; i < n.Length; i++)
                {
                    Assert.AreEqual(1f, n[i].magnitude, 1e-3f, m.name + " pháp tuyến " + i);
                    Assert.AreEqual(255, c[i].r, m.name + " màu đỉnh phải trắng (nhân vào màu gốc)");
                    Assert.AreEqual(0, c[i].a, m.name + " đồ vặt không đung đưa theo gió");
                }

                Assert.IsFalse(float.IsNaN(m.bounds.size.x) || float.IsInfinity(m.bounds.size.x));
                Assert.Less(m.bounds.size.magnitude, 1.5f, m.name + " cỡ đồ vặt < 1,5 m");
            }
        }

        // ------------------------------------------------------------------ B. bộ đệm vòng: ma trận cây

        [Test]
        public void Vegetation_CameraSeesVegetation_FollowsCullingMask()
        {
            Camera seen = Track(new GameObject("seen")).AddComponent<Camera>();
            seen.cullingMask = ~0;
            Camera gun = Track(new GameObject("gun")).AddComponent<Camera>();
            gun.cullingMask = 1 << 7;
            Camera preview = Track(new GameObject("preview")).AddComponent<Camera>();
            preview.cameraType = CameraType.Preview;
            Assert.IsTrue(MapVegetation.CameraSeesVegetation(seen));
            Assert.IsFalse(MapVegetation.CameraSeesVegetation(gun), "ViewModelCamera chỉ thấy lớp súng");
            Assert.IsFalse(MapVegetation.CameraSeesVegetation(preview));
            Assert.IsFalse(MapVegetation.CameraSeesVegetation(null));
        }

        [Test]
        public void Vegetation_Submit_SkipsCameraWithoutDefaultLayer_AndSendsNoMatrices()
        {
            using (LoadedMap loaded = MapLoader.Load("frontier", 98765u))
            {
                MapVegetation veg = loaded.Vegetation;
                Camera main = Track(new GameObject("main")).AddComponent<Camera>();
                main.cullingMask = ~0;
                Camera gun = Track(new GameObject("gun")).AddComponent<Camera>();
                gun.cullingMask = 1 << 7;

                int submits = MapVegetation.SubmitCount;
                veg.Submit(main);
                Assert.AreEqual(submits + 1, MapVegetation.SubmitCount);
                int mainInstances = veg.InstancesLastCamera;
                Assert.Greater(mainInstances, 0, "camera chính nhận ma trận cây/đồ vặt");

                int skipped = MapVegetation.SkippedCameraCount;
                veg.Submit(gun);
                Assert.AreEqual(submits + 1, MapVegetation.SubmitCount, "camera súng không gọi RenderMeshInstanced");
                Assert.AreEqual(skipped + 1, MapVegetation.SkippedCameraCount);
                Assert.AreEqual(0, veg.InstancesLastCamera);
                Assert.AreEqual(0, veg.VisibleBatchesLastCamera);
            }
        }

        // ------------------------------------------------------------------ B. bộ đệm vòng: vết xích

        private TrackMarkRenderer NewTrackMarks() => Track(new GameObject("TM_Test")).AddComponent<TrackMarkRenderer>();

        [Test]
        public void TrackMarks_AddUploadsOnlyTheNewSlot_NotTheWholeMesh()
        {
            TrackMarkRenderer tm = NewTrackMarks();
            tm.Add(new Vector3(0f, 0f, 0f), new Vector3(1f, 0f, 0f), 0.4f, 100f, null);
            Assert.AreEqual(1, tm.VertexUploadCount, "một lần đẩy đỉnh cho đoạn mới");
            // 4 đỉnh × (12 B vị trí + 8 B UV) + 4 đỉnh × 4 B màu = 96 B; trước đây mỗi lần làm tươi đẩy cả 1024 đỉnh × 36 B = 36 864 B.
            Assert.LessOrEqual(tm.UploadedBytes, 128, "chỉ đẩy dải con");
            Assert.Less(tm.UploadedBytes, 36864 / 100);
        }

        [Test]
        public void TrackMarks_RefreshWithoutNewMarks_DoesNotRebuildVertices_AndStopsUploadingWhenExpired()
        {
            TrackMarkRenderer tm = NewTrackMarks();
            tm.Add(new Vector3(0f, 0f, 0f), new Vector3(1f, 0f, 0f), 0.4f, 100f, null);
            int vertexAfterAdd = tm.VertexUploadCount;
            for (float t = 100.3f; t < 129f; t += 0.3f) tm.Refresh(t);
            Assert.AreEqual(vertexAfterAdd, tm.VertexUploadCount, "không có vết mới thì không dựng lại đỉnh");
            Assert.Greater(tm.ColorUploadCount, 1, "độ mờ vẫn mờ dần");

            for (float t = 129f; t < 132f; t += 0.3f) tm.Refresh(t);
            int vertexAfterExpiry = tm.VertexUploadCount;
            int colorAfterExpiry = tm.ColorUploadCount;
            long bytes = tm.UploadedBytes;
            Assert.AreEqual(vertexAfterAdd + 1, vertexAfterExpiry, "hết hạn: thu nhỏ đỉnh đúng một lần");
            Assert.IsFalse(tm.Renderer.enabled);

            for (float t = 132f; t < 200f; t += 0.3f) tm.Refresh(t);
            Assert.AreEqual(vertexAfterExpiry, tm.VertexUploadCount, "đứng yên: 0 lần đẩy đỉnh");
            Assert.AreEqual(colorAfterExpiry, tm.ColorUploadCount, "đứng yên: 0 lần đẩy màu");
            Assert.AreEqual(bytes, tm.UploadedBytes, "đứng yên: 0 byte");
        }

        [Test]
        public void TrackMarks_MeshHasThreeStreamsAndStaysWithin256Marks()
        {
            TrackMarkRenderer tm = NewTrackMarks();
            tm.Add(Vector3.zero, Vector3.right, 0.4f, 1f, null);
            Mesh m = tm.Mesh;
            Assert.AreEqual(TrackMarkLedger.MaxMarks * 4, m.vertexCount);
            Assert.AreEqual(TrackMarkLedger.MaxMarks * 6, (int)m.GetIndexCount(0));
            Assert.AreEqual(3, m.vertexBufferCount, "vị trí / UV / màu 4 byte tách luồng để cập nhật từng dải");
            Assert.AreEqual(1000f, m.bounds.extents.x, 1500f);
        }

        // ------------------------------------------------------------------ B/D. hạt: trần, cỡ

        [Test]
        public void CombatFx_ParticleCaps_AreReducedAndSumBelow2600()
        {
            Assert.LessOrEqual(CombatFx.MaxColumn, 320, "Cfx_WreckColumn (đo 634/640 khi 5 xác cháy)");
            Assert.LessOrEqual(CombatFx.MaxSmoke, 384, "Cfx_Smoke (đo 306)");
            Assert.LessOrEqual(CombatFx.MaxDebris, 192, "Cfx_Debris mesh");
            Assert.LessOrEqual(CombatFx.TotalMaxParticles, 2600);
            Assert.LessOrEqual(SmokeFx.MaxDense, 300, "Smoke_Grenade (đo 418/420)");
            Assert.LessOrEqual(CombatFx.ColumnSoftCap, CombatFx.MaxColumn);
        }

        [Test]
        public void CombatFx_MaxParticleSize_NoSystemExceedsTwoViewports_RingNotForty()
        {
            var go = Track(new GameObject("CombatFx_TestHost"));
            var fx = go.AddComponent<CombatFx>();
            fx.Prewarm();
            ParticleSystem[] all = { fx.FlashPs, fx.FirePs, fx.SmokePs, fx.DustPs, fx.RingPs, fx.SparksPs, fx.DebrisPs, fx.WreckFirePs, fx.ColumnPs, fx.EmbersPs };
            foreach (ParticleSystem ps in all)
            {
                float max = ps.GetComponent<ParticleSystemRenderer>().maxParticleSize;
                Assert.LessOrEqual(max, 2f, ps.name + " maxParticleSize");
            }

            Assert.LessOrEqual(fx.RingPs.GetComponent<ParticleSystemRenderer>().maxParticleSize, 2f, "Cfx_GroundRing 40 → ≤ 2");
            Assert.LessOrEqual(fx.SmokePs.GetComponent<ParticleSystemRenderer>().maxParticleSize, 1f, "khói 4 → ≤ 1");
        }

        [Test]
        public void SmokeFx_Build_HasReducedCapsAndViewportSizeCap()
        {
            var fx = Track(new GameObject("SmokeFx_Test")).AddComponent<SmokeFx>();
            Assert.IsTrue(fx.EnsureBuilt());
            foreach (ParticleSystem ps in new[] { fx.Blast, fx.Dense, fx.Billow })
            {
                Assert.LessOrEqual(ps.GetComponent<ParticleSystemRenderer>().maxParticleSize, 1f, ps.name);
            }

            Assert.AreEqual(SmokeFx.MaxDense, fx.Dense.main.maxParticles);
        }

        [Test]
        public void CombatFx_CapSize_KeepsStartTimesCurvePeakUnder20Metres()
        {
            Assert.AreEqual(20f, CombatFx.CapSize(26f, 1f), 1e-4f, "vòng sóng đạn pháo 26 m → 20 m");
            Assert.AreEqual(20f / CombatFx.SmokePeak, CombatFx.CapSize(40f, CombatFx.SmokePeak), 1e-4f);
            Assert.AreEqual(3f, CombatFx.CapSize(3f, 1f), 1e-4f, "cỡ nhỏ giữ nguyên");
        }

        [Test]
        public void CombatFx_ShellExplosion_NoParticleAbove20MetresOverItsWholeLife()
        {
            var fx = Track(new GameObject("CombatFx_Shell")).AddComponent<CombatFx>();
            fx.Prewarm();
            Assert.IsTrue(fx.Explode(ExplosionKind.Shell, new Vector3(0f, 0f, 20f), 1.2f));
            float worst = 0f;
            ParticleSystem[] all = fx.GetComponentsInChildren<ParticleSystem>();
            for (int step = 0; step < 40; step++)
            {
                fx.Step(0.25f);
                foreach (ParticleSystem ps in all) ps.Simulate(0.25f, false, false, false);
                FxBudget.Report r = FxBudget.Snapshot();
                worst = Mathf.Max(worst, r.MaxSizeMeters);
                Assert.AreEqual(0, r.Oversized, $"khung {step}: hạt > 20 m ở {r.MaxSizeSystem}");
                Assert.AreEqual(0, r.NonFinite, "NaN/Inf");
            }

            Assert.Greater(worst, 3f, "phép đo có thấy hạt thật");
        }

        [Test]
        public void FxBudget_FlagsOversizedParticles_AndCountsBytesByStreams()
        {
            var go = Track(new GameObject("PS_Big"));
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var em = ps.emission;
            em.enabled = false;
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            var big = new ParticleSystem.Particle[1];
            big[0].startSize = 35f;
            big[0].startLifetime = 10f;
            big[0].remainingLifetime = 10f;
            big[0].startColor = Color.white;
            ps.SetParticles(big, 1);
            if (ps.particleCount == 0)
            {
                // Edit mode: hệ chưa mô phỏng thì Set/Emit chưa có hiệu lực tới lần Simulate đầu.
                ps.Simulate(0.001f, false, true, false);
                ps.SetParticles(big, 1);
            }

            Assert.AreEqual(1, ps.particleCount);
            FxBudget.Report r = FxBudget.Snapshot();
            Assert.GreaterOrEqual(r.Oversized, 1, "hạt 35 m phải bị cờ");
            Assert.GreaterOrEqual(r.MaxSizeMeters, 34f);
            Assert.AreEqual(24, FxBudget.StrideOf(null), "mặc định Position + Color + UV");
            Assert.AreEqual(12 + 12 + 16 + 4 + 8 + 8 + 4, FxBudget.StrideOf(new List<ParticleSystemVertexStream>
            {
                ParticleSystemVertexStream.Position, ParticleSystemVertexStream.Normal, ParticleSystemVertexStream.Tangent,
                ParticleSystemVertexStream.Color, ParticleSystemVertexStream.UV, ParticleSystemVertexStream.UV2, ParticleSystemVertexStream.AnimBlend,
            }));
        }

        [Test]
        public void FxRenderGuard_RejectsInvalidTracerInputs_AndPreservesOrdinaryValues()
        {
            FxRenderGuard.ResetCounters();

            Assert.IsTrue(FxRenderGuard.IsValidTracer(Vector3.zero, Vector3.forward * 120f, 850f, 0.04f, 1f,
                FxGuardSource.WeaponTracer, out float length));
            Assert.AreEqual(120f, length, 1e-3f);
            Assert.IsTrue(FxRenderGuard.IsValidTracerWidths(0.005f, 0.3f, FxGuardSource.WeaponTracer));

            Assert.IsFalse(FxRenderGuard.IsValidTracer(new Vector3(float.NaN, 0f, 0f), Vector3.forward, 850f, 0.04f, 1f,
                FxGuardSource.WeaponTracer, out _));
            Assert.IsFalse(FxRenderGuard.IsValidTracerWidths(float.NaN, 0.1f, FxGuardSource.WeaponTracer));
            Assert.IsFalse(FxRenderGuard.IsValidTracer(Vector3.zero, Vector3.forward * 10001f, 850f, 0.04f, 1f,
                FxGuardSource.AirTracer, out _));
            Assert.IsTrue(FxRenderGuard.IsValidNavalTracer(Vector3.zero, Vector3.forward, 150f, 1600f, 1f,
                out float navalSpeed, out float navalRange));
            Assert.AreEqual(150f, navalSpeed);
            Assert.AreEqual(1600f, navalRange);
            Assert.IsFalse(FxRenderGuard.IsValidNavalTracer(Vector3.zero, Vector3.zero, 150f, 1600f, 1f,
                out _, out _));
            Assert.AreEqual(2, FxRenderGuard.RejectedCount(FxGuardSource.WeaponTracer));
            Assert.AreEqual(1, FxRenderGuard.RejectedCount(FxGuardSource.AirTracer));
            Assert.AreEqual(1, FxRenderGuard.RejectedCount(FxGuardSource.NavalTracer));
        }

        [Test]
        public void FxRenderGuard_RejectsInvalidStretchEmissions_AndVegetationMatrices()
        {
            FxRenderGuard.ResetCounters();
            var psGo = Track(new GameObject("FxGuard_Stretch"));
            ParticleSystem ps = psGo.AddComponent<ParticleSystem>();
            ParticleSystemRenderer renderer = psGo.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.lengthScale = 1.5f;
            renderer.velocityScale = 0.025f;

            var emitParams = new ParticleSystem.EmitParams
            {
                position = Vector3.one,
                velocity = Vector3.right * 10f,
                startSize = 0.1f,
                startLifetime = 1f,
            };
            Assert.IsTrue(FxRenderGuard.IsValidStretchEmission(ps, renderer, emitParams));

            emitParams.velocity = Vector3.right * 1000f;
            Assert.IsFalse(FxRenderGuard.IsValidStretchEmission(ps, renderer, emitParams));
            emitParams.velocity = Vector3.right;
            emitParams.position = new Vector3(float.PositiveInfinity, 0f, 0f);
            Assert.IsFalse(FxRenderGuard.IsValidStretchEmission(ps, renderer, emitParams));
            emitParams.position = Vector3.one;
            emitParams.startLifetime = 61f;
            Assert.IsFalse(FxRenderGuard.IsValidStretchEmission(ps, renderer, emitParams));
            emitParams.startLifetime = 1f;
            emitParams.startSize = float.NaN;
            Assert.IsFalse(FxRenderGuard.IsValidStretchEmission(ps, renderer, emitParams));
            Assert.AreEqual(4, FxRenderGuard.RejectedCount(FxGuardSource.StretchParticle));

            var particle = new ParticleSystem.Particle
            {
                position = Vector3.one,
                velocity = Vector3.right * 10f,
                startSize = 0.1f,
                remainingLifetime = 1f,
                startColor = Color.white,
            };
            Assert.IsTrue(FxRenderGuard.IsValidStretchParticle(ps, renderer, particle));
            particle.velocity = Vector3.right * 1000f;
            Assert.IsFalse(FxRenderGuard.IsValidStretchParticle(ps, renderer, particle));
            Assert.AreEqual(5, FxRenderGuard.RejectedCount(FxGuardSource.StretchParticle));

            Assert.IsTrue(FxRenderGuard.IsValidVegetationMatrix(Matrix4x4.identity, Vector3.one));
            Matrix4x4 invalid = Matrix4x4.identity;
            invalid.m03 = 10001f;
            Assert.IsFalse(FxRenderGuard.IsValidVegetationMatrix(invalid, Vector3.one));
            invalid = Matrix4x4.identity;
            invalid.m00 = 251f;
            Assert.IsFalse(FxRenderGuard.IsValidVegetationMatrix(invalid, Vector3.one));
            invalid = Matrix4x4.identity;
            invalid.m00 = 60f;
            Assert.IsFalse(FxRenderGuard.IsValidVegetationMatrix(invalid, new Vector3(5f, 1f, 1f)));
            invalid = Matrix4x4.identity;
            invalid.m30 = 1f;
            Assert.IsFalse(FxRenderGuard.IsValidVegetationMatrix(invalid, Vector3.one));
            Assert.AreEqual(4, FxRenderGuard.RejectedCount(FxGuardSource.VegetationInstance));
        }

        [Test]
        public void FxRenderGuard_RejectsNonFiniteStretchColor_Direct()
        {
            FxRenderGuard.ResetCounters();
            Assert.IsTrue(FxRenderGuard.IsValidStretchColor(Color.white));
            Assert.IsFalse(FxRenderGuard.IsValidStretchColor(new Color(float.NaN, 1f, 1f, 1f)));
            Assert.IsFalse(FxRenderGuard.IsValidStretchColor(new Color(1f, float.PositiveInfinity, 1f, 1f)));
            Assert.AreEqual(2, FxRenderGuard.RejectedCount(FxGuardSource.StretchParticle));
        }

        [Test]
        public void FxRenderGuard_BoundsRecentRejectionHistory()
        {
            FxRenderGuard.ResetCounters();
            for (int i = 0; i < 40; i++)
            {
                FxRenderGuard.IsValidTracer(
                    new Vector3(float.NaN, 0f, 0f),
                    Vector3.forward,
                    850f,
                    0.04f,
                    1f,
                    FxGuardSource.WeaponTracer,
                    out _);
            }

            Assert.AreEqual(40, FxRenderGuard.RejectedCount(FxGuardSource.WeaponTracer));
            Assert.AreEqual(32, FxRenderGuard.RejectionHistoryCount);
            Assert.IsTrue(FxRenderGuard.TryGetRejectionHistory(0, out FxGuardRejection oldest));
            Assert.AreEqual(FxGuardSource.WeaponTracer, oldest.Source);
            Assert.GreaterOrEqual(oldest.RealtimeSeconds, 0f);
            Assert.IsFalse(FxRenderGuard.TryGetRejectionHistory(32, out _));
        }

        [Test]
        public void FxRingProbe_CountsRingBufferWarnings()
        {
            FxRingProbe p = FxRingProbe.Begin(1);
            _created.Add(p.gameObject);
            Debug.Log(FxBudget.RingBufferWarning + ". Consider using the -gfx-ring-buffer-size command line option to increase the size.");
            Assert.AreEqual(1, p.RingBufferWarnings);
            p.Sample();
            StringAssert.Contains("RINGBUFFER_WARNINGS=1", p.Summary());
            StringAssert.Contains("ringAt=[", p.Summary());
        }

        [Test]
        public void FxRingProbe_BoundsRingBufferWarningHistory()
        {
            FxRingProbe p = FxRingProbe.Begin(1);
            _created.Add(p.gameObject);

            for (int i = 0; i < 20; i++) Debug.Log(FxBudget.RingBufferWarning);

            Assert.AreEqual(20, p.RingBufferWarnings);
            Assert.AreEqual(16, p.RingBufferWarningHistory.Count);
            Assert.GreaterOrEqual(p.RingBufferWarningHistory[0].ElapsedSeconds, 0f);
            Assert.GreaterOrEqual(p.RingBufferWarningHistory[0].Frame, 0);
        }

        // ------------------------------------------------------------------ C. khói sát camera

        [TestCase("Assets/Materials/Fx/Resources/Mat_Fx_SmokeLit.mat")]
        [TestCase("Assets/Materials/Fx/Resources/CombatFx/Mat_Cfx_SmokeLit.mat")]
        public void BigSmokeMaterials_FadeOutWithin3MetresOfCamera(string path)
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            Assert.IsNotNull(m, path);
            Assert.AreEqual(1f, m.GetFloat("_CameraFadingEnabled"), path);
            Assert.IsTrue(m.IsKeywordEnabled("_FADING_ON"), path + " thiếu _FADING_ON");
            Assert.GreaterOrEqual(m.GetFloat("_CameraFarFadeDistance"), 2.5f, path + ": đầy alpha từ ≥ 2,5 m");
            Assert.LessOrEqual(m.GetFloat("_CameraFarFadeDistance"), 3.5f);
            Assert.GreaterOrEqual(m.GetFloat("_CameraNearFadeDistance"), 0.5f, path + ": trong 0,5 m hạt biến mất hẳn");
            Vector4 p = m.GetVector("_CameraFadeParams");
            Assert.AreEqual(m.GetFloat("_CameraNearFadeDistance"), p.x, 1e-3f);
            Assert.AreEqual(1f / (m.GetFloat("_CameraFarFadeDistance") - m.GetFloat("_CameraNearFadeDistance")), p.y, 1e-3f);
        }

        [Test]
        public void CameraFadeConstants_AgreeBetweenTheTwoGenerators()
        {
            Assert.AreEqual(SmokeLitGenerator.BigSmokeCameraNear, CombatFxGenerator.BigSmokeCameraNear);
            Assert.AreEqual(SmokeLitGenerator.BigSmokeCameraFar, CombatFxGenerator.BigSmokeCameraFar);
            Assert.GreaterOrEqual(SmokeLitGenerator.BigSmokeCameraFar, 2.5f);
        }

        // ------------------------------------------------------------------ E. generator, quad lửa cũ

        [Test]
        public void SmokeLitGenerator_SetupLitSmoke_TurnsPremultiplyAndPreserveSpecularOff()
        {
            var shader = Shader.Find("Universal Render Pipeline/Particles/Lit");
            Assert.IsNotNull(shader);
            var m = Track(new Material(shader));
            m.EnableKeyword("_ALPHAPREMULTIPLY_ON");
            m.EnableKeyword("_ALPHAMODULATE_ON");
            m.SetFloat("_BlendModePreserveSpecular", 1f);
            SmokeLitGenerator.SetupLitSmoke(m, null, null, SmokeLitGenerator.BigSmokeCameraNear, SmokeLitGenerator.BigSmokeCameraFar);
            Assert.IsFalse(m.IsKeywordEnabled("_ALPHAPREMULTIPLY_ON"), "sinh lại không được bật premultiply (ô vuông khói)");
            Assert.IsFalse(m.IsKeywordEnabled("_ALPHAMODULATE_ON"));
            Assert.AreEqual(0f, m.GetFloat("_BlendModePreserveSpecular"));
            Assert.AreEqual((float)UnityEngine.Rendering.BlendMode.SrcAlpha, m.GetFloat("_SrcBlend"));
            Assert.AreEqual((float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha, m.GetFloat("_DstBlend"));
            Assert.AreEqual(SmokeLitGenerator.BigSmokeCameraFar, m.GetFloat("_CameraFarFadeDistance"));
        }

        [Test]
        public void SmokeLitGenerator_DefaultOverload_KeepsSmallSmokeFade()
        {
            var shader = Shader.Find("Universal Render Pipeline/Particles/Lit");
            var m = Track(new Material(shader));
            SmokeLitGenerator.SetupLitSmoke(m, null, null);
            Assert.AreEqual(SmokeLitGenerator.SmallSmokeCameraNear, m.GetFloat("_CameraNearFadeDistance"));
            Assert.AreEqual(SmokeLitGenerator.SmallSmokeCameraFar, m.GetFloat("_CameraFarFadeDistance"));
        }

        [Test]
        public void WeaponViewModel_LegacyFlashQuads_AreNotBuiltOrShown()
        {
            var db = AssetDatabase.LoadAssetAtPath<WeaponDatabase>("Assets/Prefabs/Weapons/WeaponDatabase.asset");
            Assert.IsNotNull(db);
            Assert.IsFalse(WeaponViewModel.LegacyFlashQuads, "mặc định ẩn");
            var camGo = Track(new GameObject("TestCam"));
            var cam = camGo.AddComponent<Camera>();
            var vmGo = Track(new GameObject("TestVM"));
            var vm = vmGo.AddComponent<WeaponViewModel>();
            vm.Initialize(db, db.Tables, cam);
            var fs = new FireState();
            var stance = new FireStance { FirstPerson = true };
            WeaponDef def = db.Tables.Catalog.Weapons["akm"];
            double now = 5000.0;
            for (int shot = 0; shot < 5; shot++)
            {
                fs.Recoil.Fired++;
                now += 20.0;
                vm.UpdateViewModel(now, 0.016f, true, true, def, "", "", 30, fs, stance, Vector3.zero, 0f, 0f, 0.0, 0.0, 0f, false);
                int activeQuads = 0;
                foreach (MeshRenderer r in vmGo.GetComponentsInChildren<MeshRenderer>(false))
                {
                    if (r.name == "Star" || r.name == "TongueH" || r.name == "TongueV") activeQuads++;
                }

                Assert.AreEqual(0, activeQuads, "3 quad lửa cũ (Star/TongueH/TongueV) không được vẽ");
            }

            Assert.IsNotNull(vm.LegacyFlashRoot);
            Assert.AreEqual(0, vm.LegacyFlashRoot.childCount, "không dựng quad nào");
            Assert.IsFalse(vm.LegacyFlashRoot.gameObject.activeSelf);
        }
    }
}
