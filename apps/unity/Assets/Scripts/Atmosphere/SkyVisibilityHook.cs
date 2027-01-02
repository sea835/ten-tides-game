using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using TenTides.Core.Lighting;
using TenTides.Map;
using TenTides.Settings;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace TenTides.AtmosphereView
{
    public enum SkyVisMode { Off, On, Debug }

    /// <summary>
    /// Ánh sáng gián tiếp dựng lúc nạp bản đồ (1C.1): tính <see cref="SkyVisibility"/> ở luồng phụ, đưa lên Texture3D và
    /// nhân vào ảnh SSAO của URP. Chất lượng thấp hoặc renderer không có SSAO thì không làm gì.
    /// Công trình vỡ: dò dần BoxCollider.enabled (không cần móc vào DestructionWorld) rồi tính lại vùng quanh đó.
    /// Dòng lệnh: -tt-skyvis off|on|debug.
    /// </summary>
    public sealed class SkyVisibilityHook : IDisposable
    {
        private const int CollidersPerFrame = 512;

        public static SkyVisMode Mode { get; set; } = ParseMode(Environment.GetCommandLineArgs());

        private static readonly int TexId = Shader.PropertyToID("_TT_SkyVisTex");
        private static readonly int BaseId = Shader.PropertyToID("_TT_SkyVisBase");
        private static readonly int RectId = Shader.PropertyToID("_TT_SkyVisRect");
        private static readonly int HeightId = Shader.PropertyToID("_TT_SkyVisHeight");
        private static readonly int SizeId = Shader.PropertyToID("_TT_SkyVisSize");

        private readonly Material _material;
        private readonly SkyPass _multiply;
        private readonly SkyPass _debug;
        private readonly List<int> _changed = new List<int>();

        private LoadedMap _map;
        private SkyVisibility _grid;
        private Task<bool> _task;
        private BoxCollider[] _colliders;
        private bool[] _alive;
        private int _cursor;
        private Texture3D _texture;
        private Texture2D _base;
        private Vector2 _origin;

        /// <returns>Null nếu thiếu material/shader trong Resources.</returns>
        public static SkyVisibilityHook Create()
        {
            var source = Resources.Load<Material>("TenTidesSkyVis");
            if (source == null || source.shader == null || !source.shader.isSupported)
            {
                Debug.LogWarning("[Atmosphere] Thiếu shader Hidden/TenTides/SkyVis: không có ánh sáng gián tiếp theo bản đồ.");
                return null;
            }
            return new SkyVisibilityHook(source.shader);
        }

        private SkyVisibilityHook(Shader shader)
        {
            _material = CoreUtils.CreateEngineMaterial(shader);
            // +2: SSAO ở +1, pass này phải chạy sau nó và trước vật đục.
            _multiply = new SkyPass(_material, 0, RenderPassEvent.AfterRenderingPrePasses + 2);
            _debug = new SkyPass(_material, 1, RenderPassEvent.BeforeRenderingPostProcessing);
            RenderPipelineManager.beginCameraRendering += OnBeginCamera;
        }

        public static SkyVisMode ParseMode(string[] args)
        {
            int i = args == null ? -1 : Array.IndexOf(args, "-tt-skyvis");
            string v = i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
            return v == "off" ? SkyVisMode.Off : v == "debug" ? SkyVisMode.Debug : SkyVisMode.On;
        }

        /// <summary>Gọi mỗi khung với bản đồ đang chơi (null = chưa có).</summary>
        public void Tick(LoadedMap map)
        {
            if (Mode == SkyVisMode.Off || GameSettings.Current.quality == GraphicsQuality.Low) map = null;
            if (map != _map) Begin(map);
            TenTides.Map.Lab.LabStructure.ScreenDark = _texture != null;
            if (_grid == null) return;

            if (_task != null)
            {
                if (!_task.IsCompleted) { Scan(); return; }
                Task<bool> done = _task;
                _task = null;
                if (done.IsFaulted) { Debug.LogException(done.Exception); _grid = null; ReleaseTextures(); return; }
                if (done.Result) Upload();
            }

            Scan();
            if (_changed.Count == 0) return;
            SkyVisibility grid = _grid;
            int[] changed = _changed.ToArray();
            bool[] alive = Array.ConvertAll(changed, i => _alive[i]);
            _changed.Clear();
            _task = Task.Run(() =>
            {
                for (int i = 0; i < changed.Length; i++) grid.SetBox(changed[i], alive[i]);
                return grid.UpdateDirty();
            });
        }

        private void Begin(LoadedMap map)
        {
            _map = map;
            _grid = null;
            _task = null; // việc dở của bản đồ cũ chạy nốt rồi bỏ
            _changed.Clear();
            ReleaseTextures();
            if (map == null || map.Terrain == null || map.Placements?.boxes == null) return;

            TerrainData data = map.Terrain.terrainData;
            Vector3 origin = map.Terrain.transform.position;
            int res = data.heightmapResolution;
            float[,] normalized = data.GetHeights(0, 0, res, res);
            var heights = new float[res * res];
            for (int z = 0; z < res; z++)
                for (int x = 0; x < res; x++) heights[x + res * z] = origin.y + normalized[z, x] * data.size.y;

            int count = map.Placements.boxes.Length;
            _colliders = new BoxCollider[count];
            _alive = new bool[count];
            var boxes = new SkyBox[count];
            for (int i = 0; i < count; i++)
            {
                BoxCollider c = map.GetBoxCollider(i);
                _colliders[i] = c;
                if (c == null) continue;
                _alive[i] = c.enabled; // hộp không đặc chỉ là vạch đường mỏng: không che trời
                Transform t = c.transform;
                Vector3 p = t.position, r = t.right, u = t.up, f = t.forward, h = c.size * 0.5f;
                boxes[i] = new SkyBox
                {
                    Cx = p.x, Cy = p.y, Cz = p.z, Hx = h.x, Hy = h.y, Hz = h.z,
                    Xx = r.x, Xy = r.y, Xz = r.z, Yx = u.x, Yy = u.y, Yz = u.z, Zx = f.x, Zy = f.y, Zz = f.z,
                };
            }

            _cursor = 0;
            _origin = new Vector2(origin.x, origin.z);
            var grid = new SkyVisibility(heights, res, origin.x, origin.z, data.size.x / (res - 1), boxes, _alive);
            _grid = grid;
            _task = Task.Run(() =>
            {
                var watch = System.Diagnostics.Stopwatch.StartNew();
                grid.Bake();
                Debug.Log($"[SkyVis] bake {grid.Nx}x{SkyVisibility.Layers}x{grid.Nz} boxes={count} ms={watch.ElapsedMilliseconds}");
                return true;
            });
        }

        private void Scan()
        {
            int count = _colliders.Length;
            for (int n = Math.Min(CollidersPerFrame, count); n > 0; n--)
            {
                _cursor = (_cursor + 1) % count;
                BoxCollider c = _colliders[_cursor];
                if (c == null || c.enabled == _alive[_cursor]) continue;
                _alive[_cursor] = c.enabled;
                _changed.Add(_cursor);
            }
        }

        private void Upload()
        {
            SkyVisibility g = _grid;
            if (_texture == null)
            {
                _texture = new Texture3D(g.Nx, SkyVisibility.Layers, g.Nz, GraphicsFormat.R8_UNorm, TextureCreationFlags.None)
                {
                    name = "Atmo_SkyVis", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Point,
                };
                // RHalf: R32 float không lọc song tuyến được trên một số GPU.
                _base = new Texture2D(g.Nx, g.Nz, TextureFormat.RHalf, false, true)
                {
                    name = "Atmo_SkyVisBase", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear,
                };
                var half = new ushort[g.Base.Length];
                for (int i = 0; i < half.Length; i++) half[i] = Mathf.FloatToHalf(g.Base[i]);
                _base.SetPixelData(half, 0);
                _base.Apply(false, true);
                _material.SetTexture(TexId, _texture);
                _material.SetTexture(BaseId, _base);
                _material.SetVector(RectId, new Vector4(_origin.x, _origin.y, 1f / (g.Nx * SkyVisibility.CellXZ), 1f / (g.Nz * SkyVisibility.CellXZ)));
                _material.SetVector(HeightId, new Vector4(1f / (SkyVisibility.Layers * SkyVisibility.CellY), 0f, 0f, 0f));
                _material.SetVector(SizeId, new Vector4(g.Nx, SkyVisibility.Layers, g.Nz, SkyVisibility.Floor));
            }
            _texture.SetPixelData(g.Values, 0);
            _texture.Apply(false, false);
        }

        private void OnBeginCamera(ScriptableRenderContext context, Camera camera)
        {
            if (_texture == null || camera == null) return;
            if (camera.cameraType != CameraType.Game && camera.cameraType != CameraType.SceneView) return;
            UniversalAdditionalCameraData data = camera.GetUniversalAdditionalCameraData();
            if (data == null || data.renderType != CameraRenderType.Base || data.scriptableRenderer == null) return;
            data.scriptableRenderer.EnqueuePass(_multiply);
            if (Mode == SkyVisMode.Debug) data.scriptableRenderer.EnqueuePass(_debug);
        }

        private void ReleaseTextures()
        {
            CoreUtils.Destroy(_texture);
            CoreUtils.Destroy(_base);
            _texture = null;
            _base = null;
        }

        public void Dispose()
        {
            RenderPipelineManager.beginCameraRendering -= OnBeginCamera;
            ReleaseTextures();
            TenTides.Map.Lab.LabStructure.ScreenDark = false;
            CoreUtils.Destroy(_material);
        }

        private sealed class SkyPass : ScriptableRenderPass
        {
            private sealed class PassData
            {
                public Material Material;
                public int Pass;
            }

            private readonly Material _mat;
            private readonly int _pass;

            public SkyPass(Material mat, int pass, RenderPassEvent evt)
            {
                _mat = mat;
                _pass = pass;
                renderPassEvent = evt;
                profilingSampler = new ProfilingSampler("TT.SkyVis");
                ConfigureInput(ScriptableRenderPassInput.Depth | ScriptableRenderPassInput.Normal);
            }

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                UniversalResourceData res = frameData.Get<UniversalResourceData>();
                TextureHandle target = _pass == 0 ? res.ssaoTexture : res.activeColorTexture;
                if (!target.IsValid() || !res.cameraDepthTexture.IsValid() || !res.cameraNormalsTexture.IsValid()) return;
                using (var builder = renderGraph.AddRasterRenderPass<PassData>("TT.SkyVis", out PassData data, profilingSampler))
                {
                    data.Material = _mat;
                    data.Pass = _pass;
                    builder.UseTexture(res.cameraDepthTexture, AccessFlags.Read);
                    builder.UseTexture(res.cameraNormalsTexture, AccessFlags.Read);
                    builder.SetRenderAttachment(target, 0, AccessFlags.ReadWrite);
                    builder.SetRenderFunc((PassData d, RasterGraphContext ctx) =>
                        Blitter.BlitTexture(ctx.cmd, new Vector4(1f, 1f, 0f, 0f), d.Material, d.Pass));
                }
            }
        }
    }
}
