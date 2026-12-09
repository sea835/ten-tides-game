using System;
using System.Reflection;
using UnityEngine;

namespace TenTides.EditorTools.Shots
{
    /// <summary>
    /// Điểm vào ảnh kiểm A-FX (decal 30 phát, nhà sập, khói ngược sáng). Phần chụp nằm ở TenTides.Fx.Editor
    /// (Assets/Scripts/Editor/Decals/FxShotsImpl.cs) vì cần Map/DestructionView/Settings mà asmdef TenTides.Editor
    /// không tham chiếu; ở đây gọi qua reflection.
    /// Chạy: unity_exec.sh &lt;worktree&gt; TenTides.EditorTools.Shots.FxShots.All (TT_SHOT_DIR = thư mục ảnh).
    /// </summary>
    public static class FxShots
    {
        public static void All() => Invoke("All");
        public static void GenerateAndShoot() => Invoke("GenerateAndShoot");
        public static void AtlasPreviews() => Invoke("AtlasPreviews");

        private static void Invoke(string method)
        {
            Type t = Type.GetType("TenTides.FxEditor.FxShotsImpl, TenTides.Fx.Editor");
            MethodInfo m = t?.GetMethod(method, BindingFlags.Public | BindingFlags.Static);
            if (m == null)
            {
                Debug.LogError("[FxShots] không thấy TenTides.FxEditor.FxShotsImpl." + method);
                return;
            }
            m.Invoke(null, null);
        }
    }
}
