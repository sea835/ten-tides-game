using System;
using System.Collections.Generic;
using System.IO;
using TenTides.Core.Fire;
using TenTides.Core.Weapons;
using TenTides.Settings;
using TenTides.Weapons;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TenTides.EditorTools.Shots
{
    /// <summary>
    /// wfp-shots: ảnh súng trên tay đúng khung FPS trong trận (camera chính FOV 75°, camera súng FOV GunHold.ViewmodelFov, 1600×900, UpdateViewModel
    /// như trong game). Chạy: <c>TT_SHOT_DIR=&lt;thư mục&gt; unity_exec.sh &lt;worktree&gt; TenTides.EditorTools.Shots.WfpShots.All</c>
    /// (hoặc từng nhóm: Hip, Ads, Bolt, Rails). Ra: wfp_hip_*.png, wfp_ads_*.png, wfp_bolt_*_{lift,pull,push}.png, wfp_rail_*.png.
    /// Ngắm (ADS) chụp khi chưa bật kính (Scoped = false) để còn thấy súng và ống ngắm; ở game thật súng ẩn khi ADS &gt; 0,85 với ống phóng đại.
    /// </summary>
    public static class WfpShots
    {
        private const int W = 1600;
        private const int H = 900;
        private const float WorldFov = 75f;
        private const float Dt = 1f / 60f;

        private sealed class Stage : IDisposable
        {
            public readonly List<Object> Created = new List<Object>();
            public Camera Cam;
            public WeaponViewModel Vm;
            public WeaponDef Def;
            public string Sight = "";
            public FireState Fs = new FireState();
            public FireStance Stance = new FireStance { FirstPerson = true };
            public double NowMs = 10000.0;

            public void Dispose()
            {
                for (int i = Created.Count - 1; i >= 0; i--)
                {
                    if (Created[i] != null) Object.DestroyImmediate(Created[i]);
                }

                Created.Clear();
            }
        }

        public static void All()
        {
            Hip();
            Ads();
            Bolt();
            Rails();
        }

        /// <summary>Tám khẩu ở tư thế hông.</summary>
        public static void Hip()
        {
            foreach (string id in new[] { "p92", "ump45", "m416", "akm", "m249", "awm", "kar98k", "s1897" })
            {
                using (Stage st = Build(id, ""))
                {
                    Step(st, 90);
                    Save(Capture(st.Cam), "wfp_hip_" + id + ".png");
                }
            }
        }

        /// <summary>m416 + chấm đỏ và awm + ống 8x khi ngắm (ADS, chưa bật kính).</summary>
        public static void Ads()
        {
            foreach ((string id, string sight) in new[] { ("m416", "reddot"), ("awm", "x8") })
            {
                using (Stage st = Build(id, sight))
                {
                    st.Stance.Aiming = true;
                    st.Stance.AdsT = 1.0;
                    Step(st, 120);
                    Save(Capture(st.Cam), $"wfp_ads_{id}_{sight}.png");
                }
            }
        }

        /// <summary>awm và kar98k ở lúc nâng cần, kéo khoá, đẩy khoá (mốc theo BoltCycle).</summary>
        public static void Bolt()
        {
            foreach (string id in new[] { "awm", "kar98k" })
            {
                using (Stage st = Build(id, ""))
                {
                    Step(st, 60);
                    double w = BoltCycle.Window(st.Def.Rpm);
                    st.Fs.Gun.LastShot = st.NowMs; // vừa bắn xong
                    double t0 = st.NowMs;
                    foreach ((string name, double frac) in new[] { ("lift", 0.30), ("pull", 0.59), ("push", 0.70) })
                    {
                        double target = t0 + (BoltCycle.StartDelay + w * frac) * 1000.0;
                        while (st.NowMs + Dt * 1000.0 <= target) Step(st, 1);
                        Save(Capture(st.Cam), $"wfp_bolt_{id}_{name}.png");
                    }
                }
            }
        }

        /// <summary>Cận cảnh ray + ống ngắm nhìn từ bên phải súng.</summary>
        public static void Rails()
        {
            foreach ((string id, string sight) in new[] { ("akm", "x4"), ("ump45", "x4"), ("scar", "x8"), ("awm", "x20") })
            {
                using (Stage st = Build(id, sight))
                {
                    Step(st, 90);
                    GunSpecs.RailSeat seat = GunSpecs.RailSeatOf(id);
                    Transform g = st.Vm.GunGroup;
                    var go = new GameObject("WfpRailCam");
                    st.Created.Add(go);
                    var cam = go.AddComponent<Camera>();
                    cam.clearFlags = CameraClearFlags.SolidColor;
                    cam.backgroundColor = new Color(0.55f, 0.7f, 0.9f);
                    cam.fieldOfView = 32f;
                    cam.nearClipPlane = 0.02f;
                    cam.farClipPlane = 20f;
                    cam.cullingMask = ~0;
                    Vector3 focus = g.TransformPoint(new Vector3(0f, seat.Y + 0.02f, seat.Z0));
                    go.transform.position = g.TransformPoint(new Vector3(0.62f, seat.Y + 0.05f, seat.Z0 + 0.06f));
                    go.transform.rotation = Quaternion.LookRotation(focus - go.transform.position, g.up);
                    Save(Capture(cam), $"wfp_rail_{id}_{sight}.png");
                }
            }
        }

        // ---------------------------------------------------------------- sân khấu

        private static Stage Build(string weaponId, string sight)
        {
            // FOV game 75°: WeaponViewModel đọc GameSettings.Current.fov cho camera súng (GunHold.ViewmodelFov).
            GameSettings.Update(d => { d.fov = WorldFov; return d; }, false, false);

            var st = new Stage { Sight = sight ?? "" };
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.55f, 0.58f, 0.62f);
            RenderSettings.fog = false;

            var sunGo = new GameObject("Wfp_Sun");
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.3f;
            sunGo.transform.rotation = Quaternion.Euler(48f, -28f, 0f);
            st.Created.Add(sunGo);

            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.transform.localScale = new Vector3(40f, 1f, 40f);
            var gm = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            gm.SetColor("_BaseColor", new Color(0.36f, 0.4f, 0.28f));
            ground.GetComponent<Renderer>().sharedMaterial = gm;
            st.Created.Add(ground);
            st.Created.Add(gm);

            var camGo = new GameObject("Wfp_Cam") { tag = "MainCamera" };
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = WorldFov;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 300f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.55f, 0.7f, 0.9f);
            camGo.transform.SetPositionAndRotation(new Vector3(0f, 1.6f, 0f), Quaternion.identity);
            st.Created.Add(camGo);
            st.Cam = cam;

            var db = UnityEditor.AssetDatabase.LoadAssetAtPath<WeaponDatabase>("Assets/Prefabs/Weapons/WeaponDatabase.asset");
            var vmGo = new GameObject("Wfp_VM");
            st.Created.Add(vmGo);
            st.Vm = vmGo.AddComponent<WeaponViewModel>();
            st.Vm.SkinOverride = "";
            st.Vm.Initialize(db, db.Tables, cam);
            st.Def = db.Tables.Catalog.Weapons[weaponId];
            st.Fs.Gun.Weapon = weaponId;
            st.Stance.Zoom = 1.0;
            Step(st, 1);
            if (st.Vm.ViewCamera != null) st.Vm.ViewCamera.aspect = (float)W / H;
            return st;
        }

        private static void Step(Stage st, int frames)
        {
            for (int i = 0; i < frames; i++)
            {
                st.NowMs += Dt * 1000.0;
                st.Vm.UpdateViewModel(st.NowMs, Dt, true, true, st.Def, st.Sight, "", 30, st.Fs, st.Stance, Vector3.zero, 0f, 0f, 0.0, 0.0, 0f, false);
            }
        }

        private static Texture2D Capture(Camera cam)
        {
            var rt = RenderTexture.GetTemporary(W, H, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            cam.targetTexture = rt;
            for (int i = 0; i < 2; i++) cam.Render();
            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            cam.targetTexture = null;
            RenderTexture.ReleaseTemporary(rt);
            return tex;
        }

        private static void Save(Texture2D tex, string file)
        {
            File.WriteAllBytes(Path.Combine(FeelShots.ShotDir(), file), tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            Debug.Log("[WfpShots] " + file);
        }
    }
}
