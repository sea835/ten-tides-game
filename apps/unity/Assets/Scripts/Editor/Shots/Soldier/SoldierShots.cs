using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using TenTides.Character;
using TenTides.Net;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace TenTides.EditorTools.Shots
{
    /// <summary>
    /// Ảnh kiểm VIS-SOLDIER (chạy nền, không vào Play mode):
    /// <c>unity_exec.sh $PWD TenTides.EditorTools.Shots.SoldierShots.Before</c> (hoặc <c>After</c>, <c>Stats</c>).
    /// Ảnh ghi vào biến môi trường SOLDIER_SHOTS (mặc định ~/tt-work/orch/wave-l/vis-soldier/shots).
    /// Cùng một mã cho ảnh trước/sau: trang bị (nếu có) do SoldierAnimator tự gắn, phe truyền qua RemoteSoldierMotion.Team
    /// và vật liệu áo đổi giống RemotePlayers.ApplyTeamSuit (ô vật liệu 4).
    /// </summary>
    public static class SoldierShots
    {
        private const string SoldierPrefabPath = "Assets/Prefabs/Soldier.prefab";
        private const string BlueSuitPath = "Assets/Materials/Soldier/Soldier_Suit_Blue.mat";
        private const string RedSuitPath = "Assets/Materials/Soldier/Soldier_Suit_Red.mat";
        private const int SuitIndex = 4;

        private static string OutDir
        {
            get
            {
                string d = System.Environment.GetEnvironmentVariable("SOLDIER_SHOTS");
                if (string.IsNullOrEmpty(d))
                {
                    string home = System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile);
                    d = Path.Combine(home, "tt-work", "orch", "wave-l", "vis-soldier", "shots");
                }
                Directory.CreateDirectory(d);
                return d;
            }
        }

        public static void Before() => All("before");
        public static void After() => All("after");
        public static void Stats() => WriteStats("now");

        /// <summary>Chẩn đoán lưới trang bị: pháp tuyến đỉnh so với pháp tuyến hình học tam giác.</summary>
        public static void MeshDiag()
        {
            var g = new GearMeshBuilder();
            var sb = new StringBuilder();
            g.Use(3, GearTile.Camo).Shell(SoldierGearLayout.HelmetCenter, SoldierGearLayout.HelmetRadius, 1f, -Mathf.PI, Mathf.PI, SoldierGearLayout.BrimY, _ => 1.785f, 28, 9);
            Mesh m = g.ToMesh("diag", new Matrix4x4[16]);
            Vector3[] v = m.vertices, n = m.normals; int[] t = m.triangles;
            int agree = 0, outward = 0, bad = 0;
            for (int i = 0; i < t.Length; i += 3)
            {
                Vector3 gn = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]);
                if (gn.sqrMagnitude < 1e-12f) { bad++; continue; }
                if (Vector3.Dot(gn, n[t[i]]) > 0) agree++;
                if (Vector3.Dot(gn, v[t[i]] - SoldierGearLayout.HelmetCenter) > 0) outward++;
            }
            sb.AppendLine($"tris={t.Length / 3} agree={agree} outward={outward} degenerate={bad}");
            for (int k = 0; k < v.Length; k += 37) sb.AppendLine($"v{k} p={v[k]:F3} n={n[k]:F2} dot={Vector3.Dot(n[k], v[k] - SoldierGearLayout.HelmetCenter):F3}");
            File.WriteAllText(Path.Combine(OutDir, "diag_mesh.txt"), sb.ToString());
        }

        private static bool s_noShadows;
        private static bool s_gearOnly;
        private static bool s_noBump;

        /// <summary>Chẩn đoán: ảnh cận đầu + toàn thân khi tắt bóng (tách lỗi vật liệu khỏi lỗi bóng tự đổ).</summary>
        public static void NoShadows()
        {
            s_noShadows = true;
            try { Head("diag_noshadow"); s_gearOnly = true; Head("diag_gearonly"); s_noBump = true; Head("diag_gearonly_nobump"); }
            finally { s_noShadows = false; s_gearOnly = false; s_noBump = false; Cleanup(); }
        }

        private static void All(string tag)
        {
            try
            {
                Views(tag);
                Close2m(tag);
                Head(tag);
                Arms(tag);
                Teams(tag, false);
                Teams(tag, true);
                Far30(tag, false);
                Far30(tag, true);
                Poses(tag);
                WriteStats(tag);
            }
            finally
            {
                Cleanup();
            }
        }

        // ------------------------------------------------------------------ cảnh

        private static void NewScene(bool night)
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.ambientMode = AmbientMode.Trilight;
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.shadows = s_noShadows ? LightShadows.None : LightShadows.Soft;
            if (night)
            {
                RenderSettings.ambientSkyColor = new Color(0.09f, 0.11f, 0.16f);
                RenderSettings.ambientEquatorColor = new Color(0.06f, 0.07f, 0.09f);
                RenderSettings.ambientGroundColor = new Color(0.03f, 0.03f, 0.03f);
                sun.intensity = 0.35f;
                sun.color = new Color(0.62f, 0.72f, 1f);
                sun.transform.rotation = Quaternion.Euler(35f, 60f, 0f);
            }
            else
            {
                RenderSettings.ambientSkyColor = new Color(0.62f, 0.68f, 0.78f);
                RenderSettings.ambientEquatorColor = new Color(0.5f, 0.5f, 0.46f);
                RenderSettings.ambientGroundColor = new Color(0.28f, 0.26f, 0.2f);
                sun.intensity = 1.7f;
                sun.color = new Color(1f, 0.95f, 0.86f);
                sun.transform.rotation = Quaternion.Euler(42f, -35f, 0f);
            }
            MakeGround(night);
        }

        private static void MakeGround(bool night)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
            g.name = "ShotGround";
            g.transform.position = new Vector3(0f, -0.5f, 0f);
            g.transform.localScale = new Vector3(120f, 1f, 120f);
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "ShotGround" };
            m.SetColor("_BaseColor", new Color(0.36f, 0.38f, 0.25f));
            m.SetFloat("_Smoothness", 0.05f);
            g.GetComponent<Renderer>().sharedMaterial = m;
        }

        private static Camera MakeCamera(Vector3 pos, Vector3 lookAt, float fov, bool night)
        {
            var cam = new GameObject("ShotCam").AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = night ? new Color(0.03f, 0.04f, 0.07f) : new Color(0.64f, 0.74f, 0.85f);
            cam.fieldOfView = fov;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 400f;
            cam.transform.position = pos;
            cam.transform.LookAt(lookAt);
            return cam;
        }

        private static Texture2D RenderTex(Camera cam, int w, int h)
        {
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 };
            RenderTexture prev = RenderTexture.active;
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false) { hideFlags = HideFlags.HideAndDontSave };
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            cam.targetTexture = null;
            rt.Release();
            Object.DestroyImmediate(rt);
            return tex;
        }

        private static void Save(Texture2D tex, string name)
        {
            string path = Path.Combine(OutDir, name + ".png");
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            Debug.Log("[SoldierShots] wrote " + path);
        }

        private static Texture2D Grid(List<Texture2D> tiles, int cols)
        {
            int w = tiles[0].width, h = tiles[0].height;
            int rows = (tiles.Count + cols - 1) / cols;
            var g = new Texture2D(w * cols, h * rows, TextureFormat.RGB24, false) { hideFlags = HideFlags.HideAndDontSave };
            for (int i = 0; i < tiles.Count; i++)
            {
                int cx = i % cols, cy = rows - 1 - i / cols;
                g.SetPixels(cx * w, cy * h, w, h, tiles[i].GetPixels());
                Object.DestroyImmediate(tiles[i]);
            }
            g.Apply();
            return g;
        }

        /// <summary>Phóng to (lân cận gần nhất) vùng giữa ảnh để xem từng điểm ảnh ở 30 m.</summary>
        private static Texture2D CropZoom(Texture2D src, RectInt r, int k)
        {
            var o = new Texture2D(r.width * k, r.height * k, TextureFormat.RGB24, false) { hideFlags = HideFlags.HideAndDontSave };
            for (int y = 0; y < r.height * k; y++)
                for (int x = 0; x < r.width * k; x++)
                    o.SetPixel(x, y, src.GetPixel(r.x + x / k, r.y + y / k));
            o.Apply();
            return o;
        }

        private static void Cleanup()
        {
            SoldierFootFx.Dispose();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        // ------------------------------------------------------------------ lính

        private static double _now = 1.0;

        private static RemoteSoldierMotion Pose(string pose, string team)
        {
            var m = new RemoteSoldierMotion { Speed = 0f, Hp = 100f, Weapon = "m416", Team = team, Reload = -1f };
            switch (pose)
            {
                case "run": m.Moving = true; m.Running = true; m.Speed = 6.5f; break;
                case "walk": m.Moving = true; m.Speed = 2.2f; break;
                case "crouch": m.Crouching = true; break;
                case "crouchaim": m.Crouching = true; m.Aiming = true; break;
                case "prone": m.Prone = true; break;
                case "aim": m.Aiming = true; break;
                case "sit": m.Sitting = true; break;
            }
            return m;
        }

        private static SoldierAnimator Spawn(string team, Vector3 pos, float yaw, string pose)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(SoldierPrefabPath);
            var go = (GameObject)Object.Instantiate(prefab, pos, Quaternion.Euler(0f, yaw, 0f));
            go.name = "Soldier_" + team + "_" + pose;
            var a = go.GetComponent<SoldierAnimator>();
            a.EnsureInitialized();
            a.SetGroundProbeSettings(Physics.DefaultRaycastLayers, true);
            ApplyTeamSuit(go, team);
            a.ApplyMotion(Pose(pose, team));
            if (s_gearOnly) a.Rig.BodyRenderer.enabled = false;
            if (s_noBump)
            {
                Run(new List<SoldierAnimator> { a }, 1);
                var gr = go.GetComponent<SoldierGear>().Renderer;
                var m = new Material(gr.sharedMaterial);
                m.DisableKeyword("_NORMALMAP");
                m.SetTexture("_BumpMap", null);
                gr.sharedMaterial = m;
            }
            return a;
        }

        /// <summary>Bản sao RemotePlayers.ApplyTeamSuit (Net/RemotePlayers.cs dòng 576–596).</summary>
        private static void ApplyTeamSuit(GameObject go, string team)
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(team == "red" ? RedSuitPath : BlueSuitPath);
            SkinnedMeshRenderer smr = go.GetComponentInChildren<SkinnedMeshRenderer>();
            if (mat == null || smr == null || smr.sharedMaterials.Length <= SuitIndex) return;
            Material[] mats = smr.sharedMaterials;
            mats[SuitIndex] = mat;
            smr.sharedMaterials = mats;
        }

        private static void Run(List<SoldierAnimator> all, int frames)
        {
            Physics.SyncTransforms();
            for (int f = 0; f < frames; f++)
            {
                _now += 1.0 / 60.0;
                foreach (SoldierAnimator a in all) a.Step(1f / 60f, _now);
            }
        }

        // ------------------------------------------------------------------ ảnh

        /// <summary>Toàn thân 4 góc: trước, nghiêng, sau, 3/4 (lính Xanh đứng cầm súng).</summary>
        private static void Views(string tag)
        {
            NewScene(false);
            var a = Spawn("blue", Vector3.zero, 0f, "idle");
            var list = new List<SoldierAnimator> { a };
            Run(list, 40);
            var tiles = new List<Texture2D>();
            Vector3 look = new Vector3(0f, 0.92f, 0f);
            float d = 4.2f;
            Vector3[] dirs = { Vector3.forward, Vector3.right, Vector3.back, new Vector3(0.7f, 0f, 0.7f).normalized, };
            foreach (Vector3 dir in dirs)
            {
                Camera cam = MakeCamera(look + dir * d + Vector3.up * 0.1f, look, 30f, false);
                tiles.Add(RenderTex(cam, 480, 720));
                Object.DestroyImmediate(cam.gameObject);
            }
            Save(Grid(tiles, 4), tag + "_views_day");
        }

        /// <summary>Cận 2 m: thân trên 3/4 trước và 3/4 sau.</summary>
        private static void Close2m(string tag)
        {
            NewScene(false);
            var a = Spawn("blue", Vector3.zero, 0f, "idle");
            Run(new List<SoldierAnimator> { a }, 40);
            var tiles = new List<Texture2D>();
            Vector3 look = new Vector3(0f, 1.3f, 0f);
            foreach (Vector3 dir in new[] { new Vector3(0.55f, 0.1f, 0.83f), new Vector3(-0.6f, 0.15f, -0.8f) })
            {
                Camera cam = MakeCamera(look + dir.normalized * 2f, look, 40f, false);
                tiles.Add(RenderTex(cam, 800, 900));
                Object.DestroyImmediate(cam.gameObject);
            }
            Save(Grid(tiles, 2), tag + "_close2m");
        }

        /// <summary>Hai phe cạnh nhau ở 5 m (Xanh trái, Đỏ phải), trước và sau.</summary>
        private static void Teams(string tag, bool night)
        {
            NewScene(night);
            var list = new List<SoldierAnimator>
            {
                Spawn("blue", new Vector3(-0.55f, 0f, 0f), 15f, "idle"),
                Spawn("red", new Vector3(0.55f, 0f, 0f), -15f, "idle"),
            };
            Run(list, 40);
            var tiles = new List<Texture2D>();
            Vector3 look = new Vector3(0f, 0.95f, 0f);
            foreach (Vector3 dir in new[] { new Vector3(0.15f, 0.12f, 1f), new Vector3(-0.15f, 0.12f, -1f) })
            {
                Camera cam = MakeCamera(look + dir.normalized * 5f, look, 30f, night);
                tiles.Add(RenderTex(cam, 800, 720));
                Object.DestroyImmediate(cam.gameObject);
            }
            Save(Grid(tiles, 2), tag + "_teams_" + (night ? "night" : "day"));
        }

        /// <summary>30 m, FOV 60 như trong trận: 2 Xanh + 2 Đỏ xen kẽ, đứng và chạy; kèm ảnh phóng to 4x vùng giữa.</summary>
        private static void Far30(string tag, bool night)
        {
            NewScene(night);
            var list = new List<SoldierAnimator>
            {
                Spawn("blue", new Vector3(-1.8f, 0f, 30f), 200f, "idle"),
                Spawn("red", new Vector3(-0.6f, 0f, 30f), 160f, "idle"),
                Spawn("blue", new Vector3(0.6f, 0f, 30f), 90f, "run"),
                Spawn("red", new Vector3(1.8f, 0f, 30f), 270f, "run"),
            };
            Run(list, 50);
            Camera cam = MakeCamera(new Vector3(0f, 1.6f, 0f), new Vector3(0f, 1.0f, 30f), 60f, night);
            Texture2D full = RenderTex(cam, 1280, 720);
            Texture2D zoom = CropZoom(full, new RectInt(1280 / 2 - 100, 720 / 2 - 60, 200, 100), 4);
            Save(full, tag + "_far30m_" + (night ? "night" : "day"));
            Save(zoom, tag + "_far30m_" + (night ? "night" : "day") + "_zoom4x");
        }

        /// <summary>Tư thế (cột): đứng, chạy, ngồi, ngồi ngắm, nằm, ngắm; hàng trên nghiêng phải, hàng dưới 3/4 trước.</summary>
        private static void Poses(string tag)
        {
            NewScene(false);
            string[] poses = { "idle", "run", "crouch", "crouchaim", "prone", "aim" };
            var list = new List<SoldierAnimator>();
            for (int i = 0; i < poses.Length; i++)
                list.Add(Spawn(i % 2 == 0 ? "blue" : "red", new Vector3(i * 6f, 0f, 0f), 0f, poses[i]));
            Run(list, 90);
            var tiles = new List<Texture2D>();
            foreach (Vector3 dir in new[] { Vector3.right, new Vector3(-0.6f, 0.25f, 0.8f).normalized })
            {
                for (int i = 0; i < poses.Length; i++)
                {
                    float lookY = poses[i] == "prone" ? 0.35f : poses[i].StartsWith("crouch") ? 0.7f : 0.95f;
                    Vector3 look = new Vector3(i * 6f, lookY, poses[i] == "prone" ? 0.2f : 0f);
                    Camera cam = MakeCamera(look + dir * 3.6f, look, 32f, false);
                    tiles.Add(RenderTex(cam, 420, 520));
                    Object.DestroyImmediate(cam.gameObject);
                }
            }
            Save(Grid(tiles, poses.Length), tag + "_poses");
        }

        private static bool IsGun(Transform t)
        {
            for (; t != null; t = t.parent)
                if (t.name.StartsWith("Weapon_", System.StringComparison.Ordinal)) return true;
            return false;
        }

        /// <summary>Tay góc 1 (soldier_arms.glb qua WeaponDatabase.soldierArmsPrefab) ở tư thế nghỉ: trước và 3/4.</summary>
        public static void Arms(string tag)
        {
            NewScene(false);
            var db = AssetDatabase.LoadAssetAtPath<TenTides.Weapons.WeaponDatabase>("Assets/Prefabs/Weapons/WeaponDatabase.asset");
            var go = (GameObject)Object.Instantiate(db.soldierArmsPrefab, new Vector3(0f, 0.3f, 0f), Quaternion.identity);
            var tiles = new List<Texture2D>();
            Vector3 look = new Vector3(0f, 1.3f, 0f);
            foreach (Vector3 dir in new[] { Vector3.forward, new Vector3(0.8f, 0.2f, 0.5f) })
            {
                Camera cam = MakeCamera(look + dir.normalized * 1.1f, look, 40f, false);
                tiles.Add(RenderTex(cam, 640, 640));
                Object.DestroyImmediate(cam.gameObject);
            }
            Object.DestroyImmediate(go);
            Save(Grid(tiles, 2), tag + "_arms");
        }

        public static void ArmsNow() { try { Arms("after"); } finally { Cleanup(); } }

        /// <summary>Cận đầu 0,9 m: trước, 3/4, nghiêng, sau (mũ, kính, dây cằm, chụp tai, tóc không lòi).</summary>
        private static void Head(string tag)
        {
            NewScene(false);
            var a = Spawn("blue", Vector3.zero, 0f, "idle");
            Run(new List<SoldierAnimator> { a }, 40);
            Vector3 look = a.Rig.Head.TransformPoint(new Vector3(0f, 0.1f, 0.04f));
            var tiles = new List<Texture2D>();
            foreach (Vector3 dir in new[] { Vector3.forward, new Vector3(0.7f, 0.1f, 0.7f), new Vector3(-1f, 0.05f, 0.1f), new Vector3(-0.3f, 0.3f, -1f) })
            {
                Camera cam = MakeCamera(look + dir.normalized * 0.9f, look, 30f, false);
                tiles.Add(RenderTex(cam, 480, 480));
                Object.DestroyImmediate(cam.gameObject);
            }
            Save(Grid(tiles, 4), tag + "_head");
        }

        // ------------------------------------------------------------------ số đo

        /// <summary>Đếm renderer, submesh (≈ draw call chính), tam giác mỗi lính (tách súng), đo thời gian dựng 50 lính.</summary>
        private static void WriteStats(string tag)
        {
            NewScene(false);
            var sb = new StringBuilder();
            var sw = Stopwatch.StartNew();
            var list = new List<SoldierAnimator>();
            for (int i = 0; i < 50; i++)
                list.Add(Spawn(i % 2 == 0 ? "blue" : "red", new Vector3((i % 10) * 2f, 0f, (i / 10) * 2f), 0f, "idle"));
            double spawnMs = sw.Elapsed.TotalMilliseconds;
            sw.Restart();
            Run(list, 1);
            double firstStepMs = sw.Elapsed.TotalMilliseconds;
            sw.Restart();
            Run(list, 10);
            double stepMs = sw.Elapsed.TotalMilliseconds / 10.0;
            sb.AppendLine($"tag={tag} build50_ms={spawnMs:F1} firstStep50_ms={firstStepMs:F1} step50_ms={stepMs:F2}");

            SoldierAnimator s = list[0];
            int draws = 0, tris = 0, gunTris = 0, gunDraws = 0, skinned = 0;
            foreach (Renderer r in s.GetComponentsInChildren<Renderer>(true))
            {
                Mesh mesh = r is SkinnedMeshRenderer smr ? smr.sharedMesh : r.GetComponent<MeshFilter>()?.sharedMesh;
                if (mesh == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                int t = 0;
                for (int k = 0; k < mesh.subMeshCount; k++) t += (int)mesh.GetIndexCount(k) / 3;
                bool gun = IsGun(r.transform);
                if (gun) { gunTris += t; gunDraws += mesh.subMeshCount; }
                else { tris += t; draws += mesh.subMeshCount; }
                if (r is SkinnedMeshRenderer) skinned++;
                sb.AppendLine($"  renderer {r.name} ({r.GetType().Name}) mesh={mesh.name} sub={mesh.subMeshCount} tris={t} mats={string.Join(",", System.Array.ConvertAll(r.sharedMaterials, m => m != null ? m.name : "null"))}{(gun ? " [gun]" : "")}");
            }
            sb.AppendLine($"per_soldier draws={draws} tris={tris} skinned={skinned} gun_draws={gunDraws} gun_tris={gunTris}");
            sb.AppendLine($"lodGroups={s.GetComponentsInChildren<LODGroup>(true).Length} animators={s.GetComponentsInChildren<Animator>(true).Length}");
            foreach (SkinnedMeshRenderer smr in s.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                sb.AppendLine($"  smr {smr.name} updateWhenOffscreen={smr.updateWhenOffscreen} quality={smr.quality}");
            File.WriteAllText(Path.Combine(OutDir, tag + "_stats.txt"), sb.ToString());
            Debug.Log("[SoldierShots] stats\n" + sb);
            foreach (SoldierAnimator a in list) Object.DestroyImmediate(a.gameObject);
        }
    }
}
