using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using TenTides.AirView;
using TenTides.Core.Fire;
using TenTides.Core.Protocol;
using TenTides.Core.Weapons;
using TenTides.DestructionView;
using TenTides.GadgetsView;
using TenTides.Net.Schema;
using TenTides.VehiclesView;
using TenTides.WreckSmoke;
using TenTides.Weapons;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace TenTides.EditorTools.Shots
{
    /// <summary>
    /// Ảnh kiểm VIS-FX-COMBAT (wave L): lửa đầu nòng AR/shotgun/sniper ở góc 1 (viewmodel thật) và góc 3, vỏ đạn, tracer, nổ lựu đạn
    /// t = 0,05/0,2/1/4 s, nổ đạn pháo, cháy xác xe, bom khói — ban ngày và ban đêm. Edit mode, camera tạm, thời gian giả lập bằng
    /// ParticleSystem.Simulate + Step của từng pool (như trong trận). Mỗi cảnh ghi một tờ ghép 2×2 (1920×1080).
    /// Đi đúng đường gọi của trận: WeaponFxPool.SpawnMuzzleFx/SpawnTracer/SpawnCasing như WeaponController.SpawnShotEffects,
    /// BoomMessage vào đủ bốn pool đang nghe OnBoomReceived (VehicleFxPool, AirFxPool, GadgetFxPool, DestructionWorld).
    /// Chạy: unity_exec.sh &lt;worktree&gt; TenTides.EditorTools.Shots.FxCombatShots.All (TT_SHOT_DIR, TT_SHOT_TAG = before|after).
    /// </summary>
    public static class FxCombatShots
    {
        private const int W = 960;
        private const int H = 540;
        private const float Dt = 1f / 120f;
        private const BindingFlags Bf = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

        private static readonly StringBuilder Log = new StringBuilder();

        public static string ShotDir()
        {
            string dir = Environment.GetEnvironmentVariable("TT_SHOT_DIR");
            if (string.IsNullOrEmpty(dir))
            {
                dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "tt-work/orch/wave-l/vis-fx-combat/shots");
            }

            Directory.CreateDirectory(dir);
            return dir;
        }

        private static string Tag()
        {
            string t = Environment.GetEnvironmentVariable("TT_SHOT_TAG");
            return string.IsNullOrEmpty(t) ? "after" : t;
        }

        /// <summary>TT_SHOT_ONLY = danh sách khoá (macro,fp,tp,casing,tracer,boom,wreck,smoke) để chụp một phần; trống = tất cả.</summary>
        private static bool Want(string key)
        {
            string only = Environment.GetEnvironmentVariable("TT_SHOT_ONLY");
            return string.IsNullOrEmpty(only) || only.Contains(key);
        }

        public static void All()
        {
            bool async = ShaderUtil.allowAsyncCompilation;
            ShaderUtil.allowAsyncCompilation = false;
            Log.Clear();
            try
            {
                if (Want("macro")) MuzzleMacro();
                if (Want("fp"))
                {
                    foreach (bool night in new[] { false, true })
                    {
                        MuzzleFp("akm", night);
                        MuzzleFp("s1897", night);
                        MuzzleFp("awm", night);
                    }
                }

                if (Want("tp"))
                {
                    MuzzleTp("akm");
                    MuzzleTp("s1897");
                    MuzzleTp("awm");
                }

                if (Want("casing"))
                {
                    Casings("akm");
                    Casings("m416");
                    Casings("s1897");
                }

                if (Want("tracer")) Tracers();
                if (Want("boom"))
                {
                    Boom(BoomMessage.KindValues.Frag, false);
                    Boom(BoomMessage.KindValues.Frag, true);
                    Boom(BoomMessage.KindValues.Shell, false);
                    Boom(BoomMessage.KindValues.Shell, true);
                }

                if (Want("wreck"))
                {
                    Wreck(false);
                    Wreck(true);
                }

                if (Want("smoke")) SmokeGrenade();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
            finally
            {
                ShaderUtil.allowAsyncCompilation = async;
                File.WriteAllText(Path.Combine(ShotDir(), $"fxcombat_{Tag()}_log.txt"), Log.ToString());
                Debug.Log("[FxCombatShots]\n" + Log);
            }
        }

        // ================================================================ sân khấu chung

        private sealed class Stage : IDisposable
        {
            public readonly List<Object> Created = new List<Object>();
            public float Now = 100f;
            public readonly List<Action<float, float>> Steppers = new List<Action<float, float>>();

            public T Add<T>(T o) where T : Object
            {
                Created.Add(o);
                return o;
            }

            /// <summary>Tua thời gian: gọi Step của các pool rồi Simulate mọi hệ hạt trong cảnh.</summary>
            public void Advance(float seconds)
            {
                int n = Mathf.Max(1, Mathf.RoundToInt(seconds / Dt));
                for (int i = 0; i < n; i++)
                {
                    Now += Dt;
                    for (int s = 0; s < Steppers.Count; s++) Steppers[s](Now, Dt);
                    CombatFx cfx = Object.FindFirstObjectByType<CombatFx>();
                    if (cfx != null) cfx.Step(Dt);
                    foreach (ParticleSystem ps in Object.FindObjectsByType<ParticleSystem>(FindObjectsSortMode.None))
                    {
                        ps.Simulate(Dt, false, false, false);
                    }
                }
            }

            public void Dispose()
            {
                for (int i = Created.Count - 1; i >= 0; i--)
                {
                    if (Created[i] != null) Object.DestroyImmediate(Created[i]);
                }

                Created.Clear();
            }
        }

        private static Stage NewStage(bool night, float groundSize = 160f)
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var st = new Stage();
            RenderSettings.fog = false;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            if (night)
            {
                RenderSettings.ambientSkyColor = new Color(0.035f, 0.045f, 0.07f);
                RenderSettings.ambientEquatorColor = new Color(0.025f, 0.03f, 0.04f);
                RenderSettings.ambientGroundColor = new Color(0.015f, 0.015f, 0.018f);
            }
            else
            {
                RenderSettings.ambientSkyColor = new Color(0.55f, 0.62f, 0.72f);
                RenderSettings.ambientEquatorColor = new Color(0.45f, 0.45f, 0.42f);
                RenderSettings.ambientGroundColor = new Color(0.25f, 0.22f, 0.2f);
            }

            DynamicGI.UpdateEnvironment();

            var sunGo = st.Add(new GameObject("FxShot_Sun"));
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = night ? 0.12f : 1.3f;
            sun.color = night ? new Color(0.62f, 0.72f, 1f) : new Color(1f, 0.95f, 0.86f);
            sun.shadows = LightShadows.Soft;
            sunGo.transform.rotation = Quaternion.Euler(night ? 30f : 42f, 140f, 0f);

            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            var groundMat = st.Add(new Material(lit));
            groundMat.SetColor("_BaseColor", new Color(0.40f, 0.36f, 0.29f));
            groundMat.SetFloat("_Smoothness", 0.08f);
            var ground = st.Add(GameObject.CreatePrimitive(PrimitiveType.Plane));
            ground.name = "FxShot_Ground";
            ground.transform.localScale = Vector3.one * (groundSize / 10f);
            ground.GetComponent<Renderer>().sharedMaterial = groundMat;

            // Vật mốc: tường + vài khối để thấy cỡ và ánh sáng chớp.
            var wallMat = st.Add(new Material(lit));
            wallMat.SetColor("_BaseColor", new Color(0.62f, 0.60f, 0.56f));
            Color[] cols = { new Color(0.55f, 0.22f, 0.18f), new Color(0.25f, 0.40f, 0.55f), new Color(0.6f, 0.55f, 0.3f) };
            for (int i = 0; i < 3; i++)
            {
                var m = st.Add(new Material(lit));
                m.SetColor("_BaseColor", cols[i]);
                var c = st.Add(GameObject.CreatePrimitive(PrimitiveType.Cube));
                c.transform.position = new Vector3(-6f + i * 6f, 1.5f, 14f + i * 4f);
                c.transform.localScale = new Vector3(2f, 3f, 2f);
                c.GetComponent<Renderer>().sharedMaterial = m;
            }

            var wall = st.Add(GameObject.CreatePrimitive(PrimitiveType.Cube));
            wall.transform.position = new Vector3(0f, 2.5f, 60f);
            wall.transform.localScale = new Vector3(60f, 5f, 1f);
            wall.GetComponent<Renderer>().sharedMaterial = wallMat;

            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>("Assets/Settings/Atmosphere/AtmosphereGrade.asset");
            if (profile != null)
            {
                var volGo = st.Add(new GameObject("FxShot_Volume"));
                var vol = volGo.AddComponent<Volume>();
                vol.isGlobal = true;
                vol.priority = 10f;
                vol.sharedProfile = profile;
            }

            Physics.SyncTransforms();
            return st;
        }

        private static Camera MakeCamera(Stage st, Vector3 pos, Vector3 look, float fov, bool night)
        {
            var go = st.Add(new GameObject("FxShot_Cam"));
            go.tag = "MainCamera";
            var cam = go.AddComponent<Camera>();
            go.transform.position = pos;
            go.transform.LookAt(look);
            cam.fieldOfView = fov;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 600f;
            cam.allowHDR = true;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = night ? new Color(0.015f, 0.02f, 0.035f) : new Color(0.58f, 0.70f, 0.84f);
            var data = go.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = true;
            data.requiresDepthTexture = true;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            return cam;
        }

        private static Color[] Capture(Camera cam)
        {
            var rt = RenderTexture.GetTemporary(W, H, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            cam.targetTexture = rt;
            cam.Render();
            cam.Render();
            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            cam.targetTexture = null;
            RenderTexture.ReleaseTemporary(rt);
            Color[] px = tex.GetPixels();
            Object.DestroyImmediate(tex);
            return px;
        }

        /// <summary>Ghép tối đa 4 khung thành tờ 2×2 rồi ghi PNG.</summary>
        private static void SaveSheet(List<Color[]> frames, string name)
        {
            var sheet = new Texture2D(W * 2, H * 2, TextureFormat.RGB24, false);
            var black = new Color[W * H];
            for (int i = 0; i < 4; i++)
            {
                int ox = (i % 2) * W;
                int oy = (1 - i / 2) * H;
                sheet.SetPixels(ox, oy, W, H, i < frames.Count ? frames[i] : black);
            }

            sheet.Apply();
            string file = $"fxcombat_{Tag()}_{name}.png";
            File.WriteAllBytes(Path.Combine(ShotDir(), file), sheet.EncodeToPNG());
            Object.DestroyImmediate(sheet);
            Log.AppendLine("ảnh " + file);
        }

        private static WeaponDatabase Db() => AssetDatabase.LoadAssetAtPath<WeaponDatabase>("Assets/Prefabs/Weapons/WeaponDatabase.asset");

        private static WeaponFxPool MakeWeaponFx(Stage st, Camera cam)
        {
            // Như cảnh P2_Battle: prefab WeaponFxPool (vật liệu khói/bụi/tia lửa gắn sẵn trong prefab).
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Weapons/WeaponFxPool.prefab");
            var go = st.Add((GameObject)PrefabUtility.InstantiatePrefab(prefab));
            var fx = go.GetComponent<WeaponFxPool>();
            fx.Initialize(Db());
            st.Steppers.Add((now, dt) => fx.Step(now, dt, cam.transform.position, ~0));
            return fx;
        }

        private static int CountLive()
        {
            int n = 0;
            foreach (ParticleSystem ps in Object.FindObjectsByType<ParticleSystem>(FindObjectsSortMode.None)) n += ps.particleCount;
            return n;
        }

        // ================================================================ góc 1: viewmodel thật

        private sealed class Fp
        {
            public WeaponViewModel Vm;
            public WeaponDef Def;
            public readonly FireState Fs = new FireState();
            public readonly FireStance Stance = new FireStance { FirstPerson = true };
        }

        private static Fp MakeFp(Stage st, Camera cam, string weaponId)
        {
            WeaponDatabase db = Db();
            var fp = new Fp();
            var vmGo = st.Add(new GameObject("FxShot_VM"));
            fp.Vm = vmGo.AddComponent<WeaponViewModel>();
            fp.Vm.Initialize(db, db.Tables, cam);
            fp.Def = db.Tables.Catalog.Weapons[weaponId];
            fp.Fs.Gun.Weapon = weaponId;
            st.Steppers.Insert(0, (now, dt) => fp.Vm.UpdateViewModel(now * 1000.0, dt, true, true, fp.Def, "", "", 30, fp.Fs, fp.Stance, Vector3.zero, 0f, 0f, 0.0, 0.0, 0f, false));
            return fp;
        }

        /// <summary>Một phát bắn góc 1 đúng thứ tự WeaponController.SpawnShotEffects: chớp nòng ở muzzle viewmodel, tracer, vỏ đạn.</summary>
        private static long _lastShotGc;

        private static void FireFp(Stage st, Fp fp, WeaponFxPool fx, Camera cam)
        {
            fp.Fs.Recoil.Fired++;
            long g0 = GC.GetAllocatedBytesForCurrentThread();
            fx.SetShotAmmo(fp.Def.Ammo, fp.Def.Class);
            Vector3 muzzle = fp.Vm.HasValidMuzzle ? fp.Vm.WorldMuzzlePos : cam.transform.position + cam.transform.forward * 0.6f;
            Vector3 fwd = cam.transform.forward;
            fx.SpawnMuzzleFx(muzzle, fwd, fp.Def.Class, true, false, st.Now);
            int rays = Math.Max(1, fp.Def.Pellets);
            for (int i = 0; i < rays; i++)
            {
                Vector3 d = (fwd + (rays > 1 ? UnityEngine.Random.insideUnitSphere * 0.035f : Vector3.zero)).normalized;
                fx.SpawnTracer(muzzle, cam.transform.position + d * 120f, (float)fp.Def.Velocity, st.Now, true, fp.Def.Boost);
            }

            if ((fp.Def.Class != "shotgun" || fp.Def.Pump) && fp.Def.Class != "launcher")
            {
                Vector3 ejectPos = fp.Vm.HasValidEject ? fp.Vm.WorldEjectPos : muzzle - fwd * 0.5f;
                Vector3 ejectRight = fp.Vm.HasValidEject ? fp.Vm.WorldEjectRight : cam.transform.right;
                float delay = fp.Def.Pump ? 0.3f : (fp.Def.Class == "sniper" ? 0.55f : 0f);
                float size = (fp.Def.Class == "pistol" || fp.Def.Class == "smg") ? 0.75f : (fp.Def.Class == "sniper" || fp.Def.Pump || fp.Def.Class == "dmr" ? 1.3f : 1f);
                fx.SpawnCasing(ejectPos, ejectRight, fwd, delay, size, st.Now);
            }

            _lastShotGc = GC.GetAllocatedBytesForCurrentThread() - g0;
        }

        private static void MuzzleFp(string weaponId, bool night)
        {
            UnityEngine.Random.InitState(7);
            using (Stage st = NewStage(night))
            {
                Camera cam = MakeCamera(st, new Vector3(0f, 1.6f, 0f), new Vector3(0f, 1.6f, 10f), 70f, night);
                WeaponFxPool fx = MakeWeaponFx(st, cam);
                Fp fp = MakeFp(st, cam, weaponId);
                st.Advance(0.4f);
                var frames = new List<Color[]>();
                FireFp(st, fp, fx, cam);
                st.Advance(Dt); // khung ngay sau phát bắn (≈ 8 ms)
                frames.Add(Capture(cam));
                int live0 = CountLive();
                st.Advance(0.025f);
                frames.Add(Capture(cam));
                st.Advance(0.07f);
                frames.Add(Capture(cam));
                st.Advance(0.25f);
                frames.Add(Capture(cam));
                Log.AppendLine($"muzzle_fp {weaponId} {(night ? "đêm" : "ngày")}: hạt sống sau 8 ms = {live0}, sau 350 ms = {CountLive()}; lõi {fx.LastMuzzleCores} cánh {fx.LastMuzzlePetals} tia {fx.LastMuzzleSparks} khói {fx.LastMuzzleSmoke} layer viewmodel={fx.LastMuzzleOnViewLayer}; GC phát bắn {_lastShotGc} B; khung 8/33/103/353 ms");
                SaveSheet(frames, $"muzzle_fp_{weaponId}_{(night ? "night" : "day")}");
            }
        }

        // ================================================================ góc 3

        private static void MuzzleTp(string weaponId)
        {
            UnityEngine.Random.InitState(9);
            WeaponDef def = Db().Tables.Catalog.Weapons[weaponId];
            var frames = new List<Color[]>();
            foreach (bool night in new[] { false, true })
            {
                using (Stage st = NewStage(night))
                {
                    Vector3 muzzle = new Vector3(0f, 1.45f, 0f);
                    Camera cam = MakeCamera(st, new Vector3(1.6f, 1.75f, -2.6f), muzzle + new Vector3(0f, 0.05f, 0.9f), 50f, night);
                    WeaponFxPool fx = MakeWeaponFx(st, cam);
                    var gunMat = st.Add(new Material(Shader.Find("Universal Render Pipeline/Lit")));
                    gunMat.SetColor("_BaseColor", new Color(0.08f, 0.08f, 0.09f));
                    var gun = st.Add(GameObject.CreatePrimitive(PrimitiveType.Cube));
                    gun.transform.position = muzzle + new Vector3(0f, -0.03f, -0.45f);
                    gun.transform.localScale = new Vector3(0.05f, 0.09f, 0.9f);
                    gun.GetComponent<Renderer>().sharedMaterial = gunMat;
                    st.Advance(0.05f);
                    fx.SpawnMuzzleFx(muzzle, Vector3.forward, def.Class, false, false, st.Now);
                    fx.SpawnTracer(muzzle, muzzle + Vector3.forward * 120f, (float)def.Velocity, st.Now, false, def.Boost);
                    st.Advance(Dt);
                    frames.Add(Capture(cam));
                    st.Advance(0.12f);
                    frames.Add(Capture(cam));
                }
            }

            Log.AppendLine($"muzzle_tp {weaponId}: khung ngày 8 ms / 128 ms, đêm 8 ms / 128 ms");
            SaveSheet(frames, $"muzzle_tp_{weaponId}");
        }

        // ================================================================ cận cảnh lửa nòng (nhìn ngang)

        /// <summary>Cận cảnh nhìn ngang 4 lớp súng (AKM, S1897, AWM, UMP45) ở khung 8 ms: thấy rõ lõi/cánh/nón/phanh nòng.</summary>
        private static void MuzzleMacro()
        {
            UnityEngine.Random.InitState(4);
            var frames = new List<Color[]>();
            foreach (string id in new[] { "akm", "s1897", "awm", "ump45" })
            {
                WeaponDef def = Db().Tables.Catalog.Weapons[id];
                using (Stage st = NewStage(true))
                {
                    Vector3 muzzle = new Vector3(0f, 1.45f, 0f);
                    Camera cam = MakeCamera(st, muzzle + new Vector3(1.3f, 0.25f, 0.25f), muzzle + new Vector3(0f, 0f, 0.25f), 38f, true);
                    WeaponFxPool fx = MakeWeaponFx(st, cam);
                    var gunMat = st.Add(new Material(Shader.Find("Universal Render Pipeline/Lit")));
                    gunMat.SetColor("_BaseColor", new Color(0.08f, 0.08f, 0.09f));
                    var gun = st.Add(GameObject.CreatePrimitive(PrimitiveType.Cube));
                    gun.transform.position = muzzle + new Vector3(0f, -0.02f, -0.4f);
                    gun.transform.localScale = new Vector3(0.04f, 0.07f, 0.8f);
                    gun.GetComponent<Renderer>().sharedMaterial = gunMat;
                    st.Advance(0.05f);
                    fx.SpawnMuzzleFx(muzzle, Vector3.forward, def.Class, false, false, st.Now);
                    st.Advance(Dt);
                    frames.Add(Capture(cam));
                }
            }

            Log.AppendLine("muzzle_macro: akm | s1897 / awm | ump45, nhìn ngang 1,3 m, khung 8 ms, đêm");
            SaveSheet(frames, "muzzle_macro");
        }

        // ================================================================ vỏ đạn

        private static void Casings(string weaponId)
        {
            UnityEngine.Random.InitState(5);
            using (Stage st = NewStage(false))
            {
                Camera cam = MakeCamera(st, new Vector3(0f, 1.6f, 0f), new Vector3(0f, 1.6f, 10f), 70f, false);
                WeaponFxPool fx = MakeWeaponFx(st, cam);
                Fp fp = MakeFp(st, cam, weaponId);
                st.Advance(0.4f);
                var frames = new List<Color[]>();
                float gap = fp.Def.Pump ? 0.9f : 0.1f;
                int shots = fp.Def.Pump ? 2 : 5;
                for (int i = 0; i < shots; i++)
                {
                    FireFp(st, fp, fx, cam);
                    st.Advance(gap);
                }

                st.Advance(fp.Def.Pump ? 0.25f : 0.01f);
                frames.Add(Capture(cam));
                // Cận cảnh nghiêng từ bên phải cửa nhả vỏ: cỡ vỏ so với súng (cùng thời điểm).
                Vector3 port = fp.Vm.HasValidEject ? fp.Vm.WorldEjectPos : cam.transform.position + new Vector3(0.1f, -0.1f, 0.3f);
                Camera side = MakeCamera(st, port + new Vector3(0.75f, 0.12f, 0.15f), port + new Vector3(0.25f, 0.05f, 0.05f), 45f, false);
                side.enabled = false;
                frames.Add(Capture(side));
                st.Advance(0.05f);
                frames.Add(Capture(cam));
                st.Advance(1.6f);
                Camera floor = MakeCamera(st, cam.transform.position + new Vector3(0.6f, -0.9f, -0.6f), cam.transform.position + new Vector3(1.2f, -1.6f, 0.2f), 45f, false);
                floor.enabled = false;
                frames.Add(Capture(floor));
                Log.AppendLine($"casings {weaponId}: {fx.ActiveCasingCount} vỏ đang sống; cỡ {fx.LastCasingCaliber.Length * 1000f:F1} × {fx.LastCasingCaliber.Diameter * 1000f:F1} mm ({fx.LastCasingCaliber.Form}); khung: sau phát cuối, cận cảnh cửa nhả vỏ, +50 ms, dưới đất +1,6 s");
                SaveSheet(frames, $"casings_{weaponId}");
            }
        }

        // ================================================================ tracer

        private static void Tracers()
        {
            UnityEngine.Random.InitState(3);
            var frames = new List<Color[]>();
            foreach (bool night in new[] { false, true })
            {
                using (Stage st = NewStage(night, 400f))
                {
                    Vector3 muzzle = new Vector3(0f, 1.5f, 0f);
                    Camera behind = MakeCamera(st, new Vector3(0.7f, 1.85f, -3.2f), new Vector3(0f, 1.5f, 40f), 60f, night);
                    Camera side = MakeCamera(st, new Vector3(-28f, 2.2f, 45f), new Vector3(0f, 1.6f, 55f), 60f, night);
                    side.enabled = false;
                    WeaponFxPool fx = MakeWeaponFx(st, behind);
                    WeaponDef def = Db().Tables.Catalog.Weapons["akm"];
                    for (int i = 0; i < 12; i++)
                    {
                        Vector3 d = (Vector3.forward + new Vector3(UnityEngine.Random.Range(-0.02f, 0.02f), UnityEngine.Random.Range(-0.005f, 0.02f), 0f)).normalized;
                        fx.SpawnMuzzleFx(muzzle, Vector3.forward, def.Class, false, false, st.Now);
                        fx.SpawnTracer(muzzle, muzzle + d * 160f, (float)def.Velocity, st.Now, false, def.Boost);
                        if (i == 8)
                        {
                            // Viên vạch thứ 3 (AR: 1/4 viên) đang bay ~45 m.
                            st.Advance(0.065f);
                            frames.Add(Capture(behind));
                            frames.Add(Capture(side));
                            st.Advance(0.035f);
                            continue;
                        }

                        st.Advance(0.1f);
                    }

                    Log.AppendLine($"tracer {(night ? "đêm" : "ngày")}: 12 phát AKM 600 rpm, {fx.TracersSkipped} viên không vạch; khung lúc viên vạch thứ 3 bay 65 ms");
                }
            }

            SaveSheet(frames, "tracers");
        }

        // ================================================================ nổ

        private sealed class BoomRig
        {
            public VehicleFxPool Veh;
            public AirFxPool Air;
            public GadgetFxPool Gad;
            public DestructionWorld Des;
        }

        private static BoomRig MakeBoomRig(Stage st)
        {
            var rig = new BoomRig();
            var vehGo = st.Add(new GameObject("FxShot_VehicleFxPool"));
            rig.Veh = vehGo.AddComponent<VehicleFxPool>();
            AssignSceneFx(rig.Veh, true);
            rig.Veh.Prewarm();
            var airGo = st.Add(new GameObject("FxShot_AirFxPool"));
            rig.Air = airGo.AddComponent<AirFxPool>();
            AssignSceneFx(rig.Air, false);
            rig.Air.Prewarm();
            var gadGo = st.Add(new GameObject("FxShot_GadgetFxPool"));
            rig.Gad = gadGo.AddComponent<GadgetFxPool>();
            rig.Gad.Prewarm();
            var desGo = st.Add(new GameObject("FxShot_DestructionWorld"));
            rig.Des = desGo.AddComponent<DestructionWorld>();
            st.Steppers.Add((now, dt) =>
            {
                rig.Veh.Step(now, null);
                rig.Air.Step(now, dt);
                rig.Gad.Step(now, dt);
                DebrisPool dp = rig.Des.GetComponent<DebrisPool>();
                if (dp != null) dp.Step(dt);
            });
            return rig;
        }

        /// <summary>Gắn vật liệu như VehicleFxPool/AirFxPool trong cảnh P2_Battle (cùng GUID), vì AddComponent để trống trường serialize.</summary>
        private static void AssignSceneFx(Component c, bool vehicle)
        {
            var so = new SerializedObject(c);
            void Set(string field, string guid)
            {
                SerializedProperty p = so.FindProperty(field);
                if (p != null) p.objectReferenceValue = AssetDatabase.LoadAssetAtPath<Object>(AssetDatabase.GUIDToAssetPath(guid));
            }

            Set("smokeMat", "7ef7768b693ad464e8852c36ef0a99a6");
            if (vehicle) Set("dustMat", "6658dca51174b4fb392d6ebdbf89d7fd");
            Set("fireMat", "b8f67d04edf3a4047b50318f91b66ff2");
            Set("sparkMat", "d8e9eff417aa045cea18ab3640e71421");
            Set("muzzleStarMat", "cc8dfe05380d147af99923db4d0b6269");
            Set("shockwaveMat", "3ce2ccbd974fd42619d225d9516cfda3");
            Set("debrisLitMat", "7e9ac7ab1b2be4a6f868977f383929cb");
            Set("tracerMatAsset", "68bf9bcbaf4d244f1b164b4c6fff74c2");
            Set("debrisMesh", "17c237e179bf34f1d9a684f231250f3c");
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SendBoom(Stage st, BoomRig rig, string kind, Vector3 unityPos)
        {
            var m = new BoomMessage { kind = kind, x = -unityPos.x, y = unityPos.y, z = unityPos.z };
            rig.Veh.HandleBoom(m, st.Now);
            rig.Air.HandleBoom(m, st.Now);
            rig.Gad.HandleBoom(m, st.Now);
            rig.Des.HandleBoom(m);
        }

        private static void Boom(string kind, bool night)
        {
            UnityEngine.Random.InitState(21);
            bool big = kind == BoomMessage.KindValues.Shell;
            using (Stage st = NewStage(night, 300f))
            {
                Vector3 at = new Vector3(0f, 0.05f, 0f);
                Camera cam = big
                    ? MakeCamera(st, new Vector3(4f, 2.4f, -42f), new Vector3(0f, 5f, 0f), 55f, night)
                    : MakeCamera(st, new Vector3(2f, 1.8f, -24f), new Vector3(0f, 2.6f, 0f), 55f, night);
                BoomRig rig = MakeBoomRig(st);
                // Lính đứng cạnh để thấy cỡ (1,8 m).
                var man = st.Add(GameObject.CreatePrimitive(PrimitiveType.Capsule));
                man.transform.position = new Vector3(big ? 7f : 4f, 0.9f, 1f);
                man.transform.localScale = new Vector3(0.5f, 0.9f, 0.5f);
                // Một vụ nổ mồi ở xa (ngoài khung) để dựng xong các pool trước khi đo GC của vụ chính.
                SendBoom(st, rig, kind, new Vector3(400f, 0f, 400f));
                st.Advance(0.3f);
                long gc0 = GC.GetAllocatedBytesForCurrentThread();
                SendBoom(st, rig, kind, at);
                long gc1 = GC.GetAllocatedBytesForCurrentThread();
                var frames = new List<Color[]>();
                float[] marks = { 0.05f, 0.2f, 1f, 4f };
                float t = 0f;
                var counts = new StringBuilder();
                foreach (float mk in marks)
                {
                    st.Advance(mk - t);
                    t = mk;
                    frames.Add(Capture(cam));
                    counts.Append($" t={mk:F2}s hạt={CountLive()}");
                }

                CombatFx cf = Object.FindFirstObjectByType<CombatFx>();
                string layers = cf != null ? $" lớp: chớp {cf.LastFlash} lửa {cf.LastFire} khói {cf.LastSmoke} bụi {cf.LastDust} vòng {cf.LastRing} tia {cf.LastSparks} mảnh {cf.LastDebris}; nổ {cf.ExplosionCount} (bỏ trùng {cf.DedupedCount})" : "";
                Log.AppendLine($"boom {kind} {(night ? "đêm" : "ngày")}: GC lúc phát (4 pool) {gc1 - gc0} B;{counts};{layers}");
                foreach (LineRenderer lr in Object.FindObjectsByType<LineRenderer>(FindObjectsSortMode.None))
                {
                    if (lr.enabled && lr.gameObject.activeInHierarchy) Log.AppendLine($"  line {lr.name} {lr.GetPosition(0)} → {lr.GetPosition(lr.positionCount - 1)}");
                }
                SaveSheet(frames, $"boom_{kind}_{(night ? "night" : "day")}");
            }
        }

        // ================================================================ xác xe cháy

        private static void Wreck(bool night)
        {
            UnityEngine.Random.InitState(13);
            var veh = new VehicleModelBuilder();
            var air = new AirModelBuilder();
            try
            {
                using (Stage st = NewStage(night, 300f))
                {
                    Camera cam = MakeCamera(st, new Vector3(4f, 3.5f, -30f), new Vector3(4f, 6.5f, 0f), 55f, night);
                    var poolGo = st.Add(new GameObject("FxShot_VehicleFx"));
                    var vw = poolGo.AddComponent<VehicleWorld>();
                    var pool = poolGo.AddComponent<VehicleFxPool>();
                    AssignSceneFx(pool, true);
                    pool.Prewarm();
                    VehicleVisualRefs tank = veh.Build("tank_w", "tank", "blue", true);
                    tank.Root.transform.SetPositionAndRotation(new Vector3(-2f, 0f, 0f), Quaternion.Euler(0f, 30f, 0f));
                    st.Created.Add(tank.Root);
                    AirVisualRefs heli = air.BuildHeli("heli_w", "red", true);
                    heli.Root.transform.SetPositionAndRotation(new Vector3(11f, 0f, 4f), Quaternion.Euler(0f, 200f, 0f));
                    st.Created.Add(heli.Root);

                    var entries = (Dictionary<string, VehicleWorld.VehicleEntry>)typeof(VehicleWorld).GetField("_entries", Bf).GetValue(vw);
                    entries["tank_w"] = new VehicleWorld.VehicleEntry { Id = "tank_w", RawKind = "tank", Kind = "tank", Visuals = tank, State = new VehicleState { hp = 0 } };
                    st.Steppers.Add((now, dt) =>
                    {
                        VehicleModelBuilder.AnimateWreckFire(tank, true, 1f, 2.2f, now);
                        AirModelBuilder.AnimateWreckFire(heli, true, 0.85f, 2.2f, now);
                        pool.Step(now, null);
                    });
                    st.Advance(6f);
                    var frames = new List<Color[]> { Capture(cam) };
                    st.Advance(0.5f);
                    Camera close = MakeCamera(st, new Vector3(-6f, 2.2f, -10f), new Vector3(-2f, 2.6f, 0f), 50f, night);
                    close.enabled = false;
                    frames.Add(Capture(close));
                    int enabledSmoke = 0, totalSmoke = 0;
                    foreach (Renderer r in tank.WreckFireRoot.GetComponentsInChildren<Renderer>(true))
                    {
                        totalSmoke++;
                        if (r.enabled) enabledSmoke++;
                    }

                    Log.AppendLine($"wreck {(night ? "đêm" : "ngày")}: renderer bật dưới WreckFireRoot xe tăng {enabledSmoke}/{totalSmoke}; hạt sống {CountLive()}");
                    SaveSheet(frames, $"wreck_{(night ? "night" : "day")}");
                }
            }
            finally
            {
                veh.Dispose();
                air.Dispose();
            }
        }

        // ================================================================ bom khói

        private static void SmokeGrenade()
        {
            UnityEngine.Random.InitState(17);
            using (Stage st = NewStage(false, 200f))
            {
                Camera cam = MakeCamera(st, new Vector3(0f, 1.7f, -16f), new Vector3(0f, 1.6f, 0f), 60f, false);
                BoomRig rig = MakeBoomRig(st);
                for (int i = 0; i < 3; i++)
                {
                    var man = st.Add(GameObject.CreatePrimitive(PrimitiveType.Capsule));
                    man.transform.position = new Vector3(-3f + i * 3f, 0.9f, 6f);
                    man.transform.localScale = new Vector3(0.5f, 0.9f, 0.5f);
                }

                Vector3 at = new Vector3(0f, 0.1f, 0f);
                SendBoom(st, rig, BoomMessage.KindValues.Smoke, at);
                SmokeFx smoke = rig.Des.Smoke;
                float acc = 0f;
                double left = 20.0;
                st.Steppers.Add((now, dt) =>
                {
                    left -= dt;
                    acc += dt * SmokeMath.GrenadeRate(left, 0.0);
                    while (acc >= 1f)
                    {
                        acc -= 1f;
                        smoke?.EmitGrenadePuff(at, left);
                    }
                });
                var frames = new List<Color[]>();
                st.Advance(1f);
                frames.Add(Capture(cam));
                st.Advance(3f);
                frames.Add(Capture(cam));
                st.Advance(4f);
                frames.Add(Capture(cam));
                Log.AppendLine($"smoke_grenade: hạt sống sau 8 s = {CountLive()}");
                SaveSheet(frames, "smoke_grenade");
            }
        }
    }
}
