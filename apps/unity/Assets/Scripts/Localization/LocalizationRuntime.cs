using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace TenTides.Localization
{
    /// <summary>
    /// Chạy bộ dịch cây UI (<see cref="UiTranslator"/>) trên mọi UIDocument đang bật. Tự tạo khi vào cảnh (không cần sửa cảnh/prefab).
    /// Quét mỗi khung ở LateUpdate (sau mọi script khác, trước khi UI vẽ) nên chữ mới do HUD gán được dịch trước khi lên hình.
    /// Cả hai ngôn ngữ đều quét: tiếng Việt cần để nhận ra chữ tiếng Anh cố ý (giữ nguyên) và để trả chữ về sau khi đổi ngôn ngữ.
    /// Chi phí đo được: ~0,06 ms cho 1000 phần tử, không cấp phát khi không có chữ đổi.
    /// </summary>
    [DefaultExecutionOrder(32000)]
    public sealed class LocalizationRuntime : MonoBehaviour
    {
        private const float RefreshInterval = 0.25f;
        private const int PassesAfterChange = 4;

        private static LocalizationRuntime _instance;

        private readonly List<UIDocument> _docs = new List<UIDocument>();
        private float _nextRefresh;
        private int _pendingPasses;

        /// <summary>Số UIDocument đang theo dõi (kiểm tra/đo).</summary>
        public int DocumentCount => _docs.Count;

        /// <summary>Thời gian (ms) của lần quét gần nhất.</summary>
        public float LastScanMs { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (_instance != null) return;
            var go = new GameObject("[Localization]") { hideFlags = HideFlags.HideAndDontSave };
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<LocalizationRuntime>();
        }

        private void OnEnable()
        {
            Loc.Changed += OnLanguageChanged;
        }

        private void OnDisable()
        {
            Loc.Changed -= OnLanguageChanged;
        }

        private void OnDestroy()
        {
            if (_instance == this) _instance = null;
        }

        private void OnLanguageChanged()
        {
            _pendingPasses = PassesAfterChange;
            _nextRefresh = 0f;
        }

        private void LateUpdate()
        {
            if (Time.unscaledTime >= _nextRefresh || _pendingPasses > 0)
            {
                _nextRefresh = Time.unscaledTime + RefreshInterval;
                _docs.Clear();
                _docs.AddRange(FindObjectsByType<UIDocument>(FindObjectsSortMode.None));
            }

            float t0 = Time.realtimeSinceStartup;
            for (int i = 0; i < _docs.Count; i++)
            {
                UIDocument d = _docs[i];
                if (d == null || !d.isActiveAndEnabled) continue;
                VisualElement root = d.rootVisualElement;
                if (root != null) UiTranslator.TranslateTree(root, force: _pendingPasses > 0);
            }

            LastScanMs = (Time.realtimeSinceStartup - t0) * 1000f;
            if (_pendingPasses > 0) _pendingPasses--;
        }
    }
}
