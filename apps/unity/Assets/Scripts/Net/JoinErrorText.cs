using System;
using Colyseus;
using TenTides.Localization;

namespace TenTides.Net
{
    /// <summary>
    /// Mã lỗi vào phòng từ server (§E-3). Server ném <c>ServerError(num, message)</c> với <c>message</c> tiếng Việt (client web đóng băng hiện nó)
    /// và <c>num</c> ổn định; SDK Colyseus C# đưa số đó ra ở <see cref="MatchMakeException.Code"/>. Lớp này đổi số sang mã chuỗi
    /// (cùng dạng mã của <see cref="RejectedText"/>, khoá bảng chuỗi <c>server.&lt;code&gt;</c>) rồi dịch theo ngôn ngữ hiện tại.
    /// Bảng số phải khớp apps/server/src/battle/joinErrors.ts (<c>JOIN_ERRORS</c>). Không có TS tương ứng (bản web không dịch).
    /// </summary>
    public static class JoinErrorText
    {
        /// <summary>Bị chủ phòng mời ra (<c>room.kicked</c>).</summary>
        public const int Kicked = 4230;

        /// <summary>Phòng đủ người (<c>room.full</c>).</summary>
        public const int Full = 4231;

        /// <summary>Không tạo được mã phòng mới (<c>room.noCode</c>).</summary>
        public const int NoCode = 4232;

        /// <summary>Mã chuỗi của số mã lỗi server; null nếu không phải lỗi vào phòng đã đánh mã.</summary>
        public static string CodeOf(int num)
        {
            switch (num)
            {
                case Kicked: return "room.kicked";
                case Full: return "room.full";
                case NoCode: return "room.noCode";
                default: return null;
            }
        }

        /// <summary>Mã chuỗi của lỗi vào phòng (đọc <see cref="MatchMakeException.Code"/>, kể cả khi bị bọc); null nếu không có mã.</summary>
        public static string CodeOf(Exception e)
        {
            for (Exception cur = e; cur != null; cur = cur.InnerException)
            {
                if (cur is MatchMakeException mm) return CodeOf(mm.Code);
                if (cur is AggregateException agg && agg.InnerExceptions.Count > 0)
                {
                    foreach (Exception inner in agg.InnerExceptions)
                    {
                        string code = CodeOf(inner);
                        if (code != null) return code;
                    }
                }
            }

            return null;
        }

        /// <summary>Chữ theo ngôn ngữ hiện tại cho mã lỗi; null nếu mã rỗng hoặc bảng chuỗi chưa có khoá <c>server.&lt;code&gt;</c>.</summary>
        public static string Resolve(string code)
        {
            if (string.IsNullOrEmpty(code)) return null;
            string key = RejectedText.KeyOf(code);
            return Loc.Has(key) ? Loc.T(key) : null;
        }
    }
}
