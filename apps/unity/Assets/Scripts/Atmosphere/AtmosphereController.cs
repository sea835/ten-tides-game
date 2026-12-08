using TenTides.Map;
using TenTides.Net;
using TenTides.Net.Schema;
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

        /// <summary>Lớp hậu kỳ được chỉnh theo phơi sáng và đêm (cùng bản profile, không ghi đè asset).</summary>
        /// <summary>
        /// Nhân độ sáng mặt trời/trăng của web khi đưa vào URP: tone map Neutral (không có AgX ở URP này) cháy cát sớm hơn
        /// AgX, nên hạ để cát ra màu như bản web. Chỉnh bằng ảnh.
        /// </summary>
        public const float SunGain = 0.6f;

        private VolumeProfile _runtimeProfile;
        private Material _sky;
        private ColorAdjustments _colorAdjust;
        private Vignette _vignette;
        private WeatherLevels _levels;
        private float _exposure = 1f;
        private bool _started;
        private double _clock = 0.35;
        private string _weatherName = "sunny";
        private string _biome = "temperate";
        private bool _manual;
        private bool _wired;

        /// <summary>Khí quyển đang áp (mức thời tiết đã làm mượt).</summary>
        public AtmosphereSnapshot Current { get; private set; }
        public WeatherLevels Levels => _levels;
        public float Exposure => _exposure;
        public double Clock => _clock;
        public string WeatherName => _weatherName;
        public string Biome => _biome;

        private void OnEnable()
        {
            Wire();
        }

        /// <summary>
        /// Gắn tham chiếu còn thiếu và bản sao profile (chạy một lần). Gọi từ OnEnable và từ Update/Snap để không phụ
        /// thuộc việc Unity có gọi OnEnable khi bật đối tượng trong Edit mode hay không.
        /// </summary>
        private void Wire()
        {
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
            if (viewCamera == null) viewCamera = Camera.main;
            if (weather == null) weather = GetComponentInChildren<AtmosphereWeather>();
            // Vòm trời: Procedural skybox, đỉnh ăn theo màu trời, chân trời theo màu sương (như web).
            Shader sky = Shader.Find("Skybox/Procedural");
            if (sky != null && _sky == null)
            {
                _sky = new Material(sky) { name = "Atmo_Sky" };
                RenderSettings.skybox = _sky;
            }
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

        private void OnDestroy()
        {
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
            _exposure = AtmosphereMath.ComputeWith(clock, _levels).ExposureTarget;
            Current = AtmosphereMath.ComputeWith(clock, _levels);
            Apply(Current, _levels, _exposure);
        }

        /// <summary>Bỏ chế độ thủ công, quay lại đọc state phòng.</summary>
        public void ResumeFromState()
        {
            _manual = false;
        }

        /// <summary>Đẩy khí quyển ra cảnh: mặt trời, sương, ambient, mặt phẳng xa, hậu kỳ và mưa/bụi.</summary>
        public void Apply(in AtmosphereSnapshot s, in WeatherLevels w, float exposure)
        {
            if (sun != null)
            {
                // Toạ độ web x → Unity −x. Đèn chiếu từ hướng `dir` về tâm nên hướng đi là −dir.
                Vector3 d = s.LightDir;
                Vector3 toLight = new Vector3(-d.x, d.y, d.z);
                sun.color = s.SunColor;
                sun.intensity = s.SunIntensity * SunGain;
                sun.transform.rotation = Quaternion.LookRotation(-toLight);
            }

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = s.FogColor;
            RenderSettings.fogStartDistance = s.FogNear;
            RenderSettings.fogEndDistance = s.FogFar;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            float hemi = s.HemiIntensity * AtmosphereMath.AmbientGain;
            RenderSettings.ambientSkyColor = AtmosphereMath.Scale(s.HemiColor, hemi);
            RenderSettings.ambientEquatorColor = AtmosphereMath.Scale(s.Horizon, hemi * 0.5f);
            RenderSettings.ambientGroundColor = AtmosphereMath.Scale(s.GroundColor, hemi);

            if (viewCamera != null) viewCamera.farClipPlane = s.CameraFar;
            if (_sky != null)
            {
                _sky.SetColor("_SkyTint", s.Top);
                _sky.SetColor("_GroundColor", s.Horizon);
                _sky.SetFloat("_Exposure", 1f);
                _sky.SetFloat("_SunSize", 0.02f);
                _sky.SetFloat("_SunSizeConvergence", 5f);
            }

            if (_colorAdjust != null)
            {
                _colorAdjust.postExposure.value = Mathf.Log(Mathf.Max(exposure, 0.01f), 2f);
                // Đêm ngả xanh lạnh (như mắt thấy trong đêm), ngày giữ tông hơi lạnh của grade war-drab.
                Color day = new Color(0.97f, 0.99f, 1.02f);
                Color night = new Color(0.86f, 0.95f, 1.2f);
                _colorAdjust.colorFilter.value = AtmosphereMath.Mix(day, night, s.NightGrade * 0.6f);
            }
            if (_vignette != null) _vignette.intensity.value = 0.3f;

            if (weather != null)
            {
                float windStrength = 1f + 0.8f * w.Rain + 2.2f * w.Storm + 0.4f * w.Snow;
                Vector3 focus = viewCamera != null ? viewCamera.transform.position : Vector3.zero;
                weather.SetLevels(w, new Vector2(windStrength, 0.35f * windStrength), focus);
            }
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
            float target = Current.ExposureTarget;
            float rate = target > _exposure ? 0.9f : 2.5f;
            _exposure += (target - _exposure) * (1f - Mathf.Exp(-rate * dt));
        }
    }
}
