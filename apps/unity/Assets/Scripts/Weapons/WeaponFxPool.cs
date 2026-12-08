using System;
using TenTides.Core;
using TenTides.Core.Combat;
using UnityEngine;
using UnityEngine.Rendering;

namespace TenTides.Weapons
{
    /// <summary>
    /// Pool toàn bộ hiệu ứng bắn (vệt đạn LineRenderer, lỗ đạn decal, chớp nòng thế giới, vỏ đạn văng, tia máu).
    /// Cấp phát trước một lần khi Prewarm(); không tạo/huỷ đối tượng trong vòng bắn.
    /// </summary>
    public sealed class WeaponFxPool : MonoBehaviour
    {
        public const int MaxTracers = 64;
        public const int MaxDecals = 200;
        public const int MaxCasings = 128;
        public const int MaxWorldFlashes = 16;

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

        private struct DecalSlot
        {
            public GameObject Go;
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
        }

        private struct FlashSlot
        {
            public bool Active;
            public GameObject Go;
            public float UntilSec;
        }

        private readonly TracerSlot[] _tracers = new TracerSlot[MaxTracers];
        private readonly DecalSlot[] _decals = new DecalSlot[MaxDecals];
        private readonly CasingSlot[] _casings = new CasingSlot[MaxCasings];
        private readonly FlashSlot[] _flashes = new FlashSlot[MaxWorldFlashes];

        private int _nextTracer;
        private int _nextDecal;
        private int _nextCasing;
        private int _nextFlash;

        private Transform _tracersRoot;
        private Transform _decalsRoot;
        private Transform _casingsRoot;
        private Transform _flashesRoot;

        private ParticleSystem _bloodPs;
        private ParticleSystem _impactPs;
        private ParticleSystem.EmitParams _emitParams;

        private Material _tracerMat;
        private Material _decalMat;
        private Material _bloodMat;
        private Material _casingMat;
        private Material _flashMat;

        private Mesh _quadMesh;
        private Mesh _casingMesh;
        private bool _prewarmed;

        public int TotalPooledObjectCount =>
            (_tracersRoot != null ? _tracersRoot.childCount : 0)
            + (_decalsRoot != null ? _decalsRoot.childCount : 0)
            + (_casingsRoot != null ? _casingsRoot.childCount : 0)
            + (_flashesRoot != null ? _flashesRoot.childCount : 0);

        public int ActiveDecalCount
        {
            get
            {
                int n = 0;
                for (int i = 0; i < MaxDecals; i++)
                {
                    if (_decals[i].Go != null && _decals[i].Go.activeSelf) n++;
                }
                return n;
            }
        }

        public void Initialize(WeaponDatabase db)
        {
            if (db != null)
            {
                _tracerMat = db.tracerMaterial;
                _decalMat = db.bulletHoleMaterial;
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
                lr.startColor = new Color(1f, 0.92f, 0.65f, 1f);
                lr.endColor = new Color(1f, 0.72f, 0.25f, 0.1f);
                go.SetActive(false);
                _tracers[i].Line = lr;
            }

            for (int i = 0; i < MaxDecals; i++)
            {
                var go = new GameObject($"Decal_{i}");
                go.transform.SetParent(_decalsRoot, false);
                var mf = go.AddComponent<MeshFilter>();
                mf.sharedMesh = _quadMesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = _decalMat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                go.SetActive(false);
                _decals[i].Go = go;
            }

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
                go.SetActive(false);
                _flashes[i].Go = go;
            }

            _bloodPs = CreateParticleSystem("Pool_BloodPs", _bloodMat, 256, 0.12f, 0.35f, 1.4f);
            _impactPs = CreateParticleSystem("Pool_ImpactPs", _tracerMat, 256, 0.06f, 0.22f, 0.8f);
        }

        public void SpawnTracer(Vector3 origin, Vector3 end, float speed, float nowSec, bool mine, Boost? boost = null)
        {
            if (!_prewarmed) Prewarm();
            float len = Vector3.Distance(origin, end);
            if (len < 0.05f || speed <= 1f) return;

            ref TracerSlot slot = ref _tracers[_nextTracer];
            _nextTracer = (_nextTracer + 1) % MaxTracers;

            slot.Active = true;
            slot.Origin = origin;
            slot.End = end;
            slot.Speed = speed;
            slot.HasBoost = boost.HasValue;
            slot.Boost = boost ?? default;
            slot.BornSec = nowSec;
            slot.FlightSec = boost.HasValue ? (float)BulletPhysics.FlightTime(speed, len, boost) : len / speed;
            float streak = Mathf.Min(len, Mathf.Clamp(speed * 0.016f, 4f, 14f));
            slot.LagSec = streak / speed;
            slot.Width = mine ? 0.028f : 0.042f;

            slot.Line.startWidth = slot.Width;
            slot.Line.endWidth = slot.Width * 0.6f;
            slot.Line.SetPosition(0, origin);
            slot.Line.SetPosition(1, origin);
            slot.Line.gameObject.SetActive(true);
        }

        public void SpawnDecal(Vector3 point, Vector3 normal, float size = 0.14f)
        {
            if (!_prewarmed) Prewarm();
            if (normal.sqrMagnitude < 1e-6f) normal = Vector3.up;
            normal.Normalize();

            ref DecalSlot slot = ref _decals[_nextDecal];
            _nextDecal = (_nextDecal + 1) % MaxDecals;

            GameObject go = slot.Go;
            go.transform.position = point + normal * 0.005f;
            go.transform.rotation = Quaternion.LookRotation(-normal) * Quaternion.Euler(0f, 0f, UnityEngine.Random.value * 360f);
            go.transform.localScale = new Vector3(size, size, 1f);
            go.SetActive(true);
        }

        public void SpawnImpactSparks(Vector3 point, Vector3 normal, int count = 5)
        {
            if (!_prewarmed) Prewarm();
            if (_impactPs == null) return;
            if (normal.sqrMagnitude < 1e-6f) normal = Vector3.up;
            normal.Normalize();

            for (int i = 0; i < count; i++)
            {
                Vector3 v = (normal + UnityEngine.Random.insideUnitSphere * 0.75f) * UnityEngine.Random.Range(1.5f, 4.5f);
                _emitParams.position = point + normal * 0.02f;
                _emitParams.velocity = v;
                _emitParams.startSize = UnityEngine.Random.Range(0.03f, 0.07f);
                _emitParams.startLifetime = UnityEngine.Random.Range(0.12f, 0.25f);
                _emitParams.startColor = new Color(0.9f, 0.78f, 0.55f, 0.9f);
                _impactPs.Emit(_emitParams, 1);
            }
        }

        public void SpawnBlood(Vector3 point, Vector3 bulletDir, bool headshot)
        {
            if (!_prewarmed) Prewarm();
            if (_bloodPs == null) return;
            Vector3 dir = bulletDir.sqrMagnitude > 1e-6f ? bulletDir.normalized : Vector3.forward;
            int count = headshot ? 14 : 9;

            for (int i = 0; i < count; i++)
            {
                Vector3 spread = dir * UnityEngine.Random.Range(1.5f, 4.2f) + UnityEngine.Random.insideUnitSphere * 1.4f;
                _emitParams.position = point;
                _emitParams.velocity = spread;
                _emitParams.startSize = UnityEngine.Random.Range(0.05f, headshot ? 0.14f : 0.11f);
                _emitParams.startLifetime = UnityEngine.Random.Range(0.22f, 0.45f);
                _emitParams.startColor = new Color(0.62f, 0.03f, 0.03f, 0.95f);
                _bloodPs.Emit(_emitParams, 1);
            }
        }

        public void SpawnCasing(Vector3 pos, Vector3 ejectRight, Vector3 fwd, float delaySec, float size, float nowSec)
        {
            if (!_prewarmed) Prewarm();
            ref CasingSlot slot = ref _casings[_nextCasing];
            _nextCasing = (_nextCasing + 1) % MaxCasings;

            float sp = 1.6f + UnityEngine.Random.value * 1.2f;
            slot.Active = true;
            slot.Started = false;
            slot.Settled = false;
            slot.Pos = pos;
            slot.Vel = ejectRight * sp + fwd * (UnityEngine.Random.value * 0.6f - 0.4f) + Vector3.up * (1.2f + UnityEngine.Random.value * 1.1f);
            slot.RotDeg = new Vector3(UnityEngine.Random.value * 360f, UnityEngine.Random.value * 360f, 0f);
            slot.SpinDeg = (18f + UnityEngine.Random.value * 20f) * Mathf.Rad2Deg;
            slot.FloorY = pos.y - 1.5f;
            slot.StartAtSec = nowSec + delaySec;
            slot.RestSec = 0f;
            slot.Bounces = 0;
            float lenScale = size > 1.1f ? 1.25f : (size < 0.9f ? 0.55f : 1f);
            slot.Scale = new Vector3(size, size * lenScale, size);
            slot.Go.SetActive(false);
        }

        public void SpawnWorldFlash(Vector3 pos, float nowSec, float scale = 0.22f)
        {
            if (!_prewarmed) Prewarm();
            ref FlashSlot slot = ref _flashes[_nextFlash];
            _nextFlash = (_nextFlash + 1) % MaxWorldFlashes;

            slot.Active = true;
            slot.UntilSec = nowSec + 0.055f;
            slot.Go.transform.position = pos;
            slot.Go.transform.localScale = Vector3.one * scale;
            slot.Go.transform.rotation = Quaternion.Euler(0f, UnityEngine.Random.value * 360f, UnityEngine.Random.value * 360f);
            slot.Go.SetActive(true);
        }

        public void Step(float nowSec, float dt, Vector3 camPos, int worldMask)
        {
            if (!_prewarmed) return;
            float clampedDt = Mathf.Min(dt, 0.05f);

            // Tracers.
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
                float dist = Vector3.Distance(camPos, tail);
                float w = t.Width * Mathf.Max(1f, dist / 45f);
                t.Line.startWidth = w;
                t.Line.endWidth = w * 0.5f;
                t.Line.SetPosition(0, tail);
                t.Line.SetPosition(1, head);
            }

            // World flashes.
            for (int i = 0; i < MaxWorldFlashes; i++)
            {
                ref FlashSlot f = ref _flashes[i];
                if (!f.Active) continue;
                if (nowSec >= f.UntilSec)
                {
                    f.Active = false;
                    f.Go.SetActive(false);
                }
            }

            // Casings.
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

                float r = 0.005f * c.Scale.x;
                if (c.Pos.y < c.FloorY + r)
                {
                    c.Pos.y = c.FloorY + r;
                    c.Bounces++;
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

        private static Vector3 TracerPosAt(in TracerSlot t, float tau)
        {
            float tt = Mathf.Clamp(tau, 0f, t.FlightSec);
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

        private ParticleSystem CreateParticleSystem(string name, Material mat, int maxParticles, float minSize, float maxSize, float gravityMod)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.maxParticles = maxParticles;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = gravityMod;
            main.startSize = new ParticleSystem.MinMaxCurve(minSize, maxSize);
            var emission = ps.emission;
            emission.enabled = false;
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            if (renderer != null && mat != null)
            {
                renderer.sharedMaterial = mat;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
            }
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            return ps;
        }

        private void EnsureFallbackMaterials()
        {
            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
            Shader partUnlit = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            Shader lit = Shader.Find("Universal Render Pipeline/Lit");

            if (_tracerMat == null && (partUnlit != null || unlit != null))
            {
                _tracerMat = new Material(partUnlit != null ? partUnlit : unlit) { color = new Color(1f, 0.85f, 0.35f, 1f) };
            }
            if (_decalMat == null && unlit != null)
            {
                _decalMat = new Material(unlit) { color = new Color(0.08f, 0.07f, 0.06f, 0.9f) };
            }
            if (_bloodMat == null && (partUnlit != null || unlit != null))
            {
                _bloodMat = new Material(partUnlit != null ? partUnlit : unlit) { color = new Color(0.65f, 0.03f, 0.03f, 0.95f) };
            }
            if (_casingMat == null && lit != null)
            {
                _casingMat = new Material(lit) { color = new Color(0.78f, 0.62f, 0.29f, 1f) };
                _casingMat.SetFloat("_Metallic", 0.9f);
                _casingMat.SetFloat("_Smoothness", 0.72f);
            }
            if (_flashMat == null && (partUnlit != null || unlit != null))
            {
                _flashMat = new Material(partUnlit != null ? partUnlit : unlit) { color = new Color(1f, 0.72f, 0.25f, 0.9f) };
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
            if (_casingMesh == null)
            {
                var c = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Mesh src = c.GetComponent<MeshFilter>().sharedMesh;
                // Dựng bản scale nhỏ sẵn (bán kính ~4.5mm, dài 4.5cm) dùng chung.
                _casingMesh = Instantiate(src);
                Vector3[] verts = _casingMesh.vertices;
                for (int i = 0; i < verts.Length; i++)
                {
                    verts[i] = new Vector3(verts[i].x * 0.009f, verts[i].y * 0.0225f, verts[i].z * 0.009f);
                }
                _casingMesh.vertices = verts;
                _casingMesh.RecalculateBounds();
                DestroyImmediateOrRuntime(c);
            }
        }

        private static void DestroyImmediateOrRuntime(GameObject go)
        {
            if (Application.isPlaying) Destroy(go);
            else DestroyImmediate(go);
        }
    }
}
