using System;
using System.Collections.Generic;
using Colyseus;
using Colyseus.Schema;
using TenTides.Core.Protocol;
using TenTides.Core.Vehicles;
using TenTides.Map;
using TenTides.Net;
using TenTides.Net.Schema;
using TenTides.CameraSystem;
using UnityEngine;

namespace TenTides.VehiclesView
{
    /// <summary>
    /// Sinh/huỷ GameObject cho mọi xe và ụ súng trong IslandState.vehicles,
    /// nội suy vị trí/hướng theo NetInterp, nghiêng theo địa hình/sóng,
    /// xử lý VehicleFxMessage / MortarFxMessage / BoomMessage qua VehicleFxPool và xác xe cháy.
    /// </summary>
    public sealed class VehicleWorld : MonoBehaviour
    {
        public sealed class VehicleEntry
        {
            public string Id;
            public string RawKind;
            public string Kind;
            public VehicleVisualRefs Visuals;
            public VehicleState State;

            public double AnimX, AnimY, AnimZ, AnimRotY;
            public double AnimTurret, AnimPitch;
            public double PrevX, PrevZ;
            public float Speed;
            public float TiltX, TiltZ;
            public float WheelRoll;
            public float RecoilKick;
            public float PrevRecoilKick;
            /// <summary>Phần hình ảnh động: treo, xích, bụi, hư hại.</summary>
            public VehicleRig Rig;
            public double LastImpactSec = -999.0;
            /// <summary>Phát hiện tốc độ tụt đột ngột (va chạm), dùng cho mọi xe di chuyển.</summary>
            public readonly VehicleImpactDetector Impact = new VehicleImpactDetector();
            public ushort LastShots;
            public bool InitializedShots;

            public bool HasLocalOverride;
            public VehiclePose LocalPose;
            public double LocalTurret;
            public double LocalPitch;
            public float LocalSpeed;
            public bool LocalHideGunner;
            public int LocalSeat;
        }

        [Header("References")]
        [SerializeField] private NetClient netClient;
        [SerializeField] private RoomMapLoader roomMapLoader;
        [SerializeField] private VehicleFxPool fxPool;

        private readonly Dictionary<string, VehicleEntry> _entries = new Dictionary<string, VehicleEntry>(StringComparer.Ordinal);
        private readonly Dictionary<string, Track> _tracks = new Dictionary<string, Track>(StringComparer.Ordinal);
        private readonly List<string> _removeBuffer = new List<string>();
        private readonly PatchClock _clock = new PatchClock(true);

        private VehicleModelBuilder _builder;
        private VehicleRigFactory _rigFactory;
        private VehicleSurfaceMap _surfaceMap = VehicleSurfaceMap.Uniform(VehicleSurface.Dirt);
        private Func<float, float, float> _groundFn;
        private VehicleMap _vehicleMap;
        private LoadedMap _boundMap;
        private Room<IslandState> _boundRoom;
        private Action _offAdd;
        private Action _offRemove;
        private IslandState _manualState;

        public int SpawnedCount => _entries.Count;
        public IReadOnlyDictionary<string, VehicleEntry> Entries => _entries;
        public VehicleFxPool FxPool => fxPool;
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
            // Đăng ký làm nóng trước khi màn tải tắt, tránh khung ~19 MB đầu trận khi spawn xe đầu tiên.
            RoomMapLoader.Prewarming += Prewarm;
            if (netClient != null)
            {
                netClient.OnRoomReady += HandleRoomReady;
                netClient.OnRoomLeft += HandleRoomLeft;
                netClient.OnStateUpdated += HandleStateUpdated;
                netClient.OnVehicleFxReceived += HandleVehicleFx;
                netClient.OnMortarFxReceived += HandleMortarFx;
                netClient.OnBoomReceived += HandleBoom;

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
                netClient.OnVehicleFxReceived -= HandleVehicleFx;
                netClient.OnMortarFxReceived -= HandleMortarFx;
                netClient.OnBoomReceived -= HandleBoom;
            }

            UnbindRoom();
        }

        private void OnDestroy()
        {
            ClearAll();
            _builder?.Dispose();
            _builder = null;
            _rigFactory?.Dispose();
            _rigFactory = null;
        }

        private void Update()
        {
            IslandState state = _boundRoom?.State ?? _manualState;
            if (state != null)
            {
                StepVisuals(state, Time.deltaTime, Time.realtimeSinceStartupAsDouble);
            }
        }

        public void SetReferences(NetClient net, RoomMapLoader mapLoader, VehicleFxPool pool = null)
        {
            netClient = net;
            roomMapLoader = mapLoader;
            if (pool != null) fxPool = pool;
            EnsureBuilderAndFx();
        }

        // Dựng trước atlas vật liệu xe và bộ chạy xe tăng trong lúc màn tải còn hiện, tránh khung ~19 MB đầu trận.
        public void Prewarm()
        {
            _builder ??= new VehicleModelBuilder();
            _rigFactory ??= new VehicleRigFactory();
            _builder.Prewarm();
            _rigFactory.Prewarm();
        }

        public void SetVehicleMapOverride(VehicleMap map)
        {
            _vehicleMap = map;
        }

        public bool TryGetEntry(string id, out VehicleEntry entry)
        {
            if (string.IsNullOrEmpty(id))
            {
                entry = null;
                return false;
            }
            return _entries.TryGetValue(id, out entry);
        }

        public void SetLocalOverride(string vid, VehiclePose pose, double turret, double pitch, float speed, bool hideGunner, int localSeat)
        {
            foreach (var kv in _entries)
            {
                VehicleEntry e = kv.Value;
                if (kv.Key == vid)
                {
                    e.HasLocalOverride = true;
                    e.LocalPose = pose;
                    e.LocalTurret = turret;
                    e.LocalPitch = pitch;
                    e.LocalSpeed = speed;
                    e.LocalHideGunner = hideGunner;
                    e.LocalSeat = localSeat;
                }
                else
                {
                    e.HasLocalOverride = false;
                    e.LocalHideGunner = false;
                }
            }
        }

        public void ClearLocalOverride()
        {
            foreach (var kv in _entries)
            {
                kv.Value.HasLocalOverride = false;
                kv.Value.LocalHideGunner = false;
            }
        }

        /// <summary>
        /// Đồng bộ thêm/bớt GameObject xe theo state (dùng được trực tiếp trong EditMode test).
        /// </summary>
        public void ReconcileState(IslandState state)
        {
            _manualState = state;
            EnsureBuilderAndFx();

            if (state?.vehicles == null)
            {
                ClearAll();
                return;
            }

            _removeBuffer.Clear();
            foreach (var kv in _entries)
            {
                if (!state.vehicles.TryGetValue(kv.Key, out VehicleState v) || v == null || !VehicleUtils.IsSupportedKind(v.kind) || kv.Value.RawKind != v.kind)
                {
                    _removeBuffer.Add(kv.Key);
                }
            }

            for (int i = 0; i < _removeBuffer.Count; i++)
            {
                RemoveVehicle(_removeBuffer[i]);
            }

            foreach (KeyValuePair<string, VehicleState> kv in state.vehicles)
            {
                if (kv.Value == null || !VehicleUtils.IsSupportedKind(kv.Value.kind))
                {
                    continue;
                }
                if (!_entries.TryGetValue(kv.Key, out VehicleEntry entry))
                {
                    SpawnVehicle(kv.Key, kv.Value);
                }
                else
                {
                    entry.State = kv.Value;
                }
            }
        }

        /// <summary>
        /// Đẩy một mẫu state mới vào băng nội suy NetInterp (dùng khi kiểm thử hoặc nhận state).
        /// </summary>
        public void PushNetSample(IslandState state, double nowSec)
        {
            if (state?.vehicles == null) return;
            double t = _clock.Tick(nowSec);

            foreach (KeyValuePair<string, VehicleState> kv in state.vehicles)
            {
                VehicleState v = kv.Value;
                if (v == null || !VehicleUtils.IsSupportedKind(v.kind)) continue;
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
            if (state?.vehicles != null && _entries.Count != state.vehicles.Count)
            {
                ReconcileState(state);
            }

            float dt = Mathf.Min(rawDt > 0f ? rawDt : (1f / 60f), 0.05f);
            VehicleMap map = EnsureVehicleMap();
            double rt = NetInterp.RenderTime(nowSec);

            foreach (var kv in _entries)
            {
                string id = kv.Key;
                VehicleEntry e = kv.Value;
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

                double targetX = v.x, targetY = v.y, targetZ = v.z, targetRotY = v.rotY;
                bool snap = mine;
                if (mine)
                {
                    targetX = e.LocalPose.X;
                    targetY = e.LocalPose.Y;
                    targetZ = e.LocalPose.Z;
                    targetRotY = e.LocalPose.RotY;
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
                e.AnimRotY += VehicleAim.Wrap(targetRotY - e.AnimRotY) * kPos;

                bool isEmplace = VehicleUtils.IsEmplacement(e.Kind);
                bool hasLocalAim = mine && (e.Kind == "tank" || isEmplace || e.LocalHideGunner);
                double wantTurret = hasLocalAim ? e.LocalTurret : v.turret;
                double wantPitch = hasLocalAim ? e.LocalPitch : v.pitch;
                double kAim = hasLocalAim ? 1.0 : Math.Min(1.0, dt * 12.0);
                e.AnimTurret += VehicleAim.Wrap(wantTurret - e.AnimTurret) * kAim;
                e.AnimPitch += (wantPitch - e.AnimPitch) * kAim;

                double dx = e.AnimX - e.PrevX;
                double dz = e.AnimZ - e.PrevZ;
                double moved = Math.Sqrt(dx * dx + dz * dz);
                double fwd = dx * Math.Sin(e.AnimRotY) + dz * Math.Cos(e.AnimRotY);
                float instSpeed = dt > 1e-5f ? (float)(fwd / dt) : 0f;
                e.Speed += (instSpeed - e.Speed) * Mathf.Min(1f, dt * 5f);
                e.PrevX = e.AnimX;
                e.PrevZ = e.AnimZ;

                double drawY = e.AnimY;
                UpdateSurfaceTilt(e, map, dt, nowSec, moved, fwd, wreck, ref drawY);

                // Cập nhật phát bắn (giật nòng + chớp đầu nòng) cho xe khác.
                if (!e.InitializedShots)
                {
                    e.InitializedShots = true;
                    e.LastShots = v.shots;
                }
                else if (v.shots != e.LastShots)
                {
                    e.LastShots = v.shots;
                    e.RecoilKick = 1f;
                    if (!mine && e.Kind == "tank")
                    {
                        Muzzle m = VehicleGeometry.CannonMuzzle(new VehiclePose(e.AnimX, e.AnimY, e.AnimZ, e.AnimRotY, e.Kind), e.AnimTurret, e.AnimPitch);
                        fxPool?.SpawnFlash(NetClient.WebToUnityPosition(m.O.X, m.O.Y, m.O.Z), (float)nowSec, 0.7f, 0.1f);
                    }
                }

                float kickDecay = e.Kind == "tank" ? 2.5f : 5f;
                e.RecoilKick = Mathf.Max(0f, e.RecoilKick - dt * kickDecay);

                // Transform gốc xe (Unity: Ux = -x, Yaw = -rotY).
                Transform root = e.Visuals.Root.transform;
                root.position = NetClient.WebToUnityPosition(e.AnimX, drawY, e.AnimZ);
                root.rotation = Quaternion.Euler(e.TiltX * Mathf.Rad2Deg, (float)(-e.AnimRotY * Mathf.Rad2Deg), -e.TiltZ * Mathf.Rad2Deg);

                if (e.Visuals.TurretPivot != null)
                {
                    double relTurret = VehicleAim.Wrap(e.AnimTurret - e.AnimRotY);
                    e.Visuals.TurretPivot.localRotation = Quaternion.Euler(0f, (float)(-relTurret * Mathf.Rad2Deg), 0f);
                }

                if (e.Visuals.GunPivot != null)
                {
                    e.Visuals.GunPivot.localRotation = Quaternion.Euler((float)(-e.AnimPitch * Mathf.Rad2Deg), 0f, 0f);
                }

                if (e.Visuals.RecoilGroup != null)
                {
                    float kickDist = e.Kind == "tank" ? 0.55f : 0.12f;
                    float kickOffset = e.Kind == "tank"
                        ? -kickDist * Mathf.Sin(Mathf.Min(1f, e.RecoilKick) * Mathf.PI * 0.5f) * e.RecoilKick
                        : -kickDist * e.RecoilKick;
                    e.Visuals.RecoilGroup.localPosition = new Vector3(0f, 0f, kickOffset);
                }

                if (e.Kind == "mortar" && e.Visuals.BipodPivot != null)
                {
                    e.Visuals.BipodPivot.localRotation = Quaternion.Euler((float)(e.AnimPitch * Mathf.Rad2Deg), 0f, 0f);
                    float legHeight = (float)(MortarSpec.Mount.Y + Math.Sin(e.AnimPitch) * MortarSpec.Tube * 0.62);
                    e.Visuals.BipodPivot.localScale = new Vector3(1f, Mathf.Max(0.15f, legHeight), 1f);
                }

                _builder.ApplyWreckAndTeam(e.Visuals, wreck, v.team);
                UpdateRidersNoAlloc(e.Visuals, v, wreck, e.LocalHideGunner, e.LocalSeat);

                if (e.Rig != null)
                {
                    // Giật nòng làm thân xe tăng ngửa mũi một nhịp (xung vận tốc chúi, lò xo thân tự kéo về).
                    if (e.RecoilKick > e.PrevRecoilKick + 0.5f && !wreck) e.Rig.Body.KickPitch(-0.22f);
                    var frame = new VehicleRigFrame
                    {
                        Dt = dt,
                        NowSec = (float)nowSec,
                        Speed = e.Speed,
                        RotY = e.AnimRotY,
                        Wreck = wreck,
                        State = v,
                        Map = map,
                        Surfaces = _surfaceMap,
                        Fx = fxPool,
                        GroundY = _groundFn,
                    };
                    e.Rig.Step(in frame);
                }

                if (!isEmplace && !wreck)
                {
                    float impact = e.Impact.Step(false, e.Speed, e.Speed, dt);
                    if (impact > 0f) NotifyImpact(id, impact, mine, nowSec);
                }
                e.PrevRecoilKick = e.RecoilKick;

                float fireSize = e.Kind == "tank" ? 1f : VehicleUtils.IsEmplacement(e.Kind) ? 0.5f : e.Kind == "jeep" ? 0.7f : 0.8f;
                float fireTop = e.Kind == "tank" ? 2.2f : e.Kind == "mortar" ? 0.6f : e.Kind == "hmg_nest" ? 1.0f : e.Kind == "jeep" ? 1.4f : 0.9f;
                VehicleModelBuilder.AnimateWreckFire(e.Visuals, wreck, fireSize, fireTop, nowSec);
            }

            fxPool?.Step((float)nowSec, map.World);
        }

        /// <summary>Khoá ghế "0".."15" dựng sẵn: VehicleUtils.GetOccupant gọi seatIndex.ToString() (cấp phát chuỗi) mỗi ghế mỗi khung.</summary>
        private static readonly string[] SeatKeys =
        {
            "0", "1", "2", "3", "4", "5", "6", "7", "8", "9", "10", "11", "12", "13", "14", "15",
        };

        /// <summary>
        /// Cùng hành vi VehicleModelBuilder.UpdateRiders (ghế có người và không bị ẩn thì bật, còn lại tắt) nhưng tra người ngồi bằng
        /// khoá chuỗi dựng sẵn nên không cấp phát. (wave M perf-gc2: jeep/thuyền 3–4 lần cấp phát mỗi khung.)
        /// </summary>
        private static void UpdateRidersNoAlloc(VehicleVisualRefs refs, VehicleState v, bool wreck, bool hideLocalGunner, int localSeat)
        {
            if (refs == null || refs.RiderSlots.Count == 0 || v == null) return;
            for (int i = 0; i < refs.RiderSlots.Count; i++)
            {
                GameObject go = refs.RiderSlots[i].Root;
                if (go == null) continue;
                bool occupied = !wreck && !string.IsNullOrEmpty(OccupantOf(v, i));
                bool visible = occupied && !(hideLocalGunner && i == localSeat);
                if (go.activeSelf != visible)
                {
                    go.SetActive(visible);
                }
            }
        }

        /// <summary>Mã người ngồi ghế seatIndex (ghế 0 là lái xe); rỗng nếu trống. Giống VehicleUtils.GetOccupant, không cấp phát.</summary>
        public static string OccupantOf(VehicleState v, int seatIndex)
        {
            if (v == null) return "";
            if (seatIndex == 0) return v.driver ?? "";
            if (v.seats != null && v.seats.TryGetValue(seatIndex < SeatKeys.Length ? SeatKeys[seatIndex] : seatIndex.ToString(), out string id))
            {
                return id ?? "";
            }
            return "";
        }

        private static void UpdateSurfaceTilt(
            VehicleEntry e,
            VehicleMap map,
            float dt,
            double nowSec,
            double moved,
            double fwd,
            bool wreck,
            ref double drawY)
        {
            double s = Math.Sin(e.AnimRotY);
            double c = Math.Cos(e.AnimRotY);
            double t = nowSec;

            if (e.Kind == "tank")
            {
                double hf = VehicleFit.TankGround(map, e.AnimX + s * 2.6, e.AnimZ + c * 2.6);
                double hb = VehicleFit.TankGround(map, e.AnimX - s * 2.6, e.AnimZ - c * 2.6);
                double hr = VehicleFit.TankGround(map, e.AnimX + c * 1.4, e.AnimZ - s * 1.4);
                double hl = VehicleFit.TankGround(map, e.AnimX - c * 1.4, e.AnimZ + s * 1.4);
                e.TiltX += ((float)Math.Atan2(hb - hf, 5.2) - e.TiltX) * Mathf.Min(1f, dt * 6f);
                e.TiltZ += ((float)Math.Atan2(hr - hl, 2.8) - e.TiltZ) * Mathf.Min(1f, dt * 6f);
                // Xích bám đáy (sông, bãi lội) đúng tại chỗ đang vẽ, không theo y nội suy từ mạng: y trễ làm xe lơ lửng trên nước khi xuống sông.
                drawY = VehicleFit.VehicleY(e.Kind, map, e.AnimX, e.AnimZ);
            }
            else if (e.Kind == "jeep")
            {
                double hf = VehicleFit.TankGround(map, e.AnimX + s * 1.5, e.AnimZ + c * 1.5);
                double hb = VehicleFit.TankGround(map, e.AnimX - s * 1.5, e.AnimZ - c * 1.5);
                double hr = VehicleFit.TankGround(map, e.AnimX + c * 0.95, e.AnimZ - s * 0.95);
                double hl = VehicleFit.TankGround(map, e.AnimX - c * 0.95, e.AnimZ + s * 0.95);
                e.TiltX += ((float)Math.Atan2(hb - hf, 3.0) - e.TiltX) * Mathf.Min(1f, dt * 9f);
                e.TiltZ += ((float)Math.Atan2(hr - hl, 1.9) - e.TiltZ) * Mathf.Min(1f, dt * 9f);
                float rough = Mathf.Min(1f, Mathf.Abs(e.Speed) / (float)JeepSpec.Forward);
                // Bánh bám đáy khi lội nước; chỉ nhấp nhô trên cạn (dưới nước bánh chìm, không nảy lên khỏi mặt).
                drawY = VehicleFit.VehicleY(e.Kind, map, e.AnimX, e.AnimZ);
                double bump = drawY < -0.1 ? 0.25 : 1.0;
                drawY += (Math.Sin(t * 13.0 + e.AnimX * 0.7) * 0.035 * rough + Math.Sin(t * 7.3 + e.AnimZ) * 0.02 * rough) * bump;

                if (!wreck && e.Visuals.WheelPivots.Count > 0)
                {
                    e.WheelRoll += (float)((Math.Sign(fwd) * moved) / 0.45);
                    float deg = e.WheelRoll * Mathf.Rad2Deg;
                    for (int i = 0; i < e.Visuals.WheelPivots.Count; i++)
                    {
                        e.Visuals.WheelPivots[i].localRotation = Quaternion.Euler(deg, 0f, 0f);
                    }
                }
            }
            else if (e.Kind == "rhib")
            {
                float plane = Mathf.Min(1f, Mathf.Abs(e.Speed) / (float)RhibSpec.Rhib.Forward);
                float slam = Mathf.Abs((float)Math.Sin(t * 4.2 + e.AnimX * 0.13 + e.AnimZ * 0.07));
                float targetTiltX = -0.11f * plane + (slam - 0.6f) * 0.09f * plane + (float)Math.Sin(t * 1.5 + e.AnimX * 0.05) * 0.03f;
                e.TiltX += (targetTiltX - e.TiltX) * Mathf.Min(1f, dt * 6f);
                e.TiltZ = (float)Math.Sin(t * 1.3 + e.AnimZ * 0.05) * 0.04f * (wreck ? 2.5f : 1f);
                drawY = (wreck ? -0.5 : -0.10) + Math.Sin(t * 1.9 + e.AnimX * 0.1) * 0.035 + plane * 0.18 + slam * slam * 0.22 * plane;
            }
            else if (e.Kind == "boat")
            {
                float plane = Mathf.Min(1f, Mathf.Abs(e.Speed) / (float)BoatSpec.Boat.Forward);
                float targetTiltX = -0.07f * plane + (float)Math.Sin(t * 1.3 + e.AnimX * 0.05) * 0.025f;
                e.TiltX += (targetTiltX - e.TiltX) * Mathf.Min(1f, dt * 4f);
                e.TiltZ = (float)Math.Sin(t * 1.1 + e.AnimZ * 0.05) * 0.035f * (wreck ? 2.5f : 1f);
                drawY = (wreck ? -0.55 : -0.14) + Math.Sin(t * 1.7 + e.AnimX * 0.1) * 0.04 + plane * 0.10;
            }
            else
            {
                e.TiltX = 0f;
                e.TiltZ = 0f;
            }
        }

        private void SpawnVehicle(string id, VehicleState v)
        {
            string kind = VehicleUtils.NormalizeKind(v.kind);
            VehicleVisualRefs visuals = _builder.Build(id, kind, v.team, v.hp <= 0);
            visuals.Root.transform.SetParent(transform, false);
            visuals.Root.transform.SetPositionAndRotation(
                NetClient.WebToUnityPosition(v.x, v.y, v.z),
                NetClient.WebToUnityRotation(v.rotY));

            var entry = new VehicleEntry
            {
                Id = id,
                RawKind = v.kind ?? "tank",
                Kind = kind,
                Visuals = visuals,
                State = v,
                AnimX = v.x,
                AnimY = v.y,
                AnimZ = v.z,
                AnimRotY = v.rotY,
                AnimTurret = v.turret,
                AnimPitch = v.pitch,
                PrevX = v.x,
                PrevZ = v.z,
                LastShots = v.shots,
                InitializedShots = true,
            };

            entry.Rig = _rigFactory?.Create(visuals, id);
            _entries[id] = entry;
            if (!_tracks.ContainsKey(id))
            {
                var track = new Track();
                track.Push(_clock.Count > 0 ? _clock.Time : Time.realtimeSinceStartupAsDouble, v.x, v.y, v.z, v.rotY);
                _tracks[id] = track;
            }
        }

        private void RemoveVehicle(string id)
        {
            if (_entries.TryGetValue(id, out VehicleEntry entry))
            {
                _entries.Remove(id);
                if (entry.Visuals?.Root != null)
                {
                    if (Application.isPlaying) Destroy(entry.Visuals.Root);
                    else DestroyImmediate(entry.Visuals.Root);
                }
            }
            _tracks.Remove(id);
        }

        public void ClearAll()
        {
            foreach (VehicleEntry entry in _entries.Values)
            {
                if (entry.Visuals?.Root != null)
                {
                    if (Application.isPlaying) Destroy(entry.Visuals.Root);
                    else DestroyImmediate(entry.Visuals.Root);
                }
            }
            _entries.Clear();
            _tracks.Clear();
            _clock.Reset();
            fxPool?.TrackMarks?.Clear();
        }

        /// <summary>
        /// Báo va chạm của xe vid (tốc độ va chạm m/s): tia lửa + mảnh vỡ nhỏ ở mũi/đuôi xe, thân nhún theo hướng đâm,
        /// rung camera nhẹ (xe mình lái: đủ mạnh; xe khác: giảm theo khoảng cách tới camera).
        /// Gọi từ VehicleController khi DriveStep.Blocked vừa bật, hoặc từ chính VehicleWorld khi tốc độ xe khác tụt đột ngột.
        /// </summary>
        public void NotifyImpact(string vid, float impactSpeed, bool local, double nowSec)
        {
            if (impactSpeed <= 0f || !_entries.TryGetValue(vid, out VehicleEntry e) || e.Visuals?.Root == null) return;
            if (nowSec - e.LastImpactSec < VehicleImpactDetector.CooldownSeconds) return;
            e.LastImpactSec = nowSec;

            Transform root = e.Visuals.Root.transform;
            double[] half = VehicleSpecs.Of(e.Kind).Half;
            float dir = e.Speed < -0.5f ? -1f : 1f;
            Vector3 fwd = root.forward * dir;
            Vector3 contact = root.position + fwd * (float)half[2] + Vector3.up * (float)(half[1] * 0.6);
            fxPool?.EmitImpact(contact, -fwd, impactSpeed);

            if (e.Rig != null)
            {
                e.Rig.Body.KickPitch(dir * VehicleImpactLogic.PitchKick(impactSpeed));
                e.Rig.Body.KickHeave(Mathf.Min(0.8f, impactSpeed * 0.04f));
            }

            Camera cam = Camera.main;
            float shakeSpeed = local || cam == null
                ? impactSpeed
                : VehicleImpactLogic.RemoteShakeSpeed(impactSpeed, Vector3.Distance(cam.transform.position, contact));
            if (shakeSpeed > 0f)
            {
                CameraDirector.ResolveInstance()?.EmitVehicleImpact(contact, shakeSpeed);
            }
        }

        private VehicleMap EnsureVehicleMap()
        {
            LoadedMap current = roomMapLoader != null ? roomMapLoader.CurrentMap : null;
            if (current != null && current != _boundMap)
            {
                _boundMap = current;
                _vehicleMap = VehicleUtils.BuildVehicleMap(current);
                _surfaceMap = VehicleSurfaceMap.Build(current);
                fxPool?.TrackMarks?.Clear();
            }
            else if (_vehicleMap == null)
            {
                _vehicleMap = VehicleUtils.BuildVehicleMap(null);
            }
            _groundFn ??= GroundUnity;
            return _vehicleMap;
        }

        /// <summary>Độ cao đất (Unity) tại (x, z) theo bản đồ xe hiện tại, kể cả mặt cầu/boong.</summary>
        private float GroundUnity(float ux, float uz)
        {
            return _vehicleMap != null ? (float)VehicleFit.TankGround(_vehicleMap, -ux, uz) : 0f;
        }

        /// <summary>Đặt bản đồ bề mặt (bụi bánh) thủ công, dùng khi kiểm thử/chụp ảnh không có RoomMapLoader.</summary>
        public void SetSurfaceMapOverride(VehicleSurfaceMap map)
        {
            _surfaceMap = map ?? VehicleSurfaceMap.Uniform(VehicleSurface.Dirt);
        }

        private void EnsureBuilderAndFx()
        {
            _builder ??= new VehicleModelBuilder();
            _rigFactory ??= new VehicleRigFactory();
            if (fxPool == null)
            {
                fxPool = GetComponent<VehicleFxPool>();
                if (fxPool == null)
                {
                    fxPool = gameObject.AddComponent<VehicleFxPool>();
                }
            }
            fxPool.Prewarm();
            if (GetComponent<VehicleAudioDriver>() == null) gameObject.AddComponent<VehicleAudioDriver>(); // hook AUD-VEH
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

        private void HandleVehicleFx(VehicleFxMessage msg)
        {
            fxPool?.HandleVehicleFx(msg, Time.realtimeSinceStartup);
        }

        private void HandleMortarFx(MortarFxMessage msg)
        {
            fxPool?.HandleMortarFx(msg, Time.realtimeSinceStartup);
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
            _offAdd = callbacks.OnAdd(s => s.vehicles, (id, v) =>
            {
                if (room.State != null) ReconcileState(room.State);
            }, immediate: true);
            _offRemove = callbacks.OnRemove(s => s.vehicles, (id, v) =>
            {
                RemoveVehicle(id);
            });

            if (room.State != null)
            {
                ReconcileState(room.State);
            }
        }

        private void UnbindRoom()
        {
            _offAdd?.Invoke();
            _offAdd = null;
            _offRemove?.Invoke();
            _offRemove = null;
            _boundRoom = null;
        }
    }
}
