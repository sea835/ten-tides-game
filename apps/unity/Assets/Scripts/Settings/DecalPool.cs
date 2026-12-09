using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace TenTides.Settings
{
    /// <summary>
    /// Pool DecalProjector cấp phát một lần. Mỗi loại decal có vòng tái dùng riêng (PerKind ô), nên số decal
    /// đang hiện bị chặn ở MaxDecals và không tạo đối tượng trong lúc bắn. Cần URP Decal renderer feature.
    /// Lỗ đạn dùng atlas biến thể (DecalLibrary.Get trả cỡ lưới): mỗi vết chọn một ô khác ô vừa dùng qua uvScale/uvBias,
    /// cùng một vật liệu nên vẫn gộp instancing; ba vết cũ nhất mỗi loại nhạt dần (fadeFactor) trước khi bị tái dùng.
    /// </summary>
    public sealed class DecalPool : MonoBehaviour
    {
        public const int KindCount = 7;
        /// <summary>32 vết mỗi loại: đủ cho một tường ăn 30 phát mà vết đầu chưa bị thay.</summary>
        public const int PerKind = 32;
        public const int MaxDecals = KindCount * PerKind;

        private const float DecalDepth = 0.25f;
        private const float DrawDistance = 60f;
        private const string DecalShaderName = "Shader Graphs/Decal"; // URP Decal.shadergraph

        private readonly DecalProjector[] _projectors = new DecalProjector[MaxDecals];
        private readonly bool[] _used = new bool[MaxDecals];
        private readonly int[] _tileOf = new int[MaxDecals];
        private readonly int[] _next = new int[KindCount];
        private readonly int[] _grid = new int[KindCount];
        private readonly int[] _lastTile = new int[KindCount];
        private bool _prewarmed;
        private System.Random _rng = new System.Random(20261209);

        public bool IsReady => _prewarmed;

        public int ActiveCount
        {
            get
            {
                int n = 0;
                for (int i = 0; i < MaxDecals; i++)
                {
                    if (_used[i]) n++;
                }
                return n;
            }
        }

        public int PooledObjectCount => transform.childCount;

        /// <summary>Số ô mỗi cạnh atlas đang dùng cho loại (1 = không phải atlas). 0 nếu chưa prewarm.</summary>
        public int TileGridOf(DecalKind kind) => _grid[(int)kind];

        /// <summary>Ô atlas của vết vừa đặt gần nhất cho loại (−1 nếu chưa có).</summary>
        public int LastTileOf(DecalKind kind) => _lastTile[(int)kind];

        /// <summary>Đặt hạt giống ngẫu nhiên (test, ảnh chụp cần lặp lại được).</summary>
        public void SetSeed(int seed) => _rng = new System.Random(seed);

        public void Prewarm(DecalLibrary library)
        {
            if (_prewarmed)
            {
                return;
            }

            Shader shader = ShaderLibrary.Find(DecalShaderName);
            if (shader == null)
            {
                return; // shortcut: không có shader decal (renderer không hỗ trợ) thì pool tắt, không vẽ gì
            }

            // Không có thư viện cảnh (test, cảnh phụ): lỗ đạn vẫn lấy từ atlas sinh sẵn nếu có.
            DecalLibrary lib = library != null ? library : DecalLibrary.Generated;

            for (int k = 0; k < KindCount; k++)
            {
                int grid = 1;
                Material mat = lib != null ? lib.Get((DecalKind)k, out grid) : null;
                if (mat == null)
                {
                    // shortcut: không có DecalLibrary thì vật liệu dự phòng không có texture (không hiện); thêm RenderSetup vào cảnh
                    mat = new Material(shader) { name = "DecalFallback_" + (DecalKind)k };
                    grid = 1;
                }
                _grid[k] = Mathf.Max(1, grid);
                _lastTile[k] = -1;

                for (int j = 0; j < PerKind; j++)
                {
                    int slot = k * PerKind + j;
                    var go = new GameObject($"Decal_{(DecalKind)k}_{j}");
                    go.transform.SetParent(transform, false);
                    var p = go.AddComponent<DecalProjector>();
                    p.material = mat;
                    p.drawDistance = DrawDistance;
                    p.startAngleFade = 75f; // mặt gần song song hướng chiếu: mờ đi thay vì kéo vệt dài
                    p.endAngleFade = 88f;
                    p.size = new Vector3(0.3f, 0.3f, DecalDepth);
                    p.pivot = Vector3.zero; // mặc định URP (0, 0, 0.5) đẩy hộp chiếu 0.5 m vào trong bề mặt → không hiện
                    go.SetActive(false);
                    _projectors[slot] = p;
                    _tileOf[slot] = -1;
                }
            }

            _prewarmed = true;
        }

        // Con được tạo theo đúng thứ tự ô (k * PerKind + j) nên chỉ số con khớp với ô.
        private void Rebind()
        {
            int n = Mathf.Min(transform.childCount, MaxDecals);
            for (int i = 0; i < n; i++)
            {
                _projectors[i] = transform.GetChild(i).GetComponent<DecalProjector>();
            }
        }

        /// <summary>Ô atlas đang dùng ở một khe pool (−1 nếu khe chưa dùng). Cho test.</summary>
        public int TileAtSlot(int slot) => slot >= 0 && slot < MaxDecals ? _tileOf[slot] : -1;

        /// <summary>Đặt một decal vào ô kế tiếp của loại đó. Trả về false nếu pool chưa sẵn sàng.</summary>
        public bool Spawn(DecalKind kind, Vector3 point, Vector3 normal, float size)
        {
            if (!_prewarmed)
            {
                return false;
            }

            if (_projectors[0] == null)
            {
                Rebind(); // sau domain reload _prewarmed còn nhưng mảng tham chiếu (readonly) bị xoá
            }

            if (normal.sqrMagnitude < 1e-6f)
            {
                normal = Vector3.up;
            }
            normal.Normalize();

            int k = (int)kind;
            if (k < 0 || k >= KindCount)
            {
                return false;
            }
            int slot = k * PerKind + _next[k];
            _next[k] = (_next[k] + 1) % PerKind;

            DecalProjector p = _projectors[slot];
            if (p == null)
            {
                return false;
            }

            float roll = DecalVariants.RollDegrees(kind, (float)_rng.NextDouble());
            float s = size * DecalVariants.SizeScale(kind, (float)_rng.NextDouble());
            // Hộp chiếu phải cắt qua bề mặt: mặt trước cách điểm va 5 cm về phía người bắn, phần sau chìm vào bề mặt.
            p.transform.SetPositionAndRotation(
                point + normal * (0.05f - DecalDepth * 0.5f),
                Quaternion.LookRotation(-normal) * Quaternion.Euler(0f, 0f, roll));
            p.size = new Vector3(s, s, DecalDepth);

            int grid = _grid[k];
            int tile = DecalVariants.NextTile(_lastTile[k], grid, (float)_rng.NextDouble());
            _lastTile[k] = tile;
            _tileOf[slot] = tile;
            DecalVariants.TileUv(tile, grid, out Vector2 uvScale, out Vector2 uvBias);
            p.uvScale = uvScale;
            p.uvBias = uvBias;
            p.fadeFactor = 1f;

            // Ba vết cũ nhất của loại này (sắp bị tái dùng) nhạt dần.
            for (int age = PerKind - 3; age < PerKind; age++)
            {
                int j = (_next[k] + (PerKind - 1 - age)) % PerKind;
                int old = k * PerKind + j;
                if (old != slot && _used[old] && _projectors[old] != null)
                {
                    _projectors[old].fadeFactor = Mathf.Min(_projectors[old].fadeFactor, DecalVariants.AgeFade(age, PerKind));
                }
            }

            _used[slot] = true;
            p.gameObject.SetActive(true);
            return true;
        }
    }
}
