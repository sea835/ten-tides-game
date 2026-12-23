using System.Collections.Generic;
using TenTides.Map;
using TenTides.Settings;
using UnityEngine;

namespace TenTides.AtmosphereView
{
    /// <summary>
    /// Mặt ướt cho vật liệu URP Lit của bản đồ (16 vật liệu Surfaces, bản tint, chi tiết nhà, đồ vật). Khi gắn bản đồ,
    /// mỗi vật liệu đục được thay bằng MỘT bản sao riêng (renderer dùng chung vật liệu vẫn dùng chung bản sao, giữ SRP
    /// Batcher/instancing); theo độ ướt bản sao tối màu và bóng lên (WetnessMath). Asset .mat không bao giờ bị sửa, nên
    /// MapLoader đọc màu gốc để tint vẫn đúng và Editor không lưu nhầm. Địa hình (TerrainLayer) và cỏ ướt trong shader
    /// qua biến toàn cục _TT_Wetness, không qua lớp này. Vật liệu đọng vũng (PuddleSurfaces: đường, bê tông, sàn đá)
    /// thì bản sao đổi sang shader TenTides/Surfaces/PuddleLit (cùng thuộc tính URP Lit) để có vũng + gợn mưa.
    /// </summary>
    public sealed class WetSurfaces
    {
        private sealed class Entry
        {
            public Material Original;
            public Material Wet;
            public Color BaseColor;
            public float Smoothness;
            public float Metallic;
            public bool Puddles;
            public float BumpScale = 1f;
            public bool HasBump;
        }

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int SmoothnessId = Shader.PropertyToID("_Smoothness");
        private static readonly int MetallicId = Shader.PropertyToID("_Metallic");
        private static readonly int BumpScaleId = Shader.PropertyToID("_BumpScale");

        /// <summary>Bỏ qua thay đổi nhỏ hơn mức này (không ghi vật liệu mỗi khung khi độ ướt đứng yên).</summary>
        public const float UpdateThreshold = 0.004f;

        private readonly List<Entry> _entries = new List<Entry>();
        private readonly Dictionary<Material, Entry> _byOriginal = new Dictionary<Material, Entry>();
        private readonly Dictionary<Material, Entry> _byWet = new Dictionary<Material, Entry>();
        private readonly List<Renderer> _renderers = new List<Renderer>();
        private readonly List<Material[]> _originalArrays = new List<Material[]>();
        private readonly List<Material> _scratch = new List<Material>();
        private LoadedMap _map;
        private float _applied = -1f;

        public LoadedMap Map => _map;
        /// <summary>Số vật liệu (bản sao) đang theo dõi.</summary>
        public int MaterialCount => _entries.Count;
        /// <summary>Số renderer đã đổi sang bản sao ướt.</summary>
        public int RendererCount => _renderers.Count;
        /// <summary>Độ ướt đã áp lần cuối (−1: chưa áp).</summary>
        public float Applied => _applied;
        /// <summary>Shader cho bản sao của vật liệu đọng vũng (null: không đổi shader, không có vũng trên Surfaces).</summary>
        public Shader PuddleShader { get; set; }
        /// <summary>Số bản sao đang dùng shader vũng.</summary>
        public int PuddleMaterialCount
        {
            get
            {
                int n = 0;
                for (int i = 0; i < _entries.Count; i++) if (_entries[i].Puddles) n++;
                return n;
            }
        }

        /// <summary>Gắn vào bản đồ mới (trả renderer của bản đồ cũ về vật liệu gốc và huỷ bản sao trước).</summary>
        public void Bind(LoadedMap map)
        {
            if (ReferenceEquals(map, _map)) return;
            Restore();
            _map = map;
            if (map == null || map.Root == null) return;
            BindRoot(map.Root, map.WaterObject);
        }

        /// <summary>Đổi vật liệu đục của mọi renderer dưới root sang bản sao ướt (bỏ qua đối tượng `exclude`, vd mặt nước).</summary>
        public void BindRoot(GameObject root, GameObject exclude = null)
        {
            if (root == null) return;
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            GameObject water = exclude;
            foreach (Renderer r in renderers)
            {
                if (r == null || (water != null && r.gameObject == water)) continue;
                if (r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) continue;
                r.GetSharedMaterials(_scratch);
                Material[] swapped = null;
                for (int i = 0; i < _scratch.Count; i++)
                {
                    Entry e = EntryFor(_scratch[i]);
                    if (e == null) continue;
                    if (swapped == null) swapped = _scratch.ToArray();
                    swapped[i] = e.Wet;
                }
                if (swapped == null) continue;
                _originalArrays.Add(_scratch.ToArray());
                _renderers.Add(r);
                r.sharedMaterials = swapped;
            }
            _scratch.Clear();
        }

        /// <summary>Bản sao ướt của một vật liệu (null nếu vật liệu không phải URP Lit đục).</summary>
        public Material WetCopyOf(Material original)
        {
            return original != null && _byOriginal.TryGetValue(original, out Entry e) ? e.Wet : null;
        }

        private Entry EntryFor(Material m)
        {
            if (m == null) return null;
            if (_byOriginal.TryGetValue(m, out Entry found)) return found;
            if (_byWet.TryGetValue(m, out Entry own)) return own;
            if (!m.HasProperty(BaseColorId) || !m.HasProperty(SmoothnessId) ||
                m.renderQueue >= (int)UnityEngine.Rendering.RenderQueue.AlphaTest + 50)
            {
                _byOriginal[m] = null;
                return null;
            }
            var e = new Entry
            {
                Original = m,
                Wet = new Material(m) { name = m.name + "_Wet" },
                BaseColor = m.GetColor(BaseColorId),
                Smoothness = m.GetFloat(SmoothnessId),
                Metallic = m.HasProperty(MetallicId) ? m.GetFloat(MetallicId) : 0f,
                HasBump = m.HasProperty(BumpScaleId),
                BumpScale = m.HasProperty(BumpScaleId) ? m.GetFloat(BumpScaleId) : 1f,
            };
            // Vũng: nhận cả URP Lit đục lẫn vật liệu tường/sàn đã gắn PuddleLit (nhờ MapLoader phong hoá), giữ hàng vẽ và thuộc tính _TT_*.
            bool isLit = m.shader != null && m.shader.name == ShaderLibrary.LitName;
            bool isPuddleLit = m.shader != null && m.shader.name == PuddleSurfaces.ShaderName;
            if (PuddleShader != null && (isLit || isPuddleLit) && PuddleSurfaces.Accepts(m.name))
            {
                if (isLit)
                {
                    int queue = e.Wet.renderQueue;
                    e.Wet.shader = PuddleShader;
                    e.Wet.renderQueue = queue;
                }
                e.Puddles = true;
            }
            _byOriginal[m] = e;
            _byWet[e.Wet] = e;
            _entries.Add(e);
            _applied = -1f;
            return e;
        }

        /// <summary>Áp độ ướt 0–1 lên các bản sao (bỏ qua nếu đổi chưa đủ UpdateThreshold, trừ khi force hoặc về 0).</summary>
        public void Apply(float wet, bool force = false)
        {
            wet = Mathf.Clamp01(wet);
            bool reachedDry = wet <= 0f && _applied > 0f;
            if (!force && !reachedDry && _applied >= 0f && Mathf.Abs(wet - _applied) < UpdateThreshold) return;
            for (int i = 0; i < _entries.Count; i++)
            {
                Entry e = _entries[i];
                if (e.Wet == null) continue;
                e.Wet.SetColor(BaseColorId, WetnessMath.WetColor(e.BaseColor, wet, e.Smoothness, e.Metallic));
                e.Wet.SetFloat(SmoothnessId, WetnessMath.Smoothness(wet, e.Smoothness));
                if (e.HasBump) e.Wet.SetFloat(BumpScaleId, e.BumpScale * WetnessMath.NormalScale(wet));
            }
            _applied = wet;
        }

        /// <summary>Trả renderer còn sống về vật liệu gốc, huỷ bản sao và quên bản đồ.</summary>
        public void Restore()
        {
            // Ngược thứ tự ghi: renderer gắn hai lần vẫn về đúng vật liệu gốc đầu tiên.
            for (int i = _renderers.Count - 1; i >= 0; i--)
            {
                if (_renderers[i] != null) _renderers[i].sharedMaterials = _originalArrays[i];
            }
            for (int i = 0; i < _entries.Count; i++)
            {
                Material wet = _entries[i].Wet;
                if (wet == null) continue;
                if (Application.isPlaying) Object.Destroy(wet);
                else Object.DestroyImmediate(wet);
            }
            _renderers.Clear();
            _originalArrays.Clear();
            _entries.Clear();
            _byOriginal.Clear();
            _byWet.Clear();
            _map = null;
            _applied = -1f;
        }
    }
}
