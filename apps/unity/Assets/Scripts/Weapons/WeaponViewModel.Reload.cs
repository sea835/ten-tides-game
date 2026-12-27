using TenTides.Core.Combat;
using TenTides.Core.Fire;
using TenTides.Core.Weapons;
using UnityEngine;

namespace TenTides.Weapons
{
    /// <summary>
    /// Rút / cất súng, nạp đạn (tay trái cầm băng và khoá) và hoà tư thế khi bị ngắt. Mốc nạp đọc từ <see cref="GunActTimeline"/>,
    /// cùng bảng với tiếng động.
    /// </summary>
    public sealed partial class WeaponViewModel
    {
        /// <summary>Phần đầu thời gian đổi súng dành cho việc cất khẩu cũ.</summary>
        public const float HolsterFrac = 0.3f;
        /// <summary>Bị ngắt (đổi súng, huỷ xem súng, bỏ nạp) thì hoà về trong chừng này giây.</summary>
        public const float SettleSeconds = 0.15f;
        private const float InspectLag = 0.07f;
        /// <summary>Trần tốc độ gốc súng (m/s) lúc đổi súng / hoà tư thế: 2,8 cm mỗi khung ở 60 Hz.</summary>
        private const float MaxSettleSpeed = 1.7f;
        private const float RaiseDepth = 0.65f;

        private WeaponDef _builtDef;
        private ViewInspect.Pose _inspectRot;

        private ReloadMarks _marks;
        private double _relUntil;
        private bool _relEmpty;
        private float _holdShown;

        private bool _hasLastPose;
        private Vector3 _lastPos, _lastHand, _lastMag, _offPos, _offHand, _offMag;
        private Quaternion _lastRot, _offRot = Quaternion.identity;
        private float _settleT = SettleSeconds;
        private string _sigKey;
        private bool _sigReload;
        private double _sigInspect, _sigSwap;

        /// <summary>Độ lệch của băng đạn khỏi chỗ lắp, toạ độ nhóm súng (cho test).</summary>
        public Vector3 MagOffset => _lastMag;

        /// <summary>Độ hạ súng khi cất / rút. Cất: xuống nhanh dần; rút: lên nhanh rồi chậm lại ở cuối, góc súng theo sau vị trí.</summary>
        private static float DrawRaise(float swapT, bool holstering, out float rotation, out float handLead)
        {
            handLead = 0f;
            if (holstering)
            {
                float down = RaiseDepth * Ramp(swapT, 0f, HolsterFrac);
                rotation = down;
                return down;
            }

            float d = Mathf.Clamp01((swapT - HolsterFrac) / (1f - HolsterFrac));
            handLead = d >= 1f ? 0f : 1f - Ramp(d, 0.05f, 0.55f);
            rotation = RaiseDepth * EaseLeft(Mathf.Clamp01((d - 0.1f) / 0.9f));
            return RaiseDepth * EaseLeft(d);
        }

        private static float EaseLeft(float t) => (1f - t) * (1f - t);

        /// <summary>Chốt kiểu nạp lúc bắt đầu: offline cộng đạn ngay, lượt băng kép đổi khi xong.</summary>
        private void LatchReload(FireState fs, bool reloading, int magCount, WeaponDef def)
        {
            if (!reloading)
            {
                _relUntil = 0;
                return;
            }

            if (fs.Gun.ReloadUntil == _relUntil) return;
            _relUntil = fs.Gun.ReloadUntil;
            _relEmpty = magCount <= 0;
            bool flip = !string.IsNullOrEmpty(fs.Gun.DualPending) && fs.Gun.DualFlip == fs.Gun.DualPending;
            _marks = GunActTimeline.Reload(def.Class, _relEmpty, flip);
        }

        private void ReloadPose(float t, out Vector3 hand, out Vector3 magOffset, out float hold, out bool magShown)
        {
            ReloadMarks m = _marks;
            float grabT = (float)m.Grab, outT = (float)m.Out, gone = (float)m.Gone, fresh = (float)m.Fresh, seat = (float)m.Seat;
            // Lòng bàn tay áp mặt trái phần đáy băng. Tay không đi quá ~26 cm khỏi chỗ đỡ: xa hơn thì bị ngắt không về kịp
            // 0,15 s mà không nhảy (muốn băng ra khỏi khung thì hạ cả súng, xem ReloadView).
            Vector3 grip = _magGrip;
            Vector3 away = grip + new Vector3(-0.02f, _magCenter.y > 0.1f ? 0.06f : -0.06f, 0f);
            bool rack = m.Style != GunRack.None;
            float lastSeat = seat + 0.05f;

            magOffset = Vector3.zero;
            magShown = true;
            if (t < outT) hand = Vector3.Lerp(_supportOffset, grip, Ramp(t, 0f, grabT));
            else if (t < gone) hand = Vector3.Lerp(grip, away, Ramp(t, outT, gone));
            else if (t < fresh) { hand = away; magShown = false; }
            else if (t < seat) hand = Vector3.Lerp(away, grip, 1f - EaseLeft((t - fresh) / (seat - fresh)));
            else if (!rack) hand = Vector3.Lerp(grip, _supportOffset, Ramp(t, lastSeat, 0.97f));
            else
            {
                float grabRack = (float)m.RackGrab, pull = (float)m.Rack, pulled = (float)m.RackEnd;
                Vector3 at = RackPoint(t);
                float leave = m.Style == GunRack.Bolt ? (float)m.Close : pulled;
                hand = t < grabRack ? Vector3.Lerp(grip, at, Ramp(t, lastSeat, grabRack))
                    : Vector3.Lerp(at, _supportOffset, Ramp(t, leave + 0.01f, 1f));
                if (m.Style == GunRack.Charge) hand.z -= 0.04f * Ramp(t, pull, pulled) * (1f - Ramp(t, pulled + 0.01f, pulled + 0.09f));
            }

            // Băng đi theo bàn tay: cũ từ lúc rút tới khi ra khỏi khung, mới từ lúc vào khung tới khi khớp.
            if (t >= outT && t < seat && magShown) magOffset = hand - grip;
            hold = Ramp(t, 0f, grabT) * (1f - Ramp(t, rack ? 0.93f : lastSeat, rack ? 1f : 0.95f));
        }

        private Vector3 RackPoint(float t)
        {
            GunSpecs.Spec spec = GunSpecs.Get(_weaponId);
            switch (_marks.Style)
            {
                case GunRack.SlideRelease: return new Vector3(-0.02f, spec.Muzzle.y - 0.02f, -0.01f);
                case GunRack.Bolt: return BoltKnobAt(_bolt.Lift, _bolt.Pull) + new Vector3(-0.02f, -0.015f, 0.06f);
                case GunRack.Cover: return new Vector3(-0.02f, spec.Muzzle.y + 0.03f, 0.08f);
                default: return new Vector3(-0.02f, spec.Eject.y - 0.01f, spec.Eject.z + 0.03f);
            }
        }

        /// <summary>Từ gốc đỡ tay trái tới lòng bàn tay ở thế nắm trụ (SpecLeftVgrip), toạ độ nhóm súng.</summary>
        private static readonly Vector3 PalmFromGrip = new Vector3(-0.02f, 0.037f, -0.027f);

        // Tư thế "ngửa băng ra cho người chơi thấy": vị trí gốc súng (m, camera) và ngóc / quay / nghiêng (rad). Nghiêng âm = đáy súng
        // quay sang trái, về phía tay trái; nòng hơi lệch phải để không đè tâm ngắm.
        private static readonly Vector3 ViewPosLong = new Vector3(0.12f, -0.14f, 0.38f), ViewRotLong = new Vector3(0.28f, -0.10f, -0.9f);
        private static readonly Vector3 ViewPosPistol = new Vector3(0.07f, -0.10f, 0.40f), ViewRotPistol = new Vector3(0.30f, 0.05f, -0.75f);
        /// <summary>Lúc tay mang băng cũ đi lấy băng mới, cả súng hạ chừng này để chỗ băng biến mất / hiện ra nằm ở mép dưới màn hình.</summary>
        private const float ViewDip = 0.15f;
        // Hướng cẳng tay (cổ tay → khuỷu) trong khung camera khi súng nghiêng: không thì khuỷu xoay theo súng, tay chìa ngang màn hình.
        private static readonly Vector3 ViewElbowL = new Vector3(-0.15f, -0.25f, -0.25f), ViewElbowR = new Vector3(0.14f, -0.24f, -0.28f);

        private Vector3 _magGrip;
        private float _viewShown;

        /// <summary>Đo băng thật của mô hình (lúc đang lắp) để biết tay nắm vào đâu.</summary>
        private void MeasureMagGrip()
        {
            _magGrip = _magCenter;
            if (_magTransform == null) return;
            Vector3 min = Vector3.positiveInfinity, max = Vector3.negativeInfinity;
            foreach (MeshFilter mf in _magTransform.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue;
                Bounds b = mf.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var corner = new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z);
                    Vector3 p = _gunG.InverseTransformPoint(mf.transform.TransformPoint(corner));
                    min = Vector3.Min(min, p);
                    max = Vector3.Max(max, p);
                }
            }

            if (min.x > max.x) return;
            var palm = new Vector3((min.x + max.x) * 0.5f - 0.022f, min.y + (_weaponClass == "pistol" ? 0.005f : 0.045f), (min.z + max.z) * 0.5f);
            _magGrip = palm - PalmFromGrip;
        }

        /// <summary>
        /// Trọng số tư thế nạp (0 = hông) và trọng số nghiêng cũ cho đoạn kéo khoá. Trả độ lệch vị trí và góc (ngóc, quay, nghiêng)
        /// so với tư thế hông. Súng băng trên / ống phóng / nạp từng viên giữ nguyên nghiêng cũ.
        /// </summary>
        private float ReloadView(float t, WeaponDef def, GunHoldPose hold, out Vector3 move, out Vector3 turn, ref float tiltK)
        {
            move = turn = Vector3.zero;
            if (!_hasMag || def.Shell > 0 || _weaponClass == "launcher" || _magCenter.y > 0.1f) return 0f;
            bool rack = _marks.Style != GunRack.None;
            float v = Ramp(t, 0.02f, 0.16f) * (1f - Ramp(t, rack ? 0.68f : 0.76f, rack ? 0.80f : 0.94f));
            tiltK = rack ? tiltK * (1f - v) : 0f;

            bool pistol = _weaponClass == "pistol";
            float gone = (float)_marks.Gone, fresh = (float)_marks.Fresh;
            float dip = fresh - gone < 0.01f ? 0f : Ramp(t, gone - 0.04f, gone + 0.02f) * (1f - Ramp(t, fresh - 0.02f, fresh + 0.04f));
            Vector3 pos = pistol ? ViewPosPistol : ViewPosLong;
            Vector3 rot = pistol ? ViewRotPistol : ViewRotLong;
            move = (pos - new Vector3(hold.X, -hold.Down, HipForward(_weaponClass)) + Vector3.down * (ViewDip * dip)) * v;
            turn = (rot - new Vector3(hold.CantPitch, hold.CantYaw, hold.CantRoll)) * v;
            return v;
        }

        /// <summary>Khoá nòng / khối trượt khi nạp: khoá trượt súng ngắn giữ lùi tới lúc nhả, súng trường kéo theo tay.</summary>
        private float ReloadAction(float t)
        {
            if (!_relEmpty) return 0f;
            float pull = (float)_marks.Rack, pulled = (float)_marks.RackEnd;
            if (_marks.Style == GunRack.SlideRelease) return 1f - Ramp(t, pull, pull + 0.04f);
            if (_marks.Style != GunRack.Charge) return 0f;
            return Ramp(t, pull, pulled) * (1f - Ramp(t, pulled + 0.01f, pulled + 0.05f));
        }

        /// <summary>Lên đạn AWM khi nạp hết băng: tay trái làm, tay phải vẫn giữ tay cầm.</summary>
        private void ReloadBolt(float t)
        {
            if (_marks.Style != GunRack.Bolt) return;
            float open = (float)_marks.Rack, pulled = (float)_marks.RackEnd, close = (float)_marks.Close;
            _bolt.Lift = Ramp(t, open, open + 0.03f) * (1f - Ramp(t, close, close + 0.03f));
            _bolt.Pull = Ramp(t, open + 0.02f, pulled) * (1f - Ramp(t, pulled + 0.01f, close));
        }

        /// <summary>
        /// Trạng thái thao tác đổi (đổi súng, bắt đầu / bỏ nạp, huỷ xem súng) thì ghi độ lệch so với khung trước và hoà về 0 trong
        /// <see cref="SettleSeconds"/>. Chạy liền mạch thì độ lệch bằng 0 nên không làm trễ mốc tiếng.
        /// </summary>
        private void SettlePose(float dt, bool reloading, bool swapping, double swapAtMs, ref Vector3 hand, ref Vector3 mag)
        {
            Vector3 pos = _gunG.localPosition;
            Quaternion rot = _gunG.localRotation;
            bool changed = !ReferenceEquals(_sigKey, _builtKey) || _sigReload != reloading || _sigInspect != _inspect.AtMs || _sigSwap != swapAtMs;
            _sigKey = _builtKey;
            _sigReload = reloading;
            _sigInspect = _inspect.AtMs;
            _sigSwap = swapAtMs;
            if (changed && _hasLastPose)
            {
                _offPos = _lastPos - pos;
                _offRot = _lastRot * Quaternion.Inverse(rot);
                _offHand = _lastHand - hand;
                _offMag = _lastMag - mag;
                _settleT = 0f;
            }

            if (!_hasLastPose) _settleT = SettleSeconds;
            _settleT += dt;
            float w = 1f - Mathf.Clamp01(_settleT / SettleSeconds);
            if (w > 0f)
            {
                pos += _offPos * w;
                rot = Quaternion.Slerp(Quaternion.identity, _offRot, w) * rot;
                hand += _offHand * w;
                mag += _offMag * w;
                _gunG.localRotation = rot;
            }

            // Ngắt lúc súng đang nâng (nạp) sang đáy rút súng là ~34 cm, chia đều 0,15 s vẫn 3,8 cm/khung: chặn tốc độ, về đích trễ ~0,05 s.
            if (_hasLastPose && (w > 0f || swapping)) pos = Vector3.MoveTowards(_lastPos, pos, MaxSettleSpeed * dt);
            _gunG.localPosition = pos;

            _hasLastPose = true;
            _lastPos = pos;
            _lastRot = rot;
            _lastHand = hand;
            _lastMag = mag;
        }

        private void PlaceMag(Vector3 offset, bool shown, int magCount, bool reloading, float t)
        {
            if (_magTransform == null) return;
            bool launcherEmpty = _weaponClass == "launcher" && magCount <= 0 && !(reloading && t >= _marks.Fresh);
            bool active = (shown || !_hasMag) && !launcherEmpty;
            if (_magTransform.gameObject.activeSelf != active) _magTransform.gameObject.SetActive(active);
            if (!_hasMag) offset = Vector3.zero;
            float drop = Mathf.Clamp01(offset.magnitude / 0.18f);
            bool topMag = _magCenter.y > 0.1f;
            _magTransform.localPosition = _magBasePos + _magTransform.parent.InverseTransformVector(_gunG.TransformVector(offset));
            _magTransform.localRotation = _magBaseRot * Quaternion.Euler((topMag ? -14f : 20f) * drop, 0f, (topMag ? 23f : 8f) * drop);
        }
    }
}
