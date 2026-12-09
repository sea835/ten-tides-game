using System;
using System.Collections.Generic;
using TenTides.Settings;
using UnityEngine;
using UnityEngine.Rendering;

namespace TenTides.VehiclesView
{
    /// <summary>
    /// Vẽ vết xích trên đất: một lưới động duy nhất (một draw call) gồm tối đa 256 đoạn, phủ sát địa hình,
    /// mờ dần tuyến tính và biến mất sau 30 giây (<see cref="TrackMarkLedger"/>).
    /// Không dùng DecalProjector nên không phụ thuộc renderer feature Decal.
    /// </summary>
    public sealed class TrackMarkRenderer : MonoBehaviour
    {
        /// <summary>Nâng vết lên khỏi mặt đất để khỏi z-fight (m).</summary>
        public const float Lift = 0.05f;
        /// <summary>Chu kỳ làm tươi độ mờ (giây).</summary>
        private const float RefreshInterval = 0.25f;
        /// <summary>Chiều dài vết ứng với một lần lặp texture theo trục V (m).</summary>
        private const float VLength = 0.7f;

        private static readonly Color MarkColor = new Color(0.075f, 0.058f, 0.042f, 0.62f);

        private readonly TrackMarkLedger _ledger = new TrackMarkLedger();
        private readonly List<UnityEngine.Object> _owned = new List<UnityEngine.Object>();
        private Vector3[] _verts;
        private Vector2[] _uvs;
        private Color[] _colors;
        private Mesh _mesh;
        private Material _material;
        private MeshFilter _filter;
        private MeshRenderer _renderer;
        private bool _dirty;
        private float _lastRefresh = -999f;

        public TrackMarkLedger Ledger => _ledger;
        /// <summary>Số đoạn còn nhìn thấy tại nowSec.</summary>
        public int ActiveCount(float nowSec) => _ledger.ActiveCount(nowSec);
        public MeshRenderer Renderer => _renderer;
        public Mesh Mesh => _mesh;

        private void EnsureBuilt()
        {
            if (_mesh != null) return;
            int n = TrackMarkLedger.MaxMarks;
            _verts = new Vector3[n * 4];
            _uvs = new Vector2[n * 4];
            _colors = new Color[n * 4];
            var tris = new int[n * 6];
            for (int i = 0; i < n; i++)
            {
                int v = i * 4;
                int t = i * 6;
                tris[t + 0] = v + 0; tris[t + 1] = v + 3; tris[t + 2] = v + 2;
                tris[t + 3] = v + 0; tris[t + 4] = v + 2; tris[t + 5] = v + 1;
            }

            _mesh = new Mesh { name = "TrackMarks", indexFormat = IndexFormat.UInt16 };
            _mesh.MarkDynamic();
            _mesh.vertices = _verts;
            _mesh.uv = _uvs;
            _mesh.colors = _colors;
            _mesh.triangles = tris;
            _mesh.bounds = new Bounds(Vector3.zero, new Vector3(4000f, 400f, 4000f));
            _owned.Add(_mesh);

            Shader shader = ShaderLibrary.ResolveParticlesUnlit();
            _material = new Material(shader) { name = "TrackMarks" };
            if (_material.HasProperty("_Surface")) _material.SetFloat("_Surface", 1f);
            if (_material.HasProperty("_Blend")) _material.SetFloat("_Blend", 0f);
            if (_material.HasProperty("_SrcBlend")) _material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            if (_material.HasProperty("_DstBlend")) _material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            if (_material.HasProperty("_ZWrite")) _material.SetFloat("_ZWrite", 0f);
            if (_material.HasProperty("_Cull")) _material.SetFloat("_Cull", 0f);
            _material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            Texture2D tex = TreadTextures.CreateMark(_owned);
            if (_material.HasProperty("_BaseMap")) _material.SetTexture("_BaseMap", tex);
            else _material.mainTexture = tex;
            if (_material.HasProperty("_BaseColor")) _material.SetColor("_BaseColor", Color.white);
            _material.renderQueue = (int)RenderQueue.Transparent - 10;
            _owned.Add(_material);

            _filter = gameObject.GetComponent<MeshFilter>();
            if (_filter == null) _filter = gameObject.AddComponent<MeshFilter>();
            _filter.sharedMesh = _mesh;
            _renderer = gameObject.GetComponent<MeshRenderer>();
            if (_renderer == null) _renderer = gameObject.AddComponent<MeshRenderer>();
            _renderer.sharedMaterial = _material;
            _renderer.shadowCastingMode = ShadowCastingMode.Off;
            _renderer.receiveShadows = false;
            _renderer.lightProbeUsage = LightProbeUsage.Off;
            _renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        /// <summary>
        /// Ghi một đoạn vết từ a đến b (toạ độ thế giới Unity, nằm trên đất) rộng 2*halfWidth.
        /// groundY(x, z) trả độ cao đất Unity tại điểm để phủ vết sát địa hình (null: dùng y của a, b).
        /// </summary>
        public void Add(Vector3 a, Vector3 b, float halfWidth, float nowSec, Func<float, float, float> groundY)
        {
            EnsureBuilt();
            Vector3 d = b - a;
            d.y = 0f;
            float len = d.magnitude;
            if (len < 0.02f) return;
            d /= len;
            Vector3 r = new Vector3(d.z, 0f, -d.x) * halfWidth;

            int slot = _ledger.Add(a, b, halfWidth, nowSec);
            int v = slot * 4;
            Vector3 c0 = a - r, c1 = a + r, c2 = b + r, c3 = b - r;
            _verts[v + 0] = Drape(c0, groundY);
            _verts[v + 1] = Drape(c1, groundY);
            _verts[v + 2] = Drape(c2, groundY);
            _verts[v + 3] = Drape(c3, groundY);
            float vLen = len / VLength;
            _uvs[v + 0] = new Vector2(0f, 0f);
            _uvs[v + 1] = new Vector2(1f, 0f);
            _uvs[v + 2] = new Vector2(1f, vLen);
            _uvs[v + 3] = new Vector2(0f, vLen);
            _dirty = true;
            _lastRefresh = -999f;
            Refresh(nowSec);
        }

        private static Vector3 Drape(Vector3 p, Func<float, float, float> groundY)
        {
            float y = groundY != null ? groundY(p.x, p.z) : p.y;
            return new Vector3(p.x, y + Lift, p.z);
        }

        /// <summary>Làm tươi độ mờ theo thời gian (gọi mỗi khung; chỉ làm việc nặng mỗi 0,25 giây hoặc khi có đoạn mới).</summary>
        public void Refresh(float nowSec)
        {
            if (_mesh == null) return;
            if (nowSec - _lastRefresh < RefreshInterval && !_dirty) return;
            _lastRefresh = nowSec;
            _dirty = false;

            bool any = false;
            for (int i = 0; i < TrackMarkLedger.MaxMarks; i++)
            {
                float a = _ledger.Alpha(i, nowSec);
                int v = i * 4;
                if (a <= 0f)
                {
                    if (_ledger[i].Used)
                    {
                        // Hết hạn: thu nhỏ về một điểm để không còn vẽ.
                        _verts[v] = _verts[v + 1] = _verts[v + 2] = _verts[v + 3] = Vector3.zero;
                    }
                    Color zero = new Color(0f, 0f, 0f, 0f);
                    _colors[v] = _colors[v + 1] = _colors[v + 2] = _colors[v + 3] = zero;
                    continue;
                }
                any = true;
                Color c = MarkColor;
                c.a *= a;
                _colors[v] = _colors[v + 1] = _colors[v + 2] = _colors[v + 3] = c;
            }

            _mesh.vertices = _verts;
            _mesh.uv = _uvs;
            _mesh.colors = _colors;
            if (_renderer != null) _renderer.enabled = any;
        }

        public void Clear()
        {
            _ledger.Clear();
            if (_mesh == null) return;
            Array.Clear(_verts, 0, _verts.Length);
            Array.Clear(_colors, 0, _colors.Length);
            _dirty = true;
            Refresh(0f);
        }

        private void LateUpdate()
        {
            if (_mesh != null) Refresh((float)Time.realtimeSinceStartupAsDouble);
        }

        private void OnDestroy()
        {
            for (int i = _owned.Count - 1; i >= 0; i--)
            {
                if (_owned[i] == null) continue;
                if (Application.isPlaying) Destroy(_owned[i]);
                else DestroyImmediate(_owned[i]);
            }
            _owned.Clear();
        }
    }
}
