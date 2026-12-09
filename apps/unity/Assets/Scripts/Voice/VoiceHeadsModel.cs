using System.Collections.Generic;
using TenTides.Core;
using UnityEngine;

namespace TenTides.Voice
{
    /// <summary>Một biểu tượng micro cần vẽ trên đầu người đang nói.</summary>
    public struct VoiceHead
    {
        public string Id;
        public Vector3 Position;
        public float Scale;
        /// <summary>Đang nói qua bộ đàm với đồng đội (tô xanh lá).</summary>
        public bool Radio;
    }

    /// <summary>
    /// Chọn người nào được hiện biểu tượng micro trên đầu và đặt ở đâu. Nói thường thì chỉ hiện trong tầm nghe
    /// (<see cref="VoiceConstants.Range"/>); nói qua bộ đàm thì đồng đội thấy ở mọi khoảng cách. Người đã tắt tiếng, đã gục,
    /// hoặc không thấy thân thì không hiện. Tối đa <see cref="VoiceConstants.HeadPool"/>.
    /// </summary>
    // TS: apps/client/src/game/voice/VoiceHeads.tsx dòng 76–102
    public static class VoiceHeadsModel
    {
        public static void Build(IVoiceRoomPort room, IReadOnlyDictionary<string, VoiceTalkInfo> talking, VoiceSettings settings, Vector3 listener, float pulse,
            List<VoiceHead> result)
        {
            result.Clear();
            if (!settings.enabled) return;
            string meId = room.MyId;
            string myTeam = room.TryGetPlayer(meId, out VoicePlayer me) ? me.Team : "";
            foreach (var kv in talking)
            {
                if (result.Count >= VoiceConstants.HeadPool) break;
                string id = kv.Key;
                if (settings.IsMuted(id)) continue;
                if (!room.TryGetPlayer(id, out VoicePlayer who) || !who.Alive) continue;
                if (!room.TryGetBodyPosition(id, out Vector3 feet)) continue;
                bool mate = myTeam.Length > 0 && who.Team == myTeam;
                double d = JsMath.Hypot(feet.x - listener.x, feet.z - listener.z);
                if (d > VoiceConstants.Range && !(kv.Value.Radio && mate)) continue;
                float head = who.Prone ? 1.2f : who.Crouching ? 2.0f : VoiceConstants.HeadHeight;
                result.Add(new VoiceHead
                {
                    Id = id,
                    Position = new Vector3(feet.x, feet.y + head, feet.z),
                    // To dần theo khoảng cách để ở xa vẫn thấy.
                    Scale = (0.32f + (float)d * 0.012f) * pulse,
                    Radio = kv.Value.Radio && mate,
                });
            }
        }

        /// <summary>Nhịp thở nhẹ của biểu tượng (1 ± 0.08).</summary>
        public static float Pulse(double timeSeconds) => 1f + (float)System.Math.Sin(timeSeconds * 1000.0 * 0.012) * 0.08f;
    }
}
