// 
// THIS FILE HAS BEEN GENERATED AUTOMATICALLY
// DO NOT CHANGE IT MANUALLY UNLESS YOU KNOW WHAT YOU'RE DOING
// 
// GENERATED USING @colyseus/schema 5.0.34
// 

namespace TenTides.Net.Schema {
	public partial class PlantState : global::Colyseus.Schema.Schema {
#if UNITY_5_3_OR_NEWER
		[global::UnityEngine.Scripting.Preserve]
#endif
		public PlantState() { }

		[global::Colyseus.Schema.Type(0, "string")]
		public string kind = "palm";

		[global::Colyseus.Schema.Type(1, "float32")]
		public double x = 0;

		[global::Colyseus.Schema.Type(2, "float32")]
		public double y = 0;

		[global::Colyseus.Schema.Type(3, "float32")]
		public double z = 0;

		[global::Colyseus.Schema.Type(4, "float32")]
		public double growth = 0;
	}
}
