using System.Collections.Generic;
using Unity.Profiling;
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
    /// Nền (địa hình, nhà, sông…) là texture vẽ sẵn nằm ngay dưới phần tử này, chỉ dời / xoay; ở đây chỉ vẽ biểu tượng.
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

        private static readonly ProfilerMarker SyncMarker = new ProfilerMarker("TT.Minimap.Sync");
        private static readonly ProfilerMarker DrawMarker = new ProfilerMarker("TT.Minimap.Draw");
        private const float RepaintInterval = 1f / 30f;
        private const float EdgeMargin = 11f;

        private VisualElement _background;
        private VisualElement _outside;
        private Label _distanceLabel;
        private readonly Vector2[] _obstacles = new Vector2[HudModel.MaxFlags + 48];
        private int _distanceShown = -1;
        private const float EdgeDotSize = 10f, EdgeDotGap = 26f;
        private readonly Vector2[] _flagPos = new Vector2[HudModel.MaxFlags];
        private readonly bool[] _flagOff = new bool[HudModel.MaxFlags];
        private readonly Vector2[] _edgePos = new Vector2[HudModel.MaxFlags];
        private float _nextSync;
        private bool _lastNorthUp = true;

        // Khung nhìn của lần Sync này (dùng chung cho nhãn, nền và biểu tượng).
        private float _scale, _centerX, _centerZ, _rotation, _width, _height;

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
            bool resized = !Mathf.Approximately(w, _lastWidth) || !Mathf.Approximately(h, _lastHeight);
            if (Application.isPlaying && !resized && Time.unscaledTime < _nextSync) return;

            bool changed =
                resized ||
                _model.MinimapVersion != _lastVersion ||
                _model.MinimapNorthUp != _lastNorthUp ||
                !Mathf.Approximately(_model.PlayerX, _lastPlayerX) ||
                !Mathf.Approximately(_model.PlayerZ, _lastPlayerZ) ||
                !Mathf.Approximately(_model.PlayerYawRad, _lastPlayerYaw) ||
                !Mathf.Approximately(_model.MinimapSpan, _lastSpan) ||
                !Mathf.Approximately(_model.ZoneRadius, _lastZoneR) ||
                _lastPaletteVersion != ColorblindPalette.Version ||
                _lastMySide != _model.MySide;

            if (!changed)
            {
                return;
            }

            using var mark = SyncMarker.Auto();
            _nextSync = Time.unscaledTime + RepaintInterval;
            _lastVersion = _model.MinimapVersion;
            _lastNorthUp = _model.MinimapNorthUp;
            _lastPlayerX = _model.PlayerX;
            _lastPlayerZ = _model.PlayerZ;
            _lastPlayerYaw = _model.PlayerYawRad;
            _lastSpan = _model.MinimapSpan;
            _lastZoneR = _model.ZoneRadius;
            _lastWidth = w;
            _lastHeight = h;
            _lastPaletteVersion = ColorblindPalette.Version;
            _lastMySide = _model.MySide;

            UpdateView(w > 1f ? w : 240f, h > 1f ? h : 240f);
            SyncBackground();
            SyncFlagLabels();
            MarkDirtyRepaint();
        }

        private void UpdateView(float width, float height)
        {
            _width = width;
            _height = height;
            float span = GetEffectiveSpan(_model);
            _scale = Mathf.Min(width, height) / span;
            // Xoay theo hướng nhìn thì luôn lấy mình làm tâm.
            _centerX = _model.MinimapNorthUp ? GetCenterX(_model, span) : _model.PlayerX;
            _centerZ = _model.MinimapNorthUp ? GetCenterZ(_model, span) : _model.PlayerZ;
            _rotation = MinimapMath.MapRotationRad(_model.PlayerYawRad, _model.MinimapNorthUp);
        }

        /// <summary>Điểm (x, z) web → toạ độ trong khung.</summary>
        public Vector2 Project(float worldX, float worldZ)
        {
            var d = new Vector2((worldX - _centerX) * _scale, (worldZ - _centerZ) * _scale);
            return new Vector2(_width * 0.5f, _height * 0.5f) + MinimapMath.Rotate(d, _rotation);
        }

        /// <summary>Nền "ngoài bản đồ": gạch chéo mờ trên xám tối của khung, nằm dưới cả texture bản đồ.</summary>
        private void EnsureOutside()
        {
            if (hierarchy.parent == null) return;
            if (_outside == null)
            {
                _outside = new VisualElement { name = "minimap-outside", pickingMode = PickingMode.Ignore };
                _outside.style.position = Position.Absolute;
                _outside.style.left = 0f;
                _outside.style.right = 0f;
                _outside.style.top = 0f;
                _outside.style.bottom = 0f;
                _outside.generateVisualContent += DrawHatch;
            }

            if (_outside.hierarchy.parent != hierarchy.parent) hierarchy.parent.Insert(0, _outside);
        }

        private static void DrawHatch(MeshGenerationContext mgc)
        {
            Rect r = mgc.visualElement.contentRect;
            if (r.width <= 1f || r.height <= 1f) return;
            Painter2D p = mgc.painter2D;
            p.strokeColor = new Color(1f, 1f, 1f, 0.05f);
            p.lineWidth = 3f;
            p.BeginPath();
            for (float x = 10f; x < r.width + r.height; x += 10f)
            {
                p.MoveTo(new Vector2(Mathf.Min(x, r.width), Mathf.Max(0f, x - r.width)));
                p.LineTo(new Vector2(Mathf.Max(0f, x - r.height), Mathf.Min(x, r.height)));
            }

            p.Stroke();
        }

        private void SyncBackground()
        {
            EnsureOutside();
            MinimapBackground map = _model.MapBackground;
            if (map == null || map.Texture == null || hierarchy.parent == null)
            {
                if (_background != null) _background.style.display = DisplayStyle.None;
                return;
            }

            if (_background == null)
            {
                _background = new VisualElement { name = "minimap-background", pickingMode = PickingMode.Ignore, usageHints = UsageHints.DynamicTransform };
                _background.style.position = Position.Absolute;
                _background.style.left = 0f;
                _background.style.top = 0f;
            }

            if (_background.hierarchy.parent != hierarchy.parent) hierarchy.parent.Insert(1, _background); // trên "ngoài bản đồ"
            float side = map.Half * 2f * _scale;
            float u = (_centerX + map.Half) * _scale, v = (_centerZ + map.Half) * _scale;
            IStyle s = _background.style;
            s.display = DisplayStyle.Flex;
            s.backgroundImage = map.Texture;
            s.width = side;
            s.height = side;
            s.transformOrigin = new TransformOrigin(u, v);
            s.translate = new Translate(_width * 0.5f - u, _height * 0.5f - v);
            s.rotate = new Rotate(Angle.Radians(_rotation));
        }

        /// <summary>Vị trí cờ trong khung; cờ ngoài khung nằm trên mép và được dồn để không đè nhau.</summary>
        private void LayoutFlags(float width, float height)
        {
            int count = Mathf.Min(_model.Flags.Count, HudModel.MaxFlags);
            int edge = 0;
            for (int i = 0; i < count; i++)
            {
                _flagPos[i] = Project(_model.Flags[i].WorldX, _model.Flags[i].WorldZ);
                _flagOff[i] = MinimapMath.ClampToFrame(ref _flagPos[i], width, height, EdgeMargin);
                if (_flagOff[i]) _edgePos[edge++] = _flagPos[i];
            }

            MinimapMath.SpreadOnEdge(_edgePos, edge, width, height, EdgeMargin, EdgeDotGap);
            for (int i = 0, k = 0; i < count; i++)
                if (_flagOff[i]) _flagPos[i] = _edgePos[k++];
        }

        /// <summary>Cờ được ghi khoảng cách: cờ đang chiếm; không có thì cờ ngoài khung gần nhất. −1 nếu không cần ghi.</summary>
        private int DistanceFlag()
        {
            int count = Mathf.Min(_model.Flags.Count, HudModel.MaxFlags);
            int best = -1;
            float bestSqr = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                FlagState f = _model.Flags[i];
                if (_model.Capture.Active && f.Id == _model.Capture.FlagId) return _flagOff[i] ? i : -1;
                float dx = f.WorldX - _model.PlayerX, dz = f.WorldZ - _model.PlayerZ;
                if (_flagOff[i] && dx * dx + dz * dz < bestSqr)
                {
                    bestSqr = dx * dx + dz * dz;
                    best = i;
                }
            }

            return best;
        }

        private void SyncFlagLabels()
        {
            LayoutFlags(_width, _height);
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

                if (label.style.display != DisplayStyle.Flex)
                {
                    label.style.display = DisplayStyle.Flex;
                }

                string idText = _model.Flags[i].Id ?? string.Empty;
                if (!string.Equals(_cachedFlagTexts[i], idText, System.StringComparison.Ordinal))
                {
                    _cachedFlagTexts[i] = idText;
                    label.text = idText;
                }

                // Ngoài khung: chữ nằm thẳng trên chấm (vẽ ở OnGenerateVisualContent): trắng trên phe, đen trên cờ chưa ai giữ.
                bool neutral = _model.Flags[i].Owner == TeamSide.None;
                label.EnableInClassList("edge", _flagOff[i]);
                label.EnableInClassList("neutral", _flagOff[i] && neutral);
                label.style.left = Mathf.Clamp(_flagPos[i].x - 10f, 0f, Mathf.Max(0f, _width - 20f));
                // Tam giác có trọng tâm thấp hơn tâm chấm.
                float drop = _flagOff[i] && GlyphFor(_model.Flags[i].Owner, _model.MySide) == MinimapGlyph.Triangle ? 2f : 0f;
                label.style.top = Mathf.Clamp(_flagPos[i].y - 9f + drop, 0f, Mathf.Max(0f, _height - 18f));
            }

            SyncDistanceLabel();
        }

        /// <summary>Khoảng cách nằm cạnh chấm, lệch vào trong khung; là phần tử anh em để không lẫn với nhãn cờ.</summary>
        private void SyncDistanceLabel()
        {
            if (hierarchy.parent == null) return;
            if (_distanceLabel == null)
            {
                _distanceLabel = new Label { name = "minimap-flag-distance", pickingMode = PickingMode.Ignore };
                _distanceLabel.AddToClassList("bm-flag-letter");
                _distanceLabel.style.width = 40f;
            }

            if (_distanceLabel.hierarchy.parent != hierarchy.parent) hierarchy.parent.Add(_distanceLabel);
            int i = DistanceFlag();
            _distanceLabel.style.display = i < 0 ? DisplayStyle.None : DisplayStyle.Flex;
            if (i < 0) return;

            // Làm tròn 10 m để không dựng chuỗi liên tục.
            int metres = Mathf.RoundToInt(Vector2.Distance(new Vector2(_model.Flags[i].WorldX, _model.Flags[i].WorldZ),
                new Vector2(_model.PlayerX, _model.PlayerZ)) / 10f) * 10;
            if (metres != _distanceShown)
            {
                _distanceShown = metres;
                _distanceLabel.text = metres.ToString();
            }

            int count = 0;
            for (int k = 0; k < Mathf.Min(_model.Flags.Count, HudModel.MaxFlags); k++)
                if (k != i) _obstacles[count++] = _flagPos[k];
            List<MinimapMate> mates = _model.Allies.Count > 0 ? _model.Allies : _model.Teammates;
            for (int k = 0; k < mates.Count && count < _obstacles.Length; k++)
                _obstacles[count++] = Project(mates[k].WorldX, mates[k].WorldZ);

            Vector2 p = MinimapMath.PlaceBeside(_flagPos[i], _width, _height, EdgeMargin, _obstacles, count);
            _distanceLabel.style.left = p.x - 20f;
            _distanceLabel.style.top = p.y - 9f;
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

            using var mark = DrawMarker.Auto();
            UpdateView(width, height);
            Painter2D painter = mgc.painter2D;
            PaletteColors pal = ColorblindPalette.Current;

            // Chưa có nền vẽ sẵn thì giữ lưới 50 m.
            if (_model.MapBackground == null && _model.MinimapNorthUp)
                DrawGrid(painter, width, height, _centerX, _centerZ, _scale, width * 0.5f, height * 0.5f);

            // Safe zone & next zone
            if (_model.ZoneRadius > 0f)
            {
                Vector2 z = Project(_model.ZoneX, _model.ZoneZ);
                DrawCircleStroke(painter, z.x, z.y, _model.ZoneRadius * _scale, ZoneStrokeColor, 2f);
            }

            if (_model.NextZoneRadius > 0f)
            {
                Vector2 z = Project(_model.NextZoneX, _model.NextZoneZ);
                DrawCircleStroke(painter, z.x, z.y, _model.NextZoneRadius * _scale, NextZoneStrokeColor, 1.5f);
            }

            List<MinimapMate> mates = _model.Allies.Count > 0 ? _model.Allies : _model.Teammates;
            DrawCones(painter, mates, pal.Squad);

            // Capture flags
            LayoutFlags(width, height);
            for (int i = 0; i < Mathf.Min(_model.Flags.Count, HudModel.MaxFlags); i++)
            {
                FlagState flag = _model.Flags[i];
                Vector2 f = _flagPos[i];
                Color baseCol = pal.TeamColor(flag.Owner);
                if (_flagOff[i])
                {
                    // Chấm ở mép, vẫn giữ hình theo phe (mù màu); khoá thì nhạt hơn.
                    Color dot = flag.Owner == TeamSide.None ? baseCol : MinimapMath.DotFill(pal.TeamColor(flag.Owner));
                    DrawGlyph(painter, GlyphFor(flag.Owner, _model.MySide), f.x, f.y, EdgeDotSize, dot);
                    continue;
                }

                float r = Mathf.Clamp(flag.Radius * _scale, 10f, 34f);
                if (flag.Locked) baseCol.a = 0.5f;
                Color fillCol = new Color(baseCol.r, baseCol.g, baseCol.b, flag.Locked ? 0.08f : 0.30f);

                painter.BeginPath();
                painter.Arc(f, r, 0f, 360f);
                painter.ClosePath();
                painter.fillColor = fillCol;
                painter.Fill();
                // Viền tối dưới viền màu để cờ tách khỏi nền.
                painter.strokeColor = new Color(0f, 0f, 0f, 0.8f);
                painter.lineWidth = flag.Locked ? 3f : 6f;
                painter.Stroke();
                painter.strokeColor = baseCol;
                painter.lineWidth = flag.Locked ? 1f : 3f;
                painter.Stroke();

                if (flag.Locked) DrawLock(painter, f.x + r * 0.75f, f.y + r * 0.45f, 4f);
                else
                {
                    // Vòng ngoài trắng: cờ đang mở.
                    painter.BeginPath();
                    painter.Arc(f, r + 3f, 0f, 360f);
                    painter.ClosePath();
                    painter.strokeColor = new Color(1f, 1f, 1f, 0.85f);
                    painter.lineWidth = 1.5f;
                    painter.Stroke();
                }

                // Huy hiệu hình ở mép trên vòng cờ (tâm cờ đã có chữ cái).
                DrawGlyph(painter, GlyphFor(flag.Owner, _model.MySide), f.x, f.y - r, 5.5f, baseCol);
                if (_model.MapBackground?.Height != null)
                    DrawLevel(painter, f + new Vector2(r, 0f), MinimapMath.Level(_model.MapBackground.Height(flag.WorldX, flag.WorldZ), _model.PlayerY));
            }

            // Teammate dots: gom một đường cho cả đội.
            painter.BeginPath();
            for (int i = 0; i < mates.Count; i++)
            {
                Vector2 m = Project(mates[i].WorldX, mates[i].WorldZ);
                if (m.x < -8f || m.x > width + 8f || m.y < -8f || m.y > height + 8f) continue;
                painter.MoveTo(m + new Vector2(4.5f, 0f));
                painter.Arc(m, 4.5f, 0f, 360f);
                painter.ClosePath();
            }

            painter.fillColor = pal.Squad;
            painter.Fill();
            painter.strokeColor = Color.white;
            painter.lineWidth = 1.5f;
            painter.Stroke();

            for (int i = 0; i < mates.Count; i++)
            {
                MinimapMate mate = mates[i];
                if (!mate.HasPose) continue;
                Vector2 m = Project(mate.WorldX, mate.WorldZ);
                bool off = mate.NeedsAid && MinimapMath.ClampToFrame(ref m, width, height, EdgeMargin);
                if (!off && (m.x < 0f || m.x > width || m.y < 0f || m.y > height)) continue;
                if (mate.NeedsAid) DrawAid(painter, m, pal.Kill);
                DrawLevel(painter, m + new Vector2(7f, 0f), MinimapMath.Level(mate.Y, _model.PlayerY));
            }

            for (int i = 0; i < _model.Shots.Count; i++)
            {
                ShotPing shot = _model.Shots[i];
                Vector2 p = Project(shot.WorldX, shot.WorldZ);
                MinimapMath.ClampToFrame(ref p, width, height, 7f);
                DrawShot(painter, p, pal.Enemy, MinimapMath.ShotAlpha(shot.Age));
            }

            if (!_model.MinimapNorthUp) DrawNorth(painter, width, height);

            // Local player arrow
            if (_model.IsAlive)
            {
                Vector2 p = Project(_model.PlayerX, _model.PlayerZ);
                DrawPlayerArrow(painter, p.x, p.y, ArrowAngleRad(_model.PlayerYawRad) + _rotation, pal.Accent);
            }
        }

        /// <summary>Nón nhìn ±30° của đồng đội.</summary>
        private void DrawCones(Painter2D painter, List<MinimapMate> mates, Color color)
        {
            const float length = 17f, half = 30f * Mathf.Deg2Rad;
            painter.BeginPath();
            for (int i = 0; i < mates.Count; i++)
            {
                if (!mates[i].HasPose) continue;
                Vector2 m = Project(mates[i].WorldX, mates[i].WorldZ);
                if (m.x < 0f || m.x > _width || m.y < 0f || m.y > _height) continue;
                float a = ArrowAngleRad(mates[i].YawRad) + _rotation;
                painter.MoveTo(m);
                painter.LineTo(m + new Vector2(Mathf.Sin(a - half), -Mathf.Cos(a - half)) * length);
                painter.LineTo(m + new Vector2(Mathf.Sin(a + half), -Mathf.Cos(a + half)) * length);
                painter.ClosePath();
            }

            painter.fillColor = new Color(color.r, color.g, color.b, 0.35f);
            painter.Fill();
        }

        /// <summary>Đồng đội cần garô: ô trắng chữ thập, khác hẳn chấm tròn.</summary>
        private static void DrawAid(Painter2D painter, Vector2 p, Color cross)
        {
            DrawGlyph(painter, MinimapGlyph.Square, p.x, p.y, 9f, Color.white);
            painter.strokeColor = cross;
            painter.lineWidth = 3.5f;
            painter.BeginPath();
            painter.MoveTo(p + new Vector2(-5f, 0f));
            painter.LineTo(p + new Vector2(5f, 0f));
            painter.MoveTo(p + new Vector2(0f, -5f));
            painter.LineTo(p + new Vector2(0f, 5f));
            painter.Stroke();
        }

        /// <summary>Mũi tên cao / thấp hơn mình.</summary>
        private static void DrawLevel(Painter2D painter, Vector2 p, int level)
        {
            if (level == 0) return;
            float tip = -4f * level;
            painter.BeginPath();
            painter.MoveTo(p + new Vector2(0f, tip));
            painter.LineTo(p + new Vector2(4.5f, -tip));
            painter.LineTo(p + new Vector2(-4.5f, -tip));
            painter.ClosePath();
            painter.fillColor = Color.white;
            painter.Fill();
            painter.strokeColor = Color.black;
            painter.lineWidth = 1f;
            painter.Stroke();
        }

        /// <summary>Tiếng súng địch: sao bốn cánh.</summary>
        private static void DrawShot(Painter2D painter, Vector2 p, Color color, float alpha)
        {
            const float outer = 8f, inner = 2.6f;
            painter.BeginPath();
            painter.MoveTo(p + new Vector2(0f, -outer));
            painter.LineTo(p + new Vector2(inner, -inner));
            painter.LineTo(p + new Vector2(outer, 0f));
            painter.LineTo(p + new Vector2(inner, inner));
            painter.LineTo(p + new Vector2(0f, outer));
            painter.LineTo(p + new Vector2(-inner, inner));
            painter.LineTo(p + new Vector2(-outer, 0f));
            painter.LineTo(p + new Vector2(-inner, -inner));
            painter.ClosePath();
            painter.fillColor = new Color(color.r, color.g, color.b, alpha);
            painter.Fill();
            painter.strokeColor = new Color(1f, 1f, 1f, alpha);
            painter.lineWidth = 1.2f;
            painter.Stroke();
        }

        /// <summary>Tam giác đỏ trên mép chỉ hướng bắc (không dùng chữ "B" để khỏi lẫn cờ B).</summary>
        private void DrawNorth(Painter2D painter, float width, float height)
        {
            Vector2 dir = MinimapMath.Rotate(new Vector2(0f, -1f), _rotation);
            Vector2 p = new Vector2(width * 0.5f, height * 0.5f) + dir * (width + height);
            MinimapMath.ClampToFrame(ref p, width, height, 8f);
            var side = new Vector2(-dir.y, dir.x);
            painter.BeginPath();
            painter.MoveTo(p + dir * 7f);
            painter.LineTo(p - dir * 5f + side * 5.5f);
            painter.LineTo(p - dir * 5f - side * 5.5f);
            painter.ClosePath();
            painter.fillColor = new Color32(255, 84, 64, 255);
            painter.Fill();
            painter.strokeColor = Color.white;
            painter.lineWidth = 1.2f;
            painter.Stroke();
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
