using System.Collections.Generic;
using System.Runtime.CompilerServices;
using TenTides.Settings;
using TenTides.UI;
using UnityEngine;
using UnityEngine.UIElements;

namespace TenTides.UI.Settings
{
    /// <summary>
    /// Áp dụng cài đặt trợ năng lên các UIDocument HUD:
    /// - Thêm/gỡ lớp USS "colorblind" (Deuteranopia / Protanopia) hoặc "colorblind-tritan" (Tritanopia) ở gốc HUD để đổi màu phe Xanh/Đỏ,
    ///   và gắn stylesheet biến màu <c>--tt-*</c> của chế độ đó (<see cref="ColorblindStyles"/>).
    /// - Điều chỉnh cỡ chữ HUD (TextElement) theo GameSettings.GetEffectiveHudFontScale.
    /// </summary>
    public static class HudAccessibilityApplier
    {
        public const string ColorblindClass = "colorblind";
        /// <summary>Lớp riêng cho Tritanopia (bảng màu Ngọc lam / Đỏ thay vì Xanh da trời / Cam).</summary>
        public const string ColorblindTritanClass = "colorblind-tritan";

        private sealed class BaseFontInfo
        {
            public float BaseSize;
            public bool HadInlineSize;
            public StyleLength OriginalStyle;
        }

        private sealed class ScaleWatcherState
        {
            public float Scale = 1f;
        }

        private static readonly ConditionalWeakTable<TextElement, BaseFontInfo> BaseFonts = new ConditionalWeakTable<TextElement, BaseFontInfo>();
        private static readonly ConditionalWeakTable<VisualElement, ScaleWatcherState> RootWatchers = new ConditionalWeakTable<VisualElement, ScaleWatcherState>();

        public static void ApplyToRoot(
            VisualElement root,
            in GameSettingsData data,
            StyleSheet accessibilitySheet = null,
            bool scaleFonts = true)
        {
            if (root == null)
            {
                return;
            }

            if (accessibilitySheet != null && !root.styleSheets.Contains(accessibilitySheet))
            {
                root.styleSheets.Add(accessibilitySheet);
            }

            ColorblindMode mode = AccessSettingsBridge.ModeOf(in data);
            ApplyColorblind(root, mode);

            if (scaleFonts)
            {
                float scale = GameSettings.GetEffectiveHudFontScale(in data);
                ApplyFontScale(root, scale);
            }
        }

        /// <summary>Bật / tắt lớp "colorblind" (kiểu đỏ–lục) ở gốc và các gốc con HUD; giữ cho mã cũ.</summary>
        public static void ApplyColorblindClass(VisualElement root, bool enabled)
        {
            ApplyClass(root, ColorblindClass, enabled);
        }

        /// <summary>
        /// Áp chế độ mù màu: lớp USS cũ (colorblind / colorblind-tritan) ở gốc và gốc con, cùng stylesheet biến màu của chế độ ở gốc.
        /// Chế độ Tắt gỡ tất cả. Gọi lặp với cùng chế độ không đổi gì.
        /// </summary>
        public static void ApplyColorblind(VisualElement root, ColorblindMode mode)
        {
            if (root == null)
            {
                return;
            }

            ApplyClass(root, ColorblindClass, mode == ColorblindMode.Deuteranopia || mode == ColorblindMode.Protanopia);
            ApplyClass(root, ColorblindTritanClass, mode == ColorblindMode.Tritanopia);
            ColorblindStyles.Apply(root, mode);
        }

        private static void ApplyClass(VisualElement root, string className, bool enabled)
        {
            if (root == null)
            {
                return;
            }

            root.EnableInClassList(className, enabled);

            VisualElement hudRoot = root.Q<VisualElement>("hud-root");
            if (hudRoot != null && hudRoot != root)
            {
                hudRoot.EnableInClassList(className, enabled);
            }

            VisualElement matchRoot = root.Q<VisualElement>("match-root");
            if (matchRoot != null && matchRoot != root)
            {
                matchRoot.EnableInClassList(className, enabled);
            }

            VisualElement lobbyRoot = root.Q<VisualElement>("lobby-root");
            if (lobbyRoot != null && lobbyRoot != root)
            {
                lobbyRoot.EnableInClassList(className, enabled);
            }
        }

        public static void ApplyFontScale(VisualElement root, float scale)
        {
            if (root == null)
            {
                return;
            }

            float clamped = Mathf.Clamp(scale, GameSettings.MinHudFontScale, GameSettings.MaxHudFontScale);
            bool isDefault = Mathf.Approximately(clamped, 1f);

            if (!RootWatchers.TryGetValue(root, out ScaleWatcherState state))
            {
                state = new ScaleWatcherState();
                RootWatchers.Add(root, state);
            }
            state.Scale = clamped;

            ApplyFontScaleRecursive(root, clamped, isDefault);
        }

        private static void ApplyFontScaleRecursive(VisualElement el, float scale, bool isDefault)
        {
            if (el == null)
            {
                return;
            }

            if (string.Equals(el.name, "settings-overlay", System.StringComparison.Ordinal))
            {
                return;
            }

            if (el is TextElement textEl)
            {
                ApplyFontScaleToTextElement(textEl, scale, isDefault);
            }

            int count = el.childCount;
            for (int i = 0; i < count; i++)
            {
                ApplyFontScaleRecursive(el[i], scale, isDefault);
            }
        }

        private static void ApplyFontScaleToTextElement(TextElement textEl, float scale, bool isDefault)
        {
            if (!BaseFonts.TryGetValue(textEl, out BaseFontInfo info))
            {
                float resolved = textEl.resolvedStyle.fontSize;
                if (resolved <= 0.1f)
                {
                    if (textEl.style.fontSize.keyword == StyleKeyword.Null && !isDefault)
                    {
                        textEl.RegisterCallback<GeometryChangedEvent>(OnTextElementGeometryChanged);
                    }
                    return;
                }

                info = new BaseFontInfo
                {
                    BaseSize = resolved,
                    HadInlineSize = textEl.style.fontSize.keyword != StyleKeyword.Null,
                    OriginalStyle = textEl.style.fontSize,
                };
                BaseFonts.Add(textEl, info);
            }

            if (isDefault)
            {
                textEl.style.fontSize = info.HadInlineSize ? info.OriginalStyle : new StyleLength(StyleKeyword.Null);
            }
            else
            {
                textEl.style.fontSize = Mathf.Max(8f, info.BaseSize * scale);
            }
        }

        private static void OnTextElementGeometryChanged(GeometryChangedEvent evt)
        {
            if (!(evt.target is TextElement textEl))
            {
                return;
            }

            textEl.UnregisterCallback<GeometryChangedEvent>(OnTextElementGeometryChanged);
            if (textEl.resolvedStyle.fontSize <= 0.1f)
            {
                return;
            }

            VisualElement root = textEl;
            while (root.parent != null)
            {
                root = root.parent;
            }

            float scale = 1f;
            foreach (VisualElement candidate in WalkParents(textEl))
            {
                if (RootWatchers.TryGetValue(candidate, out ScaleWatcherState s))
                {
                    scale = s.Scale;
                    break;
                }
            }

            ApplyFontScaleToTextElement(textEl, scale, Mathf.Approximately(scale, 1f));
        }

        private static IEnumerable<VisualElement> WalkParents(VisualElement el)
        {
            VisualElement cur = el;
            while (cur != null)
            {
                yield return cur;
                cur = cur.parent;
            }
        }
    }
}
