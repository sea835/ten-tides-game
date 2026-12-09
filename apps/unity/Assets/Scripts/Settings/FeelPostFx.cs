using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace TenTides.Settings
{
    /// <summary>
    /// Hậu kỳ phản hồi (B-VIS-7) bằng URP Volume: vignette máu + mất màu khi máu thấp, chromatic aberration khi trúng đạn/nổ
    /// gần/choáng, motion blur nhẹ khi chạy/ngoặt nhanh, DOF khi ngắm (súng mờ, thế giới nét).
    /// Mỗi hiệu ứng là một Volume toàn cục riêng (ưu tiên cao hơn Volume "war-drab" của AtmosphereController, không sửa Volume đó)
    /// và trọng số Volume chính là mức hiệu ứng, nên blend với nền bằng chính cơ chế của URP. Hiệu ứng tắt (công tắc Cài đặt,
    /// mức đồ hoạ Thấp với motion blur/DOF, hoặc mức về 0) thì Volume bị vô hiệu: URP không dựng pass, GPU không tốn gì.
    /// Dữ liệu đầu vào lấy từ <see cref="FeelBus"/> (CameraDirector/WeaponController ghi). Không có TS tương ứng (Unity thuần).
    /// </summary>
    [DefaultExecutionOrder(200)]
    public sealed class FeelPostFx : MonoBehaviour
    {
        public const string ObjectName = "FeelPostFx";

        /// <summary>Cao hơn mọi Volume sẵn có (mặc định 0).</summary>
        public const float VolumePriority = 100f;

        // Giá trị đầy (trọng số Volume = 1). Blend với nền theo trọng số.
        public const float FullVignetteIntensity = 0.55f;
        public const float FullVignetteSmoothness = 0.5f;
        public const float FullSaturation = -70f;
        public const float FullChromatic = 0.65f;
        public const float FullMotionBlurIntensity = 0.55f;
        public const float MotionBlurClamp = 0.045f;

        /// <summary>Khẩu độ khi DOF đầy ở cường độ 1 (số f nhỏ = mờ mạnh). Giá trị cuối chỉnh bằng ảnh (FeelShots).</summary>
        public const float DofApertureAtFull = 9f;
        public const float DofApertureOff = 32f;
        public const float DofFocalLengthMm = 50f;

        /// <summary>Mức hiệu ứng đã nhân cường độ cài đặt, đúng cái đang áp lên Volume (0–1).</summary>
        public readonly struct Levels
        {
            public readonly float Hurt;
            public readonly float Chromatic;
            public readonly float MotionBlur;
            public readonly float Dof;

            public Levels(float hurt, float chromatic, float motionBlur, float dof)
            {
                Hurt = hurt;
                Chromatic = chromatic;
                MotionBlur = motionBlur;
                Dof = dof;
            }
        }

        public static FeelPostFx Instance { get; private set; }

        private Volume _hurtVolume;
        private Volume _chromaVolume;
        private Volume _blurVolume;
        private Volume _dofVolume;
        private VolumeProfile _hurtProfile;
        private VolumeProfile _chromaProfile;
        private VolumeProfile _blurProfile;
        private VolumeProfile _dofProfile;
        private Vignette _vignette;
        private ColorAdjustments _adjust;
        private ChromaticAberration _chroma;
        private MotionBlur _blur;
        private DepthOfField _dof;

        private float _pulse;
        private float _hurt;
        private float _chromaLevel;
        private float _blurLevel;
        private float _dofLevel;
        private float _speed;
        private float _turn;
        private bool _hadCam;
        private Vector3 _lastPos;
        private Quaternion _lastRot;

        /// <summary>Mức đang áp (sau mượt).</summary>
        public Levels Current => new Levels(_hurt, _chromaLevel, _blurLevel, _dofLevel);

        /// <summary>Số Volume đang bật (0 khi mọi hiệu ứng nằm yên: không tốn GPU).</summary>
        public int ActiveVolumeCount =>
            (VolumeOn(_hurtVolume) ? 1 : 0) + (VolumeOn(_chromaVolume) ? 1 : 0)
            + (VolumeOn(_blurVolume) ? 1 : 0) + (VolumeOn(_dofVolume) ? 1 : 0);

        public Volume HurtVolume => _hurtVolume;
        public Volume ChromaticVolume => _chromaVolume;
        public Volume MotionBlurVolume => _blurVolume;
        public Volume DofVolume => _dofVolume;
        public DepthOfField DofComponent => _dof;
        public Vignette VignetteComponent => _vignette;
        public ColorAdjustments ColorAdjustmentsComponent => _adjust;
        public ChromaticAberration ChromaticComponent => _chroma;
        public MotionBlur MotionBlurComponent => _blur;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (Application.isPlaying)
            {
                Ensure();
            }
        }

        /// <summary>Lấy bộ hậu kỳ phản hồi, tạo nếu chưa có (sống xuyên cảnh khi đang chạy).</summary>
        public static FeelPostFx Ensure()
        {
            if (Instance != null)
            {
                return Instance;
            }

            var go = new GameObject(ObjectName);
            if (Application.isPlaying)
            {
                DontDestroyOnLoad(go);
            }
            else
            {
                go.hideFlags = HideFlags.DontSave;
            }

            var fx = go.AddComponent<FeelPostFx>();
            if (Instance == null)
            {
                Instance = fx;
            }

            return fx;
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            Build();
        }

        private void OnDestroy()
        {
            ReleaseResources();
        }

        /// <summary>
        /// Huỷ profile và thành phần Volume (ScriptableObject không tự mất theo GameObject). OnDestroy gọi; EditMode test gọi tay
        /// vì Unity không chạy OnDestroy cho MonoBehaviour ngoài Play mode.
        /// </summary>
        public void ReleaseResources()
        {
            if (Instance == this)
            {
                Instance = null;
            }

            Kill(_hurtProfile);
            Kill(_chromaProfile);
            Kill(_blurProfile);
            Kill(_dofProfile);
            _hurtProfile = _chromaProfile = _blurProfile = _dofProfile = null;
            _hurtVolume = _chromaVolume = _blurVolume = _dofVolume = null;
        }

        private void LateUpdate()
        {
            Camera cam = FeelBus.ViewCamera != null ? FeelBus.ViewCamera : Camera.main;
            Step(Mathf.Min(Time.unscaledDeltaTime, 0.1f), Time.unscaledTime, GameSettings.Current, cam);
        }

        private void Build()
        {
            _hurtVolume = CreateVolume("Feel_Hurt", out _hurtProfile);
            _vignette = _hurtProfile.Add<Vignette>(false);
            _vignette.intensity.Override(FullVignetteIntensity);
            _vignette.smoothness.Override(FullVignetteSmoothness);
            _vignette.color.Override(new Color(0.32f, 0.0f, 0.02f, 1f));
            _adjust = _hurtProfile.Add<ColorAdjustments>(false);
            _adjust.saturation.Override(FullSaturation);

            _chromaVolume = CreateVolume("Feel_Chromatic", out _chromaProfile);
            _chroma = _chromaProfile.Add<ChromaticAberration>(false);
            _chroma.intensity.Override(FullChromatic);

            _blurVolume = CreateVolume("Feel_MotionBlur", out _blurProfile);
            _blur = _blurProfile.Add<MotionBlur>(false);
            _blur.mode.Override(MotionBlurMode.CameraOnly);
            _blur.quality.Override(MotionBlurQuality.Low);
            _blur.intensity.Override(FullMotionBlurIntensity);
            _blur.clamp.Override(MotionBlurClamp);

            _dofVolume = CreateVolume("Feel_Dof", out _dofProfile);
            _dof = _dofProfile.Add<DepthOfField>(false);
            _dof.mode.Override(DepthOfFieldMode.Bokeh);
            _dof.focalLength.Override(DofFocalLengthMm);
            _dof.aperture.Override(DofApertureOff);
            _dof.focusDistance.Override(5f);
            _dof.highQualitySampling.Override(false);
        }

        private Volume CreateVolume(string objName, out VolumeProfile profile)
        {
            var go = new GameObject(objName);
            go.hideFlags = HideFlags.DontSave;
            go.transform.SetParent(transform, false);
            // Camera chỉ nhận Volume ở layer trong volumeLayerMask (cảnh đặt Default = bit 0).
            go.layer = 0;
            var v = go.AddComponent<Volume>();
            v.isGlobal = true;
            v.priority = VolumePriority;
            v.weight = 0f;
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            profile.name = objName;
            profile.hideFlags = HideFlags.DontSave;
            v.sharedProfile = profile;
            v.enabled = false;
            return v;
        }

        /// <summary>
        /// Một bước: đọc FeelBus + cài đặt, tính mức từng hiệu ứng, ghi trọng số/tham số Volume. Công khai để EditMode test
        /// chạy mà không cần vòng lặp khung hình.
        /// </summary>
        public void Step(float dt, float now, in GameSettingsData s, Camera cam)
        {
            if (_hurtVolume == null)
            {
                Build();
            }

            dt = Mathf.Clamp(dt, 0f, 0.1f);
            bool playerFresh = FeelBus.PlayerFresh(now);
            bool weaponFresh = FeelBus.WeaponFresh(now);

            float hurtAmt = Allowed(in s, FeelEffect.Hurt);
            float chromaAmt = Allowed(in s, FeelEffect.Chromatic);
            float blurAmt = Allowed(in s, FeelEffect.MotionBlur);
            float dofAmt = Allowed(in s, FeelEffect.Dof);

            // Xung trúng/nổ: tan theo hàm mũ, xung mới lớn hơn thì thế chỗ.
            float fresh = FeelBus.TakePulse();
            _pulse = Mathf.Max(_pulse * Mathf.Exp(-dt / FeelMath.PulseDecaySeconds), fresh);
            if (!playerFresh)
            {
                _pulse = 0f;
            }

            float low = playerFresh ? FeelMath.LowHealthLevel(FeelBus.Hp, FeelBus.MaxHp, FeelBus.Alive) : 0f;
            float stun = playerFresh ? FeelBus.Stun01 : 0f;
            float ads = weaponFresh ? FeelBus.AdsT : 0f;

            // --- Bị thương: vignette máu + mất màu. Máu thấp giữ nền, trúng đạn thêm một nhịp đỏ.
            float hurtTarget = Mathf.Clamp01(Mathf.Max(low, _pulse * 0.55f) * hurtAmt);
            _hurt = Approach(_hurt, hurtTarget, dt, 10f, 3f);

            // --- Chromatic: xung trúng/nổ, choáng, chút ít khi máu rất thấp.
            float chromaTarget = Mathf.Clamp01((_pulse * 0.9f + stun * 0.6f + low * 0.15f) * chromaAmt);
            _chromaLevel = Approach(_chromaLevel, chromaTarget, dt, 40f, 6f);

            // --- Motion blur: tốc độ đi bộ và tốc độ xoay camera.
            MeasureMotion(cam, dt, playerFresh && FeelBus.OnFoot);
            float blurTarget = Mathf.Clamp01(FeelMath.MotionBlurLevel(_speed, _turn, ads) * blurAmt);
            _blurLevel = Approach(_blurLevel, blurTarget, dt, 12f, 6f);

            // --- DOF: chỉ khi ngắm, súng đang hiện và có camera lớp súng đứng cuối chồng camera.
            float dofTarget = 0f;
            float focus = 5f;
            if (dofAmt > 0f && weaponFresh && TryGetDofFocus(cam, out focus))
            {
                dofTarget = Mathf.Clamp01(FeelMath.DofLevel(ads, FeelBus.Scoped, FeelBus.GunVisible) * Mathf.Min(1f, dofAmt));
            }

            _dofLevel = Approach(_dofLevel, dofTarget, dt, 14f, 14f);

            ApplyVolume(_hurtVolume, _hurt);
            ApplyVolume(_chromaVolume, _chromaLevel);
            ApplyVolume(_blurVolume, _blurLevel);

            bool dofOn = _dofLevel > 0.004f;
            if (dofOn)
            {
                // Khẩu độ nội suy theo 1/f để độ mờ tăng tuyến tính với mức; cường độ trên 1 siết khẩu độ thêm.
                float apFull = Mathf.Clamp(DofApertureAtFull / Mathf.Max(1f, dofAmt), 1.2f, DofApertureOff);
                float inv = Mathf.Lerp(1f / DofApertureOff, 1f / apFull, _dofLevel);
                _dof.aperture.value = Mathf.Clamp(1f / inv, 1f, DofApertureOff);
                _dof.focusDistance.value = focus;
            }

            _dofVolume.weight = dofOn ? 1f : 0f;
            _dofVolume.enabled = dofOn;
        }

        private static float Allowed(in GameSettingsData s, FeelEffect effect)
        {
            return FeelMath.QualityAllows(effect, s.quality) ? FeelMath.Amount(in s, effect) : 0f;
        }

        private static float Approach(float cur, float target, float dt, float up, float down)
        {
            float rate = target > cur ? up : down;
            return Mathf.Lerp(cur, target, 1f - Mathf.Exp(-rate * dt));
        }

        private static void ApplyVolume(Volume v, float level)
        {
            bool on = level > 0.004f;
            v.weight = on ? Mathf.Clamp01(level) : 0f;
            v.enabled = on;
        }

        private static bool VolumeOn(Volume v) => v != null && v.enabled && v.weight > 0f;

        private void MeasureMotion(Camera cam, float dt, bool onFoot)
        {
            if (cam == null || !onFoot || dt < 1e-5f)
            {
                _hadCam = false;
                _speed = Mathf.Lerp(_speed, 0f, 1f - Mathf.Exp(-12f * dt));
                _turn = Mathf.Lerp(_turn, 0f, 1f - Mathf.Exp(-12f * dt));
                return;
            }

            Transform t = cam.transform;
            if (_hadCam)
            {
                Vector3 d = t.position - _lastPos;
                float dist = d.magnitude;
                // Dịch chuyển tức thời (hồi sinh, đổi camera): bỏ qua khung này.
                if (dist < 20f)
                {
                    d.y = 0f;
                    float sp = d.magnitude / dt;
                    float tr = Quaternion.Angle(_lastRot, t.rotation) / dt;
                    _speed = Mathf.Lerp(_speed, sp, 1f - Mathf.Exp(-8f * dt));
                    _turn = Mathf.Lerp(_turn, tr, 1f - Mathf.Exp(-14f * dt));
                }
            }

            _lastPos = t.position;
            _lastRot = t.rotation;
            _hadCam = true;
        }

        /// <summary>
        /// Khoảng lấy nét. Súng ở lớp Overlay Camera xoá độ sâu (clearDepth) nên bản đồ độ sâu của camera cuối chồng chỉ có súng;
        /// mọi điểm ảnh thế giới đọc ra đúng mặt phẳng xa của camera đó. Lấy nét ở khoảng ấy thì thế giới nét còn súng (gần) mờ.
        /// Không có camera Overlay đang chạy ở cuối chồng thì không có súng để làm mờ: trả false (DOF tắt).
        /// </summary>
        public static bool TryGetDofFocus(Camera main, out float focus)
        {
            focus = 5f;
            if (main == null || !main.TryGetComponent(out UniversalAdditionalCameraData data) || data.cameraStack == null)
            {
                return false;
            }

            var stack = data.cameraStack;
            for (int i = stack.Count - 1; i >= 0; i--)
            {
                Camera c = stack[i];
                if (c == null)
                {
                    continue;
                }

                if (!c.enabled || !c.gameObject.activeInHierarchy)
                {
                    return false;
                }

                focus = Mathf.Max(0.5f, c.farClipPlane);
                return true;
            }

            return false;
        }

        private static void Kill(Object o)
        {
            if (o == null)
            {
                return;
            }

            if (o is VolumeProfile p)
            {
                foreach (VolumeComponent c in p.components)
                {
                    if (c != null) KillObject(c);
                }
            }

            KillObject(o);
        }

        private static void KillObject(Object o)
        {
            if (Application.isPlaying) Destroy(o);
            else DestroyImmediate(o);
        }
    }
}
