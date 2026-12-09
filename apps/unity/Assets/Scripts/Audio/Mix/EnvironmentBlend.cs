// Trộn snapshot có trọng số (B-AUD-12): thay vì cắt từ snapshot này sang snapshot kia, mỗi môi trường có một trọng số trượt
// mượt theo thời gian; ADS, choáng, dưới nước là các lớp phủ cũng trượt mượt. Kết quả là 14 trọng số cho
// AudioMixer.TransitionToSnapshots. Thuần C# (không gọi Unity) để test EditMode.
using System;

namespace TenTides.Audio.Mix
{
    public sealed class EnvironmentBlend
    {
        /// <summary>Số snapshot đầu ra: 6 thường + 6 ADS + Stunned + Underwater.</summary>
        public const int SlotCount = MixSnapshotNames.EnvCount * 2 + 2;
        public const int StunnedSlot = MixSnapshotNames.EnvCount * 2;
        public const int UnderwaterSlot = StunnedSlot + 1;

        /// <summary>Đổi trọng số dưới mức này thì không cần gửi lại cho mixer.</summary>
        public const float EmitThreshold = 0.01f;

        private readonly float[] _env = new float[MixSnapshotNames.EnvCount];
        private readonly float[] _out = new float[SlotCount];
        private readonly float[] _sent = new float[SlotCount];
        private float _ads;
        private float _stun;
        private float _under;
        private bool _primed;

        /// <summary>Thời gian (giây) để đi được ~95% quãng đường tới đích, mặc định giống AudioSpatialConfig.</summary>
        public float EnvironmentSeconds = 0.30f;
        public float AdsSeconds = 0.10f;
        public float StunEnterSeconds = 0.06f;
        public float StunExitSeconds = 0.80f;
        public float UnderwaterSeconds = 0.10f;

        /// <summary>Trọng số hiện tại của từng snapshot đầu ra (tổng = 1).</summary>
        public float[] Weights => _out;

        /// <summary>Trọng số môi trường (chưa nhân lớp phủ), theo thứ tự MixEnv.</summary>
        public float EnvWeight(MixEnv env) => _env[(int)env];

        public float Ads => _ads;
        public float Stun => _stun;
        public float Underwater => _under;

        /// <summary>Môi trường đang chiếm trọng số lớn nhất.</summary>
        public MixEnv Dominant
        {
            get
            {
                int best = 0;
                for (int i = 1; i < _env.Length; i++) if (_env[i] > _env[best]) best = i;
                return (MixEnv)best;
            }
        }

        /// <summary>Đặt thẳng trạng thái (không trượt), dùng khi mới vào trận.</summary>
        public void Snap(MixEnv env, bool ads, bool stunned, bool underwater)
        {
            Array.Clear(_env, 0, _env.Length);
            _env[(int)env] = 1f;
            _ads = ads ? 1f : 0f;
            _stun = stunned ? 1f : 0f;
            _under = underwater ? 1f : 0f;
            _primed = true;
            Compose();
        }

        /// <summary>Tiến một bước dt giây về đích. Trả về true khi trọng số đã đổi đủ để gửi lại cho mixer.</summary>
        public bool Step(MixEnv env, bool ads, bool stunned, bool underwater, float dt)
        {
            if (!_primed)
            {
                Snap(env, ads, stunned, underwater);
                return MarkSent();
            }

            float kEnv = Coeff(dt, EnvironmentSeconds);
            float sum = 0f;
            for (int i = 0; i < _env.Length; i++)
            {
                float target = i == (int)env ? 1f : 0f;
                _env[i] += (target - _env[i]) * kEnv;
                if (_env[i] < 1e-4f) _env[i] = 0f;
                sum += _env[i];
            }
            if (sum > 1e-6f)
            {
                for (int i = 0; i < _env.Length; i++) _env[i] /= sum;
            }
            else
            {
                _env[(int)env] = 1f;
            }

            _ads = Approach(_ads, ads ? 1f : 0f, Coeff(dt, AdsSeconds));
            _stun = Approach(_stun, stunned ? 1f : 0f, Coeff(dt, stunned ? StunEnterSeconds : StunExitSeconds));
            _under = Approach(_under, underwater ? 1f : 0f, Coeff(dt, UnderwaterSeconds));
            Compose();

            for (int i = 0; i < SlotCount; i++)
            {
                if (Math.Abs(_out[i] - _sent[i]) > EmitThreshold) return MarkSent();
            }
            // Về đúng đích (0 hoặc 1) thì gửi lần cuối cho khỏi kẹt ở 0,99.
            for (int i = 0; i < SlotCount; i++)
            {
                bool settled = _out[i] == 0f || _out[i] == 1f;
                if (settled && _out[i] != _sent[i]) return MarkSent();
            }
            return false;
        }

        private bool MarkSent()
        {
            Array.Copy(_out, _sent, SlotCount);
            return true;
        }

        private void Compose()
        {
            float keepU = 1f - _under;
            float keepS = 1f - _stun;
            for (int i = 0; i < MixSnapshotNames.EnvCount; i++)
            {
                float w = _env[i] * keepU * keepS;
                _out[i] = w * (1f - _ads);
                _out[MixSnapshotNames.EnvCount + i] = w * _ads;
            }
            _out[StunnedSlot] = keepU * _stun;
            _out[UnderwaterSlot] = _under;
        }

        /// <summary>Hệ số trượt mũ: đi ~95% quãng đường sau `seconds` (tau = seconds / 3).</summary>
        public static float Coeff(float dt, float seconds)
        {
            if (dt <= 0f) return 0f;
            if (seconds <= 1e-4f) return 1f;
            return 1f - (float)Math.Exp(-dt * 3.0 / seconds);
        }

        private static float Approach(float v, float target, float k)
        {
            v += (target - v) * k;
            if (Math.Abs(target - v) < 1e-4f) v = target;
            return v;
        }
    }
}
