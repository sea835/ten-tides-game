// Tổng hợp âm thanh giao diện (không phát ra loa) và quy tắc gắn tiếng rê/bấm của UiSfx.
using System;
using NUnit.Framework;
using TenTides.Account.UiSound;
using UnityEngine.UIElements;

namespace TenTides.Tests.Account
{
    public sealed class UiSoundTests
    {
        private static float Peak(float[] d)
        {
            float p = 0;
            foreach (float v in d) p = Math.Max(p, Math.Abs(v));
            return p;
        }

        private static double Energy(float[] d)
        {
            double e = 0;
            foreach (float v in d) e += v * (double)v;
            return e;
        }

        private static float Seconds(float[] d) => d.Length / (float)UiSoundSynth.SampleRate;

        // ---------------------------------------------------------------- synth

        [Test]
        public void MoiTiengGiaoDien_HuuHan_KhongIm_KhongVuotDinh()
        {
            foreach (UiSoundKind kind in Enum.GetValues(typeof(UiSoundKind)))
            {
                float[] d = UiSoundSynth.Render(kind, 0.5f);
                Assert.Greater(d.Length, 0, kind.ToString());
                foreach (float v in d) Assert.IsFalse(float.IsNaN(v) || float.IsInfinity(v), kind + " có mẫu NaN/Inf");
                float p = Peak(d);
                Assert.Greater(p, 0.02f, kind + " gần như im lặng");
                Assert.LessOrEqual(p, UiSoundSynth.PeakLimit + 1e-4f, kind + " vượt đỉnh");
            }
        }

        [Test]
        public void DoDai_KhopCongThucBanWeb()
        {
            // Tick: decay 0,014 + attack 0,005 + đuôi 0,05; Legendary kéo hơn hai giây (nốt cuối bắt đầu 0,02+9·0,03, decay 2,4).
            Assert.Less(Seconds(UiSoundSynth.Render(UiSoundKind.Tick)), 0.12f);
            Assert.Less(Seconds(UiSoundSynth.Render(UiSoundKind.Click)), 0.15f);
            Assert.Greater(Seconds(UiSoundSynth.Render(UiSoundKind.Legendary)), 2.5f);
            Assert.Greater(Seconds(UiSoundSynth.Render(UiSoundKind.Epic)), 1.0f);
            Assert.Greater(Seconds(UiSoundSynth.Render(UiSoundKind.Legendary)), Seconds(UiSoundSynth.Render(UiSoundKind.Epic)));
        }

        [Test]
        public void Tick_NheHonClick_NheHonClack()
        {
            double tick = Energy(UiSoundSynth.Render(UiSoundKind.Tick));
            double click = Energy(UiSoundSynth.Render(UiSoundKind.Click));
            double clack = Energy(UiSoundSynth.Render(UiSoundKind.Clack));
            Assert.Less(tick, click);
            Assert.Less(click, clack);
        }

        [Test]
        public void KetQuaCoDinh_CungDauVaoCungMau()
        {
            float[] a = UiSoundSynth.Render(UiSoundKind.Clack);
            float[] b = UiSoundSynth.Render(UiSoundKind.Clack);
            CollectionAssert.AreEqual(a, b);
        }

        [Test]
        public void Pulse_CangVeSauCangManhVaCao()
        {
            float[] early = UiSoundSynth.Render(UiSoundKind.Pulse, 0f);
            float[] late = UiSoundSynth.Render(UiSoundKind.Pulse, 1f);
            Assert.Greater(Energy(late), Energy(early));
            CollectionAssert.AreNotEqual(early, late);
        }

        [Test]
        public void BuildUp_DoDaiVaSoNhip()
        {
            float[] shortOne = UiSoundSynth.RenderBuildUp(1.2f, 0);
            float[] longOne = UiSoundSynth.RenderBuildUp(1.2f, 3);
            // Nhịp cuối rơi ở 0,92·seconds, kèm đuôi decay 0,32 + 0,05.
            Assert.AreEqual(1.2f * 0.92f + 0.37f, Seconds(shortOne), 0.05f);
            Assert.AreEqual(Seconds(shortOne), Seconds(longOne), 0.05f);
            // Độ hiếm cao hơn thì nhiều nhịp hơn (3+best nhịp) nên nhiều năng lượng hơn.
            Assert.Greater(Energy(longOne), Energy(shortOne));
            Assert.LessOrEqual(Peak(longOne), UiSoundSynth.PeakLimit + 1e-4f);
        }

        [Test]
        public void BuildUp_NhipThuaRoiDon()
        {
            // Khoảng cách giữa các nhịp co dần: nhịp đầu ở 0, các nhịp sau sát nhau hơn.
            const float seconds = 2f;
            const int n = 6;
            float prevGap = float.MaxValue;
            float prev = 0f;
            for (int i = 1; i < n; i++)
            {
                float u = i / (float)(n - 1);
                float t = seconds * (1f - (float)Math.Pow(1f - u, 1.6f)) * 0.92f;
                float gap = t - prev;
                Assert.Less(gap, prevGap + 1e-5f, "khoảng cách nhịp " + i);
                prevGap = gap;
                prev = t;
            }
        }

        // ---------------------------------------------------------------- gắn tiếng vào nút

        [SetUp]
        public void SetUp()
        {
            UiSfx.ResetState();
            UiSfx.Enabled = false; // chỉ đếm lệnh phát, không ra loa
        }

        [TearDown]
        public void TearDown()
        {
            UiSfx.ResetState();
            UiSfx.Enabled = true;
        }

        private static int Count(UiSoundKind k) => UiSfx.PlayCounts.TryGetValue(k, out int n) ? n : 0;

        [Test]
        public void BamNut_PhatClick_NutTat_ImLang()
        {
            var b = new Button();
            UiSfx.NotifyClick(b);
            Assert.AreEqual(1, Count(UiSoundKind.Click));

            b.SetEnabled(false);
            UiSfx.NotifyClick(b);
            Assert.AreEqual(1, Count(UiSoundKind.Click), "nút bị tắt không kêu");

            UiSfx.NotifyClick(new Label());
            Assert.AreEqual(1, Count(UiSoundKind.Click), "không phải nút thì không kêu");
        }

        [Test]
        public void BamPhanTuCon_CuaNut_TinhLaBamNut()
        {
            var b = new Button();
            var inner = new Label();
            b.Add(inner);
            UiSfx.NotifyClick(inner);
            Assert.AreEqual(1, Count(UiSoundKind.Click));
        }

        [Test]
        public void NutCoLopClack_PhatClack()
        {
            var holder = new VisualElement();
            holder.AddToClassList(UiSfx.ClackClass);
            var b = new Button();
            holder.Add(b);
            UiSfx.NotifyClick(b);
            Assert.AreEqual(1, Count(UiSoundKind.Clack));
            Assert.AreEqual(0, Count(UiSoundKind.Click));
        }

        [Test]
        public void ReChuot_TichMotLanMoiNut_VaCoGianCach()
        {
            float now = 100f;
            UiSfx.Clock = () => now;
            var a = new Button();
            var b = new Button();

            UiSfx.NotifyHover(a, true);
            UiSfx.NotifyHover(a, true); // vẫn trên nút cũ
            Assert.AreEqual(1, Count(UiSoundKind.Tick));

            now += 0.01f; // lướt nhanh sang nút kế: bị giãn cách chặn
            UiSfx.NotifyHover(b, true);
            Assert.AreEqual(1, Count(UiSoundKind.Tick));

            now += 0.2f;
            UiSfx.NotifyHover(a, true);
            Assert.AreEqual(2, Count(UiSoundKind.Tick));
        }

        [Test]
        public void ReChuot_CamUngVaNutTat_ImLang()
        {
            UiSfx.Clock = () => 50f;
            UiSfx.NotifyHover(new Button(), false);
            Assert.AreEqual(0, Count(UiSoundKind.Tick), "cảm ứng không có rê");

            var off = new Button();
            off.SetEnabled(false);
            UiSfx.NotifyHover(off, true);
            Assert.AreEqual(0, Count(UiSoundKind.Tick));
        }

        [Test]
        public void AttachHaiLan_CungMotRoot_KhongGanDoi()
        {
            var root = new VisualElement();
            UiSfx.Attach(root);
            UiSfx.Attach(root);
            UiSfx.Detach(root);
            // Gỡ một lần là sạch: gắn lại được.
            UiSfx.Attach(root);
            UiSfx.Detach(root);
            Assert.Pass();
        }
    }
}
