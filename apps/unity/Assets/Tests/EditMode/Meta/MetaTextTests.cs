// Bảng chuỗi meta (vi/en): đủ cột, khớp dữ liệu Core, đúng chỗ giữ {n}, và tệp chờ gộp Localization/pending/meta-ui.csv khớp bảng trong mã.
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using TenTides.Account.Meta;
using TenTides.Core.Meta;
using TenTides.EditorTools.Shots;
using UnityEngine;

namespace TenTides.Tests.Meta
{
    public sealed class MetaTextTests
    {
        [TearDown]
        public void TearDown() => MetaTestSupport.Cleanup();

        [Test]
        public void MoiChuoiCoDuViVaEnVaKhoaKhongLap()
        {
            var seen = new HashSet<string>();
            foreach (MetaText.Entry e in MetaText.All)
            {
                Assert.IsTrue(seen.Add(e.Key), "khoá lặp: " + e.Key);
                Assert.IsTrue(e.Key.StartsWith("meta.") || e.Key.StartsWith("common."), e.Key);
                Assert.IsNotEmpty(e.Vi, e.Key);
                Assert.IsNotEmpty(e.En, e.Key);
            }

            Assert.Greater(MetaText.All.Count, 150);
        }

        [Test]
        public void ChoGiuSoThamSoGiongNhauGiuaViVaEn()
        {
            var re = new Regex(@"\{\d+\}");
            foreach (MetaText.Entry e in MetaText.All)
            {
                var vi = new List<string>();
                var en = new List<string>();
                foreach (Match m in re.Matches(e.Vi)) vi.Add(m.Value);
                foreach (Match m in re.Matches(e.En)) en.Add(m.Value);
                vi.Sort();
                en.Sort();
                CollectionAssert.AreEqual(vi, en, e.Key);
            }
        }

        [Test]
        public void TiengVietKhopDuLieuCore()
        {
            foreach (SkinDef s in Skins.List) Assert.AreEqual(s.Name, MetaText.SkinName(s.Id), s.Id);
            foreach (CallingCardDef c in CallingCards.List) Assert.AreEqual(c.Name, MetaText.CardName(c), c.Id);
            foreach (EmblemDef e in Emblems.List) Assert.AreEqual(e.Name, MetaText.EmblemName(e), e.Id);
            foreach (SkinRarity r in SkinRarities.List) Assert.AreEqual(Rarity.Value[r].Name, MetaText.RarityName(r));
            foreach (XpKind k in new[] { XpKind.Kill, XpKind.Headshot, XpKind.Capture, XpKind.Resupply, XpKind.Repair, XpKind.Revive, XpKind.ShipDamage, XpKind.Sink })
                Assert.AreEqual(Xp.LabelOf(k), MetaText.XpLabel(k));
            foreach (RankGroup g in new[] { RankGroup.Enlisted, RankGroup.Nco, RankGroup.Warrant, RankGroup.Company, RankGroup.Field, RankGroup.General })
                Assert.AreEqual(RankGroupName.Of(g), MetaText.GroupName(g));
        }

        [Test]
        public void MoiMoKhoaDuocDichVaKhoaLaTraVeChinhKhoa()
        {
            foreach (CallingCardDef c in CallingCards.List)
            {
                MetaText.Language = "vi";
                Assert.AreEqual(Unlock.UnlockText(c.Unlock), MetaText.UnlockText(c.Unlock), c.Id);
                MetaText.Language = "en";
                Assert.AreNotEqual(Unlock.UnlockText(c.Unlock), MetaText.UnlockText(c.Unlock), c.Id);
            }

            Assert.AreEqual("meta.khong.co", MetaText.T("meta.khong.co"));
        }

        [Test]
        public void DoiNgonNguDoiChuoiVaDinhDang()
        {
            Assert.AreEqual("chắc chắn trong 6 lượt", MetaText.T("meta.gacha.pityLeft", 6));
            MetaText.Language = "en";
            Assert.AreEqual("guaranteed within 6 rolls", MetaText.T("meta.gacha.pityLeft", 6));
            Assert.AreEqual("Private First Class", MetaText.RankName(Ranks.RankDefOf(2)));
        }

        [Test]
        public void BangChinhKhopBangTrongMa()
        {
            // Chuỗi meta đã gộp vào strings.csv: mỗi dòng (khoá, vi, en) MetaText xuất ra phải có y nguyên trong bảng chính.
            string text = File.ReadAllText(Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Localization", "strings.csv")));
            string[] rows = MetaStringsExport.Build().Split('\n');
            for (int i = 1; i < rows.Length; i++)
            {
                string row = rows[i].TrimEnd('\r');
                if (row.Length == 0) continue;
                string prefix = row.Substring(0, row.LastIndexOf(',') + 1);
                StringAssert.Contains("\n" + prefix, text, "strings.csv lệch MetaText: " + prefix);
            }
        }

        [Test]
        public void KhoaDungDangManPhanMucVaKhongChuoiViTrungNhau()
        {
            var key = new Regex(@"^[a-z][a-zA-Z0-9]*(\.[a-z][a-zA-Z0-9]*){2}$");
            var vi = new Dictionary<string, string>();
            foreach (MetaText.Entry e in MetaText.All)
            {
                Assert.IsTrue(key.IsMatch(e.Key), "khoá sai dạng: " + e.Key);
                Assert.IsFalse(vi.ContainsKey(e.Vi), "chuỗi vi trùng: " + e.Key + " và " + (vi.ContainsKey(e.Vi) ? vi[e.Vi] : ""));
                vi[e.Vi] = e.Key;
            }
        }

        [Test]
        public void MoiKhoaMetaCoTrongBangChinh()
        {
            string main = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Localization", "strings.csv"));
            string text = File.ReadAllText(main);
            // Chuỗi meta đã gộp vào strings.csv: mọi khoá trong MetaText phải có ở đó.
            foreach (MetaText.Entry e in MetaText.All) StringAssert.Contains("\n" + e.Key + ",", text, e.Key);
        }
    }
}
