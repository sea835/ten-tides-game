// 
// THIS FILE HAS BEEN GENERATED AUTOMATICALLY
// DO NOT CHANGE IT MANUALLY UNLESS YOU KNOW WHAT YOU'RE DOING
// 
// GENERATED USING @colyseus/schema 5.0.34
// 

namespace TenTides.Net.Schema {
	public partial class TieBallotState : global::Colyseus.Schema.Schema {
#if UNITY_5_3_OR_NEWER
		[global::UnityEngine.Scripting.Preserve]
#endif
		public TieBallotState() { }

		[global::Colyseus.Schema.Type(0, "string")]
		public string nominator = "";

		[global::Colyseus.Schema.Type(1, "string")]
		public string nominee = "";

		[global::Colyseus.Schema.Type(2, "array", typeof(global::Colyseus.Schema.ArraySchema<string>), "string")]
		public global::Colyseus.Schema.ArraySchema<string> cast = new global::Colyseus.Schema.ArraySchema<string>();

		[global::Colyseus.Schema.Type(3, "boolean")]
		public bool revealed = false;

		[global::Colyseus.Schema.Type(4, "array", typeof(global::Colyseus.Schema.ArraySchema<string>), "string")]
		public global::Colyseus.Schema.ArraySchema<string> yes = new global::Colyseus.Schema.ArraySchema<string>();

		[global::Colyseus.Schema.Type(5, "array", typeof(global::Colyseus.Schema.ArraySchema<string>), "string")]
		public global::Colyseus.Schema.ArraySchema<string> no = new global::Colyseus.Schema.ArraySchema<string>();
	}
}
