using System;
using System.Collections.Generic;
using TenTides.Audio.Ambience;
using TenTides.Core;
using TenTides.Core.Audio;
using TenTides.Map;
using TenTides.Net;
using TenTides.Net.Schema;
using UnityEngine;

namespace TenTides.Audio
{
    /// <summary>
    /// Phần "thế giới" của AudioDirector (B-AUD-10, B-AUD-11, A12):
    /// - thay probe che khuất bằng BudgetedOcclusionProbe (vật liệu theo hộp bản đồ, 3 tia, ≤ 16 tia/khung);
    /// - gắn AmbienceController và cấp đầu vào mỗi khung: giờ/thời tiết (AtmosphereController, chỉ đọc), trong nhà/hầm
    ///   (môi trường của AudioEngine), rừng/phố/đỉnh đồi (AcousticGrid K6, lưới 6 m), mép nước (ShoreField), xác xe cháy;
    /// - khi nạp bản đồ: hồ sơ nền theo mapId, bảng vật liệu, lưới mép nước, bản đồ âm học.
    /// Gọi từ AudioDirector.cs qua WorldAwake / WorldOnEnable / WorldOnDisable / WorldLateUpdate.
    /// </summary>
    public sealed partial class AudioDirector
    {
        /// <summary>Số tia một lần dò ô môi trường AcousticGrid (8 hướng + mái).</summary>
        private const int AcousticProbeRays = Acoustics.ProbeDirs + 1;
        private const float AcousticQueryInterval = 0.5f;
        private const float WreckScanInterval = 0.5f;
        private const float WreckHearing = 40f;

        private BudgetedOcclusionProbe _occlusion;
        private AmbienceController _ambience;
        private readonly AcousticGrid _acousticGrid = new AcousticGrid();
        private AcousticMap _acousticMap;
        private ShoreField _shore;
        private LoadedMap _worldMap;
        private float _indoorSmooth;
        private float _forestSmooth;
        private float _urbanSmooth;
        private float _hillSmooth;
        private Acoustic _acousticKind = Acoustic.Open;
        private double _nextAcousticQuery;
        private long _lastAcousticCell = long.MinValue;
        private double _lastAcousticAt = -1e9;
        private float _nextWreckScan;
        private readonly RaycastHit[] _acousticHits = new RaycastHit[8];

        /// <summary>Probe che khuất đang dùng (null trước WorldAwake).</summary>
        public BudgetedOcclusionProbe OcclusionProbe => _occlusion;
        public AmbienceController Ambience => _ambience;
        /// <summary>Môi trường âm học quanh người nghe theo lưới K6.</summary>
        public Acoustic ListenerAcoustic => _acousticKind;

        private void WorldAwake()
        {
            if (audioEngine == null)
            {
                return;
            }

            _occlusion = new BudgetedOcclusionProbe(_probe ?? new PhysicsAudioWorldProbe(playerMotor != null ? playerMotor.transform : null));
            audioEngine.SetWorldProbe(_occlusion);

            _ambience = GetComponent<AmbienceController>();
            if (_ambience == null)
            {
                var go = new GameObject("Ambience");
                go.transform.SetParent(transform, false);
                _ambience = go.AddComponent<AmbienceController>();
            }

            _ambience.Initialize(audioEngine);
        }

        private void WorldOnEnable()
        {
            if (roomMapLoader != null)
            {
                roomMapLoader.MapLoaded += WorldBindMap;
                if (roomMapLoader.CurrentMap != null && roomMapLoader.CurrentMap != _worldMap)
                {
                    WorldBindMap(roomMapLoader.CurrentMap);
                }
            }
        }

        private void WorldOnDisable()
        {
            if (roomMapLoader != null)
            {
                roomMapLoader.MapLoaded -= WorldBindMap;
            }
        }

        /// <summary>Gắn bản đồ mới: hồ sơ nền, vật liệu che khuất, lưới mép nước, bản đồ âm học.</summary>
        private void WorldBindMap(LoadedMap map)
        {
            _worldMap = map;
            _shore = null;
            _acousticMap = null;
            _lastAcousticCell = long.MinValue;
            if (_occlusion != null)
            {
                _occlusion.ClearCache();
                _occlusion.MaterialOf = null;
            }

            if (map == null)
            {
                _acousticGrid.SetMap(null);
                return;
            }

            string mapId = map.MapId ?? map.Meta?.mapId;
            _ambience?.SetProfile(AmbienceProfiles.For(mapId, map.Meta?.biome));
            BoxPlacement[] boxes = map.Placements?.boxes;
            if (_occlusion != null && boxes != null)
            {
                _occlusion.MaterialOf = col => map.TryGetBoxIndex(col, out int i) && i >= 0 && i < boxes.Length ? boxes[i].mat : null;
            }

            Terrain terrain = map.Terrain;
            float sea = map.Meta != null ? map.Meta.seaLevel : 0f;
            if (terrain != null && terrain.terrainData != null)
            {
                Vector3 tp = terrain.transform.position;
                Vector3 size = terrain.terrainData.size;
                Func<float, float, float> height = (x, z) => terrain.SampleHeight(new Vector3(x, 0f, z)) + tp.y;
                _shore = ShoreField.Build(height, sea, tp.x, tp.z, size.x, size.z);

                CollectTrees(map, out double[] tx, out double[] tz);
                _acousticMap = new AcousticMap
                {
                    HeightAt = (x, z) => height((float)x, (float)z),
                    Raycast = AcousticRaycast,
                    TreeX = tx,
                    TreeZ = tz,
                };
            }

            AcousticMap captured = _acousticMap;
            _acousticGrid.SetMap(captured != null ? () => captured : (Func<AcousticMap>)null);
        }

        /// <summary>Vị trí thân cây (Unity) từ collider MapVegetation dựng dưới "TreeColliders".</summary>
        private static void CollectTrees(LoadedMap map, out double[] xs, out double[] zs)
        {
            var lx = new List<double>();
            var lz = new List<double>();
            if (map.Root != null)
            {
                foreach (CapsuleCollider cap in map.Root.GetComponentsInChildren<CapsuleCollider>(true))
                {
                    Transform p = cap.transform.parent;
                    if (p == null || p.name != "TreeColliders") continue;
                    Vector3 c = cap.transform.position;
                    lx.Add(c.x);
                    lz.Add(c.z);
                }
            }

            xs = lx.ToArray();
            zs = lz.ToArray();
        }

        /// <summary>Tia dò khối (như raycastBoxes của web: chỉ hộp World, bỏ địa hình và thân cây).</summary>
        private double AcousticRaycast(V3 o, V3 d, double max)
        {
            int world = _probe != null ? _probe.WorldLayer : LayerMask.NameToLayer("World");
            if (world < 0) return double.PositiveInfinity;
            var origin = new Vector3((float)o.X, (float)o.Y, (float)o.Z);
            var dir = new Vector3((float)d.X, (float)d.Y, (float)d.Z);
            int n = Physics.RaycastNonAlloc(origin, dir, _acousticHits, (float)max, 1 << world, QueryTriggerInteraction.Ignore);
            double best = double.PositiveInfinity;
            for (int i = 0; i < n; i++)
            {
                RaycastHit h = _acousticHits[i];
                if (h.collider is CapsuleCollider || h.distance < 0.05f) continue;
                if (_probe != null && !_probe.IsWorldBlocker(h.collider)) continue;
                if (h.distance < best) best = h.distance;
            }

            return best;
        }

        private void WorldLateUpdate()
        {
            if (_ambience == null || !_ambience.IsInitialized || audioEngine == null)
            {
                return;
            }

            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            if (_occlusion != null)
            {
                // Không vượt ngân sách của engine (AudioSpatialConfig.maxRaycastsPerFrame), trần 16 tia (B-AUD-11).
                _occlusion.MaxRaysPerFrame = Mathf.Min(BudgetedOcclusionProbe.DefaultMaxRaysPerFrame, audioEngine.MaxRaycastsPerFrame);
            }

            Vector3 listener = audioEngine.ListenerPosition;
            double now = Time.realtimeSinceStartupAsDouble;
            UpdateAcoustic(listener, now, dt);
            UpdateWreckFire(listener, dt);

            var s = new AmbienceInputs
            {
                Time = (float)now,
                Clock = 0.35f,
                Day = 1f,
                Inland = _shore != null ? _shore.Inland(listener.x, listener.z) : 1000f,
                Underwater = audioEngine.IsUnderwater,
                Forest = _forestSmooth,
                Urban = _urbanSmooth,
                Hilltop = _hillSmooth,
                Bunker = audioEngine.CurrentEnvironment == AcousticEnvironment.Tunnel,
            };

            if (atmosphereController != null)
            {
                var snap = atmosphereController.Current;
                var w = atmosphereController.Levels;
                s.Clock = (float)atmosphereController.Clock;
                s.Night = snap.Night;
                s.Dusk = snap.Dusk;
                s.Day = snap.Day;
                s.Rain = w.Rain;
                s.Storm = w.Storm;
                s.Snow = w.Snow;
                s.Dust = w.Dust;
            }

            float sea = _worldMap != null && _worldMap.Meta != null ? _worldMap.Meta.seaLevel : 0f;
            s.Altitude = listener.y - sea;

            bool indoorNow = audioEngine.CurrentEnvironment == AcousticEnvironment.Indoor
                || audioEngine.CurrentEnvironment == AcousticEnvironment.Tunnel
                || _acousticKind == Acoustic.Indoor;
            _indoorSmooth = Approach(_indoorSmooth, indoorNow ? 1f : 0f, dt, 0.35f);
            s.Indoor = _indoorSmooth;
            TenTides.RainGlass.RainGlassInputs.Indoor = _indoorSmooth;
            TenTides.RainGlass.RainGlassInputs.Underwater = audioEngine.IsUnderwater;

            IslandState st = netClient != null && netClient.Room != null ? netClient.Room.State : null;
            if (st != null)
            {
                s.Battle = st.mode == "battle";
                s.Waiting = st.phase != "battle";
            }

            if (_ambience.FirePosition.HasValue)
            {
                float d = Vector3.Distance(_ambience.FirePosition.Value, listener);
                float near = Mathf.Clamp01(1f - d / WreckHearing);
                s.FireNear = near * near;
            }

            _ambience.Tick(dt, s, listener);
        }

        /// <summary>Hỏi lưới K6 khi sang ô 6 m mới hoặc ô cũ quá 15 s; chỉ khi ngân sách tia còn đủ cho một lần dò.</summary>
        private void UpdateAcoustic(Vector3 listener, double now, float dt)
        {
            if (_acousticMap != null && now >= _nextAcousticQuery)
            {
                long cell = ((long)Mathf.Floor(listener.x / (float)AcousticGrid.Cell) << 32)
                    ^ ((long)Mathf.Floor(listener.z / (float)AcousticGrid.Cell) << 8)
                    ^ (long)Mathf.Floor(listener.y / (float)AcousticGrid.Floor);
                bool stale = cell != _lastAcousticCell || now - _lastAcousticAt >= AcousticGrid.Ttl;
                if (!stale || _occlusion == null || _occlusion.TryConsume(AcousticProbeRays))
                {
                    AcousticCell c = _acousticGrid.At(listener.x, listener.y, listener.z, now);
                    if (c != null) _acousticKind = c.Kind;
                    if (stale)
                    {
                        _lastAcousticCell = cell;
                        _lastAcousticAt = now;
                    }

                    _nextAcousticQuery = now + AcousticQueryInterval;
                }
            }

            _forestSmooth = Approach(_forestSmooth, _acousticKind == Acoustic.Forest ? 1f : 0f, dt, 1.5f);
            _urbanSmooth = Approach(_urbanSmooth, _acousticKind == Acoustic.Urban ? 1f : 0f, dt, 1.5f);
            _hillSmooth = Approach(_hillSmooth, _acousticKind == Acoustic.Hilltop ? 1f : 0f, dt, 1.5f);
        }

        /// <summary>Xác xe gần nhất đang cháy (hp ≤ 0, như VehicleWorld) trong 40 m làm nguồn lửa định vị.</summary>
        private void UpdateWreckFire(Vector3 listener, float dt)
        {
            _nextWreckScan -= dt;
            if (_nextWreckScan > 0f)
            {
                return;
            }

            _nextWreckScan = WreckScanInterval;
            IslandState st = netClient != null && netClient.Room != null ? netClient.Room.State : null;
            Vector3? best = null;
            float bestD = WreckHearing;
            if (st?.vehicles != null)
            {
                foreach (KeyValuePair<string, VehicleState> kv in st.vehicles)
                {
                    VehicleState v = kv.Value;
                    if (v == null || v.hp > 0) continue;
                    Vector3 p = NetClient.WebToUnityPosition(v.x, v.y + 1.2, v.z);
                    float d = Vector3.Distance(p, listener);
                    if (d < bestD)
                    {
                        bestD = d;
                        best = p;
                    }
                }
            }

            _ambience.FirePosition = best;
        }

        private static float Approach(float current, float target, float dt, float tau)
        {
            float a = dt > 0f ? 1f - Mathf.Exp(-dt / Mathf.Max(0.01f, tau)) : 1f;
            return Mathf.Lerp(current, target, a);
        }
    }
}
