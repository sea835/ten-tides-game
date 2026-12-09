using NUnit.Framework;
using TenTides.Audio;
using UnityEngine;

namespace TenTides.Tests.EditMode
{
    public sealed class ThunderAudioTests
    {
        private GameObject _go;

        [TearDown]
        public void TearDown()
        {
            if (_go != null) Object.DestroyImmediate(_go);
            _go = null;
        }

        [Test]
        public void SampleBank_HasThunderClips()
        {
            var bank = new SampleBank(new System.Random(1));
            Assert.IsTrue(bank.LoadFromResources());
            Assert.IsTrue(bank.HasGroup("one_thunder"), "SampleLibrary phải có nhóm one_thunder");
            Assert.IsNotNull(bank.Pick("one_thunder"));
        }

        [Test]
        public void AudioEngine_PlayThunder_AdmitsDelayedVoiceAt343Mps()
        {
            _go = new GameObject("AudioThunderTest");
            AudioEngine engine = _go.AddComponent<AudioEngine>();
            engine.SetListener(Vector3.zero, Vector3.forward, Vector3.right, Vector3.up);

            bool ok = engine.PlayThunder(new Vector3(0f, 25f, 686f), 686f, 1.0f);
            Assert.IsTrue(ok);
            Assert.GreaterOrEqual(engine.Voices.Count, 1);
        }
    }
}
