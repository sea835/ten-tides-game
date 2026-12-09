// Vẽ hình vector kiểu SVG bằng Painter2D (UI Toolkit): đường dẫn "M L H V C Q T Z" (toạ độ tuyệt đối như các hình huy hiệu
// và cầu vai của bản web), đa giác, hình tròn. Một "khung" (ArtFrame) đổi từ toạ độ viewBox sang điểm ảnh của phần tử.
// TS: apps/client/src/progress/Emblem.tsx dòng 7–66 (shape), RankBadge.tsx dòng 29–71 (đường dẫn SVG).
using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UIElements;

namespace TenTides.Account.Meta
{
    /// <summary>Phép đổi toạ độ viewBox (rộng × cao đơn vị) vào hình chữ nhật con của phần tử, giữ tỉ lệ và căn giữa.</summary>
    public readonly struct ArtFrame
    {
        public readonly float Scale;
        public readonly Vector2 Origin;

        public ArtFrame(Rect content, float viewW, float viewH)
        {
            Scale = Mathf.Max(0.0001f, Mathf.Min(content.width / viewW, content.height / viewH));
            Origin = new Vector2(content.x + (content.width - viewW * Scale) * 0.5f, content.y + (content.height - viewH * Scale) * 0.5f);
        }

        public Vector2 P(float x, float y) => new Vector2(Origin.x + x * Scale, Origin.y + y * Scale);
        public Vector2 P(Vector2 v) => P(v.x, v.y);
        public float L(float len) => len * Scale;
    }

    /// <summary>Đường dẫn SVG đã tách sẵn (lệnh + số).</summary>
    public sealed class SvgPath
    {
        private struct Seg
        {
            public char Cmd;
            public float[] Args;
        }

        private static readonly Dictionary<string, SvgPath> Cache = new Dictionary<string, SvgPath>();
        private readonly List<Seg> _segs = new List<Seg>();

        public static SvgPath Get(string d)
        {
            if (Cache.TryGetValue(d, out SvgPath p)) return p;
            p = Parse(d);
            Cache[d] = p;
            return p;
        }

        private static int ArgCount(char cmd)
        {
            switch (char.ToUpperInvariant(cmd))
            {
                case 'M':
                case 'L':
                case 'T': return 2;
                case 'H':
                case 'V': return 1;
                case 'Q':
                case 'S': return 4;
                case 'C': return 6;
                default: return 0;
            }
        }

        /// <summary>Tách chuỗi "M32 19 V52 ..."; số liền sau lệnh lặp lại lệnh đó (M thành L), thiếu số thì dừng.</summary>
        public static SvgPath Parse(string d)
        {
            var path = new SvgPath();
            int i = 0;
            char cmd = ' ';
            var nums = new List<float>();
            while (i < d.Length)
            {
                char c = d[i];
                if (char.IsWhiteSpace(c) || c == ',') { i++; continue; }
                if (char.IsLetter(c))
                {
                    cmd = c;
                    i++;
                    if (char.ToUpperInvariant(cmd) == 'Z') path._segs.Add(new Seg { Cmd = 'Z', Args = Array.Empty<float>() });
                    continue;
                }

                int start = i;
                if (d[i] == '-' || d[i] == '+') i++;
                while (i < d.Length && (char.IsDigit(d[i]) || d[i] == '.')) i++;
                if (i == start) { i++; continue; }
                nums.Add(float.Parse(d.Substring(start, i - start), CultureInfo.InvariantCulture));
                int need = ArgCount(cmd);
                if (need > 0 && nums.Count == need)
                {
                    path._segs.Add(new Seg { Cmd = cmd, Args = nums.ToArray() });
                    nums.Clear();
                    if (cmd == 'M') cmd = 'L';
                    else if (cmd == 'm') cmd = 'l';
                }
            }

            return path;
        }

        /// <summary>Số lệnh (kể cả Z).</summary>
        public int Count => _segs.Count;

        private static void Cubic(Painter2D p, ArtFrame f, Vector2 p0, Vector2 q, Vector2 p1)
        {
            p.BezierCurveTo(f.P(p0 + (q - p0) * (2f / 3f)), f.P(p1 + (q - p1) * (2f / 3f)), f.P(p1));
        }

        /// <summary>Vạch đường vào painter (chưa BeginPath, chưa Fill/Stroke). Chỉ hỗ trợ toạ độ tuyệt đối (chữ hoa).</summary>
        public void Trace(Painter2D p, ArtFrame f)
        {
            Vector2 cur = Vector2.zero;
            Vector2 start = Vector2.zero;
            Vector2 lastCtrl = Vector2.zero;
            bool lastWasQuad = false;
            foreach (Seg s in _segs)
            {
                bool quad = false;
                switch (s.Cmd)
                {
                    case 'M':
                        cur = new Vector2(s.Args[0], s.Args[1]);
                        start = cur;
                        p.MoveTo(f.P(cur));
                        break;
                    case 'L':
                        cur = new Vector2(s.Args[0], s.Args[1]);
                        p.LineTo(f.P(cur));
                        break;
                    case 'H':
                        cur = new Vector2(s.Args[0], cur.y);
                        p.LineTo(f.P(cur));
                        break;
                    case 'V':
                        cur = new Vector2(cur.x, s.Args[0]);
                        p.LineTo(f.P(cur));
                        break;
                    case 'C':
                        p.BezierCurveTo(f.P(s.Args[0], s.Args[1]), f.P(s.Args[2], s.Args[3]), f.P(s.Args[4], s.Args[5]));
                        cur = new Vector2(s.Args[4], s.Args[5]);
                        break;
                    case 'Q':
                    {
                        // Painter2D.QuadraticCurveTo để lại vệt từ gốc toạ độ khi tô đường bắt đầu bằng Q: đổi sang bậc ba (chính xác).
                        lastCtrl = new Vector2(s.Args[0], s.Args[1]);
                        Vector2 end = new Vector2(s.Args[2], s.Args[3]);
                        Cubic(p, f, cur, lastCtrl, end);
                        cur = end;
                        quad = true;
                        break;
                    }
                    case 'T':
                    {
                        // Điểm điều khiển là phản chiếu của điểm trước qua điểm hiện tại (nếu lệnh trước là Q/T), không thì chính điểm hiện tại.
                        Vector2 ctrl = lastWasQuad ? 2f * cur - lastCtrl : cur;
                        Vector2 end = new Vector2(s.Args[0], s.Args[1]);
                        Cubic(p, f, cur, ctrl, end);
                        lastCtrl = ctrl;
                        cur = end;
                        quad = true;
                        break;
                    }
                    case 'Z':
                        p.ClosePath();
                        cur = start;
                        break;
                }

                lastWasQuad = quad;
            }
        }
    }

    /// <summary>Hàm vẽ ngắn cho các phần tử vector.</summary>
    public static class VectorArt
    {
        public static void FillPath(Painter2D p, ArtFrame f, string d, Color color)
        {
            p.fillColor = color;
            p.BeginPath();
            SvgPath.Get(d).Trace(p, f);
            p.Fill(FillRule.NonZero);
        }

        public static void StrokePath(Painter2D p, ArtFrame f, string d, Color color, float width)
        {
            p.strokeColor = color;
            p.lineWidth = Mathf.Max(0.5f, f.L(width));
            p.lineCap = LineCap.Round;
            p.lineJoin = LineJoin.Round;
            p.BeginPath();
            SvgPath.Get(d).Trace(p, f);
            p.Stroke();
        }

        public static void FillCircle(Painter2D p, ArtFrame f, float cx, float cy, float r, Color color)
        {
            p.fillColor = color;
            p.BeginPath();
            p.Arc(f.P(cx, cy), f.L(r), Angle.Degrees(0), Angle.Degrees(360));
            p.Fill();
        }

        public static void StrokeCircle(Painter2D p, ArtFrame f, float cx, float cy, float r, Color color, float width)
        {
            p.strokeColor = color;
            p.lineWidth = Mathf.Max(0.5f, f.L(width));
            p.BeginPath();
            p.Arc(f.P(cx, cy), f.L(r), Angle.Degrees(0), Angle.Degrees(360));
            p.Stroke();
        }

        public static void FillPolygon(Painter2D p, ArtFrame f, IList<Vector2> pts, Color color)
        {
            if (pts == null || pts.Count < 3) return;
            p.fillColor = color;
            p.BeginPath();
            p.MoveTo(f.P(pts[0]));
            for (int i = 1; i < pts.Count; i++) p.LineTo(f.P(pts[i]));
            p.ClosePath();
            p.Fill();
        }

        public static void StrokePolygon(Painter2D p, ArtFrame f, IList<Vector2> pts, Color color, float width)
        {
            if (pts == null || pts.Count < 3) return;
            p.strokeColor = color;
            p.lineWidth = Mathf.Max(0.5f, f.L(width));
            p.lineJoin = LineJoin.Round;
            p.BeginPath();
            p.MoveTo(f.P(pts[0]));
            for (int i = 1; i < pts.Count; i++) p.LineTo(f.P(pts[i]));
            p.ClosePath();
            p.Stroke();
        }

        public static void FillEllipse(Painter2D p, ArtFrame f, float cx, float cy, float rx, float ry, Color color)
        {
            p.fillColor = color;
            p.BeginPath();
            const int steps = 28;
            for (int i = 0; i <= steps; i++)
            {
                float a = i * Mathf.PI * 2f / steps;
                Vector2 v = f.P(cx + Mathf.Cos(a) * rx, cy + Mathf.Sin(a) * ry);
                if (i == 0) p.MoveTo(v);
                else p.LineTo(v);
            }

            p.ClosePath();
            p.Fill();
        }

        public static void FillRect(Painter2D p, ArtFrame f, float x, float y, float w, float h, Color color)
        {
            p.fillColor = color;
            p.BeginPath();
            p.MoveTo(f.P(x, y));
            p.LineTo(f.P(x + w, y));
            p.LineTo(f.P(x + w, y + h));
            p.LineTo(f.P(x, y + h));
            p.ClosePath();
            p.Fill();
        }

        /// <summary>Ngôi sao năm cánh (đỉnh hướng lên), cánh trong bằng 0,45 cánh ngoài.</summary>
        public static List<Vector2> StarPoints(float cx, float cy, float r)
        {
            var pts = new List<Vector2>(10);
            for (int i = 0; i < 10; i++)
            {
                float a = -Mathf.PI / 2f + i * Mathf.PI / 5f;
                float rr = i % 2 == 1 ? r * 0.45f : r;
                pts.Add(new Vector2(cx + Mathf.Cos(a) * rr, cy + Mathf.Sin(a) * rr));
            }

            return pts;
        }
    }
}
