// 
// THIS FILE HAS BEEN GENERATED AUTOMATICALLY
// DO NOT CHANGE IT MANUALLY UNLESS YOU KNOW WHAT YOU'RE DOING
// 
// GENERATED USING @colyseus/schema 5.0.34
// 

namespace TenTides.Net.Schema {
	public partial class BadgeState : global::Colyseus.Schema.Schema {
#if UNITY_5_3_OR_NEWER
		[global::UnityEngine.Scripting.Preserve]
#endif
		public BadgeState() { }

		[global::Colyseus.Schema.Type(0, "uint8")]
		public byte rank = 0;

		[global::Colyseus.Schema.Type(1, "string")]
		public string card = "";

		[global::Colyseus.Schema.Type(2, "string")]
		public string emblem = "";
	}
}
