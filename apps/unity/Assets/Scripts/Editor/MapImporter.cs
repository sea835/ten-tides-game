using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using TenTides.Bench;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace TenTides.EditorTools
{
    public static class MapImporter
    {
        private const string FrontierMapFolder = "Assets/StreamingAssets/Maps/frontier_1";
        private const string FrontierScenePath = "Assets/Scenes/P0_Battle.unity";
        private const float BoxCellSize = 64f;

        #region JSON DTOs

        [Serializable]
        private class Vec2XZ
        {
            public float x;
            public float z;
        }

        [Serializable]
        private class Vec3Json
        {
            public float x;
            public float y;
            public float z;

            public Vector3 ToVector3() => new Vector3(x, y, z);
        }

        [Serializable]
        private class HeightmapMeta
        {
            public string file;
            public int resolution;
            public float spacing;
        }

        [Serializable]
        private class UnityMeta
        {
            public Vec3Json terrainPosition;
            public Vec3Json terrainSize;
            public int heightmapResolution;
        }

        [Serializable]
        private class MapMeta
        {
            public string mapId;
            public string mapName;
            public int seed;
            public string biome;
            public Vec2XZ size;
            public float half;
            public Vec2XZ origin;
            public HeightmapMeta heightmap;
            public float minHeight;
            public float maxHeight;
            public float seaLevel;
            public UnityMeta unity;
        }

        [Serializable]
        private class BoxPlacement
        {
            public float x;
            public float y;
            public float z;
            public float w;
            public float h;
            public float d;
            public float rot;
            public float pitch;
            public string mat;
            public string tint;
            public bool solid;
        }

        [Serializable]
        private class FlagPlacement
        {
            public string id;
            public string name;
            public float x;
            public float y;
            public float z;
            public float r;
        }

        [Serializable]
        private class BasePlacement
        {
            public float x;
            public float y;
            public float z;
            public float face;
        }

        [Serializable]
        private class BasesPlacement
        {
            public BasePlacement blue;
            public BasePlacement red;
        }

        [Serializable]
        private class TreePlacement
        {
            public string id;
            public string kind;
            public float x;
            public float y;
            public float z;
            public float height;
            public float lean;
        }

        [Serializable]
        private class MapPlacements
        {
            public string mapId;
            public int seed;
            public BoxPlacement[] boxes;
            public FlagPlacement[] flags;
            public BasesPlacement bases;
            public TreePlacement[] trees;
        }

        #endregion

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

        [MenuItem("TenTides/Import Map/frontier_1")]
        public static void ImportFrontier1()
        {
            ImportMap(FrontierMapFolder, FrontierScenePath);
        }

        [MenuItem("TenTides/Verify Map/frontier_1 Heights")]
        public static void VerifyFrontier1Heights()
        {
            VerifyHeights(FrontierMapFolder);
        }

        /// <summary>
        /// Imports a map exported by `pnpm export:unity` into a Unity scene.
        /// </summary>
        public static void ImportMap(string mapFolderAssetPath, string sceneAssetPath = null)
        {
            if (string.IsNullOrEmpty(mapFolderAssetPath))
            {
                throw new ArgumentException("mapFolderAssetPath is required.");
            }

            mapFolderAssetPath = mapFolderAssetPath.TrimEnd('/');
            string mapKey = Path.GetFileName(mapFolderAssetPath);

            LoadMapData(mapFolderAssetPath, out MapMeta meta, out MapPlacements placements, out byte[] r16Bytes);

            EnsureDirectory("Assets/TerrainData");
            EnsureDirectory("Assets/Materials");
            EnsureDirectory("Assets/Scenes");

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            string meshesAssetPath = $"Assets/TerrainData/{mapKey}_meshes.asset";
            if (AssetDatabase.LoadMainAssetAtPath(meshesAssetPath) != null)
            {
                AssetDatabase.DeleteAsset(meshesAssetPath);
            }

            // 1. Water first so its mesh serves as the main asset in {mapKey}_meshes.asset
            GameObject waterGo = CreateWater(meta, meshesAssetPath);

            // 2. Terrain + Ground Layer + Trees
            GameObject treePrefab = CreateOrLoadTreePrefab();
            TerrainData terrainData = CreateOrUpdateTerrainData(mapKey, meta, r16Bytes, treePrefab, placements.trees);
            Terrain terrain = CreateTerrainObject(terrainData, meta);

            // 3. Boxes merged by (64m cell, mat)
            int boxMeshCount = CreateMergedBoxes(mapKey, meta, placements.boxes, meshesAssetPath, out int uniqueMatCount);

            // 4. Flags
            CreateFlags(placements.flags);

            // 5. Afternoon Directional Light + URP Default Volume
            CreateLightingAndVolume();

            // 6. FreeCam at blue base looking at nearest flag
            CreateFreeCam(placements);

            waterGo.transform.SetAsLastSibling();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            if (!string.IsNullOrEmpty(sceneAssetPath))
            {
                EditorSceneManager.SaveScene(scene, sceneAssetPath);
                Debug.Log($"[MapImporter] Imported '{mapKey}' -> saved scene '{sceneAssetPath}'. " +
                          $"Boxes={placements.boxes?.Length ?? 0} in {boxMeshCount} meshes ({uniqueMatCount} materials), " +
                          $"Trees={placements.trees?.Length ?? 0}, Flags={placements.flags?.Length ?? 0}.");
            }

            VerifyHeights(mapFolderAssetPath);
        }

        public static void VerifyHeights(string mapFolderAssetPath)
        {
            mapFolderAssetPath = mapFolderAssetPath.TrimEnd('/');
            string placementsText = File.ReadAllText(ToAbsolutePath($"{mapFolderAssetPath}/placements.json"));
            MapPlacements placements = JsonUtility.FromJson<MapPlacements>(placementsText);

            Terrain terrain = Terrain.activeTerrain != null
                ? Terrain.activeTerrain
                : UnityEngine.Object.FindFirstObjectByType<Terrain>();

            if (terrain == null)
            {
                Debug.LogError("[MapImporter] No active Terrain found in scene for height verification.");
                return;
            }

            float terrainBaseY = terrain.transform.position.y;
            var samples = new List<(string label, float webX, float webY, float webZ)>();

            if (placements.bases?.blue != null)
            {
                samples.Add(("Base Blue", placements.bases.blue.x, placements.bases.blue.y, placements.bases.blue.z));
            }
            if (placements.bases?.red != null)
            {
                samples.Add(("Base Red", placements.bases.red.x, placements.bases.red.y, placements.bases.red.z));
            }

            if (placements.flags != null)
            {
                foreach (string targetId in new[] { "A", "E", "G" })
                {
                    foreach (FlagPlacement f in placements.flags)
                    {
                        if (f.id == targetId)
                        {
                            samples.Add(($"Flag {f.id} ({f.name})", f.x, f.y, f.z));
                            break;
                        }
                    }
                }
            }

            int passed = 0;
            foreach (var s in samples)
            {
                Vector3 unityPos = new Vector3(-s.webX, 0f, s.webZ);
                float sampledY = terrain.SampleHeight(unityPos) + terrainBaseY;
                float diff = Mathf.Abs(sampledY - s.webY);
                bool ok = diff < 0.5f;
                if (ok) passed++;
                Debug.Log($"[MapImporter] Height | {s.label} | Unity=({unityPos.x:F2}, {unityPos.z:F2}) | Expected={s.webY:F3}m | Sampled={sampledY:F3}m | Diff={diff:F4}m | {(ok ? "PASS" : "FAIL")}");
            }

            string summary = $"[MapImporter] Height check summary: {passed}/{samples.Count} within 0.5m.";
            if (passed == samples.Count)
            {
                Debug.Log(summary);
            }
            else
            {
                Debug.LogWarning(summary);
            }
        }

        private static void LoadMapData(string mapFolderAssetPath, out MapMeta meta, out MapPlacements placements, out byte[] r16Bytes)
        {
            string metaPath = ToAbsolutePath($"{mapFolderAssetPath}/meta.json");
            string placementsPath = ToAbsolutePath($"{mapFolderAssetPath}/placements.json");

            if (!File.Exists(metaPath) || !File.Exists(placementsPath))
            {
                throw new FileNotFoundException($"Missing meta.json or placements.json in {mapFolderAssetPath}");
            }

            meta = JsonUtility.FromJson<MapMeta>(File.ReadAllText(metaPath));
            placements = JsonUtility.FromJson<MapPlacements>(File.ReadAllText(placementsPath));

            string r16Rel = string.IsNullOrEmpty(meta.heightmap?.file) ? "height.r16" : meta.heightmap.file;
            string r16Path = ToAbsolutePath($"{mapFolderAssetPath}/{r16Rel}");
            r16Bytes = File.ReadAllBytes(r16Path);

            int res = meta.unity.heightmapResolution;
            if (r16Bytes.Length != res * res * 2)
            {
                throw new InvalidDataException($"Expected {res * res * 2} bytes in {r16Path}, got {r16Bytes.Length}");
            }
        }

        private static TerrainData CreateOrUpdateTerrainData(
            string mapKey,
            MapMeta meta,
            byte[] r16Bytes,
            GameObject treePrefab,
            TreePlacement[] trees)
        {
            string terrainAssetPath = $"Assets/TerrainData/{mapKey}.asset";
            TerrainData terrainData = AssetDatabase.LoadAssetAtPath<TerrainData>(terrainAssetPath);
            bool isNew = terrainData == null;
            if (isNew)
            {
                terrainData = new TerrainData();
            }

            int res = meta.unity.heightmapResolution;
            terrainData.heightmapResolution = res;
            terrainData.size = meta.unity.terrainSize.ToVector3();

            float[,] heights = new float[res, res];
            for (int j = 0; j < res; j++)
            {
                int rowOffset = j * res;
                for (int c = 0; c < res; c++)
                {
                    // Ux = -x -> Unity column c corresponds to web column (res - 1 - c)
                    int i = res - 1 - c;
                    int byteIdx = (rowOffset + i) * 2;
                    ushort v = (ushort)(r16Bytes[byteIdx] | (r16Bytes[byteIdx + 1] << 8));
                    heights[j, c] = v / 65535f;
                }
            }
            terrainData.SetHeights(0, 0, heights);

            TerrainLayer groundLayer = CreateOrLoadGroundLayer(mapKey);
            terrainData.terrainLayers = new[] { groundLayer };

            terrainData.treePrototypes = new[]
            {
                new TreePrototype
                {
                    prefab = treePrefab,
                    bendFactor = 0f,
                }
            };
            terrainData.RefreshPrototypes();

            if (trees != null && trees.Length > 0)
            {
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
            }

            if (isNew)
            {
                AssetDatabase.CreateAsset(terrainData, terrainAssetPath);
            }
            else
            {
                EditorUtility.SetDirty(terrainData);
            }

            return terrainData;
        }

        private static Terrain CreateTerrainObject(TerrainData terrainData, MapMeta meta)
        {
            GameObject terrainGo = Terrain.CreateTerrainGameObject(terrainData);
            terrainGo.name = "Terrain";
            terrainGo.transform.position = meta.unity.terrainPosition.ToVector3();

            Terrain terrain = terrainGo.GetComponent<Terrain>();
            terrain.drawInstanced = true;
            terrain.heightmapPixelError = 5f;
            terrain.basemapDistance = 500f;
            terrain.treeDistance = 700f;
            terrain.treeBillboardDistance = 600f;
            terrain.treeMaximumFullLODCount = 2000;

            Material terrainMat = CreateOrLoadTerrainMaterial();
            if (terrainMat != null)
            {
                terrain.materialTemplate = terrainMat;
            }

            return terrain;
        }

        private static Material CreateOrLoadTerrainMaterial()
        {
            const string path = "Assets/Materials/TerrainLit.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            Shader shader = Shader.Find("Universal Render Pipeline/Terrain/Lit");
            if (shader == null)
            {
                return mat;
            }

            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (mat.shader != shader)
            {
                mat.shader = shader;
                EditorUtility.SetDirty(mat);
            }

            return mat;
        }

        private static TerrainLayer CreateOrLoadGroundLayer(string mapKey)
        {
            const string texAssetPath = "Assets/Materials/TerrainGround.png";
            string texAbsPath = ToAbsolutePath(texAssetPath);

            if (!File.Exists(texAbsPath))
            {
                const int size = 64;
                Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
                Color baseCol = new Color(0.35f, 0.42f, 0.24f, 1f);
                Color[] pixels = new Color[size * size];
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        float n = Mathf.PerlinNoise(x * 0.23f, y * 0.23f) * 0.08f - 0.04f;
                        pixels[y * size + x] = new Color(
                            Mathf.Clamp01(baseCol.r + n),
                            Mathf.Clamp01(baseCol.g + n * 1.1f),
                            Mathf.Clamp01(baseCol.b + n * 0.6f),
                            1f);
                    }
                }
                tex.SetPixels(pixels);
                tex.Apply();
                File.WriteAllBytes(texAbsPath, tex.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(texAssetPath, ImportAssetOptions.ForceUpdate);
            }

            if (AssetImporter.GetAtPath(texAssetPath) is TextureImporter importer)
            {
                bool dirty = importer.wrapMode != TextureWrapMode.Repeat || !importer.sRGBTexture;
                if (dirty)
                {
                    importer.wrapMode = TextureWrapMode.Repeat;
                    importer.sRGBTexture = true;
                    importer.SaveAndReimport();
                }
            }

            Texture2D groundTex = AssetDatabase.LoadAssetAtPath<Texture2D>(texAssetPath);
            string layerPath = $"Assets/Materials/{mapKey}_Ground.terrainlayer";
            TerrainLayer layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(layerPath);
            if (layer == null)
            {
                layer = new TerrainLayer();
                layer.diffuseTexture = groundTex;
                layer.tileSize = new Vector2(16f, 16f);
                layer.smoothness = 0.05f;
                layer.metallic = 0f;
                AssetDatabase.CreateAsset(layer, layerPath);
            }
            else
            {
                layer.diffuseTexture = groundTex;
                layer.tileSize = new Vector2(16f, 16f);
                layer.smoothness = 0.05f;
                layer.metallic = 0f;
                EditorUtility.SetDirty(layer);
            }

            return layer;
        }

        private static GameObject CreateWater(MapMeta meta, string meshesAssetPath)
        {
            const float waterSize = 1200f;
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
            AssetDatabase.CreateAsset(waterMesh, meshesAssetPath);

            const string waterMatPath = "Assets/Materials/Water.mat";
            Material waterMat = AssetDatabase.LoadAssetAtPath<Material>(waterMatPath);
            Shader litShader = Shader.Find("Universal Render Pipeline/Lit");
            bool isNew = waterMat == null;
            if (isNew)
            {
                waterMat = new Material(litShader);
            }
            else if (waterMat.shader != litShader)
            {
                waterMat.shader = litShader;
            }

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

            if (isNew)
            {
                AssetDatabase.CreateAsset(waterMat, waterMatPath);
            }
            else
            {
                EditorUtility.SetDirty(waterMat);
            }

            GameObject waterGo = new GameObject("Water");
            waterGo.transform.position = new Vector3(0f, meta.seaLevel, 0f);
            MeshFilter mf = waterGo.AddComponent<MeshFilter>();
            mf.sharedMesh = waterMesh;
            MeshRenderer mr = waterGo.AddComponent<MeshRenderer>();
            mr.sharedMaterial = waterMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            waterGo.isStatic = true;

            return waterGo;
        }

        private static int CreateMergedBoxes(
            string mapKey,
            MapMeta meta,
            BoxPlacement[] boxes,
            string meshesAssetPath,
            out int uniqueMatCount)
        {
            uniqueMatCount = 0;
            if (boxes == null || boxes.Length == 0)
            {
                return 0;
            }

            // 1. Collect unique resolved colors and map each color32 -> palette index
            var colorList = new List<Color32>();
            var colorToIdx = new Dictionary<uint, int>();

            int GetColorIndex(string matName, string tintHex)
            {
                Color c = ResolveBoxColor(matName, tintHex);
                Color32 c32 = c;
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
            var uniqueMats = new HashSet<string>();

            foreach (BoxPlacement b in boxes)
            {
                string matKey = string.IsNullOrEmpty(b.mat) ? "concrete" : b.mat;
                uniqueMats.Add(matKey);

                float ux = -b.x;
                float uz = b.z;
                int cx = Mathf.FloorToInt((ux + meta.half) / BoxCellSize);
                int cz = Mathf.FloorToInt((uz + meta.half) / BoxCellSize);

                int cIdx = GetColorIndex(matKey, b.tint);
                var key = (cx, cz, matKey);
                if (!chunks.TryGetValue(key, out var list))
                {
                    list = new List<(BoxPlacement, int)>();
                    chunks[key] = list;
                }
                list.Add((b, cIdx));
            }

            uniqueMatCount = uniqueMats.Count;
            Texture2D paletteTex = CreateBoxPaletteTexture(mapKey, colorList, out int texSize);

            var matAssets = new Dictionary<string, Material>();
            foreach (string matKey in uniqueMats)
            {
                matAssets[matKey] = CreateOrLoadBoxMaterial(matKey, paletteTex);
            }

            GameObject boxesRoot = new GameObject("Boxes");
            boxesRoot.isStatic = true;

            int meshCount = 0;
            foreach (var kvp in chunks)
            {
                (int cx, int cz, string matKey) = kvp.Key;
                List<(BoxPlacement box, int colorIdx)> list = kvp.Value;

                float cellOriginX = -meta.half + (cx + 0.5f) * BoxCellSize;
                float cellOriginZ = -meta.half + (cz + 0.5f) * BoxCellSize;
                Vector3 chunkOrigin = new Vector3(cellOriginX, 0f, cellOriginZ);

                Mesh chunkMesh = BuildBoxChunkMesh(
                    $"Boxes_{cx}_{cz}_{matKey}",
                    chunkOrigin,
                    list,
                    texSize);

                AssetDatabase.AddObjectToAsset(chunkMesh, meshesAssetPath);

                GameObject go = new GameObject($"Cell_{cx}_{cz}_{matKey}");
                go.transform.SetParent(boxesRoot.transform, false);
                go.transform.position = chunkOrigin;

                MeshFilter mf = go.AddComponent<MeshFilter>();
                mf.sharedMesh = chunkMesh;
                MeshRenderer mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = matAssets[matKey];

                GameObjectUtility.SetStaticEditorFlags(
                    go,
                    StaticEditorFlags.BatchingStatic |
                    StaticEditorFlags.OccluderStatic |
                    StaticEditorFlags.OccludeeStatic |
                    StaticEditorFlags.ContributeGI);

                meshCount++;
            }

            return meshCount;
        }

        private static Color ResolveBoxColor(string matName, string tintHex)
        {
            MatStyle style = MaterialStyles.TryGetValue(matName, out var s)
                ? s
                : new MatStyle("#A19D95", 0.1f, 0f);

            if (!string.IsNullOrEmpty(tintHex))
            {
                // Web client uses brick texture with #ffffff tint; without brick texture, use brick terracotta.
                if (matName == "brick" && string.Equals(tintHex, "#ffffff", StringComparison.OrdinalIgnoreCase))
                {
                    return style.DefaultColor;
                }

                if (ColorUtility.TryParseHtmlString(tintHex, out Color parsed))
                {
                    return parsed;
                }
            }

            return style.DefaultColor;
        }

        private static Texture2D CreateBoxPaletteTexture(string mapKey, List<Color32> colors, out int texSize)
        {
            texSize = 16;
            while (texSize * texSize < colors.Count)
            {
                texSize *= 2;
            }

            string relPath = $"Assets/Materials/{mapKey}_BoxPalette.png";
            string absPath = ToAbsolutePath(relPath);

            Texture2D tex = new Texture2D(texSize, texSize, TextureFormat.RGBA32, false);
            Color32[] pixels = new Color32[texSize * texSize];
            for (int i = 0; i < pixels.Length; i++)
            {
                pixels[i] = i < colors.Count ? colors[i] : new Color32(255, 255, 255, 255);
            }
            tex.SetPixels32(pixels);
            tex.Apply();
            File.WriteAllBytes(absPath, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);

            AssetDatabase.ImportAsset(relPath, ImportAssetOptions.ForceUpdate);
            if (AssetImporter.GetAtPath(relPath) is TextureImporter importer)
            {
                importer.filterMode = FilterMode.Point;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.mipmapEnabled = false;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.sRGBTexture = true;
                importer.npotScale = TextureImporterNPOTScale.None;
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Texture2D>(relPath);
        }

        private static Material CreateOrLoadBoxMaterial(string matKey, Texture2D paletteTex)
        {
            string matPath = $"Assets/Materials/Box_{matKey}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            Shader litShader = Shader.Find("Universal Render Pipeline/Lit");
            bool isNew = mat == null;
            if (isNew)
            {
                mat = new Material(litShader);
            }
            else if (mat.shader != litShader)
            {
                mat.shader = litShader;
            }

            MatStyle style = MaterialStyles.TryGetValue(matKey, out var s)
                ? s
                : new MatStyle("#A19D95", 0.1f, 0f);

            mat.SetTexture("_BaseMap", paletteTex);
            mat.SetColor("_BaseColor", Color.white);
            mat.SetFloat("_Smoothness", style.Smoothness);
            mat.SetFloat("_Metallic", style.Metallic);
            mat.enableInstancing = true;

            if (isNew)
            {
                AssetDatabase.CreateAsset(mat, matPath);
            }
            else
            {
                EditorUtility.SetDirty(mat);
            }

            return mat;
        }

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

        private static Mesh BuildBoxChunkMesh(
            string meshName,
            Vector3 chunkOrigin,
            List<(BoxPlacement box, int colorIdx)> items,
            int texSize)
        {
            int boxCount = items.Count;
            int vertCount = boxCount * 24;
            Vector3[] verts = new Vector3[vertCount];
            Vector3[] norms = new Vector3[vertCount];
            Vector2[] uvs = new Vector2[vertCount];
            int[] tris = new int[boxCount * 36];

            int vBase = 0;
            int tBase = 0;

            for (int bIdx = 0; bIdx < boxCount; bIdx++)
            {
                (BoxPlacement b, int colorIdx) = items[bIdx];
                Vector3 localCenter = new Vector3(-b.x, b.y, b.z) - chunkOrigin;
                Quaternion rot = Quaternion.Euler(b.pitch * Mathf.Rad2Deg, -b.rot * Mathf.Rad2Deg, 0f);
                Vector3 size = new Vector3(b.w, b.h, b.d);

                int px = colorIdx % texSize;
                int py = colorIdx / texSize;
                Vector2 uv = new Vector2((px + 0.5f) / texSize, (py + 0.5f) / texSize);

                for (int f = 0; f < 6; f++)
                {
                    Vector3 worldNorm = rot * CubeFaceNormals[f];
                    for (int c = 0; c < 4; c++)
                    {
                        Vector3 corner = Vector3.Scale(CubeFaceCorners[f, c], size);
                        verts[vBase + c] = localCenter + rot * corner;
                        norms[vBase + c] = worldNorm;
                        uvs[vBase + c] = uv;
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
            mesh.triangles = tris;
            mesh.RecalculateBounds();
            return mesh;
        }

        private static GameObject CreateOrLoadTreePrefab()
        {
            const string prefabPath = "Assets/Materials/SimpleTree.prefab";
            const string meshPath = "Assets/Materials/SimpleTreeMesh.asset";

            Material trunkMat = CreateOrLoadSimpleLitMat("Assets/Materials/TreeTrunk.mat", new Color(0.36f, 0.25f, 0.16f), 0.08f, 0f, instancing: true);
            Material canopyMat = CreateOrLoadSimpleLitMat("Assets/Materials/TreeCanopy.mat", new Color(0.24f, 0.41f, 0.18f), 0.10f, 0f, instancing: true);

            Mesh treeMesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            if (treeMesh == null)
            {
                treeMesh = BuildSimpleTreeMesh();
                AssetDatabase.CreateAsset(treeMesh, meshPath);
            }

            GameObject temp = new GameObject("SimpleTree");
            MeshFilter mf = temp.AddComponent<MeshFilter>();
            mf.sharedMesh = treeMesh;
            MeshRenderer mr = temp.AddComponent<MeshRenderer>();
            mr.sharedMaterials = new[] { trunkMat, canopyMat };
            LODGroup lod = temp.AddComponent<LODGroup>();
            lod.SetLODs(new[] { new LOD(0.005f, new Renderer[] { mr }) });
            lod.RecalculateBounds();

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(temp, prefabPath);
            UnityEngine.Object.DestroyImmediate(temp);
            return prefab;
        }

        private static Mesh BuildSimpleTreeMesh()
        {
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var uvs = new List<Vector2>();
            var trunkTris = new List<int>();
            var canopyTris = new List<int>();

            // Submesh 0: tapered cylinder trunk (y = 0 .. 0.52)
            const int trunkSegs = 7;
            const float rBot = 0.055f;
            const float rTop = 0.035f;
            const float trunkH = 0.52f;
            int trunkStart = verts.Count;
            for (int i = 0; i <= trunkSegs; i++)
            {
                float a = (i / (float)trunkSegs) * Mathf.PI * 2f;
                float ca = Mathf.Cos(a);
                float sa = Mathf.Sin(a);
                Vector3 n = new Vector3(ca, 0f, sa);

                verts.Add(new Vector3(ca * rBot, 0f, sa * rBot));
                norms.Add(n);
                uvs.Add(new Vector2(i / (float)trunkSegs, 0f));

                verts.Add(new Vector3(ca * rTop, trunkH, sa * rTop));
                norms.Add(n);
                uvs.Add(new Vector2(i / (float)trunkSegs, 1f));
            }
            for (int i = 0; i < trunkSegs; i++)
            {
                int i0 = trunkStart + i * 2;
                int i1 = i0 + 1;
                int i2 = i0 + 2;
                int i3 = i0 + 3;
                trunkTris.Add(i0); trunkTris.Add(i1); trunkTris.Add(i3);
                trunkTris.Add(i0); trunkTris.Add(i3); trunkTris.Add(i2);
            }

            // Submesh 1: ellipsoidal canopy (y = 0.36 .. 1.00, center y = 0.68, rx/rz = 0.25, ry = 0.32)
            const int rings = 5;
            const int slices = 10;
            const float cy = 0.68f;
            const float rx = 0.25f;
            const float ry = 0.32f;
            int canopyStart = verts.Count;

            for (int r = 0; r <= rings; r++)
            {
                float v = r / (float)rings;
                float phi = v * Mathf.PI; // 0 (top) to PI (bottom)
                float sinP = Mathf.Sin(phi);
                float cosP = Mathf.Cos(phi);

                for (int s = 0; s <= slices; s++)
                {
                    float u = s / (float)slices;
                    float theta = u * Mathf.PI * 2f;
                    float x = sinP * Mathf.Cos(theta);
                    float y = cosP;
                    float z = sinP * Mathf.Sin(theta);

                    Vector3 pos = new Vector3(x * rx, cy + y * ry, z * rx);
                    Vector3 n = new Vector3(x / rx, y / ry, z / rx).normalized;
                    verts.Add(pos);
                    norms.Add(n);
                    uvs.Add(new Vector2(u, v));
                }
            }

            int stride = slices + 1;
            for (int r = 0; r < rings; r++)
            {
                for (int s = 0; s < slices; s++)
                {
                    int a = canopyStart + r * stride + s;
                    int b = a + 1;
                    int c = a + stride;
                    int d = c + 1;

                    canopyTris.Add(a); canopyTris.Add(b); canopyTris.Add(d);
                    canopyTris.Add(a); canopyTris.Add(d); canopyTris.Add(c);
                }
            }

            Mesh mesh = new Mesh { name = "SimpleTreeMesh" };
            mesh.subMeshCount = 2;
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(trunkTris, 0);
            mesh.SetTriangles(canopyTris, 1);
            mesh.RecalculateBounds();
            return mesh;
        }

        private static void CreateFlags(FlagPlacement[] flags)
        {
            if (flags == null || flags.Length == 0)
            {
                return;
            }

            Material poleMat = CreateOrLoadSimpleLitMat("Assets/Materials/FlagPole.mat", new Color(0.28f, 0.30f, 0.32f), 0.5f, 0.7f);
            Material bannerMat = CreateOrLoadSimpleLitMat("Assets/Materials/FlagBanner.mat", new Color(0.92f, 0.58f, 0.14f), 0.25f, 0f);

            GameObject flagsRoot = new GameObject("Flags");
            foreach (FlagPlacement f in flags)
            {
                GameObject flagGo = new GameObject(f.id);
                flagGo.transform.SetParent(flagsRoot.transform, false);
                flagGo.transform.position = new Vector3(-f.x, f.y, f.z);

                GameObject pole = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                pole.name = "Pole";
                pole.transform.SetParent(flagGo.transform, false);
                pole.transform.localPosition = new Vector3(0f, 3f, 0f);
                pole.transform.localScale = new Vector3(0.16f, 3f, 0.16f);
                UnityEngine.Object.DestroyImmediate(pole.GetComponent<Collider>());
                pole.GetComponent<MeshRenderer>().sharedMaterial = poleMat;

                GameObject banner = GameObject.CreatePrimitive(PrimitiveType.Cube);
                banner.name = "Banner";
                banner.transform.SetParent(flagGo.transform, false);
                banner.transform.localPosition = new Vector3(0.9f, 5.2f, 0f);
                banner.transform.localScale = new Vector3(1.8f, 1.0f, 0.16f);
                UnityEngine.Object.DestroyImmediate(banner.GetComponent<Collider>());
                banner.GetComponent<MeshRenderer>().sharedMaterial = bannerMat;
            }
        }

        private static void CreateLightingAndVolume()
        {
            GameObject lightGo = new GameObject("Directional Light");
            lightGo.transform.rotation = Quaternion.Euler(28f, -130f, 0f);
            Light light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = new Color(1.0f, 0.88f, 0.72f);
            light.intensity = 2.2f;
            light.shadows = LightShadows.Soft;
            light.shadowStrength = 0.85f;
            lightGo.AddComponent<UniversalAdditionalLightData>();
            RenderSettings.sun = light;

            GameObject volGo = new GameObject("Global Volume");
            Volume vol = volGo.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.priority = 0;
            vol.weight = 1f;
            VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>("Assets/Settings/SampleSceneProfile.asset")
                ?? AssetDatabase.LoadAssetAtPath<VolumeProfile>("Assets/Settings/DefaultVolumeProfile.asset");
            vol.sharedProfile = profile;
        }

        private static void CreateFreeCam(MapPlacements placements)
        {
            Vector3 camPos = new Vector3(0f, 20f, 0f);
            if (placements.bases?.blue != null)
            {
                BasePlacement blue = placements.bases.blue;
                camPos = new Vector3(-blue.x, blue.y + 5f, blue.z);
            }

            Vector3 lookTarget = Vector3.zero;
            float bestDistSq = float.MaxValue;
            if (placements.flags != null)
            {
                foreach (FlagPlacement f in placements.flags)
                {
                    Vector3 fPos = new Vector3(-f.x, f.y + 3f, f.z);
                    float d2 = (fPos - camPos).sqrMagnitude;
                    if (d2 < bestDistSq)
                    {
                        bestDistSq = d2;
                        lookTarget = fPos;
                    }
                }
            }

            GameObject camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            camGo.transform.position = camPos;
            camGo.transform.LookAt(lookTarget, Vector3.up);

            Camera cam = camGo.AddComponent<Camera>();
            cam.nearClipPlane = 0.3f;
            cam.farClipPlane = 1500f;
            cam.fieldOfView = 60f;

            camGo.AddComponent<AudioListener>();
            var urpCam = camGo.AddComponent<UniversalAdditionalCameraData>();
            urpCam.renderPostProcessing = true;
            camGo.AddComponent<FreeCam>();
        }

        private static Material CreateOrLoadSimpleLitMat(
            string matPath,
            Color color,
            float smoothness,
            float metallic,
            bool instancing = false)
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            Shader litShader = Shader.Find("Universal Render Pipeline/Lit");
            bool isNew = mat == null;
            if (isNew)
            {
                mat = new Material(litShader);
            }
            else if (mat.shader != litShader)
            {
                mat.shader = litShader;
            }

            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_Smoothness", smoothness);
            mat.SetFloat("_Metallic", metallic);
            mat.enableInstancing = instancing;

            if (isNew)
            {
                AssetDatabase.CreateAsset(mat, matPath);
            }
            else
            {
                EditorUtility.SetDirty(mat);
            }

            return mat;
        }

        private static void EnsureDirectory(string assetFolderPath)
        {
            string abs = ToAbsolutePath(assetFolderPath);
            if (!Directory.Exists(abs))
            {
                Directory.CreateDirectory(abs);
            }
        }

        private static string ToAbsolutePath(string assetRelativePath)
        {
            string projectRoot = Path.GetDirectoryName(Application.dataPath);
            return Path.GetFullPath(Path.Combine(projectRoot ?? ".", assetRelativePath));
        }
    }
}
