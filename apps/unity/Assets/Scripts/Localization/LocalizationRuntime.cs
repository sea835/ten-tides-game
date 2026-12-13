using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace TenTides.Localization
{
    /// <summary>
    /// Chạy bộ dịch cây UI (<see cref="UiTranslator"/>) trên mọi UIDocument đang bật. Tự tạo khi vào cảnh (không cần sửa cảnh/prefab).
    /// Chạy ở LateUpdate (sau mọi script khác, trước khi UI vẽ) nên chữ mới do HUD gán được dịch trước khi lên hình.
    /// Cả hai ngôn ngữ đều quét: tiếng Việt cần để nhận ra chữ tiếng Anh cố ý (giữ nguyên) và để trả chữ về sau khi đổi ngôn ngữ.
    ///
    /// Wave M perf-gc2: trước đây mỗi khung duyệt TOÀN BỘ cây (đệ quy mọi phần tử, tra bảng ConditionalWeakTable cho từng nhãn). Giờ chỉ duyệt
    /// cả cây khi cây có thể đã đổi: (a) vừa đổi ngôn ngữ, (b) rễ mới/rễ gắn lại vào panel (AttachToPanelEvent), (c) rễ đổi kích thước
    /// (GeometryChangedEvent), (d) có gọi <see cref="MarkDirty"/>, (e) lưới an toàn mỗi <see cref="SweepInterval"/> giây (phần tử thêm vào
    /// cây không báo sự kiện nào lên rễ; cũng bắt tooltip/placeholder đổi). Các khung còn lại chỉ so chuỗi của danh sách nhãn đã biết bằng
    /// <c>ReferenceEquals</c> (không cấp phát, không duyệt cây): nhãn nào bị mã gán chữ mới thì dịch ngay trong khung đó.
    /// </summary>
    [DefaultExecutionOrder(32000)]
    public sealed class LocalizationRuntime : MonoBehaviour
    {
        /// <summary>Lưới an toàn: duyệt lại cả cây ít nhất chừng này giây một lần (phần tử mới thêm, tooltip, placeholder).</summary>
        public const float SweepInterval = 0.1f;
        /// <summary>Hỏi lại danh sách UIDocument mỗi chừng này giây (FindObjectsByType cấp phát một mảng).</summary>
        public const float DocPollInterval = 1f;
        private const int PassesAfterChange = 4;

        private static LocalizationRuntime _instance;

        /// <summary>Một cây UI đang theo dõi: cờ bẩn, danh sách nhãn và chuỗi thấy lần cuối của từng nhãn.</summary>
        private sealed class Tracked
        {
            public VisualElement Root;
            public bool Dirty = true;
            /// <summary>Cây này là rootVisualElement của một UIDocument (tự gỡ khi UIDocument biến mất); false = thêm tay bằng TrackRoot.</summary>
            public bool FromDocument;
            public float NextSweep;
            public readonly List<TextElement> Texts = new List<TextElement>();
            public readonly List<string> Seen = new List<string>();
        }

        private readonly List<UIDocument> _docs = new List<UIDocument>();
        private readonly List<Tracked> _tracked = new List<Tracked>();
        private float _nextDocPoll;
        private int _pendingPasses;
        private bool _langDirty;
        private bool _hasTicked;

        private EventCallback<AttachToPanelEvent> _onAttach;
        private EventCallback<GeometryChangedEvent> _onGeometry;

        /// <summary>Số UIDocument đang theo dõi (kiểm tra/đo).</summary>
        public int DocumentCount => _docs.Count;

        /// <summary>Số cây UI đang theo dõi (UIDocument + cây thêm bằng <see cref="TrackRoot"/>).</summary>
        public int TrackedCount => _tracked.Count;

        /// <summary>Thời gian (ms) của lần xử lý gần nhất.</summary>
        public float LastScanMs { get; private set; }

        /// <summary>Số lần duyệt CẢ cây từ khi bật (test/đo: khi cây không đổi con số này không tăng).</summary>
        public int FullScans { get; private set; }

        /// <summary>Số nhãn đang được so chuỗi từng khung (tổng mọi cây).</summary>
        public int WatchedTexts
        {
            get
            {
                int n = 0;
                for (int i = 0; i < _tracked.Count; i++) n += _tracked[i].Texts.Count;
                return n;
            }
        }

        /// <summary>Số nhãn được dịch riêng lẻ (không duyệt cây) vì mã vừa gán chữ mới.</summary>
        public int LabelRetranslations { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (_instance != null) return;
            var go = new GameObject("[Localization]") { hideFlags = HideFlags.HideAndDontSave };
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<LocalizationRuntime>();
        }

        /// <summary>Đánh dấu mọi cây là bẩn: lần xử lý kế tiếp duyệt lại cả cây (mã UI vừa dựng/đổi nhiều phần tử có thể gọi).</summary>
        public static void MarkAllDirty()
        {
            if (_instance != null) _instance.MarkDirty();
        }

        /// <summary>Như <see cref="MarkAllDirty"/> nhưng trên một thể hiện cụ thể.</summary>
        public void MarkDirty()
        {
            for (int i = 0; i < _tracked.Count; i++) _tracked[i].Dirty = true;
            _nextDocPoll = 0f;
        }

        /// <summary>Theo dõi thêm một cây UI không thuộc UIDocument nào (test, màn tự dựng). Gọi lại với cùng rễ thì chỉ đánh dấu bẩn.</summary>
        public void TrackRoot(VisualElement root)
        {
            if (root == null) return;
            for (int i = 0; i < _tracked.Count; i++)
            {
                if (_tracked[i].Root == root)
                {
                    _tracked[i].Dirty = true;
                    return;
                }
            }

            EnsureCallbacks();
            var t = new Tracked { Root = root };
            _tracked.Add(t);
            root.RegisterCallback(_onAttach);
            root.RegisterCallback(_onGeometry);
        }

        /// <summary>Thôi theo dõi một cây (gỡ sự kiện).</summary>
        public void UntrackRoot(VisualElement root)
        {
            for (int i = _tracked.Count - 1; i >= 0; i--)
            {
                if (_tracked[i].Root != root) continue;
                Release(_tracked[i]);
                _tracked.RemoveAt(i);
            }
        }

        private void EnsureCallbacks()
        {
            _onAttach = _onAttach ?? OnRootAttached;
            _onGeometry = _onGeometry ?? OnRootGeometry;
        }

        private void OnRootAttached(AttachToPanelEvent e)
        {
            Tracked t = Find(e.target as VisualElement);
            if (t != null) t.Dirty = true;
        }

        private void OnRootGeometry(GeometryChangedEvent e)
        {
            Tracked t = Find(e.target as VisualElement);
            if (t != null) t.Dirty = true;
        }

        private Tracked Find(VisualElement root)
        {
            for (int i = 0; i < _tracked.Count; i++)
            {
                if (_tracked[i].Root == root) return _tracked[i];
            }

            return null;
        }

        private void Release(Tracked t)
        {
            if (t.Root == null) return;
            if (_onAttach != null) t.Root.UnregisterCallback(_onAttach);
            if (_onGeometry != null) t.Root.UnregisterCallback(_onGeometry);
        }

        private void OnEnable()
        {
            Loc.Changed += OnLanguageChanged;
            SceneManager.sceneLoaded += OnSceneLoaded;
            _nextDocPoll = 0f;
        }

        private void OnDisable()
        {
            Loc.Changed -= OnLanguageChanged;
            SceneManager.sceneLoaded -= OnSceneLoaded;
        }

        private void OnDestroy()
        {
            if (_instance == this) _instance = null;
            for (int i = 0; i < _tracked.Count; i++) Release(_tracked[i]);
            _tracked.Clear();
        }

        private void OnLanguageChanged()
        {
            _pendingPasses = PassesAfterChange;
            _langDirty = true;
            _nextDocPoll = 0f;
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            _nextDocPoll = 0f;
        }

        private void LateUpdate()
        {
            Tick(Time.unscaledTime);
        }

        /// <summary>
        /// Một bước xử lý (LateUpdate gọi với Time.unscaledTime; test gọi với giờ giả). Thứ tự: làm mới danh sách cây (khi tới hạn), duyệt
        /// cả cây của cây bẩn / tới lưới an toàn / vừa đổi ngôn ngữ, còn lại chỉ so chuỗi các nhãn đã biết.
        /// </summary>
        public void Tick(float now)
        {
            if (now >= _nextDocPoll || _langDirty)
            {
                _nextDocPoll = now + DocPollInterval;
                RefreshDocuments();
            }

            float t0 = Time.realtimeSinceStartup;
            bool force = _pendingPasses > 0;
            for (int i = 0; i < _tracked.Count; i++)
            {
                Tracked t = _tracked[i];
                if (t.Root == null) continue;
                if (force || t.Dirty || now >= t.NextSweep || !_hasTicked)
                {
                    FullScan(t, force);
                    t.Dirty = false;
                    t.NextSweep = now + SweepInterval;
                }
                else
                {
                    WatchLabels(t);
                }
            }

            _hasTicked = true;
            _langDirty = false;
            LastScanMs = (Time.realtimeSinceStartup - t0) * 1000f;
            if (_pendingPasses > 0) _pendingPasses--;
        }

        /// <summary>Hỏi lại các UIDocument đang bật; cây mới được theo dõi, cây của UIDocument đã biến mất thì thôi theo dõi.</summary>
        private void RefreshDocuments()
        {
            _docs.Clear();
            _docs.AddRange(FindObjectsByType<UIDocument>(FindObjectsSortMode.None));

            // Cây của UIDocument không còn (hoặc bị tắt) thì bỏ. Cây thêm tay bằng TrackRoot không có UIDocument nên giữ nguyên:
            // chỉ bỏ những cây mà ta đã theo dõi vì một UIDocument (Tracked.Root là rootVisualElement của nó).
            for (int i = _tracked.Count - 1; i >= 0; i--)
            {
                Tracked t = _tracked[i];
                if (!t.FromDocument) continue;
                bool alive = false;
                for (int j = 0; j < _docs.Count; j++)
                {
                    UIDocument d = _docs[j];
                    if (d != null && d.isActiveAndEnabled && d.rootVisualElement == t.Root) { alive = true; break; }
                }

                if (!alive)
                {
                    Release(t);
                    _tracked.RemoveAt(i);
                }
            }

            for (int j = 0; j < _docs.Count; j++)
            {
                UIDocument d = _docs[j];
                if (d == null || !d.isActiveAndEnabled) continue;
                VisualElement root = d.rootVisualElement;
                if (root == null || Find(root) != null) continue;
                TrackRoot(root);
                _tracked[_tracked.Count - 1].FromDocument = true;
            }
        }

        /// <summary>Duyệt cả cây (bộ dịch gốc), rồi dựng lại danh sách nhãn và chuỗi đã thấy.</summary>
        private void FullScan(Tracked t, bool force)
        {
            FullScans++;
            UiTranslator.TranslateTree(t.Root, force);
            t.Texts.Clear();
            t.Seen.Clear();
            Collect(t.Root, t);
        }

        private static void Collect(VisualElement ve, Tracked t)
        {
            if (ve is TextElement te)
            {
                t.Texts.Add(te);
                t.Seen.Add(te.text);
            }

            int n = ve.hierarchy.childCount;
            for (int i = 0; i < n; i++) Collect(ve.hierarchy[i], t);
        }

        /// <summary>
        /// Không duyệt cây: so chuỗi hiện tại của từng nhãn với chuỗi thấy lần trước (ReferenceEquals trước, rồi so nội dung). Nhãn nào khác
        /// nghĩa là mã vừa gán chữ mới (hoặc chính bộ dịch vừa đổi): dịch riêng nhãn đó rồi ghi lại chuỗi sau khi dịch.
        /// </summary>
        private void WatchLabels(Tracked t)
        {
            List<TextElement> texts = t.Texts;
            List<string> seen = t.Seen;
            for (int i = 0; i < texts.Count; i++)
            {
                TextElement te = texts[i];
                if (te == null) continue;
                string cur = te.text;
                string last = seen[i];
                if (ReferenceEquals(cur, last) || cur == last) continue;
                UiTranslator.TranslateTree(te, force: false);
                seen[i] = te.text;
                LabelRetranslations++;
            }
        }
    }
}
