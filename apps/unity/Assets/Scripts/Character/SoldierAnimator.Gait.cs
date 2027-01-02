using System;
using TenTides.Core.Character;
using UnityEngine;

namespace TenTides.Character
{
    /// <summary>
    /// Chân theo mocap (W26): đích cổ chân lấy từ SoldierGaitSet, pha theo quãng đường, chân trụ khoá trong thế giới, rồi giải IK
    /// hai khúc sau khi thân đã đặt xong. Đứng yên, nằm, bơi, trèo, trượt, nhảy giữ tư thế cũ (trọng số 0).
    /// </summary>
    public sealed partial class SoldierAnimator
    {
        private const float HOME_X = 0.11f, HOME_X_SIDE = 0.16f;
        private const float LOCK_WEIGHT = 0.98f;
        private const float BOB_SCALE = 0.7f, SWAY_SCALE = 0.6f, TWIST_SCALE = 0.8f;
        private const float SWING_CLEARANCE = 0.04f;
        private const float RUN_BOB_SCALE = 0.3f;
        /// <summary>Cổ chân thấp nhất được rời đất bao nhiêu trong pha bay khi chạy (m), và độ nới theo pha ra xa lúc chạm đất.</summary>
        private const float FLIGHT_LIFT = 0.07f, FLIGHT_LIFT_SLOPE = 1.5f;
        /// <summary>Ngồi đi: bàn chân lướt sát đất (nhân và trần độ nhấc của clip).</summary>
        private const float CROUCH_LIFT_SCALE = 0.6f, CROUCH_LIFT_MAX = 0.13f;
        private const float REACH = THIGH + SHIN - 0.002f;
        /// <summary>Hạ thân tối đa để chân trụ với tới (m); quá nữa thì nhả khoá (mũi chân rời đất sớm).</summary>
        private const float MAX_REACH_DROP = 0.12f;

        private SoldierGaitSet _gaitSet;
        private bool _gaitSetOverridden;
        private double[] _gaitW;          // trọng số đã làm mượt
        private double[] _gaitWTarget;
        private float _gaitK;             // 0 = tư thế cũ, 1 = chân theo mocap
        private double _gaitCycle = 1.0, _gaitDuty = 0.5;
        private FootLock _lockL, _lockR;
        private bool _contactL, _contactR;
        private Vector3 _targetL, _targetR; // đích cổ chân (thế giới) sau khoá
        private float _toeL, _toeR;
        private float _gaitDrop;
        private Vector3 _hipCenter;       // giữa hai khớp háng (hệ gốc lính), để bước quanh dưới hông khi thân đổ
        // Nhịp thân cộng thêm (đã nhân trọng số).
        private float _gaitBob, _gaitSway, _gaitHipYaw, _gaitRoll, _gaitChestYaw, _gaitChestRoll;

        public float GaitClipWeight => _gaitK;
        /// <summary>Pha chu kỳ 0–1, 0 = chân trái chạm đất.</summary>
        public double GaitPhase01 => _phase / (2.0 * Math.PI) - Math.Floor(_phase / (2.0 * Math.PI));
        /// <summary>Chân đang khoá trên đất (side +1 trái, −1 phải).</summary>
        public bool FootPlanted(int side) => side > 0 ? _lockL.Planted : _lockR.Planted;

        /// <summary>Test / công cụ: thay kho chu kỳ bước (null = chạy cách cũ).</summary>
        public void SetGaitSet(SoldierGaitSet set)
        {
            _gaitSet = set;
            _gaitSetOverridden = true;
            _gaitW = null;
            GaitReset();
        }

        private void GaitReset()
        {
            _lockL = default;
            _lockR = default;
            _contactL = _contactR = false;
            _gaitK = 0f;
            _gaitDrop = 0f;
            _gaitW = null;
            _gaitBob = _gaitSway = _gaitHipYaw = _gaitRoll = _gaitChestYaw = _gaitChestRoll = 0f;
        }

        /// <summary>Tính trọng số và quãng chu kỳ khung này. free = phần không bị tư thế khác chiếm (0–1).</summary>
        private void GaitPrepare(float dt, float spd, float crouch, float free)
        {
            if (!_gaitSetOverridden) _gaitSet = SoldierGaitSet.Default;
            if (_gaitSet == null || _gaitSet.clips.Length == 0) { _gaitK = 0f; return; }
            GaitClip[] clips = _gaitSet.clips;
            bool fresh = _gaitW == null || _gaitW.Length != clips.Length;
            if (fresh)
            {
                _gaitW = new double[clips.Length];
                _gaitWTarget = new double[clips.Length];
            }
            GaitCycle.Weights(clips, _mAng, spd, crouch, _gaitWTarget);
            double k = fresh ? 1.0 : 1.0 - Math.Exp(-dt / 0.06); // ~95% sau 0,18 s
            for (int i = 0; i < clips.Length; i++) _gaitW[i] += (_gaitWTarget[i] - _gaitW[i]) * k;
            _gaitK = Mathf.Clamp01((_amount - 0.1f) / 0.6f) * Mathf.Clamp01(free);
            _gaitCycle = GaitCycle.CycleLength(spd, _mAng, crouch);
            _gaitDuty = Math.Min(GaitCycle.BlendDuty(clips, _gaitW), GaitCycle.MaxContact(_mAng, crouch) / _gaitCycle);
        }

        /// <summary>Đích hai cổ chân (khoá chân trụ) và nhịp thân; pha trộn vào _ftL/_ftR để dò đất và hạ hông theo.</summary>
        private void GaitTargets(float dt, float spd, float hipYawAll, bool limp, ref double need, ref double comp)
        {
            if (_gaitK <= 0f)
            {
                _lockL = default;
                _lockR = default;
                _gaitBob = _gaitSway = _gaitHipYaw = _gaitRoll = _gaitChestYaw = _gaitChestRoll = 0f;
                return;
            }
            GaitClip[] clips = _gaitSet.clips;
            double u = _phase / (2.0 * Math.PI);
            comp *= 1.0 - _gaitK;
            need *= 1.0 - _gaitK; // hạ hông khi đi do GaitLegs tính theo vị trí háng thật
            _hipCenter = transform.InverseTransformPoint((_rig.ThighL.position + _rig.ThighR.position) * 0.5f);
            _hipCenter.x = Mathf.Clamp(_hipCenter.x, -0.1f, 0.1f);
            _hipCenter.z = Mathf.Clamp(_hipCenter.z, -0.25f, 0.25f);
            GaitFoot(1, dt, spd, u, hipYawAll, limp, ref _ftL, ref _lockL, ref _contactL, out _targetL, out _toeL);
            GaitFoot(-1, dt, spd, u + 0.5, hipYawAll, limp, ref _ftR, ref _lockR, ref _contactR, out _targetR, out _toeR);

            float k = _gaitK;
            _gaitBob = (float)GaitCycle.Blend(clips, _gaitW, GaitClip.Bob, u) * Mathf.Lerp(BOB_SCALE, RUN_BOB_SCALE, Running01(spd)) * k;
            _gaitSway = (float)GaitCycle.Blend(clips, _gaitW, GaitClip.Sway, u) * SWAY_SCALE * k;
            // Unity → web: phản chiếu X đổi dấu xoay quanh Y và Z.
            _gaitHipYaw = -(float)GaitCycle.Blend(clips, _gaitW, GaitClip.PelvisYaw, u) * TWIST_SCALE * k;
            _gaitRoll = -(float)GaitCycle.Blend(clips, _gaitW, GaitClip.PelvisRoll, u) * TWIST_SCALE * k;
            _gaitChestYaw = -(float)GaitCycle.Blend(clips, _gaitW, GaitClip.ChestYaw, u) * TWIST_SCALE * k;
            _gaitChestRoll = -(float)GaitCycle.Blend(clips, _gaitW, GaitClip.ChestRoll, u) * TWIST_SCALE * k;
        }

        private void GaitFoot(int side, float dt, float spd, double u, float hipYawAll, bool limp, ref FootState ft, ref FootLock fl,
            ref bool contact, out Vector3 target, out float toe)
        {
            GaitClip[] clips = _gaitSet.clips;
            int leg = side > 0 ? GaitClip.LeftLeg : GaitClip.RightLeg;
            double v = u - Math.Floor(u);
            double duty = _gaitDuty;
            bool down = v < duty;
            double len = duty * _gaitCycle * (limp ? _limp.LenScale(side) : 1.0);
            double stride = GaitCycle.BlendLeg(clips, _gaitW, leg + GaitClip.Stride, v, duty) * len;
            double lat = Mathf.Clamp((float)GaitCycle.BlendLeg(clips, _gaitW, leg + GaitClip.Lateral, v, duty), -0.08f, 0.08f);
            toe = (float)GaitCycle.BlendLeg(clips, _gaitW, leg + GaitClip.Toe, v, duty);
            double lift = 0.0;
            if (!down)
            {
                lift = Math.Max(GaitCycle.BlendLeg(clips, _gaitW, leg + GaitClip.Lift, v, duty),
                    SWING_CLEARANCE * Math.Sqrt(Math.Max(0.0, Math.Sin(Math.PI * (v - duty) / (1 - duty)))));
                if (limp) lift *= _limp.LiftScale(side);
            }
            lift += (Math.Min(lift * CROUCH_LIFT_SCALE, CROUCH_LIFT_MAX) - lift) * _crouch;
            // Chạy: trong pha bay luôn có một chân chỉ cách đất vài cm (chân vừa rời hoặc sắp chạm). Mũi chân gập theo cùng trần
            // để đế không cắm đất (nếu cắm, bước nâng thân phía sau sẽ đẩy cả người lên).
            float run = duty < 0.5 ? Running01(spd) : 0f;
            if (run > 0f)
            {
                double edge = down ? 0.0 : Math.Min(v - duty, 1.0 - v);
                double cap = FLIGHT_LIFT + Math.Max(0.0, edge - (0.5 - duty) * 0.5) * FLIGHT_LIFT_SLOPE;
                lift += (Math.Min(lift, cap) - lift) * run;
                toe += (Mathf.Min(toe, (float)Math.Asin(Math.Min(1.0, cap / Gait.FootToe))) - toe) * run;
            }
            // Gót/mũi gập thì cổ chân phải cao lên, không thì đế cắm xuống đất.
            lift = Math.Max(lift, toe > 0f ? Gait.FootToe * Math.Sin(toe) : 0.05 * Math.Sin(-toe));

            // Hệ Unity cục bộ của gốc lính: x phải, z trước.
            float dx = -Mathf.Sin(_mAng), dz = Mathf.Cos(_mAng);
            float half = Mathf.Lerp(HOME_X, HOME_X_SIDE, Mathf.Abs(dx));
            float cy = Mathf.Cos(-hipYawAll), sy = Mathf.Sin(-hipYawAll);
            var local = new Vector3(
                (float)(-side * half * cy + dx * stride + dz * lat) + _hipCenter.x,
                0f,
                (float)(side * half * sy + dz * stride - dx * lat) + _hipCenter.z);
            Vector3 world = transform.TransformPoint(local);

            double x = world.x, z = world.z;
            fl.Update(dt, down && _gaitK >= LOCK_WEIGHT, ref x, ref z);
            target = new Vector3((float)x, world.y + ANKLE_Y + (float)lift, (float)z);

            // Đổi về hệ hông (web) cho dò đất / tư thế dự phòng.
            Vector3 l = transform.InverseTransformPoint(new Vector3((float)x, world.y, (float)z));
            double webX = -l.x, webZ = l.z;
            double c = Math.Cos(hipYawAll), s = Math.Sin(hipYawAll);
            double hx = webX * c - webZ * s, hz = webX * s + webZ * c;
            float k = _gaitK;
            ft.x += (hx - ft.x) * k;
            ft.z += (hz - ft.z) * k;
            ft.lift += (lift - ft.lift) * k;
            ft.toe += (toe - ft.toe) * k;

            if (k > 0.5f)
            {
                bool st = down && spd > 0.2f;
                ft.strike = st && !contact;
                ft.stance = st;
                contact = st;
            }
            else contact = ft.stance;
        }

        private static float Running01(float spd) => Mathf.Clamp01((spd - 2f) / 0.8f);

        /// <summary>Gọi sau khi Body và Hips đã đặt: giải IK chân tới đích, trộn với tư thế cũ theo trọng số.</summary>
        private void GaitLegs(float dt, float crouch, float ikW)
        {
            if (_gaitK <= 0f) { _gaitDrop = 0f; return; }
            // Tính cả chân đang bay thấp: đích ngoài tầm thì IK kéo cổ chân lên, người trông bay cao.
            bool lowL = _contactL || _targetL.y - transform.position.y < ANKLE_Y + 0.1f;
            bool lowR = _contactR || _targetR.y - transform.position.y < ANKLE_Y + 0.1f;
            // Chân đã mất: không đặt bàn chân, không kéo hông xuống theo nó.
            float need = Mathf.Max(_lostLeg == 1 ? 0f : ReachDrop(_rig.ThighL, _targetL, _ikL * ikW, lowL), _lostLeg == -1 ? 0f : ReachDrop(_rig.ThighR, _targetR, _ikR * ikW, lowR)) * _gaitK;
            // Xuống ngay, lên êm: hông không nảy lại giữa hai bước.
            _gaitDrop = need > _gaitDrop ? need : _gaitDrop + (need - _gaitDrop) * Mathf.Min(1f, dt * 8f);
            _rig.Body.position -= new Vector3(0f, _gaitDrop, 0f);
            if (_lostLeg != 1) GaitLeg(1, _rig.ThighL, _rig.ShinL, _rig.FootL, _targetL, _toeL, _ikL * ikW, _pitchL * ikW, _rollL * ikW, ref _lockL, crouch);
            if (_lostLeg != -1) GaitLeg(-1, _rig.ThighR, _rig.ShinR, _rig.FootR, _targetR, _toeR, _ikR * ikW, _pitchR * ikW, _rollR * ikW, ref _lockR, crouch);
        }

        private static float ReachDrop(Transform thigh, Vector3 target, float ground, bool low)
        {
            if (!low) return 0f;
            Vector3 hip = thigh.position;
            float dx = target.x - hip.x, dz = target.z - hip.z;
            float maxY = target.y + ground + Mathf.Sqrt(Mathf.Max(0f, (REACH - 0.005f) * (REACH - 0.005f) - dx * dx - dz * dz));
            return Mathf.Clamp(hip.y - maxY, 0f, MAX_REACH_DROP);
        }

        private void GaitLeg(int side, Transform thigh, Transform shin, Transform foot, Vector3 target, float toe, float ground,
            float pitch, float roll, ref FootLock fl, float crouch)
        {
            target.y += ground;
            Transform hips = _rig.Hips;
            Vector3 p = hips.InverseTransformPoint(target) - thigh.localPosition;
            float d = p.magnitude;
            // Chân trụ ngoài tầm (đổi hướng gấp, hông nhô cao): nhả khoá thay vì kéo thẳng đơ.
            if (d > REACH + 0.01f && fl.Planted) fl.Break(target.x, target.z);
            d = Mathf.Clamp(d, 0.12f, REACH);
            Vector3 dir = p.sqrMagnitude > 1e-8f ? p.normalized : Vector3.down;
            // Gối luôn hướng ra trước (hơi mở ra ngoài) nên không bao giờ gập ngược.
            Vector3 pole = new Vector3(-side * (0.08f + 0.25f * crouch), 0f, 1f);
            pole = (pole - dir * Vector3.Dot(pole, dir)).normalized;
            float cosA = Mathf.Clamp((THIGH * THIGH + d * d - SHIN * SHIN) / (2f * THIGH * d), -1f, 1f);
            float sinA = Mathf.Sqrt(1f - cosA * cosA);
            Vector3 upper = dir * cosA + pole * sinA;
            Vector3 lower = (dir * d - upper * THIGH).normalized;
            Vector3 fwd = pole * cosA - dir * sinA; // vuông góc đùi, về phía gối
            float knee = Vector3.Angle(upper, lower);

            float k = _gaitK;
            thigh.localRotation = Quaternion.Slerp(thigh.localRotation, Quaternion.LookRotation(fwd, -upper), k);
            shin.localRotation = Quaternion.Slerp(shin.localRotation, Quaternion.AngleAxis(knee, Vector3.right), k);
            Quaternion flat = Quaternion.Euler(0f, hips.eulerAngles.y, 0f) * WebEulerXYZ(toe + pitch, 0f, roll);
            foot.rotation = Quaternion.Slerp(foot.rotation, flat, k);
        }
    }
}
