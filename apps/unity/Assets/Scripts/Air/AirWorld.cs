using System;
using System.Collections.Generic;
using Colyseus;
using Colyseus.Schema;
using TenTides.Core;
using TenTides.Core.Air;
using TenTides.Core.Combat;
using TenTides.Core.Protocol;
using TenTides.Core.Vehicles;
using TenTides.Map;
using TenTides.Net;
using TenTides.Net.Schema;
using UnityEngine;

namespace TenTides.AirView
{
    /// <summary>
    /// Quản lý thực thể trên không trong cảnh 3D theo state phòng:
    /// - Trực thăng (kind == "heli") và ụ AA (kind == "aa" / "aa_nest") trong IslandState.vehicles
    /// UAV, khói pháo kích, thùng chi viện và tên lửa TOW KHÔNG vẽ ở đây: do Destruction/StreakWorld + DestructionWorld vẽ
    /// (trước đây hai hệ cùng vẽ một vật trong P2_Battle nên hiện hai lần).
    /// Nội suy bằng NetInterp, xử lý AirFxMessage / BoomMessage qua AirFxPool.
    /// </summary>
    public sealed class AirWorld : MonoBehaviour
    {
        public sealed class AirEntry
        {
            public string Id;
            public string RawKind;
            public bool IsHeli;
            public AirVisualRefs Visuals;
            public VehicleState State;

            public double AnimX, AnimY, AnimZ, AnimRotY, AnimTilt, AnimRoll;
            public double AnimGun1Yaw, AnimGun1Pitch, AnimGun2Yaw, AnimGun2Pitch;
            public float Spin;
            public float RotorAngle;
            public float DustAccum;
            public JetView Jet;
            public float JetSpeed;

            public bool HasLocalOverride;
            public HeliPose LocalPose;
            public int LocalSeat;
            public bool LocalHideSeat;
            public double LocalGunYaw;
            public double LocalGunPitch;
        }

        [Header("References")]
        [SerializeField] private NetClient netClient;
        [SerializeField] private RoomMapLoader roomMapLoader;
        [SerializeField] private AirFxPool fxPool;

        private readonly Dictionary<string, AirEntry> _entries = new Dictionary<string, AirEntry>(StringComparer.Ordinal);
        private readonly Dictionary<string, Track> _tracks = new Dictionary<string, Track>(StringComparer.Ordinal);
        private readonly List<string> _removeBuffer = new List<string>();
        private readonly PatchClock _clock = new PatchClock(true);

        private AirModelBuilder _builder;
        private VehicleMap _vehicleMap;
        private LoadedMap _boundMap;
        private Room<IslandState> _boundRoom;
        private Action _offVehAdd;
        private Action _offVehRemove;
        private Action _offAirFx;
        private IslandState _manualState;

        public int SpawnedCount => _entries.Count;
        public int HeliCount => CountKind(isHeli: true);
        public int AaCount => CountKind(isHeli: false);
        public RoomMapLoader MapLoader => roomMapLoader;
        public IReadOnlyDictionary<string, AirEntry> Entries => _entries;
        public AirFxPool FxPool => fxPool;
        public VehicleMap CurrentVehicleMap => EnsureVehicleMap();

        private void Awake()
        {
            if (netClient == null) netClient = FindFirstObjectByType<NetClient>();
            if (roomMapLoader == null) roomMapLoader = FindFirstObjectByType<RoomMapLoader>();
            EnsureBuilderAndFx();
        }

        private void OnEnable()
        {
            EnsureBuilderAndFx();
            // Đăng ký làm nóng trước khi màn tải tắt, tránh khung ~19 MB đầu trận khi spawn máy bay/ụ AA đầu tiên.
            RoomMapLoader.Prewarming += Prewarm;
            if (netClient != null)
            {
                netClient.OnRoomReady += HandleRoomReady;
                netClient.OnRoomLeft += HandleRoomLeft;
                netClient.OnStateUpdated += HandleStateUpdated;
                netClient.OnBoomReceived += HandleBoom;
                netClient.OnShotReceived += HandleShot;

                if (netClient.Room != null)
                {
                    BindRoom(netClient.Room);
                }
            }
        }

        private void OnDisable()
        {
            RoomMapLoader.Prewarming -= Prewarm;
            if (netClient != null)
            {
                netClient.OnRoomReady -= HandleRoomReady;
                netClient.OnRoomLeft -= HandleRoomLeft;
                netClient.OnStateUpdated -= HandleStateUpdated;
                netClient.OnBoomReceived -= HandleBoom;
                netClient.OnShotReceived -= HandleShot;
            }
            UnbindRoom();
        }

        private void OnDestroy()
        {
            ClearAll();
            _bombs?.Dispose();
            _builder?.Dispose();
            _builder = null;
        }

        private void Update()
        {
            _bombs?.Step(Time.deltaTime);
            IslandState state = _boundRoom?.State ?? _manualState;
            if (state != null)
            {
                StepVisuals(state, Time.deltaTime, Time.realtimeSinceStartupAsDouble);
            }
        }

        public void SetReferences(NetClient net, RoomMapLoader mapLoader, AirFxPool pool = null)
        {
            netClient = net;
            roomMapLoader = mapLoader;
            if (pool != null) fxPool = pool;
            EnsureBuilderAndFx();
        }

        // Dựng trước atlas vật liệu máy bay/ụ AA trong lúc màn tải còn hiện, tránh khung ~19 MB đầu trận.
        public void Prewarm()
        {
            _builder ??= new AirModelBuilder();
            _builder.Prewarm();
            // Ảnh vân tiêm kích vẽ bằng mã (~1 s): dựng một chiếc rồi bỏ để lúc lên trận không khựng.
            // Huỷ ngay: Destroy trễ tới cuối khung thì MapPrewarm (cùng khung) còn nhặt lưới ẩn của chiếc này, khung sau vật liệu đã huỷ.
            DestroyImmediate(JetView.Build("blue", 0).gameObject);
        }

        public void SetVehicleMapOverride(VehicleMap map)
        {
            _vehicleMap = map;
        }

        public bool TryGetEntry(string id, out AirEntry entry)
        {
            if (string.IsNullOrEmpty(id))
            {
                entry = null;
                return false;
            }
            return _entries.TryGetValue(id, out entry);
        }

        public void SetLocalOverride(string vid, in HeliPose pose, double gunYaw, double gunPitch, int localSeat, bool hideSeat)
        {
            foreach (var kv in _entries)
            {
                AirEntry e = kv.Value;
                if (kv.Key == vid)
                {
                    e.HasLocalOverride = true;
                    e.LocalPose = pose;
                    e.LocalGunYaw = gunYaw;
                    e.LocalGunPitch = gunPitch;
                    e.LocalSeat = localSeat;
                    e.LocalHideSeat = hideSeat;
                }
                else
                {
                    e.HasLocalOverride = false;
                    e.LocalHideSeat = false;
                }
            }
        }

        public void ClearLocalOverride()
        {
            foreach (var kv in _entries)
            {
                kv.Value.HasLocalOverride = false;
                kv.Value.LocalHideSeat = false;
            }
        }

        public void ReconcileState(IslandState state)
        {
            _manualState = state;
            EnsureBuilderAndFx();

            if (state == null)
            {
                ClearAll();
                return;
            }

            ReconcileVehicles(state);
        }

        public void PushNetSample(IslandState state, double nowSec)
        {
            if (state?.vehicles == null) return;
            double t = _clock.Tick(nowSec);

            foreach (KeyValuePair<string, VehicleState> kv in state.vehicles)
            {
                VehicleState v = kv.Value;
                if (v == null || !AirUtils.IsAirVehicleKind(v.kind)) continue;
                if (!_tracks.TryGetValue(kv.Key, out Track track))
                {
                    track = new Track();
                    _tracks[kv.Key] = track;
                }
                track.Push(t, v.x, v.y, v.z, v.rotY);
            }
        }

        public void StepVisuals(IslandState state, float rawDt, double nowSec)
        {
            EnsureBuilderAndFx();
            if (state != null)
            {
                ReconcileIfCountsChanged(state);
            }

            float dt = Mathf.Min(rawDt > 0f ? rawDt : (1f / 60f), 0.05f);
            VehicleMap map = EnsureVehicleMap();
            double rt = NetInterp.RenderTime(nowSec);

            foreach (var kv in _entries)
            {
                string id = kv.Key;
                AirEntry e = kv.Value;
                if (e.Visuals?.Root == null) continue;

                VehicleState v = e.State;
                if (state?.vehicles != null && state.vehicles.TryGetValue(id, out VehicleState latest) && latest != null)
                {
                    v = latest;
                    e.State = latest;
                }
                if (v == null) continue;

                bool mine = e.HasLocalOverride;
                bool wreck = v.hp <= 0;

                double targetX = v.x, targetY = v.y, targetZ = v.z, targetRotY = v.rotY, targetTilt = v.tilt, targetRoll = v.roll;
                bool snap = mine;
                if (mine)
                {
                    targetX = e.LocalPose.X;
                    targetY = e.LocalPose.Y;
                    targetZ = e.LocalPose.Z;
                    targetRotY = e.LocalPose.RotY;
                    targetTilt = e.LocalPose.Tilt;
                    targetRoll = e.LocalPose.Roll;
                }
                else if (NetInterp.SampleTrack(_tracks, id, rt, out NetPose pose))
                {
                    targetX = pose.x;
                    targetY = pose.y;
                    targetZ = pose.z;
                    targetRotY = pose.rotY;
                    snap = true;
                }

                double kPos = snap ? 1.0 : Math.Min(1.0, dt * 10.0);
                e.AnimX += (targetX - e.AnimX) * kPos;
                e.AnimY += (targetY - e.AnimY) * kPos;
                e.AnimZ += (targetZ - e.AnimZ) * kPos;
                e.AnimRotY += AirUtils.WrapAngle(targetRotY - e.AnimRotY) * kPos;
                e.AnimTilt += (targetTilt - e.AnimTilt) * kPos;
                e.AnimRoll += (targetRoll - e.AnimRoll) * kPos;

                Transform root = e.Visuals.Root.transform;
                if (e.Jet != null)
                {
                    // Máy mình do JetController đặt ngay trong khung tính camera; đặt ở đây sẽ trễ một khung và rung.
                    if (!mine) StepJet(e, v, map, dt);
                    continue;
                }
                root.position = NetClient.WebToUnityPosition(e.AnimX, e.AnimY, e.AnimZ);

                if (e.IsHeli)
                {
                    root.rotation = AirUtils.WebHeliRotation(e.AnimRotY, e.AnimTilt, e.AnimRoll);

                    double kg = mine ? 1.0 : Math.Min(1.0, dt * 12.0);
                    bool own1 = mine && e.LocalSeat == 1;
                    bool own2 = mine && e.LocalSeat == 2;
                    e.AnimGun1Yaw += AirUtils.WrapAngle((own1 ? e.LocalGunYaw : v.turret) - e.AnimGun1Yaw) * kg;
                    e.AnimGun1Pitch += ((own1 ? e.LocalGunPitch : v.pitch) - e.AnimGun1Pitch) * kg;
                    e.AnimGun2Yaw += AirUtils.WrapAngle((own2 ? e.LocalGunYaw : v.turret2) - e.AnimGun2Yaw) * kg;
                    e.AnimGun2Pitch += ((own2 ? e.LocalGunPitch : v.pitch2) - e.AnimGun2Pitch) * kg;

                    if (e.Visuals.Gun1YawPivot != null)
                        e.Visuals.Gun1YawPivot.localRotation = Quaternion.Euler(0f, (float)(-AirUtils.WrapAngle(e.AnimGun1Yaw - e.AnimRotY) * Mathf.Rad2Deg), 0f);
                    if (e.Visuals.Gun1PitchPivot != null)
                        e.Visuals.Gun1PitchPivot.localRotation = Quaternion.Euler((float)(-e.AnimGun1Pitch * Mathf.Rad2Deg), 0f, 0f);
                    if (e.Visuals.Gun2YawPivot != null)
                        e.Visuals.Gun2YawPivot.localRotation = Quaternion.Euler(0f, (float)(-AirUtils.WrapAngle(e.AnimGun2Yaw - e.AnimRotY) * Mathf.Rad2Deg), 0f);
                    if (e.Visuals.Gun2PitchPivot != null)
                        e.Visuals.Gun2PitchPivot.localRotation = Quaternion.Euler((float)(-e.AnimGun2Pitch * Mathf.Rad2Deg), 0f, 0f);

                    double ground = HeliFlight.Ground(map, e.AnimX, e.AnimZ);
                    double alt = e.AnimY - ground;
                    float wantSpin = !wreck && (!string.IsNullOrEmpty(v.driver) || alt > 0.5) ? 1f : 0f;
                    e.Spin += Mathf.Clamp(wantSpin - e.Spin, -0.25f * dt, 0.4f * dt);
                    e.RotorAngle += e.Spin * dt * 34f;

                    if (e.Visuals.MainRotorPivot != null)
                        e.Visuals.MainRotorPivot.localRotation = Quaternion.Euler(0f, -e.RotorAngle * Mathf.Rad2Deg, 0f);
                    if (e.Visuals.TailRotorPivot != null)
                        e.Visuals.TailRotorPivot.localRotation = Quaternion.Euler(e.RotorAngle * 3.2f * Mathf.Rad2Deg, 0f, 0f);

                    if (e.Visuals.RotorDiscRenderer != null && e.Visuals.RotorDiscMaterial != null)
                    {
                        float discAlpha = Mathf.Max(0f, e.Spin - 0.45f) * 0.45f;
                        bool showDisc = !wreck && discAlpha > 0.01f;
                        e.Visuals.RotorDiscRenderer.enabled = showDisc;
                        if (showDisc)
                        {
                            var col = new Color(0.11f, 0.12f, 0.11f, discAlpha);
                            if (e.Visuals.RotorDiscMaterial.HasProperty("_BaseColor")) e.Visuals.RotorDiscMaterial.SetColor("_BaseColor", col);
                            else e.Visuals.RotorDiscMaterial.color = col;
                        }
                    }

                    // Gió cánh quạt thổi bụi/nước khi bay sát đất.
                    if (e.Spin > 0.6f && alt < 14.0 && !wreck && fxPool != null)
                    {
                        e.DustAccum -= dt * (float)(1.0 - alt / 14.0) * 14f;
                        bool overWater = ground <= 0.01 && map.World.HeightAt(e.AnimX, e.AnimZ) < -0.2;
                        while (e.DustAccum < 0f)
                        {
                            e.DustAccum += 1f;
                            float ang = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
                            float rad = UnityEngine.Random.Range(2.5f, 7.5f);
                            double px = e.AnimX + Mathf.Cos(ang) * rad;
                            double pz = e.AnimZ + Mathf.Sin(ang) * rad;
                            double py = HeliFlight.Ground(map, px, pz) + 0.05;
                            fxPool.EmitRotorDownwash(NetClient.WebToUnityPosition(px, py, pz), overWater);
                        }
                    }

                    _builder.ApplyWreckAndTeam(e.Visuals, wreck, v.team);
                    AirModelBuilder.UpdateRiders(e.Visuals, v, wreck, e.LocalHideSeat ? e.LocalSeat : -1);
                    AirModelBuilder.AnimateWreckFire(e.Visuals, wreck, 0.85f, 2.2f, nowSec);
                }
                else
                {
                    // Ụ phòng không AA: thân cố định, tháp pháo + ống phóng xoay theo turret/pitch.
                    root.rotation = NetClient.WebToUnityRotation(e.AnimRotY);
                    double kg = mine ? 1.0 : Math.Min(1.0, dt * 12.0);
                    double wantTurret = mine ? e.LocalGunYaw : v.turret;
                    double wantPitch = mine ? e.LocalGunPitch : v.pitch;
                    e.AnimGun1Yaw += AirUtils.WrapAngle(wantTurret - e.AnimGun1Yaw) * kg;
                    e.AnimGun1Pitch += (wantPitch - e.AnimGun1Pitch) * kg;

                    if (e.Visuals.TurretPivot != null)
                        e.Visuals.TurretPivot.localRotation = Quaternion.Euler(0f, (float)(-AirUtils.WrapAngle(e.AnimGun1Yaw - e.AnimRotY) * Mathf.Rad2Deg), 0f);
                    if (e.Visuals.GunPivot != null)
                        e.Visuals.GunPivot.localRotation = Quaternion.Euler((float)(-e.AnimGun1Pitch * Mathf.Rad2Deg), 0f, 0f);

                    _builder.ApplyWreckAndTeam(e.Visuals, wreck, v.team);
                    AirModelBuilder.UpdateRiders(e.Visuals, v, wreck, e.LocalHideSeat ? 0 : -1);
                    AirModelBuilder.AnimateWreckFire(e.Visuals, wreck, 0.55f, 1.2f, nowSec);
                }
            }

            fxPool?.Step((float)nowSec, dt);
        }

        private static void StepJet(AirEntry e, VehicleState v, VehicleMap map, float dt)
        {
            double kAtt = Math.Min(1.0, dt * 10.0);
            e.AnimTilt += (v.tilt - e.AnimTilt) * kAtt;
            e.AnimRoll += (v.roll - e.AnimRoll) * kAtt;

            JetFlight.ViewTransform(e.AnimX, e.AnimY, e.AnimZ, e.AnimRotY, e.AnimTilt, e.AnimRoll, out Vector3 pos, out Quaternion rot);
            Transform root = e.Visuals.Root.transform;
            float moved = dt > 1e-4f ? Vector3.Distance(root.position, pos) / dt : 0f;
            // Dời tức thời (vào trận, hồi lại) không phải tốc độ.
            e.JetSpeed += (Mathf.Min(moved, 130f) - e.JetSpeed) * Mathf.Min(1f, dt * 4f);

            double alt = e.AnimY - HeliFlight.Ground(map, e.AnimX, e.AnimZ);
            bool wreck = v.hp <= 0;
            bool visible = !(wreck && alt > 5);
            if (e.Visuals.Root.activeSelf != visible) e.Visuals.Root.SetActive(visible);
            if (!visible)
            {
                e.Jet.Silence();
                return;
            }

            e.Jet.SetTeam(v.team);
            bool manned = !string.IsNullOrEmpty(v.driver) && !wreck;
            var jp = new JetPose
            {
                Position = pos,
                Rotation = rot,
                Speed = e.JetSpeed,
                Throttle = manned ? Mathf.Clamp01((e.JetSpeed - 20f) / 92f) : 0f,
                Afterburner = manned && e.JetSpeed > 100f,
                Gear = alt < 15 && e.JetSpeed < 75f ? 1f : 0f,
                Roll = Mathf.Clamp((float)-v.roll, -1f, 1f),
                Bombs = v.bombs,
                Missiles = v.rockets,
                Health = Mathf.Clamp01(v.hp / (float)WarJetSpec.Hp),
                EngineOff = !manned,
            };
            e.Jet.Apply(in jp, dt);
        }

        private void ReconcileIfCountsChanged(IslandState state)
        {
            ReconcileVehicles(state);
        }

        private void ReconcileVehicles(IslandState state)
        {
            if (state.vehicles == null) return;

            _removeBuffer.Clear();
            foreach (var kv in _entries)
            {
                if (!state.vehicles.TryGetValue(kv.Key, out VehicleState v) || v == null || !AirUtils.IsAirVehicleKind(v.kind) || kv.Value.RawKind != v.kind)
                {
                    _removeBuffer.Add(kv.Key);
                }
            }
            for (int i = 0; i < _removeBuffer.Count; i++) RemoveAirVehicle(_removeBuffer[i]);

            foreach (KeyValuePair<string, VehicleState> kv in state.vehicles)
            {
                VehicleState v = kv.Value;
                if (v == null || !AirUtils.IsAirVehicleKind(v.kind)) continue;
                if (!_entries.TryGetValue(kv.Key, out AirEntry entry))
                {
                    SpawnAirVehicle(kv.Key, v);
                }
                else
                {
                    entry.State = v;
                }
            }
        }

        private void SpawnAirVehicle(string id, VehicleState v)
        {
            bool isHeli = AirUtils.IsHeliKind(v.kind);
            JetView jet = AirUtils.IsJetKind(v.kind) ? JetView.Build(v.team, _entries.Count) : null;
            AirVisualRefs visuals = jet != null
                ? new AirVisualRefs { Kind = "jet", Root = jet.gameObject }
                : isHeli
                    ? _builder.BuildHeli(id, v.team, v.hp <= 0)
                    : _builder.BuildAaEmplacement(id, v.team, v.hp <= 0);

            visuals.Root.transform.SetParent(transform, false);
            visuals.Root.transform.position = NetClient.WebToUnityPosition(v.x, v.y, v.z);
            visuals.Root.transform.rotation = isHeli
                ? AirUtils.WebHeliRotation(v.rotY, v.tilt, v.roll)
                : NetClient.WebToUnityRotation(v.rotY);

            if (jet != null)
            {
                JetFlight.ViewTransform(v.x, v.y, v.z, v.rotY, v.tilt, v.roll, out Vector3 jetPos, out Quaternion jetRot);
                jet.transform.SetPositionAndRotation(jetPos, jetRot);
            }

            var entry = new AirEntry
            {
                Jet = jet,
                Id = id,
                RawKind = v.kind ?? "heli",
                IsHeli = isHeli,
                Visuals = visuals,
                State = v,
                AnimX = v.x,
                AnimY = v.y,
                AnimZ = v.z,
                AnimRotY = v.rotY,
                AnimTilt = v.tilt,
                AnimRoll = v.roll,
                AnimGun1Yaw = v.turret,
                AnimGun1Pitch = v.pitch,
                AnimGun2Yaw = v.turret2,
                AnimGun2Pitch = v.pitch2,
                Spin = !string.IsNullOrEmpty(v.driver) ? 1f : 0f,
            };

            _entries[id] = entry;
            if (!_tracks.ContainsKey(id))
            {
                var track = new Track();
                track.Push(_clock.Count > 0 ? _clock.Time : Time.realtimeSinceStartupAsDouble, v.x, v.y, v.z, v.rotY);
                _tracks[id] = track;
            }
        }

        private void RemoveAirVehicle(string id)
        {
            if (_entries.TryGetValue(id, out AirEntry entry))
            {
                _entries.Remove(id);
                DestroyObj(entry.Visuals?.Root);
            }
            _tracks.Remove(id);
        }

        public void ClearAll()
        {
            foreach (AirEntry e in _entries.Values) DestroyObj(e.Visuals?.Root);
            _entries.Clear();
            _tracks.Clear();

            _clock.Reset();
        }

        private int CountKind(bool isHeli)
        {
            int count = 0;
            foreach (var e in _entries.Values)
            {
                if (e.Jet == null && e.IsHeli == isHeli) count++;
            }
            return count;
        }

        private VehicleMap EnsureVehicleMap()
        {
            LoadedMap current = roomMapLoader != null ? roomMapLoader.CurrentMap : null;
            if (current != null && current != _boundMap)
            {
                _boundMap = current;
                _vehicleMap = AirUtils.BuildVehicleMap(current);
            }
            else if (_vehicleMap == null)
            {
                _vehicleMap = AirUtils.BuildVehicleMap(null);
            }
            return _vehicleMap;
        }

        private void EnsureBuilderAndFx()
        {
            _builder ??= new AirModelBuilder();
            if (fxPool == null)
            {
                fxPool = GetComponent<AirFxPool>();
                if (fxPool == null) fxPool = gameObject.AddComponent<AirFxPool>();
            }
            fxPool.Prewarm();
            if (GetComponent<AirAudioDriver>() == null) gameObject.AddComponent<AirAudioDriver>(); // hook AUD-VEH
            if (Application.isPlaying && GetComponent<JetController>() == null) gameObject.AddComponent<JetController>();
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
            PushNetSample(state, Time.realtimeSinceStartupAsDouble);
        }

        private JetBombFx _bombs;

        /// <summary>Server chỉ báo bom một lần lúc thả (`shot` w = jetbomb): vẽ quả bom rơi cho mọi người, kể cả phi công.</summary>
        private void HandleShot(ShotMessage m)
        {
            if (m == null || m.w != "jetbomb" || m.o == null || m.o.Length < 3 || m.e == null || m.e.Length == 0 || m.e[0] == null || m.e[0].Length < 3) return;
            double vy = 0;
            foreach (var kv in _entries)
            {
                AirEntry e = kv.Value;
                if (e.Jet == null || e.State == null || e.State.driver != m.id) continue;
                JetController own = e.HasLocalOverride ? GetComponent<JetController>() : null;
                vy = own != null
                    ? JetFlight.ReleaseSpeed(own.Body.Pose.Speed) * Math.Sin(own.Body.Pose.Pitch)
                    : JetFlight.ReleaseSpeed(e.JetSpeed) * Math.Sin(-e.AnimTilt);
                break;
            }
            DropBomb(new V3(m.o[0], m.o[1], m.o[2]), new V3(m.e[0][0], m.e[0][1], m.e[0][2]), vy);
        }

        public void DropBomb(in V3 from, in V3 to, double vy) => (_bombs ??= new JetBombFx(transform)).Drop(in from, in to, vy);

        private void HandleAirFx(AirFxMessage msg)
        {
            fxPool?.HandleAirFx(msg, Time.realtimeSinceStartup);
        }

        private void HandleBoom(BoomMessage msg)
        {
            fxPool?.HandleBoom(msg, Time.realtimeSinceStartup);
        }

        private void BindRoom(Room<IslandState> room)
        {
            if (_boundRoom == room) return;
            UnbindRoom();
            ClearAll();
            _boundRoom = room;
            if (room == null) return;

            StateCallbackStrategy<IslandState> callbacks = Callbacks.Get(room);
            _offVehAdd = callbacks.OnAdd(s => s.vehicles, (id, v) =>
            {
                if (room.State != null) ReconcileState(room.State);
            }, immediate: true);
            _offVehRemove = callbacks.OnRemove(s => s.vehicles, (id, v) =>
            {
                RemoveAirVehicle(id);
            });
            _offAirFx = room.OnMessage<AirFxMessage>(ServerMessageNames.AirFx, HandleAirFx);

            if (room.State != null) ReconcileState(room.State);
        }

        private void UnbindRoom()
        {
            _offVehAdd?.Invoke();
            _offVehAdd = null;
            _offVehRemove?.Invoke();
            _offVehRemove = null;
            _offAirFx?.Invoke();
            _offAirFx = null;
            _boundRoom = null;
        }

        private static void DestroyObj(GameObject go)
        {
            if (go == null) return;
            if (Application.isPlaying) Destroy(go);
            else DestroyImmediate(go);
        }
    }
}
