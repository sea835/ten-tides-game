using TenTides.Core.Audio;
using TenTides.Core.Combat;
using UnityEngine;

namespace TenTides.Audio
{
    /// <summary>
    /// Hoả lực nặng và tiếng phương tiện (B-AUD-4, B-AUD-5): pháo xe tăng/tàu, cối + tiếng rít đạn tới, tên lửa, pháo sáng,
    /// va chạm, còi khoá IGLA / cảnh báo buồng lái, lớp nổ theo cỡ. Vòng lặp động cơ nằm ở VehicleEngineVoices.
    /// Vang theo môi trường dùng Acoustics.EnvShapeOf (K6): ngoài trời → đuôi dội lăn, trong nhà → ùng ngắn.
    /// </summary>
    public sealed partial class AudioEngine
    {
        /// <summary>Nghe được pháo xe tăng/tàu tới chừng này mét (TS: guns.ts playCannon spatial(at, 600, 30)).</summary>
        public const float CannonHearing = 600f;
        /// <summary>TS: mortar.ts playMortarFire hearing 320.</summary>
        public const float MortarHearing = 320f;
        /// <summary>TS: mortar.ts playMortarWhistle hearing 140; ở đây 180 m để kịp nằm xuống.</summary>
        public const float WhistleHearing = 180f;
        public const float MissileHearing = 300f;
        public const float FlareHearing = 260f;

        /// <summary>Môi trường của người nghe → hình dáng đuôi vang K6 (ngoài trời = Open, trong nhà/hầm = Indoor).</summary>
        private EnvShape VehEnvShape(out string tailGroup)
        {
            bool indoor = _currentEnvironment != AcousticEnvironment.Outdoor;
            tailGroup = indoor ? VehicleSoundGroups.TailIndoor : VehicleSoundGroups.TailOpenHeavy;
            return Acoustics.EnvShapeOf(indoor ? Acoustic.Indoor : Acoustic.Open);
        }

        private float VehSoundDelay(float distance, bool positional)
        {
            return positional && UseSpeedOfSoundDelay() ? AudioMath.SpeedOfSoundDelay(distance) : 0f;
        }

        private float VehRand(float lo, float hi)
        {
            return lo + (hi - lo) * (float)_rng.NextDouble();
        }

        /// <summary>
        /// Một phát pháo xe tăng/tàu ở đầu nòng. TS: guns.ts playCannon: khô (gun_cannon) + sub + đuôi dội; của mình thêm khoá nòng đóng.
        /// </summary>
        public bool PlayCannon(Vector3? position, bool isLocal, float volume = 1f)
        {
            EnsureInitialized();
            if (isLocal)
            {
                position = null;
            }

            float d = position.HasValue ? AudioMath.Distance3D(position.Value, ListenerPosition) : 0f;
            if (position.HasValue && d >= CannonHearing)
            {
                return true;
            }

            AudioClip dry = _bank.Pick(VehicleSoundGroups.Cannon, VehicleSoundGroups.CannonIds) ?? _bank.Pick(VehicleSoundGroups.Cannon);
            if (dry == null)
            {
                return false;
            }

            float delay = VehSoundDelay(d, position.HasValue && !isLocal);
            bool distant = !isLocal && d > AudioDefaults.DistantGunshotThreshold;
            VoicePriority prio = isLocal ? VoicePriority.Self : (d > VoiceLimiter.DISTANT_GUNFIRE ? VoicePriority.Distant : VoicePriority.Combat);
            float rate = VehRand(0.95f, 1.03f);

            bool played = PlayClipInternal(dry, position, Mathf.Clamp01(volume), Bus.Weapons, rate, prio, CannonHearing, delay,
                useGunshotCurve: !isLocal, useDistantCutoff: distant, refDistance: 45f);

            // Cú đập hạ âm trong 150 m (cảm giác "rung ngực" mà mẫu khô không đủ).
            if (d < 150f)
            {
                AudioClip thump = _bank.Pick(VehicleSoundGroups.ThumpHeavy);
                if (thump != null)
                {
                    PlayClipInternal(thump, position, 0.85f * volume, Bus.Weapons, 0.72f, prio, 220f, delay,
                        useGunshotCurve: !isLocal, useDistantCutoff: false, refDistance: 30f);
                }
            }

            // Đuôi dội theo môi trường (K6). Xa thì đuôi lăn dài hơn phần khô.
            EnvShape shape = VehEnvShape(out string tailGroup);
            AudioClip tail = _bank.Pick(tailGroup);
            if (tail != null)
            {
                float far = 1f + 0.6f * Mathf.Min(1f, d / 200f);
                float tailVol = Mathf.Clamp01(0.75f * volume * (float)shape.Tail * far);
                PlayClipInternal(tail, position, tailVol, Bus.Weapons, rate, VoicePriority.Distant, CannonHearing, delay + 0.01f,
                    useGunshotCurve: position.HasValue, useDistantCutoff: true, refDistance: 60f,
                    maxCutoffOverride: Mathf.Min(AudioMath.UnfilteredCutoffHz, (float)shape.Cut));
            }

            if (isLocal)
            {
                // Của mình: khoá nòng đóng lại sau 0,6 s (web: noise + triangle ở +0,6 s).
                PlaySample(VehicleSoundGroups.CannonBreech, null, 0.5f, Bus.Weapons, null, null, VoicePriority.Self, AudioDefaults.DefaultHearing, 0.6f);
            }

            return played;
        }

        /// <summary>Nạp đạn pháo xong: khoá nòng đóng "cạch" (TS: guns.ts playCannonReady).</summary>
        public bool PlayCannonReady()
        {
            return PlaySample(VehicleSoundGroups.CannonBreech, null, 0.4f, Bus.Weapons, null, null, VoicePriority.Self);
        }

        /// <summary>Cối bắn: "thụp" trầm, nghe xa. TS: mortar.ts playMortarFire.</summary>
        public bool PlayMortarFire(Vector3 position, bool isLocal)
        {
            EnsureInitialized();
            Vector3? pos = isLocal ? (Vector3?)null : position;
            float d = pos.HasValue ? AudioMath.Distance3D(position, ListenerPosition) : 0f;
            if (pos.HasValue && d >= MortarHearing)
            {
                return true;
            }

            AudioClip clip = _bank.Pick(VehicleSoundGroups.Cannon, VehicleSoundGroups.MortarIds) ?? _bank.Pick(VehicleSoundGroups.Cannon);
            if (clip == null)
            {
                return false;
            }

            float delay = VehSoundDelay(d, pos.HasValue);
            bool ok = PlayClipInternal(clip, pos, isLocal ? 1f : 0.9f, Bus.Weapons, VehRand(0.97f, 1.03f),
                isLocal ? VoicePriority.Self : VoicePriority.Combat, MortarHearing, delay,
                useGunshotCurve: pos.HasValue, useDistantCutoff: d > AudioDefaults.DistantGunshotThreshold, refDistance: 35f);
            AudioClip thump = _bank.Pick(VehicleSoundGroups.ThumpHeavy);
            if (thump != null && d < 100f)
            {
                PlayClipInternal(thump, pos, 0.5f, Bus.Weapons, 0.9f, isLocal ? VoicePriority.Self : VoicePriority.Combat, 150f, delay,
                    useGunshotCurve: pos.HasValue, useDistantCutoff: false, refDistance: 25f);
            }

            return ok;
        }

        /// <summary>
        /// Đạn sắp rơi ở `position` sau `secondsToImpact` giây: tiếng rít (mẫu kết thúc đúng lúc chạm đất nên bắt đầu từ
        /// offset). TS: mortar.ts playMortarWhistle.
        /// </summary>
        public bool PlayMortarWhistle(Vector3 position, float secondsToImpact)
        {
            EnsureInitialized();
            if (AudioMath.Distance3D(position, ListenerPosition) >= WhistleHearing)
            {
                return true;
            }

            AudioClip clip = _bank.Pick(VehicleSoundGroups.Whistle);
            if (clip == null)
            {
                return false;
            }

            float offset = WhistleMath.StartOffset(clip.length, secondsToImpact);
            float delay = WhistleMath.StartDelay(clip.length, secondsToImpact);
            bool ok = PlayClipInternal(clip, position, 0.6f, Bus.Sfx, 1f, VoicePriority.Vital, WhistleHearing, delay,
                useGunshotCurve: false, useDistantCutoff: false, refDistance: 25f);
            if (ok && offset > 0.01f && delay <= 0f)
            {
                VehSeekNewestVoice(clip, offset);
            }

            return ok;
        }

        /// <summary>Dời vị trí phát của voice vừa mở (cùng clip, Start lớn nhất) tới `offset` giây.</summary>
        private void VehSeekNewestVoice(AudioClip clip, float offset)
        {
            PooledVoice best = null;
            for (int i = 0; i < _pool.Count; i++)
            {
                PooledVoice v = _pool[i];
                if (v.Active && v.Source != null && v.Source.clip == clip && (best == null || v.Start >= best.Start))
                {
                    best = v;
                }
            }

            if (best != null && best.Source != null)
            {
                best.Source.time = Mathf.Clamp(offset, 0f, Mathf.Max(0f, clip.length - 0.02f));
            }
        }

        /// <summary>Tên lửa/rocket rời ống. TS: air.ts playMissileLaunch.</summary>
        public bool PlayMissileLaunch(Vector3 position)
        {
            EnsureInitialized();
            float d = AudioMath.Distance3D(position, ListenerPosition);
            if (d >= MissileHearing)
            {
                return true;
            }

            return PlaySample(VehicleSoundGroups.MissileLaunch, position, 0.9f, Bus.Sfx, null, null, VoicePriority.Combat, MissileHearing, VehSoundDelay(d, true));
        }

        /// <summary>Chùm pháo sáng bung ra. TS: air.ts playFlares.</summary>
        public bool PlayFlares(Vector3 position)
        {
            EnsureInitialized();
            return PlaySample(VehicleSoundGroups.Flare, position, 0.8f, Bus.Sfx, null, VehicleSoundGroups.FlareIds, VoicePriority.Combat, FlareHearing);
        }

        /// <summary>Đạn nảy khỏi giáp xe tăng: "keng". TS: motors.ts playRicochet.</summary>
        public bool PlayArmorRicochet(Vector3 position)
        {
            EnsureInitialized();
            bool ok = PlaySample(VehicleSoundGroups.Ricochet, position, 0.7f, Bus.Sfx, null, null, VoicePriority.Combat, 160f);
            PlaySample(VehicleSoundGroups.HitArmor, position, 0.45f, Bus.Sfx, null, null, VoicePriority.Combat, 90f);
            return ok;
        }

        /// <summary>Xích xe tăng đứt: thép gãy. TS: motors.ts playTrackSnap.</summary>
        public bool PlayTrackSnap(Vector3 position)
        {
            EnsureInitialized();
            bool ok = PlaySample(VehicleSoundGroups.ImpactMetal, position, 0.8f, Bus.Sfx, null, null, VoicePriority.Combat, 120f);
            PlaySample(VehicleSoundGroups.CrashLight, position, 0.4f, Bus.Sfx, null, null, VoicePriority.Combat, 90f, 0.05f);
            return ok;
        }

        /// <summary>
        /// Phương tiện đâm vật cứng. `intensity` 0–1 theo mức sụt tốc độ; xe nặng (xe tăng, tàu) dùng tiếng nặng + sub.
        /// Của mình (ngồi trong) không có vị trí, to hơn một chút.
        /// </summary>
        public bool PlayVehicleCrash(Vector3 position, float intensity, bool heavy, bool isLocal)
        {
            EnsureInitialized();
            float k = Mathf.Clamp01(intensity);
            Vector3? pos = isLocal ? (Vector3?)null : position;
            float hearing = heavy ? 220f : 150f;
            float d = pos.HasValue ? AudioMath.Distance3D(position, ListenerPosition) : 0f;
            if (pos.HasValue && d >= hearing)
            {
                return true;
            }

            float delay = VehSoundDelay(d, pos.HasValue);
            float vol = Mathf.Lerp(0.35f, 1f, k);
            VoicePriority prio = isLocal ? VoicePriority.Self : VoicePriority.Vital;
            bool ok = PlaySample(heavy ? VehicleSoundGroups.CrashHeavy : VehicleSoundGroups.CrashLight, pos, vol, Bus.Sfx, null, null, prio, hearing, delay);
            PlaySample(VehicleSoundGroups.ImpactMetal, pos, 0.6f * k, Bus.Sfx, null, null, prio, hearing * 0.6f, delay);
            if (heavy && k > 0.4f)
            {
                AudioClip thump = _bank.Pick(VehicleSoundGroups.ThumpHeavy);
                if (thump != null)
                {
                    PlayClipInternal(thump, pos, 0.5f * k, Bus.Sfx, 0.6f, prio, 160f, delay,
                        useGunshotCurve: pos.HasValue, useDistantCutoff: false, refDistance: 25f);
                }
            }

            return ok;
        }

        /// <summary>
        /// Nhả ga: "ục" trầm + lép bép ngắn (W23). `intensity` 0–1; xe tăng nặng/trầm hơn. Của mình (position = null) phát không định vị.
        /// </summary>
        public bool PlayEnginePop(Vector3? position, float intensity, bool heavy)
        {
            float k = Mathf.Clamp01(intensity);
            return PlaySample(VehicleSoundGroups.EnginePop, position, Mathf.Lerp(0.22f, 0.6f, k) * (heavy ? 1.15f : 1f), Bus.Sfx,
                heavy ? 0.85f : 1.05f, null, position.HasValue ? VoicePriority.Combat : VoicePriority.Self, 70f);
        }

        /// <summary>Bíp khoá mục tiêu trong ống IGLA (khoá chín: cao). TS: air.ts playLockBeep, bus UI, mức 0,32.</summary>
        public bool PlayLockBeep(bool locked)
        {
            return PlaySample(BeepCadence.LockGroup(locked), null, 0.32f, Bus.Ui, null, null, VoicePriority.Self);
        }

        /// <summary>Còi buồng lái: 1 bị ngắm, 2 bị khoá, 3 tên lửa bay tới. TS: air.ts playCockpitWarning, bus UI, mức 0,36.</summary>
        public bool PlayCockpitWarning(int level)
        {
            string group = BeepCadence.WarnGroup(level);
            return group != null && PlaySample(group, null, 0.36f, Bus.Ui, null, null, VoicePriority.Self);
        }

        /// <summary>Hệ số cỡ nổ thêm lớp nặng: shell 1,0; mine 0,7; còn lại 0 (frag, flash, smoke đủ với PlayExplosion).</summary>
        public static float HeavyBlastSize(string kind)
        {
            switch (kind)
            {
                case "shell": return 1f;
                case "mine": return 0.7f;
                default: return 0f;
            }
        }

        /// <summary>
        /// Lớp nổ nặng cộng thêm trên PlayExplosion (đạn pháo/mìn): cú đập hạ âm + đuôi dội lăn theo môi trường (K6).
        /// Dùng `size` (xem HeavyBlastSize) để chọn cỡ.
        /// </summary>
        public bool PlayHeavyBlastLayers(Vector3 position, float size, float volume = 1f)
        {
            EnsureInitialized();
            if (size <= 0f)
            {
                return false;
            }

            float d = AudioMath.Distance3D(position, ListenerPosition);
            if (d >= AudioDefaults.DefaultExplosionHearing)
            {
                return true;
            }

            if (WaterImpact.Submerged(position.y)) return PlayUnderwaterBlast(position, volume);

            float delay = VehSoundDelay(d, true);
            bool ok = false;
            AudioClip thump = _bank.Pick(VehicleSoundGroups.ThumpHeavy);
            if (thump != null && d < 220f)
            {
                ok = PlayClipInternal(thump, position, Mathf.Clamp01(0.8f * size * volume), Bus.Sfx, Mathf.Lerp(0.8f, 0.55f, size),
                    d < 40f ? VoicePriority.Vital : VoicePriority.Combat, 260f, delay,
                    useGunshotCurve: true, useDistantCutoff: true, refDistance: 30f);
            }

            EnvShape shape = VehEnvShape(out string tailGroup);
            AudioClip tail = _bank.Pick(tailGroup);
            if (tail != null)
            {
                float far = 1f + 0.5f * Mathf.Min(1f, d / 200f);
                ok |= PlayClipInternal(tail, position, Mathf.Clamp01(0.7f * size * volume * (float)shape.Tail * far), Bus.Sfx, VehRand(0.88f, 0.98f),
                    VoicePriority.Distant, AudioDefaults.DefaultExplosionHearing, delay + 0.12f,
                    useGunshotCurve: true, useDistantCutoff: true, refDistance: 60f,
                    maxCutoffOverride: Mathf.Min(AudioMath.UnfilteredCutoffHz, (float)shape.Cut));
            }

            return ok;
        }

        /// <summary>Nổ dưới nước: chỉ còn tiếng ục trầm, đục.</summary>
        public bool PlayUnderwaterBlast(Vector3 position, float volume = 1f)
        {
            EnsureInitialized();
            AudioClip thump = _bank.Pick(VehicleSoundGroups.ThumpHeavy);
            return thump != null && PlayClipInternal(thump, position, Mathf.Clamp01(0.9f * volume), Bus.Sfx, 0.5f, VoicePriority.Combat, 260f,
                VehSoundDelay(AudioMath.Distance3D(position, ListenerPosition), true),
                useGunshotCurve: false, useDistantCutoff: true, refDistance: 60f, maxCutoffOverride: 500f);
        }

        /// <summary>Cột nước đạn/ngư lôi/máy bay rơi. `size` như NavalFx.tsx (0,9 rocket … 2,2 pháo chính).</summary>
        public bool PlayWaterSplash(Vector3 position, float size)
        {
            EnsureInitialized();
            float s = Mathf.Max(0.3f, size);
            return PlaySample(VehicleSoundGroups.ImpactWater, position, Mathf.Min(1f, 0.5f + s * 0.25f) * 0.8f, Bus.Sfx,
                Mathf.Clamp(1.1f / Mathf.Sqrt(s), 0.6f, 1.3f), null, VoicePriority.Combat, 120f + 40f * s);
        }

        /// <summary>Mở một vòng còi báo động (mẫu "siren" dài 6 s, lặp). Người gọi tự điều mức bằng SirenEnvelope.</summary>
        public SampleLoop CreateSirenLoop()
        {
            return CreateLoop(VehicleSoundGroups.Siren, Bus.Sfx);
        }

        /// <summary>
        /// Phát thử một âm phương tiện cho AudioLab: variant là một mục của VehicleLabVariants.
        /// `distance` (m) chỉ dùng để chọn cỡ khi cần; `position` là chỗ nguồn.
        /// </summary>
        public bool PlayLabVehicleSound(string variant, Vector3 position, float distance)
        {
            switch (variant)
            {
                case VehicleLabVariants.Cannon: return PlayCannon(position, false);
                case VehicleLabVariants.CannonSelf: return PlayCannon(null, true);
                case VehicleLabVariants.Mortar: return PlayMortarFire(position, false);
                case VehicleLabVariants.MortarWhistle: return PlayMortarWhistle(position, 1.6f);
                case VehicleLabVariants.Missile: return PlayMissileLaunch(position);
                case VehicleLabVariants.Flares: return PlayFlares(position);
                case VehicleLabVariants.Ricochet: return PlayArmorRicochet(position);
                case VehicleLabVariants.TrackSnap: return PlayTrackSnap(position);
                case VehicleLabVariants.CrashLight: return PlayVehicleCrash(position, 0.7f, false, false);
                case VehicleLabVariants.CrashHeavy: return PlayVehicleCrash(position, 1f, true, false);
                case VehicleLabVariants.LockSeek: return PlayLockBeep(false);
                case VehicleLabVariants.LockLocked: return PlayLockBeep(true);
                case VehicleLabVariants.WarnAimed: return PlayCockpitWarning(1);
                case VehicleLabVariants.WarnLocked: return PlayCockpitWarning(2);
                case VehicleLabVariants.WarnMissile: return PlayCockpitWarning(3);
                case VehicleLabVariants.ShellBlast:
                    PlayExplosion(position, "shell");
                    return PlayHeavyBlastLayers(position, HeavyBlastSize("shell"));
                case VehicleLabVariants.Splash: return PlayWaterSplash(position, Mathf.Clamp(distance / 150f, 0.9f, 2.2f));
                default: return false;
            }
        }
    }

    /// <summary>Các mục "Phương tiện / hoả lực nặng" của AudioLab (AudioLabCatalog.VehicleVariants).</summary>
    public static class VehicleLabVariants
    {
        public const string Cannon = "cannon";
        public const string CannonSelf = "cannon-self";
        public const string Mortar = "mortar";
        public const string MortarWhistle = "mortar-whistle";
        public const string Missile = "missile";
        public const string Flares = "flares";
        public const string Ricochet = "ricochet";
        public const string TrackSnap = "track-snap";
        public const string CrashLight = "crash-light";
        public const string CrashHeavy = "crash-heavy";
        public const string LockSeek = "lock-seek";
        public const string LockLocked = "lock-locked";
        public const string WarnAimed = "warn-aimed";
        public const string WarnLocked = "warn-locked";
        public const string WarnMissile = "warn-missile";
        public const string ShellBlast = "shell-blast";
        public const string Splash = "splash";

        public static readonly string[] All =
        {
            Cannon, CannonSelf, Mortar, MortarWhistle, Missile, Flares, Ricochet, TrackSnap, CrashLight, CrashHeavy,
            LockSeek, LockLocked, WarnAimed, WarnLocked, WarnMissile, ShellBlast, Splash,
        };
    }
}
