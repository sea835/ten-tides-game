using System;
using System.IO;
using System.Linq;
using System.Text;
using TenTides.Character;
using TenTides.Net;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace TenTides.EditorTools.Shots
{
    /// <summary>
    /// Ảnh kiểm W23 chars (lính bớt nhựa/đơ/cứng), Edit mode, camera tạm, không vào Play mode.
    /// Chạy: TT_SHOT_DIR=&lt;thư mục&gt; unity_exec.sh $PWD TenTides.EditorTools.Shots.CharShots.All (hoặc từng hàm).
    /// Góc chụp: đứng (hít/thở ra, trước + hông), đi, chạy nước rút (hông + 3/4 trước), rẽ gấp, dừng gấp, trúng ngực, trúng chân,
    /// cận mặt, cận tay, cận vải áo/giáp dưới nắng. Ghi thêm chars_log.txt (số Breath/Fatigue/StopPitch/Stagger… theo mốc ảnh).
    /// </summary>
    public static class CharShots
    {
        private const string PrefabPath = "Assets/Prefabs/Soldier.prefab";
        private const float Dt = 1f / 60f;
        private const int W = 960, H = 720;

        private static readonly StringBuilder Log = new StringBuilder();
        private static double s_now = 1.0;

        public static string ShotDir()
        {
            string dir = Environment.GetEnvironmentVariable("TT_SHOT_DIR");
            if (string.IsNullOrEmpty(dir)) dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../Temp/CharShots"));
            Directory.CreateDirectory(dir);
            return dir;
        }

        public static void All()
        {
            foreach (Action a in new Action[] { Idle, Moving, Turn, Stop, Hits, Closeups, Poses, GaitStrips, GripTable, ActionStrips })
            {
                try { a(); }
                catch (Exception e) { Note("LỖI " + a.Method.Name + ": " + e); }
            }

            File.WriteAllText(Path.Combine(ShotDir(), "chars_log.txt"), Log.ToString());
        }

        private static void Note(string s)
        {
            Log.AppendLine(s);
            Debug.Log("[CharShots] " + s);
        }

        // ------------------------------------------------------------------ cảnh

        private static SoldierAnimator Begin(string weapon = "m416")
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.62f, 0.68f, 0.78f);
            RenderSettings.ambientEquatorColor = new Color(0.5f, 0.5f, 0.46f);
            RenderSettings.ambientGroundColor = new Color(0.28f, 0.26f, 0.2f);
            RenderSettings.fog = false;
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.7f;
            sun.color = new Color(1f, 0.95f, 0.86f);
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(42f, -35f, 0f);
            var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ground.transform.position = new Vector3(0f, -0.5f, 0f);
            ground.transform.localScale = new Vector3(120f, 1f, 120f);
            var gm = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = new Color(0.36f, 0.38f, 0.25f) };
            ground.GetComponent<Renderer>().sharedMaterial = gm;

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            var go = (GameObject)Object.Instantiate(prefab, Vector3.zero, Quaternion.identity);
            go.name = "CharShot_Soldier";
            var a = go.GetComponent<SoldierAnimator>();
            a.EnsureInitialized();
            a.SetGroundProbeSettings(0, false);
            a.Secondary.Reset(7u); // pha thở/đổi chân cố định để ảnh chạy lại giống nhau
            s_now = 1.0;
            Set(a, new RemoteSoldierMotion { Speed = 0f, Hp = 100f, Weapon = weapon });
            Frames(a, 20, 0f);
            return a;
        }

        private static void End(SoldierAnimator a)
        {
            a.ResetAnimatorState();
            Object.DestroyImmediate(a.gameObject);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        private static void Set(SoldierAnimator a, RemoteSoldierMotion m) => a.ApplyMotion(in m);

        /// <summary>Chạy n khung; speed &gt; 0 thì lính thật sự tiến về trước (để vận tốc đo từ vị trí khớp Speed).</summary>
        private static void Frames(SoldierAnimator a, int n, float speed)
        {
            for (int i = 0; i < n; i++)
            {
                s_now += Dt;
                if (speed > 0f) a.transform.position += a.transform.forward * (speed * Dt);
                a.Step(Dt, s_now);
            }
        }

        private static Camera Cam(Vector3 pos, Vector3 look, float fov)
        {
            var go = new GameObject("CharShotCam");
            var cam = go.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.46f, 0.55f, 0.66f);
            cam.fieldOfView = fov;
            cam.nearClipPlane = 0.03f;
            cam.farClipPlane = 200f;
            cam.transform.position = pos;
            cam.transform.LookAt(look);
            cam.GetUniversalAdditionalCameraData().renderPostProcessing = false;
            return cam;
        }

        /// <summary>Ảnh từ góc cho trước, camera đi theo lính (toạ độ cục bộ của lính: x phải, z trước).</summary>
        private static void Shoot(SoldierAnimator a, string name, Vector3 localCam, Vector3 localLook, float fov)
        {
            Transform t = a.transform;
            // Cả bộ ảnh chạy trong một khung Editor: không ép thì lưới da giữ tư thế của lần render trước (súng đổi, tay không đổi).
            foreach (var smr in a.GetComponentsInChildren<SkinnedMeshRenderer>(true)) smr.forceMatrixRecalculationPerRender = true;
            Camera cam = Cam(t.TransformPoint(localCam), t.TransformPoint(localLook), fov);
            var rt = RenderTexture.GetTemporary(W, H, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            cam.targetTexture = rt;
            for (int i = 0; i < 2; i++) cam.Render();
            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            cam.targetTexture = null;
            RenderTexture.ReleaseTemporary(rt);
            File.WriteAllBytes(Path.Combine(ShotDir(), name + ".png"), tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            Object.DestroyImmediate(cam.gameObject);
            Note($"ảnh {name}: breath={a.Secondary.Breath:F2} fatigue={a.Secondary.Fatigue:F2} stop={a.Secondary.StopPitch:F3} stagger={a.Secondary.StaggerDrop:F3} head={a.Secondary.HeadYaw:F2}");
        }

        private static readonly Vector3 SideCam = new Vector3(3.4f, 1.15f, 0.3f), SideLook = new Vector3(0f, 1.0f, 0.2f);
        private static readonly Vector3 FrontCam = new Vector3(0.6f, 1.3f, 3.6f), FrontLook = new Vector3(0f, 1.0f, 0f);
        private static readonly Vector3 TqCam = new Vector3(2.4f, 1.4f, 2.6f), TqLook = new Vector3(0f, 1.0f, 0.1f);

        // ------------------------------------------------------------------ các bộ ảnh

        /// <summary>Đứng yên: khung hít vào / thở ra (ngực, vai), đổi chân trụ (khung đầu và khung sau ~6 s).</summary>
        public static void Idle()
        {
            SoldierAnimator a = Begin();
            double best = -2, worst = 2;
            int fi = 0, fo = 0;
            for (int f = 0; f < 60 * 8; f++)
            {
                Frames(a, 1, 0f);
                double b = a.Secondary.Breath;
                if (b > best) { best = b; fi = f; }
                if (b < worst) { worst = b; fo = f; }
            }

            Note($"đứng: hít đỉnh khung {fi}, thở ra đáy khung {fo}");
            for (int pass = 0; pass < 2; pass++)
            {
                int target = pass == 0 ? fi : fo;
                End(a);
                a = Begin();
                Frames(a, target + 1, 0f);
                string tag = pass == 0 ? "inhale" : "exhale";
                Shoot(a, "idle_side_" + tag, SideCam, SideLook, 28f);
                Shoot(a, "idle_front_" + tag, FrontCam, FrontLook, 28f);
            }

            End(a);
            a = Begin();
            Frames(a, 60 * 5, 0f);
            Shoot(a, "idle_34_t5s", TqCam, TqLook, 28f);
            Frames(a, 60 * 4, 0f);
            Shoot(a, "idle_34_t9s_other_leg", TqCam, TqLook, 28f);
            End(a);
        }

        /// <summary>Đi, chạy nước rút (hông + 3/4 trước + tay không), sau khi chạy lâu: thở dốc.</summary>
        public static void Moving()
        {
            SoldierAnimator a = Begin();
            Set(a, new RemoteSoldierMotion { Moving = true, Speed = 1.4f, Hp = 100f, Weapon = "m416" });
            Frames(a, 90, 1.4f);
            Shoot(a, "walk_side", SideCam, SideLook, 28f);
            Set(a, new RemoteSoldierMotion { Moving = true, Running = true, Speed = 8f, Hp = 100f, Weapon = "m416" });
            Frames(a, 90, 8f);
            Shoot(a, "sprint_side", SideCam, SideLook, 28f);
            Shoot(a, "sprint_34_front", new Vector3(-2.6f, 1.3f, 3.2f), TqLook, 28f);
            Frames(a, 60 * 8, 8f);
            Shoot(a, "sprint_after8s", SideCam, SideLook, 28f);
            Set(a, new RemoteSoldierMotion { Speed = 0f, Hp = 100f, Weapon = "m416" });
            Frames(a, 40, 0f);
            Shoot(a, "winded_idle_front", FrontCam, FrontLook, 28f);
            End(a);

            a = Begin("");
            Set(a, new RemoteSoldierMotion { Moving = true, Running = true, Speed = 8f, Hp = 100f, Weapon = "" });
            Frames(a, 100, 8f);
            Shoot(a, "sprint_unarmed_side", SideCam, SideLook, 28f);
            Shoot(a, "sprint_unarmed_front", FrontCam, FrontLook, 28f);
            End(a);
        }

        /// <summary>Rẽ gấp 90° giữa lúc chạy: nghiêng người vào cua, súng trễ.</summary>
        public static void Turn()
        {
            SoldierAnimator a = Begin();
            Set(a, new RemoteSoldierMotion { Moving = true, Running = true, Speed = 7f, Hp = 100f, Weapon = "m416" });
            Frames(a, 90, 7f);
            for (int f = 0; f < 20; f++)
            {
                a.transform.rotation = Quaternion.Euler(0f, 90f * (f + 1) / 20f, 0f);
                Frames(a, 1, 7f);
                if (f == 10) Shoot(a, "turn_mid_front", new Vector3(-2.0f, 1.3f, 3.2f), TqLook, 30f);
            }

            Shoot(a, "turn_end_side", SideCam, SideLook, 28f);
            End(a);
        }

        /// <summary>Dừng gấp từ chạy: khựng + chúi, rồi ổn định.</summary>
        public static void Stop()
        {
            SoldierAnimator a = Begin();
            Set(a, new RemoteSoldierMotion { Moving = true, Running = true, Speed = 7f, Hp = 100f, Weapon = "m416" });
            Frames(a, 90, 7f);
            Shoot(a, "stop_0_running", SideCam, SideLook, 28f);
            Set(a, new RemoteSoldierMotion { Speed = 0f, Hp = 100f, Weapon = "m416" });
            double peak = 0;
            for (int f = 0; f < 40; f++)
            {
                Frames(a, 1, 0f);
                peak = Math.Max(peak, a.Secondary.StopPitch);
                if (f == 6) Shoot(a, "stop_1_100ms", SideCam, SideLook, 28f);
                if (f == 14) Shoot(a, "stop_2_250ms", SideCam, SideLook, 28f);
                if (f == 39) Shoot(a, "stop_3_settled", SideCam, SideLook, 28f);
            }

            Note($"dừng gấp: StopPitch đỉnh {peak:F3} rad");
            End(a);
        }

        /// <summary>Trúng ngực (từ trước, từ bên) và trúng chân: ảnh ở 80 ms và 300 ms sau phát đạn.</summary>
        public static void Hits()
        {
            var cases = new (string name, double dx, double dz, double ey)[]
            {
                ("hit_chest_front", 0, -1, 1.1),
                ("hit_chest_left", -1, 0, 1.1),
                ("hit_leg_front", 0, -1, 0.3),
                ("hit_leg_left", -1, 0, 0.3),
            };
            foreach (var c in cases)
            {
                SoldierAnimator a = Begin();
                Set(a, new RemoteSoldierMotion { Speed = 0f, Hp = 100f, Weapon = "m416" });
                Frames(a, 20, 0f);
                a.NotifyShot(c.dx, 0, c.dz, 0, c.ey, 0);
                Set(a, new RemoteSoldierMotion { Speed = 0f, Hp = 80f, Weapon = "m416" });
                Frames(a, 5, 0f);
                Shoot(a, c.name + "_80ms", c.dx != 0 ? FrontCam : SideCam, c.dx != 0 ? FrontLook : SideLook, 28f);
                Frames(a, 15, 0f);
                Shoot(a, c.name + "_300ms", c.dx != 0 ? FrontCam : SideCam, c.dx != 0 ? FrontLook : SideLook, 28f);
                End(a);
            }

            SoldierAnimator g = Begin();
            Frames(g, 10, 0f);
            g.NotifyHeardShot(6.0, 0.0); // tiếng súng bên trái
            Frames(g, 25, 0f);
            Shoot(g, "glance_left_front", new Vector3(0.4f, 1.55f, 1.6f), new Vector3(0f, 1.5f, 0f), 24f);
            End(g);
        }

        /// <summary>Dải 8 pha một chu kỳ bước, nhìn nghiêng (đi ngang nhìn từ trước): chạy, đi, ngang, lùi, ngồi đi.</summary>
        public static void GaitStrips()
        {
            var cases = new (string name, float yawVel, float speed, bool crouch, bool front)[]
            {
                ("gait_walk", 0f, 1.4f, false, false), ("gait_run", 0f, 5f, false, false), ("gait_strafe", 90f, 2.5f, false, true),
                ("gait_back", 180f, 1.8f, false, false), ("gait_crouch", 0f, 1.4f, true, false),
            };
            foreach (var c in cases)
            {
                SoldierAnimator a = Begin();
                Set(a, new RemoteSoldierMotion { Moving = true, Crouching = c.crouch, Speed = c.speed, Hp = 100f, Weapon = "m416", Reload = -1f });
                Vector3 v = Quaternion.Euler(0f, c.yawVel, 0f) * Vector3.forward * c.speed;
                void One() { s_now += Dt; a.transform.position += v * Dt; a.Step(Dt, s_now); }
                for (int i = 0; i < 90; i++) One();
                for (int k = 0; k < 8; k++)
                {
                    // Chờ pha đi qua mốc k/8.
                    for (int i = 0; i < 240; i++)
                    {
                        double before = a.GaitPhase01;
                        One();
                        double moved = (a.GaitPhase01 - before + 1.0) % 1.0;
                        if ((k / 8.0 - before + 1.0) % 1.0 <= moved) break;
                    }
                    Shoot(a, c.name + "_" + k, (c.front ? FrontCam : SideCam) + Vector3.down * 0.35f, (c.front ? FrontLook : SideLook) + Vector3.down * 0.35f, 30f);
                }
                Note($"{c.name}: trọng số mocap {a.GaitClipWeight:F2}");
                End(a);
            }
        }

        /// <summary>Bảng 6 súng × 4 tư thế (đứng ngắm, chạy, ngồi, nằm): ảnh 3/4 + cận hai tay.</summary>
        public static void GripTable()
        {
            foreach (string gun in new[] { "m416", "akm", "ump45", "sks", "awm", "p92" })
                foreach (string pose in new[] { "aim", "run", "crouch", "prone" })
                {
                    SoldierAnimator a = Begin(gun);
                    bool run = pose == "run";
                    Set(a, new RemoteSoldierMotion
                    {
                        Hp = 100f, Weapon = gun, Reload = -1f, Aiming = pose == "aim", Crouching = pose == "crouch", Prone = pose == "prone",
                        Moving = run, Running = run, Speed = run ? 7f : 0f,
                    });
                    Frames(a, 100, run ? 7f : 0f);
                    Vector3 body = a.transform.InverseTransformPoint(a.Rig.Torso.position);
                    Vector3 hands = a.transform.InverseTransformPoint((a.Rig.HandL.position + a.Rig.HandR.position) * 0.5f);
                    Shoot(a, "grip_" + gun + "_" + pose + "_34", body + new Vector3(2.0f, 0.5f, 2.2f), body, 28f);
                    Shoot(a, "grip_" + gun + "_" + pose + "_hands", hands + new Vector3(-0.8f, 0.3f, 0.6f), hands, 30f);
                    float gl = Vector3.Distance(a.Rig.HandL.TransformPoint(SoldierAnimator.PalmL), a.SupportGripWorld);
                    float gr = Vector3.Distance(a.Rig.HandR.TransformPoint(SoldierAnimator.PalmR), a.TriggerGripWorld);
                    Note($"nắm {gun} {pose}: hở trái {gl * 100f:F1} cm, phải {gr * 100f:F1} cm");
                    End(a);
                }

            // Súng dài chưa chỉnh riêng: chỉ xem tư thế ngắm.
            foreach (string gun in new[] { "scar", "vector", "m249", "dp28", "s686", "s1897", "kar98k" })
            {
                SoldierAnimator a = Begin(gun);
                Set(a, new RemoteSoldierMotion { Hp = 100f, Weapon = gun, Reload = -1f, Aiming = true });
                Frames(a, 100, 0f);
                Vector3 body = a.transform.InverseTransformPoint(a.Rig.Torso.position);
                Vector3 hands = a.transform.InverseTransformPoint((a.Rig.HandL.position + a.Rig.HandR.position) * 0.5f);
                Shoot(a, "grip_" + gun + "_aim_34", body + new Vector3(2.0f, 0.5f, 2.2f), body, 28f);
                Shoot(a, "grip_" + gun + "_aim_hands", hands + new Vector3(-0.8f, 0.3f, 0.6f), hands, 30f);
                End(a);
            }
        }

        /// <summary>Dải 8 mốc: nạp đạn (M416, P92, AWM), ném lựu đạn, trúng đạn (đầu, ngực, chân), chết; thêm lên khoá AWM.</summary>
        public static void ActionStrips()
        {
            Vector3 cam = new Vector3(-1.5f, 1.45f, 2.1f), look = new Vector3(0f, 1.15f, 0.1f);
            foreach (string gun in new[] { "m416", "p92", "awm" })
            {
                SoldierAnimator a = Begin(gun);
                Set(a, new RemoteSoldierMotion { Hp = 100f, Weapon = gun, Reload = 0f });
                Frames(a, 1, 0f);
                int total = Mathf.RoundToInt(a.ReloadSeconds / Dt);
                for (int k = 0, f = 1; k < 8; k++)
                {
                    int target = Mathf.RoundToInt(total * (0.08f + 0.12f * k));
                    Frames(a, target - f, 0f);
                    f = target;
                    // Cận trước-trái: ngực và súng đầy khung để thấy băng đạn trong tay.
                    Shoot(a, "reload_" + gun + "_" + k, new Vector3(-0.85f, 1.45f, 1.15f), new Vector3(0f, 1.15f, 0.2f), 40f);
                }
                End(a);
            }

            SoldierAnimator t = Begin("m416");
            Set(t, new RemoteSoldierMotion { Hp = 100f, Weapon = "m416", Reload = -1f, Act = "throw", ActN = 0 });
            Frames(t, 2, 0f);
            Set(t, new RemoteSoldierMotion { Hp = 100f, Weapon = "m416", Reload = -1f, Act = "throw", ActN = 1 });
            for (int k = 0; k < 8; k++)
            {
                Frames(t, k == 0 ? 1 : 6, 0f);
                Shoot(t, "throw_" + k, TqCam, TqLook, 30f);
            }
            End(t);

            foreach (var c in new (string name, double ey, float hp)[] { ("head", 1.62, 70f), ("chest", 1.2, 70f), ("leg", 0.3, 75f), ("death", 1.2, 0f) })
            {
                SoldierAnimator a = Begin();
                Frames(a, 20, 0f);
                a.NotifyShot(0.3, 0, -1, 0.15, c.ey, 0.1);
                Set(a, new RemoteSoldierMotion { Hp = c.hp, Dead = c.hp <= 0f, Weapon = "m416", Reload = -1f });
                for (int k = 0; k < 8; k++)
                {
                    Frames(a, c.hp <= 0f ? (k < 4 ? 4 : 15) : 3, 0f);
                    Shoot(a, (c.hp <= 0f ? "" : "hit_") + c.name + "_" + k, SideCam, SideLook, 30f);
                }
                End(a);
            }

            SoldierAnimator b = Begin("awm");
            Set(b, new RemoteSoldierMotion { Hp = 100f, Weapon = "awm", Reload = -1f, Firing = 1 });
            for (int k = 0; k < 8; k++)
            {
                Frames(b, 9, 0f);
                Shoot(b, "bolt_awm_" + k, cam, look, 30f);
            }
            End(b);
        }

        /// <summary>Ngồi xổm, nằm, ngắm (m416) và đứng với akm/awm/p92/rpg7: mỗi tư thế một ảnh 3/4 toàn thân + một ảnh cận hai tay.</summary>
        [MenuItem("TenTides/Shots/Character Poses")]
        public static void Poses()
        {
            var cases = new (string name, RemoteSoldierMotion m)[]
            {
                ("crouch_m416", new RemoteSoldierMotion { Hp = 100f, Weapon = "m416", Reload = -1f, Crouching = true }),
                ("prone_m416", new RemoteSoldierMotion { Hp = 100f, Weapon = "m416", Reload = -1f, Prone = true }),
                ("prone_awm", new RemoteSoldierMotion { Hp = 100f, Weapon = "awm", Reload = -1f, Prone = true }),
                ("aim_m416", new RemoteSoldierMotion { Hp = 100f, Weapon = "m416", Reload = -1f, Aiming = true }),
                ("stand_akm", new RemoteSoldierMotion { Hp = 100f, Weapon = "akm", Reload = -1f }),
                ("stand_awm", new RemoteSoldierMotion { Hp = 100f, Weapon = "awm", Reload = -1f }),
                ("stand_ump45", new RemoteSoldierMotion { Hp = 100f, Weapon = "ump45", Reload = -1f }),
                ("stand_sks", new RemoteSoldierMotion { Hp = 100f, Weapon = "sks", Reload = -1f }),
                ("stand_p92", new RemoteSoldierMotion { Hp = 100f, Weapon = "p92", Reload = -1f }),
                ("stand_rpg7", new RemoteSoldierMotion { Hp = 100f, Weapon = "rpg7", Reload = -1f }),
            };
            foreach (var c in cases)
            {
                SoldierAnimator a = Begin(c.m.Weapon);
                Set(a, c.m);
                Frames(a, 120, 0f);
                Vector3 body = a.transform.InverseTransformPoint(a.Rig.Torso.position);
                Vector3 hands = a.transform.InverseTransformPoint((a.Rig.HandL.position + a.Rig.HandR.position) * 0.5f);
                Shoot(a, c.name + "_34", body + new Vector3(2.4f, 0.5f, 2.6f), body, 28f);
                Shoot(a, c.name + "_hands", hands + new Vector3(0.8f, 0.25f, 0.55f), hands, 28f);
                Measure(a, c.name);
                End(a);
            }
        }

        /// <summary>Số đo cho ảnh tư thế: đỉnh thấp nhất theo xương (đất y = 0) và tay trái so với ốp lót.</summary>
        private static void Measure(SoldierAnimator a, string name)
        {
            var low = new System.Collections.Generic.SortedDictionary<string, float>();
            var mesh = new Mesh();
            foreach (var smr in a.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                smr.BakeMesh(mesh, true);
                Vector3[] v = mesh.vertices;
                BoneWeight[] w = smr.sharedMesh.boneWeights;
                for (int i = 0; i < v.Length; i++)
                {
                    string bone = smr.bones[w[i].boneIndex0].name;
                    float y = smr.transform.TransformPoint(v[i]).y;
                    if (!low.TryGetValue(bone, out float m) || y < m) low[bone] = y;
                }
            }
            Object.DestroyImmediate(mesh);
            var sb = new StringBuilder(name + " đáy(m):");
            foreach (var kv in low)
                if (!char.IsDigit(kv.Key[kv.Key.Length - 3])) sb.Append($" {kv.Key}={kv.Value:F2}");
            Note(sb.ToString());
            Transform gun = a.Rig.Body.Find("Weapon_" + a.GetComponent<SoldierAnimator>().ActiveWeaponId);
            if (gun == null) return;
            Vector3 palm = gun.InverseTransformPoint(a.Rig.HandL.TransformPoint(SoldierAnimator.PalmL));
            Vector3 tip = gun.InverseTransformPoint(a.GetComponentsInChildren<Transform>(true).First(t => t.name == "middle3_L").position);
            Vector3 p = WeaponMetrics.GetSpec(a.ActiveWeaponId).Support;
            Note($"{name} hệ súng: lòng trái={palm:F3} đầu ngón giữa={tip:F3} điểm đỡ=({-p.x:F3},{p.y:F3},{p.z:F3}) vai→đỡ={Vector3.Distance(a.Rig.UpperL.position, gun.TransformPoint(new Vector3(-p.x, p.y, p.z))):F3}");
        }

        /// <summary>Cận mặt, cận tay, cận vải áo/giáp dưới nắng: kiểm da (đỏ má/mũi), vải nhám, bẩn từ giày, AO nách/khuỷu, giáp sờn.</summary>
        public static void Closeups()
        {
            SoldierAnimator a = Begin();
            Frames(a, 30, 0f);
            Shoot(a, "close_face", new Vector3(0.35f, 1.62f, 0.85f), a.transform.InverseTransformPoint(a.Rig.Head.position + new Vector3(0f, 0.1f, 0f)), 22f);
            Shoot(a, "close_hand_r", new Vector3(0.75f, 1.0f, 0.55f), a.transform.InverseTransformPoint(a.Rig.HandR.position), 24f);
            Shoot(a, "close_cloth_torso", new Vector3(0.9f, 1.3f, 0.9f), new Vector3(0f, 1.25f, 0.1f), 26f);
            Shoot(a, "close_armpit_back", new Vector3(-0.9f, 1.35f, -0.9f), new Vector3(0f, 1.25f, -0.1f), 26f);
            Shoot(a, "close_legs_boots", new Vector3(1.4f, 0.5f, 1.2f), new Vector3(0f, 0.4f, 0f), 30f);
            Shoot(a, "close_helmet_gear", new Vector3(0.9f, 1.8f, 1.1f), a.transform.InverseTransformPoint(a.Rig.Head.position + new Vector3(0f, 0.12f, 0f)), 26f);
            End(a);
        }
    }
}
