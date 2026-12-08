using System;
using System.Collections.Generic;
using Colyseus;
using TenTides.Core.Air;
using TenTides.Core.Destruction;
using TenTides.Core.Protocol;
using TenTides.Net;
using TenTides.Net.Schema;
using UnityEngine;

namespace TenTides.DestructionView
{
    /// <summary>
    /// Hiển thị chi viện chiến thuật trong cảnh 3D (khớp apps/client/src/game/battle/StreakWorld.tsx):
    /// - UAV trinh sát (trap defId == "uav"): máy bay không người lái bay vòng ở độ cao UavSpec.Height, bán kính UavSpec.Orbit, đèn đỏ nháy.
    /// - Mưa pháo kích (trap defId == "artillery"): pháo sáng đỏ + cột khói đỏ đánh dấu.
    /// - Tên lửa TOW (projectile itemId == "tow"): thân ô liu + lửa đuôi + vệt khói xám.
    /// </summary>
    public sealed class StreakWorld : MonoBehaviour
    {
        private sealed class UavEntry
        {
            public GameObject Root;
            public GameObject BlinkLight;
            public float Phase;
        }

        private sealed class ArtilleryMarkerEntry
        {
            public GameObject Root;
            public float SmokeAccum;
        }

        private sealed class TowEntry
        {
            public GameObject Root;
            public double AnimX, AnimY, AnimZ;
            public bool Initialized;
            public float SmokeAccum;
        }

        [Header("References")]
        [SerializeField] private NetClient netClient;
        [SerializeField] private DebrisPool debrisPool;

        private readonly Dictionary<string, UavEntry> _uavs = new Dictionary<string, UavEntry>(StringComparer.Ordinal);
        private readonly Dictionary<string, ArtilleryMarkerEntry> _artillery = new Dictionary<string, ArtilleryMarkerEntry>(StringComparer.Ordinal);
        private readonly Dictionary<string, TowEntry> _tows = new Dictionary<string, TowEntry>(StringComparer.Ordinal);
        private readonly List<string> _removeBuffer = new List<string>();
        private readonly List<UnityEngine.Object> _ownedAssets = new List<UnityEngine.Object>();

        private Mesh _cylMesh;
        private Mesh _boxMesh;
        private Mesh _sphereMesh;
        private Material _uavGreyMat;
        private Material _blinkMat;
        private Material _flareMat;
        private Material _towBodyMat;
        private Material _towFlameMat;
        private bool _assetsReady;

        private Room<IslandState> _boundRoom;
        private IslandState _manualState;

        public int UavCount => _uavs.Count;
        public int ArtilleryMarkerCount => _artillery.Count;
        public int TowCount => _tows.Count;

        private void Awake()
        {
            if (netClient == null) netClient = FindFirstObjectByType<NetClient>();
            if (debrisPool == null) debrisPool = FindFirstObjectByType<DebrisPool>();
            EnsureAssets();
        }

        private void OnEnable()
        {
            EnsureAssets();
            if (netClient != null)
            {
                netClient.OnRoomReady += HandleRoomReady;
                netClient.OnRoomLeft += HandleRoomLeft;
                netClient.OnStateUpdated += HandleStateUpdated;
                if (netClient.Room != null) BindRoom(netClient.Room);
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

        private void Update()
        {
            IslandState state = _boundRoom?.State ?? _manualState;
            if (state != null)
            {
                StepVisuals(state, Time.deltaTime, Time.realtimeSinceStartupAsDouble);
            }
        }

        public void SetReferences(NetClient net, DebrisPool pool = null)
        {
            netClient = net;
            if (pool != null) debrisPool = pool;
            EnsureAssets();
        }

        public void ReconcileState(IslandState state)
        {
            _manualState = state;
            EnsureAssets();

            if (state == null)
            {
                ClearAll();
                return;
            }

            ReconcileTraps(state);
            ReconcileTows(state);
        }

        public void StepVisuals(IslandState state, float rawDt, double nowSec)
        {
            EnsureAssets();
            if (state != null)
            {
                ReconcileTraps(state);
                ReconcileTows(state);
            }
            else
            {
                return;
            }

            float dt = Mathf.Min(rawDt > 0f ? rawDt : (1f / 60f), 0.05f);

            // UAV orbit (StreakWorld.tsx: orbit radius UavSpec.Orbit, height UavSpec.Height)
            if (state.traps != null)
            {
                foreach (var kv in _uavs)
                {
                    if (!state.traps.TryGetValue(kv.Key, out TrapState t) || t == null) continue;
                    UavEntry u = kv.Value;
                    double a = nowSec * 0.12 + u.Phase;
                    double wx = t.x + Math.Cos(a) * UavSpec.Orbit;
                    double wz = t.z + Math.Sin(a) * UavSpec.Orbit;
                    u.Root.transform.position = NetClient.WebToUnityPosition(wx, UavSpec.Height, wz);
                    u.Root.transform.rotation = Quaternion.Euler(0f, (float)(a * Mathf.Rad2Deg), 0f) * Quaternion.Euler(0f, 0f, -0.18f * Mathf.Rad2Deg);
                    if (u.BlinkLight != null)
                    {
                        bool on = (nowSec % 1.0) < 0.15;
                        if (u.BlinkLight.activeSelf != on) u.BlinkLight.SetActive(on);
                    }
                }

                foreach (var kv in _artillery)
                {
                    if (!state.traps.TryGetValue(kv.Key, out TrapState t) || t == null) continue;
                    ArtilleryMarkerEntry m = kv.Value;
                    m.Root.transform.position = NetClient.WebToUnityPosition(t.x, t.y, t.z);
                    if (debrisPool != null && dt > 0f)
                    {
                        m.SmokeAccum += dt;
                        const float interval = 1f / 7f;
                        while (m.SmokeAccum >= interval)
                        {
                            m.SmokeAccum -= interval;
                            debrisPool.SpawnDust(t.x, t.y + 0.3, t.z, 1.1f, 6f, 3f, new Color(0.92f, 0.14f, 0.10f, 0.8f));
                        }
                    }
                }
            }

            if (state.projectiles != null)
            {
                foreach (var kv in _tows)
                {
                    if (!state.projectiles.TryGetValue(kv.Key, out ProjectileState p) || p == null) continue;
                    TowEntry te = kv.Value;
                    if (!te.Initialized)
                    {
                        te.Initialized = true;
                        te.AnimX = p.x;
                        te.AnimY = p.y;
                        te.AnimZ = p.z;
                        te.Root.transform.position = NetClient.WebToUnityPosition(p.x, p.y, p.z);
                        continue;
                    }

                    Vector3 target = NetClient.WebToUnityPosition(p.x, p.y, p.z);
                    Vector3 cur = te.Root.transform.position;
                    Vector3 delta = target - cur;
                    if (delta.sqrMagnitude > 1e-4f)
                    {
                        te.Root.transform.rotation = Quaternion.LookRotation(delta.normalized, Vector3.up);
                    }
                    te.Root.transform.position = Vector3.Lerp(cur, target, Mathf.Min(1f, dt * 16f));

                    if (debrisPool != null && dt > 0f)
                    {
                        te.SmokeAccum += dt;
                        const float interval = 1f / 24f;
                        while (te.SmokeAccum >= interval)
                        {
                            te.SmokeAccum -= interval;
                            Vector3 wp = te.Root.transform.position;
                            debrisPool.SpawnDust(-wp.x, wp.y, wp.z, 0.35f, 1.8f, 0.25f, new Color(0.75f, 0.75f, 0.75f, 0.5f));
                        }
                    }
                }
            }
        }

        public bool TryGetUavRoot(string key, out GameObject root)
        {
            if (!string.IsNullOrEmpty(key) && _uavs.TryGetValue(key, out UavEntry entry))
            {
                root = entry.Root;
                return true;
            }
            root = null;
            return false;
        }

        public bool TryGetArtilleryMarkerRoot(string key, out GameObject root)
        {
            if (!string.IsNullOrEmpty(key) && _artillery.TryGetValue(key, out ArtilleryMarkerEntry entry))
            {
                root = entry.Root;
                return true;
            }
            root = null;
            return false;
        }

        public bool TryGetTowRoot(string key, out GameObject root)
        {
            if (!string.IsNullOrEmpty(key) && _tows.TryGetValue(key, out TowEntry entry))
            {
                root = entry.Root;
                return true;
            }
            root = null;
            return false;
        }

        public void ClearAll()
        {
            foreach (UavEntry u in _uavs.Values) DestroyObj(u.Root);
            _uavs.Clear();
            foreach (ArtilleryMarkerEntry m in _artillery.Values) DestroyObj(m.Root);
            _artillery.Clear();
            foreach (TowEntry t in _tows.Values) DestroyObj(t.Root);
            _tows.Clear();
        }

        private void ReconcileTraps(IslandState state)
        {
            if (state.traps == null) return;

            _removeBuffer.Clear();
            foreach (var kv in _uavs)
            {
                if (!state.traps.TryGetValue(kv.Key, out TrapState t) || t == null || t.defId != "uav")
                {
                    _removeBuffer.Add(kv.Key);
                }
            }
            for (int i = 0; i < _removeBuffer.Count; i++)
            {
                DestroyObj(_uavs[_removeBuffer[i]].Root);
                _uavs.Remove(_removeBuffer[i]);
            }

            _removeBuffer.Clear();
            foreach (var kv in _artillery)
            {
                if (!state.traps.TryGetValue(kv.Key, out TrapState t) || t == null || t.defId != "artillery")
                {
                    _removeBuffer.Add(kv.Key);
                }
            }
            for (int i = 0; i < _removeBuffer.Count; i++)
            {
                DestroyObj(_artillery[_removeBuffer[i]].Root);
                _artillery.Remove(_removeBuffer[i]);
            }

            foreach (KeyValuePair<string, TrapState> kv in state.traps)
            {
                TrapState t = kv.Value;
                if (t == null) continue;
                if (t.defId == "uav" && !_uavs.ContainsKey(kv.Key))
                {
                    _uavs[kv.Key] = BuildUav(kv.Key, _uavs.Count * 1.3f);
                }
                else if (t.defId == "artillery" && !_artillery.ContainsKey(kv.Key))
                {
                    _artillery[kv.Key] = BuildArtilleryMarker(kv.Key, t);
                }
            }
        }

        private void ReconcileTows(IslandState state)
        {
            if (state.projectiles == null) return;

            _removeBuffer.Clear();
            foreach (var kv in _tows)
            {
                if (!state.projectiles.TryGetValue(kv.Key, out ProjectileState p) || p == null || p.itemId != "tow")
                {
                    _removeBuffer.Add(kv.Key);
                }
            }
            for (int i = 0; i < _removeBuffer.Count; i++)
            {
                DestroyObj(_tows[_removeBuffer[i]].Root);
                _tows.Remove(_removeBuffer[i]);
            }

            foreach (KeyValuePair<string, ProjectileState> kv in state.projectiles)
            {
                ProjectileState p = kv.Value;
                if (p == null || p.itemId != "tow" || _tows.ContainsKey(kv.Key)) continue;
                _tows[kv.Key] = BuildTow(kv.Key, p);
            }
        }

        private UavEntry BuildUav(string id, float phase)
        {
            var root = new GameObject($"Streak_UAV_{id}");
            root.transform.SetParent(transform, false);

            AddPart("Fuselage", root.transform, Vector3.zero, new Vector3(0.55f, 2.5f, 0.55f), Quaternion.Euler(90f, 0f, 0f), _cylMesh, _uavGreyMat);
            AddPart("MainWing", root.transform, new Vector3(0f, 0.15f, 0.2f), new Vector3(9f, 0.1f, 0.9f), Quaternion.identity, _boxMesh, _uavGreyMat);
            AddPart("TailPlane", root.transform, new Vector3(0f, 0.1f, -2.3f), new Vector3(2.6f, 0.08f, 0.5f), Quaternion.identity, _boxMesh, _uavGreyMat);
            AddPart("TailFin", root.transform, new Vector3(0f, 0.5f, -2.3f), new Vector3(0.08f, 1.0f, 0.5f), Quaternion.identity, _boxMesh, _uavGreyMat);
            GameObject blink = AddPart("Beacon", root.transform, new Vector3(0f, -0.4f, 0f), new Vector3(0.32f, 0.32f, 0.32f), Quaternion.identity, _sphereMesh, _blinkMat);

            return new UavEntry { Root = root, BlinkLight = blink, Phase = phase };
        }

        private ArtilleryMarkerEntry BuildArtilleryMarker(string id, TrapState t)
        {
            var root = new GameObject($"Streak_Artillery_{id}");
            root.transform.SetParent(transform, false);
            root.transform.position = NetClient.WebToUnityPosition(t.x, t.y, t.z);
            AddPart("Flare", root.transform, new Vector3(0f, 0.18f, 0f), new Vector3(0.12f, 0.175f, 0.12f), Quaternion.identity, _cylMesh, _flareMat);
            return new ArtilleryMarkerEntry { Root = root };
        }

        private TowEntry BuildTow(string id, ProjectileState p)
        {
            var root = new GameObject($"Streak_TOW_{id}");
            root.transform.SetParent(transform, false);
            root.transform.position = NetClient.WebToUnityPosition(p.x, p.y, p.z);
            AddPart("Body", root.transform, Vector3.zero, new Vector3(0.15f, 0.55f, 0.15f), Quaternion.Euler(90f, 0f, 0f), _cylMesh, _towBodyMat);
            AddPart("Flame", root.transform, new Vector3(0f, 0f, -0.6f), new Vector3(0.28f, 0.28f, 0.28f), Quaternion.identity, _sphereMesh, _towFlameMat);
            return new TowEntry { Root = root, AnimX = p.x, AnimY = p.y, AnimZ = p.z, Initialized = true };
        }

        private static GameObject AddPart(string name, Transform parent, Vector3 pos, Vector3 scale, Quaternion rot, Mesh mesh, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            go.transform.localScale = scale;
            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }

        private void EnsureAssets()
        {
            if (_assetsReady) return;
            _assetsReady = true;

            _cylMesh = CopyPrimitiveMesh(PrimitiveType.Cylinder, "StreakCyl");
            _boxMesh = CopyPrimitiveMesh(PrimitiveType.Cube, "StreakBox");
            _sphereMesh = CopyPrimitiveMesh(PrimitiveType.Sphere, "StreakSphere");
            _ownedAssets.Add(_cylMesh);
            _ownedAssets.Add(_boxMesh);
            _ownedAssets.Add(_sphereMesh);

            _uavGreyMat = DestructionUtils.CreateUrpMaterial(new Color(0.302f, 0.333f, 0.361f, 1f), 0.4f, 0.3f);
            _blinkMat = DestructionUtils.CreateUrpMaterial(new Color(1f, 0.165f, 0.102f, 1f), 0f, 0f);
            _blinkMat.EnableKeyword("_EMISSION");
            _blinkMat.SetColor("_EmissionColor", new Color(2f, 0.3f, 0.2f, 1f));

            _flareMat = DestructionUtils.CreateUrpMaterial(new Color(1f, 0.23f, 0.13f, 1f), 0f, 0f);
            _flareMat.EnableKeyword("_EMISSION");
            _flareMat.SetColor("_EmissionColor", new Color(2f, 0.4f, 0.2f, 1f));

            _towBodyMat = DestructionUtils.CreateUrpMaterial(new Color(0.365f, 0.400f, 0.314f, 1f), 0.4f, 0.4f);
            _towFlameMat = DestructionUtils.CreateUrpMaterial(new Color(1f, 0.702f, 0.278f, 1f), 0f, 0f);
            _towFlameMat.EnableKeyword("_EMISSION");
            _towFlameMat.SetColor("_EmissionColor", new Color(2f, 1.1f, 0.3f, 1f));

            _ownedAssets.Add(_uavGreyMat);
            _ownedAssets.Add(_blinkMat);
            _ownedAssets.Add(_flareMat);
            _ownedAssets.Add(_towBodyMat);
            _ownedAssets.Add(_towFlameMat);
        }

        private static Mesh CopyPrimitiveMesh(PrimitiveType type, string name)
        {
            var tmp = GameObject.CreatePrimitive(type);
            Mesh copy = Instantiate(tmp.GetComponent<MeshFilter>().sharedMesh);
            copy.name = name;
            DestroyImmediate(tmp);
            return copy;
        }

        private void HandleRoomReady(Room<IslandState> room) => BindRoom(room);

        private void HandleRoomLeft(int code)
        {
            UnbindRoom();
            ClearAll();
        }

        private void HandleStateUpdated(IslandState state, bool isFirstState) => ReconcileState(state);

        private void BindRoom(Room<IslandState> room)
        {
            if (_boundRoom == room) return;
            UnbindRoom();
            _boundRoom = room;
            if (room?.State != null) ReconcileState(room.State);
        }

        private void UnbindRoom()
        {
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
