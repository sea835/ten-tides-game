using System;
using System.Collections.Generic;
using UnityEngine;
using TenTides.Localization;

namespace TenTides.UI
{
    public enum TeamSide
    {
        None = 0,
        Blue = 1,
        Red = 2
    }

    public enum HitmarkerKind
    {
        None = 0,
        Normal = 1,
        Headshot = 2,
        Kill = 3
    }

    public enum FireMode
    {
        Semi = 0,
        Auto = 1,
        SingleShot = 2
    }

    public enum MatchPhase
    {
        Prep = 0,
        Battle = 1,
        Ended = 2
    }

    public struct WeaponSlotData
    {
        public string Label;
        public int Mag;
        public bool IsActive;
    }

    public struct KillfeedEntry
    {
        public long SequenceId;
        public string KillerName;
        public string VictimName;
        public string WeaponLabel;
        /// <summary>Giờ của <see cref="HudModel.Clock"/> lúc đẩy vào (để dòng tự ẩn).</summary>
        public float PushedAt;
        public bool IsHeadshot;
        public bool IsLocalInvolved;
        /// <summary>Hạ nhầm đồng đội (killer và victim cùng đội): dòng tô đỏ, ghi chú "nhầm đồng đội".</summary>
        public bool IsTeamkill;
        public int KillerRank;
        public int VictimRank;
    }

    public struct FlagState
    {
        public string Id;
        public string Name;
        public TeamSide Owner;
        /// <summary>Normalized progress: -1 (Red) to +1 (Blue).</summary>
        public float Progress;
        public float WorldX;
        public float WorldZ;
        public float Radius;
        /// <summary>Mặt trận: cờ khoá, chưa chiếm được.</summary>
        public bool Locked;
        /// <summary>Cờ khoá sắp mở: số giây còn lại (0 = không).</summary>
        public int OpensIn;
    }

    public struct CaptureState
    {
        public bool Active;
        public string FlagId;
        public string FlagName;
        public TeamSide Owner;
        public float Progress;
        public int BlueCount;
        public int RedCount;
        public bool IsSupplyNearby;
    }

    public struct MinimapMate
    {
        public float WorldX;
        public float WorldZ;
        /// <summary>Độ cao (web y); chỉ dùng khi <see cref="HasPose"/>.</summary>
        public float Y;
        /// <summary>Yaw web (rotY): nhìn về (sin, cos).</summary>
        public float YawRad;
        public bool HasPose;
        public bool NeedsAid;
    }

    /// <summary>Tiếng súng địch nghe được (từ tin "shot" máy đã nhận).</summary>
    public struct ShotPing
    {
        public string Id;
        public float WorldX;
        public float WorldZ;
        public float Age;
    }

    public struct SquadMemberState
    {
        public string Name;
        public string RoleTag;
        public float Hp;
        public bool Alive;
        public bool InVehicle;
    }

    public struct KillerBannerState
    {
        public bool Active;
        public string KillerName;
        public string WeaponLabel;
        public bool IsHeadshot;
        public string RankName;
    }

    /// <summary>
    /// Pure C# HUD presentation state decoupled from networking (TenTides.Net).
    /// </summary>
    public sealed class HudModel
    {
        public const int DefaultMaxKillfeed = 5;
        public const int MaxFlags = 8;
        public const int MaxSquadMembers = 5;
        public const float DefaultHitmarkerDuration = 0.26f;
        public const float DefaultDamageTextDuration = 0.80f;

        // --- Player status ---
        public bool IsAlive = true;
        public bool InVehicle;
        public float Hp = 100f;
        public float MaxHp = 100f;
        public int ArmorLevel;
        public float ArmorRatio;
        public int HelmetLevel;
        public float HelmetRatio;
        public int FragCount;
        public int SmokeCount;
        public int FlashCount;
        public int MineCount;
        public int BandageCount;
        /// <summary>Đèn gắn súng đang bật: biểu tượng cạnh ô đạn.</summary>
        public bool LightOn;
        public int MedkitCount;
        public int ActiveItemSlot; // 4=frag, 5=smoke, 6=flash, 7=mine, 0=gun
        public int Money;

        // --- Weapons & ammo ---
        public readonly WeaponSlotData[] WeaponSlots = new WeaponSlotData[3];
        public int ActiveWeaponIndex;
        public string WeaponName = string.Empty;
        public FireMode FireMode = FireMode.Auto;
        public string AmmoTypeName = string.Empty;
        public int MagAmmo;
        public int ReserveAmmo;
        /// <summary>Sức chứa băng của súng đang cầm (0 = chưa biết): dùng để báo "sắp hết đạn" (≤ 25 %).</summary>
        public int MagCapacity;
        /// <summary>Đang thay đạn (kit.reloading của mình): số đạn đổi màu + nhãn "ĐANG NẠP ĐẠN".</summary>
        public bool IsReloading;

        // --- Crosshair & aiming ---
        public float SpreadRad = 0.012f;
        public float FovDeg = 70f;
        public bool IsAiming;
        public bool IsScoped;
        public bool IsFirstPerson = true;

        // --- Hiệu ứng mép màn hình và dưới tâm ngắm ---
        /// <summary>Ống ngắm có kính: dữ liệu để vẽ bóng mép, vạch ngắm, vạch bù đạn rơi (B-GUN-6).</summary>
        public readonly ScopeState Scope = new ScopeState();
        /// <summary>Áp chế khi đạn sượt sát đầu (B-GUN-7).</summary>
        public readonly SuppressionState Suppression = new SuppressionState();
        /// <summary>Mũi tên hướng bị bắn quanh tâm màn hình.</summary>
        public readonly HurtTracker Hurts = new HurtTracker();
        /// <summary>Dãy đầu lâu dưới tâm ngắm mỗi lần hạ gục (B-UI-1).</summary>
        public readonly KillSkullTracker Skulls = new KillSkullTracker();
        /// <summary>Dòng "+100 XP · Hạ gục" và "Lên quân hàm …!" giữa màn hình (message xp của server).</summary>
        public readonly XpFeedState XpFeed = new XpFeedState();

        // --- Hitmarker & damage feedback ---
        public HitmarkerKind HitKind;
        public bool HitArmor;
        public int HitDamage;
        public float HitmarkerRemaining;
        public float HitmarkerDuration = DefaultHitmarkerDuration;
        public float DamageTextRemaining;

        // --- Compass ---
        /// <summary>Camera yaw in radians (0 = North -Z, decreasing clockwise toward East +X, matching web look.yaw).</summary>
        public float CompassYawRad;

        // --- Top bar / scores / match timer / flags ---
        public bool IsWarMode = true;
        /// <summary>Hải chiến: NavalHud có thẻ tàu + đồng hồ riêng ở trên, nên ẩn thanh trên của BattleHud (như web).</summary>
        public bool IsNavalMode;
        /// <summary>Chế độ Chiến trường (War) không giới hạn thời gian nên ẩn đồng hồ trận.</summary>
        public bool HasTimeLimit => !IsWarMode;
        public MatchPhase Phase = MatchPhase.Battle;
        public TeamSide MySide = TeamSide.Blue;
        public int TicketsBlue = 300;
        public int TicketsRed = 300;
        public int MaxTickets = 300;
        public float TimeLeftSeconds = 600f;
        public int AliveCount = 100;
        public int Kills;
        public bool ZoneShrinking;
        public float ZoneTimeLeftSeconds;
        public readonly List<FlagState> Flags = new List<FlagState>(MaxFlags);
        public CaptureState Capture;

        // --- Alerts / notices ---
        public string ToastText = string.Empty;
        public float ToastRemaining;
        public string ActionProgressText = string.Empty;
        public float OutsideZoneDistanceMeters;
        public KillerBannerState KillerBanner;

        // --- Minimap ---
        public float PlayerX;
        public float PlayerZ;
        public float PlayerYawRad;
        public float MapHalfSize = 512f;
        public float MinimapSpan = 380f;
        public float ZoneX;
        public float ZoneZ;
        public float ZoneRadius;
        public float NextZoneX;
        public float NextZoneZ;
        public float NextZoneRadius;
        public readonly List<MinimapMate> Teammates = new List<MinimapMate>(64);
        public int MinimapVersion { get; private set; }

        // --- W30: bản đồ nhỏ ---
        public bool MinimapNorthUp = true;
        public float PlayerY;
        /// <summary>Đồng đội kèm hướng nhìn, độ cao (MinimapFeed ghi); rỗng thì vẽ <see cref="Teammates"/>.</summary>
        public readonly List<MinimapMate> Allies = new List<MinimapMate>(64);
        public readonly List<ShotPing> Shots = new List<ShotPing>(32);
        /// <summary>Nền bản đồ đã vẽ sẵn (null khi chưa nạp).</summary>
        public MinimapBackground MapBackground;

        /// <summary>Một người bắn chỉ có một dấu: bắn tiếp thì dời dấu và đếm lại.</summary>
        public void AddShot(string id, float x, float z)
        {
            var ping = new ShotPing { Id = id, WorldX = x, WorldZ = z };
            for (int i = 0; i < Shots.Count; i++)
            {
                if (Shots[i].Id != id) continue;
                Shots[i] = ping;
                MinimapVersion++;
                return;
            }

            Shots.Add(ping);
            MinimapVersion++;
        }

        // --- W30: vết thương, thanh hành động, HUD theo ngữ cảnh ---
        /// <summary>Bit <c>wounds</c> của mình (hợp đồng W30).</summary>
        public int Wounds;
        /// <summary>Đang giữ Tab: hiện mọi khung.</summary>
        public bool ShowAll;
        /// <summary>Đồng hồ HUD (giây), tăng trong <see cref="TickTimers"/>.</summary>
        public float Clock;
        public string ActionText { get; private set; } = string.Empty;
        /// <summary>0..1; âm là ẩn.</summary>
        public float ActionProgress { get; private set; } = -1f;

        /// <summary>
        /// Vòng tiến độ garô / kéo / lắp (W30-move, W30-bag). <paramref name="progress"/> âm là ẩn: chỉ gọi lúc việc của mình kết thúc,
        /// đừng gọi mỗi khung khi rảnh vì sẽ xoá vòng của hệ khác.
        /// </summary>
        public void SetAction(string text, float progress)
        {
            bool on = progress >= 0f;
            ActionText = on ? text ?? string.Empty : string.Empty;
            ActionProgress = on ? Mathf.Clamp01(progress) : -1f;
        }

        // --- Squad ---
        public string SquadTitle = string.Empty;
        public readonly List<SquadMemberState> SquadMembers = new List<SquadMemberState>(MaxSquadMembers);

        // --- Killfeed ---
        private readonly List<KillfeedEntry> _killfeed = new List<KillfeedEntry>(16);
        private int _maxKillfeed = DefaultMaxKillfeed;
        private long _nextKillSeq = 1;

        public int MaxKillfeed
        {
            get => _maxKillfeed;
            set
            {
                _maxKillfeed = Mathf.Max(1, value);
                TrimKillfeed();
            }
        }

        public IReadOnlyList<KillfeedEntry> Killfeed => _killfeed;
        public int KillfeedVersion { get; private set; }

        public void PushKill(KillfeedEntry entry)
        {
            if (entry.SequenceId <= 0)
            {
                entry.SequenceId = _nextKillSeq++;
            }

            entry.PushedAt = Clock;
            _killfeed.Add(entry);
            TrimKillfeed();
            KillfeedVersion++;
        }

        public void ClearKillfeed()
        {
            if (_killfeed.Count == 0)
            {
                return;
            }

            _killfeed.Clear();
            KillfeedVersion++;
        }

        public void MarkMinimapDirty()
        {
            MinimapVersion++;
        }

        public void TriggerHitmarker(HitmarkerKind kind, int damage = 0, bool armor = false)
        {
            HitKind = kind;
            HitDamage = damage;
            HitArmor = armor;
            HitmarkerDuration = DefaultHitmarkerDuration;
            HitmarkerRemaining = kind == HitmarkerKind.None ? 0f : DefaultHitmarkerDuration;
            DamageTextRemaining = damage > 0 && kind != HitmarkerKind.Kill ? DefaultDamageTextDuration : 0f;
        }

        public void ShowToast(string text, float durationSeconds = 1.8f)
        {
            ToastText = text ?? string.Empty;
            ToastRemaining = string.IsNullOrEmpty(ToastText) ? 0f : Mathf.Max(0f, durationSeconds);
        }

        public void TickTimers(float deltaTime)
        {
            if (deltaTime <= 0f)
            {
                return;
            }

            Clock += deltaTime;
            for (int i = Shots.Count - 1; i >= 0; i--)
            {
                ShotPing s = Shots[i];
                s.Age += deltaTime;
                if (s.Age >= MinimapMath.ShotSeconds) Shots.RemoveAt(i);
                else Shots[i] = s;
                MinimapVersion++;
            }

            if (HitmarkerRemaining > 0f)
            {
                HitmarkerRemaining = Mathf.Max(0f, HitmarkerRemaining - deltaTime);
                if (HitmarkerRemaining <= 0f)
                {
                    HitKind = HitmarkerKind.None;
                }
            }

            if (DamageTextRemaining > 0f)
            {
                DamageTextRemaining = Mathf.Max(0f, DamageTextRemaining - deltaTime);
                if (DamageTextRemaining <= 0f)
                {
                    HitDamage = 0;
                }
            }

            Suppression.Tick(deltaTime);
            Hurts.Tick(deltaTime);
            Skulls.Tick(deltaTime);

            if (ToastRemaining > 0f)
            {
                ToastRemaining = Mathf.Max(0f, ToastRemaining - deltaTime);
                if (ToastRemaining <= 0f)
                {
                    ToastText = string.Empty;
                }
            }
        }

        private void TrimKillfeed()
        {
            while (_killfeed.Count > _maxKillfeed)
            {
                _killfeed.RemoveAt(0);
            }
        }

        /// <summary>
        /// Formats seconds as "m:ss" matching web client (NavalHud.tsx, Objectives.tsx, ui.tsx).
        /// </summary>
        public static string FormatTimeMmSs(float seconds)
        {
            if (float.IsNaN(seconds) || float.IsInfinity(seconds) || seconds <= 0f)
            {
                return "0:00";
            }

            int totalSeconds = Mathf.FloorToInt(seconds);
            int minutes = totalSeconds / 60;
            int secs = totalSeconds % 60;
            return $"{minutes}:{secs:00}";
        }

        /// <summary>
        /// Trả về false cho chế độ không giới hạn thời gian (Chiến trường / War).
        /// </summary>
        public static bool ModeHasTimeLimit(string mode) => mode != "war";

        /// <summary>
        /// Converts camera yaw (rad) to compass heading degrees [0, 360) matching BattleHud.tsx.
        /// </summary>
        public static float ComputeCompassHeadingDegrees(float yawRad)
        {
            float deg = (-yawRad * Mathf.Rad2Deg) % 360f;
            if (deg < 0f)
            {
                deg += 360f;
            }

            return deg >= 360f ? deg - 360f : deg;
        }

        /// <summary>
        /// Computes crosshair tick gap in UI pixels from weapon spread (rad) and vertical FOV (deg), matching BattleHud.tsx.
        /// </summary>
        public static float ComputeCrosshairGapPx(float spreadRad, float fovDeg, float viewportHeightPx)
        {
            float clampedFov = Mathf.Clamp(fovDeg, 10f, 170f);
            float halfTan = Mathf.Tan(clampedFov * 0.5f * Mathf.Deg2Rad);
            float height = viewportHeightPx > 1f ? viewportHeightPx : 1080f;
            float pxPerRad = height * 0.5f / Mathf.Max(0.0001f, halfTan);
            float tanSpread = Mathf.Tan(Mathf.Max(0f, spreadRad));
            return Mathf.Clamp(tanSpread * pxPerRad, 3f, 60f);
        }

        public static string FireModeLabel(FireMode mode)
        {
            switch (mode)
            {
                case FireMode.Auto:
                    return Loc.Tr("LIÊN THANH");
                case FireMode.SingleShot:
                    return Loc.Tr("PHÓNG TỪNG QUẢ");
                default:
                    return Loc.Tr("BÁN TỰ ĐỘNG");
            }
        }
    }
}
