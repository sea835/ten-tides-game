using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using TenTides.AtmosphereView;
using TenTides.GrassView;
using TenTides.Map;
using TenTides.TerrainView;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace TenTides.EditorTools.PuddleShots
{
    /// <summary>
    /// Ảnh kiểm vũng nước + gợn mưa (B-VIS-4): mở P2_Battle (không lưu), nạp frontier (đất, đường mòn) và normandy (làng
    /// Saint-Laurent, mặt đường nhựa/bê tông) như trong trận, cùng một góc chụp 4 trạng thái (khô / mưa to 10 s / mưa to
    /// 60 s / tạnh 60 s) × ngày, đêm; thêm cận vũng ở mức Thấp (không gợn) và đo thời gian khung có/không vũng.
    /// Độ ướt và mức đầy vũng tính bằng chính WetnessMath/PuddleMath theo số giây mưa (không chờ thời gian thật).
    /// Chạy: <c>PUDDLE_SHOTS_DIR=&lt;thư mục&gt; unity_exec.sh &lt;worktree&gt; TenTides.EditorTools.PuddleShots.PuddleShots.Run</c>.
    /// </summary>
    public static class PuddleShots
    {
        private const int Width = 1280;
        private const int Height = 720;
        private const double Day = 0.42;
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

        /// <summary>Trạng thái mặt nước sau một kịch bản mưa.</summary>
        private readonly struct WaterState
        {
            public readonly string Name;
            public readonly string Weather;
            public readonly float Wetness;
            public readonly float Fill;

            public WaterState(string name, string weather, float wetness, float fill)
            {
                Name = name;
                Weather = weather;
                Wetness = wetness;
                Fill = fill;
            }
        }

        public static void Run()
        {
            string dir = Environment.GetEnvironmentVariable("PUDDLE_SHOTS_DIR");
            if (string.IsNullOrEmpty(dir)) dir = "/Users/haingo/tt-work/orch/wave-k/vis-puddles";
            Directory.CreateDirectory(dir);
            var log = new StringBuilder();
            int code = 0;
            try
            {
                EditorSceneManager.OpenScene("Assets/Scenes/P2_Battle.unity", OpenSceneMode.Single);
                WaterState[] states = Scenario();
                foreach (WaterState s in states)
                {
                    log.AppendLine($"[kịch bản] {s.Name}: thời tiết {s.Weather}, ướt {s.Wetness:F2}, vũng {s.Fill:F2}");
                }

                Rig f = Setup("frontier", 1);
                try
                {
                    PoseAtFlag(f, log);
                    ShootSet(f, dir, "frontier", states, log);
                    CloseUp(f, dir, "frontier", log);
                }
                finally
                {
                    Teardown(f);
                }

                Rig n = Setup("normandy", 1);
                try
                {
                    // Làng Saint-Laurent: mặt đường nhựa phẳng giữa nhà (cùng góc EnvShots town_*).
                    Pose(n, new Vector3(64f, 20.4f, -114f), new Vector3(72f, 18.6f, -84f));
                    ShootSet(n, dir, "normandy", states, log);
                    Pose(n, new Vector3(70f, 20.2f, -98f), new Vector3(71f, 18.4f, -88f));
                    CloseUp(n, dir, "normandy", log);
                    Measure(n, log);
                }
                finally
                {
                    Teardown(n);
                }
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                log.AppendLine("LỖI: " + e);
                code = 1;
            }
            File.WriteAllText(Path.Combine(dir, "puddles.txt"), log.ToString());
            Debug.Log("[PuddleShots]\n" + log);
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        /// <summary>Khô; mưa to (bão) 10 s và 60 s từ khô; tạnh 60 s sau 60 s mưa to. Tiến bằng bước 0,1 s như Step.</summary>
        private static WaterState[] Scenario()
        {
            WeatherLevels storm = AtmosphereMath.LevelsFor("storm", "temperate");
            WeatherLevels dry = AtmosphereMath.LevelsFor("cloudy", "temperate");
            float wet = 0f, fill = 0f, wet10 = 0f, fill10 = 0f;
            for (int i = 1; i <= 600; i++)
            {
                wet = WetnessMath.Step(wet, WetnessMath.Target(in storm), 0.1f);
                fill = PuddleMath.Step(fill, PuddleMath.RainFor(in storm), 0.1f);
                if (i == 100) { wet10 = wet; fill10 = fill; }
            }
            float wet60 = wet, fill60 = fill;
            for (int i = 0; i < 600; i++)
            {
                wet = WetnessMath.Step(wet, WetnessMath.Target(in dry), 0.1f);
                fill = PuddleMath.Step(fill, PuddleMath.RainFor(in dry), 0.1f);
            }
            return new[]
            {
                new WaterState("a_dry", "cloudy", 0f, 0f),
                new WaterState("b_rain10s", "storm", wet10, fill10),
                new WaterState("c_rain60s", "storm", wet60, fill60),
                new WaterState("d_stop60s", "cloudy", wet, fill),
            };
        }

        private static void ShootSet(Rig rig, string dir, string map, WaterState[] states, StringBuilder log)
        {
            foreach (WaterState s in states)
            {
                Shot(rig, dir, $"{map}_{s.Name}_day", Day, s, log);
                Shot(rig, dir, $"{map}_{s.Name}_night", Night, s, log);
            }
        }

        /// <summary>Cận mặt đất mưa 60 s: mức Trung bình/Cao (có gợn) và mức Thấp (chỉ vũng tĩnh).</summary>
        private static void CloseUp(Rig rig, string dir, string map, StringBuilder log)
        {
            WaterState full = Scenario()[2];
            Transform t = rig.Cam.transform;
            Vector3 pos = t.position;
            Quaternion rot = t.rotation;
            // Nhìn chúc 35° xuống mặt đất trước mặt để thấy gợn.
            Vector3 fwd = t.forward;
            fwd.y = 0f;
            fwd.Normalize();
            t.rotation = Quaternion.LookRotation(fwd * 0.82f + Vector3.down * 0.57f, Vector3.up);
            Shot(rig, dir, $"{map}_e_closeup_rain60s_full", Day, full, log);
            Shot(rig, dir, $"{map}_f_closeup_rain60s_low", Day, full, log, rippleOverride: 0f);
            t.SetPositionAndRotation(pos, rot);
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

        /// <summary>Cờ đầu tiên của bản đồ (bãi đất trống, splat đường mòn): đứng trong vòng bao cát, cạnh cột cờ, cao 1,8 m, nhìn chéo qua bãi.</summary>
        private static void PoseAtFlag(Rig rig, StringBuilder log)
        {
            Terrain terrain = rig.Map.Terrain;
            FlagPlacement[] flags = rig.Map.Placements != null ? rig.Map.Placements.flags : null;
            Vector3 target = flags != null && flags.Length > 0 ? new Vector3(-flags[0].x, 0f, flags[0].z) : Vector3.zero;
            Vector3 pos = target + new Vector3(2.5f, 0f, -2.5f);
            target += new Vector3(-7f, 0f, 7f);
            float Ground(Vector3 p) => terrain != null ? terrain.SampleHeight(p) + terrain.transform.position.y : 0f;
            target.y = Ground(target);
            pos.y = Ground(pos) + 1.8f;
            Pose(rig, pos, target);
            log.AppendLine($"[góc] {rig.Map.Meta?.mapId}: cờ {(flags != null && flags.Length > 0 ? flags[0].name : "?")} cam {pos} → {target}");
        }

        private static void Shot(Rig rig, string dir, string name, double clock, in WaterState s, StringBuilder log, float rippleOverride = -1f)
        {
            rig.Atmo.Snap(clock, s.Weather, rig.Biome);
            rig.Atmo.SetSurfaceWater(s.Wetness, s.Fill);
            if (rippleOverride >= 0f) Shader.SetGlobalFloat(PuddleState.RippleId, rippleOverride);
            if (rig.Weather != null && rig.Weather.Rain != null) rig.Weather.Rain.Simulate(1.0f, true, true);
            for (int i = 0; i < 4; i++) rig.Cam.Render();

            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = rig.Rt;
            rig.Readback.ReadPixels(new Rect(0, 0, Width, Height), 0, 0, false);
            rig.Readback.Apply(false);
            RenderTexture.active = prev;
            string path = Path.Combine(dir, name + ".png");
            File.WriteAllBytes(path, rig.Readback.EncodeToPNG());
            log.AppendLine($"{name}: clock={clock} weather={s.Weather} wet={Shader.GetGlobalFloat("_TT_Wetness"):F2} " +
                           $"puddle={Shader.GetGlobalFloat(PuddleState.PuddleId):F2} ripple={Shader.GetGlobalFloat(PuddleState.RippleId):F2} " +
                           $"wetMats={rig.Atmo.WetSurfaces.MaterialCount} puddleMats={rig.Atmo.WetSurfaces.PuddleMaterialCount} " +
                           $"terrainShader={(rig.Map.Terrain != null && rig.Map.Terrain.materialTemplate != null ? rig.Map.Terrain.materialTemplate.shader.name : "-")} → {path}");
        }

        /// <summary>Thời gian khung (CPU + chờ GPU) ở góc hiện tại: vũng đầy + gợn, vũng tĩnh, không vũng.</summary>
        private static void Measure(Rig rig, StringBuilder log)
        {
            WaterState full = Scenario()[2];
            rig.Atmo.Snap(Day, full.Weather, rig.Biome);
            rig.Atmo.SetSurfaceWater(full.Wetness, full.Fill);
            double withAll = double.MaxValue, still = double.MaxValue, none = double.MaxValue;
            for (int round = 0; round < 4; round++)
            {
                Shader.SetGlobalFloat(PuddleState.PuddleId, full.Fill);
                Shader.SetGlobalFloat(PuddleState.RippleId, 1f);
                withAll = Math.Min(withAll, TimeFrames(rig, 30));
                Shader.SetGlobalFloat(PuddleState.RippleId, 0f);
                still = Math.Min(still, TimeFrames(rig, 30));
                Shader.SetGlobalFloat(PuddleState.PuddleId, 0f);
                none = Math.Min(none, TimeFrames(rig, 30));
            }
            log.AppendLine($"[đo] {Width}×{Height} cận vũng normandy: vũng+gợn {withAll:F3} ms, vũng tĩnh {still:F3} ms, không vũng {none:F3} ms " +
                           $"(chênh {withAll - none:F3} / {still - none:F3} ms; đo cả CPU nên nhiễu ± vài phần trăm ms)");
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
