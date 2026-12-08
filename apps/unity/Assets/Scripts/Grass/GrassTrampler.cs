using System.Collections.Generic;
using UnityEngine;

namespace TenTides.GrassView
{
    /// <summary>
    /// Điểm làm cỏ rạp (lính, xe): gắn vào gốc đối tượng, GrassField đọc danh sách Active mỗi khung (tối đa 64 điểm).
    /// Bán kính tính theo mét trên mặt đất (xz); cỏ trong bán kính bị đẩy ra và rạp xuống.
    /// </summary>
    public sealed class GrassTrampler : MonoBehaviour
    {
        public const int MaxPoints = 64;

        public static readonly List<GrassTrampler> Active = new List<GrassTrampler>();

        [Tooltip("Bán kính rạp cỏ (m): lính ~0,8, xe ~2,5")]
        [SerializeField] private float radius = 0.8f;

        public float Radius { get => radius; set => radius = value; }

        private void OnEnable() => Active.Add(this);

        private void OnDisable() => Active.Remove(this);

        /// <summary>
        /// Ghi (x, y, z, bán kính) của tối đa dst.Length điểm vào dst; trả số điểm đã ghi. Không cấp phát.
        /// Có near (vị trí camera) và nguồn nhiều hơn chỗ: giữ các điểm gần near nhất (trận 100 lính + xe vượt 64).
        /// </summary>
        public static int Pack(IReadOnlyList<GrassTrampler> sources, Vector4[] dst, Vector3? near = null)
        {
            int n = 0;
            int max = Mathf.Min(dst.Length, MaxPoints);
            for (int i = 0; i < sources.Count; i++)
            {
                GrassTrampler t = sources[i];
                if (t == null || !t.isActiveAndEnabled) continue;
                Vector3 p = t.transform.position;
                var v = new Vector4(p.x, p.y, p.z, t.radius);
                if (n < max) { dst[n++] = v; continue; }
                if (!near.HasValue) break;
                // Đầy: thay điểm xa nhất nếu điểm mới gần hơn (O(n·64), n ~ 150).
                Vector3 c = near.Value;
                int far = 0;
                float farD = -1f;
                for (int k = 0; k < n; k++)
                {
                    float d = Sq(dst[k], c);
                    if (d > farD) { farD = d; far = k; }
                }
                if (Sq(v, c) < farD) dst[far] = v;
            }
            return n;
        }

        private static float Sq(Vector4 a, Vector3 c)
        {
            float dx = a.x - c.x, dz = a.z - c.z;
            return dx * dx + dz * dz;
        }
    }
}
