using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using TenTides.Net;
using UnityEngine;

namespace TenTides.Tests.EditMode
{
    public class NetInterpTests
    {
        private const double Tolerance = 1e-4;

        [Serializable]
        private class ClockStepDto
        {
            public double now;
            public double time;
            public double interval;
            public int count;
        }

        [Serializable]
        private class TrackPushDto
        {
            public double t;
            public double x;
            public double y;
            public double z;
            public double yaw;
        }

        [Serializable]
        private class TrackQueryDto
        {
            public double rt;
            public bool hit;
            public double x;
            public double y;
            public double z;
            public double rotY;
        }

        [Serializable]
        private class TrackScenarioDto
        {
            public string name;
            public TrackPushDto[] pushes;
            public TrackQueryDto[] queries;
        }

        [Serializable]
        private class VectorFileDto
        {
            public double interpDelay;
            public ClockStepDto[] clockTicks;
            public TrackScenarioDto[] scenarios;
        }

        private static VectorFileDto LoadVectors()
        {
            string path = Path.Combine(Application.dataPath, "Tests/EditMode/Data/netInterp.json");
            Assert.IsTrue(File.Exists(path), $"Missing test vectors file at {path}");
            string json = File.ReadAllText(path);
            VectorFileDto data = JsonUtility.FromJson<VectorFileDto>(json);
            Assert.IsNotNull(data, "Failed to deserialize netInterp.json");
            Assert.IsNotNull(data.clockTicks, "clockTicks is null");
            Assert.IsNotNull(data.scenarios, "scenarios is null");
            return data;
        }

        [Test]
        public void InterpDelay_AndRenderTime_MatchTypeScript()
        {
            VectorFileDto data = LoadVectors();
            Assert.AreEqual(data.interpDelay, NetInterp.INTERP_DELAY, Tolerance);
            Assert.AreEqual(10.0 - data.interpDelay, NetInterp.RenderTime(10.0), Tolerance);
        }

        [Test]
        public void PatchClock_MatchesTypeScriptVectors()
        {
            VectorFileDto data = LoadVectors();
            Assert.Greater(data.clockTicks.Length, 0);

            var clock = new PatchClock();
            for (int i = 0; i < data.clockTicks.Length; i++)
            {
                ClockStepDto step = data.clockTicks[i];
                double t = clock.Tick(step.now);
                Assert.AreEqual(step.time, t, Tolerance, $"Tick[{i}].time mismatch at now={step.now}");
                Assert.AreEqual(step.time, clock.Time, Tolerance, $"Tick[{i}].Time property mismatch");
                Assert.AreEqual(step.interval, clock.Interval, Tolerance, $"Tick[{i}].interval mismatch at now={step.now}");
                Assert.AreEqual(step.count, clock.Count, $"Tick[{i}].count mismatch at now={step.now}");
            }
        }

        [Test]
        public void Track_MatchesTypeScriptVectors()
        {
            VectorFileDto data = LoadVectors();
            Assert.Greater(data.scenarios.Length, 0);

            foreach (TrackScenarioDto scenario in data.scenarios)
            {
                var track = new Track();
                if (scenario.pushes != null)
                {
                    foreach (TrackPushDto p in scenario.pushes)
                    {
                        track.Push(p.t, p.x, p.y, p.z, p.yaw);
                    }
                }

                var tracks = new Dictionary<string, Track> { ["target"] = track };

                for (int qIdx = 0; qIdx < scenario.queries.Length; qIdx++)
                {
                    TrackQueryDto q = scenario.queries[qIdx];
                    bool hit = NetInterp.SampleTrack(tracks, "target", q.rt, out NetPose pose);
                    Assert.AreEqual(q.hit, hit, $"Scenario '{scenario.name}' query[{qIdx}] rt={q.rt}: hit mismatch");
                    if (q.hit)
                    {
                        Assert.AreEqual(q.x, pose.x, Tolerance, $"Scenario '{scenario.name}' query[{qIdx}] rt={q.rt}: x mismatch");
                        Assert.AreEqual(q.y, pose.y, Tolerance, $"Scenario '{scenario.name}' query[{qIdx}] rt={q.rt}: y mismatch");
                        Assert.AreEqual(q.z, pose.z, Tolerance, $"Scenario '{scenario.name}' query[{qIdx}] rt={q.rt}: z mismatch");
                        Assert.AreEqual(q.rotY, pose.rotY, Tolerance, $"Scenario '{scenario.name}' query[{qIdx}] rt={q.rt}: rotY mismatch");
                    }
                }
            }
        }
    }
}
