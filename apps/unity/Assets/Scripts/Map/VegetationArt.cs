using UnityEngine;

namespace TenTides.Map
{
    /// <summary>
    /// Tài nguyên thực vật (CC0 Poly Haven bark_brown_02 1k, atlas lá từ sprite lá có sẵn). Tạo một lần trong
    /// Assets/Settings và gắn vào cảnh; không đọc AssetDatabase lúc chạy. Tên lớp phải trùng tên tệp để Unity gắn script.
    /// </summary>
    [CreateAssetMenu(menuName = "TenTides/Vegetation Art", fileName = "VegetationArt")]
    public sealed class VegetationArt : ScriptableObject
    {
        [Tooltip("Shader TenTides/Vegetation/Instanced (giữ trong bản build)")]
        public Shader vegetationShader;
        public Texture2D barkAlbedo;
        public Texture2D barkNormal;
        public Texture2D barkArm;
        [Tooltip("Atlas lá 4×3 ô, alpha = hình lá (xem make_art.py: 10 lá trong ô, thứ tự hàng từ trên)")]
        public Texture2D leafAtlas;
    }
}
