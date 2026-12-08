// 
// THIS FILE HAS BEEN GENERATED AUTOMATICALLY
// DO NOT CHANGE IT MANUALLY UNLESS YOU KNOW WHAT YOU'RE DOING
// 
// GENERATED USING @colyseus/schema 5.0.34
// 

namespace TenTides.Net.Schema {
	public partial class NavalState : global::Colyseus.Schema.Schema {
#if UNITY_5_3_OR_NEWER
		[global::UnityEngine.Scripting.Preserve]
#endif
		public NavalState() { }

		[global::Colyseus.Schema.Type(0, "map", typeof(global::Colyseus.Schema.MapSchema<ShipState>))]
		public global::Colyseus.Schema.MapSchema<ShipState> ships = new global::Colyseus.Schema.MapSchema<ShipState>();

		[global::Colyseus.Schema.Type(1, "map", typeof(global::Colyseus.Schema.MapSchema<NavalUnitState>))]
		public global::Colyseus.Schema.MapSchema<NavalUnitState> units = new global::Colyseus.Schema.MapSchema<NavalUnitState>();

		[global::Colyseus.Schema.Type(2, "uint16")]
		public ushort timeLeft = 0;
	}
}
