using System;
using System.Collections.Generic;
using TenTides.Audio.Detail;
using TenTides.Core;
using TenTides.Core.Combat;
using TenTides.FxGuards;
using TenTides.Settings;
using UnityEngine;
using UnityEngine.Rendering;

namespace TenTides.Weapons
{
    public enum WeaponImpactSurface
    {
        Concrete = 0,
        Wood = 1,
        Metal = 2,
        Dirt = 3,
        Water = 4,
        Sand = 5,
        Mud = 6,
    }

    /// <summary>
    /// Pool toàn bộ hiệu ứng bắn (vệt đạn LineRenderer, lỗ đạn decal, chớp nòng + đèn chớp + khói nòng theo loại súng,
    /// vỏ đạn văng, tia máu, và va chạm theo vật liệu: bê tông/gỗ/kim loại/đất/nước).
    /// Cấp phát trước một lần khi Prewarm(); không Instantiate/Destroy và không cấp phát mỗi khung trong vòng bắn.
    /// </summary>
    public sealed partial class WeaponFxPool : MonoBehaviour
    {
        public const int MaxTracers = 64;
        public const int MaxDecals = DecalPool.MaxDecals;
        public const int MaxCasings = 128;
        public const int MaxWorldFlashes = 16;
        public const int MaxFlashLights = 4;

        private struct TracerSlot
        {
            public bool Active;
            public LineRenderer Line;
            public Vector3 Origin;
            public Vector3 End;
            public float Speed;
            public bool HasBoost;
            public Boost Boost;
            public float BornSec;
            public float FlightSec;
            public float LagSec;
            public float Width;
        }

        private struct CasingSlot
        {
            public bool Active;
            public bool Started;
            public bool Settled;
            public GameObject Go;
            public Vector3 Pos;
            public Vector3 Vel;
            public Vector3 RotDeg;
            public float SpinDeg;
            public float FloorY;
            public float StartAtSec;
            public float RestSec;
            public int Bounces;
            public Vector3 Scale;
            /// <summary>Cỡ cũ (0,75 / 1 / 1,3) cho âm thanh vỏ rơi (DetailRules.IsShotgunShell).</summary>
            public float AudioSize;
        }

        private struct FlashSlot
        {
            public bool Active;
            public GameObject Go;
            public float BornSec;
            public float UntilSec;
            public float BaseScale;
        }

        private struct FlashLightSlot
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
        [SerializeField] private Material sparkMat;
        [SerializeField] private Material muzzleStarMat;
        [SerializeField] private Material splashMat;
        [SerializeField] private Material bloodMistMat;
        [SerializeField] private Material debrisLitMat;
        [SerializeField] private Mesh debrisMesh;
        [SerializeField] private Mesh splinterMesh;
        [SerializeField] private Mesh casingMeshAsset;

        private readonly TracerSlot[] _tracers = new TracerSlot[MaxTracers];
        private readonly CasingSlot[] _casings = new CasingSlot[MaxCasings];
        private readonly FlashSlot[] _flashes = new FlashSlot[MaxWorldFlashes];
        private readonly FlashLightSlot[] _flashLights = new FlashLightSlot[MaxFlashLights];
        private readonly List<UnityEngine.Object> _ownedFallbacks = new List<UnityEngine.Object>();

        private int _nextTracer;
        private int _nextCasing;
        private int _nextFlash;
        private int _nextFlashLight;

        private Transform _tracersRoot;
        private Transform _decalsRoot;
        private DecalPool _decalPool;
        private Transform _casingsRoot;
        private Transform _flashesRoot;
        private Transform _lightsRoot;

        // Shuriken ParticleSystems — tất cả cấp phát trước một lần trong Prewarm().
        private ParticleSystem _muzzleStarPs;
        private ParticleSystem _muzzleSmokePs;
        private ParticleSystem _sparksPs;
        private ParticleSystem _dustPs;
        private ParticleSystem _debrisPs;
        private ParticleSystem _splinterPs;
        private ParticleSystem _splashPs;
        private ParticleSystem _bloodMistPs;
        private ParticleSystem _bloodDropsPs;
        private ParticleSystem.EmitParams _emitParams;

        private Material _tracerMat;
        private Material _bloodMat;
        private Material _casingMat;
        private Material _flashMat;

        private Mesh _quadMesh;
        private Mesh _casingMesh;
        private Mesh _debrisMeshRuntime;
        private Mesh _splinterMeshRuntime;
        private bool _prewarmed;

        public int TotalPooledObjectCount =>
            (_tracersRoot != null ? _tracersRoot.childCount : 0)
            + (_decalsRoot != null ? _decalsRoot.childCount : 0)
            + (_casingsRoot != null ? _casingsRoot.childCount : 0)
            + (_flashesRoot != null ? _flashesRoot.childCount : 0)
            + (_lightsRoot != null ? _lightsRoot.childCount : 0);

        public int ActiveDecalCount => _decalPool != null ? _decalPool.ActiveCount : 0;
        public int ActiveTracerCount => CountActiveTracers();
        public int ActiveCasingCount => CountActiveCasings();
        public int ActiveWorldFlashCount => CountActiveFlashes();
        public WeaponImpactSurface LastImpactSurface { get; private set; } = WeaponImpactSurface.Concrete;
        public string LastMuzzleWeaponClass { get; private set; } = "";
        public ParticleSystem DebrisParticleSystem => _debrisPs;
        public ParticleSystem SplinterParticleSystem => _splinterPs;
        public ParticleSystem SparksParticleSystem => _sparksPs;
        public ParticleSystem DustParticleSystem => _dustPs;
        public ParticleSystem SplashParticleSystem => _splashPs;

        private void OnDestroy()
        {
            for (int i = _ownedFallbacks.Count - 1; i >= 0; i--)
            {
                UnityEngine.Object obj = _ownedFallbacks[i];
                if (obj != null)
                {
                    if (Application.isPlaying) Destroy(obj);
                    else DestroyImmediate(obj);
                }
            }
            _ownedFallbacks.Clear();
        }

        public void Initialize(WeaponDatabase db)
        {
            if (db != null)
            {
                _tracerMat = db.tracerMaterial;
                _bloodMat = db.bloodMaterial;
                _casingMat = db.casingMaterial;
                _flashMat = db.muzzleFlashMaterial;
            }
            Prewarm();
        }

        public void Prewarm()
        {
            if (_prewarmed)
            {
                return;
            }
            _prewarmed = true;

            EnsureFallbackMaterials();
            EnsureSharedMeshes();

            _tracersRoot = CreateGroup("Pool_Tracers");
            _decalsRoot = CreateGroup("Pool_Decals");
            _casingsRoot = CreateGroup("Pool_Casings");
            _flashesRoot = CreateGroup("Pool_WorldFlashes");
            _lightsRoot = CreateGroup("Pool_MuzzleLights");

            for (int i = 0; i < MaxTracers; i++)
            {
                var go = new GameObject($"Tracer_{i}");
                go.transform.SetParent(_tracersRoot, false);
                var lr = go.AddComponent<LineRenderer>();
                lr.positionCount = 2;
                lr.useWorldSpace = true;
                lr.shadowCastingMode = ShadowCastingMode.Off;
                lr.receiveShadows = false;
                lr.numCapVertices = 0;
                lr.sharedMaterial = _tracerMat;
                lr.startColor = new Color(1f, 0.94f, 0.70f, 1f);
                lr.endColor = new Color(1f, 0.68f, 0.22f, 0.08f);
                go.SetActive(false);
                _tracers[i].Line = lr;
            }

            _decalPool = _decalsRoot.gameObject.AddComponent<DecalPool>();
            _decalPool.Prewarm(DecalLibrary.Active);

            for (int i = 0; i < MaxCasings; i++)
            {
                var go = new GameObject($"Casing_{i}");
                go.transform.SetParent(_casingsRoot, false);
                var mf = go.AddComponent<MeshFilter>();
                mf.sharedMesh = _casingMesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = _casingMat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                go.SetActive(false);
                _casings[i].Go = go;
            }

            for (int i = 0; i < MaxWorldFlashes; i++)
            {
                var go = new GameObject($"Flash_{i}");
                go.transform.SetParent(_flashesRoot, false);
                var mf = go.AddComponent<MeshFilter>();
                mf.sharedMesh = _quadMesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = _flashMat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                go.SetActive(false);
                _flashes[i].Go = go;
            }

            for (int i = 0; i < MaxFlashLights; i++)
            {
                var go = new GameObject($"MuzzleLight_{i}");
                go.transform.SetParent(_lightsRoot, false);
                var light = go.AddComponent<Light>();
                light.type = LightType.Point;
                light.color = new Color(1f, 0.72f, 0.36f, 1f);
                light.range = 10f;
                light.intensity = 0f;
                light.shadows = LightShadows.None;
                go.SetActive(false);
                _flashLights[i].Light = light;
            }

            Material useSmoke = smokeMat != null ? smokeMat : _bloodMat;
            Material useDust = dustMat != null ? dustMat : useSmoke;
            Material useSpark = sparkMat != null ? sparkMat : _tracerMat;
            Material useMuzzleStar = muzzleStarMat != null ? muzzleStarMat : _flashMat;
            Material useSplash = splashMat != null ? splashMat : useDust;
            Material useBloodMist = bloodMistMat != null ? bloodMistMat : _bloodMat;
            Material useDebrisLit = debrisLitMat != null ? debrisLitMat : _casingMat;

            _muzzleStarPs = CreateBillboardPs("Pool_MuzzleStarPs", useMuzzleStar, 64, 0.25f, 0.75f, 0f, drag: 0f, gridX: 2, gridY: 2, randomTile: true, fadeAlpha: true);
            _muzzleSmokePs = CreateBillboardPs("Pool_MuzzleSmokePs", useSmoke, 128, 0.14f, 0.36f, -0.06f, drag: 2.8f, gridX: 4, gridY: 4, randomTile: false, fadeAlpha: true, growEndScale: 2.6f);
            _sparksPs = CreateStretchedPs("Pool_ImpactSparksPs", useSpark, 384, 0.03f, 0.06f, 1.45f, lengthScale: 0.4f, velocityScale: 0.045f);
            _dustPs = CreateBillboardPs("Pool_ImpactDustPs", useDust, 384, 0.22f, 0.55f, -0.04f, drag: 2.4f, gridX: 4, gridY: 4, randomTile: false, fadeAlpha: true, growEndScale: 2.3f);
            SmokeSoftSetup(); // hook SMOKE (WeaponFxPool.Smoke.cs): khói đầu nòng + bụi trúng đạn thêm luồng Tangent cho normal map
            _debrisPs = CreateMeshPs("Pool_ImpactDebrisPs", useDebrisLit, _debrisMeshRuntime, 256, 0.04f, 0.11f, 2.2f);
            _splinterPs = CreateMeshPs("Pool_ImpactSplinterPs", useDebrisLit, _splinterMeshRuntime, 192, 0.06f, 0.14f, 1.9f);
            _splashPs = CreateBillboardPs("Pool_WaterSplashPs", useSplash, 256, 0.24f, 0.65f, 1.5f, drag: 1.4f, gridX: 4, gridY: 4, randomTile: false, fadeAlpha: true, growEndScale: 1.8f);
            _bloodMistPs = CreateBillboardPs("Pool_BloodMistPs", useBloodMist, 192, 0.18f, 0.38f, 0.12f, drag: 3.2f, gridX: 2, gridY: 2, randomTile: true, fadeAlpha: true, growEndScale: 2.1f);
            _bloodDropsPs = CreateStretchedPs("Pool_BloodDropsPs", useBloodMist, 320, 0.025f, 0.055f, 1.5f, lengthScale: 0.5f, velocityScale: 0.03f);
            MuzzleLayersSetup(); // VIS-FX-COMBAT (WeaponFxPool.Muzzle.cs): lửa nòng nhiều lớp, góc 1 trên layer viewmodel
            CasingSetup(); // VIS-FX-COMBAT (WeaponFxPool.Casings.cs): vỏ đạn đúng cỡ, đồng thau PBR
            TracerSetup(); // VIS-FX-COMBAT (WeaponFxPool.Tracers.cs): vệt lõi trắng + quầng, rộng theo pixel
            EnsureCrispDrops(); // dựng ngay (không đợi phát đầu) để MapPrewarm thấy vật liệu
            EnsureMudDecalPool();
        }

        public static WeaponImpactSurface SurfaceForDecal(DecalKind kind)
        {
            switch (kind)
            {
                case DecalKind.BulletWood: return WeaponImpactSurface.Wood;
                case DecalKind.BulletMetal: return WeaponImpactSurface.Metal;
                case DecalKind.BulletSand: return WeaponImpactSurface.Sand;
                case DecalKind.BulletMud: return WeaponImpactSurface.Mud;
                case DecalKind.BulletDirt: return WeaponImpactSurface.Dirt;
                default: return WeaponImpactSurface.Concrete;
            }
        }

        public static WeaponImpactSurface SurfaceForMat(string boxMat)
        {
            if (string.Equals(boxMat, "water", StringComparison.OrdinalIgnoreCase))
            {
                return WeaponImpactSurface.Water;
            }
            if (string.Equals(boxMat, "sandbag", StringComparison.OrdinalIgnoreCase))
            {
                return WeaponImpactSurface.Dirt;
            }
            return SurfaceForDecal(WeaponController.BulletDecalForMat(boxMat));
        }

        public static string AudioGroupForSurface(WeaponImpactSurface surface)
        {
            switch (surface)
            {
                case WeaponImpactSurface.Wood: return "impact_wood";
                case WeaponImpactSurface.Metal: return "impact_metal";
                case WeaponImpactSurface.Sand: return "impact_sand";
                case WeaponImpactSurface.Mud: return "impact_mud";
                case WeaponImpactSurface.Dirt: return "impact_dirt";
                case WeaponImpactSurface.Water: return "impact_water";
                default: return "impact_concrete";
            }
        }

        public void SpawnTracer(Vector3 origin, Vector3 end, float speed, float nowSec, bool mine, Boost? boost = null)
        {
            float width = mine ? 0.026f : 0.040f;
            if (!FxRenderGuard.IsValidTracer(origin, end, speed, width, nowSec, FxGuardSource.WeaponTracer, out float len)) return;
            if (!_prewarmed) Prewarm();
            if (len < 0.05f || speed <= 1f) return;
            if (!PassTracerGate(mine, boost.HasValue))
            {
                TracersSkipped++; // VIS-FX-COMBAT: không phải viên vạch (WeaponFxPool.Tracers.cs)
                return;
            }

            ref TracerSlot slot = ref _tracers[_nextTracer];
            _nextTracer = (_nextTracer + 1) % MaxTracers;

            slot.Active = true;
            slot.Origin = origin;
            slot.End = end;
            slot.Speed = speed;
            slot.HasBoost = boost.HasValue;
            slot.Boost = boost ?? default;
            slot.BornSec = nowSec;
            slot.FlightSec = TracerFlightSec(speed, len, boost); // B-GUN-1: lực cản (WeaponFxPool.Impacts.cs)
            float streak = Mathf.Min(len, Mathf.Clamp(speed * 0.016f, 4f, 14f));
            slot.LagSec = streak / speed;
            slot.Width = width;

            slot.Line.startWidth = slot.Width;
            slot.Line.endWidth = slot.Width * 0.5f;
            slot.Line.SetPosition(0, origin);
            slot.Line.SetPosition(1, origin);
            slot.Line.gameObject.SetActive(true);
        }

        /// <summary>Chớp lửa đầu nòng đầy đủ: khác nhau giữa súng ngắn/SMG, súng trường/LMG, bắn tỉa/shotgun, kèm khói mỏng và đèn chớp.</summary>
        public void SpawnMuzzleFx(Vector3 pos, Vector3 dir, string weaponClass, bool firstPerson, bool flashless, float nowSec)
        {
            if (!_prewarmed) Prewarm();
            LastMuzzleWeaponClass = weaponClass ?? "";

            Vector3 fwd = dir.sqrMagnitude > 1e-6f ? dir.normalized : Vector3.forward;
            Vector3 right = Vector3.Cross(Vector3.up, fwd);
            if (right.sqrMagnitude < 1e-4f) right = Vector3.right;
            right.Normalize();
            Vector3 up = Vector3.Cross(fwd, right);
            ArmTracerGate(weaponClass); // VIS-FX-COMBAT: các SpawnTracer ngay sau thuộc phát này (lọc viên vạch)
            if (EmitMuzzleLayers(pos, fwd, right, up, weaponClass ?? "", firstPerson, flashless, nowSec)) return; // VIS-FX-COMBAT (WeaponFxPool.Muzzle.cs)

            bool isHeavy = weaponClass == "sniper" || weaponClass == "shotgun" || weaponClass == "dmr";
            bool isLight = weaponClass == "pistol" || weaponClass == "smg";

            float flashScale = isHeavy ? 0.52f : (isLight ? 0.22f : 0.34f);
            float lightIntensity = isHeavy ? 14f : (isLight ? 6f : 9.5f);
            float lightRange = isHeavy ? 14f : (isLight ? 7f : 10f);

            if (!flashless)
            {
                if (!firstPerson)
                {
                    SpawnWorldFlash(pos, nowSec, flashScale);
                    if (_muzzleStarPs != null)
                    {
                        EmitMuzzleStar(pos + fwd * 0.08f, fwd, flashScale);
                        if (isHeavy)
                        {
                            EmitMuzzleStar(pos + fwd * 0.06f + right * 0.10f, right, flashScale * 0.65f);
                            EmitMuzzleStar(pos + fwd * 0.06f - right * 0.10f, -right, flashScale * 0.65f);
                        }
                    }
                }

                SpawnMuzzleLight(pos + fwd * 0.15f, nowSec, lightIntensity, lightRange);

                if (_sparksPs != null)
                {
                    ParticleSystemRenderer sparksRenderer = _sparksPs.GetComponent<ParticleSystemRenderer>();
                    int sparkCount = isHeavy ? 6 : (isLight ? 2 : 4);
                    float minSp = isHeavy ? 5f : 3f;
                    float maxSp = isHeavy ? 11f : 7f;
                    for (int i = 0; i < sparkCount; i++)
                    {
                        Vector3 cone = (fwd + right * UnityEngine.Random.Range(-0.35f, 0.35f) + up * UnityEngine.Random.Range(-0.25f, 0.25f)).normalized;
                        _emitParams.position = pos + fwd * 0.05f;
                        _emitParams.velocity = cone * UnityEngine.Random.Range(minSp, maxSp);
                        _emitParams.startSize = UnityEngine.Random.Range(0.018f, 0.036f);
                        _emitParams.startLifetime = UnityEngine.Random.Range(0.05f, 0.12f);
                        _emitParams.startColor = new Color(1f, 0.78f, 0.35f, 1f);
                        if (FxRenderGuard.IsValidStretchEmission(_sparksPs, sparksRenderer, _emitParams)) _sparksPs.Emit(_emitParams, 1);
                    }
                }
            }

            if (_muzzleSmokePs != null)
            {
                int smokeCount = isHeavy ? 4 : (isLight ? 1 : 2);
                if (flashless) smokeCount = Mathf.Max(1, smokeCount - 1);
                for (int i = 0; i < smokeCount; i++)
                {
                    Vector3 puffPos = pos + fwd * (0.08f + i * 0.08f) + UnityEngine.Random.insideUnitSphere * 0.03f;
                    Vector3 puffVel = fwd * UnityEngine.Random.Range(1.0f, isHeavy ? 2.6f : 1.8f)
                        + Vector3.up * UnityEngine.Random.Range(0.25f, 0.65f)
                        + right * UnityEngine.Random.Range(-0.35f, 0.35f);
                    _emitParams.position = puffPos;
                    _emitParams.velocity = puffVel;
                    _emitParams.startSize = (isHeavy ? 0.20f : (isLight ? 0.10f : 0.14f)) * UnityEngine.Random.Range(0.85f, 1.25f);
                    _emitParams.startLifetime = UnityEngine.Random.Range(0.45f, isHeavy ? 0.95f : 0.70f);
                    _emitParams.rotation = UnityEngine.Random.Range(0f, 360f);
                    _emitParams.startColor = new Color(0.76f, 0.76f, 0.78f, flashless ? 0.18f : 0.26f);
                    _muzzleSmokePs.Emit(_emitParams, 1);
                }
            }
        }

        /// <summary>Lỗ đạn decal theo vật liệu bề mặt.</summary>
        public void SpawnDecal(Vector3 point, Vector3 normal, float size = 0.14f, DecalKind kind = DecalKind.BulletConcrete)
        {
            if (!_prewarmed) Prewarm();
            _decalPool.Spawn(kind, point, normal, size);
        }

        /// <summary>Hiệu ứng trúng bề mặt theo đúng vật liệu: bê tông / gỗ / kim loại / đất / nước.</summary>
        public void SpawnSurfaceImpact(Vector3 point, Vector3 normal, WeaponImpactSurface surface, int countScale = 1)
        {
            if (!_prewarmed) Prewarm();
            LastImpactSurface = surface;

            if (normal.sqrMagnitude < 1e-6f) normal = Vector3.up;
            normal.Normalize();
            int scale = Mathf.Clamp(countScale, 1, 3);

            switch (surface)
            {
                case WeaponImpactSurface.Metal:
                    EmitDustCloud(point, normal, 2 * scale, new Color(0.55f, 0.56f, 0.58f, 0.38f), 0.18f, 0.34f, 0.35f, 0.65f, 0.8f, 2.2f);
                    EmitSparksBurst(point, normal, 10 * scale, 3.0f, 8.5f, 0.022f, 0.045f, 0.14f, 0.34f, new Color(1f, 0.76f, 0.32f, 1f));
                    break;

                case WeaponImpactSurface.Wood:
                    EmitDustCloud(point, normal, 3 * scale, new Color(0.62f, 0.48f, 0.32f, 0.46f), 0.20f, 0.42f, 0.45f, 0.85f, 0.9f, 2.5f);
                    EmitMeshBurst(_splinterPs, point, normal, 6 * scale, 1.8f, 4.8f, 0.06f, 0.13f, 0.45f, 0.95f, new Color(0.72f, 0.54f, 0.34f, 1f));
                    break;

                case WeaponImpactSurface.Dirt:
                    EmitDustCloud(point, normal, 5 * scale, new Color(0.52f, 0.42f, 0.30f, 0.56f), 0.28f, 0.58f, 0.65f, 1.25f, 1.0f, 3.2f);
                    EmitMeshBurst(_debrisPs, point, normal, 7 * scale, 2.2f, 5.5f, 0.035f, 0.085f, 0.50f, 1.05f, new Color(0.32f, 0.25f, 0.18f, 1f));
                    break;

                case WeaponImpactSurface.Sand:
                    EmitSandImpact(point, normal, scale);
                    break;

                case WeaponImpactSurface.Mud:
                    EmitMudImpact(point, normal, scale);
                    break;

                case WeaponImpactSurface.Water:
                    EmitWaterSplash(point, 8 * scale);
                    break;

                default: // Concrete
                    EmitDustCloud(point, normal, 4 * scale, new Color(0.70f, 0.68f, 0.64f, 0.52f), 0.24f, 0.50f, 0.55f, 1.05f, 0.9f, 2.8f);
                    EmitMeshBurst(_debrisPs, point, normal, 5 * scale, 2.0f, 5.2f, 0.035f, 0.08f, 0.50f, 0.95f, new Color(0.58f, 0.56f, 0.52f, 1f));
                    EmitSparksBurst(point, normal, 2 * scale, 2.0f, 5.0f, 0.02f, 0.038f, 0.10f, 0.20f, new Color(1f, 0.80f, 0.45f, 0.95f));
                    break;
            }
        }

        public void SpawnImpactSparks(Vector3 point, Vector3 normal, int count = 5)
        {
            if (!_prewarmed) Prewarm();
            if (normal.sqrMagnitude < 1e-6f) normal = Vector3.up;
            normal.Normalize();
            EmitSparksBurst(point, normal, count, 2.0f, 6.0f, 0.025f, 0.05f, 0.14f, 0.28f, new Color(1f, 0.78f, 0.38f, 1f));
        }

        public void SpawnBlood(Vector3 point, Vector3 bulletDir, bool headshot)
        {
            if (!_prewarmed) Prewarm();
            Vector3 dir = bulletDir.sqrMagnitude > 1e-6f ? bulletDir.normalized : Vector3.forward;
            // W24 gore: decal máu trên người (in lên mặt lính) đã bỏ; vệt lên tường/đất do SpawnBloodGore.

            if (_bloodMistPs != null)
            {
                int mistCount = headshot ? 4 : 2;
                for (int i = 0; i < mistCount; i++)
                {
                    _emitParams.position = point + dir * (i * 0.06f);
                    _emitParams.velocity = dir * UnityEngine.Random.Range(0.5f, 1.8f) + UnityEngine.Random.insideUnitSphere * 0.45f;
                    _emitParams.startSize = UnityEngine.Random.Range(0.16f, headshot ? 0.34f : 0.26f);
                    _emitParams.startLifetime = UnityEngine.Random.Range(0.22f, 0.38f);
                    _emitParams.rotation = UnityEngine.Random.Range(0f, 360f);
                    _emitParams.startColor = Lit(new Color(0.58f, 0.03f, 0.03f, 0.88f));
                    _bloodMistPs.Emit(_emitParams, 1);
                }
            }

            if (_bloodDropsPs != null)
            {
                ParticleSystemRenderer dropsRenderer = _bloodDropsPs.GetComponent<ParticleSystemRenderer>();
                int count = headshot ? 16 : 10;
                for (int i = 0; i < count; i++)
                {
                    bool back = i < 2;
                    Vector3 spread = back
                        ? (-dir * UnityEngine.Random.Range(1.0f, 2.4f) + UnityEngine.Random.insideUnitSphere * 0.9f)
                        : (dir * UnityEngine.Random.Range(2.0f, 5.5f) + UnityEngine.Random.insideUnitSphere * 1.3f);
                    _emitParams.position = point;
                    _emitParams.velocity = spread;
                    _emitParams.startSize = UnityEngine.Random.Range(0.025f, headshot ? 0.06f : 0.045f);
                    _emitParams.startLifetime = UnityEngine.Random.Range(0.25f, 0.55f);
                    _emitParams.startColor = new Color(0.52f, 0.02f, 0.02f, 0.95f);
                    if (FxRenderGuard.IsValidStretchEmission(_bloodDropsPs, dropsRenderer, _emitParams)) _bloodDropsPs.Emit(_emitParams, 1);
                }
            }
        }

        public void SpawnCasing(Vector3 pos, Vector3 ejectRight, Vector3 fwd, float delaySec, float size, float nowSec)
        {
            if (!_prewarmed) Prewarm();
            ref CasingSlot slot = ref _casings[_nextCasing];
            _nextCasing = (_nextCasing + 1) % MaxCasings;

            int slotIndex = (_nextCasing + MaxCasings - 1) % MaxCasings;
            // VIS-FX-COMBAT: văng nhanh hơn (2,4–3,6 m/s sang phải, 1–1,9 m/s lên) như cửa nhả vỏ thật.
            float sp = 2.4f + UnityEngine.Random.value * 1.2f;
            slot.Active = true;
            slot.Started = false;
            slot.Settled = false;
            slot.Pos = pos;
            slot.Vel = ejectRight * sp + fwd * (UnityEngine.Random.value * 0.5f - 0.35f) + Vector3.up * (1.0f + UnityEngine.Random.value * 0.9f);
            slot.RotDeg = new Vector3(UnityEngine.Random.value * 360f, UnityEngine.Random.value * 360f, 0f);
            slot.SpinDeg = (18f + UnityEngine.Random.value * 20f) * Mathf.Rad2Deg;
            slot.FloorY = pos.y - 1.5f;
            slot.StartAtSec = nowSec + delaySec;
            slot.RestSec = 0f;
            slot.Bounces = 0;
            // VIS-FX-COMBAT (WeaponFxPool.Casings.cs): cỡ thật theo loại đạn của phát (SetShotAmmo) hoặc lớp súng.
            CasingCaliber cal = CaliberFor(_shotAmmo, _shotAmmoClass ?? LastMuzzleWeaponClass, size);
            LastCasingCaliber = cal;
            slot.Scale = ApplyCaliber(slotIndex, in cal);
            slot.AudioSize = cal.Form == CasingForm.Shotshell ? 1.3f : size;
            slot.Go.SetActive(false);
        }

        public void SpawnWorldFlash(Vector3 pos, float nowSec, float scale = 0.28f)
        {
            if (!_prewarmed) Prewarm();
            ref FlashSlot slot = ref _flashes[_nextFlash];
            _nextFlash = (_nextFlash + 1) % MaxWorldFlashes;

            slot.Active = true;
            slot.BornSec = nowSec;
            slot.UntilSec = nowSec + 0.055f;
            slot.BaseScale = scale;
            slot.Go.transform.position = pos;
            slot.Go.transform.localScale = Vector3.one * scale;
            slot.Go.transform.rotation = Quaternion.Euler(0f, UnityEngine.Random.value * 360f, UnityEngine.Random.value * 360f);
            slot.Go.SetActive(true);
        }

        public void Step(float nowSec, float dt, Vector3 camPos, int worldMask)
        {
            if (!_prewarmed) return;
            float clampedDt = Mathf.Min(dt, 0.05f);
            _tracerGateArmed = false; // VIS-FX-COMBAT: lọc viên vạch chỉ áp cho SpawnTracer ngay sau SpawnMuzzleFx
            UpdateTracerPixelScale();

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

                Vector3 head = TracerPosAt(in t, age);
                Vector3 tail = TracerPosAt(in t, age - t.LagSec);
                if (!FxRenderGuard.IsValidTracerEndpoints(tail, head, FxGuardSource.WeaponTracer))
                {
                    t.Active = false;
                    t.Line.gameObject.SetActive(false);
                    continue;
                }

                if (!StepTracerWidth(ref t, camPos, tail, head))
                {
                    t.Active = false;
                    t.Line.gameObject.SetActive(false);
                    continue;
                }

                t.Line.SetPosition(0, tail);
                t.Line.SetPosition(1, head);
            }

            for (int i = 0; i < MaxWorldFlashes; i++)
            {
                ref FlashSlot f = ref _flashes[i];
                if (!f.Active) continue;
                if (nowSec >= f.UntilSec)
                {
                    f.Active = false;
                    f.Go.SetActive(false);
                    continue;
                }

                Vector3 toCam = camPos - f.Go.transform.position;
                if (toCam.sqrMagnitude > 1e-4f)
                {
                    f.Go.transform.rotation = Quaternion.LookRotation(-toCam.normalized) * Quaternion.Euler(0f, 0f, (i * 53f) % 360f);
                }
                float u = Mathf.Clamp01((nowSec - f.BornSec) / Mathf.Max(0.01f, f.UntilSec - f.BornSec));
                f.Go.transform.localScale = Vector3.one * (f.BaseScale * (1.15f - 0.55f * u));
            }

            for (int i = 0; i < MaxFlashLights; i++)
            {
                ref FlashLightSlot l = ref _flashLights[i];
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

            for (int i = 0; i < MaxCasings; i++)
            {
                ref CasingSlot c = ref _casings[i];
                if (!c.Active || nowSec < c.StartAtSec) continue;

                if (!c.Started)
                {
                    c.Started = true;
                    if (Physics.Raycast(c.Pos, Vector3.down, out RaycastHit hit, 50f, worldMask, QueryTriggerInteraction.Ignore))
                    {
                        c.FloorY = hit.point.y;
                    }
                    c.Go.transform.localScale = c.Scale;
                    c.Go.SetActive(true);
                }

                if (c.Settled)
                {
                    c.RestSec += clampedDt;
                    if (c.RestSec > 12f)
                    {
                        c.Active = false;
                        c.Go.SetActive(false);
                    }
                    continue;
                }

                c.Vel.y -= 9.8f * clampedDt;
                c.Pos += c.Vel * clampedDt;
                float damp = Mathf.Exp(-clampedDt * 0.4f);
                c.Vel.x *= damp;
                c.Vel.z *= damp;
                c.RotDeg.x += c.SpinDeg * clampedDt;
                c.RotDeg.z += c.SpinDeg * 0.6f * clampedDt;

                float r = CasingRadius(in c.Scale);
                if (c.Pos.y < c.FloorY + r)
                {
                    c.Pos.y = c.FloorY + r;
                    c.Bounces++;
                    if (c.Bounces == 1) DetailSfxHooks.CasingDrop(c.Pos, DetailRules.IsShotgunShell(c.AudioSize)); // âm thanh: vỏ đạn rơi (B-AUD-8)
                    c.Vel.y = Mathf.Abs(c.Vel.y) * 0.35f;
                    c.Vel.x *= 0.5f;
                    c.Vel.z *= 0.5f;
                    c.SpinDeg *= 0.5f;
                    if (c.Vel.y < 0.4f || c.Bounces > 3)
                    {
                        c.Settled = true;
                        c.RestSec = 0.001f;
                        c.RotDeg.x = 90f;
                        c.RotDeg.z = 0f;
                    }
                }

                c.Go.transform.SetPositionAndRotation(c.Pos, Quaternion.Euler(c.RotDeg));
            }
        }

        private void SpawnMuzzleLight(Vector3 pos, float nowSec, float peakIntensity, float range)
        {
            ref FlashLightSlot slot = ref _flashLights[_nextFlashLight];
            _nextFlashLight = (_nextFlashLight + 1) % MaxFlashLights;

            slot.Active = true;
            slot.BornSec = nowSec;
            slot.Duration = 0.055f;
            slot.PeakIntensity = peakIntensity;
            slot.Light.transform.position = pos;
            slot.Light.range = range;
            slot.Light.intensity = peakIntensity;
            slot.Light.gameObject.SetActive(true);
        }

        private void EmitMuzzleStar(Vector3 pos, Vector3 dir, float scale)
        {
            if (_muzzleStarPs == null) return;
            if (!_muzzleStarPs.isPlaying) _muzzleStarPs.Play(false);
            _emitParams.position = pos;
            _emitParams.velocity = dir * 0.5f;
            _emitParams.startSize = scale * UnityEngine.Random.Range(0.85f, 1.25f);
            _emitParams.startLifetime = UnityEngine.Random.Range(0.042f, 0.068f);
            _emitParams.rotation = UnityEngine.Random.Range(0f, 360f);
            _emitParams.startColor = new Color(1f, 0.9f, 0.65f, 1f);
            _muzzleStarPs.Emit(_emitParams, 1);
        }

        private void EmitDustCloud(Vector3 point, Vector3 normal, int count, Color color, float minSize, float maxSize, float minLife, float maxLife, float minSpeed, float maxSpeed)
        {
            if (_dustPs == null) return;
            if (!_dustPs.isPlaying) _dustPs.Play(false);
            for (int i = 0; i < count; i++)
            {
                Vector3 v = (normal + UnityEngine.Random.insideUnitSphere * 0.65f).normalized * UnityEngine.Random.Range(minSpeed, maxSpeed);
                _emitParams.position = point + normal * 0.04f;
                _emitParams.velocity = v;
                _emitParams.startSize = UnityEngine.Random.Range(minSize, maxSize);
                _emitParams.startLifetime = UnityEngine.Random.Range(minLife, maxLife);
                _emitParams.rotation = UnityEngine.Random.Range(0f, 360f);
                _emitParams.startColor = color;
                _dustPs.Emit(_emitParams, 1);
            }
        }

        private void EmitSparksBurst(Vector3 point, Vector3 normal, int count, float minSpeed, float maxSpeed, float minSize, float maxSize, float minLife, float maxLife, Color color)
        {
            if (_sparksPs == null) return;
            if (!_sparksPs.isPlaying) _sparksPs.Play(false);
            ParticleSystemRenderer sparksRenderer = _sparksPs.GetComponent<ParticleSystemRenderer>();
            for (int i = 0; i < count; i++)
            {
                Vector3 v = (normal * 0.8f + UnityEngine.Random.insideUnitSphere * 0.85f).normalized * UnityEngine.Random.Range(minSpeed, maxSpeed);
                _emitParams.position = point + normal * 0.02f;
                _emitParams.velocity = v;
                _emitParams.startSize = UnityEngine.Random.Range(minSize, maxSize);
                _emitParams.startLifetime = UnityEngine.Random.Range(minLife, maxLife);
                _emitParams.startColor = color;
                if (FxRenderGuard.IsValidStretchEmission(_sparksPs, sparksRenderer, _emitParams)) _sparksPs.Emit(_emitParams, 1);
            }
        }

        private void EmitMeshBurst(ParticleSystem ps, Vector3 point, Vector3 normal, int count, float minSpeed, float maxSpeed, float minSize, float maxSize, float minLife, float maxLife, Color baseColor)
        {
            if (ps == null) return;
            if (!ps.isPlaying) ps.Play(false);
            for (int i = 0; i < count; i++)
            {
                Vector3 v = (normal + Vector3.up * 0.35f + UnityEngine.Random.insideUnitSphere * 0.75f).normalized * UnityEngine.Random.Range(minSpeed, maxSpeed);
                float shade = UnityEngine.Random.Range(0.78f, 1.12f);
                _emitParams.position = point + normal * 0.04f;
                _emitParams.velocity = v;
                _emitParams.startSize = UnityEngine.Random.Range(minSize, maxSize);
                _emitParams.startLifetime = UnityEngine.Random.Range(minLife, maxLife);
                _emitParams.rotation3D = new Vector3(UnityEngine.Random.Range(0f, 360f), UnityEngine.Random.Range(0f, 360f), UnityEngine.Random.Range(0f, 360f));
                _emitParams.startColor = new Color(baseColor.r * shade, baseColor.g * shade, baseColor.b * shade, 1f);
                ps.Emit(_emitParams, 1);
            }
        }

        private void EmitWaterSplash(Vector3 point, int count)
        {
            if (_splashPs == null) return;
            if (!_splashPs.isPlaying) _splashPs.Play(false);
            for (int i = 0; i < count; i++)
            {
                bool column = i < (count * 2) / 3;
                Vector3 v = column
                    ? new Vector3(UnityEngine.Random.Range(-0.8f, 0.8f), UnityEngine.Random.Range(3.2f, 6.8f), UnityEngine.Random.Range(-0.8f, 0.8f))
                    : new Vector3(UnityEngine.Random.Range(-2.5f, 2.5f), UnityEngine.Random.Range(0.4f, 1.4f), UnityEngine.Random.Range(-2.5f, 2.5f));
                _emitParams.position = point + Vector3.up * 0.05f;
                _emitParams.velocity = v;
                _emitParams.startSize = column ? UnityEngine.Random.Range(0.22f, 0.48f) : UnityEngine.Random.Range(0.35f, 0.65f);
                _emitParams.startLifetime = column ? UnityEngine.Random.Range(0.45f, 0.85f) : UnityEngine.Random.Range(0.55f, 0.95f);
                _emitParams.rotation = UnityEngine.Random.Range(0f, 360f);
                _emitParams.startColor = new Color(0.90f, 0.96f, 1f, 0.86f);
                _splashPs.Emit(_emitParams, 1);
            }
        }

        private static Vector3 TracerPosAt(in TracerSlot t, float tau)
        {
            float tt = Mathf.Clamp(tau, 0f, t.FlightSec);
            if (!t.HasBoost) return TracerPosDrag(in t, tt); // B-GUN-1: đường đạn có cản (WeaponFxPool.Impacts.cs)
            float k;
            if (t.HasBoost)
            {
                float len = Vector3.Distance(t.Origin, t.End);
                k = len > 1e-4f ? Mathf.Clamp01((float)BulletPhysics.FlightDistance(t.Speed, tt, t.Boost) / len) : 1f;
            }
            else
            {
                k = t.FlightSec > 1e-5f ? Mathf.Clamp01(tt / t.FlightSec) : 1f;
            }

            Vector3 p = Vector3.Lerp(t.Origin, t.End, k);
            p.y += 0.5f * (float)BulletPhysics.BulletGravity * tt * (t.FlightSec - tt);
            return p;
        }

        private Transform CreateGroup(string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            return go.transform;
        }

        private ParticleSystem CreateBillboardPs(
            string name,
            Material mat,
            int maxParticles,
            float minSize,
            float maxSize,
            float gravityMod,
            float drag,
            int gridX,
            int gridY,
            bool randomTile,
            bool fadeAlpha,
            float growEndScale = 1f)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.maxParticles = maxParticles;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = gravityMod;
            main.startSize = new ParticleSystem.MinMaxCurve(minSize, maxSize);
            var emission = ps.emission;
            emission.enabled = false;
            var shape = ps.shape;
            shape.enabled = false;

            if (drag > 0f)
            {
                var limitVel = ps.limitVelocityOverLifetime;
                limitVel.enabled = true;
                limitVel.dampen = Mathf.Clamp01(drag * 0.08f);
                limitVel.limit = 12f;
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
                if (randomTile)
                {
                    texSheet.frameOverTime = new ParticleSystem.MinMaxCurve(0f);
                    texSheet.startFrame = new ParticleSystem.MinMaxCurve(0f, 0.99f);
                }
                else
                {
                    texSheet.frameOverTime = new ParticleSystem.MinMaxCurve(0f, 1f);
                }
            }

            if (growEndScale != 1f)
            {
                var sol = ps.sizeOverLifetime;
                sol.enabled = true;
                sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.7f, 1f, growEndScale));
            }

            if (fadeAlpha)
            {
                var col = ps.colorOverLifetime;
                col.enabled = true;
                var grad = new Gradient();
                grad.SetKeys(
                    new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                    new[] { new GradientAlphaKey(0.85f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0f, 1f) });
                col.color = grad;
            }

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            if (renderer != null)
            {
                renderer.renderMode = ParticleSystemRenderMode.Billboard;
                renderer.sharedMaterial = mat;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                if ((gridX > 1 || gridY > 1) && !randomTile)
                {
                    renderer.SetActiveVertexStreams(new List<ParticleSystemVertexStream>
                    {
                        ParticleSystemVertexStream.Position,
                        ParticleSystemVertexStream.Normal,
                        ParticleSystemVertexStream.Color,
                        ParticleSystemVertexStream.UV,
                        ParticleSystemVertexStream.UV2,
                        ParticleSystemVertexStream.AnimBlend
                    });
                }
            }

            ps.Clear(false);
            ps.Play(false);
            return ps;
        }

        private ParticleSystem CreateStretchedPs(
            string name,
            Material mat,
            int maxParticles,
            float minSize,
            float maxSize,
            float gravityMod,
            float lengthScale,
            float velocityScale)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.maxParticles = maxParticles;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = gravityMod;
            main.startSize = new ParticleSystem.MinMaxCurve(minSize, maxSize);
            var emission = ps.emission;
            emission.enabled = false;
            var shape = ps.shape;
            shape.enabled = false;

            var col = ps.colorOverLifetime;
            col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.9f, 0.5f), new GradientAlphaKey(0f, 1f) });
            col.color = grad;

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            if (renderer != null)
            {
                renderer.renderMode = ParticleSystemRenderMode.Stretch;
                renderer.lengthScale = lengthScale;
                renderer.velocityScale = velocityScale;
                renderer.sharedMaterial = mat;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }

            ps.Clear(false);
            ps.Play(false);
            return ps;
        }

        private ParticleSystem CreateMeshPs(string name, Material mat, Mesh mesh, int maxParticles, float minSize, float maxSize, float gravityMod)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.maxParticles = maxParticles;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = gravityMod;
            main.startSize = new ParticleSystem.MinMaxCurve(minSize, maxSize);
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

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            if (renderer != null)
            {
                renderer.renderMode = ParticleSystemRenderMode.Mesh;
                renderer.mesh = mesh;
                renderer.enableGPUInstancing = true;
                renderer.sharedMaterial = mat;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }

            ps.Clear(false);
            ps.Play(false);
            return ps;
        }

        private void EnsureFallbackMaterials()
        {
            Shader unlit = ShaderLibrary.ResolveUnlit();
            Shader partUnlit = ShaderLibrary.ResolveParticlesUnlit();
            Shader lit = ShaderLibrary.ResolveLit();

            if (_tracerMat == null && (partUnlit != null || unlit != null))
            {
                _tracerMat = new Material(partUnlit != null ? partUnlit : unlit) { color = new Color(1f, 0.85f, 0.35f, 1f), enableInstancing = true };
                _ownedFallbacks.Add(_tracerMat);
            }
            if (_bloodMat == null && (partUnlit != null || unlit != null))
            {
                _bloodMat = new Material(partUnlit != null ? partUnlit : unlit) { color = new Color(0.65f, 0.03f, 0.03f, 0.95f), enableInstancing = true };
                _ownedFallbacks.Add(_bloodMat);
            }
            if (_casingMat == null && lit != null)
            {
                _casingMat = new Material(lit) { color = new Color(0.78f, 0.62f, 0.29f, 1f), enableInstancing = true };
                _casingMat.SetFloat("_Metallic", 0.9f);
                _casingMat.SetFloat("_Smoothness", 0.72f);
                _ownedFallbacks.Add(_casingMat);
            }
            if (_flashMat == null && (partUnlit != null || unlit != null))
            {
                _flashMat = new Material(partUnlit != null ? partUnlit : unlit) { color = new Color(1f, 0.72f, 0.25f, 0.9f), enableInstancing = true };
                _ownedFallbacks.Add(_flashMat);
            }
        }

        private void EnsureSharedMeshes()
        {
            if (_quadMesh == null)
            {
                var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
                _quadMesh = q.GetComponent<MeshFilter>().sharedMesh;
                DestroyImmediateOrRuntime(q);
            }

            if (casingMeshAsset != null)
            {
                _casingMesh = casingMeshAsset;
            }
            else if (_casingMesh == null)
            {
                var c = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Mesh src = c.GetComponent<MeshFilter>().sharedMesh;
                _casingMesh = Instantiate(src);
                Vector3[] verts = _casingMesh.vertices;
                for (int i = 0; i < verts.Length; i++)
                {
                    verts[i] = new Vector3(verts[i].x * 0.009f, verts[i].y * 0.0225f, verts[i].z * 0.009f);
                }
                _casingMesh.vertices = verts;
                _casingMesh.RecalculateBounds();
                _ownedFallbacks.Add(_casingMesh);
                DestroyImmediateOrRuntime(c);
            }

            if (debrisMesh != null)
            {
                _debrisMeshRuntime = debrisMesh;
            }
            else if (_debrisMeshRuntime == null)
            {
                var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
                _debrisMeshRuntime = Instantiate(cube.GetComponent<MeshFilter>().sharedMesh);
                _ownedFallbacks.Add(_debrisMeshRuntime);
                DestroyImmediateOrRuntime(cube);
            }

            if (splinterMesh != null)
            {
                _splinterMeshRuntime = splinterMesh;
            }
            else if (_splinterMeshRuntime == null)
            {
                var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
                _splinterMeshRuntime = Instantiate(cube.GetComponent<MeshFilter>().sharedMesh);
                Vector3[] v = _splinterMeshRuntime.vertices;
                for (int i = 0; i < v.Length; i++)
                {
                    v[i] = new Vector3(v[i].x * 0.25f, v[i].y * 0.1f, v[i].z * 1.4f);
                }
                _splinterMeshRuntime.vertices = v;
                _splinterMeshRuntime.RecalculateBounds();
                _ownedFallbacks.Add(_splinterMeshRuntime);
                DestroyImmediateOrRuntime(cube);
            }
        }

        private static void DestroyImmediateOrRuntime(GameObject go)
        {
            if (Application.isPlaying) Destroy(go);
            else DestroyImmediate(go);
        }

        private int CountActiveTracers() { int c = 0; for (int i = 0; i < MaxTracers; i++) if (_tracers[i].Active) c++; return c; }
        private int CountActiveCasings() { int c = 0; for (int i = 0; i < MaxCasings; i++) if (_casings[i].Active) c++; return c; }
        private int CountActiveFlashes() { int c = 0; for (int i = 0; i < MaxWorldFlashes; i++) if (_flashes[i].Active) c++; return c; }
    }
}
