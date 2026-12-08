namespace TenTides.VehiclesView
{
    /// <summary>
    /// Dữ liệu trình bày cho HUD xe/ụ súng/cối, tách rời UI Toolkit để dễ kiểm thử và không cấp phát mỗi khung.
    /// </summary>
    public struct VehicleHudSnapshot
    {
        public bool Active;
        public string Kind;
        public string PromptText;

        public int SeatIndex;
        public float Hp;
        public float MaxHp;
        public float SpeedMps;

        /// <summary>0..1 (1 = sẵn sàng bắn).</summary>
        public float ReloadFraction;
        public int TracksSeconds;

        /// <summary>Góc tháp pháo/súng tương đối so với thân xe (độ, -180..180).</summary>
        public float TurretRelativeDeg;
        public bool HasTurretIndicator;

        public bool IsGunner;
        public bool Zoomed;
        public bool AimOnScreen;
        /// <summary>Toạ độ màn hình chuẩn hoá 0..1 (gốc trái-trên giống CSS/UI Toolkit).</summary>
        public float AimScreenX;
        public float AimScreenY;
        public bool HmgClamped;

        // Cối 82mm
        public float MortarElevDeg;
        public float MortarBearingDeg;
        public float MortarRangeMeters;
        public float MortarFlightSec;

        public string SeatsSummary;
        public string HintText;
    }
}
