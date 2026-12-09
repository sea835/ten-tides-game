using TenTides.Settings;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace TenTides.AtmosphereView
{
    /// <summary>
    /// Tia nắng (god rays, B-VIS-6/A18), cắm vào URP qua RenderPipelineManager.beginCameraRendering như HeightFogHook
    /// (không sửa PC_Renderer.asset). Hai pass Render Graph sau vật trong suốt, trước hậu kỳ (nên chịu bloom/tone map):
    /// 1) tính tia ở nửa độ phân giải từ depth (bầu trời mở = sáng, cây/nhà/vách che = tối) vào một texture nhỏ;
    /// 2) cộng (additive) texture đó lên ảnh cảnh. Không bật khi nắng cao, đêm, mây kín, sương, mặt trời sau lưng,
    /// hay đồ hoạ mức Thấp (pass không được xếp vào hàng nên không tốn GPU). Chỉ camera Game/SceneView kiểu Base.
    /// AtmosphereController đẩy hướng/màu/độ mạnh nền mỗi khung bằng <see cref="SetSun"/>.
    /// </summary>
    // TS: apps/client/src/game/GodRays.tsx dòng 33–110, apps/client/src/game/postFx.ts dòng 118
    public static class GodRaysHook
    {
        private static int _users;
        private static Material _material;
        private static GodRaysPass _pass;

        private static Vector3 _sunDir = Vector3.up;
        private static Color _color = Color.white;
        private static float _baseStrength;
        private static float _lowSun;

        /// <summary>Tắt hẳn (so sánh trước/sau, đo chi phí).</summary>
        public static bool Enabled { get; set; } = true;

        /// <summary>Số mẫu bắt buộc (&gt; 0) thay cho mức đồ hoạ (ảnh chụp, đo). 0 = theo cài đặt.</summary>
        public static int SampleOverride { get; set; }

        /// <summary>Số khung camera đã xếp pass (test/kiểm tra).</summary>
        public static int EnqueueCount { get; private set; }

        /// <summary>Độ mạnh cuối của camera vừa xét (0 = không vẽ).</summary>
        public static float LastStrength { get; private set; }

        public static bool Registered => _users > 0;

        /// <summary>Đăng ký (đếm tham chiếu). True nếu đã cắm: phải gọi <see cref="Unregister"/> đúng một lần sau đó.</summary>
        public static bool Register(Shader shader)
        {
            if (_material == null)
            {
                Material fromResources = Resources.Load<Material>("TenTidesGodRays");
                Shader use = shader != null ? shader : (fromResources != null ? fromResources.shader : null);
                if (use == null || !use.isSupported)
                {
                    Debug.LogWarning("[Atmosphere] Thiếu shader Hidden/TenTides/GodRays (Resources/TenTidesGodRays.mat): không có tia nắng.");
                    return false;
                }
                _material = CoreUtils.CreateEngineMaterial(use);
                _material.name = "Atmo_GodRays";
                _pass = new GodRaysPass(_material);
            }
            if (_users++ == 0) RenderPipelineManager.beginCameraRendering += OnBeginCamera;
            return true;
        }

        public static void Unregister()
        {
            if (_users <= 0) return;
            if (--_users > 0) return;
            RenderPipelineManager.beginCameraRendering -= OnBeginCamera;
            CoreUtils.Destroy(_material);
            _material = null;
            _pass = null;
        }

        /// <summary>Cập nhật mặt trời mỗi khung: hướng tới mặt trời (Unity), màu tia, độ mạnh nền, mức nắng thấp.</summary>
        public static void SetSun(Vector3 sunDirUnity, Color sunColor, float baseStrength, float lowSun)
        {
            _sunDir = sunDirUnity.normalized;
            _baseStrength = baseStrength;
            _lowSun = lowSun;
            _color = GodRaysMath.RayColor(sunColor, lowSun);
        }

        /// <summary>Số mẫu đang dùng (theo cài đặt đồ hoạ, hoặc <see cref="SampleOverride"/>); 0 = tắt.</summary>
        public static int Samples()
        {
            if (SampleOverride > 0) return SampleOverride;
            return GodRaysMath.SamplesFor(GameSettings.Current.quality);
        }

        /// <summary>Độ mạnh cuối cho một camera (0 nếu không nhìn về phía mặt trời).</summary>
        public static float StrengthFor(Camera camera)
        {
            if (camera == null || _baseStrength <= 0.0005f) return 0f;
            Transform t = camera.transform;
            float facing = Vector3.Dot(t.forward, _sunDir);
            if (facing <= GodRaysMath.FacingMin) return 0f;
            Vector3 vp = camera.WorldToViewportPoint(t.position + _sunDir * 100f);
            return GodRaysMath.Strength(_baseStrength, facing, new Vector2(vp.x, vp.y));
        }

        private static void OnBeginCamera(ScriptableRenderContext context, Camera camera)
        {
            LastStrength = 0f;
            if (!Enabled || _material == null || camera == null) return;
            if (camera.cameraType != CameraType.Game && camera.cameraType != CameraType.SceneView) return;
            int samples = Samples();
            if (samples <= 0) return;
            float strength = StrengthFor(camera);
            LastStrength = strength;
            if (strength <= 0.002f) return;
            UniversalAdditionalCameraData data = camera.GetUniversalAdditionalCameraData();
            if (data == null || data.renderType != CameraRenderType.Base) return;
            ScriptableRenderer renderer = data.scriptableRenderer;
            if (renderer == null) return;

            Color c = _color;
            _pass.RayColor = new Vector4(c.r * strength * GodRaysMath.UnityGain, c.g * strength * GodRaysMath.UnityGain, c.b * strength * GodRaysMath.UnityGain, camera.aspect);
            _pass.SunDir = new Vector4(_sunDir.x, _sunDir.y, _sunDir.z, samples);
            renderer.EnqueuePass(_pass);
            EnqueueCount++;
        }

        private static readonly int SunId = Shader.PropertyToID("_TT_RaysSun");
        private static readonly int ColorId = Shader.PropertyToID("_TT_RaysColor");

        private sealed class GodRaysPass : ScriptableRenderPass
        {
            private sealed class ShaftsData
            {
                public Material Material;
                public Vector4 Sun;
                public Vector4 Color;
            }

            private sealed class CompositeData
            {
                public Material Material;
                public TextureHandle Source;
            }

            private readonly Material _mat;
            public Vector4 SunDir;
            public Vector4 RayColor;

            public GodRaysPass(Material mat)
            {
                _mat = mat;
                renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing;
                profilingSampler = new ProfilingSampler("TT.GodRays");
                ConfigureInput(ScriptableRenderPassInput.Depth);
            }

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                UniversalResourceData res = frameData.Get<UniversalResourceData>();
                UniversalCameraData cam = frameData.Get<UniversalCameraData>();
                if (!res.activeColorTexture.IsValid() || !res.cameraDepthTexture.IsValid()) return;

                var desc = new TextureDesc(Mathf.Max(1, cam.cameraTargetDescriptor.width / 2), Mathf.Max(1, cam.cameraTargetDescriptor.height / 2))
                {
                    colorFormat = GraphicsFormat.B10G11R11_UFloatPack32,
                    name = "TT_GodRays",
                    clearBuffer = false,
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp,
                    msaaSamples = MSAASamples.None,
                    depthBufferBits = DepthBits.None,
                };
                TextureHandle shafts = renderGraph.CreateTexture(desc);

                using (var builder = renderGraph.AddRasterRenderPass<ShaftsData>("TT.GodRays.Shafts", out ShaftsData data, profilingSampler))
                {
                    data.Material = _mat;
                    data.Sun = SunDir;
                    data.Color = RayColor;
                    builder.AllowPassCulling(false);
                    builder.AllowGlobalStateModification(true);
                    builder.UseTexture(res.cameraDepthTexture, AccessFlags.Read);
                    builder.SetRenderAttachment(shafts, 0, AccessFlags.Write);
                    builder.SetRenderFunc((ShaftsData d, RasterGraphContext ctx) =>
                    {
                        ctx.cmd.SetGlobalVector(SunId, d.Sun);
                        ctx.cmd.SetGlobalVector(ColorId, d.Color);
                        Blitter.BlitTexture(ctx.cmd, new Vector4(1f, 1f, 0f, 0f), d.Material, 0);
                    });
                }

                using (var builder = renderGraph.AddRasterRenderPass<CompositeData>("TT.GodRays.Composite", out CompositeData data, profilingSampler))
                {
                    data.Material = _mat;
                    data.Source = shafts;
                    builder.AllowPassCulling(false);
                    builder.UseTexture(shafts, AccessFlags.Read);
                    builder.SetRenderAttachment(res.activeColorTexture, 0, AccessFlags.ReadWrite);
                    builder.SetRenderFunc((CompositeData d, RasterGraphContext ctx) =>
                    {
                        Blitter.BlitTexture(ctx.cmd, d.Source, new Vector4(1f, 1f, 0f, 0f), d.Material, 1);
                    });
                }
            }
        }
    }
}
