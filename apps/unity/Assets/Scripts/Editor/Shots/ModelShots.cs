using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;

namespace TenTides.EditorTools.Shots
{
    /// <summary>
    /// Chụp ảnh cận mô hình chi viện (UAV, thùng thả dù, tên lửa TOW) trong Edit mode, không cần map hay Play mode.
    /// Chạy: unity_exec.sh &lt;worktree&gt; TenTides.EditorTools.Shots.ModelShots.CaptureStreakModels
    /// Thư mục ảnh lấy từ biến môi trường TT_SHOTS_DIR (mặc định &lt;project&gt;/.shots). Asmdef TenTides.Editor không tham chiếu
    /// AirView/DestructionView nên gọi các builder qua reflection (tránh sửa asmdef dùng chung).
    /// </summary>
    public static class ModelShots
    {
        private const int Width = 1280;
        private const int Height = 800;

        private sealed class Subject
        {
            public string Name;
            public GameObject Root;
            public Vector3[] ViewDirs;
            public float Zoom = 1f;
        }

        public static void CaptureStreakModels()
        {
            string outDir = Environment.GetEnvironmentVariable("TT_SHOTS_DIR");
            if (string.IsNullOrEmpty(outDir)) outDir = Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? ".", ".shots");
            string tag = Environment.GetEnvironmentVariable("TT_SHOTS_TAG");
            if (string.IsNullOrEmpty(tag)) tag = "shot";
            Directory.CreateDirectory(outDir);

            var trash = new List<UnityEngine.Object>();
            var disposables = new List<IDisposable>();
            try
            {
                var subjects = new List<Subject>();

                object airBuilder = Create("TenTides.AirView.AirModelBuilder, TenTides.AirView");
                if (airBuilder is IDisposable d1) disposables.Add(d1);
                if (airBuilder != null)
                {
                    GameObject uav = GetRoot(Invoke(airBuilder, "BuildUav", "shot"));
                    GameObject drop = GetRoot(Invoke(airBuilder, "BuildAirdrop", "shot"));
                    GameObject tow = Invoke(airBuilder, "BuildTowMissile", "shot") as GameObject;
                    Add(subjects, "air_uav", uav, 1f, new Vector3(-0.8f, 0.45f, 0.9f), new Vector3(0.7f, -0.35f, -0.9f));
                    Add(subjects, "air_airdrop", drop, 1f, new Vector3(-0.9f, 0.25f, 0.8f), new Vector3(0.6f, -0.6f, 0.7f));
                    Add(subjects, "air_airdrop_crate", drop != null ? drop.transform.Find("CrateGroup")?.gameObject : null, 1f,
                        new Vector3(-0.9f, 0.55f, 0.8f));
                    Add(subjects, "air_tow", tow, 1f, new Vector3(-0.9f, 0.35f, 0.6f), new Vector3(0.6f, 0.25f, -0.9f));
                }

                object dropBuilder = Create("TenTides.DestructionView.AirdropModelBuilder, TenTides.DestructionView");
                if (dropBuilder is IDisposable d2) disposables.Add(d2);
                if (dropBuilder != null)
                {
                    GameObject drop = GetRoot(Invoke(dropBuilder, "Build", "shot", null));
                    Add(subjects, "destr_airdrop", drop, 1f, new Vector3(-0.9f, 0.25f, 0.8f));
                }

                // StreakWorld (DestructionView) dựng UAV/TOW trong hàm private; gọi qua reflection để chụp đúng thứ cảnh đang vẽ.
                Type swType = Type.GetType("TenTides.DestructionView.StreakWorld, TenTides.DestructionView");
                if (swType != null)
                {
                    var host = new GameObject("ShotStreakWorld");
                    host.SetActive(false);
                    trash.Add(host);
                    Component sw = host.AddComponent(swType);
                    swType.GetMethod("EnsureAssets", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(sw, null);
                    MethodInfo buildUav = swType.GetMethod("BuildUav", BindingFlags.Instance | BindingFlags.NonPublic);
                    MethodInfo buildTow = swType.GetMethod("BuildTow", BindingFlags.Instance | BindingFlags.NonPublic);
                    if (buildUav != null)
                    {
                        GameObject uav = GetRoot(buildUav.Invoke(sw, new object[] { "shot", 0f }));
                        Detach(uav);
                        Add(subjects, "streak_uav", uav, 1f, new Vector3(-0.8f, 0.45f, 0.9f));
                    }
                    if (buildTow != null)
                    {
                        Type pType = Type.GetType("TenTides.Net.Schema.ProjectileState, TenTides.Net");
                        object p = pType != null ? Activator.CreateInstance(pType) : null;
                        GameObject tow = GetRoot(buildTow.Invoke(sw, new object[] { "shot", p }));
                        Detach(tow);
                        Add(subjects, "streak_tow", tow, 1f, new Vector3(-0.9f, 0.35f, 0.6f));
                    }
                }

                RenderAll(subjects, outDir, tag, trash);
                for (int i = 0; i < subjects.Count; i++)
                {
                    if (subjects[i].Root != null && subjects[i].Root.transform.parent == null) trash.Add(subjects[i].Root);
                }
                Debug.Log($"[ModelShots] {subjects.Count} vật → {outDir}");
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
            finally
            {
                for (int i = trash.Count - 1; i >= 0; i--)
                {
                    if (trash[i] != null) UnityEngine.Object.DestroyImmediate(trash[i]);
                }
                for (int i = 0; i < disposables.Count; i++) disposables[i].Dispose();
            }
        }

        private static void RenderAll(List<Subject> subjects, string outDir, string tag, List<UnityEngine.Object> trash)
        {
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.62f, 0.70f, 0.82f);
            RenderSettings.ambientEquatorColor = new Color(0.46f, 0.47f, 0.46f);
            RenderSettings.ambientGroundColor = new Color(0.22f, 0.20f, 0.17f);
            RenderSettings.fog = false;

            var lightGo = new GameObject("ShotSun");
            trash.Add(lightGo);
            Light sun = lightGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 2.2f;
            sun.color = new Color(1f, 0.96f, 0.9f);
            sun.shadows = LightShadows.Soft;
            lightGo.transform.rotation = Quaternion.Euler(42f, -35f, 0f);

            var fillGo = new GameObject("ShotFill");
            trash.Add(fillGo);
            Light fill = fillGo.AddComponent<Light>();
            fill.type = LightType.Directional;
            fill.intensity = 0.45f;
            fill.color = new Color(0.75f, 0.82f, 1f);
            fill.shadows = LightShadows.None;
            fillGo.transform.rotation = Quaternion.Euler(20f, 150f, 0f);

            var camGo = new GameObject("ShotCam");
            trash.Add(camGo);
            Camera cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.52f, 0.58f, 0.64f);
            cam.fieldOfView = 30f;
            cam.nearClipPlane = 0.02f;
            cam.farClipPlane = 500f;
            cam.allowHDR = true;
            cam.allowMSAA = true;

            var rt = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32) { antiAliasing = 8 };
            var tex = new Texture2D(Width, Height, TextureFormat.RGB24, false);
            trash.Add(rt);
            trash.Add(tex);
            cam.targetTexture = rt;

            for (int i = 0; i < subjects.Count; i++)
            {
                // Chỉ bật vật đang chụp.
                for (int j = 0; j < subjects.Count; j++)
                {
                    if (subjects[j].Root != null) subjects[j].Root.SetActive(false);
                }
                Subject s = subjects[i];
                if (s.Root == null) continue;
                Transform rootT = s.Root.transform;
                Transform p = rootT.parent;
                while (p != null) { p.gameObject.SetActive(true); p = p.parent; }
                s.Root.SetActive(true);
                // Ẩn các nhóm khác khi chụp cận thùng (chỉ CrateGroup).
                Transform root = rootT.root;
                bool crateOnly = s.Name.EndsWith("_crate", StringComparison.Ordinal);
                if (crateOnly)
                {
                    root.gameObject.SetActive(true);
                    for (int c = 0; c < root.childCount; c++) root.GetChild(c).gameObject.SetActive(root.GetChild(c) == rootT);
                }
                else if (root != rootT)
                {
                    root.gameObject.SetActive(true);
                }
                else
                {
                    for (int c = 0; c < root.childCount; c++)
                    {
                        Transform ch = root.GetChild(c);
                        if (ch.name == "CrateGroup" || ch.name == "ChuteGroup" || ch.name == "LinesGroup") ch.gameObject.SetActive(true);
                    }
                }

                Bounds b = ComputeBounds(s.Root);
                float radius = Mathf.Max(0.2f, b.extents.magnitude);
                float dist = radius / Mathf.Sin(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * 0.92f / s.Zoom;
                for (int v = 0; v < s.ViewDirs.Length; v++)
                {
                    Vector3 dir = s.ViewDirs[v].normalized;
                    camGo.transform.position = b.center + dir * dist;
                    camGo.transform.LookAt(b.center);
                    cam.Render();
                    RenderTexture prev = RenderTexture.active;
                    RenderTexture.active = rt;
                    tex.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
                    tex.Apply();
                    RenderTexture.active = prev;
                    string file = Path.Combine(outDir, $"{tag}_{s.Name}_{v}.png");
                    File.WriteAllBytes(file, tex.EncodeToPNG());
                    Debug.Log($"[ModelShots] {file} (bounds {b.size}, renderers {CountDraws(s.Root)})");
                }
            }
            cam.targetTexture = null;
        }

        private static int CountDraws(GameObject root)
        {
            int n = 0;
            foreach (MeshRenderer r in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                MeshFilter mf = r.GetComponent<MeshFilter>();
                n += mf != null && mf.sharedMesh != null ? mf.sharedMesh.subMeshCount : 1;
            }
            return n;
        }

        private static Bounds ComputeBounds(GameObject root)
        {
            Renderer[] rs = root.GetComponentsInChildren<Renderer>(false);
            if (rs.Length == 0) return new Bounds(root.transform.position, Vector3.one);
            Bounds b = rs[0].bounds;
            for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
            return b;
        }

        private static void Add(List<Subject> list, string name, GameObject root, float zoom, params Vector3[] dirs)
        {
            if (root == null)
            {
                Debug.LogWarning($"[ModelShots] thiếu vật {name}");
                return;
            }
            list.Add(new Subject { Name = name, Root = root, Zoom = zoom, ViewDirs = dirs });
        }

        private static void Detach(GameObject go)
        {
            if (go != null) go.transform.SetParent(null, false);
        }

        private static object Create(string typeName)
        {
            Type t = Type.GetType(typeName);
            if (t == null)
            {
                Debug.LogWarning($"[ModelShots] không thấy kiểu {typeName}");
                return null;
            }
            return Activator.CreateInstance(t);
        }

        private static object Invoke(object target, string method, params object[] args)
        {
            MethodInfo m = target.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.Public);
            if (m == null)
            {
                Debug.LogWarning($"[ModelShots] không thấy hàm {method}");
                return null;
            }
            return m.Invoke(target, args);
        }

        private static GameObject GetRoot(object refs)
        {
            if (refs == null) return null;
            if (refs is GameObject go) return go;
            FieldInfo f = refs.GetType().GetField("Root", BindingFlags.Instance | BindingFlags.Public);
            return f?.GetValue(refs) as GameObject;
        }
    }
}
