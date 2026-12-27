using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

namespace TenTides.Map
{
    /// <summary>
    /// Ba địa danh của Điện Biên: hầm Đờ Cát (vòm tôn; xác M24 ở WarRelics), đồi A1 (đất đỏ, hố bộc phá, cây gãy), sân bay
    /// Mường Thanh (ghi sắt, ụ thùng dầu). Chỉ là phần vẽ: va chạm vẫn theo khối và địa hình dùng chung với server.
    /// Lưới, ảnh và lưới độ cao do scripts/blender/landmarks.py sinh ra (Resources/Landmarks).
    /// </summary>
    public static class LandmarkDress
    {
        // Thứ tự khớp TIN, ARMOUR, DARK, DRUM, WOOD, EARTH của script.
        private const int Slots = 6;
        private const float PspTileMeters = 3.048f;

        /// <summary>Tên lưới thay phần nhìn của khối, hoặc null. Nhận theo sơn và cỡ khối của content.</summary>
        public static string Classify(BoxPlacement b)
        {
            if (b == null) return null;
            string size = $"{Mathf.RoundToInt(b.w * 100)}_{Mathf.RoundToInt(b.h * 100)}_{Mathf.RoundToInt(b.d * 100)}";
            if (b.mat == "sandbag")
            {
                if (size == "1800_70_1260") return "tin_" + size;
                return size == "90_180_1000" || size == "800_180_90" ? "drums_" + size : null;
            }
            switch (b.tint)
            {
                case "#8b8676": return size == "1800_300_80" || size == "80_300_1280" || size == "700_300_80" ? "tin_" + size : null;
                case "#4e4f48": return size == "1900_60_1360" ? "tin_" + size : null;
                default: return null;
            }
        }

        public static int Place(Transform mapRoot, string mapId, BoxPlacement[] boxes, bool[] placed, LoadedMap loaded,
            Material metal, Terrain terrain)
        {
            if (mapId != "dienbien" || mapRoot == null || boxes == null || placed == null || metal == null) return 0;
            var art = new Art(metal, loaded, mapRoot.gameObject.layer);
            Transform root = art.Node("Landmarks", mapRoot);

            int dressed = 0;
            var doorWalls = new List<Transform>();
            Transform roof = null;
            for (int i = 0; i < Mathf.Min(boxes.Length, placed.Length); i++)
            {
                if (placed[i]) continue;
                BoxPlacement b = boxes[i];
                string name = Classify(b);
                if (name == null) continue;

                Transform go = art.Node($"{name}_{i}", root);
                go.localPosition = new Vector3(-b.x, b.y, b.z);
                go.localRotation = MapLoader.BoxRotation(b);
                art.Emit(go, "Body", art.Shared(name), true);
                loaded?.SetPropGroup(i, go.gameObject);
                placed[i] = true;
                dressed++;
                if (name == "tin_700_300_80") doorWalls.Add(go);
                else if (name == "tin_1900_60_1360") roof = go;
            }

            if (doorWalls.Count == 2 && roof != null)
            {
                // Con của tường / mái để khối vỡ thì trang trí biến mất theo.
                Transform portal = art.Node("Extra", doorWalls[0]);
                Vector3 mid = (doorWalls[0].position + doorWalls[1].position) * 0.5f;
                portal.SetPositionAndRotation(mid + doorWalls[0].rotation * new Vector3(0f, -1.5f, -0.4f), doorWalls[0].rotation);
                art.Emit(portal, "Portal", art.Shared("portal"), true);
                for (int side = -1; side <= 1; side += 2)
                {
                    Transform arch = art.Node("Extra", roof);
                    arch.localPosition = new Vector3(0f, -0.3f, side * 6.8f);
                    arch.localRotation = Quaternion.Euler(0f, side < 0 ? 0f : 180f, 0f);
                    art.Emit(arch, "Arches", art.Shared("arches"), true);
                }
                Transform mast = art.Node("Antenna", roof);
                mast.localPosition = new Vector3(5f, 1.6f, -3f);
                art.Emit(mast, "Mast", art.Shared("antenna"), true);
            }

            if (terrain != null)
            {
                A1(art, root, boxes, terrain);
                Airfield(art, root, terrain);
            }
            return dressed;
        }

        private static float Ground(Terrain t, float x, float z) =>
            t.SampleHeight(new Vector3(x, 0f, z)) + t.transform.position.y;

        /// <summary>Vị trí cây gãy quanh cột cờ đồi A1 (phải khớp stump_spots của script).</summary>
        public static IEnumerable<(float x, float z, string kind, float yaw)> StumpSpots()
        {
            string[] kinds = { "log", "stump_a", "stump_b", "stump_c" };
            for (int k = 0; k < 22; k++)
            {
                float a = k * 2.39996f, r = 8.5f + (k * 7.3f) % 13f;
                yield return (r * Mathf.Cos(a), r * Mathf.Sin(a), kinds[k % 4], k * 1.7f);
            }
        }

        private static void A1(Art art, Transform root, BoxPlacement[] boxes, Terrain terrain)
        {
            Grid grid = Grid.Load("a1_ground");
            if (grid == null) return;
            Transform hill = art.Node("HillA1", root);
            var soil = new Batch();
            grid.Drape(soil, terrain, grid.Cx, grid.Cz, 0f);
            art.EmitSoil(hill, "Soil", soil, "a1_ground");

            var stumps = new Batch();
            foreach (var s in StumpSpots())
            {
                float x = grid.Cx + s.x, z = grid.Cz + s.z;
                if (InsideBox(boxes, x, z, 0.6f)) continue;
                stumps.Add(art.Data(s.kind), Matrix4x4.TRS(new Vector3(x, Ground(terrain, x, z), z),
                    Quaternion.Euler(0f, -s.yaw * Mathf.Rad2Deg, 0f), Vector3.one));
            }
            art.Emit(hill, "Stumps", art.Build("stumps", stumps), true);
        }

        private static bool InsideBox(BoxPlacement[] boxes, float x, float z, float pad)
        {
            foreach (BoxPlacement b in boxes)
            {
                if (!b.solid) continue;
                Vector3 local = Quaternion.Inverse(MapLoader.BoxRotation(b)) * new Vector3(x + b.x, 0f, z - b.z);
                if (Mathf.Abs(local.x) < b.w * 0.5f + pad && Mathf.Abs(local.z) < b.d * 0.5f + pad) return true;
            }
            return false;
        }

        private static void Airfield(Art art, Transform root, Terrain terrain)
        {
            Grid runway = Grid.Load("runway"), scorch = Grid.Load("scorch");
            if (runway == null || scorch == null) return;
            Transform field = art.Node("Airfield", root);
            var mat = new Batch();
            runway.Drape(mat, terrain, runway.Cx, runway.Cz, PspTileMeters);
            art.EmitDecal(field, "Psp", mat, "psp");

            // Hai vệt đầu nằm dưới hai xác máy bay.
            var burns = new Batch();
            foreach (var (x, z) in new[] { (127f, -14f), (112f, -48f), (116f, 20f), (124f, -70f), (119f, 4f) })
                scorch.Drape(burns, terrain, x, z, 0f);
            art.EmitDecal(field, "Scorch", burns, "scorch");

            var planks = new Batch();
            foreach (var (x, z, yaw) in new[] { (117f, -26f, 0.4f), (123f, -41f, 2f), (115f, 4f, 1.1f), (125f, -6f, 2.8f) })
                planks.Add(art.Data("planks"), Matrix4x4.TRS(new Vector3(x, Ground(terrain, x, z) + 0.02f, z),
                    Quaternion.Euler(0f, -yaw * Mathf.Rad2Deg, 0f), Vector3.one));
            art.Emit(field, "Planks", art.Build("planks", planks), false);
        }

        private sealed class Batch
        {
            public readonly List<Vector3>[] Verts = New<Vector3>();
            public readonly List<Vector3>[] Normals = New<Vector3>();
            public readonly List<Vector2>[] Uvs = New<Vector2>();
            public readonly List<int>[] Tris = New<int>();

            private static List<T>[] New<T>()
            {
                var lists = new List<T>[Slots];
                for (int i = 0; i < Slots; i++) lists[i] = new List<T>();
                return lists;
            }

            public void Add(Batch other, Matrix4x4 m)
            {
                if (other == null) return;
                for (int s = 0; s < Slots; s++)
                {
                    int start = Verts[s].Count;
                    foreach (Vector3 v in other.Verts[s]) Verts[s].Add(m.MultiplyPoint3x4(v));
                    foreach (Vector3 n in other.Normals[s]) Normals[s].Add(m.MultiplyVector(n));
                    Uvs[s].AddRange(other.Uvs[s]);
                    foreach (int t in other.Tris[s]) Tris[s].Add(start + t);
                }
            }

            public static Batch Load(string name)
            {
                var asset = Resources.Load<TextAsset>("Landmarks/" + name);
                if (asset == null)
                {
                    Debug.LogWarning($"[Map] thiếu lưới địa danh '{name}'");
                    return null;
                }
                var batch = new Batch();
                using (var r = new BinaryReader(new MemoryStream(asset.bytes)))
                {
                    r.ReadBytes(4);
                    int count = r.ReadInt32();
                    for (int k = 0; k < count; k++)
                    {
                        int s = r.ReadInt32(), verts = r.ReadInt32();
                        for (int i = 0; i < verts; i++)
                        {
                            batch.Verts[s].Add(new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()));
                            batch.Normals[s].Add(new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()));
                            batch.Uvs[s].Add(new Vector2(r.ReadSingle(), r.ReadSingle()));
                        }
                        int indices = r.ReadInt32();
                        for (int i = 0; i < indices; i++) batch.Tris[s].Add(r.ReadInt32());
                    }
                }
                return batch;
            }
        }

        /// <summary>Lưới độ cao phủ mặt đất (mm trên địa hình; 255 = bỏ ô).</summary>
        private sealed class Grid
        {
            public float Cx, Cz;
            private int _nx, _nz;
            private float _halfX, _halfZ;
            private byte[] _h;

            public static Grid Load(string name)
            {
                var asset = Resources.Load<TextAsset>("Landmarks/" + name);
                if (asset == null) return null;
                using (var r = new BinaryReader(new MemoryStream(asset.bytes)))
                {
                    r.ReadBytes(4);
                    var g = new Grid { _nx = r.ReadInt32(), _nz = r.ReadInt32(), Cx = r.ReadSingle(), Cz = r.ReadSingle(), _halfX = r.ReadSingle(), _halfZ = r.ReadSingle() };
                    g._h = r.ReadBytes(g._nx * g._nz);
                    return g;
                }
            }

            /// <summary>tile = 0: ảnh trải một lần lên cả lưới; &gt; 0: lặp mỗi tile mét.</summary>
            public void Drape(Batch into, Terrain terrain, float cx, float cz, float tile)
            {
                List<Vector3> verts = into.Verts[0];
                int start = verts.Count;
                for (int j = 0; j < _nz; j++)
                {
                    for (int i = 0; i < _nx; i++)
                    {
                        float x = Mathf.Lerp(-_halfX, _halfX, i / (_nx - 1f)), z = Mathf.Lerp(-_halfZ, _halfZ, j / (_nz - 1f));
                        byte h = _h[j * _nx + i];
                        verts.Add(new Vector3(cx + x, Ground(terrain, cx + x, cz + z) + (h == 255 ? 0 : h) * 0.001f, cz + z));
                        into.Uvs[0].Add(tile > 0f ? new Vector2(x, z) / tile : new Vector2(i / (_nx - 1f), j / (_nz - 1f)));
                        into.Normals[0].Add(Vector3.up);
                    }
                }
                for (int j = 0; j < _nz - 1; j++)
                {
                    for (int i = 0; i < _nx - 1; i++)
                    {
                        int a = j * _nx + i, b = a + _nx;
                        if (_h[a] == 255 || _h[a + 1] == 255 || _h[b] == 255 || _h[b + 1] == 255) continue;
                        List<int> t = into.Tris[0];
                        t.Add(start + a); t.Add(start + b); t.Add(start + b + 1);
                        t.Add(start + a); t.Add(start + b + 1); t.Add(start + a + 1);
                    }
                }
            }
        }

        /// <summary>
        /// Vật liệu là bản sao vật liệu tôn của khối (giữ shader và keyword nên bản build còn biến thể), chỉ thay ảnh.
        /// Lưới cùng tên được dùng chung giữa các khối.
        /// </summary>
        private sealed class Art
        {
            private readonly Material _template;
            private readonly LoadedMap _loaded;
            private readonly int _layer;
            private readonly Texture2D _flat, _matte;
            private readonly Material[] _slots = new Material[Slots];
            private readonly Dictionary<string, Batch> _data = new Dictionary<string, Batch>();
            private readonly Dictionary<string, (Mesh mesh, Material[] mats)> _meshes = new Dictionary<string, (Mesh, Material[])>();

            public Art(Material template, LoadedMap loaded, int layer)
            {
                _template = template;
                _loaded = loaded;
                _layer = layer;
                _flat = Solid(new Color(0.5f, 0.5f, 1f, 1f));
                _matte = Solid(new Color(0f, 0f, 0f, 1f));
            }

            private Texture2D Solid(Color c)
            {
                var t = new Texture2D(1, 1, TextureFormat.RGBA32, false, true);
                t.SetPixel(0, 0, c);
                t.Apply();
                _loaded?.TrackAsset(t);
                return t;
            }

            private Material Make(string name, string texture, Color color, float smoothness)
            {
                var m = new Material(_template) { name = "Landmark_" + name };
                Texture2D albedo = texture == null ? Texture2D.whiteTexture : Resources.Load<Texture2D>("Landmarks/" + texture);
                if (albedo != null && texture != null) albedo.anisoLevel = 8;
                m.SetTexture("_BaseMap", albedo);
                m.SetTexture("_BumpMap", _flat);
                m.SetTexture("_DetailAlbedoMap", Texture2D.linearGrayTexture);
                m.SetTexture("_MetallicGlossMap", _matte);
                m.SetTexture("_OcclusionMap", Texture2D.whiteTexture);
                m.SetColor("_BaseColor", color);
                m.SetFloat("_Smoothness", smoothness);
                // Loang mảng / rêu theo toạ độ thế giới đè mất hình vẽ sẵn trong ảnh.
                if (m.HasProperty("_TT_MacroStrength")) m.SetFloat("_TT_MacroStrength", 0.2f);
                if (m.HasProperty("_TT_MossStrength")) m.SetFloat("_TT_MossStrength", 0f);
                _loaded?.TrackAsset(m);
                return m;
            }

            private Material Slot(int s)
            {
                if (_slots[s] != null) return _slots[s];
                switch (s)
                {
                    case 0: return _slots[s] = Make("tin", "tin", Color.white, 0.3f);
                    case 2: return _slots[s] = Make("dark", null, new Color(0.12f, 0.1f, 0.09f), 0.1f);
                    case 3: return _slots[s] = Make("drum", "drum", Color.white, 0.3f);
                    case 4: return _slots[s] = Make("wood", null, new Color(0.29f, 0.22f, 0.16f), 0.05f);
                    default: return _slots[s] = Make("earth", null, new Color(0.47f, 0.28f, 0.18f), 0f);
                }
            }

            public Transform Node(string name, Transform parent)
            {
                var go = new GameObject(name) { layer = _layer };
                go.transform.SetParent(parent, false);
                return go.transform;
            }

            public Batch Data(string name)
            {
                if (!_data.TryGetValue(name, out Batch batch)) _data[name] = batch = Batch.Load(name);
                return batch;
            }

            public (Mesh, Material[]) Shared(string name)
            {
                if (!_meshes.TryGetValue(name, out var made)) _meshes[name] = made = Build(name, Data(name));
                return made;
            }

            public (Mesh, Material[]) Build(string name, Batch batch) => Build(name, batch, null);

            private (Mesh, Material[]) Build(string name, Batch batch, Material only)
            {
                if (batch == null) return default;
                var verts = new List<Vector3>();
                var normals = new List<Vector3>();
                var uvs = new List<Vector2>();
                var kinds = new List<Vector2>();
                var subs = new List<List<int>>();
                var mats = new List<Material>();
                for (int s = 0; s < Slots; s++)
                {
                    if (batch.Tris[s].Count == 0) continue;
                    int start = verts.Count;
                    verts.AddRange(batch.Verts[s]);
                    normals.AddRange(batch.Normals[s]);
                    uvs.AddRange(batch.Uvs[s]);
                    // Cùng kênh với khối hộp (TenTidesBoxPass): loại bề mặt cho lớp phong hoá.
                    string kind = only != null || s == 5 ? "stone" : s == 4 ? "wood" : "metal";
                    var k = new Vector2(MapLoader.WeatherKind(kind), (s * 0.618034f) % 1f);
                    for (int i = 0; i < batch.Verts[s].Count; i++) kinds.Add(k);
                    var tris = new List<int>(batch.Tris[s].Count);
                    foreach (int t in batch.Tris[s]) tris.Add(start + t);
                    subs.Add(tris);
                    mats.Add(only != null ? only : Slot(s));
                }
                var mesh = new Mesh { name = "Landmark_" + name, indexFormat = verts.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                mesh.SetVertices(verts);
                mesh.SetNormals(normals);
                mesh.SetUVs(0, uvs);
                mesh.SetUVs(4, kinds);
                mesh.subMeshCount = subs.Count;
                for (int i = 0; i < subs.Count; i++) mesh.SetTriangles(subs[i], i);
                if (only != null) mesh.RecalculateNormals(); // lớp phủ đất: sáng theo sườn đồi và vành hố
                mesh.RecalculateTangents();
                mesh.RecalculateBounds();
                _loaded?.TrackAsset(mesh);
                return (mesh, mats.ToArray());
            }

            public void Emit(Transform parent, string name, (Mesh mesh, Material[] mats) made, bool shadows)
            {
                if (made.mesh == null) return;
                Transform go = Node(name, parent);
                go.gameObject.AddComponent<MeshFilter>().sharedMesh = made.mesh;
                var r = go.gameObject.AddComponent<MeshRenderer>();
                r.sharedMaterials = made.mats;
                if (!shadows) r.shadowCastingMode = ShadowCastingMode.Off;
            }

            /// <summary>Đất A1 trộn mềm vào địa hình theo alpha của ảnh (shader riêng trong Resources nên có trong bản build).</summary>
            public void EmitSoil(Transform parent, string name, Batch batch, string texture)
            {
                Material m = Make(texture, texture, Color.white, 0f);
                var shader = Resources.Load<Shader>("Landmarks/TenTidesSoil");
                if (shader != null) m.shader = shader;
                m.renderQueue = -1;
                Emit(parent, name, Build(name, batch, m), false);
            }

            public void EmitDecal(Transform parent, string name, Batch batch, string texture) =>
                Emit(parent, name, Build(name, batch, Make(texture, texture, Color.white, 0.05f)), false);
        }
    }
}
