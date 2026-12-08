using UnityEngine;

namespace TenTides.Settings
{
    /// <summary>Loại vết trên decal: lỗ đạn theo vật liệu bề mặt, máu, vết cháy nổ.</summary>
    public enum DecalKind
    {
        BulletConcrete = 0,
        BulletWood = 1,
        BulletMetal = 2,
        BulletDirt = 3,
        Blood = 4,
        Scorch = 5,
    }

    /// <summary>
    /// Vật liệu decal (URP Decal shader) gán bằng Inspector; không dùng AssetDatabase lúc chạy.
    /// Scene gắn qua <see cref="RenderSetup"/>, đặt vào <see cref="Active"/> khi thức dậy.
    /// </summary>
    [CreateAssetMenu(fileName = "DecalLibrary", menuName = "TenTides/Decal Library")]
    public sealed class DecalLibrary : ScriptableObject
    {
        public static DecalLibrary Active { get; set; }

        [SerializeField] private Material bulletConcrete;
        [SerializeField] private Material bulletWood;
        [SerializeField] private Material bulletMetal;
        [SerializeField] private Material bulletDirt;
        [SerializeField] private Material blood;
        [SerializeField] private Material scorch;

        public Material Get(DecalKind kind)
        {
            switch (kind)
            {
                case DecalKind.BulletWood: return bulletWood;
                case DecalKind.BulletMetal: return bulletMetal;
                case DecalKind.BulletDirt: return bulletDirt;
                case DecalKind.Blood: return blood;
                case DecalKind.Scorch: return scorch;
                default: return bulletConcrete;
            }
        }
    }
}
