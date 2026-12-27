using System;
using System.Collections.Generic;
using TenTides.Core.Combat;
using TenTides.Core.MapGen;
using TenTides.Core.Protocol;
using TenTides.Core.Vehicles;
using TenTides.Core.Water;
using TenTides.FxGuards;
using TenTides.Net;
using TenTides.Settings;
using TenTides.WreckSmoke;
using UnityEngine;
using UnityEngine.Rendering;

namespace TenTides.VehiclesView
{
    /// <summary>
    /// Pool toàn bộ hiệu ứng xe/ụ súng: chớp nòng, vệt đạn pháo & đại liên, quả đạn cối bay cầu vồng,
    /// nổ BoomMessage (cầu lửa + cột khói + mảnh văng + sóng bụi mặt đất + đèn chớp), khói/lửa xác xe cháy kéo dài,
    /// tia lửa đạn nảy / đứt xích và vòng đánh dấu điểm rơi cối.
    /// Cấp phát trước một lần trong Prewarm(); không Instantiate/Destroy và không cấp phát mỗi khung.
    /// </summary>
    public sealed class VehicleFxPool : MonoBehaviour
    {
        public const int MaxFlashes = 24;
        public const int MaxTracers = 32;
        public const int MaxMortarShells = 12;
        public const int MaxBooms = 16;
        public const int MaxBoomLights = 4;

        private struct FlashSlot
        {
            public bool Active;
            public GameObject Go;
            public float BornSec;
            public float Duration;
            public float BaseScale;
        }

        private struct TracerSlot
        {
            public bool Active;
            public LineRenderer Line;
            public Vector3 Origin;
            public Vector3 End;
            public float Speed;
            public float BornSec;
            public float FlightSec;
            public float LagSec;
            public float Width;
        }

        private struct MortarShellSlot
        {
            public bool Active;
            public GameObject Go;
            public double X, Y, Z;
            public double Vx, Vy, Vz;
            public float BornSec;
        }

        private struct BoomSlot
        {
            public bool Active;
            public GameObject Go;
            public Renderer Renderer;
            public float BornSec;
            public float Duration;
            public float MaxRadius;
            public Color BaseColor;
        }

        private struct BoomLightSlot
        {
            public bool Active;
            public Light Light;
            public float BornSec;
            public float Duration;
            public float PeakIntensity;
        }

        [Header("FX Assets (Serialized for Build)")]
        [SerializeField] private Material smokeMat;
        [SerializeField] private Material dustMat;
        [SerializeField] private Material fireMat;
        [SerializeField] private Material sparkMat;
        [SerializeField] private Material muzzleStarMat;
        [SerializeField] private Material shockwaveMat;
        [SerializeField] private Material debrisLitMat;
        [SerializeField] private Material tracerMatAsset;
        [SerializeField] private Mesh debrisMesh;

        private readonly FlashSlot[] _flashes = new FlashSlot[MaxFlashes];
        private readonly TracerSlot[] _tracers = new TracerSlot[MaxTracers];
        private readonly MortarShellSlot[] _shells = new MortarShellSlot[MaxMortarShells];
        private readonly BoomSlot[] _booms = new BoomSlot[MaxBooms];
        private readonly BoomLightSlot[] _boomLights = new BoomLightSlot[MaxBoomLights];
        private readonly HashSet<int> _hiddenPrimitiveWreckIds = new HashSet<int>();

        private int _nextFlash;
        private int _nextTracer;
        private int _nextShell;
        private int _nextBoom;
        private int _nextBoomLight;

        private Transform _flashesRoot;
        private Transform _tracersRoot;
        private Transform _shellsRoot;
        private Transform _boomsRoot;
        private Transform _lightsRoot;

        private GameObject _mortarMarkGo;
        private ParticleSystem _firePs;
        private ParticleSystem _smokePs;
        private ParticleSystem _dustPs;
        private ParticleSystem _sparksPs;
        private ParticleSystem _debrisPs;
        private ParticleSystem _wheelDustPs;
        private ParticleSystem _dropsPs;
        private ParticleSystem _damageSmokePs;
        private TrackMarkRenderer _trackMarks;
        private ParticleSystem.EmitParams _emitParams;

        private readonly List<UnityEngine.Object> _ownedAssets = new List<UnityEngine.Object>();
        private Material _flashMat;
        private Material _tracerMat;
        private Material _shellMat;
        private Material _boomMat;
        private Material _particleMat;
        private Material _markMat;
        private Material _debrisFallbackMat;
        private MaterialPropertyBlock _boomMpb;
        private DecalPool _decalPool;
        private Mesh _quadMesh;
        private Mesh _debrisMeshRuntime;
        private Mesh _markRingMesh;
        private Mesh _markDotMesh;
        private VehicleWorld _vehicleWorld;
        private bool _checkedVehicleWorld;
        private float _lastWreckEmitSec = -999f;
        private bool _prewarmed;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        public int ActiveFlashCount => CountActiveFlashes();
        public int ActiveTracerCount => CountActiveTracers();
        public int ActiveMortarShellCount => CountActiveShells();
        public int ActiveBoomCount => CountActiveBooms();
        public int TotalPooledCount => MaxFlashes + MaxTracers + MaxMortarShells + MaxBooms;
        public float LastWhistleTimeLeft { get; private set; }
        public Vector3 LastWhistleUnityPos { get; private set; }
        public ParticleSystem FireParticleSystem => _firePs;
        public ParticleSystem SmokeParticleSystem => _smokePs;
        public ParticleSystem DebrisParticleSystem => _debrisPs;
        public ParticleSystem WheelDustParticleSystem => _wheelDustPs;
        public ParticleSystem SparksParticleSystem => _sparksPs;
        public ParticleSystem DamageSmokeParticleSystem => _damageSmokePs;
        /// <summary>Vết xích trên đất (tối đa 256 đoạn, mờ dần sau 30 giây).</summary>
        public TrackMarkRenderer TrackMarks => _trackMarks;

        private void OnDestroy()
        {
            for (int i = _ownedAssets.Count - 1; i >= 0; i--)
            {
                UnityEngine.Object obj = _ownedAssets[i];
                if (obj != null)
                {
                    if (Application.isPlaying) Destroy(obj);
                    else DestroyImmediate(obj);
                }
            }
            _ownedAssets.Clear();
        }

        public void Prewarm()
        {
            if (_prewarmed) return;
            _prewarmed = true;

            EnsureMaterials();
            EnsureSharedMeshes();
            _boomMpb = new MaterialPropertyBlock();

            var decalGo = new GameObject("Pool_Scorch");
            decalGo.transform.SetParent(transform, false);
            _decalPool = decalGo.AddComponent<DecalPool>();
            _decalPool.Prewarm(DecalLibrary.Active);

            _flashesRoot = CreateGroup("Pool_VehicleFlashes");
            _tracersRoot = CreateGroup("Pool_VehicleTracers");
            _shellsRoot = CreateGroup("Pool_MortarShells");
            _boomsRoot = CreateGroup("Pool_VehicleBooms");
            _lightsRoot = CreateGroup("Pool_VehicleLights");

            // VIS-FX-COMBAT: chớp nòng pháo/đại liên là quầng HDR mềm (Mat_Cfx_Glow) thay atlas ngôi sao gai 2×2 (quad hiện cả 4 ô).
            Material cfxGlow = CombatFxAssets.Mat(CombatFxAssets.Glow);
            Material useFlash = cfxGlow != null ? cfxGlow : (muzzleStarMat != null ? muzzleStarMat : _flashMat);
            Material useTracer = tracerMatAsset != null ? tracerMatAsset : _tracerMat;
            Material useShock = shockwaveMat != null ? shockwaveMat : _boomMat;

            for (int i = 0; i < MaxFlashes; i++)
            {
                var go = new GameObject($"VehFlash_{i}");
                go.transform.SetParent(_flashesRoot, false);
                go.AddComponent<MeshFilter>().sharedMesh = _quadMesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = useFlash;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                go.SetActive(false);
                _flashes[i].Go = go;
            }

            for (int i = 0; i < MaxTracers; i++)
            {
                var go = new GameObject($"VehTracer_{i}");
                go.transform.SetParent(_tracersRoot, false);
                var lr = go.AddComponent<LineRenderer>();
                lr.positionCount = 2;
                lr.useWorldSpace = true;
                lr.shadowCastingMode = ShadowCastingMode.Off;
                lr.receiveShadows = false;
                lr.sharedMaterial = useTracer;
                lr.startColor = new Color(1f, 0.92f, 0.62f, 1f);
                lr.endColor = new Color(1f, 0.62f, 0.18f, 0.08f);
                go.SetActive(false);
                _tracers[i].Line = lr;
            }

            for (int i = 0; i < MaxMortarShells; i++)
            {
                GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                go.name = $"MortarShell_{i}";
                DestroyCollider(go.GetComponent<Collider>());
                go.transform.SetParent(_shellsRoot, false);
                go.transform.localScale = new Vector3(0.18f, 0.18f, 0.40f);
                var mr = go.GetComponent<MeshRenderer>();
                mr.sharedMaterial = _shellMat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                go.SetActive(false);
                _shells[i].Go = go;
            }

            for (int i = 0; i < MaxBooms; i++)
            {
                // Sóng xung kích trên mặt đất (quad xoay ngang dùng shockwaveMat).
                var go = new GameObject($"Boom_{i}");
                go.transform.SetParent(_boomsRoot, false);
                go.AddComponent<MeshFilter>().sharedMesh = _quadMesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = useShock;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                go.SetActive(false);
                _booms[i].Go = go;
                _booms[i].Renderer = mr;
            }

            for (int i = 0; i < MaxBoomLights; i++)
            {
                var go = new GameObject($"BoomLight_{i}");
                go.transform.SetParent(_lightsRoot, false);
                var l = go.AddComponent<Light>();
                l.type = LightType.Point;
                l.color = new Color(1f, 0.62f, 0.24f, 1f);
                l.range = 32f;
                l.intensity = 0f;
                l.shadows = LightShadows.None;
                go.SetActive(false);
                _boomLights[i].Light = l;
            }

            Material useFire = fireMat != null ? fireMat : _particleMat;
            Material useSmoke = smokeMat != null ? smokeMat : _particleMat;
            Material useDust = dustMat != null ? dustMat : useSmoke;
            Material useSpark = sparkMat != null ? sparkMat : _particleMat;
            Material useDebrisLit = debrisLitMat != null ? debrisLitMat : _debrisFallbackMat;

            _firePs = CreateBillboardPs("Pool_VehicleFire", useFire, 256, 0.8f, 2.8f, -0.35f, drag: 1.6f, gridX: 4, gridY: 4, growEndScale: 1.7f);
            _smokePs = CreateBillboardPs("Pool_VehicleSmoke", useSmoke, 512, 0.8f, 3.0f, -0.18f, drag: 1.1f, gridX: 4, gridY: 4, growEndScale: 2.6f);
            _dustPs = CreateBillboardPs("Pool_VehicleDustWave", useDust, 256, 0.9f, 2.2f, 0.05f, drag: 2.6f, gridX: 4, gridY: 4, growEndScale: 2.8f);
            _sparksPs = CreateStretchedPs("Pool_VehicleSparks", useSpark, 384, 0.04f, 0.12f, 1.5f, lengthScale: 0.45f, velocityScale: 0.05f);
            _debrisPs = CreateMeshPs("Pool_VehicleDebris", useDebrisLit, _debrisMeshRuntime, 256, 0.08f, 0.22f, 2.4f);

            // Bụi bánh theo bề mặt, bắn nước, khói hư hại: pool riêng để không chiếm chỗ của nổ và xác xe cháy.
            _wheelDustPs = CreateBillboardPs("Pool_VehicleWheelDust", useDust, 384, 0.4f, 1.6f, -0.03f, drag: 2.2f, gridX: 4, gridY: 4, growEndScale: 2.4f);
            _dropsPs = CreateStretchedPs("Pool_VehicleSplashDrops", useSpark, 192, 0.03f, 0.07f, 1.1f, lengthScale: 0.9f, velocityScale: 0.06f);
            _damageSmokePs = CreateBillboardPs("Pool_VehicleDamageSmoke", useSmoke, 384, 0.5f, 1.4f, -0.25f, drag: 0.9f, gridX: 4, gridY: 4, growEndScale: 2.9f);

            var marksGo = new GameObject("Pool_TrackMarks");
            marksGo.transform.SetParent(transform, false);
            _trackMarks = marksGo.AddComponent<TrackMarkRenderer>();

            BuildMortarImpactMark();
        }

        /// <summary>
        /// Một hạt bụi bánh theo hồ sơ bề mặt (cát, đất, cỏ, bùn, tuyết, đá). pos/vel theo toạ độ thế giới Unity.
        /// sizeScale nhân cỡ hạt (xe tăng to hơn jeep).
        /// </summary>
        public void EmitWheelDust(Vector3 pos, Vector3 vel, in DustProfile profile, float sizeScale)
        {
            Prewarm();
            EmitProfileOn(_wheelDustPs, pos, vel, profile, sizeScale);
        }

        private void EmitProfileOn(ParticleSystem ps, Vector3 pos, Vector3 vel, in DustProfile profile, float sizeScale)
        {
            if (ps == null) return;
            if (!ps.isPlaying) ps.Play(false);
            float shade = UnityEngine.Random.Range(0.88f, 1.08f);
            _emitParams.position = pos;
            _emitParams.velocity = vel + new Vector3(UnityEngine.Random.Range(-0.4f, 0.4f), profile.Rise * UnityEngine.Random.Range(0.6f, 1.2f), UnityEngine.Random.Range(-0.4f, 0.4f));
            _emitParams.startSize = profile.Size * sizeScale * UnityEngine.Random.Range(0.7f, 1.2f);
            _emitParams.startLifetime = UnityEngine.Random.Range(profile.LifeMin, profile.LifeMax);
            _emitParams.rotation = UnityEngine.Random.Range(0f, 360f);
            Color c = profile.Color;
            _emitParams.startColor = new Color(c.r * shade, c.g * shade, c.b * shade, c.a);
            ps.Emit(_emitParams, 1);
        }

        private float _nextWake;

        /// <summary>Bắn nước khi bánh/xích lội qua sông: một cụm bọt trắng và vài giọt nước bay vọt.</summary>
        public void EmitSplash(Vector3 pos, Vector3 vel, float intensity)
        {
            Prewarm();
            if (Time.time >= _nextWake) // mỗi bánh gọi một lần: mặt nước chỉ cần vài sóng mỗi giây
            {
                _nextWake = Time.time + 0.12f;
                WaterEvents.Raise(new WaterHit(pos.x, pos.y, pos.z, 1.8f, 0.1f + 0.3f * intensity, WaterHitKind.Wake));
            }
            DustProfile foam = VehicleSurfaceLogic.ProfileOf(VehicleSurface.Water);
            // Bọt nước dùng vật liệu khói xám (trung tính) để lên màu trắng xanh; vật liệu bụi ngả vàng nên không hợp.
            EmitProfileOn(_damageSmokePs, pos, vel * 0.4f, foam, 0.9f + 0.6f * intensity);
            if (_dropsPs == null) return;
            if (!_dropsPs.isPlaying) _dropsPs.Play(false);
            ParticleSystemRenderer dropsRenderer = _dropsPs.GetComponent<ParticleSystemRenderer>();
            int drops = intensity > 0.5f ? 2 : 1;
            for (int i = 0; i < drops; i++)
            {
                _emitParams.position = pos;
                _emitParams.velocity = vel * 0.3f + new Vector3(UnityEngine.Random.Range(-1.4f, 1.4f), UnityEngine.Random.Range(2.2f, 4.6f) * (0.6f + 0.6f * intensity), UnityEngine.Random.Range(-1.4f, 1.4f));
                _emitParams.startSize = UnityEngine.Random.Range(0.04f, 0.09f);
                _emitParams.startLifetime = UnityEngine.Random.Range(0.5f, 0.95f);
                _emitParams.startColor = new Color(0.86f, 0.93f, 0.98f, 0.8f);
                if (FxRenderGuard.IsValidStretchEmission(_dropsPs, dropsRenderer, _emitParams)) _dropsPs.Emit(_emitParams, 1);
            }
        }

        /// <summary>Một hạt khói hư hại: trắng khi xe mới bị thương, đen khi sắp cháy.</summary>
        public void EmitDamageSmoke(Vector3 pos, bool black, float size)
        {
            Prewarm();
            if (_damageSmokePs == null) return;
            if (!_damageSmokePs.isPlaying) _damageSmokePs.Play(false);
            Color c;
            if (black)
            {
                float d = UnityEngine.Random.Range(0.06f, 0.15f);
                c = new Color(d, d * 0.97f, d * 0.93f, 0.78f);
            }
            else
            {
                float g = UnityEngine.Random.Range(0.72f, 0.88f);
                c = new Color(g, g, g * 1.01f, 0.5f);
            }
            _emitParams.position = pos + new Vector3(UnityEngine.Random.Range(-0.18f, 0.18f), 0f, UnityEngine.Random.Range(-0.18f, 0.18f)) * size;
            _emitParams.velocity = new Vector3(UnityEngine.Random.Range(-0.3f, 0.3f), UnityEngine.Random.Range(1.4f, 2.6f), UnityEngine.Random.Range(-0.3f, 0.3f));
            _emitParams.startSize = UnityEngine.Random.Range(0.55f, 1.0f) * size;
            _emitParams.startLifetime = UnityEngine.Random.Range(black ? 2.2f : 1.8f, black ? 3.4f : 2.8f);
            _emitParams.rotation = UnityEngine.Random.Range(0f, 360f);
            _emitParams.startColor = c;
            _damageSmokePs.Emit(_emitParams, 1);
        }

        /// <summary>Một nhúm lửa nhỏ ở khoang máy.</summary>
        public void EmitDamageFire(Vector3 pos, float size)
        {
            Prewarm();
            if (_firePs == null) return;
            if (!_firePs.isPlaying) _firePs.Play(false);
            _emitParams.position = pos + new Vector3(UnityEngine.Random.Range(-0.2f, 0.2f), 0f, UnityEngine.Random.Range(-0.2f, 0.2f)) * size;
            _emitParams.velocity = new Vector3(UnityEngine.Random.Range(-0.25f, 0.25f), UnityEngine.Random.Range(1.2f, 2.4f), UnityEngine.Random.Range(-0.25f, 0.25f));
            _emitParams.startSize = UnityEngine.Random.Range(0.35f, 0.65f) * size;
            _emitParams.startLifetime = UnityEngine.Random.Range(0.25f, 0.5f);
            _emitParams.rotation = UnityEngine.Random.Range(0f, 360f);
            _emitParams.startColor = new Color(1f, 0.8f, 0.5f, 0.95f);
            _firePs.Emit(_emitParams, 1);
        }

        /// <summary>Tia lửa lẻ (động cơ cháy, xích đứt cọ đất).</summary>
        public void EmitSparkPuff(Vector3 pos, Vector3 dir, int count)
        {
            Prewarm();
            EmitSparksBurst(pos, dir, count, 2.5f, 6.5f, 0.03f, 0.06f, 0.2f, 0.5f, new Color(1f, 0.72f, 0.28f, 1f));
        }

        /// <summary>
        /// Va chạm: tia lửa theo hướng bật ra, mảnh vỡ nhỏ và một cụm bụi. dir là hướng bật lại (từ chỗ va ra ngoài).
        /// </summary>
        public void EmitImpact(Vector3 pos, Vector3 dir, float impactSpeed)
        {
            Prewarm();
            if (dir.sqrMagnitude < 1e-4f) dir = Vector3.up;
            dir = (dir.normalized + Vector3.up * 0.5f).normalized;
            int sparks = VehicleImpactLogic.SparkCount(impactSpeed);
            int debris = VehicleImpactLogic.DebrisCount(impactSpeed);
            EmitSparksBurst(pos, dir, sparks, 3f, 3f + impactSpeed * 0.6f, 0.03f, 0.07f, 0.2f, 0.5f, new Color(1f, 0.8f, 0.4f, 1f));
            EmitDebrisBurst(pos, dir, debris, 2.5f, 3f + impactSpeed * 0.45f, 0.05f, 0.13f, 0.6f, 1.3f, new Color(0.32f, 0.29f, 0.26f, 1f));
            EmitFlipbookBurst(_smokePs, pos, dir, 3, 0.8f, 2.4f, 0.35f, 0.8f, 0.5f, 1.1f, new Color(0.62f, 0.58f, 0.53f, 0.45f));
        }

        public void HandleVehicleFx(VehicleFxMessage msg, float nowSec)
        {
            if (msg == null) return;
            Prewarm();
            Vector3 uPos = NetClient.WebToUnityPosition(msg.x, msg.y, msg.z);

            if (msg.kind == VehicleFxMessage.KindValues.Ricochet)
            {
                SpawnFlash(uPos, nowSec, scale: 0.50f, duration: 0.09f);
                EmitSparksBurst(uPos, Vector3.up, 16, 4f, 11f, 0.04f, 0.09f, 0.18f, 0.42f, new Color(1f, 0.84f, 0.42f, 1f));
                EmitFlipbookBurst(_smokePs, uPos, Vector3.up, 4, 0.8f, 2.5f, 0.25f, 0.55f, 0.45f, 0.9f, new Color(0.70f, 0.68f, 0.65f, 0.45f));
            }
            else
            {
                EmitFlipbookBurst(_smokePs, uPos, Vector3.up, 12, 1.2f, 3.8f, 0.45f, 0.95f, 0.8f, 1.6f, new Color(0.32f, 0.30f, 0.27f, 0.68f));
                EmitDebrisBurst(uPos, Vector3.up, 6, 2.5f, 6.0f, 0.06f, 0.13f, 0.6f, 1.2f, new Color(0.28f, 0.25f, 0.22f, 1f));
            }
        }

        public void HandleMortarFx(MortarFxMessage msg, float nowSec)
        {
            if (msg == null) return;
            Prewarm();
            Vector3 uPos = NetClient.WebToUnityPosition(msg.x, msg.y, msg.z);

            if (msg.kind == MortarFxMessage.KindValues.Whistle)
            {
                LastWhistleTimeLeft = (float)msg.t;
                LastWhistleUnityPos = uPos;
                return;
            }

            SpawnFlash(uPos, nowSec, scale: 0.65f, duration: 0.12f);
            EmitFlipbookBurst(_smokePs, uPos + Vector3.down * 0.35f, Vector3.up, 8, 1.0f, 3.2f, 0.45f, 0.95f, 0.7f, 1.4f, new Color(0.58f, 0.55f, 0.50f, 0.58f));
            EmitSparksBurst(uPos, Vector3.up, 8, 3f, 7f, 0.04f, 0.08f, 0.12f, 0.28f, new Color(1f, 0.75f, 0.35f, 1f));

            ref MortarShellSlot s = ref _shells[_nextShell];
            _nextShell = (_nextShell + 1) % MaxMortarShells;
            s.Active = true;
            s.X = msg.x;
            s.Y = msg.y;
            s.Z = msg.z;
            s.Vx = msg.vx;
            s.Vy = msg.vy;
            s.Vz = msg.vz;
            s.BornSec = nowSec;
            s.Go.transform.position = uPos;
            s.Go.SetActive(true);
        }

        public void HandleBoom(BoomMessage msg, float nowSec)
        {
            if (msg == null) return;
            Prewarm();
            Vector3 uPos = NetClient.WebToUnityPosition(msg.x, msg.y, msg.z);

            if (msg.kind == BoomMessage.KindValues.Smoke)
            {
                EmitFlipbookBurst(_smokePs, uPos + Vector3.up * 0.4f, Vector3.up, 22, 0.8f, 3.2f, 1.3f, 2.5f, 2.8f, 4.8f, new Color(0.76f, 0.78f, 0.80f, 0.62f));
                return;
            }

            if (msg.kind == BoomMessage.KindValues.Flash)
            {
                CombatFx.Instance.Flashbang(uPos, FxDensity());
                return;
            }

            // VIS-FX-COMBAT: lựu đạn / mìn / đạn pháo đi qua hệ nổ dùng chung (cầu lửa nở 0–150 ms, sóng bụi, khói lit 4–8 s,
            // tia lửa + mảnh có trọng lực, đèn chớp) thay cho quad sóng xung kích + cầu lửa cũ. AirFxPool/GadgetFxPool/DestructionWorld
            // cùng nghe BoomMessage này: CombatFx bỏ bản trùng.
            if (!ExplosionProfile.KindOfBoom(msg.kind, out ExplosionKind kind)) return;
            if (WaterImpact.TryBlast(uPos.x, uPos.y, uPos.z, WaterImpact.BlastRadius(msg.kind))) return; // dưới nước: không lửa, không vết cháy
            ExplosionProfile p = ExplosionProfile.Of(kind);
            if (CombatFx.Instance.Explode(kind, uPos, FxDensity()))
            {
                SpawnScorch(uPos, p.FireRadius * 1.3f);
            }
        }

        /// <summary>Mật độ hạt theo mức đồ hoạ: Thấp 0,5, Vừa 1, Cao 1,2 (không đụng nhân vật).</summary>
        public static float FxDensity()
        {
            GraphicsQuality q = GameSettings.Current.quality;
            return q == GraphicsQuality.Low ? 0.5f : (q == GraphicsQuality.High ? 1.2f : 1f);
        }

        public void SpawnFlash(Vector3 uPos, float nowSec, float scale = 0.6f, float duration = 0.08f)
        {
            Prewarm();
            ref FlashSlot slot = ref _flashes[_nextFlash];
            _nextFlash = (_nextFlash + 1) % MaxFlashes;
            slot.Active = true;
            slot.BornSec = nowSec;
            slot.Duration = Mathf.Max(0.02f, duration);
            slot.BaseScale = scale;
            slot.Go.transform.position = uPos;
            slot.Go.transform.localScale = Vector3.one * scale;
            slot.Go.SetActive(true);

            // Chớp sáng & khói đầu nòng xe/pháo.
            if (scale >= 0.55f)
            {
                SpawnBoomLight(uPos, nowSec, duration, 18f, 18f, new Color(1f, 0.78f, 0.38f));
                EmitFlipbookBurst(_smokePs, uPos, Vector3.up, 3, 1.0f, 2.8f, 0.35f, 0.7f, 0.6f, 1.1f, new Color(0.75f, 0.74f, 0.70f, 0.42f));
            }
        }

        public void SpawnTracer(Vector3 uOrigin, Vector3 uEnd, float speed, float width, float nowSec)
        {
            // W27: đạn chạm nước thì vệt dừng ở mặt nước và toé nước.
            if (WaterEvents.HasWater && WaterImpact.BulletPath(uOrigin.y, uEnd.y, WaterEvents.SurfaceY, out float wet))
            {
                if (wet <= 0f) return;
                uEnd = Vector3.Lerp(uOrigin, uEnd, wet);
                WaterEvents.Raise(new WaterHit(uEnd.x, WaterEvents.SurfaceY, uEnd.z, 0.3f, 0.08f, WaterHitKind.Bullet));
            }
            if (!FxRenderGuard.IsValidTracer(uOrigin, uEnd, speed, width, nowSec, FxGuardSource.VehicleTracer, out float len)) return;
            Prewarm();
            if (len < 0.05f || speed <= 1f) return;

            ref TracerSlot slot = ref _tracers[_nextTracer];
            _nextTracer = (_nextTracer + 1) % MaxTracers;
            slot.Active = true;
            slot.Origin = uOrigin;
            slot.End = uEnd;
            slot.Speed = speed;
            slot.BornSec = nowSec;
            slot.FlightSec = len / speed;
            float streak = Mathf.Min(len, Mathf.Clamp(speed * 0.02f, 4f, 16f));
            slot.LagSec = streak / speed;
            slot.Width = width;

            slot.Line.startWidth = width;
            slot.Line.endWidth = width * 0.55f;
            slot.Line.SetPosition(0, uOrigin);
            slot.Line.SetPosition(1, uOrigin);
            slot.Line.gameObject.SetActive(true);
        }

        public void SetMortarImpactMark(bool visible, Vector3 uPos)
        {
            Prewarm();
            if (_mortarMarkGo == null) return;
            if (_mortarMarkGo.activeSelf != visible) _mortarMarkGo.SetActive(visible);
            if (visible) _mortarMarkGo.transform.position = uPos;
        }

        public void Step(float nowSec, ITerrain terrain)
        {
            if (!_prewarmed) return;

            Camera cam = Camera.main;
            Vector3 camPos = cam != null ? cam.transform.position : Vector3.zero;

            for (int i = 0; i < MaxFlashes; i++)
            {
                ref FlashSlot f = ref _flashes[i];
                if (!f.Active) continue;
                float u = (nowSec - f.BornSec) / f.Duration;
                if (u >= 1f)
                {
                    f.Active = false;
                    f.Go.SetActive(false);
                }
                else
                {
                    if (cam != null)
                    {
                        Vector3 toCam = camPos - f.Go.transform.position;
                        if (toCam.sqrMagnitude > 1e-4f)
                        {
                            f.Go.transform.rotation = Quaternion.LookRotation(-toCam.normalized) * Quaternion.Euler(0f, 0f, (i * 47f) % 360f);
                        }
                    }
                    float s = f.BaseScale * (1.25f - 0.65f * u);
                    f.Go.transform.localScale = Vector3.one * s;
                }
            }

            for (int i = 0; i < MaxTracers; i++)
            {
                ref TracerSlot t = ref _tracers[i];
                if (!t.Active) continue;
                float age = nowSec - t.BornSec;
                if (age > t.FlightSec + t.LagSec || age > 3f)
                {
                    t.Active = false;
                    t.Line.gameObject.SetActive(false);
                    continue;
                }

                float uHead = Mathf.Clamp01(age / Mathf.Max(0.0001f, t.FlightSec));
                float uTail = Mathf.Clamp01((age - t.LagSec) / Mathf.Max(0.0001f, t.FlightSec));
                Vector3 tail = Vector3.Lerp(t.Origin, t.End, uTail);
                Vector3 head = Vector3.Lerp(t.Origin, t.End, uHead);
                if (!FxRenderGuard.IsValidTracerEndpoints(tail, head, FxGuardSource.VehicleTracer))
                {
                    t.Active = false;
                    t.Line.gameObject.SetActive(false);
                    continue;
                }

                t.Line.SetPosition(0, tail);
                t.Line.SetPosition(1, head);
            }

            for (int i = 0; i < MaxMortarShells; i++)
            {
                ref MortarShellSlot s = ref _shells[i];
                if (!s.Active) continue;
                double t = nowSec - s.BornSec;
                double x = s.X + s.Vx * t;
                double z = s.Z + s.Vz * t;
                double vy = s.Vy - BulletPhysics.BulletGravity * t;
                double y = s.Y + s.Vy * t - 0.5 * BulletPhysics.BulletGravity * t * t;
                double ground = terrain != null ? Math.Max(0.0, terrain.HeightAt(x, z)) : 0.0;

                if (t > MortarSpec.MaxFlight || (vy < 0.0 && y < ground))
                {
                    s.Active = false;
                    s.Go.SetActive(false);
                    continue;
                }

                s.Go.transform.position = NetClient.WebToUnityPosition(x, y, z);
                double horiz = Math.Sqrt(s.Vx * s.Vx + s.Vz * s.Vz);
                float pitchDeg = (float)(-Math.Atan2(vy, Math.Max(1e-4, horiz)) * Mathf.Rad2Deg);
                float yawDeg = (float)(-Math.Atan2(s.Vx, s.Vz) * Mathf.Rad2Deg);
                s.Go.transform.rotation = Quaternion.Euler(pitchDeg, yawDeg, 0f);
            }

            for (int i = 0; i < MaxBooms; i++)
            {
                ref BoomSlot b = ref _booms[i];
                if (!b.Active) continue;
                float u = (nowSec - b.BornSec) / b.Duration;
                if (u >= 1f)
                {
                    b.Active = false;
                    b.Go.SetActive(false);
                }
                else
                {
                    float ease = 1f - (1f - u) * (1f - u);
                    float d = Mathf.Max(0.6f, b.MaxRadius * 2.6f * ease);
                    b.Go.transform.localScale = new Vector3(d, d, 1f);
                    if (b.Renderer != null && _boomMpb != null)
                    {
                        Color c = b.BaseColor;
                        c.a = b.BaseColor.a * (1f - u);
                        _boomMpb.SetColor(BaseColorId, c);
                        _boomMpb.SetColor(ColorId, c);
                        b.Renderer.SetPropertyBlock(_boomMpb);
                    }
                }
            }

            for (int i = 0; i < MaxBoomLights; i++)
            {
                ref BoomLightSlot l = ref _boomLights[i];
                if (!l.Active) continue;
                float age = nowSec - l.BornSec;
                if (age >= l.Duration)
                {
                    l.Active = false;
                    l.Light.intensity = 0f;
                    l.Light.gameObject.SetActive(false);
                }
                else
                {
                    float fade = 1f - age / l.Duration;
                    l.Light.intensity = l.PeakIntensity * fade * fade;
                }
            }

            StepWreckBurningFx(nowSec);
        }

        private void StepWreckBurningFx(float nowSec)
        {
            if (!_checkedVehicleWorld)
            {
                _checkedVehicleWorld = true;
                _vehicleWorld = GetComponent<VehicleWorld>();
            }
            if (_vehicleWorld == null) return;

            if (nowSec - _lastWreckEmitSec < 0.09f) return;
            _lastWreckEmitSec = nowSec;
            CombatFx fx = null;
            Vector2 wind = Vector2.zero;
            float density = FxDensity();

            foreach (var kv in _vehicleWorld.Entries)
            {
                VehicleWorld.VehicleEntry e = kv.Value;
                if (e?.State == null || e.State.hp > 0 || e.Visuals?.Root == null) continue;
                if (fx == null)
                {
                    fx = CombatFx.Instance;
                    wind = GlobalWind();
                }

                // VIS-FX-COMBAT: chỉ ẩn các nón lửa primitive (FlameGroup); khói billboard của builder (SmokeGroup) GIỮ BẬT
                // để cột khói hiện (trước đây tắt mọi Renderer dưới WreckFireRoot nên khói builder không bao giờ thấy).
                if (e.Visuals.WreckFireRoot != null)
                {
                    int fid = e.Visuals.WreckFireRoot.GetInstanceID();
                    if (_hiddenPrimitiveWreckIds.Add(fid) && e.Visuals.FlameGroup != null)
                    {
                        Renderer[] rs = e.Visuals.FlameGroup.GetComponentsInChildren<Renderer>(true);
                        for (int r = 0; r < rs.Length; r++)
                        {
                            if (rs[r] != null) rs[r].enabled = false;
                        }
                    }
                }

                bool big = e.Kind == "tank";
                float size = big ? 1.15f : 0.78f;
                float top = big ? 2.0f : (e.Kind == "jeep" ? 1.3f : 0.9f);
                Vector3 origin = e.Visuals.Root.transform.position + Vector3.up * top;
                double age = e.Visuals.WreckSinceSec > 0.0 ? Math.Max(0.0, nowSec - e.Visuals.WreckSinceSec) : 0.0;
                float burn = (float)Math.Max(0.15, 1.0 - age / VehicleTimers.WreckSeconds);

                // Lửa liếm + cột khói đen + tàn lửa: hệ hạt dùng chung với nổ (CombatFx).
                fx.EmitWreckBurn(origin, size, burn, wind, density);
            }
        }

        /// <summary>Gió xz (m/s) từ biến toàn cục _GrassWind (AtmosphereController): xy hướng, z = 0,22 × sức gió.</summary>
        public static Vector2 GlobalWind()
        {
            Vector4 g = Shader.GetGlobalVector("_GrassWind");
            var dir = new Vector2(g.x, g.y);
            dir = dir.sqrMagnitude > 1e-6f ? dir.normalized : new Vector2(0.85f, 0.53f);
            float strength = g.z > 1e-4f ? g.z / 0.22f : 1f;
            return dir * (0.9f * Mathf.Min(strength, 6f));
        }

        private void SpawnScorch(Vector3 uPos, float maxRadius)
        {
            if (_decalPool == null || !_decalPool.IsReady) return;
            if (Physics.Raycast(uPos + Vector3.up * 3f, Vector3.down, out RaycastHit hit, 8f, ~0, QueryTriggerInteraction.Ignore))
            {
                _decalPool.Spawn(DecalKind.Scorch, hit.point, hit.normal, maxRadius);
            }
        }

        private void SpawnBoomVisual(Vector3 uPos, float nowSec, float maxRadius, float duration, Color color)
        {
            ref BoomSlot slot = ref _booms[_nextBoom];
            _nextBoom = (_nextBoom + 1) % MaxBooms;
            slot.Active = true;
            slot.BornSec = nowSec;
            slot.Duration = duration;
            slot.MaxRadius = maxRadius;
            slot.BaseColor = color;
            slot.Go.transform.position = uPos;
            slot.Go.transform.localScale = Vector3.one * 0.6f;
            slot.Go.SetActive(true);
        }

        private void SpawnBoomLight(Vector3 uPos, float nowSec, float duration, float peakIntensity, float range, Color color)
        {
            ref BoomLightSlot slot = ref _boomLights[_nextBoomLight];
            _nextBoomLight = (_nextBoomLight + 1) % MaxBoomLights;
            slot.Active = true;
            slot.BornSec = nowSec;
            slot.Duration = Mathf.Max(0.05f, duration);
            slot.PeakIntensity = peakIntensity;
            slot.Light.color = color;
            slot.Light.range = range;
            slot.Light.intensity = peakIntensity;
            slot.Light.transform.position = uPos;
            slot.Light.gameObject.SetActive(true);
        }

        private void EmitFlipbookBurst(ParticleSystem ps, Vector3 uPos, Vector3 dir, int count, float minSpeed, float maxSpeed, float minSize, float maxSize, float minLife, float maxLife, Color color)
        {
            if (ps == null) return;
            if (!ps.isPlaying) ps.Play(false);
            for (int i = 0; i < count; i++)
            {
                Vector3 vel = (dir + UnityEngine.Random.insideUnitSphere * 0.85f).normalized * UnityEngine.Random.Range(minSpeed, maxSpeed);
                _emitParams.position = uPos;
                _emitParams.velocity = vel;
                _emitParams.startSize = UnityEngine.Random.Range(minSize, maxSize);
                _emitParams.startLifetime = UnityEngine.Random.Range(minLife, maxLife);
                _emitParams.rotation = UnityEngine.Random.Range(0f, 360f);
                _emitParams.startColor = color;
                ps.Emit(_emitParams, 1);
            }
        }

        private void EmitSparksBurst(Vector3 uPos, Vector3 dir, int count, float minSpeed, float maxSpeed, float minSize, float maxSize, float minLife, float maxLife, Color color)
        {
            if (_sparksPs == null) return;
            if (!_sparksPs.isPlaying) _sparksPs.Play(false);
            ParticleSystemRenderer sparksRenderer = _sparksPs.GetComponent<ParticleSystemRenderer>();
            for (int i = 0; i < count; i++)
            {
                Vector3 vel = (dir * 0.6f + UnityEngine.Random.insideUnitSphere).normalized * UnityEngine.Random.Range(minSpeed, maxSpeed);
                _emitParams.position = uPos;
                _emitParams.velocity = vel;
                _emitParams.startSize = UnityEngine.Random.Range(minSize, maxSize);
                _emitParams.startLifetime = UnityEngine.Random.Range(minLife, maxLife);
                _emitParams.startColor = color;
                if (FxRenderGuard.IsValidStretchEmission(_sparksPs, sparksRenderer, _emitParams)) _sparksPs.Emit(_emitParams, 1);
            }
        }

        private void EmitDebrisBurst(Vector3 uPos, Vector3 dir, int count, float minSpeed, float maxSpeed, float minSize, float maxSize, float minLife, float maxLife, Color baseColor)
        {
            if (_debrisPs == null) return;
            if (!_debrisPs.isPlaying) _debrisPs.Play(false);
            for (int i = 0; i < count; i++)
            {
                Vector3 vel = (dir * 0.9f + UnityEngine.Random.insideUnitSphere * 0.75f).normalized * UnityEngine.Random.Range(minSpeed, maxSpeed);
                float shade = UnityEngine.Random.Range(0.75f, 1.15f);
                _emitParams.position = uPos;
                _emitParams.velocity = vel;
                _emitParams.startSize = UnityEngine.Random.Range(minSize, maxSize);
                _emitParams.startLifetime = UnityEngine.Random.Range(minLife, maxLife);
                _emitParams.rotation3D = new Vector3(UnityEngine.Random.Range(0f, 360f), UnityEngine.Random.Range(0f, 360f), UnityEngine.Random.Range(0f, 360f));
                _emitParams.startColor = new Color(baseColor.r * shade, baseColor.g * shade, baseColor.b * shade, 1f);
                _debrisPs.Emit(_emitParams, 1);
            }
        }

        private void BuildMortarImpactMark()
        {
            _mortarMarkGo = new GameObject("MortarImpactMark");
            _mortarMarkGo.transform.SetParent(transform, false);
            _mortarMarkGo.SetActive(false);

            float outerR = (float)MortarSpec.Radius;
            float innerR = Mathf.Max(0.5f, outerR - 0.35f);
            _markRingMesh = CreateFlatRingMesh("MortarRing", innerR, outerR, 40);
            _markDotMesh = CreateFlatRingMesh("MortarDot", 0.01f, 0.5f, 12);

            var ringGo = new GameObject("Ring");
            ringGo.transform.SetParent(_mortarMarkGo.transform, false);
            ringGo.AddComponent<MeshFilter>().sharedMesh = _markRingMesh;
            var ringMr = ringGo.AddComponent<MeshRenderer>();
            ringMr.sharedMaterial = _markMat;
            ringMr.shadowCastingMode = ShadowCastingMode.Off;

            var dotGo = new GameObject("Dot");
            dotGo.transform.SetParent(_mortarMarkGo.transform, false);
            dotGo.AddComponent<MeshFilter>().sharedMesh = _markDotMesh;
            var dotMr = dotGo.AddComponent<MeshRenderer>();
            dotMr.sharedMaterial = _markMat;
            dotMr.shadowCastingMode = ShadowCastingMode.Off;
        }

        private Mesh CreateFlatRingMesh(string name, float innerR, float outerR, int segs)
        {
            var verts = new Vector3[segs * 2];
            var tris = new int[segs * 6];
            for (int i = 0; i < segs; i++)
            {
                float a = (float)i / segs * Mathf.PI * 2f;
                float c = Mathf.Cos(a);
                float s = Mathf.Sin(a);
                verts[i * 2 + 0] = new Vector3(c * innerR, 0f, s * innerR);
                verts[i * 2 + 1] = new Vector3(c * outerR, 0f, s * outerR);

                int next = (i + 1) % segs;
                int t = i * 6;
                tris[t + 0] = i * 2 + 0;
                tris[t + 1] = i * 2 + 1;
                tris[t + 2] = next * 2 + 1;
                tris[t + 3] = i * 2 + 0;
                tris[t + 4] = next * 2 + 1;
                tris[t + 5] = next * 2 + 0;
            }

            var mesh = new Mesh { name = name };
            mesh.vertices = verts;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            _ownedAssets.Add(mesh);
            return mesh;
        }

        private Transform CreateGroup(string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            return go.transform;
        }

        private ParticleSystem CreateBillboardPs(string name, Material mat, int maxParticles, float minSize, float maxSize, float gravity, float drag, int gridX, int gridY, float growEndScale)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = maxParticles;
            main.startSize = new ParticleSystem.MinMaxCurve(minSize, maxSize);
            main.gravityModifier = gravity;

            var emission = ps.emission;
            emission.enabled = false;
            var shape = ps.shape;
            shape.enabled = false;

            if (drag > 0f)
            {
                var limitVel = ps.limitVelocityOverLifetime;
                limitVel.enabled = true;
                limitVel.dampen = Mathf.Clamp01(drag * 0.08f);
                limitVel.limit = 16f;
                limitVel.drag = drag;
            }

            if (gridX > 1 || gridY > 1)
            {
                var texSheet = ps.textureSheetAnimation;
                texSheet.enabled = true;
                texSheet.mode = ParticleSystemAnimationMode.Grid;
                texSheet.numTilesX = gridX;
                texSheet.numTilesY = gridY;
                texSheet.animation = ParticleSystemAnimationType.WholeSheet;
                texSheet.frameOverTime = new ParticleSystem.MinMaxCurve(0f, 1f);
            }

            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.72f, 1f, growEndScale));

            var col = ps.colorOverLifetime;
            col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0.85f, 0f), new GradientAlphaKey(1f, 0.14f), new GradientAlphaKey(0f, 1f) });
            col.color = grad;

            var psr = go.GetComponent<ParticleSystemRenderer>();
            psr.renderMode = ParticleSystemRenderMode.Billboard;
            psr.sharedMaterial = mat;
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;
            if (gridX > 1 || gridY > 1)
            {
                psr.SetActiveVertexStreams(new List<ParticleSystemVertexStream>
                {
                    ParticleSystemVertexStream.Position,
                    ParticleSystemVertexStream.Normal,
                    ParticleSystemVertexStream.Tangent, // normal map của khói lit (Mat_Fx_Smoke/Dust) cần tiếp tuyến
                    ParticleSystemVertexStream.Color,
                    ParticleSystemVertexStream.UV,
                    ParticleSystemVertexStream.UV2,
                    ParticleSystemVertexStream.AnimBlend
                });
            }
            ps.Clear(false);
            ps.Play(false);
            return ps;
        }

        private ParticleSystem CreateStretchedPs(string name, Material mat, int maxParticles, float minSize, float maxSize, float gravity, float lengthScale, float velocityScale)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = maxParticles;
            main.startSize = new ParticleSystem.MinMaxCurve(minSize, maxSize);
            main.gravityModifier = gravity;

            var emission = ps.emission;
            emission.enabled = false;
            var shape = ps.shape;
            shape.enabled = false;

            var col = ps.colorOverLifetime;
            col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.85f, 0.5f), new GradientAlphaKey(0f, 1f) });
            col.color = grad;

            var psr = go.GetComponent<ParticleSystemRenderer>();
            psr.renderMode = ParticleSystemRenderMode.Stretch;
            psr.lengthScale = lengthScale;
            psr.velocityScale = velocityScale;
            psr.sharedMaterial = mat;
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;
            ps.Clear(false);
            ps.Play(false);
            return ps;
        }

        private ParticleSystem CreateMeshPs(string name, Material mat, Mesh mesh, int maxParticles, float minSize, float maxSize, float gravity)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = maxParticles;
            main.startSize = new ParticleSystem.MinMaxCurve(minSize, maxSize);
            main.gravityModifier = gravity;
            main.startRotation3D = true;

            var emission = ps.emission;
            emission.enabled = false;
            var shape = ps.shape;
            shape.enabled = false;

            var rot = ps.rotationOverLifetime;
            rot.enabled = true;
            rot.separateAxes = true;
            rot.x = new ParticleSystem.MinMaxCurve(-8f, 8f);
            rot.y = new ParticleSystem.MinMaxCurve(-8f, 8f);
            rot.z = new ParticleSystem.MinMaxCurve(-8f, 8f);

            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 1f),
                new Keyframe(0.75f, 1f),
                new Keyframe(1f, 0f)));

            var psr = go.GetComponent<ParticleSystemRenderer>();
            psr.renderMode = ParticleSystemRenderMode.Mesh;
            psr.mesh = mesh;
            psr.enableGPUInstancing = true;
            psr.sharedMaterial = mat;
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;
            ps.Clear(false);
            ps.Play(false);
            return ps;
        }

        private void EnsureMaterials()
        {
            Shader unlit = ShaderLibrary.ResolveUnlit();
            Shader particleShader = ShaderLibrary.ResolveParticlesUnlit();
            Shader litShader = ShaderLibrary.ResolveLit() ?? unlit;

            _flashMat = CreateTransparentMat("VehFx_Flash", particleShader, new Color(1f, 0.85f, 0.35f, 0.9f));
            _tracerMat = CreateTransparentMat("VehFx_Tracer", particleShader, new Color(1f, 0.9f, 0.55f, 0.95f));
            _shellMat = CreateOpaqueMat("VehFx_MortarShell", unlit, new Color(0.23f, 0.24f, 0.21f, 1f));
            _boomMat = CreateTransparentMat("VehFx_Boom", particleShader, new Color(1f, 0.52f, 0.14f, 0.72f));
            _particleMat = CreateTransparentMat("VehFx_Particles", particleShader, Color.white);
            _markMat = CreateTransparentMat("VehFx_MortarMark", unlit, new Color(1f, 0.35f, 0.24f, 0.75f));
            _debrisFallbackMat = CreateOpaqueMat("VehFx_Debris", litShader, Color.white);
        }

        private void EnsureSharedMeshes()
        {
            if (_quadMesh == null)
            {
                var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
                _quadMesh = q.GetComponent<MeshFilter>().sharedMesh;
                DestroyImmediate(q);
            }
            if (debrisMesh != null)
            {
                _debrisMeshRuntime = debrisMesh;
            }
            else if (_debrisMeshRuntime == null)
            {
                var c = GameObject.CreatePrimitive(PrimitiveType.Cube);
                _debrisMeshRuntime = Instantiate(c.GetComponent<MeshFilter>().sharedMesh);
                _ownedAssets.Add(_debrisMeshRuntime);
                DestroyImmediate(c);
            }
        }

        private Material CreateOpaqueMat(string name, Shader shader, Color color)
        {
            var mat = new Material(shader) { name = name, enableInstancing = true };
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            else mat.color = color;
            _ownedAssets.Add(mat);
            return mat;
        }

        private Material CreateTransparentMat(string name, Shader shader, Color color)
        {
            var mat = new Material(shader) { name = name, enableInstancing = true };
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
            if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);
            if (mat.HasProperty("_SrcBlend")) mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend")) mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
            if (mat.HasProperty("_Cull")) mat.SetFloat("_Cull", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            else mat.color = color;
            mat.renderQueue = (int)RenderQueue.Transparent;
            _ownedAssets.Add(mat);
            return mat;
        }

        private static void DestroyCollider(Collider col)
        {
            if (col == null) return;
            DestroyImmediate(col);
        }

        private int CountActiveFlashes() { int c = 0; for (int i = 0; i < MaxFlashes; i++) if (_flashes[i].Active) c++; return c; }
        private int CountActiveTracers() { int c = 0; for (int i = 0; i < MaxTracers; i++) if (_tracers[i].Active) c++; return c; }
        private int CountActiveShells() { int c = 0; for (int i = 0; i < MaxMortarShells; i++) if (_shells[i].Active) c++; return c; }
        private int CountActiveBooms() { int c = 0; for (int i = 0; i < MaxBooms; i++) if (_booms[i].Active) c++; return c; }
    }
}
