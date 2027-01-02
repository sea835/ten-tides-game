using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using TenTides.Map;
using TenTides.Map.Airfield;
using TenTides.Map.School;
using TenTides.Settings;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;
using Air = TenTides.EditorTools.AirfieldShots.AirfieldShots;

namespace TenTides.EditorTools.SchoolShots
{
    /// <summary>
    /// Ảnh kiểm trường học (1600×900, tầm mắt 1,7 m) và xuất bảng khối JSON.
    /// Chạy: <c>TT_SHOTS_DIR=&lt;thư mục&gt; unity_exec.sh &lt;worktree&gt; TenTides.EditorTools.SchoolShots.SchoolShots.Run</c>.
    /// TT_BOXES_OUT đặt thì ghi thêm bảng khối.
    /// </summary>
    public static class SchoolShots
    {
        private const float Eye = 1.7f;

        public static void Run()
        {
            string dir = Environment.GetEnvironmentVariable("TT_SHOTS_DIR");
            if (string.IsNullOrEmpty(dir)) dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../Temp/SchoolShots"));
            Directory.CreateDirectory(dir);
            var log = new StringBuilder();
            int code = 0;
            var tracked = new List<Object>();
            TenTides.EditorTools.AirfieldShots.AirfieldShots.Rig rig = null;
            try
            {
                ExportBoxes(Environment.GetEnvironmentVariable("TT_BOXES_OUT"));
                EditorSceneManager.OpenScene("Assets/Scenes/P2_Battle.unity", OpenSceneMode.Single);
                rig = Air.Setup("dienbien", 1u);
                if (rig.Grass != null) rig.Grass.gameObject.SetActive(false);

                // San phẳng nền khu trên bản sao địa hình lúc chạy, rồi mới đặt trường.
                Vector3 origin = Air.Ground(rig.Map, 70f, -30f);
                Flatten(rig.Map, origin, SchoolPlan.HalfX + 10f, SchoolPlan.HalfZ + 10f);
                rig.Map.Vegetation?.Dispose();

                // Đi đúng đường của game: dời bảng khối tới chỗ đặt rồi gọi SchoolLayout.Place.
                var world = new BoxPlacement[SchoolPlan.Boxes.Count];
                for (int i = 0; i < world.Length; i++)
                {
                    BoxPlacement b = SchoolPlan.Boxes[i];
                    world[i] = new BoxPlacement
                    {
                        x = b.x - origin.x, y = b.y + origin.y, z = b.z + origin.z, w = b.w, h = b.h, d = b.d,
                        rot = b.rot, pitch = b.pitch, mat = b.mat, tint = b.tint, solid = true, part = b.part,
                    };
                }
                var watch = System.Diagnostics.Stopwatch.StartNew();
                if (!SchoolLayout.Place(rig.Map.Root.transform, world, new bool[world.Length], rig.Map, rig.VisualOptions?.BoxMaterials))
                    throw new InvalidOperationException("SchoolLayout.Place không đặt được");
                Transform holder = rig.Map.Root.transform.Find("SchoolStructure");
                // Chỗ đặt thử không phải chỗ thật: giấu mọi thứ khác của bản đồ để cây, xác máy bay không chen vào ảnh.
                foreach (Transform child in rig.Map.Root.transform)
                    if (child != holder && child.GetComponentInChildren<Terrain>() == null) child.gameObject.SetActive(false);
                GameObject school = holder.GetChild(0).gameObject;
                log.AppendLine($"boxes={SchoolPlan.Boxes.Count} place={watch.ElapsedMilliseconds}ms");
                Air.LogStats(log, "School", school);

                void Shot(string name, Vector3 from, Vector3 to, float fov = 70f)
                {
                    // Toạ độ content so với gốc trường.
                    Vector3 U(Vector3 p) => holder.TransformPoint(new Vector3(-p.x, p.y, p.z));
                    Air.Pose(rig, U(from), U(to));
                    rig.Cam.fieldOfView = fov;
                    Air.Shot(rig, dir, name, 0.38, "sunny", log);
                }

                float up = SchoolPlan.Floor1 + Eye;
                Shot("01_ext_gate", new Vector3(13f, Eye, -30f), new Vector3(-6f, 3.5f, 4f));
                Shot("02_court_L", new Vector3(16f, Eye, -14f), new Vector3(-8f, 2.6f, 6f), 75f);
                Shot("03_flag", new Vector3(5f, Eye, -8f), new Vector3(-2f, 2.6f, 6f));
                Shot("04_classroom", new Vector3(6.4f, Eye, 12.5f), new Vector3(-0.5f, 1.1f, 16f), 78f);
                Shot("05_upper_to_flag", new Vector3(-12.2f, up, 9.8f), new Vector3(2f, 1f, -2f));
                Shot("06_corridor_ground", new Vector3(16f, Eye, 9.9f), new Vector3(-10f, 1.5f, 10.4f));
                Shot("07_ext_back", new Vector3(-31f, Eye, 27f), new Vector3(-8f, 3.5f, 10f));
                Shot("08_library", new Vector3(-14.4f, Eye, 2f), new Vector3(-18.5f, 1f, 12f), 78f);
                Shot("09_stair", new Vector3(16f, Eye, 9f), new Vector3(18.6f, 1.8f, 14f));
                Shot("10_aerial", new Vector3(30f, 30f, -36f), new Vector3(-3f, 0f, 2f), 55f);

                var wire = new Material(ShaderLibrary.ResolveUnlit()) { name = "SchoolWire" };
                wire.SetColor("_BaseColor", new Color(0.15f, 1f, 0.45f, 1f));
                tracked.Add(wire);
                tracked.Add(Air.CreateWireOverlay(school.transform, SchoolPlan.Boxes, wire, tracked));
                Shot("11_colliders", new Vector3(16f, 5f, -14f), new Vector3(-8f, 2.6f, 8f), 75f);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                log.AppendLine("LỖI: " + e);
                code = 1;
            }
            finally
            {
                for (int i = tracked.Count - 1; i >= 0; i--)
                    if (tracked[i] != null) Object.DestroyImmediate(tracked[i]);
                Air.Teardown(rig);
            }

            File.WriteAllText(Path.Combine(dir, "school_shots.txt"), log.ToString());
            Debug.Log("[SchoolShots]\n" + log);
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        private static void Flatten(LoadedMap map, Vector3 origin, float rx, float rz)
        {
            TerrainData td = map.TerrainData;
            if (td == null) return;
            Vector3 t = map.Terrain.transform.position;
            int res = td.heightmapResolution;
            float[,] h = td.GetHeights(0, 0, res, res);
            float level = (origin.y - t.y - 0.02f) / td.size.y;
            for (int z = 0; z < res; z++)
            for (int x = 0; x < res; x++)
            {
                float wx = t.x + td.size.x * x / (res - 1), wz = t.z + td.size.z * z / (res - 1);
                if (Mathf.Abs(wx - origin.x) <= rx && Mathf.Abs(wz - origin.z) <= rz) h[z, x] = level;
            }
            td.SetHeights(0, 0, h);
        }

        private static void ExportBoxes(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            var sb = new StringBuilder("[\n");
            IReadOnlyList<BoxPlacement> boxes = SchoolPlan.Boxes;
            string N(float v) => Math.Round(v, 3).ToString(CultureInfo.InvariantCulture);
            for (int i = 0; i < boxes.Count; i++)
            {
                BoxPlacement b = boxes[i];
                sb.Append($"  [{N(b.x)}, {N(b.y)}, {N(b.z)}, {N(b.w)}, {N(b.h)}, {N(b.d)}, {N(b.rot)}, {N(b.pitch)}, \"{b.mat}\", \"{b.tint ?? ""}\", \"{b.part}\"]");
                sb.Append(i < boxes.Count - 1 ? ",\n" : "\n");
            }
            File.WriteAllText(path, sb.Append("]\n").ToString());
        }
    }
}
