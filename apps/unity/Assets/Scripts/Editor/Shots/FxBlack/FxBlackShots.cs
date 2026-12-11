using System;
using System.Collections;
using System.Collections.Generic;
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
using Object = UnityEngine.Object;

namespace TenTides.EditorTools.FxBlackShots
{
    /// <summary>
    /// Ảnh kiểm FX-BLACK-FIX (wave M): đồ vặt MapVegetation (lốp, can, hộp đạn) chụp trong cảnh P2_Battle thật ở Edit mode,
    /// cùng vị trí trước/sau. Đo độ sáng trung bình của vùng đồ vặt (màu thật trên ảnh, 0–1).
    /// Chạy: <c>TT_SHOT_DIR=&lt;thư mục&gt; TT_SHOT_TAG=before|after unity_exec.sh &lt;worktree&gt; TenTides.EditorTools.FxBlackShots.FxBlackShots.Clutter</c>.
    /// </summary>
    public static partial class FxBlackShots
    {
        private const int W = 960;
        private const int H = 540;
        private const BindingFlags Bf = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

        public static string ShotDir()
        {
            string dir = Environment.GetEnvironmentVariable("TT_SHOT_DIR");
            if (string.IsNullOrEmpty(dir)) dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "tt-work/orch/wave-m/fx-black-fix");
            Directory.CreateDirectory(dir);
            return dir;
        }

        public static string Tag()
        {
            string t = Environment.GetEnvironmentVariable("TT_SHOT_TAG");
            return string.IsNullOrEmpty(t) ? "after" : t;
        }

        /// <summary>Một nơi đặt đồ vặt: tên mesh và vị trí thế giới.</summary>
        private struct Spot
        {
            public string Mesh;
            public Vector3 Pos;
        }

        public sealed class Rig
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

        public static void Clutter()
        {
            var log = new StringBuilder();
            string dir = ShotDir();
            string tag = Tag();
            Rig rig = null;
            try
            {
                EditorSceneManager.OpenScene("Assets/Scenes/P2_Battle.unity", OpenSceneMode.Single);
                foreach (string mapId in new[] { "alamein", "frontier" })
                {
                    rig = Setup(mapId, 1u);
                    rig.Atmo.Snap(0.42, "cloudy", rig.Biome);
                    if (Environment.GetEnvironmentVariable("TT_EXPERIMENT") == "white") WhitenClutter(rig.Map.Vegetation);
                    List<Spot> spots = FindSpots(rig.Map.Vegetation);
                    log.AppendLine($"[{mapId}] clutter={rig.Map.Vegetation.ClutterCount} spots={spots.Count} batches={rig.Map.Vegetation.DrawBatchCount}");
                    foreach (string kind in new[] { "VegTire", "VegJerrycan", "VegAmmoBox" })
                    {
                        Spot s = spots.Find(x => x.Mesh == kind);
                        if (s.Mesh == null) { log.AppendLine($"[{mapId}] không có {kind}"); continue; }
                        Vector3 eye = s.Pos + new Vector3(0.9f, 0.9f, -0.9f);
                        rig.Cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(s.Pos + Vector3.up * 0.1f - eye, Vector3.up));
                        rig.Cam.fieldOfView = 55f;
                        Shot(rig, dir, $"clutter_{tag}_{mapId}_{kind}", log, kind);
                    }
                    Teardown(rig);
                    rig = null;
                }
            }
            catch (Exception e)
            {
                log.AppendLine(e.ToString());
                Debug.LogException(e);
            }
            finally
            {
                if (rig != null) Teardown(rig);
                File.WriteAllText(Path.Combine(dir, $"clutter_{tag}_log.txt"), log.ToString());
                Debug.Log("[FxBlackShots]\n" + log);
            }
        }

        /// <summary>Thí nghiệm chẩn đoán: đổi màu gốc mọi đồ vặt sang trắng để tách lỗi hình học/ánh sáng khỏi màu quá tối.</summary>
        private static void WhitenClutter(MapVegetation veg)
        {
            var list = (IList)typeof(MapVegetation).GetField("_batches", Bf).GetValue(veg);
            foreach (object b in list)
            {
                var rp = (RenderParams)b.GetType().GetField("Params", Bf).GetValue(b);
                if (rp.material != null && rp.material.name.StartsWith("VegTire")) rp.material.SetColor("_BaseColor", Color.white);
            }
        }

        /// <summary>Lấy vị trí mọi lô đồ vặt (tên mesh Veg{Tire,Jerrycan,AmmoBox}) qua phản chiếu danh sách lô.</summary>
        private static List<Spot> FindSpots(MapVegetation veg)
        {
            var spots = new List<Spot>();
            var list = (IList)typeof(MapVegetation).GetField("_batches", Bf).GetValue(veg);
            foreach (object b in list)
            {
                Type t = b.GetType();
                var mesh = (Mesh)t.GetField("Mesh", Bf).GetValue(b);
                var mats = (Matrix4x4[])t.GetField("Matrices", Bf).GetValue(b);
                if (mesh == null || mats.Length == 0) continue;
                if (mesh.name != "VegTire" && mesh.name != "VegJerrycan" && mesh.name != "VegAmmoBox") continue;
                // Chọn món gần tâm bản đồ nhất để có nền đất bằng, không rơi vào mép.
                Matrix4x4 best = mats[0];
                float bd = float.MaxValue;
                foreach (Matrix4x4 m in mats)
                {
                    Vector3 p = m.GetColumn(3);
                    float d = new Vector2(p.x, p.z).magnitude;
                    if (d < bd) { bd = d; best = m; }
                }
                spots.Add(new Spot { Mesh = mesh.name, Pos = best.GetColumn(3) });
            }
            return spots;
        }

        public static Rig Setup(string mapId, uint seed)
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

            var options = (MapVisualOptions)typeof(RoomMapLoader).GetMethod("BuildVisualOptions", Bf).Invoke(rig.Loader, null);
            rig.Map = MapLoader.Load(mapId, seed, options);
            rig.Biome = rig.Map.Meta != null ? rig.Map.Meta.biome : "temperate";
            typeof(RoomMapLoader).GetField("_currentMap", Bf).SetValue(rig.Loader, rig.Map);
            foreach (TerrainTexturer t in Object.FindObjectsByType<TerrainTexturer>(FindObjectsSortMode.None)) t.Apply(rig.Map);
            if (rig.Grass != null) rig.Grass.BuildNow(rig.Map);
            rig.Atmo.BindMap(rig.Map);

            rig.Rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 1 };
            rig.Rt.Create();
            rig.Readback = new Texture2D(W, H, TextureFormat.RGBA32, false, false);
            rig.Cam.targetTexture = rig.Rt;
            rig.Cam.aspect = (float)W / H;
            return rig;
        }

        public static void Teardown(Rig rig)
        {
            if (rig == null) return;
            if (rig.Cam != null) rig.Cam.targetTexture = null;
            if (rig.Atmo != null) rig.Atmo.BindMap(null);
            if (rig.Loader != null) typeof(RoomMapLoader).GetField("_currentMap", Bf).SetValue(rig.Loader, null);
            rig.Map?.Dispose();
            if (rig.Rt != null) { rig.Rt.Release(); Object.DestroyImmediate(rig.Rt); }
            if (rig.Readback != null) Object.DestroyImmediate(rig.Readback);
        }

        /// <summary>Render vài khung, ghi PNG và đo độ sáng trung bình (Rec.709, 0–1) của hình chữ nhật giữa ảnh 25% × 25%.</summary>
        public static Color32[] Grab(Rig rig)
        {
            for (int i = 0; i < 4; i++) rig.Cam.Render();
            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = rig.Rt;
            rig.Readback.ReadPixels(new Rect(0, 0, W, H), 0, 0, false);
            rig.Readback.Apply(false);
            RenderTexture.active = prev;
            return rig.Readback.GetPixels32();
        }

        private static void Shot(Rig rig, string dir, string name, StringBuilder log, string kind)
        {
            Color32[] px = Grab(rig);
            // Vùng giữa ảnh 12% × 12%: chỉ có đồ vặt (camera nhìn thẳng vào nó).
            int x0 = (int)(W * 0.44f), x1 = (int)(W * 0.56f), y0 = (int)(H * 0.44f), y1 = (int)(H * 0.56f);
            double sum = 0;
            double r = 0, g = 0, b = 0;
            int n = 0;
            float lo = 1f, hi = 0f;
            for (int y = y0; y < y1; y++)
            {
                for (int x = x0; x < x1; x++)
                {
                    Color32 c = px[y * W + x];
                    float l = (0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b) / 255f;
                    sum += l; r += c.r; g += c.g; b += c.b; n++;
                    lo = Mathf.Min(lo, l); hi = Mathf.Max(hi, l);
                }
            }
            string path = Path.Combine(dir, name + ".png");
            File.WriteAllBytes(path, rig.Readback.EncodeToPNG());
            log.AppendLine($"{name}: độ sáng giữa ảnh TB={sum / n:F3} min={lo:F3} max={hi:F3} rgb=({r / n:F0},{g / n:F0},{b / n:F0}) → {path}");
        }
    }
}
