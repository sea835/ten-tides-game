using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using TenTides.AtmosphereView;
using TenTides.GrassView;
using TenTides.Map;
using TenTides.RainGlass;
using TenTides.TerrainView;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace TenTides.EditorTools.RainGlassShots
{
    /// <summary>
    /// Ảnh kiểm giọt mưa trên kính (A17 / B-VIS-4): mở P2_Battle (không lưu), nạp frontier như trong trận, mô phỏng 3 s
    /// với seed cố định rồi chụp (a) trời quang, (b) mưa vừa, (c) bão; đo CPU mỗi bước và chênh thời gian khung có/không giọt.
    /// Chạy: <c>RAINGLASS_SHOTS_DIR=&lt;thư mục&gt; unity_exec.sh &lt;worktree&gt; TenTides.EditorTools.RainGlassShots.RainGlassShots.Run</c>.
    /// </summary>
    public static class RainGlassShots
    {
        private const int Width = 1600;
        private const int Height = 900;
        private const uint Seed = 20261212u;
        private const double Noon = 0.42;

        public static void Run()
        {
            string dir = Environment.GetEnvironmentVariable("RAINGLASS_SHOTS_DIR");
            if (string.IsNullOrEmpty(dir)) dir = "/Users/haingo/tt-work/orch/wave-j/rain-glass";
            Directory.CreateDirectory(dir);
            var log = new StringBuilder();
            int code = 0;
            LoadedMap map = null;
            Camera cam = null;
            RenderTexture rt = null;
            Texture2D tex = null;
            AtmosphereController atmo = null;
            RoomMapLoader loader = null;
            try
            {
                EditorSceneManager.OpenScene("Assets/Scenes/P2_Battle.unity", OpenSceneMode.Single);
                loader = Object.FindFirstObjectByType<RoomMapLoader>();
                atmo = Object.FindFirstObjectByType<AtmosphereController>();
                GrassField grass = Object.FindFirstObjectByType<GrassField>();
                if (loader == null || atmo == null) throw new InvalidOperationException("Cảnh thiếu RoomMapLoader/AtmosphereController");
                cam = new SerializedObject(atmo).FindProperty("viewCamera").objectReferenceValue as Camera ?? Camera.main;
                if (cam == null) throw new InvalidOperationException("Cảnh thiếu camera chính");
                foreach (Behaviour b in cam.GetComponents<Behaviour>())
                {
                    if (b != null && b.GetType().FullName != null && b.GetType().FullName.Contains("Cinemachine")) b.enabled = false;
                }

                var options = (MapVisualOptions)typeof(RoomMapLoader)
                    .GetMethod("BuildVisualOptions", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(loader, null);
                map = MapLoader.Load("frontier", 1u, options);
                string biome = map.Meta != null ? map.Meta.biome : "temperate";
                typeof(RoomMapLoader).GetField("_currentMap", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(loader, map);
                foreach (TerrainTexturer t in Object.FindObjectsByType<TerrainTexturer>(FindObjectsSortMode.None)) t.Apply(map);
                if (grass != null) grass.BuildNow(map);
                atmo.BindMap(map);

                rt = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 1 };
                rt.Create();
                tex = new Texture2D(Width, Height, TextureFormat.RGBA32, false, false);
                cam.targetTexture = rt;
                cam.aspect = (float)Width / Height;
                Pose(cam, map);

                Shoot(atmo, cam, rt, tex, dir, "a_clear", "sunny", biome, log);
                Shoot(atmo, cam, rt, tex, dir, "b_rain", "rain", biome, log);
                Shoot(atmo, cam, rt, tex, dir, "c_storm", "storm", biome, log);

                // Đo: CPU một bước (sim + uniform) khi bão đủ giọt; thời gian khung (CPU + chờ GPU) có/không giọt.
                atmo.Snap(Noon, "storm", biome);
                Simulate(cam, 1f, 3f);
                var sw = Stopwatch.StartNew();
                const int n = 3000;
                for (int i = 0; i < n; i++) RainGlassHook.StepFor(RainGlassSim.StepSeconds, Width / 2f, Height / 2f);
                sw.Stop();
                log.AppendLine($"[đo] CPU mỗi bước mô phỏng + đẩy uniform: {sw.Elapsed.TotalMilliseconds / n:F4} ms ({RainGlassHook.DrawCount} giọt)");
                Simulate(cam, 1f, 3f);
                double on = double.MaxValue, off = double.MaxValue;
                for (int round = 0; round < 4; round++)
                {
                    RainGlassHook.Enabled = true;
                    on = Math.Min(on, TimeFrames(cam, rt, 30));
                    RainGlassHook.Enabled = false;
                    off = Math.Min(off, TimeFrames(cam, rt, 30));
                }
                RainGlassHook.Enabled = true;
                log.AppendLine($"[đo] khung 1600×900 bão: có giọt {on:F3} ms, không giọt {off:F3} ms, chênh {on - off:F3} ms (enqueue {RainGlassHook.EnqueueCount})");
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                log.AppendLine("LỖI: " + e);
                code = 1;
            }
            finally
            {
                RainGlassHook.Enabled = true;
                RainGlassInputs.Reset();
                RainGlassHook.Sim.Reset(Seed);
                RainGlassHook.Upload();
                RainGlassHook.Target = null;
                if (cam != null) cam.targetTexture = null;
                if (atmo != null) atmo.BindMap(null);
                if (loader != null) typeof(RoomMapLoader).GetField("_currentMap", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(loader, null);
                map?.Dispose();
                if (rt != null) { rt.Release(); Object.DestroyImmediate(rt); }
                if (tex != null) Object.DestroyImmediate(tex);
            }
            File.WriteAllText(Path.Combine(dir, "rainglass.txt"), log.ToString());
            Debug.Log("[RainGlassShots]\n" + log);
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        /// <summary>Đứng giữa bản đồ, cao 1,7 m trên mặt đất, nhìn ngang hơi chúc xuống.</summary>
        private static void Pose(Camera cam, LoadedMap map)
        {
            Vector3 c = map.Terrain != null ? map.Terrain.transform.position + map.Terrain.terrainData.size * 0.5f : Vector3.zero;
            Vector3 pos = new Vector3(c.x + 40f, 0f, c.z - 60f);
            if (map.Terrain != null) pos.y = map.Terrain.SampleHeight(pos) + map.Terrain.transform.position.y + 1.7f;
            Vector3 look = new Vector3(0.6f, -0.08f, 0.8f).normalized;
            cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(look, Vector3.up));
            cam.fieldOfView = 62f;
        }

        private static void Simulate(Camera cam, float rain, float seconds)
        {
            RainGlassHook.Register(TenTides.Settings.ShaderLibrary.Find(RainGlassHook.ShaderName));
            RainGlassHook.Target = cam;
            RainGlassInputs.Reset();
            RainGlassInputs.Rain = rain;
            RainGlassHook.Sim.Reset(Seed);
            int steps = Mathf.RoundToInt(seconds / RainGlassSim.StepSeconds);
            for (int i = 0; i < steps; i++) RainGlassHook.StepFor(RainGlassSim.StepSeconds, Width / 2f, Height / 2f);
            RainGlassHook.Upload();
        }

        private static void Shoot(AtmosphereController atmo, Camera cam, RenderTexture rt, Texture2D tex, string dir, string name,
            string weather, string biome, StringBuilder log)
        {
            atmo.Snap(Noon, weather, biome);
            WeatherLevels w = AtmosphereMath.LevelsFor(weather, biome);
            Simulate(cam, Mathf.Clamp01(w.Rain), 3f);
            int before = RainGlassHook.EnqueueCount;
            for (int i = 0; i < 3; i++) cam.Render();
            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, Width, Height), 0, 0, false);
            tex.Apply(false);
            RenderTexture.active = prev;
            string path = Path.Combine(dir, name + ".png");
            File.WriteAllBytes(path, tex.EncodeToPNG());
            log.AppendLine($"{name}: weather={weather} rain={w.Rain:F2} giọt={RainGlassHook.DrawCount} enqueue+={RainGlassHook.EnqueueCount - before} → {path}");
        }

        private static double TimeFrames(Camera cam, RenderTexture rt, int frames)
        {
            for (int i = 0; i < 4; i++) cam.Render();
            Sync(rt);
            var sw = Stopwatch.StartNew();
            for (int i = 0; i < frames; i++)
            {
                cam.Render();
                Sync(rt);
            }
            sw.Stop();
            return sw.Elapsed.TotalMilliseconds / frames;
        }

        private static void Sync(RenderTexture rt)
        {
            AsyncGPUReadbackRequest req = AsyncGPUReadback.Request(rt, 0, 0, 1, 0, 1, 0, 1);
            req.WaitForCompletion();
        }
    }
}
