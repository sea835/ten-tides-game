using System;
using Colyseus;
using TenTides.Core;
using TenTides.Core.Character;
using TenTides.Core.Movement;
using TenTides.Input;
using TenTides.Map;
using TenTides.Net;
using TenTides.Net.Schema;
using TenTides.Settings;
using UnityEngine;

namespace TenTides.Player
{
    /// <summary>
    /// Điều khiển người chơi cục bộ bằng MovementStep.Step + UnityMovementWorld:
    /// đọc Input System, chạy dự đoán chuyển động mỗi khung, đặt transform và camera theo độ cao mắt EYE_HEIGHT*,
    /// gửi gói "move" 15 Hz với gait bits + lean qua NetClient, và xử lý "correct".
    /// </summary>
    public class PlayerMotor : MonoBehaviour
    {
        // Hằng số hình ảnh góc nhìn từ apps/client/src/game/LocalPlayer.tsx & packages/content/src/squad.ts.
        public const float EyeHeightSit = 1.05f;
        public const float EyeHeightSwim = 1.45f;
        public const float EyeHeightProne = 0.38f;
        public const float EyeForwardProne = 0.72f;
        public const float LeanSide = (float)LocalKinematics.LEAN_SIDE;
        public const float LeanDrop = 0.06f;
        public const float LeanRollRad = 0.21f;

        private const float CamHeightStand = 1.6f;
        private const float CamHeightSit = 1.0f;
        private const float CamHeightCrouch = 1.15f;
        private const float CamHeightProne = 0.62f;
        private const float ThirdPersonDist = 3.4f;
        private const float ThirdPersonAimDist = 1.9f;
        private const float ThirdPersonShoulder = 0.62f;

        [Header("References")]
        [SerializeField] private NetClient netClient;
        [SerializeField] private RoomMapLoader roomMapLoader;
        [SerializeField] private LookController lookController;
        [SerializeField] private Transform followCamera;
        [SerializeField] private GameObject visualRoot;

        [Header("Mode")]
        [SerializeField] private bool firstPersonDefault = true;
        [SerializeField] private bool defaultBattleMode = true;
        [SerializeField] private float offlineWaterLevel = -1000f;

        /// <summary>Độ lầy đích của mặt đất dưới chân (0 cứng … 1 bùn); PlayerFootsteps (Audio) lấy mẫu ~10 Hz rồi đặt vào đây.</summary>
        public float GroundDragTarget { get; set; }
        private float _groundDrag;
        /// <summary>Thời gian (s) đổi độ lầy từ 0 lên 1, để qua ranh giới đất/bùn không giật tốc.</summary>
        public const float GroundDragBlend = 0.3f;

        private readonly KinematicState _state = new KinematicState();
        private UnityMovementWorld _world;
        private TenTidesInput _input;

        private bool _firstPersonCam;
        private bool _spawnedFromServer;
        private bool _aimToggle;
        private float _eyeHeight = (float)LocalKinematics.EYE_HEIGHT;
        private float _eyeForward;
        private float _camHeight = CamHeightStand;
        private float _camDist = ThirdPersonDist;
        private float _fallbackYawDeg;
        private float _fallbackPitchDeg;
        private bool _hasScripted;
        private Vector2 _scriptedMove;
        private bool _scriptedSprint;
        private bool _scriptedJump;
        private bool _scriptedDive;
        private float _scriptedLean;
        private bool _scriptedCrouchDown;
        private bool _scriptedProneDown;
        private bool _scriptedAim;
        private bool _scriptedFire;
        private double _gunSpeed = 1.0;
        private double _aimYaw;
        private double _aimAtMs = -10000.0;
        private bool? _overrideAiming;
        private bool? _overrideFirstPerson;
        private bool _currentAiming;
        private bool _currentHoldFire;
        private bool _inVehicle;
        private float _stepPhase;
        private float _camDip;
        private float _camDipVel;
        private float _camRoll;

        private readonly WoundActions _woundActions = new WoundActions();
        private int _woundHp = -1;

        /// <summary>PlayerState.wounds của mình (0 khi lành, gục hay ngoài mạng).</summary>
        public int Wounds { get; private set; }
        /// <summary>Đang bị đồng đội kéo (server đặt vị trí).</summary>
        public bool IsDragged { get; private set; }
        public WoundActions WoundAid => _woundActions;
        private UnityEngine.InputSystem.InputAction _aidAction, _dragAction;
        /// <summary>Phím đang bấm thuộc về vết thương (garô / kéo): chỗ khác cùng phím thì bỏ qua. Không phụ thuộc thứ tự Update.</summary>
        public bool WoundKeyBusy => _woundActions.Act != WoundAct.None
            && (_aidAction?.IsPressed() == true || _dragAction?.IsPressed() == true);

        public KinematicState State => _state;
        public bool InVehicle
        {
            get => _inVehicle;
            set
            {
                if (_inVehicle == value) return;
                _inVehicle = value;
                ApplyVisualVisibility();
            }
        }
        /// <summary>Chế độ xem thử <c>-tt-jet</c>: coi như đang ngồi phương tiện dù server không ghi.</summary>
        public bool PreviewSeated { get; set; }
        public UnityMovementWorld World => _world;
        public LookController LookController => lookController;
        public Transform FollowCamera => followCamera;
        public TenTidesInput Input => _input;
        public bool IsFirstPerson => _firstPersonCam;
        public bool EffectiveFirstPerson => _overrideFirstPerson ?? _firstPersonCam;
        public bool IsAiming => _overrideAiming ?? _currentAiming;
        public bool IsHoldFire => _currentHoldFire;
        public double GunSpeed { get => _gunSpeed; set => _gunSpeed = value > 0 ? value : 1.0; }
        public double AimAtMs => _aimAtMs;
        public float CurrentEyeHeight => _eyeHeight;
        public int CorrectCount { get; private set; }
        public event Action OnFired;
        public Vector3 FeetPosition => new Vector3(
            (float)-_state.Pos.X,
            (float)(_state.Pos.Y - LocalKinematics.FEET_OFFSET),
            (float)_state.Pos.Z);

        private void Awake()
        {
            if (netClient == null) netClient = FindFirstObjectByType<NetClient>();
            if (roomMapLoader == null) roomMapLoader = FindFirstObjectByType<RoomMapLoader>();
            if (lookController == null) lookController = GetComponent<LookController>();
            if (followCamera == null && Camera.main != null) followCamera = Camera.main.transform;

            _firstPersonCam = firstPersonDefault;
            _world = new UnityMovementWorld(transform);

            Vector3 p = transform.position;
            _state.Pos = new V3(-p.x, p.y + LocalKinematics.FEET_OFFSET, p.z);
            _state.Spawn = _state.Pos;
            _fallbackYawDeg = transform.eulerAngles.y;
            _world.SetPosition(_state.Pos);
            ApplyVisualVisibility();
        }

        private void OnEnable()
        {
            if (_input == null)
            {
                _input = new TenTidesInput();
                InputRebindStore.ApplySavedOverrides(_input);
                _aidAction = _input.asset.FindAction("Player/Aid");
                _dragAction = _input.asset.FindAction("Player/Drag");
            }
            _input.Player.Enable();

            if (lookController != null)
            {
                lookController.SetInput(_input);
            }

            if (netClient != null)
            {
                netClient.OnMapInfo += HandleMapInfo;
                netClient.OnRoomReady += HandleRoomReady;
                netClient.OnStateUpdated += HandleStateUpdated;
                netClient.OnCorrectReceived += HandleCorrected;
                if (!_spawnedFromServer && netClient.TryGetMyServerPlayer(out _))
                {
                    SnapFromServerState();
                }
            }
        }

        private void OnDisable()
        {
            _input?.Player.Disable();

            if (netClient != null)
            {
                netClient.OnMapInfo -= HandleMapInfo;
                netClient.OnRoomReady -= HandleRoomReady;
                netClient.OnStateUpdated -= HandleStateUpdated;
                netClient.OnCorrectReceived -= HandleCorrected;
            }
        }

        private void OnDestroy()
        {
            _world?.Dispose();
            _world = null;

            if (_input != null)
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
                _aidAction = _dragAction = null;
            }
        }

        public void SetFirstPerson(bool firstPerson)
        {
            _firstPersonCam = firstPerson;
            ApplyVisualVisibility();
        }

        public void SetWeaponAimOverride(bool? aiming, bool? firstPerson)
        {
            _overrideAiming = aiming;
            _overrideFirstPerson = firstPerson;
            ApplyVisualVisibility();
        }

        public void NotifyWeaponFire(double nowMs, double? aimYawRad = null)
        {
            _aimAtMs = nowMs;
            if (aimYawRad.HasValue)
            {
                _aimYaw = aimYawRad.Value;
            }
            OnFired?.Invoke();
        }

        public bool ReadAimIntent()
        {
            bool aimHeld = (_input != null && _input.Player.Aim.IsPressed()) || _scriptedAim;
            return GameSettings.Current.toggleAim ? _aimToggle : aimHeld;
        }

        public bool ReadFireHeld()
        {
            return (_input != null && _input.Player.Fire.IsPressed()) || _scriptedFire;
        }

        public void SetScriptedInput(
            Vector2 move,
            bool sprint = false,
            bool jump = false,
            bool dive = false,
            float lean = 0f,
            bool crouchDown = false,
            bool proneDown = false,
            bool aim = false,
            bool fire = false)
        {
            _hasScripted = true;
            _scriptedMove = Vector2.ClampMagnitude(move, 1f);
            _scriptedSprint = sprint;
            _scriptedJump = jump;
            _scriptedDive = dive;
            _scriptedLean = Mathf.Clamp(lean, -1f, 1f);
            if (crouchDown) _scriptedCrouchDown = true;
            if (proneDown) _scriptedProneDown = true;
            _scriptedAim = aim;
            _scriptedFire = fire;
        }

        public void ClearScriptedInput()
        {
            _hasScripted = false;
            _scriptedMove = Vector2.zero;
            _scriptedSprint = false;
            _scriptedJump = false;
            _scriptedDive = false;
            _scriptedLean = 0f;
            _scriptedCrouchDown = false;
            _scriptedProneDown = false;
            _scriptedAim = false;
            _scriptedFire = false;
        }

        public void ResetCorrectCount()
        {
            CorrectCount = 0;
        }

        private void HandleMapInfo(NetClient.MapInfo info)
        {
            _world?.SetTerrain(roomMapLoader != null && roomMapLoader.CurrentMap != null ? roomMapLoader.CurrentMap.Terrain : null);
            Physics.SyncTransforms();
        }

        private void HandleRoomReady(Room<IslandState> room)
        {
            if (!_spawnedFromServer)
            {
                SnapFromServerState();
            }
        }

        private void HandleStateUpdated(IslandState state, bool isFirstState)
        {
            if (!_spawnedFromServer)
            {
                SnapFromServerState();
            }
        }

        private void SnapFromServerState()
        {
            if (netClient == null || !netClient.TryGetMyServerPlayer(out PlayerState me))
            {
                return;
            }

            RefreshWorldTerrain();
            _spawnedFromServer = true;

            _state.Pos = new V3(me.x, me.y + LocalKinematics.FEET_OFFSET, me.z);
            _state.Spawn = _state.Pos;
            _state.Vx = 0;
            _state.Vy = 0;
            _state.Vz = 0;
            _state.Facing = me.rotY;
            _state.Grounded = false;
            _state.Slide = null;
            _state.Dive = null;
            _state.Vault = null;

            EnsureWorld().SetPosition(_state.Pos);
            _world.SetGroundedHint(false);

            float unityYawDeg = (float)(-me.rotY * Mathf.Rad2Deg);
            _fallbackYawDeg = unityYawDeg;
            if (lookController != null)
            {
                lookController.SetAngles(unityYawDeg, 0f, snap: true);
            }

            ApplyBodyTransform(_state.Pos, _state.Facing);
            Physics.SyncTransforms();
            Debug.Log($"[Player] spawned unity={FeetPosition} server=({me.x:F2},{me.y:F2},{me.z:F2})");
        }

        public void ApplyCorrection(CorrectMessage msg)
        {
            if (msg == null)
            {
                return;
            }

            RefreshWorldTerrain();
            _spawnedFromServer = true;
            CorrectCount++;

            _state.Pos = new V3(msg.x, msg.y + LocalKinematics.FEET_OFFSET, msg.z);
            _state.Spawn = _state.Pos;
            _state.Vx = 0;
            _state.Vy = 0;
            _state.Vz = 0;
            _state.Slide = null;
            _state.Dive = null;
            _state.Vault = null;

            _world?.SetPosition(_state.Pos);
            _world?.SetGroundedHint(false);
            ApplyBodyTransform(_state.Pos, _state.Facing);
            Physics.SyncTransforms();

            NetLog.Verbose($"[Player] correct #{CorrectCount} -> unity=({-msg.x:F2},{msg.y:F2},{msg.z:F2}) server=({msg.x:F2},{msg.y:F2},{msg.z:F2})");
        }

        private void HandleCorrected(CorrectMessage msg)
        {
            ApplyCorrection(msg);
        }

        private void Update()
        {
            RefreshWorldTerrain();

            if (_inVehicle)
            {
                _state.Vx = 0;
                _state.Vy = 0;
                _state.Vz = 0;
                _scriptedCrouchDown = false;
                _scriptedProneDown = false;
                ApplyVisualVisibility();
                _woundActions.Reset();
                IsDragged = false;
                return;
            }

            if (_input != null && _input.Player.CameraView.WasPressedThisFrame())
            {
                SetFirstPerson(!_firstPersonCam);
            }

            // Nếu đang nối mạng mà bản đồ của phòng (vd. solo chưa đổi sang war) chưa có Terrain, giữ nguyên tại chỗ spawn để tránh rơi tự do và bị correct.
            bool waitingForRoomMap = netClient != null && roomMapLoader != null && roomMapLoader.CurrentMap == null;
            if (waitingForRoomMap)
            {
                _state.Vx = 0;
                _state.Vy = 0;
                _state.Vz = 0;
                _scriptedCrouchDown = false;
                _scriptedProneDown = false;
                ApplyBodyTransform(_state.Pos, _state.Facing);
                return;
            }

            bool hurt = StepWounds(out PlayerState me);
            if (IsDragged)
            {
                StepDragged(me);
                return;
            }

            MoveInput input = BuildMoveInput();
            input.Wounds = Wounds;
            input.Dragging = _woundActions.Dragging;
            if (_woundActions.ClaimsKey) input.LeanRight = false;
            // Mất chân mà trúng thêm khi đang đi: ngã sấp (như bấm Z).
            if (hurt && !_state.Prone && WoundActRules.LostLegSide(Wounds) != 0 && (input.Forward != 0 || input.Strafe != 0)) input.ZKeyDown = true;
            bool wasGrounded = _state.Grounded;
            double prevVy = _state.Vy;
            EnsureWorld().SetPosition(_state.Pos);
            _world.WaterLevel = (float)input.WaterLevel;
            StepResult res = MovementStep.Step(_state, input, _world);
            if (!wasGrounded && _state.Grounded && prevVy < -2.0)
            {
                float bobK = GameSettings.GetEffectiveHeadBob(GameSettings.Current);
                _camDipVel -= Mathf.Min(3.2f, (float)(-prevVy) * 0.25f) * bobK;
            }

            ApplyBodyTransform(res.Next, _state.Facing);
            ApplyVisualVisibility();
            SubmitMove(res);
        }

        /// <summary>Đọc bit vết thương và chạy việc giữ E. Trả true nếu vừa trúng đạn.</summary>
        private bool StepWounds(out PlayerState me)
        {
            me = null;
            netClient?.TryGetMyServerPlayer(out me);
            bool alive = me != null && me.alive;
            Wounds = alive ? me.wounds : 0;
            IsDragged = alive && !string.IsNullOrEmpty(me.dragBy);
            bool hurt = alive && _woundHp >= 0 && _woundHp - me.hp >= WoundActions.HitHp;
            _woundHp = alive ? me.hp : -1;

            bool busy = _input != null && (_input.Player.Move.ReadValue<Vector2>().sqrMagnitude > 0.06f || _input.Player.Jump.IsPressed() || _input.Player.Fire.IsPressed());
            float yaw = lookController != null ? lookController.SmoothedYawDeg : _fallbackYawDeg;
            _woundActions.Tick(netClient, me, _aidAction, _dragAction,
                busy, hurt, Math.PI - yaw * Mathf.Deg2Rad, Time.deltaTime, Time.realtimeSinceStartupAsDouble);
            return hurt;
        }

        /// <summary>Bị kéo: nằm ngửa, đi theo vị trí server, vẫn nhìn và bắn được.</summary>
        private void StepDragged(PlayerState me)
        {
            var target = new V3(me.x, me.y + LocalKinematics.FEET_OFFSET, me.z);
            double k = 1.0 - Math.Exp(-Time.deltaTime * 12.0);
            _state.Pos = new V3(_state.Pos.X + (target.X - _state.Pos.X) * k, _state.Pos.Y + (target.Y - _state.Pos.Y) * k, _state.Pos.Z + (target.Z - _state.Pos.Z) * k);
            _state.Vx = _state.Vy = _state.Vz = 0;
            _state.Slide = null;
            _state.Dive = null;
            _state.Vault = null;
            _state.Crouching = false;
            _state.Sitting = false;
            _state.Prone = true;
            _state.Lean = 0;
            _state.Grounded = true;
            float yaw = lookController != null ? lookController.SmoothedYawDeg : _fallbackYawDeg;
            _state.Facing = Math.PI - yaw * Mathf.Deg2Rad + Math.PI;
            _scriptedCrouchDown = false;
            _scriptedProneDown = false;
            _currentAiming = ReadAimIntent();
            _currentHoldFire = ReadFireHeld();
            EnsureWorld().SetPosition(_state.Pos);
            ApplyBodyTransform(_state.Pos, _state.Facing);
            ApplyVisualVisibility();
            SubmitMove(new StepResult
            {
                Next = _state.Pos,
                Msg = new Core.Movement.MoveMessage
                {
                    X = _state.Pos.X, Y = _state.Pos.Y - LocalKinematics.FEET_OFFSET, Z = _state.Pos.Z, RotY = _state.Facing,
                    Prone = true, Aiming = IsAiming,
                },
            });
        }

        private void SubmitMove(StepResult res)
        {
            if (netClient != null && netClient.IsConnected)
            {
                float pitchDeg = lookController != null ? lookController.SmoothedPitchDeg : _fallbackPitchDeg;
                double aimPitch = Math.Clamp(-pitchDeg * Mathf.Deg2Rad, -2.0, 2.0);
                var sample = new MoveSample
                {
                    x = res.Msg.X,
                    y = res.Msg.Y,
                    z = res.Msg.Z,
                    rotY = res.Msg.RotY,
                    moving = res.Msg.Moving,
                    sitting = res.Msg.Sitting,
                    swimming = res.Msg.Swimming,
                    crouching = res.Msg.Crouching,
                    prone = res.Msg.Prone,
                    aiming = res.Msg.Aiming,
                    aimPitch = aimPitch,
                    lean = res.Msg.Lean,
                    gait = (byte)MoveProtocol.SanitizeGait(res.Msg.Gait, res.Msg.Prone),
                };
                netClient.SubmitLocalMove(in sample);
            }
        }

        private void LateUpdate()
        {
            if (_inVehicle)
            {
                return;
            }

            UpdateCameraTransform();
        }

        private MoveInput BuildMoveInput()
        {
            IslandState roomState = netClient?.Room?.State;
            PlayerState me = null;
            netClient?.TryGetMyServerPlayer(out me);

            Vector2 moveVec = _input != null ? _input.Player.Move.ReadValue<Vector2>() : Vector2.zero;
            if (_hasScripted)
            {
                moveVec += _scriptedMove;
            }

            int forward = moveVec.y > 0.25f ? 1 : (moveVec.y < -0.25f ? -1 : 0);
            int strafe = moveVec.x > 0.25f ? 1 : (moveVec.x < -0.25f ? -1 : 0);

            bool shift = (_input != null && _input.Player.Sprint.IsPressed()) || _scriptedSprint;
            bool space = (_input != null && _input.Player.Jump.IsPressed()) || _scriptedJump;
            bool diveKey = (_input != null && _input.Player.Dive.IsPressed()) || _scriptedDive;

            float leanAxis = _input != null ? _input.Player.Lean.ReadValue<float>() : 0f;
            if (_hasScripted && Mathf.Abs(_scriptedLean) > 0.01f)
            {
                leanAxis = _scriptedLean;
            }

            bool cDown = (_input != null && _input.Player.Crouch.WasPressedThisFrame()) || _scriptedCrouchDown;
            bool zDown = (_input != null && _input.Player.Prone.WasPressedThisFrame()) || _scriptedProneDown;
            _scriptedCrouchDown = false;
            _scriptedProneDown = false;

            bool aimHeld = (_input != null && _input.Player.Aim.IsPressed()) || _scriptedAim;
            if (GameSettings.Current.toggleAim && _input != null && _input.Player.Aim.WasPressedThisFrame())
            {
                _aimToggle = !_aimToggle;
            }
            _currentAiming = GameSettings.Current.toggleAim ? _aimToggle : aimHeld;
            bool aiming = _overrideAiming ?? _currentAiming;
            bool holdFire = (_input != null && _input.Player.Fire.IsPressed()) || _scriptedFire;
            _currentHoldFire = holdFire;

            bool battle = roomState != null ? roomState.mode == "battle" : defaultBattleMode;
            bool dead = battle && me != null && !me.alive;
            bool frozen = (roomState != null && roomState.paused) || (me != null && me.stun > 0) || dead;

            float rawYawDeg = lookController != null ? lookController.RawYawDeg : _fallbackYawDeg;
            float smoothYawDeg = lookController != null ? lookController.SmoothedYawDeg : _fallbackYawDeg;
            double lookYaw = Math.PI - rawYawDeg * Mathf.Deg2Rad;
            double viewYaw = Math.PI - smoothYawDeg * Mathf.Deg2Rad;

            double strength = 3.0;
            if (me?.stats != null && me.stats.TryGetValue("strength", out byte sVal))
            {
                strength = sVal;
            }

            _groundDrag = StepGroundDrag(_groundDrag, _inVehicle ? 0f : GroundDragTarget, Time.deltaTime);

            double waterLevel = roomMapLoader != null && roomMapLoader.CurrentMap?.Meta != null
                ? roomMapLoader.CurrentMap.Meta.seaLevel
                : offlineWaterLevel;

            return new MoveInput
            {
                RawDt = Time.deltaTime,
                NowMs = Time.realtimeSinceStartupAsDouble * 1000.0,
                Forward = forward,
                Strafe = strafe,
                Shift = shift,
                Space = space,
                DiveKey = diveKey,
                LeanLeft = leanAxis < -0.5f,
                LeanRight = leanAxis > 0.5f,
                CKeyDown = cDown,
                ZKeyDown = zDown,
                Frozen = frozen,
                Dead = dead,
                Battle = battle,
                Dizzy = me != null ? me.dizzy : 0.0,
                Tied = me != null && me.tied,
                CampX = roomState != null ? roomState.campX : 0.0,
                CampZ = roomState != null ? roomState.campZ : 0.0,
                Aiming = aiming,
                HoldFire = holdFire,
                GunSpeed = _gunSpeed,
                GearBoost = me?.gear != null && me.gear.boost > 0,
                GearJugg = me?.gear != null && me.gear.jugg,
                Overweight = me != null && me.overweight,
                Strength = strength,
                Stamina = me != null && me.stamina > 0 ? me.stamina : 100.0,
                Breath = me != null ? me.breath : 100.0,
                WaterLevel = waterLevel,
                GroundDrag = _groundDrag,
                LookYaw = lookYaw,
                ViewYaw = viewYaw,
                FirstPersonCam = _firstPersonCam,
                AimYaw = _aimAtMs > -9000.0 ? _aimYaw : viewYaw,
                AimAtMs = _aimAtMs,
            };
        }

        /// <summary>Đuổi độ lầy hiện tại tới đích trong ~<see cref="GroundDragBlend"/> s (tuyến tính).</summary>
        public static float StepGroundDrag(float current, float target, float dt) =>
            Mathf.MoveTowards(current, Mathf.Clamp01(target), dt / GroundDragBlend);

        private void ApplyBodyTransform(V3 centerWeb, double facingRad)
        {
            Vector3 feet = new Vector3(
                (float)-centerWeb.X,
                (float)(centerWeb.Y - LocalKinematics.FEET_OFFSET),
                (float)centerWeb.Z);
            transform.SetPositionAndRotation(feet, NetClient.WebToUnityRotation(facingRad));
        }

        private void UpdateCameraTransform()
        {
            if (followCamera == null)
            {
                return;
            }

            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            Vector3 feet = FeetPosition;

            float yawDeg = lookController != null ? lookController.SmoothedYawDeg : _fallbackYawDeg;
            float pitchDeg = lookController != null ? lookController.SmoothedPitchDeg : _fallbackPitchDeg;
            Quaternion yawRot = Quaternion.Euler(0f, yawDeg, 0f);
            Vector3 right = yawRot * Vector3.right;
            Vector3 forward = yawRot * Vector3.forward;

            double leanAbs = Math.Min(Math.Abs(_state.Lean), _state.LeanRoom);
            float leanNow = (float)(Math.Sign(_state.Lean) * leanAbs * leanAbs * (3.0 - 2.0 * leanAbs));

            // Nhún camera khi đi bộ / đáp đất / nghiêng khi chạy ngang, tôn trọng GameSettings.GetEffectiveHeadBob.
            // TS: apps/client/src/game/LocalPlayer.tsx dòng 1030–1057
            StepHeadBob(dt, right, out float bobX, out float bobY);

            if (EffectiveFirstPerson)
            {
                bool sliding = _state.Slide != null;
                float eyeWant = _state.Sitting || sliding ? EyeHeightSit
                    : _state.Swimming ? EyeHeightSwim
                    : _state.Prone ? EyeHeightProne
                    : _state.Crouching ? (float)LocalKinematics.EYE_HEIGHT_CROUCH
                    : (float)LocalKinematics.EYE_HEIGHT;

                float eyeSpeed = (_state.Prone || eyeWant > _eyeHeight) ? 5f : 9f;
                _eyeHeight += (eyeWant - _eyeHeight) * Mathf.Min(1f, dt * eyeSpeed);
                _eyeForward += ((_state.Prone && !IsDragged ? EyeForwardProne : 0f) - _eyeForward) * Mathf.Min(1f, dt * 5f);

                float eyeY = feet.y + _eyeHeight - Mathf.Abs(leanNow) * LeanDrop + _camDip + bobY;
                Vector3 camPos = new Vector3(feet.x, eyeY, feet.z) + right * (leanNow * LeanSide + bobX) + forward * _eyeForward;
                Quaternion camRot = Quaternion.Euler(pitchDeg, yawDeg, (_camRoll - leanNow * LeanRollRad) * Mathf.Rad2Deg);
                followCamera.SetPositionAndRotation(camPos, camRot);
            }
            else
            {
                bool sliding = _state.Slide != null;
                float standCam = _state.Prone ? CamHeightProne
                    : _state.Crouching ? CamHeightCrouch
                    : CamHeightStand;
                float camTargetH = _state.Sitting || sliding ? CamHeightSit : standCam;
                _camHeight += (camTargetH - _camHeight) * Mathf.Min(1f, dt * (_state.Prone ? 4f : 6f));

                bool aiming = _overrideAiming ?? (_input != null && _input.Player.Aim.IsPressed());
                float wantDist = aiming ? ThirdPersonAimDist : ThirdPersonDist;
                _camDist += (wantDist - _camDist) * Mathf.Min(1f, dt * 6f);

                Vector3 target = feet + Vector3.up * (_camHeight + _camDip * 0.6f + bobY * 0.35f) + right * ThirdPersonShoulder;
                Quaternion orbit = Quaternion.Euler(pitchDeg, yawDeg, 0f);
                Vector3 camOffset = orbit * new Vector3(0f, 0f, -_camDist);
                Vector3 camDir = camOffset.normalized;

                float clampedDist = _camDist;
                if (_world != null)
                {
                    V3 wTarget = UnityMovementWorld.UnityToWeb(target);
                    V3 wDir = UnityMovementWorld.UnityToWeb(camDir);
                    double hitDist = _world.RayDistance(wTarget, wDir, _camDist);
                    if (hitDist >= 0.0)
                    {
                        clampedDist = Mathf.Max(0.6f, (float)hitDist - 0.3f);
                    }
                }

                followCamera.position = target + camDir * clampedDist;
                followCamera.LookAt(target);
                followCamera.Rotate(0f, 0f, (_camRoll * 0.4f - leanNow * LeanRollRad * 0.5f) * Mathf.Rad2Deg);
            }
        }

        private void StepHeadBob(float dt, Vector3 right, out float bobX, out float bobY)
        {
            _camDipVel += (-90f * _camDip - 14f * _camDipVel) * dt;
            _camDip += _camDipVel * dt;

            float bobK = GameSettings.GetEffectiveHeadBob(GameSettings.Current) * (IsAiming ? 0.25f : 1f);
            float hSpeed = Mathf.Sqrt((float)(_state.Vx * _state.Vx + _state.Vz * _state.Vz));
            if (_state.Grounded && !_state.Swimming && hSpeed > 0.5f)
            {
                GaitMode mode = _state.Prone ? GaitMode.Prone : _state.Crouching ? GaitMode.Crouch : GaitMode.Stand;
                _stepPhase += dt * (float)Gait.PhaseRate(hSpeed, mode) * (1f - 0.1f * _groundDrag); // bùn: nhịp chậm hơn
            }

            float stepAmt = _state.Grounded && !_state.Swimming ? Mathf.Min(1f, hSpeed / 7f) : 0f;
            if (stepAmt < 0.05f)
            {
                float near = Mathf.Round(_stepPhase / Mathf.PI) * Mathf.PI;
                _stepPhase += (near - _stepPhase) * Mathf.Min(1f, dt * 10f);
                if (Mathf.Abs(near - _stepPhase) < 0.02f)
                {
                    _stepPhase = near + 0.001f;
                }
            }

            bobY = (Mathf.Abs(Mathf.Sin(_stepPhase)) - 0.5f) * 0.045f * stepAmt * bobK * (1f + 0.2f * _groundDrag); // bùn: nặng hơn
            bobX = Mathf.Cos(_stepPhase) * 0.025f * stepAmt * bobK;

            Vector3 velUnity = new Vector3((float)-_state.Vx, 0f, (float)_state.Vz);
            float side = Vector3.Dot(velUnity, right);
            _camRoll += (-side * 0.0045f * bobK - _camRoll) * Mathf.Min(1f, dt * 6f);
        }

        private void ApplyVisualVisibility()
        {
            if (visualRoot != null)
            {
                bool show = !EffectiveFirstPerson && !_inVehicle;
                if (visualRoot.activeSelf != show)
                {
                    visualRoot.SetActive(show);
                }
            }
        }

        // Domain reload trong Play (biên dịch lúc đang chạy) xoá trường không serialize mà không gọi lại Awake.
        private UnityMovementWorld EnsureWorld() => _world ??= new UnityMovementWorld(transform);

        private void RefreshWorldTerrain()
        {
            if (_world == null)
            {
                return;
            }

            Terrain mapTerrain = roomMapLoader != null && roomMapLoader.CurrentMap != null
                ? roomMapLoader.CurrentMap.Terrain
                : null;
            if (mapTerrain != null)
            {
                _world.SetTerrain(mapTerrain);
            }
        }
    }
}
