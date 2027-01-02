using System;
using System.Collections.Generic;
using TenTides.Audio;
using TenTides.Core;
using TenTides.Core.Combat;
using TenTides.Core.Fire;
using TenTides.Core.MapGen;
using TenTides.Core.Movement;
using TenTides.Core.Protocol;
using TenTides.Core.Weapons;
using TenTides.Input;
using TenTides.Map;
using TenTides.Net;
using TenTides.Net.Schema;
using TenTides.Player;
using TenTides.Settings;
using TenTides.Core.Water;
using UnityEngine;
using UnityEngine.InputSystem;
using ProtoFireMessage = TenTides.Core.Protocol.FireMessage;
using CoreFireMessage = TenTides.Core.Fire.FireMessage;

namespace TenTides.Weapons
{
    /// <summary>
    /// Điều phối hệ thống súng cục bộ trên người chơi: đọc loadout từ KitState,
    /// điều khiển FireTrigger/FireShot/FireRecoil, gửi gói "fire"/"reload"/"switchSlot"/"drop"
    /// đã qua MessageValidator, cập nhật ViewModel & FX pool, phát sự kiện OnHitConfirmed(kind, dmg).
    /// </summary>
    [DefaultExecutionOrder(50)]
    public sealed partial class WeaponController : MonoBehaviour
    {
        private const int MaxShotLogHistory = 32;

        [Header("References")]
        [SerializeField] private NetClient netClient;
        [SerializeField] private PlayerMotor playerMotor;
        [SerializeField] private RoomMapLoader roomMapLoader;
        [SerializeField] private RemotePlayers remotePlayers;
        [SerializeField] private WeaponDatabase database;
        [SerializeField] private WeaponViewModel viewModel;
        [SerializeField] private WeaponFxPool fxPool;
        [SerializeField] private Camera mainCamera;

        [Header("Offline Fallback (only when not connected)")]
        [SerializeField] private bool enableOfflineFallback = false;
        [SerializeField] private string offlineWeaponId = "m416";
        [SerializeField] private string offlineSightId = "";
        [SerializeField] private string offlineAtts = "";

        private readonly FireState _fireState = new FireState();
        private readonly FireStance _stance = new FireStance();
        private readonly LookState _recoilLook = new LookState();
        private readonly FrameInput _frameInput = new FrameInput();
        private readonly ShotRequest _shotRequest = new ShotRequest();
        private readonly System.Random _rng = new System.Random();

        private readonly ProtoFireMessage _reusableFireMsg = new ProtoFireMessage();
        private readonly double[] _reusableOrigin = new double[3];
        private readonly double[][] _reusableRays = new double[12][];
        private readonly ProtoFireMessage.HitsItem[] _reusableHits = new ProtoFireMessage.HitsItem[12];
        private readonly Queue<double> _pendingClientMarks = new Queue<double>();
        private readonly HitSoundGate _hitSoundGate = new HitSoundGate();
        private readonly string[] _cycleSlotsBuffer = new string[3];

        private WeaponTables _tables;
        private UnityShotWorld _shotWorld;
        private float _currentFov = 60f;
        private double _swapAtMs = -1e9;
        private double _swapDurSec = 0.55;
        private string _lastSwapSlot = "";
        private string _lastSwapWeapon = "";
        private float _lastLandState;
        private int _offlineMag = 30;
        private int _offlineReserve = 120;

        // Thống kê phục vụ kiểm tra Play mode & chẩn đoán.
        public int ShotsFired { get; private set; }
        public int ShotsSentToServer { get; private set; }
        public int ShotsValidationFailed { get; private set; }
        public int ServerHitsConfirmed { get; private set; }
        public int ServerRejectedCount { get; private set; }
        public string LastRejectReason { get; private set; } = "";
        public string ActiveSlot => _fireState.Gun.Slot;
        public string ActiveWeaponId => _fireState.Gun.Weapon;
        public int ActiveMag => _fireState.Gun.Mag;
        public WeaponTables Tables => _tables;
        public WeaponDatabase Database => database;
        public FireState FireState => _fireState;
        public FireStance Stance => _stance;

        /// <summary>Sự kiện xác nhận trúng/hạ gục từ server (kind: "body"|"head"|"kill", dmg: sát thương).</summary>
        public event Action<string, int> OnHitConfirmed;

        private void Awake()
        {
            if (netClient == null) netClient = FindFirstObjectByType<NetClient>();
            if (playerMotor == null) playerMotor = GetComponent<PlayerMotor>() ?? FindFirstObjectByType<PlayerMotor>();
            if (roomMapLoader == null) roomMapLoader = FindFirstObjectByType<RoomMapLoader>();
            if (remotePlayers == null) remotePlayers = FindFirstObjectByType<RemotePlayers>();
            if (mainCamera == null) mainCamera = Camera.main;

            for (int i = 0; i < _reusableRays.Length; i++)
            {
                _reusableRays[i] = new double[3];
            }
            for (int i = 0; i < _reusableHits.Length; i++)
            {
                _reusableHits[i] = new ProtoFireMessage.HitsItem();
            }

            _tables = database != null ? database.Tables : WeaponTables.LoadDefault();
            _shotWorld = new UnityShotWorld(
                playerMotor != null ? playerMotor.transform : null,
                remotePlayers != null ? remotePlayers.transform : null);

            if (viewModel == null)
            {
                viewModel = GetComponentInChildren<WeaponViewModel>(true);
                if (viewModel == null)
                {
                    var vmGo = new GameObject("WeaponViewModel");
                    vmGo.transform.SetParent(transform, false);
                    viewModel = vmGo.AddComponent<WeaponViewModel>();
                }
            }
            viewModel.Initialize(database, _tables, mainCamera);

            if (fxPool == null)
            {
                fxPool = FindFirstObjectByType<WeaponFxPool>();
                if (fxPool == null)
                {
                    var fxGo = new GameObject("WeaponFxPool");
                    fxPool = fxGo.AddComponent<WeaponFxPool>();
                }
            }
            fxPool.Initialize(database);

            _currentFov = GameSettings.Current.fov;
        }

        private void OnEnable()
        {
            if (netClient != null)
            {
                netClient.OnHitReceived += HandleServerHit;
                netClient.OnShotReceived += HandleRemoteShot;
                netClient.OnRejectedReceived += HandleServerRejected;
                BindCaptionFeed(netClient); // U4-ACCESS: WeaponController.Captions.cs
            }
        }

        private void OnDisable()
        {
            if (netClient != null)
            {
                netClient.OnHitReceived -= HandleServerHit;
                netClient.OnShotReceived -= HandleRemoteShot;
                netClient.OnRejectedReceived -= HandleServerRejected;
            }
        }

        private void Update()
        {
            if (_tables == null || playerMotor == null)
            {
                return;
            }

            double nowMs = Time.realtimeSinceStartupAsDouble * 1000.0;
            float dt = Mathf.Min(Time.deltaTime, 0.05f);

            _shotWorld.SyncMap(roomMapLoader != null ? roomMapLoader.CurrentMap : null);
            TickWeaponAudio(nowMs); // AUD-GUNS: WeaponController.Audio.cs
            TickOutfitSleeves(nowMs); // WeaponController.Outfit.cs
            TickWorldCaptions(nowMs); // U4-ACCESS: WeaponController.CaptionsWorld.cs

            bool connected = netClient != null && netClient.IsConnected;
            PlayerState me = null;
            bool hasMe = netClient != null && netClient.TryGetMyServerPlayer(out me) && me != null && me.kit != null;
            bool alive = hasMe ? (me.alive && string.IsNullOrEmpty(me.vehicle)) : !connected && enableOfflineFallback;

            string slot = "";
            string weaponId = "";
            string sightId = "";
            string atts = "";
            int serverMag = 0;
            int reserve = 0;
            bool kitReloading = false;

            if (hasMe)
            {
                KitState k = me.kit;
                slot = k.active ?? "";
                if (IsGunSlot(slot))
                {
                    weaponId = GetSlotWeapon(k, slot);
                    serverMag = GetSlotMag(k, slot);
                    sightId = GetSlotSight(k, slot);
                    atts = GetSlotAtts(k, slot);
                }
                kitReloading = k.reloading;
                if (!string.IsNullOrEmpty(weaponId) && _tables.Catalog.Weapons.TryGetValue(weaponId, out WeaponDef wDef))
                {
                    if (k.ammo != null && k.ammo.TryGetValue(wDef.Ammo, out ushort ammoCount))
                    {
                        reserve = ammoCount;
                    }
                }
            }
            else if (!connected && enableOfflineFallback)
            {
                slot = "primary1";
                weaponId = offlineWeaponId;
                sightId = offlineSightId;
                atts = offlineAtts;
                serverMag = _offlineMag;
                reserve = _offlineReserve;
            }

            WeaponDef def = !string.IsNullOrEmpty(weaponId) && _tables.Catalog.Weapons.TryGetValue(weaponId, out WeaponDef foundDef)
                ? foundDef
                : null;
            AttachmentStats eff = FittedStats(def, atts); // WeaponController.Gc.cs: nhớ kết quả, không dựng List mới mỗi khung
            WoundHudStep(); // WeaponController.Wounds.cs

            // Tốc độ di chuyển theo súng đang cầm -> PlayerMotor.
            playerMotor.GunSpeed = def != null ? def.Speed : 1.0;

            // Xử lý phím đổi súng, nạp, inspect, drop, chỉnh thước ngắm.
            HandleInputActions(nowMs, me, def, sightId, eff, serverMag, reserve, alive, connected);
            HealStep(nowMs, me); // hook WeaponController.Heal.cs
            LightStep(nowMs, me, atts, alive); // WeaponController.Light.cs

            // Rải giật vào LookController mỗi khung.
            StepRecoilFrame(dt, nowMs, def);

            if (!alive)
            {
                _stance.Aiming = false;
                _stance.AdsT = 0f;
                _fireState.Input.Held = false;
                _fireState.Input.Pressed = false;
                _fireState.Input.PressedAt = 0.0;
                _fireState.Input.FireAfterReload = false;
                playerMotor.SetWeaponAimOverride(false, null);
                return;
            }

            // Theo dõi đổi súng để chạy hoạt ảnh rút súng.
            if (_lastSwapSlot != slot || _lastSwapWeapon != weaponId)
            {
                _lastSwapSlot = slot;
                _lastSwapWeapon = weaponId;
                _swapAtMs = nowMs;
                _swapDurSec = FireConst.SwapDuration(slot, def);
                _stance.Zero = def != null ? Fitting.ZeroRange(def, sightId, _tables.Catalog).Base : 100.0;
                if (Application.isPlaying && !string.IsNullOrEmpty(weaponId)) AudioEngine.Instance?.PlaySample("mech_swap", bus: Bus.Weapons, volume: 0.55f, priority: VoicePriority.Self);
            }

            // Cập nhật FireStance từ PlayerMotor.
            KinematicState ks = playerMotor.State;
            double hSpeed = Math.Sqrt(ks.Vx * ks.Vx + ks.Vz * ks.Vz);
            bool sprinting = playerMotor.Input != null && playerMotor.Input.Player.Sprint.IsPressed() && hSpeed > LocalKinematics.BATTLE_WALK + 0.5 && !ks.Crouching && !ks.Prone;
            _stance.Crouching = ks.Crouching;
            _stance.Prone = ks.Prone;
            _stance.Moving = hSpeed > 0.35 || ks.Slide != null;
            _stance.Sprinting = sprinting;
            _stance.Airborne = !ks.Grounded && !ks.Swimming;
            _stance.Speed = hSpeed;
            _stance.Lean = ks.Lean;
            _stance.Scoped = !string.IsNullOrEmpty(sightId) && _tables.Catalog.Sights.TryGetValue(sightId, out SightDef sDef) && sDef.Scope;
            _stance.Zoom = def != null ? Fitting.ZoomOf(def, sightId, _tables.Catalog) : 1.0;
            bool forceFirstPersonOnAim = _stance.Aiming && (_stance.Scoped || !string.IsNullOrEmpty(sightId));
            bool effectiveFp = playerMotor.IsFirstPerson || forceFirstPersonOnAim;
            _stance.FirstPerson = effectiveFp;

            // Cò súng & Input.
            bool fireHeld = playerMotor.ReadFireHeld();
            if (playerMotor.Input != null && playerMotor.Input.Player.Fire.WasPressedThisFrame())
            {
                _fireState.Input.Pressed = true;
                _fireState.Input.PressedAt = nowMs;
            }
            _fireState.Input.Held = fireHeld;
            WoundGate(nowMs, me, def, connected); // WeaponController.Wounds.cs

            bool reloadRequestedThisFrame = playerMotor.Input != null && playerMotor.Input.Player.Reload.WasPressedThisFrame();
            if (reloadRequestedThisFrame)
            {
                _fireState.Input.ReloadAt = nowMs;
            }

            _frameInput.Now = nowMs;
            _frameInput.Dt = dt;
            _frameInput.Kind = (string.IsNullOrEmpty(slot) || IsGunSlot(slot)) ? SlotKind.Gun : SlotKind.Gadget;
            _frameInput.Slot = slot;
            _frameInput.WeaponId = weaponId;
            _frameInput.Sight = sightId;
            _frameInput.Def = def;
            _frameInput.ServerMag = serverMag;
            _frameInput.KitReloading = kitReloading;
            _frameInput.AimIntent = !viewModel.BagOpen && playerMotor.ReadAimIntent(); // đang mở túi đồ thì không ngắm (kể cả ngắm kiểu bật/tắt)
            _frameInput.Stance = _stance;
            _frameInput.AttSpread = eff != null ? eff.Spread : 1.0;

            SetReloadContext(def, eff, slot, serverMag, reserve, nowMs, connected); // WeaponController.Gc.cs (thay hàm cục bộ có closure)

            FireAction action = FireTrigger.Frame(_fireState, _frameInput, TryReloadDelegate, out _);

            playerMotor.SetWeaponAimOverride(_stance.Aiming, forceFirstPersonOnAim ? true : (bool?)null);

            if (action == FireAction.Fired && def != null && eff != null)
            {
                ExecuteFire(nowMs, def, eff, me, connected);
            }
            else if (action == FireAction.DryFire && Application.isPlaying)
            {
                AudioEngine.Instance?.PlaySample("mech_dryfire", bus: Bus.Weapons, volume: 0.5f, priority: VoicePriority.Self);
            }
        }

        private void LateUpdate()
        {
            if (_tables == null || playerMotor == null)
            {
                return;
            }

            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            double nowMs = Time.realtimeSinceStartupAsDouble * 1000.0;
            float nowSec = (float)(nowMs / 1000.0);

            Camera cam = mainCamera != null ? mainCamera : Camera.main;
            if (cam == null)
            {
                return;
            }

            // Áp dụng cú hất màn hình (punch) lên camera sau khi PlayerMotor.LateUpdate đã đặt vị trí mắt.
            RecoilState r = _fireState.Recoil;
            if (r.PunchPitch != 0.0 || r.PunchYaw != 0.0 || r.PunchRoll != 0.0)
            {
                cam.transform.Rotate((float)(r.PunchPitch * Mathf.Rad2Deg), (float)(r.PunchYaw * Mathf.Rad2Deg), (float)(r.PunchRoll * Mathf.Rad2Deg), Space.Self);
            }
            FeelApplyView(cam, dt); // gun-feel: WeaponController.Feel.cs (ghi tư thế nhắm sạch + đá camera)

            // Cập nhật FOV mượt theo AdsT + zoom ống ngắm, đồng thời cập nhật độ nhạy chuột trong LookController.
            double adsK = _stance.AdsT * _stance.AdsT * (3.0 - 2.0 * _stance.AdsT);
            double adsFull = _stance.Scoped ? _stance.Zoom : Math.Max(1.15, _stance.Zoom);
            double mag = adsK > 0.0 ? Math.Pow(adsFull, adsK) : 1.0;
            if (playerMotor.LookController != null)
            {
                playerMotor.LookController.SetAimZoom((float)(adsK > 0.0 ? mag : 1.0));
            }
            float baseFov = GameSettings.Current.fov;
            float wantFov = mag > 1.0
                ? (float)(2.0 * Math.Atan(Math.Tan(baseFov * Mathf.Deg2Rad * 0.5) / mag) * Mathf.Rad2Deg)
                : baseFov;
            _currentFov += (wantFov - _currentFov) * Mathf.Min(1f, dt * (adsK > 0.0 ? 40f : 12f));
            if (Mathf.Abs(cam.fieldOfView - _currentFov) > 0.01f)
            {
                cam.fieldOfView = _currentFov;
            }

            // Cập nhật ViewModel góc nhìn thứ nhất.
            string wId = _fireState.Gun.Weapon;
            WeaponDef def = !string.IsNullOrEmpty(wId) && _tables.Catalog.Weapons.TryGetValue(wId, out WeaponDef wd) ? wd : null;
            string atts = "";
            bool alive = true;
            if (netClient != null && netClient.TryGetMyServerPlayer(out PlayerState me) && me != null)
            {
                alive = me.alive && string.IsNullOrEmpty(me.vehicle) && !playerMotor.PreviewSeated;
                if (me.kit != null) atts = GetSlotAtts(me.kit, _fireState.Gun.Slot);
            }
            else if (netClient != null && netClient.IsConnected)
            {
                alive = false;
            }

            AttachmentStats eff = FittedStats(def, atts); // WeaponController.Gc.cs: nhớ kết quả, không dựng List mới mỗi khung
            atts = LampAtts(atts); // -tt-light (WeaponController.Light.cs)
            Flashlight.LocalFirstPerson = playerMotor.EffectiveFirstPerson;
            viewModel.LampOn = _lightShown && alive && playerMotor.EffectiveFirstPerson;
            float wallFactor = def != null
                ? viewModel.MeasureWallRaiseFactor(cam.transform.position, cam.transform.forward, def.Id, _shotWorld.WorldMask)
                : 0f;

            float yawDeg = playerMotor.LookController != null ? playerMotor.LookController.SmoothedYawDeg : cam.transform.eulerAngles.y;
            float pitchDeg = playerMotor.LookController != null ? playerMotor.LookController.SmoothedPitchDeg : 0f;

            if (viewModel.ArmsRig != null) viewModel.ArmsRig.Wounds = WoundBits; // mất tay: ẩn tay, cầm một tay
            viewModel.UpdateViewModel(
                nowMs,
                HitStopDt(nowMs, Time.deltaTime), // hitstop: WeaponController.HitStop.cs
                alive,
                playerMotor.EffectiveFirstPerson,
                def,
                _fireState.Gun.Sight,
                atts,
                _fireState.Gun.Mag,
                _fireState,
                _stance,
                playerMotor.FeetPosition,
                yawDeg,
                pitchDeg,
                _swapAtMs,
                _swapDurSec,
                wallFactor,
                eff != null && eff.Flashless);
            WoundViewPose(nowMs, Time.deltaTime); // WeaponController.Wounds.cs

            StepImpacts(nowMs / 1000.0); // B-GUN-1: phát va chạm tới giờ (WeaponController.Impacts.cs)
            fxPool?.Step(nowSec, Time.deltaTime, cam.transform.position, _shotWorld.WorldMask);
            FeelLateUpdate(dt, nowMs); // gun-feel: WeaponController.Feel.cs (nòng nóng, FeelBus)
        }

        private void HandleInputActions(
            double nowMs,
            PlayerState me,
            WeaponDef def,
            string sightId,
            AttachmentStats eff,
            int serverMag,
            int reserve,
            bool alive,
            bool connected)
        {
            TenTidesInput input = playerMotor.Input;
            if (input == null || !alive) return;

            if (input.Player.Inspect.WasPressedThisFrame())
            {
                viewModel.RequestOrToggleInspect();
            }

            if (input.Player.Drop.WasPressedThisFrame())
            {
                viewModel.CancelInspect();
                if (connected)
                {
                    netClient.Room?.Send(MessageNames.Drop);
                }
            }

            // Chỉnh thước ngắm PageUp/PageDown.
            if (def != null && (input.Player.ZeroUp.WasPressedThisFrame() || input.Player.ZeroDown.WasPressedThisFrame()))
            {
                Fitting.ZeroRangeResult zr = Fitting.ZeroRange(def, sightId, _tables.Catalog);
                double delta = input.Player.ZeroUp.WasPressedThisFrame() ? 100.0 : -100.0;
                _stance.Zero = Math.Max(zr.Base, Math.Min(zr.Max, _stance.Zero + delta));
                if (_stance.Zero < 100.0) _stance.Zero = zr.Base;
            }

            // Đổi súng: 1/2/3/X hoặc lăn chuột.
            if (input.Player.Slot1.WasPressedThisFrame()) SwitchToSlot("primary1", me?.kit, connected);
            else if (input.Player.Slot2.WasPressedThisFrame()) SwitchToSlot("primary2", me?.kit, connected);
            else if (input.Player.Slot3.WasPressedThisFrame()) SwitchToSlot("pistol", me?.kit, connected);
            else if (input.Player.Holster.WasPressedThisFrame()) SwitchToSlot("", me?.kit, connected);
            else
            {
                float scroll = input.Player.CycleWeapon.ReadValue<float>();
                if (Mathf.Abs(scroll) > 0.1f && me?.kit != null)
                {
                    CycleGunSlot(scroll > 0f ? 1 : -1, me.kit, connected);
                }
            }

            // Phím bấm khác huỷ inspect.
            if (viewModel.IsInspecting && (input.Player.Reload.WasPressedThisFrame() || input.Player.Sprint.WasPressedThisFrame()))
            {
                viewModel.CancelInspect();
            }
        }

        private void CycleGunSlot(int step, KitState kit, bool connected)
        {
            int count = 0;
            if (!string.IsNullOrEmpty(kit.primary1)) _cycleSlotsBuffer[count++] = "primary1";
            if (!string.IsNullOrEmpty(kit.primary2)) _cycleSlotsBuffer[count++] = "primary2";
            if (!string.IsNullOrEmpty(kit.pistol)) _cycleSlotsBuffer[count++] = "pistol";
            if (count == 0) return;

            int cur = -1;
            for (int i = 0; i < count; i++)
            {
                if (_cycleSlotsBuffer[i] == kit.active) { cur = i; break; }
            }
            int next = (cur + step + count) % count;
            SwitchToSlot(_cycleSlotsBuffer[next], kit, connected);
        }

        private void SwitchToSlot(string slot, KitState kit, bool connected)
        {
            if (connected && kit != null && !string.IsNullOrEmpty(slot) && IsGunSlot(slot) && string.IsNullOrEmpty(GetSlotWeapon(kit, slot)))
            {
                return;
            }

            viewModel.CancelInspect();
            FireTrigger.CancelOnSwitch(_fireState);

            if (connected && netClient.Room != null)
            {
                var sw = new SwitchMessage { slot = slot };
                string err = MessageValidator.Validate(sw);
                if (err == null)
                {
                    _ = netClient.Room.Send(MessageNames.SwitchSlot, sw.ToWire());
                }
                else
                {
                    Debug.LogError($"[Weapons] SwitchMessage invalid: {err}");
                }
            }
        }

        private void StepRecoilFrame(float dt, double nowMs, WeaponDef def)
        {
            LookController lc = playerMotor.LookController;
            if (lc != null)
            {
                _recoilLook.Pitch = lc.RawPitchDeg * Mathf.Deg2Rad;
                _recoilLook.Yaw = -lc.RawYawDeg * Mathf.Deg2Rad;
            }

            double prevPitch = _recoilLook.Pitch;
            double prevYaw = _recoilLook.Yaw;
            double rpm = def != null ? def.Rpm : 0.0;

            FireRecoil.UpdateFrame(
                _fireState.Recoil,
                _recoilLook,
                dt,
                nowMs,
                _fireState.Gun.LastShot,
                rpm,
                p => Math.Clamp(p, -77.35 * Mathf.Deg2Rad, 77.35 * Mathf.Deg2Rad));

            if (lc != null && (_recoilLook.Pitch != prevPitch || _recoilLook.Yaw != prevYaw))
            {
                lc.SetAngles((float)(-_recoilLook.Yaw * Mathf.Rad2Deg), (float)(_recoilLook.Pitch * Mathf.Rad2Deg), snap: false);
            }
        }

        /// <summary>Chỉ pha battle mới có sát thương, nên chỉ lúc đó gói bắn mới được báo trúng (BattleRoom.shootRays).</summary>
        /// <summary>Vết đạn theo vật liệu: dò splatmap nếu là terrain (cát/bùn/cỏ/đá), còn lại theo BoxMat của khối trúng.</summary>
        private DecalKind BulletDecalFor(Collider col, Vector3 hitPoint = default)
        {
            LoadedMap map = roomMapLoader != null ? roomMapLoader.CurrentMap : null;
            if (col is TerrainCollider) return TerrainDecalFor(map, hitPoint);
            BoxPlacement[] boxes = map?.Placements?.boxes;
            if (boxes != null && map.TryGetBoxIndex(col, out int i) && i >= 0 && i < boxes.Length) return BulletDecalForMat(boxes[i].mat);
            return DecalKind.BulletConcrete;
        }

        // Một nguồn duy nhất cho bảng vật liệu → lỗ đạn (bao cát ra vân cát).
        public static DecalKind BulletDecalForMat(string mat) => DecalVariants.BulletKindForMat(mat);

        public static bool HitClaimsAllowed(string phase) => phase == "battle";

        private void ExecuteFire(double nowMs, WeaponDef def, AttachmentStats eff, PlayerState me, bool connected)
        {
            Camera cam = mainCamera != null ? mainCamera : Camera.main;
            if (cam == null) return;

            // Hướng nhìn đã trừ bớt 70% punch (Shooter.tsx dòng 633-637).
            // gun-feel: dùng tư thế camera SẠCH (không gồm đá camera giả và rung Cinemachine) để cảm giác không đổi đường đạn.
            FeelAimPose(cam, out Vector3 aimPosUnity, out Quaternion aimRot);
            Vector3 fwdUnity = aimRot * Vector3.forward;
            RecoilState rec = _fireState.Recoil;
            if (rec.PunchPitch != 0.0 || rec.PunchYaw != 0.0)
            {
                Quaternion undo = Quaternion.AngleAxis((float)(-rec.PunchYaw * FireConst.PunchBulletCut * Mathf.Rad2Deg), aimRot * Vector3.up)
                    * Quaternion.AngleAxis((float)(-rec.PunchPitch * FireConst.PunchBulletCut * Mathf.Rad2Deg), aimRot * Vector3.right);
                fwdUnity = (undo * fwdUnity).normalized;
            }

            Vector3 camPosUnity = aimPosUnity;
            Vector3 feetUnity = playerMotor.FeetPosition;

            _shotRequest.Def = def;
            _shotRequest.Eff = eff;
            _shotRequest.Stance = _stance;
            _shotRequest.CamPos = new V3(-camPosUnity.x, camPosUnity.y, camPosUnity.z);
            _shotRequest.Fwd = new V3(-fwdUnity.x, fwdUnity.y, fwdUnity.z);
            _shotRequest.LocalPos = new V3(-feetUnity.x, feetUnity.y, feetUnity.z);
            _shotRequest.HeldMuzzle = null;
            _shotRequest.Now = nowMs;
            _shotRequest.World = _shotWorld;
            _shotRequest.Enemies = _shotWorld.CollectEnemies(netClient, netClient != null ? netClient.MyPlayerId : "", me?.team ?? "");

            ShotResult res = FireShot.Fire(_fireState, _shotRequest, () => _rng.NextDouble());
            ShotsFired++;
            FeelOnFired(nowMs, def, res); // gun-feel: WeaponController.Feel.cs (đá camera, rung vai, nòng nóng, khuếch giật ngắm)

            // Server chỉ tính sát thương trong pha battle (BattleRoom.shootRays): phát bắn ở prep vẫn được gửi cho người khác
            // thấy, nhưng không báo trúng và không hiện dấu trúng ở máy mình.
            if (connected && !HitClaimsAllowed(netClient.Room?.State?.phase))
            {
                res.Message.Hits.Clear();
            }

            if (!connected && enableOfflineFallback && _offlineMag > 0)
            {
                _offlineMag--;
            }

            double aimYawWeb = Math.PI - (playerMotor.LookController != null ? playerMotor.LookController.SmoothedYawDeg : cam.transform.eulerAngles.y) * Mathf.Deg2Rad;
            playerMotor.NotifyWeaponFire(nowMs, aimYawWeb);

            // Hiệu ứng bắn (tracer, decal, máu, chớp nòng, vỏ đạn).
            SpawnShotEffects(nowMs, def, eff, res);
            PlayLocalShotAudio(def, eff); // AUD-GUNS: nhiều lớp + bolt/bơm (WeaponController.Audio.cs)

            // Dựng gói FireMessage chuẩn Core.Protocol, Validate rồi Send.
            if (connected && netClient.Room != null)
            {
                if (TryBuildValidatedProtocolFire(res.Message, out ProtoFireMessage protoMsg, out string err))
                {
                    _ = netClient.Room.Send(MessageNames.Fire, protoMsg.ToWire());
                    ShotsSentToServer++;
                    if (res.Message.Hits.Count > 0)
                    {
                        _pendingClientMarks.Enqueue(nowMs);
                    }
                }
                else
                {
                    Debug.LogError($"[Weapons] FireMessage validation failed: {err}");
                    ShotsValidationFailed++;
                }
            }
        }

        private void SpawnShotEffects(double nowMs, WeaponDef def, AttachmentStats eff, ShotResult res)
        {
            if (fxPool == null) return;
            float nowSec = (float)(nowMs / 1000.0);
            Vector3 muzzleWeb = new Vector3((float)-res.Muzzle.X, (float)res.Muzzle.Y, (float)res.Muzzle.Z);
            Vector3 tracerFrom = _stance.FirstPerson && viewModel != null && viewModel.HasValidMuzzle
                ? viewModel.WorldMuzzlePos
                : muzzleWeb;

            Vector3 muzzleDir = mainCamera != null ? mainCamera.transform.forward : Vector3.forward;
            fxPool.SetShotAmmo(def.Ammo, def.Class); // VIS-FX-COMBAT: cỡ vỏ đạn theo loại đạn (WeaponFxPool.Casings.cs)
            fxPool.SpawnMuzzleFx(tracerFrom, muzzleDir, def.Class, _stance.FirstPerson, eff.Flashless, nowSec);

            float lead = _stance.Aiming ? 9f : 0f;
            if (def.Explosive == null)
            {
                for (int i = 0; i < res.Ends.Count; i++)
                {
                    V3 eWeb = res.Ends[i];
                    Vector3 endUnity = new Vector3((float)-eWeb.X, (float)eWeb.Y, (float)eWeb.Z);
                    float fullDist = Vector3.Distance(tracerFrom, endUnity);
                    float k = (lead > 0f && fullDist > lead * 1.5f) ? lead / fullDist : 0f;
                    Vector3 startPos = Vector3.Lerp(tracerFrom, endUnity, k);
                    float born = nowSec + (k > 0f ? lead / (float)def.Velocity : 0f);
                    fxPool.SpawnTracer(startPos, endUnity, (float)def.Velocity, born, mine: true, def.Boost);

                    // Kiểm tra điểm chạm tường hay người để vẽ decal / tia máu.
                    bool hitPerson = false;
                    for (int h = 0; h < res.Message.Hits.Count; h++)
                    {
                        if (res.Message.Hits[h].Ray == i)
                        {
                            hitPerson = true;
                            Vector3 dir = (endUnity - tracerFrom).normalized;
                            QueueBloodImpact(nowSec, def, muzzleWeb, endUnity, dir, res.Message.Hits[h].Part == HitPart.Head); // B-GUN-1 (WeaponController.Impacts.cs)
                            break;
                        }
                    }

                    if (!hitPerson)
                    {
                        QueueSurfaceImpact(nowSec, def, i, muzzleWeb, endUnity, def.Class == "sniper" ? 0.16f : 0.12f); // B-GUN-1/2 (WeaponController.Impacts.cs)
                    }
                }
            }

            // Vỏ đạn văng.
            if ((def.Class != "shotgun" || def.Pump) && def.Class != "launcher")
            {
                Vector3 ejectPos = viewModel != null && viewModel.HasValidEject ? viewModel.WorldEjectPos : muzzleWeb - (mainCamera != null ? mainCamera.transform.forward * 0.5f : Vector3.forward * 0.5f);
                Vector3 ejectRight = viewModel != null && viewModel.HasValidEject ? viewModel.WorldEjectRight : (mainCamera != null ? mainCamera.transform.right : Vector3.right);
                Vector3 fwd = mainCamera != null ? mainCamera.transform.forward : Vector3.forward;
                float delay = def.Pump ? 0.3f : (BoltCycle.Applies(def) ? (float)BoltCycle.EjectAt(def.Rpm) : def.Class == "sniper" ? 0.55f : 0f); // vỏ văng đúng lúc kéo khoá
                float size = (def.Class == "pistol" || def.Class == "smg") ? 0.75f : (def.Class == "sniper" || def.Pump || def.Class == "dmr" ? 1.3f : 1f);
                fxPool.SpawnCasing(ejectPos, ejectRight, fwd, delay, size, nowSec);
            }
        }

        public bool TryBuildValidatedProtocolFire(CoreFireMessage src, out ProtoFireMessage msg, out string error)
        {
            msg = _reusableFireMsg;
            msg.weapon = src.Weapon ?? "";
            _reusableOrigin[0] = src.O.X;
            _reusableOrigin[1] = src.O.Y;
            _reusableOrigin[2] = src.O.Z;
            msg.o = _reusableOrigin;

            int rayCount = Math.Min(src.Rays.Count, _reusableRays.Length);
            double[][] rays = new double[rayCount][];
            for (int i = 0; i < rayCount; i++)
            {
                _reusableRays[i][0] = src.Rays[i].X;
                _reusableRays[i][1] = src.Rays[i].Y;
                _reusableRays[i][2] = src.Rays[i].Z;
                rays[i] = _reusableRays[i];
            }
            msg.rays = rays;

            int hitCount = Math.Min(src.Hits.Count, _reusableHits.Length);
            ProtoFireMessage.HitsItem[] hits = hitCount == 0
                ? Array.Empty<ProtoFireMessage.HitsItem>()
                : new ProtoFireMessage.HitsItem[hitCount];
            for (int i = 0; i < hitCount; i++)
            {
                FireHit h = src.Hits[i];
                ProtoFireMessage.HitsItem item = _reusableHits[i];
                item.target = h.Target ?? "";
                item.part = h.Part == HitPart.Head ? ProtoFireMessage.HitsItem.PartValues.Head : ProtoFireMessage.HitsItem.PartValues.Body;
                item.d = h.D;
                item.ray = h.Ray;
                hits[i] = item;
            }
            msg.hits = hits;
            StampFireTime(msg); // giờ bắn `t` (WeaponController.FireTime.cs)

            error = MessageValidator.Validate(msg);
            return error == null;
        }

        private void HandleServerHit(HitMessage h)
        {
            if (h == null) return;
            ServerHitsConfirmed++;
            while (_pendingClientMarks.Count > 0 && Time.realtimeSinceStartupAsDouble * 1000.0 - _pendingClientMarks.Peek() > 1500.0)
            {
                _pendingClientMarks.Dequeue();
            }
            if (_pendingClientMarks.Count > 0) _pendingClientMarks.Dequeue();

            int dmg = Mathf.RoundToInt((float)h.amount);
            NetLog.Verbose($"[Weapons] Hit confirmed by server: kind={h.kind} dmg={dmg} armor={h.armor}");
            // Tiếng dấu trúng thân/đầu, xác nhận hạ (chuông kim loại nếu trúng đầu). TS: battle/Shooter.tsx dòng 395–410.
            if (Application.isPlaying)
            {
                HitSoundKind? snd = _hitSoundGate.Next(h.kind, h.head, h.armor, h.friendly == 1, h.melee == 1, Time.realtimeSinceStartupAsDouble * 1000.0);
                if (snd.HasValue) AudioEngine.Instance?.PlayHitFeedback(snd.Value);
            }

            OnHitStopServerHit(h); // hitstop súng khoá nòng: WeaponController.HitStop.cs
            OnHitConfirmed?.Invoke(h.kind ?? "body", dmg);
        }

        private void HandleRemoteShot(ShotMessage m)
        {
            if (m == null || fxPool == null || m.o == null || m.o.Length < 3 || m.e == null) return;
            if (netClient != null && m.id == netClient.MyPlayerId) return;
            if (m.w == "jetbomb") return; // bom rơi do AirView vẽ: không chớp nòng, vệt đạn hay tiếng súng

            float nowSec = Time.realtimeSinceStartup;
            Vector3 origin = new Vector3((float)-m.o[0], (float)m.o[1], (float)m.o[2]);

            float speed = 900f;
            Boost? boost = null;
            WeaponDef wd = null;
            if (!string.IsNullOrEmpty(m.w) && _tables != null && _tables.Catalog.Weapons.TryGetValue(m.w, out wd))
            {
                speed = (float)wd.Velocity;
                boost = wd.Boost;
            }

            Vector3 shotFwd = Vector3.forward;
            if (m.e.Length > 0 && m.e[0] != null && m.e[0].Length >= 3)
            {
                Vector3 firstEnd = new Vector3((float)-m.e[0][0], (float)m.e[0][1], (float)m.e[0][2]);
                Vector3 d = firstEnd - origin;
                if (d.sqrMagnitude > 1e-4f) shotFwd = d.normalized;
            }
            fxPool.SpawnMuzzleFx(origin, shotFwd, wd != null ? wd.Class : "ar", firstPerson: false, flashless: m.s != 0, nowSec);

            // Xe tăng người khác phát tiếng pháo riêng (AUD-VEH: VehicleAudioDriver.PlayCannon), không phát tiếng súng chung.
            if (m.w == AudioEngine.MountWeaponId || m.w == "jetcannon") AudioEngine.Instance?.PlayMountGunshot(origin, false); // đại liên gắn xe / trực thăng / ụ súng: AudioEngine.Mounts.cs
            else if (m.w != "tank") PlayRemoteShotAudio(m, wd, origin); // AUD-GUNS: nhiều lớp + bolt/bơm gần (WeaponController.Audio.cs)

            Vector3 listenerPos = AudioEngine.Instance != null
                ? AudioEngine.Instance.ListenerPosition
                : (mainCamera != null ? mainCamera.transform.position : Vector3.zero);
            bool whizzed = false;

            for (int i = 0; i < m.e.Length; i++)
            {
                double[] ep = m.e[i];
                if (ep == null || ep.Length < 3) continue;
                Vector3 end = new Vector3((float)-ep[0], (float)ep[1], (float)ep[2]);
                fxPool.SpawnTracer(origin, end, speed, nowSec, mine: false, boost);

                if (!whizzed && TryPlayRemoteFlyby(origin, end, listenerPos, speed, m.s != 0)) whizzed = true; // AUD-GUNS: A3/B-AUD-7

                float endDist = Vector3.Distance(end, listenerPos);
                if (endDist > 0.9f && endDist < 140f)
                {
                    QueueSurfaceImpact(nowSec, wd, i, origin, end, wd != null && wd.Class == "sniper" ? 0.16f : 0.12f); // B-GUN-1/2 (WeaponController.Impacts.cs)
                }
            }

            ReportRemoteShotCaption(m, origin, listenerPos, whizzed); // U4-ACCESS: WeaponController.Captions.cs
        }

        private void SpawnSurfaceImpactAndAudio(Vector3 origin, Vector3 endUnity, float decalSize, bool playAudio)
        {
            if (TryGetWaterHit(origin, endUnity, out Vector3 waterPoint))
            {
                fxPool.SpawnWaterBullet(waterPoint, endUnity - origin, WaterImpact.BulletColumn("ar"));
                if (playAudio) AudioEngine.Instance?.PlayImpact(waterPoint, "impact_water");
                return;
            }

            Vector3 segDir = (endUnity - origin).normalized;
            if (segDir.sqrMagnitude > 1e-6f &&
                Physics.Raycast(endUnity - segDir * 0.25f, segDir, out RaycastHit surfHit, 0.55f, _shotWorld.WorldMask, QueryTriggerInteraction.Ignore))
            {
                DecalKind decalKind = BulletDecalFor(surfHit.collider, surfHit.point);
                fxPool.SpawnBulletDecal(surfHit.point, surfHit.normal, decalSize, decalKind);
                WeaponImpactSurface surf = ImpactSurfaceFor(surfHit.collider, decalKind);
                fxPool.SpawnSurfaceImpact(surfHit.point, surfHit.normal, surf);
                if (playAudio) AudioEngine.Instance?.PlayImpact(surfHit.point, WeaponFxPool.AudioGroupForSurface(surf));
            }
        }

        private static bool TryGetWaterHit(Vector3 origin, Vector3 end, out Vector3 waterPoint)
        {
            waterPoint = default;
            if (!WaterEvents.HasWater || !WaterImpact.BulletPath(origin.y, end.y, WaterEvents.SurfaceY, out float t)) return false;
            waterPoint = Vector3.Lerp(origin, end, t);
            return true;
        }

        public static bool ComputeBulletApproach(
            Vector3 origin,
            Vector3 end,
            Vector3 listenerPos,
            out Vector3 closestPoint,
            out float along,
            out float missDistance,
            out float length)
        {
            Vector3 seg = end - origin;
            length = seg.magnitude;
            if (length <= 1e-4f)
            {
                closestPoint = origin;
                along = 0f;
                missDistance = Vector3.Distance(origin, listenerPos);
                return false;
            }

            Vector3 dir = seg / length;
            along = Mathf.Clamp(Vector3.Dot(listenerPos - origin, dir), 0f, length);
            closestPoint = origin + dir * along;
            missDistance = Vector3.Distance(closestPoint, listenerPos);
            return true;
        }

        public static bool TryComputeWhiz(
            Vector3 origin,
            Vector3 end,
            Vector3 listenerPos,
            float bulletSpeed,
            bool suppressed,
            out Vector3 closestPoint,
            out float missDistance,
            out float crackDelay)
        {
            crackDelay = 0f;
            if (!ComputeBulletApproach(origin, end, listenerPos, out closestPoint, out float along, out missDistance, out float len))
            {
                return false;
            }

            bool supersonic = bulletSpeed > AudioMath.SpeedOfSound && !suppressed;
            bool intoMe = Vector3.Distance(end, listenerPos) < 0.9f;
            bool passes = along < len - 0.5f;
            if (!supersonic || intoMe || !passes || along <= 4f || missDistance > 12f)
            {
                return false;
            }

            float shooterDist = Vector3.Distance(origin, listenerPos);
            float reportDelay = Mathf.Min(1.1f, shooterDist / AudioMath.SpeedOfSound);
            crackDelay = Mathf.Min(
                along / Mathf.Max(1f, bulletSpeed) + missDistance / AudioMath.SpeedOfSound,
                Mathf.Max(0f, reportDelay - 0.02f));
            return true;
        }

        private void HandleServerRejected(RejectedMessage m)
        {
            if (m == null) return;
            ServerRejectedCount++;
            LastRejectReason = m.reason ?? "";
        }

        private static bool IsGunSlot(string slot)
        {
            return slot == "primary1" || slot == "primary2" || slot == "pistol";
        }

        private static string GetSlotWeapon(KitState k, string slot)
        {
            switch (slot)
            {
                case "primary1": return k.primary1 ?? "";
                case "primary2": return k.primary2 ?? "";
                case "pistol": return k.pistol ?? "";
                default: return "";
            }
        }

        private static int GetSlotMag(KitState k, string slot)
        {
            switch (slot)
            {
                case "primary1": return k.mag1;
                case "primary2": return k.mag2;
                case "pistol": return k.magP;
                default: return 0;
            }
        }

        private static string GetSlotSight(KitState k, string slot)
        {
            switch (slot)
            {
                case "primary1": return k.sight1 ?? "";
                case "primary2": return k.sight2 ?? "";
                case "pistol": return k.sightP ?? "";
                default: return "";
            }
        }

        private static string GetSlotAtts(KitState k, string slot)
        {
            switch (slot)
            {
                case "primary1": return k.att1 ?? "";
                case "primary2": return k.att2 ?? "";
                case "pistol": return k.attP ?? "";
                default: return "";
            }
        }
    }
}
