using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using TenTides.CameraSystem;
using TenTides.Core;
using TenTides.Core.Comms;
using TenTides.Game;
using TenTides.Map;
using TenTides.Net;
using TenTides.Settings;
using TenTides.UI;
using TenTides.UI.Battle;
using TenTides.Weapons;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace TenTides.EditorTools.Shots
{
    /// <summary>
    /// Chụp ảnh HUD với dữ liệu giả, chạy ở Edit mode bằng
    /// <c>unity_exec.sh $PWD TenTides.EditorTools.Shots.HudShots.RunAll</c>.
    /// Cảnh nền: bản đồ frontier nạp bằng MapLoader.Load(mapId, seed, null) và một camera tạm; HUD thật (BattleHud.uxml + HudView)
    /// vẽ vào RenderTexture của PanelSettings rồi ghi PNG. Không vào Play mode.
    /// </summary>
    public static class HudShots
    {
        public const string OutDir = "/private/tmp/claude-501/-Users-haingo-ten-tides-game/584dca68-44aa-413d-8d59-d12aad54e962/scratchpad/par/hud/";
        private const int W = 1920;
        private const int H = 1080;
        private const string HudUxml = "Assets/UI/Hud/BattleHud.uxml";

        private static GameObject _lightGo;
        private static bool _diag;
        private static bool _diag2;

        public static void RunAll()
        {
            Directory.CreateDirectory(OutDir);
            var log = new List<string>();
            WeaponTables tables = WeaponTables.LoadDefault();
            LoadedMap map = null;
            try
            {
                map = MapLoader.Load("frontier", 1u, null);
                Place(map);
                Step(log, "buy_menu", () => ShotBuyMenu(tables, map));
                Step(log, "scope", () => ShotScopes(tables, map));
                Step(log, "hud_effects", () => ShotEffects(tables, map));
                Step(log, "loading", () => ShotLoading(map));
                Step(log, "killcam", () => ShotKillcam(map));
            }
            finally
            {
                if (_lightGo != null) UnityEngine.Object.DestroyImmediate(_lightGo);
                map?.Dispose();
                File.WriteAllLines(Path.Combine(OutDir, "shots.log"), log);
            }
        }

        private static void Step(List<string> log, string name, Action a)
        {
            try
            {
                a();
                log.Add("OK " + name);
            }
            catch (Exception e)
            {
                log.Add("FAIL " + name + ": " + e);
                Debug.LogException(e);
            }
        }

        // ---------------------------------------------------------------- cảnh 3D nền

        private static void Place(LoadedMap map)
        {
            if (_lightGo == null)
            {
                _lightGo = new GameObject("shots-sun");
                var l = _lightGo.AddComponent<Light>();
                l.type = LightType.Directional;
                l.intensity = 1.4f;
                l.color = new Color(1f, 0.96f, 0.88f);
                _lightGo.transform.rotation = Quaternion.Euler(48f, -30f, 0f);
            }

            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.55f, 0.6f, 0.68f);
        }

        /// <summary>Chỗ đặt camera chụp: cờ đầu tiên (đất thoáng), lệch ra 25 m; nếu không có thì gốc toạ độ.</summary>
        private static Vector3 Spot(LoadedMap map)
        {
            if (map.FlagsRoot != null && map.FlagsRoot.childCount > 0)
            {
                Vector3 p = map.FlagsRoot.GetChild(0).position;
                return new Vector3(p.x + 25f, 0f, p.z);
            }

            return Vector3.zero;
        }

        private static float GroundY(LoadedMap map, float x, float z)
        {
            return map.Terrain != null ? map.Terrain.SampleHeight(new Vector3(x, 0f, z)) + map.Terrain.transform.position.y : 0f;
        }

        private static Texture2D RenderWorld(Vector3 pos, Vector3 lookAt, float fov, bool hideBox = false)
        {
            var camGo = new GameObject("shots-cam");
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32);
            try
            {
                Camera cam = camGo.AddComponent<Camera>();
                cam.transform.position = pos;
                cam.transform.LookAt(lookAt);
                cam.fieldOfView = fov;
                cam.nearClipPlane = 0.1f;
                cam.farClipPlane = 1500f;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.55f, 0.72f, 0.9f);
                cam.targetTexture = rt;
                cam.Render();
                return ReadBack(rt);
            }
            finally
            {
                RenderTexture.active = null;
                UnityEngine.Object.DestroyImmediate(camGo);
                rt.Release();
                UnityEngine.Object.DestroyImmediate(rt);
            }
        }

        private static Texture2D ReadBack(RenderTexture rt)
        {
            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            return tex;
        }

        private static void Save(Texture2D tex, string name)
        {
            File.WriteAllBytes(Path.Combine(OutDir, name + ".png"), tex.EncodeToPNG());
        }

        // ---------------------------------------------------------------- khung UI Toolkit vào RenderTexture

        private sealed class UiRig : IDisposable
        {
            public GameObject Go;
            public UIDocument Doc;
            public PanelSettings Ps;
            public RenderTexture Rt;
            public HudView View;
            public VisualTreeAsset Uxml;

            public void Dispose()
            {
                if (Go != null) UnityEngine.Object.DestroyImmediate(Go);
                if (Ps != null) UnityEngine.Object.DestroyImmediate(Ps);
                if (Rt != null)
                {
                    Rt.Release();
                    UnityEngine.Object.DestroyImmediate(Rt);
                }
            }
        }

        private static UiRig NewRig(Texture2D background, bool withHud)
        {
            var rig = new UiRig();
            // Cần depth/stencil 24 bit: overflow:hidden và bo góc của UI Toolkit dùng stencil, không có thì ô hiện trắng.
            rig.Rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32);
            rig.Ps = ScriptableObject.CreateInstance<PanelSettings>();
            rig.Ps.scaleMode = PanelScaleMode.ConstantPixelSize;
            rig.Ps.targetTexture = rig.Rt;
            rig.Ps.clearColor = true;
            rig.Ps.colorClearValue = new Color(0f, 0f, 0f, 0f);
            rig.Go = new GameObject("shots-ui");
            rig.Doc = rig.Go.AddComponent<UIDocument>();
            rig.Doc.panelSettings = rig.Ps;
            if (withHud)
            {
                rig.Uxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(HudUxml);
                rig.Doc.visualTreeAsset = rig.Uxml;
                rig.View = rig.Go.AddComponent<HudView>();
                var so = new SerializedObject(rig.View);
                so.FindProperty("uiDocument").objectReferenceValue = rig.Doc;
                so.FindProperty("hudLayout").objectReferenceValue = rig.Uxml;
                so.FindProperty("panelSettings").objectReferenceValue = rig.Ps;
                so.FindProperty("tickModelTimers").boolValue = false;
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            VisualElement root = rig.Doc.rootVisualElement;
            if (background != null)
            {
                var bg = new VisualElement { name = "shots-bg" };
                bg.style.position = Position.Absolute;
                bg.style.left = 0f;
                bg.style.right = 0f;
                bg.style.top = 0f;
                bg.style.bottom = 0f;
                bg.style.backgroundImage = new StyleBackground(Background.FromTexture2D(background));
                root.Insert(0, bg);
            }

            return rig;
        }

        private static void Pump()
        {
            Type t = typeof(UIDocument).Assembly.GetType("UnityEngine.UIElements.UIElementsRuntimeUtility");
            if (t == null) throw new InvalidOperationException("Không thấy UIElementsRuntimeUtility");
            foreach (string name in new[] { "UpdatePanels", "RenderOffscreenPanels" })
            {
                MethodInfo m = t.GetMethod(name, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, null, Type.EmptyTypes, null);
                if (m == null) throw new InvalidOperationException("Không thấy " + name);
                m.Invoke(null, null);
            }
        }

        private static void Capture(UiRig rig, string name, Texture2D fallbackBg = null)
        {
            for (int i = 0; i < 3; i++) Pump();
            IPanel panel = rig.Doc.rootVisualElement.panel;
            Type t = typeof(UIDocument).Assembly.GetType("UnityEngine.UIElements.UIElementsRuntimeUtility");
            if (!_diag)
            {
                _diag = true;
                File.AppendAllText(Path.Combine(OutDir, "diag.log"), "panel=" + (panel != null) + " layout=" + rig.Doc.rootVisualElement.layout + " childCount=" + rig.Doc.rootVisualElement.childCount + "\n");
                foreach (MethodInfo m in t.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
                {
                    if (m.Name == "RepaintPanel" || m.Name == "RenderPanel") File.AppendAllText(Path.Combine(OutDir, "diag.log"), m.Name + " " + string.Join(",", Array.ConvertAll(m.GetParameters(), x => x.ParameterType.Name)) + "\n");
                }
            }

            if (panel != null)
            {
                MethodInfo rp = t.GetMethod("RepaintPanel", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                for (int i = 0; i < 4; i++)
                {
                    // Khung đầu chỉ dựng layout; các khung sau mới vẽ ra RenderTexture.
                    Pump();
                    if (rp != null)
                    {
                        RenderTexture.active = rig.Rt;
                        rp.Invoke(null, new object[] { panel });
                    }
                }
            }

            Texture2D ui = ReadBack(rig.Rt);
            if (!_diag2)
            {
                _diag2 = true;
                Color c = ui.GetPixel(10, 10);
                Color c2 = ui.GetPixel(W / 2, H / 2);
                File.AppendAllText(Path.Combine(OutDir, "diag.log"), "px=" + c + " mid=" + c2 + "\n");
            }

            Save(ui, name);
            UnityEngine.Object.DestroyImmediate(ui);
        }

        private static HudModel NewModel(WeaponTables tables, string weaponId)
        {
            var m = new HudModel
            {
                IsAlive = true,
                Hp = 87f,
                MaxHp = 100f,
                IsWarMode = true,
                Phase = MatchPhase.Battle,
                MySide = TeamSide.Blue,
                TicketsBlue = 240,
                TicketsRed = 188,
                TimeLeftSeconds = 431f,
                Money = 3400,
                ArmorLevel = 1,
                ArmorRatio = 0.8f,
                HelmetLevel = 1,
                HelmetRatio = 0.6f,
                FragCount = 2,
                SmokeCount = 1,
                BandageCount = 4,
                MedkitCount = 1,
                FovDeg = 70f,
                CompassYawRad = 0.35f,
            };
            if (tables != null && tables.Catalog.Weapons.TryGetValue(weaponId, out TenTides.Core.Weapons.WeaponDef def))
            {
                m.WeaponName = def.Name;
                m.MagAmmo = def.Mag;
                m.ReserveAmmo = 120;
                m.AmmoTypeName = "7.62mm";
                m.WeaponSlots[0] = new WeaponSlotData { Label = def.Name, Mag = def.Mag, IsActive = true };
                m.WeaponSlots[1] = new WeaponSlotData { Label = "M416", Mag = 30 };
                m.WeaponSlots[2] = new WeaponSlotData { Label = "P92", Mag = 15 };
            }

            return m;
        }

        // ---------------------------------------------------------------- các ảnh

        private static void ShotBuyMenu(WeaponTables tables, LoadedMap map)
        {
            Vector3 sp = Spot(map);
            float gy = GroundY(map, sp.x, sp.z);
            Texture2D bg = RenderWorld(new Vector3(sp.x, gy + 1.7f, sp.z), new Vector3(sp.x, gy + 1.5f, sp.z + 40f), 70f);
            using (UiRig rig = NewRig(bg, true))
            {
                HudModel m = NewModel(tables, "kar98k");
                rig.View.Bind(m);
                Pump();
                BuyMenuElement buy = rig.View.Overlays.Buy;
                buy.SetCatalog(BuyCatalog.Build(tables.Catalog, BattleShopController.AmmoList(tables)));
                buy.SetKit(new BuyKitView { Money = 3400, Armor = 1, Helmet = 0, Outfit = "woodland" });
                buy.Open();
                rig.View.Refresh();
                Capture(rig, "buy_menu_guns");

                buy.SetTab(BuyTab.Sights);
                buy.ShowMessage("Chưa có súng nào lắp được ống ngắm này.");
                rig.View.Refresh();
                Capture(rig, "buy_menu_sights");

                buy.SetTab(BuyTab.Gear);
                buy.ShowMessage(string.Empty);
                rig.View.Refresh();
                Capture(rig, "buy_menu_gear");

                buy.SetTab(BuyTab.Outfit);
                rig.View.Refresh();
                Capture(rig, "buy_menu_outfit");
            }

            UnityEngine.Object.DestroyImmediate(bg);
        }

        private static void ShotScopes(WeaponTables tables, LoadedMap map)
        {
            Vector3 sp = Spot(map);
            float gy = GroundY(map, sp.x, sp.z);
            Vector3 eye = new Vector3(sp.x, gy + 1.7f, sp.z);
            Vector3 target = new Vector3(sp.x, gy + 4f, sp.z + 120f);
            var cases = new[]
            {
                new { Name = "scope_x2", Weapon = "m416", Sight = "x2", Zero = 100.0 },
                new { Name = "scope_x4", Weapon = "m416", Sight = "x4", Zero = 100.0 },
                new { Name = "scope_x8", Weapon = "kar98k", Sight = "x8", Zero = 100.0 },
                new { Name = "scope_x20_zero300", Weapon = "kar98k", Sight = "x20", Zero = 300.0 },
            };

            foreach (var c in cases)
            {
                double zoom = tables.Catalog.Sights[c.Sight].Zoom;
                float camFov = (float)(2.0 * Math.Atan(Math.Tan(70.0 * Math.PI / 360.0) / zoom) * 180.0 / Math.PI);
                Texture2D bg = RenderWorld(eye, target, camFov);
                using (UiRig rig = NewRig(bg, true))
                {
                    HudModel m = NewModel(tables, c.Weapon);
                    m.IsAiming = true;
                    m.IsScoped = true;
                    rig.View.Bind(m);
                    Pump();
                    HudBinder.FillScope(m.Scope, true, tables, c.Weapon, c.Sight, c.Zero, 1.0);
                    m.Scope.CameraFovDeg = camFov;
                    m.Scope.LookYawDeg = 30f;
                    m.Scope.LookPitchDeg = 0f;
                    rig.View.Refresh();
                    // Quay chuột 2,2° trong một khung để thấy vành kính trôi (thị sai).
                    m.Scope.LookYawDeg = 32.2f;
                    rig.View.Refresh();
                    Capture(rig, c.Name);
                }

                UnityEngine.Object.DestroyImmediate(bg);
            }
        }

        private static void ShotEffects(WeaponTables tables, LoadedMap map)
        {
            Vector3 sp = Spot(map);
            float gy = GroundY(map, sp.x, sp.z);
            Texture2D bg = RenderWorld(new Vector3(sp.x, gy + 1.7f, sp.z), new Vector3(sp.x, gy + 1.8f, sp.z + 40f), 70f);
            using (UiRig rig = NewRig(bg, true))
            {
                HudModel m = NewModel(tables, "m416");
                rig.View.Bind(m);
                Pump();

                // Mũi tên hướng bị bắn: trước-trái, phải, sau lưng; quầng đỏ còn nửa.
                m.CompassYawRad = 0f;
                m.Hurts.Add(HurtTracker.AngleOf(-8, -8, 0, 0), 20f);
                m.Hurts.Add(HurtTracker.AngleOf(10, 0, 0, 0), 14f);
                m.Hurts.Add(HurtTracker.AngleOf(0, 12, 0, 0), 30f);
                m.Hurts.Tick(0.08f);
                rig.View.Refresh();
                Capture(rig, "hurt_arrows");

                // Áp chế: đạn vừa sượt sát (amount 0,55 rồi 0,9).
                m.Hurts.Reset();
                m.Suppression.Add(0.9f);
                rig.View.Refresh();
                Capture(rig, "suppression_strong");
                m.Suppression.Reset();
                m.Suppression.Add(0.55f);
                m.Suppression.Tick(0.1f);
                rig.View.Refresh();
                Capture(rig, "suppression_after_100ms");

                // Đầu lâu: ba lần hạ liên tiếp (thân, đầu, thân).
                m.Suppression.Reset();
                m.Skulls.Register(false);
                m.Skulls.Tick(0.4f);
                m.Skulls.Register(true);
                m.Skulls.Tick(0.4f);
                m.Skulls.Register(false);
                m.Skulls.Tick(0.3f);
                rig.View.Refresh();
                Capture(rig, "kill_skulls_3");

                // Vừa hạ một phát trúng đầu: đang lóe vàng.
                m.Skulls.Reset();
                m.Skulls.Register(true);
                m.Skulls.Tick(0.12f);
                rig.View.Refresh();
                Capture(rig, "kill_skull_head_glint");
            }

            UnityEngine.Object.DestroyImmediate(bg);
        }

        private static void ShotLoading(LoadedMap map)
        {
            Font font = Font.CreateDynamicFontFromOSFont(new[] { "Helvetica Neue", "Arial" }, 14);
            var stages = new[]
            {
                new { Name = "loading_shaders", Stage = LoadStage.Shaders, Text = "Đang làm nóng biến thể shader (31/82)…", Map = "", P = 0.37f },
                new { Name = "loading_map_build", Stage = LoadStage.MapBuild, Text = LoadProgressMath.StageLabel(LoadStage.MapBuild), Map = "frontier", P = 0.10f / 0.7f * 0.45f },
                new { Name = "loading_map_attach", Stage = LoadStage.MapAttach, Text = LoadProgressMath.StageLabel(LoadStage.MapAttach), Map = "frontier", P = 0.82f },
            };

            foreach (var s in stages)
            {
                using (UiRig rig = NewRig(null, false))
                {
                    VisualElement root = MapLoadingScreen.Build(font);
                    rig.Doc.rootVisualElement.Add(root);
                    root.Q<Label>("load-stage").text = s.Text;
                    root.Q<Label>("load-map").text = string.IsNullOrEmpty(s.Map) ? string.Empty : "Bản đồ: " + s.Map;
                    root.Q<Label>("load-percent").text = LoadProgressMath.PercentText(s.P);
                    root.Q<VisualElement>("load-bar-fill").style.width = Length.Percent(s.P * 100f);
                    Capture(rig, s.Name);
                }
            }
        }

        private static void ShotKillcam(LoadedMap map)
        {
            double[] half = KillcamVehicleRig.HalfOf("tank");
            Vector3 sp = Spot(map);
            float gx = sp.x;
            float gz = sp.z;
            float gy = GroundY(map, gx, gz);

            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = "shots-tank";
            box.transform.position = new Vector3(gx, gy + (float)half[1], gz);
            box.transform.localScale = new Vector3((float)half[0] * 2f, (float)half[1] * 2f, (float)half[2] * 2f);
            box.transform.rotation = NetClient.WebToUnityRotation(0f);
            var mr = box.GetComponent<MeshRenderer>();
            var mat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = new Color(0.32f, 0.38f, 0.22f) };
            mr.sharedMaterial = mat;
            UnityEngine.Object.DestroyImmediate(box.GetComponent<Collider>());
            try
            {
                // Cùng điểm nhìn trong cả hai ảnh: 30 m theo hướng ngắm của xe.
                // Toạ độ web: x đảo dấu so với Unity (NetClient.WebToUnityPosition).
                Vector3 vWeb = new Vector3(-gx, gy, gz);
                V3 lookWeb = KillcamVehicleRig.LookWant(vWeb.x, vWeb.y, vWeb.z, 0, 0.0, half);
                Vector3 look = NetClient.WebToUnityPosition(lookWeb.X, lookWeb.Y, lookWeb.Z);

                // Trước: camera sát vai như người đi bộ (nằm trong thân xe).
                V3 shoulderWeb = KillcamView.CameraWant(vWeb.x, vWeb.y, vWeb.z, 0, KillcamView.EyeHeight(false, false));
                Vector3 shoulder = NetClient.WebToUnityPosition(shoulderWeb.X, shoulderWeb.Y, shoulderWeb.Z);
                Texture2D before = RenderWorld(shoulder, look, 70f);
                Save(before, "killcam_vehicle_before_shoulder_inside_hull");
                UnityEngine.Object.DestroyImmediate(before);

                // Sau: lùi ra sau/trên xe.
                V3 camWeb = KillcamVehicleRig.CameraWant(vWeb.x, vWeb.y, vWeb.z, 0, half);
                Vector3 cam = NetClient.WebToUnityPosition(camWeb.X, camWeb.Y, camWeb.Z);
                Texture2D after = RenderWorld(cam, look, 70f);
                Save(after, "killcam_vehicle_after_rig");
                UnityEngine.Object.DestroyImmediate(after);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(mat);
                UnityEngine.Object.DestroyImmediate(box);
            }
        }
    }
}
