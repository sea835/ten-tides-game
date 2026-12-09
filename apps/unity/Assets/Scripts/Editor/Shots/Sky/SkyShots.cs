using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace TenTides.EditorTools.Shots
{
    /// <summary>
    /// Ảnh kiểm tra trời bình minh/trưa/hoàng hôn và tia nắng (B-VIS-6). Chạy nền:
    /// <c>SKY_SHOTS_DIR=&lt;thư mục&gt; unity_exec.sh &lt;worktree&gt; TenTides.EditorTools.Shots.SkyShots.Run</c>.
    /// Phần dựng cảnh nằm ở TenTides.AtmosphereView.Editor.SkyShotRunner (assembly đó tham chiếu được Map/Grass/Terrain;
    /// asmdef TenTides.Editor thì không), gọi qua reflection như EnvShots để không phải sửa asmdef dùng chung.
    /// </summary>
    public static class SkyShots
    {
        private const string RunnerType = "TenTides.AtmosphereView.Editor.SkyShotRunner, TenTides.AtmosphereView.Editor";

        /// <summary>Chụp 3 giờ × 2 map (kèm bản không tia, mây/sương) và đo chi phí tia nắng.</summary>
        public static void Run() => Invoke("Run");

        /// <summary>Tạo Resources/TenTidesGodRays.mat (một lần).</summary>
        public static void CreateAssets() => Invoke("CreateGodRaysMaterial");

        private static void Invoke(string method)
        {
            Type t = Type.GetType(RunnerType);
            MethodInfo m = t?.GetMethod(method, BindingFlags.Public | BindingFlags.Static);
            if (m == null)
            {
                Debug.LogError("[SkyShots] Không tìm thấy " + RunnerType + "." + method);
                if (Application.isBatchMode) EditorApplication.Exit(1);
                return;
            }
            m.Invoke(null, null);
        }
    }
}
