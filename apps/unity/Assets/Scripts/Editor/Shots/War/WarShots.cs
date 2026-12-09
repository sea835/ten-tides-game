using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using TenTides.CommsView;
using TenTides.Core.MapGen;
using TenTides.Map;
using TenTides.Net.Schema;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace TenTides.EditorTools.WarShots
{
    /// <summary>
    /// Ảnh kiểm cho U3b (chạy bằng unity_exec.sh, không vào Play mode): tường vùng an toàn + vòng kế tiếp trên map island,
    /// và bản đồ chỉ huy war với dữ liệu giả. Ảnh ghi ra thư mục ngoài repo (OutDir).
    /// </summary>
    public static class WarShots
    {
        private const string OutDir = "/private/tmp/claude-501/-Users-haingo-ten-tides-game/584dca68-44aa-413d-8d59-d12aad54e962/scratchpad/par/war";

        // ------------------------------------------------------------------------------------------- vùng an toàn

        [MenuItem("Tools/Shots/War Zone")]
        public static void ZoneShots()
        {
            Directory.CreateDirectory(OutDir);
            LoadedMap map = null;
            var temp = new List<UnityEngine.Object>();
            try
            {
                map = MapLoader.Load("island", 1u, null);
                Func<double, double, double> h = ZoneWallView.BuildHeightLookup(map);

                var host = new GameObject("ZoneShotHost");
                temp.Add(host);
                ZoneWallView view = host.AddComponent<ZoneWallView>();

                // Vùng tâm web (0,0) bán kính 150, vòng kế tâm (30,20) bán kính 80.
                var state = new IslandState
                {
                    phase = "battle",
                    battleMode = "solo",
                    zone = new ZoneState { x = 0, z = 0, r = 150, nx = 30, nz = 20, nr = 80, stage = 2, shrinking = true },
                };
                view.Step(state, 1.0 / 60.0, h);

                var lightGo = new GameObject("ShotSun");
                temp.Add(lightGo);
                var light = lightGo.AddComponent<Light>();
                light.type = LightType.Directional;
                light.intensity = 1.2f;
                lightGo.transform.rotation = Quaternion.Euler(48f, -35f, 0f);
                RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
                RenderSettings.ambientLight = new Color(0.55f, 0.6f, 0.7f);

                float GroundY(double wx, double wz) => (float)h(wx, wz);

                // 1. Đứng trong vùng, gần tường (web z = +150 là Unity z = +150), nhìn ra tường.
                Shot("zone_inside_wall.png", new Vector3(-20f, GroundY(20, 60) + 22.0f, 60f), new Vector3(-10f, GroundY(10, 150) + 50f, 150f), 70f);
                // 2. Nhìn từ xa vào tường (đứng ngoài vùng).
                Shot("zone_outside_wall.png", new Vector3(80f, GroundY(-80, 300) + 25f, 300f), new Vector3(0f, GroundY(0, 150) + 30f, 150f), 70f);
                // 3. Tổng quan từ trên cao: tường và vòng kế tiếp bám đất.
                Shot("zone_overview.png", new Vector3(-30f, 330f, -260f), new Vector3(-10f, 0f, 20f), 62f);
                // 4. Sát vòng kế tiếp trên mặt đất (web điểm 0 của vòng: x = 110, z = 20 → Unity x = −110).
                Shot("zone_ring_ground.png", new Vector3(-80f, GroundY(80, 0) + 5f, -12f), new Vector3(-110f, GroundY(110, 20) + 1f, 20f), 70f);
            }
            finally
            {
                foreach (UnityEngine.Object o in temp) if (o != null) UnityEngine.Object.DestroyImmediate(o);
                map?.Dispose();
            }
        }

        private static void Shot(string file, Vector3 pos, Vector3 look, float fov)
        {
            var camGo = new GameObject("ShotCam");
            RenderTexture rt = null;
            try
            {
                Camera cam = camGo.AddComponent<Camera>();
                cam.transform.position = pos;
                cam.transform.LookAt(look);
                cam.fieldOfView = fov;
                cam.nearClipPlane = 0.3f;
                cam.farClipPlane = 1200f;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.55f, 0.72f, 0.92f);
                rt = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGB32);
                cam.targetTexture = rt;
                cam.Render();
                SavePng(rt, Path.Combine(OutDir, file));
            }
            finally
            {
                if (rt != null) rt.Release();
                UnityEngine.Object.DestroyImmediate(rt);
                UnityEngine.Object.DestroyImmediate(camGo);
            }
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
            Debug.Log("[WarShots] " + path);
        }

        // ------------------------------------------------------------------------------------------- bản đồ chỉ huy

        [MenuItem("Tools/Shots/War Command Map")]
        public static void CommandMapShot()
        {
            Directory.CreateDirectory(OutDir);
            const string mapId = "normandy";
            LoadedMap map = null;
            var temp = new List<UnityEngine.Object>();
            RenderTexture rt = null;
            try
            {
                map = MapLoader.Load(mapId, 1u, null);
                double half = map.Meta.half;

                IslandState state = FakeWar(half);
                var host = new GameObject("WarCommandShotHost");
                temp.Add(host);
                WarCommandController ctrl = host.AddComponent<WarCommandController>();
                ctrl.SetManualContext(state, "me");

                rt = new RenderTexture(1920, 1080, 0, RenderTextureFormat.ARGB32);
                var panel = ScriptableObject.CreateInstance<PanelSettings>();
                temp.Add(panel);
                panel.scaleMode = PanelScaleMode.ScaleWithScreenSize;
                panel.referenceResolution = new Vector2Int(1920, 1080);
                panel.targetTexture = rt;
                panel.clearColor = true;
                panel.colorClearValue = new Color(0.02f, 0.03f, 0.05f, 1f);

                var uiGo = new GameObject("ShotUI");
                temp.Add(uiGo);
                uiGo.SetActive(false);
                var doc = uiGo.AddComponent<UIDocument>();
                doc.panelSettings = panel;
                doc.visualTreeAsset = Resources.Load<VisualTreeAsset>(WarCommandController.UxmlResource);
                uiGo.SetActive(true);
                ctrl.BindRoot(doc.rootVisualElement);

                // Mở bản đồ, chọn tổ mình, giao hai lệnh (đánh chiếm + nấp giữ), rồi chọn thêm một nhóm đang khoanh.
                var open = new WarCommandInput { MapPressed = true };
                ctrl.StepFrame(state, "me", in open, 0);
                WarCommandModel m = ctrl.Model;
                m.NowMs = () => 100.0;
                // Chạy layout trước để phần tử bản đồ có kích thước, rồi nạp nền + khu công trình của bản đồ.
                PumpPanels(rt);
                WarCommandMapElement el = ctrl.MapElement;
                el.Bind(m, half, WarMaps.SitesOf(mapId), WarCommandBackdrop.Build(WarMaps.TerrainOf(mapId).HeightAt, half));

                ctrl.StepFrame(state, "me", new WarCommandInput { SelectSquadPressed = true }, 10);
                m.PointerDown(1, new WarPoint(-60, 40), false);
                m.PointerMove(new WarPoint(-60 + 38, 40));
                m.PointerUp(1, new WarPoint(-60 + 38, 40), false);

                m.PointerDown(0, new WarPoint(-240, -120), false);
                m.PointerUp(0, new WarPoint(-120, 0), false);
                m.PointerDown(1, new WarPoint(120, -60), true);
                m.PointerMove(new WarPoint(120 + 25, -60));
                m.PointerUp(1, new WarPoint(120 + 25, -60), true);

                // Đang khoanh chọn nhóm mới và đang kéo một vùng phải.
                m.PointerDown(0, new WarPoint(-220, -200), false);
                m.PointerMove(new WarPoint(-90, -60));
                m.PointerUp(0, new WarPoint(-90, -60), false);
                m.PointerDown(0, new WarPoint(-250, 120), false);
                m.PointerMove(new WarPoint(-130, 230));
                m.PointerDown(1, new WarPoint(-40, -120), false);
                m.PointerMove(new WarPoint(-40 + 50, -120));

                ctrl.StepFrame(state, "me", default, 20);
                el.MyYawRad = 0.6f;
                el.Refresh(true);

                PumpPanels(rt);
                SavePng(rt, Path.Combine(OutDir, "war_command_map.png"));
                Debug.Log("[WarShots] mapSize=" + el.MapTransform.Size + " selected=" + m.Selected.Count + " orders=" + m.Orders.Count);
            }
            finally
            {
                foreach (UnityEngine.Object o in temp) if (o != null) UnityEngine.Object.DestroyImmediate(o);
                if (rt != null) rt.Release();
                UnityEngine.Object.DestroyImmediate(rt);
                map?.Dispose();
            }
        }

        /// <summary>Cập nhật và vẽ các panel runtime ngay trong Edit mode (batchmode không có vòng lặp khung).</summary>
        private static void PumpPanels(RenderTexture rt)
        {
            Type util = typeof(UIDocument).Assembly.GetType("UnityEngine.UIElements.UIElementsRuntimeUtility");
            const BindingFlags F = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            if (util == null)
            {
                Debug.LogWarning("[WarShots] Không thấy UIElementsRuntimeUtility");
                return;
            }
            MethodInfo update = util.GetMethod("UpdatePanels", F, null, Type.EmptyTypes, null);
            MethodInfo repaintOffscreen = util.GetMethod("RenderOffscreenPanels", F, null, Type.EmptyTypes, null);
            MethodInfo repaintOverlay = null;
            Debug.Log("[WarShots] update=" + (update != null) + " offscreen=" + (repaintOffscreen != null) + " overlay=" + (repaintOverlay != null));
            MethodInfo sorted = util.GetMethod("GetSortedPlayerPanels", F, null, Type.EmptyTypes, null);
            MethodInfo repaintPanels = util.GetMethod("RepaintPanels", F);
            var panels = sorted?.Invoke(null, null) as System.Collections.IEnumerable;
            int n = 0;
            if (panels != null) foreach (object _ in panels) n++;
            Debug.Log("[WarShots] runtime panels=" + n + " repaintPanels=" + (repaintPanels != null));
            for (int i = 0; i < 6; i++)
            {
                update?.Invoke(null, null);
                repaintPanels?.Invoke(null, new object[] { true });
                repaintOffscreen?.Invoke(null, null);
            }
        }

        /// <summary>Trận war giả: 50 lính máy phe xanh rải quanh chỗ mình, 8 lính đỏ, 7 cứ điểm.</summary>
        private static IslandState FakeWar(double half)
        {
            var s = new IslandState { mode = "battle", battleMode = "war", phase = "battle", worldSeed = 1 };
            var rnd = new System.Random(11);
            s.players["me"] = new PlayerState { name = "Toi", team = "blue", bot = false, alive = true, x = -150, z = 80 };
            for (int i = 1; i <= 49; i++)
            {
                double a = rnd.NextDouble() * Math.PI * 2;
                double r = 20 + rnd.NextDouble() * 200;
                s.players["bot" + i] = new PlayerState
                {
                    name = "bot" + i,
                    team = "blue",
                    bot = true,
                    alive = i % 11 != 0,
                    x = Math.Max(-half + 10, Math.Min(half - 10, -130 + Math.Cos(a) * r)),
                    z = Math.Max(-half + 10, Math.Min(half - 10, 20 + Math.Sin(a) * r * 0.8)),
                };
            }
            for (int i = 1; i <= 8; i++)
            {
                s.players["bot" + (50 + i)] = new PlayerState { name = "r" + i, team = "red", bot = true, alive = true, x = 150 + i * 10, z = -80 + i * 12 };
            }
            string[] owners = { "blue", "blue", "", "red", "red", "", "blue" };
            string[] ids = { "A", "B", "C", "D", "E", "F", "G" };
            for (int i = 0; i < ids.Length; i++)
            {
                double t = (i + 0.5) / ids.Length;
                s.flags[ids[i]] = new FlagState
                {
                    name = ids[i],
                    x = -half * 0.75 + t * half * 1.5,
                    z = Math.Sin(t * 5.0) * half * 0.45,
                    r = 15,
                    owner = owners[i],
                };
            }
            return s;
        }
    }
}
