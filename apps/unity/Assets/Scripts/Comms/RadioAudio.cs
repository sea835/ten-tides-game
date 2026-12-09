// Tiếng liên lạc đội cho phía Comms (B-AUD-15): câu lệnh radio nghe như bộ đàm, bíp đánh dấu theo loại ping, đi qua
// RadioChannel của AudioEngine (lọc 300–3400 Hz, méo nhẹ, xè bấm/nhả, bus Voice).
// TS: apps/client/src/game/battle/CommsHud.tsx dòng 27–35 (chọn tiếng theo loại ping, playRadio khi có RadioBroadcast).
using TenTides.Audio;
using TenTides.Audio.Mix;
using UnityEngine;

namespace TenTides.CommsView
{
    public static class RadioAudio
    {
        /// <summary>
        /// Loại bíp cho một loại ping của server (TS: CommsHud.tsx dòng 29–30): spotted riêng; enemy/seen → enemy;
        /// danger/careful → danger; spot/loot → spot; còn lại (lệnh, tập hợp…) → order.
        /// </summary>
        public static string PingSound(string pingKind)
        {
            switch (pingKind)
            {
                case "spotted": return "spotted";
                case "enemy":
                case "seen":
                    return "enemy";
                case "danger":
                case "careful":
                    return "danger";
                case "spot":
                case "loot":
                    return "spot";
                default:
                    return "order";
            }
        }

        /// <summary>Câu lệnh radio vừa tới (RadioBroadcast). Ngoài Play mode hoặc không có AudioEngine thì bỏ qua.</summary>
        public static bool PlayRadioLine(float talkSeconds = RadioChannel.DefaultTalkSeconds)
        {
            AudioEngine engine = Application.isPlaying ? AudioEngine.Instance : null;
            return engine != null && engine.Radio.Transmit(talkSeconds);
        }

        /// <summary>Bíp khi có ping của đồng đội (PingBroadcast.kind).</summary>
        public static bool PlayPing(string pingKind)
        {
            AudioEngine engine = Application.isPlaying ? AudioEngine.Instance : null;
            return engine != null && engine.Radio.Ping(PingSound(pingKind));
        }
    }
}
