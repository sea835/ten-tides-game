// Nối meta vào sảnh: thẻ tên và ba nút trong bảng tài khoản, huy hiệu thay chữ cái ở ảnh đại diện, mở/đóng màn và quay về bảng tài khoản.
using NUnit.Framework;
using TenTides.Account;
using TenTides.Account.Meta;
using TenTides.Account.Meta.Gunsmith;
using TenTides.EditorTools.Shots;
using UnityEditor;
using UnityEngine.UIElements;

namespace TenTides.Tests.Meta
{
    public sealed class LobbyMetaTests
    {
        private FakeAccountServer _server;
        private AccountSession _session;
        private VisualElement _root;
        private AccountLobbyBinder _binder;

        [SetUp]
        public void SetUp()
        {
            GunsmithBootstrap.Unregister();
            _server = MetaTestSupport.Server();
            _session = _server.SignedInSession();
            var uxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/Lobby/Lobby.uxml");
            Assert.IsNotNull(uxml);
            _root = uxml.Instantiate();
            _binder = AccountLobbyBinder.Attach(_root, _root.Q<TextField>("name-input"), _session, autoStart: false);
            Assert.IsNotNull(_binder);
        }

        [TearDown]
        public void TearDown()
        {
            _binder.Dispose();
            GunsmithBootstrap.Unregister();
            MetaTestSupport.Cleanup();
        }

        [Test]
        public void BangTaiKhoanCoTheTenVaBaNut()
        {
            MetaLobbyBinder m = _binder.MetaBinder;
            Assert.IsNotNull(m);
            Assert.AreSame(m.Card, _root.Q<CallingCardElement>("meta-lobby-card"));
            Assert.AreEqual("kiro_demo", m.Card.PlayerName);
            Assert.AreEqual("officer", m.Card.CardId);
            Assert.IsNotNull(_root.Q<Button>("meta-open-gacha"));
            Assert.IsNotNull(_root.Q<Button>("meta-open-record"));
            Assert.IsNotNull(_root.Q<Button>("meta-open-gunsmith"));
            Assert.IsNotNull(_binder.Panel.ExtraSlot.Q<CallingCardElement>(), "nằm trong account-extra");
        }

        [Test]
        public void NutGunsmithAnKhiChuaDangKyAssemblyGunsmith()
        {
            MetaLobbyBinder m = _binder.MetaBinder;
            m.Refresh();
            Assert.AreEqual(DisplayStyle.None, m.GunsmithButton.style.display.value);
            m.OpenGunsmith();
            Assert.IsNull(m.GunsmithScreen);
            GunsmithBootstrap.Register();
            m.Refresh();
            Assert.AreEqual(DisplayStyle.Flex, m.GunsmithButton.style.display.value);
        }

        [Test]
        public void HuyHieuThayChuCaiDauCuaAnhDaiDien()
        {
            MetaLobbyBinder m = _binder.MetaBinder;
            Assert.AreEqual("crosshair", m.PanelEmblem.EmblemId);
            Assert.AreEqual(DisplayStyle.None, _root.Q<Label>("account-avatar").style.display.value);
            Assert.AreEqual("crosshair", m.ChipEmblem.EmblemId);

            _server.Emblem = "";
            _session.RefreshProfileAsync().Wait();
            Assert.AreEqual("", m.PanelEmblem.EmblemId);
            Assert.AreEqual(DisplayStyle.Flex, _root.Q<Label>("account-avatar").style.display.value);
        }

        [Test]
        public void MoManNhuongBangTaiKhoanDongManThiHienLai()
        {
            MetaLobbyBinder m = _binder.MetaBinder;
            _binder.Panel.Open();
            Assert.IsTrue(_binder.Panel.IsOpen);
            m.OpenGacha();
            Assert.IsFalse(_binder.Panel.IsOpen, "bảng tài khoản nhường chỗ");
            Assert.IsTrue(m.Gacha.IsOpen);
            Assert.AreSame(m.Gacha, m.Current);
            m.Gacha.Close();
            Assert.IsTrue(_binder.Panel.IsOpen, "về bảng tài khoản");
            Assert.IsNull(m.Current);

            m.OpenRecord();
            Assert.IsTrue(m.Record.IsOpen);
            m.Record.Close();
            Assert.IsTrue(_binder.Panel.IsOpen);
        }

        [Test]
        public void TheCapNhatKhiLuuTheMoi()
        {
            MetaLobbyBinder m = _binder.MetaBinder;
            m.Actions.EquipCardAsync("tide", "star").Wait();
            Assert.AreEqual("tide", m.Card.CardId);
            Assert.AreEqual("star", m.Card.EmblemId);
            Assert.AreEqual("star", m.PanelEmblem.EmblemId);
        }

        [Test]
        public void NutGocPhaiCapNhatXuSauKhiQuay()
        {
            _binder.MetaBinder.Actions.RollAsync(10).Wait();
            StringAssert.Contains("350", _root.Q<Label>("lobby-account-coins").text);
        }

        [Test]
        public void KhachKhongCoTheTenTrongBang()
        {
            var guestSession = new FakeAccountServer { AccountsEnabled = true }.NewSession();
            guestSession.InitAsync().Wait();
            var uxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/Lobby/Lobby.uxml");
            VisualElement root = uxml.Instantiate();
            using (AccountLobbyBinder b = AccountLobbyBinder.Attach(root, root.Q<TextField>("name-input"), guestSession, autoStart: false))
            {
                Assert.AreEqual(AccountStatus.Guest, guestSession.Status);
                // Khách: phần extra nằm trong khối đã đăng nhập (ẩn), thẻ chưa điền.
                Assert.AreEqual("", b.MetaBinder.Card.PlayerName);
                Assert.AreEqual(DisplayStyle.None, root.Q<VisualElement>("account-user-view").style.display.value);
            }
        }
    }
}
