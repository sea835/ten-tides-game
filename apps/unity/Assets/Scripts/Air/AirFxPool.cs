using System.Collections.Generic;
using TenTides.Core.Air;
using TenTides.Core.Combat;
using TenTides.Core.Water;
using TenTides.Core.Protocol;
using TenTides.FxGuards;
using TenTides.Net;
using TenTides.Settings;
using TenTides.WreckSmoke;
using UnityEngine;
using UnityEngine.Rendering;

namespace TenTides.AirView
{
    /// <summary>
    /// Pool hiệu ứng trên không: tên lửa IGLA (chớp phóng + vệt khói rocket), chùm pháo sáng trực thăng (tối đa 64 đốm),
    /// vụ nổ (Boom / AirFx end: cầu lửa + khói cuộn + tia lửa + mảnh văng + sóng xung kích + đèn chớp) và khói/bụi cánh quạt.
    /// Cấp phát trước trong Prewarm(); không Instantiate/Destroy và không cấp phát mỗi khung.
    /// </summary>
    public sealed class AirFxPool : MonoBehaviour
    {
        public const int MaxFlashes = 16;
        public const int MaxTracers = 32;
        public const int MaxFlares = 64;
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

        private struct FlareSlot
        {
            public bool Active;
            public GameObject Go;
            public float X, Y, Z;
            public float Vx, Vy, Vz;
            public float Life;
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
        [SerializeField] private Material fireMat;
        [SerializeField] private Material sparkMat;
        [SerializeField] private Material muzzleStarMat;
        [SerializeField] private Material shockwaveMat;
        [SerializeField] private Material debrisLitMat;
        [SerializeField] private Material tracerMatAsset;
        [SerializeField] private Mesh debrisMesh;

        private readonly FlashSlot[] _flashes = new FlashSlot[MaxFlashes];
        private readonly TracerSlot[] _tracers = new TracerSlot[MaxTracers];
        private readonly FlareSlot[] _flares = new FlareSlot[MaxFlares];
        private readonly BoomSlot[] _booms = new BoomSlot[MaxBooms];
        private readonly BoomLightSlot[] _boomLights = new BoomLightSlot[MaxBoomLights];

        private int _nextFlash;
        private int _nextTracer;
        private int _nextFlare;
        private int _nextBoom;
        private int _nextBoomLight;

        private Transform _flashesRoot;
        private Transform _tracersRoot;
        private Transform _flaresRoot;
        private Transform _boomsRoot;
        private Transform _lightsRoot;
        private ParticleSystem _firePs;
        private ParticleSystem _sparksPs;
        private ParticleSystem _smokePs;
        private ParticleSystem _debrisPs;
        private ParticleSystem.EmitParams _emitParams;

        private readonly List<UnityEngine.Object> _ownedAssets = new List<UnityEngine.Object>();
        private Material _flashMat;
        private Material _tracerMat;
        private Material _flareMat;
        private Material _boomMat;
        private Material _particleMat;
        private Material _debrisFallbackMat;
        private MaterialPropertyBlock _boomMpb;
        private Mesh _quadMesh;
        private Mesh _debrisMeshRuntime;
        private bool _prewarmed;
        private float _flareSmokeAcc;

        /// <summary>HP/HPmax dưới mức này trực thăng bắt đầu kéo khói trắng.</summary>
        public const float DamageSmokeBelow = 0.40f;
        /// <summary>HP/HPmax dưới mức này khói chuyển đen và có lửa nhỏ ở khoang máy.</summary>
        public const float DamageFireBelow = 0.20f;

        private AirWorld _airWorld;
        private bool _checkedAirWorld;
        private readonly Dictionary<string, float[]> _damageAcc = new Dictionary<string, float[]>();
        private readonly List<string> _damageStale = new List<string>();

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        public int ActiveFlashCount => CountActiveFlashes();
        public int ActiveTracerCount => CountActiveTracers();
        public int ActiveFlareCount => CountActiveFlares();
        public int ActiveBoomCount => CountActiveBooms();
        public int TotalPooledCount => MaxFlashes + MaxTracers + MaxFlares + MaxBooms;
        public ParticleSystem FireParticleSystem => _firePs;
        public ParticleSystem SmokeParticleSystem => _smokePs;
        public ParticleSystem DebrisParticleSystem => _debrisPs;

        /// <summary>
        /// Cấp hư hại nhìn thấy của trực thăng: 0 nguyên, 1 kéo khói trắng (dưới 40% HP), 2 khói đen và lửa (dưới 20% HP).
        /// hp ≤ 0 là xác (3), do hệ nổ/xác sẵn có xử lý. Cùng ngưỡng với VehicleDamageLogic ("heli").
        /// </summary>
        public static int DamageTierOf(double hp, double maxHp)
        {
            if (hp <= 0.0) return 3;
            double f = maxHp > 0.0 ? System.Math.Min(1.0, hp / maxHp) : 1.0;
            if (f < DamageFireBelow) return 2;
            if (f < DamageSmokeBelow) return 1;
            return 0;
        }

        /// <summary>Hạt khói trắng/đen mỗi giây theo cấp và HP (HP càng thấp càng nhiều).</summary>
        public static void DamageRates(int tier, double hp, double maxHp, out float smokePerSec, out float firePerSec)
        {
            double f = maxHp > 0.0 ? System.Math.Max(0.0, System.Math.Min(1.0, hp / maxHp)) : 1.0;
            if (tier == 1)
            {
                float sev = Mathf.Clamp01((float)((DamageSmokeBelow - f) / (DamageSmokeBelow - DamageFireBelow)));
                smokePerSec = Mathf.Lerp(10f, 18f, sev);
                firePerSec = 0f;
            }
            else if (tier == 2)
            {
                float sev = Mathf.Clamp01((float)((DamageFireBelow - f) / DamageFireBelow));
                smokePerSec = Mathf.Lerp(20f, 30f, sev);
                firePerSec = Mathf.Lerp(8f, 14f, sev);
            }
            else
            {
                smokePerSec = 0f;
                firePerSec = 0f;
            }
        }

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

            _flashesRoot = CreateGroup("Pool_AirFlashes");
            _tracersRoot = CreateGroup("Pool_AirTracers");
            _flaresRoot = CreateGroup("Pool_AirFlares");
            _boomsRoot = CreateGroup("Pool_AirBooms");
            _lightsRoot = CreateGroup("Pool_AirLights");

            // VIS-FX-COMBAT: chớp nòng pháo/đại liên là quầng HDR mềm (Mat_Cfx_Glow) thay atlas ngôi sao gai 2×2 (quad hiện cả 4 ô).
            Material cfxGlow = CombatFxAssets.Mat(CombatFxAssets.Glow);
            Material useFlash = cfxGlow != null ? cfxGlow : (muzzleStarMat != null ? muzzleStarMat : _flashMat);
            Material useTracer = tracerMatAsset != null ? tracerMatAsset : _tracerMat;
            Material useFlare = sparkMat != null ? sparkMat : _flareMat;
            Material useShock = shockwaveMat != null ? shockwaveMat : _boomMat;

            for (int i = 0; i < MaxFlashes; i++)
            {
                var go = new GameObject($"AirFlash_{i}");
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
                var go = new GameObject($"AirTracer_{i}");
                go.transform.SetParent(_tracersRoot, false);
                var lr = go.AddComponent<LineRenderer>();
                lr.positionCount = 2;
                lr.useWorldSpace = true;
                lr.shadowCastingMode = ShadowCastingMode.Off;
                lr.receiveShadows = false;
                lr.sharedMaterial = useTracer;
                lr.startColor = new Color(1f, 0.92f, 0.65f, 1f);
                lr.endColor = new Color(0.85f, 0.85f, 0.82f, 0.25f);
                go.SetActive(false);
                _tracers[i].Line = lr;
            }

            for (int i = 0; i < MaxFlares; i++)
            {
                var go = new GameObject($"AirFlare_{i}");
                go.transform.SetParent(_flaresRoot, false);
                go.AddComponent<MeshFilter>().sharedMesh = _quadMesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = useFlare;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                go.SetActive(false);
                _flares[i].Go = go;
            }

            for (int i = 0; i < MaxBooms; i++)
            {
                var go = new GameObject($"AirBoom_{i}");
                go.transform.SetParent(_boomsRoot, false);
                go.AddComponent<MeshFilter>().sharedMesh = _quadMesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = useShock;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                go.SetActive(false);
                _booms[i].Go = go;
                _booms[i].Renderer = mr;
            }

            for (int i = 0; i < MaxBoomLights; i++)
            {
                var go = new GameObject($"AirBoomLight_{i}");
                go.transform.SetParent(_lightsRoot, false);
                var l = go.AddComponent<Light>();
                l.type = LightType.Point;
                l.color = new Color(1f, 0.64f, 0.26f, 1f);
                l.range = 30f;
                l.intensity = 0f;
                l.shadows = LightShadows.None;
                go.SetActive(false);
                _boomLights[i].Light = l;
            }

            Material useFire = fireMat != null ? fireMat : _particleMat;
            Material useSmoke = smokeMat != null ? smokeMat : _particleMat;
            Material useSpark = sparkMat != null ? sparkMat : _particleMat;
            Material useDebrisLit = debrisLitMat != null ? debrisLitMat : _debrisFallbackMat;

            _firePs = CreateBillboardPs("Pool_AirFire", useFire, 192, 0.8f, 2.8f, -0.25f, drag: 1.5f, gridX: 4, gridY: 4, growEndScale: 1.7f);
            _sparksPs = CreateStretchedPs("Pool_AirSparks", useSpark, 384, 0.04f, 0.12f, 1.5f, lengthScale: 0.45f, velocityScale: 0.05f);
            _smokePs = CreateBillboardPs("Pool_AirSmoke", useSmoke, 512, 0.45f, 2.2f, -0.05f, drag: 1.2f, gridX: 4, gridY: 4, growEndScale: 2.3f);
            _debrisPs = CreateMeshPs("Pool_AirDebris", useDebrisLit, _debrisMeshRuntime, 192, 0.08f, 0.20f, 2.2f);
        }

        public void HandleAirFx(AirFxMessage msg, float nowSec)
        {
            if (msg == null) return;
            Prewarm();

            if (msg.kind == AirFxMessage.KindValues.Flare)
            {
                for (int k = 0; k < 10; k++)
                {
                    float a = (k / 10f) * Mathf.PI * 2f + UnityEngine.Random.Range(0f, 0.4f);
                    float sp = 6f + UnityEngine.Random.Range(0f, 6f);
                    ref FlareSlot f = ref _flares[_nextFlare];
                    _nextFlare = (_nextFlare + 1) % MaxFlares;
                    f.Active = true;
                    f.X = (float)msg.x + Mathf.Cos(a) * 1.8f;
                    f.Y = (float)msg.y - 1.2f;
                    f.Z = (float)msg.z + Mathf.Sin(a) * 1.8f;
                    f.Vx = Mathf.Cos(a) * sp;
                    f.Vy = -1f + UnityEngine.Random.Range(0f, 2.5f);
                    f.Vz = Mathf.Sin(a) * sp;
                    f.Life = 3f + UnityEngine.Random.Range(0f, 1f);
                    Vector3 uPos = NetClient.WebToUnityPosition(f.X, f.Y, f.Z);
                    f.Go.transform.position = uPos;
                    f.Go.transform.localScale = Vector3.one * 1.1f;
                    f.Go.SetActive(true);
                }
                return;
            }

            Vector3 uEnd = NetClient.WebToUnityPosition(msg.x, msg.y, msg.z);
            bool first = msg.px == msg.x && msg.py == msg.y && msg.pz == msg.z;
            if (first)
            {
                SpawnFlash(uEnd, nowSec, scale: 0.90f, duration: 0.14f);
                EmitFlipbookBurst(_smokePs, uEnd, Vector3.up, 5, 0.5f, 1.8f, 0.5f, 1.0f, 0.7f, 1.4f, new Color(0.78f, 0.78f, 0.76f, 0.55f));
                return;
            }

            Vector3 uStart = NetClient.WebToUnityPosition(msg.px, msg.py, msg.pz);
            SpawnTracer(uStart, uEnd, Mathf.Max(60f, (float)msg.speed), 0.18f, nowSec);
            EmitFlipbookBurst(_smokePs, uEnd, Vector3.up, 3, 0.3f, 1.1f, 0.45f, 0.95f, 0.7f, 1.4f, new Color(0.84f, 0.84f, 0.82f, 0.52f));

            if (msg.kind == AirFxMessage.KindValues.End)
            {
                EmitAirExplosion(uEnd, nowSec, 4.8f, 0.46f, big: true);
            }
        }

        public void HandleBoom(BoomMessage msg, float nowSec)
        {
            if (msg == null) return;
            Prewarm();
            Vector3 uPos = NetClient.WebToUnityPosition(msg.x, msg.y, msg.z);

            if (msg.kind == BoomMessage.KindValues.Smoke)
            {
                EmitFlipbookBurst(_smokePs, uPos, Vector3.up, 10, 0.6f, 2.2f, 1.0f, 1.9f, 1.8f, 3.2f, new Color(0.70f, 0.72f, 0.74f, 0.45f));
                return;
            }

            // VIS-FX-COMBAT: nổ mặt đất đi qua hệ dùng chung; VehicleFxPool cũng gọi cùng vụ nên CombatFx bỏ bản trùng.
            if (msg.kind == BoomMessage.KindValues.Flash)
            {
                CombatFx.Instance.Flashbang(uPos, FxDensity());
                return;
            }

            if (ExplosionProfile.KindOfBoom(msg.kind, out ExplosionKind kind)
                && !WaterImpact.TryBlast(uPos.x, uPos.y, uPos.z, WaterImpact.BlastRadius(msg.kind))) CombatFx.Instance.Explode(kind, uPos, FxDensity());
        }

        /// <summary>Mật độ hạt theo mức đồ hoạ: Thấp 0,5, Vừa 1, Cao 1,2.</summary>
        public static float FxDensity()
        {
            GraphicsQuality q = GameSettings.Current.quality;
            return q == GraphicsQuality.Low ? 0.5f : (q == GraphicsQuality.High ? 1.2f : 1f);
        }

        public void EmitRotorDownwash(Vector3 uPos, bool overWater)
        {
            Prewarm();
            Color col = overWater
                ? new Color(0.86f, 0.94f, 0.98f, 0.48f)
                : new Color(0.56f, 0.50f, 0.40f, 0.44f);
            EmitFlipbookBurst(_smokePs, uPos, Vector3.up * 0.4f, 1, 1.5f, 3.6f, 0.55f, 1.15f, 0.55f, 1.0f, col);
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
            if (!FxRenderGuard.IsValidTracer(uOrigin, uEnd, speed, width, nowSec, FxGuardSource.AirTracer, out float len)) return;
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
            float streak = Mathf.Min(len, Mathf.Clamp(speed * 0.03f, 4f, 18f));
            slot.LagSec = streak / speed;
            slot.Width = width;

            slot.Line.startWidth = width;
            slot.Line.endWidth = width * 0.55f;
            slot.Line.SetPosition(0, uOrigin);
            slot.Line.SetPosition(1, uOrigin);
            slot.Line.gameObject.SetActive(true);
        }

        public void SpawnBoomVisual(Vector3 uPos, float nowSec, float maxRadius, float duration, Color color)
        {
            Prewarm();
            ref BoomSlot slot = ref _booms[_nextBoom];
            _nextBoom = (_nextBoom + 1) % MaxBooms;
            slot.Active = true;
            slot.BornSec = nowSec;
            slot.Duration = Mathf.Max(0.1f, duration);
            slot.MaxRadius = maxRadius;
            slot.BaseColor = color;
            slot.Go.transform.position = uPos;
            slot.Go.transform.localScale = Vector3.one * 0.6f;
            if (slot.Renderer != null) slot.Renderer.enabled = color.a > 0f; // alpha 0: chỉ giữ chỗ đếm (VIS-FX-COMBAT)
            slot.Go.SetActive(true);
        }

        public void Step(float nowSec, float dt)
        {
            if (!_prewarmed) return;

            Camera cam = Camera.main;
            Vector3 camPos = cam != null ? cam.transform.position : Vector3.zero;

            for (int i = 0; i < MaxFlashes; i++)
            {
                ref FlashSlot s = ref _flashes[i];
                if (!s.Active) continue;
                float age = nowSec - s.BornSec;
                if (age >= s.Duration)
                {
                    s.Active = false;
                    s.Go.SetActive(false);
                }
                else
                {
                    if (cam != null)
                    {
                        Vector3 toCam = camPos - s.Go.transform.position;
                        if (toCam.sqrMagnitude > 1e-4f)
                        {
                            s.Go.transform.rotation = Quaternion.LookRotation(-toCam.normalized) * Quaternion.Euler(0f, 0f, (i * 59f) % 360f);
                        }
                    }
                    float u = 1f - age / s.Duration;
                    s.Go.transform.localScale = Vector3.one * (s.BaseScale * (0.4f + u * 0.8f));
                }
            }

            for (int i = 0; i < MaxTracers; i++)
            {
                ref TracerSlot s = ref _tracers[i];
                if (!s.Active) continue;
                float age = nowSec - s.BornSec;
                if (age >= s.FlightSec + s.LagSec)
                {
                    s.Active = false;
                    s.Line.gameObject.SetActive(false);
                }
                else
                {
                    float headT = Mathf.Clamp01(age / Mathf.Max(0.001f, s.FlightSec));
                    float tailT = Mathf.Clamp01((age - s.LagSec) / Mathf.Max(0.001f, s.FlightSec));
                    Vector3 tail = Vector3.LerpUnclamped(s.Origin, s.End, tailT);
                    Vector3 head = Vector3.LerpUnclamped(s.Origin, s.End, headT);
                    if (!FxRenderGuard.IsValidTracerEndpoints(tail, head, FxGuardSource.AirTracer))
                    {
                        s.Active = false;
                        s.Line.gameObject.SetActive(false);
                        continue;
                    }

                    s.Line.SetPosition(0, tail);
                    s.Line.SetPosition(1, head);
                }
            }

            _flareSmokeAcc -= dt;
            bool puff = _flareSmokeAcc <= 0f;
            if (puff) _flareSmokeAcc = 0.08f;

            for (int i = 0; i < MaxFlares; i++)
            {
                ref FlareSlot f = ref _flares[i];
                if (!f.Active) continue;
                f.Life -= dt;
                if (f.Life <= 0f)
                {
                    f.Active = false;
                    f.Go.SetActive(false);
                    continue;
                }
                f.Vx *= 1f - dt * 1.2f;
                f.Vz *= 1f - dt * 1.2f;
                f.Vy += (-6f - f.Vy) * dt * 0.8f;
                f.X += f.Vx * dt;
                f.Y += f.Vy * dt;
                f.Z += f.Vz * dt;
                Vector3 uPos = NetClient.WebToUnityPosition(f.X, f.Y, f.Z);
                f.Go.transform.position = uPos;
                if (cam != null)
                {
                    Vector3 toCam = camPos - uPos;
                    if (toCam.sqrMagnitude > 1e-4f)
                    {
                        f.Go.transform.rotation = Quaternion.LookRotation(-toCam.normalized);
                    }
                }
                float s = 0.8f + Mathf.Min(1f, f.Life) * 0.9f + UnityEngine.Random.Range(0f, 0.25f);
                f.Go.transform.localScale = Vector3.one * s;
                if (puff)
                {
                    EmitFlipbookBurst(_smokePs, uPos, Vector3.up * 0.2f, 1, 0.1f, 0.45f, 0.35f, 0.65f, 0.6f, 1.3f, new Color(0.92f, 0.90f, 0.84f, 0.48f));
                    if (_sparksPs != null && UnityEngine.Random.value < 0.5f)
                    {
                        _emitParams.position = uPos;
                        _emitParams.velocity = new Vector3(UnityEngine.Random.Range(-1f, 1f), UnityEngine.Random.Range(-1.5f, 0.5f), UnityEngine.Random.Range(-1f, 1f));
                        _emitParams.startSize = UnityEngine.Random.Range(0.04f, 0.08f);
                        _emitParams.startLifetime = UnityEngine.Random.Range(0.15f, 0.30f);
                        _emitParams.startColor = new Color(1f, 0.82f, 0.35f, 1f);
                        if (FxRenderGuard.IsValidStretchEmission(_sparksPs, _sparksPs.GetComponent<ParticleSystemRenderer>(), _emitParams)) _sparksPs.Emit(_emitParams, 1);
                    }
                }
            }

            for (int i = 0; i < MaxBooms; i++)
            {
                ref BoomSlot b = ref _booms[i];
                if (!b.Active) continue;
                float age = nowSec - b.BornSec;
                if (age >= b.Duration)
                {
                    b.Active = false;
                    b.Go.SetActive(false);
                }
                else
                {
                    float u = age / b.Duration;
                    float radius = Mathf.Lerp(0.5f, b.MaxRadius, 1f - (1f - u) * (1f - u));
                    b.Go.transform.localScale = Vector3.one * (radius * 2.4f);
                    if (cam != null)
                    {
                        Vector3 toCam = camPos - b.Go.transform.position;
                        if (toCam.sqrMagnitude > 1e-4f)
                        {
                            b.Go.transform.rotation = Quaternion.LookRotation(-toCam.normalized);
                        }
                    }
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

            StepHeliDamage(dt);
            StepWreckBurn(nowSec);
        }

        private float _lastWreckEmitSec = -999f;
        private readonly HashSet<int> _hiddenFlameIds = new HashSet<int>();

        /// <summary>
        /// VIS-FX-COMBAT: xác trực thăng/ụ phòng không cháy — lửa liếm + cột khói đen cao + tàn lửa của hệ dùng chung (CombatFx), thêm vào
        /// 11 cụm khói billboard của AirModelBuilder (trước chỉ có chúng nên khói xác máy bay thưa/nhỏ). Nhịp 0,09 s như xe.
        /// </summary>
        private void StepWreckBurn(float nowSec)
        {
            if (_airWorld == null || nowSec - _lastWreckEmitSec < 0.09f) return;
            _lastWreckEmitSec = nowSec;
            CombatFx fx = null;
            Vector2 wind = Vector2.zero;
            float density = FxDensity();
            foreach (var kv in _airWorld.Entries)
            {
                AirWorld.AirEntry e = kv.Value;
                if (e?.State == null || e.State.hp > 0 || e.Visuals?.WreckFireRoot == null || !e.Visuals.WreckFireRoot.activeInHierarchy) continue;
                if (fx == null)
                {
                    fx = CombatFx.Instance;
                    wind = WindXz();
                }

                // Nón lửa primitive của builder thay bằng lửa hạt: tắt renderer một lần (khói billboard của builder giữ bật).
                if (e.Visuals.FlameTongues != null && _hiddenFlameIds.Add(e.Visuals.WreckFireRoot.GetInstanceID()))
                {
                    for (int i = 0; i < e.Visuals.FlameTongues.Length; i++)
                    {
                        Renderer r = e.Visuals.FlameTongues[i] != null ? e.Visuals.FlameTongues[i].GetComponent<Renderer>() : null;
                        if (r != null) r.enabled = false;
                    }
                }

                double age = e.Visuals.WreckSinceSec > 0.0 ? System.Math.Max(0.0, nowSec - e.Visuals.WreckSinceSec) : 0.0;
                float burn = (float)System.Math.Max(0.15, 1.0 - age / TenTides.Core.Vehicles.VehicleTimers.WreckSeconds);
                fx.EmitWreckBurn(e.Visuals.WreckFireRoot.transform.position + Vector3.up * 0.6f, e.IsHeli ? 0.95f : 0.75f, burn, wind, density);
            }
        }

        private static Vector2 WindXz()
        {
            Vector4 g = Shader.GetGlobalVector("_GrassWind");
            var dir = new Vector2(g.x, g.y);
            dir = dir.sqrMagnitude > 1e-6f ? dir.normalized : new Vector2(0.85f, 0.53f);
            float strength = g.z > 1e-4f ? g.z / 0.22f : 1f;
            return dir * (0.9f * Mathf.Min(strength, 6f));
        }

        /// <summary>
        /// Trực thăng bị thương kéo vệt khói từ khoang máy (trắng dưới 40% HP; đen kèm lửa nhỏ dưới 20% HP).
        /// Hạt ở không gian thế giới nên khói tự kéo đuôi theo đường bay.
        /// </summary>
        private void StepHeliDamage(float dt)
        {
            if (!_checkedAirWorld)
            {
                _checkedAirWorld = true;
                _airWorld = GetComponent<AirWorld>();
            }
            if (_airWorld == null) return;

            _damageStale.Clear();
            foreach (string key in _damageAcc.Keys) _damageStale.Add(key);

            foreach (var kv in _airWorld.Entries)
            {
                AirWorld.AirEntry e = kv.Value;
                if (e == null || !e.IsHeli || e.State == null || e.Visuals?.Root == null) continue;
                _damageStale.Remove(kv.Key);

                int tier = DamageTierOf(e.State.hp, HeliSpec.Hp);
                if (tier != 1 && tier != 2)
                {
                    _damageAcc.Remove(kv.Key);
                    continue;
                }
                if (!_damageAcc.TryGetValue(kv.Key, out float[] acc))
                {
                    acc = new float[2];
                    _damageAcc[kv.Key] = acc;
                }

                DamageRates(tier, e.State.hp, HeliSpec.Hp, out float smokeRate, out float fireRate);
                Vector3 engine = e.Visuals.Root.transform.TransformPoint(new Vector3(0f, 2.0f, -0.6f));

                acc[0] += smokeRate * dt;
                int smokeN = Mathf.Min(6, (int)acc[0]);
                acc[0] -= smokeN;
                for (int i = 0; i < smokeN; i++)
                {
                    Color c;
                    if (tier == 2)
                    {
                        float d = UnityEngine.Random.Range(0.06f, 0.15f);
                        c = new Color(d, d * 0.97f, d * 0.93f, 0.78f);
                    }
                    else
                    {
                        float g = UnityEngine.Random.Range(0.74f, 0.9f);
                        c = new Color(g, g, g, 0.5f);
                    }
                    EmitFlipbookBurst(_smokePs, engine, Vector3.up * 1.5f, 1, 1.0f, 2.4f, 1.3f, 2.4f, tier == 2 ? 3.2f : 2.6f, tier == 2 ? 4.8f : 4.0f, c);
                }

                acc[1] += fireRate * dt;
                int fireN = Mathf.Min(6, (int)acc[1]);
                acc[1] -= fireN;
                for (int i = 0; i < fireN; i++)
                {
                    EmitFlipbookBurst(_firePs, engine, Vector3.up * 0.4f, 1, 0.2f, 0.9f, 0.45f, 0.85f, 0.25f, 0.5f, new Color(1f, 0.8f, 0.5f, 0.95f));
                }
            }

            for (int i = 0; i < _damageStale.Count; i++) _damageAcc.Remove(_damageStale[i]);
        }

        private void EmitAirExplosion(Vector3 uPos, float nowSec, float maxRadius, float duration, bool big)
        {
            // VIS-FX-COMBAT: cầu lửa/khói/tia lửa/mảnh/đèn của hệ dùng chung (CombatFx, loại Rocket); slot boom của pool chỉ còn
            // để đếm (renderer tắt), không vẽ quả cầu mờ cũ.
            SpawnBoomVisual(uPos, nowSec, maxRadius, duration, new Color(1f, 0.72f, 0.32f, 0f));
            if (WaterImpact.TryBlast(uPos.x, uPos.y, uPos.z, big ? 8f : 5f)) return;
            CombatFx.Instance.Explode(big ? ExplosionKind.Rocket : ExplosionKind.Grenade, uPos, FxDensity());
        }

        private void SpawnBoomLight(Vector3 uPos, float nowSec, float duration, float peakIntensity, float range)
        {
            ref BoomLightSlot slot = ref _boomLights[_nextBoomLight];
            _nextBoomLight = (_nextBoomLight + 1) % MaxBoomLights;
            slot.Active = true;
            slot.BornSec = nowSec;
            slot.Duration = Mathf.Max(0.05f, duration);
            slot.PeakIntensity = peakIntensity;
            slot.Light.range = range;
            slot.Light.intensity = peakIntensity;
            slot.Light.transform.position = uPos;
            slot.Light.gameObject.SetActive(true);
        }

        private void EmitFlipbookBurst(ParticleSystem ps, Vector3 pos, Vector3 biasDir, int count, float minSpeed, float maxSpeed, float minSize, float maxSize, float minLife, float maxLife, Color color)
        {
            if (ps == null) return;
            if (!ps.isPlaying) ps.Play(false);
            for (int i = 0; i < count; i++)
            {
                Vector3 dir = (UnityEngine.Random.onUnitSphere + biasDir).normalized;
                _emitParams.position = pos;
                _emitParams.velocity = dir * UnityEngine.Random.Range(minSpeed, maxSpeed);
                _emitParams.startSize = UnityEngine.Random.Range(minSize, maxSize);
                _emitParams.startLifetime = UnityEngine.Random.Range(minLife, maxLife);
                _emitParams.rotation = UnityEngine.Random.Range(0f, 360f);
                _emitParams.startColor = color;
                ps.Emit(_emitParams, 1);
            }
        }

        private void EmitSparksBurst(Vector3 pos, Vector3 biasDir, int count, float minSpeed, float maxSpeed, float minSize, float maxSize, float minLife, float maxLife, Color color)
        {
            if (_sparksPs == null) return;
            if (!_sparksPs.isPlaying) _sparksPs.Play(false);
            ParticleSystemRenderer sparksRenderer = _sparksPs.GetComponent<ParticleSystemRenderer>();
            for (int i = 0; i < count; i++)
            {
                Vector3 dir = (UnityEngine.Random.onUnitSphere + biasDir * 0.4f).normalized;
                _emitParams.position = pos;
                _emitParams.velocity = dir * UnityEngine.Random.Range(minSpeed, maxSpeed);
                _emitParams.startSize = UnityEngine.Random.Range(minSize, maxSize);
                _emitParams.startLifetime = UnityEngine.Random.Range(minLife, maxLife);
                _emitParams.startColor = color;
                if (FxRenderGuard.IsValidStretchEmission(_sparksPs, sparksRenderer, _emitParams)) _sparksPs.Emit(_emitParams, 1);
            }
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
            main.maxParticles = maxParticles;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = 1f;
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
            main.maxParticles = maxParticles;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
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
            main.maxParticles = maxParticles;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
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
            if (_flashMat != null) return;
            Shader unlit = ShaderLibrary.ResolveUnlit();
            Shader particle = ShaderLibrary.ResolveParticlesUnlit();
            Shader lit = ShaderLibrary.ResolveLit() ?? unlit;

            _flashMat = new Material(particle) { name = "AirFx_Flash", enableInstancing = true };
            SetColor(_flashMat, new Color(1f, 0.90f, 0.45f, 1f));
            _ownedAssets.Add(_flashMat);

            _tracerMat = new Material(particle) { name = "AirFx_Tracer", enableInstancing = true };
            SetColor(_tracerMat, new Color(1f, 0.88f, 0.55f, 1f));
            _ownedAssets.Add(_tracerMat);

            _flareMat = new Material(particle) { name = "AirFx_Flare", enableInstancing = true };
            SetColor(_flareMat, new Color(1f, 0.95f, 0.75f, 1f));
            _ownedAssets.Add(_flareMat);

            _boomMat = new Material(particle) { name = "AirFx_Boom", enableInstancing = true };
            if (_boomMat.HasProperty("_Surface")) _boomMat.SetFloat("_Surface", 1f);
            if (_boomMat.HasProperty("_SrcBlend")) _boomMat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            if (_boomMat.HasProperty("_DstBlend")) _boomMat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            if (_boomMat.HasProperty("_ZWrite")) _boomMat.SetFloat("_ZWrite", 0f);
            _boomMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            _boomMat.renderQueue = (int)RenderQueue.Transparent;
            SetColor(_boomMat, new Color(1f, 0.55f, 0.16f, 0.75f));
            _ownedAssets.Add(_boomMat);

            _particleMat = new Material(particle) { name = "AirFx_Particle", enableInstancing = true };
            if (_particleMat.HasProperty("_Surface")) _particleMat.SetFloat("_Surface", 1f);
            _particleMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            _particleMat.renderQueue = (int)RenderQueue.Transparent;
            SetColor(_particleMat, Color.white);
            _ownedAssets.Add(_particleMat);

            _debrisFallbackMat = new Material(lit) { name = "AirFx_Debris", enableInstancing = true };
            SetColor(_debrisFallbackMat, Color.white);
            _ownedAssets.Add(_debrisFallbackMat);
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

        private static void SetColor(Material mat, Color c)
        {
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);
            else mat.color = c;
        }

        private int CountActiveFlashes() { int c = 0; for (int i = 0; i < MaxFlashes; i++) if (_flashes[i].Active) c++; return c; }
        private int CountActiveTracers() { int c = 0; for (int i = 0; i < MaxTracers; i++) if (_tracers[i].Active) c++; return c; }
        private int CountActiveFlares() { int c = 0; for (int i = 0; i < MaxFlares; i++) if (_flares[i].Active) c++; return c; }
        private int CountActiveBooms() { int c = 0; for (int i = 0; i < MaxBooms; i++) if (_booms[i].Active) c++; return c; }
    }
}
