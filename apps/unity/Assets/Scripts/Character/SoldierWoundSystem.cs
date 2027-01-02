using System.Collections.Generic;
using System.Globalization;
using Colyseus;
using TenTides.Core.Combat;
using TenTides.Core.Protocol;
using TenTides.Net;
using TenTides.Net.Schema;
using TenTides.Settings;
using TenTides.Weapons;
using TenTides.Weapons.Impacts;
using UnityEngine;

namespace TenTides.Character
{
    /// <summary>
    /// Điều phối vết thương trên người (W30): nghe tin `wound` và bit <c>PlayerState.wounds</c>, đẩy mảng vết cho shader,
    /// chi rơi (≤ 8, tan sau 30 s), máu trên tay áo góc 1 của mình. Chạy sau hoạt ảnh.
    /// </summary>
    [DefaultExecutionOrder(200)]
    public sealed class SoldierWoundSystem : MonoBehaviour
    {
        public const int MaxSevered = 8;
        public const float SeveredSeconds = 30f;
        private static readonly int WoundsId = Shader.PropertyToID("_TTWounds");

        private sealed class Seen
        {
            public GameObject Go;
            public SoldierWounds Wounds;
            public int Bits;
            public bool Alive, Self;
        }

        private struct Piece { public GameObject Go; public float Die; }

        private readonly Vector4[] _buffer = new Vector4[WoundMarks.VectorCount];
        private readonly Dictionary<string, Seen> _seen = new Dictionary<string, Seen>(128);
        private readonly List<SoldierWounds> _wounded = new List<SoldierWounds>(128);
        private readonly Stack<int> _free = new Stack<int>(WoundMarks.SoldierSlots);
        private readonly SoldierWounds[] _owner = new SoldierWounds[WoundMarks.SoldierSlots];
        private readonly Queue<Piece> _pieces = new Queue<Piece>(MaxSevered + 1);
        private readonly List<(GameObject go, string spec, float at)> _previews = new List<(GameObject, string, float)>();

        private NetClient _net;
        private Room<IslandState> _room;
        private System.Action _unbind;
        private float _nextFind, _nextWrap;

        private WeaponViewModel _view;
        private WeaponFxPool _fx;
        private Transform _armsRoot;
        private SkinnedMeshRenderer _armsSmr;
        private readonly float[] _fpBorn = { -1f, -1f };
        private bool _fpHid;
        private static readonly string[] LeftArm = BuildLeftArm();

        public static SoldierWoundSystem Instance { get; private set; }

        private static string[] BuildLeftArm()
        {
            var n = new List<string> { "upper_L", "fore_L", "hand_L" };
            foreach (string f in new[] { "thumb", "index", "middle", "ring", "pinky" })
                for (int j = 1; j <= 3; j++) n.Add(f + "_0" + j + "_L");
            return n.ToArray();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (Instance != null) return;
            var go = new GameObject("SoldierWoundSystem");
            DontDestroyOnLoad(go);
            go.AddComponent<SoldierWoundSystem>();
        }

        private void Awake()
        {
            Instance = this;
            // Ô cuối dành cho tay góc 1.
            for (int i = WoundMarks.SoldierSlots - 2; i >= 0; i--) _free.Push(i);
            Shader.SetGlobalVectorArray(WoundsId, _buffer); // cỡ mảng toàn cục bị chốt ở lần đặt đầu
        }

        private void OnEnable()
        {
            GoreBus.Body += OnBody;
            GoreBus.Preview += OnPreview;
        }

        private void OnDisable()
        {
            GoreBus.Body -= OnBody;
            GoreBus.Preview -= OnPreview;
            Unbind();
        }

        private void Unbind()
        {
            _unbind?.Invoke();
            _unbind = null;
            _room = null;
        }

        private void Bind()
        {
            if (_net == null)
            {
                if (Time.unscaledTime < _nextFind) return;
                _nextFind = Time.unscaledTime + 1f;
                _net = FindFirstObjectByType<NetClient>();
                if (_net == null) return;
            }
            if (ReferenceEquals(_net.Room, _room)) return;
            Unbind();
            _room = _net.Room;
            _seen.Clear();
            if (_room != null)
                _unbind = _room.OnMessage<WoundMessage>(ServerMessageNames.Wound, OnWound);
        }

        private void OnBody(string id, object soldier, int bits, bool alive, bool isSelf)
        {
            var go = soldier as GameObject;
            if (go == null) return;
            if (!_seen.TryGetValue(id, out Seen s) || s.Go != go)
            {
                _seen[id] = s = new Seen { Go = go, Bits = bits, Alive = alive, Self = isSelf }; // thấy lần đầu: không ném chi
                if ((bits & WoundMarks.LostMask) != 0) Track(s);
                if (s.Wounds != null) s.Wounds.Alive = alive;
                return;
            }

            if (!s.Alive && alive && s.Wounds != null)
            {
                s.Wounds.ClearMarks();
                s.Wounds.ApplyLost(0, false);
            }
            // Xác giữ nguyên chi đã mất kể cả khi server xoá bit lúc chết.
            if (!alive) bits |= s.Bits & WoundMarks.LostMask;
            int fresh = bits & ~s.Bits & WoundMarks.LostMask;
            s.Bits = bits;
            s.Alive = alive;
            if (fresh != 0) Track(s);
            if (s.Wounds == null) return;
            s.Wounds.Alive = alive;
            if (fresh != 0) Sever(s.Wounds, fresh);
        }

        private SoldierWounds Track(Seen s)
        {
            if (s.Wounds == null) s.Wounds = Track(s.Go);
            return s.Wounds;
        }

        private SoldierWounds Track(GameObject go)
        {
            SoldierWounds w = SoldierWounds.For(go);
            if (w != null && !_wounded.Contains(w))
            {
                _wounded.Add(w);
                Wrap(w);
            }
            return w;
        }

        private static void Wrap(SoldierWounds w)
        {
            Renderer[] rs = w.Renderers();
            for (int i = 0; i < rs.Length; i++) SoldierWoundMaterials.Wrap(rs[i]);
        }

        private void OnWound(WoundMessage m)
        {
            if (m == null || m.p == null || m.p.Length < 3 || m.d == null || m.d.Length < 3) return;
            if (_room?.State?.players == null || !_room.State.players.TryGetValue(m.id, out PlayerState p) || p == null) return;
            bool self = m.id == _net.MyPlayerId;
            if (!_seen.TryGetValue(m.id, out Seen s) || s.Go == null)
            {
                if (!self) return;
                // Góc 1: thân mình đang ẩn nên chưa từng được báo.
                RemotePlayers players = FindFirstObjectByType<RemotePlayers>();
                GameObject body = players != null ? players.SelfBody : null;
                if (body == null) return;
                _seen[m.id] = s = new Seen { Go = body, Bits = p.wounds, Alive = p.alive, Self = true };
            }

            SoldierWounds w = Track(s);
            if (w == null) return;
            // Người đó ở máy này lệch vài chục cm (nội suy): lấy điểm trúng tương đối với chỗ server đặt họ.
            Transform t = s.Go.transform;
            Quaternion fix = t.rotation * Quaternion.Inverse(NetClient.WebToUnityRotation(p.rotY));
            Vector3 hit = t.position + fix * (NetClient.WebToUnityPosition(m.p[0], m.p[1], m.p[2]) - NetClient.WebToUnityPosition(p.x, p.y, p.z));
            Vector3 dir = fix * NetClient.WebToUnityPosition(m.d[0], m.d[1], m.d[2]);
            bool armored = m.a == 1;
            Vector3 mark = w.Add(m.z, m.s, hit, dir, armored, m.n / 60f, Time.time);
            if (armored && !self)
            {
                if (_fx == null) _fx = FindFirstObjectByType<WeaponFxPool>();
                if (_fx != null) _fx.SpawnClothPuff(mark, -dir);
            }
        }

        private void Sever(SoldierWounds w, int fresh)
        {
            if (GameSettings.Current.limbLossHidden || GoreBus.Reduced || !w.isActiveAndEnabled) return;
            for (int i = 0; i < 4; i++)
            {
                if ((fresh & WoundMarks.LimbBit[i]) == 0) continue;
                _pieces.Enqueue(new Piece { Go = SoldierStump.Severed(w, i, true), Die = Time.time + SeveredSeconds });
                while (_pieces.Count > MaxSevered) Kill(_pieces.Dequeue().Go);
            }
        }

        private static void Kill(GameObject go)
        {
            if (go != null) Destroy(go);
        }

        private void OnPreview(object soldier, string spec)
        {
            if (soldier is GameObject go) _previews.Add((go, spec, Time.time + 1.5f)); // chờ tư thế ổn định
        }

        /// <summary>
        /// "vùng,bên,tuổi[;...]": vùng head|neck|chest|stomach|arm|leg (thêm * = giáp chặn), lostarm|lostleg, severarm|severleg
        /// (mất chi và ném chi rơi), tq (garô trên mỏm), "trail,mức" (vệt giọt 1–3 chạy ra sau bên phải lính).
        /// </summary>
        public void ApplyPreview(GameObject go, string spec)
        {
            SoldierWounds w = Track(go);
            if (w == null) return;
            int lost = w.Lost, sever = 0;
            bool tourniquet = w.Tourniquet; // cờ -tt-wounds tới sau không được gỡ garô đã đặt
            foreach (string one in spec.Split(';'))
            {
                string[] a = one.Split(',');
                string zone = a[0].Trim().TrimEnd('*');
                int side = a.Length > 1 && int.TryParse(a[1], out int sd) ? sd : 0;
                float age = a.Length > 2 && float.TryParse(a[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float f) ? f : 0f;
                if (zone == "tq") { tourniquet = true; continue; }
                if (zone == "trail") { PreviewTrail(go.transform, Mathf.Clamp(side, 1, 3)); continue; }
                if (zone.StartsWith("lost") || zone.StartsWith("sever"))
                {
                    int bit = zone.EndsWith("arm") ? (side < 0 ? WoundState.Bits.LostArmL : WoundState.Bits.LostArmR)
                        : side < 0 ? WoundState.Bits.LostLegL : WoundState.Bits.LostLegR;
                    lost |= bit;
                    if (zone.StartsWith("sever")) sever |= bit;
                    continue;
                }
                bool armored = a[0].Trim().EndsWith("*");
                WoundMarks.Segment[] segs = WoundMarks.SegmentsFor(zone, side);
                WoundMarks.Segment s = segs[zone == "chest" ? segs.Length - 1 : 0];
                Vector3 from = w.Rig.GetBone(s.A).position;
                Vector3 to = s.B >= 0 ? w.Rig.GetBone(s.B).position : from + Vector3.up * 0.2f;
                // Giáp ở ngực chụp cao hơn cho khỏi bị súng đang cầm che.
                w.Add(zone, side, Vector3.Lerp(from, to, armored && zone == "chest" ? 0.7f : 0.5f), -go.transform.forward, armored, 0.8f, Time.time - age);
            }
            if (sever != 0) Sever(w, sever); // trước ApplyLost: xương còn nguyên cỡ
            w.ApplyLost(lost, !GoreBus.Reduced, tourniquet);
        }

        private static void PreviewTrail(Transform t, int level)
        {
            GoreDirector gore = GoreDirector.Ensure();
            if (gore == null) return;
            // Ra sau, giữa hai lính: đất trước chân lính đứng gần camera nằm ngoài khung hình.
            for (int i = 0; i < 8; i++)
                gore.TrailSpot(t.position - t.forward * (i * GoreMath.TrailStep) + t.right * (0.55f + Random.Range(-0.08f, 0.08f)) + Vector3.up * 0.3f,
                    GoreMath.TrailSize(Random.value, level));
        }

        private void LateUpdate()
        {
            Bind();
            float now = Time.time;
            // Đúng thứ tự gửi: "sever" của -tt-wound phải chạy trước "lost" của -tt-wounds, lúc xương còn nguyên cỡ.
            while (_previews.Count > 0 && now >= _previews[0].at)
            {
                if (_previews[0].go != null) ApplyPreview(_previews[0].go, _previews[0].spec);
                _previews.RemoveAt(0);
            }

            GameSettingsData settings = GameSettings.Current;
            bool reduced = GoreBus.Reduced, hideLimbs = settings.limbLossHidden;
            bool rewrap = now >= _nextWrap; // đổi phe / trang phục đặt lại vật liệu gốc
            if (rewrap) _nextWrap = now + 0.5f;

            for (int i = _wounded.Count - 1; i >= 0; i--)
            {
                SoldierWounds w = _wounded[i];
                if (w == null) { _wounded.RemoveAt(i); continue; }
                if (!w.isActiveAndEnabled) continue;
                if (rewrap) Wrap(w);
                if (w.Count == 0 && w.Lost == 0 && w.Slot < 0) continue; // đã có ô thì ghi cả khi rỗng: không để giá trị cũ
                if (w.Slot < 0)
                {
                    if (_free.Count == 0) continue;
                    w.Slot = _free.Pop();
                    _owner[w.Slot] = w;
                }
                w.Write(_buffer, now, reduced);
            }

            // Bit mất chi: đặt lại mỗi khung vì hoạt ảnh chạy trước đó. Lính mẫu -tt-wound không có trong _seen, tự giữ.
            foreach (KeyValuePair<string, Seen> kv in _seen)
            {
                SoldierWounds w = kv.Value.Wounds;
                if (w != null && w.isActiveAndEnabled) w.ApplyLost(hideLimbs ? 0 : kv.Value.Bits, !reduced, (kv.Value.Bits & WoundState.Bits.Tourniquet) != 0);
            }

            for (int i = 0; i < _owner.Length; i++)
            {
                if (ReferenceEquals(_owner[i], null) || _owner[i] != null) continue;
                _owner[i] = null;
                _free.Push(i);
            }

            bool arms = FirstPerson(now, reduced, hideLimbs, rewrap);
            if (_wounded.Count > 0 || arms) Shader.SetGlobalVectorArray(WoundsId, _buffer);

            while (_pieces.Count > 0 && (_pieces.Peek().Go == null || now >= _pieces.Peek().Die)) Kill(_pieces.Dequeue().Go);
            foreach (Piece p in _pieces)
                if (p.Go != null && p.Die - now < 1f) p.Go.transform.localScale = Vector3.one * Mathf.Max(0.01f, p.Die - now);
        }

        /// <summary>Máu trên tay áo mình khi tay bị thương; mất tay trái thì tay trái biến mất.</summary>
        private bool FirstPerson(float now, bool reduced, bool hideLimbs, bool rewrap)
        {
            int bits = 0;
            if (_room?.State?.players != null && !string.IsNullOrEmpty(_net.MyPlayerId)
                && _room.State.players.TryGetValue(_net.MyPlayerId, out PlayerState me) && me != null) bits = me.wounds;

            if (bits == 0 && _fpBorn[0] < 0f && _fpBorn[1] < 0f && !_fpHid) return false;
            if (_view == null) _view = FindFirstObjectByType<WeaponViewModel>();
            ViewArmsRig rig = _view != null ? _view.ArmsRig : null;
            if (rig == null || rig.Root == null) return false;
            if (_armsRoot != rig.Root.transform)
            {
                _armsRoot = rig.Root.transform;
                _armsSmr = rig.Root.GetComponentInChildren<SkinnedMeshRenderer>(true);
                rewrap = true;
            }
            if (_armsSmr == null) return false;

            const int slot = WoundMarks.SoldierSlots - 1;
            int at = slot * WoundMarks.MaxPerSoldier * WoundMarks.VectorsPerWound, count = 0;
            for (int i = 0; i < 2; i++)
            {
                int mask = i == 0 ? WoundState.Bits.ArmL | WoundState.Bits.LostArmL : WoundState.Bits.ArmR | WoundState.Bits.LostArmR;
                if ((bits & mask) == 0) { _fpBorn[i] = -1f; continue; }
                if (_fpBorn[i] < 0f) _fpBorn[i] = now;
                Transform fore = rig.Bone(i == 0 ? "fore_L" : "fore_R"), hand = rig.Bone(i == 0 ? "hand_L" : "hand_R");
                if (fore == null || hand == null) continue;
                Transform view = _view.transform;
                Vector3 up = Camera.main != null ? Camera.main.transform.up : view.up;
                Vector3 p = Vector3.Lerp(fore.position, hand.position, 0.4f) + up * 0.035f;
                Vector3 along = (hand.position - fore.position).normalized;
                _buffer[at++] = new Vector4(p.x, p.y, p.z, now - _fpBorn[i]);
                _buffer[at++] = new Vector4(-up.x, -up.y, -up.z, reduced ? SoldierWounds.HoleOnly : SoldierWounds.Blood);
                _buffer[at++] = new Vector4(along.x, along.y, along.z, WoundMarks.SoakRadius("arm", 0.8f));
                count++;
            }

            if (count > 0 && rewrap) SoldierWoundMaterials.Wrap(_armsSmr);
            SoldierWoundMaterials.SetValue(_armsSmr, WoundMarks.UserValue(slot, count));

            bool hide = !hideLimbs && (bits & WoundState.Bits.LostArmL) != 0;
            if (hide || _fpHid)
            {
                for (int i = 0; i < LeftArm.Length; i++)
                {
                    Transform b = rig.Bone(LeftArm[i]);
                    if (b != null) b.localScale = hide ? Vector3.zero : Vector3.one;
                }
                _fpHid = hide;
            }
            return count > 0;
        }
    }
}
