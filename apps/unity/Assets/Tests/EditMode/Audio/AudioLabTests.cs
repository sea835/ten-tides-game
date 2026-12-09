using System;
using System.Collections.Generic;
using NUnit.Framework;
using TenTides.Audio;
using TenTides.Audio.Lab;
using UnityEngine;

namespace TenTides.Tests.EditMode.Audio
{
    /// <summary>B-AUD-18: dữ liệu thuần của AudioLab (vị trí nguồn, biến thể, phím, meter).</summary>
    public class AudioLabTests
    {
        [Test]
        public void PositionFor_EightDirections_AreAtRequestedDistance_AndClockwise()
        {
            Vector3 l = new Vector3(3f, 1.7f, -2f);
            foreach (float d in AudioLabCatalog.Distances)
            {
                for (int i = 0; i < AudioLabCatalog.DirectionCount; i++)
                {
                    Vector3 p = AudioLabCatalog.PositionFor(l, Vector3.forward, i, d);
                    Vector3 off = p - l;
                    Assert.AreEqual(d, off.magnitude, 1e-3f, "dir " + i);
                    Assert.AreEqual(0f, off.y, 1e-5f);
                }
            }

            Vector3 front = AudioLabCatalog.PositionFor(Vector3.zero, Vector3.forward, 0, 50f);
            Vector3 right = AudioLabCatalog.PositionFor(Vector3.zero, Vector3.forward, 2, 50f);
            Vector3 behind = AudioLabCatalog.PositionFor(Vector3.zero, Vector3.forward, 4, 50f);
            Vector3 left = AudioLabCatalog.PositionFor(Vector3.zero, Vector3.forward, 6, 50f);
            Assert.AreEqual(50f, front.z, 1e-3f);
            Assert.AreEqual(50f, right.x, 1e-3f);
            Assert.AreEqual(-50f, behind.z, 1e-3f);
            Assert.AreEqual(-50f, left.x, 1e-3f);
        }

        [Test]
        public void PositionFor_FollowsListenerForward_AndIgnoresPitch()
        {
            Vector3 fwd = new Vector3(1f, 0.7f, 0f);
            Vector3 p = AudioLabCatalog.PositionFor(Vector3.zero, fwd, 0, 10f);
            Assert.AreEqual(10f, p.x, 1e-3f);
            Assert.AreEqual(0f, p.y, 1e-5f);
        }

        [Test]
        public void Wrap_WrapsBothWays()
        {
            Assert.AreEqual(0, AudioLabCatalog.Wrap(7, 1, 8));
            Assert.AreEqual(7, AudioLabCatalog.Wrap(0, -1, 8));
            Assert.AreEqual(3, AudioLabCatalog.Wrap(3, 16, 8));
            Assert.AreEqual(0, AudioLabCatalog.Wrap(5, 1, 0));
        }

        [Test]
        public void Distances_AreTheFourRequestedOnes()
        {
            CollectionAssert.AreEqual(new[] { 10f, 50f, 150f, 400f }, AudioLabCatalog.Distances);
            Assert.AreEqual(8, AudioLabCatalog.DirectionCount);
        }

        [Test]
        public void Events_HaveUniqueKeys_NamesAndVariants()
        {
            var keys = new HashSet<string>();
            foreach (LabEvent ev in Enum.GetValues(typeof(LabEvent)))
            {
                Assert.IsTrue(keys.Add(AudioLabCatalog.KeyLabelOf(ev)), "duplicate key for " + ev);
                Assert.IsFalse(string.IsNullOrEmpty(AudioLabCatalog.NameOf(ev)));
                Assert.GreaterOrEqual(AudioLabCatalog.VariantsOf(ev).Length, 1);
            }

            Assert.AreEqual(AudioLabCatalog.EventCount, keys.Count);
        }

        [Test]
        public void SampleVariants_ExistInTheSampleLibrary()
        {
            SampleLibrary lib = Resources.Load<SampleLibrary>(AudioDefaults.SampleLibraryResourcePath);
            Assert.IsNotNull(lib);
            var bank = new SampleBank(new System.Random(1));
            bank.LoadFromResources();
            var groups = new HashSet<string>(bank.GroupNames);
            foreach (string g in AudioLabCatalog.VariantsOf(LabEvent.Impact)) Assert.IsTrue(groups.Contains(g), g);
            foreach (string g in AudioLabCatalog.VariantsOf(LabEvent.Footstep)) Assert.IsTrue(groups.Contains(g), g);
            Assert.IsTrue(groups.Contains("radio"));
            Assert.IsTrue(groups.Contains("one_thunder"));
        }

        [Test]
        public void MeterMath_RmsAndDb()
        {
            Assert.AreEqual(0f, AudioLabMeterMath.Rms(null, 10));
            Assert.AreEqual(0f, AudioLabMeterMath.Rms(new float[4], 4));
            Assert.AreEqual(0.5f, AudioLabMeterMath.Rms(new[] { 0.5f, -0.5f, 0.5f, -0.5f }, 4), 1e-6f);
            Assert.AreEqual(0f, AudioLabMeterMath.ToDb(1f), 1e-4f);
            Assert.AreEqual(-6.02f, AudioLabMeterMath.ToDb(0.5f), 0.01f);
            Assert.AreEqual(AudioLabMeterMath.FloorDb, AudioLabMeterMath.ToDb(0f));
        }

        [Test]
        public void MeterMath_SmoothRisesFast_FallsSlow_AndFillIsBounded()
        {
            float up = AudioLabMeterMath.Smooth(-60f, -10f, 0.1f);
            Assert.AreEqual(-20f, up, 1e-4f, "attack 400 dB/s * 0.1 s = 40 dB");
            float rise = AudioLabMeterMath.Smooth(-60f, -55f, 0.1f);
            Assert.AreEqual(-55f, rise, 1e-4f, "never overshoots the target");
            float down = AudioLabMeterMath.Smooth(-10f, -80f, 0.1f);
            Assert.AreEqual(-14f, down, 1e-4f, "release 40 dB/s * 0.1 s = 4 dB");
            Assert.AreEqual(0f, AudioLabMeterMath.Fill(-120f));
            Assert.AreEqual(1f, AudioLabMeterMath.Fill(6f));
            Assert.AreEqual(0.5f, AudioLabMeterMath.Fill(-40f), 1e-4f);
        }
    }
}
