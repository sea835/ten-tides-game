using System;
using TenTides.Localization;
using TenTides.Core.MapGen;
using TenTides.Core.Protocol;
using TenTides.Input;
using TenTides.Map;
using TenTides.Net;
using TenTides.Net.Schema;
using TenTides.Player;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;
using Cursor = UnityEngine.Cursor;

namespace TenTides.CommsView
{
    /// <summary>Phím của khung hiện tại cho bản đồ chỉ huy (đọc từ Input System hoặc đặt tay trong test).</summary>
    public struct WarCommandInput
    {
        public bool MapPressed;
        public bool EscapePressed;
        public bool SelectAllPressed;
        public bool SelectSquadPressed;
        public bool FreePressed;
        public bool TypingElsewhere;
    }

    /// <summary>
    /// Bản đồ chỉ huy chế độ war (phím M, theo phím gán "Map"): mở bản đồ lớn để chọn lính máy phe mình và giao lệnh
    /// đánh chiếm / nấp giữ / thả tự do bằng tin <c>warCommand</c>. Chỉ người thật còn sống trong chế độ war đang trận
    /// hoặc chuẩn bị mới mở được (server kiểm lại). Lệnh đã giao được quên khi hết trận hoặc rời phòng (clearOrders).
    /// Mọi gói đều qua MessageValidator.Validate trước khi gửi. TS: apps/client/src/game/battle/WarCommand.tsx.
    /// </summary>
    [DefaultExecutionOrder(56)]
    public sealed class WarCommandController : MonoBehaviour
    {
        public const string UxmlResource = "WarCommand";
        private const double ToastMs = 2500.0;
        private const double RefreshMs = 250.0;

        [Header("References")]
        [SerializeField] private NetClient netClient;
        [SerializeField] private PlayerMotor playerMotor;
        [SerializeField] private LookController lookController;
        [SerializeField] private RoomMapLoader roomMapLoader;
        [SerializeField] private CommsController commsController;

        private WarCommandModel _model;
        private TenTidesInput _keys;
        private InputAction _mapAction;
        private bool _open;
        private bool _wasFighting;
        private bool _disabledPlayerInput;
        private double _nextRefreshMs;

        private GameObject _uiObject;
        private UIDocument _uiDoc;
        private PanelSettings _runtimePanel;
        private Font _uiFont;
        private VisualElement _root;
        private VisualElement _host;
        private WarCommandMapElement _map;
        private Label _selectedLabel;
        private Label _toastLabel;
        private Button _closeButton;
        private string _boundMapId;

        private bool _hasScriptedInput;
        private WarCommandInput _scriptedInput;
        private IslandState _manualState;
        private string _manualMyId;

        public bool IsOpen => _open;
        /// <summary>Bản đồ chỉ huy đang mở ở đâu đó: MatchFlow đọc để khỏi khoá chuột khi bấm trái.</summary>
        public static bool AnyOpen { get; private set; }
        public WarCommandModel Model => _model ?? (_model = new WarCommandModel(SendValidated));
        public WarCommandMapElement MapElement => _map;

        /// <summary>Gọi mỗi khi một gói warCommand đã qua MessageValidator (cho test EditMode).</summary>
        public event Action<WarCommandMessage> OnOutboundMessageValidated;

        /// <summary>Gắn WarCommandController vào host nếu chưa có (chỉ khi đang chạy game; CommsController gọi lúc Awake).</summary>
        public static WarCommandController EnsureExists(GameObject host, CommsController comms)
        {
            if (!Application.isPlaying || host == null) return null;
            WarCommandController existing = FindFirstObjectByType<WarCommandController>();
            if (existing != null) return existing;
            WarCommandController c = host.AddComponent<WarCommandController>();
            c.commsController = comms;
            return c;
        }

        public void SetReferences(NetClient net, PlayerMotor motor, RoomMapLoader loader, CommsController comms)
        {
            netClient = net;
            playerMotor = motor;
            lookController = motor != null ? motor.LookController : null;
            roomMapLoader = loader;
            commsController = comms;
        }

        public void SetManualContext(IslandState state, string myId)
        {
            _manualState = state;
            _manualMyId = myId;
        }

        public void SetScriptedInput(in WarCommandInput input)
        {
            _scriptedInput = input;
            _hasScriptedInput = true;
        }

        public void ClearScriptedInput()
        {
            _hasScriptedInput = false;
            _scriptedInput = default;
        }

        private void Awake()
        {
            if (netClient == null) netClient = FindFirstObjectByType<NetClient>();
            if (playerMotor == null) playerMotor = FindFirstObjectByType<PlayerMotor>();
            if (lookController == null) lookController = playerMotor != null ? playerMotor.LookController : FindFirstObjectByType<LookController>();
            if (roomMapLoader == null) roomMapLoader = FindFirstObjectByType<RoomMapLoader>();
            if (commsController == null) commsController = GetComponent<CommsController>() ?? FindFirstObjectByType<CommsController>();
        }

        private void OnEnable()
        {
            if (netClient != null) netClient.OnRoomLeft += HandleRoomLeft;
        }

        private void OnDisable()
        {
            if (netClient != null) netClient.OnRoomLeft -= HandleRoomLeft;
            if (_open) CloseMap(restoreGameplay: false);
            if (_mapAction != null) _mapAction.Disable();
        }

        private void OnDestroy()
        {
            if (_closeButton != null) _closeButton.clicked -= HandleCloseClicked;
            if (_map != null) _map.ReleaseTextures();
            if (_uiObject != null) Destroy(_uiObject);
            if (_runtimePanel != null) Destroy(_runtimePanel);
            if (_uiFont != null) Destroy(_uiFont);
            if (_keys != null)
            {
                _keys.Dispose();
                _keys = null;
            }
        }

        private void HandleRoomLeft(int code)
        {
            if (_open) CloseMap(restoreGameplay: false);
            _model?.ResetAll();
            _wasFighting = false;
        }

        private void Update()
        {
            IslandState state = netClient != null && netClient.Room != null ? netClient.Room.State : _manualState;
            string myId = CommsUtils.ResolveLocalId(netClient, state, _manualMyId);
            WarCommandInput input = _hasScriptedInput ? _scriptedInput : ReadInput();
            StepFrame(state, myId, in input, Time.realtimeSinceStartupAsDouble * 1000.0);
        }

        private void LateUpdate()
        {
            // MatchFlow khoá lại chuột khi bấm chuột trái ngoài cảnh; bản đồ đang mở thì trả chuột tự do ngay trong khung.
            if (_open && Application.isPlaying)
            {
                if (Cursor.lockState != CursorLockMode.None) Cursor.lockState = CursorLockMode.None;
                if (!Cursor.visible) Cursor.visible = true;
            }
        }

        /// <summary>
        /// Một khung logic: mở/đóng bản đồ, phím A / Q / X, quên lệnh khi hết trận, vẽ lại. Gọi trực tiếp được trong EditMode.
        /// </summary>
        public void StepFrame(IslandState state, string myId, in WarCommandInput input, double nowMs)
        {
            WarCommandModel model = Model;
            string phase = state != null ? state.phase : "lobby";
            bool fighting = CommsUtils.IsFightingPhase(phase);
            if (_wasFighting && !fighting)
            {
                // Trận xong: quên lệnh đã vẽ (TS: BattleHud.tsx dòng 1203, clearOrders).
                model.ResetAll();
                if (_open) CloseMap(restoreGameplay: false);
            }
            _wasFighting = fighting;

            model.State = state;
            model.MyId = myId ?? "";
            bool can = WarCommandRules.CanCommand(state, myId);

            if (_open)
            {
                if (!can || input.EscapePressed)
                {
                    CloseMap(restoreGameplay: false);
                }
                else if (input.MapPressed)
                {
                    CloseMap(restoreGameplay: true);
                }
                else
                {
                    if (input.SelectAllPressed) model.SelectAll();
                    if (input.SelectSquadPressed) model.SelectSquad();
                    if (input.FreePressed) model.Free();
                    RefreshUi(nowMs);
                }
            }
            else if (input.MapPressed && can && !input.TypingElsewhere)
            {
                OpenMap();
            }
        }

        // ------------------------------------------------------------------------------------------- mở / đóng

        public void OpenMap()
        {
            if (_open) return;
            _open = true;
            AnyOpen = true;
            if (Application.isPlaying) EnsureUi();
            BindMapData();
            if (_root != null) _root.style.display = DisplayStyle.Flex;
            if (lookController != null) lookController.SetLookLocked(true);
            if (playerMotor != null && playerMotor.Input != null)
            {
                playerMotor.Input.Player.Disable();
                _disabledPlayerInput = true;
            }
            if (Application.isPlaying)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
            _nextRefreshMs = 0.0;
        }

        /// <param name="restoreGameplay">true khi người chơi tự đóng (M, nút): bật lại điều khiển và khoá chuột. Đóng vì Esc / chết / hết trận thì MatchFlow lo.</param>
        public void CloseMap(bool restoreGameplay)
        {
            if (!_open) return;
            _open = false;
            AnyOpen = false;
            if (_root != null) _root.style.display = DisplayStyle.None;
            if (lookController != null) lookController.SetLookLocked(false);
            if (restoreGameplay && _disabledPlayerInput && playerMotor != null && playerMotor.Input != null)
            {
                playerMotor.Input.Player.Enable();
            }
            _disabledPlayerInput = false;
            if (restoreGameplay && Application.isPlaying)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
        }

        private void HandleCloseClicked()
        {
            CloseMap(restoreGameplay: true);
        }

        // ------------------------------------------------------------------------------------------- giao diện

        /// <summary>Gắn vào một cây UXML đã dựng (WarCommand.uxml). Dùng cho test và ảnh kiểm; chạy thật thì EnsureUi gọi.</summary>
        public void BindRoot(VisualElement root)
        {
            if (root == null) return;
            if (_closeButton != null) _closeButton.clicked -= HandleCloseClicked;
            _root = root.Q<VisualElement>("wc-root") ?? root;
            _host = root.Q<VisualElement>("wc-map-host") ?? _root;
            _selectedLabel = root.Q<Label>("wc-selected");
            _toastLabel = root.Q<Label>("wc-toast");
            _closeButton = root.Q<Button>("wc-close");
            if (_closeButton != null) _closeButton.clicked += HandleCloseClicked;

            _map?.RemoveFromHierarchy();
            _map = new WarCommandMapElement();
            _map.style.width = Length.Percent(100);
            _map.style.height = Length.Percent(100);
            _host.Add(_map);
            _root.RegisterCallback<GeometryChangedEvent>(OnRootGeometry);
            if (Application.isPlaying) ApplyFont(_root);
            _boundMapId = null;
            if (!_open) _root.style.display = DisplayStyle.None;
            ApplySize(_root.layout.width, _root.layout.height);
        }

        private void EnsureUi()
        {
            if (_root != null) return;
            VisualTreeAsset tree = Resources.Load<VisualTreeAsset>(UxmlResource);
            if (tree == null)
            {
                Debug.LogWarning("[WarCommand] Không nạp được Resources/WarCommand.uxml; không mở được bản đồ chỉ huy.");
                return;
            }
            _runtimePanel = ScriptableObject.CreateInstance<PanelSettings>();
            _runtimePanel.name = "WarCommandPanel";
            _runtimePanel.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            _runtimePanel.referenceResolution = new Vector2Int(1920, 1080);
            _runtimePanel.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            _runtimePanel.match = 0.5f;
            _runtimePanel.sortingOrder = 60;
            // PanelSettings tạo bằng mã không có theme nên cần gắn theme mặc định (assembly không tham chiếu TenTides.UI.Frame).
            _runtimePanel.themeStyleSheet = Resources.Load<ThemeStyleSheet>("TenTidesTheme");

            _uiObject = new GameObject("WarCommandUI");
            _uiObject.SetActive(false);
            _uiObject.transform.SetParent(transform, false);
            _uiDoc = _uiObject.AddComponent<UIDocument>();
            _uiDoc.panelSettings = _runtimePanel;
            _uiDoc.visualTreeAsset = tree;
            _uiObject.SetActive(true);
            // Gốc UIDocument (sortingOrder 60 > HUD 50) mặc định PickingMode.Position phủ toàn màn hình nên sẽ nuốt hết chuột của HUD (như menu mua) kể cả khi bảng đóng.
            if (_uiDoc.rootVisualElement != null) _uiDoc.rootVisualElement.pickingMode = PickingMode.Ignore;
            BindRoot(_uiDoc.rootVisualElement);
        }

        private void OnRootGeometry(GeometryChangedEvent evt)
        {
            ApplySize(evt.newRect.width, evt.newRect.height);
        }

        private void ApplySize(float w, float h)
        {
            if (_host == null || !(w > 1f) || !(h > 1f)) return;
            float side = Mathf.Floor(Mathf.Min(w, h) * 0.78f);
            _host.style.width = side;
            _host.style.height = side;
            _map?.Refresh(true);
        }

        private void ApplyFont(VisualElement target)
        {
            if (_uiFont == null)
            {
                _uiFont = Font.CreateDynamicFontFromOSFont(new[] { "Helvetica Neue", "Arial", "Segoe UI", "Liberation Sans", "DejaVu Sans" }, 14);
            }
            if (_uiFont != null && target != null) target.style.unityFontDefinition = new StyleFontDefinition(_uiFont);
        }

        /// <summary>Nạp nền, nửa cạnh, khu công trình của bản đồ hiện tại vào phần tử bản đồ (chỉ khi đổi bản đồ).</summary>
        private void BindMapData()
        {
            if (_map == null) return;
            LoadedMap loaded = roomMapLoader != null ? roomMapLoader.CurrentMap : null;
            string mapId = loaded != null ? loaded.MapId : "";
            double half = CommsUtils.ResolveMapHalf(roomMapLoader);
            if (_boundMapId == mapId && mapId != null)
            {
                _map.Refresh(true);
                return;
            }
            _boundMapId = mapId;
            Site[] sites = Array.Empty<Site>();
            Texture2D backdrop = null;
            if (!string.IsNullOrEmpty(mapId))
            {
                try
                {
                    sites = WarMaps.SitesOf(mapId);
                    ITerrain terrain = WarMaps.TerrainOf(mapId);
                    backdrop = WarCommandBackdrop.Build(terrain.HeightAt, half);
                }
                catch (ArgumentException)
                {
                    // Bản đồ không phải war: bản đồ chỉ huy không dùng, để nền trơn.
                }
            }
            _map.Bind(Model, half, sites, backdrop);
        }

        private void RefreshUi(double nowMs)
        {
            WarCommandModel model = Model;
            if (_map != null)
            {
                // Yaw kiểu web: look.yaw = −yaw Unity (xem HudBinder.CompassYawRad).
                if (lookController != null) _map.MyYawRad = -lookController.SmoothedYawDeg * Mathf.Deg2Rad;
                bool force = nowMs >= _nextRefreshMs;
                if (force) _nextRefreshMs = nowMs + RefreshMs;
                _map.Refresh(force);
            }
            if (_selectedLabel != null)
            {
                string text = Loc.Tr("{0} lính đã chọn", model.Selected.Count);
                if (_selectedLabel.text != text) _selectedLabel.text = text;
            }
            if (_toastLabel != null)
            {
                bool on = nowMs - model.ToastAtMs < ToastMs && !string.IsNullOrEmpty(model.Toast);
                if (_toastLabel.text != model.Toast) _toastLabel.text = model.Toast;
                _toastLabel.EnableInClassList("on", on);
            }
        }

        // ------------------------------------------------------------------------------------------- gửi

        private bool SendValidated(WarCommandMessage msg)
        {
            if (msg == null) return false;
            string err = MessageValidator.Validate(msg);
            if (err != null)
            {
                Debug.LogWarning($"[WarCommand] warCommand không hợp lệ, không gửi: {err}");
                return false;
            }

            OnOutboundMessageValidated?.Invoke(msg);
            Colyseus.Room<IslandState> room = netClient != null ? netClient.Room : null;
            if (room != null && netClient.IsConnected)
            {
                _ = room.Send(MessageNames.WarCommand, msg.ToWire());
            }
            RadioAudio.PlayRadioLine();
            return true;
        }

        // ------------------------------------------------------------------------------------------- phím

        private WarCommandInput ReadInput()
        {
            EnsureKeys();
            Keyboard kb = Keyboard.current;
            return new WarCommandInput
            {
                MapPressed = _mapAction != null && _mapAction.WasPressedThisFrame(),
                EscapePressed = kb != null && kb.escapeKey.wasPressedThisFrame,
                SelectAllPressed = kb != null && kb.aKey.wasPressedThisFrame,
                SelectSquadPressed = kb != null && kb.qKey.wasPressedThisFrame,
                FreePressed = kb != null && kb.xKey.wasPressedThisFrame,
                TypingElsewhere = commsController != null && commsController.IsChatOpen,
            };
        }

        /// <summary>Một bản TenTidesInput riêng chỉ bật hành động Map, để vẫn đóng được bản đồ khi Player map của PlayerMotor đang tắt.</summary>
        private void EnsureKeys()
        {
            if (_keys != null) return;
            _keys = new TenTidesInput();
            InputRebindStore.ApplySavedOverrides(_keys);
            _mapAction = _keys.Player.Map;
            _mapAction.Enable();
        }
    }
}
