using System;
using System.Collections.Generic;
using TenTides.Core;
using TenTides.Core.Comms;
using TenTides.Core.Protocol;
using TenTides.Map;
using TenTides.Net;
using TenTides.Net.Schema;
using TenTides.Weapons;
using UnityEngine;

namespace TenTides.CommsView
{
    /// <summary>
    /// Quản lý các dấu ping trong thế giới: cập nhật PingBoard (hết hạn, bám theo địch sống),
    /// dò tia đặt dấu theo ngữ cảnh (Targeting.Probe) và chiếu vị trí 3D sang toạ độ màn hình
    /// (kẹp mép kèm mũi tên khi ở sau/ngoài khung nhìn, hiện xuyên tường như bản web).
    /// </summary>
    public sealed class CommsWorld : MonoBehaviour
    {
        private const int DefaultWorldLayerMask = 1 << 0;

        [Header("References")]
        [SerializeField] private NetClient netClient;
        [SerializeField] private RoomMapLoader roomMapLoader;
        [SerializeField] private WeaponDatabase weaponDatabase;

        private readonly PingBoard _board = new PingBoard();
        private readonly CommsState _commsStateCache = new CommsState();
        private readonly RaycastHit[] _rayHits = new RaycastHit[16];
        private int _worldMask = DefaultWorldLayerMask;
        private Func<double, double, double> _cachedHeightFn;
        private LoadedMap _cachedMap;

        public PingBoard Board => _board;
        public int ActivePingCount => _board.Pings.Count;

        private void Awake()
        {
            if (netClient == null) netClient = FindFirstObjectByType<NetClient>();
            if (roomMapLoader == null) roomMapLoader = FindFirstObjectByType<RoomMapLoader>();
            int worldLayer = LayerMask.NameToLayer("World");
            _worldMask = DefaultWorldLayerMask | (worldLayer >= 0 ? (1 << worldLayer) : 0);
        }

        public void SetReferences(NetClient net, RoomMapLoader loader, WeaponDatabase db = null)
        {
            netClient = net;
            roomMapLoader = loader;
            if (db != null) weaponDatabase = db;
        }

        public void AddPing(PingBroadcast broadcast, string myId, double nowMs)
        {
            if (broadcast == null) return;
            _board.Add(broadcast, myId ?? "", nowMs);
        }

        public void ClearPings()
        {
            _board.Pings.Clear();
        }

        /// <summary>
        /// Dò tia từ camera để tạo PingMessage theo ngữ cảnh (địch / đồ dưới đất / chỗ trống).
        /// Có thể truyền physicsT và heightAt trực tiếp để kiểm thử trong EditMode.
        /// </summary>
        public PingMessage ProbePing(
            IslandState state,
            string myId,
            Camera cam,
            bool inVehicle,
            double? overridePhysicsT = null,
            Func<double, double, double> overrideHeightAt = null,
            Transform ignoreRoot = null)
        {
            if (cam == null) return null;
            return ProbePingFromRay(
                state,
                myId,
                cam.transform.position,
                cam.transform.forward,
                inVehicle,
                overridePhysicsT,
                overrideHeightAt,
                ignoreRoot);
        }

        public PingMessage ProbePingFromRay(
            IslandState state,
            string myId,
            Vector3 unityCamPos,
            Vector3 unityCamDir,
            bool inVehicle,
            double? overridePhysicsT = null,
            Func<double, double, double> overrideHeightAt = null,
            Transform ignoreRoot = null)
        {
            CommsUtils.BuildCommsState(state, _commsStateCache);
            V3 camWeb = CommsUtils.UnityToWebV3(unityCamPos);
            Vector3 normDir = unityCamDir.sqrMagnitude > 1e-8f ? unityCamDir.normalized : Vector3.forward;
            V3 dirWeb = CommsUtils.UnityDirToWebV3(normDir);

            double? physicsT = overridePhysicsT;
            if (!physicsT.HasValue)
            {
                float skip = inVehicle ? 6f : 0.3f;
                Vector3 rayOrigin = unityCamPos + normDir * skip;
                int count = Physics.RaycastNonAlloc(rayOrigin, normDir, _rayHits, (float)CommsRules.PingRange, _worldMask, QueryTriggerInteraction.Ignore);
                float bestDist = float.PositiveInfinity;
                for (int i = 0; i < count; i++)
                {
                    RaycastHit h = _rayHits[i];
                    if (h.collider == null) continue;
                    if (ignoreRoot != null && h.collider.transform.IsChildOf(ignoreRoot)) continue;
                    if (h.distance < bestDist) bestDist = h.distance;
                }
                if (!float.IsInfinity(bestDist))
                {
                    physicsT = bestDist;
                }
            }

            Func<double, double, double> heightAt = overrideHeightAt ?? GetHeightLookup();
            PingMessage msg = Targeting.Probe(_commsStateCache, myId ?? "", camWeb, dirWeb, inVehicle, physicsT, heightAt);
            if (msg != null)
            {
                if (string.IsNullOrEmpty(msg.target)) msg.target = null;
                if (string.IsNullOrEmpty(msg.item)) msg.item = null;
            }
            return msg;
        }

        /// <summary>
        /// Cập nhật các dấu đang sống và chiếu ra toạ độ màn hình cho HUD (hiển thị xuyên tường).
        /// </summary>
        public void StepMarkers(
            IslandState state,
            string myId,
            Camera cam,
            float screenWidth,
            float screenHeight,
            Vector3 localUnityPos,
            double nowMs,
            List<PingMarkerHudItem> dest)
        {
            dest.Clear();
            // Delegate dựng một lần, state đi qua trường (lambda bắt `state` cũ cấp phát closure + delegate mỗi khung).
            _stepState = state;
            _resolveBody ??= ResolveStepBody;
            _board.Update(nowMs, _resolveBody);
            _stepState = null;

            if (_board.Pings.Count == 0) return;

            V3 localWeb = CommsUtils.UnityToWebV3(localUnityPos);
            WeaponTables tables = weaponDatabase != null ? weaponDatabase.Tables : CommsUtils.DefaultTables;
            float w = screenWidth > 1f ? screenWidth : 1920f;
            float h = screenHeight > 1f ? screenHeight : 1080f;

            int count = Math.Min(_board.Pings.Count, CommsRules.MarkerPool);
            for (int i = 0; i < count; i++)
            {
                PingMarker p = _board.Pings[i];
                double yOffset = (p.Kind == "enemy" || p.Kind == "spotted") ? 2.3 : 0.6;
                Vector3 worldPos = NetClient.WebToUnityPosition(p.X, p.Y + yOffset, p.Z);

                float px = w * 0.5f;
                float py = h * 0.5f;
                bool edge = false;
                float arrowRad = 0f;

                if (cam != null)
                {
                    Vector3 vp = cam.WorldToViewportPoint(worldPos);
                    double nx = vp.x * 2.0 - 1.0;
                    double ny = vp.y * 2.0 - 1.0;
                    bool behind = vp.z < 0f;
                    (double cx, double cy, bool isEdge, double aRad) = MarkerScreen.Clamp(nx, ny, behind);
                    (double sx, double sy) = MarkerScreen.ToPixels(cx, cy, w, h);
                    px = (float)sx;
                    py = (float)sy;
                    edge = isEdge;
                    arrowRad = (float)aRad;
                }

                int dist = (int)MarkerScreen.DistanceLabel(p.X, p.Y, p.Z, localWeb.X, localWeb.Y, localWeb.Z);
                _labelTables = tables;
                _lootLabel ??= LootLabelForStep;
                string baseText = PingRules.PingText(p.Kind, p.Item, _lootLabel);
                string label = p.Mine || string.IsNullOrEmpty(p.Name) ? baseText : $"{baseText} · {p.Name}";

                dest.Add(new PingMarkerHudItem
                {
                    Key = p.Key,
                    Kind = p.Kind,
                    Text = label,
                    DistanceMeters = dist,
                    ScreenX = px,
                    ScreenY = py,
                    Edge = edge,
                    ArrowRad = arrowRad,
                    Mine = p.Mine,
                });
            }
        }

        private IslandState _stepState;
        private Func<string, BodyAt> _resolveBody;

        private BodyAt ResolveStepBody(string targetId) => ResolveBody(_stepState, targetId);

        // Nhãn vật phẩm cho ping: delegate dùng lại, bảng súng qua trường (lambda bắt `tables` cũ làm C# cấp phát closure ngay đầu
        // StepMarkers, kể cả khi không có dấu nào).
        private WeaponTables _labelTables;
        private Func<string, string> _lootLabel;

        private string LootLabelForStep(string itemId) => CommsUtils.LootLabel(itemId, _labelTables);

        private BodyAt ResolveBody(IslandState state, string targetId)
        {
            if (state?.players == null || string.IsNullOrEmpty(targetId)) return null;
            if (!state.players.TryGetValue(targetId, out PlayerState p) || p == null) return null;

            double x = p.x;
            double y = p.y;
            double z = p.z;
            if (netClient != null && netClient.TrySamplePlayer(targetId, out NetPose pose))
            {
                x = pose.x;
                y = pose.y;
                z = pose.z;
            }

            return new BodyAt { Alive = p.alive, X = x, Y = y, Z = z };
        }

        private Func<double, double, double> GetHeightLookup()
        {
            LoadedMap cur = roomMapLoader != null ? roomMapLoader.CurrentMap : null;
            if (_cachedHeightFn == null || _cachedMap != cur)
            {
                _cachedMap = cur;
                _cachedHeightFn = CommsUtils.BuildHeightLookup(roomMapLoader);
            }
            return _cachedHeightFn;
        }
    }
}
