using System.Collections.Generic;
using System.Diagnostics;
using TenTides.Core.Combat;
using TenTides.Map;
using TenTides.Net;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace TenTides.Weapons.Impacts
{
    /// <summary>
    /// Bề mặt nào nhận decal máu: chỉ thế giới (địa hình, công trình, xe) được gắn rendering layer <see cref="ReceiverLayer"/>,
    /// còn lính / tay súng thì không, nên vũng và vệt không in đè lên người. Cũng dựng sẵn pool + atlas lúc nạp bản đồ
    /// thay vì ở phát trúng đầu tiên.
    /// </summary>
    public sealed partial class GoreDirector
    {
        // "Light Layer 7" (chưa ai dùng). Phải < 8: TagManager chỉ khai 8 rendering layer, bit cao hơn bị URP cắt và decal biến mất.
        public const uint ReceiverLayer = 1u << 7;

        private RoomMapLoader _loader;
        private LoadedMap _map;
        private float _mapCheckAt;
        private bool _mapPending;

        // Dựng pool + atlas dưới màn tải và gắn vật liệu sẵn để MapPrewarm vẽ thử đủ 8 decal máu (Put() gán lại khi dùng).
        private void PrewarmGore()
        {
            if (!Build()) return;
            for (int i = 0; i < 8; i++) _proj[i].material = GoreAssets.Get((GoreShape)(i / 2), i % 2 == 1);
        }

        private void MapUpdate()
        {
            if (Time.unscaledTime < _mapCheckAt) return;
            _mapCheckAt = Time.unscaledTime + 0.5f;
            if (_loader == null) _loader = FindFirstObjectByType<RoomMapLoader>();
            LoadedMap map = _loader != null ? _loader.CurrentMap : null;
            if (map != _map) { _map = map; _mapPending = map != null; return; } // chờ thêm một nhịp cho các module hình dựng xong
            if (!_mapPending) return;
            _mapPending = false;
            var sw = Stopwatch.StartNew();
            Build();
            double build = sw.Elapsed.TotalMilliseconds;
            TagReceivers();
            Debug.Log($"[Gore] chuẩn bị lúc nạp trận: pool + atlas {build:F1} ms, gắn lớp nhận decal {sw.Elapsed.TotalMilliseconds - build:F1} ms");
        }

        public static void TagReceivers()
        {
            foreach (MeshRenderer r in FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None)) Tag(r);
            foreach (Terrain t in Terrain.activeTerrains) t.renderingLayerMask |= ReceiverLayer;
        }

        private static void Tag(Renderer r)
        {
            if (r.GetComponentInParent<IRemoteSoldierAnimator>(true) != null || r.GetComponentInParent<Camera>(true) != null) return;
            r.renderingLayerMask |= ReceiverLayer;
        }

        // Vật thể sinh sau khi nạp bản đồ (xe, mảnh vỡ): gắn lớp khi máu bắn tới nó.
        private static readonly List<MeshRenderer> s_hit = new List<MeshRenderer>();

        // Mỗi giọt của vệt máu đều tới đây: dùng lại một danh sách, renderer đã gắn thì thôi (không cấp phát).
        private static void TagHit(Collider c)
        {
            if (c is TerrainCollider) return;
            c.GetComponentsInChildren(false, s_hit);
            for (int i = 0; i < s_hit.Count; i++)
                if ((s_hit[i].renderingLayerMask & ReceiverLayer) == 0) Tag(s_hit[i]);
        }
    }
}
