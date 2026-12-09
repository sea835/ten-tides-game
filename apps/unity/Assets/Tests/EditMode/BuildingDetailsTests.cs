using System.Collections.Generic;
using NUnit.Framework;
using TenTides.Map;
using UnityEngine;

namespace TenTides.Tests.EditMode
{
    public sealed class BuildingDetailsTests
    {
        [Test]
        public void Generate_CreatesPlinthWindowsDoorstepAndRoofTrim()
        {
            var boxes = new[]
            {
                new BoxPlacement { x = 0f, y = 9.3f, z = 0f, w = 10f, h = 1.5f, d = 8f, mat = "concrete", part = "base", building = 1 },
                // Cửa sổ: tường dưới h = 1,0 m (đỉnh 11,05), tường trên h = 0,85 m (đáy 12,20).
                new BoxPlacement { x = -2f, y = 10.55f, z = -3.8f, w = 2f, h = 1.0f, d = 0.25f, mat = "wood", part = "wall", building = 1 },
                new BoxPlacement { x = -2f, y = 12.625f, z = -3.8f, w = 2f, h = 0.85f, d = 0.25f, mat = "wood", part = "wall", building = 1 },
                // Cửa ra vào: thanh trên h = 0,55 m (đáy 12,50, cách đỉnh móng 10,05 đúng 2,45 m).
                new BoxPlacement { x = 0f, y = 12.775f, z = -3.8f, w = 2f, h = 0.55f, d = 0.25f, mat = "wood", part = "wall", building = 1 },
                // Mái dốc hai bên.
                new BoxPlacement { x = 0f, y = 13.8f, z = -2.2f, w = 10.6f, h = 0.18f, d = 4.6f, pitch = -0.35f, mat = "roof", part = "roof", building = 1 },
                new BoxPlacement { x = 0f, y = 13.8f, z = 2.2f, w = 10.6f, h = 0.18f, d = 4.6f, pitch = 0.35f, mat = "roof", part = "roof", building = 1 },
            };

            List<DetailBox> details = BuildingDetails.Generate(boxes);
            Assert.GreaterOrEqual(details.Count, 4 + 6 + 5 + 7, "phải sinh đủ viền móng, khung cửa sổ, khung+bậc cửa và gờ mái");
        }

        [Test]
        public void Load_Frontier_BuildsMergedDetailsOutsideBoxesRootWithBoundedDrawCalls()
        {
            using (LoadedMap loaded = MapLoader.Load("frontier"))
            {
                Transform details = loaded.Root.transform.Find("BuildingDetails");
                Assert.IsNotNull(details, "phải dựng BuildingDetails riêng khỏi BoxesRoot");
                Assert.Greater(loaded.BuildingDetailRendererCount, 0);
                Assert.LessOrEqual(loaded.BuildingDetailRendererCount, 40, "mesh chi tiết phải gộp theo ô để giữ ít draw call");
            }
        }
    }
}
