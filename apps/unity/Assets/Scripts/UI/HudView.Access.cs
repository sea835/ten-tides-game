using TenTides.Localization;
using UnityEngine;
using UnityEngine.UIElements;

namespace TenTides.UI
{
    /// <summary>
    /// Phần HudView lo trợ năng (U4-ACCESS): phụ đề âm thanh ở góc dưới giữa, vòng chỉ hướng âm thanh quanh tâm,
    /// và gắn stylesheet bảng màu mù màu vào gốc HUD khi chế độ đổi. Dữ liệu ở <see cref="SoundCaptionBus"/> và
    /// <see cref="ColorblindPalette"/>; hai hàm hook <see cref="BuildAccess"/> / <see cref="UpdateAccess"/> được gọi từ HudView.cs.
    /// Web không có tính năng này (thêm riêng cho bản Unity).
    /// </summary>
    public sealed partial class HudView
    {
        private sealed class AccessRowRefs
        {
            public VisualElement Root;
            public CaptionArrowElement Arrow;
            public Label Text;
        }

        private VisualElement _accessRoot;
        private SoundDirectionElement _accessDir;
        private readonly AccessRowRefs[] _accessRows = new AccessRowRefs[SoundCaptions.MaxLines];
        private readonly float[] _accessSectors = new float[SoundDirection.SectorCount];
        private int _accessShownVersion = -1;
        private int _accessShownCount;
        private int _accessStyleVersion = -1;
        private int _accessColorVersion = -1;
        private string _accessLang;

        /// <summary>Hộp phụ đề (null khi chưa gắn UXML).</summary>
        public VisualElement AccessCaptionsRoot => _accessRoot;

        /// <summary>Vòng chỉ hướng âm thanh (null khi chưa gắn UXML).</summary>
        public SoundDirectionElement AccessDirection => _accessDir;

        /// <summary>Số dòng phụ đề đang hiện.</summary>
        public int AccessVisibleRows => _accessShownCount;

        /// <summary>Chữ của dòng phụ đề thứ index; rỗng nếu dòng ẩn.</summary>
        public string AccessRowText(int index) => index >= 0 && index < _accessShownCount ? _accessRows[index].Text.text : string.Empty;

        /// <summary>Cung hướng (0–7) đang vẽ ở mũi tên của dòng index; -1 nếu dòng ẩn.</summary>
        public int AccessRowSector(int index) => index >= 0 && index < _accessShownCount ? _accessRows[index].Arrow.Sector : -1;

        private void BuildAccess()
        {
            _accessRoot?.RemoveFromHierarchy();
            _accessDir?.RemoveFromHierarchy();

            _accessDir = new SoundDirectionElement();

            _accessRoot = new VisualElement { name = "access-captions", pickingMode = PickingMode.Ignore };
            IStyle s = _accessRoot.style;
            s.position = Position.Absolute;
            s.left = 0f;
            s.right = 0f;
            s.bottom = 150f;
            s.flexDirection = FlexDirection.Column;
            s.alignItems = Align.Center;
            s.display = DisplayStyle.None;
            for (int i = 0; i < _accessRows.Length; i++)
            {
                var row = new VisualElement { name = "access-row-" + i, pickingMode = PickingMode.Ignore };
                IStyle rs = row.style;
                rs.flexDirection = FlexDirection.Row;
                rs.alignItems = Align.Center;
                rs.marginTop = 3f;
                rs.paddingLeft = 8f;
                rs.paddingRight = 12f;
                rs.paddingTop = 3f;
                rs.paddingBottom = 3f;
                rs.backgroundColor = new Color(0f, 0f, 0f, 0.58f);
                rs.borderTopLeftRadius = 6f;
                rs.borderTopRightRadius = 6f;
                rs.borderBottomLeftRadius = 6f;
                rs.borderBottomRightRadius = 6f;
                rs.borderLeftWidth = 3f;
                rs.display = DisplayStyle.None;
                var arrow = new CaptionArrowElement();
                var text = new Label { pickingMode = PickingMode.Ignore };
                IStyle ts = text.style;
                ts.fontSize = 14f;
                ts.unityFontStyleAndWeight = FontStyle.Bold;
                ts.color = Color.white;
                ts.marginLeft = 0f;
                ts.marginRight = 0f;
                ts.marginTop = 0f;
                ts.marginBottom = 0f;
                ts.paddingLeft = 0f;
                ts.paddingRight = 0f;
                ts.paddingTop = 0f;
                ts.paddingBottom = 0f;
                row.Add(arrow);
                row.Add(text);
                _accessRoot.Add(row);
                _accessRows[i] = new AccessRowRefs { Root = row, Arrow = arrow, Text = text };
            }

            _accessShownVersion = -1;
            _accessShownCount = 0;
            _accessStyleVersion = -1;
            _accessColorVersion = -1;
            _accessLang = null;
            if (_overlays?.Buy != null && _overlays.Buy.parent == _hudRoot)
            {
                int at = _hudRoot.IndexOf(_overlays.Buy);
                _hudRoot.Insert(at, _accessDir);
                _hudRoot.Insert(at + 1, _accessRoot);
            }
            else
            {
                _hudRoot.Add(_accessDir);
                _hudRoot.Add(_accessRoot);
            }

            SyncAccessStyles();
        }

        /// <summary>Gắn stylesheet mù màu vào gốc HUD khi chế độ đổi (gọi lại cùng chế độ thì bỏ qua).</summary>
        private void SyncAccessStyles()
        {
            if (_hudRoot == null || _accessStyleVersion == ColorblindPalette.Version) return;
            _accessStyleVersion = ColorblindPalette.Version;
            ColorblindStyles.Apply(_hudRoot, ColorblindPalette.Mode);
            HudPalette.Apply(ToHudPalette(ColorblindPalette.Mode)); // nối u4-access ↔ ui-game-hud (wave K): màu C# theo chế độ mù màu
        }

        /// <summary>Bảng màu mù màu → <see cref="PaletteSet"/> của HudPalette; chế độ Tắt trả null (về bảng gốc).</summary>
        public static PaletteSet ToHudPalette(ColorblindMode mode)
        {
            if (mode == ColorblindMode.Off) return null;
            PaletteColors c = ColorblindPalette.For(mode);
            return new PaletteSet
            {
                Friend = c.Friend, Enemy = c.Enemy, Squad = c.Squad, Neutral = c.Neutral,
                Hit = c.Hit, Kill = c.Kill, Warn = c.Warn, Accent = c.Accent,
            };
        }

        private void UpdateAccess(HudModel m)
        {
            SyncAccessStyles();
            if (_accessRoot == null) return;

            SoundCaptions caps = SoundCaptionBus.Captions;
            SoundDirectionIndicator dir = SoundCaptionBus.Direction;
            if (!caps.Enabled && !dir.Enabled)
            {
                if (_accessShownCount > 0) HideAccessRows();
                _accessDir.SetSectors(_accessSectors, false);
                return;
            }

            if (Application.isPlaying)
            {
                Camera cam = Camera.main;
                if (cam != null) SoundCaptionBus.SetListener(cam.transform.position, cam.transform.eulerAngles.y);
            }

            double now = SoundCaptionBus.Clock();
            Vector3 lp = SoundCaptionBus.ListenerPosition;
            float yaw = SoundCaptionBus.ListenerYawDegrees;

            caps.Update(now);
            bool lit = dir.Enabled && dir.Sample(now, lp, yaw, _accessSectors);
            _accessDir.SetSectors(_accessSectors, lit);

            string lang = Loc.Language;
            PaletteColors pal = ColorblindPalette.Current;
            bool rebuild = caps.Version != _accessShownVersion || lang != _accessLang || ColorblindPalette.Version != _accessColorVersion;
            int n = Mathf.Min(caps.Lines.Count, _accessRows.Length);
            if (rebuild)
            {
                _accessShownVersion = caps.Version;
                _accessLang = lang;
                _accessColorVersion = ColorblindPalette.Version;
                for (int i = 0; i < _accessRows.Length; i++)
                {
                    AccessRowRefs r = _accessRows[i];
                    if (i >= n)
                    {
                        r.Root.style.display = DisplayStyle.None;
                        continue;
                    }

                    CaptionLine line = caps.Lines[i];
                    r.Root.style.display = DisplayStyle.Flex;
                    r.Text.text = SoundCaptionText.Format(line);
                    Color c = CaptionColor(line.Kind, pal);
                    r.Root.style.borderLeftColor = c;
                    r.Arrow.Set(SoundDirection.Sector(line.WorldPos.x - lp.x, line.WorldPos.z - lp.z, yaw), c);
                }

                _accessShownCount = n;
                _accessRoot.style.display = n > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            }

            for (int i = 0; i < _accessShownCount; i++)
            {
                CaptionLine line = caps.Lines[i];
                AccessRowRefs r = _accessRows[i];
                r.Arrow.Set(SoundDirection.Sector(line.WorldPos.x - lp.x, line.WorldPos.z - lp.z, yaw), CaptionColor(line.Kind, pal));
                r.Root.style.opacity = Mathf.Clamp01((float)((line.ExpireAt - now) / 0.5));
            }
        }

        private void HideAccessRows()
        {
            for (int i = 0; i < _accessRows.Length; i++) _accessRows[i].Root.style.display = DisplayStyle.None;
            _accessShownCount = 0;
            _accessShownVersion = -1;
            _accessRoot.style.display = DisplayStyle.None;
        }

        /// <summary>Màu viền và mũi tên: nổ = Kill, súng gần / đạn sượt = Warn, còn lại = Neutral. Chữ trong dòng luôn nói rõ loại.</summary>
        public static Color CaptionColor(SoundCaptionKind kind, in PaletteColors pal)
        {
            switch (kind)
            {
                case SoundCaptionKind.Explosion:
                case SoundCaptionKind.MortarWhistle:
                case SoundCaptionKind.Flashbang:
                    return pal.Kill;
                case SoundCaptionKind.GunshotNear:
                case SoundCaptionKind.BulletWhiz:
                    return pal.Warn;
                default:
                    return pal.Neutral;
            }
        }
    }
}
