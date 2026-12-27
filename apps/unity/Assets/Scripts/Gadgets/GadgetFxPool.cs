using System;
using System.Collections.Generic;
using TenTides.Audio.Detail;
using TenTides.Core;
using TenTides.Core.Combat;
using TenTides.Core.Gadgets;
using TenTides.Core.MapGen;
using TenTides.Core.Protocol;
using TenTides.Net;
using TenTides.Settings;
using TenTides.WreckSmoke;
using UnityEngine;
using UnityEngine.Rendering;

namespace TenTides.GadgetsView
{
    public struct SpottedMarker
    {
        public string FromId;
        public string TargetId;
        public Vector3 UnityPos;
        public double ExpiresAtSec;
    }

    /// <summary>
    /// Pool hiệu ứng khí tài &amp; vật ném: vỡ bao cát (FxMessage "poof"), tia lửa sửa xe ("repair"),
    /// nổ BoomMessage (M203 / mìn chống tăng / lựu đạn / khói / choáng), tiếng kích mìn (MineClickPayload),
    /// đạn M203 / lựu đạn ném bay cầu vồng và danh sách dấu địch ống nhòm (PingBroadcast "spotted").
    /// Cấp phát trước một lần trong Prewarm().
    /// </summary>
    public sealed class GadgetFxPool : MonoBehaviour
    {
        public const int MaxBlasts = 16;
        public const int MaxProjectiles = 16;
        public const int MaxClickRings = 12;

        private struct BlastSlot
        {
            public bool Active;
            public GameObject Go;
            public Renderer Renderer;
            public float BornSec;
            public float Duration;
            public float MaxRadius;
            public Color BaseColor;
        }

        private struct ProjectileSlot
        {
            public bool Active;
            public bool IsGrenade;
            public ThrownGrenade Grenade;
            public double X, Y, Z;
            public double Vx, Vy, Vz;
            public GameObject Go;
            public float BornSec;
            public float MaxLife;
        }

        private struct ClickRingSlot
        {
            public bool Active;
            public GameObject Go;
            public Renderer Renderer;
            public float BornSec;
            public float Duration;
        }

        private readonly BlastSlot[] _blasts = new BlastSlot[MaxBlasts];
        private readonly ProjectileSlot[] _projectiles = new ProjectileSlot[MaxProjectiles];
        private readonly ClickRingSlot[] _clickRings = new ClickRingSlot[MaxClickRings];
        private readonly List<SpottedMarker> _spotted = new List<SpottedMarker>(16);

        private int _nextBlast;
        private int _nextProj;
        private int _nextRing;

        private Transform _blastsRoot;
        private Transform _projRoot;
        private Transform _ringsRoot;
        private ParticleSystem _dustPs;
        private ParticleSystem _sparksPs;
        private ParticleSystem.EmitParams _emitParams;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        private readonly List<UnityEngine.Object> _ownedAssets = new List<UnityEngine.Object>();
        private Material _blastMat;
        private Material _projMat;
        private Material _ringMat;
        private Material _particleMat;
        private MaterialPropertyBlock _blastMpb;
        private bool _prewarmed;

        public int ActiveBlastCount => CountActiveBlasts();
        public int ActiveProjectileCount => CountActiveProjectiles();
        public int ActiveClickRingCount => CountActiveClickRings();
        public int TotalPooledCount => MaxBlasts + MaxProjectiles + MaxClickRings;
        public IReadOnlyList<SpottedMarker> SpottedMarkers => _spotted;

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
            _blastsRoot = CreateGroup("Pool_GadgetBlasts");
            _projRoot = CreateGroup("Pool_GadgetProjectiles");
            _ringsRoot = CreateGroup("Pool_MineClickRings");

            for (int i = 0; i < MaxBlasts; i++)
            {
                GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                go.name = $"GadgetBlast_{i}";
                DestroyCollider(go.GetComponent<Collider>());
                go.transform.SetParent(_blastsRoot, false);
                var mr = go.GetComponent<MeshRenderer>();
                mr.sharedMaterial = _blastMat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                go.SetActive(false);
                _blasts[i].Go = go;
                _blasts[i].Renderer = mr;
            }

            for (int i = 0; i < MaxProjectiles; i++)
            {
                GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                go.name = $"GadgetProj_{i}";
                DestroyCollider(go.GetComponent<Collider>());
                go.transform.SetParent(_projRoot, false);
                go.transform.localScale = new Vector3(0.14f, 0.14f, 0.22f);
                var mr = go.GetComponent<MeshRenderer>();
                mr.sharedMaterial = _projMat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                go.SetActive(false);
                _projectiles[i].Go = go;
            }

            for (int i = 0; i < MaxClickRings; i++)
            {
                GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                go.name = $"MineClick_{i}";
                DestroyCollider(go.GetComponent<Collider>());
                go.transform.SetParent(_ringsRoot, false);
                var mr = go.GetComponent<MeshRenderer>();
                mr.sharedMaterial = _ringMat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                go.SetActive(false);
                _clickRings[i].Go = go;
                _clickRings[i].Renderer = mr;
            }

            _dustPs = CreateParticleSystem("Pool_GadgetDust", _particleMat, 256, 0.35f, 1.4f, 0.35f);
            SetupSoftSmoke(_dustPs);
            _sparksPs = CreateParticleSystem("Pool_GadgetSparks", _particleMat, 128, 0.08f, 0.25f, 1.4f);
        }

        public void HandleFx(FxMessage msg, float nowSec)
        {
            if (msg == null) return;
            Prewarm();
            Vector3 uPos = NetClient.WebToUnityPosition(msg.x, msg.y, msg.z);

            if (msg.kind == FxMessage.KindValues.Poof)
            {
                EmitBurst(_dustPs, uPos, Vector3.up, 14, 1.2f, 3.8f, 0.35f, 0.75f, 0.6f, 1.2f, new Color(0.68f, 0.60f, 0.45f, 0.75f));
            }
            else if (msg.kind == FxMessage.KindValues.Repair)
            {
                EmitBurst(_sparksPs, uPos, Vector3.up, 8, 1.8f, 4.5f, 0.05f, 0.10f, 0.15f, 0.30f, new Color(1f, 0.85f, 0.35f, 0.95f));
            }
        }

        public void HandleBoom(BoomMessage msg, float nowSec)
        {
            if (msg == null) return;
            Prewarm();
            Vector3 uPos = NetClient.WebToUnityPosition(msg.x, msg.y, msg.z);

            if (msg.kind == BoomMessage.KindValues.Smoke)
            {
                EmitBurst(_dustPs, uPos + Vector3.up * 0.3f, Vector3.up, 20, 1.2f, 4.0f, 1.0f, 2.2f, 1.2f, 2.4f, new Color(0.75f, 0.76f, 0.74f, 0.65f));
                return;
            }

            // VIS-FX-COMBAT: bom choáng / lựu đạn / mìn / đạn pháo đi qua hệ nổ dùng chung (CombatFx) thay cho quả cầu cam mờ
            // (khối cầu primitive) cũ. VehicleFxPool/AirFxPool/DestructionWorld cùng nghe gói này: CombatFx chỉ phát một lần.
            GraphicsQuality q = GameSettings.Current.quality;
            float density = q == GraphicsQuality.Low ? 0.5f : (q == GraphicsQuality.High ? 1.2f : 1f);
            if (msg.kind == BoomMessage.KindValues.Flash)
            {
                CombatFx.Instance.Flashbang(uPos, density);
                return;
            }

            if (ExplosionProfile.KindOfBoom(msg.kind, out ExplosionKind kind)
                && !WaterImpact.TryBlast(uPos.x, uPos.y, uPos.z, WaterImpact.BlastRadius(msg.kind))) CombatFx.Instance.Explode(kind, uPos, density);
        }

        public void HandleMineClick(MineClickPayload msg, float nowSec)
        {
            if (msg == null) return;
            Prewarm();
            Vector3 uPos = NetClient.WebToUnityPosition(msg.x, msg.y + 0.08, msg.z);
            DetailSfxHooks.MineClick(uPos); // âm thanh: mìn bíp (B-AUD-8)
            ref ClickRingSlot r = ref _clickRings[_nextRing];
            _nextRing = (_nextRing + 1) % MaxClickRings;
            r.Active = true;
            r.BornSec = nowSec;
            r.Duration = 0.45f;
            r.Go.transform.position = uPos;
            r.Go.transform.localScale = new Vector3(0.35f, 0.02f, 0.35f);
            r.Go.SetActive(true);
            EmitBurst(_sparksPs, uPos, Vector3.up, 5, 0.8f, 2.0f, 0.04f, 0.08f, 0.12f, 0.25f, new Color(1f, 0.25f, 0.15f, 1f));
        }

        public void HandlePing(PingBroadcast msg, double nowSec)
        {
            if (msg == null || msg.kind != PingBroadcast.KindValues.Spotted) return;
            double ttlSec = msg.ttl > 0 ? msg.ttl / 1000.0 : GadgetConst.SpotSeconds;
            Vector3 uPos = NetClient.WebToUnityPosition(msg.x, msg.y, msg.z);
            for (int i = 0; i < _spotted.Count; i++)
            {
                if (!string.IsNullOrEmpty(msg.target) && _spotted[i].TargetId == msg.target)
                {
                    _spotted[i] = new SpottedMarker
                    {
                        FromId = msg.from ?? "",
                        TargetId = msg.target,
                        UnityPos = uPos,
                        ExpiresAtSec = nowSec + ttlSec,
                    };
                    return;
                }
            }
            _spotted.Add(new SpottedMarker
            {
                FromId = msg.from ?? "",
                TargetId = msg.target ?? "",
                UnityPos = uPos,
                ExpiresAtSec = nowSec + ttlSec,
            });
        }

        public void SpawnM203Projectile(V3 originWeb, V3 dirWeb, float nowSec)
        {
            Prewarm();
            double len = JsMath.Hypot(dirWeb.X, dirWeb.Y, dirWeb.Z);
            if (len < 1e-6) return;
            double v = GadgetConst.M203Velocity;

            ref ProjectileSlot p = ref _projectiles[_nextProj];
            _nextProj = (_nextProj + 1) % MaxProjectiles;
            p.Active = true;
            p.IsGrenade = false;
            p.Grenade = null;
            p.X = originWeb.X;
            p.Y = originWeb.Y;
            p.Z = originWeb.Z;
            p.Vx = (dirWeb.X / len) * v;
            p.Vy = (dirWeb.Y / len) * v;
            p.Vz = (dirWeb.Z / len) * v;
            p.BornSec = nowSec;
            p.MaxLife = 4f;
            p.Go.transform.position = NetClient.WebToUnityPosition(p.X, p.Y, p.Z);
            p.Go.SetActive(true);
        }

        public void SpawnThrownGrenade(string kind, V3 originWeb, V3 velWeb, float nowSec)
        {
            Prewarm();
            ref ProjectileSlot p = ref _projectiles[_nextProj];
            _nextProj = (_nextProj + 1) % MaxProjectiles;
            p.Active = true;
            p.IsGrenade = true;
            p.Grenade = Throwables.Create(kind, originWeb, velWeb);
            p.BornSec = nowSec;
            p.MaxLife = (float)Throwables.FuseOf(kind) + 0.25f;
            p.Go.transform.position = NetClient.WebToUnityPosition(originWeb.X, originWeb.Y, originWeb.Z);
            p.Go.SetActive(true);
        }

        public void SpawnRepairSpark(Vector3 unityPos)
        {
            Prewarm();
            EmitBurst(_sparksPs, unityPos, Vector3.up, 6, 1.5f, 4.0f, 0.05f, 0.09f, 0.14f, 0.25f, new Color(1f, 0.85f, 0.32f, 0.95f));
        }

        public void Step(float nowSec, float dt, ITerrain terrain = null, BoxIndex boxes = null)
        {
            if (!_prewarmed) return;
            float stepDt = Mathf.Clamp(dt > 0f ? dt : 1f / 60f, 0.001f, 0.05f);

            for (int i = 0; i < MaxBlasts; i++)
            {
                ref BlastSlot b = ref _blasts[i];
                if (!b.Active) continue;
                float age = nowSec - b.BornSec;
                if (age >= b.Duration)
                {
                    b.Active = false;
                    b.Go.SetActive(false);
                    continue;
                }
                float t = Mathf.Clamp01(age / b.Duration);
                float radius = b.MaxRadius * Mathf.Lerp(0.25f, 1f, 1f - (1f - t) * (1f - t));
                b.Go.transform.localScale = Vector3.one * (radius * 2f);
                if (b.Renderer != null)
                {
                    _blastMpb ??= new MaterialPropertyBlock();
                    Color c = b.BaseColor;
                    c.a = b.BaseColor.a * (1f - t);
                    _blastMpb.SetColor(BaseColorId, c);
                    _blastMpb.SetColor(ColorId, c);
                    b.Renderer.SetPropertyBlock(_blastMpb);
                }
            }

            for (int i = 0; i < MaxClickRings; i++)
            {
                ref ClickRingSlot r = ref _clickRings[i];
                if (!r.Active) continue;
                float age = nowSec - r.BornSec;
                if (age >= r.Duration)
                {
                    r.Active = false;
                    r.Go.SetActive(false);
                    continue;
                }
                float t = Mathf.Clamp01(age / r.Duration);
                float d = Mathf.Lerp(0.35f, 1.4f, t);
                r.Go.transform.localScale = new Vector3(d, 0.02f, d);
            }

            Func<double, double, double> heightAt = terrain != null ? (x, z) => terrain.HeightAt(x, z) : (Func<double, double, double>)((x, z) => 0.0);
            Func<double, double, double, double, bool> insideBox = boxes != null
                ? (x, y, z, pad) => Boxes.InsideBox(boxes, x, y, z, pad)
                : (Func<double, double, double, double, bool>)((x, y, z, pad) => false);

            for (int i = 0; i < MaxProjectiles; i++)
            {
                ref ProjectileSlot p = ref _projectiles[i];
                if (!p.Active) continue;
                if (nowSec - p.BornSec >= p.MaxLife)
                {
                    p.Active = false;
                    p.Go.SetActive(false);
                    continue;
                }

                if (p.IsGrenade && p.Grenade != null)
                {
                    bool alive = Throwables.Tick(p.Grenade, stepDt, insideBox, heightAt);
                    float prevY = p.Go.transform.position.y;
                    Vector3 gPos = NetClient.WebToUnityPosition(p.Grenade.X, p.Grenade.Y, p.Grenade.Z);
                    p.Go.transform.position = gPos;
                    WaterImpact.RaiseEntry(prevY, gPos.x, gPos.y, gPos.z, 0.15f, 0.12f);
                    if (!alive)
                    {
                        p.Active = false;
                        p.Go.SetActive(false);
                    }
                }
                else
                {
                    p.Vy -= BulletPhysics.BulletGravity * stepDt;
                    p.X += p.Vx * stepDt;
                    p.Y += p.Vy * stepDt;
                    p.Z += p.Vz * stepDt;
                    double ground = heightAt(p.X, p.Z);
                    if (p.Y <= ground)
                    {
                        p.Active = false;
                        p.Go.SetActive(false);
                        continue;
                    }
                    Vector3 uPos = NetClient.WebToUnityPosition(p.X, p.Y, p.Z);
                    WaterImpact.RaiseEntry(p.Go.transform.position.y, uPos.x, uPos.y, uPos.z, 0.1f, 0.1f);
                    p.Go.transform.position = uPos;
                    Vector3 uVel = NetClient.WebToUnityPosition(p.Vx, p.Vy, p.Vz);
                    if (uVel.sqrMagnitude > 0.01f)
                    {
                        p.Go.transform.rotation = Quaternion.LookRotation(uVel.normalized);
                    }
                }
            }

            for (int i = _spotted.Count - 1; i >= 0; i--)
            {
                if (nowSec >= _spotted[i].ExpiresAtSec)
                {
                    _spotted.RemoveAt(i);
                }
            }
        }

        private void SpawnBlast(Vector3 uPos, float nowSec, float duration, float maxRadius, Color color)
        {
            ref BlastSlot b = ref _blasts[_nextBlast];
            _nextBlast = (_nextBlast + 1) % MaxBlasts;
            b.Active = true;
            b.BornSec = nowSec;
            b.Duration = duration;
            b.MaxRadius = maxRadius;
            b.BaseColor = color;
            b.Go.transform.position = uPos;
            b.Go.transform.localScale = Vector3.one * (maxRadius * 0.5f);
            b.Go.SetActive(true);
        }

        private void EmitBurst(
            ParticleSystem ps,
            Vector3 pos,
            Vector3 dir,
            int count,
            float speedMin,
            float speedMax,
            float sizeMin,
            float sizeMax,
            float lifeMin,
            float lifeMax,
            Color color)
        {
            if (ps == null) return;
            Vector3 baseDir = dir.sqrMagnitude > 0.001f ? dir.normalized : Vector3.up;
            for (int i = 0; i < count; i++)
            {
                Vector3 rnd = UnityEngine.Random.insideUnitSphere * 0.75f;
                Vector3 vel = (baseDir + rnd).normalized * UnityEngine.Random.Range(speedMin, speedMax);
                _emitParams.position = pos;
                _emitParams.velocity = vel;
                _emitParams.startSize = UnityEngine.Random.Range(sizeMin, sizeMax);
                _emitParams.startLifetime = UnityEngine.Random.Range(lifeMin, lifeMax);
                _emitParams.startColor = color;
                ps.Emit(_emitParams, 1);
            }
        }

        /// <summary>Tên Resources của khói lit dùng chung (Mat_Fx_SmokeLit; cùng vật liệu với bom khói/khói nổ ở Destruction).</summary>
        public const string SmokeResourceName = "Mat_Fx_SmokeLit";

        /// <summary>Vật liệu khói của bụi/khói gadget (khói lit mép mềm); null nếu chưa có asset thì giữ hạt unlit cũ.</summary>
        public Material DustMaterial => _dustPs != null ? _dustPs.GetComponent<ParticleSystemRenderer>().sharedMaterial : null;
        public ParticleSystem DustParticleSystem => _dustPs;

        /// <summary>
        /// Chuyển hệ hạt bụi/khói sang vật liệu khói lit (flipbook 4×4 mép mềm, soft particles, normal map): xoay ngẫu nhiên,
        /// nở dần, mờ dần cuối đời, hãm tốc. Không đổi số hạt tối đa (256) hay số hạt phát mỗi lần.
        /// </summary>
        private static void SetupSoftSmoke(ParticleSystem ps)
        {
            Material smoke = Resources.Load<Material>(SmokeResourceName);
            if (ps == null || smoke == null) return;
            var psr = ps.GetComponent<ParticleSystemRenderer>();
            psr.sharedMaterial = smoke;
            psr.renderMode = ParticleSystemRenderMode.Billboard;
            psr.alignment = ParticleSystemRenderSpace.View;
            psr.sortMode = ParticleSystemSortMode.Distance;
            psr.receiveShadows = true;
            psr.SetActiveVertexStreams(new List<ParticleSystemVertexStream>
            {
                ParticleSystemVertexStream.Position,
                ParticleSystemVertexStream.Normal,
                ParticleSystemVertexStream.Tangent,
                ParticleSystemVertexStream.Color,
                ParticleSystemVertexStream.UV,
                ParticleSystemVertexStream.UV2,
                ParticleSystemVertexStream.AnimBlend,
            });

            var main = ps.main;
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);

            var tsa = ps.textureSheetAnimation;
            tsa.enabled = true;
            tsa.mode = ParticleSystemAnimationMode.Grid;
            tsa.numTilesX = 4;
            tsa.numTilesY = 4;
            tsa.animation = ParticleSystemAnimationType.WholeSheet;
            tsa.frameOverTime = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0f), new Keyframe(1f, 0.999f)));
            tsa.startFrame = new ParticleSystem.MinMaxCurve(0f, 15f);
            tsa.cycleCount = 1;

            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 1.5f));

            var col = ps.colorOverLifetime;
            col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.1f), new GradientAlphaKey(0.8f, 0.55f), new GradientAlphaKey(0f, 1f) });
            col.color = grad;

            var lim = ps.limitVelocityOverLifetime;
            lim.enabled = true;
            lim.limit = 100f;
            lim.dampen = 0f;
            lim.drag = 1.8f;
            lim.multiplyDragByParticleSize = false;
            lim.multiplyDragByParticleVelocity = false;
        }

        private Transform CreateGroup(string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            return go.transform;
        }

        private ParticleSystem CreateParticleSystem(string name, Material mat, int maxParticles, float minSize, float maxSize, float gravityModifier)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = maxParticles;
            main.gravityModifier = gravityModifier;
            main.startSize = new ParticleSystem.MinMaxCurve(minSize, maxSize);
            var emission = ps.emission;
            emission.enabled = false;
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = mat;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return ps;
        }

        private void EnsureMaterials()
        {
            if (_blastMat != null) return;
            Shader unlit = ShaderLibrary.ResolveUnlit();
            Shader part = ShaderLibrary.ResolveParticlesUnlit();

            _blastMat = new Material(unlit) { name = "GadgetBlastMat" };
            if (_blastMat.HasProperty("_BaseColor")) _blastMat.SetColor("_BaseColor", new Color(1f, 0.55f, 0.15f, 0.8f));
            if (_blastMat.HasProperty("_Surface")) _blastMat.SetFloat("_Surface", 1f);
            if (_blastMat.HasProperty("_ZWrite")) _blastMat.SetFloat("_ZWrite", 0f);
            _blastMat.renderQueue = (int)RenderQueue.Transparent;
            _ownedAssets.Add(_blastMat);

            _projMat = new Material(unlit) { name = "GadgetProjMat" };
            if (_projMat.HasProperty("_BaseColor")) _projMat.SetColor("_BaseColor", new Color(0.25f, 0.28f, 0.18f, 1f));
            _ownedAssets.Add(_projMat);

            _ringMat = new Material(unlit) { name = "MineClickRingMat" };
            if (_ringMat.HasProperty("_BaseColor")) _ringMat.SetColor("_BaseColor", new Color(1f, 0.25f, 0.15f, 0.9f));
            if (_ringMat.HasProperty("_Surface")) _ringMat.SetFloat("_Surface", 1f);
            _ringMat.renderQueue = (int)RenderQueue.Transparent;
            _ownedAssets.Add(_ringMat);

            _particleMat = new Material(part) { name = "GadgetParticleMat" };
            if (_particleMat.HasProperty("_BaseColor")) _particleMat.SetColor("_BaseColor", Color.white);
            if (_particleMat.HasProperty("_Surface")) _particleMat.SetFloat("_Surface", 1f);
            _particleMat.renderQueue = (int)RenderQueue.Transparent;
            _ownedAssets.Add(_particleMat);
        }

        private int CountActiveBlasts()
        {
            int n = 0;
            for (int i = 0; i < MaxBlasts; i++) if (_blasts[i].Active) n++;
            return n;
        }

        private int CountActiveProjectiles()
        {
            int n = 0;
            for (int i = 0; i < MaxProjectiles; i++) if (_projectiles[i].Active) n++;
            return n;
        }

        private int CountActiveClickRings()
        {
            int n = 0;
            for (int i = 0; i < MaxClickRings; i++) if (_clickRings[i].Active) n++;
            return n;
        }

        private static void DestroyCollider(Collider col)
        {
            if (col == null) return;
            if (Application.isPlaying) Destroy(col);
            else DestroyImmediate(col);
        }
    }
}
