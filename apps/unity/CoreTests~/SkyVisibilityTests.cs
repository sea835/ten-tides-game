using System.Collections.Generic;
using NUnit.Framework;
using TenTides.Core.Lighting;

namespace TenTides.Core.Tests
{
    public class SkyVisibilityTests
    {
        private const int Res = 65; // 64 m, gốc (-32, -32)

        private static SkyVisibility Make(IList<SkyBox> boxes, bool bake = true)
        {
            var all = new SkyBox[boxes.Count];
            boxes.CopyTo(all, 0);
            var alive = new bool[all.Length];
            for (int i = 0; i < alive.Length; i++) alive[i] = true;
            var v = new SkyVisibility(new float[Res * Res], Res, -32f, -32f, 1f, all, alive);
            if (bake) v.Bake();
            return v;
        }

        // Phòng 10 × 10 × 4 m tường mỏng 0,3 m, kín. Chỉ số 4 = mái.
        private static List<SkyBox> Room() => new List<SkyBox>
        {
            SkyBox.Axis(-5f, 2f, 0f, 0.3f, 4f, 10.3f),
            SkyBox.Axis(5f, 2f, 0f, 0.3f, 4f, 10.3f),
            SkyBox.Axis(0f, 2f, -5f, 10.3f, 4f, 0.3f),
            SkyBox.Axis(0f, 2f, 5f, 10.3f, 4f, 0.3f),
            SkyBox.Axis(0f, 4f, 0f, 10.3f, 0.3f, 10.3f),
        };

        [Test]
        public void OpenGround_IsFullyOpen()
        {
            SkyVisibility v = Make(new List<SkyBox>());
            foreach (byte b in v.Values) Assert.AreEqual(255, b);
        }

        [Test]
        public void SealedRoom_IsAtFloor_AndOutsideStaysBright()
        {
            SkyVisibility v = Make(Room());
            Assert.AreEqual(SkyVisibility.Floor, v.Sample(1f, 0.75f, 1f), 0.01f);
            Assert.AreEqual(SkyVisibility.Floor, v.Sample(-3.5f, 0.75f, 1f), 0.01f, "không rò sáng qua tường mỏng");
            Assert.Greater(v.Sample(-7f, 0.75f, 1f), 0.8f);
            Assert.AreEqual(1f, v.Sample(20f, 0.75f, 20f), 0.01f);
        }

        [Test]
        public void Eave_IsBetweenRoomAndOpen()
        {
            // Mái hiên 16 × 6 m dựa vào một bức tường.
            SkyVisibility v = Make(new List<SkyBox>
            {
                SkyBox.Axis(0f, 3f, 0f, 16f, 0.3f, 6f),
                SkyBox.Axis(0f, 1.5f, -3f, 16f, 3f, 0.3f),
            });
            float under = v.Sample(1f, 0.75f, -1f);
            Assert.Greater(under, SkyVisibility.Floor + 0.1f);
            Assert.Less(under, 0.9f);
        }

        // Phòng tường 0,6 m, mái 0,8 m, một cửa 3 m ở tường +z. Mặt trong ở ±4,7, trần ở 4 m.
        private static SkyVisibility DoorRoom() => Make(new List<SkyBox>
        {
            SkyBox.Axis(-5f, 2f, 0f, 0.6f, 4f, 10.6f),
            SkyBox.Axis(5f, 2f, 0f, 0.6f, 4f, 10.6f),
            SkyBox.Axis(0f, 2f, -5f, 10.6f, 4f, 0.6f),
            SkyBox.Axis(-3.4f, 2f, 5f, 3.8f, 4f, 0.6f),
            SkyBox.Axis(3.4f, 2f, 5f, 3.8f, 4f, 0.6f),
            SkyBox.Axis(0f, 4.4f, 0f, 10.6f, 0.8f, 10.6f),
        });

        [Test]
        public void RoomCorners_AreNotBrighterThanMidWall()
        {
            SkyVisibility v = DoorRoom();
            foreach (float y in new[] { 0.1f, 1.5f, 3.8f })
            {
                foreach (float side in new[] { -1f, 1f })
                {
                    float mid = v.Shade(4.7f * side, y, 0f, -side, 0f, 0f);
                    float corner = v.Shade(4.7f * side, y, -4.65f, -side, 0f, 0f);
                    // Tường ở đúng x = ±5 là thế xấu nhất của lưới 1 m (không ô nào nằm trong tường): còn rò ≤ 0,04.
                    Assert.LessOrEqual(corner, mid + 0.04f, $"góc sau, y={y}, bên {side}");
                    Assert.Less(mid, 0.8f, "trong nhà tối hơn ngoài trời");
                }
            }
        }

        [Test]
        public void OutdoorWallFoot_StaysBright()
        {
            SkyVisibility v = DoorRoom();
            foreach (float z in new[] { -3f, 0f, 2.3f })
            {
                Assert.GreaterOrEqual(v.Shade(-5.8f, 0f, z, 0f, 1f, 0f), 0.85f, "đất sát chân tường");
                Assert.GreaterOrEqual(v.Shade(-5.3f, 0.2f, z, -1f, 0f, 0f), 0.85f, "mặt ngoài tường");
            }
        }

        [Test]
        public void SameInput_SameResult()
        {
            CollectionAssert.AreEqual(Make(Room()).Values, Make(Room()).Values);
        }

        [Test]
        public void RegionUpdate_EqualsFullBake()
        {
            List<SkyBox> boxes = Room();
            SkyVisibility v = Make(boxes);
            v.SetBox(4, false); // bay mái
            Assert.IsTrue(v.UpdateDirty());
            Assert.Greater(v.Sample(1f, 0.75f, 1f), 0.5f);
            boxes.RemoveAt(4);
            CollectionAssert.AreEqual(Make(boxes).Values, v.Values);

            v.SetBox(4, true);
            v.UpdateDirty();
            CollectionAssert.AreEqual(Make(Room()).Values, v.Values);
        }
    }
}
