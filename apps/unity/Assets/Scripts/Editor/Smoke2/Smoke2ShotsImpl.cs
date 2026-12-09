using System;
using System.Collections.Generic;
using System.IO;
using TenTides.AirView;
using TenTides.DestructionView;
using TenTides.Net.Schema;
using TenTides.VehiclesView;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace TenTides.Smoke2Editor
{
    /// <summary>
    /// Ảnh kiểm SMOKE-2 (Edit mode, camera tạm, mặt đất phẳng): khói xác xe/trực thăng (VehicleModelBuilder/AirModelBuilder) và
    /// khói StreakWorld (cọc pháo kích + vệt tên lửa TOW). Có ảnh "trước" dựng lại từ cùng vị trí hạt bằng khối cầu unlit như bản cũ.
    /// Chạy qua TenTides.EditorTools.Shots.SmokeShots.Smoke2 (TT_SHOT_DIR = thư mục ảnh).
    /// </summary>
    public static class Smoke2ShotsImpl
    {
        private const int W = 1280;
        private const int H = 800;

        private static string ShotDir()
        {
            string dir = Environment.GetEnvironmentVariable("TT_SHOT_DIR");
            if (string.IsNullOrEmpty(dir)) dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../Temp/Smoke2Shots"));
            Directory.CreateDirectory(dir);
            return dir;
        }

        public static void All()
        {
            bool async = ShaderUtil.allowAsyncCompilation;
            ShaderUtil.allowAsyncCompilation = false;
            try
            {
                Wrecks();
                Streak();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
            finally
            {
                ShaderUtil.allowAsyncCompilation = async;
            }
        }

        // ------------------------------------------------------------------ xác xe + trực thăng

        private static void Wrecks()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var created = new List<Object>();
            var air = new AirModelBuilder();
            var veh = new VehicleModelBuilder();
            try
            {
                SetAmbient();
                Light sun = MakeSun(created, Quaternion.Euler(38f, 120f, 0f), 1.25f);
                MakeGround(created, 80f);

                VehicleVisualRefs tank = veh.Build("tank_w", "tank", "blue", true);
                tank.Root.transform.SetPositionAndRotation(new Vector3(-5f, 0f, 0f), Quaternion.Euler(0f, 30f, 0f));
                VehicleVisualRefs jeep = veh.Build("jeep_w", "jeep", "red", true);
                jeep.Root.transform.SetPositionAndRotation(new Vector3(6f, 0f, 2f), Quaternion.Euler(0f, -50f, 0f));
                AirVisualRefs heli = air.BuildHeli("heli_w", "blue", true);
                heli.Root.transform.SetPositionAndRotation(new Vector3(18f, 0f, -3f), Quaternion.Euler(0f, 200f, 0f));
                created.Add(tank.Root);
                created.Add(jeep.Root);
                created.Add(heli.Root);

                // Hai nhịp để WreckSinceSec đặt ở nhịp đầu và khói đã cuộn lên ở nhịp sau.
                for (int step = 0; step < 2; step++)
                {
                    double t = 100.0 + step * 4.0;
                    VehicleModelBuilder.AnimateWreckFire(tank, true, 1f, 2.2f, t);
                    VehicleModelBuilder.AnimateWreckFire(jeep, true, 0.7f, 1.4f, t);
                    AirModelBuilder.AnimateWreckFire(heli, true, 0.85f, 2.2f, t);
                }

                Camera cam = MakeCamera(created, new Vector3(2f, 3.5f, -42f), new Vector3(6f, 7f, 0f), 46f);
                sun.transform.rotation = Quaternion.Euler(38f, 120f, 0f);
                Save(cam, "smoke2_wreck_after_sidelit.png");

                // Ngược sáng: nắng thấp từ phía sau đống khói hướng về camera.
                sun.transform.rotation = Quaternion.Euler(14f, -4f, 0f);
                Save(cam, "smoke2_wreck_after_backlit.png");

                // Trước (dựng lại): cùng vị trí/kích cỡ hạt nhưng là khối cầu unlit mờ như bản cũ.
                var oldDark = UnlitTransparent(created, new Color(0.09f, 0.09f, 0.09f, 0.5f));
                var oldLight = UnlitTransparent(created, new Color(0.23f, 0.22f, 0.20f, 0.32f));
                var spheres = new List<Object>();
                AddEmulatedSpheres(spheres, tank.SmokePs, oldDark, oldLight, 2);
                AddEmulatedSpheres(spheres, jeep.SmokePs, oldDark, oldLight, 2);
                AddEmulatedSpheres(spheres, heli.SmokePs, oldDark, oldLight, 0);
                tank.SmokePs.GetComponent<ParticleSystemRenderer>().enabled = false;
                jeep.SmokePs.GetComponent<ParticleSystemRenderer>().enabled = false;
                heli.SmokePs.GetComponent<ParticleSystemRenderer>().enabled = false;
                sun.transform.rotation = Quaternion.Euler(38f, 120f, 0f);
                Save(cam, "smoke2_wreck_before_spheres_sidelit.png");
                Cleanup(spheres);
            }
            finally
            {
                Cleanup(created);
                veh.Dispose();
                air.Dispose();
            }
        }

        /// <summary>Khối cầu thay cho từng hạt khói (đường kính = cạnh quad / 1,5), đúng vị trí thế giới của hạt.</summary>
        private static void AddEmulatedSpheres(List<Object> into, ParticleSystem ps, Material dark, Material light, int lightMod)
        {
            var buf = new ParticleSystem.Particle[ps.main.maxParticles];
            int n = ps.GetParticles(buf);
            for (int i = 0; i < n; i++)
            {
                var s = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Object.DestroyImmediate(s.GetComponent<Collider>());
                s.transform.position = ps.transform.TransformPoint(buf[i].position);
                s.transform.localScale = Vector3.one * (buf[i].startSize / AirModelBuilder.WreckQuadScale);
                var mr = s.GetComponent<MeshRenderer>();
                mr.sharedMaterial = (i % 3 == lightMod) ? light : dark;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                into.Add(s);
            }
        }

        // ------------------------------------------------------------------ StreakWorld

        private static void Streak()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var created = new List<Object>();
            try
            {
                SetAmbient();
                Light sun = MakeSun(created, Quaternion.Euler(38f, 120f, 0f), 1.25f);
                MakeGround(created, 120f);

                var pool = new GameObject("Smoke2DebrisPool").AddComponent<DebrisPool>();
                created.Add(pool.gameObject);
                pool.Prewarm();
                var sw = new GameObject("Smoke2StreakWorld").AddComponent<StreakWorld>();
                created.Add(sw.gameObject);
                sw.SetReferences(null, pool);

                var state = new IslandState { mode = "battle", battleMode = "war", phase = "battle" };
                state.traps["arty1"] = new TrapState { defId = "artillery", team = "blue", x = 0, y = 0, z = 0, hp = 10 };
                state.projectiles["tow1"] = new ProjectileState { itemId = "tow", x = -22, y = 4, z = -6 };
                sw.ReconcileState(state);

                // Mô phỏng 7 s ở 20 Hz: cột khói pháo (sống 6 s) và tên lửa TOW bay ngang 28 m suốt 7 s (vệt khói TOW sống 1,8 s nên chỉ thấy đoạn sau đuôi).
                const float dt = 0.05f;
                for (int i = 0; i < 140; i++)
                {
                    double now = 50.0 + i * dt;
                    ProjectileState p = state.projectiles["tow1"];
                    float f = Mathf.Clamp01(i * dt / 7f);
                    p.x = -22 + 28 * f;
                    p.y = 4 + 3 * f;
                    p.z = -6;
                    sw.StepVisuals(state, dt, now);
                    pool.Step(dt);
                }

                Camera cam = MakeCamera(created, new Vector3(-6f, 4f, -34f), new Vector3(-6f, 8f, 0f), 50f);
                Save(cam, "smoke2_streak_sidelit.png");
                sun.transform.rotation = Quaternion.Euler(14f, -4f, 0f);
                Save(cam, "smoke2_streak_backlit.png");
            }
            finally
            {
                Cleanup(created);
            }
        }

        // ------------------------------------------------------------------ tiện ích

        private static void SetAmbient()
        {
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.55f, 0.62f, 0.72f);
            RenderSettings.ambientEquatorColor = new Color(0.45f, 0.45f, 0.42f);
            RenderSettings.ambientGroundColor = new Color(0.25f, 0.22f, 0.2f);
            RenderSettings.fog = false;
            DynamicGI.UpdateEnvironment();
        }

        private static Light MakeSun(List<Object> created, Quaternion rot, float intensity)
        {
            var go = new GameObject("Smoke2Sun");
            var l = go.AddComponent<Light>();
            l.type = LightType.Directional;
            l.intensity = intensity;
            l.color = new Color(1f, 0.95f, 0.86f);
            l.shadows = LightShadows.Soft;
            go.transform.rotation = rot;
            created.Add(go);
            return l;
        }

        private static void MakeGround(List<Object> created, float size)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Plane);
            g.name = "Smoke2Ground";
            Object.DestroyImmediate(g.GetComponent<Collider>());
            g.transform.localScale = Vector3.one * (size / 10f);
            var mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            mat.SetColor("_BaseColor", new Color(0.36f, 0.32f, 0.25f));
            mat.SetFloat("_Smoothness", 0.05f);
            g.GetComponent<MeshRenderer>().sharedMaterial = mat;
            created.Add(g);
            created.Add(mat);
        }

        private static Material UnlitTransparent(List<Object> created, Color c)
        {
            var mat = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = "Smoke2OldSphere" };
            mat.SetColor("_BaseColor", c);
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 0f);
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_ZWrite", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)RenderQueue.Transparent;
            created.Add(mat);
            return mat;
        }

        private static Camera MakeCamera(List<Object> created, Vector3 pos, Vector3 look, float fov)
        {
            var go = new GameObject("Smoke2Cam");
            created.Add(go);
            var cam = go.AddComponent<Camera>();
            cam.transform.position = pos;
            cam.transform.LookAt(look);
            cam.fieldOfView = fov;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 600f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.62f, 0.72f, 0.84f);
            var data = go.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            data.renderPostProcessing = false;
            data.requiresDepthTexture = true;
            return cam;
        }

        private static void Save(Camera cam, string file)
        {
            var rt = RenderTexture.GetTemporary(W, H, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            rt.antiAliasing = 4;
            cam.targetTexture = rt;
            cam.Render();
            cam.Render();
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            cam.targetTexture = null;
            RenderTexture.ReleaseTemporary(rt);
            File.WriteAllBytes(Path.Combine(ShotDir(), file), tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
        }

        private static void Cleanup(List<Object> list)
        {
            for (int i = list.Count - 1; i >= 0; i--) if (list[i] != null) Object.DestroyImmediate(list[i]);
            list.Clear();
        }
    }
}
