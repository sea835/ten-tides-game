using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using TenTides.Account;
using TenTides.Core;
using TenTides.Game;
using TenTides.Input;
using TenTides.Localization;
using TenTides.Localization.Bridge;
using TenTides.Lobby;
using TenTides.Map;
using TenTides.UI;
using TenTides.UI.Battle;
using TenTides.UI.Settings;
using TenTides.Weapons;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using Debug = UnityEngine.Debug;

namespace TenTides.EditorTools.Shots
{
    /// <summary>
    /// Chụp ảnh U4 (song ngữ): sảnh, HUD, cửa hàng B, cài đặt ở vi và en, đếm chuỗi còn tiếng Việt khi en.
    /// Chạy ở Edit mode: <c>unity_exec.sh $PWD TenTides.EditorTools.Shots.LocShots.RunAll</c>. Không vào Play mode.
    /// Bộ dịch cây UI chạy tay (<see cref="UiTranslator.TranslateTree"/>) vì LocalizationRuntime chỉ chạy lúc Play.
    /// Ghi ảnh + loc.log + left_vi.txt (chuỗi còn tiếng Việt khi en) vào OutDir.
    /// </summary>
    public static class LocShots
    {
        public const string OutDir = "/private/tmp/claude-501/-Users-haingo-ten-tides-game/584dca68-44aa-413d-8d59-d12aad54e962/scratchpad/par3/loc/";
        private const int W = 1920;
        private const int H = 1080;
        private const string HudUxml = "Assets/UI/Hud/BattleHud.uxml";
        private const string LobbyUxml = "Assets/UI/Lobby/Lobby.uxml";
        private const string SettingsUxml = "Assets/UI/Settings/SettingsMenu.uxml";

        private static GameObject _lightGo;
        private static List<string> _log;
        private static List<string> _left;

        public static void RunAll()
        {
            Directory.CreateDirectory(OutDir);
            _log = new List<string>();
            _left = new List<string>();
            string oldLang = Loc.Language;
            string oldMeta = TenTides.Account.Meta.MetaText.Language;
            LocalizationBridge.Hook();
            WeaponTables tables = WeaponTables.LoadDefault();
            LoadedMap map = null;
            try
            {
                map = MapLoader.Load("frontier", 1u, null);
                Place();
                foreach (string lang in new[] { "vi", "en" })
                {
                    Loc.SetLanguage(lang, persist: false);
                    LocalizationBridge.Hook();
                    Step(lang + " lobby", () => ShotLobby(lang, map));
                    Step(lang + " hud", () => ShotHud(lang, tables, map));
                    Step(lang + " buy", () => ShotBuy(lang, tables, map));
                    Step(lang + " settings", () => ShotSettings(lang, map));
                }

                Step("perf", Measure);
            }
            finally
            {
                if (_lightGo != null) UnityEngine.Object.DestroyImmediate(_lightGo);
                map?.Dispose();
                Loc.SetLanguage(oldLang, persist: false);
                TenTides.Account.Meta.MetaText.Language = oldMeta;
                File.WriteAllLines(Path.Combine(OutDir, "loc.log"), _log);
                File.WriteAllLines(Path.Combine(OutDir, "left_vi.txt"), _left);
            }
        }

        private static void Step(string name, Action a)
        {
            try
            {
                a();
                _log.Add("OK " + name);
            }
            catch (Exception e)
            {
                _log.Add("FAIL " + name + ": " + e);
                Debug.LogException(e);
            }
        }

        // ---------------------------------------------------------------- cảnh 3D nền

        private static void Place()
        {
            _lightGo = new GameObject("loc-shots-sun");
            var l = _lightGo.AddComponent<Light>();
            l.type = LightType.Directional;
            l.intensity = 1.4f;
            l.color = new Color(1f, 0.96f, 0.88f);
            _lightGo.transform.rotation = Quaternion.Euler(48f, -30f, 0f);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.55f, 0.6f, 0.68f);
        }

        private static Vector3 Spot(LoadedMap map)
        {
            if (map.FlagsRoot != null && map.FlagsRoot.childCount > 0)
            {
                Vector3 p = map.FlagsRoot.GetChild(0).position;
                return new Vector3(p.x + 25f, 0f, p.z);
            }

            return Vector3.zero;
        }

        private static Texture2D RenderBackground(LoadedMap map)
        {
            Vector3 sp = Spot(map);
            float gy = map.Terrain != null ? map.Terrain.SampleHeight(new Vector3(sp.x, 0f, sp.z)) + map.Terrain.transform.position.y : 0f;
            var camGo = new GameObject("loc-shots-cam");
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32);
            try
            {
                Camera cam = camGo.AddComponent<Camera>();
                cam.transform.position = new Vector3(sp.x, gy + 1.7f, sp.z);
                cam.transform.LookAt(new Vector3(sp.x, gy + 1.5f, sp.z + 40f));
                cam.fieldOfView = 70f;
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

        // ---------------------------------------------------------------- khung UI Toolkit vào RenderTexture

        private sealed class UiRig : IDisposable
        {
            public GameObject Go;
            public UIDocument Doc;
            public PanelSettings Ps;
            public RenderTexture Rt;
            public HudView View;

            public VisualElement Root => Doc.rootVisualElement;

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

        private static UiRig NewRig(Texture2D background, string uxmlPath, bool withHud)
        {
            var rig = new UiRig();
            // Cần depth/stencil 24 bit: overflow:hidden và bo góc của UI Toolkit dùng stencil.
            rig.Rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32);
            rig.Ps = ScriptableObject.CreateInstance<PanelSettings>();
            rig.Ps.scaleMode = PanelScaleMode.ConstantPixelSize;
            rig.Ps.targetTexture = rig.Rt;
            rig.Ps.clearColor = true;
            rig.Ps.colorClearValue = new Color(0.07f, 0.075f, 0.063f, 1f);
            rig.Go = new GameObject("loc-shots-ui");
            rig.Doc = rig.Go.AddComponent<UIDocument>();
            rig.Doc.panelSettings = rig.Ps;
            var uxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(uxmlPath);
            if (uxml == null) throw new FileNotFoundException(uxmlPath);
            rig.Doc.visualTreeAsset = uxml;
            if (withHud)
            {
                rig.View = rig.Go.AddComponent<HudView>();
                var so = new SerializedObject(rig.View);
                so.FindProperty("uiDocument").objectReferenceValue = rig.Doc;
                so.FindProperty("hudLayout").objectReferenceValue = uxml;
                so.FindProperty("panelSettings").objectReferenceValue = rig.Ps;
                so.FindProperty("tickModelTimers").boolValue = false;
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            if (background != null)
            {
                var bg = new VisualElement { name = "shots-bg" };
                bg.style.position = Position.Absolute;
                bg.style.left = 0f;
                bg.style.right = 0f;
                bg.style.top = 0f;
                bg.style.bottom = 0f;
                bg.style.backgroundImage = new StyleBackground(Background.FromTexture2D(background));
                rig.Root.Insert(0, bg);
            }

            return rig;
        }

        private static void Pump()
        {
            Type t = typeof(UIDocument).Assembly.GetType("UnityEngine.UIElements.UIElementsRuntimeUtility");
            foreach (string name in new[] { "UpdatePanels", "RenderOffscreenPanels" })
            {
                MethodInfo m = t.GetMethod(name, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, null, Type.EmptyTypes, null);
                m.Invoke(null, null);
            }
        }

        /// <summary>Dịch cây (như LocalizationRuntime), đếm chuỗi còn tiếng Việt khi en, rồi chụp.</summary>
        private static void Capture(UiRig rig, string lang, string name)
        {
            for (int i = 0; i < 3; i++) Pump();
            UiTranslator.TranslateTree(rig.Root, force: true);
            UiTranslator.TranslateTree(rig.Root);
            for (int i = 0; i < 3; i++) Pump();
            if (lang == "en")
            {
                var found = new List<string>();
                UiTranslator.CollectVietnamese(rig.Root, found);
                _log.Add(lang + " " + name + ": còn tiếng Việt " + found.Count);
                foreach (string s in found) _left.Add(name + "\t" + s.Replace("\n", "\\n"));
            }

            IPanel panel = rig.Root.panel;
            Type t = typeof(UIDocument).Assembly.GetType("UnityEngine.UIElements.UIElementsRuntimeUtility");
            MethodInfo rp = t.GetMethod("RepaintPanel", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            for (int i = 0; i < 4; i++)
            {
                Pump();
                if (rp != null && panel != null)
                {
                    RenderTexture.active = rig.Rt;
                    rp.Invoke(null, new object[] { panel });
                }
            }

            Texture2D ui = ReadBack(rig.Rt);
            File.WriteAllBytes(Path.Combine(OutDir, lang + "_" + name + ".png"), ui.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(ui);
        }

        // ---------------------------------------------------------------- các màn

        private static void ShotLobby(string lang, LoadedMap map)
        {
            Texture2D bg = RenderBackground(map);
            AccountConfig.SetBaseUrl("http://127.0.0.1:9");
            using (UiRig rig = NewRig(bg, LobbyUxml, false))
            {
                var view = rig.Go.AddComponent<LobbyView>();
                var so = new SerializedObject(view);
                so.FindProperty("uiDocument").objectReferenceValue = rig.Doc;
                so.ApplyModifiedPropertiesWithoutUndo();
                typeof(LobbyView).GetMethod("Start", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(view, null);
                Pump();
                Capture(rig, lang, "lobby_entry");

                // Màn phòng: nút chọn chế độ/bản đồ/thời tiết do mã dựng; dòng động (tên người chơi, mã phòng) gán đúng khuôn của LobbyView.
                VisualElement root = rig.Root;
                root.Q<VisualElement>("entry-panel").style.display = DisplayStyle.None;
                VisualElement room = root.Q<VisualElement>("room-panel");
                room.style.display = DisplayStyle.Flex;
                root.Q<Button>("room-code").text = "Mã phòng  K7QP";
                root.Q<Label>("host-note").text = "Bạn là chủ phòng: chọn chế độ và cấu hình, rồi bấm Bắt đầu trận.";
                root.Q<Label>("player-title").text = "Người chơi (2 người, 1 máy)";
                var list = root.Q<VisualElement>("player-list");
                foreach (string row in new[] { "Hải · chủ phòng · bạn · Phe Xanh", "Lan · Phe Đỏ", "Chiến sĩ · máy · Phe Đỏ" })
                {
                    var l = new Label(row);
                    l.AddToClassList("lb-player");
                    list.Add(l);
                }

                root.Q<Button>("start-btn").text = "Bắt đầu trận";
                Capture(rig, lang, "lobby_room");
            }

            UnityEngine.Object.DestroyImmediate(bg);
        }

        private static HudModel NewModel(WeaponTables tables, string weaponId, bool war)
        {
            var m = new HudModel
            {
                IsAlive = true,
                Hp = 87f,
                MaxHp = 100f,
                IsWarMode = war,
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
                AliveCount = 37,
                Kills = 4,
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

        private static void ShotHud(string lang, WeaponTables tables, LoadedMap map)
        {
            Texture2D bg = RenderBackground(map);
            using (UiRig rig = NewRig(bg, HudUxml, true))
            {
                // Trận war: cờ, đang chiếm, tiểu đội, killfeed.
                HudModel m = NewModel(tables, "kar98k", true);
                m.Flags.Add(new FlagState { Id = "a", Name = "Cầu", Owner = TeamSide.Blue, Progress = 1f, WorldX = -80f, WorldZ = 40f, Radius = 20f });
                m.Flags.Add(new FlagState { Id = "b", Name = "Làng", Owner = TeamSide.None, Progress = 0.4f, WorldX = 10f, WorldZ = 120f, Radius = 20f });
                m.Flags.Add(new FlagState { Id = "c", Name = "Đồi", Owner = TeamSide.Red, Progress = 1f, WorldX = 90f, WorldZ = 200f, Radius = 20f });
                m.Capture = new CaptureState { Active = true, FlagId = "b", FlagName = "Làng", Owner = TeamSide.None, Progress = 0.4f, BlueCount = 2, RedCount = 1 };
                m.SquadTitle = "Tiểu đội";
                m.SquadMembers.Add(new SquadMemberState { Name = "Hải", RoleTag = "SL", Hp = 87f, Alive = true });
                m.SquadMembers.Add(new SquadMemberState { Name = "Lan", RoleTag = "MG", Hp = 40f, Alive = true });
                m.PushKill(new KillfeedEntry { KillerName = "Hải", VictimName = "Bot 7", WeaponLabel = "Kar98k", IsHeadshot = true, IsLocalInvolved = true });
                m.PushKill(new KillfeedEntry { KillerName = "Lan", VictimName = "Bot 2", WeaponLabel = "M416" });
                m.KillerBanner = default;
                rig.View.Bind(m);
                Pump();
                rig.View.Refresh();
                Capture(rig, lang, "hud_war");

                // Sinh tồn: số còn sống, hạ gục, vùng thu hẹp, ngoài vùng an toàn.
                HudModel s = NewModel(tables, "m416", false);
                s.ZoneShrinking = true;
                s.ZoneTimeLeftSeconds = 38f;
                s.OutsideZoneDistanceMeters = 42f;
                rig.View.Bind(s);
                Pump();
                rig.View.Refresh();
                Capture(rig, lang, "hud_survival");

                // Chuẩn bị.
                HudModel p = NewModel(tables, "m416", true);
                p.Phase = MatchPhase.Prep;
                p.TimeLeftSeconds = 24f;
                rig.View.Bind(p);
                Pump();
                rig.View.Refresh();
                Capture(rig, lang, "hud_prep");
            }

            UnityEngine.Object.DestroyImmediate(bg);
        }

        private static void ShotBuy(string lang, WeaponTables tables, LoadedMap map)
        {
            Texture2D bg = RenderBackground(map);
            using (UiRig rig = NewRig(bg, HudUxml, true))
            {
                HudModel m = NewModel(tables, "kar98k", true);
                rig.View.Bind(m);
                Pump();
                BuyMenuElement buy = rig.View.Overlays.Buy;
                buy.SetCatalog(BuyCatalog.Build(tables.Catalog, BattleShopController.AmmoList(tables)));
                buy.SetKit(new BuyKitView { Money = 3400, Armor = 1, Helmet = 0, Outfit = "woodland" });
                buy.Open();
                rig.View.Refresh();
                Capture(rig, lang, "buy_guns");

                buy.SetTab(BuyTab.Sights);
                rig.View.Refresh();
                Capture(rig, lang, "buy_sights");

                buy.SetTab(BuyTab.Gear);
                rig.View.Refresh();
                Capture(rig, lang, "buy_gear");

                buy.SetTab(BuyTab.Outfit);
                rig.View.Refresh();
                Capture(rig, lang, "buy_outfit");
            }

            UnityEngine.Object.DestroyImmediate(bg);
        }

        private static void ShotSettings(string lang, LoadedMap map)
        {
            Texture2D bg = RenderBackground(map);
            var input = new TenTidesInput();
            using (UiRig rig = NewRig(bg, SettingsUxml, false))
            {
                var go = new GameObject("loc-shots-settings");
                try
                {
                    var ctrl = go.AddComponent<SettingsMenuController>();
                    ctrl.BindRoot(rig.Root, input);
                    ctrl.Open();
                    foreach (SettingsTab tab in new[] { SettingsTab.General, SettingsTab.Controls, SettingsTab.Graphics, SettingsTab.Audio, SettingsTab.Keys, SettingsTab.Accessibility })
                    {
                        ctrl.SelectTab(tab);
                        Pump();
                        Capture(rig, lang, "settings_" + tab.ToString().ToLowerInvariant());
                    }
                }
                finally
                {
                    input.UI.Disable();
                    UnityEngine.Object.DestroyImmediate(input.asset);
                    UnityEngine.Object.DestroyImmediate(go);
                }
            }

            UnityEngine.Object.DestroyImmediate(bg);
        }

        // ---------------------------------------------------------------- khảo sát chuỗi cứng trong mã

        /// <summary>
        /// Duyệt mọi chuỗi C# có dấu tiếng Việt trong Assets/Scripts (trừ Editor, MetaText, VoiceText) và liệt kê chuỗi bảng chưa phủ
        /// (chuỗi nội suy $"..." quy về {0},{1}). Ghi survey_cs.txt. Chạy: <c>unity_exec.sh $PWD TenTides.EditorTools.Shots.LocShots.Survey</c>.
        /// </summary>
        public static void Survey()
        {
            Directory.CreateDirectory(OutDir);
            Loc.UseTable(null);
            LocIndex idx = Loc.Index;
            string root = Path.Combine(Application.dataPath, "Scripts");
            var lines = new List<string>();
            var perDir = new SortedDictionary<string, int[]>();
            var literal = new System.Text.RegularExpressions.Regex("(\\$?)\"((?:[^\"\\\\\\n]|\\\\.)*)\"");
            var braces = new System.Text.RegularExpressions.Regex("\\{[^{}]*\\}");
            foreach (string file in Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories))
            {
                string rel = file.Substring(root.Length + 1).Replace('\\', '/');
                if (rel.StartsWith("Editor/", StringComparison.Ordinal) || rel.Contains("/Editor/") || rel == "Account/Meta/MetaText.cs" || rel == "Voice/VoiceText.cs") continue;
                string top = rel.Contains("/") ? rel.Substring(0, rel.IndexOf('/')) : rel;
                string[] src = File.ReadAllLines(file);
                for (int i = 0; i < src.Length; i++)
                {
                    string line = src[i];
                    string trimmed = line.TrimStart();
                    if (trimmed.StartsWith("//", StringComparison.Ordinal)) continue;
                    foreach (System.Text.RegularExpressions.Match m in literal.Matches(line))
                    {
                        string text = m.Groups[2].Value;
                        if (!Loc.LooksVietnamese(text)) continue;
                        int n = 0;
                        if (m.Groups[1].Value == "$") text = braces.Replace(text, _ => "{" + (n++) + "}");
                        text = text.Replace("\\\"", "\"").Replace("\\n", "\n");
                        bool covered = idx.TemplateByVi(text, Loc.En) != null;
                        if (!covered)
                        {
                            string en = idx.Translate(text, Loc.En);
                            covered = !Loc.LooksVietnamese(en);
                        }

                        if (!perDir.TryGetValue(top, out int[] c)) perDir[top] = c = new int[2];
                        c[0]++;
                        if (covered) { c[1]++; continue; }
                        lines.Add(rel + ":" + (i + 1) + "\t" + text);
                    }
                }
            }

            var head = new List<string> { "# thư mục: số chuỗi có dấu tiếng Việt / số chuỗi bảng đã phủ" };
            foreach (var kv in perDir) head.Add(kv.Key + ": " + kv.Value[0] + " / " + kv.Value[1]);
            head.Add("# chưa phủ:");
            head.AddRange(lines);
            File.WriteAllLines(Path.Combine(OutDir, "survey_cs.txt"), head);
        }

        // ---------------------------------------------------------------- chi phí quét

        /// <summary>Đo thời gian một lượt quét trên cây lớn (HUD + cửa hàng B mở + cài đặt + sảnh gộp một gốc), ở en.</summary>
        private static void Measure()
        {
            Loc.SetLanguage("en", persist: false);
            var root = new VisualElement();
            foreach (string p in new[] { HudUxml, LobbyUxml, SettingsUxml, "Assets/UI/Hud/CommsHud.uxml", "Assets/UI/Hud/StreakHud.uxml", "Assets/UI/Hud/NavalHud.uxml", "Assets/UI/Hud/AirHud.uxml", "Assets/UI/Hud/GadgetHud.uxml" })
            {
                var asset = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(p);
                if (asset != null) asset.CloneTree(root);
            }

            UiTranslator.TranslateTree(root, force: true);
            int visited = UiTranslator.Visited;
            var sw = Stopwatch.StartNew();
            const int runs = 200;
            for (int i = 0; i < runs; i++) UiTranslator.TranslateTree(root);
            sw.Stop();
            long alloc0 = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 50; i++) UiTranslator.TranslateTree(root);
            long alloc = GC.GetAllocatedBytesForCurrentThread() - alloc0;
            _log.Add("perf: " + visited + " phần tử, quét trọn cây " + (sw.Elapsed.TotalMilliseconds / runs).ToString("F3") + " ms/lượt (nguội, không đổi gì), cấp phát " + alloc + " byte / 50 lượt");

            // Chữ đổi mỗi khung (đồng hồ HUD): chi phí nhận diện chuỗi mới.
            var timer = new Label("Vùng thu hẹp sau 1s");
            root.Add(timer);
            sw.Restart();
            for (int i = 0; i < 2000; i++)
            {
                timer.text = "Vùng thu hẹp sau " + i + "s";
                UiTranslator.TranslateTree(timer);
            }

            sw.Stop();
            _log.Add("perf: chữ có số đổi mỗi khung: " + (sw.Elapsed.TotalMilliseconds / 2000).ToString("F4") + " ms/lần nhận diện+dịch");
        }
    }
}
