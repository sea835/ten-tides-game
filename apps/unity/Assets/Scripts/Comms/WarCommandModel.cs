using System;
using System.Collections.Generic;
using TenTides.Core.Protocol;
using TenTides.Localization;
using TenTides.Net.Schema;
using UnityEngine;

namespace TenTides.CommsView
{
    /// <summary>Điểm trên bản đồ theo toạ độ web (x, z); bản đồ chỉ huy vẽ x sang phải, z xuống dưới như web.</summary>
    public readonly struct WarPoint
    {
        public readonly double X;
        public readonly double Z;

        public WarPoint(double x, double z)
        {
            X = x;
            Z = z;
        }
    }

    /// <summary>Một lệnh đã giao (vẽ lại trên bản đồ để nhớ ai đang làm gì). TS: WarCommand.tsx dòng 14–21.</summary>
    public sealed class WarOrder
    {
        public readonly List<string> Ids = new List<string>();
        public string Kind;
        public double X;
        public double Z;
        public double R;
    }

    /// <summary>
    /// Phép đổi giữa điểm ảnh của phần tử bản đồ và toạ độ thế giới (web): bản đồ vuông, cạnh Size điểm ảnh,
    /// phủ [-Half, Half] theo cả hai trục. TS: BattleHud.tsx dòng 392–420 (viewBox cả đảo), WarCommand.tsx dòng 40–44 (u).
    /// </summary>
    public readonly struct WarMapTransform
    {
        public readonly double Half;
        public readonly float Size;

        public WarMapTransform(double half, float size)
        {
            Half = half > 0.0 ? half : 336.0;
            Size = size > 1f ? size : 1f;
        }

        /// <summary>Số điểm ảnh cho mỗi mét.</summary>
        public float PixelsPerMeter => (float)(Size / (Half * 2.0));

        /// <summary>Số mét cho mỗi điểm ảnh (u trong web) để chấm, nét theo kích thước màn hình.</summary>
        public double MetersPerPixel => Half * 2.0 / Size;

        public Vector2 ToMap(double x, double z)
        {
            float k = PixelsPerMeter;
            return new Vector2((float)((x + Half) * k), (float)((z + Half) * k));
        }

        public WarPoint ToWorld(Vector2 p)
        {
            double m = MetersPerPixel;
            return new WarPoint(p.x * m - Half, p.y * m - Half);
        }

        public float ToPixels(double meters) => (float)(meters * PixelsPerMeter);
    }

    /// <summary>Luật bản đồ chỉ huy dùng chung giữa model, controller và test.</summary>
    public static class WarCommandRules
    {
        /// <summary>Số lính một tổ (TS: war.ts dòng 751, WAR_SQUAD).</summary>
        public const int SquadSize = 5;

        /// <summary>Server nhận tối đa ngần này id một lệnh (zod: length ≤ 60).</summary>
        public const int MaxIds = 60;

        public const double MinRing = 12.0;
        public const double MaxRing = 60.0;

        /// <summary>Bán kính mặc định của lệnh "free" (TS: WarCommand.tsx dòng 108).</summary>
        public const double FreeRadius = 10.0;

        /// <summary>
        /// Chỉ người được quyền như web: người thật (không phải máy), chế độ war, đã có phe, đang trong trận hoặc chuẩn bị,
        /// còn sống (bản Unity khép bản đồ khi chết để nhường màn hồi sinh). Server kiểm lại (BattleRoom.ts dòng 505–510).
        /// TS: BattleHud.tsx dòng 1219 (war &amp;&amp; fighting), BattleRoom.ts dòng 505.
        /// </summary>
        public static bool CanCommand(IslandState state, string myId)
        {
            if (state == null || string.IsNullOrEmpty(myId) || state.players == null) return false;
            if (state.battleMode != "war") return false;
            if (!CommsUtils.IsFightingPhase(state.phase)) return false;
            if (!state.players.TryGetValue(myId, out PlayerState me) || me == null) return false;
            return !me.bot && !string.IsNullOrEmpty(me.team) && me.alive;
        }

        /// <summary>Bán kính vùng giao lệnh theo khoảng kéo chuột phải (TS: WarCommand.tsx dòng 150).</summary>
        public static double ClampRing(double dragMeters)
        {
            return Math.Max(MinRing, Math.Min(MaxRing, dragMeters));
        }

        /// <summary>
        /// Đội trưởng tổ của id: sắp người thật (theo tên id) rồi máy (theo số trong id), cứ 5 người một tổ.
        /// TS: war.ts dòng 757–770 (warSquadLeader). Trả "" nếu id không có phe.
        /// </summary>
        public static string SquadLeader(IslandState state, string id)
        {
            if (state == null || state.players == null || string.IsNullOrEmpty(id)) return "";
            if (!state.players.TryGetValue(id, out PlayerState self) || self == null || string.IsNullOrEmpty(self.team)) return "";
            string side = self.team;
            var humans = new List<string>();
            var bots = new List<string>();
            foreach (KeyValuePair<string, PlayerState> kv in state.players)
            {
                if (kv.Value == null || kv.Value.team != side) continue;
                (kv.Value.bot ? bots : humans).Add(kv.Key);
            }
            humans.Sort(StringComparer.Ordinal);
            bots.Sort((a, b) =>
            {
                int c = DigitsOf(a).CompareTo(DigitsOf(b));
                return c != 0 ? c : string.CompareOrdinal(a, b);
            });
            var order = new List<string>(humans.Count + bots.Count);
            order.AddRange(humans);
            order.AddRange(bots);
            int k = order.IndexOf(id);
            if (k < 0) return "";
            int lead = (k / SquadSize) * SquadSize;
            return lead < order.Count ? order[lead] : "";
        }

        /// <summary>Số ghép từ mọi chữ số trong chuỗi (TS: Number(s.replace(/\D/g, "")) || 0).</summary>
        public static long DigitsOf(string s)
        {
            long v = 0;
            if (string.IsNullOrEmpty(s)) return 0;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c < '0' || c > '9') continue;
                v = v * 10 + (c - '0');
                if (v > 1_000_000_000_000L) break;
            }
            return v;
        }
    }

    /// <summary>
    /// Trạng thái bản đồ chỉ huy chế độ war (không phụ thuộc UI): chọn lính, khoanh vùng, kéo vùng giao lệnh, danh sách lệnh
    /// đã giao, gửi lệnh. Mọi toạ độ là toạ độ web (như state.players). Controller đổi sự kiện chuột sang đây.
    /// TS: apps/client/src/game/battle/WarCommand.tsx (cả tệp).
    /// </summary>
    public sealed class WarCommandModel
    {
        public const string ToastPickFirst = "Chọn lính trước: kéo chuột trái khoanh vùng (A: chọn tất cả)";

        private readonly Func<WarCommandMessage, bool> _send;
        private readonly HashSet<string> _selected = new HashSet<string>(StringComparer.Ordinal);
        private readonly List<WarOrder> _orders = new List<WarOrder>();

        private bool _hasBox;
        private WarPoint _boxA;
        private WarPoint _boxB;
        private bool _hasRing;
        private WarPoint _ringA;
        private WarPoint _ringB;
        private bool _ringHold;

        public IslandState State;
        public string MyId = "";

        /// <summary>Nửa cạnh bản đồ (m): lệnh ngoài khoảng này server bỏ, nên kẹp lại ở đây.</summary>
        public double Half = 336.0;

        /// <summary>Số mét cho mỗi điểm ảnh (u): ngưỡng kéo và bán kính chọn một chấm tính theo màn hình.</summary>
        public double MetersPerPixel = 1.0;

        public string Toast { get; private set; } = "";
        public double ToastAtMs { get; private set; } = double.NegativeInfinity;

        /// <summary>Tăng mỗi khi dữ liệu vẽ đổi (chọn, lệnh, kéo) để phần tử bản đồ biết vẽ lại.</summary>
        public int Version { get; private set; }

        public IReadOnlyCollection<string> Selected => _selected;
        public IReadOnlyList<WarOrder> Orders => _orders;
        public bool HasBox => _hasBox;
        public WarPoint BoxA => _boxA;
        public WarPoint BoxB => _boxB;
        public bool HasRing => _hasRing;
        public WarPoint RingA => _ringA;
        public WarPoint RingB => _ringB;
        public bool RingHold => _ringHold;

        /// <summary>Đồng hồ cho toast (ms); test gán được.</summary>
        public Func<double> NowMs = () => Time.realtimeSinceStartupAsDouble * 1000.0;

        /// <summary>Âm báo khi gửi lệnh (web: playPing("order")).</summary>
        public Action OnOrderSent;

        public WarCommandModel(Func<WarCommandMessage, bool> send)
        {
            _send = send ?? throw new ArgumentNullException(nameof(send));
        }

        /// <summary>Quên mọi lệnh đã vẽ (web: clearOrders). Giữ nguyên lính đang chọn.</summary>
        public void ClearOrders()
        {
            if (_orders.Count == 0) return;
            _orders.Clear();
            Version++;
        }

        /// <summary>Bỏ cả lệnh, lựa chọn, khung kéo (đóng trận / rời phòng).</summary>
        public void ResetAll()
        {
            _orders.Clear();
            _selected.Clear();
            _hasBox = false;
            _hasRing = false;
            Version++;
        }

        /// <summary>Lính máy còn sống cùng phe mình, không kể mình (TS: WarCommand.tsx dòng 62–65).</summary>
        public List<KeyValuePair<string, PlayerState>> Mine()
        {
            var list = new List<KeyValuePair<string, PlayerState>>();
            if (State == null || State.players == null) return list;
            if (!State.players.TryGetValue(MyId, out PlayerState me) || me == null) return list;
            foreach (KeyValuePair<string, PlayerState> kv in State.players)
            {
                PlayerState p = kv.Value;
                if (p != null && p.bot && p.alive && p.team == me.team && kv.Key != MyId) list.Add(kv);
            }
            return list;
        }

        /// <summary>Phím A: chọn mọi lính máy phe mình (TS: WarCommand.tsx dòng 111–112).</summary>
        public void SelectAll()
        {
            _selected.Clear();
            foreach (KeyValuePair<string, PlayerState> kv in Mine()) _selected.Add(kv.Key);
            Version++;
        }

        /// <summary>Phím Q: chọn tổ của mình (TS: WarCommand.tsx dòng 113–115).</summary>
        public void SelectSquad()
        {
            string lead = WarCommandRules.SquadLeader(State, MyId);
            _selected.Clear();
            foreach (KeyValuePair<string, PlayerState> kv in Mine())
            {
                if (WarCommandRules.SquadLeader(State, kv.Key) == lead) _selected.Add(kv.Key);
            }
            Version++;
        }

        /// <summary>Phím X: thả tự do — máy tự chọn cứ điểm như cũ (TS: WarCommand.tsx dòng 116–118).</summary>
        public bool Free()
        {
            double x = 0.0, z = 0.0;
            if (State != null && State.players != null && State.players.TryGetValue(MyId, out PlayerState me) && me != null)
            {
                x = me.x;
                z = me.z;
            }
            return Send("free", new WarPoint(x, z), WarCommandRules.FreeRadius);
        }

        /// <summary>Bấm chuột: trái bắt đầu khung chọn, phải bắt đầu vùng giao lệnh (TS: WarCommand.tsx dòng 124–129).</summary>
        public void PointerDown(int button, WarPoint at, bool shift)
        {
            if (button == 0)
            {
                _hasBox = true;
                _boxA = at;
                _boxB = at;
            }
            else if (button == 1)
            {
                _hasRing = true;
                _ringA = at;
                _ringB = at;
                _ringHold = shift;
            }
            Version++;
        }

        public void PointerMove(WarPoint at)
        {
            if (!_hasBox && !_hasRing) return;
            if (_hasBox) _boxB = at;
            if (_hasRing) _ringB = at;
            Version++;
        }

        /// <summary>Nhả chuột: chọn lính (trái) hoặc giao lệnh (phải) (TS: WarCommand.tsx dòng 139–177).</summary>
        public void PointerUp(int button, WarPoint at, bool shift)
        {
            if (_hasBox && button == 0)
            {
                WarPoint a = _boxA;
                WarPoint b = at;
                var next = new HashSet<string>(shift ? _selected : (IEnumerable<string>)Array.Empty<string>(), StringComparer.Ordinal);
                double u = MetersPerPixel;
                if (Dist(a, b) < 6.0 * u)
                {
                    // Bấm một chỗ: chọn chấm gần nhất (bấm lại vào chấm đã chọn khi giữ Shift thì bỏ chọn).
                    string best = "";
                    double bestD = 10.0 * u;
                    foreach (KeyValuePair<string, PlayerState> kv in Mine())
                    {
                        double d = Math.Sqrt((kv.Value.x - a.X) * (kv.Value.x - a.X) + (kv.Value.z - a.Z) * (kv.Value.z - a.Z));
                        if (d < bestD)
                        {
                            bestD = d;
                            best = kv.Key;
                        }
                    }
                    if (best.Length > 0)
                    {
                        if (_selected.Contains(best) && shift) next.Remove(best);
                        else next.Add(best);
                    }
                }
                else
                {
                    double x0 = Math.Min(a.X, b.X), x1 = Math.Max(a.X, b.X);
                    double z0 = Math.Min(a.Z, b.Z), z1 = Math.Max(a.Z, b.Z);
                    foreach (KeyValuePair<string, PlayerState> kv in Mine())
                    {
                        PlayerState p = kv.Value;
                        if (p.x >= x0 && p.x <= x1 && p.z >= z0 && p.z <= z1) next.Add(kv.Key);
                    }
                }
                _selected.Clear();
                foreach (string id in next) _selected.Add(id);
                _hasBox = false;
                Version++;
            }

            if (_hasRing && button == 1)
            {
                double r = WarCommandRules.ClampRing(Dist(_ringA, _ringB));
                Send(_ringHold || shift ? "hold" : "attack", _ringA, r);
                _hasRing = false;
                Version++;
            }
        }

        /// <summary>Bán kính hiện thời của vùng đang kéo (để vẽ xem trước).</summary>
        public double RingPreviewRadius => WarCommandRules.ClampRing(Dist(_ringA, _ringB));

        /// <summary>
        /// Gửi lệnh cho lính đã chọn còn sống. Thành công thì bỏ chúng khỏi lệnh cũ, thêm lệnh mới (trừ "free") và báo toast.
        /// Trả false nếu không có lính, gói không hợp lệ, hoặc không gửi được. TS: WarCommand.tsx dòng 76–93.
        /// </summary>
        public bool Send(string kind, WarPoint at, double r)
        {
            var ids = new List<string>();
            if (State != null && State.players != null)
            {
                foreach (string id in _selected)
                {
                    if (State.players.TryGetValue(id, out PlayerState p) && p != null && p.alive) ids.Add(id);
                }
            }
            if (ids.Count == 0)
            {
                SetToast(Loc.Tr(ToastPickFirst));
                return false;
            }
            ids.Sort(StringComparer.Ordinal);
            if (ids.Count > WarCommandRules.MaxIds) ids.RemoveRange(WarCommandRules.MaxIds, ids.Count - WarCommandRules.MaxIds);

            var msg = new WarCommandMessage
            {
                ids = ids.ToArray(),
                kind = kind,
                x = Clamp(at.X, -Half, Half),
                z = Clamp(at.Z, -Half, Half),
                r = r,
            };
            if (!_send(msg)) return false;

            // Bỏ các lính này khỏi lệnh cũ; lệnh nào hết lính thì xoá (TS: WarCommand.tsx dòng 84–86).
            for (int i = _orders.Count - 1; i >= 0; i--)
            {
                _orders[i].Ids.RemoveAll(id => _selected.Contains(id));
                if (_orders[i].Ids.Count == 0) _orders.RemoveAt(i);
            }
            if (kind != "free")
            {
                var o = new WarOrder { Kind = kind, X = msg.x, Z = msg.z, R = r };
                o.Ids.AddRange(ids);
                _orders.Add(o);
            }
            OnOrderSent?.Invoke();
            string text = kind == "free"
                ? Loc.Tr("{0} lính: tự do tác chiến", ids.Count)
                : kind == "hold" ? Loc.Tr("{0} lính: vào nấp giữ vùng", ids.Count) : Loc.Tr("{0} lính: đánh chiếm vùng", ids.Count);
            SetToast(text);
            Version++;
            return true;
        }

        /// <summary>Số lính còn sống trong một lệnh (lệnh hết người sống thì không vẽ).</summary>
        public int AliveIn(WarOrder o)
        {
            int n = 0;
            if (State == null || State.players == null || o == null) return 0;
            for (int i = 0; i < o.Ids.Count; i++)
            {
                if (State.players.TryGetValue(o.Ids[i], out PlayerState p) && p != null && p.alive) n++;
            }
            return n;
        }

        private void SetToast(string text)
        {
            Toast = text;
            ToastAtMs = NowMs();
            Version++;
        }

        private static double Dist(WarPoint a, WarPoint b)
        {
            double dx = b.X - a.X, dz = b.Z - a.Z;
            return Math.Sqrt(dx * dx + dz * dz);
        }

        private static double Clamp(double v, double lo, double hi) => v < lo ? lo : (v > hi ? hi : v);
    }
}
