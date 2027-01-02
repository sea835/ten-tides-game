using TenTides.Localization;
using UnityEngine;
using UnityEngine.UIElements;

namespace TenTides.UI
{
    /// <summary>
    /// Phần HudView của W30: ẩn / hiện khung theo <see cref="HudContext"/>, hình người cạnh máu, vòng tiến độ và gợi ý garô.
    /// Ẩn bằng visibility để không giẫm lên display mà phần khác của HudView đang quản. Hai hook: BuildContext, UpdateContext.
    /// </summary>
    public sealed partial class HudView
    {
        private readonly HudContext _context = new HudContext();
        private BodyElement _body;
        private ProgressRingElement _ring;
        private VisualElement _itemsRow;
        private string _actionShown;

        public HudContext Context => _context;
        public BodyElement Body => _body;

        private void BuildContext()
        {
            _body = null;
            _ring = null;
            _actionShown = null;
            _itemsRow = _itemPills[0]?.parent;
            // Khung máu neo đáy: đặt hàng đồ trên cùng thì nó hiện / ẩn làm khung cao / thấp mà thanh máu đứng yên.
            if (_itemsRow?.parent != null)
            {
                _itemsRow.parent.Insert(0, _itemsRow);
                _itemsRow.style.marginBottom = 5f;
            }

            // Khung máu cao thấp theo hàng đồ: gợi ý lên xe luôn đứng trên mép khung.
            VisualElement promptRow = _hudRoot.Q("vehicle-prompt")?.parent;
            _vitalsBox?.RegisterCallback<GeometryChangedEvent>(e =>
            {
                if (promptRow != null && e.newRect.height > 0f) promptRow.style.bottom = VehiclePromptBottom(e.newRect.height);
            });

            VisualElement hpRow = _hpLabel?.parent;
            if (hpRow != null)
            {
                _body = new BodyElement();
                _body.style.marginRight = 8f;
                hpRow.Insert(0, _body);
            }

            if (_actionProgressBox != null)
            {
                _actionProgressBox.style.flexDirection = FlexDirection.Row;
                _actionProgressBox.style.alignItems = Align.Center;
                _ring = new ProgressRingElement();
                _actionProgressBox.Insert(0, _ring);
            }
        }

        /// <summary>Khung máu neo cách đáy 20 px; chừa thêm 8 px. Không thấp hơn chỗ cũ trong USS (136 px).</summary>
        public static float VehiclePromptBottom(float vitalsHeight) => Mathf.Max(136f, 20f + vitalsHeight + 8f);

        private void UpdateContext(HudModel m)
        {
            _context.Update(m);
            Show(_hudRoot.Q("compass"), _context.Compass);
            Show(_squadPanel, _context.Squad);
            Show(_moneyBox, _context.Money);
            for (int i = 0; i < _slotBoxes.Length; i++) Show(_slotBoxes[i], _context.Slots);
            if (_itemsRow != null) _itemsRow.style.display = _context.Items ? DisplayStyle.Flex : DisplayStyle.None;
            // Món đã hết thì không chiếm chỗ (giữ Tab thì xem đủ).
            ShowPill(0, m.FragCount > 0 || m.ActiveItemSlot == 4);
            ShowPill(1, m.SmokeCount > 0 || m.ActiveItemSlot == 5);
            ShowPill(2, m.FlashCount > 0 || m.ActiveItemSlot == 6);
            ShowPill(3, m.MineCount > 0 || m.ActiveItemSlot == 7);
            ShowPill(4, m.BandageCount > 0);
            ShowPill(5, m.MedkitCount > 0);
            Show(_ticketsBlueBox, _context.Tickets);
            Show(_ticketsRedBox, _context.Tickets);

            // Đấu vòng bo: số người / hạ gục khi giữ Tab; vòng bo và đồng hồ khi sắp có chuyện.
            bool zone = m.ShowAll || m.Phase == MatchPhase.Prep || m.ZoneShrinking || m.ZoneTimeLeftSeconds < 15f;
            Show(_aliveCountLabel?.parent, m.ShowAll);
            Show(_killsCountLabel?.parent, m.ShowAll);
            Show(_zonePill, zone);
            Show(_matchClockBattle?.parent, m.ShowAll || m.TimeLeftSeconds < 60f);

            int rows = Mathf.Min(m.Killfeed.Count, _killfeedPool.Count);
            for (int i = 0; i < rows; i++)
                Show(_killfeedPool[i].Root, HudContext.FeedRowVisible(m.Killfeed[i], m.Clock, m.ShowAll));

            _body?.Set(m.Wounds);
            UpdateAction(m);
            UpdateLight(m); // W32 (HudView.Light.cs)
        }

        private void UpdateAction(HudModel m)
        {
            if (_actionProgressBox == null) return;
            // Thứ tự: việc đang làm (SetAction) → đang hồi máu → gợi ý garô.
            bool ring = m.ActionProgress >= 0f;
            string text = ring ? m.ActionText
                : !string.IsNullOrEmpty(m.ActionProgressText) ? m.ActionProgressText
                : BodyElement.NeedsTourniquet(m.Wounds) ? Loc.Tr("Giữ E để garô")
                : string.Empty;
            if (!m.IsAlive)
            {
                ring = false;
                text = string.Empty;
            }

            _ring.style.display = ring ? DisplayStyle.Flex : DisplayStyle.None;
            if (ring) _ring.Set(m.ActionProgress);
            DisplayStyle display = ring || text.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            if (_actionProgressBox.style.display != display) _actionProgressBox.style.display = display;
            if (_actionProgressLabel != null && text != _actionShown)
            {
                _actionShown = text;
                _actionProgressLabel.text = text;
            }
        }

        private void ShowPill(int index, bool has)
        {
            Label pill = _itemPills[index];
            if (pill == null) return;
            pill.EnableInClassList("empty", !has);
            var want = new StyleEnum<DisplayStyle>(has || _model.ShowAll ? DisplayStyle.Flex : DisplayStyle.None);
            if (pill.style.display != want) pill.style.display = want;
        }

        private static void Show(VisualElement e, bool show)
        {
            if (e == null) return;
            var want = new StyleEnum<Visibility>(show ? Visibility.Visible : Visibility.Hidden);
            if (e.style.visibility != want) e.style.visibility = want;
        }
    }

    /// <summary>Vòng tiến độ 0..1 cho garô / kéo / lắp.</summary>
    public sealed class ProgressRingElement : VisualElement
    {
        private float _progress;

        public float Progress => _progress;

        public ProgressRingElement()
        {
            name = "action-ring";
            pickingMode = PickingMode.Ignore;
            style.width = 30f;
            style.height = 30f;
            style.marginRight = 8f;
            generateVisualContent += Draw;
        }

        public void Set(float progress)
        {
            if (Mathf.Abs(progress - _progress) < 0.005f) return;
            _progress = progress;
            MarkDirtyRepaint();
        }

        private void Draw(MeshGenerationContext mgc)
        {
            Painter2D p = mgc.painter2D;
            var c = new Vector2(15f, 15f);
            p.lineWidth = 4f;
            p.strokeColor = new Color(1f, 1f, 1f, 0.2f);
            p.BeginPath();
            p.Arc(c, 12f, 0f, 360f);
            p.Stroke();
            if (_progress <= 0f) return;
            p.strokeColor = HudPalette.Accent;
            p.BeginPath();
            p.Arc(c, 12f, -90f, -90f + 360f * _progress);
            p.Stroke();
        }
    }
}
