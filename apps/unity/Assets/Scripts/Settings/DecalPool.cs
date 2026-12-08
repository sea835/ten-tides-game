using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace TenTides.Settings
{
    /// <summary>
    /// Pool DecalProjector cấp phát một lần. Mỗi loại decal có vòng tái dùng riêng (PerKind ô), nên số decal
    /// đang hiện bị chặn ở MaxDecals và không tạo đối tượng trong lúc bắn. Cần URP Decal renderer feature.
    /// </summary>
    public sealed class DecalPool : MonoBehaviour
    {
        public const int KindCount = 6;
        public const int PerKind = 24;
        public const int MaxDecals = KindCount * PerKind;

        private const float DecalDepth = 0.25f;
        private const float DrawDistance = 60f;
        private const string DecalShaderName = "Shader Graphs/Decal"; // URP Decal.shadergraph

        private readonly DecalProjector[] _projectors = new DecalProjector[MaxDecals];
        private readonly bool[] _used = new bool[MaxDecals];
        private readonly int[] _next = new int[KindCount];
        private bool _prewarmed;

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

        public void Prewarm(DecalLibrary library)
        {
            if (_prewarmed)
            {
                return;
            }

            Shader shader = Shader.Find(DecalShaderName);
            if (shader == null)
            {
                return; // shortcut: không có shader decal (renderer không hỗ trợ) thì pool tắt, không vẽ gì
            }

            for (int k = 0; k < KindCount; k++)
            {
                Material mat = library != null ? library.Get((DecalKind)k) : null;
                if (mat == null)
                {
                    // shortcut: không có DecalLibrary thì vật liệu dự phòng không có texture (không hiện); thêm RenderSetup vào cảnh
                    mat = new Material(shader) { name = "DecalFallback_" + (DecalKind)k };
                }

                for (int j = 0; j < PerKind; j++)
                {
                    int slot = k * PerKind + j;
                    var go = new GameObject($"Decal_{(DecalKind)k}_{j}");
                    go.transform.SetParent(transform, false);
                    var p = go.AddComponent<DecalProjector>();
                    p.material = mat;
                    p.drawDistance = DrawDistance;
                    p.size = new Vector3(0.3f, 0.3f, DecalDepth);
                    p.pivot = Vector3.zero; // mặc định URP (0, 0, 0.5) đẩy hộp chiếu 0.5 m vào trong bề mặt → không hiện
                    go.SetActive(false);
                    _projectors[slot] = p;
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
            int slot = k * PerKind + _next[k];
            _next[k] = (_next[k] + 1) % PerKind;

            DecalProjector p = _projectors[slot];
            if (p == null)
            {
                return false;
            }
            // Hộp chiếu phải cắt qua bề mặt: mặt trước cách điểm va 5 cm về phía người bắn, phần sau chìm vào bề mặt.
            p.transform.SetPositionAndRotation(
                point + normal * (0.05f - DecalDepth * 0.5f),
                Quaternion.LookRotation(-normal) * Quaternion.Euler(0f, 0f, Random.value * 360f));
            p.size = new Vector3(size, size, DecalDepth);
            _used[slot] = true;
            p.gameObject.SetActive(true);
            return true;
        }
    }
}
