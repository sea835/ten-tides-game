using TenTides.Settings;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace TenTides.Weapons
{
    /// <summary>Vị trí đầu nòng và cửa thoát vỏ (toạ độ thế giới) do WeaponViewModel đặt mỗi khung.</summary>
    public readonly struct MuzzleInfo
    {
        public readonly bool MuzzleValid;
        public readonly Vector3 Muzzle;
        public readonly bool EjectValid;
        public readonly Vector3 Eject;
        public readonly Vector3 EjectRight;

        public MuzzleInfo(bool muzzleValid, Vector3 muzzle, bool ejectValid, Vector3 eject, Vector3 ejectRight)
        {
            MuzzleValid = muzzleValid;
            Muzzle = muzzle;
            EjectValid = ejectValid;
            Eject = eject;
            EjectRight = ejectRight;
        }

        public static MuzzleInfo From(WeaponViewModel vm)
        {
            return vm == null
                ? default
                : new MuzzleInfo(vm.HasValidMuzzle, vm.WorldMuzzlePos, vm.HasValidEject, vm.WorldEjectPos, vm.WorldEjectRight);
        }
    }

    /// <summary>
    /// Vẽ nòng nóng của súng trước mặt (B-GUN-4): tấm khí nóng làm méo hình bốc lên từ đầu nòng (sau hơn 10 viên), quầng nòng đỏ
    /// nhẹ sau băng dài và các làn khói mỏng từ đầu nòng/cửa thoát vỏ. Mô phỏng nằm ở <see cref="BarrelHeatSim"/>; ở đây chỉ dựng
    /// mesh và đặt tham số shader TenTides/Weapons/BarrelHeat. Mọi thứ nằm ở lớp súng (cùng lớp WeaponViewModel) nên chỉ
    /// Overlay Camera của súng vẽ. Tắt công tắc hoặc cường độ 0 thì không có Renderer nào bật (không tốn GPU).
    /// Các đối tượng vẽ nằm ở gốc cảnh (không con của người chơi) vì toạ độ mesh là toạ độ thế giới.
    /// </summary>
    // TS: apps/client/src/game/battle/BarrelFx.tsx dòng 158–335
    public sealed class BarrelHeatFx : MonoBehaviour
    {
        public const string ShaderResource = "TenTidesBarrelHeat";

        private const float ShimmerWidth = 0.10f;
        private const float ShimmerHeight = 0.26f;
        private const float GlowWidth = 0.15f;
        private const float GlowHeight = 0.075f;

        private static readonly int ModeId = Shader.PropertyToID("_Mode");
        private static readonly int LevelId = Shader.PropertyToID("_Level");
        private static readonly int PxId = Shader.PropertyToID("_Px");
        private static readonly int RefractId = Shader.PropertyToID("_Refract");
        private static readonly int TintId = Shader.PropertyToID("_Tint");

        private readonly BarrelHeatSim _sim = new BarrelHeatSim();

        private Material _shimmerMat;
        private Material _smokeMat;
        private Material _glowMat;
        private GameObject _shimmerGo;
        private GameObject _glowGo;
        private GameObject _smokeGo;
        private MeshRenderer _shimmerRenderer;
        private MeshRenderer _glowRenderer;
        private MeshRenderer _smokeRenderer;
        private Mesh _shimmerMesh;
        private Mesh _glowMesh;
        private Mesh _smokeMesh;
        private Vector3[] _smokeVerts;
        private Vector2[] _smokeUv;
        private Color[] _smokeCols;
        private bool _built;
        private bool _failed;
        private bool _hadPos;
        private Vector3 _lastCamPos;

        public BarrelHeatSim Sim => _sim;

        /// <summary>Có đối tượng vẽ nào đang bật (test: tắt hiệu ứng thì phải false).</summary>
        public bool AnyRendererEnabled =>
            (_shimmerRenderer != null && _shimmerRenderer.enabled)
            || (_glowRenderer != null && _glowRenderer.enabled)
            || (_smokeRenderer != null && _smokeRenderer.enabled);

        public bool ShimmerVisible => _shimmerRenderer != null && _shimmerRenderer.enabled;
        public bool GlowVisible => _glowRenderer != null && _glowRenderer.enabled;
        public bool SmokeVisible => _smokeRenderer != null && _smokeRenderer.enabled;
        public Material ShimmerMaterial => _shimmerMat;
        public GameObject ShimmerObject => _shimmerGo;
        public GameObject SmokeObject => _smokeGo;

        /// <summary>Ghi nhận <paramref name="n"/> phát bắn (súng phát to: sniper/shotgun/DMR).</summary>
        public void Shot(double nowSec, int n, bool heavy)
        {
            _sim.Shot(nowSec, n, heavy);
        }

        /// <summary>
        /// Cập nhật mô phỏng và hình vẽ. Gọi mỗi khung sau khi WeaponViewModel đã đặt đầu nòng/cửa thoát vỏ.
        /// <paramref name="visible"/>: súng trước mặt đang hiện; <paramref name="adsT"/>: mức ngắm 0–1 (ngắm thì giảm khí nóng
        /// để không che thước ngắm).
        /// </summary>
        public void Tick(float dt, double nowSec, Camera viewCam, in MuzzleInfo m, bool visible, in GameSettingsData s, float adsT)
        {
            float amount = FeelMath.Amount(in s, FeelEffect.BarrelHeat);
            if (amount <= 0f || viewCam == null)
            {
                Hide();
                _sim.Clear();
                _hadPos = false;
                return;
            }

            if (!_built) Build();
            if (_failed)
            {
                return;
            }

            // Vận tốc người chơi (để khói mang theo quán tính); dịch chuyển tức thời thì bỏ qua.
            Vector3 camPos = viewCam.transform.position;
            Vector3 vel = Vector3.zero;
            if (_hadPos && dt > 1e-4f)
            {
                vel = (camPos - _lastCamPos) / dt;
                if (vel.sqrMagnitude > 400f) vel = Vector3.zero;
            }

            _lastCamPos = camPos;
            _hadPos = true;

            GraphicsQuality q = s.quality;
            bool shimmerOn = q != GraphicsQuality.Low;
            float ads = 1f - 0.6f * Mathf.Clamp01(adsT);
            bool muzzleValid = m.MuzzleValid;
            Vector3 muzzle = m.Muzzle;

            _sim.Step(
                dt,
                nowSec,
                visible,
                muzzleValid,
                muzzle,
                m.EjectValid,
                m.Eject,
                m.EjectRight,
                vel,
                BarrelHeatSim.SmokeCap(q),
                amount * BarrelHeatSim.SmokeRateScale(q),
                shimmerOn,
                Mathf.Min(1f, amount) * ads);

            int layer = LayerFromMask(viewCam.cullingMask);
            Transform ct = viewCam.transform;

            // ---------------------------------------------------------------- khí nóng
            bool showShimmer = _sim.ShimmerLevel > 0.01f && muzzleValid;
            _shimmerRenderer.enabled = showShimmer;
            if (showShimmer)
            {
                _shimmerGo.layer = layer;
                // Đứng thẳng theo phương thẳng đứng của thế giới, mặt quay về camera.
                Vector3 p = muzzle + new Vector3(0f, 0.012f, 0f);
                Vector3 toCam = camPos - p;
                toCam.y = 0f;
                if (toCam.sqrMagnitude < 1e-6f) toCam = -ct.forward;
                _shimmerGo.transform.SetPositionAndRotation(p, Quaternion.LookRotation(toCam.normalized, Vector3.up));
                _shimmerMat.SetFloat(LevelId, _sim.ShimmerLevel);
                _shimmerMat.SetFloat(RefractId, CanRefract(viewCam) ? 1f : 0f);
                // Độ xô lệch theo điểm ảnh: màn hình to thì lệch nhiều hơn cho cùng một cảm giác.
                _shimmerMat.SetFloat(PxId, 11f * (Screen.height > 0 ? Screen.height / 900f : 1f));
            }

            // ---------------------------------------------------------------- nòng đỏ
            bool showGlow = _sim.GlowLevel > 0.01f && muzzleValid;
            _glowRenderer.enabled = showGlow;
            if (showGlow)
            {
                _glowGo.layer = layer;
                _glowGo.transform.SetPositionAndRotation(muzzle, ct.rotation);
                _glowMat.SetFloat(LevelId, _sim.GlowLevel);
            }

            // ---------------------------------------------------------------- khói
            bool showSmoke = _sim.LiveCount > 0;
            _smokeRenderer.enabled = showSmoke;
            if (showSmoke)
            {
                _smokeGo.layer = layer;
                BuildSmokeMesh(ct.right, ct.up);
            }
        }

        /// <summary>Ẩn mọi đối tượng vẽ (đổi súng, chết, tắt hiệu ứng).</summary>
        public void Hide()
        {
            if (_shimmerRenderer != null) _shimmerRenderer.enabled = false;
            if (_glowRenderer != null) _glowRenderer.enabled = false;
            if (_smokeRenderer != null) _smokeRenderer.enabled = false;
        }

        /// <summary>
        /// Khúc xạ bằng _CameraOpaqueTexture. TẮT: ảnh kiểm FeelShots cho thấy camera súng (Overlay trong chồng camera) không có
        /// Opaque Texture dùng được (đọc ra màu đen, kể cả khi bật requiresColorOption), nên tấm khí nóng thành vệt đen.
        /// Dùng làn hơi mờ gợn sóng (đường lùi của bản web). Đặt true khi nào có cách lấy ảnh cảnh cho lớp súng.
        /// </summary>
        public static bool UseRefraction = false;

        private static bool CanRefract(Camera viewCam)
        {
            if (!UseRefraction) return false;
            UniversalRenderPipelineAsset asset = UniversalRenderPipeline.asset;
            return asset != null && asset.supportsCameraOpaqueTexture;
        }

        private static int LayerFromMask(int mask)
        {
            for (int i = 0; i < 32; i++)
            {
                if ((mask & (1 << i)) != 0)
                {
                    return i;
                }
            }

            return WeaponViewModel.DefaultViewLayer;
        }

        private void Build()
        {
            _built = true;
            Shader shader = Resources.Load<Shader>(ShaderResource);
            if (shader == null || !shader.isSupported)
            {
                _failed = true;
                Debug.LogWarning("[BarrelHeat] không nạp được shader TenTides/Weapons/BarrelHeat; tắt nòng nóng.");
                return;
            }

            _shimmerMat = MakeMaterial(shader, "BarrelHeat_Shimmer", 0f, Color.white);
            _smokeMat = MakeMaterial(shader, "BarrelHeat_Smoke", 1f, new Color(0.6f, 0.61f, 0.63f, 1f));
            _glowMat = MakeMaterial(shader, "BarrelHeat_Glow", 2f, new Color(1f, 0.32f, 0.08f, 1f));

            _shimmerMesh = MakeQuad("BarrelHeat_ShimmerMesh", ShimmerWidth, ShimmerHeight, 0f);
            _glowMesh = MakeQuad("BarrelHeat_GlowMesh", GlowWidth, GlowHeight, GlowHeight * 0.5f);

            int n = BarrelHeatSim.MaxWisps;
            _smokeVerts = new Vector3[n * 4];
            _smokeUv = new Vector2[n * 4];
            _smokeCols = new Color[n * 4];
            var tris = new int[n * 6];
            for (int i = 0; i < n; i++)
            {
                int v = i * 4;
                _smokeUv[v] = new Vector2(0f, 0f);
                _smokeUv[v + 1] = new Vector2(1f, 0f);
                _smokeUv[v + 2] = new Vector2(0f, 1f);
                _smokeUv[v + 3] = new Vector2(1f, 1f);
                int t = i * 6;
                tris[t] = v;
                tris[t + 1] = v + 2;
                tris[t + 2] = v + 1;
                tris[t + 3] = v + 1;
                tris[t + 4] = v + 2;
                tris[t + 5] = v + 3;
            }

            _smokeMesh = new Mesh { name = "BarrelHeat_SmokeMesh", hideFlags = HideFlags.HideAndDontSave };
            _smokeMesh.MarkDynamic();
            _smokeMesh.vertices = _smokeVerts;
            _smokeMesh.uv = _smokeUv;
            _smokeMesh.colors = _smokeCols;
            _smokeMesh.triangles = tris;
            _smokeMesh.bounds = new Bounds(Vector3.zero, Vector3.one * 100000f);

            _shimmerGo = MakeObject("BarrelHeat_Shimmer", _shimmerMesh, _shimmerMat, out _shimmerRenderer);
            _glowGo = MakeObject("BarrelHeat_Glow", _glowMesh, _glowMat, out _glowRenderer);
            _smokeGo = MakeObject("BarrelHeat_Smoke", _smokeMesh, _smokeMat, out _smokeRenderer);
        }

        private static Material MakeMaterial(Shader shader, string name, float mode, Color tint)
        {
            var m = new Material(shader) { name = name, hideFlags = HideFlags.HideAndDontSave };
            m.SetFloat(ModeId, mode);
            m.SetFloat(LevelId, 0f);
            m.SetColor(TintId, tint);
            return m;
        }

        private static Mesh MakeQuad(string name, float width, float height, float yOffset)
        {
            float hw = width * 0.5f;
            var m = new Mesh { name = name, hideFlags = HideFlags.HideAndDontSave };
            m.vertices = new[]
            {
                new Vector3(-hw, -yOffset, 0f), new Vector3(hw, -yOffset, 0f),
                new Vector3(-hw, height - yOffset, 0f), new Vector3(hw, height - yOffset, 0f),
            };
            m.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f) };
            m.colors = new[] { Color.white, Color.white, Color.white, Color.white };
            m.triangles = new[] { 0, 2, 1, 1, 2, 3 };
            m.bounds = new Bounds(new Vector3(0f, height * 0.5f, 0f), new Vector3(width, height, 0.1f));
            return m;
        }

        private GameObject MakeObject(string name, Mesh mesh, Material mat, out MeshRenderer renderer)
        {
            var go = new GameObject(name) { hideFlags = HideFlags.HideAndDontSave };
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = mat;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            renderer.enabled = false;
            return go;
        }

        private void BuildSmokeMesh(Vector3 camRight, Vector3 camUp)
        {
            BarrelHeatSim.Wisp[] ws = _sim.Wisps;
            int live = 0;
            for (int k = 0; k < ws.Length; k++)
            {
                BarrelHeatSim.Wisp w = ws[k];
                if (!w.Alive) continue;
                float sz = w.CurrentSize;
                Vector3 r = camRight * (sz * 0.5f);
                Vector3 u = camUp * (sz * 0.75f);
                int v = live * 4;
                _smokeVerts[v] = w.Pos - r - u;
                _smokeVerts[v + 1] = w.Pos + r - u;
                _smokeVerts[v + 2] = w.Pos - r + u;
                _smokeVerts[v + 3] = w.Pos + r + u;
                var c = new Color(w.Density, w.Seed, 0f, 1f);
                _smokeCols[v] = c;
                _smokeCols[v + 1] = c;
                _smokeCols[v + 2] = c;
                _smokeCols[v + 3] = c;
                live++;
            }

            // Phần còn lại co về một điểm (tam giác suy biến, GPU bỏ qua).
            for (int v = live * 4; v < _smokeVerts.Length; v++)
            {
                _smokeVerts[v] = _smokeVerts[0];
                _smokeCols[v] = default;
            }

            _smokeMesh.vertices = _smokeVerts;
            _smokeMesh.colors = _smokeCols;
        }

        private void OnDestroy()
        {
            Kill(_shimmerGo);
            Kill(_glowGo);
            Kill(_smokeGo);
            Kill(_shimmerMat);
            Kill(_smokeMat);
            Kill(_glowMat);
            Kill(_shimmerMesh);
            Kill(_glowMesh);
            Kill(_smokeMesh);
        }

        /// <summary>Giải phóng tay (EditMode test không chạy OnDestroy).</summary>
        public void ReleaseResources() => OnDestroy();

        private static void Kill(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Destroy(o);
            else DestroyImmediate(o);
        }
    }
}
