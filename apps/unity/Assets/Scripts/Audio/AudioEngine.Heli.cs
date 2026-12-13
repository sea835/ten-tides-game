// AUD-OVERHAUL (C): vòng lặp "thủ tục" cho tiếng trực thăng tổng hợp. Nguồn phát một clip hằng 1,0 (DC) lặp; HeliRotorFx nhân
// luồng (đã qua âm lượng / định vị của nguồn) với mẫu của HeliRotorSynth, nên khoảng cách, che khuất (độ lợi), hướng và bus mixer
// vẫn do SampleLoop lo như mọi vòng máy khác. Cao độ / Doppler / lọc theo khoảng cách nằm trong bộ tổng hợp.
using UnityEngine;

namespace TenTides.Audio
{
    public sealed partial class AudioEngine
    {
        private static AudioClip _dcClip;

        /// <summary>Clip 0,1 s toàn 1,0 (mono 48 kHz) dùng làm "sóng mang" cho tiếng tổng hợp; tạo một lần, không cần asset.</summary>
        public static AudioClip DcClip
        {
            get
            {
                if (_dcClip != null) return _dcClip;
                const int n = 4800;
                _dcClip = AudioClip.Create("tt_dc_carrier", n, 1, 48000, false);
                var data = new float[n];
                for (int i = 0; i < n; i++) data[i] = 1f;
                _dcClip.SetData(data, 0);
                _dcClip.hideFlags = HideFlags.DontSave;
                return _dcClip;
            }
        }

        /// <summary>Lấy một vòng từ kho vòng phát `clip` (không tra SampleBank). Null nếu kho đầy.</summary>
        public SampleLoop CreateProceduralLoop(AudioClip clip, Bus bus = Bus.Sfx)
        {
            EnsureInitialized();
            if (clip == null) return null;
            PooledLoopSlot slot = AcquireLoopSlot();
            if (slot == null) return null;
            slot.InUse = true;
            var loop = new SampleLoop(
                this,
                slot.Source,
                slot.LowPass,
                slot.ItdFilter,
                clip,
                bus,
                GetMixerGroup(bus),
                0f,
                l =>
                {
                    slot.InUse = false;
                    _loops.Remove(l);
                    if (l.Source != null && l.Source.TryGetComponent(out HeliRotorFx fx)) fx.Detach();
                    if (l.LowPass != null) l.LowPass.enabled = true; // AUD-HELI: trả lại bộ lọc đã tắt cho vòng trực thăng
                });
            _loops.Add(loop);
            return loop;
        }

        /// <summary>Vòng trực thăng tổng hợp: vòng thủ tục + HeliRotorFx gắn vào nguồn. Null nếu kho vòng đầy.</summary>
        public SampleLoop CreateHeliRotorLoop(out HeliRotorFx fx)
        {
            fx = null;
            SampleLoop loop = CreateProceduralLoop(DcClip, Bus.Sfx);
            if (loop == null || loop.Source == null) return loop;
            GameObject go = loop.Source.gameObject;
            if (!go.TryGetComponent(out fx)) fx = go.AddComponent<HeliRotorFx>();
            fx.Attach(AudioSettings.outputSampleRate);
            // AUD-HELI: sóng mang DC không cần lọc thấp của vòng (lọc khoảng cách / buồng lái / che khuất nằm trong bộ tổng hợp);
            // tắt để bộ lọc Q cao khỏi "ngân" ở lúc khởi động rồi bị nhân vào tiếng.
            if (loop.LowPass != null) loop.LowPass.enabled = false;
            return loop;
        }
    }
}
