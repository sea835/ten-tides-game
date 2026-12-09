using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace TenTides.Voice
{
    /// <summary>
    /// Nối nút "Giọng nói…" (tên <c>pause-voice</c>) của menu Esc trong BattleHud.uxml với
    /// <see cref="VoiceController.OpenSettings"/>. Menu Esc do MatchFlow dựng nên không gắn thẳng ở đó: thành phần này tự tạo
    /// lúc chạy, thỉnh thoảng quét các UIDocument và gắn nút một lần cho mỗi nút tìm thấy.
    /// </summary>
    public sealed class VoicePauseMenuLink : MonoBehaviour
    {
        public const string ButtonName = "pause-voice";
        private const float ScanSeconds = 0.5f;

        private readonly HashSet<Button> _bound = new HashSet<Button>();
        private float _nextScan;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Init()
        {
            if (!Application.isPlaying || Application.isBatchMode) return;
            if (FindFirstObjectByType<VoicePauseMenuLink>() != null) return;
            var go = new GameObject("VoicePauseMenuLink");
            DontDestroyOnLoad(go);
            go.AddComponent<VoicePauseMenuLink>();
        }

        private void Update()
        {
            if (Time.unscaledTime < _nextScan) return;
            _nextScan = Time.unscaledTime + ScanSeconds;
            if (VoiceController.Instance == null) return;
            foreach (UIDocument doc in FindObjectsByType<UIDocument>(FindObjectsSortMode.None))
            {
                VisualElement root = doc != null ? doc.rootVisualElement : null;
                if (root == null) continue;
                TryBind(root, _bound, OpenVoiceSettings);
            }
        }

        private static void OpenVoiceSettings()
        {
            VoiceController.Instance?.OpenSettings();
        }

        /// <summary>
        /// Tìm nút <see cref="ButtonName"/> dưới `root` và gắn `onClick` nếu nút này chưa có trong `bound`.
        /// Trả true nếu vừa gắn mới.
        /// </summary>
        public static bool TryBind(VisualElement root, ISet<Button> bound, Action onClick)
        {
            Button b = root?.Q<Button>(ButtonName);
            if (b == null || !bound.Add(b)) return false;
            b.clicked += onClick;
            return true;
        }
    }
}
