using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using TenTides.Account.Meta;
using TenTides.Core.Protocol;
using TenTides.Localization;
using TenTides.Map;
using TenTides.UI;
using TenTides.UI.Battle;
using TenTides.Weapons;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace TenTides.EditorTools.Shots
{
    /// <summary>
    /// Ảnh trước/sau cho việc UI-GAME-HUD (HUD kiểu tactical FPS), chạy ở Edit mode:
    /// <c>unity_exec.sh $PWD TenTides.EditorTools.Shots.TacticalHudShots.RunAfter</c> (hoặc RunBefore).
    /// HUD thật (BattleHud.uxml + HudView, PanelSettings của trận) vẽ vào RenderTexture trên nền bản đồ frontier hoặc nền tuyết sáng.
    /// Ảnh: HUD đầy đủ (ngày, nền sáng), máu thấp + hết đạn, bảng điểm Tab, menu mua B, màn cuối trận, dòng lên quân hàm; vi và en.
    /// </summary>
    public static class TacticalHudShots
    {
        public const string OutRoot = "/Users/haingo/tt-work/orch/wave-k/ui-game-hud/";
        private const string HudUxml = "Assets/UI/Hud/BattleHud.uxml";
        private const string PanelAsset = "Assets/UI/Hud/BattleHudPanelSettings.asset";

        private static string _dir;
        private static GameObject _sun;
        private static readonly List<string> Log = new List<string>();

        public static void RunBefore() => Run("before");

        public static void RunAfter() => Run("after");

        private static void Run(string phase)
        {
            _dir = Path.Combine(OutRoot, phase);
            Directory.CreateDirectory(_dir);
            Log.Clear();
            string prevLang = Loc.Language;
            LoadedMap map = null;
            WeaponTables tables = WeaponTables.LoadDefault();
            HudView.TacticalAnimations = false;
            try
            {
                _sun = new GameObject("tac-shots-sun");
                var l = _sun.AddComponent<Light>();
                l.type = LightType.Directional;
                l.intensity = 1.4f;
                l.color = new Color(1f, 0.96f, 0.88f);
                _sun.transform.rotation = Quaternion.Euler(48f, -30f, 0f);
                RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
                RenderSettings.ambientLight = new Color(0.55f, 0.6f, 0.68f);
                map = MapLoader.Load("frontier", 1u, null);
                Texture2D day = DayBackground(map, 1920, 1080);
                Texture2D snow = SnowBackground(1920, 1080);
                Texture2D day720 = DayBackground(map, 1280, 720);
                foreach (string lang in new[] { Loc.Vi, Loc.En })
                {
                    Loc.SetLanguage(lang, persist: false);
                    MetaText.Language = lang;
                    Step("hud_day_" + lang, () => ShotHud(day, "hud_day_" + lang, tables, false));
                    Step("hud_snow_" + lang, () => ShotHud(snow, "hud_snow_" + lang, tables, false));
                    Step("hud_lowhp_" + lang, () => ShotHud(day, "hud_lowhp_empty_" + lang, tables, true));
                    Step("scoreboard_" + lang, () => ShotScoreboard(day, "scoreboard_" + lang));
                    Step("buy_" + lang, () => ShotBuy(day, "buy_menu_" + lang, tables));
                    Step("summary_" + lang, () => ShotSummary("summary_" + lang));
                    Step("rankup_" + lang, () => ShotRankUp(snow, "rankup_" + lang, tables));
                }

                Loc.SetLanguage(Loc.Vi, persist: false);
                MetaText.Language = Loc.Vi;
                Step("hud_720", () => ShotHud(day720, "hud_day_vi_1280x720", tables, false, 1280, 720));
                Step("reloading", () => ShotHud(snow, "hud_snow_reloading_vi", tables, false, 1920, 1080, m => { m.IsReloading = true; m.MagAmmo = 3; }));
                Step("palette", () =>
                {
                    // HudPalette.Apply (đường C# của agent trợ năng): xanh dương / cam.
                    var set = PaletteSet.Default();
                    set.Friend = new Color32(96, 176, 255, 255);
                    set.Enemy = new Color32(255, 170, 64, 255);
                    HudPalette.Apply(set);
                    try { ShotHud(day, "hud_day_palette_applied_vi", tables, false); }
                    finally { HudPalette.Reset(); }
                });
                UnityEngine.Object.DestroyImmediate(day);
                UnityEngine.Object.DestroyImmediate(snow);
                UnityEngine.Object.DestroyImmediate(day720);
            }
            finally
            {
                Loc.SetLanguage(prevLang, persist: false);
                MetaText.Language = "vi";
                HudView.TacticalAnimations = true;
                HudPalette.Reset();
                if (_sun != null) UnityEngine.Object.DestroyImmediate(_sun);
                map?.Dispose();
                File.WriteAllLines(Path.Combine(_dir, "shots.log"), Log);
            }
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

        // ---------------------------------------------------------------- nền

        private static Texture2D DayBackground(LoadedMap map, int w, int h)
        {
            Vector3 sp = map.FlagsRoot != null && map.FlagsRoot.childCount > 0
                ? map.FlagsRoot.GetChild(0).position + new Vector3(25f, 0f, 0f)
                : Vector3.zero;
            float gy = map.Terrain != null ? map.Terrain.SampleHeight(new Vector3(sp.x, 0f, sp.z)) + map.Terrain.transform.position.y : 0f;
            var camGo = new GameObject("tac-shots-cam");
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
            try
            {
                Camera cam = camGo.AddComponent<Camera>();
                cam.transform.position = new Vector3(sp.x, gy + 1.7f, sp.z);
                cam.transform.LookAt(new Vector3(sp.x, gy + 3.2f, sp.z + 40f));
                cam.fieldOfView = 70f;
                cam.nearClipPlane = 0.1f;
                cam.farClipPlane = 1500f;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.62f, 0.77f, 0.93f);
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

        /// <summary>Nền xấu nhất cho chữ: tuyết gần trắng, trời nhạt ở trên (mô phỏng map tuyết giữa trưa).</summary>
        private static Texture2D SnowBackground(int w, int h)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            var px = new Color32[w * h];
            var rnd = new System.Random(7);
            for (int y = 0; y < h; y++)
            {
                float t = (float)y / h; // 0 = đáy
                for (int x = 0; x < w; x++)
                {
                    float n = (float)rnd.NextDouble() * 0.03f;
                    float v = t > 0.55f ? Mathf.Lerp(0.86f, 0.80f, (t - 0.55f) / 0.45f) : Mathf.Lerp(0.95f, 0.90f, t / 0.55f);
                    float b = t > 0.55f ? v + 0.10f : v + 0.02f;
                    px[y * w + x] = new Color(v - n, v + 0.01f - n, Mathf.Min(1f, b) - n, 1f);
                }
            }

            tex.SetPixels32(px);
            tex.Apply();
            return tex;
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

        // ---------------------------------------------------------------- khung UI

        private sealed class Rig : IDisposable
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

        private static Rig NewRig(Texture2D background, int w = 1920, int h = 1080)
        {
            var rig = new Rig();
            rig.Rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
            rig.Rt.Create();
            PanelSettings baseSettings = AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelAsset);
            rig.Ps = baseSettings != null ? UnityEngine.Object.Instantiate(baseSettings) : ScriptableObject.CreateInstance<PanelSettings>();
            rig.Ps.targetTexture = rig.Rt;
            rig.Ps.clearColor = true;
            rig.Ps.colorClearValue = new Color(0f, 0f, 0f, 1f);
            rig.Go = new GameObject("tac-shots-ui");
            rig.Doc = rig.Go.AddComponent<UIDocument>();
            rig.Doc.panelSettings = rig.Ps;
            var uxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(HudUxml);
            rig.Doc.visualTreeAsset = uxml;
            rig.View = rig.Go.AddComponent<HudView>();
            var so = new SerializedObject(rig.View);
            so.FindProperty("uiDocument").objectReferenceValue = rig.Doc;
            so.FindProperty("hudLayout").objectReferenceValue = uxml;
            so.FindProperty("panelSettings").objectReferenceValue = rig.Ps;
            so.FindProperty("tickModelTimers").boolValue = false;
            so.ApplyModifiedPropertiesWithoutUndo();
            rig.View.EnsureInitialized();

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

            VisualElement match = rig.Root.Q<VisualElement>("match-root");
            VisualElement hud = rig.Root.Q<VisualElement>("hud-root");
            if (match != null && hud != null) match.style.unityFontDefinition = hud.style.unityFontDefinition;
            return rig;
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
            UiTranslator.TranslateTree(rig.Root, force: true);
            for (int i = 0; i < 3; i++) Pump();
            IPanel panel = rig.Root.panel;
            MethodInfo rp = Runtime?.GetMethod("RepaintPanel", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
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
            File.WriteAllBytes(Path.Combine(_dir, name + ".png"), ui.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(ui);
        }

        private static void ShowMatchPanel(Rig rig, string panelName, bool hideHud)
        {
            VisualElement match = rig.Root.Q<VisualElement>("match-root");
            VisualElement p = match.Q<VisualElement>(panelName);
            p.RemoveFromClassList("m-hide");
            p.style.display = DisplayStyle.Flex;
            if (hideHud) rig.Root.Q<VisualElement>("hud-root").style.display = DisplayStyle.None;
        }

        // ---------------------------------------------------------------- dữ liệu mẫu

        private static HudModel SampleModel(WeaponTables tables, bool lowHp)
        {
            var m = new HudModel
            {
                IsAlive = true,
                Hp = lowHp ? 18f : 78f,
                MaxHp = 100f,
                ArmorLevel = 2,
                ArmorRatio = 0.72f,
                HelmetLevel = 3,
                HelmetRatio = 0.9f,
                FragCount = 2,
                SmokeCount = 1,
                FlashCount = 1,
                BandageCount = 3,
                MedkitCount = 1,
                ActiveItemSlot = 0,
                Money = 2450,
                ActiveWeaponIndex = 0,
                WeaponName = "M416",
                FireMode = FireMode.Auto,
                AmmoTypeName = "5.56mm",
                MagAmmo = lowHp ? 0 : 24,
                MagCapacity = 30,
                ReserveAmmo = lowHp ? 60 : 120,
                SpreadRad = 0.018f,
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
                PlayerX = 10f,
                PlayerZ = -20f,
                PlayerYawRad = -35f * Mathf.Deg2Rad,
                MapHalfSize = 512f,
                MinimapSpan = 380f,
                ToastText = lowHp ? string.Empty : "Phe mình chiếm Cứ điểm B",
                ToastRemaining = 1.8f,
                SquadTitle = "Tổ Alfa · Tiến công B",
            };
            m.WeaponSlots[0] = new WeaponSlotData { Label = "M416 · Red Dot", Mag = 30, IsActive = true };
            m.WeaponSlots[1] = new WeaponSlotData { Label = "Kar98k · 8x", Mag = 5 };
            m.WeaponSlots[2] = new WeaponSlotData { Label = "P92", Mag = 15 };
            m.Flags.Add(new FlagState { Id = "A", Name = "Cảng Tây", Owner = TeamSide.Blue, Progress = 1f, WorldX = -110f, WorldZ = 75f, Radius = 24f });
            m.Flags.Add(new FlagState { Id = "B", Name = "Đồi Radar", Owner = TeamSide.Blue, Progress = 1f, WorldX = -25f, WorldZ = -10f, Radius = 26f });
            m.Flags.Add(new FlagState { Id = "C", Name = "Ngã Ba", Owner = TeamSide.None, Progress = 0.45f, WorldX = 35f, WorldZ = -45f, Radius = 28f });
            m.Flags.Add(new FlagState { Id = "D", Name = "Kho Đạn", Owner = TeamSide.Red, Progress = -1f, WorldX = 115f, WorldZ = -90f, Radius = 24f });
            m.Flags.Add(new FlagState { Id = "E", Name = "Bến Tàu", Owner = TeamSide.Red, Progress = -1f, WorldX = 140f, WorldZ = 40f, Radius = 24f });
            m.Capture = new CaptureState { Active = true, FlagId = "C", FlagName = "Ngã Ba", Owner = TeamSide.None, Progress = 0.45f, BlueCount = 3, RedCount = 2 };
            m.Teammates.Add(new MinimapMate { WorldX = -15f, WorldZ = -35f });
            m.Teammates.Add(new MinimapMate { WorldX = 48f, WorldZ = -52f });
            m.SquadMembers.Add(new SquadMemberState { Name = "Minh Đột Kích", RoleTag = "A", Hp = 92f, Alive = true });
            m.SquadMembers.Add(new SquadMemberState { Name = "Lan Bắn Tỉa", RoleTag = "R", Hp = 100f, Alive = true });
            m.SquadMembers.Add(new SquadMemberState { Name = "Hùng Quân Nhu", RoleTag = "S", Hp = 24f, Alive = true });
            m.SquadMembers.Add(new SquadMemberState { Name = "Tú Kỹ Thuật", RoleTag = "E", Hp = 0f, Alive = false });
            m.PushKill(new KillfeedEntry { KillerName = "Bot_Sniper", WeaponLabel = "Kar98k", VictimName = "Tú Kỹ Thuật", IsHeadshot = true });
            m.PushKill(new KillfeedEntry { KillerName = "Hải Đăng", WeaponLabel = "M416", VictimName = "Red_Scout_04", IsHeadshot = true, IsLocalInvolved = true });
            m.PushKill(new KillfeedEntry { KillerName = "Minh Đột Kích", WeaponLabel = "AKM", VictimName = "Red_Rifle_11" });
            if (!lowHp) m.TriggerHitmarker(HitmarkerKind.Headshot, 46, false);
            m.MarkMinimapDirty();
            return m;
        }

        // ---------------------------------------------------------------- các ảnh

        private static void ShotHud(Texture2D bg, string name, WeaponTables tables, bool lowHp, int w = 1920, int h = 1080, Action<HudModel> tweak = null)
        {
            using (Rig rig = NewRig(bg, w, h))
            {
                HudModel m = SampleModel(tables, lowHp);
                tweak?.Invoke(m);
                rig.View.Bind(m);
                Pump();
                rig.View.Refresh();
                Capture(rig, name);
            }
        }

        private static void ShotRankUp(Texture2D bg, string name, WeaponTables tables)
        {
            using (Rig rig = NewRig(bg))
            {
                HudModel m = SampleModel(tables, false);
                double now = 100.0;
                rig.View.XpClock = () => now + 0.4;
                m.XpFeed.Add("kill", 100, 11, now, seedRank: 10);
                rig.View.Bind(m);
                Pump();
                rig.View.Refresh();
                Capture(rig, name);
            }
        }

        private static void ShotBuy(Texture2D bg, string name, WeaponTables tables)
        {
            using (Rig rig = NewRig(bg))
            {
                HudModel m = SampleModel(tables, false);
                rig.View.Bind(m);
                Pump();
                BuyMenuElement buy = rig.View.Overlays.Buy;
                buy.SetCatalog(BuyCatalog.Build(tables.Catalog, BattleShopController.AmmoList(tables)));
                buy.SetKit(new BuyKitView { Money = 3400, Armor = 1, Helmet = 0, Outfit = "woodland" });
                buy.Open();
                rig.View.Refresh();
                Capture(rig, name + "_guns");
                buy.SetTab(BuyTab.Gear);
                rig.View.Refresh();
                Capture(rig, name + "_gear");
            }
        }

        private struct SampleScore
        {
            public string Id, Name, Team, Cls;
            public int Kills, Rank;
            public bool Alive, Me;
        }

        private static readonly SampleScore[] ScoreRows =
        {
            new SampleScore { Id = "u1", Name = "Hải Đăng", Team = "blue", Cls = "Đột Kích", Kills = 18, Rank = 22, Alive = true, Me = true },
            new SampleScore { Id = "u3", Name = "Lan Bắn Tỉa", Team = "blue", Cls = "Trinh Sát", Kills = 11, Rank = 9, Alive = true },
            new SampleScore { Id = "u4", Name = "Hùng Quân Nhu", Team = "blue", Cls = "Yểm Trợ", Kills = 6, Rank = 4, Alive = false },
            new SampleScore { Id = "b1", Name = "Bot Alpha", Team = "blue", Cls = "Công Binh", Kills = 3, Rank = 0, Alive = true },
            new SampleScore { Id = "u2", Name = "Minh Anh", Team = "red", Cls = "Đột Kích", Kills = 14, Rank = 9, Alive = true },
            new SampleScore { Id = "u5", Name = "Red_Scout_04", Team = "red", Cls = "Trinh Sát", Kills = 7, Rank = 15, Alive = false },
            new SampleScore { Id = "b2", Name = "Bot Bravo", Team = "red", Cls = "Yểm Trợ", Kills = 2, Rank = 0, Alive = true },
        };

        private static void ShotScoreboard(Texture2D bg, string name)
        {
            using (Rig rig = NewRig(bg))
            {
                rig.View.Bind(SampleModel(null, false));
                ShowMatchPanel(rig, "match-score", false);
                VisualElement body = rig.Root.Q<VisualElement>("score-body");
                BuildScoreboard(body);
                Label meta = rig.Root.Q<Label>("score-meta");
                if (meta != null) meta.text = (Loc.Tr("Chiến trường 50 vs 50") + "  ·  12:25").ToUpperInvariant();
                Capture(rig, name);
            }
        }

        /// <summary>Bảng điểm qua ScoreboardView (cùng đường MatchFlow.RebuildScore dùng).</summary>
        private static void BuildScoreboard(VisualElement body)
        {
            var rows = new List<ScoreboardRowData>();
            foreach (SampleScore r in ScoreRows)
            {
                rows.Add(new ScoreboardRowData
                {
                    Id = r.Id,
                    Name = r.Name + (r.Me ? Loc.Tr(" (bạn)") : ""),
                    Team = r.Team,
                    ClassName = Loc.Tr(r.Cls),
                    Kills = r.Kills,
                    Alive = r.Alive,
                    IsMe = r.Me,
                    Rank = r.Rank,
                    StatusText = r.Alive ? Loc.Tr("còn sống") : Loc.Tr("đã gục"),
                });
            }

            ScoreboardView.Build(body, rows, true, t => t == "blue" ? Loc.Tr("Phe Xanh") : Loc.Tr("Phe Đỏ"));
        }

        private static void ShotSummary(string name)
        {
            using (Rig rig = NewRig(null))
            {
                rig.View.Bind(SampleModel(null, false));
                VisualElement match = rig.Root.Q<VisualElement>("match-root");
                MetaUi.ApplyStyle(match);
                ShowMatchPanel(rig, "summary-panel", true);
                match.Q<Label>("summary-mvp").style.display = DisplayStyle.None;
                match.Q<Label>("summary-winner").text = Loc.Tr("Phe Xanh");
                VisualElement body = match.Q<VisualElement>("summary-body");
                var view = new MatchSummaryView(body);
                view.Rebuilt += () => TacticalFrame.StyleTree(body);
                view.SetMatchXp(1250, 9);
                view.Set(SkinsShots.SampleSummary(true, 4), "u2");
                Capture(rig, name);
            }
        }
    }
}
