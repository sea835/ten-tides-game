// Bảng thông số và công thức trộn tiếng súng (client/src/game/sound/guns.ts): hồ sơ từng nhóm súng, công thức tiếng nổ dựng
// sẵn (Blast), băm tên súng ra âm sắc riêng, mẫu ghi âm từng khẩu, và mức của từng lớp trong một phát (phần khô, đuôi vang,
// thump trầm, phản xạ sớm trong nhà, tiếng dội vách, dội đồi xa). Thuần C#, không đụng UnityEngine; số ngẫu nhiên của TS
// (Math.random trong rand) thành tham số 0–1 để test đối chiếu được.
//
// Phần thêm so với web (không có trong TS, ghi rõ ở từng chỗ): chuyển gần/xa bằng crossfade 100–220 m thay ngưỡng cứng 140 m.
using System;

namespace TenTides.Core.Audio
{
    /// <summary>Công thức tiếng nổ dựng sẵn của một khẩu (TS: interface Blast, guns.ts dòng 387–408).</summary>
    public sealed class GunBlast
    {
        /// <summary>Sóng N siêu thanh: độ to.</summary>
        public double Crack;
        /// <summary>Sóng N: độ dài (ms).</summary>
        public double NWave;
        /// <summary>Tiếng "tách" dải rộng ở đầu.</summary>
        public double Click;
        /// <summary>Độ bão hoà (tanh) cho cú đấm.</summary>
        public double Drive;
        /// <summary>Thân trầm: từ Hz, đến Hz, thời gian tắt (s), độ to.</summary>
        public double[] Body;
        /// <summary>Khối hơi đầu nòng: lọc thấp (Hz), thời gian tắt (s), độ to.</summary>
        public double[] Puff;
        /// <summary>Hai cộng hưởng "bark": Hz, Q, thời gian tắt (s), độ to.</summary>
        public double[] Bark;
        public double[] Bark2;
        /// <summary>Độ dài phần khô (s).</summary>
        public double Dry;
        /// <summary>Đuôi vang: độ dài (s), lọc thấp (Hz), độ "lăn" 0–1, số tiếng dội rời.</summary>
        public double[] Tail;

        public GunBlast Clone() => new GunBlast
        {
            Crack = Crack, NWave = NWave, Click = Click, Drive = Drive,
            Body = (double[])Body.Clone(), Puff = (double[])Puff.Clone(), Bark = (double[])Bark.Clone(), Bark2 = (double[])Bark2.Clone(),
            Dry = Dry, Tail = (double[])Tail.Clone(),
        };
    }

    /// <summary>Hồ sơ tiếng của một nhóm súng (TS: interface GunProfile, guns.ts dòng 697–707).</summary>
    public sealed class GunProfile
    {
        /// <summary>Độ to phần khô.</summary>
        public readonly double Vol;
        /// <summary>Tầm nghe (m), trước khi nhân 1,15.</summary>
        public readonly double Range;
        /// <summary>Lượng gửi sang hồi âm chung.</summary>
        public readonly double Rev;
        /// <summary>Độ to đuôi vang so với phần khô.</summary>
        public readonly double TailVol;
        public readonly GunBlast Blast;

        public GunProfile(double vol, double range, double rev, double tailVol, GunBlast blast)
        {
            Vol = vol; Range = range; Rev = rev; TailVol = tailVol; Blast = blast;
        }
    }

    /// <summary>Đầu vào một phát súng cho <see cref="GunSound.Mix"/>.</summary>
    public struct GunShotInput
    {
        public string WeaponId;
        /// <summary>Nhóm súng (pistol, smg, ar, lmg, dmr, sniper, launcher, shotgun); lạ thì coi là ar.</summary>
        public string Cls;
        public double Damage;
        /// <summary>Do chính mình bắn.</summary>
        public bool Local;
        public bool Suppressed;
        /// <summary>Súng mình bắn liên thanh (phát trước cách dưới 0,2 s).</summary>
        public bool Burst;
        /// <summary>Khoảng cách nguồn → tai theo cách tính của web: hypot(dx, dz, dy·0,7). Súng mình: 0.</summary>
        public double D;
        /// <summary>Môi trường quanh chỗ nghe (súng mình) hoặc quanh chỗ bắn (người khác).</summary>
        public Acoustic Env;
        /// <summary>Ba số ngẫu nhiên 0–1 thay cho rand() của TS: cao độ, độ to, cao độ bản ghi.</summary>
        public double RRate, RLoud, RRec;
        /// <summary>Số ngẫu nhiên 0–1 cho trễ dội đồi (rand(0.35, 0.7)).</summary>
        public double RHill;
    }

    /// <summary>Mức từng lớp của một phát (cùng thang với web: mức tuyệt đối trước bộ nén của engine).</summary>
    public struct GunShotMix
    {
        /// <summary>Nghe được (trong tầm). False thì bỏ cả phát.</summary>
        public bool Audible;
        public double Range;
        /// <summary>Độ lợi theo khoảng cách của web (spatial().gain, ref 32 m); súng mình: 1.</summary>
        public double Gain;
        public double Heavy;
        /// <summary>Cao độ phần dựng sẵn (dùng cho đuôi: sqrt(Rate)).</summary>
        public double Rate;
        /// <summary>Cao độ bản ghi của khẩu.</summary>
        public double RecRate;
        public double Loud;
        public double Direct;
        public double DryLevel;
        public double TailLevel;
        public double Reverb;
        /// <summary>Bản ghi xa (d &gt; 140 m, không giảm thanh) như web.</summary>
        public bool RecDistant;
        /// <summary>Mức phát bản ghi (gần: DryLevel, giảm thanh × 1,6; xa: max(DryLevel, TailLevel·0,8)).</summary>
        public double RecLevel;
        /// <summary>Độ gần cho lớp thump (1 với súng mình, 0 ở 40 m).</summary>
        public double Near;
        /// <summary>Mức lớp thump (0 nếu Near ≤ 0,05).</summary>
        public double Thump;
        /// <summary>Lọc thấp đuôi vang (Hz).</summary>
        public double TailCut;
        /// <summary>Mức phát đuôi vang dựng sẵn (TailLevel × 0,7 gần / 0,4 xa vì bản ghi đã có đuôi ngắn).</summary>
        public double TailBufLevel;
        /// <summary>Đuôi bị cắt sau Hold giây, tắt trong Fade giây (Infinity: tự tắt).</summary>
        public double Hold, Fade;
        /// <summary>Mức gốc cho phản xạ sớm và tiếng dội vách.</summary>
        public double RoomLevel;
        /// <summary>Độ "ùng" phản xạ sớm (E.boom); 0 thì không có.</summary>
        public double Boom;
        /// <summary>Lọc thấp phản xạ sớm (Hz).</summary>
        public double BoomCut;
        /// <summary>Độ mạnh tiếng dội vách (E.slap) cho echoTaps.</summary>
        public double Slap;
        /// <summary>Số tiếng dội vách tối đa.</summary>
        public int SlapMax;
        /// <summary>Lọc thấp tiếng dội vách (Hz).</summary>
        public double SlapCut;
        /// <summary>Nhân thêm của tiếng dội vách theo khoảng cách (1 với súng mình).</summary>
        public double SlapScale;
        /// <summary>Có đợt dội đồi muộn (súng lớn, xa &gt; 110 m, không phải đồi/trong nhà).</summary>
        public bool HillEcho;
        public double HillDelay;
        public double HillLevel;
    }

    public static class GunSound
    {
        // TS: guns.ts dòng 709–750 (PROFILES). Thứ tự: pistol, smg, ar, lmg, dmr, sniper, launcher, shotgun.
        public static readonly string[] Classes = { "pistol", "smg", "ar", "lmg", "dmr", "sniper", "launcher", "shotgun" };

        private static GunBlast B(double crack, double nwave, double click, double drive, double[] body, double[] puff, double[] bark, double[] bark2, double dry, double[] tail) =>
            new GunBlast { Crack = crack, NWave = nwave, Click = click, Drive = drive, Body = body, Puff = puff, Bark = bark, Bark2 = bark2, Dry = dry, Tail = tail };

        private static readonly GunProfile[] Profiles =
        {
            // Súng lục: gọn, giòn, "bốp" nhanh, đuôi ngắn.
            new GunProfile(0.9, 300, 0.3, 0.32, B(0.35, 0.25, 1.1, 3.2, new[] { 190.0, 85, 0.022, 0.8 }, new[] { 1100.0, 0.022, 0.9 }, new[] { 2300.0, 1.3, 0.012, 1 }, new[] { 1150.0, 1.1, 0.02, 0.55 }, 0.4, new[] { 1.5, 1800, 0.15, 5 })),
            // Tiểu liên: nhẹ, nhanh, nhiều cao tần hơn, thân mỏng.
            new GunProfile(0.82, 300, 0.26, 0.28, B(0.4, 0.25, 1, 3, new[] { 210.0, 105, 0.016, 0.6 }, new[] { 1300.0, 0.017, 0.8 }, new[] { 2700.0, 1.1, 0.01, 0.9 }, new[] { 1400.0, 1, 0.016, 0.45 }, 0.32, new[] { 1.3, 2000, 0.1, 4 })),
            // Súng trường (5,56).
            new GunProfile(1, 350, 0.4, 0.42, B(1, 0.35, 1, 4.2, new[] { 160.0, 68, 0.032, 0.95 }, new[] { 750.0, 0.032, 1.05 }, new[] { 1850.0, 1.5, 0.02, 1 }, new[] { 950.0, 1.2, 0.03, 0.6 }, 0.5, new[] { 2.1, 1500, 0.35, 6 })),
            // Trung liên.
            new GunProfile(1.05, 380, 0.45, 0.46, B(1.05, 0.38, 0.9, 4.6, new[] { 118.0, 50, 0.048, 1.05 }, new[] { 580.0, 0.045, 1.1 }, new[] { 1450.0, 1.1, 0.028, 0.95 }, new[] { 680.0, 1, 0.042, 0.75 }, 0.6, new[] { 2.5, 1200, 0.45, 6 })),
            // Súng bắn tỉa bán tự động.
            new GunProfile(1.15, 450, 0.55, 0.55, B(1.3, 0.45, 1, 5, new[] { 104.0, 44, 0.065, 1.15 }, new[] { 520.0, 0.06, 1.2 }, new[] { 1500.0, 1, 0.032, 0.9 }, new[] { 700.0, 0.9, 0.05, 0.75 }, 0.85, new[] { 3.2, 1100, 0.75, 7 })),
            // Súng bắn tỉa.
            new GunProfile(1.25, 500, 0.65, 0.62, B(1.5, 0.55, 1, 5.5, new[] { 88.0, 36, 0.085, 1.25 }, new[] { 450.0, 0.075, 1.3 }, new[] { 1250.0, 0.9, 0.038, 0.85 }, new[] { 580.0, 0.8, 0.06, 0.85 }, 1.05, new[] { 4.4, 950, 1, 8 })),
            // RPG.
            new GunProfile(1.2, 420, 0.55, 0.5, B(0.1, 0.6, 0.7, 4.4, new[] { 70.0, 30, 0.09, 1.35 }, new[] { 380.0, 0.09, 1.5 }, new[] { 700.0, 0.6, 0.05, 0.9 }, new[] { 320.0, 0.6, 0.08, 0.9 }, 0.9, new[] { 3.0, 900, 0.6, 6 })),
            // Shotgun.
            new GunProfile(1.2, 320, 0.5, 0.5, B(0.25, 0.3, 0.9, 4.2, new[] { 80.0, 34, 0.075, 1.35 }, new[] { 430.0, 0.065, 1.35 }, new[] { 950.0, 0.7, 0.04, 0.95 }, new[] { 480.0, 0.7, 0.06, 0.9 }, 0.8, new[] { 2.7, 1000, 0.5, 6 })),
        };

        /// <summary>Nhân độ to chung của tiếng súng (TS: GUN_LOUDNESS, dòng 792).</summary>
        public const double GunLoudness = 1.35;
        /// <summary>Quá chừng này mét thì web dùng bản ghi tiếng súng xa (TS: DISTANT_SAMPLE, dòng 802).</summary>
        public const double DistantSample = 140;
        /// <summary>Tầm "to rõ" của tiếng súng (ref của spatial, TS dòng 834).</summary>
        public const double RefDistance = 32;

        /// <summary>Crossfade gần/xa (thêm so với web, B-AUD-3): bắt đầu và hết chuyển (m).</summary>
        public const double CrossfadeStart = 100;
        public const double CrossfadeEnd = 220;

        private static double Clamp(double v, double a, double b) => Math.Max(a, Math.Min(b, v));
        private static double Lerp(double a, double b, double t) => a + (b - a) * t;

        /// <summary>Chỉ số nhóm trong <see cref="Classes"/>; lạ thì là ar (TS: def?.class ?? "ar").</summary>
        public static int ClassIndex(string cls)
        {
            for (int i = 0; i < Classes.Length; i++)
                if (string.Equals(Classes[i], cls, StringComparison.Ordinal)) return i;
            return 2;
        }

        public static GunProfile ProfileOf(string cls) => Profiles[ClassIndex(cls)];

        /// <summary>Tầm nghe tiếng súng (m): P.range × 1,15, giảm thanh × 0,25 (TS dòng 834).</summary>
        public static double HearingRange(string cls, bool suppressed) => ProfileOf(cls).Range * 1.15 * (suppressed ? 0.25 : 1);

        /// <summary>Khoảng cách kiểu web: hypot(dx, dz, dy·0,7) (TS: spatial, dòng 131).</summary>
        public static double SpatialDistance(double dx, double dy, double dz) => JsMath.Hypot(dx, dz, dy * 0.7);

        /// <summary>Độ lợi theo khoảng cách (TS: spatial, dòng 133): (1 + d/ref)^−0,85 · (1 − (d/range)³); ngoài tầm: 0.</summary>
        public static double SpatialGain(double d, double range, double refDist = RefDistance)
        {
            if (!(d < range)) return 0;
            return Math.Pow(1 + d / refDist, -0.85) * (1 - Math.Pow(d / range, 3));
        }

        /// <summary>Băm tên súng ra số 0–1 (FNV-1a 32 bit trên mã UTF-16). TS: hash, dòng 785–789.</summary>
        public static double Hash(string s)
        {
            uint h = 2166136261;
            if (s != null)
                for (int i = 0; i < s.Length; i++) h = unchecked((h ^ s[i]) * 16777619u);
            return (h % 10000) / 10000.0;
        }

        /// <summary>Làm tiếng nổ "đanh" hơn (TS: sharpen, dòng 761–774).</summary>
        public static GunBlast Sharpen(GunBlast b, string cls)
        {
            double snap = cls == "shotgun" ? 0.6 : 1;
            GunBlast o = b.Clone();
            o.Crack = b.Crack * (1 + 0.5 * snap);
            o.NWave = b.NWave * 0.8;
            o.Click = b.Click * (1 + 0.7 * snap);
            o.Drive = b.Drive * 1.18;
            o.Body = new[] { b.Body[0], b.Body[1], b.Body[2] * 0.8, b.Body[3] * 0.85 };
            o.Puff = new[] { b.Puff[0] * 1.15, b.Puff[1] * 0.8, b.Puff[2] };
            o.Bark = new[] { b.Bark[0] * 1.15, b.Bark[1] * 1.15, b.Bark[2] * 0.8, b.Bark[3] * 1.1 };
            o.Bark2 = new[] { b.Bark2[0] * 1.1, b.Bark2[1], b.Bark2[2] * 0.85, b.Bark2[3] };
            return o;
        }

        /// <summary>Công thức riêng từng khẩu: theo nhóm, chỉnh theo cỡ đạn và sát thương (TS: blastFor, dòng 777–782; AR_762, PISTOL_BIG dòng 753–755).</summary>
        public static GunBlast BlastFor(string cls, string ammo, double damage)
        {
            GunBlast b = ProfileOf(cls).Blast.Clone();
            string c = Classes[ClassIndex(cls)];
            if (c == "ar" && ammo == "762")
            {
                b.Drive = 4.6; b.Body = new[] { 128.0, 56, 0.04, 1.05 }; b.Puff = new[] { 620.0, 0.038, 1.1 };
                b.Bark = new[] { 1350.0, 1.25, 0.026, 0.95 }; b.Bark2 = new[] { 720.0, 1.1, 0.036, 0.7 }; b.Dry = 0.55; b.Tail = new[] { 2.3, 1300, 0.4, 6 };
            }
            else if (c == "pistol" && damage >= 50)
            {
                b.Crack = 0.6; b.Drive = 3.8; b.Body = new[] { 150.0, 66, 0.032, 1 }; b.Puff = new[] { 850.0, 0.03, 1 };
                b.Bark = new[] { 1700.0, 1.2, 0.017, 1 }; b.Dry = 0.5; b.Tail = new[] { 1.9, 1500, 0.25, 5 };
            }
            return Sharpen(b, c);
        }

        // TS: GUN_SAMPLE, dòng 795–800. Mẫu ghi âm từng khẩu: nhóm + id Freesound (null: cả nhóm).
        private static readonly string[] SampleWeapon = { "p92", "vector", "deagle", "ump45", "m416", "scar", "m249", "minigun", "akm", "dp28", "sks", "s686", "s1897", "kar98k", "awm" };
        private static readonly string[] SampleGroup = { "gun_9mm", "gun_9mm", "gun_magnum", "gun_45", "gun_556", "gun_556", "gun_556", "gun_556", "gun_762", "gun_762", "gun_762", "gun_12g", "gun_12g", "gun_bolt", "gun_bolt" };
        private static readonly int[][] SampleIds =
        {
            null, null, null, null, new[] { 427596, 427598 }, new[] { 702225 }, null, null,
            new[] { 812210, 812211, 156073 }, new[] { 812210, 812211, 156073 }, new[] { 696023 }, null, null, new[] { 802675 }, new[] { 737570, 696023, 431838 },
        };

        /// <summary>Mẫu ghi âm của khẩu theo web; false nếu web không có (RPG...). `ids` null là cả nhóm.</summary>
        public static bool WebSampleOf(string weaponId, out string group, out int[] ids)
        {
            for (int i = 0; i < SampleWeapon.Length; i++)
            {
                if (SampleWeapon[i] == weaponId)
                {
                    group = SampleGroup[i];
                    ids = SampleIds[i];
                    return true;
                }
            }
            group = null;
            ids = null;
            return false;
        }

        /// <summary>Độ nặng lớp thump theo nhóm (TS dòng 883).</summary>
        public static double ThumpWeight(string cls)
        {
            switch (cls)
            {
                case "sniper": case "shotgun": case "launcher": return 1;
                case "lmg": case "dmr": return 0.8;
                case "ar": return 0.65;
                default: return 0.45;
            }
        }

        /// <summary>
        /// Mức từng lớp của một phát, theo playGunshot (TS: guns.ts dòng 827–933), nhánh có bản ghi âm của khẩu (Unity luôn có mẫu).
        /// Độ lợi khoảng cách tính như spatial() của web từ D và tầm nghe.
        /// </summary>
        public static GunShotMix Mix(in GunShotInput s)
        {
            var m = new GunShotMix();
            string cls = Classes[ClassIndex(s.Cls)];
            GunProfile p = ProfileOf(cls);
            double d = s.Local ? 0 : Math.Max(0, s.D);
            m.Range = HearingRange(cls, s.Suppressed);
            m.Gain = s.Local ? 1 : SpatialGain(d, m.Range);
            m.Audible = s.Local || d < m.Range;
            if (!m.Audible) return m;
            double g = m.Gain;
            double h = Hash(s.WeaponId ?? "");
            // 838–841: cao độ riêng từng khẩu, khẩu sát thương cao hơi trầm.
            m.Heavy = Clamp((s.Damage - 30) / 70, 0, 1);
            m.Rate = (0.95 + h * 0.1) * (1 - m.Heavy * 0.05) * Lerp(0.97, 1.03, s.RRate);
            // 843: độ to.
            m.Loud = p.Vol * GunLoudness * Lerp(0.92, 1.04, s.RLoud);
            // 849–850: phần thẳng.
            m.Direct = s.Local ? 1 : 1 / (1 + Math.Pow(d / 110, 1.6));
            m.DryLevel = m.Loud * (s.Local ? 1 : 0.95 * g * m.Direct) * (s.Suppressed ? 0.45 : 1);
            // 852–856: môi trường, đuôi vang, hồi âm.
            EnvShape e = Acoustics.EnvShapeOf(s.Env);
            m.TailLevel = e.Tail * m.Loud * p.TailVol * (s.Local ? (s.Burst ? 0.6 : 1) : Math.Pow(g, 0.55) * (1 + 0.8 * Math.Min(1, d / 160))) * (s.Suppressed ? 0.18 : 1);
            m.Reverb = e.Reverb * p.Rev * (s.Local ? 0.45 : 0.6 + 1.2 * Math.Min(1, d / 180));
            // 807–825, 862, 866–867: bản ghi của khẩu (giảm thanh, xa, gần).
            m.RecDistant = !s.Suppressed && d > DistantSample;
            m.RecRate = Lerp(0.97, 1.03, s.RRec) * (0.98 + h * 0.04);
            m.RecLevel = m.RecDistant ? Math.Max(m.DryLevel, m.TailLevel * 0.8) : m.DryLevel * (s.Suppressed ? 1.6 : 1);
            // 880–886: thump trong 40 m (luôn có với súng mình), bản ghi thì nửa.
            m.Near = s.Local ? 1 : Clamp(1 - d / 40, 0, 1);
            m.Thump = m.Near > 0.05 ? m.DryLevel * ThumpWeight(cls) * m.Near * (s.Suppressed ? 0.25 : 1) * 0.5 : 0;
            // 893–899: đuôi vang ngoài trời.
            m.TailCut = Math.Min(e.Cut, s.Local ? 20000 : Clamp(9000 * Math.Exp(-d / 150), 450, 20000));
            m.TailBufLevel = m.TailLevel * (m.RecDistant ? 0.4 : 0.7);
            m.Hold = e.Hold;
            m.Fade = e.Fade;
            // 901–906: phản xạ sớm trong nhà.
            m.RoomLevel = m.DryLevel * (s.Suppressed ? 0.4 : 1);
            m.Boom = e.Boom;
            m.BoomCut = s.Local ? 1100 : 800;
            // 908–913: tiếng dội vách.
            m.Slap = e.Slap;
            m.SlapMax = e.Boom > 0 ? 2 : 3;
            m.SlapCut = Math.Min(m.TailCut, e.Boom > 0 ? 2400 : 4200);
            m.SlapScale = s.Local ? 1 : Math.Min(1, 0.4 + d / 60);
            // 915–917: dội đồi muộn cho súng lớn ở xa.
            m.HillEcho = d > 110 && double.IsPositiveInfinity(e.Hold) && (cls == "sniper" || cls == "dmr" || cls == "lmg");
            m.HillDelay = Lerp(0.35, 0.7, s.RHill);
            m.HillLevel = m.TailLevel * 0.55;
            return m;
        }

        /// <summary>Ba phản xạ sớm trong nhà: trễ (s) và nhân mức so với RoomLevel·Boom (TS dòng 903–905).</summary>
        public static readonly double[] BoomDelays = { 0.007, 0.016, 0.027 };
        public static readonly double[] BoomGains = { 0.5, 0.35, 0.22 };

        /// <summary>
        /// Thêm so với web (B-AUD-3): trộn bản gần và bản xa theo khoảng cách, công suất đều (cos/sin) từ CrossfadeStart đến
        /// CrossfadeEnd. Trả x 0–1 (0: chỉ bản gần, 1: chỉ bản xa).
        /// </summary>
        public static double Crossfade(double d, out double nearW, out double farW)
        {
            double x = Clamp((d - CrossfadeStart) / (CrossfadeEnd - CrossfadeStart), 0, 1);
            nearW = Math.Cos(x * Math.PI * 0.5);
            farW = Math.Sin(x * Math.PI * 0.5);
            if (nearW < 1e-9) nearW = 0;
            if (farW < 1e-9) farW = 0;
            return x;
        }

        /// <summary>Mức bản xa khi crossfade (TS dòng 866: max(dry, tail·0,8)) và nhân đuôi (0,7 gần → 0,4 xa).</summary>
        public static double DistantLevel(in GunShotMix m) => Math.Max(m.DryLevel, m.TailLevel * 0.8);

        public static double TailRecFactor(double x) => 0.7 + (0.4 - 0.7) * x;

        /// <summary>
        /// Tiếng dội rời từ vách như Acoustics.EchoTaps (TS: echoTaps, acoustics.ts dòng 166–190) nhưng ghi vào mảng có sẵn, không
        /// cấp phát. Trả số tiếng dội.
        /// </summary>
        public static int EchoTapsInto(System.Collections.Generic.IReadOnlyList<double> walls, double yaw, double strength, int max,
            double[] delay, double[] gain, double[] pan, double minDist = 1.5)
        {
            if (strength <= 0 || walls == null) return 0;
            int n = walls.Count;
            int count = 0;
            int used = 0;
            int cap = Math.Min(max, delay.Length);
            while (count < cap)
            {
                int best = -1;
                double bestD = double.PositiveInfinity;
                for (int i = 0; i < n; i++)
                {
                    double dd = walls[i];
                    if ((used & (1 << i)) != 0 || !(dd >= minDist) || dd >= bestD) continue;
                    best = i;
                    bestD = dd;
                }
                if (best < 0) break;
                used |= 1 << best;
                double dl = (2 * bestD) / Acoustics.SpeedOfSound;
                bool close = false;
                for (int k = 0; k < count; k++)
                    if (Math.Abs(delay[k] - dl) < 0.012) { close = true; break; }
                if (close) continue;
                double a = ((double)best / n) * Math.PI * 2;
                double right = Math.Cos(a) * Math.Cos(yaw) - Math.Sin(a) * Math.Sin(yaw);
                delay[count] = dl;
                gain[count] = (strength * 0.6) / (1 + bestD / 12);
                pan[count] = Clamp(right * 0.8, -0.8, 0.8);
                count++;
            }
            return count;
        }
    }
}
