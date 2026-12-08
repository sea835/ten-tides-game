using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace TenTides.Settings
{
    /// <summary>
    /// Áp render scale và STP (upscaling) lên RP asset của mức chất lượng, và TAA lên camera khi bật STP.
    /// URP chỉ dùng STP khi camera bật TAA (IsSTPEnabled = STP && TAA), nên bật STP sẽ đặt camera sang TAA.
    /// Chỉ áp ở Low/Medium; High luôn trả về giá trị gốc của asset.
    /// </summary>
    public static class GraphicsRuntime
    {
        private struct Baseline
        {
            public bool Captured;
            public float RenderScale;
            public UpscalingFilterSelection Filter;
        }

        private static readonly Baseline[] Baselines = new Baseline[3];
        private static bool _taaForced;

        public static void ApplyPipelineOptions(in GameSettingsData data)
        {
            int level = (int)data.quality;
            if (level < 0 || level >= Baselines.Length)
            {
                return;
            }

            var asset = QualitySettings.GetRenderPipelineAssetAt(level) as UniversalRenderPipelineAsset;
            if (asset == null)
            {
                return;
            }

            ref Baseline b = ref Baselines[level];
            if (!b.Captured)
            {
                b.Captured = true;
                b.RenderScale = asset.renderScale;
                b.Filter = asset.upscalingFilter;
            }

            // shortcut: chỉ ghi asset khi khác giá trị hiện có; asset gốc trong project không bị sửa khi người chơi giữ mặc định.
            bool allowed = data.quality != GraphicsQuality.High;
            float scale = allowed && data.renderScale > 0f ? data.renderScale : b.RenderScale;
            UpscalingFilterSelection filter = allowed && data.stpUpscaling ? UpscalingFilterSelection.STP : b.Filter;
            bool stp = filter == UpscalingFilterSelection.STP;

            if (!Mathf.Approximately(asset.renderScale, scale))
            {
                asset.renderScale = scale;
            }

            if (asset.upscalingFilter != filter)
            {
                asset.upscalingFilter = filter;
            }

            ApplyCameraAntiAliasing(stp);
        }

        /// <summary>Tên các renderer feature của RP asset mức chất lượng (để kiểm tra cấu hình).</summary>
        public static string[] RendererFeatureNames(int level)
        {
            var asset = QualitySettings.GetRenderPipelineAssetAt(level) as UniversalRenderPipelineAsset;
            var names = new System.Collections.Generic.List<string>();
            if (asset == null)
            {
                return names.ToArray();
            }

            var rendererDatas = asset.rendererDataList;
            for (int i = 0; i < rendererDatas.Length; i++)
            {
                var urp = rendererDatas[i] as UniversalRendererData;
                if (urp == null)
                {
                    continue;
                }

                foreach (var feature in urp.rendererFeatures)
                {
                    if (feature != null)
                    {
                        names.Add(feature.GetType().Name);
                    }
                }
            }
            return names.ToArray();
        }

        private static void ApplyCameraAntiAliasing(bool stp)
        {
            if (!stp && !_taaForced)
            {
                return;
            }

            var cams = Object.FindObjectsByType<Camera>(FindObjectsSortMode.None);
            for (int i = 0; i < cams.Length; i++)
            {
                var data = cams[i].GetComponent<UniversalAdditionalCameraData>();
                if (data == null)
                {
                    continue;
                }

                AntialiasingMode want = stp ? AntialiasingMode.TemporalAntiAliasing : AntialiasingMode.None;
                if (data.antialiasing != want)
                {
                    data.antialiasing = want;
                }
            }

            _taaForced = stp;
        }
    }
}
