using TenTides.Settings;
using UnityEngine;

namespace TenTides.Weapons
{
    /// <summary>
    /// Hiệu ứng hạt riêng cho cát (tia cát sáng + bụi mịn bay theo gió + hạt rơi) và bùn (cục bùn sẫm văng thấp nặng,
    /// hoàn toàn không bụi), kèm pool vết đạn bùn độc lập (vì Settings/DecalPool nằm ngoài vùng sửa của task).
    /// </summary>
    public sealed partial class WeaponFxPool
    {
        public const int MaxMudDecals = 32;
        private static readonly Vector3 SandWindDrift = new Vector3(0.65f, 0.06f, 0.35f);

        private Transform _mudDecalsRoot;
        private MeshRenderer[] _mudDecals;
        private Texture2D _mudDecalTex;
        private Material _mudDecalMat;
        private int _nextMudDecal;

        /// <summary>Số vết đạn bùn đang bật trong pool dự phòng (cho test).</summary>
        public int ActiveMudDecalCount
        {
            get
            {
                if (_mudDecals == null) return 0;
                int n = 0;
                for (int i = 0; i < _mudDecals.Length; i++)
                {
                    if (_mudDecals[i] != null && _mudDecals[i].gameObject.activeSelf) n++;
                }
                return n;
            }
        }

        /// <summary>
        /// Đặt vết đạn; ưu tiên DecalPool chính, riêng BulletMud dùng pool vũng bùn dự phòng nếu DecalPool chưa mở rộng KindCount.
        /// </summary>
        public void SpawnBulletDecal(Vector3 point, Vector3 normal, float size = 0.14f, DecalKind kind = DecalKind.BulletConcrete)
        {
            if (!_prewarmed) Prewarm();
            if (kind == DecalKind.BulletMud)
            {
                if (!_decalPool.Spawn(kind, point, normal, size)) SpawnMudDecalFallback(point, normal, size);
                return;
            }
            _decalPool.Spawn(kind, point, normal, size);
        }

        /// <summary>Hiệu ứng nổ / văng mảnh trên bề mặt (cùng quy tắc cát/bùn với đạn, tăng lượng hạt).</summary>
        public void SpawnSurfaceExplosion(Vector3 point, Vector3 normal, WeaponImpactSurface surface)
        {
            SpawnSurfaceImpact(point, normal, surface, countScale: 3);
        }

        private void EmitSandImpact(Vector3 point, Vector3 normal, int scale)
        {
            // Bụi cát mịn sáng màu bay lơ lửng và trôi theo chiều gió.
            if (_dustPs != null)
            {
                if (!_dustPs.isPlaying) _dustPs.Play(false);
                int dustCount = 6 * scale;
                for (int i = 0; i < dustCount; i++)
                {
                    Vector3 v = (normal * 0.85f + UnityEngine.Random.insideUnitSphere * 0.65f).normalized * UnityEngine.Random.Range(0.9f, 2.2f)
                        + SandWindDrift * UnityEngine.Random.Range(0.75f, 1.35f);
                    _emitParams.position = point + normal * 0.05f;
                    _emitParams.velocity = v;
                    _emitParams.startSize = UnityEngine.Random.Range(0.30f, 0.66f);
                    _emitParams.startLifetime = UnityEngine.Random.Range(0.85f, 1.45f);
                    _emitParams.rotation = UnityEngine.Random.Range(0f, 360f);
                    _emitParams.startColor = new Color(0.84f, 0.75f, 0.58f, 0.42f);
                    _dustPs.Emit(_emitParams, 1);
                }
            }

            // Tia cát mịn sáng bắn vọt lên theo nón hẹp rồi rơi xuống.
            if (_debrisPs != null)
            {
                if (!_debrisPs.isPlaying) _debrisPs.Play(false);
                int grainCount = 12 * scale;
                for (int i = 0; i < grainCount; i++)
                {
                    Vector3 cone = (normal * 1.35f + Vector3.up * 0.45f + UnityEngine.Random.insideUnitSphere * 0.48f).normalized;
                    float shade = UnityEngine.Random.Range(0.88f, 1.08f);
                    _emitParams.position = point + normal * 0.03f;
                    _emitParams.velocity = cone * UnityEngine.Random.Range(2.6f, 6.2f) + SandWindDrift * 0.35f;
                    _emitParams.startSize = UnityEngine.Random.Range(0.015f, 0.038f);
                    _emitParams.startLifetime = UnityEngine.Random.Range(0.45f, 0.90f);
                    _emitParams.rotation3D = new Vector3(UnityEngine.Random.Range(0f, 360f), UnityEngine.Random.Range(0f, 360f), UnityEngine.Random.Range(0f, 360f));
                    _emitParams.startColor = new Color(0.86f * shade, 0.76f * shade, 0.56f * shade, 1f);
                    _debrisPs.Emit(_emitParams, 1);
                }
            }
        }

        private void EmitMudImpact(Vector3 point, Vector3 normal, int scale)
        {
            // Bùn nặng và ướt: tuyệt đối không phát bụi mịn, chỉ cục bùn sẫm văng thấp và rơi nhanh.
            if (_debrisPs == null) return;
            if (!_debrisPs.isPlaying) _debrisPs.Play(false);
            int clodCount = 10 * scale;
            Vector3 lowAxis = (normal * 0.45f + Vector3.up * 0.25f).normalized;
            for (int i = 0; i < clodCount; i++)
            {
                Vector3 ring = UnityEngine.Random.insideUnitSphere;
                ring.y *= 0.32f; // nén chiều đứng để cục bùn văng là là mặt đất
                Vector3 dir = (lowAxis + ring * 0.95f).normalized;
                float shade = UnityEngine.Random.Range(0.76f, 1.10f);
                bool bigClod = (i & 1) == 0;
                _emitParams.position = point + normal * 0.03f;
                _emitParams.velocity = dir * UnityEngine.Random.Range(1.1f, 3.0f);
                _emitParams.startSize = bigClod ? UnityEngine.Random.Range(0.055f, 0.115f) : UnityEngine.Random.Range(0.022f, 0.048f);
                _emitParams.startLifetime = UnityEngine.Random.Range(0.28f, 0.58f);
                _emitParams.rotation3D = new Vector3(UnityEngine.Random.Range(0f, 360f), UnityEngine.Random.Range(0f, 360f), UnityEngine.Random.Range(0f, 360f));
                _emitParams.startColor = new Color(0.14f * shade, 0.10f * shade, 0.065f * shade, 1f);
                _debrisPs.Emit(_emitParams, 1);
            }
        }

        private void SpawnMudDecalFallback(Vector3 point, Vector3 normal, float size)
        {
            EnsureMudDecalPool();
            if (_mudDecals == null || _quadMesh == null) return;
            if (normal.sqrMagnitude < 1e-6f) normal = Vector3.up;
            normal.Normalize();

            MeshRenderer mr = _mudDecals[_nextMudDecal];
            _nextMudDecal = (_nextMudDecal + 1) % MaxMudDecals;
            if (mr == null) return;

            float s = Mathf.Max(0.08f, size) * UnityEngine.Random.Range(1.25f, 1.75f);
            float roll = UnityEngine.Random.Range(0f, 360f);
            mr.transform.SetPositionAndRotation(
                point + normal * 0.016f,
                Quaternion.LookRotation(-normal) * Quaternion.Euler(0f, 0f, roll));
            mr.transform.localScale = new Vector3(s, s, 1f);
            mr.gameObject.SetActive(true);
        }

        private void EnsureMudDecalPool()
        {
            if (_mudDecals != null) return;
            _mudDecalsRoot = CreateGroup("Pool_MudDecals");
            _mudDecalTex = BuildMudDecalTexture();
            _ownedFallbacks.Add(_mudDecalTex);
            Shader shader = ShaderLibrary.ResolveParticlesUnlit();
            _mudDecalMat = new Material(shader) { name = "MudBulletDecalMat" };
            if (_mudDecalMat.HasProperty("_Surface")) _mudDecalMat.SetFloat("_Surface", 1f);
            if (_mudDecalMat.HasProperty("_Blend")) _mudDecalMat.SetFloat("_Blend", 0f);
            if (_mudDecalMat.HasProperty("_SrcBlend")) _mudDecalMat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (_mudDecalMat.HasProperty("_DstBlend")) _mudDecalMat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            if (_mudDecalMat.HasProperty("_ZWrite")) _mudDecalMat.SetFloat("_ZWrite", 0f);
            if (_mudDecalMat.HasProperty("_Cull")) _mudDecalMat.SetFloat("_Cull", 0f);
            _mudDecalMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            if (_mudDecalMat.HasProperty("_BaseMap")) _mudDecalMat.SetTexture("_BaseMap", _mudDecalTex);
            else _mudDecalMat.mainTexture = _mudDecalTex;
            if (_mudDecalMat.HasProperty("_BaseColor")) _mudDecalMat.SetColor("_BaseColor", Color.white);
            _mudDecalMat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent - 9;
            _ownedFallbacks.Add(_mudDecalMat);

            _mudDecals = new MeshRenderer[MaxMudDecals];
            for (int i = 0; i < MaxMudDecals; i++)
            {
                var go = new GameObject($"MudDecal_{i}");
                go.transform.SetParent(_mudDecalsRoot, false);
                var mf = go.AddComponent<MeshFilter>();
                mf.sharedMesh = _quadMesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = _mudDecalMat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                go.SetActive(false);
                _mudDecals[i] = mr;
            }
        }

        private static Texture2D BuildMudDecalTexture()
        {
            const int n = 64;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false, false)
            {
                name = "MudImpactFallbackTex",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
            var px = new Color32[n * n];
            float inv = 2f / (n - 1);
            for (int y = 0; y < n; y++)
            {
                float v = y * inv - 1f;
                for (int x = 0; x < n; x++)
                {
                    float u = x * inv - 1f;
                    float r = Mathf.Sqrt(u * u + v * v);
                    float th = Mathf.Atan2(v, u);
                    float lobe = 1f + 0.22f * Mathf.Sin(th * 5f + 0.7f) + 0.14f * Mathf.Cos(th * 3f - 1.1f);
                    float cr = r / lobe;
                    float core = 1f - Mathf.SmoothStep(0.32f, 0.56f, cr);
                    float ring = (1f - Mathf.SmoothStep(0.54f, 0.88f, cr)) * (1f - core * 0.5f);
                    float a = Mathf.Clamp01(core * 0.92f + ring * 0.55f);
                    Color col = Color.Lerp(new Color(0.18f, 0.13f, 0.085f), new Color(0.06f, 0.04f, 0.025f), core);
                    px[y * n + x] = new Color32(
                        (byte)Mathf.RoundToInt(col.r * 255f),
                        (byte)Mathf.RoundToInt(col.g * 255f),
                        (byte)Mathf.RoundToInt(col.b * 255f),
                        (byte)Mathf.RoundToInt(a * 255f));
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return tex;
        }
    }
}
