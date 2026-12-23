using TenTides.Core.Fire;
using TenTides.Settings;
using UnityEngine;

namespace TenTides.Weapons
{
    /// <summary>
    /// Hồ sơ giật của một lớp súng ở tầng Unity (gun-recoil, wave K): độ lùi về vai, nâng nòng, xoay nghiêng, lắc ngang của súng trên tay
    /// và hệ số khuếch độ giật ngắm. Chỉ là cảm giác (tay súng) cộng một hệ số lên độ giật ngắm của Core; không sửa số trong Core Catalog.
    /// </summary>
    public readonly struct RecoilProfile
    {
        /// <summary>Đỉnh lùi về vai của MỘT phát (m, bắn từ hông).</summary>
        public readonly float BackMeters;
        /// <summary>Đỉnh nâng nòng (độ).</summary>
        public readonly float RiseDeg;
        /// <summary>Đỉnh xoay nghiêng (độ, độ lớn; chiều ngẫu nhiên mỗi phát).</summary>
        public readonly float RollDeg;
        /// <summary>Đỉnh lắc ngang (m, độ lớn; chiều ngẫu nhiên).</summary>
        public readonly float SideMeters;
        /// <summary>Hệ số tắt σ (1/s) của lò xo: càng lớn càng hồi nhanh.</summary>
        public readonly float Sigma;
        /// <summary>Tần số có giảm chấn ωd (rad/s): quyết định thời điểm đỉnh (sau ~atan(ωd/σ)/ωd).</summary>
        public readonly float Wd;
        /// <summary>Thời gian phục hồi đã chọn (ms): sau chừng này mọi thành phần còn ≤ 1% đỉnh.</summary>
        public readonly float RecoverMs;
        /// <summary>Hệ số khuếch độ giật dọc của tâm ngắm (≥ 1).</summary>
        public readonly float AimKickUp;
        /// <summary>Nhún vai (gun-recoil-vis): súng hạ xuống chừng này mét trên mỗi mét lùi (súng nặng tì vai mạnh).</summary>
        public readonly float ShoulderDrop;
        /// <summary>Rung (m): biên độ rung tần số cao ~30 Hz mỗi phát (LMG nặng, rung tay), 0 = không rung.</summary>
        public readonly float BuzzMeters;

        public RecoilProfile(float back, float rise, float roll, float side, float sigma, float wd, float recoverMs, float aimKickUp,
            float shoulderDrop = 0f, float buzzMeters = 0f)
        {
            BackMeters = back;
            RiseDeg = rise;
            RollDeg = roll;
            SideMeters = side;
            Sigma = sigma;
            Wd = wd;
            RecoverMs = recoverMs;
            AimKickUp = aimKickUp;
            ShoulderDrop = shoulderDrop;
            BuzzMeters = buzzMeters;
        }

        /// <summary>Hệ số khuếch độ giật ngang: nửa mức tăng của giật dọc (ngang khó chỉnh hơn nên không tăng bằng).</summary>
        public float AimKickSide => 1f + (AimKickUp - 1f) * 0.5f;

        /// <summary>Thời điểm đỉnh của đáp ứng một phát (ms).</summary>
        public float PeakMs => FeelSpring.PeakTime(Sigma, Wd) * 1000f;
    }

    /// <summary>
    /// Bảng giật theo lớp súng và toán thuần của độ giật ngắm. Súng nặng lùi nhiều, nâng nhiều, hồi chậm; súng nhẹ nhỏ và hồi nhanh.
    /// Số liệu chỉnh bằng ảnh và đo (xem báo cáo gun-recoil), giữ ở đây để test được. Không có TS tương ứng (Unity thuần);
    /// số CŨ của WeaponViewModel (lò xo k=300/220/200/170, xung 2,4/4,6/2,4/6 nhân Power) xem test GunRecoilTests.LegacySim.
    /// </summary>
    public static class RecoilFeel
    {
        /// <summary>Khi ngắm (ADS) hoạt ảnh giữ lại chừng này so với bắn hông (≥ 0,45 theo mục tiêu).</summary>
        public const float AdsKeep = 0.6f;

        /// <summary>
        /// Kẹp liên thanh theo bội của đỉnh một phát: lùi ≤ 2,5×, nâng ≤ 2,8×, xoay/lắc ≤ 2×. Wave L nới từ 1,9/2,2 vì kẹp thấp làm
        /// lò xo chạm trần và đứng phẳng khi bắn liên thanh (mất nhịp đá–hồi từng phát).
        /// </summary>
        public const float BackCapMul = 2.5f, RiseCapMul = 2.8f, SideRollCapMul = 2f;

        /// <summary>Xoay trục dọc (rad) trên mỗi mét lắc ngang: giữ tỉ lệ cũ của WeaponViewModel (0,05 rad ứng 0,025 m).</summary>
        public const float YawPerSideMeter = 2f;

        /// <summary>Tối đa bao nhiêu phát tính chung trong một khung (khung dài lỡ gộp nhiều phát).</summary>
        public const int MaxShotsPerFrame = 3;

        /// <summary>Trần tổng độ giật ngắm tích luỹ (rad, ≈ 16°) mà phần khuếch được phép đẩy tới.</summary>
        public const double AimKickMaxAccumRad = 0.28;

        /// <summary>Lò xo rung (BuzzMeters): hệ số tắt σ và tần số ωd (≈ 30 Hz, tắt trong ~60 ms).</summary>
        public const float BuzzSigma = 45f, BuzzWd = 190f;

        // Wave L (gun-recoil-vis): số wave K (AR lùi 10 mm, ngóc 1,4°) chỉ dịch đầu nòng ~10 px trên màn 1080p — chủ dự án không thấy.
        // Số mới đo bằng chiếu đầu nòng ra pixel (RecoilVisShots): AR ≥ 30 px, lùi ≥ 35 mm, ngóc ≥ 4°; sniper/shotgun lùi ≥ 60 mm, ngóc ≥ 8°;
        // pistol hất ≥ 6°; SMG ~70% AR tính theo pixel (nòng ngắn nên góc ngóc gần bằng AR mới ra ~70% độ dịch đầu nòng). Lò xo σ/ωd chọn để đỉnh ở 35–55 ms và còn ≤ 15% sau 105–155 ms (bắn 10 phát/s vẫn thấy từng nhịp).
        // lớp:        lùi (m)  nâng (°) nghiêng (°) ngang (m)  σ     ωd    hồi (ms)  khuếch ngắm  nhún vai  rung (m)
        private static readonly RecoilProfile Pistol = new RecoilProfile(0.030f, 8.0f, 2.0f, 0.0040f, 17.0f, 20.0f, 300f, 1.40f, 0.10f, 0.0010f);
        private static readonly RecoilProfile Smg = new RecoilProfile(0.034f, 5.4f, 1.7f, 0.0030f, 20.0f, 25.0f, 250f, 1.35f, 0.10f, 0.0012f);
        private static readonly RecoilProfile Ar = new RecoilProfile(0.045f, 5.6f, 2.4f, 0.0040f, 18.0f, 22.0f, 275f, 1.45f, 0.12f, 0.0015f);
        private static readonly RecoilProfile Lmg = new RecoilProfile(0.052f, 5.8f, 2.8f, 0.0060f, 17.0f, 21.0f, 290f, 1.40f, 0.15f, 0.0040f);
        private static readonly RecoilProfile Dmr = new RecoilProfile(0.058f, 7.2f, 2.6f, 0.0050f, 15.0f, 18.0f, 330f, 1.50f, 0.30f, 0.0010f);
        private static readonly RecoilProfile Shotgun = new RecoilProfile(0.078f, 10.0f, 3.2f, 0.0070f, 14.0f, 17.0f, 345f, 1.60f, 0.45f, 0.0010f);
        private static readonly RecoilProfile Sniper = new RecoilProfile(0.072f, 9.5f, 2.8f, 0.0060f, 14.0f, 17.0f, 345f, 1.60f, 0.45f, 0f);
        private static readonly RecoilProfile Launcher = new RecoilProfile(0.065f, 6.5f, 2.0f, 0.0060f, 14.0f, 17.0f, 345f, 1.30f, 0.40f, 0f);
        private static readonly RecoilProfile Other = new RecoilProfile(0.045f, 5.6f, 2.4f, 0.0040f, 18.0f, 22.0f, 275f, 1.30f, 0.12f, 0.0015f);

        /// <summary>Hồ sơ giật của một lớp súng ("sniper", "shotgun", "ar", "lmg", "smg", "pistol", "dmr", "launcher"; lớp lạ dùng mức như súng trường).</summary>
        public static RecoilProfile ProfileFor(string weaponClass)
        {
            switch (weaponClass)
            {
                case "pistol": return Pistol;
                case "smg": return Smg;
                case "ar": return Ar;
                case "lmg": return Lmg;
                case "dmr": return Dmr;
                case "shotgun": return Shotgun;
                case "sniper": return Sniper;
                case "launcher": return Launcher;
                default: return Other;
            }
        }

        /// <summary>Súng lên đạn tay (bắn tỉa): giữ chừng này phần giật ngắm và cú hất của Core (không khuếch lên 1,6×). Gốc ≈ 4,8° → ~1,9° rồi hồi trong ~0,3 s.</summary>
        public const double BoltAimKeep = 0.4;

        /// <summary>Phần hoạt ảnh còn lại khi ngắm: 1 ở hông, <see cref="AdsKeep"/> khi ngắm hẳn (aim 0–1).</summary>
        public static float AdsScale(float aim)
        {
            return Mathf.Lerp(1f, AdsKeep, Mathf.Clamp01(aim));
        }

        // ------------------------------------------------------------------ độ giật ngắm (aim kick)

        /// <summary>
        /// Phần giật dọc THÊM (rad) cho một phát: <c>up · (hệ số lớp − 1)</c>, nhưng không để tổng giật tích luỹ (đã dồn + đang chờ) vượt
        /// <see cref="AimKickMaxAccumRad"/>. Phần thêm cộng vào cùng chỗ với giật gốc (PendPitch) nên cũng được Core hồi về tâm sau loạt bắn.
        /// </summary>
        public static double AimKickExtraUp(double up, double accumRad, string weaponClass)
        {
            if (up <= 0.0 || double.IsNaN(up))
            {
                return 0.0;
            }

            double extra = up * (ProfileFor(weaponClass).AimKickUp - 1.0);
            double room = AimKickMaxAccumRad - accumRad;
            return room <= 0.0 ? 0.0 : System.Math.Min(extra, room);
        }

        /// <summary>Phần giật ngang THÊM (rad, cùng dấu với <paramref name="side"/>): <c>side · (hệ số ngang − 1)</c>.</summary>
        public static double AimKickExtraSide(double side, string weaponClass)
        {
            if (double.IsNaN(side))
            {
                return 0.0;
            }

            return side * (ProfileFor(weaponClass).AimKickSide - 1.0);
        }

        /// <summary>
        /// Bắn tỉa không chĩa lên trời: bỏ phần khuếch, cắt giật ngắm và cú hất (vận tốc lò xo) của phát vừa rồi còn <see cref="BoltAimKeep"/>.
        /// Cảm giác "thúc vai" nằm ở súng trên tay (<see cref="RecoilViewSim"/>) và rung camera, không phải ở tâm ngắm. Trả phần dọc đã cộng (âm = đã cắt).
        /// </summary>
        public static double TameBoltKick(RecoilState r, ShotKick kick)
        {
            double cut = 1.0 - BoltAimKeep;
            r.PendPitch -= kick.Up * cut;
            r.PendYaw -= kick.Side * cut;
            PunchSpec punch = FireConst.Punch["sniper"];
            r.VPitch -= kick.Up * punch.Pitch * 60 * cut;
            r.VYaw -= kick.Side * 35 * cut;
            r.VRoll *= BoltAimKeep;
            return -kick.Up * cut;
        }

        /// <summary>
        /// Gọi ngay sau <c>FireRecoil.ApplyShot</c>: cộng phần khuếch vào giật chờ của Core (Pend*). Core dồn dần Pend vào góc nhìn rồi hồi
        /// về tâm theo đúng đường cũ nên tâm ngắm vẫn về chỗ cũ sau loạt bắn. Trả phần dọc đã cộng (rad), cho test.
        /// </summary>
        public static double AmplifyAimKick(RecoilState r, ShotKick kick, string weaponClass)
        {
            if (weaponClass == "sniper")
            {
                return TameBoltKick(r, kick);
            }

            double extraUp = AimKickExtraUp(kick.Up, r.Pitch + r.PendPitch, weaponClass);
            r.PendPitch += extraUp;
            r.PendYaw += AimKickExtraSide(kick.Side, weaponClass);
            return extraUp;
        }
    }

    /// <summary>
    /// Giật của súng trên tay: bốn lò xo thiếu giảm chấn (lùi, nâng, lắc ngang, nghiêng) đá một xung mỗi phát. Xung chọn sao cho đỉnh một
    /// phát đúng giá trị của <see cref="RecoilProfile"/>: đỉnh sau ~25–45 ms ("đẩy vai") rồi hồi trong 150–350 ms, quá đà nhẹ.
    /// Liên thanh: các xung cộng dồn, thêm một "độ ghì" dần dâng từ phát thứ ba (<see cref="BurstGate"/>) giữ tay súng lùi/ngẩng, rồi
    /// toàn bộ bị kẹp ở <see cref="RecoilFeel.BackCapMul"/>/<see cref="RecoilFeel.RiseCapMul"/> lần đỉnh nên tay súng không trôi khỏi màn hình.
    /// Một phát đơn không dính độ ghì (hồi đúng thời gian khai báo). Thuần số, không biết Unity.
    /// </summary>
    public sealed class RecoilViewSim
    {
        /// <summary>Mỗi phát cộng chừng này vào mức liên thanh (0–1).</summary>
        public const float BurstPerShot = 0.35f;
        /// <summary>Mức liên thanh dưới ngưỡng này thì chưa có độ ghì (một–hai phát lẻ không bị).</summary>
        public const float BurstGate = 0.35f;
        /// <summary>Hằng thời gian tan của mức liên thanh khi thả cò (s).</summary>
        public const float BurstDecaySeconds = 0.16f;
        /// <summary>Hằng thời gian làm mượt độ ghì (s), để mỗi phát không làm tay súng nhảy bậc.</summary>
        public const float BurstSmoothSeconds = 0.04f;
        /// <summary>
        /// Độ ghì tối đa so với đỉnh một phát: lùi 0,25×, nâng 0,35× (wave K 0,55/0,7 dồn thành một mức nền lớn khiến súng gần như đứng
        /// yên khi liên thanh; nay nhỏ hơn để mỗi phát vẫn đá–hồi rõ, giữ chút ngóc dần như tay ghì súng).
        /// </summary>
        public const float BurstBackFrac = 0.25f, BurstRiseFrac = 0.35f;

        private FeelSpring _back, _rise, _side, _roll, _buzz;
        private RecoilProfile _profile = RecoilFeel.ProfileFor(null);
        private float _burst;
        private float _hold;
        private float _adsK = 1f;

        /// <summary>Độ lùi về vai (m, dương = về phía người bắn).</summary>
        public float BackMeters => Mathf.Min(_back.X + _hold * BurstBackFrac * _profile.BackMeters * _adsK, _profile.BackMeters * RecoilFeel.BackCapMul);
        /// <summary>Độ nâng nòng (độ, dương = nòng lên).</summary>
        public float RiseDeg => Mathf.Min(_rise.X + _hold * BurstRiseFrac * _profile.RiseDeg * _adsK, _profile.RiseDeg * RecoilFeel.RiseCapMul);
        /// <summary>Độ xoay nghiêng (độ).</summary>
        public float RollDeg => _roll.X;
        /// <summary>Độ lắc ngang (m).</summary>
        public float SideMeters => _side.X;
        /// <summary>Rung tần số cao (m, cộng vào độ cao súng).</summary>
        public float BuzzMeters => _buzz.X;
        /// <summary>Độ hạ súng do nhún vai (m, dương = súng xuống).</summary>
        public float DropMeters => Mathf.Max(0f, BackMeters) * _profile.ShoulderDrop;
        /// <summary>Mức liên thanh 0–1 (cho test/chẩn đoán).</summary>
        public float Burst => _burst;
        /// <summary>Độ ghì đã làm mượt 0–1.</summary>
        public float Hold => _hold;

        /// <summary>Số phát đã nạp (cho test).</summary>
        public int ShotCount { get; private set; }

        /// <summary>
        /// Một (hoặc <paramref name="shots"/>) phát bắn. <paramref name="aim"/> 0–1 là mức ngắm; u1..u3 là ba số ngẫu nhiên trong [0, 1)
        /// (u1 biến thiên độ mạnh ±10%, u2 chiều/độ lớn xoay nghiêng, u3 chiều lắc ngang) để test không phụ thuộc UnityEngine.Random.
        /// </summary>
        public void Fire(in RecoilProfile p, float aim, int shots, float u1, float u2, float u3)
        {
            shots = Mathf.Clamp(shots, 1, RecoilFeel.MaxShotsPerFrame);
            _profile = p;
            _adsK = RecoilFeel.AdsScale(aim);
            float k = _adsK * shots * (0.9f + 0.2f * Mathf.Clamp01(u1));
            float rollDir = (u2 < 0.5f ? -1f : 1f) * (0.5f + Mathf.Abs(u2 - 0.5f));
            float sideDir = (u3 - 0.5f) * 2f;
            _back.Kick(p.BackMeters * k, p.Sigma, p.Wd);
            _rise.Kick(p.RiseDeg * k, p.Sigma, p.Wd);
            _roll.Kick(p.RollDeg * k * rollDir, p.Sigma, p.Wd);
            _side.Kick(p.SideMeters * k * sideDir, p.Sigma, p.Wd);
            if (p.BuzzMeters > 0f)
            {
                _buzz.Kick(p.BuzzMeters * k * (u3 < 0.5f ? -1f : 1f), RecoilFeel.BuzzSigma, RecoilFeel.BuzzWd);
            }

            _burst = Mathf.Min(1f, _burst + BurstPerShot * shots);
            ShotCount += shots;
        }

        public void Step(in RecoilProfile p, float dt)
        {
            _profile = p;
            dt = Mathf.Clamp(dt, 0f, 0.1f);
            _back.Step(dt, p.Sigma, p.Wd, p.BackMeters * RecoilFeel.BackCapMul);
            _rise.Step(dt, p.Sigma, p.Wd, p.RiseDeg * RecoilFeel.RiseCapMul);
            _roll.Step(dt, p.Sigma, p.Wd, p.RollDeg * RecoilFeel.SideRollCapMul);
            _side.Step(dt, p.Sigma, p.Wd, p.SideMeters * RecoilFeel.SideRollCapMul);
            _buzz.Step(dt, RecoilFeel.BuzzSigma, RecoilFeel.BuzzWd, p.BuzzMeters * 3f + 1e-6f);

            _burst *= Mathf.Exp(-dt / BurstDecaySeconds);
            float gate = Mathf.Max(0f, (_burst - BurstGate) / (1f - BurstGate));
            _hold += (gate - _hold) * (1f - Mathf.Exp(-dt / BurstSmoothSeconds));
            if (_hold < 0.0005f && gate <= 0f) _hold = 0f;
        }

        public bool IsResting => _back.IsResting(0.00005f, 0.001f) && _rise.IsResting(0.002f, 0.05f)
            && _roll.IsResting(0.002f, 0.05f) && _side.IsResting(0.00005f, 0.001f) && _buzz.IsResting(0.00005f, 0.002f) && _hold <= 0f && _burst < 0.01f;

        public void Reset()
        {
            _back.Reset();
            _rise.Reset();
            _side.Reset();
            _roll.Reset();
            _buzz.Reset();
            _burst = 0f;
            _hold = 0f;
            ShotCount = 0;
        }
    }

    /// <summary>Toán thuần của phần hình ảnh giật (gun-recoil-vis, wave L): chu kỳ khoá nòng.</summary>
    public static class RecoilVisMath
    {
        /// <summary>Khoá nòng/khối trượt chạy lùi hết trong chừng này (s) rồi đóng lại.</summary>
        public const float ActionBackSec = 0.012f;
        /// <summary>Hết một chu kỳ súng trường tự động (s); súng ngắn chậm hơn chút để thấy khối trượt.</summary>
        public const float ActionCycleSec = 0.075f, PistolCycleSec = 0.09f;

        /// <summary>
        /// Mức lùi khoá nòng 0–1 sau phát bắn <paramref name="since"/> giây: lùi nhanh (12 ms, êm đầu) rồi đóng lại (tới 75/90 ms).
        /// Wave K nhảy thẳng về 1 ngay khung bắn rồi trở lại tuyến tính, ở 60 khung/s nhìn như giật một khung.
        /// </summary>
        public static float ActionCycle(float since, bool pistol)
        {
            if (since < 0f) return 0f;
            float end = pistol ? PistolCycleSec : ActionCycleSec;
            if (since >= end) return 0f;
            if (since < ActionBackSec)
            {
                float a = since / ActionBackSec;
                return Mathf.Sqrt(a);
            }

            float b = (since - ActionBackSec) / (end - ActionBackSec);
            return 1f - b * b * (3f - 2f * b);
        }
    }
}
