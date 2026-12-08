// Hằng số chuyển động của mình: port từ apps/client/src/game/LocalPlayer.tsx (dòng ghi trong chú thích) và các
// hằng số content đọc trong đó (ADRENALINE, DIVE, JUGGERNAUT, LEAN, PRONE, CAMP_RADIUS). Tên giữ nguyên như TS
// để đối chiếu với vector (scripts/unity/vectors/movement.ts).
namespace TenTides.Core.Movement
{
    public static class LocalKinematics
    {
        public const double WALK_SPEED = 8;              // :44
        public const double GRAVITY = 25;                // :45
        public const double JUMP_SPEED = 8;              // :46
        public const double MAX_FALL = 55;               // :51
        public const double COYOTE_TIME = 0.12;          // :56
        public const double SWIM_ENTER_DEPTH = 1.35;     // :58
        public const double SWIM_EXIT_DEPTH = 1.1;       // :59
        public const double SWIM_FLOAT = 1.3;            // :61
        public const double SWIM_SPEED = 4.2;            // :62
        public const double SWIM_SPRINT_SPEED = 6.3;     // :63
        public const double DIVE_SPEED = 3.2;            // :64 (lặn xuống khi bơi)
        public const double ASCEND_SPEED = 3.4;          // :65
        public const double SINK_SPEED = 0.8;            // :67
        public const double SINK_ASCEND = 1.2;           // :68
        public const double HEAVY_PADDLE_DRAIN = 9;      // :70
        public const double SPRINT_DRAIN_BASE = 22;      // :75
        public const double SPRINT_DRAIN_PER_STRENGTH = 2.5; // :76
        public const double SPRINT_REGEN = 12;           // :77
        public const double SIT_REGEN_BONUS = 2;         // :79
        public const double SPRINT_RECOVER_AT = 25;      // :83
        public const double OVERWEIGHT_SPEED = 0.8;      // :84
        public const double EYE_HEIGHT = 1.72;           // :87
        public const double EYE_HEIGHT_CROUCH = 1.2;     // :137
        public const double SEND_INTERVAL = 1.0 / 15;    // :90
        public const double CAPSULE_HALF_HEIGHT = 0.5;   // :91
        public const double CAPSULE_RADIUS = 0.4;        // :92
        public const double FEET_OFFSET = CAPSULE_HALF_HEIGHT + CAPSULE_RADIUS; // :93

        /// <summary>Tốc độ ngang cao nhất khi có đà (trượt, nhảy thỏ) (:100).</summary>
        public const double TOP_SPEED = MoveProtocol.MAX_RUN_SPEED * MoveProtocol.MAX_SPEED_BOOST;

        public const double SLIDE_BOOST = 1.25;          // :102
        public const double SLIDE_FRICTION = 9;          // :103
        public const double SLIDE_END_SPEED = 9;         // :104
        public const double SLIDE_TURN = 1.2;            // :106
        public const double SLIDE_COST = 8;              // :107
        public const double SLIDE_COOLDOWN = 0.35;       // :108
        public const double BATTLE_SLIDE_BOOST = 1.3;    // :110
        public const double BATTLE_SLIDE_FRICTION = 7.5; // :111
        public const double BATTLE_SLIDE_END = 3.6;      // :112
        public const double VAULT_MIN = 0.45;            // :114
        public const double VAULT_MAX = 1.35;            // :115
        public const double VAULT_TIME = 0.5;            // :116
        public const double BHOP_WINDOW = 0.15;          // :121
        public const double BHOP_BUFFER = 0.1;           // :122
        public const double BHOP_GAIN = 0.1;             // :123
        public const double BHOP_MAX = MoveProtocol.MAX_SPEED_BOOST - 1; // :124
        public const double BHOP_DECAY = 2;              // :126
        public const double BATTLE_WALK = 5.6;           // :128
        public const double BATTLE_RUN = 8.6;            // :129
        public const double BATTLE_RUN_GUN = 7;          // :131
        public const double BATTLE_CROUCH = 3.2;         // :132
        public const double CAMP_RADIUS = 12;            // packages/content/src/island.ts:135
        public const double LEAN_SIDE = 0.4;             // packages/content/src/squad.ts:27
        public const double LEAN_CLEARANCE = 0.22;       // :143
        public const double AIM_FACE_MS = 450;           // :165
        public const double GROUND_ACCEL = 11;           // :151
        public const double GROUND_BRAKE = 12;           // :152
        public const double STORY_ACCEL = 13;            // :153
        public const double STORY_BRAKE = 16;            // :154
        public const double AIR_CONTROL = 1.4;           // :155
        public const double BATTLE_JUMP = 7;             // :157
        public const double BATTLE_GRAVITY_UP = 22;      // :158
        public const double BATTLE_GRAVITY_DOWN = 30;    // :159
        public const double LAND_SOFT = 3.5;             // :161

        // Hằng số từ packages/content (đọc qua LocalPlayer.tsx).
        public const double ADRENALINE_SPEED = 1.25;     // packages/content/src/classes.ts:136
        public const double JUGGERNAUT_SPEED = 0.78;     // packages/content/src/streaks.ts:91
        public const double PRONE_SPEED = 1.25;          // packages/content/src/squad.ts:71
        public const double PRONE_TIME = 0.55;           // packages/content/src/squad.ts:72
        public const double DIVE_LIFT = 3.6;             // packages/content/src/squad.ts:79
        public const double DIVE_BOOST = 1.05;           // :79
        public const double DIVE_SLIDE = 1.5;            // :79
        public const double DIVE_SLIDE_SPEED = 5.5;      // :79
        public const double DIVE_TIME = 0.85;            // :79
    }
}
