namespace TenTides.AirView
{
    public struct HeliHudSnapshot
    {
        public bool Active;
        public string PromptText;

        public int SeatIndex;
        public float Hp;
        public float MaxHp;
        public float AltitudeMeters;
        public float SpeedMps;
        public float ClimbMps;
        public int Rockets;
        public int MaxRockets;
        public int Flares;
        public int MaxFlares;
        public bool FlareReady;
        public int AlertLevel;

        public bool IsGunner;
        public bool Zoomed;
        public bool Cockpit;

        public bool GunAimOnScreen;
        public float GunAimX;
        public float GunAimY;

        public bool RocketAimOnScreen;
        public float RocketAimX;
        public float RocketAimY;

        public string SeatsSummary;
        public string HintText;
    }

    public struct AaHudSnapshot
    {
        public bool Active;
        public bool HasTarget;
        public bool OnScreen;
        public float ScreenX;
        public float ScreenY;
        public float Progress;
        public bool Locked;
        public string LabelText;
    }

    public struct AirStreakHudSnapshot
    {
        public bool Enabled;
        public int TacticalPoints;
        public int UavSecondsLeft;
        public bool MenuOpen;
        public string AlertText;
        public bool AlertBad;
    }
}
