using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TenTides.EditorTools.Shots
{
    /// <summary>
    /// Ảnh cận cảnh cây cỏ W23 (gốc cây, tán, ngược nắng, đồng cỏ). Chạy nền:
    /// <c>TT_SHOTS_DIR=&lt;thư mục&gt; unity_exec.sh &lt;worktree&gt; TenTides.EditorTools.Shots.VegShots.Run</c>.
    /// Dựng cảnh bằng TenTides.AtmosphereView.Editor.EnvShotRunner (private Setup/Pose/Shot/Teardown) qua reflection vì asmdef này không tham chiếu Map/Grass.
    /// Điểm chụp lấy từ collider thân cây (TreeColliders/Trunk_*) nên không phụ thuộc toạ độ cứng.
    /// </summary>
    public static class VegShots
    {
        private const string RunnerType = "TenTides.AtmosphereView.Editor.EnvShotRunner, TenTides.AtmosphereView.Editor";

        public static void Run()
        {
            string dir = Environment.GetEnvironmentVariable("TT_SHOTS_DIR");
            if (string.IsNullOrEmpty(dir)) dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../Temp/VegShots"));
            Directory.CreateDirectory(dir);
            var log = new StringBuilder();
            int code = 0;
            object rig = null;
            Type runner = Type.GetType(RunnerType);
            try
            {
                if (runner == null) throw new InvalidOperationException("Không tìm thấy " + RunnerType);
                EditorSceneManager.OpenScene("Assets/Scenes/P2_Battle.unity", OpenSceneMode.Single);
                rig = Call(runner, "Setup", "frontier", 1u);

                Transform trunk = PickTrunk();
                Vector3 t = trunk.position;
                Vector3 sun = SunTravelFlat();
                log.AppendLine($"cây chọn: {trunk.name} tại {t}; hướng tia nắng (phẳng) {sun}");

                // 1) Gốc cây rừng ở 6 m và cận 2,5 m (rễ, lá mục, rêu).
                Vector3 side = Vector3.Cross(sun, Vector3.up).normalized;
                Shot(runner, rig, dir, log, "veg_foot_6m", 0.30, At(t + side * 6f, 1.7f), t + Vector3.up * 1.0f);
                Shot(runner, rig, dir, log, "veg_foot_2m5", 0.30, At(t + side * 2.5f, 1.3f), t + Vector3.up * 0.3f);
                // 2) Nhìn lên tán từ dưới.
                Shot(runner, rig, dir, log, "veg_canopy_up", 0.30, At(t + side * 3f, 1.5f), t + Vector3.up * 9f);
                // 3) Ngược nắng: camera ở phía tia nắng đi tới, nhìn về cây và mặt trời.
                Shot(runner, rig, dir, log, "veg_backlit", 0.22, At(t + sun * 7f, 1.7f), t + Vector3.up * 7f);
                Shot(runner, rig, dir, log, "veg_backlit_noon", 0.42, At(t + sun * 7f, 1.7f), t + Vector3.up * 7f);
                // 4) Đồng cỏ ngang tầm mắt và thấp sát đất, cách cây 30 m.
                Vector3 meadow = t + side * 30f;
                Shot(runner, rig, dir, log, "veg_meadow_eye", 0.30, At(meadow, 1.6f), At(meadow + sun * 12f, 1.2f));
                Shot(runner, rig, dir, log, "veg_meadow_low", 0.30, At(meadow, 0.35f), At(meadow + sun * 12f, 0.5f));
                // 5) Từ cao 3 m nhìn xa: mép vòng cỏ, độ hoà màu với đất.
                Shot(runner, rig, dir, log, "veg_meadow_high_far", 0.30, At(meadow, 3f), At(meadow - sun * 45f, 0.5f));
                Shot(runner, rig, dir, log, "veg_meadow_high_far_storm", 0.30, At(meadow, 3f), At(meadow - sun * 45f, 0.5f), "storm");
                // 6) Đồng cỏ xanh thật (lớp đất cỏ/đồng cỏ dày nhất, đủ phẳng, gần cây đã chọn): bụi cỏ, mảng trơ đất, xanh-vàng pha.
                if (FindGrass(t, out Vector3 grass))
                {
                    log.AppendLine($"điểm cỏ: {grass}");
                    Vector3 gl = grass + sun * 14f;
                    Shot(runner, rig, dir, log, "veg_grass_eye", 0.30, At(grass, 1.6f), At(gl, 1.1f));
                    Shot(runner, rig, dir, log, "veg_grass_low", 0.30, At(grass, 0.4f), At(gl, 0.5f));
                    Shot(runner, rig, dir, log, "veg_grass_backlit", 0.22, At(grass + sun * 6f, 0.5f), At(grass - sun * 8f, 0.9f));
                    Shot(runner, rig, dir, log, "veg_grass_high_far", 0.30, At(grass, 3f), At(grass - sun * 45f, 0.5f));
                }
                else log.AppendLine("không tìm thấy lớp đất cỏ trên terrain: bỏ veg_grass_*");
                // 7) Toàn cảnh rừng 60 m.
                Shot(runner, rig, dir, log, "veg_grove_60m", 0.30, At(t + side * 60f, 9f), t + Vector3.up * 4f);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                log.AppendLine("LỖI: " + e);
                code = 1;
            }
            finally
            {
                try { if (runner != null && rig != null) Call(runner, "Teardown", rig); }
                catch (Exception e) { Debug.LogException(e); }
            }
            File.WriteAllText(Path.Combine(dir, "vegshots.txt"), log.ToString());
            Debug.Log("[VegShots]\n" + log);
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        private static void Shot(Type runner, object rig, string dir, StringBuilder log, string name, double clock, Vector3 pos, Vector3 look, string weather = "sunny")
        {
            Call(runner, "Pose", rig, pos, look);
            Call(runner, "Shot", rig, dir, name, clock, weather, log, -1f);
        }

        /// <summary>Gọi hàm tĩnh (kể cả private) của EnvShotRunner; các đối số truyền đúng kiểu tham số.</summary>
        private static object Call(Type type, string method, params object[] args)
        {
            MethodInfo m = type.GetMethod(method, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            if (m == null) throw new MissingMethodException(type.FullName, method);
            return m.Invoke(null, args);
        }

        /// <summary>Điểm trên mặt đất tại (x, z) của p, cộng độ cao h.</summary>
        private static Vector3 At(Vector3 p, float h)
        {
            Terrain terr = Terrain.activeTerrain;
            float y = terr != null ? terr.SampleHeight(p) + terr.transform.position.y : p.y;
            return new Vector3(p.x, y + h, p.z);
        }

        /// <summary>
        /// Điểm trên terrain có tổng trọng số các lớp "grass"/"meadow" cao (≥ 0,7), dốc &lt; 20°, ưu tiên gần <paramref name="near"/>.
        /// Duyệt alphamap thô (~96 × 96 mẫu) nên chạy nhanh.
        /// </summary>
        private static bool FindGrass(Vector3 near, out Vector3 spot)
        {
            spot = near;
            Terrain terr = Terrain.activeTerrain;
            if (terr == null) return false;
            TerrainData td = terr.terrainData;
            TerrainLayer[] layers = td.terrainLayers;
            var grassLayers = new List<int>();
            for (int i = 0; i < layers.Length; i++)
            {
                string n = layers[i] != null ? layers[i].name.ToLowerInvariant() : "";
                if (n.Contains("grass") || n.Contains("meadow")) grassLayers.Add(i);
            }
            if (grassLayers.Count == 0) return false;
            int res = td.alphamapResolution;
            float[,,] maps = td.GetAlphamaps(0, 0, res, res);
            int step = Mathf.Max(1, res / 96);
            float best = float.MinValue;
            bool found = false;
            for (int y = 0; y < res; y += step)
            {
                for (int x = 0; x < res; x += step)
                {
                    float w = 0f;
                    foreach (int li in grassLayers) w += maps[y, x, li];
                    if (w < 0.7f) continue;
                    float nx = x / (float)(res - 1), ny = y / (float)(res - 1);
                    if (td.GetSteepness(nx, ny) > 20f) continue;
                    Vector3 p = terr.transform.position + new Vector3(nx * td.size.x, 0f, ny * td.size.z);
                    float score = w - new Vector2(p.x - near.x, p.z - near.z).magnitude / 400f;
                    if (score > best) { best = score; spot = p; found = true; }
                }
            }
            return found;
        }

        /// <summary>Thân cây trong cụm (có ≥ 2 cây khác trong 20 m), lấy ở giữa danh sách cho ổn định.</summary>
        private static Transform PickTrunk()
        {
            GameObject root = GameObject.Find("TreeColliders");
            if (root == null || root.transform.childCount == 0) throw new InvalidOperationException("Không có TreeColliders (bản đồ không có cây?)");
            int n = root.transform.childCount;
            for (int k = 0; k < n; k++)
            {
                Transform c = root.transform.GetChild((n / 2 + k) % n);
                if (!c.name.StartsWith("Trunk_b", StringComparison.Ordinal)) continue;
                int near = 0;
                for (int j = 0; j < n; j++)
                {
                    Transform o = root.transform.GetChild(j);
                    if (o != c && (o.position - c.position).sqrMagnitude < 400f) near++;
                }
                if (near >= 2) return c;
            }
            return root.transform.GetChild(n / 2);
        }

        /// <summary>Hướng tia nắng đi (phẳng, chuẩn hoá) từ đèn định hướng chính; mặc định +x.</summary>
        private static Vector3 SunTravelFlat()
        {
            Light sun = RenderSettings.sun;
            if (sun == null)
            {
                foreach (Light l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                {
                    if (l.type == LightType.Directional) { sun = l; break; }
                }
            }
            Vector3 f = sun != null ? sun.transform.forward : Vector3.right;
            f.y = 0f;
            return f.sqrMagnitude < 1e-4f ? Vector3.right : f.normalized;
        }
    }
}
