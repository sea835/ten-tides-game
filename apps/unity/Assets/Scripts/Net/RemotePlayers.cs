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
    }

    public interface IRemoteSoldierAnimator
    {
        void ApplyMotion(in RemoteSoldierMotion motion);
        void ResetAnimatorState();
        /// <summary>Một phát đạn bay tới lính này (toạ độ web): hướng bay và điểm cuối tia. Dùng cho giật trúng có hướng và xác ngã theo đạn.</summary>
        void NotifyShot(double dirX, double dirY, double dirZ, double endX, double endY, double endZ);
        /// <summary>Một vụ nổ tại tâm (toạ độ web). Trả khoảng cách tới tâm, âm nếu ngoài tầm đẩy.</summary>
        double NotifyBlast(double cx, double cy, double cz);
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
        }

        private readonly Dictionary<string, SoldierEntry> _soldiers = new Dictionary<string, SoldierEntry>();
        private readonly List<string> _removeBuffer = new List<string>();
        private Room<IslandState> _boundRoom;
        private Action _offAdd;
        private Action _offRemove;

        public int RemoteCount => _soldiers.Count;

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

        private void Update()
        {
            IslandState state = _boundRoom?.State;
            if (state?.players == null || _soldiers.Count == 0)
            {
                return;
            }

            float dt = Time.deltaTime;
            double now = Time.realtimeSinceStartupAsDouble;

            foreach (KeyValuePair<string, SoldierEntry> kv in _soldiers)
            {
                string id = kv.Key;
                SoldierEntry entry = kv.Value;
                GameObject go = entry.Go;
                if (go == null)
                {
                    continue;
                }

                if (!state.players.TryGetValue(id, out PlayerState player) || player == null)
                {
                    continue;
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

                bool visible = !inVehicle && (alive || entry.CorpseActive);
                if (go.activeSelf != visible)
                {
                    go.SetActive(visible);
                }

                if (!visible)
                {
                    entry.HasPrevPos = false;
                    continue;
                }

                Vector3 pos;
                if (alive)
                {
                    Quaternion rot;
                    if (netClient != null && netClient.TrySamplePlayer(id, out NetPose pose))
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
                    Team = player.team ?? "",
                };

                entry.Animator?.ApplyMotion(in motion);
            }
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
            for (int r = 0; r < m.e.Length; r++)
            {
                double[] e = m.e[r];
                if (e == null || e.Length < 3) continue;
                string hitId = null;
                SoldierEntry hitEntry = null;
                double bestSq = ShotHitRadius * ShotHitRadius;
                foreach (KeyValuePair<string, SoldierEntry> kv in _soldiers)
                {
                    SoldierEntry entry = kv.Value;
                    if (entry.Go == null || !entry.Go.activeSelf || string.Equals(kv.Key, m.id, StringComparison.Ordinal)) continue;
                    Vector3 p = entry.Go.transform.position;
                    double dx = e[0] - (-p.x);
                    double dz = e[2] - p.z;
                    // Khoảng cách tới đoạn thẳng đứng chân → đầu.
                    double dy = e[1] < p.y ? e[1] - p.y : e[1] > p.y + BodyHeight ? e[1] - (p.y + BodyHeight) : 0.0;
                    double dSq = dx * dx + dy * dy + dz * dz;
                    if (dSq < bestSq)
                    {
                        bestSq = dSq;
                        hitId = kv.Key;
                        hitEntry = entry;
                    }
                }
                if (hitId == null || hitEntry.Animator == null) continue;
                hitEntry.Animator.NotifyShot(e[0] - m.o[0], e[1] - m.o[1], e[2] - m.o[2], e[0], e[1], e[2]);
            }
        }

        /// <summary>Tin `boom`: vụ nổ sát thương (frag, mìn, đạn pháo) đẩy lính còn sống/mới chết trong tầm ra xa tâm.</summary>
        private void HandleBoom(BoomMessage m)
        {
            if (m == null) return;
            if (m.kind != BoomMessage.KindValues.Frag && m.kind != BoomMessage.KindValues.Mine && m.kind != BoomMessage.KindValues.Shell) return;
            foreach (KeyValuePair<string, SoldierEntry> kv in _soldiers)
            {
                SoldierEntry entry = kv.Value;
                if (entry.Go == null || !entry.Go.activeSelf || entry.Animator == null) continue;
                entry.Animator.NotifyBlast(m.x, m.y, m.z);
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
        }

        private void OnPlayerAdded(string id, PlayerState player)
        {
            if (IsLocalPlayer(id, player))
            {
                RemoveSoldier(id);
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

            foreach (KeyValuePair<string, PlayerState> kv in state.players)
            {
                if (!IsLocalPlayer(kv.Key, kv.Value) && !_soldiers.ContainsKey(kv.Key))
                {
                    SpawnOrUpdateSoldier(kv.Key, kv.Value);
                }
            }
        }

        private bool IsLocalPlayer(string id, PlayerState player)
        {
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

            Vector3 pos = NetClient.WebToUnityPosition(player.x, player.y, player.z);
            Quaternion rot = NetClient.WebToUnityRotation(player.rotY);
            GameObject go = Instantiate(soldierPrefab, pos, rot, transform);
            string tag = player.bot ? "Bot" : "Player";
            go.name = $"{tag}_{id}_{player.name}";

            IRemoteSoldierAnimator anim = go.GetComponent<IRemoteSoldierAnimator>();
            if (anim == null && s_fallbackAnimatorType != null)
            {
                anim = go.AddComponent(s_fallbackAnimatorType) as IRemoteSoldierAnimator;
            }

            ApplyTeamSuit(go, player.team);
            bool alive = player.alive && (player.maxHp <= 0 || player.hp > 0);
            go.SetActive(alive && string.IsNullOrEmpty(player.vehicle));

            _soldiers[id] = new SoldierEntry
            {
                Go = go,
                Animator = anim,
                WasAlive = alive,
                HasPrevPos = true,
                PrevPos = pos,
            };
        }

        private void ApplyTeamSuit(GameObject go, string team)
        {
            if (string.IsNullOrEmpty(team))
            {
                return;
            }

            Material mat = team == "red" ? redSuitMaterial : team == "blue" ? blueSuitMaterial : null;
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
            if (_soldiers.TryGetValue(id, out SoldierEntry entry))
            {
                _soldiers.Remove(id);
                entry.Animator?.ResetAnimatorState();
                if (entry.Go != null)
                {
                    Destroy(entry.Go);
                }
            }
        }

        private void ClearAllSoldiers()
        {
            foreach (SoldierEntry entry in _soldiers.Values)
            {
                entry.Animator?.ResetAnimatorState();
                if (entry.Go != null)
                {
                    Destroy(entry.Go);
                }
            }

            _soldiers.Clear();
        }
    }
}
