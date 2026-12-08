// 
// THIS FILE HAS BEEN GENERATED AUTOMATICALLY
// DO NOT CHANGE IT MANUALLY UNLESS YOU KNOW WHAT YOU'RE DOING
// 
// GENERATED USING @colyseus/schema 5.0.34
// 

namespace TenTides.Net.Schema {
	public partial class EffectState : global::Colyseus.Schema.Schema {
#if UNITY_5_3_OR_NEWER
		[global::UnityEngine.Scripting.Preserve]
#endif
		public EffectState() { }

		[global::Colyseus.Schema.Type(0, "string")]
		public string type = "";

		[global::Colyseus.Schema.Type(1, "int16")]
		public short amount = 0;

		[global::Colyseus.Schema.Type(2, "string")]
		public string playerId = "";

		[global::Colyseus.Schema.Type(3, "string")]
		public string itemId = "";
	}
}
