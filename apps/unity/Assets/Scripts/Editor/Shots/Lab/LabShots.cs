using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using TenTides.AtmosphereView;
using TenTides.Map;
using TenTides.Map.Lab;
using TenTides.TerrainView;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace TenTides.EditorTools.LabShots
{
    /// <summary>
    /// Ảnh kiểm khu nghiên cứu (1600×900, tầm mắt 1,7 m) trên Stalingrad, có điện và mất điện, kèm xuất bảng Boxes.
    /// Chạy: <c>TT_SHOTS_DIR=&lt;thư mục&gt; [TT_BOXES_OUT=&lt;tệp.json&gt;] unity_exec.sh &lt;worktree&gt; TenTides.EditorTools.LabShots.LabShots.Run</c>.
    /// </summary>
    public static class LabShots
    {
        private const int Width = 1600, Height = 900;

        public static void Run()
        {
            string dir = Environment.GetEnvironmentVariable("TT_SHOTS_DIR");
            if (string.IsNullOrEmpty(dir)) dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../Temp/LabShots"));
            Directory.CreateDirectory(dir);
            string json = Environment.GetEnvironmentVariable("TT_BOXES_OUT");
            if (!string.IsNullOrEmpty(json)) ExportBoxes(json);

            var log = new StringBuilder($"boxes={LabBoxes.Boxes.Count}\n");
            int code = 0;
            LoadedMap map = null;
            RenderTexture rt = null;
            SkyVisibilityHook sky = null;
            try
            {
                EditorSceneManager.OpenScene("Assets/Scenes/P2_Battle.unity", OpenSceneMode.Single);
                var loader = Object.FindFirstObjectByType<RoomMapLoader>();
                var atmo = Object.FindFirstObjectByType<AtmosphereController>();
                Camera cam = new SerializedObject(atmo).FindProperty("viewCamera").objectReferenceValue as Camera ?? Camera.main;
                foreach (Behaviour b in cam.GetComponents<Behaviour>())
                    if (b != null && b.GetType().FullName.Contains("Cinemachine")) b.enabled = false;

                var options = (MapVisualOptions)typeof(RoomMapLoader)
                    .GetMethod("BuildVisualOptions", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(loader, null);
                map = MapLoader.Load("stalingrad", 1u, options);
                FieldInfo current = typeof(RoomMapLoader).GetField("_currentMap", BindingFlags.Instance | BindingFlags.NonPublic);
                current.SetValue(loader, map);

                // Chỗ thử: khoảng trống nhất, san phẳng (chỗ thật do dữ liệu bản đồ quyết định).
                Vector2 spot = EmptySpot(map.Placements.boxes);
                float y = Flatten(map.Terrain, spot);
                LabStructure lab = AddToMap(map, -spot.x, y, spot.y, options.BoxMaterials); // như bản build

                foreach (TerrainTexturer t in Object.FindObjectsByType<TerrainTexturer>(FindObjectsSortMode.None)) t.Apply(map);
                atmo.BindMap(map);
                sky = SkyVisibilityHook.Create();

                rt = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                var read = new Texture2D(Width, Height, TextureFormat.RGBA32, false, false);
                cam.targetTexture = rt;
                cam.aspect = (float)Width / Height;
                cam.fieldOfView = 70f;

                Transform h = lab.transform;
                // Toạ độ nội dung → thế giới.
                Vector3 P(float x, float py, float z) => h.TransformPoint(new Vector3(-x, py, z));

                void Shot(string name, Vector3 from, Vector3 to)
                {
                    cam.transform.SetPositionAndRotation(from, Quaternion.LookRotation(to - from, Vector3.up));
                    atmo.Snap(0.4, "sunny", map.Meta.biome);
                    for (int i = 0; sky != null && i < 400; i++)
                    {
                        sky.Tick(map);
                        if (i > 2 && typeof(SkyVisibilityHook).GetField("_task", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(sky) == null) break;
                        Thread.Sleep(20);
                    }
                    for (int i = 0; i < 4; i++) cam.Render();
                    RenderTexture.active = rt;
                    read.ReadPixels(new Rect(0, 0, Width, Height), 0, 0, false);
                    read.Apply(false);
                    RenderTexture.active = null;
                    File.WriteAllBytes(Path.Combine(dir, name + ".png"), read.EncodeToPNG());
                }

                var views = new (string name, Vector3 from, Vector3 to)[]
                {
                    ("01_ext_front", P(-27f, 1.7f, -27f), P(-4f, 3.4f, -6f)),
                    ("02_ext_stairs", P(8f, 1.7f, 27f), P(-6f, 3f, 11f)),
                    ("03_ext_generator", P(-27f, 1.7f, 9f), P(-20f, 1.4f, 2f)),
                    ("04_corridor", P(-11.9f, 1.7f, -11f), P(-11.4f, 1.55f, 4f)),
                    ("05_flag", P(0f, 1.7f, -10.5f), P(0f, 1.9f, 2f)),
                    ("06_bay", P(-2.8f, 1.7f, 5f), P(2.5f, 2.6f, -3f)),
                    ("07_server", P(-14f, 1.7f, -7f), P(-18.5f, 1.2f, -2.5f)),
                    ("08_control", P(8.9f, 1.7f, -8.6f), P(2.5f, 1.2f, -7.6f)),
                    ("09_upper", P(-11f, 5.3f, 9.5f), P(0f, 4.4f, -3f)),
                };
                foreach (var v in views) Shot(v.name, v.from, v.to);
                lab.SetPower(false);
                foreach (var v in views)
                    if (v.name != "02_ext_stairs" && v.name != "01_ext_front") Shot(v.name + "_off", v.from, v.to);
                lab.SetPower(true);

                // Chồng khung va chạm.
                var verts = new List<Vector3>();
                var lines = new List<int>();
                int[] edges = { 0, 1, 1, 3, 3, 2, 2, 0, 4, 5, 5, 7, 7, 6, 6, 4, 0, 4, 1, 5, 2, 6, 3, 7 };
                foreach (BoxPlacement b in LabBoxes.Boxes)
                {
                    int n = verts.Count;
                    for (int i = 0; i < 8; i++)
                        verts.Add(new Vector3(-b.x + ((i & 1) - 0.5f) * b.w, b.y + (((i >> 2) & 1) - 0.5f) * b.h, b.z + (((i >> 1) & 1) - 0.5f) * b.d));
                    foreach (int e in edges) lines.Add(n + e);
                }
                var wire = new Mesh();
                wire.SetVertices(verts);
                wire.SetIndices(lines, MeshTopology.Lines, 0);
                var mat = new Material(TenTides.Settings.ShaderLibrary.ResolveUnlit());
                mat.SetColor("_BaseColor", new Color(0.1f, 1f, 0.4f));
                var overlay = new GameObject("Wire", typeof(MeshFilter), typeof(MeshRenderer));
                overlay.transform.SetParent(h, false);
                overlay.GetComponent<MeshFilter>().sharedMesh = wire;
                overlay.GetComponent<MeshRenderer>().sharedMaterial = mat;
                Shot("10_colliders", P(-30f, 14f, -30f), P(0f, 2f, 0f));
                Object.DestroyImmediate(overlay);
                // Cắt lớp: ẩn mái và sàn trên để thấy mặt bằng tầng trệt.
                cam.nearClipPlane = 44f - 2.9f;
                Shot("11_plan", P(0f, 44f, -0.01f), P(0f, 0f, 0f));

                int tris = 0, draws = 0;
                foreach (MeshFilter f in h.GetComponentsInChildren<MeshFilter>(false))
                {
                    tris += (int)f.sharedMesh.triangles.Length / 3;
                    draws += f.sharedMesh.subMeshCount;
                }
                log.AppendLine($"tris={tris} drawCalls={draws}");
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                log.AppendLine("LỖI: " + e);
                code = 1;
            }
            finally
            {
                sky?.Dispose();
                map?.Dispose();
                if (rt != null) rt.Release();
            }

            File.WriteAllText(Path.Combine(dir, "lab_shots.txt"), log.ToString());
            Debug.Log("[LabShots]\n" + log);
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        /// <summary>Nối khối của khu vào dữ liệu bản đồ đã nạp (để ánh sáng theo độ hở trời tính cả nhà) rồi đặt hình.</summary>
        internal static LabStructure AddToMap(LoadedMap map, float x, float y, float z, IReadOnlyDictionary<string, Material> surfaces)
        {
            BoxPlacement[] added = LabLayout.Placed(x, y, z, 0f);
            int n = map.Placements.boxes.Length;
            var all = new BoxPlacement[n + added.Length];
            map.Placements.boxes.CopyTo(all, 0);
            added.CopyTo(all, n);
            map.Placements.boxes = all;

            FieldInfo field = typeof(LoadedMap).GetField("_boxColliders", BindingFlags.Instance | BindingFlags.NonPublic);
            var colliders = new BoxCollider[all.Length];
            ((BoxCollider[])field.GetValue(map)).CopyTo(colliders, 0);
            for (int i = n; i < all.Length; i++)
            {
                var go = new GameObject("LabCol");
                go.transform.SetParent(map.Root.transform, false);
                go.transform.localPosition = new Vector3(-all[i].x, all[i].y, all[i].z);
                go.transform.localRotation = MapLoader.BoxRotation(all[i]);
                colliders[i] = go.AddComponent<BoxCollider>();
                colliders[i].size = new Vector3(all[i].w, all[i].h, all[i].d);
            }
            field.SetValue(map, colliders);
            return LabLayout.Place(map.Root.transform, all, new bool[all.Length], map, surfaces);
        }

        internal static Vector2 EmptySpot(BoxPlacement[] boxes)
        {
            var best = Vector2.zero;
            int fewest = int.MaxValue;
            for (float x = -130f; x <= 130f; x += 10f)
                for (float z = -130f; z <= 130f; z += 10f)
                {
                    int n = 0;
                    foreach (BoxPlacement b in boxes)
                        if (Mathf.Abs(-b.x - x) < 34f && Mathf.Abs(b.z - z) < 34f) n++;
                    if (n < fewest) { fewest = n; best = new Vector2(x, z); }
                }
            return best;
        }

        internal static float Flatten(Terrain terrain, Vector2 at)
        {
            TerrainData d = terrain.terrainData;
            Vector3 origin = terrain.transform.position;
            float y = terrain.SampleHeight(new Vector3(at.x, 0f, at.y)) + origin.y;
            int res = d.heightmapResolution;
            float[,] h = d.GetHeights(0, 0, res, res);
            for (int j = 0; j < res; j++)
                for (int i = 0; i < res; i++)
                {
                    float x = origin.x + i * d.size.x / (res - 1), z = origin.z + j * d.size.z / (res - 1);
                    if (Mathf.Abs(x - at.x) < 32f && Mathf.Abs(z - at.y) < 32f) h[j, i] = (y - origin.y) / d.size.y;
                }
            d.SetHeights(0, 0, h);
            return y;
        }

        private static void ExportBoxes(string path)
        {
            var sb = new StringBuilder("[\n");
            string F(float v) => v.ToString("0.###", CultureInfo.InvariantCulture);
            for (int i = 0; i < LabBoxes.Boxes.Count; i++)
            {
                BoxPlacement b = LabBoxes.Boxes[i];
                sb.Append($"  [{F(b.x)},{F(b.y)},{F(b.z)},{F(b.w)},{F(b.h)},{F(b.d)},{F(b.rot)},{F(b.pitch)},\"{b.mat}\",\"{b.tint}\",\"{b.part}\"]");
                sb.Append(i + 1 < LabBoxes.Boxes.Count ? ",\n" : "\n]\n");
            }
            File.WriteAllText(path, sb.ToString());
        }
    }
}
