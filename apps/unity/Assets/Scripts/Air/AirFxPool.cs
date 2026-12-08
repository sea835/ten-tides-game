using System.Collections.Generic;
using TenTides.Core.Protocol;
using TenTides.Net;
using UnityEngine;
using UnityEngine.Rendering;

namespace TenTides.AirView
{
    /// <summary>
    /// Pool hiệu ứng trên không: tên lửa IGLA (chớp phóng + vệt khói rocket), chùm pháo sáng trực thăng (tối đa 64 đốm),
    /// vụ nổ (Boom / AirFx end) và khói/bụi cánh quạt. Cấp phát trước trong Prewarm().
    /// </summary>
    public sealed class AirFxPool : MonoBehaviour
    {
        public const int MaxFlashes = 16;
        public const int MaxTracers = 32;
        public const int MaxFlares = 64;
        public const int MaxBooms = 16;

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

        private readonly FlashSlot[] _flashes = new FlashSlot[MaxFlashes];
        private readonly TracerSlot[] _tracers = new TracerSlot[MaxTracers];
        private readonly FlareSlot[] _flares = new FlareSlot[MaxFlares];
        private readonly BoomSlot[] _booms = new BoomSlot[MaxBooms];

        private int _nextFlash;
        private int _nextTracer;
        private int _nextFlare;
        private int _nextBoom;

        private Transform _flashesRoot;
        private Transform _tracersRoot;
        private Transform _flaresRoot;
        private Transform _boomsRoot;
        private ParticleSystem _sparksPs;
        private ParticleSystem _smokePs;
        private ParticleSystem.EmitParams _emitParams;

        private readonly List<UnityEngine.Object> _ownedAssets = new List<UnityEngine.Object>();
        private Material _flashMat;
        private Material _tracerMat;
        private Material _flareMat;
        private Material _boomMat;
        private Material _particleMat;
        private bool _prewarmed;
        private float _flareSmokeAcc;

        public int ActiveFlashCount => CountActiveFlashes();
        public int ActiveTracerCount => CountActiveTracers();
        public int ActiveFlareCount => CountActiveFlares();
        public int ActiveBoomCount => CountActiveBooms();
        public int TotalPooledCount => MaxFlashes + MaxTracers + MaxFlares + MaxBooms;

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

            _flashesRoot = CreateGroup("Pool_AirFlashes");
            _tracersRoot = CreateGroup("Pool_AirTracers");
            _flaresRoot = CreateGroup("Pool_AirFlares");
            _boomsRoot = CreateGroup("Pool_AirBooms");

            for (int i = 0; i < MaxFlashes; i++)
            {
                GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                go.name = $"AirFlash_{i}";
                DestroyImmediate(go.GetComponent<Collider>());
                go.transform.SetParent(_flashesRoot, false);
                var mr = go.GetComponent<MeshRenderer>();
                mr.sharedMaterial = _flashMat;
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
                lr.sharedMaterial = _tracerMat;
                lr.startColor = new Color(1f, 0.92f, 0.65f, 1f);
                lr.endColor = new Color(0.85f, 0.85f, 0.82f, 0.25f);
                go.SetActive(false);
                _tracers[i].Line = lr;
            }

            for (int i = 0; i < MaxFlares; i++)
            {
                GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                go.name = $"AirFlare_{i}";
                DestroyImmediate(go.GetComponent<Collider>());
                go.transform.SetParent(_flaresRoot, false);
                var mr = go.GetComponent<MeshRenderer>();
                mr.sharedMaterial = _flareMat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                go.SetActive(false);
                _flares[i].Go = go;
            }

            for (int i = 0; i < MaxBooms; i++)
            {
                GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                go.name = $"AirBoom_{i}";
                DestroyImmediate(go.GetComponent<Collider>());
                go.transform.SetParent(_boomsRoot, false);
                var mr = go.GetComponent<MeshRenderer>();
                mr.sharedMaterial = _boomMat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                go.SetActive(false);
                _booms[i].Go = go;
                _booms[i].Renderer = mr;
            }

            _sparksPs = CreateParticleSystem("Pool_AirSparks", _particleMat, 256, 0.1f, 0.25f, 1.5f);
            _smokePs = CreateParticleSystem("Pool_AirSmoke", _particleMat, 512, 0.45f, 2.2f, 0.15f);
        }

        public void HandleAirFx(AirFxMessage msg, float nowSec)
        {
            if (msg == null) return;
            Prewarm();

            if (msg.kind == AirFxMessage.KindValues.Flare)
            {
                // Chùm 10 quả pháo sáng bung ra hai bên dưới bụng trực thăng (Heli.tsx:712-719).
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
                    f.Go.transform.position = NetClient.WebToUnityPosition(f.X, f.Y, f.Z);
                    f.Go.transform.localScale = Vector3.one * 0.7f;
                    f.Go.SetActive(true);
                }
                return;
            }

            Vector3 uEnd = NetClient.WebToUnityPosition(msg.x, msg.y, msg.z);
            bool first = msg.px == msg.x && msg.py == msg.y && msg.pz == msg.z;
            if (first)
            {
                SpawnFlash(uEnd, nowSec, scale: 0.75f, duration: 0.12f);
                return;
            }

            Vector3 uStart = NetClient.WebToUnityPosition(msg.px, msg.py, msg.pz);
            SpawnTracer(uStart, uEnd, Mathf.Max(60f, (float)msg.speed), 0.16f, nowSec);
            EmitBurst(_smokePs, uEnd, Vector3.up, 3, 0.4f, 1.4f, 0.45f, 0.9f, 0.6f, 1.2f, new Color(0.8f, 0.8f, 0.78f, 0.5f));

            if (msg.kind == AirFxMessage.KindValues.End)
            {
                SpawnBoomVisual(uEnd, nowSec, 4.2f, 0.48f, new Color(1f, 0.55f, 0.15f, 0.88f));
                EmitBurst(_sparksPs, uEnd, Vector3.up, 16, 4f, 11f, 0.1f, 0.22f, 0.25f, 0.45f, new Color(1f, 0.7f, 0.25f, 0.95f));
            }
        }

        public void HandleBoom(BoomMessage msg, float nowSec)
        {
            if (msg == null) return;
            Prewarm();
            Vector3 uPos = NetClient.WebToUnityPosition(msg.x, msg.y, msg.z);

            if (msg.kind == BoomMessage.KindValues.Smoke)
            {
                EmitBurst(_smokePs, uPos, Vector3.up, 14, 0.6f, 2.5f, 1.0f, 2.0f, 1.8f, 3.5f, new Color(0.65f, 0.65f, 0.65f, 0.55f));
                return;
            }

            bool big = msg.kind == BoomMessage.KindValues.Shell || msg.kind == BoomMessage.KindValues.Mine;
            SpawnBoomVisual(uPos, nowSec, big ? 5.2f : 3.4f, big ? 0.52f : 0.38f, new Color(1f, 0.52f, 0.14f, 0.85f));
            EmitBurst(_sparksPs, uPos, Vector3.up, big ? 16 : 9, 3.5f, 10f, 0.1f, 0.22f, 0.25f, 0.45f, new Color(1f, 0.65f, 0.2f, 0.95f));
            EmitBurst(_smokePs, uPos, Vector3.up, big ? 14 : 8, 1.5f, 5f, 0.6f, 1.3f, 0.9f, 1.7f, new Color(0.22f, 0.20f, 0.18f, 0.68f));
        }

        public void EmitRotorDownwash(Vector3 uPos, bool overWater)
        {
            Prewarm();
            Color col = overWater
                ? new Color(0.82f, 0.90f, 0.96f, 0.45f)
                : new Color(0.55f, 0.49f, 0.39f, 0.42f);
            EmitBurst(_smokePs, uPos, Vector3.up, 1, 1.2f, 3.2f, 0.5f, 1.1f, 0.5f, 0.9f, col);
        }

        public void EmitArtillerySmoke(Vector3 uPos)
        {
            Prewarm();
            float shade = UnityEngine.Random.Range(0.85f, 1.0f);
            EmitBurst(_smokePs, uPos, Vector3.up, 1, 0.6f, 1.8f, 0.9f, 1.5f, 2.5f, 4.0f, new Color(shade, 0.12f * shade, 0.10f * shade, 0.78f));
        }

        public void EmitTowSmoke(Vector3 uPos)
        {
            Prewarm();
            float g = UnityEngine.Random.Range(0.68f, 0.84f);
            EmitBurst(_smokePs, uPos, Vector3.zero, 1, 0.1f, 0.5f, 0.3f, 0.5f, 0.9f, 1.6f, new Color(g, g, g, 0.5f));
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
            Prewarm();
            float len = Vector3.Distance(uOrigin, uEnd);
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
            slot.Go.transform.localScale = Vector3.one * 0.5f;
            slot.Go.SetActive(true);
        }

        public void Step(float nowSec, float dt)
        {
            if (!_prewarmed) return;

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
                    s.Line.SetPosition(0, Vector3.LerpUnclamped(s.Origin, s.End, tailT));
                    s.Line.SetPosition(1, Vector3.LerpUnclamped(s.Origin, s.End, headT));
                }
            }

            _flareSmokeAcc -= dt;
            bool puff = _flareSmokeAcc <= 0f;
            if (puff) _flareSmokeAcc = 0.12f;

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
                float s = 0.6f + Mathf.Min(1f, f.Life) * 0.8f + UnityEngine.Random.Range(0f, 0.2f);
                f.Go.transform.localScale = Vector3.one * s;
                if (puff)
                {
                    EmitBurst(_smokePs, uPos, Vector3.up * 0.2f, 1, 0.1f, 0.4f, 0.22f, 0.45f, 0.4f, 0.9f, new Color(0.88f, 0.86f, 0.80f, 0.42f));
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
                    float radius = Mathf.Lerp(0.4f, b.MaxRadius, 1f - (1f - u) * (1f - u));
                    b.Go.transform.localScale = Vector3.one * (radius * 2f);
                }
            }
        }

        private void EmitBurst(ParticleSystem ps, Vector3 pos, Vector3 biasDir, int count, float minSpeed, float maxSpeed, float minSize, float maxSize, float minLife, float maxLife, Color color)
        {
            if (ps == null) return;
            for (int i = 0; i < count; i++)
            {
                Vector3 dir = (UnityEngine.Random.onUnitSphere + biasDir).normalized;
                _emitParams.position = pos;
                _emitParams.velocity = dir * UnityEngine.Random.Range(minSpeed, maxSpeed);
                _emitParams.startSize = UnityEngine.Random.Range(minSize, maxSize);
                _emitParams.startLifetime = UnityEngine.Random.Range(minLife, maxLife);
                _emitParams.startColor = color;
                ps.Emit(_emitParams, 1);
            }
        }

        private Transform CreateGroup(string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            return go.transform;
        }

        private ParticleSystem CreateParticleSystem(string name, Material mat, int maxParticles, float minSize, float maxSize, float gravity)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.maxParticles = maxParticles;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = 1f;
            main.startSize = new ParticleSystem.MinMaxCurve(minSize, maxSize);
            main.gravityModifier = gravity;

            var emission = ps.emission;
            emission.enabled = false;
            var shape = ps.shape;
            shape.enabled = false;

            var psr = go.GetComponent<ParticleSystemRenderer>();
            psr.sharedMaterial = mat;
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;
            return ps;
        }

        private void EnsureMaterials()
        {
            if (_flashMat != null) return;
            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color") ?? Shader.Find("Standard");
            Shader particle = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? unlit;

            _flashMat = new Material(unlit) { name = "AirFx_Flash" };
            SetColor(_flashMat, new Color(1f, 0.90f, 0.45f, 1f));
            _ownedAssets.Add(_flashMat);

            _tracerMat = new Material(unlit) { name = "AirFx_Tracer" };
            SetColor(_tracerMat, new Color(1f, 0.88f, 0.55f, 1f));
            _ownedAssets.Add(_tracerMat);

            _flareMat = new Material(unlit) { name = "AirFx_Flare" };
            SetColor(_flareMat, new Color(1f, 0.95f, 0.75f, 1f));
            _ownedAssets.Add(_flareMat);

            _boomMat = new Material(unlit) { name = "AirFx_Boom" };
            if (_boomMat.HasProperty("_Surface")) _boomMat.SetFloat("_Surface", 1f);
            if (_boomMat.HasProperty("_SrcBlend")) _boomMat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            if (_boomMat.HasProperty("_DstBlend")) _boomMat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            if (_boomMat.HasProperty("_ZWrite")) _boomMat.SetFloat("_ZWrite", 0f);
            _boomMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            _boomMat.renderQueue = (int)RenderQueue.Transparent;
            SetColor(_boomMat, new Color(1f, 0.55f, 0.16f, 0.75f));
            _ownedAssets.Add(_boomMat);

            _particleMat = new Material(particle) { name = "AirFx_Particle" };
            if (_particleMat.HasProperty("_Surface")) _particleMat.SetFloat("_Surface", 1f);
            _particleMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            _particleMat.renderQueue = (int)RenderQueue.Transparent;
            SetColor(_particleMat, Color.white);
            _ownedAssets.Add(_particleMat);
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
