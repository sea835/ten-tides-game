using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using TenTides.Audio;
using TenTides.Audio.Detail;
using TenTides.Audio.Footsteps;
using TenTides.Audio.Lab;
using TenTides.Core.Audio;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;

namespace TenTides.Tests.EditMode.Glue
{
    /// <summary>GLUE 1: các trang con của AudioLab (dữ liệu thuần + phát qua AudioEngine thật trong EditMode).</summary>
    public sealed class AudioLabPagesTests
    {
        private const string MixerAssetPath = "Assets/Audio/TenTides.mixer";

        private GameObject _go;
        private AudioEngine _engine;
        private AudioLabController _lab;
        private double _now = 500.0;

        [SetUp]
        public void SetUp()
        {
            SampleLibrary library = Resources.Load<SampleLibrary>(AudioDefaults.SampleLibraryResourcePath);
            AudioMixer mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerAssetPath);
            Assert.IsNotNull(library);
            _go = new GameObject("GlueLab");
            _engine = _go.AddComponent<AudioEngine>();
            _engine.Clock = () => _now;
            _engine.InitializeForTesting(library, mixer, new System.Random(11));
            _engine.SetWorldProbe(null);
            _engine.SetListener(Vector3.zero, Vector3.forward, Vector3.right, Vector3.up);
            _lab = _go.AddComponent<AudioLabController>();
            typeof(AudioLabController).GetField("audioEngine", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(_lab, _engine);
            _lab.SetListenPoint(0, 0); // 10 m phía trước: trong tầm nghe của mọi nhóm
        }

        [TearDown]
        public void TearDown()
        {
            if (_go != null) Object.DestroyImmediate(_go);
            _go = null;
        }

        private void Advance(double seconds)
        {
            _now += seconds;
            _engine.Tick(_now, (float)seconds);
        }

        [Test]
        public void Pages_CoverEnum_AndEveryItemAxisIsValid()
        {
            Assert.AreEqual(System.Enum.GetValues(typeof(LabPage)).Length, AudioLabPages.PageCount);
            foreach (LabPage page in System.Enum.GetValues(typeof(LabPage)))
            {
                Assert.IsFalse(string.IsNullOrEmpty(AudioLabPages.NameOf(page)), page.ToString());
                for (int axis = 0; axis < AudioLabPages.AxisCount; axis++)
                {
                    string[] values = AudioLabPages.Axis(page, axis);
                    Assert.GreaterOrEqual(values.Length, 1, page + "/" + axis);
                    foreach (string v in values) Assert.IsFalse(string.IsNullOrEmpty(v), page + "/" + axis);
                }

                if (page != LabPage.Main)
                {
                    Assert.LessOrEqual(AudioLabPages.Axis(page, 0).Length, AudioLabPages.MaxItems, page.ToString());
                    Assert.Greater(AudioLabPages.Axis(page, 0).Length, 1, page + " phải có nhiều mục để nghe");
                }
            }
        }

        [Test]
        public void ItemKeys_AreUniqueAndMatchTheNumberRow()
        {
            var labels = new HashSet<string>();
            for (int i = 0; i < AudioLabPages.MaxItems; i++) Assert.IsTrue(labels.Add(AudioLabPages.ItemKeyLabel(i)), "trùng nhãn mục " + i);
            Assert.AreEqual("1", AudioLabPages.ItemKeyLabel(0));
            Assert.AreEqual("0", AudioLabPages.ItemKeyLabel(9));
            Assert.AreEqual("⇧1", AudioLabPages.ItemKeyLabel(10));
            Assert.AreEqual("⇧0", AudioLabPages.ItemKeyLabel(19));
            Assert.AreEqual("", AudioLabPages.ItemKeyLabel(20));

            Assert.AreEqual(0, AudioLabPages.ItemFromKey(KeyCode.Alpha1, false));
            Assert.AreEqual(8, AudioLabPages.ItemFromKey(KeyCode.Alpha9, false));
            Assert.AreEqual(9, AudioLabPages.ItemFromKey(KeyCode.Alpha0, false));
            Assert.AreEqual(10, AudioLabPages.ItemFromKey(KeyCode.Alpha1, true));
            Assert.AreEqual(19, AudioLabPages.ItemFromKey(KeyCode.Alpha0, true));
            Assert.AreEqual(-1, AudioLabPages.ItemFromKey(KeyCode.P, false));
        }

        [Test]
        public void Axes_MatchTheirSourceEnumsAndCatalogs()
        {
            CollectionAssert.AreEqual(AudioLabCatalog.VehicleVariants, AudioLabPages.Axis(LabPage.Vehicle, 0));
            Assert.AreEqual(System.Enum.GetValues(typeof(FootstepKind)).Length, AudioLabPages.Axis(LabPage.Footstep, 0).Length);
            Assert.AreEqual(System.Enum.GetValues(typeof(FootstepSurface)).Length, AudioLabPages.Axis(LabPage.Footstep, 1).Length);
            Assert.AreEqual(System.Enum.GetValues(typeof(FootstepRelation)).Length, AudioLabPages.Axis(LabPage.Footstep, 2).Length);
            Assert.AreEqual(System.Enum.GetValues(typeof(DetailSurface)).Length, AudioLabPages.Axis(LabPage.Crumble, 1).Length);
            Assert.AreEqual(DetailSynth.WreckCreakVariants, AudioLabPages.Axis(LabPage.Wreck, 0).Length);
            Assert.AreEqual(5, AudioLabPages.Axis(LabPage.Streak, 0).Length, "chuỗi hạ bậc 1–5");
            CollectionAssert.AreEqual(AudioLabCatalog.AmbienceMoments, AudioLabPages.Axis(LabPage.Ambience, 0));
            CollectionAssert.AreEqual(AudioLabCatalog.AmbienceMaps, AudioLabPages.Axis(LabPage.Ambience, 1));
            Assert.AreEqual(AudioLabPages.FoleyKinds.Length + AudioLabPages.FullReloads.Length, AudioLabPages.Axis(LabPage.Reload, 0).Length);
            Assert.AreEqual(System.Enum.GetValues(typeof(GunFoleyKind)).Length, AudioLabPages.FoleyKinds.Length, "đủ mọi pha thao tác súng");
        }

        [Test]
        public void FullReloads_ProduceEventsFromTheCoreSchedule()
        {
            var buf = new GunFoleyEvent[GunSoundFoley.MaxEvents];
            foreach (AudioLabPages.FullReload r in AudioLabPages.FullReloads)
            {
                int n = GunSoundFoley.Reload(r.Class, r.Seconds, r.Shells, r.Flip, r.ReloadBase, r.ShellTime, buf);
                Assert.Greater(n, 0, r.Name);
            }
        }

        [Test]
        public void PageNavigation_WrapsAndSelectionIsKeptPerPage()
        {
            Assert.AreEqual(LabPage.Main, _lab.Page);
            _lab.SetPage(LabPage.Wreck);
            Assert.AreEqual(LabPage.Wreck, _lab.Page);
            _lab.SelectAndPlay(LabPage.Streak, 3);
            Assert.AreEqual(3, _lab.SelectionOf(LabPage.Streak, 0));
            _lab.SelectAndPlay(LabPage.Vehicle, 99); // quay vòng, không ném lỗi
            Assert.GreaterOrEqual(_lab.SelectionOf(LabPage.Vehicle, 0), 0);
            Assert.AreEqual(3, _lab.SelectionOf(LabPage.Streak, 0), "mỗi trang nhớ lựa chọn riêng");
        }

        [Test]
        public void VehiclePage_EveryVariantPlays()
        {
            for (int i = 0; i < AudioLabCatalog.VehicleVariants.Length; i++)
            {
                _lab.SelectAndPlay(LabPage.Vehicle, i);
                Assert.IsTrue(_lab.LastPlayedOk, AudioLabCatalog.VehicleVariants[i] + ": " + _lab.LastPlayed);
                Advance(0.05);
            }
        }

        [Test]
        public void ReloadPage_EveryPhaseAndFullReload_ForSelfAndOthers()
        {
            int count = AudioLabPages.Axis(LabPage.Reload, 0).Length;
            for (int who = 0; who < 2; who++)
            {
                for (int i = 0; i < count; i++)
                {
                    _lab.SelectAndPlay(LabPage.Reload, i);
                    while (_lab.SelectionOf(LabPage.Reload, 1) != who) PressV();
                    _lab.SelectAndPlay(LabPage.Reload, i);
                    Assert.IsTrue(_lab.LastPlayedOk, i + "/" + who + ": " + _lab.LastPlayed);
                    Advance(0.2);
                }
            }
        }

        [Test]
        public void FootstepPage_EveryKindOnEverySurface_ForEveryRelation()
        {
            _lab.SetPage(LabPage.Footstep);
            int kinds = AudioLabPages.Axis(LabPage.Footstep, 0).Length;
            for (int rel = 0; rel < 3; rel++)
            {
                for (int surface = 0; surface < 8; surface++)
                {
                    for (int kind = 0; kind < kinds; kind++)
                    {
                        _lab.SelectAndPlay(LabPage.Footstep, kind);
                        PressUntil(LabPage.Footstep, 1, surface);
                        PressUntil(LabPage.Footstep, 2, rel);
                        _lab.SelectAndPlay(LabPage.Footstep, kind);
                        Assert.IsTrue(_lab.LastPlayedOk, kind + "/" + surface + "/" + rel + ": " + _lab.LastPlayed);
                        Advance(1.0); // qua hạn mức "8 người gần nhất" và voice cũ
                    }
                }
            }
        }

        [Test]
        public void StreakCrumbleAndWreckPages_PlayEveryItem()
        {
            foreach (LabPage page in new[] { LabPage.Streak, LabPage.Crumble, LabPage.Wreck })
            {
                int items = AudioLabPages.Axis(page, 0).Length;
                for (int i = 0; i < items; i++)
                {
                    _lab.SelectAndPlay(page, i);
                    Assert.IsTrue(_lab.LastPlayedOk, page + "/" + i + ": " + _lab.LastPlayed);
                    Advance(0.1);
                }
            }
        }

        [Test]
        public void AmbiencePage_StartsOnSelect_AndStopsWhenLeavingThePage()
        {
            _lab.SelectAndPlay(LabPage.Ambience, 3); // mưa bão
            Assert.IsTrue(_lab.AmbienceRunning);
            Assert.IsTrue(_lab.LastPlayedOk, _lab.LastPlayed);
            _lab.SelectAndPlay(LabPage.Ambience, 0);
            Assert.IsTrue(_lab.AmbienceRunning);
            _lab.SetPage(LabPage.Main);
            Assert.IsFalse(_lab.AmbienceRunning);
        }

        // Giả lập phím V (trục 1) bằng cách gọi hàm xử lý phím qua phản chiếu: không cần sự kiện OnGUI.
        private void PressV()
        {
            MethodInfo m = typeof(AudioLabController).GetMethod("HandlePageKey", BindingFlags.NonPublic | BindingFlags.Instance);
            m.Invoke(_lab, new object[] { KeyCode.V });
        }

        private void PressR()
        {
            MethodInfo m = typeof(AudioLabController).GetMethod("HandlePageKey", BindingFlags.NonPublic | BindingFlags.Instance);
            m.Invoke(_lab, new object[] { KeyCode.R });
        }

        private void PressUntil(LabPage page, int axis, int want)
        {
            for (int guard = 0; guard < 16 && _lab.SelectionOf(page, axis) != want; guard++)
            {
                if (axis == 1) PressV();
                else PressR();
            }

            Assert.AreEqual(want, _lab.SelectionOf(page, axis));
        }
    }
}
