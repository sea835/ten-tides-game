using NUnit.Framework;
using TenTides.Audio.Footsteps;
using TenTides.Player;

namespace TenTides.Tests.EditMode.Surfaces
{
    /// <summary>Độ lầy mặt đất (W23 mud): bề mặt → drag, và đổi mượt ~0,3 s.</summary>
    public sealed class GroundDragTests
    {
        [Test]
        public void DragOf_MudIsOne_SandIsLess_OthersZero()
        {
            Assert.AreEqual(1f, FootstepSurfaces.DragOf(FootstepSurface.Mud));
            Assert.AreEqual(0.45f, FootstepSurfaces.DragOf(FootstepSurface.Sand), 1e-5f);
            foreach (FootstepSurface s in new[] { FootstepSurface.Grass, FootstepSurface.Dirt, FootstepSurface.Concrete, FootstepSurface.Wood, FootstepSurface.Metal, FootstepSurface.Water, FootstepSurface.Snow })
                Assert.AreEqual(0f, FootstepSurfaces.DragOf(s), s.ToString());
        }

        [Test]
        public void StepGroundDrag_BlendsOverAboutPointThreeSeconds_AndClamps()
        {
            float d = 0f;
            for (int k = 0; k < 9; k++) d = PlayerMotor.StepGroundDrag(d, 1f, 0.03f); // 0,27 s
            Assert.Less(d, 1f);
            d = PlayerMotor.StepGroundDrag(d, 1f, 0.05f);
            Assert.AreEqual(1f, d, 1e-5f);
            Assert.AreEqual(1f, PlayerMotor.StepGroundDrag(0.99f, 5f, 1f), "đích bị chặn ở 1");
            Assert.AreEqual(0f, PlayerMotor.StepGroundDrag(0.1f, -3f, 1f));
        }
    }
}
