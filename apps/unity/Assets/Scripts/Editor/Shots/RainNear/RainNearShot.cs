using System.IO;
using TenTides.AtmosphereView;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace TenTides.EditorTools.RainNearShot
{
    /// <summary>
    /// Ảnh trước/sau cho RAIN-NEAR: camera tạm trên nền tối, AtmosphereWeather Rain=1 Storm=1, mô phỏng hạt ở Edit mode.
    /// "Trước" = alpha 0,55 và không làm mờ gần (cấu hình cũ). Chạy:
    /// <c>TT_SHOTS_DIR=&lt;thư mục&gt; unity_exec.sh &lt;worktree&gt; TenTides.EditorTools.RainNearShot.RainNearShot.Run</c>.
    /// </summary>
    public static class RainNearShot
    {
        private const int Width = 1280, Height = 720;

        public static void Run()
        {
            string dir = System.Environment.GetEnvironmentVariable("TT_SHOTS_DIR");
            if (string.IsNullOrEmpty(dir)) dir = "/Users/haingo/tt-work/orch/wave-g/rain-near";
            Directory.CreateDirectory(dir);

            var camGo = new GameObject("RainNearCam");
            var wGo = new GameObject("RainNearWeather");
            var rt = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 1 };
            var tex = new Texture2D(Width, Height, TextureFormat.RGBA32, false, false);
            try
            {
                var cam = camGo.AddComponent<Camera>();
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.16f, 0.19f, 0.23f);
                cam.fieldOfView = 62f;
                cam.aspect = (float)Width / Height;
                cam.nearClipPlane = 0.1f;
                cam.farClipPlane = 200f;
                cam.targetTexture = rt;
                camGo.transform.SetPositionAndRotation(new Vector3(0f, 2f, 0f), Quaternion.identity);

                var fx = wGo.AddComponent<AtmosphereWeather>();
                fx.EnsureBuilt();
                var psr = fx.Rain.GetComponent<ParticleSystemRenderer>();
                Material mat = psr.sharedMaterial;

                foreach (bool dense in new[] { false, true })
                {
                    foreach (bool after in new[] { false, true })
                    {
                        // Trước: alpha 0,55, không làm mờ gần. Sau: alpha RainAlpha + FadeRainNearCamera.
                        Color c = mat.GetColor("_BaseColor");
                        c.a = after ? AtmosphereWeather.RainAlpha : 0.55f;
                        mat.SetColor("_BaseColor", c);
                        // "dense": thu hộp phát về 8×8 m quanh camera để có nhiều hạt đi sát ống kính.
                        var shape = fx.Rain.shape;
                        shape.scale = dense ? new Vector3(8f, 0.5f, 8f) : new Vector3(60f, 0.5f, 60f);
                        var w = new WeatherLevels { Rain = 1f, Storm = 1f };
                        Vector3 pos = camGo.transform.position;
                        fx.SetLevels(in w, Vector2.zero, pos, camGo.transform.forward);
                        fx.Rain.Clear();
                        // Mô phỏng từng 1/30 s như trong trận; bản "sau" làm mờ sau mỗi bước.
                        for (int i = 0; i < 60; i++)
                        {
                            fx.Rain.Simulate(1f / 30f, true, false);
                            if (after) fx.FadeRainNearCamera(pos);
                        }
                        for (int i = 0; i < 2; i++) cam.Render();
                        Save(dir, (dense ? "near-dense-" : "normal-") + (after ? "after" : "before"), rt, tex);
                    }
                }
            }
            finally
            {
                Object.DestroyImmediate(wGo);
                Object.DestroyImmediate(camGo);
                if (rt != null) { rt.Release(); Object.DestroyImmediate(rt); }
                Object.DestroyImmediate(tex);
            }
        }

        private static void Save(string dir, string name, RenderTexture rt, Texture2D tex)
        {
            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, Width, Height), 0, 0, false);
            tex.Apply(false);
            RenderTexture.active = prev;
            string path = Path.Combine(dir, name + ".png");
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Debug.Log("[RainNearShot] " + path);
        }
    }
}
