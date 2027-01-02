// 
// THIS FILE HAS BEEN GENERATED AUTOMATICALLY
// DO NOT CHANGE IT MANUALLY UNLESS YOU KNOW WHAT YOU'RE DOING
// 
// GENERATED USING @colyseus/schema 5.0.34
// 

namespace TenTides.Net.Schema {
	public partial class VehicleState : global::Colyseus.Schema.Schema {
#if UNITY_5_3_OR_NEWER
		[global::UnityEngine.Scripting.Preserve]
#endif
		public VehicleState() { }

		[global::Colyseus.Schema.Type(0, "string")]
		public string kind = "tank";

		[global::Colyseus.Schema.Type(1, "float32")]
		public double x = 0;

		[global::Colyseus.Schema.Type(2, "float32")]
		public double y = 0;

		[global::Colyseus.Schema.Type(3, "float32")]
		public double z = 0;

		[global::Colyseus.Schema.Type(4, "quantized", QuantizeMin = 0, QuantizeMax = 6.283185307179586, QuantizeBits = 16, QuantizeWrap = true)]
		public double rotY = 0;

		[global::Colyseus.Schema.Type(5, "quantized", QuantizeMin = 0, QuantizeMax = 6.283185307179586, QuantizeBits = 16, QuantizeWrap = true)]
		public double turret = 0;

		[global::Colyseus.Schema.Type(6, "quantized", QuantizeMin = -1.6, QuantizeMax = 1.6, QuantizeBits = 16, QuantizeWrap = false)]
		public double pitch = 0;

		[global::Colyseus.Schema.Type(7, "int16")]
		public short hp = 0;

		[global::Colyseus.Schema.Type(8, "string")]
		public string team = "";

		[global::Colyseus.Schema.Type(9, "string")]
		public string driver = "";

		[global::Colyseus.Schema.Type(10, "uint16")]
		public ushort shots = 0;

		[global::Colyseus.Schema.Type(11, "boolean")]
		public bool moving = false;

		[global::Colyseus.Schema.Type(12, "map", typeof(global::Colyseus.Schema.MapSchema<string>), "string")]
		public global::Colyseus.Schema.MapSchema<string> seats = new global::Colyseus.Schema.MapSchema<string>();

		[global::Colyseus.Schema.Type(13, "uint8")]
		public byte tracks = 0;

		[global::Colyseus.Schema.Type(14, "float32")]
		public double turret2 = 0;

		[global::Colyseus.Schema.Type(15, "float32")]
		public double pitch2 = 0;

		[global::Colyseus.Schema.Type(16, "float32")]
		public double tilt = 0;

		[global::Colyseus.Schema.Type(17, "float32")]
		public double roll = 0;

		[global::Colyseus.Schema.Type(18, "uint8")]
		public byte rockets = 0;

		[global::Colyseus.Schema.Type(19, "uint8")]
		public byte flares = 0;

		[global::Colyseus.Schema.Type(20, "uint8")]
		public byte alert = 0;

		[global::Colyseus.Schema.Type(21, "uint8")]
		public byte heat = 0;

		[global::Colyseus.Schema.Type(22, "boolean")]
		public bool jam = false;

		[global::Colyseus.Schema.Type(23, "uint8")]
		public byte heat2 = 0;

		[global::Colyseus.Schema.Type(24, "boolean")]
		public bool jam2 = false;

		[global::Colyseus.Schema.Type(25, "uint8")]
		public byte bombs = 0;
	}
}
