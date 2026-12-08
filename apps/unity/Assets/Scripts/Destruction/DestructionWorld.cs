using System;
using System.Collections.Generic;
using Colyseus;
using TenTides.Core.Combat;
using TenTides.Core.Destruction;
using TenTides.Core.MapGen;
using TenTides.Core.Protocol;
using TenTides.Map;
using TenTides.Net;
using TenTides.Net.Schema;
using TenTides.Settings;
using UnityEngine;

namespace TenTides.DestructionView
{
    /// <summary>
    /// Quản lý phá huỷ công trình trên bản đồ (ẩn hộp đã vỡ khỏi mesh chunk gộp, tắt/bật BoxCollider tương ứng,
    /// phủ sạm khối hư), mảnh vỡ bay theo Core DebrisFlight qua DebrisPool, bụi sập nhà (CollapseMessage / BoomMessage),
    /// và thùng thính rơi dù theo AirdropSim kèm BoxCollider khi chạm đất.
    /// </summary>
    public sealed class DestructionWorld : MonoBehaviour
    {
        private sealed class ChunkRecord
        {
            public MeshRenderer Renderer;
            public Mesh Mesh;
            public readonly List<int> BoxIndices = new List<int>();
            /// <summary>Tam giác gốc của từng submesh (MapLoader: 24 đỉnh mỗi khối, nên khối = đỉnh / 24).</summary>
            public List<int>[] SubTris = Array.Empty<List<int>>();
            public bool InDirtyList;
        }

        private struct BoxSlot
        {
            public ChunkRecord Chunk;
            public int LocalIndex;
        }

        [Header("References")]
        [SerializeField] private NetClient netClient;
        [SerializeField] private RoomMapLoader roomMapLoader;
        [SerializeField] private DebrisPool debrisPool;

        private readonly Dictionary<(int cx, int cz, string mat), ChunkRecord> _chunks =
            new Dictionary<(int cx, int cz, string mat), ChunkRecord>();
        private readonly List<ChunkRecord> _dirtyChunks = new List<ChunkRecord>();
        private readonly List<int> _scratchTris = new List<int>(2048);
        private readonly List<string> _removeBuffer = new List<string>();
        private readonly Dictionary<string, AirdropCrateRefs> _airdrops =
            new Dictionary<string, AirdropCrateRefs>(StringComparer.Ordinal);

        private BoxSlot[] _boxSlots = Array.Empty<BoxSlot>();
        private byte[] _boxLevels = Array.Empty<byte>();
        private bool[] _seenBoxes = Array.Empty<bool>();
        private BoxIndex _boxIndex;
        private ITerrain _terrain = new FlatTerrain();

        private LoadedMap _boundMap;
        private Room<IslandState> _boundRoom;
        private IslandState _manualState;
        private AirdropModelBuilder _airdropBuilder;
        private Transform _airdropsRoot;
        private Action _offCollapse;
        private bool _primed;
        private string _qualityOverride;

        public LoadedMap BoundMap => _boundMap;
        public DebrisPool DebrisPool => debrisPool;
        public int BrokenBoxCount { get; private set; }
        public int AirdropCount => _airdrops.Count;
        public CollapseMessage LastCollapse { get; private set; }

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
                netClient.OnBoomReceived -= HandleBoom;
            }
            UnbindRoom();
        }

        private void OnDestroy()
        {
            ClearAirdrops();
            _airdropBuilder?.Dispose();
            _airdropBuilder = null;
        }

        private void Update()
        {
            EnsureMapBound();
            IslandState state = _boundRoom?.State ?? _manualState;
            if (state != null)
            {
                StepVisuals(state, Time.deltaTime, Time.realtimeSinceStartupAsDouble);
            }
            else
            {
                float dt = Mathf.Min(Time.deltaTime > 0f ? Time.deltaTime : (1f / 60f), 0.05f);
                debrisPool?.Step(dt);
            }
        }

        public void SetReferences(NetClient net, RoomMapLoader mapLoader, DebrisPool pool = null)
        {
            netClient = net;
            roomMapLoader = mapLoader;
            if (pool != null) debrisPool = pool;
            EnsureDeps();
        }

        public void SetQualityOverride(string quality)
        {
            _qualityOverride = quality;
        }

        public void SetPrimed(bool primed)
        {
            _primed = primed;
        }

        /// <summary>
        /// Gắn một LoadedMap thủ công (dùng trong EditMode test hoặc khi nạp map không qua RoomMapLoader).
        /// </summary>
        public void BindLoadedMap(LoadedMap map)
        {
            if (_boundMap == map) return;

            _boundMap = map;
            _chunks.Clear();
            _dirtyChunks.Clear();
            _primed = false;
            BrokenBoxCount = 0;

            if (map == null || map.Placements?.boxes == null)
            {
                _boxSlots = Array.Empty<BoxSlot>();
                _boxLevels = Array.Empty<byte>();
                _seenBoxes = Array.Empty<bool>();
                _boxIndex = null;
                _terrain = new FlatTerrain();
                debrisPool?.SetWorldProbe(_terrain, null);
                return;
            }

            BoxPlacement[] boxes = map.Placements.boxes;
            int count = boxes.Length;
            _boxSlots = new BoxSlot[count];
            _boxLevels = new byte[count];
            _seenBoxes = new bool[count];

            _terrain = DestructionUtils.ResolveTerrain(map);
            _boxIndex = DestructionUtils.BuildBoxIndex(map);
            _boxIndex.Dead = new bool[count];
            debrisPool?.SetWorldProbe(_terrain, _boxIndex);

            float half = map.Meta != null && map.Meta.half > 0f ? map.Meta.half : 240f;
            Transform boxesRoot = map.BoxesRoot;

            for (int i = 0; i < count; i++)
            {
                BoxPlacement b = boxes[i];
                string matKey = string.IsNullOrEmpty(b.mat) ? "concrete" : b.mat;
                float ux = -b.x;
                float uz = b.z;
                int cx = Mathf.FloorToInt((ux + half) / MapLoader.ChunkSize);
                int cz = Mathf.FloorToInt((uz + half) / MapLoader.ChunkSize);
                var key = (cx, cz, matKey);

                if (!_chunks.TryGetValue(key, out ChunkRecord chunk))
                {
                    chunk = CreateChunkRecord(boxesRoot, cx, cz, matKey);
                    _chunks[key] = chunk;
                }

                int localIdx = chunk.BoxIndices.Count;
                chunk.BoxIndices.Add(i);
                _boxSlots[i] = new BoxSlot { Chunk = chunk, LocalIndex = localIdx };
            }
        }

        public byte GetBoxLevel(int boxIndex)
        {
            if (boxIndex < 0 || boxIndex >= _boxLevels.Length) return 0;
            return _boxLevels[boxIndex];
        }

        public bool TryGetChunkTriangleCount(int boxIndex, out int triangleIndexCount)
        {
            if (boxIndex >= 0 && boxIndex < _boxSlots.Length)
            {
                ChunkRecord chunk = _boxSlots[boxIndex].Chunk;
                if (chunk?.Mesh != null)
                {
                    triangleIndexCount = 0;
                    for (int s = 0; s < chunk.Mesh.subMeshCount; s++) triangleIndexCount += (int)chunk.Mesh.GetIndexCount(s);
                    return true;
                }
            }
            triangleIndexCount = 0;
            return false;
        }

        public bool TryGetAirdrop(string id, out AirdropCrateRefs crate)
        {
            if (string.IsNullOrEmpty(id))
            {
                crate = null;
                return false;
            }
            return _airdrops.TryGetValue(id, out crate);
        }

        public void ReconcileState(IslandState state)
        {
            _manualState = state;
            EnsureDeps();
            EnsureMapBound();

            if (state == null)
            {
                ClearAirdrops();
                return;
            }

            ReconcileBrokenBoxes(state);
            ReconcileAirdrops(state);
        }

        public void StepVisuals(IslandState state, float rawDt, double nowSec)
        {
            EnsureDeps();
            EnsureMapBound();

            float dt = Mathf.Min(rawDt > 0f ? rawDt : (1f / 60f), 0.05f);
            if (state != null)
            {
                ReconcileBrokenBoxes(state);
                if (state.airdrops != null && state.airdrops.Count != _airdrops.Count)
                {
                    ReconcileAirdrops(state);
                }
                StepAirdrops(state, dt, nowSec);
            }

            debrisPool?.Step(dt);
        }

        /// <summary>
        /// Đồng bộ state.airdrops từ Core AirdropSim (dùng cho mô phỏng cục bộ và EditMode test).
        /// </summary>
        public void SyncFromAirdropSim(AirdropSim sim, IslandState state)
        {
            if (sim == null || state == null) return;

            _removeBuffer.Clear();
            foreach (KeyValuePair<string, AirdropState> kv in state.airdrops)
            {
                if (!sim.Crates.ContainsKey(kv.Key))
                {
                    _removeBuffer.Add(kv.Key);
                }
            }
            for (int i = 0; i < _removeBuffer.Count; i++)
            {
                state.airdrops.Remove(_removeBuffer[i]);
            }

            foreach (KeyValuePair<string, Crate> kv in sim.Crates)
            {
                Crate src = kv.Value;
                if (!state.airdrops.TryGetValue(kv.Key, out AirdropState dst) || dst == null)
                {
                    dst = new AirdropState();
                    state.airdrops[kv.Key] = dst;
                }
                dst.x = src.X;
                dst.y = src.Y;
                dst.z = src.Z;
                dst.ground = src.Ground;
                dst.landed = src.Landed;
                dst.fallLeft = src.FallLeft;
                dst.smoke = src.Smoke;
            }

            ReconcileState(state);
        }

        public void HandleBoom(BoomMessage msg)
        {
            if (msg == null) return;
            EnsureDeps();
            bool big = msg.kind == BoomMessage.KindValues.Shell || msg.kind == BoomMessage.KindValues.Mine;
            debrisPool.SpawnBlast(msg.x, msg.y, msg.z, big, CurrentQuality());

            int dustN = msg.kind == BoomMessage.KindValues.Smoke ? 6 : (big ? 5 : 3);
            Color dustCol = msg.kind == BoomMessage.KindValues.Smoke
                ? new Color(0.84f, 0.84f, 0.82f, 0.72f)
                : new Color(0.45f, 0.40f, 0.34f, 0.55f);
            for (int i = 0; i < dustN; i++)
            {
                debrisPool.SpawnDust(
                    msg.x + (i - dustN * 0.5f) * 0.4,
                    msg.y + 0.3,
                    msg.z + ((i % 2) - 0.5f) * 0.4,
                    big ? 2.4f : 1.5f,
                    msg.kind == BoomMessage.KindValues.Smoke ? 4.5f : 2.0f,
                    0.55f,
                    dustCol);
            }
        }

        public void HandleCollapse(CollapseMessage msg)
        {
            if (msg == null) return;
            EnsureDeps();
            LastCollapse = msg;

            string quality = CurrentQuality();
            int puffs = quality == "low" ? 10 : 24;
            double rMax = Math.Max(2.0, msg.r * 1.1);
            double hMax = Math.Min(6.0, Math.Max(1.0, msg.h * 0.5));
            for (int k = 0; k < puffs; k++)
            {
                double a = (k / (double)puffs) * Math.PI * 2.0;
                double r = Math.Sqrt((k + 0.5) / puffs) * rMax;
                double py = msg.y + ((k % 5) / 5.0) * hMax;
                debrisPool.SpawnDust(
                    msg.x + Math.Cos(a) * r,
                    py,
                    msg.z + Math.Sin(a) * r,
                    3.0f + (k % 2),
                    5.0f + (k % 3),
                    0.6f,
                    new Color(0.73f, 0.68f, 0.61f, 0.30f));
            }
        }

        public void ClearAll()
        {
            ClearAirdrops();
            debrisPool?.ClearAll();
            _dirtyChunks.Clear();
            _primed = false;
        }

        private void ReconcileBrokenBoxes(IslandState state)
        {
            if (_boundMap == null || _boxLevels.Length == 0 || state.broken == null)
            {
                return;
            }

            Array.Clear(_seenBoxes, 0, _seenBoxes.Length);

            foreach (KeyValuePair<string, byte> kv in state.broken)
            {
                if (!int.TryParse(kv.Key, out int idx) || idx < 0 || idx >= _boxLevels.Length)
                {
                    continue;
                }
                _seenBoxes[idx] = true;
                ApplyBoxLevel(idx, kv.Value);
            }

            for (int i = 0; i < _boxLevels.Length; i++)
            {
                if (_boxLevels[i] != 0 && !_seenBoxes[i])
                {
                    ApplyBoxLevel(i, 0);
                }
            }

            FlushDirtyChunks();
            _primed = true;
        }

        private void ApplyBoxLevel(int idx, byte next)
        {
            byte prev = _boxLevels[idx];
            if (prev == next) return;
            _boxLevels[idx] = next;

            BoxPlacement box = _boundMap.Placements.boxes[idx];
            BoxCollider col = _boundMap.GetBoxCollider(idx);

            if (next == 255)
            {
                if (prev < 255) BrokenBoxCount++;
                if (col != null) col.enabled = false;
                _boundMap.SetPropVisible(idx, false);
                if (_boxIndex?.Dead != null && idx < _boxIndex.Dead.Length) _boxIndex.Dead[idx] = true;
                debrisPool?.ClearDamagedOverlay(idx);
                MarkChunkDirty(idx);

                if (_primed)
                {
                    bool collapse = string.Equals(box.part, "floor", StringComparison.OrdinalIgnoreCase)
                                 || string.Equals(box.part, "roof", StringComparison.OrdinalIgnoreCase);
                    debrisPool?.SpawnBoxBreak(box, CurrentQuality(), collapse);
                }
                return;
            }

            if (prev == 255)
            {
                BrokenBoxCount = Math.Max(0, BrokenBoxCount - 1);
                if (col != null) col.enabled = true;
                _boundMap.SetPropVisible(idx, true);
                if (_boxIndex?.Dead != null && idx < _boxIndex.Dead.Length) _boxIndex.Dead[idx] = false;
                MarkChunkDirty(idx);
            }

            debrisPool?.SetDamagedOverlay(idx, box, next);
        }

        private void MarkChunkDirty(int boxIndex)
        {
            ChunkRecord chunk = _boxSlots[boxIndex].Chunk;
            if (chunk == null || chunk.InDirtyList) return;
            chunk.InDirtyList = true;
            _dirtyChunks.Add(chunk);
        }

        private void FlushDirtyChunks()
        {
            if (_dirtyChunks.Count == 0) return;

            for (int c = 0; c < _dirtyChunks.Count; c++)
            {
                ChunkRecord chunk = _dirtyChunks[c];
                chunk.InDirtyList = false;
                if (chunk.Mesh == null || chunk.Renderer == null) continue;

                // Giữ tam giác của khối còn sống trong từng submesh (khối vỡ bị bỏ khỏi mọi submesh).
                bool any = false;
                for (int s = 0; s < chunk.SubTris.Length; s++)
                {
                    _scratchTris.Clear();
                    List<int> src = chunk.SubTris[s];
                    for (int t = 0; t < src.Count; t += 3)
                    {
                        int globalIdx = chunk.BoxIndices[src[t] / 24];
                        if (_boxLevels[globalIdx] == 255) continue;
                        _scratchTris.Add(src[t]);
                        _scratchTris.Add(src[t + 1]);
                        _scratchTris.Add(src[t + 2]);
                    }
                    if (_scratchTris.Count > 0) any = true;
                    chunk.Mesh.SetTriangles(_scratchTris, s, calculateBounds: true);
                }
                chunk.Renderer.enabled = any;
            }

            _dirtyChunks.Clear();
        }

        private static ChunkRecord CreateChunkRecord(Transform boxesRoot, int cx, int cz, string matKey)
        {
            var record = new ChunkRecord();
            if (boxesRoot != null)
            {
                Transform child = boxesRoot.Find($"Cell_{cx}_{cz}_{matKey}");
                if (child != null)
                {
                    record.Renderer = child.GetComponent<MeshRenderer>();
                    MeshFilter mf = child.GetComponent<MeshFilter>();
                    if (mf != null) record.Mesh = mf.sharedMesh;
                    if (record.Mesh != null)
                    {
                        record.SubTris = new List<int>[record.Mesh.subMeshCount];
                        for (int s = 0; s < record.SubTris.Length; s++)
                        {
                            record.SubTris[s] = new List<int>();
                            record.Mesh.GetTriangles(record.SubTris[s], s);
                        }
                    }
                }
            }
            return record;
        }

        private void ReconcileAirdrops(IslandState state)
        {
            if (state.airdrops == null) return;

            _removeBuffer.Clear();
            foreach (var kv in _airdrops)
            {
                if (!state.airdrops.TryGetValue(kv.Key, out AirdropState a) || a == null)
                {
                    _removeBuffer.Add(kv.Key);
                }
            }
            for (int i = 0; i < _removeBuffer.Count; i++)
            {
                string id = _removeBuffer[i];
                if (_airdrops.TryGetValue(id, out AirdropCrateRefs refs))
                {
                    _airdrops.Remove(id);
                    DestroyObj(refs.Root);
                }
            }

            foreach (KeyValuePair<string, AirdropState> kv in state.airdrops)
            {
                AirdropState a = kv.Value;
                if (a == null || _airdrops.ContainsKey(kv.Key)) continue;

                AirdropCrateRefs refs = _airdropBuilder.Build(kv.Key, _airdropsRoot);
                refs.LastServerY = a.y;
                refs.LocalY = a.y;
                refs.LocalFallLeft = a.fallLeft;
                refs.Root.transform.position = NetClient.WebToUnityPosition(a.x, a.y, a.z);
                if (a.landed)
                {
                    refs.ChuteOpen = 0f;
                    refs.WasLanded = true;
                }
                else
                {
                    refs.ChuteOpen = 1f;
                    refs.WasLanded = false;
                }
                ApplyAirdropVisualState(refs, a, 0f, 0.0);
                _airdrops[kv.Key] = refs;
            }
        }

        private void StepAirdrops(IslandState state, float dt, double nowSec)
        {
            if (state.airdrops == null) return;
            bool networked = netClient != null && netClient.IsConnected;

            foreach (var kv in _airdrops)
            {
                if (!state.airdrops.TryGetValue(kv.Key, out AirdropState a) || a == null) continue;
                AirdropCrateRefs refs = kv.Value;
                if (refs.Root == null) continue;

                if (a.y != refs.LastServerY)
                {
                    refs.LastServerY = a.y;
                    refs.LocalFallLeft = a.fallLeft;
                    double diff = Math.Abs(a.y - refs.LocalY);
                    if (!networked || diff > 8.0 || diff < 0.35)
                    {
                        refs.LocalY = a.y;
                    }
                    else
                    {
                        refs.LocalY += (a.y - refs.LocalY) * Math.Min(1.0, dt * 10.0);
                    }
                }
                else if (networked && !a.landed)
                {
                    refs.LocalFallLeft = Math.Max(0.0, refs.LocalFallLeft - dt);
                    double predicted = a.ground + Airdrop.Altitude(1.0 - refs.LocalFallLeft / Airdrop.Fall);
                    refs.LocalY += (predicted - refs.LocalY) * Math.Min(1.0, dt * 10.0);
                }
                else if (a.landed)
                {
                    refs.LocalY = a.ground;
                }

                refs.Root.transform.position = NetClient.WebToUnityPosition(a.x, refs.LocalY, a.z);
                ApplyAirdropVisualState(refs, a, dt, nowSec);
            }
        }

        private void ApplyAirdropVisualState(AirdropCrateRefs refs, AirdropState a, float dt, double nowSec)
        {
            if (!a.landed)
            {
                float t = (float)nowSec;
                refs.Root.transform.rotation = Quaternion.Euler(
                    Mathf.Sin(t * 0.9f + (float)a.x) * 3.5f,
                    refs.Root.transform.eulerAngles.y + dt * 8.6f,
                    Mathf.Cos(t * 0.7f + (float)a.z) * 3.5f);
            }
            else
            {
                refs.Root.transform.rotation = Quaternion.identity;
                refs.ChuteOpen = Mathf.Max(0f, refs.ChuteOpen - dt * 0.8f);
            }

            if (refs.ChuteGroup != null)
            {
                bool vis = refs.ChuteOpen > 0.01f;
                if (refs.ChuteGroup.gameObject.activeSelf != vis)
                {
                    refs.ChuteGroup.gameObject.SetActive(vis);
                }
                if (vis)
                {
                    float k = refs.ChuteOpen;
                    refs.ChuteGroup.localScale = new Vector3(1f + (1f - k) * 0.3f, Mathf.Max(0.05f, k), 1f + (1f - k) * 0.3f);
                    refs.ChuteGroup.localPosition = new Vector3((1f - k) * 2.5f, 1f + (AirdropModelBuilder.CanopyHeight - 1f) * k, 0f);
                }
            }

            if (refs.LinesGroup != null && refs.LinesGroup.activeSelf == a.landed)
            {
                refs.LinesGroup.SetActive(!a.landed);
            }

            if (refs.CrateCollider != null && refs.CrateCollider.enabled != a.landed)
            {
                refs.CrateCollider.enabled = a.landed;
            }

            if (refs.WasLanded != a.landed)
            {
                if (refs.WasLanded == null && a.landed)
                {
                    refs.ChuteOpen = 0f;
                }
                refs.WasLanded = a.landed;
            }

            if (a.landed && a.smoke > 0.0 && dt > 0f)
            {
                refs.SmokeAccum += dt;
                float rate = a.smoke > 10.0 ? 6f : 2f;
                float interval = 1f / rate;
                while (refs.SmokeAccum >= interval)
                {
                    refs.SmokeAccum -= interval;
                    debrisPool?.SpawnDust(
                        a.x,
                        a.ground + 1.1,
                        a.z,
                        0.95f,
                        8f,
                        2.5f,
                        new Color(0.88f, 0.16f, 0.13f, 0.72f));
                }
            }
        }

        private string CurrentQuality()
        {
            if (!string.IsNullOrEmpty(_qualityOverride)) return _qualityOverride;
            return DestructionUtils.QualityKey(GameSettings.Current.quality);
        }

        private void EnsureDeps()
        {
            if (debrisPool == null)
            {
                debrisPool = GetComponent<DebrisPool>();
                if (debrisPool == null) debrisPool = gameObject.AddComponent<DebrisPool>();
            }
            debrisPool.Prewarm();

            _airdropBuilder ??= new AirdropModelBuilder();
            if (_airdropsRoot == null)
            {
                Transform existing = transform.Find("Airdrops");
                if (existing != null)
                {
                    _airdropsRoot = existing;
                }
                else
                {
                    var go = new GameObject("Airdrops");
                    go.transform.SetParent(transform, false);
                    _airdropsRoot = go.transform;
                }
            }
        }

        private void EnsureMapBound()
        {
            if (roomMapLoader != null && roomMapLoader.CurrentMap != null && roomMapLoader.CurrentMap != _boundMap)
            {
                BindLoadedMap(roomMapLoader.CurrentMap);
            }
        }

        private void ClearAirdrops()
        {
            foreach (AirdropCrateRefs refs in _airdrops.Values)
            {
                DestroyObj(refs.Root);
            }
            _airdrops.Clear();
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

        private void BindRoom(Room<IslandState> room)
        {
            if (_boundRoom == room) return;
            UnbindRoom();
            _boundRoom = room;
            if (room == null) return;

            _offCollapse = room.OnMessage<CollapseMessage>(ServerMessageNames.Collapse, HandleCollapse);
            if (room.State != null)
            {
                ReconcileState(room.State);
            }
        }

        private void UnbindRoom()
        {
            _offCollapse?.Invoke();
            _offCollapse = null;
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
