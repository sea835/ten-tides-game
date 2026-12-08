using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;
using UnityEngine.Jobs;
using UnityEngine.Rendering;

namespace TenTides.Bench
{
    /// <summary>
    /// Simulates N soldiers walking/running across the Terrain with procedural sin-based skeletal animation
    /// driven from a single Update loop and TransformAccessArray parallel job.
    /// </summary>
    public class CrowdSim : MonoBehaviour
    {
        private const int TransformsPerSoldier = 15;
        private const float MapBoundMargin = 20f;
        private const float MinWalkableHeight = 0.25f;

        [Header("Assets & Scene")]
        [SerializeField] private GameObject soldierPrefab;
        [SerializeField] private Material blueSuitMaterial;
        [SerializeField] private Material redSuitMaterial;
        [SerializeField] private int suitMaterialIndex = 4;
        [SerializeField] private TextAsset placementsJson;
        [SerializeField] private Terrain terrain;

        [Header("Simulation")]
        [SerializeField] private int soldierCount = 100;
        [SerializeField] private float shadowDisableDistance = 60f;
        [SerializeField] private float shadowHysteresis = 6f;
        [SerializeField] private float walkSpeed = 2.6f;
        [SerializeField] private float runSpeed = 4.6f;
        [SerializeField] private uint randomSeed = 12345u;

        [Serializable]
        private class FlagDto
        {
            public string id;
            public string name;
            public float x;
            public float y;
            public float z;
            public float r;
        }

        [Serializable]
        private class BaseDto
        {
            public float x;
            public float y;
            public float z;
            public float face;
        }

        [Serializable]
        private class BasesDto
        {
            public BaseDto blue;
            public BaseDto red;
        }

        [Serializable]
        private class SpawnZoneDto
        {
            public string kind;
            public string side;
            public string flag;
            public float x;
            public float z;
            public float r0;
            public float r1;
        }

        [Serializable]
        private class PlacementsDto
        {
            public FlagDto[] flags;
            public BasesDto bases;
            public SpawnZoneDto[] spawnZones;
        }

        private struct ZonePoint
        {
            public Vector3 Center;
            public float InnerRadius;
            public float OuterRadius;
        }

        private struct SoldierState
        {
            public Vector3 Position;
            public Vector3 Target;
            public float Speed;
            public float RunBlend;
            public float Yaw;
            public float Phase;
            public bool IsCenterCluster;
            public bool ShadowsEnabled;
            public SkinnedMeshRenderer Smr;
        }

        private struct SoldierAnimData
        {
            public Vector3 Position;
            public float Yaw;
            public float Phase;
            public float RunBlend;
        }

        private struct AnimateSoldiersJob : IJobParallelForTransform
        {
            [ReadOnly] public NativeArray<SoldierAnimData> AnimData;

            public void Execute(int index, TransformAccess transform)
            {
                int soldierIdx = index / TransformsPerSoldier;
                int slot = index - soldierIdx * TransformsPerSoldier;
                SoldierAnimData d = AnimData[soldierIdx];

                float s = Mathf.Sin(d.Phase);
                float c = Mathf.Cos(d.Phase);
                float thighAmp = Mathf.Lerp(28f, 44f, d.RunBlend);
                float kneeAmp = Mathf.Lerp(34f, 52f, d.RunBlend);
                float armAmp = Mathf.Lerp(24f, 40f, d.RunBlend);

                switch (slot)
                {
                    case 0: // root
                        transform.position = d.Position;
                        transform.rotation = Quaternion.Euler(0f, d.Yaw, 0f);
                        break;
                    case 1: // body
                        transform.localPosition = new Vector3(0f, Mathf.Abs(s) * Mathf.Lerp(0.025f, 0.055f, d.RunBlend), 0f);
                        break;
                    case 2: // hips
                        transform.localRotation = Quaternion.Euler(0f, 4f * s, 2.5f * c);
                        break;
                    case 3: // thigh_L
                        transform.localRotation = Quaternion.Euler(-thighAmp * s, 0f, 0f);
                        break;
                    case 4: // shin_L
                        transform.localRotation = Quaternion.Euler(8f + Mathf.Max(0f, c) * kneeAmp, 0f, 0f);
                        break;
                    case 5: // foot_L
                        transform.localRotation = Quaternion.Euler(-0.3f * Mathf.Max(0f, c) * kneeAmp, 0f, 0f);
                        break;
                    case 6: // thigh_R
                        transform.localRotation = Quaternion.Euler(thighAmp * s, 0f, 0f);
                        break;
                    case 7: // shin_R
                        transform.localRotation = Quaternion.Euler(8f + Mathf.Max(0f, -c) * kneeAmp, 0f, 0f);
                        break;
                    case 8: // foot_R
                        transform.localRotation = Quaternion.Euler(-0.3f * Mathf.Max(0f, -c) * kneeAmp, 0f, 0f);
                        break;
                    case 9: // torso
                        transform.localRotation = Quaternion.Euler(Mathf.Lerp(4f, 12f, d.RunBlend), -6f * s, 0f);
                        break;
                    case 10: // head
                        transform.localRotation = Quaternion.Euler(-Mathf.Lerp(2f, 8f, d.RunBlend), 5f * s, 0f);
                        break;
                    case 11: // upper_L
                        transform.localRotation = Quaternion.Euler(armAmp * s, 0f, -7f);
                        break;
                    case 12: // fore_L
                        transform.localRotation = Quaternion.Euler(-20f - Mathf.Max(0f, s) * 24f, 0f, 0f);
                        break;
                    case 13: // upper_R
                        transform.localRotation = Quaternion.Euler(-armAmp * s, 0f, 7f);
                        break;
                    case 14: // fore_R
                        transform.localRotation = Quaternion.Euler(-20f - Mathf.Max(0f, -s) * 24f, 0f, 0f);
                        break;
                }
            }
        }

        private static readonly string[] BoneNames =
        {
            "body",
            "hips",
            "thigh_L",
            "shin_L",
            "foot_L",
            "thigh_R",
            "shin_R",
            "foot_R",
            "torso",
            "head",
            "upper_L",
            "fore_L",
            "upper_R",
            "fore_R",
        };

        private SoldierState[] _soldiers;
        private ZonePoint[] _zones;
        private ZonePoint _centerFlagZone;
        private NativeArray<SoldierAnimData> _animData;
        private TransformAccessArray _transformAccessArray;
        private float _terrainBaseY;
        private float _mapMinX, _mapMaxX, _mapMinZ, _mapMaxZ;
        private Camera _cachedCamera;
        private uint _rngState;
        private bool _initialized;

        public int SoldierCount => _soldiers != null ? _soldiers.Length : 0;
        public Vector3 CenterFlagWorldPosition => _centerFlagZone.Center;

        private void Start()
        {
            InitializeCrowd();
        }

        private void OnDestroy()
        {
            if (_transformAccessArray.isCreated)
            {
                _transformAccessArray.Dispose();
            }
            if (_animData.IsCreated)
            {
                _animData.Dispose();
            }
        }

        private void InitializeCrowd()
        {
            if (_initialized)
            {
                return;
            }

            if (soldierPrefab == null)
            {
                Debug.LogError("[CrowdSim] soldierPrefab is not assigned.");
                enabled = false;
                return;
            }

            if (terrain == null)
            {
                terrain = Terrain.activeTerrain != null
                    ? Terrain.activeTerrain
                    : FindFirstObjectByType<Terrain>();
            }

            if (terrain == null)
            {
                Debug.LogError("[CrowdSim] No Terrain found in scene.");
                enabled = false;
                return;
            }

            _rngState = randomSeed == 0 ? 1u : randomSeed;

            Vector3 tPos = terrain.transform.position;
            Vector3 tSize = terrain.terrainData.size;
            _terrainBaseY = tPos.y;
            _mapMinX = tPos.x + MapBoundMargin;
            _mapMaxX = tPos.x + tSize.x - MapBoundMargin;
            _mapMinZ = tPos.z + MapBoundMargin;
            _mapMaxZ = tPos.z + tSize.z - MapBoundMargin;

            ParseZones();

            int count = Mathf.Max(1, soldierCount);
            int half = count / 2;

            _soldiers = new SoldierState[count];
            _animData = new NativeArray<SoldierAnimData>(count, Allocator.Persistent);
            var transforms = new Transform[count * TransformsPerSoldier];
            var boneLookup = new Dictionary<string, Transform>(32);

            GameObject crowdRoot = new GameObject("CrowdSoldiers");
            crowdRoot.transform.SetParent(transform, false);

            Material[] blueMaterials = null;
            Material[] redMaterials = null;
            SkinnedMeshRenderer prefabSmr = soldierPrefab.GetComponentInChildren<SkinnedMeshRenderer>();
            if (prefabSmr != null && suitMaterialIndex >= 0 && suitMaterialIndex < prefabSmr.sharedMaterials.Length)
            {
                Material[] template = prefabSmr.sharedMaterials;
                if (blueSuitMaterial != null)
                {
                    blueMaterials = (Material[])template.Clone();
                    blueMaterials[suitMaterialIndex] = blueSuitMaterial;
                }
                if (redSuitMaterial != null)
                {
                    redMaterials = (Material[])template.Clone();
                    redMaterials[suitMaterialIndex] = redSuitMaterial;
                }
            }

            for (int i = 0; i < count; i++)
            {
                bool isRed = i >= half;
                bool isCenterCluster = (i % 3) == 0;

                Vector3 spawnPos = PickZonePoint(isCenterCluster ? _centerFlagZone : _zones[NextInt(0, _zones.Length)]);
                Vector3 targetPos = PickZonePoint(isCenterCluster ? _centerFlagZone : _zones[NextInt(0, _zones.Length)]);

                bool isRunner = (NextFloat() > 0.45f);
                float runBlend = isRunner ? 1f : 0f;
                float speed = Mathf.Lerp(walkSpeed, runSpeed, runBlend) * Mathf.Lerp(0.9f, 1.12f, NextFloat());

                Vector3 toTarget = targetPos - spawnPos;
                toTarget.y = 0f;
                float yaw = toTarget.sqrMagnitude > 0.001f
                    ? Mathf.Atan2(toTarget.x, toTarget.z) * Mathf.Rad2Deg
                    : NextFloat() * 360f;

                GameObject go = Instantiate(soldierPrefab, spawnPos, Quaternion.Euler(0f, yaw, 0f), crowdRoot.transform);
                go.name = isRed ? $"Soldier_Red_{i:D3}" : $"Soldier_Blue_{i:D3}";

                SkinnedMeshRenderer smr = go.GetComponentInChildren<SkinnedMeshRenderer>();
                if (smr != null)
                {
                    smr.updateWhenOffscreen = false;
                    smr.shadowCastingMode = ShadowCastingMode.On;

                    Material[] targetMaterials = isRed ? redMaterials : blueMaterials;
                    if (targetMaterials != null)
                    {
                        smr.sharedMaterials = targetMaterials;
                    }
                }

                boneLookup.Clear();
                CollectTransforms(go.transform, boneLookup);

                int baseIdx = i * TransformsPerSoldier;
                transforms[baseIdx] = go.transform;
                for (int b = 0; b < BoneNames.Length; b++)
                {
                    boneLookup.TryGetValue(BoneNames[b], out Transform boneTf);
                    transforms[baseIdx + 1 + b] = boneTf != null ? boneTf : go.transform;
                }

                _soldiers[i] = new SoldierState
                {
                    Position = spawnPos,
                    Target = targetPos,
                    Speed = speed,
                    RunBlend = runBlend,
                    Yaw = yaw,
                    Phase = NextFloat() * Mathf.PI * 2f,
                    IsCenterCluster = isCenterCluster,
                    ShadowsEnabled = true,
                    Smr = smr,
                };
            }

            _transformAccessArray = new TransformAccessArray(transforms);
            _initialized = true;
        }

        private void ParseZones()
        {
            var zoneList = new List<ZonePoint>(16);
            _centerFlagZone = new ZonePoint
            {
                Center = new Vector3(0f, SampleTerrainY(0f, 0f), 0f),
                InnerRadius = 3f,
                OuterRadius = 15f
            };

            if (placementsJson != null && !string.IsNullOrEmpty(placementsJson.text))
            {
                PlacementsDto dto = JsonUtility.FromJson<PlacementsDto>(placementsJson.text);
                if (dto != null)
                {
                    if (dto.spawnZones != null)
                    {
                        for (int i = 0; i < dto.spawnZones.Length; i++)
                        {
                            SpawnZoneDto sz = dto.spawnZones[i];
                            float ux = -sz.x;
                            float uz = sz.z;
                            float uy = SampleTerrainY(ux, uz);
                            var zp = new ZonePoint
                            {
                                Center = new Vector3(ux, uy, uz),
                                InnerRadius = Mathf.Max(1.5f, sz.r0),
                                OuterRadius = Mathf.Max(sz.r0 + 2f, sz.r1)
                            };
                            zoneList.Add(zp);
                        }
                    }

                    if (dto.flags != null)
                    {
                        float bestCenterDist = float.MaxValue;
                        for (int i = 0; i < dto.flags.Length; i++)
                        {
                            FlagDto f = dto.flags[i];
                            float ux = -f.x;
                            float uz = f.z;
                            float uy = SampleTerrainY(ux, uz);
                            var zp = new ZonePoint
                            {
                                Center = new Vector3(ux, uy, uz),
                                InnerRadius = 3f,
                                OuterRadius = Mathf.Max(10f, f.r)
                            };
                            zoneList.Add(zp);

                            // Pick the dry-land flag closest to map center so the dense cluster is on terrain, not river bed.
                            float d2 = ux * ux + uz * uz;
                            if (uy >= MinWalkableHeight && d2 < bestCenterDist)
                            {
                                bestCenterDist = d2;
                                _centerFlagZone = new ZonePoint
                                {
                                    Center = zp.Center,
                                    InnerRadius = 2.5f,
                                    OuterRadius = 15f
                                };
                            }
                        }
                    }
                }
            }

            if (zoneList.Count == 0)
            {
                zoneList.Add(_centerFlagZone);
            }

            _zones = zoneList.ToArray();
        }

        private void Update()
        {
            if (!_initialized)
            {
                return;
            }

            float dt = Time.deltaTime;
            if (dt <= 0f)
            {
                return;
            }

            if (_cachedCamera == null)
            {
                _cachedCamera = Camera.main != null ? Camera.main : FindFirstObjectByType<Camera>();
            }

            Vector3 camPos = _cachedCamera != null ? _cachedCamera.transform.position : Vector3.zero;
            bool hasCam = _cachedCamera != null;
            float hyst = Mathf.Max(0f, shadowHysteresis);
            float offDist = shadowDisableDistance + hyst;
            float onDist = Mathf.Max(0f, shadowDisableDistance - hyst);
            float shadowOffDistSq = offDist * offDist;
            float shadowOnDistSq = onDist * onDist;

            for (int i = 0; i < _soldiers.Length; i++)
            {
                ref SoldierState st = ref _soldiers[i];

                float dx = st.Target.x - st.Position.x;
                float dz = st.Target.z - st.Position.z;
                float distSq = dx * dx + dz * dz;

                if (distSq < 1.44f)
                {
                    st.Target = PickZonePoint(st.IsCenterCluster
                        ? _centerFlagZone
                        : _zones[NextInt(0, _zones.Length)]);
                    dx = st.Target.x - st.Position.x;
                    dz = st.Target.z - st.Position.z;
                    distSq = dx * dx + dz * dz;
                }

                if (distSq > 0.0001f)
                {
                    float dist = Mathf.Sqrt(distSq);
                    float step = Mathf.Min(dist, st.Speed * dt);
                    float nx = dx / dist;
                    float nz = dz / dist;

                    st.Position.x = Mathf.Clamp(st.Position.x + nx * step, _mapMinX, _mapMaxX);
                    st.Position.z = Mathf.Clamp(st.Position.z + nz * step, _mapMinZ, _mapMaxZ);

                    float targetYaw = Mathf.Atan2(nx, nz) * Mathf.Rad2Deg;
                    st.Yaw = Mathf.MoveTowardsAngle(st.Yaw, targetYaw, 360f * dt);
                }

                st.Position.y = SampleTerrainY(st.Position.x, st.Position.z);

                float strideFreq = Mathf.Lerp(6.8f, 10.2f, st.RunBlend);
                st.Phase += dt * strideFreq;
                if (st.Phase > Mathf.PI * 200f)
                {
                    st.Phase -= Mathf.PI * 200f;
                }

                if (hasCam && st.Smr != null)
                {
                    float camDistSq = (st.Position - camPos).sqrMagnitude;
                    if (st.ShadowsEnabled)
                    {
                        if (camDistSq > shadowOffDistSq)
                        {
                            st.ShadowsEnabled = false;
                            st.Smr.shadowCastingMode = ShadowCastingMode.Off;
                        }
                    }
                    else if (camDistSq < shadowOnDistSq)
                    {
                        st.ShadowsEnabled = true;
                        st.Smr.shadowCastingMode = ShadowCastingMode.On;
                    }
                }

                _animData[i] = new SoldierAnimData
                {
                    Position = st.Position,
                    Yaw = st.Yaw,
                    Phase = st.Phase,
                    RunBlend = st.RunBlend
                };
            }

            var job = new AnimateSoldiersJob { AnimData = _animData };
            JobHandle handle = job.Schedule(_transformAccessArray);
            handle.Complete();
        }

        private Vector3 PickZonePoint(ZonePoint zone)
        {
            for (int attempt = 0; attempt < 8; attempt++)
            {
                float angle = NextFloat() * Mathf.PI * 2f;
                float r = Mathf.Lerp(zone.InnerRadius, zone.OuterRadius, Mathf.Sqrt(NextFloat()));
                float wx = Mathf.Clamp(zone.Center.x + Mathf.Cos(angle) * r, _mapMinX, _mapMaxX);
                float wz = Mathf.Clamp(zone.Center.z + Mathf.Sin(angle) * r, _mapMinZ, _mapMaxZ);
                float wy = SampleTerrainY(wx, wz);
                if (wy >= MinWalkableHeight)
                {
                    return new Vector3(wx, wy, wz);
                }
            }

            return new Vector3(zone.Center.x, SampleTerrainY(zone.Center.x, zone.Center.z), zone.Center.z);
        }

        private float SampleTerrainY(float worldX, float worldZ)
        {
            return terrain.SampleHeight(new Vector3(worldX, 0f, worldZ)) + _terrainBaseY;
        }

        private static void CollectTransforms(Transform root, Dictionary<string, Transform> map)
        {
            map[root.name] = root;
            for (int i = 0; i < root.childCount; i++)
            {
                CollectTransforms(root.GetChild(i), map);
            }
        }

        private float NextFloat()
        {
            uint x = _rngState;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            _rngState = x;
            return (x & 0x00FFFFFFu) / 16777216f;
        }

        private int NextInt(int minInclusive, int maxExclusive)
        {
            if (maxExclusive <= minInclusive) return minInclusive;
            return minInclusive + (int)(NextFloat() * (maxExclusive - minInclusive)) % (maxExclusive - minInclusive);
        }
    }
}
