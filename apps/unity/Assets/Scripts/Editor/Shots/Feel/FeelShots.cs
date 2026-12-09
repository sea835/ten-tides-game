using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using TenTides.Core.Fire;
using TenTides.Core.Weapons;
using TenTides.Settings;
using TenTides.Weapons;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace TenTides.EditorTools.Shots
{
    /// <summary>
    /// Ảnh kiểm gun-feel (Edit mode, camera tạm, render vào RenderTexture rồi ghi PNG; không vào Play mode):
    ///  - Post: vignette máu/mất màu (HP 100/50/20), chromatic khi trúng, choáng, motion blur khi ngoặt nhanh;
    ///  - Dof: súng mờ khi ngắm, kèm ảnh chẩn đoán lấy nét;
    ///  - Barrel: nòng nóng sau 15 viên M249 (khí nóng, khói) và 50 viên (nòng đỏ), đo chênh thời gian khung.
    /// Chạy: unity_exec.sh &lt;worktree&gt; TenTides.EditorTools.Shots.FeelShots.All (TT_SHOT_DIR = thư mục ảnh).
    /// </summary>
    public static class FeelShots
    {
        private const int W = 1280;
        private const int H = 720;
        private const float Dt = 1f / 60f;

        private static float _now = 100f;
        private static readonly StringBuilder Log = new StringBuilder();

        public static void All()
        {
            Post();
            Dof();
            Barrel();
        }

        public static string ShotDir()
        {
            string dir = Environment.GetEnvironmentVariable("TT_SHOT_DIR");
            if (string.IsNullOrEmpty(dir)) dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../Temp/FeelShots"));
            Directory.CreateDirectory(dir);
            return dir;
        }

        // ---------------------------------------------------------------- sân khấu

        private sealed class Stage : IDisposable
        {
            public readonly List<Object> Created = new List<Object>();
            public Camera Cam;
            public FeelPostFx Fx;

            public void Dispose()
            {
                Fx?.ReleaseResources();
                for (int i = Created.Count - 1; i >= 0; i--)
                {
                    if (Created[i] != null) Object.DestroyImmediate(Created[i]);
                }

                Created.Clear();
                FeelBus.Reset();
            }
        }

        private static Stage BuildStage()
        {
            var st = new Stage();
            FeelBus.Reset();

            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.55f, 0.58f, 0.62f);
            RenderSettings.fog = false;

            var sunGo = new GameObject("FeelShot_Sun");
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.25f;
            sun.shadows = LightShadows.Soft;
            sunGo.transform.rotation = Quaternion.Euler(48f, -28f, 0f);
            st.Created.Add(sunGo);

            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            var checker = new Texture2D(64, 64, TextureFormat.RGB24, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Repeat };
            for (int y = 0; y < 64; y++)
            {
                for (int x = 0; x < 64; x++)
                {
                    bool a = ((x / 8) + (y / 8)) % 2 == 0;
                    checker.SetPixel(x, y, a ? new Color(0.46f, 0.42f, 0.33f) : new Color(0.36f, 0.33f, 0.26f));
                }
            }

            checker.Apply();
            st.Created.Add(checker);

            var gm = new Material(lit);
            gm.SetTexture("_BaseMap", checker);
            gm.SetTextureScale("_BaseMap", new Vector2(60f, 60f));
            gm.SetFloat("_Smoothness", 0.05f);
            st.Created.Add(gm);

            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "FeelShot_Ground";
            ground.transform.localScale = new Vector3(60f, 1f, 60f);
            ground.GetComponent<Renderer>().sharedMaterial = gm;
            st.Created.Add(ground);

            // Cột và hộp ở nhiều khoảng cách để thấy độ mờ theo khoảng cách.
            (float x, float z, float w, float h, Color c)[] props =
            {
                (-1.6f, 3.2f, 0.8f, 1.2f, new Color(0.75f, 0.2f, 0.18f)),
                (2.2f, 5.5f, 1.0f, 2.2f, new Color(0.2f, 0.45f, 0.75f)),
                (-4.5f, 9f, 1.4f, 3.2f, new Color(0.85f, 0.75f, 0.2f)),
                (5f, 14f, 1.8f, 4f, new Color(0.25f, 0.65f, 0.3f)),
                (-9f, 24f, 2.5f, 5f, new Color(0.7f, 0.3f, 0.6f)),
                (12f, 40f, 3f, 7f, new Color(0.9f, 0.5f, 0.15f)),
                (-16f, 70f, 5f, 10f, new Color(0.3f, 0.7f, 0.7f)),
                (0f, 120f, 8f, 16f, new Color(0.8f, 0.8f, 0.85f)),
            };
            foreach (var p in props)
            {
                var m = new Material(lit);
                m.SetColor("_BaseColor", p.c);
                m.SetFloat("_Smoothness", 0.25f);
                st.Created.Add(m);
                var c = GameObject.CreatePrimitive(PrimitiveType.Cube);
                c.name = "FeelShot_Prop";
                c.transform.position = new Vector3(p.x, p.h * 0.5f, p.z);
                c.transform.localScale = new Vector3(p.w, p.h, p.w);
                c.GetComponent<Renderer>().sharedMaterial = m;
                st.Created.Add(c);
            }

            var camGo = new GameObject("FeelShot_Cam");
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 70f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 600f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.55f, 0.7f, 0.9f);
            camGo.transform.SetPositionAndRotation(new Vector3(0f, 1.6f, 0f), Quaternion.identity);
            UniversalAdditionalCameraData data = cam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.volumeLayerMask = 1;
            st.Created.Add(camGo);
            st.Cam = cam;

            var fxGo = new GameObject("FeelShot_PostFx") { hideFlags = HideFlags.DontSave };
            st.Fx = fxGo.AddComponent<FeelPostFx>();
            st.Created.Add(fxGo);
            return st;
        }

        private static void Pump(Stage st, in GameSettingsData s, int frames, float dt = Dt)
        {
            for (int i = 0; i < frames; i++)
            {
                _now += dt;
                FeelBus.PlayerStamp = _now;
                FeelBus.WeaponStamp = _now;
                st.Fx.Step(dt, _now, in s, st.Cam);
            }
        }

        private static void Save(Camera cam, string file, int renders = 2)
        {
            var rt = RenderTexture.GetTemporary(W, H, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            cam.targetTexture = rt;
            for (int i = 0; i < renders; i++) cam.Render();
            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            cam.targetTexture = null;
            RenderTexture.ReleaseTemporary(rt);
            File.WriteAllBytes(Path.Combine(ShotDir(), file), tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            Debug.Log("[FeelShots] " + file);
        }

        private static double TimeRender(Camera cam, int frames)
        {
            var rt = RenderTexture.GetTemporary(W, H, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt;
            for (int i = 0; i < 8; i++) cam.Render();
            UnityEngine.Rendering.AsyncGPUReadback.Request(rt).WaitForCompletion();
            var sw = Stopwatch.StartNew();
            for (int i = 0; i < frames; i++)
            {
                cam.Render();
                UnityEngine.Rendering.AsyncGPUReadback.Request(rt).WaitForCompletion();
            }

            sw.Stop();
            cam.targetTexture = null;
            RenderTexture.ReleaseTemporary(rt);
            return sw.Elapsed.TotalMilliseconds / frames;
        }

        private static void Note(string line)
        {
            Log.AppendLine(line);
            Debug.Log("[FeelShots] " + line);
        }

        private static void Flush(string file)
        {
            File.WriteAllText(Path.Combine(ShotDir(), file), Log.ToString());
            Log.Clear();
        }

        // ---------------------------------------------------------------- hậu kỳ phản hồi

        public static void Post()
        {
            using (Stage st = BuildStage())
            {
                GameSettingsData s = GameSettingsData.CreateDefault();
                FeelBus.OnFoot = true;
                FeelBus.Alive = true;
                FeelBus.MaxHp = 100f;

                FeelBus.Hp = 100f;
                Pump(st, in s, 40);
                Note($"HP 100: volume bật = {st.Fx.ActiveVolumeCount} (phải 0: không tốn GPU)");
                Save(st.Cam, "post_00_hp100.png");

                FeelBus.Hp = 50f;
                Pump(st, in s, 60);
                Note($"HP 50: hurt={st.Fx.Current.Hurt:F2}");
                Save(st.Cam, "post_01_hp50.png");

                FeelBus.Hp = 20f;
                Pump(st, in s, 60);
                Note($"HP 20: hurt={st.Fx.Current.Hurt:F2} chromatic={st.Fx.Current.Chromatic:F2}");
                Save(st.Cam, "post_02_hp20.png");

                FeelBus.Hp = 100f;
                Pump(st, in s, 80);
                FeelBus.NotifyPulse(1f);
                Pump(st, in s, 1);
                Note($"Trúng đạn: chromatic={st.Fx.Current.Chromatic:F2} hurt={st.Fx.Current.Hurt:F2}");
                Save(st.Cam, "post_03_hit_chromatic.png");

                Pump(st, in s, 90);
                FeelBus.Stun01 = 1f;
                Pump(st, in s, 30);
                Note($"Choáng: chromatic={st.Fx.Current.Chromatic:F2}");
                Save(st.Cam, "post_04_stun.png");
                FeelBus.Stun01 = 0f;
                Pump(st, in s, 60);
                Note($"Hết choáng: volume bật = {st.Fx.ActiveVolumeCount}");

                // Motion blur: ngoặt 360°/s. Cần ít nhất hai lần vẽ liên tiếp với camera đã xoay để URP có ma trận khung trước.
                Transform ct = st.Cam.transform;
                for (int i = 0; i < 40; i++)
                {
                    ct.Rotate(0f, 6f, 0f, Space.World);
                    Pump(st, in s, 1);
                }

                Note($"Ngoặt nhanh: motionBlur={st.Fx.Current.MotionBlur:F2}");
                st.Cam.Render();
                ct.Rotate(0f, 6f, 0f, Space.World);
                Pump(st, in s, 1);
                Save(st.Cam, "post_05_motion_blur_on.png", renders: 1);

                GameSettingsData off = s;
                off.feelMotionBlur = false;
                for (int i = 0; i < 40; i++)
                {
                    ct.Rotate(0f, 6f, 0f, Space.World);
                    Pump(st, in off, 1);
                }

                st.Cam.Render();
                ct.Rotate(0f, 6f, 0f, Space.World);
                Pump(st, in off, 1);
                Save(st.Cam, "post_06_motion_blur_off.png", renders: 1);
                Note($"Tắt motion blur: volume bật = {st.Fx.ActiveVolumeCount}");

                // Ảnh toàn tắt mọi hiệu ứng khi máu thấp: công tắc tắt thì không có Volume.
                GameSettingsData none = s;
                none.feelHurt = false;
                none.feelChromatic = false;
                none.feelMotionBlur = false;
                none.feelDof = false;
                FeelBus.Hp = 10f;
                FeelBus.NotifyPulse(1f);
                Pump(st, in none, 30);
                Note($"HP 10 nhưng công tắc tắt hết: volume bật = {st.Fx.ActiveVolumeCount}");
            }

            Flush("post_log.txt");
        }

        // ---------------------------------------------------------------- DOF khi ngắm

        private sealed class GunRig
        {
            public WeaponViewModel Vm;
            public WeaponDef Def;
            public FireState Fs = new FireState();
            public FireStance Stance = new FireStance { FirstPerson = true };
            public double NowMs = 5000.0;
        }

        private static GunRig BuildGun(Stage st, string weaponId, string sight)
        {
            var db = AssetDatabase.LoadAssetAtPath<WeaponDatabase>("Assets/Prefabs/Weapons/WeaponDatabase.asset");
            var vmGo = new GameObject("FeelShot_VM");
            st.Created.Add(vmGo);
            var rig = new GunRig { Vm = vmGo.AddComponent<WeaponViewModel>() };
            rig.Vm.Initialize(db, db.Tables, st.Cam);
            rig.Def = db.Tables.Catalog.Weapons[weaponId];
            rig.Stance.Zoom = 1.0;
            rig.Stance.Scoped = false;
            rig.Fs.Gun.Weapon = weaponId;
            return rig;
        }

        private static void UpdateGun(GunRig g, string sight, int frames, bool aiming, int mag = 30)
        {
            g.Stance.Aiming = aiming;
            g.Stance.AdsT = aiming ? 1.0 : 0.0;
            for (int i = 0; i < frames; i++)
            {
                g.NowMs += Dt * 1000.0;
                g.Vm.UpdateViewModel(g.NowMs, Dt, true, true, g.Def, sight, "", mag, g.Fs, g.Stance, Vector3.zero, 0f, 0f, 0.0, 0.0, 0f, false);
            }
        }

        public static void Dof()
        {
            using (Stage st = BuildStage())
            {
                GameSettingsData s = GameSettingsData.CreateDefault();
                GunRig g = BuildGun(st, "m416", "reddot");
                FeelBus.OnFoot = true;
                FeelBus.GunVisible = true;
                FeelBus.Alive = true;
                FeelBus.Hp = 100f;
                FeelBus.MaxHp = 100f;

                // Ngắm, DOF tắt.
                GameSettingsData off = s;
                off.feelDof = false;
                UpdateGun(g, "reddot", 40, aiming: true);
                FeelBus.AdsT = 1f;
                Pump(st, in off, 30);
                Save(st.Cam, "dof_00_ads_off.png");

                // Ngắm, DOF mặc định.
                Pump(st, in s, 40);
                bool okFocus = FeelPostFx.TryGetDofFocus(st.Cam, out float focus);
                Note($"Có lấy nét theo chồng camera: {okFocus}, focus={focus:F2} m, DOF mức={st.Fx.Current.Dof:F2}, khẩu độ f/{st.Fx.DofComponent.aperture.value:F1}");
                Save(st.Cam, "dof_01_ads_on.png");

                GameSettingsData strong = s;
                strong.feelDofAmount = 1.5f;
                Pump(st, in strong, 40);
                Note($"Cường độ 150%: khẩu độ f/{st.Fx.DofComponent.aperture.value:F1}");
                Save(st.Cam, "dof_02_ads_amount150.png");

                // Chẩn đoán: lấy nét 10 m thay vì mặt phẳng xa của camera súng, để biết bản đồ độ sâu của camera cuối có chứa thế giới hay không.
                Pump(st, in s, 20);
                st.Fx.DofComponent.focusDistance.value = 10f;
                Save(st.Cam, "dof_03_diag_focus10m.png");
                st.Fx.DofComponent.focusDistance.value = 600f;
                Save(st.Cam, "dof_04_diag_focus600m.png");

                // Hông (không ngắm): DOF không chạy.
                UpdateGun(g, "reddot", 40, aiming: false);
                FeelBus.AdsT = 0f;
                Pump(st, in s, 40);
                Note($"Bắn hông: DOF mức={st.Fx.Current.Dof:F2}, volume bật = {st.Fx.ActiveVolumeCount}");
                Save(st.Cam, "dof_05_hip.png");

                // Đo chênh thời gian khung khi DOF chạy so với tắt (Editor batch, có độ nhiễu).
                UpdateGun(g, "reddot", 20, aiming: true);
                FeelBus.AdsT = 1f;
                Pump(st, in off, 20);
                double msOff = TimeRender(st.Cam, 120);
                Pump(st, in s, 40);
                double msOn = TimeRender(st.Cam, 120);
                Note($"Thời gian khung: DOF tắt {msOff:F2} ms, DOF bật {msOn:F2} ms (chênh {msOn - msOff:F2} ms ở {W}x{H}, Editor batch)");
            }

            Flush("dof_log.txt");
        }

        // ---------------------------------------------------------------- nòng nóng

        public static void Barrel()
        {
            BarrelRun("m416", 15, "barrel_m416_15");
            BarrelRun("m249", 15, "barrel_m249_15");
            BarrelRun("m249", 50, "barrel_m249_50");
            Flush("barrel_log.txt");
        }

        private static void BarrelRun(string weaponId, int rounds, string tag)
        {
            using (Stage st = BuildStage())
            {
                GameSettingsData s = GameSettingsData.CreateDefault();
                // Camera nhìn từ hơi cao và nghiêng xuống chút để thấy cả nòng và phía sau.
                st.Cam.transform.SetPositionAndRotation(new Vector3(0f, 1.6f, 0f), Quaternion.Euler(4f, 0f, 0f));
                GunRig g = BuildGun(st, weaponId, "");
                UpdateGun(g, "", 40, aiming: false);

                var fxGo = new GameObject("FeelShot_Barrel") { hideFlags = HideFlags.DontSave };
                st.Created.Add(fxGo);
                BarrelHeatFx bfx = fxGo.AddComponent<BarrelHeatFx>();

                double t = 10.0;
                double interval = 60.0 / g.Def.Rpm;
                int fired = 0;
                double nextShot = t;
                double endBurst = t + interval * rounds;
                bool shotA = false, shotB = false, shotC = false;
                int safety = 0;
                while (t < endBurst + 3.2 && safety++ < 2000)
                {
                    if (t >= nextShot && fired < rounds)
                    {
                        bfx.Shot(t, 1, false);
                        g.Fs.Recoil.Fired++;
                        fired++;
                        nextShot += interval;
                    }

                    g.NowMs = t * 1000.0;
                    g.Vm.UpdateViewModel(g.NowMs, Dt, true, true, g.Def, "", "", 30, g.Fs, g.Stance, Vector3.zero, 0f, 0f, 0.0, 0.0, 0f, false);
                    var mi = MuzzleInfo.From(g.Vm);
                    bfx.Tick(Dt, t, g.Vm.ViewCamera, in mi, true, in s, 0f);
                    t += Dt;

                    if (!shotA && fired >= rounds && t >= endBurst + 0.05)
                    {
                        shotA = true;
                        Note($"{tag}: cuối loạt shimmer={bfx.Sim.ShimmerLevel:F2} glow={bfx.Sim.GlowLevel:F2} khói={bfx.Sim.LiveCount} streak={bfx.Sim.Heat.Streak}");
                        Save(st.Cam, tag + "_a_end.png");
                    }

                    if (!shotB && t >= endBurst + 0.7)
                    {
                        shotB = true;
                        Note($"{tag}: +0,7 s shimmer={bfx.Sim.ShimmerLevel:F2} glow={bfx.Sim.GlowLevel:F2} khói={bfx.Sim.LiveCount}");
                        Save(st.Cam, tag + "_b_700ms.png");
                    }

                    if (!shotC && t >= endBurst + 1.6)
                    {
                        shotC = true;
                        Note($"{tag}: +1,6 s shimmer={bfx.Sim.ShimmerLevel:F2} glow={bfx.Sim.GlowLevel:F2} khói={bfx.Sim.LiveCount}");
                        Save(st.Cam, tag + "_c_1600ms.png");
                    }
                }

                // Đo chi phí: cùng cảnh, nòng nóng đang bốc (bắn lại một loạt) so với tắt công tắc.
                if (tag == "barrel_m249_50")
                {
                    for (int i = 0; i < 40; i++)
                    {
                        bfx.Shot(t, 1, false);
                        for (int k = 0; k < 5; k++)
                        {
                            t += Dt;
                            g.NowMs = t * 1000.0;
                            g.Vm.UpdateViewModel(g.NowMs, Dt, true, true, g.Def, "", "", 30, g.Fs, g.Stance, Vector3.zero, 0f, 0f, 0.0, 0.0, 0f, false);
                            var mi2 = MuzzleInfo.From(g.Vm);
                            bfx.Tick(Dt, t, g.Vm.ViewCamera, in mi2, true, in s, 0f);
                        }
                    }

                    double msOn = TimeRender(st.Cam, 120);
                    Note($"Nòng đang nóng: renderer bật={bfx.AnyRendererEnabled} (khí nóng {bfx.ShimmerVisible}, khói {bfx.SmokeVisible}, đỏ {bfx.GlowVisible}), {msOn:F2} ms/khung");
                    GameSettingsData off = s;
                    off.feelBarrelHeat = false;
                    var mi3 = MuzzleInfo.From(g.Vm);
                    bfx.Tick(Dt, t + Dt, g.Vm.ViewCamera, in mi3, true, in off, 0f);
                    double msOff = TimeRender(st.Cam, 120);
                    Note($"Tắt công tắc: renderer bật={bfx.AnyRendererEnabled}, {msOff:F2} ms/khung; chênh {msOn - msOff:F2} ms (Editor batch, có độ nhiễu)");
                }

                bfx.ReleaseResources();
            }
        }
    }
}
