using System;
using System.Reflection;
using UnityEngine;

namespace TenTides.EditorTools.Shots
{
    /// <summary>
    /// Điểm vào ảnh kiểm khói mềm B-VIS-10 (trước/sau, ngược sáng/xuôi sáng, sát tường). Phần chụp nằm ở TenTides.Fx.Editor
    /// (Assets/Scripts/Editor/Decals/SmokeShotsImpl.cs) vì cần Map/DestructionView mà asmdef TenTides.Editor không tham chiếu.
    /// Chạy: TT_SHOT_DIR=… TT_BEFORE_DIR=… unity_exec.sh &lt;worktree&gt; TenTides.EditorTools.Shots.SmokeShots.GenerateAndShoot
    /// </summary>
    public static class SmokeShots
    {
        /// <summary>Sinh lại texture/vật liệu khói (SmokeLitGenerator.Generate).</summary>
        public static void GenerateAssets() => Invoke("GenerateAssets");

        /// <summary>Chụp ảnh với asset hiện có.</summary>
        public static void All() => Invoke("All");

        public static void GenerateAndShoot() => Invoke("GenerateAndShoot");

        /// <summary>
        /// SMOKE-2: khói xác xe/trực thăng và khói StreakWorld (pháo kích + TOW), xuôi và ngược sáng, kèm ảnh "trước" bằng khối cầu.
        /// Phần chụp nằm ở TenTides.Smoke2.Editor (Editor/Smoke2/Smoke2ShotsImpl.cs, tham chiếu được Vehicles/Air/Destruction).
        /// Chạy: TT_SHOT_DIR=… unity_exec.sh &lt;worktree&gt; TenTides.EditorTools.Shots.SmokeShots.Smoke2
        /// </summary>
        public static void Smoke2()
        {
            Type t = Type.GetType("TenTides.Smoke2Editor.Smoke2ShotsImpl, TenTides.Smoke2.Editor");
            MethodInfo m = t?.GetMethod("All", BindingFlags.Public | BindingFlags.Static);
            if (m == null)
            {
                Debug.LogError("[SmokeShots] không thấy TenTides.Smoke2Editor.Smoke2ShotsImpl.All");
                return;
            }
            m.Invoke(null, null);
        }

        private static void Invoke(string method)
        {
            Type t = Type.GetType("TenTides.FxEditor.SmokeShotsImpl, TenTides.Fx.Editor");
            MethodInfo m = t?.GetMethod(method, BindingFlags.Public | BindingFlags.Static);
            if (m == null)
            {
                Debug.LogError("[SmokeShots] không thấy TenTides.FxEditor.SmokeShotsImpl." + method);
                return;
            }
            m.Invoke(null, null);
        }
    }
}
