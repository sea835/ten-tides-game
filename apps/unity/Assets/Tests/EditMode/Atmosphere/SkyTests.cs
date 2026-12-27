using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using TenTides.AtmosphereView;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace TenTides.Tests.Atmosphere
{
    /// <summary>
    /// Trời bình minh/hoàng hôn (B-VIS-6): tia nắng (GodRaysMath/GodRaysHook), màu trời/nắng/sương theo giờ (SkyPaintMath),
    /// cây lắc theo hướng gió (shader), vật liệu/shader có trong Resources.
    /// </summary>
    public class SkyTests
    {
        private readonly List<Object> _created = new List<Object>();
        private Vector4 _wind;

        [SetUp]
        public void SetUp()
        {
            _wind = Shader.GetGlobalVector("_TT_Wind");
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = _created.Count - 1; i >= 0; i--)
            {
                if (_created[i] != null) Object.DestroyImmediate(_created[i]);
            }
            _created.Clear();
            Shader.SetGlobalVector("_TT_Wind", _wind);
            GodRaysHook.SampleOverride = 0;
            GodRaysHook.Enabled = true;
            GodRaysHook.SetSun(Vector3.up, Color.white, 0f, 0f);
        }

        private T Track<T>(T o) where T : Object
        {
            _created.Add(o);
            return o;
        }

        private static AtmosphereSnapshot At(double clock, string weather = "sunny") => AtmosphereMath.Compute(clock, weather, "temperate");

        // ------------------------------------------------------------------ tia nắng: phần số

        [Test]
        public void GodRays_StrongerWhenSunIsLow()
        {
            AtmosphereSnapshot dawn = At(0.04);
            AtmosphereSnapshot noon = At(0.42);
            float dawnS = GodRaysMath.BaseStrength(in dawn, in dawn.Weather);
            float noonS = GodRaysMath.BaseStrength(in noon, in noon.Weather);
            Assert.That(dawnS, Is.GreaterThan(0.8f), "bình minh trời quang: gần tối đa");
            Assert.That(noonS, Is.InRange(0.2f, 0.3f), "trưa vẫn còn 25 %");
            Assert.That(dawnS, Is.GreaterThan(noonS * 2.5f));
        }

        [Test]
        public void GodRays_OffAtNightCloudAndFog()
        {
            AtmosphereSnapshot night = At(0.9);
            Assert.That(GodRaysMath.BaseStrength(in night, in night.Weather), Is.EqualTo(0f).Within(1e-5f), "đêm");

            AtmosphereSnapshot sunny = At(0.04);
            AtmosphereSnapshot storm = At(0.04, "storm");
            AtmosphereSnapshot fog = At(0.04, "fog");
            float s0 = GodRaysMath.BaseStrength(in sunny, in sunny.Weather);
            Assert.That(GodRaysMath.BaseStrength(in storm, in storm.Weather), Is.LessThan(0.15f * s0), "mây kín");
            Assert.That(GodRaysMath.BaseStrength(in fog, in fog.Weather), Is.LessThan(0.8f * s0), "sương");
        }

        [Test]
        public void GodRays_StrengthNeedsSunInFrontAndFadesOffEdge()
        {
            Assert.That(GodRaysMath.Strength(1f, -0.5f, new Vector2(0.5f, 0.5f)), Is.EqualTo(0f), "mặt trời sau lưng");
            Assert.That(GodRaysMath.Strength(1f, 0.04f, new Vector2(0.5f, 0.5f)), Is.EqualTo(0f), "ngưỡng hướng nhìn");
            Assert.That(GodRaysMath.Strength(1f, 0.9f, new Vector2(0.5f, 0.5f)), Is.EqualTo(GodRaysMath.Gain).Within(1e-5f));
            float half = GodRaysMath.Strength(1f, 0.9f, new Vector2(1.175f, 0.5f));
            Assert.That(half, Is.InRange(0.3f * GodRaysMath.Gain, 0.7f * GodRaysMath.Gain), "ra nửa đường tắt");
            Assert.That(GodRaysMath.Strength(1f, 0.9f, new Vector2(1.4f, 0.5f)), Is.EqualTo(0f).Within(1e-5f), "xa mép 0,35 khung thì tắt");
        }

        [Test]
        public void GodRays_ColorWarmsWhenLowAndSamplesFollowQuality()
        {
            Color noon = GodRaysMath.RayColor(Color.white, 0f);
            Color low = GodRaysMath.RayColor(Color.white, 1f);
            Assert.That(noon.b, Is.EqualTo(1f).Within(1e-5f));
            Assert.That(low.b, Is.LessThan(noon.b), "nắng thấp ngả cam");
            Assert.That(GodRaysMath.SamplesFor(TenTides.Settings.GraphicsQuality.High), Is.EqualTo(32));
            Assert.That(GodRaysMath.SamplesFor(TenTides.Settings.GraphicsQuality.Medium), Is.EqualTo(20));
            Assert.That(GodRaysMath.SamplesFor(TenTides.Settings.GraphicsQuality.Low), Is.EqualTo(0), "đồ hoạ thấp không có hậu kỳ: không tia");
            Assert.That(GodRaysMath.Falloff(0f), Is.EqualTo(1f));
            Assert.That(GodRaysMath.Falloff(1f), Is.LessThan(GodRaysMath.Falloff(0.5f)));
        }

        // ------------------------------------------------------------------ tia nắng: hook + shader

        [Test]
        public void GodRaysHook_StrengthForCameraFacingSun()
        {
            var go = Track(new GameObject("RaysCam"));
            Camera cam = go.AddComponent<Camera>();
            Vector3 sunDir = new Vector3(0.3f, 0.2f, 0.9f).normalized;
            GodRaysHook.SetSun(sunDir, Color.white, 1f, 1f);

            go.transform.rotation = Quaternion.LookRotation(sunDir, Vector3.up);
            Assert.That(GodRaysHook.StrengthFor(cam), Is.EqualTo(GodRaysMath.Gain).Within(1e-3f), "nhìn thẳng vào mặt trời");

            go.transform.rotation = Quaternion.LookRotation(-sunDir, Vector3.up);
            Assert.That(GodRaysHook.StrengthFor(cam), Is.EqualTo(0f), "quay lưng với mặt trời");

            GodRaysHook.SetSun(sunDir, Color.white, 0f, 1f);
            go.transform.rotation = Quaternion.LookRotation(sunDir, Vector3.up);
            Assert.That(GodRaysHook.StrengthFor(cam), Is.EqualTo(0f), "độ mạnh nền 0 (trưa/đêm/mây)");
        }

        [Test]
        public void GodRaysHook_SamplesOverrideBeatsQuality()
        {
            GodRaysHook.SampleOverride = 7;
            Assert.That(GodRaysHook.Samples(), Is.EqualTo(7));
        }

        [Test]
        public void GodRays_ShaderAndResourcesMaterialExistForBuilds()
        {
            Material m = Resources.Load<Material>("TenTidesGodRays");
            Assert.That(m, Is.Not.Null, "Resources/TenTidesGodRays.mat giữ shader trong bản build");
            Assert.That(m.shader.name, Is.EqualTo("Hidden/TenTides/GodRays"));
            Assert.That(m.shader.isSupported, Is.True, "shader tia nắng biên dịch được");
            Assert.That(m.shader.passCount, Is.EqualTo(2), "pass tính tia + pass cộng");
        }

        [Test]
        public void GodRaysHook_RegistersAndUnregistersByRefCount()
        {
            bool before = GodRaysHook.Registered;
            Assert.That(GodRaysHook.Register(null), Is.True);
            Assert.That(GodRaysHook.Register(null), Is.True);
            GodRaysHook.Unregister();
            Assert.That(GodRaysHook.Registered, Is.True, "còn một người dùng");
            GodRaysHook.Unregister();
            Assert.That(GodRaysHook.Registered, Is.EqualTo(before));
        }

        // ------------------------------------------------------------------ màu trời/nắng/sương theo giờ

        [Test]
        public void SkyPaint_GoldenHourOnlyWhenSunIsLow()
        {
            AtmosphereSnapshot dawn = At(0.04);
            AtmosphereSnapshot dusk = At(0.79);
            AtmosphereSnapshot noon = At(0.42);
            AtmosphereSnapshot night = At(0.9);
            Assert.That(SkyPaintMath.Compute(in dawn).Golden, Is.GreaterThan(0.6f));
            Assert.That(SkyPaintMath.Compute(in dusk).Golden, Is.GreaterThan(0.6f));
            Assert.That(SkyPaintMath.Compute(in noon).Golden, Is.EqualTo(0f).Within(1e-5f));
            Assert.That(SkyPaintMath.Compute(in night).Golden, Is.EqualTo(0f).Within(1e-5f));
            AtmosphereSnapshot cloudy = At(0.04, "storm");
            Assert.That(SkyPaintMath.Compute(in cloudy).Golden, Is.LessThan(0.5f * SkyPaintMath.Compute(in dawn).Golden), "mây kín mất giờ vàng");
        }

        [Test]
        public void SkyPaint_DawnIsPinkerThanDusk_SunGetsDeeper()
        {
            AtmosphereSnapshot dawn = At(0.04);
            AtmosphereSnapshot dusk = At(0.79);
            SkyPaint d = SkyPaintMath.Compute(in dawn);
            SkyPaint e = SkyPaintMath.Compute(in dusk);
            Assert.That(d.GlowColor.g, Is.GreaterThan(e.GlowColor.g), "bình minh hồng, hoàng hôn cam đỏ");
            Assert.That(d.SunColor.b, Is.LessThan(dawn.SunColor.b), "nắng thấp đậm hơn");
            AtmosphereSnapshot noon = At(0.42);
            SkyPaint n = SkyPaintMath.Compute(in noon);
            Assert.That(n.SunColor.r, Is.EqualTo(noon.SunColor.r).Within(1e-5f), "trưa giữ nguyên màu web");
            Assert.That(n.SunColor.b, Is.EqualTo(noon.SunColor.b).Within(1e-5f));
        }

        [Test]
        public void SkyPaint_ShadowsSoftenWhenLowAndKeepNoonStrength()
        {
            AtmosphereSnapshot noon = At(0.42);
            AtmosphereSnapshot dusk = At(0.79);
            AtmosphereSnapshot night = At(0.9);
            Assert.That(SkyPaintMath.Compute(in noon).ShadowStrength, Is.EqualTo(SkyPaintMath.ShadowDay).Within(1e-4f));
            float low = SkyPaintMath.Compute(in dusk).ShadowStrength;
            Assert.That(low, Is.LessThan(0.8f).And.GreaterThan(0.5f), "bóng dài nhạt hơn");
            Assert.That(SkyPaintMath.Compute(in night).ShadowStrength, Is.EqualTo(SkyPaintMath.ShadowDay).Within(1e-4f), "đêm giữ như cũ");
        }

        [Test]
        public void SkyPaint_FogScatterWarmsOnlyAtGoldenHour()
        {
            AtmosphereSnapshot dusk = At(0.79);
            AtmosphereSnapshot noon = At(0.42);
            SkyPaint pd = SkyPaintMath.Compute(in dusk);
            SkyPaint pn = SkyPaintMath.Compute(in noon);
            var basis = new Color(0.1f, 0.1f, 0.1f, 1f);
            Color warm = SkyPaintMath.FogSunScatter(basis, in pd, in dusk.Weather);
            Color cool = SkyPaintMath.FogSunScatter(basis, in pn, in noon.Weather);
            Assert.That(warm.r, Is.GreaterThan(basis.r + 0.02f));
            Assert.That(warm.r - basis.r, Is.GreaterThan(warm.b - basis.b), "thêm ấm (đỏ nhiều hơn xanh)");
            Assert.That(cool.r, Is.EqualTo(basis.r).Within(1e-5f));
            WeatherLevels fogged = At(0.79, "fog").Weather;
            Assert.That(SkyPaintMath.FogSunScatter(basis, in pd, in fogged).r, Is.LessThan(warm.r), "sương dày nuốt ánh nắng ấm");
        }

        [Test]
        public void SkyShader_HasGoldenHourProperties()
        {
            Shader sky = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Shaders/Sky/TenTidesSky.shader");
            Assert.That(sky, Is.Not.Null);
            var m = Track(new Material(sky));
            Assert.That(m.HasProperty("_SunGlow"), Is.True);
            Assert.That(m.HasProperty("_GlowColor"), Is.True);
            Assert.That(m.HasProperty("_AntiColor"), Is.True);
        }

        [Test]
        public void Controller_PaintsGoldenHourOnSkyAndSunShadow()
        {
            var root = Track(new GameObject("SkyPaintTest"));
            root.SetActive(false);
            Light sun = Track(root.AddComponent<Light>());
            sun.type = LightType.Directional;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.85f;
            var camGo = Track(new GameObject("SkyPaintCam"));
            camGo.transform.SetParent(root.transform, false);
            Camera cam = camGo.AddComponent<Camera>();
            var c = root.AddComponent<AtmosphereController>();
            var so = new SerializedObject(c);
            so.FindProperty("sun").objectReferenceValue = sun;
            so.FindProperty("viewCamera").objectReferenceValue = cam;
            so.FindProperty("skyShader").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Shaders/Sky/TenTidesSky.shader");
            so.ApplyModifiedProperties();
            root.SetActive(true);

            c.Snap(0.79, "sunny", "temperate");
            Assert.That(c.Paint.Golden, Is.GreaterThan(0.6f));
            Assert.That(RenderSettings.skybox.GetFloat("_SunGlow"), Is.EqualTo(c.Paint.Golden).Within(1e-4f));
            Assert.That(sun.shadowStrength, Is.LessThan(0.8f), "bóng chiều nhạt hơn");
            Assert.That(c.GodRaysActive, Is.True, "tia nắng đã cắm vào URP");

            c.Snap(0.42, "sunny", "temperate");
            Assert.That(c.Paint.Golden, Is.EqualTo(0f).Within(1e-5f));
            Assert.That(sun.shadowStrength, Is.EqualTo(SkyPaintMath.ShadowDay).Within(1e-4f));
            Assert.That(RenderSettings.skybox.GetFloat("_SunGlow"), Is.EqualTo(0f).Within(1e-4f));
        }

        [Test]
        public void PaintSky_ClearNoonIsBlueWithBrighterHorizon_OtherWeatherKeepsWebColors()
        {
            AtmosphereSnapshot noon = At(0.42);
            AtmosphereSnapshot p = SkyPaintMath.PaintSky(in noon);
            Assert.That(p.Top.b, Is.GreaterThan(p.Top.r * 3f), "đỉnh xanh");
            Assert.That(p.Horizon.grayscale, Is.GreaterThan(p.Top.grayscale * 1.5f), "chân trời sáng hơn đỉnh");
            Assert.That(p.FogColor, Is.EqualTo(p.Horizon), "sương ăn màu chân trời");
            foreach (AtmosphereSnapshot s in new[] { At(0.9), At(0.42, "fog"), At(0.42, "storm") })
            {
                AtmosphereSnapshot q = SkyPaintMath.PaintSky(in s);
                Assert.That(q.Top, Is.EqualTo(s.Top));
                Assert.That(q.Horizon, Is.EqualTo(s.Horizon));
            }
            Assert.That(AtmosphereController.GradeExposureBias(1f, 0.8f), Is.LessThan(AtmosphereController.GradeExposureBias(1f) - 0.25f), "đêm mưa tối hơn đêm quang");
            Assert.That(AtmosphereController.GradeExposureBias(0f, 1f), Is.EqualTo(AtmosphereController.GradeExposureBias(0f)), "ngày không đổi");
        }

        [Test]
        public void CloudsAndSky_FollowTimeAndWeather()
        {
            AtmosphereSnapshot noon = At(0.42), storm = At(0.42, "storm"), dusk = At(0.79), night = At(0.9);
            SkyPaintMath.CloudColors(in noon, 0f, out Color dayLit, out _);
            SkyPaintMath.CloudColors(in storm, 0f, out Color stormLit, out _);
            SkyPaintMath.CloudColors(in night, 0f, out Color nightLit, out _);
            SkyPaintMath.CloudColors(in dusk, SkyPaintMath.Compute(in dusk).Golden, out Color duskLit, out Color duskShade);
            Assert.That(stormLit.grayscale, Is.LessThan(0.25f * dayLit.grayscale), "mây bão xám đậm");
            Assert.That(nightLit.grayscale, Is.LessThan(0.05f), "mây đêm tối");
            Assert.That(duskLit.r, Is.GreaterThan(duskLit.b * 2f), "phía nắng cam");
            Assert.That(duskShade.b, Is.GreaterThan(duskShade.g), "đáy xám tím");
            Assert.That(SkyPaintMath.SkyAndFog(in storm).FogColor.grayscale, Is.LessThan(0.7f * storm.FogColor.grayscale), "bão ngày tối nặng");
            Assert.That(SkyPaintMath.SkyAndFog(in noon).Horizon, Is.EqualTo(noon.Horizon), "nắng trưa không đổi");
        }

        [Test]
        public void EveningIsDesaturated_WetNightSkyMatchesFog_GlassAndTallGrassDimAtNight()
        {
            AtmosphereSnapshot noon = At(0.42), evening = At(0.72), rainNight = At(0.9, "rain"), clearNight = At(0.9);
            Assert.That(SkyPaintMath.Evening(in noon), Is.EqualTo(0f).Within(1e-4f));
            Assert.That(SkyPaintMath.Evening(in evening), Is.GreaterThan(0.6f));
            AtmosphereSnapshot e = SkyPaintMath.SkyAndFog(SkyPaintMath.PaintSky(in evening));
            Assert.That(e.Top.b, Is.LessThan(e.Top.r * 3.5f), "đỉnh chiều xám xanh, không đậm màu");
            Assert.That(e.Horizon.r, Is.GreaterThanOrEqualTo(e.Horizon.b), "chân trời chiều ấm");

            AtmosphereSnapshot w = SkyPaintMath.SkyAndFog(in rainNight);
            Assert.That(w.FogColor.grayscale, Is.EqualTo(w.Horizon.grayscale).Within(1e-4f), "sương cùng độ sáng với chân trời");
            SkyPaintMath.CloudColors(in rainNight, 0f, out Color lit, out Color shade);
            Assert.That(w.Horizon.grayscale, Is.InRange(shade.grayscale, lit.grayscale), "mây đêm mưa quanh cùng độ sáng");
            Assert.That(SkyPaintMath.SkyAndFog(in clearNight).Horizon, Is.EqualTo(clearNight.Horizon));

            Assert.That(SkyPaintMath.GlassOpacity(0f), Is.EqualTo(0.67f).Within(1e-4f));
            Assert.That(SkyPaintMath.GlassOpacity(1f), Is.LessThan(0.3f));
            Assert.That(VegetationWind.GrassTint(0f, 0f), Is.EqualTo(Color.white));
            Assert.That(VegetationWind.GrassTint(1f, 0f).g, Is.LessThan(0.8f));
        }

        // ------------------------------------------------------------------ W27: trời, sương khớp nhau theo giờ

        // Bình minh, sáng, trưa, chiều, hoàng hôn, đêm.
        private static readonly double[] SixHours = { 0.04, 0.2, 0.41, 0.62, 0.78, 0.92 };

        private static float Luma(Color c) => 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;

        [Test]
        public void Horizon_SkyMatchesFarFog_AllHoursAndWeathers()
        {
            var root = Track(new GameObject("HorizonTest"));
            root.SetActive(false);
            var c = root.AddComponent<AtmosphereController>();
            var so = new SerializedObject(c);
            so.FindProperty("skyShader").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Shaders/Sky/TenTidesSky.shader");
            so.ApplyModifiedProperties();
            root.SetActive(true);
            foreach (string weather in new[] { "sunny", "cloudy", "rain", "fog", "storm", "snow" })
                foreach (double clock in SixHours)
                {
                    c.Snap(clock, weather, "temperate");
                    FogSettings f = c.Fog;
                    Color sky = c.SkyMaterial.GetColor("_HorizonColor").linear;
                    Color fog = AtmosphereFog.HorizonColor(in f);
                    string tag = $"{weather}@{clock}";
                    foreach (float v in new[] { sky.r, sky.g, sky.b, fog.r, fog.g, fog.b, f.Density, f.WarmTint.r, f.CoolTint.b })
                        Assert.That(float.IsNaN(v) || float.IsInfinity(v), Is.False, tag);
                    Assert.That(Luma(sky), Is.EqualTo(Luma(fog)).Within(0.06f * Luma(fog) + 1e-4f), tag);
                }
        }

        [Test]
        public void DayBrightness_FallsMonotonicallyAwayFromNoon()
        {
            foreach (string weather in new[] { "sunny", "cloudy", "rain", "fog", "storm", "snow" })
                foreach (double end in new[] { 0.05, 0.77 })
                {
                    float prev = float.MaxValue;
                    for (int i = 0; i <= 20; i++)
                    {
                        AtmosphereSnapshot s = At(0.41 + (end - 0.41) * i / 20.0, weather);
                        float v = (Luma(s.SunColor) * s.SunIntensity * s.SunDir.y + Luma(s.HemiColor) * s.HemiIntensity) * s.ExposureTarget;
                        Assert.That(v, Is.LessThanOrEqualTo(prev + 1e-5f), $"{weather} → {end}, bước {i}");
                        prev = v;
                    }
                }
        }

        /// <summary>
        /// Dáng người 30 m đêm mưa/bão: nền (sương chân trời) ra màn hình 42–75/255 (đủ thấy mà vẫn là đêm), đồng phục tối
        /// (albedo 0,06) không dưới 18/255 và nền sáng hơn nó ít nhất 1,4 lần để tách được dáng.
        /// </summary>
        [Test]
        public void WetNight_FigureReadsAgainstFog()
        {
            foreach (string weather in new[] { "rain", "storm" })
            {
                AtmosphereSnapshot s = At(0.92, weather);
                AtmosphereSnapshot sky = SkyPaintMath.SkyAndFog(SkyPaintMath.PaintSky(in s));
                FogSettings f = AtmosphereFog.Build(in sky, in s.Weather, 0f);
                float exposure = s.ExposureTarget * Mathf.Pow(2f, AtmosphereController.GradeExposureBias(s.Night, s.Overcast, s.Weather.Storm));
                var lit = new Color[1];
                AtmosphereProbe.BuildAmbientProbe(in s, AtmosphereMath.AmbientGain).Evaluate(new[] { Vector3.forward }, lit);
                float back = Luma(AtmosphereFog.HorizonColor(in f)) * exposure;
                float figure = Luma(lit[0]) * 0.06f * exposure;
                Assert.That(Mathf.LinearToGammaSpace(back) * 255f, Is.InRange(42f, 75f), weather + " nền");
                Assert.That(Mathf.LinearToGammaSpace(figure) * 255f, Is.GreaterThan(18f), weather + " người");
                Assert.That(back / figure, Is.GreaterThan(1.4f), weather + " tương phản");
            }
        }

        [Test]
        public void Fog_MorningMistLiesLow_AndWarmsOnlySunSide()
        {
            AtmosphereSnapshot dawn = At(0.04), noon = At(0.41), dusk = At(0.79);
            FogSettings a = AtmosphereFog.Build(in dawn, in dawn.Weather, 0f);
            FogSettings b = AtmosphereFog.Build(in noon, in noon.Weather, 0f);
            FogSettings e = AtmosphereFog.Build(in dusk, in dusk.Weather, 0f);
            Assert.That(a.GroundScale, Is.LessThan(0.5f * b.GroundScale), "sáng: lớp sương thấp");
            Assert.That(e.GroundScale, Is.EqualTo(b.GroundScale).Within(1e-4f), "chiều: không sương thung lũng");
            Assert.That(a.WarmTint.r, Is.GreaterThan(a.WarmTint.b), "phía nắng ấm");
            Assert.That(a.CoolTint.b, Is.GreaterThan(a.CoolTint.r), "phía đối diện lạnh");
        }

        [Test]
        public void Vegetation_TranslucencyDimsAtDuskAndRestores()
        {
            var m = Track(new Material(AssetDatabase.LoadAssetAtPath<Shader>("Assets/Shaders/Vegetation/TenTidesInstanced.shader")));
            m.SetFloat("_Translucency", 0.5f);
            var wind = new VegetationWind();
            wind.Add(m);
            wind.ApplyLight(0f, 1f);
            Assert.That(m.GetFloat("_Translucency"), Is.EqualTo(0.2f).Within(1e-4f));
            wind.Restore();
            Assert.That(m.GetFloat("_Translucency"), Is.EqualTo(0.5f).Within(1e-4f));
        }

        // ------------------------------------------------------------------ cây lắc theo hướng gió

        [Test]
        public void VegetationShader_ReadsWindDirectionFromGlobal()
        {
            string path = Path.Combine(Application.dataPath, "Shaders/Vegetation/TenTidesInstanced.shader");
            string src = File.ReadAllText(path);
            Assert.That(src, Does.Contain("_TT_Wind"), "đọc biến gió toàn cục của AtmosphereController");
            Assert.That(src, Does.Contain("TT_WindDir()"));
            Assert.That(src, Does.Not.Contain("posWS.z += sway * 0.5"), "không còn hướng cố định (+x, +0,5 z)");
            // Cả pass vẽ, pass đổ bóng và hai pass depth phải lắc cùng hướng: một hàm dùng chung (TT_SwayPositionWS) gọi từ cả ba đỉnh.
            Assert.That(CountOf(src, "posWS.xz += sway * TT_WindDir();"), Is.EqualTo(1), "công thức lắc chỉ nằm ở hàm dùng chung");
            Assert.That(CountOf(src, "TT_SwayPositionWS(IN.positionOS.xyz, IN.color)"), Is.EqualTo(3), "ForwardLit, ShadowCaster và DepthOnly/DepthNormals");
        }

        [Test]
        public void Controller_PublishesWindVectorForVegetation()
        {
            var root = Track(new GameObject("WindDirTest"));
            var c = root.AddComponent<AtmosphereController>();
            c.Snap(0.42, "storm", "temperate");
            Vector4 w = Shader.GetGlobalVector("_TT_Wind");
            Assert.That(new Vector2(w.x, w.y).magnitude, Is.GreaterThan(1f), "gió bão có vận tốc");
            Assert.That(new Vector2(w.x, w.y).normalized.x, Is.EqualTo(c.Wind.Dir.x).Within(1e-3f), "hướng khớp WindSample.Dir");
        }

        private static int CountOf(string text, string needle)
        {
            int n = 0, i = 0;
            while ((i = text.IndexOf(needle, i, System.StringComparison.Ordinal)) >= 0) { n++; i += needle.Length; }
            return n;
        }
    }
}
