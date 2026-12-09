using System;
using System.Collections.Generic;
using TenTides.CameraSystem;
using TenTides.Core;
using TenTides.Core.MapGen;
using TenTides.Core.Naval;
using TenTides.Core.Protocol;
using TenTides.Input;
using TenTides.Net;
using TenTides.Net.Schema;
using TenTides.Player;
using TenTides.Settings;
using UnityEngine;
using UnityEngine.InputSystem;
using TenTides.Localization;

namespace TenTides.NavalView
{
    public struct NavalControlInput
    {
        public bool StationInteractPressed;
        public bool StationInteractHeld;
        public bool ThrottleUpPressed;
        public bool ThrottleDownPressed;
        public bool StopEnginePressed;
        public bool ThrottleUpHeld;
        public bool ThrottleDownHeld;
        public float Rudder;
        public bool DiveTogglePressed;
        public bool DepthShallowerPressed;
        public bool DepthDeeperPressed;
        public bool FirePressed;
        public bool FireHeld;
        public bool AltFirePressed;
        public bool AltFireHeld;
        public int OrdPick; // 0: none, 1: bomb, 2: cluster, 3: torpedo, 4: rocket
        public float? OverrideAimYawRad;
        public float? OverrideAimPitchRad;
        public bool Typing;
    }

    /// <summary>
    /// Điều khiển hải chiến khi đứng trên tàu (vào/rời vị trí, dập lửa, leo tàu) hoặc đứng ở vị trí điều khiển
    /// (thuyền trưởng lái tàu/tàu ngầm/ngư lôi/bom chìm, pháo thủ ngắm elip & bắn loạt, phòng không, tên lửa/ngư lôi
    /// dẫn đường, phi công tiêm kích bom). Dự đoán bằng TenTides.Core.Naval và kiểm tra mọi gói gửi qua MessageValidator.
    /// </summary>
    [DefaultExecutionOrder(45)]
    public sealed class NavalController : MonoBehaviour
    {
        public const float UnitSendInterval = 1f / 15f;
        public const float AimSendInterval = 1f / 8f;
        public const float ExtinguishInterval = 0.2f;
        public const float DepthStepMeters = 3f;
        public const float TorpedoAssistRad = 0.12f;
        public const float AimAssistFactor = 2.5f;

        [Header("References")]
        [SerializeField] private NetClient netClient;
        [SerializeField] private PlayerMotor playerMotor;
        [SerializeField] private LookController lookController;
        [SerializeField] private NavalWorld navalWorld;
        [SerializeField] private NavalHudController hudController;
        [SerializeField] private Camera mainCamera;
        [SerializeField] private CameraDirector cameraDirector;

        private NavalInputWrapper _input;
        private bool _ownsInput;
        private readonly HashSet<string> _releasedUnits = new HashSet<string>(StringComparer.Ordinal);
        private readonly System.Text.StringBuilder _sb = new System.Text.StringBuilder(256);

        // Trạng thái điều khiển hiện tại
        private string _activeShipId = "";
        private int _activeStation = -1;
        private string _activeRole = "";
        private double _throttle;
        private double _rudder;
        private ShipSim _predShip;
        private bool _hasPredShip;

        // Đơn vị đang lái
        private string _myUnitId = "";
        private string _myUnitKind = "";
        private UnitPose _unitPose;
        private string _selectedOrd = "bomb";

        // Timers & dedup
        private double _douseAtSec = -10.0;
        private double _helmTimerSec;
        private string _lastHelmKey = "";
        private double _aimTimerSec;
        private string _lastAimKey = "";
        private double _unitTimerSec;
        private double _aaReadySec;
        private double _jetGunReadySec;
        private double _rocketReadySec;

        // Camera state
        private Vector3 _unitCamOffset = new Vector3(0f, 4.5f, -20f);
        private float _unitCamRoll;
        private float _currentFov = 70f;
        private float _lastZoom = 1f;
        private float _lastPlaneFov;
        private double _aimX, _aimZ, _aimYaw, _aimRange, _flightSec;
        private bool _gunOnTarget;

        private bool _hasScriptedInput;
        private NavalControlInput _scriptedInput;

        public bool IsAtStation => !string.IsNullOrEmpty(_activeShipId) && _activeStation >= 0;
        public string ActiveShipId => _activeShipId;
        public int ActiveStation => _activeStation;
        public string ActiveUnitId => _myUnitId;
        public ShipPose PredictedShipPose => _predShip != null ? _predShip.Pose : default;
        public double PredictedShipSpeed => _predShip != null ? _predShip.Speed : 0.0;
        public UnitPose PredictedUnitPose => _unitPose;
        public string SelectedOrdnance => _selectedOrd;
        public double Throttle => _throttle;
        public double Rudder => _rudder;

        public event Action<string, string> OnOutboundMessageValidated;

        private void Awake()
        {
            if (netClient == null) netClient = FindFirstObjectByType<NetClient>();
            if (playerMotor == null) playerMotor = FindFirstObjectByType<PlayerMotor>();
            if (lookController == null) lookController = playerMotor != null ? playerMotor.LookController : FindFirstObjectByType<LookController>();
            if (navalWorld == null) navalWorld = FindFirstObjectByType<NavalWorld>();
            if (hudController == null) hudController = FindFirstObjectByType<NavalHudController>();
            if (mainCamera == null) mainCamera = Camera.main;
            if (cameraDirector == null) cameraDirector = CameraDirector.ResolveInstance();
            _currentFov = GameSettings.Current.fov;
        }

        private void OnEnable()
        {
            EnsureInput();
            _input.Enable();
            if (netClient != null)
            {
                netClient.OnCorrectReceived += HandleCorrect;
            }
        }

        private void OnDisable()
        {
            if (_ownsInput && _input != null) _input.Disable();
            if (netClient != null)
            {
                netClient.OnCorrectReceived -= HandleCorrect;
            }
            ExitStationState();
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

        public void SetReferences(NetClient net, PlayerMotor motor, LookController look, NavalWorld world, NavalHudController hud = null, Camera cam = null)
        {
            netClient = net;
            playerMotor = motor;
            lookController = look;
            navalWorld = world;
            hudController = hud;
            mainCamera = cam;
        }

        public void SetInputAsset(InputActionAsset asset)
        {
            if (asset == null) return;
            if (_ownsInput && _input != null) _input.Dispose();
            _input = new NavalInputWrapper(asset);
            _ownsInput = true;
            _input.Enable();
        }

        public void SetScriptedInput(in NavalControlInput input)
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
            if (state == null || !hasMe || state.battleMode != "naval")
            {
                ExitStationState();
                hudController?.SetSnapshot(default);
                return;
            }

            NavalControlInput input = ReadControlInput();
            StepFrame(state, netClient.MyPlayerId, me, in input, Time.deltaTime, Time.realtimeSinceStartupAsDouble);
        }

        private void LateUpdate()
        {
            if (!IsAtStation || mainCamera == null) return;
            IslandState state = netClient?.Room?.State;
            if (state?.naval == null || !state.naval.ships.TryGetValue(_activeShipId, out ShipState ship) || ship == null) return;

            UpdateCamera(Mathf.Min(Time.deltaTime, 0.05f), ship);
        }

        public NavalControlInput ReadControlInput()
        {
            if (_hasScriptedInput) return _scriptedInput;
            EnsureInput();
            return new NavalControlInput
            {
                StationInteractPressed = _input.StationInteract.WasPressedThisFrame(),
                StationInteractHeld = _input.StationInteract.IsPressed(),
                ThrottleUpPressed = _input.ThrottleStepUp.WasPressedThisFrame(),
                ThrottleDownPressed = _input.ThrottleStepDown.WasPressedThisFrame(),
                StopEnginePressed = _input.StopEngine.WasPressedThisFrame(),
                ThrottleUpHeld = _input.ThrottleStepUp.IsPressed(),
                ThrottleDownHeld = _input.ThrottleStepDown.IsPressed(),
                Rudder = _input.Rudder.ReadValue<float>(),
                DiveTogglePressed = _input.DiveToggle.WasPressedThisFrame(),
                DepthShallowerPressed = _input.DepthShallower.WasPressedThisFrame(),
                DepthDeeperPressed = _input.DepthDeeper.WasPressedThisFrame(),
                FirePressed = _input.Fire.WasPressedThisFrame(),
                FireHeld = _input.Fire.IsPressed(),
                AltFirePressed = _input.AltFire.WasPressedThisFrame(),
                AltFireHeld = _input.AltFire.IsPressed(),
                OrdPick = _input.Ord1.WasPressedThisFrame() ? 1 :
                          _input.Ord2.WasPressedThisFrame() ? 2 :
                          _input.Ord3.WasPressedThisFrame() ? 3 :
                          _input.Ord4.WasPressedThisFrame() ? 4 : 0,
                Typing = false,
            };
        }

        public void StepFrame(IslandState state, string myId, PlayerState me, in NavalControlInput input, float rawDt, double nowSec)
        {
            float dt = Mathf.Min(rawDt > 0f ? rawDt : (1f / 60f), 0.05f);
            NavalState naval = state?.naval;
            if (state == null || naval == null || me == null || state.battleMode != "naval")
            {
                ExitStationState();
                hudController?.SetSnapshot(default);
                return;
            }

            bool battle = state.phase == "battle";
            bool fighting = state.phase == "battle" || state.phase == "prep";
            ShipState ownShip = NavalUtils.FindOwnShip(naval, me.team);
            ShipState enemyShip = NavalUtils.FindEnemyShip(naval, me.team);

            bool hasSeat = NavalUtils.TryParseShipSeat(me.vehicle, out string seatShipId, out int stationIdx) && me.alive;
            ShipState seatShip = (hasSeat && naval.ships != null && naval.ships.TryGetValue(seatShipId, out ShipState ss)) ? ss : null;

            string nearKind = "";
            int nearStation = -1;
            string promptText = "";

            if (!hasSeat || seatShip == null)
            {
                ExitStationState();
                ApplyDeckCarryIfOnFoot(me);

                if (me.alive && ownShip != null && !ownShip.sunk && fighting)
                {
                    EvaluateOnFootInteractions(state, naval, ownShip, me, in input, nowSec, out nearKind, out nearStation, out promptText);
                    if (input.StationInteractPressed && !input.Typing)
                    {
                        if (nearKind == "station") TrySendStation(nearStation);
                        else if (nearKind == "board") TrySendAct(NavalActMessage.ActValues.Board);
                    }
                }

                BuildAndPublishHud(state, naval, me, ownShip, enemyShip, null, null, null, promptText, fighting && me.alive && string.IsNullOrEmpty(promptText));
                return;
            }

            // Đang đứng ở vị trí điều khiển trên tàu
            if (playerMotor != null) playerMotor.InVehicle = true;
            ShipClass cls = NavalShips.Get(seatShip.cls);
            if (stationIdx < 0 || stationIdx >= cls.Roles.Length) stationIdx = 0;
            ShipRole role = cls.Roles[stationIdx];

            if (_activeShipId != seatShipId || _activeStation != stationIdx)
            {
                _activeShipId = seatShipId;
                _activeStation = stationIdx;
                _activeRole = role.Role;
                _throttle = seatShip.throttle;
                _rudder = 0.0;
                _lastHelmKey = "";
                _lastAimKey = "";
                _helmTimerSec = 0.0;
                _aimTimerSec = 0.0;

                InitPredictedShip(seatShip, cls);

                if (lookController != null)
                {
                    double initYaw = seatShip.rotY + role.Face;
                    float initPitch = role.Role == "aa" ? -14.3f : 3.4f;
                    lookController.SetAngles((float)(-initYaw * Mathf.Rad2Deg), initPitch, snap: true);
                }
            }

            // Đơn vị mình đang lái (missile, gtorpedo, plane)
            NavalUnitState activeUnit = FindActiveOwnedUnit(naval, myId, out string activeUid);
            if (activeUnit == null)
            {
                if (!string.IsNullOrEmpty(_myUnitId))
                {
                    _myUnitId = "";
                    _myUnitKind = "";
                    navalWorld?.ClearLocalUnitOverride();
                }
            }
            else if (_myUnitId != activeUid)
            {
                _myUnitId = activeUid;
                _myUnitKind = activeUnit.kind;
                _unitPose = new UnitPose(activeUnit.x, activeUnit.y, activeUnit.z, activeUnit.yaw, activeUnit.pitch, activeUnit.roll, activeUnit.speed);
                _unitCamOffset = new Vector3((float)(Math.Sin(activeUnit.yaw) * 20.0), 4.5f, (float)(-Math.Cos(activeUnit.yaw) * 20.0));
                _unitCamRoll = 0f;
                if (lookController != null)
                {
                    lookController.SetAngles((float)(-activeUnit.yaw * Mathf.Rad2Deg), activeUnit.kind == "missile" ? -5.7f : 0f, snap: true);
                }
            }

            // Phím F: bỏ máy bay / rời vị trí
            if (input.StationInteractPressed && !input.Typing && fighting)
            {
                if (activeUnit != null && activeUnit.kind == "plane") TrySendAct(NavalActMessage.ActValues.Eject);
                else TrySendStation(-1);
            }

            // Chọn vũ khí máy bay (1–4)
            if (activeUnit != null && activeUnit.kind == "plane" && input.OrdPick > 0 && !input.Typing)
            {
                _selectedOrd = input.OrdPick == 1 ? "bomb" : input.OrdPick == 2 ? "cluster" : input.OrdPick == 3 ? "torpedo" : "rocket";
            }

            double aimYaw = input.OverrideAimYawRad ?? GetAimYawWeb();
            double aimPitch = input.OverrideAimPitchRad ?? GetAimPitchWeb();

            if (activeUnit != null)
            {
                StepPilotedUnit(activeUnit, activeUid, in input, aimYaw, aimPitch, battle, dt, nowSec);
                navalWorld?.ClearLocalShipOverride();
            }
            else
            {
                StepShipStation(state, seatShipId, seatShip, cls, role, enemyShip, in input, aimYaw, aimPitch, battle, dt, nowSec);
            }

            BuildAndPublishHud(state, naval, me, ownShip, enemyShip, seatShip, cls, activeUnit, "", false);
        }

        private void StepPilotedUnit(NavalUnitState unit, string uid, in NavalControlInput input, double aimYaw, double aimPitch, bool battle, float dt, double nowSec)
        {
            double wantPitch = Math.Max(-1.1, Math.Min(1.0, aimPitch));
            double planeThrottle = input.Typing ? 0.0 : ((input.ThrottleUpHeld ? 1.0 : 0.0) - (input.ThrottleDownHeld ? 1.0 : 0.0));
            bool nearEdge = Math.Max(Math.Abs(_unitPose.X), Math.Abs(_unitPose.Z)) > NavalConst.Half - 60.0;
            double wantYaw = nearEdge ? Math.Atan2(-_unitPose.X, -_unitPose.Z) : aimYaw;

            if (unit.kind == "missile")
            {
                _unitPose = NavalMotion.NavalMissileStep(_unitPose, wantYaw, wantPitch, dt);
            }
            else if (unit.kind == "gtorpedo")
            {
                _unitPose = NavalMotion.TorpedoStep(_unitPose, wantYaw, guided: true, dt);
            }
            else
            {
                _unitPose = NavalMotion.JetStep(_unitPose, wantYaw, wantPitch, planeThrottle, dt);
            }

            navalWorld?.SetLocalUnitOverride(uid, _unitPose);

            _unitTimerSec += dt;
            if (_unitTimerSec >= UnitSendInterval)
            {
                _unitTimerSec -= UnitSendInterval;
                TrySendUnit(uid, _unitPose);
            }

            if ((unit.kind == "missile" || unit.kind == "gtorpedo") && (input.FirePressed || input.AltFirePressed) && !input.Typing)
            {
                _releasedUnits.Add(uid);
                TrySendAct(NavalActMessage.ActValues.Release);
            }
            else if (unit.kind == "plane" && battle && !input.Typing)
            {
                if (input.FireHeld && nowSec >= _jetGunReadySec)
                {
                    _jetGunReadySec = nowSec + 0.075;
                    TrySendFire("jetGun", _unitPose.Yaw, Math.Clamp(_unitPose.Pitch, -1.6, 1.6));
                }

                bool dropOrFire = input.AltFirePressed || (_selectedOrd == "rocket" && input.AltFireHeld);
                if (dropOrFire && (_selectedOrd != "rocket" || nowSec >= _rocketReadySec))
                {
                    _rocketReadySec = nowSec + NavalWeapons.Of("rocket").Reload;
                    string act = _selectedOrd == "bomb" ? NavalActMessage.ActValues.Bomb
                        : _selectedOrd == "cluster" ? NavalActMessage.ActValues.Cluster
                        : _selectedOrd == "torpedo" ? NavalActMessage.ActValues.AirTorpedo
                        : NavalActMessage.ActValues.Rocket;
                    TrySendAct(act);
                }
            }

            _lastZoom = 1f;
            _lastPlaneFov = unit.kind == "plane" ? Mathf.Max(0f, (float)(_unitPose.Speed - NavalConst.JetCruise) * 0.12f) : 0f;
        }

        private void StepShipStation(
            IslandState state, string shipId, ShipState ship, ShipClass cls, ShipRole role, ShipState enemyShip,
            in NavalControlInput input, double aimYaw, double aimPitch, bool battle, float dt, double nowSec)
        {
            _lastPlaneFov = 0f;
            bool hasBb = Array.IndexOf(role.Weapons, "bbGun") >= 0;
            bool hasDd = Array.IndexOf(role.Weapons, "ddGun") >= 0;
            bool hasAa = Array.IndexOf(role.Weapons, "aa") >= 0;

            // Zoom (binoculars / periscope / AA)
            if (hasAa) _lastZoom = input.AltFireHeld ? 2.5f : 1f;
            else if (cls.Id == "submarine" && role.Helm) _lastZoom = (input.AltFireHeld && ship.y > NavalConst.SubDepth - 1.5) ? 4f : 1f;
            else if (role.Role == "gunner") _lastZoom = input.AltFireHeld ? 4f : 1f;
            else _lastZoom = (input.AltFireHeld && role.Helm && cls.Id != "destroyer" && cls.Id != "cruiser") ? 3f : 1f;

            // Lái tàu / tàu ngầm
            if (role.Helm)
            {
                if (!input.Typing)
                {
                    if (input.ThrottleUpPressed || input.ThrottleDownPressed)
                    {
                        StepTelegraph(input.ThrottleUpPressed ? 1 : -1);
                        TrySendHelm(_throttle, _rudder);
                    }
                    else if (input.StopEnginePressed)
                    {
                        _throttle = 0.0;
                        TrySendHelm(_throttle, _rudder);
                    }

                    if (cls.Id == "submarine")
                    {
                        if (input.DiveTogglePressed)
                        {
                            TrySendHelm(_throttle, _rudder, !ship.dive);
                        }
                        else if (input.DepthShallowerPressed || input.DepthDeeperPressed)
                        {
                            double delta = input.DepthShallowerPressed ? DepthStepMeters : -DepthStepMeters;
                            double nextDepth = Math.Clamp(ship.depth + delta, NavalConst.SubDeepest, NavalConst.SubShallow);
                            bool? forceDive = (input.DepthDeeperPressed && !ship.dive) ? true : (bool?)null;
                            TrySendHelm(_throttle, _rudder, forceDive, nextDepth);
                        }
                    }

                    _rudder = Math.Clamp(input.Rudder, -1.0, 1.0);
                }
                else
                {
                    _rudder = 0.0;
                }

                // Dự đoán tàu bằng Core NavalSim.MoveShip (NavalMotion.ShipStep + ShipAground)
                SyncPredShipFromState(ship, cls);
                NavalSim.MoveShip(_predShip, _throttle, _rudder, dt, battle, NavalUtils.NavalTerrain, NavalConst.Half);
                navalWorld?.SetLocalShipOverride(shipId, _predShip.Pose, _predShip.Speed);

                _helmTimerSec += dt;
                string key = FormattableString.Invariant($"{_throttle:F2},{_rudder:F2}");
                if (key != _lastHelmKey || _helmTimerSec >= 1.0)
                {
                    _lastHelmKey = key;
                    _helmTimerSec = 0.0;
                    TrySendHelm(_throttle, _rudder);
                }
            }
            else
            {
                navalWorld?.ClearLocalShipOverride();
            }

            ShipPose pose = role.Helm && _predShip != null ? _predShip.Pose : (navalWorld?.GetShipPose(shipId) ?? new ShipPose(ship.x, ship.y, ship.z, ship.rotY));

            if (hasBb || hasDd)
            {
                string weaponId = hasBb ? "bbGun" : "ddGun";
                NavalWeapon w = NavalWeapons.Of(weaponId);
                ResolveGunAimPoint(pose, cls, w, aimYaw, aimPitch, enemyShip, out double ax, out double az);
                _aimX = ax;
                _aimZ = az;
                _aimRange = JsMath.Hypot(ax - pose.X, az - pose.Z);
                _aimYaw = Math.Atan2(ax - pose.X, az - pose.Z);
                double elev = NavalGeometry.ShellElevation(w.Speed, _aimRange, -(pose.Y + cls.Deck + 2.0));
                _flightSec = double.IsFinite(elev) ? NavalGeometry.ShellTime(w.Speed, elev, _aimRange) : 0.0;

                _aimTimerSec += dt;
                if (_aimTimerSec >= AimSendInterval)
                {
                    _aimTimerSec -= AimSendInterval;
                    string key = FormattableString.Invariant($"{ax:F0},{az:F0}");
                    if (key != _lastAimKey)
                    {
                        _lastAimKey = key;
                        TrySendAim(_aimYaw, 0.0, ax, az);
                    }
                }

                if (input.FirePressed && battle && !input.Typing)
                {
                    TrySendFire(weaponId, _aimYaw, 0.0, ax, az);
                }
            }
            else if (hasAa)
            {
                double clampedPitch = Math.Clamp(aimPitch, -1.6, 1.6);
                _aimTimerSec += dt;
                if (_aimTimerSec >= AimSendInterval)
                {
                    _aimTimerSec -= AimSendInterval;
                    TrySendAim(aimYaw, clampedPitch);
                }
                if (input.FireHeld && battle && !input.Typing && nowSec >= _aaReadySec)
                {
                    _aaReadySec = nowSec + NavalWeapons.Of("aa").Reload;
                    TrySendFire("aa", aimYaw, clampedPitch);
                }
            }
            else
            {
                if (Array.IndexOf(role.Weapons, "torpedo") >= 0)
                {
                    double yaw = ComputeTorpedoLeadYaw(pose, aimYaw, enemyShip);
                    if (input.FirePressed && battle && !input.Typing) TrySendFire("torpedo", yaw, 0.0);
                }
                if (Array.IndexOf(role.Weapons, "gtorpedo") >= 0 && input.FirePressed && battle && !input.Typing)
                {
                    TrySendFire("gtorpedo", aimYaw, 0.0);
                }
                if (Array.IndexOf(role.Weapons, "missile") >= 0 && input.FirePressed && battle && !input.Typing)
                {
                    TrySendFire("missile", aimYaw, 0.0);
                }
                if (role.Role == "pilot" && input.FirePressed && battle && !input.Typing)
                {
                    TrySendFire("jet", aimYaw, 0.0);
                }
                if (input.AltFirePressed && battle && !input.Typing)
                {
                    if (Array.IndexOf(role.Weapons, "depth") >= 0) TrySendFire("depth", 0.0, 0.0);
                    if (Array.IndexOf(role.Weapons, "decoy") >= 0) TrySendFire("decoy", 0.0, 0.0);
                }
            }
        }

        private void EvaluateOnFootInteractions(
            IslandState state, NavalState naval, ShipState own, PlayerState me, in NavalControlInput input, double nowSec,
            out string kind, out int station, out string prompt)
        {
            kind = "";
            station = -1;
            prompt = "";

            ShipPose pose = navalWorld?.GetShipPose(own.team) ?? new ShipPose(own.x, own.y, own.z, own.rotY);
            ShipClass cls = NavalShips.Get(own.cls);
            V3 local = NavalGeometry.WorldToShip(pose, me.x, me.y, me.z);

            // 1. Đám cháy gần nhất
            string firePart = "";
            double bestFire = NavalConst.FireReach;
            if (own.fires != null)
            {
                foreach (KeyValuePair<string, byte> kv in own.fires)
                {
                    V3 fp = NavalGeometry.FirePointOf(cls, kv.Key);
                    double d = JsMath.Hypot(local.X - fp.X, (local.Y - fp.Y) * 0.6, local.Z - fp.Z);
                    if (d < bestFire)
                    {
                        bestFire = d;
                        firePart = kv.Key;
                    }
                }
            }
            if (!string.IsNullOrEmpty(firePart))
            {
                ShipPart part = cls.Parts.Find(p => p.Id == firePart);
                kind = "fire";
                prompt = Loc.Tr("[Giữ F]: dập lửa ({0})", part != null ? NavalUtils.PartName(part) : firePart);
                if (input.StationInteractHeld && state.phase == "battle" && !input.Typing && nowSec - _douseAtSec > ExtinguishInterval)
                {
                    _douseAtSec = nowSec;
                    TrySendAct(NavalActMessage.ActValues.Extinguish);
                }
                return;
            }

            // 2. Bàn điều khiển gần nhất
            int pick = -1;
            double pickD = 3.5;
            for (int k = 0; k < cls.Roles.Length; k++)
            {
                ShipRole r = cls.Roles[k];
                double d = JsMath.Hypot(local.X - r.Station.X, local.Z - r.Station.Z);
                if (d < pickD && Math.Abs(local.Y - r.Station.Y) <= 2.2)
                {
                    pickD = d;
                    pick = k;
                }
            }
            if (pick >= 0)
            {
                ShipRole r = cls.Roles[pick];
                string who = own.crew != null && own.crew.TryGetValue(pick.ToString(), out string occId) ? occId : "";
                PlayerState occ = (!string.IsNullOrEmpty(who) && state.players != null && state.players.TryGetValue(who, out PlayerState p)) ? p : null;
                if (occ != null && !occ.bot && occ.alive)
                {
                    prompt = Loc.Tr("{0}: {1} đang giữ", Loc.Tr(r.Name), occ.name);
                }
                else
                {
                    kind = "station";
                    station = pick;
                    prompt = occ != null && occ.alive ? Loc.Tr("[F]: vào vị trí {0} (máy nhường chỗ)", Loc.Tr(r.Name)) : Loc.Tr("[F]: vào vị trí {0}", Loc.Tr(r.Name));
                }
                return;
            }

            // 3. Đang bơi cạnh tàu mình
            if (me.y < 1.0 && !own.dive && Math.Abs(local.X) < cls.Beam * 0.5 + 10.0 && Math.Abs(local.Z) < cls.Length * 0.5 + 10.0)
            {
                kind = "board";
                prompt = Loc.Tr("[F]: leo lưới lên tàu");
            }
        }

        private void ApplyDeckCarryIfOnFoot(PlayerState me)
        {
            if (playerMotor == null || navalWorld == null || playerMotor.InVehicle || !me.alive) return;
            V3 feetWeb = new V3(playerMotor.State.Pos.X, playerMotor.State.Pos.Y - TenTides.Core.Movement.LocalKinematics.FEET_OFFSET, playerMotor.State.Pos.Z);
            var carry = NavalDeck.CarryAt(navalWorld.ClientShips, feetWeb);
            if (carry.HasValue)
            {
                playerMotor.State.Pos = playerMotor.State.Pos + carry.Value.delta;
                playerMotor.World?.SetPosition(playerMotor.State.Pos);
            }
        }

        private void ResolveGunAimPoint(ShipPose pose, ShipClass cls, NavalWeapon w, double aimYaw, double aimPitch, ShipState enemy, out double ax, out double az)
        {
            double cp = Math.Cos(aimPitch);
            double dx = Math.Sin(aimYaw) * cp;
            double dy = Math.Sin(aimPitch);
            double dz = Math.Cos(aimYaw) * cp;
            double camHeight = pose.Y + cls.Deck + 28.0;
            double flat = JsMath.Hypot(dx, dz);
            if (flat < 1e-6) flat = 1.0;

            double t = dy < -1e-3 ? -camHeight / dy : double.PositiveInfinity;
            ax = pose.X + dx * t;
            az = pose.Z + dz * t;
            double range = JsMath.Hypot(ax - pose.X, az - pose.Z);
            if (!double.IsFinite(t) || range > w.Range)
            {
                ax = pose.X + (dx / flat) * w.Range;
                az = pose.Z + (dz / flat) * w.Range;
            }

            _gunOnTarget = false;
            if (enemy != null && !enemy.sunk && !(enemy.cls == "submarine" && enemy.y < -4.0))
            {
                ShipPose ep = navalWorld?.GetShipPose(enemy.team) ?? new ShipPose(enemy.x, enemy.y, enemy.z, enemy.rotY);
                ShipClass ecls = NavalShips.Get(enemy.cls);
                double er = JsMath.Hypot(ep.X - pose.X, ep.Z - pose.Z);
                double shooterY = -(pose.Y + cls.Deck + 2.0);
                double elev = NavalGeometry.ShellElevation(w.Speed, Math.Min(er, w.Range), shooterY);
                double flight = double.IsFinite(elev) ? NavalGeometry.ShellTime(w.Speed, elev, Math.Min(er, w.Range)) : 0.0;

                double gx = ep.X, gz = ep.Z, tt = flight;
                for (int k = 0; k < 2; k++)
                {
                    gx = ep.X + Math.Sin(ep.RotY) * enemy.speed * tt;
                    gz = ep.Z + Math.Cos(ep.RotY) * enemy.speed * tt;
                    double r2 = JsMath.Hypot(gx - pose.X, gz - pose.Z);
                    double e2 = NavalGeometry.ShellElevation(w.Speed, Math.Min(r2, w.Range), shooterY);
                    if (double.IsFinite(e2)) tt = NavalGeometry.ShellTime(w.Speed, e2, Math.Min(r2, w.Range));
                }

                double d = JsMath.Hypot(ax - pose.X, az - pose.Z);
                double yaw = Math.Atan2(ax - pose.X, az - pose.Z);
                double sl = 2.0 * (d * NavalConst.GunRange + NavalConst.GunBase);
                double ss = 2.0 * (d * NavalConst.GunLateral + NavalConst.GunBaseLateral);
                double reach = ecls.Length * 0.35;

                double OffsetRatio(double px, double pz)
                {
                    double rx = gx - px, rz = gz - pz;
                    double along = rx * Math.Sin(yaw) + rz * Math.Cos(yaw);
                    double side = rx * Math.Cos(yaw) - rz * Math.Sin(yaw);
                    double a = along / (sl * 0.5 + reach);
                    double b = side / (ss * 0.5 + reach * 0.4);
                    return Math.Sqrt(a * a + b * b);
                }

                double off = OffsetRatio(ax, az);
                if (off < AimAssistFactor && er <= w.Range)
                {
                    double pull = Math.Min(1.0, 1.25 * (1.0 - off / AimAssistFactor));
                    ax += (gx - ax) * pull;
                    az += (gz - az) * pull;
                }
                _gunOnTarget = OffsetRatio(ax, az) < 1.0;
            }
        }

        private double ComputeTorpedoLeadYaw(ShipPose pose, double yaw, ShipState enemy)
        {
            if (enemy == null || enemy.sunk || (enemy.cls == "submarine" && enemy.y < -4.0)) return yaw;
            ShipPose ep = navalWorld?.GetShipPose(enemy.team) ?? new ShipPose(enemy.x, enemy.y, enemy.z, enemy.rotY);
            double sp = NavalWeapons.Of("torpedo").Speed;
            double gx = ep.X, gz = ep.Z;
            for (int k = 0; k < 4; k++)
            {
                double t = JsMath.Hypot(gx - pose.X, gz - pose.Z) / sp;
                gx = ep.X + Math.Sin(ep.RotY) * enemy.speed * t;
                gz = ep.Z + Math.Cos(ep.RotY) * enemy.speed * t;
            }
            if (JsMath.Hypot(gx - pose.X, gz - pose.Z) > NavalWeapons.Of("torpedo").Range) return yaw;
            double want = Math.Atan2(gx - pose.X, gz - pose.Z);
            return Math.Abs(NavalUtils.WrapAngle(want - yaw)) < TorpedoAssistRad ? want : yaw;
        }

        private void UpdateCamera(float dt, ShipState ship)
        {
            if (mainCamera == null) return;
            ShipClass cls = NavalShips.Get(ship.cls);
            ShipPose pose = navalWorld?.GetShipPose(_activeShipId) ?? new ShipPose(ship.x, ship.y, ship.z, ship.rotY);
            double aimYaw = GetAimYawWeb();
            double aimPitch = GetAimPitchWeb();
            double cp = Math.Cos(aimPitch);
            Vector3 lookDir = new Vector3((float)(-Math.Sin(aimYaw) * cp), (float)Math.Sin(aimPitch), (float)(Math.Cos(aimYaw) * cp)).normalized;

            Vector3 camPos;
            Vector3 lookTarget;
            Vector3 followPivot = NavalUtils.WebToUnityPos(pose.X, pose.Y + cls.Deck + 6.0, pose.Z);
            float rollDeg = 0f;

            if (!string.IsNullOrEmpty(_myUnitId))
            {
                Vector3 uPos = NavalUtils.WebToUnityPos(_unitPose.X, _unitPose.Y, _unitPose.Z);
                float back = _myUnitKind == "plane" ? 19f + Mathf.Max(0f, (float)(_unitPose.Speed - NavalConst.JetCruise) * 0.12f) : _myUnitKind == "missile" ? 8f : 16f;
                float up = _myUnitKind == "plane" ? 4.5f : _myUnitKind == "missile" ? 2.6f : 7f;
                float k = 1f - Mathf.Exp(-dt * (_myUnitKind == "plane" ? 7f : 12f));
                Vector3 targetOff = -lookDir * back + Vector3.up * up;
                _unitCamOffset = Vector3.Lerp(_unitCamOffset, targetOff, k);
                float wantLen = Mathf.Sqrt(back * back + up * up);
                if (_unitCamOffset.sqrMagnitude > 1e-4f) _unitCamOffset = _unitCamOffset.normalized * wantLen;

                camPos = uPos + _unitCamOffset;
                camPos.y = Mathf.Max(_myUnitKind == "gtorpedo" ? 3f : 0.8f, camPos.y);
                lookTarget = uPos + lookDir * 60f + Vector3.up * (_myUnitKind == "gtorpedo" ? 0f : up * 0.5f);
                followPivot = uPos;
                if (_myUnitKind == "plane")
                {
                    _unitCamRoll += ((float)_unitPose.Roll * 0.35f - _unitCamRoll) * (1f - Mathf.Exp(-dt * 5f));
                    rollDeg = _unitCamRoll * Mathf.Rad2Deg;
                }
            }
            else if (_activeRole == "aa")
            {
                ShipRole role = cls.Roles[_activeStation];
                V3 st = NavalGeometry.ShipToWorld(pose, role.Station.X, role.Station.Y, role.Station.Z);
                Vector3 stPos = NavalUtils.WebToUnityPos(st) + Vector3.up * 2.3f;
                camPos = stPos - lookDir * 3f;
                lookTarget = camPos + lookDir * 20f;
                followPivot = stPos;
            }
            else if (cls.Id == "submarine" && pose.Y < -2.0 && !(_activeStation == 0 && _lastZoom > 1f))
            {
                float dist = (float)(cls.Length * 0.45 + 8.0);
                Vector3 shipPos = NavalUtils.WebToUnityPos(pose.X, pose.Y, pose.Z);
                float y = Mathf.Clamp((float)(pose.Y + cls.Deck + 4.0 + Math.Sin(-aimPitch) * 14.0), (float)pose.Y - 16f, -1.6f);
                Vector3 horiz = new Vector3(-lookDir.x, 0f, -lookDir.z).normalized;
                camPos = new Vector3(shipPos.x + horiz.x * dist, y, shipPos.z + horiz.z * dist);
                lookTarget = camPos + lookDir * 20f;
                followPivot = shipPos;
            }
            else if (cls.Id == "submarine" && _activeStation == 0 && _lastZoom > 1f)
            {
                V3 eye = NavalGeometry.ShipToWorld(pose, 0.0, cls.Deck + 8.6, 9.5);
                Vector3 eyeU = NavalUtils.WebToUnityPos(eye);
                eyeU.y = Mathf.Max(eyeU.y, 1.2f);
                camPos = eyeU;
                lookTarget = eyeU + lookDir * 30f;
                followPivot = eyeU;
            }
            else if (_activeRole == "gunner" && _lastZoom > 1f)
            {
                V3 eye = NavalGeometry.ShipToWorld(pose, 0.0, DirectorHeight(cls), 0.0);
                Vector3 eyeU = NavalUtils.WebToUnityPos(eye);
                camPos = eyeU;
                lookTarget = eyeU + lookDir * 30f;
                followPivot = eyeU;
            }
            else
            {
                float dist = (float)(cls.Length * (_activeRole == "gunner" ? 0.7 : 0.6) + 20.0);
                float h = (float)(cls.Deck + (_activeRole == "gunner" ? 34.0 : 22.0));
                Vector3 target = NavalUtils.WebToUnityPos(pose.X, pose.Y + cls.Deck + 6.0, pose.Z);
                Vector3 horiz = new Vector3(-lookDir.x, 0f, -lookDir.z).normalized;
                float camY = Mathf.Max(4f, (float)(pose.Y + h + Math.Sin(-aimPitch) * 12.0));
                camPos = new Vector3(target.x + horiz.x * dist, camY, target.z + horiz.z * dist);
                lookTarget = camPos + lookDir * 30f;
                followPivot = target;
            }

            float baseFov = GameSettings.Current.fov;
            float wantFov = _lastZoom > 1f
                ? (2f * Mathf.Atan(Mathf.Tan(baseFov * Mathf.Deg2Rad * 0.5f) / _lastZoom) * Mathf.Rad2Deg)
                : baseFov + _lastPlaneFov;
            _currentFov += (wantFov - _currentFov) * Mathf.Min(1f, dt * 12f);

            CameraDirector dir = cameraDirector ?? CameraDirector.ResolveInstance();
            if (dir != null)
            {
                dir.SetRig(CameraMode.Naval, new CameraRigPose
                {
                    Position = camPos,
                    LookAt = lookTarget,
                    FollowPivot = followPivot,
                    RollDeg = rollDeg,
                    FovDeg = _currentFov,
                    ZoomFactor = _lastZoom,
                    Deocclude = false,
                });
            }
            else
            {
                mainCamera.transform.position = camPos;
                mainCamera.transform.LookAt(lookTarget);
                if (Mathf.Abs(rollDeg) > 0.001f)
                {
                    mainCamera.transform.Rotate(0f, 0f, rollDeg);
                }
                mainCamera.fieldOfView = _currentFov;
            }
        }

        private static double DirectorHeight(ShipClass cls)
        {
            double h = cls.Deck + 6.0;
            foreach (ShipBox b in cls.Boxes)
            {
                if (Math.Abs(b.Z) < cls.Length * 0.3 && Math.Abs(b.X) < cls.Beam * 0.4)
                {
                    h = Math.Max(h, b.Y + b.H * 0.5 + 3.0);
                }
            }
            return h;
        }

        private void BuildAndPublishHud(
            IslandState state, NavalState naval, PlayerState me,
            ShipState own, ShipState enemy, ShipState seatShip, ShipClass seatCls, NavalUnitState unit,
            string promptText, bool showDeckHint)
        {
            if (hudController == null) return;

            ShipState blue = naval.ships != null && naval.ships.TryGetValue("blue", out ShipState b) ? b : null;
            ShipState red = naval.ships != null && naval.ships.TryGetValue("red", out ShipState r) ? r : null;

            var snap = new NavalHudSnapshot
            {
                Active = state.phase == "battle" || state.phase == "prep",
                IsPrep = state.phase == "prep",
                TimeLeftSec = naval.timeLeft,
                MyTeam = me.team ?? "",
                Alive = me.alive,
                RespawnSec = (float)me.respawn,
                OwnSunk = own != null && own.sunk,
                BlueCard = MakeCard(blue, me.team),
                RedCard = MakeCard(red, me.team),
                PromptText = promptText ?? "",
                ShowDeckHint = showDeckHint,
                StationIndex = seatShip != null ? _activeStation : -1,
                ShowCrosshair = seatShip != null && me.alive,
            };

            if (own != null)
            {
                ShipClass ownCls = NavalShips.Get(own.cls);
                snap.ShowOwnPanel = true;
                snap.OwnHeader = Loc.Tr("{0} · {1} · máy {2}%", Loc.Tr(ownCls.Name), NavalUtils.Knots(own.speed), JsMath.Round(own.throttle * 100.0));
                snap.ShowFireWarning = own.fires != null && own.fires.Count > 0;

                _sb.Clear();
                foreach (ShipPart p in ownCls.Parts)
                {
                    if (p.Kind == "section") continue;
                    byte php = own.parts != null && own.parts.TryGetValue(p.Id, out byte v) ? v : (byte)100;
                    bool burning = own.fires != null && own.fires.ContainsKey(p.Id);
                    if (_sb.Length > 0) _sb.Append('\n');
                    _sb.Append(NavalUtils.PartName(p)).Append(": ").Append(php <= 0 ? Loc.Tr("HỎNG") : $"{php}%");
                    if (burning) _sb.Append(Loc.Tr(" [CHÁY]"));
                }
                snap.OwnPartsText = _sb.ToString();
            }

            if (seatShip != null && seatCls != null && _activeStation >= 0 && _activeStation < seatCls.Roles.Length)
            {
                ShipRole role = seatCls.Roles[_activeStation];
                snap.RoleName = Loc.Tr(role.Name);
                snap.RoleBrief = Loc.Tr(role.Brief);
                snap.ShowHelm = role.Helm && unit == null;
                snap.Throttle = (float)_throttle;
                snap.Rudder = (float)_rudder;
                snap.HelmSpeedText = Loc.Tr("{0} / tối đa {1}", NavalUtils.Knots(seatShip.speed), NavalUtils.Knots(seatCls.Speed));
                snap.IsSubmarine = seatCls.Id == "submarine";
                snap.SubAirPct = seatShip.air;
                snap.SubDiveText = seatShip.dive
                    ? Loc.Tr("Dưỡng khí {0}% · lặn sâu {1}/{2} m", seatShip.air, JsMath.Round(-seatShip.y), JsMath.Round(-seatShip.depth))
                    : Loc.Tr("Dưỡng khí {0}% · đang nổi (lặn tới {1} m)", seatShip.air, JsMath.Round(-seatShip.depth));

                if (unit != null && unit.kind == "plane")
                {
                    snap.IsPlane = true;
                    snap.SelectedOrd = _selectedOrd;
                    snap.OrdSummaryText = Loc.Tr("[1] Bom {0} · [2] Chùm {1} · [3] Ngư lôi {2} · [4] Rocket {3} (đang chọn: {4})", unit.bombs, unit.cluster, unit.torps, unit.rockets, _selectedOrd);
                    snap.StationLinesText = Loc.Tr("Máy bay {0} km/h · cao {1} m · máu {2}/{3}", JsMath.Round(_unitPose.Speed * 3.6), JsMath.Round(_unitPose.Y), unit.hp, NavalConst.UnitHp["plane"]);
                    snap.StationKeysText = Loc.Tr("Chuột: hướng bay · W/S: ga · Chuột trái: pháo 20 ly · 1-4: vũ khí · Chuột phải: thả/bắn · F: bỏ máy bay");
                }
                else if (unit != null)
                {
                    string uLabel = unit.kind == "missile" ? Loc.Tr("Tên lửa") : Loc.Tr("Ngư lôi dẫn đường");
                    snap.StationLinesText = Loc.Tr("{0} · {1} km/h", uLabel, JsMath.Round(_unitPose.Speed * 3.6)) + (unit.kind == "missile" ? Loc.Tr(" · cao {0} m", JsMath.Round(_unitPose.Y)) : "");
                    snap.StationKeysText = Loc.Tr("Chuột: lái vào tàu địch · Bấm chuột: thả cho tự dẫn");
                }
                else
                {
                    _sb.Clear();
                    if (Array.IndexOf(role.Weapons, "bbGun") >= 0 || Array.IndexOf(role.Weapons, "ddGun") >= 0)
                    {
                        _sb.Append(Loc.Tr("Tầm ngắm {0} m · đạn bay {1}s", JsMath.Round(_aimRange), _flightSec.ToString("F1")));
                        if (_gunOnTarget) _sb.Append(Loc.Tr(" · TRÚNG ĐIỂM ĐÓN"));
                    }
                    snap.StationLinesText = _sb.ToString();
                    snap.StationKeysText = role.Helm ? Loc.Tr("W/S: tay chuông · A/D: lái · X: dừng · Chuột trái: bắn · F: rời") : Loc.Tr("Chuột: ngắm · Chuột trái: bắn · Chuột phải: phóng to · F: rời");
                }
            }

            if (enemy != null && !enemy.sunk && mainCamera != null)
            {
                ShipPose ep = navalWorld?.GetShipPose(enemy.team) ?? new ShipPose(enemy.x, enemy.y, enemy.z, enemy.rotY);
                V3 from = own != null ? new V3(own.x, own.y, own.z) : NavalUtils.UnityToWebPos(mainCamera.transform.position);
                double dist = JsMath.Hypot(ep.X - from.X, ep.Z - from.Z);
                if (!(enemy.cls == "submarine" && enemy.y < -4.0 && dist > 260.0))
                {
                    Vector3 vp = mainCamera.WorldToViewportPoint(NavalUtils.WebToUnityPos(ep.X, ep.Y + NavalShips.Get(enemy.cls).Deck + 8.0, ep.Z));
                    snap.ShowEnemyMarker = true;
                    snap.EnemyFront = vp.z > 0f;
                    snap.EnemyX = vp.z > 0f ? vp.x : (vp.x < 0.5f ? 1f : 0f);
                    snap.EnemyY = vp.z > 0f ? (1f - vp.y) : 0.5f;
                    snap.EnemyDistMeters = (float)dist;
                }
            }

            hudController.SetSnapshot(in snap);
        }

        private static NavalShipCardData MakeCard(ShipState s, string myTeam)
        {
            if (s == null) return default;
            return new NavalShipCardData
            {
                Visible = true,
                IsMine = !string.IsNullOrEmpty(myTeam) && s.team == myTeam,
                Team = s.team ?? "",
                ClassName = Loc.Tr(NavalShips.Get(s.cls).Name),
                Hp = s.hp,
                MaxHp = s.maxHp,
                Sunk = s.sunk,
                FireCount = s.fires != null ? s.fires.Count : 0,
                Diving = s.cls == "submarine" && s.y < -4.0,
                HasDecoy = s.decoy > 0.0,
            };
        }

        private void StepTelegraph(int delta)
        {
            double[] steps = NavalUtils.TelegraphSteps;
            int idx = 0;
            while (idx < steps.Length && steps[idx] < _throttle - 1e-3) idx++;
            if (idx >= steps.Length) idx = steps.Length - 1;
            int next = Math.Clamp(idx + delta, 0, steps.Length - 1);
            _throttle = steps[next];
        }

        private void InitPredictedShip(ShipState s, ShipClass cls)
        {
            _predShip = new ShipSim
            {
                Team = s.team,
                Cls = cls,
                X = s.x,
                Y = s.y,
                Z = s.z,
                RotY = s.rotY,
                Speed = s.speed,
                Hp = s.hp,
                MaxHp = s.maxHp,
                Sunk = s.sunk,
                Dive = s.dive,
                Depth = s.depth,
            };
            _hasPredShip = true;
            SyncPredShipFromState(s, cls);
        }

        private void SyncPredShipFromState(ShipState s, ShipClass cls)
        {
            if (!_hasPredShip || _predShip == null) InitPredictedShip(s, cls);
            _predShip.Sunk = s.sunk;
            _predShip.Hp = s.hp;
            if (s.parts != null)
            {
                foreach (KeyValuePair<string, byte> kv in s.parts) _predShip.SetPart(kv.Key, kv.Value);
            }
        }

        private NavalUnitState FindActiveOwnedUnit(NavalState naval, string myId, out string unitId)
        {
            unitId = "";
            if (naval?.units == null || string.IsNullOrEmpty(myId)) return null;
            foreach (string rid in new List<string>(_releasedUnits))
            {
                if (!naval.units.ContainsKey(rid)) _releasedUnits.Remove(rid);
            }
            foreach (KeyValuePair<string, NavalUnitState> kv in naval.units)
            {
                NavalUnitState u = kv.Value;
                if (u != null && u.owner == myId && !u.auto && !_releasedUnits.Contains(kv.Key) &&
                    (u.kind == "missile" || u.kind == "gtorpedo" || u.kind == "plane"))
                {
                    unitId = kv.Key;
                    return u;
                }
            }
            return null;
        }

        private double GetAimYawWeb()
        {
            return lookController != null ? -lookController.SmoothedYawDeg * Mathf.Deg2Rad : 0.0;
        }

        private double GetAimPitchWeb()
        {
            return lookController != null ? -lookController.SmoothedPitchDeg * Mathf.Deg2Rad : 0.0;
        }

        private void HandleCorrect(Net.CorrectMessage msg)
        {
            if (msg == null || !_hasPredShip || _predShip == null) return;
            if (msg.deck != null && msg.deck.ship == _activeShipId) return;
            _predShip.X = msg.x;
            _predShip.Y = msg.y;
            _predShip.Z = msg.z;
            _predShip.Speed = 0.0;
        }

        private void ExitStationState()
        {
            bool wasActive = !string.IsNullOrEmpty(_activeShipId);
            _activeShipId = "";
            _activeStation = -1;
            _activeRole = "";
            _myUnitId = "";
            _myUnitKind = "";
            _hasPredShip = false;
            _predShip = null;

            if (playerMotor != null) playerMotor.InVehicle = false;
            (cameraDirector ?? CameraDirector.ResolveInstance())?.ClearMode(CameraMode.Naval);
            if (wasActive)
            {
                navalWorld?.ClearLocalShipOverride();
                navalWorld?.ClearLocalUnitOverride();
                if (cameraDirector == null && mainCamera != null) mainCamera.fieldOfView = GameSettings.Current.fov;
            }
        }

        private void EnsureInput()
        {
            if (_input == null)
            {
                _input = new NavalInputWrapper();
                _ownsInput = true;
            }
        }

        // ------------------------------------------------------------------ Validated Outbound Messages

        public bool TrySendStation(int station)
        {
            var msg = new NavalStationMessage { station = station };
            return ValidateAndSend(MessageNames.NavalStation, MessageValidator.Validate(msg), msg.ToWire());
        }

        public bool TrySendHelm(double throttle, double rudder, bool? dive = null, double? depth = null)
        {
            var msg = new NavalHelmMessage
            {
                throttle = Math.Clamp(throttle, -1.0, 1.0),
                rudder = Math.Clamp(rudder, -1.0, 1.0),
                dive = dive,
                depth = depth.HasValue ? Math.Clamp(depth.Value, -60.0, 0.0) : (double?)null,
            };
            return ValidateAndSend(MessageNames.NavalHelm, MessageValidator.Validate(msg), msg.ToWire());
        }

        public bool TrySendAim(double yaw, double pitch, double? x = null, double? z = null)
        {
            var msg = new NavalAimMessage
            {
                yaw = yaw,
                pitch = Math.Clamp(pitch, -1.6, 1.6),
                x = x,
                z = z,
            };
            return ValidateAndSend(MessageNames.NavalAim, MessageValidator.Validate(msg), msg.ToWire());
        }

        public bool TrySendFire(string weapon, double yaw, double pitch, double? x = null, double? z = null)
        {
            var msg = new NavalFireMessage
            {
                weapon = weapon ?? "",
                yaw = yaw,
                pitch = Math.Clamp(pitch, -1.6, 1.6),
                x = x,
                z = z,
            };
            return ValidateAndSend(MessageNames.NavalFire, MessageValidator.Validate(msg), msg.ToWire());
        }

        public bool TrySendUnit(string id, in UnitPose pose)
        {
            var msg = new NavalUnitMessage
            {
                id = id ?? "",
                x = pose.X,
                y = pose.Y,
                z = pose.Z,
                yaw = pose.Yaw,
                pitch = Math.Clamp(pose.Pitch, -1.6, 1.6),
                roll = Math.Clamp(pose.Roll, -3.2, 3.2),
                speed = Math.Clamp(pose.Speed, 0.0, 400.0),
            };
            return ValidateAndSend(MessageNames.NavalUnit, MessageValidator.Validate(msg), msg.ToWire());
        }

        public bool TrySendAct(string act)
        {
            var msg = new NavalActMessage { act = act ?? "" };
            return ValidateAndSend(MessageNames.NavalAct, MessageValidator.Validate(msg), msg.ToWire());
        }

        private bool ValidateAndSend(string msgName, string err, Dictionary<string, object> wire)
        {
            if (err != null)
            {
                Debug.LogError($"[Naval] Invalid '{msgName}' message blocked: {err}");
                return false;
            }
            OnOutboundMessageValidated?.Invoke(msgName, msgName);
            if (netClient != null && netClient.IsConnected)
            {
                _ = netClient.Room.Send(msgName, wire);
            }
            return true;
        }
    }
}
