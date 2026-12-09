using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using TenTides.Core.Protocol;
using TenTides.DestructionView;
using TenTides.Map;
using TenTides.Net;
using TenTides.Net.Schema;
using TenTides.Settings;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace TenTides.FxEditor
{
    /// <summary>
    /// Ảnh kiểm hiệu ứng A-FX (Edit mode, camera tạm, render vào RenderTexture rồi ghi PNG):
    /// tường sau 30 phát mỗi vật liệu, nhà sập (bụi cuộn + đống vụn), khói ngược sáng; đo thô thời gian render khói.
    /// Chạy: unity_exec.sh &lt;worktree&gt; TenTides.FxEditor.FxShotsImpl.All (TT_SHOT_DIR = thư mục ảnh).
    /// </summary>
    public static class FxShotsImpl
    {
        private const int W = 1280;
        private const int H = 800;

        /// <summary>Thư mục ảnh: biến môi trường TT_SHOT_DIR, mặc định Temp/FxShots trong dự án.</summary>
        public static string ShotDir()
        {
            string dir = Environment.GetEnvironmentVariable("TT_SHOT_DIR");
            if (string.IsNullOrEmpty(dir)) dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../Temp/FxShots"));
            Directory.CreateDirectory(dir);
            return dir;
        }

        public static void AtlasPreviews()
        {
            DecalAtlasGenerator.WritePreviews(ShotDir());
            Debug.Log("[FxShots] atlas previews → " + ShotDir());
        }

        /// <summary>Sinh asset (atlas decal + khói lit) rồi chụp hết.</summary>
        public static void GenerateAndShoot()
        {
            DecalAtlasGenerator.Generate();
            SmokeLitGenerator.Generate();
            AssetDatabase.Refresh();
            All();
        }

        public static void GenerateAssets()
        {
            DecalAtlasGenerator.Generate();
            SmokeLitGenerator.Generate();
            AssetDatabase.Refresh();
        }

        public static void All()
        {
            bool async = ShaderUtil.allowAsyncCompilation;
            ShaderUtil.allowAsyncCompilation = false; // tránh màu xanh lơ của shader đang biên dịch
            try
            {
                Walls();
                Smoke();
                Collapse();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
            finally
            {
                ShaderUtil.allowAsyncCompilation = async;
            }
        }

        // ------------------------------------------------------------------ tường 30 phát

        public static void Walls()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var created = new List<Object>();
            Light sun = MakeSun(created, Quaternion.Euler(38f, 150f, 0f), 1.25f);
            SetAmbient();

            var sceneLib = AssetDatabase.LoadAssetAtPath<DecalLibrary>("Assets/Settings/DecalLibrary.asset");
            DecalPool pool = null;

            var cases = new (string name, string mat, DecalKind kind, bool ground)[]
            {
                ("concrete", "Assets/Materials/Surfaces/concrete.mat", DecalKind.BulletConcrete, false),
                ("brick", "Assets/Materials/Surfaces/brick.mat", DecalKind.BulletConcrete, false),
                ("wood", "Assets/Materials/Surfaces/wood.mat", DecalKind.BulletWood, false),
                ("metal", "Assets/Materials/Surfaces/container.mat", DecalKind.BulletMetal, false),
                ("sandbag", "Assets/Materials/Surfaces/sandbag.mat", DecalKind.BulletSand, false),
                ("dirt", null, DecalKind.BulletDirt, true),
            };

            var rng = new System.Random(7);
            for (int c = 0; c < cases.Length; c++)
            {
                var (name, matPath, kind, ground) = cases[c];
                Vector3 origin = new Vector3(c * 10f, 0f, 0f);
                var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
                created.Add(wall);
                wall.name = "Wall_" + name;
                Material mat = matPath != null ? AssetDatabase.LoadAssetAtPath<Material>(matPath) : GroundMaterial(created, "dirt");
                wall.GetComponent<MeshRenderer>().sharedMaterial = mat;
                Vector3 normal;
                Vector3 camPos;
                Vector3 right, up;
                if (ground)
                {
                    wall.transform.position = origin + new Vector3(0f, -0.15f, 1.5f);
                    wall.transform.localScale = new Vector3(4f, 0.3f, 4f);
                    normal = Vector3.up;
                    right = Vector3.right;
                    up = Vector3.forward;
                    camPos = origin + new Vector3(0f, 1.3f, 0.1f);
                }
                else
                {
                    wall.transform.position = origin + new Vector3(0f, 1.2f, 1.5f);
                    wall.transform.localScale = new Vector3(3f, 2.4f, 0.3f);
                    normal = Vector3.back;
                    right = Vector3.right;
                    up = Vector3.up;
                    camPos = origin + new Vector3(0.1f, 1.25f, 0.25f);
                }
                // Mỗi tường một pool (bê tông và gạch cùng loại vết, chung pool thì vòng 32 ô bị tái dùng).
                pool = Track(created, new GameObject("DecalPool_" + name)).AddComponent<DecalPool>();
                pool.SetSeed(30 + c);
                pool.Prewarm(sceneLib);
                Vector3 surf = ground ? origin + new Vector3(0f, 0f, 1.5f) : origin + new Vector3(0f, 1.2f, 1.35f);
                for (int i = 0; i < 30; i++)
                {
                    // Chùm 30 phát như loạt liên thanh: lệch Gauss ~18 cm quanh tâm.
                    float gx = Gauss(rng) * 0.2f, gy = Gauss(rng) * 0.16f;
                    pool.Spawn(kind, surf + right * gx + up * gy, normal, 0.14f);
                }

                Camera cam = MakeCamera(created, camPos, surf, 50f);
                Save(cam, $"wall30_{name}.png");
                GameObject camGo = cam.gameObject;
                created.Remove(camGo);
                Object.DestroyImmediate(camGo);
            }
            Debug.Log($"[FxShots] walls done, decals active {pool.ActiveCount}, grid concrete {pool.TileGridOf(DecalKind.BulletConcrete)}");
            Cleanup(created);
            if (sun != null) Object.DestroyImmediate(sun.gameObject);
        }

        // ------------------------------------------------------------------ khói

        public static void Smoke()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var created = new List<Object>();
            SetAmbient();
            var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            created.Add(ground);
            ground.transform.position = new Vector3(0f, -0.5f, 20f);
            ground.transform.localScale = new Vector3(120f, 1f, 120f);
            ground.GetComponent<MeshRenderer>().sharedMaterial = GroundMaterial(created, "dirt");
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            created.Add(wall);
            wall.transform.position = new Vector3(-7f, 2f, 26f);
            wall.transform.localScale = new Vector3(6f, 4f, 0.4f);
            wall.GetComponent<MeshRenderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Surfaces/brick.mat");

            var fxGo = Track(created, new GameObject("SmokeFx"));
            var fx = fxGo.AddComponent<SmokeFx>();
            if (!fx.EnsureBuilt())
            {
                Debug.LogError("[FxShots] SmokeFx thiếu vật liệu — chạy GenerateAssets trước");
                Cleanup(created);
                return;
            }
            fx.ApplyWind(SmokeMath.WindFromGlobal(new Vector4(0.8f, 0.5f, 0.22f * 2f, 0f)));
            fx.EmitBlast(new Vector3(3f, 0f, 22f), big: true, "high");
            fx.EmitBlast(new Vector3(-2f, 0f, 30f), big: false, "high");
            for (float t = 0f; t < 6f; t += 1f / 14f) fx.EmitGrenadePuff(new Vector3(-4f, 0f, 18f), 18.0);
            for (int i = 0; i < 40; i++) fx.Simulate(0.05f);

            Camera cam = MakeCamera(created, new Vector3(0f, 2.2f, 0f), new Vector3(0f, 3f, 22f), 60f);
            Light sun = MakeSun(created, Quaternion.Euler(12f, 180f, 0f), 1.3f); // nắng thấp chiếu ngược vào camera
            Save(cam, "smoke_backlit.png");
            sun.transform.rotation = Quaternion.Euler(35f, 20f, 0f); // nắng sau lưng camera
            Save(cam, "smoke_frontlit.png");
            Debug.Log($"[FxShots] smoke particles {fx.ActiveParticleCount} wind {fx.Wind}");

            // Đo thô: thời gian render (CPU + chờ GPU xong) với và không có khói, 30 khung.
            double withSmoke = TimeRender(cam, 30);
            fx.Blast.GetComponent<ParticleSystemRenderer>().enabled = false;
            fx.Dense.GetComponent<ParticleSystemRenderer>().enabled = false;
            fx.Billow.GetComponent<ParticleSystemRenderer>().enabled = false;
            double noSmoke = TimeRender(cam, 30);
            string report = $"smoke particles={fx.ActiveParticleCount} render {W}x{H}: with={withSmoke:F2} ms, without={noSmoke:F2} ms, delta={withSmoke - noSmoke:F2} ms (editor batchmode, thô)";
            File.WriteAllText(Path.Combine(ShotDir(), "smoke_timing.txt"), report + "\n");
            Debug.Log("[FxShots] " + report);
            Cleanup(created);
        }

        // ------------------------------------------------------------------ nhà sập

        public static void Collapse()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var created = new List<Object>();
            SetAmbient();
            Light sun = MakeSun(created, Quaternion.Euler(40f, 135f, 0f), 1.25f);

            LoadedMap map = MapLoader.Load("stalingrad", 1u, null);
            try
            {
                BoxPlacement[] boxes = map.Placements.boxes;
                // Chọn nhà có nhiều khối nhất (building > 0).
                var counts = new Dictionary<int, int>();
                for (int i = 0; i < boxes.Length; i++)
                {
                    if (boxes[i].building <= 0) continue;
                    counts.TryGetValue(boxes[i].building, out int n);
                    counts[boxes[i].building] = n + 1;
                }
                int best = -1, bestN = 0;
                foreach (var kv in counts) if (kv.Value > bestN && kv.Value < 400) { best = kv.Key; bestN = kv.Value; }
                double cx = 0, cy = 0, cz = 0, minY = double.MaxValue, maxY = double.MinValue;
                var idxs = new List<int>();
                for (int i = 0; i < boxes.Length; i++)
                {
                    if (boxes[i].building != best) continue;
                    idxs.Add(i);
                    cx += boxes[i].x; cy += boxes[i].y; cz += boxes[i].z;
                    minY = Math.Min(minY, boxes[i].y - boxes[i].h * 0.5);
                    maxY = Math.Max(maxY, boxes[i].y + boxes[i].h * 0.5);
                }
                cx /= Math.Max(1, idxs.Count); cy /= Math.Max(1, idxs.Count); cz /= Math.Max(1, idxs.Count);
                double rad = 0;
                foreach (int i in idxs) rad = Math.Max(rad, Math.Sqrt((boxes[i].x - cx) * (boxes[i].x - cx) + (boxes[i].z - cz) * (boxes[i].z - cz)));

                var dwGo = Track(created, new GameObject("DestructionWorld"));
                var dw = dwGo.AddComponent<DestructionWorld>();
                dw.SetQualityOverride("high");
                dw.BindLoadedMap(map);
                var state = new IslandState { mode = "battle", battleMode = "war", phase = "battle" };
                dw.ReconcileState(state);

                Vector3 center = NetClient.WebToUnityPosition(cx, minY, cz);
                // Chọn hướng nhìn không bị nhà khác che (khối đã vỡ sẽ tắt collider, nên thử trước khi phá).
                Physics.SyncTransforms();
                Vector3 target = center + Vector3.up * 3f;
                Vector3 camPos = center + new Vector3((float)rad * 1.2f + 16f, 14f, -(float)rad * 1.2f - 16f);
                var own = new HashSet<Collider>();
                foreach (int i in idxs) { BoxCollider bc = map.GetBoxCollider(i); if (bc != null) own.Add(bc); }
                for (int k = 0; k < 16; k++)
                {
                    float ang = k / 16f * Mathf.PI * 2f;
                    float dist = (float)rad + 18f;
                    Vector3 cand = center + new Vector3(Mathf.Cos(ang) * dist, 10f, Mathf.Sin(ang) * dist);
                    bool blocked = false;
                    foreach (RaycastHit hit in Physics.RaycastAll(cand, (target - cand).normalized, Vector3.Distance(cand, target)))
                    {
                        if (!own.Contains(hit.collider)) { blocked = true; break; }
                    }
                    if (!blocked) { camPos = cand; break; }
                }
                Camera cam = MakeCamera(created, camPos, target, 55f);
                Save(cam, "collapse_0_before.png");

                foreach (int i in idxs) state.broken[i.ToString()] = 255;
                dw.ReconcileState(state);
                dw.HandleCollapse(new CollapseMessage { building = best, x = cx, y = minY, z = cz, r = rad, h = maxY - minY });
                Step(dw, 1.2f);
                Save(cam, "collapse_1_dust.png");
                Step(dw, 3.0f);
                Save(cam, "collapse_2_billow.png");
                dw.Smoke.ClearAll();
                Step(dw, 6f);
                Save(cam, "collapse_3_rubble.png");
                Camera close = MakeCamera(created, center + new Vector3(4f, 2.2f, -5f), center + new Vector3(0f, 0.3f, 0f), 60f);
                Save(close, "collapse_4_rubble_close.png");
                File.WriteAllText(Path.Combine(ShotDir(), "collapse_info.txt"),
                    $"stalingrad building {best}: boxes={idxs.Count} radius={rad:F1} h={maxY - minY:F1} broken={dw.BrokenBoxCount} rubblePiles={dw.Rubble.ActivePileCount}\n");
                Debug.Log($"[FxShots] collapse building {best} boxes {idxs.Count} piles {dw.Rubble.ActivePileCount}");
                for (int k = 0, shown = 0; k < RubbleField.MaxPiles && shown < 6; k++)
                {
                    if (!dw.Rubble.TryGetPile(k, out RubblePile p, out int bi)) continue;
                    shown++;
                    Vector3 up = NetClient.WebToUnityPosition(p.X, p.Y, p.Z);
                    float th = map.Terrain != null ? map.Terrain.SampleHeight(up) + map.Terrain.transform.position.y : float.NaN;
                    Debug.Log($"[FxShots] pile {k} box {bi} at {up} terrain {th} size {p.HalfLong}x{p.HalfShort}x{p.Height}");
                }
            }
            finally
            {
                Cleanup(created);
                map?.Dispose();
                if (sun != null) Object.DestroyImmediate(sun.gameObject);
            }
        }

        private static void Step(DestructionWorld dw, float seconds)
        {
            for (float t = 0f; t < seconds; t += 0.05f)
            {
                dw.DebrisPool.Step(0.05f);
                dw.Smoke.Simulate(0.05f);
            }
        }

        // ------------------------------------------------------------------ tiện ích

        internal static T Track<T>(List<Object> list, T o) where T : Object
        {
            list.Add(o);
            return o;
        }

        private static float Gauss(System.Random rng)
        {
            double u1 = 1.0 - rng.NextDouble(), u2 = rng.NextDouble();
            return (float)(Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2));
        }

        internal static void SetAmbient()
        {
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.55f, 0.62f, 0.72f);
            RenderSettings.ambientEquatorColor = new Color(0.45f, 0.45f, 0.42f);
            RenderSettings.ambientGroundColor = new Color(0.25f, 0.22f, 0.2f);
            RenderSettings.fog = false;
            DynamicGI.UpdateEnvironment(); // SH môi trường cho hạt lit/vật thể (trong trận Atmosphere tự làm)
        }

        internal static Light MakeSun(List<Object> created, Quaternion rot, float intensity)
        {
            var go = new GameObject("FxShotSun");
            var l = go.AddComponent<Light>();
            l.type = LightType.Directional;
            l.intensity = intensity;
            l.color = new Color(1f, 0.95f, 0.86f);
            l.shadows = LightShadows.Soft;
            go.transform.rotation = rot;
            created.Add(go);
            return l;
        }

        internal static Camera MakeCamera(List<Object> created, Vector3 pos, Vector3 look, float fov)
        {
            var go = new GameObject("FxShotCam");
            created.Add(go);
            var cam = go.AddComponent<Camera>();
            cam.transform.position = pos;
            cam.transform.LookAt(look);
            cam.fieldOfView = fov;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 600f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.62f, 0.72f, 0.84f);
            var data = go.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            data.renderPostProcessing = false;
            data.requiresDepthTexture = true;
            return cam;
        }

        internal static Material GroundMaterial(List<Object> created, string name)
        {
            var mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>($"Assets/Textures/Ground/{name}/{name}_diff_2k.jpg"));
            Texture2D nrm = AssetDatabase.LoadAssetAtPath<Texture2D>($"Assets/Textures/Ground/{name}/{name}_nor_gl_2k.png");
            if (nrm != null)
            {
                mat.SetTexture("_BumpMap", nrm);
                mat.EnableKeyword("_NORMALMAP");
            }
            mat.SetTextureScale("_BaseMap", new Vector2(2f, 2f));
            mat.SetFloat("_Smoothness", 0.1f);
            created.Add(mat);
            return mat;
        }

        internal static void Save(Camera cam, string file)
        {
            var rt = RenderTexture.GetTemporary(W, H, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            rt.antiAliasing = 4;
            cam.targetTexture = rt;
            cam.Render();
            cam.Render(); // khung hai: bóng/decal đã cập nhật
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            cam.targetTexture = null;
            RenderTexture.ReleaseTemporary(rt);
            File.WriteAllBytes(Path.Combine(ShotDir(), file), tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
        }

        internal static double TimeRender(Camera cam, int frames)
        {
            var rt = RenderTexture.GetTemporary(W, H, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt;
            cam.Render();
            AsyncGPUReadback.Request(rt).WaitForCompletion();
            var sw = Stopwatch.StartNew();
            for (int i = 0; i < frames; i++)
            {
                cam.Render();
                AsyncGPUReadback.Request(rt).WaitForCompletion();
            }
            sw.Stop();
            cam.targetTexture = null;
            RenderTexture.ReleaseTemporary(rt);
            return sw.Elapsed.TotalMilliseconds / frames;
        }

        internal static void Cleanup(List<Object> created)
        {
            for (int i = created.Count - 1; i >= 0; i--)
            {
                if (created[i] != null) Object.DestroyImmediate(created[i]);
            }
            created.Clear();
        }
    }
}
