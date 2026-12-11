// Ảnh trước/sau cho việc UI-GAME-META (wave M): giao diện ngoài trận kiểu tactical + bảng điểm Tab một nguồn.
// Chạy ở Edit mode, không vào Play mode:
//   unity_exec.sh $PWD TenTides.EditorTools.Shots.UiMetaShots.RunBefore   (hoặc RunAfter)
// Mỗi màn chụp 1920×1080 và 1280×720, tiếng Việt và tiếng Anh, ghi vào <OutRoot>/<phase>/. shots.log ghi OK/FAIL từng bước.
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using TenTides.Account;
using TenTides.Account.Meta;
using TenTides.Account.Meta.Gunsmith;
using TenTides.CommsView;
using TenTides.Core.Protocol;
using TenTides.Input;
using TenTides.Localization;
using TenTides.Lobby;
using TenTides.UI;
using TenTides.UI.Battle;
using TenTides.UI.Settings;
using TenTides.Weapons;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace TenTides.EditorTools.Shots
{
    public static class UiMetaShots
    {
        public const string OutRoot = "/Users/haingo/tt-work/orch/wave-m/ui-game-meta/";
        private const string PanelAsset = "Assets/UI/Hud/BattleHudPanelSettings.asset";
        private const string HudUxml = "Assets/UI/Hud/BattleHud.uxml";
        private const string CommsUxml = "Assets/UI/Hud/CommsHud.uxml";
        private const string LobbyUxml = "Assets/UI/Lobby/Lobby.uxml";
        private const string SettingsUxml = "Assets/UI/Settings/SettingsMenu.uxml";

        private static readonly int[][] Sizes = { new[] { 1920, 1080 }, new[] { 1280, 720 } };
        private static readonly List<string> Log = new List<string>();
        private static string _dir;

        public static void RunBefore() => Run("before");

        public static void RunAfter() => Run("after");

        private static void Run(string phase)
        {
            _dir = Path.Combine(OutRoot, phase);
            Directory.CreateDirectory(_dir);
            Log.Clear();
            string prevLang = Loc.Language;
            WeaponTables tables = WeaponTables.LoadDefault();
            Texture2D hudBg = FieldBackground(1920, 1080);
            HudView.TacticalAnimations = false;
            UsePendingStrings();
            try
            {
                foreach (int[] size in Sizes)
                {
                    foreach (string lang in new[] { Loc.Vi, Loc.En })
                    {
                        Loc.SetLanguage(lang, persist: false);
                        MetaText.Language = lang;
                        string tag = lang + "_" + size[0] + "x" + size[1];
                        int w = size[0], h = size[1];
                        Step("lobby_entry " + tag, () => ShotLobby(w, h, tag, false));
                        Step("lobby_room " + tag, () => ShotLobby(w, h, tag, true));
                        Step("loading " + tag, () => ShotLoading(w, h, tag));
                        Step("buy " + tag, () => ShotBuy(hudBg, w, h, tag, tables));
                        Step("settings " + tag, () => ShotSettings(w, h, tag));
                        Step("meta " + tag, () => ShotMeta(w, h, tag));
                        Step("scoreboard " + tag, () => ShotScoreboard(hudBg, w, h, tag, true));
                        if (w == 1920) Step("scoreboard_overlap " + tag, () => ShotScoreboard(hudBg, w, h, tag, false));
                        Step("hud_flags " + tag, () => ShotHudFlags(hudBg, w, h, tag));
                    }
                }
            }
            finally
            {
                Loc.SetLanguage(prevLang, persist: false);
                Loc.UseTable(null);
                ScoreboardGate.Reset();
                MetaText.Language = "vi";
                HudView.TacticalAnimations = true;
                if (hudBg != null) Object.DestroyImmediate(hudBg);
                File.WriteAllLines(Path.Combine(_dir, "shots.log"), Log);
            }
        }

        /// <summary>Nạp strings.csv + pending/ui-game-meta.csv vào Loc để ảnh en có chuỗi mới trước khi người gộp nhập bảng.</summary>
        private static void UsePendingStrings()
        {
            string loc = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Localization"));
            var entries = new List<LocEntry>();
            entries.AddRange(CsvReader.ParseEntries(File.ReadAllText(Path.Combine(loc, "strings.csv"))));
            string pending = Path.Combine(loc, "pending", "ui-game-meta.csv");
            if (File.Exists(pending)) entries.AddRange(CsvReader.ParseEntries(File.ReadAllText(pending)));
            Loc.UseTable(LocalizationTable.Create(entries));
        }

        private static void Step(string name, Action a)
        {
            try
            {
                a();
                Log.Add("OK " + name);
            }
            catch (Exception e)
            {
                Log.Add("FAIL " + name + ": " + e);
                Debug.LogException(e);
            }
        }

        // ---------------------------------------------------------------- khung chụp

        private sealed class Rig : IDisposable
        {
            public int W, H;
            public RenderTexture Rt;
            public readonly List<PanelSettings> Settings = new List<PanelSettings>();
            public readonly List<GameObject> Objects = new List<GameObject>();
            public readonly List<UIDocument> Docs = new List<UIDocument>();
            public HudView View;
            public UIDocument Doc => Docs[0];
            public VisualElement Root => Docs[0].rootVisualElement;

            public void Dispose()
            {
                foreach (GameObject go in Objects) if (go != null) Object.DestroyImmediate(go);
                foreach (PanelSettings ps in Settings) if (ps != null) Object.DestroyImmediate(ps);
                if (Rt != null)
                {
                    Rt.Release();
                    Object.DestroyImmediate(Rt);
                }
            }
        }

        private static Rig NewRig(int w, int h, string uxmlPath, Texture2D background, bool withHud, Color? clear = null)
        {
            var rig = new Rig { W = w, H = h };
            rig.Rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
            rig.Rt.Create();
            AddDoc(rig, uxmlPath, true, clear ?? new Color(0.043f, 0.055f, 0.067f, 1f), withHud, 0);
            if (background != null)
            {
                var bg = new VisualElement { name = "shots-bg", pickingMode = PickingMode.Ignore };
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

        private static UIDocument AddDoc(Rig rig, string uxmlPath, bool clear, Color clearColor, bool withHud, int sorting)
        {
            PanelSettings baseSettings = AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelAsset);
            PanelSettings ps = baseSettings != null ? Object.Instantiate(baseSettings) : ScriptableObject.CreateInstance<PanelSettings>();
            ps.targetTexture = rig.Rt;
            ps.clearColor = clear;
            ps.colorClearValue = clearColor;
            ps.sortingOrder = sorting;
            ps.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            ps.referenceResolution = new Vector2Int(1920, 1080);
            ps.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            ps.match = 0.5f;
            rig.Settings.Add(ps);
            var go = new GameObject("uimeta-shots-ui-" + sorting);
            rig.Objects.Add(go);
            UIDocument doc = go.AddComponent<UIDocument>();
            doc.panelSettings = ps;
            var uxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(uxmlPath);
            if (uxml == null) throw new FileNotFoundException(uxmlPath);
            doc.visualTreeAsset = uxml;
            rig.Docs.Add(doc);
            if (withHud)
            {
                rig.View = go.AddComponent<HudView>();
                var so = new SerializedObject(rig.View);
                so.FindProperty("uiDocument").objectReferenceValue = doc;
                so.FindProperty("hudLayout").objectReferenceValue = uxml;
                so.FindProperty("panelSettings").objectReferenceValue = ps;
                so.FindProperty("tickModelTimers").boolValue = false;
                so.ApplyModifiedPropertiesWithoutUndo();
                rig.View.EnsureInitialized();
                VisualElement match = doc.rootVisualElement.Q<VisualElement>("match-root");
                VisualElement hud = doc.rootVisualElement.Q<VisualElement>("hud-root");
                if (match != null && hud != null) match.style.unityFontDefinition = hud.style.unityFontDefinition;
            }

            return doc;
        }

        private static readonly Type Runtime = typeof(UIDocument).Assembly.GetType("UnityEngine.UIElements.UIElementsRuntimeUtility");

        private static void Pump()
        {
            foreach (string name in new[] { "UpdatePanels", "RenderOffscreenPanels" })
            {
                MethodInfo m = Runtime?.GetMethod(name, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, null, Type.EmptyTypes, null);
                m?.Invoke(null, null);
            }
        }

        private static void Capture(Rig rig, string name)
        {
            foreach (UIDocument d in rig.Docs) UiTranslator.TranslateTree(d.rootVisualElement, force: true);
            for (int i = 0; i < 3; i++) Pump();
            var over = new List<string>();
            int overflow = 0;
            foreach (UIDocument d in rig.Docs) overflow += TextFit.FindOverflow(d.rootVisualElement, over, 6);
            Log.Add("  tràn chữ " + name + ": " + overflow + (overflow > 0 ? " | " + string.Join(" ; ", over) : ""));
            MethodInfo rp = Runtime?.GetMethod("RepaintPanel", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            for (int i = 0; i < 4; i++)
            {
                Pump();
                if (rp == null) continue;
                // Panel có sortingOrder thấp vẽ trước (xoá nền), panel cao vẽ chồng lên: đúng thứ tự trong game.
                foreach (UIDocument d in rig.Docs)
                {
                    IPanel panel = d.rootVisualElement?.panel;
                    if (panel == null) continue;
                    RenderTexture.active = rig.Rt;
                    rp.Invoke(null, new object[] { panel });
                }
            }

            WritePng(rig.Rt, Path.Combine(_dir, name + ".png"));
        }

        private static void WritePng(RenderTexture rt, string path)
        {
            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
        }

        /// <summary>Nền giả cảnh ngoài trời (trời nhạt, mặt đất xám xanh có nhiễu) cho ảnh HUD.</summary>
        private static Texture2D FieldBackground(int w, int h)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            var px = new Color32[w * h];
            var rnd = new System.Random(11);
            for (int y = 0; y < h; y++)
            {
                float t = (float)y / h;
                for (int x = 0; x < w; x++)
                {
                    float n = (float)rnd.NextDouble() * 0.03f;
                    Color c = t > 0.5f
                        ? Color.Lerp(new Color(0.70f, 0.82f, 0.94f), new Color(0.45f, 0.62f, 0.85f), (t - 0.5f) * 2f)
                        : Color.Lerp(new Color(0.33f, 0.38f, 0.27f), new Color(0.52f, 0.56f, 0.42f), t * 2f);
                    px[y * w + x] = new Color(c.r - n, c.g - n, c.b - n, 1f);
                }
            }

            tex.SetPixels32(px);
            tex.Apply();
            return tex;
        }

        // ---------------------------------------------------------------- sảnh

        private static void ShotLobby(int w, int h, string tag, bool room)
        {
            using (Rig rig = NewRig(w, h, LobbyUxml, null, false))
            {
                VisualElement root = rig.Root;
                MetaUi.ApplyStyle(root);
                LobbyTactical.Decorate(root);
                root.Q<VisualElement>("entry-panel").style.display = room ? DisplayStyle.None : DisplayStyle.Flex;
                if (!room)
                {
                    var name = root.Q<TextField>("name-input");
                    name.value = "Hải Đăng";
                    FakeAccountServer server = FakeAccountServer.Sample();
                    using (AccountLobbyBinder.Attach(root, name, server.SignedInSession(), autoStart: false))
                    {
                        Capture(rig, (room ? "lobby_room_" : "lobby_entry_") + tag);
                    }

                    return;
                }

                LobbyTactical.PopulatePreview(root);
                Capture(rig, "lobby_room_" + tag);
            }
        }

        // ---------------------------------------------------------------- màn tải

        private static void ShotLoading(int w, int h, string tag)
        {
            using (Rig rig = NewRig(w, h, LobbyUxml, null, false))
            {
                rig.Root.Q<VisualElement>("lobby-root").style.display = DisplayStyle.None;
                Font font = Font.CreateDynamicFontFromOSFont(new[] { "Helvetica Neue", "Arial" }, 14);
                VisualElement load = MapLoadingScreen.Build(font);
                rig.Root.Add(load);
                load.Q<Label>("load-map").text = Loc.Tr("Bản đồ: {0}", "alamein");
                load.Q<Label>("load-stage").text = Loc.Tr("Đang chuẩn bị trận…");
                load.Q<Label>("load-percent").text = "62%";
                load.Q<VisualElement>("load-bar-fill").style.width = Length.Percent(62f);
                Capture(rig, "loading_" + tag);
                Object.DestroyImmediate(font);
            }
        }

        // ---------------------------------------------------------------- cửa hàng B

        private static void ShotBuy(Texture2D bg, int w, int h, string tag, WeaponTables tables)
        {
            using (Rig rig = NewRig(w, h, HudUxml, bg, true))
            {
                rig.View.Bind(SampleModel());
                Pump();
                BuyMenuElement buy = rig.View.Overlays.Buy;
                buy.SetCatalog(BuyCatalog.Build(tables.Catalog, BattleShopController.AmmoList(tables)));
                buy.SetKit(new BuyKitView { Money = 3400, Armor = 1, Helmet = 0, Outfit = "woodland" });
                buy.Open();
                rig.View.Refresh();
                Capture(rig, "buy_guns_" + tag);
                buy.SetTab(BuyTab.Gear);
                rig.View.Refresh();
                Capture(rig, "buy_gear_" + tag);
            }
        }

        // ---------------------------------------------------------------- cài đặt

        private static void ShotSettings(int w, int h, string tag)
        {
            var input = new TenTidesInput();
            using (Rig rig = NewRig(w, h, SettingsUxml, null, false))
            {
                var go = new GameObject("uimeta-shots-settings");
                try
                {
                    var ctrl = go.AddComponent<SettingsMenuController>();
                    ctrl.BindRoot(rig.Root, input);
                    ctrl.Open();
                    foreach (SettingsTab tab in new[] { SettingsTab.Controls, SettingsTab.Keys, SettingsTab.General })
                    {
                        ctrl.SelectTab(tab);
                        Pump();
                        Capture(rig, "settings_" + tab.ToString().ToLowerInvariant() + "_" + tag);
                    }
                }
                finally
                {
                    input.UI.Disable();
                    Object.DestroyImmediate(input.asset);
                    Object.DestroyImmediate(go);
                }
            }
        }

        // ---------------------------------------------------------------- Gacha, kho skin, Gunsmith, hồ sơ

        private static void ShotMeta(int w, int h, string tag)
        {
            GunsmithBootstrap.Register();
            GunPreview3D.AllowProceduralInEditMode = true;
            GunsmithBootstrap.DatabaseOverride = AssetDatabase.LoadAssetAtPath<WeaponDatabase>("Assets/Prefabs/Weapons/WeaponDatabase.asset");
            FakeAccountServer server = FakeAccountServer.Sample();
            AccountSession session = server.SignedInSession();
            using (Rig rig = NewRig(w, h, LobbyUxml, null, false))
            {
                VisualElement root = rig.Root;
                LobbyTactical.Decorate(root);
                root.Q<VisualElement>("entry-panel").style.display = DisplayStyle.Flex;
                TextField name = root.Q<TextField>("name-input");
                using (AccountLobbyBinder binder = AccountLobbyBinder.Attach(root, name, session, autoStart: false))
                {
                    MetaLobbyBinder meta = binder.MetaBinder;
                    binder.Panel.Open();
                    Capture(rig, "account_panel_" + tag);

                    meta.OpenGacha();
                    Capture(rig, "gacha_roll_" + tag);
                    meta.Gacha.SelectTab(GachaTab.Inventory);
                    meta.Gacha.SelectWeapon("m416");
                    Capture(rig, "inventory_m416_" + tag);
                    meta.Gacha.Close();

                    meta.OpenRecord();
                    Capture(rig, "record_ranks_" + tag);
                    meta.Record.SelectTab(RecordTab.Cards);
                    Capture(rig, "record_cards_" + tag);
                    meta.Record.Close();

                    meta.OpenGunsmith();
                    var gs = (GunsmithScreen)meta.GunsmithScreen;
                    gs.Preview?.Tick(0f, false);
                    Capture(rig, "gunsmith_m416_" + tag);
                    gs.Close();
                }
            }
        }

        // ---------------------------------------------------------------- bảng điểm Tab

        private static readonly string[] Names =
        {
            "Hải Đăng", "Lan Bắn Tỉa", "Hùng Quân Nhu", "Minh Anh", "Tú Kỹ Thuật", "Bảo Trâm", "Quốc Huy", "Thu Hà",
            "Đức Anh", "Phương Linh", "Gia Bảo", "Ngọc Mai", "Văn Khoa", "Thanh Tùng", "Mỹ Duyên", "Bot Alpha",
        };

        private static readonly string[] Classes = { "Đột Kích", "Trinh Sát", "Yểm Trợ", "Công Binh" };
        private static readonly string[] RoleTags = { "A", "R", "S", "E" };

        /// <summary>Bảng điểm Tab với 2×16 lính. Trước: bảng của MatchFlow và bảng Comms hiện cùng lúc (chồng nhau).</summary>
        private static void ShotScoreboard(Texture2D bg, int w, int h, string tag, bool unified)
        {
            using (Rig rig = NewRig(w, h, HudUxml, bg, true))
            {
                rig.View.Bind(SampleModel());
                Pump();
                VisualElement match = rig.Root.Q<VisualElement>("match-root");
                VisualElement panel = match.Q<VisualElement>("match-score");
                panel.RemoveFromClassList("m-hide");
                panel.style.display = DisplayStyle.Flex;
                var rows = new List<ScoreboardRowData>();
                var commsBlue = new List<TenTides.CommsView.ScoreboardRow>();
                var commsRed = new List<TenTides.CommsView.ScoreboardRow>();
                for (int t = 0; t < 2; t++)
                {
                    string team = t == 0 ? "blue" : "red";
                    for (int i = 0; i < 16; i++)
                    {
                        bool me = t == 0 && i == 3;
                        int kills = Math.Max(0, 18 - i - t * 2 + (i % 3));
                        int deaths = 2 + (i * 5 + t) % 7;
                        bool alive = (i * 7 + t * 3) % 5 != 0;
                        bool bot = i == 15;
                        string id = team[0] + "" + i;
                        string display = Names[i] + (me ? Loc.Tr(" (bạn)") : "");
                        rows.Add(new ScoreboardRowData
                        {
                            HasStats = true,
                            Deaths = deaths,
                            Score = kills * 100 + (i % 4) * 50,
                            PingMs = bot ? -1 : 18 + (i * 13) % 90,
                            Bot = bot,
                            Id = id,
                            Name = display,
                            Team = team,
                            ClassName = Loc.Tr(Classes[i % 4]),
                            Kills = kills,
                            Alive = alive,
                            IsMe = me,
                            Rank = bot ? 0 : 3 + (i * 2 + t) % 28,
                            StatusText = alive ? Loc.Tr("còn sống") : Loc.Tr("đã gục"),
                        });
                        var cr = new TenTides.CommsView.ScoreboardRow
                        {
                            Id = id, Name = Names[i], Team = team, RoleTag = RoleTags[i % 4], Kills = kills, Deaths = deaths,
                            Score = kills * 100 + (i % 4) * 50, PingMs = bot ? -1 : 18 + (i * 13) % 90, Alive = alive, Bot = bot, IsMe = me,
                        };
                        (t == 0 ? commsBlue : commsRed).Add(cr);
                    }
                }

                ScoreboardView.Build(match.Q<VisualElement>("score-body"), rows, true, s => s == "blue" ? Loc.Tr("Phe Xanh") : Loc.Tr("Phe Đỏ"));
                Label meta = match.Q<Label>("score-meta");
                if (meta != null) meta.text = (Loc.Tr("Chiến trường 50 vs 50") + "  ·  12:25").ToUpperInvariant();
                // unified: MatchFlow đã đăng ký bảng chính → bảng Comms bị chặn (1 bảng). Không đăng ký: tái hiện lỗi cũ (2 bảng chồng nhau).
                if (unified) ScoreboardGate.RegisterPrimary();
                try
                {
                    AttachCommsOverlay(rig, commsBlue, commsRed);
                    Capture(rig, (unified ? "scoreboard_" : "scoreboard_overlap_legacy_") + tag);
                }
                finally
                {
                    ScoreboardGate.Reset();
                }
            }
        }

        private static void AttachCommsOverlay(Rig rig, List<TenTides.CommsView.ScoreboardRow> blue, List<TenTides.CommsView.ScoreboardRow> red)
        {
            UIDocument doc = AddDoc(rig, CommsUxml, false, Color.clear, false, 10);
            var go = rig.Objects[rig.Objects.Count - 1];
            var ctrl = go.AddComponent<CommsHudController>();
            ctrl.BindRoot(doc.rootVisualElement);
            var snap = new CommsHudSnapshot();
            snap.Scoreboard.Visible = true;
            snap.Scoreboard.IsTeamMode = true;
            snap.Scoreboard.ModeLabel = "Chiến trường 50 vs 50";
            snap.Scoreboard.TimeLeftSeconds = 745;
            snap.Scoreboard.BlueTickets = 264;
            snap.Scoreboard.RedTickets = 238;
            snap.Scoreboard.BlueAlive = 12;
            snap.Scoreboard.RedAlive = 13;
            snap.Scoreboard.BlueRows.AddRange(blue);
            snap.Scoreboard.RedRows.AddRange(red);
            ctrl.SetSnapshot(snap);
            ctrl.Refresh();
        }

        // ---------------------------------------------------------------- HUD có thanh cờ

        private static void ShotHudFlags(Texture2D bg, int w, int h, string tag)
        {
            using (Rig rig = NewRig(w, h, HudUxml, bg, true))
            {
                rig.View.Bind(SampleModel());
                Pump();
                rig.View.Refresh();
                Capture(rig, "hud_flags_" + tag);
            }
        }

        private static HudModel SampleModel()
        {
            var m = new HudModel
            {
                IsAlive = true,
                Hp = 78f,
                MaxHp = 100f,
                ArmorLevel = 2,
                ArmorRatio = 0.72f,
                HelmetLevel = 3,
                HelmetRatio = 0.9f,
                FragCount = 2,
                SmokeCount = 1,
                BandageCount = 3,
                Money = 2450,
                WeaponName = "M416",
                FireMode = FireMode.Auto,
                AmmoTypeName = "5.56mm",
                MagAmmo = 24,
                MagCapacity = 30,
                ReserveAmmo = 120,
                FovDeg = 70f,
                IsFirstPerson = true,
                CompassYawRad = -35f * Mathf.Deg2Rad,
                IsWarMode = true,
                Phase = MatchPhase.Battle,
                MySide = TeamSide.Blue,
                TicketsBlue = 264,
                TicketsRed = 238,
                MaxTickets = 300,
                TimeLeftSeconds = 745f,
                MapHalfSize = 512f,
                MinimapSpan = 380f,
            };
            m.WeaponSlots[0] = new WeaponSlotData { Label = "M416 · Red Dot", Mag = 30, IsActive = true };
            string[] ids = { "A", "B", "C", "D", "E", "F", "G" };
            for (int i = 0; i < ids.Length; i++)
            {
                TeamSide owner = i < 2 ? TeamSide.Blue : i < 3 ? TeamSide.None : TeamSide.Red;
                m.Flags.Add(new FlagState { Id = ids[i], Name = "Cứ điểm " + ids[i], Owner = owner, Progress = owner == TeamSide.None ? 0.4f : owner == TeamSide.Blue ? 1f : -1f, WorldX = -120f + i * 40f, WorldZ = (i % 3) * 30f - 30f, Radius = 24f });
            }

            m.MarkMinimapDirty();
            return m;
        }
    }
}
