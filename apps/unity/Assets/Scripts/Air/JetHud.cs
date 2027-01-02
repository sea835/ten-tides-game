using System;
using System.Collections.Generic;
using TenTides.Core.Air;
using TenTides.Localization;
using TenTides.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace TenTides.AirView
{
    /// <summary>Số liệu một khung cho HUD bay. Điểm trên màn hình là viewport Unity (0..1, gốc dưới trái).</summary>
    public sealed class JetHudData
    {
        public bool Active;
        public string Prompt = "";
        public int SpeedKmh, Altitude, ThrottlePct, Hp, Bombs, Missiles, Flares;
        public bool Afterburner, Cockpit, HeatLocked;
        public float Heat;
        public string Warning = "";
        public bool WarningRed;
        public bool Hints, OnGround;
        public bool HasNose, HasBomb, HasLock, Locked;
        public Vector2 Nose, Bomb, Lock;
        public float LockProgress;
        public readonly List<(Vector2 At, int Meters)> Enemies = new List<(Vector2, int)>(8);
    }

    /// <summary>
    /// HUD tiêm kích dựng bằng mã trên cùng UIDocument với AirHud (cùng khung, màu, chữ). Giữa màn hình chỉ có vòng ngắm mảnh;
    /// số liệu nằm hai bên và sát đáy để không che tầm nhìn.
    /// </summary>
    public sealed class JetHud
    {
        private static readonly Color Ink = new Color(0.953f, 0.945f, 0.918f, 0.95f);
        private static readonly Color Amber = new Color(1f, 0.91f, 0.627f, 1f);
        private static readonly Color Red = new Color(1f, 0.33f, 0.26f, 1f);
        private static readonly Color Panel = new Color(0.031f, 0.055f, 0.078f, 0.76f);
        private const int MaxEnemyLabels = 6;

        private readonly VisualElement _root = Fill("jet-hud");
        private readonly VisualElement _flight;
        private readonly VisualElement _canvas;
        private readonly VisualElement _heatFill;
        private readonly Label _speed, _alt, _throttle, _weapons, _hp, _warning, _hint, _prompt;
        private readonly Label[] _enemyLabels = new Label[MaxEnemyLabels];
        private JetHudData _data;
        private int _speedWas = -1, _altWas = -1, _thrWas = -1, _hpWas = -1, _ammoWas = -1, _heatWas = -1;
        private readonly int[] _metersWas = new int[MaxEnemyLabels];
        private int _hintWas = -1;

        public JetHud()
        {
            _flight = Fill("jet-flight");
            _root.Add(_flight);
            _canvas = Fill("jet-canvas");
            _canvas.generateVisualContent += Draw;
            _flight.Add(_canvas);

            _speed = Box(_flight, 22, Length.Percent(13), Length.Percent(47), 130);
            _alt = Box(_flight, 22, Length.Percent(80), Length.Percent(47), 130);

            // Hai góc dưới: giữa màn hình để cho máy bay và đồng hồ trong khoang.
            var panel = new VisualElement { pickingMode = PickingMode.Ignore };
            Frame(panel);
            panel.style.alignItems = Align.Center;
            panel.style.position = Position.Absolute;
            panel.style.right = 16;
            panel.style.bottom = 16;
            _flight.Add(panel);
            _throttle = Text(panel, 16);
            _weapons = Text(panel, 16);
            _hp = Text(panel, 14);
            var heat = new VisualElement { pickingMode = PickingMode.Ignore };
            heat.style.width = 180;
            heat.style.height = 5;
            heat.style.marginTop = 3;
            heat.style.backgroundColor = new Color(1f, 1f, 1f, 0.16f);
            _heatFill = new VisualElement { pickingMode = PickingMode.Ignore };
            _heatFill.style.height = 5;
            heat.Add(_heatFill);
            panel.Add(heat);

            _warning = Text(Row(_flight, Length.Percent(22), null), 22);
            _hint = Text(_flight, 14);
            _hint.style.position = Position.Absolute;
            _hint.style.left = 16;
            _hint.style.bottom = 16;
            _hint.style.maxWidth = 480;
            _hint.style.whiteSpace = WhiteSpace.Normal;
            Frame(_hint);

            for (int i = 0; i < MaxEnemyLabels; i++)
            {
                Label l = Text(_flight, 14);
                l.style.position = Position.Absolute;
                l.style.color = Red;
                l.style.display = DisplayStyle.None;
                _enemyLabels[i] = l;
            }

            _prompt = Text(Row(_root, null, 162), 15);
            _prompt.style.color = Amber;
            Frame(_prompt);
        }

        public void Apply(VisualElement host, JetHudData d)
        {
            if (host == null) return;
            if (_root.parent != host) host.Add(_root);
            _data = d;

            Show(_prompt, !d.Active && d.Prompt.Length > 0);
            if (d.Prompt.Length > 0 && !ReferenceEquals(_prompt.text, d.Prompt)) _prompt.text = d.Prompt;
            Show(_flight, d.Active);
            if (!d.Active) return;

            Show(_throttle, !d.Cockpit); // trong khoang đã có đồng hồ ga
            if (d.SpeedKmh != _speedWas) { _speedWas = d.SpeedKmh; _speed.text = Loc.Tr("TỐC ĐỘ") + "\n" + d.SpeedKmh + " km/h"; }
            if (d.Altitude != _altWas) { _altWas = d.Altitude; _alt.text = Loc.Tr("ĐỘ CAO") + "\n" + d.Altitude + " m"; }
            int thr = d.ThrottlePct + (d.Afterburner ? 1000 : 0);
            if (thr != _thrWas)
            {
                _thrWas = thr;
                _throttle.text = d.Afterburner ? Loc.Tr("GA {0}% · TĂNG LỰC", d.ThrottlePct) : Loc.Tr("GA {0}%", d.ThrottlePct);
                _throttle.style.color = d.Afterburner ? Amber : Ink;
            }
            int ammo = d.Bombs * 100 + d.Missiles * 10 + d.Flares;
            if (ammo != _ammoWas) { _ammoWas = ammo; _weapons.text = Loc.Tr("Bom {0} · Tên lửa {1} · Pháo sáng {2}", d.Bombs, d.Missiles, d.Flares); }
            if (d.Hp != _hpWas)
            {
                _hpWas = d.Hp;
                _hp.text = Loc.Tr("Thân {0}%", d.Hp);
                _hp.style.color = d.Hp < 35 ? Red : Ink;
            }
            int heat = Mathf.RoundToInt(d.Heat * 100f) + (d.HeatLocked ? 1000 : 0);
            if (heat != _heatWas)
            {
                _heatWas = heat;
                _heatFill.style.width = Length.Percent(d.Heat * 100f);
                _heatFill.style.backgroundColor = d.HeatLocked ? Red : Amber;
            }

            Show(_warning, d.Warning.Length > 0);
            if (d.Warning.Length > 0)
            {
                if (!ReferenceEquals(_warning.text, d.Warning)) _warning.text = d.Warning;
                _warning.style.color = d.WarningRed ? Red : Amber;
            }

            int hint = !d.Hints ? 0 : 1 + (d.OnGround ? 1 : 0) + (Gamepad.current != null ? 2 : 0);
            Show(_hint, hint != 0);
            if (hint != 0 && hint != _hintWas) { _hintWas = hint; _hint.text = HintText(d.OnGround, Gamepad.current != null); }

            float w = _canvas.contentRect.width, h = _canvas.contentRect.height;
            for (int i = 0; i < MaxEnemyLabels; i++)
            {
                bool on = i < d.Enemies.Count;
                Show(_enemyLabels[i], on);
                if (!on) continue;
                (Vector2 at, int meters) = d.Enemies[i];
                _enemyLabels[i].style.left = at.x * w - 20f;
                _enemyLabels[i].style.top = (1f - at.y) * h + 18f;
                if (meters != _metersWas[i] || string.IsNullOrEmpty(_enemyLabels[i].text)) { _metersWas[i] = meters; _enemyLabels[i].text = meters + " m"; }
            }
            _canvas.MarkDirtyRepaint();
        }

        public static string HintText(bool onGround, bool gamepad)
        {
            string s = Loc.Tr("Chuột: lái theo tâm ngắm · W/S: ga · Shift: đốt tăng lực · A/D: lượn nhẹ")
                + "\n" + Loc.Tr("LMB: pháo · Space: bom · RMB: tên lửa (khi đã khoá) · X: pháo sáng · V: khoang lái · F: rời máy bay");
            if (gamepad) s += "\n" + Loc.Tr("Tay cầm: cần phải lái · LT/cần trái ga · L3 tăng lực · RT pháo · X bom · RB tên lửa · LB pháo sáng · R3 camera · Y rời");
            if (onGround) s = Loc.Tr("Cất cánh: giữ W, đủ 180 km/h thì đưa chuột lên") + "\n" + s;
            return s;
        }

        private void Draw(MeshGenerationContext mgc)
        {
            JetHudData d = _data;
            if (d == null || !d.Active) return;
            Rect r = _canvas.contentRect;
            if (r.width < 2f) return;
            Vector2 At(Vector2 vp) => new Vector2(vp.x * r.width, (1f - vp.y) * r.height);
            Painter2D p = mgc.painter2D;
            p.lineWidth = 2f;

            // Vòng ngắm = nơi chuột đang chỉ; dấu mũi = nơi máy bay đang hướng tới (pháo bắn theo dấu này).
            var centre = new Vector2(r.width * 0.5f, r.height * 0.5f);
            p.strokeColor = new Color(1f, 1f, 1f, 0.55f);
            Circle(p, centre, 13f);
            if (d.HasNose)
            {
                Vector2 n = At(d.Nose);
                p.strokeColor = d.HeatLocked ? Red : Amber;
                p.BeginPath();
                p.MoveTo(n + new Vector2(-16f, 0f)); p.LineTo(n + new Vector2(-6f, 0f)); p.LineTo(n + new Vector2(0f, 6f));
                p.LineTo(n + new Vector2(6f, 0f)); p.LineTo(n + new Vector2(16f, 0f));
                p.Stroke();
                if (d.HasBomb)
                {
                    Vector2 b = At(d.Bomb);
                    p.strokeColor = new Color(0.55f, 1f, 0.6f, 0.9f);
                    p.BeginPath(); p.MoveTo(n + new Vector2(0f, 9f)); p.LineTo(b + new Vector2(0f, -9f)); p.Stroke();
                    Circle(p, b, 9f);
                    Circle(p, b, 1.5f);
                }
            }
            p.strokeColor = Red;
            for (int i = 0; i < d.Enemies.Count; i++) Square(p, At(d.Enemies[i].At), 16f);
            if (d.HasLock)
            {
                Vector2 c = At(d.Lock);
                p.strokeColor = d.Locked ? Red : Amber;
                p.lineWidth = d.Locked ? 3.5f : 2f;
                Circle(p, c, Mathf.Lerp(54f, 24f, d.LockProgress));
                if (d.Locked) Square(p, c, 24f);
            }
        }

        private static void Circle(Painter2D p, Vector2 c, float radius)
        {
            p.BeginPath();
            p.Arc(c, radius, 0f, 360f);
            p.Stroke();
        }

        private static void Square(Painter2D p, Vector2 c, float half)
        {
            p.BeginPath();
            p.MoveTo(c + new Vector2(-half, -half)); p.LineTo(c + new Vector2(half, -half));
            p.LineTo(c + new Vector2(half, half)); p.LineTo(c + new Vector2(-half, half));
            p.ClosePath();
            p.Stroke();
        }

        private static VisualElement Fill(string name)
        {
            var e = new VisualElement { name = name, pickingMode = PickingMode.Ignore };
            e.style.position = Position.Absolute;
            e.style.left = 0f; e.style.right = 0f; e.style.top = 0f; e.style.bottom = 0f;
            return e;
        }

        private static VisualElement Row(VisualElement parent, Length? top, float? bottom)
        {
            var e = new VisualElement { pickingMode = PickingMode.Ignore };
            e.style.position = Position.Absolute;
            e.style.left = 0f; e.style.right = 0f;
            e.style.alignItems = Align.Center;
            if (top.HasValue) e.style.top = top.Value;
            if (bottom.HasValue) e.style.bottom = bottom.Value;
            parent.Add(e);
            return e;
        }

        private static Label Box(VisualElement parent, float size, Length left, Length top, float width)
        {
            Label l = Text(parent, size);
            Frame(l);
            l.style.position = Position.Absolute;
            l.style.left = left;
            l.style.top = top;
            l.style.width = width;
            l.style.unityTextAlign = TextAnchor.MiddleCenter;
            return l;
        }

        private static Label Text(VisualElement parent, float size)
        {
            var l = new Label { pickingMode = PickingMode.Ignore };
            l.style.fontSize = size;
            l.style.color = Ink;
            l.style.unityFontStyleAndWeight = FontStyle.Bold;
            l.style.textShadow = new TextShadow { offset = new Vector2(0f, 1f), blurRadius = 2f, color = new Color(0f, 0f, 0f, 0.8f) };
            parent.Add(l);
            return l;
        }

        private static void Frame(VisualElement e)
        {
            e.style.backgroundColor = Panel;
            e.style.paddingLeft = 10; e.style.paddingRight = 10; e.style.paddingTop = 4; e.style.paddingBottom = 4;
            e.style.borderTopLeftRadius = 8; e.style.borderTopRightRadius = 8; e.style.borderBottomLeftRadius = 8; e.style.borderBottomRightRadius = 8;
        }

        private static void Show(VisualElement e, bool on)
        {
            DisplayStyle want = on ? DisplayStyle.Flex : DisplayStyle.None;
            if (e.style.display != want) e.style.display = want;
        }
    }

    /// <summary>Biểu tượng máy bay hai phe, vẽ đè trong khung bản đồ nhỏ sẵn có (dùng phép chiếu của nó).</summary>
    public sealed class JetMapLayer : VisualElement
    {
        private readonly MinimapElement _map;
        private IReadOnlyList<JetContact> _contacts;

        public JetMapLayer(MinimapElement map)
        {
            _map = map;
            name = "minimap-jets";
            pickingMode = PickingMode.Ignore;
            style.position = Position.Absolute;
            style.left = 0f; style.right = 0f; style.top = 0f; style.bottom = 0f;
            generateVisualContent += Draw;
            map.Add(this);
        }

        public void Sync(IReadOnlyList<JetContact> contacts)
        {
            _contacts = contacts;
            MarkDirtyRepaint();
        }

        private void Draw(MeshGenerationContext mgc)
        {
            if (_contacts == null) return;
            Painter2D p = mgc.painter2D;
            for (int i = 0; i < _contacts.Count; i++)
            {
                JetContact c = _contacts[i];
                if (!c.Jet) continue;
                Vector2 at = _map.Project((float)c.X, (float)c.Z);
                Vector2 f = _map.Project((float)(c.X + Math.Sin(c.RotY) * 40.0), (float)(c.Z + Math.Cos(c.RotY) * 40.0)) - at;
                if (f.sqrMagnitude < 1e-6f) continue;
                f.Normalize();
                var s = new Vector2(-f.y, f.x);
                p.fillColor = c.Enemy ? new Color(1f, 0.33f, 0.26f, 1f) : new Color(0.35f, 0.62f, 1f, 1f);
                p.strokeColor = new Color(0f, 0f, 0f, 0.8f);
                p.lineWidth = 1f;
                p.BeginPath();
                p.MoveTo(at + f * 9f);
                p.LineTo(at + f * 1f + s * 2f);
                p.LineTo(at - f * 2f + s * 8f);
                p.LineTo(at - f * 4f + s * 2f);
                p.LineTo(at - f * 7f + s * 4f);
                p.LineTo(at - f * 7f - s * 4f);
                p.LineTo(at - f * 4f - s * 2f);
                p.LineTo(at - f * 2f - s * 8f);
                p.LineTo(at + f * 1f - s * 2f);
                p.ClosePath();
                p.Fill();
                p.Stroke();
            }
        }
    }
}
