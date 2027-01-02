using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace TenTides.UI.Bag
{
    /// <summary>
    /// Lớp phủ túi đồ: sáu nhãn điểm lắp có đường chỉ tới súng thật, túi 12 ô bên phải, khung so sánh dưới súng.
    /// Nửa trên và hai mép màn hình để trống cho người chơi canh địch. Không biết gì về luật: chỉ hiện và báo thao tác.
    /// Chỉ số ô: 0..5 điểm lắp, 6..17 túi; <see cref="TabTarget"/>+0..2 là ba khẩu súng.
    /// </summary>
    public sealed class BagPanel : VisualElement
    {
        public const int TabTarget = 100;
        private const float DragThreshold = 8f;

        private static readonly Color Text = new Color(0.93f, 0.94f, 0.92f);
        private static readonly Color Dim = new Color(0.70f, 0.72f, 0.68f);
        private static readonly Color Accent = new Color(0.93f, 0.72f, 0.32f);
        public static readonly Color Better = new Color(0.50f, 0.85f, 0.55f);
        public static readonly Color Worse = new Color(1f, 0.60f, 0.52f);

        // Vị trí nhãn (phần trăm màn hình), theo thứ tự BagRules.Parts: ngắm, nòng, tay cầm, băng, báng, đèn. Nòng súng chỉ sang trái.
        // Đặt xa điểm lắp trên mô hình để nhãn không che đầu đường chỉ.
        private static readonly Vector2[] ChipAt =
        {
            new Vector2(25f, 43f), new Vector2(6f, 47f), new Vector2(10f, 76f), new Vector2(24f, 85f), new Vector2(54f, 43f), new Vector2(39f, 88f),
        };

        private readonly Label[] _chipTitle = new Label[6], _chipItem = new Label[6];
        private readonly Label[] _cellName = new Label[12], _cellNote = new Label[12];
        private readonly Label[] _tabs = new Label[3];
        private readonly VisualElement[] _cells = new VisualElement[18];
        private readonly BagIcon[] _icons = new BagIcon[12];
        private readonly Vector2?[] _anchors = new Vector2?[6];
        private readonly VisualElement _lines, _compare, _fill, _bar;
        private readonly Label _message, _hint, _compareTitle, _header, _ghost;

        private int _pressed = -1;
        private Vector2 _pressAt;
        private bool _dragging;

        /// <summary>Con trỏ chuột đi qua ô.</summary>
        public event Action<int> Hovered;
        /// <summary>Bấm một ô hoặc một khẩu.</summary>
        public event Action<int> Clicked;
        /// <summary>Kéo từ ô này thả vào ô / khẩu kia.</summary>
        public event Action<int, int> Dropped;
        /// <summary>Bấm phải vào ô.</summary>
        public event Action<int> SecondaryClicked;

        public BagPanel()
        {
            name = "tt-bag";
            pickingMode = PickingMode.Ignore;
            Stretch(this);

            _lines = new VisualElement { pickingMode = PickingMode.Ignore };
            Stretch(_lines);
            _lines.generateVisualContent += DrawLines;
            Add(_lines);

            for (int i = 0; i < 6; i++)
            {
                VisualElement chip = MakeBox(this, i);
                chip.style.position = Position.Absolute;
                chip.style.left = Length.Percent(ChipAt[i].x);
                chip.style.top = Length.Percent(ChipAt[i].y);
                chip.style.width = 176f;
                _chipTitle[i] = MakeLabel(chip, 13, Accent);
                _chipItem[i] = MakeLabel(chip, 15, Text);
                _chipItem[i].style.whiteSpace = WhiteSpace.Normal;
            }

            var bag = Panel(this);
            bag.style.right = Length.Percent(5f);
            bag.style.top = Length.Percent(45f);
            bag.style.width = 450f;

            var tabRow = Row(bag);
            for (int i = 0; i < 3; i++)
            {
                _tabs[i] = MakeLabel(tabRow, 15, Text);
                _tabs[i].pickingMode = PickingMode.Position;
                _tabs[i].userData = TabTarget + i;
                _tabs[i].style.width = 140f;
                _tabs[i].style.marginRight = 4f;
                _tabs[i].style.borderBottomWidth = 3f;
                _tabs[i].style.overflow = Overflow.Hidden;
                Wire(_tabs[i], TabTarget + i);
            }

            _header = MakeLabel(bag, 13, Dim);
            _header.style.marginTop = 6f;
            VisualElement grid = Row(bag);
            grid.style.flexWrap = Wrap.Wrap;
            for (int i = 0; i < 12; i++)
            {
                VisualElement cell = MakeBox(grid, 6 + i);
                cell.style.width = 136f; // 3 cột (BagRules.Columns) phải lọt trong 450 trừ lề khung
                cell.style.height = 70f;
                cell.style.marginRight = 4f;
                cell.style.marginBottom = 4f;
                cell.style.overflow = Overflow.Hidden;
                VisualElement top = Row(cell);
                top.style.height = 20f;
                top.style.justifyContent = Justify.SpaceBetween;
                _icons[i] = new BagIcon();
                top.Add(_icons[i]);
                _cellNote[i] = MakeLabel(top, 13, Dim);
                _cellName[i] = MakeLabel(cell, 15, Text);
                _cellName[i].style.whiteSpace = WhiteSpace.Normal;
            }

            _bar = new VisualElement { pickingMode = PickingMode.Ignore };
            _bar.style.height = 5f;
            _bar.style.backgroundColor = new Color(1f, 1f, 1f, 0.16f);
            _fill = new VisualElement { pickingMode = PickingMode.Ignore };
            _fill.style.height = 5f;
            _fill.style.backgroundColor = Accent;
            _bar.Add(_fill);
            bag.Add(_bar);
            _message = MakeLabel(bag, 15, Accent);
            _message.style.whiteSpace = WhiteSpace.Normal;
            _hint = MakeLabel(bag, 13, Dim);
            _hint.style.whiteSpace = WhiteSpace.Normal;

            _compare = Panel(this);
            SetPistol(false);
            _compare.style.top = Length.Percent(70f);
            _compare.style.width = 360f;
            _compareTitle = MakeLabel(_compare, 15, Text);
            _compareTitle.style.whiteSpace = WhiteSpace.Normal;

            _ghost = new Label { pickingMode = PickingMode.Ignore };
            _ghost.style.position = Position.Absolute;
            _ghost.style.color = Text;
            _ghost.style.backgroundColor = new Color(0.03f, 0.04f, 0.05f, 0.95f);
            _ghost.style.paddingLeft = _ghost.style.paddingRight = 8f;
            _ghost.style.display = DisplayStyle.None;
            Add(_ghost);

            TacticalUi.Apply(this);
        }

        /// <summary>Súng lục nhỏ, băng đạn nằm gần giữa màn: dời khung so sánh sang phải cho khỏi che.</summary>
        public void SetPistol(bool pistol) => _compare.style.left = Length.Percent(pistol ? 52f : 44f);

        public void SetChip(int part, bool shown, string title, string item, bool filled, bool focused)
        {
            _cells[part].style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
            _chipTitle[part].text = title;
            _chipItem[part].text = item;
            _chipItem[part].style.color = filled ? Text : Dim;
            Highlight(_cells[part], focused);
        }

        public void SetCell(int i, string itemId, string name, string note, bool usable, bool focused)
        {
            _icons[i].Set(itemId, usable ? Text : Dim);
            _cellName[i].text = name;
            _cellName[i].style.color = usable ? Text : Dim;
            _cellNote[i].text = note;
            Highlight(_cells[6 + i], focused);
        }

        public void SetTab(int i, string text, bool active)
        {
            _tabs[i].text = text;
            _tabs[i].style.color = active ? Text : Dim;
            _tabs[i].style.borderBottomColor = active ? Accent : Color.clear;
        }

        public void SetTexts(string header, string message, string hint)
        {
            _header.text = header;
            _message.text = message;
            _message.style.display = string.IsNullOrEmpty(message) ? DisplayStyle.None : DisplayStyle.Flex;
            _hint.text = hint;
        }

        /// <summary>Thanh thời gian lắp; âm là ẩn.</summary>
        public void SetProgress(float k)
        {
            _bar.style.display = k < 0f ? DisplayStyle.None : DisplayStyle.Flex;
            if (k >= 0f) _fill.style.width = Length.Percent(Mathf.Clamp01(k) * 100f);
        }

        public struct Row3
        {
            public string Label, Before, After;
            public float BeforeValue, AfterValue;
            /// <summary>1 tốt hơn, -1 kém hơn, 0 như cũ.</summary>
            public int Verdict;
        }

        public void SetCompare(string title, IReadOnlyList<Row3> rows, string note)
        {
            _compare.style.display = title == null ? DisplayStyle.None : DisplayStyle.Flex;
            if (title == null) return;
            _compare.Clear();
            _compareTitle.text = title;
            _compare.Add(_compareTitle);
            for (int i = 0; rows != null && i < rows.Count; i++)
            {
                Row3 r = rows[i];
                Color c = r.Verdict > 0 ? Better : r.Verdict < 0 ? Worse : Text;
                VisualElement line = Row(_compare);
                line.style.marginTop = 4f;
                MakeLabel(line, 13, Dim).text = r.Label;
                line[0].style.width = 116f;
                var bars = new VisualElement { pickingMode = PickingMode.Ignore };
                bars.style.width = 60f;
                bars.style.justifyContent = Justify.Center;
                float max = Mathf.Max(r.BeforeValue, r.AfterValue, 1e-6f);
                bars.Add(Bar(r.BeforeValue / max, Dim));
                bars.Add(Bar(r.AfterValue / max, c));
                line.Add(bars);
                Label v = MakeLabel(line, 13, c);
                v.style.marginLeft = 8f;
                v.text = r.Before + " → " + r.After + (r.Verdict > 0 ? "  ▲" : r.Verdict < 0 ? "  ▼" : ""); // ▲ tốt hơn, ▼ kém hơn: không chỉ dựa màu
            }

            if (!string.IsNullOrEmpty(note))
            {
                Label n = MakeLabel(_compare, 13, Dim);
                n.style.whiteSpace = WhiteSpace.Normal;
                n.style.marginTop = 4f;
                n.text = note;
            }
        }

        /// <summary>Điểm lắp trên màn (phần 0..1 của khung, gốc trên trái); null nếu súng không hiện.</summary>
        public void SetAnchor(int part, Vector2? at)
        {
            _anchors[part] = at;
            _lines.MarkDirtyRepaint();
        }

        private void DrawLines(MeshGenerationContext ctx)
        {
            Painter2D p = ctx.painter2D;
            float w = _lines.layout.width, h = _lines.layout.height;
            for (int i = 0; i < 6; i++)
            {
                if (!_anchors[i].HasValue) continue;
                var end = new Vector2(_anchors[i].Value.x * w, _anchors[i].Value.y * h);
                Rect chip = _cells[i].layout;
                var from = new Vector2(Mathf.Clamp(end.x, chip.xMin, chip.xMax), Mathf.Clamp(end.y, chip.yMin, chip.yMax));
                // Viền tối dưới đường sáng để còn thấy trên nền trời, nền tuyết.
                Line(p, from, end, new Color(0f, 0f, 0f, 0.7f), 4f);
                Line(p, from, end, _cells[i].ClassListContains("tt-hot") ? Accent : Text, 1.5f);
                p.fillColor = Accent;
                p.BeginPath();
                p.Arc(end, 4f, 0f, 360f);
                p.Fill();
            }
        }

        private static void Line(Painter2D p, Vector2 a, Vector2 b, Color c, float width)
        {
            p.strokeColor = c;
            p.lineWidth = width;
            p.BeginPath();
            p.MoveTo(a);
            p.LineTo(b);
            p.Stroke();
        }

        private void Wire(VisualElement e, int index)
        {
            e.RegisterCallback<PointerEnterEvent>(_ => Hovered?.Invoke(index));
            e.RegisterCallback<PointerDownEvent>(ev =>
            {
                ev.StopPropagation();
                if (ev.button == 1)
                {
                    SecondaryClicked?.Invoke(index);
                    return;
                }

                if (ev.button != 0) return;
                _pressed = index;
                _pressAt = ev.position;
                _dragging = false;
                e.CapturePointer(ev.pointerId);
            });
            e.RegisterCallback<PointerMoveEvent>(ev =>
            {
                if (_pressed != index || !e.HasPointerCapture(ev.pointerId)) return;
                if (!_dragging && ((Vector2)ev.position - _pressAt).magnitude < DragThreshold) return;
                if (!_dragging && index >= TabTarget) return;
                _dragging = true;
                Vector2 local = this.WorldToLocal(ev.position);
                _ghost.text = index < 6 ? _chipItem[index].text : _cellName[index - 6].text;
                _ghost.style.left = local.x + 12f;
                _ghost.style.top = local.y + 6f;
                _ghost.style.display = DisplayStyle.Flex;
            });
            e.RegisterCallback<PointerUpEvent>(ev =>
            {
                if (_pressed != index || ev.button != 0) return;
                bool dragged = _dragging;
                EndDrag();
                e.ReleasePointer(ev.pointerId);
                if (!dragged)
                {
                    Clicked?.Invoke(index);
                    return;
                }

                for (VisualElement hit = panel?.Pick(ev.position); hit != null; hit = hit.parent)
                {
                    if (!(hit.userData is int target)) continue;
                    if (target != index) Dropped?.Invoke(index, target);
                    break;
                }
            });
        }

        public void EndDrag()
        {
            _pressed = -1;
            _dragging = false;
            _ghost.style.display = DisplayStyle.None;
        }

        private VisualElement MakeBox(VisualElement parent, int index)
        {
            var box = new VisualElement { userData = index };
            box.AddToClassList("tt-frame");
            box.style.paddingLeft = box.style.paddingRight = 8f;
            box.style.paddingTop = box.style.paddingBottom = 4f;
            parent.Add(box);
            _cells[index] = box;
            Wire(box, index);
            return box;
        }

        private static void Highlight(VisualElement e, bool on) => e.EnableInClassList("tt-hot", on);

        private static VisualElement Panel(VisualElement parent)
        {
            var p = new VisualElement();
            p.AddToClassList("tt-frame");
            p.style.position = Position.Absolute;
            p.style.paddingLeft = p.style.paddingRight = 10f;
            p.style.paddingTop = p.style.paddingBottom = 8f;
            parent.Add(p);
            return p;
        }

        private static VisualElement Row(VisualElement parent)
        {
            var r = new VisualElement { pickingMode = PickingMode.Ignore };
            r.style.flexDirection = FlexDirection.Row;
            parent.Add(r);
            return r;
        }

        private static VisualElement Bar(float k, Color c)
        {
            var b = new VisualElement { pickingMode = PickingMode.Ignore };
            b.style.height = 4f;
            b.style.marginBottom = 1f;
            b.style.width = Length.Percent(k * 100f);
            b.style.backgroundColor = c;
            return b;
        }

        private static Label MakeLabel(VisualElement parent, int size, Color color)
        {
            var l = new Label { pickingMode = PickingMode.Ignore };
            l.style.fontSize = size;
            l.style.color = color;
            l.style.marginLeft = l.style.marginRight = l.style.paddingLeft = l.style.paddingRight = 0f;
            parent.Add(l);
            return l;
        }

        private static void Stretch(VisualElement e)
        {
            e.style.position = Position.Absolute;
            e.style.left = e.style.right = e.style.top = e.style.bottom = 0f;
        }
    }
}
