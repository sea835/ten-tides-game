// Đổ dữ liệu thật vào HudModel mỗi khung: máu/giáp/mũ/đạn/la bàn từ nhân vật và súng; điểm, vé, cờ, vòng bo, kill feed từ
// state phòng; hitmarker từ message "hit". Phần số học là static (EditMode test), MonoBehaviour chỉ nối tham chiếu.
using System;
using System.Collections.Generic;
using TenTides.Core.Movement;
using TenTides.Core.Protocol;
using TenTides.Core.Weapons;
using TenTides.Input;
using TenTides.Localization;
using TenTides.Net;
using TenTides.Net.Schema;
using TenTides.Player;
using TenTides.Settings;
using TenTides.UI;
using TenTides.Map;
using TenTides.Weapons;
using UnityEngine;
using TenTides.Localization;

namespace TenTides.Game
{
    [DefaultExecutionOrder(-100)]
    public sealed class HudBinder : MonoBehaviour
    {
        /// <summary>Độ bền giáp / mũ theo cấp (battleItems.ts ARMOR, HELMETS). Đổi ở đây nếu bảng web đổi.</summary>
        public static readonly int[] ArmorDurability = { 200, 220, 250 };
        public static readonly int[] HelmetDurability = { 80, 150, 230 };

        private const float RebuildInterval = 0.1f;
        private const float KillerBannerSeconds = 5f;
        private const string LobbyPhase = MatchRules.PhaseLobby;

        [SerializeField] private HudView hudView;
        [SerializeField] private NetClient netClient;
        [SerializeField] private PlayerMotor playerMotor;
        [SerializeField] private WeaponController weapon;
        [SerializeField] private RoomMapLoader mapLoader;

        private uint _lastKillN;
        private float _nextRebuild;
        private float _bannerUntil;

        private void Awake()
        {
            if (hudView == null) hudView = GetComponent<HudView>();
            if (netClient == null) netClient = FindFirstObjectByType<NetClient>();
            if (playerMotor == null) playerMotor = FindFirstObjectByType<PlayerMotor>();
            if (weapon == null) weapon = FindFirstObjectByType<WeaponController>();
            if (mapLoader == null) mapLoader = FindFirstObjectByType<RoomMapLoader>();
        }

        private void OnEnable()
        {
            if (netClient != null)
            {
                netClient.OnHitReceived += HandleHit;
                netClient.OnHurtReceived += HandleHurt;
                netClient.OnXpReceived += HandleXp;
            }
        }

        private void OnDisable()
        {
            if (netClient != null)
            {
                netClient.OnHitReceived -= HandleHit;
                netClient.OnHurtReceived -= HandleHurt;
                netClient.OnXpReceived -= HandleXp;
            }
        }

        private void Update()
        {
            if (hudView == null || netClient == null) return;
            HudModel m = hudView.Model;
            IslandState s = netClient.Room?.State;
            bool hasMe = netClient.TryGetMyServerPlayer(out PlayerState me);
            if (s == null || !hasMe || me == null)
            {
                return;
            }

            string myId = netClient.MyPlayerId;
            if (Time.unscaledTime >= _nextRebuild)
            {
                _nextRebuild = Time.unscaledTime + RebuildInterval;
                RebuildRoom(m, s, myId, me);
            }

            PushFrame(m, s, me);
        }

        private void HandleHit(HitMessage h)
        {
            if (h == null || hudView == null) return;
            HitmarkerKind kind = h.kind == HitMessage.KindValues.Kill ? HitmarkerKind.Kill
                : h.kind == HitMessage.KindValues.Head ? HitmarkerKind.Headshot
                : HitmarkerKind.Normal;
            hudView.HitFriendly = h.friendly == 1; // trước TriggerHitmarker: dấu xanh mảnh, không banner hạ gục
            hudView.Model.TriggerHitmarker(kind, Mathf.RoundToInt((float)h.amount), h.armor);
            // Server xác nhận hạ gục: đầu lâu dưới tâm ngắm (viền vàng nếu trúng đầu; xe nổ thì theo số người chết theo).
            // TS: apps/client/src/game/battle/killConfirm.ts dòng 76–103.
            if (h.kind == HitMessage.KindValues.Kill && h.friendly != 1) hudView.Model.Skulls.Register(h.head == 1, h.crew);
        }

        /// <summary>Bị bắn: ghi hướng nguồn đạn để vẽ mũi tên quanh tâm (TS: Shooter.tsx dòng 419–421).</summary>
        private void HandleHurt(HurtMessage h)
        {
            if (h == null || hudView == null || netClient == null) return;
            if (!netClient.TryGetMyServerPlayer(out PlayerState me) || me == null) return;
            hudView.Model.Hurts.Add(HurtTracker.AngleOf(h.x, h.z, me.x, me.z), (float)h.amount, h.head == 1);
        }

        /// <summary>Server cộng XP (chỉ người đã đăng nhập): dòng "+100 XP · Hạ gục"; mốc quân hàm đầu tiên lấy từ badge của mình.</summary>
        private void HandleXp(XpMessage m)
        {
            hudView?.Model.XpFeed.Add(m.kind, m.amount, m.rank, Time.unscaledTimeAsDouble, netClient.TryGetMyServerPlayer(out PlayerState me) && me?.badge != null ? me.badge.rank : 0);
        }

        /// <summary>Phần đổi theo state (vài lần mỗi giây): cờ, đội, vòng bo, kill feed, tiếp cận cờ.</summary>
        private void RebuildRoom(HudModel m, IslandState s, string myId, PlayerState me)
        {
            m.IsWarMode = s.battleMode == MatchRules.ModeWar;
            m.IsNavalMode = s.battleMode == MatchRules.ModeNaval;
            m.Phase = PhaseOfState(s.phase);
            m.MySide = SideOf(me.team);
            m.TicketsBlue = s.ticketsBlue;
            m.TicketsRed = s.ticketsRed;
            m.MaxTickets = s.settings != null && s.settings.warTickets > 0 ? s.settings.warTickets : 300;
            m.TimeLeftSeconds = s.timeLeft;
            m.AliveCount = s.aliveCount;
            m.Kills = me.kills;
            FillZone(m, s);
            FillFlags(m, s, me);
            ShowFront(m, s.phase == LobbyPhase);
            FillTeam(m, s, myId, me);
            m.MarkMinimapDirty();
            m.MapHalfSize = mapLoader != null && mapLoader.CurrentMap != null && mapLoader.CurrentMap.Meta != null && mapLoader.CurrentMap.Meta.half > 0f
                ? mapLoader.CurrentMap.Meta.half
                : 512f;

            if (s.phase == LobbyPhase)
            {
                m.ClearKillfeed();
                _lastKillN = 0;
                return;
            }

            if (FillKillfeed(m, s, myId, ref _lastKillN, weapon != null ? weapon.Tables : null, out KillState myDeath) && myDeath != null)
            {
                m.KillerBanner = new KillerBannerState
                {
                    Active = true,
                    KillerName = NameOf(s, myDeath.killer),
                    WeaponLabel = WeaponLabel(myDeath.weapon, weapon != null ? weapon.Tables : null),
                    IsHeadshot = myDeath.headshot,
                    RankName = "",
                };
                _bannerUntil = Time.unscaledTime + KillerBannerSeconds;
            }
        }

        // 0 = mở, 1 = khoá sắp mở, 2 = khoá.
        private readonly Dictionary<string, int> _front = new Dictionary<string, int>();

        /// <summary>Báo cờ sắp mở / đã mở, và hạ / kéo cờ trong thế giới theo mặt trận.</summary>
        private void ShowFront(HudModel m, bool lobby)
        {
            if (lobby) _front.Clear();
            Transform root = mapLoader != null && mapLoader.CurrentMap != null ? mapLoader.CurrentMap.FlagsRoot : null;
            foreach (TenTides.UI.FlagState f in m.Flags)
            {
                if (root != null)
                {
                    Transform flag = root.Find(f.Id);
                    if (flag != null) MapLoader.SetFlagOpen(flag, !f.Locked);
                }

                int now = !f.Locked ? 0 : f.OpensIn > 0 ? 1 : 2;
                if (!lobby && _front.TryGetValue(f.Id, out int was) && was != now && now != 2)
                {
                    m.ShowToast(Loc.Tr(now == 0 ? "Cứ điểm {0} đã mở" : "Cứ điểm {0} sắp mở", $"{f.Id} · {f.Name}"), 3f);
                }
                _front[f.Id] = now;
            }
        }

        /// <summary>Phần đổi theo từng khung: máu, giáp, đạn, la bàn, tâm ngắm, thời gian còn lại của banner.</summary>
        private void PushFrame(HudModel m, IslandState s, PlayerState me)
        {
            FillVitals(m, me);
            if (playerMotor != null && playerMotor.PreviewSeated) m.InVehicle = true;
            ResetEffectsOnDeath(m);

            if (weapon != null)
            {
                FillWeapons(m, me.kit, weapon.Tables, weapon.ActiveWeaponId, weapon.ActiveMag);
                m.SpreadRad = (float)weapon.FireState.Spread;
                m.IsScoped = playerMotor != null && playerMotor.IsAiming && weapon.Stance.Scoped;
                TenTides.RainGlass.RainGlassInputs.Scoped = m.IsScoped;
                FillScope(m.Scope, m.IsScoped, weapon.Tables, weapon.ActiveWeaponId, ActiveSight(me.kit), weapon.Stance.Zero, weapon.Stance.AdsT);
                m.Scope.StepBreath(Time.deltaTime, false); // hơi thở/nín thở đã bỏ (2026-12-23): chỉ giữ đồng hồ pha cho rung tay nhẹ
                if (m.Scope.Active)
                {
                    Camera cam = Camera.main;
                    m.Scope.CameraFovDeg = cam != null ? cam.fieldOfView : GameSettings.Current.fov;
                    LookController look = playerMotor != null ? playerMotor.LookController : null;
                    m.Scope.LookYawDeg = look != null ? look.SmoothedYawDeg : 0f;
                    m.Scope.LookPitchDeg = look != null ? look.SmoothedPitchDeg : 0f;
                    KinematicState ks = playerMotor.State;
                    m.Scope.SpeedMps = (float)Math.Sqrt(ks.Vx * ks.Vx + ks.Vz * ks.Vz);
                }
            }
            else
            {
                m.Scope.Active = false;
            }

            float yawDeg = playerMotor != null && playerMotor.LookController != null ? playerMotor.LookController.SmoothedYawDeg : 0f;
            m.CompassYawRad = CompassYawRad(yawDeg);
            m.PlayerYawRad = m.CompassYawRad;
            m.IsAiming = playerMotor != null && playerMotor.IsAiming;
            m.IsFirstPerson = playerMotor == null || playerMotor.EffectiveFirstPerson;
            m.FovDeg = GameSettings.Current.fov;

            m.PlayerX = (float)me.x;
            m.PlayerZ = (float)me.z;
            FillOutsideZone(m, s, me);
            m.KillerBanner.Active = m.KillerBanner.Active && Time.unscaledTime < _bannerUntil;
        }

        private bool _wasAlive = true;

        /// <summary>Gục (hay rời trận): dọn áp chế, mũi tên hướng bị bắn, đầu lâu (web: các lớp này gỡ khỏi màn hình lúc mình chết).</summary>
        private void ResetEffectsOnDeath(HudModel m)
        {
            bool alive = m.IsAlive;
            if (_wasAlive && !alive)
            {
                m.Suppression.Reset();
                m.Hurts.Reset();
                m.Skulls.Reset();
                SuppressionBus.Clear();
            }

            _wasAlive = alive;
        }

        // ---------------------------------------------------------------- phần số học (static, kiểm được trong EditMode)

        /// <summary>Ống ngắm lắp trên khẩu đang cầm (sight1/sight2/sightP theo kit.active).</summary>
        public static string ActiveSight(KitState kit)
        {
            if (kit == null) return string.Empty;
            switch (kit.active)
            {
                case "primary1": return kit.sight1 ?? string.Empty;
                case "primary2": return kit.sight2 ?? string.Empty;
                case "pistol": return kit.sightP ?? string.Empty;
                default: return string.Empty;
            }
        }

        /// <summary>
        /// Dữ liệu ống ngắm cho HUD: chỉ bật khi đang ngắm bằng ống có kính. Vạch bù đạn rơi tính ở HudOverlays (cần kích thước màn hình).
        /// // TS: apps/client/src/game/battle/BattleHud.tsx dòng 134–228.
        /// </summary>
        public static void FillScope(ScopeState scope, bool scoped, WeaponTables tables, string weaponId, string sightId, double zeroMeters, double adsT)
        {
            WeaponDef def = FindWeapon(tables, weaponId);
            SightDef sight = null;
            bool ok = scoped && def != null && !string.IsNullOrEmpty(sightId) && tables != null
                && tables.Catalog.Sights.TryGetValue(sightId, out sight) && sight != null && sight.Scope;
            scope.Active = ok;
            if (!ok)
            {
                return;
            }

            scope.SightName = sight.Name ?? sightId;
            scope.Zoom = (float)sight.Zoom;
            scope.Reticle = ScopeMath.ReticleOf(sight.Reticle);
            scope.AdsT = (float)adsT;
            scope.ZeroMeters = (float)zeroMeters;
            scope.BulletVelocity = (float)def.Velocity;
            scope.MaxRangeMeters = (float)WeaponRules.MaxRangeOf(def);
        }

        public static MatchPhase PhaseOfState(string phase)
        {
            switch (phase)
            {
                case MatchRules.PhaseBattle: return MatchPhase.Battle;
                case MatchRules.PhaseEnded: return MatchPhase.Ended;
                default: return MatchPhase.Prep;
            }
        }

        public static TeamSide SideOf(string team)
        {
            if (team == MatchRules.TeamBlue) return TeamSide.Blue;
            if (team == MatchRules.TeamRed) return TeamSide.Red;
            return TeamSide.None;
        }

        /// <summary>Góc la bàn (rad) theo yaw camera của Unity: web look.yaw = −yaw (NetClient.UnityToWebPose).</summary>
        public static float CompassYawRad(float unityYawDeg) => -unityYawDeg * Mathf.Deg2Rad;

        public static void FillVitals(HudModel m, PlayerState me)
        {
            m.IsAlive = me.alive;
            m.InVehicle = !string.IsNullOrEmpty(me.vehicle);
            m.Hp = me.hp;
            m.MaxHp = me.maxHp > 0 ? me.maxHp : 100f;

            KitState k = me.kit;
            if (k == null) return;

            m.ArmorLevel = k.armor;
            m.ArmorRatio = DurabilityRatio(k.armorHp, ArmorDurability, k.armor);
            m.HelmetLevel = k.helmet;
            m.HelmetRatio = DurabilityRatio(k.helmetHp, HelmetDurability, k.helmet);
            m.FragCount = k.frag;
            m.SmokeCount = k.smoke;
            m.FlashCount = k.flash;
            m.MineCount = k.mine;
            m.BandageCount = k.bandage;
            m.MedkitCount = k.medkit;
            m.Money = (int)Math.Min(int.MaxValue, k.money);
            m.ActiveItemSlot = ActiveItemSlot(k.active);
            m.ActionProgressText = string.IsNullOrEmpty(k.healing) ? string.Empty : Loc.Tr("Đang hồi máu…");
        }

        public static float DurabilityRatio(int current, int[] table, int level)
        {
            if (level < 1 || level > table.Length) return 0f;
            return Mathf.Clamp01(current / (float)table[level - 1]);
        }

        /// <summary>Ô đang cầm trong HudModel: 0 là súng, 4–7 là lựu, khói, choáng, mìn.</summary>
        public static int ActiveItemSlot(string active)
        {
            switch (active)
            {
                case "frag": return 4;
                case "smoke": return 5;
                case "flash": return 6;
                case "mine": return 7;
                default: return 0;
            }
        }

        public static void FillWeapons(HudModel m, KitState kit, WeaponTables tables, string activeWeaponId, int activeMag)
        {
            if (kit == null) return;
            m.WeaponSlots[0] = SlotData(kit.primary1, kit.mag1, tables, kit.active == "primary1");
            m.WeaponSlots[1] = SlotData(kit.primary2, kit.mag2, tables, kit.active == "primary2");
            m.WeaponSlots[2] = SlotData(kit.pistol, kit.magP, tables, kit.active == "pistol");
            m.ActiveWeaponIndex = kit.active == "primary2" ? 1 : kit.active == "pistol" ? 2 : 0;

            WeaponDef def = FindWeapon(tables, activeWeaponId);
            m.WeaponName = def != null ? Loc.Tr(def.Name) : string.Empty;
            m.FireMode = def == null ? FireMode.Semi
                : def.Class == "launcher" ? FireMode.SingleShot
                : def.Auto ? FireMode.Auto
                : FireMode.Semi;
            m.AmmoTypeName = def != null && tables != null && tables.Ammo.TryGetValue(def.Ammo ?? "", out AmmoDef ammo) ? Loc.Tr(ammo.Name) : (def?.Ammo ?? string.Empty);
            m.MagAmmo = def != null ? activeMag : 0;
            m.ReserveAmmo = def != null && kit.ammo != null && kit.ammo.TryGetValue(def.Ammo ?? "", out ushort reserve) ? reserve : 0;
            m.IsReloading = kit.reloading; // wave K ui-game-hud: nhãn "ĐANG NẠP ĐẠN"
            m.MagCapacity = def?.Mag ?? 0; // wave K ui-game-hud: báo sắp hết đạn
        }

        private static WeaponSlotData SlotData(string weaponId, int mag, WeaponTables tables, bool active)
        {
            WeaponDef def = FindWeapon(tables, weaponId);
            return new WeaponSlotData
            {
                Label = def != null ? Loc.Tr(def.Name) : string.Empty,
                Mag = def != null ? mag : 0,
                IsActive = active,
            };
        }

        private static WeaponDef FindWeapon(WeaponTables tables, string id)
        {
            if (tables == null || string.IsNullOrEmpty(id)) return null;
            return tables.Catalog.Weapons.TryGetValue(id, out WeaponDef def) ? def : null;
        }

        public static string WeaponLabel(string weaponId, WeaponTables tables)
        {
            if (string.IsNullOrEmpty(weaponId)) return string.Empty;
            string raw = MatchRules.SpecialWeaponLabel(weaponId) ?? (FindWeapon(tables, weaponId)?.Name ?? weaponId);
            return Loc.Tr(raw);
        }

        public static void FillZone(HudModel m, IslandState s)
        {
            ZoneState z = s.zone;
            if (z == null) return;
            m.ZoneX = (float)z.x;
            m.ZoneZ = (float)z.z;
            m.ZoneRadius = (float)z.r;
            m.NextZoneX = (float)z.nx;
            m.NextZoneZ = (float)z.nz;
            m.NextZoneRadius = (float)z.nr;
            m.ZoneShrinking = z.shrinking;
            m.ZoneTimeLeftSeconds = z.timeLeft;
        }

        /// <summary>Khoảng cách tới mép vòng bo khi đang ở ngoài (m); 0 khi trong vòng, hải chiến hay chiến trường không có vòng.</summary>
        public static void FillOutsideZone(HudModel m, IslandState s, PlayerState me)
        {
            ZoneState z = s.zone;
            bool applies = z != null && z.r > 0 && s.battleMode != MatchRules.ModeWar && me.alive;
            if (!applies)
            {
                m.OutsideZoneDistanceMeters = 0f;
                return;
            }

            double dx = me.x - z.x;
            double dz = me.z - z.z;
            m.OutsideZoneDistanceMeters = (float)Math.Max(0.0, Math.Sqrt(dx * dx + dz * dz) - z.r);
        }

        public static void FillFlags(HudModel m, IslandState s, PlayerState me)
        {
            m.Flags.Clear();
            m.Capture = default;
            if (s.flags == null) return;
            foreach (KeyValuePair<string, TenTides.Net.Schema.FlagState> kv in s.flags)
            {
                TenTides.Net.Schema.FlagState f = kv.Value;
                if (f == null || m.Flags.Count >= HudModel.MaxFlags) continue;
                m.Flags.Add(new TenTides.UI.FlagState
                {
                    Id = kv.Key,
                    Name = f.name ?? string.Empty,
                    Owner = SideOf(f.owner),
                    Progress = (float)f.progress,
                    WorldX = (float)f.x,
                    WorldZ = (float)f.z,
                    Radius = (float)f.r,
                    Locked = !f.open,
                    OpensIn = f.opensIn,
                });

                if (me != null && me.alive && f.open && Hypot(me.x - f.x, me.z - f.z) <= f.r)
                {
                    m.Capture = new CaptureState
                    {
                        Active = true,
                        FlagId = kv.Key,
                        FlagName = f.name ?? string.Empty,
                        Owner = SideOf(f.owner),
                        Progress = (float)f.progress,
                        BlueCount = f.blue,
                        RedCount = f.red,
                        IsSupplyNearby = false,
                    };
                }
            }
        }

        /// <summary>Đồng đội (chấm trên bản đồ, đội hình khi chơi theo đội) lấy từ cùng phe, còn sống, không tính mình.</summary>
        public static void FillTeam(HudModel m, IslandState s, string myId, PlayerState me)
        {
            m.Teammates.Clear();
            m.SquadMembers.Clear();
            if (s.players == null || me == null || string.IsNullOrEmpty(me.team)) return;

            bool squadVisible = s.battleMode == MatchRules.ModeWar || s.battleMode == "squad";
            m.SquadTitle = squadVisible ? Loc.Tr("Đội của bạn") : string.Empty;
            foreach (KeyValuePair<string, PlayerState> kv in s.players)
            {
                PlayerState p = kv.Value;
                if (p == null || kv.Key == myId || p.team != me.team) continue;
                if (p.alive) m.Teammates.Add(new MinimapMate { WorldX = (float)p.x, WorldZ = (float)p.z });
                if (squadVisible && m.SquadMembers.Count < HudModel.MaxSquadMembers)
                {
                    m.SquadMembers.Add(new SquadMemberState
                    {
                        Name = p.name ?? string.Empty,
                        RoleTag = MatchRules.RoleTag(p.gear != null ? p.gear.cls : ""),
                        Hp = p.maxHp > 0 ? 100f * p.hp / p.maxHp : 0f,
                        Alive = p.alive,
                        InVehicle = !string.IsNullOrEmpty(p.vehicle),
                    });
                }
            }
        }

        /// <summary>Thêm các mục kill feed mới (theo số thứ tự n); trả true kèm mục mình là nạn nhân nếu có mục mới như vậy.</summary>
        public static bool FillKillfeed(HudModel m, IslandState s, string myId, ref uint lastN, WeaponTables tables, out KillState myDeath)
        {
            myDeath = null;
            if (s.feed == null) return false;

            uint newest = 0;
            foreach (KillState k in s.feed)
            {
                if (k != null && k.n > newest) newest = k.n;
            }

            // Trận mới: số thứ tự về thấp hơn, bỏ feed cũ.
            if (newest < lastN)
            {
                lastN = 0;
                m.ClearKillfeed();
            }

            foreach (KillState k in s.feed)
            {
                if (k == null || k.n <= lastN) continue;
                bool local = !string.IsNullOrEmpty(myId) && (k.killer == myId || k.victim == myId);
                m.PushKill(new KillfeedEntry
                {
                    SequenceId = k.n,
                    KillerName = NameOf(s, k.killer),
                    VictimName = NameOf(s, k.victim),
                    WeaponLabel = WeaponLabel(k.weapon, tables),
                    IsHeadshot = k.headshot,
                    IsLocalInvolved = local,
                    IsTeamkill = IsTeamkill(s, k),
                    KillerRank = RankOf(s, k.killer),
                    VictimRank = RankOf(s, k.victim),
                });
                if (!string.IsNullOrEmpty(myId) && k.victim == myId) myDeath = k;
            }

            lastN = Math.Max(lastN, newest);
            return myDeath != null;
        }

        /// <summary>Server không gắn cờ vào KillState: suy từ đội hai bên (không tính tự sát, đội 0/rỗng).</summary>
        public static bool IsTeamkill(IslandState s, KillState k)
        {
            if (s.players == null || k.killer == k.victim || string.IsNullOrEmpty(k.killer)) return false;
            return s.players.TryGetValue(k.killer, out PlayerState a) && s.players.TryGetValue(k.victim, out PlayerState b)
                && a != null && b != null && !string.IsNullOrEmpty(a.team) && a.team == b.team;
        }

        public static string NameOf(IslandState s, string id)
        {
            if (string.IsNullOrEmpty(id)) return "—";
            return s.players != null && s.players.TryGetValue(id, out PlayerState p) && p != null ? p.name ?? id : id;
        }

        private static int RankOf(IslandState s, string id)
        {
            return s.players != null && !string.IsNullOrEmpty(id) && s.players.TryGetValue(id, out PlayerState p) && p?.badge != null ? p.badge.rank : 0;
        }

        private static float Hypot(double dx, double dz) => (float)Math.Sqrt(dx * dx + dz * dz);
    }
}
