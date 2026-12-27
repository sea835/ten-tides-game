using TenTides.Core.Character;
using TenTides.Core.Combat;
using TenTides.Map;
using TenTides.Settings;
using UnityEngine;
using UnityEngine.Rendering;

namespace TenTides.Character
{
    /// <summary>
    /// Bối cảnh mặt đất cho hạt dưới chân (B-MOV-4): cảnh quan (biome) và mặt biển của map đang chơi, độ phủ tuyết do thời tiết.
    /// Tự đọc RoomMapLoader (mỗi 2 giây, chỉ khi có đổi map); module khác (âm thanh bước chân B-AUD-2, thời tiết) có thể đặt thẳng
    /// bằng <see cref="Set"/> / <see cref="SnowCover"/>.
    /// </summary>
    public static class FootFxWorld
    {
        public static string Biome = "";
        /// <summary>Mặt biển (m). Rất thấp = không có biển.</summary>
        public static float SeaLevel = -10000f;
        /// <summary>
        /// Độ phủ tuyết 0–1 (AtmosphereController.SnowCover). Trên 0,5 thì mặt đất nào cũng ra tuyết. Tự theo biến toàn cục
        /// _SnowCover mà AtmosphereController đặt mỗi khung (khỏi tham chiếu assembly Atmosphere, tránh vòng asmdef);
        /// đặt tay vẫn được và giữ đến khi thời tiết đổi giá trị.
        /// </summary>
        public static float SnowCover;
        private static readonly int SnowCoverId = Shader.PropertyToID("_SnowCover");
        private static float _lastGlobalSnow;

        private static RoomMapLoader _loader;
        private static LoadedMap _bound;
        private static double _nextCheck;

        /// <summary>Đặt tay (không cần RoomMapLoader), vd. trong kiểm thử hay ảnh chụp.</summary>
        public static void Set(string biome, float seaLevel)
        {
            Biome = biome ?? "";
            SeaLevel = seaLevel;
            _nextCheck = double.PositiveInfinity;
        }

        public static void Reset()
        {
            Biome = "";
            SeaLevel = -10000f;
            SnowCover = 0f;
            _lastGlobalSnow = Shader.GetGlobalFloat(SnowCoverId);
            _loader = null;
            _bound = null;
            _nextCheck = 0;
        }

        /// <summary>Cập nhật theo bản đồ đang nạp, tối đa mỗi 2 giây.</summary>
        public static void Refresh(double now)
        {
            // Tuyết phủ do thời tiết (AtmosphereController đặt _SnowCover): theo khi giá trị toàn cục đổi.
            float global = Shader.GetGlobalFloat(SnowCoverId);
            if (global != _lastGlobalSnow)
            {
                _lastGlobalSnow = global;
                SnowCover = global;
            }
            if (now < _nextCheck) return;
            _nextCheck = now + 2.0;
            if (_loader == null) _loader = Object.FindFirstObjectByType<RoomMapLoader>();
            LoadedMap map = _loader != null ? _loader.CurrentMap : null;
            if (map == null || map == _bound || map.Meta == null) return;
            _bound = map;
            Biome = map.Meta.biome ?? "";
            SeaLevel = map.Meta.seaLevel;
        }

        /// <summary>Collider này là hộp nhà/vật của map (không phải địa hình)? Hộp thì không bắn hạt.</summary>
        public static bool IsMapBox(Collider c)
        {
            return c != null && !(c is TerrainCollider) && c.TryGetComponent(out BoxColliderRef _);
        }
    }

    /// <summary>
    /// Hạt dưới chân: bụi (sa mạc), bọt nước (nước nông), tuyết bắn. Ba hệ hạt dùng chung toàn cảnh, dựng một lần,
    /// không cấp phát mỗi lần phát. Tối đa <see cref="FootSurface.MaxPerSecond"/> hạt mỗi giây trên toàn cảnh
    /// (<see cref="ParticleBudget"/>), và chỉ phát cho lính trong <see cref="MaxDistance"/> m quanh camera (hạt, không phải hoạt ảnh).
    /// </summary>
    public static class SoldierFootFx
    {
        /// <summary>Khoảng cách xa nhất tới camera mà còn phát hạt (m).</summary>
        public static float MaxDistance = 45f;

        public static readonly ParticleBudget Budget = new ParticleBudget();
        /// <summary>Tổng số hạt đã phát từ lúc dựng (cho kiểm thử, gỡ lỗi).</summary>
        public static int TotalEmitted { get; private set; }
        public static ParticleSystem DustSystem => _dust;
        public static ParticleSystem SplashSystem => _splash;
        public static ParticleSystem SnowSystem => _snow;
        public static ParticleSystem MudSystem => _mud;

        private static GameObject _root;
        private static ParticleSystem _dust;
        private static ParticleSystem _splash;
        private static ParticleSystem _snow;
        private static ParticleSystem _mud;
        private static Texture2D _soft;
        private static Material _dustMat, _splashMat, _snowMat, _mudMat;
        private static ParticleSystem.EmitParams _ep;
        private static uint _rng = 2463534242u;

        /// <summary>Phát hạt cho một bước chân. pos, normal: chỗ chân chạm đất; vel: vận tốc ngang (Unity); speed: m/s.</summary>
        public static int Emit(FootFxKind kind, Vector3 pos, Vector3 normal, Vector3 vel, float speed, double now)
        {
            if (kind == FootFxKind.None) return 0;
            Camera cam = Camera.main;
            if (cam != null && (cam.transform.position - pos).sqrMagnitude > MaxDistance * MaxDistance) return 0;
            int want = FootSurface.BurstCount(kind, speed);
            if (want <= 0) return 0;
            int n = Budget.Take(want, now);
            if (n <= 0) return 0;

            EnsureBuilt();
            ParticleSystem ps = kind == FootFxKind.Splash ? _splash
                : kind == FootFxKind.Snow ? _snow
                : kind == FootFxKind.Mud ? _mud
                : _dust;
            Vector3 back = vel.sqrMagnitude > 1e-4f ? -vel.normalized : Vector3.zero;
            float run = Mathf.Clamp01((speed - 1.8f) / 6f);
            for (int i = 0; i < n; i++)
            {
                Vector3 jitter = new Vector3(Rand(-0.07f, 0.07f), 0.02f, Rand(-0.07f, 0.07f));
                _ep.position = pos + jitter;
                switch (kind)
                {
                    case FootFxKind.Dust:
                        _ep.velocity = back * (0.5f + 1.1f * run) + normal * Rand(0.45f, 0.9f) + new Vector3(Rand(-0.35f, 0.35f), 0f, Rand(-0.35f, 0.35f));
                        _ep.startSize = Rand(0.32f, 0.55f);
                        _ep.startLifetime = Rand(0.65f, 1.05f);
                        _ep.startColor = new Color(0.80f, 0.69f, 0.50f, 0.8f);
                        break;
                    case FootFxKind.Snow:
                        _ep.velocity = back * (0.6f + 1.4f * run) + normal * Rand(1.0f, 2.1f) + new Vector3(Rand(-0.5f, 0.5f), 0f, Rand(-0.5f, 0.5f));
                        _ep.startSize = Rand(0.12f, 0.24f);
                        _ep.startLifetime = Rand(0.5f, 0.85f);
                        _ep.startColor = new Color(0.96f, 0.98f, 1f, 0.9f);
                        break;
                    case FootFxKind.Mud:
                        // Cục bùn văng thấp nặng, tối màu, không bay cao như bụi cát.
                        _ep.velocity = back * (0.45f + 0.95f * run) + normal * Rand(0.55f, 1.35f) + new Vector3(Rand(-0.45f, 0.45f), 0f, Rand(-0.45f, 0.45f));
                        _ep.startSize = Rand(0.08f, 0.16f);
                        _ep.startLifetime = Rand(0.28f, 0.52f);
                        _ep.startColor = new Color(0.16f, 0.11f, 0.07f, 0.95f);
                        break;
                    default:
                        _ep.velocity = back * (0.4f + 0.9f * run) + normal * Rand(1.6f, 2.9f) + new Vector3(Rand(-0.55f, 0.55f), 0f, Rand(-0.55f, 0.55f));
                        _ep.startSize = Rand(0.1f, 0.2f);
                        _ep.startLifetime = Rand(0.35f, 0.6f);
                        _ep.startColor = new Color(0.86f, 0.94f, 1f, 0.75f);
                        break;
                }
                ps.Emit(_ep, 1);
            }
            TotalEmitted += n;
            return n;
        }

        /// <summary>Người chạm nước (nhảy xuống, lội, bơi, xác rơi): phát WaterEvents, pool nước vẽ. Không giới hạn khoảng cách.</summary>
        public static void TrackWater(ref WaterBodyState state, Vector3 feet, float dt, bool swimming, double now)
        {
            WaterImpact.Body(ref state, feet.x, feet.y, feet.z, dt, swimming, now);
        }

        /// <summary>Xoá mọi hạt, đặt lại hạn mức và bộ đếm (kiểm thử, đổi map).</summary>
        public static void ResetState()
        {
            Budget.Reset();
            TotalEmitted = 0;
            if (_dust != null) _dust.Clear(true);
            if (_splash != null) _splash.Clear(true);
            if (_snow != null) _snow.Clear(true);
            if (_mud != null) _mud.Clear(true);
        }

        /// <summary>Huỷ hệ hạt, vật liệu và texture (kiểm thử, công cụ chụp ảnh trong Editor).</summary>
        public static void Dispose()
        {
            DestroyObjects();
            ResetState();
        }

        private static void DestroyObjects()
        {
            Destroy(_root);
            Destroy(_dustMat);
            Destroy(_splashMat);
            Destroy(_snowMat);
            Destroy(_mudMat);
            Destroy(_soft);
            _root = null;
            _dust = _splash = _snow = _mud = null;
            _dustMat = _splashMat = _snowMat = _mudMat = null;
            _soft = null;
        }

        private static void Destroy(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Object.Destroy(o);
            else Object.DestroyImmediate(o);
        }

        private static float Rand(float a, float b)
        {
            _rng ^= _rng << 13;
            _rng ^= _rng >> 17;
            _rng ^= _rng << 5;
            return a + (b - a) * ((_rng & 0xFFFFFF) / 16777216f);
        }

        private static void EnsureBuilt()
        {
            if (_root != null && _dust != null && _splash != null && _snow != null && _mud != null) return;
            DestroyObjects();
            _soft = MakeSoftDisc(32);
            Shader shader = ShaderLibrary.ResolveParticlesUnlit();
            _dustMat = MakeMaterial("FootFx_Dust", shader, _soft);
            _splashMat = MakeMaterial("FootFx_Splash", shader, _soft);
            _snowMat = MakeMaterial("FootFx_Snow", shader, _soft);
            _mudMat = MakeMaterial("FootFx_Mud", shader, _soft);

            _root = new GameObject("TenTides_FootFx");
            if (Application.isPlaying) Object.DontDestroyOnLoad(_root);
            else _root.hideFlags = HideFlags.HideAndDontSave;

            _dust = MakeSystem("Dust", _dustMat, 160, -0.04f, 0.4f, 2.4f);
            _splash = MakeSystem("Splash", _splashMat, 160, 0.9f, 0.1f, 0.8f);
            _snow = MakeSystem("Snow", _snowMat, 160, 0.7f, 0.2f, 1.3f);
            _mud = MakeSystem("Mud", _mudMat, 160, 1.4f, 0.25f, 0.7f);
        }

        private static ParticleSystem MakeSystem(string name, Material mat, int max, float gravity, float drag, float growEnd)
        {
            var go = new GameObject(name);
            go.transform.SetParent(_root.transform, false);
            if (!Application.isPlaying) go.hideFlags = HideFlags.HideAndDontSave;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.maxParticles = max;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = gravity;
            var emission = ps.emission;
            emission.enabled = false;
            var shape = ps.shape;
            shape.enabled = false;

            var lim = ps.limitVelocityOverLifetime;
            lim.enabled = true;
            lim.limit = 6f;
            lim.dampen = 0.2f;
            lim.drag = drag;

            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, growEnd));

            var col = ps.colorOverLifetime;
            col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0.0f, 0f), new GradientAlphaKey(1f, 0.12f), new GradientAlphaKey(0f, 1f) });
            col.color = grad;

            var psr = go.GetComponent<ParticleSystemRenderer>();
            psr.renderMode = ParticleSystemRenderMode.Billboard;
            psr.sharedMaterial = mat;
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;
            ps.Play(true);
            return ps;
        }

        private static Material MakeMaterial(string name, Shader shader, Texture2D tex)
        {
            var mat = new Material(shader) { name = name, mainTexture = tex, enableInstancing = true };
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
            if (mat.HasProperty("_SrcBlend")) mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend")) mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
            else mat.color = Color.white;
            mat.renderQueue = (int)RenderQueue.Transparent;
            return mat;
        }

        private static Texture2D MakeSoftDisc(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "FootFx_Soft" };
            var px = new Color32[size * size];
            float c = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c)) / c;
                    float a = Mathf.Clamp01(1f - d);
                    px[y * size + x] = new Color32(255, 255, 255, (byte)(255f * a * a));
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false);
            return tex;
        }
    }
}
