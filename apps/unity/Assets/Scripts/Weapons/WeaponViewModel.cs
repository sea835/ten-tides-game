using System;
using System.Collections.Generic;
using TenTides.Account.Meta;
using TenTides.AtmosphereView;
using TenTides.Core.Fire;
using TenTides.Core.Weapons;
using TenTides.Net;
using TenTides.Net.Schema;
using TenTides.Settings;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace TenTides.Weapons
{
    /// <summary>
    /// Súng và hai tay ở góc nhìn thứ nhất: dùng Overlay Camera riêng (clearDepth) ở layer ViewModel
    /// để không bao giờ bị tường cắt; quán tính (ViewInertia), ADS căn theo anchor sight, giật lò xo,
    /// nạp đạn, kiểm tra súng (F), chớp nòng, cửa thoát vỏ đạn.
    /// Thứ tự khung (gun-recoil-vis): WeaponController (50) gọi <see cref="UpdateViewModel"/> rồi CameraDirector (68) còn xoay camera
    /// (cú ngóc FireJolt, Impulse, brain); <see cref="LateUpdate"/> ở 95 chép lại tư thế camera CUỐI vào gốc súng để chuyển động giật của
    /// súng trên màn hình không bị cú ngóc camera triệt tiêu.
    /// </summary>
    [DefaultExecutionOrder(LateSyncOrder)]
    public sealed partial class WeaponViewModel : MonoBehaviour
    {
        public const int DefaultViewLayer = 7;

        /// <summary>Thứ tự LateUpdate: sau WeaponController (50) và CameraDirector (68, chạy brain + cú ngóc camera).</summary>
        public const int LateSyncOrder = 95;

        [Header("References")]
        [SerializeField] private Camera mainCamera;
        [SerializeField] private Camera viewCamera;
        [SerializeField] private int viewLayer = DefaultViewLayer;

        private Transform _root;
        private Transform _gunG;
        private Transform _gunVisualRoot;
        private Transform _leftG;
        private Transform _spareMag;
        private Transform _ejectRef;
        /// <summary>Bật lại 3 quad lửa cũ trên viewmodel (đã thay bằng hạt nhiều lớp ở WeaponFxPool.Muzzle). Chỉ để so sánh/gỡ lỗi.</summary>
        public static bool LegacyFlashQuads = false;

        /// <summary>Gốc nhóm chớp lửa cũ (dưới Muzzle); rỗng khi <see cref="LegacyFlashQuads"/> tắt. Dùng cho test.</summary>
        public Transform LegacyFlashRoot => _flashGroup;

        private Transform _muzzleRef;
        private Transform _flashGroup;
        private Transform _magTransform;
        private Transform _actionTransform;
        private Vector3 _magBasePos;
        private Quaternion _magBaseRot = Quaternion.identity;
        private Vector3 _magBaseScale = Vector3.one;
        private Vector3 _actionBasePos;

        private WeaponDatabase _db;
        private WeaponTables _tables;
        private ViewArmsRig _armsRig;
        private Material _reticleMat;
        private Material _flashMat;
        private Material _procGunMat;

        private readonly Inertia _inertia = ViewInertia.NewInertia();
        private readonly ViewInspect _inspect = new ViewInspect();
        private ViewInspect.Pose _inspectPose;

        // Giật súng trên tay: lùi về vai, nâng nòng, lắc ngang, nghiêng (RecoilFeel.cs; trước là bốn lò xo k=300/220/200/170).
        private readonly RecoilViewSim _recoil = new RecoilViewSim();

        /// <summary>Trạng thái giật của súng trên tay (cho ảnh chụp và test).</summary>
        public RecoilViewSim RecoilSim => _recoil;
        private float _aim;
        private float _bob;
        private float _idleT;
        private float _wall;
        private float _sprint;
        private float _lastLand;
        private double _actionAtMs = -1e9;
        private double _flashUntilMs;
        private bool _hadPos;
        private Vector3 _lastFeetPos;
        private int _lastFiredCount;

        private string _builtKey = "";
        // Bốn trường đã dựng mô hình (so từng trường thay vì dựng chuỗi khoá mỗi khung: 0 B GC/khung).
        private string _builtW, _builtSight, _builtAtts, _builtSkin;
        private string _weaponId = "";
        private string _weaponClass = "";
        private string _sightId = "";
        private string _atts = "";
        private string _sleeveKey = "blue";
        private float _sightHeight;
        private Vector3 _supportOffset;
        private Vector3 _magCenter;
        private float _actionTravel;
        private bool _hasMag;
        private bool _flashless;

        private readonly RaycastHit[] _wallHits = new RaycastHit[8];
        private readonly Dictionary<string, Material> _gearMats = new Dictionary<string, Material>();

        // Skin súng đang lắp (gacha): đọc từ state server (PlayerState.skins: id súng → id skin), phủ lên thân súng khi dựng lại mô hình.
        private SkinMaterialSet _skinSet;
        private SkinBinding _skinBinding;
        private NetClient _net;
        private float _nextNetFind;

        /// <summary>Đặt tay id skin cho mọi súng (test, ảnh chụp trong Edit mode, xem thử); null thì đọc từ state server.</summary>
        public string SkinOverride { get; set; }

        /// <summary>Skin đang phủ trên súng trước mặt ("" là súng mặc định).</summary>
        public string AppliedSkin { get; private set; } = "";

        /// <summary>Số renderer của thân súng đã được phủ skin (cho test).</summary>
        public int SkinnedRenderers => _skinBinding != null ? _skinBinding.Count : 0;

        public bool HasValidMuzzle { get; private set; }
        public Vector3 WorldMuzzlePos { get; private set; }
        public bool HasValidEject { get; private set; }
        public Vector3 WorldEjectPos { get; private set; }
        public Vector3 WorldEjectRight { get; private set; }
        public bool IsInspecting => _inspect.IsActive;
        public Camera ViewCamera => viewCamera;

        /// <summary>Nhóm súng (con của gốc đi theo camera): mọi giật/quán tính đặt ở đây (cho test, ảnh chụp).</summary>
        public Transform GunGroup => _gunG;
        /// <summary>Điểm đầu nòng (con của nhóm súng).</summary>
        public Transform MuzzleAnchor => _muzzleRef;
        /// <summary>Khoá nòng / khối trượt của mô hình (null nếu mô hình không có nút "action": m416, ump45, scar, vector, minigun).</summary>
        public Transform ActionPart => _actionTransform;
        /// <summary>Vị trí nghỉ của khoá nòng và hành trình lùi (m).</summary>
        public Vector3 ActionRestLocal => _actionBasePos;
        public float ActionTravel => _actionTravel;
        /// <summary>Chỗ đỡ tay trái (con của nhóm súng; xương tay trái gắn vào đây).</summary>
        public Transform SupportAnchor => _leftG;
        /// <summary>Hai cánh tay đang gắn (null nếu thiếu prefab).</summary>
        public ViewArmsRig ArmsRig => _armsRig;
        /// <summary>Số lần <see cref="LateSyncToCamera"/> đã chép lại tư thế camera (chẩn đoán trong trận).</summary>
        public int LateSyncCount { get; private set; }

        private void LateUpdate()
        {
            LateSyncToCamera();
        }

        /// <summary>
        /// Chép tư thế camera CUỐI khung (sau CameraDirector: cú ngóc FireJolt, Impulse, brain) vào gốc súng rồi cập nhật lại đầu nòng.
        /// Trước wave L gốc súng chỉ chép ở UpdateViewModel (thứ tự 50) nên cú ngóc camera sau đó kéo súng xuống trên màn hình, triệt tiêu
        /// ~50% độ dịch đầu nòng của AK (đo RecoilVisShots: 9,8 → 4,9 px). Giật đặt trong toạ độ của gốc nên không đổi; chỉ gốc đi theo camera.
        /// </summary>
        public void LateSyncToCamera()
        {
            if (_root == null || mainCamera == null || !_root.gameObject.activeSelf) return;
            Transform camT = mainCamera.transform;
            _root.SetPositionAndRotation(camT.position, camT.rotation);
            RefreshAnchors();
            LateSyncCount++;
        }

        public void Initialize(WeaponDatabase db, WeaponTables tables, Camera mainCam)
        {
            _db = db;
            _tables = tables;
            if (mainCam != null) mainCamera = mainCam;
            if (mainCamera == null) mainCamera = Camera.main;

            EnsureHierarchy();
            EnsureOverlayCamera();
            EnsureSharedMaterials();
        }

        public void RequestOrToggleInspect()
        {
            if (_inspect.IsActive)
            {
                _inspect.Cancel();
            }
            else
            {
                _inspect.Request = true;
            }
        }

        public void CancelInspect()
        {
            _inspect.Cancel();
        }

        /// <summary>Đổi tay áo góc 1 theo khoá trang phục ("blue", "red", "desert"…), nhớ lại để áp dụng khi dựng lại tay.</summary>
        public void SetSleeveKey(string key)
        {
            string next = string.IsNullOrEmpty(key) ? "blue" : key;
            _sleeveKey = next;
            if (_armsRig != null && _armsRig.Root != null)
            {
                DressArms();
            }
        }

        private static readonly int WetnessId = Shader.PropertyToID("_TT_Wetness");

        // Mặt ướt của tay đi chung đường với bản đồ (bản sao vật liệu, tối và bóng lên khi mưa).
        private readonly WetSurfaces _armsWet = new WetSurfaces();

        /// <summary>Gắn tay áo, găng theo khoá trang phục rồi bọc lại bằng bản sao ướt.</summary>
        private void DressArms()
        {
            _armsWet.Restore(); // trả vật liệu gốc trước khi đổi, không thì Restore sau này ghi đè tay áo mới
            ApplySleeve(_armsRig.Root, OutfitLook.SleeveMaterial(_sleeveKey));
            ApplyGloves(_armsRig.Root, GloveMaterial(_sleeveKey));
            _armsWet.BindRoot(_armsRig.Root);
        }

        /// <summary>Găng hai màu theo phe: nâu coyote cho phe Đỏ / sa mạc, xanh ô liu sẫm cho phần còn lại.</summary>
        public static Material GloveMaterial(string key)
        {
            return Resources.Load<Material>(key == "red" || key == "desert" ? "Soldier_Glove_red" : "Soldier_Glove_blue");
        }

        /// <summary>Thay vật liệu găng (tên "FpGlove…" của glb hoặc "Soldier_Glove_…").</summary>
        public static void ApplyGloves(GameObject armsRoot, Material glove)
        {
            if (armsRoot == null || glove == null) return;
            foreach (Renderer rend in armsRoot.GetComponentsInChildren<Renderer>(true))
            {
                Material[] shared = rend.sharedMaterials;
                bool changed = false;
                for (int j = 0; j < shared.Length; j++)
                {
                    string n = shared[j] != null ? shared[j].name : "";
                    if (!n.StartsWith("FpGlove", StringComparison.Ordinal) && !n.StartsWith("Soldier_Glove_", StringComparison.Ordinal)) continue;
                    shared[j] = glove;
                    changed = true;
                }

                if (changed) rend.sharedMaterials = shared;
            }
        }

        /// <summary>
        /// Khoảng từ mắt tới gốc súng (chỗ tay cầm) khi ngắm (m). Phải nhỏ: báng dài ~30 cm sau gốc súng, xa hơn ~13 cm là
        /// phần sau cò hiện thành cột giữa màn hình. Số của 5 khẩu đo trên mesh (FpArmsTests); khẩu khác lấy theo lớp.
        /// </summary>
        public static float AdsForward(string weaponId, string weaponClass)
        {
            switch (weaponId)
            {
                case "m416": case "sks": return 0.09f;
                case "akm": return 0.11f;
                case "ump45": case "awm": return 0.13f;
            }

            switch (weaponClass)
            {
                case "pistol": return 0.30f;
                case "smg": return 0.13f;
                case "ar": case "dmr": case "sniper": return 0.11f;
                default: return 0.40f;
            }
        }

        /// <summary>Gốc súng ra trước khi cầm ngang hông (m): súng dài, tiểu liên lùi về gần thân để phần lớn báng ra ngoài khung.</summary>
        public static float HipForward(string weaponClass)
        {
            switch (weaponClass)
            {
                case "ar": case "dmr": case "sniper": return 0.30f;
                case "smg": return 0.32f;
                default: return GunHold.For(weaponClass).Z;
            }
        }

        /// <summary>Thay vật liệu tay áo trên mọi renderer có tên vật liệu chứa "casualsuit", "shirt" hoặc "Soldier_Sleeve_".</summary>
        public static int ApplySleeve(GameObject armsRoot, Material sleeve)
        {
            if (armsRoot == null || sleeve == null) return 0;

            Renderer[] renderers = armsRoot.GetComponentsInChildren<Renderer>(true);
            int swapped = 0;
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer rend = renderers[i];
                if (rend == null) continue;
                Material[] shared = rend.sharedMaterials;
                if (shared == null || shared.Length == 0) continue;

                bool changed = false;
                for (int j = 0; j < shared.Length; j++)
                {
                    Material m = shared[j];
                    if (m == null || string.IsNullOrEmpty(m.name)) continue;
                    if (!IsSleeveMaterialName(m.name)) continue;
                    shared[j] = sleeve;
                    changed = true;
                }

                if (changed)
                {
                    rend.sharedMaterials = shared;
                    swapped++;
                }
            }

            return swapped;
        }

        private static bool IsSleeveMaterialName(string matName)
        {
            return matName.IndexOf("casualsuit", StringComparison.OrdinalIgnoreCase) >= 0
                || matName.IndexOf("shirt", StringComparison.OrdinalIgnoreCase) >= 0
                || matName.StartsWith("Soldier_Sleeve_", StringComparison.OrdinalIgnoreCase);
        }

        public void TriggerLandKick(float power, float randVal)
        {
            ViewInertia.LandKick(_inertia, power, () => randVal);
        }

        public void UpdateViewModel(
            double nowMs,
            float rawDt,
            bool show,
            bool firstPerson,
            WeaponDef def,
            string sightId,
            string atts,
            int magCount,
            FireState fireState,
            FireStance stance,
            Vector3 feetPos,
            float viewYawDeg,
            float viewPitchDeg,
            double swapAtMs,
            double swapDurSec,
            float wallFactor,
            bool flashless)
        {
            if (_root == null) EnsureHierarchy();
            if (viewCamera == null || mainCamera == null) EnsureOverlayCamera();
            ApplyShowcase(nowMs, ref def, ref sightId, ref atts, ref magCount, ref fireState, ref stance); // WeaponViewModel.Showcase.cs

            _flashless = flashless;
            float dt = Mathf.Min(rawDt, 0.05f);

            // Vận tốc thế giới của người chơi.
            Vector3 velWorld = Vector3.zero;
            if (_hadPos && rawDt > 1e-4f)
            {
                velWorld = (feetPos - _lastFeetPos) / rawDt;
                if (velWorld.sqrMagnitude > 400f) velWorld = Vector3.zero;
            }
            _lastFeetPos = feetPos;
            _hadPos = true;

            string wId = def != null ? def.Id : "";
            string skinId = ResolveSkinId(wId);
            if (_builtW == null
                || !string.Equals(wId, _builtW, StringComparison.Ordinal)
                || !string.Equals(sightId ?? "", _builtSight, StringComparison.Ordinal)
                || !string.Equals(atts ?? "", _builtAtts, StringComparison.Ordinal)
                || !string.Equals(skinId ?? "", _builtSkin, StringComparison.Ordinal))
            {
                RebuildWeaponVisual(def, sightId, atts, skinId);
                _builtW = wId;
                _builtSight = sightId ?? "";
                _builtAtts = atts ?? "";
                _builtSkin = skinId ?? "";
                _builtKey = $"{wId}|{sightId}|{atts}|{skinId}";
            }
            string key = _builtKey;

            bool visible = show && firstPerson && def != null && !(stance.Aiming && stance.Scoped && stance.AdsT > 0.85f);
            if (_root.gameObject.activeSelf != visible)
            {
                _root.gameObject.SetActive(visible);
            }
            if (viewCamera != null && viewCamera.enabled != visible)
            {
                viewCamera.enabled = visible;
            }

            if (!visible)
            {
                HasValidMuzzle = false;
                HasValidEject = false;
                _lastFiredCount = fireState.Recoil.Fired;
                _recoil.Reset();
                ViewInertia.ResetInertia(_inertia, -viewYawDeg * Mathf.Deg2Rad, viewPitchDeg * Mathf.Deg2Rad);
                _hadPos = false;
                if (_inspect.IsActive) _inspect.Cancel();
                _inspect.Weight = 0f;
                _inspect.Request = false;
                return;
            }

            // Đồng bộ root theo Main Camera + cập nhật FOV gốc cho ViewCamera.
            Transform camT = mainCamera.transform;
            _root.SetPositionAndRotation(camT.position, camT.rotation);
            if (viewCamera != null)
            {
                viewCamera.fieldOfView = GunHold.ViewmodelFov(GameSettings.Current.fov); // FOV riêng: súng không méo khi FOV thế giới rộng
                viewCamera.transform.localPosition = Vector3.zero;
                viewCamera.transform.localRotation = Quaternion.identity;
            }

            float ease12 = Mathf.Min(1f, dt * 12f);
            float ease14 = Mathf.Min(1f, dt * 14f);
            float ease8 = Mathf.Min(1f, dt * 8f);
            _wall += (wallFactor - _wall) * ease12;
            float aimTarget = stance.Aiming ? 1f - _wall : 0f;
            _aim += (aimTarget - _aim) * ease14;
            _sprint += ((stance.Sprinting && !stance.Aiming ? 1f : 0f) - _sprint) * ease8;

            _idleT += dt;
            if (stance.Moving && !stance.Airborne)
            {
                float rate = 12.5f + Mathf.Clamp((float)stance.Speed, 0f, 10f) * 1.1f;
                _bob += dt * rate;
            }

            float swapT = swapDurSec > 0.001 ? (float)((nowMs - swapAtMs) / (swapDurSec * 1000.0)) : 1f;
            float raise = 1f - Ramp(swapT, 0f, 1f);

            bool reloadingNow = fireState.Gun.ReloadUntil > nowMs;
            float insT = _inspect.HoldSec >= 0f ? _inspect.HoldSec : (float)((nowMs - _inspect.AtMs) / 1000.0);

            if (_inspect.Request)
            {
                _inspect.Request = false;
                if (def != null && !stance.Aiming && !reloadingNow && !stance.Sprinting && raise < 0.05f && !_inspect.IsActive)
                {
                    _inspect.Start(nowMs, key);
                }
            }

            if (_inspect.IsActive &&
                (insT >= ViewInspect.Duration ||
                 fireState.Recoil.Fired != _lastFiredCount ||
                 stance.Aiming ||
                 reloadingNow ||
                 stance.Sprinting ||
                 swapAtMs > _inspect.AtMs ||
                 key != _inspect.InspectHeld))
            {
                _inspect.Cancel();
            }

            if (_inspect.IsActive)
            {
                ViewInspect.Evaluate(insT, ref _inspectPose);
            }
            else
            {
                _inspect.Weight *= Mathf.Exp(-dt * 28f);
                if (_inspect.Weight < 0.002f) _inspect.Weight = 0f;
            }
            float insW = _inspect.Weight;

            // Phát bắn mới -> đá lò xo súng & chớp lửa.
            if (fireState.Recoil.Fired != _lastFiredCount)
            {
                int n = fireState.Recoil.Fired - _lastFiredCount;
                _lastFiredCount = fireState.Recoil.Fired;
                RecoilProfile recoilProfile = RecoilFeel.ProfileFor(_weaponClass);
                _recoil.Fire(in recoilProfile, _aim, n, UnityEngine.Random.value, UnityEngine.Random.value, UnityEngine.Random.value);
                _actionAtMs = nowMs;
                _flashUntilMs = nowMs + 45.0;

                if (_flashGroup != null)
                {
                    float big = (_weaponClass == "sniper" || _weaponClass == "shotgun" || _weaponClass == "dmr") ? 1.5f
                        : (_weaponClass == "pistol" || _weaponClass == "smg") ? 0.8f : 1f;
                    _flashGroup.localScale = Vector3.one * (big * (0.8f + UnityEngine.Random.value * 0.45f));
                    _flashGroup.localRotation = Quaternion.Euler(0f, 0f, UnityEngine.Random.value * 180f);
                }
            }

            RecoilProfile stepProfile = RecoilFeel.ProfileFor(_weaponClass);
            _recoil.Step(in stepProfile, dt);

            // Quán tính súng.
            Vector3 velCam = Quaternion.Inverse(camT.rotation) * velWorld;
            ViewInertia.UpdateInertia(
                _inertia,
                dt,
                -viewYawDeg * Mathf.Deg2Rad,
                viewPitchDeg * Mathf.Deg2Rad,
                velCam.x,
                velWorld.y,
                -velCam.z,
                _aim,
                stance.Airborne);

            float bobAmt = (0.008f + Mathf.Min(1f, (float)stance.Speed / 7f) * 0.02f)
                * (1f - _aim * 0.85f)
                * (stance.Moving && !stance.Airborne ? 1f : 0.15f);
            float bobX = Mathf.Sin(_bob) * bobAmt + (float)_inertia.X;
            float bobY = (Mathf.Abs(Mathf.Cos(_bob)) - 0.5f) * bobAmt + (float)_inertia.Y;
            float bobRoll = Mathf.Sin(_bob) * bobAmt * 1.6f;

            // Nạp đạn.
            float rProg = reloadingNow && fireState.Gun.ReloadDur > 0.001
                ? Mathf.Clamp01(1f - (float)((fireState.Gun.ReloadUntil - nowMs) / (fireState.Gun.ReloadDur * 1000.0)))
                : 1f;
            float tiltK = reloadingNow ? Ramp(rProg, 0f, 0.12f) * (1f - Ramp(rProg, 0.86f, 1f)) : 0f;

            float hip = 1f - _aim;
            float ip = insW * (_weaponClass == "pistol" ? 0.75f : 1f);
            bool isPistol = _weaponClass == "pistol";

            // Ngón trỏ rời cò khi chạy (nạp đạn giữ nguyên: duỗi thẳng nhìn như bàn tay xoè, rời tay cầm); khuỷu dạt ra khi ngắm. Đặt trước khoá nòng vì khoá nòng đè tay phải.
            if (_armsRig != null)
            {
                _armsRig.SetStance(_aim, _sprint);
                _armsWet.Apply(Shader.GetGlobalFloat(WetnessId) * 0.6f); // vải, da ướt tối đi nhưng không bóng như nhựa
            }

            // Khoá nòng súng bắn tỉa (WeaponViewModel.Bolt.cs): tay phải, cần khoá, súng nhún theo thao tác.
            bool boltGun = UpdateBoltCycle(nowMs, def, fireState, reloadingNow);
            BoltGunJolt(out float boltDx, out float boltRoll, out float boltPitch);

            // Vị trí súng trong toạ độ camera Unity (+X phải, +Y lên, +Z trước mặt).
            GunHoldPose hold = GunHold.For(_weaponClass); // GunHold.cs: tư thế cầm theo lớp súng
            GunHold.Idle(_idleT, _aim, stance.Moving ? 1f : 0f, out float idleDy, out float idlePitch);
            float gx = boltDx + hold.X * hip + bobX + _recoil.SideMeters - _wall * 0.06f - _sprint * 0.06f - tiltK * 0.06f + raise * 0.05f + _inspectPose.Px * ip;
            float gy = -hold.Down * hip - _sightHeight * _aim - _recoil.DropMeters + _recoil.BuzzMeters + bobY + idleDy - _wall * 0.06f - _sprint * hold.SprintDrop + tiltK * 0.03f - raise * 0.32f + _inspectPose.Py * ip;
            float gzThree = -HipForward(_weaponClass) * hip - AdsForward(_weaponId, _weaponClass) * _aim + _recoil.BackMeters + _wall * 0.24f + _sprint * hold.SprintBack + tiltK * 0.05f + (float)_inertia.Z + _inspectPose.Pz * ip;
            _gunG.localPosition = new Vector3(gx, gy, -gzThree);

            // Góc súng (quy đổi từ Three.js camera space -Z sang Unity +Z).
            float rx = boltPitch + idlePitch + hold.CantPitch * hip - _sprint * hold.SprintPitch + _recoil.RiseDeg * Mathf.Deg2Rad + _wall * 1.05f + (float)_inertia.Rx + tiltK * 0.2f - raise * 0.9f + _inspectPose.Rx * insW;
            float ry = _recoil.SideMeters * RecoilFeel.YawPerSideMeter + hold.CantYaw * hip + _sprint * hold.SprintYaw + _wall * 0.25f + raise * 0.3f + (float)_inertia.Ry + _inspectPose.Ry * insW;
            float rz = boltRoll + _recoil.RollDeg * Mathf.Deg2Rad + hold.CantRoll * hip + _sprint * hold.SprintRoll + _wall * 0.35f + tiltK * 0.55f + (float)_inertia.Rz + bobRoll + _inspectPose.Rz * insW;
            _gunG.localRotation = Quaternion.AngleAxis(-rx * Mathf.Rad2Deg, Vector3.right)
                * Quaternion.AngleAxis(-ry * Mathf.Rad2Deg, Vector3.up)
                * Quaternion.AngleAxis(rz * Mathf.Rad2Deg, Vector3.forward);

            // Hoạt ảnh băng đạn và tay trái.
            bool topMag = _magCenter.y > 0.1f;
            if (_magTransform != null)
            {
                float outK = reloadingNow && _hasMag ? Ramp(rProg, 0.12f, 0.30f) : 0f;
                float backK = reloadingNow && _hasMag ? Ramp(rProg, 0.62f, 0.76f) : 1f;
                bool gone = reloadingNow && _hasMag && rProg > 0.30f && rProg < 0.62f;
                bool launcherEmpty = _weaponClass == "launcher" && magCount <= 0 && !(reloadingNow && rProg >= 0.62f);
                _magTransform.gameObject.SetActive(!gone && !launcherEmpty);
                float drop = rProg < 0.5f ? outK : 1f - backK;
                _magTransform.localPosition = _magBasePos + new Vector3(
                    topMag ? -0.06f * drop : 0f,
                    (topMag ? 0.2f : -0.22f) * drop,
                    -0.03f * drop);
                _magTransform.localRotation = _magBaseRot * Quaternion.Euler(
                    (topMag ? -0.25f : 0.35f) * drop * Mathf.Rad2Deg,
                    0f,
                    (topMag ? 0.4f : 0f) * drop * Mathf.Rad2Deg);
            }

            if (_leftG != null)
            {
                Vector3 lv = _supportOffset;
                if (reloadingNow && def.Shell > 0)
                {
                    double into = fireState.Gun.ReloadDur * rProg - def.Reload;
                    float ph = into > 0 ? (float)((into % def.Shell) / def.Shell) : 0f;
                    float away = into > 0 ? Bump(ph, 0f, 0.9f) : 0f;
                    var w = new Vector3(0f, -0.02f, 0.06f);
                    lv = Vector3.Lerp(lv, w, Ramp(rProg, 0f, 0.08f) * (1f - Ramp(rProg, 0.94f, 1f)));
                    lv.y -= away * 0.2f;
                    lv.x -= away * 0.06f;
                    lv.z -= away * 0.05f;
                }
                else if (reloadingNow)
                {
                    float toMag = Ramp(rProg, 0.08f, 0.20f);
                    float down = Ramp(rProg, 0.20f, 0.36f) * (1f - Ramp(rProg, 0.44f, 0.60f));
                    float home = Ramp(rProg, 0.76f, 0.90f);
                    var magTarget = new Vector3(_magCenter.x - 0.01f, _magCenter.y + (topMag ? 0.05f : -0.07f), _magCenter.z);
                    lv = Vector3.Lerp(lv, magTarget, toMag * (1f - home));
                    lv.y += down * (topMag ? 0.22f : -0.42f);
                    lv.z -= down * 0.12f;
                    lv.x -= down * 0.08f;
                    if (rProg > 0.62f && rProg < 0.76f) lv.y += 0.02f * Bump(rProg, 0.62f, 0.76f);
                }

                lv.z += _inspectPose.Hand * insW;
                lv.y += _inspectPose.Hand * insW * 0.12f;
                _leftG.localPosition = lv;

                if (_spareMag != null)
                {
                    bool showSpare = reloadingNow && _hasMag && rProg > 0.36f && rProg < 0.62f;
                    if (_spareMag.gameObject.activeSelf != showSpare) _spareMag.gameObject.SetActive(showSpare);
                }
            }

            // Khoá nòng / khối trượt.
            if (_actionTransform != null)
            {
                float since = (float)((nowMs - _actionAtMs) / 1000.0);
                float k = 0f;
                if (_weaponClass == "sniper") k = _bolt.Pull; // chu trình đầy đủ ở WeaponViewModel.Bolt.cs
                else if (def.Pump) k = Bump(since, 0.12f, 0.50f);
                else k = RecoilVisMath.ActionCycle(since, isPistol);

                if (isPistol && magCount <= 0 && !reloadingNow) k = 1f;
                if (reloadingNow && !isPistol && def.Shell <= 0) k = Mathf.Max(k, Bump(rProg, 0.80f, 0.94f));
                if (reloadingNow && isPistol) k = Mathf.Max(k, 1f - Ramp(rProg, 0.78f, 0.86f));

                _actionTransform.localPosition = _actionBasePos + new Vector3(0f, 0f, -_actionTravel * k);
                if (boltGun) ApplyBoltAction();
                if (def.Pump && _leftG != null)
                {
                    Vector3 lp = _leftG.localPosition;
                    lp.z -= _actionTravel * k;
                    _leftG.localPosition = lp;
                }
            }

            // Chớp lửa đầu nòng.
            if (_flashGroup != null)
            {
                bool flashOn = LegacyFlashQuads && nowMs < _flashUntilMs && !_flashless;
                if (_flashGroup.gameObject.activeSelf != flashOn)
                {
                    _flashGroup.gameObject.SetActive(flashOn);
                }
            }

            RefreshAnchors();
        }

        /// <summary>Cập nhật vị trí đầu nòng / cửa thoát vỏ đạn theo tư thế súng hiện tại.</summary>
        private void RefreshAnchors()
        {
            _armsRig?.AimShoulders(_root);

            if (_muzzleRef != null)
            {
                WorldMuzzlePos = _muzzleRef.position;
                HasValidMuzzle = true;
            }
            if (_ejectRef != null)
            {
                WorldEjectPos = _ejectRef.position;
                WorldEjectRight = _gunG.right;
                HasValidEject = true;
            }
        }

        public float MeasureWallRaiseFactor(Vector3 camPos, Vector3 camFwd, string weaponId, int worldMask)
        {
            if (string.IsNullOrEmpty(weaponId)) return 0f;
            SpecWrapper(weaponId, out float muzzleZ, out string wClass);
            float reach = wClass == "pistol" ? 0.62f : 0.4f + muzzleZ;
            int hitCount = Physics.RaycastNonAlloc(camPos, camFwd, _wallHits, reach + 0.15f, worldMask, QueryTriggerInteraction.Ignore);
            float minDist = float.PositiveInfinity;
            Vector3 hitNormal = Vector3.up;
            for (int i = 0; i < hitCount; i++)
            {
                if (_wallHits[i].distance < minDist)
                {
                    minDist = _wallHits[i].distance;
                    hitNormal = _wallHits[i].normal;
                }
            }
            if (!float.IsInfinity(minDist) && Mathf.Abs(hitNormal.y) < 0.6f)
            {
                return Mathf.Clamp01((reach + 0.15f - minDist) / (reach * 0.55f));
            }
            return 0f;
        }

        /// <summary>Phủ skin lên thân súng (chưa gắn ống ngắm, đầu nòng nên chúng giữ vật liệu gốc, như bản web).</summary>
        private void ApplyGunSkin(Transform body, string skinId)
        {
            if (string.IsNullOrEmpty(skinId)) return;
            _skinSet ??= new SkinMaterialSet(() => _procGunMat);
            _skinBinding = _skinSet.Bind(body, skinId);
            AppliedSkin = _skinBinding.SkinId;
        }

        private void SpecWrapper(string weaponId, out float muzzleZ, out string wClass)
        {
            muzzleZ = GunSpecs.Get(weaponId).Muzzle.z;
            wClass = _tables != null && _tables.Catalog.Weapons.TryGetValue(weaponId, out WeaponDef d) ? d.Class : "";
        }

        /// <summary>Id skin đang lắp cho khẩu này: bản đặt tay, hoặc từ PlayerState.skins của mình trong state server.</summary>
        private string ResolveSkinId(string weaponId)
        {
            if (string.IsNullOrEmpty(weaponId)) return "";
            if (SkinOverride != null) return SkinOverride;
            if (_net == null && Time.unscaledTime >= _nextNetFind)
            {
                _nextNetFind = Time.unscaledTime + 2f;
                _net = FindFirstObjectByType<NetClient>();
            }

            if (_net != null && _net.TryGetMyServerPlayer(out PlayerState me) && me != null && me.skins != null && me.skins.TryGetValue(weaponId, out string id))
                return id ?? "";
            return "";
        }

        private void RebuildWeaponVisual(WeaponDef def, string sightId, string atts, string skinId)
        {
            _skinBinding = null;
            AppliedSkin = "";
            _armsWet.Restore();
            if (_armsRig != null)
            {
                _armsRig.Destroy();
                _armsRig = null;
            }
            if (_gunVisualRoot != null)
            {
                DestroyObj(_gunVisualRoot.gameObject);
                _gunVisualRoot = null;
            }
            if (_spareMag != null)
            {
                for (int i = _spareMag.childCount - 1; i >= 0; i--)
                {
                    DestroyObj(_spareMag.GetChild(i).gameObject);
                }
            }

            _magTransform = null;
            _actionTransform = null;
            _magBasePos = Vector3.zero;
            _magBaseRot = Quaternion.identity;
            _magBaseScale = Vector3.one;
            _actionBasePos = Vector3.zero;
            _weaponId = def != null ? def.Id : "";
            _weaponClass = def != null ? def.Class : "";
            _sightId = sightId ?? "";
            _atts = atts ?? "";

            _bolt = default;
            _boltArmPosed = false;
            if (def == null)
            {
                return;
            }

            GunSpecs.Spec spec = GunSpecs.Get(_weaponId);
            _supportOffset = GunSpecs.SupportOffset(_weaponId, _atts);
            _magCenter = spec.MagCenter;
            _actionTravel = spec.Travel;
            _hasMag = spec.HasMag;

            _gunVisualRoot = new GameObject($"Gun_{_weaponId}").transform;
            _gunVisualRoot.SetParent(_gunG, false);

            GameObject gunPrefab = _db != null ? _db.GetGunPrefab(_weaponId) : null;
            bool usedRealGun = false;
            if (gunPrefab != null)
            {
                GameObject inst = Instantiate(gunPrefab, _gunVisualRoot, false);
                inst.name = "Model";
                _magTransform = FindChildByName(inst.transform, "mag");
                _actionTransform = FindChildByName(inst.transform, "action");
                usedRealGun = true;
                ApplyGunSkin(inst.transform, skinId);
                GunSpecs.ApplyBakedMaterial(inst.transform, _weaponId); // sau skin: skin đọc tên "gear:*" để chọn bộ phận
            }
            else
            {
                GunSpecs.BuildProceduralGun(_gunVisualRoot, _weaponId, _weaponClass, _procGunMat, out _magTransform, out _actionTransform, key => ResolveGearMaterial("gear:" + key));
                ApplyGunSkin(_gunVisualRoot, skinId);
            }

            if (_magTransform != null)
            {
                _magBasePos = _magTransform.localPosition;
                _magBaseRot = _magTransform.localRotation;
                _magBaseScale = _magTransform.localScale;
            }
            if (_actionTransform != null)
            {
                _actionBasePos = _actionTransform.localPosition;
            }
            BoltOnRebuild(spec, _weaponId);

            bool extMag = HasAttachment(_atts, "extmag") || HasAttachment(_atts, "extquick");
            if (_magTransform != null && extMag)
            {
                _magTransform.localScale = Vector3.Scale(_magBaseScale, new Vector3(1f, 1.35f, 1f));
            }

            // Đọc anchor từ manifest.json khi dùng mô hình thật, nếu thiếu thì dùng số đo GunSpecs.
            GunManifestModel gunManifest = null;
            _tables?.ManifestModels.TryGetValue("gun_" + _weaponId, out gunManifest);

            Vector3 muzzleLocal = spec.Muzzle;
            if (usedRealGun && gunManifest != null && gunManifest.Anchors.TryGetValue("muzzle", out Vector3 mAnc))
            {
                // Manifest đang ở toạ độ glTF (đảo X sang Unity).
                muzzleLocal = new Vector3(-mAnc.x, mAnc.y, mAnc.z);
            }
            Vector3 muzzleBase = muzzleLocal;
            muzzleLocal.z += GunSpecs.MuzzleExtra(_weaponId, _atts);

            // Gắn phụ kiện đầu nòng (comp / flashhider / suppressor / choke).
            AttachMuzzleDevice(_gunVisualRoot, muzzleBase, _atts, _weaponClass == "pistol");

            // Gắn ống ngắm trên ray và tính độ cao đường ngắm cho ADS.
            // Số đo ray ở GunSpecs.RailSeatOf (đo từ mesh thân; anchor "rail" của manifest lệch tới 7 cm ở AKM, UMP45, SCAR).
            float ironSightY = spec.Sight;
            if (usedRealGun && gunManifest != null && gunManifest.Anchors.TryGetValue("sight", out Vector3 sAnc))
            {
                ironSightY = sAnc.y;
            }

            if (!string.IsNullOrEmpty(_sightId))
            {
                var sightParent = new GameObject($"Sight_{_sightId}").transform;
                sightParent.SetParent(_gunVisualRoot, false);

                GameObject sightPrefab = _db != null ? _db.GetSightPrefab(_sightId) : null;
                GunManifestModel sightManifest = null;
                _tables?.ManifestModels.TryGetValue("gun_att_" + _sightId, out sightManifest);
                // Hộp bao của ống (toạ độ gốc của nó): GLB lấy từ manifest, ống thủ tục dài len, đáy ở y = 0 (đã có chân đế).
                GunSpecs.ProceduralSightBounds(_sightId, out Vector3 sMin, out Vector3 sMax);
                if (sightPrefab != null && sightManifest != null)
                {
                    sMin = sightManifest.BoundsMin;
                    sMax = sightManifest.BoundsMax;
                }

                Vector3 railPos = GunSpecs.SightParent(_weaponId, sMin, sMax);
                sightParent.localPosition = railPos;
                if (sightPrefab != null)
                {
                    Instantiate(sightPrefab, sightParent, false);
                    // Mô hình ống GLB chỉ có thân ống: thêm chân đế lấp khe giữa ray và đáy ống.
                    GunSpecs.BuildSightMount(sightParent, sMin, sMax, ResolveGearMaterial("gear:metal") ?? _procGunMat, new Color(0.18f, 0.19f, 0.20f), ResolveGearMaterial("gear:metal") == null);
                }
                else
                {
                    GunSpecs.BuildProceduralSight(sightParent, _sightId, _procGunMat, key => ResolveGearMaterial("gear:" + key));
                }

                float lensY = GunSpecs.OpticHeight(_sightId);
                float lensZ = _sightId == "holo" ? 0.028f : 0.015f;
                if (sightPrefab != null && sightManifest != null && sightManifest.Anchors.TryGetValue("lens", out Vector3 lAnc))
                {
                    lensY = lAnc.y;
                    lensZ = lAnc.z;
                }
                _sightHeight = railPos.y + lensY;

                // Chấm đỏ / vòng holo trên kính phản xạ.
                if (_sightId == "reddot" || _sightId == "holo")
                {
                    CreateReticle(sightParent, new Vector3(0f, lensY, lensZ), _sightId == "holo");
                }
            }
            else
            {
                _sightHeight = ironSightY;
                if (_weaponId == "scar")
                {
                    CreateReticle(_gunVisualRoot, new Vector3(0f, 0.178f, 0.015f), true);
                }
            }

            // Đặt anchor muzzle & eject.
            _muzzleRef.localPosition = muzzleLocal;
            _ejectRef.localPosition = spec.Eject;
            _leftG.localPosition = _supportOffset;

            // Băng đạn dự phòng cầm tay trái lúc thay băng.
            if (_hasMag && _spareMag != null)
            {
                GameObject spareBox = GameObject.CreatePrimitive(PrimitiveType.Cube);
                spareBox.name = "SpareMagMesh";
                spareBox.transform.SetParent(_spareMag, false);
                spareBox.transform.localScale = _weaponClass == "pistol" ? new Vector3(0.024f, 0.09f, 0.035f) : new Vector3(0.028f, 0.14f, 0.06f);
                DestroyObj(spareBox.GetComponent<Collider>());
                var sr = spareBox.GetComponent<Renderer>();
                Material spareMat = ResolveGearMaterial(_weaponId == "akm" ? "gear:bakelite" : "gear:poly") ?? _procGunMat;
                if (sr != null && spareMat != null) sr.sharedMaterial = spareMat;
            }

            // Hai cánh tay soldier_arms.glb.
            if (_db != null && _db.soldierArmsPrefab != null)
            {
                _armsRig = new ViewArmsRig(_db.soldierArmsPrefab, _gunG, _leftG, viewLayer);
                _armsRig.ApplyPose(_weaponClass, _atts, showLeft: true, weaponId: _weaponId);
                DressArms();
            }

            ApplyViewLayerAndShadows(_gunVisualRoot.gameObject);
            if (_spareMag != null) ApplyViewLayerAndShadows(_spareMag.gameObject);
            if (_flashGroup != null) ApplyViewLayerAndShadows(_flashGroup.gameObject);
        }

        private void AttachMuzzleDevice(Transform parent, Vector3 muzzleBase, string atts, bool isPistol)
        {
            if (string.IsNullOrEmpty(atts)) return;
            string[] list = atts.Split(',');
            for (int i = 0; i < list.Length; i++)
            {
                string id = list[i];
                if (id != "comp" && id != "flashhider" && id != "suppressor" && id != "choke") continue;
                var node = new GameObject($"MuzzleAtt_{id}").transform;
                node.SetParent(parent, false);
                node.localPosition = muzzleBase;
                GameObject prefab = _db != null ? _db.GetMuzzlePrefab(id) : null;
                if (prefab != null)
                {
                    Instantiate(prefab, node, false);
                }
                else
                {
                    GunSpecs.BuildProceduralMuzzleAttachment(node, id, isPistol, _procGunMat, key => ResolveGearMaterial("gear:" + key));
                }
                break;
            }
        }

        private void CreateReticle(Transform parent, Vector3 localPos, bool ring)
        {
            Vector3 reticlePos = new Vector3(localPos.x, localPos.y, localPos.z - 0.002f);
            var dot = GameObject.CreatePrimitive(PrimitiveType.Quad);
            dot.name = "ReticleDot";
            dot.transform.SetParent(parent, false);
            dot.transform.localPosition = reticlePos;
            dot.transform.localScale = new Vector3(0.0045f, 0.0045f, 1f);
            DestroyObj(dot.GetComponent<Collider>());
            var dr = dot.GetComponent<Renderer>();
            if (dr != null && _reticleMat != null) dr.sharedMaterial = _reticleMat;

            if (ring)
            {
                var outer = GameObject.CreatePrimitive(PrimitiveType.Quad);
                outer.name = "ReticleHolo";
                outer.transform.SetParent(parent, false);
                outer.transform.localPosition = reticlePos;
                outer.transform.localScale = new Vector3(0.015f, 0.015f, 1f);
                DestroyObj(outer.GetComponent<Collider>());
                var rr = outer.GetComponent<Renderer>();
                if (rr != null && _reticleMat != null) rr.sharedMaterial = _reticleMat;
            }
        }

        private void EnsureHierarchy()
        {
            if (_root != null) return;
            _root = new GameObject("ViewModelRoot").transform;
            _root.SetParent(transform, false);

            _gunG = new GameObject("GunGroup").transform;
            _gunG.SetParent(_root, false);

            _leftG = new GameObject("LeftHandSupport").transform;
            _leftG.SetParent(_gunG, false);

            _spareMag = new GameObject("SpareMag").transform;
            _spareMag.SetParent(_leftG, false);
            _spareMag.localPosition = new Vector3(0.005f, 0.045f, 0f);
            _spareMag.gameObject.SetActive(false);

            _ejectRef = new GameObject("EjectPort").transform;
            _ejectRef.SetParent(_gunG, false);

            _muzzleRef = new GameObject("Muzzle").transform;
            _muzzleRef.SetParent(_gunG, false);

            _flashGroup = new GameObject("MuzzleFlash").transform;
            _flashGroup.SetParent(_muzzleRef, false);
            // Wave L thay chớp lửa nòng bằng hệ hạt nhiều lớp (WeaponFxPool.Muzzle, layer viewmodel). 3 quad cũ (Star + 2 lưỡi) chỉ còn dựng khi
            // bật cờ này; mặc định ẩn hẳn (không tạo, không vẽ) để không chồng thành khối cam phẳng trên nòng.
            if (LegacyFlashQuads) BuildMuzzleFlashVisual(_flashGroup);
            _flashGroup.gameObject.SetActive(false);
        }

        private void BuildMuzzleFlashVisual(Transform parent)
        {
            EnsureSharedMaterials();
            // Sao lửa nhìn từ sau + 2 lưỡi lửa dọc nòng.
            CreateFlashQuad(parent, "Star", new Vector3(0f, 0f, 0.02f), Quaternion.identity, new Vector3(0.14f, 0.14f, 1f));
            CreateFlashQuad(parent, "TongueH", new Vector3(0f, 0f, 0.10f), Quaternion.Euler(90f, 0f, 0f), new Vector3(0.07f, 0.20f, 1f));
            CreateFlashQuad(parent, "TongueV", new Vector3(0f, 0f, 0.10f), Quaternion.Euler(0f, 90f, 90f), new Vector3(0.07f, 0.20f, 1f));
        }

        private void CreateFlashQuad(Transform parent, string name, Vector3 pos, Quaternion rot, Vector3 scale)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            go.transform.localScale = scale;
            DestroyObj(go.GetComponent<Collider>());
            var r = go.GetComponent<Renderer>();
            if (r != null && _flashMat != null) r.sharedMaterial = _flashMat;
        }

        private void EnsureOverlayCamera()
        {
            if (mainCamera == null) mainCamera = Camera.main;
            if (mainCamera == null) return;

            int layerMask = 1 << viewLayer;
            mainCamera.cullingMask &= ~layerMask;

            if (viewCamera == null)
            {
                Transform existing = mainCamera.transform.Find("ViewModelCamera");
                if (existing != null) viewCamera = existing.GetComponent<Camera>();
            }
            if (viewCamera == null)
            {
                var go = new GameObject("ViewModelCamera");
                go.transform.SetParent(mainCamera.transform, false);
                viewCamera = go.AddComponent<Camera>();
            }

            viewCamera.cullingMask = layerMask;
            viewCamera.nearClipPlane = 0.03f;
            viewCamera.farClipPlane = 5f;
            viewCamera.fieldOfView = GunHold.ViewmodelFov(GameSettings.Current.fov); // FOV riêng: súng không méo khi FOV thế giới rộng

            var viewData = viewCamera.GetUniversalAdditionalCameraData();
            viewData.renderType = CameraRenderType.Overlay;
            viewData.renderShadows = false;
            viewData.renderPostProcessing = true;

            var mainData = mainCamera.GetUniversalAdditionalCameraData();
            if (!mainData.cameraStack.Contains(viewCamera))
            {
                mainData.cameraStack.Add(viewCamera);
            }
        }

        private void EnsureSharedMaterials()
        {
            if (_flashMat == null)
            {
                _flashMat = _db != null && _db.muzzleFlashMaterial != null
                    ? _db.muzzleFlashMaterial
                    : CreateFallbackUnlit(new Color(1f, 0.72f, 0.25f, 0.9f), additive: true);
            }
            if (_reticleMat == null)
            {
                _reticleMat = _db != null && _db.reticleMaterial != null
                    ? _db.reticleMaterial
                    : CreateFallbackUnlit(new Color(1f, 0.1f, 0.08f, 1f), additive: true);
            }
            if (_procGunMat == null)
            {
                if (_db != null && _db.proceduralGunMaterial != null)
                {
                    _procGunMat = _db.proceduralGunMaterial;
                }
                else
                {
                    Shader lit = ShaderLibrary.ResolveLit();
                    if (lit != null)
                    {
                        _procGunMat = new Material(lit) { color = new Color(0.25f, 0.26f, 0.28f) };
                        _procGunMat.SetFloat("_Smoothness", 0.45f);
                        _procGunMat.SetFloat("_Metallic", 0.5f);
                    }
                }
            }
        }

        private static Material CreateFallbackUnlit(Color col, bool additive)
        {
            Shader s = ShaderLibrary.ResolveUnlit();
            if (s == null) return null;
            var m = new Material(s) { color = col };
            if (additive)
            {
                m.SetFloat("_Surface", 1f);
                m.SetFloat("_Blend", 2f); // Additive
                m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                m.SetInt("_DstBlend", (int)BlendMode.One);
                m.SetInt("_ZWrite", 0);
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.renderQueue = (int)RenderQueue.Transparent;
            }
            return m;
        }

        private void ApplyViewLayerAndShadows(GameObject go)
        {
            go.layer = viewLayer;
            Renderer[] renderers = go.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer rend = renderers[i];
                rend.gameObject.layer = viewLayer;
                rend.shadowCastingMode = ShadowCastingMode.Off;
                EnsureMeshUvs(rend);
                ReplacePlaceholderGearMaterials(rend);
            }
        }

        private static void EnsureMeshUvs(Renderer rend)
        {
            if (rend is MeshRenderer)
            {
                MeshFilter mf = rend.GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh != null)
                {
                    mf.sharedMesh = GunMeshUvCache.GetOrBuildBoxUvMesh(mf.sharedMesh);
                }
            }
        }

        private void ReplacePlaceholderGearMaterials(Renderer rend)
        {
            Material[] shared = rend.sharedMaterials;
            if (shared == null || shared.Length == 0) return;

            bool changed = false;
            for (int i = 0; i < shared.Length; i++)
            {
                Material src = shared[i];
                if (src == null || string.IsNullOrEmpty(src.name)) continue;
                string key = src.name.Replace(" (Instance)", "").Trim();
                if (!key.StartsWith("gear:", StringComparison.OrdinalIgnoreCase)) continue;
                Material resolved = ResolveGearMaterial(key);
                if (resolved != null)
                {
                    shared[i] = resolved;
                    changed = true;
                }
            }

            if (changed)
            {
                rend.sharedMaterials = shared;
            }
        }

        private Material ResolveGearMaterial(string gearKey)
        {
            if (_db != null)
            {
                Material dbMat = _db.GetGearMaterial(gearKey);
                if (dbMat != null) return dbMat;
            }

            if (_gearMats.TryGetValue(gearKey, out Material cached) && cached != null)
            {
                return cached;
            }

            Shader lit = ShaderLibrary.ResolveLit();
            if (lit == null) return null;

            Material mat = new Material(lit) { name = gearKey + "_URP" };
            string sub = gearKey.Length > 5 ? gearKey.Substring(5).ToLowerInvariant() : "";
            switch (sub)
            {
                case "reflex":
                case "glass":
                case "lens":
                    mat.SetColor("_BaseColor", sub == "reflex" ? new Color(0.65f, 0.52f, 0.28f, 0.16f) : new Color(0.22f, 0.45f, 0.65f, 0.22f));
                    mat.SetFloat("_Surface", 1f);
                    mat.SetFloat("_Blend", 0f);
                    mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                    mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                    mat.SetInt("_ZWrite", 0);
                    mat.SetFloat("_Smoothness", 0.94f);
                    mat.SetFloat("_Metallic", 0.25f);
                    mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    mat.renderQueue = (int)RenderQueue.Transparent;
                    break;
                case "poly":
                case "polymer":
                    mat.SetColor("_BaseColor", new Color(0.10f, 0.105f, 0.115f, 1f));
                    mat.SetFloat("_Metallic", 0.04f);
                    mat.SetFloat("_Smoothness", 0.32f);
                    break;
                case "tan":
                    mat.SetColor("_BaseColor", new Color(0.62f, 0.54f, 0.39f, 1f));
                    mat.SetFloat("_Metallic", 0.10f);
                    mat.SetFloat("_Smoothness", 0.38f);
                    break;
                case "olive":
                    mat.SetColor("_BaseColor", new Color(0.28f, 0.34f, 0.21f, 1f));
                    mat.SetFloat("_Metallic", 0.05f);
                    mat.SetFloat("_Smoothness", 0.34f);
                    break;
                case "wood":
                case "darkwood":
                    mat.SetColor("_BaseColor", sub == "darkwood" ? new Color(0.24f, 0.12f, 0.06f, 1f) : new Color(0.38f, 0.21f, 0.10f, 1f));
                    mat.SetFloat("_Metallic", 0.0f);
                    mat.SetFloat("_Smoothness", 0.42f);
                    break;
                case "bakelite":
                    mat.SetColor("_BaseColor", new Color(0.32f, 0.14f, 0.09f, 1f));
                    mat.SetFloat("_Metallic", 0.02f);
                    mat.SetFloat("_Smoothness", 0.44f);
                    break;
                case "rubber":
                    mat.SetColor("_BaseColor", new Color(0.05f, 0.05f, 0.055f, 1f));
                    mat.SetFloat("_Metallic", 0.0f);
                    mat.SetFloat("_Smoothness", 0.18f);
                    break;
                case "steel":
                    mat.SetColor("_BaseColor", new Color(0.55f, 0.57f, 0.60f, 1f));
                    mat.SetFloat("_Metallic", 0.90f);
                    mat.SetFloat("_Smoothness", 0.66f);
                    break;
                case "brass":
                    mat.SetColor("_BaseColor", new Color(0.75f, 0.58f, 0.25f, 1f));
                    mat.SetFloat("_Metallic", 0.88f);
                    mat.SetFloat("_Smoothness", 0.64f);
                    break;
                default: // metal / misc
                    mat.SetColor("_BaseColor", new Color(0.17f, 0.18f, 0.20f, 1f));
                    mat.SetFloat("_Metallic", 0.82f);
                    mat.SetFloat("_Smoothness", 0.54f);
                    break;
            }

            _gearMats[gearKey] = mat;
            return mat;
        }

        private static Transform FindChildByName(Transform root, string targetName)
        {
            if (root.name == targetName) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                Transform found = FindChildByName(root.GetChild(i), targetName);
                if (found != null) return found;
            }
            return null;
        }

        private static bool HasAttachment(string atts, string id)
        {
            if (string.IsNullOrEmpty(atts)) return false;
            string[] list = atts.Split(',');
            for (int i = 0; i < list.Length; i++)
            {
                if (list[i] == id) return true;
            }
            return false;
        }

        private static float Ramp(float t, float a, float b)
        {
            float k = Mathf.Clamp01((t - a) / Mathf.Max(1e-5f, b - a));
            return k * k * (3f - 2f * k);
        }

        private static float Bump(float t, float a, float b)
        {
            if (t <= a || t >= b) return 0f;
            return Mathf.Sin(((t - a) / (b - a)) * Mathf.PI);
        }

        private static void DestroyObj(UnityEngine.Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(obj);
            else UnityEngine.Object.DestroyImmediate(obj);
        }

        private void OnDestroy()
        {
            _skinBinding = null;
            _skinSet?.Dispose();
            _skinSet = null;
            _armsWet.Restore();
            if (_armsRig != null)
            {
                _armsRig.Destroy();
                _armsRig = null;
            }
            if (viewCamera != null && mainCamera != null)
            {
                var mainData = mainCamera.GetUniversalAdditionalCameraData();
                mainData.cameraStack.Remove(viewCamera);
            }
        }
    }
}
