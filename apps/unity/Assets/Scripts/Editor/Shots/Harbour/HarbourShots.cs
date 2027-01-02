using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using TenTides.AtmosphereView;
using TenTides.GrassView;
using TenTides.Map;
using TenTides.Map.Airfield;
using TenTides.Map.Harbour;
using TenTides.Settings;
using TenTides.TerrainView;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace TenTides.EditorTools.HarbourShots
{
    /// <summary>
    /// Ảnh kiểm bến cảng W32 (1600×900) trên bản đồ Alamein và xuất bảng khối.
    /// Chạy: <c>TT_SHOTS_DIR=&lt;thư mục&gt; TT_BOXES_OUT=&lt;tệp json&gt; unity_exec.sh &lt;worktree&gt; TenTides.EditorTools.HarbourShots.HarbourShots.Run</c>.
    /// </summary>
    public static class HarbourShots
    {
        private const int Width = 1600;
        private const int Height = 900;
        private const float Eye = 1.7f;

        private sealed class Rig
        {
            public RoomMapLoader Loader;
            public AtmosphereController Atmo;
            public GrassField Grass;
            public Camera Cam;
            public LoadedMap Map;
            public MapVisualOptions VisualOptions;
            public RenderTexture Rt;
            public Texture2D Readback;
            public string Biome;
        }

        public static void Run()
        {
            string dir = Environment.GetEnvironmentVariable("TT_SHOTS_DIR");
            if (string.IsNullOrEmpty(dir)) dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../Temp/HarbourShots"));
            Directory.CreateDirectory(dir);
            ExportBoxes(Environment.GetEnvironmentVariable("TT_BOXES_OUT") ?? Path.Combine(dir, "harbour-boxes.json"));
            var log = new StringBuilder();
            int code = 0;

            EditorSceneManager.OpenScene("Assets/Scenes/P2_Battle.unity", OpenSceneMode.Single);
            Rig rig = null;
            var temp = new List<Object>();
            try
            {
                rig = Setup("alamein", 1u);
                var holder = new GameObject("HarbourPreview").transform;
                holder.position = new Vector3(-HarbourLayout.SiteX, AirfieldLayout.GroundY, HarbourLayout.SiteZ);
                temp.Add(holder.gameObject);
                // Dữ liệu bản đồ hiện còn nhà cảng cũ ở đây: ẩn phần vẽ quanh nền rồi dựng lại cầu tàu để chụp.
                if (!HasHarbourData(rig.Map)) ClearSite(rig.Map, holder.position);
                IReadOnlyDictionary<string, Material> mats = rig.VisualOptions?.BoxMaterials;
                GameObject visual = HarbourMeshes.Build(holder, rig.Map, mats);
                var pier = GameObject.CreatePrimitive(PrimitiveType.Cube);
                pier.transform.SetParent(holder, false);
                pier.transform.localPosition = new Vector3(-10f, -0.4f, 34f);
                pier.transform.localScale = new Vector3(8f, 0.8f, 34f);
                pier.GetComponent<MeshRenderer>().sharedMaterial = mats["concrete"];

                GameObject yard = HarbourYard.Build(holder, rig.Map, mats);
                Mesh mesh = visual.GetComponentInChildren<MeshFilter>().sharedMesh;
                log.AppendLine($"[stats] boxes={HarbourLayout.Boxes.Count} tris={mesh.triangles.Length / 3} craneTris={HarbourMeshes.LastCraneTriangles} drawCalls={mesh.subMeshCount} containers={HarbourLayout.Containers.Sum(c => c.Levels)}");
                Mesh floor = yard.GetComponentInChildren<MeshFilter>().sharedMesh;
                log.AppendLine($"[stats] yard tris={floor.triangles.Length / 3} drawCalls={floor.subMeshCount}");

                void View(string name, float u, float y, float v, float tu, float ty, float tv)
                {
                    Pose(rig, holder.TransformPoint(new Vector3(-u, y, v)), holder.TransformPoint(new Vector3(-tu, ty, tv)));
                    Shot(rig, dir, name, 0.38, "sunny", log);
                }

                View("01_ext_land", -34f, Eye, -32f, 0f, 5f, 0f);
                View("02_ext_sea", 10f, Eye, 46f, -2f, 5f, 0f);
                View("03_aerial", -30f, 38f, -34f, 0f, 0f, 2f);
                View("04_ext_east", 44f, Eye, -10f, 4f, 5f, 2f);
                View("05_aisle", -18f, Eye, -8f, 0f, 1.8f, -8.6f);
                View("06_flag", -11f, Eye, -8.5f, 4f, 2.5f, 1f);
                View("07_open_container", -1.2f, Eye, -16.4f, -12f, 1.3f, -16.9f);
                View("08_warehouse_int", -18f, Eye, 3.5f, -24f, 1.8f, 13f);
                View("09_office", 15f, Eye, 2f, 22f, 1.6f, 8f);
                View("10_crane_under", 0f, Eye, -12f, 8f, 11f, 2f);
                View("11_stairs", 25f, Eye, -17f, 12f, 6f, -15f);
                View("12_cabin", 8.6f, HarbourLayout.DeckY + Eye, 0.6f, -14f, 3f, -6f);
                View("13_pier", 9f, Eye, 20f, 12f, 0.5f, 36f);

                var wire = new Material(ShaderLibrary.ResolveUnlit()) { name = "HarbourWire" };
                wire.SetColor("_BaseColor", new Color(0.15f, 1f, 0.45f, 1f));
                temp.Add(wire);
                CreateWireOverlay(holder, HarbourLayout.Boxes, wire, temp);
                View("14_colliders", -34f, 22f, -30f, 0f, 2f, 0f);
                View("15_colliders_eye", -11f, Eye, -8.5f, 4f, 2.5f, 1f);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                log.AppendLine("LỖI: " + e);
                code = 1;
            }
            finally
            {
                for (int i = temp.Count - 1; i >= 0; i--)
                    if (temp[i] != null) Object.DestroyImmediate(temp[i]);
                Teardown(rig);
            }

            File.WriteAllText(Path.Combine(dir, "harbour_shots.txt"), log.ToString());
            Debug.Log("[HarbourShots]\n" + log);
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        /// <summary>Mỗi dòng [x,y,z,w,h,d,rot,pitch,mat,tint,part], gốc giữa nền, mặt sân y=0.</summary>
        private static void ExportBoxes(string path)
        {
            string N(float f) => ((float)Math.Round(f, 3)).ToString(CultureInfo.InvariantCulture);
            var rows = HarbourLayout.Boxes.Select(b =>
                $"[{N(b.x)},{N(b.y)},{N(b.z)},{N(b.w)},{N(b.h)},{N(b.d)},0,0,\"{b.mat}\",\"{b.tint}\",\"{b.part}\"]");
            File.WriteAllText(path, "[\n" + string.Join(",\n", rows) + "\n]\n");
        }

        private static bool HasHarbourData(LoadedMap map) => map.Root.GetComponentInChildren<AirfieldStructure>() != null
            && map.Root.transform.Find("HarbourStructure") != null;

        private static void ClearSite(LoadedMap map, Vector3 center)
        {
            var area = new Bounds(center + new Vector3(0f, 10f, 10f), new Vector3(70f, 60f, 60f));
            foreach (MeshRenderer r in map.Root.GetComponentsInChildren<MeshRenderer>())
            {
                if (map.WaterObject != null && r.transform.IsChildOf(map.WaterObject.transform)) continue;
                if (area.Intersects(r.bounds) && r.bounds.size.x < 120f) r.enabled = false;
            }
        }

        private static GameObject CreateWireOverlay(Transform target, IReadOnlyList<BoxPlacement> boxes, Material wireMat, List<Object> tracked)
        {
            var verts = new List<Vector3>(boxes.Count * 8);
            var indices = new List<int>(boxes.Count * 24);
            int[] edges = { 0, 1, 1, 2, 2, 3, 3, 0, 4, 5, 5, 6, 6, 7, 7, 4, 0, 4, 1, 5, 2, 6, 3, 7 };

            for (int b = 0; b < boxes.Count; b++)
            {
                BoxPlacement box = boxes[b];
                Vector3 c = new Vector3(-box.x, box.y, box.z);
                Quaternion r = MapLoader.BoxRotation(box);
                Vector3 h = new Vector3(box.w, box.h, box.d) * 0.5f;
                int baseIdx = verts.Count;
                Vector3[] corners =
                {
                    new Vector3(-h.x, -h.y, -h.z), new Vector3(h.x, -h.y, -h.z),
                    new Vector3(h.x, -h.y, h.z), new Vector3(-h.x, -h.y, h.z),
                    new Vector3(-h.x, h.y, -h.z), new Vector3(h.x, h.y, -h.z),
                    new Vector3(h.x, h.y, h.z), new Vector3(-h.x, h.y, h.z),
                };
                for (int i = 0; i < 8; i++) verts.Add(c + r * corners[i]);
                for (int i = 0; i < edges.Length; i++) indices.Add(baseIdx + edges[i]);
            }

            var mesh = new Mesh { name = target.name + "_Wire" };
            tracked?.Add(mesh);
            mesh.SetVertices(verts);
            mesh.SetIndices(indices, MeshTopology.Lines, 0);
            mesh.RecalculateBounds();

            var go = new GameObject(target.name + "_WireOverlay");
            go.transform.SetParent(target, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = wireMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            return go;
        }

        private static Rig Setup(string mapId, uint seed)
        {
            var rig = new Rig
            {
                Loader = Object.FindFirstObjectByType<RoomMapLoader>(),
                Atmo = Object.FindFirstObjectByType<AtmosphereController>(),
                Grass = Object.FindFirstObjectByType<GrassField>(),
            };
            if (rig.Loader == null || rig.Atmo == null) throw new InvalidOperationException("Cảnh thiếu RoomMapLoader/AtmosphereController");
            rig.Cam = new SerializedObject(rig.Atmo).FindProperty("viewCamera").objectReferenceValue as Camera ?? Camera.main;
            if (rig.Cam == null) throw new InvalidOperationException("Cảnh thiếu camera chính");
            foreach (Behaviour b in rig.Cam.GetComponents<Behaviour>())
            {
                if (b != null && b.GetType().FullName != null && b.GetType().FullName.Contains("Cinemachine")) b.enabled = false;
            }

            rig.VisualOptions = (MapVisualOptions)typeof(RoomMapLoader)
                .GetMethod("BuildVisualOptions", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(rig.Loader, null);
            rig.Map = MapLoader.Load(mapId, seed, rig.VisualOptions);
            rig.Biome = rig.Map.Meta != null ? rig.Map.Meta.biome : "jungle";
            typeof(RoomMapLoader).GetField("_currentMap", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(rig.Loader, rig.Map);
            foreach (TerrainTexturer t in Object.FindObjectsByType<TerrainTexturer>(FindObjectsSortMode.None)) t.Apply(rig.Map);
            if (rig.Grass != null) rig.Grass.BuildNow(rig.Map);
            rig.Atmo.BindMap(rig.Map);

            rig.Rt = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 1 };
            rig.Rt.Create();
            rig.Readback = new Texture2D(Width, Height, TextureFormat.RGBA32, false, false);
            rig.Cam.targetTexture = rig.Rt;
            rig.Cam.aspect = (float)Width / Height;
            return rig;
        }

        private static void Teardown(Rig rig)
        {
            if (rig == null) return;
            if (rig.Cam != null) rig.Cam.targetTexture = null;
            if (rig.Atmo != null) rig.Atmo.BindMap(null);
            if (rig.Loader != null) typeof(RoomMapLoader).GetField("_currentMap", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(rig.Loader, null);
            rig.Map?.Dispose();
            if (rig.Rt != null) { rig.Rt.Release(); Object.DestroyImmediate(rig.Rt); }
            if (rig.Readback != null) Object.DestroyImmediate(rig.Readback);
        }

        private static void Pose(Rig rig, Vector3 pos, Vector3 lookAt)
        {
            rig.Cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(lookAt - pos, Vector3.up));
            rig.Cam.fieldOfView = 62f;
        }

        private static void Shot(Rig rig, string dir, string name, double clock, string weather, StringBuilder log)
        {
            rig.Atmo.Snap(clock, weather, rig.Biome);
            for (int i = 0; i < 4; i++) rig.Cam.Render();

            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = rig.Rt;
            rig.Readback.ReadPixels(new Rect(0, 0, Width, Height), 0, 0, false);
            rig.Readback.Apply(false);
            RenderTexture.active = prev;
            string path = Path.Combine(dir, name + ".png");
            File.WriteAllBytes(path, rig.Readback.EncodeToPNG());
            log.AppendLine($"{name}: clock={clock} weather={weather} -> {path}");
        }
    }
}
