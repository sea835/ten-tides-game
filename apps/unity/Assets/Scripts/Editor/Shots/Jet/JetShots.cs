using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using TenTides.AirView;
using TenTides.Settings;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace TenTides.EditorTools.JetShots
{
    /// <summary>
    /// Ảnh kiểm tra tiêm kích W31-jet (1600×900):
    /// 3/4 trước, 3/4 sau có lửa ban ngày, ngang, từ dưới lên (cả hai phe); khoang lái; từ xa 300 m.
    /// Chạy: <c>TT_SHOTS_DIR=&lt;thư mục&gt; unity_exec.sh &lt;worktree&gt; TenTides.EditorTools.JetShots.JetShots.Run</c>.
    /// </summary>
    public static class JetShots
    {
        private const int Width = 1600;
        private const int Height = 900;

        public static void Run()
        {
            string outDir = Environment.GetEnvironmentVariable("TT_SHOTS_DIR");
            if (string.IsNullOrEmpty(outDir))
            {
                outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "../Temp/JetShots"));
            }
            Directory.CreateDirectory(outDir);

            var log = new StringBuilder();
            var trash = new List<Object>();
            int code = 0;

            try
            {
                SetupDaylightLighting(trash);
                GameObject ground = CreateTarmacGround(trash);

                var camGo = new GameObject("JetShotCam");
                trash.Add(camGo);
                Camera cam = camGo.AddComponent<Camera>();
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.55f, 0.70f, 0.88f);
                cam.fieldOfView = 35f;
                cam.nearClipPlane = 0.04f;
                cam.farClipPlane = 1200f;
                cam.allowHDR = true;
                cam.allowMSAA = true;

                var rt = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32) { antiAliasing = 8 };
                var readback = new Texture2D(Width, Height, TextureFormat.RGB24, false);
                trash.Add(rt);
                trash.Add(readback);
                cam.targetTexture = rt;

                JetView blue = JetView.Build("blue", 1);
                JetView red = JetView.Build("red", 2);
                trash.Add(blue.gameObject);
                trash.Add(red.gameObject);
                // Nhiều lần render trong một khung Editor: ép tính lại xương, không thì ảnh giữ tư thế cũ.
                blue.BodyRenderer.forceMatrixRecalculationPerRender = true;
                red.BodyRenderer.forceMatrixRecalculationPerRender = true;

                log.AppendLine($"Blue tris={blue.TotalTriangles} parkedRenderers={blue.CountActiveRenderers()} bounds={blue.ComputeBounds().size}");
                log.AppendLine($"Red  tris={red.TotalTriangles} parkedRenderers={red.CountActiveRenderers()} bounds={red.ComputeBounds().size}");

                // 1-2. 3/4 trước khi đỗ (cả hai phe).
                ground.SetActive(true);
                SetSingle(blue, red);
                ApplyParked(blue, Vector3.zero);
                Capture(cam, rt, readback, outDir, "jet_blue_front34", new Vector3(11.5f, 3.0f, 14.5f), new Vector3(0f, 0.25f, 0f), 35f, log);

                SetSingle(red, blue);
                ApplyParked(red, Vector3.zero);
                Capture(cam, rt, readback, outDir, "jet_red_front34", new Vector3(11.5f, 3.0f, 14.5f), new Vector3(0f, 0.25f, 0f), 35f, log);

                // 3-4. 3/4 sau có lửa ban ngày (cả hai phe).
                ground.SetActive(false);
                SetSingle(blue, red);
                ApplyFlight(blue, new Vector3(0f, 120f, 0f), throttle: 1f, afterburner: true, roll: 0.7f);
                Capture(cam, rt, readback, outDir, "jet_blue_rear34_afterburner", new Vector3(-12.5f, 123.4f, -17.5f), new Vector3(0f, 120.0f, -3.0f), 38f, log);

                SetSingle(red, blue);
                ApplyFlight(red, new Vector3(0f, 120f, 0f), throttle: 1f, afterburner: true, roll: 0.7f);
                Capture(cam, rt, readback, outDir, "jet_red_rear34_afterburner", new Vector3(-12.5f, 123.4f, -17.5f), new Vector3(0f, 120.0f, -3.0f), 38f, log);

                // 5-6. Nhìn ngang khi đỗ (cả hai phe).
                ground.SetActive(true);
                SetSingle(blue, red);
                ApplyParked(blue, Vector3.zero);
                Capture(cam, rt, readback, outDir, "jet_blue_side", new Vector3(19.5f, 0.6f, 0f), new Vector3(0f, 0.5f, 0f), 34f, log);

                SetSingle(red, blue);
                ApplyParked(red, Vector3.zero);
                Capture(cam, rt, readback, outDir, "jet_red_side", new Vector3(19.5f, 0.6f, 0f), new Vector3(0f, 0.5f, 0f), 34f, log);

                // 7. Từ dưới lên (càng hạ, tên lửa, bom, cửa hút gió bụng).
                ground.SetActive(false);
                SetSingle(blue, red);
                var bottomPose = new JetPose
                {
                    Position = new Vector3(0f, 120f, 0f),
                    Rotation = Quaternion.identity,
                    Speed = 65f,
                    Throttle = 0.65f,
                    Afterburner = false,
                    Gear = 1f,
                    Bombs = 2,
                    Missiles = 2,
                    Health = 1f,
                };
                blue.Apply(in bottomPose, 1f / 60f);
                Capture(cam, rt, readback, outDir, "jet_blue_bottom", new Vector3(6.5f, 106.5f, 6.0f), new Vector3(0f, 120f, 0f), 38f, log);

                // 8. Khoang lái góc nhìn thứ nhất (đồng hồ + cần lái chạy thật, ≥ 70% tầm nhìn thoáng).
                ground.SetActive(true);
                SetSingle(blue, red);
                blue.SetCockpitActive(true);
                var cockpitPose = new JetPose
                {
                    Position = new Vector3(0f, 240f, 0f),
                    Rotation = Quaternion.Euler(2f, 0f, -12f),
                    Speed = 94f,
                    Throttle = 0.86f,
                    Afterburner = true,
                    Gear = 0f,
                    Roll = 0.55f,
                    Pitch = -0.35f,
                    Yaw = 0.15f,
                    Bombs = 2,
                    Missiles = 2,
                    Health = 1f,
                };
                blue.Apply(in cockpitPose, 1f / 60f);
                Vector3 eyeWorld = blue.transform.TransformPoint(JetCockpit.EyeLocalPosition);
                Quaternion lookRot = blue.transform.rotation;
                cam.transform.SetPositionAndRotation(eyeWorld, lookRot);
                cam.fieldOfView = 62f;
                RenderToPng(cam, rt, readback, Path.Combine(outDir, "jet_cockpit.png"), log);
                blue.SetCockpitActive(false);

                // 9. Từ xa 300 m (cả hai phe song song giữa trời ban ngày để kiểm tra màu sơn & dải nhận phe).
                ground.SetActive(false);
                blue.gameObject.SetActive(true);
                red.gameObject.SetActive(true);
                var pBlue300 = new JetPose
                {
                    Position = new Vector3(-14f, 120f, 300f),
                    Rotation = Quaternion.Euler(8f, 145f, -18f),
                    Speed = 90f,
                    Throttle = 1f,
                    Afterburner = true,
                    Gear = 0f,
                    Bombs = 2,
                    Missiles = 2,
                    Health = 1f,
                };
                var pRed300 = new JetPose
                {
                    Position = new Vector3(14f, 120f, 300f),
                    Rotation = Quaternion.Euler(8f, -145f, 18f),
                    Speed = 90f,
                    Throttle = 1f,
                    Afterburner = true,
                    Gear = 0f,
                    Bombs = 2,
                    Missiles = 2,
                    Health = 1f,
                };
                blue.Apply(in pBlue300, 1f / 60f);
                red.Apply(in pRed300, 1f / 60f);
                Capture(cam, rt, readback, outDir, "jet_300m", new Vector3(0f, 120f, 0f), new Vector3(0f, 120f, 300f), 32f, log);

                // 10. Bay nghiêng kéo vệt khói đầu cánh: dựng đường lượn phía sau rồi đặt máy bay ở cuối.
                SetSingle(blue, red);
                var turn = new JetPose { Speed = 95f, Throttle = 0.9f, Bombs = 2, Missiles = 2, Health = 1f, Roll = 0.9f, Pitch = 0.6f };
                for (int i = 40; i >= 0; i--)
                {
                    float a = i * 0.022f;
                    turn.Position = new Vector3(90f * (1f - Mathf.Cos(a)), 400f - 4f * a, -90f * Mathf.Sin(a));
                    turn.Rotation = Quaternion.Euler(0f, -a * Mathf.Rad2Deg, -62f);
                    blue.Apply(in turn, 1f / 60f);
                    if (i == 40)
                    {
                        blue.Effects.LeftTrail.Clear();
                        blue.Effects.RightTrail.Clear();
                    }
                    blue.Effects.LeftTrail.AddPosition(blue.Effects.LeftTrail.transform.position);
                    blue.Effects.RightTrail.AddPosition(blue.Effects.RightTrail.transform.position);
                }
                Capture(cam, rt, readback, outDir, "jet_bank_trails", new Vector3(-14f, 416f, 16f), new Vector3(3f, 399f, -8f), 45f, log);
                blue.Effects.LeftTrail.Clear();
                blue.Effects.RightTrail.Clear();

                // 11. Ban đêm, đốt tăng lực.
                foreach (Light l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None)) l.intensity *= 0.06f;
                RenderSettings.ambientSkyColor *= 0.12f;
                RenderSettings.ambientEquatorColor *= 0.12f;
                RenderSettings.ambientGroundColor *= 0.12f;
                cam.backgroundColor = new Color(0.015f, 0.025f, 0.05f);
                ApplyFlight(blue, new Vector3(0f, 120f, 0f), throttle: 1f, afterburner: true, roll: 0f);
                Capture(cam, rt, readback, outDir, "jet_night_afterburner", new Vector3(-14f, 122f, -12f), new Vector3(0f, 120f, -6f), 40f, log);

                cam.targetTexture = null;
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                log.AppendLine("LỖI: " + e);
                code = 1;
            }
            finally
            {
                for (int i = trash.Count - 1; i >= 0; i--)
                {
                    if (trash[i] != null) Object.DestroyImmediate(trash[i]);
                }
            }

            File.WriteAllText(Path.Combine(outDir, "jetshots.txt"), log.ToString());
            Debug.Log("[JetShots]\n" + log);
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        private static void ApplyParked(JetView jet, Vector3 pos)
        {
            var p = new JetPose
            {
                Position = pos,
                Rotation = Quaternion.identity,
                Speed = 0f,
                Throttle = 0f,
                Afterburner = false,
                Gear = 1f,
                Bombs = 2,
                Missiles = 2,
                Health = 1f,
            };
            jet.Apply(in p, 0f);
        }

        private static void ApplyFlight(JetView jet, Vector3 pos, float throttle, bool afterburner, float roll)
        {
            var p = new JetPose
            {
                Position = pos,
                Rotation = Quaternion.identity,
                Speed = 95f,
                Throttle = throttle,
                Afterburner = afterburner,
                Gear = 0f,
                Roll = roll,
                Pitch = 0.1f,
                Yaw = 0f,
                Bombs = 2,
                Missiles = 2,
                Health = 1f,
            };
            for (int i = 0; i < 12; i++) jet.Apply(in p, 1f / 60f);
        }

        private static void SetSingle(JetView show, JetView hide)
        {
            show.gameObject.SetActive(true);
            hide.gameObject.SetActive(false);
        }

        private static void Capture(Camera cam, RenderTexture rt, Texture2D tex, string dir, string name, Vector3 eye, Vector3 target, float fov, StringBuilder log)
        {
            cam.fieldOfView = fov;
            cam.transform.position = eye;
            cam.transform.LookAt(target);
            RenderToPng(cam, rt, tex, Path.Combine(dir, name + ".png"), log);
        }

        private static void RenderToPng(Camera cam, RenderTexture rt, Texture2D tex, string path, StringBuilder log)
        {
            cam.Render();
            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            File.WriteAllBytes(path, tex.EncodeToPNG());
            log.AppendLine($"Saved {path}");
        }

        private static void SetupDaylightLighting(List<Object> trash)
        {
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.68f, 0.78f, 0.92f);
            RenderSettings.ambientEquatorColor = new Color(0.54f, 0.56f, 0.58f);
            RenderSettings.ambientGroundColor = new Color(0.28f, 0.26f, 0.22f);
            RenderSettings.fog = false;

            var sunGo = new GameObject("JetShotSun");
            trash.Add(sunGo);
            Light sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 2.4f;
            sun.color = new Color(1.0f, 0.97f, 0.91f);
            sun.shadows = LightShadows.Soft;
            sunGo.transform.rotation = Quaternion.Euler(44f, -38f, 0f);

            var fillGo = new GameObject("JetShotFill");
            trash.Add(fillGo);
            Light fill = fillGo.AddComponent<Light>();
            fill.type = LightType.Directional;
            fill.intensity = 0.55f;
            fill.color = new Color(0.75f, 0.84f, 1.0f);
            fill.shadows = LightShadows.None;
            fillGo.transform.rotation = Quaternion.Euler(18f, 145f, 0f);
        }

        private static GameObject CreateTarmacGround(List<Object> trash)
        {
            GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "JetShotGround";
            ground.transform.position = new Vector3(0f, -1.85f, 0f);
            ground.transform.localScale = new Vector3(40f, 1f, 40f);
            Material mat = AirTextureAtlas.CreateLitMaterial(ShaderLibrary.ResolveLit(), "JetShotGroundMat", new Color(0.36f, 0.35f, 0.32f, 1f), 0.0f, 0.0f);
            ground.GetComponent<MeshRenderer>().sharedMaterial = mat;
            trash.Add(mat);
            trash.Add(ground);
            return ground;
        }
    }
}
