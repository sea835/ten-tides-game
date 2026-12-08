// 
// THIS FILE HAS BEEN GENERATED AUTOMATICALLY
// DO NOT CHANGE IT MANUALLY UNLESS YOU KNOW WHAT YOU'RE DOING
// 
// GENERATED USING @colyseus/schema 5.0.34
// 

namespace TenTides.Net.Schema {
	public partial class ShipState : global::Colyseus.Schema.Schema {
#if UNITY_5_3_OR_NEWER
		[global::UnityEngine.Scripting.Preserve]
#endif
		public ShipState() { }

		[global::Colyseus.Schema.Type(0, "string")]
		public string cls = "battleship";

		[global::Colyseus.Schema.Type(1, "string")]
		public string team = "";

		[global::Colyseus.Schema.Type(2, "float32")]
		public double x = 0;

		[global::Colyseus.Schema.Type(3, "float32")]
		public double y = 0;

		[global::Colyseus.Schema.Type(4, "float32")]
		public double z = 0;

		[global::Colyseus.Schema.Type(5, "quantized", QuantizeMin = 0, QuantizeMax = 6.283185307179586, QuantizeBits = 16, QuantizeWrap = true)]
		public double rotY = 0;

		[global::Colyseus.Schema.Type(6, "float32")]
		public double speed = 0;

		[global::Colyseus.Schema.Type(7, "float32")]
		public double throttle = 0;

		[global::Colyseus.Schema.Type(8, "float32")]
		public double rudder = 0;

		[global::Colyseus.Schema.Type(9, "int16")]
		public short hp = 0;

		[global::Colyseus.Schema.Type(10, "int16")]
		public short maxHp = 0;

		[global::Colyseus.Schema.Type(11, "map", typeof(global::Colyseus.Schema.MapSchema<byte>), "uint8")]
		public global::Colyseus.Schema.MapSchema<byte> parts = new global::Colyseus.Schema.MapSchema<byte>();

		[global::Colyseus.Schema.Type(12, "map", typeof(global::Colyseus.Schema.MapSchema<byte>), "uint8")]
		public global::Colyseus.Schema.MapSchema<byte> fires = new global::Colyseus.Schema.MapSchema<byte>();

		[global::Colyseus.Schema.Type(13, "map", typeof(global::Colyseus.Schema.MapSchema<double>), "float32")]
		public global::Colyseus.Schema.MapSchema<double> cool = new global::Colyseus.Schema.MapSchema<double>();

		[global::Colyseus.Schema.Type(14, "map", typeof(global::Colyseus.Schema.MapSchema<string>), "string")]
		public global::Colyseus.Schema.MapSchema<string> crew = new global::Colyseus.Schema.MapSchema<string>();

		[global::Colyseus.Schema.Type(15, "float32")]
		public double aimX = 0;

		[global::Colyseus.Schema.Type(16, "float32")]
		public double aimZ = 0;

		[global::Colyseus.Schema.Type(17, "float32")]
		public double aimPitch = 0;

		[global::Colyseus.Schema.Type(18, "float32")]
		public double aaYaw = 0;

		[global::Colyseus.Schema.Type(19, "float32")]
		public double aaPitch = 0;

		[global::Colyseus.Schema.Type(20, "boolean")]
		public bool dive = false;

		[global::Colyseus.Schema.Type(21, "float32")]
		public double depth = -9;

		[global::Colyseus.Schema.Type(22, "uint8")]
		public byte air = 100;

		[global::Colyseus.Schema.Type(23, "float32")]
		public double decoy = 0;

		[global::Colyseus.Schema.Type(24, "float32")]
		public double jetWait = 0;

		[global::Colyseus.Schema.Type(25, "string")]
		public string jet = "";

		[global::Colyseus.Schema.Type(26, "uint16")]
		public ushort shots = 0;

		[global::Colyseus.Schema.Type(27, "uint16")]
		public ushort aaShots = 0;

		[global::Colyseus.Schema.Type(28, "boolean")]
		public bool sunk = false;
	}
}
