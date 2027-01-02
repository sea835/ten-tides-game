using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using TenTides.AtmosphereView;
using TenTides.GrassView;
using TenTides.Map;
using TenTides.Map.Airfield;
using TenTides.Settings;
using TenTides.TerrainView;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace TenTides.EditorTools.AirfieldShots
{
    /// <summary>
    /// Ảnh kiểm tra W31-field (1600×900): từng công trình sân bay từ ngoài và trong (tầm mắt 1,7 m), cả cụm bên
    /// đường băng Điện Biên, ban đêm có đèn phát sáng, và ảnh chồng khung khối va chạm lên hình.
    /// Chạy: <c>TT_SHOTS_DIR=&lt;thư mục&gt; unity_exec.sh &lt;worktree&gt; TenTides.EditorTools.AirfieldShots.AirfieldShots.Run</c>.
    /// </summary>
    public static class AirfieldShots
    {
        private const int Width = 1600;
        private const int Height = 900;
        private const float EyeHeight = 1.7f;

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
            if (string.IsNullOrEmpty(dir)) dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../Temp/AirfieldShots"));
            Directory.CreateDirectory(dir);
            var log = new StringBuilder();
            int code = 0;

            EditorSceneManager.OpenScene("Assets/Scenes/P2_Battle.unity", OpenSceneMode.Single);
            Rig rig = Setup("dienbien", 1u);
            var overlayObjects = new List<Object>();
            GameObject cluster = null;

            try
            {
                IReadOnlyDictionary<string, Material> mats = rig.VisualOptions?.BoxMaterials;
                cluster = new GameObject("AirfieldPreviewCluster");
                cluster.transform.SetParent(rig.Map.Root.transform, false);

                // Vị trí đặt bên đường băng Điện Biên (Unity x = +120, z = -140..100, nửa rộng 14) không chắn đường băng.
                GameObject hangar = Place(cluster.transform, rig.Map, 149f, 64f, -90f,
                    p => AirfieldHangar.Build(p, mats, rig.Map, true));
                GameObject tower = Place(cluster.transform, rig.Map, 146f, 12f, -90f,
                    p => AirfieldControlTower.Build(p, mats, rig.Map, true));
                GameObject tankIntact = Place(cluster.transform, rig.Map, 96f, -55f, 0f,
                    p => AirfieldFuelTank.Build(p, false, mats, rig.Map, true));
                GameObject tankWreck = Place(cluster.transform, rig.Map, 96f, -68f, 35f,
                    p => AirfieldFuelTank.Build(p, true, mats, rig.Map, true));
                GameObject windsock = Place(cluster.transform, rig.Map, 103f, -25f, 0f,
                    p => AirfieldRunwayLights.BuildWindsock(p, mats, rig.Map, true));

                // Cụm đồ lặt vặt trên sân đỗ trước cửa nhà chứa.
                GameObject propGroup = new GameObject("PropsCluster");
                propGroup.transform.SetParent(cluster.transform, false);
                Vector3 propOrigin = Ground(rig.Map, 134f, 60f);
                propGroup.transform.position = propOrigin;
                GameObject bombCart = PlaceLocal(propGroup.transform, new Vector3(0f, 0f, 0f), 20f,
                    p => AirfieldBombCart.Build(p, mats, rig.Map, true));
                GameObject ladder = PlaceLocal(propGroup.transform, new Vector3(2.4f, 0f, 1.5f), -15f,
                    p => AirfieldCockpitLadder.Build(p, mats, rig.Map, true));
                GameObject crates = PlaceLocal(propGroup.transform, new Vector3(2.2f, 0f, -2.0f), 10f,
                    p => AirfieldCrateStack.Build(p, mats, rig.Map, true));
                GameObject ext = PlaceLocal(propGroup.transform, new Vector3(-1.8f, 0f, 1.2f), 40f,
                    p => AirfieldExtinguisher.Build(p, mats, rig.Map, true));

                // Đèn đường băng dọc hai mép (Unity x = 106,5 và 133,5) + đầu/cuối băng và dải đèn dừng đầu nam z = -112.
                var edges = new List<Vector3>();
                for (float z = -100f; z <= 100f; z += 20f)
                {
                    edges.Add(Ground(rig.Map, 106.5f, z));
                    edges.Add(Ground(rig.Map, 133.5f, z));
                }
                var thresholds = new List<(Vector3 pos, Quaternion rot)>();
                foreach (float x in new[] { 109f, 114f, 119f, 121f, 126f, 131f })
                {
                    thresholds.Add((Ground(rig.Map, x, -112f), Quaternion.Euler(0f, 180f, 0f)));
                    thresholds.Add((Ground(rig.Map, x, -80f), Quaternion.identity));
                    thresholds.Add((Ground(rig.Map, x, 100f), Quaternion.Euler(0f, 180f, 0f)));
                }
                GameObject lightCluster = AirfieldRunwayLights.BuildLightingCluster(cluster.transform, edges, thresholds, mats, rig.Map);

                // Ghi log tam giác và draw call thật.
                LogStats(log, "Hangar", hangar);
                LogStats(log, "ControlTower", tower);
                LogStats(log, "FuelTank_Intact", tankIntact);
                LogStats(log, "FuelTank_Wreck", tankWreck);
                LogStats(log, "Windsock", windsock);
                LogStats(log, "LightingCluster", lightCluster);
                LogStats(log, "BombCart", bombCart);
                LogStats(log, "CockpitLadder", ladder);
                LogStats(log, "CrateStack", crates);
                LogStats(log, "Extinguisher", ext);

                // 1-2. Nhà chứa máy bay: ngoài và trong (tầm mắt 1,7 m).
                Pose(rig, hangar.transform.TransformPoint(new Vector3(-4f, EyeHeight, 22f)),
                    hangar.transform.TransformPoint(new Vector3(0f, 3.2f, 0f)));
                Shot(rig, dir, "01_hangar_ext", 0.38, "sunny", log);

                Pose(rig, hangar.transform.TransformPoint(new Vector3(-3.5f, EyeHeight, 9.5f)),
                    hangar.transform.TransformPoint(new Vector3(2.0f, 4.2f, -11.5f)));
                Shot(rig, dir, "02_hangar_int", 0.38, "sunny", log);

                // 3-5. Đài chỉ huy: ngoài, cầu thang trong, phòng kính đỉnh (tầm mắt 1,7 m).
                Pose(rig, tower.transform.TransformPoint(new Vector3(-4f, EyeHeight, -16f)),
                    tower.transform.TransformPoint(new Vector3(0f, 6.2f, 0f)));
                Shot(rig, dir, "03_tower_ext", 0.38, "sunny", log);

                Pose(rig, tower.transform.TransformPoint(new Vector3(-0.8f, EyeHeight, -3.5f)),
                    tower.transform.TransformPoint(new Vector3(2.6f, 2.4f, 1.5f)));
                Shot(rig, dir, "04_tower_int_stairs", 0.38, "sunny", log);

                Pose(rig, tower.transform.TransformPoint(new Vector3(1.8f, 7.6f + EyeHeight, 1.5f)),
                    tower.transform.TransformPoint(new Vector3(-1.4f, 8.4f, -1.6f)));
                Shot(rig, dir, "05_tower_int_cab", 0.38, "sunny", log);

                // 6-7. Bồn nhiên liệu nguyên & cháy vỡ (tầm mắt 1,7 m).
                Pose(rig, tankIntact.transform.TransformPoint(new Vector3(-6.2f, EyeHeight, 7.5f)),
                    tankIntact.transform.TransformPoint(new Vector3(0.2f, 2.7f, 0f)));
                Shot(rig, dir, "06_fueltank_intact", 0.38, "sunny", log);

                Pose(rig, tankWreck.transform.TransformPoint(new Vector3(-6.2f, EyeHeight, 7.5f)),
                    tankWreck.transform.TransformPoint(new Vector3(-0.2f, 1.5f, 0.3f)));
                Shot(rig, dir, "07_fueltank_wreck", 0.38, "sunny", log);

                // 8. Đèn đường băng + cột gió ban ngày (tầm mắt 1,7 m).
                Vector3 lightRef = Ground(rig.Map, 104.5f, -25f);
                Pose(rig, Ground(rig.Map, 102f, -45f) + Vector3.up * EyeHeight,
                    new Vector3(104.5f, lightRef.y + 2.6f, -25f));
                Shot(rig, dir, "08_runway_lights_windsock", 0.38, "sunny", log);

                // 9. Đồ lặt vặt (tầm mắt 1,7 m).
                Pose(rig, propOrigin + new Vector3(-3.6f, EyeHeight, -3.2f), propOrigin + new Vector3(0.6f, 0.7f, 0.2f));
                Shot(rig, dir, "09_props_closeup", 0.38, "sunny", log);

                // 10. Cả cụm bên đường băng Điện Biên.
                Pose(rig, Ground(rig.Map, 82f, -18f) + Vector3.up * 26f, Ground(rig.Map, 134f, 32f) + Vector3.up * 3f);
                Shot(rig, dir, "10_airfield_cluster_runway", 0.38, "sunny", log);

                // 11. Ban đêm có đèn đường băng phát sáng (đủ ba màu đỏ, trắng ấm, xanh lá trong khung).
                Pose(rig, Ground(rig.Map, 120f, -128f) + Vector3.up * EyeHeight, Ground(rig.Map, 120f, -20f) + Vector3.up * 1.2f);
                rig.Atmo.Snap(0.92, "sunny", rig.Biome);
                lightCluster.GetComponentInChildren<AirfieldRunwayHaloUpdater>()?.UpdateForCamera(rig.Cam);
                Shot(rig, dir, "11_airfield_night_lights", 0.92, "sunny", log);

                // 12. Chồng khung khối va chạm lên hình (nhà chứa + đài + đồ lặt vặt).
                Shader unlit = ShaderLibrary.ResolveUnlit();
                var wireMat = new Material(unlit) { name = "AirfieldWireframe" };
                wireMat.SetColor("_BaseColor", new Color(0.15f, 1f, 0.45f, 1f));
                overlayObjects.Add(wireMat);
                overlayObjects.Add(CreateWireOverlay(hangar.transform, AirfieldHangar.Boxes, wireMat, overlayObjects));
                overlayObjects.Add(CreateWireOverlay(tower.transform, AirfieldControlTower.Boxes, wireMat, overlayObjects));
                overlayObjects.Add(CreateWireOverlay(tankIntact.transform, AirfieldFuelTank.BoxesIntact, wireMat, overlayObjects));
                overlayObjects.Add(CreateWireOverlay(bombCart.transform, AirfieldBombCart.Boxes, wireMat, overlayObjects));
                overlayObjects.Add(CreateWireOverlay(crates.transform, AirfieldCrateStack.Boxes, wireMat, overlayObjects));

                Pose(rig, hangar.transform.TransformPoint(new Vector3(-16f, 6.5f, 22f)),
                    hangar.transform.TransformPoint(new Vector3(0f, 3.8f, 0f)));
                Shot(rig, dir, "12_colliders_overlay", 0.38, "sunny", log);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                log.AppendLine("LỖI: " + e);
                code = 1;
            }
            finally
            {
                for (int i = overlayObjects.Count - 1; i >= 0; i--)
                    if (overlayObjects[i] != null) Object.DestroyImmediate(overlayObjects[i]);
                if (cluster != null) Object.DestroyImmediate(cluster);
                Teardown(rig);
            }

            File.WriteAllText(Path.Combine(dir, "airfield_shots.txt"), log.ToString());
            Debug.Log("[AirfieldShots]\n" + log);
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        private static GameObject Place(
            Transform parent, LoadedMap map, float unityX, float unityZ, float yawDeg, Func<Transform, GameObject> build)
        {
            GameObject go = build(parent);
            go.transform.position = Ground(map, unityX, unityZ);
            go.transform.rotation = Quaternion.Euler(0f, yawDeg, 0f);
            return go;
        }

        private static GameObject PlaceLocal(
            Transform parent, Vector3 localPos, float yawDeg, Func<Transform, GameObject> build)
        {
            GameObject go = build(parent);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.Euler(0f, yawDeg, 0f);
            return go;
        }

        private static Vector3 Ground(LoadedMap map, float x, float z)
        {
            float y = map.Terrain != null
                ? map.Terrain.SampleHeight(new Vector3(x, 0f, z)) + map.Terrain.transform.position.y
                : 0f;
            return new Vector3(x, y, z);
        }

        private static void LogStats(StringBuilder log, string name, GameObject go)
        {
            int tris = 0, dc = 0;
            foreach (MeshFilter mf in go.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh != null) tris += mf.sharedMesh.triangles.Length / 3;
                MeshRenderer mr = mf.GetComponent<MeshRenderer>();
                if (mr != null) dc += mr.sharedMaterials.Length;
            }
            log.AppendLine($"[stats] {name}: tris={tris}, drawCalls={dc}");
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
