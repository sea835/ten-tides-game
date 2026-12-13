using TenTides.Map;
using UnityEngine;

namespace TenTides.AtmosphereView
{
    /// <summary>
    /// Bản đồ "mái che mưa" cho vũng nước (B-VIS-4): lưới 1 m nhìn từ trên xuống, mỗi ô giữ độ cao mặt trên cao nhất của
    /// các khối bản đồ phủ ô đó (nhà, mái, cầu). Shader chỉ cho vũng/gợn ở điểm không thấp hơn mặt đó, nên sàn trong nhà,
    /// gầm cầu, dưới mái hiên không đọng vũng. Tính một lần khi gắn bản đồ từ dữ liệu khối (không render), đẩy qua biến
    /// toàn cục _TT_RainOcclusion (RFloat, lọc Point) + _TT_RainOccRect (gốc xz, 1/kích thước; z ≤ 0 = không có).
    /// Khối nhỏ (cột, biển, hàng rào) không che. Nhà sập vẫn giữ mái che cũ đến khi đổi bản đồ.
    /// </summary>
    public sealed class RainOcclusion
    {
        public static readonly int TextureId = Shader.PropertyToID("_TT_RainOcclusion");
        public static readonly int RectId = Shader.PropertyToID("_TT_RainOccRect");
        public static readonly int TexelId = Shader.PropertyToID("_TT_RainOccTexel");

        /// <summary>Kích thước ô (m).</summary>
        public const float CellMeters = 1f;
        /// <summary>Giá trị ô trống (không có gì che).</summary>
        public const float Open = -10000f;
        /// <summary>Khối có diện tích chân nhỏ hơn mức này (m²) không che mưa (cột, cọc, biển).</summary>
        public const float MinFootprint = 0.6f;

        private LoadedMap _map;
        private Texture2D _texture;

        public LoadedMap Map => _map;
        public Texture2D Texture => _texture;

        /// <summary>Dựng lại cho bản đồ mới (bỏ qua nếu cùng bản đồ). Null: gỡ và tắt.</summary>
        public void Bind(LoadedMap map)
        {
            if (ReferenceEquals(map, _map)) return;
            Release();
            _map = map;
            if (map == null || map.Placements == null || map.Placements.boxes == null || map.Meta == null) return;
            float half = map.Meta.half > 0f ? map.Meta.half : 240f;
            int res = Mathf.Clamp(Mathf.CeilToInt(2f * half / CellMeters), 16, 2048);
            float[] heights = Build(map.Placements.boxes, half, res);
            _texture = new Texture2D(res, res, TextureFormat.RFloat, false, true)
            {
                name = "TT_RainOcclusion",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontSave,
            };
            _texture.SetPixelData(heights, 0);
            _texture.Apply(false, true);
            Shader.SetGlobalTexture(TextureId, _texture);
            float inv = 1f / (2f * half);
            Shader.SetGlobalVector(RectId, new Vector4(-half, -half, inv, inv));
            Shader.SetGlobalVector(TexelId, new Vector4(res, res, 1f / res, 1f / res));
        }

        /// <summary>Huỷ texture và tắt mái che trong shader.</summary>
        public void Release()
        {
            Shader.SetGlobalVector(RectId, Vector4.zero);
            Shader.SetGlobalVector(TexelId, Vector4.zero);
            if (_texture != null)
            {
                if (Application.isPlaying) Object.Destroy(_texture);
                else Object.DestroyImmediate(_texture);
            }
            _texture = null;
            _map = null;
        }

        /// <summary>Khối có che mưa không (bỏ hàng rào, biển, khối chân nhỏ).</summary>
        public static bool Occludes(BoxPlacement b)
        {
            if (b == null) return false;
            if (b.mat == "fence" || b.mat == "sign") return false;
            return b.w * b.d >= MinFootprint;
        }

        /// <summary>
        /// Lưới res×res (hàng theo z, cột theo x; ô (0,0) ở góc −half) độ cao mặt trên cao nhất, toạ độ Unity
        /// (x = −x web như MapLoader). Khối nghiêng/quay lấy hộp bao trục của 8 đỉnh.
        /// </summary>
        public static float[] Build(BoxPlacement[] boxes, float half, int res)
        {
            var h = new float[res * res];
            for (int i = 0; i < h.Length; i++) h[i] = Open;
            if (boxes == null) return h;
            float cell = 2f * half / res;
            for (int k = 0; k < boxes.Length; k++)
            {
                BoxPlacement b = boxes[k];
                if (!Occludes(b)) continue;
                Vector3 center = new Vector3(-b.x, b.y, b.z);
                Quaternion rot = MapLoader.BoxRotation(b);
                Vector3 ext = new Vector3(b.w * 0.5f, b.h * 0.5f, b.d * 0.5f);
                Vector3 min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
                Vector3 max = new Vector3(float.MinValue, float.MinValue, float.MinValue);
                for (int c = 0; c < 8; c++)
                {
                    var corner = new Vector3((c & 1) != 0 ? ext.x : -ext.x, (c & 2) != 0 ? ext.y : -ext.y, (c & 4) != 0 ? ext.z : -ext.z);
                    Vector3 p = center + rot * corner;
                    min = Vector3.Min(min, p);
                    max = Vector3.Max(max, p);
                }
                // Chỉ ô có tâm nằm trong hộp bao (không loang sang ô bên cạnh).
                int x0 = Mathf.Max(0, Mathf.CeilToInt((min.x + half) / cell - 0.5f));
                int x1 = Mathf.Min(res - 1, Mathf.FloorToInt((max.x + half) / cell - 0.5f));
                int z0 = Mathf.Max(0, Mathf.CeilToInt((min.z + half) / cell - 0.5f));
                int z1 = Mathf.Min(res - 1, Mathf.FloorToInt((max.z + half) / cell - 0.5f));
                for (int z = z0; z <= z1; z++)
                {
                    int row = z * res;
                    for (int x = x0; x <= x1; x++)
                    {
                        if (max.y > h[row + x]) h[row + x] = max.y;
                    }
                }
            }
            return h;
        }

        /// <summary>Độ cao mái che tại (x, z) theo lưới Build (Open nếu ngoài lưới/không che).</summary>
        public static float Sample(float[] heights, float half, int res, float x, float z)
        {
            float cell = 2f * half / res;
            int ix = Mathf.FloorToInt((x + half) / cell);
            int iz = Mathf.FloorToInt((z + half) / cell);
            if (ix < 0 || iz < 0 || ix >= res || iz >= res) return Open;
            return heights[iz * res + ix];
        }

        /// <summary>Điểm ở độ cao y có hứng mưa không (khớp TT_RainExposedCell: dung sai 0,15 m cho mặt trên của chính khối).</summary>
        public static bool Exposed(float y, float coverTop) => y >= coverTop - 0.15f;

        /// <summary>
        /// Mức hứng mưa mượt 0–1 tại (x, y, z) (khớp TT_RainExposed, wave L): rung toạ độ ±OcclusionJitter ô theo nhiễu để
        /// mép không thẳng theo lưới, trộn song tuyến kết quả hứng/che của 4 ô quanh điểm rồi smoothstep(0,15; 0,85).
        /// Ngoài lưới coi như hứng mưa.
        /// </summary>
        public static float ExposedSoft(float[] heights, float half, int res, float x, float y, float z)
        {
            float cell = 2f * half / res;
            float gx = (x + half) / cell + (PuddleMath.ValueNoise(x * 0.9f + 3.1f, z * 0.9f + 3.1f) - 0.5f) * 2f * PuddleMath.OcclusionJitter;
            float gz = (z + half) / cell + (PuddleMath.ValueNoise(x * 0.9f - 8.7f, z * 0.9f - 8.7f) - 0.5f) * 2f * PuddleMath.OcclusionJitter;
            float bx = Mathf.Floor(gx - 0.5f), bz = Mathf.Floor(gz - 0.5f);
            float fx = gx - 0.5f - bx, fz = gz - 0.5f - bz;
            float Cell(float ix, float iz)
            {
                int cx = (int)ix, cz = (int)iz;
                if (cx < 0 || cz < 0 || cx >= res || cz >= res) return 1f;
                return Exposed(y, heights[cz * res + cx]) ? 1f : 0f;
            }
            float e00 = Cell(bx, bz), e10 = Cell(bx + 1f, bz), e01 = Cell(bx, bz + 1f), e11 = Cell(bx + 1f, bz + 1f);
            float a = e00 + (e10 - e00) * fx;
            float b = e01 + (e11 - e01) * fx;
            return PuddleMath.Smoothstep(0.15f, 0.85f, a + (b - a) * fz);
        }
    }
}
