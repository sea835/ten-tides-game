using System.Collections.Generic;
using NUnit.Framework;
using TenTides.Bench;
using TenTides.Game;
using UnityEngine;

namespace TenTides.Tests.EditMode.Perf
{
    /// <summary>Công cụ đo hiệu năng bản build (U6): tham số dòng lệnh, cửa sổ thống kê, công tắc A/B, quét vật liệu hồng.</summary>
    public sealed class SmokeProbeTests
    {
        [Test]
        public void GomInstanceCungLuoiThanhMotLenhVe()
        {
            var go = new GameObject("sink");
            var mat = new Material(TenTides.Settings.ShaderLibrary.ResolveLit()) { enableInstancing = true };
            var mesh = new Mesh { vertices = new[] { Vector3.zero, Vector3.up, Vector3.right }, triangles = new[] { 0, 1, 2 } };
            try
            {
                var sink = go.AddComponent<TenTides.Map.DressSink>();
                var rp = new RenderParams(mat) { worldBounds = new Bounds(Vector3.zero, Vector3.one) };
                var one = new List<Matrix4x4> { Matrix4x4.identity };
                sink.Add(rp, mesh, one);
                sink.Add(rp, mesh, one);
                sink.Flush();
                Assert.AreEqual(1, sink.LastCalls);
                Assert.AreEqual(2, sink.LastInstances);
            }
            finally
            {
                Object.DestroyImmediate(go);
                Object.DestroyImmediate(mat);
                Object.DestroyImmediate(mesh);
            }
        }

        [Test]
        public void ShToanCucCuaCayKhopVoiAmbientProbe()
        {
            var sh = new UnityEngine.Rendering.SphericalHarmonicsL2();
            sh.AddAmbientLight(new Color(0.2f, 0.3f, 0.4f));
            sh.AddDirectionalLight(new Vector3(0.3f, 0.8f, 0.5f).normalized, Color.white, 0.7f);
            var v = new Vector4[7];
            TenTides.Map.MapVegetation.PackSh(sh, v);
            var dirs = new[] { Vector3.up, Vector3.down, new Vector3(0.6f, 0f, 0.8f) };
            var expected = new Color[dirs.Length];
            sh.Evaluate(dirs, expected);
            for (int d = 0; d < dirs.Length; d++)
            {
                Vector3 n = dirs[d];
                var a = new Vector4(n.x, n.y, n.z, 1f);
                var q = new Vector4(n.x * n.y, n.y * n.z, n.z * n.z, n.z * n.x);
                float c = n.x * n.x - n.y * n.y;
                for (int ch = 0; ch < 3; ch++)
                    Assert.AreEqual(expected[d][ch], Vector4.Dot(v[ch], a) + Vector4.Dot(v[3 + ch], q) + v[6][ch] * c, 1e-3f, $"dir {d} ch {ch}");
            }
        }

        [Test]
        public void CongTacDoCpuBatTatDuocVaProfDuocDoc()
        {
            Assert.IsTrue(SmokeOptions.Parse(new[] { "-tt-smoke", "-tt-prof" }).Prof);
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                Renderer r = go.GetComponent<Renderer>();
                var mode = r.shadowCastingMode;
                Assert.IsTrue(SmokeToggles.Set("noshadow:other", true));
                Assert.AreEqual(UnityEngine.Rendering.ShadowCastingMode.Off, r.shadowCastingMode);
                Assert.IsTrue(SmokeToggles.Set("noshadow:other", false));
                Assert.AreEqual(mode, r.shadowCastingMode);
                Assert.IsTrue(SmokeToggles.Set("hide:other", true));
                Assert.IsFalse(r.enabled);
                Assert.IsTrue(SmokeToggles.Set("hide:other", false));
                Assert.IsTrue(r.enabled);
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void ThamSoDoHieuNangDuocDoc()
        {
            SmokeOptions o = SmokeOptions.Parse(new[]
            {
                "-tt-smoke", "-tt-quality", "Low", "-tt-res", "1920x1080", "-tt-server", "ws://localhost:2677", "-tt-view", "hill",
                "-tt-ab", "fog,water,none", "-tt-ab-seconds", "6", "-tt-stress", "12", "-tt-pink", "-tt-hideui",
            });
            Assert.AreEqual("low", o.Quality);
            Assert.AreEqual(1920, o.ResW);
            Assert.AreEqual(1080, o.ResH);
            Assert.AreEqual("ws://localhost:2677", o.Server);
            Assert.AreEqual("hill", o.View);
            CollectionAssert.AreEqual(new[] { "fog", "water", "none" }, o.Ab);
            Assert.AreEqual(6f, o.AbSeconds, 1e-4f);
            Assert.AreEqual(12, o.Stress);
            Assert.IsTrue(o.Pink);
            Assert.IsTrue(o.HideUi);
        }

        [Test]
        public void ThamSoDoMacDinhKhongBatGiCa()
        {
            SmokeOptions o = SmokeOptions.Parse(new[] { "-tt-smoke" });
            Assert.AreEqual("", o.Quality);
            Assert.AreEqual(0, o.ResW);
            Assert.AreEqual("", o.View);
            Assert.AreEqual(0, o.Ab.Length);
            Assert.AreEqual(0, o.Stress);
            Assert.IsFalse(o.Pink);
        }

        [Test]
        public void DoPhanViVaTrungBinhTrongCuaSo()
        {
            var w = new SmokeWindow(new List<string>());
            var s = new SmokeSample { CpuMain = 2f, CpuRender = 1f, Gpu = 4f, Draw = 100, Batches = 90, SetPass = 10, Tris = 1000, Audio = new double[0] };
            for (int i = 1; i <= 100; i++) w.Add(i / 1000f, s); // 1..100 ms
            Assert.AreEqual(100, w.Frames);
            Assert.AreEqual(50f, w.Percentile(0.5f), 0.01f);
            Assert.AreEqual(95f, w.Percentile(0.95f), 0.01f);
            string text = w.ToString();
            StringAssert.Contains("frames=100", text);
            StringAssert.Contains("cpuMain=2.00", text);
            StringAssert.Contains("gpu=4.00", text);
            StringAssert.Contains("draw=100", text);
        }

        [Test]
        public void MauKhongDocDuocGhiNa()
        {
            var w = new SmokeWindow(null);
            w.Add(0.01f, new SmokeSample { CpuMain = -1f, CpuRender = -1f, Gpu = -1f, Draw = -1, Batches = -1, SetPass = -1, Tris = -1 });
            string text = w.ToString();
            StringAssert.Contains("cpuMain=n/a", text);
            StringAssert.Contains("gpu=n/a", text);
        }

        [Test]
        public void CongTacAbBietTenVaTuChoiTenLa()
        {
            Assert.IsFalse(SmokeToggles.Set("khong-co-he-nay", true));
            Assert.IsTrue(SmokeToggles.Set("none", true));
            foreach (string name in SmokeToggles.Known)
            {
                if (name == "shadows" || name == "audio" || name == "post") continue; // đụng asset RP / AudioListener toàn cục: không chạy trong test
                Assert.IsTrue(SmokeToggles.Set(name, true), name);
                Assert.IsTrue(SmokeToggles.Set(name, false), name);
            }
        }

        [Test]
        public void QuetHongBatShaderLoi()
        {
            Shader error = Shader.Find("Hidden/InternalErrorShader");
            if (error == null) Assert.Ignore("Editor không có Hidden/InternalErrorShader");
            var good = new GameObject("PerfGood");
            var bad = new GameObject("PerfBad");
            try
            {
                var gm = new Material(Shader.Find("Hidden/InternalErrorShader")) { name = "PerfErr" };
                bad.AddComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
                bad.AddComponent<MeshRenderer>().sharedMaterial = gm;
                var samples = new List<string>();
                int n = SmokePink.Scan(samples, out int total, out _);
                Assert.GreaterOrEqual(n, 1);
                Assert.GreaterOrEqual(total, 1);
                Assert.IsTrue(samples.Exists(x => x.Contains("PerfBad")), string.Join("|", samples));
                Object.DestroyImmediate(gm);
            }
            finally
            {
                Object.DestroyImmediate(good);
                Object.DestroyImmediate(bad);
            }
        }

        [Test]
        public void TiLeMagentaTrenAnh()
        {
            var tex = new Texture2D(10, 10, TextureFormat.RGBA32, false);
            var px = new Color32[100];
            for (int i = 0; i < 100; i++) px[i] = i < 25 ? new Color32(255, 0, 255, 255) : new Color32(30, 120, 60, 255);
            tex.SetPixels32(px);
            Assert.AreEqual(0.25f, SmokePink.MagentaFraction(tex), 1e-4f);
            Object.DestroyImmediate(tex);
        }

        [Test]
        public void TamNhinCoDinhTraLoiKhiChuaCoMap()
        {
            Assert.IsFalse(SmokeViews.TryPick("hill", null, out _, out _, out string why));
            Assert.IsNotEmpty(why);
        }

        [Test]
        public void TamNhinTheoToaDoDocDungSauSo()
        {
            Assert.IsTrue(SmokeViews.TryParse("-170,6,10.5,-196,3,-20", out Vector3 pos, out Vector3 look));
            Assert.AreEqual(new Vector3(-170f, 6f, 10.5f), pos);
            Assert.AreEqual(new Vector3(-196f, 3f, -20f), look);
            Assert.IsFalse(SmokeViews.TryParse("hill", out _, out _));
            Assert.IsFalse(SmokeViews.TryParse("1,2,3,4,5,x", out _, out _));
        }
    }
}
