using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using TenTides.CameraSystem;
using TenTides.Core.Fire;
using TenTides.Core.Weapons;
using TenTides.Settings;
using TenTides.Weapons;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TenTides.EditorTools.Shots
{
    /// <summary>
    /// Ảnh và bảng số của gun-recoil (wave K), chạy trong Edit mode (camera tạm, render vào RenderTexture, không vào Play mode):
    ///  - <see cref="Frames"/>: viewmodel AWM và AK bắn hông, chụp ở t = 0, 35, 120, 300 ms sau phát bắn (từng ảnh + một tờ ghép 2×2);
    ///  - <see cref="Table"/>: bảng trước/sau theo 6 lớp (lùi, nâng, xoay, hồi, camera impulse, hệ số khuếch giật ngắm) ra recoil_table.txt.
    /// Chạy: unity_exec.sh &lt;worktree&gt; TenTides.EditorTools.Shots.RecoilShots.All (TT_SHOT_DIR = thư mục ảnh).
    /// </summary>
    public static class RecoilShots
    {
        private const int W = 960;
        private const int H = 540;
        private const float StepSec = 0.005f;

        public static void All()
        {
            Table();
            Frames("awm", "");
            Frames("akm", "");
        }

        private static string Dir() => FeelShots.ShotDir();

        // ---------------------------------------------------------------- bảng số

        /// <summary>Số cũ của bốn lò xo WeaponViewModel (trước wave K) với Power = punch.Body của lớp; đo bằng cùng phép Euler cũ.</summary>
        private static (float back, float rise, float roll) Legacy(string cls)
        {
            float p = (float)FireConst.Punch[cls].Body;
            return (Peak(300f, 24f, 2.4f * p, 0.07f), Peak(220f, 20f, 4.6f * p, 0.11f * Mathf.Rad2Deg), Peak(170f, 17f, 1.5f * p, 0.07f * Mathf.Rad2Deg));
        }

        private static float Peak(float k, float c, float v0, float scale)
        {
            float x = 0f, v = v0, best = 0f;
            const float dt = 1f / 480f;
            for (int i = 0; i < 480; i++)
            {
                v += (-k * x - c * v) * dt;
                x += v * dt;
                best = Mathf.Max(best, Mathf.Abs(x));
            }

            return best * scale;
        }

        public static void Table()
        {
            // (lớp, súng đại diện, camera impulse CŨ trước wave K).
            var rows = new (string cls, string id, float oldShake)[]
            {
                ("sniper", "awm", 0.26f), ("sniper", "kar98k", 0.16f), ("shotgun", "s686", 0.20f), ("ar", "m416", 0.06f), ("ar", "akm", 0.08f),
                ("lmg", "m249", 0.09f), ("smg", "ump45", 0.01f), ("pistol", "p92", 0.04f),
            };
            GameSettingsData s = GameSettingsData.CreateDefault();
            var sb = new StringBuilder();
            sb.AppendLine("gun-recoil: bảng trước → sau (bắn hông, một phát, bước 1 ms; camera impulse ở cài đặt mặc định)");
            sb.AppendLine("lớp/súng         | lùi mm (cũ→mới ×)     | nâng ° (cũ→mới ×)    | xoay ° (cũ→mới)  | đỉnh ms | hồi ms | impulse cũ→mới | pitch-up ° | khuếch ngắm");
            foreach ((string cls, string id, float oldShake) in rows)
            {
                RecoilProfile p = RecoilFeel.ProfileFor(cls);
                var sim = new RecoilViewSim();
                sim.Fire(in p, 0f, 1, 0.5f, 0.9f, 1f);
                float back = 0f, rise = 0f, roll = 0f, peakMs = 0f, recoverMs = 0f;
                var trace = new List<Vector3>();
                for (int i = 1; i <= 1000; i++)
                {
                    sim.Step(in p, 0.001f);
                    if (sim.BackMeters > back)
                    {
                        back = sim.BackMeters;
                        peakMs = i;
                    }

                    rise = Mathf.Max(rise, sim.RiseDeg);
                    roll = Mathf.Max(roll, Mathf.Abs(sim.RollDeg));
                    trace.Add(new Vector3(sim.BackMeters, sim.RiseDeg, sim.RollDeg));
                }

                for (int i = 0; i < trace.Count; i++)
                {
                    Vector3 t = trace[i];
                    if (Mathf.Abs(t.x) > 0.01f * back || Mathf.Abs(t.y) > 0.01f * rise || Mathf.Abs(t.z) > 0.01f * roll) recoverMs = i + 1;
                }

                var old = Legacy(cls);
                float shake = FeelMath.ComputeFireStrength(id, cls, 0f, in s);
                float pitchUp = CameraImpulseLogic.ComputeFirePitchUpDeg(shake, in s);
                sb.AppendLine($"{cls,-8}/{id,-8} | {old.back * 1000f,5:F1} → {back * 1000f,5:F1} (×{back / old.back,4:F1}) | {old.rise,4:F2} → {rise,4:F2} (×{rise / old.rise,4:F1}) | {old.roll,4:F2} → {roll,4:F2}   | {peakMs,5:F0}   | {recoverMs,5:F0}  | {oldShake,4:F2} → {shake,4:F2}  | {pitchUp,5:F2}      | ×{p.AimKickUp:F2}");
            }

            sb.AppendLine();
            sb.AppendLine("Khi ngắm (ADS) tay súng còn " + (RecoilFeel.AdsKeep * 100f).ToString("F0") + "% so với hông (cũ 70%).");
            File.WriteAllText(Path.Combine(Dir(), "recoil_table.txt"), sb.ToString());
            Debug.Log("[RecoilShots]\n" + sb);
        }

        // ---------------------------------------------------------------- ảnh

        private sealed class Stage : IDisposable
        {
            public readonly List<Object> Created = new List<Object>();
            public Camera Cam;
            public WeaponViewModel Vm;
            public WeaponDef Def;
            public FireState Fs = new FireState();
            public FireStance Stance = new FireStance { FirstPerson = true };
            public double NowMs = 5000.0;

            public void Dispose()
            {
                for (int i = Created.Count - 1; i >= 0; i--)
                {
                    if (Created[i] != null) Object.DestroyImmediate(Created[i]);
                }

                Created.Clear();
            }
        }

        private static Stage Build(string weaponId)
        {
            var st = new Stage();
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.55f, 0.58f, 0.62f);
            RenderSettings.fog = false;

            var sunGo = new GameObject("RecoilShot_Sun");
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.25f;
            sunGo.transform.rotation = Quaternion.Euler(48f, -28f, 0f);
            st.Created.Add(sunGo);

            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            var groundMat = new Material(lit);
            groundMat.SetColor("_BaseColor", new Color(0.42f, 0.39f, 0.31f));
            st.Created.Add(groundMat);
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.transform.localScale = new Vector3(40f, 1f, 40f);
            ground.GetComponent<Renderer>().sharedMaterial = groundMat;
            st.Created.Add(ground);

            // Vài vật mốc ở xa để thấy nòng nâng lên so với đường chân trời.
            Color[] cols = { new Color(0.75f, 0.2f, 0.18f), new Color(0.2f, 0.45f, 0.75f), new Color(0.85f, 0.75f, 0.2f) };
            for (int i = 0; i < cols.Length; i++)
            {
                var m = new Material(lit);
                m.SetColor("_BaseColor", cols[i]);
                st.Created.Add(m);
                var c = GameObject.CreatePrimitive(PrimitiveType.Cube);
                c.transform.position = new Vector3(-3f + i * 3f, 1.5f, 9f + i * 3f);
                c.transform.localScale = new Vector3(1.2f, 3f, 1.2f);
                c.GetComponent<Renderer>().sharedMaterial = m;
                st.Created.Add(c);
            }

            var camGo = new GameObject("RecoilShot_Cam");
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 70f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 300f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.55f, 0.7f, 0.9f);
            camGo.transform.SetPositionAndRotation(new Vector3(0f, 1.6f, 0f), Quaternion.identity);
            st.Created.Add(camGo);
            st.Cam = cam;

            var db = AssetDatabase.LoadAssetAtPath<WeaponDatabase>("Assets/Prefabs/Weapons/WeaponDatabase.asset");
            var vmGo = new GameObject("RecoilShot_VM");
            st.Created.Add(vmGo);
            st.Vm = vmGo.AddComponent<WeaponViewModel>();
            st.Vm.Initialize(db, db.Tables, cam);
            st.Def = db.Tables.Catalog.Weapons[weaponId];
            st.Fs.Gun.Weapon = weaponId;
            return st;
        }

        private static void Step(Stage st, int steps)
        {
            for (int i = 0; i < steps; i++)
            {
                st.NowMs += StepSec * 1000.0;
                st.Vm.UpdateViewModel(st.NowMs, StepSec, true, true, st.Def, "", "", 30, st.Fs, st.Stance, Vector3.zero, 0f, 0f, 0.0, 0.0, 0f, false);
            }
        }

        private static Texture2D Capture(Camera cam)
        {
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
            return tex;
        }

        /// <summary>Viewmodel của một súng ở t = 0, 35, 120, 300 ms sau phát bắn; ghi từng ảnh và tờ ghép 2×2.</summary>
        public static void Frames(string weaponId, string tag)
        {
            UnityEngine.Random.InitState(11);
            var sb = new StringBuilder();
            using (Stage st = Build(weaponId))
            {
                st.Stance.Aiming = false;
                st.Stance.AdsT = 0.0;
                Step(st, 60); // súng lên xong, đứng yên
                var shots = new List<Texture2D>();
                int[] marksMs = { 0, 35, 120, 300 };
                int elapsedSteps = 0;
                RecoilViewSim sim = st.Vm.RecoilSim;
                foreach (int ms in marksMs)
                {
                    if (ms == 0)
                    {
                        // Ngay trước phát bắn.
                    }
                    else
                    {
                        if (elapsedSteps == 0)
                        {
                            st.Fs.Recoil.Fired++;
                        }

                        int target = Mathf.RoundToInt(ms / (StepSec * 1000f));
                        Step(st, target - elapsedSteps);
                        elapsedSteps = target;
                    }

                    Texture2D tex = Capture(st.Cam);
                    string file = $"recoil_{weaponId}{tag}_t{ms:D3}ms.png";
                    File.WriteAllBytes(Path.Combine(Dir(), file), tex.EncodeToPNG());
                    shots.Add(tex);
                    if (sim != null)
                    {
                        sb.AppendLine($"{weaponId} t={ms,3} ms: lùi {sim.BackMeters * 1000f,6:F2} mm, nâng {sim.RiseDeg,5:F2}°, xoay {sim.RollDeg,5:F2}°, ngang {sim.SideMeters * 1000f,5:F2} mm");
                    }
                }

                // Tờ ghép 2×2.
                var sheet = new Texture2D(W * 2, H * 2, TextureFormat.RGB24, false);
                for (int i = 0; i < shots.Count; i++)
                {
                    int ox = (i % 2) * W;
                    int oy = (1 - i / 2) * H;
                    sheet.SetPixels(ox, oy, W, H, shots[i].GetPixels());
                    Object.DestroyImmediate(shots[i]);
                }

                sheet.Apply();
                File.WriteAllBytes(Path.Combine(Dir(), $"recoil_{weaponId}{tag}_sheet.png"), sheet.EncodeToPNG());
                Object.DestroyImmediate(sheet);
            }

            File.WriteAllText(Path.Combine(Dir(), $"recoil_{weaponId}{tag}_log.txt"), sb.ToString());
            Debug.Log("[RecoilShots] " + sb);
        }
    }
}
