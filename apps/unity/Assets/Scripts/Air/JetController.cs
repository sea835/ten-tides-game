using System;
using System.Collections.Generic;
using TenTides.AtmosphereView;
using TenTides.CameraSystem;
using TenTides.Core;
using TenTides.Core.Air;
using TenTides.Core.Fire;
using TenTides.Core.Naval;
using TenTides.Core.Combat;
using TenTides.Core.Protocol;
using TenTides.Core.Vehicles;
using TenTides.Input;
using TenTides.Localization;
using TenTides.Net;
using TenTides.Net.Schema;
using TenTides.Player;
using TenTides.Settings;
using TenTides.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace TenTides.AirView
{
    /// <summary>
    /// Lái tiêm kích: mũi đuổi theo tâm ngắm (dự đoán bằng <see cref="JetFlight"/>, gửi vehicleMove 15 Hz), pháo / bom / tên lửa /
    /// pháo sáng, camera sau đuôi và khoang lái, HUD bay. AirWorld tự gắn lúc chạy nên không phải sửa cảnh.
    /// Thứ tự 47: sau HeliController (45, nó xoá camera Heli mỗi khung) và VehicleController (40, nó đặt InVehicle = false),
    /// trước WeaponController (50). HUD chiếu ở <see cref="JetHudDriver"/>, sau khi CameraDirector đã đặt camera.
    /// </summary>
    [DefaultExecutionOrder(47)]
    public sealed partial class JetController : MonoBehaviour
    {
        private const float MoveSendInterval = 1f / 15f;

        private NetClient _net;
        private PlayerMotor _motor;
        private LookController _look;
        private AirWorld _world;
        private AirHudController _airHud;
        private Camera _camera;

        private InputActionMap _map;
        private InputAction _iThrottle, _iTurn, _iBoost, _iFire, _iBomb, _iMissile, _iFlare, _iCamera, _iEnter, _iExit;

        private string _vid = "";
        private JetBody _body;
        private JetView _view;
        private JetCommand _cmd;
        private double _lever;
        private bool _cockpit, _crashed;
        private float _since, _crashedFor, _moveTimer;
        private string _lastMoveKey = "";
        private double _nextShot, _nextBomb, _nextMissile, _nextFlare, _nextLockSend;
        private double _heat, _heatLocked;
        private bool _heatWasLocked;
        private int _tracer;
        private LockState _lock;
        private string _target = "";
        private Quaternion _camRot = Quaternion.identity;
        private float _camDist = 17f, _fov = 70f;

        private JetHud _hud;
        private readonly JetHudData _data = new JetHudData();
        private readonly List<JetContact> _contacts = new List<JetContact>(8);
        private readonly RaycastHit[] _hits = new RaycastHit[16];
        private readonly System.Random _rng = new System.Random();
        private JetMapLayer _mapLayer;
        private float _nextMapFind, _nextMapSync;
        private string _boardPrompt;

        public bool IsFlying => _vid.Length > 0;
        public JetBody Body => _body;

        private void Awake()
        {
            _world = GetComponent<AirWorld>();
            _hud = new JetHud(); // UI Toolkit cấm dựng phần tử trong khởi tạo trường của MonoBehaviour
            BuildInput();
            ReadPreviewFlag();
            if (Application.isPlaying) gameObject.AddComponent<JetHudDriver>().Owner = this;
        }

        private void OnEnable()
        {
            _map?.Enable();
            if (_net != null) _net.OnCorrectReceived += HandleCorrect;
        }

        private void OnDisable()
        {
            AtmosphereController.FlightView = false;
            _map?.Disable();
            if (_net != null) _net.OnCorrectReceived -= HandleCorrect;
            Leave();
        }

        private void OnDestroy() => _map?.Dispose();

        private void BuildInput()
        {
            if (_map != null) return;
            _map = new InputActionMap("Jet");
            _iThrottle = _map.AddAction("Throttle", InputActionType.Value);
            _iThrottle.AddCompositeBinding("1DAxis").With("Positive", "<Keyboard>/w").With("Negative", "<Keyboard>/s");
            _iThrottle.AddBinding("<Gamepad>/leftStick/y");
            _iThrottle.AddBinding("<Gamepad>/leftTrigger");
            _iTurn = _map.AddAction("Turn", InputActionType.Value);
            _iTurn.AddCompositeBinding("1DAxis").With("Positive", "<Keyboard>/d").With("Negative", "<Keyboard>/a");
            _iTurn.AddBinding("<Gamepad>/leftStick/x");
            _iBoost = Button("Boost", "<Keyboard>/leftShift", "<Gamepad>/leftStickPress");
            _iFire = Button("Fire", "<Mouse>/leftButton", "<Gamepad>/rightTrigger");
            _iBomb = Button("Bomb", "<Keyboard>/space", "<Gamepad>/buttonWest");
            _iMissile = Button("Missile", "<Mouse>/rightButton", "<Gamepad>/rightShoulder");
            _iFlare = Button("Flare", "<Keyboard>/x", "<Gamepad>/leftShoulder");
            _iCamera = Button("Camera", "<Keyboard>/v", "<Gamepad>/rightStickPress");
            _iEnter = Button("Enter", "<Keyboard>/e", "<Keyboard>/f", "<Gamepad>/buttonNorth");
            _iExit = Button("Exit", "<Keyboard>/f", "<Gamepad>/buttonNorth");
            _map.Enable();
        }

        private InputAction Button(string name, params string[] paths)
        {
            InputAction a = _map.AddAction(name, InputActionType.Button);
            foreach (string p in paths) a.AddBinding(p);
            return a;
        }

        private void Resolve()
        {
            if (_net == null)
            {
                _net = FindFirstObjectByType<NetClient>();
                if (_net != null) _net.OnCorrectReceived += HandleCorrect;
            }
            if (_motor == null) _motor = FindFirstObjectByType<PlayerMotor>();
            if (_look == null) _look = _motor != null ? _motor.LookController : FindFirstObjectByType<LookController>();
            if (_airHud == null) _airHud = FindFirstObjectByType<AirHudController>();
            if (_camera == null) _camera = Camera.main;
        }

        private void Update()
        {
            if (_world == null) return;
            if (_net == null || _motor == null || _airHud == null || _camera == null) Resolve();
            float dt = Mathf.Clamp(Time.deltaTime, 0.0001f, 0.05f);
            double now = Time.realtimeSinceStartupAsDouble * 1000.0;

            if (Preview.Length > 0)
            {
                StepPreview(dt, now);
                return;
            }

            IslandState state = _net != null ? _net.Room?.State : null;
            PlayerState me = null;
            if (state == null || !_net.TryGetMyServerPlayer(out me) || me == null)
            {
                Leave();
                _boardPrompt = "";
                return;
            }

            string vid = me.alive ? me.vehicle ?? "" : "";
            VehicleState v = null;
            if (vid.Length > 0) state.vehicles?.TryGetValue(vid, out v);
            if (v == null || v.hp <= 0 || !AirUtils.IsJetKind(v.kind))
            {
                Leave();
                bool near = vid.Length == 0 && me.alive && state.phase != "lobby" && NearBoardable(state, me);
                _boardPrompt = near ? Loc.Tr("[E / F] Lên tiêm kích") : "";
                if (near && _iEnter.WasPressedThisFrame() && !(_motor != null && _motor.WoundKeyBusy)) Send(MessageNames.VehicleEnter);
                return;
            }

            _boardPrompt = "";
            if (_vid != vid) Board(vid, v);
            AtmosphereController.FlightView = true;
            if (_motor != null) _motor.InVehicle = true;
            _since += dt;

            if (_iExit.WasPressedThisFrame() && _since > 0.3f) Send(MessageNames.VehicleExit);
            if (_iCamera.WasPressedThisFrame()) _cockpit = !_cockpit;

            _lever = Math.Clamp(_lever + Mathf.Clamp(_iThrottle.ReadValue<float>(), -1f, 1f) * dt * 0.9, -1.0, JetFlight.LeverMax);
            float turn = _iTurn.ReadValue<float>();
            _cmd = new JetCommand
            {
                WantYaw = -LookYaw() * Mathf.Deg2Rad,
                WantPitch = -LookPitch() * Mathf.Deg2Rad,
                Lever = _lever,
                Afterburner = _iBoost.IsPressed(),
                Turn = turn > 0.35f ? 1 : turn < -0.35f ? -1 : 0,
            };

            VehicleMap map = _world.CurrentVehicleMap;
            Fly(map, dt);
            SendMove(dt);
            CollectContacts(state, me, map);
            Weapons(state, me, v, map, dt, now);
            ShowOwn(v, dt);
            SetCamera(map, dt);
            _world.SetLocalOverride(_vid, default, 0, 0, 0, false);
        }

        private float LookYaw() => _look != null ? _look.SmoothedYawDeg : 0f;
        private float LookPitch() => _look != null ? _look.SmoothedPitchDeg : 0f;

        private void Board(string vid, VehicleState v)
        {
            _vid = vid;
            _body = JetFlight.Enter(_world.CurrentVehicleMap, v.x, v.y, v.z, v.rotY, v.tilt, v.roll);
            ResetFlight();
            AtmosphereController.FlightView = true;
            if (_motor != null) _motor.InVehicle = true;
            if (_look != null) _look.SetAngles((float)(-v.rotY * Mathf.Rad2Deg), 0f, snap: true);
            _camRot = Quaternion.Euler(0f, (float)(-v.rotY * Mathf.Rad2Deg), 0f);
        }

        private void ResetFlight()
        {
            _lever = 0;
            _since = 0f;
            _cockpit = _crashed = false;
            _crashedFor = _moveTimer = 0f;
            _lastMoveKey = "";
            _heat = _heatLocked = 0;
            _lock = null;
            _target = "";
            _camDist = 17f;
            _fov = GameSettings.Current.fov;
        }

        private void Leave()
        {
            if (_vid.Length == 0) return;
            _vid = "";
            if (_view != null) _view.SetCockpitActive(false);
            _view = null;
            AtmosphereController.FlightView = false;
            if (_motor != null) _motor.InVehicle = false;
            if (_world != null) _world.ClearLocalOverride();
            (CameraDirector.ResolveInstance())?.ClearMode(CameraMode.Heli);
        }

        private void Fly(VehicleMap map, float dt)
        {
            if (_crashed)
            {
                // Chờ server phán (nổ hoặc gói "correct"); không thấy gì thì bay tiếp thay vì treo giữa trời.
                _crashedFor += dt;
                if (_crashedFor > 2f) _crashed = false;
                return;
            }
            JetBody before = _body;
            _body = JetFlight.Step(map, _body, in _cmd, dt);
            UnitPose p = _body.Pose;
            if (!_body.Airborne && WarJet.Blocked(map, null, p.X, p.Y, p.Z))
            {
                // Lăn vào nhà / xác máy bay: đứng lại tại chỗ, không đi xuyên (server cũng không cho).
                UnitPose q = before.Pose;
                _body.Pose = new UnitPose(q.X, q.Y, q.Z, q.Yaw, 0, 0, 0);
                if (q.Speed > 15) SendPose(q.Speed);
                return;
            }
            if (_body.Airborne && _crashedFor <= 0f && WarJet.Blocked(map, null, p.X, p.Y, p.Z))
            {
                _crashed = true;
                SendPose(p.Speed);
            }
            else if (_crashedFor > 0f) _crashedFor = Mathf.Max(0f, _crashedFor - dt * 2f);

            // Tự quay đầu thì quay cả tầm nhìn theo, kẻo camera cứ chỉ ra ngoài.
            if (_body.Airborne && _look != null && WarJet.Bounds(p.X, p.Z) == 2)
            {
                float home = (float)(-Math.Atan2(-p.X, -p.Z) * Mathf.Rad2Deg);
                _look.SetAngles(Mathf.MoveTowardsAngle(_look.RawYawDeg, home, 70f * dt), _look.RawPitchDeg, snap: false);
            }
        }

        private void HandleCorrect(Net.CorrectMessage msg)
        {
            if (msg == null || _vid.Length == 0) return;
            UnitPose p = _body.Pose;
            _body.Pose = new Core.Naval.UnitPose(msg.x, msg.y, msg.z, p.Yaw, p.Pitch, p.Roll, p.Speed);
            _body.Airborne = msg.y - HeliFlight.Ground(_world.CurrentVehicleMap, msg.x, msg.z) > 1.5;
            _crashed = false;
        }

        private void SendMove(float dt)
        {
            _moveTimer += dt;
            if (_moveTimer < MoveSendInterval || _crashed) return;
            _moveTimer = Mathf.Min(_moveTimer - MoveSendInterval, MoveSendInterval);
            UnitPose p = _body.Pose;
            string key = FormattableString.Invariant($"{p.X:F2},{p.Y:F2},{p.Z:F2},{p.Yaw:F3},{p.Pitch:F2},{p.Roll:F2}");
            if (key == _lastMoveKey) return;
            _lastMoveKey = key;
            SendPose(0);
        }

        private void SendPose(double impact)
        {
            var msg = MoveMessage(_body.Pose, impact);
            Send(MessageNames.VehicleMove, MessageValidator.Validate(msg), msg.ToWire());
        }

        /// <summary>Quy ước hợp đồng: rotY = Yaw, tilt = −Pitch, roll = −Roll.</summary>
        public static VehicleMoveMessage MoveMessage(in Core.Naval.UnitPose p, double impact) => new VehicleMoveMessage
        {
            x = p.X,
            y = p.Y,
            z = p.Z,
            rotY = p.Yaw,
            turret = 0,
            pitch = 0,
            moving = p.Speed > 0.5,
            tilt = Math.Clamp(-p.Pitch, -1.0, 1.0),
            roll = Math.Clamp(-p.Roll, -1.3, 1.3),
            impact = Math.Clamp(impact, 0.0, 200.0),
        };

        private bool NearBoardable(IslandState state, PlayerState me)
        {
            if (state.vehicles == null) return false;
            bool solo = state.battleMode == "solo";
            foreach (var kv in state.vehicles)
            {
                VehicleState v = kv.Value;
                if (v == null || v.hp <= 0 || !AirUtils.IsJetKind(v.kind) || !string.IsNullOrEmpty(v.driver)) continue;
                if (!solo && !string.IsNullOrEmpty(v.team) && v.team != me.team) continue;
                if (JsMath.Hypot(v.x - me.x, v.z - me.z) <= WarJetSpec.Enter && Math.Abs(v.y - me.y) <= 4.0) return true;
            }
            return false;
        }

        private void CollectContacts(IslandState state, PlayerState me, VehicleMap map)
        {
            _contacts.Clear();
            if (state?.vehicles == null) return;
            bool solo = state.battleMode == "solo";
            foreach (var kv in state.vehicles)
            {
                VehicleState v = kv.Value;
                if (v == null || v.hp <= 0 || kv.Key == _vid) continue;
                bool jet = AirUtils.IsJetKind(v.kind);
                if (!jet && !AirUtils.IsHeliKind(v.kind)) continue;
                double x = v.x, y = v.y, z = v.z;
                if (_world.TryGetEntry(kv.Key, out AirWorld.AirEntry e)) { x = e.AnimX; y = e.AnimY; z = e.AnimZ; }
                _contacts.Add(new JetContact
                {
                    Id = kv.Key, X = x, Y = y, Z = z, RotY = v.rotY, Team = v.team ?? "", Jet = jet,
                    Enemy = solo || (v.team ?? "") != (me?.team ?? ""),
                    Airborne = y - HeliFlight.Ground(map, x, z) > 3,
                });
            }
        }

        private void Weapons(IslandState state, PlayerState me, VehicleState v, VehicleMap map, float dt, double now)
        {
            bool fighting = state.phase == "battle";
            UnitPose p = _body.Pose;
            bool serverHeat = v.heat > 0 || v.jam;
            bool locked = serverHeat ? v.jam : _heatLocked > 0;
            bool firing = _iFire.IsPressed() && fighting && !_crashed && !locked;
            JetFlight.StepHeat(ref _heat, ref _heatLocked, firing, dt);
            if (serverHeat) _heat = v.heat / 100.0;
            if (locked && !_heatWasLocked) TenTides.Audio.AudioEngine.Instance?.PlayMountOverheat(null);
            _heatWasLocked = locked;
            if (firing && now >= _nextShot)
            {
                _nextShot = Math.Max(_nextShot, now - 40) + WarJetSpec.CannonGap * 1000.0;
                FireCannon(state, me, now);
            }

            if (_iBomb.WasPressedThisFrame() && fighting && v.bombs > 0 && _body.Airborne && now >= _nextBomb)
            {
                _nextBomb = now + 500;
                SendJetFire(JetFireMessage.WValues.Bomb, null);
            }

            _target = v.rockets > 0 && _body.Airborne ? JetFlight.PickTarget(map, in p, _contacts) : "";
            if (_target.Length == 0) _lock = null;
            else
            {
                _lock = MissileMath.AdvanceLock(_lock, _target, now);
                if (now >= _nextLockSend)
                {
                    _nextLockSend = now + AirDefenseController.LockSendIntervalMs;
                    var msg = new AaLockMessage { vid = _target };
                    Send(MessageNames.AaLock, MessageValidator.Validate(msg), msg.ToWire());
                }
            }
            if (_iMissile.WasPressedThisFrame() && fighting && now >= _nextMissile && AirClient.LockedNow(_lock, now))
            {
                _nextMissile = now + 700;
                SendJetFire(JetFireMessage.WValues.Missile, _target);
            }

            if (_iFlare.WasPressedThisFrame() && fighting && v.flares > 0 && now >= _nextFlare)
            {
                _nextFlare = now + 1000;
                Send(MessageNames.HeliFlare);
            }
        }

        private void FireCannon(IslandState state, PlayerState me, double now)
        {
            UnitPose p = _body.Pose;
            V3 f = JetFlight.Forward(p.Yaw, p.Pitch);
            var origin = new V3(p.X + f.X * 7, p.Y + JetFlight.GearHeight + f.Y * 7, p.Z + f.Z * 7);
            V3 dir = MountGunState.Spread(f, WarJetSpec.CannonSpread, _rng.NextDouble(), _rng.NextDouble());
            Vector3 uo = NetClient.WebToUnityPosition(origin.X, origin.Y, origin.Z);
            var ud = new Vector3((float)-dir.X, (float)dir.Y, (float)dir.Z).normalized;
            double end = WarJetSpec.CannonRange;
            int n = Physics.RaycastNonAlloc(uo, ud, _hits, (float)end, _worldMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                Transform t = _hits[i].collider.transform;
                if (_view != null && t.IsChildOf(_view.transform)) continue;
                if (_hits[i].distance < end) end = _hits[i].distance;
            }

            string target = "";
            string part = VehicleGunMessage.HitsItem.PartValues.Body;
            foreach (var kv in state.players)
            {
                PlayerState o = kv.Value;
                if (o == null || !o.alive || kv.Key == _net.MyPlayerId || (!string.IsNullOrEmpty(me.team) && o.team == me.team)) continue;
                var pose = new BodyPose { X = o.x, Y = o.y, Z = o.z, RotY = o.rotY, Crouch = o.crouching, Prone = o.prone, Lean = o.lean };
                PersonRayHit? hit = HitBody.RayBody(origin, dir, pose);
                if (!hit.HasValue || hit.Value.T >= end) continue;
                end = hit.Value.T;
                target = kv.Key;
                part = hit.Value.Part == HitPart.Head ? VehicleGunMessage.HitsItem.PartValues.Head : VehicleGunMessage.HitsItem.PartValues.Body;
            }

            var msg = new VehicleGunMessage
            {
                o = new[] { origin.X, origin.Y, origin.Z },
                d = new[] { dir.X, dir.Y, dir.Z },
                hits = target.Length == 0
                    ? Array.Empty<VehicleGunMessage.HitsItem>()
                    : new[] { new VehicleGunMessage.HitsItem { target = target, part = part, d = Math.Clamp(end, 0.0, 1000.0), ray = 0 } },
            };
            if (Send(MessageNames.VehicleGun, MessageValidator.Validate(msg), msg.ToWire())) ShotFx(uo, ud, (float)end, now);
        }

        private void ShotFx(Vector3 muzzle, Vector3 dir, float reach, double now)
        {
            AirFxPool fx = _world.FxPool;
            float sec = (float)(now / 1000.0);
            if (fx != null)
            {
                fx.SpawnFlash(muzzle, sec, 0.6f, 0.05f);
                if ((_tracer++ & 1) == 0) fx.SpawnTracer(muzzle, muzzle + dir * reach, 900f, 0.07f, sec);
            }
            TenTides.Audio.AudioEngine.Instance?.PlayMountGunshot(null, true);
        }

        private void SendJetFire(string what, string target)
        {
            var msg = new JetFireMessage { w = what, target = target };
            Send(MessageNames.JetFire, MessageValidator.Validate(msg), msg.ToWire());
        }

        private void Send(string name)
        {
            if (_net != null && _net.IsConnected) _ = _net.Room.Send(name);
        }

        private bool Send(string name, string error, Dictionary<string, object> wire)
        {
            if (error != null)
            {
                Debug.LogError($"[Jet] Invalid '{name}' message blocked: {error}");
                return false;
            }
            // Xem thử (-tt-jet) không được gửi gì: server có thể chưa có luật jet.
            if (Preview.Length == 0 && _net != null && _net.IsConnected) _ = _net.Room.Send(name, wire);
            return true;
        }

        private void ShowOwn(VehicleState v, float dt)
        {
            if (_view == null && _world.TryGetEntry(_vid, out AirWorld.AirEntry e)) _view = e.Jet;
            if (_view == null) return;
            if (_view.IsCockpitActive != _cockpit) _view.SetCockpitActive(_cockpit);
            if (!_view.gameObject.activeSelf) _view.gameObject.SetActive(true);
            _view.SetTeam(v.team);
            ApplyPose(_view, v.bombs, v.rockets, v.hp / (float)WarJetSpec.Hp, dt);
        }

        private void ApplyPose(JetView view, int bombs, int missiles, float health, float dt)
        {
            UnitPose p = _body.Pose;
            JetFlight.ViewTransform(p.X, p.Y, p.Z, p.Yaw, -p.Pitch, -p.Roll, out Vector3 pos, out Quaternion rot);
            double alt = p.Y - HeliFlight.Ground(_world.CurrentVehicleMap, p.X, p.Z);
            var jp = new JetPose
            {
                Position = pos,
                Rotation = rot,
                Speed = (float)p.Speed,
                Throttle = ThrottleShown(),
                Afterburner = _cmd.Afterburner,
                Gear = !_body.Airborne || (alt < 12 && p.Speed < 70) ? 1f : 0f,
                Roll = Mathf.Clamp((float)p.Roll, -1f, 1f),
                Pitch = Mathf.Clamp((float)(p.PitchRate / Core.Naval.NavalConst.JetClimb), -1f, 1f),
                Yaw = Mathf.Clamp((float)(-p.YawRate / Core.Naval.NavalConst.JetTurn), -1f, 1f),
                Bombs = bombs,
                Missiles = missiles,
                Health = Mathf.Clamp01(health),
            };
            view.Apply(in jp, dt);
        }

        // Trên đất đứng yên phải là 0%; trên không ga hành trình ở giữa, tăng lực mới đầy.
        private float ThrottleShown()
        {
            double t = JetFlight.ThrottleOf(in _cmd);
            return Mathf.Clamp01((float)(_body.Airborne ? (t + 1.0) * 0.5 : _cmd.Afterburner ? 1.0 : t / JetFlight.LeverMax));
        }

        private void SetCamera(VehicleMap map, float dt)
        {
            UnitPose p = _body.Pose;
            float k = Mathf.Clamp01(((float)p.Speed - 50f) / 62f);
            float boost = _cmd.Afterburner ? 1f : 0f;
            Quaternion look = Quaternion.Euler(LookPitch(), LookYaw(), 0f);
            _camRot = Quaternion.Slerp(_camRot, look, 1f - Mathf.Exp(-14f * dt));
            Quaternion rot = _camRot;
            if (boost > 0f && _body.Airborne && !GameSettings.Current.screenShakeDisabled)
            {
                float t = Time.unscaledTime * 23f;
                rot *= Quaternion.Euler((Mathf.PerlinNoise(t, 0.3f) - 0.5f) * 0.35f, (Mathf.PerlinNoise(0.7f, t) - 0.5f) * 0.35f, 0f);
            }

            JetFlight.ViewTransform(p.X, p.Y, p.Z, p.Yaw, -p.Pitch, -p.Roll, out Vector3 root, out Quaternion jetRot);
            Vector3 pos;
            float wantFov, roll = 0f;
            if (_cockpit)
            {
                pos = root + jetRot * JetCockpit.EyeLocalPosition;
                wantFov = 62f + 6f * k + 2f * boost;
                // Nghiêng theo cánh một phần để thấy mình đang lượn mà chân trời không lộn nhào.
                roll = Mathf.DeltaAngle(0f, jetRot.eulerAngles.z) * 0.7f;
            }
            else
            {
                _camDist += (16f + 5f * k + 2.5f * boost - _camDist) * (1f - Mathf.Exp(-3f * dt));
                pos = root + _camRot * new Vector3(0f, 3.6f, -_camDist);
                float floor = (float)HeliFlight.Ground(map, -pos.x, pos.z) + 0.8f;
                if (pos.y < floor) pos.y = floor;
                wantFov = GameSettings.Current.fov + 8f * k + 4f * boost;
            }
            _fov += (wantFov - _fov) * (1f - Mathf.Exp(-4f * dt));

            var pose = new CameraRigPose { Position = pos, LookAt = pos + rot * Vector3.forward * 50f, FollowPivot = root, FovDeg = _fov, ZoomFactor = 1f, RollDeg = roll };
            CameraDirector dir = CameraDirector.ResolveInstance();
            if (dir != null) dir.SetRig(CameraMode.Heli, in pose);
            else if (_camera != null)
            {
                _camera.transform.SetPositionAndRotation(pos, rot * Quaternion.Euler(0f, 0f, roll));
                _camera.fieldOfView = _fov;
            }
        }

        internal void RefreshHud()
        {
            if (_world == null || !isActiveAndEnabled) return;
            VisualElement host = _airHud != null ? _airHud.Root : null;
            SyncMiniMap();
            if (host == null) return;
            FillHud();
            _hud.Apply(host, _data);
        }

        private void FillHud()
        {
            _data.Enemies.Clear();
            _data.Active = _vid.Length > 0;
            _data.Prompt = _data.Active ? "" : _boardPrompt ?? "";
            if (!_data.Active || _camera == null) return;
            VehicleState v = OwnState();
            if (v == null) return;

            VehicleMap map = _world.CurrentVehicleMap;
            UnitPose p = _body.Pose;
            double alt = Math.Max(0, p.Y - HeliFlight.Ground(map, p.X, p.Z));
            double now = Time.realtimeSinceStartupAsDouble * 1000.0;
            _data.SpeedKmh = Mathf.RoundToInt((float)p.Speed * 3.6f);
            _data.Altitude = Mathf.RoundToInt((float)alt);
            _data.ThrottlePct = Mathf.RoundToInt(ThrottleShown() * 100f);
            _data.Afterburner = _cmd.Afterburner;
            _data.Cockpit = _cockpit;
            _data.Hp = Mathf.CeilToInt(v.hp * 100f / (float)WarJetSpec.Hp);
            _data.Bombs = v.bombs;
            _data.Missiles = v.rockets;
            _data.Flares = v.flares;
            _data.Heat = Mathf.Clamp01((float)_heat);
            _data.HeatLocked = _heatWasLocked;
            _data.OnGround = !_body.Airborne;
            _data.Hints = _since < 9f;
            Warn(map, v, p);

            V3 f = JetFlight.Forward(p.Yaw, p.Pitch);
            _data.HasNose = Project(new V3(p.X + f.X * 300, p.Y + JetFlight.GearHeight + f.Y * 300, p.Z + f.Z * 300), out _data.Nose);
            _data.HasBomb = false;
            if (_body.Airborne && v.bombs > 0 && JetFlight.BombImpact(map, in p, out V3 hit)) _data.HasBomb = Project(hit, out _data.Bomb);

            _data.HasLock = false;
            for (int i = 0; i < _contacts.Count; i++)
            {
                JetContact c = _contacts[i];
                if (!c.Enemy || !c.Airborne) continue;
                double d = Math.Sqrt((c.X - p.X) * (c.X - p.X) + (c.Y - p.Y) * (c.Y - p.Y) + (c.Z - p.Z) * (c.Z - p.Z));
                if (d > 1200 || !Project(new V3(c.X, c.Y + 1, c.Z), out Vector2 at)) continue;
                _data.Enemies.Add((at, Mathf.RoundToInt((float)d / 10f) * 10));
                if (c.Id == _target)
                {
                    _data.HasLock = true;
                    _data.Lock = at;
                    _data.LockProgress = (float)AirClient.LockProgress(_lock);
                    _data.Locked = AirClient.LockedNow(_lock, now);
                }
            }
        }

        private void Warn(VehicleMap map, VehicleState v, in Core.Naval.UnitPose p)
        {
            bool red = true;
            string text = "";
            if (v.alert > 0) text = Loc.Tr(AirClient.AlertLabel(v.alert));
            else if (_body.Airborne && (_since > 3f) && JetFlight.TerrainAhead(map, in p, 2.5)) text = Loc.Tr("KÉO LÊN!");
            else if (_body.Airborne && WarJet.Bounds(p.X, p.Z) == 2) text = Loc.Tr("NGOÀI VÙNG TRỜI — TỰ QUAY ĐẦU");
            else if (WarJet.Bounds(p.X, p.Z) == 1) { text = Loc.Tr("Sắp ra ngoài vùng trời — quay lại"); red = false; }
            else if (!_body.Airborne && p.Speed >= WarJetSpec.LiftSpeed) { text = Loc.Tr("Đủ tốc độ — đưa chuột lên để cất cánh"); red = false; }
            _data.Warning = text;
            _data.WarningRed = red;
        }

        private VehicleState OwnState()
        {
            if (Preview.Length > 0) return _previewState;
            VehicleState v = null;
            _net?.Room?.State?.vehicles?.TryGetValue(_vid, out v);
            return v;
        }

        private bool Project(in V3 web, out Vector2 viewport)
        {
            Vector3 vp = _camera.WorldToViewportPoint(NetClient.WebToUnityPosition(web.X, web.Y, web.Z));
            viewport = vp;
            return vp.z > 0f && vp.x > 0f && vp.x < 1f && vp.y > 0f && vp.y < 1f;
        }

        private void SyncMiniMap()
        {
            float t = Time.unscaledTime;
            if ((_mapLayer == null || _mapLayer.panel == null) && t >= _nextMapFind)
            {
                _nextMapFind = t + 2f;
                foreach (UIDocument doc in FindObjectsByType<UIDocument>(FindObjectsSortMode.None))
                {
                    MinimapElement map = doc.rootVisualElement?.Q<MinimapElement>();
                    if (map != null) { _mapLayer = new JetMapLayer(map); break; }
                }
            }
            if (_mapLayer == null || t < _nextMapSync) return;
            _nextMapSync = t + 0.1f;
            // Ngồi trong máy bay thì danh sách đã gom khi lái; đi bộ thì gom riêng cho bản đồ.
            if (_vid.Length == 0 && Preview.Length == 0)
            {
                PlayerState me = null;
                IslandState s = _net != null ? _net.Room?.State : null;
                if (s != null && _net.TryGetMyServerPlayer(out me)) CollectContacts(s, me, _world.CurrentVehicleMap);
                else _contacts.Clear();
            }
            _mapLayer.Sync(_contacts);
        }

        private int _worldMaskCache;
        private int _worldMask
        {
            get
            {
                if (_worldMaskCache == 0)
                {
                    int layer = LayerMask.NameToLayer("World");
                    _worldMaskCache = 1 | (layer >= 0 ? 1 << layer : 0);
                }
                return _worldMaskCache;
            }
        }
    }

    [DefaultExecutionOrder(90)]
    internal sealed class JetHudDriver : MonoBehaviour
    {
        public JetController Owner;
        private void LateUpdate() { if (Owner != null) Owner.RefreshHud(); }
    }
}
