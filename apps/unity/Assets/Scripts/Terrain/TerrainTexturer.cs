using System;
using System.Collections.Generic;
using TenTides.Map;
using TenTides.Settings;
using UnityEngine;

namespace TenTides.TerrainView
{
    /// <summary>
    /// Thay lớp vân đơn của Terrain bằng bộ 4 lớp theo cảnh quan (P3.8b): tính splatmap theo độ cao, dốc, bờ nước và
    /// cứ điểm (TerrainSplatRules), bật trộn theo độ cao của URP Terrain Lit. Cắm vào RoomMapLoader.MapLoaded.
    /// </summary>
    public sealed class TerrainTexturer : MonoBehaviour
    {
        private const string TerrainLitShader = "Universal Render Pipeline/Terrain/Lit";

        [SerializeField] private RoomMapLoader mapLoader;
        [Tooltip("Các TerrainLayer trong Assets/Terrain/Layers (18 vân), tra theo tên tệp.")]
        [SerializeField] private TerrainLayer[] layerLibrary = new TerrainLayer[0];
        [Tooltip("Độ rộng vùng pha giữa các vân khi trộn theo độ cao (URP Height Transition).")]
        [SerializeField, Range(0.01f, 1f)] private float heightTransition = 0.15f;
        [Tooltip("Xa hơn khoảng này dùng basemap (ảnh màu gộp sẵn) thay vì vân lặp: chống lặp vân ở xa.")]
        [SerializeField] private float basemapDistance = 300f;

        private Material _material;
        // Bản sao TerrainLayer có tint theo cảnh quan của map hiện tại (xoá khi đổi map, không sửa asset dùng chung).
        private readonly List<TerrainLayer> _copies = new List<TerrainLayer>();
        private LoadedMap _appliedMap;

        /// <summary>Phát sau khi áp xong bộ vân và splatmap lên Terrain để GrassField nướng đúng kênh cỏ/đường.</summary>
        public static event Action<LoadedMap> Applied;
        /// <summary>Bản đồ gần nhất đã áp vân xong (dùng khi GrassField bật lên sau TerrainTexturer).</summary>
        public static LoadedMap LastApplied { get; private set; }

        private void Awake()
        {
            if (mapLoader == null) mapLoader = FindFirstObjectByType<RoomMapLoader>();
        }

        private void OnEnable()
        {
            if (mapLoader == null) mapLoader = FindFirstObjectByType<RoomMapLoader>();
            if (mapLoader == null) return;
            mapLoader.MapLoaded += Apply;
            if (mapLoader.CurrentMap != null) Apply(mapLoader.CurrentMap);
        }

        private void OnDisable()
        {
            if (mapLoader != null) mapLoader.MapLoaded -= Apply;
            if (ReferenceEquals(LastApplied, _appliedMap)) LastApplied = null;
            _appliedMap = null;
            TerrainPuddleLayers.Clear();
        }

        private void OnDestroy()
        {
            Release(_material);
            _material = null;
            ClearCopies();
        }

        private void ClearCopies()
        {
            foreach (TerrainLayer copy in _copies)
            {
                Release(copy);
            }
            _copies.Clear();
        }

        private static void Release(UnityEngine.Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) Destroy(obj);
            else DestroyImmediate(obj);
        }

        /// <summary>Gắn bộ vân và splatmap lên Terrain của bản đồ vừa nạp. Thiếu tệp vân thì giữ nguyên lớp đơn của MapLoader.</summary>
        public void Apply(LoadedMap map)
        {
            Terrain terrain = map?.Terrain;
            TerrainData td = map?.TerrainData;
            TerrainPuddleLayers.Clear();
            if (terrain == null || td == null || map.Meta == null) return;

            string biome = map.Meta.biome;
            string[] slots = TerrainBiomeSets.For(biome);
            Color[] targets = TerrainBiomeSets.TargetsFor(biome);
            var layers = new List<TerrainLayer>();
            var previous = new List<TerrainLayer>(_copies);
            _copies.Clear();
            var channelOf = new int[TerrainBiomeSets.Channels];
            for (int k = 0; k < slots.Length; k++)
            {
                channelOf[k] = -1;
                if (slots[k] == null) continue;
                TerrainLayer layer = FindLayer(slots[k]);
                if (layer == null)
                {
                    Debug.LogWarning($"[Terrain] thiếu TerrainLayer '{slots[k]}' cho biome '{biome}': giữ vân mặc định.");
                    NotifyApplied(map);
                    return;
                }
                channelOf[k] = layers.Count;
                layers.Add(TintedCopy(layer, TerrainBiomeSets.TintFor(slots[k], targets[k])));
            }

            int res = td.alphamapResolution;
            float cell = td.size.x / (res - 1);
            float sea = map.Meta.seaLevel - terrain.transform.position.y;
            var height = new float[res, res];
            for (int j = 0; j < res; j++)
            {
                float v = j / (res - 1f);
                for (int i = 0; i < res; i++)
                {
                    height[j, i] = td.GetInterpolatedHeight(i / (res - 1f), v) - sea;
                }
            }

            float[,,] weights = TerrainSplatRules.Compute(height, cell, CollectHubs(map, terrain.transform.position), TerrainBiomeSets.RuleKindFor(biome));
            var alpha = new float[res, res, layers.Count];
            for (int j = 0; j < res; j++)
            {
                for (int i = 0; i < res; i++)
                {
                    for (int k = 0; k < TerrainBiomeSets.Channels; k++)
                    {
                        if (channelOf[k] >= 0) alpha[j, i, channelOf[k]] = weights[j, i, k];
                    }
                }
            }

            td.terrainLayers = layers.ToArray();
            td.SetAlphamaps(0, 0, alpha);
            ApplyHeightBlend(terrain);
            // Vũng nước khi mưa (B-VIS-4): shader địa hình tra splat theo toạ độ thế giới, cỏ không đọng vũng.
            TerrainPuddleLayers.Push(terrain, TerrainPuddleLayers.Vector(slots, channelOf));
            foreach (TerrainLayer old in previous)
            {
                Release(old);
            }
            FarTerrain.Build(map);
            NotifyApplied(map);
        }

        private void NotifyApplied(LoadedMap map)
        {
            // Báo cho GrassField biết splatmap đã ghi xong để nướng cỏ đúng lớp cỏ/đường thay vì DefaultDensity.
            _appliedMap = map;
            LastApplied = map;
            Applied?.Invoke(map);
        }

        private TerrainLayer TintedCopy(TerrainLayer src, Color tint)
        {
            Vector2 tile = TerrainBiomeSets.TileSizeFor(src.name);
            var copy = new TerrainLayer
            {
                name = src.name,
                diffuseTexture = src.diffuseTexture,
                normalMapTexture = src.normalMapTexture,
                maskMapTexture = src.maskMapTexture,
                tileSize = tile.sqrMagnitude > 0f ? tile : src.tileSize,
                normalScale = TerrainBiomeSets.NormalScaleFor(src.name),
                smoothness = Mathf.Min(src.smoothness, GroundMaxSmoothness),
                maskMapRemapMin = MatteRemap(src.maskMapRemapMin),
                maskMapRemapMax = MatteRemap(src.maskMapRemapMax),
                diffuseRemapMin = new Vector4(0f, 0f, 0f, src.diffuseRemapMin.w),
                diffuseRemapMax = new Vector4(tint.r, tint.g, tint.b, 1f),
            };
            _copies.Add(copy);
            return copy;
        }

        /// <summary>Trần độ bóng của mặt đất: kênh A của mask map (độ bóng) bị kẹp ở đây để đất không loá nắng (chủ dự án 18/12).</summary>
        public const float GroundMaxSmoothness = 0.12f;

        public static Vector4 MatteRemap(Vector4 remap) => new Vector4(remap.x, remap.y, remap.z, Mathf.Min(remap.w, GroundMaxSmoothness));

        private TerrainLayer FindLayer(string id)
        {
            foreach (TerrainLayer layer in layerLibrary)
            {
                if (layer != null && layer.name == id) return layer;
            }
            return null;
        }

        /// <summary>
        /// Cứ điểm và đường đi, toạ độ Unity (x = -x web như MapLoader), đổi về mét so với góc Terrain.
        /// Bán kính và trọng số theo loại: cờ, căn cứ lớn hơn; điểm đồ và kho nhỏ hơn.
        /// </summary>
        private static List<TerrainHub> CollectHubs(LoadedMap map, Vector3 origin)
        {
            var hubs = new List<TerrainHub>();
            MapPlacements p = map.Placements;
            if (p == null) return hubs;

            void Add(float webX, float webZ, float radius, float weight) =>
                hubs.Add(new TerrainHub(-webX - origin.x, webZ - origin.z, radius, weight));

            if (p.flags != null)
            {
                foreach (FlagPlacement f in p.flags) Add(f.x, f.z, 14f, 0.8f);
            }
            if (p.bases != null)
            {
                if (p.bases.blue != null) Add(p.bases.blue.x, p.bases.blue.z, 16f, 0.8f);
                if (p.bases.red != null) Add(p.bases.red.x, p.bases.red.z, 16f, 0.8f);
            }
            if (p.loot != null)
            {
                foreach (PointPlacement q in p.loot) Add(q.x, q.z, 6f, 0.6f);
            }
            if (p.supplies != null)
            {
                foreach (PointPlacement q in p.supplies) Add(q.x, q.z, 6f, 0.6f);
            }
            return hubs;
        }

        /// <summary>Bật trộn theo độ cao trên bản sao vật liệu (không sửa asset dùng chung). Chỉ 4 lớp mới trộn được.</summary>
        private void ApplyHeightBlend(Terrain terrain)
        {
            Material source = terrain.materialTemplate != null ? terrain.materialTemplate : new Material(ShaderLibrary.Find(TerrainLitShader));
            Material old = _material;
            _material = new Material(source) { name = "TerrainLit_Layers" };
            _material.SetFloat("_EnableHeightBlend", 1f);
            _material.SetFloat("_HeightTransition", heightTransition);
            _material.EnableKeyword("_TERRAIN_BLEND_HEIGHT");
            terrain.materialTemplate = _material;
            terrain.basemapDistance = Mathf.Max(basemapDistance, 4000f); // basemap của shader này hiện thành mảng tối vuông cạnh khi nhìn từ máy bay
            Release(old);
        }
    }
}
