using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using TenTides.Audio;
using UnityEngine;

namespace TenTides.Tests.EditMode
{
    public class VoiceLimiterTests
    {
        private const double Tolerance = 1e-6;

        [Serializable]
        private class DefaultPriorityCaseDto
        {
            public string bus;
            public bool hasDistance;
            public double distance;
            public int expected;
        }

        [Serializable]
        private class LimiterStepDto
        {
            public string op;
            public int id;
            public int prio;
            public double level;
            public double now;
            public double duration;
            public bool ok;
            public int victimId;
            public int count;
            public int stolen;
            public int dropped;
            public int[] killedIds;
        }

        [Serializable]
        private class LimiterScenarioDto
        {
            public string name;
            public int cap;
            public LimiterStepDto[] steps;
        }

        [Serializable]
        private class VoiceVectorFileDto
        {
            public int maxVoices;
            public float distantGunfire;
            public double inaudible;
            public DefaultPriorityCaseDto[] defaultPriorities;
            public LimiterScenarioDto[] scenarios;
        }

        private sealed class TrackedTestSlot : IVoiceSlot
        {
            private readonly List<int> _killedBatch;
            public int Id { get; }
            public VoicePriority Prio { get; }
            public double Level { get; }
            public double End { get; }
            private readonly double _duration;

            public TrackedTestSlot(int id, VoicePriority prio, double level, double now, double duration, List<int> killedBatch)
            {
                Id = id;
                Prio = prio;
                Level = level;
                _duration = duration;
                End = now + duration;
                _killedBatch = killedBatch;
            }

            public double Score(double now)
            {
                double frac = Math.Max(0.0, Math.Min(1.0, (End - now) / _duration));
                return Level * frac;
            }

            public void Kill()
            {
                _killedBatch.Add(Id);
            }
        }

        private static VoiceVectorFileDto LoadVectors()
        {
            string path = Path.Combine(Application.dataPath, "Tests/EditMode/Data/voices.json");
            Assert.IsTrue(File.Exists(path), $"Missing voice vectors file at {path}");
            string json = File.ReadAllText(path);
            VoiceVectorFileDto data = JsonUtility.FromJson<VoiceVectorFileDto>(json);
            Assert.IsNotNull(data, "Failed to deserialize voices.json");
            Assert.IsNotNull(data.defaultPriorities);
            Assert.IsNotNull(data.scenarios);
            return data;
        }

        [Test]
        public void Constants_And_DefaultPriority_MatchTypeScript()
        {
            VoiceVectorFileDto data = LoadVectors();
            Assert.AreEqual(data.maxVoices, VoiceLimiter.MAX_VOICES);
            Assert.AreEqual(data.distantGunfire, VoiceLimiter.DISTANT_GUNFIRE, 1e-4f);
            Assert.AreEqual(data.inaudible, VoiceLimiter.INAUDIBLE, Tolerance);

            for (int i = 0; i < data.defaultPriorities.Length; i++)
            {
                DefaultPriorityCaseDto c = data.defaultPriorities[i];
                double? dist = c.hasDistance ? (double?)c.distance : null;
                VoicePriority actual = VoiceLimiter.DefaultPriority(c.bus, dist);
                Assert.AreEqual(c.expected, (int)actual, $"DefaultPriority mismatch at index {i} ({c.bus}, dist={dist})");
            }
        }

        [Test]
        public void VoiceLimiter_Scenarios_MatchTypeScriptVectors()
        {
            VoiceVectorFileDto data = LoadVectors();
            Assert.Greater(data.scenarios.Length, 0);

            foreach (LimiterScenarioDto scenario in data.scenarios)
            {
                var limiter = new VoiceLimiter(scenario.cap);
                var byId = new Dictionary<int, TrackedTestSlot>();
                var killedBatch = new List<int>();

                for (int i = 0; i < scenario.steps.Length; i++)
                {
                    LimiterStepDto step = scenario.steps[i];
                    killedBatch.Clear();
                    bool ok = false;
                    int victimId = -1;

                    if (step.op == "remove")
                    {
                        if (byId.TryGetValue(step.id, out TrackedTestSlot target))
                        {
                            limiter.Remove(target);
                            byId.Remove(step.id);
                            ok = true;
                        }
                    }
                    else
                    {
                        Admission adm = limiter.Admit((VoicePriority)step.prio, step.level, step.now);
                        ok = adm.Ok;
                        if (adm.Ok && adm.Victim is TrackedTestSlot victimSlot)
                        {
                            victimId = victimSlot.Id;
                        }

                        if (step.op == "admit_add" && adm.Ok)
                        {
                            var slot = new TrackedTestSlot(
                                step.id,
                                (VoicePriority)step.prio,
                                step.level,
                                step.now,
                                step.duration,
                                killedBatch);
                            byId[step.id] = slot;
                            limiter.Add(slot, adm.Victim);
                        }
                    }

                    Assert.AreEqual(step.ok, ok, $"[{scenario.name}] step[{i}] op={step.op} id={step.id}: ok mismatch");
                    Assert.AreEqual(step.victimId, victimId, $"[{scenario.name}] step[{i}] victimId mismatch");
                    Assert.AreEqual(step.count, limiter.Count, $"[{scenario.name}] step[{i}] count mismatch");
                    Assert.AreEqual(step.stolen, limiter.Stolen, $"[{scenario.name}] step[{i}] stolen mismatch");
                    Assert.AreEqual(step.dropped, limiter.Dropped, $"[{scenario.name}] step[{i}] dropped mismatch");

                    int[] expectedKilled = step.killedIds ?? Array.Empty<int>();
                    CollectionAssert.AreEqual(expectedKilled, killedBatch.ToArray(), $"[{scenario.name}] step[{i}] killedIds mismatch");
                }
            }
        }

        [Test]
        public void VoiceLimiter_RejectsNaNLevel()
        {
            var limiter = new VoiceLimiter(4);
            Admission adm = limiter.Admit(VoicePriority.Self, double.NaN, 0);
            Assert.IsFalse(adm.Ok);
            Assert.AreEqual(1, limiter.Dropped);
        }
    }
}
