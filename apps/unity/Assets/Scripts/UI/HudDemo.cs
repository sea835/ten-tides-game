using UnityEngine;

namespace TenTides.UI
{
    /// <summary>
    /// Demo component that populates <see cref="HudModel"/> with realistic sample data
    /// to preview the HUD layout in Edit mode or Play mode.
    /// </summary>
    [ExecuteAlways]
    [RequireComponent(typeof(HudView))]
    public sealed class HudDemo : MonoBehaviour
    {
        [SerializeField] private HudView hudView;
        [SerializeField] private bool warMode = true;
        [SerializeField] private bool animateInPlayMode = true;
        [SerializeField] private float demoSpreadRad = 0.018f;
        [SerializeField] private float demoYawDeg = 35f;

        private HudModel _model;
        private float _demoClock;

        private void OnEnable()
        {
            if (hudView == null)
            {
                hudView = GetComponent<HudView>();
            }

            ApplySampleData();
        }

        private void OnValidate()
        {
            if (isActiveAndEnabled && hudView != null)
            {
                ApplySampleData();
            }
        }

        private void Update()
        {
            if (!Application.isPlaying || !animateInPlayMode || _model == null || hudView == null)
            {
                return;
            }

            _demoClock += Time.deltaTime;
            _model.CompassYawRad = -demoYawDeg * Mathf.Deg2Rad - Mathf.Sin(_demoClock * 0.4f) * 0.35f;
            _model.PlayerYawRad = _model.CompassYawRad;
            _model.SpreadRad = demoSpreadRad + Mathf.Abs(Mathf.Sin(_demoClock * 2.1f)) * 0.015f;
            _model.TimeLeftSeconds = Mathf.Max(0f, 745f - _demoClock);

            if (Mathf.FloorToInt(_demoClock * 0.5f) != Mathf.FloorToInt((_demoClock - Time.deltaTime) * 0.5f) &&
                _model.HitmarkerRemaining <= 0f)
            {
                _model.TriggerHitmarker(HitmarkerKind.Headshot, 48, false);
            }
        }

        [ContextMenu("Apply Sample HUD Data")]
        public void ApplySampleData()
        {
            if (hudView == null)
            {
                hudView = GetComponent<HudView>();
            }

            if (hudView == null)
            {
                return;
            }

            _model = new HudModel
            {
                IsAlive = true,
                InVehicle = false,
                Hp = 78f,
                MaxHp = 100f,
                ArmorLevel = 2,
                ArmorRatio = 0.72f,
                HelmetLevel = 3,
                HelmetRatio = 0.90f,
                FragCount = 2,
                SmokeCount = 1,
                FlashCount = 1,
                MineCount = 0,
                BandageCount = 3,
                MedkitCount = 1,
                ActiveItemSlot = 0,
                Money = 2450,

                ActiveWeaponIndex = 0,
                WeaponName = "M416",
                FireMode = FireMode.Auto,
                AmmoTypeName = "5.56mm",
                MagAmmo = 24,
                ReserveAmmo = 120,

                SpreadRad = demoSpreadRad,
                FovDeg = 70f,
                IsAiming = false,
                IsScoped = false,
                IsFirstPerson = true,

                CompassYawRad = -demoYawDeg * Mathf.Deg2Rad,

                IsWarMode = warMode,
                Phase = MatchPhase.Battle,
                MySide = TeamSide.Blue,
                TicketsBlue = 264,
                TicketsRed = 238,
                MaxTickets = 300,
                TimeLeftSeconds = 745f, // 12:25
                AliveCount = 64,
                Kills = 5,
                ZoneShrinking = false,
                ZoneTimeLeftSeconds = 42f,

                PlayerX = 10f,
                PlayerZ = -20f,
                PlayerYawRad = -demoYawDeg * Mathf.Deg2Rad,
                MapHalfSize = 512f,
                MinimapSpan = 380f,
                ZoneX = 0f,
                ZoneZ = 0f,
                ZoneRadius = warMode ? 0f : 165f,
                NextZoneX = 20f,
                NextZoneZ = -15f,
                NextZoneRadius = warMode ? 0f : 105f,

                ActionProgressText = string.Empty,
                ToastText = "Phe mình chiếm Cứ điểm B",
                ToastRemaining = 1.8f,
                OutsideZoneDistanceMeters = 0f,
                SquadTitle = "Tổ Alfa · Tiến công B"
            };

            _model.WeaponSlots[0] = new WeaponSlotData { Label = "M416 · Red Dot", Mag = 24, IsActive = true };
            _model.WeaponSlots[1] = new WeaponSlotData { Label = "Kar98k · 8x", Mag = 5, IsActive = false };
            _model.WeaponSlots[2] = new WeaponSlotData { Label = "P92", Mag = 15, IsActive = false };

            _model.Flags.Add(new FlagState { Id = "A", Name = "Cảng Tây", Owner = TeamSide.Blue, Progress = 1f, WorldX = -110f, WorldZ = 75f, Radius = 24f });
            _model.Flags.Add(new FlagState { Id = "B", Name = "Đồi Radar", Owner = TeamSide.Blue, Progress = 1f, WorldX = -25f, WorldZ = -10f, Radius = 26f });
            _model.Flags.Add(new FlagState { Id = "C", Name = "Ngã Ba", Owner = TeamSide.None, Progress = 0.45f, WorldX = 35f, WorldZ = -45f, Radius = 28f });
            _model.Flags.Add(new FlagState { Id = "D", Name = "Kho Đạn", Owner = TeamSide.Red, Progress = -1f, WorldX = 115f, WorldZ = -90f, Radius = 24f });
            _model.Flags.Add(new FlagState { Id = "E", Name = "Bến Tàu", Owner = TeamSide.Red, Progress = -1f, WorldX = 140f, WorldZ = 40f, Radius = 24f });

            _model.Capture = new CaptureState
            {
                Active = warMode,
                FlagId = "C",
                FlagName = "Ngã Ba",
                Owner = TeamSide.None,
                Progress = 0.45f,
                BlueCount = 3,
                RedCount = 2
            };

            _model.Teammates.Add(new MinimapMate { WorldX = -15f, WorldZ = -35f });
            _model.Teammates.Add(new MinimapMate { WorldX = 48f, WorldZ = -52f });
            _model.Teammates.Add(new MinimapMate { WorldX = -70f, WorldZ = 20f });
            _model.Teammates.Add(new MinimapMate { WorldX = 25f, WorldZ = 30f });

            _model.SquadMembers.Add(new SquadMemberState { Name = "Minh Đột Kích", RoleTag = "A", Hp = 92f, Alive = true });
            _model.SquadMembers.Add(new SquadMemberState { Name = "Lan Bắn Tỉa", RoleTag = "R", Hp = 100f, Alive = true });
            _model.SquadMembers.Add(new SquadMemberState { Name = "Hùng Quân Nhu", RoleTag = "S", Hp = 44f, Alive = true });
            _model.SquadMembers.Add(new SquadMemberState { Name = "Tú Kỹ Thuật", RoleTag = "E", Hp = 0f, Alive = false });

            _model.PushKill(new KillfeedEntry { KillerName = "Bot_Sniper", WeaponLabel = "Kar98k", VictimName = "Tú Kỹ Thuật", IsHeadshot = true, IsLocalInvolved = false });
            _model.PushKill(new KillfeedEntry { KillerName = "Bạn", WeaponLabel = "M416", VictimName = "Red_Scout_04", IsHeadshot = true, IsLocalInvolved = true });
            _model.PushKill(new KillfeedEntry { KillerName = "Minh Đột Kích", WeaponLabel = "AKM", VictimName = "Red_Rifle_11", IsHeadshot = false, IsLocalInvolved = false });

            _model.TriggerHitmarker(HitmarkerKind.Headshot, 46, false);
            _model.MarkMinimapDirty();

            hudView.Bind(_model);
        }
    }
}
