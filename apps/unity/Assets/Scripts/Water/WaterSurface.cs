using TenTides.Core.Combat;
using TenTides.Core.Water;
using TenTides.RainGlass;
using TenTides.Settings;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace TenTides.WaterView
{
    /// <summary>
    /// Mặt nước của bản đồ đang chơi (gắn vào đối tượng Water lúc nạp): lưới dày theo camera, biến toàn cục của sóng,
    /// gợn tương tác, trạng thái camera trên/cắt/dưới mặt nước và pass trong nước. Bản đồ không có nước thì không gắn.
    /// </summary>
    [ExecuteAlways]
    public sealed class WaterSurface : MonoBehaviour
    {
        public const float GridStep = 0.5f;
        private const float GridInner = 32f;
        private const int DepthRes = 512;

        /// <summary>MapPrewarm bật để camera tạm cũng chạy pass trong nước (tạo PSO khi còn màn tải).</summary>
        public static bool Prewarming;

        private static readonly int WaveId = Shader.PropertyToID("_TT_WaterWave");
        private static readonly int WindId = Shader.PropertyToID("_TT_WaterWind");
        private static readonly int DepthId = Shader.PropertyToID("_TT_WaterDepth");
        private static readonly int DepthRectId = Shader.PropertyToID("_TT_WaterDepthRect");
        private static readonly int AmbientId = Shader.PropertyToID("_TT_WaterAmbient");
        private static readonly int FlatId = Shader.PropertyToID("_TT_UnderFlat");
        private static readonly int UnderOldId = Shader.PropertyToID("_TT_DiveUnderOld");
        private static readonly int GrassWindId = Shader.PropertyToID("_GrassWind");
        private static readonly Vector3[] Up = { Vector3.up };
        private static readonly Color[] Sky = new Color[1];

        private Texture2D _depth;
        private Mesh _mesh;
        private float[] _bed;
        private float[] _open;
        private Vector4 _rect;
        private float _sea;
        private WaterRipples _ripples;
        private WaterUnderwaterPass _pass;
        private bool _hooked;
        private bool _lensUnder;

        /// <summary>Trạng thái camera chính ở khung gần nhất.</summary>
        public CameraWater State { get; private set; }

        /// <returns>False nếu bản đồ không có nước (không gắn gì, giữ tấm phẳng của người gọi).</returns>
        public static bool Attach(GameObject water, Terrain terrain, float seaLevel, float size, out Mesh mesh)
        {
            mesh = null;
            if (water == null || terrain == null || terrain.terrainData == null) return false;
            TerrainData td = terrain.terrainData;
            Vector3 tp = terrain.transform.position;
            var bed = new float[DepthRes * DepthRes];
            for (int z = 0; z < DepthRes; z++)
                for (int x = 0; x < DepthRes; x++)
                    bed[z * DepthRes + x] = seaLevel - tp.y - td.GetInterpolatedHeight((x + 0.5f) / DepthRes, (z + 0.5f) / DepthRes);
            if (!WaterMath.HasWater(bed)) return false;

            var s = water.AddComponent<WaterSurface>();
            s._bed = bed;
            s._sea = seaLevel;
            s._rect = new Vector4(tp.x, tp.z, 1f / td.size.x, 1f / td.size.z);
            s._open = WaterMath.Openness(bed, DepthRes, Mathf.Max(1, Mathf.RoundToInt(40f * DepthRes / td.size.x)));
            var pixels = new Color[bed.Length];
            for (int i = 0; i < bed.Length; i++) pixels[i] = new Color(bed[i], s._open[i], 0f, 0f);
            s._depth = new Texture2D(DepthRes, DepthRes, TextureFormat.RGHalf, false, true) { name = "TT_WaterDepth", wrapMode = TextureWrapMode.Clamp };
            s._depth.SetPixels(pixels);
            s._depth.Apply(false, true);
            s._mesh = mesh = BuildGrid(size);
            WaterEvents.HasWater = true;
            WaterEvents.SurfaceY = seaLevel;
            s.Hook();
            return true;
        }

        private static Mesh BuildGrid(float size)
        {
            float[] axis = WaterMath.GridAxis(GridStep, GridInner, size);
            int n = axis.Length;
            var v = new Vector3[n * n];
            var t = new int[(n - 1) * (n - 1) * 6];
            for (int z = 0; z < n; z++)
                for (int x = 0; x < n; x++) v[z * n + x] = new Vector3(axis[x], 0f, axis[z]);
            int k = 0;
            for (int z = 0; z < n - 1; z++)
            {
                for (int x = 0; x < n - 1; x++)
                {
                    int i = z * n + x;
                    t[k++] = i; t[k++] = i + n; t[k++] = i + n + 1;
                    t[k++] = i; t[k++] = i + n + 1; t[k++] = i + 1;
                }
            }
            var mesh = new Mesh { name = "WaterGridMesh", indexFormat = n * n > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.vertices = v;
            mesh.triangles = t;
            var normals = new Vector3[v.Length];
            for (int i = 0; i < normals.Length; i++) normals[i] = Vector3.up;
            mesh.normals = normals;
            mesh.bounds = new Bounds(Vector3.zero, new Vector3(axis[n - 1] * 2f, 1f, axis[n - 1] * 2f));
            return mesh;
        }

        private void OnEnable() => Hook();

        private void Hook()
        {
            if (_hooked || _depth == null) return;
            _hooked = true;
            Shader.SetGlobalTexture(DepthId, _depth);
            Shader.SetGlobalVector(DepthRectId, _rect);
            _ripples = WaterRipples.Create(_sea);
            _pass = WaterUnderwaterPass.Create();
            WaterEvents.Hit += OnHit;
            RenderPipelineManager.beginCameraRendering += OnBeginCamera;
        }

        private void OnDisable()
        {
            if (!_hooked) return;
            _hooked = false;
            WaterEvents.Hit -= OnHit;
            RenderPipelineManager.beginCameraRendering -= OnBeginCamera;
            _ripples?.Dispose();
            _ripples = null;
            _pass?.Dispose();
            _pass = null;
            WaterMath.CameraSubmerged = false;
            RainGlassInputs.Splash = 0f;
            Shader.SetGlobalVector(WaveId, Vector4.zero);
        }

        private void OnDestroy()
        {
            OnDisable();
            if (_depth == null) return;
            WaterEvents.HasWater = false;
            WaterEvents.SurfaceY = 0f;
            CoreUtils.Destroy(_depth);
            CoreUtils.Destroy(_mesh);
        }

        private void OnHit(WaterHit hit) => _ripples?.Add(in hit);

        private void Update()
        {
            RainGlassInputs.Splash = Mathf.Max(0f, RainGlassInputs.Splash - Time.unscaledDeltaTime);
            Camera cam = Camera.main;
            if (_ripples != null && cam != null)
                _ripples.Tick(Time.deltaTime, cam.transform.position, GameSettings.Current.quality != GraphicsQuality.Low);
        }

        private float Sample(float[] grid, float x, float z)
        {
            int ix = Mathf.Clamp((int)((x - _rect.x) * _rect.z * DepthRes), 0, DepthRes - 1);
            int iz = Mathf.Clamp((int)((z - _rect.y) * _rect.w * DepthRes), 0, DepthRes - 1);
            return grid[iz * DepthRes + ix];
        }

        private void OnBeginCamera(ScriptableRenderContext context, Camera camera)
        {
            if (camera.cameraType != CameraType.Game && camera.cameraType != CameraType.SceneView) return;
            UniversalAdditionalCameraData data = camera.GetUniversalAdditionalCameraData();
            if (data == null || data.scriptableRenderer == null) return;
            if (data.renderType == CameraRenderType.Overlay)
            {
                // Camera tay súng: cùng khung, chỉ tô điểm ảnh của súng.
                if (State != CameraWater.Above && _pass != null) _pass.Enqueue(data.scriptableRenderer, 1);
                return;
            }

            Vector3 p = camera.transform.position;
            Vector3 at = transform.position;
            transform.position = new Vector3(Mathf.Round(p.x / GridStep) * GridStep, at.y, Mathf.Round(p.z / GridStep) * GridStep);

            Vector4 wind = Shader.GetGlobalVector(GrassWindId);
            Vector2 dir = new Vector2(wind.x, wind.y).sqrMagnitude > 1e-4f ? new Vector2(wind.x, wind.y).normalized : Vector2.right;
            float windK = WaterMath.WindFactor(wind.z);
            float t = Time.timeSinceLevelLoad % 3600f;
            Shader.SetGlobalVector(WaveId, new Vector4(windK, t, _sea, 1f));
            Shader.SetGlobalVector(WindId, dir);
            RenderSettings.ambientProbe.Evaluate(Up, Sky);
            Shader.SetGlobalVector(AmbientId, Sky[0]);

            float amp = WaterMath.Amplitude(windK, Sample(_open, p.x, p.z)) * WaterMath.ShoreFade(Sample(_bed, p.x, p.z));
            float surface = _sea + WaterMath.WaveHeight(p.x, p.z, t, amp, dir.x, dir.y);
            float margin = camera.nearClipPlane * Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad) * 1.3f + 0.02f;
            State = WaterMath.Classify(p.y, surface, margin);
            // 0,35 m: gợn tương tác cao tới 0,3 m nên phải chìm hơn thế thì mép nước mới chắc chắn không vào khung.
            bool deep = DiveOpt.FlatSurface && p.y < surface - margin - 0.35f;
            Shader.SetGlobalVector(FlatId, new Vector4(deep ? 1f : 0f, surface, 0f, 0f));
            Shader.SetGlobalFloat(UnderOldId, DiveOpt.UnderSide ? 0f : 1f);

            if (camera == Camera.main)
            {
                WaterMath.CameraSubmerged = State == CameraWater.Under;
                bool under = p.y < surface;
                // Vừa ngoi lên: nước chảy trên ống kính ~1 s.
                if (_lensUnder && !under) RainGlassInputs.Splash = 1f;
                _lensUnder = under;
            }

            if (_pass != null && (State != CameraWater.Above || Prewarming)) _pass.Enqueue(data.scriptableRenderer, 0);
        }
    }
}
