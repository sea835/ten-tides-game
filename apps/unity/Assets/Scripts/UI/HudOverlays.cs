using UnityEngine;
using UnityEngine.UIElements;

namespace TenTides.UI
{
    /// <summary>
    /// Các lớp phủ dựng bằng mã trong cây HUD: ống ngắm, áp chế, quầng đỏ + mũi tên hướng bị bắn, đầu lâu hạ gục, cửa hàng.
    /// HudView tạo một bản khi gắn UXML và gọi <see cref="Update"/> mỗi khung. Lớp phủ nằm DƯỚI các khối HUD cũ (để ống ngắm
    /// không che bản đồ nhỏ, đạn…), riêng cửa hàng nằm trên cùng.
    /// </summary>
    public sealed class HudOverlays
    {
        public ScopeElement Scope { get; private set; }
        public VignetteElement Suppression { get; private set; }
        public VignetteElement HurtFlash { get; private set; }
        public HurtArrowsElement HurtArrows { get; private set; }
        public SkullRowElement Skulls { get; private set; }
        public BuyMenuElement Buy { get; private set; }

        private readonly ScopeParallax _parallax = new ScopeParallax();

        /// <summary>Thêm các lớp phủ vào <paramref name="hudRoot"/> (gọi một lần; gọi lại thì dựng lại).</summary>
        public void Attach(VisualElement hudRoot)
        {
            Detach();
            Scope = new ScopeElement();
            HurtFlash = new VignetteElement(
                new VignetteElement.Stop { T = 0.20f, Color = new Color(1f, 0.157f, 0.118f, 0.05f) },
                new VignetteElement.Stop { T = 1.00f, Color = new Color(0.745f, 0.059f, 0.078f, 0.50f) });
            HurtFlash.name = "hurt-flash";
            Suppression = new VignetteElement(
                new VignetteElement.Stop { T = 0.38f, Color = new Color(0.031f, 0.031f, 0.039f, 0f) },
                new VignetteElement.Stop { T = 0.78f, Color = new Color(0.031f, 0.031f, 0.039f, 0.55f) },
                new VignetteElement.Stop { T = 1.00f, Color = new Color(0f, 0f, 0f, 0.85f) });
            Suppression.name = "suppression";
            HurtArrows = new HurtArrowsElement();
            Skulls = new SkullRowElement();
            Buy = new BuyMenuElement();

            // Chèn từ dưới lên đầu danh sách con: ống ngắm ở dưới cùng.
            hudRoot.Insert(0, Skulls);
            hudRoot.Insert(0, HurtArrows);
            hudRoot.Insert(0, HurtFlash);
            hudRoot.Insert(0, Suppression);
            hudRoot.Insert(0, Scope);
            hudRoot.Add(Buy);
        }

        public void Detach()
        {
            Scope?.RemoveFromHierarchy();
            Suppression?.RemoveFromHierarchy();
            HurtFlash?.RemoveFromHierarchy();
            HurtArrows?.RemoveFromHierarchy();
            Skulls?.RemoveFromHierarchy();
            Buy?.RemoveFromHierarchy();
            Scope = null;
            Suppression = null;
            HurtFlash = null;
            HurtArrows = null;
            Skulls = null;
            Buy = null;
        }

        /// <summary>Cập nhật một khung. <paramref name="dt"/> chỉ dùng cho thị sai của ống (thời gian của model do TickTimers lo).</summary>
        public void Update(HudModel m, float dt, float viewportW, float viewportH)
        {
            if (Scope == null || m == null)
            {
                return;
            }

            SuppressionBus.Drain(m.Suppression);

            bool alive = m.IsAlive && !m.InVehicle;
            UpdateScope(m, dt, viewportW, viewportH, alive);
            Suppression.SetOpacity(alive && m.Suppression.Visible ? m.Suppression.Opacity : 0f);
            HurtFlash.SetOpacity(m.IsAlive ? m.Hurts.FlashOpacity : 0f);
            HurtArrows.SetState(m.IsAlive ? m.Hurts.Marks : System.Array.Empty<HurtMark>(), m.CompassYawRad);
            Skulls.SetState(m.Skulls);
        }

        private void UpdateScope(HudModel m, float dt, float viewportW, float viewportH, bool alive)
        {
            ScopeState s = m.Scope;
            if (!(alive && s.Active))
            {
                _parallax.Reset();
                s.Ticks.Clear();
                Scope.Apply(s, false, Vector2.zero, viewportW, viewportH);
                return;
            }

            float h = viewportH > 1f ? viewportH : 1080f;
            float w = viewportW > 1f ? viewportW : 1920f;
            ScopeMath.ComputeTicks(s.Zoom, s.BulletVelocity, s.ZeroMeters, s.MaxRangeMeters, s.CameraFovDeg, m.FovDeg, h, s.Ticks);
            Vector2 off = _parallax.Step(s.LookYawDeg, s.LookPitchDeg, s.SpeedMps, s.CameraFovDeg, h, dt);
            Scope.Apply(s, true, off, w, h);
        }
    }
}
