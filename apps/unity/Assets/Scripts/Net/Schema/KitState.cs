// 
// THIS FILE HAS BEEN GENERATED AUTOMATICALLY
// DO NOT CHANGE IT MANUALLY UNLESS YOU KNOW WHAT YOU'RE DOING
// 
// GENERATED USING @colyseus/schema 5.0.34
// 

namespace TenTides.Net.Schema {
	public partial class KitState : global::Colyseus.Schema.Schema {
#if UNITY_5_3_OR_NEWER
		[global::UnityEngine.Scripting.Preserve]
#endif
		public KitState() { }

		[global::Colyseus.Schema.Type(0, "uint32")]
		public uint money = 0;

		[global::Colyseus.Schema.Type(1, "string")]
		public string primary1 = "";

		[global::Colyseus.Schema.Type(2, "string")]
		public string primary2 = "";

		[global::Colyseus.Schema.Type(3, "string")]
		public string pistol = "";

		[global::Colyseus.Schema.Type(4, "uint16")]
		public ushort mag1 = 0;

		[global::Colyseus.Schema.Type(5, "uint16")]
		public ushort mag2 = 0;

		[global::Colyseus.Schema.Type(6, "uint16")]
		public ushort magP = 0;

		[global::Colyseus.Schema.Type(7, "string")]
		public string sight1 = "";

		[global::Colyseus.Schema.Type(8, "string")]
		public string sight2 = "";

		[global::Colyseus.Schema.Type(9, "string")]
		public string sightP = "";

		[global::Colyseus.Schema.Type(10, "string")]
		public string att1 = "";

		[global::Colyseus.Schema.Type(11, "string")]
		public string att2 = "";

		[global::Colyseus.Schema.Type(12, "string")]
		public string attP = "";

		[global::Colyseus.Schema.Type(13, "string")]
		public string active = "";

		[global::Colyseus.Schema.Type(14, "map", typeof(global::Colyseus.Schema.MapSchema<ushort>), "uint16")]
		public global::Colyseus.Schema.MapSchema<ushort> ammo = new global::Colyseus.Schema.MapSchema<ushort>();

		[global::Colyseus.Schema.Type(15, "uint8")]
		public byte frag = 0;

		[global::Colyseus.Schema.Type(16, "uint8")]
		public byte smoke = 0;

		[global::Colyseus.Schema.Type(17, "uint8")]
		public byte flash = 0;

		[global::Colyseus.Schema.Type(18, "uint8")]
		public byte mine = 0;

		[global::Colyseus.Schema.Type(19, "uint8")]
		public byte bandage = 0;

		[global::Colyseus.Schema.Type(20, "uint8")]
		public byte medkit = 0;

		[global::Colyseus.Schema.Type(21, "uint8")]
		public byte armor = 0;

		[global::Colyseus.Schema.Type(22, "uint16")]
		public ushort armorHp = 0;

		[global::Colyseus.Schema.Type(23, "uint8")]
		public byte helmet = 0;

		[global::Colyseus.Schema.Type(24, "uint16")]
		public ushort helmetHp = 0;

		[global::Colyseus.Schema.Type(25, "string")]
		public string outfit = "woodland";

		[global::Colyseus.Schema.Type(26, "boolean")]
		public bool reloading = false;

		[global::Colyseus.Schema.Type(27, "string")]
		public string healing = "";
	}
}
