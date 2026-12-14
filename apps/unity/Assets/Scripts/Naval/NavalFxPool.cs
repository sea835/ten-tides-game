using System;
using System.Collections.Generic;
using TenTides.Core;
using TenTides.Core.Naval;
using TenTides.Core.Protocol;
using TenTides.FxGuards;
using TenTides.Net.Schema;
using TenTides.Settings;
using UnityEngine;
using UnityEngine.Rendering;

namespace TenTides.NavalView
{
    public struct NavalFloatingText
    {
        public Vector3 WorldPos;
        public string Text;
        public string Kind; // "foe", "own", "fire", "wreck"
        public float BornSec;
        public float Size;
    }

    /// <summary>
    /// Pool hiệu ứng hải chiến: đạn pháo/bom bay cầu vồng (NavalGeometry.BallisticAt + RayShip),
    /// đạn vạch phòng không/máy bay, cột nước, nổ, chớp nòng, đám cháy bộ phận, bọt sóng đuôi tàu,
    /// tàu nổ dây chuyền khi chìm và vết cháy xém trên thân tàu. Không Instantiate/Destroy trong lúc chiến đấu.
    /// </summary>
    public sealed partial class NavalFxPool : MonoBehaviour
    {
        public const int MaxShells = 64;
        public const int MaxTracers = 64;
        public const int MaxBlasts = 32;
        public const int MaxSplashes = 32;
        public const int MaxFlashes = 32;
        public const int MaxFires = 24;
        public const int MaxWakes = 48;
        public const int MaxDamageMarks = 96;
        public const float FloatLifeSec = 1.8f;
        /// <summary>Số tàu bị thương tối đa có cột khói cùng lúc, và số khối khói mỗi cột.</summary>
        public const int MaxHullPlumes = 8;
        public const int PuffsPerPlume = 5;
        /// <summary>HP/HPmax dưới mức này tàu bốc khói trắng; dưới mức kế tiếp thì khói đen kèm lửa ở thân.</summary>
        public const float HullSmokeBelow = 0.60f;
        public const float HullFireBelow = 0.30f;

        private struct ShellSlot
        {
            public bool Active;
            public GameObject Go;
            public V3 Origin;
            public V3 Vel;
            public double BornSec;
            public double Gravity;
            public string Weapon;
            public string FromShip;
        }

        private struct TracerSlot
        {
            public bool Active;
            public LineRenderer Line;
            public Vector3 Origin;
            public Vector3 Dir;
            public float Speed;
            public float Range;
            public float BornSec;
            public float Duration;
        }

        private struct BlastSlot
        {
            public bool Active;
            public GameObject Go;
            public float BornSec;
            public float Duration;
            public float MaxRadius;
        }

        private struct SplashSlot
        {
            public bool Active;
            public GameObject Go;
            public Transform Column;
            public Transform Ring;
            public float BornSec;
            public float Duration;
            public float Size;
        }

        private struct FlashSlot
        {
            public bool Active;
            public GameObject Go;
            public float BornSec;
            public float Duration;
            public float Scale;
        }

        private struct FireSlot
        {
            public bool Active;
            public GameObject Go;
            public Transform Flame;
            public Transform Smoke;
            public float Seed;
        }

        private struct PlumeSlot
        {
            public bool Active;
            public int Tier;
            public GameObject Root;
            public Transform[] Puffs;
            public Renderer[] PuffRenderers;
            public Transform Flame;
        }

        private struct WakeSlot
        {
            public bool Active;
            public GameObject Go;
            public Vector3 Vel;
            public float BornSec;
            public float Life;
            public float BaseSize;
            public float Grow;
        }

        private struct DamageMarkSlot
        {
            public bool Active;
            public GameObject Go;
            public string ShipId;
            public V3 LocalPos;
            public Vector3 LocalNormal;
            public float Radius;
        }

        private struct SinkerEntry
        {
            public string ShipId;
            public double BornSec;
            public double NextBlastSec;
            public double LastX, LastZ;
        }

        private readonly ShellSlot[] _shells = new ShellSlot[MaxShells];
        private readonly TracerSlot[] _tracers = new TracerSlot[MaxTracers];
        private readonly BlastSlot[] _blasts = new BlastSlot[MaxBlasts];
        private readonly SplashSlot[] _splashes = new SplashSlot[MaxSplashes];
        private readonly FlashSlot[] _flashes = new FlashSlot[MaxFlashes];
        private readonly FireSlot[] _fires = new FireSlot[MaxFires];
        private readonly PlumeSlot[] _plumes = new PlumeSlot[MaxHullPlumes];
        private readonly WakeSlot[] _wakes = new WakeSlot[MaxWakes];
        private readonly DamageMarkSlot[] _marks = new DamageMarkSlot[MaxDamageMarks];

        private readonly List<SinkerEntry> _sinkers = new List<SinkerEntry>(4);
        private readonly List<NavalFloatingText> _floats = new List<NavalFloatingText>(32);
        private readonly List<UnityEngine.Object> _ownedAssets = new List<UnityEngine.Object>();

        private int _nextShell, _nextTracer, _nextBlast, _nextSplash, _nextFlash, _nextWake, _nextMark;
        private bool _prewarmed;

        private Material _shellMat, _tracerMat, _blastMat, _splashMat, _flashMat, _flameMat, _smokeMat, _whiteSmokeMat, _wakeMat, _scorchMat;

        public int ActiveShellCount => CountActive(_shells, s => s.Active);
        public int ActiveTracerCount => CountActive(_tracers, s => s.Active);
        public int ActiveBlastCount => CountActive(_blasts, s => s.Active);
        public int ActiveSplashCount => CountActive(_splashes, s => s.Active);
        public int ActiveFlashCount => CountActive(_flashes, s => s.Active);
        public int ActiveDamageMarkCount => CountActive(_marks, s => s.Active);
        public int TotalPooledCount => MaxShells + MaxTracers + MaxBlasts + MaxSplashes + MaxFlashes + MaxFires + MaxWakes + MaxDamageMarks;
        public IReadOnlyList<NavalFloatingText> FloatingTexts => _floats;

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

            Transform shellsRoot = CreateGroup("Pool_NavalShells");
            Transform tracersRoot = CreateGroup("Pool_NavalTracers");
            Transform blastsRoot = CreateGroup("Pool_NavalBlasts");
            Transform splashesRoot = CreateGroup("Pool_NavalSplashes");
            Transform flashesRoot = CreateGroup("Pool_NavalFlashes");
            Transform firesRoot = CreateGroup("Pool_NavalFires");
            Transform wakesRoot = CreateGroup("Pool_NavalWakes");
            Transform marksRoot = CreateGroup("Pool_NavalDamageMarks");

            for (int i = 0; i < MaxShells; i++)
            {
                GameObject go = CreatePrimitiveNoCollider(PrimitiveType.Sphere, $"NavalShell_{i}", shellsRoot, _shellMat);
                go.SetActive(false);
                _shells[i].Go = go;
            }

            for (int i = 0; i < MaxTracers; i++)
            {
                var go = new GameObject($"NavalTracer_{i}");
                go.transform.SetParent(tracersRoot, false);
                var lr = go.AddComponent<LineRenderer>();
                lr.useWorldSpace = true;
                lr.positionCount = 2;
                lr.startWidth = 0.22f;
                lr.endWidth = 0.08f;
                lr.sharedMaterial = _tracerMat;
                lr.shadowCastingMode = ShadowCastingMode.Off;
                lr.receiveShadows = false;
                go.SetActive(false);
                _tracers[i].Line = lr;
            }

            for (int i = 0; i < MaxBlasts; i++)
            {
                GameObject go = CreatePrimitiveNoCollider(PrimitiveType.Sphere, $"NavalBlast_{i}", blastsRoot, _blastMat);
                go.SetActive(false);
                _blasts[i].Go = go;
            }

            for (int i = 0; i < MaxSplashes; i++)
            {
                var go = new GameObject($"NavalSplash_{i}");
                go.transform.SetParent(splashesRoot, false);
                GameObject col = CreatePrimitiveNoCollider(PrimitiveType.Cylinder, "Column", go.transform, _splashMat);
                col.transform.localPosition = new Vector3(0f, 1f, 0f);
                GameObject ring = CreatePrimitiveNoCollider(PrimitiveType.Cylinder, "Ring", go.transform, _splashMat);
                ring.transform.localScale = new Vector3(2f, 0.08f, 2f);
                go.SetActive(false);
                _splashes[i].Go = go;
                _splashes[i].Column = col.transform;
                _splashes[i].Ring = ring.transform;
            }

            for (int i = 0; i < MaxFlashes; i++)
            {
                GameObject go = CreatePrimitiveNoCollider(PrimitiveType.Sphere, $"NavalFlash_{i}", flashesRoot, _flashMat);
                go.SetActive(false);
                _flashes[i].Go = go;
            }

            for (int i = 0; i < MaxFires; i++)
            {
                var go = new GameObject($"NavalFire_{i}");
                go.transform.SetParent(firesRoot, false);
                GameObject flame = CreatePrimitiveNoCollider(PrimitiveType.Sphere, "Flame", go.transform, _flameMat);
                GameObject smoke = CreatePrimitiveNoCollider(PrimitiveType.Sphere, "Smoke", go.transform, _smokeMat);
                smoke.transform.localPosition = new Vector3(0f, 2.2f, 0f);
                go.SetActive(false);
                _fires[i].Go = go;
                _fires[i].Flame = flame.transform;
                _fires[i].Smoke = smoke.transform;
                _fires[i].Seed = i * 1.37f;
            }

            Transform plumesRoot = CreateGroup("Pool_NavalHullPlumes");
            for (int i = 0; i < MaxHullPlumes; i++)
            {
                var root = new GameObject($"NavalPlume_{i}");
                root.transform.SetParent(plumesRoot, false);
                var puffs = new Transform[PuffsPerPlume];
                var rends = new Renderer[PuffsPerPlume];
                for (int k = 0; k < PuffsPerPlume; k++)
                {
                    GameObject puff = CreatePrimitiveNoCollider(PrimitiveType.Sphere, $"Puff_{k}", root.transform, _whiteSmokeMat);
                    puffs[k] = puff.transform;
                    rends[k] = puff.GetComponent<MeshRenderer>();
                }
                GameObject flame = CreatePrimitiveNoCollider(PrimitiveType.Sphere, "Flame", root.transform, _flameMat);
                root.SetActive(false);
                _plumes[i].Root = root;
                _plumes[i].Puffs = puffs;
                _plumes[i].PuffRenderers = rends;
                _plumes[i].Flame = flame.transform;
            }

            for (int i = 0; i < MaxWakes; i++)
            {
                GameObject go = CreatePrimitiveNoCollider(PrimitiveType.Cylinder, $"NavalWake_{i}", wakesRoot, _wakeMat);
                go.transform.localScale = new Vector3(1f, 0.06f, 1f);
                go.SetActive(false);
                _wakes[i].Go = go;
            }

            for (int i = 0; i < MaxDamageMarks; i++)
            {
                GameObject go = CreatePrimitiveNoCollider(PrimitiveType.Quad, $"NavalScorch_{i}", marksRoot, _scorchMat);
                go.SetActive(false);
                _marks[i].Go = go;
            }

            BuildSmokeBillboards(firesRoot); // hook SMOKE (NavalFxPool.Smoke.cs): khói cháy/khói thân tàu thành hạt billboard khói lit
        }

        public void HandleNavalFx(NavalFxMessage m, NavalState navalState, string myTeam, double nowSec, Func<string, ShipPose?> shipPoseLookup)
        {
            if (m == null) return;
            Prewarm();

            switch (m.k)
            {
                case "shell":
                {
                    double[] v = m.v ?? new[] { 0.0, 0.0, 0.0 };
                    double vx = v.Length > 0 ? v[0] : 0.0;
                    double vy = v.Length > 1 ? v[1] : 0.0;
                    double vz = v.Length > 2 ? v[2] : 0.0;
                    SpawnShell(new V3(m.x, m.y, m.z), new V3(vx, vy, vz), m.weapon ?? "bbGun", m.ship ?? "", nowSec);
                    bool big = m.weapon == "bbGun";
                    SpawnFlash(NavalUtils.WebToUnityPos(m.x, m.y, m.z), (float)nowSec, big ? 2.4f : 1.2f, 0.16f);
                    break;
                }
                case "bomb":
                {
                    double[] v = m.v ?? new[] { 0.0, 0.0, 0.0 };
                    double vx = v.Length > 0 ? v[0] : 0.0;
                    double vy = v.Length > 1 ? v[1] : 0.0;
                    double vz = v.Length > 2 ? v[2] : 0.0;
                    SpawnShell(new V3(m.x, m.y, m.z), new V3(vx, vy, vz), "bomb", "", nowSec);
                    break;
                }
                case "splash":
                {
                    float size = m.weapon == "bbGun" ? 2.2f : m.weapon == "ddGun" ? 1.2f : m.weapon == "bomb" ? 2.0f : m.weapon == "missile" ? 1.6f : m.weapon == "rocket" ? 0.9f : 1.4f;
                    SpawnSplash(NavalUtils.WebToUnityPos(m.x, 0.0, m.z), (float)nowSec, size, 1.5f);
                    if (m.weapon == "missile" || m.weapon == "bomb")
                    {
                        SpawnBlast(NavalUtils.WebToUnityPos(m.x, 0.5, m.z), (float)nowSec, 5.5f, 0.55f);
                    }
                    break;
                }
                case "dmg":
                {
                    double dmg = m.dmg ?? 0.0;
                    if (!string.IsNullOrEmpty(m.ship) && navalState?.ships != null && navalState.ships.TryGetValue(m.ship, out ShipState s) && s != null)
                    {
                        ShipPose? pose = shipPoseLookup?.Invoke(m.ship) ?? new ShipPose(s.x, s.y, s.z, s.rotY);
                        AddDamageMark(m.ship, NavalShips.Get(s.cls), pose.Value, new V3(m.x, m.y, m.z), dmg);
                    }
                    string kind = !string.IsNullOrEmpty(myTeam) && myTeam == m.ship ? "own" : "foe";
                    AddFloatingText(NavalUtils.WebToUnityPos(m.x, m.y, m.z), $"-{Math.Round(dmg)}", kind, (float)nowSec, dmg >= 600 ? 1.5f : dmg >= 250 ? 1.2f : 1.0f);
                    break;
                }
                case "hit":
                    SpawnFlash(NavalUtils.WebToUnityPos(m.x, m.y, m.z), (float)nowSec, 2.2f, 0.25f);
                    break;
                case "blast":
                {
                    if (m.y < 0.6)
                    {
                        float sz = (m.weapon == "torpedo" || m.weapon == "gtorpedo") ? 2.6f : 1.4f;
                        SpawnSplash(NavalUtils.WebToUnityPos(m.x, 0.0, m.z), (float)nowSec, sz, 1.8f);
                    }
                    SpawnBlast(NavalUtils.WebToUnityPos(m.x, Math.Max(0.5, m.y), m.z), (float)nowSec, 7.5f, 0.7f);
                    break;
                }
                case "fire":
                    AddFloatingText(NavalUtils.WebToUnityPos(m.x, m.y, m.z), FireLabel(), "fire", (float)nowSec, 1.0f);
                    SpawnFlash(NavalUtils.WebToUnityPos(m.x, m.y, m.z), (float)nowSec, 1.8f, 0.3f);
                    break;
                case "wreck":
                {
                    string label = WreckLabel(null);
                    if (!string.IsNullOrEmpty(m.ship) && navalState?.ships != null && navalState.ships.TryGetValue(m.ship, out ShipState s) && s != null)
                    {
                        ShipClass cls = NavalShips.Get(s.cls);
                        ShipPart part = cls.Parts.Find(p => p.Id == m.part);
                        if (part != null) label = WreckLabel(part);
                        ShipPose? pose = shipPoseLookup?.Invoke(m.ship) ?? new ShipPose(s.x, s.y, s.z, s.rotY);
                        if (part != null)
                        {
                            V3 wp = NavalGeometry.ShipToWorld(pose.Value, part.At.X, part.At.Y, part.At.Z);
                            AddDamageMark(m.ship, cls, pose.Value, wp, 320.0);
                        }
                    }
                    AddFloatingText(NavalUtils.WebToUnityPos(m.x, m.y + 4.0, m.z), label, "wreck", (float)nowSec, 1.1f);
                    SpawnBlast(NavalUtils.WebToUnityPos(m.x, m.y, m.z), (float)nowSec, 5.0f, 0.6f);
                    break;
                }
                case "sink":
                {
                    SpawnSplash(NavalUtils.WebToUnityPos(m.x, 0.0, m.z), (float)nowSec, 3.2f, 2.4f);
                    if (!string.IsNullOrEmpty(m.ship))
                    {
                        _sinkers.RemoveAll(sk => sk.ShipId == m.ship);
                        _sinkers.Add(new SinkerEntry { ShipId = m.ship, BornSec = nowSec, NextBlastSec = nowSec, LastX = m.x, LastZ = m.z });
                    }
                    else
                    {
                        SpawnBlast(NavalUtils.WebToUnityPos(m.x, 2.0, m.z), (float)nowSec, 9.0f, 0.9f);
                    }
                    break;
                }
                case "launch":
                    SpawnFlash(NavalUtils.WebToUnityPos(m.x, m.y, m.z), (float)nowSec, m.weapon == "missile" ? 2.5f : 1.5f, 0.35f);
                    break;
                case "depth":
                    SpawnSplash(NavalUtils.WebToUnityPos(m.x, 0.0, m.z), (float)nowSec, 2.8f, 2.0f);
                    SpawnBlast(NavalUtils.WebToUnityPos(m.x, 0.5, m.z), (float)nowSec, 6.0f, 0.55f);
                    break;
                case "decoy":
                    SpawnFlash(NavalUtils.WebToUnityPos(m.x, m.y, m.z), (float)nowSec, 3.0f, 1.2f);
                    break;
                case "down":
                    SpawnBlast(NavalUtils.WebToUnityPos(m.x, m.y, m.z), (float)nowSec, 6.5f, 0.7f);
                    break;
                case "jet":
                {
                    double[] d = m.v ?? new[] { 0.0, 0.0, 1.0 };
                    double dx = d.Length > 0 ? d[0] : 0.0;
                    double dy = d.Length > 1 ? d[1] : 0.0;
                    double dz = d.Length > 2 ? d[2] : 1.0;
                    double yaw = Math.Atan2(dx, dz);
                    double reach = NavalWeapons.Of("jetGun").Range;
                    double spd = NavalWeapons.Of("jetGun").Speed;
                    foreach (double side in new[] { -1.0, 1.0 })
                    {
                        double ox = m.x + Math.Cos(yaw) * side * 2.2 + dx * 4.0;
                        double oz = m.z - Math.Sin(yaw) * side * 2.2 + dz * 4.0;
                        SpawnTracer(NavalUtils.WebToUnityPos(ox, m.y, oz),
                            new Vector3((float)-dx, (float)dy, (float)dz).normalized,
                            (float)spd, (float)reach, (float)nowSec);
                    }
                    break;
                }
            }
        }

        public void EmitAaVolley(ShipState s, ShipPose pose, NavalState navalState, double nowSec)
        {
            if (s == null || navalState == null) return;
            Prewarm();
            ShipClass cls = NavalShips.Get(s.cls);
            NavalWeapon w = NavalWeapons.Of("aa");
            V3 eyeLocal = NavalGeometry.AaEye(cls);
            V3 eye = NavalGeometry.ShipToWorld(pose, eyeLocal.X, eyeLocal.Y, eyeLocal.Z);

            var air = new List<V3>();
            if (navalState.units != null)
            {
                foreach (KeyValuePair<string, NavalUnitState> kv in navalState.units)
                {
                    NavalUnitState u = kv.Value;
                    if (u != null && u.team != s.team && (u.kind == "missile" || u.kind == "plane"))
                    {
                        air.Add(new V3(u.x, u.y, u.z));
                    }
                }
            }

            V3 aim = NavalGeometry.AaAimPoint(eye, s.aaYaw, Math.Max(-0.2, s.aaPitch), air);
            foreach (ShipPart part in cls.Parts)
            {
                ShipMount m = part.Mount;
                if (m == null || m.Weapon != "aa") continue;
                if (s.parts != null && s.parts.TryGetValue(part.Id, out byte hp) && hp <= 0) continue;
                V3 pv = NavalGeometry.ShipToWorld(pose, m.Pivot.X, m.Pivot.Y, m.Pivot.Z);
                double toYaw = Math.Atan2(aim.X - pv.X, aim.Z - pv.Z);
                if (!NavalGeometry.MountCovers(pose, m, toYaw)) continue;

                double pitch = Math.Max(-0.2, Math.Atan2(aim.Y - pv.Y, JsMath.Hypot(aim.X - pv.X, aim.Z - pv.Z)));
                double cp = Math.Cos(pitch);
                double dx = Math.Sin(toYaw) * cp;
                double dy = Math.Sin(pitch);
                double dz = Math.Cos(toYaw) * cp;
                double ox = pv.X + dx * m.Barrel;
                double oy = pv.Y + dy * m.Barrel;
                double oz = pv.Z + dz * m.Barrel;

                Vector3 uo = NavalUtils.WebToUnityPos(ox, oy, oz);
                Vector3 ud = new Vector3((float)-dx, (float)dy, (float)dz).normalized;
                SpawnTracer(uo, ud, (float)w.Speed, (float)w.Range, (float)nowSec);
                SpawnFlash(uo, (float)nowSec, 0.75f, 0.08f);
            }
        }

        public void SpawnWake(Vector3 unityPos, Vector3 unityVel, float size, float grow, float life, double nowSec)
        {
            Prewarm();
            ref WakeSlot slot = ref _wakes[_nextWake];
            _nextWake = (_nextWake + 1) % MaxWakes;
            slot.Active = true;
            slot.BornSec = (float)nowSec;
            slot.Life = life;
            slot.BaseSize = size;
            slot.Grow = grow;
            slot.Vel = unityVel;
            slot.Go.transform.position = unityPos;
            slot.Go.transform.localScale = new Vector3(size, 0.06f, size);
            slot.Go.SetActive(true);
        }

        public void ClearMarksForShip(string shipId)
        {
            for (int i = 0; i < MaxDamageMarks; i++)
            {
                if (_marks[i].Active && _marks[i].ShipId == shipId)
                {
                    _marks[i].Active = false;
                    if (_marks[i].Go != null) _marks[i].Go.SetActive(false);
                }
            }
        }

        public void Step(double nowSec, float dt, NavalState navalState, Func<string, ShipPose?> shipPoseLookup)
        {
            if (!_prewarmed) return;
            float nowF = (float)nowSec;

            // 1. Shells
            for (int i = 0; i < MaxShells; i++)
            {
                ref ShellSlot sh = ref _shells[i];
                if (!sh.Active) continue;
                double age = nowSec - sh.BornSec;
                V3 p = NavalGeometry.BallisticAt(sh.Origin, sh.Vel, age, sh.Gravity);
                V3 prev = NavalGeometry.BallisticAt(sh.Origin, sh.Vel, Math.Max(0.0, age - 1.0 / 30.0), sh.Gravity);
                bool done = p.Y < 0.0 || age > 30.0;

                if (!done && navalState?.ships != null)
                {
                    V3 seg = new V3(p.X - prev.X, p.Y - prev.Y, p.Z - prev.Z);
                    double len = JsMath.Hypot(seg.X, seg.Y, seg.Z);
                    if (len > 1e-3)
                    {
                        V3 dir = new V3(seg.X / len, seg.Y / len, seg.Z / len);
                        foreach (KeyValuePair<string, ShipState> kv in navalState.ships)
                        {
                            ShipState s = kv.Value;
                            if (s == null || s.sunk || (kv.Key == sh.FromShip && age < 1.5)) continue;
                            ShipPose? pose = shipPoseLookup?.Invoke(kv.Key);
                            if (pose.HasValue && NavalGeometry.RayShip(NavalShips.Get(s.cls), pose.Value, prev, dir, len).HasValue)
                            {
                                done = true;
                                break;
                            }
                        }
                    }
                }

                if (done)
                {
                    sh.Active = false;
                    sh.Go.SetActive(false);
                }
                else
                {
                    sh.Go.transform.position = NavalUtils.WebToUnityPos(p);
                    float r = sh.Weapon == "bbGun" || sh.Weapon == "bomb" || sh.Weapon == "rocket" ? 0.55f : 0.35f;
                    sh.Go.transform.localScale = new Vector3(r, r, r);
                }
            }

            // 2. Tracers
            for (int i = 0; i < MaxTracers; i++)
            {
                ref TracerSlot tr = ref _tracers[i];
                if (!tr.Active) continue;
                float age = nowF - tr.BornSec;
                if (age >= tr.Duration)
                {
                    tr.Active = false;
                    tr.Line.gameObject.SetActive(false);
                }
                else
                {
                    float headDist = Mathf.Min(tr.Range, age * tr.Speed);
                    float tailDist = Mathf.Max(0f, headDist - 18f);
                    Vector3 tail = tr.Origin + tr.Dir * tailDist;
                    Vector3 head = tr.Origin + tr.Dir * headDist;
                    if (!FxRenderGuard.IsValidTracerEndpoints(tail, head, FxGuardSource.NavalTracer))
                    {
                        tr.Active = false;
                        tr.Line.gameObject.SetActive(false);
                        continue;
                    }

                    tr.Line.SetPosition(0, tail);
                    tr.Line.SetPosition(1, head);
                }
            }

            // 3. Blasts
            for (int i = 0; i < MaxBlasts; i++)
            {
                ref BlastSlot b = ref _blasts[i];
                if (!b.Active) continue;
                float t = (nowF - b.BornSec) / b.Duration;
                if (t >= 1f)
                {
                    b.Active = false;
                    b.Go.SetActive(false);
                }
                else
                {
                    float s = b.MaxRadius * Mathf.Sin(t * Mathf.PI * 0.65f);
                    b.Go.transform.localScale = new Vector3(s, s, s);
                }
            }

            // 4. Splashes
            for (int i = 0; i < MaxSplashes; i++)
            {
                ref SplashSlot sp = ref _splashes[i];
                if (!sp.Active) continue;
                float t = (nowF - sp.BornSec) / sp.Duration;
                if (t >= 1f)
                {
                    sp.Active = false;
                    sp.Go.SetActive(false);
                }
                else
                {
                    float rise = Mathf.Sin(t * Mathf.PI);
                    float h = 4.5f * sp.Size * rise;
                    float w = sp.Size * (0.9f + t * 0.8f);
                    sp.Column.localPosition = new Vector3(0f, h * 0.5f, 0f);
                    sp.Column.localScale = new Vector3(w, Mathf.Max(0.1f, h * 0.5f), w);
                    float ringR = sp.Size * (1.2f + t * 4.0f);
                    sp.Ring.localScale = new Vector3(ringR, 0.08f, ringR);
                }
            }

            // 5. Flashes
            for (int i = 0; i < MaxFlashes; i++)
            {
                ref FlashSlot f = ref _flashes[i];
                if (!f.Active) continue;
                float t = (nowF - f.BornSec) / f.Duration;
                if (t >= 1f)
                {
                    f.Active = false;
                    f.Go.SetActive(false);
                }
                else
                {
                    float s = f.Scale * (1f - t * 0.5f);
                    f.Go.transform.localScale = new Vector3(s, s, s);
                }
            }

            // 6. Wakes
            for (int i = 0; i < MaxWakes; i++)
            {
                ref WakeSlot w = ref _wakes[i];
                if (!w.Active) continue;
                float age = nowF - w.BornSec;
                if (age >= w.Life)
                {
                    w.Active = false;
                    w.Go.SetActive(false);
                }
                else
                {
                    w.Go.transform.position += w.Vel * dt;
                    float s = w.BaseSize + age * w.Grow;
                    w.Go.transform.localScale = new Vector3(s, 0.05f, s);
                }
            }

            // 7. Sinking chain explosions
            for (int i = _sinkers.Count - 1; i >= 0; i--)
            {
                SinkerEntry sk = _sinkers[i];
                double age = nowSec - sk.BornSec;
                if (age > 12.0)
                {
                    _sinkers.RemoveAt(i);
                    continue;
                }
                if (nowSec >= sk.NextBlastSec)
                {
                    ShipPose? pose = shipPoseLookup?.Invoke(sk.ShipId);
                    double bx = pose.HasValue ? pose.Value.X : sk.LastX;
                    double bz = pose.HasValue ? pose.Value.Z : sk.LastZ;
                    sk.LastX = bx;
                    sk.LastZ = bz;
                    sk.NextBlastSec = nowSec + 0.5 + age * 0.12;
                    _sinkers[i] = sk;
                    SpawnBlast(NavalUtils.WebToUnityPos(bx, 2.5, bz), nowF, 8.5f, 0.8f);
                }
            }

            // 8. Fires on active ships
            int fireIdx = 0;
            if (navalState?.ships != null)
            {
                foreach (KeyValuePair<string, ShipState> kv in navalState.ships)
                {
                    ShipState s = kv.Value;
                    if (s == null || s.fires == null || s.fires.Count == 0) continue;
                    ShipPose? pose = shipPoseLookup?.Invoke(kv.Key);
                    if (!pose.HasValue) continue;
                    if (s.cls == "submarine" && s.y < -3.0) continue;

                    ShipClass cls = NavalShips.Get(s.cls);
                    foreach (KeyValuePair<string, byte> fk in s.fires)
                    {
                        if (fireIdx >= MaxFires) break;
                        V3 lp = NavalGeometry.FirePointOf(cls, fk.Key);
                        V3 wp = NavalGeometry.ShipToWorld(pose.Value, lp.X, lp.Y, lp.Z);
                        float k = Mathf.Clamp01(fk.Value / 100f);
                        ref FireSlot fs = ref _fires[fireIdx++];
                        fs.Active = true;
                        fs.Go.transform.position = NavalUtils.WebToUnityPos(wp);
                        float pulse = 0.85f + 0.25f * Mathf.Sin(nowF * 9f + fs.Seed);
                        float flameS = (1.1f + k * 1.4f) * pulse;
                        float smokeS = (1.6f + k * 1.8f) * (1f + 0.12f * Mathf.Cos(nowF * 4f + fs.Seed));
                        fs.Flame.localPosition = new Vector3(0f, flameS * 0.45f, 0f);
                        fs.Flame.localScale = new Vector3(flameS, flameS * 1.35f, flameS);
                        fs.Smoke.localPosition = new Vector3(0f, 2.0f + k * 2.2f, 0f);
                        fs.Smoke.localScale = new Vector3(smokeS, smokeS, smokeS);
                        fs.Go.SetActive(true);
                    }
                }
            }
            for (int i = fireIdx; i < MaxFires; i++)
            {
                if (_fires[i].Active)
                {
                    _fires[i].Active = false;
                    _fires[i].Go.SetActive(false);
                }
            }

            // 8b. Khói/lửa theo cấp HP của thân tàu (không cần HUD vẫn đọc được tàu địch sắp chìm)
            StepHullPlumes(nowF, navalState, shipPoseLookup);
            UpdateSmokeBillboards(); // hook SMOKE: đẩy vị trí/cỡ các cụm khói vừa cập nhật vào hệ hạt

            // 9. Update damage marks attached to ships
            for (int i = 0; i < MaxDamageMarks; i++)
            {
                ref DamageMarkSlot dm = ref _marks[i];
                if (!dm.Active) continue;
                ShipPose? pose = shipPoseLookup?.Invoke(dm.ShipId);
                if (!pose.HasValue)
                {
                    dm.Active = false;
                    dm.Go.SetActive(false);
                    continue;
                }
                V3 wp = NavalGeometry.ShipToWorld(pose.Value, dm.LocalPos.X, dm.LocalPos.Y, dm.LocalPos.Z);
                Quaternion shipRot = NavalUtils.WebToUnityRot(pose.Value.RotY);
                Vector3 worldN = shipRot * dm.LocalNormal;
                dm.Go.transform.position = NavalUtils.WebToUnityPos(wp) + worldN * 0.06f;
                dm.Go.transform.rotation = Quaternion.LookRotation(-worldN, Vector3.up);
            }

            // 10. Prune expired floating texts
            for (int i = _floats.Count - 1; i >= 0; i--)
            {
                if (nowF - _floats[i].BornSec > FloatLifeSec)
                {
                    _floats.RemoveAt(i);
                }
            }
        }

        private void SpawnShell(V3 origin, V3 vel, string weapon, string fromShip, double nowSec)
        {
            ref ShellSlot slot = ref _shells[_nextShell];
            _nextShell = (_nextShell + 1) % MaxShells;
            slot.Active = true;
            slot.Origin = origin;
            slot.Vel = vel;
            slot.BornSec = nowSec;
            slot.Weapon = weapon ?? "bbGun";
            slot.Gravity = slot.Weapon == "rocket" ? NavalConst.RocketGravity : 9.81;
            slot.FromShip = fromShip ?? "";
            slot.Go.transform.position = NavalUtils.WebToUnityPos(origin);
            slot.Go.SetActive(true);
        }

        private void SpawnTracer(Vector3 origin, Vector3 dir, float speed, float range, float nowSec)
        {
            if (!FxRenderGuard.IsValidNavalTracer(origin, dir, speed, range, nowSec, out float effectiveSpeed, out float effectiveRange)) return;

            ref TracerSlot slot = ref _tracers[_nextTracer];
            _nextTracer = (_nextTracer + 1) % MaxTracers;
            slot.Active = true;
            slot.Origin = origin;
            slot.Dir = dir;
            slot.Speed = effectiveSpeed;
            slot.Range = effectiveRange;
            slot.BornSec = nowSec;
            slot.Duration = slot.Range / slot.Speed;
            slot.Line.SetPosition(0, origin);
            slot.Line.SetPosition(1, origin + dir * 4f);
            slot.Line.gameObject.SetActive(true);
        }

        private void SpawnBlast(Vector3 pos, float nowSec, float maxRadius, float duration)
        {
            ref BlastSlot slot = ref _blasts[_nextBlast];
            _nextBlast = (_nextBlast + 1) % MaxBlasts;
            slot.Active = true;
            slot.BornSec = nowSec;
            slot.Duration = duration;
            slot.MaxRadius = maxRadius;
            slot.Go.transform.position = pos;
            slot.Go.transform.localScale = Vector3.one;
            slot.Go.SetActive(true);
        }

        private void SpawnSplash(Vector3 pos, float nowSec, float size, float duration)
        {
            ref SplashSlot slot = ref _splashes[_nextSplash];
            _nextSplash = (_nextSplash + 1) % MaxSplashes;
            slot.Active = true;
            slot.BornSec = nowSec;
            slot.Duration = duration;
            slot.Size = size;
            slot.Go.transform.position = pos;
            slot.Go.SetActive(true);
        }

        private void SpawnFlash(Vector3 pos, float nowSec, float scale, float duration)
        {
            ref FlashSlot slot = ref _flashes[_nextFlash];
            _nextFlash = (_nextFlash + 1) % MaxFlashes;
            slot.Active = true;
            slot.BornSec = nowSec;
            slot.Duration = duration;
            slot.Scale = scale;
            slot.Go.transform.position = pos;
            slot.Go.transform.localScale = new Vector3(scale, scale, scale);
            slot.Go.SetActive(true);
        }

        private void AddDamageMark(string shipId, ShipClass cls, ShipPose pose, V3 worldAt, double dmg)
        {
            V3 l = NavalGeometry.WorldToShip(pose, worldAt.X, worldAt.Y, worldAt.Z);
            double ly = Math.Max(l.Y, 0.6 - pose.Y);
            if (!double.IsFinite(l.X) || !double.IsFinite(ly) || !double.IsFinite(l.Z)) return;

            Vector3 nWeb = SurfaceNormal(cls, l.X, ly, l.Z);
            Vector3 nUnity = new Vector3(-nWeb.x, nWeb.y, nWeb.z).normalized;
            float radius = Mathf.Min(6.5f, 1.1f + (float)dmg / 110f);

            ref DamageMarkSlot slot = ref _marks[_nextMark];
            _nextMark = (_nextMark + 1) % MaxDamageMarks;
            slot.Active = true;
            slot.ShipId = shipId;
            slot.LocalPos = new V3(l.X, ly, l.Z);
            slot.LocalNormal = nUnity;
            slot.Radius = radius;
            slot.Go.transform.localScale = new Vector3(radius * 2f, radius * 2f, 1f);
            V3 wp = NavalGeometry.ShipToWorld(pose, slot.LocalPos.X, slot.LocalPos.Y, slot.LocalPos.Z);
            Quaternion shipRot = NavalUtils.WebToUnityRot(pose.RotY);
            Vector3 wn = shipRot * nUnity;
            slot.Go.transform.position = NavalUtils.WebToUnityPos(wp) + wn * 0.06f;
            slot.Go.transform.rotation = Quaternion.LookRotation(-wn, Vector3.up);
            slot.Go.SetActive(true);
        }

        /// <summary>Chữ nổi khi một bộ phận bốc cháy, theo ngôn ngữ hiện tại.</summary>
        public static string FireLabel() => TenTides.Localization.Loc.Tr("CHÁY!");

        /// <summary>Chữ nổi khi tàu/bộ phận bị phá hủy (part null thì chỉ chữ chung), theo ngôn ngữ hiện tại.</summary>
        public static string WreckLabel(ShipPart part) =>
            part == null ? TenTides.Localization.Loc.Tr("PHÁ HỦY") : TenTides.Localization.Loc.Tr("PHÁ HỦY: {0}", NavalUtils.PartName(part));

        private void AddFloatingText(Vector3 worldPos, string text, string kind, float nowSec, float size)
        {
            if (_floats.Count >= 32) _floats.RemoveAt(0);
            _floats.Add(new NavalFloatingText { WorldPos = worldPos, Text = text, Kind = kind, BornSec = nowSec, Size = size });
        }

        private static Vector3 SurfaceNormal(ShipClass cls, double x, double y, double z)
        {
            double best = double.PositiveInfinity;
            Vector3 n = Vector3.up;
            foreach (ShipBox b in cls.Boxes)
            {
                if (NavalGeometry.Truthy(b.Pitch) || b.Mat == "rail") continue;
                double dx = x - b.X, dy = y - b.Y, dz = z - b.Z;
                const double m = 1.2;
                if (Math.Abs(dx) > b.W * 0.5 + m || Math.Abs(dy) > b.H * 0.5 + m || Math.Abs(dz) > b.D * 0.5 + m) continue;
                (double dist, Vector3 fn)[] faces =
                {
                    (Math.Abs(b.W * 0.5 - Math.Abs(dx)), new Vector3(dx >= 0 ? 1f : -1f, 0f, 0f)),
                    (Math.Abs(b.H * 0.5 - Math.Abs(dy)), new Vector3(0f, dy >= 0 ? 1f : -1f, 0f)),
                    (Math.Abs(b.D * 0.5 - Math.Abs(dz)), new Vector3(0f, 0f, dz >= 0 ? 1f : -1f)),
                };
                foreach (var f in faces)
                {
                    if (f.fn.y < 0f) continue;
                    if (f.dist < best) { best = f.dist; n = f.fn; }
                }
            }
            if (double.IsPositiveInfinity(best))
            {
                n = Math.Abs(x) > cls.Beam * 0.3 ? new Vector3(x >= 0 ? 1f : -1f, 0f, 0f) : Vector3.up;
            }
            return n;
        }

        private Transform CreateGroup(string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            return go.transform;
        }

        private static GameObject CreatePrimitiveNoCollider(PrimitiveType type, string name, Transform parent, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            Collider col = go.GetComponent<Collider>();
            if (col != null)
            {
                if (Application.isPlaying) Destroy(col);
                else DestroyImmediate(col);
            }
            var mr = go.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }
            return go;
        }

        private void EnsureMaterials()
        {
            if (_shellMat != null) return;
            Shader unlit = ShaderLibrary.ResolveUnlit();
            Shader lit = ShaderLibrary.ResolveLit();

            Material MakeUnlit(string name, Color col)
            {
                var m = new Material(unlit) { name = name };
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", col);
                if (m.HasProperty("_Color")) m.SetColor("_Color", col);
                _ownedAssets.Add(m);
                return m;
            }

            _shellMat = MakeUnlit("NavalFx_Shell", new Color(1.0f, 0.72f, 0.35f, 1f));
            _tracerMat = MakeUnlit("NavalFx_Tracer", new Color(1.0f, 0.85f, 0.45f, 1f));
            _blastMat = MakeUnlit("NavalFx_Blast", new Color(1.0f, 0.48f, 0.12f, 0.9f));
            _splashMat = MakeUnlit("NavalFx_Splash", new Color(0.88f, 0.93f, 0.97f, 0.78f));
            _flashMat = MakeUnlit("NavalFx_Flash", new Color(1.0f, 0.78f, 0.32f, 1f));
            _flameMat = MakeUnlit("NavalFx_Flame", new Color(1.0f, 0.45f, 0.10f, 0.9f));
            _smokeMat = MakeUnlit("NavalFx_Smoke", new Color(0.12f, 0.11f, 0.10f, 0.65f));
            _whiteSmokeMat = MakeUnlit("NavalFx_SmokeWhite", new Color(0.82f, 0.83f, 0.84f, 0.5f));
            _wakeMat = MakeUnlit("NavalFx_Wake", new Color(0.92f, 0.95f, 0.98f, 0.45f));

            _scorchMat = new Material(lit) { name = "NavalFx_Scorch" };
            if (_scorchMat.HasProperty("_BaseColor")) _scorchMat.SetColor("_BaseColor", new Color(0.05f, 0.045f, 0.04f, 1f));
            if (_scorchMat.HasProperty("_Smoothness")) _scorchMat.SetFloat("_Smoothness", 0.0f);
            _ownedAssets.Add(_scorchMat);
        }

        /// <summary>
        /// Cấp hư hại của thân tàu: 0 nguyên, 1 khói trắng (dưới 60% HP), 2 khói đen kèm lửa (dưới 30% HP), 3 đã chìm.
        /// Cùng ngưỡng với VehicleDamageLogic của xe mặt đất.
        /// </summary>
        public static int HullDamageTier(double hp, double maxHp, bool sunk)
        {
            if (sunk || hp <= 0.0) return 3;
            double f = maxHp > 0.0 ? Math.Min(1.0, hp / maxHp) : 1.0;
            if (f < HullFireBelow) return 2;
            if (f < HullSmokeBelow) return 1;
            return 0;
        }

        private void StepHullPlumes(float nowF, NavalState navalState, Func<string, ShipPose?> shipPoseLookup)
        {
            int used = 0;
            if (navalState?.ships != null)
            {
                foreach (KeyValuePair<string, ShipState> kv in navalState.ships)
                {
                    if (used >= MaxHullPlumes) break;
                    ShipState s = kv.Value;
                    if (s == null) continue;
                    int tier = HullDamageTier(s.hp, s.maxHp, s.sunk);
                    if (tier != 1 && tier != 2) continue;
                    if (s.cls == "submarine" && s.y < -3.0) continue;
                    ShipPose? pose = shipPoseLookup?.Invoke(kv.Key);
                    if (!pose.HasValue) continue;

                    ShipClass cls = NavalShips.Get(s.cls);
                    ref PlumeSlot pl = ref _plumes[used++];
                    if (!pl.Active || pl.Tier != tier)
                    {
                        pl.Active = true;
                        pl.Tier = tier;
                        for (int k = 0; k < PuffsPerPlume; k++)
                        {
                            pl.PuffRenderers[k].sharedMaterial = tier == 2 ? _smokeMat : _whiteSmokeMat;
                        }
                        pl.Flame.gameObject.SetActive(tier == 2);
                        pl.Root.SetActive(true);
                    }

                    // Cột khói từ phía sau giữa thân (khu vực ống khói/động cơ).
                    V3 wp = NavalGeometry.ShipToWorld(pose.Value, 0.0, cls.Deck + 0.6, -cls.Length * 0.12);
                    float size = Mathf.Clamp((float)cls.Beam * 0.22f, 0.9f, 3.2f);
                    float height = 5f + size * 2.2f;
                    float seed = Mathf.Abs(kv.Key.GetHashCode() % 97) * 0.11f;
                    pl.Root.transform.position = NavalUtils.WebToUnityPos(wp);
                    for (int k = 0; k < PuffsPerPlume; k++)
                    {
                        float u = Mathf.Repeat(nowF * 0.22f + (float)k / PuffsPerPlume + seed, 1f);
                        float fade = 1f - Mathf.SmoothStep(0.8f, 1f, u);
                        float sc = (0.55f + u * 2.4f) * size * fade;
                        Transform p = pl.Puffs[k];
                        p.localPosition = new Vector3(Mathf.Sin(k * 2.3f + nowF * 0.4f) * 0.3f * size + u * u * 3f, u * height, Mathf.Cos(k * 1.9f + nowF * 0.3f) * 0.3f * size);
                        p.localScale = new Vector3(sc, sc, sc);
                    }
                    if (tier == 2)
                    {
                        float flick = 0.8f + 0.3f * Mathf.Sin(nowF * 11f + seed) + 0.1f * Mathf.Sin(nowF * 27f);
                        pl.Flame.localPosition = new Vector3(0f, 0.5f * size, 0f);
                        pl.Flame.localScale = new Vector3(0.9f * size * flick, 1.5f * size * flick, 0.9f * size * flick);
                    }
                }
            }

            for (int i = used; i < MaxHullPlumes; i++)
            {
                if (_plumes[i].Active)
                {
                    _plumes[i].Active = false;
                    _plumes[i].Root.SetActive(false);
                }
            }
        }

        private static int CountActive<T>(T[] arr, Func<T, bool> pred)
        {
            int c = 0;
            for (int i = 0; i < arr.Length; i++) if (pred(arr[i])) c++;
            return c;
        }
    }
}
