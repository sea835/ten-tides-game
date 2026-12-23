using System;

namespace TenTides.Audio
{
    /// <summary>Loại động cơ có tiếng vòng lặp (B-AUD-4).</summary>
    public enum EngineKind
    {
        Tank = 0,
        Jeep = 1,
        Boat = 2,
        Rhib = 3,
        Heli = 4,
        Ship = 5,
        Plane = 6,
    }

    /// <summary>
    /// Thông số tiếng máy của một loại phương tiện: nhóm mẫu từng lớp, tầm nghe, tốc độ chuẩn hoá, âm trong buồng lái.
    /// Số liệu lấy từ bản web (sound/motors.ts, guns.ts tankEngine, air.ts rotorSound, naval.ts).
    /// </summary>
    public sealed class VehicleEngineProfile
    {
        public readonly EngineKind Kind;
        /// <summary>Vòng đơn ghi âm thật dùng khi ở xa (1 vòng/phương tiện). Null nếu không có.</summary>
        public readonly string BasicGroup;
        public readonly int[] BasicIds;
        /// <summary>Lớp tổng hợp: idle (hoặc nhịp cánh), rev (hoặc tua-bin), xích. Null nếu loại này không có.</summary>
        public readonly string IdleGroup;
        public readonly string RevGroup;
        public readonly string TrackGroup;
        /// <summary>Tầm nghe (m) truyền cho SampleLoop.Set.</summary>
        public readonly float Hearing;
        /// <summary>Tốc độ (m/s) ứng với k = 1 (TS: motors.ts `top`, guns.ts tankEngine 8).</summary>
        public readonly float TopSpeed;
        /// <summary>Hệ số cao độ riêng của loại (rhib quay nhanh hơn thuyền: 1,35 trong TS `high`, ở đây 1,18 vì áp lên cả hai lớp).</summary>
        public readonly float PitchScale;
        /// <summary>Độ to nhân thêm khi người nghe ngồi trong phương tiện (TS: local ? 0.6/0.7/0.55).</summary>
        public readonly float LocalGain;
        /// <summary>Tần số cắt lọc thấp khi ngồi trong (Hz): tháp xe tăng đóng kín nhất, jeep hở nhất.</summary>
        public readonly float CabinCutoff;
        /// <summary>Hệ số Doppler (0 tắt, 1 vật lý đủ).</summary>
        public readonly float Doppler;
        /// <summary>W23: lớp giữa idle–rev (tuỳ chọn; thiếu mẫu thì lùi về hai lớp).</summary>
        public readonly string MidGroup;
        /// <summary>W23: lớp phụ theo tốc độ/quay: xích rít (tank), lốp/sỏi (jeep), nước vỗ thân (thuyền). Chỉ phát khi đủ gần và mức > 0.</summary>
        public readonly string AuxGroup;
        /// <summary>W23: tần số nổ (Hz) của mẫu idle / mid / rev: bộ trộn trượt cao độ mọi lớp theo cùng tần số nổ ảo f = idle·(rev/idle)^rpm. 0 = không dùng.</summary>
        public readonly float IdleHz, MidHz, RevHz;

        public bool HasLayers => IdleGroup != null;
        /// <summary>Số vòng bắt buộc ở Full (idle, rev, xích); lớp giữa và lớp phụ tính riêng trong VehicleEngineBudget.</summary>
        public int FullLoopCost => (IdleGroup != null ? 1 : 0) + (RevGroup != null ? 1 : 0) + (TrackGroup != null ? 1 : 0);

        private VehicleEngineProfile(
            EngineKind kind, string basicGroup, int[] basicIds, string idle, string rev, string track,
            float hearing, float top, float pitchScale, float localGain, float cabinCutoff, float doppler,
            string mid = null, string aux = null, float idleHz = 0f, float midHz = 0f, float revHz = 0f)
        {
            MidGroup = mid; AuxGroup = aux; IdleHz = idleHz; MidHz = midHz; RevHz = revHz;
            Kind = kind; BasicGroup = basicGroup; BasicIds = basicIds; IdleGroup = idle; RevGroup = rev; TrackGroup = track;
            Hearing = hearing; TopSpeed = top; PitchScale = pitchScale; LocalGain = localGain; CabinCutoff = cabinCutoff; Doppler = doppler;
        }

        // TS: guns.ts tankEngine: hearing 110 (web). Ở đây 160 m để nghe được xe tăng tới (NEXT-PLAN B-AUD-4).
        private static readonly VehicleEngineProfile TankP = new VehicleEngineProfile(
            EngineKind.Tank, VehicleSoundGroups.TankReal, VehicleSoundGroups.TankRealIds,
            VehicleSoundGroups.TankIdle, VehicleSoundGroups.TankRev, VehicleSoundGroups.TankTracks,
            hearing: 160f, top: 8f, pitchScale: 1f, localGain: 0.7f, cabinCutoff: 1300f, doppler: 0.6f,
            mid: VehicleSoundGroups.TankMid, aux: VehicleSoundGroups.TrackSqueal, idleHz: 22f, midHz: 34f, revHz: 47f);

        // TS: motors.ts motorEngine: top 21 (jeep), hearing 90.
        private static readonly VehicleEngineProfile JeepP = new VehicleEngineProfile(
            EngineKind.Jeep, VehicleSoundGroups.JeepReal, VehicleSoundGroups.JeepRealIds,
            VehicleSoundGroups.JeepIdle, VehicleSoundGroups.JeepRev, null,
            hearing: 100f, top: 21f, pitchScale: 1f, localGain: 0.6f, cabinCutoff: 4200f, doppler: 0.8f,
            mid: VehicleSoundGroups.JeepMid, aux: VehicleSoundGroups.JeepRoad, idleHz: 26.67f, midHz: 50.67f, revHz: 96f);

        // TS: motors.ts: boat top 15.
        private static readonly VehicleEngineProfile BoatP = new VehicleEngineProfile(
            EngineKind.Boat, VehicleSoundGroups.BoatReal, VehicleSoundGroups.BoatRealIds,
            VehicleSoundGroups.BoatIdle, VehicleSoundGroups.BoatRev, null,
            hearing: 100f, top: 15f, pitchScale: 1f, localGain: 0.6f, cabinCutoff: 5000f, doppler: 0.8f,
            mid: VehicleSoundGroups.BoatMid, aux: VehicleSoundGroups.BoatWash, idleHz: 17f, midHz: 34f, revHz: 66f);

        // TS: motors.ts: rhib top 26, high 1.35.
        private static readonly VehicleEngineProfile RhibP = new VehicleEngineProfile(
            EngineKind.Rhib, VehicleSoundGroups.BoatReal, VehicleSoundGroups.BoatRealIds,
            VehicleSoundGroups.BoatIdle, VehicleSoundGroups.BoatRev, null,
            hearing: 110f, top: 26f, pitchScale: 1.18f, localGain: 0.6f, cabinCutoff: 5000f, doppler: 0.8f,
            mid: VehicleSoundGroups.BoatMid, aux: VehicleSoundGroups.BoatWash, idleHz: 17f, midHz: 34f, revHz: 66f);

        // TS: air.ts rotorSound: ROTOR_HEARING 320. Lớp: nhịp cánh (idle) + tua-bin (rev).
        // AUD-OVERHAUL (C): tầm nghe 1200 m (trực thăng thật nghe được trên 1 km; 320 m làm nó im ở 300 m: −41 dB). Mức theo
        // khoảng cách do VehicleEngineVoices.HeliDistanceGain quyết (gần đúng 1/r), không theo (1 − d/R)^1,7.
        private static readonly VehicleEngineProfile HeliP = new VehicleEngineProfile(
            EngineKind.Heli, VehicleSoundGroups.HeliReal, VehicleSoundGroups.HeliRealIds,
            VehicleSoundGroups.HeliBlade, VehicleSoundGroups.HeliTurbine, null,
            hearing: VehicleEngineVoices.HeliHearing, top: 46f, pitchScale: 1f, localGain: 0.55f, cabinCutoff: 2600f, doppler: 1f);

        // TS: naval.ts shipEngineSound: SHIP_HEARING 420, vòng "eng_ship".
        private static readonly VehicleEngineProfile ShipP = new VehicleEngineProfile(
            EngineKind.Ship, VehicleSoundGroups.ShipReal, null, null, null, null,
            hearing: 420f, top: 1f, pitchScale: 1f, localGain: 0.5f, cabinCutoff: 3200f, doppler: 0.5f);

        // TS: naval.ts planeEngineSound: JET_HEARING 900, vòng "eng_plane".
        private static readonly VehicleEngineProfile PlaneP = new VehicleEngineProfile(
            EngineKind.Plane, VehicleSoundGroups.PlaneReal, null, null, null, null,
            hearing: 900f, top: 112f, pitchScale: 1f, localGain: 0.5f, cabinCutoff: 2800f, doppler: 1f);

        public static VehicleEngineProfile For(EngineKind kind)
        {
            switch (kind)
            {
                case EngineKind.Tank: return TankP;
                case EngineKind.Jeep: return JeepP;
                case EngineKind.Boat: return BoatP;
                case EngineKind.Rhib: return RhibP;
                case EngineKind.Heli: return HeliP;
                case EngineKind.Ship: return ShipP;
                case EngineKind.Plane: return PlaneP;
                default: throw new ArgumentOutOfRangeException(nameof(kind));
            }
        }

        /// <summary>Xe trong VehicleState.kind → loại động cơ (null nếu không có máy: cối, ụ súng...).</summary>
        public static bool TryFromVehicleKind(string kind, out EngineKind engine)
        {
            switch (kind)
            {
                case "tank": engine = EngineKind.Tank; return true;
                case "jeep": engine = EngineKind.Jeep; return true;
                case "boat": engine = EngineKind.Boat; return true;
                case "rhib": engine = EngineKind.Rhib; return true;
                case "heli": engine = EngineKind.Heli; return true;
                default: engine = EngineKind.Tank; return false;
            }
        }
    }
}
