using UnityEngine;

namespace TenTides.Character
{
    /// <summary>
    /// Vật liệu trang bị lính theo phe. Asset nằm ở Assets/Materials/Soldier/Resources/SoldierGearLibrary.asset để bản build
    /// có tham chiếu serialize (không cần AssetDatabase, mẫu Map/MapArtLibrary.cs); tạo/cập nhật bằng
    /// SoldierLookBake.Bake (Editor/Shots/Soldier). Không có TS tương ứng (Unity thuần).
    /// </summary>
    [CreateAssetMenu(menuName = "Ten Tides/Soldier Gear Library")]
    public sealed class SoldierGearLibrary : ScriptableObject
    {
        public const string ResourceName = "SoldierGearLibrary";

        [SerializeField] private Material blueGear;
        [SerializeField] private Material redGear;
        [SerializeField] private Material blueSuit;
        [SerializeField] private Material redSuit;
        [SerializeField] private Material gloves;
        [SerializeField] private Material[] gunGear; // gear_* của súng góc nhìn thứ nhất (Materials/Guns): súng trên lính dùng chung để không trắng bệch

        /// <summary>Vật liệu atlas trang bị (URP Lit, có normal + metallic/smoothness) của phe.</summary>
        public Material GearFor(bool red) => red ? redGear : blueGear;

        /// <summary>Vật liệu áo camo của phe (cùng asset RemotePlayers dùng ở ô 4).</summary>
        public Material SuitFor(bool red) => red ? redSuit : blueSuit;

        public Material Gloves => gloves;

        /// <summary>Vật liệu súng theo khoá ("metal", "poly", "tan"...); null nếu không có.</summary>
        public Material GunGearFor(string key)
        {
            if (gunGear == null) return null;
            string want = "gear_" + key;
            for (int i = 0; i < gunGear.Length; i++)
                if (gunGear[i] != null && string.Equals(gunGear[i].name, want, System.StringComparison.OrdinalIgnoreCase)) return gunGear[i];
            return null;
        }

        private static SoldierGearLibrary s_current;
        private static bool s_loaded;

        /// <summary>Thư viện nạp từ Resources (một lần).</summary>
        public static SoldierGearLibrary Current
        {
            get
            {
                if (!s_loaded || s_current == null)
                {
                    s_current = Resources.Load<SoldierGearLibrary>(ResourceName);
                    s_loaded = true;
                }
                return s_current;
            }
        }

#if UNITY_EDITOR
        /// <summary>Chỉ Editor (SoldierLookBake): gán vật liệu.</summary>
        public void EditorSet(Material blueGearMat, Material redGearMat, Material blueSuitMat, Material redSuitMat, Material glovesMat)
        {
            blueGear = blueGearMat;
            redGear = redGearMat;
            blueSuit = blueSuitMat;
            redSuit = redSuitMat;
            gloves = glovesMat;
        }
#endif
    }
}
