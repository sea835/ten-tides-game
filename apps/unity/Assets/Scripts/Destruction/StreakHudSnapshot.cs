using TenTides.Core.Destruction;

namespace TenTides.DestructionView
{
    public struct StreakHudSnapshot
    {
        public bool Enabled;
        public int TacticalPoints;
        public int UavSecondsLeft;

        // Trạng thái sẵn sàng & thời gian hồi của từng loại
        public bool UavAffordable;
        public int UavCooldownSec;
        public bool ArtilleryAffordable;
        public int ArtilleryCooldownSec;
        public bool AirdropAffordable;
        public int AirdropCooldownSec;

        // Bảng chọn (K) và chế độ chấm toạ độ
        public bool MenuOpen;
        public bool TargetMode;
        public StreakKind TargetKind;
        public SpecialPick TargetPick;
        public double TargetX;
        public double TargetZ;
        public double TargetDistanceMeters;
        public bool TargetValid;
        public string TargetProblem;

        // Chuỗi hạ gục (KillStreak)
        public bool KillCalloutActive;
        public string KillCalloutTitle;
        public string KillCalloutSub;
        public int KillCalloutTier;
        public int ChainKills;
        public int LifeKills;

        // Cảnh báo chi viện & điểm vừa nhận
        public string AlertText;
        public bool AlertBad;
        public string FeedLine0;
        public string FeedLine1;
        public string FeedLine2;
    }
}
