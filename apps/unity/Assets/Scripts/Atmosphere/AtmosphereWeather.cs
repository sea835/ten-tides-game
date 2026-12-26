using System;
using TenTides.FxGuards;
using TenTides.Settings;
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
        [SerializeField] private int snowMax = 750;
        [SerializeField] private int breathMax = 24;
        [SerializeField] private Shader lightningShader;

        private const float RainLifetime = 0.55f;
        private const float RainSpeed = 26f;
        private const float RainHeight = 12f;
        private const float RainArea = 30f;
        /// <summary>
        /// Độ đục vật liệu mưa. Hạ từ 0,55 xuống 0,42: bão kéo dài vạch (lengthScale) và hạt chồng lên nhau nên tổng độ sáng đã
        /// tăng theo Storm; alpha không tăng thêm theo Storm. Mưa xa vẫn thấy rõ (vạch dài ~1,6 m, đặc ở giữa).
        /// </summary>
        public const float RainAlpha = 0.42f;
        /// <summary>Hạt mưa gần camera hơn khoảng này (m) mờ hẳn về 0: hạt Stretch sát ống kính phình theo phối cảnh thành vệt trắng chiếm màn hình.</summary>
        public const float RainNearFadeDistance = 1.5f;
        /// <summary>Hạt mưa xa camera hơn khoảng này (m) hiện đủ độ đục; giữa near và far mờ dần (smoothstep).</summary>
        public const float RainFarFadeDistance = 4f;
        /// <summary>0–1 ban đêm: hạt mưa không chiếu sáng nên tự tối, mảnh và mờ theo đêm (ngày giữ nguyên).</summary>
        public float Night { get; set; }
        private const float RainWidth = 0.068f;
        private const float DustLifetime = 4f;
        private const float DustArea = 35f;
        private const float SnowLifetime = 5.0f;
        private const float SnowSpeed = 1.55f;
        private const float SnowHeight = 15f;
        private const float SnowArea = 22f;
        private const float BreathLifetime = 0.75f;
        private const int BoltVariants = 5;

        private ParticleSystem _rain;
        private ParticleSystemRenderer _rainRenderer;
        private ParticleSystem.Particle[] _rainBuf;
        private ParticleSystem _dust;
        private ParticleSystem _snow;
        private ParticleSystem _breath;
        private Material _rainMat;
        private Material _dustMat;
        private Material _snowMat;
        private Material _breathMat;
        private Texture2D _soft;
        private Texture2D _streak;
        private ParticleSystem.Particle[] _snowBuffer;

        private GameObject _boltGo;
        private MeshFilter _boltFilter;
        private MeshRenderer _boltRenderer;
        private Material _boltMat;
        private Mesh[] _boltMeshes;

        private bool _ready;
        private bool _snowReady;
        private bool _boltReady;

        public ParticleSystem Rain => _rain;
        public ParticleSystem Dust => _dust;
        public ParticleSystem Snow => _snow;
        public ParticleSystem Breath => _breath;
        public MeshRenderer LightningBoltRenderer => _boltRenderer;
        public int RainMax => rainMax;
        public int DustMax => dustMax;
        public int SnowMax => snowMax;
        public bool IsBuilt => _ready;
        public bool IsSnowBuilt => _snowReady;
        public bool IsBoltBuilt => _boltReady;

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
            Shader shader = ShaderLibrary.ResolveParticlesUnlit();
            _rainMat = MakeMaterial("Atmo_Rain", shader, _streak, new Color(0.78f, 0.84f, 0.9f, RainAlpha));
            _dustMat = MakeMaterial("Atmo_Dust", shader, _soft, new Color(AtmosphereMath.DustColor.r, AtmosphereMath.DustColor.g, AtmosphereMath.DustColor.b, 0.3f));

            _rain = MakeSystem("Rain", ParticleSystemRenderMode.Stretch, _rainMat);
            ConfigureRain();
            _dust = MakeSystem("Dust", ParticleSystemRenderMode.Billboard, _dustMat);
            ConfigureDust();
            _ready = true;
        }

        /// <summary>Dựng trước hệ hạt tuyết và hơi thở lạnh (tạo khi có tuyết để không đổi tập hạt mặc định lúc trời quang).</summary>
        public void EnsureSnowBuilt()
        {
            if (!_ready) EnsureBuilt();
            if (_snowReady) return;

            Shader shader = ShaderLibrary.ResolveParticlesUnlit();
            _snowMat = MakeMaterial("Atmo_Snow", shader, _soft, new Color(0.94f, 0.97f, 1f, 0.85f));
            _snow = MakeSystem("Snow", ParticleSystemRenderMode.Billboard, _snowMat);
            ConfigureSnow();
            _snowBuffer = new ParticleSystem.Particle[Mathf.Max(1, snowMax)];

            _breathMat = MakeMaterial("Atmo_Breath", shader, _soft, new Color(0.88f, 0.92f, 0.98f, 0.10f));
            _breath = MakeSystem("ColdBreath", ParticleSystemRenderMode.Billboard, _breathMat);
            ConfigureBreath();
            _snowReady = true;
        }

        /// <summary>Dựng 5 biến thể lưới tia sét từ LightningMath (không cấp phát mỗi lần sét đánh).</summary>
        public void EnsureLightningBuilt(Shader overrideShader = null)
        {
            if (_boltReady) return;

            Shader shader = overrideShader != null
                ? overrideShader
                : (lightningShader != null ? lightningShader : (ShaderLibrary.Find(ShaderLibrary.LightningBoltName) ?? ShaderLibrary.ResolveParticlesUnlit()));
            _boltMat = new Material(shader) { name = "Atmo_LightningBolt" };
            if (_boltMat.HasProperty("_Color")) _boltMat.SetColor("_Color", new Color(0.86f, 0.94f, 1f, 1f));
            if (_boltMat.HasProperty("_Intensity")) _boltMat.SetFloat("_Intensity", 4f);

            _boltGo = new GameObject("LightningBolt");
            _boltGo.transform.SetParent(transform, false);
            _boltFilter = _boltGo.AddComponent<MeshFilter>();
            _boltRenderer = _boltGo.AddComponent<MeshRenderer>();
            _boltRenderer.sharedMaterial = _boltMat;
            _boltRenderer.shadowCastingMode = ShadowCastingMode.Off;
            _boltRenderer.receiveShadows = false;
            _boltRenderer.enabled = false;

            _boltMeshes = new Mesh[BoltVariants];
            var verts = new System.Collections.Generic.List<Vector3>(256);
            var colors = new System.Collections.Generic.List<Color>(256);
            var tris = new System.Collections.Generic.List<int>(384);
            for (int i = 0; i < BoltVariants; i++)
            {
                var segs = LightningMath.BuildBolt(101 + i * 37);
                LightningMath.BuildBoltMesh(segs, 1.25f, verts, colors, tris);
                var m = new Mesh { name = $"LightningBolt_{i}" };
                m.SetVertices(verts);
                m.SetColors(colors);
                m.SetTriangles(tris, 0);
                m.RecalculateBounds();
                _boltMeshes[i] = m;
            }
            _boltFilter.sharedMesh = _boltMeshes[0];
            _boltReady = true;
        }

        /// <summary>Đặt vị trí và bật tia sét tại chân tia (worldPos, y = mặt đất).</summary>
        public void ShowBolt(Vector3 worldPos, float yawDeg, int variant)
        {
            if (!_boltReady) EnsureLightningBuilt();
            if (_boltGo == null || _boltMeshes == null || _boltMeshes.Length == 0) return;
            int idx = ((variant % _boltMeshes.Length) + _boltMeshes.Length) % _boltMeshes.Length;
            _boltFilter.sharedMesh = _boltMeshes[idx];
            _boltGo.transform.position = worldPos;
            _boltGo.transform.rotation = Quaternion.Euler(0f, yawDeg, 0f);
            _boltRenderer.enabled = true;
        }

        /// <summary>Cập nhật độ sáng/ẩn tia sét theo nhịp chớp.</summary>
        public void SetBoltVisual(bool visible, float flicker, float strength)
        {
            if (!_boltReady || _boltRenderer == null) return;
            _boltRenderer.enabled = visible;
            if (visible && _boltMat != null && _boltMat.HasProperty("_Intensity"))
            {
                _boltMat.SetFloat("_Intensity", (6.5f + 4.5f * strength) * Mathf.Max(0.25f, flicker));
            }
        }

        /// <summary>
        /// Đặt mức mưa/bụi/tuyết theo thời tiết đã làm mượt. Gió (m/s, toạ độ Unity) làm mưa nghiêng, tuyết lắc và bụi trôi;
        /// `focus` là vị trí camera (hạt đi theo chỗ này).
        /// </summary>
        public void SetLevels(in WeatherLevels w, Vector2 wind, Vector3 focus, Vector3? camForward = null)
        {
            if (!_ready) EnsureBuilt();
            Vector3 camPos = focus;

            // Mưa: tốc độ phát tỉ lệ với mức mưa, bão thì mưa nghiêng và dày hơn; ngoài ra đứng ở chỗ camera.
            float rain = Mathf.Clamp01(w.Rain);
            float night = Mathf.Clamp01(Night);
            float glow = Mathf.Lerp(1f, 0.35f, night);
            _rainMat.SetColor("_BaseColor", new Color(0.78f * glow, 0.84f * glow, 0.9f * glow, RainAlpha * Mathf.Lerp(1f, 0.6f, night)));
            var rainMain = _rain.main;
            rainMain.startSize = RainWidth * Mathf.Lerp(1f, 0.6f, night);
            var rainEm = _rain.emission;
            rainEm.rateOverTime = rain > 0.001f ? rainMax * rain / RainLifetime : 0f;
            var rainVel = _rain.velocityOverLifetime;
            rainVel.x = wind.x * 0.6f + 0.18f * RainSpeed * w.Storm;
            rainVel.y = -RainSpeed;
            rainVel.z = wind.y * 0.6f;
            var rainPsr = _rain.GetComponent<ParticleSystemRenderer>();
            if (rainPsr != null) rainPsr.lengthScale = 1f + 0.35f * w.Storm;
            _rain.transform.position = camPos + Vector3.up * RainHeight;
            FadeRainNearCamera(camPos);

            // Bụi: nằm sát mặt đất quanh người, trôi theo gió.
            float dust = Mathf.Clamp01(w.Dust);
            var dustEm = _dust.emission;
            dustEm.rateOverTime = dust > 0.001f ? dustMax * dust / DustLifetime : 0f;
            var dustVel = _dust.velocityOverLifetime;
            dustVel.x = wind.x + 1.5f;
            dustVel.z = wind.y;
            _dust.transform.position = new Vector3(camPos.x, camPos.y - 1f, camPos.z);

            // Tuyết & hơi thở lạnh: chỉ dựng khi thực sự có tuyết; hạt gói vòng quanh camera.
            float snow = Mathf.Clamp01(w.Snow);
            if (snow > 0.001f || _snowReady)
            {
                if (!_snowReady) EnsureSnowBuilt();
                var snowEm = _snow.emission;
                snowEm.rateOverTime = snow > 0.001f ? snowMax * snow / SnowLifetime : 0f;
                var snowVel = _snow.velocityOverLifetime;
                snowVel.x = wind.x * 0.55f;
                snowVel.y = -SnowSpeed;
                snowVel.z = wind.y * 0.55f;
                _snow.transform.position = camPos + Vector3.up * (SnowHeight * 0.35f);
                if (snow > 0.001f) WrapSnowParticles(camPos);

                if (_breath != null)
                {
                    var breathEm = _breath.emission;
                    breathEm.rateOverTime = snow > 0.4f ? 2.4f * Mathf.Clamp01((snow - 0.4f) / 0.6f) : 0f;
                    Vector3 fwd = camForward.HasValue && camForward.Value.sqrMagnitude > 0.01f ? camForward.Value.normalized : Vector3.forward;
                    Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;
                    _breath.transform.position = camPos + fwd * 0.45f + right * 0.05f + Vector3.down * 0.24f;
                }
            }
        }

        private void WrapSnowParticles(Vector3 focus)
        {
            if (_snow == null || _snowBuffer == null) return;
            int count = _snow.GetParticles(_snowBuffer);
            if (count <= 0) return;

            float span = SnowArea * 2f;
            float minY = focus.y - 3f;
            float maxY = minY + SnowHeight;
            bool changed = false;
            for (int i = 0; i < count; i++)
            {
                Vector3 p = _snowBuffer[i].position;
                float dx = p.x - focus.x;
                float dz = p.z - focus.z;
                bool moved = false;
                if (dx > SnowArea || dx < -SnowArea)
                {
                    p.x = focus.x + (Mathf.Repeat(dx + SnowArea, span) - SnowArea);
                    moved = true;
                }
                if (dz > SnowArea || dz < -SnowArea)
                {
                    p.z = focus.z + (Mathf.Repeat(dz + SnowArea, span) - SnowArea);
                    moved = true;
                }
                if (p.y < minY)
                {
                    p.y = maxY - Mathf.Repeat(minY - p.y, SnowHeight);
                    moved = true;
                }
                else if (p.y > maxY)
                {
                    p.y = minY + Mathf.Repeat(p.y - maxY, SnowHeight);
                    moved = true;
                }
                if (moved)
                {
                    _snowBuffer[i].position = p;
                    changed = true;
                }
            }
            if (changed) _snow.SetParticles(_snowBuffer, count);
        }

        /// <summary>Huỷ hạt, vật liệu, lưới tia sét và tấm ảnh đã tạo (gọi lại EnsureBuilt để dựng lần nữa).</summary>
        public void Dispose()
        {
            if (_rain != null) Kill(_rain.gameObject);
            if (_dust != null) Kill(_dust.gameObject);
            if (_snow != null) Kill(_snow.gameObject);
            if (_breath != null) Kill(_breath.gameObject);
            if (_boltGo != null) Kill(_boltGo);
            if (_boltMeshes != null)
            {
                for (int i = 0; i < _boltMeshes.Length; i++) Kill(_boltMeshes[i]);
                _boltMeshes = null;
            }
            Kill(_rainMat);
            Kill(_dustMat);
            Kill(_snowMat);
            Kill(_breathMat);
            Kill(_boltMat);
            Kill(_soft);
            Kill(_streak);
            _streak = null;
            _rain = null;
            _rainRenderer = null;
            _rainBuf = null;
            _dust = null;
            _snow = null;
            _breath = null;
            _boltGo = null;
            _boltFilter = null;
            _boltRenderer = null;
            _rainMat = null;
            _dustMat = null;
            _snowMat = null;
            _breathMat = null;
            _boltMat = null;
            _soft = null;
            _snowBuffer = null;
            _ready = false;
            _snowReady = false;
            _boltReady = false;
        }

        private static void Kill(UnityEngine.Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Destroy(o);
            else DestroyImmediate(o);
        }

        /// <summary>
        /// Làm mờ hạt mưa theo khoảng cách tới camera (alpha 0 trong near, đủ từ far): không cần shader/keyword nên chạy cả ở
        /// bản build (keyword _FADING_ON của URP Particles/Unlit bị cắt biến thể khi vật liệu tạo lúc chạy). Dùng mảng dựng sẵn,
        /// không cấp phát mỗi khung. Hạt mới sinh cách camera ~12 m nên chỉ cần xử lý hạt hiện có.
        /// </summary>
        public void FadeRainNearCamera(Vector3 camPos)
        {
            if (_rain == null) return;
            int n = _rain.particleCount;
            if (n <= 0) return;
            if (_rainBuf == null || _rainBuf.Length < rainMax) _rainBuf = new ParticleSystem.Particle[Mathf.Max(rainMax, n)];
            n = _rain.GetParticles(_rainBuf);
            float inv = 1f / Mathf.Max(0.01f, RainFarFadeDistance - RainNearFadeDistance);
            for (int i = 0; i < n; i++)
            {
                if (!FxRenderGuard.IsValidStretchParticle(_rain, _rainRenderer, _rainBuf[i]))
                {
                    _rainBuf[i].remainingLifetime = 0f;
                    continue;
                }

                float d = (_rainBuf[i].position - camPos).magnitude;
                float t = Mathf.Clamp01((d - RainNearFadeDistance) * inv);
                _rainBuf[i].startColor = new Color32(255, 255, 255, (byte)(255f * t * t * (3f - 2f * t)));
            }
            _rain.SetParticles(_rainBuf, n);
        }

        private void ConfigureRain()
        {
            var main = _rain.main;
            main.maxParticles = rainMax;
            main.startLifetime = RainLifetime;
            main.startSpeed = 0f;
            main.startSize = RainWidth;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var shape = _rain.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(RainArea * 2f, 0.5f, RainArea * 2f);
            var vel = _rain.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.World;
            _rainRenderer = _rain.GetComponent<ParticleSystemRenderer>();
            _rainRenderer.renderMode = ParticleSystemRenderMode.Stretch;
            _rainRenderer.velocityScale = 0.06f;
            _rainRenderer.lengthScale = 1f;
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

        private void ConfigureSnow()
        {
            var main = _snow.main;
            main.maxParticles = snowMax;
            main.startLifetime = SnowLifetime;
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.09f);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var shape = _snow.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(SnowArea * 2f, SnowHeight, SnowArea * 2f);
            var vel = _snow.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.World;
            var noise = _snow.noise;
            noise.enabled = true;
            noise.strength = 0.75f;
            noise.frequency = 0.55f;
            noise.scrollSpeed = 0.4f;
            noise.quality = ParticleSystemNoiseQuality.Medium;
            var col = _snow.colorOverLifetime;
            col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.12f), new GradientAlphaKey(1f, 0.85f), new GradientAlphaKey(0f, 1f) });
            col.color = grad;
            _snow.Play();
        }

        private void ConfigureBreath()
        {
            var main = _breath.main;
            main.maxParticles = breathMax;
            main.startLifetime = BreathLifetime;
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.18f, 0.35f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.10f);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var shape = _breath.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 18f;
            shape.radius = 0.02f;
            var vel = _breath.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.World;
            vel.y = 0.25f;
            var size = _breath.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.8f, 1f, 2.2f));
            var col = _breath.colorOverLifetime;
            col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.8f, 0.2f), new GradientAlphaKey(0f, 1f) });
            col.color = grad;
            _breath.Play();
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
