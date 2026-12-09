using System.Collections.Generic;
using NUnit.Framework;
using TenTides.GrassView;
using UnityEngine;

namespace TenTides.Tests.EditMode.Grass
{
    public sealed class GrassBakeTests
    {
        private const int Res = 32;

        private static GrassBakeInput Flat(float height = 10f)
        {
            var h = new float[Res * Res];
            for (int i = 0; i < h.Length; i++) h[i] = height;
            return new GrassBakeInput
            {
                Res = Res,
                Origin = Vector2.zero,
                Size = new Vector2(Res, Res),
                Height = h,
                Grass = null,
                Path = null,
                Boxes = new List<Footprint>(),
                SeaLevel = 0f,
                DefaultDensity = 0.8f,
                Dryness = 0f,
            };
        }

        private static Footprint Square(float x0, float z0, float x1, float z1)
        {
            return new Footprint(new Vector2(x0, z0), new Vector2(x1, z0), new Vector2(x1, z1), new Vector2(x0, z1));
        }

        private static int Idx(int ix, int iz) => iz * Res + ix;

        [Test]
        public void Box_BlocksGrassInside_AndOpenGroundStaysGrassy()
        {
            GrassBakeInput input = Flat();
            input.Boxes = new List<Footprint> { Square(10f, 10f, 14f, 14f) };
            GrassMapData d = GrassBake.Compute(input);

            Assert.AreEqual(0, d.Mask[Idx(12, 12)].r, "trong khối (nhà, hộp) không mọc cỏ");
            Assert.AreEqual(0, d.Mask[Idx(11, 13)].r);
            Assert.Greater(d.Mask[Idx(2, 2)].r, 150, "đất trống vẫn có cỏ");
        }

        [Test]
        public void RotatedBox_UsesTrueOutlineNotBoundingBox()
        {
            GrassBakeInput input = Flat();
            // Hình thoi (xoay 45°) tâm (16, 16), bán kính 3: góc (13,16) (16,13) (19,16) (16,19).
            input.Boxes = new List<Footprint>
            {
                new Footprint(new Vector2(16, 13), new Vector2(19, 16), new Vector2(16, 19), new Vector2(13, 16)),
            };
            GrassMapData d = GrassBake.Compute(input);

            Assert.AreEqual(0, d.Mask[Idx(16, 16)].r, "tâm hình thoi");
            Assert.Greater(d.Mask[Idx(13, 13)].r, 0, "góc của hộp bao (ngoài hình thoi) vẫn có cỏ");
        }

        [Test]
        public void Water_NoGrassBelowSeaLevel()
        {
            GrassBakeInput input = Flat(0f);
            for (int iz = 0; iz < Res; iz++)
            {
                for (int ix = 0; ix < Res; ix++)
                {
                    input.Height[Idx(ix, iz)] = ix < 12 ? -1f : 3f;
                }
            }
            input.SeaLevel = 0f;
            GrassMapData d = GrassBake.Compute(input);

            Assert.AreEqual(0, d.Mask[Idx(4, 16)].r, "dưới mực nước");
            Assert.Greater(d.Mask[Idx(20, 16)].r, 150, "trên cạn");
        }

        [Test]
        public void SteepSlope_NoGrass_FlatKeepsGrass()
        {
            GrassBakeInput steep = Flat();
            for (int iz = 0; iz < Res; iz++)
            {
                for (int ix = 0; ix < Res; ix++) steep.Height[Idx(ix, iz)] = ix * 2f; // dốc 2 (≈ 63°)
            }
            GrassMapData s = GrassBake.Compute(steep);
            Assert.AreEqual(0, s.Mask[Idx(16, 16)].r, "dốc đứng không mọc cỏ");

            GrassMapData f = GrassBake.Compute(Flat());
            Assert.Greater(f.Mask[Idx(16, 16)].r, 150);
        }

        [Test]
        public void PathChannel_RemovesGrass()
        {
            GrassBakeInput input = Flat();
            input.Path = new float[Res * Res];
            input.Path[Idx(5, 5)] = 1f;
            GrassMapData d = GrassBake.Compute(input);
            Assert.AreEqual(0, d.Mask[Idx(5, 5)].r, "đường đi");
            Assert.Greater(d.Mask[Idx(6, 5)].r, 150);
        }

        [Test]
        public void GrassChannel_SetsDensityAndDryness()
        {
            GrassBakeInput input = Flat();
            input.Grass = new float[Res * Res];
            input.Grass[Idx(8, 8)] = 1f;   // vùng cỏ đậm
            input.Grass[Idx(24, 8)] = 0f;  // cát trống
            input.Dryness = 0.2f;
            GrassMapData d = GrassBake.Compute(input);

            Assert.Greater(d.Mask[Idx(8, 8)].r, 200, "kênh cỏ đầy thì mật độ cao");
            Assert.AreEqual(0, d.Mask[Idx(24, 8)].r, "kênh cỏ bằng 0 thì không có cỏ");
            Assert.Greater(d.Mask[Idx(24, 8)].g, d.Mask[Idx(8, 8)].g, "chỗ ít cỏ khô hơn");
        }

        [Test]
        public void Output_MatchesResolutionAndHeights()
        {
            GrassMapData d = GrassBake.Compute(Flat(7.5f));
            Assert.AreEqual(Res, d.Res);
            Assert.AreEqual(Res * Res, d.Mask.Length);
            Assert.AreEqual(Res * Res, d.Height.Length);
            Assert.AreEqual(7.5f, d.Height[Idx(3, 3)], 1e-6f);
        }

        [Test]
        public void InsideConvex_HandlesEdgesAndOutside()
        {
            Footprint sq = Square(0f, 0f, 2f, 2f);
            Assert.IsTrue(GrassBake.InsideConvex(new Vector2(1f, 1f), sq));
            Assert.IsFalse(GrassBake.InsideConvex(new Vector2(3f, 1f), sq));
            Assert.IsFalse(GrassBake.InsideConvex(new Vector2(-0.1f, 1f), sq));
        }

        [Test]
        public void GroundColor_BlendsLayerColorsByAlphamapWeights()
        {
            GrassBakeInput input = Flat();
            input.Biome = "temperate";
            input.LayerColors = new[] { new Color(0.8f, 0.7f, 0.4f), new Color(0.2f, 0.6f, 0.2f) };
            var w0 = new float[Res * Res];
            var w1 = new float[Res * Res];
            w0[Idx(4, 4)] = 1f; w1[Idx(4, 4)] = 0f;
            w0[Idx(8, 8)] = 0f; w1[Idx(8, 8)] = 1f;
            w0[Idx(12, 12)] = 0.5f; w1[Idx(12, 12)] = 0.5f;
            input.LayerWeights = new[] { w0, w1 };

            GrassMapData d = GrassBake.Compute(input);
            Assert.AreEqual(Res * Res, d.GroundColor.Length);

            Color32 sand = d.GroundColor[Idx(4, 4)];
            Color32 grass = d.GroundColor[Idx(8, 8)];
            Color32 mid = d.GroundColor[Idx(12, 12)];

            Assert.Greater(sand.r, grass.r, "vùng cát phải ấm đỏ/vàng hơn vùng cỏ");
            Assert.Greater(grass.g, sand.g * 0.7f);
            Assert.That(mid.r, Is.InRange(120, 136), "vùng pha 50/50 phải trung bình hai màu");
        }
    }
}
