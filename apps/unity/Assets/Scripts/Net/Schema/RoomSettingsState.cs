// 
// THIS FILE HAS BEEN GENERATED AUTOMATICALLY
// DO NOT CHANGE IT MANUALLY UNLESS YOU KNOW WHAT YOU'RE DOING
// 
// GENERATED USING @colyseus/schema 5.0.34
// 

namespace TenTides.Net.Schema {
	public partial class RoomSettingsState : global::Colyseus.Schema.Schema {
#if UNITY_5_3_OR_NEWER
		[global::UnityEngine.Scripting.Preserve]
#endif
		public RoomSettingsState() { }

		[global::Colyseus.Schema.Type(0, "string")]
		public string weatherPick = "random";

		[global::Colyseus.Schema.Type(1, "string")]
		public string timePick = "random";

		[global::Colyseus.Schema.Type(2, "uint16")]
		public ushort warTickets = 300;

		[global::Colyseus.Schema.Type(3, "boolean")]
		public bool vehiclesEnabled = true;

		[global::Colyseus.Schema.Type(4, "string")]
		public string warMap = "frontier";

		[global::Colyseus.Schema.Type(5, "string")]
		public string shipBlue = "battleship";

		[global::Colyseus.Schema.Type(6, "string")]
		public string shipRed = "destroyer";
	}
}
