using System;
using System.Collections.Generic;
using UnityEngine;

namespace TenTides.Audio.Detail
{
    /// <summary>
    /// Sự kiện âm thanh chi tiết chiến trường (NEXT-PLAN B-AUD-8): lựu đạn, khí tài, vỏ đạn, sập nhà, xác xe, UI trận.
    /// Mỗi sự kiện có một dòng trong <see cref="DetailSfxTable"/> và một ca test.
    /// </summary>
    public enum DetailEvent
    {
        /// <summary>Rút chốt lựu đạn (của mình). TS: guns.ts dòng 1805 (playPinPull)</summary>
        PinPull = 0,
        /// <summary>Cần bẩy (thìa) lựu đạn bật ra khi ném. TS: guns.ts dòng 1820 (playSpoon)</summary>
        Spoon,
        /// <summary>Vút tay khi ném lựu đạn (của mình). TS: guns.ts dòng 1434 (playThrow)</summary>
        Throw,
        /// <summary>Lựu đạn nảy trên bề mặt. TS: Effects.tsx dòng 988, guns.ts dòng 1449 (playGrenadeBounce)</summary>
        GrenadeBounce,
        /// <summary>Mìn bíp khi gài và tách trước khi nổ. TS: Effects.tsx dòng 650, guns.ts dòng 1480 (playMineBeep)</summary>
        MineBeep,
        /// <summary>Đặt hộp đạn. TS: gadgets.ts dòng 32–49 (playPlace "box")</summary>
        PlaceBox,
        /// <summary>Đặt bao cát. TS: gadgets.ts dòng 32–49 (playPlace "sandbag")</summary>
        PlaceSandbag,
        /// <summary>Gài mìn (cạch kim loại nhỏ). TS: gadgets.ts dòng 32–49 (playPlace "mine")</summary>
        PlaceMine,
        /// <summary>Mỏ lết gõ vào vỏ xe khi sửa. TS: gadgets.ts dòng 51–61 (playWrench)</summary>
        Wrench,
        /// <summary>Bơm Adrenaline. TS: gadgets.ts dòng 19–30 (playInject)</summary>
        Inject,
        /// <summary>Vung dao (của mình). TS: guns.ts dòng 1734 (playKnifeSwing)</summary>
        KnifeSwing,
        /// <summary>Dao đâm vào người ("phập"). TS: guns.ts dòng 1745 (playKnifeHit flesh)</summary>
        KnifeHitFlesh,
        /// <summary>Dao trúng vật cứng (kim loại cào rít). TS: guns.ts dòng 1745 (playKnifeHit)</summary>
        KnifeHitHard,
        /// <summary>Vỏ đạn đồng rơi xuống nền cứng. TS: Casings.tsx dòng 103, guns.ts dòng 1620 (playShellDrop brass hard)</summary>
        ShellBrass,
        /// <summary>Vỏ đạn shotgun rơi xuống nền cứng. TS: guns.ts dòng 1620 (playShellDrop shotgun)</summary>
        ShellShotgun,
        /// <summary>Vỏ đạn rơi xuống nền mềm (cỏ, đất): chỉ còn tiếng bịch. TS: guns.ts dòng 1620 (surface soft)</summary>
        ShellSoft,
        /// <summary>Tường, vách vỡ. TS: Wreckage.tsx dòng 263, guns.ts dòng 1338 (playCrumble big 0)</summary>
        CrumbleSmall,
        /// <summary>Cả toà nhà sập. TS: Wreckage.tsx dòng 225, guns.ts dòng 1338 (playCrumble big 1)</summary>
        CrumbleBig,
        /// <summary>Kim loại xác xe cháy kêu cọt kẹt (tổng hợp lúc chạy; bản web chưa có).</summary>
        WreckCreak,
        /// <summary>Xác xe cháy lách tách (vòng lặp amb_fire theo khoảng cách; bản web chưa có).</summary>
        WreckBurn,
        /// <summary>Ngoài vùng an toàn, bị trừ máu. TS: BattleHud.tsx dòng 681, guns.ts dòng 1547 (playZoneTick)</summary>
        ZoneTick,
        /// <summary>Đếm ngược pha chuẩn bị (5 giây cuối). TS: BattleHud.tsx dòng 642, guns.ts dòng 1557 (playCountdown)</summary>
        CountdownTick,
        /// <summary>Tiếng "BẮT ĐẦU" khi đếm về 0. TS: BattleHud.tsx dòng 642 (playCountdown final)</summary>
        CountdownGo,
        /// <summary>Mua đồ ("ka-ching"). TS: BattleHud.tsx dòng 781, guns.ts dòng 1606 (playBuy)</summary>
        Buy,
        /// <summary>Tiếng nhấn thông báo chuỗi hạ. TS: killConfirm.ts dòng 87, guns.ts dòng 1196 (playStreakStinger)</summary>
        StreakStinger
    }

    /// <summary>Bề mặt cho tiếng rơi/nảy: chọn nhóm va chạm phụ, cao độ và độ cứng.</summary>
    public enum DetailSurface
    {
        Concrete = 0,
        Dirt,
        Metal,
        Wood,
        Water,
        Sand,
        Mud
    }

    /// <summary>Một dòng của bảng: nhóm mẫu, độ to, tầm nghe, bus. Dữ liệu thuần, không đụng Unity.</summary>
    public sealed class DetailSfxSpec
    {
        /// <summary>Nhóm trong SampleBank. Rỗng nếu sự kiện là tiếng tổng hợp.</summary>
        public readonly string Group;

        /// <summary>Chỉ chọn các biến thể có id Freesound này (null = mọi biến thể). Dùng như `ids` của web.</summary>
        public readonly int[] Ids;

        /// <summary>Độ to gốc, đã nhân hệ số của mẫu như bản web (độ to voice x độ to buffer).</summary>
        public readonly float Volume;

        public readonly Bus Bus;

        /// <summary>Phát có vị trí trong thế giới (tiếng của người khác) hay 2D (tiếng của mình, giao diện).</summary>
        public readonly bool Positional;

        /// <summary>Tầm nghe tối đa (m). Xa hơn thì bỏ.</summary>
        public readonly float Hearing;

        public readonly VoicePriority Priority;

        /// <summary>Tiếng truyền chậm theo tốc độ âm thanh 343 m/s (chỉ cho tiếng to, vang xa).</summary>
        public readonly bool SpeedOfSound;

        public DetailSfxSpec(string group, int[] ids, float volume, Bus bus, bool positional, float hearing, VoicePriority priority, bool speedOfSound = false)
        {
            Group = group ?? "";
            Ids = ids;
            Volume = volume;
            Bus = bus;
            Positional = positional;
            Hearing = hearing;
            Priority = priority;
            SpeedOfSound = speedOfSound;
        }
    }

    /// <summary>
    /// Bảng sự kiện → mẫu và độ to, port từ sound/gadgets.ts và sound/guns.ts. Mẫu ghi âm có sẵn của web giữ nguyên id
    /// (grenade_pin 876008 / 259553, place 481903 / 434781, shell_brass 778028 / 773860 / 620929).
    /// Độ to = `level` của voice() nhân độ to buffer (v.buffer(..., gain)) như web; mẫu Unity nhập có normalize nên độ to
    /// tương đối giữa các nhóm đặt ở đây.
    /// </summary>
    public static class DetailSfxTable
    {
        private static readonly int[] PinIds = { 876008 };
        private static readonly int[] SpoonIds = { 259553 };
        private static readonly int[] BoxIds = { 481903 };
        private static readonly int[] SandbagIds = { 434781 };
        private static readonly int[] BrassIds = { 778028 };
        private static readonly int[] ShotgunIds = { 773860, 620929 };

        private static readonly Dictionary<DetailEvent, DetailSfxSpec> Specs = Build();

        private static Dictionary<DetailEvent, DetailSfxSpec> Build()
        {
            var d = new Dictionary<DetailEvent, DetailSfxSpec>();
            // Của mình: 2D, ưu tiên cao nhất.
            // TS: guns.ts dòng 1805–1818 (voice local 0.4, buffer 0.8)
            d[DetailEvent.PinPull] = new DetailSfxSpec("grenade_pin", PinIds, 0.32f, Bus.Sfx, false, AudioDefaults.DefaultHearing, VoicePriority.Self);
            // TS: guns.ts dòng 1820–1840 (spatial 25 m, voice fx 0.3, buffer 0.8)
            d[DetailEvent.Spoon] = new DetailSfxSpec("grenade_pin", SpoonIds, 0.24f, Bus.Sfx, true, 25f, VoicePriority.Combat);
            // TS: guns.ts dòng 1434–1447 (voice local 0.45)
            d[DetailEvent.Throw] = new DetailSfxSpec("grenade_throw", null, 0.45f, Bus.Sfx, false, AudioDefaults.DefaultHearing, VoicePriority.Self);
            // TS: guns.ts dòng 1449 (spatial 45 m, voice fx 0.4)
            d[DetailEvent.GrenadeBounce] = new DetailSfxSpec("grenade_bounce", null, 0.4f, Bus.Sfx, true, 45f, VoicePriority.Combat);
            // TS: guns.ts dòng 1480–1490 (spatial 40 m, voice fx 0.4)
            d[DetailEvent.MineBeep] = new DetailSfxSpec("mine_beep", null, 0.4f, Bus.Sfx, true, 40f, VoicePriority.Combat);
            // TS: gadgets.ts dòng 32–49 (playSample "place" volume 0.7, hearing 40)
            d[DetailEvent.PlaceBox] = new DetailSfxSpec("place", BoxIds, 0.7f, Bus.Sfx, true, 40f, VoicePriority.Vital);
            d[DetailEvent.PlaceSandbag] = new DetailSfxSpec("place", SandbagIds, 0.7f, Bus.Sfx, true, 40f, VoicePriority.Vital);
            // Mìn: web tổng hợp "cạch" kim loại nhỏ (vuông 1800 Hz + nhiễu 3 kHz); Unity dùng cú va kim loại nhỏ.
            d[DetailEvent.PlaceMine] = new DetailSfxSpec("impact_metal", null, 0.3f, Bus.Sfx, true, 40f, VoicePriority.Vital);
            // TS: gadgets.ts dòng 51–61 (playSample "wrench" volume 0.45, hearing 35)
            d[DetailEvent.Wrench] = new DetailSfxSpec("wrench", null, 0.45f, Bus.Sfx, true, 35f, VoicePriority.Combat);
            // TS: gadgets.ts dòng 19–30 (playSample "inject" volume 0.6)
            d[DetailEvent.Inject] = new DetailSfxSpec("inject", null, 0.6f, Bus.Sfx, false, AudioDefaults.DefaultHearing, VoicePriority.Self);
            // TS: guns.ts dòng 1734–1742 (voice local 0.35)
            d[DetailEvent.KnifeSwing] = new DetailSfxSpec("knife_swing", null, 0.35f, Bus.Sfx, false, AudioDefaults.DefaultHearing, VoicePriority.Self);
            // TS: guns.ts dòng 1745–1768 (spatial 25 m, voice fx 0.45, buffer 0.8)
            d[DetailEvent.KnifeHitFlesh] = new DetailSfxSpec("impact_flesh", null, 0.36f, Bus.Sfx, true, 25f, VoicePriority.Combat);
            d[DetailEvent.KnifeHitHard] = new DetailSfxSpec("impact_metal", null, 0.36f, Bus.Sfx, true, 25f, VoicePriority.Combat);
            // TS: guns.ts dòng 1620–1658 (spatial 12 m, voice fx 0.22 cứng / 0.12 mềm, buffer 0.8 / 0.6)
            d[DetailEvent.ShellBrass] = new DetailSfxSpec("shell_brass", BrassIds, 0.18f, Bus.Sfx, true, 12f, VoicePriority.Distant);
            d[DetailEvent.ShellShotgun] = new DetailSfxSpec("shell_brass", ShotgunIds, 0.18f, Bus.Sfx, true, 12f, VoicePriority.Distant);
            d[DetailEvent.ShellSoft] = new DetailSfxSpec("shell_soft", null, 0.10f, Bus.Sfx, true, 12f, VoicePriority.Distant);
            // TS: guns.ts dòng 1338–1371 (spatial 120 / 400 m, voice fx 0.6 / 1.1, buffer 0.7 / 1.0)
            d[DetailEvent.CrumbleSmall] = new DetailSfxSpec("crumble", null, 0.42f, Bus.Sfx, true, 120f, VoicePriority.Combat, true);
            d[DetailEvent.CrumbleBig] = new DetailSfxSpec("crumble", null, 1.1f, Bus.Sfx, true, 400f, VoicePriority.Vital, true);
            // Xác xe: tiếng kêu tổng hợp (DetailSynth) và vòng lặp lửa cháy; nghe trong ~45 m.
            d[DetailEvent.WreckCreak] = new DetailSfxSpec("", null, 0.5f, Bus.Sfx, true, WreckCreakRange, VoicePriority.Distant);
            d[DetailEvent.WreckBurn] = new DetailSfxSpec("amb_fire", null, 0.5f, Bus.Sfx, true, WreckBurnRange, VoicePriority.Distant);
            // TS: guns.ts dòng 1547–1555, 1557–1570, 1606–1616 (voice ui bus ui 0.4 / 0.45 / 0.45)
            d[DetailEvent.ZoneTick] = new DetailSfxSpec("ui_zone_tick", null, 0.4f, Bus.Ui, false, AudioDefaults.DefaultHearing, VoicePriority.Self);
            d[DetailEvent.CountdownTick] = new DetailSfxSpec("ui_countdown", null, 0.45f, Bus.Ui, false, AudioDefaults.DefaultHearing, VoicePriority.Self);
            d[DetailEvent.CountdownGo] = new DetailSfxSpec("ui_countdown_go", null, 0.45f, Bus.Ui, false, AudioDefaults.DefaultHearing, VoicePriority.Self);
            d[DetailEvent.Buy] = new DetailSfxSpec("ui_buy", null, 0.45f, Bus.Ui, false, AudioDefaults.DefaultHearing, VoicePriority.Self);
            // Tổng hợp (HitSynth.RenderStreak), bus UI.
            d[DetailEvent.StreakStinger] = new DetailSfxSpec("", null, 1f, Bus.Ui, false, AudioDefaults.DefaultHearing, VoicePriority.Self);
            return d;
        }

        /// <summary>Xác xe nghe được kêu trong chừng này mét.</summary>
        public const float WreckCreakRange = 45f;

        /// <summary>Xác xe nghe được cháy trong chừng này mét.</summary>
        public const float WreckBurnRange = 40f;

        public static int Count => Specs.Count;

        public static DetailSfxSpec Get(DetailEvent ev)
        {
            if (!Specs.TryGetValue(ev, out DetailSfxSpec spec))
            {
                throw new ArgumentOutOfRangeException(nameof(ev), ev, "Sự kiện chưa có dòng trong bảng");
            }

            return spec;
        }

        /// <summary>Mọi nhóm mẫu bảng cần (bỏ nhóm rỗng của tiếng tổng hợp), cho test kiểm kho mẫu đủ.</summary>
        public static IEnumerable<string> RequiredGroups()
        {
            var seen = new HashSet<string>();
            foreach (KeyValuePair<DetailEvent, DetailSfxSpec> kv in Specs)
            {
                if (!string.IsNullOrEmpty(kv.Value.Group) && seen.Add(kv.Value.Group)) yield return kv.Value.Group;
            }

            foreach (DetailSurface s in Enum.GetValues(typeof(DetailSurface)))
            {
                string g = DetailSurfaces.ImpactGroup(s);
                if (seen.Add(g)) yield return g;
            }
        }
    }

    /// <summary>Bề mặt: nhận diện từ tên vật liệu, nhóm va chạm phụ, cao độ, độ mềm. Thuần.</summary>
    public static class DetailSurfaces
    {
        /// <summary>
        /// Đoán bề mặt từ tên (tên vật liệu vật lý, tên đối tượng, "mat" của khối map). Không nhận ra → bê tông (cứng).
        /// Khối "sandbag" của map tính là đất (mềm), như Wreckage.tsx dòng 263.
        /// </summary>
        public static DetailSurface FromName(string name)
        {
            if (string.IsNullOrEmpty(name)) return DetailSurface.Concrete;
            string n = name.ToLowerInvariant();
            if (n.Contains("metal") || n.Contains("steel") || n.Contains("iron") || n.Contains("tole")) return DetailSurface.Metal;
            if (n.Contains("wood") || n.Contains("plank") || n.Contains("timber") || n.Contains("deck")) return DetailSurface.Wood;
            if (n.Contains("water") || n.Contains("river")) return DetailSurface.Water;
            if (n.Contains("sandbag")) return DetailSurface.Dirt;
            if (n.Contains("mud") || n.Contains("swamp") || n.Contains("bog")) return DetailSurface.Mud;
            if (n.Contains("sand")) return DetailSurface.Sand;
            if (n.Contains("dirt") || n.Contains("grass") || n.Contains("soil") || n.Contains("terrain") || n.Contains("snow")) return DetailSurface.Dirt;
            return DetailSurface.Concrete;
        }

        /// <summary>Nhóm tiếng va chạm của bề mặt (cùng nhóm với đạn trúng).</summary>
        public static string ImpactGroup(DetailSurface s)
        {
            switch (s)
            {
                case DetailSurface.Dirt: return "impact_dirt";
                case DetailSurface.Sand: return "impact_sand";
                case DetailSurface.Mud: return "impact_mud";
                case DetailSurface.Metal: return "impact_metal";
                case DetailSurface.Wood: return "impact_wood";
                case DetailSurface.Water: return "impact_water";
                default: return "impact_concrete";
            }
        }

        /// <summary>Nền mềm: vỏ đạn rơi chỉ còn tiếng bịch (web: `surface === "soft"`).</summary>
        public static bool IsSoft(DetailSurface s)
        {
            return s == DetailSurface.Dirt || s == DetailSurface.Water || s == DetailSurface.Sand || s == DetailSurface.Mud;
        }

        /// <summary>Cao độ của tiếng nảy: kim loại sáng hơn, đất/bùn trầm hơn.</summary>
        public static float BouncePitch(DetailSurface s)
        {
            switch (s)
            {
                case DetailSurface.Metal: return 1.12f;
                case DetailSurface.Wood: return 0.96f;
                case DetailSurface.Sand: return 0.88f;
                case DetailSurface.Dirt: return 0.82f;
                case DetailSurface.Mud: return 0.72f;
                case DetailSurface.Water: return 0.75f;
                default: return 1f;
            }
        }

        /// <summary>Độ to lớp va chạm phụ (nhân độ to nảy): đất gần như chỉ còn cú bịch, kim loại ngân hơn.</summary>
        public static float BounceLayer(DetailSurface s)
        {
            switch (s)
            {
                case DetailSurface.Metal: return 0.7f;
                case DetailSurface.Wood: return 0.5f;
                case DetailSurface.Water: return 0.9f;
                case DetailSurface.Mud: return 0.55f;
                case DetailSurface.Sand: return 0.42f;
                case DetailSurface.Dirt: return 0.35f;
                default: return 0.45f;
            }
        }

        /// <summary>
        /// Độ to tiếng nảy theo tốc độ va (m/s). Va yếu (lăn, trượt) im; va mạnh tới `Full` thì to hết.
        /// Web chỉ kêu khi quả bật lên sau khi rơi (Effects.tsx dòng 986–988); ở đây gom thành một ngưỡng tốc độ.
        /// </summary>
        public static float BounceStrength(float impactSpeed)
        {
            const float min = 0.9f;
            const float full = 6f;
            if (impactSpeed < min) return 0f;
            return Mathf.Clamp(0.3f + 0.7f * (impactSpeed - min) / (full - min), 0.3f, 1f);
        }
    }
}
