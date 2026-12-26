using System;
using System.Collections.Generic;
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
    /// Ảnh kiểm tra môi trường B-VIS-2..5 (chạy nền: unity_exec.sh … TenTides.EditorTools.Shots.EnvShots.Run).
    /// Mở cảnh P2_Battle (không lưu), nạp bản đồ bằng MapLoader với vật liệu của RoomMapLoader trong cảnh, gắn vân đất,
    /// cỏ và khí quyển như trong trận, rồi chụp bằng camera chính của cảnh vào RenderTexture → PNG. Đo thêm thời gian
    /// khung có/không sương theo độ cao và nước mới/cũ. Thư mục ảnh: biến môi trường TT_SHOTS_DIR (mặc định Temp/EnvShots).
    /// </summary>
    public static class EnvShotRunner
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

        public static void Run()
        {
            string dir = Environment.GetEnvironmentVariable("TT_SHOTS_DIR");
            if (string.IsNullOrEmpty(dir)) dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../Temp/EnvShots"));
            Directory.CreateDirectory(dir);
            var log = new StringBuilder();
            int code = 0;
            try
            {
                EditorSceneManager.OpenScene("Assets/Scenes/P2_Battle.unity", OpenSceneMode.Single);

                Rig n = Setup("normandy", 1);
                try
                {
                    // Bờ biển Omaha (Normandy không có sông trong dữ liệu xuất; đây là mép nước của map): 3 giờ trong ngày.
                    Pose(n, new Vector3(100f, 3.2f, 139f), new Vector3(40f, 0.2f, 168f));
                    Shot(n, dir, "shore_morning", 0.16, "sunny", log);
                    Shot(n, dir, "shore_noon", 0.42, "sunny", log);
                    Shot(n, dir, "shore_evening", 0.75, "sunny", log);
                    Shot(n, dir, "shore_rain", 0.42, "rain", log);
                    // Trước: nước URP Lit cũ (tấm kính), cùng góc/giờ.
                    MeshRenderer water = n.Map.WaterObject != null ? n.Map.WaterObject.GetComponent<MeshRenderer>() : null;
                    Material riverMat = water != null ? water.sharedMaterial : null;
                    Material oldMat = OldLitWater();
                    if (water != null)
                    {
                        water.sharedMaterial = oldMat;
                        Shot(n, dir, "shore_noon_BEFORE_litwater", 0.42, "sunny", log);
                        double litMs = TimeFrames(n, 40);
                        water.sharedMaterial = riverMat;
                        double riverMs = TimeFrames(n, 40);
                        log.AppendLine($"[đo] bờ biển trưa 1600×900: nước Lit cũ {litMs:F2} ms/khung, nước mới {riverMs:F2} ms/khung, chênh {riverMs - litMs:F2} ms");
                    }
                    Object.DestroyImmediate(oldMat);

                    // Đồi bao quát (điểm cao nhất map nhìn ra bãi và biển): 3 thời tiết + trước (sương Linear cũ).
                    Pose(n, new Vector3(-50f, 44f, -10f), new Vector3(10f, 0f, 130f));
                    Shot(n, dir, "hill_sunny", 0.42, "sunny", log);
                    Shot(n, dir, "hill_fog", 0.42, "fog", log);
                    Shot(n, dir, "hill_storm", 0.42, "storm", log);
                    HeightFogHook.Enabled = false;
                    Shot(n, dir, "hill_sunny_BEFORE_linearfog", 0.42, "sunny", log);
                    double offMs = TimeFrames(n, 40);
                    HeightFogHook.Enabled = true;
                    n.Atmo.Snap(0.42, "sunny", n.Biome);
                    double onMs = TimeFrames(n, 40);
                    log.AppendLine($"[đo] đồi trưa 1600×900: sương Linear cũ {offMs:F2} ms/khung (far {AtmosphereMath.Compute(0.42, "sunny", n.Biome).CameraFar} m), sương theo độ cao {onMs:F2} ms/khung (far {n.Cam.farClipPlane} m), chênh {onMs - offMs:F2} ms");
                    // Tách chi phí pass toàn màn hình khỏi phần vẽ xa hơn: cùng mặt phẳng xa, bật/tắt pass.
                    float far = n.Cam.farClipPlane;
                    HeightFogHook.Enabled = false;
                    n.Atmo.Snap(0.42, "sunny", n.Biome);
                    n.Cam.farClipPlane = far;
                    double offSameFar = TimeFrames(n, 40);
                    HeightFogHook.Enabled = true;
                    n.Atmo.Snap(0.42, "sunny", n.Biome);
                    double onSameFar = TimeFrames(n, 40);
                    log.AppendLine($"[đo] cùng far {far} m: không pass {offSameFar:F2} ms, có pass {onSameFar:F2} ms, chênh {onSameFar - offSameFar:F2} ms");

                    // Mưa/khô cùng góc (làng Saint-Laurent, mặt đường nhựa phẳng): trời mây khô, cùng trời mây ép ướt hẳn, và mưa thật.
                    Pose(n, new Vector3(64f, 20.4f, -114f), new Vector3(72f, 18.6f, -84f));
                    Shot(n, dir, "town_cloudy_dry", 0.42, "cloudy", log);
                    Shot(n, dir, "town_cloudy_wet", 0.42, "cloudy", log, forceWet: 1f);
                    Shot(n, dir, "town_rain", 0.42, "rain", log);
                    Shot(n, dir, "town_storm", 0.42, "storm", log);
                    // Cận vũng nước (nhìn xuống mặt phẳng) mưa/khô.
                    Pose(n, new Vector3(70f, 20.2f, -98f), new Vector3(71f, 18.4f, -88f));
                    Shot(n, dir, "puddle_cloudy_dry", 0.42, "cloudy", log);
                    Shot(n, dir, "puddle_rain", 0.42, "rain", log);
                }
                finally
                {
                    Teardown(n);
                }

                // Sông thật (Frontier: sông Xanh khoét trong heightmap, có cầu) để xem nước sông hẹp, bọt hai bờ.
                Rig f = Setup("frontier", 1);
                try
                {
                    Pose(f, new Vector3(-16f, 9f, 118f), new Vector3(-4f, -1f, 172f));
                    Shot(f, dir, "river_frontier_morning", 0.16, "sunny", log);
                    Shot(f, dir, "river_frontier_noon", 0.42, "sunny", log);
                    Shot(f, dir, "river_frontier_evening", 0.75, "sunny", log);

                    // Khúc cạn thật: war.ts WAR_FORDS[0] = (riverX(90), 90) = web (−5, 90) → Unity (5, 90), đáy −0,45 m.
                    var ford = new Vector3(5f, -0.45f, 90f);
                    Pose(f, Above(f, 16f, 82f, 1.7f), ford);
                    Shot(f, dir, "ford_frontier_eye", 0.42, "sunny", log);
                    Shot(f, dir, "ford_frontier_eye_night", 0.92, "sunny", log);
                    Pose(f, Above(f, 17f, 78f, 6f), ford);
                    Shot(f, dir, "ford_frontier_high", 0.42, "sunny", log);
                }
                finally
                {
                    Teardown(f);
                }
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                log.AppendLine("LỖI: " + e);
                code = 1;
            }
            File.WriteAllText(Path.Combine(dir, "envshots.txt"), log.ToString());
            Debug.Log("[EnvShots]\n" + log);
            if (Application.isBatchMode) EditorApplication.Exit(code);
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
            // Cinemachine không chạy ở Edit mode nhưng tắt hẳn để nó không đặt lại camera.
            foreach (Behaviour b in rig.Cam.GetComponents<Behaviour>())
            {
                if (b != null && b.GetType().FullName != null && b.GetType().FullName.Contains("Cinemachine")) b.enabled = false;
            }

            var options = (MapVisualOptions)typeof(RoomMapLoader)
                .GetMethod("BuildVisualOptions", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(rig.Loader, null);
            rig.Map = MapLoader.Load(mapId, seed, options);
            rig.Biome = rig.Map.Meta != null ? rig.Map.Meta.biome : "temperate";
            // Như RoomMapLoader: CurrentMap trỏ vào bản đồ này rồi các module hình ảnh nhận MapLoaded.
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

        /// <summary>Điểm cao <paramref name="height"/> m trên mặt đất (hoặc mặt nước, y = 0) tại (x, z).</summary>
        private static Vector3 Above(Rig rig, float x, float z, float height)
        {
            var p = new Vector3(x, 0f, z);
            float ground = rig.Map.Terrain.SampleHeight(p) + rig.Map.Terrain.transform.position.y;
            p.y = Mathf.Max(0f, ground) + height;
            return p;
        }

        private static void Pose(Rig rig, Vector3 pos, Vector3 lookAt)
        {
            rig.Cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(lookAt - pos, Vector3.up));
            rig.Cam.fieldOfView = 62f;
        }

        private static void Shot(Rig rig, string dir, string name, double clock, string weather, StringBuilder log, float forceWet = -1f)
        {
            rig.Atmo.Snap(clock, weather, rig.Biome);
            if (forceWet >= 0f)
            {
                Shader.SetGlobalFloat("_TT_Wetness", forceWet);
                rig.Atmo.WetSurfaces.Apply(forceWet, true);
            }
            // Hạt mưa không tự chạy ở Edit mode: mô phỏng trước 1 s để có vạch mưa quanh camera.
            if (rig.Weather != null && rig.Weather.Rain != null)
            {
                rig.Weather.Rain.Simulate(1.0f, true, true);
                if (rig.Weather.Snow != null) rig.Weather.Snow.Simulate(2.0f, true, true);
            }
            // Vài khung: probe trời (cắt lát theo mặt) và lịch sử TAA ổn định.
            for (int i = 0; i < 4; i++) rig.Cam.Render();

            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = rig.Rt;
            rig.Readback.ReadPixels(new Rect(0, 0, Width, Height), 0, 0, false);
            rig.Readback.Apply(false);
            RenderTexture.active = prev;
            string path = Path.Combine(dir, name + ".png");
            File.WriteAllBytes(path, rig.Readback.EncodeToPNG());
            log.AppendLine($"{name}: clock={clock} weather={weather} wet={Shader.GetGlobalFloat("_TT_Wetness"):F2} far={rig.Cam.farClipPlane} " +
                           $"wetMats={rig.Atmo.WetSurfaces.MaterialCount} vegMats={rig.Atmo.VegetationWind.MaterialCount} windAmp={Shader.GetGlobalVector("_GrassWind").z:F2} " +
                           $"heightFog={rig.Atmo.HeightFogActive} → {path}");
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

        /// <summary>Vật liệu nước cũ (URP Lit trong suốt, như MapLoader/Water.mat trước B-VIS-2) để chụp ảnh "trước".</summary>
        private static Material OldLitWater()
        {
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "OldLitWater" };
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 0f);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.SetFloat("_Smoothness", 0.85f);
            m.SetFloat("_Metallic", 0.05f);
            m.SetColor("_BaseColor", new Color(0.20f, 0.36f, 0.44f, 0.72f));
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.SetOverrideTag("RenderType", "Transparent");
            m.renderQueue = (int)RenderQueue.Transparent;
            return m;
        }

        /// <summary>
        /// Tạo (một lần) vật liệu Resources/TenTidesHeightFog.mat trỏ tới shader sương để bản build giữ shader
        /// (shader chỉ dùng qua code không được đưa vào build). Chạy: unity_exec.sh … CreateFogMaterial.
        /// </summary>
        public static void CreateFogMaterial()
        {
            const string folder = "Assets/Scripts/Atmosphere/Resources";
            const string path = folder + "/TenTidesHeightFog.mat";
            Shader shader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Shaders/Sky/TenTidesHeightFog.shader");
            if (shader == null) throw new InvalidOperationException("Thiếu shader sương");
            if (!AssetDatabase.IsValidFolder(folder)) AssetDatabase.CreateFolder("Assets/Scripts/Atmosphere", "Resources");
            if (AssetDatabase.LoadAssetAtPath<Material>(path) == null)
            {
                AssetDatabase.CreateAsset(new Material(shader) { name = "TenTidesHeightFog" }, path);
            }

            // Water.mat (gán cho RoomMapLoader trong cảnh) chuyển sang shader nước sông, bỏ thuộc tính URP Lit cũ.
            Material water = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Water.mat");
            Shader river = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Shaders/Water/TenTidesRiverWater.shader");
            if (water != null && river != null && water.shader != river)
            {
                var fresh = new Material(river);
                water.shader = river;
                water.CopyPropertiesFromMaterial(fresh);
                water.shaderKeywords = Array.Empty<string>();
                water.renderQueue = -1;
                water.SetOverrideTag("RenderType", "");
                Object.DestroyImmediate(fresh);
                EditorUtility.SetDirty(water);
            }
            AssetDatabase.SaveAssets();
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }
    }
}
