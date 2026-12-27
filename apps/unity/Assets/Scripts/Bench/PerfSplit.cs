using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;
using TenTides.GrassView;
using TenTides.Map;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace TenTides.Bench
{
    public enum PerfKind { Mesh, Skinned, Particle }

    /// <summary>Phần thuần của -tt-perfsplit: gán nhóm cho renderer / lô cây (test EditMode không cần cảnh).</summary>
    public static class PerfSplitMath
    {
        /// <summary>Tên nhóm đo, theo thứ tự đo. Mỗi nhóm có một công tắc tắt trong <see cref="PerfSplitRunner"/>.</summary>
        public static readonly string[] Groups =
        {
            "terrain", "grass_gpu", "trunks", "canopy", "tufts", "litter", "clutter", "sandbags", "planks", "boxes", "other",
            "water", "chars", "guns", "vehicles", "particles", "decals", "shadows", "lights", "post", "fog", "ui",
        };

        /// <summary>Layer của súng góc nhìn thứ nhất (WeaponViewModel.DefaultViewLayer).</summary>
        public const int ViewModelLayer = 7;

        /// <summary>ancestors = tên transform từ chính renderer lên gốc.</summary>
        public static string ClassifyRenderer(PerfKind kind, int layer, string shader, IList<string> ancestors)
        {
            if (layer == ViewModelLayer) return "guns";
            if (kind == PerfKind.Particle) return "particles";
            if (Has(ancestors, n => n.StartsWith("Vehicle_", StringComparison.Ordinal))) return "vehicles";
            if (Has(ancestors, n => n == "Water") || (shader != null && shader.IndexOf("water", StringComparison.OrdinalIgnoreCase) >= 0)) return "water";
            if (kind == PerfKind.Skinned) return "chars";
            return ClassifyDress(ancestors) ?? "other";
        }

        /// <summary>sandbags | planks | boxes theo gốc Sandbags/Planks/Boxes/Props/BuildingDetails; null nếu không thuộc nhóm nào.</summary>
        public static string ClassifyDress(IList<string> ancestors)
        {
            if (Has(ancestors, n => n == "Sandbags")) return "sandbags";
            if (Has(ancestors, n => n == "Planks")) return "planks";
            if (Has(ancestors, n => n == "Boxes" || n == "Props" || n == "BuildingDetails")) return "boxes";
            return null;
        }

        /// <summary>Lô của MapVegetation: tên vật liệu VegBroadBark/Branch/PalmBark = thân, BroadLeaf/PalmFrond = tán, TallGrass = khóm cỏ.</summary>
        public static string ClassifyVegBatch(string material, string mesh)
        {
            material = material ?? "";
            mesh = mesh ?? "";
            if (material.Contains("TallGrass")) return "tufts";
            if (material.Contains("LeafLitter") || mesh.IndexOf("foot", StringComparison.OrdinalIgnoreCase) >= 0 || mesh.IndexOf("litter", StringComparison.OrdinalIgnoreCase) >= 0) return "litter";
            if (material.Contains("Leaf") || material.Contains("Frond")) return "canopy";
            if (material.Contains("Bark") || material.Contains("Branch")) return "trunks";
            return "clutter";
        }

        public static int Tris(Mesh m)
        {
            if (m == null) return 0;
            long n = 0;
            for (int i = 0; i < m.subMeshCount; i++) if (m.GetTopology(i) == MeshTopology.Triangles) n += m.GetIndexCount(i);
            return (int)(n / 3);
        }

        private static bool Has(IList<string> names, Func<string, bool> f)
        {
            for (int i = 0; i < names.Count; i++) if (f(names[i])) return true;
            return false;
        }
    }

    /// <summary>
    /// -tt-perfsplit: tách chi phí theo nhóm. (1) Điều tra tĩnh: đếm renderer/tam giác theo nhóm, cả cây/đồ vặt vẽ instanced (đọc qua reflection
    /// vì lô là private). (2) Đo sống: xen kẽ cửa sổ nền (mọi thứ bật) với cửa sổ tắt một nhóm; hiệu số draw/tris/GPU ms = chi phí nhóm.
    /// Chỉ chạy trong -tt-smoke; không đụng bản chơi thường. Dòng log: <c>[PerfSplit] nhóm draw tris gpu_ms ...</c>.
    /// </summary>
    public sealed class PerfSplitRunner
    {
        private const float Settle = 1.0f;
        private const float Reapply = 0.6f;
        private const BindingFlags Priv = BindingFlags.Instance | BindingFlags.NonPublic;

        private sealed class Acc
        {
            public int N, NGpu;
            public double Draw, Tris, Gpu, Main, Render, Dt;
            public void Add(float dt, in SmokeSample s)
            {
                N++;
                Dt += dt;
                Draw += Math.Max(0L, s.Draw);
                Tris += Math.Max(0L, s.Tris);
                Main += Math.Max(0f, s.CpuMain);
                Render += Math.Max(0f, s.CpuRender);
                if (s.Gpu >= 0f) { Gpu += s.Gpu; NGpu++; }
            }
            public double MDraw => N > 0 ? Draw / N : 0;
            public double MTris => N > 0 ? Tris / N : 0;
            public double MGpu => NGpu > 0 ? Gpu / NGpu : 0;
            public double MMain => N > 0 ? Main / N : 0;
            public double MRender => N > 0 ? Render / N : 0;
            public double Fps => Dt > 0 ? N / Dt : 0;
        }

        private sealed class Row { public int N, Vis; public long TrisAll, TrisVis, ShadowTris, Inst; }

        private readonly LoadedMap _map;
        private readonly Action<string> _log;
        private readonly float _seconds;
        private readonly Dictionary<string, Row> _census = new Dictionary<string, Row>();
        private readonly Dictionary<string, List<Renderer>> _hidden = new Dictionary<string, List<Renderer>>();
        private readonly Dictionary<string, List<Behaviour>> _hiddenDress = new Dictionary<string, List<Behaviour>>();
        private readonly List<string> _steps = new List<string>();
        private readonly List<Acc> _acc = new List<Acc>();
        private readonly List<string> _names = new List<string>(24);

        private IList _vegList;
        private readonly List<object> _vegAll = new List<object>();
        private readonly Dictionary<object, string> _vegGroup = new Dictionary<object, string>();

        private int _i = -1;
        private float _stepAt;
        private bool _reapplied;
        private bool _collecting;
        private string _current;

        public bool Done { get; private set; }

        public PerfSplitRunner(float seconds, LoadedMap map, Action<string> log)
        {
            _seconds = Mathf.Clamp(seconds, 1f, 30f);
            _map = map;
            _log = log;
            CollectVegetation();
            Census();
            // B0 g0 B1 g1 ... Bn: nhóm i so với trung bình hai cửa sổ nền kề để trôi tải (bot, thời tiết) triệt nhau.
            _steps.Add(null);
            foreach (string g in PerfSplitMath.Groups)
            {
                if (!Present(g)) { _log($"[PerfSplit] bỏ nhóm '{g}' (map này không có)"); continue; }
                _steps.Add(g);
                _steps.Add(null);
            }
            for (int i = 0; i < _steps.Count; i++) _acc.Add(new Acc());
            _log($"[PerfSplit] bắt đầu: {_steps.Count} cửa sổ x {Settle + _seconds:F1}s ≈ {_steps.Count * (Settle + _seconds):F0}s");
        }

        // ---------------- đo sống ----------------

        public void Add(float dt, in SmokeSample s)
        {
            if (_collecting && _i >= 0 && _i < _acc.Count) _acc[_i].Add(dt, s);
        }

        public void Tick()
        {
            if (Done) return;
            float now = Time.realtimeSinceStartup;
            if (_i < 0 || (_collecting && now - _stepAt >= Settle + _seconds)) Advance(now);
            else if (_i >= 0 && !_reapplied && now - _stepAt >= Reapply)
            {
                _reapplied = true;
                if (_current != null) Set(_current, true); // bắt thêm thứ mới xuất hiện (bot hồi sinh, hạt)
            }
            else if (_i >= 0 && !_collecting && now - _stepAt >= Settle) _collecting = true;
        }

        private void Advance(float now)
        {
            if (_current != null) Set(_current, false);
            _i++;
            _collecting = false;
            _reapplied = false;
            _stepAt = now;
            if (_i >= _steps.Count) { Done = true; Report(); return; }
            _current = _steps[_i];
            if (_current != null) Set(_current, true);
        }

        public void Report()
        {
            if (_current != null) { Set(_current, false); _current = null; }
            var rows = new List<(string g, double draw, double tris, double gpu, double main, double render, int n)>();
            Acc b0 = null;
            double bDraw = 0, bTris = 0, bGpu = 0, bMain = 0, bRender = 0, bFps = 0;
            int nb = 0;
            for (int i = 0; i < _steps.Count; i++)
            {
                if (_steps[i] != null || _acc[i].N == 0) continue;
                nb++;
                bDraw += _acc[i].MDraw; bTris += _acc[i].MTris; bGpu += _acc[i].MGpu; bMain += _acc[i].MMain; bRender += _acc[i].MRender; bFps += _acc[i].Fps;
                b0 = _acc[i];
            }
            if (nb == 0) { _log("[PerfSplit] không có mẫu nền nào"); return; }
            _log("[PerfSplit] cột: nhóm | draw | tris | gpu_ms | cpu_main_ms | cpu_render_ms | khung  (giá trị = nền − khi TẮT nhóm = chi phí của nhóm; dương = nhóm tốn)");
            _log(Line("base", bDraw / nb, bTris / nb, bGpu / nb, bMain / nb, bRender / nb, b0.N) + $" fps={bFps / nb:F1} res={Screen.width}x{Screen.height}");
            for (int i = 1; i + 1 < _steps.Count; i += 2)
            {
                Acc g = _acc[i], lo = _acc[i - 1], hi = _acc[i + 1];
                if (_steps[i] == null || g.N == 0 || lo.N == 0 || hi.N == 0) continue;
                rows.Add((_steps[i], (lo.MDraw + hi.MDraw) / 2 - g.MDraw, (lo.MTris + hi.MTris) / 2 - g.MTris, (lo.MGpu + hi.MGpu) / 2 - g.MGpu,
                    (lo.MMain + hi.MMain) / 2 - g.MMain, (lo.MRender + hi.MRender) / 2 - g.MRender, g.N));
            }
            foreach (var r in rows) _log(Line(r.g, r.draw, r.tris, r.gpu, r.main, r.render, r.n));
            rows.Sort((a, c) => c.gpu.CompareTo(a.gpu));
            var sb = new StringBuilder("[PerfSplit] xếp theo GPU:");
            foreach (var r in rows) sb.Append(' ').Append(r.g).Append('=').Append(r.gpu.ToString("F2", CultureInfo.InvariantCulture));
            _log(sb.ToString());
            double sumGpu = 0, sumTris = 0, sumDraw = 0;
            foreach (var r in rows) { sumGpu += r.gpu; sumTris += r.tris; sumDraw += r.draw; }
            _log($"[PerfSplit] tổng các nhóm: draw={sumDraw:F0} tris={sumTris:F0} gpu_ms={sumGpu:F2} (khác 'base' = phần nhóm chồng nhau / chi phí cố định như bóng đổ phụ thuộc cả hai)");
        }

        private static string Line(string g, double draw, double tris, double gpu, double main, double render, int n)
        {
            var c = CultureInfo.InvariantCulture;
            return $"[PerfSplit] {g} draw={draw.ToString("F0", c)} tris={tris.ToString("F0", c)} gpu_ms={gpu.ToString("F2", c)} cpu_main_ms={main.ToString("F2", c)} cpu_render_ms={render.ToString("F2", c)} frames={n}";
        }

        // ---------------- công tắc ----------------

        private bool Present(string g)
        {
            switch (g)
            {
                case "terrain": return _map != null && _map.Terrain != null;
                case "grass_gpu": return UnityEngine.Object.FindFirstObjectByType<GrassField>() != null;
                case "decals": return UnityEngine.Object.FindFirstObjectByType<DecalProjector>() != null;
                case "post": return UnityEngine.Object.FindFirstObjectByType<Volume>() != null;
                case "shadows": case "fog": case "ui": case "lights": return true;
                default: return _census.TryGetValue(g, out Row r) && r.N > 0;
            }
        }

        private void Set(string g, bool off)
        {
            switch (g)
            {
                case "terrain": if (_map != null && _map.Terrain != null) _map.Terrain.drawHeightmap = !off; return;
                case "grass_gpu": SmokeToggles.Set("grass", off); return;
                case "decals": case "shadows": case "lights": case "post": case "fog": case "ui": SmokeToggles.Set(g, off); return;
                case "trunks": case "canopy": case "tufts": case "litter": case "clutter": SetVeg(g, off); return;
            }
            if (g == "sandbags" || g == "planks" || g == "boxes") SetDress(g, off);
            SetRenderers(g, off);
        }

        private void SetRenderers(string g, bool off)
        {
            if (!_hidden.TryGetValue(g, out List<Renderer> list)) _hidden[g] = list = new List<Renderer>();
            if (off)
            {
                foreach (Renderer r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                {
                    if (!r.enabled || ClassifyRenderer(r) != g) continue;
                    r.enabled = false;
                    list.Add(r);
                }
                return;
            }
            for (int i = 0; i < list.Count; i++) if (list[i] != null) list[i].enabled = true;
            list.Clear();
        }

        /// <summary>DressBatch tự vẽ LOD0 bằng Graphics.RenderMeshInstanced trong LateUpdate: tắt component là tắt phần vẽ đó.</summary>
        private void SetDress(string g, bool off)
        {
            if (!_hiddenDress.TryGetValue(g, out List<Behaviour> list)) _hiddenDress[g] = list = new List<Behaviour>();
            if (off)
            {
                foreach (DressBatch d in UnityEngine.Object.FindObjectsByType<DressBatch>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                {
                    if (!d.enabled || (PerfSplitMath.ClassifyDress(Ancestors(d.transform)) ?? "boxes") != g) continue;
                    d.enabled = false;
                    list.Add(d);
                }
                return;
            }
            for (int i = 0; i < list.Count; i++) if (list[i] != null) list[i].enabled = true;
            list.Clear();
        }

        private void SetVeg(string g, bool off)
        {
            if (_vegList == null) return;
            _vegList.Clear();
            foreach (object b in _vegAll) if (!off || _vegGroup[b] != g) _vegList.Add(b);
        }

        private string ClassifyRenderer(Renderer r) => GroupOf(r, _names);

        /// <summary>Nhóm PerfSplit của một renderer; <paramref name="names"/> là bộ đệm dùng lại.</summary>
        public static string GroupOf(Renderer r, List<string> names)
        {
            PerfKind kind = r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer ? PerfKind.Particle : r is SkinnedMeshRenderer ? PerfKind.Skinned : PerfKind.Mesh;
            Material m = kind == PerfKind.Particle ? null : r.sharedMaterial;
            return PerfSplitMath.ClassifyRenderer(kind, r.gameObject.layer, m != null && m.shader != null ? m.shader.name : null, Ancestors(r.transform, names));
        }

        private List<string> Ancestors(Transform t) => Ancestors(t, _names);

        private static List<string> Ancestors(Transform t, List<string> names)
        {
            names.Clear();
            for (int i = 0; t != null && i < 16; i++, t = t.parent) names.Add(t.name);
            return names;
        }

        // ---------------- điều tra tĩnh ----------------

        private Row GetRow(string g)
        {
            if (!_census.TryGetValue(g, out Row r)) _census[g] = r = new Row();
            return r;
        }

        private void CollectVegetation()
        {
            MapVegetation veg = _map != null ? _map.Vegetation : null;
            if (veg == null) return;
            FieldInfo f = typeof(MapVegetation).GetField("_batches", Priv);
            if (f == null) { _log("[PerfSplit] MapVegetation._batches không còn (đổi tên?): bỏ nhóm cây"); return; }
            _vegList = (IList)f.GetValue(veg);
            foreach (object b in _vegList) _vegAll.Add(b);
            foreach (object b in _vegAll)
            {
                Type bt = b.GetType();
                var rp = (RenderParams)bt.GetField("Params").GetValue(b);
                var mesh = (Mesh)bt.GetField("Mesh").GetValue(b);
                _vegGroup[b] = PerfSplitMath.ClassifyVegBatch(rp.material != null ? rp.material.name : null, mesh != null ? mesh.name : null);
            }
        }

        private void Census()
        {
            Camera cam = Camera.main;
            Vector3 cp = cam != null ? cam.transform.position : Vector3.zero;
            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            float shadowDist = urp != null ? urp.shadowDistance : 0f;
            _log($"[PerfSplit] census camera={cp} shadowDistance={shadowDist:F0} cascades={(urp != null ? urp.shadowCascadeCount : 0)} vegBatches={_vegAll.Count} " +
                 $"(shadow_tris là ước lượng: caster trong tầm bóng, chưa nhân số cascade)");

            foreach (object b in _vegAll)
            {
                Type bt = b.GetType();
                var mesh = (Mesh)bt.GetField("Mesh").GetValue(b);
                var mats = (Matrix4x4[])bt.GetField("Matrices").GetValue(b);
                var rp = (RenderParams)bt.GetField("Params").GetValue(b);
                var centre = (Vector3)bt.GetField("Centre").GetValue(b);
                float radius = (float)bt.GetField("Radius").GetValue(b);
                float minD = (float)bt.GetField("MinDistance").GetValue(b);
                float cull = (float)bt.GetField("CullDistance").GetValue(b);
                float dist = Vector3.Distance(cp, centre);
                // Cùng luật với MapVegetation.Submit.
                bool inRange = !(dist - radius > cull) && !(minD > 0f && dist + radius <= minD);
                long tris = (long)PerfSplitMath.Tris(mesh) * mats.Length;
                Row r = GetRow(_vegGroup[b]);
                r.N++;
                r.Inst += mats.Length;
                r.TrisAll += tris;
                if (inRange)
                {
                    r.Vis++;
                    r.TrisVis += tris;
                    if (rp.shadowCastingMode != ShadowCastingMode.Off && dist - radius <= shadowDist) r.ShadowTris += tris;
                }
            }

            foreach (Renderer rd in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (!rd.enabled) continue;
                string g = ClassifyRenderer(rd);
                Row r = GetRow(g);
                Mesh mesh = rd is SkinnedMeshRenderer sk ? sk.sharedMesh : rd.TryGetComponent(out MeshFilter mf) ? mf.sharedMesh : null;
                long tris = PerfSplitMath.Tris(mesh);
                r.N++;
                r.TrisAll += tris;
                if (rd.isVisible) { r.Vis++; r.TrisVis += tris; }
                if (rd.shadowCastingMode != ShadowCastingMode.Off && Vector3.Distance(cp, rd.bounds.center) - rd.bounds.extents.magnitude <= shadowDist) r.ShadowTris += tris;
            }

            // DressBatch vẽ LOD0 bằng instancing (không có renderer): cộng phần instance đang hiển thị.
            foreach (DressBatch d in UnityEngine.Object.FindObjectsByType<DressBatch>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                FieldInfo gf = typeof(DressBatch).GetField("_lod0Groups", Priv);
                if (gf == null) { _log("[PerfSplit] DressBatch._lod0Groups không còn: bỏ đếm instance LOD0"); break; }
                Row r = GetRow(PerfSplitMath.ClassifyDress(Ancestors(d.transform)) ?? "boxes");
                foreach (object grp in (IEnumerable)gf.GetValue(d))
                {
                    Type gt = grp.GetType();
                    var mesh = (Mesh)gt.GetField("Mesh").GetValue(grp);
                    int inst = ((List<Matrix4x4>)gt.GetField("VisibleMatrices").GetValue(grp)).Count;
                    long tris = (long)PerfSplitMath.Tris(mesh) * inst;
                    r.Inst += inst;
                    r.TrisAll += tris;
                    if (!d.LastFrameDrawnLod0) continue;
                    // Khối xa hơn NearDistance vẽ lưới giữa (không tính lượt chỉ đổ bóng).
                    var mid = (Mesh)gt.GetField("MidMesh").GetValue(grp);
                    r.TrisVis += mid == null ? tris
                        : (long)PerfSplitMath.Tris(mesh) * ((List<Matrix4x4>)gt.GetField("NearMatrices").GetValue(grp)).Count
                          + (long)PerfSplitMath.Tris(mid) * ((List<Matrix4x4>)gt.GetField("MidMatrices").GetValue(grp)).Count;
                    var far = (Mesh)gt.GetField("FarMesh").GetValue(grp);
                    if (mid == null || far == null) continue;
                    r.TrisVis += (long)PerfSplitMath.Tris(far) * ((List<Matrix4x4>)gt.GetField("FarMatrices").GetValue(grp)).Count;
                    r.ShadowTris += (long)PerfSplitMath.Tris(far) * ((List<Matrix4x4>)gt.GetField("ShadowMatrices").GetValue(grp)).Count;
                }
            }

            foreach (string g in PerfSplitMath.Groups)
            {
                if (!_census.TryGetValue(g, out Row r)) continue;
                _log($"[PerfSplit] census {g} renderers_or_batches={r.N} visible_or_inrange={r.Vis} instances={r.Inst} tris_all={r.TrisAll} tris_visible={r.TrisVis} shadow_tris={r.ShadowTris}");
            }
            int live = 0;
            foreach (ParticleSystem ps in UnityEngine.Object.FindObjectsByType<ParticleSystem>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)) live += ps.particleCount;
            _log($"[PerfSplit] census particles_live={live} (tris của hạt không đếm được trước; xem hiệu số đo sống)");
        }
    }
}
