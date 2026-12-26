using System;
using System.Collections.Generic;
using TenTides.Core.MapGen;
using TenTides.Net.Schema;
using UnityEngine;
using UnityEngine.UIElements;

namespace TenTides.CommsView
{
    /// <summary>
    /// Phần tử vẽ bản đồ chỉ huy chế độ war bằng Painter2D: nền đất/biển, lưới 50 m, khu công trình, cứ điểm, đồng đội,
    /// lính đã chọn, vùng đã giao lệnh, khung chọn, vùng đang kéo, mũi tên của mình. Nhận chuột và đổi sang
    /// <see cref="WarCommandModel"/> (chuột trái = chọn, phải = giao lệnh, Shift = nấp giữ / chọn thêm).
    /// TS: apps/client/src/game/battle/WarCommand.tsx (overlay), BattleHud.tsx dòng 392–520 (bản đồ lớn).
    /// </summary>
    public sealed class WarCommandMapElement : VisualElement
    {
        private static readonly Color GridColor = new Color(1f, 1f, 1f, 0.07f);
        private static readonly Color SiteColor = new Color(1f, 1f, 1f, 0.16f);
        private static readonly Color BlueColor = new Color(0.184f, 0.420f, 1f, 1f);
        private static readonly Color RedColor = new Color(0.878f, 0.200f, 0.169f, 1f);
        private static readonly Color NeutralColor = new Color(0.784f, 0.784f, 0.745f, 1f);
        private static readonly Color MateColor = new Color(0.239f, 0.545f, 1f, 1f);
        private static readonly Color SelectedColor = new Color(1f, 0.824f, 0.227f, 1f);
        private static readonly Color AttackColor = new Color(1f, 0.38f, 0.28f, 1f);
        private static readonly Color HoldColor = new Color(0.36f, 0.72f, 1f, 1f);
        private static readonly Color BoxColor = new Color(1f, 1f, 1f, 0.9f);
        private static readonly Color MeColor = new Color(1f, 0.824f, 0.227f, 1f);

        private const int MaxFlagLabels = 10;
        private const int MaxOrderLabels = 24;

        private readonly List<Label> _flagLabels = new List<Label>(MaxFlagLabels);
        private readonly List<Label> _orderLabels = new List<Label>(MaxOrderLabels);
        private WarCommandModel _model;
        private Texture2D _backdrop;
        private Site[] _sites = Array.Empty<Site>();
        private double _half = 336.0;
        private int _lastVersion = -1;
        private int _pointerId = -1;

        /// <summary>Hướng nhìn của mình theo kiểu web (look.yaw, rad); mũi tên vẽ xoay −yaw.</summary>
        public float MyYawRad;

        public WarCommandMapElement()
        {
            name = "wc-map";
            pickingMode = PickingMode.Position;
            focusable = false;
            style.position = Position.Relative;
            style.overflow = Overflow.Hidden;
            style.backgroundColor = new Color(0.055f, 0.125f, 0.19f, 1f);

            for (int i = 0; i < MaxFlagLabels; i++) _flagLabels.Add(MakeLabel("wc-flag-letter"));
            for (int i = 0; i < MaxOrderLabels; i++) _orderLabels.Add(MakeLabel("wc-order-count"));

            generateVisualContent += OnGenerateVisualContent;
            RegisterCallback<PointerDownEvent>(OnPointerDown);
            RegisterCallback<PointerMoveEvent>(OnPointerMove);
            RegisterCallback<PointerUpEvent>(OnPointerUp);
            RegisterCallback<PointerCaptureOutEvent>(OnCaptureOut);
            RegisterCallback<GeometryChangedEvent>(_ => MarkDirtyRepaint());
        }

        /// <summary>Phép đổi toạ độ ứng với kích thước hiện tại của phần tử (vuông, cạnh = min(rộng, cao)).</summary>
        public WarMapTransform MapTransform => new WarMapTransform(_half, Mathf.Min(contentRect.width, contentRect.height));

        public void Bind(WarCommandModel model, double half, Site[] sites, Texture2D backdrop)
        {
            _model = model;
            _half = half > 0.0 ? half : 336.0;
            _sites = sites ?? Array.Empty<Site>();
            if (_backdrop != null && !ReferenceEquals(_backdrop, backdrop)) DestroyTexture(_backdrop);
            _backdrop = backdrop;
            style.backgroundImage = backdrop != null ? new StyleBackground(Background.FromTexture2D(backdrop)) : new StyleBackground(StyleKeyword.None);
            if (model != null)
            {
                model.Half = _half;
                model.MetersPerPixel = MapTransform.MetersPerPixel;
            }
            _lastVersion = -1;
            MarkDirtyRepaint();
        }

        /// <summary>Gọi mỗi khung (hoặc vài lần mỗi giây): vẽ lại nếu dữ liệu đổi, hoặc cưỡng bức khi lính di chuyển.</summary>
        public void Refresh(bool force)
        {
            if (_model == null) return;
            float side = Mathf.Min(contentRect.width, contentRect.height);
            if (side > 1f) _model.MetersPerPixel = MapTransform.MetersPerPixel;
            if (!force && _model.Version == _lastVersion) return;
            _lastVersion = _model.Version;
            SyncLabels();
            MarkDirtyRepaint();
        }

        public void ReleaseTextures()
        {
            if (_backdrop != null)
            {
                DestroyTexture(_backdrop);
                _backdrop = null;
                style.backgroundImage = new StyleBackground(StyleKeyword.None);
            }
        }

        // ------------------------------------------------------------------------------------------- chuột

        private WarPoint ToWorld(Vector2 local) => MapTransform.ToWorld(local);

        private void OnPointerDown(PointerDownEvent evt)
        {
            if (_model == null || (evt.button != 0 && evt.button != 1)) return;
            if (_pointerId >= 0) return;
            _pointerId = evt.pointerId;
            this.CapturePointer(evt.pointerId);
            _model.MetersPerPixel = MapTransform.MetersPerPixel;
            _model.PointerDown(evt.button, ToWorld(evt.localPosition), evt.shiftKey);
            evt.StopPropagation();
            Refresh(true);
        }

        private void OnPointerMove(PointerMoveEvent evt)
        {
            if (_model == null || evt.pointerId != _pointerId) return;
            _model.PointerMove(ToWorld(evt.localPosition));
            Refresh(true);
        }

        private void OnPointerUp(PointerUpEvent evt)
        {
            if (_model == null || evt.pointerId != _pointerId) return;
            if (evt.button != 0 && evt.button != 1) return;
            _model.MetersPerPixel = MapTransform.MetersPerPixel;
            _model.PointerUp(evt.button, ToWorld(evt.localPosition), evt.shiftKey);
            if (this.HasPointerCapture(evt.pointerId)) this.ReleasePointer(evt.pointerId);
            _pointerId = -1;
            evt.StopPropagation();
            Refresh(true);
        }

        private void OnCaptureOut(PointerCaptureOutEvent evt)
        {
            _pointerId = -1;
        }

        // ------------------------------------------------------------------------------------------- nhãn

        private Label MakeLabel(string cls)
        {
            var l = new Label();
            l.AddToClassList(cls);
            l.pickingMode = PickingMode.Ignore;
            l.style.position = Position.Absolute;
            l.style.display = DisplayStyle.None;
            Add(l);
            return l;
        }

        private void SyncLabels()
        {
            IslandState s = _model != null ? _model.State : null;
            WarMapTransform t = MapTransform;
            int fi = 0;
            if (s != null && s.flags != null)
            {
                foreach (KeyValuePair<string, FlagState> kv in s.flags)
                {
                    if (fi >= _flagLabels.Count || kv.Value == null) break;
                    Vector2 p = t.ToMap(kv.Value.x, kv.Value.z);
                    PlaceLabel(_flagLabels[fi++], kv.Key, p, 20f, 18f);
                }
            }
            for (; fi < _flagLabels.Count; fi++) HideLabel(_flagLabels[fi]);

            int oi = 0;
            if (_model != null)
            {
                for (int i = 0; i < _model.Orders.Count && oi < _orderLabels.Count; i++)
                {
                    WarOrder o = _model.Orders[i];
                    int alive = _model.AliveIn(o);
                    if (alive == 0) continue;
                    Vector2 p = t.ToMap(o.X, o.Z);
                    PlaceLabel(_orderLabels[oi++], (o.Kind == "hold" ? "⛨ " : "⚔ ") + alive, p, 60f, 18f);
                }
            }
            for (; oi < _orderLabels.Count; oi++) HideLabel(_orderLabels[oi]);
        }

        private static void PlaceLabel(Label l, string text, Vector2 center, float w, float h)
        {
            if (l.text != text) l.text = text;
            l.style.display = DisplayStyle.Flex;
            l.style.width = w;
            l.style.height = h;
            l.style.left = center.x - w * 0.5f;
            l.style.top = center.y - h * 0.5f;
        }

        private static void HideLabel(Label l)
        {
            if (l.style.display != DisplayStyle.None) l.style.display = DisplayStyle.None;
        }

        // ------------------------------------------------------------------------------------------- vẽ

        private void OnGenerateVisualContent(MeshGenerationContext mgc)
        {
            if (_model == null) return;
            WarMapTransform t = MapTransform;
            if (t.Size <= 2f) return;
            Painter2D p = mgc.painter2D;

            DrawGrid(p, t);
            DrawSites(p, t);

            IslandState s = _model.State;
            if (s != null && s.flags != null)
            {
                foreach (KeyValuePair<string, FlagState> kv in s.flags)
                {
                    FlagState f = kv.Value;
                    if (f == null) continue;
                    Color c = TeamColor(f.owner);
                    Vector2 m = t.ToMap(f.x, f.z);
                    float r = Mathf.Max(6f, t.ToPixels(f.r));
                    if (!f.open)
                    {
                        Circle(p, m, r, new Color(c.r, c.g, c.b, 0.08f), new Color(c.r, c.g, c.b, 0.5f), 1f);
                        TenTides.UI.MinimapElement.DrawLock(p, m.x + r * 0.75f, m.y + r * 0.45f, 4.5f);
                        continue;
                    }
                    Circle(p, m, r, new Color(c.r, c.g, c.b, 0.3f), c, 3f);
                    Circle(p, m, r + 3f, new Color(0f, 0f, 0f, 0f), new Color(1f, 1f, 1f, 0.85f), 1.5f);
                }
            }

            // Vùng đã giao lệnh (nét liền, đỏ = đánh chiếm, xanh = nấp giữ).
            for (int i = 0; i < _model.Orders.Count; i++)
            {
                WarOrder o = _model.Orders[i];
                if (_model.AliveIn(o) == 0) continue;
                Color c = o.Kind == "hold" ? HoldColor : AttackColor;
                Circle(p, t.ToMap(o.X, o.Z), t.ToPixels(o.R), new Color(c.r, c.g, c.b, 0.14f), c, 2f);
            }

            // Đồng đội là lính máy: chấm xanh; lính đã chọn có vòng vàng.
            foreach (KeyValuePair<string, PlayerState> kv in _model.Mine())
            {
                Vector2 m = t.ToMap(kv.Value.x, kv.Value.z);
                Circle(p, m, 4.5f, MateColor, new Color(1f, 1f, 1f, 0.9f), 1f);
            }
            foreach (string id in _model.Selected)
            {
                if (s == null || !s.players.TryGetValue(id, out PlayerState sp) || sp == null || !sp.alive) continue;
                Circle(p, t.ToMap(sp.x, sp.z), 8f, new Color(0, 0, 0, 0), SelectedColor, 2f);
            }

            // Mình: mũi tên xoay theo hướng nhìn (đầu nhọn hướng −z khi yaw = 0).
            if (s != null && s.players.TryGetValue(_model.MyId, out PlayerState me) && me != null && me.alive)
            {
                DrawArrow(p, t.ToMap(me.x, me.z), -MyYawRad);
            }

            if (_model.HasBox)
            {
                Vector2 a = t.ToMap(_model.BoxA.X, _model.BoxA.Z);
                Vector2 b = t.ToMap(_model.BoxB.X, _model.BoxB.Z);
                p.BeginPath();
                p.MoveTo(new Vector2(a.x, a.y));
                p.LineTo(new Vector2(b.x, a.y));
                p.LineTo(new Vector2(b.x, b.y));
                p.LineTo(new Vector2(a.x, b.y));
                p.ClosePath();
                p.fillColor = new Color(1f, 1f, 1f, 0.08f);
                p.Fill();
                p.strokeColor = BoxColor;
                p.lineWidth = 1.5f;
                p.Stroke();
            }

            if (_model.HasRing)
            {
                Color c = _model.RingHold ? HoldColor : AttackColor;
                Circle(p, t.ToMap(_model.RingA.X, _model.RingA.Z), t.ToPixels(_model.RingPreviewRadius), new Color(c.r, c.g, c.b, 0.22f), c, 2f);
            }
        }

        private static void Circle(Painter2D p, Vector2 center, float radius, Color fill, Color stroke, float width)
        {
            if (radius <= 0.5f) return;
            p.BeginPath();
            p.Arc(center, radius, 0f, 360f);
            p.ClosePath();
            if (fill.a > 0f)
            {
                p.fillColor = fill;
                p.Fill();
            }
            if (stroke.a > 0f)
            {
                p.strokeColor = stroke;
                p.lineWidth = width;
                p.Stroke();
            }
        }

        private void DrawGrid(Painter2D p, WarMapTransform t)
        {
            const double step = 50.0;
            if (step * t.PixelsPerMeter < 14.0) return;
            p.strokeColor = GridColor;
            p.lineWidth = 1f;
            p.BeginPath();
            for (double w = Math.Ceiling(-_half / step) * step; w <= _half; w += step)
            {
                float x = t.ToMap(w, 0).x;
                float y = t.ToMap(0, w).y;
                p.MoveTo(new Vector2(x, 0f));
                p.LineTo(new Vector2(x, t.Size));
                p.MoveTo(new Vector2(0f, y));
                p.LineTo(new Vector2(t.Size, y));
            }
            p.Stroke();
        }

        private void DrawSites(Painter2D p, WarMapTransform t)
        {
            p.strokeColor = SiteColor;
            p.lineWidth = 1f;
            for (int i = 0; i < _sites.Length; i++)
            {
                Site s = _sites[i];
                double a = -s.Rot;
                double c = Math.Cos(a), sn = Math.Sin(a);
                p.BeginPath();
                for (int k = 0; k < 4; k++)
                {
                    double u = (k == 0 || k == 3) ? -s.Rx : s.Rx;
                    double v = (k < 2) ? -s.Rz : s.Rz;
                    Vector2 m = t.ToMap(s.X + u * c - v * sn, s.Z + u * sn + v * c);
                    if (k == 0) p.MoveTo(m);
                    else p.LineTo(m);
                }
                p.ClosePath();
                p.Stroke();
            }
        }

        private static void DrawArrow(Painter2D p, Vector2 pos, float angleRad)
        {
            float cs = Mathf.Cos(angleRad), sn = Mathf.Sin(angleRad);
            Vector2 R(float x, float y) => new Vector2(pos.x + x * cs - y * sn, pos.y + x * sn + y * cs);
            p.BeginPath();
            p.MoveTo(R(0f, -10f));
            p.LineTo(R(7f, 7f));
            p.LineTo(R(0f, 3.5f));
            p.LineTo(R(-7f, 7f));
            p.ClosePath();
            p.fillColor = MeColor;
            p.Fill();
            p.strokeColor = Color.black;
            p.lineWidth = 1.5f;
            p.Stroke();
        }

        public static Color TeamColor(string team)
        {
            return team == "blue" ? BlueColor : team == "red" ? RedColor : NeutralColor;
        }

        private static void DestroyTexture(Texture2D tex)
        {
            if (tex == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(tex);
            else UnityEngine.Object.DestroyImmediate(tex);
        }
    }

    /// <summary>Dựng ảnh nền (biển, bờ, địa hình) cho bản đồ chỉ huy từ độ cao giải tích của bản đồ war.</summary>
    public static class WarCommandBackdrop
    {
        public const int Resolution = 128;

        /// <summary>Tô màu mỗi ô theo độ cao: biển sẫm, nước nông, đất sáng dần theo độ cao. Hàng đầu của ảnh là z = −half (phía trên màn hình).</summary>
        public static Color32[] BuildPixels(Func<double, double, double> heightAt, double half, int res)
        {
            var px = new Color32[res * res];
            for (int j = 0; j < res; j++)
            {
                // Texture2D có hàng 0 ở đáy; ảnh nền vẽ hàng 0 ở dưới cùng màn hình, tức z lớn nhất.
                double z = half - (j + 0.5) / res * (half * 2.0);
                for (int i = 0; i < res; i++)
                {
                    double x = -half + (i + 0.5) / res * (half * 2.0);
                    px[j * res + i] = Shade(heightAt != null ? heightAt(x, z) : 0.0);
                }
            }
            return px;
        }

        public static Color32 Shade(double h)
        {
            if (h <= -3.0) return new Color32(14, 32, 48, 255);
            if (h <= 0.0) return new Color32(22, 52, 72, 255);
            double k = Math.Min(1.0, h / 40.0);
            return new Color32((byte)(46 + 40 * k), (byte)(62 + 46 * k), (byte)(40 + 24 * k), 255);
        }

        public static Texture2D Build(Func<double, double, double> heightAt, double half)
        {
            var tex = new Texture2D(Resolution, Resolution, TextureFormat.RGBA32, false, false)
            {
                name = "WarCommandBackdrop",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave,
            };
            tex.SetPixels32(BuildPixels(heightAt, half, Resolution));
            tex.Apply(false, false);
            return tex;
        }
    }
}
