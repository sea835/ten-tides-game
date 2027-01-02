using System;
using System.Collections.Generic;
using System.IO;
using TenTides.Core.MapGen;
using TenTides.Settings;
using UnityEngine;
using UnityEngine.Rendering;

namespace TenTides.Map
{
    public sealed class MapVisualOptions
    {
        public Material TerrainMaterial;
        public TerrainLayer GroundLayer;
        public Material WaterMaterial;
        public Shader BoxShader;
        public Dictionary<string, Material> BoxMaterials;
        public Dictionary<string, GameObject> PropPrefabs;
        public Material FlagPoleMaterial;
        public Material FlagBannerMaterial;
    }

    public sealed class LoadedMap : IDisposable
    {
        private readonly List<UnityEngine.Object> _ownedAssets = new List<UnityEngine.Object>();
        private Dictionary<Collider, int> _colliderToBoxIndex;
        private BoxCollider[] _boxColliders;
        private bool _disposed;

        public string MapId { get; internal set; }
        public uint RequestedSeed { get; internal set; }
        public int DataSeed { get; internal set; }
        public MapMeta Meta { get; internal set; }
        public MapPlacements Placements { get; internal set; }
        public GameObject Root { get; internal set; }
        public Terrain Terrain { get; internal set; }
        public TerrainData TerrainData { get; internal set; }
        public Transform BoxesRoot { get; internal set; }
        public Transform CollidersRoot { get; internal set; }
        public Transform FlagsRoot { get; internal set; }
        public GameObject WaterObject { get; internal set; }
        public int BoxCount { get; internal set; }
        public int BoxRendererCount { get; internal set; }
        public int SandbagBoxCount { get; internal set; }
        public int PlankBoxCount { get; internal set; }
        public int BuildingDetailRendererCount { get; internal set; }
        public int BoxColliderCount { get; internal set; }
        public int FlagCount { get; internal set; }
        public int TreeCount => Vegetation != null ? Vegetation.TreeCount : 0;
        public int TreeColliderCount => Vegetation != null ? Vegetation.TreeColliderCount : 0;
        public int TallGrassCount => Vegetation != null ? Vegetation.TallGrassCount : 0;
        public int ClutterCount => Vegetation != null ? Vegetation.ClutterCount : 0;
        /// <summary>Mìn rải theo seed (Core); không vẽ vì web không vẽ mìn nằm đất.</summary>
        public int MineCount { get; internal set; }
        public MapVegetation Vegetation { get; internal set; }
        /// <summary>True khi seed không rải được (naval khác seed đã xuất): không có cây, cỏ, đồ vặt.</summary>
        public bool SeedDependentSkipped { get; internal set; }

        private readonly Dictionary<int, GameObject> _propGroups = new Dictionary<int, GameObject>();

        internal void SetPropGroup(int boxIndex, GameObject group)
        {
            _propGroups[boxIndex] = group;
        }

        /// <summary>Khối được hiện (true) hay vỡ (false); hình gộp nhiều khối (công trình sân bay) tự cập nhật.</summary>
        public event Action<int, bool> BoxShown;

        /// <summary>Ẩn / hiện mô hình đồ vật thay cho khối (khối vỡ thì mô hình biến mất theo, như khối).</summary>
        public void SetPropVisible(int boxIndex, bool visible)
        {
            BoxShown?.Invoke(boxIndex, visible);
            if (_propGroups.TryGetValue(boxIndex, out GameObject group) && group != null)
            {
                group.SetActive(visible);
                if (group.TryGetComponent(out DressProxy proxy)) proxy.SetVisible(visible);
            }
        }

        internal void SetBoxColliders(Dictionary<Collider, int> colliderMap, BoxCollider[] colliders)
        {
            _colliderToBoxIndex = colliderMap;
            _boxColliders = colliders;
        }

        public bool TryGetBoxIndex(Collider collider, out int boxIndex)
        {
            if (collider != null && _colliderToBoxIndex != null && _colliderToBoxIndex.TryGetValue(collider, out boxIndex))
            {
                return true;
            }

            if (collider != null && collider.TryGetComponent(out BoxColliderRef refComp))
            {
                boxIndex = refComp.BoxIndex;
                return true;
            }

            boxIndex = -1;
            return false;
        }

        public BoxCollider GetBoxCollider(int boxIndex)
        {
            if (_boxColliders == null || boxIndex < 0 || boxIndex >= _boxColliders.Length)
            {
                return null;
            }
            return _boxColliders[boxIndex];
        }

        internal void TrackAsset(UnityEngine.Object asset)
        {
            if (asset != null)
            {
                _ownedAssets.Add(asset);
            }
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }
            _disposed = true;

            if (Root != null)
            {
                DestroyObject(Root);
                Root = null;
            }

            for (int i = _ownedAssets.Count - 1; i >= 0; i--)
            {
                UnityEngine.Object obj = _ownedAssets[i];
                if (obj != null)
                {
                    DestroyObject(obj);
                }
            }
            Vegetation?.Dispose();
            Vegetation = null;
            _ownedAssets.Clear();
            _colliderToBoxIndex = null;
            _boxColliders = null;
            _propGroups.Clear();
            Terrain = null;
            TerrainData = null;
            BoxesRoot = null;
            CollidersRoot = null;
            FlagsRoot = null;
            WaterObject = null;
        }

        private static void DestroyObject(UnityEngine.Object obj)
        {
            if (Application.isPlaying)
            {
                UnityEngine.Object.Destroy(obj);
            }
            else
            {
                UnityEngine.Object.DestroyImmediate(obj);
            }
        }
    }

    /// <summary>
    /// Nạp bản đồ chiến trường lúc chạy từ dữ liệu height.r16 + meta.json + placements.json trong StreamingAssets/Maps.
    /// </summary>
    public static class MapLoader
    {
        public const float ChunkSize = 48f;

        private readonly struct MatStyle
        {
            public readonly Color DefaultColor;
            public readonly float Smoothness;
            public readonly float Metallic;

            public MatStyle(string hex, float smoothness, float metallic)
            {
                ColorUtility.TryParseHtmlString(hex, out DefaultColor);
                Smoothness = smoothness;
                Metallic = metallic;
            }
        }

        // Bảng màu & độ nhám/kim loại khớp với MAT trong apps/client/src/game/battle/Structures.tsx (smoothness = 1 - roughness).
        private static readonly Dictionary<string, MatStyle> MaterialStyles = new Dictionary<string, MatStyle>
        {
            { "concrete",  new MatStyle("#A19D95", 0.05f, 0.00f) },
            { "plaster",   new MatStyle("#D8D2C4", 0.10f, 0.00f) },
            { "brick",     new MatStyle("#9A4A36", 0.08f, 0.00f) },
            { "metal",     new MatStyle("#8A8F94", 0.45f, 0.35f) },
            { "container", new MatStyle("#3F6878", 0.40f, 0.30f) },
            { "wood",      new MatStyle("#8A6A44", 0.10f, 0.00f) },
            { "stone",     new MatStyle("#9A948A", 0.00f, 0.00f) },
            { "sandbag",   new MatStyle("#A8966B", 0.00f, 0.00f) },
            { "road",      new MatStyle("#E8E0C0", 0.30f, 0.00f) },
            { "hull",      new MatStyle("#6E1F1A", 0.40f, 0.30f) },
            { "rust",      new MatStyle("#6E4A32", 0.10f, 0.20f) },
            { "sign",      new MatStyle("#FFFFFF", 0.40f, 0.00f) },
            { "fence",     new MatStyle("#8A8A8A", 0.50f, 0.60f) },
            { "roof",      new MatStyle("#8C4A3A", 0.20f, 0.00f) },
        };

        internal static readonly Vector3[] CubeFaceNormals =
        {
            Vector3.up,
            Vector3.down,
            Vector3.forward,
            Vector3.back,
            Vector3.right,
            Vector3.left,
        };

        internal static readonly Vector3[,] CubeFaceCorners =
        {
            // +Y (top)
            { new Vector3(-0.5f,  0.5f, -0.5f), new Vector3(-0.5f,  0.5f,  0.5f), new Vector3( 0.5f,  0.5f,  0.5f), new Vector3( 0.5f,  0.5f, -0.5f) },
            // -Y (bottom)
            { new Vector3(-0.5f, -0.5f,  0.5f), new Vector3(-0.5f, -0.5f, -0.5f), new Vector3( 0.5f, -0.5f, -0.5f), new Vector3( 0.5f, -0.5f,  0.5f) },
            // +Z (front)
            { new Vector3( 0.5f, -0.5f,  0.5f), new Vector3( 0.5f,  0.5f,  0.5f), new Vector3(-0.5f,  0.5f,  0.5f), new Vector3(-0.5f, -0.5f,  0.5f) },
            // -Z (back)
            { new Vector3(-0.5f, -0.5f, -0.5f), new Vector3(-0.5f,  0.5f, -0.5f), new Vector3( 0.5f,  0.5f, -0.5f), new Vector3( 0.5f, -0.5f, -0.5f) },
            // +X (right)
            { new Vector3( 0.5f, -0.5f, -0.5f), new Vector3( 0.5f,  0.5f, -0.5f), new Vector3( 0.5f,  0.5f,  0.5f), new Vector3( 0.5f, -0.5f,  0.5f) },
            // -X (left)
            { new Vector3(-0.5f, -0.5f,  0.5f), new Vector3(-0.5f,  0.5f,  0.5f), new Vector3(-0.5f,  0.5f, -0.5f), new Vector3(-0.5f, -0.5f, -0.5f) },
        };

        private static readonly Dictionary<string, Color> BiomeGroundColors = new Dictionary<string, Color>(StringComparer.OrdinalIgnoreCase)
        {
            { "temperate", new Color(0.35f, 0.42f, 0.24f, 1f) },
            { "jungle",    new Color(0.24f, 0.36f, 0.19f, 1f) },
            { "mud",       new Color(0.35f, 0.30f, 0.23f, 1f) },
            { "snow",      new Color(0.76f, 0.79f, 0.82f, 1f) },
            { "desert",    new Color(0.74f, 0.64f, 0.44f, 1f) },
        };

        public static LoadedMap Load(string mapId) => Load(mapId, 1u, null);

        public static LoadedMap Load(string mapId, uint seed) => Load(mapId, seed, null);

        public static LoadedMap Load(string mapId, uint seed, MapVisualOptions options)
        {
            if (!MapCatalog.IsSupportedMap(mapId))
            {
                throw new ArgumentException($"Unsupported mapId '{mapId}'.", nameof(mapId));
            }

            string normalizedId = mapId.Trim().ToLowerInvariant();
            uint effectiveSeed = seed == 0 ? 1u : seed;

            if (!TryReadMapFiles(normalizedId, out MapMeta meta, out MapPlacements placements, out byte[] r16Bytes, out string error))
            {
                throw new FileNotFoundException(error);
            }

            var loaded = new LoadedMap
            {
                MapId = normalizedId,
                RequestedSeed = effectiveSeed,
                DataSeed = placements.seed,
                Meta = meta,
                Placements = placements,
            };

            try
            {
                GameObject root = new GameObject($"Map_{normalizedId}");
                loaded.Root = root;

                TerrainData terrainData = BuildTerrainData(meta, r16Bytes, options, loaded);
                loaded.TerrainData = terrainData;
                loaded.TrackAsset(terrainData);

                Terrain terrain = CreateTerrainObject(root.transform, terrainData, meta, options, loaded);
                loaded.Terrain = terrain;

                if (MapScatter.TryGenerate(normalizedId, effectiveSeed, placements, out ScatterResult scatter))
                {
                    loaded.MineCount = scatter.Mines.Count;
                    loaded.Vegetation = MapVegetation.Build(root.transform, scatter, meta, terrain, effectiveSeed, loaded, ShaderLibrary.Find(MapVegetation.ShaderName), placements.boxes);
                }
                else
                {
                    loaded.SeedDependentSkipped = true;
                }

                loaded.WaterObject = CreateWater(root.transform, meta, options, loaded);

                Transform boxesRoot = new GameObject("Boxes").transform;
                boxesRoot.SetParent(root.transform, false);
                loaded.BoxesRoot = boxesRoot;
                loaded.BoxCount = placements.boxes != null ? placements.boxes.Length : 0;
                bool[] propPlaced = BoxProps.Place(root.transform, placements.boxes, loaded, options?.PropPrefabs);
                var woodMats = new BoxMaterialCache(options?.BoxShader ?? ShaderLibrary.ResolveLit(), options, loaded);
                Airfield.AirfieldLayout.Place(root.transform, normalizedId, placements.boxes, propPlaced, loaded, options?.BoxMaterials);
                School.SchoolLayout.Place(root.transform, placements.boxes, propPlaced, loaded, options?.BoxMaterials);
                Lab.LabLayout.Place(root.transform, placements.boxes, propPlaced, loaded, options?.BoxMaterials);
                Harbour.HarbourLayout.Place(root.transform, normalizedId, placements.boxes, propPlaced, loaded, options?.BoxMaterials);
                // Địa danh nhận khối trước để tường thùng dầu / mái tôn không bị xếp bao cát.
                LandmarkDress.Place(root.transform, normalizedId, placements.boxes, propPlaced, loaded, woodMats.Get("metal", null), terrain);
                // Bao cát xếp thật thay khối trơn (chỉ phần vẽ; va chạm và phá huỷ vẫn theo khối).
                loaded.SandbagBoxCount = SandbagDress.Place(root.transform, placements.boxes, propPlaced, loaded,
                    GetSharedBoxMaterial("sandbag", options?.BoxShader ?? ShaderLibrary.ResolveLit(), options, loaded));
                // Vách hào gỗ xếp thành ván ngang và cọc đứng thay khối trơn (chỉ phần vẽ; va chạm và phá huỷ vẫn theo khối).
                loaded.PlankBoxCount = PlankDress.Place(root.transform, placements.boxes, propPlaced, loaded,
                    woodMats.Get("wood", null), tint => woodMats.Get("wood", tint));
                // Xác máy bay thay khối trơn (chỉ phần vẽ).
                AircraftDress.Place(root.transform, placements.boxes, propPlaced, loaded, woodMats.Get("metal", null));
                loaded.BoxRendererCount = CreateMergedBoxes(boxesRoot, meta, placements.boxes, propPlaced, options, loaded);
                loaded.BuildingDetailRendererCount = BuildingDetails.Build(root.transform, meta, placements.boxes, options, loaded);

                Transform collidersRoot = new GameObject("Colliders").transform;
                collidersRoot.SetParent(root.transform, false);
                loaded.CollidersRoot = collidersRoot;
                loaded.BoxColliderCount = CreateBoxColliders(collidersRoot, placements.boxes, loaded);

                Transform flagsRoot = new GameObject("Flags").transform;
                flagsRoot.SetParent(root.transform, false);
                loaded.FlagsRoot = flagsRoot;
                loaded.FlagCount = CreateFlags(flagsRoot, placements.flags, options, loaded);

                Debug.Log($"[Map] loaded {normalizedId} seed={effectiveSeed} boxes={loaded.BoxCount} renderers={loaded.BoxRendererCount} trees={loaded.TreeCount} grass={loaded.TallGrassCount} clutter={loaded.ClutterCount}");
                if (loaded.SeedDependentSkipped)
                {
                    Debug.Log($"[Map] seed={effectiveSeed}: no generator for this map at this seed (placements seed={placements.seed}); trees/grass/clutter skipped.");
                }

                return loaded;
            }
            catch
            {
                loaded.Dispose();
                throw;
            }
        }

        public static bool TryReadMapFiles(
            string mapId,
            out MapMeta meta,
            out MapPlacements placements,
            out byte[] r16Bytes,
            out string error)
        {
            meta = null;
            placements = null;
            r16Bytes = null;

            string dir = MapCatalog.GetMapDirectory(mapId);
            string metaPath = Path.Combine(dir, "meta.json");
            string placementsPath = Path.Combine(dir, "placements.json");

            if (!File.Exists(metaPath) || !File.Exists(placementsPath))
            {
                error = $"Missing meta.json or placements.json in '{dir}'.";
                return false;
            }

            meta = JsonUtility.FromJson<MapMeta>(File.ReadAllText(metaPath));
            placements = JsonUtility.FromJson<MapPlacements>(File.ReadAllText(placementsPath));

            string r16Rel = string.IsNullOrEmpty(meta?.heightmap?.file) ? "height.r16" : meta.heightmap.file;
            string r16Path = Path.Combine(dir, r16Rel);
            if (!File.Exists(r16Path))
            {
                error = $"Missing heightmap file '{r16Path}'.";
                return false;
            }

            r16Bytes = File.ReadAllBytes(r16Path);
            int res = meta.unity != null ? meta.unity.heightmapResolution : 0;
            if (res <= 0 || r16Bytes.Length != res * res * 2)
            {
                error = $"Invalid heightmap size in '{r16Path}': expected {res * res * 2} bytes, got {r16Bytes.Length}.";
                return false;
            }

            error = null;
            return true;
        }

        private static TerrainData BuildTerrainData(MapMeta meta, byte[] r16Bytes, MapVisualOptions options, LoadedMap loaded)
        {
            TerrainData terrainData = new TerrainData();
            int res = meta.unity.heightmapResolution;
            terrainData.heightmapResolution = res;
            terrainData.size = meta.unity.terrainSize.ToVector3();

            float[,] heights = new float[res, res];
            for (int j = 0; j < res; j++)
            {
                int rowOffset = j * res;
                for (int c = 0; c < res; c++)
                {
                    // Quy ước Ux = -x: cột Unity c ứng với cột web (res - 1 - c).
                    int i = res - 1 - c;
                    int byteIdx = (rowOffset + i) * 2;
                    ushort v = (ushort)(r16Bytes[byteIdx] | (r16Bytes[byteIdx + 1] << 8));
                    heights[j, c] = v / 65535f;
                }
            }
            terrainData.SetHeights(0, 0, heights);

            TerrainLayer layer = options?.GroundLayer != null
                ? options.GroundLayer
                : CreateRuntimeGroundLayer(meta.biome, loaded);
            terrainData.terrainLayers = new[] { layer };

            return terrainData;
        }

        private static TerrainLayer CreateRuntimeGroundLayer(string biome, LoadedMap loaded)
        {
            Color baseCol = BiomeGroundColors.TryGetValue(biome ?? "", out Color c)
                ? c
                : new Color(0.35f, 0.42f, 0.24f, 1f);

            const int texSize = 32;
            Texture2D tex = new Texture2D(texSize, texSize, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear,
            };
            Color[] pixels = new Color[texSize * texSize];
            for (int y = 0; y < texSize; y++)
            {
                for (int x = 0; x < texSize; x++)
                {
                    float n = Mathf.PerlinNoise(x * 0.25f, y * 0.25f) * 0.08f - 0.04f;
                    pixels[y * texSize + x] = new Color(
                        Mathf.Clamp01(baseCol.r + n),
                        Mathf.Clamp01(baseCol.g + n * 1.1f),
                        Mathf.Clamp01(baseCol.b + n * 0.7f),
                        1f);
                }
            }
            tex.SetPixels(pixels);
            tex.Apply();
            loaded.TrackAsset(tex);

            TerrainLayer layer = new TerrainLayer
            {
                diffuseTexture = tex,
                tileSize = new Vector2(16f, 16f),
                smoothness = 0.05f,
                metallic = 0f,
            };
            loaded.TrackAsset(layer);
            return layer;
        }

        private static Terrain CreateTerrainObject(
            Transform parent,
            TerrainData terrainData,
            MapMeta meta,
            MapVisualOptions options,
            LoadedMap loaded)
        {
            GameObject terrainGo = Terrain.CreateTerrainGameObject(terrainData);
            terrainGo.name = "Terrain";
            terrainGo.transform.SetParent(parent, false);
            terrainGo.transform.position = meta.unity.terrainPosition.ToVector3();

            Terrain terrain = terrainGo.GetComponent<Terrain>();
            // Bản build (IL2CPP, Mac/Metal): địa hình vẽ instanced không hiện gì (cả shader SnowLit lẫn URP Terrain/Lit), chỉ Editor vẽ được.
            // Tắt instancing ngoài Editor để địa hình hiện (đo U6, docs/PERF.md). Editor giữ instanced như trước.
            terrain.drawInstanced = Application.isEditor;
            terrain.heightmapPixelError = 5f;
            terrain.basemapDistance = 500f;

            Material terrainMat = options?.TerrainMaterial;
            if (terrainMat == null)
            {
                Shader terrainShader = ShaderLibrary.Find(ShaderLibrary.TerrainLitName);
                if (terrainShader != null)
                {
                    terrainMat = new Material(terrainShader);
                    loaded.TrackAsset(terrainMat);
                }
            }

            if (terrainMat != null)
            {
                terrain.materialTemplate = terrainMat;
            }

            return terrain;
        }

        /// <summary>Shader nước sông/hồ của battle (Assets/Shaders/Water, Materials/Water.mat dùng shader này).</summary>
        public const string RiverWaterShader = "TenTides/Water/River";

        private static GameObject CreateWater(Transform parent, MapMeta meta, MapVisualOptions options, LoadedMap loaded)
        {
            float waterSize = Mathf.Max(1200f, meta.size != null ? Mathf.Max(meta.size.x, meta.size.z) * 1.5f : 1200f);
            float half = waterSize * 0.5f;

            Mesh waterMesh = new Mesh { name = "WaterPlaneMesh" };
            waterMesh.vertices = new[]
            {
                new Vector3(-half, 0f, -half),
                new Vector3(-half, 0f,  half),
                new Vector3( half, 0f,  half),
                new Vector3( half, 0f, -half),
            };
            waterMesh.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
            waterMesh.uv = new[]
            {
                new Vector2(0f, 0f),
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
                new Vector2(1f, 0f),
            };
            waterMesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            waterMesh.RecalculateBounds();
            loaded.TrackAsset(waterMesh);

            Material waterMat = options?.WaterMaterial;
            // Wave L (vis-water-grass): nước sông dùng BẢN SAO riêng của bản đồ (không sửa asset Water.mat) với bảng màu
            // RiverLook và bản đồ dòng chảy nướng từ địa hình.
            if (waterMat != null && waterMat.shader != null && waterMat.shader.name == RiverWaterShader)
            {
                waterMat = new Material(waterMat) { name = waterMat.name + "_Map" };
                loaded.TrackAsset(waterMat);
                RiverLook.Apply(waterMat);
                BindRiverFlow(waterMat, meta, loaded);
            }
            if (waterMat == null)
            {
                // B-VIS-2: nước sông/hồ dùng shader riêng (màu theo độ sâu, bọt bờ, khúc xạ, phản chiếu trời) nếu có.
                Shader riverShader = ShaderLibrary.Find(RiverWaterShader);
                if (riverShader != null && riverShader.isSupported)
                {
                    waterMat = new Material(riverShader) { name = "RuntimeRiverWater" };
                    loaded.TrackAsset(waterMat);
                    RiverLook.Apply(waterMat);
                    BindRiverFlow(waterMat, meta, loaded);
                }
            }
            if (waterMat == null)
            {
                Shader litShader = options?.BoxShader ?? ShaderLibrary.ResolveLit();
                if (litShader != null)
                {
                    waterMat = new Material(litShader);
                    waterMat.SetFloat("_Surface", 1f);
                    waterMat.SetFloat("_Blend", 0f);
                    waterMat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                    waterMat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                    waterMat.SetFloat("_ZWrite", 0f);
                    waterMat.SetFloat("_Smoothness", 0.85f);
                    waterMat.SetFloat("_Metallic", 0.05f);
                    waterMat.SetColor("_BaseColor", new Color(0.20f, 0.36f, 0.44f, 0.72f));
                    waterMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    waterMat.SetOverrideTag("RenderType", "Transparent");
                    waterMat.renderQueue = (int)RenderQueue.Transparent;
                    loaded.TrackAsset(waterMat);
                }
            }

            GameObject waterGo = new GameObject("Water");
            waterGo.transform.SetParent(parent, false);
            waterGo.transform.position = new Vector3(0f, meta.seaLevel, 0f);
            MeshFilter mf = waterGo.AddComponent<MeshFilter>();
            mf.sharedMesh = waterMesh;
            MeshRenderer mr = waterGo.AddComponent<MeshRenderer>();
            if (waterMat != null)
            {
                mr.sharedMaterial = waterMat;
            }
            mr.shadowCastingMode = ShadowCastingMode.Off;
            // Nước thật: thay tấm phẳng bằng lưới sóng theo camera + pass trong nước (chỉ bản đồ có nước, shader sông).
            if (waterMat != null && waterMat.shader.name == RiverWaterShader
                && TenTides.WaterView.WaterSurface.Attach(waterGo, loaded.Terrain, meta.seaLevel, waterSize, out Mesh grid))
            {
                mf.sharedMesh = grid;
            }
            return waterGo;
        }

        /// <summary>
        /// Bảng màu nước sông (wave L vis-water-grass): hấp thụ đỏ nhanh, lục/lam chậm (nông thấy đáy trong, sâu xanh rêu → lam
        /// đậm), tán xạ đục nhẹ như nước sông thật thay cho màu ngọc lam của Water.mat cũ.
        /// </summary>
        public static class RiverLook
        {
            /// <summary>Hệ số hấp thụ (1/m) r, g, b: lam mất nhanh hơn lục (nước sông có chất hữu cơ → xanh rêu, không ngọc lam).</summary>
            public static readonly Vector3 Absorption = new Vector3(0.55f, 0.20f, 0.30f);
            /// <summary>Mật độ tán xạ (1/m).</summary>
            public const float ScatterDensity = 0.42f;
            /// <summary>Màu tán xạ chỗ nông (tuyến tính): lục rêu nhạt.</summary>
            public static readonly Color Shallow = new Color(0.050f, 0.080f, 0.055f, 1f);
            /// <summary>Màu tán xạ chỗ sâu (tuyến tính): lam rêu đậm.</summary>
            public static readonly Color Deep = new Color(0.010f, 0.032f, 0.040f, 1f);
            /// <summary>Độ sâu (m) chuyển hẳn sang màu sâu.</summary>
            public const float DepthRange = 3.5f;
            /// <summary>Bề rộng bọt bờ theo độ sâu (m).</summary>
            public const float FoamWidth = 0.55f;
            public static readonly Color Foam = new Color(0.62f, 0.65f, 0.63f, 1f);
            /// <summary>Tốc độ dòng giữa lòng sông (m/s).</summary>
            public const float FlowSpeed = 0.6f;

            /// <summary>Ghi bảng màu vào vật liệu sông (bản sao của bản đồ).</summary>
            public static void Apply(Material m)
            {
                if (m == null) return;
                m.SetVector("_Absorption", new Vector4(Absorption.x, Absorption.y, Absorption.z, 0f));
                m.SetFloat("_ScatterDensity", ScatterDensity);
                m.SetColor("_ShallowColor", Shallow);
                m.SetColor("_DeepColor", Deep);
                m.SetFloat("_DepthRange", DepthRange);
                m.SetFloat("_FoamWidth", FoamWidth);
                m.SetColor("_FoamColor", Foam);
                m.SetFloat("_FlowSpeed", FlowSpeed);
            }
        }

        /// <summary>Độ phân giải bản đồ dòng chảy (ô ≈ kích thước bản đồ / 256).</summary>
        public const int RiverFlowRes = 256;

        private static void BindRiverFlow(Material m, MapMeta meta, LoadedMap loaded)
        {
            TerrainData td = loaded.TerrainData;
            Terrain terrain = loaded.Terrain;
            if (m == null || td == null || terrain == null) return;
            int res = RiverFlowRes;
            Vector3 tp = terrain.transform.position;
            var h = new float[res * res];
            for (int z = 0; z < res; z++)
            {
                for (int x = 0; x < res; x++)
                {
                    h[z * res + x] = td.GetInterpolatedHeight((x + 0.5f) / res, (z + 0.5f) / res) + tp.y;
                }
            }
            Color32[] px = BakeRiverFlow(h, res, meta.seaLevel);
            var tex = new Texture2D(res, res, TextureFormat.RGBA32, false, true)
            {
                name = "RiverFlow",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
            tex.SetPixels32(px);
            tex.Apply(false, true);
            loaded.TrackAsset(tex);
            m.SetTexture("_RiverFlow", tex);
            m.SetVector("_RiverFlowRect", new Vector4(tp.x, tp.z, 1f / td.size.x, 1f / td.size.z));
        }

        /// <summary>
        /// Bản đồ dòng chảy RG (0,5 = đứng yên) từ lưới độ cao res×res (hàng theo z): hướng dòng = vuông góc hướng chính của
        /// độ dốc đáy (tensor cấu trúc làm mờ ~6 ô, nên giữa lòng sông vẫn có hướng), độ lớn = độ nhất quán × độ sâu (biển
        /// rộng/hồ tròn gần đứng yên). Chiều dòng thống nhất theo trục chính (PCA) của vùng nước để không đảo chiều giữa sông.
        /// </summary>
        public static Color32[] BakeRiverFlow(float[] height, int res, float seaLevel)
        {
            int n = res * res;
            var depth = new float[n];
            for (int i = 0; i < n; i++) depth[i] = Mathf.Max(0f, seaLevel - height[i]);
            var jxx = new float[n];
            var jxy = new float[n];
            var jyy = new float[n];
            double mx = 0, mz = 0, cnt = 0;
            for (int z = 0; z < res; z++)
            {
                for (int x = 0; x < res; x++)
                {
                    int i = z * res + x;
                    int xl = Mathf.Max(0, x - 1), xr = Mathf.Min(res - 1, x + 1);
                    int zl = Mathf.Max(0, z - 1), zr = Mathf.Min(res - 1, z + 1);
                    float gx = (depth[z * res + xr] - depth[z * res + xl]) / Mathf.Max(1, xr - xl);
                    float gz = (depth[zr * res + x] - depth[zl * res + x]) / Mathf.Max(1, zr - zl);
                    jxx[i] = gx * gx;
                    jxy[i] = gx * gz;
                    jyy[i] = gz * gz;
                    if (depth[i] > 0.05f) { mx += x; mz += z; cnt++; }
                }
            }
            BoxBlur(jxx, res, 6);
            BoxBlur(jxy, res, 6);
            BoxBlur(jyy, res, 6);

            // Trục chính của vùng nước (PCA) làm chiều tham chiếu.
            Vector2 axis = new Vector2(1f, 0.37f).normalized;
            if (cnt > 8)
            {
                mx /= cnt;
                mz /= cnt;
                double cxx = 0, cxz = 0, czz = 0;
                for (int z = 0; z < res; z++)
                {
                    for (int x = 0; x < res; x++)
                    {
                        if (depth[z * res + x] <= 0.05f) continue;
                        double dx = x - mx, dz = z - mz;
                        cxx += dx * dx; cxz += dx * dz; czz += dz * dz;
                    }
                }
                double ang = 0.5 * Math.Atan2(2 * cxz, cxx - czz);
                axis = new Vector2((float)Math.Cos(ang), (float)Math.Sin(ang));
            }

            var px = new Color32[n];
            for (int i = 0; i < n; i++)
            {
                float a = jxx[i], b = jxy[i], c = jyy[i];
                float tr = a + c;
                Vector2 f = Vector2.zero;
                if (depth[i] > 0.02f && tr > 1e-7f)
                {
                    float coh = Mathf.Sqrt((a - c) * (a - c) + 4f * b * b) / tr;
                    float theta = 0.5f * Mathf.Atan2(2f * b, a - c);
                    var dir = new Vector2(-Mathf.Sin(theta), Mathf.Cos(theta));
                    if (Vector2.Dot(dir, axis) < 0f) dir = -dir;
                    float speed = coh * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(depth[i] / 1.5f));
                    f = dir * Mathf.Clamp01(speed);
                }
                px[i] = new Color32((byte)Mathf.Clamp(Mathf.RoundToInt((f.x * 0.5f + 0.5f) * 255f), 0, 255),
                                    (byte)Mathf.Clamp(Mathf.RoundToInt((f.y * 0.5f + 0.5f) * 255f), 0, 255), 0, 255);
            }
            return px;
        }

        /// <summary>Làm mờ hộp tách hai chiều, bán kính r ô (biên kẹp), tại chỗ.</summary>
        private static void BoxBlur(float[] v, int res, int r)
        {
            var tmp = new float[v.Length];
            for (int z = 0; z < res; z++)
            {
                float sum = 0f;
                for (int k = -r; k <= r; k++) sum += v[z * res + Mathf.Clamp(k, 0, res - 1)];
                for (int x = 0; x < res; x++)
                {
                    tmp[z * res + x] = sum / (2 * r + 1);
                    sum += v[z * res + Mathf.Min(res - 1, x + r + 1)] - v[z * res + Mathf.Max(0, x - r)];
                }
            }
            for (int x = 0; x < res; x++)
            {
                float sum = 0f;
                for (int k = -r; k <= r; k++) sum += tmp[Mathf.Clamp(k, 0, res - 1) * res + x];
                for (int z = 0; z < res; z++)
                {
                    v[z * res + x] = sum / (2 * r + 1);
                    sum += tmp[Mathf.Min(res - 1, z + r + 1) * res + x] - tmp[Mathf.Max(0, z - r) * res + x];
                }
            }
        }

        public static Quaternion BoxRotation(BoxPlacement b)
        {
            return Quaternion.Euler(b.pitch * Mathf.Rad2Deg, -b.rot * Mathf.Rad2Deg, -b.roll * Mathf.Rad2Deg);
        }

        // Mặt ngửa của bê tông và đá dùng vân riêng (sàn nứt, đá cuội) như web (PBR.top); các mặt khác dùng vân thành.
        private static readonly Dictionary<string, string> TopMaterialOf = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "concrete", "concrete_top" },
            { "stone", "stone_top" },
        };

        /// <summary>Mặt có pháp tuyến hướng lên đủ nhiều (cos ≥ 0.7, ~45°) được coi là mặt ngửa.</summary>
        private const float TopFaceMinY = 0.7f;

        /// <summary>UV theo mét: một vân ~ 2 m, nên hộp 4×2 m lặp 2×1 lần.</summary>
        public const float SurfaceTileMeters = 2f;

        // Trục (u, v) của từng mặt trong hệ chưa quay của khối (thứ tự như CubeFaceNormals): ±Y theo x/z, ±Z theo x/y, ±X theo z/y.
        internal static readonly Vector3[] FaceAxisU = { Vector3.right, Vector3.right, Vector3.right, Vector3.right, Vector3.forward, Vector3.forward };
        internal static readonly Vector3[] FaceAxisV = { Vector3.forward, Vector3.forward, Vector3.up, Vector3.up, Vector3.up, Vector3.up };

        /// <summary>Loại phong hoá riêng của shader (TT_KIND_* trong TenTidesWet.hlsl); 0 = chỉ phong hoá chung.</summary>
        internal static int WeatherKind(string matKey)
        {
            switch (matKey)
            {
                case "brick": return 1;
                case "concrete": return 2;
                case "plaster": return 3;
                case "wood": return 4;
                case "stone": return 5;
                case "roof": return 6;
                case "metal":
                case "container":
                case "hull":
                case "rust":
                case "fence": return 7;
                case "sandbag": return 8;
                default: return 0;
            }
        }

        private static string BoxMatKey(BoxPlacement b) => string.IsNullOrEmpty(b.mat) ? "concrete" : b.mat;

        internal static float MapHalf(MapMeta meta) => meta != null && meta.half > 0f ? meta.half : 240f;

        internal static (int cx, int cz) ChunkCoords(float ux, float uz, float half)
        {
            return (Mathf.FloorToInt((ux + half) / ChunkSize), Mathf.FloorToInt((uz + half) / ChunkSize));
        }

        internal static Vector3 ChunkOrigin(int cx, int cz, float half)
        {
            return new Vector3(-half + (cx + 0.5f) * ChunkSize, 0f, -half + (cz + 0.5f) * ChunkSize);
        }

        /// <summary>
        /// Gộp hộp theo chunk 48 m × chất liệu (DestructionWorld dựa vào đó). Trong chunk, mỗi cặp (vân, màu tint) là một
        /// submesh có vật liệu riêng; khối có prop đã được mô hình thay thì không sinh mặt nào.
        /// </summary>
        private static int CreateMergedBoxes(
            Transform boxesRoot,
            MapMeta meta,
            BoxPlacement[] boxes,
            bool[] propPlaced,
            MapVisualOptions options,
            LoadedMap loaded)
        {
            if (boxes == null || boxes.Length == 0)
            {
                return 0;
            }

            float half = MapHalf(meta);
            var chunks = new Dictionary<(int cx, int cz, string mat), List<int>>();

            for (int i = 0; i < boxes.Length; i++)
            {
                BoxPlacement b = boxes[i];
                (int cx, int cz) = ChunkCoords(-b.x, b.z, half);
                var key = (cx, cz, BoxMatKey(b));
                if (!chunks.TryGetValue(key, out List<int> list))
                {
                    list = new List<int>();
                    chunks[key] = list;
                }
                list.Add(i);
            }

            Shader boxShader = options?.BoxShader ?? ShaderLibrary.ResolveLit();
            var materials = new BoxMaterialCache(boxShader, options, loaded);

            int rendererCount = 0;
            foreach (var kvp in chunks)
            {
                (int cx, int cz, string matKey) = kvp.Key;

                Vector3 chunkOrigin = ChunkOrigin(cx, cz, half);

                var subs = new List<(string mat, string tint)>();
                Mesh chunkMesh = BuildBoxChunkMesh($"Boxes_{cx}_{cz}_{matKey}", chunkOrigin, boxes, kvp.Value, propPlaced, subs);
                loaded.TrackAsset(chunkMesh);

                GameObject go = new GameObject($"Cell_{cx}_{cz}_{matKey}");
                go.transform.SetParent(boxesRoot, false);
                go.transform.localPosition = chunkOrigin;

                MeshFilter mf = go.AddComponent<MeshFilter>();
                mf.sharedMesh = chunkMesh;

                var mats = new Material[subs.Count];
                for (int s = 0; s < subs.Count; s++)
                {
                    mats[s] = materials.Get(subs[s].mat, subs[s].tint);
                }
                MeshRenderer mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterials = mats;
                mr.shadowCastingMode = (matKey == "road" || matKey == "sign" || matKey == "fence")
                    ? ShadowCastingMode.Off
                    : ShadowCastingMode.On;

                rendererCount++;
            }

            return rendererCount;
        }

        /// <summary>
        /// Mesh chunk: 24 đỉnh mỗi khối theo thứ tự khối trong chunk (DestructionWorld tính khối = đỉnh / 24), mỗi mặt
        /// có UV theo mét trên mặt hộp (xoay theo khối, nối liền giữa các khối cùng hướng) và tiếp tuyến cho normal map.
        /// Kênh uv4 = (u, v mét từ góc mặt hộp, rộng, cao mặt) và uv5 = (WeatherKind, hạt giống theo khối) cho phong hoá
        /// theo cạnh/đỉnh hộp (TenTidesBoxPass.hlsl).
        /// Mỗi (vân, tint) một submesh; `subs` nhận danh sách đó theo đúng thứ tự submesh.
        /// </summary>
        internal static Mesh BuildBoxChunkMesh(
            string meshName,
            Vector3 chunkOrigin,
            BoxPlacement[] boxes,
            List<int> indices,
            bool[] propPlaced,
            List<(string mat, string tint)> subs)
        {
            int boxCount = indices.Count;
            int vertCount = boxCount * 24;
            var verts = new Vector3[vertCount];
            var norms = new Vector3[vertCount];
            var tans = new Vector4[vertCount];
            var uvs = new Vector2[vertCount];
            var edges = new Vector4[vertCount];
            var kinds = new Vector2[vertCount];
            var subTris = new List<List<int>>();
            var subIndex = new Dictionary<(string, string), int>();

            // Submesh 0 luôn là vật liệu chính của chunk (renderer.sharedMaterial); tint và mặt ngửa nằm ở các submesh sau.
            string chunkMat = boxCount > 0 ? BoxMatKey(boxes[indices[0]]) : "concrete";
            subIndex[(chunkMat, string.Empty)] = 0;
            subs.Add((chunkMat, string.Empty));
            subTris.Add(new List<int>());

            for (int bIdx = 0; bIdx < boxCount; bIdx++)
            {
                int gi = indices[bIdx];
                // Khối đã thành mô hình: giữ đỉnh (vị trí vẫn đúng) nhưng không sinh tam giác.
                bool hidden = propPlaced != null && propPlaced[gi];

                BoxPlacement b = boxes[gi];
                Vector3 center = new Vector3(-b.x, b.y, b.z);
                Quaternion rot = BoxRotation(b);
                Vector3 size = new Vector3(b.w, b.h, b.d);
                string matKey = BoxMatKey(b);
                string tint = string.IsNullOrEmpty(b.tint) ? string.Empty : b.tint.ToLowerInvariant();
                int vBase = bIdx * 24;

                for (int f = 0; f < 6; f++)
                {
                    Vector3 worldNorm = rot * CubeFaceNormals[f];
                    Vector3 uDir = rot * FaceAxisU[f];
                    Vector3 vDir = rot * FaceAxisV[f];
                    float handed = Vector3.Dot(Vector3.Cross(worldNorm, uDir), vDir) < 0f ? -1f : 1f;
                    var tangent = new Vector4(uDir.x, uDir.y, uDir.z, handed);

                    int q = vBase + f * 4;
                    float faceW = Mathf.Abs(Vector3.Dot(size, FaceAxisU[f]));
                    float faceH = Mathf.Abs(Vector3.Dot(size, FaceAxisV[f]));
                    var kind = new Vector2(WeatherKind(matKey), (gi * 0.618034f) % 1f);
                    for (int c = 0; c < 4; c++)
                    {
                        edges[q + c] = new Vector4(
                            (Vector3.Dot(CubeFaceCorners[f, c], FaceAxisU[f]) + 0.5f) * faceW,
                            (Vector3.Dot(CubeFaceCorners[f, c], FaceAxisV[f]) + 0.5f) * faceH,
                            faceW, faceH);
                        kinds[q + c] = kind;
                        Vector3 p = center + rot * Vector3.Scale(CubeFaceCorners[f, c], size);
                        verts[q + c] = p - chunkOrigin;
                        norms[q + c] = worldNorm;
                        tans[q + c] = tangent;
                        uvs[q + c] = new Vector2(Vector3.Dot(p, uDir), Vector3.Dot(p, vDir)) / SurfaceTileMeters;
                    }
                    if (hidden) continue;

                    string faceMat = matKey;
                    if (worldNorm.y > TopFaceMinY && TopMaterialOf.TryGetValue(matKey, out string top))
                    {
                        faceMat = top;
                    }

                    var subKey = (faceMat, tint);
                    if (!subIndex.TryGetValue(subKey, out int sub))
                    {
                        sub = subs.Count;
                        subIndex[subKey] = sub;
                        subs.Add(subKey);
                        subTris.Add(new List<int>());
                    }

                    List<int> tris = subTris[sub];
                    tris.Add(q + 0);
                    tris.Add(q + 1);
                    tris.Add(q + 2);
                    tris.Add(q + 0);
                    tris.Add(q + 2);
                    tris.Add(q + 3);
                }
            }

            var mesh = new Mesh { name = meshName };
            if (vertCount > 65535)
            {
                mesh.indexFormat = IndexFormat.UInt32;
            }
            mesh.vertices = verts;
            mesh.normals = norms;
            mesh.tangents = tans;
            mesh.uv = uvs;
            mesh.SetUVs(3, edges);
            mesh.SetUVs(4, kinds);
            mesh.subMeshCount = subTris.Count;
            for (int s = 0; s < subTris.Count; s++)
            {
                mesh.SetTriangles(subTris[s], s, false);
            }
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// Tint của web là màu cuối thay cho màu mặc định web của chất liệu (web: vân chỉ là chi tiết nhẹ). Vân PBR ở đây đã mang
        /// màu mặc định đó, nên chỉ nhân độ lệch tint / mặc định từng kênh; nhân thẳng tint làm gỗ Verdun #5d4a34 ra albedo ~0,4 %.
        /// </summary>
        internal static Color TintedBaseColor(string matKey, Color baseColor, Color tint)
        {
            string src = matKey.EndsWith("_top", StringComparison.Ordinal) ? matKey.Substring(0, matKey.Length - 4) : matKey;
            // Web để trắng cho chất liệu mà vân là màu chính.
            Color web = src == "brick" || src == "container" || !MaterialStyles.TryGetValue(src, out MatStyle style)
                ? Color.white
                : style.DefaultColor;
            static float Ratio(float t, float d) => d > 0.02f ? Mathf.Min(t / d, MaxTintRatio) : 1f;
            return new Color(baseColor.r * Ratio(tint.r, web.r), baseColor.g * Ratio(tint.g, web.g), baseColor.b * Ratio(tint.b, web.b), 1f);
        }

        internal const float MaxTintRatio = 1.6f;

        internal readonly struct WeatheringProfile
        {
            public readonly float DirtStrength;
            public readonly float DirtHeight;
            public readonly float StreakStrength;
            public readonly float MossStrength;
            public readonly float MacroStrength;
            public readonly float EdgeWear;
            public readonly float RoofWeather;
            public readonly float PuddleAccept;

            public WeatheringProfile(
                float dirtStrength,
                float dirtHeight,
                float streakStrength,
                float mossStrength,
                float macroStrength,
                float edgeWear,
                float roofWeather,
                float puddleAccept)
            {
                DirtStrength = dirtStrength;
                DirtHeight = dirtHeight;
                StreakStrength = streakStrength;
                MossStrength = mossStrength;
                MacroStrength = macroStrength;
                EdgeWear = edgeWear;
                RoofWeather = roofWeather;
                PuddleAccept = puddleAccept;
            }
        }

        // Hệ số sRGB theo kênh ≈ màu trung tính / màu trung bình của vân (metal_plate_02 nâu, corrugated_iron_02 gần xám).
        private static Color PaintedGain(string matKey) =>
            matKey == "metal" ? new Color(1.35f, 1.55f, 1.75f, 1f) : new Color(1.5f, 1.5f, 1.62f, 1f);

        internal const string PuddleLitShaderName = "TenTides/Surfaces/PuddleLit";

        // Mức phong hoá riêng theo từng loại vật liệu công trình (gạch/bê tông/gỗ/đá/vữa/mái) để không đồng đều giả tạo.
        private static readonly Dictionary<string, WeatheringProfile> WeatheringProfiles =
            new Dictionary<string, WeatheringProfile>(StringComparer.Ordinal)
            {
                { "brick",        new WeatheringProfile(0.82f, 1.15f, 0.85f, 0.55f, 1.00f, 0.72f, 0.00f, 0.0f) },
                { "concrete",     new WeatheringProfile(0.75f, 1.20f, 0.88f, 0.48f, 1.00f, 0.75f, 0.20f, 1.0f) },
                { "concrete_top", new WeatheringProfile(0.35f, 0.70f, 0.25f, 0.55f, 1.00f, 0.65f, 0.40f, 1.0f) },
                { "plaster",      new WeatheringProfile(0.78f, 1.05f, 0.90f, 0.42f, 1.00f, 0.78f, 0.00f, 0.0f) },
                { "wood",         new WeatheringProfile(0.92f, 1.00f, 0.45f, 0.62f, 1.00f, 0.60f, 0.48f, 0.0f) },
                { "stone",        new WeatheringProfile(0.86f, 1.25f, 0.68f, 0.78f, 1.00f, 0.68f, 0.15f, 0.0f) },
                { "stone_top",    new WeatheringProfile(0.45f, 0.75f, 0.25f, 0.68f, 1.00f, 0.55f, 0.35f, 1.0f) },
                { "roof",         new WeatheringProfile(0.25f, 0.60f, 0.55f, 0.72f, 1.00f, 0.48f, 1.00f, 0.0f) },
                // Tôn/thép sơn + rào: .mat gốc là URP Lit (metallic ~0,9 từ mặt nạ → đen khi khuất nắng); vào PuddleLit
                // thì shader chặn metallic (TT_KIND_METAL).
                { "metal",        new WeatheringProfile(0.60f, 0.80f, 0.60f, 0.20f, 0.80f, 0.70f, 0.00f, 0.0f) },
                { "container",    new WeatheringProfile(0.55f, 0.80f, 0.60f, 0.20f, 0.70f, 0.70f, 0.00f, 0.0f) },
                { "hull",         new WeatheringProfile(0.40f, 0.80f, 0.55f, 0.20f, 0.60f, 0.50f, 0.00f, 0.0f) },
                { "fence",        new WeatheringProfile(0.50f, 0.60f, 0.30f, 0.20f, 0.60f, 0.40f, 0.00f, 0.0f) },
                // Bao cát: chỉ bám đất hàng dưới và loang mảng; không vệt nước, rêu, sờn cạnh hộp, vũng.
                { "sandbag",      new WeatheringProfile(0.95f, 0.60f, 0.00f, 0.00f, 0.55f, 0.00f, 0.00f, 0.0f) },
            };

        internal static bool TryGetWeatheringProfile(string matKey, out WeatheringProfile profile)
        {
            if (!string.IsNullOrEmpty(matKey) && WeatheringProfiles.TryGetValue(matKey, out profile))
            {
                return true;
            }
            profile = default;
            return false;
        }

        internal static void ApplyWeatheringProfile(Material mat, string matKey)
        {
            if (mat == null || !TryGetWeatheringProfile(matKey, out WeatheringProfile p))
            {
                return;
            }
            if (mat.HasProperty("_TT_DirtStrength")) mat.SetFloat("_TT_DirtStrength", p.DirtStrength);
            if (mat.HasProperty("_TT_DirtHeight")) mat.SetFloat("_TT_DirtHeight", p.DirtHeight);
            if (mat.HasProperty("_TT_StreakStrength")) mat.SetFloat("_TT_StreakStrength", p.StreakStrength);
            if (mat.HasProperty("_TT_MossStrength")) mat.SetFloat("_TT_MossStrength", p.MossStrength);
            if (mat.HasProperty("_TT_MacroStrength")) mat.SetFloat("_TT_MacroStrength", p.MacroStrength);
            if (mat.HasProperty("_TT_EdgeWear")) mat.SetFloat("_TT_EdgeWear", p.EdgeWear);
            if (mat.HasProperty("_TT_RoofWeather")) mat.SetFloat("_TT_RoofWeather", p.RoofWeather);
            if (mat.HasProperty("_TT_PuddleAccept")) mat.SetFloat("_TT_PuddleAccept", p.PuddleAccept);
        }

        private static bool MatchesWeatheringProfile(Material mat, in WeatheringProfile p)
        {
            const float eps = 1e-3f;
            return mat.HasProperty("_TT_DirtStrength") && Mathf.Abs(mat.GetFloat("_TT_DirtStrength") - p.DirtStrength) < eps
                && mat.HasProperty("_TT_DirtHeight") && Mathf.Abs(mat.GetFloat("_TT_DirtHeight") - p.DirtHeight) < eps
                && mat.HasProperty("_TT_StreakStrength") && Mathf.Abs(mat.GetFloat("_TT_StreakStrength") - p.StreakStrength) < eps
                && mat.HasProperty("_TT_MossStrength") && Mathf.Abs(mat.GetFloat("_TT_MossStrength") - p.MossStrength) < eps
                && mat.HasProperty("_TT_MacroStrength") && Mathf.Abs(mat.GetFloat("_TT_MacroStrength") - p.MacroStrength) < eps
                && mat.HasProperty("_TT_EdgeWear") && Mathf.Abs(mat.GetFloat("_TT_EdgeWear") - p.EdgeWear) < eps
                && mat.HasProperty("_TT_RoofWeather") && Mathf.Abs(mat.GetFloat("_TT_RoofWeather") - p.RoofWeather) < eps
                && mat.HasProperty("_TT_PuddleAccept") && Mathf.Abs(mat.GetFloat("_TT_PuddleAccept") - p.PuddleAccept) < eps;
        }

        private static Material EnsureWeatheringMaterial(
            Material source,
            string matKey,
            in WeatheringProfile profile,
            LoadedMap loaded)
        {
            if (source == null)
            {
                return null;
            }

            bool isPuddleLit = source.shader != null && source.shader.name == PuddleLitShaderName;
            if (isPuddleLit && MatchesWeatheringProfile(source, in profile))
            {
                return source;
            }

            Shader puddleLit = isPuddleLit ? source.shader : (ShaderLibrary.Find(PuddleLitShaderName) ?? source.shader);
            Material copy = new Material(source)
            {
                name = source.name,
                enableInstancing = true,
            };
            if (!isPuddleLit && puddleLit != null)
            {
                int queue = copy.renderQueue;
                copy.shader = puddleLit;
                copy.renderQueue = queue;
            }
            ApplyWeatheringProfile(copy, matKey);
            // Vân tôn là vân kim loại trần, tối và ngả nâu gỉ; sơn lên thì phải trung tính, sáng gần màu web.
            if (matKey == "metal" || matKey == "container")
            {
                copy.SetColor("_BaseColor", copy.GetColor("_BaseColor") * PaintedGain(matKey));
            }
            loaded?.TrackAsset(copy);
            return copy;
        }

        /// <summary>
        /// Vật liệu của từng khối: vật liệu gốc theo chất liệu (vân PBR), và bản sao có màu tint riêng của web (xem TintedBaseColor)
        /// (cùng texture, khác _BaseColor). Màu trùng màu gốc thì dùng chung vật liệu gốc.
        /// </summary>
        internal sealed class BoxMaterialCache
        {
            private const int GroundHeightRes = 256;
            private static readonly int GroundHeightId = Shader.PropertyToID("_TT_GroundHeight");
            private static readonly int GroundRectId = Shader.PropertyToID("_TT_GroundRect");
            private static TerrainData _lastGroundTerrainData;
            private static Texture2D _lastGroundTex;
            private static Vector4 _lastGroundRect;

            private readonly Shader _shader;
            private readonly MapVisualOptions _options;
            private readonly LoadedMap _loaded;
            private readonly Dictionary<string, Material> _base = new Dictionary<string, Material>(StringComparer.Ordinal);
            private readonly Dictionary<(string, string), Material> _tinted = new Dictionary<(string, string), Material>();

            public BoxMaterialCache(Shader shader, MapVisualOptions options, LoadedMap loaded)
            {
                _shader = shader;
                _options = options;
                _loaded = loaded;
                EnsureGroundHeightGlobal(loaded);
            }

            // Nướng độ cao mặt đất 256×256 để shader khối tính bẩn chân tường theo độ cao trên mặt đất thật của từng vị trí.
            internal static void EnsureGroundHeightGlobal(LoadedMap loaded)
            {
                if (loaded == null || loaded.TerrainData == null || loaded.Terrain == null)
                {
                    return;
                }
                TerrainData td = loaded.TerrainData;
                Vector3 tp = loaded.Terrain.transform.position;
                Vector4 rect = new Vector4(tp.x, tp.z, 1f / Mathf.Max(td.size.x, 1e-3f), 1f / Mathf.Max(td.size.z, 1e-3f));
                if (_lastGroundTex != null && ReferenceEquals(_lastGroundTerrainData, td))
                {
                    Shader.SetGlobalTexture(GroundHeightId, _lastGroundTex);
                    Shader.SetGlobalVector(GroundRectId, _lastGroundRect);
                    return;
                }

                int res = GroundHeightRes;
                float[] heights = new float[res * res];
                for (int z = 0; z < res; z++)
                {
                    float nz = (z + 0.5f) / res;
                    int row = z * res;
                    for (int x = 0; x < res; x++)
                    {
                        heights[row + x] = td.GetInterpolatedHeight((x + 0.5f) / res, nz) + tp.y;
                    }
                }

                var tex = new Texture2D(res, res, TextureFormat.RFloat, false, true)
                {
                    name = "TT_GroundHeight",
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear,
                    hideFlags = HideFlags.DontSave,
                };
                tex.SetPixelData(heights, 0);
                tex.Apply(false, true);
                loaded.TrackAsset(tex);
                _lastGroundTerrainData = td;
                _lastGroundTex = tex;
                _lastGroundRect = rect;
                Shader.SetGlobalTexture(GroundHeightId, tex);
                Shader.SetGlobalVector(GroundRectId, rect);
            }

            public Material Get(string matKey, string tint)
            {
                if (!_base.TryGetValue(matKey, out Material baseMat))
                {
                    baseMat = GetSharedBoxMaterial(matKey, _shader, _options, _loaded);
                    _base[matKey] = baseMat;
                }

                if (baseMat == null || string.IsNullOrEmpty(tint) || !ColorUtility.TryParseHtmlString(tint, out Color tintColor))
                {
                    return baseMat;
                }
                Color baseColor = baseMat.GetColor("_BaseColor");
                Color color = TintedBaseColor(matKey, baseColor, tintColor);
                if (color == baseColor)
                {
                    return baseMat;
                }

                if (!_tinted.TryGetValue((matKey, tint), out Material mat))
                {
                    mat = new Material(baseMat)
                    {
                        name = $"Box_{matKey}_{tint}",
                        enableInstancing = true,
                    };
                    mat.SetColor("_BaseColor", color);
                    if (_options?.BoxShader == null)
                    {
                        ApplyWeatheringProfile(mat, matKey);
                    }
                    _loaded?.TrackAsset(mat);
                    _tinted[(matKey, tint)] = mat;
                }
                return mat;
            }
        }

        internal static Material GetSharedBoxMaterial(
            string matKey,
            Shader shader,
            MapVisualOptions options,
            LoadedMap loaded)
        {
            bool customBoxShader = options?.BoxShader != null;
            bool hasProfile = TryGetWeatheringProfile(matKey, out WeatheringProfile profile);

            if (options?.BoxMaterials != null && options.BoxMaterials.TryGetValue(matKey, out Material optMat) && optMat != null)
            {
                return customBoxShader || !hasProfile
                    ? optMat
                    : EnsureWeatheringMaterial(optMat, matKey, in profile, loaded);
            }

#if UNITY_EDITOR
            if (!customBoxShader)
            {
                // Vật liệu vân đã tạo sẵn (Assets/Materials/Surfaces). Bản build dùng artLibrary.SurfaceMap().
                Material assetMat = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>($"Assets/Materials/Surfaces/{matKey}.mat");
                if (assetMat != null)
                {
                    return hasProfile
                        ? EnsureWeatheringMaterial(assetMat, matKey, in profile, loaded)
                        : assetMat;
                }
            }
#endif

            Shader effectiveShader = customBoxShader
                ? shader
                : (hasProfile
                    ? (ShaderLibrary.Find(PuddleLitShaderName) ?? shader)
                    : shader);
            if (effectiveShader == null)
            {
                return null;
            }

            MatStyle style = MaterialStyles.TryGetValue(matKey, out MatStyle s)
                ? s
                : new MatStyle("#A19D95", 0.1f, 0f);

            Material mat = new Material(effectiveShader)
            {
                name = $"RuntimeBox_{matKey}",
                enableInstancing = true,
            };
            mat.SetColor("_BaseColor", style.DefaultColor);
            mat.SetFloat("_Smoothness", style.Smoothness);
            mat.SetFloat("_Metallic", style.Metallic);
            if (!customBoxShader)
            {
                ApplyWeatheringProfile(mat, matKey);
            }
            loaded?.TrackAsset(mat);
            return mat;
        }

        private static int CreateBoxColliders(Transform collidersRoot, BoxPlacement[] boxes, LoadedMap loaded)
        {
            int worldLayer = LayerMask.NameToLayer("World");
            if (worldLayer >= 0)
            {
                collidersRoot.gameObject.layer = worldLayer;
            }

            if (boxes == null || boxes.Length == 0)
            {
                loaded.SetBoxColliders(new Dictionary<Collider, int>(), Array.Empty<BoxCollider>());
                return 0;
            }

            var colliderMap = new Dictionary<Collider, int>(boxes.Length);
            var colliderArray = new BoxCollider[boxes.Length];

            for (int i = 0; i < boxes.Length; i++)
            {
                BoxPlacement b = boxes[i];
                GameObject go = new GameObject($"Col_{i}");
                if (worldLayer >= 0)
                {
                    go.layer = worldLayer;
                }
                go.transform.SetParent(collidersRoot, false);
                go.transform.localPosition = new Vector3(-b.x, b.y, b.z);
                go.transform.localRotation = BoxRotation(b);
                go.transform.localScale = Vector3.one;

                BoxCollider bc = go.AddComponent<BoxCollider>();
                bc.size = new Vector3(b.w, b.h, b.d);
                bc.enabled = b.solid;

                BoxColliderRef colRef = go.AddComponent<BoxColliderRef>();
                colRef.Initialize(i);

                colliderMap[bc] = i;
                colliderArray[i] = bc;
            }

            loaded.SetBoxColliders(colliderMap, colliderArray);
            return boxes.Length;
        }

        private static int CreateFlags(Transform flagsRoot, FlagPlacement[] flags, MapVisualOptions options, LoadedMap loaded)
        {
            if (flags == null || flags.Length == 0)
            {
                return 0;
            }

            Shader litShader = options?.BoxShader ?? ShaderLibrary.ResolveLit();
            Material poleMat = options?.FlagPoleMaterial;
            if (poleMat == null && litShader != null)
            {
                poleMat = new Material(litShader);
                poleMat.SetColor("_BaseColor", new Color(0.28f, 0.30f, 0.32f));
                poleMat.SetFloat("_Smoothness", 0.5f);
                poleMat.SetFloat("_Metallic", 0.7f);
                loaded.TrackAsset(poleMat);
            }

            Material bannerMat = options?.FlagBannerMaterial;
            if (bannerMat == null && litShader != null)
            {
                bannerMat = new Material(litShader);
                bannerMat.SetColor("_BaseColor", new Color(0.92f, 0.58f, 0.14f));
                bannerMat.SetFloat("_Smoothness", 0.25f);
                bannerMat.SetFloat("_Metallic", 0f);
                loaded.TrackAsset(bannerMat);
            }

            foreach (FlagPlacement f in flags)
            {
                GameObject flagGo = new GameObject(string.IsNullOrEmpty(f.id) ? "Flag" : f.id);
                flagGo.transform.SetParent(flagsRoot, false);
                flagGo.transform.position = new Vector3(-f.x, f.y, f.z);

                GameObject pole = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                pole.name = "Pole";
                pole.transform.SetParent(flagGo.transform, false);
                pole.transform.localPosition = new Vector3(0f, 3f, 0f);
                pole.transform.localScale = new Vector3(0.16f, 3f, 0.16f);
                DestroyCollider(pole.GetComponent<Collider>());
                if (poleMat != null)
                {
                    pole.GetComponent<MeshRenderer>().sharedMaterial = poleMat;
                }

                GameObject banner = GameObject.CreatePrimitive(PrimitiveType.Cube);
                banner.name = "Banner";
                banner.transform.SetParent(flagGo.transform, false);
                banner.transform.localPosition = new Vector3(0.9f, 5.2f, 0f);
                banner.transform.localScale = new Vector3(1.8f, 1.0f, 0.16f);
                DestroyCollider(banner.GetComponent<Collider>());
                if (bannerMat != null)
                {
                    banner.GetComponent<MeshRenderer>().sharedMaterial = bannerMat;
                }

                // Khối thoi trên đỉnh cột: chỉ cờ đang mở có (nhận ra bằng hình, không chỉ bằng màu).
                GameObject marker = GameObject.CreatePrimitive(PrimitiveType.Cube);
                marker.name = "OpenMarker";
                marker.transform.SetParent(flagGo.transform, false);
                marker.transform.localPosition = new Vector3(0f, 7.4f, 0f);
                marker.transform.localRotation = Quaternion.Euler(45f, 0f, 45f);
                marker.transform.localScale = Vector3.one * 0.7f;
                DestroyCollider(marker.GetComponent<Collider>());
                if (bannerMat != null)
                {
                    marker.GetComponent<MeshRenderer>().sharedMaterial = bannerMat;
                }
            }

            return flags.Length;
        }

        /// <summary>Cờ mặt trận trong thế giới: khoá thì treo rủ lưng chừng cột và mất khối thoi trên đỉnh.</summary>
        public static void SetFlagOpen(Transform flag, bool open)
        {
            Transform banner = flag.Find("Banner");
            if (banner != null) banner.localPosition = new Vector3(0.9f, open ? 5.2f : 2.2f, 0f);
            Transform marker = flag.Find("OpenMarker");
            if (marker != null && marker.gameObject.activeSelf != open) marker.gameObject.SetActive(open);
        }

        private static void DestroyCollider(Collider col)
        {
            if (col == null)
            {
                return;
            }
            if (Application.isPlaying)
            {
                UnityEngine.Object.Destroy(col);
            }
            else
            {
                UnityEngine.Object.DestroyImmediate(col);
            }
        }
    }
}
