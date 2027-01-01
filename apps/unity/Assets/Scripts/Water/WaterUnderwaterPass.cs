using System;
using TenTides.Core.Combat;
using TenTides.Settings;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace TenTides.WaterView
{
    /// <summary>Pass trong nước (mẫu HeightFogPass/RainGlass): chép màu cảnh rồi tô lại; pass 1 chỉ tô tay súng.</summary>
    internal sealed class WaterUnderwaterPass : IDisposable
    {
        private readonly Material _mat;
        private readonly Draw _scene;
        private readonly Draw _viewModel;

        public static WaterUnderwaterPass Create()
        {
            Shader shader = ShaderLibrary.Find("Hidden/TenTides/Underwater");
            return shader != null && shader.isSupported ? new WaterUnderwaterPass(shader) : null;
        }

        private WaterUnderwaterPass(Shader shader)
        {
            _mat = CoreUtils.CreateEngineMaterial(shader);
            _scene = new Draw(_mat, 0);
            _viewModel = new Draw(_mat, 1);
        }

        public void Enqueue(ScriptableRenderer renderer, int shaderPass)
        {
            if (DiveOpt.Pass) renderer.EnqueuePass(shaderPass == 0 ? _scene : _viewModel);
        }

        public void Dispose() => CoreUtils.Destroy(_mat);

        private sealed class Draw : ScriptableRenderPass
        {
            private sealed class Data
            {
                public Material Material;
                public TextureHandle Source;
                public int Pass;
            }

            private readonly Material _mat;
            private readonly int _pass;

            public Draw(Material mat, int pass)
            {
                _mat = mat;
                _pass = pass;
                // Sau vật trong suốt (mặt nước nhìn từ dưới, bọt khí cũng nhận màu nước), trước tia nắng và hậu kỳ.
                renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing - 1;
                profilingSampler = new ProfilingSampler("TT.Underwater");
                requiresIntermediateTexture = true;
                if (pass == 0) ConfigureInput(ScriptableRenderPassInput.Depth);
            }

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                UniversalResourceData res = frameData.Get<UniversalResourceData>();
                if (!res.activeColorTexture.IsValid() || res.isActiveTargetBackBuffer) return;
                if (_pass == 1 && !res.activeDepthTexture.IsValid()) return;

                TextureDesc desc = renderGraph.GetTextureDesc(res.activeColorTexture);
                desc.name = "TT_UnderwaterScene";
                desc.clearBuffer = false;
                desc.filterMode = FilterMode.Bilinear;
                desc.wrapMode = TextureWrapMode.Clamp;
                desc.msaaSamples = MSAASamples.None;
                desc.depthBufferBits = DepthBits.None;
                desc.useMipMap = false;
                TextureHandle copy = renderGraph.CreateTexture(desc);

                using (var builder = renderGraph.AddRasterRenderPass<Data>("TT.Underwater.Copy", out Data data, profilingSampler))
                {
                    data.Source = res.activeColorTexture;
                    builder.AllowPassCulling(false);
                    builder.UseTexture(data.Source, AccessFlags.Read);
                    builder.SetRenderAttachment(copy, 0, AccessFlags.Write);
                    builder.SetRenderFunc((Data d, RasterGraphContext ctx) =>
                        Blitter.BlitTexture(ctx.cmd, d.Source, new Vector4(1f, 1f, 0f, 0f), 0f, true));
                }

                using (var builder = renderGraph.AddRasterRenderPass<Data>("TT.Underwater", out Data data, profilingSampler))
                {
                    data.Material = _mat;
                    data.Source = copy;
                    data.Pass = _pass;
                    builder.AllowPassCulling(false);
                    builder.UseTexture(copy, AccessFlags.Read);
                    // Bóng nắng chính (vân nắng) là texture toàn cục của URP.
                    builder.UseAllGlobalTextures(true);
                    if (res.cameraDepthTexture.IsValid()) builder.UseTexture(res.cameraDepthTexture, AccessFlags.Read);
                    builder.SetRenderAttachment(res.activeColorTexture, 0, AccessFlags.ReadWrite);
                    if (_pass == 1) builder.SetRenderAttachmentDepth(res.activeDepthTexture, AccessFlags.Read);
                    builder.SetRenderFunc((Data d, RasterGraphContext ctx) =>
                        Blitter.BlitTexture(ctx.cmd, d.Source, new Vector4(1f, 1f, 0f, 0f), d.Material, d.Pass));
                }
            }
        }
    }
}
