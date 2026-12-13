using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using TenTides.AtmosphereView;
using TenTides.GrassView;
using TenTides.Map;
using TenTides.NavalView;
using TenTides.TerrainView;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace TenTides.EditorTools.WetTerrainShots
{
    /// <summary>
    /// Ảnh + số đo trước/sau cho mặt đất đêm/bão, albedo vật liệu, nước và cỏ (wave M vis-wet-terrain). Dựng cảnh như
    /// Shots/WaterGrass/WaterGrassShots.cs: mở P2_Battle (không lưu), nạp map như trong trận, AtmosphereController.Snap
    /// đặt giờ/thời tiết, render vào RenderTexture rồi ghi PNG; probe phản chiếu trời được giả lập bằng cubemap vì ở Edit
    /// mode chạy nền probe realtime không render.
    /// Chạy: <c>WT_TAG=before|after WT_DIR=&lt;thư mục&gt; unity_exec.sh &lt;worktree&gt; TenTides.EditorTools.WetTerrainShots.WetTerrainShots.Run</c>
    /// (WT_SET=ground|water|grass|all chọn nhóm cảnh). Số đo ghi vào &lt;WT_DIR&gt;/&lt;tag&gt;_metrics.txt.
    /// </summary>
    public static class WetTerrainShots
    {
        private const int Width = 1280;
        private const int Height = 720;
        private const double Day = 0.42;
        private const double Sunset = 0.75;
        private const double Night = 0.9;
        private const double Dusk = 0.74;
        private const string DefaultDir = "/Users/haingo/tt-work/orch/wave-m/vis-wet-terrain/shots";

        private sealed class Rig
        {
            public RoomMapLoader Loader;
            public AtmosphereController Atmo;
            public GrassField Grass;
            public AtmosphereWeather Weather;
            public Camera Cam;
            public LoadedMap Map;
            public RenderTexture Rt;
            public Texture2D Readback;
            public string Biome;
            public string MapId;
        }

        public static void Run()
        {
            string tag = Environment.GetEnvironmentVariable("WT_TAG");
            if (string.IsNullOrEmpty(tag)) tag = "after";
            string dir = Environment.GetEnvironmentVariable("WT_DIR");
            if (string.IsNullOrEmpty(dir)) dir = DefaultDir;
            string set = Environment.GetEnvironmentVariable("WT_SET");
            if (string.IsNullOrEmpty(set)) set = "all";
            Directory.CreateDirectory(dir);
            var log = new StringBuilder();
            int code = 0;
            try
            {
                EditorSceneManager.OpenScene("Assets/Scenes/P2_Battle.unity", OpenSceneMode.Single);
                (float wet60, float fill60) = Rain60();
                log.AppendLine($"[kịch bản] mưa to 60 s: ướt {wet60:F2}, vũng {fill60:F2}");
                if (set == "all" || set == "ground") GroundSet(dir, tag, wet60, fill60, log);
                if (set == "all" || set == "water") WaterSet(dir, tag, log);
                if (set == "all" || set == "grass") GrassSet(dir, tag, wet60, fill60, log);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                log.AppendLine("LỖI: " + e);
                code = 1;
            }
            if (_cubeCam != null) Object.DestroyImmediate(_cubeCam.gameObject);
            if (_skyCube != null) { _skyCube.Release(); Object.DestroyImmediate(_skyCube); }
            _cubeCam = null;
            _skyCube = null;
            File.WriteAllText(Path.Combine(dir, tag + "_" + set + "_metrics.txt"), log.ToString());
            Debug.Log("[WetTerrainShots]\n" + log);
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        // ───────────────────────── Mặt đất đêm/bão ─────────────────────────

        private static void GroundSet(string dir, string tag, float wet60, float fill60, StringBuilder log)
        {
            foreach (string mapId in new[] { "normandy", "frontier" })
            {
                Rig r = Setup(mapId, 1, log);
                try
                {
                    DumpAlbedo(r, log);
                    Vector3 roadAt = FindRoad(r, log);
                    // Góc người đứng: 1,7 m nhìn dọc mặt đường/đất (như trong trận).
                    Vector3 pos = roadAt + new Vector3(0f, 0f, -14f);
                    pos.y = SurfaceY(r, pos) + 1.7f;
                    Vector3 look = roadAt + new Vector3(0f, 0f, 14f);
                    look.y = SurfaceY(r, look) + 0.4f;
                    Pose(r, pos, look);
                    log.AppendLine($"[góc đất {mapId}] cam {pos} → {look}");
                    Shot(r, dir, tag, mapId + "_ground_night_storm", Night, "storm", wet60, fill60, log);
                    Shot(r, dir, tag, mapId + "_ground_night_dry", Night, "cloudy", 0f, 0f, log);
                    Shot(r, dir, tag, mapId + "_ground_day_storm", Day, "storm", wet60, fill60, log);
                    Shot(r, dir, tag, mapId + "_ground_day_dry", Day, "cloudy", 0f, 0f, log);
                    Shot(r, dir, tag, mapId + "_ground_dusk_storm", Dusk, "storm", wet60, fill60, log);
                    GroundMetrics(r, wet60, fill60, mapId, log);
                    if (mapId == "normandy")
                    {
                        // Phố Saint-Laurent (cùng góc WaterGrassShots/PuddleShots).
                        Pose(r, new Vector3(64f, 20.4f, -114f), new Vector3(72f, 18.6f, -84f));
                        Shot(r, dir, tag, "normandy_street_night_storm", Night, "storm", wet60, fill60, log);
                        Shot(r, dir, tag, "normandy_street_day_storm", Day, "storm", wet60, fill60, log);
                        GroundMetrics(r, wet60, fill60, "normandy_street", log);
                    }
                }
                finally { Teardown(r); }
            }
        }

        /// <summary>
        /// Số đo mặt đất nửa dưới ảnh (hạt mưa tắt): độ bão hoà xanh lam trung bình (S của pixel có H 180–260°, pixel khác
        /// tính 0), tỉ lệ pixel B &gt; R + 0,15, độ sáng; ướt/khô ban ngày (cùng thời tiết "cloudy", chỉ đổi độ ướt).
        /// </summary>
        private static void GroundMetrics(Rig r, float wet60, float fill60, string view, StringBuilder log)
        {
            Renderer rain = r.Weather != null && r.Weather.Rain != null ? r.Weather.Rain.GetComponent<Renderer>() : null;
            bool rainOn = rain != null && rain.enabled;
            if (rain != null) rain.enabled = false;
            try
            {
                foreach (double clock in new[] { Night, Dusk, Day })
                {
                    string when = clock == Night ? "đêm" : clock == Dusk ? "hoàng hôn" : "ngày";
                    Prepare(r, clock, "storm", wet60, fill60);
                    Color32[] storm = Grab(r);
                    Stats(storm, out double blueSat, out double blueFrac, out double luma, out double bmr);
                    log.AppendLine($"[đo đất {view} {when} bão] xanh-lam S TB {blueSat:F3}; B>R+0,15 trên {blueFrac * 100:F1}% pixel; sáng TB {luma:F3}; (B−R) TB {bmr:F3}");
                    Prepare(r, clock, "storm", wet60, 0f);
                    Color32[] noPuddle = Grab(r);
                    log.AppendLine($"[đo đất {view} {when} vũng] độ phủ vũng (pixel nửa dưới đổi độ chói > 0,03 khi bỏ vũng) {PuddleCoverage(storm, noPuddle) * 100:F1}%");
                    Prepare(r, clock, "cloudy", 0f, 0f);
                    Color32[] dry = Grab(r);
                    Stats(dry, out blueSat, out blueFrac, out luma, out bmr);
                    log.AppendLine($"[đo đất {view} {when} khô/mây] xanh-lam S TB {blueSat:F3}; B>R+0,15 trên {blueFrac * 100:F1}% pixel; sáng TB {luma:F3}; (B−R) TB {bmr:F3}");
                    Prepare(r, clock, "cloudy", 1f, 0f);
                    Color32[] wet = Grab(r);
                    Stats(wet, out blueSat, out blueFrac, out double lumaWet, out bmr);
                    double linDry = LinLuma(dry), linWet = LinLuma(wet);
                    log.AppendLine($"[đo đất {view} {when} ướt 1,0 không vũng] sáng TB {lumaWet:F3} = {lumaWet / Math.Max(1e-6, luma) * 100:F0}% lúc khô (tối {100 - lumaWet / Math.Max(1e-6, luma) * 100:F0}% theo giá trị sRGB); độ chói tuyến tính {linWet:F3} / {linDry:F3} = tối {100 - linWet / Math.Max(1e-6, linDry) * 100:F0}%");
                }
            }
            finally
            {
                if (rain != null) rain.enabled = rainOn;
            }
        }

        /// <summary>Độ chói tuyến tính (sRGB → tuyến tính) trung bình nửa dưới ảnh: thước đo "tối đi bao nhiêu %" đúng vật lý.</summary>
        /// <summary>Tỉ lệ pixel nửa dưới có độ chói (sRGB 0–1) lệch &gt; 0,03 giữa ảnh có vũng và ảnh bỏ vũng: độ phủ vũng ước lượng.</summary>
        private static double PuddleCoverage(Color32[] withPuddle, Color32[] without)
        {
            int rows = Height / 2, n = 0, diff = 0;
            for (int y = 0; y < rows; y++)
            {
                for (int x = 0; x < Width; x++)
                {
                    n++;
                    if (Math.Abs(Luma(withPuddle[y * Width + x]) - Luma(without[y * Width + x])) > 0.03) diff++;
                }
            }
            return (double)diff / n;
        }

        private static double LinLuma(Color32[] px)
        {
            int rows = Height / 2;
            double sum = 0;
            for (int y = 0; y < rows; y++)
            {
                for (int x = 0; x < Width; x++)
                {
                    Color c = new Color(px[y * Width + x].r / 255f, px[y * Width + x].g / 255f, px[y * Width + x].b / 255f).linear;
                    sum += 0.2126 * c.r + 0.7152 * c.g + 0.0722 * c.b;
                }
            }
            return sum / (rows * Width);
        }

        private static void Stats(Color32[] px, out double blueSat, out double blueFrac, out double luma, out double bmr)
        {
            int rows = Height / 2;
            int n = 0, blue = 0;
            double sSum = 0, lSum = 0, dSum = 0;
            for (int y = 0; y < rows; y++)
            {
                for (int x = 0; x < Width; x++)
                {
                    Color32 c = px[y * Width + x];
                    n++;
                    Color.RGBToHSV(new Color(c.r / 255f, c.g / 255f, c.b / 255f), out float h, out float s, out float v);
                    float deg = h * 360f;
                    if (deg >= 180f && deg <= 260f) sSum += s;
                    if (c.b > c.r + 0.15f * 255f) blue++;
                    lSum += Luma(c);
                    dSum += (c.b - c.r) / 255.0;
                }
            }
            blueSat = sSum / n;
            blueFrac = (double)blue / n;
            luma = lSum / n;
            bmr = dSum / n;
        }

        /// <summary>Ghi _BaseColor lớn nhất của vật liệu Surfaces/Box_* và các bản Wet đang dùng.</summary>
        private static void DumpAlbedo(Rig r, StringBuilder log)
        {
            float maxAsset = 0f;
            string worst = "";
            foreach (string guid in AssetDatabase.FindAssets("t:Material", new[] { "Assets/Materials/Surfaces", "Assets/Materials" }))
            {
                string p = AssetDatabase.GUIDToAssetPath(guid);
                if (!(p.StartsWith("Assets/Materials/Surfaces/") || (p.StartsWith("Assets/Materials/Box_") && p.IndexOf('/', 17) < 0))) continue;
                Material m = AssetDatabase.LoadAssetAtPath<Material>(p);
                if (m == null || !m.HasProperty("_BaseColor")) continue;
                Color c = m.GetColor("_BaseColor");
                float mx = Mathf.Max(c.r, Mathf.Max(c.g, c.b));
                if (mx > maxAsset) { maxAsset = mx; worst = p; }
            }
            log.AppendLine($"[albedo] _BaseColor max trong Materials/Surfaces + Box_*: {maxAsset:F2} ({worst})");
            WetSurfaces ws = r.Atmo.WetSurfaces;
            r.Atmo.Snap(Day, "storm", r.Biome);
            r.Atmo.SetSurfaceWater(0f, 0f);
            float maxWet0 = 0f;
            var field = typeof(WetSurfaces).GetField("_entries", BindingFlags.Instance | BindingFlags.NonPublic);
            var entries = field?.GetValue(ws) as System.Collections.IList;
            string worstWet = "";
            if (entries != null)
            {
                foreach (object e in entries)
                {
                    Material wm = e.GetType().GetField("Wet").GetValue(e) as Material;
                    if (wm == null) continue;
                    Color c = wm.GetColor("_BaseColor");
                    float mx = Mathf.Max(c.r, Mathf.Max(c.g, c.b));
                    if (mx > maxWet0) { maxWet0 = mx; worstWet = wm.name; }
                }
                log.AppendLine($"[albedo] bản Wet khô (wet=0): {entries.Count} vật liệu, _BaseColor max {maxWet0:F2} ({worstWet})");
            }
        }

        private static Vector3 FindRoad(Rig r, StringBuilder log)
        {
            Vector3 best = Vector3.zero;
            float bestScore = -1f;
            foreach (Renderer rend in r.Map.Root.GetComponentsInChildren<Renderer>())
            {
                if (rend is ParticleSystemRenderer) continue;
                Material m = rend.sharedMaterial;
                if (m == null || m.name.IndexOf("road", StringComparison.OrdinalIgnoreCase) < 0) continue;
                Bounds b = rend.bounds;
                float area = b.size.x * b.size.z;
                float score = area / (1f + b.center.magnitude * 0.02f);
                if (b.size.y < 1.5f && Mathf.Abs(b.center.x) < 150f && Mathf.Abs(b.center.z) < 150f && score > bestScore) { bestScore = score; best = b.center; }
            }
            log.AppendLine($"[đường] chọn {best} (điểm {bestScore:F1})");
            return best;
        }

        // ───────────────────────── Nước ─────────────────────────

        private static void WaterSet(string dir, string tag, StringBuilder log)
        {
            Rig f = Setup("frontier", 1, log);
            try
            {
                var poses = new (string, Vector3, Vector3)[]
                {
                    ("river_near", new Vector3(-8f, 3.2f, 150f), new Vector3(2f, -0.5f, 178f)),
                    ("river_mid", new Vector3(-16f, 9f, 118f), new Vector3(-4f, -1f, 172f)),
                    ("river_far", new Vector3(-30f, 14f, 40f), new Vector3(-4f, 0f, 172f)),
                };
                foreach (var p in poses)
                {
                    Pose(f, p.Item2, p.Item3);
                    foreach (double clock in new[] { Day, Night })
                    {
                        string when = clock == Day ? "day" : "night";
                        Shot(f, dir, tag, p.Item1 + "_" + when, clock, "sunny", 0f, 0f, log);
                        WaterMetrics(f, p.Item1 + "_" + when, log);
                    }
                }
            }
            finally { Teardown(f); }

            Rig s = Setup("naval", 1, log);
            try
            {
                NavalOcean ocean = Object.FindFirstObjectByType<NavalOcean>(FindObjectsInactive.Include);
                if (ocean != null)
                {
                    ocean.gameObject.SetActive(true);
                    ocean.SetReferences(null, s.Loader);
                    ocean.EnsureBuilt();
                    if (s.Map.WaterObject != null) s.Map.WaterObject.SetActive(false);
                    var mr = ocean.GetComponent<MeshRenderer>();
                    if (mr != null) mr.enabled = true;
                    ocean.transform.position = Vector3.zero;
                }
                Pose(s, new Vector3(0f, 9f, 0f), new Vector3(60f, 0f, 140f));
                Shot(s, dir, tag, "naval_day", Day, "sunny", 0f, 0f, log);
                Shot(s, dir, tag, "naval_night", Night, "sunny", 0f, 0f, log);
                Pose(s, new Vector3(0f, 9f, 0f), new Vector3(0f, -1f, 25f));
                Shot(s, dir, tag, "naval_down_day", Day, "sunny", 0f, 0f, log);
                Shot(s, dir, tag, "naval_down_night", Night, "sunny", 0f, 0f, log);
            }
            finally { Teardown(s); }
        }

        /// <summary>
        /// Màu nước theo độ sâu: tia từng pixel cắt mặt phẳng nước, độ sâu = mực nước − cao độ địa hình. Báo H/S trung bình
        /// vùng nông (&lt; 0,7 m) và sâu (&gt; 2,5 m) và tỉ lệ pixel nông có H 80–150° và S &gt; 0,35 ("xanh lá bão hoà").
        /// </summary>
        private static void WaterMetrics(Rig r, string view, StringBuilder log)
        {
            if (r.Map.WaterObject == null) return;
            Renderer rain = r.Weather != null && r.Weather.Rain != null ? r.Weather.Rain.GetComponent<Renderer>() : null;
            bool rainOn = rain != null && rain.enabled;
            if (rain != null) rain.enabled = false;
            Color32[] px = Grab(r);
            if (rain != null) rain.enabled = rainOn;
            float wy = r.Map.WaterObject.transform.position.y;
            Physics.SyncTransforms();
            double sr = 0, sg = 0, sb = 0, dr = 0, dg = 0, db = 0;
            int ns = 0, nd = 0, greenSat = 0;
            for (int y = 0; y < Height; y += 3)
            {
                for (int x = 0; x < Width; x += 3)
                {
                    Ray ray = r.Cam.ScreenPointToRay(new Vector3(x + 0.5f, y + 0.5f, 0f));
                    if (ray.direction.y >= -1e-3f) continue;
                    float t = (wy - ray.origin.y) / ray.direction.y;
                    if (t <= 0f || t > 400f) continue;
                    if (Physics.Raycast(ray, t - 0.01f)) continue;
                    Vector3 p = ray.origin + ray.direction * t;
                    float depth = wy - Ground(r, p);
                    Color32 c = px[y * Width + x];
                    if (depth > 0f && depth < 0.7f)
                    {
                        ns++; sr += c.r; sg += c.g; sb += c.b;
                        Color.RGBToHSV(new Color(c.r / 255f, c.g / 255f, c.b / 255f), out float h, out float s, out _);
                        if (h * 360f >= 80f && h * 360f <= 150f && s > 0.35f) greenSat++;
                    }
                    else if (depth > 2.5f)
                    {
                        nd++; dr += c.r; dg += c.g; db += c.b;
                    }
                }
            }
            string shallow = "-", deep = "-";
            if (ns > 0)
            {
                Color.RGBToHSV(new Color((float)(sr / ns / 255.0), (float)(sg / ns / 255.0), (float)(sb / ns / 255.0)), out float h, out float s, out float v);
                shallow = $"H {h * 360f:F0}° S {s:F2} V {v:F2} (n={ns}), xanh-lá-bão-hoà {100.0 * greenSat / ns:F0}%";
            }
            if (nd > 0)
            {
                Color.RGBToHSV(new Color((float)(dr / nd / 255.0), (float)(dg / nd / 255.0), (float)(db / nd / 255.0)), out float h, out float s, out float v);
                deep = $"H {h * 360f:F0}° S {s:F2} V {v:F2} (n={nd})";
            }
            log.AppendLine($"[đo nước {view}] nông: {shallow}; sâu: {deep}");
        }

        // ───────────────────────── Cỏ ─────────────────────────

        private static void GrassSet(string dir, string tag, float wet60, float fill60, StringBuilder log)
        {
            foreach (string mapId in new[] { "frontier", "alamein", "normandy" })
            {
                Rig r = Setup(mapId, 1, log);
                try
                {
                    PoseOnMeadow(r, log);
                    if (mapId == "frontier")
                    {
                        Shot(r, dir, tag, "grass_frontier_day", Day, "sunny", 0f, 0f, log);
                        Shot(r, dir, tag, "grass_frontier_sunset", Sunset, "sunny", 0f, 0f, log);
                        Shot(r, dir, tag, "grass_frontier_storm", Day, "storm", wet60, fill60, log);
                    }
                    else if (mapId == "alamein")
                    {
                        Shot(r, dir, tag, "grass_alamein_day", Day, "sunny", 0f, 0f, log);
                        Vector3 p = r.Cam.transform.position;
                        Pose(r, new Vector3(p.x, Ground(r, p) + 0.55f, p.z), p + r.Cam.transform.forward * 8f - Vector3.up * 1.2f);
                        Shot(r, dir, tag, "grass_alamein_low", Day, "sunny", 0f, 0f, log);
                    }
                    else
                    {
                        Shot(r, dir, tag, "grass_normandy_rain", Day, "rain", 0.75f, 0.6f, log);
                    }
                    GrassMetrics(r, mapId, log);
                }
                finally { Teardown(r); }
            }
        }

        private static void GrassMetrics(Rig r, string mapId, StringBuilder log)
        {
            if (r.Grass == null) return;
            Prepare(r, Day, "sunny", 0f, 0f);
            foreach (TenTides.Settings.GraphicsQuality q in new[] { TenTides.Settings.GraphicsQuality.High, TenTides.Settings.GraphicsQuality.Medium, TenTides.Settings.GraphicsQuality.Low })
            {
                r.Grass.SetQuality(q);
                var lay = r.Grass.Layout;
                Mesh mn = GrassField.CreateClumpMesh(lay.NearBlades);
                Mesh mf = GrassField.CreateClumpMesh(lay.FarBlades);
                long triN = (long)r.Grass.NearInstances * (mn.triangles.Length / 3);
                long triF = (long)r.Grass.FarInstances * (mf.triangles.Length / 3);
                log.AppendLine($"[cỏ {mapId} {q}] instance gần {r.Grass.NearInstances} (×{lay.NearBlades} lá, {mn.triangles.Length / 3} tam giác/khóm) + xa {r.Grass.FarInstances} " +
                               $"(×{lay.FarBlades} lá, {mf.triangles.Length / 3} tam giác/khóm); tổng {r.Grass.NearInstances + r.Grass.FarInstances} khóm, {triN + triF} tam giác, {mn.vertexCount * (long)r.Grass.NearInstances + mf.vertexCount * (long)r.Grass.FarInstances} đỉnh");
                Object.DestroyImmediate(mn);
                Object.DestroyImmediate(mf);
            }
            r.Grass.SetQuality(TenTides.Settings.GraphicsQuality.High);
            if (mapId == "frontier")
            {
                double on = double.MaxValue, off = double.MaxValue;
                r.Grass.Visible = true; TimeFrames(r, 6);
                for (int round = 0; round < 3; round++)
                {
                    r.Grass.Visible = true; on = Math.Min(on, TimeFrames(r, 10));
                    r.Grass.Visible = false; off = Math.Min(off, TimeFrames(r, 10));
                }
                r.Grass.Visible = true;
                log.AppendLine($"[cỏ GPU thô {mapId}] khung có cỏ {on:F1} ms, không cỏ {off:F1} ms (Edit mode nền, chỉ tham khảo)");
            }
        }

        // ───────────────────────── Hạ tầng dựng cảnh ─────────────────────────

        private static (float, float) Rain60()
        {
            WeatherLevels storm = AtmosphereMath.LevelsFor("storm", "temperate");
            float wet = 0f, fill = 0f;
            for (int i = 0; i < 600; i++)
            {
                wet = WetnessMath.Step(wet, WetnessMath.Target(in storm), 0.1f);
                fill = PuddleMath.Step(fill, PuddleMath.RainFor(in storm), 0.1f);
            }
            return (wet, fill);
        }

        private static Rig Setup(string mapId, uint seed, StringBuilder log)
        {
            var rig = new Rig
            {
                MapId = mapId,
                Loader = Object.FindFirstObjectByType<RoomMapLoader>(),
                Atmo = Object.FindFirstObjectByType<AtmosphereController>(),
                Grass = Object.FindFirstObjectByType<GrassField>(),
                Weather = Object.FindFirstObjectByType<AtmosphereWeather>(),
            };
            if (rig.Loader == null || rig.Atmo == null) throw new InvalidOperationException("Cảnh thiếu RoomMapLoader/AtmosphereController");
            rig.Cam = new SerializedObject(rig.Atmo).FindProperty("viewCamera").objectReferenceValue as Camera ?? Camera.main;
            if (rig.Cam == null) throw new InvalidOperationException("Cảnh thiếu camera chính");
            foreach (Behaviour b in rig.Cam.GetComponents<Behaviour>())
            {
                if (b != null && b.GetType().FullName != null && b.GetType().FullName.Contains("Cinemachine")) b.enabled = false;
            }
            var options = (MapVisualOptions)typeof(RoomMapLoader)
                .GetMethod("BuildVisualOptions", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(rig.Loader, null);
            rig.Map = MapLoader.Load(mapId, seed, options);
            rig.Biome = rig.Map.Meta != null ? rig.Map.Meta.biome : "temperate";
            typeof(RoomMapLoader).GetField("_currentMap", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(rig.Loader, rig.Map);
            foreach (TerrainTexturer t in Object.FindObjectsByType<TerrainTexturer>(FindObjectsSortMode.None)) t.Apply(rig.Map);
            if (rig.Grass != null)
            {
                var sw = Stopwatch.StartNew();
                rig.Grass.BuildNow(rig.Map);
                sw.Stop();
                log.AppendLine($"[cỏ] {mapId}: nướng bản đồ {sw.Elapsed.TotalMilliseconds:F1} ms CPU");
            }
            rig.Atmo.BindMap(rig.Map);
            rig.Rt = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 1 };
            rig.Rt.Create();
            rig.Readback = new Texture2D(Width, Height, TextureFormat.RGBA32, false, false);
            rig.Cam.targetTexture = rig.Rt;
            rig.Cam.aspect = (float)Width / Height;
            return rig;
        }

        private static void Teardown(Rig rig)
        {
            if (rig == null) return;
            if (rig.Cam != null) rig.Cam.targetTexture = null;
            if (rig.Atmo != null) rig.Atmo.BindMap(null);
            if (rig.Loader != null) typeof(RoomMapLoader).GetField("_currentMap", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(rig.Loader, null);
            TerrainPuddleLayers.Clear();
            rig.Map?.Dispose();
            if (rig.Rt != null) { rig.Rt.Release(); Object.DestroyImmediate(rig.Rt); }
            if (rig.Readback != null) Object.DestroyImmediate(rig.Readback);
        }

        private static void Pose(Rig rig, Vector3 pos, Vector3 lookAt)
        {
            rig.Cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(lookAt - pos, Vector3.up));
            rig.Cam.fieldOfView = 62f;
        }

        private static float Ground(Rig rig, Vector3 p)
        {
            Terrain t = rig.Map.Terrain;
            return t != null ? t.SampleHeight(p) + t.transform.position.y : 0f;
        }

        /// <summary>Cao độ mặt trên cùng (khối/đường/địa hình) tại (x, z).</summary>
        private static float SurfaceY(Rig rig, Vector3 p)
        {
            Physics.SyncTransforms();
            if (Physics.Raycast(new Vector3(p.x, 400f, p.z), Vector3.down, out RaycastHit h, 800f)) return h.point.y;
            return Ground(rig, p);
        }

        private static void PoseOnMeadow(Rig rig, StringBuilder log)
        {
            var mask = typeof(GrassField).GetField("_maskTex", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(rig.Grass) as Texture2D;
            Terrain terrain = rig.Map.Terrain;
            Vector3 best = Vector3.zero;
            float bestD = -1f;
            if (mask != null && terrain != null)
            {
                Vector3 tp = terrain.transform.position;
                Vector3 size = terrain.terrainData.size;
                Color32[] px = mask.GetPixels32();
                int res = mask.width;
                for (float z = -160f; z <= 160f; z += 8f)
                {
                    for (float x = -160f; x <= 160f; x += 8f)
                    {
                        float sum = 0f;
                        int cnt = 0;
                        for (float dz = -12f; dz <= 12f; dz += 3f)
                        {
                            for (float dx = -12f; dx <= 12f; dx += 3f)
                            {
                                int ix = Mathf.Clamp((int)((x + dx - tp.x) / size.x * res), 0, res - 1);
                                int iz = Mathf.Clamp((int)((z + dz - tp.z) / size.z * res), 0, res - 1);
                                sum += px[iz * res + ix].r / 255f;
                                cnt++;
                            }
                        }
                        float d = sum / cnt;
                        // Ưu tiên ô gần tâm khi mật độ bằng nhau (map có nhiều ô 1,0).
                        d -= (Mathf.Abs(x) + Mathf.Abs(z)) * 1e-5f;
                        if (d > bestD) { bestD = d; best = new Vector3(x, 0f, z); }
                    }
                }
            }
            Vector3 pos = best + new Vector3(-9f, 0f, -9f);
            Vector3 look = best + new Vector3(6f, 0f, 6f);
            pos.y = Ground(rig, pos) + 1.7f;
            look.y = Ground(rig, look) + 0.2f;
            Pose(rig, pos, look);
            log.AppendLine($"[góc cỏ {rig.MapId}] mật độ ô tốt nhất {bestD:F2} tại {best}; cam {pos} → {look}");
        }

        private static RenderTexture _skyCube;
        private static Camera _cubeCam;

        /// <summary>Probe realtime không render ở Edit mode nền: chụp vòm trời hiện tại vào cubemap làm phản chiếu mặc định (như probe trong trận).</summary>
        private static void EmulateSkyProbe()
        {
            if (_skyCube == null)
            {
                _skyCube = new RenderTexture(128, 128, 16, RenderTextureFormat.ARGBHalf) { dimension = TextureDimension.Cube, useMipMap = true, autoGenerateMips = true, hideFlags = HideFlags.DontSave };
                _skyCube.Create();
                var go = new GameObject("WT_SkyCubeCam") { hideFlags = HideFlags.HideAndDontSave };
                _cubeCam = go.AddComponent<Camera>();
                _cubeCam.enabled = false;
                _cubeCam.cullingMask = 0;
                _cubeCam.clearFlags = CameraClearFlags.Skybox;
                _cubeCam.allowHDR = true;
                _cubeCam.nearClipPlane = 0.1f;
                _cubeCam.farClipPlane = 5000f;
            }
            _cubeCam.transform.position = Vector3.up * 30f;
            _cubeCam.RenderToCubemap(_skyCube, 63);
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
            RenderSettings.customReflectionTexture = _skyCube;
            RenderSettings.reflectionIntensity = 0.85f;
        }

        private static void Prepare(Rig rig, double clock, string weather, float wet, float fill)
        {
            rig.Atmo.Snap(clock, weather, rig.Biome);
            rig.Atmo.SetSurfaceWater(wet, fill);
            EmulateSkyProbe();
            if (rig.Weather != null && rig.Weather.Rain != null) rig.Weather.Rain.Simulate(1.0f, true, true);
            for (int i = 0; i < 4; i++) rig.Cam.Render();
        }

        private static Color32[] Grab(Rig rig)
        {
            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = rig.Rt;
            rig.Readback.ReadPixels(new Rect(0, 0, Width, Height), 0, 0, false);
            rig.Readback.Apply(false);
            RenderTexture.active = prev;
            return rig.Readback.GetPixels32();
        }

        private static void Shot(Rig rig, string dir, string tag, string name, double clock, string weather, float wet, float fill, StringBuilder log)
        {
            Prepare(rig, clock, weather, wet, fill);
            Grab(rig);
            string path = Path.Combine(dir, $"{tag}_{name}.png");
            File.WriteAllBytes(path, rig.Readback.EncodeToPNG());
            log.AppendLine($"{tag}_{name}: clock={clock} weather={weather} wet={Shader.GetGlobalFloat("_TT_Wetness"):F2} puddle={Shader.GetGlobalFloat(PuddleState.PuddleId):F2} → {path}");
        }

        private static float Luma(Color32 c) => (0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b) / 255f;

        private static double TimeFrames(Rig rig, int frames)
        {
            for (int i = 0; i < 3; i++) rig.Cam.Render();
            Sync(rig);
            var sw = Stopwatch.StartNew();
            for (int i = 0; i < frames; i++)
            {
                rig.Cam.Render();
                Sync(rig);
            }
            sw.Stop();
            return sw.Elapsed.TotalMilliseconds / frames;
        }

        private static void Sync(Rig rig)
        {
            AsyncGPUReadbackRequest req = AsyncGPUReadback.Request(rig.Rt, 0, 0, 1, 0, 1, 0, 1);
            req.WaitForCompletion();
        }
    }
}
