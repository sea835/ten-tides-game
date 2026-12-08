// 
// THIS FILE HAS BEEN GENERATED AUTOMATICALLY
// DO NOT CHANGE IT MANUALLY UNLESS YOU KNOW WHAT YOU'RE DOING
// 
// GENERATED USING @colyseus/schema 5.0.34
// 

namespace TenTides.Net.Schema {
	public partial class LogEntryState : global::Colyseus.Schema.Schema {
#if UNITY_5_3_OR_NEWER
		[global::UnityEngine.Scripting.Preserve]
#endif
		public LogEntryState() { }

		[global::Colyseus.Schema.Type(0, "string")]
		public string kind = "";

		[global::Colyseus.Schema.Type(1, "uint8")]
		public byte day = 0;

		[global::Colyseus.Schema.Type(2, "string")]
		public string playerId = "";

		[global::Colyseus.Schema.Type(3, "array", typeof(global::Colyseus.Schema.ArraySchema<string>), "string")]
		public global::Colyseus.Schema.ArraySchema<string> players = new global::Colyseus.Schema.ArraySchema<string>();

		[global::Colyseus.Schema.Type(4, "array", typeof(global::Colyseus.Schema.ArraySchema<string>), "string")]
		public global::Colyseus.Schema.ArraySchema<string> others = new global::Colyseus.Schema.ArraySchema<string>();

		[global::Colyseus.Schema.Type(5, "array", typeof(global::Colyseus.Schema.ArraySchema<EffectState>))]
		public global::Colyseus.Schema.ArraySchema<EffectState> effects = new global::Colyseus.Schema.ArraySchema<EffectState>();

		[global::Colyseus.Schema.Type(6, "array", typeof(global::Colyseus.Schema.ArraySchema<string>), "string")]
		public global::Colyseus.Schema.ArraySchema<string> starving = new global::Colyseus.Schema.ArraySchema<string>();

		[global::Colyseus.Schema.Type(7, "string")]
		public string anchorId = "";

		[global::Colyseus.Schema.Type(8, "string")]
		public string cardId = "";

		[global::Colyseus.Schema.Type(9, "string")]
		public string choiceId = "";

		[global::Colyseus.Schema.Type(10, "uint8")]
		public byte roll = 0;

		[global::Colyseus.Schema.Type(11, "array", typeof(global::Colyseus.Schema.ArraySchema<ModifierState>))]
		public global::Colyseus.Schema.ArraySchema<ModifierState> modifiers = new global::Colyseus.Schema.ArraySchema<ModifierState>();

		[global::Colyseus.Schema.Type(12, "int16")]
		public short total = 0;

		[global::Colyseus.Schema.Type(13, "uint8")]
		public byte dc = 0;

		[global::Colyseus.Schema.Type(14, "boolean")]
		public bool success = false;

		[global::Colyseus.Schema.Type(15, "array", typeof(global::Colyseus.Schema.ArraySchema<string>), "string")]
		public global::Colyseus.Schema.ArraySchema<string> wouldPassWith = new global::Colyseus.Schema.ArraySchema<string>();

		[global::Colyseus.Schema.Type(16, "uint8")]
		public byte rerolledFrom = 0;

		[global::Colyseus.Schema.Type(17, "string")]
		public string dropped = "";

		[global::Colyseus.Schema.Type(18, "boolean")]
		public bool exploded = false;

		[global::Colyseus.Schema.Type(19, "int16")]
		public short amount = 0;

		[global::Colyseus.Schema.Type(20, "string")]
		public string ration = "";

		[global::Colyseus.Schema.Type(21, "string")]
		public string nominee = "";

		[global::Colyseus.Schema.Type(22, "string")]
		public string source = "";

		[global::Colyseus.Schema.Type(23, "string")]
		public string refId = "";

		[global::Colyseus.Schema.Type(24, "string")]
		public string defId = "";

		[global::Colyseus.Schema.Type(25, "boolean")]
		public bool dodged = false;

		[global::Colyseus.Schema.Type(26, "string")]
		public string building = "";
	}
}
