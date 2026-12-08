using System;
using System.Collections.Generic;
using System.Reflection;
using GameDevWare.Serialization;
using GameDevWare.Serialization.MessagePack;

namespace TenTides.Net
{
    /// <summary>
    /// Server (msgpackr) ghi JS `undefined` thành fixext1 type 0 (d4 00 00). Bộ đọc của Colyseus SDK không có handler
    /// cho type đó nên lỗi cả message. Handler này bọc handler mặc định của SDK và đổi nó thành null.
    /// Cài đặt bằng setter private của MsgPack.ExtensionTypeHandler (không sửa package).
    /// </summary>
    public sealed class UndefinedAwareExtensionHandler : MessagePackExtensionTypeHandler
    {
        public const sbyte UndefinedExtType = 0;

        private readonly MessagePackExtensionTypeHandler _inner;

        public UndefinedAwareExtensionHandler(MessagePackExtensionTypeHandler inner)
        {
            _inner = inner ?? throw new ArgumentNullException(nameof(inner));
        }

        public override IEnumerable<Type> ExtensionTypes => _inner.ExtensionTypes;

        public override bool TryRead(sbyte type, ArraySegment<byte> data, out object value)
        {
            if (type == UndefinedExtType && data.Count == 1)
            {
                value = null;
                return true;
            }

            return _inner.TryRead(type, data, out value);
        }

        public override bool TryWrite(object value, out sbyte type, ref ArraySegment<byte> data)
        {
            return _inner.TryWrite(value, out type, ref data);
        }

        /// <summary>Cài một lần cho cả tiến trình; SerializationContext mới của SDK sẽ lấy handler này.</summary>
        public static void Install()
        {
            if (MsgPack.ExtensionTypeHandler is UndefinedAwareExtensionHandler)
            {
                return;
            }

            PropertyInfo prop = typeof(MsgPack).GetProperty(nameof(MsgPack.ExtensionTypeHandler), BindingFlags.Public | BindingFlags.Static);
            prop.GetSetMethod(nonPublic: true).Invoke(null, new object[] { new UndefinedAwareExtensionHandler(MsgPack.ExtensionTypeHandler) });
        }
    }
}
