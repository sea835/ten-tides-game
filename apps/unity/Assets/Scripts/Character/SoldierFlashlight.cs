using System.Collections.Generic;
using TenTides.Core.Combat;
using TenTides.Core.Movement;
using TenTides.Net;
using TenTides.Weapons;
using UnityEngine;
using UnityEngine.Rendering;

namespace TenTides.Character
{
    /// <summary>
    /// Đèn gắn súng trên lính (góc nhìn ba): mô hình kẹp trên súng đang cầm, vệt sáng và điểm chói khi nhìn vào họng đèn.
    /// Chỉ <see cref="MaxRealLights"/> đèn gần camera nhất có đèn thật (không bóng; riêng thân của mình có bóng).
    /// SoldierAnimator.Step gọi <see cref="Feed"/> mỗi khung; đèn đi theo súng nên không cần đặt lại vị trí.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SoldierFlashlight : MonoBehaviour
    {
        public const int MaxRealLights = 4;
        private const float BeamLength = 9f;
        private const float NearScale = 2.236f; // đèn này bằng 1/5 đèn góc một: √5 cho cùng đường độ rọi

        private static readonly List<SoldierFlashlight> Lit = new List<SoldierFlashlight>(32);
        private static float[] _dist = new float[64];
        private static bool[] _chosen = new bool[64];
        private static int _allocFrame = -1;
        private static Mesh _beamMesh;
        private static Material _beamMat, _glintMat;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        private Transform _lamp, _gun;
        private Light _light;
        private MeshRenderer _beam, _glint;
        private MaterialPropertyBlock _block;
        private Material _body;
        private string _atts;
        private bool _has, _self;
        private int _fedFrame;
        private float _wallCheckAt, _beamScale = 1f, _wallDist = Flashlight.Range;
        private bool _hidden, _blind;
        private float _reach = Flashlight.Range;

        /// <summary>Đặt tay camera (ảnh chụp, test); null = Camera.main.</summary>
        public Camera CameraOverride { get; set; }
        public bool On { get; private set; }
        public Light RealLight => _light;
        public Transform Lamp => _lamp;

        public static SoldierFlashlight For(GameObject soldier) =>
            soldier.TryGetComponent(out SoldierFlashlight f) ? f : soldier.AddComponent<SoldierFlashlight>();

        public static bool LampOnGait(byte gait) => (gait & MoveProtocol.GAIT_LIGHT) != 0;

        public void Feed(in RemoteSoldierMotion motion, GameObject gun)
        {
            _fedFrame = Time.frameCount;
            if (!ReferenceEquals(motion.Atts, _atts))
            {
                _atts = motion.Atts;
                _has = !string.IsNullOrEmpty(_atts) && _atts.Contains(Flashlight.Id);
            }

            bool show = _has && gun != null;
            if (show && gun.transform != _gun) Mount(gun.transform, motion.Weapon);
            if (_lamp != null && _lamp.gameObject.activeSelf != (show && gun.activeSelf)) _lamp.gameObject.SetActive(show && gun.activeSelf);
            _self = motion.Self;
            SetOn(show && !motion.Dead && gun.activeInHierarchy && LampOnGait(motion.Gait) && !(motion.Self && Flashlight.LocalFirstPerson));
            if (On) Face();
        }

        private void Mount(Transform gun, string weapon)
        {
            _gun = gun;
            GunSpecs.Spec spec = GunSpecs.Get(weapon);
            bool pistol = spec.Stock == 0f;
            if (_lamp == null)
            {
                SoldierGearLibrary lib = SoldierGearLibrary.Current;
                _body = lib != null ? lib.GunGearFor("metal") : null;
                _lamp = Flashlight.Build(gun, Flashlight.Mount(spec.Muzzle, pistol), _body, gameObject.layer);
                _light = Flashlight.CreateSpot(_lamp, false);
                _light.transform.localPosition = new Vector3(0f, 0f, 0.1f);
                _light.spotAngle = 60f;
                _light.innerSpotAngle = 18f;
                _beam = Quad("beam", _lamp, BeamMesh(), BeamMaterial());
                _glint = Quad("glint", _lamp, ScopeGlint.Quad(), GlintMaterial());
                _block = new MaterialPropertyBlock();
                return;
            }

            _lamp.SetParent(gun, false);
            _lamp.localPosition = Flashlight.Mount(spec.Muzzle, pistol);
        }

        private void SetOn(bool on)
        {
            if (_lamp == null) { On = false; return; }
            if (On != on)
            {
                On = on;
                if (on) Lit.Add(this);
                else { Lit.Remove(this); _light.enabled = false; }
                Flashlight.SetLit(_lamp, on, _body);
            }
            if (!on) _beam.enabled = _glint.enabled = false;
        }

        private void Face()
        {
            Camera cam = CameraOverride != null ? CameraOverride : Camera.main;
            if (cam == null) return;
            Vector3 camPos = cam.transform.position;
            float dark = Flashlight.Darkness(_lamp.position);
            _light.intensity = Flashlight.Intensity * 0.2f * Mathf.Lerp(0.35f, 1f, dark) * LampExposure.NearDim(_wallDist * NearScale); // tường sát: khỏi cháy

            Vector3 lens = _lamp.TransformPoint(new Vector3(0f, 0f, 0.07f));
            if (Time.realtimeSinceStartup >= _wallCheckAt)
            {
                _wallCheckAt = Time.realtimeSinceStartup + 0.1f;
                // Bắn từ camera: đèn có chọc vào trong tường thì vẫn bị mặt tường chắn.
                _hidden = Physics.Linecast(camPos, lens, out RaycastHit wall, ~0, QueryTriggerInteraction.Ignore) && !wall.transform.IsChildOf(transform);
                ProbeCone(lens, camPos);
            }

            _light.range = _reach;

            // Vệt sáng: tấm xoay quanh trục đèn cho mặt quay về camera; nhìn dọc trục thì tắt (đã có điểm chói).
            Vector3 local = _lamp.InverseTransformPoint(camPos);
            float side = new Vector2(local.x, local.y).magnitude / Mathf.Max(0.01f, local.magnitude);
            Transform b = _beam.transform;
            b.localPosition = new Vector3(0f, 0f, 0.07f);
            b.localScale = new Vector3(1f, 1f, _beamScale);
            b.localRotation = Quaternion.Euler(0f, 0f, -Mathf.Atan2(local.x, local.y) * Mathf.Rad2Deg);
            float fog = RenderSettings.fog ? RenderSettings.fogDensity * 12f : 0f;
            float beam = (0.13f + Mathf.Min(0.2f, fog)) * dark * side * side;
            Tint(_beam, beam);

            Vector3 toCam = camPos - lens;
            float dist = Mathf.Max(0.01f, toCam.magnitude);
            float angle = Vector3.Angle(_lamp.forward, toCam);
            float k = Mathf.Clamp01((55f - angle) / 45f);
            k *= k;
            float glare = k * Mathf.Lerp(0.35f, 1f, dark);
            _glint.enabled = !_hidden && glare > 0.005f;
            if (_glint.enabled)
            {
                float size = Mathf.Max(0.16f, dist * 0.035f) * (0.5f + k);
                Transform g = _glint.transform;
                g.position = lens + toCam / dist * Mathf.Min(0.15f + size * 0.3f, dist * 0.5f);
                g.rotation = Quaternion.LookRotation(-toCam, cam.transform.up);
                g.localScale = Vector3.one * size;
                Tint(_glint, glare * 2.2f);
            }
        }

        /// <summary>
        /// Đèn lính khác không đổ bóng nên tự lọt tường: tầm đèn = tia chạm xa nhất trong nón (tâm + 4 tia ở mép) + 0,5 m;
        /// camera không thấy cả họng đèn lẫn chỗ đèn rọi vào thì tắt hẳn đèn thật.
        /// </summary>
        private void ProbeCone(Vector3 lens, Vector3 camPos)
        {
            float half = _light.spotAngle * 0.5f, centre = -1f, far = 0f;
            for (int i = 0; i < 5; i++)
            {
                Vector3 dir = i == 0 ? _lamp.forward
                    : _lamp.rotation * (Quaternion.Euler(i < 3 ? (i == 1 ? half : -half) : 0f, i < 3 ? 0f : (i == 3 ? half : -half), 0f) * Vector3.forward);
                float d = Physics.Raycast(lens, dir, out RaycastHit hit, Flashlight.Range, ~0, QueryTriggerInteraction.Ignore) ? hit.distance : Flashlight.Range;
                if (i == 0) centre = d;
                far = Mathf.Max(far, d);
            }

            _reach = Mathf.Min(Flashlight.Range, far + 0.5f);
            _beamScale = Mathf.Min(1f, centre / BeamLength);
            _wallDist = centre;
            Vector3 spot = lens + _lamp.forward * Mathf.Max(0f, Mathf.Min(centre, BeamLength) - 0.05f);
            _blind = _hidden && Physics.Linecast(camPos, spot, out RaycastHit block, ~0, QueryTriggerInteraction.Ignore) && !block.transform.IsChildOf(transform);
        }

        private void Tint(MeshRenderer r, float k)
        {
            float m = Mathf.Max(1f, k); // cộng sáng theo alpha: dưới 1 chỉ giảm alpha, không thì độ mạnh bị bình phương
            _block.SetColor(BaseColorId, new Color(m, m * 0.96f, m * 0.88f, Mathf.Clamp01(k)));
            r.SetPropertyBlock(_block);
            r.enabled = k > 0.003f;
        }

        private void LateUpdate()
        {
            if (On && Time.frameCount - _fedFrame > 1) SetOn(false); // lính chết / hoạt ảnh tắt: thôi Feed
            if (_allocFrame == Time.frameCount) return;
            _allocFrame = Time.frameCount;
            Camera cam = CameraOverride != null ? CameraOverride : Camera.main;
            if (cam != null) Allocate(cam.transform.position);
        }

        /// <summary>Chia đèn thật cho những lính đang bật đèn gần <paramref name="eye"/> nhất.</summary>
        public static void Allocate(Vector3 eye)
        {
            for (int i = Lit.Count - 1; i >= 0; i--)
                if (Lit[i] == null) Lit.RemoveAt(i); // edit mode huỷ không gọi OnDisable
            int n = Lit.Count;
            if (n > _dist.Length)
            {
                _dist = new float[n * 2];
                _chosen = new bool[n * 2];
            }
            for (int i = 0; i < n; i++) _dist[i] = Lit[i]._self ? -1f : Lit[i]._blind ? float.MaxValue : (Lit[i].transform.position - eye).sqrMagnitude;
            NearestLights.Pick(_dist, n, MaxRealLights, _chosen);
            for (int i = 0; i < n; i++)
            {
                Light l = Lit[i]._light;
                l.enabled = _chosen[i] && (Lit[i]._self || !Lit[i]._blind);
                l.shadows = Lit[i]._self ? LightShadows.Soft : LightShadows.None;
            }
        }

        private void OnDisable() => SetOn(false);

        private static MeshRenderer Quad(string name, Transform parent, Mesh mesh, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            r.enabled = false;
            return r;
        }

        private static Material GlintMaterial() => _glintMat != null ? _glintMat : _glintMat = ScopeGlint.Additive(null);

        private static Material BeamMaterial()
        {
            if (_beamMat != null) return _beamMat;
            const int w = 32, h = 64;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { name = "Flashlight_Beam", wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float u = Mathf.Abs(x / (w - 1f) * 2f - 1f), v = y / (h - 1f);
                    float a = Mathf.Pow(1f - u * u, 2f) * (1f - v) * (1f - v) * Mathf.SmoothStep(0f, 1f, v * 25f);
                    px[y * w + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(255f * a));
                }
            tex.SetPixels32(px);
            tex.Apply(false);
            return _beamMat = ScopeGlint.Additive(tex);
        }

        /// <summary>Dải hình nón phẳng trong mặt XZ, loe từ miệng đèn tới <see cref="BeamLength"/>.</summary>
        private static Mesh BeamMesh()
        {
            if (_beamMesh != null) return _beamMesh;
            const int seg = 8;
            var v = new Vector3[(seg + 1) * 2];
            var uv = new Vector2[v.Length];
            var tris = new int[seg * 6];
            for (int i = 0; i <= seg; i++)
            {
                float t = i / (float)seg, half = Mathf.Lerp(0.03f, 1.6f, t);
                v[i * 2] = new Vector3(-half, 0f, t * BeamLength);
                v[i * 2 + 1] = new Vector3(half, 0f, t * BeamLength);
                uv[i * 2] = new Vector2(0f, t);
                uv[i * 2 + 1] = new Vector2(1f, t);
                if (i == seg) break;
                int a = i * 2, o = i * 6;
                tris[o] = a; tris[o + 1] = a + 2; tris[o + 2] = a + 1;
                tris[o + 3] = a + 1; tris[o + 4] = a + 2; tris[o + 5] = a + 3;
            }
            _beamMesh = new Mesh { name = "Flashlight_Beam", vertices = v, uv = uv, triangles = tris };
            return _beamMesh;
        }
    }
}
