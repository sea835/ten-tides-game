using System;
using TenTides.Core.Movement;
using UnityEngine;

namespace TenTides.Character
{
    /// <summary>
    /// Dáng bị thương (W30), lớp cộng thêm trên tư thế thường: chỉ chạy khi có bit wounds tương ứng hoặc đang kéo / bị kéo;
    /// mọi trọng số bằng 0 thì không đụng xương nào. Ẩn chi là việc của lớp vết thương, ở đây chỉ lo dáng.
    /// </summary>
    public sealed partial class SoldierAnimator
    {
        private int _lostLeg, _lostArm;   // +1 trái, -1 phải, 0 còn đủ
        private int _legSide = 1;         // giữ bên để mờ dần
        private float _legLostW, _dragW, _draggedW, _crutchW, _oneReloadW, _standing;
        private float _sinceShot = 99f;

        private const float DRAG_DROP = 0.22f;  // hông vẫn cao, gối chỉ chùng vừa
        private const float TQ_SECONDS = 1.1f;  // động tác siết garô
        private int _prevWounds = -1;           // -1: chưa thấy khung nào, bit có sẵn thì không diễn
        private float _tqT = TQ_SECONDS, _tqW;
        private bool _tqArm;                    // siết ở tay (true) hay đùi
        private int _tqSide = 1;

        /// <summary>Trọng số lớn nhất của lớp vết thương (0 = tư thế thường).</summary>
        public float WoundLayerWeight => Mathf.Max(Mathf.Max(_legLostW, _crutchW), Mathf.Max(Mathf.Max(_dragW, _draggedW), _tqW));
        public float CrutchWeight => _crutchW;
        public float TourniquetWeight => _tqW;

        /// <summary>Test: cố định hạt ngẫu nhiên (thở, đổi chân) để so hai lính.</summary>
        public void SeedForTest(uint seed)
        {
            EnsureInitialized();
            _rngState = seed;
            _seed = (seed & 0xFFFFu) / 655.36f;
            SecondaryInit(seed);
        }

        private void WoundsReset()
        {
            _lostLeg = _lostArm = 0;
            _legLostW = _dragW = _draggedW = _crutchW = _oneReloadW = _standing = 0f;
            _sinceShot = 99f;
            _prevWounds = -1;
            _tqT = TQ_SECONDS;
            _tqW = 0f;
        }

        private void WoundsPrepare(float dt)
        {
            int bits = _motion.Wounds;
            _lostLeg = WoundActRules.LostLegSide(bits);
            _lostArm = WoundActRules.LostArmSide(bits);
            int hurt = WoundActRules.HurtLegSide(bits);
            bool both = (bits & Core.Combat.WoundState.Bits.LegL) != 0 && (bits & Core.Combat.WoundState.Bits.LegR) != 0;
            if (_lostLeg != 0) _limp.SetChronic(_lostLeg, 1.0);
            else _limp.SetChronic(hurt, hurt == 0 ? 0.0 : both ? 0.6 : 0.75); // chưa băng thì còn khập khiễng

            if (_lostLeg != 0) _legSide = _lostLeg;
            _legLostW = Mathf.MoveTowards(_legLostW, _lostLeg != 0 ? 1f : 0f, dt * 4f);
            _dragW = Mathf.MoveTowards(_dragW, _motion.Dragging ? 1f : 0f, dt * 4f);
            _draggedW = Mathf.MoveTowards(_draggedW, _motion.Dragged ? 1f : 0f, dt * 4f);

            TourniquetStep(bits, dt);
            if (_motion.Dragging) _motion.Running = _motion.Crouching = _motion.Prone = false; // đứng khom, không ngồi
            if (_motion.Dragged)
            {
                // Đứng yên làm nền, PoseDragged đặt lại cả người.
                _motion.Moving = _motion.Running = _motion.Crouching = _motion.Prone = _motion.Sitting = _motion.Airborne = false;
                _motion.Speed = 0f;
                _motion.Lean = 0f;
                _motion.Gait = 0;
            }
        }

        private void TourniquetStep(int bits, float dt)
        {
            const int tq = Core.Combat.WoundState.Bits.Tourniquet;
            bool applied = _prevWounds >= 0 && (_prevWounds & tq) == 0 && (bits & tq) != 0;
            _prevWounds = bits;
            if (applied || _motion.Tightening)
            {
                int leg = _lostLeg != 0 ? _lostLeg : WoundActRules.HurtLegSide(bits);
                int arm = _lostArm != 0 ? _lostArm
                    : (bits & Core.Combat.WoundState.Bits.ArmL) != 0 ? 1 : (bits & Core.Combat.WoundState.Bits.ArmR) != 0 ? -1 : 0;
                _tqArm = arm != 0 && (_lostArm != 0 ? _lostLeg == 0 : leg == 0);
                _tqSide = _tqArm ? arm : leg != 0 ? leg : 1;
                if (applied) _tqT = 0f;
            }
            if (_motion.Tightening) _tqT = 0.5f; // ảnh chụp kiểm: giữ giữa động tác
            _tqW = _tqT < TQ_SECONDS ? Mathf.Clamp01(_tqT / 0.2f + 0.01f) * Mathf.Clamp01((TQ_SECONDS - _tqT) / 0.25f) : 0f;
            _tqT = Mathf.Min(TQ_SECONDS, _tqT + dt);
        }

        // Tay làm việc: tay đối diện nếu siết ở tay; siết đùi thì tay trái (trừ khi đã mất).
        private bool TqLeftHand => _tqArm ? _tqSide < 0 : _lostArm != 1;

        /// <summary>Kéo người: đứng so le chân như đang bước lùi.</summary>
        private void WoundStance()
        {
            if (_dragW <= 0f) return;
            _ftL.z += 0.14 * _dragW;
            _ftR.z -= 0.18 * _dragW;
        }

        private float WoundHeadPitch() => -0.18f * _dragW + 0.35f * _tqW; // kéo: ngẩng quan sát; siết: cúi nhìn

        /// <summary>Mất chân: đổ người về chân lành, nhún mỗi lần chống. x là web (+ = trái).</summary>
        private void WoundBody(ref float x, ref float y, ref float rz, float standing)
        {
            _standing = standing;
            float w = _legLostW * standing;
            if (w <= 0f) return;
            x -= _legSide * 0.07f * w;
            rz += _legSide * 0.13f * w;
            y -= (0.02f + 0.07f * _limpW) * w;
        }

        private float WoundTorsoPitch()
        {
            _oneReloadW = _lostArm != 0 ? _reloadW : 0f;
            return 0.2f * _legLostW * _standing + 0.8f * _dragW + 0.4f * _oneReloadW + (_tqArm ? 0.15f : 0.4f) * _tqW;
        }

        private void WoundStump(float go)
        {
            float w = _legLostW * _standing;
            if (w <= 0f) return;
            Transform thigh = _legSide > 0 ? _rig.ThighL : _rig.ThighR;
            Transform shin = _legSide > 0 ? _rig.ShinL : _rig.ShinR;
            float swing = (float)Math.Cos(_phase) * _legSide * 0.18f * go;
            thigh.localRotation = Quaternion.Slerp(thigh.localRotation, WebEulerXYZ(-0.18f - swing, 0f, _legSide * 0.1f), w);
            shin.localRotation = Quaternion.Slerp(shin.localRotation, WebEulerXYZ(0.6f, 0f, 0f), w);
        }

        private void WoundGun(float dt, ref Vector3 gunPos, ref Quaternion gunQ, bool pistol)
        {
            if (_lostArm == -1)
            {
                // Mất tay phải: soi gương sang tay trái.
                gunPos.x = -gunPos.x;
                gunQ = new Quaternion(gunQ.x, -gunQ.y, -gunQ.z, gunQ.w);
            }
            if (_oneReloadW > 0f)
            {
                // Một tay: kẹp súng vào đùi bên tay còn lại.
                gunPos = Vector3.Lerp(gunPos, new Vector3(-_lostArm * 0.1f, 0.8f, 0.24f), _oneReloadW);
                gunQ = WebQuatSlerp(gunQ, WebEulerXYZ_W(1.1f, 0f, 0f), _oneReloadW);
            }

            if (_tqW > 0f && TqLeftHand == (_lostArm == -1))
            {
                // Tay cầm súng phải đi siết: thả súng xuống cạnh hông.
                gunPos = Vector3.Lerp(gunPos, new Vector3(_lostArm == -1 ? 0.24f : -0.24f, 0.82f, 0.1f), _tqW);
                gunQ = WebQuatSlerp(gunQ, WebEulerXYZ_W(1.2f, 0f, 0f), _tqW);
            }

            _sinceShot = _kick > 0.5f ? 0f : _sinceShot + dt;
            bool crutch = _lostLeg != 0 && _lostArm == 0 && !pistol && _aim < 0.5f && _reloadW <= 0f && _sinceShot > 1.5f && _standing > 0.9f;
            _crutchW = Mathf.MoveTowards(_crutchW, crutch ? 1f : 0f, dt * (crutch ? 3f : 8f));
            if (_crutchW <= 0f || _parts == null) return;
            if (_parts.Muzzle <= 0f) _parts.Muzzle = MeasureMuzzle(_parts.Gun);
            float k = Mathf.SmoothStep(0f, 1f, _crutchW);
            // Chống nạng: nòng xuống đất cạnh chân cụt, đế báng ngửa lên đỡ bàn tay.
            gunPos = Vector3.Lerp(gunPos, new Vector3(_legSide * 0.27f, _parts.Muzzle + 0.03f, 0.14f), k);
            gunQ = WebQuatSlerp(gunQ, WebEulerXYZ_W(1.5f, 0f, 0f), k);
        }

        private static float MeasureMuzzle(Transform gun)
        {
            float max = 0.3f;
            foreach (MeshFilter mf in gun.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue;
                Bounds b = mf.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 c = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) / 2 - 1));
                    max = Mathf.Max(max, gun.InverseTransformPoint(mf.transform.TransformPoint(c)).z);
                }
            }
            return max;
        }

        /// <summary>Sau khi hai tay đã đặt xong: mỏm cụt buông, tay chống báng, tay kéo cổ áo.</summary>
        private void WoundArms(bool withGun)
        {
            if (_lostArm != 0)
            {
                bool left = _lostArm > 0;
                // Đang siết thì đưa mỏm ra trước ngực cho tay kia với tới.
                (left ? _rig.UpperL : _rig.UpperR).localRotation = WebEulerXYZ(Mathf.Lerp(0.15f, -0.6f, _tqArm ? _tqW : 0f), 0f, _lostArm * 0.22f);
                (left ? _rig.ForeL : _rig.ForeR).localRotation = WebEulerXYZ(-0.2f, 0f, 0f);
                (left ? _rig.HandL : _rig.HandR).localRotation = Quaternion.identity;
            }
            if (_crutchW > 0f && withGun && _activeGunGo != null)
            {
                Vector3 butt = _activeGunGo.transform.TransformPoint(new Vector3(0f, 0.04f, -ButtLength)) + Vector3.up * 0.05f;
                BlendArm(_legSide > 0, butt, _crutchW);
            }
            if (_dragW > 0f && _lostArm != 1)
            {
                // Nắm cổ áo người bị kéo: đầu người đó quay về phía mình.
                Vector3 to = transform.position - _motion.Partner;
                to.y = 0f;
                BlendArm(true, _motion.Partner + to.normalized * 0.5f + Vector3.up * 0.45f, _dragW);
            }
            if (_tqW > 0f && _lostArm != (TqLeftHand ? 1 : -1))
            {
                float yank = Mathf.Abs(Mathf.Sin(_tqT * 9f)); // hai nhịp giật dây
                if (_tqArm)
                {
                    // Bắp tay, ngay trên mỏm. Giật ra trước (không lên mặt), khuỷu hạ thấp trước ngực.
                    Transform upper = _tqSide > 0 ? _rig.UpperL : _rig.UpperR;
                    Transform fore = _tqSide > 0 ? _rig.ForeL : _rig.ForeR;
                    Vector3 at = Vector3.Lerp(upper.position, fore.position, 0.6f) + transform.forward * (0.06f + 0.05f * yank);
                    BlendArm(TqLeftHand, at, _tqW, new Vector3(0f, -0.6f, 1f));
                    Transform hand = TqLeftHand ? _rig.HandL : _rig.HandR;
                    hand.localRotation = Quaternion.Slerp(hand.localRotation, Quaternion.identity, _tqW); // bỏ dáng cổ tay cầm súng
                }
                else
                {
                    Transform thigh = _tqSide > 0 ? _rig.ThighL : _rig.ThighR;
                    Transform shin = _tqSide > 0 ? _rig.ShinL : _rig.ShinR;
                    BlendArm(TqLeftHand, Vector3.Lerp(thigh.position, shin.position, 0.2f) + transform.forward * 0.09f + Vector3.up * (0.09f * yank), _tqW);
                }
            }
        }

        private void BlendArm(bool left, Vector3 world, float w, Vector3? pole = null)
        {
            Transform upper = left ? _rig.UpperL : _rig.UpperR;
            Transform fore = left ? _rig.ForeL : _rig.ForeR;
            Quaternion u = upper.localRotation, f = fore.localRotation;
            SolveArm(upper, fore, ShoulderWeb(upper), TorsoWeb(world), pole ?? new Vector3(left ? 0.8f : -0.8f, -0.6f, -0.3f));
            upper.localRotation = Quaternion.Slerp(u, upper.localRotation, w);
            fore.localRotation = Quaternion.Slerp(f, fore.localRotation, w);
        }

        /// <summary>Bị kéo: nằm ngửa, đầu về phía người kéo, súng trên ngực chĩa theo hướng nhìn.</summary>
        private void PoseDragged(bool withGun)
        {
            if (_draggedW <= 0f) return;
            float w = Mathf.SmoothStep(0f, 1f, _draggedW);
            Vector3 away = -transform.InverseTransformPoint(_motion.Partner);
            away.y = 0f;
            Quaternion yaw = Quaternion.LookRotation(away.sqrMagnitude > 1e-4f ? away.normalized : Vector3.forward);
            _rig.Body.localRotation = Quaternion.Slerp(_rig.Body.localRotation, yaw * Quaternion.Euler(-86f, 0f, 0f), w);
            _rig.Body.localPosition = Vector3.Lerp(_rig.Body.localPosition, yaw * new Vector3(0f, 0f, HIP_Y) + Vector3.up * 0.18f, w);

            _rig.Hips.localRotation = Quaternion.Slerp(_rig.Hips.localRotation, Quaternion.identity, w);
            // Vai được xách lên, đầu nhấc để nhìn về phía chân (phía trước).
            _rig.Torso.localRotation = Quaternion.Slerp(_rig.Torso.localRotation, WebEulerXYZ(0.4f, 0f, 0f), w);
            _rig.Head.localRotation = Quaternion.Slerp(_rig.Head.localRotation, WebEulerXYZ(0.5f, 0f, 0f), w);
            // Chân còn lại co nhẹ để đạp, chân cụt nằm thẳng.
            DragLeg(_rig.ThighL, _rig.ShinL, _rig.FootL, _lostLeg == 1, w);
            DragLeg(_rig.ThighR, _rig.ShinR, _rig.FootR, _lostLeg == -1, w);

            if (!withGun || _activeGunGo == null) return;
            Transform gun = _activeGunGo.transform;
            // Hướng nằm tính từ vị trí hai người; súng chĩa qua phía chân, theo hướng nhìn của người bị kéo nhưng lệch tối đa 60°.
            Vector3 feet = transform.TransformDirection(yaw * Vector3.forward);
            Vector3 aim = Vector3.RotateTowards(feet, transform.forward, 1.05f, 0f);
            float up = Mathf.Max(_pitch, 0.08f) * Mathf.Rad2Deg; // không bao giờ chúc xuống người
            gun.SetPositionAndRotation(
                Vector3.Lerp(gun.position, _rig.Torso.TransformPoint(new Vector3(0f, 0.2f, 0f)) + Vector3.up * 0.3f + feet * 0.08f, w),
                Quaternion.Slerp(gun.rotation, Quaternion.LookRotation(aim) * Quaternion.Euler(-up, 0f, 0f), w));
            if (_lostArm != -1) SolveTriggerArm(ShoulderWeb(_rig.UpperR), new Vector3(-0.8f, -0.4f, -0.4f));
            if (_lostArm == 1) return;
            if (!_activeWeaponSpec.IsPistol || _lostArm == -1) SolveSupportArm(ShoulderWeb(_rig.UpperL), new Vector3(0.8f, -0.4f, -0.4f));
            else if (_lostLeg != 0)
            {
                // Súng lục một tay: tay kia ôm đùi cụt.
                Transform thigh = _lostLeg > 0 ? _rig.ThighL : _rig.ThighR;
                Transform shin = _lostLeg > 0 ? _rig.ShinL : _rig.ShinR;
                BlendArm(true, Vector3.Lerp(thigh.position, shin.position, 0.2f) + Vector3.up * 0.1f, w);
            }
        }

        private static void DragLeg(Transform thigh, Transform shin, Transform foot, bool lost, float w)
        {
            thigh.localRotation = Quaternion.Slerp(thigh.localRotation, WebEulerXYZ(lost ? 0f : -0.4f, 0f, 0f), w);
            shin.localRotation = Quaternion.Slerp(shin.localRotation, WebEulerXYZ(lost ? 0f : 0.75f, 0f, 0f), w);
            foot.localRotation = Quaternion.Slerp(foot.localRotation, Quaternion.identity, w);
        }
    }
}
