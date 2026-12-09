using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using TenTides.GrassView;
using TenTides.Map;
using TenTides.TerrainView;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace TenTides.AtmosphereView.Editor
{
    /// <summary>
    /// Ảnh kiểm tra trời bình minh/trưa/hoàng hôn (B-VIS-6): chạy nền bằng
    /// <c>SKY_SHOTS_DIR=&lt;thư mục&gt; unity_exec.sh &lt;worktree&gt; TenTides.EditorTools.Shots.SkyShots.Run</c>.
    /// Mở cảnh P2_Battle (không lưu), nạp bản đồ như trong trận, đặt camera ở phía lưng một cụm cây dày nhìn về phía mặt trời
    /// (để thấy tia nắng xuyên tán cây) rồi chụp 3 giờ × 2 map bằng camera chính của cảnh vào RenderTexture → PNG.
    /// Tệp mốc "…_norays" tắt tia nắng để so sánh; thư mục mặc định Temp/SkyShots.
    /// </summary>
    public static class SkyShotRunner
    {
        private const int Width = 1600;
        private const int Height = 900;

        private sealed class Rig
        {
            public RoomMapLoader Loader;
            public AtmosphereController Atmo;
            public GrassField Grass;
            public Camera Cam;
            public AtmosphereWeather Weather;
            public LoadedMap Map;
            public RenderTexture Rt;
            public Texture2D Readback;
            public string Biome;
        }

        /// <summary>Giờ chụp (clock 0–1): bình minh, trưa, hoàng hôn.</summary>
        public static readonly double[] Hours = { 0.04, 0.42, 0.79 };
        public static readonly string[] HourNames = { "dawn", "noon", "dusk" };

        /// <summary>Chụp cả hai map, mọi giờ, kèm bản không tia và số đo.</summary>
        public static void Run()
        {
            string dir = OutDir();
            var log = new StringBuilder();
            int code = 0;
            try
            {
                EditorSceneManager.OpenScene("Assets/Scenes/P2_Battle.unity", OpenSceneMode.Single);
                foreach (string mapId in new[] { "normandy", "frontier" })
                {
                    Rig r = Setup(mapId, 1);
                    try
                    {
                        Vector3 focus = DensestTrees(r.Map, out int count);
                        log.AppendLine($"[{mapId}] cụm cây dày nhất ở {focus} ({count} cây trong 16 m)");
                        for (int i = 0; i < Hours.Length; i++)
                        {
                            PoseTowardSun(r, focus, Hours[i], i == 1);
                            string name = $"{mapId}_{HourNames[i]}";
                            Shot(r, dir, name, Hours[i], "sunny", log);
                            if (i != 1)
                            {
                                GodRaysHook.Enabled = false;
                                Shot(r, dir, name + "_norays", Hours[i], "sunny", log);
                                GodRaysHook.Enabled = true;
                            }
                        }
                        // Cùng góc bình minh trời nhiều mây / sương: tia phải tắt dần.
                        PoseTowardSun(r, focus, Hours[0], false);
                        Shot(r, dir, $"{mapId}_dawn_cloudy", Hours[0], "cloudy", log);
                        Shot(r, dir, $"{mapId}_dawn_fog", Hours[0], "fog", log);
                        // Chi phí: bình minh có/không tia (CPU + chờ GPU xong), 3 lần đo lấy giá trị nhỏ nhất.
                        PoseTowardSun(r, focus, Hours[0], false);
                        r.Atmo.Snap(Hours[0], "sunny", r.Biome);
                        double on = double.MaxValue, off = double.MaxValue;
                        for (int round = 0; round < 4; round++)
                        {
                            GodRaysHook.Enabled = true;
                            on = Math.Min(on, TimeFrames(r, 30));
                            GodRaysHook.Enabled = false;
                            off = Math.Min(off, TimeFrames(r, 30));
                        }
                        GodRaysHook.Enabled = true;
                        log.AppendLine($"[đo] {mapId} bình minh 1600×900: có tia {on:F2} ms/khung, không tia {off:F2} ms/khung, chênh {on - off:F2} ms (mẫu {GodRaysHook.Samples()}, enqueue {GodRaysHook.EnqueueCount})");
                    }
                    finally
                    {
                        GodRaysHook.Enabled = true;
                        Teardown(r);
                    }
                }
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                log.AppendLine("LỖI: " + e);
                code = 1;
            }
            File.WriteAllText(Path.Combine(dir, "skyshots.txt"), log.ToString());
            Debug.Log("[SkyShots]\n" + log);
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        /// <summary>
        /// Tạo (một lần) Resources/TenTidesGodRays.mat trỏ tới shader tia nắng để bản build giữ shader (shader chỉ dùng qua code
        /// không được đưa vào build). Chạy: unity_exec.sh … TenTides.EditorTools.Shots.SkyShots.CreateAssets
        /// </summary>
        public static void CreateGodRaysMaterial()
        {
            const string folder = "Assets/Scripts/Atmosphere/Resources";
            const string path = folder + "/TenTidesGodRays.mat";
            Shader shader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Shaders/Sky/TenTidesGodRays.shader");
            if (shader == null) throw new InvalidOperationException("Thiếu shader tia nắng");
            if (!AssetDatabase.IsValidFolder(folder)) AssetDatabase.CreateFolder("Assets/Scripts/Atmosphere", "Resources");
            if (AssetDatabase.LoadAssetAtPath<Material>(path) == null)
            {
                AssetDatabase.CreateAsset(new Material(shader) { name = "TenTidesGodRays" }, path);
            }
            AssetDatabase.SaveAssets();
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }

        private static string OutDir()
        {
            string dir = Environment.GetEnvironmentVariable("SKY_SHOTS_DIR");
            if (string.IsNullOrEmpty(dir)) dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../Temp/SkyShots"));
            Directory.CreateDirectory(dir);
            return dir;
        }

        /// <summary>Cụm cây dày nhất (nhiều cây nhất trong bán kính 16 m), trả vị trí Unity ở tâm cụm.</summary>
        private static Vector3 DensestTrees(LoadedMap map, out int best)
        {
            TreePlacement[] trees = map.Placements != null ? map.Placements.trees : null;
            best = 0;
            if (trees == null || trees.Length == 0) return Vector3.zero;
            int bestIdx = 0;
            for (int i = 0; i < trees.Length; i++)
            {
                int n = 0;
                for (int j = 0; j < trees.Length; j++)
                {
                    float dx = trees[i].x - trees[j].x, dz = trees[i].z - trees[j].z;
                    if (dx * dx + dz * dz < 256f) n++;
                }
                if (n > best) { best = n; bestIdx = i; }
            }
            TreePlacement t = trees[bestIdx];
            return new Vector3(-t.x, t.y, t.z);
        }

        private static float GroundY(LoadedMap map, float ux, float uz)
        {
            if (map.Terrain == null) return 0f;
            return map.Terrain.SampleHeight(new Vector3(ux, 0f, uz)) + map.Terrain.transform.position.y;
        }

        /// <summary>Đặt camera sau cụm cây (phía ngược mặt trời) nhìn về phía mặt trời; ban ngày cao thì nhìn ngang.</summary>
        private static void PoseTowardSun(Rig r, Vector3 focus, double clock, bool level)
        {
            AtmosphereSnapshot s = AtmosphereMath.Compute(clock, "sunny", r.Biome);
            Vector3 sun = new Vector3(-s.SunDir.x, s.SunDir.y, s.SunDir.z).normalized;
            Vector3 flat = new Vector3(sun.x, 0f, sun.z).normalized;
            Vector3 right = Vector3.Cross(Vector3.up, flat);
            Vector3 pos = focus;
            Vector3 look = flat;
            // Dịch ngang dần (±3 m) cho tới khi tầm nhìn về phía mặt trời không dính thân cây/nhà trong 6 m.
            for (int i = 0; i < 9; i++)
            {
                float lateral = ((i + 1) / 2) * 3f * (i % 2 == 0 ? 1f : -1f);
                pos = focus - flat * 26f + right * lateral;
                pos.y = GroundY(r.Map, pos.x, pos.z) + 1.7f;
                look = level ? flat : new Vector3(flat.x, Mathf.Min(sun.y / Mathf.Max(0.001f, flat.magnitude), 0.3f), flat.z);
                if (!Physics.Raycast(pos, look.normalized, 6f)) break;
            }
            r.Cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(look.normalized, Vector3.up));
            r.Cam.fieldOfView = 62f;
        }

        private static Rig Setup(string mapId, uint seed)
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
            if (rig.Grass != null) rig.Grass.BuildNow(rig.Map);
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
            rig.Map?.Dispose();
            if (rig.Rt != null) { rig.Rt.Release(); Object.DestroyImmediate(rig.Rt); }
            if (rig.Readback != null) Object.DestroyImmediate(rig.Readback);
        }

        private static void Shot(Rig rig, string dir, string name, double clock, string weather, StringBuilder log)
        {
            rig.Atmo.Snap(clock, weather, rig.Biome);
            for (int i = 0; i < 4; i++) rig.Cam.Render();
            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = rig.Rt;
            rig.Readback.ReadPixels(new Rect(0, 0, Width, Height), 0, 0, false);
            rig.Readback.Apply(false);
            RenderTexture.active = prev;
            string path = Path.Combine(dir, name + ".png");
            File.WriteAllBytes(path, rig.Readback.EncodeToPNG());
            Vector3 f = rig.Cam.transform.forward;
            log.AppendLine($"{name}: clock={clock} weather={weather} cam={rig.Cam.transform.position} fwd={f} sunY={rig.Atmo.Current.SunDir.y:F2} " +
                           $"rays={GodRaysHook.LastStrength:F3} enq={GodRaysHook.EnqueueCount} far={rig.Cam.farClipPlane} → {path}");
        }

        /// <summary>Thời gian trung bình một khung (CPU + chờ GPU xong) ở camera hiện tại.</summary>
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
