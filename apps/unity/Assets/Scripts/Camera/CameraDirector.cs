using System;
using TenTides.Core.Protocol;
using TenTides.Core.Water;
using TenTides.Net;
using TenTides.Settings;
using Unity.Cinemachine;
using UnityEngine;

namespace TenTides.CameraSystem
{
    /// <summary>
    /// Điều phối hệ thống camera Cinemachine 3 trong trận:
    /// giữ nguyên camera góc nhìn thứ nhất/ba của lính qua SoldierProxyCamera,
    /// chuyển mượt 0.25–0.4 s (blend) sang/về xe, trực thăng, tàu, killcam, spectator,
    /// bật CinemachineDeoccluder chống xuyên tường và phát Cinemachine Impulse khi nổ, bắn pháo, trúng đạn.
    /// </summary>
    [DefaultExecutionOrder(68)]
    public sealed partial class CameraDirector : MonoBehaviour
    {
        public const int InactivePriority = 0;
        public const int SoldierPriority = 10;
        public const int ActiveRigPriority = 20;

        public static CameraDirector Instance { get; private set; }

        [Header("Scene References")]
        [SerializeField] private Camera mainCamera;
        [SerializeField] private CinemachineBrain brain;
        [SerializeField] private NetClient netClient;
        [SerializeField] private Transform rigsRoot;

        [Header("Blend")]
        [SerializeField, Range(0.25f, 0.40f)] private float blendDurationSec = CameraSelectionLogic.DefaultBlendDurationSec;

        [Header("Virtual Cameras")]
        [SerializeField] private CinemachineCamera soldierCamera;
        [SerializeField] private CinemachineCamera vehicleCamera;
        [SerializeField] private CinemachineCamera heliCamera;
        [SerializeField] private CinemachineCamera navalCamera;
        [SerializeField] private CinemachineCamera killcamCamera;
        [SerializeField] private CinemachineCamera spectatorCamera;

        [Header("Rig Targets")]
        [SerializeField] private Transform vehiclePivotTarget;
        [SerializeField] private Transform vehicleLookTarget;
        [SerializeField] private Transform heliPivotTarget;
        [SerializeField] private Transform heliLookTarget;
        [SerializeField] private Transform navalPivotTarget;
        [SerializeField] private Transform navalLookTarget;
        [SerializeField] private Transform spectatorPivotTarget;
        [SerializeField] private Transform spectatorLookTarget;
        [SerializeField] private Transform killcamPivotTarget;
        [SerializeField] private Transform killcamLookTarget;

        [Header("Deoccluders")]
        [SerializeField] private CinemachineDeoccluder vehicleDeoccluder;
        [SerializeField] private CinemachineDeoccluder heliDeoccluder;
        [SerializeField] private CinemachineDeoccluder spectatorDeoccluder;
        [SerializeField] private CinemachineDeoccluder killcamDeoccluder;

        [Header("Impulse Sources")]
        [SerializeField] private CinemachineImpulseSource explosionImpulseSource;
        [SerializeField] private CinemachineImpulseSource cannonImpulseSource;
        [SerializeField] private CinemachineImpulseSource hurtImpulseSource;

        private readonly bool[] _activeModes = new bool[6];
        private readonly CameraRigPose[] _poses = new CameraRigPose[6];
        private readonly CinemachineImpulseListener[] _listeners = new CinemachineImpulseListener[6];

        private NoiseSettings _impulseNoise;
        private CameraMode _currentMode = CameraMode.Soldier;
        private float _currentZoomFactor = 1f;
        private int _defaultWorldMask;
        private bool _runtimeActive;

        public CameraMode CurrentMode => _currentMode;
        public CinemachineBrain Brain => brain;
        public Camera MainCamera => mainCamera;
        public float BlendDurationSec => blendDurationSec;
        public int ImpulseCount { get; private set; }

        public CinemachineCamera GetVirtualCamera(CameraMode mode)
        {
            return mode switch
            {
                CameraMode.Vehicle => vehicleCamera,
                CameraMode.Heli => heliCamera,
                CameraMode.Naval => navalCamera,
                CameraMode.Killcam => killcamCamera,
                CameraMode.Spectator => spectatorCamera,
                _ => soldierCamera,
            };
        }

        public static CameraDirector ResolveInstance()
        {
            if (Instance != null) return Instance;
            Instance = FindFirstObjectByType<CameraDirector>();
            return Instance;
        }

        private void Awake()
        {
            if (Instance == null || Instance == this)
            {
                Instance = this;
            }

            int worldLayer = LayerMask.NameToLayer("World");
            _defaultWorldMask = (1 << 0) | (worldLayer >= 0 ? (1 << worldLayer) : 0);

            EnsureSetup(activateForRuntime: Application.isPlaying);
        }

        private void OnEnable()
        {
            WaterEvents.Hit += HandleWaterHit;
            if (Instance == null)
            {
                Instance = this;
            }

            if (netClient == null)
            {
                netClient = FindFirstObjectByType<NetClient>();
            }

            if (netClient != null)
            {
                netClient.OnBoomReceived += HandleBoom;
                netClient.OnHurtReceived += HandleHurt;
                netClient.OnMortarFxReceived += HandleMortarFx;
            }

            GameSettings.Changed += HandleSettingsChanged;
            RefreshImpulseListeners(GameSettings.Current);
        }

        private void OnDisable()
        {
            WaterEvents.Hit -= HandleWaterHit;
            if (netClient != null)
            {
                netClient.OnBoomReceived -= HandleBoom;
                netClient.OnHurtReceived -= HandleHurt;
                netClient.OnMortarFxReceived -= HandleMortarFx;
            }

            GameSettings.Changed -= HandleSettingsChanged;
            FeelDisable(); // gun-feel: CameraDirector.Feel.cs
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }

            if (_impulseNoise != null)
            {
                if (Application.isPlaying) Destroy(_impulseNoise);
                else DestroyImmediate(_impulseNoise);
                _impulseNoise = null;
            }
        }

        /// <summary>
        /// Khởi tạo hoặc đồng bộ toàn bộ CinemachineBrain, 6 CinemachineCamera, Deoccluder và ImpulseSource.
        /// Có thể gọi trong Editor khi dựng scene P2_Battle hoặc trong EditMode test.
        /// </summary>
        public void EnsureSetup(bool activateForRuntime)
        {
            if (mainCamera == null)
            {
                mainCamera = Camera.main;
            }
            if (netClient == null)
            {
                netClient = FindFirstObjectByType<NetClient>();
            }

            if (_defaultWorldMask == 0)
            {
                int worldLayer = LayerMask.NameToLayer("World");
                _defaultWorldMask = (1 << 0) | (worldLayer >= 0 ? (1 << worldLayer) : 0);
            }

            if (mainCamera != null && brain == null)
            {
                brain = mainCamera.GetComponent<CinemachineBrain>();
                if (brain == null)
                {
                    brain = mainCamera.gameObject.AddComponent<CinemachineBrain>();
                }
            }

            if (brain != null)
            {
                brain.UpdateMethod = CinemachineBrain.UpdateMethods.ManualUpdate;
                brain.BlendUpdateMethod = CinemachineBrain.BrainUpdateMethods.LateUpdate;
                brain.DefaultBlend = new CinemachineBlendDefinition(
                    CinemachineBlendDefinition.Styles.EaseInOut,
                    Mathf.Clamp(blendDurationSec, CameraSelectionLogic.MinVehicleBlendSec, CameraSelectionLogic.MaxVehicleBlendSec));
            }

            if (rigsRoot == null)
            {
                Transform existing = transform.Find("Rigs");
                if (existing != null)
                {
                    rigsRoot = existing;
                }
                else
                {
                    var go = new GameObject("Rigs");
                    go.transform.SetParent(transform, false);
                    rigsRoot = go.transform;
                }
            }

            EnsureVirtualCamera(ref soldierCamera, "CM_SoldierProxy", SoldierPriority, withDeoccluder: false, ref vehiclePivotTarget, needPivot: false, ref vehicleLookTarget, needLook: false, out _);
            EnsureVirtualCamera(ref vehicleCamera, "CM_Vehicle", InactivePriority, withDeoccluder: true, ref vehiclePivotTarget, needPivot: true, ref vehicleLookTarget, needLook: true, out vehicleDeoccluder);
            EnsureVirtualCamera(ref heliCamera, "CM_Heli", InactivePriority, withDeoccluder: true, ref heliPivotTarget, needPivot: true, ref heliLookTarget, needLook: true, out heliDeoccluder);
            EnsureVirtualCamera(ref navalCamera, "CM_Naval", InactivePriority, withDeoccluder: false, ref navalPivotTarget, needPivot: true, ref navalLookTarget, needLook: true, out _);
            // Killcam có chống xuyên: kẻ giết ngồi trong xe thì camera lùi ra sau/trên xe và bị kéo vào khi có tường, đồi chắn
            // (chỉ bật khi pose.Deocclude; killcam theo vai lính vẫn tắt như trước).
            EnsureVirtualCamera(ref killcamCamera, "CM_Killcam", InactivePriority, withDeoccluder: true, ref killcamPivotTarget, needPivot: true, ref killcamLookTarget, needLook: true, out killcamDeoccluder);
            EnsureVirtualCamera(ref spectatorCamera, "CM_Spectator", InactivePriority, withDeoccluder: true, ref spectatorPivotTarget, needPivot: true, ref spectatorLookTarget, needLook: true, out spectatorDeoccluder);

            EnsureImpulseSources();
            CacheListeners();

            _runtimeActive = activateForRuntime;
            SetVirtualCamerasEnabled(activateForRuntime);

            if (mainCamera != null && soldierCamera != null)
            {
                soldierCamera.transform.SetPositionAndRotation(mainCamera.transform.position, mainCamera.transform.rotation);
                soldierCamera.Lens.FieldOfView = mainCamera.fieldOfView;
                soldierCamera.Lens.NearClipPlane = mainCamera.nearClipPlane;
                soldierCamera.Lens.FarClipPlane = mainCamera.farClipPlane;
            }
        }

        public void SetReferences(Camera cam, NetClient net)
        {
            mainCamera = cam;
            netClient = net;
            EnsureSetup(activateForRuntime: Application.isPlaying);
        }

        /// <summary>
        /// Đẩy tư thế camera mong muốn cho một chế độ (Vehicle, Heli, Naval, Killcam, Spectator) và đánh dấu chế độ đó đang hoạt động.
        /// </summary>
        public void SetRig(CameraMode mode, in CameraRigPose pose)
        {
            if (mode == CameraMode.Soldier)
            {
                return;
            }

            int idx = (int)mode;
            _activeModes[idx] = true;
            _poses[idx] = pose;
        }

        /// <summary>
        /// Xoá trạng thái hoạt động của một chế độ khi rời xe/tàu/trực thăng/killcam/spectator.
        /// </summary>
        public void ClearMode(CameraMode mode)
        {
            if (mode == CameraMode.Soldier)
            {
                return;
            }

            _activeModes[(int)mode] = false;
        }

        private void LateUpdate()
        {
            if (!_runtimeActive || mainCamera == null || brain == null)
            {
                return;
            }

            StepCameraDirector();
        }

        /// <summary>
        /// Cập nhật lựa chọn CinemachineCamera, đồng bộ rig và chạy CinemachineBrain.ManualUpdate().
        /// Tách riêng để EditMode test có thể kiểm tra chuyển đổi và blend trực tiếp.
        /// </summary>
        public void StepCameraDirector()
        {
            if (mainCamera == null || brain == null)
            {
                return;
            }

            // Đồng bộ SoldierProxyCamera với tư thế hiện tại của PlayerMotor + WeaponController
            // (trước khi ManualUpdate chạy, Main Camera đang giữ kết quả của PlayerMotor/WeaponController khi đi bộ).
            if (soldierCamera != null)
            {
                if (_currentMode == CameraMode.Soldier && !brain.IsBlending)
                {
                    soldierCamera.transform.SetPositionAndRotation(mainCamera.transform.position, mainCamera.transform.rotation);
                    soldierCamera.Lens.FieldOfView = mainCamera.fieldOfView;
                }
                else
                {
                    // Khi đang thoát xe về lính (frame đầu tiên hoặc đang blend), PlayerMotor.LateUpdate đã ghi tư thế lính vào mainCamera.
                    bool anyOtherActive = _activeModes[(int)CameraMode.Vehicle]
                        || _activeModes[(int)CameraMode.Heli]
                        || _activeModes[(int)CameraMode.Naval]
                        || _activeModes[(int)CameraMode.Killcam]
                        || _activeModes[(int)CameraMode.Spectator];
                    if (!anyOtherActive)
                    {
                        soldierCamera.transform.SetPositionAndRotation(mainCamera.transform.position, mainCamera.transform.rotation);
                        soldierCamera.Lens.FieldOfView = mainCamera.fieldOfView;
                    }
                }
                soldierCamera.Lens.NearClipPlane = mainCamera.nearClipPlane;
                soldierCamera.Lens.FarClipPlane = mainCamera.farClipPlane;
            }

            CameraMode nextMode = CameraSelectionLogic.SelectMode(
                _activeModes[(int)CameraMode.Killcam],
                _activeModes[(int)CameraMode.Spectator],
                _activeModes[(int)CameraMode.Heli],
                _activeModes[(int)CameraMode.Naval],
                _activeModes[(int)CameraMode.Vehicle]);

            if (nextMode != _currentMode)
            {
                Vector3 prevPos = GetVirtualCamera(_currentMode) != null
                    ? GetVirtualCamera(_currentMode).transform.position
                    : mainCamera.transform.position;
                Vector3 nextPos = nextMode == CameraMode.Soldier
                    ? (soldierCamera != null ? soldierCamera.transform.position : mainCamera.transform.position)
                    : _poses[(int)nextMode].Position;

                float dist = Vector3.Distance(prevPos, nextPos);
                float blendSec = CameraSelectionLogic.ResolveBlendDuration(_currentMode, nextMode, dist, blendDurationSec);
                brain.DefaultBlend = new CinemachineBlendDefinition(
                    blendSec > 0.001f ? CinemachineBlendDefinition.Styles.EaseInOut : CinemachineBlendDefinition.Styles.Cut,
                    blendSec);

                _currentMode = nextMode;
            }

            ApplyRigPose(CameraMode.Vehicle, vehicleCamera, vehiclePivotTarget, vehicleLookTarget, vehicleDeoccluder);
            ApplyRigPose(CameraMode.Heli, heliCamera, heliPivotTarget, heliLookTarget, heliDeoccluder);
            ApplyRigPose(CameraMode.Naval, navalCamera, navalPivotTarget, navalLookTarget, null);
            ApplyRigPose(CameraMode.Killcam, killcamCamera, killcamPivotTarget, killcamLookTarget, killcamDeoccluder);
            ApplyRigPose(CameraMode.Spectator, spectatorCamera, spectatorPivotTarget, spectatorLookTarget, spectatorDeoccluder);

            UpdatePriorities(_currentMode);

            _currentZoomFactor = _currentMode == CameraMode.Soldier
                ? 1f
                : Mathf.Max(1f, _poses[(int)_currentMode].ZoomFactor);
            RefreshImpulseListeners(GameSettings.Current);

            FeelStep(); // gun-feel: CameraDirector.Feel.cs
            brain.ManualUpdate();
        }

        private void ApplyRigPose(
            CameraMode mode,
            CinemachineCamera vcam,
            Transform pivotTarget,
            Transform lookTarget,
            CinemachineDeoccluder deoccluder)
        {
            if (vcam == null || !_activeModes[(int)mode])
            {
                if (deoccluder != null && deoccluder.AvoidObstacles.Enabled)
                {
                    deoccluder.AvoidObstacles.Enabled = false;
                }
                return;
            }

            ref readonly CameraRigPose pose = ref _poses[(int)mode];

            if (pivotTarget != null)
            {
                pivotTarget.position = pose.FollowPivot;
            }
            if (lookTarget != null)
            {
                lookTarget.position = pose.LookAt;
            }

            Vector3 forward = pose.LookAt - pose.Position;
            Quaternion rot = forward.sqrMagnitude > 1e-6f
                ? Quaternion.LookRotation(forward.normalized, Vector3.up)
                : vcam.transform.rotation;
            if (Mathf.Abs(pose.RollDeg) > 0.001f)
            {
                rot *= Quaternion.Euler(0f, 0f, pose.RollDeg);
            }

            vcam.transform.SetPositionAndRotation(pose.Position, rot);
            vcam.Lens.FieldOfView = pose.FovDeg > 1f ? pose.FovDeg : GameSettings.Current.fov;
            vcam.Lens.NearClipPlane = mainCamera != null ? mainCamera.nearClipPlane : 0.1f;
            vcam.Lens.FarClipPlane = mainCamera != null ? mainCamera.farClipPlane : 1500f;

            if (deoccluder != null)
            {
                deoccluder.AvoidObstacles.Enabled = pose.Deocclude;
                deoccluder.MinimumDistanceFromTarget = pose.DeoccludeMinDistance > 0.05f ? pose.DeoccludeMinDistance : 0.4f;
                deoccluder.CollideAgainst = pose.DeoccludeLayerMask != 0 ? pose.DeoccludeLayerMask : _defaultWorldMask;
            }
        }

        private void UpdatePriorities(CameraMode activeMode)
        {
            if (soldierCamera != null) soldierCamera.Priority.Value = SoldierPriority;
            if (vehicleCamera != null) vehicleCamera.Priority.Value = activeMode == CameraMode.Vehicle ? ActiveRigPriority : InactivePriority;
            if (heliCamera != null) heliCamera.Priority.Value = activeMode == CameraMode.Heli ? ActiveRigPriority : InactivePriority;
            if (navalCamera != null) navalCamera.Priority.Value = activeMode == CameraMode.Naval ? ActiveRigPriority : InactivePriority;
            if (killcamCamera != null) killcamCamera.Priority.Value = activeMode == CameraMode.Killcam ? ActiveRigPriority : InactivePriority;
            if (spectatorCamera != null) spectatorCamera.Priority.Value = activeMode == CameraMode.Spectator ? ActiveRigPriority : InactivePriority;
        }

        // ------------------------------------------------------------------ Cinemachine Impulse

        public void EmitExplosion(Vector3 worldPos, string kind)
        {
            float dist = GetDistanceToCamera(worldPos);
            float strength = CameraImpulseLogic.ComputeExplosionStrength(kind, dist, GameSettings.Current);
            if (strength <= 0f)
            {
                return;
            }

            EnsureImpulseSources();
            if (explosionImpulseSource != null)
            {
                explosionImpulseSource.GenerateImpulseAtPositionWithVelocity(worldPos, Vector3.down * strength);
                ImpulseCount++;
            }
        }

        public void EmitTankCannon(Vector3 worldPos, bool isLocalShooter)
        {
            float dist = GetDistanceToCamera(worldPos);
            float strength = CameraImpulseLogic.ComputeTankCannonStrength(dist, isLocalShooter, GameSettings.Current);
            if (strength <= 0f)
            {
                return;
            }

            EnsureImpulseSources();
            if (cannonImpulseSource != null)
            {
                cannonImpulseSource.GenerateImpulseAtPositionWithVelocity(worldPos, Vector3.down * strength);
                ImpulseCount++;
            }
        }

        public void EmitMortarFire(Vector3 worldPos, bool isLocalShooter)
        {
            float dist = GetDistanceToCamera(worldPos);
            float strength = CameraImpulseLogic.ComputeMortarFireStrength(dist, isLocalShooter, GameSettings.Current);
            if (strength <= 0f)
            {
                return;
            }

            EnsureImpulseSources();
            if (cannonImpulseSource != null)
            {
                cannonImpulseSource.GenerateImpulseAtPositionWithVelocity(worldPos, Vector3.down * strength);
                ImpulseCount++;
            }
        }

        public void EmitHurt(Vector3 hitOriginWorld, double damageAmount)
        {
            float strength = CameraImpulseLogic.ComputeHurtStrength(damageAmount, GameSettings.Current);
            if (strength <= 0f)
            {
                return;
            }

            EnsureImpulseSources();
            if (hurtImpulseSource != null)
            {
                Vector3 camPos = mainCamera != null ? mainCamera.transform.position : transform.position;
                hurtImpulseSource.GenerateImpulseAtPositionWithVelocity(camPos, Vector3.down * strength);
                ImpulseCount++;
            }
        }

        public void EmitHeliImpact(Vector3 worldPos, double impactSpeed)
        {
            float strength = CameraImpulseLogic.ComputeHeliImpactStrength(impactSpeed, GameSettings.Current);
            if (strength <= 0f)
            {
                return;
            }

            EnsureImpulseSources();
            if (hurtImpulseSource != null)
            {
                hurtImpulseSource.GenerateImpulseAtPositionWithVelocity(worldPos, Vector3.down * strength);
                ImpulseCount++;
            }
        }

        private float GetDistanceToCamera(Vector3 worldPos)
        {
            if (mainCamera == null)
            {
                return 0f;
            }
            return Vector3.Distance(mainCamera.transform.position, worldPos);
        }

        /// <summary>Đang lặn thì sóng ép nước rung mạnh hơn rung nổ thường (cộng thêm một cú cỡ đạn pháo).</summary>
        private void HandleWaterHit(WaterHit h)
        {
            if (h.Kind == WaterHitKind.Blast && mainCamera != null && mainCamera.transform.position.y < WaterEvents.SurfaceY)
            {
                EmitExplosion(new Vector3(h.X, h.Y, h.Z), BoomMessage.KindValues.Shell);
            }
        }

        private void HandleBoom(BoomMessage msg)
        {
            if (msg == null) return;
            EmitExplosion(NetClient.WebToUnityPosition(msg.x, msg.y, msg.z), msg.kind);
        }

        private void HandleHurt(HurtMessage msg)
        {
            if (msg == null) return;
            EmitHurt(NetClient.WebToUnityPosition(msg.x, 0.0, msg.z), msg.amount);
        }

        private void HandleMortarFx(MortarFxMessage msg)
        {
            if (msg == null || msg.kind != MortarFxMessage.KindValues.Fire) return;
            EmitMortarFire(NetClient.WebToUnityPosition(msg.x, msg.y, msg.z), isLocalShooter: false);
        }

        private void HandleSettingsChanged(GameSettingsData data)
        {
            RefreshImpulseListeners(in data);
        }

        private void RefreshImpulseListeners(in GameSettingsData data)
        {
            float gain = CameraImpulseLogic.ComputeListenerGain(in data, _currentZoomFactor);
            for (int i = 0; i < _listeners.Length; i++)
            {
                if (_listeners[i] != null)
                {
                    _listeners[i].Gain = gain;
                }
            }
        }

        // ------------------------------------------------------------------ Setup Helpers

        private void EnsureVirtualCamera(
            ref CinemachineCamera camField,
            string goName,
            int priority,
            bool withDeoccluder,
            ref Transform pivotField,
            bool needPivot,
            ref Transform lookField,
            bool needLook,
            out CinemachineDeoccluder deoccluderOut)
        {
            if (camField == null)
            {
                Transform existing = rigsRoot.Find(goName);
                GameObject go = existing != null ? existing.gameObject : new GameObject(goName);
                if (existing == null) go.transform.SetParent(rigsRoot, false);
                camField = go.GetComponent<CinemachineCamera>() ?? go.AddComponent<CinemachineCamera>();
            }

            camField.Priority.Value = priority;
            camField.Lens.FieldOfView = GameSettings.Current.fov;
            camField.Lens.NearClipPlane = 0.1f;
            camField.Lens.FarClipPlane = 1500f;
            camField.Lens.ModeOverride = LensSettings.OverrideModes.None;

            if (needPivot && pivotField == null)
            {
                string pivotName = goName + "_Pivot";
                Transform existingPivot = rigsRoot.Find(pivotName);
                GameObject pGo = existingPivot != null ? existingPivot.gameObject : new GameObject(pivotName);
                if (existingPivot == null) pGo.transform.SetParent(rigsRoot, false);
                pivotField = pGo.transform;
            }

            if (needLook && lookField == null)
            {
                string lookName = goName + "_Look";
                Transform existingLook = rigsRoot.Find(lookName);
                GameObject lGo = existingLook != null ? existingLook.gameObject : new GameObject(lookName);
                if (existingLook == null) lGo.transform.SetParent(rigsRoot, false);
                lookField = lGo.transform;
            }

            if (needPivot)
            {
                camField.Target.TrackingTarget = pivotField;
            }
            if (needLook)
            {
                camField.Target.CustomLookAtTarget = true;
                camField.Target.LookAtTarget = lookField;
            }

            var listener = camField.GetComponent<CinemachineImpulseListener>()
                ?? camField.gameObject.AddComponent<CinemachineImpulseListener>();
            listener.ApplyAfter = CinemachineCore.Stage.Noise;
            listener.ChannelMask = 1;
            listener.Gain = 1f;
            listener.UseCameraSpace = true;
            listener.SignalCombinationMode = CinemachineImpulseListener.SignalCombinationModes.Additive;
            listener.ReactionSettings.m_SecondaryNoise = null;

            if (withDeoccluder)
            {
                deoccluderOut = camField.GetComponent<CinemachineDeoccluder>()
                    ?? camField.gameObject.AddComponent<CinemachineDeoccluder>();
                deoccluderOut.CollideAgainst = _defaultWorldMask;
                deoccluderOut.MinimumDistanceFromTarget = 0.4f;
                deoccluderOut.AvoidObstacles.Enabled = false;
                deoccluderOut.AvoidObstacles.CameraRadius = 0.25f;
                deoccluderOut.AvoidObstacles.Strategy = CinemachineDeoccluder.ObstacleAvoidance.ResolutionStrategy.PullCameraForward;
                deoccluderOut.AvoidObstacles.UseFollowTarget.Enabled = needPivot;
                deoccluderOut.AvoidObstacles.UseFollowTarget.YOffset = 0f;
                deoccluderOut.AvoidObstacles.Damping = 0.35f;
                deoccluderOut.AvoidObstacles.DampingWhenOccluded = 0.08f;
                deoccluderOut.AvoidObstacles.SmoothingTime = 0.05f;
            }
            else
            {
                deoccluderOut = null;
            }
        }

        private void EnsureImpulseSources()
        {
            if (_impulseNoise == null)
            {
                _impulseNoise = CreateProceduralShakeNoise();
            }

            Transform impRoot = transform.Find("ImpulseSources");
            if (impRoot == null)
            {
                var go = new GameObject("ImpulseSources");
                go.transform.SetParent(transform, false);
                impRoot = go.transform;
            }

            EnsureImpulseSource(ref explosionImpulseSource, impRoot, "Impulse_Explosion", 0.015f, 0.08f, 0.42f);
            EnsureImpulseSource(ref cannonImpulseSource, impRoot, "Impulse_Cannon", 0.01f, 0.04f, 0.24f);
            EnsureImpulseSource(ref hurtImpulseSource, impRoot, "Impulse_Hurt", 0.008f, 0.03f, 0.18f);
        }

        private void EnsureImpulseSource(
            ref CinemachineImpulseSource field,
            Transform parent,
            string name,
            float attack,
            float sustain,
            float decay)
        {
            if (field == null)
            {
                Transform existing = parent.Find(name);
                GameObject go = existing != null ? existing.gameObject : new GameObject(name);
                if (existing == null) go.transform.SetParent(parent, false);
                field = go.GetComponent<CinemachineImpulseSource>() ?? go.AddComponent<CinemachineImpulseSource>();
            }

            field.DefaultVelocity = Vector3.down;
            field.ImpulseDefinition = new CinemachineImpulseDefinition
            {
                ImpulseChannel = 1,
                ImpulseType = CinemachineImpulseDefinition.ImpulseTypes.Legacy,
                RawSignal = _impulseNoise,
                AmplitudeGain = 1f,
                FrequencyGain = 1f,
                RepeatMode = CinemachineImpulseDefinition.RepeatModes.Stretch,
                Randomize = true,
                ImpactRadius = 10000f,
                DissipationDistance = 10000f,
                PropagationSpeed = 10000f,
                DirectionMode = CinemachineImpulseManager.ImpulseEvent.DirectionModes.Fixed,
                TimeEnvelope = new CinemachineImpulseManager.EnvelopeDefinition
                {
                    AttackTime = attack,
                    SustainTime = sustain,
                    DecayTime = decay,
                    ScaleWithImpact = false,
                },
            };
        }

        private void CacheListeners()
        {
            _listeners[(int)CameraMode.Soldier] = soldierCamera != null ? soldierCamera.GetComponent<CinemachineImpulseListener>() : null;
            _listeners[(int)CameraMode.Vehicle] = vehicleCamera != null ? vehicleCamera.GetComponent<CinemachineImpulseListener>() : null;
            _listeners[(int)CameraMode.Heli] = heliCamera != null ? heliCamera.GetComponent<CinemachineImpulseListener>() : null;
            _listeners[(int)CameraMode.Naval] = navalCamera != null ? navalCamera.GetComponent<CinemachineImpulseListener>() : null;
            _listeners[(int)CameraMode.Killcam] = killcamCamera != null ? killcamCamera.GetComponent<CinemachineImpulseListener>() : null;
            _listeners[(int)CameraMode.Spectator] = spectatorCamera != null ? spectatorCamera.GetComponent<CinemachineImpulseListener>() : null;
        }

        private void SetVirtualCamerasEnabled(bool enabledState)
        {
            if (soldierCamera != null) soldierCamera.enabled = enabledState;
            if (vehicleCamera != null) vehicleCamera.enabled = enabledState;
            if (heliCamera != null) heliCamera.enabled = enabledState;
            if (navalCamera != null) navalCamera.enabled = enabledState;
            if (killcamCamera != null) killcamCamera.enabled = enabledState;
            if (spectatorCamera != null) spectatorCamera.enabled = enabledState;
        }

        private static NoiseSettings CreateProceduralShakeNoise()
        {
            var ns = ScriptableObject.CreateInstance<NoiseSettings>();
            ns.hideFlags = HideFlags.HideAndDontSave;
            ns.PositionNoise = new[]
            {
                new NoiseSettings.TransformNoiseParams
                {
                    X = new NoiseSettings.NoiseParams { Frequency = 29f, Amplitude = 0.16f },
                    Y = new NoiseSettings.NoiseParams { Frequency = 34f, Amplitude = 0.22f },
                    Z = new NoiseSettings.NoiseParams { Frequency = 24f, Amplitude = 0.10f },
                },
            };
            ns.OrientationNoise = new[]
            {
                new NoiseSettings.TransformNoiseParams
                {
                    X = new NoiseSettings.NoiseParams { Frequency = 26f, Amplitude = 3.2f },
                    Y = new NoiseSettings.NoiseParams { Frequency = 21f, Amplitude = 2.0f },
                    Z = new NoiseSettings.NoiseParams { Frequency = 31f, Amplitude = 4.6f },
                },
            };
            return ns;
        }
    }
}
