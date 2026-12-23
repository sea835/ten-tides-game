using System;
using System.Collections.Generic;
using TenTides.CameraSystem;
using TenTides.Core;
using TenTides.Core.Combat;
using TenTides.Core.Fire;
using TenTides.Core.Protocol;
using TenTides.Core.Vehicles;
using TenTides.Input;
using TenTides.Net;
using TenTides.Net.Schema;
using TenTides.Player;
using TenTides.Settings;
using UnityEngine;
using UnityEngine.InputSystem;
using TenTides.Localization;

namespace TenTides.VehiclesView
{
    public struct VehicleControlInput
    {
        public float Throttle;
        public float Steer;
        public float WheelDelta;
        public bool FirePressed;
        public bool FireHeld;
        public bool ZoomHeld;
        public bool ZoomPressed;
        public bool EnterExitPressed;
        public int SeatRequest; // -1: none, 0..4: seat index
        public bool Typing;
    }

    /// <summary>
    /// Điều khiển xe mặt đất, xe tăng, thuyền và ụ súng khi người chơi ngồi ghế lái hoặc ghế súng:
    /// dự đoán di chuyển bằng VehicleDrive với ITerrain giải tích, xoay tháp/nòng bằng VehicleAim,
    /// gửi các gói message hợp lệ qua MessageValidator, điều khiển camera góc ba / góc ngắm và HUD xe.
    /// </summary>
    [DefaultExecutionOrder(40)]
    public sealed class VehicleController : MonoBehaviour
    {
        public const float MoveSendInterval = 1f / 15f;
        public const float AimSendInterval = 1f / 10f;
        private const float TankCamDist = 11f;
        private const float TankCamHeight = 3.1f;

        [Header("References")]
        [SerializeField] private NetClient netClient;
        [SerializeField] private PlayerMotor playerMotor;
        [SerializeField] private LookController lookController;
        [SerializeField] private VehicleWorld vehicleWorld;
        [SerializeField] private VehicleHudController hudController;
        [SerializeField] private Camera mainCamera;
        [SerializeField] private CameraDirector cameraDirector;

        private TenTidesInput _input;
        private bool _ownsInput;
        private readonly RaycastHit[] _rayHits = new RaycastHit[16];
        private readonly System.Text.StringBuilder _seatsSb = new System.Text.StringBuilder(128);
        private int _worldMask;

        // Trạng thái ngồi xe hiện tại
        private string _activeVid = "";
        private readonly VehicleImpactDetector _impactDetector = new VehicleImpactDetector();
        private string _activeKind = "";
        private int _activeSeat = -1;
        private bool _isGunner;
        private VehiclePose _pose;
        private double _speed;
        private double _turret;
        private double _pitch;
        private double _readyAtMs;
        private double _nextGunShotMs;
        private readonly MountGunFeel _mountFeel = new MountGunFeel(); // giật / nhiệt / tiếng / rung của đại liên gắn (MountGunFeel.cs)
        private bool _tankZoomToggle;
        private float _currentFov = 70f;

        private float _moveSendTimer;
        private string _lastMoveKey = "";
        private float _aimSendTimer;
        private string _lastAimKey = "";

        private string _impactKey = "";
        private (double X, double Y, double Z, double T) _mortarImpact;

        private bool _hasScriptedInput;
        private VehicleControlInput _scriptedInput;

        public bool IsInVehicle => !string.IsNullOrEmpty(_activeVid);
        public string ActiveVehicleId => _activeVid;
        public string ActiveKind => _activeKind;
        public int ActiveSeat => _activeSeat;
        public VehiclePose PredictedPose => _pose;
        public double PredictedSpeed => _speed;
        public double AimTurret => _turret;
        public double AimPitch => _pitch;

        /// <summary>Hữu ích cho test EditMode kiểm tra gói tin gửi lên server.</summary>
        public event Action<string, string> OnOutboundMessageValidated;

        private void Awake()
        {
            if (netClient == null) netClient = FindFirstObjectByType<NetClient>();
            if (playerMotor == null) playerMotor = FindFirstObjectByType<PlayerMotor>();
            if (lookController == null) lookController = playerMotor != null ? playerMotor.LookController : FindFirstObjectByType<LookController>();
            if (vehicleWorld == null) vehicleWorld = FindFirstObjectByType<VehicleWorld>();
            if (hudController == null) hudController = FindFirstObjectByType<VehicleHudController>();
            if (mainCamera == null) mainCamera = Camera.main;
            if (cameraDirector == null) cameraDirector = CameraDirector.ResolveInstance();

            int worldLayer = LayerMask.NameToLayer("World");
            _worldMask = (1 << 0) | (worldLayer >= 0 ? (1 << worldLayer) : 0);
            _currentFov = GameSettings.Current.fov;
        }

        private void OnEnable()
        {
            EnsureInput();
            _input.Vehicle.Enable();
            if (netClient != null)
            {
                netClient.OnCorrectReceived += HandleCorrect;
            }
        }

        private void OnDisable()
        {
            if (_ownsInput && _input != null)
            {
                _input.Vehicle.Disable();
            }
            if (netClient != null)
            {
                netClient.OnCorrectReceived -= HandleCorrect;
            }
            ExitLocalState();
        }

        private void OnDestroy()
        {
            _mountFeel.Dispose();
            if (_ownsInput && _input != null)
            {
                _input.Vehicle.Disable();
                _input.Player.Disable();
                if (Application.isPlaying) _input.Dispose();
                else DestroyImmediate(_input.asset);
                _input = null;
                _ownsInput = false;
            }
        }

        public void SetInput(TenTidesInput sharedInput)
        {
            if (sharedInput == null) return;
            if (_ownsInput && _input != null)
            {
                if (Application.isPlaying) _input.Dispose();
                else DestroyImmediate(_input.asset);
            }
            _input = sharedInput;
            _ownsInput = false;
            _input.Vehicle.Enable();
        }

        public void SetReferences(NetClient net, PlayerMotor motor, LookController look, VehicleWorld world, VehicleHudController hud = null, Camera cam = null)
        {
            netClient = net;
            playerMotor = motor;
            lookController = look;
            vehicleWorld = world;
            hudController = hud;
            mainCamera = cam;
        }

        public void SetScriptedInput(in VehicleControlInput input)
        {
            _hasScriptedInput = true;
            _scriptedInput = input;
        }

        public void ClearScriptedInput()
        {
            _hasScriptedInput = false;
            _scriptedInput = default;
        }

        /// <summary>
        /// Một bước lái xe thuần qua Core VehicleDrive + kiểm tra không đè lên xe khác.
        /// </summary>
        public static DriveStep StepDriveWithVehicleCheck(
            string kind,
            VehicleMap map,
            VehiclePose pose,
            double throttle,
            double steer,
            double speed,
            double dt,
            bool tracksIntact,
            string selfId,
            IReadOnlyDictionary<string, VehicleState> otherVehicles)
        {
            DriveStep step = VehicleDrive.VehicleStep(kind, map, pose, throttle, steer, speed, dt, tracksIntact);
            if (otherVehicles != null)
            {
                foreach (var kv in otherVehicles)
                {
                    if (kv.Key == selfId || kv.Value == null) continue;
                    if (VehicleAim.BlockedByVehicle(step.Pose.X, step.Pose.Z, pose.X, pose.Z, kv.Value.x, kv.Value.z))
                    {
                        return new DriveStep(pose, 0.0, true);
                    }
                }
            }
            return step;
        }

        private void Update()
        {
            IslandState state = netClient?.Room?.State;
            PlayerState me = null;
            bool hasMe = netClient != null && netClient.TryGetMyServerPlayer(out me) && me != null;

            if (state == null || !hasMe)
            {
                ExitLocalState();
                return;
            }

            VehicleControlInput input = ReadControlInput();
            StepFrame(state, netClient.MyPlayerId, me, input, Time.deltaTime, Time.realtimeSinceStartupAsDouble * 1000.0);
        }

        private void LateUpdate()
        {
            if (!IsInVehicle || mainCamera == null || vehicleWorld == null)
            {
                return;
            }

            UpdateCamera(Mathf.Min(Time.deltaTime, 0.05f), vehicleWorld.CurrentVehicleMap);
        }

        /// <summary>
        /// Thực thi một khung điều khiển xe từ state &amp; input (có thể gọi trực tiếp trong EditMode test).
        /// </summary>
        public void StepFrame(IslandState state, string myId, PlayerState me, in VehicleControlInput input, float rawDt, double nowMs)
        {
            float dt = Mathf.Min(rawDt > 0f ? rawDt : (1f / 60f), 0.05f);
            string vid = (me != null && me.alive && !string.IsNullOrEmpty(me.vehicle)) ? me.vehicle : "";
            VehicleState v = (!string.IsNullOrEmpty(vid) && state?.vehicles != null && state.vehicles.TryGetValue(vid, out VehicleState found)) ? found : null;

            if (v == null || v.hp <= 0 || !VehicleUtils.IsSupportedKind(v.kind))
            {
                ExitLocalState();
                string nearId = FindNearestEnterableVehicle(state, myId, me, out string nearKind, out int nearSeat);
                if (input.EnterExitPressed && !input.Typing && !string.IsNullOrEmpty(nearId))
                {
                    SendEnterVehicle();
                }

                hudController?.SetSnapshot(new VehicleHudSnapshot
                {
                    Active = false,
                    PromptText = !string.IsNullOrEmpty(nearId) ? $"[E / F] {VehicleUtils.EnterPrompt(nearKind, nearSeat)}" : "",
                });
                return;
            }

            string kind = VehicleUtils.NormalizeKind(v.kind);
            int seat = VehicleUtils.FindPlayerSeat(v, myId);
            if (seat < 0)
            {
                ExitLocalState();
                return;
            }

            if (playerMotor != null)
            {
                playerMotor.InVehicle = true;
            }

            // Vừa lên xe hoặc đổi sang xe khác: khởi tạo tư thế và góc nhìn.
            if (_activeVid != vid)
            {
                _activeVid = vid;
                _activeKind = kind;
                _impactDetector.Reset();
                _pose = new VehiclePose(v.x, v.y, v.z, v.rotY, kind);
                _speed = 0.0;
                _turret = v.turret;
                _pitch = kind == "mortar" ? VehicleAim.ClampElevation(v.pitch) : v.pitch;
                _readyAtMs = kind == "tank" ? nowMs + 1500.0 : 0.0;
                _nextGunShotMs = 0.0;
                _mountFeel.Reset();
                _tankZoomToggle = false;
                _moveSendTimer = 0f;
                _aimSendTimer = 0f;
                _lastMoveKey = "";
                _lastAimKey = "";
                _impactKey = "";

                if (lookController != null)
                {
                    double initYaw = kind == "tank" || VehicleUtils.IsEmplacement(kind) ? v.turret : v.rotY;
                    float initPitch = kind == "mortar" ? 0.45f : kind == "hmg_nest" ? 0.15f : 0.25f;
                    lookController.SetAngles((float)(-initYaw * Mathf.Rad2Deg), initPitch * Mathf.Rad2Deg, snap: true);
                }
            }

            _activeSeat = seat;
            _isGunner = kind == "tank" || VehicleGeometry.IsGunnerSeat(kind, seat);

            // Phím E/F: xuống xe.
            if (input.EnterExitPressed && !input.Typing)
            {
                SendExitVehicle();
            }

            // Phím 1–5: đổi ghế trên xe chở quân (jeep, boat, rhib).
            if (input.SeatRequest >= 0 && !input.Typing && kind != "tank" && !VehicleUtils.IsEmplacement(kind))
            {
                TrySendSeatMessage(input.SeatRequest);
            }

            VehicleMap map = vehicleWorld != null ? vehicleWorld.CurrentVehicleMap : VehicleUtils.BuildVehicleMap(null);
            double throttle = input.Typing ? 0.0 : Math.Clamp(input.Throttle, -1f, 1f);
            double steer = input.Typing ? 0.0 : Math.Clamp(input.Steer, -1f, 1f);

            // 1. Cập nhật tư thế xe (ghế 0 tự lái, ghế khác nội suy theo state server).
            if (!VehicleUtils.IsEmplacement(kind))
            {
                if (seat == 0)
                {
                    bool tracksIntact = kind != "tank" || v.tracks <= 0;
                    float speedBefore = (float)_speed;
                    DriveStep step = StepDriveWithVehicleCheck(kind, map, _pose, throttle, steer, _speed, dt, tracksIntact, vid, state.vehicles);
                    _pose = step.Pose;
                    _speed = step.Speed;

                    // Đâm vật cản: tia lửa, mảnh vỡ, rung camera nhẹ (chỉ hình ảnh, không đổi pose gửi server).
                    float impact = _impactDetector.Step(step.Blocked, speedBefore, (float)step.Speed, dt);
                    if (impact > 0f && vehicleWorld != null)
                    {
                        vehicleWorld.NotifyImpact(vid, impact, local: true, nowMs / 1000.0);
                    }
                }
                else
                {
                    double k = Math.Min(1.0, dt * 10.0);
                    double nx = _pose.X + (v.x - _pose.X) * k;
                    double ny = _pose.Y + (v.y - _pose.Y) * k;
                    double nz = _pose.Z + (v.z - _pose.Z) * k;
                    double nRot = _pose.RotY + VehicleAim.Wrap(v.rotY - _pose.RotY) * k;
                    double instSpd = dt > 1e-5f ? Math.Sqrt((nx - _pose.X) * (nx - _pose.X) + (nz - _pose.Z) * (nz - _pose.Z)) / dt : 0.0;
                    _speed += (instSpd - _speed) * Math.Min(1.0, dt * 4.0);
                    _pose = new VehiclePose(nx, ny, nz, nRot, kind);
                }
            }
            else
            {
                _pose = new VehiclePose(v.x, v.y, v.z, v.rotY, kind);
                _speed = 0.0;
            }

            bool zoomed = ResolveZoom(kind, _isGunner, input);
            double viewYaw = GetViewYawWeb();
            V3 aimPoint = ResolveAimPointWorld(_pose, viewYaw);

            // 2. Ngắm & bắn theo từng loại xe.
            bool hmgClamped = false;
            bool aimOnScreen = false;
            float aimScreenX = 0.5f;
            float aimScreenY = 0.5f;
            double mortarRange = 0.0;
            double mortarFlight = 0.0;
            double mortarBearing = 0.0;

            if (kind == "tank")
            {
                (_turret, _pitch) = VehicleAim.TankAimStep(_pose, _turret, _pitch, aimPoint, dt);
                double flat = JsMath.Hypot(aimPoint.X - _pose.X, aimPoint.Z - _pose.Z);
                V3 reachPt = VehicleAim.TankReachPoint(_pose, _turret, _pitch, flat);
                ProjectToScreen(reachPt, out aimOnScreen, out aimScreenX, out aimScreenY);

                if ((input.FirePressed || input.FireHeld) && !input.Typing && nowMs >= _readyAtMs && state.phase != "lobby")
                {
                    _readyAtMs = VehicleRules.NextReady(nowMs, TankSpec.Reload);
                    TrySendTankFire(_turret, _pitch);
                    if (vehicleWorld != null && vehicleWorld.TryGetEntry(vid, out VehicleWorld.VehicleEntry entry))
                    {
                        entry.RecoilKick = 1f;
                        Muzzle m = VehicleGeometry.CannonMuzzle(_pose, _turret, _pitch);
                        Vector3 muzzleU = NetClient.WebToUnityPosition(m.O.X, m.O.Y, m.O.Z);
                        VehicleAudioDriver.NotifyLocalCannon(muzzleU); // hook AUD-VEH
                        vehicleWorld.FxPool?.SpawnFlash(muzzleU, (float)(nowMs / 1000.0), 0.75f, 0.1f);
                        (cameraDirector ?? CameraDirector.ResolveInstance())?.EmitTankCannon(muzzleU, isLocalShooter: true);
                    }
                    if (lookController != null)
                    {
                        lookController.SetAngles(lookController.RawYawDeg, lookController.RawPitchDeg - 1.1f, snap: false);
                    }
                }

                SendMoveAtRate(vid, dt, _pose, _turret, _pitch, Math.Abs(_speed) > 0.3);
            }
            else if (kind == "mortar")
            {
                double elevIn = input.Typing ? 0.0 : -throttle; // W (throttle +1) hạ góc (bắn xa), S (throttle -1) nâng góc (bắn gần)
                _pitch = VehicleAim.MortarPitchStep(_pitch, elevIn, input.WheelDelta, dt);
                _turret = VehicleAim.Wrap(viewYaw + Math.PI);

                Muzzle mz = Mortar.MuzzleOf(_pose, _turret, _pitch);
                string key = FormattableString.Invariant($"{_turret:F3},{_pitch:F4}");
                if (key != _impactKey)
                {
                    _impactKey = key;
                    _mortarImpact = Mortar.Impact(map.World, mz.O, mz.D, MortarSpec.Velocity, 0.08);
                }

                mortarRange = JsMath.Hypot(_mortarImpact.X - mz.O.X, _mortarImpact.Z - mz.O.Z);
                mortarFlight = _mortarImpact.T;
                mortarBearing = VehicleAim.Bearing(_turret);

                if (vehicleWorld?.FxPool != null)
                {
                    Vector3 markPos = NetClient.WebToUnityPosition(_mortarImpact.X, Math.Max(0.0, _mortarImpact.Y) + 0.12, _mortarImpact.Z);
                    vehicleWorld.FxPool.SetMortarImpactMark(true, markPos);
                }

                if (input.FirePressed && !input.Typing && nowMs >= _readyAtMs && state.phase == "battle")
                {
                    _readyAtMs = VehicleRules.NextReady(nowMs, MortarSpec.Reload);
                    TrySendMortarFire(_turret, _pitch);
                    (cameraDirector ?? CameraDirector.ResolveInstance())?.EmitMortarFire(NetClient.WebToUnityPosition(mz.O.X, mz.O.Y, mz.O.Z), isLocalShooter: true);
                }

                SendAimAtRate(dt, _turret, _pitch);
            }
            else
            {
                if (seat == 0 && !VehicleUtils.IsEmplacement(kind))
                {
                    SendMoveAtRate(vid, dt, _pose, v.turret, Math.Clamp(v.pitch, -1.0, 1.0), Math.Abs(_speed) > 0.3);
                }

                if (_isGunner)
                {
                    Muzzle baseMuzzle = VehicleGeometry.MountMuzzle(kind, _pose, 0.0, 0.0);
                    if (kind == "hmg_nest")
                    {
                        (_turret, _pitch, hmgClamped) = VehicleAim.NestAimStep(_turret, _pitch, _pose.RotY, baseMuzzle.Pivot.X, baseMuzzle.Pivot.Y, baseMuzzle.Pivot.Z, aimPoint, dt);
                    }
                    else
                    {
                        double wantYaw = Math.Atan2(aimPoint.X - baseMuzzle.Pivot.X, aimPoint.Z - baseMuzzle.Pivot.Z);
                        double flat = JsMath.Hypot(aimPoint.X - baseMuzzle.Pivot.X, aimPoint.Z - baseMuzzle.Pivot.Z);
                        double wantPitch = Math.Clamp(Math.Atan2(aimPoint.Y - baseMuzzle.Pivot.Y, Math.Max(0.1, flat)), MountSpec.PitchDown, MountSpec.PitchUp);
                        double turn = 3.2 * dt;
                        _turret = VehicleAim.SlewAngle(_turret, wantYaw, turn);
                        _pitch = VehicleAim.SlewLinear(_pitch, wantPitch, turn);
                    }

                    Muzzle mz = VehicleGeometry.MountMuzzle(kind, _pose, _turret, _pitch);
                    double reach = Math.Max(8.0, JsMath.Hypot(aimPoint.X - mz.O.X, aimPoint.Y - mz.O.Y, aimPoint.Z - mz.O.Z));
                    V3 reachPt = new V3(mz.O.X + mz.D.X * reach, mz.O.Y + mz.D.Y * reach, mz.O.Z + mz.D.Z * reach);
                    ProjectToScreen(reachPt, out aimOnScreen, out aimScreenX, out aimScreenY);

                    SendAimAtRate(dt, _turret, _pitch);

                    _mountFeel.SyncServer(nowMs / 1000.0, v.heat, v.jam);
                    _mountFeel.Tick(nowMs / 1000.0, dt, lookController, aimOnScreen, aimScreenX, aimScreenY);
                    if ((input.FirePressed || input.FireHeld) && !input.Typing && nowMs >= _nextGunShotMs && state.phase == "battle")
                    {
                        if (!_mountFeel.State.CanFire)
                        {
                            _mountFeel.OnTriggerWhileLocked(input.FirePressed); // quá nhiệt: kẹt ~3 s, chỉ nghe cạch
                        }
                        else
                        {
                            double intervalMs = 60000.0 / MountSpec.HmgRpm;
                            _nextGunShotMs = Math.Max(_nextGunShotMs, nowMs) + intervalMs;
                            FireMountedHmg(state, myId, me.team ?? "", vid, mz, nowMs);
                        }
                    }
                }
            }

            if (kind != "mortar" && vehicleWorld?.FxPool != null)
            {
                vehicleWorld.FxPool.SetMortarImpactMark(false, Vector3.zero);
            }

            // 3. Đồng bộ lên VehicleWorld để không nội suy trễ cho xe mình đang lái.
            if (vehicleWorld != null)
            {
                vehicleWorld.SetLocalOverride(vid, _pose, _turret, _pitch, (float)_speed, _isGunner && kind != "tank", seat);
            }

            // 4. Cập nhật HUD xe.
            if (hudController != null)
            {
                VehicleSpecInfo spec = VehicleSpecs.Of(kind);
                double reloadFrac = kind == "tank"
                    ? VehicleAim.ReloadFraction(_readyAtMs, nowMs, TankSpec.Reload)
                    : kind == "mortar"
                        ? VehicleAim.ReloadFraction(_readyAtMs, nowMs, MortarSpec.Reload)
                        : 1.0;
                double relTurretDeg = VehicleAim.Wrap(_turret - _pose.RotY) * Mathf.Rad2Deg;

                hudController.SetSnapshot(new VehicleHudSnapshot
                {
                    Active = true,
                    Kind = kind,
                    SeatIndex = seat,
                    Hp = v.hp,
                    MaxHp = (float)spec.Hp,
                    SpeedMps = (float)_speed,
                    ReloadFraction = (float)reloadFrac,
                    TracksSeconds = v.tracks,
                    TurretRelativeDeg = (float)-relTurretDeg,
                    HasTurretIndicator = kind == "tank" || _isGunner,
                    IsGunner = _isGunner,
                    Zoomed = zoomed,
                    AimOnScreen = aimOnScreen,
                    AimScreenX = aimScreenX,
                    AimScreenY = aimScreenY,
                    HmgClamped = hmgClamped,
                    MortarElevDeg = (float)(_pitch * Mathf.Rad2Deg),
                    MortarBearingDeg = (float)mortarBearing,
                    MortarRangeMeters = (float)mortarRange,
                    MortarFlightSec = (float)mortarFlight,
                    SeatsSummary = BuildSeatsSummary(state, v, kind, seat),
                    HintText = BuildHintText(kind, seat, _isGunner),
                });
            }
        }

        private void FireMountedHmg(IslandState state, string myId, string myTeam, string selfVid, Muzzle mz, double nowMs)
        {
            // Tương tự Carriers.tsx fireMounted: dò vật cản thế giới (bỏ qua xe mình), rồi dò thân người địch.
            double maxRange = 600.0;
            // Giật + nhiệt + tản đạn (xe chạy thì toả rộng): hướng bắn thật lệch khỏi tâm một chút, server nhận đúng hướng này.
            MountShotResult shot = _mountFeel.BeginShot(nowMs / 1000.0, _speed, mz.D, out V3 spreadDir);
            mz = new Muzzle(mz.Pivot, mz.O, spreadDir);
            Vector3 uO = NetClient.WebToUnityPosition(mz.O.X, mz.O.Y, mz.O.Z);
            Vector3 uD = new Vector3((float)-mz.D.X, (float)mz.D.Y, (float)mz.D.Z).normalized;
            double tEnd = maxRange;

            Transform ownRoot = vehicleWorld != null && vehicleWorld.TryGetEntry(selfVid, out VehicleWorld.VehicleEntry entry) && entry.Visuals?.Root != null
                ? entry.Visuals.Root.transform
                : null;

            int count = Physics.RaycastNonAlloc(uO, uD, _rayHits, (float)maxRange, _worldMask, QueryTriggerInteraction.Ignore);
            float bestUnity = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                Collider col = _rayHits[i].collider;
                if (col == null) continue;
                if (ownRoot != null && (col.transform == ownRoot || col.transform.IsChildOf(ownRoot))) continue;
                if (playerMotor != null && (col.transform == playerMotor.transform || col.transform.IsChildOf(playerMotor.transform))) continue;
                if (_rayHits[i].distance < bestUnity)
                {
                    bestUnity = _rayHits[i].distance;
                }
            }
            if (!float.IsPositiveInfinity(bestUnity))
            {
                tEnd = bestUnity;
            }

            string hitTarget = "";
            string hitPart = VehicleGunMessage.HitsItem.PartValues.Body;
            if (state?.players != null)
            {
                foreach (var kv in state.players)
                {
                    PlayerState p = kv.Value;
                    if (kv.Key == myId || p == null || !p.alive) continue;
                    if (!string.IsNullOrEmpty(myTeam) && p.team == myTeam) continue;

                    var pose = new BodyPose
                    {
                        X = p.x,
                        Y = p.y,
                        Z = p.z,
                        RotY = p.rotY,
                        Crouch = p.crouching,
                        Prone = p.prone,
                        Lean = p.lean,
                    };
                    PersonRayHit? bh = HitBody.RayBody(mz.O, mz.D, pose);
                    if (bh.HasValue && bh.Value.T < tEnd)
                    {
                        tEnd = bh.Value.T;
                        hitTarget = kv.Key;
                        hitPart = bh.Value.Part == HitPart.Head
                            ? VehicleGunMessage.HitsItem.PartValues.Head
                            : VehicleGunMessage.HitsItem.PartValues.Body;
                    }
                }
            }

            var msg = new VehicleGunMessage
            {
                o = new[] { mz.O.X, mz.O.Y, mz.O.Z },
                d = new[] { mz.D.X, mz.D.Y, mz.D.Z },
                hits = string.IsNullOrEmpty(hitTarget)
                    ? Array.Empty<VehicleGunMessage.HitsItem>()
                    : new[]
                    {
                        new VehicleGunMessage.HitsItem
                        {
                            target = hitTarget,
                            part = hitPart,
                            d = Math.Clamp(tEnd, 0.0, 1000.0),
                            ray = 0,
                        }
                    },
            };

            if (ValidateAndSend(MessageNames.VehicleGun, msg, MessageValidator.Validate(msg), msg.ToWire()))
            {
                if (vehicleWorld != null && vehicleWorld.TryGetEntry(selfVid, out VehicleWorld.VehicleEntry ve))
                {
                    ve.RecoilKick = 1f;
                }
                if (vehicleWorld?.FxPool != null)
                {
                    float nowSec = (float)(nowMs / 1000.0);
                    vehicleWorld.FxPool.SpawnFlash(uO, nowSec, 0.5f, 0.06f);
                    if (shot.Tracer) vehicleWorld.FxPool.SpawnTracer(uO, uO + uD * (float)tEnd, 720f, 0.05f, nowSec); // vệt đạn mỗi vài viên
                }
                _mountFeel.OnShotSent(shot, _speed, uO, uD, lookController, cameraDirector ?? CameraDirector.ResolveInstance());
            }
        }

        private void UpdateCamera(float dt, VehicleMap map)
        {
            float yawDeg = lookController != null ? lookController.SmoothedYawDeg : (float)(-_pose.RotY * Mathf.Rad2Deg);
            float pitchDeg = lookController != null ? lookController.SmoothedPitchDeg : 14f;
            Quaternion orbit = Quaternion.Euler(pitchDeg, yawDeg, 0f);
            Vector3 lookDir = orbit * Vector3.forward;

            CameraDirector dir = cameraDirector ?? CameraDirector.ResolveInstance();
            bool hasDirector = dir != null;
            bool zoomed = ResolveZoom(_activeKind, _isGunner, ReadControlInput());
            Vector3 vehUnity = NetClient.WebToUnityPosition(_pose.X, _pose.Y, _pose.Z);
            Vector3 camPos;
            Vector3 target;
            Vector3 followPivot = vehUnity + Vector3.up * 2.4f;
            bool useDeoccluder = false;
            float deoccludeMinDist = 0.5f;

            if (_activeKind == "tank")
            {
                if (zoomed)
                {
                    camPos = vehUnity + Vector3.up * ((float)TankSpec.GunY + 0.55f);
                    target = camPos + lookDir * 10f;
                    followPivot = camPos;
                }
                else
                {
                    target = vehUnity + Vector3.up * TankCamHeight;
                    camPos = target - lookDir * TankCamDist;
                    followPivot = target;
                    useDeoccluder = true;
                    deoccludeMinDist = 0.6f;
                }
            }
            else if (_activeKind == "mortar")
            {
                if (zoomed)
                {
                    Vector3 impactU = NetClient.WebToUnityPosition(_mortarImpact.X, _mortarImpact.Y, _mortarImpact.Z);
                    target = impactU;
                    float rad = yawDeg * Mathf.Deg2Rad;
                    camPos = impactU + new Vector3(-Mathf.Sin(rad) * 22f, 48f, Mathf.Cos(rad) * 22f);
                    followPivot = impactU;
                }
                else
                {
                    V3 pivotW = Mortar.MuzzleOf(_pose, _turret, _pitch).Pivot;
                    target = NetClient.WebToUnityPosition(pivotW.X, pivotW.Y + 1.4, pivotW.Z);
                    float clampedPitch = Mathf.Clamp(pitchDeg, 14f, 72f);
                    Quaternion mortarOrbit = Quaternion.Euler(clampedPitch, yawDeg, 0f);
                    Vector3 mDir = mortarOrbit * Vector3.forward;
                    followPivot = target;
                    camPos = !hasDirector ? ClampCameraWall(target, -mDir, 7.5f) : target - mDir * 7.5f;
                    target = camPos + new Vector3(mDir.x, mDir.y * 0.6f, mDir.z) * 5f;
                    useDeoccluder = true;
                    deoccludeMinDist = 0.4f;
                }
            }
            else if (_isGunner)
            {
                V3 pivotW = VehicleGeometry.MountMuzzle(_activeKind, _pose, 0.0, 0.0).Pivot;
                float upOffset = _activeKind == "hmg_nest" ? 0.75f : 0.85f;
                target = NetClient.WebToUnityPosition(pivotW.X, pivotW.Y + upOffset, pivotW.Z);
                followPivot = target;
                float dist = zoomed ? 0.01f : (_activeKind == "hmg_nest" ? 3.2f : 3.6f);
                camPos = dist > 0.5f
                    ? (hasDirector ? target - lookDir * dist : ClampCameraWall(target, -lookDir, dist))
                    : target;
                target = camPos + lookDir * 10f;
                useDeoccluder = !zoomed && dist > 0.5f;
                deoccludeMinDist = 0.4f;
            }
            else
            {
                float targetH = VehicleUtils.IsBoat(_activeKind) ? 2.2f : 2.4f;
                float dist = _activeKind == "boat" ? 10.5f : _activeKind == "rhib" ? 9f : 8.5f;
                target = vehUnity + Vector3.up * targetH;
                followPivot = target;
                camPos = hasDirector ? target - lookDir * dist : ClampCameraWall(target, -lookDir, dist);
                useDeoccluder = true;
                deoccludeMinDist = 0.5f;
            }

            // Không cho camera chui dưới mặt đất/nước.
            double camWx = -camPos.x;
            double camWz = camPos.z;
            double floor = Math.Max(0.0, map.World.HeightAt(camWx, camWz)) + 0.55;
            if (camPos.y < floor)
            {
                camPos.y = (float)floor;
            }

            float zoomFactor = zoomed ? (_activeKind == "tank" ? 4f : _isGunner && _activeKind != "mortar" ? 2.2f : 1f) : 1f;
            if (lookController != null)
            {
                lookController.SetAimZoom(zoomFactor);
            }

            float baseFov = GameSettings.Current.fov;
            float wantFov = zoomFactor >= 3.9f
                ? (float)VehicleAim.ZoomFov(baseFov)
                : zoomFactor > 1f
                    ? 2f * Mathf.Atan(Mathf.Tan(baseFov * Mathf.Deg2Rad * 0.5f) / zoomFactor) * Mathf.Rad2Deg
                    : baseFov;

            _currentFov += (wantFov - _currentFov) * Mathf.Min(1f, dt * 14f);

            if (hasDirector)
            {
                dir.SetRig(CameraMode.Vehicle, new CameraRigPose
                {
                    Position = camPos,
                    LookAt = target,
                    FollowPivot = followPivot,
                    FovDeg = _currentFov,
                    ZoomFactor = zoomFactor,
                    Deocclude = useDeoccluder,
                    DeoccludeMinDistance = deoccludeMinDist,
                    DeoccludeLayerMask = _worldMask,
                });
            }
            else
            {
                mainCamera.transform.position = camPos;
                mainCamera.transform.LookAt(target);
                if (Mathf.Abs(mainCamera.fieldOfView - _currentFov) > 0.01f)
                {
                    mainCamera.fieldOfView = _currentFov;
                }
            }
        }

        private Vector3 ClampCameraWall(Vector3 origin, Vector3 backDir, float maxDist)
        {
            Transform ownRoot = vehicleWorld != null && vehicleWorld.TryGetEntry(_activeVid, out VehicleWorld.VehicleEntry entry) && entry.Visuals?.Root != null
                ? entry.Visuals.Root.transform
                : null;

            int count = Physics.RaycastNonAlloc(origin, backDir.normalized, _rayHits, maxDist, _worldMask, QueryTriggerInteraction.Ignore);
            float best = maxDist;
            for (int i = 0; i < count; i++)
            {
                Collider col = _rayHits[i].collider;
                if (col == null) continue;
                if (ownRoot != null && (col.transform == ownRoot || col.transform.IsChildOf(ownRoot))) continue;
                if (playerMotor != null && (col.transform == playerMotor.transform || col.transform.IsChildOf(playerMotor.transform))) continue;
                if (_rayHits[i].distance < best)
                {
                    best = _rayHits[i].distance;
                }
            }
            float d = best < maxDist ? Mathf.Max(0.25f, best - 0.3f) : maxDist;
            return origin + backDir.normalized * d;
        }

        private V3 ResolveAimPointWorld(VehiclePose pose, double viewYaw)
        {
            if (mainCamera != null)
            {
                Vector3 camPos = mainCamera.transform.position;
                Vector3 camDir = mainCamera.transform.forward;
                Transform ownRoot = vehicleWorld != null && vehicleWorld.TryGetEntry(_activeVid, out VehicleWorld.VehicleEntry entry) && entry.Visuals?.Root != null
                    ? entry.Visuals.Root.transform
                    : null;

                int count = Physics.RaycastNonAlloc(camPos, camDir, _rayHits, 600f, _worldMask, QueryTriggerInteraction.Ignore);
                float best = 400f;
                for (int i = 0; i < count; i++)
                {
                    Collider col = _rayHits[i].collider;
                    if (col == null) continue;
                    if (ownRoot != null && (col.transform == ownRoot || col.transform.IsChildOf(ownRoot))) continue;
                    if (_rayHits[i].distance < best)
                    {
                        best = _rayHits[i].distance;
                    }
                }
                Vector3 hitU = camPos + camDir * best;
                return new V3(-hitU.x, hitU.y, hitU.z);
            }

            // Fallback không có Camera (ví dụ test EditMode): nhắm 200 m theo hướng viewYaw.
            double yaw = VehicleAim.Wrap(viewYaw + Math.PI);
            return new V3(pose.X + Math.Sin(yaw) * 200.0, pose.Y + TankSpec.GunY, pose.Z + Math.Cos(yaw) * 200.0);
        }

        private void ProjectToScreen(V3 worldWeb, out bool onScreen, out float x01, out float y01)
        {
            if (mainCamera == null)
            {
                onScreen = true;
                x01 = 0.5f;
                y01 = 0.5f;
                return;
            }
            Vector3 uPos = NetClient.WebToUnityPosition(worldWeb.X, worldWeb.Y, worldWeb.Z);
            Vector3 vp = mainCamera.WorldToViewportPoint(uPos);
            onScreen = vp.z > 0f;
            x01 = vp.x;
            y01 = 1f - vp.y;
        }

        private bool ResolveZoom(string kind, bool isGunner, in VehicleControlInput input)
        {
            if (kind == "tank")
            {
                if (input.ZoomPressed && GameSettings.Current.toggleAim)
                {
                    _tankZoomToggle = !_tankZoomToggle;
                }
                return GameSettings.Current.toggleAim ? _tankZoomToggle : input.ZoomHeld;
            }
            return isGunner && input.ZoomHeld;
        }

        private double GetViewYawWeb()
        {
            float yawDeg = lookController != null ? lookController.SmoothedYawDeg : (float)(-_pose.RotY * Mathf.Rad2Deg);
            return Math.PI - yawDeg * Mathf.Deg2Rad;
        }

        private string FindNearestEnterableVehicle(IslandState state, string myId, PlayerState me, out string outKind, out int outSeat)
        {
            outKind = "";
            outSeat = 0;
            if (state?.vehicles == null || me == null || !me.alive || state.phase == "lobby")
            {
                return "";
            }

            string bestId = "";
            double bestDist = double.PositiveInfinity;
            bool solo = state.battleMode == "solo";
            string myTeam = me.team ?? "";

            foreach (var kv in state.vehicles)
            {
                VehicleState v = kv.Value;
                if (v == null || v.hp <= 0 || !VehicleUtils.IsSupportedKind(v.kind)) continue;

                string kind = VehicleUtils.NormalizeKind(v.kind);
                VehicleSpecInfo spec = VehicleSpecs.Of(kind);
                double d = JsMath.Hypot(v.x - me.x, v.z - me.z);
                if (d > bestDist || d > spec.Enter || Math.Abs(v.y - me.y) > 4.0) continue;

                int chosenSeat = 0;
                if (kind == "tank")
                {
                    bool hasDriver = !string.IsNullOrEmpty(v.driver);
                    bool driverBotSameTeam = false;
                    if (hasDriver && state.players != null && state.players.TryGetValue(v.driver, out PlayerState drv) && drv != null)
                    {
                        driverBotSameTeam = drv.bot && !string.IsNullOrEmpty(myTeam) && drv.team == myTeam;
                    }
                    if (!VehicleRules.TankBoardable(hasDriver, driverBotSameTeam, v.team ?? "", myTeam, solo))
                    {
                        continue;
                    }
                }
                else
                {
                    int freeSeat = VehicleRules.FreeSeat(spec.Seats, k => !string.IsNullOrEmpty(VehicleUtils.GetOccupant(v, k)));
                    int crewCount = 0;
                    bool allSameTeam = true;
                    for (int k = 0; k < spec.Seats; k++)
                    {
                        string occ = VehicleUtils.GetOccupant(v, k);
                        if (string.IsNullOrEmpty(occ)) continue;
                        crewCount++;
                        if (state.players == null || !state.players.TryGetValue(occ, out PlayerState op) || op == null || op.team != myTeam)
                        {
                            allSameTeam = false;
                        }
                    }
                    if (!VehicleRules.SeatedBoardable(freeSeat, crewCount, allSameTeam, solo, myTeam, v.team ?? ""))
                    {
                        continue;
                    }
                    chosenSeat = freeSeat;
                }

                bestDist = d;
                bestId = kv.Key;
                outKind = kind;
                outSeat = chosenSeat;
            }

            return bestId;
        }

        private string BuildSeatsSummary(IslandState state, VehicleState v, string kind, int mySeat)
        {
            if (kind == "tank" || VehicleUtils.IsEmplacement(kind)) return "";
            string[] names = VehicleUtils.SeatNames(kind);
            _seatsSb.Clear();
            for (int i = 0; i < names.Length; i++)
            {
                if (i > 0) _seatsSb.Append("  |  ");
                string pid = VehicleUtils.GetOccupant(v, i);
                string who = "";
                if (!string.IsNullOrEmpty(pid) && state?.players != null && state.players.TryGetValue(pid, out PlayerState p) && p != null)
                {
                    who = p.name;
                }
                if (i == mySeat) _seatsSb.Append('*');
                _seatsSb.Append('[').Append(i + 1).Append("] ").Append(names[i]);
                if (!string.IsNullOrEmpty(who)) _seatsSb.Append(" (").Append(who).Append(')');
            }
            return _seatsSb.ToString();
        }

        private static string BuildHintText(string kind, int seat, bool isGunner)
        {
            switch (kind)
            {
                case "tank":
                    return Loc.Tr("W/S tiến lùi · A/D bẻ lái · Chuột xoay tháp · Chuột trái bắn · Chuột phải/Q ngắm · E/F xuống xe");
                case "mortar":
                    return Loc.Tr("Chuột xoay hướng · W/S hoặc cuộn chuột chỉnh góc ngẩng · Chuột trái bắn · Chuột phải nhìn điểm rơi · E/F rời vị trí");
                case "hmg_nest":
                    return Loc.Tr("Chuột xoay súng (120°) · Chuột trái bắn · Chuột phải ngắm · E/F rời vị trí");
                default:
                    if (seat == 0)
                    {
                        return Loc.Tr("W/S ga phanh · A/D bẻ lái · 1-5 đổi ghế · E/F xuống xe");
                    }
                    return isGunner
                        ? Loc.Tr("Chuột xoay đại liên · Chuột trái bắn · Chuột phải ngắm · 1-5 đổi ghế · E/F xuống xe")
                        : Loc.Tr("1-5 đổi ghế · E/F xuống xe");
            }
        }

        public void SendEnterVehicle()
        {
            OnOutboundMessageValidated?.Invoke(MessageNames.VehicleEnter, "");
            if (netClient != null && netClient.IsConnected)
            {
                _ = netClient.Room.Send(MessageNames.VehicleEnter);
            }
        }

        public void SendExitVehicle()
        {
            OnOutboundMessageValidated?.Invoke(MessageNames.VehicleExit, "");
            if (netClient != null && netClient.IsConnected)
            {
                _ = netClient.Room.Send(MessageNames.VehicleExit);
            }
        }

        public bool TrySendSeatMessage(int seatIndex)
        {
            var msg = new VehicleSeatMessage { seat = seatIndex };
            string err = MessageValidator.Validate(msg);
            return ValidateAndSend(MessageNames.VehicleSeat, msg, err, msg.ToWire());
        }

        public bool TrySendTankFire(double turret, double pitch)
        {
            var msg = new TankFireMessage
            {
                turret = turret,
                pitch = Math.Clamp(pitch, -1.0, 1.0),
            };
            string err = MessageValidator.Validate(msg);
            return ValidateAndSend(MessageNames.TankFire, msg, err, msg.ToWire());
        }

        public bool TrySendMortarFire(double turret, double elev)
        {
            var msg = new MortarFireMessage
            {
                turret = turret,
                elev = Math.Clamp(elev, 0.0, 1.6),
            };
            string err = MessageValidator.Validate(msg);
            return ValidateAndSend(MessageNames.MortarFire, msg, err, msg.ToWire());
        }

        public bool TrySendVehicleMove(in VehiclePose pose, double turret, double pitch, bool moving)
        {
            var msg = new VehicleMoveMessage
            {
                x = pose.X,
                y = pose.Y,
                z = pose.Z,
                rotY = pose.RotY,
                turret = turret,
                pitch = Math.Clamp(pitch, -1.0, 1.0),
                moving = moving,
            };
            string err = MessageValidator.Validate(msg);
            return ValidateAndSend(MessageNames.VehicleMove, msg, err, msg.ToWire());
        }

        public bool TrySendVehicleAim(double turret, double pitch)
        {
            var msg = new VehicleAimMessage
            {
                turret = turret,
                pitch = Math.Clamp(pitch, -1.0, 1.6),
            };
            string err = MessageValidator.Validate(msg);
            return ValidateAndSend(MessageNames.VehicleAim, msg, err, msg.ToWire());
        }

        private void SendMoveAtRate(string vid, float dt, in VehiclePose pose, double turret, double pitch, bool moving)
        {
            _moveSendTimer += dt;
            if (_moveSendTimer < MoveSendInterval) return;
            _moveSendTimer -= MoveSendInterval;

            string key = FormattableString.Invariant($"{vid}:{pose.X:F2},{pose.Z:F2},{pose.RotY:F3},{turret:F3},{pitch:F3},{moving}");
            if (key == _lastMoveKey) return;
            _lastMoveKey = key;
            TrySendVehicleMove(in pose, turret, pitch, moving);
        }

        private void SendAimAtRate(float dt, double turret, double pitch)
        {
            _aimSendTimer += dt;
            if (_aimSendTimer < AimSendInterval) return;
            _aimSendTimer -= AimSendInterval;

            string key = FormattableString.Invariant($"{turret:F2},{pitch:F3}");
            if (key == _lastAimKey) return;
            _lastAimKey = key;
            TrySendVehicleAim(turret, pitch);
        }

        private bool ValidateAndSend(string msgName, object _, string validationErr, Dictionary<string, object> wire)
        {
            if (validationErr != null)
            {
                Debug.LogError($"[Vehicle] Invalid '{msgName}' message blocked: {validationErr}");
                return false;
            }

            OnOutboundMessageValidated?.Invoke(msgName, wire != null ? msgName : "");
            if (netClient != null && netClient.IsConnected)
            {
                _ = netClient.Room.Send(msgName, wire);
            }
            return true;
        }

        public VehicleControlInput ReadControlInput()
        {
            if (_hasScriptedInput)
            {
                return _scriptedInput;
            }

            EnsureInput();
            TenTidesInput.VehicleActions va = _input.Vehicle;
            Vector2 drive = va.Drive.ReadValue<Vector2>();
            float scrollY = va.MortarWheel.ReadValue<float>();
            float wheelNotches = Mathf.Abs(scrollY) > 0.01f ? -Mathf.Sign(scrollY) : 0f;

            int seatReq = -1;
            if (va.Seat1.WasPressedThisFrame()) seatReq = 0;
            else if (va.Seat2.WasPressedThisFrame()) seatReq = 1;
            else if (va.Seat3.WasPressedThisFrame()) seatReq = 2;
            else if (va.Seat4.WasPressedThisFrame()) seatReq = 3;
            else if (va.Seat5.WasPressedThisFrame()) seatReq = 4;

            return new VehicleControlInput
            {
                Throttle = drive.y,
                Steer = drive.x,
                WheelDelta = wheelNotches,
                FirePressed = va.Fire.WasPressedThisFrame(),
                FireHeld = va.Fire.IsPressed(),
                ZoomHeld = va.Zoom.IsPressed(),
                ZoomPressed = va.Zoom.WasPressedThisFrame(),
                EnterExitPressed = va.EnterExit.WasPressedThisFrame(),
                SeatRequest = seatReq,
                Typing = false,
            };
        }

        private void HandleCorrect(Net.CorrectMessage msg)
        {
            if (msg == null || string.IsNullOrEmpty(_activeVid) || _activeSeat != 0 || VehicleUtils.IsEmplacement(_activeKind))
            {
                return;
            }

            _pose = new VehiclePose(msg.x, msg.y, msg.z, _pose.RotY, _activeKind);
            _speed = 0.0;
        }

        private void ExitLocalState()
        {
            bool wasInVehicle = !string.IsNullOrEmpty(_activeVid);
            _activeVid = "";
            _activeKind = "";
            _activeSeat = -1;
            _isGunner = false;
            _speed = 0.0;
            _tankZoomToggle = false;

            if (playerMotor != null)
            {
                playerMotor.InVehicle = false;
            }

            (cameraDirector ?? CameraDirector.ResolveInstance())?.ClearMode(CameraMode.Vehicle);

            if (wasInVehicle)
            {
                _mountFeel.Reset();
                vehicleWorld?.ClearLocalOverride();
                vehicleWorld?.FxPool?.SetMortarImpactMark(false, Vector3.zero);
                if (lookController != null)
                {
                    lookController.SetAimZoom(1f);
                }
                if (cameraDirector == null && mainCamera != null)
                {
                    mainCamera.fieldOfView = GameSettings.Current.fov;
                }
            }

            hudController?.SetSnapshot(default);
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
