using System;

namespace TenTides.Core.Character
{
    /// <summary>
    /// Khập khiễng sau khi trúng chân (chỉ hoạt ảnh, không đổi tốc độ server). Chân bị thương đứng ngắn và nhanh, bước ngắn, nhấc thấp
    /// (lê chân); chân lành đứng lâu hơn, bước dài hơn; hông sụp về phía chân đau lúc dồn trọng lượng lên nó. Mức giảm dần trong
    /// <see cref="Duration"/> giây; trúng chân lần nữa thì làm mới (bên mới, mức tối đa). Số học thuần, không cấp phát.
    /// </summary>
    public sealed class Limp
    {
        public const double Duration = 8.0;
        /// <summary>Phần đầu của thời gian giữ nguyên mức tối đa, sau đó hồi dần (smoothstep).</summary>
        public const double HoldFrac = 0.3;
        /// <summary>Biên độ lệch nhịp: chân đau nhanh hơn 1 + A, chân lành chậm 1 − A (lúc đứng giữa).</summary>
        public const double RateSkew = 0.16;
        public const double LiftKeep = 0.55;
        public const double HitchDrop = 0.03, HitchRoll = 0.09;

        /// <summary>+1 chân trái, −1 chân phải.</summary>
        public int Side { get; private set; } = 1;
        public double Remaining { get; private set; }
        private double _peak;
        private double _chronic; // khập khiễng kéo dài theo bit wounds, tới khi băng

        public bool Active => Remaining > 0 || _chronic > 0;

        public void Reset() { Remaining = 0; _peak = 0; _chronic = 0; }

        /// <summary>Khập khiễng không tự hồi. severity 0 = bỏ (side không dùng).</summary>
        public void SetChronic(int side, double severity)
        {
            _chronic = Math.Max(0.0, Math.Min(1.0, severity));
            if (_chronic > 0) Side = side >= 0 ? 1 : -1;
        }

        /// <summary>side dương = chân trái. power ~0,5–1,5 (mức nặng của phát đạn) quyết định mức tối đa 0,55–1.</summary>
        public void Hit(int side, double power)
        {
            if (_chronic <= 0) Side = side >= 0 ? 1 : -1; // chân đã bị thương thì giữ bên
            Remaining = Duration;
            _peak = Math.Min(1.0, 0.4 + 0.4 * Math.Max(0.0, power));
        }

        public void Update(double dt)
        {
            if (Remaining > 0) Remaining = Math.Max(0.0, Remaining - dt);
        }

        /// <summary>Mức khập khiễng hiện tại 0–1.</summary>
        public double Severity
        {
            get
            {
                if (Remaining <= 0) return _chronic;
                double u = Remaining / Duration / (1 - HoldFrac);
                if (u >= 1) return Math.Max(_chronic, _peak);
                return Math.Max(_chronic, _peak * u * u * (3 - 2 * u));
            }
        }

        /// <summary>Hệ số tốc độ pha tại pha chu kỳ phase (rad, trái chạm đất quanh π·duty): chân đau nhanh, chân lành chậm.</summary>
        public double PhaseRate(double phase, double duty) => 1 + RateSkew * Severity * Side * Math.Cos(phase - Math.PI * duty);

        /// <summary>
        /// Co/giãn độ dài bước của chân legSide (+1 trái, −1 phải) để chân không trượt trên đất dù nhịp lệch
        /// (tốc độ lùi của chân = độ dài / thời gian đứng, nên độ dài tỉ lệ nghịch với tốc độ pha lúc đứng giữa).
        /// </summary>
        public double LenScale(int legSide) => 1 / (1 + RateSkew * Severity * Side * legSide);

        /// <summary>Độ nhấc chân: chân đau lê thấp hơn.</summary>
        public double LiftScale(int legSide) => legSide == Side ? 1 - (1 - LiftKeep) * Severity : 1;

        /// <summary>w = mức chân đau đang chịu lực (0–1, đã làm mượt). Hông sụp (m, ≥ 0).</summary>
        public double Drop(double w) => HitchDrop * Severity * w;

        /// <summary>Nghiêng thân (rad, dương = sang phải theo SecondaryMotion.Stagger) về phía chân đau khi nó chịu lực.</summary>
        public double Roll(double w) => -Side * HitchRoll * Severity * w;
    }
}
