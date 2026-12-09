using System;
using UnityEngine;

namespace TenTides.CommsView
{
    /// <summary>Dấu giọng nói cạnh tên trong bảng điểm (bản sao trung tính của <c>VoiceMark</c> bên assembly Voice).</summary>
    public enum ScoreVoiceMark
    {
        None = 0,
        Speaking = 1,
        Radio = 2,
        Muted = 3,
    }

    /// <summary>
    /// Cầu nối bảng điểm ↔ giọng nói. CommsView không tham chiếu được Voice (Voice đã tham chiếu CommsView) nên Voice tự gắn hai hàm
    /// này lúc chạy (<c>VoiceScoreboardLink</c>). Chưa gắn thì bảng điểm không hiện dấu nào.
    /// </summary>
    public static class ScoreVoiceMarks
    {
        /// <summary>Id người chơi → dấu đang nói / bộ đàm / tắt tiếng. Null: không có giọng nói.</summary>
        public static Func<string, ScoreVoiceMark> MarkProvider;

        /// <summary>Dấu → hình biểu tượng. Null hoặc trả null: không vẽ.</summary>
        public static Func<ScoreVoiceMark, Texture2D> IconProvider;

        public static ScoreVoiceMark MarkOf(string id, bool bot)
        {
            if (bot || string.IsNullOrEmpty(id) || MarkProvider == null) return ScoreVoiceMark.None;
            return MarkProvider(id);
        }

        public static Texture2D IconOf(ScoreVoiceMark mark)
        {
            return mark == ScoreVoiceMark.None || IconProvider == null ? null : IconProvider(mark);
        }
    }
}
