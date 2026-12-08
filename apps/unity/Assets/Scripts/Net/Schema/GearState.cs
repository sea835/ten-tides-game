// 
// THIS FILE HAS BEEN GENERATED AUTOMATICALLY
// DO NOT CHANGE IT MANUALLY UNLESS YOU KNOW WHAT YOU'RE DOING
// 
// GENERATED USING @colyseus/schema 5.0.34
// 

namespace TenTides.Net.Schema {
	public partial class GearState : global::Colyseus.Schema.Schema {
#if UNITY_5_3_OR_NEWER
		[global::UnityEngine.Scripting.Preserve]
#endif
		public GearState() { }

		[global::Colyseus.Schema.Type(0, "string")]
		public string cls = "";

		[global::Colyseus.Schema.Type(1, "uint8")]
		public byte n1 = 0;

		[global::Colyseus.Schema.Type(2, "uint8")]
		public byte n2 = 0;

		[global::Colyseus.Schema.Type(3, "float32")]
		public double boost = 0;

		[global::Colyseus.Schema.Type(4, "uint16")]
		public ushort tp = 0;

		[global::Colyseus.Schema.Type(5, "boolean")]
		public bool jugg = false;

		[global::Colyseus.Schema.Type(6, "boolean")]
		public bool aa = false;
	}
}
