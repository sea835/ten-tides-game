using TenTides.Core.Character;
using UnityEngine;

namespace TenTides.Character
{
    /// <summary>
    /// Lớp chuyển động thứ cấp (W23): thở/mệt, khựng khi dừng, nén gối mỗi bước, súng và giáp lò xo trễ, đổi chân trụ,
    /// lảo đảo khi trúng chân, liếc đầu theo tiếng súng, đầu ổn định. Toán nằm ở Core.Character.SecondaryMotion;
    /// tệp này chỉ nối vào SoldierAnimator.Step (không cấp phát, chạy ở mọi khoảng cách).
    /// </summary>
    public sealed partial class SoldierAnimator
    {
        /// <summary>Nhân biên độ giật trúng đạn (HitReact.Springs) so với trước W23.</summary>
        public const float HIT_AMP = 1.45f;
        /// <summary>Phần SwapShift cộng vào WeightShift có sẵn (đổi chân trụ rõ nhưng không lấn nhịp lắc cũ).</summary>
        public const float SWAP_SHIFT = 0.8f;
        /// <summary>Đạn trúng thấp hơn mức này so với gốc lính (m) coi là trúng chân.</summary>
        public const float LEG_HIT_Y = 0.55f;
        /// <summary>Mức giữ đầu thẳng (0–1) khi đi/đứng: bù phần nghiêng của thân.</summary>
        private const float HEAD_STAB_MOVE = 0.55f, HEAD_STAB_IDLE = 0.25f;

        private readonly SecondaryMotion _sec = new SecondaryMotion();
        private SecondaryIn _secIn;
        private uint _secSeed = 1u;
        private bool _pendLeg;
        private readonly Limp _limp = new Limp();
        private float _limpW; // mức chân đau đang chịu lực, đã làm mượt (0–1)

        public Limp Limp => _limp;

        public SecondaryMotion Secondary => _sec;
        public bool LastHitWasLeg => _pendLeg;

        private void SecondaryInit(uint seed)
        {
            _secSeed = seed;
            _sec.Reset(seed);
        }

        private void SecondaryReset()
        {
            _pendLeg = false;
            _limp.Reset();
            _limpW = 0f;
            _sec.Reset(_secSeed);
        }

        /// <summary>Trúng chân (rollV &gt; 0: đạn từ bên trái → chân trái): khập khiễng ~8 s, trúng lần nữa thì làm mới.</summary>
        private void LimpOnLegHit(double rollV, double power)
        {
            int side = rollV > 0.05 ? 1 : rollV < -0.05 ? -1 : (NextRand01() < 0.5f ? -1 : 1);
            _limp.Hit(side, power);
        }

        /// <summary>Hệ số tốc độ pha (chân đau đứng nhanh, chân lành chậm); 1 khi không khập khiễng.</summary>
        private double LimpPhaseRate(double duty) => _limp.Active ? _limp.PhaseRate(_phase, duty) : 1.0;

        /// <summary>Cập nhật mức chịu lực của chân đau (theo trạng thái đứng của bàn chân khung trước); gọi sau ComputeFootTarget.</summary>
        private void LimpStep(float dt, bool upright, float go)
        {
            _limp.Update(dt);
            float target = _limp.Active && upright && go > 0.1f && (_limp.Side > 0 ? _ftL.stance : _ftR.stance) ? go : 0f;
            _limpW += (target - _limpW) * (1f - Mathf.Exp(-14f * dt));
        }

        private void UpdateSecondary(float dt, float spd, float lx, float lz, float runK, float go, float stanceKPre, double phase)
        {
            _secIn.Dt = dt;
            _secIn.Speed = spd;
            _secIn.LocalVx = lx;
            _secIn.LocalVz = lz;
            _secIn.YawRate = _yawRate;
            _secIn.Go = go;
            _secIn.RunK = runK;
            _secIn.Calm = stanceKPre * (1f - 0.6f * _aim);
            _secIn.Phase = phase;
            _secIn.Strike = _ftL.strike || _ftR.strike;
            _sec.Update(in _secIn);
        }

        /// <summary>Đạn tới: nhận biết trúng chân (lảo đảo) và liếc đầu về phía bắn.</summary>
        private void SecondaryOnShot(double dirX, double dirZ, double endY)
        {
            _pendLeg = !_pendHead && endY - transform.position.y < LEG_HIT_Y;
            GlanceFromWebDir(-dirX, -dirZ, 1f);
        }

        /// <summary>
        /// Nghe tiếng súng từ điểm (srcX, srcZ) toạ độ web (kể cả khi không trúng mình): đầu liếc về đó. strength 0–1.
        /// Dành cho RemotePlayers/âm thanh gọi; đang ngắm thì liếc ít hơn.
        /// </summary>
        public void NotifyHeardShot(double srcX, double srcZ, float strength = 1f)
        {
            EnsureInitialized();
            Vector3 p = transform.position;
            GlanceFromWebDir(srcX + p.x, srcZ - p.z, strength);
        }

        private void GlanceFromWebDir(double dx, double dz, float strength)
        {
            float yaw = -transform.eulerAngles.y * Mathf.Deg2Rad;
            if (HitReact.ToLocal(dx, dz, yaw, out double lx, out double lz))
            {
                _sec.Glance(System.Math.Atan2(lx, lz), strength * (1f - 0.65f * _aim));
            }
        }

        /// <summary>Súng trễ so với thân (lệch ngược gia tốc, nảy theo bước, chậm hướng khi quay); ngắm thì gần như đứng yên.</summary>
        private void SecondaryGun(ref Vector3 gunPos, ref Quaternion gunQ, float aimW)
        {
            float w = (1f - 0.75f * aimW) * (1f - _wall);
            if (w < 0.001f) return;
            gunPos.x += (float)_sec.GunDx * w;
            gunPos.y += (float)_sec.GunDy * w;
            gunPos.z += (float)_sec.GunDz * w;
            gunQ = gunQ * WebAxisAngle(Vector3.right, (float)_sec.GunRx * w) * WebAxisAngle(Vector3.up, (float)_sec.GunRy * w);
        }

        /// <summary>Sau khi tư thế xong: tay thả vung/trễ cẳng tay, đầu giữ thẳng theo chân trời.</summary>
        private void SecondaryPost(bool withGun, bool acting)
        {
            float free = (1f - _prone) * (1f - _swim) * (1f - _climb) * (1f - _sit) * (1f - _slide) * (1f - _vaultW);
            if (!withGun && free > 0.01f)
            {
                float az = (float)(_sec.ArmOut + _sec.ShoulderLift) * free;
                float lagL = (float)_sec.ForeLagL * free, lagR = (float)_sec.ForeLagR * free;
                _rig.UpperL.localRotation = _rig.UpperL.localRotation * WebEulerXYZ(0f, 0f, az);
                _rig.ForeL.localRotation = _rig.ForeL.localRotation * WebEulerXYZ(-lagL, 0f, 0f);
                if (!acting)
                {
                    _rig.UpperR.localRotation = _rig.UpperR.localRotation * WebEulerXYZ(0f, 0f, -az);
                    _rig.ForeR.localRotation = _rig.ForeR.localRotation * WebEulerXYZ(-lagR, 0f, 0f);
                }
            }

            // Đầu ổn định: kéo trục lên của đầu về phương thẳng đứng (chỉ xoay quanh hướng nhìn), nhẹ tay khi bị giật/nghiêng chủ đích.
            if (_prone > 0.3f || _swim > 0.3f || _climb > 0.3f || _slide > 0.3f || _lie > 0.3f) return;
            float stab = Mathf.Lerp(HEAD_STAB_IDLE, HEAD_STAB_MOVE, Mathf.Clamp01(_amount));
            stab *= 1f - Mathf.Clamp01(Mathf.Abs((float)_hitHZ.X) * 6f + Mathf.Abs(_lean) + Mathf.Abs(_bank) * 4f);
            Transform h = _rig.Head;
            Vector3 f = h.forward;
            Vector3 t = Vector3.ProjectOnPlane(Vector3.up, f);
            if (stab < 0.01f || t.sqrMagnitude < 0.01f) return;
            float a = Mathf.Clamp(Vector3.SignedAngle(h.up, t, f), -20f, 20f);
            h.rotation = Quaternion.AngleAxis(a * stab, f) * h.rotation;
        }
    }
}
