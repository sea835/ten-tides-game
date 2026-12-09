using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace TenTides.Settings
{
    /// <summary>
    /// Áp render scale và STP (upscaling) lên RP asset của mức chất lượng, và khử răng cưa lên camera (xem AntiAliasingPlan):
    /// TAA khi bật STP hoặc người chơi chọn TAA, ngược lại SMAA High (Cao/Trung bình) hoặc FXAA (Thấp).
    /// URP chỉ dùng STP khi camera bật TAA (IsSTPEnabled = STP && TAA). Render scale/STP chỉ áp ở Low/Medium;
    /// High luôn trả về giá trị gốc của asset.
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

            ApplyCameraAntiAliasing(in data, stp);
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

        /// <summary>Áp khử răng cưa theo cài đặt hiện tại lên mọi camera game (gọi lại khi nạp cảnh mới).</summary>
        public static void ApplyCameraAntiAliasing(in GameSettingsData data, bool stp)
        {
            // Chỉ khi chạy: sửa camera ở Edit mode làm bẩn cảnh đang mở.
            if (!Application.isPlaying)
            {
                return;
            }

            AntiAliasingPlan plan = AntiAliasingPlan.Choose(data.quality, stp, data.taaEnabled);
            var cams = Object.FindObjectsByType<Camera>(FindObjectsSortMode.None);
            for (int i = 0; i < cams.Length; i++)
            {
                if (cams[i].cameraType != CameraType.Game)
                {
                    continue;
                }

                var camData = cams[i].GetComponent<UniversalAdditionalCameraData>();
                if (camData == null)
                {
                    continue;
                }

                if (camData.antialiasing != plan.Mode)
                {
                    camData.antialiasing = plan.Mode;
                }

                if (plan.Mode == AntialiasingMode.SubpixelMorphologicalAntiAliasing && camData.antialiasingQuality != plan.Quality)
                {
                    camData.antialiasingQuality = plan.Quality;
                }
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void HookSceneLoaded()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            ReapplyForCurrentSettings();
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            ReapplyForCurrentSettings();
        }

        // Camera của cảnh mới chưa có lúc GameSettings áp lần đầu (BeforeSceneLoad), nên áp lại khi cảnh nạp xong.
        private static void ReapplyForCurrentSettings()
        {
            GameSettingsData data = GameSettings.Current;
            ApplyPipelineOptions(in data);
        }
    }
}
