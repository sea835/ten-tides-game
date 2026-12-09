using System;
using System.Collections.Generic;
using UnityEngine;
using TenTides.StreakModels;

namespace TenTides.DestructionView
{
    public sealed class AirdropCrateRefs
    {
        public string Id;
        public GameObject Root;
        public Transform CrateGroup;
        public Transform ChuteGroup;
        public GameObject LinesGroup;
        public BoxCollider CrateCollider;
        public float ChuteOpen = 1f;
        public float SmokeAccum;
        public bool? WasLanded;
        public double LastServerY = double.NaN;
        public double LocalY;
        public double LocalFallLeft;
    }

    /// <summary>
    /// Tạo thùng thính (khớp Airdrops.tsx): thùng gỗ khung thép đai đỏ, tán dù 16 múi đỏ trắng, dây dù (hình dựng bởi
    /// StreakModelKit trong StreakModels) và BoxCollider kích hoạt khi chạm đất trên layer World.
    /// </summary>
    public sealed class AirdropModelBuilder : IDisposable
    {
        public const float CanopyHeight = 7f;
        public static readonly Vector3 CrateColliderSize = new Vector3(1.2f, 1.0f, 1.2f);
        public static readonly Vector3 CrateColliderCenter = new Vector3(0f, 0.5f, 0f);

        private readonly List<UnityEngine.Object> _ownedAssets = new List<UnityEngine.Object>();
        private bool _initialized;
        private StreakModelKit _modelKit;
        private bool _disposed;
        private int _worldLayer = -1;

        public AirdropCrateRefs Build(string id, Transform parent)
        {
            EnsureAssets();

            var root = new GameObject($"Destruction_Airdrop_{id}");
            if (_worldLayer >= 0) root.layer = _worldLayer;
            if (parent != null) root.transform.SetParent(parent, false);

            BoxCollider col = root.AddComponent<BoxCollider>();
            col.size = CrateColliderSize;
            col.center = CrateColliderCenter;
            col.enabled = false;

            var crate = new GameObject("CrateGroup").transform;
            crate.SetParent(root.transform, false);
            crate.localPosition = new Vector3(0f, 0.5f, 0f);

            var chute = new GameObject("ChuteGroup").transform;
            chute.SetParent(root.transform, false);
            chute.localPosition = new Vector3(0f, CanopyHeight, 0f);

            var lines = new GameObject("LinesGroup");
            lines.transform.SetParent(root.transform, false);

            // Hình thùng/dù/dây dựng bằng StreakModelKit (StreakModels, atlas PBR chung với UAV/TOW).
            _modelKit ??= StreakModelKit.Create(_ownedAssets);
            _modelKit.BuildAirdropInto(crate, chute, lines.transform, CanopyHeight, CrateColliderCenter.y);

            return new AirdropCrateRefs
            {
                Id = id,
                Root = root,
                CrateGroup = crate,
                ChuteGroup = chute,
                LinesGroup = lines,
                CrateCollider = col,
            };
        }

        private void EnsureAssets()
        {
            if (_initialized) return;
            _initialized = true;
            _worldLayer = LayerMask.NameToLayer("World");
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            for (int i = _ownedAssets.Count - 1; i >= 0; i--)
            {
                UnityEngine.Object obj = _ownedAssets[i];
                if (obj != null)
                {
                    if (Application.isPlaying) UnityEngine.Object.Destroy(obj);
                    else UnityEngine.Object.DestroyImmediate(obj);
                }
            }
            _ownedAssets.Clear();
        }
    }
}
