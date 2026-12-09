using NUnit.Framework;
using TenTides.GrassView;
using UnityEngine;

namespace TenTides.Tests.EditMode.Grass
{
    public sealed class GrassLayoutTests
    {
        [Test]
        public void InstanceCount_IsBoundedAndMatchesGrid()
        {
            Assert.LessOrEqual(GrassLayout.TotalInstances, GrassLayout.MaxInstances, "tổng số lá không vượt trần");
            Assert.AreEqual(GrassLayout.Near.Grid * GrassLayout.Near.Grid, GrassLayout.Near.Count);
            Assert.AreEqual(GrassLayout.Far.Grid * GrassLayout.Far.Grid, GrassLayout.Far.Count);
            Assert.Greater(GrassLayout.Near.Count, GrassLayout.Far.Count / 4, "vòng gần vẫn dày hơn hẳn");
        }

        [Test]
        public void Density_FallsWithDistance()
        {
            float near = GrassLayout.EffectiveDensity(2f);
            float mid = GrassLayout.EffectiveDensity(30f);
            float far = GrassLayout.EffectiveDensity(54f);
            float gone = GrassLayout.EffectiveDensity(60f);
            Assert.Greater(near, mid, "gần dày hơn xa");
            Assert.Greater(mid, far, "càng xa càng thưa");
            Assert.Greater(far, gone);
            Assert.AreEqual(0f, gone, 1e-4f, "ngoài bán kính phủ không vẽ");
        }

        [Test]
        public void RingFade_NearIsFullInside_AndFadesToZeroAtEdge()
        {
            Assert.AreEqual(1f, GrassLayout.Near.Fade(0f), 1e-5f);
            Assert.AreEqual(1f, GrassLayout.Near.Fade(17f), 1e-5f);
            Assert.AreEqual(0f, GrassLayout.Near.Fade(23f), 1e-5f);
            Assert.AreEqual(0f, GrassLayout.Far.Fade(5f), 1e-5f, "vòng xa không chồng lên vùng gần");
            Assert.AreEqual(1f, GrassLayout.Far.Fade(35f), 1e-5f);
            Assert.AreEqual(0f, GrassLayout.Far.Fade(57f), 1e-5f);
        }

        [Test]
        public void Smooth_ClampsAndHandlesStepEdges()
        {
            Assert.AreEqual(0f, GrassLayout.Smooth(0f, 1f, -1f), 1e-6f);
            Assert.AreEqual(0.5f, GrassLayout.Smooth(0f, 1f, 0.5f), 1e-6f);
            Assert.AreEqual(1f, GrassLayout.Smooth(0f, 1f, 2f), 1e-6f);
            Assert.AreEqual(1f, GrassLayout.Smooth(3f, 3f, 3f), "bước nhảy không chia cho 0");
        }

        [Test]
        public void Palette_DryIsLighterThanLush_AndUnknownBiomeFallsBack()
        {
            GrassLayout.PaletteFor("desert", out Color lush, out Color dry);
            Assert.Greater(dry.grayscale, lush.grayscale, "cỏ khô sáng hơn cỏ xanh");
            GrassLayout.PaletteFor("hành tinh lạ", out Color l2, out Color d2);
            GrassLayout.PaletteFor(null, out Color l3, out Color d3);
            Assert.AreEqual(l3, l2);
            Assert.AreEqual(d3, d2);
        }

        [Test]
        public void BiomeDefaults_SnowSparserThanTemperate()
        {
            Assert.Less(GrassLayout.DefaultDensityFor("snow"), GrassLayout.DefaultDensityFor("temperate"));
            Assert.Greater(GrassLayout.DrynessFor("desert"), GrassLayout.DrynessFor("temperate"));
        }

        [Test]
        public void LayerMeanColor_CoversKnownTerrainLayersAndFallsBack()
        {
            Color sand = GrassLayout.LayerMeanColor("terrain_sand");
            Color meadow = GrassLayout.LayerMeanColor("terrain_meadow");
            Color unknown = GrassLayout.LayerMeanColor("nonexistent");
            Assert.Greater(sand.r, 0.3f);
            Assert.Greater(meadow.g, 0.3f);
            Assert.Greater(unknown.grayscale, 0.2f);
        }
    }
}
