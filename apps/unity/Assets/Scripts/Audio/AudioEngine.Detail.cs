using TenTides.Audio.Detail;
using UnityEngine;

namespace TenTides.Audio
{
    /// <summary>
    /// Phần chi tiết chiến trường của AudioEngine (NEXT-PLAN B-AUD-8): lựu đạn, khí tài, dao, vỏ đạn, sập nhà, xác xe,
    /// tiếng UI trong trận, tiếng chuỗi hạ. Bảng sự kiện ở <see cref="DetailSfxTable"/>; ở đây chỉ phát.
    /// </summary>
    public sealed partial class AudioEngine
    {
        private DetailClipBank _detailBank;

        private DetailClipBank DetailBank => _detailBank ?? (_detailBank = new DetailClipBank());

        /// <summary>
        /// Phát một sự kiện chi tiết có mẫu theo bảng. `position` null → phát 2D (tiếng của mình, giao diện). `volumeScale`
        /// nhân vào độ to của bảng; `rate` null → cao độ ngẫu nhiên nhẹ như mọi mẫu khác. Tiếng to (sập nhà) tới trễ theo tốc độ
        /// âm thanh. Trả false nếu nhóm mẫu chưa nạp (hoặc sự kiện là tiếng tổng hợp, dùng hàm riêng); true nếu đã phát hay bỏ
        /// có chủ đích (xa quá tầm nghe, tắt tiếng, hết giọng).
        /// </summary>
        public bool PlayDetail(DetailEvent ev, Vector3? position = null, float volumeScale = 1f, float? rate = null, float extraDelay = 0f)
        {
            EnsureInitialized();
            DetailSfxSpec spec = DetailSfxTable.Get(ev);
            if (string.IsNullOrEmpty(spec.Group))
            {
                return false;
            }

            AudioClip clip = _bank.Pick(spec.Group, spec.Ids);
            if (clip == null && spec.Ids != null)
            {
                // Id Freesound không có trong kho (nạp thiếu): dùng biến thể bất kỳ của nhóm còn hơn im lặng.
                clip = _bank.Pick(spec.Group);
            }

            if (clip == null)
            {
                return false;
            }

            Vector3? pos = spec.Positional ? position : null;
            float delay = Mathf.Max(0f, extraDelay);
            if (pos.HasValue && spec.SpeedOfSound && UseSpeedOfSoundDelay())
            {
                delay += AudioMath.SpeedOfSoundDelay(AudioMath.Distance3D(pos.Value, ListenerPosition));
            }

            return PlayClipInternal(
                clip,
                pos,
                spec.Volume * volumeScale,
                spec.Bus,
                rate,
                spec.Priority,
                spec.Hearing,
                delay,
                useGunshotCurve: spec.SpeedOfSound,
                useDistantCutoff: spec.SpeedOfSound,
                refDistance: spec.SpeedOfSound ? 40f : 20f);
        }

        /// <summary>
        /// Lựu đạn nảy: tiếng nảy + một lớp va chạm theo bề mặt (đất bịch, kim loại ngân...). `strength` 0–1 theo tốc độ va
        /// (<see cref="DetailSurfaces.BounceStrength"/>); 0 thì im.
        /// TS: apps/client/src/game/sound/guns.ts dòng 1449–1460 (playGrenadeBounce), battle/Effects.tsx dòng 986–990
        /// </summary>
        public bool PlayGrenadeBounce(Vector3 position, DetailSurface surface, float strength)
        {
            if (strength <= 0f)
            {
                return true;
            }

            float pitch = DetailSurfaces.BouncePitch(surface) * AudioMath.RandomPitch(_rng);
            bool ok = PlayDetail(DetailEvent.GrenadeBounce, position, strength, pitch);
            DetailSfxSpec spec = DetailSfxTable.Get(DetailEvent.GrenadeBounce);
            AudioClip layer = _bank.Pick(DetailSurfaces.ImpactGroup(surface));
            if (layer != null)
            {
                PlayClipInternal(layer, position, spec.Volume * strength * DetailSurfaces.BounceLayer(surface), Bus.Sfx,
                    AudioMath.RandomPitch(_rng), VoicePriority.Distant, spec.Hearing, 0f, false, false, 20f);
            }

            return ok;
        }

        /// <summary>
        /// Vỏ đạn rơi chạm đất: đồng thau "leng keng" trên nền cứng, vỏ shotgun "cộc" đục, nền mềm chỉ còn tiếng bịch,
        /// xuống nước thì "tõm" nhỏ. Nghe trong 12 m.
        /// TS: apps/client/src/game/sound/guns.ts dòng 1620–1658 (playShellDrop), battle/Casings.tsx dòng 103
        /// </summary>
        public bool PlayShellDrop(Vector3 position, bool shotgun, DetailSurface surface)
        {
            if (surface == DetailSurface.Water)
            {
                return PlaySample("impact_water", position, 0.12f, Bus.Sfx, null, null, VoicePriority.Distant, 12f, 0f);
            }

            DetailEvent ev = DetailSurfaces.IsSoft(surface)
                ? DetailEvent.ShellSoft
                : (shotgun ? DetailEvent.ShellShotgun : DetailEvent.ShellBrass);
            return PlayDetail(ev, position);
        }

        /// <summary>
        /// Tường, vách vỡ (`big` false) hay cả toà nhà sập (`big` true). Nhà sập: mẫu crumble to, tiếng rền trầm tổng hợp,
        /// và một lượt vang dội trễ tắt tiếng cao như tiếng nổ. Tới tai trễ theo khoảng cách (343 m/s). Nghe trong 120 / 400 m.
        /// TS: apps/client/src/game/sound/guns.ts dòng 1338–1371 (playCrumble), battle/Wreckage.tsx dòng 225, 263
        /// </summary>
        public bool PlayCrumble(Vector3 position, DetailSurface surface, bool big)
        {
            EnsureInitialized();
            float rate = AudioMath.RandomPitch(_rng) * (surface == DetailSurface.Wood ? 1.08f : surface == DetailSurface.Dirt ? 0.88f : 1f);
            DetailEvent ev = big ? DetailEvent.CrumbleBig : DetailEvent.CrumbleSmall;
            bool ok = PlayDetail(ev, position, 1f, rate);
            if (!big)
            {
                return ok;
            }

            DetailSfxSpec spec = DetailSfxTable.Get(ev);
            float dist = AudioMath.Distance3D(position, ListenerPosition);
            if (dist >= spec.Hearing)
            {
                return true;
            }

            float delay = UseSpeedOfSoundDelay() ? AudioMath.SpeedOfSoundDelay(dist) : 0f;
            // Rền trầm của cả nhà đổ.
            PlayClipInternal(DetailBank.GetRumble(), position, 0.6f, Bus.Sfx, 1f, VoicePriority.Combat, spec.Hearing, delay,
                useGunshotCurve: true, useDistantCutoff: true, refDistance: 40f);
            // Vang dội từ xa: chậm hơn, trầm hơn, mất tiếng cao.
            AudioClip echo = _bank.Pick("crumble");
            if (echo != null)
            {
                float tail = delay + 0.22f + Mathf.Min(0.35f, dist * 0.0012f);
                PlayClipInternal(echo, position, spec.Volume * 0.4f, Bus.Sfx, 0.86f, VoicePriority.Distant, spec.Hearing, tail,
                    useGunshotCurve: true, useDistantCutoff: true, refDistance: 40f, maxCutoffOverride: 1350f);
            }

            return ok;
        }

        /// <summary>
        /// Xác xe kim loại kêu cọt kẹt (tổng hợp, `variant` chọn một trong <see cref="DetailSynth.WreckCreakVariants"/>).
        /// </summary>
        public bool PlayWreckCreak(Vector3 position, int variant)
        {
            EnsureInitialized();
            DetailSfxSpec spec = DetailSfxTable.Get(DetailEvent.WreckCreak);
            AudioClip clip = DetailBank.GetCreak(variant);
            return PlayClipInternal(clip, position, spec.Volume, spec.Bus, AudioMath.RandomPitch(_rng), spec.Priority, spec.Hearing, 0f,
                useGunshotCurve: false, useDistantCutoff: false, refDistance: 12f);
        }

        /// <summary>
        /// Vòng lặp lửa cháy của xác xe (nhóm amb_fire). Người gọi đặt vị trí và độ to mỗi khung bằng
        /// <see cref="SampleLoop.Set"/> và gọi <see cref="SampleLoop.Stop"/> khi xe hết cháy. Null nếu thiếu mẫu hay hết ô lặp.
        /// </summary>
        public SampleLoop CreateWreckBurnLoop()
        {
            return CreateLoop(DetailSfxTable.Get(DetailEvent.WreckBurn).Group, Bus.Sfx);
        }

        /// <summary>
        /// Tiếng nhấn thông báo chuỗi hạ theo bậc 1–5 (bus UI, 2D, trễ 0,16 s sau tiếng xác nhận đã nướng vào mẫu).
        /// TS: apps/client/src/game/sound/guns.ts dòng 1196–1218 (playStreakStinger), battle/killConfirm.ts dòng 87
        /// </summary>
        public bool PlayStreakStinger(int tier)
        {
            EnsureInitialized();
            if (muted)
            {
                return true;
            }

            AudioClip clip = (_hitBank ?? (_hitBank = new HitSoundBank())).GetStreak(tier);
            return PlayClipInternal(clip, null, 1f, Bus.Ui, 1f, VoicePriority.Self, AudioDefaults.DefaultHearing, 0f,
                useGunshotCurve: false, useDistantCutoff: false, refDistance: 20f);
        }
    }
}
