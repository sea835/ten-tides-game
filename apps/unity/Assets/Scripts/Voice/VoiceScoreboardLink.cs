using TenTides.CommsView;
using UnityEngine;

namespace TenTides.Voice
{
    /// <summary>
    /// Gắn <see cref="VoiceController.MarkFor"/> và <see cref="VoiceIcons"/> vào bảng điểm (<see cref="ScoreVoiceMarks"/>):
    /// biểu tượng micro khi đang nói, bộ đàm khi nói qua bộ đàm, loa gạch chéo khi đã tắt tiếng.
    /// </summary>
    public static class VoiceScoreboardLink
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        public static void Install()
        {
            ScoreVoiceMarks.MarkProvider = MarkOf;
            ScoreVoiceMarks.IconProvider = IconOf;
        }

        public static ScoreVoiceMark Map(VoiceMark mark)
        {
            switch (mark)
            {
                case VoiceMark.Speaking: return ScoreVoiceMark.Speaking;
                case VoiceMark.Radio: return ScoreVoiceMark.Radio;
                case VoiceMark.Muted: return ScoreVoiceMark.Muted;
                default: return ScoreVoiceMark.None;
            }
        }

        private static ScoreVoiceMark MarkOf(string id)
        {
            VoiceController c = VoiceController.Instance;
            return c == null ? ScoreVoiceMark.None : Map(c.MarkFor(id));
        }

        private static Texture2D IconOf(ScoreVoiceMark mark)
        {
            switch (mark)
            {
                case ScoreVoiceMark.Speaking: return VoiceIcons.Mic;
                case ScoreVoiceMark.Radio: return VoiceIcons.Radio;
                case ScoreVoiceMark.Muted: return VoiceIcons.Muted;
                default: return null;
            }
        }
    }
}
