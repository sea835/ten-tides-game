using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using TenTides.Localization;
using UnityEngine;
using UnityEngine.UIElements;

namespace TenTides.Tests.PerfGc2
{
    /// <summary>LocalizationRuntime: không duyệt cả cây UI mỗi khung; vẫn dịch chữ mới do mã gán trong chính khung đó.</summary>
    public sealed class LocalizationGcTests
    {
        private string _lang;
        private GameObject _go;
        private LocalizationRuntime _rt;
        private VisualElement _root;
        private Label _close;
        private Label _heal;

        [SetUp]
        public void SetUp()
        {
            _lang = Loc.Language;
            var list = new List<LocEntry>
            {
                new LocEntry("t.gc.close", "Đóng", "Close", "x:1"),
                new LocEntry("t.gc.heal", "Hồi máu", "Heal", "x:2"),
                new LocEntry("t.gc.ok", "Đồng ý", "OK", "x:3"),
            };
            Loc.UseTable(LocalizationTable.Create(list));
            Loc.SetLanguage("en", persist: false);

            _go = new GameObject("LocalizationGc");
            _rt = _go.AddComponent<LocalizationRuntime>();
            // EditMode không gọi OnEnable: móc sự kiện đổi ngôn ngữ bằng tay như lúc chạy.
            typeof(LocalizationRuntime).GetMethod("OnEnable", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(_rt, null);

            _root = new VisualElement();
            _close = new Label("Đóng");
            _heal = new Label("Hồi máu");
            _root.Add(_close);
            _root.Add(_heal);
            for (int i = 0; i < 60; i++) _root.Add(new Label("Không có trong bảng " + i));
            _rt.TrackRoot(_root);
        }

        [TearDown]
        public void TearDown()
        {
            typeof(LocalizationRuntime).GetMethod("OnDisable", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(_rt, null);
            Object.DestroyImmediate(_go);
            Loc.SetLanguage(_lang, persist: false);
            Loc.UseTable(null);
        }

        [Test]
        public void FirstTick_TranslatesTree_AndWatchesAllLabels()
        {
            _rt.Tick(0f);
            Assert.AreEqual("Close", _close.text);
            Assert.AreEqual("Heal", _heal.text);
            Assert.AreEqual(1, _rt.FullScans);
            Assert.AreEqual(62, _rt.WatchedTexts);
        }

        [Test]
        public void UnchangedTree_NoFullScan_BetweenSweeps()
        {
            _rt.Tick(0f);
            int scans = _rt.FullScans;
            // 8 khung liên tiếp trong 80 ms (< SweepInterval 100 ms): chỉ so chuỗi, không duyệt cây.
            for (int i = 1; i <= 8; i++) _rt.Tick(i * 0.01f);
            Assert.AreEqual(scans, _rt.FullScans, "cây không đổi mà vẫn duyệt cả cây");
        }

        [Test]
        public void UnchangedTree_Ticks_ZeroAllocations()
        {
            _rt.Tick(0f);
            float t = 0f;
            int total = 0;
            for (int i = 0; i < 40; i++)
            {
                t += 0.002f; // 80 ms tổng < SweepInterval và < DocPollInterval
                float now = t;
                total += GcMeter.Count(() => _rt.Tick(now));
            }
            Assert.AreEqual(0, total, "LocalizationRuntime.Tick cấp phát khi cây không đổi");
        }

        [Test]
        public void LabelReassignedByCode_IsTranslatedInTheSameTick_WithoutFullScan()
        {
            _rt.Tick(0f);
            int scans = _rt.FullScans;
            _close.text = "Hồi máu"; // mã HUD gán lại chữ tiếng Việt
            _rt.Tick(0.016f);
            Assert.AreEqual("Heal", _close.text, "chữ mới phải được dịch ngay trong khung đó (không đợi lưới an toàn)");
            Assert.AreEqual(scans, _rt.FullScans);
            Assert.AreEqual(1, _rt.LabelRetranslations);
        }

        [Test]
        public void LanguageChange_ForcesFullScans_AndRestoresVietnamese()
        {
            _rt.Tick(0f);
            int scans = _rt.FullScans;
            Loc.SetLanguage("vi", persist: false);
            _rt.Tick(0.016f);
            Assert.Greater(_rt.FullScans, scans, "đổi ngôn ngữ phải duyệt lại cả cây");
            Assert.AreEqual("Đóng", _close.text);
            Assert.AreEqual("Hồi máu", _heal.text);
            Loc.SetLanguage("en", persist: false);
            for (int i = 0; i < 6; i++) _rt.Tick(0.03f + i * 0.001f);
            Assert.AreEqual("Close", _close.text);
        }

        [Test]
        public void MarkDirty_AndSweepInterval_TriggerFullScan()
        {
            _rt.Tick(0f);
            int scans = _rt.FullScans;
            var late = new Label("Đóng");
            _root.Add(late); // phần tử thêm vào cây: không có sự kiện nào lên rễ
            _rt.Tick(0.02f);
            Assert.AreEqual(scans, _rt.FullScans);
            Assert.AreEqual("Đóng", late.text, "chưa tới lưới an toàn nên chưa quét: nhãn mới còn nguyên");
            _rt.MarkDirty();
            _rt.Tick(0.03f);
            Assert.AreEqual(scans + 1, _rt.FullScans);
            Assert.AreEqual("Close", late.text);

            var later = new Label("Hồi máu");
            _root.Add(later);
            _rt.Tick(0.03f + LocalizationRuntime.SweepInterval + 0.001f);
            Assert.AreEqual("Heal", later.text, "lưới an toàn phải bắt phần tử thêm sau cùng");
        }
    }
}
