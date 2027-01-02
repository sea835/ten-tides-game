using System;
using TenTides.Map.Lab;
using TenTides.Settings;
using UnityEngine;
using UnityEngine.Rendering;

namespace TenTides.Weapons
{
    /// <summary>Đèn gắn súng (W32): mô hình kẹp ray bên phải nòng và đèn spot, dùng chung góc nhìn một và ba.</summary>
    public static class Flashlight
    {
        public const string Id = "flashlight";
        public const float Range = 35f, SpotAngle = 74f, InnerAngle = 54f, Intensity = 700f;

        /// <summary>Người chơi mình đang ở góc nhìn một (đèn thật đã nằm ở súng góc một, lính "Self" không chiếu thêm).</summary>
        public static bool LocalFirstPerson;

        private static Texture2D _cookie;
        private static Material _lensOn;

        /// <summary>Cờ chụp của bản smoke: <c>-tt-light</c> bật sẵn đèn của mình.</summary>
        public static readonly bool SmokeForced = HasArgs("-tt-smoke", "-tt-light");

        private static bool HasArgs(string a, string b)
        {
            string[] args = Environment.GetCommandLineArgs();
            return Array.IndexOf(args, a) >= 0 && Array.IndexOf(args, b) >= 0;
        }

        /// <summary>Gốc đèn trong toạ độ súng (+Z là nòng): bên phải nòng, lùi sau đầu nòng.</summary>
        public static Vector3 Mount(Vector3 muzzle, bool pistol) =>
            new Vector3(muzzle.x + (pistol ? 0.027f : 0.037f), muzzle.y - 0.004f, Mathf.Max(0.07f, muzzle.z - (pistol ? 0.08f : 0.15f)));

        /// <summary>Thân, đầu loa, kẹp ray và mặt kính (con tên "Lens"). Gốc ở giữa thân.</summary>
        public static Transform Build(Transform parent, Vector3 at, Material body, int layer)
        {
            Transform root = new GameObject("Flashlight").transform;
            root.gameObject.layer = layer;
            root.SetParent(parent, false);
            root.localPosition = at;
            var alongZ = Quaternion.Euler(90f, 0f, 0f);
            Part(root, "body", PrimitiveType.Cylinder, Vector3.zero, new Vector3(0.028f, 0.042f, 0.028f), alongZ, body, layer);
            Part(root, "head", PrimitiveType.Cylinder, new Vector3(0f, 0f, 0.052f), new Vector3(0.039f, 0.014f, 0.039f), alongZ, body, layer);
            Part(root, "cap", PrimitiveType.Cylinder, new Vector3(0f, 0f, -0.048f), new Vector3(0.023f, 0.007f, 0.023f), alongZ, body, layer);
            Part(root, "clamp", PrimitiveType.Cube, new Vector3(-0.015f, 0f, -0.002f), new Vector3(0.012f, 0.022f, 0.034f), Quaternion.identity, body, layer);
            Part(root, "Lens", PrimitiveType.Cylinder, new Vector3(0f, 0f, 0.0665f), new Vector3(0.031f, 0.001f, 0.031f), alongZ, body, layer);
            return root;
        }

        public static void SetLit(Transform lamp, bool on, Material off)
        {
            Transform lens = lamp != null ? lamp.Find("Lens") : null;
            if (lens == null) return;
            if (_lensOn == null)
            {
                _lensOn = new Material(ShaderLibrary.ResolveUnlit()) { name = "Flashlight_Lens" };
                _lensOn.SetColor("_BaseColor", new Color(3f, 2.9f, 2.6f));
            }
            lens.GetComponent<MeshRenderer>().sharedMaterial = on ? _lensOn : off;
        }

        private static void Part(Transform parent, string name, PrimitiveType type, Vector3 at, Vector3 scale, Quaternion rot, Material mat, int layer)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.layer = layer;
            Collider c = go.GetComponent<Collider>();
            if (Application.isPlaying) UnityEngine.Object.Destroy(c);
            else UnityEngine.Object.DestroyImmediate(c);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = at;
            go.transform.localRotation = rot;
            go.transform.localScale = scale;
            var r = go.GetComponent<MeshRenderer>();
            r.shadowCastingMode = ShadowCastingMode.Off; // đèn nằm ngay cạnh: bóng của chính nó che luồng sáng
            if (mat != null) r.sharedMaterial = mat;
        }

        public static Light CreateSpot(Transform parent, bool shadows)
        {
            var go = new GameObject("FlashlightSpot");
            go.transform.SetParent(parent, false);
            Light l = go.AddComponent<Light>();
            l.type = LightType.Spot;
            l.range = Range;
            l.spotAngle = SpotAngle;
            l.innerSpotAngle = InnerAngle;
            l.color = new Color(1f, 0.95f, 0.86f);
            l.intensity = Intensity;
            l.cookie = Cookie();
            l.shadows = shadows ? LightShadows.Soft : LightShadows.None;
            l.shadowNearPlane = 0.2f;
            l.enabled = false;
            return l;
        }

        /// <summary>1 trong tối / ban đêm, gần 0 giữa trời nắng: chùm và rọi ban ngày ngoài trời gần như không thấy.</summary>
        public static float Darkness(Vector3 at)
        {
            if (LabStructure.IsDark(at)) return 1f;
            Light sun = RenderSettings.sun;
            float day = sun != null && sun.isActiveAndEnabled ? sun.intensity * sun.color.grayscale : 0f;
            return 1f - Mathf.InverseLerp(0.15f, 1.1f, day) * 0.85f;
        }

        /// <summary>
        /// Vân quyết cả hình chùm (góc trong để cao để URP chỉ làm mềm mép, không bóp quầng): lõi ~±11°, quầng mờ tới ±37°.
        /// </summary>
        private static Texture2D Cookie()
        {
            if (_cookie != null) return _cookie;
            const int n = 128;
            _cookie = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = "Flashlight_Cookie", wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float d = new Vector2(x - (n - 1) * 0.5f, y - (n - 1) * 0.5f).magnitude / (n * 0.5f);
                    float core = Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(0.18f, 0.44f, d));
                    float a = (0.3f + 0.7f * core) * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1f, 0.6f, d));
                    byte v = (byte)Mathf.RoundToInt(255f * Mathf.Clamp01(a));
                    px[y * n + x] = new Color32(v, v, v, v);
                }
            _cookie.SetPixels32(px);
            _cookie.Apply(true, false);
            return _cookie;
        }
    }
}
