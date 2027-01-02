using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading;
using TenTides.AtmosphereView;
using TenTides.Character;
using TenTides.Core.Fire;
using TenTides.Map;
using TenTides.Map.Lab;
using TenTides.Net;
using TenTides.TerrainView;
using TenTides.UI.Bag;
using TenTides.Weapons;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace TenTides.EditorTools.LabShots
{
    /// <summary>
    /// Ảnh kiểm đèn gắn súng (1600×900). Chạy: <c>TT_SHOTS_DIR=&lt;thư mục&gt; unity_exec.sh &lt;worktree&gt; TenTides.EditorTools.LabShots.LightShots.Run</c>.
    /// </summary>
    public static class LightShots
    {
        private const int Width = 1600, Height = 900;
        private const float Dt = 1f / 60f;
        private static string _dir;
        private static Camera _cam;
        private static RenderTexture _rt;

        public static void Run()
        {
            _dir = Environment.GetEnvironmentVariable("TT_SHOTS_DIR");
            if (string.IsNullOrEmpty(_dir)) _dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../Temp/LightShots"));
            Directory.CreateDirectory(_dir);
            int code = 0;
            LoadedMap map = null;
            SkyVisibilityHook sky = null;
            try
            {
                EditorSceneManager.OpenScene("Assets/Scenes/P2_Battle.unity", OpenSceneMode.Single);
                var loader = Object.FindFirstObjectByType<RoomMapLoader>();
                var atmo = Object.FindFirstObjectByType<AtmosphereController>();
                _cam = new SerializedObject(atmo).FindProperty("viewCamera").objectReferenceValue as Camera ?? Camera.main;
                foreach (Behaviour b in _cam.GetComponents<Behaviour>())
                    if (b != null && b.GetType().FullName.Contains("Cinemachine")) b.enabled = false;

                var options = (MapVisualOptions)typeof(RoomMapLoader)
                    .GetMethod("BuildVisualOptions", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(loader, null);
                map = MapLoader.Load("stalingrad", 1u, options);
                typeof(RoomMapLoader).GetField("_currentMap", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(loader, map);
                Vector2 spot = LabShots.EmptySpot(map.Placements.boxes);
                float y = LabShots.Flatten(map.Terrain, spot);
                LabStructure lab = LabShots.AddToMap(map, -spot.x, y, spot.y, options.BoxMaterials);
                foreach (TerrainTexturer t in Object.FindObjectsByType<TerrainTexturer>(FindObjectsSortMode.None)) t.Apply(map);
                atmo.BindMap(map);
                sky = SkyVisibilityHook.Create();

                _rt = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                _cam.targetTexture = _rt;
                _cam.aspect = (float)Width / Height;
                _cam.fieldOfView = 70f;
                Transform h = lab.transform;
                Vector3 P(float x, float py, float z) => h.TransformPoint(new Vector3(-x, py, z));

                void Look(Vector3 from, Vector3 to)
                {
                    _cam.transform.SetPositionAndRotation(from, Quaternion.LookRotation(to - from, Vector3.up));
                }
                void Sky()
                {
                    atmo.Snap(0.4, "sunny", map.Meta.biome);
                    for (int i = 0; sky != null && i < 400; i++)
                    {
                        sky.Tick(map);
                        if (i > 2 && typeof(SkyVisibilityHook).GetField("_task", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(sky) == null) break;
                        Thread.Sleep(20);
                    }
                    sky?.Tick(map); // lượt này mới thấy ảnh độ hở trời đã lên (ScreenDark)
                }

                Sky();
                lab.SetPower(false);

                if (Environment.GetEnvironmentVariable("TT_NEAR") == "1")
                {
                    NearSheet(h, atmo, map, sky, lab, Sky);
                    if (Application.isBatchMode) EditorApplication.Exit(0);
                    return;
                }

                // Góc nhìn một.
                Vector3 eye = P(-11.9f, 1.7f, -9f), ahead = P(-11.4f, 1.2f, 4f);
                Look(eye, ahead);
                (WeaponViewModel vm, Action tick) = Gun("m416", "reddot", "flashlight");
                tick();
                Shot("01_fp_dark_off");
                vm.LampOn = true;
                tick();
                Shot("02_fp_dark_on");
                Look(P(-2.8f, 1.7f, 5f), P(2.5f, 1.4f, -3f));
                Sky(); lab.SetPower(false);
                tick();
                Shot("03_fp_dark_bay_on");
                // Ban ngày ngoài trời: gần như không thấy rọi.
                Look(P(-27f, 1.7f, -27f), P(-14f, 0.8f, -12f));
                Sky(); lab.SetPower(false);
                tick();
                Shot("04_fp_day_on");
                // Soi người đứng cách 15 m.
                var target = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Soldier.prefab"),
                    P(-11.4f, 0.02f, 6f), Quaternion.LookRotation(eye - ahead));
                var ta = target.GetComponent<SoldierAnimator>();
                ta.EnsureInitialized();
                for (int f = 0; f < 60; f++)
                {
                    ta.ApplyMotion(new RemoteSoldierMotion { Hp = 100f, Weapon = "m416", Aiming = true, Reload = -1f });
                    ta.Step(Dt, f * Dt);
                }
                Look(P(-11.9f, 1.7f, -9f), P(-11.4f, 1.2f, 6f));
                Sky(); lab.SetPower(false);
                Physics.SyncTransforms();
                tick();
                Shot("09_fp_15m");
                Object.DestroyImmediate(target);
                Object.DestroyImmediate(vm.gameObject);

                // Nhìn lính khác bật đèn.
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Soldier.prefab");
                List<SoldierAnimator> soldiers = new List<SoldierAnimator>();
                double now = 1.0;
                void Soldiers(string name, Vector3 camAt, Vector3 camTo, params (Vector3 at, Vector3 face)[] who)
                {
                    foreach (SoldierAnimator a in soldiers) Object.DestroyImmediate(a.gameObject);
                    soldiers.Clear();
                    Look(camAt, camTo);
                    Sky(); lab.SetPower(false);
                    foreach ((Vector3 at, Vector3 face) in who)
                    {
                        Vector3 d = face - at;
                        d.y = 0f;
                        var go = Object.Instantiate(prefab, at, Quaternion.LookRotation(d));
                        var a = go.GetComponent<SoldierAnimator>();
                        a.EnsureInitialized();
                        a.SetGroundProbeSettings(Physics.DefaultRaycastLayers, true);
                        soldiers.Add(a);
                    }
                    Physics.SyncTransforms();
                    for (int f = 0; f < 60; f++)
                    {
                        now += Dt;
                        foreach (SoldierAnimator a in soldiers)
                        {
                            a.ApplyMotion(new RemoteSoldierMotion { Speed = 0f, Hp = 100f, Weapon = "m416", Atts = "flashlight", Gait = 8, Aiming = true, Reload = -1f });
                            a.Step(Dt, now);
                            if (a.TryGetComponent(out SoldierFlashlight l)) l.CameraOverride = _cam;
                        }
                    }
                    SoldierFlashlight.Allocate(_cam.transform.position);
                    Shot(name);
                }

                float floor = 0.02f;
                Soldiers("05_other_front", P(-11.6f, 1.7f, -9f), P(-11.5f, 1.2f, 0f), (P(-11.4f, floor, -1f), P(-11.6f, floor, -9f)));
                Soldiers("06_other_side", P(-2.5f, 1.7f, -6f), P(0f, 1.2f, 0f), (P(-2.5f, floor, 0f), P(6f, floor, 0.5f)));
                Soldiers("07_five_lights", P(0f, 1.9f, -10f), P(0f, 1f, 2f),
                    (P(-4f, floor, 0f), P(-3f, floor, -10f)), (P(-2f, floor, 2f), P(-2f, floor, -10f)), (P(0f, floor, -1f), P(1f, floor, -10f)),
                    (P(2.5f, floor, 1f), P(2f, floor, -10f)), (P(4f, floor, 4f), P(3f, floor, -10f)));
                Soldiers("08_other_close", P(-3.4f, 1.6f, -1.8f), P(-2f, 1.3f, 0f), (P(-2.5f, floor, 0f), P(6f, floor, -1f)));
                // Thời gian khung 1920×1080: 0 đèn / đèn mình / đèn mình + 4 lính.
                var four = new (Vector3, Vector3)[]
                {
                    (P(-12.5f, floor, -3f), P(-12.5f, floor, -10f)), (P(-10.8f, floor, -1f), P(-10.8f, floor, -10f)),
                    (P(-12f, floor, 1f), P(-12f, floor, -10f)), (P(-11f, floor, 3f), P(-11f, floor, -10f)),
                };
                Soldiers("21_perf_view", P(-11.9f, 1.7f, -9f), P(-11.4f, 1.2f, 4f), four);
                var big = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                _cam.targetTexture = big;
                (WeaponViewModel pv, Action pt) = Gun("m416", "reddot", "flashlight");
                var pixel = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                var clock = new System.Diagnostics.Stopwatch();
                var ms = new double[40];
                double Frame()
                {
                    for (int i = -10; i < ms.Length; i++)
                    {
                        clock.Restart();
                        _cam.Render();
                        RenderTexture.active = big;
                        pixel.ReadPixels(new Rect(0, 0, 1, 1), 0, 0, false); // chờ GPU xong khung
                        if (i >= 0) ms[i] = clock.Elapsed.TotalMilliseconds;
                    }
                    RenderTexture.active = null;
                    Array.Sort(ms);
                    return ms[ms.Length / 2];
                }
                void Lamps(bool own, bool others)
                {
                    pv.LampOn = own;
                    pt();
                    foreach (SoldierAnimator a in soldiers)
                    {
                        a.ApplyMotion(new RemoteSoldierMotion { Hp = 100f, Weapon = "m416", Atts = "flashlight", Gait = (byte)(others ? 8 : 0), Aiming = true, Reload = -1f });
                        a.Step(Dt, now += Dt);
                    }
                    SoldierFlashlight.Allocate(_cam.transform.position);
                }
                int rounds = Environment.GetEnvironmentVariable("TT_PERF") == "1" ? 3 : 0; // đo chậm, chỉ khi cần
                for (int round = 0; round < rounds; round++) // lặp để thấy độ nhiễu
                {
                    Lamps(false, false); double none = Frame();
                    Lamps(true, false); double mine = Frame();
                    Lamps(true, true); double all = Frame();
                    pv.LampSpot.shadows = LightShadows.None; double flat = Frame(); pv.LampSpot.shadows = LightShadows.Soft;
                    Debug.Log($"TT-PERF round {round}: none {none:F2} ms, own {mine:F2} ms, own+4 {all:F2} ms, own+4 no own shadow {flat:F2} ms");
                    File.AppendAllText(Path.Combine(_dir, "perf.txt"), $"round {round}: none {none:F2}, own {mine:F2}, own+4 {all:F2}, own+4 no own shadow {flat:F2} (ms, median 40, CPU+GPU)\n");
                }
                _cam.targetTexture = _rt;
                Object.DestroyImmediate(pv.gameObject);
                Object.DestroyImmediate(pixel);
                big.Release();
                foreach (SoldierAnimator a in soldiers) Object.DestroyImmediate(a.gameObject);
                soldiers.Clear();
                SoldierFootFx.Dispose();

                // Mô hình trên bốn loại súng (góc nhìn một, nhìn gần) và bảng túi đồ: nền ngoài trời, có điện.
                lab.SetPower(true);
                Look(P(-27f, 1.7f, -27f), P(-4f, 2f, -6f));
                Sky();
                int n = 0;
                foreach (string gun in new[] { "m416", "ump45", "awm", "p92" })
                {
                    (WeaponViewModel v, Action t) = Gun(gun, "", "flashlight");
                    v.BagOpen = true;
                    v.LampOn = false;
                    t();
                    Shot($"1{n++}_model_{gun}");
                    if (gun == "m416") BagSheet(v);
                    // Sườn phải (chỗ kẹp đèn): xoay súng cho nòng sang phải, giấu tay.
                    v.ArmsRig?.Root.SetActive(false);
                    v.LampOn = true;
                    t();
                    v.ArmsRig?.Root.SetActive(false);
                    Transform gg = v.GunGroup;
                    float len = v.MuzzleAnchor.localPosition.z;
                    gg.localRotation = Quaternion.Euler(4f, 72f, 0f);
                    gg.localPosition = new Vector3(0f, -0.06f, gun == "p92" ? 0.4f : 0.62f) - gg.localRotation * new Vector3(0f, 0.05f, len * 0.5f);
                    Shot($"3{n}_right_{gun}");
                    v.ArmsRig?.Root.SetActive(true);
                    v.BagOpen = false;
                    t();
                    Shot($"1{n++}_hip_{gun}");
                    Object.DestroyImmediate(v.gameObject);
                }
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                code = 1;
            }
            finally
            {
                sky?.Dispose();
                map?.Dispose();
                if (_rt != null) _rt.Release();
            }

            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        /// <summary>
        /// TT_NEAR=1: tường cách 1/2/4/8/15 m (hành lang mất điện và tường ngoài ban đêm), ghi tỉ lệ điểm ảnh cháy (&gt; 250) vào near.txt.
        /// </summary>
        private static void NearSheet(Transform h, AtmosphereController atmo, LoadedMap map, SkyVisibilityHook sky, LabStructure lab, Action settle)
        {
            string tag = Environment.GetEnvironmentVariable("TT_NEAR_TAG") ?? "after";
            var lines = new List<string>();
            (WeaponViewModel vm, Action tick) = Gun("m416", "reddot", "flashlight");
            foreach (string scene in new[] { "bay", "night" })
            {
                Vector3 from, dir;
                if (scene == "bay")
                {
                    from = h.TransformPoint(new Vector3(11.6f, 1.7f, -4f));
                    dir = h.forward;
                }
                else
                {
                    lab.SetPower(true);
                    for (int i = 0; i < 200; i++)
                    {
                        atmo.Snap(0.0, "sunny", map.Meta.biome);
                        sky?.Tick(map);
                        Thread.Sleep(10);
                    }
                    from = h.TransformPoint(new Vector3(6f, 1.7f, -40f));
                    dir = h.forward;
                }

                Physics.SyncTransforms();
                if (!Physics.Raycast(from, dir, out RaycastHit wall, 60f)) throw new Exception("không thấy tường " + scene);
                foreach (int d in Array.ConvertAll((Environment.GetEnvironmentVariable("TT_NEAR_DIST") ?? "1,2,4,8,15").Split(','), int.Parse))
                {
                    _cam.transform.SetPositionAndRotation(wall.point - dir * d, Quaternion.LookRotation(dir, Vector3.up));
                    if (scene == "bay") { settle(); lab.SetPower(false); }
                    vm.LampOn = false;
                    tick();
                    float off = Share(250, false);
                    vm.LampOn = true; // tắt rồi bật: cường độ nhảy thẳng tới giá trị mới
                    tick();
                    lines.Add($"{tag} {scene} {d} m: >250 {Share(250, false):F2}% (tắt đèn {off:F2}%), >235 {Share(235, false):F2}%, intensity {vm.LampSpot.intensity:F1}");
                    Share(250, true, $"{tag}_{scene}_{d:00}");
                }
            }

            File.WriteAllLines(Path.Combine(_dir, $"near_{tag}.txt"), lines);
            Object.DestroyImmediate(vm.gameObject);
        }

        /// <summary>Phần trăm điểm ảnh có kênh sáng nhất vượt <paramref name="over"/>; tuỳ chọn lưu luôn khung hình.</summary>
        private static float Share(byte over, bool save, string name = null)
        {
            Texture2D t = Read();
            Color32[] px = t.GetPixels32();
            int n = 0;
            foreach (Color32 c in px)
                if (c.r > over || c.g > over || c.b > over) n++;
            if (save) File.WriteAllBytes(Path.Combine(_dir, name + ".png"), t.EncodeToPNG());
            Object.DestroyImmediate(t);
            return 100f * n / px.Length;
        }

        private static (WeaponViewModel, Action) Gun(string id, string sight, string atts)
        {
            var db = AssetDatabase.LoadAssetAtPath<WeaponDatabase>("Assets/Prefabs/Weapons/WeaponDatabase.asset");
            var vm = new GameObject("LightShot_VM").AddComponent<WeaponViewModel>();
            vm.Initialize(db, db.Tables, _cam);
            var fs = new FireState();
            fs.Gun.Weapon = id;
            var stance = new FireStance { FirstPerson = true, Zoom = 1.0 };
            double ms = 5000.0;
            vm.ViewCamera.aspect = (float)Width / Height; // điểm neo túi đồ tính theo khung ảnh
            return (vm, () =>
            {
                for (int i = 0; i < 60; i++)
                {
                    ms += Dt * 1000.0;
                    vm.UpdateViewModel(ms, Dt, true, true, db.Tables.Catalog.Weapons[id], sight, atts, 30, fs, stance, Vector3.zero,
                        _cam.transform.eulerAngles.y, 0f, 0.0, 0.0, 0f, false);
                }
                vm.LateSyncToCamera();
            });
        }

        private static Texture2D Read()
        {
            for (int i = 0; i < 4; i++) _cam.Render();
            var tex = new Texture2D(Width, Height, TextureFormat.RGBA32, false, false);
            RenderTexture.active = _rt;
            tex.ReadPixels(new Rect(0, 0, Width, Height), 0, 0, false);
            tex.Apply(false);
            RenderTexture.active = null;
            return tex;
        }

        private static void Shot(string name)
        {
            Texture2D t = Read();
            File.WriteAllBytes(Path.Combine(_dir, name + ".png"), t.EncodeToPNG());
            Object.DestroyImmediate(t);
        }

        /// <summary>Bảng túi đồ thật (BagPanel) đè lên ảnh súng, có ô lắp đèn.</summary>
        private static void BagSheet(WeaponViewModel vm)
        {
            Texture2D bg = Read();
            var rt = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32);
            var baseSettings = AssetDatabase.LoadAssetAtPath<PanelSettings>("Assets/UI/HudPanelSettings.asset");
            if (baseSettings == null) baseSettings = AssetDatabase.LoadAssetAtPath<PanelSettings>(
                AssetDatabase.GUIDToAssetPath(AssetDatabase.FindAssets("t:PanelSettings")[0]));
            PanelSettings ps = Object.Instantiate(baseSettings);
            ps.targetTexture = rt;
            ps.clearColor = true;
            var go = new GameObject("bag-ui");
            var doc = go.AddComponent<UIDocument>();
            doc.panelSettings = ps;
            VisualElement root = doc.rootVisualElement;
            var back = new VisualElement();
            back.style.position = Position.Absolute;
            back.style.left = back.style.right = back.style.top = back.style.bottom = 0f;
            back.style.backgroundImage = new StyleBackground(Background.FromTexture2D(bg));
            root.Add(back);
            var panel = new BagPanel();
            root.Add(panel);
            string[] parts = { "sight", "muzzle", "grip", "mag", "stock", "light" };
            string[] titles = { "Ống ngắm", "Đầu nòng", "Tay cầm", "Băng đạn", "Báng", "Đèn" };
            for (int i = 0; i < 6; i++)
            {
                panel.SetChip(i, true, titles[i], i == 5 ? "Đèn gắn súng" : "Trống", i == 5, i == 5);
                panel.SetAnchor(i, vm.TryBagAnchor(parts[i], out Vector2 vp) ? new Vector2(vp.x, 1f - vp.y) : (Vector2?)null);
            }
            panel.SetCell(0, "flashlight", "Đèn gắn súng", "", true, false);
            panel.SetCell(1, "comp", "Bù giật", "", true, false);
            for (int i = 2; i < 12; i++) panel.SetCell(i, "", "", "", false, false);
            panel.SetTab(0, "1 M416", true);
            panel.SetTab(1, "2 AKM", false);
            panel.SetTab(2, "3 -", false);
            panel.SetTexts("TÚI ĐỒ 2/12", "", "Enter lắp/tháo · R sang súng khác · Del vứt · J đóng");
            panel.SetCompare(null, null, null);
            panel.SetProgress(-1f);

            Type util = typeof(UIDocument).Assembly.GetType("UnityEngine.UIElements.UIElementsRuntimeUtility");
            const BindingFlags any = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            for (int i = 0; i < 6; i++)
            {
                foreach (string name in new[] { "UpdatePanels", "RenderOffscreenPanels" }) util.GetMethod(name, any, null, Type.EmptyTypes, null).Invoke(null, null);
                RenderTexture.active = rt;
                util.GetMethod("RepaintPanel", any).Invoke(null, new object[] { root.panel });
            }
            var tex = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
            RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            File.WriteAllBytes(Path.Combine(_dir, "20_bag.png"), tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            Object.DestroyImmediate(bg);
            Object.DestroyImmediate(go);
            Object.DestroyImmediate(ps);
            rt.Release();
        }
    }
}
