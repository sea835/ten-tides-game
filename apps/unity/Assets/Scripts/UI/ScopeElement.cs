using System.Collections.Generic;
using TenTides.Localization;
using UnityEngine;
using UnityEngine.UIElements;

namespace TenTides.UI
{
    /// <summary>
    /// Ống ngắm có kính: bóng đen ngoài vành kính (có bóng mờ bên trong mép), vạch ngắm theo loại ống, vạch bù đạn rơi.
    /// Vành kính trôi nhẹ theo thị sai khi lắc / xoay chuột; vạch ngắm đứng đúng tâm màn hình.
    /// // TS: apps/client/src/game/battle/BattleHud.tsx dòng 134–228 (ScopeView), battle.css dòng 183–315.
    /// </summary>
    public sealed class ScopeElement : OverlayCanvas
    {
        private static readonly Color Shade = new Color(0f, 0f, 0f, 0.94f);
        private static readonly Color LineColor = new Color(0f, 0f, 0f, 0.85f);
        private static readonly Color Red = new Color(1f, 0.231f, 0.184f, 1f);
        private const int ShadowRings = 14;
        /// <summary>Số vành tối đa khi bóng lệch: vành thêm cho khỏi lộ khe giữa các vành ở phía bóng dày.</summary>
        private const int MaxShadowRings = 56;

        private ScopeReticleKind _reticle;
        private float _eyeVmin = 34f;
        private Vector2 _ringOffset;
        private Vector2 _shadowOffset;
        private readonly List<ScopeTick> _ticks = new List<ScopeTick>(8);
        private readonly List<Label> _tickLabels = new List<Label>(8);
        private readonly Label _zeroLabel;
        private string _lastZeroText;
        private float _lastW = -1f;
        private float _lastH = -1f;

        public ScopeElement()
        {
            name = "scope";
            style.display = DisplayStyle.None;
            _zeroLabel = new Label();
            _zeroLabel.pickingMode = PickingMode.Ignore;
            _zeroLabel.style.position = Position.Absolute;
            _zeroLabel.style.left = 0f;
            _zeroLabel.style.right = 0f;
            _zeroLabel.style.bottom = new StyleLength(new Length(16f, LengthUnit.Percent));
            _zeroLabel.style.unityTextAlign = TextAnchor.MiddleCenter;
            _zeroLabel.style.fontSize = 14f;
            _zeroLabel.style.color = new Color(0.87f, 0.87f, 0.87f, 1f);
            Add(_zeroLabel);
        }

        public bool IsShown => style.display == DisplayStyle.Flex;
        public int TickCount => _ticks.Count;
        public ScopeReticleKind Reticle => _reticle;
        /// <summary>Độ lệch bóng mép hiện tại (px), cho test và ảnh chụp.</summary>
        public Vector2 ShadowOffsetPx => _shadowOffset;

        /// <summary>Cập nhật một khung. <paramref name="viewportW"/>/<paramref name="viewportH"/> là kích thước layout của HUD.</summary>
        public void Apply(ScopeState s, bool enabled, Vector2 parallaxPx, float viewportW, float viewportH)
        {
            float opacity = enabled && s.Active ? ScopeMath.Opacity(s.AdsT) : 0f;
            bool show = opacity > 0.001f;
            if (show != IsShown)
            {
                style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            }

            if (!show)
            {
                return;
            }

            style.opacity = opacity;
            bool changed = false;
            float eye = ScopeMath.EyeRadiusVmin(s.Zoom);
            if (!Mathf.Approximately(eye, _eyeVmin)) { _eyeVmin = eye; changed = true; }
            if (_reticle != s.Reticle) { _reticle = s.Reticle; changed = true; }
            // Hơi thở (B-GUN-6): nín thở thì vành kính gần đứng yên, cạn hơi thì lắc mạnh; bóng mép dày lên phía mắt lệch tới.
            Vector2 ring = ScopeMath.RingOffset(parallaxPx, s.Breath, viewportH);
            float radiusPx = eye * Mathf.Min(viewportW, viewportH) * 0.01f;
            Vector2 shadow = ScopeMath.ShadowOffset(ring, ScopeMath.ShadowDrift(s.Breath, radiusPx), radiusPx);
            if ((ring - _ringOffset).sqrMagnitude > 0.01f) { _ringOffset = ring; changed = true; }
            if ((shadow - _shadowOffset).sqrMagnitude > 0.01f) { _shadowOffset = shadow; changed = true; }
            if (!Mathf.Approximately(viewportW, _lastW) || !Mathf.Approximately(viewportH, _lastH))
            {
                _lastW = viewportW;
                _lastH = viewportH;
                changed = true;
            }

            if (TicksDiffer(s.Ticks))
            {
                _ticks.Clear();
                _ticks.AddRange(s.Ticks);
                changed = true;
                LayoutTickLabels(viewportW, viewportH);
            }
            else if (changed)
            {
                LayoutTickLabels(viewportW, viewportH);
            }

            string sight = string.IsNullOrEmpty(s.SightName) ? string.Empty : Loc.Tr(s.SightName);
            string zero = Loc.Tr("{0} · chỉnh {1} m  [PgUp]/[PgDn]", sight, Mathf.RoundToInt(s.ZeroMeters));
            if (zero != _lastZeroText)
            {
                _lastZeroText = zero;
                _zeroLabel.text = zero;
            }

            if (changed)
            {
                MarkDirtyRepaint();
            }
        }

        private bool TicksDiffer(List<ScopeTick> other)
        {
            if (other.Count != _ticks.Count)
            {
                return true;
            }

            for (int i = 0; i < other.Count; i++)
            {
                if (other[i].Meters != _ticks[i].Meters || Mathf.Abs(other[i].OffsetPx - _ticks[i].OffsetPx) > 0.5f)
                {
                    return true;
                }
            }

            return false;
        }

        private void LayoutTickLabels(float w, float h)
        {
            while (_tickLabels.Count < _ticks.Count)
            {
                var l = new Label();
                l.pickingMode = PickingMode.Ignore;
                l.style.position = Position.Absolute;
                l.style.color = new Color(0f, 0f, 0f, 0.85f);
                l.style.textShadow = new TextShadow { color = Color.clear };
                Add(l);
                _tickLabels.Add(l);
            }

            float fontPx = Mathf.Max(11f, h * 0.014f);
            for (int i = 0; i < _tickLabels.Count; i++)
            {
                Label l = _tickLabels[i];
                if (i >= _ticks.Count)
                {
                    l.style.display = DisplayStyle.None;
                    continue;
                }

                ScopeTick t = _ticks[i];
                bool red = _reticle == ScopeReticleKind.Chevron;
                float widthPx = t.WidthVh * h * 0.01f;
                l.style.display = DisplayStyle.Flex;
                l.style.fontSize = fontPx;
                l.style.color = red ? new Color(1f, 0.353f, 0.29f, 1f) : new Color(0f, 0f, 0f, 0.85f);
                l.text = (t.Meters / 100).ToString(System.Globalization.CultureInfo.InvariantCulture);
                l.style.left = w * 0.5f + widthPx * 0.5f + h * 0.006f;
                l.style.top = h * 0.5f + t.OffsetPx - fontPx * 0.6f;
            }
        }

        protected override void Draw(MeshGenerationContext mgc)
        {
            float w = contentRect.width;
            float h = contentRect.height;
            if (w <= 1f || h <= 1f)
            {
                return;
            }

            Painter2D p = mgc.painter2D;
            float vmin = Mathf.Min(w, h) * 0.01f;
            float vh = h * 0.01f;
            float radius = _eyeVmin * vmin;
            Vector2 screenC = new Vector2(w * 0.5f, h * 0.5f);
            Vector2 ringC = screenC + _ringOffset;

            // Bóng đen ngoài vành kính: hình chữ nhật lớn trừ hình tròn (lỗ nhìn).
            p.fillColor = Shade;
            p.BeginPath();
            float m = Mathf.Abs(_ringOffset.x) + Mathf.Abs(_ringOffset.y) + 4f;
            p.MoveTo(new Vector2(-m, -m));
            p.LineTo(new Vector2(w + m, -m));
            p.LineTo(new Vector2(w + m, h + m));
            p.LineTo(new Vector2(-m, h + m));
            p.ClosePath();
            p.MoveTo(new Vector2(ringC.x + radius, ringC.y));
            p.Arc(ringC, radius, 0f, 360f);
            p.ClosePath();
            p.Fill(FillRule.OddEven);

            // Bóng mờ trong mép kính (web: box-shadow inset 40px). Vẽ các vành mảnh đậm dần ra mép.
            float shadow = Mathf.Min(w, h) * 0.04f;
            int rings = Mathf.Clamp(ShadowRings + Mathf.RoundToInt(_shadowOffset.magnitude / 3f), ShadowRings, MaxShadowRings);
            float band = shadow / rings;
            // Phía bóng dày, khoảng cách giữa hai vành liền nhau rộng thêm |lệch|/rings: nét vẽ phải rộng bằng khoảng đó.
            p.lineWidth = band + _shadowOffset.magnitude / rings + 0.6f;
            for (int i = 0; i < rings; i++)
            {
                float k = 1f - (i + 0.5f) / rings;
                p.strokeColor = new Color(0f, 0f, 0f, 0.85f * k * k);
                p.BeginPath();
                // Mắt lệch thì tâm các vành trong dịch ngược chiều: phía lệch tới bóng lấn vào trong, phía kia bị đẩy ra ngoài mép.
                p.Arc(ringC + ScopeMath.ShadowRingShift(_shadowOffset, i, rings), radius - band * (i + 0.5f), 0f, 360f);
                p.Stroke();
            }

            DrawReticle(p, screenC, radius, vmin, vh);
            DrawTicks(p, screenC, vh);
        }

        private void DrawReticle(Painter2D p, Vector2 c, float radius, float vmin, float vh)
        {
            p.lineCap = LineCap.Butt;
            if (_reticle == ScopeReticleKind.Cross || _reticle == ScopeReticleKind.Mil)
            {
                p.strokeColor = LineColor;
                p.lineWidth = 1f;
                p.BeginPath();
                p.MoveTo(new Vector2(c.x - radius, c.y));
                p.LineTo(new Vector2(c.x + radius, c.y));
                p.MoveTo(new Vector2(c.x, c.y - radius));
                p.LineTo(new Vector2(c.x, c.y + radius));
                p.Stroke();
            }

            if (_reticle == ScopeReticleKind.Cross)
            {
                p.fillColor = new Color(1f, 0.231f, 0.184f, 0.35f);
                p.BeginPath();
                p.Arc(c, 4.5f, 0f, 360f);
                p.Fill();
                p.fillColor = Red;
                p.BeginPath();
                p.Arc(c, 2f, 0f, 360f);
                p.Fill();
            }
            else if (_reticle == ScopeReticleKind.Mil)
            {
                // Ba vạch dày: trái, phải và dưới, cách tâm 12 vmin, dài 22 vmin (cắt bởi bóng đen ngoài vành).
                p.strokeColor = LineColor;
                p.lineWidth = 3f;
                p.BeginPath();
                p.MoveTo(new Vector2(c.x - radius, c.y));
                p.LineTo(new Vector2(c.x - radius + 22f * vmin, c.y));
                p.MoveTo(new Vector2(c.x + 12f * vmin, c.y));
                p.LineTo(new Vector2(c.x + 34f * vmin, c.y));
                p.MoveTo(new Vector2(c.x, c.y + 12f * vmin));
                p.LineTo(new Vector2(c.x, c.y + 34f * vmin));
                p.Stroke();
            }
            else if (_reticle == ScopeReticleKind.Chevron)
            {
                // Chữ V đỏ (web: tam giác viền): đỉnh ở đúng tâm, hai đầu dưới lệch ±1,2 vh, cao 1,6 vh.
                p.fillColor = new Color(1f, 0.235f, 0.157f, 0.35f);
                p.BeginPath();
                p.MoveTo(new Vector2(c.x, c.y - 0.2f * vh));
                p.LineTo(new Vector2(c.x - 1.5f * vh, c.y + 1.9f * vh));
                p.LineTo(new Vector2(c.x + 1.5f * vh, c.y + 1.9f * vh));
                p.ClosePath();
                p.Fill();
                p.fillColor = Red;
                p.BeginPath();
                p.MoveTo(c);
                p.LineTo(new Vector2(c.x - 1.2f * vh, c.y + 1.6f * vh));
                p.LineTo(new Vector2(c.x + 1.2f * vh, c.y + 1.6f * vh));
                p.ClosePath();
                p.Fill();
            }
        }

        private void DrawTicks(Painter2D p, Vector2 c, float vh)
        {
            bool red = _reticle == ScopeReticleKind.Chevron;
            p.lineWidth = 1f;
            p.strokeColor = red ? Red : new Color(0f, 0f, 0f, 0.9f);
            for (int i = 0; i < _ticks.Count; i++)
            {
                ScopeTick t = _ticks[i];
                float half = t.WidthVh * vh * 0.5f;
                float y = c.y + t.OffsetPx;
                p.BeginPath();
                p.MoveTo(new Vector2(c.x - half, y));
                p.LineTo(new Vector2(c.x + half, y));
                p.Stroke();
            }
        }
    }
}
