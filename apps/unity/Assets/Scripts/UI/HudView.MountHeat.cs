using TenTides.Core.Vehicles;
using TenTides.Localization;
using UnityEngine;
using UnityEngine.UIElements;

namespace TenTides.UI
{
    /// <summary>
    /// Thanh nhiệt nòng nhỏ cạnh tâm khi ngồi ghế đại liên gắn (xe, thuyền, súng cửa trực thăng, ụ súng). Số liệu qua
    /// <see cref="MountHudBus"/> (controller xe / trực thăng ghi mỗi khung; ngừng ghi thì thanh tự ẩn). Xanh → cam → đỏ; kẹt thì
    /// nhấp nháy đỏ kèm chữ QUÁ NHIỆT. Nếu server gửi nhiệt (MountHudBus.ServerHeat ≥ 0) thì vẽ số của server.
    /// </summary>
    public sealed partial class HudView
    {
        public const string MountOverheatKey = "hud.mount.overheat";
        private const float MountBarH = 56f;

        private VisualElement _mountRoot;
        private VisualElement _mountFill;
        private Label _mountLabel;
        private float _mountShownHeat = -1f;
        private bool _mountShownLocked;

        /// <summary>Hộp thanh nhiệt (null khi chưa gắn UXML).</summary>
        public VisualElement MountHeatRoot => _mountRoot;

        private void BuildMountHeat()
        {
            _mountRoot?.RemoveFromHierarchy();
            _mountRoot = new VisualElement { name = "mount-heat", pickingMode = PickingMode.Ignore };
            IStyle s = _mountRoot.style;
            s.position = Position.Absolute;
            s.display = DisplayStyle.None;
            s.width = 6f;
            s.height = MountBarH;
            s.backgroundColor = new Color(0f, 0f, 0f, 0.5f);
            s.borderTopLeftRadius = s.borderTopRightRadius = s.borderBottomLeftRadius = s.borderBottomRightRadius = 2f;
            s.overflow = Overflow.Visible;

            _mountFill = new VisualElement { name = "mount-heat-fill", pickingMode = PickingMode.Ignore };
            IStyle f = _mountFill.style;
            f.position = Position.Absolute;
            f.left = 0f;
            f.right = 0f;
            f.bottom = 0f;
            f.height = 0f;
            f.borderTopLeftRadius = f.borderTopRightRadius = f.borderBottomLeftRadius = f.borderBottomRightRadius = 2f;
            _mountRoot.Add(_mountFill);

            _mountLabel = new Label { pickingMode = PickingMode.Ignore };
            IStyle l = _mountLabel.style;
            l.position = Position.Absolute;
            l.left = 12f;
            l.top = MountBarH * 0.5f - 8f;
            l.fontSize = 12f;
            l.unityFontStyleAndWeight = FontStyle.Bold;
            l.color = new Color(1f, 0.3f, 0.2f, 1f);
            l.whiteSpace = WhiteSpace.NoWrap;
            l.textShadow = new TextShadow { offset = new Vector2(0f, 1f), blurRadius = 3f, color = new Color(0f, 0f, 0f, 0.9f) };
            l.display = DisplayStyle.None;
            _mountRoot.Add(_mountLabel);

            _mountShownHeat = -1f;
            _hudRoot.Add(_mountRoot);
        }

        /// <summary>Màu thanh theo nhiệt 0–1: xanh lá → vàng cam → đỏ.</summary>
        public static Color MountHeatColor(float heat)
        {
            heat = Mathf.Clamp01(heat);
            return heat < 0.6f
                ? Color.Lerp(new Color(0.45f, 0.85f, 0.4f), new Color(1f, 0.7f, 0.2f), heat / 0.6f)
                : Color.Lerp(new Color(1f, 0.7f, 0.2f), new Color(1f, 0.2f, 0.12f), (heat - 0.6f) / 0.4f);
        }

        private void UpdateMountHeat()
        {
            if (_mountRoot == null) return;
            bool live = MountHudBus.IsLive(Time.realtimeSinceStartupAsDouble);
            if (!live)
            {
                if (_mountRoot.style.display != DisplayStyle.None) _mountRoot.style.display = DisplayStyle.None;
                return;
            }

            if (_mountRoot.style.display != DisplayStyle.Flex) _mountRoot.style.display = DisplayStyle.Flex;
            // Cạnh tâm ngắm của súng (tâm nòng, không phải giữa màn hình); ngoài màn hình thì về giữa.
            float ax = MountHudBus.AimOn ? Mathf.Clamp(MountHudBus.AimX, 0.05f, 0.95f) : 0.5f;
            float ay = MountHudBus.AimOn ? Mathf.Clamp(MountHudBus.AimY, 0.1f, 0.9f) : 0.5f;
            _mountRoot.style.left = new StyleLength(new Length(ax * 100f, LengthUnit.Percent));
            _mountRoot.style.top = new StyleLength(new Length(ay * 100f, LengthUnit.Percent));
            _mountRoot.style.translate = new StyleTranslate(new Translate(38f, -MountBarH * 0.5f));

            float heat = Mathf.Clamp01(MountHudBus.EffectiveHeat);
            bool locked = MountHudBus.Locked;
            if (!Mathf.Approximately(heat, _mountShownHeat))
            {
                _mountShownHeat = heat;
                _mountFill.style.height = MountBarH * heat;
            }

            // Kẹt: nhấp nháy đỏ; không thì màu theo nhiệt.
            Color c = locked ? Color.Lerp(new Color(1f, 0.15f, 0.1f), new Color(1f, 0.55f, 0.4f), 0.5f + 0.5f * Mathf.Sin(Time.realtimeSinceStartup * 14f)) : MountHeatColor(heat);
            _mountFill.style.backgroundColor = c;
            if (locked != _mountShownLocked)
            {
                _mountShownLocked = locked;
                _mountLabel.style.display = locked ? DisplayStyle.Flex : DisplayStyle.None;
                if (locked) _mountLabel.text = Loc.TryGet(MountOverheatKey, out string t) ? t : "OVERHEAT";
            }
        }
    }
}
