// 
// THIS FILE HAS BEEN GENERATED AUTOMATICALLY
// DO NOT CHANGE IT MANUALLY UNLESS YOU KNOW WHAT YOU'RE DOING
// 
// GENERATED USING @colyseus/schema 5.0.34
// 

namespace TenTides.Net.Schema {
	public partial class NavalUnitState : global::Colyseus.Schema.Schema {
#if UNITY_5_3_OR_NEWER
		[global::UnityEngine.Scripting.Preserve]
#endif
		public NavalUnitState() { }

		[global::Colyseus.Schema.Type(0, "string")]
		public string kind = "torpedo";

		[global::Colyseus.Schema.Type(1, "string")]
		public string team = "";

		[global::Colyseus.Schema.Type(2, "string")]
		public string owner = "";

		[global::Colyseus.Schema.Type(3, "string")]
		public string ship = "";

		[global::Colyseus.Schema.Type(4, "float32")]
		public double x = 0;

		[global::Colyseus.Schema.Type(5, "float32")]
		public double y = 0;

		[global::Colyseus.Schema.Type(6, "float32")]
		public double z = 0;

		[global::Colyseus.Schema.Type(7, "float32")]
		public double yaw = 0;

		[global::Colyseus.Schema.Type(8, "float32")]
		public double pitch = 0;

		[global::Colyseus.Schema.Type(9, "float32")]
		public double roll = 0;

		[global::Colyseus.Schema.Type(10, "float32")]
		public double speed = 0;

		[global::Colyseus.Schema.Type(11, "int16")]
		public short hp = 0;

		[global::Colyseus.Schema.Type(12, "uint8")]
		public byte bombs = 0;

		[global::Colyseus.Schema.Type(13, "uint8")]
		public byte cluster = 0;

		[global::Colyseus.Schema.Type(14, "uint8")]
		public byte torps = 0;

		[global::Colyseus.Schema.Type(15, "uint8")]
		public byte rockets = 0;

		[global::Colyseus.Schema.Type(16, "boolean")]
		public bool auto = false;
	}
}
