using System;
using System.Collections.Generic;
using TenTides.Core;
using TenTides.Core.Character;
using TenTides.Core.Movement;
using TenTides.Net;
using UnityEngine;

namespace TenTides.Character
{
    /// <summary>
    /// Hoạt ảnh thủ tục + ragdoll cho lính (port trực tiếp từ apps/client/src/game/Character.tsx),
    /// dùng lõi toán TenTides.Core.Character (Gait, Locomotion, Ragdoll, MotionFx.GroundProbe).
    /// Mọi tính toán chạy ở toạ độ web (mặt nhìn +Z, trái +X, trên +Y) rồi đổi sang Unity (Ux = -x).
    /// Không cấp phát bộ nhớ trên mỗi khung hình trong LateUpdate/Step.
    /// </summary>
    [RequireComponent(typeof(SoldierRig))]
    public sealed partial class SoldierAnimator : MonoBehaviour, IRemoteSoldierAnimator
    {
        // Tỉ lệ cơ thể (khớp Character.tsx và scripts/assets/soldier_rig.py).
        public const float HIP_Y = 0.93f;
        public const float HIP_X = 0.095f;
        public const float THIGH = (float)Locomotion.THIGH; // 0.43
        public const float SHIN = (float)Locomotion.SHIN;   // 0.41
        public const float WAIST_Y = 1.0f;
        public const float SHOULDER_Y = 0.44f;
        public const float SHOULDER_X = 0.195f;
        public const float UPPER = 0.29f;
        public const float FORE = 0.26f;
        public const float NECK_Y = 0.55f;
        public const float ANKLE_Y = HIP_Y - THIGH - SHIN; // 0.09
        public const float LEG = THIGH + SHIN;             // 0.84

        private const float SIT_DROP = 0.74f;
        private const float CROUCH_DROP = 0.45f;
        private const float PRONE_TILT = 1.42f;
        private const float PRONE_BACK = 0.93f;
        private const float PRONE_LIFT = 0.04f; // web: 0.12, lính lơ lửng ~10 cm
        private const float SLIDE_DROP = 0.54f;
        private const float SLIDE_BACK = 0.5f;
        private const float BANK_PER_TURN = 0.09f;
        private const float BANK_MAX = 0.19f;
        /// <summary>Ngưỡng vận tốc đứng (m/s) để coi là đang trèo lên vật cản (kèm có mép vật phía trước).</summary>
        private const float VAULT_VY_MIN = 0.6f;
        /// <summary>Pha vượt kéo dài 0,5 s ở MovementStep (VAULT_TIME); hết ngưỡng này thì thả mép.</summary>
        private const float VAULT_HOLD_MAX = 0.62f;
        /// <summary>Cao độ mép tối thiểu / tối đa so với chân (m), đúng VAULT_MIN/VAULT_MAX của MovementStep.</summary>
        private const float VAULT_EDGE_MIN = 0.45f;
        private const float VAULT_EDGE_MAX = 1.35f;
        /// <summary>Tối đa số hộp collider mà ragdoll dò quanh xác (lấy 8 gần nhất).</summary>
        private const int RAG_COLLIDER_BUF = 32;
        private const float RAG_BOX_RADIUS = 3f;

        [Header("Grounding & Performance")]
        [SerializeField] private LayerMask groundMask = Physics.DefaultRaycastLayers;
        [SerializeField] private bool enableGroundIK = true;

        [Header("Weapons (Assets/Models/Guns)")]
        [SerializeField] private TenTides.Weapons.WeaponDatabase weaponDatabase; // một nguồn súng chung với góc nhìn thứ nhất

        private struct FootState
        {
            public double x, z, lift, toe;
            public float thigh, knee, foot, splay;
            /// <summary>Đang ở pha chạm đất khung này / khung trước. strike = vừa chạm đất (gót chạm).</summary>
            public bool stance, strike;
        }

        private SoldierRig _rig;
        private SoldierGear _gear; // VIS-SOLDIER: trang bị chiến thuật
        private RemoteSoldierMotion _motion = new RemoteSoldierMotion { Speed = -1f, Hp = -1f, Reload = -1f };

        // Trạng thái dùng lại, không cấp phát mỗi khung hình.
        private readonly FootPath _fp = new FootPath();
        private readonly TurnState _turn = Gait.NewTurnState(0);
        private readonly TurnOut _turnOut = new TurnOut();
        private readonly Spring _hit = new Spring();
        private readonly Spring _hitZ = new Spring();
        // Đầu giật riêng (B-MOV-1): trúng đầu thì đầu giật mạnh hơn thân.
        private readonly Spring _hitH = new Spring();
        private readonly Spring _hitHZ = new Spring();
        private readonly GroundPlane _ragGround = new GroundPlane();
        private readonly double[] _ragPts = new double[Ragdoll.POINTS * 3];
        private readonly RaycastHit[] _rayHits = new RaycastHit[8];
        private readonly Dictionary<string, GameObject> _pooledGuns = new Dictionary<string, GameObject>(StringComparer.Ordinal);

        private FootState _ftL;
        private FootState _ftR;
        private RayCast _rayCastDelegate;
        private HeightAt _heightAtDelegate;
        private bool _initialized;

        // Trạng thái hoạt ảnh.
        private double _phase;
        private SoldierFootsteps _footsteps; // AUD-STEPS: tiếng bước chân (Character/SoldierFootsteps.cs)
        private SoldierFlashlight _flashlight;
        private ScopeGlint _glint; // B-GUN-6: chớp kính ống địch (Character/ScopeGlint.cs)
        private float _amount;
        private float _spdS;
        private float _sit;
        private float _slide;
        private float _swim;
        private TenTides.Core.Combat.WaterBodyState _water;
        private float _lie;
        private float _climb;
        private float _crouch;
        private float _prone;
        private float _aim;
        private float _run;
        private float _pitch;
        private float _kick;
        private float _wall;
        private float _lean;
        private int _fireN = -1;
        private int _actN = -1;
        private string _act = "";
        private float _actT = 99f;
        private float _climbPhase;
        private float _proneLin;
        private float _crouchLin;
        private float _dive;
        private float _air;
        private bool _wasAir;
        private int _jumpN = -1;
        private float _jumpT = 99f;
        private float _landT = 99f;
        private float _landAmt;
        private float _fallV;
        private float _yaw;
        private float _yawRate;
        private float _bank;
        private float _ikW;
        private float _ikL;
        private float _ikR;
        private float _pitchL;
        private float _pitchR;
        private float _rollL;
        private float _rollR;
        private float _px;
        private float _pz;
        private bool _hasPos;
        private float _vx;
        private float _vz;
        private float _mAng;
        private float _spdPrev;
        private float _acc;
        private float _hipYaw;
        private float _hipY;
        private float _hp = -1f;
        private float _seed;
        private uint _rngState;
        private int _frames;
        private Ragdoll _rag;
        private double _ragGroundProbeAt;

        // Hướng trúng gần nhất (B-MOV-1, B-MOV-2a): do RemotePlayers báo từ tia `shot` / tâm nổ `boom`, hết hiệu lực sau HitReact.Window.
        private bool _pend;
        private bool _pendBlast;
        private bool _pendHead;
        private double _pendDx, _pendDy, _pendDz;
        private double _pendKick;
        private double _pendK;
        private float _pendAge;

        // Ragdoll va hộp (B-MOV-2b): bộ đệm dùng lại, chỉ cấp phát một lần khi có xác đầu tiên.
        private Collider[] _colBuf;
        private RagdollBox[] _boxPool;
        private float[] _boxDist;
        private int[] _boxPick;
        private readonly List<RagdollBox> _boxSel = new List<RagdollBox>(Ragdoll.MAX_BOXES);

        // Mép vật đang vượt (B-MOV-5).
        private bool _vaulting;
        private float _vaultT;
        private float _vaultW;
        private float _vaultCool;
        private Vector3 _vaultEdge;
        private Vector3 _vaultRight;
        private readonly Quaternion[] _vaultSaved = new Quaternion[6];

        // Bộ nhớ đệm dò đất (cùng chân đứng yên thì không bắn lại tia).
        private bool _probeValid;
        private double _probeAt;
        private double _pKx, _pKy, _pKz, _pKlx, _pKlz, _pKrx, _pKrz;
        private double _pHc, _pHl, _pHr;
        private V3 _pNL, _pNR;

        // Bộ đệm vũ khí đang cầm.
        private string _activeWeaponId = "";
        private WeaponSpec _activeWeaponSpec;
        private GameObject _activeGunGo;
        private bool _hasGunSpec;

        public SoldierRig Rig
        {
            get
            {
                EnsureInitialized();
                return _rig;
            }
        }

        public bool IsRagdollActive => _rag != null;
        public bool IsRagdollSleeping => _rag != null && _rag.Sleeping;
        public Ragdoll CurrentRagdoll => _rag;
        public float SmoothedSpeed => _spdS;
        public float GroundIkWeight => _ikW;
        /// <summary>Lò xo giật thân: dương = ngửa ra sau (bị bắn từ trước). Dùng cho kiểm thử, gỡ lỗi.</summary>
        public double HitSpringX => _hit.X;
        /// <summary>Lò xo nghiêng thân: dương = nghiêng sang phải (bị bắn từ bên trái).</summary>
        public double HitSpringZ => _hitZ.X;
        public double HitSpringZVelocity => _hitZ.V;
        public double HitSpringXVelocity => _hit.V;
        /// <summary>Lò xo giật đầu (trúng đầu thì lớn hơn thân nhiều).</summary>
        public double HeadSpringX => _hitH.X;
        public double HeadSpringXVelocity => _hitH.V;
        /// <summary>Đang giữ mép vật (pha vượt) và mức trộn IK tay 0–1.</summary>
        public bool IsVaulting => _vaulting;
        public float VaultWeight => _vaultW;
        public Vector3 VaultEdgeWorld => _vaultEdge;

        private void Awake()
        {
            EnsureInitialized();
        }

        private void OnDisable()
        {
            ReleaseRagdoll();
        }

        private void OnDestroy()
        {
            ReleaseRagdoll();
        }

        private void LateUpdate()
        {
            Step(Time.deltaTime, Time.realtimeSinceStartupAsDouble);
        }

        public void ApplyMotion(in RemoteSoldierMotion motion)
        {
            _motion = motion;
        }

        /// <summary>
        /// Báo một phát đạn bay tới lính này (toạ độ web). dir là hướng đạn bay (không cần chuẩn hoá), end là điểm cuối tia
        /// (server đã tính). Khi HP giảm trong HitReact.Window giây, thân giật theo hướng đó; chết thì xác bị đẩy theo hướng đó.
        /// </summary>
        public void NotifyShot(double dirX, double dirY, double dirZ, double endX, double endY, double endZ)
        {
            EnsureInitialized();
            if (_pend && _pendBlast && _pendAge <= HitReact.Window) return;
            double len = JsMath.Hypot(dirX, dirY, dirZ);
            if (len < 1e-9) return;
            _pend = true;
            _pendBlast = false;
            _pendDx = dirX / len;
            _pendDy = dirY / len;
            _pendDz = dirZ / len;
            _pendKick = HitReact.BulletKick;
            _pendK = 1.0;
            _pendAge = 0f;
            // Trúng đầu: điểm cuối tia trong 0,22 m quanh tâm đầu.
            _pendHead = false;
            _pendTwist = HitTwist(_pendDx, _pendDz, endX, endZ);
            if (_rig != null && _rig.Head != null)
            {
                Vector3 headC = _rig.Head.TransformPoint(new Vector3(0f, 0.12f, 0f));
                double ex = -headC.x - endX, ey = headC.y - endY, ez = headC.z - endZ;
                _pendHead = ex * ex + ey * ey + ez * ez < 0.22 * 0.22;
            }
            SecondaryOnShot(dirX, dirZ, endY);
        }

        /// <summary>
        /// Báo một vụ nổ (frag, mìn, đạn pháo) tại tâm (toạ độ web). Lính trong HitReact.BlastRange bị đẩy ra xa tâm.
        /// Trả về khoảng cách tới tâm (m), âm nếu ngoài tầm (không đổi gì).
        /// </summary>
        public double NotifyBlast(double cx, double cy, double cz)
        {
            EnsureInitialized();
            Vector3 p = transform.position;
            double dx = -p.x - cx, dz = p.z - cz;
            double dist = JsMath.Hypot(dx, p.y + 0.9 - cy, dz);
            if (dist >= HitReact.BlastRange) return -1.0;
            double h = Math.Sqrt(dx * dx + dz * dz);
            if (h < 1e-3)
            {
                // Ngay trên tâm nổ: văng theo hướng mặt cho khỏi trùng một điểm.
                Vector3 f = transform.forward;
                dx = -f.x;
                dz = f.z;
                h = Math.Sqrt(dx * dx + dz * dz);
                if (h < 1e-6) { dx = 1; dz = 0; h = 1; }
            }
            _pend = true;
            _pendBlast = true;
            _pendHead = false;
            _pendLeg = false;
            _pendDx = dx / h;
            _pendDy = 0.55;
            _pendDz = dz / h;
            _pendKick = HitReact.BlastKickSpeed(dist);
            _pendK = HitReact.BlastK(dist);
            _pendAge = 0f;
            return dist;
        }

        public void ResetAnimatorState()
        {
            EnsureInitialized();
            ReleaseRagdoll();
            _rig.ResetToRestPose();
            _phase = 0;
            _amount = 0;
            _spdS = 0;
            _sit = 0;
            _slide = 0;
            _swim = 0;
            _water = default;
            _lie = 0;
            _climb = 0;
            _crouch = 0;
            _prone = 0;
            _aim = 0;
            _run = 0;
            _pitch = 0;
            _kick = 0;
            _wall = 0;
            _lean = 0;
            _fireN = -1;
            _actN = -1;
            _act = "";
            _actT = 99f;
            _climbPhase = 0;
            _proneLin = 0;
            _crouchLin = 0;
            _dive = 0;
            _air = 0;
            _wasAir = false;
            _jumpN = -1;
            _jumpT = 99f;
            _landT = 99f;
            _landAmt = 0;
            _fallV = 0;
            _yaw = 0;
            _yawRate = 0;
            _bank = 0;
            _ikW = 0;
            _ikL = 0;
            _ikR = 0;
            _pitchL = 0;
            _pitchR = 0;
            _rollL = 0;
            _rollR = 0;
            _hasPos = false;
            _vx = 0;
            _vz = 0;
            _mAng = 0;
            _spdPrev = 0;
            _acc = 0;
            _hipYaw = 0;
            _hipY = 0;
            _hp = -1f;
            _frames = 0;
            _hit.X = 0;
            _hit.V = 0;
            _hitZ.X = 0;
            _hitZ.V = 0;
            _hitH.X = 0;
            _hitH.V = 0;
            _hitHZ.X = 0;
            _hitHZ.V = 0;
            _hitY.X = 0;
            _hitY.V = 0;
            ActionsReset();
            _pend = false;
            _pendAge = 99f;
            _vaulting = false;
            _vaultT = 0f;
            _vaultW = 0f;
            _vaultCool = 0f;
            _probeValid = false;
            _ftL.stance = _ftL.strike = false;
            _ftR.stance = _ftR.strike = false;
            _turn.T = -1;
            SecondaryReset();
            GaitReset();
            WoundsReset();
            HideActiveGun();
        }

        /// <summary>
        /// Đặt lớp dò đất và bật/tắt IK chân. IK chạy ở mọi khoảng cách (quyết định chủ dự án): tham số cameraCull chỉ còn để
        /// tương thích mã gọi cũ và bị bỏ qua.
        /// </summary>
        public void SetGroundProbeSettings(LayerMask mask, bool ikEnabled, bool cameraCull = false)
        {
            groundMask = mask;
            enableGroundIK = ikEnabled;
            _probeValid = false;
        }

        public void EnsureInitialized()
        {
            if (_initialized) return;
            _rig = GetComponent<SoldierRig>();
            if (_rig == null)
            {
                _rig = gameObject.AddComponent<SoldierRig>();
            }
            _rig.EnsureBound();
            _gear = SoldierGear.Attach(gameObject, _rig); // VIS-SOLDIER

            int id = GetInstanceID();
            uint h = (uint)id * 2654435761u;
            if (h == 0) h = 123456789u;
            _rngState = h;
            _seed = (h & 0xFFFFu) / 655.36f;
            SecondaryInit(h);

            _rayCastDelegate = PerformPhysicsRayCast;
            _heightAtDelegate = SampleTerrainHeightAt;
            _initialized = true;
        }

        /// <summary>
        /// Bước mô phỏng 1 khung hình (dt giây, thời gian hiện tại nowSeconds).
        /// </summary>
        public void Step(float rawDt, double nowSeconds)
        {
            EnsureInitialized();
            if (!_rig.AllBonesValid) return;
            if (_gear != null) _gear.Sync(_motion.Team, _motion.Weapon); // VIS-SOLDIER

            float span = rawDt > 0f ? rawDt : 1f / 60f;
            float dt = Mathf.Min(rawDt > 0f ? rawDt : 1f / 60f, 0.05f);
            _frames++;
            if (_pend) _pendAge += dt;

            // Xác thì theo hông (điểm ragdoll ở toạ độ web); người sống theo chân.
            Vector3 wet = _rag != null
                ? new Vector3(-(float)_rag.P[Ragdoll.PELVIS * 3], (float)_rag.P[Ragdoll.PELVIS * 3 + 1] - 0.2f, (float)_rag.P[Ragdoll.PELVIS * 3 + 2])
                : transform.position;
            SoldierFootFx.TrackWater(ref _water, wet, span, _motion.Swimming, nowSeconds);

            // 1. Chết -> Ragdoll (Verlet 13 điểm từ Core.Character.Ragdoll).
            if (_motion.Dead)
            {
                if (_rag == null)
                {
                    bool instant = _motion.InstantRagdoll || _frames < 3;
                    bool blast = _pend && _pendBlast && _pendAge <= HitReact.Window;
                    CaptureDeathPose();
                    _rag = StartRagdoll(_vx, _vz, instant);
                    _dieT = !instant && !blast && !_rag.Sleeping ? 0f : DEATH_BLEND;
                    _ragGroundProbeAt = nowSeconds;
                }

                if (!_rag.Sleeping)
                {
                    if (nowSeconds - _ragGroundProbeAt > 0.25)
                    {
                        _ragGroundProbeAt = nowSeconds;
                        ProbeGroundAt(_rag.P[Ragdoll.PELVIS * 3], _rag.Ground.Y, _rag.P[Ragdoll.PELVIS * 3 + 2], _rag.Ground);
                        GatherRagdollBoxes(_rag);
                    }
                    Ragdoll.Step(_rag, Math.Min(span, 1.0 / 20.0));
                }

                PoseRagdoll(_rag);
                bool blending = BlendDeathPose(span);
                GaitReset();
                PoseHands(HandPose.Relaxed, HandPose.Relaxed);
                if (!blending) ActionsReset();
                HoldDeathGun();
                return;
            }
            else if (_rag != null)
            {
                ReleaseRagdoll();
                _hasPos = false;
                _rig.ResetToRestPose();
            }

            WoundsPrepare(dt); // SoldierAnimator.Wounds.cs

            // 2. Hành động một lần, bắn, trúng đạn.
            float yawNow = -transform.eulerAngles.y * Mathf.Deg2Rad;
            if (_motion.ActN != _actN)
            {
                if (_actN != -1)
                {
                    _act = _motion.Act ?? "";
                    _actT = 0f;
                }
                _actN = _motion.ActN;
            }

            if (_motion.Firing != _fireN)
            {
                if (_fireN != -1)
                {
                    _kick = 1f;
                }
                _fireN = _motion.Firing;
            }
            _kick *= Mathf.Exp(-dt * 16f);

            if (_motion.Hp >= 0f)
            {
                if (_hp >= 0f && _motion.Hp < _hp && _motion.Hp > 0f)
                {
                    float k = (0.5f + Mathf.Min(1f, (_hp - _motion.Hp) / 40f)) * HIT_AMP;
                    if (_pend && _pendAge <= HitReact.Window)
                    {
                        // Có hướng đạn (hoặc tâm nổ): giật theo hướng đó, trúng đầu thì đầu giật mạnh hơn (B-MOV-1).
                        HitReact.Springs(_pendDx, _pendDz, yawNow, k * _pendK, _pendHead,
                            out double pitchV, out double rollV, out double headPitchV, out double headRollV);
                        _hit.V += pitchV;
                        _hitZ.V += rollV;
                        _hitH.V += headPitchV;
                        _hitHZ.V += headRollV;
                        if (!_pendBlast) _hitY.V += HIT_TWIST * _pendTwist * k;
                        StartFlinch(_pendDx, _pendDz, yawNow, _pendHead, _pendLeg && !_pendBlast);
                        if (_pendLeg)
                        {
                            _sec.Stagger(rollV, k * 0.7);
                            LimpOnLegHit(rollV, k);
                        }
                        _pend = false;
                    }
                    else
                    {
                        // Không biết hướng (ngã, lửa, nguồn không phát `shot`): giật ra sau, nghiêng ngẫu nhiên như web.
                        _hit.V += 5.0 * k;
                        StartFlinch(-Math.Sin(yawNow), -Math.Cos(yawNow), yawNow, false, false); // không rõ hướng: giật ra sau
                        _hitZ.V += (NextRand01() < 0.5f ? -4.0 : 4.0) * k;
                    }
                }
                _hp = _motion.Hp;
            }
            Gait.SpringStep(_hit, dt);
            Gait.SpringStep(_hitZ, dt);
            Gait.SpringStep(_hitH, dt);
            Gait.SpringStep(_hitHZ, dt);
            Gait.SpringStep(_hitY, dt);
            StepFlinch(dt);
            _actT += dt;

            float Ease(float k) => Mathf.Min(1f, dt * k);

            // 3. Chuyển tư thế mượt (ngồi, nằm, trượt, bơi, leo, ngắm, chạy, nghiêng).
            int sanitizedGait = MoveProtocol.SanitizeGait(_motion.Gait, _motion.Prone);
            int gaitKind = sanitizedGait & MoveProtocol.GAIT_KIND;
            bool sliding = _motion.Sliding || gaitKind == MoveProtocol.GAIT_SLIDE;
            bool diving = _motion.Diving || gaitKind == MoveProtocol.GAIT_DIVE;
            bool airborne = _motion.Airborne || (sanitizedGait & MoveProtocol.GAIT_AIR) != 0;

            _climb += ((_motion.Climbing ? 1f : 0f) - _climb) * Ease(8f);
            if (_motion.Climbing && _motion.Moving) _climbPhase += dt * 9f;

            bool proning = _motion.Prone && !_motion.Swimming && !_motion.Climbing && !_motion.Sitting && !sliding;
            _proneLin = (float)Locomotion.Approach(_proneLin, proning ? 1.0 : 0.0, dt / (diving ? 0.2 : 0.55));
            _prone = (float)Locomotion.Smooth01(_proneLin);
            float prone = _prone;

            bool crouching = _motion.Crouching && !proning && !_motion.Swimming && !_motion.Climbing && !_motion.Sitting && !sliding;
            _crouchLin = (float)Locomotion.Approach(_crouchLin, crouching ? 1.0 : 0.0, dt / 0.28);
            _crouch = (float)Locomotion.Smooth01(_crouchLin);
            float crouch = _crouch;

            _dive += ((diving ? 1f : 0f) - _dive) * Ease(diving ? 14f : 4f);
            float mid = Mathf.Sin(Mathf.PI * _proneLin) * (1f - _dive);

            _amount += ((_motion.Moving ? 1f : 0f) - _amount) * Ease(7f);
            _sit += ((_motion.Sitting && !_motion.Moving ? 1f : 0f) - _sit) * Ease(8f);
            _slide += ((sliding ? 1f : 0f) - _slide) * Ease(12f);
            _swim += ((_motion.Swimming ? 1f : 0f) - _swim) * Ease(5f);
            _aim += ((_motion.Aiming ? 1f : 0f) - _aim) * Ease(12f);
            _run += (((_motion.Running || sliding) && _motion.Moving && !_motion.Aiming && !crouching ? 1f : 0f) - _run) * Ease(8f);
            _pitch += (_motion.AimPitch - _pitch) * Ease(20f);
            _wall += (_motion.Wall - _wall) * Ease(10f);
            _lean += ((proning || _motion.Swimming || _motion.Climbing || _motion.Sitting || sliding ? 0f : _motion.Lean) - _lean) * Ease(10f);
            _lie += ((_motion.Swimming ? (_motion.Moving ? 1.3f : 0.12f) : 0f) - _lie) * Ease(4f);

            // 4. Nhảy, rơi, tiếp đất.
            bool airNow = airborne && !_motion.Swimming && !_motion.Climbing && !diving && !proning;
            if (_motion.Jumps != _jumpN)
            {
                if (_jumpN != -1) _jumpT = 0f;
                _jumpN = _motion.Jumps;
            }
            if (airNow)
            {
                _fallV = _motion.Vy;
            }
            else if (_wasAir)
            {
                float k = (float)Locomotion.LandImpact(-_fallV);
                if (k > 0.04f)
                {
                    _landAmt = k;
                    _landT = 0f;
                    if (!_motion.Self)
                    {
                        (_footsteps ??= SoldierFootsteps.For(gameObject)).Land(-_fallV, _motion.Team); // AUD-STEPS
                    }
                }
            }
            _wasAir = airNow;
            _jumpT += dt;
            _landT += dt;
            _air += ((airNow ? 1f : 0f) - _air) * Ease(airNow ? 9f : 22f);
            float air = _air * (1f - _swim) * (1f - _climb);
            JumpCurveResult jc = Locomotion.JumpCurve(_jumpT);
            float wind = (float)jc.Wind * (1f - prone);
            float ext = (float)jc.Ext * (1f - prone);
            float landSq = _landAmt * (float)Locomotion.LandCurve(_landT) * (1f - prone) * (1f - _slide) * (1f - _swim);
            float reachDown = Mathf.Clamp(-_motion.Vy / 9f, 0f, 1f);

            // 5. Quay người & nghiêng vào cua.
            Vector3 rootPosUnity = transform.position;
            float rootWx = -rootPosUnity.x;
            float rootWy = rootPosUnity.y;
            float rootWz = rootPosUnity.z;
            float yaw = -transform.eulerAngles.y * Mathf.Deg2Rad;
            if (dt > 0f)
            {
                float dYaw = Mathf.Atan2(Mathf.Sin(yaw - _yaw), Mathf.Cos(yaw - _yaw));
                _yawRate += (dYaw / dt - _yawRate) * Ease(8f);
            }
            _yaw = yaw;
            float speedHint = _motion.Speed >= 0f ? _motion.Speed : 8f;
            float sprintK = _run * Mathf.Clamp(speedHint / 6f, 0f, 1f) * (1f - air);
            _bank += (Mathf.Clamp(-_yawRate * BANK_PER_TURN, -BANK_MAX, BANK_MAX) * sprintK - _bank) * Ease(6f);

            // 6. Nhịp chân & vận tốc từ vị trí gốc (hoặc từ Speed truyền vào).
            if (_hasPos && span > 0f)
            {
                float vx = (rootWx - _px) / span;
                float vz = (rootWz - _pz) / span;
                if (vx * vx + vz * vz > 900f)
                {
                    vx = 0f;
                    vz = 0f;
                }
                float k = Mathf.Min(1f, span * 10f);
                _vx += (vx - _vx) * k;
                _vz += (vz - _vz) * k;
            }
            else
            {
                _turn.Feet = yaw;
            }
            _px = rootWx;
            _pz = rootWz;
            _hasPos = true;

            float measuredSpd = Mathf.Sqrt(_vx * _vx + _vz * _vz);
            float targetSpd = _motion.Swimming ? 0f : (_motion.Speed >= 0f ? _motion.Speed : measuredSpd);
            _spdS += (targetSpd - _spdS) * Ease(5f);
            float spd = _spdS;
            if (dt > 0f)
            {
                _acc += (Mathf.Clamp((spd - _spdPrev) / dt, -30f, 30f) - _acc) * Ease(6f);
            }
            _spdPrev = spd;

            float cosYaw = Mathf.Cos(yaw);
            float sinYaw = Mathf.Sin(yaw);
            float lx = _vx * cosYaw - _vz * sinYaw;
            float lz = _vx * sinYaw + _vz * cosYaw;
            if (lx * lx + lz * lz > 0.16f)
            {
                float want = (float)Gait.MoveAngle(lx, lz);
                _mAng += Mathf.Atan2(Mathf.Sin(want - _mAng), Mathf.Cos(want - _mAng)) * Ease(10f);
            }
            else
            {
                _mAng += Mathf.Atan2(Mathf.Sin(-_mAng), Mathf.Cos(-_mAng)) * Ease(2f);
            }

            GaitMode gm = proning ? GaitMode.Prone : crouching ? GaitMode.Crouch : GaitMode.Stand;
            bool upright = !proning && !_motion.Swimming && !_motion.Climbing && !_motion.Sitting && !sliding && !diving;
            float targetHipYaw = (upright && _amount > 0.1f) ? Mathf.Clamp((float)Gait.FoldAngle(_mAng) * 0.55f, -0.5f, 0.5f) : 0f;
            _hipYaw += (targetHipYaw - _hipYaw) * Ease(6f);
            float rel = _mAng - _hipYaw;
            float cosR = Mathf.Cos(rel);
            float sinR = Mathf.Sin(rel);
            float strideK = upright ? 1f - 0.35f * Mathf.Abs(sinR) : 1f;
            bool moving = _amount > 0.05f || _motion.Swimming;
            double rate = _motion.Swimming ? 7.0 : Gait.PhaseRate(spd, gm) / strideK;
            GaitPrepare(dt, spd, crouch, upright && !airNow && !airborne ? (1f - prone) * (1f - _slide) * (1f - _swim) * (1f - _climb) * (1f - _sit) * (1f - air) * (1f - _dive) * (1f - Mathf.Clamp01(landSq * 3f)) : 0f);
            // Chân theo mocap: pha đi theo quãng đường thật (một chu kỳ = _gaitCycle mét).
            if (_gaitK > 0f) rate += (2.0 * Math.PI * spd / _gaitCycle - rate) * _gaitK;
            if (moving && !(diving && _dive > 0.5f))
            {
                _phase += dt * rate * (upright ? LimpPhaseRate(Gait.Duty(spd, gm)) : 1.0);
            }
            if (!_motion.Self)
            {
                (_footsteps ??= SoldierFootsteps.For(gameObject)).Feed(_phase, spd, crouching, proning, (upright || proning) && !airNow && moving, _motion.Team, _lostLeg); // AUD-STEPS
            }

            Gait.UpdateTurn(_turn, yaw, !(upright && !airNow && _amount < 0.1f), dt, _turnOut);

            float swim = _swim;
            float climb = _climb;
            float sit = _sit * (1f - swim);
            float slide = _slide * (1f - swim);
            float amount = _amount * (1f - 0.45f * crouch);
            float go = Mathf.Min(1f, _amount);
            float runK = (float)Gait.RunBlend(spd) * go;
            float walkC = Mathf.Min(1f, _amount / 0.5f);
            float crawl = Mathf.Min(1f, _amount / 0.3f) * (1f - _dive);
            float gaitW = amount * (1f - crouch) * (1f - prone) * (1f - slide) * (1f - swim) * (1f - climb) * (1f - sit) * (1f - air);

            double dK = Gait.Duty(spd, gm);
            double shiftP = upright ? Math.PI * dK : 0.0;
            float sinP = (float)Math.Sin(_phase - shiftP);
            float cosP = (float)Math.Cos(_phase - shiftP);
            UpdateSecondary(dt, spd, lx, lz, runK, go, upright ? (1f - go) * (1f - crouch) * (1f - air) : 0f, _phase - shiftP);
            float runLean = (0.04f + Mathf.Clamp(0.014f * spd, 0f, 0.15f) + Mathf.Clamp(_acc * 0.012f, -0.08f, 0.1f)) * go * Mathf.Cos(_mAng);
            float pitchBody = runLean * (1f - crouch) * (1f - air) + 0.1f * crouch * walkC + 0.08f * air + 0.12f * landSq + 0.1f * wind + (float)(_sec.StopPitch + _sec.StaggerPitch * 0.5) * (1f - air);

            double tb = nowSeconds + _seed;
            float breath = (float)(_sec.Breath * _sec.BreathAmp); // mệt thì thở nhanh và sâu hơn
            float shift = (float)Gait.WeightShift(tb) + (float)_sec.SwapShift * SWAP_SHIFT;
            float stanceK = upright ? (1f - go) * (1f - crouch) * (1f - air) : 0f;

            // 7. Quỹ đạo cổ chân & giải IK hai khúc chân.
            double len = upright ? Gait.ContactLen(spd, gm) * strideK * go : 0.0;
            double lift = upright ? Gait.LiftHeight(spd, gm) * go * Math.Min(1.0, spd / 0.6) : 0.0;
            double need = 0.0;
            double comp = 0.0;

            bool limp = _limp.Active && upright;
            ComputeFootTarget(1, limp ? len * _limp.LenScale(1) : len, dK, limp ? lift * _limp.LiftScale(1) : lift, runK, cosR, sinR, stanceK, shift, go, ref _ftL, ref need, ref comp);
            ComputeFootTarget(-1, limp ? len * _limp.LenScale(-1) : len, dK, limp ? lift * _limp.LiftScale(-1) : lift, runK, cosR, sinR, stanceK, shift, go, ref _ftR, ref need, ref comp);
            GaitTargets(dt, spd, _hipYaw + (float)_turnOut.Offset, limp, ref need, ref comp);
            WoundStance();
            LimpStep(dt, upright, go);

            double targetHipY = (Math.Min(0.0, Math.Max(-0.12, need) + CROUCH_DROP * crouch) - comp * (1.0 - crouch) - 0.022 * stanceK - (_sec.StopDrop + _sec.StrikeDip * (1.0 - crouch) + _sec.StaggerDrop + _limp.Drop(_limpW))) * (upright ? 1.0 : 0.0);
            _hipY += ((float)targetHipY - _hipY) * Ease(18f);
            float dip = (upright ? _flinchDip : 0f) + DRAG_DROP * _dragW; // trúng chân: khuỵu gối; kéo người: chùng gối
            double hipH = HIP_Y + _hipY - dip - CROUCH_DROP * crouch;
            double cpb = Math.Cos(pitchBody);
            double spb = Math.Sin(pitchBody);

            SolveFootAngles(1, hipH, cpb, spb, pitchBody, ref _ftL);
            SolveFootAngles(-1, hipH, cpb, spb, pitchBody, ref _ftR);

            float hipYawAll = _hipYaw + (float)_turnOut.Offset;

            // 8. GroundProbe IK: dò mặt đất dưới hai chân, hạ hông & nghiêng bàn chân theo dốc.
            float ikTarget = 0f;
            // IK chân chạy ở mọi khoảng cách (quyết định chủ dự án). Giữ hiệu năng bằng cách không bắn lại tia khi chân
            // đứng nguyên chỗ (xem ProbeFeet), không phải bằng cách bỏ IK.
            if (enableGroundIK && !airborne && air < 0.05f && prone < 0.05f && slide < 0.05f && swim < 0.05f && climb < 0.05f && sit < 0.05f && !diving)
            {
                double totalYaw = yaw + hipYawAll;
                double cyh = Math.Cos(totalYaw);
                double syh = Math.Sin(totalYaw);
                double lxW = _ftL.x * cyh + _ftL.z * syh + rootWx;
                double lzW = -_ftL.x * syh + _ftL.z * cyh + rootWz;
                double rxW = _ftR.x * cyh + _ftR.z * syh + rootWx;
                double rzW = -_ftR.x * syh + _ftR.z * cyh + rootWz;

                ProbeFeet(nowSeconds, rootWx, rootWy, rootWz, lxW, lzW, rxW, rzW, out double hc, out double hl, out double hr, out V3 nL, out V3 nR);
                if (!double.IsNaN(hc) && Math.Abs(hc - rootWy) < 0.3 && !double.IsNaN(hl) && !double.IsNaN(hr))
                {
                    ikTarget = 1f;
                    float k = Ease(16f);
                    _ikL += (Mathf.Clamp((float)(hl - rootWy), -0.4f, 0.4f) - _ikL) * k;
                    _ikR += (Mathf.Clamp((float)(hr - rootWy), -0.4f, 0.4f) - _ikR) * k;
                    float kp = Ease(12f);
                    _pitchL += (Mathf.Clamp((float)Math.Atan2(nL.X * sinYaw + nL.Z * cosYaw, nL.Y), -0.6f, 0.6f) - _pitchL) * kp;
                    _pitchR += (Mathf.Clamp((float)Math.Atan2(nR.X * sinYaw + nR.Z * cosYaw, nR.Y), -0.6f, 0.6f) - _pitchR) * kp;
                    _rollL += (Mathf.Clamp(-(float)Math.Atan2(nL.X * cosYaw - nL.Z * sinYaw, nL.Y), -0.5f, 0.5f) - _rollL) * kp;
                    _rollR += (Mathf.Clamp(-(float)Math.Atan2(nR.X * cosYaw - nR.Z * sinYaw, nR.Y), -0.5f, 0.5f) - _rollR) * kp;
                }
            }
            else
            {
                _probeValid = false;
            }
            // Chân đã mất không có bàn chân để đặt.
            if (_lostLeg == 1) _ikL = _pitchL = _rollL = 0f;
            else if (_lostLeg == -1) _ikR = _pitchR = _rollR = 0f;
            _ikW += (ikTarget - _ikW) * Ease(8f);
            if (ikTarget == 0f)
            {
                float k = Ease(6f);
                _ikL -= _ikL * k;
                _ikR -= _ikR * k;
            }
            float ikW = _ikW;
            float drop = Mathf.Clamp(Mathf.Min(0f, Mathf.Min(_ikL, _ikR)), -0.35f, 0f) * ikW;

            // 9. Áp dụng tư thế chân (đùi, gối, cổ chân).
            ApplyLeg(1, _rig.ThighL, _rig.ShinL, _rig.FootL, _ftL, crouch, amount, upright, air, ext, reachDown, wind, landSq, crawl, prone, mid, sit, slide, swim, climb, stanceK, ikW, _ikL, _pitchL, _rollL, drop);
            ApplyLeg(-1, _rig.ThighR, _rig.ShinR, _rig.FootR, _ftR, crouch, amount, upright, air, ext, reachDown, wind, landSq, crawl, prone, mid, sit, slide, swim, climb, stanceK, ikW, _ikR, _pitchR, _rollR, drop);

            _rig.Hips.localRotation = WebEulerXYZ(0f, hipYawAll + sinP * 0.08f * gaitW * Mathf.Abs(cosR) * (1f - _gaitK) + _gaitHipYaw + (float)_sec.HipTwist * gaitW, 0f);

            // Hạt dưới chân khi chạy: chỉ khi đứng thẳng, chạm đất thật, không bơi (B-MOV-4).
            if ((_ftL.strike || _ftR.strike) && upright && !airNow && !airborne && !_motion.Swimming && crouch < 0.3f && prone < 0.1f)
            {
                if (_ftL.strike && _lostLeg != 1) EmitFootFx(_rig.FootL, spd, nowSeconds);
                if (_ftR.strike && _lostLeg != -1) EmitFootFx(_rig.FootR, spd, nowSeconds);
            }

            // 10. Tay không súng / hành động một lần.
            float swing = sinP * (0.3f + 0.22f * runK) * go * (0.4f + 0.6f * Mathf.Abs(cosR)) * (1f - swim) * (1f - air);
            float stroke = swim * (_amount > 0.05f ? 1f : 0.35f);
            float climbPull = Mathf.Sin(_climbPhase);
            float elbowWalk = (0.2f + go * (0.15f + 1.45f * runK)) * (1f - sit) * (1f - swim) + 0.45f * sit + 0.15f * swim;
            float elbowSw = 0.4f * go * (0.5f + 0.5f * runK) * (1f - sit) * (1f - swim) * (1f - climb);
            float armLx = ((-swing * (1f - sit) - 0.75f * sit) * (1f - swim) + (-Mathf.PI + Mathf.Sin((float)_phase) * 1.6f) * stroke) * (1f - climb) + (-2.6f + climbPull * 0.45f) * climb;
            float armRx = ((swing * (1f - sit) - 0.75f * sit) * (1f - swim) + (-Mathf.PI - Mathf.Sin((float)_phase) * 1.6f) * stroke) * (1f - climb) + (-2.6f - climbPull * 0.45f) * climb;
            float elbowL = elbowWalk * (1f - climb) + 0.35f * climb + elbowSw * Mathf.Max(0f, sinP);
            float elbowR = elbowWalk * (1f - climb) + 0.35f * climb + elbowSw * Mathf.Max(0f, -sinP);
            float armLz = 0.1f * (1f - climb) + 0.35f * climb;
            float armRz = -0.1f * (1f - climb) - 0.35f * climb;

            armLx += 0.55f * wind - 1.1f * ext - 0.35f * air - 0.45f * landSq;
            armRx += 0.55f * wind - 1.1f * ext - 0.35f * air - 0.45f * landSq;
            armLz += 0.6f * air * (1f - ext);
            armRz -= 0.6f * air * (1f - ext);

            armLx = Mathf.Lerp(armLx, -0.55f, crouch * 0.8f);
            armRx = Mathf.Lerp(armRx, -0.35f, crouch * 0.8f);
            elbowL = Mathf.Lerp(elbowL, 0.9f, crouch * 0.8f);
            elbowR = Mathf.Lerp(elbowR, 0.8f, crouch * 0.8f);

            float reach = -Mathf.Sin((float)_phase) * 0.35f * crawl;
            armLx = Mathf.Lerp(armLx, Mathf.Lerp(-2.5f + reach, -2.95f, _dive), prone);
            armRx = Mathf.Lerp(armRx, Mathf.Lerp(-2.5f - reach, -2.95f, _dive), prone);
            elbowL = Mathf.Lerp(elbowL, Mathf.Lerp(1.2f, 0.25f, _dive), prone);
            elbowR = Mathf.Lerp(elbowR, Mathf.Lerp(1.2f, 0.25f, _dive), prone);

            armLx = Mathf.Lerp(armLx, -1.0f, slide);
            elbowL = Mathf.Lerp(elbowL, 0.5f, slide);
            armRx = Mathf.Lerp(armRx, 0.4f, slide);
            armRz = Mathf.Lerp(armRz, -0.55f, slide);
            elbowR = Mathf.Lerp(elbowR, 0.1f, slide);

            float dur = ActDuration(_act);
            float lunge = 0f;
            float twist = 0f;
            bool acting = false;
            if (_actT < dur)
            {
                float k = _actT / dur;
                float snap = k < 0.35f ? k / 0.35f : 1f - (k - 0.35f) / 0.65f;
                acting = _act != "shoot";
                switch (_act)
                {
                    case "swing":
                        armRx = -2.4f + 2.9f * Mathf.Min(1f, k * 2.2f);
                        elbowR = 0.5f * (1f - k);
                        twist = Mathf.Sin(k * Mathf.PI) * 0.5f;
                        break;
                    case "chop":
                        armRx = -3.1f + 3.5f * Mathf.Min(1f, Mathf.Max(0f, k - 0.2f) * 2f);
                        elbowR = 0.25f;
                        lunge = Mathf.Sin(k * Mathf.PI) * 0.2f;
                        break;
                    case "shoot":
                        armRx = -1.55f + snap * 0.35f;
                        elbowR = 0.1f;
                        break;
                    case "stab":
                        armRx = -1.5f + (1f - snap) * 0.3f;
                        elbowR = (1f - snap) * 0.9f;
                        lunge = snap * 0.45f;
                        break;
                    case "eat":
                        armRx = -0.75f + Mathf.Sin(_actT * 18f) * 0.08f;
                        elbowR = 2.15f;
                        break;
                }
            }

            // 11. Thân, eo, đầu.
            string gunId = _motion.Weapon ?? "";
            if (!string.IsNullOrEmpty(gunId) && (!_hasGunSpec || !string.Equals(_activeWeaponId, gunId, StringComparison.Ordinal)))
            {
                _activeWeaponSpec = WeaponMetrics.GetSpec(gunId);
                _hasGunSpec = true;
            }
            bool hasGunId = !string.IsNullOrEmpty(gunId);
            bool pistol = hasGunId && _activeWeaponSpec.IsPistol;
            bool shoulder = hasGunId && _activeWeaponSpec.IsShoulder;
            bool stabbing = _act == "stab" && _actT < dur;
            bool withGun = hasGunId && climb < 0.3f && swim < 0.3f && !stabbing;

            // Mathf.Max(a, b, c) là hàm params float[]: cấp phát mảng mỗi lính mỗi khung (wave M perf-gc2). Lồng hai lần gọi hai đối số, cùng kết quả.
            float aimW = withGun ? Mathf.Max(Mathf.Max(_aim, prone), shoulder ? 1f : 0f) : 0f;
            float idle = (1f - go) * (1f - crouch) * (1f - prone) * (1f - sit) * (1f - swim) * (1f - climb) * (1f - air) * (1f - slide) * (1f - 0.6f * aimW);

            float bob = _hipY - dip + breath * 0.004f - Mathf.Abs((float)_hit.X) * 0.05f;
            float low = bob * (1f - sit) - SIT_DROP * sit - CROUCH_DROP * crouch - SLIDE_DROP * slide - 0.3f * landSq * (1f - crouch) - 0.13f * wind - 0.17f * mid;
            // Bơi: gốc lính ở mặt nước − 1,3 m (khớp chân người chơi). Đứng bơi thì chìm thêm để chỉ đầu và vai nhô (mắt ở EyeHeightSwim ≈ 1,45 m),
            // nằm bơi thì chìm nhẹ cho lưng sát mặt nước, không "đứng" trên mặt nước.
            float swimDrop = SwimDrop(swim, _lie);
            float bodyY = low * (1f - swim) * (1f - prone) + 0.95f * Mathf.Sin(_lie) + Mathf.Sin((float)_phase * 0.5f) * 0.04f * swim + PRONE_LIFT * prone + drop - swimDrop + _gaitBob;
            float bodyRx = (pitchBody * (1f - slide) - SLIDE_BACK * slide) * (1f - swim) * (1f - climb) * (1f - prone) + _lie + 0.32f * climb + lunge * 0.4f + PRONE_TILT * prone;
            float bodyZ = lunge * 0.5f - 0.2f * climb - PRONE_BACK * prone - (float)_hit.X * 0.05f + 0.08f * _vaultW;
            float bodyX = -_lean * (float)Locomotion.LEAN_HIP + cosP * 0.022f * gaitW + shift * 0.032f * idle - (float)_hitZ.X * 0.06f - _gaitSway;
            float dizzyOff = _motion.Dizzy > 0f ? Mathf.Sin((float)(nowSeconds * (1000.0 / 260.0))) * 0.12f : 0f;
            float bodyRz = cosP * 0.045f * gaitW * (1f - _gaitK) + _gaitRoll + shift * 0.035f * idle + _bank - sinP * 0.07f * crawl * prone * (1f - _dive) + dizzyOff;

            WoundBody(ref bodyX, ref bodyY, ref bodyRz, (1f - prone) * (1f - swim) * (1f - climb) * (1f - sit) * (1f - slide));

            _rig.Body.localPosition = new Vector3(-bodyX, bodyY, bodyZ);
            _rig.Body.localRotation = WebEulerXYZ(bodyRx, twist, bodyRz);
            GaitLegs(dt, crouch, ikW);
            WoundStump(go);

            // Hông không để đế giày lún dưới đất: đo đế thấp nhất sau khi đặt tư thế chân, nâng thân đúng phần lún
            // (tư thế ngồi xổm cố định góc đùi/gối nên không tự theo IK).
            float sink = Mathf.Max(0f, Mathf.Max(_lostLeg == 1 ? 0f : (float)rootWy + _ikL * ikW - SoleLowY(_rig.FootL), _lostLeg == -1 ? 0f : (float)rootWy + _ikR * ikW - SoleLowY(_rig.FootR))) * (1f - swim); // dưới nước chân buông tự do, không có "đất" để đỡ thân
            if (sink > 0f)
            {
                _rig.Body.localPosition += new Vector3(0f, sink, 0f);
            }

            bool longGun = withGun && !pistol && !shoulder && !string.Equals(gunId, "minigun", StringComparison.Ordinal);
            UpdateActions(dt, span, withGun ? gunId : "");
            // Mất tay hay đang kéo người thì không cầm súng dài.
            if (withGun && !pistol && (_lostArm != 0 || _motion.Dragging))
            {
                withGun = false;
                longGun = false;
                aimW = 0f;
            }

            if (withGun && _dragW > 0f) aimW = Mathf.Lerp(aimW, 1f, _dragW); // vừa kéo vừa chĩa súng lục ra trước

            float look = Mathf.Clamp(_pitch, -1.2f, 1.2f);
            float pitch = look + PRONE_TILT * prone;

            float torsoRx = crouch * (0.14f + 0.26f * walkC) * (1f - aimW * 0.5f) - 0.12f * sit - look * 0.25f * aimW - 0.3f * prone + 0.25f * landSq + 0.15f * wind + 0.2f * slide - breath * 0.02f * (1f - go) - (float)_hit.X * 0.4f + 0.55f * _vaultW + (float)_sec.ChestPitch + _throwPitch + _flinchTorso.x;
            // Súng dài: đứng nghiêng vai (vai trái ra trước) để tay đỡ với tới ốp lót và báng không đâm vào giáp ngực.
            float blade = longGun ? -Mathf.Lerp(Mathf.Lerp(BLADE, BLADE_RUN, _run), BLADE_AIM, aimW) : withGun && !pistol ? -0.22f * aimW - 0.1f * (1f - aimW) : 0f;
            float torsoRy = blade * (longGun ? 1f - 0.6f * prone : 1f) * (1f - _throwW) + _throwYaw + (float)_hitY.X * HIT_TWIST_GAIN + twist * 0.3f - sinP * (0.1f + 0.08f * runK) * gaitW * (1f - 0.7f * aimW) * (1f - _gaitK) + _gaitChestYaw * (1f - 0.7f * aimW) + (float)Gait.IdleNoise(tb, 6.1) * 0.035f * idle + (float)_sec.ShoulderTwist * gaitW;
            float torsoRz = _gaitChestRoll + sinP * 0.03f * gaitW * (1f - _gaitK) - shift * 0.025f * idle + (float)_hitZ.X * 0.2f + _lean * (float)Locomotion.LEAN_TORSO - cosP * 0.036f * gaitW + sinP * 0.16f * crawl * prone + (float)_sec.StaggerRoll * 0.5f + (float)_limp.Roll(_limpW) + _flinchTorso.y;
            torsoRx += WoundTorsoPitch();
            _rig.Torso.localPosition = new Vector3(0f, WAIST_Y + (float)_sec.PouchY * (1f - 0.8f * aimW), (float)_sec.PouchZ * (1f - 0.8f * aimW)) - _rig.TorsoParentOffset;
            Quaternion torsoQ_w = WebEulerXYZ_W(torsoRx, torsoRy, torsoRz);
            _rig.Torso.localRotation = WebToUnityQuat(torsoQ_w);

            float headRx = -look * (0.55f + 0.25f * aimW) - torsoRx * 0.85f + (pistol ? 0.02f : 0.3f) * aimW - (PRONE_TILT - 0.4f) * prone + 0.35f * slide - (float)_hit.X * 0.3f - (float)_hitH.X * 0.5f + _flinchHead.x + (float)Gait.IdleNoise(tb + 1.3, 4.1) * 0.035f * idle + WoundHeadPitch();
            float headRy = -torsoRy * (longGun ? Mathf.Lerp(0.8f, 1f, aimW) : 0.8f) + (float)Gait.IdleNoise(tb + 3.7, 5.3) * 0.1f * idle + (float)_sec.HeadYaw;
            float headRz = (longGun ? HEAD_ROLL * aimW : withGun && !pistol ? 0.14f * aimW : 0f) - _lean * (float)Locomotion.LEAN_HEAD - _bank * 0.5f + (float)_hitHZ.X * 0.5f + _flinchHead.y;
            float cheek = longGun ? aimW : 0f; // má áp báng: đầu sang phải, thấp và nhô trước
            _rig.Head.localPosition = new Vector3(0.031f * cheek, NECK_Y - (pistol ? 0f : 0.045f) * aimW - 0.02f * cheek, 0.012f + (pistol ? 0.01f : 0.045f) * aimW + 0.032f * cheek) - _rig.HeadParentOffset;
            _rig.Head.localRotation = WebEulerXYZ(headRx, headRy, headRz);

            // 12. Vũ khí & IK hai tay cầm súng.
            UpdateWeaponVisual(withGun ? gunId : "");
            if (withGun)
            {
                Vector3 anchor = new Vector3(0f, WAIST_Y, 0f) + torsoQ_w * new Vector3(0f, SHOULDER_Y, 0f);
                float sightH = WeaponMetrics.AimLineHeight(_activeWeaponSpec, _motion.Sight);
                Vector3 eye = anchor + new Vector3(-0.035f, pistol ? 0.22f : 0.14f, pistol ? 0.11f : 0.17f);
                float runW = _run * (1f - aimW);

                Vector3 gunPos;
                float rx, ry, rz;
                Vector3 aimOff;
                if (pistol)
                {
                    gunPos = anchor + new Vector3(-0.06f, -0.24f, 0.3f);
                    rx = 0.55f - pitch * 0.5f;
                    ry = 0.05f;
                    rz = 0f;
                    aimOff = RotateX(new Vector3(0f, -sightH - 0.015f, 0.38f), -pitch) + eye;
                }
                else
                {
                    gunPos = anchor + new Vector3(Mathf.Lerp(-0.13f, -0.08f, runW), Mathf.Lerp(-0.22f, -0.18f, runW), Mathf.Lerp(0.24f, 0.18f, runW));
                    rx = Mathf.Lerp(0.22f - pitch * 0.55f, 0.45f, runW);
                    ry = Mathf.Lerp(0.14f, 0.75f, runW);
                    rz = Mathf.Lerp(0f, 0.25f, runW);
                    aimOff = RotateX(new Vector3(0f, -sightH - 0.008f, Mathf.Max(0.2f, _activeWeaponSpec.StockLength - 0.1f)), -pitch) + eye;
                }

                // Nòng quay về hướng ngắm sớm hơn thân súng dịch tới: ống ngắm (và chớp kính) chỉ đúng chỗ người chơi nhắm.
                float turn = 1f - (1f - aimW) * (1f - aimW) * (1f - aimW);
                Vector3 pocket = default;
                if (longGun)
                {
                    // Đế báng: tì vai phải trên mép giáp khi ngắm; kẹp ngoài giáp ngực khi cầm ngang người.
                    float carry = _run;
                    rx = Mathf.Lerp(0.3f - pitch * 0.55f, 0.45f, carry);
                    ry = Mathf.Lerp(0.55f, 0.65f, carry);
                    rz = Mathf.Lerp(0f, 0.25f, carry);
                    Vector3 ready = Vector3.Lerp(new Vector3(-0.21f, SHOULDER_Y - 0.05f, 0.18f), new Vector3(-0.23f, SHOULDER_Y - 0.09f, 0.17f), carry);
                    pocket = new Vector3(0f, WAIST_Y, 0f) + torsoQ_w * Vector3.Lerp(ready, new Vector3(-0.075f, SHOULDER_Y + 0.05f, 0.11f), aimW);
                }

                Quaternion gunQ = WebQuatSlerp(WebEulerXYZ_W(rx, ry, rz), WebEulerXYZ_W(-pitch, 0f, 0f), turn);
                gunPos = longGun ? pocket - gunQ * new Vector3(0f, 0.05f, -ButtLength) : Vector3.Lerp(gunPos, aimOff, aimW);

                if (_wall > 0.01f)
                {
                    Vector3 wallPos = anchor + (pistol ? new Vector3(-0.05f, -0.3f, 0.17f) : new Vector3(-0.1f, -0.1f, 0.12f));
                    gunPos = Vector3.Lerp(gunPos, wallPos, _wall);
                    Quaternion wallQ = pistol ? WebEulerXYZ_W(1.25f, 0.1f, 0f) : WebEulerXYZ_W(-1.15f, 0.3f, 0.35f);
                    gunQ = WebQuatSlerp(gunQ, wallQ, _wall);
                }

                float sway = gaitW * (1f - aimW) * (1f - _wall);
                if (sway > 0.001f)
                {
                    gunPos.x += sinP * (0.012f + 0.018f * runK) * sway;
                    gunPos.y += Mathf.Cos((float)(2.0 * (_phase - shiftP))) * (0.006f + 0.012f * runK) * sway;
                    gunQ = gunQ * WebAxisAngle(Vector3.up, sinP * (0.03f + 0.05f * runK) * sway);
                    gunQ = gunQ * WebAxisAngle(Vector3.forward, sinP * (0.03f + 0.04f * runK) * sway);
                }

                if (idle > 0.001f)
                {
                    gunQ = gunQ * WebAxisAngle(Vector3.right, breath * 0.012f * idle);
                }

                SecondaryGun(ref gunPos, ref gunQ, aimW);

                if (_kick > 0.001f)
                {
                    Vector3 gunFwd = gunQ * Vector3.forward;
                    gunPos += gunFwd * (-0.04f * _kick * (pistol ? 0.7f : 1f));
                    gunQ = gunQ * WebAxisAngle(Vector3.right, -(pistol ? 0.16f : 0.07f) * _kick);
                }

                float sw = _motion.Swap;
                if (sw > 0.001f)
                {
                    gunPos.y -= 0.28f * sw;
                    gunQ = gunQ * WebAxisAngle(Vector3.right, 0.9f * sw);
                }

                if (_reloadW > 0f)
                {
                    float cant = Mathf.Sin(Mathf.Min(1f, _reloadP / 0.9f) * Mathf.PI) * _reloadW;
                    gunQ = gunQ * WebAxisAngle(Vector3.forward, -0.45f * cant);
                }

                if (_throwW > 0f)
                {
                    // Ném: súng sang tay trái, chúc nòng trước bụng trái.
                    gunPos = Vector3.Lerp(gunPos, anchor + new Vector3(0.08f, -0.3f, 0.2f), _throwW);
                    gunQ = WebQuatSlerp(gunQ, WebEulerXYZ_W(0.7f, 0.3f, 0f), _throwW);
                }

                if (Mathf.Abs(_lean) > 0.001f)
                {
                    gunQ = WebAxisAngle(Vector3.forward, _lean * (float)Locomotion.LEAN_TORSO * 0.6f) * gunQ;
                }

                WoundGun(dt, ref gunPos, ref gunQ, pistol);

                if (_activeGunGo != null)
                {
                    _activeGunGo.transform.localPosition = new Vector3(-gunPos.x, gunPos.y, gunPos.z);
                    _activeGunGo.transform.localRotation = WebToUnityQuat(gunQ);
                }

                Quaternion invTorso = Quaternion.Inverse(torsoQ_w);
                Vector3 torsoPos = new Vector3(0f, WAIST_Y, 0f);
                Vector3 grip = invTorso * (gunPos - torsoPos);
                Vector3 supportWorld = gunPos + gunQ * WeaponMetrics.SupportOffset(_activeWeaponSpec, _motion.Atts);
                Vector3 support = invTorso * (supportWorld - torsoPos);

                Vector3 shR = new Vector3(-SHOULDER_X, SHOULDER_Y, 0f);
                Vector3 shL = new Vector3(SHOULDER_X, SHOULDER_Y, 0f);
                Vector3 gripDir = grip - shR;
                if (gripDir.sqrMagnitude > 1e-8f) grip -= gripDir.normalized * 0.065f;
                Vector3 supDir = support - shL;
                if (supDir.sqrMagnitude > 1e-8f) support -= supDir.normalized * 0.06f;

                Vector3 poleR = new Vector3(-0.8f, Mathf.Lerp(-1f, -0.35f, aimW * (pistol ? 0f : 1f)), -0.2f);
                Vector3 poleL = new Vector3(0.35f, -1f, -0.1f);
                if (!pistol)
                {
                    poleL.x += sinP * 0.3f * runW; // khuỷu lắc theo nhịp chạy, bàn tay vẫn bám súng
                }
                // Nằm thì +z của thân là hướng xuống đất: chống khuỷu xuống thay vì dang ngang.
                poleR = Vector3.Lerp(poleR, new Vector3(-0.3f, -0.3f, 1f), prone);
                poleL = Vector3.Lerp(poleL, new Vector3(0.3f, -0.3f, 1f), prone);
                if (_activeGunGo != null)
                {
                    shR = ShoulderWeb(_rig.UpperR);
                    shL = ShoulderWeb(_rig.UpperL);
                    if (!acting && _lostArm == 0 && _crutchW <= 0f && _dragW <= 0f && _tqW <= 0f) FitGunToHands(shL, shR);
                }

                _rig.HandR.localRotation = WebEulerXYZ(0.2f, 0f, -0.35f);
                if (!acting && _lostArm != -1)
                {
                    if (_activeGunGo != null) SolveTriggerArm(shR, poleR);
                    else SolveArm(_rig.UpperR, _rig.ForeR, shR, grip, poleR);
                }
                if (_lostArm == 1)
                {
                    // Mất tay trái: chỉ tay cò.
                }
                else if (_activeGunGo != null)
                {
                    SolveSupportArm(shL, poleL);
                }
                else
                {
                    SolveArm(_rig.UpperL, _rig.ForeL, shL, support, poleL);
                    _rig.HandL.localRotation = WebEulerXYZ(0.1f, 0.4f, pistol ? 0.6f : 0.9f);
                }

                if (slide > 0.5f)
                {
                    _rig.UpperL.localRotation = WebEulerXYZ(0.45f, 0f, 0.6f);
                    _rig.ForeL.localRotation = WebEulerXYZ(-0.15f, 0f, 0f);
                    _rig.HandL.localRotation = WebEulerXYZ(0.3f, 0f, 0f);
                }
            }

            if (!withGun || acting)
            {
                _rig.UpperR.localRotation = WebEulerXYZ(armRx, 0f, armRz);
                _rig.ForeR.localRotation = WebEulerXYZ(-elbowR, 0f, 0f);
                _rig.HandR.localRotation = Quaternion.identity;

                if (!withGun)
                {
                    _rig.UpperL.localRotation = WebEulerXYZ(armLx, 0f, armLz);
                    _rig.ForeL.localRotation = WebEulerXYZ(-elbowL, 0f, 0f);
                    _rig.HandL.localRotation = Quaternion.identity;
                }
            }

            ApplyHandActions(acting);

            // 13. Vượt vật cản: hai tay chống lên mép (B-MOV-5).
            UpdateVault(dt, airborne || _motion.Climbing || _motion.Swimming || proning || sliding || diving, withGun, torsoQ_w);
            SecondaryPost(withGun, acting);
            PoseHandsFor(withGun, acting, pistol);
            WoundArms(withGun);
            PoseDragged(withGun);
            if (!_motion.Self)
            {
                (_glint ??= ScopeGlint.For(gameObject)).Feed(in _motion, withGun ? _activeGunGo : null); // B-GUN-6: chớp kính ống địch
            }
            if (_flashlight != null || SoldierFlashlight.LampOnGait(_motion.Gait) || (_motion.Atts != null && _motion.Atts.Contains("flashlight")))
                (_flashlight ??= SoldierFlashlight.For(gameObject)).Feed(in _motion, withGun ? _activeGunGo : null); // W32 đèn gắn súng
        }

        /// <summary>
        /// Nhận biết pha vượt từ phía lính khác (mạng không gửi cờ vượt): đang đi, không trên không, đang lên (Vy &gt; ngưỡng) và
        /// phía trước có vật chắn ngang gối cùng mép trên cao 0,45–1,35 m (đúng khoảng của MovementStep.TryVault). Trong pha
        /// vượt, đích IK hai tay là mép vật; trọng số mượt vào/ra nên không giật.
        /// </summary>
        private void UpdateVault(float dt, bool blocked, bool withGun, Quaternion torsoQ_w)
        {
            if (_vaultCool > 0f) _vaultCool -= dt;
            if (!_vaulting)
            {
                if (_vaultCool <= 0f && !blocked && _motion.Moving && _motion.Vy > VAULT_VY_MIN && TryFindLedge(out _vaultEdge))
                {
                    _vaulting = true;
                    _vaultT = 0f;
                    _vaultRight = transform.right;
                }
            }
            else
            {
                _vaultT += dt;
                if (blocked || _vaultT > VAULT_HOLD_MAX || !_motion.Moving)
                {
                    _vaulting = false;
                    _vaultCool = 0.6f; // một lần trèo là một lần vượt: không tự bắt lại mép cũ khi còn đang đi lên
                }
            }

            // Hai tay chống từ lúc bắt đầu tới ~60% pha rồi thả; vào nhanh (14/s) ra chậm hơn một chút.
            float target = _vaulting && _vaultT < 0.5f ? 1f : 0f;
            _vaultW += (target - _vaultW) * Mathf.Min(1f, dt * (target > _vaultW ? 14f : 9f));
            if (_vaultW < 0.01f) return;

            Transform[] arm = _vaultArm;
            arm[0] = _rig.UpperL; arm[1] = _rig.ForeL; arm[2] = _rig.HandL;
            arm[3] = _rig.UpperR; arm[4] = _rig.ForeR; arm[5] = _rig.HandR;
            for (int i = 0; i < 6; i++) _vaultSaved[i] = arm[i].localRotation;

            Quaternion invTorso = Quaternion.Inverse(torsoQ_w);
            Vector3 torsoPos = new Vector3(0f, WAIST_Y, 0f);
            // Tay trái (web +X = Unity −phải), tay phải đối xứng, cách nhau 0,38 m dọc mép.
            Vector3 lEdge = _vaultEdge - _vaultRight * 0.19f;
            Vector3 rEdge = _vaultEdge + _vaultRight * 0.19f;
            Vector3 lTarget = VaultHandTarget(lEdge, invTorso, torsoPos);
            Vector3 rTarget = VaultHandTarget(rEdge, invTorso, torsoPos);
            // Tay chỉ với mép khi đủ gần (xem ReachWeight): xa hơn thì giữ tư thế cũ, giữa hai mức thì pha dần.
            float wl = _vaultW * ReachWeight(Vector3.Distance(_rig.UpperL.position, lEdge));
            float wr = _vaultW * ReachWeight(Vector3.Distance(_rig.UpperR.position, rEdge));
            SolveArm(_rig.UpperL, _rig.ForeL, new Vector3(SHOULDER_X, SHOULDER_Y, 0f), lTarget, new Vector3(0.9f, -0.5f, -0.4f));
            SolveArm(_rig.UpperR, _rig.ForeR, new Vector3(-SHOULDER_X, SHOULDER_Y, 0f), rTarget, new Vector3(-0.9f, -0.5f, -0.4f));
            // Bàn tay úp xuống mép: gập cổ tay nhẹ.
            _rig.HandL.localRotation = WebEulerXYZ(0.35f, 0f, 0f);
            _rig.HandR.localRotation = WebEulerXYZ(0.35f, 0f, 0f);

            float w = _vaultW;
            for (int i = 0; i < 6; i++)
            {
                float wi = i < 3 ? wl : wr;
                arm[i].localRotation = Quaternion.Slerp(_vaultSaved[i], arm[i].localRotation, wi);
            }
            // Súng khỏi lơ lửng: hạ về trước ngực khi hai tay rời súng.
            if (withGun && _activeGunGo != null)
            {
                Transform g = _activeGunGo.transform;
                g.localPosition = Vector3.Lerp(g.localPosition, new Vector3(0f, WAIST_Y + 0.15f, 0.14f), w);
                g.localRotation = Quaternion.Slerp(g.localRotation, Quaternion.Euler(75f, 0f, 0f), w * 0.8f);
            }
        }

        private readonly Transform[] _vaultArm = new Transform[6];

        /// <summary>
        /// 1 khi mép cách vai ≤ 0,8 m (cánh tay 0,55 m cộng thân chồm tới), giảm mượt về 0 ở 1,3 m: xa hơn nữa thì không với.
        /// </summary>
        private static float ReachWeight(float dist)
        {
            float t = Mathf.Clamp01((dist - 0.8f) / 0.5f);
            return 1f - t * t * (3f - 2f * t);
        }

        /// <summary>Điểm thế giới (Unity) → đích tay trong hệ eo của thân (toạ độ web) cho SolveArm.</summary>
        private Vector3 VaultHandTarget(Vector3 worldUnity, Quaternion invTorsoWeb, Vector3 torsoPosWeb)
        {
            Vector3 b = _rig.Body.InverseTransformPoint(worldUnity);
            Vector3 bodyWeb = new Vector3(-b.x, b.y, b.z);
            return invTorsoWeb * (bodyWeb - torsoPosWeb);
        }

        /// <summary>
        /// Tìm mép vật trước mặt: tia ngang ở độ cao gối chạm vật không phải địa hình trong 1,3 m, rồi tia xuống ngay sau mép
        /// gần cho mặt trên. Mép (điểm trên mặt, cách mép gần 0,1 m vào trong) trả về qua edge, toạ độ thế giới Unity.
        /// </summary>
        private bool TryFindLedge(out Vector3 edge)
        {
            edge = default;
            Vector3 root = transform.position;
            Vector3 fwd = transform.forward;
            Vector3 knee = root + new Vector3(0f, 0.55f, 0f);
            if (!NearestSolidHit(knee, fwd, 1.3f, out RaycastHit front)) return false;
            // Vật chắn nằm sau lưng hay quá thấp/cao thì thôi: dò mặt trên ngay sau mép gần.
            Vector3 above = root + fwd * (front.distance + 0.1f) + new Vector3(0f, VAULT_EDGE_MAX + 0.3f, 0f);
            if (!NearestSolidHit(above, Vector3.down, VAULT_EDGE_MAX + 0.3f, out RaycastHit top)) return false;
            float h = top.point.y - root.y;
            if (h < VAULT_EDGE_MIN || h > VAULT_EDGE_MAX) return false;
            edge = new Vector3(top.point.x, top.point.y + 0.015f, top.point.z);
            return true;
        }

        /// <summary>Va chạm gần nhất không phải địa hình, không thuộc chính lính này.</summary>
        private bool NearestSolidHit(Vector3 origin, Vector3 dir, float max, out RaycastHit best)
        {
            int n = Physics.RaycastNonAlloc(origin, dir, _rayHits, max, groundMask, QueryTriggerInteraction.Ignore);
            float bestD = float.PositiveInfinity;
            best = default;
            bool found = false;
            for (int i = 0; i < n; i++)
            {
                Collider c = _rayHits[i].collider;
                if (c == null || c is TerrainCollider || c.transform.IsChildOf(transform)) continue;
                if (_rayHits[i].distance < bestD)
                {
                    bestD = _rayHits[i].distance;
                    best = _rayHits[i];
                    found = true;
                }
            }
            return found;
        }

        private void ComputeFootTarget(
            int side,
            double len,
            double dK,
            double lift,
            float runK,
            float cosR,
            float sinR,
            float stanceK,
            float shift,
            float go,
            ref FootState ft,
            ref double need,
            ref double comp)
        {
            Gait.FootPathAt(_phase / (2.0 * Math.PI) + (side == 1 ? 0.0 : 0.5), len, dK, lift, runK, _fp);
            ft.z = _fp.Z * cosR;
            double x = side * HIP_X + _fp.Z * sinR;
            ft.x = side == 1 ? Math.Max(0.03, x) : Math.Min(-0.03, x);
            double turnLift = side == 1 ? Math.Max(0.0, _turnOut.Step) : Math.Max(0.0, -_turnOut.Step);
            ft.lift = _fp.Lift + turnLift * 0.09;
            ft.toe = _fp.Toe;

            if (stanceK > 0.001f)
            {
                ft.x += side * 0.04 * stanceK;
                ft.z += (side == 1 ? 0.07 : -0.05) * stanceK;
                double rest = (side == 1 ? Math.Max(0.0, -shift) : Math.Max(0.0, shift)) * stanceK;
                double heel = 0.28 * rest;
                ft.toe += heel;
                ft.lift += Gait.FootToe * Math.Sin(heel);
            }

            if (_fp.Stance && go > 0.01f)
            {
                if (_fp.K > 0.1 && _fp.K < 0.5)
                {
                    double reachSq = (LEG - 0.01) * (LEG - 0.01);
                    need = Math.Min(need, Math.Sqrt(Math.Max(0.0, reachSq - _fp.Z * _fp.Z)) - LEG);
                }
                comp = Math.Max(comp, Math.Sin(Math.PI * _fp.K) * 0.06 * runK);
            }

            // Vừa chuyển từ vung sang chạm đất: gót chạm, kích hạt dưới chân (B-MOV-4).
            bool st = _fp.Stance && go > 0.01f;
            ft.strike = st && !ft.stance;
            ft.stance = st;
        }

        /// <summary>Mức hạ thân khi bơi (m): đứng bơi (lie ≈ 0) hạ 0,3, nằm bơi (lie ≈ 1,3) hạ 0,1.</summary>
        public static float SwimDrop(float swim, float lie)
        {
            float lieK = Mathf.Clamp01(lie / 1.3f);
            return swim * (0.3f - 0.2f * lieK);
        }

        /// <summary>Điểm đế giày thấp nhất (gót, giữa, mũi), cùng hình học với đo trong SoldierAnimatorTests.</summary>
        private static float SoleLowY(Transform foot)
        {
            return Mathf.Min(
                foot.TransformPoint(new Vector3(0f, -0.085f, -0.05f)).y,
                Mathf.Min(foot.TransformPoint(new Vector3(0f, -0.085f, 0.04f)).y, foot.TransformPoint(new Vector3(0f, -0.085f, 0.15f)).y));
        }

        private static void SolveFootAngles(int side, double hipH, double cpb, double spb, float pitchBody, ref FootState ft)
        {
            double wy = ANKLE_Y + ft.lift - hipH;
            double by = wy * cpb + ft.z * spb;
            double bz = -wy * spb + ft.z * cpb;
            double dx = ft.x - side * HIP_X;
            ft.splay = (float)Math.Atan2(dx, -by);
            double ys = -JsMath.Hypot(dx, by);
            double rMax = LEG - 0.002;
            double toe = ft.toe;
            if (bz * bz + ys * ys > rMax * rMax && Math.Abs(bz) < rMax)
            {
                double ny = -Math.Sqrt(rMax * rMax - bz * bz);
                if (bz < 0.0)
                {
                    toe = Math.Max(toe, Math.Asin(Math.Min(0.9, (ny - ys) / 0.15)));
                }
                ys = ny;
            }
            ThighKnee ik = Locomotion.SolveLeg(bz, ys);
            ft.thigh = (float)ik.Thigh;
            ft.knee = (float)ik.Knee;
            ft.foot = -(ft.thigh + ft.knee) - pitchBody + (float)toe;
        }

        private void ApplyLeg(
            int side,
            Transform legT,
            Transform shinT,
            Transform footT,
            in FootState ft,
            float crouch,
            float amount,
            bool upright,
            float air,
            float ext,
            float reachDown,
            float wind,
            float landSq,
            float crawl,
            float prone,
            float mid,
            float sit,
            float slide,
            float swim,
            float climb,
            float stanceK,
            float ikW,
            float ikOffset,
            float footPitch,
            float footRoll,
            float drop)
        {
            double ph = _phase + (side == 1 ? 0.0 : Math.PI);
            float thigh = ft.thigh;
            float knee = ft.knee;

            float idleCrouch = 1f - Mathf.Min(1f, amount / 0.3f);
            thigh = Mathf.Lerp(thigh, side == 1 ? -1.3f : -0.4f, crouch * idleCrouch);
            knee = Mathf.Lerp(knee, side == 1 ? 2.05f : 1.95f, crouch * idleCrouch);

            float tuck = air * (1f - ext) * (1f - 0.55f * reachDown);
            thigh = Mathf.Lerp(thigh, side == 1 ? -0.75f : -0.3f, tuck);
            knee = Mathf.Lerp(knee, side == 1 ? 1.3f : 0.75f, tuck);
            thigh = Mathf.Lerp(thigh - 0.55f * wind, 0.12f, ext * 0.75f);
            knee = Mathf.Lerp(knee + 1.1f * wind, 0.05f, ext * 0.75f);
            thigh -= 0.9f * landSq * (1f - crouch);
            knee += 1.8f * landSq * (1f - crouch);

            float draw = Mathf.Max(0f, (float)Math.Sin(ph)) * crawl;
            thigh = Mathf.Lerp(thigh, Mathf.Lerp(-0.01f - draw * 0.15f, 0.22f, _dive), prone);
            knee = Mathf.Lerp(knee, Mathf.Lerp(0.04f + draw * 1.25f, 0.2f, _dive), prone);

            thigh -= 0.7f * mid;
            knee += 1.3f * mid;

            thigh = Mathf.Lerp(thigh, -1.42f, sit);
            knee = Mathf.Lerp(knee, 0.25f, sit);

            thigh = Mathf.Lerp(thigh, side == 1 ? -0.92f : -0.45f, slide);
            knee = Mathf.Lerp(knee, side == 1 ? 0.12f : 2.2f, slide);

            thigh = Mathf.Lerp(thigh, (float)Math.Sin(_phase * 2.0 + (side == 1 ? 0.0 : Math.PI)) * 0.35f, swim);
            knee = Mathf.Lerp(knee, 0.25f + 0.2f * (float)Math.Sin(_phase * 2.0 + (side == 1 ? 0.8 : 0.8 + Math.PI)), swim);

            float pull = Mathf.Sin(_climbPhase) * side;
            thigh = Mathf.Lerp(thigh, -1.1f - pull * 0.4f, climb);
            knee = Mathf.Lerp(knee, 1.35f + pull * 0.3f, climb);

            float flat = -(thigh + knee);
            float kneelFoot = side == -1 ? (1.25f + flat) * crouch * idleCrouch : 0f;
            float stepFoot = upright ? (ft.foot - flat) * (1f - air) * (1f - crouch * idleCrouch) : 0f;
            float foot = Mathf.Lerp(flat * (1f - swim * 0.6f) * (1f - climb * 0.5f) + kneelFoot + stepFoot + 0.5f * ext, 1.1f, prone);

            float twist = side * 1.4f * draw * prone + side * (0.05f + 0.1f * stanceK) * (upright ? 1f : 0f) * (1f - air);
            float splay = side * (0.04f + 0.1f * sit + 0.12f * crouch + 0.14f * prone + 0.55f * draw * prone + 0.18f * tuck)
                        + (side == -1 ? -0.4f * slide : 0f)
                        + (upright ? ft.splay * (1f - air) : 0f);

            if (ikW > 0.01f)
            {
                ZY ank = Locomotion.AnkleAt(thigh, knee);
                double ay = ank.Y + (ikOffset - drop) * ikW;
                double before = thigh + knee;
                ThighKnee ik = Locomotion.SolveLeg(ank.Z, ay);
                thigh = (float)ik.Thigh;
                knee = (float)ik.Knee;
                foot += (float)(before - (ik.Thigh + ik.Knee)) + footPitch * ikW;
            }

            thigh = Mathf.Clamp(thigh, -2f, 1f);
            knee = Mathf.Clamp(knee, 0f, 2.6f);

            legT.localRotation = WebEulerZYX(thigh, twist, splay);
            shinT.localRotation = WebEulerXYZ(knee, 0f, 0f);
            footT.localRotation = WebEulerXYZ(foot, 0f, footRoll * ikW);
        }

        private Ragdoll StartRagdoll(float vx, float vz, bool instant)
        {
            ReadRagdollPoint(_rig.Head, 0f, 0.1f, 0f, Ragdoll.HEAD);
            ReadRagdollPoint(_rig.Head, 0f, 0f, 0f, Ragdoll.NECK);
            ReadRagdollPoint(_rig.Hips, 0f, HIP_Y, 0f, Ragdoll.PELVIS);
            ReadRagdollPoint(_rig.ThighL, 0f, 0f, 0f, Ragdoll.HIP_L);
            ReadRagdollPoint(_rig.ShinL, 0f, 0f, 0f, Ragdoll.KNEE_L);
            ReadRagdollPoint(_rig.FootL, 0f, 0f, 0f, Ragdoll.FOOT_L);
            ReadRagdollPoint(_rig.ThighR, 0f, 0f, 0f, Ragdoll.HIP_R);
            ReadRagdollPoint(_rig.ShinR, 0f, 0f, 0f, Ragdoll.KNEE_R);
            ReadRagdollPoint(_rig.FootR, 0f, 0f, 0f, Ragdoll.FOOT_R);
            ReadRagdollPoint(_rig.UpperL, 0f, 0f, 0f, Ragdoll.SH_L);
            ReadRagdollPoint(_rig.HandL, 0f, 0f, 0f, Ragdoll.HAND_L);
            ReadRagdollPoint(_rig.UpperR, 0f, 0f, 0f, Ragdoll.SH_R);
            ReadRagdollPoint(_rig.HandR, 0f, 0f, 0f, Ragdoll.HAND_R);

            ProbeGroundAt(_ragPts[Ragdoll.PELVIS * 3], transform.position.y, _ragPts[Ragdoll.PELVIS * 3 + 2], _ragGround);
            Ragdoll r = Ragdoll.Make(_ragPts, vx, _wasAir ? _motion.Vy : 0.0, vz, new RagdollBuild(THIGH, SHIN, UPPER + FORE), _ragGround);

            if (_pend && _pendAge <= HitReact.Window)
            {
                // Xung lực theo hướng phát hạ hay tâm nổ (B-MOV-2a, mở rộng so với web).
                Ragdoll.Kick(r, _pendDx, _pendDy + 0.2, _pendDz, _pendKick);
                _pend = false;
            }
            else
            {
                // Không biết hướng: ngã ra sau theo hướng mặt, lệch ngang ngẫu nhiên như web.
                Vector3 fwdUnity = transform.forward;
                double fx = -fwdUnity.x;
                double fz = fwdUnity.z;
                double back = 0.8 + NextRand01() * 1.2;
                double side = (NextRand01() - 0.5) * 1.6;
                const double dt = 1.0 / 60.0;
                double px = (-fx * back + fz * side) * dt;
                double pz = (-fz * back - fx * side) * dt;

                PushRagdollPoint(r, Ragdoll.HEAD, px, pz, 1.0);
                PushRagdollPoint(r, Ragdoll.NECK, px, pz, 1.0);
                PushRagdollPoint(r, Ragdoll.SH_L, px, pz, 1.0);
                PushRagdollPoint(r, Ragdoll.SH_R, px, pz, 1.0);
                PushRagdollPoint(r, Ragdoll.KNEE_L, px, pz, -0.7);
                PushRagdollPoint(r, Ragdoll.KNEE_R, px, pz, -0.7);
            }

            GatherRagdollBoxes(r);
            if (instant || !Ragdoll.AcquireSim(r))
            {
                Ragdoll.Settle(r);
            }
            return r;
        }

        private static void PushRagdollPoint(Ragdoll r, int idx, double px, double pz, double k)
        {
            int o = idx * 3;
            r.Q[o] -= px * k;
            r.Q[o + 2] -= pz * k;
        }

        /// <summary>
        /// Chọn tối đa 8 BoxCollider (hộp nhà, vách, xe…) gần xác nhất quanh bụng và đưa cho Ragdoll làm vật cản
        /// (B-MOV-2b). Không cấp phát sau lần đầu. Chạy lại mỗi 0,25 s cùng lúc dò mặt đất.
        /// </summary>
        private void GatherRagdollBoxes(Ragdoll r)
        {
            if (_colBuf == null)
            {
                _colBuf = new Collider[RAG_COLLIDER_BUF];
                _boxPool = new RagdollBox[Ragdoll.MAX_BOXES];
                for (int i = 0; i < _boxPool.Length; i++) _boxPool[i] = new RagdollBox();
                _boxDist = new float[RAG_COLLIDER_BUF];
                _boxPick = new int[Ragdoll.MAX_BOXES];
            }

            double px = r.P[Ragdoll.PELVIS * 3], py = r.P[Ragdoll.PELVIS * 3 + 1], pz = r.P[Ragdoll.PELVIS * 3 + 2];
            Vector3 center = new Vector3((float)-px, (float)py, (float)pz);
            int n = Physics.OverlapSphereNonAlloc(center, RAG_BOX_RADIUS, _colBuf, groundMask, QueryTriggerInteraction.Ignore);
            int cand = 0;
            for (int i = 0; i < n; i++)
            {
                Collider c = _colBuf[i];
                if (!(c is BoxCollider) || c.transform.IsChildOf(transform))
                {
                    _colBuf[i] = null;
                    continue;
                }
                _boxDist[i] = (c.ClosestPoint(center) - center).magnitude;
                cand++;
            }

            // Chọn dần cái gần nhất (≤ 8 lần × ≤ 32 ứng viên, không sắp xếp, không cấp phát).
            int picked = 0;
            for (; picked < Ragdoll.MAX_BOXES && picked < cand; picked++)
            {
                int best = -1;
                float bd = float.PositiveInfinity;
                for (int i = 0; i < n; i++)
                {
                    if (_colBuf[i] == null || _boxDist[i] >= bd) continue;
                    bd = _boxDist[i];
                    best = i;
                }
                if (best < 0) break;
                FillRagdollBox(_boxPool[picked], (BoxCollider)_colBuf[best]);
                _colBuf[best] = null;
            }
            for (int i = 0; i < n; i++) _colBuf[i] = null;

            _boxSel.Clear();
            for (int i = 0; i < picked; i++) _boxSel.Add(_boxPool[i]);
            Ragdoll.SetBoxes(r, _boxSel);
        }

        /// <summary>BoxCollider (thế giới Unity) → hộp định hướng hệ web (X → −X, các trục phản chiếu theo).</summary>
        private static void FillRagdollBox(RagdollBox b, BoxCollider c)
        {
            Transform t = c.transform;
            Vector3 ctr = t.TransformPoint(c.center);
            Vector3 ls = t.lossyScale;
            Vector3 size = c.size;
            b.X = -ctr.x;
            b.Y = ctr.y;
            b.Z = ctr.z;
            b.Hx = Mathf.Abs(size.x * ls.x) * 0.5;
            b.Hy = Mathf.Abs(size.y * ls.y) * 0.5;
            b.Hz = Mathf.Abs(size.z * ls.z) * 0.5;
            Vector3 u = t.right, v = t.up, w = t.forward;
            double[] a = b.Axes;
            a[0] = -u.x; a[1] = u.y; a[2] = u.z;
            a[3] = -v.x; a[4] = v.y; a[5] = v.z;
            a[6] = -w.x; a[7] = w.y; a[8] = w.z;
        }

        private void ReadRagdollPoint(Transform t, float lx, float ly, float lz, int idx)
        {
            Vector3 wp = (lx == 0f && ly == 0f && lz == 0f) ? t.position : t.TransformPoint(new Vector3(lx, ly, lz));
            int o = idx * 3;
            _ragPts[o] = -wp.x;
            _ragPts[o + 1] = wp.y;
            _ragPts[o + 2] = wp.z;
        }

        private void PoseRagdoll(Ragdoll r)
        {
            double[] p = r.P;
            Vector3 neck = RagPt(p, Ragdoll.NECK);
            Vector3 pelvis = RagPt(p, Ragdoll.PELVIS);
            Vector3 up = neck - pelvis;
            if (up.sqrMagnitude < 1e-8f) up = Vector3.up;
            else up.Normalize();

            Vector3 left = RagPt(p, Ragdoll.HIP_L) - RagPt(p, Ragdoll.HIP_R);
            left -= up * Vector3.Dot(left, up);
            if (left.sqrMagnitude < 1e-8f) left = Vector3.right;
            else left.Normalize();

            Vector3 fwd = Vector3.Cross(left, up);
            if (fwd.sqrMagnitude < 1e-8f) fwd = Vector3.forward;
            else fwd.Normalize();

            Vector3 pelvisBase = pelvis - up * HIP_Y;
            Vector3 bodyUnityPos = new Vector3(-pelvisBase.x, pelvisBase.y, pelvisBase.z);
            Quaternion bodyUnityRot = Quaternion.LookRotation(new Vector3(-fwd.x, fwd.y, fwd.z), new Vector3(-up.x, up.y, up.z));
            _rig.Body.SetPositionAndRotation(bodyUnityPos, bodyUnityRot);

            _rig.Hips.localRotation = Quaternion.identity;
            _rig.Torso.localRotation = Quaternion.identity;
            _rig.Torso.localPosition = new Vector3(0f, WAIST_Y, 0f) - _rig.TorsoParentOffset;

            Vector3 headLocal = RagLocal(p, Ragdoll.HEAD, pelvisBase, left, up, fwd) - RagLocal(p, Ragdoll.NECK, pelvisBase, left, up, fwd);
            _rig.Head.localRotation = WebEulerXYZ(Mathf.Atan2(headLocal.z, headLocal.y), 0f, Mathf.Atan2(-headLocal.x, headLocal.y));

            PoseRagdollLeg(1, _rig.ThighL, _rig.ShinL, _rig.FootL, RagLocal(p, Ragdoll.KNEE_L, pelvisBase, left, up, fwd), RagLocal(p, Ragdoll.FOOT_L, pelvisBase, left, up, fwd));
            PoseRagdollLeg(-1, _rig.ThighR, _rig.ShinR, _rig.FootR, RagLocal(p, Ragdoll.KNEE_R, pelvisBase, left, up, fwd), RagLocal(p, Ragdoll.FOOT_R, pelvisBase, left, up, fwd));

            Vector3 handL = RagLocal(p, Ragdoll.HAND_L, pelvisBase, left, up, fwd);
            handL.y -= WAIST_Y;
            SolveArm(_rig.UpperL, _rig.ForeL, new Vector3(SHOULDER_X, SHOULDER_Y, 0f), handL, new Vector3(0.3f, -0.4f, -1f));
            _rig.HandL.localRotation = Quaternion.identity;

            Vector3 handR = RagLocal(p, Ragdoll.HAND_R, pelvisBase, left, up, fwd);
            handR.y -= WAIST_Y;
            SolveArm(_rig.UpperR, _rig.ForeR, new Vector3(-SHOULDER_X, SHOULDER_Y, 0f), handR, new Vector3(-0.3f, -0.4f, -1f));
            _rig.HandR.localRotation = Quaternion.identity;
        }

        private static void PoseRagdollLeg(int side, Transform thighT, Transform shinT, Transform footT, Vector3 knee, Vector3 foot)
        {
            Vector3 hipOrigin = new Vector3(side * HIP_X, HIP_Y, 0f);
            Vector3 d1 = knee - hipOrigin;
            if (d1.sqrMagnitude < 1e-8f) d1 = Vector3.down;
            else d1.Normalize();

            Vector3 ankle = foot - knee;
            if (ankle.sqrMagnitude < 1e-8f) ankle = Vector3.down;
            else ankle.Normalize();

            Vector3 z = ankle - d1 * Vector3.Dot(ankle, d1);
            if (z.sqrMagnitude < 1e-6f)
            {
                z = new Vector3(0f, 0f, 1f) - d1 * d1.z;
                if (z.sqrMagnitude < 1e-6f) z = Vector3.forward;
            }
            z = -z.normalized;
            Vector3 y = -d1;

            thighT.localRotation = Quaternion.LookRotation(new Vector3(-z.x, z.y, z.z), new Vector3(-y.x, y.y, y.z));
            float kneeAngle = Mathf.Acos(Mathf.Clamp(Vector3.Dot(d1, ankle), -1f, 1f));
            shinT.localRotation = WebEulerXYZ(kneeAngle, 0f, 0f);
            footT.localRotation = WebEulerXYZ(0.35f, 0f, 0f);
        }

        private static Vector3 RagPt(double[] p, int idx)
        {
            int o = idx * 3;
            return new Vector3((float)p[o], (float)p[o + 1], (float)p[o + 2]);
        }

        private static Vector3 RagLocal(double[] p, int idx, Vector3 origin, Vector3 left, Vector3 up, Vector3 fwd)
        {
            int o = idx * 3;
            Vector3 d = new Vector3((float)p[o] - origin.x, (float)p[o + 1] - origin.y, (float)p[o + 2] - origin.z);
            return new Vector3(Vector3.Dot(d, left), Vector3.Dot(d, up), Vector3.Dot(d, fwd));
        }

        private void ProbeGroundAt(double x, double y, double z, GroundPlane outPlane)
        {
            double h = MotionFx.GroundProbe(_rayCastDelegate, _heightAtDelegate, x, y + 0.5, z, out V3 gn);
            if (!double.IsNaN(h) && Math.Abs(h - y) < 2.5)
            {
                outPlane.X = x;
                outPlane.Y = h;
                outPlane.Z = z;
                outPlane.Nx = gn.X;
                outPlane.Ny = gn.Y;
                outPlane.Nz = gn.Z;
            }
            else
            {
                outPlane.X = x;
                outPlane.Y = y;
                outPlane.Z = z;
                outPlane.Nx = 0.0;
                outPlane.Ny = 1.0;
                outPlane.Nz = 0.0;
            }
        }

        private RayHit? PerformPhysicsRayCast(double ox, double oy, double oz, double dx, double dy, double dz, double max)
        {
            Vector3 origin = new Vector3((float)-ox, (float)oy, (float)oz);
            Vector3 dir = new Vector3((float)-dx, (float)dy, (float)dz);
            int count = Physics.RaycastNonAlloc(origin, dir, _rayHits, (float)max, groundMask, QueryTriggerInteraction.Ignore);

            float bestDist = float.PositiveInfinity;
            RaycastHit bestHit = default;
            bool found = false;
            for (int i = 0; i < count; i++)
            {
                RaycastHit h = _rayHits[i];
                if (h.collider == null || h.collider.transform.IsChildOf(transform))
                {
                    continue;
                }
                if (h.distance < bestDist)
                {
                    bestDist = h.distance;
                    bestHit = h;
                    found = true;
                }
            }

            if (found)
            {
                return new RayHit(bestHit.distance, -bestHit.normal.x, bestHit.normal.y, bestHit.normal.z);
            }
            return null;
        }

        private double SampleTerrainHeightAt(double x, double z)
        {
            Terrain t = Terrain.activeTerrain;
            if (t == null || t.terrainData == null) return 0.0;
            return t.SampleHeight(new Vector3((float)-x, 0f, (float)z)) + t.transform.position.y;
        }

        /// <summary>
        /// Phân loại mặt đất dưới bàn chân (đất cảnh quan, nước nông, hộp nhà) rồi phát hạt tương ứng. Dò đất bằng một tia
        /// ngắn, chỉ khi bước thật sự đủ nhanh để có hạt.
        /// </summary>
        private void EmitFootFx(Transform foot, float speed, double now)
        {
            if (speed < 1.8f) return;
            FootFxWorld.Refresh(now);
            Vector3 origin = foot.position + new Vector3(0f, 0.45f, 0f);
            int count = Physics.RaycastNonAlloc(origin, Vector3.down, _rayHits, 1.3f, groundMask, QueryTriggerInteraction.Ignore);
            float best = float.PositiveInfinity;
            int bi = -1;
            for (int i = 0; i < count; i++)
            {
                Collider c = _rayHits[i].collider;
                if (c == null || c.transform.IsChildOf(transform)) continue;
                if (_rayHits[i].distance < best)
                {
                    best = _rayHits[i].distance;
                    bi = i;
                }
            }
            if (bi < 0) return;

            RaycastHit hit = _rayHits[bi];
            bool onBox = FootFxWorld.IsMapBox(hit.collider);
            FootFxKind kind = FootSurface.Classify(FootFxWorld.Biome, hit.point.y, FootFxWorld.SeaLevel, onBox, FootFxWorld.SnowCover);
            if (kind == FootFxKind.None) return;
            Vector3 vel = new Vector3(-_vx, 0f, _vz);
            SoldierFootFx.Emit(kind, hit.point, hit.normal, vel, speed, now);
        }

        /// <summary>
        /// Dò đất dưới thân và hai bàn chân (3 tia). Kết quả y hệt bắn tia mỗi khung; để rẻ hơn, khi thân và hai chân không
        /// nhích quá 1 mm so với lần dò trước (lính đứng yên) thì dùng lại kết quả, và vẫn dò lại ít nhất mỗi 0,2 giây
        /// phòng nền đất đổi (xe chạy qua, hộp vỡ).
        /// </summary>
        private void ProbeFeet(double now, double rx, double ry, double rz, double lx, double lz, double fx, double fz,
            out double hc, out double hl, out double hr, out V3 nL, out V3 nR)
        {
            const double tol = 1e-3;
            if (_probeValid && now - _probeAt < 0.2 && now >= _probeAt
                && Math.Abs(rx - _pKx) < tol && Math.Abs(ry - _pKy) < tol && Math.Abs(rz - _pKz) < tol
                && Math.Abs(lx - _pKlx) < tol && Math.Abs(lz - _pKlz) < tol && Math.Abs(fx - _pKrx) < tol && Math.Abs(fz - _pKrz) < tol)
            {
                hc = _pHc;
                hl = _pHl;
                hr = _pHr;
                nL = _pNL;
                nR = _pNR;
                return;
            }

            hc = MotionFx.GroundProbe(_rayCastDelegate, _heightAtDelegate, rx, ry, rz, out _);
            hl = double.NaN;
            hr = double.NaN;
            nL = new V3(0, 1, 0);
            nR = nL;
            if (!double.IsNaN(hc) && Math.Abs(hc - ry) < 0.3)
            {
                hl = MotionFx.GroundProbe(_rayCastDelegate, _heightAtDelegate, lx, ry, lz, out nL);
                hr = MotionFx.GroundProbe(_rayCastDelegate, _heightAtDelegate, fx, ry, fz, out nR);
            }
            _probeValid = true;
            _probeAt = now;
            _pKx = rx; _pKy = ry; _pKz = rz; _pKlx = lx; _pKlz = lz; _pKrx = fx; _pKrz = fz;
            _pHc = hc; _pHl = hl; _pHr = hr; _pNL = nL; _pNR = nR;
        }

        private void UpdateWeaponVisual(string weaponId)
        {
            if (string.Equals(_activeWeaponId, weaponId, StringComparison.Ordinal))
            {
                if (_activeGunGo != null)
                {
                    bool want = !string.IsNullOrEmpty(weaponId);
                    if (_activeGunGo.activeSelf != want) _activeGunGo.SetActive(want);
                }
                return;
            }

            HideActiveGun();
            RestoreGunParts();
            _parts = null;
            _activeWeaponId = weaponId;

            if (string.IsNullOrEmpty(weaponId))
            {
                _activeGunGo = null;
                _hasGunSpec = false;
                return;
            }

            _activeWeaponSpec = WeaponMetrics.GetSpec(weaponId);
            _hasGunSpec = true;

            if (!_pooledGuns.TryGetValue(weaponId, out GameObject gunGo))
            {
                GameObject prefab = FindWeaponPrefab(weaponId);
                if (prefab != null)
                {
                    using var hitch = TenTides.Core.HitchLog.Scope("lính.súng");
                    gunGo = Instantiate(prefab, _rig.Body, false);
                    gunGo.name = $"Weapon_{weaponId}";
                    SoldierGunLook.Apply(gunGo); // UV hộp + vật liệu gear_* thật như súng góc nhìn thứ nhất
                    SoldierGunSkin.For(gameObject).Register(weaponId, gunGo); // skin súng của người chơi (SoldierGunSkin.cs)
                }
                _pooledGuns[weaponId] = gunGo;
            }

            _activeGunGo = gunGo;
            if (_activeGunGo != null)
            {
                _activeGunGo.SetActive(true);
                BindGunParts(weaponId);
            }
        }

        private void HideActiveGun()
        {
            if (_activeGunGo != null && _activeGunGo.activeSelf)
            {
                _activeGunGo.SetActive(false);
            }
        }

        private GameObject FindWeaponPrefab(string weaponId)
        {
            GameObject direct = LookupPrefabInArray(weaponId);
            if (direct != null) return direct;

            string fallback = WeaponMetrics.ResolveFallbackPrefabId(weaponId);
            if (!string.Equals(fallback, weaponId, StringComparison.Ordinal))
            {
                GameObject fb = LookupPrefabInArray(fallback);
                if (fb != null) return fb;
            }

            return LookupPrefabInArray("m416");
        }

        private GameObject LookupPrefabInArray(string weaponId)
        {
            GameObject prefab = weaponDatabase != null ? weaponDatabase.GetGunPrefab(weaponId) : null;
            return prefab != null ? prefab : null;
        }

        private void ReleaseRagdoll()
        {
            if (_rag != null)
            {
                Ragdoll.ReleaseSim(_rag);
                _rag = null;
            }
        }

        private float NextRand01()
        {
            uint x = _rngState;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            _rngState = x;
            return (x & 0xFFFFFFu) / 16777216f;
        }

        /// <summary>
        /// Giải IK 2 khúc cho tay (khớp Character.tsx solveArm) trong toạ độ web, xuất quaternion sang Unity.
        /// </summary>
        private static void SolveArm(Transform upper, Transform fore, Vector3 shoulder, Vector3 target, Vector3 pole)
        {
            Vector3 dir = target - shoulder;
            float rawLen = dir.magnitude;
            float dist = Mathf.Clamp(rawLen, 0.08f, UPPER + FORE - 0.004f);
            dir = rawLen > 1e-6f ? dir / rawLen : Vector3.down;

            float cosA = (UPPER * UPPER + dist * dist - FORE * FORE) / (2f * UPPER * dist);
            float a = Mathf.Acos(Mathf.Clamp(cosA, -1f, 1f));

            Vector3 bend = pole - dir * Vector3.Dot(pole, dir);
            if (bend.sqrMagnitude < 1e-6f)
            {
                bend = Vector3.down + dir * dir.y;
                if (bend.sqrMagnitude < 1e-6f) bend = Vector3.back;
            }
            bend.Normalize();

            Vector3 elbow = dir * Mathf.Cos(a) + bend * Mathf.Sin(a);
            Vector3 forearm = (dir * dist - elbow * UPPER).normalized;

            Vector3 y = -elbow;
            Vector3 z = forearm - y * Vector3.Dot(forearm, y);
            if (z.sqrMagnitude < 1e-6f)
            {
                z = Vector3.forward - y * y.z;
                if (z.sqrMagnitude < 1e-6f) z = Vector3.forward;
            }
            z.Normalize();

            upper.localRotation = Quaternion.LookRotation(new Vector3(-z.x, z.y, z.z), new Vector3(-y.x, y.y, y.z));

            float cosB = (UPPER * UPPER + FORE * FORE - dist * dist) / (2f * UPPER * FORE);
            float elbowAngle = Mathf.PI - Mathf.Acos(Mathf.Clamp(cosB, -1f, 1f));
            fore.localRotation = WebEulerXYZ(-elbowAngle, 0f, 0f);
        }

        private static float ActDuration(string act)
        {
            switch (act)
            {
                case "swing": return 0.32f;
                case "chop": return 0.42f;
                case "throw": return THROW_SECONDS;
                case "shoot": return 0.35f;
                case "stab": return 0.3f;
                case "eat": return 0.9f;
                default: return 0f;
            }
        }

        private static Vector3 RotateX(Vector3 v, float rad)
        {
            float c = Mathf.Cos(rad);
            float s = Mathf.Sin(rad);
            return new Vector3(v.x, v.y * c - v.z * s, v.y * s + v.z * c);
        }

        /// <summary>
        /// Three.js default Euler XYZ trong toạ độ web.
        /// </summary>
        private static Quaternion WebEulerXYZ_W(float rx, float ry, float rz)
        {
            float hx = rx * 0.5f;
            float hy = ry * 0.5f;
            float hz = rz * 0.5f;
            float sx = Mathf.Sin(hx), cx = Mathf.Cos(hx);
            float sy = Mathf.Sin(hy), cy = Mathf.Cos(hy);
            float sz = Mathf.Sin(hz), cz = Mathf.Cos(hz);
            return new Quaternion(
                sx * cy * cz + cx * sy * sz,
                cx * sy * cz - sx * cy * sz,
                cx * cy * sz + sx * sy * cz,
                cx * cy * cz - sx * sy * sz);
        }

        private static Quaternion WebEulerXYZ(float rx, float ry, float rz)
        {
            // Phản xạ X -> -X: (qx, -qy, -qz, qw), tương ứng hy = -ry/2, hz = -rz/2.
            float hx = rx * 0.5f;
            float hy = -ry * 0.5f;
            float hz = -rz * 0.5f;
            float sx = Mathf.Sin(hx), cx = Mathf.Cos(hx);
            float sy = Mathf.Sin(hy), cy = Mathf.Cos(hy);
            float sz = Mathf.Sin(hz), cz = Mathf.Cos(hz);
            return new Quaternion(
                sx * cy * cz + cx * sy * sz,
                cx * sy * cz - sx * cy * sz,
                cx * cy * sz + sx * sy * cz,
                cx * cy * cz - sx * sy * sz);
        }

        private static Quaternion WebEulerZYX(float rx, float ry, float rz)
        {
            float hx = rx * 0.5f;
            float hy = -ry * 0.5f;
            float hz = -rz * 0.5f;
            float sx = Mathf.Sin(hx), cx = Mathf.Cos(hx);
            float sy = Mathf.Sin(hy), cy = Mathf.Cos(hy);
            float sz = Mathf.Sin(hz), cz = Mathf.Cos(hz);
            return new Quaternion(
                -sz * sy * cx + cz * cy * sx,
                cz * sy * cx + sz * cy * sx,
                sz * cy * cx - cz * sy * sx,
                cz * cy * cx + sz * sy * sx);
        }

        private static Quaternion WebToUnityQuat(Quaternion qw)
        {
            return new Quaternion(qw.x, -qw.y, -qw.z, qw.w);
        }

        private static Quaternion WebAxisAngle(Vector3 axisWeb, float rad)
        {
            float h = rad * 0.5f;
            float s = Mathf.Sin(h);
            return new Quaternion(axisWeb.x * s, axisWeb.y * s, axisWeb.z * s, Mathf.Cos(h));
        }

        private static Quaternion WebQuatSlerp(Quaternion a, Quaternion b, float t)
        {
            return Quaternion.SlerpUnclamped(a, b, Mathf.Clamp01(t));
        }
    }
}
