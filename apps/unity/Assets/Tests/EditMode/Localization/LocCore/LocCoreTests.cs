using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using TenTides.CommsView;
using TenTides.Core.Comms;
using TenTides.Core.Destruction;
using TenTides.Core.Gadgets;
using TenTides.Core.Naval;
using TenTides.Core.Weapons;
using TenTides.DestructionView;
using TenTides.EditorTools.Localization;
using TenTides.Game;
using TenTides.Localization;
using TenTides.NavalView;
using TenTides.UI;
using TenTides.UI.Battle;
using TenTides.VehiclesView;
using TenTides.Weapons;
using UnityEngine;

namespace TenTides.Tests.EditMode.Localization
{
    /// <summary>
    /// LOC-CORE: chuỗi trong trận (khí tài, tàu, chuỗi hạ gục, bộ đàm/dấu, gợi ý xe, cửa hàng mua) phải hết tiếng Việt khi ngôn ngữ = en.
    /// Mỗi chuỗi lấy qua đúng hàm view đang dùng (hàm private gọi bằng reflection). Không có TS tương ứng (bản web không có bản dịch).
    /// Bảng nạp = strings.csv + pending/*.csv như người gộp sẽ dựng (không phụ thuộc asset đã dựng lại hay chưa).
    /// </summary>
    public class LocCoreTests
    {
        private string _lang;

        [SetUp]
        public void SetUp()
        {
            _lang = Loc.Language;
            Loc.UseTable(LocalizationTable.Create(LocalizationTableBuilder.ReadAll(out _)));
            Loc.SetLanguage(Loc.En, persist: false);
        }

        [TearDown]
        public void TearDown()
        {
            Loc.SetLanguage(_lang, persist: false);
            Loc.UseTable(null);
        }

        private static void NotVi(string s, string what)
        {
            Assert.IsFalse(Loc.LooksVietnamese(s), what + " còn tiếng Việt ở en: \"" + s + "\"");
        }

        // ---------------------------------------------------------------- khí tài, lớp lính

        [Test]
        public void Gadgets_NameAndInfo_AreEnglish()
        {
            foreach (string id in GadgetCatalog.GadgetIdList)
            {
                GadgetDef g = GadgetCatalog.Get(id);
                NotVi(Loc.Tr(g.Name), "tên khí tài " + id);
                NotVi(Loc.Tr(g.Info), "mô tả khí tài " + id);
            }

            Assert.AreEqual("Adrenaline syringe", Loc.Tr(GadgetCatalog.Get("syringe").Name));
            Assert.AreEqual("M203 grenade launcher", Loc.Tr(GadgetCatalog.Get("m203").Name));
        }

        [Test]
        public void SoldierClasses_ViewTexts_AreEnglish()
        {
            foreach (string cls in ClassCatalog.SoldierClassIds)
            {
                NotVi(MatchRules.ClassName(cls), "tên lớp " + cls);
                NotVi(Loc.Tr(ClassCatalog.Get(cls).Info), "mô tả lớp " + cls);
            }

            foreach (string role in new[] { "rifle", "sniper", "support", "antitank", "tanker" })
            {
                NotVi(MatchRules.RoleName(role), "vai trò " + role);
                NotVi(MatchRules.RoleInfo(role), "mô tả vai trò " + role);
            }
        }

        [Test]
        public void MatchRules_Texts_AreEnglish()
        {
            NotVi(MatchRules.SideName(MatchRules.TeamBlue), "phe xanh");
            NotVi(MatchRules.SideName(MatchRules.TeamRed), "phe đỏ");
            foreach (string mode in new[] { MatchRules.ModeSolo, MatchRules.ModeWar, "squad", "naval" }) NotVi(MatchRules.ModeName(mode), "chế độ " + mode);
            NotVi(MatchRules.KillsText(3), "số hạ gục");
            NotVi(MatchRules.StatusText(true), "còn sống");
            NotVi(MatchRules.StatusText(false), "đã gục");
            NotVi(MatchRules.WinnerText("", null), "không ai thắng");
            NotVi(MatchRules.WinnerText(MatchRules.TeamBlue, null), "phe thắng");
            NotVi(MatchRules.WinnerText("p1", id => "Alice"), "người thắng");
            foreach (string kind in new[] { "kills", "captures", "support" }) NotVi(MatchRules.MvpKindText(kind), "MVP " + kind);
            foreach (string w in new[] { "zone", "mine", "frag", "tank" }) NotVi(MatchRules.SpecialWeaponLabel(w), "vũ khí đặc biệt " + w);
        }

        // ---------------------------------------------------------------- tàu

        [Test]
        public void Naval_Ships_PartsRolesAndWeapons_AreEnglish()
        {
            foreach (string id in new[] { "battleship", "destroyer", "cruiser", "carrier", "submarine" })
            {
                ShipClass ship = NavalShips.Get(id);
                NotVi(Loc.Tr(ship.Name), "tên tàu " + id);
                NotVi(Loc.Tr(ship.Brief), "mô tả tàu " + id);
                foreach (ShipPart part in ship.Parts) NotVi(NavalUtils.PartName(part), "bộ phận " + id + "/" + part.Id);
                foreach (ShipRole role in ship.Roles)
                {
                    NotVi(Loc.Tr(role.Name), "vị trí " + id + "/" + role.Role);
                    NotVi(Loc.Tr(role.Brief), "lời nhắc vị trí " + id + "/" + role.Role);
                }
            }

            foreach (KeyValuePair<string, NavalWeapon> kv in NavalWeapons.All) NotVi(Loc.Tr(kv.Value.Name), "vũ khí tàu " + kv.Key);
            foreach (string w in new[] { "bbGun", "ddGun", "aa", "torpedo", "gtorpedo", "missile", "depth", "decoy" }) NotVi(NavalUtils.WeaponDisplayName(w), "vũ khí " + w);
            foreach (string team in new[] { "blue", "red", "" }) NotVi(NavalUtils.TeamSideName(team), "hạm đội " + team);
            NotVi(NavalUtils.Knots(5), "tốc độ hải lý");
        }

        // ---------------------------------------------------------------- chuỗi hạ gục, điểm chiến thuật

        [Test]
        public void Streaks_NamesDescriptionsAndCallouts_AreEnglish()
        {
            foreach (StreakKind k in new[] { StreakKind.Uav, StreakKind.Artillery, StreakKind.Airdrop })
            {
                NotVi(DestructionUtils.StreakName(k), "tên điểm chiến thuật " + k);
                NotVi(DestructionUtils.StreakDesc(k), "mô tả điểm chiến thuật " + k);
            }

            foreach (string kind in new[] { "kill", "headshot", "capture", "resupply", "repair", "revive", "vehicle" }) NotVi(DestructionUtils.PointKindLabel(kind), "nguồn điểm " + kind);

            for (int chain = 2; chain <= 7; chain++)
            {
                KillStreak.Callout c = KillStreak.ChainCalloutOf(chain);
                NotVi(Loc.Tr(c.Title), "tiêu đề liên hoàn " + chain);
                NotVi(Loc.Tr(c.Sub), "phụ đề liên hoàn " + chain);
            }

            foreach (int life in new[] { 5, 10, 15, 20 })
            {
                KillStreak.Callout c = KillStreak.LifeCalloutOf(life);
                NotVi(Loc.Tr(c.Title), "tiêu đề mốc " + life);
                NotVi(Loc.Tr(c.Sub), "phụ đề mốc " + life);
            }

            // Phụ đề ghép (liên hoàn + mốc): do RegisterKill dựng, qua đúng đường StreakController dùng (Loc.Tr(callout.Sub)).
            KillStreak.State s = KillStreak.NewStreak();
            KillStreak.Callout last = null;
            for (int i = 1; i <= 12; i++)
            {
                (KillStreak.State next, KillStreak.Callout c) = KillStreak.RegisterKill(s, i * 1000.0);
                s = next;
                if (c != null)
                {
                    last = c;
                    NotVi(Loc.Tr(c.Title), "tiêu đề lần " + i);
                    NotVi(Loc.Tr(c.Sub), "phụ đề lần " + i + " (" + c.Sub + ")");
                }
            }

            Assert.IsNotNull(last);
        }

        [Test]
        public void ServerRejections_FromCore_AreEnglish()
        {
            // Lý do bị từ chối do Core dựng (server gửi nguyên văn, HandleRejected dịch bằng Loc.Tr).
            string[] reasons =
            {
                "Chưa đủ điểm chiến thuật (cần 500).",
                "UAV Trinh Sát: chờ thêm 12 giây.",
                "Toạ độ nằm ngoài bản đồ.",
                "UAV của phe mình đang bay.",
                "Quá gần vị trí của mình (tối thiểu 40 m).",
                "Chỗ thả quá xa (tối đa 60 m).",
                "Không có chỗ trống để thả dù ở đó.",
                "Không có khẩu súng này.",
                "Đầu nòng: \"abc\" không lắp được lên khẩu này.",
                "Kính ngắm: \"x8\" không lắp được lên khẩu này.",
                "Trại đã quá nhiều công trình.", "Cao quá rồi.", "Quá xa lửa trại.", "Sát đống lửa quá, cháy nhà mất.",
                "Đã có sàn ở đây.", "Vướng cầu thang bên dưới.", "Không có gì đỡ: cần tháp canh, hai vách bên dưới, hay sàn kề bên.",
                "Đã có vách ở đây.", "Vướng cây, nhà hay nước. Dọn chỗ đã.", "Vách phải dựng trên sàn.",
                "Chỗ này đã có cầu thang hay tháp.", "Đã có sàn ở tầng trên.", "Phải đặt trên sàn.", "Đất dốc quá.",
            };
            foreach (string r in reasons) NotVi(Loc.Tr(r), "lý do từ chối");
        }

        // ---------------------------------------------------------------- bộ đàm, dấu, nhãn đồ

        [Test]
        public void Comms_PingsRadioAndLabels_AreEnglish()
        {
            WeaponTables tables = WeaponTables.LoadDefault();
            foreach (KeyValuePair<string, string> kv in CommsRules.PingLabel) NotVi(CommsUtils.PingDisplayText(kv.Key, null, tables), "dấu " + kv.Key);
            foreach (KeyValuePair<string, string> kv in CommsRules.RadioText) NotVi(Loc.Tr(kv.Value), "câu bộ đàm " + kv.Key);

            var items = new List<string> { "jugg", "frag", "smoke", "flash", "mine", "bandage", "medkit", "armor:1", "armor:2", "armor:3", "helmet:1", "helmet:2", "helmet:3" };
            foreach (KeyValuePair<string, WeaponDef> kv in tables.Catalog.Weapons) items.Add(kv.Key);
            foreach (KeyValuePair<string, SightDef> kv in tables.Catalog.Sights) items.Add("sight:" + kv.Key);
            foreach (KeyValuePair<string, AttachmentDef> kv in tables.Catalog.Attachments) items.Add("att:" + kv.Key);
            foreach (string id in items)
            {
                NotVi(CommsUtils.LootLabel(id, tables), "nhãn đồ " + id);
                NotVi(CommsUtils.PingDisplayText("loot", id, tables), "dấu đồ " + id);
            }

            foreach (string w in new[] { "zone", "mine", "frag", "knife", "tank", "collapse", "artillery" }) NotVi(CommsUtils.WeaponLabel(w, tables), "vũ khí " + w);
            foreach (KeyValuePair<string, WeaponDef> kv in tables.Catalog.Weapons) NotVi(CommsUtils.WeaponLabel(kv.Key, tables), "súng " + kv.Key);
        }

        // ---------------------------------------------------------------- xe, gợi ý phím

        [Test]
        public void Vehicles_NamesSeatsAndPrompts_AreEnglish()
        {
            foreach (string kind in new[] { "jeep", "boat", "rhib", "hmg_nest", "mortar", "tank" })
            {
                NotVi(VehicleUtils.DisplayName(kind), "tên xe " + kind);
                string[] seats = VehicleUtils.SeatNames(kind);
                for (int i = 0; i < seats.Length; i++)
                {
                    NotVi(seats[i], "ghế " + kind + "/" + i);
                    NotVi(VehicleUtils.EnterPrompt(kind, i), "gợi ý lên " + kind + "/" + i);
                }
            }
        }

        [Test]
        public void Vehicles_KeyHints_AreEnglish()
        {
            MethodInfo m = typeof(VehicleController).GetMethod("BuildHintText", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.IsNotNull(m, "VehicleController.BuildHintText");
            foreach (string kind in new[] { "tank", "mortar", "hmg_nest", "jeep" })
            {
                foreach (int seat in new[] { 0, 1, 2 })
                {
                    foreach (bool gunner in new[] { false, true })
                    {
                        NotVi((string)m.Invoke(null, new object[] { kind, seat, gunner }), "gợi ý phím " + kind + "/" + seat + "/" + gunner);
                    }
                }
            }
        }

        // ---------------------------------------------------------------- cửa hàng mua

        [Test]
        public void BuyCatalog_AllItemsAndLabels_AreEnglish()
        {
            WeaponTables tables = WeaponTables.LoadDefault();
            BuyCatalog catalog = BuyCatalog.Build(tables.Catalog, BattleShopController.AmmoList(tables));
            foreach (BuyTab tab in Enum.GetValues(typeof(BuyTab)))
            {
                NotVi(BattleShopData.TabLabel(tab), "tab " + tab);
                NotVi(BattleShopData.TabNote(tab), "ghi chú tab " + tab);
                foreach (BuyItem it in catalog.Items(tab))
                {
                    NotVi(it.Name, "tên hàng " + it.Id);
                    NotVi(it.Sub, "mô tả hàng " + it.Id);
                    NotVi(it.Section, "nhóm hàng " + it.Id);
                }
            }

            foreach (string cls in BattleShopData.ClassOrder) NotVi(BattleShopData.ClassLabel(cls), "loại súng " + cls);
            foreach (string slot in new[] { "muzzle", "grip", "mag", "stock" }) NotVi(BattleShopData.AttachmentSlotLabel(slot), "ô phụ kiện " + slot);
            Assert.Greater(catalog.TotalCount, 40);
        }

        // ---------------------------------------------------------------- quét mã nguồn

        private static readonly string[] ScanFiles =
        {
            "Vehicles/VehicleUtils.cs", "Vehicles/VehicleController.cs", "Vehicles/VehicleHudController.cs", "Air/AirHudController.cs", "Air/AirUtils.cs",
            "Comms/CommsUtils.cs", "Comms/CommsHudController.cs", "Comms/CommsController.cs",
            "Destruction/DestructionUtils.cs", "Destruction/StreakController.cs", "Destruction/StreakHudController.cs",
            "Naval/NavalUtils.cs", "Naval/NavalController.cs", "Naval/NavalHudController.cs",
            "Gadgets/GadgetController.cs", "Gadgets/GadgetHudController.cs", "Gadgets/GadgetUtils.cs",
            "UI/BuyCatalog.cs", "UI/HudView.cs", "UI/HudView.Loc.cs", "UI/HudModel.cs", "Game/MatchRules.cs", "Game/MatchFlow.cs",
            "UI/Battle/BattleShopController.cs",
            "Core/Gadgets/Classes.cs", "Core/Gadgets/Snap.cs", "Core/Naval/NavalConst.cs", "Core/Naval/NavalShips.cs",
            "Core/Comms/CommsRules.cs", "Core/Destruction/KillStreak.cs", "Core/Weapons/Loadout.cs",
        };

        private static readonly Regex Literal = new Regex("\"((?:[^\"\\\\]|\\\\.)*)\"", RegexOptions.Compiled);
        private static readonly Regex Skipped = new Regex(@"Debug\.Log|Debug\.Assert|throw new|Exception\(|\[Tooltip|\[Header|name = ""|Assert\.", RegexOptions.Compiled);

        /// <summary>Chữ viết cứng được cho phép vì không hiện thẳng (khoá tra cứu trong mảng; nhãn được đổi lúc hiển thị).</summary>
        private static readonly HashSet<string> Allowed = new HashSet<string> { "Đ" };

        [Test]
        public void ZoneSources_EveryVietnameseLiteral_HasEnglishInTable()
        {
            string root = Path.Combine(Application.dataPath, "Scripts");
            var bad = new List<string>();
            foreach (string rel in ScanFiles)
            {
                string path = Path.Combine(root, rel);
                Assert.IsTrue(File.Exists(path), "thiếu tệp " + rel);
                string[] lines = File.ReadAllLines(path);
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i];
                    string t = line.TrimStart();
                    if (t.StartsWith("//") || Skipped.IsMatch(line)) continue;
                    foreach (Match m in Literal.Matches(line))
                    {
                        string lit = m.Groups[1].Value;
                        if (!Loc.LooksVietnamese(lit) || Allowed.Contains(lit)) continue;
                        // Chữ nội suy $"...{biến}..." chỉ kiểm bằng các mẫu có {0} ở test khác.
                        if (Regex.IsMatch(lit, @"\{[A-Za-z_]")) continue;
                        string en = Loc.Tr(lit.Replace("\\\"", "\""), "1", "2", "3", "4", "5");
                        if (Loc.LooksVietnamese(en)) bad.Add(rel + ":" + (i + 1) + " \"" + lit + "\"");
                    }
                }
            }

            Assert.IsEmpty(bad, "Chuỗi viết cứng chưa có bản en trong strings.csv/pending:\n" + string.Join("\n", bad));
        }

        [Test]
        public void PendingLocCore_RowsAreEnglishAndKeepPlaceholders()
        {
            // Trước khi gộp: kiểm pending/loc-core.csv. Sau khi người gộp nhập pending vào strings.csv (đúng quy trình) thì tệp
            // pending không còn: kiểm các dòng loc-core đã nhập (khoá hud.*/core.* có nguồn trong vùng loc-core) trong strings.csv.
            string path = Path.Combine(LocalizationTableBuilder.PendingDir, "loc-core.csv");
            List<LocEntry> rows;
            if (File.Exists(path))
            {
                rows = CsvReader.ParseEntries(File.ReadAllText(path), "loc-core.csv");
            }
            else
            {
                string main = LocalizationTableBuilder.StringsCsvPath;
                Assert.IsTrue(File.Exists(main), "thiếu strings.csv");
                rows = CsvReader.ParseEntries(File.ReadAllText(main), "strings.csv")
                    .Where(e => e.key.StartsWith("core.") || e.key.StartsWith("hud.gadget") || e.key.StartsWith("hud.comms")
                                || e.key.StartsWith("hud.vehicle") || e.key.StartsWith("hud.naval") || e.key.StartsWith("hud.streak"))
                    .ToList();
            }
            Assert.Greater(rows.Count, 100);
            foreach (LocEntry e in rows)
            {
                NotVi(e.en, "dòng " + e.key);
                Assert.AreEqual(Regex.Matches(e.vi, @"\{\d+\}").Count, Regex.Matches(e.en, @"\{\d+\}").Count, "số {n} lệch ở " + e.key);
            }
        }
    }
}
