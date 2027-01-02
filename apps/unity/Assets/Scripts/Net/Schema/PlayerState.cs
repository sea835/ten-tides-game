// 
// THIS FILE HAS BEEN GENERATED AUTOMATICALLY
// DO NOT CHANGE IT MANUALLY UNLESS YOU KNOW WHAT YOU'RE DOING
// 
// GENERATED USING @colyseus/schema 5.0.34
// 

namespace TenTides.Net.Schema {
	public partial class PlayerState : global::Colyseus.Schema.Schema {
#if UNITY_5_3_OR_NEWER
		[global::UnityEngine.Scripting.Preserve]
#endif
		public PlayerState() { }

		[global::Colyseus.Schema.Type(0, "string")]
		public string name = "";

		[global::Colyseus.Schema.Type(1, "string")]
		public string color = "#ffffff";

		[global::Colyseus.Schema.Type(2, "string")]
		public string sessionId = "";

		[global::Colyseus.Schema.Type(3, "float32")]
		public double x = 0;

		[global::Colyseus.Schema.Type(4, "float32")]
		public double y = 0;

		[global::Colyseus.Schema.Type(5, "float32")]
		public double z = 0;

		[global::Colyseus.Schema.Type(6, "quantized", QuantizeMin = 0, QuantizeMax = 6.283185307179586, QuantizeBits = 16, QuantizeWrap = true)]
		public double rotY = 0;

		[global::Colyseus.Schema.Type(7, "boolean")]
		public bool moving = false;

		[global::Colyseus.Schema.Type(8, "boolean")]
		public bool sitting = false;

		[global::Colyseus.Schema.Type(9, "boolean")]
		public bool swimming = false;

		[global::Colyseus.Schema.Type(10, "uint8")]
		public byte breath = 100;

		[global::Colyseus.Schema.Type(11, "string")]
		public string held = "";

		[global::Colyseus.Schema.Type(12, "string")]
		public string act = "";

		[global::Colyseus.Schema.Type(13, "uint16")]
		public ushort actN = 0;

		[global::Colyseus.Schema.Type(14, "float32")]
		public double stun = 0;

		[global::Colyseus.Schema.Type(15, "float32")]
		public double dizzy = 0;

		[global::Colyseus.Schema.Type(16, "float32")]
		public double blind = 0;

		[global::Colyseus.Schema.Type(17, "string")]
		public string climbing = "";

		[global::Colyseus.Schema.Type(18, "boolean")]
		public bool connected = true;

		[global::Colyseus.Schema.Type(19, "string")]
		public string background = "";

		[global::Colyseus.Schema.Type(20, "string")]
		public string flaw = "";

		[global::Colyseus.Schema.Type(21, "string")]
		public string bio = "";

		[global::Colyseus.Schema.Type(22, "boolean")]
		public bool created = false;

		[global::Colyseus.Schema.Type(23, "boolean")]
		public bool overweight = false;

		[global::Colyseus.Schema.Type(24, "map", typeof(global::Colyseus.Schema.MapSchema<byte>), "uint8")]
		public global::Colyseus.Schema.MapSchema<byte> stats = new global::Colyseus.Schema.MapSchema<byte>();

		[global::Colyseus.Schema.Type(25, "int16")]
		public short hp = 0;

		[global::Colyseus.Schema.Type(26, "int16")]
		public short maxHp = 0;

		[global::Colyseus.Schema.Type(27, "uint8")]
		public byte hunger = 0;

		[global::Colyseus.Schema.Type(28, "uint8")]
		public byte morale = 0;

		[global::Colyseus.Schema.Type(29, "uint8")]
		public byte stamina = 0;

		[global::Colyseus.Schema.Type(30, "array", typeof(global::Colyseus.Schema.ArraySchema<string>), "string")]
		public global::Colyseus.Schema.ArraySchema<string> items = new global::Colyseus.Schema.ArraySchema<string>();

		[global::Colyseus.Schema.Type(31, "boolean")]
		public bool alive = true;

		[global::Colyseus.Schema.Type(32, "boolean")]
		public bool lost = false;

		[global::Colyseus.Schema.Type(33, "boolean")]
		public bool tied = false;

		[global::Colyseus.Schema.Type(34, "ref", typeof(KitState))]
		public KitState kit = null;

		[global::Colyseus.Schema.Type(35, "uint16")]
		public ushort kills = 0;

		[global::Colyseus.Schema.Type(36, "boolean")]
		public bool crouching = false;

		[global::Colyseus.Schema.Type(37, "boolean")]
		public bool prone = false;

		[global::Colyseus.Schema.Type(38, "boolean")]
		public bool aiming = false;

		[global::Colyseus.Schema.Type(39, "quantized", QuantizeMin = -2, QuantizeMax = 2, QuantizeBits = 16, QuantizeWrap = false)]
		public double aimPitch = 0;

		[global::Colyseus.Schema.Type(40, "float32")]
		public double lean = 0;

		[global::Colyseus.Schema.Type(41, "uint8")]
		public byte gait = 0;

		[global::Colyseus.Schema.Type(42, "uint16")]
		public ushort shots = 0;

		[global::Colyseus.Schema.Type(43, "boolean")]
		public bool bot = false;

		[global::Colyseus.Schema.Type(44, "map", typeof(global::Colyseus.Schema.MapSchema<string>), "string")]
		public global::Colyseus.Schema.MapSchema<string> skins = new global::Colyseus.Schema.MapSchema<string>();

		[global::Colyseus.Schema.Type(45, "string")]
		public string team = "";

		[global::Colyseus.Schema.Type(46, "string")]
		public string role = "";

		[global::Colyseus.Schema.Type(47, "string")]
		public string vehicle = "";

		[global::Colyseus.Schema.Type(48, "float32")]
		public double respawn = 0;

		[global::Colyseus.Schema.Type(49, "ref", typeof(BadgeState))]
		public BadgeState badge = null;

		[global::Colyseus.Schema.Type(50, "ref", typeof(GearState))]
		public GearState gear = null;

		[global::Colyseus.Schema.Type(51, "uint16")]
		public ushort wounds = 0;

		[global::Colyseus.Schema.Type(52, "string")]
		public string dragBy = "";
	}
}
