using System.Collections.Generic;
using System.IO;
using TenTides.Character;
using TenTides.Core.Character;
using TenTides.Net;
using TenTides.Weapons;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace TenTides.EditorTools.Shots
{
    /// <summary>
    /// Công cụ chụp ảnh kiểm A-MOV (chạy nền, không vào Play mode):
    /// <c>unity_exec.sh $PWD TenTides.EditorTools.Shots.MovShots.&lt;Hàm&gt;</c>. Ảnh ghi vào thư mục biến môi trường
    /// MOV_SHOTS (mặc định &lt;dự án&gt;/../../.unity-test/shots).
    /// </summary>
    public static class MovShots
    {
        private const string SoldierPrefabPath = "Assets/Prefabs/Soldier.prefab";
        private const string WeaponDbPath = "Assets/Prefabs/Weapons/WeaponDatabase.asset";

        private static string OutDir
        {
            get
            {
                string d = System.Environment.GetEnvironmentVariable("MOV_SHOTS");
                if (string.IsNullOrEmpty(d)) d = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "..", ".unity-test", "shots"));
                Directory.CreateDirectory(d);
                return d;
            }
        }

        // ------------------------------------------------------------------ dựng cảnh

        private static void NewScene()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.55f, 0.58f, 0.62f);
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.6f;
            sun.color = new Color(1f, 0.96f, 0.88f);
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(48f, -35f, 0f);
        }

        private static Camera MakeCamera(Vector3 pos, Vector3 lookAt, float fov = 35f, float near = 0.02f)
        {
            var go = new GameObject("ShotCam");
            var cam = go.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.62f, 0.74f, 0.86f);
            cam.fieldOfView = fov;
            cam.nearClipPlane = near;
            cam.farClipPlane = 300f;
            cam.transform.position = pos;
            cam.transform.LookAt(lookAt);
            return cam;
        }

        private static GameObject MakeGround(float size = 60f, Color? color = null)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
            g.name = "ShotGround";
            g.transform.position = new Vector3(0f, -0.5f, 0f);
            g.transform.localScale = new Vector3(size, 1f, size);
            Shade(g, color ?? new Color(0.76f, 0.68f, 0.5f));
            return g;
        }

        private static GameObject MakeBox(string name, Vector3 center, Vector3 size, Color color)
        {
            var b = GameObject.CreatePrimitive(PrimitiveType.Cube);
            b.name = name;
            b.transform.position = center;
            b.transform.localScale = size;
            Shade(b, color);
            return b;
        }

        private static void Shade(GameObject g, Color c)
        {
            var r = g.GetComponent<Renderer>();
            Shader sh = Shader.Find("Universal Render Pipeline/Lit");
            var m = new Material(sh) { name = "ShotMat" };
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            m.SetFloat("_Smoothness", 0.05f);
            r.sharedMaterial = m;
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
            Debug.Log("[MovShots] wrote " + path);
        }

        private static void Render(Camera cam, string name, int w = 1280, int h = 720)
        {
            Texture2D tex = RenderTex(cam, w, h);
            Save(tex, name);
            Object.DestroyImmediate(tex);
        }

        /// <summary>Ghép ảnh thành lưới cols cột (ô cùng kích thước), giải phóng các ảnh con.</summary>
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

        private static void Cleanup(List<Object> extra = null)
        {
            SoldierFootFx.Dispose();
            FootFxWorld.Reset();
            if (extra != null)
                foreach (Object o in extra) if (o != null) Object.DestroyImmediate(o);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        private static SoldierAnimator SpawnSoldier(Vector3 pos, float yawDeg)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(SoldierPrefabPath);
            var go = (GameObject)Object.Instantiate(prefab, pos, Quaternion.Euler(0f, yawDeg, 0f));
            var a = go.GetComponent<SoldierAnimator>();
            a.EnsureInitialized();
            a.SetGroundProbeSettings(Physics.DefaultRaycastLayers, true);
            return a;
        }

        private static double _now = 1.0;

        private static void Run(SoldierAnimator a, int frames)
        {
            Physics.SyncTransforms();
            for (int f = 0; f < frames; f++)
            {
                _now += 1.0 / 60.0;
                a.Step(1f / 60f, _now);
            }
        }

        // ------------------------------------------------------------------ B-MOV-6: tay trái trên P92

        private static (List<Vector3> left, List<Vector3> right) HandVertices(SkinnedMeshRenderer smr)
        {
            var baked = new Mesh();
            smr.BakeMesh(baked, true);
            var verts = new List<Vector3>();
            baked.GetVertices(verts);
            BoneWeight[] bw = smr.sharedMesh.boneWeights;
            Transform[] bones = smr.bones;
            var left = new List<Vector3>();
            var right = new List<Vector3>();
            Transform t = smr.transform;
            for (int i = 0; i < verts.Count; i++)
            {
                BoneWeight w = bw[i];
                int bi = w.boneIndex0;
                string n = bi >= 0 && bi < bones.Length && bones[bi] != null ? bones[bi].name : "";
                bool isHand = n.StartsWith("hand_") || n.StartsWith("thumb") || n.StartsWith("index") || n.StartsWith("middle") || n.StartsWith("ring") || n.StartsWith("pinky");
                if (!isHand) continue;
                Vector3 wp = t.TransformPoint(verts[i]);
                (n.EndsWith("_L") ? left : right).Add(wp);
            }
            Object.DestroyImmediate(baked);
            return (left, right);
        }

        /// <summary>Khoảng cách nhỏ nhất, và trung bình 30 điểm gần nhất, từ bàn tay tới đỉnh mô hình súng (trong hệ gunG).</summary>
        private static string GapReport(string label, List<Vector3> hand, List<Vector3> gun)
        {
            var d = new List<float>();
            foreach (Vector3 h in hand)
            {
                float best = float.MaxValue;
                foreach (Vector3 g in gun) best = Mathf.Min(best, (h - g).sqrMagnitude);
                d.Add(Mathf.Sqrt(best));
            }
            d.Sort();
            float mean = 0f;
            int n = Mathf.Min(30, d.Count);
            for (int i = 0; i < n; i++) mean += d[i];
            return $"{label}: n={d.Count} min={d[0] * 100f:F2} cm mean30={mean / n * 100f:F2} cm";
        }

        private static List<Vector3> GunVertices(Transform gunRoot)
        {
            var gv = new List<Vector3>();
            foreach (MeshFilter mf in gunRoot.GetComponentsInChildren<MeshFilter>())
            {
                var vs = mf.sharedMesh.vertices;
                foreach (Vector3 v in vs) gv.Add(mf.transform.TransformPoint(v));
            }
            foreach (SkinnedMeshRenderer s in gunRoot.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                var m = new Mesh();
                s.BakeMesh(m, true);
                foreach (Vector3 v in m.vertices) gv.Add(s.transform.TransformPoint(v));
                Object.DestroyImmediate(m);
            }
            return gv;
        }

        /// <summary>Lưới ảnh nhìn trái / sau-trên cho từng ứng viên cổ tay trái (hàng) để chọn tư thế.</summary>
        public static void P92Try()
        {
            NewScene();
            var db = AssetDatabase.LoadAssetAtPath<WeaponDatabase>(WeaponDbPath);
            var root = new GameObject("ViewModelRoot").transform;
            var gunG = new GameObject("GunGroup").transform;
            gunG.SetParent(root, false);
            var leftG = new GameObject("LeftHandSupport").transform;
            leftG.SetParent(gunG, false);
            leftG.localPosition = GunSpecs.SupportOffset("p92", "");
            var gunRoot = new GameObject("Gun_p92").transform;
            gunRoot.SetParent(gunG, false);
            Object.Instantiate(db.GetGunPrefab("p92"), gunRoot, false);
            var rig = new ViewArmsRig(db.soldierArmsPrefab, gunG, leftG, 0);

            // (cổ tay, trục bàn tay, lòng bàn tay)
            var cands = new (string, Vector3, Vector3, Vector3)[]
            {
                ("C", new Vector3(0.01f, 0.024f, -0.08f), new Vector3(-0.3f, -0.4f, 1f), new Vector3(-1f, 0.3f, 0f)),
                ("D", new Vector3(0.01f, 0.02f, -0.06f), new Vector3(-0.3f, -0.4f, 1f), new Vector3(-1f, 0.3f, 0f)),
                ("E", new Vector3(0.012f, 0.015f, -0.07f), new Vector3(-0.3f, -0.3f, 1f), new Vector3(-1f, 0.2f, 0f)),
            };
            var tiles = new List<Texture2D>();
            foreach (var c in cands)
            {
                var pose = new ViewArmsRig.ArmPose(c.Item2, new Vector3(0.16f, -0.25f, -0.34f), c.Item3, c.Item4);
                rig.ApplySpecs(ViewArmsRig.SpecRightPistol, new ViewArmsRig.ArmSpec(pose, ViewArmsRig.GripPistolSupport));
                foreach (var v in new[] { (new Vector3(-0.36f, 0.0f, -0.02f), new Vector3(0f, -0.005f, -0.02f)), (new Vector3(-0.2f, 0.22f, -0.3f), new Vector3(0f, -0.01f, -0.03f)) })
                {
                    Camera cam = MakeCamera(v.Item1, v.Item2, 28f, 0.01f);
                    tiles.Add(RenderTex(cam, 640, 480));
                    Object.DestroyImmediate(cam.gameObject);
                }
            }
            Texture2D grid = Grid(tiles, 2);
            Save(grid, System.Environment.GetEnvironmentVariable("MOV_TAG") ?? "p92_try");
            Object.DestroyImmediate(grid);
            rig.Destroy();
            Cleanup();
        }

        /// <summary>In khoảng hở giữa mỗi bàn tay và thân súng P92 (cm) cho tư thế hiện tại và vài ứng viên cổ tay.</summary>
        public static void P92Gap()
        {
            NewScene();
            var db = AssetDatabase.LoadAssetAtPath<WeaponDatabase>(WeaponDbPath);
            var root = new GameObject("ViewModelRoot").transform;
            var gunG = new GameObject("GunGroup").transform;
            gunG.SetParent(root, false);
            var leftG = new GameObject("LeftHandSupport").transform;
            leftG.SetParent(gunG, false);
            leftG.localPosition = GunSpecs.SupportOffset("p92", "");
            var gunRoot = new GameObject("Gun_p92").transform;
            gunRoot.SetParent(gunG, false);
            Object.Instantiate(db.GetGunPrefab("p92"), gunRoot, false);
            var rig = new ViewArmsRig(db.soldierArmsPrefab, gunG, leftG, 0);
            var smr = rig.Root.GetComponentInChildren<SkinnedMeshRenderer>(true);
            List<Vector3> gun = GunVertices(gunRoot);

            void Report(string tag, ViewArmsRig.ArmSpec left)
            {
                rig.ApplySpecs(ViewArmsRig.SpecRightPistol, left);
                var (l, r) = HandVertices(smr);
                Debug.Log($"[P92Gap] {tag} | {GapReport("L", l, gun)} | {GapReport("R", r, gun)}");
            }

            Report("hiện tại", ViewArmsRig.SpecLeftPistol);
            foreach (float wx in new[] { 0.03f, 0.02f, 0.012f, 0.005f, 0f })
            {
                var pose = new ViewArmsRig.ArmPose(new Vector3(wx, -0.01f, -0.05f), new Vector3(0.16f, -0.25f, -0.34f), new Vector3(-0.3f, -0.4f, 1f), new Vector3(-1f, 0.3f, 0f));
                Report($"wrist.x={wx}", new ViewArmsRig.ArmSpec(pose, ViewArmsRig.GripPistolSupport));
            }
            rig.Destroy();
            Cleanup();
        }

        /// <summary>Dựng lại cây view model của P92 (GunGroup, LeftHandSupport, ViewArmsRig) và chụp từ 4 góc.</summary>
        public static void P92Arms()
        {
            NewScene();
            var db = AssetDatabase.LoadAssetAtPath<WeaponDatabase>(WeaponDbPath);
            var root = new GameObject("ViewModelRoot").transform;
            var gunG = new GameObject("GunGroup").transform;
            gunG.SetParent(root, false);
            var leftG = new GameObject("LeftHandSupport").transform;
            leftG.SetParent(gunG, false);
            leftG.localPosition = GunSpecs.SupportOffset("p92", "");
            var gunRoot = new GameObject("Gun_p92").transform;
            gunRoot.SetParent(gunG, false);
            Object.Instantiate(db.GetGunPrefab("p92"), gunRoot, false);

            var rig = new ViewArmsRig(db.soldierArmsPrefab, gunG, leftG, 0);
            rig.ApplyPose("pistol", "", true);

            var targets = new Dictionary<string, (Vector3 pos, Vector3 look)>
            {
                ["left"] = (new Vector3(-0.42f, 0.02f, -0.02f), new Vector3(0f, 0.0f, -0.02f)),
                ["rear_left_high"] = (new Vector3(-0.25f, 0.28f, -0.34f), new Vector3(0f, -0.01f, -0.03f)),
                ["rear"] = (new Vector3(0f, 0.06f, -0.45f), new Vector3(0f, 0.0f, 0.0f)),
                ["right"] = (new Vector3(0.42f, 0.02f, -0.02f), new Vector3(0f, 0.0f, -0.02f)),
            };
            string tag = System.Environment.GetEnvironmentVariable("MOV_TAG") ?? "p92_arms";
            foreach (var kv in targets)
            {
                Camera cam = MakeCamera(kv.Value.pos, kv.Value.look, 30f, 0.01f);
                Render(cam, tag + "_" + kv.Key, 900, 700);
                Object.DestroyImmediate(cam.gameObject);
            }
            rig.Destroy();
            Cleanup();
        }

        // ------------------------------------------------------------------ chung

        private static void TickFx(float dt)
        {
            foreach (ParticleSystem ps in new[] { SoldierFootFx.DustSystem, SoldierFootFx.SplashSystem, SoldierFootFx.SnowSystem })
                if (ps != null) ps.Simulate(dt, true, false, true);
        }

        private static GameObject Line(string name, Vector3 from, Vector3 to, Color c, float thick = 0.03f)
        {
            var go = MakeBox(name, (from + to) * 0.5f, new Vector3(thick, thick, Vector3.Distance(from, to)), c);
            go.transform.rotation = Quaternion.LookRotation(to - from);
            Object.DestroyImmediate(go.GetComponent<Collider>());
            return go;
        }

        /// <summary>Chạy mọi ảnh kiểm; một hàm lỗi không chặn các hàm sau.</summary>
        public static void All()
        {
            foreach (System.Action a in new System.Action[] { P92Arms, HitReactions, RagdollWall, FootDust, Vault, P92Soldier })
            {
                try { a(); }
                catch (System.Exception e) { Debug.LogError("[MovShots] " + a.Method.Name + ": " + e); }
            }
        }

        // ------------------------------------------------------------------ B-MOV-1: trúng đạn 4 hướng

        /// <summary>
        /// 5 lính (từ trái sang phải trong ảnh: bắn từ TRÁI lính, từ PHẢI lính, từ TRƯỚC, từ SAU, từ trước trúng ĐẦU) nhìn về camera.
        /// Hàng trên: trước khi trúng. Hàng dưới: lúc lò xo giật đạt đỉnh (7 khung sau). Vạch đỏ là đường đạn.
        /// </summary>
        public static void HitReactions()
        {
            NewScene();
            MakeGround();
            var soldiers = new List<SoldierAnimator>();
            var lines = new List<GameObject>();
            string[] kinds = { "left", "right", "front", "back", "head" };
            for (int i = 0; i < kinds.Length; i++)
            {
                SoldierAnimator a = SpawnSoldier(new Vector3((i - 2) * 1.5f, 0f, 0f), 180f);
                a.ApplyMotion(new RemoteSoldierMotion { Speed = 0f, Hp = 100f, Weapon = "m416" });
                soldiers.Add(a);
            }
            foreach (SoldierAnimator a in soldiers) Run(a, 30);
            Camera cam = MakeCamera(new Vector3(0f, 1.5f, -7.5f), new Vector3(0f, 1.0f, 0f), 30f, 0.1f);
            var tiles = new List<Texture2D>();
            tiles.Add(RenderTex(cam, 1500, 560));

            for (int i = 0; i < kinds.Length; i++)
            {
                SoldierAnimator a = soldiers[i];
                Transform t = a.transform;
                Vector3 shooterDir; // hướng từ lính tới kẻ bắn (Unity)
                switch (kinds[i])
                {
                    case "left": shooterDir = -t.right; break;
                    case "right": shooterDir = t.right; break;
                    case "back": shooterDir = -t.forward; break;
                    default: shooterDir = t.forward; break;
                }
                Vector3 target = t.position + Vector3.up * (kinds[i] == "head" ? 1.62f : 1.15f);
                Vector3 shooter = target + shooterDir * 1.6f;
                lines.Add(Line("Bullet_" + kinds[i], shooter, target, new Color(0.95f, 0.1f, 0.1f)));
                Vector3 travel = (target - shooter).normalized;
                a.NotifyShot(-travel.x, travel.y, travel.z, -target.x, target.y, target.z);
                a.ApplyMotion(new RemoteSoldierMotion { Speed = 0f, Hp = 60f, Weapon = "m416" });
                Debug.Log($"[MovShots] hit {kinds[i]}: pitchV={a.HitSpringXVelocity:F2} rollV={a.HitSpringZVelocity:F2} headV={a.HeadSpringXVelocity:F2}");
            }
            foreach (SoldierAnimator a in soldiers)
            {
                Run(a, 1);
                a.ApplyMotion(new RemoteSoldierMotion { Speed = 0f, Hp = 60f, Weapon = "m416" });
            }
            foreach (SoldierAnimator a in soldiers) Run(a, 6);
            for (int i = 0; i < kinds.Length; i++)
                Debug.Log($"[MovShots] peak {kinds[i]}: pitch={a_(soldiers[i]).HitSpringX:F3} roll={soldiers[i].HitSpringZ:F3} head={soldiers[i].HeadSpringX:F3}");
            tiles.Add(RenderTex(cam, 1500, 560));
            Texture2D grid = Grid(tiles, 1);
            Save(grid, "hit_reactions_4_directions");
            Object.DestroyImmediate(grid);
            Object.DestroyImmediate(cam.gameObject);
            foreach (SoldierAnimator a in soldiers) { a.ResetAnimatorState(); Object.DestroyImmediate(a.gameObject); }
            foreach (GameObject l in lines) Object.DestroyImmediate(l);
            Cleanup();
        }

        private static SoldierAnimator a_(SoldierAnimator a) => a;

        // ------------------------------------------------------------------ B-MOV-2: xác cạnh tường

        /// <summary>
        /// Hai lính bị nổ hất vào bức tường 0,25 m dày. Trái: lính có hộp (xác dừng sát tường). Phải: cùng cú nổ nhưng không dò hộp
        /// (mô phỏng bản cũ): xác chui qua tường.
        /// </summary>
        public static void RagdollWall()
        {
            NewScene();
            MakeGround();
            MakeBox("Wall", new Vector3(-0.9f, 1.5f, 0f), new Vector3(0.25f, 3f, 14f), new Color(0.72f, 0.7f, 0.66f));
            SoldierAnimator withBoxes = SpawnSoldier(new Vector3(0f, 0f, -3f), 90f);
            SoldierAnimator noBoxes = SpawnSoldier(new Vector3(0f, 0f, 3f), 90f);
            noBoxes.SetGroundProbeSettings(0, true); // mask 0: không thấy collider nào (kể cả tường) = hành vi cũ
            Physics.SyncTransforms();
            foreach (SoldierAnimator a in new[] { withBoxes, noBoxes })
            {
                a.ApplyMotion(new RemoteSoldierMotion { Speed = 0f, Hp = 100f, Weapon = "m416" });
                Run(a, 20);
            }
            // Tâm nổ ở phía sau lưng lính (web x = −1,2 → Unity +1,2... lính ở x=0 nên tâm ở Unity x = +1,2): hất về phía tường (Unity −x).
            foreach (SoldierAnimator a in new[] { withBoxes, noBoxes })
            {
                a.NotifyBlast(-1.2, 0.2, a.transform.position.z);
                a.ApplyMotion(new RemoteSoldierMotion { Dead = true, Hp = 0f, Weapon = "m416" });
            }
            for (int i = 0; i < 150; i++)
            {
                Run(withBoxes, 1);
                Run(noBoxes, 1);
            }
            Debug.Log($"[MovShots] wall: có hộp pelvis web x={withBoxes.CurrentRagdoll.P[Ragdoll.PELVIS * 3]:F2} boxes={withBoxes.CurrentRagdoll.BoxCount}; không hộp x={noBoxes.CurrentRagdoll.P[Ragdoll.PELVIS * 3]:F2}");
            var tiles = new List<Texture2D>();
            Camera top = MakeCamera(new Vector3(-0.9f, 14f, 0.01f), new Vector3(-0.9f, 0f, 0f), 40f, 0.1f);
            tiles.Add(RenderTex(top, 1000, 700));
            Object.DestroyImmediate(top.gameObject);
            Camera side = MakeCamera(new Vector3(4.5f, 3.2f, 0f), new Vector3(-1.2f, 0.3f, 0f), 42f, 0.1f);
            tiles.Add(RenderTex(side, 1000, 700));
            Object.DestroyImmediate(side.gameObject);
            Texture2D grid = Grid(tiles, 2);
            Save(grid, "ragdoll_wall_left_with_boxes_right_without");
            Object.DestroyImmediate(grid);
            foreach (SoldierAnimator a in new[] { withBoxes, noBoxes }) { a.ResetAnimatorState(); Object.DestroyImmediate(a.gameObject); }
            Cleanup();
        }

        // ------------------------------------------------------------------ B-MOV-4: hạt dưới chân

        /// <summary>Lính chạy 7 m/s trên đất sa mạc (bụi), tuyết, và nước nông (bọt). Ảnh chụp sau 2,2 giây chạy, nhìn từ sau-bên.</summary>
        public static void FootDust()
        {
            var tiles = new List<Texture2D>();
            foreach (var (biome, sea, ground, label) in new[]
            {
                ("desert", -1000f, new Color(0.78f, 0.66f, 0.45f), "desert"),
                ("snow", -1000f, new Color(0.62f, 0.67f, 0.74f), "snow"),
                ("desert", 0.35f, new Color(0.7f, 0.62f, 0.45f), "shallow_water"),
            })
            {
                NewScene();
                MakeGround(80f, ground);
                if (sea > -999f)
                {
                    var water = MakeBox("Water", new Vector3(0f, sea - 0.02f, 0f), new Vector3(80f, 0.02f, 80f), new Color(0.2f, 0.45f, 0.62f));
                    Object.DestroyImmediate(water.GetComponent<Collider>());
                }
                FootFxWorld.Set(biome, sea);
                SoldierFootFx.MaxDistance = float.MaxValue;
                SoldierFootFx.ResetState();
                SoldierAnimator a = SpawnSoldier(new Vector3(0f, 0f, -12f), 0f);
                var m = new RemoteSoldierMotion { Moving = true, Running = true, Speed = 7f, Hp = 100f, Weapon = "m416" };
                a.ApplyMotion(m);
                for (int f = 0; f < 132; f++)
                {
                    a.transform.position += a.transform.forward * (7f / 60f);
                    Run(a, 1);
                    TickFx(1f / 60f);
                }
                Vector3 p = a.transform.position;
                Camera cam = MakeCamera(p + new Vector3(-1.5f, 0.55f, -2.6f), p + new Vector3(0f, 0.25f, 0.2f), 40f, 0.1f);
                tiles.Add(RenderTex(cam, 900, 600));
                Debug.Log($"[MovShots] foot {label}: emitted={SoldierFootFx.TotalEmitted} alive: dust={SoldierFootFx.DustSystem.particleCount} snow={SoldierFootFx.SnowSystem.particleCount} splash={SoldierFootFx.SplashSystem.particleCount}");
                Object.DestroyImmediate(cam.gameObject);
                a.ResetAnimatorState();
                Object.DestroyImmediate(a.gameObject);
                SoldierFootFx.MaxDistance = 45f;
                Cleanup();
            }
            Texture2D grid = Grid(tiles, 3);
            Save(grid, "foot_particles_desert_snow_water");
            Object.DestroyImmediate(grid);
        }

        // ------------------------------------------------------------------ B-MOV-5: vượt bao cát

        /// <summary>Lính vượt bao cát cao 0,9 m (đường Bézier như MovementStep.TryVault) ở T = 0,12 / 0,3 / 0,45 / 0,6 của pha vượt.</summary>
        public static void Vault()
        {
            NewScene();
            MakeGround();
            const float top = 0.9f;
            MakeBox("Sandbag", new Vector3(0f, top * 0.5f, 1.1f), new Vector3(3f, top, 0.6f), new Color(0.66f, 0.6f, 0.45f));
            Physics.SyncTransforms();
            SoldierAnimator a = SpawnSoldier(new Vector3(0f, 0f, 0.35f), 0f);
            var A = new Vector3(0f, 0f, 0.35f);
            var B = new Vector3(0f, top + 0.43f, 1.1f);
            var C = new Vector3(0f, top + 0.08f, 1.95f);
            float[] snaps = { 0.12f, 0.3f, 0.45f, 0.6f };
            var tiles = new List<Texture2D>();
            Vector3 prev = A;
            const int frames = 30;
            int snap = 0;
            for (int f = 0; f <= frames && snap < snaps.Length; f++)
            {
                float u = f / (float)frames;
                Vector3 pos = (1 - u) * (1 - u) * A + 2 * u * (1 - u) * B + u * u * C;
                float vy = (pos.y - prev.y) * 60f;
                prev = pos;
                a.transform.position = pos;
                a.ApplyMotion(new RemoteSoldierMotion { Moving = true, Speed = 2.5f, Vy = Mathf.Max(vy, 1.2f), Hp = 100f, Weapon = "m416" });
                Run(a, 1);
                if (u >= snaps[snap])
                {
                    Camera cam = MakeCamera(new Vector3(3.2f, 1.2f, 1.1f), new Vector3(0f, 0.95f, 1.0f), 38f, 0.1f);
                    tiles.Add(RenderTex(cam, 800, 600));
                    Debug.Log($"[MovShots] vault u={u:F2}: vaulting={a.IsVaulting} w={a.VaultWeight:F2} handL-edge={Vector3.Distance(a.Rig.HandL.position, a.VaultEdgeWorld):F2}");
                    Object.DestroyImmediate(cam.gameObject);
                    snap++;
                }
            }
            Texture2D grid = Grid(tiles, 2);
            Save(grid, "vault_sandbag_T012_030_045_060");
            Object.DestroyImmediate(grid);
            a.ResetAnimatorState();
            Object.DestroyImmediate(a.gameObject);
            Cleanup();
        }

        // ------------------------------------------------------------------ B-MOV-6: P92 trên lính

        /// <summary>Lính cầm P92: đứng hông và ngắm, nhìn gần tay từ hai phía.</summary>
        public static void P92Soldier()
        {
            NewScene();
            MakeGround();
            var tiles = new List<Texture2D>();
            foreach (bool aim in new[] { false, true })
            {
                SoldierAnimator a = SpawnSoldier(new Vector3(0f, 0f, 0f), 0f);
                a.ApplyMotion(new RemoteSoldierMotion { Speed = 0f, Hp = 100f, Weapon = "p92", Aiming = aim });
                Run(a, 60);
                Vector3 hands = (a.Rig.HandL.position + a.Rig.HandR.position) * 0.5f;
                foreach (Vector3 off in new[] { new Vector3(-0.9f, 0.15f, 0.9f), new Vector3(0.9f, 0.15f, 0.9f) })
                {
                    Camera cam = MakeCamera(hands + off, hands, 25f, 0.05f);
                    tiles.Add(RenderTex(cam, 700, 560));
                    Object.DestroyImmediate(cam.gameObject);
                }
                a.ResetAnimatorState();
                Object.DestroyImmediate(a.gameObject);
            }
            Texture2D grid = Grid(tiles, 2);
            Save(grid, "p92_soldier_hip_and_aim");
            Object.DestroyImmediate(grid);
            Cleanup();
        }
    }
}
