using System;
using System.Collections.Generic;
using System.IO;
using TenTides.Core.MapGen;
using TenTides.Settings;
using UnityEngine;
using UnityEngine.Rendering;

namespace TenTides.Map
{
    public static partial class WarRelics
    {
        /// <summary>Lưới do scripts/assets/war_relics.py sinh.</summary>
        public const string ResourcePath = "WarRelics/relics";
        private const float CrateLift = 1.3f;

        public static Dictionary<string, Mesh> LoadMeshes(LoadedMap loaded)
        {
            var meshes = new Dictionary<string, Mesh>(StringComparer.Ordinal);
            var asset = Resources.Load<TextAsset>(ResourcePath);
            if (asset == null) return meshes;
            using var r = new BinaryReader(new MemoryStream(asset.bytes));
            if (new string(r.ReadChars(4)) != "TTR2") return meshes;
            for (int m = r.ReadInt32(); m > 0; m--)
            {
                string name = new string(r.ReadChars(r.ReadByte()));
                int n = r.ReadInt32() * 3;
                var verts = new Vector3[n];
                var colours = new Color[n];
                var tris = new int[n];
                for (int i = 0; i < n; i += 3)
                {
                    for (int k = 0; k < 3; k++) verts[i + k] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                    for (int k = 0; k < 3; k++)
                    {
                        // Shader cây nhân thẳng vertex rgb (tuyến tính); alpha 0 = không lay theo gió.
                        colours[i + k] = ((Color)new Color32(r.ReadByte(), r.ReadByte(), r.ReadByte(), 0)).linear;
                        tris[i + k] = i + k;
                    }
                }
                var mesh = new Mesh { name = "Relic_" + name, indexFormat = n > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                mesh.vertices = verts;
                mesh.colors = colours;
                mesh.triangles = tris;
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                loaded?.TrackAsset(mesh);
                meshes[name] = mesh;
            }
            return meshes;
        }

        /// <summary>Lưới thay cho khối (xác xe M24, bàn bản đồ); null nếu khối không phải thứ đó.</summary>
        public static string ModelFor(BoxPlacement b)
        {
            bool Is(string mat, string tint, float w, float h, float d) => b.mat == mat && string.Equals(b.tint, tint, StringComparison.OrdinalIgnoreCase)
                && Mathf.Abs(b.w - w) < 0.01f && Mathf.Abs(b.h - h) < 0.01f && Mathf.Abs(b.d - d) < 0.01f;
            if (Is("metal", "#4b5032", 3f, 1.4f, 5.2f)) return "m24_hull";
            if (Is("metal", "#545a38", 2f, 0.9f, 2.4f)) return "m24_turret";
            if (Is("metal", "#3a3d2b", 0.22f, 0.22f, 3f)) return "m24_gun";
            return Is("wood", "#5e4a32", 3f, 0.9f, 1.6f) ? "table" : null;
        }

        /// <summary>Chỉ Điện Biên: dựng xác M24, bàn và rải dấu vết. Va chạm, phá huỷ vẫn theo khối.</summary>
        internal static void Dress(Transform mapRoot, BoxPlacement[] boxes, bool[] placed, LoadedMap loaded)
        {
            if (loaded == null || loaded.MapId != "dienbien" || loaded.Terrain == null || loaded.Placements == null) return;
            Shader shader = ShaderLibrary.Find(MapVegetation.ShaderName);
            Dictionary<string, Mesh> meshes = LoadMeshes(loaded);
            if (shader == null || meshes.Count == 0) return;

            var material = new Material(shader) { name = "WarRelics", enableInstancing = true };
            material.SetColor("_BaseColor", Color.white);
            material.SetFloat("_Variation", 0.12f);
            material.SetFloat("_WindStrength", 0f);
            loaded.TrackAsset(material);

            var root = new GameObject("WarRelics").transform;
            root.gameObject.layer = mapRoot.gameObject.layer;
            root.SetParent(mapRoot, false);

            for (int i = 0; i < boxes.Length; i++)
            {
                BoxPlacement b = boxes[i];
                string model = ModelFor(b);
                if (model == null || !meshes.TryGetValue(model, out Mesh mesh)) continue;
                var go = new GameObject($"{model}_{i}") { layer = root.gameObject.layer };
                go.transform.SetParent(root, false);
                go.transform.localPosition = new Vector3(-b.x, b.y, b.z);
                go.transform.localRotation = MapLoader.BoxRotation(b);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = material;
                mr.lightProbeUsage = LightProbeUsage.Off;
                loaded.SetPropGroup(i, go);
                placed[i] = true;
            }

            Terrain terrain = loaded.Terrain;
            Vector3 origin = terrain.transform.position;
            Vector3 size = terrain.terrainData.size;
            float Height(float x, float z) => terrain.SampleHeight(new Vector3(-x, 0f, z)) + origin.y;

            MapScatter.TryGenerate(loaded.MapId, loaded.RequestedSeed, loaded.Placements, out ScatterResult scatter);
            var drawer = root.gameObject.AddComponent<WarRelicDrawer>();
            drawer.Initialize(material);
            foreach (Item it in Layout(loaded.Placements, Height, scatter.Trees, new List<Vector2>()))
            {
                if (!meshes.TryGetValue(it.Kind, out Mesh mesh)) continue;
                var pos = new Vector3(-it.X, Height(it.X, it.Z) + it.Lift, it.Z);
                Quaternion tilt = it.Lift > 0f ? Quaternion.identity
                    : Quaternion.FromToRotation(Vector3.up, terrain.terrainData.GetInterpolatedNormal((pos.x - origin.x) / size.x, (pos.z - origin.z) / size.z));
                drawer.Add(it.Kind, mesh, root.localToWorldMatrix * Matrix4x4.TRS(pos, tilt * Quaternion.Euler(0f, it.Yaw, 0f), Vector3.one * it.Scale));
            }
        }

        /// <summary>Thùng gỗ / thùng quân sự CC0 gần đen trong bóng: nhân sáng màu nền trên bản sao vật liệu.</summary>
        internal static void BrightenCrate(GameObject crate, Dictionary<Material, Material> cache, LoadedMap loaded)
        {
            foreach (Renderer r in crate.GetComponentsInChildren<Renderer>(true))
            {
                Material src = r.sharedMaterial;
                if (src == null) continue;
                if (!cache.TryGetValue(src, out Material lit))
                {
                    lit = new Material(src) { name = src.name + "_Lit" };
                    foreach (string prop in new[] { "baseColorFactor", "_BaseColor" })
                    {
                        if (!lit.HasProperty(prop)) continue;
                        Color c = lit.GetColor(prop);
                        lit.SetColor(prop, new Color(c.r * CrateLift, c.g * CrateLift, c.b * CrateLift, c.a));
                    }
                    loaded?.TrackAsset(lit);
                    cache[src] = lit;
                }
                r.sharedMaterial = lit;
            }
        }
    }

    /// <summary>
    /// Vẽ dấu vết theo lô (loại, ô 48 m): lọc theo khoảng cách và khung hình rồi đẩy vào DressSink (một lệnh instance mỗi loại).
    /// </summary>
    // Trước DressSink (10001).
    [DefaultExecutionOrder(10000)]
    public sealed class WarRelicDrawer : MonoBehaviour
    {
        private const float Cell = 48f;

        private sealed class Batch
        {
            public Mesh Mesh;
            public RenderParams Params;
            public float Cull;
            public Bounds Bounds;
            public readonly List<Matrix4x4> Matrices = new List<Matrix4x4>();
        }

        private readonly Dictionary<(string, int, int), Batch> _batches = new Dictionary<(string, int, int), Batch>();
        private static readonly Plane[] Frustum = new Plane[6];
        private Material _material;
        private DressSink _sink;

        public int BatchCount => _batches.Count;
        public int InstanceCount { get; private set; }

        internal void Initialize(Material material)
        {
            _material = material;
            _sink = gameObject.AddComponent<DressSink>();
        }

        internal void Add(string kind, Mesh mesh, Matrix4x4 m)
        {
            Vector3 p = m.GetColumn(3);
            var key = (kind, Mathf.FloorToInt(p.x / Cell), Mathf.FloorToInt(p.z / Cell));
            var bounds = new Bounds(p, Vector3.one * 8f);
            if (!_batches.TryGetValue(key, out Batch b))
            {
                bool small = kind == "ejecta" || kind == "shells" || kind == "stretcher" || kind == "chute_ground";
                _batches[key] = b = new Batch
                {
                    Mesh = mesh,
                    Cull = kind == "chute_tree" ? 220f : small ? 70f : 120f,
                    Bounds = bounds,
                    Params = new RenderParams(_material)
                    {
                        shadowCastingMode = small ? ShadowCastingMode.Off : ShadowCastingMode.On,
                        receiveShadows = true,
                        layer = gameObject.layer,
                        lightProbeUsage = LightProbeUsage.Off,
                    },
                };
            }
            b.Bounds.Encapsulate(bounds);
            b.Params.worldBounds = b.Bounds;
            b.Matrices.Add(m);
            InstanceCount++;
        }

        private void LateUpdate()
        {
            Camera cam = Camera.main;
            if (cam == null) return;
            GeometryUtility.CalculateFrustumPlanes(cam, Frustum);
            Vector3 eye = cam.transform.position;
            foreach (KeyValuePair<(string, int, int), Batch> kv in _batches)
            {
                Batch b = kv.Value;
                if (b.Bounds.SqrDistance(eye) > b.Cull * b.Cull || !GeometryUtility.TestPlanesAABB(Frustum, b.Bounds)) continue;
                _sink.Add(b.Params, b.Mesh, b.Matrices);
            }
        }
    }
}
