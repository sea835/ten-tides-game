using System;
using System.Collections.Generic;
using System.IO;
using TenTides.Core.MapGen;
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

        private static readonly Vector3[] CubeFaceNormals =
        {
            Vector3.up,
            Vector3.down,
            Vector3.forward,
            Vector3.back,
            Vector3.right,
            Vector3.left,
        };

        private static readonly Vector3[,] CubeFaceCorners =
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
                    loaded.Vegetation = MapVegetation.Build(root.transform, scatter, meta, terrain, effectiveSeed, loaded, Shader.Find(MapVegetation.ShaderName));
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
                loaded.BoxRendererCount = CreateMergedBoxes(boxesRoot, meta, placements.boxes, options, loaded);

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
            terrain.drawInstanced = true;
            terrain.heightmapPixelError = 5f;
            terrain.basemapDistance = 500f;

            Material terrainMat = options?.TerrainMaterial;
            if (terrainMat == null)
            {
                Shader terrainShader = Shader.Find("Universal Render Pipeline/Terrain/Lit");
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
            if (waterMat == null)
            {
                Shader litShader = options?.BoxShader ?? Shader.Find("Universal Render Pipeline/Lit");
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
            return waterGo;
        }

        public static Quaternion BoxRotation(BoxPlacement b)
        {
            return Quaternion.Euler(b.pitch * Mathf.Rad2Deg, -b.rot * Mathf.Rad2Deg, -b.roll * Mathf.Rad2Deg);
        }

        private static int CreateMergedBoxes(
            Transform boxesRoot,
            MapMeta meta,
            BoxPlacement[] boxes,
            MapVisualOptions options,
            LoadedMap loaded)
        {
            if (boxes == null || boxes.Length == 0)
            {
                return 0;
            }

            float half = meta != null && meta.half > 0f ? meta.half : 240f;

            var colorList = new List<Color32>();
            var colorToIdx = new Dictionary<uint, int>();

            int GetColorIndex(string matKey, string tintHex)
            {
                Color32 c32 = ResolveBoxColor(matKey, tintHex);
                uint key = ((uint)c32.r << 16) | ((uint)c32.g << 8) | c32.b;
                if (!colorToIdx.TryGetValue(key, out int idx))
                {
                    idx = colorList.Count;
                    colorList.Add(c32);
                    colorToIdx[key] = idx;
                }
                return idx;
            }

            var chunks = new Dictionary<(int cx, int cz, string mat), List<(BoxPlacement box, int colorIdx)>>();
            var uniqueMats = new HashSet<string>(StringComparer.Ordinal);

            for (int i = 0; i < boxes.Length; i++)
            {
                BoxPlacement b = boxes[i];
                string matKey = string.IsNullOrEmpty(b.mat) ? "concrete" : b.mat;
                uniqueMats.Add(matKey);

                float ux = -b.x;
                float uz = b.z;
                int cx = Mathf.FloorToInt((ux + half) / ChunkSize);
                int cz = Mathf.FloorToInt((uz + half) / ChunkSize);

                int cIdx = GetColorIndex(matKey, b.tint);
                var key = (cx, cz, matKey);
                if (!chunks.TryGetValue(key, out var list))
                {
                    list = new List<(BoxPlacement, int)>();
                    chunks[key] = list;
                }
                list.Add((b, cIdx));
            }

            Texture2D paletteTex = CreateBoxPaletteTexture(colorList, out int texSize);
            loaded.TrackAsset(paletteTex);

            MaterialPropertyBlock mpb = new MaterialPropertyBlock();
            mpb.SetTexture("_BaseMap", paletteTex);
            mpb.SetColor("_BaseColor", Color.white);

            Shader boxShader = options?.BoxShader ?? Shader.Find("Universal Render Pipeline/Lit");
            var matCache = new Dictionary<string, Material>(StringComparer.Ordinal);
            foreach (string matKey in uniqueMats)
            {
                matCache[matKey] = GetSharedBoxMaterial(matKey, boxShader, options, loaded);
            }

            int rendererCount = 0;
            foreach (var kvp in chunks)
            {
                (int cx, int cz, string matKey) = kvp.Key;
                List<(BoxPlacement box, int colorIdx)> items = kvp.Value;

                float cellOriginX = -half + (cx + 0.5f) * ChunkSize;
                float cellOriginZ = -half + (cz + 0.5f) * ChunkSize;
                Vector3 chunkOrigin = new Vector3(cellOriginX, 0f, cellOriginZ);

                Mesh chunkMesh = BuildBoxChunkMesh(
                    $"Boxes_{cx}_{cz}_{matKey}",
                    chunkOrigin,
                    items,
                    colorList,
                    texSize);
                loaded.TrackAsset(chunkMesh);

                GameObject go = new GameObject($"Cell_{cx}_{cz}_{matKey}");
                go.transform.SetParent(boxesRoot, false);
                go.transform.localPosition = chunkOrigin;

                MeshFilter mf = go.AddComponent<MeshFilter>();
                mf.sharedMesh = chunkMesh;

                MeshRenderer mr = go.AddComponent<MeshRenderer>();
                if (matCache.TryGetValue(matKey, out Material mat) && mat != null)
                {
                    mr.sharedMaterial = mat;
                }
                mr.SetPropertyBlock(mpb);
                mr.shadowCastingMode = (matKey == "road" || matKey == "sign" || matKey == "fence")
                    ? ShadowCastingMode.Off
                    : ShadowCastingMode.On;

                rendererCount++;
            }

            return rendererCount;
        }

        private static Color32 ResolveBoxColor(string matKey, string tintHex)
        {
            MatStyle style = MaterialStyles.TryGetValue(matKey, out MatStyle s)
                ? s
                : new MatStyle("#A19D95", 0.1f, 0f);

            Color resolved = style.DefaultColor;
            if (!string.IsNullOrEmpty(tintHex))
            {
                bool brickWhite = matKey == "brick" && string.Equals(tintHex, "#ffffff", StringComparison.OrdinalIgnoreCase);
                if (!brickWhite && ColorUtility.TryParseHtmlString(tintHex, out Color parsed))
                {
                    resolved = parsed;
                }
            }

            return resolved;
        }

        private static Texture2D CreateBoxPaletteTexture(List<Color32> colors, out int texSize)
        {
            texSize = 16;
            while (texSize * texSize < colors.Count)
            {
                texSize *= 2;
            }

            Texture2D tex = new Texture2D(texSize, texSize, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                name = "BoxTintPalette",
            };

            Color32[] pixels = new Color32[texSize * texSize];
            Color32 white = new Color32(255, 255, 255, 255);
            for (int i = 0; i < pixels.Length; i++)
            {
                pixels[i] = i < colors.Count ? colors[i] : white;
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, false);
            return tex;
        }

        private static Mesh BuildBoxChunkMesh(
            string meshName,
            Vector3 chunkOrigin,
            List<(BoxPlacement box, int colorIdx)> items,
            List<Color32> colorList,
            int texSize)
        {
            int boxCount = items.Count;
            int vertCount = boxCount * 24;
            Vector3[] verts = new Vector3[vertCount];
            Vector3[] norms = new Vector3[vertCount];
            Vector2[] uvs = new Vector2[vertCount];
            Color32[] colors = new Color32[vertCount];
            int[] tris = new int[boxCount * 36];

            int vBase = 0;
            int tBase = 0;

            for (int bIdx = 0; bIdx < boxCount; bIdx++)
            {
                (BoxPlacement b, int colorIdx) = items[bIdx];
                Vector3 localCenter = new Vector3(-b.x, b.y, b.z) - chunkOrigin;
                Quaternion rot = BoxRotation(b);
                Vector3 size = new Vector3(b.w, b.h, b.d);

                int px = colorIdx % texSize;
                int py = colorIdx / texSize;
                Vector2 uv = new Vector2((px + 0.5f) / texSize, (py + 0.5f) / texSize);
                Color32 vertColor = colorList[colorIdx];

                for (int f = 0; f < 6; f++)
                {
                    Vector3 worldNorm = rot * CubeFaceNormals[f];
                    for (int c = 0; c < 4; c++)
                    {
                        Vector3 corner = Vector3.Scale(CubeFaceCorners[f, c], size);
                        verts[vBase + c] = localCenter + rot * corner;
                        norms[vBase + c] = worldNorm;
                        uvs[vBase + c] = uv;
                        colors[vBase + c] = vertColor;
                    }

                    tris[tBase + 0] = vBase + 0;
                    tris[tBase + 1] = vBase + 1;
                    tris[tBase + 2] = vBase + 2;
                    tris[tBase + 3] = vBase + 0;
                    tris[tBase + 4] = vBase + 2;
                    tris[tBase + 5] = vBase + 3;

                    vBase += 4;
                    tBase += 6;
                }
            }

            Mesh mesh = new Mesh { name = meshName };
            if (vertCount > 65535)
            {
                mesh.indexFormat = IndexFormat.UInt32;
            }
            mesh.vertices = verts;
            mesh.normals = norms;
            mesh.uv = uvs;
            mesh.colors32 = colors;
            mesh.triangles = tris;
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Material GetSharedBoxMaterial(
            string matKey,
            Shader shader,
            MapVisualOptions options,
            LoadedMap loaded)
        {
            if (options?.BoxMaterials != null && options.BoxMaterials.TryGetValue(matKey, out Material optMat) && optMat != null)
            {
                return optMat;
            }

#if UNITY_EDITOR
            Material assetMat = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>($"Assets/Materials/Map/Box_{matKey}.mat");
            if (assetMat != null)
            {
                return assetMat;
            }
#endif

            if (shader == null)
            {
                return null;
            }

            MatStyle style = MaterialStyles.TryGetValue(matKey, out MatStyle s)
                ? s
                : new MatStyle("#A19D95", 0.1f, 0f);

            Material mat = new Material(shader)
            {
                name = $"RuntimeBox_{matKey}",
                enableInstancing = true,
            };
            mat.SetColor("_BaseColor", style.DefaultColor);
            mat.SetFloat("_Smoothness", style.Smoothness);
            mat.SetFloat("_Metallic", style.Metallic);
            loaded.TrackAsset(mat);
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

            Shader litShader = options?.BoxShader ?? Shader.Find("Universal Render Pipeline/Lit");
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
            }

            return flags.Length;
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
