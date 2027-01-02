using System;
using System.Collections.Generic;
using Colyseus;
using Colyseus.Schema;
using TenTides.Core.Protocol;
using TenTides.Net.Schema;
using UnityEngine;

namespace TenTides.Net
{
    public struct RemoteSoldierMotion
    {
        public bool Moving;
        public bool Running;
        public bool Sitting;
        public bool Sliding;
        public bool Swimming;
        public bool Climbing;
        public bool Crouching;
        public bool Prone;
        public bool Aiming;
        public float AimPitch;
        public float Lean;
        public byte Gait;
        public bool Airborne;
        public float Vy;
        public int Jumps;
        public bool Diving;
        public float Speed; // < 0: tự đo từ dịch chuyển Transform
        public float Hp;    // < 0: không rõ
        public bool Dead;
        public bool InstantRagdoll;
        public string Weapon;
        public string Sight;
        public string Atts;
        public float Wall;
        public float Reload; // < 0: không nạp đạn
        public float Swap;
        public int Firing;
        public string Act;
        public int ActN;
        public float Dizzy;
        public float Stun;
        /// <summary>Đội của người này (rỗng nếu không chia đội); bước chân dùng để phân biệt đồng đội và địch.</summary>
        public string Team;
        /// <summary>Thân của chính người chơi ở góc 3.</summary>
        public bool Self;
        /// <summary>PlayerState.wounds.</summary>
        public int Wounds;
        /// <summary>Đang kéo người / đang bị kéo; Partner là chỗ người kia (Unity).</summary>
        public bool Dragging;
        public bool Tightening; // chỉ ảnh chụp kiểm: giữ động tác siết garô
        public bool Dragged;
        public Vector3 Partner;
    }

    public interface IRemoteSoldierAnimator
    {
        void ApplyMotion(in RemoteSoldierMotion motion);
        void ResetAnimatorState();
        /// <summary>Một phát đạn bay tới lính này (toạ độ web): hướng bay và điểm cuối tia. Dùng cho giật trúng có hướng và xác ngã theo đạn.</summary>
        void NotifyShot(double dirX, double dirY, double dirZ, double endX, double endY, double endZ);
        /// <summary>Một vụ nổ tại tâm (toạ độ web). Trả khoảng cách tới tâm, âm nếu ngoài tầm đẩy.</summary>
        double NotifyBlast(double cx, double cy, double cz);
        /// <summary>Nghe tiếng súng tại (srcX, srcZ) toạ độ web, không trúng mình: liếc về đó với độ mạnh 0–1.</summary>
        void NotifyHeardShot(double srcX, double srcZ, float strength);
    }

    /// <summary>
    /// Tạo / huỷ instance Soldier.prefab cho mọi người chơi khác (gồm cả bot),
    /// đặt vị trí và hướng rotY theo sampleTrack (quy ước Ux = -x, Euler(0, -rotY*Rad2Deg, 0)),
    /// và truyền trạng thái hoạt ảnh + vận tốc nội suy cho SoldierAnimator.
    /// </summary>
    public class RemotePlayers : MonoBehaviour
    {
        private const double CorpseDurationSeconds = 6.5;
        private const int GaitSlideKind = 1;
        private const int GaitKindMask = 3;
        private const int GaitAirBit = 4;

        private static readonly System.Type s_fallbackAnimatorType =
            System.Type.GetType("TenTides.Character.SoldierAnimator, TenTides.Character");

        [Header("References")]
        [SerializeField] private NetClient netClient;
        [SerializeField] private GameObject soldierPrefab;
        [SerializeField] private Material blueSuitMaterial;
        [SerializeField] private Material redSuitMaterial;
        [SerializeField] private int suitMaterialIndex = 4;
        [SerializeField] private GameObject localVisualRoot;

        private sealed class SoldierEntry
        {
            public GameObject Go;
            public IRemoteSoldierAnimator Animator;
            public bool WasAlive;
            public bool CorpseActive;
            public double CorpseHideAt;
            public bool WasAir;
            public int Jumps;
            public float JumpPending;
            public float SmoothedSpeed;
            public float SmoothedVy;
            public bool HasPrevPos;
            public Vector3 PrevPos;
            public bool WasReloading;
            public double ReloadStartedAt;
            public string LastActiveSlot = "";
            public string LastWeaponId = "";
            public double SwapStartedAt;
            public string LastTeam = "";
            public string LastOutfit = "";
            public int DragFrame = -10; // khung gần nhất có người bị mình kéo
            public Vector3 DragVictim;
        }

        private readonly Dictionary<string, SoldierEntry> _soldiers = new Dictionary<string, SoldierEntry>();
        private readonly List<string> _removeBuffer = new List<string>();
        private Room<IslandState> _boundRoom;
        private Action _offAdd;
        private Action _offRemove;
        private SoldierEntry _self;
        private string _selfId;
        private MeshRenderer _capsuleRenderer;
        private string _testLocalPlayerId;

        public int RemoteCount => _soldiers.Count;

        /// <summary>Test.</summary>
        public GameObject SelfBody => _self?.Go;

        /// <summary>Test.</summary>
        public void SetTestContext(GameObject prefab, GameObject capsuleRoot, string localPlayerId)
        {
            soldierPrefab = prefab;
            localVisualRoot = capsuleRoot;
            _testLocalPlayerId = localPlayerId;
        }

        /// <summary>Test.</summary>
        public void SetTestSuitMaterials(Material blue, Material red)
        {
            blueSuitMaterial = blue;
            redSuitMaterial = red;
        }

        /// <summary>Test.</summary>
        public void TestNotifyPlayerAdded(string id, PlayerState player) => OnPlayerAdded(id, player);

        /// <summary>Test.</summary>
        public void TestNotifyPlayerRemoved(string id, PlayerState player) => OnPlayerRemoved(id, player);

        /// <summary>Test.</summary>
        public void TestStep(IslandState state, float dt, double now) => StepState(state, dt, now);

        /// <summary>Test.</summary>
        public void TestHandleShot(ShotMessage message) => HandleShot(message);

        /// <summary>Test.</summary>
        public void TestHandleBoom(BoomMessage message) => HandleBoom(message);

        private void Awake()
        {
            if (netClient == null)
            {
                netClient = FindFirstObjectByType<NetClient>();
            }
        }

        private void OnEnable()
        {
            if (netClient != null)
            {
                netClient.OnRoomReady += HandleRoomReady;
                netClient.OnRoomLeft += HandleRoomLeft;
                netClient.OnStateUpdated += HandleStateUpdated;
                netClient.OnShotReceived += HandleShot;
                netClient.OnBoomReceived += HandleBoom;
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
                netClient.OnShotReceived -= HandleShot;
                netClient.OnBoomReceived -= HandleBoom;
            }

            UnbindRoom();
            ClearAllSoldiers();
        }

        /// <summary>Số lính dựng tối đa mỗi khung: 99 bot tới trong một gói mà dựng hết một lượt thì khựng ở giây đầu trận.</summary>
        public const int SpawnsPerFrame = 4;
        private int _spawnFrame = -1, _spawned;
        private bool _spawnPending;
        private bool _throttleInTest;

        /// <summary>Test: bật giới hạn khi không ở Play mode.</summary>
        public void TestThrottleSpawns() => _throttleInTest = true;

        private void Update()
        {
            if (_spawnPending && _boundRoom?.State != null)
            {
                _spawnPending = false;
                ReconcilePlayers(_boundRoom.State);
            }

            StepState(_boundRoom?.State, Time.deltaTime, Time.realtimeSinceStartupAsDouble);
        }

        private void StepState(IslandState state, float dt, double now)
        {
            if (state?.players == null || (_soldiers.Count == 0 && _self == null))
            {
                return;
            }

            foreach (KeyValuePair<string, SoldierEntry> kv in _soldiers)
            {
                UpdateSoldierEntry(kv.Key, kv.Value, state, dt, now, isSelf: false);
            }

            if (_self != null && !string.IsNullOrEmpty(_selfId))
            {
                UpdateSoldierEntry(_selfId, _self, state, dt, now, isSelf: true);
            }
        }

        private void UpdateSoldierEntry(string id, SoldierEntry entry, IslandState state, float dt, double now, bool isSelf)
        {
            GameObject go = entry.Go;
            if (go == null)
            {
                return;
            }

            if (!state.players.TryGetValue(id, out PlayerState player) || player == null)
            {
                return;
            }

            bool inVehicle = !string.IsNullOrEmpty(player.vehicle);
            bool alive = player.alive && (player.maxHp <= 0 || player.hp > 0);

            if (entry.WasAlive && !alive && !inVehicle)
            {
                entry.CorpseActive = true;
                entry.CorpseHideAt = now + CorpseDurationSeconds;
            }
            else if (alive)
            {
                entry.CorpseActive = false;
            }
            else if (entry.CorpseActive && now >= entry.CorpseHideAt)
            {
                entry.CorpseActive = false;
            }

            entry.WasAlive = alive;

            bool visible = isSelf
                ? (localVisualRoot != null && localVisualRoot.activeInHierarchy && (alive || entry.CorpseActive))
                : (!inVehicle && (alive || entry.CorpseActive));
            if (go.activeSelf != visible)
            {
                go.SetActive(visible);
            }

            if (!visible)
            {
                entry.HasPrevPos = false;
                return;
            }

            string team = player.team ?? "";
            string outfit = player.kit?.outfit ?? "";
            if (!string.Equals(team, entry.LastTeam, StringComparison.Ordinal) ||
                !string.Equals(outfit, entry.LastOutfit, StringComparison.Ordinal))
            {
                entry.LastTeam = team;
                entry.LastOutfit = outfit;
                ApplySuit(go, team, outfit);
            }

            Vector3 pos;
            if (alive)
            {
                Quaternion rot;
                if (isSelf)
                {
                    Transform poseTr = localVisualRoot.transform.parent != null
                        ? localVisualRoot.transform.parent
                        : localVisualRoot.transform;
                    pos = poseTr.position;
                    rot = poseTr.rotation;
                }
                else if (netClient != null && netClient.TrySamplePlayer(id, out NetPose pose))
                {
                    pos = NetClient.WebToUnityPosition(pose.x, pose.y, pose.z);
                    rot = NetClient.WebToUnityRotation(pose.rotY);
                }
                else
                {
                    pos = NetClient.WebToUnityPosition(player.x, player.y, player.z);
                    rot = NetClient.WebToUnityRotation(player.rotY);
                }

                go.transform.SetPositionAndRotation(pos, rot);
            }
            else
            {
                pos = go.transform.position;
            }
            TenTides.Core.Combat.GoreBus.Report(id, pos.x, pos.y, pos.z, alive, player.hp, player.maxHp, isSelf); // W24 gore
            TenTides.Core.Combat.GoreBus.ReportBody(id, go, player.wounds, alive, isSelf); // W30 vết thương

            if (entry.HasPrevPos && dt > 1e-5f)
            {
                float dx = pos.x - entry.PrevPos.x;
                float dy = pos.y - entry.PrevPos.y;
                float dz = pos.z - entry.PrevPos.z;
                float horizSq = dx * dx + dz * dz;
                if (horizSq <= 900f * dt * dt)
                {
                    float instSpeed = Mathf.Min(15f, Mathf.Sqrt(horizSq) / dt);
                    entry.SmoothedSpeed += (instSpeed - entry.SmoothedSpeed) * Mathf.Min(1f, dt * 8f);
                    float instVy = dy / dt;
                    entry.SmoothedVy += (instVy - entry.SmoothedVy) * Mathf.Min(1f, dt * 12f);
                }
                else
                {
                    entry.SmoothedSpeed = 0f;
                    entry.SmoothedVy = 0f;
                }
            }
            entry.PrevPos = pos;
            entry.HasPrevPos = true;

            bool air = alive && (player.gait & GaitAirBit) != 0;
            if (air && !entry.WasAir)
            {
                entry.JumpPending = 0.25f;
            }
            if (entry.JumpPending > 0f && dt > 0f)
            {
                entry.JumpPending -= dt;
                if (entry.SmoothedVy > 1.2f)
                {
                    entry.Jumps++;
                    entry.JumpPending = 0f;
                }
            }
            entry.WasAir = air;

            ResolveKitState(player, entry, now, out string weapon, out string sight, out string atts, out float reload, out float swap);

            bool sliding = (player.gait & GaitKindMask) == GaitSlideKind;
            bool running = (entry.SmoothedSpeed > 6.9f && !player.crouching && !player.prone && !player.aiming) || sliding;

            var motion = new RemoteSoldierMotion
            {
                Moving = player.moving,
                Running = running,
                Sitting = player.sitting,
                Sliding = sliding,
                Swimming = player.swimming,
                Climbing = !string.IsNullOrEmpty(player.climbing),
                Crouching = player.crouching,
                Prone = player.prone,
                Aiming = player.aiming,
                AimPitch = (float)player.aimPitch,
                Lean = (float)player.lean,
                Gait = player.gait,
                Airborne = air,
                Vy = entry.SmoothedVy,
                Jumps = entry.Jumps,
                Speed = dt > 1e-5f ? entry.SmoothedSpeed : -1f,
                Hp = player.maxHp > 0 ? player.hp : -1f,
                Dead = !alive,
                Weapon = weapon,
                Sight = sight,
                Atts = atts,
                Reload = reload,
                Swap = swap,
                Firing = player.shots,
                Act = player.act ?? "",
                ActN = player.actN,
                Dizzy = (float)player.dizzy,
                Stun = (float)player.stun,
                Team = team,
                Self = isSelf,
                Wounds = player.wounds,
            };
            if (alive && !string.IsNullOrEmpty(player.dragBy))
            {
                SoldierEntry puller = string.Equals(player.dragBy, _selfId, StringComparison.Ordinal) ? _self
                    : _soldiers.TryGetValue(player.dragBy, out SoldierEntry other) ? other : null;
                if (puller?.Go != null)
                {
                    motion.Dragged = true;
                    motion.Partner = puller.Go.transform.position;
                    puller.DragFrame = Time.frameCount;
                    puller.DragVictim = pos;
                }
            }
            if (alive && Time.frameCount - entry.DragFrame <= 1)
            {
                motion.Dragging = true;
                motion.Partner = entry.DragVictim;
            }

            entry.Animator?.ApplyMotion(in motion);
        }

        private static void ResolveKitState(
            PlayerState player,
            SoldierEntry entry,
            double now,
            out string weapon,
            out string sight,
            out string atts,
            out float reload,
            out float swap)
        {
            KitState kit = player.kit;
            if (kit == null)
            {
                weapon = "";
                sight = "";
                atts = "";
                reload = -1f;
                swap = 0f;
                return;
            }

            string slot = kit.active ?? "";
            switch (slot)
            {
                case "primary1":
                    weapon = kit.primary1 ?? "";
                    sight = kit.sight1 ?? "";
                    atts = kit.att1 ?? "";
                    break;
                case "primary2":
                    weapon = kit.primary2 ?? "";
                    sight = kit.sight2 ?? "";
                    atts = kit.att2 ?? "";
                    break;
                case "pistol":
                    weapon = kit.pistol ?? "";
                    sight = kit.sightP ?? "";
                    atts = kit.attP ?? "";
                    break;
                default:
                    weapon = "";
                    sight = "";
                    atts = "";
                    break;
            }

            if (kit.reloading && !entry.WasReloading)
            {
                entry.ReloadStartedAt = now;
            }
            entry.WasReloading = kit.reloading;
            reload = kit.reloading ? Mathf.Clamp((float)((now - entry.ReloadStartedAt) / 2.0), 0f, 0.99f) : -1f;

            if (!string.Equals(slot, entry.LastActiveSlot, StringComparison.Ordinal) ||
                !string.Equals(weapon, entry.LastWeaponId, StringComparison.Ordinal))
            {
                if (!string.IsNullOrEmpty(entry.LastWeaponId) || !string.IsNullOrEmpty(entry.LastActiveSlot))
                {
                    entry.SwapStartedAt = now;
                }
                entry.LastActiveSlot = slot;
                entry.LastWeaponId = weapon;
            }

            double swapElapsed = now - entry.SwapStartedAt;
            if (swapElapsed >= 0.0 && swapElapsed < 0.5)
            {
                float sk = Mathf.Clamp01((float)(swapElapsed / 0.5));
                swap = 1f - sk * sk * (3f - 2f * sk);
            }
            else
            {
                swap = 0f;
            }
        }

        /// <summary>Tầm (m) quanh lính để coi điểm cuối tia `shot` là trúng lính đó.</summary>
        public const double ShotHitRadius = 1.0;
        private const double BodyHeight = 1.8;

        /// <summary>
        /// Tin `shot`: mỗi tia có điểm cuối trong ShotHitRadius quanh trục thân một lính (chân → đầu) thì báo hướng đạn cho lính
        /// gần nhất, trừ chính người bắn. Hướng = từ nòng tới điểm cuối. Không cấp phát bộ nhớ.
        /// </summary>
        private void HandleShot(ShotMessage m)
        {
            if (m == null || m.o == null || m.o.Length < 3 || m.e == null) return;
            TenTides.Core.HitchLog.Mark("đạn");
            for (int r = 0; r < m.e.Length; r++)
            {
                double[] e = m.e[r];
                if (e == null || e.Length < 3) continue;
                string hitId = null;
                SoldierEntry hitEntry = null;
                double bestSq = ShotHitRadius * ShotHitRadius;
                foreach (KeyValuePair<string, SoldierEntry> kv in _soldiers)
                {
                    CheckShotCandidate(kv.Key, kv.Value, e, m.id, ref bestSq, ref hitId, ref hitEntry);
                }
                if (_self != null && !string.IsNullOrEmpty(_selfId))
                {
                    CheckShotCandidate(_selfId, _self, e, m.id, ref bestSq, ref hitId, ref hitEntry);
                }
                if (hitId == null || hitEntry.Animator == null) continue;
                hitEntry.Animator.NotifyShot(e[0] - m.o[0], e[1] - m.o[1], e[2] - m.o[2], e[0], e[1], e[2]);
            }
            // Lính khác (không phải người bắn) nghe tiếng súng trong tầm thì liếc về phía nòng.
            bool quiet = m.s.HasValue && m.s.Value != 0;
            foreach (KeyValuePair<string, SoldierEntry> kv in _soldiers)
            {
                SoldierEntry s = kv.Value;
                if (s == null || s.Animator == null || s.Go == null || !s.Go.activeSelf || string.Equals(kv.Key, m.id, StringComparison.Ordinal)) continue;
                Vector3 p = s.Go.transform.position;
                double dx = m.o[0] + p.x, dz = m.o[2] - p.z;
                float k = HeardStrength(dx * dx + dz * dz, quiet);
                if (k > 0f) s.Animator.NotifyHeardShot(m.o[0], m.o[2], k);
            }
        }

        /// <summary>Tầm nghe tiếng súng để liếc (m); súng giảm thanh nghe gần hơn nhiều.</summary>
        public const double HearRadius = 60.0, HearRadiusQuiet = 15.0;

        /// <summary>Độ liếc 0–1 theo bình phương khoảng cách ngang tới nòng: 1 sát bên, giảm tuyến tính về 0 ở mép tầm.</summary>
        public static float HeardStrength(double distSq, bool quiet)
        {
            double r = quiet ? HearRadiusQuiet : HearRadius;
            if (distSq >= r * r) return 0f;
            return (float)(1.0 - System.Math.Sqrt(distSq) / r);
        }

        private static void CheckShotCandidate(
            string id,
            SoldierEntry entry,
            double[] e,
            string shooterId,
            ref double bestSq,
            ref string hitId,
            ref SoldierEntry hitEntry)
        {
            if (entry == null || entry.Go == null || !entry.Go.activeSelf || string.Equals(id, shooterId, StringComparison.Ordinal))
            {
                return;
            }

            Vector3 p = entry.Go.transform.position;
            double dx = e[0] - (-p.x);
            double dz = e[2] - p.z;
            // Khoảng cách tới đoạn thẳng đứng chân → đầu.
            double dy = e[1] < p.y ? e[1] - p.y : e[1] > p.y + BodyHeight ? e[1] - (p.y + BodyHeight) : 0.0;
            double dSq = dx * dx + dy * dy + dz * dz;
            if (dSq < bestSq)
            {
                bestSq = dSq;
                hitId = id;
                hitEntry = entry;
            }
        }

        /// <summary>Tin `boom`: vụ nổ sát thương (frag, mìn, đạn pháo) đẩy lính còn sống/mới chết trong tầm ra xa tâm.</summary>
        private void HandleBoom(BoomMessage m)
        {
            if (m == null) return;
            TenTides.Core.HitchLog.Mark("nổ");
            if (m.kind != BoomMessage.KindValues.Frag && m.kind != BoomMessage.KindValues.Mine && m.kind != BoomMessage.KindValues.Shell) return;
            TenTides.Core.Combat.GoreBus.RaiseBlast(m.x, m.y, m.z, m.kind); // W24 gore
            foreach (KeyValuePair<string, SoldierEntry> kv in _soldiers)
            {
                SoldierEntry entry = kv.Value;
                if (entry.Go == null || !entry.Go.activeSelf || entry.Animator == null) continue;
                entry.Animator.NotifyBlast(m.x, m.y, m.z);
            }
            if (_self != null && _self.Go != null && _self.Go.activeSelf && _self.Animator != null)
            {
                _self.Animator.NotifyBlast(m.x, m.y, m.z);
            }
        }

        private void HandleRoomReady(Room<IslandState> room)
        {
            BindRoom(room);
        }

        private void HandleRoomLeft(int code)
        {
            UnbindRoom();
            ClearAllSoldiers();
        }

        private void HandleStateUpdated(IslandState state, bool isFirstState)
        {
            ReconcilePlayers(state);
        }

        private void BindRoom(Room<IslandState> room)
        {
            if (_boundRoom == room)
            {
                return;
            }

            UnbindRoom();
            ClearAllSoldiers();
            _boundRoom = room;
            if (room == null)
            {
                return;
            }

            StateCallbackStrategy<IslandState> callbacks = Callbacks.Get(room);
            _offAdd = callbacks.OnAdd(s => s.players, OnPlayerAdded, immediate: true);
            _offRemove = callbacks.OnRemove(s => s.players, OnPlayerRemoved);

            if (room.State != null)
            {
                ReconcilePlayers(room.State);
            }
        }

        private void UnbindRoom()
        {
            _offAdd?.Invoke();
            _offAdd = null;
            _offRemove?.Invoke();
            _offRemove = null;
            _boundRoom = null;
            DestroySelfSoldier();
        }

        private void OnPlayerAdded(string id, PlayerState player)
        {
            if (IsLocalPlayer(id, player))
            {
                RemoveRemoteSoldier(id);
                SpawnSelfSoldier(id, player);
                return;
            }

            SpawnOrUpdateSoldier(id, player);
        }

        private void OnPlayerRemoved(string id, PlayerState player)
        {
            RemoveSoldier(id);
        }

        private void ReconcilePlayers(IslandState state)
        {
            if (state?.players == null)
            {
                return;
            }

            _removeBuffer.Clear();
            foreach (string id in _soldiers.Keys)
            {
                if (!state.players.TryGetValue(id, out PlayerState p) || IsLocalPlayer(id, p))
                {
                    _removeBuffer.Add(id);
                }
            }

            for (int i = 0; i < _removeBuffer.Count; i++)
            {
                RemoveSoldier(_removeBuffer[i]);
            }

            if (_self != null && !string.IsNullOrEmpty(_selfId))
            {
                if (!state.players.TryGetValue(_selfId, out PlayerState sp) || !IsLocalPlayer(_selfId, sp))
                {
                    DestroySelfSoldier();
                }
            }

            foreach (KeyValuePair<string, PlayerState> kv in state.players)
            {
                if (IsLocalPlayer(kv.Key, kv.Value))
                {
                    SpawnSelfSoldier(kv.Key, kv.Value);
                }
                else if (!_soldiers.ContainsKey(kv.Key))
                {
                    SpawnOrUpdateSoldier(kv.Key, kv.Value);
                }
            }
        }

        private bool IsLocalPlayer(string id, PlayerState player)
        {
            if (!string.IsNullOrEmpty(_testLocalPlayerId) && id == _testLocalPlayerId)
            {
                return true;
            }

            if (netClient != null && !string.IsNullOrEmpty(netClient.MyPlayerId) && id == netClient.MyPlayerId)
            {
                return true;
            }

            string mySession = _boundRoom?.SessionId;
            return player != null && !string.IsNullOrEmpty(mySession) && player.sessionId == mySession;
        }

        private void SpawnOrUpdateSoldier(string id, PlayerState player)
        {
            if (soldierPrefab == null || player == null || _soldiers.ContainsKey(id))
            {
                return;
            }

            if (Application.isPlaying || _throttleInTest)
            {
                if (_spawnFrame != Time.frameCount)
                {
                    _spawnFrame = Time.frameCount;
                    _spawned = 0;
                }

                if (_spawned >= SpawnsPerFrame)
                {
                    _spawnPending = true; // khung sau ReconcilePlayers dựng tiếp
                    return;
                }
                _spawned++;
            }

            using var hitch = TenTides.Core.HitchLog.Scope("lính.tạo");
            Vector3 pos = NetClient.WebToUnityPosition(player.x, player.y, player.z);
            Quaternion rot = NetClient.WebToUnityRotation(player.rotY);
            GameObject go = Instantiate(soldierPrefab, pos, rot, transform);
            string tag = player.bot ? "Bot" : "Player";
            go.name = $"{tag}_{id}_{player.name}";

            bool alive = player.alive && (player.maxHp <= 0 || player.hp > 0);
            SoldierEntry entry = CreateSoldierEntry(go, player.team ?? "", player.kit?.outfit ?? "", alive, pos);
            go.SetActive(alive && string.IsNullOrEmpty(player.vehicle));
            _soldiers[id] = entry;
        }

        private void SpawnSelfSoldier(string id, PlayerState player)
        {
            if (soldierPrefab == null || localVisualRoot == null || player == null)
            {
                return;
            }

            if (_self != null)
            {
                if (string.Equals(_selfId, id, StringComparison.Ordinal))
                {
                    return;
                }
                DestroySelfSoldier();
            }

            Transform poseTr = localVisualRoot.transform.parent != null
                ? localVisualRoot.transform.parent
                : localVisualRoot.transform;
            Vector3 pos = poseTr.position;
            Quaternion rot = poseTr.rotation;
            GameObject go = Instantiate(soldierPrefab, pos, rot, transform);
            go.name = $"Player_{id}_{player.name}"; // cùng quy ước tên với lính khác: SoldierGunSkin tìm skin súng theo tiền tố này

            bool alive = player.alive && (player.maxHp <= 0 || player.hp > 0);
            SoldierEntry entry = CreateSoldierEntry(go, player.team ?? "", player.kit?.outfit ?? "", alive, pos);
            go.SetActive(localVisualRoot.activeInHierarchy && alive);

            _capsuleRenderer = localVisualRoot.GetComponent<MeshRenderer>();
            if (_capsuleRenderer != null)
            {
                _capsuleRenderer.enabled = false;
            }

            _selfId = id;
            _self = entry;
        }

        private SoldierEntry CreateSoldierEntry(GameObject go, string team, string outfit, bool alive, Vector3 pos)
        {
            IRemoteSoldierAnimator anim = go.GetComponent<IRemoteSoldierAnimator>();
            if (anim == null && s_fallbackAnimatorType != null)
            {
                anim = go.AddComponent(s_fallbackAnimatorType) as IRemoteSoldierAnimator;
            }

            ApplySuit(go, team, outfit);
            return new SoldierEntry
            {
                Go = go,
                Animator = anim,
                WasAlive = alive,
                HasPrevPos = true,
                PrevPos = pos,
                LastTeam = team,
                LastOutfit = outfit,
            };
        }

        /// <summary>Lính đứng yên để chụp kiểm bản build (-tt-soldiers); cùng prefab, bộ đồ và hoạt ảnh như lính trong trận.</summary>
        public GameObject SpawnPreview(string soldierName, Vector3 pos, Quaternion rot, string team, string outfit, string weapon, int wounds = 0)
        {
            if (soldierPrefab == null) return null;
            GameObject go = Instantiate(soldierPrefab, pos, rot, transform);
            go.name = soldierName;
            ApplySuit(go, team, outfit);
            go.SetActive(true);
            go.GetComponent<IRemoteSoldierAnimator>()?.ApplyMotion(new RemoteSoldierMotion
            {
                Hp = 100f, Team = team, Weapon = weapon, Reload = -1f, Wounds = wounds & 0xFFFF,
                Dragged = (wounds & 0x10000) != 0, Dragging = (wounds & 0x20000) != 0, Tightening = (wounds & 0x40000) != 0,
                // Người bị kéo thì người kéo ở sau lưng, người kéo thì người nằm ở trước mặt.
                Partner = pos + rot * ((wounds & 0x10000) != 0 ? Vector3.back : Vector3.forward),
            });
            return go;
        }

        private void ApplySuit(GameObject go, string team, string outfit)
        {
            Material teamMat = team == "red" ? redSuitMaterial : team == "blue" ? blueSuitMaterial : null;
            Material mat = OutfitLook.SuitMaterial(OutfitLook.TeamKey(team, outfit)) ?? teamMat;
            if (mat == null)
            {
                return;
            }

            SkinnedMeshRenderer smr = go.GetComponentInChildren<SkinnedMeshRenderer>();
            if (smr != null && suitMaterialIndex >= 0 && suitMaterialIndex < smr.sharedMaterials.Length)
            {
                Material[] mats = smr.sharedMaterials;
                mats[suitMaterialIndex] = mat;
                smr.sharedMaterials = mats;
            }
        }

        private void RemoveSoldier(string id)
        {
            RemoveRemoteSoldier(id);
            if (_self != null && string.Equals(_selfId, id, StringComparison.Ordinal))
            {
                DestroySelfSoldier();
            }
        }

        private void RemoveRemoteSoldier(string id)
        {
            if (_soldiers.TryGetValue(id, out SoldierEntry entry))
            {
                _soldiers.Remove(id);
                entry.Animator?.ResetAnimatorState();
                DestroySoldierObject(entry.Go);
            }
        }

        private void ClearAllSoldiers()
        {
            foreach (SoldierEntry entry in _soldiers.Values)
            {
                entry.Animator?.ResetAnimatorState();
                DestroySoldierObject(entry.Go);
            }

            _soldiers.Clear();
            DestroySelfSoldier();
        }

        private void DestroySelfSoldier()
        {
            if (_capsuleRenderer != null)
            {
                _capsuleRenderer.enabled = true;
                _capsuleRenderer = null;
            }
            else if (localVisualRoot != null)
            {
                MeshRenderer mr = localVisualRoot.GetComponent<MeshRenderer>();
                if (mr != null)
                {
                    mr.enabled = true;
                }
            }

            if (_self != null)
            {
                _self.Animator?.ResetAnimatorState();
                DestroySoldierObject(_self.Go);
                _self = null;
            }

            _selfId = null;
        }

        private static void DestroySoldierObject(GameObject go)
        {
            if (go == null)
            {
                return;
            }

            if (Application.isPlaying)
            {
                Destroy(go);
            }
            else
            {
                DestroyImmediate(go);
            }
        }
    }
}
