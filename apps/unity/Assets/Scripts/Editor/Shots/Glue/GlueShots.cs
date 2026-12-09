using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using TenTides.Input;
using TenTides.UI.Settings;
using TenTides.Voice;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace TenTides.EditorTools.GlueShots
{
    /// <summary>
    /// Ảnh kiểm cho việc GLUE (chạy bằng unity_exec.sh, không vào Play mode): menu Esc có nút "Giọng nói…" và tab Âm thanh có công tắc
    /// "Ù tai sau nổ gần". Thư mục ảnh: biến môi trường TT_SHOTS_DIR (mặc định &lt;project&gt;/.shots).
    /// Chạy: unity_exec.sh &lt;worktree&gt; TenTides.EditorTools.GlueShots.GlueShots.All
    /// </summary>
    public static class GlueShots
    {
        private const int Width = 1280;
        private const int Height = 760;

        public static void All()
        {
            PauseMenu();
            SettingsAudioTab();
        }

        private static string OutDir()
        {
            string dir = Environment.GetEnvironmentVariable("TT_SHOTS_DIR");
            if (string.IsNullOrEmpty(dir)) dir = Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? ".", ".shots");
            Directory.CreateDirectory(dir);
            return dir;
        }

        [MenuItem("Tools/Shots/Glue Pause Menu")]
        public static void PauseMenu()
        {
            Render("Assets/UI/Hud/BattleHud.uxml", "glue_pause_menu.png", (go, root) =>
            {
                VisualElement pause = root.Q<VisualElement>("pause-panel");
                pause.RemoveFromClassList("m-hide");
                pause.style.display = DisplayStyle.Flex;
                Debug.Log("[GlueShots] pause-voice button: " + (root.Q<Button>("pause-voice")?.text ?? "(thiếu)"));
            });
        }

        [MenuItem("Tools/Shots/Glue Settings Audio")]
        public static void SettingsAudioTab()
        {
            Render("Assets/UI/Settings/SettingsMenu.uxml", "glue_settings_audio.png", (go, root) =>
            {
                var input = new TenTidesInput();
                var ctrl = go.AddComponent<SettingsMenuController>();
                ctrl.BindRoot(root, input);
                ctrl.Open();
                ctrl.SelectTab(SettingsTab.Audio);
                Toggle t = root.Q<Toggle>("aud-tinnitus");
                Debug.Log("[GlueShots] aud-tinnitus: " + (t != null ? "có, value=" + t.value : "(thiếu)"));
            });
        }

        private static void Render(string uxmlPath, string file, Action<GameObject, VisualElement> setup)
        {
            var temp = new List<UnityEngine.Object>();
            RenderTexture rt = null;
            try
            {
                var tree = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(uxmlPath);
                var basePs = AssetDatabase.LoadAssetAtPath<PanelSettings>("Assets/UI/Hud/BattleHudPanelSettings.asset");
                PanelSettings panel = UnityEngine.Object.Instantiate(basePs);
                rt = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32);
                panel.targetTexture = rt;
                panel.clearColor = true;
                panel.colorClearValue = new Color(0.16f, 0.2f, 0.17f, 1f);
                temp.Add(panel);

                var go = new GameObject("GlueShot");
                temp.Add(go);
                go.SetActive(false);
                var doc = go.AddComponent<UIDocument>();
                doc.panelSettings = panel;
                doc.visualTreeAsset = tree;
                go.SetActive(true);
                doc.rootVisualElement.style.unityFontDefinition = new StyleFontDefinition(VoiceIcons.UiFont);
                setup(go, doc.rootVisualElement);
                Pump();

                RenderTexture prev = RenderTexture.active;
                RenderTexture.active = rt;
                var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                tex.Apply();
                RenderTexture.active = prev;
                string path = Path.Combine(OutDir(), file);
                File.WriteAllBytes(path, tex.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(tex);
                Debug.Log("[GlueShots] " + path);
            }
            finally
            {
                foreach (UnityEngine.Object o in temp) if (o != null) UnityEngine.Object.DestroyImmediate(o);
                if (rt != null) rt.Release();
                UnityEngine.Object.DestroyImmediate(rt);
            }
        }

        /// <summary>Cập nhật và vẽ các panel runtime ngay trong Edit mode (batchmode không có vòng lặp khung).</summary>
        private static void Pump()
        {
            Type util = typeof(UIDocument).Assembly.GetType("UnityEngine.UIElements.UIElementsRuntimeUtility");
            const BindingFlags F = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            if (util == null) return;
            MethodInfo update = util.GetMethod("UpdatePanels", F, null, Type.EmptyTypes, null);
            MethodInfo repaintOffscreen = util.GetMethod("RenderOffscreenPanels", F, null, Type.EmptyTypes, null);
            MethodInfo repaintPanels = util.GetMethod("RepaintPanels", F);
            for (int i = 0; i < 6; i++)
            {
                update?.Invoke(null, null);
                repaintPanels?.Invoke(null, new object[] { true });
                repaintOffscreen?.Invoke(null, null);
            }
        }
    }
}
