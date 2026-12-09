using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using TenTides.Map;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using TenTides.Voice;

namespace TenTides.EditorTools.VoiceShots
{
    /// <summary>
    /// Ảnh kiểm cho U8 (chạy bằng unity_exec.sh, không vào Play mode): HUD giọng nói, bảng cài đặt, biểu tượng micro trên đầu
    /// người đang nói trong thế giới, bảng biểu tượng, và đồ thị đáp ứng tần số bộ lọc bộ đàm. Ảnh ghi ra thư mục ngoài repo.
    /// </summary>
    public static class VoiceShots
    {
        private const string OutDir = "/private/tmp/claude-501/-Users-haingo-ten-tides-game/584dca68-44aa-413d-8d59-d12aad54e962/scratchpad/par2/voice";

        [MenuItem("Tools/Shots/Voice All")]
        public static void All()
        {
            Icons();
            Hud();
            SettingsPanel();
            Heads();
            RadioResponse();
        }

        // ------------------------------------------------------------------------------------------ biểu tượng

        [MenuItem("Tools/Shots/Voice Icons")]
        public static void Icons()
        {
            Directory.CreateDirectory(OutDir);
            Texture2D[] icons = { VoiceIcons.Mic, VoiceIcons.Radio, VoiceIcons.Muted };
            const int cell = VoiceIcons.Size * 3;
            var sheet = new Texture2D(cell * icons.Length, cell, TextureFormat.RGBA32, false);
            var bg = new Color32(88, 110, 96, 255);
            var fill = new Color32[sheet.width * sheet.height];
            for (int i = 0; i < fill.Length; i++) fill[i] = bg;
            sheet.SetPixels32(fill);
            for (int n = 0; n < icons.Length; n++)
            {
                Color32[] px = icons[n].GetPixels32();
                for (int y = 0; y < cell; y++)
                {
                    for (int x = 0; x < cell; x++)
                    {
                        Color32 s = icons[n].GetPixelBilinear((x + 0.5f) / cell, (y + 0.5f) / cell);
                        Color32 d = sheet.GetPixel(n * cell + x, y);
                        float a = s.a / 255f;
                        sheet.SetPixel(n * cell + x, y, new Color32((byte)(s.r * a + d.r * (1 - a)), (byte)(s.g * a + d.g * (1 - a)), (byte)(s.b * a + d.b * (1 - a)), 255));
                    }
                }
            }
            sheet.Apply();
            File.WriteAllBytes(Path.Combine(OutDir, "voice_icons.png"), sheet.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(sheet);
            Debug.Log("[VoiceShots] icons ok");
        }

        // ------------------------------------------------------------------------------------------ HUD

        [MenuItem("Tools/Shots/Voice Hud")]
        public static void Hud()
        {
            Directory.CreateDirectory(OutDir);
            var set = VoiceSettings.CreateDefault();
            var names = new Dictionary<string, string> { ["a"] = "Lan Anh", ["b"] = "Minh (đội)", ["c"] = "Tiger_99" };
            var talking = new Dictionary<string, VoiceTalkInfo> { ["a"] = new VoiceTalkInfo(false), ["b"] = new VoiceTalkInfo(true), ["c"] = new VoiceTalkInfo(false) };
            Func<string, string> nameOf = id => names.TryGetValue(id, out string n) ? n : null;
            var none = new Dictionary<string, VoiceTalkInfo>();

            HudShot("hud_hint_talkers.png", set, false, false, "", talking, nameOf);
            HudShot("hud_me_speaking.png", set, true, false, "", talking, nameOf);
            HudShot("hud_me_radio.png", set, true, true, "", talking, nameOf);
            HudShot("hud_mic_error.png", set, false, false, VoiceText.Get("voice.err.noMic"), none, nameOf);
            var open = VoiceSettings.CreateDefault();
            open.openMic = true;
            HudShot("hud_open_mic_en.png", open, false, false, "", talking, nameOf, "en");
        }

        private static void HudShot(string file, VoiceSettings set, bool on, bool radio, string err, IReadOnlyDictionary<string, VoiceTalkInfo> talking,
            Func<string, string> nameOf, string lang = "vi")
        {
            string oldLang = VoiceText.Language;
            VoiceText.Language = lang;
            var temp = new List<UnityEngine.Object>();
            RenderTexture rt = null;
            try
            {
                rt = new RenderTexture(640, 360, 24, RenderTextureFormat.ARGB32);
                PanelSettings panel = MakePanel(rt, new Color(0.18f, 0.24f, 0.19f, 1f));
                temp.Add(panel);
                var go = new GameObject("VoiceHudShot");
                temp.Add(go);
                go.SetActive(false);
                var doc = go.AddComponent<UIDocument>();
                doc.panelSettings = panel;
                doc.visualTreeAsset = Resources.Load<VisualTreeAsset>(VoiceHudView.UxmlResource);
                go.SetActive(true);
                doc.rootVisualElement.style.unityFontDefinition = new StyleFontDefinition(VoiceIcons.UiFont);
                var hud = go.AddComponent<VoiceHudView>();
                hud.BindRoot(doc.rootVisualElement);
                hud.Refresh(set, on, radio, err, talking, nameOf);
                PumpPanels();
                SavePng(rt, Path.Combine(OutDir, file));
                Debug.Log("[VoiceShots] " + file + " rows=" + hud.Rows.Count);
            }
            finally
            {
                VoiceText.Language = oldLang;
                foreach (UnityEngine.Object o in temp) if (o != null) UnityEngine.Object.DestroyImmediate(o);
                if (rt != null) rt.Release();
                UnityEngine.Object.DestroyImmediate(rt);
            }
        }

        // ------------------------------------------------------------------------------------------ cài đặt

        [MenuItem("Tools/Shots/Voice Settings")]
        public static void SettingsPanel()
        {
            Directory.CreateDirectory(OutDir);
            SettingsShot("settings_vi.png", "vi", false);
            SettingsShot("settings_en_capture.png", "en", true);
        }

        private static void SettingsShot(string file, string lang, bool capture)
        {
            string oldLang = VoiceText.Language;
            VoiceText.Language = lang;
            var temp = new List<UnityEngine.Object>();
            RenderTexture rt = null;
            try
            {
                var store = new VoiceSettingsStore(new MemoryVoiceStorage());
                store.Update(s =>
                {
                    s.volume = 0.8f;
                    s.muted.Add("c");
                    s.micDevice = "MacBook Pro Microphone";
                    s.peerVolumes.Add(new VoicePeerVolume { id = "b", volume = 1.25f });
                });
                // Có độ sâu/stencil: phần tử bo góc + overflow:hidden cần stencil để cắt đúng.
                rt = new RenderTexture(800, 760, 24, RenderTextureFormat.ARGB32);
                PanelSettings panel = MakePanel(rt, new Color(0.1f, 0.14f, 0.12f, 1f));
                panel.scale = 1f;
                temp.Add(panel);
                var go = new GameObject("VoiceSettingsShot");
                temp.Add(go);
                go.SetActive(false);
                var doc = go.AddComponent<UIDocument>();
                doc.panelSettings = panel;
                doc.visualTreeAsset = Resources.Load<VisualTreeAsset>(VoiceSettingsPanel.UxmlResource);
                go.SetActive(true);
                doc.rootVisualElement.style.unityFontDefinition = new StyleFontDefinition(VoiceIcons.UiFont);
                var p = go.AddComponent<VoiceSettingsPanel>();
                p.Bind(store);
                p.BindRoot(doc.rootVisualElement);
                var players = new List<VoicePlayer>
                {
                    new VoicePlayer("a", "Lan Anh", "blue", false, true, true, 0, 0),
                    new VoicePlayer("b", "Minh (đội)", "blue", false, true, true, 0, 0),
                    new VoicePlayer("c", "Tiger_99", "red", false, true, true, 0, 0),
                    new VoicePlayer("d", "Ngọc Bích", "red", false, true, true, 0, 0),
                };
                p.PopulatePeers(players, store.Current);
                p.SetMicLevel(0.055f);
                p.Root.Q<Label>("vs-error").text = "";
                if (capture) p.ShowCaptureState(true);
                PumpPanels();
                VisualElement lv = p.Root.Q<VisualElement>("vs-level");
                VisualElement lf = p.Root.Q<VisualElement>("vs-level-fill");
                Debug.Log("[VoiceShots] level track bg=" + lv.resolvedStyle.backgroundColor + " layout=" + lv.layout + " fill bg=" + lf.resolvedStyle.backgroundColor + " layout=" + lf.layout
                    + " peers layout=" + p.Root.Q<VisualElement>("vs-peers").layout + " card=" + p.Root.Q<VisualElement>("vs-card").layout);
                SavePng(rt, Path.Combine(OutDir, file));
                p.Close();
                Debug.Log("[VoiceShots] " + file);
            }
            finally
            {
                VoiceText.Language = oldLang;
                foreach (UnityEngine.Object o in temp) if (o != null) UnityEngine.Object.DestroyImmediate(o);
                if (rt != null) rt.Release();
                UnityEngine.Object.DestroyImmediate(rt);
            }
        }

        // ------------------------------------------------------------------------------------------ thế giới

        [MenuItem("Tools/Shots/Voice Heads")]
        public static void Heads()
        {
            Directory.CreateDirectory(OutDir);
            var temp = new List<UnityEngine.Object>();
            RenderTexture rt = null;
            try
            {
                // Mặt đất phẳng thay cho bản đồ thật (gốc đảo nằm giữa các toà nhà che hết tầm nhìn); chỉ để xem biểu tượng và kích thước theo khoảng cách.
                var plane = GameObject.CreatePrimitive(PrimitiveType.Plane);
                UnityEngine.Object.DestroyImmediate(plane.GetComponent<Collider>());
                plane.transform.localScale = new Vector3(40f, 1f, 40f);
                plane.GetComponent<MeshRenderer>().sharedMaterial = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = new Color(0.34f, 0.5f, 0.28f) };
                temp.Add(plane);
                var lightGo = new GameObject("ShotSun");
                temp.Add(lightGo);
                var light = lightGo.AddComponent<Light>();
                light.type = LightType.Directional;
                light.intensity = 1.2f;
                lightGo.transform.rotation = Quaternion.Euler(48f, -35f, 0f);
                RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
                RenderSettings.ambientLight = new Color(0.55f, 0.6f, 0.7f);

                // Người nghe đứng ở gốc; bốn người ở các khoảng cách 8, 20, 36 và 60 m; một đồng đội bộ đàm ở 70 m.
                Func<double, double, float> ground = (wx, wz) => 0f;
                Vector3 eye = new Vector3(0f, 1.7f, 0f);
                var specs = new (string id, float dist, float side, bool radio, bool inRange)[]
                {
                    ("n1", 8f, -2f, false, true),
                    ("n2", 20f, 4f, false, true),
                    ("n3", 36f, -6f, false, true),
                    ("far", 60f, 8f, false, false),
                    ("mate", 70f, -10f, true, true),
                };
                var room = new ShotRoom();
                room.Add("me", "blue", Vector3.zero);
                var talking = new Dictionary<string, VoiceTalkInfo>();
                foreach (var s in specs)
                {
                    float x = s.side, z = s.dist;
                    var feet = new Vector3(x, ground(-x, z), z);
                    room.Add(s.id, s.id == "mate" ? "blue" : "red", feet);
                    talking[s.id] = new VoiceTalkInfo(s.radio);
                    var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                    UnityEngine.Object.DestroyImmediate(body.GetComponent<Collider>());
                    body.transform.position = feet + Vector3.up * 0.9f;
                    body.transform.localScale = new Vector3(0.6f, 0.9f, 0.6f);
                    temp.Add(body);
                }

                var heads = new List<VoiceHead>();
                VoiceHeadsModel.Build(room, talking, VoiceSettings.CreateDefault(), Vector3.zero, 1f, heads);

                var camGo = new GameObject("ShotCam");
                temp.Add(camGo);
                Camera cam = camGo.AddComponent<Camera>();
                cam.transform.position = eye;
                cam.transform.LookAt(new Vector3(-1f, 1.6f, 40f));
                cam.fieldOfView = 70f;
                cam.nearClipPlane = 0.3f;
                cam.farClipPlane = 1200f;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.55f, 0.72f, 0.92f);

                var host = new GameObject("VoiceHeadsShot");
                temp.Add(host);
                var view = host.AddComponent<VoiceHeadsView>();
                view.Apply(heads, cam);

                rt = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGB32);
                cam.targetTexture = rt;
                cam.Render();
                SavePng(rt, Path.Combine(OutDir, "heads_world.png"));
                var ids = new List<string>();
                foreach (VoiceHead h in heads) ids.Add(h.Id + (h.Radio ? "(radio)" : "") + "@" + h.Scale.ToString("0.00"));
                Debug.Log("[VoiceShots] heads=" + string.Join(", ", ids) + " active=" + view.ActiveCount);
            }
            finally
            {
                foreach (UnityEngine.Object o in temp) if (o != null) UnityEngine.Object.DestroyImmediate(o);
                if (rt != null) rt.Release();
                UnityEngine.Object.DestroyImmediate(rt);
            }
        }

        private sealed class ShotRoom : IVoiceRoomPort
        {
            private readonly Dictionary<string, VoicePlayer> _p = new Dictionary<string, VoicePlayer>();
            private readonly Dictionary<string, Vector3> _pos = new Dictionary<string, Vector3>();
            public string MyId => "me";
            public void Add(string id, string team, Vector3 unityFeet)
            {
                _p[id] = new VoicePlayer(id, id, team, false, true, true, -unityFeet.x, unityFeet.z);
                _pos[id] = unityFeet;
            }
            public bool TryGetPlayer(string id, out VoicePlayer player) => _p.TryGetValue(id, out player);
            public void GetPlayers(List<VoicePlayer> into) { into.Clear(); into.AddRange(_p.Values); }
            public bool TryGetBodyPosition(string id, out Vector3 position) => _pos.TryGetValue(id, out position);
            public void SendSignal(TenTides.Core.Protocol.VoiceSignalMessage m) { }
            public void SendTalk(TenTides.Core.Protocol.VoiceTalkMessage m) { }
        }

        // ------------------------------------------------------------------------------------------ đáp ứng bộ đàm

        [MenuItem("Tools/Shots/Voice Radio Response")]
        public static void RadioResponse()
        {
            Directory.CreateDirectory(OutDir);
            const int rate = 48000, w = 1000, h = 420;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            var px = new Color32[w * h];
            for (int i = 0; i < px.Length; i++) px[i] = new Color32(20, 26, 32, 255);
            tex.SetPixels32(px);
            // Lưới: 100 Hz..10 kHz (log) theo x; −60..+20 dB theo y.
            Func<double, int> fx = f => (int)((Math.Log10(f) - 2.0) / 2.0 * (w - 40) + 30);
            Func<double, int> gy = db => (int)((db + 60.0) / 80.0 * (h - 40) + 20);
            foreach (double f in new[] { 100, 200, 500, 1000, 2000, 5000, 10000 }) VLine(tex, fx(f), new Color32(60, 70, 80, 255));
            foreach (double db in new[] { -60, -40, -20, 0, 20 }) HLine(tex, gy(db), new Color32(60, 70, 80, 255));
            // Đáp ứng của chuỗi lọc tuyến tính (HP 400 → LP 2800 → peak 1500 +5 dB), đo bằng sin quét.
            int prevX = -1, prevY = -1;
            for (int k = 0; k <= 160; k++)
            {
                double f = 100 * Math.Pow(100.0, k / 160.0);
                var hp = VoiceBiquad.HighPass(rate, 400, 0.9);
                var lp = VoiceBiquad.LowPass(rate, 2800, 0.9);
                var mid = VoiceBiquad.Peaking(rate, 1500, 1, 5);
                double sum = 0;
                int n = rate / 2;
                for (int i = 0; i < n; i++)
                {
                    float y = mid.Process(lp.Process(hp.Process(0.5f * (float)Math.Sin(2 * Math.PI * f * i / rate))));
                    if (i >= n / 2) sum += y * y;
                }
                double db = 20 * Math.Log10(Math.Sqrt(sum / (n / 2)) / (0.5 / Math.Sqrt(2)));
                int x = fx(f), yy = Mathf.Clamp(gy(db), 0, h - 1);
                if (prevX >= 0) Line(tex, prevX, prevY, x, yy, new Color32(141, 255, 154, 255));
                prevX = x;
                prevY = yy;
            }
            tex.Apply();
            File.WriteAllBytes(Path.Combine(OutDir, "radio_response.png"), tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            Debug.Log("[VoiceShots] radio_response ok");
        }

        private static void VLine(Texture2D t, int x, Color32 c) { for (int y = 0; y < t.height; y++) if (x >= 0 && x < t.width) t.SetPixel(x, y, c); }
        private static void HLine(Texture2D t, int y, Color32 c) { for (int x = 0; x < t.width; x++) if (y >= 0 && y < t.height) t.SetPixel(x, y, c); }
        private static void Line(Texture2D t, int x0, int y0, int x1, int y1, Color32 c)
        {
            int n = Mathf.Max(Mathf.Abs(x1 - x0), Mathf.Abs(y1 - y0), 1);
            for (int i = 0; i <= n; i++)
            {
                int x = x0 + (x1 - x0) * i / n, y = y0 + (y1 - y0) * i / n;
                for (int dy = -1; dy <= 1; dy++) if (y + dy >= 0 && y + dy < t.height && x >= 0 && x < t.width) t.SetPixel(x, y + dy, c);
            }
        }

        // ------------------------------------------------------------------------------------------ tiện ích

        private static PanelSettings MakePanel(RenderTexture rt, Color clear)
        {
            var panel = ScriptableObject.CreateInstance<PanelSettings>();
            panel.scaleMode = PanelScaleMode.ConstantPixelSize;
            panel.scale = 1.5f;
            panel.targetTexture = rt;
            panel.clearColor = true;
            panel.colorClearValue = clear;
            return panel;
        }

        private static void SavePng(RenderTexture rt, string path)
        {
            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            File.WriteAllBytes(path, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
        }

        /// <summary>Cập nhật và vẽ các panel runtime ngay trong Edit mode (batchmode không có vòng lặp khung).</summary>
        private static void PumpPanels()
        {
            Type util = typeof(UIDocument).Assembly.GetType("UnityEngine.UIElements.UIElementsRuntimeUtility");
            const BindingFlags F = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            if (util == null)
            {
                Debug.LogWarning("[VoiceShots] Không thấy UIElementsRuntimeUtility");
                return;
            }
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
