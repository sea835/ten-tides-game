using TenTides.Core.Combat;
using TenTides.Localization;
using UnityEngine;

namespace TenTides.UI
{
    /// <summary>Trạng thái giả để chụp duyệt giao diện (BuildSmoke -tt-hudstate); null khi chơi thật.</summary>
    public static class HudPreview
    {
        public static string State;
        public static bool ShowAll => State == "tab";

        public static void Apply(HudModel m)
        {
            switch (State)
            {
                case "hurt":
                    m.Hp = 35f;
                    m.BandageCount = Mathf.Max(1, m.BandageCount);
                    m.Wounds = WoundState.Bits.ArmL | WoundState.Bits.LegR | WoundState.Bits.Torso | 1 << WoundState.Bits.BleedShift;
                    break;
                case "lostlegs":
                    m.Hp = 40f;
                    m.Wounds = WoundState.Bits.LostLegL | WoundState.Bits.LostLegR | WoundState.Bits.Tourniquet;
                    break;
                case "tourniquet":
                    m.Hp = 45f;
                    m.Wounds = WoundState.Bits.LostArmL | 2 << WoundState.Bits.BleedShift;
                    m.SetAction(Loc.Tr("Giữ E để garô"), 0.6f);
                    break;
                case "tab":
                    m.ShowAll = true;
                    break;
            }
        }
    }

    /// <summary>
    /// HUD theo ngữ cảnh: quyết định khung nào hiện. Máu, đạn, bản đồ nhỏ và dải cờ luôn hiện; phần còn lại chỉ bật khi vừa đổi
    /// hoặc khi giữ Tab. Không trễ: đổi là hiện ngay ở lần <see cref="Update"/> đó.
    /// </summary>
    public sealed class HudContext
    {
        /// <summary>Dòng hạ gục tự ẩn sau từng này giây (dòng có mình giữ lâu hơn).</summary>
        public const float FeedSeconds = 5f, OwnFeedSeconds = 8f;

        public bool Compass { get; private set; }
        public bool Squad { get; private set; }
        public bool Money { get; private set; }
        public bool Slots { get; private set; }
        public bool Items { get; private set; }
        public bool Tickets { get; private set; }

        /// <summary>Bảng khí tài và dòng gợi ý phím của nó.</summary>
        public bool Gadget { get; private set; }
        public bool GadgetHint { get; private set; }
        public const float RespawnHintSeconds = 6f;
        private bool _gadgetAlive, _gadgetHeld;
        private int _gadgetSig;
        private float _gadgetUntil, _hintUntil;

        public void UpdateGadget(float now, bool showAll, bool alive, bool held, int sig)
        {
            if (alive && !_gadgetAlive) _hintUntil = now + RespawnHintSeconds;
            else if (sig != _gadgetSig || held != _gadgetHeld) _gadgetUntil = now + 3f;
            _gadgetAlive = alive;
            _gadgetHeld = held;
            _gadgetSig = sig;
            // Đang cầm thì dòng gợi ý là cách dùng món đó, giữ nguyên.
            GadgetHint = held || now < _hintUntil;
            Gadget = GadgetHint || showAll || now < _gadgetUntil;
        }

        private bool _started;
        private int _squadSig, _money, _slotSig, _itemSig, _flagSig;
        private float _squadUntil, _moneyUntil, _slotUntil, _itemUntil, _ticketUntil;

        public void Update(HudModel m)
        {
            float now = m.Clock;

            int squad = m.SquadMembers.Count;
            for (int i = 0; i < m.SquadMembers.Count; i++)
                squad = squad * 7 + (!m.SquadMembers[i].Alive ? 2 : m.SquadMembers[i].Hp < 50f ? 1 : 0);
            int slots = m.ActiveWeaponIndex;
            for (int i = 0; i < m.WeaponSlots.Length; i++) slots = slots * 31 + (m.WeaponSlots[i].Label?.GetHashCode() ?? 0);
            int items = m.FragCount + 11 * (m.SmokeCount + 11 * (m.FlashCount + 11 * (m.MineCount
                + 11 * (m.BandageCount + 11 * (m.MedkitCount + 11 * m.ActiveItemSlot)))));
            int flags = 0;
            for (int i = 0; i < m.Flags.Count; i++) flags = flags * 5 + (int)m.Flags[i].Owner;

            if (_started)
            {
                if (squad != _squadSig) _squadUntil = now + 5f;
                if (m.Money != _money) _moneyUntil = now + 4f;
                if (slots != _slotSig) _slotUntil = now + 3f;
                if (items != _itemSig) _itemUntil = now + 3f;
                if (flags != _flagSig) _ticketUntil = now + 5f;
            }

            _started = true;
            _squadSig = squad;
            _money = m.Money;
            _slotSig = slots;
            _itemSig = items;
            _flagSig = flags;

            bool all = m.ShowAll;
            Compass = all || m.IsAiming;
            Squad = all || now < _squadUntil;
            Money = all || m.Phase == MatchPhase.Prep || now < _moneyUntil;
            Slots = all || now < _slotUntil;
            bool canHeal = m.Hp < 60f && m.BandageCount + m.MedkitCount > 0;
            Items = all || canHeal || m.ActiveItemSlot != 0 || now < _itemUntil;
            bool ticketsLow = Mathf.Min(m.TicketsBlue, m.TicketsRed) < m.MaxTickets / 5;
            Tickets = all || ticketsLow || m.Capture.Active || now < _ticketUntil;
        }

        public static bool FeedRowVisible(in KillfeedEntry e, float now, bool showAll) =>
            showAll || now - e.PushedAt < (e.IsLocalInvolved ? OwnFeedSeconds : FeedSeconds);
    }
}
