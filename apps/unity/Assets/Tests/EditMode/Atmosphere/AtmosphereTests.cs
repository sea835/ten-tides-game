using System;
using System.IO;
using NUnit.Framework;
using TenTides.AtmosphereView;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace TenTides.Tests.Atmosphere
{
    public class AtmosphereTests
    {
        private const float Tol = 2e-3f;

        [Serializable]
        private class WebSample
        {
            public double clock;
            public string weather;
            public float elevation, night, dusk, day, overcast;
            public float[] sunDir, lightDir, sunColor, top, horizon, hemiColor, groundColor, fogColor;
            public float sunIntensity, hemiIntensity, fogNear, fogFar, exposureTarget, nightGrade;
            public float cloud, rain, fog, storm, snow;
        }

        [Serializable]
        private class WebFile
        {
            public string source;
            public WebSample[] samples;
        }

        private readonly System.Collections.Generic.List<UnityEngine.Object> _created = new System.Collections.Generic.List<UnityEngine.Object>();

        // Trạng thái RenderSettings lưu lại để trả về sau mỗi test (cảnh không bị đổi).
        private bool _fog;
        private FogMode _fogMode;
        private Color _fogColor;
        private float _fogNear, _fogFar;
        private AmbientMode _ambientMode;
        private Color _skyColor, _equatorColor, _groundColor;
        private Material _skybox;
        private SphericalHarmonicsL2 _ambientProbe;
        private DefaultReflectionMode _defaultReflectionMode;
        private Texture _customReflectionTexture;

        [SetUp]
        public void SetUp()
        {
            _fog = RenderSettings.fog;
            _fogMode = RenderSettings.fogMode;
            _fogColor = RenderSettings.fogColor;
            _fogNear = RenderSettings.fogStartDistance;
            _fogFar = RenderSettings.fogEndDistance;
            _ambientMode = RenderSettings.ambientMode;
            _skyColor = RenderSettings.ambientSkyColor;
            _equatorColor = RenderSettings.ambientEquatorColor;
            _groundColor = RenderSettings.ambientGroundColor;
            _skybox = RenderSettings.skybox;
            _ambientProbe = RenderSettings.ambientProbe;
            _defaultReflectionMode = RenderSettings.defaultReflectionMode;
            _customReflectionTexture = RenderSettings.customReflectionTexture;
        }

        [TearDown]
        public void TearDown()
        {
            RenderSettings.fog = _fog;
            RenderSettings.fogMode = _fogMode;
            RenderSettings.fogColor = _fogColor;
            RenderSettings.fogStartDistance = _fogNear;
            RenderSettings.fogEndDistance = _fogFar;
            RenderSettings.ambientMode = _ambientMode;
            RenderSettings.ambientSkyColor = _skyColor;
            RenderSettings.ambientEquatorColor = _equatorColor;
            RenderSettings.ambientGroundColor = _groundColor;
            RenderSettings.skybox = _skybox;
            RenderSettings.ambientProbe = _ambientProbe;
            RenderSettings.defaultReflectionMode = _defaultReflectionMode;
            RenderSettings.customReflectionTexture = _customReflectionTexture;

            for (int i = _created.Count - 1; i >= 0; i--)
            {
                if (_created[i] != null) UnityEngine.Object.DestroyImmediate(_created[i]);
            }
            _created.Clear();
        }

        private T Track<T>(T o) where T : UnityEngine.Object
        {
            _created.Add(o);
            return o;
        }

        private static WebFile LoadWeb()
        {
            string path = Path.Combine(Application.dataPath, "Tests/EditMode/Atmosphere/atmosphere.json");
            return JsonUtility.FromJson<WebFile>(File.ReadAllText(path));
        }

        private static Vector3 V(float[] a) => new Vector3(a[0], a[1], a[2]);

        private static void AssertColor(float[] expected, Color actual, string what)
        {
            Assert.That(actual.r, Is.EqualTo(expected[0]).Within(Tol), what + ".r");
            Assert.That(actual.g, Is.EqualTo(expected[1]).Within(Tol), what + ".g");
            Assert.That(actual.b, Is.EqualTo(expected[2]).Within(Tol), what + ".b");
        }

        // ------------------------------------------------------------------ đối chiếu với web

        [Test]
        public void Compute_MatchesWebDayCycleSamples()
        {
            WebFile file = LoadWeb();
            Assert.That(file.samples.Length, Is.GreaterThanOrEqualTo(20));
            foreach (WebSample s in file.samples)
            {
                string tag = $"clock={s.clock} weather={s.weather}";
                AtmosphereSnapshot a = AtmosphereMath.Compute(s.clock, s.weather, "temperate");

                Assert.That(a.Elevation, Is.EqualTo(s.elevation).Within(Tol), tag + " elevation");
                Assert.That(a.Night, Is.EqualTo(s.night).Within(Tol), tag + " night");
                Assert.That(a.Dusk, Is.EqualTo(s.dusk).Within(Tol), tag + " dusk");
                Assert.That(a.Day, Is.EqualTo(s.day).Within(Tol), tag + " day");
                Assert.That(a.Overcast, Is.EqualTo(s.overcast).Within(Tol), tag + " overcast");

                // Toạ độ web: cùng hướng với bản TS (chưa đổi trục x sang Unity).
                Vector3 sd = V(s.sunDir);
                Assert.That(a.SunDir.x, Is.EqualTo(sd.x).Within(Tol), tag + " sunDir.x");
                Assert.That(a.SunDir.y, Is.EqualTo(sd.y).Within(Tol), tag + " sunDir.y");
                Assert.That(a.SunDir.z, Is.EqualTo(sd.z).Within(Tol), tag + " sunDir.z");
                Vector3 ld = V(s.lightDir);
                Assert.That(a.LightDir.x, Is.EqualTo(ld.x).Within(Tol), tag + " lightDir.x");
                Assert.That(a.LightDir.y, Is.EqualTo(ld.y).Within(Tol), tag + " lightDir.y");
                Assert.That(a.LightDir.z, Is.EqualTo(ld.z).Within(Tol), tag + " lightDir.z");

                AssertColor(s.sunColor, a.SunColor, tag + " sunColor");
                AssertColor(s.top, a.Top, tag + " top");
                AssertColor(s.horizon, a.Horizon, tag + " horizon");
                AssertColor(s.hemiColor, a.HemiColor, tag + " hemiColor");
                AssertColor(s.groundColor, a.GroundColor, tag + " groundColor");
                AssertColor(s.fogColor, a.FogColor, tag + " fogColor");
                Assert.That(a.SunIntensity, Is.EqualTo(s.sunIntensity).Within(Tol), tag + " sunIntensity");
                Assert.That(a.HemiIntensity, Is.EqualTo(s.hemiIntensity).Within(Tol), tag + " hemiIntensity");
                Assert.That(a.FogNear, Is.EqualTo(s.fogNear).Within(0.05f), tag + " fogNear");
                Assert.That(a.FogFar, Is.EqualTo(s.fogFar).Within(0.05f), tag + " fogFar");
                Assert.That(a.ExposureTarget, Is.EqualTo(s.exposureTarget).Within(Tol), tag + " exposureTarget");
                Assert.That(a.NightGrade, Is.EqualTo(s.nightGrade).Within(Tol), tag + " nightGrade");

                Assert.That(a.Weather.Cloud, Is.EqualTo(s.cloud).Within(Tol), tag + " cloud");
                Assert.That(a.Weather.Rain, Is.EqualTo(s.rain).Within(Tol), tag + " rain");
                Assert.That(a.Weather.Fog, Is.EqualTo(s.fog).Within(Tol), tag + " fog");
                Assert.That(a.Weather.Storm, Is.EqualTo(s.storm).Within(Tol), tag + " storm");
                Assert.That(a.Weather.Snow, Is.EqualTo(s.snow).Within(Tol), tag + " snow");
            }
        }

        [Test]
        public void SunAndMoon_SwitchAtSunset()
        {
            AtmosphereSnapshot day = AtmosphereMath.Compute(0.5, "sunny", "temperate");
            AtmosphereSnapshot night = AtmosphereMath.Compute(0.9, "sunny", "temperate");
            Assert.That(day.Elevation, Is.GreaterThan(0.5f));
            Assert.That(night.Elevation, Is.EqualTo(0f));
            Assert.That(night.Night, Is.EqualTo(1f));
            Assert.That(night.LightDir.y, Is.GreaterThan(0f), "trăng ở trên trời");
            Assert.That(night.SunIntensity, Is.EqualTo(1.05f * 1f).Within(Tol));
        }

        [Test]
        public void Levels_DesertDustOnlyOnDesertAndGrowsWithStorm()
        {
            Assert.That(AtmosphereMath.LevelsFor("sunny", "temperate").Dust, Is.EqualTo(0f));
            float calm = AtmosphereMath.LevelsFor("sunny", "desert").Dust;
            float storm = AtmosphereMath.LevelsFor("storm", "desert").Dust;
            Assert.That(calm, Is.GreaterThan(0f));
            Assert.That(storm, Is.GreaterThan(calm));
            Assert.That(AtmosphereMath.LevelsFor("bogus", "temperate").Cloud, Is.EqualTo(0.15f).Within(Tol), "thời tiết lạ = trời quang như web");
        }

        [Test]
        public void FarForFog_MatchesWebRule()
        {
            Assert.That(AtmosphereMath.FarForFog(10f), Is.EqualTo(60f));
            Assert.That(AtmosphereMath.FarForFog(280f), Is.EqualTo(300f));
            Assert.That(AtmosphereMath.FarForFog(281f), Is.EqualTo(300f));
            Assert.That(AtmosphereMath.FarForFog(290f), Is.EqualTo(310f));
        }

        // ------------------------------------------------------------------ controller áp đúng cảnh

        private AtmosphereController MakeController(out Light sun, out Camera cam, out Volume volume, out AtmosphereWeather fx)
        {
            var root = Track(new GameObject("AtmoTest"));
            root.SetActive(false);
            sun = Track(root.AddComponent<Light>());
            sun.type = LightType.Directional;
            var camGo = Track(new GameObject("AtmoCam"));
            camGo.transform.SetParent(root.transform, false);
            cam = camGo.AddComponent<Camera>();
            var volGo = Track(new GameObject("AtmoVolume"));
            volGo.transform.SetParent(root.transform, false);
            volume = volGo.AddComponent<Volume>();
            var fxGo = Track(new GameObject("AtmoFx"));
            fxGo.transform.SetParent(root.transform, false);
            fx = fxGo.AddComponent<AtmosphereWeather>();

            var c = root.AddComponent<AtmosphereController>();
            var so = new SerializedObject(c);
            so.FindProperty("sun").objectReferenceValue = sun;
            so.FindProperty("viewCamera").objectReferenceValue = cam;
            so.FindProperty("grade").objectReferenceValue = volume;
            so.FindProperty("gradeProfile").objectReferenceValue = AssetDatabase.LoadAssetAtPath<VolumeProfile>("Assets/Settings/Atmosphere/AtmosphereGrade.asset");
            so.FindProperty("skyShader").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Shaders/Sky/TenTidesSky.shader");
            so.FindProperty("weather").objectReferenceValue = fx;
            so.ApplyModifiedProperties();
            root.SetActive(true);
            return c;
        }

        [Test]
        public void Controller_AppliesFogAmbientSunAndFarPlane()
        {
            AtmosphereController c = MakeController(out Light sun, out Camera cam, out _, out _);
            Assert.That(c, Is.Not.Null);
            c.Snap(0.5, "fog", "temperate");
            AtmosphereSnapshot s = AtmosphereMath.Compute(0.5, "fog", "temperate");

            Assert.That(RenderSettings.fog, Is.True);
            Assert.That(RenderSettings.fogMode, Is.EqualTo(FogMode.Linear));
            Assert.That(RenderSettings.fogStartDistance, Is.EqualTo(s.FogNear).Within(0.01f));
            Assert.That(RenderSettings.fogEndDistance, Is.EqualTo(s.FogFar).Within(0.5f));
            Assert.That(RenderSettings.fogColor.r, Is.EqualTo(s.FogColor.gamma.r).Within(Tol));
            Assert.That(RenderSettings.fogColor.b, Is.EqualTo(s.FogColor.gamma.b).Within(Tol));
            Assert.That(RenderSettings.ambientMode, Is.EqualTo(AmbientMode.Custom));
            // Có sương theo độ cao (B-VIS-3) thì mặt phẳng xa lùi ra tới chỗ sương đã gần kín, không bao giờ gần hơn luật web.
            float expectedFar = c.HeightFogActive ? AtmosphereFog.CameraFar(s.FogNear, s.FogFar) : AtmosphereMath.FarForFog(s.FogFar);
            Assert.That(cam.farClipPlane, Is.EqualTo(expectedFar).Within(0.01f));
            Assert.That(cam.farClipPlane, Is.GreaterThanOrEqualTo(AtmosphereMath.FarForFog(s.FogFar) - 0.01f));
            Assert.That(RenderSettings.skybox, Is.Not.Null, "vòm trời được dựng");
            Assert.That(RenderSettings.skybox.GetColor("_TopColor").b, Is.EqualTo(s.Top.gamma.b).Within(Tol), "đỉnh trời ăn theo giờ");
            Assert.That(RenderSettings.skybox.GetColor("_HorizonColor").r, Is.EqualTo(s.Horizon.gamma.r).Within(Tol), "chân trời ăn theo sương");
            Assert.That(RenderSettings.skybox.GetFloat("_Cloud"), Is.EqualTo(s.Weather.Cloud).Within(Tol), "mây ăn theo thời tiết");
            Assert.That(c.SkyProbe, Is.Not.Null, "probe phản chiếu bầu trời được tạo");
            Assert.That(c.SkyProbe.cullingMask, Is.EqualTo(0), "probe chỉ chụp skybox");
            Assert.That(c.SkyProbe.clearFlags, Is.EqualTo(ReflectionProbeClearFlags.Skybox));

            // Mặt trời: x web bị đổi dấu, đèn đi theo −(hướng tới đèn).
            Vector3 toLight = new Vector3(-s.LightDir.x, s.LightDir.y, s.LightDir.z).normalized;
            Vector3 forward = sun.transform.forward;
            Assert.That(Vector3.Dot(forward, -toLight), Is.EqualTo(1f).Within(1e-3f), "hướng đèn");
            // Sương dày làm nắng trực tiếp dịu đi (−40 % ở sương đầy đủ, part 4); không sương thì đúng như cũ.
            float fogSun = AtmosphereFog.FogSunSoftening(s.Weather.Fog, AtmosphereFog.FogSunIntensityLoss);
            Assert.That(sun.intensity, Is.EqualTo(s.SunIntensity * AtmosphereController.SunGain * fogSun).Within(Tol));
            Assert.That(sun.color.r, Is.EqualTo(s.SunColor.r).Within(Tol));
        }

        [Test]
        public void Controller_SunFlareFadesOutInFullFog_UnchangedAtFogZero()
        {
            AtmosphereController c = MakeController(out Light sun, out _, out _, out _);
            LensFlareComponentSRP flare = sun.gameObject.AddComponent<LensFlareComponentSRP>();
            float baseIntensity = flare.intensity;

            c.Snap(0.5, "sunny", "temperate");
            Assert.That(AtmosphereMath.Compute(0.5, "sunny", "temperate").Night, Is.LessThan(0.01f), "giữa ngày: không đêm");
            float clearGain = 1f - AtmosphereMath.LevelsFor("sunny", "temperate").Cloud * 0.85f;
            Assert.That(flare.enabled, Is.True);
            Assert.That(flare.intensity, Is.EqualTo(baseIntensity * clearGain).Within(1e-3f), "trời quang: quầng như cũ");

            c.Snap(0.5, "cloudy", "temperate");
            Assert.That(AtmosphereMath.LevelsFor("cloudy", "temperate").Fog, Is.EqualTo(0f), "mây không có sương");
            float cloudyGain = 1f - AtmosphereMath.LevelsFor("cloudy", "temperate").Cloud * 0.85f;
            Assert.That(flare.intensity, Is.EqualTo(baseIntensity * cloudyGain).Within(1e-3f), "Fog 0: không đổi so với trước");

            c.Snap(0.5, "fog", "temperate");
            Assert.That(AtmosphereMath.LevelsFor("fog", "temperate").Fog, Is.EqualTo(1f));
            Assert.That(flare.enabled, Is.False, "sương dày nhất: không vẽ quầng/đĩa");
            Assert.That(flare.intensity, Is.EqualTo(0f).Within(1e-4f));
        }

        [Test]
        public void Controller_AppliesVolumeGradeAndExposure()
        {
            AtmosphereController c = MakeController(out _, out _, out Volume volume, out _);
            c.Snap(0.5, "sunny", "temperate");
            VolumeProfile p = volume.profile;
            Assert.That(p, Is.Not.Null, "Volume có profile war-drab");
            Assert.That(p.TryGet(out ColorAdjustments ca), Is.True);
            // 26/12 (chủ dự án giao quyền hình ảnh): Neutral thay ACES (ACES nén vùng tối), tắt LUT AgX, bão hoà −2, tương phản +24.
            Assert.That(ca.saturation.value, Is.EqualTo(-2f).Within(0.01f));
            Assert.That(ca.contrast.value, Is.EqualTo(24f).Within(0.01f));
            Assert.That(ca.postExposure.value, Is.EqualTo(Mathf.Log(c.Exposure, 2f) + AtmosphereController.GradeExposureBias(0f)).Within(1e-3f));
            Assert.That(AtmosphereController.GradeExposureBias(0f), Is.EqualTo(0.1f).Within(1e-4f), "ngày: bù +0,1 EV");
            Assert.That(AtmosphereController.GradeExposureBias(1f), Is.EqualTo(0.35f).Within(1e-4f), "đêm: thêm +0,25 EV (đêm vẫn tối)");
            Assert.That(p.TryGet(out Tonemapping tm), Is.True);
            Assert.That(tm.mode.value, Is.EqualTo(TonemappingMode.Neutral));
            Assert.That(p.TryGet(out ColorLookup cl), Is.True);
            Assert.That(cl.contribution.value, Is.EqualTo(0f).Within(1e-3f), "LUT AgX giữ lại để quay về nhanh, nhưng tắt");
            Assert.That(cl.ValidateLUT(), Is.True, "LUT AgX phải hợp lệ với URP ColorLookup");
            Assert.That(p.TryGet(out Vignette vig), Is.True);
            Assert.That(vig.intensity.value, Is.EqualTo(AtmosphereController.VignetteIntensity).Within(1e-3f));
        }

        [Test]
        public void Controller_RainFollowsLevels()
        {
            AtmosphereController c = MakeController(out _, out _, out _, out AtmosphereWeather fx);
            c.Snap(0.5, "rain", "temperate");
            Assert.That(fx.IsBuilt, Is.True);
            Assert.That(fx.Rain.emission.rateOverTime.constant, Is.GreaterThan(0f), "mưa đang rơi");
            Assert.That(fx.Dust.emission.rateOverTime.constant, Is.EqualTo(0f), "không bụi ngoài sa mạc");

            c.Snap(0.5, "sunny", "temperate");
            Assert.That(fx.Rain.emission.rateOverTime.constant, Is.EqualTo(0f), "trời quang thì tắt mưa");
        }

        [Test]
        public void Weather_BuildsFixedPoolAndDisposes()
        {
            var go = Track(new GameObject("Fx"));
            AtmosphereWeather fx = go.AddComponent<AtmosphereWeather>();
            fx.EnsureBuilt();
            fx.EnsureBuilt();
            Assert.That(go.transform.childCount, Is.EqualTo(2), "đúng 2 hệ hạt, không nhân đôi khi gọi lại");
            Assert.That(fx.Rain.main.maxParticles, Is.EqualTo(fx.RainMax));
            fx.SetLevels(new WeatherLevels { Rain = 1f, Storm = 1f }, new Vector2(3f, 1f), Vector3.zero);
            Assert.That(fx.Rain.emission.rateOverTime.constant, Is.GreaterThan(0f));
            fx.Dispose();
            Assert.That(go.transform.childCount, Is.EqualTo(0));
        }

        [Test]
        public void AmbientProbe_SeparatesSkyAndGround_AndDarkensAtNight()
        {
            AtmosphereSnapshot day = AtmosphereMath.Compute(0.45, "sunny", "temperate");
            AtmosphereSnapshot night = AtmosphereMath.Compute(0.92, "sunny", "temperate");

            SphericalHarmonicsL2 daySh = AtmosphereProbe.BuildAmbientProbe(in day, AtmosphereMath.AmbientGain);
            SphericalHarmonicsL2 nightSh = AtmosphereProbe.BuildAmbientProbe(in night, AtmosphereMath.AmbientGain);

            var dirs = new[] { Vector3.up, Vector3.down };
            var dayCols = new Color[2];
            var nightCols = new Color[2];
            daySh.Evaluate(dirs, dayCols);
            nightSh.Evaluate(dirs, nightCols);

            // Ban ngày: trời trên xanh/xám lạnh hơn mặt đất vàng cát (b > r ở trên, r > b ở dưới).
            Assert.That(dayCols[0].b, Is.GreaterThan(dayCols[0].r * 0.9f));
            Assert.That(dayCols[1].r, Is.GreaterThan(dayCols[1].b));
            Assert.That(dayCols[0].grayscale, Is.GreaterThan(nightCols[0].grayscale), "ngày sáng hơn đêm");
        }

        [Test]
        public void ProbeUpdateGate_ThrottlesFrequentUpdates_AndHandlesClockWrap()
        {
            var gate = new ProbeUpdateGate();
            var sunny = new WeatherLevels { Cloud = 0.15f };
            var cloudy = new WeatherLevels { Cloud = 0.6f };

            Assert.IsTrue(gate.ShouldUpdate(0f, 0.4, in sunny, 2f, 0.01, 0.05f), "lần đầu luôn cập nhật");
            Assert.IsFalse(gate.ShouldUpdate(1.0f, 0.5, in cloudy, 2f, 0.01, 0.05f), "chưa đủ chu kỳ tối thiểu");
            Assert.IsFalse(gate.ShouldUpdate(2.5f, 0.402, in sunny, 2f, 0.01, 0.05f), "đổi quá nhỏ, bỏ qua");
            Assert.IsTrue(gate.ShouldUpdate(2.5f, 0.402, in cloudy, 2f, 0.01, 0.05f), "mây đổi mạnh -> cập nhật");
            Assert.IsTrue(gate.ShouldUpdate(5.0f, 0.995, in cloudy, 2f, 0.01, 0.05f), "giờ nhảy sang tối -> cập nhật");
            Assert.IsFalse(gate.ShouldUpdate(7.5f, 0.001, in cloudy, 2f, 0.01, 0.05f), "vòng qua 1.0 -> 0.001 (delta 0.006 < 0.01) phải bỏ qua");
            Assert.IsTrue(gate.ShouldUpdate(7.6f, 0.001, in cloudy, 2f, 0.01, 0.05f, force: true), "force luôn cập nhật");
        }

        [Test]
        public void AgxLut_AssetValidForColorLookup_AndSoftensBrightSand()
        {
            var lut = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Textures/Sky/AgxColorLut.asset");
            Assert.NotNull(lut, "AgxColorLut.asset phải tồn tại");
            Assert.AreEqual(AgxLutMath.LutSize * AgxLutMath.LutSize, lut.width);
            Assert.AreEqual(AgxLutMath.LutSize, lut.height);

            // Kiểm tra nghịch đảo NeutralTonemap trên toàn miền [0, NeutralMaxInput].
            foreach (float x in new[] { 0f, 0.05f, 0.18f, 0.8f, 2.2f, 3.8f })
            {
                float y = AgxLutMath.NeutralTonemapScalar(x);
                float back = AgxLutMath.InverseNeutralTonemapScalar(y);
                Assert.That(back, Is.EqualTo(x).Within(1e-4f), "roundtrip Neutral x=" + x);
            }

            // Cát nắng gắt không cháy bệt trắng/vàng gắt, vẫn giữ thứ tự R > G > B và < 1.0.
            Vector3 sandAgx = AgxLutMath.EvaluateAgx(new Vector3(3.0f, 2.5f, 1.5f));
            Assert.That(sandAgx.x, Is.LessThan(0.98f));
            Assert.That(sandAgx.x, Is.GreaterThan(sandAgx.y));
            Assert.That(sandAgx.y, Is.GreaterThan(sandAgx.z));

            // Trung tính giữ cân bằng R ≈ G ≈ B.
            Vector3 greyAgx = AgxLutMath.EvaluateAgx(new Vector3(0.5f, 0.5f, 0.5f));
            Assert.That(greyAgx.x, Is.EqualTo(greyAgx.y).Within(1e-3f));
            Assert.That(greyAgx.y, Is.EqualTo(greyAgx.z).Within(1e-3f));
        }

        [Test]
        public void RpAssets_HaveConfiguredShadowsAndCascades()
        {
            var pc = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>("Assets/Settings/PC_RPAsset.asset");
            var med = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>("Assets/Settings/Medium_RPAsset.asset");
            Assert.NotNull(pc);
            Assert.NotNull(med);

            Assert.That(pc.shadowCascadeCount, Is.EqualTo(4));
            Assert.That(pc.shadowDistance, Is.GreaterThanOrEqualTo(100f));
            Assert.That(pc.supportsSoftShadows, Is.True);

            Assert.That(med.shadowCascadeCount, Is.EqualTo(3));
            Assert.That(med.shadowDistance, Is.GreaterThanOrEqualTo(80f));
        }
    }
}
