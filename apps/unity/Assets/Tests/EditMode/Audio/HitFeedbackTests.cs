using System;
using System.Collections.Generic;
using NUnit.Framework;
using TenTides.Audio;
using TenTides.Core.Protocol;
using UnityEngine;
using UnityEngine.Audio;
using UnityEditor;

namespace TenTides.Tests.EditMode.Audio
{
    /// <summary>B-AUD-6 (tiếng dấu trúng/hạ/bị trúng), B-AUD-16 (người nghe góc nhìn thứ ba).</summary>
    public class HitFeedbackTests
    {
        [Test]
        public void Gate_PicksSoundByHitKind_AndHeadFlag()
        {
            var g = new HitSoundGate();
            Assert.AreEqual(HitSoundKind.Body, g.Next("body", null, 1000.0));
            Assert.AreEqual(HitSoundKind.Head, g.Next("head", null, 2000.0));
            Assert.AreEqual(HitSoundKind.Kill, g.Next("kill", null, 3000.0));
            Assert.AreEqual(HitSoundKind.Kill, g.Next("kill", 0, 4000.0));
            Assert.AreEqual(HitSoundKind.KillHead, g.Next("kill", 1, 5000.0), "kill with head=1 is the metal-bell confirm");
        }

        [Test]
        public void Gate_MarkerCooldown_PerCue_ButKillAlwaysPlays()
        {
            var g = new HitSoundGate();
            Assert.AreEqual(HitSoundKind.Body, g.Next("body", null, 1000.0));
            Assert.IsNull(g.Next("body", null, 1070.0), "exactly 70 ms still suppressed (at - last <= cooldown)");
            Assert.AreEqual(HitSoundKind.Body, g.Next("body", null, 1071.0), "SMG-speed hits are heard again after 70 ms");
            Assert.AreEqual(HitSoundKind.Head, g.Next("head", null, 1080.0), "a head hit is never masked by a body marker");
            Assert.IsNull(g.Next("head", null, 1100.0), "heads have their own 50 ms rest");
            Assert.AreEqual(HitSoundKind.Kill, g.Next("kill", null, 1110.0), "kill confirm is never suppressed");
            Assert.IsNull(g.Next("body", null, 1150.0), "a kill also restarts the body-marker cooldown");
            Assert.AreEqual(HitSoundKind.Body, g.Next("body", null, 1181.0));
        }

        [Test]
        public void Gate_ArmorAndFriendly_UseTheirOwnSounds_FriendlyNeverRewards()
        {
            var g = new HitSoundGate();
            Assert.AreEqual(HitSoundKind.ArmorMark, g.Next("body", null, true, false, false, 1000.0));
            Assert.AreEqual(HitSoundKind.ArmorMark, g.Next("head", null, true, false, false, 2000.0), "a helmet hit is still an armor sound");
            Assert.AreEqual(HitSoundKind.Friendly, g.Next("body", null, false, true, false, 3000.0));
            Assert.AreEqual(HitSoundKind.Friendly, g.Next("kill", 1, false, true, false, 4000.0), "killing a teammate gets no victory sound");
            Assert.AreEqual(HitSoundKind.Kill, g.Next("kill", null, 5000.0));
            Assert.AreEqual(1, g.Chain, "a friendly kill does not count toward the chain");
            Assert.AreEqual(HitSoundKind.KillMelee, g.Next("kill", null, false, false, true, 5100.0));
        }

        [Test]
        public void Gate_FedFromServerHitMessageFlags_LikeWeaponController()
        {
            var g = new HitSoundGate();
            var friendly = new TenTides.Core.Protocol.HitMessage { kind = "kill", armor = false, amount = 40, head = 1, friendly = 1 };
            Assert.AreEqual(HitSoundKind.Friendly, g.Next(friendly.kind, friendly.head, friendly.armor, friendly.friendly == 1, friendly.melee == 1, 1000.0));
            var knife = new TenTides.Core.Protocol.HitMessage { kind = "kill", amount = 50, melee = 1 };
            Assert.AreEqual(HitSoundKind.KillMelee, g.Next(knife.kind, knife.head, knife.armor, knife.friendly == 1, knife.melee == 1, 2000.0));
            var armored = new TenTides.Core.Protocol.HitMessage { kind = "body", armor = true, amount = 12 };
            Assert.AreEqual(HitSoundKind.ArmorMark, g.Next(armored.kind, armored.head, armored.armor, armored.friendly == 1, armored.melee == 1, 3000.0));
        }

        [Test]
        public void Gate_KillChain_RaisesPitchAndGain_ThenResets()
        {
            var g = new HitSoundGate();
            g.Next("kill", null, 1000.0);
            HitSoundGate.TakePending(out float r1, out float g1);
            Assert.AreEqual(1f, r1, 1e-5f);
            g.Next("kill", null, 2000.0);
            HitSoundGate.TakePending(out float r2, out float g2);
            g.Next("kill", null, 3000.0);
            HitSoundGate.TakePending(out float r3, out float g3);
            Assert.Greater(r2, r1);
            Assert.Greater(r3, r2);
            Assert.GreaterOrEqual(g3, g2);
            Assert.GreaterOrEqual(g2, g1);
            Assert.AreEqual(3, g.Chain);

            HitSoundGate.TakePending(out float rClear, out float gClear);
            Assert.AreEqual(1f, rClear, "pending is consumed once");
            Assert.AreEqual(1f, gClear);

            g.Next("kill", null, 3000.0 + 10000.0);
            Assert.AreEqual(1, g.Chain, "gap over 4 s starts a new chain");
            g.Reset();
            Assert.AreEqual(0, g.Chain);
        }

        [Test]
        public void Gate_RapidMarkers_AreDucked_SlowOnesAreNot()
        {
            var g = new HitSoundGate();
            g.Next("body", null, 1000.0);
            HitSoundGate.TakePending(out _, out float first);
            Assert.AreEqual(1f, first, 1e-5f);
            g.Next("body", null, 1080.0);
            HitSoundGate.TakePending(out _, out float fast);
            Assert.Less(fast, 1f, "bursts duck the marker so it does not grate");
            g.Next("body", null, 3000.0);
            HitSoundGate.TakePending(out _, out float slow);
            Assert.AreEqual(1f, slow, 1e-5f);
        }

        [Test]
        public void Synth_HeadHit_IsHigherAndSharperThanBody_NewKindsAreAudibleAndDistinct()
        {
            // Đầu: năng lượng trong 5 ms đầu ở dải cao (tink) nhiều hơn thân; thời lượng đuôi dài hơn hẳn.
            float[] body = HitSynth.Render(HitSoundKind.Body);
            float[] head = HitSynth.Render(HitSoundKind.Head);
            Assert.Greater(head.Length, body.Length * 2);
            Assert.AreEqual(HitSynth.KindCount, Enum.GetValues(typeof(HitSoundKind)).Length, "KindCount must follow the enum");
            Assert.Greater(HitSynth.Render(HitSoundKind.Tinnitus).Length, HitSynth.SampleRate, "tinnitus rings over a second");
            Assert.Greater(HitSynth.Render(HitSoundKind.HurtHead).Length, HitSynth.Render(HitSoundKind.Hurt).Length, "the ear ping rings longer than the thump");
            Assert.Less(HitSynth.Render(HitSoundKind.Heartbeat).Length, HitSynth.SampleRate, "a heartbeat clip fits inside the fastest period");
        }

        [Test]
        public void Gate_UsesHitMessageFields()
        {
            var g = new HitSoundGate();
            var msg = new HitMessage { kind = HitMessage.KindValues.Kill, head = 1 };
            Assert.AreEqual(HitSoundKind.KillHead, g.Next(msg.kind, msg.head, 10.0));
            g.Reset();
            msg = new HitMessage { kind = HitMessage.KindValues.Head };
            Assert.AreEqual(HitSoundKind.Head, g.Next(msg.kind, msg.head, 10.0));
        }

        [Test]
        public void Synth_EveryKind_IsAudible_Bounded_AndDeterministic()
        {
            foreach (HitSoundKind kind in Enum.GetValues(typeof(HitSoundKind)))
            {
                float[] a = HitSynth.Render(kind);
                float[] b = HitSynth.Render(kind);
                Assert.Greater(a.Length, HitSynth.SampleRate / 50, kind + " too short");
                Assert.AreEqual(a.Length, b.Length);
                float peak = 0f;
                for (int i = 0; i < a.Length; i++)
                {
                    Assert.IsFalse(float.IsNaN(a[i]) || float.IsInfinity(a[i]), kind + " NaN at " + i);
                    Assert.AreEqual(a[i], b[i], 0f, kind + " not deterministic");
                    peak = Mathf.Max(peak, Mathf.Abs(a[i]));
                }

                Assert.Greater(peak, 0.05f, kind + " inaudible");
                Assert.LessOrEqual(peak, 0.98f + 1e-4f, kind + " clips");
            }
        }

        [Test]
        public void Synth_HeadAndKillHead_RingLongerThanBodyAndKill()
        {
            Assert.Greater(HitSynth.Render(HitSoundKind.Head).Length, HitSynth.Render(HitSoundKind.Body).Length);
            Assert.Greater(HitSynth.Render(HitSoundKind.KillHead).Length, HitSynth.Render(HitSoundKind.Kill).Length);
            Assert.Greater(HitSynth.Render(HitSoundKind.KillHead).Length, HitSynth.SampleRate, "head-kill bell rings > 1 s (web decay 1.25 s)");
        }

        [Test]
        public void Synth_Kinds_AreDistinctWaveforms()
        {
            var seen = new List<float[]>();
            foreach (HitSoundKind kind in Enum.GetValues(typeof(HitSoundKind)))
            {
                float[] w = HitSynth.Render(kind);
                foreach (float[] other in seen)
                {
                    int n = Mathf.Min(w.Length, other.Length, 2000);
                    double diff = 0.0;
                    for (int i = 0; i < n; i++) diff += Math.Abs(w[i] - other[i]);
                    Assert.Greater(diff / n, 1e-4, "two kinds render the same sound");
                }

                seen.Add(w);
            }
        }

        [Test]
        public void Envelope_MatchesWebShape()
        {
            Assert.AreEqual(0.0001f, HitSynth.Envelope(0f, 0.005f, 0.1f, 0.6f), 1e-6f);
            Assert.AreEqual(0.6f, HitSynth.Envelope(0.005f, 0.005f, 0.1f, 0.6f), 1e-4f);
            Assert.Less(HitSynth.Envelope(0.05f, 0.005f, 0.1f, 0.6f), 0.6f);
            Assert.AreEqual(0f, HitSynth.Envelope(0.2f, 0.005f, 0.1f, 0.6f), 0f);
        }

        [Test]
        public void Bank_BuildsOneClipPerKind_AndReusesIt()
        {
            var bank = new HitSoundBank();
            var clips = new List<AudioClip>();
            try
            {
                foreach (HitSoundKind kind in Enum.GetValues(typeof(HitSoundKind)))
                {
                    AudioClip c = bank.Get(kind);
                    Assert.IsNotNull(c);
                    Assert.AreSame(c, bank.Get(kind));
                    Assert.AreEqual(HitSynth.SampleRate, c.frequency);
                    clips.Add(c);
                }
            }
            finally
            {
                foreach (AudioClip c in clips) if (c != null) UnityEngine.Object.DestroyImmediate(c);
            }
        }

        [Test]
        public void HurtDirection_VirtualSourceIsOnTheSideOfTheAttacker()
        {
            Vector3 listener = new Vector3(5f, 1.7f, 5f);
            Assert.IsTrue(HurtDirection.TryGetVirtualSource(listener, listener + new Vector3(30f, 0f, 0f), out Vector3 right));
            Assert.AreEqual(HurtDirection.VirtualDistance, Vector3.Distance(listener, right), 1e-4f);
            Assert.Greater(right.x, listener.x);
            Assert.AreEqual(listener.y, right.y, 1e-5f, "horizontal only");

            Assert.IsTrue(HurtDirection.TryGetVirtualSource(listener, listener + new Vector3(0f, 20f, -40f), out Vector3 behind));
            Assert.Less(behind.z, listener.z);
            Assert.AreEqual(listener.y, behind.y, 1e-5f, "height difference ignored");
        }

        [Test]
        public void HurtDirection_AttackerOnTopOfListener_Falls_Back_To_2D()
        {
            Vector3 listener = new Vector3(1f, 2f, 3f);
            Assert.IsFalse(HurtDirection.TryGetVirtualSource(listener, listener + new Vector3(0.01f, 5f, 0f), out _));
            Assert.IsTrue(HurtDirection.VirtualDistance < 1.5f, "must stay inside the engine's no-raycast radius");
        }

        [Test]
        public void ListenerPlacement_FirstPerson_UsesCamera_ThirdPerson_UsesHead()
        {
            Vector3 cam = new Vector3(0f, 2.5f, -3.4f);
            Vector3 feet = new Vector3(0f, 0f, 0f);
            Vector3 fp = ListenerPlacement.Position(true, false, true, cam, feet, 1.72f);
            Assert.AreEqual(cam, fp);

            Vector3 tp = ListenerPlacement.Position(false, false, true, cam, feet, 1.72f);
            Assert.AreEqual(new Vector3(0f, 1.72f, 0f), tp, "third person: head of the soldier, not the camera behind him");
        }

        [Test]
        public void ListenerPlacement_InVehicleOrNoBody_FallsBackToCamera()
        {
            Vector3 cam = new Vector3(3f, 4f, 5f);
            Assert.AreEqual(cam, ListenerPlacement.Position(false, true, true, cam, Vector3.zero, 1.7f));
            Assert.AreEqual(cam, ListenerPlacement.Position(false, false, false, cam, Vector3.zero, 1.7f));
        }

        [Test]
        public void ListenerPlacement_HeadHeight_FollowsStance()
        {
            const float sit = 1.05f, swim = 1.45f, prone = 0.38f, crouch = 1.2f, stand = 1.72f;
            Assert.AreEqual(stand, ListenerPlacement.HeadHeight(false, false, false, false, sit, swim, prone, crouch, stand));
            Assert.AreEqual(crouch, ListenerPlacement.HeadHeight(false, false, false, true, sit, swim, prone, crouch, stand));
            Assert.AreEqual(prone, ListenerPlacement.HeadHeight(false, false, true, false, sit, swim, prone, crouch, stand));
            Assert.AreEqual(swim, ListenerPlacement.HeadHeight(false, true, true, true, sit, swim, prone, crouch, stand));
            Assert.AreEqual(sit, ListenerPlacement.HeadHeight(true, true, true, true, sit, swim, prone, crouch, stand));
        }

        [Test]
        public void Engine_PlayHurt_PansTowardAttacker_AndPlaysHitFeedbackOn2DBus()
        {
            SampleLibrary library = Resources.Load<SampleLibrary>(AudioDefaults.SampleLibraryResourcePath);
            AudioMixer mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>("Assets/Audio/TenTides.mixer");
            Assert.IsNotNull(library);
            var go = new GameObject("TestHurtEngine");
            try
            {
                var engine = go.AddComponent<AudioEngine>();
                double now = 50.0;
                engine.Clock = () => now;
                engine.InitializeForTesting(library, mixer, new System.Random(3));
                engine.SetListener(Vector3.zero, Vector3.forward, Vector3.right, Vector3.up);

                Assert.IsTrue(engine.PlayHurt(new Vector3(40f, 0f, 0f), armor: false));
                AudioSource hurt = FindActive(engine, "Hit_Hurt");
                Assert.IsNotNull(hurt, "hurt clip must be on a pooled voice");
                Assert.Greater(hurt.panStereo, 0.3f, "attacker on the right -> right ear");
                Assert.AreEqual(1f, hurt.spatialBlend, 1e-4f, "directional, not 2D");

                int before = engine.Voices.Count;
                Assert.IsTrue(engine.PlayHurt(new Vector3(-40f, 0f, 0f), armor: true));
                Assert.AreEqual(before + 2, engine.Voices.Count, "armor adds the plate sound on top of the hurt thump");
                Assert.IsNotNull(FindActive(engine, "Hit_ArmorHit"));

                int voices = engine.Voices.Count;
                Assert.IsTrue(engine.PlayHitFeedback(HitSoundKind.Head));
                Assert.AreEqual(voices, engine.Voices.Count, "hit markers use the UI source, not the limited voice pool");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        private static AudioSource FindActive(AudioEngine engine, string clipName)
        {
            IReadOnlyList<AudioSource> pool = engine.GetPoolSources();
            for (int i = 0; i < pool.Count; i++)
            {
                AudioSource s = pool[i];
                if (s != null && s.gameObject.activeSelf && s.clip != null && s.clip.name == clipName) return s;
            }

            return null;
        }
    }
}
