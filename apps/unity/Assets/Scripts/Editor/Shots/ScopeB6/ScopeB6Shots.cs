using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using TenTides.Character;
using TenTides.Map;
using TenTides.Net;
using TenTides.UI;
using TenTides.Weapons;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace TenTides.EditorTools.Shots
{
    /// <summary>
    /// Ảnh kiểm B-GUN-6 (Edit mode, camera tạm, không vào Play mode):
    /// <c>unity_exec.sh $PWD TenTides.EditorTools.Shots.ScopeB6Shots.Scopes</c> (ống 4x/8x: tâm đúng, lệch phải, nín thở, cạn hơi) và
    /// <c>... .Glints</c> (lính địch cách 150 m, nòng 0°/5°/15° về camera). Ảnh ghi vào thư mục biến môi trường SCOPEB6_SHOTS
    /// (mặc định &lt;repo&gt;/.unity-test/shots-scopeb6).
    /// </summary>
    public static class ScopeB6Shots
    {
        private const int W = 1920;
        private const int H = 1080;
        private const string SoldierPrefabPath = "Assets/Prefabs/Soldier.prefab";

        private static string OutDir
        {
            get
            {
                string d = Environment.GetEnvironmentVariable("SCOPEB6_SHOTS");
                if (string.IsNullOrEmpty(d)) d = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "..", ".unity-test", "shots-scopeb6"));
                Directory.CreateDirectory(d);
                return d;
            }
        }

        private static void Save(Texture2D tex, string name)
        {
            string path = Path.Combine(OutDir, name + ".png");
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Debug.Log("[ScopeB6Shots] wrote " + path);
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

        // ---------------------------------------------------------------- ống ngắm

        private sealed class State
        {
            public string Name;
            public string Label;
            public Vector2 Parallax;
            public int HoldFrames;
            public int ExtraFrames;
        }

        /// <summary>Ống 4x và 8x: tâm đúng, mắt lệch phải, nín thở, cạn hơi (cùng nền map frontier).</summary>
        public static void Scopes()
        {
            WeaponTables tables = WeaponTables.LoadDefault();
            LoadedMap map = null;
            var light = new GameObject("shots-sun");
            try
            {
                var l = light.AddComponent<Light>();
                l.type = LightType.Directional;
                l.intensity = 1.4f;
                light.transform.rotation = Quaternion.Euler(48f, -30f, 0f);
                RenderSettings.ambientMode = AmbientMode.Flat;
                RenderSettings.ambientLight = new Color(0.55f, 0.6f, 0.68f);
                map = MapLoader.Load("frontier", 1u, null);

                var states = new[]
                {
                    new State { Name = "centered", Label = "tam dung", Parallax = Vector2.zero },
                    new State { Name = "eye_right", Label = "lech phai", Parallax = new Vector2(22f, 4f) },
                    new State { Name = "held", Label = "nin tho", Parallax = new Vector2(22f, 4f), HoldFrames = 60 },
                    new State { Name = "exhausted", Label = "can hoi", Parallax = Vector2.zero, HoldFrames = 60 * 4 + 20, ExtraFrames = 6 },
                };
                foreach (string sight in new[] { "x4", "x8" })
                {
                    var tiles = new List<Texture2D>();
                    foreach (State st in states)
                    {
                        Texture2D t = ShotScope(map, tables, sight, st);
                        Save(t, $"scope_{sight}_{st.Name}");
                        tiles.Add(t);
                    }

                    Texture2D grid = Grid(tiles, 2, 960, 540);
                    Save(grid, $"scope_{sight}_grid");
                    Object.DestroyImmediate(grid);
                    foreach (Texture2D t in tiles) Object.DestroyImmediate(t);
                }
            }
            finally
            {
                Object.DestroyImmediate(light);
                map?.Dispose();
            }
        }

        private static Texture2D ShotScope(LoadedMap map, WeaponTables tables, string sight, State st)
        {
            var sd = tables.Catalog.Sights[sight];
            float camFov = (float)(2.0 * Math.Atan(Math.Tan(70.0 * Math.PI / 360.0) / sd.Zoom) * 180.0 / Math.PI);
            Vector3 spot = map.FlagsRoot != null && map.FlagsRoot.childCount > 0 ? map.FlagsRoot.GetChild(0).position + new Vector3(25f, 0f, 0f) : Vector3.zero;
            float gy = map.Terrain != null ? map.Terrain.SampleHeight(new Vector3(spot.x, 0f, spot.z)) + map.Terrain.transform.position.y : 0f;
            Texture2D bg = RenderWorld(new Vector3(spot.x, gy + 1.7f, spot.z), new Vector3(spot.x, gy + 4f, spot.z + 120f), camFov);

            var s = new ScopeState
            {
                Active = true,
                AdsT = 1f,
                Zoom = (float)sd.Zoom,
                Reticle = ScopeMath.ReticleOf(sd.Reticle),
                SightName = sd.Name,
                ZeroMeters = 100f,
                BulletVelocity = 850f,
                MaxRangeMeters = 600f,
                CameraFovDeg = camFov,
            };
            ScopeMath.ComputeTicks(s.Zoom, s.BulletVelocity, s.ZeroMeters, s.MaxRangeMeters, camFov, 70f, H, s.Ticks);
            bool hold = st.Name == "held" || st.Name == "exhausted";
            for (int i = 0; i < st.HoldFrames; i++) s.StepBreath(1f / 60f, hold);
            for (int i = 0; i < st.ExtraFrames; i++) s.StepBreath(1f / 60f, hold);

            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32);
            var ps = ScriptableObject.CreateInstance<PanelSettings>();
            ps.scaleMode = PanelScaleMode.ConstantPixelSize;
            ps.targetTexture = rt;
            ps.clearColor = true;
            ps.colorClearValue = new Color(0f, 0f, 0f, 0f);
            var go = new GameObject("shots-ui");
            try
            {
                var doc = go.AddComponent<UIDocument>();
                doc.panelSettings = ps;
                VisualElement root = doc.rootVisualElement;
                var bgEl = new VisualElement { name = "shots-bg" };
                bgEl.style.position = Position.Absolute;
                bgEl.style.left = 0f;
                bgEl.style.right = 0f;
                bgEl.style.top = 0f;
                bgEl.style.bottom = 0f;
                bgEl.style.backgroundImage = new StyleBackground(Background.FromTexture2D(bg));
                root.Add(bgEl);
                var scope = new ScopeElement();
                root.Add(scope);
                scope.Apply(s, true, st.Parallax, W, H);
                Capture(doc, rt);
                // Chạy lại Apply sau layout để có contentRect (lần đầu chưa có kích thước).
                scope.Apply(s, true, st.Parallax, W, H);
                scope.MarkDirtyRepaint();
                Capture(doc, rt);
                Texture2D ui = ReadBack(rt);
                return ui;
            }
            finally
            {
                Object.DestroyImmediate(go);
                Object.DestroyImmediate(ps);
                rt.Release();
                Object.DestroyImmediate(rt);
                Object.DestroyImmediate(bg);
            }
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

        private static void Capture(UIDocument doc, RenderTexture rt)
        {
            for (int i = 0; i < 3; i++) Pump();
            IPanel panel = doc.rootVisualElement.panel;
            Type t = typeof(UIDocument).Assembly.GetType("UnityEngine.UIElements.UIElementsRuntimeUtility");
            MethodInfo rp = t.GetMethod("RepaintPanel", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            if (panel == null || rp == null) return;
            for (int i = 0; i < 4; i++)
            {
                Pump();
                RenderTexture.active = rt;
                rp.Invoke(null, new object[] { panel });
            }
        }

        private static Texture2D RenderWorld(Vector3 pos, Vector3 lookAt, float fov)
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
                Object.DestroyImmediate(camGo);
                rt.Release();
                Object.DestroyImmediate(rt);
            }
        }

        /// <summary>Ghép ảnh thành lưới cols cột, thu về ô tw×th (ảnh gốc giữ nguyên, không giải phóng).</summary>
        private static Texture2D Grid(List<Texture2D> tiles, int cols, int tw, int th)
        {
            int rows = (tiles.Count + cols - 1) / cols;
            var g = new Texture2D(tw * cols, th * rows, TextureFormat.RGBA32, false);
            for (int i = 0; i < tiles.Count; i++)
            {
                var rt = RenderTexture.GetTemporary(tw, th, 0);
                Graphics.Blit(tiles[i], rt);
                RenderTexture prev = RenderTexture.active;
                RenderTexture.active = rt;
                var small = new Texture2D(tw, th, TextureFormat.RGBA32, false);
                small.ReadPixels(new Rect(0, 0, tw, th), 0, 0);
                small.Apply();
                RenderTexture.active = prev;
                RenderTexture.ReleaseTemporary(rt);
                int cx = i % cols, cy = rows - 1 - i / cols;
                g.SetPixels(cx * tw, cy * th, tw, th, small.GetPixels());
                Object.DestroyImmediate(small);
            }

            g.Apply();
            return g;
        }

        // ---------------------------------------------------------------- chớp kính địch

        private static double _now = 1.0;

        /// <summary>Lính địch tỉa AWM cách 150 m, nòng lệch 0°, 5°, 15° so với hướng tới camera: chớp mạnh / vừa / không.</summary>
        public static void Glints()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.55f, 0.58f, 0.62f);
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.6f;
            sun.transform.rotation = Quaternion.Euler(40f, 160f, 0f);

            var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ground.transform.position = new Vector3(0f, -0.5f, 0f);
            ground.transform.localScale = new Vector3(1200f, 1f, 1200f);
            Tint(ground, new Color(0.34f, 0.42f, 0.27f));
            Physics.SyncTransforms();

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(SoldierPrefabPath);
            GameObject sol = Object.Instantiate(prefab, Vector3.zero, Quaternion.identity);
            var anim = sol.GetComponent<SoldierAnimator>();
            anim.EnsureInitialized();
            anim.SetGroundProbeSettings(Physics.DefaultRaycastLayers, true);
            var camGo = new GameObject("GlintCam");
            Camera cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.62f, 0.74f, 0.86f);
            cam.nearClipPlane = 0.3f;
            cam.farClipPlane = 2000f;
            try
            {
                Step(anim, 90, true);
                ScopeGlint glint = sol.GetComponent<ScopeGlint>();
                glint.EnemyOverride = true;
                glint.CameraOverride = cam;
                glint.TimeOverride = 0.9f;
                Transform gun = null;
                foreach (Transform t in sol.GetComponentsInChildren<Transform>(true)) if (t.name == "Weapon_awm") gun = t;
                Vector3 lens = gun.TransformPoint(new Vector3(0f, 0.16f + ScopeGlint.LensHeightAboveSight, ScopeGlint.LensForward));

                Material gm = ScopeGlint.SharedMaterial;
                Step(anim, 2, true);
                cam.transform.position = lens + gun.forward * 150f;
                cam.transform.LookAt(lens);
                Step(anim, 2, true);
                gm = ScopeGlint.SharedMaterial;
                if (gm != null)
                {
                    File.WriteAllText(Path.Combine(OutDir, "material.log"), $"shader={gm.shader.name} queue={gm.renderQueue} src={gm.GetFloat("_SrcBlend")} dst={gm.GetFloat("_DstBlend")} surface={(gm.HasProperty("_Surface") ? gm.GetFloat("_Surface") : -1)} blend={(gm.HasProperty("_Blend") ? gm.GetFloat("_Blend") : -1)} kw={string.Join(",", gm.shaderKeywords)} tex={(gm.mainTexture != null ? gm.mainTexture.name : "null")} baseMap={(gm.HasProperty("_BaseMap") ? (gm.GetTexture("_BaseMap") != null ? "set" : "null") : "none")} cornerA={(gm.mainTexture is Texture2D t2 ? t2.GetPixel(0, 0).a : -1f)} centerA={(gm.mainTexture is Texture2D t3 ? t3.GetPixel(32, 32).a : -1f)} ztest={(gm.HasProperty("_ZTest") ? gm.GetFloat("_ZTest") : -1)} colorMode={(gm.HasProperty("_ColorMode") ? gm.GetFloat("_ColorMode") : -1)} cull={(gm.HasProperty("_Cull") ? gm.GetFloat("_Cull") : -1)} soft={(gm.HasProperty("_SoftParticlesEnabled") ? gm.GetFloat("_SoftParticlesEnabled") : -1)}\n");
                }

                foreach (float dist in new[] { 150f, 350f })
                {
                    var wide = new List<Texture2D>();
                    var tele = new List<Texture2D>();
                    foreach (float angle in new[] { 0f, 5f, 15f })
                    {
                        cam.transform.position = lens + Quaternion.AngleAxis(angle, gun.up) * gun.forward * dist;
                        cam.transform.LookAt(lens);
                        Step(anim, 2, true);
                        string tag = $"d{dist:0}_a{angle:0}";
                        // Góc rộng (FOV 25° ≈ 4x zoom tay) và ống phóng đại 8x (FOV ≈ 8,8°) nhìn vào lính.
                        cam.fieldOfView = Mathf.Lerp(8f, 3.6f, dist / 350f) * 2.2f;
                        wide.Add(Render(cam, $"glint_{tag}_wide"));
                        cam.fieldOfView = 70f / 8f;
                        tele.Add(Render(cam, $"glint_{tag}_8x"));
                        File.AppendAllText(Path.Combine(OutDir, "glint.log"), $"{tag}: angle={glint.AngleDeg:F2} intensity={glint.Intensity:F3} size={glint.SizeMeters:F2} m\n");
                    }

                    Texture2D gw = Grid(wide, 3, 640, 360);
                    Save(gw, $"glint_d{dist:0}_wide_grid");
                    Object.DestroyImmediate(gw);
                    Texture2D gt = Grid(tele, 3, 640, 360);
                    Save(gt, $"glint_d{dist:0}_8x_grid");
                    Object.DestroyImmediate(gt);
                    foreach (Texture2D t in wide) Object.DestroyImmediate(t);
                    foreach (Texture2D t in tele) Object.DestroyImmediate(t);
                }
            }
            finally
            {
                anim.ResetAnimatorState();
                SoldierFootFx.Dispose();
                FootFxWorld.Reset();
                Object.DestroyImmediate(sol);
                Object.DestroyImmediate(camGo);
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            }
        }

        private static void Step(SoldierAnimator a, int frames, bool aiming)
        {
            var m = new RemoteSoldierMotion { Speed = 0f, Hp = 100f, Weapon = "awm", Sight = "", Aiming = aiming };
            a.ApplyMotion(in m);
            Physics.SyncTransforms();
            for (int f = 0; f < frames; f++)
            {
                _now += 1.0 / 60.0;
                a.Step(1f / 60f, _now);
            }
        }

        private static void Tint(GameObject g, Color c)
        {
            var mat = new Material(TenTides.Settings.ShaderLibrary.ResolveLit()) { name = "ShotMat" };
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);
            g.GetComponent<Renderer>().sharedMaterial = mat;
        }

        private static Texture2D Render(Camera cam, string name)
        {
            var rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            RenderTexture prev = RenderTexture.active;
            cam.targetTexture = rt;
            cam.Render();
            Texture2D tex = ReadBack(rt);
            cam.targetTexture = null;
            RenderTexture.active = prev;
            rt.Release();
            Object.DestroyImmediate(rt);
            Save(tex, name);
            return tex;
        }
    }
}
