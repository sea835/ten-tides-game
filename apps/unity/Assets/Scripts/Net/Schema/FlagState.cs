// 
// THIS FILE HAS BEEN GENERATED AUTOMATICALLY
// DO NOT CHANGE IT MANUALLY UNLESS YOU KNOW WHAT YOU'RE DOING
// 
// GENERATED USING @colyseus/schema 5.0.34
// 

namespace TenTides.Net.Schema {
	public partial class FlagState : global::Colyseus.Schema.Schema {
#if UNITY_5_3_OR_NEWER
		[global::UnityEngine.Scripting.Preserve]
#endif
		public FlagState() { }

		[global::Colyseus.Schema.Type(0, "string")]
		public string name = "";

		[global::Colyseus.Schema.Type(1, "float32")]
		public double x = 0;

		[global::Colyseus.Schema.Type(2, "float32")]
		public double y = 0;

		[global::Colyseus.Schema.Type(3, "float32")]
		public double z = 0;

		[global::Colyseus.Schema.Type(4, "float32")]
		public double r = 15;

		[global::Colyseus.Schema.Type(5, "string")]
		public string owner = "";

		[global::Colyseus.Schema.Type(6, "float32")]
		public double progress = 0;

		[global::Colyseus.Schema.Type(7, "uint8")]
		public byte blue = 0;

		[global::Colyseus.Schema.Type(8, "uint8")]
		public byte red = 0;

		[global::Colyseus.Schema.Type(9, "boolean")]
		public bool open = true;

		[global::Colyseus.Schema.Type(10, "uint8")]
		public byte opensIn = 0;

		[global::Colyseus.Schema.Type(11, "boolean")]
		public bool power = true;
	}
}
