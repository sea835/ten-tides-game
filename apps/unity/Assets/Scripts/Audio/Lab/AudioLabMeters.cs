using System;
using UnityEngine;

namespace TenTides.Audio.Lab
{
    /// <summary>Phép tính meter thuần (RMS → dBFS, làm mượt tấn công/nhả) cho AudioLab.</summary>
    public static class AudioLabMeterMath
    {
        /// <summary>Sàn hiển thị (dBFS).</summary>
        public const float FloorDb = -80f;

        /// <summary>RMS của `count` mẫu đầu (0 nếu rỗng).</summary>
        public static float Rms(float[] samples, int count)
        {
            if (samples == null || count <= 0) return 0f;
            int n = Math.Min(count, samples.Length);
            double sum = 0.0;
            for (int i = 0; i < n; i++) sum += samples[i] * samples[i];
            return (float)Math.Sqrt(sum / n);
        }

        /// <summary>Tuyến tính → dBFS, kẹp ở sàn <see cref="FloorDb"/>.</summary>
        public static float ToDb(float linear)
        {
            if (!(linear > 1e-6f)) return FloorDb;
            return Mathf.Max(FloorDb, 20f * Mathf.Log10(linear));
        }

        /// <summary>Làm mượt: lên nhanh (attack), xuống chậm (release), tính theo dB/giây.</summary>
        public static float Smooth(float currentDb, float targetDb, float dt, float attackDbPerSec = 400f, float releaseDbPerSec = 40f)
        {
            if (targetDb >= currentDb)
            {
                return Mathf.Min(targetDb, currentDb + attackDbPerSec * dt);
            }

            return Mathf.Max(targetDb, currentDb - releaseDbPerSec * dt);
        }

        /// <summary>Đổi dBFS sang tỉ lệ thanh [0,1] trên khoảng [FloorDb, 0].</summary>
        public static float Fill(float db)
        {
            return Mathf.Clamp01((db - FloorDb) / -FloorDb);
        }
    }

    /// <summary>
    /// Đo mức từng bus. Unity không có API đọc meter của AudioMixerGroup, nên mức bus ở đây là ƯỚC TÍNH:
    /// RMS của AudioSource.GetOutputData của mọi nguồn đang phát gán vào nhóm mixer của bus (cộng công suất),
    /// chưa qua fader/hiệu ứng của mixer. Master đo thật bằng AudioListener.GetOutputData (sau mixer).
    /// </summary>
    public sealed class AudioLabMeters
    {
        private const int Window = 512;

        private readonly float[] _buf = new float[Window];
        private readonly float[] _busPower = new float[6];
        private readonly float[] _busDb = new float[6];
        private readonly float[] _busPeakDb = new float[6];
        private float _masterDb = AudioLabMeterMath.FloorDb;
        private float _masterPeakDb = AudioLabMeterMath.FloorDb;

        public float MasterDb => _masterDb;
        public float MasterPeakDb => _masterPeakDb;

        public AudioLabMeters()
        {
            for (int i = 0; i < _busDb.Length; i++)
            {
                _busDb[i] = _busPeakDb[i] = AudioLabMeterMath.FloorDb;
            }
        }

        public float BusDb(Bus bus) => _busDb[(int)bus];

        public float BusPeakDb(Bus bus) => _busPeakDb[(int)bus];

        /// <summary>Số AudioSource đang phát / đang bị ảo hoá (hết voice thật) ở lần cập nhật gần nhất.</summary>
        public int PlayingSources { get; private set; }
        public int VirtualSources { get; private set; }

        public void Update(AudioSource[] sources, float dt)
        {
            Array.Clear(_busPower, 0, _busPower.Length);
            int playing = 0;
            int virt = 0;
            for (int s = 0; s < sources.Length; s++)
            {
                AudioSource src = sources[s];
                if (src == null || !src.isPlaying)
                {
                    continue;
                }

                playing++;
                if (src.isVirtual)
                {
                    virt++;
                    continue;
                }

                if (!TryBusOf(src, out Bus bus))
                {
                    continue;
                }

                src.GetOutputData(_buf, 0);
                float rms = AudioLabMeterMath.Rms(_buf, Window);
                _busPower[(int)bus] += rms * rms;
            }

            PlayingSources = playing;
            VirtualSources = virt;

            for (int i = 0; i < _busDb.Length; i++)
            {
                float target = AudioLabMeterMath.ToDb(Mathf.Sqrt(_busPower[i]));
                _busDb[i] = AudioLabMeterMath.Smooth(_busDb[i], target, dt);
                _busPeakDb[i] = Mathf.Max(target, AudioLabMeterMath.Smooth(_busPeakDb[i], AudioLabMeterMath.FloorDb, dt, 400f, 12f));
            }

            AudioListener.GetOutputData(_buf, 0);
            float masterTarget = AudioLabMeterMath.ToDb(AudioLabMeterMath.Rms(_buf, Window));
            _masterDb = AudioLabMeterMath.Smooth(_masterDb, masterTarget, dt);
            _masterPeakDb = Mathf.Max(masterTarget, AudioLabMeterMath.Smooth(_masterPeakDb, AudioLabMeterMath.FloorDb, dt, 400f, 12f));
        }

        private static bool TryBusOf(AudioSource src, out Bus bus)
        {
            bus = Bus.Sfx;
            var group = src.outputAudioMixerGroup;
            if (group == null)
            {
                return true;
            }

            string name = group.name;
            foreach (Bus b in Enum.GetValues(typeof(Bus)))
            {
                if (string.Equals(AudioDefaults.GetMixerGroupName(b), name, StringComparison.Ordinal))
                {
                    bus = b;
                    return true;
                }
            }

            // Nhóm con (World, EnvDuck, Reverb...) không thuộc bus nào cụ thể: tính vào SFX.
            return true;
        }
    }
}
