// 
// THIS FILE HAS BEEN GENERATED AUTOMATICALLY
// DO NOT CHANGE IT MANUALLY UNLESS YOU KNOW WHAT YOU'RE DOING
// 
// GENERATED USING @colyseus/schema 5.0.34
// 

namespace TenTides.Net.Schema {
	public partial class RevealState : global::Colyseus.Schema.Schema {
#if UNITY_5_3_OR_NEWER
		[global::UnityEngine.Scripting.Preserve]
#endif
		public RevealState() { }

		[global::Colyseus.Schema.Type(0, "map", typeof(global::Colyseus.Schema.MapSchema<string>), "string")]
		public global::Colyseus.Schema.MapSchema<string> roles = new global::Colyseus.Schema.MapSchema<string>();

		[global::Colyseus.Schema.Type(1, "array", typeof(global::Colyseus.Schema.ArraySchema<NightRecordState>))]
		public global::Colyseus.Schema.ArraySchema<NightRecordState> nights = new global::Colyseus.Schema.ArraySchema<NightRecordState>();

		[global::Colyseus.Schema.Type(2, "array", typeof(global::Colyseus.Schema.ArraySchema<LootState>))]
		public global::Colyseus.Schema.ArraySchema<LootState> loot = new global::Colyseus.Schema.ArraySchema<LootState>();

		[global::Colyseus.Schema.Type(3, "uint8")]
		public byte signals = 0;

		[global::Colyseus.Schema.Type(4, "uint8")]
		public byte deceit = 0;

		[global::Colyseus.Schema.Type(5, "array", typeof(global::Colyseus.Schema.ArraySchema<string>), "string")]
		public global::Colyseus.Schema.ArraySchema<string> tied = new global::Colyseus.Schema.ArraySchema<string>();

		[global::Colyseus.Schema.Type(6, "array", typeof(global::Colyseus.Schema.ArraySchema<AwardState>))]
		public global::Colyseus.Schema.ArraySchema<AwardState> awards = new global::Colyseus.Schema.ArraySchema<AwardState>();

		[global::Colyseus.Schema.Type(7, "array", typeof(global::Colyseus.Schema.ArraySchema<NightRecordState>))]
		public global::Colyseus.Schema.ArraySchema<NightRecordState> suspicions = new global::Colyseus.Schema.ArraySchema<NightRecordState>();

		[global::Colyseus.Schema.Type(8, "array", typeof(global::Colyseus.Schema.ArraySchema<NightRecordState>))]
		public global::Colyseus.Schema.ArraySchema<NightRecordState> stars = new global::Colyseus.Schema.ArraySchema<NightRecordState>();
	}
}
