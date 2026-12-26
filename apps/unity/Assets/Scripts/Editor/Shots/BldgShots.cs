using System;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace TenTides.EditorTools.Shots
{
    /// <summary>
    /// Ảnh kiểm tra phong hoá nhà W23 (Normandy, Stalingrad, Verdun; nắng xiên + mưa). Chạy nền:
    /// <c>TT_SHOTS_DIR=&lt;thư mục&gt; unity_exec.sh &lt;worktree&gt; TenTides.EditorTools.Shots.BldgShots.Run</c>.
    /// Dùng EnvShotRunner qua reflection như VegShots. Camera đặt 1,7 m trên mặt đất tại (x, z) đã cho.
    /// </summary>
    public static class BldgShots
    {
        private const string RunnerType = "TenTides.AtmosphereView.Editor.EnvShotRunner, TenTides.AtmosphereView.Editor";

        // map, tên, (x, z) camera, (x, y, z) điểm nhìn — toạ độ Unity theo REPORT-W23 của agent bldg.
        private static readonly (string map, string name, Vector2 cam, Vector3 look)[] Views =
        {
            ("normandy", "bldg_normandy_north", new Vector2(82f, -81f), new Vector3(79f, 21f, -93.5f)),
            ("normandy", "bldg_normandy_corner", new Vector2(62.5f, -56.5f), new Vector3(68.6f, 20.5f, -66.1f)),
            ("stalingrad", "bldg_stalingrad_brick", new Vector2(-134f, 195.5f), new Vector3(-142f, 11.2f, 208f)),
            ("stalingrad", "bldg_stalingrad_plaster", new Vector2(31f, 12f), new Vector3(22f, 10f, 16f)),
            ("dienbien", "bldg_dienbien_airfield", new Vector2(118f, -34f), new Vector3(132f, 4f, -56f)),
            ("dienbien", "bldg_dienbien_c47_a", new Vector2(139f, 4f), new Vector3(126f, 3.5f, -13f)),
            ("dienbien", "bldg_dienbien_c47_b", new Vector2(124f, -36f), new Vector3(112f, 4f, -48f)),
            ("dienbien", "bldg_dienbien_revetment", new Vector2(128f, -24f), new Vector3(134f, 3f, -36f)),
            ("alamein", "bldg_alamein_station", new Vector2(40f, 150f), new Vector3(40f, 4f, 176f)),
            ("verdun", "bldg_verdun_bunker", new Vector2(174f, 124f), new Vector3(181.4f, 17.6f, 116.5f)),
            ("verdun", "bldg_verdun_hut", new Vector2(188f, 126f), new Vector3(181.7f, 19.2f, 132.5f)),
        };

        public static void Run()
        {
            string dir = Environment.GetEnvironmentVariable("TT_SHOTS_DIR");
            if (string.IsNullOrEmpty(dir)) dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../Temp/BldgShots"));
            Directory.CreateDirectory(dir);
            var log = new StringBuilder();
            int code = 0;
            Type runner = Type.GetType(RunnerType);
            try
            {
                if (runner == null) throw new InvalidOperationException("Không tìm thấy " + RunnerType);
                string loaded = null;
                object rig = null;
                foreach (var v in Views)
                {
                    if (v.map != loaded)
                    {
                        if (rig != null) Call(runner, "Teardown", rig);
                        EditorSceneManager.OpenScene("Assets/Scenes/P2_Battle.unity", OpenSceneMode.Single);
                        rig = Call(runner, "Setup", v.map, 1u);
                        loaded = v.map;
                    }
                    Vector3 cam = Ground(v.cam.x, v.cam.y) + Vector3.up * 1.7f;
                    log.AppendLine($"{v.name}: cam {cam} -> {v.look}");
                    Call(runner, "Pose", rig, cam, v.look);
                    Call(runner, "Shot", rig, dir, v.name + "_sun", 0.72, "sunny", log, -1f);
                    Call(runner, "Shot", rig, dir, v.name + "_rain", 0.45, "rain", log, -1f);
                }
                if (rig != null) Call(runner, "Teardown", rig);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                log.AppendLine("LỖI: " + e);
                code = 1;
            }
            File.WriteAllText(Path.Combine(dir, "bldgshots.txt"), log.ToString());
            Debug.Log("[BldgShots]\n" + log);
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        private static Vector3 Ground(float x, float z)
        {
            Terrain terr = Terrain.activeTerrain;
            float y = terr != null ? terr.SampleHeight(new Vector3(x, 0f, z)) + terr.transform.position.y : 0f;
            return new Vector3(x, y, z);
        }

        private static object Call(Type type, string method, params object[] args)
        {
            MethodInfo m = type.GetMethod(method, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            if (m == null) throw new MissingMethodException(type.FullName, method);
            return m.Invoke(null, args);
        }
    }
}
