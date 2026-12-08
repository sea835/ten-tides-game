using System;
using System.Collections.Generic;
using Colyseus;
using Colyseus.Schema;
using TenTides.Core.Combat;
using TenTides.Core.MapGen;
using TenTides.Core.Protocol;
using TenTides.Map;
using TenTides.Net;
using TenTides.Net.Schema;
using UnityEngine;

namespace TenTides.GadgetsView
{
    /// <summary>
    /// Sinh/huỷ GameObject cho mọi vật đặt trong IslandState.traps (bao cát có BoxCollider layer World,
    /// hộp tiếp đạn, và mìn phe mình) cùng danh sách mìn riêng từ server message "myMines";
    /// xử lý các message FxMessage / BoomMessage / MineClickPayload / PingBroadcast qua GadgetFxPool.
    /// </summary>
    public sealed class DeployablesWorld : MonoBehaviour
    {
        public sealed class DeployableEntry
        {
            public string Key;
            public string Kind;
            public DeployableVisualRefs Visuals;
            public TrapState State;
        }

        [Header("References")]
        [SerializeField] private NetClient netClient;
        [SerializeField] private RoomMapLoader roomMapLoader;
        [SerializeField] private GadgetFxPool fxPool;

        private readonly Dictionary<string, DeployableEntry> _entries = new Dictionary<string, DeployableEntry>(StringComparer.Ordinal);
        private readonly List<DeployableVisualRefs> _myMineVisuals = new List<DeployableVisualRefs>(16);
        private readonly List<MyMinesPayload> _myMinesCache = new List<MyMinesPayload>(16);
        private readonly List<string> _removeBuffer = new List<string>();

        private DeployableModelBuilder _builder;
        private BoxIndex _boxIndex;
        private ITerrain _terrain;
        private LoadedMap _boundMap;
        private Room<IslandState> _boundRoom;
        private Action _offAdd;
        private Action _offRemove;
        private Action _offMyMines;
        private Action _offMineClick;
        private Action _offPing;
        private IslandState _manualState;
        private string _manualMyId = "";
        private string _manualMyTeam = "";

        public int SpawnedTrapCount => _entries.Count;
        public int SpawnedMyMineCount => _myMineVisuals.Count;
        public int TotalSpawnedCount => _entries.Count + _myMineVisuals.Count;
        public IReadOnlyDictionary<string, DeployableEntry> Entries => _entries;
        public GadgetFxPool FxPool => fxPool;
        public BoxIndex CurrentBoxIndex => EnsureMapCache().index;
        public ITerrain CurrentTerrain => EnsureMapCache().terrain;

        private void Awake()
        {
            if (netClient == null) netClient = FindFirstObjectByType<NetClient>();
            if (roomMapLoader == null) roomMapLoader = FindFirstObjectByType<RoomMapLoader>();
            EnsureBuilderAndFx();
        }

        private void OnEnable()
        {
            EnsureBuilderAndFx();
            if (netClient != null)
            {
                netClient.OnRoomReady += HandleRoomReady;
                netClient.OnRoomLeft += HandleRoomLeft;
                netClient.OnStateUpdated += HandleStateUpdated;
                netClient.OnFxReceived += HandleFx;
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
                netClient.OnFxReceived -= HandleFx;
                netClient.OnBoomReceived -= HandleBoom;
            }

            UnbindRoom();
        }

        private void OnDestroy()
        {
            ClearAll();
            _builder?.Dispose();
            _builder = null;
        }

        private void Update()
        {
            IslandState state = _boundRoom?.State ?? _manualState;
            if (state != null)
            {
                ResolveLocalIdentity(state, out string myId, out string myTeam);
                ReconcileState(state, myId, myTeam);
            }
            (ITerrain terrain, BoxIndex index) = EnsureMapCache();
            fxPool?.Step(Time.realtimeSinceStartup, Time.deltaTime, terrain, index);
        }

        public void SetReferences(NetClient net, RoomMapLoader loader, GadgetFxPool pool = null)
        {
            netClient = net;
            roomMapLoader = loader;
            if (pool != null) fxPool = pool;
            EnsureBuilderAndFx();
        }

        public void SetMapOverride(ITerrain terrain, BoxIndex boxIndex)
        {
            _terrain = terrain;
            _boxIndex = boxIndex;
        }

        public bool TryGetEntry(string key, out DeployableEntry entry)
        {
            if (string.IsNullOrEmpty(key))
            {
                entry = null;
                return false;
            }
            return _entries.TryGetValue(key, out entry);
        }

        /// <summary>
        /// Đồng bộ thêm/bớt/cập nhật toàn bộ vật đặt trong state.traps (bao cát, hộp đạn, mìn phe mình).
        /// Có thể gọi trực tiếp trong EditMode test.
        /// </summary>
        public void ReconcileState(IslandState state, string myId = "", string myTeam = "")
        {
            _manualState = state;
            _manualMyId = myId ?? "";
            _manualMyTeam = myTeam ?? "";
            EnsureBuilderAndFx();

            if (state?.traps == null)
            {
                ClearTraps();
                return;
            }

            _removeBuffer.Clear();
            foreach (KeyValuePair<string, DeployableEntry> kv in _entries)
            {
                if (!state.traps.TryGetValue(kv.Key, out TrapState t)
                    || t == null
                    || kv.Value.Kind != t.defId
                    || !GadgetUtils.IsTrapVisibleToLocal(t, _manualMyId, _manualMyTeam))
                {
                    _removeBuffer.Add(kv.Key);
                }
            }

            for (int i = 0; i < _removeBuffer.Count; i++)
            {
                RemoveTrap(_removeBuffer[i]);
            }

            foreach (KeyValuePair<string, TrapState> kv in state.traps)
            {
                TrapState t = kv.Value;
                if (t == null || !GadgetUtils.IsTrapVisibleToLocal(t, _manualMyId, _manualMyTeam))
                {
                    continue;
                }

                if (!_entries.TryGetValue(kv.Key, out DeployableEntry entry))
                {
                    SpawnTrap(kv.Key, t);
                }
                else
                {
                    entry.State = t;
                    UpdateTrapTransformAndVisuals(entry);
                }
            }
        }

        /// <summary>Đồng bộ danh sách mìn riêng từ gói "myMines" của server.</summary>
        public void ApplyMyMines(IReadOnlyList<MyMinesPayload> mines, string team = "")
        {
            EnsureBuilderAndFx();
            ClearMyMines();
            if (mines == null) return;

            for (int i = 0; i < mines.Count; i++)
            {
                MyMinesPayload m = mines[i];
                if (m == null) continue;
                bool isAt = m.at == true;
                string kind = isAt ? "atmine" : "mine";
                DeployableVisualRefs refs = _builder.Build($"my_{i}", kind, team, 100);
                refs.Root.transform.SetParent(transform, false);
                double yOffset = isAt ? -0.02 : 0.03;
                refs.Root.transform.SetPositionAndRotation(
                    NetClient.WebToUnityPosition(m.x, m.y + yOffset, m.z),
                    Quaternion.identity);
                _myMineVisuals.Add(refs);
            }
        }

        private void SpawnTrap(string key, TrapState t)
        {
            DeployableVisualRefs visuals = _builder.Build(key, t.defId, t.team, t.hp);
            visuals.Root.transform.SetParent(transform, false);
            var entry = new DeployableEntry
            {
                Key = key,
                Kind = t.defId ?? "",
                Visuals = visuals,
                State = t,
            };
            _entries[key] = entry;
            UpdateTrapTransformAndVisuals(entry);
        }

        private void UpdateTrapTransformAndVisuals(DeployableEntry entry)
        {
            if (entry?.Visuals?.Root == null || entry.State == null) return;
            TrapState t = entry.State;
            entry.Visuals.Root.transform.SetPositionAndRotation(
                NetClient.WebToUnityPosition(t.x, t.y, t.z),
                NetClient.WebToUnityRotation(t.rot));
            _builder.ApplyUpdates(entry.Visuals, t.team, t.hp);
        }

        private void RemoveTrap(string key)
        {
            if (_entries.TryGetValue(key, out DeployableEntry entry))
            {
                _entries.Remove(key);
                DestroyGo(entry.Visuals?.Root);
            }
        }

        public void ClearAll()
        {
            ClearTraps();
            ClearMyMines();
        }

        private void ClearTraps()
        {
            foreach (DeployableEntry entry in _entries.Values)
            {
                DestroyGo(entry.Visuals?.Root);
            }
            _entries.Clear();
        }

        private void ClearMyMines()
        {
            for (int i = 0; i < _myMineVisuals.Count; i++)
            {
                DestroyGo(_myMineVisuals[i]?.Root);
            }
            _myMineVisuals.Clear();
        }

        private void EnsureBuilderAndFx()
        {
            _builder ??= new DeployableModelBuilder();
            if (fxPool == null)
            {
                fxPool = GetComponent<GadgetFxPool>();
                if (fxPool == null)
                {
                    fxPool = gameObject.AddComponent<GadgetFxPool>();
                }
            }
            fxPool.Prewarm();
        }

        private (ITerrain terrain, BoxIndex index) EnsureMapCache()
        {
            LoadedMap current = roomMapLoader != null ? roomMapLoader.CurrentMap : null;
            if (current != null && current != _boundMap)
            {
                _boundMap = current;
                _terrain = GadgetUtils.ResolveTerrain(current);
                _boxIndex = GadgetUtils.BuildBoxIndex(current);
            }
            else
            {
                _terrain ??= GadgetUtils.ResolveTerrain(null);
                _boxIndex ??= GadgetUtils.BuildBoxIndex(null);
            }
            return (_terrain, _boxIndex);
        }

        private void ResolveLocalIdentity(IslandState state, out string myId, out string myTeam)
        {
            if (netClient != null && !string.IsNullOrEmpty(netClient.MyPlayerId))
            {
                myId = netClient.MyPlayerId;
                myTeam = netClient.TryGetMyServerPlayer(out PlayerState me) && me != null ? (me.team ?? "") : _manualMyTeam;
                return;
            }
            myId = _manualMyId;
            myTeam = _manualMyTeam;
        }

        private void HandleRoomReady(Room<IslandState> room) => BindRoom(room);

        private void HandleRoomLeft(int code)
        {
            UnbindRoom();
            ClearAll();
        }

        private void HandleStateUpdated(IslandState state, bool isFirstState)
        {
            ResolveLocalIdentity(state, out string myId, out string myTeam);
            ReconcileState(state, myId, myTeam);
        }

        private void HandleFx(FxMessage msg)
        {
            fxPool?.HandleFx(msg, Time.realtimeSinceStartup);
        }

        private void HandleBoom(BoomMessage msg)
        {
            fxPool?.HandleBoom(msg, Time.realtimeSinceStartup);
        }

        private void HandleMyMinesRaw(object raw)
        {
            GadgetUtils.ParseMyMines(raw, _myMinesCache);
            string team = netClient != null && netClient.TryGetMyServerPlayer(out PlayerState me) && me != null ? (me.team ?? "") : "";
            ApplyMyMines(_myMinesCache, team);
        }

        private void HandleMineClick(MineClickPayload msg)
        {
            fxPool?.HandleMineClick(msg, Time.realtimeSinceStartup);
        }

        private void HandlePing(PingBroadcast msg)
        {
            fxPool?.HandlePing(msg, Time.realtimeSinceStartupAsDouble);
        }

        private void BindRoom(Room<IslandState> room)
        {
            if (_boundRoom == room) return;
            UnbindRoom();
            ClearAll();
            _boundRoom = room;
            if (room == null) return;

            StateCallbackStrategy<IslandState> callbacks = Callbacks.Get(room);
            _offAdd = callbacks.OnAdd(s => s.traps, (id, t) =>
            {
                if (room.State != null)
                {
                    ResolveLocalIdentity(room.State, out string myId, out string myTeam);
                    ReconcileState(room.State, myId, myTeam);
                }
            }, immediate: true);
            _offRemove = callbacks.OnRemove(s => s.traps, (id, t) =>
            {
                RemoveTrap(id);
            });

            // Đăng ký message trực tiếp qua room.OnMessage<T> (myMines dùng object vì NetClient đã đăng ký object).
            _offMyMines = room.OnMessage<object>(ServerMessageNames.MyMines, HandleMyMinesRaw);
            _offMineClick = room.OnMessage<MineClickPayload>(ServerMessageNames.MineClick, HandleMineClick);
            _offPing = room.OnMessage<PingBroadcast>(ServerMessageNames.Ping, HandlePing);

            if (netClient != null && netClient.IsConnected)
            {
                _ = room.Send(MessageNames.MyMines);
            }

            if (room.State != null)
            {
                ResolveLocalIdentity(room.State, out string myId, out string myTeam);
                ReconcileState(room.State, myId, myTeam);
            }
        }

        private void UnbindRoom()
        {
            _offAdd?.Invoke();
            _offAdd = null;
            _offRemove?.Invoke();
            _offRemove = null;
            _offMyMines?.Invoke();
            _offMyMines = null;
            _offMineClick?.Invoke();
            _offMineClick = null;
            _offPing?.Invoke();
            _offPing = null;
            _boundRoom = null;
        }

        private static void DestroyGo(GameObject go)
        {
            if (go == null) return;
            if (Application.isPlaying) Destroy(go);
            else DestroyImmediate(go);
        }
    }
}
