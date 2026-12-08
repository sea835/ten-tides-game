using GameDevWare.Serialization;
using NUnit.Framework;
using TenTides.Net;

namespace TenTides.Tests.EditMode
{
    public class NetMsgPackTests
    {
        private sealed class UndefinedProbe
        {
            public double? amount;
            public string label;
            public double x;
        }

        [Test]
        public void ExtType0_JsUndefined_DoesNotBreakDecode()
        {
            UndefinedAwareExtensionHandler.Install();

            // fixmap(3) { "amount": d4 00 00 (msgpackr undefined), "label": d4 00 00, "x": 1.5 (float64) }
            byte[] payload =
            {
                0x83,
                0xa6, (byte)'a', (byte)'m', (byte)'o', (byte)'u', (byte)'n', (byte)'t',
                0xd4, 0x00, 0x00,
                0xa5, (byte)'l', (byte)'a', (byte)'b', (byte)'e', (byte)'l',
                0xd4, 0x00, 0x00,
                0xa1, (byte)'x',
                0xcb, 0x3f, 0xf8, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
            };

            UndefinedProbe probe = MsgPack.Deserialize<UndefinedProbe>(payload, 0, payload.Length);

            Assert.IsNotNull(probe);
            Assert.AreEqual(1.5, probe.x, 1e-9);
            // Bộ đọc SDK đặt giá trị ext thành StringLiteral nên handler không thể ra JsonToken.Null:
            // field nhận giá trị mặc định của kiểu (0 cho double?, "" cho string), không lỗi.
            Assert.AreEqual(0.0, probe.amount.GetValueOrDefault(), 0.0);
            Assert.That(probe.label, Is.Null.Or.Empty);
        }
    }
}
