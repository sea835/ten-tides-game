using System.Collections.Generic;
using NUnit.Framework;
using TenTides.Core.Protocol;
using TenTides.Core.Weapons;
using TenTides.Game;
using TenTides.Net.Schema;
using TenTides.UI;
using TenTides.Weapons;
using UnityEngine;

namespace TenTides.Tests.EditMode
{
    public class HudBinderTests
    {
        private const float Eps = 0.0001f;

        // ---------------------------------------------------------------- hàm số học của HudBinder

        [Test]
        public void PhaseOfState_MapsServerPhases()
        {
            Assert.AreEqual(MatchPhase.Prep, HudBinder.PhaseOfState("prep"));
            Assert.AreEqual(MatchPhase.Battle, HudBinder.PhaseOfState("battle"));
            Assert.AreEqual(MatchPhase.Ended, HudBinder.PhaseOfState("ended"));
        }

        [Test]
        public void SideOf_MapsTeams()
        {
            Assert.AreEqual(TeamSide.Blue, HudBinder.SideOf("blue"));
            Assert.AreEqual(TeamSide.Red, HudBinder.SideOf("red"));
            Assert.AreEqual(TeamSide.None, HudBinder.SideOf(""));
        }

        [Test]
        public void CompassYawRad_NegatesUnityYaw()
        {
            Assert.AreEqual(-Mathf.PI / 2f, HudBinder.CompassYawRad(90f), Eps);
            Assert.AreEqual(0f, HudBinder.CompassYawRad(0f), Eps);
        }

        [Test]
        public void DurabilityRatio_UsesLevelTableAndClamps()
        {
            Assert.AreEqual(0.5f, HudBinder.DurabilityRatio(100, HudBinder.ArmorDurability, 1), Eps);
            Assert.AreEqual(1f, HudBinder.DurabilityRatio(999, HudBinder.ArmorDurability, 1), Eps);
            Assert.AreEqual(0f, HudBinder.DurabilityRatio(50, HudBinder.ArmorDurability, 0), Eps);
            Assert.AreEqual(0f, HudBinder.DurabilityRatio(50, HudBinder.ArmorDurability, 4), Eps);
        }

        [Test]
        public void ActiveItemSlot_MapsGadgetsAndDefaultsToGun()
        {
            Assert.AreEqual(4, HudBinder.ActiveItemSlot("frag"));
            Assert.AreEqual(5, HudBinder.ActiveItemSlot("smoke"));
            Assert.AreEqual(6, HudBinder.ActiveItemSlot("flash"));
            Assert.AreEqual(7, HudBinder.ActiveItemSlot("mine"));
            Assert.AreEqual(0, HudBinder.ActiveItemSlot("primary1"));
            Assert.AreEqual(0, HudBinder.ActiveItemSlot(""));
        }

        [Test]
        public void FillVitals_CopiesHpArmorAndGadgetCounts()
        {
            var me = new PlayerState { alive = true, hp = 60, maxHp = 100 };
            me.kit = new KitState { armor = 1, armorHp = 110, helmet = 0, frag = 2, active = "frag" };
            var m = new HudModel();

            HudBinder.FillVitals(m, me);

            Assert.IsTrue(m.IsAlive);
            Assert.AreEqual(60f, m.Hp, Eps);
            Assert.AreEqual(100f, m.MaxHp, Eps);
            Assert.AreEqual(1, m.ArmorLevel);
            Assert.AreEqual(110f / 200f, m.ArmorRatio, Eps, "armor level 1 durability is 200");
            Assert.AreEqual(2, m.FragCount);
            Assert.AreEqual(4, m.ActiveItemSlot);
            Assert.IsFalse(m.InVehicle);
        }

        [Test]
        public void FillWeapons_ShowsActivePrimaryWithMagAndReserve()
        {
            WeaponTables tables = WeaponTables.LoadDefault();
            Assert.IsTrue(tables.Catalog.Weapons.TryGetValue("m416", out WeaponDef def), "m416 missing from weapon tables");

            var kit = new KitState { primary1 = "m416", mag1 = 30, active = "primary1" };
            kit.ammo[def.Ammo] = 90;
            var m = new HudModel();

            HudBinder.FillWeapons(m, kit, tables, "m416", 30);

            Assert.IsTrue(m.WeaponSlots[0].IsActive);
            Assert.AreEqual(def.Name, m.WeaponSlots[0].Label);
            Assert.AreEqual(30, m.WeaponSlots[0].Mag);
            Assert.AreEqual(0, m.ActiveWeaponIndex);
            Assert.AreEqual(30, m.MagAmmo);
            Assert.AreEqual(90, m.ReserveAmmo);
            Assert.AreEqual(def.Auto ? FireMode.Auto : FireMode.Semi, m.FireMode);
        }

        [Test]
        public void FillWeapons_CopiesReloadingAndMagCapacity()
        {
            WeaponTables tables = WeaponTables.LoadDefault();
            Assert.IsTrue(tables.Catalog.Weapons.TryGetValue("m416", out WeaponDef def), "m416 missing from weapon tables");
            var kit = new KitState { primary1 = "m416", mag1 = 4, active = "primary1", reloading = true };
            var m = new HudModel();

            HudBinder.FillWeapons(m, kit, tables, "m416", 4);

            Assert.IsTrue(m.IsReloading);
            Assert.AreEqual(def.Mag, m.MagCapacity);
        }

        [Test]
        public void FillZone_CopiesCircleAndShrinkState()
        {
            var s = new IslandState { zone = new ZoneState { x = 1, z = 2, r = 300, nx = 3, nz = 4, nr = 150, shrinking = true, timeLeft = 40 } };
            var m = new HudModel();

            HudBinder.FillZone(m, s);

            Assert.AreEqual(300f, m.ZoneRadius, Eps);
            Assert.AreEqual(150f, m.NextZoneRadius, Eps);
            Assert.IsTrue(m.ZoneShrinking);
            Assert.AreEqual(40f, m.ZoneTimeLeftSeconds, Eps);
        }

        [Test]
        public void FillOutsideZone_MeasuresDistanceToEdgeOnlyOutsideWar()
        {
            var s = new IslandState { battleMode = "solo", zone = new ZoneState { x = 0, z = 0, r = 100 } };
            var me = new PlayerState { alive = true, x = 130, z = 0 };
            var m = new HudModel();

            HudBinder.FillOutsideZone(m, s, me);
            Assert.AreEqual(30f, m.OutsideZoneDistanceMeters, Eps);

            me.x = 10;
            HudBinder.FillOutsideZone(m, s, me);
            Assert.AreEqual(0f, m.OutsideZoneDistanceMeters, Eps);

            s.battleMode = MatchRules.ModeWar;
            me.x = 130;
            HudBinder.FillOutsideZone(m, s, me);
            Assert.AreEqual(0f, m.OutsideZoneDistanceMeters, Eps);
        }

        [Test]
        public void FillFlags_FillsListAndCaptureOnlyInsideRadius()
        {
            var s = new IslandState();
            s.flags["f1"] = new TenTides.Net.Schema.FlagState { name = "A", x = 0, z = 0, r = 15, owner = "blue", progress = 0.5, blue = 3, red = 1 };
            var me = new PlayerState { alive = true, x = 5, z = 0 };
            var m = new HudModel();

            HudBinder.FillFlags(m, s, me);

            Assert.AreEqual(1, m.Flags.Count);
            Assert.AreEqual(TeamSide.Blue, m.Flags[0].Owner);
            Assert.IsTrue(m.Capture.Active);
            Assert.AreEqual("f1", m.Capture.FlagId);
            Assert.AreEqual(3, m.Capture.BlueCount);

            me.x = 200;
            HudBinder.FillFlags(m, s, me);
            Assert.IsFalse(m.Capture.Active);
        }

        [Test]
        public void FillTeam_ListsLivingTeammatesAndSquadInWar()
        {
            var s = new IslandState { battleMode = MatchRules.ModeWar };
            var me = new PlayerState { alive = true, team = "blue", x = 0, z = 0 };
            s.players["me"] = me;
            s.players["mate"] = new PlayerState { alive = true, team = "blue", name = "Mate", hp = 50, maxHp = 100, gear = new GearState { cls = "support" } };
            s.players["dead"] = new PlayerState { alive = false, team = "blue", name = "Dead" };
            s.players["enemy"] = new PlayerState { alive = true, team = "red", name = "Enemy" };
            var m = new HudModel();

            HudBinder.FillTeam(m, s, "me", me);

            Assert.AreEqual(1, m.Teammates.Count, "only living teammates are map dots");
            Assert.AreEqual(2, m.SquadMembers.Count, "squad lists teammates, dead ones included, never the enemy");
            SquadMemberState mate = m.SquadMembers.Find(x => x.Name == "Mate");
            Assert.AreEqual("S", mate.RoleTag);
            Assert.AreEqual(50f, mate.Hp, Eps);
        }

        [Test]
        public void FillKillfeed_AddsNewEntriesOnceAndReportsOwnDeath()
        {
            var s = new IslandState();
            s.players["me"] = new PlayerState { name = "Me" };
            s.players["foe"] = new PlayerState { name = "Foe" };
            s.feed.items.Add(new KillState { n = 1, killer = "foe", victim = "me", weapon = "m416", headshot = true });
            s.feed.items.Add(new KillState { n = 2, killer = "me", victim = "foe", weapon = "mine" });
            var m = new HudModel();
            uint last = 0;

            bool died = HudBinder.FillKillfeed(m, s, "me", ref last, null, out KillState myDeath);
            Assert.IsTrue(died);
            Assert.AreEqual(2, m.Killfeed.Count);
            Assert.AreEqual("Foe", m.Killfeed[0].KillerName);
            Assert.IsTrue(m.Killfeed[0].IsHeadshot);
            Assert.AreEqual("mìn", m.Killfeed[1].WeaponLabel);
            Assert.AreEqual(2u, last);
            Assert.AreEqual(1u, myDeath.n);

            HudBinder.FillKillfeed(m, s, "me", ref last, null, out _);
            Assert.AreEqual(2, m.Killfeed.Count, "same feed must not be appended twice");
        }

        [Test]
        public void FillKillfeed_MarksTeamkillWhenKillerAndVictimShareATeam()
        {
            var s = new IslandState();
            s.players["a"] = new PlayerState { name = "A", team = "red" };
            s.players["b"] = new PlayerState { name = "B", team = "red" };
            s.players["c"] = new PlayerState { name = "C", team = "blue" };
            s.players["u"] = new PlayerState { name = "U" }; // chưa vào đội (đội rỗng)
            s.feed.items.Add(new KillState { n = 1, killer = "a", victim = "b", weapon = "m416" }); // cùng đội
            s.feed.items.Add(new KillState { n = 2, killer = "a", victim = "c", weapon = "m416" }); // khác đội
            s.feed.items.Add(new KillState { n = 3, killer = "a", victim = "a", weapon = "frag" }); // tự sát
            s.feed.items.Add(new KillState { n = 4, killer = "u", victim = "u", weapon = "m416" }); // đội rỗng
            var m = new HudModel();
            uint last = 0;

            HudBinder.FillKillfeed(m, s, "", ref last, null, out _);

            Assert.IsTrue(m.Killfeed[0].IsTeamkill);
            Assert.IsFalse(m.Killfeed[1].IsTeamkill);
            Assert.IsFalse(m.Killfeed[2].IsTeamkill, "tự sát không phải bắn nhầm");
            Assert.IsFalse(m.Killfeed[3].IsTeamkill);
        }

        [Test]
        public void FillKillfeed_ClearsWhenNewMatchResetsSequence()
        {
            var s = new IslandState();
            s.feed.items.Add(new KillState { n = 1, killer = "a", victim = "b", weapon = "m416" });
            var m = new HudModel();
            uint last = 7;

            HudBinder.FillKillfeed(m, s, "", ref last, null, out _);

            Assert.AreEqual(1, m.Killfeed.Count);
            Assert.AreEqual(1u, last);
        }

        // ---------------------------------------------------------------- MatchRules

        [Test]
        public void ResolveScreen_FollowsConnectionPhaseAndAlive()
        {
            Assert.AreEqual(MatchScreen.Connecting, MatchRules.ResolveScreen(false, false, "battle", true, true, "solo"));
            Assert.AreEqual(MatchScreen.Disconnected, MatchRules.ResolveScreen(false, true, "battle", true, true, "solo"));
            Assert.AreEqual(MatchScreen.Summary, MatchRules.ResolveScreen(true, false, "ended", true, false, "war"));
            Assert.AreEqual(MatchScreen.Lobby, MatchRules.ResolveScreen(true, false, "lobby", true, true, "solo"));
            Assert.AreEqual(MatchScreen.Connecting, MatchRules.ResolveScreen(true, false, "battle", false, false, "solo"));
            Assert.AreEqual(MatchScreen.Playing, MatchRules.ResolveScreen(true, false, "battle", true, true, "solo"));
            Assert.AreEqual(MatchScreen.Dead, MatchRules.ResolveScreen(true, false, "battle", true, false, "solo"));
            Assert.AreEqual(MatchScreen.Deploy, MatchRules.ResolveScreen(true, false, "prep", true, false, "war"));
        }

        [Test]
        public void Gameplay_AndPauseRules()
        {
            Assert.IsTrue(MatchRules.IsGameplay(MatchScreen.Playing, false));
            Assert.IsFalse(MatchRules.IsGameplay(MatchScreen.Playing, true));
            Assert.IsFalse(MatchRules.IsGameplay(MatchScreen.Deploy, false));
            Assert.IsTrue(MatchRules.CanPause(MatchScreen.Deploy));
            Assert.IsTrue(MatchRules.CanPause(MatchScreen.Dead));
            Assert.IsFalse(MatchRules.CanPause(MatchScreen.Lobby));
            Assert.IsFalse(MatchRules.CanPause(MatchScreen.Summary));
        }

        [Test]
        public void RoleForClass_MapsSoldierClassesToDeployRoles()
        {
            Assert.AreEqual("rifle", MatchRules.RoleForClass("assault"));
            Assert.AreEqual("sniper", MatchRules.RoleForClass("recon"));
            Assert.AreEqual("support", MatchRules.RoleForClass("support"));
            Assert.AreEqual("antitank", MatchRules.RoleForClass("engineer"));
            Assert.AreEqual(5, MatchRules.RoleIds.Length);
        }

        [Test]
        public void BuildScoreRows_SortsBlueThenRedThenAliveThenKills()
        {
            var s = new IslandState { battleMode = MatchRules.ModeWar };
            s.players["r1"] = new PlayerState { name = "R", team = "red", alive = true, kills = 9 };
            s.players["b2"] = new PlayerState { name = "C", team = "blue", alive = false, kills = 5 };
            s.players["b1"] = new PlayerState { name = "B", team = "blue", alive = true, kills = 1 };
            var rows = new List<ScoreRow>();

            MatchRules.BuildScoreRows(s, "b1", rows);

            Assert.AreEqual(3, rows.Count);
            Assert.AreEqual("B", rows[0].Name);
            Assert.IsTrue(rows[0].IsMe);
            Assert.AreEqual("C", rows[1].Name);
            Assert.IsFalse(rows[1].Alive);
            Assert.AreEqual("R", rows[2].Name);
        }

        [Test]
        public void Texts_ForWinnerSpecialWeaponAndKills()
        {
            Assert.AreEqual("Không ai sống sót", MatchRules.WinnerText(null, null));
            Assert.AreEqual("Phe Xanh chiến thắng", MatchRules.WinnerText("blue", null));
            Assert.AreEqual("Lê chiến thắng", MatchRules.WinnerText("p1", id => "Lê"));
            Assert.AreEqual("vùng độc", MatchRules.SpecialWeaponLabel("zone"));
            Assert.IsNull(MatchRules.SpecialWeaponLabel("m416"));
            Assert.AreEqual("3 hạ gục", MatchRules.KillsText(3));
            Assert.AreEqual("đã gục", MatchRules.StatusText(false));
        }

        // ---------------------------------------------------------------- thông điệp gửi lên server

        [Test]
        public void OutgoingMessages_PassValidator()
        {
            Assert.IsNull(MessageValidator.Validate(new RespawnMessage { at = "hq", role = "tanker" }));
            Assert.IsNull(MessageValidator.Validate(new BattleSettingsMessage { mode = "war" }));
            Assert.IsNull(MessageValidator.Validate(new PickClassMessage { cls = "assault" }));
            Assert.IsNull(MessageValidator.Validate(new BattleBuyMessage { item = "m416" }));
            Assert.IsNull(MessageValidator.Validate(new SwitchMessage { slot = "primary1" }));
        }
    }
}
