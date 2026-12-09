using System.Collections.Generic;
using NUnit.Framework;
using TenTides.AtmosphereView;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace TenTides.Tests.Atmosphere
{
    public sealed class WeatherAndLightningTests
    {
        private readonly List<Object> _created = new List<Object>();
        private Material _origSky;
        private AmbientMode _origAmbientMode;
        private SphericalHarmonicsL2 _origProbe;
        private bool _origFog;
        private FogMode _origFogMode;
        private Color _origFogColor;
        private float _origFogNear, _origFogFar;
        private DefaultReflectionMode _origRefMode;
        private Texture _origRefTex;

        [SetUp]
        public void SetUp()
        {
            _origSky = RenderSettings.skybox;
            _origAmbientMode = RenderSettings.ambientMode;
            _origProbe = RenderSettings.ambientProbe;
            _origFog = RenderSettings.fog;
            _origFogMode = RenderSettings.fogMode;
            _origFogColor = RenderSettings.fogColor;
            _origFogNear = RenderSettings.fogStartDistance;
            _origFogFar = RenderSettings.fogEndDistance;
            _origRefMode = RenderSettings.defaultReflectionMode;
            _origRefTex = RenderSettings.customReflectionTexture;
        }

        [TearDown]
        public void TearDown()
        {
            Shader.SetGlobalFloat("_SnowCover", 0f);
            RenderSettings.skybox = _origSky;
            RenderSettings.ambientMode = _origAmbientMode;
            RenderSettings.ambientProbe = _origProbe;
            RenderSettings.fog = _origFog;
            RenderSettings.fogMode = _origFogMode;
            RenderSettings.fogColor = _origFogColor;
            RenderSettings.fogStartDistance = _origFogNear;
            RenderSettings.fogEndDistance = _origFogFar;
            RenderSettings.defaultReflectionMode = _origRefMode;
            RenderSettings.customReflectionTexture = _origRefTex;

            for (int i = _created.Count - 1; i >= 0; i--)
            {
                if (_created[i] != null) Object.DestroyImmediate(_created[i]);
            }
            _created.Clear();
        }

        private T Track<T>(T obj) where T : Object
        {
            _created.Add(obj);
            return obj;
        }

        [Test]
        public void LightningMath_BuildBolt_DeterministicAndReachesGroundWithBranches()
        {
            List<BoltSegment> a = LightningMath.BuildBolt(42);
            List<BoltSegment> b = LightningMath.BuildBolt(42);
            List<BoltSegment> c = LightningMath.BuildBolt(99);

            Assert.Greater(a.Count, 5);
            Assert.AreEqual(a.Count, b.Count, "cùng hạt giống phải ra cùng tia");
            for (int i = 0; i < a.Count; i++)
            {
                Assert.AreEqual(a[i].A, b[i].A);
                Assert.AreEqual(a[i].B, b[i].B);
                Assert.AreEqual(a[i].Glow, b[i].Glow);
            }
            Assert.AreNotEqual(a[0].B, c[0].B);

            Assert.AreEqual(LightningMath.BoltTop, a[0].A.y, 1e-4f);
            bool touchedGround = false;
            bool hasBranch = false;
            foreach (BoltSegment s in a)
            {
                if (s.B.y <= 1e-4f && s.Glow >= 0.99f) touchedGround = true;
                if (s.Glow < 0.99f) hasBranch = true;
            }
            Assert.IsTrue(touchedGround, "thân tia sét phải chạm y = 0");
            Assert.IsTrue(hasBranch || LightningMath.BuildBolt(7).Exists(s => s.Glow < 0.99f), "tia sét phải rẽ nhánh");
        }

        [Test]
        public void LightningMath_BuildBoltMesh_BuildsCrossedQuadsAndReusesLists()
        {
            List<BoltSegment> segs = LightningMath.BuildBolt(7);
            var verts = new List<Vector3>();
            var colors = new List<Color>();
            var tris = new List<int>();

            LightningMath.BuildBoltMesh(segs, 0.7f, verts, colors, tris);
            Assert.AreEqual(segs.Count * 8, verts.Count, "mỗi đoạn 2 tấm chữ thập = 8 đỉnh");
            Assert.AreEqual(verts.Count, colors.Count);
            Assert.AreEqual(segs.Count * 12, tris.Count, "mỗi đoạn 4 tam giác = 12 chỉ số");
        }

        [Test]
        public void LightningMath_StrikePointAndFlickerAndThunderDelay()
        {
            Vector2 focus = new Vector2(10f, -20f);
            Vector2 nearPt = LightningMath.StrikePoint(focus, 0f, 0.5f, true, out float nearDist);
            Assert.That(nearDist, Is.InRange(LightningMath.NearMin, LightningMath.NearMax));
            Assert.AreEqual(10f + nearDist, nearPt.x, 1e-3f);

            LightningMath.StrikePoint(focus, Mathf.PI * 0.5f, 0.5f, false, out float farDist);
            Assert.That(farDist, Is.InRange(LightningMath.FarMin, LightningMath.FarMax));

            Assert.AreEqual(1f, AtmosphereMath.LightningFlicker(0.02f), 1e-4f);
            Assert.AreEqual(0.25f, AtmosphereMath.LightningFlicker(0.10f), 1e-4f);
            Assert.AreEqual(0.8f, AtmosphereMath.LightningFlicker(0.20f), 1e-4f);
            Assert.AreEqual(0f, AtmosphereMath.LightningFlicker(0.50f), 1e-4f);

            Assert.AreEqual(1f, AtmosphereMath.ThunderDelay(343f), 1e-4f);
            Assert.AreEqual(0f, AtmosphereMath.ThunderDelay(-5f), 1e-4f);
        }

        [Test]
        public void SnowCoverStep_AccumulatesInSnowAndMeltsSlower()
        {
            float c = 0f;
            for (int i = 0; i < 20; i++) c = AtmosphereMath.SnowCoverStep(c, 1f, 0.5f);
            Assert.Greater(c, 0.5f, "tuyết phủ dần khi snowLevel > 0,5");

            float afterOneMelt = AtmosphereMath.SnowCoverStep(c, 0f, 0.5f);
            float afterOneGrow = AtmosphereMath.SnowCoverStep(1f - c, 1f, 0.5f) - (1f - c);
            Assert.Less(c - afterOneMelt, afterOneGrow + 1e-4f, "tuyết tan chậm hơn lúc rơi phủ");
            Assert.AreEqual(1f, AtmosphereMath.SnowCoverStep(1f, 1f, 10f), 1e-5f);
            Assert.AreEqual(0f, AtmosphereMath.SnowCoverStep(0f, 0f, 10f), 1e-5f);
        }

        [Test]
        public void Weather_SnowAndLightningBuildAndDisposeCleanly()
        {
            var go = Track(new GameObject("WeatherTest"));
            AtmosphereWeather wx = go.AddComponent<AtmosphereWeather>();
            wx.EnsureBuilt();
            wx.SetLevels(new WeatherLevels { Snow = 1f }, new Vector2(1.5f, 0.5f), new Vector3(10f, 2f, -5f), Vector3.forward);

            Assert.IsTrue(wx.IsSnowBuilt);
            Assert.IsNotNull(wx.Snow);
            Assert.Greater(wx.Snow.emission.rateOverTime.constant, 0f);
            Assert.IsNotNull(wx.Breath);
            Assert.Greater(wx.Breath.emission.rateOverTime.constant, 0f);

            wx.EnsureLightningBuilt();
            Assert.IsTrue(wx.IsBoltBuilt);
            wx.ShowBolt(new Vector3(50f, 0f, 30f), 45f, 2);
            Assert.IsTrue(wx.LightningBoltRenderer.enabled);
            wx.SetBoltVisual(false, 0f, 0f);
            Assert.IsFalse(wx.LightningBoltRenderer.enabled);

            wx.Dispose();
            Assert.AreEqual(0, go.transform.childCount);
        }

        [Test]
        public void Controller_TriggerLightning_FlashesSkyAndFiresThunderEvent()
        {
            var root = Track(new GameObject("AtmoCtrlTest"));
            root.SetActive(false);
            Light sun = Track(root.AddComponent<Light>());
            sun.type = LightType.Directional;
            var camGo = Track(new GameObject("Cam"));
            camGo.transform.SetParent(root.transform, false);
            Camera cam = camGo.AddComponent<Camera>();
            var volGo = Track(new GameObject("Vol"));
            volGo.transform.SetParent(root.transform, false);
            Volume vol = volGo.AddComponent<Volume>();
            var fxGo = Track(new GameObject("Fx"));
            fxGo.transform.SetParent(root.transform, false);
            AtmosphereWeather fx = fxGo.AddComponent<AtmosphereWeather>();

            AtmosphereController ctrl = root.AddComponent<AtmosphereController>();
            var so = new SerializedObject(ctrl);
            so.FindProperty("sun").objectReferenceValue = sun;
            so.FindProperty("viewCamera").objectReferenceValue = cam;
            so.FindProperty("grade").objectReferenceValue = vol;
            so.FindProperty("gradeProfile").objectReferenceValue = AssetDatabase.LoadAssetAtPath<VolumeProfile>("Assets/Settings/Atmosphere/AtmosphereGrade.asset");
            so.FindProperty("skyShader").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Shaders/Sky/TenTidesSky.shader");
            so.FindProperty("lightningShader").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Shaders/Sky/TenTidesLightning.shader");
            so.FindProperty("weather").objectReferenceValue = fx;
            so.ApplyModifiedProperties();
            root.SetActive(true);

            ctrl.Snap(0.5, "storm", "temperate");
            int fired = 0;
            float lastDist = 0f;
            ctrl.OnLightningStrike += (_, d, __) => { fired++; lastDist = d; };
            ctrl.TriggerLightning(near: true, angleRad: 0f, distanceUnit: 0.5f, seedVariant: 1);

            Assert.AreEqual(1, fired);
            Assert.That(lastDist, Is.InRange(LightningMath.NearMin, LightningMath.NearMax));
            Assert.Greater(ctrl.LightningFlash, 0.5f);
            Assert.Greater(ctrl.SkyMaterial.GetFloat("_Flash"), 0.5f);
            Assert.IsTrue(fx.LightningBoltRenderer.enabled);

            ctrl.Snap(0.5, "snow", "temperate");
            Assert.AreEqual(1f, ctrl.SnowCover, 1e-4f);
            Assert.AreEqual(1f, Shader.GetGlobalFloat("_SnowCover"), 1e-4f);
        }

        [Test]
        public void AmbientProbe_NightHasNonZeroFillOnShadowedWalls()
        {
            AtmosphereSnapshot night = AtmosphereMath.Compute(0.92, "sunny", "temperate");
            SphericalHarmonicsL2 sh = AtmosphereProbe.BuildAmbientProbe(in night, AtmosphereMath.AmbientGain);

            var cols = new Color[4];
            sh.Evaluate(new[] { Vector3.left, Vector3.right, Vector3.forward, Vector3.back }, cols);
            foreach (Color c in cols)
            {
                Assert.Greater(c.r, 0.03f, "tường gỗ khuất trăng ban đêm phải còn đủ đỏ để không đen kịt");
                Assert.Greater(c.g, 0.04f);
            }
        }
    }
}
