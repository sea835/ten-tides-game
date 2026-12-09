using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using TenTides.DestructionView;
using TenTides.Map;
using TenTides.Net;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace TenTides.FxEditor
{
    /// <summary>
    /// Ảnh kiểm khói mềm (B-VIS-10, Edit mode, camera tạm): nạp map stalingrad bằng MapLoader, đặt cụm khói bom khói / khói nổ
    /// (SmokeFx), khói súng-xe (hệ hạt cùng cấu hình pool Weapon/Vehicle với Mat_Fx_Smoke) và bụi DebrisPool trên đất và sát
    /// tường một nhà; chụp TRƯỚC (texture khói cũ mép cứng + bụi khối cầu, nạp từ thư mục TT_BEFORE_DIR) và SAU (asset hiện
    /// tại), ngược sáng và xuôi sáng. Ảnh "trước" dựng lại bằng vật liệu sao chép trong bộ nhớ, không có normal map.
    /// Chạy qua TenTides.EditorTools.Shots.SmokeShots (TT_SHOT_DIR = thư mục ảnh, TT_BEFORE_DIR = texture cũ).
    /// </summary>
    public static class SmokeShotsImpl
    {
        public static void GenerateAssets()
        {
            SmokeLitGenerator.Generate();
            AssetDatabase.Refresh();
        }

        public static void GenerateAndShoot()
        {
            GenerateAssets();
            All();
        }

        private static string BeforeDir()
        {
            string d = Environment.GetEnvironmentVariable("TT_BEFORE_DIR");
            return string.IsNullOrEmpty(d) ? Path.Combine(FxShotsImpl.ShotDir(), "before") : d;
        }

        public static void All()
        {
            bool async = ShaderUtil.allowAsyncCompilation;
            ShaderUtil.allowAsyncCompilation = false;
            try
            {
                Shoot();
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

        private static Texture2D LoadPng(List<Object> created, string file, bool linear)
        {
            string full = Path.Combine(BeforeDir(), file);
            if (!File.Exists(full)) return null;
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, true, linear);
            ImageConversion.LoadImage(tex, File.ReadAllBytes(full), false);
            tex.wrapMode = TextureWrapMode.Clamp;
            created.Add(tex);
            return tex;
        }

        private static void Shoot()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var created = new List<Object>();
            FxShotsImpl.SetAmbient();
            Light sun = FxShotsImpl.MakeSun(created, Quaternion.Euler(40f, 135f, 0f), 1.25f);

            Material smokeLit = AssetDatabase.LoadAssetAtPath<Material>(SmokeLitGenerator.MatPath);
            Material weaponSmoke = AssetDatabase.LoadAssetAtPath<Material>(SmokeLitGenerator.SmokeMatPath);
            if (smokeLit == null || weaponSmoke == null)
            {
                Debug.LogError("[SmokeShots] thiếu vật liệu khói, chạy GenerateAssets trước");
                return;
            }

            // Vật liệu "trước": texture khói cũ (hạt mép cứng), không normal map, soft particles 1,6 m như cũ.
            Texture2D oldBillow = LoadPng(created, "fx_smoke_billow.png", false);
            Texture2D oldFlip = LoadPng(created, "fx_smoke_flipbook.png", false);
            Material oldLit = null, oldWeapon = null;
            if (oldBillow != null)
            {
                oldLit = new Material(smokeLit) { name = "OldSmokeLit" };
                oldLit.SetTexture("_BaseMap", oldBillow);
                oldLit.SetTexture("_BumpMap", null);
                oldLit.DisableKeyword("_NORMALMAP");
                oldLit.DisableKeyword("_FADING_ON");
                created.Add(oldLit);
            }
            if (oldFlip != null)
            {
                oldWeapon = new Material(weaponSmoke) { name = "OldWeaponSmoke" };
                oldWeapon.SetTexture("_BaseMap", oldFlip);
                oldWeapon.SetTexture("_BumpMap", null);
                oldWeapon.DisableKeyword("_NORMALMAP");
                oldWeapon.DisableKeyword("_FADING_ON");
                SmokeLitGenerator.SetSoft(oldWeapon, 0.05f, 1f);
                created.Add(oldWeapon);
            }
            if (oldLit == null || oldWeapon == null) Debug.LogWarning("[SmokeShots] thiếu texture cũ trong " + BeforeDir() + ": ảnh trước = ảnh sau");

            // Bụi cũ: khối cầu trong suốt unlit (DebrisPool trước SMOKE).
            Mesh sphere;
            {
                var tmp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                sphere = tmp.GetComponent<MeshFilter>().sharedMesh;
                Object.DestroyImmediate(tmp);
            }
            var oldDustMat = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = "OldDustSphere" };
            oldDustMat.SetColor("_BaseColor", new Color(0.68f, 0.62f, 0.54f, 0.35f));
            oldDustMat.SetFloat("_Surface", 1f);
            oldDustMat.SetFloat("_Blend", 0f);
            oldDustMat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            oldDustMat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            oldDustMat.SetFloat("_ZWrite", 0f);
            oldDustMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            oldDustMat.renderQueue = (int)RenderQueue.Transparent;
            created.Add(oldDustMat);

            LoadedMap map = MapLoader.Load("stalingrad", 1u, null);
            try
            {
                BoxPlacement[] boxes = map.Placements.boxes;
                var counts = new Dictionary<int, int>();
                for (int i = 0; i < boxes.Length; i++)
                {
                    if (boxes[i].building <= 0) continue;
                    counts.TryGetValue(boxes[i].building, out int n);
                    counts[boxes[i].building] = n + 1;
                }
                int best = -1, bestN = 0;
                foreach (var kv in counts) if (kv.Value > bestN && kv.Value < 400) { best = kv.Key; bestN = kv.Value; }
                double cx = 0, cz = 0, minY = double.MaxValue;
                var idxs = new List<int>();
                for (int i = 0; i < boxes.Length; i++)
                {
                    if (boxes[i].building != best) continue;
                    idxs.Add(i);
                    cx += boxes[i].x; cz += boxes[i].z;
                    minY = Math.Min(minY, boxes[i].y - boxes[i].h * 0.5);
                }
                cx /= Math.Max(1, idxs.Count); cz /= Math.Max(1, idxs.Count);
                double rad = 0;
                foreach (int i in idxs) rad = Math.Max(rad, Math.Sqrt((boxes[i].x - cx) * (boxes[i].x - cx) + (boxes[i].z - cz) * (boxes[i].z - cz)));

                Vector3 center = NetClient.WebToUnityPosition(cx, minY, cz);
                Physics.SyncTransforms();
                Vector3 target = center + Vector3.up * 1.6f;
                var own = new HashSet<Collider>();
                foreach (int i in idxs) { BoxCollider bc = map.GetBoxCollider(i); if (bc != null) own.Add(bc); }
                Vector3 dirToCam = new Vector3(1f, 0f, -1f).normalized;
                float dist = (float)rad + 24f;
                Vector3 camPos = center + dirToCam * dist + Vector3.up * 3.2f;
                for (int k = 0; k < 16; k++)
                {
                    float ang = k / 16f * Mathf.PI * 2f;
                    Vector3 d = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                    Vector3 cand = center + d * dist + Vector3.up * 3.2f;
                    bool blocked = false;
                    foreach (RaycastHit hit in Physics.RaycastAll(cand, (target - cand).normalized, Vector3.Distance(cand, target)))
                    {
                        if (!own.Contains(hit.collider)) { blocked = true; break; }
                    }
                    if (!blocked) { camPos = cand; dirToCam = d; break; }
                }

                // Hộp tường gần camera nhất: đặt khói sát chân tường phía camera.
                int wallBox = idxs[0];
                float bestD = float.MaxValue;
                foreach (int i in idxs)
                {
                    Vector3 bp = NetClient.WebToUnityPosition(boxes[i].x, minY, boxes[i].z);
                    float dd = (bp - camPos).sqrMagnitude;
                    if (dd < bestD && boxes[i].y - boxes[i].h * 0.5 < minY + 0.6) { bestD = dd; wallBox = i; }
                }
                Vector3 wallPos = NetClient.WebToUnityPosition(boxes[wallBox].x, minY, boxes[wallBox].z);
                wallPos += dirToCam * (float)(Math.Max(boxes[wallBox].w, boxes[wallBox].d) * 0.5 + 0.4);
                Vector3 side = Vector3.Cross(Vector3.up, dirToCam).normalized;
                Vector3 groundPos = wallPos + dirToCam * 7f - side * 4f;
                Vector3 dustPos = wallPos + dirToCam * 3.5f + side * 3.5f;
                Vector3 gunPos = wallPos + dirToCam * 2.2f - side * 2.2f;
                Vector3 look = (wallPos + groundPos + dustPos) / 3f + Vector3.up * 1.0f;

                Camera cam = FxShotsImpl.MakeCamera(created, camPos, look, 50f);
                var report = new List<string>();
                string[] lights = { "backlit", "frontlit" };
                Quaternion[] sunRots =
                {
                    Quaternion.LookRotation(dirToCam + Vector3.down * 0.18f, Vector3.up), // nắng thấp từ phía tường chiếu về camera (ngược sáng)
                    Quaternion.LookRotation(-dirToCam + Vector3.down * 0.9f, Vector3.up),   // nắng sau lưng camera
                };

                foreach (bool after in new[] { false, true })
                {
                    string tag = after ? "after" : "before";
                    var tmp = new List<Object>();
                    SmokeFx fx = BuildClusters(tmp, after, smokeLit, oldLit, weaponSmoke, oldWeapon, oldDustMat, sphere,
                        groundPos, wallPos, gunPos, dustPos, side);
                    for (int l = 0; l < lights.Length; l++)
                    {
                        sun.transform.rotation = sunRots[l];
                        FxShotsImpl.Save(cam, $"smoke_{tag}_{lights[l]}.png");
                    }
                    // Cận cảnh chỗ khói cắt tường/đất (soft particles).
                    Camera close = FxShotsImpl.MakeCamera(tmp, wallPos + dirToCam * 5f + Vector3.up * 1.6f, wallPos + Vector3.up * 0.8f, 55f);
                    sun.transform.rotation = sunRots[1];
                    FxShotsImpl.Save(close, $"smoke_{tag}_wall_close.png");
                    Object.DestroyImmediate(close.gameObject);

                    // Đo thô: render có/không có khói (CPU + chờ GPU), 30 khung, camera chính.
                    sun.transform.rotation = sunRots[0];
                    FxShotsImpl.TimeRender(cam, 20); // khởi động GPU
                    double with = Math.Min(FxShotsImpl.TimeRender(cam, 60), FxShotsImpl.TimeRender(cam, 60));
                    SetRenderers(tmp, false);
                    double without = Math.Min(FxShotsImpl.TimeRender(cam, 60), FxShotsImpl.TimeRender(cam, 60));
                    SetRenderers(tmp, true);
                    int parts = CountParticles(tmp);
                    report.Add($"{tag}: hạt={parts} render {1280}x{800} with={with:F2} ms without={without:F2} ms delta={with - without:F2} ms");
                    Cleanup(tmp);
                    if (fx != null) Object.DestroyImmediate(fx.gameObject);
                }
                string text = "Khói mềm: thời gian render (Editor batchmode, thô: CPU + chờ GPU readback)\n" + string.Join("\n", report) + "\n"
                    + $"map stalingrad nhà {best} tâm {center} camera {camPos}\n";
                File.WriteAllText(Path.Combine(FxShotsImpl.ShotDir(), "smoke_soft_timing.txt"), text);
                Debug.Log("[SmokeShots] " + text);
            }
            finally
            {
                FxShotsImpl.Cleanup(created);
                map?.Dispose();
                if (sun != null) Object.DestroyImmediate(sun.gameObject);
            }
        }

        private static void Cleanup(List<Object> list)
        {
            for (int i = list.Count - 1; i >= 0; i--) if (list[i] != null) Object.DestroyImmediate(list[i]);
            list.Clear();
        }

        private static void SetRenderers(List<Object> list, bool on)
        {
            foreach (Object o in list)
            {
                if (o != null && o is GameObject go)
                {
                    foreach (Renderer r in go.GetComponentsInChildren<Renderer>(true))
                    {
                        if (r is ParticleSystemRenderer || r.name.StartsWith("OldDust")) r.enabled = on;
                    }
                }
            }
        }

        private static int CountParticles(List<Object> list)
        {
            int n = 0;
            foreach (Object o in list)
            {
                if (o != null && o is GameObject go)
                    foreach (ParticleSystem ps in go.GetComponentsInChildren<ParticleSystem>(true)) n += ps.particleCount;
            }
            return n;
        }

        private static SmokeFx BuildClusters(List<Object> tmp, bool after, Material smokeLit, Material oldLit, Material weaponSmoke,
            Material oldWeapon, Material oldDustMat, Mesh sphere, Vector3 groundPos, Vector3 wallPos, Vector3 gunPos, Vector3 dustPos, Vector3 side)
        {
            // 1. Bom khói + khói nổ (SmokeFx): một đám trên đất, một vụ nổ sát chân tường.
            var fxGo = new GameObject("SmokeFxShots");
            tmp.Add(fxGo);
            var fx = fxGo.AddComponent<SmokeFx>();
            if (fx.EnsureBuilt())
            {
                if (!after && oldLit != null)
                {
                    foreach (ParticleSystem ps in new[] { fx.Blast, fx.Dense, fx.Billow })
                        ps.GetComponent<ParticleSystemRenderer>().sharedMaterial = oldLit;
                }
                fx.ApplyWind(SmokeMath.WindFromGlobal(new Vector4(0.8f, 0.5f, 0.22f * 2f, 0f)));
                for (float t = 0f; t < 6f; t += 1f / 14f) fx.EmitGrenadePuff(groundPos, 18.0);
                fx.EmitBlast(wallPos, big: false, "high");
                for (int i = 0; i < 40; i++) fx.Simulate(0.05f);
            }

            // 2. Khói súng/xe: hệ hạt cấu hình như pool Weapon/Vehicle (flipbook 4×4, mờ dần), vật liệu Mat_Fx_Smoke.
            var gun = new GameObject("GunSmokeShots");
            tmp.Add(gun);
            gun.transform.position = gunPos;
            var gps = gun.AddComponent<ParticleSystem>();
            gps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var gm = gps.main;
            gm.simulationSpace = ParticleSystemSimulationSpace.World;
            gm.maxParticles = 512;
            gm.startSpeed = 0f;
            gm.gravityModifier = -0.12f;
            var gem = gps.emission; gem.enabled = false;
            var gsh = gps.shape; gsh.enabled = false;
            var gsol = gps.sizeOverLifetime; gsol.enabled = true;
            gsol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.7f, 1f, 2.6f));
            var gcol = gps.colorOverLifetime; gcol.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0.85f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0f, 1f) });
            gcol.color = grad;
            var gts = gps.textureSheetAnimation; gts.enabled = true; gts.mode = ParticleSystemAnimationMode.Grid;
            gts.numTilesX = 4; gts.numTilesY = 4; gts.animation = ParticleSystemAnimationType.WholeSheet;
            gts.frameOverTime = new ParticleSystem.MinMaxCurve(0f, 1f);
            var gpr = gun.GetComponent<ParticleSystemRenderer>();
            gpr.sharedMaterial = after ? weaponSmoke : (oldWeapon != null ? oldWeapon : weaponSmoke);
            gpr.receiveShadows = false;
            gpr.SetActiveVertexStreams(new List<ParticleSystemVertexStream>
            {
                ParticleSystemVertexStream.Position, ParticleSystemVertexStream.Normal,
                ParticleSystemVertexStream.Tangent, // luồng Tangent mới (chỉ có nghĩa khi có normal map)
                ParticleSystemVertexStream.Color, ParticleSystemVertexStream.UV, ParticleSystemVertexStream.UV2, ParticleSystemVertexStream.AnimBlend,
            });
            var rng = new System.Random(11);
            var ep = new ParticleSystem.EmitParams();
            for (int i = 0; i < 28; i++)
            {
                ep.position = gunPos + new Vector3((float)rng.NextDouble() - 0.5f, 0.3f + (float)rng.NextDouble() * 1.2f, (float)rng.NextDouble() - 0.5f) * 1.6f;
                ep.velocity = new Vector3(0f, 0.4f + (float)rng.NextDouble() * 0.6f, 0f);
                ep.startSize = 0.9f + (float)rng.NextDouble() * 1.5f;
                ep.startLifetime = 3.5f;
                ep.rotation = (float)rng.NextDouble() * 360f;
                float g = 0.55f + (float)rng.NextDouble() * 0.1f;
                ep.startColor = new Color(g, g * 0.97f, g * 0.92f, 0.55f);
                gps.Emit(ep, 1);
            }
            gps.Play(false);
            gps.Simulate(1.4f, true, false, true);

            // 3. Bụi cuộn (DebrisPool): SAU = hạt khói lit thật của pool; TRƯỚC = khối cầu trong suốt như cũ.
            if (after)
            {
                var poolGo = new GameObject("DebrisPoolShots");
                tmp.Add(poolGo);
                var pool = poolGo.AddComponent<DebrisPool>();
                pool.Prewarm();
                for (int i = 0; i < 9; i++)
                {
                    Vector3 p = dustPos + side * ((i - 4) * 0.9f) + new Vector3(0f, 0.3f, (i % 3) * 0.7f);
                    pool.SpawnDust(-p.x, p.y, p.z, 3.2f + (i % 3) * 0.6f, 5f, 0.5f, new Color(0.73f, 0.68f, 0.61f, 0.45f));
                }
                for (int i = 0; i < 8; i++) pool.Step(0.1f);
            }
            else
            {
                var root = new GameObject("OldDustRoot");
                tmp.Add(root);
                float norm = 0.16f;
                for (int i = 0; i < 9; i++)
                {
                    var go = new GameObject("OldDust_" + i);
                    go.transform.SetParent(root.transform, false);
                    go.AddComponent<MeshFilter>().sharedMesh = sphere;
                    var mr = go.AddComponent<MeshRenderer>();
                    mr.sharedMaterial = oldDustMat;
                    mr.shadowCastingMode = ShadowCastingMode.Off;
                    float baseSize = 3.2f + (i % 3) * 0.6f;
                    float grow = baseSize * (0.5f + Mathf.Sqrt(norm) * 1.3f);
                    float fade = norm < 0.15f ? norm / 0.15f : 1f - Mathf.Pow((norm - 0.15f) / 0.85f, 1.5f);
                    float scale = grow * (0.35f + 0.65f * fade);
                    go.transform.position = dustPos + side * ((i - 4) * 0.9f) + new Vector3(0f, 0.3f + 0.5f * 0.8f, (i % 3) * 0.7f);
                    go.transform.localScale = Vector3.one * scale;
                }
            }
            return fx;
        }
    }
}
