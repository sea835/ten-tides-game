using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace TenTides.EditorTools.Shots
{
    /// <summary>
    /// Ảnh kiểm tra môi trường (B-VIS-2..5: nước sông, sương theo độ cao, mặt ướt, gió). Chạy nền:
    /// <c>TT_SHOTS_DIR=&lt;thư mục&gt; unity_exec.sh &lt;worktree&gt; TenTides.EditorTools.Shots.EnvShots.Run</c>.
    /// Phần dựng cảnh nằm ở TenTides.AtmosphereView.Editor.EnvShotRunner (assembly đó tham chiếu được Map/Grass/Terrain;
    /// asmdef TenTides.Editor thì không), gọi qua reflection để không phải sửa asmdef dùng chung.
    /// </summary>
    public static class EnvShots
    {
        private const string RunnerType = "TenTides.AtmosphereView.Editor.EnvShotRunner, TenTides.AtmosphereView.Editor";

        /// <summary>Chụp toàn bộ bộ ảnh môi trường.</summary>
        public static void Run() => Invoke("Run");

        /// <summary>Tạo Resources/TenTidesHeightFog.mat và chuyển Materials/Water.mat sang shader nước sông.</summary>
        public static void CreateAssets() => Invoke("CreateFogMaterial");

        private static void Invoke(string method)
        {
            Type t = Type.GetType(RunnerType);
            MethodInfo m = t?.GetMethod(method, BindingFlags.Public | BindingFlags.Static);
            if (m == null)
            {
                Debug.LogError("[EnvShots] Không tìm thấy " + RunnerType + "." + method);
                if (Application.isBatchMode) EditorApplication.Exit(1);
                return;
            }
            m.Invoke(null, null);
        }
    }
}
