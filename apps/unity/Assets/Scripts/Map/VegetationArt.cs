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
        [Tooltip("Vật liệu bật GPU instancing của shader trên: cây chỉ vẽ bằng vật liệu tạo lúc chạy nên nếu không có tệp này bản build cắt mất biến thể INSTANCING_ON")]
        public Material instancingKeeper;
        public Texture2D barkAlbedo;
        public Texture2D barkNormal;
        public Texture2D barkArm;
        [Tooltip("Atlas chùm lá 4×3 ô, alpha = hình lá (10 ô có dùng)")]
        public Texture2D leafAtlas;
        [Tooltip("Normal map tiếp tuyến của atlas lá (OpenGL +Y up)")]
        public Texture2D leafNormal;
        [Tooltip("Tàu lá dừa cắt alpha (u dọc sống lá, v ngang lá)")]
        public Texture2D palmFrond;
        [Tooltip("Atlas 4 khóm cỏ cao cắt alpha (cùng bố cục 4 ô ngang)")]
        public Texture2D tallGrassAtlas;
    }
}
