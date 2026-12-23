using System;
using System.Collections.Generic;
using TenTides.Settings;
using UnityEngine;
using UnityEngine.Rendering;

namespace TenTides.Audio.Footsteps
{
    /// <summary>
    /// Pool dấu chân trên cát và bùn cho người chơi và lính gần (≤ 30 m): dùng một lưới động duy nhất (1 draw call),
    /// tối đa <see cref="MaxPrints"/> dấu (tròn vòng), mờ dần tuyến tính theo tuổi và biến mất sau <see cref="LifetimeSeconds"/> s.
    /// Không dùng DecalProjector nên không phụ thuộc URP Decal renderer feature.
    /// </summary>
    public sealed class FootprintPool : MonoBehaviour
    {
        public const int MaxPrints = 96;
        public const float MaxDistance = 30f;
        public const double LifetimeSeconds = 20.0;
        public const float Lift = 0.018f;
        private const float RefreshInterval = 0.25f;
        private const float MinStepDeltaSqr = 0.0025f;
        private const float HalfStanceWidth = 0.11f;
        private const int MaxTrackers = 64;

        private const MeshUpdateFlags NoValidate =
            MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontNotifyMeshUsers;

        private struct PrintSlot
        {
            public bool Active;
            public double BornSec;
            public Color32 BaseColor;
        }

        private struct EmitterTrack
        {
            public int Id;
            public Vector3 Pos;
            public Vector3 Fwd;
            public double LastSeen;
        }

        private readonly PrintSlot[] _slots = new PrintSlot[MaxPrints];
        private readonly List<EmitterTrack> _tracks = new List<EmitterTrack>(32);
        private readonly List<UnityEngine.Object> _owned = new List<UnityEngine.Object>();

        private Vector3[] _verts;
        private Vector2[] _uvs;
        private Color32[] _colors;
        private bool[] _hidden;
        private int _nextSlot;
        private int _vertLo = int.MaxValue, _vertHi = -1;
        private int _colorLo = int.MaxValue, _colorHi = -1;
        private bool _built;
        private bool _dirty;
        private double _lastRefresh = -999.0;
        private Func<double> _clock;

        private Mesh _mesh;
        private Material _material;
        private MeshFilter _filter;
        private MeshRenderer _renderer;

        public MeshRenderer Renderer => _renderer;
        public Mesh Mesh => _mesh;

        /// <summary>Tổng số dấu chân còn đang hiển thị ở thời điểm <paramref name="nowSec"/>.</summary>
        public int ActiveCountAt(double nowSec)
        {
            int n = 0;
            for (int i = 0; i < MaxPrints; i++)
            {
                if (_slots[i].Active && nowSec - _slots[i].BornSec < LifetimeSeconds) n++;
            }
            return n;
        }

        /// <summary>Gán đồng hồ (mặc định dùng AudioEngine Clock trong game, test có thể truyền đồng hồ giả).</summary>
        public void BindClock(Func<double> clock) => _clock = clock;

        /// <summary>Kiểm tra có nên tạo dấu chân cho bề mặt này không (chỉ cát và bùn).</summary>
        public static bool SupportsSurface(FootstepSurface surface) =>
            surface == FootstepSurface.Sand || surface == FootstepSurface.Mud;

        /// <summary>
        /// Ghi một dấu chân nếu bước thuộc cát/bùn, không phải trườn, và nằm trong ≤ 30 m quanh người nghe.
        /// Trả về true nếu đã đặt dấu mới vào pool.
        /// </summary>
        public bool TryRecordStep(
            int emitterId,
            Vector3 feet,
            FootstepKind kind,
            FootstepSurface surface,
            Vector3 listenerPos,
            int footIndex,
            double nowSec,
            Vector3? forwardHint = null,
            bool snapToGround = true)
        {
            if (!SupportsSurface(surface) || kind == FootstepKind.Prone) return false;
            Vector3 diff = feet - listenerPos;
            diff.y = 0f;
            if (diff.sqrMagnitude > MaxDistance * MaxDistance) return false;

            EnsureBuilt();
            Vector3 fwd = ResolveForward(emitterId, feet, nowSec, forwardHint);
            Vector3 right = new Vector3(fwd.z, 0f, -fwd.x);
            bool rightFoot = (footIndex & 1) != 0;
            Vector3 printPos = feet + right * (rightFoot ? HalfStanceWidth : -HalfStanceWidth);
            Vector3 normal = Vector3.up;

            if (snapToGround && Physics.Raycast(printPos + Vector3.up * 0.35f, Vector3.down, out RaycastHit hit, 0.9f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                printPos = hit.point;
                if (hit.normal.y > 0.35f) normal = hit.normal.normalized;
            }

            // Chiếu hướng bước lên mặt phẳng tiếp tuyến của mặt đất để không bị méo trên dốc.
            Vector3 slopeFwd = Vector3.ProjectOnPlane(fwd, normal);
            if (slopeFwd.sqrMagnitude < 1e-4f) slopeFwd = fwd;
            slopeFwd.Normalize();
            Vector3 slopeRight = Vector3.Cross(normal, slopeFwd).normalized;

            float halfW = surface == FootstepSurface.Mud ? 0.095f : 0.085f;
            float halfL = surface == FootstepSurface.Mud ? 0.160f : 0.150f;
            Color32 col = surface == FootstepSurface.Mud
                ? new Color32(28, 20, 13, 195)
                : new Color32(108, 90, 62, 130);

            PlaceQuad(printPos + normal * Lift, slopeRight * halfW, slopeFwd * halfL, rightFoot, col, nowSec);
            Refresh(nowSec, force: true);
            return true;
        }

        private void PlaceQuad(Vector3 center, Vector3 rx, Vector3 fz, bool mirrorU, Color32 col, double nowSec)
        {
            int slot = _nextSlot;
            _nextSlot = (_nextSlot + 1) % MaxPrints;

            int v = slot * 4;
            _verts[v + 0] = center - rx - fz;
            _verts[v + 1] = center + rx - fz;
            _verts[v + 2] = center + rx + fz;
            _verts[v + 3] = center - rx + fz;

            float u0 = mirrorU ? 1f : 0f;
            float u1 = mirrorU ? 0f : 1f;
            _uvs[v + 0] = new Vector2(u0, 0f);
            _uvs[v + 1] = new Vector2(u1, 0f);
            _uvs[v + 2] = new Vector2(u1, 1f);
            _uvs[v + 3] = new Vector2(u0, 1f);

            _colors[v + 0] = col;
            _colors[v + 1] = col;
            _colors[v + 2] = col;
            _colors[v + 3] = col;

            _slots[slot].Active = true;
            _slots[slot].BornSec = nowSec;
            _slots[slot].BaseColor = col;
            _hidden[slot] = false;

            if (slot < _vertLo) _vertLo = slot;
            if (slot > _vertHi) _vertHi = slot;
            if (slot < _colorLo) _colorLo = slot;
            if (slot > _colorHi) _colorHi = slot;
            _dirty = true;
        }

        private void LateUpdate()
        {
            if (!_built || !_dirty) return;
            double now = _clock != null ? _clock() : Time.realtimeSinceStartupAsDouble;
            Refresh(now, force: false);
        }

        /// <summary>Cập nhật độ mờ (20 s) và đẩy phần đỉnh/màu đổi lên GPU. Có thể gọi thẳng trong test.</summary>
        public void Refresh(double nowSec, bool force = false)
        {
            if (!_built) return;
            if (!force && nowSec - _lastRefresh < RefreshInterval) return;
            _lastRefresh = nowSec;

            bool anyVisible = false;
            for (int i = 0; i < MaxPrints; i++)
            {
                ref PrintSlot s = ref _slots[i];
                if (!s.Active) continue;
                double age = nowSec - s.BornSec;
                if (age >= LifetimeSeconds)
                {
                    s.Active = false;
                    if (!_hidden[i])
                    {
                        _hidden[i] = true;
                        int v = i * 4;
                        Vector3 p = _verts[v];
                        _verts[v + 1] = p;
                        _verts[v + 2] = p;
                        _verts[v + 3] = p;
                        _colors[v + 0] = default;
                        _colors[v + 1] = default;
                        _colors[v + 2] = default;
                        _colors[v + 3] = default;
                        if (i < _vertLo) _vertLo = i;
                        if (i > _vertHi) _vertHi = i;
                        if (i < _colorLo) _colorLo = i;
                        if (i > _colorHi) _colorHi = i;
                    }
                    continue;
                }

                anyVisible = true;
                float t = (float)(age / LifetimeSeconds);
                // Giữ nét rõ 35% đầu (~7 s), sau đó mờ dần mượt tới 0 ở giây 20.
                float fade = t <= 0.35f ? 1f : 1f - (t - 0.35f) / 0.65f;
                byte a = (byte)Mathf.Clamp(Mathf.RoundToInt(s.BaseColor.a * fade), 0, 255);
                Color32 c = new Color32(s.BaseColor.r, s.BaseColor.g, s.BaseColor.b, a);
                int vi = i * 4;
                if (_colors[vi].a != a)
                {
                    _colors[vi + 0] = c;
                    _colors[vi + 1] = c;
                    _colors[vi + 2] = c;
                    _colors[vi + 3] = c;
                    if (i < _colorLo) _colorLo = i;
                    if (i > _colorHi) _colorHi = i;
                }
            }

            if (_vertHi >= _vertLo)
            {
                int start = _vertLo * 4;
                int count = (_vertHi - _vertLo + 1) * 4;
                _mesh.SetVertexBufferData(_verts, start, start, count, 0, NoValidate);
                _mesh.SetVertexBufferData(_uvs, start, start, count, 1, NoValidate);
                _vertLo = int.MaxValue;
                _vertHi = -1;
            }
            if (_colorHi >= _colorLo)
            {
                int start = _colorLo * 4;
                int count = (_colorHi - _colorLo + 1) * 4;
                _mesh.SetVertexBufferData(_colors, start, start, count, 2, NoValidate);
                _colorLo = int.MaxValue;
                _colorHi = -1;
            }

            _dirty = anyVisible;
        }

        private Vector3 ResolveForward(int emitterId, Vector3 feet, double nowSec, Vector3? forwardHint)
        {
            Vector3 hint = forwardHint.HasValue ? forwardHint.Value : Vector3.zero;
            hint.y = 0f;

            int idx = -1;
            int oldestIdx = 0;
            for (int i = 0; i < _tracks.Count; i++)
            {
                if (_tracks[i].Id == emitterId) { idx = i; break; }
                if (_tracks[i].LastSeen < _tracks[oldestIdx].LastSeen) oldestIdx = i;
            }

            if (idx < 0)
            {
                Vector3 f = hint.sqrMagnitude > 1e-4f ? hint.normalized : Vector3.forward;
                var tr = new EmitterTrack { Id = emitterId, Pos = feet, Fwd = f, LastSeen = nowSec };
                if (_tracks.Count >= MaxTrackers) _tracks[oldestIdx] = tr;
                else _tracks.Add(tr);
                return f;
            }

            EmitterTrack cur = _tracks[idx];
            Vector3 delta = feet - cur.Pos;
            delta.y = 0f;
            Vector3 newFwd = delta.sqrMagnitude >= MinStepDeltaSqr
                ? delta.normalized
                : (hint.sqrMagnitude > 1e-4f ? hint.normalized : cur.Fwd);
            cur.Pos = feet;
            cur.Fwd = newFwd;
            cur.LastSeen = nowSec;
            _tracks[idx] = cur;
            return newFwd;
        }

        private void EnsureBuilt()
        {
            if (_built) return;
            _built = true;

            _verts = new Vector3[MaxPrints * 4];
            _uvs = new Vector2[MaxPrints * 4];
            _colors = new Color32[MaxPrints * 4];
            _hidden = new bool[MaxPrints];
            var tris = new ushort[MaxPrints * 6];
            for (int i = 0; i < MaxPrints; i++)
            {
                int v = i * 4;
                int t = i * 6;
                tris[t + 0] = (ushort)(v + 0); tris[t + 1] = (ushort)(v + 3); tris[t + 2] = (ushort)(v + 2);
                tris[t + 3] = (ushort)(v + 0); tris[t + 4] = (ushort)(v + 2); tris[t + 5] = (ushort)(v + 1);
                _hidden[i] = true;
            }

            _mesh = new Mesh { name = "Footprints" };
            _mesh.MarkDynamic();
            _mesh.SetVertexBufferParams(MaxPrints * 4,
                new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3, 0),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2, 1),
                new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4, 2));
            _mesh.SetVertexBufferData(_verts, 0, 0, _verts.Length, 0, NoValidate);
            _mesh.SetVertexBufferData(_uvs, 0, 0, _uvs.Length, 1, NoValidate);
            _mesh.SetVertexBufferData(_colors, 0, 0, _colors.Length, 2, NoValidate);
            _mesh.SetIndexBufferParams(tris.Length, IndexFormat.UInt16);
            _mesh.SetIndexBufferData(tris, 0, 0, tris.Length, NoValidate);
            _mesh.subMeshCount = 1;
            _mesh.SetSubMesh(0, new SubMeshDescriptor(0, tris.Length), NoValidate);
            _mesh.bounds = new Bounds(Vector3.zero, new Vector3(4000f, 400f, 4000f));
            _owned.Add(_mesh);

            Shader shader = ShaderLibrary.ResolveParticlesUnlit();
            _material = new Material(shader) { name = "FootprintsMat" };
            if (_material.HasProperty("_Surface")) _material.SetFloat("_Surface", 1f);
            if (_material.HasProperty("_Blend")) _material.SetFloat("_Blend", 0f);
            if (_material.HasProperty("_SrcBlend")) _material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            if (_material.HasProperty("_DstBlend")) _material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            if (_material.HasProperty("_ZWrite")) _material.SetFloat("_ZWrite", 0f);
            if (_material.HasProperty("_Cull")) _material.SetFloat("_Cull", 0f);
            _material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");

            Texture2D tex = BuildBootSoleTexture();
            _owned.Add(tex);
            if (_material.HasProperty("_BaseMap")) _material.SetTexture("_BaseMap", tex);
            else _material.mainTexture = tex;
            if (_material.HasProperty("_BaseColor")) _material.SetColor("_BaseColor", Color.white);
            _material.renderQueue = (int)RenderQueue.Transparent - 8;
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

        private static Texture2D BuildBootSoleTexture()
        {
            const int n = 64;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false, false)
            {
                name = "BootFootprintTex",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
            var px = new Color32[n * n];
            float inv = 2f / (n - 1);
            for (int y = 0; y < n; y++)
            {
                float v = y * inv - 1f; // -1 gót, +1 mũi
                for (int x = 0; x < n; x++)
                {
                    float u = x * inv - 1f;
                    // Hơi cong lòng bàn chân (arch) tạo dáng giày trái rõ rệt (chân phải lật UV U).
                    float archBias = v > -0.35f && v < 0.25f ? Mathf.Clamp01(1f - Mathf.Abs(v + 0.05f) / 0.30f) : 0f;
                    float width = v > 0.05f ? 0.56f : (v < -0.35f ? 0.44f : 0.38f);
                    float cx = archBias * 0.08f;
                    float dx = (u - cx) / width;
                    float dy = v / 0.88f;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float outline = 1f - Mathf.SmoothStep(0.76f, 0.98f, d);
                    // Rãnh đế giày: phần gót tách nhẹ khỏi phần mũi, có gân ngang mờ.
                    float heelGap = Mathf.Clamp01(Mathf.Abs(v + 0.22f) / 0.14f);
                    float lug = 0.72f + 0.28f * Mathf.Cos(v * 22f);
                    float alpha = outline * Mathf.Lerp(0.28f, 1f, heelGap) * lug;
                    byte ab = (byte)Mathf.Clamp(Mathf.RoundToInt(alpha * 255f), 0, 255);
                    px[y * n + x] = new Color32(255, 255, 255, ab);
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return tex;
        }

        private void OnDestroy()
        {
            for (int i = 0; i < _owned.Count; i++)
            {
                UnityEngine.Object obj = _owned[i];
                if (obj == null) continue;
                if (Application.isPlaying) Destroy(obj);
                else DestroyImmediate(obj);
            }
            _owned.Clear();
        }
    }
}
