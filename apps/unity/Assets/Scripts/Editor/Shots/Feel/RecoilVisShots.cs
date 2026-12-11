using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using TenTides.CameraSystem;
using TenTides.Character;
using TenTides.Net;
using TenTides.Core.Weapons;
using TenTides.Settings;
using TenTides.Weapons;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TenTides.EditorTools.Shots
{
    /// <summary>
    /// gun-recoil-vis (wave L): đo và chụp giật súng trên tay ĐÚNG THỨ TỰ trong trận, trong Edit mode (camera tạm, không vào Play mode).
    /// Mỗi bước 5 ms làm như một khung thật: camera về tư thế gốc → WeaponController (UpdateViewModel chép tư thế camera vào gốc súng) →
    /// CameraDirector (cú ngóc FireJolt xoay camera SAU đó) → nếu có, WeaponViewModel.LateSyncToCamera (đồng bộ lại gốc súng) → render.
    /// Đo điểm đầu nòng chiếu ra pixel màn hình 1920×1080 qua ViewCamera, độ lùi/ngóc/nghiêng, khoá nòng.
    /// Chạy được trên mã CŨ (đọc trường riêng bằng reflection; thiếu LateSyncToCamera thì bỏ bước đó) để có số "trước".
    /// Chạy: TT_SHOT_DIR=&lt;thư mục&gt; unity_exec.sh &lt;worktree&gt; TenTides.EditorTools.Shots.RecoilVisShots.All
    /// </summary>
    public static class RecoilVisShots
    {
        private const float StepSec = 0.005f;
        private const int FrameW = 640;
        private const int FrameH = 360;
        private const BindingFlags BF = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

        public static void All()
        {
            Soldier();
            var sb = new StringBuilder();
            sb.AppendLine("gun-recoil-vis: đo một phát (bước 5 ms, 1920×1080, FOV " + GameSettings.DefaultFov + "°, thứ tự khung như trong trận)");
            sb.AppendLine("súng/tư thế      | px đỉnh @ms | px không ngóc cam | px +100ms (%) | px +150ms (%) | lùi mm | ngóc ° | nghiêng ° | khoá nòng mm | ngóc camera ° | lệch kính/khung");
            var rows = new List<Texture2D[]>();
            string[] guns = { "akm", "awm", "p92" };
            foreach (string g in guns)
            {
                rows.Add(Single(g, false, sb));
                rows.Add(Single(g, true, sb));
            }

            // Các lớp còn lại: chỉ số đo (không ghép ảnh).
            foreach (string g in new[] { "m416", "ump45", "vector", "m249", "sks", "s686", "kar98k", "deagle" })
            {
                Texture2D[] tmp = Single(g, false, sb);
                for (int i = 0; i < tmp.Length; i++) Object.DestroyImmediate(tmp[i]);
            }

            sb.AppendLine();
            Burst("akm", 0.1f, 20, sb);
            Burst("ump45", 0.1f, 20, sb);
            Burst("m416", 0.1f, 20, sb);

            // Tờ ghép: mỗi hàng một súng/tư thế (akm hông, akm ngắm, awm hông, awm ngắm, p92 hông, p92 ngắm);
            // cột: trước bắn, đỉnh, +100 ms, +200 ms.
            var sheet = new Texture2D(FrameW * 4, FrameH * rows.Count, TextureFormat.RGB24, false);
            for (int r = 0; r < rows.Count; r++)
            {
                for (int c = 0; c < 4; c++)
                {
                    Texture2D t = rows[r][c];
                    sheet.SetPixels(c * FrameW, (rows.Count - 1 - r) * FrameH, FrameW, FrameH, t.GetPixels());
                    Object.DestroyImmediate(t);
                }
            }

            sheet.Apply();
            File.WriteAllBytes(Path.Combine(FeelShots.ShotDir(), "recoilvis_sheet.png"), sheet.EncodeToPNG());
            Object.DestroyImmediate(sheet);
            File.WriteAllText(Path.Combine(FeelShots.ShotDir(), "recoilvis_table.txt"), sb.ToString());
            Debug.Log("[RecoilVisShots]\n" + sb);
        }

        // ---------------------------------------------------------------- sân khấu

        private sealed class Stage : IDisposable
        {
            public readonly List<Object> Created = new List<Object>();
            public Camera Cam;
            public WeaponViewModel Vm;
            public WeaponDef Def;
            public string Sight = "";
            public TenTides.Core.Fire.FireState Fs = new TenTides.Core.Fire.FireState();
            public TenTides.Core.Fire.FireStance Stance = new TenTides.Core.Fire.FireStance { FirstPerson = true };
            public double NowMs = 5000.0;
            public Quaternion BaseRot = Quaternion.identity;
            public readonly FireJolt Jolt = new FireJolt();
            public Transform GunG, Muzzle, Action, Reticle;
            public Vector3 ActionBase;
            public MethodInfo LateSync;
            public bool UseJolt = true;

            public void Dispose()
            {
                for (int i = Created.Count - 1; i >= 0; i--)
                {
                    if (Created[i] != null) Object.DestroyImmediate(Created[i]);
                }

                Created.Clear();
            }
        }

        private static Stage Build(string weaponId, string sight)
        {
            var st = new Stage { Sight = sight ?? "" };
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.55f, 0.58f, 0.62f);
            RenderSettings.fog = false;

            var sunGo = new GameObject("RecoilVis_Sun");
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

            // Lưới cột mốc ở xa: thấy được camera ngóc (cả cảnh dịch) khác với súng giật (chỉ súng dịch).
            Color[] cols = { new Color(0.75f, 0.2f, 0.18f), new Color(0.2f, 0.45f, 0.75f), new Color(0.85f, 0.75f, 0.2f) };
            for (int i = 0; i < 7; i++)
            {
                var m = new Material(lit);
                m.SetColor("_BaseColor", cols[i % 3]);
                st.Created.Add(m);
                var c = GameObject.CreatePrimitive(PrimitiveType.Cube);
                c.transform.position = new Vector3(-6f + i * 2f, 1.6f, 12f);
                c.transform.localScale = new Vector3(0.6f, 3.2f, 0.6f);
                c.GetComponent<Renderer>().sharedMaterial = m;
                st.Created.Add(c);
            }

            var camGo = new GameObject("RecoilVis_Cam");
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = GameSettings.DefaultFov;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 300f;
            cam.aspect = 16f / 9f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.55f, 0.7f, 0.9f);
            camGo.transform.SetPositionAndRotation(new Vector3(0f, 1.6f, 0f), Quaternion.identity);
            st.Created.Add(camGo);
            st.Cam = cam;

            var db = UnityEditor.AssetDatabase.LoadAssetAtPath<WeaponDatabase>("Assets/Prefabs/Weapons/WeaponDatabase.asset");
            var vmGo = new GameObject("RecoilVis_VM");
            st.Created.Add(vmGo);
            st.Vm = vmGo.AddComponent<WeaponViewModel>();
            st.Vm.SkinOverride = "";
            st.Vm.Initialize(db, db.Tables, cam);
            st.Def = db.Tables.Catalog.Weapons[weaponId];
            st.Fs.Gun.Weapon = weaponId;
            st.LateSync = typeof(WeaponViewModel).GetMethod("LateSyncToCamera", BF);
            Step(st, 1);
            Type t = typeof(WeaponViewModel);
            st.GunG = t.GetField("_gunG", BF).GetValue(st.Vm) as Transform;
            st.Muzzle = t.GetField("_muzzleRef", BF).GetValue(st.Vm) as Transform;
            st.Action = t.GetField("_actionTransform", BF).GetValue(st.Vm) as Transform;
            st.ActionBase = (Vector3)t.GetField("_actionBasePos", BF).GetValue(st.Vm);
            st.Reticle = st.GunG != null ? FindDeep(st.GunG, "ReticleDot") : null;
            if (st.Vm.ViewCamera != null) st.Vm.ViewCamera.aspect = 16f / 9f;
            return st;
        }

        private static Transform FindDeep(Transform root, string name)
        {
            if (root.name == name) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                Transform f = FindDeep(root.GetChild(i), name);
                if (f != null) return f;
            }

            return null;
        }

        /// <summary>Một khung: camera gốc → UpdateViewModel → FireJolt xoay camera (CameraDirector) → LateSyncToCamera nếu có.</summary>
        private static void Step(Stage st, int steps)
        {
            for (int i = 0; i < steps; i++)
            {
                st.NowMs += StepSec * 1000.0;
                st.Cam.transform.rotation = st.BaseRot;
                st.Vm.UpdateViewModel(st.NowMs, StepSec, true, true, st.Def, st.Sight, "", 30, st.Fs, st.Stance, Vector3.zero, 0f, 0f, 0.0, 0.0, 0f, false);
                st.Jolt.Step(StepSec);
                if (st.UseJolt) st.Cam.transform.rotation = st.BaseRot * Quaternion.Euler(-st.Jolt.PitchDeg, 0f, st.Jolt.RollDeg);
                st.LateSync?.Invoke(st.Vm, null);
            }
        }

        private static void Fire(Stage st)
        {
            st.Fs.Recoil.Fired++;
            GameSettingsData s = GameSettingsData.CreateDefault();
            float ads = (float)st.Stance.AdsT;
            float strength = FeelMath.ComputeFireStrength(st.Def.Id, st.Def.Class, ads, in s);
            st.Jolt.Kick(CameraImpulseLogic.ComputeFirePitchUpDeg(strength, in s), CameraImpulseLogic.ComputeFireBuzzDeg(strength, in s), 1f);
        }

        /// <summary>Điểm đầu nòng trên màn hình 1920×1080 (gốc dưới trái), qua ViewCamera (cùng tư thế/FOV với camera chính).</summary>
        private static Vector2 Px(Stage st, Vector3 world)
        {
            Camera c = st.Vm.ViewCamera != null ? st.Vm.ViewCamera : st.Cam;
            Vector3 v = c.WorldToViewportPoint(world);
            return new Vector2(v.x * 1920f, v.y * 1080f);
        }

        private static Texture2D Capture(Camera cam)
        {
            var rt = RenderTexture.GetTemporary(FrameW, FrameH, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            cam.targetTexture = rt;
            for (int i = 0; i < 2; i++) cam.Render();
            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(FrameW, FrameH, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, FrameW, FrameH), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            cam.targetTexture = null;
            RenderTexture.ReleaseTemporary(rt);
            return tex;
        }

        private static void Settle(Stage st, bool ads)
        {
            st.Stance.Aiming = ads;
            st.Stance.AdsT = ads ? 1.0 : 0.0;
            Step(st, 140); // súng lên xong, ngắm xong, đứng yên
        }

        // ---------------------------------------------------------------- một phát

        private static Texture2D[] Single(string weaponId, bool ads, StringBuilder sb)
        {
            string sight = ads && weaponId == "akm" ? "reddot" : "";
            var frames = new Texture2D[4];

            // Lượt 1: đo vết. Lượt 2: dựng lại y hệt (cùng hạt ngẫu nhiên) và chụp ở đỉnh, +100, +200 ms.
            var trace = new List<float>();
            float peakPx = 0f, back = 0f, rise = 0f, roll = 0f, act = 0f, jolt = 0f, sightShift = 0f, frame = 1f;
            int peakStep = 0;
            UnityEngine.Random.InitState(7);
            using (Stage st = Build(weaponId, sight))
            {
                Settle(st, ads);
                Vector2 basePx = Px(st, st.Muzzle.position);
                Vector2 baseRet = st.Reticle != null ? Px(st, st.Reticle.position) : Vector2.zero;
                if (st.Reticle != null)
                {
                    // Bề rộng khung kính chấm đỏ (≈ 30 mm) trên màn hình.
                    frame = (Px(st, st.Reticle.position + st.GunG.right * 0.015f) - Px(st, st.Reticle.position - st.GunG.right * 0.015f)).magnitude;
                }

                Fire(st);
                RecoilViewSim sim = st.Vm.RecoilSim;
                for (int i = 1; i <= 80; i++)
                {
                    Step(st, 1);
                    float d = (Px(st, st.Muzzle.position) - basePx).magnitude;
                    trace.Add(d);
                    if (d > peakPx)
                    {
                        peakPx = d;
                        peakStep = i;
                    }

                    back = Mathf.Max(back, sim.BackMeters);
                    rise = Mathf.Max(rise, sim.RiseDeg);
                    roll = Mathf.Max(roll, Mathf.Abs(sim.RollDeg));
                    jolt = Mathf.Max(jolt, st.Jolt.PitchDeg);
                    if (st.Action != null) act = Mathf.Max(act, st.ActionBase.z - st.Action.localPosition.z);
                    if (st.Reticle != null) sightShift = Mathf.Max(sightShift, (Px(st, st.Reticle.position) - baseRet).magnitude);
                }
            }

            UnityEngine.Random.InitState(7);
            using (Stage st = Build(weaponId, sight))
            {
                Settle(st, ads);
                frames[0] = Capture(st.Cam);
                Fire(st);
                Step(st, peakStep);
                frames[1] = Capture(st.Cam);
                Step(st, 20 - peakStep);
                frames[2] = Capture(st.Cam);
                Step(st, 20);
                frames[3] = Capture(st.Cam);
            }

            // Cùng phát bắn nhưng không có cú ngóc camera: tách phần súng giật khỏi phần camera.
            float noJoltPx = 0f;
            UnityEngine.Random.InitState(7);
            using (Stage st = Build(weaponId, sight))
            {
                st.UseJolt = false;
                Settle(st, ads);
                Vector2 b0 = Px(st, st.Muzzle.position);
                Fire(st);
                for (int i = 1; i <= 80; i++)
                {
                    Step(st, 1);
                    noJoltPx = Mathf.Max(noJoltPx, (Px(st, st.Muzzle.position) - b0).magnitude);
                }
            }

            float at100 = trace[19], at150 = trace[29];
            string tag = $"{weaponId}/{(ads ? "ngắm" : "hông")}";
            string sightTxt = sight.Length > 0 ? $"{sightShift:F0}px / {frame:F0}px = {sightShift / Mathf.Max(1f, frame):P0}" : "-";
            sb.AppendLine($"{tag,-16} | {peakPx,5:F1} @{peakStep * 5,3} | {noJoltPx,5:F1}           | {at100,5:F1} ({at100 / Mathf.Max(1e-3f, peakPx),4:P0}) | {at150,5:F1} ({at150 / Mathf.Max(1e-3f, peakPx),4:P0}) | {back * 1000f,5:F1} | {rise,5:F2} | {roll,5:F2} | {act * 1000f,5:F1} | {jolt,5:F2} | {sightTxt}");
            return frames;
        }

        // ---------------------------------------------------------------- liên thanh

        private static void Burst(string weaponId, float interval, int shots, StringBuilder sb)
        {
            UnityEngine.Random.InitState(5);
            using (Stage st = Build(weaponId, ""))
            {
                Settle(st, false);
                Vector2 basePx = Px(st, st.Muzzle.position);
                RecoilViewSim sim = st.Vm.RecoilSim;
                int every = Mathf.RoundToInt(interval / StepSec);
                var px = new List<float>();
                var bk = new List<float>();
                for (int i = 0; i < shots * every; i++)
                {
                    if (i % every == 0) Fire(st);
                    Step(st, 1);
                    px.Add((Px(st, st.Muzzle.position) - basePx).magnitude);
                    bk.Add(sim.BackMeters);
                }

                // Chu kỳ cuối (ổn định): đỉnh và đáy trong từng chu kỳ của nửa sau loạt.
                float oscPx = 1f, oscBk = 1f, pkPx = 0f, pkBk = 0f;
                for (int s = shots / 2; s < shots; s++)
                {
                    float hiP = 0f, loP = 1e9f, hiB = -1f, loB = 1e9f;
                    for (int j = s * every; j < (s + 1) * every; j++)
                    {
                        hiP = Mathf.Max(hiP, px[j]);
                        loP = Mathf.Min(loP, px[j]);
                        hiB = Mathf.Max(hiB, bk[j]);
                        loB = Mathf.Min(loB, bk[j]);
                    }

                    oscPx = Mathf.Min(oscPx, (hiP - loP) / Mathf.Max(1e-3f, hiP));
                    oscBk = Mathf.Min(oscBk, (hiB - loB) / Mathf.Max(1e-6f, hiB));
                    pkPx = Mathf.Max(pkPx, hiP);
                    pkBk = Mathf.Max(pkBk, hiB);
                }

                sb.AppendLine($"liên thanh {weaponId} {1f / interval:F0} phát/s × {shots}: đỉnh px {pkPx:F1}, dao động px giữa hai phát ≥ {oscPx:P0} đỉnh; lùi đỉnh {pkBk * 1000f:F1} mm, dao động lùi ≥ {oscBk:P0}");
            }
        }
    
        // ---------------------------------------------------------------- góc 3

        /// <summary>Lính (Soldier.prefab, AKM) nhìn ngang ở 4 m: trước bắn, đỉnh ngả thân (~45 ms), +100 ms, +200 ms → recoilvis_soldier.png.</summary>
        public static void Soldier()
        {
            var created = new List<Object>();
            var sb = new StringBuilder();
            try
            {
                var sunGo = new GameObject("RecoilVis_Sun");
                created.Add(sunGo);
                var sun = sunGo.AddComponent<Light>();
                sun.type = LightType.Directional;
                sun.intensity = 1.2f;
                sunGo.transform.rotation = Quaternion.Euler(40f, 60f, 0f);
                RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
                RenderSettings.ambientLight = new Color(0.55f, 0.58f, 0.62f);

                var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Soldier.prefab");
                var go = (GameObject)Object.Instantiate(prefab, Vector3.zero, Quaternion.identity);
                go.name = "Bot_s1_Shot";
                created.Add(go);
                var anim = go.GetComponent<SoldierAnimator>();
                var rig = go.GetComponent<SoldierRig>();
                anim.EnsureInitialized();
                anim.SetGroundProbeSettings(0, false);
                var motion = new RemoteSoldierMotion { Weapon = "akm", Sight = "", Atts = "", Reload = -1f, Hp = 100f, Speed = 0f, Team = "", Act = "", Firing = 0 };
                anim.ApplyMotion(in motion);
                var kick = go.AddComponent<SoldierRecoilKick>();
                double now = 1.0;
                void Frame()
                {
                    now += 1.0 / 120.0;
                    anim.Step(1f / 120f, now);
                    kick.Apply(1f / 120f);
                }

                for (int i = 0; i < 60; i++) Frame();

                var camGo = new GameObject("RecoilVis_SoldierCam");
                created.Add(camGo);
                var cam = camGo.AddComponent<Camera>();
                cam.fieldOfView = 30f;
                cam.aspect = 16f / 9f;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.55f, 0.7f, 0.9f);
                // Nhìn từ bên phải lính.
                Vector3 target = go.transform.position + Vector3.up * 1.25f + go.transform.forward * 0.25f;
                camGo.transform.position = target + go.transform.right * 4f;
                camGo.transform.LookAt(target);

                var frames = new Texture2D[4];
                frames[0] = Capture(cam);
                Vector3 head0 = rig.Head.position;
                // Phát bắn: SoldierAnimator nhận Firing tăng (cú lùi súng sẵn có) + SoldierRecoilKick ngả thân.
                motion.Firing = 1;
                anim.ApplyMotion(in motion);
                kick.Kick("akm", 0.7f);
                float peakHead = 0f;
                for (int i = 0; i < 5; i++)
                {
                    Frame();
                    peakHead = Mathf.Max(peakHead, Vector3.Distance(head0, rig.Head.position));
                }

                frames[1] = Capture(cam);
                sb.AppendLine($"góc 3 AKM: ngả thân {kick.PitchDeg:F2}° ở ~42 ms, đầu dịch {peakHead * 100f:F1} cm");
                for (int i = 0; i < 7; i++) Frame();
                frames[2] = Capture(cam);
                sb.AppendLine($"  +100 ms: ngả {kick.PitchDeg:F2}°");
                for (int i = 0; i < 12; i++) Frame();
                frames[3] = Capture(cam);
                sb.AppendLine($"  +200 ms: ngả {kick.PitchDeg:F2}°");

                var sheet = new Texture2D(FrameW * 2, FrameH * 2, TextureFormat.RGB24, false);
                for (int i = 0; i < 4; i++)
                {
                    sheet.SetPixels((i % 2) * FrameW, (1 - i / 2) * FrameH, FrameW, FrameH, frames[i].GetPixels());
                    Object.DestroyImmediate(frames[i]);
                }

                sheet.Apply();
                File.WriteAllBytes(Path.Combine(FeelShots.ShotDir(), "recoilvis_soldier.png"), sheet.EncodeToPNG());
                Object.DestroyImmediate(sheet);
            }
            catch (Exception e)
            {
                sb.AppendLine("góc 3: lỗi " + e.Message);
            }
            finally
            {
                for (int i = created.Count - 1; i >= 0; i--)
                {
                    if (created[i] != null) Object.DestroyImmediate(created[i]);
                }
            }

            File.WriteAllText(Path.Combine(FeelShots.ShotDir(), "recoilvis_soldier.txt"), sb.ToString());
            Debug.Log("[RecoilVisShots] " + sb);
        }
    }
}
