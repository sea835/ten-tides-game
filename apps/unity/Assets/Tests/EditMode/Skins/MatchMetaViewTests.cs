// Phần meta trong trận: bảng điểm cuối trận (thẻ MVP, phù hiệu quân hàm), băng rôn kẻ hạ mình, nút Kho Quân Nhu ở phòng chờ, bảng chuỗi.
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using TenTides.Account;
using TenTides.Account.Meta;
using TenTides.Account.Meta.Gunsmith;
using TenTides.Core.Protocol;
using TenTides.EditorTools.Shots;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace TenTides.Tests.SkinsInGame
{
    public sealed class MatchMetaViewTests
    {
        [TearDown]
        public void TearDown()
        {
            MetaText.Language = "vi";
            TenTides.Account.UiSound.UiSfx.ResetState();
            TenTides.Account.UiSound.UiSfx.Enabled = true;
        }

        [Test]
        public void BangDiemWarCoBaTheMvpVaPhuHieuQuanHam()
        {
            var host = new VisualElement();
            var view = new MatchSummaryView(host);
            view.Set(SkinsShots.SampleSummary(true, 0), "u2");
            Assert.AreEqual(3, view.MvpCards.Count);
            Assert.AreEqual(5, view.RowCount);
            Assert.AreEqual(3, view.BadgeCount, "ba người có tài khoản có quân hàm; máy và khách thì không");
            CallingCardElement kills = host.Q<CallingCardElement>("mvp-card-kills");
            Assert.AreEqual("Hải Đăng", kills.PlayerName);
            Assert.AreEqual(22, kills.Rank);
            Assert.AreEqual("steel-rain", kills.CardId);
            Assert.AreEqual("wings", kills.EmblemId);
            Assert.IsNotNull(host.Q("mvp-row-u2"));
            Assert.IsTrue(host.Q("mvp-row-u2").ClassListContains("me"), "tô dòng của mình");
        }

        [Test]
        public void BangDiemSoloKhongCoMvpCuDiemVaBotTrongMayThanhMay()
        {
            var host = new VisualElement();
            var view = new MatchSummaryView(host);
            view.Set(SkinsShots.SampleSummary(false, 0), "u1");
            Assert.IsNull(host.Q("mvp-captures"));
            Assert.AreEqual(2, view.MvpCards.Count);
            var msg = SkinsShots.SampleSummary(false, 0);
            Assert.AreEqual("Bot Alpha", MatchSummaryView.CleanName(msg.rows[2].name));
            Assert.AreEqual("Hải Đăng", MatchSummaryView.CleanName("Hải Đăng"));
            Assert.AreEqual("", MatchSummaryView.CleanName(null));
        }

        [Test]
        public void ChienTruongDongNguoiThuGonMuoiHaiDongCongDongCuaMinh()
        {
            var host = new VisualElement();
            var view = new MatchSummaryView(host);
            view.Set(SkinsShots.SampleSummary(true, 40), "ai49");
            Assert.AreEqual(MatchSummaryView.RowLimit + 1, view.RowCount);
            Assert.IsNotNull(host.Q("mvp-row-ai49"));
            Button more = host.Q<Button>("mvp-more");
            Assert.IsNotNull(more);
            Assert.AreEqual("Xem cả 45 người", more.text);
            view.SetShowAll(true);
            Assert.AreEqual(45, view.RowCount);
            Assert.AreEqual("Thu gọn", host.Q<Button>("mvp-more").text);
            MetaText.Language = "en";
            view.Set(SkinsShots.SampleSummary(true, 40), "u1");
            Assert.AreEqual("Collapse", host.Q<Button>("mvp-more").text);
        }

        [Test]
        public void BangRonKeHaMinhHienTheVaTraLaiChu()
        {
            var banner = new VisualElement();
            var kicker = new Label("BẠN BỊ HẠ BỞI");
            var name = new Label("x");
            var sub = new Label("y");
            banner.Add(kicker);
            banner.Add(name);
            banner.Add(sub);
            var view = new KillerCardView(banner, kicker, name, sub);
            Assert.IsFalse(view.Showing);
            Assert.AreEqual(DisplayStyle.None, view.Card.style.display.value);

            view.Show("BẠN BỊ HẠ BỞI", "Hải Đăng", 22, "steel-rain", "wings", "M416 · Thượng Tá I");
            Assert.IsTrue(view.Showing);
            Assert.AreEqual(DisplayStyle.Flex, view.Card.style.display.value);
            Assert.AreEqual(DisplayStyle.None, kicker.style.display.value);
            Assert.AreEqual("Hải Đăng", view.Card.PlayerName);
            Assert.AreEqual(22, view.Card.Rank);
            Assert.AreEqual("BẠN BỊ HẠ BỞI", view.Card.Kicker);

            view.Show("BẠN BỊ HẠ BỞI", "Khách 1", 0, "", "", "AKM");
            Assert.AreEqual(0, view.Card.Rank, "khách không có phù hiệu");

            view.Hide();
            Assert.IsFalse(view.Showing);
            Assert.AreEqual(DisplayStyle.None, view.Card.style.display.value);
            Assert.AreNotEqual(DisplayStyle.None, kicker.style.display.value, "trả lại ba dòng chữ");
        }

        [Test]
        public void DongPhuGhepTenQuanHamKhongLap()
        {
            Assert.AreEqual("M416 · phát vào đầu", KillerCardView.SubLine("M416 · phát vào đầu", 0));
            string withRank = KillerCardView.SubLine("M416", 22);
            StringAssert.StartsWith("M416 · ", withRank);
            Assert.AreEqual(withRank, KillerCardView.SubLine(withRank, 22), "đã có tên quân hàm thì không thêm lần nữa");
            Assert.AreEqual("", KillerCardView.SubLine(null, 0));
        }

        [Test]
        public void SanhPhongChoCoNutKhoQuanNhuMoGunsmith()
        {
            GunsmithBootstrap.Unregister();
            FakeAccountServer server = MetaTestSupport_Server();
            AccountSession session = server.SignedInSession();
            var uxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/Lobby/Lobby.uxml");
            VisualElement root = uxml.Instantiate();
            using (AccountLobbyBinder binder = AccountLobbyBinder.Attach(root, root.Q<TextField>("name-input"), session, autoStart: false))
            {
                MetaLobbyBinder m = binder.MetaBinder;
                Assert.IsNotNull(m.RoomArmoryButton);
                Assert.AreSame(root.Q("player-list").parent, m.RoomArmoryButton.parent, "dưới danh sách người chơi như cc-armory ở web");
                Assert.AreEqual(DisplayStyle.None, m.RoomArmoryButton.style.display.value, "chưa đăng ký Gunsmith thì ẩn");
                GunsmithBootstrap.Register();
                m.Refresh();
                Assert.AreEqual(DisplayStyle.Flex, m.RoomArmoryButton.style.display.value);
                StringAssert.Contains("Kho Quân Nhu", m.RoomArmoryButton.Q<Label>().text);
                Assert.IsNull(m.GunsmithScreen);
                m.OpenGunsmith();
                Assert.IsNotNull(m.GunsmithScreen);
            }

            GunsmithBootstrap.Unregister();
        }

        private static FakeAccountServer MetaTestSupport_Server()
        {
            TenTides.Account.UiSound.UiSfx.Enabled = false;
            TenTides.Account.UiSound.UiSfx.ResetState();
            return FakeAccountServer.Sample();
        }

        // ---------------------------------------------------------------- bảng chuỗi

        private static string LocDir => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Localization"));

        [Test]
        public void MoiChuoiCoViVaEnVaKhoaDungDang()
        {
            var key = new System.Text.RegularExpressions.Regex(@"^[a-z][a-zA-Z0-9]*(\.[a-z][a-zA-Z0-9]*){2}$");
            var seen = new HashSet<string>();
            foreach (InMatchText.Entry e in InMatchText.All)
            {
                Assert.IsTrue(seen.Add(e.Key), "khoá lặp " + e.Key);
                Assert.IsTrue(key.IsMatch(e.Key), e.Key);
                Assert.IsNotEmpty(e.Vi, e.Key);
                Assert.IsNotEmpty(e.En, e.Key);
            }

            MetaText.Language = "en";
            Assert.AreEqual("Collapse", InMatchText.T("match.summary.collapse"));
            Assert.AreEqual("12 kills", InMatchText.T("hud.battle.kills", 12));
            Assert.AreEqual("khoa.la.a", InMatchText.T("khoa.la.a"));
        }

        [Test]
        public void ChuoiDungLaiKhopStringsCsvVaChuoiMoiNamTrongPending()
        {
            // Trước khi gộp, chuỗi mới nằm ở pending/skins-ingame.csv; người gộp nhập vào strings.csv rồi xoá pending.
            // Test chấp nhận cả hai trạng thái: chuỗi mới ở pending (nếu tệp còn) hoặc đã ở strings.csv với đúng nguồn.
            string main = File.ReadAllText(Path.Combine(LocDir, "strings.csv"));
            string pendingPath = Path.Combine(LocDir, "pending", "skins-ingame.csv");
            bool hasPending = File.Exists(pendingPath);
            string pending = hasPending ? File.ReadAllText(pendingPath) : "";
            if (hasPending)
            {
                string[] header = pending.Split('\n')[0].TrimEnd('\r').Split(',');
                CollectionAssert.AreEqual(new[] { "key", "vi", "en", "source" }, header);
            }
            int fresh = 0;
            foreach (InMatchText.Entry e in InMatchText.All)
            {
                string line = "\n" + e.Key + "," + SkinsStringsExport.Csv(e.Vi) + "," + SkinsStringsExport.Csv(e.En) + ",";
                if (e.Reused)
                {
                    StringAssert.Contains(line, main, "chuỗi dùng lại phải có y nguyên trong strings.csv: " + e.Key);
                    StringAssert.DoesNotContain("\n" + e.Key + ",", "\n" + pending, "chuỗi dùng lại không vào pending: " + e.Key);
                }
                else
                {
                    fresh++;
                    string full = line + InMatchText.SourceFile + ":" + e.Line;
                    string pair = line.Substring(line.IndexOf(',') + 1);
                    if (hasPending)
                    {
                        StringAssert.Contains(full, "\n" + pending, "pending lệch InMatchText: " + e.Key);
                        StringAssert.DoesNotContain("\n" + e.Key + ",", main, "khoá mới đã có trong strings.csv: " + e.Key);
                        StringAssert.DoesNotContain(pair, main, "cặp vi+en đã có khoá khác, hãy dùng lại khoá cũ: " + e.Key);
                    }
                    else
                    {
                        StringAssert.Contains(full, main, "strings.csv lệch InMatchText: " + e.Key);
                        string cell = line.Substring(line.IndexOf(','));
                        int first = main.IndexOf(cell, System.StringComparison.Ordinal);
                        Assert.AreEqual(first, main.LastIndexOf(cell, System.StringComparison.Ordinal),
                            "cặp vi+en có nhiều khoá, hãy dùng lại khoá cũ: " + e.Key);
                    }
                }
            }

            Assert.Greater(fresh, 10);
            if (hasPending) Assert.AreEqual(fresh + 1, pending.TrimEnd().Split('\n').Length, "pending không có dòng thừa");
        }
    }
}
