using System;
using System.Collections.Generic;
using Colyseus;
using Colyseus.Schema;
using TenTides.Core;
using TenTides.Core.Naval;
using TenTides.Core.Protocol;
using TenTides.Map;
using TenTides.Net;
using TenTides.Net.Schema;
using TenTides.Settings;
using UnityEngine;
using UnityEngine.Rendering;

namespace TenTides.NavalView
{
    /// <summary>
    /// Quản lý thế giới hải chiến: sinh/huỷ tàu (5 lớp gồm tàu sân bay) và đơn vị (ngư lôi, tên lửa, máy bay, mồi nhử)
    /// theo IslandState.naval; nội suy/dự đoán tư thế tàu, xoay tháp pháo/phòng không, hư hại/chìm/cháy và gói navalFx.
    /// </summary>
    public sealed class NavalWorld : MonoBehaviour
    {
        public sealed class ShipEntry
        {
            public string Id;
            public string ClassId;
            public ShipClass ClassSpec;
            public ShipState State;
            public NavalShipVisuals Visuals;
            public ClientShip DeckFrame = new ClientShip();

            public double AnimX, AnimY, AnimZ, AnimRotY;
            public double SeenX, SeenZ, SeenRotY, SeenAtSec;
            public ushort LastAaShots;
            public bool InitializedAa;
            public float WakeTimer;

            public bool HasLocalOverride;
            public ShipPose LocalPose;
            public double LocalSpeed;

            public ShipPose CurrentPose => new ShipPose(AnimX, AnimY, AnimZ, AnimRotY);
        }

        public sealed class UnitEntry
        {
            public string Id;
            public string Kind;
            public string Team;
            public NavalUnitState State;
            public GameObject Root;
            public double X, Y, Z, Yaw, Pitch, Roll;
            public double SeenX, SeenY, SeenZ, Age;
            public bool Initialized;
            public float TrailTimer;

            public bool HasLocalOverride;
            public UnitPose LocalPose;
        }

        [Header("References")]
        [SerializeField] private NetClient netClient;
        [SerializeField] private RoomMapLoader roomMapLoader;
        [SerializeField] private NavalFxPool fxPool;
        [SerializeField] private NavalOcean ocean;

        private readonly Dictionary<string, ShipEntry> _ships = new Dictionary<string, ShipEntry>(StringComparer.Ordinal);
        private readonly Dictionary<string, UnitEntry> _units = new Dictionary<string, UnitEntry>(StringComparer.Ordinal);
        private readonly List<ClientShip> _clientShips = new List<ClientShip>(4);
        private readonly List<string> _removeBuffer = new List<string>();
        private readonly List<UnityEngine.Object> _unitAssets = new List<UnityEngine.Object>();

        private NavalModelBuilder _builder;
        private Room<IslandState> _boundRoom;
        private Action _offShipAdd, _offShipRemove;
        private Action _offUnitAdd, _offUnitRemove;
        private Action _offNavalFx;
        private IslandState _manualState;

        private Shader _litShader, _unlitShader;
        private Material _torpMat, _missileMat, _planeMat, _glowMat, _decoyMat;
        private readonly Dictionary<string, Material> _unitTeamMats = new Dictionary<string, Material>(StringComparer.Ordinal);

        public int SpawnedShipCount => _ships.Count;
        public int SpawnedUnitCount => _units.Count;
        public IReadOnlyDictionary<string, ShipEntry> Ships => _ships;
        public IReadOnlyDictionary<string, UnitEntry> Units => _units;
        public IList<ClientShip> ClientShips => _clientShips;
        public NavalFxPool FxPool => fxPool;
        public NavalOcean Ocean => ocean;

        private void Awake()
        {
            if (netClient == null) netClient = FindFirstObjectByType<NetClient>();
            if (roomMapLoader == null) roomMapLoader = FindFirstObjectByType<RoomMapLoader>();
            EnsureDeps();
        }

        private void OnEnable()
        {
            EnsureDeps();
            if (netClient != null)
            {
                netClient.OnRoomReady += HandleRoomReady;
                netClient.OnRoomLeft += HandleRoomLeft;
                netClient.OnStateUpdated += HandleStateUpdated;
                if (netClient.Room != null)
                {
                    BindRoom(netClient.Room);
                }
            }
        }

        private void OnDisable()
        {
            if (netClient != null)
            {
                netClient.OnRoomReady -= HandleRoomReady;
                netClient.OnRoomLeft -= HandleRoomLeft;
                netClient.OnStateUpdated -= HandleStateUpdated;
            }
            UnbindRoom();
        }

        private void OnDestroy()
        {
            ClearAll();
            _builder?.Dispose();
            _builder = null;
            for (int i = _unitAssets.Count - 1; i >= 0; i--)
            {
                if (_unitAssets[i] != null)
                {
                    if (Application.isPlaying) Destroy(_unitAssets[i]);
                    else DestroyImmediate(_unitAssets[i]);
                }
            }
            _unitAssets.Clear();
        }

        private void Update()
        {
            IslandState state = _boundRoom?.State ?? _manualState;
            if (state != null)
            {
                StepVisuals(state, Time.deltaTime, Time.realtimeSinceStartupAsDouble);
            }
        }

        public void SetReferences(NetClient net, RoomMapLoader mapLoader, NavalFxPool pool = null, NavalOcean oceanRef = null)
        {
            netClient = net;
            roomMapLoader = mapLoader;
            if (pool != null) fxPool = pool;
            if (oceanRef != null) ocean = oceanRef;
            EnsureDeps();
        }

        public bool TryGetShip(string id, out ShipEntry entry)
        {
            if (string.IsNullOrEmpty(id)) { entry = null; return false; }
            return _ships.TryGetValue(id, out entry);
        }

        public ShipPose? GetShipPose(string id)
        {
            return _ships.TryGetValue(id, out ShipEntry e) ? e.CurrentPose : (ShipPose?)null;
        }

        public void SetLocalShipOverride(string shipId, ShipPose pose, double speed)
        {
            foreach (var kv in _ships)
            {
                if (kv.Key == shipId)
                {
                    kv.Value.HasLocalOverride = true;
                    kv.Value.LocalPose = pose;
                    kv.Value.LocalSpeed = speed;
                }
                else
                {
                    kv.Value.HasLocalOverride = false;
                }
            }
        }

        public void ClearLocalShipOverride()
        {
            foreach (var kv in _ships) kv.Value.HasLocalOverride = false;
        }

        public void SetLocalUnitOverride(string unitId, UnitPose pose)
        {
            foreach (var kv in _units)
            {
                if (kv.Key == unitId)
                {
                    kv.Value.HasLocalOverride = true;
                    kv.Value.LocalPose = pose;
                }
                else
                {
                    kv.Value.HasLocalOverride = false;
                }
            }
        }

        public void ClearLocalUnitOverride()
        {
            foreach (var kv in _units) kv.Value.HasLocalOverride = false;
        }

        public void ReconcileState(IslandState state)
        {
            _manualState = state;
            EnsureDeps();

            NavalState naval = state?.naval;
            if (naval == null)
            {
                ClearAll();
                return;
            }

            // 1. Reconcile Ships
            if (naval.ships == null)
            {
                ClearShips();
            }
            else
            {
                _removeBuffer.Clear();
                foreach (var kv in _ships)
                {
                    if (!naval.ships.TryGetValue(kv.Key, out ShipState s) || s == null ||
                        !string.Equals(kv.Value.ClassId, NavalUtils.NormalizeShipClass(s.cls), StringComparison.Ordinal))
                    {
                        _removeBuffer.Add(kv.Key);
                    }
                }
                for (int i = 0; i < _removeBuffer.Count; i++) RemoveShip(_removeBuffer[i]);

                foreach (KeyValuePair<string, ShipState> kv in naval.ships)
                {
                    if (kv.Value == null) continue;
                    if (!_ships.TryGetValue(kv.Key, out ShipEntry entry))
                    {
                        SpawnShip(kv.Key, kv.Value);
                    }
                    else
                    {
                        entry.State = kv.Value;
                    }
                }
            }

            // 2. Reconcile Units
            if (naval.units == null)
            {
                ClearUnits();
            }
            else
            {
                _removeBuffer.Clear();
                foreach (var kv in _units)
                {
                    if (!naval.units.TryGetValue(kv.Key, out NavalUnitState u) || u == null || kv.Value.Kind != u.kind)
                    {
                        _removeBuffer.Add(kv.Key);
                    }
                }
                for (int i = 0; i < _removeBuffer.Count; i++) RemoveUnit(_removeBuffer[i]);

                foreach (KeyValuePair<string, NavalUnitState> kv in naval.units)
                {
                    if (kv.Value == null) continue;
                    if (!_units.TryGetValue(kv.Key, out UnitEntry uEntry))
                    {
                        SpawnUnit(kv.Key, kv.Value);
                    }
                    else
                    {
                        uEntry.State = kv.Value;
                    }
                }
            }

            RebuildClientShipList();
        }

        public void StepVisuals(IslandState state, float rawDt, double nowSec)
        {
            EnsureDeps();
            if (state?.naval != null)
            {
                int stateShips = state.naval.ships != null ? state.naval.ships.Count : 0;
                int stateUnits = state.naval.units != null ? state.naval.units.Count : 0;
                if (_ships.Count != stateShips || _units.Count != stateUnits)
                {
                    ReconcileState(state);
                }
            }

            float dt = Mathf.Min(rawDt > 0f ? rawDt : (1f / 60f), 0.05f);
            string myTeam = "";
            if (netClient != null && netClient.TryGetMyServerPlayer(out PlayerState me) && me != null)
            {
                myTeam = me.team ?? "";
            }

            Vector3 camPos = Camera.main != null ? Camera.main.transform.position : Vector3.zero;
            V3 camWeb = NavalUtils.UnityToWebPos(camPos);

            // 1. Update Ships
            foreach (var kv in _ships)
            {
                ShipEntry e = kv.Value;
                if (e.Visuals?.Root == null) continue;

                ShipState s = e.State;
                if (state?.naval?.ships != null && state.naval.ships.TryGetValue(kv.Key, out ShipState latest) && latest != null)
                {
                    s = latest;
                    e.State = latest;
                }
                if (s == null) continue;

                e.DeckFrame.Prev = e.CurrentPose;
                e.DeckFrame.HasPrev = true;

                if (e.HasLocalOverride)
                {
                    e.AnimX = e.LocalPose.X;
                    e.AnimY = e.LocalPose.Y;
                    e.AnimZ = e.LocalPose.Z;
                    e.AnimRotY = e.LocalPose.RotY;
                }
                else
                {
                    if (e.SeenX != s.x || e.SeenZ != s.z || e.SeenRotY != s.rotY)
                    {
                        e.SeenX = s.x;
                        e.SeenZ = s.z;
                        e.SeenRotY = s.rotY;
                        e.SeenAtSec = nowSec;
                    }
                    double age = Math.Min(0.3, Math.Max(0.0, nowSec - e.SeenAtSec));
                    double tx = s.x + Math.Sin(s.rotY) * s.speed * age;
                    double tz = s.z + Math.Cos(s.rotY) * s.speed * age;

                    e.AnimX += Math.Sin(e.AnimRotY) * s.speed * dt;
                    e.AnimZ += Math.Cos(e.AnimRotY) * s.speed * dt;
                    if (JsMath.Hypot(tx - e.AnimX, tz - e.AnimZ) > 25.0)
                    {
                        e.AnimX = tx;
                        e.AnimZ = tz;
                        e.AnimRotY = s.rotY;
                    }
                    else
                    {
                        double k = 1.0 - Math.Exp(-dt * 3.0);
                        e.AnimX += (tx - e.AnimX) * k;
                        e.AnimZ += (tz - e.AnimZ) * k;
                        e.AnimRotY += NavalUtils.WrapAngle(s.rotY - e.AnimRotY) * k;
                    }
                    e.AnimY += (s.y - e.AnimY) * (1.0 - Math.Exp(-dt * 4.0));
                }

                ShipPose pose = e.CurrentPose;
                e.DeckFrame.Now = pose;

                // Sinking tilt
                float sink = s.sunk ? Mathf.Clamp01((float)(-s.y / (e.ClassSpec.Deck + e.ClassSpec.Draft))) : 0f;
                Transform root = e.Visuals.Root.transform;
                root.position = NavalUtils.WebToUnityPos(pose.X, pose.Y, pose.Z);
                root.rotation = Quaternion.Euler(
                    sink * 0.22f * Mathf.Rad2Deg,
                    (float)(-pose.RotY * Mathf.Rad2Deg),
                    -sink * 0.12f * Mathf.Rad2Deg);

                // Hide distant submerged enemy submarine
                bool isEnemy = !string.IsNullOrEmpty(myTeam) && myTeam != s.team;
                double distToCam = JsMath.Hypot(pose.X - camWeb.X, pose.Z - camWeb.Z);
                bool visible = !(isEnemy && e.ClassId == "submarine" && s.y < -4.0 && distToCam > 260.0);
                if (e.Visuals.HullRoot != null && e.Visuals.HullRoot.gameObject.activeSelf != visible)
                {
                    e.Visuals.HullRoot.gameObject.SetActive(visible);
                }

                // Clear scorch marks on full-HP reset
                if (s.maxHp > 0 && s.hp >= s.maxHp)
                {
                    fxPool?.ClearMarksForShip(kv.Key);
                }

                // Shots recoil + AA volley
                if (!e.Visuals.InitializedShots)
                {
                    e.Visuals.InitializedShots = true;
                    e.Visuals.LastShots = s.shots;
                }
                else if (s.shots != e.Visuals.LastShots)
                {
                    e.Visuals.LastShots = s.shots;
                    e.Visuals.RecoilKick = 1f;
                }
                e.Visuals.RecoilKick = Mathf.Max(0f, e.Visuals.RecoilKick - dt * 2.5f);

                if (!e.InitializedAa)
                {
                    e.InitializedAa = true;
                    e.LastAaShots = s.aaShots;
                }
                else if (s.aaShots != e.LastAaShots)
                {
                    e.LastAaShots = s.aaShots;
                    if (visible) fxPool?.EmitAaVolley(s, pose, state?.naval, nowSec);
                }

                // Aim weapon mounts & update burnt parts
                AimMounts(e.Visuals, s, pose, e.Visuals.RecoilKick, dt);
                _builder.ApplyDamagedParts(e.Visuals, s);

                // Wake foam
                if (visible && !s.sunk && Math.Abs(s.speed) > 0.8 && distToCam < 750.0)
                {
                    e.WakeTimer += dt;
                    if (e.WakeTimer >= 0.15f)
                    {
                        e.WakeTimer = 0f;
                        float k = Mathf.Min(1f, (float)(Math.Abs(s.speed) / e.ClassSpec.Speed));
                        V3 stern = NavalGeometry.ShipToWorld(new ShipPose(pose.X, 0.0, pose.Z, pose.RotY), 0.0, 0.15, -e.ClassSpec.Length * 0.5);
                        fxPool?.SpawnWake(NavalUtils.WebToUnityPos(stern), Vector3.zero, 2.2f + k * 2.0f, 1.4f, 4.0f + k * 3.0f, nowSec);
                    }
                }
            }

            // 2. Update Units
            foreach (var kv in _units)
            {
                UnitEntry ue = kv.Value;
                if (ue.Root == null) continue;
                NavalUnitState u = ue.State;
                if (state?.naval?.units != null && state.naval.units.TryGetValue(kv.Key, out NavalUnitState latest) && latest != null)
                {
                    u = latest;
                    ue.State = latest;
                }
                if (u == null) continue;

                if (ue.HasLocalOverride)
                {
                    ue.X = ue.LocalPose.X;
                    ue.Y = ue.LocalPose.Y;
                    ue.Z = ue.LocalPose.Z;
                    ue.Yaw = ue.LocalPose.Yaw;
                    ue.Pitch = ue.LocalPose.Pitch;
                    ue.Roll = ue.LocalPose.Roll;
                }
                else
                {
                    if (!ue.Initialized)
                    {
                        ue.Initialized = true;
                        ue.X = u.x; ue.Y = u.y; ue.Z = u.z;
                        ue.Yaw = u.yaw; ue.Pitch = u.pitch; ue.Roll = u.roll;
                        ue.SeenX = u.x; ue.SeenY = u.y; ue.SeenZ = u.z;
                        ue.Age = 0.0;
                    }
                    else
                    {
                        if (u.x != ue.SeenX || u.y != ue.SeenY || u.z != ue.SeenZ)
                        {
                            ue.SeenX = u.x; ue.SeenY = u.y; ue.SeenZ = u.z;
                            ue.Age = 0.0;
                        }
                        else
                        {
                            ue.Age = Math.Min(0.3, ue.Age + dt);
                        }
                        double cp = Math.Cos(u.pitch);
                        double tx = u.x + Math.Sin(u.yaw) * cp * u.speed * ue.Age;
                        double ty = u.y + Math.Sin(u.pitch) * u.speed * ue.Age;
                        double tz = u.z + Math.Cos(u.yaw) * cp * u.speed * ue.Age;

                        double sp = Math.Cos(ue.Pitch);
                        ue.X += Math.Sin(ue.Yaw) * sp * u.speed * dt;
                        ue.Y += Math.Sin(ue.Pitch) * u.speed * dt;
                        ue.Z += Math.Cos(ue.Yaw) * sp * u.speed * dt;

                        double k = Math.Min(1.0, dt * 8.0);
                        if (JsMath.Hypot(tx - ue.X, tz - ue.Z) > 40.0)
                        {
                            ue.X = tx; ue.Y = ty; ue.Z = tz;
                        }
                        else
                        {
                            ue.X += (tx - ue.X) * k;
                            ue.Y += (ty - ue.Y) * k;
                            ue.Z += (tz - ue.Z) * k;
                        }
                        ue.Yaw += NavalUtils.WrapAngle(u.yaw - ue.Yaw) * k;
                        ue.Pitch += (u.pitch - ue.Pitch) * k;
                        ue.Roll += (u.roll - ue.Roll) * k;
                    }
                }

                ue.Root.transform.position = NavalUtils.WebToUnityPos(ue.X, ue.Y, ue.Z);
                ue.Root.transform.rotation = Quaternion.Euler(
                    (float)(-ue.Pitch * Mathf.Rad2Deg),
                    (float)(-ue.Yaw * Mathf.Rad2Deg),
                    (float)(-ue.Roll * Mathf.Rad2Deg));

                // Torpedo surface wake trail
                if ((ue.Kind == "torpedo" || ue.Kind == "gtorpedo") && JsMath.Hypot(ue.X - camWeb.X, ue.Z - camWeb.Z) < 900.0)
                {
                    ue.TrailTimer += dt;
                    if (ue.TrailTimer >= 0.08f)
                    {
                        ue.TrailTimer = 0f;
                        double wx = ue.X - Math.Sin(ue.Yaw) * 3.0;
                        double wz = ue.Z - Math.Cos(ue.Yaw) * 3.0;
                        fxPool?.SpawnWake(NavalUtils.WebToUnityPos(wx, 0.12, wz), Vector3.zero, 1.0f, 0.9f, 5.0f, nowSec);
                    }
                }
            }

            // 3. Step FX Pool
            fxPool?.Step(nowSec, dt, state?.naval, GetShipPose);
        }

        private static void AimMounts(NavalShipVisuals vis, ShipState s, ShipPose pose, float kick, float dt)
        {
            float blend = Mathf.Min(1f, dt * 10f);
            for (int i = 0; i < vis.Mounts.Count; i++)
            {
                ShipMountVisual mv = vis.Mounts[i];
                ShipMount mt = mv.Part.Mount;
                if (mt == null) continue;

                bool ok = s.parts == null || !s.parts.TryGetValue(mv.Part.Id, out byte hp) || hp > 0;
                if (!ok)
                {
                    mv.BarrelsPivot.localRotation = Quaternion.Euler(0.25f * Mathf.Rad2Deg, 0f, 0f);
                    continue;
                }

                double yaw = pose.RotY + mt.Rest;
                double pitch = 0.0;

                if (mt.Weapon == "bbGun" || mt.Weapon == "ddGun")
                {
                    V3 pv = NavalGeometry.ShipToWorld(pose, mt.Pivot.X, mt.Pivot.Y, mt.Pivot.Z);
                    if (s.aimX != 0.0 || s.aimZ != 0.0)
                    {
                        yaw = NavalGeometry.ClampMountYaw(pose, mt, Math.Atan2(s.aimX - pv.X, s.aimZ - pv.Z));
                        double elev = NavalGeometry.ShellElevation(NavalWeapons.Of(mt.Weapon).Speed, JsMath.Hypot(s.aimX - pv.X, s.aimZ - pv.Z), -pv.Y);
                        pitch = double.IsFinite(elev) ? elev : 0.6;
                    }
                }
                else if (mt.Weapon == "aa")
                {
                    yaw = NavalGeometry.ClampMountYaw(pose, mt, s.aaYaw != 0.0 ? s.aaYaw : yaw);
                    pitch = Math.Max(-0.1, s.aaPitch);
                }

                double localYaw = NavalUtils.WrapAngle(yaw - pose.RotY);
                float targetUnityYaw = (float)(-localYaw * Mathf.Rad2Deg);
                float curUnityYaw = mv.YawPivot.localEulerAngles.y;
                float nextUnityYaw = Mathf.LerpAngle(curUnityYaw, targetUnityYaw, blend);
                mv.YawPivot.localRotation = Quaternion.Euler(0f, nextUnityYaw, 0f);

                float targetUnityPitch = (float)(-pitch * Mathf.Rad2Deg);
                float curUnityPitch = mv.BarrelsPivot.localEulerAngles.x;
                float nextUnityPitch = Mathf.LerpAngle(curUnityPitch, targetUnityPitch, blend);
                mv.BarrelsPivot.localRotation = Quaternion.Euler(nextUnityPitch, 0f, 0f);

                float kickOffset = (mt.Weapon == "bbGun" || mt.Weapon == "ddGun") ? -kick * 1.2f : 0f;
                Vector3 lp = mv.BarrelsPivot.localPosition;
                mv.BarrelsPivot.localPosition = new Vector3(lp.x, lp.y, mv.BaseBarrelsZ + kickOffset);
            }
        }

        private void SpawnShip(string id, ShipState s)
        {
            string clsId = NavalUtils.NormalizeShipClass(s.cls);
            NavalShipVisuals vis = _builder.BuildShip(id, clsId, s.team);
            vis.Root.transform.SetParent(transform, false);
            vis.Root.transform.SetPositionAndRotation(
                NavalUtils.WebToUnityPos(s.x, s.y, s.z),
                NavalUtils.WebToUnityRot(s.rotY));

            var pose = new ShipPose(s.x, s.y, s.z, s.rotY);
            var entry = new ShipEntry
            {
                Id = id,
                ClassId = clsId,
                ClassSpec = vis.ClassSpec,
                State = s,
                Visuals = vis,
                AnimX = s.x,
                AnimY = s.y,
                AnimZ = s.z,
                AnimRotY = s.rotY,
                SeenX = s.x,
                SeenZ = s.z,
                SeenRotY = s.rotY,
                SeenAtSec = Time.realtimeSinceStartupAsDouble,
                LastAaShots = s.aaShots,
                InitializedAa = true,
            };
            entry.DeckFrame.Id = id;
            entry.DeckFrame.Cls = vis.ClassSpec;
            entry.DeckFrame.Prev = pose;
            entry.DeckFrame.Now = pose;
            entry.DeckFrame.HasPrev = false;

            _ships[id] = entry;
        }

        private void RemoveShip(string id)
        {
            if (_ships.TryGetValue(id, out ShipEntry entry))
            {
                _ships.Remove(id);
                entry.Visuals?.Dispose();
            }
        }

        private void SpawnUnit(string id, NavalUnitState u)
        {
            EnsureUnitMaterials();
            var root = new GameObject($"NavalUnit_{u.kind}_{id}");
            root.transform.SetParent(transform, false);
            root.transform.SetPositionAndRotation(
                NavalUtils.WebToUnityPos(u.x, u.y, u.z),
                Quaternion.Euler((float)(-u.pitch * Mathf.Rad2Deg), (float)(-u.yaw * Mathf.Rad2Deg), (float)(-u.roll * Mathf.Rad2Deg)));

            Material teamMat = GetUnitTeamMaterial(u.team);

            if (u.kind == "torpedo" || u.kind == "gtorpedo")
            {
                AddUnitPrim(PrimitiveType.Cylinder, root.transform, Vector3.zero, Quaternion.Euler(90f, 0f, 0f), new Vector3(0.56f, 3f, 0.56f), _torpMat);
            }
            else if (u.kind == "missile")
            {
                AddUnitPrim(PrimitiveType.Cylinder, root.transform, Vector3.zero, Quaternion.Euler(90f, 0f, 0f), new Vector3(0.64f, 2.5f, 0.64f), _missileMat);
                AddUnitPrim(PrimitiveType.Sphere, root.transform, new Vector3(0f, 0f, 2.8f), Quaternion.identity, new Vector3(0.64f, 0.64f, 1.0f), teamMat);
                AddUnitPrim(PrimitiveType.Cube, root.transform, new Vector3(0f, 0f, -2f), Quaternion.identity, new Vector3(1.5f, 0.06f, 0.6f), _missileMat);
                AddUnitPrim(PrimitiveType.Cube, root.transform, new Vector3(0f, 0f, -2f), Quaternion.identity, new Vector3(0.06f, 1.5f, 0.6f), _missileMat);
                AddUnitPrim(PrimitiveType.Sphere, root.transform, new Vector3(0f, 0f, -2.75f), Quaternion.identity, new Vector3(0.34f, 0.34f, 0.9f), _glowMat);
            }
            else if (u.kind == "plane")
            {
                AddUnitPrim(PrimitiveType.Cube, root.transform, Vector3.zero, Quaternion.identity, new Vector3(1.3f, 1.3f, 11f), _planeMat);
                AddUnitPrim(PrimitiveType.Sphere, root.transform, new Vector3(0f, 0f, 5.8f), Quaternion.identity, new Vector3(1.2f, 1.2f, 2.2f), _planeMat);
                AddUnitPrim(PrimitiveType.Sphere, root.transform, new Vector3(0f, 0.5f, 3f), Quaternion.identity, new Vector3(1f, 0.7f, 2.2f), _glowMat);
                AddUnitPrim(PrimitiveType.Cube, root.transform, new Vector3(0f, -0.1f, 0.3f), Quaternion.identity, new Vector3(11f, 0.18f, 3f), teamMat);
                AddUnitPrim(PrimitiveType.Cube, root.transform, new Vector3(0f, 0.2f, -4.6f), Quaternion.identity, new Vector3(4.4f, 0.14f, 1.6f), teamMat);
                AddUnitPrim(PrimitiveType.Cube, root.transform, new Vector3(0f, 1.4f, -4.6f), Quaternion.identity, new Vector3(0.14f, 2.2f, 1.8f), _planeMat);
                AddUnitPrim(PrimitiveType.Sphere, root.transform, new Vector3(0f, 0f, -5.7f), Quaternion.identity, new Vector3(0.64f, 0.64f, 1.2f), _glowMat);
            }
            else
            {
                AddUnitPrim(PrimitiveType.Sphere, root.transform, Vector3.zero, Quaternion.identity, new Vector3(4.8f, 4.8f, 4.8f), _decoyMat);
            }

            _units[id] = new UnitEntry
            {
                Id = id,
                Kind = u.kind ?? "torpedo",
                Team = u.team ?? "",
                State = u,
                Root = root,
                X = u.x, Y = u.y, Z = u.z,
                Yaw = u.yaw, Pitch = u.pitch, Roll = u.roll,
                SeenX = u.x, SeenY = u.y, SeenZ = u.z,
                Initialized = true,
            };
        }

        private void RemoveUnit(string id)
        {
            if (_units.TryGetValue(id, out UnitEntry e))
            {
                _units.Remove(id);
                if (e.Root != null)
                {
                    if (Application.isPlaying) Destroy(e.Root);
                    else DestroyImmediate(e.Root);
                }
            }
        }

        private void ClearShips()
        {
            foreach (ShipEntry e in _ships.Values) e.Visuals?.Dispose();
            _ships.Clear();
            _clientShips.Clear();
        }

        private void ClearUnits()
        {
            foreach (UnitEntry e in _units.Values)
            {
                if (e.Root != null)
                {
                    if (Application.isPlaying) Destroy(e.Root);
                    else DestroyImmediate(e.Root);
                }
            }
            _units.Clear();
        }

        public void ClearAll()
        {
            ClearShips();
            ClearUnits();
        }

        private void RebuildClientShipList()
        {
            _clientShips.Clear();
            foreach (ShipEntry e in _ships.Values) _clientShips.Add(e.DeckFrame);
        }

        private void EnsureDeps()
        {
            _builder ??= new NavalModelBuilder();
            if (fxPool == null)
            {
                fxPool = GetComponent<NavalFxPool>() ?? gameObject.AddComponent<NavalFxPool>();
            }
            fxPool.Prewarm();
            if (GetComponent<NavalAudioDriver>() == null) gameObject.AddComponent<NavalAudioDriver>(); // hook AUD-VEH
        }

        private void EnsureUnitMaterials()
        {
            if (_torpMat != null) return;
            _litShader = ShaderLibrary.ResolveLit();
            _unlitShader = ShaderLibrary.ResolveUnlit();

            Material MakeLit(string name, Color col)
            {
                var m = new Material(_litShader) { name = name };
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", col);
                if (m.HasProperty("_Color")) m.SetColor("_Color", col);
                _unitAssets.Add(m);
                return m;
            }
            Material MakeUnlit(string name, Color col)
            {
                var m = new Material(_unlitShader) { name = name };
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", col);
                if (m.HasProperty("_Color")) m.SetColor("_Color", col);
                _unitAssets.Add(m);
                return m;
            }

            _torpMat = MakeLit("Unit_Torpedo", new Color(0.17f, 0.19f, 0.21f, 1f));
            _missileMat = MakeLit("Unit_Missile", new Color(0.91f, 0.90f, 0.87f, 1f));
            _planeMat = MakeLit("Unit_Plane", new Color(0.49f, 0.52f, 0.55f, 1f));
            _glowMat = MakeUnlit("Unit_Glow", new Color(1.0f, 0.70f, 0.35f, 1f));
            _decoyMat = MakeUnlit("Unit_Decoy", new Color(1.0f, 0.95f, 0.75f, 1f));
        }

        private Material GetUnitTeamMaterial(string team)
        {
            string key = string.IsNullOrEmpty(team) ? "neutral" : team;
            if (_unitTeamMats.TryGetValue(key, out Material m)) return m;
            m = new Material(_litShader) { name = $"Unit_Team_{key}" };
            Color c = NavalUtils.TeamColor(team);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            _unitAssets.Add(m);
            _unitTeamMats[key] = m;
            return m;
        }

        private static void AddUnitPrim(PrimitiveType type, Transform parent, Vector3 localPos, Quaternion localRot, Vector3 localScale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot;
            go.transform.localScale = localScale;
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
            }
        }

        private void HandleRoomReady(Room<IslandState> room) => BindRoom(room);

        private void HandleRoomLeft(int code)
        {
            UnbindRoom();
            ClearAll();
        }

        private void HandleStateUpdated(IslandState state, bool isFirstState)
        {
            ReconcileState(state);
        }

        private void HandleNavalFx(NavalFxMessage msg)
        {
            if (msg == null) return;
            IslandState st = _boundRoom?.State ?? _manualState;
            string myTeam = "";
            if (netClient != null && netClient.TryGetMyServerPlayer(out PlayerState me) && me != null)
            {
                myTeam = me.team ?? "";
            }
            fxPool?.HandleNavalFx(msg, st?.naval, myTeam, Time.realtimeSinceStartupAsDouble, GetShipPose);
        }

        private void BindRoom(Room<IslandState> room)
        {
            if (_boundRoom == room) return;
            UnbindRoom();
            ClearAll();
            _boundRoom = room;
            if (room == null) return;

            _offNavalFx = room.OnMessage<NavalFxMessage>(ServerMessageNames.NavalFx, HandleNavalFx);

            StateCallbackStrategy<IslandState> cb = Callbacks.Get(room);
            _offShipAdd = cb.OnAdd(s => s.naval.ships, (id, sh) =>
            {
                if (room.State != null) ReconcileState(room.State);
            }, immediate: true);
            _offShipRemove = cb.OnRemove(s => s.naval.ships, (id, sh) => RemoveShip(id));
            _offUnitAdd = cb.OnAdd(s => s.naval.units, (id, u) =>
            {
                if (room.State != null) ReconcileState(room.State);
            }, immediate: true);
            _offUnitRemove = cb.OnRemove(s => s.naval.units, (id, u) => RemoveUnit(id));

            if (room.State != null) ReconcileState(room.State);
        }

        private void UnbindRoom()
        {
            _offNavalFx?.Invoke(); _offNavalFx = null;
            _offShipAdd?.Invoke(); _offShipAdd = null;
            _offShipRemove?.Invoke(); _offShipRemove = null;
            _offUnitAdd?.Invoke(); _offUnitAdd = null;
            _offUnitRemove?.Invoke(); _offUnitRemove = null;
            _boundRoom = null;
        }
    }
}
