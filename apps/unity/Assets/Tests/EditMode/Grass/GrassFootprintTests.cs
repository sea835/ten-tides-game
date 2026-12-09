using System.Collections.Generic;
using NUnit.Framework;
using TenTides.GrassView;
using TenTides.Map;
using UnityEngine;

namespace TenTides.Tests.EditMode.Grass
{
    public sealed class GrassFootprintTests
    {
        private static int Idx(int ix, int iz, int res) => iz * res + ix;

        [Test]
        public void BuildFootprints_UsesXZNotElevationY_AndBlocksElevatedConcreteFloor()
        {
            const int res = 64;
            var h = new float[res * res];
            for (int i = 0; i < h.Length; i++) h[i] = 15f;

            // Khối sàn bê tông ở độ cao y = 25 m (khác xa x/z): trước đây lỗi chuyển Vector3 -> Vector2 làm mất z!
            var slab = new BoxPlacement
            {
                x = -20f, // Unity x = +20
                y = 25f,
                z = 30f,  // Unity z = +30
                w = 8f,
                h = 0.25f,
                d = 6f,
                rot = 0f,
                mat = "concrete",
                part = "floor",
            };

            List<Footprint> footprints = GrassBake.BuildFootprints(new[] { slab }, padding: 0.5f);
            Assert.AreEqual(1, footprints.Count);

            GrassMapData data = GrassBake.Compute(new GrassBakeInput
            {
                Res = res,
                Origin = Vector2.zero,
                Size = new Vector2(res, res),
                Height = h,
                Boxes = footprints,
                SeaLevel = 0f,
                DefaultDensity = 0.8f,
                Dryness = 0f,
            });

            // Tâm sàn (20, 30) và sát mép (24, 33) phải bị chặn hoàn toàn, chỗ đất trống (5, 5) vẫn có cỏ.
            Assert.AreEqual(0, data.Mask[Idx(20, 30, res)].r, "tâm sàn bê tông không được mọc cỏ");
            Assert.AreEqual(0, data.Mask[Idx(24, 32, res)].r, "mép sàn bê tông (trong vùng pad) không được rò cỏ");
            Assert.Greater(data.Mask[Idx(5, 5, res)].r, 150, "đất trống ngoài sàn phải có cỏ");
        }

        [Test]
        public void BuildFootprints_HandlesRotatedBuildingBase()
        {
            var b = new BoxPlacement
            {
                x = 10f, // Unity x = -10
                y = 12f,
                z = -15f,
                w = 10f,
                h = 1.5f,
                d = 4f,
                rot = Mathf.PI * 0.25f,
                mat = "concrete",
                part = "base",
            };

            List<Footprint> fps = GrassBake.BuildFootprints(new[] { b }, padding: 0f);
            Assert.AreEqual(1, fps.Count);
            Assert.IsTrue(GrassBake.InsideConvex(new Vector2(-10f, -15f), fps[0]));
            Assert.IsFalse(GrassBake.InsideConvex(new Vector2(-10f, -25f), fps[0]));
        }
    }
}
