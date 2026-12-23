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
        BulletSand = 6,
        BulletMud = 7,
    }

    /// <summary>
    /// Vật liệu decal (URP Decal shader) gán bằng Inspector; không dùng AssetDatabase lúc chạy.
    /// Scene gắn qua <see cref="RenderSetup"/>, đặt vào <see cref="Active"/> khi thức dậy.
    /// Lỗ đạn có thể là atlas <see cref="TileGrid"/>×<see cref="TileGrid"/> biến thể (sinh bằng TenTides/Decals/Generate Bullet Atlases);
    /// thư viện chưa có atlas thì lỗ đạn lấy từ thư viện sinh sẵn trong Resources (<see cref="GeneratedResourcePath"/>).
    /// </summary>
    [CreateAssetMenu(fileName = "DecalLibrary", menuName = "TenTides/Decal Library")]
    public sealed class DecalLibrary : ScriptableObject
    {
        /// <summary>Đường dẫn Resources của thư viện atlas lỗ đạn do editor sinh (Assets/Materials/Fx/Resources).</summary>
        public const string GeneratedResourcePath = "DecalLibraryGenerated";

        public static DecalLibrary Active { get; set; }

        private static DecalLibrary _generated;
        private static bool _generatedLoaded;

        [SerializeField] private Material bulletConcrete;
        [SerializeField] private Material bulletWood;
        [SerializeField] private Material bulletMetal;
        [SerializeField] private Material bulletDirt;
        [SerializeField] private Material bulletSand;
        [SerializeField] private Material bulletMud;
        [SerializeField] private Material blood;
        [SerializeField] private Material scorch;
        /// <summary>Số ô mỗi cạnh của atlas lỗ đạn (1 = một hình duy nhất, kiểu cũ).</summary>
        [SerializeField] private int bulletTileGrid = 1;

        /// <summary>Thư viện atlas sinh sẵn (Resources), null nếu chưa sinh. Nạp một lần.</summary>
        public static DecalLibrary Generated
        {
            get
            {
                if (!_generatedLoaded || _generated == null)
                {
                    _generatedLoaded = true;
                    _generated = Resources.Load<DecalLibrary>(GeneratedResourcePath);
                }
                return _generated;
            }
        }

        /// <summary>Số ô mỗi cạnh atlas của thư viện này (≥ 1).</summary>
        public int BulletTileGrid => Mathf.Max(1, bulletTileGrid);

        /// <summary>Vật liệu cho loại decal; lỗ đạn ưu tiên atlas (của mình, hoặc thư viện sinh sẵn nếu mình chưa có atlas).</summary>
        public Material Get(DecalKind kind) => Get(kind, out _);

        /// <summary>Như <see cref="Get(DecalKind)"/>, kèm số ô mỗi cạnh của atlas vật liệu trả về (1 nếu không phải atlas).</summary>
        public Material Get(DecalKind kind, out int tileGrid)
        {
            Material own = GetOwn(kind);
            if (DecalVariants.IsBullet(kind) && BulletTileGrid <= 1)
            {
                DecalLibrary gen = Generated;
                if (gen != null && gen != this && gen.BulletTileGrid > 1)
                {
                    Material atlas = gen.GetOwn(kind);
                    if (atlas != null)
                    {
                        tileGrid = gen.BulletTileGrid;
                        return atlas;
                    }
                }
            }
            tileGrid = DecalVariants.IsBullet(kind) ? BulletTileGrid : 1;
            return own;
        }

        /// <summary>Vật liệu gán trực tiếp trên thư viện này (không tra thư viện sinh sẵn). Cát chưa gán thì dùng đất.</summary>
        public Material GetOwn(DecalKind kind)
        {
            switch (kind)
            {
                case DecalKind.BulletWood: return bulletWood;
                case DecalKind.BulletMetal: return bulletMetal;
                case DecalKind.BulletDirt: return bulletDirt;
                case DecalKind.BulletSand: return bulletSand != null ? bulletSand : bulletDirt;
                case DecalKind.BulletMud: return bulletMud != null ? bulletMud : bulletDirt;
                case DecalKind.Blood: return blood;
                case DecalKind.Scorch: return scorch;
                default: return bulletConcrete;
            }
        }

#if UNITY_EDITOR
        /// <summary>Chỉ cho editor sinh asset: gán vật liệu lỗ đạn và cỡ atlas.</summary>
        public void EditorSetBullets(Material concrete, Material wood, Material metal, Material dirt, Material sand, int tileGrid)
            => EditorSetBullets(concrete, wood, metal, dirt, sand, null, tileGrid);

        /// <summary>Chỉ cho editor sinh asset: gán đủ vật liệu lỗ đạn (kể cả bùn) và cỡ atlas.</summary>
        public void EditorSetBullets(Material concrete, Material wood, Material metal, Material dirt, Material sand, Material mud, int tileGrid)
        {
            bulletConcrete = concrete;
            bulletWood = wood;
            bulletMetal = metal;
            bulletDirt = dirt;
            bulletSand = sand;
            bulletMud = mud;
            bulletTileGrid = Mathf.Max(1, tileGrid);
            _generatedLoaded = false;
        }
#endif
    }

    /// <summary>
    /// Logic thuần chọn biến thể decal: loại lỗ đạn theo vật liệu khối, ô atlas ngẫu nhiên không lặp liền, góc xoay
    /// (gỗ giữ thớ theo chiều dọc), cỡ dao động. Không đụng GameObject để test được.
    /// </summary>
    public static class DecalVariants
    {
        public static bool IsBullet(DecalKind kind)
        {
            return kind == DecalKind.BulletConcrete || kind == DecalKind.BulletWood || kind == DecalKind.BulletMetal
                || kind == DecalKind.BulletDirt || kind == DecalKind.BulletSand || kind == DecalKind.BulletMud;
        }

        /// <summary>
        /// Lỗ đạn theo BoxMat của khối trúng. Khớp WeaponController.BulletDecalForMat, riêng bao cát ra vân cát, bùn ra vũng bùn.
        /// </summary>
        public static DecalKind BulletKindForMat(string mat)
        {
            switch (mat)
            {
                case "wood":
                case "fence":
                    return DecalKind.BulletWood;
                case "metal":
                case "container":
                case "hull":
                case "rust":
                case "sign":
                case "roof":
                    return DecalKind.BulletMetal;
                case "sandbag":
                case "sand":
                    return DecalKind.BulletSand;
                case "mud":
                    return DecalKind.BulletMud;
                case "dirt":
                    return DecalKind.BulletDirt;
                default:
                    return DecalKind.BulletConcrete;
            }
        }

        /// <summary>uvScale/uvBias của DecalProjector cho ô <paramref name="tile"/> trong atlas grid×grid (hàng 0 ở dưới).</summary>
        public static void TileUv(int tile, int grid, out Vector2 scale, out Vector2 bias)
        {
            grid = Mathf.Max(1, grid);
            int count = grid * grid;
            tile = ((tile % count) + count) % count;
            float s = 1f / grid;
            scale = new Vector2(s, s);
            bias = new Vector2((tile % grid) * s, (tile / grid) * s);
        }

        /// <summary>
        /// Ô kế tiếp: ngẫu nhiên trong [0, grid²) nhưng khác ô vừa dùng (<paramref name="previous"/>), để hai lỗ liền nhau
        /// không bao giờ cùng hình. <paramref name="r01"/> là số ngẫu nhiên trong [0, 1).
        /// </summary>
        public static int NextTile(int previous, int grid, float r01)
        {
            int count = Mathf.Max(1, grid) * Mathf.Max(1, grid);
            if (count == 1) return 0;
            int pick = Mathf.Min(count - 2, Mathf.FloorToInt(Mathf.Clamp01(r01) * (count - 1)));
            if (previous >= 0 && previous < count && pick >= previous) pick++;
            return pick;
        }

        /// <summary>
        /// Góc xoay quanh pháp tuyến (độ). Gỗ: thớ vân dọc nên chỉ lệch ±12°, có khi lật 180°; cát: vệt cát chảy luôn
        /// hướng xuống nên chỉ lệch ±15°; loại khác xoay tự do.
        /// </summary>
        public static float RollDegrees(DecalKind kind, float r01)
        {
            if (kind == DecalKind.BulletWood)
            {
                float jitter = (r01 * 2f - 1f) * 12f;
                return r01 > 0.5f ? 180f + jitter : jitter;
            }
            if (kind == DecalKind.BulletSand)
            {
                return (r01 * 2f - 1f) * 15f;
            }
            return r01 * 360f;
        }

        /// <summary>Hệ số cỡ: lỗ đạn dao động 0.85–1.2 (đất/cát loe rộng hơn), máu/cháy giữ nguyên.</summary>
        public static float SizeScale(DecalKind kind, float r01)
        {
            switch (kind)
            {
                case DecalKind.BulletDirt:
                case DecalKind.BulletSand:
                    return 1.1f + r01 * 0.45f;
                case DecalKind.BulletMud:
                    return 1.25f + r01 * 0.50f;
                case DecalKind.BulletWood:
                case DecalKind.BulletConcrete:
                case DecalKind.BulletMetal:
                    return 0.85f + r01 * 0.35f;
                default:
                    return 1f;
            }
        }

        /// <summary>
        /// Độ đậm theo tuổi trong vòng tái dùng: <paramref name="age"/> = 0 là vết mới nhất, perKind − 1 là vết sắp bị thay.
        /// Ba vết cũ nhất nhạt dần để lúc tái dùng không thấy vết biến mất đột ngột.
        /// </summary>
        public static float AgeFade(int age, int perKind)
        {
            int fromEnd = perKind - 1 - age;
            if (fromEnd <= 0) return 0.35f;
            if (fromEnd == 1) return 0.6f;
            if (fromEnd == 2) return 0.85f;
            return 1f;
        }
    }
}
