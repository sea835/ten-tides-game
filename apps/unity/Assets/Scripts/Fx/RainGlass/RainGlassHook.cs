using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace TenTides.RainGlass
{
    /// <summary>
    /// Giọt mưa trên kính (A17 / B-VIS-4): cắm vào URP qua RenderPipelineManager.beginCameraRendering (không sửa asset
    /// renderer), chỉ ở camera chính của người chơi và chỉ khi còn giọt (không mưa thì không thêm pass nào).
    /// Sau hậu kỳ, trước HUD: (1) chép màu cảnh xuống nửa độ phân giải, (2) vẽ mỗi giọt bằng 2 quad thủ tục
    /// (đuôi + thân) đọc mảng uniform, thân giọt lấy mẫu cảnh lật ngược (giả khúc xạ). Mô phỏng ở <see cref="RainGlassSim"/>,
    /// bước ~30 lần/giây trong <see cref="Tick"/> (AtmosphereController.Update gọi).
    /// </summary>
    public static class RainGlassHook
    {
        /// <summary>Tên shader (có trong ShaderLibrary.ExtraNames).</summary>
        public const string ShaderName = "Hidden/TenTides/RainGlass";

        private static readonly int DropId = Shader.PropertyToID("_RG_Drop");
        private static readonly int TailId = Shader.PropertyToID("_RG_Tail");
        private static readonly int SizeId = Shader.PropertyToID("_RG_Size");
        private static readonly int FadeId = Shader.PropertyToID("_RG_Fade");
        private static readonly int SceneId = Shader.PropertyToID("_RG_Scene");

        private static readonly Vector4[] Drops = new Vector4[RainGlassSim.MaxDrops];
        private static readonly Vector4[] Tails = new Vector4[RainGlassSim.MaxDrops];

        private static Material _material;
        private static DrawPass _pass;
        private static bool _registered;
        private static int _count;
        private static int _lastTickFrame = -1000;

        /// <summary>Mô phỏng dùng chung (test/ảnh có thể Reset với seed riêng).</summary>
        public static RainGlassSim Sim { get; } = new RainGlassSim();

        /// <summary>Camera được vẽ giọt (camera chính của người chơi).</summary>
        public static Camera Target { get; set; }

        /// <summary>Tắt hẳn (so sánh, đo).</summary>
        public static bool Enabled { get; set; } = true;

        /// <summary>Số khung camera đã cắm pass (test).</summary>
        public static int EnqueueCount { get; private set; }

        /// <summary>Số giọt đã đẩy lên shader ở bước gần nhất.</summary>
        public static int DrawCount => _count;

        public static bool Registered => _registered;

        /// <summary>Tạo vật liệu và đăng ký callback camera (gọi nhiều lần vẫn chỉ một lần). Trả false nếu thiếu shader.</summary>
        public static bool Register(Shader shader)
        {
            if (_material == null)
            {
                if (shader == null || !shader.isSupported)
                {
                    Debug.LogWarning("[RainGlass] Thiếu shader " + ShaderName + ": không vẽ giọt mưa trên kính.");
                    return false;
                }
                _material = CoreUtils.CreateEngineMaterial(shader);
                _material.name = "RainGlass";
                _material.SetVectorArray(DropId, Drops);
                _material.SetVectorArray(TailId, Tails);
                _material.SetFloat(FadeId, RainGlassInputs.Opacity);
                _pass = new DrawPass(_material);
            }
            if (!_registered)
            {
                RenderPipelineManager.beginCameraRendering += OnBeginCamera;
                _registered = true;
            }
            return true;
        }

        /// <summary>Gỡ callback, huỷ vật liệu.</summary>
        public static void Unregister()
        {
            if (_registered) RenderPipelineManager.beginCameraRendering -= OnBeginCamera;
            _registered = false;
            CoreUtils.Destroy(_material);
            _material = null;
            _pass = null;
            _count = 0;
        }

        /// <summary>
        /// Mỗi khung (Play): ghi cường độ mưa, chọn camera, bước mô phỏng theo thời gian thật. Không cấp phát.
        /// </summary>
        public static void Tick(float rain, Camera cam, float unscaledDt)
        {
            RainGlassInputs.Rain = rain;
            if (!Application.isPlaying) return;
            _lastTickFrame = Time.frameCount;
            Target = cam != null ? cam : Camera.main;
            Camera t = Target;
            if (t == null) return;
            StepFor(unscaledDt, Mathf.Max(1, t.pixelWidth / 2), Mathf.Max(1, t.pixelHeight / 2));
        }

        /// <summary>Bước mô phỏng với đầu vào hiện tại ở khung W×H (px nửa độ phân giải) rồi đẩy uniform. Dùng chung cho Tick/test/ảnh.</summary>
        public static bool StepFor(float frameDt, float width, float height)
        {
            if (!Sim.Advance(frameDt, RainGlassInputs.Amount, width, height)) return false;
            Upload();
            return true;
        }

        /// <summary>Đẩy trạng thái giọt hiện tại lên vật liệu.</summary>
        public static void Upload()
        {
            _count = Sim.Idle ? 0 : Sim.Fill(Drops, Tails);
            if (_material == null) return;
            if (_count > 0)
            {
                _material.SetVectorArray(DropId, Drops);
                _material.SetVectorArray(TailId, Tails);
            }
            _material.SetFloat(FadeId, RainGlassInputs.Opacity);
            _material.SetVector(SizeId, new Vector4(Sim.Width, Sim.Height, 1f / Sim.Width, 1f / Sim.Height));
        }

        /// <summary>Camera này có được cắm pass giọt mưa khung này không (đủ điều kiện ngoài URP).</summary>
        public static bool ShouldDraw(Camera camera)
        {
            if (!Enabled || _material == null || camera == null || _count <= 0) return false;
            if (camera.cameraType != CameraType.Game) return false;
            if (Target == null || camera != Target) return false;
            // Trong Play mà không còn ai gọi Tick (đổi cảnh, AtmosphereController bị tắt) thì thôi vẽ.
            if (Application.isPlaying && Time.frameCount - _lastTickFrame > 2) return false;
            return true;
        }

        private static void OnBeginCamera(ScriptableRenderContext context, Camera camera)
        {
            if (!ShouldDraw(camera)) return;
            UniversalAdditionalCameraData data = camera.GetUniversalAdditionalCameraData();
            if (data == null || data.renderType != CameraRenderType.Base) return;
            ScriptableRenderer renderer = data.scriptableRenderer;
            if (renderer == null) return;
            _pass.Count = _count;
            renderer.EnqueuePass(_pass);
            EnqueueCount++;
        }

        private sealed class DrawPass : ScriptableRenderPass
        {
            private sealed class CopyData
            {
                public TextureHandle Source;
            }

            private sealed class DrawData
            {
                public Material Material;
                public TextureHandle Scene;
                public int Count;
            }

            private static readonly MaterialPropertyBlock Props = new MaterialPropertyBlock();
            private readonly Material _mat;
            public int Count;

            public DrawPass(Material mat)
            {
                _mat = mat;
                // Sau hậu kỳ (giọt nằm trên ảnh cuối như canvas web), trước UI.
                renderPassEvent = RenderPassEvent.AfterRenderingPostProcessing;
                profilingSampler = new ProfilingSampler("TT.RainGlass");
                requiresIntermediateTexture = true;
            }

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                UniversalResourceData res = frameData.Get<UniversalResourceData>();
                if (Count <= 0 || !res.activeColorTexture.IsValid() || res.isActiveTargetBackBuffer) return;

                TextureDesc desc = renderGraph.GetTextureDesc(res.activeColorTexture);
                desc.width = Mathf.Max(1, desc.width / 2);
                desc.height = Mathf.Max(1, desc.height / 2);
                desc.name = "TT_RainGlassScene";
                desc.clearBuffer = false;
                desc.filterMode = FilterMode.Bilinear;
                desc.wrapMode = TextureWrapMode.Clamp;
                desc.msaaSamples = MSAASamples.None;
                desc.depthBufferBits = DepthBits.None;
                desc.useMipMap = false;
                TextureHandle scene = renderGraph.CreateTexture(desc);

                using (var builder = renderGraph.AddRasterRenderPass<CopyData>("TT.RainGlass.Copy", out CopyData data, profilingSampler))
                {
                    data.Source = res.activeColorTexture;
                    builder.AllowPassCulling(false);
                    builder.UseTexture(res.activeColorTexture, AccessFlags.Read);
                    builder.SetRenderAttachment(scene, 0, AccessFlags.Write);
                    builder.SetRenderFunc((CopyData d, RasterGraphContext ctx) =>
                        Blitter.BlitTexture(ctx.cmd, d.Source, new Vector4(1f, 1f, 0f, 0f), 0f, true));
                }

                using (var builder = renderGraph.AddRasterRenderPass<DrawData>("TT.RainGlass.Drops", out DrawData data, profilingSampler))
                {
                    data.Material = _mat;
                    data.Scene = scene;
                    data.Count = Count;
                    builder.AllowPassCulling(false);
                    builder.UseTexture(scene, AccessFlags.Read);
                    builder.SetRenderAttachment(res.activeColorTexture, 0, AccessFlags.ReadWrite);
                    builder.SetRenderFunc((DrawData d, RasterGraphContext ctx) =>
                    {
                        Props.SetTexture(SceneId, (RTHandle)d.Scene);
                        // Mỗi giọt 12 đỉnh: quad đuôi rồi quad thân.
                        ctx.cmd.DrawProcedural(Matrix4x4.identity, d.Material, 0, MeshTopology.Triangles, d.Count * 12, 1, Props);
                    });
                }
            }
        }
    }
}
