// 
// THIS FILE HAS BEEN GENERATED AUTOMATICALLY
// DO NOT CHANGE IT MANUALLY UNLESS YOU KNOW WHAT YOU'RE DOING
// 
// GENERATED USING @colyseus/schema 5.0.34
// 

namespace TenTides.Net.Schema {
	public partial class IslandState : global::Colyseus.Schema.Schema {
#if UNITY_5_3_OR_NEWER
		[global::UnityEngine.Scripting.Preserve]
#endif
		public IslandState() { }

		[global::Colyseus.Schema.Type(0, "uint32")]
		public uint worldSeed = 0;

		[global::Colyseus.Schema.Type(1, "string")]
		public string mode = "story";

		[global::Colyseus.Schema.Type(2, "float32")]
		public double clock = 0.35;

		[global::Colyseus.Schema.Type(3, "ref", typeof(NavalState))]
		public NavalState naval = null;

		[global::Colyseus.Schema.Type(4, "ref", typeof(RoomSettingsState))]
		public RoomSettingsState settings = null;

		[global::Colyseus.Schema.Type(5, "ref", typeof(ZoneState))]
		public ZoneState zone = null;

		[global::Colyseus.Schema.Type(6, "array", typeof(global::Colyseus.Schema.ArraySchema<KillState>))]
		public global::Colyseus.Schema.ArraySchema<KillState> feed = new global::Colyseus.Schema.ArraySchema<KillState>();

		[global::Colyseus.Schema.Type(7, "map", typeof(global::Colyseus.Schema.MapSchema<SmokeState>))]
		public global::Colyseus.Schema.MapSchema<SmokeState> smokes = new global::Colyseus.Schema.MapSchema<SmokeState>();

		[global::Colyseus.Schema.Type(8, "map", typeof(global::Colyseus.Schema.MapSchema<AirdropState>))]
		public global::Colyseus.Schema.MapSchema<AirdropState> airdrops = new global::Colyseus.Schema.MapSchema<AirdropState>();

		[global::Colyseus.Schema.Type(9, "map", typeof(global::Colyseus.Schema.MapSchema<byte>), "uint8")]
		public global::Colyseus.Schema.MapSchema<byte> broken = new global::Colyseus.Schema.MapSchema<byte>();

		[global::Colyseus.Schema.Type(10, "uint8")]
		public byte aliveCount = 0;

		[global::Colyseus.Schema.Type(11, "uint8")]
		public byte bots = 0;

		[global::Colyseus.Schema.Type(12, "string")]
		public string hostId = "";

		[global::Colyseus.Schema.Type(13, "string")]
		public string battleMode = "solo";

		[global::Colyseus.Schema.Type(14, "map", typeof(global::Colyseus.Schema.MapSchema<VehicleState>))]
		public global::Colyseus.Schema.MapSchema<VehicleState> vehicles = new global::Colyseus.Schema.MapSchema<VehicleState>();

		[global::Colyseus.Schema.Type(15, "map", typeof(global::Colyseus.Schema.MapSchema<FlagState>))]
		public global::Colyseus.Schema.MapSchema<FlagState> flags = new global::Colyseus.Schema.MapSchema<FlagState>();

		[global::Colyseus.Schema.Type(16, "uint16")]
		public ushort ticketsBlue = 0;

		[global::Colyseus.Schema.Type(17, "uint16")]
		public ushort ticketsRed = 0;

		[global::Colyseus.Schema.Type(18, "string")]
		public string difficulty = "normal";

		[global::Colyseus.Schema.Type(19, "uint16")]
		public ushort nightSeconds = default(ushort);

		[global::Colyseus.Schema.Type(20, "uint16")]
		public ushort duskSeconds = default(ushort);

		[global::Colyseus.Schema.Type(21, "boolean")]
		public bool paused = false;

		[global::Colyseus.Schema.Type(22, "string")]
		public string phase = "lobby";

		[global::Colyseus.Schema.Type(23, "uint8")]
		public byte day = 0;

		[global::Colyseus.Schema.Type(24, "uint16")]
		public ushort timeLeft = 0;

		[global::Colyseus.Schema.Type(25, "uint16")]
		public ushort phaseDuration = 0;

		[global::Colyseus.Schema.Type(26, "uint8")]
		public byte readyCount = 0;

		[global::Colyseus.Schema.Type(27, "uint8")]
		public byte readyNeeded = 0;

		[global::Colyseus.Schema.Type(28, "string")]
		public string weather = "";

		[global::Colyseus.Schema.Type(29, "uint8")]
		public byte volcano = 0;

		[global::Colyseus.Schema.Type(30, "int16")]
		public short food = 0;

		[global::Colyseus.Schema.Type(31, "uint8")]
		public byte treasure = 0;

		[global::Colyseus.Schema.Type(32, "uint8")]
		public byte hull = 100;

		[global::Colyseus.Schema.Type(33, "string")]
		public string ending = "";

		[global::Colyseus.Schema.Type(34, "string")]
		public string winner = "";

		[global::Colyseus.Schema.Type(35, "string")]
		public string soloWinner = "";

		[global::Colyseus.Schema.Type(36, "string")]
		public string treasureSite = "";

		[global::Colyseus.Schema.Type(37, "boolean")]
		public bool treasureDug = false;

		[global::Colyseus.Schema.Type(38, "string")]
		public string treasureCarrier = "";

		[global::Colyseus.Schema.Type(39, "boolean")]
		public bool treasureSafe = false;

		[global::Colyseus.Schema.Type(40, "map", typeof(global::Colyseus.Schema.MapSchema<PlayerState>))]
		public global::Colyseus.Schema.MapSchema<PlayerState> players = new global::Colyseus.Schema.MapSchema<PlayerState>();

		[global::Colyseus.Schema.Type(41, "map", typeof(global::Colyseus.Schema.MapSchema<AnchorState>))]
		public global::Colyseus.Schema.MapSchema<AnchorState> anchors = new global::Colyseus.Schema.MapSchema<AnchorState>();

		[global::Colyseus.Schema.Type(42, "map", typeof(global::Colyseus.Schema.MapSchema<CreatureState>))]
		public global::Colyseus.Schema.MapSchema<CreatureState> creatures = new global::Colyseus.Schema.MapSchema<CreatureState>();

		[global::Colyseus.Schema.Type(43, "map", typeof(global::Colyseus.Schema.MapSchema<TrapState>))]
		public global::Colyseus.Schema.MapSchema<TrapState> traps = new global::Colyseus.Schema.MapSchema<TrapState>();

		[global::Colyseus.Schema.Type(44, "array", typeof(global::Colyseus.Schema.ArraySchema<string>), "string")]
		public global::Colyseus.Schema.ArraySchema<string> discovered = new global::Colyseus.Schema.ArraySchema<string>();

		[global::Colyseus.Schema.Type(45, "map", typeof(global::Colyseus.Schema.MapSchema<GroundItemState>))]
		public global::Colyseus.Schema.MapSchema<GroundItemState> groundItems = new global::Colyseus.Schema.MapSchema<GroundItemState>();

		[global::Colyseus.Schema.Type(46, "map", typeof(global::Colyseus.Schema.MapSchema<ProjectileState>))]
		public global::Colyseus.Schema.MapSchema<ProjectileState> projectiles = new global::Colyseus.Schema.MapSchema<ProjectileState>();

		[global::Colyseus.Schema.Type(47, "array", typeof(global::Colyseus.Schema.ArraySchema<string>), "string")]
		public global::Colyseus.Schema.ArraySchema<string> stumps = new global::Colyseus.Schema.ArraySchema<string>();

		[global::Colyseus.Schema.Type(48, "map", typeof(global::Colyseus.Schema.MapSchema<PlantState>))]
		public global::Colyseus.Schema.MapSchema<PlantState> plants = new global::Colyseus.Schema.MapSchema<PlantState>();

		[global::Colyseus.Schema.Type(49, "float32")]
		public double campX = 0;

		[global::Colyseus.Schema.Type(50, "float32")]
		public double campZ = 80;

		[global::Colyseus.Schema.Type(51, "boolean")]
		public bool campPacked = false;

		[global::Colyseus.Schema.Type(52, "map", typeof(global::Colyseus.Schema.MapSchema<BuildingState>))]
		public global::Colyseus.Schema.MapSchema<BuildingState> buildings = new global::Colyseus.Schema.MapSchema<BuildingState>();

		[global::Colyseus.Schema.Type(53, "map", typeof(global::Colyseus.Schema.MapSchema<string>), "string")]
		public global::Colyseus.Schema.MapSchema<string> sceneStates = new global::Colyseus.Schema.MapSchema<string>();

		[global::Colyseus.Schema.Type(54, "array", typeof(global::Colyseus.Schema.ArraySchema<string>), "string")]
		public global::Colyseus.Schema.ArraySchema<string> shop = new global::Colyseus.Schema.ArraySchema<string>();

		[global::Colyseus.Schema.Type(55, "array", typeof(global::Colyseus.Schema.ArraySchema<string>), "string")]
		public global::Colyseus.Schema.ArraySchema<string> campers = new global::Colyseus.Schema.ArraySchema<string>();

		[global::Colyseus.Schema.Type(56, "boolean")]
		public bool rationNeeded = false;

		[global::Colyseus.Schema.Type(57, "map", typeof(global::Colyseus.Schema.MapSchema<string>), "string")]
		public global::Colyseus.Schema.MapSchema<string> rations = new global::Colyseus.Schema.MapSchema<string>();

		[global::Colyseus.Schema.Type(58, "ref", typeof(TieBallotState))]
		public TieBallotState tie = null;

		[global::Colyseus.Schema.Type(59, "array", typeof(global::Colyseus.Schema.ArraySchema<LogEntryState>))]
		public global::Colyseus.Schema.ArraySchema<LogEntryState> log = new global::Colyseus.Schema.ArraySchema<LogEntryState>();

		[global::Colyseus.Schema.Type(60, "ref", typeof(RevealState))]
		public RevealState reveal = null;

		[global::Colyseus.Schema.Type(61, "array", typeof(global::Colyseus.Schema.ArraySchema<StoryLineState>))]
		public global::Colyseus.Schema.ArraySchema<StoryLineState> story = new global::Colyseus.Schema.ArraySchema<StoryLineState>();

		[global::Colyseus.Schema.Type(62, "ref", typeof(ChronicleState))]
		public ChronicleState chronicle = null;
	}
}
