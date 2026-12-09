using UnityEngine;

namespace TenTides.DestructionView
{
    /// <summary>
    /// Asset hiệu ứng phá huỷ dùng lúc chạy (khói lit có normal map). Cảnh không gắn sẵn thì nạp từ Resources
    /// (Assets/Materials/Fx/Resources/DestructionFxLibrary.asset, do TenTides/Decals/Generate Smoke Lit sinh) nên vẫn có trong bản build.
    /// </summary>
    [CreateAssetMenu(fileName = "DestructionFxLibrary", menuName = "TenTides/Destruction Fx Library")]
    public sealed class DestructionFxLibrary : ScriptableObject
    {
        public const string ResourcePath = "DestructionFxLibrary";

        private static DestructionFxLibrary _loaded;
        private static bool _tried;

        [SerializeField] private Material smokeLit;

        /// <summary>Vật liệu URP Particles/Lit: flipbook 4×4 khói cuộn + normal map, soft particles, nhận bóng.</summary>
        public Material SmokeLit => smokeLit;

        public static DestructionFxLibrary Load()
        {
            if (!_tried || _loaded == null)
            {
                _tried = true;
                _loaded = Resources.Load<DestructionFxLibrary>(ResourcePath);
            }
            return _loaded;
        }

#if UNITY_EDITOR
        public void EditorSet(Material smoke)
        {
            smokeLit = smoke;
            _tried = false;
        }
#endif
    }
}
