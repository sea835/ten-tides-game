using System;
using System.Collections.Generic;

namespace TenTides.Net
{
    /// <summary>
    /// Khoá chống gửi trùng của tin `move`: mỗi số thực làm tròn 2 chữ số thập phân thành số nguyên (cùng độ phân giải với chuỗi "F2" cũ),
    /// cờ gói thành một số nguyên. So sánh bằng struct nên không cấp phát (chuỗi nội suy FormattableString cũ cấp phát ~100 lần mỗi lần so).
    /// </summary>
    public readonly struct MoveKey : IEquatable<MoveKey>
    {
        private readonly long _x, _y, _z, _rotY, _aimPitch, _lean;
        private readonly int _flags;

        public MoveKey(in MoveSample m)
        {
            _x = Q(m.x);
            _y = Q(m.y);
            _z = Q(m.z);
            _rotY = Q(m.rotY);
            _aimPitch = Q(m.aimPitch);
            _lean = Q(m.lean);
            _flags = (m.moving ? 1 : 0) | (m.sitting ? 2 : 0) | (m.swimming ? 4 : 0) | (m.crouching ? 8 : 0) | (m.prone ? 16 : 0) | (m.aiming ? 32 : 0) | (m.gait << 8);
        }

        private static long Q(double v) => (long)Math.Round(v * 100.0, MidpointRounding.AwayFromZero);

        public bool Equals(MoveKey o) =>
            _x == o._x && _y == o._y && _z == o._z && _rotY == o._rotY && _aimPitch == o._aimPitch && _lean == o._lean && _flags == o._flags;

        public override bool Equals(object obj) => obj is MoveKey k && Equals(k);

        public override int GetHashCode() => HashCode.Combine(_x, _y, _z, _rotY, _flags);
    }

    /// <summary>
    /// Dựng thẳng khung WebSocket của tin `move` (cùng byte với `Room.Send("move", MoveMessage.ToWire())`) mà không qua Dictionary, hộp số,
    /// MemoryStream và MsgPack phản chiếu của SDK: một mảng 145 byte thay cho ~100 lần cấp phát (≈ 5 KB) mỗi lần gửi (15 Hz).
    /// Khung: [ROOM_DATA][fixstr "move"][fixmap 13 khoá: x y z rotY (float64), moving sitting swimming crouching prone aiming (bool),
    /// aimPitch lean (float64), gait (fixint)]. Mảng mới mỗi lần vì socket gửi bất đồng bộ (không được tái dùng bộ đệm).
    /// </summary>
    public static class MoveWire
    {
        private static readonly byte[] Template;
        private static readonly int OffX, OffY, OffZ, OffRotY, OffMoving, OffSitting, OffSwimming, OffCrouching, OffProne, OffAiming, OffAimPitch, OffLean, OffGait;

        static MoveWire()
        {
            var b = new List<byte> { Colyseus.Protocol.ROOM_DATA, 0xa0 | 4, (byte)'m', (byte)'o', (byte)'v', (byte)'e', 0x80 | 13 };
            OffX = Field(b, "x", 9);
            OffY = Field(b, "y", 9);
            OffZ = Field(b, "z", 9);
            OffRotY = Field(b, "rotY", 9);
            OffMoving = Field(b, "moving", 1);
            OffSitting = Field(b, "sitting", 1);
            OffSwimming = Field(b, "swimming", 1);
            OffCrouching = Field(b, "crouching", 1);
            OffProne = Field(b, "prone", 1);
            OffAiming = Field(b, "aiming", 1);
            OffAimPitch = Field(b, "aimPitch", 9);
            OffLean = Field(b, "lean", 9);
            OffGait = Field(b, "gait", 1);
            Template = b.ToArray();
        }

        /// <summary>Thêm khoá (fixstr) và chỗ trống cho giá trị; trả về vị trí giá trị. Kiểu giá trị điền sẵn: 9 byte = float64, 1 byte = fixint/bool.</summary>
        private static int Field(List<byte> b, string name, int valueBytes)
        {
            b.Add((byte)(0xa0 | name.Length));
            for (int i = 0; i < name.Length; i++) b.Add((byte)name[i]);
            int at = b.Count;
            if (valueBytes == 9) b.Add(0xcb);
            for (int i = 0; i < valueBytes - (valueBytes == 9 ? 1 : 0); i++) b.Add(0);
            return at;
        }

        /// <summary>Độ dài khung (byte), để test kiểm.</summary>
        public static int FrameLength => Template.Length;

        /// <summary>Gait nằm trong 0–127 thì mã hoá được bằng một byte (server chỉ nhận 0–7); ngoài khoảng đó dùng đường SDK.</summary>
        public static bool CanEncode(in MoveSample m) => m.gait <= 127;

        /// <summary>Khung `move` mới cho mẫu m (mảng mới mỗi lần).</summary>
        public static byte[] Encode(in MoveSample m)
        {
            byte[] f = (byte[])Template.Clone();
            PutDouble(f, OffX, m.x);
            PutDouble(f, OffY, m.y);
            PutDouble(f, OffZ, m.z);
            PutDouble(f, OffRotY, m.rotY);
            f[OffMoving] = Bool(m.moving);
            f[OffSitting] = Bool(m.sitting);
            f[OffSwimming] = Bool(m.swimming);
            f[OffCrouching] = Bool(m.crouching);
            f[OffProne] = Bool(m.prone);
            f[OffAiming] = Bool(m.aiming);
            PutDouble(f, OffAimPitch, m.aimPitch);
            PutDouble(f, OffLean, m.lean);
            f[OffGait] = (byte)m.gait;
            return f;
        }

        private static byte Bool(bool v) => v ? (byte)0xc3 : (byte)0xc2;

        private static void PutDouble(byte[] f, int at, double v)
        {
            // Float64 big-endian; byte 0xcb đã nằm sẵn ở at (trong khuôn). Giá trị bắt đầu sau nó.
            long bits = BitConverter.DoubleToInt64Bits(v);
            int p = at + 1;
            for (int i = 7; i >= 0; i--) f[p++] = (byte)(bits >> (i * 8));
        }
    }
}
