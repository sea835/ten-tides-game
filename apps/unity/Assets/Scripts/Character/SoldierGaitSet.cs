using TenTides.Core.Character;
using UnityEngine;

namespace TenTides.Character
{
    /// <summary>Chu kỳ bước lấy mẫu từ clip mocap; dựng bằng SoldierGaitBake. Thiếu asset thì lính dùng nhịp chân thủ tục cũ.</summary>
    public sealed class SoldierGaitSet : ScriptableObject
    {
        public const string ResourceName = "SoldierGaitSet";
        public GaitClip[] clips = System.Array.Empty<GaitClip>();

        private static SoldierGaitSet s_default;
        private static bool s_loaded;

        /// <summary>Gọi sau khi dựng lại asset trong cùng phiên Editor.</summary>
        public static void Reload() => s_loaded = false;

        public static SoldierGaitSet Default
        {
            get
            {
                if (!s_loaded)
                {
                    s_default = Resources.Load<SoldierGaitSet>(ResourceName);
                    s_loaded = true;
                }
                return s_default;
            }
        }
    }
}
