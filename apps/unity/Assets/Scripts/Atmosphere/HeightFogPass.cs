using TenTides.Settings;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace TenTides.AtmosphereView
{
    /// <summary>
    /// Sương mù theo độ cao cho vật đục và bầu trời (B-VIS-3), cắm vào URP qua RenderPipelineManager.beginCameraRendering
    /// (không cần sửa PC_Renderer.asset). Hai pass Render Graph:
    /// 1) trước vật đục: tắt sương Linear có sẵn trong shader URP (unity_FogParams = không sương) để không sương hai lần;
    /// 2) trước vật trong suốt: vẽ một tam giác toàn màn hình đọc depth và trộn sương (alpha blend), rồi trả
    ///    unity_FogParams về sương Linear thật để hạt/khói trong suốt vẫn có sương như cũ.
    /// Nước sông tự tính cùng sương trong shader (TenTidesFog.hlsl). Chỉ camera Game/SceneView kiểu Base.
    /// </summary>
    public static class HeightFogHook
    {
        private static int _users;
        private static Material _material;
        private static DisableLinearFogPass _disable;
        private static ApplyHeightFogPass _apply;

        /// <summary>Tắt hẳn (so sánh trước/sau, đo chi phí). Khi tắt, sương Linear của URP giữ nguyên như cũ.</summary>
        public static bool Enabled { get; set; } = true;

        /// <summary>Số khung camera đã cắm pass (test/kiểm tra).</summary>
        public static int EnqueueCount { get; private set; }

        public static bool Registered => _users > 0;

        /// <summary>Đăng ký (đếm tham chiếu: nhiều AtmosphereController cùng lúc vẫn chỉ cắm một lần).</summary>
        /// <returns>True nếu đã cắm (phải gọi Unregister đúng một lần sau đó).</returns>
        public static bool Register(Shader shader)
        {
            if (_material == null)
            {
                Material fromResources = Resources.Load<Material>("TenTidesHeightFog");
                Shader use = shader != null ? shader : (fromResources != null ? fromResources.shader : ShaderLibrary.Find("Hidden/TenTides/HeightFog"));
                if (use == null || !use.isSupported)
                {
                    Debug.LogWarning("[Atmosphere] Thiếu shader Hidden/TenTides/HeightFog: dùng sương Linear cũ.");
                    return false;
                }
                _material = CoreUtils.CreateEngineMaterial(use);
                _material.name = "Atmo_HeightFog";
                _disable = new DisableLinearFogPass();
                _apply = new ApplyHeightFogPass(_material);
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
            _disable = null;
            _apply = null;
        }

        /// <summary>Thông số sương Linear thật (để trả lại cho vật trong suốt) theo RenderSettings hiện tại.</summary>
        public static Vector4 LinearFogParams()
        {
            float start = RenderSettings.fogStartDistance;
            float end = RenderSettings.fogEndDistance;
            float inv = 1f / Mathf.Max(end - start, 1e-4f);
            float density = RenderSettings.fogDensity;
            return new Vector4(density * 1.2011224f, density * 1.4426950f, -inv, end * inv);
        }

        private static void OnBeginCamera(ScriptableRenderContext context, Camera camera)
        {
            if (!Enabled || _material == null || camera == null) return;
            if (camera.cameraType != CameraType.Game && camera.cameraType != CameraType.SceneView) return;
            if (!RenderSettings.fog) return;
            UniversalAdditionalCameraData data = camera.GetUniversalAdditionalCameraData();
            if (data == null || data.renderType != CameraRenderType.Base) return;
            ScriptableRenderer renderer = data.scriptableRenderer;
            if (renderer == null) return;
            _apply.RestoreParams = LinearFogParams();
            renderer.EnqueuePass(_disable);
            // Camera chìm hẳn: không chồng sương trên cạn lên cảnh dưới nước (WaterView tự tô).
            if (!TenTides.Core.Water.WaterMath.CameraSubmerged) renderer.EnqueuePass(_apply);
            EnqueueCount++;
        }

        private static readonly int FogParamsId = Shader.PropertyToID("unity_FogParams");

        /// <summary>Đặt unity_FogParams = (0, 0, 0, 1): hệ số sương Linear luôn 1 (không sương) cho vật đục.</summary>
        private sealed class DisableLinearFogPass : ScriptableRenderPass
        {
            private sealed class PassData { }

            public DisableLinearFogPass()
            {
                renderPassEvent = RenderPassEvent.BeforeRenderingPrePasses;
                profilingSampler = new ProfilingSampler("TT.DisableLinearFog");
            }

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                using (var builder = renderGraph.AddUnsafePass<PassData>("TT.DisableLinearFog", out _, profilingSampler))
                {
                    builder.AllowPassCulling(false);
                    builder.AllowGlobalStateModification(true);
                    builder.SetRenderFunc((PassData _, UnsafeGraphContext ctx) => ctx.cmd.SetGlobalVector(FogParamsId, new Vector4(0f, 0f, 0f, 1f)));
                }
            }
        }

        private sealed class ApplyHeightFogPass : ScriptableRenderPass
        {
            private sealed class PassData
            {
                public Material Material;
                public Vector4 Restore;
            }

            private readonly Material _mat;
            public Vector4 RestoreParams;

            public ApplyHeightFogPass(Material mat)
            {
                _mat = mat;
                renderPassEvent = RenderPassEvent.BeforeRenderingTransparents;
                profilingSampler = new ProfilingSampler("TT.HeightFog");
                ConfigureInput(ScriptableRenderPassInput.Depth);
            }

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                UniversalResourceData res = frameData.Get<UniversalResourceData>();
                bool canDraw = res.activeColorTexture.IsValid() && res.cameraDepthTexture.IsValid();
                using (var builder = renderGraph.AddRasterRenderPass<PassData>("TT.HeightFog", out PassData data, profilingSampler))
                {
                    data.Material = canDraw ? _mat : null;
                    data.Restore = RestoreParams;
                    builder.AllowPassCulling(false);
                    builder.AllowGlobalStateModification(true);
                    if (canDraw)
                    {
                        builder.UseTexture(res.cameraDepthTexture, AccessFlags.Read);
                        builder.SetRenderAttachment(res.activeColorTexture, 0, AccessFlags.ReadWrite);
                    }
                    else
                    {
                        // Không có depth/màu: chỉ trả lại sương Linear (pass raster vẫn cần một đích).
                        builder.SetRenderAttachment(res.activeColorTexture, 0, AccessFlags.ReadWrite);
                    }
                    builder.SetRenderFunc((PassData d, RasterGraphContext ctx) =>
                    {
                        if (d.Material != null)
                        {
                            Blitter.BlitTexture(ctx.cmd, new Vector4(1f, 1f, 0f, 0f), d.Material, 0);
                        }
                        ctx.cmd.SetGlobalVector(FogParamsId, d.Restore);
                    });
                }
            }
        }
    }
}
