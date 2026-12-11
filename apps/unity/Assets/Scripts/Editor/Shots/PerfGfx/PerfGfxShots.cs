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

namespace TenTides.EditorTools.Shots.PerfGfx
{
    /// <summary>
    /// Ảnh trước/sau của việc PERF-GFX (đồ hoạ tổng thể): cùng góc máy cho Frontier ngày/hoàng hôn/đêm, Normandy mây, DienBien sương,
    /// thêm Frontier hoàng hôn ở 3 mức chất lượng để so ms (tương đối, Editor batchmode). Chạy nền:
    /// <c>PERFGFX_DIR=&lt;thư mục&gt; PERFGFX_TAG=before|after unity_exec.sh &lt;worktree&gt; TenTides.EditorTools.Shots.PerfGfx.PerfGfxShots.Run</c>.
    /// Mở P2_Battle (không lưu), nạp bản đồ như RoomMapLoader, camera chính của cảnh render vào RenderTexture rồi ghi PNG.
    /// </summary>
    public static class PerfGfxShots
    {
        private const int Width = 1600;
        private const int Height = 900;

        private sealed class Rig
        {
            public RoomMapLoader Loader;
            public AtmosphereController Atmo;
            public GrassField Grass;
            public Camera Cam;
            public LoadedMap Map;
            public RenderTexture Rt;
            public Texture2D Readback;
            public string Biome;
        }

        private struct ShotSpec
        {
            public string Map;
            public string Name;
            public double Clock;
            public string Weather;
            public bool Hill;
        }

        private static readonly ShotSpec[] Specs =
        {
            new ShotSpec { Map = "frontier", Name = "frontier_day", Clock = 0.42, Weather = "sunny" },
            new ShotSpec { Map = "frontier", Name = "frontier_dusk", Clock = 0.79, Weather = "sunny" },
            new ShotSpec { Map = "frontier", Name = "frontier_night", Clock = 0.9, Weather = "sunny" },
            new ShotSpec { Map = "frontier", Name = "frontier_hill_day", Clock = 0.42, Weather = "sunny", Hill = true },
            new ShotSpec { Map = "normandy", Name = "normandy_cloudy", Clock = 0.45, Weather = "cloudy" },
            new ShotSpec { Map = "dienbien", Name = "dienbien_fog", Clock = 0.40, Weather = "fog" },
        };

        /// <summary>Chụp mọi cảnh trong <see cref="Specs"/> và đo ms/khung ở 3 mức chất lượng (Frontier hoàng hôn).</summary>
        public static void Run()
        {
            string dir = Environment.GetEnvironmentVariable("PERFGFX_DIR");
            if (string.IsNullOrEmpty(dir)) dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../Temp/PerfGfxShots"));
            string tag = Environment.GetEnvironmentVariable("PERFGFX_TAG");
            if (string.IsNullOrEmpty(tag)) tag = "shot";
            Directory.CreateDirectory(dir);
            var log = new StringBuilder();
            int code = 0;
            int startQuality = QualitySettings.GetQualityLevel();
            try
            {
                EditorSceneManager.OpenScene("Assets/Scenes/P2_Battle.unity", OpenSceneMode.Single);
                string current = null;
                Rig r = null;
                try
                {
                    foreach (ShotSpec spec in Specs)
                    {
                        if (spec.Map != current)
                        {
                            Teardown(r);
                            r = Setup(spec.Map, 1);
                            current = spec.Map;
                        }
                        Pose(r, spec.Hill);
                        Shot(r, dir, tag + "_" + spec.Name, spec.Clock, spec.Weather, log);
                    }
                    Teardown(r);
                    r = Setup("frontier", 1);
                    Pose(r, false);
                    for (int q = 0; q < QualitySettings.names.Length; q++)
                    {
                        QualitySettings.SetQualityLevel(q, true);
                        r.Atmo.Snap(0.79, "sunny", r.Biome);
                        double best = double.MaxValue;
                        for (int round = 0; round < 3; round++) best = Math.Min(best, TimeFrames(r, 30));
                        log.AppendLine($"[đo] {tag} frontier_dusk quality={QualitySettings.names[q]} {Width}x{Height}: {best:F2} ms/khung (Editor, CPU+GPU, tương đối)");
                        Shot(r, dir, $"{tag}_frontier_dusk_q{q}", 0.79, "sunny", log);
                    }
                }
                finally
                {
                    QualitySettings.SetQualityLevel(startQuality, true);
                    Teardown(r);
                }
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                log.AppendLine("LỖI: " + e);
                code = 1;
            }
            File.WriteAllText(Path.Combine(dir, tag + "_shots.txt"), log.ToString());
            Debug.Log("[PerfGfxShots]\n" + log);
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        private static float GroundY(LoadedMap map, float ux, float uz)
        {
            if (map.Terrain == null) return 0f;
            return map.Terrain.SampleHeight(new Vector3(ux, 0f, uz)) + map.Terrain.transform.position.y;
        }

        /// <summary>
        /// Đứng ở cờ đầu tiên, lùi 20 m về phía ngược cờ thứ hai (dò ngang ±6 m cho tới khi 40 m phía trước không vướng), mắt cao 1,7 m
        /// (hoặc 30 m khi xem từ đồi), nhìn về cờ thứ hai: cùng một góc cho ảnh trước/sau.
        /// </summary>
        private static void Pose(Rig r, bool hill)
        {
            MapPlacements p = r.Map.Placements;
            Vector3 from = Vector3.zero, to = Vector3.forward * 100f;
            if (p != null && p.flags != null && p.flags.Length >= 2)
            {
                from = new Vector3(-p.flags[0].x, 0f, p.flags[0].z);
                to = new Vector3(-p.flags[1].x, 0f, p.flags[1].z);
            }
            Vector3 dir = to - from;
            dir.y = 0f;
            if (dir.sqrMagnitude < 1f) dir = Vector3.forward;
            dir.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, dir);
            Vector3 pos = from - dir * 20f;
            for (int i = 0; i < 9; i++)
            {
                float lateral = ((i + 1) / 2) * 6f * (i % 2 == 0 ? 1f : -1f);
                pos = from - dir * 20f + right * lateral;
                pos.y = GroundY(r.Map, pos.x, pos.z) + (hill ? 30f : 1.7f);
                if (!Physics.Raycast(pos, dir, 40f)) break;
            }
            Vector3 target = to;
            target.y = GroundY(r.Map, to.x, to.z) + 1.5f;
            Vector3 look = (target - pos).normalized;
            if (!hill) look = new Vector3(look.x, Mathf.Clamp(look.y, -0.08f, 0.05f), look.z).normalized;
            r.Cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(look, Vector3.up));
            r.Cam.fieldOfView = 65f;
        }

        private static Rig Setup(string mapId, uint seed)
        {
            var rig = new Rig
            {
                Loader = Object.FindFirstObjectByType<RoomMapLoader>(),
                Atmo = Object.FindFirstObjectByType<AtmosphereController>(),
                Grass = Object.FindFirstObjectByType<GrassField>(),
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
            Color32[] px = rig.Readback.GetPixels32();
            double lum = 0, lumBottom = 0;
            int bottomN = 0;
            for (int i = 0; i < px.Length; i++)
            {
                double l = 0.2126 * px[i].r + 0.7152 * px[i].g + 0.0722 * px[i].b;
                lum += l;
                if (i / Width < Height / 2) { lumBottom += l; bottomN++; }
            }
            Vector3 cam = rig.Cam.transform.position;
            FogSettings f = rig.Atmo.Fog;
            float fog150 = AtmosphereFog.Amount(in f, cam, cam + rig.Cam.transform.forward * 150f);
            log.AppendLine($"{name}: clock={clock} weather={weather} cam={cam} far={rig.Cam.farClipPlane} sun={rig.Atmo.Current.SunIntensity:F2} " +
                           $"fog150={fog150:F2} meanLum={lum / px.Length:F1} bottomLum={lumBottom / Math.Max(1, bottomN):F1} → {path}");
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
