using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using TenTides.Input;
using TenTides.Settings;
using TenTides.UI;
using TenTides.UI.Settings;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace TenTides.EditorTools.Shots
{
    /// <summary>
    /// Ảnh kiểm U4-ACCESS (Edit mode, không vào Play): <c>unity_exec.sh $PWD TenTides.EditorTools.Shots.AccessShots.RunAll</c>.
    /// Ra ba ảnh ở <see cref="OutDir"/>: bảng màu bốn chế độ (hàng trên: như thiết kế; hàng dưới: qua mô phỏng Machado),
    /// HUD thật với phụ đề + vòng chỉ hướng, và tab Trợ năng của màn Cài đặt.
    /// </summary>
    public static class AccessShots
    {
        public const string OutDir = "/Users/haingo/tt-work/orch/wave-k/u4-access/";
        private const int W = 1920;
        private const int H = 1080;
        private const string HudUxml = "Assets/UI/Hud/BattleHud.uxml";
        private const string SettingsUxml = "Assets/UI/Settings/SettingsMenu.uxml";

        public static void RunAll()
        {
            Directory.CreateDirectory(OutDir);
            var log = new List<string>();
            string savedPrefs = PlayerPrefs.HasKey(GameSettings.PlayerPrefsKey) ? PlayerPrefs.GetString(GameSettings.PlayerPrefsKey) : null;
            try
            {
                Step(log, "palettes", ShotPalettes);
                Step(log, "hud", ShotHud);
                Step(log, "settings", ShotSettings);
            }
            finally
            {
                ColorblindPalette.SetMode(ColorblindMode.Off);
                SoundCaptionBus.CaptionsEnabled = false;
                SoundCaptionBus.DirectionEnabled = false;
                SoundCaptionBus.Reset();
                if (savedPrefs != null) PlayerPrefs.SetString(GameSettings.PlayerPrefsKey, savedPrefs);
                else PlayerPrefs.DeleteKey(GameSettings.PlayerPrefsKey);
                GameSettings.Reload(applyToEngine: false, notify: false);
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

        // ---------------------------------------------------------------- khung UI Toolkit vào RenderTexture

        private sealed class Rig : IDisposable
        {
            public GameObject Go;
            public UIDocument Doc;
            public PanelSettings Ps;
            public RenderTexture Rt;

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

        private static Rig NewRig(int w, int h, VisualTreeAsset uxml)
        {
            var rig = new Rig();
            rig.Rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
            rig.Ps = ScriptableObject.CreateInstance<PanelSettings>();
            rig.Ps.scaleMode = PanelScaleMode.ConstantPixelSize;
            rig.Ps.targetTexture = rig.Rt;
            rig.Ps.clearColor = true;
            rig.Ps.colorClearValue = new Color(0f, 0f, 0f, 0f);
            rig.Go = new GameObject("shots-access-ui");
            rig.Doc = rig.Go.AddComponent<UIDocument>();
            rig.Doc.panelSettings = rig.Ps;
            if (uxml != null) rig.Doc.visualTreeAsset = uxml;
            return rig;
        }

        private static void Pump()
        {
            Type t = typeof(UIDocument).Assembly.GetType("UnityEngine.UIElements.UIElementsRuntimeUtility");
            foreach (string name in new[] { "UpdatePanels", "RenderOffscreenPanels" })
            {
                MethodInfo m = t.GetMethod(name, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, null, Type.EmptyTypes, null);
                if (m == null) throw new InvalidOperationException("Không thấy " + name);
                m.Invoke(null, null);
            }
        }

        private static Texture2D Capture(Rig rig)
        {
            for (int i = 0; i < 3; i++) Pump();
            IPanel panel = rig.Doc.rootVisualElement.panel;
            Type t = typeof(UIDocument).Assembly.GetType("UnityEngine.UIElements.UIElementsRuntimeUtility");
            MethodInfo rp = t.GetMethod("RepaintPanel", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            for (int i = 0; i < 4; i++)
            {
                Pump();
                if (panel != null && rp != null)
                {
                    RenderTexture.active = rig.Rt;
                    rp.Invoke(null, new object[] { panel });
                }
            }

            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = rig.Rt;
            var tex = new Texture2D(rig.Rt.width, rig.Rt.height, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, rig.Rt.width, rig.Rt.height), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            return tex;
        }

        private static void Save(Texture2D tex, string name) => File.WriteAllBytes(Path.Combine(OutDir, name + ".png"), tex.EncodeToPNG());

        /// <summary>Nền giả cho HUD: trời xanh nhạt trên, đất nâu xám dưới.</summary>
        private static Texture2D Backdrop()
        {
            var t = new Texture2D(8, 64, TextureFormat.RGBA32, false);
            for (int y = 0; y < 64; y++)
            {
                Color c = y > 30 ? Color.Lerp(new Color(0.62f, 0.76f, 0.9f), new Color(0.35f, 0.5f, 0.7f), (y - 30) / 33f) : Color.Lerp(new Color(0.28f, 0.3f, 0.24f), new Color(0.4f, 0.38f, 0.3f), y / 30f);
                for (int x = 0; x < 8; x++) t.SetPixel(x, y, c);
            }

            t.Apply();
            return t;
        }

        // ---------------------------------------------------------------- bảng màu bốn chế độ

        private static HudModel MinimapModel()
        {
            var m = new HudModel { IsAlive = true, MySide = TeamSide.Blue, PlayerX = 0f, PlayerZ = 0f, PlayerYawRad = 0.5f, MapHalfSize = 200f, MinimapSpan = 400f };
            m.Flags.Add(new FlagState { Id = "A", Name = "A", Owner = TeamSide.Blue, WorldX = -70f, WorldZ = -50f, Radius = 22f });
            m.Flags.Add(new FlagState { Id = "B", Name = "B", Owner = TeamSide.None, WorldX = 10f, WorldZ = 60f, Radius = 22f });
            m.Flags.Add(new FlagState { Id = "C", Name = "C", Owner = TeamSide.Red, WorldX = 80f, WorldZ = -30f, Radius = 22f });
            m.Teammates.Add(new MinimapMate { WorldX = -20f, WorldZ = 10f });
            m.Teammates.Add(new MinimapMate { WorldX = 25f, WorldZ = -25f });
            m.Teammates.Add(new MinimapMate { WorldX = -45f, WorldZ = 40f });
            m.MarkMinimapDirty();
            return m;
        }

        private static Label Caption(string text, float size, bool bold = true)
        {
            var l = new Label(text);
            l.style.color = Color.white;
            l.style.fontSize = size;
            l.style.unityFontStyleAndWeight = bold ? FontStyle.Bold : FontStyle.Normal;
            return l;
        }

        private static Texture2D RenderBoard(ColorblindMode mode)
        {
            ColorblindPalette.SetMode(mode);
            PaletteColors pal = ColorblindPalette.Current;
            using (Rig rig = NewRig(480, 540, null))
            {
                VisualElement root = rig.Doc.rootVisualElement;
                var board = new VisualElement();
                board.style.position = Position.Absolute;
                board.style.left = 0f;
                board.style.top = 0f;
                board.style.width = 480f;
                board.style.height = 540f;
                board.style.backgroundColor = new Color(0.08f, 0.09f, 0.11f, 1f);
                board.style.paddingLeft = 14f;
                board.style.paddingTop = 12f;
                root.Add(board);

                board.Add(Caption(mode == ColorblindMode.Off ? "Tắt (bảng gốc)" : mode.ToString(), 20f));

                var swatches = new VisualElement();
                swatches.style.flexDirection = FlexDirection.Row;
                swatches.style.marginTop = 8f;
                foreach (Color c in new[] { pal.Friend, pal.Enemy, pal.Squad, pal.Neutral, pal.Hit, pal.Kill, pal.Warn, pal.Accent })
                {
                    var sw = new VisualElement();
                    sw.style.width = 44f;
                    sw.style.height = 28f;
                    sw.style.marginRight = 4f;
                    sw.style.backgroundColor = c;
                    swatches.Add(sw);
                }

                board.Add(swatches);

                var mm = new MinimapElement();
                mm.style.position = Position.Relative;
                mm.style.width = 260f;
                mm.style.height = 260f;
                mm.style.marginTop = 12f;
                mm.style.backgroundColor = new Color(0.05f, 0.07f, 0.09f, 1f);
                board.Add(mm);

                var hits = new VisualElement();
                hits.style.flexDirection = FlexDirection.Row;
                hits.style.marginTop = 12f;
                var kinds = new[]
                {
                    (HitmarkerKind.Normal, false),
                    (HitmarkerKind.Headshot, false),
                    (HitmarkerKind.Normal, true),
                    (HitmarkerKind.Kill, false)
                };
                var markers = new List<(HitmarkerElement el, HitmarkerKind k, bool a)>();
                foreach ((HitmarkerKind k, bool a) in kinds)
                {
                    var cell = new VisualElement();
                    cell.style.width = 100f;
                    cell.style.height = 80f;
                    cell.style.marginRight = 6f;
                    cell.style.backgroundColor = new Color(0.16f, 0.18f, 0.2f, 1f);
                    var hm = new HitmarkerElement();
                    cell.Add(hm);
                    hits.Add(cell);
                    markers.Add((hm, k, a));
                }

                board.Add(hits);
                board.Add(Caption("trúng · headshot · giáp · hạ gục", 12f, false));

                Pump();
                HudModel model = MinimapModel();
                mm.Sync(model);
                foreach ((HitmarkerElement el, HitmarkerKind k, bool a) in markers) el.SetState(k, a, 1f);
                return Capture(rig);
            }
        }

        private static void Simulate(Texture2D tex, ColorblindMode mode)
        {
            Color[] px = tex.GetPixels();
            for (int i = 0; i < px.Length; i++) px[i] = ColorblindSim.Simulate(px[i], mode);
            tex.SetPixels(px);
            tex.Apply();
        }

        private static void Blit(Texture2D dst, Texture2D src, int x, int y) => dst.SetPixels(x, y, src.width, src.height, src.GetPixels());

        private static void ShotPalettes()
        {
            var modes = new[] { ColorblindMode.Off, ColorblindMode.Deuteranopia, ColorblindMode.Protanopia, ColorblindMode.Tritanopia };
            var sim = new[] { ColorblindMode.Deuteranopia, ColorblindMode.Deuteranopia, ColorblindMode.Protanopia, ColorblindMode.Tritanopia };
            var sheet = new Texture2D(1920, 1080, TextureFormat.RGBA32, false);
            var log = new List<string>();
            for (int i = 0; i < modes.Length; i++)
            {
                Texture2D board = RenderBoard(modes[i]);
                Blit(sheet, board, i * 480, 540); // hàng trên (gốc dưới trái của Texture2D): như thiết kế
                Simulate(board, sim[i]);
                Blit(sheet, board, i * 480, 0); // hàng dưới: người mù màu nhìn thấy
                PaletteColors p = ColorblindPalette.For(modes[i]);
                log.Add(modes[i] + " friend↔enemy ΔE76 sau mô phỏng " + sim[i] + " = " + ColorblindSim.DeltaE(p.Friend, p.Enemy, sim[i]).ToString("F1"));
                UnityEngine.Object.DestroyImmediate(board);
            }

            sheet.Apply();
            Save(sheet, "access_palettes");
            File.WriteAllLines(Path.Combine(OutDir, "palettes_deltaE.txt"), log);
            UnityEngine.Object.DestroyImmediate(sheet);
        }

        // ---------------------------------------------------------------- HUD với phụ đề + chỉ hướng

        private static void ShotHud()
        {
            ColorblindPalette.SetMode(ColorblindMode.Off); // ShotPalettes để lại chế độ cuối (Tritanopia)
            Texture2D bg = Backdrop();
            VisualTreeAsset uxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(HudUxml);
            double t = 50.0;
            SoundCaptionBus.Clock = () => t;
            SoundCaptionBus.CaptionsEnabled = true;
            SoundCaptionBus.DirectionEnabled = true;
            SoundCaptionBus.SetListener(Vector3.zero, 0f);
            using (Rig rig = NewRig(W, H, uxml))
            {
                var view = rig.Go.AddComponent<HudView>();
                var so = new SerializedObject(view);
                so.FindProperty("uiDocument").objectReferenceValue = rig.Doc;
                so.FindProperty("hudLayout").objectReferenceValue = uxml;
                so.FindProperty("panelSettings").objectReferenceValue = rig.Ps;
                so.FindProperty("tickModelTimers").boolValue = false;
                so.ApplyModifiedPropertiesWithoutUndo();

                VisualElement root = rig.Doc.rootVisualElement;
                var bgEl = new VisualElement();
                bgEl.style.position = Position.Absolute;
                bgEl.style.left = 0f;
                bgEl.style.right = 0f;
                bgEl.style.top = 0f;
                bgEl.style.bottom = 0f;
                bgEl.style.backgroundImage = new StyleBackground(Background.FromTexture2D(bg));
                root.Insert(0, bgEl);

                HudModel m = MinimapModel();
                m.Hp = 87f;
                m.MaxHp = 100f;
                m.Phase = MatchPhase.Battle;
                m.TicketsBlue = 240;
                m.TicketsRed = 188;
                m.TimeLeftSeconds = 431f;
                m.Money = 3400;
                m.FovDeg = 70f;
                m.WeaponName = "M416";
                m.MagAmmo = 24;
                m.ReserveAmmo = 120;
                m.TriggerHitmarker(HitmarkerKind.Kill, 0);
                view.Bind(m);
                Pump();

                // Sau khi nối xong mới đặt nguồn âm: nổ ×2 bên phải, súng gần trước-trái, đạn sượt sau lưng, bước chân bên trái.
                SoundCaptionBus.Report(SoundCaptionKind.Explosion, new Vector3(60f, 0f, 40f));
                t += 0.4;
                SoundCaptionBus.Report(SoundCaptionKind.Explosion, new Vector3(62f, 0f, 38f));
                t += 0.2;
                SoundCaptionBus.Report(SoundCaptionKind.Gunshot, new Vector3(-20f, 0f, 25f));
                SoundCaptionBus.Report(SoundCaptionKind.BulletWhiz, new Vector3(2f, 0f, -5f));
                SoundCaptionBus.Report(SoundCaptionKind.Footsteps, new Vector3(-12f, 0f, 0f));
                t += 0.3;
                view.Refresh();
                Texture2D shot = Capture(rig);
                Save(shot, "access_hud_captions");
                UnityEngine.Object.DestroyImmediate(shot);

                // Cùng cảnh ở Tritanopia: stylesheet gắn vào gốc HUD, màu minimap / hitmarker đổi.
                ColorblindPalette.SetMode(ColorblindMode.Tritanopia);
                m.MarkMinimapDirty();
                view.Refresh();
                Texture2D shot2 = Capture(rig);
                Save(shot2, "access_hud_tritanopia");
                UnityEngine.Object.DestroyImmediate(shot2);
            }

            UnityEngine.Object.DestroyImmediate(bg);
        }

        // ---------------------------------------------------------------- tab Trợ năng

        private static void ShotSettings()
        {
            VisualTreeAsset uxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(SettingsUxml);
            var input = new TenTidesInput();
            try
            {
                GameSettings.Update((ref GameSettingsData d) =>
                {
                    d = GameSettingsData.CreateDefault();
                    d.captionsEnabled = true;
                    d.soundDirectionEnabled = false;
                    d.colorblindMode = true;
                    d.colorblindKind = ColorblindKind.Tritanopia;
                }, save: false, applyToEngine: false);

                using (Rig rig = NewRig(W, H, uxml))
                {
                    var ctrl = rig.Go.AddComponent<SettingsMenuController>();
                    ctrl.BindRoot(rig.Doc.rootVisualElement, input);
                    ctrl.Open();
                    ctrl.SelectTab(SettingsTab.Accessibility);
                    Texture2D shot = Capture(rig);
                    Save(shot, "access_settings_tab");
                    UnityEngine.Object.DestroyImmediate(shot);
                }
            }
            finally
            {
                input.UI.Disable();
                UnityEngine.Object.DestroyImmediate(input.asset);
            }
        }
    }
}
