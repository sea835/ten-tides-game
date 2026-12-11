using System;
using System.IO;
using System.Reflection;
using TenTides.Core;
using TenTides.Localization;
using TenTides.Map;
using TenTides.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace TenTides.EditorTools.Shots
{
    /// <summary>
    /// Chụp ảnh dòng XP giữa màn hình (2 dòng "+N XP · …" và 1 dòng "Lên quân hàm …!"), chạy ở Edit mode bằng
    /// <c>unity_exec.sh $PWD TenTides.EditorTools.Shots.XpFeedShots.Run</c>. Cảnh nền: bản đồ frontier + camera tạm; HUD thật vẽ vào RenderTexture.
    /// </summary>
    public static class XpFeedShots
    {
        public const string OutDir = "/Users/haingo/tt-work/orch/wave-j/xp-feed/";
        private const int W = 1920;
        private const int H = 1080;
        private const string HudUxml = "Assets/UI/Hud/BattleHud.uxml";

        public static void Run()
        {
            Directory.CreateDirectory(OutDir);
            string prevLang = Loc.Language;
            LoadedMap map = null;
            GameObject sun = null;
            try
            {
                sun = new GameObject("xp-shots-sun");
                var l = sun.AddComponent<Light>();
                l.type = LightType.Directional;
                l.intensity = 1.4f;
                sun.transform.rotation = Quaternion.Euler(48f, -30f, 0f);
                RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
                RenderSettings.ambientLight = new Color(0.55f, 0.6f, 0.68f);
                map = MapLoader.Load("frontier", 1u, null);

                Loc.SetLanguage(Loc.Vi, persist: false);
                Shot(map, "xp_feed_vi");
                Loc.SetLanguage(Loc.En, persist: false);
                Shot(map, "xp_feed_en");
            }
            finally
            {
                Loc.SetLanguage(prevLang, persist: false);
                if (sun != null) UnityEngine.Object.DestroyImmediate(sun);
                map?.Dispose();
            }
        }

        private static void Shot(LoadedMap map, string name)
        {
            Vector3 sp = map.FlagsRoot != null && map.FlagsRoot.childCount > 0
                ? map.FlagsRoot.GetChild(0).position + new Vector3(25f, 0f, 0f)
                : Vector3.zero;
            float gy = map.Terrain != null ? map.Terrain.SampleHeight(new Vector3(sp.x, 0f, sp.z)) + map.Terrain.transform.position.y : 0f;
            Texture2D bg = RenderWorld(new Vector3(sp.x, gy + 1.7f, sp.z), new Vector3(sp.x, gy + 1.8f, sp.z + 40f));

            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32);
            var ps = ScriptableObject.CreateInstance<PanelSettings>();
            ps.scaleMode = PanelScaleMode.ConstantPixelSize;
            ps.targetTexture = rt;
            ps.clearColor = true;
            ps.colorClearValue = new Color(0f, 0f, 0f, 0f);
            var go = new GameObject("xp-shots-ui");
            try
            {
                var doc = go.AddComponent<UIDocument>();
                doc.panelSettings = ps;
                var uxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(HudUxml);
                doc.visualTreeAsset = uxml;
                var view = go.AddComponent<HudView>();
                var so = new SerializedObject(view);
                so.FindProperty("uiDocument").objectReferenceValue = doc;
                so.FindProperty("hudLayout").objectReferenceValue = uxml;
                so.FindProperty("panelSettings").objectReferenceValue = ps;
                so.FindProperty("tickModelTimers").boolValue = false;
                so.ApplyModifiedPropertiesWithoutUndo();

                VisualElement root = doc.rootVisualElement;
                var bgEl = new VisualElement { name = "shots-bg" };
                bgEl.style.position = Position.Absolute;
                bgEl.style.left = 0f;
                bgEl.style.right = 0f;
                bgEl.style.top = 0f;
                bgEl.style.bottom = 0f;
                bgEl.style.backgroundImage = new StyleBackground(Background.FromTexture2D(bg));
                root.Insert(0, bgEl);

                double now = 50.0;
                view.XpClock = () => now;
                var m = new HudModel
                {
                    IsAlive = true, Hp = 87f, MaxHp = 100f, IsWarMode = true, Phase = MatchPhase.Battle, MySide = TeamSide.Blue,
                    TicketsBlue = 240, TicketsRed = 188, TimeLeftSeconds = 431f, Money = 3400, FovDeg = 70f, CompassYawRad = 0.35f,
                };
                view.Bind(m);
                // Quân hàm đang là 11; kill rồi chiếm cứ điểm làm lên 12 → 2 dòng XP + 1 dòng rankup.
                m.XpFeed.Add("kill", 100, 11, now, seedRank: 11);
                now += 0.35;
                m.XpFeed.Add("capture", 400, 12, now);
                now += 0.45; // dòng kill đã qua pha hiện, rankup đang hiện
                view.Refresh();
                Pump();
                Capture(rt, ps, doc, name);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
                UnityEngine.Object.DestroyImmediate(ps);
                RenderTexture.active = null;
                rt.Release();
                UnityEngine.Object.DestroyImmediate(rt);
                UnityEngine.Object.DestroyImmediate(bg);
            }
        }

        private static Texture2D RenderWorld(Vector3 pos, Vector3 lookAt)
        {
            var camGo = new GameObject("xp-shots-cam");
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32);
            try
            {
                Camera cam = camGo.AddComponent<Camera>();
                cam.transform.position = pos;
                cam.transform.LookAt(lookAt);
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

        private static void Pump()
        {
            Type t = typeof(UIDocument).Assembly.GetType("UnityEngine.UIElements.UIElementsRuntimeUtility");
            if (t == null) throw new InvalidOperationException("Không thấy UIElementsRuntimeUtility");
            foreach (string n in new[] { "UpdatePanels", "RenderOffscreenPanels" })
            {
                MethodInfo mi = t.GetMethod(n, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, null, Type.EmptyTypes, null);
                if (mi == null) throw new InvalidOperationException("Không thấy " + n);
                mi.Invoke(null, null);
            }
        }

        private static void Capture(RenderTexture rt, PanelSettings ps, UIDocument doc, string name)
        {
            for (int i = 0; i < 3; i++) Pump();
            IPanel panel = doc.rootVisualElement.panel;
            Type t = typeof(UIDocument).Assembly.GetType("UnityEngine.UIElements.UIElementsRuntimeUtility");
            MethodInfo rp = t.GetMethod("RepaintPanel", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            for (int i = 0; i < 4 && panel != null; i++)
            {
                Pump();
                if (rp != null)
                {
                    RenderTexture.active = rt;
                    rp.Invoke(null, new object[] { panel });
                }
            }

            Texture2D ui = ReadBack(rt);
            File.WriteAllBytes(Path.Combine(OutDir, name + ".png"), ui.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(ui);
        }
    }
}
