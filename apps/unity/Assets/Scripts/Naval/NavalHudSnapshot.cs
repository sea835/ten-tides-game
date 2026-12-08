namespace TenTides.NavalView
{
    public struct NavalShipCardData
    {
        public bool Visible;
        public bool IsMine;
        public string Team;
        public string ClassName;
        public int Hp;
        public int MaxHp;
        public bool Sunk;
        public int FireCount;
        public bool Diving;
        public bool HasDecoy;
    }

    public struct NavalHudSnapshot
    {
        public bool Active;
        public bool IsPrep;
        public float TimeLeftSec;
        public string MyTeam;
        public bool Alive;
        public float RespawnSec;
        public bool OwnSunk;

        public NavalShipCardData BlueCard;
        public NavalShipCardData RedCard;

        // Own ship summary
        public bool ShowOwnPanel;
        public string OwnHeader;
        public string OwnPartsText;
        public bool ShowFireWarning;

        // Prompt & Hint
        public string PromptText;
        public bool ShowDeckHint;

        // Station
        public int StationIndex; // -1 if on foot
        public string RoleName;
        public string RoleBrief;
        public bool ShowHelm;
        public float Throttle;
        public float Rudder;
        public string HelmSpeedText;
        public bool IsSubmarine;
        public int SubAirPct;
        public string SubDiveText;
        public string StationLinesText;
        public string StationKeysText;

        // Pilot ordnance
        public bool IsPlane;
        public string SelectedOrd; // "bomb", "cluster", "torpedo", "rocket"
        public string OrdSummaryText;

        // Overlay markers
        public bool ShowCrosshair;
        public bool ShowNose;
        public float NoseX;
        public float NoseY;
        public bool ShowLead;
        public float LeadX;
        public float LeadY;
        public bool LeadHit;
        public bool ShowEnemyMarker;
        public bool EnemyFront;
        public float EnemyX;
        public float EnemyY;
        public float EnemyDistMeters;
    }
}
