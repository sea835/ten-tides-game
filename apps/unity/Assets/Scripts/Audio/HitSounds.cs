using TenTides.Core.Combat;
using UnityEngine;

namespace TenTides.Audio
{
    /// <summary>
    /// Chọn loại tiếng theo tin "hit" của server và giữ nhịp nghỉ giữa các dấu trúng (W23: nghỉ ngắn theo loại thay cho 200 ms chung,
    /// để SMG bắn nhanh vẫn nghe từng phát mà không lặp gắt; đầu không bị dấu thân che; đồng đội không có tiếng thưởng).
    /// Hạ gục leo thang theo chuỗi hạ: tiếng cao và to dần (đọc bằng <see cref="TakePending"/> ngay sau <c>Next</c>).
    /// TS: apps/client/src/game/battle/Shooter.tsx dòng 71 (HITMARKER_COOLDOWN), 395–410 (xử lý Messages.hit)
    /// TS: apps/client/src/game/battle/killConfirm.ts dòng 71 (playKillConfirm(head))
    /// </summary>
    public sealed class HitSoundGate
    {
        private double _lastMarkerMs = double.NegativeInfinity;
        private double _lastHeadMs = double.NegativeInfinity;
        private double _lastArmorMs = double.NegativeInfinity;
        private double _lastFriendlyMs = double.NegativeInfinity;
        private readonly KillChain _chain = new KillChain();

        /// <summary>Số mạng trong chuỗi hạ liên hoàn hiện tại (sau lần hạ gần nhất).</summary>
        public int Chain => _chain.Count;

        // Tốc độ và độ to của tiếng vừa được chọn; PlayHitFeedback đọc rồi trả về 1. Chỉ luồng chính.
        private static float _pendingRate = 1f;
        private static float _pendingGain = 1f;

        /// <summary>Lấy (và xoá) tốc độ phát + độ to của quyết định gần nhất của <c>Next</c>; chưa có thì 1 / 1.</summary>
        public static void TakePending(out float rate, out float gain)
        {
            rate = _pendingRate;
            gain = _pendingGain;
            _pendingRate = 1f;
            _pendingGain = 1f;
        }

        /// <summary>
        /// Kind "kill": luôn kêu (tiếng riêng, mang thông tin mới), chuông kim loại nếu `head` = 1.
        /// Kind "head"/"body": kêu nếu qua nghỉ của loại đó, ngược lại trả null.
        /// </summary>
        public HitSoundKind? Next(string kind, int? head, double nowMs)
        {
            return Next(kind, head, false, false, false, nowMs);
        }

        /// <summary>
        /// Bản đủ cờ: `armor` (địch có giáp), `friendly` (trúng đồng đội: tiếng "bụp" trầm, không thưởng, chuỗi hạ không tính),
        /// `melee` (hạ bằng dao). Server chưa gửi `friendly`/`melee`: người gọi suy từ đội mục tiêu / loại súng.
        /// </summary>
        public HitSoundKind? Next(string kind, int? head, bool armor, bool friendly, bool melee, double nowMs)
        {
            _pendingRate = 1f;
            _pendingGain = 1f;
            HitCue cue = HitFeel.Classify(kind, head == 1 || kind == "head", armor, friendly, melee);
            if (HitFeel.IsKill(cue))
            {
                int chain = _chain.Register(nowMs);
                _pendingRate = HitFeel.KillRate(chain);
                _pendingGain = HitFeel.KillGain(chain);
                _lastMarkerMs = nowMs;
                return ToKind(cue);
            }

            double cd = HitFeel.CooldownMs(cue);
            switch (cue)
            {
                case HitCue.Friendly:
                    if (nowMs - _lastFriendlyMs <= cd) return null;
                    _lastFriendlyMs = nowMs;
                    return HitSoundKind.Friendly;
                case HitCue.Head:
                    if (nowMs - _lastHeadMs <= cd) return null;
                    _lastHeadMs = nowMs;
                    break;
                case HitCue.Armor:
                    if (nowMs - _lastArmorMs <= cd) return null;
                    _lastArmorMs = nowMs;
                    break;
                default:
                    if (nowMs - _lastMarkerMs <= cd) return null;
                    break;
            }

            _pendingGain = HitFeel.RapidGain(nowMs - _lastMarkerMs);
            _lastMarkerMs = nowMs;
            return ToKind(cue);
        }

        /// <summary>Hạ gục thì chuỗi tiếp tục; chết hoặc hết trận gọi <see cref="Reset"/>.</summary>
        public static HitSoundKind ToKind(HitCue cue)
        {
            switch (cue)
            {
                case HitCue.Head: return HitSoundKind.Head;
                case HitCue.Armor: return HitSoundKind.ArmorMark;
                case HitCue.Friendly: return HitSoundKind.Friendly;
                case HitCue.Kill: return HitSoundKind.Kill;
                case HitCue.KillHead: return HitSoundKind.KillHead;
                case HitCue.KillMelee: return HitSoundKind.KillMelee;
                default: return HitSoundKind.Body;
            }
        }

        public void Reset()
        {
            _lastMarkerMs = double.NegativeInfinity;
            _lastHeadMs = double.NegativeInfinity;
            _lastArmorMs = double.NegativeInfinity;
            _lastFriendlyMs = double.NegativeInfinity;
            _chain.Reset();
            _pendingRate = 1f;
            _pendingGain = 1f;
        }
    }

    /// <summary>Tính vị trí ảo của gốc đòn để tiếng bị trúng phát có hướng (trái/phải/trước/sau).</summary>
    public static class HurtDirection
    {
        /// <summary>Cách tai bao xa (m): dưới 1,5 m để không tốn raycast che khuất của engine.</summary>
        public const float VirtualDistance = 1.4f;

        /// <summary>
        /// Điểm cách người nghe <see cref="VirtualDistance"/> mét theo hướng ngang tới gốc đòn.
        /// Gốc trùng người nghe (hoặc chưa biết) thì trả false: phát 2D.
        /// TS: apps/client/src/game/battle/Shooter.tsx dòng 419 (góc = atan2(h.x - local.x, h.z - local.z))
        /// </summary>
        public static bool TryGetVirtualSource(Vector3 listenerPos, Vector3 sourceUnityPos, out Vector3 virtualPos)
        {
            Vector3 d = sourceUnityPos - listenerPos;
            d.y = 0f;
            float m = d.magnitude;
            if (m < 0.05f || float.IsNaN(m))
            {
                virtualPos = listenerPos;
                return false;
            }

            virtualPos = listenerPos + d / m * VirtualDistance;
            return true;
        }
    }

    /// <summary>Đặt AudioListener: góc nhìn thứ nhất ở camera, góc nhìn thứ ba ở đầu lính.</summary>
    public static class ListenerPlacement
    {
        /// <summary>
        /// Vị trí người nghe. Góc 1 (hoặc đang trên xe, hoặc chưa có thân lính): vị trí camera.
        /// Góc 3: đầu lính = chân + độ cao mắt theo tư thế.
        /// </summary>
        public static Vector3 Position(bool firstPerson, bool inVehicle, bool hasBody, Vector3 cameraPos, Vector3 feetPos, float headHeight)
        {
            if (firstPerson || inVehicle || !hasBody)
            {
                return cameraPos;
            }

            return feetPos + Vector3.up * headHeight;
        }

        /// <summary>Độ cao đầu (mắt) theo tư thế, cùng bảng giá trị PlayerMotor dùng cho camera góc nhìn thứ nhất.</summary>
        public static float HeadHeight(bool sittingOrSliding, bool swimming, bool prone, bool crouching, float sit, float swim, float proneH, float crouch, float stand)
        {
            if (sittingOrSliding) return sit;
            if (swimming) return swim;
            if (prone) return proneH;
            if (crouching) return crouch;
            return stand;
        }
    }

    /// <summary>Kho clip tổng hợp: mỗi loại dựng một lần khi cần (không cấp phát lúc trận chạy sau lần đầu).</summary>
    public sealed class HitSoundBank
    {
        private readonly AudioClip[] _clips = new AudioClip[HitSynth.KindCount];
        private readonly AudioClip[] _streak = new AudioClip[HitSynth.StreakTierCount];

        public AudioClip Get(HitSoundKind kind)
        {
            int i = (int)kind;
            if (_clips[i] != null)
            {
                return _clips[i];
            }

            float[] data = HitSynth.Render(kind);
            AudioClip clip = AudioClip.Create("Hit_" + kind, data.Length, 1, HitSynth.SampleRate, false);
            clip.SetData(data, 0);
            _clips[i] = clip;
            return clip;
        }

        /// <summary>Tiếng nhấn chuỗi hạ theo bậc 1–5 (ngoài khoảng đó được kẹp vào), dựng một lần.</summary>
        public AudioClip GetStreak(int tier)
        {
            int i = Mathf.Clamp(tier, 1, HitSynth.StreakTierCount) - 1;
            if (_streak[i] != null)
            {
                return _streak[i];
            }

            float[] data = HitSynth.RenderStreak(i + 1);
            AudioClip clip = AudioClip.Create("Streak_" + (i + 1), data.Length, 1, HitSynth.SampleRate, false);
            clip.SetData(data, 0);
            _streak[i] = clip;
            return clip;
        }

        /// <summary>Dựng sẵn mọi loại (gọi khi vào trận để lần bắn đầu không giật).</summary>
        public void Warm()
        {
            for (int i = 0; i < _clips.Length; i++) Get((HitSoundKind)i);
            for (int t = 1; t <= HitSynth.StreakTierCount; t++) GetStreak(t);
        }
    }
}
