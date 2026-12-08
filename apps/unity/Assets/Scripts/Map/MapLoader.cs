using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

namespace TenTides.Map
{
    public sealed class MapVisualOptions
    {
        public Material TerrainMaterial;
        public TerrainLayer GroundLayer;
        public Material WaterMaterial;
        public GameObject TreePrefab;
        public Shader BoxShader;
        public Material FlagPoleMaterial;
        public Material FlagBannerMaterial;
    }

    public sealed class LoadedMap : IDisposable
    {
        private readonly List<UnityEngine.Object> _ownedAssets = new List<UnityEngine.Object>();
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
        public Transform FlagsRoot { get; internal set; }
        public GameObject WaterObject { get; internal set; }
        public int BoxCount { get; internal set; }
        public int FlagCount { get; internal set; }
        public int TreeCount { get; internal set; }
        public bool SeedDependentSkipped { get; internal set; }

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
            _ownedAssets.Clear();
            Terrain = null;
            TerrainData = null;
            BoxesRoot = null;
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

        private static readonly Dictionary<string, MatStyle> MaterialStyles = new Dictionary<string, MatStyle>
        {
            { "concrete",  new MatStyle("#A19D95", 0.08f, 0.00f) },
            { "plaster",   new MatStyle("#D8D2C4", 0.10f, 0.00f) },
            { "brick",     new MatStyle("#9A4A36", 0.08f, 0.00f) },
            { "metal",     new MatStyle("#8A8F94", 0.45f, 0.35f) },
            { "container", new MatStyle("#3F6878", 0.40f, 0.30f) },
            { "wood",      new MatStyle("#8A6A44", 0.12f, 0.00f) },
            { "stone",     new MatStyle("#9A948A", 0.05f, 0.00f) },
            { "sandbag",   new MatStyle("#A8966B", 0.05f, 0.00f) },
            { "road",      new MatStyle("#E8E0C0", 0.25f, 0.00f) },
            { "hull",      new MatStyle("#6E1F1A", 0.40f, 0.30f) },
            { "rust",      new MatStyle("#6E4A32", 0.12f, 0.20f) },
            { "sign",      new MatStyle("#FFFFFF", 0.35f, 0.00f) },
            { "fence",     new MatStyle("#8A8A8A", 0.50f, 0.60f) },
            { "roof",      new MatStyle("#8C4A3A", 0.18f, 0.00f) },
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
            if (!MapCatalog.IsSupportedWarMap(mapId))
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

                bool seedMatches = effectiveSeed == placements.seed;
                int treeCount = 0;
                if (seedMatches && options?.TreePrefab != null && placements.trees != null && placements.trees.Length > 0)
                {
                    treeCount = ApplyTrees(terrainData, meta, placements.trees, options.TreePrefab);
                }
                else if (!seedMatches)
                {
                    loaded.SeedDependentSkipped = true;
                }
                loaded.TreeCount = treeCount;

                Terrain terrain = CreateTerrainObject(root.transform, terrainData, meta, options, loaded);
                loaded.Terrain = terrain;

                loaded.WaterObject = CreateWater(root.transform, meta, options, loaded);

                Transform boxesRoot = new GameObject("Boxes").transform;
                boxesRoot.SetParent(root.transform, false);
                loaded.BoxesRoot = boxesRoot;
                loaded.BoxCount = CreateBoxes(boxesRoot, placements.boxes, options, loaded);

                Transform flagsRoot = new GameObject("Flags").transform;
                flagsRoot.SetParent(root.transform, false);
                loaded.FlagsRoot = flagsRoot;
                loaded.FlagCount = CreateFlags(flagsRoot, placements.flags, options, loaded);

                Debug.Log($"[Map] loaded {normalizedId} seed={effectiveSeed} boxes={loaded.BoxCount}");
                if (loaded.SeedDependentSkipped)
                {
                    Debug.Log($"[Map] seed={effectiveSeed} != placements seed={placements.seed}; skipped seed-dependent trees/tallGrass/clutter/mines.");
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

        private static int ApplyTrees(TerrainData terrainData, MapMeta meta, TreePlacement[] trees, GameObject treePrefab)
        {
            terrainData.treePrototypes = new[]
            {
                new TreePrototype { prefab = treePrefab, bendFactor = 0f }
            };
            terrainData.RefreshPrototypes();

            Vector3 tPos = meta.unity.terrainPosition.ToVector3();
            Vector3 tSize = meta.unity.terrainSize.ToVector3();
            TreeInstance[] instances = new TreeInstance[trees.Length];

            for (int k = 0; k < trees.Length; k++)
            {
                TreePlacement t = trees[k];
                float nx = Mathf.Clamp01((-t.x - tPos.x) / tSize.x);
                float nz = Mathf.Clamp01((t.z - tPos.z) / tSize.z);
                float ny = Mathf.Clamp01((t.y - tPos.y) / tSize.y);
                float h = Mathf.Max(0.5f, t.height);

                instances[k] = new TreeInstance
                {
                    position = new Vector3(nx, ny, nz),
                    prototypeIndex = 0,
                    widthScale = h,
                    heightScale = h,
                    rotation = (k * 1.6180339f) % (Mathf.PI * 2f),
                    color = Color.white,
                    lightmapColor = Color.white,
                };
            }

            terrainData.SetTreeInstances(instances, snapToHeightmap: true);
            return trees.Length;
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
            terrain.treeDistance = 700f;
            terrain.treeBillboardDistance = 600f;
            terrain.treeMaximumFullLODCount = 2000;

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

        private static int CreateBoxes(Transform boxesRoot, BoxPlacement[] boxes, MapVisualOptions options, LoadedMap loaded)
        {
            if (boxes == null || boxes.Length == 0)
            {
                return 0;
            }

            Mesh cubeMesh = GetSharedCubeMesh(loaded);
            Shader boxShader = options?.BoxShader ?? Shader.Find("Universal Render Pipeline/Lit");
            var matCache = new Dictionary<(string mat, uint colorKey), Material>();

            for (int i = 0; i < boxes.Length; i++)
            {
                BoxPlacement b = boxes[i];
                string matKey = string.IsNullOrEmpty(b.mat) ? "concrete" : b.mat;

                GameObject go = new GameObject($"Box_{i}_{matKey}");
                go.transform.SetParent(boxesRoot, false);
                go.transform.localPosition = new Vector3(-b.x, b.y, b.z);
                go.transform.localRotation = Quaternion.Euler(b.pitch * Mathf.Rad2Deg, -b.rot * Mathf.Rad2Deg, 0f);
                go.transform.localScale = new Vector3(b.w, b.h, b.d);

                MeshFilter mf = go.AddComponent<MeshFilter>();
                mf.sharedMesh = cubeMesh;

                MeshRenderer mr = go.AddComponent<MeshRenderer>();
                Material mat = GetOrCreateBoxMaterial(matKey, b.tint, boxShader, matCache, loaded);
                if (mat != null)
                {
                    mr.sharedMaterial = mat;
                }

                BoxCollider bc = go.AddComponent<BoxCollider>();
                bc.enabled = b.solid;
            }

            return boxes.Length;
        }

        private static Mesh GetSharedCubeMesh(LoadedMap loaded)
        {
            GameObject temp = GameObject.CreatePrimitive(PrimitiveType.Cube);
            MeshFilter mf = temp.GetComponent<MeshFilter>();
            Mesh source = mf != null ? mf.sharedMesh : null;
            if (Application.isPlaying)
            {
                UnityEngine.Object.Destroy(temp);
            }
            else
            {
                UnityEngine.Object.DestroyImmediate(temp);
            }

            if (source != null)
            {
                return source;
            }

            Mesh fallback = new Mesh { name = "FallbackCube" };
            loaded.TrackAsset(fallback);
            return fallback;
        }

        private static Material GetOrCreateBoxMaterial(
            string matKey,
            string tintHex,
            Shader shader,
            Dictionary<(string mat, uint colorKey), Material> cache,
            LoadedMap loaded)
        {
            if (shader == null)
            {
                return null;
            }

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

            Color32 c32 = resolved;
            uint colorKey = ((uint)c32.r << 16) | ((uint)c32.g << 8) | c32.b;
            var cacheKey = (matKey, colorKey);
            if (cache.TryGetValue(cacheKey, out Material cached))
            {
                return cached;
            }

            Material mat = new Material(shader)
            {
                enableInstancing = true,
            };
            mat.SetColor("_BaseColor", resolved);
            mat.SetFloat("_Smoothness", style.Smoothness);
            mat.SetFloat("_Metallic", style.Metallic);
            cache[cacheKey] = mat;
            loaded.TrackAsset(mat);
            return mat;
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
