using System.Linq;
using NUnit.Framework;
using TenTides.Audio.Footsteps;

namespace TenTides.Tests.EditMode.Audio.Footsteps
{
    /// <summary>Tiếng lép nhép trên bùn: nặng dần theo đi → chạy → nước rút, và khác hẳn lội nước.</summary>
    public class MudStepTests
    {
        private static float MudWeight(FootstepKind kind, out string[] groups)
        {
            var buf = new FootstepLayer[FootstepPlanner.MaxLayers];
            int n = FootstepPlanner.Plan(kind, FootstepSurface.Mud, FootstepRelation.Enemy, 0f, 0, buf);
            groups = buf.Take(n).Select(l => l.Group).ToArray();
            return buf.Take(n).Where(l => l.Group == "step_mud" || l.Group == "impact_mud" || l.Group == "step_water").Sum(l => l.Volume);
        }

        [Test]
        public void Mud_GetsHeavierWhenRunning_AndHasSquelchLayers()
        {
            float walk = MudWeight(FootstepKind.Walk, out string[] gWalk);
            float run = MudWeight(FootstepKind.Run, out string[] gRun);
            float sprint = MudWeight(FootstepKind.Sprint, out string[] gSprint);
            Assert.Less(walk, run);
            Assert.Less(run, sprint);
            CollectionAssert.Contains(gWalk, "step_water", "đi cũng có nước bùn sệt");
            CollectionAssert.Contains(gRun, "impact_mud");
            CollectionAssert.Contains(gSprint, "impact_mud");
            Assert.AreEqual("step_mud", gRun[0], "lớp chính vẫn là step_mud");
        }

        [Test]
        public void Wading_HasNoMudThump_AndPitchedDownWaterLayerIsOnlyForMud()
        {
            var buf = new FootstepLayer[FootstepPlanner.MaxLayers];
            int n = FootstepPlanner.Plan(FootstepKind.Run, FootstepSurface.Water, FootstepRelation.Enemy, 0f, 0, buf);
            Assert.IsFalse(buf.Take(n).Any(l => l.Group == "impact_mud"));
            Assert.AreEqual(1, buf.Take(n).Count(l => l.Group == "step_water"), "lội nước: một lớp nước nguyên cao độ");
            n = FootstepPlanner.Plan(FootstepKind.Walk, FootstepSurface.Mud, FootstepRelation.Enemy, 0f, 0, buf);
            Assert.Less(buf.Take(n).First(l => l.Group == "step_water").Rate, 0.8f);
        }

        [Test]
        public void Mud_SneakingAddsNoExtraSquelch()
        {
            MudWeight(FootstepKind.Crouch, out string[] g);
            CollectionAssert.DoesNotContain(g, "impact_mud");
            CollectionAssert.DoesNotContain(g, "step_water");
        }
    }
}
