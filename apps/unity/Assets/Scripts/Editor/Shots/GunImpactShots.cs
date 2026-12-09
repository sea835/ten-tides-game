using System;
using System.Reflection;
using UnityEngine;

namespace TenTides.EditorTools.Shots
{
    /// <summary>
    /// Điểm vào ảnh kiểm GUN-IMPACT (B-GUN-2: lỗ vào / lỗ ra vách gỗ, so với bê tông và gạch). Phần chụp nằm ở
    /// TenTides.Weapons.Impacts.Editor (Assets/Scripts/Weapons/Impacts/Editor/GunImpactShotsImpl.cs) vì cần Weapons/Settings
    /// mà asmdef TenTides.Editor không tham chiếu; ở đây gọi qua reflection.
    /// Chạy: unity_exec.sh &lt;worktree&gt; TenTides.EditorTools.Shots.GunImpactShots.All (TT_SHOT_DIR = thư mục ảnh).
    /// </summary>
    public static class GunImpactShots
    {
        public static void All()
        {
            Type t = Type.GetType("TenTides.Weapons.Impacts.EditorTools.GunImpactShotsImpl, TenTides.Weapons.Impacts.Editor");
            MethodInfo m = t?.GetMethod("All", BindingFlags.Public | BindingFlags.Static);
            if (m == null)
            {
                Debug.LogError("[GunImpactShots] không thấy TenTides.Weapons.Impacts.EditorTools.GunImpactShotsImpl.All");
                return;
            }
            m.Invoke(null, null);
        }
    }
}
