using System;
using System.Collections.Generic;
using TenTides.Core;
using TenTides.Core.Combat;
using TenTides.Core.Fire;
using TenTides.Map;
using TenTides.Net;
using TenTides.Net.Schema;
using UnityEngine;

namespace TenTides.Weapons
{
    /// <summary>
    /// Thực thi IShotWorld bằng Physics.Raycast trên Terrain + collider hộp (BoxColliderRef → chỉ số hộp, layer World),
    /// đồng thời xây dựng danh sách ShotTarget từ NetClient/RemotePlayers cho FireShot/FireTrace.
    /// Không cấp phát bộ nhớ mỗi phát bắn.
    /// </summary>
    public sealed class UnityShotWorld : IShotWorld
    {
        private readonly RaycastHit[] _hits = new RaycastHit[16];
        private readonly List<ShotTarget> _enemiesBuffer = new List<ShotTarget>(64);
        private readonly Dictionary<string, ShotTarget> _targetPool = new Dictionary<string, ShotTarget>(64, StringComparer.Ordinal);
        private readonly Transform _ignoredLocalRoot;
        private readonly Transform _remotePlayersRoot;
        private readonly int _worldMask;
        private readonly int _worldLayer;

        private LoadedMap _boundMap;
        private BoxIndex _boxIndex;

        public BoxIndex Boxes => _boxIndex;
        public int WorldMask => _worldMask;

        public UnityShotWorld(Transform ignoredLocalRoot = null, Transform remotePlayersRoot = null)
        {
            _ignoredLocalRoot = ignoredLocalRoot;
            _remotePlayersRoot = remotePlayersRoot;

            // Terrain nằm trên layer Default (0) nên mask phải gồm cả 0; collider không phải địa hình trên layer 0 bị bỏ qua
            // trong Cast (xem IsShotBlocker), để không chặn đạn khác với server.
            _worldLayer = LayerMask.NameToLayer("World");
            _worldMask = (1 << 0) | (_worldLayer >= 0 ? (1 << _worldLayer) : 0);
        }

        public void SyncMap(LoadedMap map)
        {
            if (_boundMap == map)
            {
                return;
            }

            _boundMap = map;
            if (map?.Placements?.boxes == null || map.Placements.boxes.Length == 0)
            {
                _boxIndex = null;
                return;
            }

            BoxPlacement[] src = map.Placements.boxes;
            var list = new List<BattleBox>(src.Length);
            for (int i = 0; i < src.Length; i++)
            {
                BoxPlacement b = src[i];
                if (!Enum.TryParse<BoxMat>(b.mat, true, out BoxMat mat))
                {
                    mat = BoxMat.Concrete;
                }
                list.Add(new BattleBox
                {
                    X = b.x,
                    Y = b.y,
                    Z = b.z,
                    W = b.w,
                    H = b.h,
                    D = b.d,
                    Rot = b.rot,
                    Pitch = b.pitch,
                    Mat = mat,
                    Solid = b.solid,
                });
            }

            _boxIndex = TenTides.Core.Combat.Boxes.BuildIndex(list);
        }

        public ShotCast? Cast(V3 o, V3 d, double max)
        {
            if (max <= 0.0)
            {
                return null;
            }

            Vector3 uOrigin = new Vector3((float)-o.X, (float)o.Y, (float)o.Z);
            Vector3 uDir = new Vector3((float)-d.X, (float)d.Y, (float)d.Z);
            float sqr = uDir.sqrMagnitude;
            if (sqr < 1e-12f)
            {
                return null;
            }
            uDir /= Mathf.Sqrt(sqr);

            int count = Physics.RaycastNonAlloc(uOrigin, uDir, _hits, (float)max, _worldMask, QueryTriggerInteraction.Ignore);
            if (count <= 0)
            {
                return null;
            }

            int bestIdx = -1;
            float bestDist = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                Collider col = _hits[i].collider;
                if (col == null || ShouldIgnoreCollider(col) || !IsShotBlocker(col))
                {
                    continue;
                }
                if (_hits[i].distance < bestDist)
                {
                    bestDist = _hits[i].distance;
                    bestIdx = i;
                }
            }

            if (bestIdx < 0)
            {
                return null;
            }

            RaycastHit hit = _hits[bestIdx];
            int boxIdx = -1;
            if (_boundMap != null && _boundMap.TryGetBoxIndex(hit.collider, out int mapped))
            {
                boxIdx = mapped;
            }
            else if (hit.collider.TryGetComponent(out BoxColliderRef bref))
            {
                boxIdx = bref.BoxIndex;
            }

            Vector3 n = hit.normal;
            return new ShotCast(hit.distance, new V3(-n.x, n.y, n.z), boxIdx);
        }

        /// <summary>
        /// Thu thập danh sách mục tiêu địch vào bộ đệm tái sử dụng (không cấp phát mỗi khung).
        /// </summary>
        public IReadOnlyList<ShotTarget> CollectEnemies(NetClient netClient, string myId, string myTeam)
        {
            _enemiesBuffer.Clear();
            IslandState state = netClient?.Room?.State;
            if (state?.players == null)
            {
                return _enemiesBuffer;
            }

            foreach (KeyValuePair<string, PlayerState> kv in state.players)
            {
                string id = kv.Key;
                PlayerState p = kv.Value;
                if (p == null || !p.alive || id == myId)
                {
                    continue;
                }
                if (!string.IsNullOrEmpty(myTeam) && p.team == myTeam)
                {
                    continue;
                }

                if (!_targetPool.TryGetValue(id, out ShotTarget target))
                {
                    target = new ShotTarget { Id = id, Pose = new BodyPose() };
                    _targetPool[id] = target;
                }

                double x = p.x, y = p.y, z = p.z, rotY = p.rotY;
                if (netClient.TrySamplePlayer(id, out NetPose pose))
                {
                    x = pose.x;
                    y = pose.y;
                    z = pose.z;
                    rotY = pose.rotY;
                }

                target.Alive = true;
                target.Team = p.team ?? "";
                target.Pose.X = x;
                target.Pose.Y = y;
                target.Pose.Z = z;
                target.Pose.RotY = rotY;
                target.Pose.Crouch = p.crouching;
                target.Pose.Prone = p.prone;
                target.Pose.Lean = p.lean;
                _enemiesBuffer.Add(target);
            }

            return _enemiesBuffer;
        }

        /// <summary>Chỉ địa hình và hộp / thân cây (layer World) chặn đạn, đúng như các tường server dò (BattleRoom.shootRays).</summary>
        private bool IsShotBlocker(Collider col)
        {
            return col is TerrainCollider || col.gameObject.layer == _worldLayer;
        }

        private bool ShouldIgnoreCollider(Collider col)
        {
            Transform t = col.transform;
            if (_ignoredLocalRoot != null && (t == _ignoredLocalRoot || t.IsChildOf(_ignoredLocalRoot)))
            {
                return true;
            }
            if (_remotePlayersRoot != null && t.IsChildOf(_remotePlayersRoot))
            {
                return true;
            }
            return false;
        }
    }
}
