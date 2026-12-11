using System;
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

namespace TenTides.EditorTools.WaterGrassShots
{
    /// <summary>
    /// Ảnh + số đo trước/sau cho nước sông, biển, vũng nước và cỏ (wave L vis-water-grass). Sao chép logic dựng cảnh của
    /// Atmosphere/Editor/EnvShotRunner.cs và Shots/Puddles/PuddleShots.cs: mở P2_Battle (không lưu), nạp map như trong trận,
    /// đặt giờ/thời tiết bằng AtmosphereController.Snap, render vào RenderTexture rồi ghi PNG.
    /// Chạy: <c>WG_TAG=before|after WG_DIR=&lt;thư mục&gt; unity_exec.sh &lt;worktree&gt; TenTides.EditorTools.WaterGrassShots.WaterGrassShots.Run</c>.
    /// Số đo ghi vào &lt;WG_DIR&gt;/&lt;tag&gt;_metrics.txt.
    /// </summary>
    public static class WaterGrassShots
    {
        private const int Width = 1280;
        private const int Height = 720;
        private const double Day = 0.42;
        private const double Sunset = 0.75;
        private const double Night = 0.9;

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
        }

        public static void Run()
        {
            string tag = Environment.GetEnvironmentVariable("WG_TAG");
            if (string.IsNullOrEmpty(tag)) tag = "after";
            string dir = Environment.GetEnvironmentVariable("WG_DIR");
            if (string.IsNullOrEmpty(dir)) dir = "/Users/haingo/tt-work/orch/wave-l/vis-water-grass/shots";
            Directory.CreateDirectory(dir);
            var log = new StringBuilder();
            int code = 0;
            try
            {
                EditorSceneManager.OpenScene("Assets/Scenes/P2_Battle.unity", OpenSceneMode.Single);
                (float wet60, float fill60) = Rain60();
                log.AppendLine($"[kịch bản] mưa to 60 s: ướt {wet60:F2}, vũng {fill60:F2}");

                Rig f = Setup("frontier", 1, log);
                try
                {
                    // Sông Frontier (cùng góc EnvShots river_frontier_*).
                    Pose(f, new Vector3(-16f, 9f, 118f), new Vector3(-4f, -1f, 172f));
                    Shot(f, dir, tag, "river_frontier_day", Day, "sunny", 0f, 0f, log);
                    Shot(f, dir, tag, "river_frontier_sunset", Sunset, "sunny", 0f, 0f, log);
                    // Nhìn xiên thấp gần mép nước: Fresnel + bọt bờ + đáy nông.
                    Pose(f, new Vector3(-8f, 3.2f, 150f), new Vector3(2f, -0.5f, 178f));
                    Shot(f, dir, tag, "river_frontier_close_day", Day, "sunny", 0f, 0f, log);
                    Shot(f, dir, tag, "river_frontier_close_night", Night, "sunny", 0f, 0f, log);

                    // Đồng cỏ: điểm có cỏ dày nhất gần tâm bản đồ.
                    PoseOnMeadow(f, log);
                    Shot(f, dir, tag, "grass_frontier_day", Day, "sunny", 0f, 0f, log);
                    Shot(f, dir, tag, "grass_frontier_sunset", Sunset, "sunny", 0f, 0f, log);
                    Shot(f, dir, tag, "grass_frontier_storm", Day, "storm", wet60, fill60, log);
                    // Nhìn ngang hướng gió bão (thấy cỏ rạp).
                    Vector3 cp = f.Cam.transform.position;
                    Vector2 wd = new Vector2(0.69f, 0.73f).normalized;
                    Vector3 side = cp + new Vector3(-wd.y, 0f, wd.x) * 10f;
                    side.y = Ground(f, side) + 0.3f;
                    Pose(f, cp + Vector3.down * 0.9f, side);
                    Shot(f, dir, tag, "grass_frontier_storm_side", Day, "storm", wet60, fill60, log);
                    Shot(f, dir, tag, "grass_frontier_calm_side", Day, "sunny", 0f, 0f, log);
                    PoseOnMeadow(f, log);
                    GrassMetrics(f, log);
                }
                finally
                {
                    Teardown(f);
                }

                Rig n = Setup("normandy", 1, log);
                try
                {
                    // Làng Saint-Laurent (cùng góc PuddleShots normandy_*).
                    Pose(n, new Vector3(64f, 20.4f, -114f), new Vector3(72f, 18.6f, -84f));
                    Shot(n, dir, tag, "puddle_normandy_night_dry", Night, "cloudy", 0f, 0f, log);
                    Shot(n, dir, tag, "puddle_normandy_night_rain60s", Night, "storm", wet60, fill60, log);
                    Shot(n, dir, tag, "puddle_normandy_day_rain60s", Day, "storm", wet60, fill60, log);
                    PuddleMetrics(n, dir, tag, "street", wet60, fill60, log);
                    // Cận mép vũng sát tường nhà.
                    Pose(n, new Vector3(70f, 20.2f, -98f), new Vector3(71f, 18.4f, -88f));
                    Shot(n, dir, tag, "puddle_normandy_wall_day_rain60s", Day, "storm", wet60, fill60, log);
                    Shot(n, dir, tag, "puddle_normandy_wall_night_rain60s", Night, "storm", wet60, fill60, log);
                    PuddleMetrics(n, dir, tag, "wall", wet60, fill60, log);
                    // Bờ biển Omaha (nước biển trên map battle = shader sông).
                    Pose(n, new Vector3(100f, 3.2f, 139f), new Vector3(40f, 0.2f, 168f));
                    Shot(n, dir, tag, "shore_normandy_day", Day, "sunny", 0f, 0f, log);
                }
                finally
                {
                    Teardown(n);
                }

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
                        log.AppendLine($"[biển] NavalOcean shader={(ocean.OceanMaterial != null ? ocean.OceanMaterial.shader.name : "-")}");
                    }
                    else log.AppendLine("[biển] KHÔNG thấy NavalOcean trong cảnh");
                    Pose(s, new Vector3(0f, 9f, 0f), new Vector3(60f, 0f, 140f));
                    Shot(s, dir, tag, "naval_day", Day, "sunny", 0f, 0f, log);
                    Shot(s, dir, tag, "naval_sunset", Sunset, "sunny", 0f, 0f, log);
                    Shot(s, dir, tag, "naval_night", Night, "sunny", 0f, 0f, log);
                    Pose(s, new Vector3(0f, 9f, 0f), new Vector3(0f, -1f, 25f));
                    Shot(s, dir, tag, "naval_down_day", Day, "sunny", 0f, 0f, log);
                }
                finally
                {
                    Teardown(s);
                }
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
            File.WriteAllText(Path.Combine(dir, tag + "_metrics.txt"), log.ToString());
            Debug.Log("[WaterGrassShots]\n" + log);
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        /// <summary>Chẩn đoán probe phản chiếu trời ở Edit mode (probe có render theo giờ không).</summary>
        public static void ProbeDiag()
        {
            var log = new StringBuilder();
            try
            {
                EditorSceneManager.OpenScene("Assets/Scenes/P2_Battle.unity", OpenSceneMode.Single);
                Rig n = Setup("normandy", 1, log);
                try
                {
                    n.Atmo.Snap(Day, "cloudy", n.Biome);
                    ReflectionProbe p = n.Atmo.SkyProbe;
                    log.AppendLine($"probe={(p != null)} realtimeQS={QualitySettings.realtimeReflectionProbes} defMode={RenderSettings.defaultReflectionMode} custom={RenderSettings.customReflectionTexture}");
                    foreach (double c in new[] { Day, Night })
                    {
                        Prepare(n, c, "cloudy", 0f, 0f);
                        p = n.Atmo.SkyProbe;
                        int id = p != null ? p.RenderProbe() : -1;
                        int k = 0;
                        while (p != null && !p.IsFinishedRendering(id) && k < 20) { n.Cam.Render(); k++; }
                        Texture t = p != null ? (p.realtimeTexture != null ? (Texture)p.realtimeTexture : p.texture) : null;
                        string avg = "-";
                        if (t != null) avg = t.width + "px " + t.GetType().Name;
                        var sh = RenderSettings.ambientProbe;
                        var outc = new Color[1];
                        sh.Evaluate(new[] { Vector3.up }, outc);
                        log.AppendLine($"clock {c}: finished={(p != null && p.IsFinishedRendering(id))} sau {k} khung, tex={t} {avg}, SH(up)={outc[0]}, " +
                                       $"rtTex={(p != null ? p.realtimeTexture : null)} bakedTex={(p != null ? p.bakedTexture : null)}");
                    }
                }
                finally { Teardown(n); }
            }
            catch (Exception e) { log.AppendLine("LỖI " + e); }
            File.WriteAllText("/Users/haingo/tt-work/orch/wave-l/vis-water-grass/probe_diag.txt", log.ToString());
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }

        /// <summary>Độ ướt và mức vũng sau 60 s bão từ khô (bước 0,1 s như AtmosphereController).</summary>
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

        /// <summary>Tìm ô 24 m có mật độ cỏ (mặt nạ R) trung bình cao nhất trong 160 m quanh tâm; đứng mép ô nhìn qua.</summary>
        private static void PoseOnMeadow(Rig rig, StringBuilder log)
        {
            var mask = typeof(GrassField).GetField("_maskTex", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(rig.Grass) as Texture2D;
            Terrain terrain = rig.Map.Terrain;
            Vector3 best = new Vector3(0f, 0f, 0f);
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
                        if (d > bestD) { bestD = d; best = new Vector3(x, 0f, z); }
                    }
                }
            }
            Vector3 pos = best + new Vector3(-9f, 0f, -9f);
            Vector3 look = best + new Vector3(6f, 0f, 6f);
            pos.y = Ground(rig, pos) + 1.7f;
            look.y = Ground(rig, look) + 0.2f;
            Pose(rig, pos, look);
            log.AppendLine($"[góc cỏ] mật độ ô tốt nhất {bestD:F2} tại {best}; cam {pos} → {look}");
        }

        private static RenderTexture _skyCube;
        private static Camera _cubeCam;

        /// <summary>
        /// Ở Edit mode chạy nền, reflection probe realtime của AtmosphereController KHÔNG bao giờ render (đã đo: probe_diag.txt,
        /// IsFinishedRendering = false sau 20 khung, texture null) nên mặt bóng phản chiếu skybox mặc định (trời ngày) kể cả ban
        /// đêm. Ảnh khi đó không giống trận thật. Ở đây chụp vòm trời hiện tại vào cubemap (như probe: chỉ skybox, HDR, 128 px,
        /// cường độ 0,85) và đặt làm phản chiếu mặc định, để ảnh trước/sau đều thấy đúng trời theo giờ.
        /// </summary>
        private static void EmulateSkyProbe()
        {
            if (_skyCube == null)
            {
                _skyCube = new RenderTexture(128, 128, 16, RenderTextureFormat.ARGBHalf) { dimension = TextureDimension.Cube, useMipMap = true, autoGenerateMips = true, hideFlags = HideFlags.DontSave };
                _skyCube.Create();
                var go = new GameObject("WG_SkyCubeCam") { hideFlags = HideFlags.HideAndDontSave };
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
            if (Environment.GetEnvironmentVariable("WG_NOPROBE") != "1") EmulateSkyProbe();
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
            log.AppendLine($"{tag}_{name}: clock={clock} weather={weather} wet={Shader.GetGlobalFloat("_TT_Wetness"):F2} " +
                           $"puddle={Shader.GetGlobalFloat(PuddleState.PuddleId):F2} wind={Shader.GetGlobalVector("_GrassWind")} → {path}");
        }

        private static float Luma(Color32 c) => (0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b) / 255f;

        /// <summary>
        /// Vũng: % pixel nửa dưới ảnh (mặt đường) đổi rõ khi bật vũng (so cùng khung, tắt hạt mưa); độ sáng trung bình và độ
        /// "xanh" (b − r) của nửa dưới lúc đêm khô / đêm mưa 60 s.
        /// </summary>
        private static void PuddleMetrics(Rig rig, string dir, string tag, string view, float wet, float fill, StringBuilder log)
        {
            Renderer rain = rig.Weather != null && rig.Weather.Rain != null ? rig.Weather.Rain.GetComponent<Renderer>() : null;
            bool rainOn = rain != null && rain.enabled;
            if (rain != null) rain.enabled = false;
            try
            {
                foreach (double clock in new[] { Night, Day })
                {
                    string when = clock == Night ? "đêm" : "ngày";
                    Prepare(rig, clock, "cloudy", 0f, 0f);
                    Color32[] dry = Grab(rig);
                    // Mức vũng ~0 (0,002: shader vẫn vào nhánh vũng, mặt nạ ≈ 0) để chỉ đếm pixel do VŨNG đổi, không đếm lớp
                    // ướt. Ảnh "before" chụp với 0 (code cũ không có nhánh nào khác khi _TT_Puddle nhỏ nên tương đương).
                    Prepare(rig, clock, "storm", wet, 0.002f);
                    Color32[] wetOnly = Grab(rig);
                    Prepare(rig, clock, "storm", wet, fill);
                    Shader.SetGlobalFloat(PuddleState.RippleId, 0f);
                    for (int i = 0; i < 2; i++) rig.Cam.Render();
                    Color32[] puddles = Grab(rig);
                    int rows = Height * 45 / 100;
                    int n = 0, hit = 0;
                    double lDry = 0, lWet = 0, lPud = 0, bDry = 0, bPud = 0;
                    for (int y = 0; y < rows; y++)
                    {
                        for (int x = 0; x < Width; x++)
                        {
                            int i = y * Width + x;
                            n++;
                            float a = Luma(dry[i]), b = Luma(wetOnly[i]), c = Luma(puddles[i]);
                            lDry += a; lWet += b; lPud += c;
                            bDry += (dry[i].b - dry[i].r) / 255.0;
                            bPud += (puddles[i].b - puddles[i].r) / 255.0;
                            int dr = puddles[i].r - wetOnly[i].r, dg = puddles[i].g - wetOnly[i].g, db = puddles[i].b - wetOnly[i].b;
                            if (dr * dr + dg * dg + db * db > 18 * 18) hit++;
                        }
                    }
                    double cover = 100.0 * hit / n;
                    double ratio = lPud / Math.Max(1e-6, lDry);
                    // Phủ hình học (không phụ thuộc ánh sáng): tia qua lưới pixel cắt địa hình (lặp điểm cố định từ mặt phẳng
                    // camera − 2 m), bỏ pixel bị hộp che trước; đếm điểm có PuddleMath.Mask ≥ 0,5. Chặn trên (bỏ qua mái che).
                    int gn = 0, gHit = 0;
                    float groundY = rig.Cam.transform.position.y - 2f;
                    Physics.SyncTransforms();
                    for (int y = 0; y < rows; y += 6)
                    {
                        for (int x = 0; x < Width; x += 6)
                        {
                            Ray ray = rig.Cam.ScreenPointToRay(new Vector3(x + 0.5f, y + 0.5f, 0f));
                            if (ray.direction.y >= -1e-3f) continue;
                            float t = (groundY - ray.origin.y) / ray.direction.y;
                            for (int it = 0; it < 4 && t > 0f && rig.Map.Terrain != null; it++)
                                t = (Ground(rig, ray.origin + ray.direction * t) - ray.origin.y) / ray.direction.y;
                            if (t <= 0f || t > 200f) continue;
                            if (Physics.Raycast(ray, out RaycastHit h, t) && h.normal.y < 0.9f) continue;
                            Vector3 p = ray.origin + ray.direction * t;
                            gn++;
                            if (PuddleMath.Mask(p.x, p.z, 1f, fill) >= 0.5f) gHit++;
                        }
                    }
                    if (gn > 0) log.AppendLine($"[đo vũng {view} {when}] phủ hình học (mặt nạ ≥ 0,5 trên mặt đường thấy được) {100.0 * gHit / gn:F1}% trên {gn} mẫu");
                    log.AppendLine($"[đo vũng {view} {when}] phủ vũng {cover:F1}% (ngưỡng ≤ 35%); sáng TB khô {lDry / n:F3}, ướt {lWet / n:F3}, " +
                                   $"ướt+vũng {lPud / n:F3} (= {ratio * 100:F0}% lúc khô, ngưỡng đêm ≤ 115%); xanh (b−r) khô {bDry / n:F3} → vũng {bPud / n:F3}");
                }
            }
            finally
            {
                if (rain != null) rain.enabled = rainOn;
            }
        }

        /// <summary>Cỏ: số instance từng vòng, thời gian khung có/không cỏ (CPU + chờ GPU) ở mức chất lượng hiện tại và Thấp.</summary>
        private static void GrassMetrics(Rig rig, StringBuilder log)
        {
            if (rig.Grass == null) return;
            Prepare(rig, Day, "sunny", 0f, 0f);
            MethodInfo setQ = typeof(GrassField).GetMethod("SetQuality", BindingFlags.Instance | BindingFlags.Public);
            object[] tiers = setQ != null ? new object[] { TenTides.Settings.GraphicsQuality.High, TenTides.Settings.GraphicsQuality.Low } : new object[] { null };
            foreach (object q in tiers)
            {
                if (q != null) setQ.Invoke(rig.Grass, new[] { q });
                double on = double.MaxValue, off = double.MaxValue;
                rig.Grass.Visible = true;
                TimeFrames(rig, 10);
                rig.Grass.Visible = false;
                TimeFrames(rig, 10);
                for (int round = 0; round < 4; round++)
                {
                    rig.Grass.Visible = true;
                    on = Math.Min(on, TimeFrames(rig, 15));
                    rig.Grass.Visible = false;
                    off = Math.Min(off, TimeFrames(rig, 15));
                }
                rig.Grass.Visible = true;
                log.AppendLine($"[đo cỏ {(q != null ? q.ToString() : "mặc định")}] instance gần {rig.Grass.NearInstances} + xa {rig.Grass.FarInstances} = " +
                               $"{rig.Grass.NearInstances + rig.Grass.FarInstances}; khung có cỏ {on:F3} ms, không cỏ {off:F3} ms, chênh {on - off:F3} ms ({Width}×{Height}, chờ GPU)");
            }
            if (setQ != null) setQ.Invoke(rig.Grass, new object[] { TenTides.Settings.GraphicsQuality.High });
        }

        private static double TimeFrames(Rig rig, int frames)
        {
            for (int i = 0; i < 4; i++) rig.Cam.Render();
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
