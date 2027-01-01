using System;
using NUnit.Framework;
using TenTides.Audio;
using TenTides.Audio.Footsteps;
using TenTides.Audio.Lab;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;

namespace TenTides.Tests.EditMode.Audio.Footsteps
{
    /// <summary>W29 steps: đo mức L/R và tần số cắt của bước địch theo hướng, khoảng cách, tầng.</summary>
    public class FootstepSpatialTests
    {
        private GameObject _go;
        private AudioEngine _engine;
        private double _now;

        private struct Heard
        {
            public float Left, Right, Cutoff, Itd;
            public float Total => Left + Right;
        }

        private void Fresh()
        {
            TearDown();
            _go = new GameObject("TestFootstepSpatial");
            _engine = _go.AddComponent<AudioEngine>();
            _now = 100.0;
            _engine.Clock = () => _now;
            _engine.InitializeForTesting(
                Resources.Load<SampleLibrary>(AudioDefaults.SampleLibraryResourcePath),
                AssetDatabase.LoadAssetAtPath<AudioMixer>("Assets/Audio/TenTides.mixer"),
                new System.Random(5));
            _engine.SetWorldProbe(null);
            _engine.SetListener(new Vector3(0f, 1.6f, 0f), Vector3.forward, Vector3.right, Vector3.up);
        }

        [TearDown]
        public void TearDown()
        {
            if (_go != null) UnityEngine.Object.DestroyImmediate(_go);
        }

        private Heard Step(float x, float y, float z)
        {
            Fresh();
            _engine.EmitFootstep(new Vector3(x, y, z), FootstepKind.Walk, FootstepSurface.Grass, FootstepRelation.Enemy);
            foreach (AudioSource s in _engine.GetPoolSources())
            {
                if (s == null || s.clip == null || !s.clip.name.StartsWith("step_grass_", StringComparison.Ordinal)) continue;
                AudioItdFilter itd = s.GetComponent<AudioItdFilter>();
                return new Heard
                {
                    Left = s.volume * Mathf.Min(1f, 1f - s.panStereo),
                    Right = s.volume * Mathf.Min(1f, 1f + s.panStereo),
                    Cutoff = s.GetComponent<AudioLowPassFilter>().cutoffFrequency,
                    Itd = itd.enabled ? itd.TargetItdSeconds : 0f,
                };
            }

            Assert.Fail("không có tiếng bước");
            return default;
        }

        private static float Db(float a, float b) => 20f * Mathf.Log10(a / b);

        [Test]
        public void FourDirections_AreTellableApart()
        {
            Heard front = Step(0f, 0f, 10f), back = Step(0f, 0f, -10f), right = Step(10f, 0f, 0f), left = Step(-10f, 0f, 0f);

            Assert.AreEqual(front.Left, front.Right, 1e-4f);
            Assert.AreEqual(back.Left, back.Right, 1e-4f);
            Assert.Greater(Db(right.Right, right.Left), 12f);
            Assert.Greater(Db(left.Left, left.Right), 12f);
            Assert.Greater(right.Itd, 0.0004f);
            Assert.Less(left.Itd, -0.0004f);
            Assert.Greater(front.Cutoff, 8000f, "trước: sáng");
            Assert.Less(back.Cutoff, 1500f, "sau: đục");
        }

        [Test]
        public void NearMidFar_DifferByAtLeast5Db()
        {
            float near = Step(0f, 0f, 5f).Total, mid = Step(0f, 0f, 12f).Total, far = Step(0f, 0f, 24f).Total;
            Assert.Greater(Db(near, mid), 5f);
            Assert.Greater(Db(mid, far), 5f);
        }

        [Test]
        public void OtherFloors_AreMuffled_AboveBrighterThanBelow()
        {
            Heard level = Step(0f, 0f, 5f), above = Step(0f, 3.5f, 5f), below = Step(0f, -3.5f, 5f);
            Assert.Greater(level.Cutoff, 8000f);
            Assert.LessOrEqual(above.Cutoff, 2800f);
            Assert.LessOrEqual(below.Cutoff, 900f);
            Assert.Less(below.Total, level.Total);
        }

        [Test]
        public void Wall_Muffles_AndSneakingIsNeverLouderThanBefore()
        {
            Assert.Less(FootstepSpatial.CutoffHz(12000f, 1f, 0f, 10f, 1f), 1000f);
            Assert.AreEqual(12000f, FootstepSpatial.CutoffHz(12000f, 1f, 0f, 10f, 0f));
            for (float d = 1f; d <= 25f; d += 0.5f)
            {
                Assert.LessOrEqual(FootstepSpatial.DistanceGain(FootstepKind.Crouch, d), AudioMath.DistanceGain(d, 25f * AudioEngine.EnemyStepCurve) + 1e-4f, d + " m");
            }
        }

        [Test]
        public void NearEnemyStep_DucksAmbience_ThenRecovers_AllyDoesNot()
        {
            Fresh();
            _engine.EmitFootstep(new Vector3(0f, 0f, 8f), FootstepKind.Walk, FootstepSurface.Grass, FootstepRelation.Ally);
            _now += 0.1;
            Assert.AreEqual(1f, _engine.StepAmbienceGain);
            _engine.EmitFootstep(new Vector3(0f, 0f, 8f), FootstepKind.Walk, FootstepSurface.Grass, FootstepRelation.Enemy);
            _now += 0.2;
            Assert.AreEqual(AudioEngine.StepDuckGain, _engine.StepAmbienceGain, 1e-4f);
            _now += 2.0;
            Assert.AreEqual(1f, _engine.StepAmbienceGain);
        }

        [Test]
        public void StepTrial_ScoresTenRounds()
        {
            var trial = new StepTrial(new System.Random(1));
            for (int i = 0; i < StepTrial.Rounds; i++) trial.Answer(i < 7 ? trial.Direction : (trial.Direction + 1) % 8);
            Assert.IsTrue(trial.Done);
            Assert.AreEqual(7, trial.Score);
            Assert.IsFalse(trial.Answer(trial.Direction));
        }
    }
}
