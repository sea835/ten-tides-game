using TenTides.Settings;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TenTides.Input
{
    /// <summary>
    /// Điều khiển xoay góc nhìn bằng chuột và tay cầm dựa trên TenTidesInput ("Player/Look")
    /// và GameSettings (độ nhạy, hệ số ADS/ống ngắm, đảo trục Y, làm mượt, FOV).
    /// </summary>
    public class LookController : MonoBehaviour
    {
        /// <summary>Hệ số quy đổi pixel chuột sang radian của bản web (input.ts: MOUSE_SENSITIVITY = 0.0025).</summary>
        public const float WebMouseSensitivityRad = 0.0025f;
        public const float WebMouseSensitivityDeg = WebMouseSensitivityRad * Mathf.Rad2Deg;
        public const float MaxMouseDeltaSpikePx = 600f;

        [Header("Targets")]
        [SerializeField] private Transform yawTarget;
        [SerializeField] private Transform pitchTarget;
        [SerializeField] private Camera targetCamera;
        [SerializeField] private bool applyRotationToTargets = true;
        [SerializeField] private bool applyFovToCamera = true;

        [Header("Limits & Gamepad")]
        [SerializeField] private float minPitchDeg = -77.35f;
        [SerializeField] private float maxPitchDeg = 77.35f;
        [SerializeField] private float gamepadSpeedDegPerSec = 180f;
        [SerializeField] private float gamepadDeadzone = 0.08f;

        [Header("Cursor Policy")]
        [SerializeField] private bool requireCursorLockOrRightDrag = true;

        private TenTidesInput _input;
        private bool _ownsInput;
        private float _aimZoom = 1f;
        private bool _lookLocked;
        private Vector2 _lockedAccum;

        public float RawYawDeg { get; private set; }
        public float RawPitchDeg { get; private set; }
        public float SmoothedYawDeg { get; private set; }
        public float SmoothedPitchDeg { get; private set; }
        public float AimZoom => _aimZoom;
        public bool LookLocked => _lookLocked;
        public Vector2 LockedAccumulatedDelta => _lockedAccum;

        private void Awake()
        {
            if (targetCamera == null)
            {
                targetCamera = GetComponentInChildren<Camera>();
            }

            if (yawTarget != null)
            {
                RawYawDeg = yawTarget.eulerAngles.y;
                SmoothedYawDeg = RawYawDeg;
            }

            if (pitchTarget != null)
            {
                float x = pitchTarget.localEulerAngles.x;
                RawPitchDeg = Mathf.Clamp(x > 180f ? x - 360f : x, minPitchDeg, maxPitchDeg);
                SmoothedPitchDeg = RawPitchDeg;
            }
        }

        private void OnEnable()
        {
            EnsureInput();
            _input.Player.Enable();
            ApplyCameraFov(GameSettings.Current);
            GameSettings.Changed += HandleSettingsChanged;
        }

        private void OnDisable()
        {
            GameSettings.Changed -= HandleSettingsChanged;
            if (_ownsInput && _input != null)
            {
                _input.Player.Disable();
            }
        }

        private void OnDestroy()
        {
            if (_ownsInput && _input != null)
            {
                if (Application.isPlaying)
                {
                    _input.Dispose();
                }
                else
                {
                    DestroyImmediate(_input.asset);
                }
                _input = null;
                _ownsInput = false;
            }
        }

        public void SetInput(TenTidesInput sharedInput)
        {
            if (sharedInput == null)
            {
                return;
            }

            if (_ownsInput && _input != null)
            {
                // Dispose không tắt map; map còn bật thì finalizer của TenTidesInput báo rò rỉ.
                _input.Player.Disable();
                if (Application.isPlaying) _input.Dispose();
                else DestroyImmediate(_input.asset);
            }

            _input = sharedInput;
            _ownsInput = false;
        }

        public void SetAngles(float yawDeg, float pitchDeg, bool snap = true)
        {
            RawYawDeg = yawDeg;
            RawPitchDeg = Mathf.Clamp(pitchDeg, minPitchDeg, maxPitchDeg);
            if (snap)
            {
                SmoothedYawDeg = RawYawDeg;
                SmoothedPitchDeg = RawPitchDeg;
            }
            ApplyTargets();
        }

        public void SetAimZoom(float zoom)
        {
            _aimZoom = Mathf.Max(1f, zoom);
        }

        public void SetLookLocked(bool locked)
        {
            _lookLocked = locked;
            if (locked)
            {
                _lockedAccum = Vector2.zero;
            }
        }

        public void SnapView()
        {
            SmoothedYawDeg = RawYawDeg;
            SmoothedPitchDeg = RawPitchDeg;
            ApplyTargets();
        }

        private void Update()
        {
            EnsureInput();
            InputAction lookAction = _input.Player.Look;
            Vector2 delta = lookAction.ReadValue<Vector2>();
            bool isGamepad = lookAction.activeControl != null && lookAction.activeControl.device is Gamepad;

            if (!isGamepad && requireCursorLockOrRightDrag && Cursor.lockState != CursorLockMode.Locked)
            {
                Mouse mouse = Mouse.current;
                if (mouse == null || !mouse.rightButton.isPressed)
                {
                    delta = Vector2.zero;
                }
            }

            ApplyLookStep(delta, isGamepad, Time.unscaledDeltaTime, GameSettings.Current);
            if (applyRotationToTargets)
            {
                ApplyTargets();
            }
        }

        /// <summary>
        /// Bước tính góc nhìn thuần (khớp input.ts): có thể gọi trực tiếp trong test EditMode.
        /// </summary>
        public void ApplyLookStep(Vector2 delta, bool isGamepad, float dt, in GameSettingsData settings)
        {
            float scale = GameSettings.ComputeSensitivityScale(in settings, _aimZoom);
            float invertSign = settings.invertY ? 1f : -1f;

            if (isGamepad)
            {
                if (delta.magnitude < gamepadDeadzone)
                {
                    delta = Vector2.zero;
                }

                if (_lookLocked)
                {
                    _lockedAccum += delta * (gamepadSpeedDegPerSec * Mathf.Max(0f, dt));
                }
                else if (delta.sqrMagnitude > 0f && dt > 0f)
                {
                    float step = gamepadSpeedDegPerSec * dt * scale;
                    RawYawDeg += delta.x * step;
                    RawPitchDeg = Mathf.Clamp(RawPitchDeg + delta.y * step * invertSign, minPitchDeg, maxPitchDeg);
                }
            }
            else
            {
                // Bỏ cú nhảy delta chuột bất thường (input.ts: Math.abs(movement) > 600)
                if (Mathf.Abs(delta.x) <= MaxMouseDeltaSpikePx && Mathf.Abs(delta.y) <= MaxMouseDeltaSpikePx)
                {
                    if (_lookLocked)
                    {
                        _lockedAccum += delta;
                    }
                    else if (delta.sqrMagnitude > 0f)
                    {
                        float degPerPx = WebMouseSensitivityDeg * scale;
                        RawYawDeg += delta.x * degPerPx;
                        RawPitchDeg = Mathf.Clamp(RawPitchDeg + delta.y * degPerPx * invertSign, minPitchDeg, maxPitchDeg);
                    }
                }
            }

            float tau = GameSettings.ComputeSmoothingTau(settings.smoothing);
            if (tau <= 0f || dt <= 0f)
            {
                SmoothedYawDeg = RawYawDeg;
                SmoothedPitchDeg = RawPitchDeg;
            }
            else
            {
                float alpha = 1f - Mathf.Exp(-dt / tau);
                SmoothedYawDeg += (RawYawDeg - SmoothedYawDeg) * alpha;
                SmoothedPitchDeg += (RawPitchDeg - SmoothedPitchDeg) * alpha;
            }
        }

        private void ApplyTargets()
        {
            if (yawTarget != null)
            {
                Vector3 e = yawTarget.eulerAngles;
                yawTarget.eulerAngles = new Vector3(e.x, SmoothedYawDeg, e.z);
            }

            if (pitchTarget != null)
            {
                Vector3 e = pitchTarget.localEulerAngles;
                pitchTarget.localEulerAngles = new Vector3(SmoothedPitchDeg, e.y, e.z);
            }
        }

        private void HandleSettingsChanged(GameSettingsData data)
        {
            ApplyCameraFov(data);
        }

        private void ApplyCameraFov(in GameSettingsData data)
        {
            if (applyFovToCamera && targetCamera != null)
            {
                targetCamera.fieldOfView = data.fov;
            }
        }

        private void EnsureInput()
        {
            if (_input == null)
            {
                _input = new TenTidesInput();
                InputRebindStore.ApplySavedOverrides(_input);
                _ownsInput = true;
            }
        }
    }
}
