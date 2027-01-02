using System;
using System.Collections.Generic;
using TenTides.CameraSystem;
using TenTides.Core;
using TenTides.Core.Air;
using TenTides.Core.Combat;
using TenTides.Core.Fire;
using TenTides.Core.Protocol;
using TenTides.Core.Vehicles;
using TenTides.Input;
using TenTides.Localization;
using TenTides.Net;
using TenTides.Net.Schema;
using TenTides.Player;
using TenTides.Settings;
using UnityEngine;

namespace TenTides.AirView
{
    public struct HeliControlInput
    {
        public bool W, A, S, D, Q, E, Space, Shift, Ctrl, Alt;
        public bool FirePressed;
        public bool FireHeld;
        public bool ZoomHeld;
        public bool FlarePressed;
        public bool CameraTogglePressed;
        public bool EnterPressed;
        public bool ExitPressed;
        public int SeatRequest; // -1: none, 0..3
        public bool Typing;
    }

    /// <summary>
    /// Điều khiển trực thăng khi người chơi lái (ghế 0: dự đoán bằng Core HeliFlight, gửi vehicleMove 15 Hz,
    /// rocket mũi qua tankFire, pháo sáng qua heliFlare, camera góc ba/buồng lái) hoặc ngồi ghế súng cửa (ghế 1–2:
    /// vehicleAim + vehicleGun) hoặc ghế phụ (ghế 3). Dùng chung vehicleEnter/vehicleExit.
    /// </summary>
    [DefaultExecutionOrder(45)]
    public sealed class HeliController : MonoBehaviour
    {
        public const float MoveSendInterval = 1f / 15f;
        public const float AimSendInterval = 1f / 10f;
        private const float ChaseCamDist = 13f;

        [Header("References")]
        [SerializeField] private NetClient netClient;
        [SerializeField] private PlayerMotor playerMotor;
        [SerializeField] private LookController lookController;
        [SerializeField] private AirWorld airWorld;
        [SerializeField] private AirHudController hudController;
        [SerializeField] private Camera mainCamera;
        [SerializeField] private CameraDirector cameraDirector;

        private AirInput _input;
        private bool _ownsInput;
        private readonly RaycastHit[] _rayHits = new RaycastHit[16];
        private readonly System.Text.StringBuilder _seatsSb = new System.Text.StringBuilder(128);
        private int _worldMask;

        private string _activeVid = "";
        private int _activeSeat = -1;
        private bool _isGunner;
        private HeliPose _pose;
        private HeliMotion _motion;
        private double _impactAccum;
        private double _gunYaw;
        private double _gunPitch;
        private double _rocketYaw;
        private double _rocketPitch;
        private bool _cockpit;
        private double _nextRocketMs;
        private double _nextGunShotMs;
        // Cảm giác súng cửa (giật / nhiệt / tiếng / rung): MountGunState ở Core; bản đầy đủ cho xe ở Vehicles/MountGunFeel.cs.
        private readonly MountGunState _mount = new MountGunState();
        private readonly System.Random _mountRng = new System.Random();
        private double _mountPrevX, _mountPrevZ, _mountSpeed;
        private bool _mountDryClicked;
        private double _flareSentMs = -1e9;
        private float _currentFov = 70f;

        private float _moveSendTimer;
        private string _lastMoveKey = "";
        private float _aimSendTimer;
        private string _lastAimKey = "";

        private bool _hasScriptedInput;
        private HeliControlInput _scriptedInput;

        public bool IsInHeli => !string.IsNullOrEmpty(_activeVid);
        public string ActiveHeliId => _activeVid;
        public int ActiveSeat => _activeSeat;
        public HeliPose PredictedPose => _pose;
        public HeliMotion PredictedMotion => _motion;
        public double GunYaw => _gunYaw;
        public double GunPitch => _gunPitch;
        public bool IsCockpitCamera => _cockpit;

        public event Action<string, string> OnOutboundMessageValidated;

        private void Awake()
        {
            if (netClient == null) netClient = FindFirstObjectByType<NetClient>();
            if (playerMotor == null) playerMotor = FindFirstObjectByType<PlayerMotor>();
            if (lookController == null) lookController = playerMotor != null ? playerMotor.LookController : FindFirstObjectByType<LookController>();
            if (airWorld == null) airWorld = FindFirstObjectByType<AirWorld>();
            if (hudController == null) hudController = FindFirstObjectByType<AirHudController>();
            if (mainCamera == null) mainCamera = Camera.main;
            if (cameraDirector == null) cameraDirector = CameraDirector.ResolveInstance();

            int worldLayer = LayerMask.NameToLayer("World");
            _worldMask = (1 << 0) | (worldLayer >= 0 ? (1 << worldLayer) : 0);
            _currentFov = GameSettings.Current.fov;
        }

        private void OnEnable()
        {
            EnsureInput();
            _input.HeliMap.Enable();
            if (netClient != null)
            {
                netClient.OnCorrectReceived += HandleCorrect;
            }
        }

        private void OnDisable()
        {
            if (_ownsInput && _input != null)
            {
                _input.HeliMap.Disable();
            }
            if (netClient != null)
            {
                netClient.OnCorrectReceived -= HandleCorrect;
            }
            ExitLocalState();
        }

        private void OnDestroy()
        {
            if (_ownsInput && _input != null)
            {
                _input.Dispose();
                _input = null;
                _ownsInput = false;
            }
        }

        public void SetInput(AirInput sharedInput)
        {
            if (sharedInput == null) return;
            if (_ownsInput && _input != null)
            {
                _input.Dispose();
            }
            _input = sharedInput;
            _ownsInput = false;
            _input.HeliMap.Enable();
        }

        public void SetReferences(NetClient net, PlayerMotor motor, LookController look, AirWorld world, AirHudController hud = null, Camera cam = null)
        {
            netClient = net;
            playerMotor = motor;
            lookController = look;
            airWorld = world;
            hudController = hud;
            mainCamera = cam;
        }

        public void SetScriptedInput(in HeliControlInput input)
        {
            _hasScriptedInput = true;
            _scriptedInput = input;
        }

        public void ClearScriptedInput()
        {
            _hasScriptedInput = false;
            _scriptedInput = default;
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

            HeliControlInput input = ReadControlInput();
            StepFrame(state, netClient.MyPlayerId, me, in input, Time.deltaTime, Time.realtimeSinceStartupAsDouble * 1000.0);
        }

        private void LateUpdate()
        {
            if (!IsInHeli || mainCamera == null || airWorld == null) return;
            UpdateCamera(Mathf.Min(Time.deltaTime, 0.05f), airWorld.CurrentVehicleMap);
        }

        public void StepFrame(IslandState state, string myId, PlayerState me, in HeliControlInput input, float rawDt, double nowMs)
        {
            float dt = Mathf.Min(rawDt > 0f ? rawDt : (1f / 60f), 0.05f);
            string vid = (me != null && me.alive && !string.IsNullOrEmpty(me.vehicle)) ? me.vehicle : "";
            VehicleState v = (!string.IsNullOrEmpty(vid) && state?.vehicles != null && state.vehicles.TryGetValue(vid, out VehicleState found)) ? found : null;

            if (v == null || v.hp <= 0 || !AirUtils.IsHeliKind(v.kind))
            {
                ExitLocalState();
                int nearSeat = 0;
                string nearId = string.IsNullOrEmpty(vid) ? FindNearestEnterableHeli(state, me, out nearSeat) : "";
                if (input.EnterPressed && !input.Typing && !(playerMotor != null && playerMotor.WoundKeyBusy) && !string.IsNullOrEmpty(nearId))
                {
                    SendEnterVehicle();
                }

                hudController?.SetHeliSnapshot(new HeliHudSnapshot
                {
                    Active = false,
                    PromptText = !string.IsNullOrEmpty(nearId)
                        ? BoardPromptText(nearSeat)
                        : "",
                });
                return;
            }

            int seat = AirUtils.FindPlayerSeat(v, myId);
            if (seat < 0)
            {
                ExitLocalState();
                return;
            }

            if (playerMotor != null)
            {
                playerMotor.InVehicle = true;
            }

            if (_activeVid != vid)
            {
                _activeVid = vid;
                _pose = new HeliPose(v.x, v.y, v.z, v.rotY, v.tilt, v.roll);
                _motion = default;
                _impactAccum = 0.0;
                _gunYaw = v.turret;
                _gunPitch = v.pitch;
                _rocketYaw = v.rotY;
                _rocketPitch = 0.0;
                _cockpit = false;
                _nextRocketMs = 0.0;
                _nextGunShotMs = 0.0;
                _mount.Reset();
                _mountSpeed = 0.0;
                _moveSendTimer = 0f;
                _lastMoveKey = "";
                _aimSendTimer = 0f;
                _lastAimKey = "";

                if (lookController != null)
                {
                    lookController.SetAngles((float)(-v.rotY * Mathf.Rad2Deg), 0.18f * Mathf.Rad2Deg, snap: true);
                }
            }

            if (_activeSeat != seat && seat > 0)
            {
                _gunYaw = seat == 2 ? v.turret2 : v.turret;
                _gunPitch = seat == 2 ? v.pitch2 : v.pitch;
            }

            _activeSeat = seat;
            _isGunner = AirGeometry.IsHeliGunnerSeat(seat);

            if (input.ExitPressed && !input.Typing)
            {
                SendExitVehicle();
            }

            if (input.SeatRequest >= 0 && input.SeatRequest < AirGeometry.HeliSeats.Length && !input.Typing)
            {
                TrySendSeatMessage(input.SeatRequest);
            }

            if (input.CameraTogglePressed && !input.Typing && seat == 0)
            {
                _cockpit = !_cockpit;
            }

            if (input.FlarePressed && !input.Typing && seat == 0 && v.flares > 0 && nowMs - _flareSentMs >= HeliSpec.FlareCooldown * 1000.0)
            {
                _flareSentMs = nowMs;
                SendHeliFlare();
            }

            VehicleMap map = airWorld != null ? airWorld.CurrentVehicleMap : AirUtils.BuildVehicleMap(null);
            double viewYaw = GetViewYawWeb();

            if (seat == 0)
            {
                HeliKeys keys = input.Typing
                    ? default
                    : new HeliKeys(input.W, input.A, input.S, input.D, input.Q, input.E, input.Space, input.Shift, input.Ctrl, input.Alt);
                HeliInput hi = AirClient.ControlsFromKeys(keys, viewYaw, _pose.RotY);
                HeliStepResult step = HeliFlight.Step(map, _pose, _motion, hi, dt);
                _pose = step.Pose;
                _motion = step.Motion;
                _impactAccum = Math.Max(_impactAccum, step.Impact);
                if (step.Impact > 2.0)
                {
                    (cameraDirector ?? CameraDirector.ResolveInstance())?.EmitHeliImpact(
                        NetClient.WebToUnityPosition(_pose.X, _pose.Y, _pose.Z),
                        step.Impact);
                }
            }
            else
            {
                double k = Math.Min(1.0, dt * 10.0);
                _pose = new HeliPose(
                    _pose.X + (v.x - _pose.X) * k,
                    _pose.Y + (v.y - _pose.Y) * k,
                    _pose.Z + (v.z - _pose.Z) * k,
                    _pose.RotY + AirUtils.WrapAngle(v.rotY - _pose.RotY) * k,
                    _pose.Tilt + (v.tilt - _pose.Tilt) * k,
                    _pose.Roll + (v.roll - _pose.Roll) * k);
            }

            bool zoom = _isGunner && input.ZoomHeld;
            bool gunAimOn = false;
            float gunAimX = 0.5f;
            float gunAimY = 0.5f;
            bool rocketOn = false;
            float rocketX = 0.5f;
            float rocketY = 0.5f;

            if (_isGunner)
            {
                V3 aimPoint = ResolveAimPointWorld(_pose, viewYaw, 500f);
                V3 pivot = AirGeometry.HeliMountMuzzle(in _pose, 0.0, 0.0, seat).Pivot;
                double wantYaw = HeliWeapons.ClampDoor(seat, _pose.RotY, Math.Atan2(aimPoint.X - pivot.X, aimPoint.Z - pivot.Z));
                double wantPitch = Math.Clamp(
                    Math.Atan2(aimPoint.Y - pivot.Y, JsMath.Hypot(aimPoint.X - pivot.X, aimPoint.Z - pivot.Z)),
                    DoorSpec.PitchDown,
                    DoorSpec.PitchUp);
                double turn = 6.0 * dt;
                _gunYaw = HeliWeapons.ClampDoor(seat, _pose.RotY, _gunYaw + Math.Clamp(AirUtils.WrapAngle(wantYaw - _gunYaw), -turn, turn));
                _gunPitch += Math.Clamp(wantPitch - _gunPitch, -turn, turn);

                Muzzle mz = AirGeometry.HeliMountMuzzle(in _pose, _gunYaw, _gunPitch, seat);
                double reach = Math.Max(8.0, JsMath.Hypot(aimPoint.X - mz.O.X, aimPoint.Y - mz.O.Y, aimPoint.Z - mz.O.Z));
                V3 reachPt = new V3(mz.O.X + mz.D.X * reach, mz.O.Y + mz.D.Y * reach, mz.O.Z + mz.D.Z * reach);
                ProjectToScreen(reachPt, out gunAimOn, out gunAimX, out gunAimY);

                SendAimAtRate(dt, _gunYaw, _gunPitch);

                // Số nhiệt/kẹt của server (ghế 2 = súng cửa phải: heat2/jam2); client không tự khoá lệch server.
                if (_mount.SyncServer(nowMs / 1000.0, (seat == 2 ? v.heat2 : v.heat) / 100.0, seat == 2 ? v.jam2 : v.jam)) TenTides.Audio.AudioEngine.Instance?.PlayMountOverheat(null);
                TickDoorGunFeel(nowMs / 1000.0, dt, gunAimOn, gunAimX, gunAimY);
                if ((input.FirePressed || input.FireHeld) && !input.Typing && nowMs >= _nextGunShotMs && state.phase == "battle")
                {
                    if (!_mount.CanFire)
                    {
                        // Quá nhiệt: kẹt ~3 s, mỗi lần bấm cò chỉ nghe cạch.
                        if (input.FirePressed || !_mountDryClicked) TenTides.Audio.AudioEngine.Instance?.PlayMountDryClick();
                        _mountDryClicked = true;
                    }
                    else
                    {
                        _nextGunShotMs = Math.Max(_nextGunShotMs, nowMs) + 60000.0 / MountSpec.HmgRpm;
                        FireDoorGun(state, myId, me.team ?? "", vid, mz, nowMs);
                    }
                }
            }

            if (seat == 0)
            {
                V3 aimPoint = ResolveAimPointWorld(_pose, viewYaw, 900f);
                V3 m0 = HeliWeapons.Muzzle(_pose, 0).O;
                V3 m1 = HeliWeapons.Muzzle(_pose, 1).O;
                double ox = (m0.X + m1.X) * 0.5;
                double oy = (m0.Y + m1.Y) * 0.5;
                double oz = (m0.Z + m1.Z) * 0.5;
                var want = HeliWeapons.ClampRocketAim(_pose.RotY, Math.Atan2(aimPoint.X - ox, aimPoint.Z - oz), Math.Atan2(aimPoint.Y - oy, JsMath.Hypot(aimPoint.X - ox, aimPoint.Z - oz)));
                V3 lead = HeliWeapons.RocketLead(new V3(ox, oy, oz), aimPoint);
                var fire = HeliWeapons.ClampRocketAim(_pose.RotY, Math.Atan2(lead.X - ox, lead.Z - oz), Math.Atan2(lead.Y - oy, JsMath.Hypot(lead.X - ox, lead.Z - oz)));
                _rocketYaw = fire.Yaw;
                _rocketPitch = fire.Pitch;

                double reach = Math.Max(20.0, Math.Min(800.0, JsMath.Hypot(aimPoint.X - ox, aimPoint.Y - oy, aimPoint.Z - oz)));
                var r = HeliWeapons.Aim(_pose, 0, want.Yaw, want.Pitch);
                V3 reachPt = new V3(ox + r.D.X * reach, oy + r.D.Y * reach, oz + r.D.Z * reach);
                ProjectToScreen(reachPt, out rocketOn, out rocketX, out rocketY);

                if ((input.FirePressed || input.FireHeld) && !input.Typing && nowMs >= _nextRocketMs && v.rockets > 0 && state.phase == "battle")
                {
                    _nextRocketMs = nowMs + HeliSpec.RocketGap * 1000.0;
                    TrySendRocketFire(_rocketYaw, _rocketPitch);
                }

                SendMoveAtRate(vid, dt, in _pose, in _motion, v.turret, Math.Clamp(v.pitch, -1.0, 1.0));
            }

            if (airWorld != null)
            {
                bool hideSeat = (_cockpit && seat == 0) || seat != 0;
                airWorld.SetLocalOverride(vid, in _pose, _gunYaw, _gunPitch, seat, hideSeat);
            }

            if (hudController != null)
            {
                double alt = _pose.Y - HeliFlight.Ground(map, _pose.X, _pose.Z);
                double speed = seat == 0 ? JsMath.Hypot(_motion.Vx, _motion.Vz) : 0.0;
                double climb = seat == 0 ? _motion.Vy : 0.0;

                hudController.SetHeliSnapshot(new HeliHudSnapshot
                {
                    Active = true,
                    SeatIndex = seat,
                    Hp = v.hp,
                    MaxHp = (float)HeliSpec.Hp,
                    AltitudeMeters = (float)Math.Max(0.0, alt),
                    SpeedMps = (float)speed,
                    ClimbMps = (float)climb,
                    Rockets = v.rockets,
                    MaxRockets = HeliSpec.Rockets,
                    Flares = v.flares,
                    MaxFlares = HeliSpec.Flares,
                    FlareReady = nowMs - _flareSentMs > HeliSpec.FlareCooldown * 1000.0,
                    AlertLevel = v.alert,
                    IsGunner = _isGunner,
                    Zoomed = zoom,
                    Cockpit = _cockpit,
                    GunAimOnScreen = gunAimOn,
                    GunAimX = gunAimX,
                    GunAimY = gunAimY,
                    RocketAimOnScreen = rocketOn,
                    RocketAimX = rocketX,
                    RocketAimY = rocketY,
                    SeatsSummary = BuildSeatsSummary(state, v, seat),
                    HintText = BuildHintText(seat, _isGunner, _cockpit),
                });
            }
        }

        private void FireDoorGun(IslandState state, string myId, string myTeam, string selfVid, Muzzle mz, double nowMs)
        {
            double maxRange = 600.0;
            // Giật + nhiệt + tản đạn (heli bay nhanh thì toả rộng): server nhận đúng hướng đã lệch này.
            MountShotResult shot = _mount.Fire(nowMs / 1000.0, _mountRng.NextDouble(), _mountRng.NextDouble(), _mountSpeed);
            mz = new Muzzle(mz.Pivot, mz.O, MountGunState.Spread(mz.D, shot.SpreadRad, _mountRng.NextDouble(), _mountRng.NextDouble()));
            Vector3 uO = NetClient.WebToUnityPosition(mz.O.X, mz.O.Y, mz.O.Z);
            Vector3 uD = new Vector3((float)-mz.D.X, (float)mz.D.Y, (float)mz.D.Z).normalized;
            double tEnd = maxRange;

            Transform ownRoot = airWorld != null && airWorld.TryGetEntry(selfVid, out AirWorld.AirEntry entry) && entry.Visuals?.Root != null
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
                if (_rayHits[i].distance < bestUnity) bestUnity = _rayHits[i].distance;
            }
            if (!float.IsPositiveInfinity(bestUnity)) tEnd = bestUnity;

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
                        X = p.x, Y = p.y, Z = p.z, RotY = p.rotY,
                        Crouch = p.crouching, Prone = p.prone, Lean = p.lean,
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

            if (ValidateAndSend(MessageNames.VehicleGun, MessageValidator.Validate(msg), msg.ToWire()))
            {
                if (airWorld?.FxPool != null)
                {
                    float nowSec = (float)(nowMs / 1000.0);
                    airWorld.FxPool.SpawnFlash(uO, nowSec, 0.5f, 0.06f);
                    if (shot.Tracer) airWorld.FxPool.SpawnTracer(uO, uO + uD * (float)tEnd, 720f, 0.05f, nowSec); // vệt đạn mỗi vài viên
                }
                OnDoorGunSent(shot, uO);
            }
        }

        /// <summary>Mỗi khung khi ngồi ghế súng cửa: tốc độ heli (cho tản đạn), nguội / hết kẹt, hồi tâm, báo thanh nhiệt HUD.</summary>
        private void TickDoorGunFeel(double nowSec, float dt, bool aimOn, float aimX, float aimY)
        {
            if (dt > 1e-4f)
            {
                double inst = JsMath.Hypot(_pose.X - _mountPrevX, _pose.Z - _mountPrevZ) / dt;
                _mountSpeed += (Math.Min(inst, 80.0) - _mountSpeed) * Math.Min(1.0, dt * 5.0);
            }
            _mountPrevX = _pose.X;
            _mountPrevZ = _pose.Z;
            bool wasLocked = _mount.Locked;
            _mount.Tick(nowSec, dt, out double downDeg, out double yawDeg);
            if (lookController != null && (downDeg != 0 || yawDeg != 0))
            {
                lookController.SetAngles(lookController.RawYawDeg + (float)yawDeg, lookController.RawPitchDeg + (float)downDeg, snap: false);
            }
            if (wasLocked && !_mount.Locked) _mountDryClicked = false;
            MountHudBus.Set(Time.realtimeSinceStartupAsDouble, (float)_mount.Heat, _mount.Locked, aimOn, aimX, aimY);
            MountHudBus.ServerHeat = _mount.ServerDriven ? (float)_mount.Heat : -1f;
        }

        /// <summary>Gói súng cửa đã gửi: đẩy tâm lên, tiếng .50 (mình bắn không có tin shot về), rung camera nhẹ, xì hơi khi quá nhiệt.</summary>
        private void OnDoorGunSent(in MountShotResult shot, Vector3 muzzleUnity)
        {
            if (lookController != null)
            {
                lookController.SetAngles(lookController.RawYawDeg + (float)shot.KickYawDeg, lookController.RawPitchDeg - (float)shot.KickPitchDeg, snap: false);
            }
            TenTides.Audio.AudioEngine engine = TenTides.Audio.AudioEngine.Instance;
            engine?.PlayMountGunshot(null, true);
            if (shot.Overheated) engine?.PlayMountOverheat(null);
            (cameraDirector ?? CameraDirector.ResolveInstance())?.EmitMountFire(muzzleUnity, Mathf.Clamp01((float)(_mountSpeed / MountSpec.SpreadFullSpeed)), shot.Overheated);
        }

        private void UpdateCamera(float dt, VehicleMap map)
        {
            float yawDeg = lookController != null ? lookController.SmoothedYawDeg : (float)(-_pose.RotY * Mathf.Rad2Deg);
            float pitchDeg = lookController != null ? lookController.SmoothedPitchDeg : 10f;
            double viewYaw = Math.PI - yawDeg * Mathf.Deg2Rad;
            double viewPitch = pitchDeg * Mathf.Deg2Rad;

            bool zoom = _isGunner && ReadControlInput().ZoomHeld;
            Vector3 camPos;
            Vector3 target;
            Vector3 followPivot = NetClient.WebToUnityPosition(_pose.X, _pose.Y + 2.6, _pose.Z);
            bool useDeoccluder = false;

            if (_activeSeat == 0 && _cockpit)
            {
                V3 s0 = AirGeometry.HeliSeats[0];
                Vector3 uRoot = NetClient.WebToUnityPosition(_pose.X, _pose.Y, _pose.Z);
                Quaternion uRot = AirUtils.WebHeliRotation(_pose.RotY, _pose.Tilt, _pose.Roll);
                Vector3 localEye = AirUtils.WebToUnityLocal(s0.X, s0.Y + 0.85, s0.Z + 0.1);
                camPos = uRoot + uRot * localEye;
                Quaternion lookRot = Quaternion.Euler(pitchDeg, yawDeg, 0f);
                target = camPos + (lookRot * Vector3.forward) * 10f;
                followPivot = camPos;
            }
            else if (_isGunner)
            {
                V3 pivot = AirGeometry.HeliMountMuzzle(in _pose, 0.0, 0.0, _activeSeat).Pivot;
                V3 camTargetW = new V3(pivot.X, pivot.Y + 0.7, pivot.Z);
                followPivot = NetClient.WebToUnityPosition(camTargetW.X, camTargetW.Y, camTargetW.Z);
                float dist = zoom ? 0.01f : 3.2f;
                V3 camW = AirClient.ChaseCamera(map, camTargetW, viewYaw, viewPitch, dist);
                camPos = NetClient.WebToUnityPosition(camW.X, camW.Y, camW.Z);
                Quaternion lookRot = Quaternion.Euler(pitchDeg, yawDeg, 0f);
                target = camPos + (lookRot * Vector3.forward) * 10f;
                useDeoccluder = !zoom;
            }
            else
            {
                V3 camTargetW = new V3(_pose.X, _pose.Y + 2.4, _pose.Z);
                followPivot = NetClient.WebToUnityPosition(_pose.X, _pose.Y + 2.6, _pose.Z);
                V3 camW = AirClient.ChaseCamera(map, camTargetW, viewYaw, viewPitch, ChaseCamDist);
                camPos = NetClient.WebToUnityPosition(camW.X, camW.Y, camW.Z);
                Quaternion lookRot = Quaternion.Euler(pitchDeg, yawDeg, 0f);
                target = camPos + (lookRot * Vector3.forward) * 10f;
                useDeoccluder = true;
            }

            float zoomFactor = zoom ? 2.2f : 1f;
            if (lookController != null) lookController.SetAimZoom(zoomFactor);

            float baseFov = GameSettings.Current.fov;
            float wantFov = zoomFactor > 1f
                ? 2f * Mathf.Atan(Mathf.Tan(baseFov * Mathf.Deg2Rad * 0.5f) / zoomFactor) * Mathf.Rad2Deg
                : baseFov;
            _currentFov += (wantFov - _currentFov) * Mathf.Min(1f, dt * 14f);

            CameraDirector dir = cameraDirector ?? CameraDirector.ResolveInstance();
            if (dir != null)
            {
                dir.SetRig(CameraMode.Heli, new CameraRigPose
                {
                    Position = camPos,
                    LookAt = target,
                    FollowPivot = followPivot,
                    FovDeg = _currentFov,
                    ZoomFactor = zoomFactor,
                    Deocclude = useDeoccluder,
                    DeoccludeMinDistance = 0.6f,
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

        private V3 ResolveAimPointWorld(in HeliPose pose, double viewYaw, float defaultDist)
        {
            if (mainCamera != null)
            {
                Vector3 camPos = mainCamera.transform.position;
                Vector3 camDir = mainCamera.transform.forward;
                Transform ownRoot = airWorld != null && airWorld.TryGetEntry(_activeVid, out AirWorld.AirEntry entry) && entry.Visuals?.Root != null
                    ? entry.Visuals.Root.transform
                    : null;

                int count = Physics.RaycastNonAlloc(camPos, camDir, _rayHits, defaultDist, _worldMask, QueryTriggerInteraction.Ignore);
                float best = defaultDist;
                for (int i = 0; i < count; i++)
                {
                    Collider col = _rayHits[i].collider;
                    if (col == null) continue;
                    if (ownRoot != null && (col.transform == ownRoot || col.transform.IsChildOf(ownRoot))) continue;
                    if (_rayHits[i].distance < best) best = _rayHits[i].distance;
                }
                Vector3 hitU = camPos + camDir * Math.Max(best, 12f);
                return new V3(-hitU.x, hitU.y, hitU.z);
            }

            double yaw = AirUtils.WrapAngle(viewYaw + Math.PI);
            return new V3(pose.X + Math.Sin(yaw) * 300.0, pose.Y, pose.Z + Math.Cos(yaw) * 300.0);
        }

        private void ProjectToScreen(in V3 worldWeb, out bool onScreen, out float x01, out float y01)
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

        private double GetViewYawWeb()
        {
            float yawDeg = lookController != null ? lookController.SmoothedYawDeg : (float)(-_pose.RotY * Mathf.Rad2Deg);
            return Math.PI - yawDeg * Mathf.Deg2Rad;
        }

        private string FindNearestEnterableHeli(IslandState state, PlayerState me, out int outSeat)
        {
            outSeat = 0;
            if (state?.vehicles == null || me == null || !me.alive || state.phase == "lobby") return "";

            string bestId = "";
            double bestDist = double.PositiveInfinity;
            bool solo = state.battleMode == "solo";
            string myTeam = me.team ?? "";

            foreach (var kv in state.vehicles)
            {
                VehicleState v = kv.Value;
                if (v == null || v.hp <= 0 || !AirUtils.IsHeliKind(v.kind)) continue;

                double d = JsMath.Hypot(v.x - me.x, v.z - me.z);
                if (d > bestDist || d > HeliSpec.Enter || Math.Abs(v.y - me.y) > 4.0) continue;

                int seats = AirGeometry.HeliSeats.Length;
                int freeSeat = VehicleRules.FreeSeat(seats, k => !string.IsNullOrEmpty(AirUtils.GetOccupant(v, k)));
                int crewCount = 0;
                bool allSameTeam = true;
                for (int k = 0; k < seats; k++)
                {
                    string occ = AirUtils.GetOccupant(v, k);
                    if (string.IsNullOrEmpty(occ)) continue;
                    crewCount++;
                    if (state.players == null || !state.players.TryGetValue(occ, out PlayerState op) || op == null || op.team != myTeam)
                    {
                        allSameTeam = false;
                    }
                }
                if (!VehicleRules.SeatedBoardable(freeSeat, crewCount, allSameTeam, solo, myTeam, v.team ?? "")) continue;

                bestDist = d;
                bestId = kv.Key;
                outSeat = freeSeat;
            }
            return bestId;
        }

        private string BuildSeatsSummary(IslandState state, VehicleState v, int mySeat)
        {
            _seatsSb.Clear();
            for (int i = 0; i < AirGeometry.HeliSeatNames.Length; i++)
            {
                if (i > 0) _seatsSb.Append("  |  ");
                string pid = AirUtils.GetOccupant(v, i);
                string who = "";
                if (!string.IsNullOrEmpty(pid) && state?.players != null && state.players.TryGetValue(pid, out PlayerState p) && p != null)
                {
                    who = p.name;
                }
                if (i == mySeat) _seatsSb.Append('*');
                _seatsSb.Append('[').Append(i + 1).Append("] ").Append(AirGeometry.HeliSeatName(i));
                if (!string.IsNullOrEmpty(who)) _seatsSb.Append(" (").Append(who).Append(')');
            }
            return _seatsSb.ToString();
        }

        /// <summary>Gợi ý lên trực thăng ở ghế trống gần nhất, theo ngôn ngữ hiện tại.</summary>
        public static string BoardPromptText(int seat)
        {
            return Loc.Tr("[E / F] Lên trực thăng · {0}", AirGeometry.HeliSeatName(seat));
        }

        private static string BuildHintText(int seat, bool isGunner, bool cockpit)
        {
            if (seat == 0)
            {
                string cam = Loc.Tr(cockpit ? "camera sau đuôi" : "camera buồng lái");
                return Loc.Tr("W/S chúc mũi · Chuột/A/D quay (Alt tự do) · Q/E nghiêng · Space/Shift lên/xuống · LMB rocket · X pháo sáng · C {0} · 1-4 ghế · F nhảy ra", cam);
            }
            if (isGunner)
            {
                return Loc.Tr("Chuột xoay súng cửa · LMB bắn · RMB ngắm gần · 1-4 đổi ghế · F nhảy ra");
            }
            return Loc.Tr("Chuột nhìn quanh · 1-4 đổi ghế · F nhảy ra");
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

        public void SendHeliFlare()
        {
            OnOutboundMessageValidated?.Invoke(MessageNames.HeliFlare, "");
            if (netClient != null && netClient.IsConnected)
            {
                _ = netClient.Room.Send(MessageNames.HeliFlare);
            }
        }

        public bool TrySendSeatMessage(int seatIndex)
        {
            var msg = new VehicleSeatMessage { seat = seatIndex };
            return ValidateAndSend(MessageNames.VehicleSeat, MessageValidator.Validate(msg), msg.ToWire());
        }

        public bool TrySendRocketFire(double yaw, double pitch)
        {
            var msg = new TankFireMessage
            {
                turret = yaw,
                pitch = Math.Clamp(pitch, -1.0, 1.0),
            };
            return ValidateAndSend(MessageNames.TankFire, MessageValidator.Validate(msg), msg.ToWire());
        }

        public bool TrySendVehicleMove(in HeliPose pose, in HeliMotion motion, double turret, double pitch, double impact)
        {
            bool moving = JsMath.Hypot(motion.Vx, motion.Vy, motion.Vz) > 0.3;
            var msg = new VehicleMoveMessage
            {
                x = pose.X,
                y = pose.Y,
                z = pose.Z,
                rotY = pose.RotY,
                turret = turret,
                pitch = Math.Clamp(pitch, -1.0, 1.0),
                moving = moving,
                tilt = Math.Clamp(pose.Tilt, -1.0, 1.0),
                roll = Math.Clamp(pose.Roll, -1.0, 1.0),
                impact = Math.Clamp(impact, 0.0, 200.0),
            };
            return ValidateAndSend(MessageNames.VehicleMove, MessageValidator.Validate(msg), msg.ToWire());
        }

        public bool TrySendVehicleAim(double turret, double pitch)
        {
            var msg = new VehicleAimMessage
            {
                turret = turret,
                pitch = Math.Clamp(pitch, -1.0, 1.6),
            };
            return ValidateAndSend(MessageNames.VehicleAim, MessageValidator.Validate(msg), msg.ToWire());
        }

        private void SendMoveAtRate(string vid, float dt, in HeliPose pose, in HeliMotion motion, double turret, double pitch)
        {
            _moveSendTimer += dt;
            if (_moveSendTimer < MoveSendInterval) return;
            _moveSendTimer -= MoveSendInterval;

            bool moving = JsMath.Hypot(motion.Vx, motion.Vy, motion.Vz) > 0.3;
            string key = FormattableString.Invariant($"{vid}:{pose.X:F2},{pose.Y:F2},{pose.Z:F2},{pose.RotY:F3},{pose.Tilt:F2},{pose.Roll:F2},{moving}");
            if (key == _lastMoveKey && _impactAccum <= 0.0) return;
            _lastMoveKey = key;

            if (TrySendVehicleMove(in pose, in motion, turret, pitch, _impactAccum))
            {
                _impactAccum = 0.0;
            }
        }

        private void SendAimAtRate(float dt, double turret, double pitch)
        {
            _aimSendTimer += dt;
            if (_aimSendTimer < AimSendInterval) return;
            _aimSendTimer -= AimSendInterval;

            string key = FormattableString.Invariant($"{turret:F2},{pitch:F2}");
            if (key == _lastAimKey) return;
            _lastAimKey = key;
            TrySendVehicleAim(turret, pitch);
        }

        private bool ValidateAndSend(string msgName, string validationErr, Dictionary<string, object> wire)
        {
            if (validationErr != null)
            {
                Debug.LogError($"[Air] Invalid '{msgName}' message blocked: {validationErr}");
                return false;
            }
            OnOutboundMessageValidated?.Invoke(msgName, msgName);
            if (netClient != null && netClient.IsConnected)
            {
                _ = netClient.Room.Send(msgName, wire);
            }
            return true;
        }

        public HeliControlInput ReadControlInput()
        {
            if (_hasScriptedInput) return _scriptedInput;

            EnsureInput();
            float pitch = _input.HeliPitch.ReadValue<float>();
            float yaw = _input.HeliYaw.ReadValue<float>();
            float strafe = _input.HeliStrafe.ReadValue<float>();
            float lift = _input.HeliLift.ReadValue<float>();

            int seatReq = -1;
            if (_input.HeliSeat1.WasPressedThisFrame()) seatReq = 0;
            else if (_input.HeliSeat2.WasPressedThisFrame()) seatReq = 1;
            else if (_input.HeliSeat3.WasPressedThisFrame()) seatReq = 2;
            else if (_input.HeliSeat4.WasPressedThisFrame()) seatReq = 3;

            return new HeliControlInput
            {
                W = pitch > 0.25f,
                S = pitch < -0.25f,
                D = yaw > 0.25f,
                A = yaw < -0.25f,
                E = strafe > 0.25f,
                Q = strafe < -0.25f,
                Space = lift > 0.25f,
                Shift = lift < -0.25f,
                Ctrl = false,
                Alt = _input.HeliFreeLook.IsPressed(),
                FirePressed = _input.HeliFire.WasPressedThisFrame(),
                FireHeld = _input.HeliFire.IsPressed(),
                ZoomHeld = _input.HeliZoom.IsPressed(),
                FlarePressed = _input.HeliFlare.WasPressedThisFrame(),
                CameraTogglePressed = _input.HeliCameraToggle.WasPressedThisFrame(),
                EnterPressed = _input.HeliEnter.WasPressedThisFrame(),
                ExitPressed = _input.HeliExit.WasPressedThisFrame(),
                SeatRequest = seatReq,
                Typing = false,
            };
        }

        private void HandleCorrect(Net.CorrectMessage msg)
        {
            if (msg == null || string.IsNullOrEmpty(_activeVid) || _activeSeat != 0) return;
            _pose = new HeliPose(msg.x, msg.y, msg.z, _pose.RotY, _pose.Tilt, _pose.Roll);
            _motion = default;
        }

        private void ExitLocalState()
        {
            bool wasInHeli = !string.IsNullOrEmpty(_activeVid);
            _activeVid = "";
            _activeSeat = -1;
            _isGunner = false;
            _cockpit = false;
            _motion = default;

            (cameraDirector ?? CameraDirector.ResolveInstance())?.ClearMode(CameraMode.Heli);

            if (wasInHeli)
            {
                _mount.Reset();
                MountHudBus.Clear();
                if (playerMotor != null) playerMotor.InVehicle = false;
                airWorld?.ClearLocalOverride();
                if (lookController != null) lookController.SetAimZoom(1f);
                if (cameraDirector == null && mainCamera != null) mainCamera.fieldOfView = GameSettings.Current.fov;
            }

            hudController?.SetHeliSnapshot(default);
        }

        private void EnsureInput()
        {
            if (_input == null)
            {
                _input = new AirInput();
                _ownsInput = true;
            }
        }
    }
}
