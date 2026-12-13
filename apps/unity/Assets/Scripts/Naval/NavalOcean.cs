using System;
using System.Collections.Generic;
using TenTides.Map;
using TenTides.Net;
using TenTides.Settings;
using UnityEngine;
using UnityEngine.Rendering;

namespace TenTides.NavalView
{
    /// <summary>
    /// Mặt biển lớn quanh bản đồ hải chiến (3600m x 3600m, một mesh lưới dồn đỉnh ở giữa + shader sóng URP "war-drab").
    /// Tự động ẩn mặt nước phẳng mặc định của MapLoader khi ở bản đồ naval để tránh z-fighting.
    /// </summary>
    public sealed class NavalOcean : MonoBehaviour
    {
        public const string ShaderName = "TenTides/Naval/OceanWater";
        public const float DefaultSizeMeters = 3600f;
        public const int DefaultSegments = 128;
        public const float DefaultGridPower = 1.9f;

        [Header("References")]
        [SerializeField] private NetClient netClient;
        [SerializeField] private RoomMapLoader roomMapLoader;
        [SerializeField] private Material waterMaterialOverride;

        [Header("Ocean Mesh")]
        [SerializeField] private float oceanSize = DefaultSizeMeters;
        [SerializeField] private int gridSegments = DefaultSegments;
        [SerializeField] private float gridPower = DefaultGridPower;
        [SerializeField] private float waveScale = 1.0f;
        [SerializeField] private float seaLevel = 0f;
        [SerializeField] private bool followCameraXZ = true;

        private readonly List<UnityEngine.Object> _ownedAssets = new List<UnityEngine.Object>();
        private Mesh _mesh;
        private Material _material;
        private MeshFilter _meshFilter;
        private MeshRenderer _meshRenderer;
        private GameObject _suppressedFlatWater;
        private bool _built;

        private static readonly int PropWaveScale = Shader.PropertyToID("_WaveScale");
        private static readonly int PropSeaLevel = Shader.PropertyToID("_SeaLevel");
        private static readonly int PropWaveTime = Shader.PropertyToID("_WaveTime");

        public Mesh OceanMesh => _mesh;
        public Material OceanMaterial => _material;
        public bool IsBuilt => _built;
        public int TriangleCount => _mesh != null ? _mesh.triangles.Length / 3 : 0;

        private void Awake()
        {
            if (netClient == null) netClient = FindFirstObjectByType<NetClient>();
            if (roomMapLoader == null) roomMapLoader = FindFirstObjectByType<RoomMapLoader>();
        }

        private void OnEnable()
        {
            EnsureBuilt();
            UpdateMapVisibility();
        }

        private void OnDestroy()
        {
            RestoreFlatWater();
            for (int i = _ownedAssets.Count - 1; i >= 0; i--)
            {
                UnityEngine.Object obj = _ownedAssets[i];
                if (obj != null)
                {
                    if (Application.isPlaying) Destroy(obj);
                    else DestroyImmediate(obj);
                }
            }
            _ownedAssets.Clear();
            _mesh = null;
            _material = null;
            _built = false;
        }

        private void LateUpdate()
        {
            UpdateMapVisibility();
            if (!_built || _meshRenderer == null || !_meshRenderer.enabled) return;

            if (followCameraXZ && Camera.main != null)
            {
                Vector3 camPos = Camera.main.transform.position;
                float snapX = Mathf.Round(camPos.x * 0.25f) * 4f;
                float snapZ = Mathf.Round(camPos.z * 0.25f) * 4f;
                transform.position = new Vector3(snapX, 0f, snapZ);
            }
        }

        public void SetReferences(NetClient net, RoomMapLoader mapLoader, Material matOverride = null)
        {
            netClient = net;
            roomMapLoader = mapLoader;
            if (matOverride != null) waterMaterialOverride = matOverride;
        }

        public void EnsureBuilt()
        {
            if (_built) return;
            _built = true;

            _meshFilter = GetComponent<MeshFilter>();
            if (_meshFilter == null) _meshFilter = gameObject.AddComponent<MeshFilter>();
            _meshRenderer = GetComponent<MeshRenderer>();
            if (_meshRenderer == null) _meshRenderer = gameObject.AddComponent<MeshRenderer>();

            _mesh = BuildRadialGridMesh(oceanSize, Mathf.Clamp(gridSegments, 16, 200), Mathf.Max(1f, gridPower));
            _ownedAssets.Add(_mesh);
            _meshFilter.sharedMesh = _mesh;

            _material = ResolveMaterial();
            _meshRenderer.sharedMaterial = _material;
            _meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
            _meshRenderer.receiveShadows = false;
        }

        public void SetWaveScale(float scale)
        {
            waveScale = Mathf.Max(0f, scale);
            if (_material != null && _material.HasProperty(PropWaveScale))
            {
                _material.SetFloat(PropWaveScale, waveScale);
            }
        }

        public void SetTimeOverride(float timeSec)
        {
            if (_material != null && _material.HasProperty(PropWaveTime))
            {
                _material.SetFloat(PropWaveTime, timeSec);
            }
        }

        /// <summary>
        /// Hàm sóng khớp chính xác 4 tầng Gerstner trong TenTidesNavalWater.shader (hệ toạ độ Unity X, Z).
        /// </summary>
        public static float SampleWaveHeightUnity(float ux, float uz, float timeSec, float scale = 1.0f)
        {
            if (scale <= 0f) return 0f;
            float y = 0f;
            y += EvalGerstnerY(ux, uz, timeSec, new Vector2(-1.0f, 0.30f), 0.036f, 52.0f, scale);
            y += EvalGerstnerY(ux, uz, timeSec, new Vector2(0.65f, 1.00f), 0.030f, 31.0f, scale);
            y += EvalGerstnerY(ux, uz, timeSec, new Vector2(-0.85f, -0.70f), 0.025f, 19.0f, scale);
            y += EvalGerstnerY(ux, uz, timeSec, new Vector2(0.20f, -1.00f), 0.020f, 11.5f, scale);
            return y;
        }

        private static float EvalGerstnerY(float x, float z, float t, Vector2 dir, float steep, float wavelength, float scale)
        {
            Vector2 d = dir.normalized;
            float k = 6.2831853f / wavelength;
            float c = Mathf.Sqrt(9.81f / k);
            float phase = (x * d.x + z * d.y) * k - t * k * c;
            float a = (steep * scale) / k;
            return a * Mathf.Sin(phase);
        }

        private void UpdateMapVisibility()
        {
            LoadedMap map = roomMapLoader != null ? roomMapLoader.CurrentMap : null;
            bool isNaval = map == null || string.Equals(map.MapId, "naval", StringComparison.OrdinalIgnoreCase);

            if (_meshRenderer != null)
            {
                _meshRenderer.enabled = isNaval;
            }

            if (isNaval && map?.WaterObject != null)
            {
                if (map.WaterObject.activeSelf)
                {
                    map.WaterObject.SetActive(false);
                    _suppressedFlatWater = map.WaterObject;
                }
            }
            else if (!isNaval)
            {
                RestoreFlatWater();
            }
        }

        private void RestoreFlatWater()
        {
            if (_suppressedFlatWater != null)
            {
                _suppressedFlatWater.SetActive(true);
                _suppressedFlatWater = null;
            }
        }

        private Material ResolveMaterial()
        {
            if (waterMaterialOverride != null) return waterMaterialOverride;

            Shader shader = ShaderLibrary.ResolveOceanWater();
            if (shader == null)
            {
                shader = ShaderLibrary.ResolveLit();
                var fallback = new Material(shader) { name = "NavalOceanFallbackMat" };
                fallback.SetColor("_BaseColor", new Color(0.035f, 0.062f, 0.074f, 0.94f));
                _ownedAssets.Add(fallback);
                return fallback;
            }

            var mat = new Material(shader) { name = "NavalOceanMat" };
            mat.SetFloat(PropWaveScale, waveScale);
            mat.SetFloat(PropSeaLevel, seaLevel);
            mat.SetFloat(PropWaveTime, -1f);
            _ownedAssets.Add(mat);
            return mat;
        }

        public static Mesh BuildRadialGridMesh(float size, int segments, float power)
        {
            float half = size * 0.5f;
            int vertsPerSide = segments + 1;
            int vertCount = vertsPerSide * vertsPerSide;
            var vertices = new Vector3[vertCount];
            var normals = new Vector3[vertCount];
            var uvs = new Vector2[vertCount];

            for (int j = 0; j < vertsPerSide; j++)
            {
                float tz = ((float)j / segments) * 2f - 1f;
                float z = Mathf.Sign(tz) * Mathf.Pow(Mathf.Abs(tz), power) * half;
                float v = (float)j / segments;

                for (int i = 0; i < vertsPerSide; i++)
                {
                    float tx = ((float)i / segments) * 2f - 1f;
                    float x = Mathf.Sign(tx) * Mathf.Pow(Mathf.Abs(tx), power) * half;
                    int idx = j * vertsPerSide + i;
                    vertices[idx] = new Vector3(x, 0f, z);
                    normals[idx] = Vector3.up;
                    uvs[idx] = new Vector2((float)i / segments, v);
                }
            }

            int[] triangles = new int[segments * segments * 6];
            int t = 0;
            for (int j = 0; j < segments; j++)
            {
                for (int i = 0; i < segments; i++)
                {
                    int a = j * vertsPerSide + i;
                    int b = a + 1;
                    int c = a + vertsPerSide;
                    int d = c + 1;

                    // Clockwise winding viewed from +Y in Unity LH.
                    triangles[t++] = a;
                    triangles[t++] = c;
                    triangles[t++] = b;
                    triangles[t++] = b;
                    triangles[t++] = c;
                    triangles[t++] = d;
                }
            }

            var mesh = new Mesh { name = "NavalOceanGridMesh" };
            if (vertCount > 65535)
            {
                mesh.indexFormat = IndexFormat.UInt32;
            }
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.uv = uvs;
            mesh.triangles = triangles;
            mesh.bounds = new Bounds(Vector3.zero, new Vector3(size, 20f, size));
            return mesh;
        }
    }

    /// <summary>
    /// Bản C# của phần số trong Shaders/Water/TenTidesWaterCommon.hlsl và hai shader nước (sông, biển), wave L
    /// vis-water-grass: hấp thụ theo quãng đường, Fresnel Schlick, bọt bờ theo độ sâu, specular GGX có trần. Test EditMode
    /// đo trên bản này; hằng số khớp #define trong HLSL.
    /// </summary>
    public static class WaterLook
    {
        /// <summary>Trần specular mặt trời/trăng (lần màu đèn): TT_WATER_SPEC_CAP.</summary>
        public const float SpecCap = 2.5f;
        /// <summary>Độ nhám GGX tối thiểu của mặt nước: TT_WATER_ROUGH_MIN.</summary>
        public const float RoughMin = 0.06f;

        /// <summary>Phần ánh sáng đáy còn lại sau quãng `path` m trong nước (từng kênh): exp(−a·path/clarity).</summary>
        public static Vector3 Transmittance(Vector3 absorption, float path, float clarity = 1f)
        {
            float k = Mathf.Max(0f, path) / Mathf.Max(clarity, 0.05f);
            return new Vector3(Mathf.Exp(-absorption.x * k), Mathf.Exp(-absorption.y * k), Mathf.Exp(-absorption.z * k));
        }

        /// <summary>Fresnel Schlick F0 = 0,02 theo cos góc nhìn với pháp tuyến.</summary>
        public static float Fresnel(float cosTheta)
        {
            float c = 1f - Mathf.Clamp01(cosTheta);
            return 0.02f + 0.98f * c * c * c * c * c;
        }

        /// <summary>Bọt bờ 0–1 theo độ sâu (m), bề rộng bọt (m) và nhiễu 0–1 (khớp công thức bọt trong shader sông).</summary>
        public static float ShoreFoam(float depth, float width, float noise)
        {
            float shore = 1f - Mathf.Clamp01(depth / Mathf.Max(width, 0.05f));
            return Mathf.Clamp01((shore * shore * shore * 1.2f - (1f - Mathf.Clamp01(noise)) * 1.25f) * 3f);
        }

        /// <summary>Specular GGX (TT_WaterSpecular) theo pháp tuyến n, hướng nhìn v, hướng tới đèn l (đã chuẩn hoá).</summary>
        public static float Specular(Vector3 n, Vector3 v, Vector3 l, float roughness)
        {
            float r = Mathf.Max(roughness, RoughMin);
            float a2 = r * r * r * r;
            Vector3 h = (l + v).normalized;
            float nh = Mathf.Clamp01(Vector3.Dot(n, h));
            float nl = Mathf.Clamp01(Vector3.Dot(n, l));
            float d = nh * nh * (a2 - 1f) + 1f;
            float D = a2 / (Mathf.PI * d * d + 1e-5f);
            float vh = Mathf.Clamp01(Vector3.Dot(v, h));
            float c = 1f - vh;
            float F = 0.02f + 0.98f * c * c * c * c * c;
            return Mathf.Min(D * F * nl / (4f * vh * vh + 1e-4f), SpecCap);
        }
    }
}
