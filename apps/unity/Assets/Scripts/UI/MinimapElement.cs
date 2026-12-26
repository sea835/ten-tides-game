using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace TenTides.UI
{
    /// <summary>Hình điểm đánh dấu trên minimap (U4-ACCESS): đồng đội / phe mình tròn, địch tam giác, trung lập vuông.</summary>
    public enum MinimapGlyph
    {
        Circle = 0,
        Triangle = 1,
        Square = 2
    }

    /// <summary>
    /// Renders the tactical minimap (flags, safe zone, teammates, and player heading arrow) using UI Toolkit Painter2D.
    /// Màu phe / đồng đội / mũi tên người chơi lấy từ <see cref="ColorblindPalette.Current"/>; ngoài màu còn có hình
    /// (<see cref="GlyphFor"/>) ở tâm mỗi cờ để người mù màu phân biệt phe mình và địch.
    /// </summary>
    public sealed class MinimapElement : VisualElement
    {
        private static readonly Color GridColor = new Color(1f, 1f, 1f, 0.07f);
        private static readonly Color ZoneStrokeColor = new Color(0.247f, 0.549f, 1f, 0.95f); // #3f8cff
        private static readonly Color NextZoneStrokeColor = new Color(1f, 1f, 1f, 0.65f);

        private readonly List<Label> _flagLabels = new List<Label>(HudModel.MaxFlags);
        private readonly string[] _cachedFlagTexts = new string[HudModel.MaxFlags];

        private HudModel _model;
        private int _lastVersion = -1;
        private float _lastPlayerX = float.NaN;
        private float _lastPlayerZ = float.NaN;
        private float _lastPlayerYaw = float.NaN;
        private float _lastSpan = float.NaN;
        private float _lastZoneR = float.NaN;
        private float _lastWidth = float.NaN;
        private float _lastHeight = float.NaN;
        private int _lastPaletteVersion = -1;
        private TeamSide _lastMySide = TeamSide.None;

        /// <summary>Hình đánh dấu của chủ cờ: phe mình tròn, phe kia tam giác, không ai giữ thì vuông. Chưa biết phe mình thì coi phe Xanh là phe mình.</summary>
        public static MinimapGlyph GlyphFor(TeamSide owner, TeamSide mySide)
        {
            if (owner == TeamSide.None) return MinimapGlyph.Square;
            TeamSide mine = mySide == TeamSide.None ? TeamSide.Blue : mySide;
            return owner == mine ? MinimapGlyph.Circle : MinimapGlyph.Triangle;
        }

        public MinimapElement()
        {
            name = "minimap-canvas";
            pickingMode = PickingMode.Ignore;
            style.position = Position.Absolute;
            style.left = 0f;
            style.right = 0f;
            style.top = 0f;
            style.bottom = 0f;
            style.overflow = Overflow.Hidden;

            for (int i = 0; i < HudModel.MaxFlags; i++)
            {
                var label = new Label();
                label.pickingMode = PickingMode.Ignore;
                label.AddToClassList("bm-flag-letter");
                label.style.display = DisplayStyle.None;
                _flagLabels.Add(label);
                Add(label);
            }

            generateVisualContent += OnGenerateVisualContent;
        }

        public void Sync(HudModel model)
        {
            _model = model;
            if (_model == null)
            {
                return;
            }

            float w = contentRect.width;
            float h = contentRect.height;
            bool changed =
                _model.MinimapVersion != _lastVersion ||
                !Mathf.Approximately(_model.PlayerX, _lastPlayerX) ||
                !Mathf.Approximately(_model.PlayerZ, _lastPlayerZ) ||
                !Mathf.Approximately(_model.PlayerYawRad, _lastPlayerYaw) ||
                !Mathf.Approximately(_model.MinimapSpan, _lastSpan) ||
                !Mathf.Approximately(_model.ZoneRadius, _lastZoneR) ||
                !Mathf.Approximately(w, _lastWidth) ||
                !Mathf.Approximately(h, _lastHeight) ||
                _lastPaletteVersion != ColorblindPalette.Version ||
                _lastMySide != _model.MySide;

            if (!changed)
            {
                return;
            }

            _lastVersion = _model.MinimapVersion;
            _lastPlayerX = _model.PlayerX;
            _lastPlayerZ = _model.PlayerZ;
            _lastPlayerYaw = _model.PlayerYawRad;
            _lastSpan = _model.MinimapSpan;
            _lastZoneR = _model.ZoneRadius;
            _lastWidth = w;
            _lastHeight = h;
            _lastPaletteVersion = ColorblindPalette.Version;
            _lastMySide = _model.MySide;

            SyncFlagLabels(w > 1f ? w : 240f, h > 1f ? h : 240f);
            MarkDirtyRepaint();
        }

        private void SyncFlagLabels(float width, float height)
        {
            float span = GetEffectiveSpan(_model);
            float scale = Mathf.Min(width, height) / span;
            float cx = GetCenterX(_model, span);
            float cz = GetCenterZ(_model, span);
            float halfW = width * 0.5f;
            float halfH = height * 0.5f;

            int flagCount = Mathf.Min(_model.Flags.Count, _flagLabels.Count);
            for (int i = 0; i < _flagLabels.Count; i++)
            {
                Label label = _flagLabels[i];
                if (i >= flagCount)
                {
                    if (label.style.display != DisplayStyle.None)
                    {
                        label.style.display = DisplayStyle.None;
                    }
                    continue;
                }

                FlagState flag = _model.Flags[i];
                float px = halfW + (flag.WorldX - cx) * scale;
                float py = halfH + (flag.WorldZ - cz) * scale;

                if (px < -14f || px > width + 14f || py < -14f || py > height + 14f)
                {
                    if (label.style.display != DisplayStyle.None)
                    {
                        label.style.display = DisplayStyle.None;
                    }
                    continue;
                }

                if (label.style.display != DisplayStyle.Flex)
                {
                    label.style.display = DisplayStyle.Flex;
                }

                string idText = flag.Id ?? string.Empty;
                if (!string.Equals(_cachedFlagTexts[i], idText, System.StringComparison.Ordinal))
                {
                    _cachedFlagTexts[i] = idText;
                    label.text = idText;
                }

                label.style.left = px - 10f;
                label.style.top = py - 9f;
            }
        }

        private void OnGenerateVisualContent(MeshGenerationContext mgc)
        {
            if (_model == null)
            {
                return;
            }

            float width = contentRect.width;
            float height = contentRect.height;
            if (width <= 1f || height <= 1f)
            {
                return;
            }

            Painter2D painter = mgc.painter2D;
            PaletteColors pal = ColorblindPalette.Current;
            float span = GetEffectiveSpan(_model);
            float scale = Mathf.Min(width, height) / span;
            float cx = GetCenterX(_model, span);
            float cz = GetCenterZ(_model, span);
            float halfW = width * 0.5f;
            float halfH = height * 0.5f;

            // Subtle tactical grid (50m intervals)
            DrawGrid(painter, width, height, cx, cz, scale, halfW, halfH);

            // Safe zone & next zone
            if (_model.ZoneRadius > 0f)
            {
                float zx = halfW + (_model.ZoneX - cx) * scale;
                float zy = halfH + (_model.ZoneZ - cz) * scale;
                DrawCircleStroke(painter, zx, zy, _model.ZoneRadius * scale, ZoneStrokeColor, 2f);
            }

            if (_model.NextZoneRadius > 0f)
            {
                float nzx = halfW + (_model.NextZoneX - cx) * scale;
                float nzy = halfH + (_model.NextZoneZ - cz) * scale;
                DrawCircleStroke(painter, nzx, nzy, _model.NextZoneRadius * scale, NextZoneStrokeColor, 1.5f);
            }

            // Capture flags
            for (int i = 0; i < _model.Flags.Count; i++)
            {
                FlagState flag = _model.Flags[i];
                float fx = halfW + (flag.WorldX - cx) * scale;
                float fy = halfH + (flag.WorldZ - cz) * scale;
                float r = Mathf.Clamp(flag.Radius * scale, 10f, 34f);

                Color baseCol = pal.TeamColor(flag.Owner);
                if (flag.Locked) baseCol.a = 0.5f;
                Color fillCol = new Color(baseCol.r, baseCol.g, baseCol.b, flag.Locked ? 0.08f : 0.30f);

                painter.BeginPath();
                painter.Arc(new Vector2(fx, fy), r, 0f, 360f);
                painter.ClosePath();
                painter.fillColor = fillCol;
                painter.Fill();
                painter.strokeColor = baseCol;
                painter.lineWidth = flag.Locked ? 1f : 3f;
                painter.Stroke();

                if (flag.Locked) DrawLock(painter, fx + r * 0.75f, fy + r * 0.45f, 4f);
                else
                {
                    // Vòng ngoài trắng: cờ đang mở.
                    painter.BeginPath();
                    painter.Arc(new Vector2(fx, fy), r + 3f, 0f, 360f);
                    painter.ClosePath();
                    painter.strokeColor = new Color(1f, 1f, 1f, 0.85f);
                    painter.lineWidth = 1.5f;
                    painter.Stroke();
                }

                // Huy hiệu hình ở mép trên vòng cờ (tâm cờ đã có chữ cái).
                DrawGlyph(painter, GlyphFor(flag.Owner, _model.MySide), fx, fy - r, 5.5f, baseCol);
            }

            // Teammate dots
            for (int i = 0; i < _model.Teammates.Count; i++)
            {
                MinimapMate mate = _model.Teammates[i];
                float mx = halfW + (mate.WorldX - cx) * scale;
                float my = halfH + (mate.WorldZ - cz) * scale;
                if (mx < -8f || mx > width + 8f || my < -8f || my > height + 8f)
                {
                    continue;
                }

                painter.BeginPath();
                painter.Arc(new Vector2(mx, my), 5f, 0f, 360f);
                painter.ClosePath();
                painter.fillColor = pal.Squad;
                painter.Fill();
                painter.strokeColor = Color.white;
                painter.lineWidth = 1.5f;
                painter.Stroke();
            }

            // Local player arrow
            if (_model.IsAlive)
            {
                float px = halfW + (_model.PlayerX - cx) * scale;
                float py = halfH + (_model.PlayerZ - cz) * scale;
                DrawPlayerArrow(painter, px, py, ArrowAngleRad(_model.PlayerYawRad), pal.Accent);
            }
        }

        private static void DrawGrid(Painter2D painter, float width, float height, float cx, float cz, float scale, float halfW, float halfH)
        {
            const float stepMeters = 50f;
            float stepPx = stepMeters * scale;
            if (stepPx < 14f)
            {
                return;
            }

            painter.strokeColor = GridColor;
            painter.lineWidth = 1f;
            painter.BeginPath();

            float startWorldX = Mathf.Floor((cx - halfW / scale) / stepMeters) * stepMeters;
            float endWorldX = cx + halfW / scale;
            for (float wx = startWorldX; wx <= endWorldX; wx += stepMeters)
            {
                float x = halfW + (wx - cx) * scale;
                painter.MoveTo(new Vector2(x, 0f));
                painter.LineTo(new Vector2(x, height));
            }

            float startWorldZ = Mathf.Floor((cz - halfH / scale) / stepMeters) * stepMeters;
            float endWorldZ = cz + halfH / scale;
            for (float wz = startWorldZ; wz <= endWorldZ; wz += stepMeters)
            {
                float y = halfH + (wz - cz) * scale;
                painter.MoveTo(new Vector2(0f, y));
                painter.LineTo(new Vector2(width, y));
            }

            painter.Stroke();
        }

        private static void DrawCircleStroke(Painter2D painter, float cx, float cy, float radius, Color strokeColor, float lineWidth)
        {
            if (radius <= 0.5f)
            {
                return;
            }

            painter.BeginPath();
            painter.Arc(new Vector2(cx, cy), radius, 0f, 360f);
            painter.ClosePath();
            painter.strokeColor = strokeColor;
            painter.lineWidth = lineWidth;
            painter.Stroke();
        }

        /// <summary>
        /// Góc xoay mũi tên (đỉnh vẽ hướng lên) cho hướng nhìn <paramref name="playerYawRad"/> = −yaw Unity. Bản đồ vẽ z web hướng xuống,
        /// còn yaw 0 nhìn về +z web, nên phải quay thêm 180°.
        /// </summary>
        public static float ArrowAngleRad(float playerYawRad) => Mathf.PI - playerYawRad;

        private static void DrawPlayerArrow(Painter2D painter, float px, float py, float angleRad, Color fill)
        {
            float cos = Mathf.Cos(angleRad);
            float sin = Mathf.Sin(angleRad);

            Vector2 tip = RotatePoint(0f, -9f, cos, sin, px, py);
            Vector2 right = RotatePoint(6.5f, 6.5f, cos, sin, px, py);
            Vector2 notch = RotatePoint(0f, 3.2f, cos, sin, px, py);
            Vector2 left = RotatePoint(-6.5f, 6.5f, cos, sin, px, py);

            painter.BeginPath();
            painter.MoveTo(tip);
            painter.LineTo(right);
            painter.LineTo(notch);
            painter.LineTo(left);
            painter.ClosePath();
            painter.fillColor = fill;
            painter.Fill();
            painter.strokeColor = Color.black;
            painter.lineWidth = 1.5f;
            painter.Stroke();
        }

        private static Vector2 RotatePoint(float x, float y, float cos, float sin, float ox, float oy)
        {
            return new Vector2(ox + x * cos - y * sin, oy + x * sin + y * cos);
        }

        private static float GetEffectiveSpan(HudModel model)
        {
            float maxSpan = Mathf.Max(20f, model.MapHalfSize * 2f);
            float requested = model.MinimapSpan > 1f ? model.MinimapSpan : 380f;
            return Mathf.Min(maxSpan, requested);
        }

        private static float GetCenterX(HudModel model, float span)
        {
            return span >= model.MapHalfSize * 1.98f ? 0f : model.PlayerX;
        }

        private static float GetCenterZ(HudModel model, float span)
        {
            return span >= model.MapHalfSize * 1.98f ? 0f : model.PlayerZ;
        }

        /// <summary>Ổ khoá nhỏ (cờ khoá): thân vuông, quai tròn; `s` là nửa bề ngang.</summary>
        public static void DrawLock(Painter2D painter, float x, float y, float s)
        {
            painter.BeginPath();
            painter.Arc(new Vector2(x, y), s * 0.65f, 180f, 360f);
            painter.strokeColor = Color.white;
            painter.lineWidth = s * 0.35f;
            painter.Stroke();

            painter.BeginPath();
            painter.MoveTo(new Vector2(x - s, y));
            painter.LineTo(new Vector2(x + s, y));
            painter.LineTo(new Vector2(x + s, y + s * 1.3f));
            painter.LineTo(new Vector2(x - s, y + s * 1.3f));
            painter.ClosePath();
            painter.fillColor = Color.white;
            painter.Fill();
            painter.strokeColor = new Color(0f, 0f, 0f, 0.8f);
            painter.lineWidth = 1f;
            painter.Stroke();
        }

        private static void DrawGlyph(Painter2D painter, MinimapGlyph glyph, float x, float y, float size, Color fill)
        {
            painter.BeginPath();
            switch (glyph)
            {
                case MinimapGlyph.Triangle:
                    painter.MoveTo(new Vector2(x, y - size * 1.15f));
                    painter.LineTo(new Vector2(x + size, y + size * 0.8f));
                    painter.LineTo(new Vector2(x - size, y + size * 0.8f));
                    painter.ClosePath();
                    break;
                case MinimapGlyph.Square:
                    painter.MoveTo(new Vector2(x - size * 0.8f, y - size * 0.8f));
                    painter.LineTo(new Vector2(x + size * 0.8f, y - size * 0.8f));
                    painter.LineTo(new Vector2(x + size * 0.8f, y + size * 0.8f));
                    painter.LineTo(new Vector2(x - size * 0.8f, y + size * 0.8f));
                    painter.ClosePath();
                    break;
                default:
                    painter.Arc(new Vector2(x, y), size * 0.9f, 0f, 360f);
                    painter.ClosePath();
                    break;
            }

            painter.fillColor = fill;
            painter.Fill();
            painter.strokeColor = Color.white;
            painter.lineWidth = 1.5f;
            painter.Stroke();
        }
    }
}
