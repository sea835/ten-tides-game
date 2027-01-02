using System;
using TenTides.Map;
using TenTides.Net;
using TenTides.Net.Schema;
using TenTides.Settings;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace TenTides.AtmosphereView
{
    /// <summary>
    /// Khí quyển của trận: mặt trời (Directional Light), màu trời/ambient, sương mù (RenderSettings fog), mặt phẳng xa
    /// của camera, Volume hậu kỳ "war-drab" và mưa/bụi (AtmosphereWeather). Giờ và thời tiết đọc từ state phòng
    /// (IslandState.clock, IslandState.weather) mỗi khung; bản đồ (biome) từ RoomMapLoader. Không sửa state.
    /// </summary>
    public sealed class AtmosphereController : MonoBehaviour
    {
        [Header("Tham chiếu")]
        [SerializeField] private NetClient netClient;
        [SerializeField] private RoomMapLoader roomMapLoader;
        [SerializeField] private Light sun;
        [SerializeField] private Volume grade;
        [SerializeField] private VolumeProfile gradeProfile;
        [SerializeField] private AtmosphereWeather weather;
        [SerializeField] private Camera viewCamera;
        [SerializeField] private Material skyTemplate;
        [SerializeField] private Shader skyShader;
        [SerializeField] private Shader terrainSnowShader;
        [SerializeField] private Shader lightningShader;
        [SerializeField] private ReflectionProbe reflectionProbe;
        [Tooltip("Hidden/TenTides/HeightFog (sương theo độ cao); trống thì nạp Resources/TenTidesHeightFog.mat")]
        [SerializeField] private Shader heightFogShader;
        [Tooltip("Hidden/TenTides/GodRays (tia nắng); trống thì nạp Resources/TenTidesGodRays.mat")]
        [SerializeField] private Shader godRaysShader;

        /// <summary>
        /// Nhân độ sáng mặt trời/trăng của web khi đưa vào URP: AgX LUT nắn vùng sáng cao (cát/nắng) mềm hơn
        /// Neutral nên giữ được cường độ nắng tự nhiên gần 1.0 mà không bị cháy.
        /// </summary>
        public const float SunGain = 0.95f;
        public const float VignetteIntensity = 0.15f;

        /// <summary>
        /// Bù phơi sáng cho tonemap Neutral (26/12, thay ACES: ACES ép mặt khuất nắng thành đen và trời ngày thành xanh
        /// navy trong bản build). Ngày gần như không bù; đêm thêm để còn đọc được mà vẫn tối.
        /// </summary>
        public const float DayExposureBias = 0.1f;
        public const float NightExposureBias = 0.25f;

        /// <summary>Đêm mây kín/mưa không có trăng: hạ phơi sáng (EV) để ra đêm, vẫn thấy dáng người trên nền sương.</summary>
        public const float WetNightDim = 0.4f;
        /// <summary>Bão ban ngày: nâng phơi sáng (EV) cho đỡ xỉn.</summary>
        public const float StormDayLift = 0.35f;

        public static float GradeExposureBias(float night, float overcast = 0f, float storm = 0f) =>
            DayExposureBias + Mathf.Clamp01(night) * (NightExposureBias - WetNightDim * Mathf.Clamp01(overcast))
            + StormDayLift * Mathf.Clamp01(storm) * (1f - Mathf.Clamp01(night));

        private const float AmbientUpdateInterval = 0.25f;
        private const double AmbientClockThreshold = 0.0015;
        private const float AmbientWeatherThreshold = 0.008f;

        private const float ProbeUpdateInterval = 2.0f;
        private const double ProbeClockThreshold = 0.006;
        private const float ProbeWeatherThreshold = 0.03f;

        private static readonly int GrassNightId = Shader.PropertyToID("_TT_GrassNight");
        private static readonly int GrassEveningId = Shader.PropertyToID("_TT_GrassEvening");
        private static readonly int SnowCoverId = Shader.PropertyToID("_SnowCover");
        private static readonly int GrassWindId = Shader.PropertyToID("_GrassWind");
        private static readonly int SkyFlashId = Shader.PropertyToID("_Flash");
        private static readonly int WetnessId = Shader.PropertyToID("_TT_Wetness");
        private static readonly int RainId = Shader.PropertyToID("_TT_Rain");
        private static readonly int WindId = Shader.PropertyToID("_TT_Wind");

        private VolumeProfile _runtimeProfile;
        private Material _sky;
        private ColorAdjustments _colorAdjust;
        private Vignette _vignette;
        private LensFlareComponentSRP _sunFlare;
        private float _baseFlareIntensity = 1f;
        private WeatherLevels _levels;
        private float _exposure = 1f;
        private float _snowCover;
        private float _cloudDrift;
        private bool _started;
        private double _clock = 0.35;
        private string _weatherName = "sunny";
        private string _biome = "temperate";
        private bool _manual;
        private bool _wired;
        private bool _ownsProbe;
        private ProbeUpdateGate _ambientGate;
        private ProbeUpdateGate _probeGate;
        private int _ambientUpdateCount;
        private int _probeUpdateCount;

        // Môi trường (B-VIS-2..5): gió, độ ướt, sương theo độ cao, vật liệu ướt/cây lắc của bản đồ đang chơi.
        private readonly WetSurfaces _wetSurfaces = new WetSurfaces();
        private readonly VegetationWind _vegetationWind = new VegetationWind();
        private readonly PuddleState _puddles = new PuddleState();
        private readonly RainOcclusion _rainOcclusion = new RainOcclusion();
        private LoadedMap _manualMap;
        private bool _hasManualMap;
        private bool _fogHooked;
        private bool _fogTried;
        private bool _raysHooked;
        private bool _raysTried;
        private SkyPaint _paint;
        private float _wetness;
        private float _windTime;
        private WindSample _wind;
        private FogSettings _fog;
        /// <summary>Người chơi mình đang ngồi máy bay: nới sương và mặt phẳng xa.</summary>
        public static bool FlightView { get; set; }
        private float _flight;

        // Trạng thái sét: thời điểm đánh gần nhất, lần kế tiếp, độ mạnh, và tia gần có hiện lưới không.
        private float _flashAt = -10f;
        private float _nextStrikeAt = -1f;
        private float _strikeStrength;
        private bool _boltNear;
        private int _boltVariant;
        private int _strikeCount;

        /// <summary>Bắn khi có tia sét (vị trí chân/mây Unity, khoảng cách m, độ mạnh 0,6–1); AudioDirector nối tiếng sấm trễ 343 m/s.</summary>
        public event Action<Vector3, float, float> OnLightningStrike;

        /// <summary>Khí quyển đang áp (mức thời tiết đã làm mượt).</summary>
        public AtmosphereSnapshot Current { get; private set; }
        public WeatherLevels Levels => _levels;
        public float Exposure => _exposure;
        public float SnowCover => _snowCover;
        public float LightningFlash { get; private set; }
        public int StrikeCount => _strikeCount;
        public double Clock => _clock;
        public string WeatherName => _weatherName;
        public string Biome => _biome;
        public Material SkyMaterial => _sky;
        public ReflectionProbe SkyProbe => reflectionProbe;
        public int AmbientUpdateCount => _ambientUpdateCount;
        public int ProbeUpdateCount => _probeUpdateCount;
        /// <summary>Độ ướt bề mặt 0–1 đang áp (theo mưa, ướt nhanh khô chậm).</summary>
        public float Wetness => _wetness;
        /// <summary>Gió tức thời đang áp cho cỏ, cây, hạt mưa/bụi/tuyết.</summary>
        public WindSample Wind => _wind;
        /// <summary>Thông số sương theo độ cao đang áp.</summary>
        public FogSettings Fog => _fog;
        /// <summary>Vật liệu bản đồ đang được làm ướt (bản sao).</summary>
        public WetSurfaces WetSurfaces => _wetSurfaces;
        public VegetationWind VegetationWind => _vegetationWind;
        /// <summary>Vũng nước và gợn mưa (mức đầy theo thời gian mưa, giá trị toàn cục đã đẩy).</summary>
        public PuddleState Puddles => _puddles;
        /// <summary>Mái che mưa của bản đồ đang gắn (sàn trong nhà, gầm cầu không có vũng).</summary>
        public RainOcclusion RainOcclusion => _rainOcclusion;
        /// <summary>Sương theo độ cao đang thay sương Linear cho vật đục (pass Render Graph đã cắm).</summary>
        public bool HeightFogActive => _fogHooked && HeightFogHook.Enabled;
        /// <summary>Tia nắng đã cắm vào URP (độ mạnh theo giờ/thời tiết/hướng nhìn: <see cref="GodRaysHook.LastStrength"/>).</summary>
        public bool GodRaysActive => _raysHooked && GodRaysHook.Enabled;
        /// <summary>Phần vẽ thêm của trời bình minh/hoàng hôn đang áp (B-VIS-6).</summary>
        public SkyPaint Paint => _paint;

        private SkyVisibilityHook _skyVis;
        private bool _skyVisTried;

        private void OnEnable()
        {
            Wire();
        }

        private void OnDisable()
        {
            ReleaseEnvironment();
        }

        /// <summary>Gỡ pass sương, trả vật liệu bản đồ về gốc (gọi khi tắt/huỷ; Wire cắm lại khi bật).</summary>
        private void ReleaseEnvironment()
        {
            if (_fogHooked)
            {
                HeightFogHook.Unregister();
                _fogHooked = false;
            }
            _fogTried = false;
            if (_raysHooked)
            {
                GodRaysHook.Unregister();
                _raysHooked = false;
            }
            _raysTried = false;
            _skyVis?.Dispose();
            _skyVis = null;
            _skyVisTried = false;
            _wetSurfaces.Restore();
            _vegetationWind.Restore();
            _rainOcclusion.Release();
        }

        /// <summary>
        /// Dùng bản đồ này cho mặt ướt/cây lắc/độ cao sương thay vì RoomMapLoader.CurrentMap (dựng ảnh, test).
        /// Null: quay lại RoomMapLoader.
        /// </summary>
        public void BindMap(LoadedMap map)
        {
            _manualMap = map;
            _hasManualMap = map != null;
        }

        /// <summary>
        /// Gắn tham chiếu còn thiếu và bản sao profile (chạy một lần). Gọi từ OnEnable và từ Update/Snap để không phụ
        /// thuộc việc Unity có gọi OnEnable khi bật đối tượng trong Edit mode hay không.
        /// </summary>
        private void Wire()
        {
            if (!_fogHooked && !_fogTried)
            {
                _fogTried = true;
                _fogHooked = HeightFogHook.Register(heightFogShader);
            }
            if (!_raysHooked && !_raysTried)
            {
                _raysTried = true;
                _raysHooked = GodRaysHook.Register(godRaysShader);
            }
            if (!_skyVisTried)
            {
                _skyVisTried = true;
                _skyVis = SkyVisibilityHook.Create();
            }
            if (_wired) return;
            _wired = true;
            if (netClient == null) netClient = FindFirstObjectByType<NetClient>();
            if (roomMapLoader == null) roomMapLoader = FindFirstObjectByType<RoomMapLoader>();
            if (sun == null)
            {
                foreach (Light l in FindObjectsByType<Light>(FindObjectsSortMode.None))
                {
                    if (l.type == LightType.Directional) { sun = l; break; }
                }
            }
            if (sun != null)
            {
                _sunFlare = sun.GetComponent<LensFlareComponentSRP>();
                if (_sunFlare != null) _baseFlareIntensity = _sunFlare.intensity;
            }
            if (viewCamera == null) viewCamera = Camera.main;
            TenTides.RainGlass.RainGlassHook.Register(ShaderLibrary.Find(TenTides.RainGlass.RainGlassHook.ShaderName));
            if (weather == null) weather = GetComponentInChildren<AtmosphereWeather>();
            if (terrainSnowShader == null) terrainSnowShader = ShaderLibrary.Find(ShaderLibrary.SnowLitName);
            if (_wetSurfaces.PuddleShader == null) _wetSurfaces.PuddleShader = PuddleSurfaces.ResolveShader();
            if (lightningShader == null) lightningShader = ShaderLibrary.Find(ShaderLibrary.LightningBoltName);
            // Vòm trời: shader TenTides/Sky 1-pass (gradient, mặt trời, mây 2D cuộn, trăng/sao).
            if (_sky == null)
            {
                if (skyTemplate != null)
                {
                    _sky = new Material(skyTemplate) { name = "Atmo_Sky" };
                }
                else
                {
                    Shader sky = skyShader != null ? skyShader : (ShaderLibrary.Find(ShaderLibrary.SkyName) ?? ShaderLibrary.Find(ShaderLibrary.SkyboxProceduralName));
                    if (sky != null) _sky = new Material(sky) { name = "Atmo_Sky" };
                }
                if (_sky != null) RenderSettings.skybox = _sky;
            }
            EnsureReflectionProbe();
            if (grade != null && gradeProfile != null)
            {
                // Bản sao riêng của profile: chỉnh phơi sáng/đêm khung hình không ghi vào asset.
                _runtimeProfile = ScriptableObject.CreateInstance<VolumeProfile>();
                _runtimeProfile.name = gradeProfile.name;
                foreach (VolumeComponent item in gradeProfile.components) _runtimeProfile.components.Add(Instantiate(item));
                grade.profile = _runtimeProfile;
                _runtimeProfile.TryGet(out _colorAdjust);
                _runtimeProfile.TryGet(out _vignette);
            }
        }

        private void EnsureReflectionProbe()
        {
            if (Application.isPlaying && !QualitySettings.realtimeReflectionProbes)
            {
                QualitySettings.realtimeReflectionProbes = true;
            }

            if (reflectionProbe == null)
            {
                var go = new GameObject("Atmo_ReflectionProbe");
                go.transform.SetParent(transform, false);
                reflectionProbe = go.AddComponent<ReflectionProbe>();
                _ownsProbe = true;
            }

            reflectionProbe.mode = ReflectionProbeMode.Realtime;
            reflectionProbe.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
            reflectionProbe.clearFlags = ReflectionProbeClearFlags.Skybox;
            reflectionProbe.cullingMask = 0;
            reflectionProbe.resolution = 128;
            reflectionProbe.hdr = true;
            reflectionProbe.boxProjection = false;
            reflectionProbe.size = new Vector3(4000f, 4000f, 4000f);
            reflectionProbe.intensity = 0.85f;
            reflectionProbe.importance = 1;
        }

        private void OnDestroy()
        {
            ReleaseEnvironment();
            if (_ownsProbe && reflectionProbe != null)
            {
                if (RenderSettings.defaultReflectionMode == DefaultReflectionMode.Custom &&
                    (RenderSettings.customReflectionTexture == reflectionProbe.texture ||
                     RenderSettings.customReflectionTexture == reflectionProbe.realtimeTexture))
                {
                    RenderSettings.customReflectionTexture = null;
                }
                Kill(reflectionProbe.gameObject);
                reflectionProbe = null;
                _ownsProbe = false;
            }
            if (_sky != null) Kill(_sky);
            _sky = null;
            if (_runtimeProfile == null) return;
            foreach (VolumeComponent item in _runtimeProfile.components) Kill(item);
            Kill(_runtimeProfile);
            _runtimeProfile = null;
        }

        private static void Kill(UnityEngine.Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Destroy(o);
            else DestroyImmediate(o);
        }

        private void Update()
        {
            Wire();
            if (!_manual) ReadState();
            Step(Time.deltaTime);
            Apply(Current, _levels, _exposure);
            _skyVis?.Tick(CurrentMap());
            TenTides.RainGlass.RainGlassHook.Tick(Mathf.Clamp01(_levels.Rain), viewCamera, Time.unscaledDeltaTime);
        }

        /// <summary>Đặt giờ/thời tiết thủ công (không có phòng, hoặc test), áp ngay không làm mượt.</summary>
        public void Snap(double clock, string weatherName, string biome)
        {
            Wire();
            _manual = true;
            _clock = clock;
            _weatherName = weatherName;
            _biome = biome;
            _levels = AtmosphereMath.LevelsFor(weatherName, biome);
            _snowCover = _levels.Snow > 0.5f ? 1f : 0f;
            _wetness = WetnessMath.Target(in _levels);
            _puddles.Set(PuddleMath.Cap(PuddleMath.RainFor(in _levels)));
            _exposure = AtmosphereMath.ComputeWith(clock, _levels).ExposureTarget;
            Current = AtmosphereMath.ComputeWith(clock, _levels);
            ApplyInternal(Current, _levels, _exposure, forceProbes: true);
        }

        /// <summary>
        /// Đặt thẳng độ ướt và mức đầy vũng (dựng ảnh "mưa 10 s", "tạnh 60 s"…; trận thật thì Step tự tiến), áp ngay.
        /// </summary>
        public void SetSurfaceWater(float wetness, float puddleFill)
        {
            Wire();
            _wetness = Mathf.Clamp01(wetness);
            _puddles.Set(puddleFill);
            ApplyInternal(Current, _levels, _exposure, forceProbes: false);
            _wetSurfaces.Apply(_wetness, true);
        }

        /// <summary>Đặt lượng tuyết phủ mặt đất (0–1) phục vụ test và dựng cảnh.</summary>
        public void SetSnowCover(float cover)
        {
            _snowCover = Mathf.Clamp01(cover);
            Shader.SetGlobalFloat(SnowCoverId, _snowCover);
        }

        /// <summary>Kích hoạt ngay một tia sét (dùng trong bão hoặc test).</summary>
        public void TriggerLightning(bool near = true, float? angleRad = null, float? distanceUnit = null, int? seedVariant = null)
        {
            Wire();
            float now = Application.isPlaying ? Time.time : Time.realtimeSinceStartup;
            Vector3 focus = viewCamera != null ? viewCamera.transform.position : Vector3.zero;
            float angle = angleRad ?? UnityEngine.Random.Range(0f, Mathf.PI * 2f);
            float u = Mathf.Clamp01(distanceUnit ?? UnityEngine.Random.value);
            Vector2 strikeXZ = LightningMath.StrikePoint(new Vector2(focus.x, focus.z), angle, u, near, out float distance);

            float groundY = focus.y - 2f;
            if (roomMapLoader != null && roomMapLoader.CurrentMap != null)
            {
                LoadedMap map = roomMapLoader.CurrentMap;
                float sea = map.Meta != null ? map.Meta.seaLevel : 0f;
                groundY = sea;
                if (map.Terrain != null)
                {
                    float ty = map.Terrain.SampleHeight(new Vector3(strikeXZ.x, 0f, strikeXZ.y)) + map.Terrain.transform.position.y;
                    if (ty > groundY) groundY = ty;
                }
            }

            _flashAt = now;
            _strikeStrength = 0.65f + UnityEngine.Random.value * 0.35f;
            _boltNear = near;
            _boltVariant = seedVariant ?? (_strikeCount + UnityEngine.Random.Range(0, 5));
            _strikeCount++;

            if (weather != null)
            {
                weather.EnsureLightningBuilt(lightningShader);
                if (near)
                {
                    weather.ShowBolt(new Vector3(strikeXZ.x, groundY, strikeXZ.y), UnityEngine.Random.Range(0f, 360f), _boltVariant);
                }
                else
                {
                    weather.SetBoltVisual(false, 0f, 0f);
                }
            }

            float since = 0f;
            LightningFlash = AtmosphereMath.LightningFlicker(since) * _strikeStrength;
            Apply(Current, _levels, _exposure);
            OnLightningStrike?.Invoke(new Vector3(strikeXZ.x, groundY + 25f, strikeXZ.y), distance, _strikeStrength);
        }

        /// <summary>Bỏ chế độ thủ công, quay lại đọc state phòng.</summary>
        public void ResumeFromState()
        {
            _manual = false;
        }

        /// <summary>Đẩy khí quyển ra cảnh: mặt trời, sương, ambient SH L2, reflection probe, trời và mưa/bụi.</summary>
        public void Apply(in AtmosphereSnapshot s, in WeatherLevels w, float exposure)
        {
            ApplyInternal(in s, in w, exposure, forceProbes: false);
        }

        private void ApplyInternal(in AtmosphereSnapshot s, in WeatherLevels w, float exposure, bool forceProbes)
        {
            float flash = LightningFlash;
            // Phần vẽ thêm của bình minh/hoàng hôn: màu nắng đậm dần, quầng trời, bóng nhạt, tia nắng.
            _paint = SkyPaintMath.Compute(in s);

            if (sun != null)
            {
                // Toạ độ web x → Unity −x. Đèn chiếu từ hướng `dir` về tâm nên hướng đi là −dir.
                Vector3 d = s.LightDir;
                Vector3 toLight = new Vector3(-d.x, d.y, d.z);
                // Đêm: làm dịu bớt màu xanh gắt của ánh trăng để mặt đất không bị loá lơ, vẫn giữ tương phản với lửa nổ/đầu nòng.
                Color baseCol = s.Night > 0.001f
                    ? Color.Lerp(s.SunColor, new Color(0.76f, 0.84f, 0.96f), s.Night * 0.45f)
                    : _paint.SunColor;
                if (s.Night > 0.001f) baseCol = NightTone.Neutralize(baseCol, NightTone.Amount(in s));
                float nightAtten = s.Night > 0.001f ? Mathf.Lerp(1f, 0.68f, s.Night) : 1f;
                // Sương dày: nắng trực tiếp dịu đi (sét không đi qua hệ số này).
                float fogSun = AtmosphereFog.FogSunSoftening(w.Fog, AtmosphereFog.FogSunIntensityLoss);
                float baseInt = s.SunIntensity * SunGain * nightAtten * fogSun;

                sun.color = flash > 0.001f
                    ? Color.Lerp(baseCol, new Color(0.86f, 0.92f, 1f), flash * 0.85f)
                    : baseCol;
                sun.intensity = baseInt + flash * 2.8f;
                sun.transform.rotation = Quaternion.LookRotation(-toLight);
                // Nắng thấp: bóng dài nhạt và mềm (ánh trời lấp vào), sát chân trời thì tắt hẳn.
                if (sun.shadows != LightShadows.None)
                    sun.shadowStrength = _paint.ShadowStrength * AtmosphereFog.FogSunSoftening(w.Fog, AtmosphereFog.FogSunShadowLoss);
            }
            if (_raysHooked)
            {
                Vector3 raySun = new Vector3(-s.SunDir.x, s.SunDir.y, s.SunDir.z);
                // Sét loé: tia nắng tắt (không có nắng chiếu); trời đêm/mây kín đã về 0 trong BaseStrength.
                float rayBase = GodRaysMath.BaseStrength(in s, in w) * (1f - Mathf.Clamp01(flash * 2f));
                GodRaysHook.SetSun(raySun, _paint.SunColor, rayBase, GodRaysMath.LowSun(s.SunDir.y));
            }
            if (_sunFlare != null)
            {
                // Sương dày che mặt trời: quầng và đĩa lens flare cũng tắt theo (Fog 1 → không vẽ, Fog 0 → như cũ).
                float flareGain = Mathf.Clamp01(1f - s.Night * 2f) * Mathf.Clamp01(1f - w.Cloud * 0.85f) * Mathf.Clamp01(1f - w.Fog);
                _sunFlare.intensity = _baseFlareIntensity * flareGain;
                _sunFlare.enabled = flareGain > 0.02f;
            }

            // Sương Linear của RenderSettings giữ như web cho vật trong suốt (hạt, khói); vật đục và bầu trời dùng sương
            // theo độ cao (HeightFogHook tắt Linear cho chúng), nước sông tự tính cùng công thức.
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            AtmosphereSnapshot p = SkyPaintMath.PaintSky(in s);
            AtmosphereSnapshot sky = SkyPaintMath.SkyAndFog(in p);
            RenderSettings.fogStartDistance = s.FogNear;
            RenderSettings.fogEndDistance = s.FogFar;

            LoadedMap map = CurrentMap();
            _wetSurfaces.Bind(map);
            _rainOcclusion.Bind(map);
            _vegetationWind.Bind(map);
            float seaLevel = map != null && map.Meta != null ? map.Meta.seaLevel : 0f;
            // Bờ sương trôi theo giờ server (cùng đồng hồ cho mọi người chơi); chưa có ước lượng thì dùng giờ máy.
            double clockSec = Time.realtimeSinceStartupAsDouble;
            if (netClient != null && netClient.TryEstimateServerTime(clockSec, out double serverSec)) clockSec = serverSec;
            _fog = AtmosphereFog.Build(in sky, in w, seaLevel, clockSec);
            // fogColor được Unity đổi sRGB → tuyến tính: đưa .gamma để hạt/khói trong suốt cùng màu sương với vật đục.
            RenderSettings.fogColor = _fog.FogColor.gamma;
            _fog.SunScatter = SkyPaintMath.FogSunScatter(_fog.SunScatter, in _paint, in w)
                + _paint.EveningSun * (0.2f * _paint.Evening);
            _flight = Mathf.MoveTowards(_flight, FlightView ? 1f : 0f, Time.deltaTime);
            if (_flight > 0f) AtmosphereFog.Widen(ref _fog, _flight);
            bool heightFog = HeightFogActive;
            AtmosphereFog.PushGlobals(in _fog, heightFog);

            if (viewCamera != null) viewCamera.farClipPlane = heightFog ? _fog.CameraFar : s.CameraFar;
            if (_sky != null)
            {
                Vector3 sunDir = new Vector3(-s.SunDir.x, s.SunDir.y, s.SunDir.z).normalized;
                if (_sky.HasProperty("_TopColor"))
                {
                    // Wave M: vòm trời đêm/bão bớt xanh lam (cũng là nội dung của reflection probe nên vũng/mặt ướt phản chiếu
                    // trời xám tối thay vì xanh).
                    float skyNeutral = NightTone.Amount(in s) * 0.7f;
                    _sky.SetColor("_TopColor", NightTone.Neutralize(sky.Top, skyNeutral).gamma);
                    // Chân trời lấy đúng màu sương xa (không có viền sáng quanh núi).
                    _sky.SetColor("_HorizonColor", AtmosphereFog.HorizonColor(in _fog).gamma);
                    _sky.SetColor("_GroundColor", NightTone.Neutralize(s.GroundColor, skyNeutral));
                    _sky.SetColor("_SunColor", s.SunColor);
                    SkyPaintMath.CloudColors(in s, Mathf.Max(_paint.Golden, 0.4f * _paint.Evening), out Color cloudLit, out Color cloudShade);
                    // SetVector: không bị đổi sRGB → tuyến tính như SetColor.
                    _sky.SetVector("_CloudLit", cloudLit);
                    _sky.SetVector("_CloudShade", cloudShade);
                    _sky.SetVector("_SunDir", new Vector4(sunDir.x, sunDir.y, sunDir.z, 0f));
                    _sky.SetVector("_MoonDir", new Vector4(AtmosphereMath.UnityMoonDir.x, AtmosphereMath.UnityMoonDir.y, AtmosphereMath.UnityMoonDir.z, 0f));
                    _sky.SetFloat("_Night", s.Night);
                    _sky.SetFloat("_Cloud", w.Cloud);
                    _sky.SetFloat("_Storm", Mathf.Max(w.Storm, w.Rain * 0.6f));
                    _sky.SetFloat(SkyFlashId, flash);
                    _sky.SetFloat("_CloudDrift", _cloudDrift);
                    if (_sky.HasProperty("_SunGlow"))
                    {
                        _sky.SetFloat("_SunGlow", _paint.Golden);
                        _sky.SetColor("_GlowColor", _paint.GlowColor);
                        _sky.SetColor("_AntiColor", _paint.AntiColor);
                        _sky.SetFloat("_Evening", _paint.Evening);
                        _sky.SetVector("_EveningSun", _paint.EveningSun);
                    }
                }
                else
                {
                    _sky.SetColor("_SkyTint", s.Top);
                    _sky.SetColor("_GroundColor", s.Horizon);
                    _sky.SetFloat("_Exposure", 1f);
                }
            }

            Shader.SetGlobalFloat(SnowCoverId, _snowCover);
            Shader.SetGlobalFloat(GrassNightId, s.Night);
            Shader.SetGlobalFloat(GrassEveningId, _paint.Evening);
            TenTides.RainGlass.RainGlassInputs.Opacity = SkyPaintMath.GlassOpacity(s.Night);
            if (terrainSnowShader != null && roomMapLoader != null && roomMapLoader.CurrentMap != null && roomMapLoader.CurrentMap.Terrain != null)
            {
                Material tMat = roomMapLoader.CurrentMap.Terrain.materialTemplate;
                if (tMat != null && tMat.shader != terrainSnowShader)
                {
                    tMat.shader = terrainSnowShader;
                }
            }

            RenderSettings.ambientMode = AmbientMode.Custom;
            float now = Time.realtimeSinceStartup;
            if (_ambientGate.ShouldUpdate(now, _clock, in w, AmbientUpdateInterval, AmbientClockThreshold, AmbientWeatherThreshold, forceProbes))
            {
                RenderSettings.ambientProbe = AtmosphereProbe.BuildAmbientProbe(in p, AtmosphereMath.AmbientGain);
                _ambientUpdateCount++;
            }

            if (reflectionProbe != null)
            {
                if (Application.isPlaying && !QualitySettings.realtimeReflectionProbes)
                {
                    QualitySettings.realtimeReflectionProbes = true;
                }
                if (_probeGate.ShouldUpdate(now, _clock, in w, ProbeUpdateInterval, ProbeClockThreshold, ProbeWeatherThreshold, forceProbes))
                {
                    reflectionProbe.timeSlicingMode = forceProbes
                        ? ReflectionProbeTimeSlicingMode.NoTimeSlicing
                        : ReflectionProbeTimeSlicingMode.IndividualFaces;
                    reflectionProbe.RenderProbe();
                    _probeUpdateCount++;
                }

                Texture probeTex = reflectionProbe.realtimeTexture != null ? reflectionProbe.realtimeTexture : reflectionProbe.texture;
                if (probeTex != null && RenderSettings.customReflectionTexture != probeTex)
                {
                    RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
                    RenderSettings.customReflectionTexture = probeTex;
                }
            }

            if (_colorAdjust != null)
            {
                float effectiveExposure = exposure * (1f + flash * 0.65f);
                _colorAdjust.postExposure.value = Mathf.Log(Mathf.Max(effectiveExposure, 0.01f), 2f) + GradeExposureBias(s.Night, s.Overcast, w.Storm);
                // Đêm ngả xanh lạnh (như mắt thấy trong đêm), ngày giữ tông hơi lạnh của grade war-drab.
                Color day = new Color(0.98f, 0.99f, 1.01f);
                // Wave M: bộ lọc đêm bớt xanh (0,90/0,95/1,08 → 0,95/0,975/1,05) và còn rất nhẹ khi mây dày/bão.
                Color night = new Color(0.95f, 0.975f, 1.05f);
                _colorAdjust.colorFilter.value = AtmosphereMath.Mix(day, night, s.NightGrade * 0.5f * (1f - 0.6f * s.Overcast));
            }
            if (_vignette != null) _vignette.intensity.value = VignetteIntensity;

            // Gió theo thời tiết (WindMath): cỏ (_GrassWind: hướng, biên độ, độ giật), cây (biên độ vật liệu), hạt.
            _wind = WindMath.Sample(in w, _windTime);
            Vector2 windVel = _wind.Velocity;
            Shader.SetGlobalVector(GrassWindId, new Vector4(_wind.Dir.x, _wind.Dir.y, WindMath.GrassAmplitude(_wind.Speed), _wind.Gustiness));
            Shader.SetGlobalVector(WindId, new Vector4(windVel.x, windVel.y, _wind.Speed, _wind.Gust));
            _vegetationWind.Apply(WindMath.VegetationScale(_wind.Speed));
            _vegetationWind.ApplyLight(s.Night, _paint.Evening);

            // Mặt ướt: địa hình/cỏ/nước đọc biến toàn cục, vật liệu Lit của bản đồ đổi qua bản sao.
            Shader.SetGlobalFloat(WetnessId, _wetness);
            Shader.SetGlobalFloat(RainId, Mathf.Clamp01(w.Rain));
            _wetSurfaces.Apply(_wetness, forceProbes);
            // Vũng + gợn (B-VIS-4): mức chất lượng đọc từ GameSettings, "trong nhà" từ RainGlassInputs (AudioDirector ghi).
            _puddles.Push(PuddleMath.RainFor(in w), TenTides.RainGlass.RainGlassInputs.Indoor, GameSettings.Current.quality);

            if (weather != null)
            {
                Vector3 focus = viewCamera != null ? viewCamera.transform.position : Vector3.zero;
                Vector3? camFwd = viewCamera != null ? viewCamera.transform.forward : (Vector3?)null;
                // Hạt nhận nửa vận tốc gió (mưa nghiêng ≈ 10° trời quang, ≈ 20° khi bão giật).
                weather.Night = s.Night;
                weather.SetLevels(w, windVel * 0.5f, focus, camFwd);
            }
        }

        private LoadedMap CurrentMap()
        {
            if (_hasManualMap) return _manualMap;
            return roomMapLoader != null ? roomMapLoader.CurrentMap : null;
        }

        private void ReadState()
        {
            _biome = roomMapLoader != null && roomMapLoader.CurrentMap != null && roomMapLoader.CurrentMap.Meta != null
                ? roomMapLoader.CurrentMap.Meta.biome
                : "temperate";
            IslandState st = netClient != null && netClient.Room != null ? netClient.Room.State : null;
            if (st == null) return;
            _clock = st.clock;
            _weatherName = st.weather;
        }

        /// <summary>Làm mượt mức thời tiết (k = 0,35 mỗi giây, như web) và phơi sáng (lên chậm, tối nhanh).</summary>
        private void Step(float dt)
        {
            dt = Mathf.Min(dt, 0.1f);
            WeatherLevels goal = AtmosphereMath.LevelsFor(_weatherName, _biome);
            if (!_started)
            {
                _levels = goal;
                _wetness = WetnessMath.Target(in goal);
                _exposure = AtmosphereMath.ComputeWith(_clock, _levels).ExposureTarget;
                _started = true;
            }
            float k = Mathf.Min(1f, dt * 0.35f);
            _levels.Cloud = AtmosphereMath.Approach(_levels.Cloud, goal.Cloud, k);
            _levels.Rain = AtmosphereMath.Approach(_levels.Rain, goal.Rain, k);
            _levels.Fog = AtmosphereMath.Approach(_levels.Fog, goal.Fog, k);
            _levels.Storm = AtmosphereMath.Approach(_levels.Storm, goal.Storm, k);
            _levels.Snow = AtmosphereMath.Approach(_levels.Snow, goal.Snow, k);
            _levels.Dust = AtmosphereMath.Approach(_levels.Dust, goal.Dust, k);

            Current = AtmosphereMath.ComputeWith(_clock, _levels);
            _cloudDrift += dt * (0.012f + 0.05f * _levels.Storm);
            _snowCover = AtmosphereMath.SnowCoverStep(_snowCover, _levels.Snow, dt);
            _wetness = WetnessMath.Step(_wetness, WetnessMath.Target(in _levels), dt);
            _puddles.Step(PuddleMath.RainFor(in _levels), dt);
            _windTime += dt;

            float now = Application.isPlaying ? Time.time : Time.realtimeSinceStartup;
            if (_levels.Storm > 0.3f)
            {
                if (_nextStrikeAt < 0f) _nextStrikeAt = now + 2.5f;
                if (now >= _nextStrikeAt)
                {
                    _nextStrikeAt = now + LightningMath.NextInterval(_levels.Storm, UnityEngine.Random.value);
                    TriggerLightning(near: UnityEngine.Random.value < 0.65f);
                }
            }
            else
            {
                _nextStrikeAt = -1f;
            }

            float since = now - _flashAt;
            float flicker = (since >= 0f && since < 0.5f) ? AtmosphereMath.LightningFlicker(since) : 0f;
            LightningFlash = flicker * _strikeStrength;
            if (weather != null && weather.IsBoltBuilt)
            {
                bool showBolt = _boltNear && since >= 0f && since < LightningMath.BoltLife;
                weather.SetBoltVisual(showBolt, flicker, _strikeStrength);
            }

            float target = Current.ExposureTarget;
            float rate = target > _exposure ? 0.9f : 2.5f;
            _exposure += (target - _exposure) * (1f - Mathf.Exp(-rate * dt));
        }
    }
}
