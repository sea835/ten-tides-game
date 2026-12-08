using System;
using System.Collections.Generic;
using Colyseus;
using Colyseus.Schema;
using TenTides.Net.Schema;
using UnityEngine;

namespace TenTides.Net
{
    /// <summary>
    /// Tạo / huỷ instance Soldier.prefab cho mọi người chơi khác (gồm cả bot),
    /// đặt vị trí và hướng rotY theo sampleTrack (quy ước Ux = -x, Euler(0, -rotY*Rad2Deg, 0)).
    /// </summary>
    public class RemotePlayers : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private NetClient netClient;
        [SerializeField] private GameObject soldierPrefab;
        [SerializeField] private Material blueSuitMaterial;
        [SerializeField] private Material redSuitMaterial;
        [SerializeField] private int suitMaterialIndex = 4;

        private readonly Dictionary<string, GameObject> _soldiers = new Dictionary<string, GameObject>();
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
            ClearAllSoldiers();
        }

        private void Update()
        {
            IslandState state = _boundRoom?.State;
            if (state?.players == null || _soldiers.Count == 0)
            {
                return;
            }

            foreach (KeyValuePair<string, GameObject> kv in _soldiers)
            {
                string id = kv.Key;
                GameObject go = kv.Value;
                if (go == null)
                {
                    continue;
                }

                if (!state.players.TryGetValue(id, out PlayerState player) || player == null)
                {
                    continue;
                }

                bool visible = player.alive && string.IsNullOrEmpty(player.vehicle);
                if (go.activeSelf != visible)
                {
                    go.SetActive(visible);
                }

                if (!visible)
                {
                    continue;
                }

                if (netClient != null && netClient.TrySamplePlayer(id, out NetPose pose))
                {
                    go.transform.SetPositionAndRotation(
                        NetClient.WebToUnityPosition(pose.x, pose.y, pose.z),
                        NetClient.WebToUnityRotation(pose.rotY));
                }
                else
                {
                    go.transform.SetPositionAndRotation(
                        NetClient.WebToUnityPosition(player.x, player.y, player.z),
                        NetClient.WebToUnityRotation(player.rotY));
                }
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

            ApplyTeamSuit(go, player.team);
            go.SetActive(player.alive && string.IsNullOrEmpty(player.vehicle));
            _soldiers[id] = go;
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
            if (_soldiers.TryGetValue(id, out GameObject go))
            {
                _soldiers.Remove(id);
                if (go != null)
                {
                    Destroy(go);
                }
            }
        }

        private void ClearAllSoldiers()
        {
            foreach (GameObject go in _soldiers.Values)
            {
                if (go != null)
                {
                    Destroy(go);
                }
            }

            _soldiers.Clear();
        }
    }
}
