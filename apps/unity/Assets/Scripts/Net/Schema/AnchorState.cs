// 
// THIS FILE HAS BEEN GENERATED AUTOMATICALLY
// DO NOT CHANGE IT MANUALLY UNLESS YOU KNOW WHAT YOU'RE DOING
// 
// GENERATED USING @colyseus/schema 5.0.34
// 

namespace TenTides.Net.Schema {
	public partial class AnchorState : global::Colyseus.Schema.Schema {
#if UNITY_5_3_OR_NEWER
		[global::UnityEngine.Scripting.Preserve]
#endif
		public AnchorState() { }

		[global::Colyseus.Schema.Type(0, "string")]
		public string cardId = "";

		[global::Colyseus.Schema.Type(1, "string")]
		public string status = "open";

		[global::Colyseus.Schema.Type(2, "array", typeof(global::Colyseus.Schema.ArraySchema<string>), "string")]
		public global::Colyseus.Schema.ArraySchema<string> participants = new global::Colyseus.Schema.ArraySchema<string>();

		[global::Colyseus.Schema.Type(3, "uint8")]
		public byte timeLeft = 0;
	}
}
