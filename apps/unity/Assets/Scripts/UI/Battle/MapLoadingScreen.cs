using TenTides.Bench;
using TenTides.Map;
using UnityEngine;
using UnityEngine.UIElements;
using TenTides.Localization;

namespace TenTides.UI.Battle
{
    /// <summary>
    /// Màn tải có thanh tiến độ thay khung đứng hình lúc vào trận: làm nóng shader (PsoWarmup) rồi dựng bản đồ và gắn các hệ vào
    /// (RoomMapLoader). Chặn chuột/phím xuống màn bên dưới trong lúc tải; mờ đi khi xong.
    /// // TS (tương đương): không có; bản web không có màn tải riêng. Yêu cầu: docs/NEXT-PLAN.md B-UI-2.
    /// </summary>
    public sealed class MapLoadingScreen : MonoBehaviour
    {
        private const float FadeSeconds = 0.25f;

        [SerializeField] private PsoWarmup psoWarmup;
        [SerializeField] private RoomMapLoader mapLoader;

        private UIDocument _doc;
        private PanelSettings _panelSettings;
        private Font _font;
        private VisualElement _root;
        private Label _stageLabel;
        private Label _mapLabel;
        private VisualElement _barFill;
        private Label _percentLabel;

        private float _shown;
        private float _fade = 1f;
        private bool _active;
        private LoadStage _lastStage = (LoadStage)(-1);
        private string _lastMap;
        private string _lastStageText;
        private string _lastPercent;

        public bool IsVisible => _root != null && _root.style.display == DisplayStyle.Flex;
        public float ShownProgress => _shown;
        public LoadStage CurrentStage => _lastStage;

        public void SetSources(PsoWarmup pso, RoomMapLoader loader)
        {
            psoWarmup = pso;
            mapLoader = loader;
        }

        private void OnDestroy()
        {
            if (_panelSettings != null) Destroy(_panelSettings);
            if (_font != null) Destroy(_font);
        }

        private void Update()
        {
            if (psoWarmup == null) psoWarmup = FindFirstObjectByType<PsoWarmup>();
            if (mapLoader == null) mapLoader = FindFirstObjectByType<RoomMapLoader>();

            bool shadersActive = psoWarmup != null && !psoWarmup.IsReady;
            int phase = mapLoader != null ? (int)mapLoader.Phase : LoadProgressMath.MapIdle;
            float attach = mapLoader != null ? mapLoader.AttachProgress01 : 0f;
            bool active = LoadProgressMath.Evaluate(shadersActive, psoWarmup != null ? psoWarmup.Progress01 : 1f, phase, attach, out LoadStage stage, out float target);

            float dt = Time.unscaledDeltaTime;
            if (active)
            {
                EnsureBuilt();
                if (!_active)
                {
                    // Phiên tải mới: thanh bắt đầu từ 0.
                    _shown = 0f;
                    _fade = 1f;
                }

                _shown = LoadProgressMath.SmoothForward(_shown, target, dt);
                string stageText = shadersActive && psoWarmup != null && !string.IsNullOrEmpty(psoWarmup.StageText)
                    ? psoWarmup.StageText
                    : LoadProgressMath.StageLabel(stage);
                string mapId = mapLoader != null ? mapLoader.LoadingMapId : string.Empty;
                Apply(stage, stageText, mapId, _shown);
                SetVisible(true, 1f);
            }
            else if (_active)
            {
                // Vừa xong: thanh chạy nốt tới 100% rồi mờ đi.
                _shown = 1f;
                Apply(LoadStage.Ready, LoadProgressMath.StageLabel(LoadStage.Ready), _lastMap, 1f);
                _fade = 1f;
            }
            else if (_fade > 0f && _root != null)
            {
                _fade = Mathf.Max(0f, _fade - dt / FadeSeconds);
                SetVisible(_fade > 0f, _fade);
            }

            _active = active;
        }

        private void EnsureBuilt()
        {
            if (_root != null)
            {
                return;
            }

            var go = new GameObject("MapLoadingScreenUI");
            go.transform.SetParent(transform, false);
            _doc = go.AddComponent<UIDocument>();
            _panelSettings = ScriptableObject.CreateInstance<PanelSettings>();
            _panelSettings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            _panelSettings.referenceResolution = new Vector2Int(1920, 1080);
            _panelSettings.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            _panelSettings.match = 0.5f;
            _panelSettings.sortingOrder = 300;
            _doc.panelSettings = _panelSettings;

            _font = Font.CreateDynamicFontFromOSFont(new[] { "Helvetica Neue", "Arial", "Segoe UI", "Liberation Sans", "DejaVu Sans" }, 14);
            VisualElement docRoot = _doc.rootVisualElement;
            docRoot.pickingMode = PickingMode.Ignore;
            _root = Build(_font);
            docRoot.Add(_root);
            _stageLabel = _root.Q<Label>("load-stage");
            _mapLabel = _root.Q<Label>("load-map");
            _barFill = _root.Q<VisualElement>("load-bar-fill");
            _percentLabel = _root.Q<Label>("load-percent");
            _root.style.display = DisplayStyle.None;
        }

        /// <summary>Dựng cây phần tử của màn tải (tách riêng để công cụ chụp ảnh dùng lại).</summary>
        public static VisualElement Build(Font font)
        {
            var root = new VisualElement { name = "load-root" };
            root.pickingMode = PickingMode.Position;
            root.style.position = Position.Absolute;
            root.style.left = 0f;
            root.style.right = 0f;
            root.style.top = 0f;
            root.style.bottom = 0f;
            root.style.alignItems = Align.Center;
            root.style.justifyContent = Justify.Center;
            root.style.backgroundColor = new Color(0.027f, 0.043f, 0.063f, 0.97f);
            if (font != null)
            {
                root.style.unityFontDefinition = new StyleFontDefinition(font);
            }

            var title = new Label("TEN TIDES");
            title.pickingMode = PickingMode.Ignore;
            title.style.fontSize = 44f;
            title.style.unityFontStyleAndWeight = FontStyle.Bold;
            title.style.letterSpacing = 8f;
            title.style.color = new Color(0.953f, 0.945f, 0.918f, 1f);
            root.Add(title);

            var map = new Label(string.Empty) { name = "load-map" };
            map.pickingMode = PickingMode.Ignore;
            map.style.marginTop = 6f;
            map.style.fontSize = 15f;
            map.style.color = new Color(0.953f, 0.945f, 0.918f, 0.6f);
            root.Add(map);

            var track = new VisualElement { name = "load-bar-track" };
            track.pickingMode = PickingMode.Ignore;
            track.style.marginTop = 34f;
            track.style.width = 520f;
            track.style.height = 8f;
            track.style.backgroundColor = new Color(1f, 1f, 1f, 0.10f);
            track.style.borderTopLeftRadius = 4f;
            track.style.borderTopRightRadius = 4f;
            track.style.borderBottomLeftRadius = 4f;
            track.style.borderBottomRightRadius = 4f;
            var fill = new VisualElement { name = "load-bar-fill" };
            fill.pickingMode = PickingMode.Ignore;
            fill.style.height = Length.Percent(100f);
            fill.style.width = Length.Percent(0f);
            fill.style.backgroundColor = new Color(0.62f, 0.91f, 0.44f, 1f);
            fill.style.borderTopLeftRadius = 4f;
            fill.style.borderTopRightRadius = 4f;
            fill.style.borderBottomLeftRadius = 4f;
            fill.style.borderBottomRightRadius = 4f;
            track.Add(fill);
            root.Add(track);

            var row = new VisualElement();
            row.pickingMode = PickingMode.Ignore;
            row.style.width = 520f;
            row.style.flexDirection = FlexDirection.Row;
            row.style.justifyContent = Justify.SpaceBetween;
            row.style.marginTop = 10f;
            var stage = new Label(Loc.Tr("Đang chuẩn bị trận…")) { name = "load-stage" };
            stage.pickingMode = PickingMode.Ignore;
            stage.style.fontSize = 16f;
            stage.style.color = new Color(0.953f, 0.945f, 0.918f, 0.9f);
            var pct = new Label("0%") { name = "load-percent" };
            pct.pickingMode = PickingMode.Ignore;
            pct.style.fontSize = 16f;
            pct.style.unityFontStyleAndWeight = FontStyle.Bold;
            pct.style.color = new Color(0.62f, 0.91f, 0.44f, 1f);
            row.Add(stage);
            row.Add(pct);
            root.Add(row);

            var hint = new Label(Loc.Tr("Lần đầu vào bản đồ có thể mất vài giây để dựng địa hình và nạp shader."));
            hint.pickingMode = PickingMode.Ignore;
            hint.style.marginTop = 26f;
            hint.style.fontSize = 13f;
            hint.style.color = new Color(0.953f, 0.945f, 0.918f, 0.45f);
            root.Add(hint);
            return root;
        }

        private void Apply(LoadStage stage, string stageText, string mapId, float progress)
        {
            if (_stageLabel != null && stageText != _lastStageText)
            {
                _lastStageText = stageText;
                _stageLabel.text = stageText;
            }

            if (_mapLabel != null && mapId != _lastMap)
            {
                _lastMap = mapId;
                _mapLabel.text = string.IsNullOrEmpty(mapId) ? string.Empty : Loc.Tr("Bản đồ: {0}", mapId);
            }

            string pct = LoadProgressMath.PercentText(progress);
            if (_percentLabel != null && pct != _lastPercent)
            {
                _lastPercent = pct;
                _percentLabel.text = pct;
            }

            if (_barFill != null)
            {
                _barFill.style.width = Length.Percent(Mathf.Clamp01(progress) * 100f);
            }

            _lastStage = stage;
        }

        private void SetVisible(bool visible, float opacity)
        {
            if (_root == null)
            {
                return;
            }

            _root.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            _root.style.opacity = opacity;
        }
    }
}
