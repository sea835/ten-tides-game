using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace TenTides.Voice
{
    /// <summary>
    /// HUD giọng nói (UI Toolkit, góc trái): micro của mình đang nói / bộ đàm / lỗi micro / gợi ý phím, và tên những người đang nói.
    /// Giao diện nằm ở Assets/UI/Voice/Resources/Voice/VoiceHud.uxml; các dòng dựng bằng mã khi trạng thái đổi.
    /// </summary>
    // TS: apps/client/src/game/voice/VoiceChat.tsx dòng 58–95 (VoiceTalkers)
    public sealed class VoiceHudView : MonoBehaviour
    {
        public const string UxmlResource = "Voice/VoiceHud";
        public const int SortingOrder = 40;

        private readonly List<VoiceHudRow> _rows = new List<VoiceHudRow>();
        private VoiceController _controller;
        private UIDocument _doc;
        private PanelSettings _panel;
        private VisualElement _container;
        private int _shownVersion = -1;

        public VisualElement Container => _container;
        public IReadOnlyList<VoiceHudRow> Rows => _rows;

        public void Bind(VoiceController controller)
        {
            _controller = controller;
        }

        /// <summary>Gắn vào một UIDocument có sẵn (ảnh kiểm trong Editor).</summary>
        public void BindRoot(VisualElement root)
        {
            _container = root.Q<VisualElement>("v-rows");
            _shownVersion = -1;
        }

        private void Start()
        {
            EnsureUi();
        }

        private void OnDestroy()
        {
            if (_panel != null) Destroy(_panel);
        }

        private void EnsureUi()
        {
            if (_container != null || _doc != null) return;
            VisualTreeAsset tree = Resources.Load<VisualTreeAsset>(UxmlResource);
            if (tree == null)
            {
                Debug.LogWarning("[Voice] Không nạp được Resources/" + UxmlResource + ".uxml; không hiện HUD giọng nói.");
                return;
            }
            _panel = ScriptableObject.CreateInstance<PanelSettings>();
            _panel.name = "VoiceHudPanel";
            _panel.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            _panel.referenceResolution = new Vector2Int(1920, 1080);
            _panel.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            _panel.match = 0.5f;
            _panel.sortingOrder = SortingOrder;
            // PanelSettings tạo bằng mã không có theme → Unity cảnh báo "No Theme Style Sheet set to PanelSettings VoiceHudPanel". Gắn theme mặc định (Resources/TenTidesTheme).
            _panel.themeStyleSheet = Resources.Load<ThemeStyleSheet>("TenTidesTheme");
            var go = new GameObject("VoiceHudUI");
            go.SetActive(false);
            go.transform.SetParent(transform, false);
            _doc = go.AddComponent<UIDocument>();
            _doc.panelSettings = _panel;
            _doc.visualTreeAsset = tree;
            go.SetActive(true);
            VisualElement root = _doc.rootVisualElement;
            root.pickingMode = PickingMode.Ignore;
            if (Application.isPlaying) root.style.unityFontDefinition = new StyleFontDefinition(VoiceIcons.UiFont);
            BindRoot(root);
        }

        private void Update()
        {
            if (_controller == null) return;
            EnsureUi();
            if (_container == null || _controller.Version == _shownVersion) return;
            _shownVersion = _controller.Version;
            Refresh(_controller.Settings.Current, _controller.Transmitting, _controller.TransmittingRadio, _controller.MicError,
                _controller.Session != null ? _controller.Session.Talking : null, _controller.NameOf);
        }

        /// <summary>Dựng lại các dòng theo trạng thái. Tách riêng để Editor chụp ảnh với dữ liệu giả.</summary>
        public void Refresh(VoiceSettings set, bool sentOn, bool sentRadio, string micError, IReadOnlyDictionary<string, VoiceTalkInfo> talking,
            System.Func<string, string> nameOf)
        {
            if (_container == null) return;
            VoiceHudModel.Build(set, sentOn, sentRadio, micError, talking ?? new Dictionary<string, VoiceTalkInfo>(), nameOf, _rows);
            _container.Clear();
            for (int i = 0; i < _rows.Count; i++) _container.Add(MakeRow(_rows[i]));
        }

        private static VisualElement MakeRow(in VoiceHudRow row)
        {
            var e = new VisualElement { pickingMode = PickingMode.Ignore };
            e.AddToClassList("v-talker");
            bool radio = row.Kind == VoiceHudRowKind.MeRadio || row.Kind == VoiceHudRowKind.TalkerRadio;
            bool me = row.Kind == VoiceHudRowKind.MeRadio || row.Kind == VoiceHudRowKind.MeSpeaking;
            if (me) e.AddToClassList("v-talker--me");
            if (radio) e.AddToClassList("v-talker--radio");
            if (row.Kind == VoiceHudRowKind.Hint) e.AddToClassList("v-talker--hint");
            if (row.Kind == VoiceHudRowKind.Error) e.AddToClassList("v-talker--err");
            if (row.Kind != VoiceHudRowKind.Hint)
            {
                var icon = new VisualElement { pickingMode = PickingMode.Ignore };
                icon.AddToClassList("v-talker__icon");
                icon.style.backgroundImage = new StyleBackground(radio ? VoiceIcons.Radio : VoiceIcons.Mic);
                // Nền dòng đã sáng (người nói là mình) thì đảo icon sang màu tối để vẫn đọc được.
                if (me) icon.style.unityBackgroundImageTintColor = new Color(0.1f, 0.07f, 0.02f, 1f);
                e.Add(icon);
            }
            var label = new Label(row.Text) { pickingMode = PickingMode.Ignore };
            label.AddToClassList("v-talker__text");
            e.Add(label);
            return e;
        }
    }
}
