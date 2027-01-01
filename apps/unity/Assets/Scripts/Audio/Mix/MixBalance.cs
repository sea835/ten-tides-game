// AUD-OVERHAUL (D): bảng cân bằng âm (dữ liệu có test). Mỗi dòng: nhóm, mẫu chính, độ to mẫu (LUFS ước, đo BS.1770 có cổng
// bằng ffmpeg + scipy trên PCM 48 kHz mono — tools/lufs.py trong thư mục log AUD-OVERHAUL), bus, ưu tiên, khoảng cách tham chiếu
// / tầm nghe, đường suy giảm, nhóm ngân sách và KHOẢNG MỨC ĐÍCH ở tai (dB ≈ dBFS trước mixer chủ: 20·log10(âm lượng × HostGain ×
// hệ số nền bus) + RMS 150 ms đầu mẫu). Các dòng `Probe` được đo thật trên AudioEngine (MixBalanceProbe) trong test và bàn đo.
// Luật: súng mình to nhất; nổ gần to nhưng không át súng mình; bước chân địch < 25 m nghe rõ (≥ −42 dB); nền âm thấp.
using System;
using UnityEngine;

namespace TenTides.Audio.Mix
{
    /// <summary>Một dòng bảng cân bằng.</summary>
    public sealed class MixBalanceRow
    {
        public readonly string Name;
        public readonly string Group;
        public readonly string Sample;
        /// <summary>Độ to mẫu (LUFS tích hợp, ước).</summary>
        public readonly float SampleLufs;
        public readonly Bus Bus;
        public readonly VoicePriority Priority;
        /// <summary>Khoảng cách đo / tham chiếu (m; 0 = 2D của mình).</summary>
        public readonly float Distance;
        /// <summary>Tầm nghe (m; quá thì không phát).</summary>
        public readonly float Hearing;
        public readonly string Rolloff;
        public readonly VoiceCategory Category;
        /// <summary>Khoảng mức đích ở tai (dB). NaN: không đo (vòng lặp, UI, nền âm — mức ghi trong Note).</summary>
        public readonly float MinDb, MaxDb;
        public readonly string Note;

        public MixBalanceRow(string name, string group, string sample, float lufs, Bus bus, VoicePriority prio, float distance, float hearing,
            string rolloff, VoiceCategory cat, float minDb, float maxDb, string note)
        {
            Name = name;
            Group = group;
            Sample = sample;
            SampleLufs = lufs;
            Bus = bus;
            Priority = prio;
            Distance = distance;
            Hearing = hearing;
            Rolloff = rolloff;
            Category = cat;
            MinDb = minDb;
            MaxDb = maxDb;
            Note = note;
        }

        public bool Measured => !float.IsNaN(MinDb);
    }

    public static class MixBalance
    {
        public const string Gun = "súng: (1 + d/32)^−0,85·(1 − (d/R)³)";
        public const string Lin = "tuyến: (1 − d/R)^1,7";
        public const string Loop = "vòng: (1 − d/R)^1,7, lọc theo khoảng cách";
        public const string Flat = "2D";
        public const string Step = "bước địch: min(1,84; 9,2/d), FootstepSpatial";
        private const float N = float.NaN;

        private static MixBalanceRow R(string name, string group, string sample, float lufs, Bus bus, VoicePriority prio, float d, float hearing,
            string rolloff, VoiceCategory cat, float minDb, float maxDb, string note)
            => new MixBalanceRow(name, group, sample, lufs, bus, prio, d, hearing, rolloff, cat, minDb, maxDb, note);

        /// <summary>Bảng (thứ tự: to → nhỏ trong mỗi nhóm).</summary>
        public static readonly MixBalanceRow[] Rows =
        {
            R("self_gun_m416", "gun_556", "gun_556_427596_v1", -16.4f, Bus.Weapons, VoicePriority.Self, 0, 0, Flat, VoiceCategory.SelfBody, -16f, -8f, "to nhất bảng"),
            R("self_gun_akm", "gun_762", "gun_762_156073_v1", -17.2f, Bus.Weapons, VoicePriority.Self, 0, 0, Flat, VoiceCategory.SelfBody, -16f, -8f, "chuẩn về −10 dB RMS đầu như mọi khẩu"),
            R("enemy_gun_30m", "gun_762", "gun_762_156073_v1", -17.2f, Bus.Weapons, VoicePriority.Combat, 30, 380, Gun, VoiceCategory.RemoteBody, -30f, -17f, ""),
            R("enemy_gun_150m", "gun_distant", "gun_distant_201669_v3", -21.3f, Bus.Weapons, VoicePriority.Combat, 150, 380, Gun, VoiceCategory.RemoteFar, -46f, -26f, "crossfade gần/xa 100–220 m"),
            R("enemy_gun_300m", "gun_distant", "gun_distant_201669_v3", -21.3f, Bus.Weapons, VoicePriority.Distant, 300, 380, Gun, VoiceCategory.RemoteFar, -60f, -30f, "chỉ bản xa, lọc thấp; đuôi vang to dần theo khoảng cách như web"),
            R("explosion_15m", "explosion_frag", "explosion_frag_530163", -16.2f, Bus.Sfx, VoicePriority.Vital, 15, 480, Gun, VoiceCategory.Explosion, -20f, -12f, "to nhưng ≤ súng mình (×0,8)"),
            R("explosion_60m", "explosion_frag", "explosion_frag_530163", -16.2f, Bus.Sfx, VoicePriority.Combat, 60, 480, Gun, VoiceCategory.Explosion, -30f, -14f, "+ vọng explosion_far_475780"),
            R("explosion_250m", "explosion_far", "explosion_far_251401", -20.9f, Bus.Sfx, VoicePriority.Combat, 250, 480, Gun, VoiceCategory.Explosion, -46f, -24f, "một voice, không vọng"),
            R("enemy_walk_10m", "step_grass", "step_grass_530384", -19.9f, Bus.Sfx, VoicePriority.Vital, 10, 28, Step, VoiceCategory.Footstep, -38f, -16f, "nhiều đoạn bước khác nhau (cố ý), lệch ±4 dB"),
            R("enemy_walk_25m", "step_grass", "step_grass_530384", -19.9f, Bus.Sfx, VoicePriority.Vital, 25, 28, Step, VoiceCategory.Footstep, -42f, -22f, "phải nghe rõ"),
            R("enemy_run_20m", "step_concrete", "step_concrete_813622", -26.6f, Bus.Sfx, VoicePriority.Vital, 20, 34, Step, VoiceCategory.Footstep, -42f, -20f, ""),
            R("ally_walk_10m", "step_grass", "step_grass_530384", -19.9f, Bus.Sfx, VoicePriority.Combat, 10, 28, Lin + " ×1,25", VoiceCategory.Footstep, -50f, -20f, "nhỏ hơn địch (RelationGain)"),
            R("bullet_crack_2m", "bullet_crack", "bullet_crack_438572", -12.7f, Bus.Weapons, VoicePriority.Vital, 2, 60, Gun, VoiceCategory.Other, -30f, -8f, "đạn sượt sát tai"),
            R("impact_6m", "impact_concrete", "impact_concrete_321477", -20.8f, Bus.Sfx, VoicePriority.Combat, 6, 60, Lin, VoiceCategory.Other, -38f, -16f, ""),
            R("reload_self", "mech_mag", "mech_mag_263513_4", -16.3f, Bus.Weapons, VoicePriority.Self, 0, 0, Flat, VoiceCategory.Other, -34f, -14f, "nhỏ hơn súng mình ≥ 6 dB"),
            R("ambient_battle_900m", "gun_distant", "gun_distant_*", -19.6f, Bus.Ambience, VoicePriority.Distant, 900, 3000, Lin, VoiceCategory.Ambient, -70f, -34f, "nền chiến trường xa"),
            // Không đo bằng một lần phát (vòng lặp / UI / nền): ghi để tra cứu.
            R("heli_rotor_30m", "(tổng hợp)", "HeliRotorSynth", -14f, Bus.Sfx, VoicePriority.Combat, 30, 320, Loop, VoiceCategory.Other, N, N, "vòng; nhịp cánh 18,4 Hz"),
            R("tank_engine_20m", "eng_tank_idle/rev", "eng_tank_idle_900002101_1", -13f, Bus.Sfx, VoicePriority.Combat, 20, 180, Loop, VoiceCategory.Other, N, N, "vòng; VehicleEngineBudget"),
            R("jeep_engine_15m", "eng_jeep_idle/rev", "eng_jeep_573177", -16.1f, Bus.Sfx, VoicePriority.Combat, 15, 120, Loop, VoiceCategory.Other, N, N, "vòng"),
            R("boat_engine_20m", "eng_boat_idle/rev", "eng_boat_637742", -12.5f, Bus.Sfx, VoicePriority.Combat, 20, 100, Loop, VoiceCategory.Other, N, N, "vòng"),
            R("ship_engine_60m", "eng_ship", "eng_ship_253606", -15.8f, Bus.Sfx, VoicePriority.Combat, 60, 420, Loop, VoiceCategory.Other, N, N, "vòng"),
            R("ambience_wind", "amb_wind", "amb_wind_167684", -17.2f, Bus.Ambience, VoicePriority.Distant, 0, 0, Flat, VoiceCategory.Other, N, N, "nền: bus Ambience ×0,4 (−8 dB) + AmbienceMix"),
            R("ambience_rain", "amb_rain", "amb_rain_378052", -12.1f, Bus.Ambience, VoicePriority.Distant, 0, 0, Flat, VoiceCategory.Other, N, N, "nền"),
            R("radio_squelch", "radio_squelch_open", "radio_squelch_open_900000801", -17.6f, Bus.Voice, VoicePriority.Vital, 0, 0, Flat, VoiceCategory.Other, N, N, "RadioChannel, bus Voice ×0,9"),
            R("ui_click", "ui_click", "ui_click_900000902", -26.2f, Bus.Ui, VoicePriority.Vital, 0, 0, Flat, VoiceCategory.Other, N, N, "bus Ui ×0,5"),
            R("hit_marker", "hit_body", "hit_body_900000501", -28.4f, Bus.Ui, VoicePriority.Vital, 0, 0, Flat, VoiceCategory.Other, N, N, "HitSounds"),
        };

        public static MixBalanceRow Find(string name)
        {
            foreach (MixBalanceRow r in Rows) if (r.Name == name) return r;
            return null;
        }
    }

    /// <summary>Đo mức ở tai của các dòng có đo trong bảng cân bằng, trên một AudioEngine đã khởi tạo (test / bàn đo).</summary>
    public static class MixBalanceProbe
    {
        /// <summary>Phát sự kiện của dòng `row` (người nghe ở gốc, nhìn +z) rồi trả mức lớn nhất của các voice mới (NaN nếu không có).</summary>
        public static float Measure(AudioEngine engine, MixBalanceRow row, ref double now, out string clip)
        {
            clip = null;
            if (engine == null || row == null || !row.Measured) return float.NaN;
            // Cho mọi tiếng cũ hết hẳn.
            for (int i = 0; i < 40; i++)
            {
                now += 0.25;
                engine.Tick(now, 0.25f);
            }
            long serial = engine.VoiceSerial;
            Vector3 at = new Vector3(0f, 0f, row.Distance);
            switch (row.Name)
            {
                case "self_gun_m416": engine.PlayGunshotLayered("m416", null, true, false, "ar", double.NaN); break;
                case "self_gun_akm": engine.PlayGunshotLayered("akm", null, true, false, "ar", double.NaN); break;
                case "enemy_gun_30m":
                case "enemy_gun_150m":
                case "enemy_gun_300m": engine.PlayGunshotLayered("akm", at, false, false, "ar", double.NaN); break;
                case "explosion_15m":
                case "explosion_60m":
                case "explosion_250m": engine.PlayExplosion(at, "frag"); break;
                case "enemy_walk_10m":
                case "enemy_walk_25m": engine.EmitFootstep(at, Footsteps.FootstepKind.Walk, Footsteps.FootstepSurface.Grass, Footsteps.FootstepRelation.Enemy); break;
                case "enemy_run_20m": engine.EmitFootstep(at, Footsteps.FootstepKind.Run, Footsteps.FootstepSurface.Concrete, Footsteps.FootstepRelation.Enemy); break;
                case "ally_walk_10m": engine.EmitFootstep(at, Footsteps.FootstepKind.Walk, Footsteps.FootstepSurface.Grass, Footsteps.FootstepRelation.Ally); break;
                case "bullet_crack_2m": engine.PlayBulletFlyby(new Vector3(2f, 0f, 0f), 2f, 0f, 900f, true); break;
                case "impact_6m": engine.PlayImpact(at, "impact_concrete"); break;
                case "reload_self":
                    engine.ScheduleGunFoley(AudioEngine.LocalFoleyOwner, 0f, TenTides.Core.Audio.GunFoleyKind.MagIn, 1f, null);
                    now += 0.02;
                    engine.Tick(now, 0.02f);
                    break;
                case "ambient_battle_900m":
                {
                    // Như AmbienceController.Dispatch: bù suy giảm để mức ở tai ≈ Volume (0,05–0,1).
                    float g = Mathf.Max(0.05f, AudioMath.DistanceGain(row.Distance, row.Hearing));
                    engine.PlaySample("gun_distant", at, Mathf.Min(1f, 0.08f / g), Bus.Ambience, 1f, null, VoicePriority.Distant, row.Hearing, 0f);
                    break;
                }
                default: return float.NaN;
            }
            return engine.MaxStartedLevelDb(serial, out clip, out _);
        }
    }
}
