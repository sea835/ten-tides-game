using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using TenTides.AtmosphereView;
using TenTides.Bench;
using TenTides.CommsView;
using TenTides.Core.Comms;
using TenTides.Map;
using TenTides.Net.Schema;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.TestTools.Constraints;
using Is = UnityEngine.TestTools.Constraints.Is;
using Object = UnityEngine.Object;

namespace TenTides.Tests.PerfGfx
{
    /// <summary>
    /// Việc PERF-GFX (wave L): GC 0 cho các hàm đã sửa, sương trong ở cự li gần, màu hoàng hôn bớt đục, tham số bóng/hậu kỳ theo
    /// mức chất lượng, làm nóng shader khi màn tải còn che, máy đo trong trận. Đếm cấp phát bằng Is.Not.AllocatingGCMemory
    /// (Recorder "GC.Alloc"): GC.GetAllocatedBytesForCurrentThread luôn trả 0 trên Mono của Unity nên không đo được gì.
    /// </summary>
    public sealed class PerfGfxTests
    {
        private static string AssetsDir => Application.dataPath;

        // ------------------------------------------------------------------ sương

        private static FogSettings FogAt(double clock, string weather, out AtmosphereSnapshot s)
        {
            s = AtmosphereMath.Compute(clock, weather, "temperate");
            return AtmosphereFog.Build(in s, s.Weather, 0f);
        }

        [Test]
        public void Fog_ClearDay_SeesAtLeast150Meters()
        {
            foreach (double clock in new[] { 0.3, 0.42, 0.6, 0.79 })
            {
                FogSettings f = FogAt(clock, "sunny", out _);
                Vector3 eye = new Vector3(0f, f.BaseHeight + 1.7f, 0f);
                float at150 = AtmosphereFog.Amount(in f, eye, eye + Vector3.forward * AtmosphereFog.ClearVisibilityMeters);
                Assert.That(at150, Is.LessThanOrEqualTo(AtmosphereFog.ClearVisibilityOpacity), $"clock {clock}: sương ở 150 m");
                Assert.That(AtmosphereFog.Amount(in f, eye, eye + Vector3.forward * 80f), Is.LessThan(0.15f), $"clock {clock}: 80 m gần như trong");
            }
        }

        [Test]
        public void Fog_KeepsDistantAtmosphere()
        {
            FogSettings f = FogAt(0.45, "sunny", out AtmosphereSnapshot s);
            Vector3 cam = new Vector3(0f, f.BaseHeight, 0f);
            float atFar = AtmosphereFog.Amount(in f, cam, cam + Vector3.forward * s.FogFar);
            Assert.That(atFar, Is.EqualTo(1f - Mathf.Exp(-AtmosphereFog.OpticalDepthAtFogFar)).Within(0.01f), "tầm sương web giữ ≈ 93 %");
            Assert.That(AtmosphereFog.Amount(in f, cam, cam + Vector3.forward * 240f), Is.GreaterThan(0.6f), "xa vẫn có không khí");
            Assert.That(AtmosphereFog.Amount(in f, cam, cam + Vector3.forward * f.CameraFar), Is.GreaterThan(0.97f), "mặt phẳng xa chìm");
        }

        [Test]
        public void Fog_CurveFlattensInFogAndRain_AndShapeIsUnitAtSpan()
        {
            FogSettings clear = FogAt(0.45, "sunny", out _);
            FogSettings fog = FogAt(0.45, "fog", out _);
            FogSettings rain = FogAt(0.45, "rain", out _);
            Assert.That(clear.DistanceCurve, Is.EqualTo(AtmosphereFog.ClearDistanceCurve).Within(1e-4f));
            Assert.That(fog.DistanceCurve, Is.LessThan(clear.DistanceCurve * 0.5f), "sương dày gần tuyến tính");
            Assert.That(rain.DistanceCurve, Is.LessThan(clear.DistanceCurve));
            Assert.That(AtmosphereFog.DistanceShape(1f / clear.InvSpan, clear.InvSpan, clear.DistanceCurve), Is.EqualTo(1f).Within(1e-4f));
            Assert.That(AtmosphereFog.DistanceShape(50f, 0f, 1.2f), Is.EqualTo(1f), "chưa có quãng thì tuyến tính");
            Assert.That(AtmosphereFog.DistanceShape(50f, 0.01f, 0f), Is.EqualTo(1f));
        }

        [Test]
        public void Fog_PushGlobals_SetsCurveParams_AndHlslMatches()
        {
            FogSettings f = FogAt(0.45, "sunny", out _);
            AtmosphereFog.PushGlobals(in f, true);
            Vector4 p2 = Shader.GetGlobalVector("_TT_FogParams2");
            Assert.That(p2.x, Is.EqualTo(f.InvSpan).Within(1e-6f));
            Assert.That(p2.y, Is.EqualTo(f.DistanceCurve).Within(1e-6f));
            string hlsl = File.ReadAllText(Path.Combine(AssetsDir, "Shaders/Sky/TenTidesFog.hlsl"));
            StringAssert.Contains("float4 _TT_FogParams2;", hlsl);
            StringAssert.Contains("(ground + haze) * TT_FogDistanceShape(len)", hlsl, "HLSL phải nhân cùng hệ số như C#");
        }

        [Test]
        public void Fog_DuskColorIsLessSaturated_DayUntouched_NightNeutralized()
        {
            FogSettings dusk = FogAt(0.79, "sunny", out AtmosphereSnapshot sd);
            Assert.That(Chroma(dusk.FogColor), Is.LessThan(Chroma(sd.FogColor) * 0.75f), "sương hoàng hôn bớt cam đục");
            Assert.That(Lum(dusk.FogColor), Is.EqualTo(Lum(sd.FogColor)).Within(0.02f), "giữ độ sáng");
            FogSettings noon = FogAt(0.45, "sunny", out AtmosphereSnapshot sn);
            Assert.That(noon.FogColor, Is.EqualTo(sn.FogColor));
            FogSettings night = FogAt(0.92, "sunny", out AtmosphereSnapshot sx);
            // Wave M vis-wet-terrain: sương đêm nay được NightTone kéo về xám (đêm xanh lam bóng như ngập), giữ độ sáng.
            Assert.That(Chroma(night.FogColor), Is.LessThan(Chroma(sx.FogColor) * 0.6f), "sương đêm bớt xanh lam");
            Assert.That(Lum(night.FogColor), Is.EqualTo(Lum(sx.FogColor)).Within(0.02f), "đêm giữ độ sáng");
        }

        [Test]
        public void AmbientProbe_DuskHorizonIsNeutralized()
        {
            AtmosphereSnapshot s = AtmosphereMath.Compute(0.79, "sunny", "temperate");
            SphericalHarmonicsL2 sh = AtmosphereProbe.BuildAmbientProbe(in s, AtmosphereMath.AmbientGain);
            var dirs = new[] { new Vector3(1f, 0.1f, 0f).normalized };
            var outCol = new Color[1];
            sh.Evaluate(dirs, outCol);
            Color raw = s.Horizon;
            float rawRatio = raw.r / Mathf.Max(1e-4f, raw.b);
            float ratio = outCol[0].r / Mathf.Max(1e-4f, outCol[0].b);
            Assert.That(ratio, Is.LessThan(rawRatio), "ánh trời ngang lúc hoàng hôn bớt đỏ so với màu chân trời web");
            Assert.That(outCol[0].r, Is.GreaterThan(outCol[0].b), "vẫn ấm");
        }

        private static float Lum(Color c) => 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;

        [Test]
        public void SkyPaint_DuskSunStaysWarmNotRed()
        {
            AtmosphereSnapshot dusk = AtmosphereMath.Compute(0.79, "sunny", "temperate");
            SkyPaint p = SkyPaintMath.Compute(in dusk);
            float gr = p.SunColor.g / Mathf.Max(1e-4f, p.SunColor.r);
            Assert.That(gr, Is.GreaterThanOrEqualTo(0.36f), "nắng chiều ≈ 2200–2500 K, không đỏ thuần");
            Assert.That(gr, Is.LessThan(dusk.SunColor.g / dusk.SunColor.r), "vẫn đậm hơn màu nắng web");
        }
        private static float Chroma(Color c) => Mathf.Max(c.r, Mathf.Max(c.g, c.b)) - Mathf.Min(c.r, Mathf.Min(c.g, c.b));

        // ------------------------------------------------------------------ GC 0 cho hàm đã sửa

        private static IslandState State(int players)
        {
            var s = new IslandState { phase = "battle", battleMode = "war" };
            for (int i = 0; i < players; i++)
            {
                var kit = new KitState { primary1 = "m416", active = "primary1" };
                s.players.Add("p" + i, new PlayerState { name = "p" + i, x = i, z = -i, alive = true, team = i % 2 == 0 ? "blue" : "red", kit = kit });
            }
            return s;
        }

        [Test]
        public void Gc_BuildReplayPlayers_ReusesEntries()
        {
            IslandState s = State(31);
            var dest = new List<ReplayPlayer>();
            CommsUtils.BuildReplayPlayers(s, dest);
            Assert.That(dest.Count, Is.EqualTo(31));
            ReplayPlayer first = dest[0];
            TestDelegate build = () => CommsUtils.BuildReplayPlayers(s, dest);
            build();
            Assert.That(build, Is.Not.AllocatingGCMemory());
            Assert.That(dest[0], Is.SameAs(first), "dùng lại đối tượng cũ");
            Assert.That(dest[5].X, Is.EqualTo(5.0));
            s.players.Remove("p30");
            CommsUtils.BuildReplayPlayers(s, dest);
            Assert.That(dest.Count, Is.EqualTo(30), "người rời phòng bị bỏ khỏi danh sách");
        }

        [Test]
        public void Gc_CommsWorldStepMarkers_NoClosurePerFrame()
        {
            var go = new GameObject("CommsWorldTest");
            try
            {
                CommsWorld w = go.AddComponent<CommsWorld>();
                IslandState s = State(4);
                var dest = new List<PingMarkerHudItem>();
                // Gọi trước một lần cùng delegate: lần chạy đầu của một lambda trên Mono cấp phát 1 lần (JIT), không phải của hàm.
                TestDelegate step = () => w.StepMarkers(s, "p0", null, 1920f, 1080f, Vector3.zero, 1016.0, dest);
                step();
                Assert.That(step, Is.Not.AllocatingGCMemory());
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        // ------------------------------------------------------------------ máy đo trong trận

        [Test]
        public void LivePerfProbe_SummarizesPercentilesHitchesAndGc()
        {
            const int n = 100;
            var ms = new float[n];
            var gc = new long[n];
            var main = new float[n];
            var at = new float[n];
            for (int i = 0; i < n; i++)
            {
                ms[i] = 5f;
                gc[i] = 1024;
                main[i] = 4f;
                at[i] = i * 0.005f;
            }
            ms[40] = 120f;
            ms[41] = 60f;
            string r = LivePerfProbe.Summarize(ms, gc, main, at, n);
            StringAssert.Contains("gcKB/frame=1.00", r);
            StringAssert.Contains("worstMs=120.0@0.20s", r);
            StringAssert.Contains("over50ms=2", r);
            StringAssert.Contains("p50=5.00", r);
            Assert.That(LivePerfProbe.Percentile(new[] { 1f, 2f, 3f, 4f }, 0.95f), Is.EqualTo(3f));
            Assert.That(LivePerfProbe.Percentile(Array.Empty<float>(), 0.5f), Is.EqualTo(0f));
        }

        // ------------------------------------------------------------------ làm nóng shader

        [Test]
        public void Prewarm_LibraryCoversRuntimeMaterialsAndShaders()
        {
            var lib = AssetDatabase.LoadAssetAtPath<MapArtLibrary>("Assets/Settings/MapArtLibrary.asset");
            Assert.That(lib, Is.Not.Null);
            Material[] mats = lib.prewarm ?? Array.Empty<Material>();
            Assert.That(mats.Length, Is.GreaterThanOrEqualTo(40), "đủ vật liệu lính/súng/hiệu ứng");
            Assert.That(mats.All(m => m != null && m.shader != null && m.shader.isSupported), "không có slot null/shader hỏng");
            var shaders = new HashSet<string>(mats.Select(m => m.shader.name));
            foreach (string need in new[] { "Universal Render Pipeline/Lit", "Universal Render Pipeline/Particles/Unlit", "Shader Graphs/glTF-pbrMetallicRoughness" })
            {
                Assert.That(shaders, Does.Contain(need), need);
            }
            foreach (string folder in new[] { "Assets/Materials/Soldier", "Assets/Materials/Guns", "Assets/Materials/Fx" })
            {
                foreach (string guid in AssetDatabase.FindAssets("t:Material", new[] { folder }))
                {
                    string p = AssetDatabase.GUIDToAssetPath(guid);
                    if (Path.GetDirectoryName(p).Replace('\\', '/') != folder) continue;
                    var m = AssetDatabase.LoadAssetAtPath<Material>(p);
                    Assert.That(mats, Does.Contain(m), "thiếu trong danh sách làm nóng: " + p);
                }
            }
        }

        [Test]
        public void Prewarm_RunsSweepAndGallery_ThenCleansUp()
        {
            LoadedMap map = MapLoader.Load("frontier", 1, null);
            var camGo = new GameObject("PrewarmTestMain");
            try
            {
                Camera main = camGo.AddComponent<Camera>();
                List<Vector3> pts = MapPrewarm.SweepPoints(map);
                Assert.That(pts.Count, Is.EqualTo(3), "căn cứ xanh, đỏ, tâm");
                foreach (Vector3 p in pts)
                {
                    float ground = map.Terrain.SampleHeight(p) + map.Terrain.transform.position.y;
                    Assert.That(p.y - ground, Is.EqualTo(1.7f).Within(0.05f));
                }
                var lib = AssetDatabase.LoadAssetAtPath<MapArtLibrary>("Assets/Settings/MapArtLibrary.asset");
                IEnumerator it = MapPrewarm.Run(map, main, lib.prewarm);
                int steps = 0;
                while (it.MoveNext() && steps < 100) steps++;
                Assert.That(MapPrewarm.LastRenders, Is.EqualTo(pts.Count * MapPrewarm.Directions));
                // Wave M perf-gc2: bàn mẫu có thêm vật liệu tạm của shader giữa trận (MapPrewarm.BuildExtraMaterials), nên cộng LastExtraMaterials.
                Assert.That(MapPrewarm.LastGallery, Is.EqualTo(lib.prewarm.Count(m => m != null) + MapPrewarm.LastExtraMaterials));
                Assert.That(steps, Is.EqualTo(MapPrewarm.LastRenders + MapPrewarm.SettleFrames + 1), "mỗi bước một khung");
                Assert.That(GameObject.Find("MapPrewarmCamera"), Is.Null, "dọn camera tạm");
                Assert.That(GameObject.Find("MapPrewarmGallery"), Is.Null, "dọn bàn mẫu");
            }
            finally
            {
                Object.DestroyImmediate(camGo);
                map.Dispose();
            }
        }

        // ------------------------------------------------------------------ tham số theo mức chất lượng

        private static UniversalRenderPipelineAsset Rp(string name) =>
            AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>("Assets/Settings/" + name + ".asset");

        [Test]
        public void Quality_ShadowParamsInRange()
        {
            var cases = new[]
            {
                (asset: "PC_RPAsset", minDist: 100f, maxDist: 180f, minRes: 2048, cascades: 4),
                (asset: "Medium_RPAsset", minDist: 60f, maxDist: 120f, minRes: 2048, cascades: 3),
                (asset: "Mobile_RPAsset", minDist: 30f, maxDist: 70f, minRes: 1024, cascades: 1),
            };
            foreach (var c in cases)
            {
                UniversalRenderPipelineAsset a = Rp(c.asset);
                Assert.That(a, Is.Not.Null, c.asset);
                Assert.That(a.shadowDistance, Is.InRange(c.minDist, c.maxDist), c.asset + " khoảng bóng");
                Assert.That(a.mainLightShadowmapResolution, Is.GreaterThanOrEqualTo(c.minRes), c.asset + " độ phân giải bóng");
                Assert.That(a.shadowCascadeCount, Is.EqualTo(c.cascades), c.asset + " số cascade");
                Assert.That(a.shadowDepthBias, Is.InRange(0.2f, 1.5f), c.asset + " depth bias (acne / peter-panning)");
                Assert.That(a.shadowNormalBias, Is.InRange(0.3f, 1.5f), c.asset + " normal bias");
                Assert.That(a.supportsHDR, Is.True, c.asset + " HDR cho tonemap");
            }
            Assert.That(Rp("Mobile_RPAsset").renderScale, Is.LessThanOrEqualTo(1f), "mức Thấp không đắt hơn");
        }

        [Test]
        public void Quality_SsaoOnHighAndMediumOnly()
        {
            Assert.That(HasActiveSsao("PC_Renderer"), Is.True, "Cao có SSAO");
            Assert.That(HasActiveSsao("Medium_Renderer"), Is.True, "Trung bình có SSAO");
            Assert.That(HasActiveSsao("Mobile_Renderer"), Is.False, "Thấp không SSAO (giữ nhanh)");
        }

        private static bool HasActiveSsao(string renderer)
        {
            var data = AssetDatabase.LoadAssetAtPath<UniversalRendererData>("Assets/Settings/" + renderer + ".asset");
            Assert.That(data, Is.Not.Null, renderer);
            return data.rendererFeatures.Any(f => f != null && f.isActive && f.GetType().Name == "ScreenSpaceAmbientOcclusion");
        }

        [Test]
        public void Grade_TonemapBloomVignetteSaturationInRange()
        {
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>("Assets/Settings/Atmosphere/AtmosphereGrade.asset");
            Assert.That(profile, Is.Not.Null);
            Assert.That(profile.TryGet(out Tonemapping tm) && tm.active, "có tonemap");
            Assert.That(tm.mode.value, Is.Not.EqualTo(TonemappingMode.None));
            Assert.That(profile.TryGet(out ColorLookup lut) && lut.active && lut.texture.value != null, "LUT AgX");
            Assert.That(profile.TryGet(out Bloom bloom) && bloom.active);
            Assert.That(bloom.intensity.value, Is.InRange(0.05f, 0.35f), "bloom vừa phải");
            Assert.That(bloom.threshold.value, Is.GreaterThanOrEqualTo(0.9f), "chỉ chỗ thật sáng mới loé");
            Assert.That(AtmosphereController.VignetteIntensity, Is.InRange(0.05f, 0.25f), "vignette nhẹ");
            Assert.That(profile.TryGet(out ColorAdjustments ca) && ca.active);
            Assert.That(ca.saturation.value, Is.InRange(-15f, 12f), "màu không bão hoà quá");
        }

        // ------------------------------------------------------------------ vật liệu PBR

        [Test]
        public void Materials_MapBoxAndSurfacesArePlausiblePbr()
        {
            string[] folders = { "Assets/Materials/Map", "Assets/Materials/Surfaces" };
            int checkedCount = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:Material", folders))
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
                if (m == null || !m.HasProperty("_Smoothness")) continue;
                checkedCount++;
                string n = m.name;
                Assert.That(m.GetFloat("_Smoothness"), Is.InRange(0f, 0.75f), n + " smoothness");
                if (m.HasProperty("_Metallic")) Assert.That(m.GetFloat("_Metallic"), Is.InRange(0f, 1f), n + " metallic");
                if (m.HasProperty("_BumpScale")) Assert.That(m.GetFloat("_BumpScale"), Is.InRange(0f, 2f), n + " normal scale");
                Texture bump = m.HasProperty("_BumpMap") ? m.GetTexture("_BumpMap") : null;
                if (bump != null)
                {
                    var importer = AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(bump)) as TextureImporter;
                    if (importer != null) Assert.That(importer.textureType, Is.EqualTo(TextureImporterType.NormalMap), n + " normal map phải nhập kiểu NormalMap");
                }
                if (m.GetTexture("_BaseMap") == null)
                {
                    // Màu trơn không vượt 1 (albedo > 1 là phản xạ nhiều hơn ánh sáng nhận: khối trắng loá).
                    Color c = m.GetColor("_BaseColor");
                    Assert.That(Mathf.Max(c.r, Mathf.Max(c.g, c.b)), Is.LessThanOrEqualTo(1f), n + " albedo màu trơn ≤ 1");
                }
            }
            Assert.That(checkedCount, Is.GreaterThanOrEqualTo(20));
        }

        // ------------------------------------------------------------------ vệ sinh mã

        [Test]
        public void Hygiene_NewRuntimeFilesAvoidHotPathPitfalls()
        {
            foreach (string rel in new[] { "Scripts/Map/MapPrewarm.cs", "Scripts/Bench/LivePerfProbe.cs" })
            {
                string text = File.ReadAllText(Path.Combine(AssetsDir, rel));
                StringAssert.DoesNotContain("Shader.Find(", text, rel);
                StringAssert.DoesNotContain("using System.Linq", text, rel + ": không LINQ trong mã chạy");
                StringAssert.DoesNotContain("FindObjectsOfType", text, rel);
            }
            string probe = File.ReadAllText(Path.Combine(AssetsDir, "Scripts/Bench/LivePerfProbe.cs"));
            int update = probe.IndexOf("private void Update()", StringComparison.Ordinal);
            int finish = probe.IndexOf("private void Finish()", StringComparison.Ordinal);
            string body = probe.Substring(update, finish - update);
            StringAssert.DoesNotContain("$\"", body, "Update của máy đo không dựng chuỗi mỗi khung");
            StringAssert.DoesNotContain("new ", body, "Update của máy đo không cấp phát");
            foreach (string f in Directory.GetFiles(Path.Combine(AssetsDir, "Tests/EditMode/PerfGfx"), "*.cs"))
            {
                StringAssert.DoesNotContain("[" + "Ignore", File.ReadAllText(f), f);
            }
        }
    }
}
