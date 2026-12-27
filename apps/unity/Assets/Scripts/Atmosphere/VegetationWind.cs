using System.Collections.Generic;
using TenTides.Map;
using TenTides.Settings;
using UnityEngine;

namespace TenTides.AtmosphereView
{
    /// <summary>
    /// Gió cho cây/cỏ cao/đồ vặt (B-VIS-5): MapVegetation tạo vật liệu TenTides/Vegetation/Instanced lúc nạp với biên độ
    /// _WindStrength cố định; lớp này ghi lại biên độ gốc của các vật liệu đó (một lần mỗi bản đồ) rồi nhân theo gió
    /// tức thời (WindMath.VegetationScale × cơn giật). Không đổi _WindSpeed: shader tính pha = thời gian × tốc độ, đổi
    /// tốc độ giữa chừng sẽ làm cây giật cục. Hướng lắc do shader tự đọc từ biến toàn cục _TT_Wind (AtmosphereController đặt theo
    /// hướng gió), nên lớp này chỉ lo biên độ.
    /// Chỉ đụng vật liệu tạo lúc chạy (asset .mat không bị sửa).
    /// </summary>
    public sealed class VegetationWind
    {
        private static readonly int WindStrengthId = Shader.PropertyToID("_WindStrength");

        private readonly List<Material> _materials = new List<Material>();
        private readonly List<float> _base = new List<float>();
        // Khóm cỏ cao (vật liệu "…TallGrass"): đêm và chiều nắng thấp xanh/vàng chanh chói hơn cảnh quanh nên nhuộm trầm lại.
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private readonly List<Material> _grass = new List<Material>();
        private readonly List<Color> _grassBase = new List<Color>();
        private Color _grassTint = Color.white;
        private static readonly int TranslucencyId = Shader.PropertyToID("_Translucency");
        private readonly List<float> _trans = new List<float>();
        private float _transScale = 1f;
        private LoadedMap _map;
        private float _applied = -1f;

        public int MaterialCount => _materials.Count;
        public float Applied => _applied;

        /// <summary>Gom vật liệu cây của bản đồ vừa nạp (trả bản đồ cũ về biên độ gốc trước).</summary>
        public void Bind(LoadedMap map)
        {
            if (ReferenceEquals(map, _map)) return;
            Restore();
            _map = map;
            if (map == null) return;
            Shader shader = MapVegetation.Art != null && MapVegetation.Art.vegetationShader != null
                ? MapVegetation.Art.vegetationShader
                : ShaderLibrary.Find(MapVegetation.ShaderName);
            if (shader == null) return;
            foreach (Material m in Resources.FindObjectsOfTypeAll<Material>())
            {
                if (m == null || m.shader != shader || !m.HasProperty(WindStrengthId)) continue;
                if (IsAsset(m)) continue;
                Add(m);
            }
        }

        /// <summary>Thêm một vật liệu (test hoặc nguồn khác).</summary>
        public void Add(Material m)
        {
            if (m == null || _materials.Contains(m)) return;
            _materials.Add(m);
            _base.Add(m.GetFloat(WindStrengthId));
            _applied = -1f;
            _trans.Add(m.HasProperty(TranslucencyId) ? m.GetFloat(TranslucencyId) : 0f);
            _transScale = 1f;
            if (m.name.Contains("TallGrass") && m.HasProperty(BaseColorId))
            {
                _grass.Add(m);
                _grassBase.Add(m.GetColor(BaseColorId));
                _grassTint = Color.white;
            }
        }

        /// <summary>Nhân biên độ gốc với hệ số (bỏ qua nếu đổi &lt; 0,5 %).</summary>
        public void Apply(float scale)
        {
            if (_applied >= 0f && Mathf.Abs(scale - _applied) < 0.005f * Mathf.Max(1f, _applied)) return;
            for (int i = 0; i < _materials.Count; i++)
            {
                if (_materials[i] != null) _materials[i].SetFloat(WindStrengthId, _base[i] * scale);
            }
            _applied = scale;
        }

        /// <summary>Hệ số màu cỏ cao (giá trị sRGB, nhân vào _BaseColor).</summary>
        public static Color GrassTint(float night, float evening)
        {
            Color c = Color.Lerp(Color.white, new Color(0.79f, 0.76f, 0.76f), Mathf.Clamp01(evening));
            return Color.Lerp(c, new Color(0.68f, 0.68f, 0.78f), Mathf.Clamp01(night));
        }

        public void ApplyLight(float night, float evening)
        {
            // Lá xuyên sáng nhân với nắng cam: chiều/đêm giảm để tán không phát sáng.
            float scale = 1f - 0.6f * Mathf.Clamp01(Mathf.Max(evening, night));
            if (Mathf.Abs(scale - _transScale) > 0.01f)
            {
                for (int i = 0; i < _materials.Count; i++)
                {
                    if (_materials[i] != null && _materials[i].HasProperty(TranslucencyId)) _materials[i].SetFloat(TranslucencyId, _trans[i] * scale);
                }
                _transScale = scale;
            }
            Color tint = GrassTint(night, evening);
            if (tint == _grassTint) return;
            for (int i = 0; i < _grass.Count; i++)
            {
                if (_grass[i] != null) _grass[i].SetColor(BaseColorId, _grassBase[i] * tint);
            }
            _grassTint = tint;
        }

        public void Restore()
        {
            for (int i = 0; i < _materials.Count; i++)
            {
                if (_materials[i] == null) continue;
                _materials[i].SetFloat(WindStrengthId, _base[i]);
                if (_materials[i].HasProperty(TranslucencyId)) _materials[i].SetFloat(TranslucencyId, _trans[i]);
            }
            _trans.Clear();
            _transScale = 1f;
            for (int i = 0; i < _grass.Count; i++)
            {
                if (_grass[i] != null) _grass[i].SetColor(BaseColorId, _grassBase[i]);
            }
            _grass.Clear();
            _grassBase.Clear();
            _grassTint = Color.white;
            _materials.Clear();
            _base.Clear();
            _map = null;
            _applied = -1f;
        }

        private static bool IsAsset(Material m)
        {
#if UNITY_EDITOR
            if (UnityEditor.EditorUtility.IsPersistent(m)) return true;
#endif
            // Đối tượng tạo lúc chạy có instance ID âm; asset nạp từ đĩa có ID dương.
            return m.GetInstanceID() > 0;
        }
    }
}
