using System;
using System.Collections.Generic;
using TenTides.Audio.Detail;
using TenTides.Core;
using TenTides.Core.Combat;
using TenTides.Core.Gadgets;
using TenTides.Core.MapGen;
using TenTides.Core.Movement;
using TenTides.Core.Protocol;
using TenTides.Input;
using TenTides.Map;
using TenTides.Net;
using TenTides.Net.Schema;
using TenTides.Player;
using TenTides.Settings;
using UnityEngine;
using TenTides.Localization;

namespace TenTides.GadgetsView
{
    public struct GadgetControlInput
    {
        public bool GadgetTogglePressed;
        public bool MeleePressed;
        public bool Slot4Pressed;
        public bool Slot5Pressed;
        public bool Slot6Pressed;
        public bool Slot7Pressed;
        public bool FirePressed;
        public bool FireHeld;
        public bool AimPressed;
        public bool AimHeld;
        public bool Sprinting;
        public bool Typing;
    }

    /// <summary>
    /// Điều khiển khí tài lớp lính (assault/recon/support/engineer: syringe, m203, binoculars, ammobox,
    /// sandbag, repair, atmine), cận chiến dao (V / chuột trái khi cất súng) và lựu đạn ném/mìn thường.
    /// Chạy sau WeaponController ([DefaultExecutionOrder(60)]); mọi gói gửi server đều qua MessageValidator.Validate.
    /// </summary>
    [DefaultExecutionOrder(60)]
    public sealed class GadgetController : MonoBehaviour
    {
        private const double RepairIntervalMs = 250.0;
        private const double SwapReadyDelayMs = 350.0;

        [Header("References")]
        [SerializeField] private NetClient netClient;
        [SerializeField] private PlayerMotor playerMotor;
        [SerializeField] private LookController lookController;
        [SerializeField] private RoomMapLoader roomMapLoader;
        [SerializeField] private DeployablesWorld deployablesWorld;
        [SerializeField] private GadgetHudController hudController;
        [SerializeField] private Camera mainCamera;

        private TenTidesInput _input;
        private bool _ownsInput;
        private readonly RaycastHit[] _rayHits = new RaycastHit[16];
        private int _worldMask;

        private readonly Dictionary<string, double> _readyAtMs = new Dictionary<string, double>(StringComparer.Ordinal);
        private readonly List<GadgetSlotInfo> _slotsBuffer = new List<GadgetSlotInfo>(2);
        private readonly List<Spot.Sphere> _spotSpheres = new List<Spot.Sphere>(64);
        private readonly List<Melee.Body> _meleeBodies = new List<Melee.Body>(64);
        private readonly List<Sandbag.Body> _sandbagPeople = new List<Sandbag.Body>(64);
        private readonly List<(double X, double Z)> _sandbagVehicles = new List<(double X, double Z)>(32);

        private DeployableModelBuilder _previewBuilder;
        private GameObject _previewRoot;
        private GameObject _previewSandbag;
        private GameObject _previewAmmo;
        private GameObject _previewMine;
        private DeployPreview _lastPreview;

        private string _lastSlot = "";
        private double _slotReadyAtMs;
        private double _repairAtMs;
        private string _repairVid = "";
        private double _lastMeleeAtMs = -1e9;
        private string _cookingSlot = "";
        private bool _aimToggle;
        private bool _holdingAimGadget;
        private bool _aimingNow;
        private bool _scopedNow;
        private float _zoomNow = 1f;
        private float _currentFov = 70f;
        private bool _hasScriptedInput;
        private GadgetControlInput _scriptedInput;

        public DeployPreview CurrentPreview => _lastPreview;
        public string ActiveRepairVehicleId => _repairVid;
        public bool IsAimingGadget => _aimingNow;
        public bool IsScopedGadget => _scopedNow;
        public float CurrentZoom => _zoomNow;

        /// <summary>Phát sau khi gói đi qua MessageValidator.Validate == null (dùng trong test EditMode).</summary>
        public event Action<string, string> OnOutboundMessageValidated;

        private void Awake()
        {
            if (netClient == null) netClient = FindFirstObjectByType<NetClient>();
            if (playerMotor == null) playerMotor = FindFirstObjectByType<PlayerMotor>();
            if (lookController == null) lookController = playerMotor != null ? playerMotor.LookController : FindFirstObjectByType<LookController>();
            if (roomMapLoader == null) roomMapLoader = FindFirstObjectByType<RoomMapLoader>();
            if (deployablesWorld == null) deployablesWorld = FindFirstObjectByType<DeployablesWorld>();
            if (hudController == null) hudController = FindFirstObjectByType<GadgetHudController>();
            if (mainCamera == null) mainCamera = Camera.main;

            int worldLayer = LayerMask.NameToLayer("World");
            _worldMask = (1 << 0) | (worldLayer >= 0 ? (1 << worldLayer) : 0);
            _currentFov = GameSettings.Current.fov;
        }

        private void OnEnable()
        {
            EnsureInput();
            _input.Player.Enable();
        }

        private void OnDisable()
        {
            if (_ownsInput && _input != null)
            {
                _input.Player.Disable();
            }
            ClearAimOverride();
            HidePreview();
        }

        private void OnDestroy()
        {
            if (_ownsInput && _input != null)
            {
                _input.Player.Disable();
                if (Application.isPlaying) _input.Dispose();
                else DestroyImmediate(_input.asset);
                _input = null;
                _ownsInput = false;
            }
            if (_previewRoot != null)
            {
                if (Application.isPlaying) Destroy(_previewRoot);
                else DestroyImmediate(_previewRoot);
                _previewRoot = null;
            }
            _previewBuilder?.Dispose();
            _previewBuilder = null;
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
            _input.Player.Enable();
        }

        public void SetReferences(
            NetClient net,
            PlayerMotor motor,
            LookController look,
            RoomMapLoader mapLoader,
            DeployablesWorld world,
            GadgetHudController hud = null,
            Camera cam = null)
        {
            netClient = net;
            playerMotor = motor;
            lookController = look;
            roomMapLoader = mapLoader;
            deployablesWorld = world;
            hudController = hud;
            mainCamera = cam;
        }

        public void SetScriptedInput(in GadgetControlInput input)
        {
            _hasScriptedInput = true;
            _scriptedInput = input;
        }

        public void ClearScriptedInput()
        {
            _hasScriptedInput = false;
            _scriptedInput = default;
        }

        public GadgetControlInput ReadControlInput()
        {
            if (_hasScriptedInput)
            {
                return _scriptedInput;
            }
            EnsureInput();
            var pa = _input.Player;
            bool sprinting = pa.Sprint.IsPressed() && playerMotor != null &&
                JsMath.Hypot(playerMotor.State.Vx, playerMotor.State.Vz) > LocalKinematics.BATTLE_WALK + 0.5 &&
                !playerMotor.State.Crouching && !playerMotor.State.Prone;

            return new GadgetControlInput
            {
                GadgetTogglePressed = pa.Gadget.WasPressedThisFrame(),
                MeleePressed = pa.Melee.WasPressedThisFrame(),
                Slot4Pressed = pa.Slot4.WasPressedThisFrame(),
                Slot5Pressed = pa.Slot5.WasPressedThisFrame(),
                Slot6Pressed = pa.Slot6.WasPressedThisFrame(),
                Slot7Pressed = pa.Slot7.WasPressedThisFrame(),
                FirePressed = pa.Fire.WasPressedThisFrame(),
                FireHeld = pa.Fire.IsPressed(),
                AimPressed = pa.Aim.WasPressedThisFrame(),
                AimHeld = pa.Aim.IsPressed(),
                Sprinting = sprinting,
                Typing = false,
            };
        }

        private void Update()
        {
            IslandState state = netClient?.Room?.State;
            PlayerState me = null;
            bool hasMe = netClient != null && netClient.TryGetMyServerPlayer(out me) && me != null;
            if (state == null || !hasMe)
            {
                ClearAimOverride();
                HidePreview();
                hudController?.SetSnapshot(default);
                return;
            }

            // Cửa hàng (phím B) đang mở: chuột bấm vào bảng, không phải bắn / ném / đâm.
            GadgetControlInput input = TenTides.UI.HudModal.BlocksGameplayInput ? default : ReadControlInput();
            StepFrame(
                state,
                netClient.MyPlayerId,
                me,
                in input,
                Time.realtimeSinceStartupAsDouble * 1000.0,
                GetBoxIndex(),
                GetTerrain());
        }

        private void LateUpdate()
        {
            if (!_holdingAimGadget) return;
            Camera cam = mainCamera;
            if (cam == null) return;

            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            float zoom = _aimingNow ? Mathf.Max(1f, _zoomNow) : 1f;
            if (lookController != null)
            {
                lookController.SetAimZoom(zoom);
            }

            float baseFov = GameSettings.Current.fov;
            float wantFov = zoom > 1.01f
                ? 2f * Mathf.Atan(Mathf.Tan(baseFov * Mathf.Deg2Rad * 0.5f) / zoom) * Mathf.Rad2Deg
                : baseFov;
            _currentFov += (wantFov - _currentFov) * Mathf.Min(1f, dt * (zoom > 1.01f ? 32f : 12f));
            if (Mathf.Abs(cam.fieldOfView - _currentFov) > 0.01f)
            {
                cam.fieldOfView = _currentFov;
            }
        }

        /// <summary>
        /// Thực thi một khung xử lý khí tài, dao, ném và xem trước vị trí đặt.
        /// Có thể gọi trực tiếp trong EditMode test với state giả + input giả.
        /// </summary>
        public void StepFrame(
            IslandState state,
            string myId,
            PlayerState me,
            in GadgetControlInput input,
            double nowMs,
            BoxIndex boxIndex = null,
            ITerrain terrain = null)
        {
            if (state == null || me == null || me.kit == null || !me.alive || !string.IsNullOrEmpty(me.vehicle))
            {
                _cookingSlot = "";
                _repairVid = "";
                ClearAimOverride();
                HidePreview();
                PushHudSnapshot(state, me, "", false, 1f, false, nowMs);
                return;
            }

            KitState kit = me.kit;
            string slot = kit.active ?? "";
            if (_lastSlot != slot)
            {
                _lastSlot = slot;
                _slotReadyAtMs = nowMs + SwapReadyDelayMs;
                _cookingSlot = "";
                _repairVid = "";
            }
            bool swapReady = !(nowMs < _slotReadyAtMs);
            bool fighting = state.phase == "prep" || state.phase == "battle";

            // 1. Phím đổi ô khí tài (0) và ô ném/mìn (4..7).
            if (!input.Typing)
            {
                HandleSlotSwitchKeys(state, me, kit, in input);
            }

            // 2. Phím đâm dao (V) luôn hoạt động khi đi bộ.
            if (!input.Typing && input.MeleePressed)
            {
                TryTriggerMelee(state, myId, me, nowMs);
            }

            // 3. Nếu đang cầm khí tài lớp lính (gadget1 / gadget2).
            string held = GadgetUtils.HeldGadget(state, me);
            if (!string.IsNullOrEmpty(held))
            {
                HandleHeldGadget(state, myId, me, slot, held, in input, nowMs, swapReady, fighting, boxIndex, terrain);
                PushHudSnapshot(state, me, held, _aimingNow, _zoomNow, !string.IsNullOrEmpty(_repairVid), nowMs);
                return;
            }

            ClearAimOverride();
            HidePreview();

            // 4. Đang cất súng (""): chuột trái đâm dao.
            if (string.IsNullOrEmpty(slot) && !input.Typing && input.FirePressed && swapReady && !input.Sprinting)
            {
                TryTriggerMelee(state, myId, me, nowMs);
            }
            // 5. Đang cầm mìn thường ("mine"): chuột trái đặt mìn.
            else if (slot == "mine" && !input.Typing && input.FirePressed && swapReady && !input.Sprinting && fighting)
            {
                if (me.kit.mine > 0)
                {
                    OnOutboundMessageValidated?.Invoke(MessageNames.PlaceMine, "");
                    if (netClient != null && netClient.IsConnected)
                    {
                        _ = netClient.Room.Send(MessageNames.PlaceMine);
                    }
                }
            }
            // 6. Đang cầm vật ném ("frag", "smoke", "flash"): giữ chuột trái rút chốt, thả ra để ném.
            else if (IsThrowableSlot(slot) && !input.Typing)
            {
                HandleThrowableSlot(me, slot, in input, nowMs, swapReady, fighting);
            }

            PushHudSnapshot(state, me, "", false, 1f, false, nowMs);
        }

        private void HandleSlotSwitchKeys(IslandState state, PlayerState me, KitState kit, in GadgetControlInput input)
        {
            if (input.GadgetTogglePressed)
            {
                GadgetUtils.CollectGadgetSlots(state, me, _slotsBuffer);
                int usableCount = 0;
                int activeUsableIdx = -1;
                string firstUsable = null;
                string nextUsable = null;

                for (int i = 0; i < _slotsBuffer.Count; i++)
                {
                    GadgetSlotInfo g = _slotsBuffer[i];
                    if (g.Left == 0) continue;
                    if (firstUsable == null) firstUsable = g.Slot;
                    if (g.Slot == kit.active)
                    {
                        activeUsableIdx = usableCount;
                    }
                    else if (activeUsableIdx >= 0 && nextUsable == null)
                    {
                        nextUsable = g.Slot;
                    }
                    usableCount++;
                }

                if (usableCount > 0)
                {
                    string targetSlot = activeUsableIdx >= 0 ? (nextUsable ?? firstUsable) : firstUsable;
                    TrySendSwitchSlot(targetSlot);
                }
                return;
            }

            if (input.Slot4Pressed && kit.frag > 0) TrySendSwitchSlot(SwitchMessage.SlotValues.Frag);
            else if (input.Slot5Pressed && kit.smoke > 0) TrySendSwitchSlot(SwitchMessage.SlotValues.Smoke);
            else if (input.Slot6Pressed && kit.flash > 0) TrySendSwitchSlot(SwitchMessage.SlotValues.Flash);
            else if (input.Slot7Pressed && kit.mine > 0) TrySendSwitchSlot(SwitchMessage.SlotValues.Mine);
        }

        private void HandleHeldGadget(
            IslandState state,
            string myId,
            PlayerState me,
            string slot,
            string held,
            in GadgetControlInput input,
            double nowMs,
            bool swapReady,
            bool fighting,
            BoxIndex boxIndex,
            ITerrain terrain)
        {
            bool aimIntent = ResolveAimIntent(in input);
            bool aimable = held == "binoculars" || held == "m203";
            _holdingAimGadget = aimable;
            _aimingNow = aimable && aimIntent && swapReady && !input.Sprinting && !input.Typing;
            _scopedNow = held == "binoculars";
            _zoomNow = held == "binoculars" ? (float)GadgetConst.SpotZoom : held == "m203" ? 1.3f : 1f;

            if (playerMotor != null)
            {
                playerMotor.SetWeaponAimOverride(_aimingNow, _scopedNow && _aimingNow ? true : (bool?)null);
            }

            // Xem trước vị trí đặt cho sandbag, ammobox, atmine bằng Core Deploy/Throwing.
            UpdatePlacementPreview(state, myId, me, held, boxIndex, terrain);

            if (input.Typing || !swapReady || !fighting)
            {
                _repairVid = "";
                return;
            }

            GadgetDef def = GadgetCatalog.Get(held);
            if (def == null) return;
            int left = GadgetUtils.RemainingChargesForSlot(me, slot);
            bool hasCharge = GadgetGate.HasCharge(def.Charges, left);

            if (held == "repair")
            {
                if (!input.FireHeld)
                {
                    _repairVid = "";
                    return;
                }
                ResolveLocalPose(me, out double px, out double py, out double pz, out _);
                string vid = GadgetUtils.FindRepairTarget(state, px, py, pz, me.team ?? "");
                _repairVid = vid;
                if (string.IsNullOrEmpty(vid) || nowMs - _repairAtMs < RepairIntervalMs)
                {
                    return;
                }
                _repairAtMs = nowMs;
                var msg = GadgetGate.Message(GadgetMessage.UseValues.Repair, target: vid);
                if (TrySendGadget(msg) && deployablesWorld?.FxPool != null && state.vehicles.TryGetValue(vid, out VehicleState vs) && vs != null)
                {
                    deployablesWorld.FxPool.SpawnRepairSpark(NetClient.WebToUnityPosition(vs.x, vs.y + 1.0, vs.z));
                    DetailSfxHooks.Wrench(NetClient.WebToUnityPosition(vs.x, vs.y + 1.0, vs.z)); // âm thanh: mỏ lết (B-AUD-8)
                }
                return;
            }

            _repairVid = "";
            if (!input.FirePressed) return;

            double readyAt = _readyAtMs.TryGetValue(held, out double rAt) ? rAt : 0.0;
            if (!GadgetGate.CanTrigger(me.alive, !string.IsNullOrEmpty(me.vehicle), fighting, holdsThisGadget: true, hasCharge, nowMs, readyAt))
            {
                return;
            }

            switch (held)
            {
                case "syringe":
                {
                    var msg = GadgetGate.Message(GadgetMessage.UseValues.Syringe);
                    if (TrySendGadget(msg))
                    {
                        DetailSfxHooks.Inject(); // âm thanh: bơm tiêm (B-AUD-8)
                        _readyAtMs[held] = GadgetGate.ClientReadyAt(nowMs, def.Cooldown);
                    }
                    break;
                }
                case "m203":
                {
                    if (input.Sprinting) return;
                    ResolveCameraRay(me, out V3 camPos, out V3 camDir, out V3 localFeet, out double? hitT);
                    (V3 o, V3 d) = Spot.M203Aim(camPos, camDir, hitT, localFeet, me.prone, me.crouching);
                    var msg = GadgetGate.Message(GadgetMessage.UseValues.M203, o: new[] { o.X, o.Y, o.Z }, d: new[] { d.X, d.Y, d.Z });
                    if (TrySendGadget(msg))
                    {
                        _readyAtMs[held] = GadgetGate.ClientReadyAt(nowMs, def.Cooldown);
                        deployablesWorld?.FxPool?.SpawnM203Projectile(o, d, (float)(nowMs / 1000.0));
                        double aimYawWeb = ResolveViewYawWeb(me);
                        playerMotor?.NotifyWeaponFire(nowMs, aimYawWeb);
                    }
                    break;
                }
                case "binoculars":
                {
                    ResolveCameraRay(me, out V3 camPos, out V3 camDir, out V3 localFeet, out _);
                    V3 eye = Spot.Eye(localFeet.X, localFeet.Y, localFeet.Z, me.prone, me.crouching);
                    Func<V3, V3, double, bool> blocked = (origin, dir, reach) => IsRayBlocked(origin, dir, reach, boxIndex, terrain);
                    string target = GadgetUtils.FindSpotTarget(state, myId, me.team ?? "", camPos, camDir, eye, _spotSpheres, blocked);
                    if (string.IsNullOrEmpty(target))
                    {
                        return;
                    }
                    var msg = GadgetGate.Message(GadgetMessage.UseValues.Binoculars, target: target);
                    if (TrySendGadget(msg))
                    {
                        _readyAtMs[held] = GadgetGate.ClientReadyAt(nowMs, def.Cooldown);
                    }
                    break;
                }
                case "ammobox":
                case "sandbag":
                case "atmine":
                {
                    var msg = GadgetGate.Message(held);
                    if (TrySendGadget(msg))
                    {
                        DetailSfxHooks.Placed(held); // âm thanh: đặt đồ (B-AUD-8)
                        _readyAtMs[held] = GadgetGate.ClientReadyAt(nowMs, def.Cooldown);
                    }
                    break;
                }
            }
        }

        private void HandleThrowableSlot(PlayerState me, string slot, in GadgetControlInput input, double nowMs, bool swapReady, bool fighting)
        {
            if (!fighting || !swapReady) return;
            if (!string.IsNullOrEmpty(_cookingSlot) && !input.FireHeld)
            {
                string kind = _cookingSlot;
                _cookingSlot = "";
                _slotReadyAtMs = nowMs + 700.0;
                ResolveCameraRay(me, out _, out V3 fwd, out V3 localFeet, out _);
                (V3 o, V3 v) = Throwables.ClientThrow(localFeet, fwd, input.AimHeld);
                BattleThrowMessage msg = Throwables.Message(kind, o, v);
                if (TrySendBattleThrow(msg))
                {
                    deployablesWorld?.FxPool?.SpawnThrownGrenade(kind, o, v, (float)(nowMs / 1000.0));
                    DetailSfxHooks.GrenadeThrown(NetClient.WebToUnityPosition(o.X, o.Y, o.Z)); // âm thanh: vút + cần bẩy (B-AUD-8)
                    playerMotor?.NotifyWeaponFire(nowMs, ResolveViewYawWeb(me));
                }
                return;
            }

            if (input.FirePressed && string.IsNullOrEmpty(_cookingSlot) && !input.Sprinting)
            {
                _cookingSlot = slot;
                DetailSfxHooks.PinPull(); // âm thanh: rút chốt (B-AUD-8)
                // Báo server để người khác thấy tay vung lựu đạn ra sau (W28).
                var cook = new CookMessage { kind = slot };
                if (netClient != null && netClient.Room != null && MessageValidator.Validate(cook) == null)
                    _ = netClient.Room.Send(MessageNames.Cook, cook.ToWire());
            }
        }

        /// <summary>
        /// Tiếng dao trúng người (đầu ra của ClientPick): trễ 0,14 s sau nhát vung, ở ngực mục tiêu (cao 1,2 m), nghe như đâm vào thịt.
        /// TS: apps/client/src/game/battle/Shooter.tsx dòng 474–478 (playKnifeHit sau setTimeout 140 ms).
        /// </summary>
        private void PlayKnifeHitSfx(string target)
        {
            if (string.IsNullOrEmpty(target)) return;
            for (int i = 0; i < _meleeBodies.Count; i++)
            {
                Melee.Body b = _meleeBodies[i];
                if (b.Id != target) continue;
                DetailSfxHooks.KnifeHit(NetClient.WebToUnityPosition(b.X, b.Y + 1.2, b.Z), flesh: true, delay: 0.14f);
                return;
            }
        }

        private bool TryTriggerMelee(IslandState state, string myId, PlayerState me, double nowMs)
        {
            if (!Melee.CooldownPassed(nowMs, _lastMeleeAtMs))
            {
                return false;
            }
            _lastMeleeAtMs = nowMs;
            ResolveLocalPose(me, out double px, out double py, out double pz, out _);
            double viewYawWeb = ResolveViewYawWeb(me);
            string target = GadgetUtils.FindMeleeTarget(state, myId, me.team ?? "", new V3(px, py, pz), viewYawWeb, _meleeBodies);
            MeleeMessage msg = Melee.Message(viewYawWeb, target);
            if (TrySendMelee(msg))
            {
                DetailSfxHooks.KnifeSwing(); // âm thanh: vung dao (B-AUD-8)
                PlayKnifeHitSfx(target);
                playerMotor?.NotifyWeaponFire(nowMs, viewYawWeb);
                return true;
            }
            return false;
        }

        private void UpdatePlacementPreview(IslandState state, string myId, PlayerState me, string held, BoxIndex boxIndex, ITerrain terrain)
        {
            if (held != "sandbag" && held != "ammobox" && held != "atmine")
            {
                HidePreview();
                return;
            }

            BoxIndex idx = boxIndex ?? deployablesWorld?.CurrentBoxIndex ?? GadgetUtils.BuildBoxIndex(roomMapLoader?.CurrentMap);
            ITerrain ter = terrain ?? deployablesWorld?.CurrentTerrain ?? GadgetUtils.ResolveTerrain(roomMapLoader?.CurrentMap);
            Func<double, double, double> heightAt = (x, z) => ter.HeightAt(x, z);
            Func<double, double, double, double> floorBelow = (x, yTop, z) => Floor.Below(idx, heightAt, x, yTop, z);

            ResolveLocalPose(me, out double px, out double py, out double pz, out double rotY);

            DeployPreview preview;
            if (held == "sandbag")
            {
                CollectSandbagObstacles(state, myId);
                preview = GadgetUtils.ComputeSandbagPreview(px, py, pz, rotY, idx, floorBelow, _sandbagPeople, _sandbagVehicles);
            }
            else if (held == "ammobox")
            {
                preview = GadgetUtils.ComputeAmmoBoxPreview(px, py, pz, rotY, idx, heightAt);
            }
            else
            {
                preview = GadgetUtils.ComputeAtMinePreview(px, py, pz, idx, heightAt);
            }

            _lastPreview = preview;
            ApplyPreviewVisual(in preview);
        }

        private void CollectSandbagObstacles(IslandState state, string myId)
        {
            _sandbagPeople.Clear();
            _sandbagVehicles.Clear();
            if (state?.players != null)
            {
                foreach (KeyValuePair<string, PlayerState> kv in state.players)
                {
                    PlayerState p = kv.Value;
                    if (p == null || kv.Key == myId) continue;
                    _sandbagPeople.Add(new Sandbag.Body
                    {
                        Alive = p.alive,
                        InVehicle = !string.IsNullOrEmpty(p.vehicle),
                        X = p.x,
                        Y = p.y,
                        Z = p.z,
                    });
                }
            }
            if (state?.vehicles != null)
            {
                foreach (VehicleState v in state.vehicles.Values)
                {
                    if (v != null && v.hp > 0)
                    {
                        _sandbagVehicles.Add((v.x, v.z));
                    }
                }
            }
        }

        private void ApplyPreviewVisual(in DeployPreview preview)
        {
            if (!preview.Active)
            {
                HidePreview();
                return;
            }
            if (_previewRoot == null)
            {
                _previewBuilder ??= new DeployableModelBuilder();
                _previewRoot = _previewBuilder.BuildPreviewRoot(out _previewSandbag, out _previewAmmo, out _previewMine);
            }

            _previewRoot.SetActive(true);
            _previewRoot.transform.SetPositionAndRotation(
                NetClient.WebToUnityPosition(preview.X, preview.Y, preview.Z),
                NetClient.WebToUnityRotation(preview.RotY));

            bool isSandbag = preview.Kind == "sandbag";
            bool isAmmo = preview.Kind == "ammobox";
            bool isMine = preview.Kind == "atmine";
            if (_previewSandbag != null)
            {
                _previewSandbag.SetActive(isSandbag);
                if (isSandbag) _previewBuilder.SetGhostMaterial(_previewSandbag, preview.Valid);
            }
            if (_previewAmmo != null)
            {
                _previewAmmo.SetActive(isAmmo);
                if (isAmmo) _previewBuilder.SetGhostMaterial(_previewAmmo, preview.Valid);
            }
            if (_previewMine != null)
            {
                _previewMine.SetActive(isMine);
                if (isMine) _previewBuilder.SetGhostMaterial(_previewMine, preview.Valid);
            }
        }

        private void HidePreview()
        {
            _lastPreview = default;
            if (_previewRoot != null && _previewRoot.activeSelf)
            {
                _previewRoot.SetActive(false);
            }
        }

        private void PushHudSnapshot(IslandState state, PlayerState me, string held, bool aiming, float zoom, bool repairing, double nowMs)
        {
            if (hudController == null) return;
            if (state == null || me == null || !me.alive || !string.IsNullOrEmpty(me.vehicle) || !GadgetUtils.IsGadgetsEnabled(state.battleMode))
            {
                hudController.SetSnapshot(default);
                return;
            }

            string cls = me.gear != null ? (me.gear.cls ?? "") : "";
            ClassDef cdef = ClassCatalog.Get(cls);
            if (cdef == null)
            {
                hudController.SetSnapshot(default);
                return;
            }

            GadgetUtils.CollectGadgetSlots(state, me, _slotsBuffer);
            var snap = new GadgetHudSnapshot
            {
                Enabled = true,
                ClassId = cls,
                ClassName = Loc.Tr(cdef.Name),
                ClassIcon = cdef.Icon,
                KeyLabel = GadgetUtils.GadgetKeyLabel,
                ActiveSlot = me.kit != null ? (me.kit.active ?? "") : "",
                HeldGadgetId = held,
                BinocOpen = held == "binoculars" && aiming,
                BinocZoom = zoom,
                BoostRatio = me.gear != null && me.gear.boost > 0 ? Mathf.Clamp01((float)(me.gear.boost / GadgetConst.AdrenalineSeconds)) : 0f,
                DeployPreviewActive = _lastPreview.Active,
                DeployPreviewValid = _lastPreview.Valid,
            };

            if (_slotsBuffer.Count > 0)
            {
                FillSlotSnapshot(_slotsBuffer[0], nowMs, out snap.Slot1Present, out snap.Slot1Name, out snap.Slot1Icon, out snap.Slot1Left, out snap.Slot1CooldownFrac, out snap.Slot1CooldownSec);
            }
            if (_slotsBuffer.Count > 1)
            {
                FillSlotSnapshot(_slotsBuffer[1], nowMs, out snap.Slot2Present, out snap.Slot2Name, out snap.Slot2Icon, out snap.Slot2Left, out snap.Slot2CooldownFrac, out snap.Slot2CooldownSec);
            }

            ResolveLocalPose(me, out double px, out double py, out double pz, out _);
            snap.Supplying = GadgetUtils.IsReceivingAmmoSupply(state, me, px, py, pz);

            if (held == "repair")
            {
                snap.RepairHeldVisible = true;
                string vid = !string.IsNullOrEmpty(_repairVid) ? _repairVid : GadgetUtils.FindRepairTarget(state, px, py, pz, me.team ?? "");
                if (!string.IsNullOrEmpty(vid) && state.vehicles != null && state.vehicles.TryGetValue(vid, out VehicleState v) && v != null)
                {
                    GadgetUtils.GetVehicleRepairSpecs(v.kind, out double maxHp, out _, out _);
                    snap.RepairHasTarget = true;
                    snap.Repairing = repairing;
                    snap.RepairHpRatio = Mathf.Clamp01((float)(v.hp / Math.Max(1.0, maxHp)));
                }
            }

            snap.HintText = string.IsNullOrEmpty(held)
                ? Loc.Tr("Phím {0}: rút khí tài", GadgetUtils.GadgetKeyLabel)
                : Loc.Tr(GadgetCatalog.Get(held)?.Info) ?? Loc.Tr("Chuột trái: dùng {0}", held);

            hudController.SetSnapshot(in snap);
        }

        private void FillSlotSnapshot(
            GadgetSlotInfo info,
            double nowMs,
            out bool present,
            out string name,
            out string icon,
            out int left,
            out float cdFrac,
            out float cdSec)
        {
            present = true;
            name = Loc.Tr(info.Def.Name);
            icon = info.Def.Icon;
            left = info.Left;
            double waitSec = _readyAtMs.TryGetValue(info.Id, out double readyAt) ? Math.Max(0.0, (readyAt - nowMs) / 1000.0) : 0.0;
            cdSec = (float)waitSec;
            cdFrac = info.Def.Cooldown > 0.01 && waitSec > 0.05 ? Mathf.Clamp01((float)(waitSec / info.Def.Cooldown)) : 0f;
        }

        private void ResolveLocalPose(PlayerState me, out double px, out double py, out double pz, out double rotY)
        {
            if (playerMotor != null)
            {
                Vector3 feet = playerMotor.FeetPosition;
                px = -feet.x;
                py = feet.y;
                pz = feet.z;
                rotY = playerMotor.State.Facing;
                return;
            }
            px = me.x;
            py = me.y;
            pz = me.z;
            rotY = me.rotY;
        }

        private double ResolveViewYawWeb(PlayerState me)
        {
            if (lookController != null)
            {
                return Math.PI - lookController.SmoothedYawDeg * Mathf.Deg2Rad;
            }
            if (mainCamera != null)
            {
                return Math.PI - mainCamera.transform.eulerAngles.y * Mathf.Deg2Rad;
            }
            return me.rotY + Math.PI;
        }

        private void ResolveCameraRay(PlayerState me, out V3 camPosWeb, out V3 camDirWeb, out V3 localFeetWeb, out double? hitT)
        {
            ResolveLocalPose(me, out double px, out double py, out double pz, out _);
            localFeetWeb = new V3(px, py, pz);

            Camera cam = mainCamera;
            if (cam != null)
            {
                Vector3 uPos = cam.transform.position;
                Vector3 uDir = cam.transform.forward;
                camPosWeb = new V3(-uPos.x, uPos.y, uPos.z);
                camDirWeb = new V3(-uDir.x, uDir.y, uDir.z);

                int count = Physics.RaycastNonAlloc(uPos + uDir * 0.4f, uDir, _rayHits, 200f, _worldMask, QueryTriggerInteraction.Ignore);
                float best = float.PositiveInfinity;
                Transform localRoot = playerMotor != null ? playerMotor.transform : null;
                for (int i = 0; i < count; i++)
                {
                    Collider col = _rayHits[i].collider;
                    if (col == null) continue;
                    if (localRoot != null && (col.transform == localRoot || col.transform.IsChildOf(localRoot))) continue;
                    if (_rayHits[i].distance < best) best = _rayHits[i].distance;
                }
                hitT = float.IsInfinity(best) ? (double?)null : best;
                return;
            }

            double yaw = ResolveViewYawWeb(me);
            camPosWeb = Spot.Eye(px, py, pz, me.prone, me.crouching);
            camDirWeb = new V3(-Math.Sin(yaw), 0.0, -Math.Cos(yaw));
            hitT = null;
        }

        private bool IsRayBlocked(V3 originWeb, V3 dirWeb, double reach, BoxIndex boxIndex, ITerrain terrain)
        {
            if (reach <= 0.05) return false;
            if (boxIndex != null && Boxes.RaycastBoxes(boxIndex, originWeb, dirWeb, reach) < double.PositiveInfinity)
            {
                return true;
            }
            if (terrain != null)
            {
                double step = Math.Max(0.5, reach / 24.0);
                for (double t = step; t < reach; t += step)
                {
                    double x = originWeb.X + dirWeb.X * t;
                    double y = originWeb.Y + dirWeb.Y * t;
                    double z = originWeb.Z + dirWeb.Z * t;
                    if (y <= terrain.HeightAt(x, z)) return true;
                }
            }
            if (mainCamera != null)
            {
                Vector3 uOrigin = NetClient.WebToUnityPosition(originWeb.X, originWeb.Y, originWeb.Z);
                Vector3 uDir = new Vector3((float)-dirWeb.X, (float)dirWeb.Y, (float)dirWeb.Z);
                int count = Physics.RaycastNonAlloc(uOrigin, uDir.normalized, _rayHits, (float)reach, _worldMask, QueryTriggerInteraction.Ignore);
                Transform localRoot = playerMotor != null ? playerMotor.transform : null;
                for (int i = 0; i < count; i++)
                {
                    Collider col = _rayHits[i].collider;
                    if (col == null) continue;
                    if (localRoot != null && (col.transform == localRoot || col.transform.IsChildOf(localRoot))) continue;
                    return true;
                }
            }
            return false;
        }

        private bool ResolveAimIntent(in GadgetControlInput input)
        {
            if (GameSettings.Current.toggleAim)
            {
                if (input.AimPressed) _aimToggle = !_aimToggle;
                return _aimToggle;
            }
            return input.AimHeld;
        }

        private void ClearAimOverride()
        {
            if (!_holdingAimGadget && !_aimingNow) return;
            _holdingAimGadget = false;
            _aimingNow = false;
            _scopedNow = false;
            _zoomNow = 1f;
            _aimToggle = false;
            playerMotor?.SetWeaponAimOverride(null, null);
        }

        public bool TrySendSwitchSlot(string slot)
        {
            var msg = new SwitchMessage { slot = slot ?? "" };
            string err = MessageValidator.Validate(msg);
            if (err != null)
            {
                Debug.LogError($"[Gadgets] SwitchMessage invalid: {err}");
                return false;
            }
            OnOutboundMessageValidated?.Invoke(MessageNames.SwitchSlot, slot);
            if (netClient != null && netClient.IsConnected)
            {
                _ = netClient.Room.Send(MessageNames.SwitchSlot, msg.ToWire());
            }
            return true;
        }

        public bool TrySendPickClass(string cls, bool? aa = null)
        {
            var msg = new PickClassMessage { cls = cls, aa = aa };
            string err = MessageValidator.Validate(msg);
            if (err != null)
            {
                Debug.LogError($"[Gadgets] PickClassMessage invalid: {err}");
                return false;
            }
            OnOutboundMessageValidated?.Invoke(MessageNames.PickClass, cls);
            if (netClient != null && netClient.IsConnected)
            {
                _ = netClient.Room.Send(MessageNames.PickClass, msg.ToWire());
            }
            return true;
        }

        public bool TrySendGadget(GadgetMessage msg)
        {
            string err = MessageValidator.Validate(msg);
            if (err != null)
            {
                Debug.LogError($"[Gadgets] GadgetMessage invalid: {err}");
                return false;
            }
            OnOutboundMessageValidated?.Invoke(MessageNames.Gadget, msg.use);
            if (netClient != null && netClient.IsConnected)
            {
                _ = netClient.Room.Send(MessageNames.Gadget, msg.ToWire());
            }
            return true;
        }

        public bool TrySendMelee(MeleeMessage msg)
        {
            string err = MessageValidator.Validate(msg);
            if (err != null)
            {
                Debug.LogError($"[Gadgets] MeleeMessage invalid: {err}");
                return false;
            }
            OnOutboundMessageValidated?.Invoke(MessageNames.Melee, msg.target ?? "");
            if (netClient != null && netClient.IsConnected)
            {
                _ = netClient.Room.Send(MessageNames.Melee, msg.ToWire());
            }
            return true;
        }

        public bool TrySendBattleThrow(BattleThrowMessage msg)
        {
            string err = MessageValidator.Validate(msg);
            if (err != null)
            {
                Debug.LogError($"[Gadgets] BattleThrowMessage invalid: {err}");
                return false;
            }
            OnOutboundMessageValidated?.Invoke(MessageNames.BattleThrow, msg.kind);
            if (netClient != null && netClient.IsConnected)
            {
                _ = netClient.Room.Send(MessageNames.BattleThrow, msg.ToWire());
            }
            return true;
        }

        private BoxIndex GetBoxIndex() => deployablesWorld != null ? deployablesWorld.CurrentBoxIndex : null;
        private ITerrain GetTerrain() => deployablesWorld != null ? deployablesWorld.CurrentTerrain : null;

        private static bool IsThrowableSlot(string slot) => slot == "frag" || slot == "smoke" || slot == "flash";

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
