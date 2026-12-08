using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace TenTides.AtmosphereView
{
    /// <summary>
    /// Mưa, bụi cát bằng hai ParticleSystem tạo sẵn trong code (không prefab), đi theo camera. Số hạt đặt cố định
    /// (maxParticles); mỗi khung chỉ đổi tốc độ phát, không cấp phát mới.
    /// Sương mù dày không cần hạt: AtmosphereController kéo RenderSettings fog tới gần hơn.
    /// </summary>
    public sealed class AtmosphereWeather : MonoBehaviour
    {
        [SerializeField] private int rainMax = 900;
        [SerializeField] private int dustMax = 240;

        private const float RainLifetime = 0.55f;
        private const float RainSpeed = 26f;
        private const float RainHeight = 12f;
        private const float RainArea = 30f;
        private const float DustLifetime = 4f;
        private const float DustArea = 35f;

        private ParticleSystem _rain;
        private ParticleSystem _dust;
        private Material _rainMat;
        private Material _dustMat;
        private Texture2D _soft;
        private Texture2D _streak;
        private bool _ready;

        public ParticleSystem Rain => _rain;
        public ParticleSystem Dust => _dust;
        public int RainMax => rainMax;
        public int DustMax => dustMax;
        public bool IsBuilt => _ready;

        private void Awake()
        {
            EnsureBuilt();
        }

        private void OnDestroy()
        {
            Dispose();
        }

        public void EnsureBuilt()
        {
            if (_ready) return;

            _soft = MakeSoftDisc(32);
            // Hạt mưa kéo dài theo vận tốc: ảnh vạch dọc (đặc ở giữa, mờ ở mép), không dùng đĩa mềm (sẽ mờ hết).
            _streak = MakeStreak(8, 32);
            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Particles/Unlit");
            _rainMat = MakeMaterial("Atmo_Rain", shader, _streak, new Color(0.78f, 0.84f, 0.9f, 0.7f));
            _dustMat = MakeMaterial("Atmo_Dust", shader, _soft, new Color(AtmosphereMath.DustColor.r, AtmosphereMath.DustColor.g, AtmosphereMath.DustColor.b, 0.3f));

            _rain = MakeSystem("Rain", ParticleSystemRenderMode.Stretch, _rainMat);
            ConfigureRain();
            _dust = MakeSystem("Dust", ParticleSystemRenderMode.Billboard, _dustMat);
            ConfigureDust();
            _ready = true;
        }

        /// <summary>
        /// Đặt mức mưa/bụi theo thời tiết đã làm mượt. Gió (m/s, toạ độ Unity) làm mưa nghiêng và bụi trôi;
        /// `focus` là vị trí camera (hạt đi theo chỗ này).
        /// </summary>
        public void SetLevels(in WeatherLevels w, Vector2 wind, Vector3 focus)
        {
            if (!_ready) EnsureBuilt();
            Vector3 camPos = focus;

            // Mưa: tốc độ phát tỉ lệ với mức mưa, bão thì mưa nghiêng và dày hơn; ngoài ra đứng ở chỗ camera.
            float rain = Mathf.Clamp01(w.Rain);
            var rainEm = _rain.emission;
            rainEm.rateOverTime = rain > 0.001f ? rainMax * rain / RainLifetime : 0f;
            var rainVel = _rain.velocityOverLifetime;
            rainVel.x = wind.x * 0.6f + 0.15f * RainSpeed * w.Storm;
            rainVel.y = -RainSpeed;
            rainVel.z = wind.y * 0.6f;
            _rain.transform.position = camPos + Vector3.up * RainHeight;

            // Bụi: nằm sát mặt đất quanh người, trôi theo gió.
            float dust = Mathf.Clamp01(w.Dust);
            var dustEm = _dust.emission;
            dustEm.rateOverTime = dust > 0.001f ? dustMax * dust / DustLifetime : 0f;
            var dustVel = _dust.velocityOverLifetime;
            dustVel.x = wind.x + 1.5f;
            dustVel.z = wind.y;
            _dust.transform.position = new Vector3(camPos.x, camPos.y - 1f, camPos.z);
        }

        /// <summary>Huỷ hạt, vật liệu, tấm ảnh đã tạo (gọi lại EnsureBuilt để dựng lần nữa).</summary>
        public void Dispose()
        {
            if (_rain != null) Kill(_rain.gameObject);
            if (_dust != null) Kill(_dust.gameObject);
            Kill(_rainMat);
            Kill(_dustMat);
            Kill(_soft);
            Kill(_streak);
            _streak = null;
            _rain = null;
            _dust = null;
            _rainMat = null;
            _dustMat = null;
            _soft = null;
            _ready = false;
        }

        private static void Kill(UnityEngine.Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Destroy(o);
            else DestroyImmediate(o);
        }

        private void ConfigureRain()
        {
            var main = _rain.main;
            main.maxParticles = rainMax;
            main.startLifetime = RainLifetime;
            main.startSpeed = 0f;
            main.startSize = 0.12f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var shape = _rain.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(RainArea * 2f, 0.5f, RainArea * 2f);
            var vel = _rain.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.World;
            var psr = _rain.GetComponent<ParticleSystemRenderer>();
            psr.renderMode = ParticleSystemRenderMode.Stretch;
            psr.velocityScale = 0.06f;
            psr.lengthScale = 1f;
            _rain.Play();
        }

        private void ConfigureDust()
        {
            var main = _dust.main;
            main.maxParticles = dustMax;
            main.startLifetime = DustLifetime;
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(1.2f, 2.6f);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var shape = _dust.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(DustArea * 2f, 1.5f, DustArea * 2f);
            var vel = _dust.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.World;
            _dust.Play();
        }

        private ParticleSystem MakeSystem(string name, ParticleSystemRenderMode mode, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            // Module khởi tạo mặc định (một lần) rồi tắt phát xạ theo thời gian: rate đặt từ SetLevels.
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = false;
            var emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;
            var psr = go.GetComponent<ParticleSystemRenderer>();
            psr.renderMode = mode;
            psr.sharedMaterial = mat;
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;
            return ps;
        }

        private static Material MakeMaterial(string name, Shader shader, Texture2D tex, Color color)
        {
            var mat = new Material(shader) { name = name, mainTexture = tex };
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
            if (mat.HasProperty("_SrcBlend")) mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend")) mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            else mat.color = color;
            mat.renderQueue = (int)RenderQueue.Transparent;
            return mat;
        }

        /// <summary>Vạch mưa: alpha lớn ở giữa chiều ngang, đều theo chiều dọc. Tạo một lần.</summary>
        private static Texture2D MakeStreak(int w, int h)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[w * h];
            float c = (w - 1) * 0.5f;
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float d = Mathf.Abs(x - c) / c;
                    byte a = (byte)(255f * Mathf.Clamp01(1f - d) * Mathf.Clamp01(1f - d));
                    px[y * w + x] = new Color32(255, 255, 255, a);
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false);
            return tex;
        }

        /// <summary>Hạt mềm tròn (alpha giảm dần ra mép), tạo một lần.</summary>
        private static Texture2D MakeSoftDisc(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[size * size];
            float c = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c)) / c;
                    byte a = (byte)(255f * Mathf.Clamp01(1f - d) * Mathf.Clamp01(1f - d));
                    px[y * size + x] = new Color32(255, 255, 255, a);
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false);
            return tex;
        }
    }
}
