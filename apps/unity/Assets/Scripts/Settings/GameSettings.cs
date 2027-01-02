using System;
using UnityEngine;

namespace TenTides.Settings
{
    public enum GraphicsQuality
    {
        Low = 0,
        Medium = 1,
        High = 2
    }

    /// <summary>Kiểu mù màu khi bật "Chế độ mù màu" (U4-ACCESS): bảng màu riêng cho từng kiểu, xem TenTides.UI.ColorblindPalette.</summary>
    public enum ColorblindKind
    {
        Deuteranopia = 0,
        Protanopia = 1,
        Tritanopia = 2
    }

    /// <summary>
    /// Toàn bộ cài đặt điều khiển, âm thanh và đồ hoạ của người chơi, lưu vào PlayerPrefs dạng JSON
    /// và đồng bộ thông số mặc định/giới hạn với bản web (settings.ts, sound/engine.ts, graphics.ts).
    /// </summary>
    [Serializable]
    public struct GameSettingsData : IEquatable<GameSettingsData>
    {
        // --- Điều khiển & camera (apps/client/src/game/settings.ts) ---
        public float sensitivity;
        public float adsSensitivity;
        public float scopeSensitivity;
        public bool invertY;
        public bool toggleAim;
        public float fov;
        public float smoothing;
        public float headBob;

        // --- Âm thanh (apps/client/src/game/sound/engine.ts) ---
        public bool muted;
        public bool musicEnabled;
        public float masterVolume;
        public float sfxVolume;
        public float ambienceVolume;
        public float musicVolume;
        public float uiVolume;

        // --- Đồ hoạ & hiển thị (apps/client/src/game/graphics.ts + Unity display) ---
        public GraphicsQuality quality;
        public FullScreenMode fullscreenMode;
        public int resolutionWidth;
        public int resolutionHeight;
        public bool vsync;
        public int fpsCap;
        // Render scale (0 = theo mức chất lượng) và STP upscaling; chỉ có tác dụng ở mức Low/Medium (xem GraphicsRuntime).
        public float renderScale;
        public bool stpUpscaling;
        // Chọn TAA làm khử răng cưa khi STP tắt (mặc định tắt: SMAA High ở Cao/Trung bình, FXAA ở Thấp; xem AntiAliasingPlan).
        public bool taaEnabled;

        // --- Trợ năng (Accessibility) ---
        // Công tắc "Chế độ mù màu"; kiểu cụ thể nằm ở colorblindKind (tắt công tắc = bảng màu gốc).
        public bool colorblindMode;
        public ColorblindKind colorblindKind;
        // Phụ đề âm thanh và chỉ báo hướng âm thanh (U4-ACCESS), mặc định tắt.
        public bool captionsEnabled;
        public bool soundDirectionEnabled;
        // 0 = mặc định (1.0x), giá trị hợp lệ trong [MinHudFontScale, MaxHudFontScale].
        public float hudFontScale;
        public bool screenShakeDisabled;
        // W24 gore: true = "Máu: Giảm" (ít hạt, không vệt/vũng/giọt trên bề mặt, không vệt máu mép màn hình); mặc định false = đầy đủ.
        public bool bloodReduced;
        // W30: true = không vẽ phần cụt chi (mỏm, chi rơi, ẩn xương); luật chơi vẫn vậy.
        public bool limbLossHidden;
        // W30: bản đồ nhỏ: false = xoay theo hướng nhìn, true = hướng bắc cố định; mức phóng 0–2 (MinimapMath.ZoomSpans).
        public bool minimapNorthUp;
        public int minimapZoom;

        // --- Hiệu ứng cảm giác (gun-feel, B-GUN-4/5, B-VIS-7): mỗi hiệu ứng một công tắc (mặc định BẬT) + cường độ 0–1.5 ---
        // Nòng nóng (khí méo hình + khói), rung vai khi bắn, cảm giác bị thương (vignette máu + mất màu), chromatic aberration
        // khi trúng/nổ gần, motion blur khi chạy/ngoặt nhanh, DOF khi ngắm. Tắt công tắc thì không tốn GPU (xem FeelPostFx).
        public bool feelBarrelHeat;
        public float feelBarrelHeatAmount;
        public bool feelGunKick;
        public float feelGunKickAmount;
        public bool feelHurt;
        public float feelHurtAmount;
        public bool feelChromatic;
        public float feelChromaticAmount;
        public bool feelMotionBlur;
        public float feelMotionBlurAmount;
        public bool feelDof;
        public float feelDofAmount;

        public static GameSettingsData CreateDefault()
        {
            return new GameSettingsData
            {
                sensitivity = GameSettings.DefaultSensitivity,
                adsSensitivity = GameSettings.DefaultAdsSensitivity,
                scopeSensitivity = GameSettings.DefaultScopeSensitivity,
                invertY = GameSettings.DefaultInvertY,
                toggleAim = GameSettings.DefaultToggleAim,
                fov = GameSettings.DefaultFov,
                smoothing = GameSettings.DefaultSmoothing,
                headBob = GameSettings.DefaultHeadBob,

                muted = false,
                musicEnabled = true,
                masterVolume = GameSettings.DefaultMasterVolume,
                sfxVolume = GameSettings.DefaultSfxVolume,
                ambienceVolume = GameSettings.DefaultAmbienceVolume,
                musicVolume = GameSettings.DefaultMusicVolume,
                uiVolume = GameSettings.DefaultUiVolume,

                quality = GameSettings.DefaultQuality,
                fullscreenMode = FullScreenMode.FullScreenWindow,
                resolutionWidth = 0,
                resolutionHeight = 0,
                vsync = false,
                fpsCap = GameSettings.DefaultFpsCap,
                renderScale = GameSettings.DefaultRenderScale,
                stpUpscaling = GameSettings.DefaultStpUpscaling,
                taaEnabled = GameSettings.DefaultTaaEnabled,

                colorblindMode = GameSettings.DefaultColorblindMode,
                colorblindKind = GameSettings.DefaultColorblindKind,
                captionsEnabled = GameSettings.DefaultCaptionsEnabled,
                soundDirectionEnabled = GameSettings.DefaultSoundDirectionEnabled,
                hudFontScale = GameSettings.DefaultHudFontScale,
                screenShakeDisabled = GameSettings.DefaultScreenShakeDisabled,
                bloodReduced = GameSettings.DefaultBloodReduced,
                limbLossHidden = GameSettings.DefaultLimbLossHidden,
                minimapNorthUp = false,
                minimapZoom = GameSettings.DefaultMinimapZoom,

                feelBarrelHeat = GameSettings.DefaultFeelEnabled,
                feelBarrelHeatAmount = GameSettings.DefaultFeelAmount,
                feelGunKick = GameSettings.DefaultFeelEnabled,
                feelGunKickAmount = GameSettings.DefaultFeelAmount,
                feelHurt = GameSettings.DefaultFeelEnabled,
                feelHurtAmount = GameSettings.DefaultFeelAmount,
                feelChromatic = GameSettings.DefaultFeelEnabled,
                feelChromaticAmount = GameSettings.DefaultFeelAmount,
                feelMotionBlur = GameSettings.DefaultFeelEnabled,
                feelMotionBlurAmount = GameSettings.DefaultFeelAmount,
                feelDof = GameSettings.DefaultFeelEnabled,
                feelDofAmount = GameSettings.DefaultFeelAmount,
            };
        }

        public GameSettingsData Clamped()
        {
            GameSettingsData c = this;
            c.sensitivity = ClampFinite(c.sensitivity, GameSettings.MinSensitivity, GameSettings.MaxSensitivity, GameSettings.DefaultSensitivity);
            c.adsSensitivity = ClampFinite(c.adsSensitivity, GameSettings.MinAdsSensitivity, GameSettings.MaxAdsSensitivity, GameSettings.DefaultAdsSensitivity);
            c.scopeSensitivity = ClampFinite(c.scopeSensitivity, GameSettings.MinScopeSensitivity, GameSettings.MaxScopeSensitivity, GameSettings.DefaultScopeSensitivity);
            c.fov = ClampFinite(c.fov, GameSettings.MinFov, GameSettings.MaxFov, GameSettings.DefaultFov);
            c.smoothing = ClampFinite(c.smoothing, GameSettings.MinSmoothing, GameSettings.MaxSmoothing, GameSettings.DefaultSmoothing);
            c.headBob = ClampFinite(c.headBob, GameSettings.MinHeadBob, GameSettings.MaxHeadBob, GameSettings.DefaultHeadBob);

            c.masterVolume = ClampFinite(c.masterVolume, 0f, 1f, GameSettings.DefaultMasterVolume);
            c.sfxVolume = ClampFinite(c.sfxVolume, 0f, 1f, GameSettings.DefaultSfxVolume);
            c.ambienceVolume = ClampFinite(c.ambienceVolume, 0f, 1f, GameSettings.DefaultAmbienceVolume);
            c.musicVolume = ClampFinite(c.musicVolume, 0f, 1f, GameSettings.DefaultMusicVolume);
            c.uiVolume = ClampFinite(c.uiVolume, 0f, 1f, GameSettings.DefaultUiVolume);

            if (!Enum.IsDefined(typeof(GraphicsQuality), c.quality))
            {
                c.quality = GameSettings.DefaultQuality;
            }

            if (!Enum.IsDefined(typeof(ColorblindKind), c.colorblindKind))
            {
                c.colorblindKind = GameSettings.DefaultColorblindKind;
            }

            if (!Enum.IsDefined(typeof(FullScreenMode), c.fullscreenMode))
            {
                c.fullscreenMode = FullScreenMode.FullScreenWindow;
            }

            c.minimapZoom = Mathf.Clamp(c.minimapZoom, 0, 2);
            c.resolutionWidth = c.resolutionWidth <= 0 ? 0 : Mathf.Clamp(c.resolutionWidth, GameSettings.MinResolutionWidth, GameSettings.MaxResolutionWidth);
            c.resolutionHeight = c.resolutionHeight <= 0 ? 0 : Mathf.Clamp(c.resolutionHeight, GameSettings.MinResolutionHeight, GameSettings.MaxResolutionHeight);
            c.fpsCap = c.fpsCap <= 0 ? 0 : Mathf.Clamp(c.fpsCap, GameSettings.MinFpsCap, GameSettings.MaxFpsCap);
            c.renderScale = c.renderScale <= 0f ? 0f : ClampFinite(c.renderScale, GameSettings.MinRenderScale, GameSettings.MaxRenderScale, GameSettings.MaxRenderScale);
            c.hudFontScale = c.hudFontScale <= 0f ? 0f : ClampFinite(c.hudFontScale, GameSettings.MinHudFontScale, GameSettings.MaxHudFontScale, GameSettings.DefaultHudFontScale);
            c.feelBarrelHeatAmount = ClampFinite(c.feelBarrelHeatAmount, GameSettings.MinFeelAmount, GameSettings.MaxFeelAmount, GameSettings.DefaultFeelAmount);
            c.feelGunKickAmount = ClampFinite(c.feelGunKickAmount, GameSettings.MinFeelAmount, GameSettings.MaxFeelAmount, GameSettings.DefaultFeelAmount);
            c.feelHurtAmount = ClampFinite(c.feelHurtAmount, GameSettings.MinFeelAmount, GameSettings.MaxFeelAmount, GameSettings.DefaultFeelAmount);
            c.feelChromaticAmount = ClampFinite(c.feelChromaticAmount, GameSettings.MinFeelAmount, GameSettings.MaxFeelAmount, GameSettings.DefaultFeelAmount);
            c.feelMotionBlurAmount = ClampFinite(c.feelMotionBlurAmount, GameSettings.MinFeelAmount, GameSettings.MaxFeelAmount, GameSettings.DefaultFeelAmount);
            c.feelDofAmount = ClampFinite(c.feelDofAmount, GameSettings.MinFeelAmount, GameSettings.MaxFeelAmount, GameSettings.DefaultFeelAmount);
            return c;
        }

        private static float ClampFinite(float value, float min, float max, float fallback)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
            {
                return fallback;
            }
            return Mathf.Clamp(value, min, max);
        }

        public bool Equals(GameSettingsData other)
        {
            return Mathf.Approximately(sensitivity, other.sensitivity)
                && Mathf.Approximately(adsSensitivity, other.adsSensitivity)
                && Mathf.Approximately(scopeSensitivity, other.scopeSensitivity)
                && invertY == other.invertY
                && toggleAim == other.toggleAim
                && Mathf.Approximately(fov, other.fov)
                && Mathf.Approximately(smoothing, other.smoothing)
                && Mathf.Approximately(headBob, other.headBob)
                && muted == other.muted
                && musicEnabled == other.musicEnabled
                && Mathf.Approximately(masterVolume, other.masterVolume)
                && Mathf.Approximately(sfxVolume, other.sfxVolume)
                && Mathf.Approximately(ambienceVolume, other.ambienceVolume)
                && Mathf.Approximately(musicVolume, other.musicVolume)
                && Mathf.Approximately(uiVolume, other.uiVolume)
                && quality == other.quality
                && fullscreenMode == other.fullscreenMode
                && resolutionWidth == other.resolutionWidth
                && resolutionHeight == other.resolutionHeight
                && vsync == other.vsync
                && fpsCap == other.fpsCap
                && Mathf.Approximately(renderScale, other.renderScale)
                && stpUpscaling == other.stpUpscaling
                && taaEnabled == other.taaEnabled
                && colorblindMode == other.colorblindMode
                && colorblindKind == other.colorblindKind
                && captionsEnabled == other.captionsEnabled
                && soundDirectionEnabled == other.soundDirectionEnabled
                && Mathf.Approximately(hudFontScale, other.hudFontScale)
                && screenShakeDisabled == other.screenShakeDisabled
                && bloodReduced == other.bloodReduced
                && limbLossHidden == other.limbLossHidden
                && minimapNorthUp == other.minimapNorthUp
                && minimapZoom == other.minimapZoom
                && feelBarrelHeat == other.feelBarrelHeat
                && Mathf.Approximately(feelBarrelHeatAmount, other.feelBarrelHeatAmount)
                && feelGunKick == other.feelGunKick
                && Mathf.Approximately(feelGunKickAmount, other.feelGunKickAmount)
                && feelHurt == other.feelHurt
                && Mathf.Approximately(feelHurtAmount, other.feelHurtAmount)
                && feelChromatic == other.feelChromatic
                && Mathf.Approximately(feelChromaticAmount, other.feelChromaticAmount)
                && feelMotionBlur == other.feelMotionBlur
                && Mathf.Approximately(feelMotionBlurAmount, other.feelMotionBlurAmount)
                && feelDof == other.feelDof
                && Mathf.Approximately(feelDofAmount, other.feelDofAmount);
        }

        public override bool Equals(object obj) => obj is GameSettingsData other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = sensitivity.GetHashCode();
                hash = (hash * 397) ^ adsSensitivity.GetHashCode();
                hash = (hash * 397) ^ scopeSensitivity.GetHashCode();
                hash = (hash * 397) ^ invertY.GetHashCode();
                hash = (hash * 397) ^ toggleAim.GetHashCode();
                hash = (hash * 397) ^ fov.GetHashCode();
                hash = (hash * 397) ^ smoothing.GetHashCode();
                hash = (hash * 397) ^ headBob.GetHashCode();
                hash = (hash * 397) ^ masterVolume.GetHashCode();
                hash = (hash * 397) ^ quality.GetHashCode();
                hash = (hash * 397) ^ fpsCap;
                hash = (hash * 397) ^ colorblindMode.GetHashCode();
                hash = (hash * 397) ^ (int)colorblindKind;
                hash = (hash * 397) ^ captionsEnabled.GetHashCode();
                hash = (hash * 397) ^ soundDirectionEnabled.GetHashCode();
                hash = (hash * 397) ^ hudFontScale.GetHashCode();
                hash = (hash * 397) ^ screenShakeDisabled.GetHashCode();
                hash = (hash * 397) ^ bloodReduced.GetHashCode();
                hash = (hash * 397) ^ limbLossHidden.GetHashCode();
                hash = (hash * 397) ^ feelBarrelHeat.GetHashCode();
                hash = (hash * 397) ^ feelGunKick.GetHashCode();
                hash = (hash * 397) ^ feelHurt.GetHashCode();
                hash = (hash * 397) ^ feelChromatic.GetHashCode();
                hash = (hash * 397) ^ feelMotionBlur.GetHashCode();
                hash = (hash * 397) ^ feelDof.GetHashCode();
                return hash;
            }
        }
    }

    /// <summary>
    /// Kho lưu trữ cài đặt dùng chung: đọc/ghi JSON vào PlayerPrefs, kẹp giá trị hợp lệ,
    /// phát sự kiện Changed và áp các thiết lập đồ hoạ/hiển thị vào Unity.
    /// </summary>
    public static class GameSettings
    {
        public const string PlayerPrefsKey = "tentides.settings";

        // Mặc định & giới hạn từ apps/client/src/game/settings.ts và BattleHud.tsx
        public const float DefaultSensitivity = 1f;
        public const float MinSensitivity = 0.1f;
        public const float MaxSensitivity = 3f;

        public const float DefaultAdsSensitivity = 0.85f;
        public const float MinAdsSensitivity = 0.1f;
        public const float MaxAdsSensitivity = 2f;

        public const float DefaultScopeSensitivity = 1.1f;
        public const float MinScopeSensitivity = 0.1f;
        public const float MaxScopeSensitivity = 3f;

        public const bool DefaultInvertY = false;
        public const bool DefaultToggleAim = false;

        public const float DefaultFov = 70f;
        public const float MinFov = 55f;
        public const float MaxFov = 100f;

        public const float DefaultSmoothing = 0.35f;
        public const float MinSmoothing = 0f;
        public const float MaxSmoothing = 1f;

        public const float DefaultHeadBob = 1f;
        public const float MinHeadBob = 0f;
        public const float MaxHeadBob = 1f;

        // Mặc định âm lượng từ apps/client/src/game/sound/engine.ts
        public const float DefaultMasterVolume = 0.7f;
        public const float DefaultSfxVolume = 0.85f;
        public const float DefaultAmbienceVolume = 0.7f;
        public const float DefaultMusicVolume = 0.6f;
        public const float DefaultUiVolume = 1f;

        public const float BaseMasterGain = 0.8f;
        public const float BaseSfxGain = 1f;
        public const float BaseAmbienceGain = 0.4f;
        public const float BaseMusicGain = 0.32f;
        public const float BaseUiGain = 0.5f;

        // Mặc định & giới hạn đồ hoạ từ apps/client/src/game/graphics.ts
        public const GraphicsQuality DefaultQuality = GraphicsQuality.Medium;
        public const int DefaultFpsCap = 60;
        public const int MinFpsCap = 30;
        public const int MaxFpsCap = 360;
        public const float DefaultRenderScale = 0f; // 0 = giữ render scale của RP asset theo mức
        public const float MinRenderScale = 0.5f;
        public const float MaxRenderScale = 1f;
        public const bool DefaultStpUpscaling = false;
        public const bool DefaultTaaEnabled = false;
        public const int MinResolutionWidth = 640;
        public const int MaxResolutionWidth = 7680;
        public const int MinResolutionHeight = 360;
        public const int MaxResolutionHeight = 4320;

        // Mặc định & giới hạn trợ năng (Accessibility)
        public const bool DefaultColorblindMode = false;
        public const ColorblindKind DefaultColorblindKind = ColorblindKind.Deuteranopia;
        public const bool DefaultCaptionsEnabled = false;
        public const bool DefaultSoundDirectionEnabled = false;
        public const float DefaultHudFontScale = 1f;
        public const float MinHudFontScale = 0.85f;
        public const float MaxHudFontScale = 1.35f;
        public const bool DefaultScreenShakeDisabled = false;
        public const bool DefaultBloodReduced = false;
        public const bool DefaultLimbLossHidden = false;
        public const int DefaultMinimapZoom = 1;

        // Hiệu ứng cảm giác (gun-feel): mặc định BẬT theo quyết định chủ dự án số 9, cường độ 1 = chuẩn.
        public const bool DefaultFeelEnabled = true;
        public const float DefaultFeelAmount = 1f;
        public const float MinFeelAmount = 0f;
        public const float MaxFeelAmount = 1.5f;

        public static event Action<GameSettingsData> Changed;

        private static bool _loaded;
        private static GameSettingsData _current;

        public static GameSettingsData Current
        {
            get
            {
                if (!_loaded)
                {
                    Reload(applyToEngine: false, notify: false);
                }
                return _current;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void InitializeOnLoad()
        {
            Reload(applyToEngine: true, notify: false);
        }

        public static GameSettingsData Reload(bool applyToEngine = true, bool notify = true)
        {
            return LoadFromPrefs(PlayerPrefsKey, applyToEngine, notify);
        }

        [Serializable]
        private sealed class SettingsJsonDto
        {
            public float sensitivity = DefaultSensitivity;
            public float adsSensitivity = DefaultAdsSensitivity;
            public float scopeSensitivity = DefaultScopeSensitivity;
            public bool invertY = DefaultInvertY;
            public bool toggleAim = DefaultToggleAim;
            public float fov = DefaultFov;
            public float smoothing = DefaultSmoothing;
            public float headBob = DefaultHeadBob;

            public bool muted = false;
            public bool musicEnabled = true;
            public float masterVolume = DefaultMasterVolume;
            public float sfxVolume = DefaultSfxVolume;
            public float ambienceVolume = DefaultAmbienceVolume;
            public float musicVolume = DefaultMusicVolume;
            public float uiVolume = DefaultUiVolume;

            public GraphicsQuality quality = DefaultQuality;
            public FullScreenMode fullscreenMode = FullScreenMode.FullScreenWindow;
            public int resolutionWidth = 0;
            public int resolutionHeight = 0;
            public bool vsync = false;
            public int fpsCap = DefaultFpsCap;
            public float renderScale = DefaultRenderScale;
            public bool stpUpscaling = DefaultStpUpscaling;
            public bool taaEnabled = DefaultTaaEnabled;

            public bool colorblindMode = DefaultColorblindMode;
            public ColorblindKind colorblindKind = DefaultColorblindKind;
            public bool captionsEnabled = DefaultCaptionsEnabled;
            public bool soundDirectionEnabled = DefaultSoundDirectionEnabled;
            public float hudFontScale = DefaultHudFontScale;
            public bool screenShakeDisabled = DefaultScreenShakeDisabled;
            public bool bloodReduced = DefaultBloodReduced;
            public bool limbLossHidden = DefaultLimbLossHidden;
            public bool minimapNorthUp = false;
            public int minimapZoom = DefaultMinimapZoom;

            public bool feelBarrelHeat = DefaultFeelEnabled;
            public float feelBarrelHeatAmount = DefaultFeelAmount;
            public bool feelGunKick = DefaultFeelEnabled;
            public float feelGunKickAmount = DefaultFeelAmount;
            public bool feelHurt = DefaultFeelEnabled;
            public float feelHurtAmount = DefaultFeelAmount;
            public bool feelChromatic = DefaultFeelEnabled;
            public float feelChromaticAmount = DefaultFeelAmount;
            public bool feelMotionBlur = DefaultFeelEnabled;
            public float feelMotionBlurAmount = DefaultFeelAmount;
            public bool feelDof = DefaultFeelEnabled;
            public float feelDofAmount = DefaultFeelAmount;

            public GameSettingsData ToData() => new GameSettingsData
            {
                sensitivity = sensitivity,
                adsSensitivity = adsSensitivity,
                scopeSensitivity = scopeSensitivity,
                invertY = invertY,
                toggleAim = toggleAim,
                fov = fov,
                smoothing = smoothing,
                headBob = headBob,
                muted = muted,
                musicEnabled = musicEnabled,
                masterVolume = masterVolume,
                sfxVolume = sfxVolume,
                ambienceVolume = ambienceVolume,
                musicVolume = musicVolume,
                uiVolume = uiVolume,
                quality = quality,
                fullscreenMode = fullscreenMode,
                resolutionWidth = resolutionWidth,
                resolutionHeight = resolutionHeight,
                vsync = vsync,
                fpsCap = fpsCap,
                renderScale = renderScale,
                stpUpscaling = stpUpscaling,
                taaEnabled = taaEnabled,
                colorblindMode = colorblindMode,
                colorblindKind = colorblindKind,
                captionsEnabled = captionsEnabled,
                soundDirectionEnabled = soundDirectionEnabled,
                hudFontScale = hudFontScale,
                screenShakeDisabled = screenShakeDisabled,
                bloodReduced = bloodReduced,
                limbLossHidden = limbLossHidden,
                minimapNorthUp = minimapNorthUp,
                minimapZoom = minimapZoom,
                feelBarrelHeat = feelBarrelHeat,
                feelBarrelHeatAmount = feelBarrelHeatAmount,
                feelGunKick = feelGunKick,
                feelGunKickAmount = feelGunKickAmount,
                feelHurt = feelHurt,
                feelHurtAmount = feelHurtAmount,
                feelChromatic = feelChromatic,
                feelChromaticAmount = feelChromaticAmount,
                feelMotionBlur = feelMotionBlur,
                feelMotionBlurAmount = feelMotionBlurAmount,
                feelDof = feelDof,
                feelDofAmount = feelDofAmount,
            };
        }

        public static GameSettingsData LoadFromPrefs(string prefsKey, bool applyToEngine = false, bool notify = false)
        {
            GameSettingsData loaded = GameSettingsData.CreateDefault();
            try
            {
                if (!string.IsNullOrEmpty(prefsKey) && PlayerPrefs.HasKey(prefsKey))
                {
                    string raw = PlayerPrefs.GetString(prefsKey, string.Empty);
                    if (!string.IsNullOrEmpty(raw))
                    {
                        var dto = new SettingsJsonDto();
                        JsonUtility.FromJsonOverwrite(raw, dto);
                        loaded = dto.ToData().Clamped();
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Settings] Failed to read '{prefsKey}' from PlayerPrefs, using defaults: {ex.Message}");
                loaded = GameSettingsData.CreateDefault();
            }

            _current = loaded.Clamped();
            _loaded = true;

            if (applyToEngine)
            {
                ApplyGraphicsAndDisplay(_current);
            }

            if (notify)
            {
                Changed?.Invoke(_current);
            }

            return _current;
        }

        public static void Set(GameSettingsData next, bool save = true, bool applyToEngine = true)
        {
            SaveToPrefs(PlayerPrefsKey, next, save, applyToEngine);
        }

        public delegate void Mutator(ref GameSettingsData data);

        public static void Update(Mutator mutator, bool save = true, bool applyToEngine = true)
        {
            if (mutator == null)
            {
                return;
            }

            GameSettingsData copy = Current;
            mutator(ref copy);
            Set(copy, save, applyToEngine);
        }

        public static void Update(Func<GameSettingsData, GameSettingsData> updater, bool save = true, bool applyToEngine = true)
        {
            if (updater == null)
            {
                return;
            }

            Set(updater(Current), save, applyToEngine);
        }

        public static void ResetToDefaults(bool save = true, bool applyToEngine = true)
        {
            Set(GameSettingsData.CreateDefault(), save, applyToEngine);
        }

        public static GraphicsQuality CycleQuality(bool save = true, bool applyToEngine = true)
        {
            // Khớp thứ tự web (graphics.ts): High -> Medium -> Low -> High
            GraphicsQuality next = Current.quality switch
            {
                GraphicsQuality.High => GraphicsQuality.Medium,
                GraphicsQuality.Medium => GraphicsQuality.Low,
                _ => GraphicsQuality.High
            };

            Update(s =>
            {
                s.quality = next;
                return s;
            }, save, applyToEngine);
            return next;
        }

        public static GameSettingsData SaveToPrefs(string prefsKey, GameSettingsData data, bool writePrefs = true, bool applyToEngine = false)
        {
            GameSettingsData clamped = data.Clamped();
            bool changed = !_loaded || !clamped.Equals(_current);
            _current = clamped;
            _loaded = true;

            if (writePrefs && !string.IsNullOrEmpty(prefsKey))
            {
                string json = JsonUtility.ToJson(_current);
                PlayerPrefs.SetString(prefsKey, json);
                PlayerPrefs.Save();
            }

            if (applyToEngine)
            {
                ApplyGraphicsAndDisplay(_current);
            }

            if (changed)
            {
                Changed?.Invoke(_current);
            }

            return _current;
        }

        public static void ApplyGraphicsAndDisplay(in GameSettingsData data)
        {
            int levelCount = QualitySettings.names != null ? QualitySettings.names.Length : 0;
            int targetIndex = (int)data.quality;
            if (levelCount > 0 && targetIndex >= 0 && targetIndex < levelCount && QualitySettings.GetQualityLevel() != targetIndex)
            {
                QualitySettings.SetQualityLevel(targetIndex, true);
            }

            QualitySettings.vSyncCount = data.vsync ? 1 : 0;
            Application.targetFrameRate = data.vsync ? -1 : (data.fpsCap <= 0 ? -1 : data.fpsCap);

            if (!Application.isEditor)
            {
                if (data.resolutionWidth > 0 && data.resolutionHeight > 0)
                {
                    Screen.SetResolution(data.resolutionWidth, data.resolutionHeight, data.fullscreenMode);
                }
                else
                {
                    Screen.fullScreenMode = data.fullscreenMode;
                }
            }

            GraphicsRuntime.ApplyPipelineOptions(in data);
        }

        /// <summary>
        /// Tính hệ số độ nhạy theo mức phóng đại (input.ts: aimZoom >= 3 dùng scopeSensitivity, > 1.01 dùng adsSensitivity).
        /// </summary>
        public static float ComputeSensitivityScale(in GameSettingsData data, float aimZoom = 1f)
        {
            bool zoomed = aimZoom > 1.01f;
            float zoomFactor = zoomed
                ? (aimZoom >= 3f ? data.scopeSensitivity : data.adsSensitivity) / aimZoom
                : 1f;
            return data.sensitivity * zoomFactor;
        }

        /// <summary>
        /// Hằng số thời gian làm mượt camera (giây): tau = 0.008 + smoothing * 0.037 (input.ts).
        /// </summary>
        public static float ComputeSmoothingTau(float smoothing)
        {
            float clamped = Mathf.Clamp01(smoothing);
            return clamped <= 0.001f ? 0f : 0.008f + clamped * 0.037f;
        }

        public static float GetEffectiveHudFontScale(in GameSettingsData data)
        {
            return data.hudFontScale <= 0f
                ? DefaultHudFontScale
                : Mathf.Clamp(data.hudFontScale, MinHudFontScale, MaxHudFontScale);
        }

        public static float GetEffectiveHeadBob(in GameSettingsData data)
        {
            return data.screenShakeDisabled ? 0f : data.headBob;
        }

        public static bool IsScreenShakeEnabled(in GameSettingsData data)
        {
            return !data.screenShakeDisabled;
        }
    }
}
