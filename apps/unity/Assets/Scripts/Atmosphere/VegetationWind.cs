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

        public void Restore()
        {
            for (int i = 0; i < _materials.Count; i++)
            {
                if (_materials[i] != null) _materials[i].SetFloat(WindStrengthId, _base[i]);
            }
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
