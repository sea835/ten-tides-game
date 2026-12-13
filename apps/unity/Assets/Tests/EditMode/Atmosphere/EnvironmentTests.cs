using System.Collections.Generic;
using NUnit.Framework;
using TenTides.AtmosphereView;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace TenTides.Tests.Atmosphere
{
    /// <summary>
    /// Môi trường B-VIS-2..5: gió theo thời tiết, độ ướt theo mưa, sương theo độ cao, vật liệu ướt/cây lắc, shader nước.
    /// </summary>
    public class EnvironmentTests
    {
        private readonly List<Object> _created = new List<Object>();
        private Vector4 _grassWind;
        private float _wet;

        [SetUp]
        public void SetUp()
        {
            _grassWind = Shader.GetGlobalVector("_GrassWind");
            _wet = Shader.GetGlobalFloat("_TT_Wetness");
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = _created.Count - 1; i >= 0; i--)
            {
                if (_created[i] != null) Object.DestroyImmediate(_created[i]);
            }
            _created.Clear();
            Shader.SetGlobalVector("_GrassWind", _grassWind);
            Shader.SetGlobalFloat("_TT_Wetness", _wet);
        }

        private T Track<T>(T o) where T : Object
        {
            _created.Add(o);
            return o;
        }

        private static WeatherLevels L(string weather) => AtmosphereMath.LevelsFor(weather, "temperate");

        /// <summary>Tốc độ tức thời trung bình trong 120 s (gồm cơn giật).</summary>
        private static float AverageSpeed(string weather)
        {
            WeatherLevels w = L(weather);
            float sum = 0f;
            int n = 0;
            for (float t = 0f; t < 120f; t += 0.25f, n++) sum += WindMath.Sample(in w, t).Speed;
            return sum / n;
        }

        // ------------------------------------------------------------------ gió

        [Test]
        public void Wind_StormIsMoreThanOneAndHalfTimesSunny()
        {
            float sunny = WindMath.MeanSpeed(L("sunny"));
            float storm = WindMath.MeanSpeed(L("storm"));
            Assert.That(storm, Is.GreaterThan(1.5f * sunny), "tốc độ trung bình");
            Assert.That(AverageSpeed("storm"), Is.GreaterThan(1.5f * AverageSpeed("sunny")), "tốc độ tức thời trung bình (có giật)");
            Assert.That(WindMath.GrassAmplitude(storm), Is.GreaterThan(1.5f * WindMath.GrassAmplitude(sunny)), "biên độ cỏ");
            Assert.That(WindMath.VegetationScale(storm), Is.GreaterThan(1.5f * WindMath.VegetationScale(sunny)), "biên độ cây");
            Assert.That(WindMath.Gustiness(L("storm")), Is.GreaterThan(WindMath.Gustiness(L("sunny"))), "bão giật hơn");
        }

        [Test]
        public void Wind_OrdersWeatherAndKeepsSunnyLookUnchanged()
        {
            float fog = WindMath.MeanSpeed(L("fog"));
            float sunny = WindMath.MeanSpeed(L("sunny"));
            float rain = WindMath.MeanSpeed(L("rain"));
            float storm = WindMath.MeanSpeed(L("storm"));
            Assert.That(fog, Is.LessThan(sunny), "sương thì lặng gió");
            Assert.That(sunny, Is.LessThan(rain));
            Assert.That(rain, Is.LessThan(storm));
            // Trời quang giữ biên độ cỏ cũ 0,22 và biên độ cây gốc (×1).
            Assert.That(WindMath.GrassAmplitude(sunny), Is.EqualTo(WindMath.GrassBaseAmplitude).Within(1e-4f));
            Assert.That(WindMath.VegetationScale(sunny), Is.EqualTo(1f).Within(1e-4f));
            Assert.That(WindMath.GrassAmplitude(1000f), Is.LessThanOrEqualTo(1.1f), "biên độ cỏ có trần");
        }

        [Test]
        public void Wind_DirectionIsUnitAndGustIsBounded()
        {
            WeatherLevels storm = L("storm");
            float g = WindMath.Gustiness(in storm);
            float min = float.MaxValue, max = float.MinValue;
            for (float t = 0f; t < 600f; t += 0.37f)
            {
                WindSample s = WindMath.Sample(in storm, t);
                Assert.That(s.Dir.magnitude, Is.EqualTo(1f).Within(1e-4f));
                min = Mathf.Min(min, s.Gust);
                max = Mathf.Max(max, s.Gust);
            }
            Assert.That(min, Is.GreaterThanOrEqualTo(1f));
            Assert.That(max, Is.LessThanOrEqualTo(1f + 1.5f * g + 1e-4f));
            Assert.That(max - min, Is.GreaterThan(0.3f), "bão phải có lúc giật lúc lặng");
            // Hướng gốc trùng hướng cỏ cũ (0,8; 0,5).
            Vector2 baseDir = new Vector2(Mathf.Cos(WindMath.BaseAngle), Mathf.Sin(WindMath.BaseAngle));
            Assert.That(Vector2.Dot(baseDir, new Vector2(0.8f, 0.5f).normalized), Is.EqualTo(1f).Within(1e-4f));
        }

        // ------------------------------------------------------------------ độ ướt

        [Test]
        public void Wetness_TargetFollowsRainIntensity()
        {
            float prev = -1f;
            foreach (float rain in new[] { 0f, 0.2f, 0.4f, 0.65f, 0.8f })
            {
                float t = WetnessMath.Target(new WeatherLevels { Rain = rain });
                Assert.That(t, Is.GreaterThan(prev), "mưa to hơn thì ướt hơn (rain=" + rain + ")");
                prev = t;
            }
            Assert.That(WetnessMath.Target(L("sunny")), Is.EqualTo(0f));
            Assert.That(WetnessMath.Target(L("cloudy")), Is.EqualTo(0f));
            Assert.That(WetnessMath.Target(L("rain")), Is.EqualTo(0.7475f).Within(1e-3f));
            Assert.That(WetnessMath.Target(L("storm")), Is.EqualTo(1f));
            Assert.That(WetnessMath.Target(L("fog")), Is.InRange(0.05f, 0.2f), "sương chỉ ẩm nhẹ");
            Assert.That(WetnessMath.Target(L("snow")), Is.EqualTo(0f), "tuyết phủ, không ướt");
        }

        [Test]
        public void Wetness_WetsFastAndDriesSlowly()
        {
            float wet = 0f;
            for (int i = 0; i < 250; i++) wet = WetnessMath.Step(wet, 1f, 0.1f);
            Assert.That(wet, Is.EqualTo(1f - Mathf.Exp(-1f)).Within(0.01f), "25 s mưa ≈ 63 %");

            float dry = 1f;
            for (int i = 0; i < 250; i++) dry = WetnessMath.Step(dry, 0f, 0.1f);
            Assert.That(dry, Is.GreaterThan(0.75f), "25 s sau khi tạnh vẫn còn ướt");
            Assert.That(WetnessMath.Step(0.5f, 0.6f, 1000f), Is.EqualTo(0.6f).Within(1e-4f), "không vượt đích");
            Assert.That(WetnessMath.Step(0.5f, 0.6f, -1f), Is.EqualTo(0.5f), "dt âm không đổi");
        }

        [Test]
        public void Wetness_DarkensAndGlossesSurfaces()
        {
            Assert.That(WetnessMath.Darkening(0f, 0.2f, 0f), Is.EqualTo(1f));
            Assert.That(WetnessMath.Smoothness(0f, 0.2f), Is.EqualTo(0.2f));
            float rough = WetnessMath.Darkening(1f, 0.1f, 0f);
            float smooth = WetnessMath.Darkening(1f, 0.7f, 0f);
            float metal = WetnessMath.Darkening(1f, 0.1f, 1f);
            Assert.That(rough, Is.LessThan(smooth), "mặt nhám (gạch, đất) tối hơn mặt nhẵn");
            Assert.That(metal, Is.GreaterThan(rough), "kim loại hầu như không tối");
            Assert.That(rough, Is.InRange(0.5f, 0.8f));
            Assert.That(WetnessMath.Smoothness(1f, 0.1f), Is.GreaterThan(0.4f), "ướt hẳn thì bóng"); // wave M: WetSmoothness 0,72 → 0,50 (đất ướt hết gương), ngưỡng 0,6 → 0,4
            Assert.That(WetnessMath.Smoothness(1f, 0.95f), Is.EqualTo(0.95f).Within(1e-4f), "vật liệu vốn bóng giữ nguyên");
        }

        // ------------------------------------------------------------------ sương theo độ cao

        [Test]
        public void Fog_ThickerInValleysAndWithDistance()
        {
            AtmosphereSnapshot s = AtmosphereMath.Compute(0.45, "sunny", "temperate");
            FogSettings f = AtmosphereFog.Build(in s, s.Weather, 0f);

            Vector3 cam = new Vector3(0f, f.BaseHeight, 0f);
            Assert.That(AtmosphereFog.Amount(in f, cam, cam + Vector3.forward * (f.NearOffset * 0.9f)), Is.EqualTo(0f), "cận cảnh trong");
            float atFar = AtmosphereFog.Amount(in f, cam, cam + Vector3.forward * s.FogFar);
            Assert.That(atFar, Is.EqualTo(1f - Mathf.Exp(-AtmosphereFog.OpticalDepthAtFogFar)).Within(0.01f), "≈ 93 % tại tầm sương web");
            Assert.That(AtmosphereFog.Amount(in f, cam, cam + Vector3.forward * 100f),
                Is.LessThan(AtmosphereFog.Amount(in f, cam, cam + Vector3.forward * 200f)), "xa hơn thì đục hơn");

            Vector3 hill = cam + Vector3.up * 25f;
            Assert.That(AtmosphereFog.Amount(in f, hill, hill + Vector3.forward * 150f),
                Is.LessThan(AtmosphereFog.Amount(in f, cam, cam + Vector3.forward * 150f)), "trên đồi trong hơn dưới thung lũng");
            Assert.That(AtmosphereFog.Amount(in f, cam, cam + new Vector3(0f, 150f, 150f)),
                Is.LessThan(AtmosphereFog.Amount(in f, cam, cam + Vector3.forward * 212f)), "nhìn lên trong hơn nhìn ngang cùng quãng");
        }

        [Test]
        public void Fog_WeatherAndFarPlane()
        {
            AtmosphereSnapshot sunny = AtmosphereMath.Compute(0.45, "sunny", "temperate");
            AtmosphereSnapshot fog = AtmosphereMath.Compute(0.45, "fog", "temperate");
            AtmosphereSnapshot storm = AtmosphereMath.Compute(0.45, "storm", "temperate");
            FogSettings fs = AtmosphereFog.Build(in sunny, sunny.Weather, 0f);
            FogSettings ff = AtmosphereFog.Build(in fog, fog.Weather, 0f);
            FogSettings fr = AtmosphereFog.Build(in storm, storm.Weather, 0f);
            Vector3 cam = new Vector3(0f, 3f, 0f);
            Vector3 p = cam + Vector3.forward * 60f;
            Assert.That(AtmosphereFog.Amount(in ff, cam, p), Is.GreaterThan(AtmosphereFog.Amount(in fs, cam, p)));
            Assert.That(AtmosphereFog.Amount(in fr, cam, p), Is.GreaterThan(AtmosphereFog.Amount(in fs, cam, p)));
            Assert.That(ff.GroundScale, Is.LessThan(fs.GroundScale), "sương dày bám thấp");
            Assert.That(fs.Aerial, Is.GreaterThan(0.5f), "trời trong có phối cảnh không khí");
            Assert.That(ff.Aerial, Is.EqualTo(0f).Within(1e-4f));
            Assert.That(fs.AerialColor.b, Is.GreaterThan(fs.AerialColor.r), "xa ngả xanh");

            foreach (AtmosphereSnapshot s in new[] { sunny, fog, storm, AtmosphereMath.Compute(0.9, "sunny", "temperate") })
            {
                float far = AtmosphereFog.CameraFar(s.FogNear, s.FogFar);
                Assert.That(far, Is.GreaterThanOrEqualTo(AtmosphereMath.FarForFog(s.FogFar)));
                Assert.That(far, Is.LessThanOrEqualTo(AtmosphereFog.MaxCameraFar));
                FogSettings f = AtmosphereFog.Build(in s, s.Weather, 0f);
                Vector3 c = new Vector3(0f, f.BaseHeight, 0f);
                Assert.That(AtmosphereFog.Amount(in f, c, c + Vector3.forward * far), Is.GreaterThan(0.97f), "mặt phẳng xa đã chìm trong sương");
            }
        }

        // ------------------------------------------------------------------ vật liệu ướt, cây lắc

        [Test]
        public void WetSurfaces_SwapsToCopiesAndRestores()
        {
            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            Assert.NotNull(lit);
            var original = Track(new Material(lit) { name = "TestBrick" });
            original.SetColor("_BaseColor", new Color(0.6f, 0.4f, 0.3f, 1f));
            original.SetFloat("_Smoothness", 0.1f);

            var root = Track(new GameObject("WetRoot"));
            var a = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            var b = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            a.transform.SetParent(root.transform);
            b.transform.SetParent(root.transform);
            a.GetComponent<Renderer>().sharedMaterial = original;
            b.GetComponent<Renderer>().sharedMaterial = original;

            var wet = new WetSurfaces();
            wet.BindRoot(root);
            Assert.That(wet.MaterialCount, Is.EqualTo(1), "một bản sao cho mọi renderer dùng chung vật liệu");
            Assert.That(wet.RendererCount, Is.EqualTo(2));
            Material copy = a.GetComponent<Renderer>().sharedMaterial;
            Assert.That(copy, Is.Not.SameAs(original));
            Assert.That(b.GetComponent<Renderer>().sharedMaterial, Is.SameAs(copy));

            wet.Apply(1f);
            Assert.That(copy.GetColor("_BaseColor").r, Is.LessThan(0.6f * 0.85f), "ướt thì tối");
            Assert.That(copy.GetFloat("_Smoothness"), Is.GreaterThan(0.4f), "ướt thì bóng"); // wave M: WetSmoothness 0,72 → 0,50
            Assert.That(original.GetColor("_BaseColor").r, Is.EqualTo(0.6f).Within(1e-4f), "vật liệu gốc không bị sửa");
            Assert.That(original.GetFloat("_Smoothness"), Is.EqualTo(0.1f).Within(1e-4f));

            wet.BindRoot(root);
            Assert.That(wet.MaterialCount, Is.EqualTo(1), "gắn lại không nhân bản sao");

            wet.Restore();
            Assert.That(a.GetComponent<Renderer>().sharedMaterial, Is.SameAs(original));
            Assert.That(b.GetComponent<Renderer>().sharedMaterial, Is.SameAs(original));
            Assert.That(copy == null, Is.True, "bản sao bị huỷ");
        }

        [Test]
        public void VegetationWind_ScalesRuntimeMaterialsAndRestores()
        {
            Shader veg = Shader.Find("TenTides/Vegetation/Instanced");
            Assert.NotNull(veg, "shader cây");
            var m = Track(new Material(veg));
            m.SetFloat("_WindStrength", 0.3f);
            var vw = new VegetationWind();
            vw.Add(m);
            vw.Apply(2f);
            Assert.That(m.GetFloat("_WindStrength"), Is.EqualTo(0.6f).Within(1e-4f));
            vw.Apply(2.001f);
            Assert.That(m.GetFloat("_WindStrength"), Is.EqualTo(0.6f).Within(1e-4f), "đổi quá nhỏ thì không ghi");
            vw.Restore();
            Assert.That(m.GetFloat("_WindStrength"), Is.EqualTo(0.3f).Within(1e-4f));
        }

        // ------------------------------------------------------------------ controller + shader

        private AtmosphereController MakeController()
        {
            var root = Track(new GameObject("EnvAtmo"));
            root.SetActive(false);
            var sun = root.AddComponent<Light>();
            sun.type = LightType.Directional;
            var camGo = Track(new GameObject("EnvCam"));
            camGo.transform.SetParent(root.transform, false);
            Camera cam = camGo.AddComponent<Camera>();
            var fxGo = Track(new GameObject("EnvFx"));
            fxGo.transform.SetParent(root.transform, false);
            AtmosphereWeather fx = fxGo.AddComponent<AtmosphereWeather>();
            var c = root.AddComponent<AtmosphereController>();
            var so = new SerializedObject(c);
            so.FindProperty("sun").objectReferenceValue = sun;
            so.FindProperty("viewCamera").objectReferenceValue = cam;
            so.FindProperty("skyShader").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Shaders/Sky/TenTidesSky.shader");
            so.FindProperty("weather").objectReferenceValue = fx;
            so.ApplyModifiedProperties();
            root.SetActive(true);
            return c;
        }

        [Test]
        public void Controller_PushesWindWetnessAndFogGlobals()
        {
            AtmosphereController c = MakeController();
            c.Snap(0.5, "sunny", "temperate");
            Assert.That(c.Wetness, Is.EqualTo(0f));
            Assert.That(Shader.GetGlobalFloat("_TT_Wetness"), Is.EqualTo(0f));
            float sunnyAmp = Shader.GetGlobalVector("_GrassWind").z;

            c.Snap(0.5, "storm", "temperate");
            Assert.That(c.Wetness, Is.EqualTo(1f), "bão: ướt hẳn ngay khi đặt thủ công");
            Assert.That(Shader.GetGlobalFloat("_TT_Wetness"), Is.EqualTo(1f));
            Assert.That(Shader.GetGlobalFloat("_TT_Rain"), Is.EqualTo(1f));
            Vector4 wind = Shader.GetGlobalVector("_GrassWind");
            Assert.That(wind.z, Is.GreaterThan(1.5f * sunnyAmp), "cỏ bão lắc mạnh hơn 1,5×");
            Assert.That(new Vector2(wind.x, wind.y).magnitude, Is.EqualTo(1f).Within(1e-3f));
            Assert.That(wind.w, Is.EqualTo(c.Wind.Gustiness).Within(1e-4f));

            Vector4 p0 = Shader.GetGlobalVector("_TT_FogParams0");
            Vector4 p1 = Shader.GetGlobalVector("_TT_FogParams1");
            Assert.That(p0.x, Is.EqualTo(c.Fog.Density).Within(1e-5f));
            Assert.That(p1.w, Is.EqualTo(c.HeightFogActive ? 1f : 0f));
            Assert.That(c.HeightFogActive, Is.True, "pass sương theo độ cao cắm được (shader có trong project)");
        }

        [Test]
        public void Shaders_ExistAndWaterMaterialUsesRiverShader()
        {
            Shader fog = Shader.Find("Hidden/TenTides/HeightFog");
            Shader river = Shader.Find("TenTides/Water/River");
            Assert.NotNull(fog);
            Assert.NotNull(river);
            Assert.That(fog.isSupported, Is.True);
            Assert.That(river.isSupported, Is.True);
            Assert.That(river.name, Is.EqualTo(TenTides.Map.MapLoader.RiverWaterShader));

            var water = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Water.mat");
            Assert.NotNull(water);
            Assert.That(water.shader, Is.SameAs(river), "Water.mat (gán trong cảnh) dùng shader nước sông");

            var fogMat = Resources.Load<Material>("TenTidesHeightFog");
            Assert.NotNull(fogMat, "vật liệu sương trong Resources để bản build có shader");
            Assert.That(fogMat.shader, Is.SameAs(fog));
        }

        [Test]
        public void HeightFogHook_LinearParamsMatchRenderSettings()
        {
            float s = RenderSettings.fogStartDistance, e = RenderSettings.fogEndDistance;
            try
            {
                RenderSettings.fogStartDistance = 20f;
                RenderSettings.fogEndDistance = 120f;
                Vector4 p = HeightFogHook.LinearFogParams();
                // Hệ số Linear của URP: saturate(z * c + w) = 1 ở start, 0 ở end.
                Assert.That(20f * p.z + p.w, Is.EqualTo(1f).Within(1e-4f));
                Assert.That(120f * p.z + p.w, Is.EqualTo(0f).Within(1e-4f));
            }
            finally
            {
                RenderSettings.fogStartDistance = s;
                RenderSettings.fogEndDistance = e;
            }
        }
    }
}
