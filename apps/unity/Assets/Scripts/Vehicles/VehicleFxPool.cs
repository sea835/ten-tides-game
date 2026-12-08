using System;
using System.Collections.Generic;
using TenTides.Core.Combat;
using TenTides.Core.MapGen;
using TenTides.Core.Protocol;
using TenTides.Core.Vehicles;
using TenTides.Net;
using TenTides.Settings;
using UnityEngine;
using UnityEngine.Rendering;

namespace TenTides.VehiclesView
{
    /// <summary>
    /// Pool toàn bộ hiệu ứng xe/ụ súng: chớp nòng, vệt đạn pháo & đại liên, quả đạn cối bay cầu vồng,
    /// nổ BoomMessage, tia lửa đạn nảy / đứt xích (VehicleFxMessage) và vòng đánh dấu điểm rơi cối.
    /// Cấp phát trước một lần trong Prewarm(); không Instantiate/Destroy trong vòng lặp chiến đấu.
    /// </summary>
    public sealed class VehicleFxPool : MonoBehaviour
    {
        public const int MaxFlashes = 24;
        public const int MaxTracers = 32;
        public const int MaxMortarShells = 12;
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

        private readonly FlashSlot[] _flashes = new FlashSlot[MaxFlashes];
        private readonly TracerSlot[] _tracers = new TracerSlot[MaxTracers];
        private readonly MortarShellSlot[] _shells = new MortarShellSlot[MaxMortarShells];
        private readonly BoomSlot[] _booms = new BoomSlot[MaxBooms];

        private int _nextFlash;
        private int _nextTracer;
        private int _nextShell;
        private int _nextBoom;

        private Transform _flashesRoot;
        private Transform _tracersRoot;
        private Transform _shellsRoot;
        private Transform _boomsRoot;

        private GameObject _mortarMarkGo;
        private ParticleSystem _sparksPs;
        private ParticleSystem _smokePs;
        private ParticleSystem.EmitParams _emitParams;

        private readonly List<UnityEngine.Object> _ownedAssets = new List<UnityEngine.Object>();
        private Material _flashMat;
        private Material _tracerMat;
        private Material _shellMat;
        private Material _boomMat;
        private Material _particleMat;
        private Material _markMat;
        private DecalPool _decalPool;
        private Mesh _markRingMesh;
        private Mesh _markDotMesh;
        private bool _prewarmed;

        public int ActiveFlashCount => CountActiveFlashes();
        public int ActiveTracerCount => CountActiveTracers();
        public int ActiveMortarShellCount => CountActiveShells();
        public int ActiveBoomCount => CountActiveBooms();
        public int TotalPooledCount => MaxFlashes + MaxTracers + MaxMortarShells + MaxBooms;
        public float LastWhistleTimeLeft { get; private set; }
        public Vector3 LastWhistleUnityPos { get; private set; }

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

            var decalGo = new GameObject("Pool_Scorch");
            decalGo.transform.SetParent(transform, false);
            _decalPool = decalGo.AddComponent<DecalPool>();
            _decalPool.Prewarm(DecalLibrary.Active);

            _flashesRoot = CreateGroup("Pool_VehicleFlashes");
            _tracersRoot = CreateGroup("Pool_VehicleTracers");
            _shellsRoot = CreateGroup("Pool_MortarShells");
            _boomsRoot = CreateGroup("Pool_VehicleBooms");

            for (int i = 0; i < MaxFlashes; i++)
            {
                GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                go.name = $"VehFlash_{i}";
                DestroyCollider(go.GetComponent<Collider>());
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
                var go = new GameObject($"VehTracer_{i}");
                go.transform.SetParent(_tracersRoot, false);
                var lr = go.AddComponent<LineRenderer>();
                lr.positionCount = 2;
                lr.useWorldSpace = true;
                lr.shadowCastingMode = ShadowCastingMode.Off;
                lr.receiveShadows = false;
                lr.sharedMaterial = _tracerMat;
                lr.startColor = new Color(1f, 0.9f, 0.55f, 1f);
                lr.endColor = new Color(1f, 0.65f, 0.2f, 0.1f);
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
                GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                go.name = $"Boom_{i}";
                DestroyCollider(go.GetComponent<Collider>());
                go.transform.SetParent(_boomsRoot, false);
                var mr = go.GetComponent<MeshRenderer>();
                mr.sharedMaterial = _boomMat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                go.SetActive(false);
                _booms[i].Go = go;
                _booms[i].Renderer = mr;
            }

            _sparksPs = CreateParticleSystem("Pool_VehicleSparks", _particleMat, 256, 0.1f, 0.25f, 1.5f);
            _smokePs = CreateParticleSystem("Pool_VehicleSmoke", _particleMat, 256, 0.45f, 1.6f, 0.25f);
            BuildMortarImpactMark();
        }

        public void HandleVehicleFx(VehicleFxMessage msg, float nowSec)
        {
            if (msg == null) return;
            Prewarm();
            Vector3 uPos = NetClient.WebToUnityPosition(msg.x, msg.y, msg.z);

            if (msg.kind == VehicleFxMessage.KindValues.Ricochet)
            {
                SpawnFlash(uPos, nowSec, scale: 0.42f, duration: 0.09f);
                EmitBurst(_sparksPs, uPos, Vector3.up, 10, 2.5f, 7f, 0.06f, 0.12f, 0.18f, 0.35f, new Color(1f, 0.82f, 0.45f, 0.95f));
            }
            else
            {
                // Đứt xích: khói bụi quanh dải xích.
                EmitBurst(_smokePs, uPos, Vector3.up, 12, 1.0f, 3.5f, 0.35f, 0.75f, 0.6f, 1.2f, new Color(0.32f, 0.30f, 0.27f, 0.65f));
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

            SpawnFlash(uPos, nowSec, scale: 0.55f, duration: 0.12f);
            EmitBurst(_smokePs, uPos + Vector3.down * 0.5f, Vector3.up, 6, 0.8f, 2.2f, 0.35f, 0.7f, 0.5f, 1.0f, new Color(0.55f, 0.52f, 0.46f, 0.5f));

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
                EmitBurst(_smokePs, uPos, Vector3.up, 18, 0.6f, 2.8f, 1.2f, 2.4f, 2.2f, 4.0f, new Color(0.65f, 0.65f, 0.65f, 0.55f));
                return;
            }

            if (msg.kind == BoomMessage.KindValues.Flash)
            {
                SpawnBoomVisual(uPos, nowSec, 3.2f, 0.25f, new Color(1f, 0.98f, 0.85f, 0.9f));
                return;
            }

            bool big = msg.kind == BoomMessage.KindValues.Shell || msg.kind == BoomMessage.KindValues.Mine;
            float maxR = big ? 5.8f : 3.6f;
            SpawnBoomVisual(uPos, nowSec, maxR, big ? 0.55f : 0.4f, new Color(1f, 0.52f, 0.14f, 0.85f));
            if (big) SpawnScorch(uPos, maxR);
            EmitBurst(_sparksPs, uPos, Vector3.up, big ? 18 : 10, 4f, 12f, 0.10f, 0.24f, 0.25f, 0.45f, new Color(1f, 0.65f, 0.2f, 0.95f));
            EmitBurst(_smokePs, uPos, Vector3.up, big ? 16 : 9, 1.5f, 5.5f, 0.65f, 1.4f, 0.9f, 1.8f, new Color(0.22f, 0.20f, 0.18f, 0.68f));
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
                    float s = f.BaseScale * (1f + u * 0.6f) * (1f - u * 0.5f);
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
                t.Line.SetPosition(0, Vector3.Lerp(t.Origin, t.End, uTail));
                t.Line.SetPosition(1, Vector3.Lerp(t.Origin, t.End, uHead));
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
                    float d = Mathf.Max(0.2f, b.MaxRadius * 2f * ease);
                    b.Go.transform.localScale = new Vector3(d, d * 0.7f, d);
                }
            }
        }

        /// <summary>Vết cháy đen decal trên mặt đất dưới điểm nổ (một tia nhìn xuống mỗi vụ nổ lớn).</summary>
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
            slot.Go.transform.localScale = Vector3.one * 0.4f;
            slot.Go.SetActive(true);
        }

        private void EmitBurst(ParticleSystem ps, Vector3 uPos, Vector3 dir, int count, float minSpeed, float maxSpeed, float minSize, float maxSize, float minLife, float maxLife, Color color)
        {
            if (ps == null) return;
            for (int i = 0; i < count; i++)
            {
                Vector3 vel = (dir + UnityEngine.Random.insideUnitSphere * 0.85f).normalized * UnityEngine.Random.Range(minSpeed, maxSpeed);
                _emitParams.position = uPos;
                _emitParams.velocity = vel;
                _emitParams.startSize = UnityEngine.Random.Range(minSize, maxSize);
                _emitParams.startLifetime = UnityEngine.Random.Range(minLife, maxLife);
                _emitParams.startColor = color;
                ps.Emit(_emitParams, 1);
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

        private ParticleSystem CreateParticleSystem(string name, Material mat, int maxParticles, float minSize, float maxSize, float gravity)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = maxParticles;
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
            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color") ?? Shader.Find("Standard");
            Shader particleShader = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? unlit;

            _flashMat = CreateTransparentMat("VehFx_Flash", unlit, new Color(1f, 0.85f, 0.35f, 0.9f));
            _tracerMat = CreateTransparentMat("VehFx_Tracer", unlit, new Color(1f, 0.9f, 0.55f, 0.95f));
            _shellMat = CreateOpaqueMat("VehFx_MortarShell", unlit, new Color(0.23f, 0.24f, 0.21f, 1f));
            _boomMat = CreateTransparentMat("VehFx_Boom", unlit, new Color(1f, 0.52f, 0.14f, 0.72f));
            _particleMat = CreateTransparentMat("VehFx_Particles", particleShader, Color.white);
            _markMat = CreateTransparentMat("VehFx_MortarMark", unlit, new Color(1f, 0.35f, 0.24f, 0.75f));
        }

        private Material CreateOpaqueMat(string name, Shader shader, Color color)
        {
            var mat = new Material(shader) { name = name };
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            else mat.color = color;
            _ownedAssets.Add(mat);
            return mat;
        }

        private Material CreateTransparentMat(string name, Shader shader, Color color)
        {
            var mat = new Material(shader) { name = name };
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

        private int CountActiveFlashes()
        {
            int c = 0;
            for (int i = 0; i < MaxFlashes; i++) if (_flashes[i].Active) c++;
            return c;
        }

        private int CountActiveTracers()
        {
            int c = 0;
            for (int i = 0; i < MaxTracers; i++) if (_tracers[i].Active) c++;
            return c;
        }

        private int CountActiveShells()
        {
            int c = 0;
            for (int i = 0; i < MaxMortarShells; i++) if (_shells[i].Active) c++;
            return c;
        }

        private int CountActiveBooms()
        {
            int c = 0;
            for (int i = 0; i < MaxBooms; i++) if (_booms[i].Active) c++;
            return c;
        }
    }
}
