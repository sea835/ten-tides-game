using TenTides.Audio.Footsteps;
using TenTides.Net;
using TenTides.Settings;
using UnityEngine;
using UnityEngine.Rendering;

namespace TenTides.Character
{
    /// <summary>
    /// Chớp kính ống ngắm của lính địch (B-GUN-6). Lính từ xa cầm súng có ống phóng đại (≥ 4x hoặc súng tỉa) đang ngắm, nòng quay
    /// về phía camera trong vòng 10° thì có một đốm sáng (billboard cộng sáng) ở mặt kính, mạnh nhất ở 0°, tắt hẳn ở ≥ 10°, nhấp
    /// nháy nhẹ. Kích thước chớp cố định theo góc nhìn nên vẫn thấy từ 300 m trở lên. Đồng đội không chớp.
    /// Dữ liệu lấy từ <see cref="RemoteSoldierMotion"/> (cờ Aiming, súng, ống, đội do server đồng bộ) và hướng nòng thật của mô hình
    /// súng đang cầm; không có cờ riêng nào khác. Chỉ là hiệu ứng thêm: không đụng hoạt ảnh lính, không LOD.
    /// SoldierAnimator.Step gọi <see cref="Feed"/> mỗi khung (hook <see cref="For"/>), không cần sửa prefab.
    /// Web không có hiệu ứng này. Hằng số và công thức ở <see cref="GlintMath"/>.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ScopeGlint : MonoBehaviour
    {
        /// <summary>Vị trí mặt kính trên súng (hệ toạ độ súng, nòng +Z): cao hơn đường ngắm 4,5 cm, phía trước thân ống.</summary>
        public const float LensHeightAboveSight = 0.045f;
        public const float LensForward = 0.32f;

        private static Mesh _quad;
        private static Material _mat;
        private static Texture2D _tex;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        private MeshRenderer _renderer;
        private Transform _quadTr;
        private MaterialPropertyBlock _block;
        private int _fedFrame = -10;
        private float _seed;

        /// <summary>Vật liệu cộng sáng dùng chung (null nếu chưa chớp lần nào); cho test và ảnh chụp.</summary>
        public static Material SharedMaterial => _mat;

        /// <summary>Cường độ chớp khung trước (0–1, đã gồm nhấp nháy). 0 = không hiện.</summary>
        public float Intensity { get; private set; }

        /// <summary>Góc lệch nòng so với hướng tới camera ở khung trước (độ); 180 nếu chưa tính.</summary>
        public float AngleDeg { get; private set; } = 180f;

        /// <summary>Kích thước chớp (m) ở khung trước.</summary>
        public float SizeMeters { get; private set; }

        /// <summary>Đặt tay (test, ảnh chụp): true = địch, false = đồng đội; null = theo đội trong state phòng.</summary>
        public bool? EnemyOverride { get; set; }

        /// <summary>Đặt tay camera nhận chớp (test, ảnh chụp); null = Camera.main.</summary>
        public Camera CameraOverride { get; set; }

        /// <summary>Đặt tay thời gian nhấp nháy (test, ảnh chụp, giây); âm = dùng Time.time.</summary>
        public float TimeOverride { get; set; } = -1f;

        /// <summary>Component của lính (thêm nếu chưa có).</summary>
        public static ScopeGlint For(GameObject soldier)
        {
            if (soldier == null) return null;
            return soldier.TryGetComponent(out ScopeGlint g) ? g : soldier.AddComponent<ScopeGlint>();
        }

        /// <summary>
        /// Gọi mỗi khung từ SoldierAnimator.Step (sau khi súng cầm tay đã đặt vào tư thế khung này).
        /// <paramref name="gun"/> là mô hình súng đang cầm (null nếu tay không).
        /// </summary>
        public void Feed(in RemoteSoldierMotion motion, GameObject gun)
        {
            _fedFrame = Time.frameCount;
            if (motion.Dead || !motion.Aiming || gun == null || !gun.activeInHierarchy
                || !GlintMath.HasMagnifiedScope(motion.Weapon, motion.Sight)
                || !(EnemyOverride ?? FootstepTeams.RelationOf(motion.Team) == FootstepRelation.Enemy))
            {
                Hide();
                return;
            }

            Camera cam = CameraOverride != null ? CameraOverride : Camera.main;
            if (cam == null)
            {
                Hide();
                return;
            }

            Transform g = gun.transform;
            Vector3 lens = g.TransformPoint(new Vector3(0f, WeaponMetrics.GetSpec(motion.Weapon).SightHeight + LensHeightAboveSight, LensForward));
            Vector3 camPos = cam.transform.position;
            AngleDeg = GlintMath.AngleDeg(g.forward, lens, camPos);
            float t = TimeOverride >= 0f ? TimeOverride : Time.time;
            float k = GlintMath.Intensity(AngleDeg) * GlintMath.Flicker(t, _seed);
            Intensity = k;
            if (k <= 0.002f)
            {
                Hide();
                return;
            }

            float dist = Vector3.Distance(lens, camPos);
            SizeMeters = GlintMath.SizeMeters(dist);
            EnsureQuad();
            // Dịch quad về phía camera để không chìm vào thân ống và thân lính (chớp lớn thì dịch nhiều hơn).
            Vector3 toCam = (camPos - lens) / Mathf.Max(dist, 0.001f);
            float lift = Mathf.Min(Mathf.Max(0.2f, SizeMeters * 0.3f), dist * 0.5f);
            _quadTr.position = lens + toCam * lift;
            _quadTr.rotation = Quaternion.LookRotation(-toCam, cam.transform.up);
            _quadTr.localScale = Vector3.one * SizeMeters;
            // Màu trắng hơi lạnh, nhân PeakBrightness để vượt 1 (Bloom bắt); alpha theo cường độ.
            _block.SetColor(BaseColorId, new Color(0.92f * GlintMath.PeakBrightness * k, 0.97f * GlintMath.PeakBrightness * k, GlintMath.PeakBrightness * k, k));
            _renderer.SetPropertyBlock(_block);
            _renderer.enabled = true;
        }

        private void Awake()
        {
            _seed = Mathf.Abs(GetInstanceID() % 997) * 0.37f;
        }

        private void LateUpdate() => CheckStale(Time.frameCount);

        /// <summary>
        /// Lính chết hay hoạt ảnh bị tắt thì SoldierAnimator thôi gọi <see cref="Feed"/>: sau hơn một khung không có dữ liệu thì tắt chớp.
        /// (LateUpdate gọi hàm này; để public cho test vì EditMode không tăng frameCount.)
        /// </summary>
        public void CheckStale(int frame)
        {
            if (frame - _fedFrame > 1 && Intensity > 0f) Hide();
        }

        private void OnDestroy()
        {
            if (_quadTr != null) Destroy(_quadTr.gameObject);
        }

        private void Hide()
        {
            Intensity = 0f;
            SizeMeters = 0f;
            if (_renderer != null) _renderer.enabled = false;
        }

        /// <summary>Tấm vuông và vật liệu cộng sáng dùng chung với đèn gắn súng (SoldierFlashlight).</summary>
        internal static Mesh Quad() => _quad != null ? _quad : _quad = BuildQuad();

        /// <summary>Bản vật liệu cộng sáng riêng; <paramref name="texture"/> null = hình chớp tia.</summary>
        internal static Material Additive(Texture2D texture)
        {
            if (_mat == null) _mat = BuildMaterial();
            var m = new Material(_mat) { name = "Additive_Lamp", hideFlags = HideFlags.DontSave };
            if (texture != null) m.mainTexture = texture;
            return m;
        }

        private void EnsureQuad()
        {
            if (_quadTr != null) return;
            if (_quad == null) _quad = BuildQuad();
            if (_mat == null) _mat = BuildMaterial();
            var go = new GameObject("ScopeGlintQuad") { hideFlags = HideFlags.DontSave };
            _quadTr = go.transform;
            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = _quad;
            _renderer = go.AddComponent<MeshRenderer>();
            _renderer.sharedMaterial = _mat;
            _renderer.shadowCastingMode = ShadowCastingMode.Off;
            _renderer.receiveShadows = false;
            _renderer.lightProbeUsage = LightProbeUsage.Off;
            _renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            _block = new MaterialPropertyBlock();
        }

        private static Mesh BuildQuad()
        {
            var m = new Mesh { name = "ScopeGlintQuad", hideFlags = HideFlags.DontSave };
            m.vertices = new[] { new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f), new Vector3(0.5f, 0.5f, 0f) };
            m.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f) };
            m.triangles = new[] { 0, 2, 1, 2, 3, 1 };
            m.bounds = new Bounds(Vector3.zero, new Vector3(1f, 1f, 0.1f));
            return m;
        }

        private static Material BuildMaterial()
        {
            Shader s = ShaderLibrary.ResolveParticlesUnlit();
            _tex = BuildTexture(64);
            var mat = new Material(s) { name = "ScopeGlint", mainTexture = _tex, hideFlags = HideFlags.DontSave, enableInstancing = false };
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
            if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 2f); // Additive
            if (mat.HasProperty("_SrcBlend")) mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend")) mat.SetFloat("_DstBlend", (float)BlendMode.One);
            // Phải đặt cả hệ số alpha (One, One): thiếu thì URP Particles/Unlit bỏ qua alpha của hình và vẽ ra ô vuông trắng (đã đo bằng ảnh).
            if (mat.HasProperty("_SrcBlendAlpha")) mat.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            if (mat.HasProperty("_DstBlendAlpha")) mat.SetFloat("_DstBlendAlpha", (float)BlendMode.One);
            if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
            if (mat.HasProperty("_Cull")) mat.SetFloat("_Cull", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)RenderQueue.Transparent + 20;
            return mat;
        }

        /// <summary>Hạt sáng: lõi đặc, quầng mềm và bốn tia mảnh chữ thập (alpha là hình chớp, màu trắng).</summary>
        private static Texture2D BuildTexture(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "ScopeGlint_Tex",
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontSave,
            };
            var px = new Color32[size * size];
            float c = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - c) / c;
                    float dy = (y - c) / c;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float core = Mathf.Exp(-d * d * 28f);
                    float halo = Mathf.Exp(-d * d * 6f) * 0.35f;
                    float rayH = Mathf.Exp(-Mathf.Abs(dy) * 38f) * Mathf.Clamp01(1f - Mathf.Abs(dx));
                    float rayV = Mathf.Exp(-Mathf.Abs(dx) * 38f) * Mathf.Clamp01(1f - Mathf.Abs(dy));
                    float a = Mathf.Clamp01(core + halo + (rayH + rayV) * 0.55f) * Mathf.Clamp01(1.4f * (1f - d));
                    px[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(255f * a));
                }
            }

            tex.SetPixels32(px);
            tex.Apply(false);
            return tex;
        }
    }
}
