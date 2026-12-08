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
            Assert.That(RenderSettings.fogColor.r, Is.EqualTo(s.FogColor.r).Within(Tol));
            Assert.That(RenderSettings.fogColor.b, Is.EqualTo(s.FogColor.b).Within(Tol));
            Assert.That(RenderSettings.ambientMode, Is.EqualTo(AmbientMode.Trilight));
            Assert.That(cam.farClipPlane, Is.EqualTo(AtmosphereMath.FarForFog(s.FogFar)).Within(0.01f));
            Assert.That(RenderSettings.skybox, Is.Not.Null, "vòm trời được dựng");
            Assert.That(RenderSettings.skybox.GetColor("_SkyTint").b, Is.EqualTo(s.Top.b).Within(Tol), "đỉnh trời ăn theo giờ");
            Assert.That(RenderSettings.skybox.GetColor("_GroundColor").r, Is.EqualTo(s.Horizon.r).Within(Tol), "chân trời ăn theo sương");

            // Mặt trời: x web bị đổi dấu, đèn đi theo −(hướng tới đèn).
            Vector3 toLight = new Vector3(-s.LightDir.x, s.LightDir.y, s.LightDir.z).normalized;
            Vector3 forward = sun.transform.forward;
            Assert.That(Vector3.Dot(forward, -toLight), Is.EqualTo(1f).Within(1e-3f), "hướng đèn");
            Assert.That(sun.intensity, Is.EqualTo(s.SunIntensity * AtmosphereController.SunGain).Within(Tol));
            Assert.That(sun.color.r, Is.EqualTo(s.SunColor.r).Within(Tol));
        }

        [Test]
        public void Controller_AppliesVolumeGradeAndExposure()
        {
            AtmosphereController c = MakeController(out _, out _, out Volume volume, out _);
            c.Snap(0.5, "sunny", "temperate");
            VolumeProfile p = volume.profile;
            Assert.That(p, Is.Not.Null, "Volume có profile war-drab");
            Assert.That(p.TryGet(out ColorAdjustments ca), Is.True);
            Assert.That(ca.saturation.value, Is.EqualTo(-10f).Within(0.01f));
            Assert.That(ca.postExposure.value, Is.EqualTo(Mathf.Log(c.Exposure, 2f)).Within(1e-3f));
            Assert.That(p.TryGet(out Tonemapping tm), Is.True);
            Assert.That(tm.mode.value, Is.EqualTo(TonemappingMode.Neutral));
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
    }
}
