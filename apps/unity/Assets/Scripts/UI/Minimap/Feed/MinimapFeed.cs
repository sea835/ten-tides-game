using System.Collections.Generic;
using TenTides.Core.Protocol;
using TenTides.Map;
using TenTides.Net;
using TenTides.Net.Schema;
using TenTides.Settings;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace TenTides.UI
{
    /// <summary>
    /// Đưa dữ liệu W30 vào <see cref="HudModel"/> (TenTides.UI không thấy Net / Map): vẽ nền bản đồ dưới màn tải, đồng đội kèm hướng
    /// nhìn, tiếng súng địch, vết thương của mình, phím Tab / phóng bản đồ. Tự tạo lúc chạy nên không phải sửa cảnh.
    /// </summary>
    public sealed class MinimapFeed : MonoBehaviour
    {
        // shortcut: tầm nghe cố định cho mọi súng không giảm thanh; tính theo từng súng nếu người chơi thấy lệch với tiếng.
        private const float HearMeters = 250f;
        private const float AllyInterval = 0.1f;

        private static readonly ProfilerMarker BakeMarker = new ProfilerMarker("TT.Minimap.Bake");

        private NetClient _net;
        private HudView _hud;
        private RoomMapLoader _loader;
        private LoadedMap _bakedMap;
        private MinimapBackground _background;
        private readonly List<MinimapRect> _rects = new List<MinimapRect>(4096);
        private readonly List<UIDocument> _documents = new List<UIDocument>();
        private float _nextFind, _nextAllies, _nextDocuments, _streakUntil;
        private string _streakText;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Create()
        {
            var go = new GameObject("MinimapFeed") { hideFlags = HideFlags.HideInHierarchy };
            DontDestroyOnLoad(go);
            go.AddComponent<MinimapFeed>();
        }

        private void OnDestroy()
        {
            if (_net != null) _net.OnShotReceived -= HandleShot;
            if (_loader != null) _loader.MapLoaded -= Bake;
            DestroyTexture();
        }

        private void Find()
        {
            if (Time.unscaledTime < _nextFind) return;
            _nextFind = Time.unscaledTime + 0.25f;
            if (_net == null)
            {
                _net = FindFirstObjectByType<NetClient>();
                if (_net != null) _net.OnShotReceived += HandleShot;
            }

            if (_loader == null)
            {
                _loader = FindFirstObjectByType<RoomMapLoader>();
                if (_loader != null) _loader.MapLoaded += Bake;
            }

            if (_loader != null && _loader.CurrentMap != null && _loader.CurrentMap != _bakedMap && !_loader.IsLoading) Bake(_loader.CurrentMap);
            if (_hud == null) _hud = FindFirstObjectByType<HudView>();
        }

        private void LateUpdate()
        {
            Find();
            if (_hud == null || _net == null) return;
            HudModel m = _hud.Model;
            m.MapBackground = _background;

            HandleKeys();
            GameSettingsData settings = GameSettings.Current;
            m.MinimapNorthUp = settings.minimapNorthUp;
            m.MinimapSpan = MinimapMath.SpanFor(settings.minimapZoom, m.InVehicle);
            m.ShowAll = HudPreview.ShowAll
                || (Keyboard.current != null && Keyboard.current.tabKey.isPressed)
                || (Gamepad.current != null && Gamepad.current.selectButton.isPressed);

            if (!_net.TryGetMyServerPlayer(out PlayerState me) || me == null) return;
            m.Wounds = me.wounds;
            m.PlayerY = (float)me.y;

            if (Time.unscaledTime < _nextAllies) return;
            _nextAllies = Time.unscaledTime + AllyInterval;
            FillAllies(m, me);
            HideExternalHints(m);
        }

        private static void HandleKeys()
        {
            Keyboard kb = Keyboard.current;
            if (kb == null) return;
            int step = kb.equalsKey.wasPressedThisFrame ? 1 : kb.minusKey.wasPressedThisFrame ? -1 : 0;
            bool flip = kb.backslashKey.wasPressedThisFrame;
            if (step == 0 && !flip) return;
            GameSettings.Update((ref GameSettingsData d) =>
            {
                d.minimapZoom = Mathf.Clamp(d.minimapZoom + step, 0, MinimapMath.ZoomSpans.Length - 1);
                if (flip) d.minimapNorthUp = !d.minimapNorthUp;
            }, applyToEngine: false);
        }

        private void FillAllies(HudModel m, PlayerState me)
        {
            IslandState s = _net.Room?.State;
            m.Allies.Clear();
            if (s?.players == null || string.IsNullOrEmpty(me.team)) return;
            foreach (KeyValuePair<string, PlayerState> kv in s.players)
            {
                PlayerState p = kv.Value;
                if (p == null || !p.alive || kv.Key == _net.MyPlayerId || p.team != me.team) continue;
                m.Allies.Add(new MinimapMate
                {
                    WorldX = (float)p.x,
                    WorldZ = (float)p.z,
                    Y = (float)p.y,
                    YawRad = (float)p.rotY,
                    HasPose = true,
                    NeedsAid = BodyElement.NeedsTourniquet(p.wounds),
                });
            }

            m.MarkMinimapDirty();
        }

        /// <summary>Chỉ dùng tin "shot" máy này đã nhận; súng giảm thanh không bao giờ hiện.</summary>
        private void HandleShot(ShotMessage shot)
        {
            if (_hud == null || shot?.o == null || shot.o.Length < 3 || (shot.s ?? 0) != 0 || shot.id == _net.MyPlayerId) return;
            IslandState s = _net.Room?.State;
            if (s?.players == null || !_net.TryGetMyServerPlayer(out PlayerState me) || me == null) return;
            if (!s.players.TryGetValue(shot.id, out PlayerState shooter) || shooter == null) return;
            if (!string.IsNullOrEmpty(me.team) && shooter.team == me.team) return;
            double dx = shot.o[0] - me.x, dz = shot.o[2] - me.z;
            if (dx * dx + dz * dz > HearMeters * HearMeters) return;
            _hud.Model.AddShot(shot.id, (float)shot.o[0], (float)shot.o[2]);
        }

        /// <summary>
        /// Gợi ý bộ đàm và bảng chi viện nằm ở HUD của hệ khác: chỉ ẩn / hiện theo tên (giữ Tab, hoặc điểm chi viện vừa đổi).
        /// </summary>
        private void HideExternalHints(HudModel m)
        {
            _documents.RemoveAll(d => d == null);
            if (Time.unscaledTime >= _nextDocuments)
            {
                _nextDocuments = Time.unscaledTime + 2f;
                _documents.Clear();
                _documents.AddRange(FindObjectsByType<UIDocument>(FindObjectsSortMode.None));
            }

            foreach (UIDocument doc in _documents)
            {
                VisualElement root = doc.rootVisualElement;
                if (root == null) continue;
                UpdateGadgetPanel(root, m);
                root.Query(className: "v-talker--hint").ForEach(e => e.style.visibility = m.ShowAll ? Visibility.Visible : Visibility.Hidden);
                VisualElement points = root.Q("streak-points-box");
                if (points == null) continue;
                string text = points.Q<Label>("streak-tp-label")?.text;
                if (_streakText != null && text != _streakText) _streakUntil = Time.unscaledTime + 4f;
                _streakText = text;
                points.style.visibility = m.ShowAll || Time.unscaledTime < _streakUntil ? Visibility.Visible : Visibility.Hidden;
            }
        }

        /// <summary>Bảng khí tài (GadgetHud.uxml) theo ngữ cảnh: đang cầm, vừa đổi, vừa hồi sinh hoặc giữ Tab.</summary>
        private void UpdateGadgetPanel(VisualElement root, HudModel m)
        {
            VisualElement panel = root.Q("gadget-slots");
            if (panel == null) return;
            bool held = false;
            int sig = 0;
            for (int i = 1; i <= 2; i++)
            {
                VisualElement slot = panel.Q(i == 1 ? "gadget-slot-1" : "gadget-slot-2");
                if (slot == null) continue;
                held |= slot.ClassListContains("on");
                sig = sig * 31 + (panel.Q<Label>(i == 1 ? "gadget-slot-1-name" : "gadget-slot-2-name")?.text?.GetHashCode() ?? 0);
                sig = sig * 31 + (panel.Q<Label>(i == 1 ? "gadget-slot-1-count" : "gadget-slot-2-count")?.text?.GetHashCode() ?? 0);
            }

            HudContext c = _hud.Context;
            c.UpdateGadget(m.Clock, m.ShowAll, m.IsAlive, held, sig);
            panel.style.visibility = c.Gadget ? Visibility.Visible : Visibility.Hidden;
            Label hint = panel.Q<Label>("gadget-hint-label");
            if (hint != null) hint.style.visibility = c.GadgetHint ? Visibility.Visible : Visibility.Hidden;
        }

        // ---------------------------------------------------------------- nền bản đồ

        private void Bake(LoadedMap map)
        {
            if (map?.TerrainData == null || map.Terrain == null || map.Meta == null) return;
            using var mark = BakeMarker.Auto();
            _bakedMap = map;
            DestroyTexture();

            TerrainData data = map.TerrainData;
            Vector3 origin = map.Terrain.transform.position, size = data.size;
            int res = data.heightmapResolution;
            float[,] heights = data.GetHeights(0, 0, res, res);
            // web x = −Unity x.
            float Height(float x, float z)
            {
                float fx = Mathf.Clamp01((-x - origin.x) / size.x) * (res - 1), fz = Mathf.Clamp01((z - origin.z) / size.z) * (res - 1);
                int ix = Mathf.Min((int)fx, res - 2), iz = Mathf.Min((int)fz, res - 2);
                float u = fx - ix, v = fz - iz;
                return origin.y + size.y * Mathf.Lerp(
                    Mathf.Lerp(heights[iz, ix], heights[iz, ix + 1], u), Mathf.Lerp(heights[iz + 1, ix], heights[iz + 1, ix + 1], u), v);
            }

            float half = map.Meta.half > 0f ? map.Meta.half : 512f;
            CollectRects(map.Placements?.boxes, _rects);
            int side = MinimapRaster.MaxSize;
            Color32[] top = MinimapRaster.Bake(side, half, Height, map.Meta.seaLevel, GroundColor(map.Meta.biome), _rects);

            // Texture2D đếm hàng từ dưới lên.
            var flipped = new Color32[top.Length];
            for (int row = 0; row < side; row++) System.Array.Copy(top, row * side, flipped, (side - 1 - row) * side, side);
            var texture = new Texture2D(side, side, TextureFormat.RGBA32, true) { name = "minimap", wrapMode = TextureWrapMode.Clamp };
            texture.SetPixels32(flipped);
            texture.Apply(true, true);
            _background = new MinimapBackground { Texture = texture, Half = half, Height = Height };
        }

        private static void CollectRects(BoxPlacement[] boxes, List<MinimapRect> into)
        {
            into.Clear();
            if (boxes == null) return;
            foreach (BoxPlacement b in boxes)
            {
                if (b == null || !TryShape(b, out MinimapShape shape)) continue;
                into.Add(new MinimapRect { X = b.x, Z = b.z, W = b.w, D = b.d, Rot = b.rot, Shape = shape });
            }
        }

        private static bool TryShape(BoxPlacement b, out MinimapShape shape)
        {
            shape = MinimapShape.Block;
            if (b.mat == "road") shape = MinimapShape.Road;
            else if (b.deck) shape = MinimapShape.Bridge;
            else if (b.part == "roof") shape = MinimapShape.Roof;
            else if (b.part == "floor" || b.part == "base") shape = MinimapShape.Floor;
            else if (b.part == "wall") shape = MinimapShape.Wall;
            else if (b.mat == "sandbag") shape = MinimapShape.Sandbag;
            else if (b.mat == "fence" || !b.solid || b.h < 1f || b.w * b.d < 1.5f) return false; // vụn vặt chỉ làm rối bản đồ
            return true;
        }

        private static Color GroundColor(string biome)
        {
            switch (biome)
            {
                case "jungle": return new Color32(88, 98, 80, 255);
                case "mud": return new Color32(106, 98, 86, 255);
                case "snow": return new Color32(158, 162, 166, 255);
                case "desert": return new Color32(148, 138, 118, 255);
                default: return new Color32(98, 106, 86, 255);
            }
        }

        private void DestroyTexture()
        {
            if (_background?.Texture != null) Destroy(_background.Texture);
            _background = null;
        }
    }
}
