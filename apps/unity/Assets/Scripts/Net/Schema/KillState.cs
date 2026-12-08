// 
// THIS FILE HAS BEEN GENERATED AUTOMATICALLY
// DO NOT CHANGE IT MANUALLY UNLESS YOU KNOW WHAT YOU'RE DOING
// 
// GENERATED USING @colyseus/schema 5.0.34
// 

namespace TenTides.Net.Schema {
	public partial class KillState : global::Colyseus.Schema.Schema {
#if UNITY_5_3_OR_NEWER
		[global::UnityEngine.Scripting.Preserve]
#endif
		public KillState() { }

		[global::Colyseus.Schema.Type(0, "string")]
		public string killer = "";

		[global::Colyseus.Schema.Type(1, "string")]
		public string victim = "";

		[global::Colyseus.Schema.Type(2, "string")]
		public string weapon = "";

		[global::Colyseus.Schema.Type(3, "boolean")]
		public bool headshot = false;

		[global::Colyseus.Schema.Type(4, "uint32")]
		public uint n = 0;
	}
}
