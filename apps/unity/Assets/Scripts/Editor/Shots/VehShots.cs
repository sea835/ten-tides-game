using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace TenTides.EditorTools.Shots
{
    /// <summary>
    /// Ảnh kiểm tra xe (B-VEH-1..5): treo, xích chạy + vết xích, hư hại theo cấp HP, bụi theo bề mặt, bắn nước. Chạy nền:
    /// <c>TT_SHOTS_DIR=&lt;thư mục&gt; unity_exec.sh &lt;worktree&gt; TenTides.EditorTools.Shots.VehShots.Run</c>
    /// (hoặc RunDamage / RunTracks / RunDust). Phần dựng cảnh nằm ở TenTides.VehiclesView.Editor.VehShotRunner
    /// (assembly đó tham chiếu được Vehicles/Air/Map/Terrain; asmdef TenTides.Editor thì không), gọi qua reflection
    /// để không phải sửa asmdef dùng chung.
    /// </summary>
    public static class VehShots
    {
        private const string RunnerType = "TenTides.VehiclesView.Editor.VehShotRunner, TenTides.VehiclesView.Editor";

        /// <summary>Chụp toàn bộ bộ ảnh xe.</summary>
        public static void Run() => Invoke("Run");

        /// <summary>Xe, xe tăng và trực thăng ở ba mức HP.</summary>
        public static void RunDamage() => Invoke("RunDamage");

        /// <summary>Xe tăng quay tại chỗ + chạy: vết xích, xích cận.</summary>
        public static void RunTracks() => Invoke("RunTracks");

        /// <summary>Bụi bánh trên Alamein/Normandy và bắn nước qua sông.</summary>
        public static void RunDust() => Invoke("RunDust");

        private static void Invoke(string method)
        {
            Type t = Type.GetType(RunnerType);
            MethodInfo m = t?.GetMethod(method, BindingFlags.Public | BindingFlags.Static);
            if (m == null)
            {
                Debug.LogError("[VehShots] Không tìm thấy " + RunnerType + "." + method);
                if (Application.isBatchMode) EditorApplication.Exit(2);
                return;
            }
            m.Invoke(null, null);
        }
    }
}
