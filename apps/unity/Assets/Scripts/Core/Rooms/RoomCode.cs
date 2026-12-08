namespace TenTides.Core.Rooms
{
    /// <summary>Mã phòng 4 ký tự, cùng bảng chữ với packages/protocol (ROOM_CODE_ALPHABET): bỏ O, 0, I, 1, L.</summary>
    public static class RoomCode
    {
        public const string Alphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";
        public const int Length = 4;

        /// <summary>Cắt khoảng trắng, viết hoa; trả false nếu sai độ dài hoặc có ký tự ngoài bảng chữ.</summary>
        public static bool TryNormalize(string raw, out string code)
        {
            code = null;
            if (raw == null)
            {
                return false;
            }

            string s = raw.Trim().ToUpperInvariant();
            if (s.Length != Length)
            {
                return false;
            }

            foreach (char c in s)
            {
                if (Alphabet.IndexOf(c) < 0)
                {
                    return false;
                }
            }

            code = s;
            return true;
        }
    }
}
