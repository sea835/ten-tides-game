// 
// THIS FILE HAS BEEN GENERATED AUTOMATICALLY
// DO NOT CHANGE IT MANUALLY UNLESS YOU KNOW WHAT YOU'RE DOING
// 
// GENERATED USING @colyseus/schema 5.0.34
// 

namespace TenTides.Net.Schema {
	public partial class ZoneState : global::Colyseus.Schema.Schema {
#if UNITY_5_3_OR_NEWER
		[global::UnityEngine.Scripting.Preserve]
#endif
		public ZoneState() { }

		[global::Colyseus.Schema.Type(0, "float32")]
		public double x = 0;

		[global::Colyseus.Schema.Type(1, "float32")]
		public double z = 0;

		[global::Colyseus.Schema.Type(2, "float32")]
		public double r = 0;

		[global::Colyseus.Schema.Type(3, "float32")]
		public double nx = 0;

		[global::Colyseus.Schema.Type(4, "float32")]
		public double nz = 0;

		[global::Colyseus.Schema.Type(5, "float32")]
		public double nr = 0;

		[global::Colyseus.Schema.Type(6, "uint8")]
		public byte stage = 0;

		[global::Colyseus.Schema.Type(7, "boolean")]
		public bool shrinking = false;

		[global::Colyseus.Schema.Type(8, "uint16")]
		public ushort timeLeft = 0;

		[global::Colyseus.Schema.Type(9, "float32")]
		public double dps = 0;
	}
}
