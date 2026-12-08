namespace TenTides.GadgetsView
{
    public struct GadgetHudSnapshot
    {
        public bool Enabled;
        public string ClassId;
        public string ClassName;
        public string ClassIcon;
        public string KeyLabel;
        public string ActiveSlot;
        public string HeldGadgetId;

        public bool Slot1Present;
        public string Slot1Name;
        public string Slot1Icon;
        public int Slot1Left;
        public float Slot1CooldownFrac;
        public float Slot1CooldownSec;

        public bool Slot2Present;
        public string Slot2Name;
        public string Slot2Icon;
        public int Slot2Left;
        public float Slot2CooldownFrac;
        public float Slot2CooldownSec;

        public bool BinocOpen;
        public float BinocZoom;
        public float BoostRatio;

        public bool RepairHeldVisible;
        public bool RepairHasTarget;
        public bool Repairing;
        public float RepairHpRatio;

        public bool Supplying;
        public bool DeployPreviewActive;
        public bool DeployPreviewValid;
        public string HintText;
    }
}
