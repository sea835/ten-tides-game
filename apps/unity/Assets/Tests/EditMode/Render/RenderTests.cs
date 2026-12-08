using System.Linq;
using NUnit.Framework;
using TenTides.Settings;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace TenTides.Tests.EditMode.Render
{
    public class RenderTests
    {
        private const string PrefsKey = "tentides.settings.editmode_render_test";

        [Test]
        public void GameSettings_RenderScaleAndStp_SurviveSaveAndLoad()
        {
            GameSettingsData before = GameSettings.Current;
            try
            {
                GameSettingsData data = GameSettingsData.CreateDefault();
                data.renderScale = 0.75f;
                data.stpUpscaling = true;
                GameSettings.SaveToPrefs(PrefsKey, data, true, false);

                GameSettingsData loaded = GameSettings.LoadFromPrefs(PrefsKey, false, false);
                Assert.AreEqual(0.75f, loaded.renderScale, 1e-5f);
                Assert.IsTrue(loaded.stpUpscaling);
            }
            finally
            {
                PlayerPrefs.DeleteKey(PrefsKey);
                GameSettings.Set(before, false, false);
            }
        }

        [Test]
        public void GameSettings_RenderScale_ClampsToZeroOrRange()
        {
            var d = GameSettingsData.CreateDefault();
            d.renderScale = 0.2f;
            Assert.AreEqual(GameSettings.MinRenderScale, d.Clamped().renderScale, 1e-5f);

            d.renderScale = -1f;
            Assert.AreEqual(0f, d.Clamped().renderScale, 1e-5f, "0 or negative means: keep the quality level's asset value");

            d.renderScale = float.NaN;
            Assert.AreEqual(GameSettings.MaxRenderScale, d.Clamped().renderScale, 1e-5f);
            Assert.IsFalse(GameSettingsData.CreateDefault().stpUpscaling, "STP is off by default");
        }

        [Test]
        public void QualityLevels_HaveExpectedRendererFeatures()
        {
            // Low = Mobile (không SSAO), Medium và High có SSAO; mọi mức có Decal.
            string[] low = GraphicsRuntime.RendererFeatureNames(0);
            string[] medium = GraphicsRuntime.RendererFeatureNames(1);
            string[] high = GraphicsRuntime.RendererFeatureNames(2);

            CollectionAssert.Contains(low, "DecalRendererFeature");
            CollectionAssert.Contains(medium, "DecalRendererFeature");
            CollectionAssert.Contains(high, "DecalRendererFeature");
            Assert.IsFalse(low.Contains("ScreenSpaceAmbientOcclusion"));
            CollectionAssert.Contains(medium, "ScreenSpaceAmbientOcclusion");
            CollectionAssert.Contains(high, "ScreenSpaceAmbientOcclusion");
        }

        [Test]
        public void QualityLevels_MipmapStreaming_OnForMediumAndHighOnly()
        {
            var qs = AssetDatabase.LoadMainAssetAtPath("ProjectSettings/QualitySettings.asset");
            Assert.NotNull(qs, "QualitySettings asset must be readable");
            var so = new SerializedObject(qs);
            var levels = so.FindProperty("m_QualitySettings");
            Assert.AreEqual(3, levels.arraySize);

            Assert.IsFalse(levels.GetArrayElementAtIndex(0).FindPropertyRelative("streamingMipmapsActive").boolValue);
            Assert.IsTrue(levels.GetArrayElementAtIndex(1).FindPropertyRelative("streamingMipmapsActive").boolValue);
            Assert.IsTrue(levels.GetArrayElementAtIndex(2).FindPropertyRelative("streamingMipmapsActive").boolValue);
        }

        [Test]
        public void DecalPool_CapsActiveDecals_AndReusesProjectors()
        {
            var go = new GameObject("DecalPoolTest");
            try
            {
                var pool = go.AddComponent<DecalPool>();
                Assert.IsFalse(pool.Spawn(DecalKind.Blood, Vector3.zero, Vector3.up, 0.2f), "spawn before prewarm must be refused");

                if (Shader.Find("Shader Graphs/Decal") == null)
                {
                    Assert.Ignore("URP Decal shader not available");
                }

                pool.Prewarm(null);
                int pooled = pool.PooledObjectCount;
                Assert.AreEqual(DecalPool.MaxDecals, pooled);

                for (int i = 0; i < 1000; i++)
                {
                    var kind = (DecalKind)(i % DecalPool.KindCount);
                    Assert.IsTrue(pool.Spawn(kind, new Vector3(i * 0.1f, 0f, 5f), Vector3.back, 0.2f));
                    Assert.LessOrEqual(pool.ActiveCount, DecalPool.MaxDecals);
                }

                Assert.AreEqual(pooled, pool.PooledObjectCount, "no objects may be created while spawning");
                Assert.AreEqual(DecalPool.MaxDecals, pool.ActiveCount);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void DecalPool_ProjectionBoxStraddlesHitSurface()
        {
            var go = new GameObject("DecalBoxTest");
            try
            {
                var pool = go.AddComponent<DecalPool>();
                if (Shader.Find("Shader Graphs/Decal") == null)
                {
                    Assert.Ignore("URP Decal shader not available");
                }
                pool.Prewarm(null);
                var hit = new Vector3(2f, 1.5f, 5f);
                Assert.IsTrue(pool.Spawn(DecalKind.Blood, hit, Vector3.back, 0.3f));

                UnityEngine.Rendering.Universal.DecalProjector p = go.GetComponentsInChildren<UnityEngine.Rendering.Universal.DecalProjector>(false)[0];
                Vector3 local = p.transform.InverseTransformPoint(hit) - p.pivot;
                Assert.Less(Mathf.Abs(local.z), p.size.z * 0.5f, "điểm va phải nằm trong chiều sâu hộp chiếu");
                Assert.Less(Mathf.Abs(local.x), 0.01f);
                Assert.Less(Mathf.Abs(local.y), 0.01f);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void DecalLibrary_ReturnsAssignedMaterialPerKind()
        {
            var lib = ScriptableObject.CreateInstance<DecalLibrary>();
            var blood = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard")) { name = "TestBlood" };
            try
            {
                var so = new SerializedObject(lib);
                so.FindProperty("blood").objectReferenceValue = blood;
                so.ApplyModifiedPropertiesWithoutUndo();

                Assert.AreSame(blood, lib.Get(DecalKind.Blood));
                Assert.IsNull(lib.Get(DecalKind.Scorch));
            }
            finally
            {
                Object.DestroyImmediate(blood);
                Object.DestroyImmediate(lib);
            }
        }


        [Test]
        public void DecalLibrary_Materials_HaveBaseMapTexture()
        {
            var lib = AssetDatabase.LoadAssetAtPath<DecalLibrary>("Assets/Settings/DecalLibrary.asset");
            Assert.NotNull(lib, "DecalLibrary asset must exist");
            for (int k = 0; k < DecalPool.KindCount; k++)
            {
                Material mat = lib.Get((DecalKind)k);
                Assert.NotNull(mat, "material missing for " + (DecalKind)k);
                // Shader Graphs/Decal đọc texture ở "Base_Map"; thiếu texture thì decal trong suốt, không hiện gì.
                Assert.NotNull(mat.GetTexture("Base_Map"), "Base_Map unset for " + mat.name);
            }
        }

        [Test]
        public void Renderers_DecalLayersOn_AndSsaoActiveOnMedium()
        {
            foreach (string name in new[] { "PC_Renderer", "Medium_Renderer", "Mobile_Renderer" })
            {
                var rd = AssetDatabase.LoadAssetAtPath<UniversalRendererData>("Assets/Settings/" + name + ".asset");
                Assert.NotNull(rd, name);
                var decal = rd.rendererFeatures.OfType<DecalRendererFeature>().FirstOrDefault();
                Assert.NotNull(decal, name + " needs DecalRendererFeature");
                Assert.IsTrue(new SerializedObject(decal).FindProperty("m_Settings.decalLayers").boolValue, name + ": decal layers must be on");
            }

            var medium = AssetDatabase.LoadAssetAtPath<UniversalRendererData>("Assets/Settings/Medium_Renderer.asset");
            var ssao = medium.rendererFeatures.OfType<ScreenSpaceAmbientOcclusion>().FirstOrDefault();
            Assert.NotNull(ssao, "Medium needs SSAO");
            Assert.IsTrue(ssao.isActive, "Medium SSAO must be active");
        }
    }
}
