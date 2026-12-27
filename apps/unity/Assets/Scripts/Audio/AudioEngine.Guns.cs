using System;
using TenTides.Core.Audio;
using UnityEngine;

namespace TenTides.Audio
{
    /// <summary>Tóm tắt phát súng gần nhất (cho test EditMode và AudioLab).</summary>
    public sealed class GunShotReport
    {
        /// <summary>Tăng mỗi phát đã dựng lớp.</summary>
        public int Serial;
        public string WeaponId = "";
        public string Cls = "";
        /// <summary>Số voice đã chiếm (≤ 3).</summary>
        public int Voices;
        /// <summary>Voice thân súng gần, voice bản xa, voice đuôi vang.</summary>
        public bool Body, Distant, Tail;
        /// <summary>Lớp trộn thêm vào voice thân súng: cơ khí (súng mình), thump (≤ 40 m).</summary>
        public bool Mech, Thump;
        /// <summary>Có đợt dội đồi trên voice đuôi.</summary>
        public bool HillEcho;
        public Acoustic Env;
        /// <summary>Trễ tiếng tới tai (s): khoảng cách / 343.</summary>
        public float Delay;
        /// <summary>Khoảng cách kiểu web (m) và trọng số crossfade gần / xa.</summary>
        public float Distance, NearWeight, FarWeight;
        public string TailGroup = "";
        /// <summary>Tiếng dội trên voice chủ (phản xạ sớm + dội vách): số lượng và trễ (s).</summary>
        public int Taps;
        public readonly float[] TapDelays = new float[GunLayerSpec.MaxTaps];
        /// <summary>Mức (âm lượng AudioSource trước khoảng cách) của thân, bản xa, đuôi.</summary>
        public float BodyVolume, DistantVolume, TailVolume;
    }

    /// <summary>
    /// Tiếng súng nhiều lớp (NEXT-PLAN B-AUD-3), đạn bay ngang tai (B-AUD-7) và thao tác súng theo pha (B-AUD-9).
    /// Một phát dùng tối đa 3 voice: thân súng gần (mẫu của khẩu + lớp cơ khí / thump + phản xạ sớm / dội vách trộn trong
    /// <see cref="GunLayerFx"/>), bản xa (crossfade 100–220 m), đuôi vang theo môi trường của nguồn (+ dội đồi).
    /// Mức từng lớp tính bằng <see cref="GunSound.Mix"/> (port guns.ts, có vector). Không cấp phát mỗi phát.
    /// </summary>
    public sealed partial class AudioEngine
    {
        /// <summary>Thang mức web (trước bộ nén, súng to nhất ≈ 1,75) → âm lượng AudioSource.</summary>
        public const float GunLevelScale = 0.6f;
        /// <summary>Tiếng thao tác của người khác nghe được trong chừng này mét (A6).</summary>
        public const float RemoteFoleyHearing = 28f;
        public const int LocalFoleyOwner = 1;
        public const int LocalShotFoleyOwner = 2;
        private const int FoleyCapacity = 64;

        private struct FoleyItem
        {
            public bool Active;
            public int Owner;
            public double At;
            public GunFoleyKind Kind;
            public float Gain;
            public bool HasPos;
            public Vector3 Pos;
        }

        private readonly GunLayerSpec _gunSpec = new GunLayerSpec();
        private readonly GunPcmCache _gunPcm = new GunPcmCache();
        private readonly AcousticGrid _gunGrid = new AcousticGrid();
        private readonly FoleyItem[] _foley = new FoleyItem[FoleyCapacity];
        private readonly double[] _echoDelay = new double[3];
        private readonly double[] _echoGain = new double[3];
        private readonly double[] _echoPan = new double[3];
        private readonly GunFoleyEvent[] _foleyBuf = new GunFoleyEvent[GunSoundFoley.MaxEvents];
        private AcousticMap _gunMap;
        private Func<AcousticMap> _gunMapGetter;
        private Func<string, double> _gunDamageOf;
        private bool _gunSpecPending;
        private PooledVoice _gunLastVoice;
        private double _gunLastLocalShot = -1e9;

        /// <summary>Phát súng gần nhất đã dựng lớp.</summary>
        public GunShotReport LastGunShot { get; } = new GunShotReport();

        /// <summary>Môi trường âm của mọi phát (AudioLab, test); null: dò theo bản đồ.</summary>
        public Acoustic? GunEnvironmentOverride { get; set; }

        /// <summary>Khoảng cách vách giả đi kèm GunEnvironmentOverride (8 hướng; null: không có tiếng dội vách).</summary>
        public double[] GunWallsOverride { get; set; }

        /// <summary>Số sự kiện thao tác súng đang chờ phát.</summary>
        public int PendingFoleyCount
        {
            get
            {
                int n = 0;
                for (int i = 0; i < _foley.Length; i++) if (_foley[i].Active) n++;
                return n;
            }
        }

        /// <summary>
        /// Gắn bản đồ âm (khối nhà, độ cao, cây; toạ độ web) để dò môi trường quanh chỗ bắn bằng lưới ô 6 m của K6. Null khi rời trận.
        /// </summary>
        public void SetGunAcousticMap(AcousticMap map)
        {
            _gunMap = map;
            if (_gunMapGetter == null) _gunMapGetter = () => _gunMap;
            _gunGrid.SetMap(map != null ? _gunMapGetter : null);
        }

        public bool HasGunAcousticMap => _gunMap != null;

        /// <summary>Tra sát thương theo tên súng (để lấy cao độ riêng: khẩu nặng hơi trầm). Null: theo nhóm.</summary>
        public void SetGunDamageLookup(Func<string, double> damageOf)
        {
            _gunDamageOf = damageOf;
        }

        // ------------------------------------------------------------------ hook từ AudioEngine.cs

        /// <summary>Gọi trong PlayClipInternal ngay trước Play: giao lớp phụ cho voice tiếng súng, tắt bộ lọc với voice khác.</summary>
        private void GunHookBeforePlay(PooledVoice slot)
        {
            AudioSource src = slot.Source;
            if (src == null) return;
            src.TryGetComponent(out GunLayerFx fx);
            if (_gunSpecPending)
            {
                if (fx == null) fx = src.gameObject.AddComponent<GunLayerFx>();
                fx.Configure(_gunSpec);
                src.spread = _gunSpec.Spread;
                _gunLastVoice = slot;
                _gunSpecPending = false;
                return;
            }
            if (fx != null && fx.enabled) fx.enabled = false;
            if (src.spread != 0f) src.spread = 0f;
        }

        /// <summary>Gọi đầu PlayGunshot: true nếu đã phát bằng đường nhiều lớp (kết quả ở `result`).</summary>
        private bool TryPlayLayeredGunshot(string weaponId, Vector3? position, bool isLocal, bool suppressed, string weaponClass, float volume, out bool result)
        {
            result = true;
            EnsureInitialized();
            if (_bank == null || !_bank.HasGroup(GunSampleMap.TailOpen)) return false;
            result = PlayLayered(weaponId, position, isLocal, suppressed, weaponClass, double.NaN, volume);
            return true;
        }

        /// <summary>Gọi đầu PlayBulletWhiz (API cũ: chỉ biết siêu thanh hay không).</summary>
        private bool TryPlayLegacyWhiz(Vector3 closestPoint, float missDistance, float delaySeconds, bool supersonic, out bool result)
        {
            result = false;
            EnsureInitialized();
            if (_bank == null || !_bank.HasGroup(GunSampleMap.Whiz)) return false;
            result = PlayBulletFlyby(closestPoint, missDistance, delaySeconds, supersonic ? 900f : 300f, supersonic);
            return true;
        }

        // ------------------------------------------------------------------ tiếng súng

        /// <summary>
        /// Một phát súng nhiều lớp. `damage` NaN: tra SetGunDamageLookup hoặc theo nhóm. Trả false nếu không có mẫu nào.
        /// `weaponId` dạng "m416@urban" (AudioLab) thì ép môi trường cho phát đó.
        /// </summary>
        public bool PlayGunshotLayered(string weaponId, Vector3? position, bool isLocal, bool suppressed, string weaponClass, double damage, float volume = 1f)
        {
            EnsureInitialized();
            if (_bank == null || !_bank.HasGroup(GunSampleMap.TailOpen))
            {
                return PlayGunshot(weaponId, position, isLocal, suppressed, weaponClass, volume);
            }
            return PlayLayered(weaponId, position, isLocal, suppressed, weaponClass, damage, volume);
        }

        private static double DefaultDamage(string cls)
        {
            switch (cls)
            {
                case "pistol": return 34;
                case "smg": return 30;
                case "lmg": return 40;
                case "dmr": return 58;
                case "sniper": return 95;
                case "shotgun": return 24;
                case "launcher": return 0;
                default: return 42;
            }
        }

        private bool PlayLayered(string weaponId, Vector3? position, bool isLocal, bool suppressed, string weaponClass, double damage, float volume)
        {
            string wId = weaponId ?? string.Empty;
            Acoustic? labEnv = null;
            int at = wId.IndexOf('@');
            if (at >= 0)
            {
                // Chỉ AudioLab dùng (có cấp phát chuỗi, không ở đường chơi thật).
                if (Enum.TryParse(wId.Substring(at + 1), true, out Acoustic parsed)) labEnv = parsed;
                wId = wId.Substring(0, at);
            }

            string cls = !string.IsNullOrEmpty(weaponClass) ? weaponClass : InferWeaponClass(wId);
            if (double.IsNaN(damage)) damage = _gunDamageOf != null ? _gunDamageOf(wId) : double.NaN;
            if (double.IsNaN(damage)) damage = DefaultDamage(cls);
            if (isLocal) position = null;

            Vector3 lp = ListenerPosition;
            float d3 = position.HasValue ? AudioMath.Distance3D(position.Value, lp) : 0f;
            double webD = position.HasValue
                ? GunSound.SpatialDistance(position.Value.x - lp.x, position.Value.y - lp.y, position.Value.z - lp.z)
                : 0;

            // Môi trường: súng mình theo chỗ nghe, người khác theo chỗ bắn (TS dòng 854).
            Vector3 envAt = position ?? lp;
            ResolveGunEnvironment(envAt, labEnv, out Acoustic env, out System.Collections.Generic.IReadOnlyList<double> walls);

            double now = Clock();
            // AUD-FIX: khoá chuỗi theo nguồn (súng mình / ô 2 m của người bắn).
            int source = isLocal ? 1 : FixRemoteSource(position.Value);
            // AUD-OVERHAUL (B): môi trường có trễ theo nguồn, đổi thì đuôi môi trường cũ tắt (không chồng open + urban).
            if (!labEnv.HasValue && !GunEnvironmentOverride.HasValue)
            {
                env = OvStableEnv(source, env, now, isLocal ? ChainLocalTail : FixRemoteChain(position.Value, 3));
            }
            bool burst = isLocal && now - _gunLastLocalShot < 0.2;
            if (isLocal)
            {
                _gunLastLocalShot = now;
                SelfGunNoteShot(); // AUD-P0-FIX: đếm phát của mình cho probe
            }

            var input = new GunShotInput
            {
                WeaponId = wId,
                Cls = cls,
                Damage = damage,
                Local = isLocal,
                Suppressed = suppressed,
                Burst = burst,
                D = webD,
                Env = env,
                // AUD-OVERHAUL (B): biến thiên chỉ còn micro-pitch ±1–2 % và gain ±0,5 dB (GunSound.Mix: Lerp(0.97, 1.03, r) cho
                // cao độ, Lerp(0.92, 1.04, r) cho độ to → thu hẹp r quanh 0,5).
                RRate = 0.5 + (_rng.NextDouble() - 0.5) * 0.33,
                RLoud = 0.5 + (_rng.NextDouble() - 0.5) * 0.9,
                RRec = 0.5 + (_rng.NextDouble() - 0.5) * 0.6,
                RHill = _rng.NextDouble(),
            };
            GunShotMix mix = GunSound.Mix(input);
            float hearing = (float)mix.Range;
            if (!mix.Audible || (position.HasValue && d3 >= hearing)) return true;

            float gU = position.HasValue ? AudioMath.GunshotDistanceGain(d3, hearing, (float)GunSound.RefDistance) : 1f;
            if (gU < 1e-4f) return true;
            float delay = position.HasValue && UseSpeedOfSoundDelay() ? AudioMath.SpeedOfSoundDelay(d3) : 0f;
            float scale = GunLevelScale * Mathf.Max(0f, volume);

            double x = 0, nearW = 1, farW = 0;
            if (!isLocal && !suppressed) x = GunSound.Crossfade(webD, out nearW, out farW);
            bool nearHost = nearW >= farW;

            GunShotReport rep = LastGunShot;
            rep.Serial++;
            rep.WeaponId = wId;
            rep.Cls = cls;
            rep.Voices = 0;
            rep.Body = rep.Distant = rep.Tail = rep.Mech = rep.Thump = rep.HillEcho = false;
            rep.Env = env;
            rep.Delay = delay;
            rep.Distance = (float)webD;
            rep.NearWeight = (float)nearW;
            rep.FarWeight = (float)farW;
            rep.TailGroup = "";
            rep.Taps = 0;
            rep.BodyVolume = rep.DistantVolume = rep.TailVolume = 0f;

            VoicePriority prio = isLocal
                ? VoicePriority.Self
                : (d3 > VoiceLimiter.DISTANT_GUNFIRE ? VoicePriority.Distant : VoicePriority.Combat);
            bool hadClip = false;
            _bank.RepeatKey = source; // trả về 0 ngay trước return cuối hàm

            // 1. Thân súng gần: mẫu của khẩu (hoặc giảm thanh), cơ khí của mình, thump, phản xạ sớm, dội vách.
            if (nearW > 1e-3)
            {
                AudioClip body = PickGunshotClip(wId, cls, suppressed, false, out _);
                double level = mix.DryLevel * (suppressed ? 1.6 : 1) * nearW;
                hadClip |= body != null;
                if (body != null && level > 1e-5)
                {
                    _gunSpec.Clear();
                    if (isLocal)
                    {
                        string mech = GunSampleMap.MechGroup(cls);
                        if (mech != null && _gunSpec.AddOverlay(_gunPcm.Get(_bank.PickIndex(mech, 0)), (float)(0.99 + 0.02 * _rng.NextDouble()), (float)(GunSampleMap.MechLevel(cls) * (suppressed ? 1.25 : 1) / level), 0f))
                        {
                            rep.Mech = true;
                        }
                    }
                    if (mix.Thump > 0 && _gunSpec.AddOverlay(_gunPcm.Get(_bank.PickIndex(GunSampleMap.ThumpGroup(cls), 0)), (float)(1.1 - 0.3 * mix.Heavy), (float)(0.8 * mix.Thump / level), 0f))
                    {
                        rep.Thump = true;
                    }
                    if (nearHost) AddRoomTaps(mix, walls, isLocal, level);
                    // AUD-FIX: chuẩn độ to mẫu trong bộ mẫu của khẩu (GunNormGain) và bỏ đoạn im đầu mẫu.
                    _gunSpec.HostGain = GunNormGain(body, wId, cls, suppressed, false);
                    FixPrepareLayer(isLocal ? ChainLocalBody : FixRemoteChain(position.Value, 1), isLocal ? ChainCapLocalBody : ChainCapRemoteBody, source, -1, skipLead: true);
                    bool v = PlayGunLayer(body, position, (float)(level * scale / gU), (float)mix.RecRate, prio, hearing, delay, !isLocal);
                    if (v)
                    {
                        rep.Body = true;
                        rep.Voices++;
                        rep.BodyVolume = (float)(level * scale);
                        if (nearHost) CopyTapsToReport(rep);
                        // Không có vách K6 thì lớp trộn (AUD-MIX) thêm tiếng dội; có vách thì đã có dội trong AddRoomTaps, tránh dội hai lần.
                        if (walls == null) MixGunshotReflections(body, position, (float)(level * scale), delay, isLocal, suppressed, d3);
                    }
                }
            }

            // 2. Bản xa (đã có vọng sẵn trong bản ghi), lọc thấp theo khoảng cách, crossfade với bản gần.
            if (farW > 1e-3)
            {
                AudioClip far = PickDistantGunshotClip(wId, cls);
                double level = GunSound.DistantLevel(mix) * farW;
                hadClip |= far != null;
                if (far != null && level > 1e-5)
                {
                    _gunSpec.Clear();
                    if (!nearHost) AddRoomTaps(mix, walls, false, level);
                    _gunSpec.HostGain = GunNormGain(far, wId, cls, false, true); // AUD-FIX
                    FixPrepareLayer(FixRemoteChain(position.Value, 2), ChainCapFar, source, -1, skipLead: true);
                    bool v = PlayGunLayer(far, position, (float)(level * scale / gU), (float)mix.RecRate, VoicePriority.Distant, hearing, delay, true);
                    if (v)
                    {
                        rep.Distant = true;
                        rep.Voices++;
                        rep.DistantVolume = (float)(level * scale);
                        if (!nearHost) CopyTapsToReport(rep);
                    }
                }
            }

            // 3. Đuôi vang theo môi trường của nguồn, lọc theo khoảng cách / môi trường, rộng; dội đồi muộn cho súng lớn ở xa.
            double tailLevel = mix.TailLevel * GunSound.TailRecFactor(x);
            if (tailLevel * scale > 1e-3)
            {
                // AUD-OVERHAUL (B): một đoạn đuôi cố định mỗi môi trường, nhóm không đổi theo khoảng cách / dội đồi.
                string group = env == Acoustic.Open && IsValley(_gunMap, -envAt.x, envAt.z)
                    ? GunSampleTable.TailValley
                    : GunSampleTable.TailGroup(env, cls);
                AudioClip tail = _bank.PickIndex(group, GunSampleTable.TailVariant(group)) ?? _bank.PickIndex(GunSampleMap.TailOpen, GunSampleTable.TailVariant(GunSampleMap.TailOpen));
                hadClip |= tail != null;
                if (tail != null)
                {
                    _gunSpec.Clear();
                    _gunSpec.PostCut = mix.TailCut < 19000 ? (float)mix.TailCut : 0f;
                    _gunSpec.Spread = position.HasValue ? 90f : 0f;
                    bool hill = mix.HillEcho && _gunSpec.AddTap(
                        Mathf.Min((float)mix.HillDelay, GunLayerFx.MaxTapDelaySeconds),
                        (float)(mix.HillLevel / tailLevel), 0f, 1500f);
                    // AUD-FIX: đuôi của súng mình là Vital (súng địch không cướp mất đuôi giữa loạt → lúc có đuôi lúc không).
                    FixPrepareLayer(isLocal ? ChainLocalTail : FixRemoteChain(position.Value, 3), isLocal ? ChainCapTail : ChainCapRemoteTail, source, -1);
                    bool v = PlayGunLayer(tail, position, (float)(tailLevel * scale / gU), Mathf.Sqrt((float)mix.Rate), isLocal ? VoicePriority.Vital : VoicePriority.Distant, hearing, delay + 0.004f, true);
                    if (v)
                    {
                        rep.Tail = true;
                        rep.HillEcho = hill;
                        rep.TailGroup = group;
                        rep.Voices++;
                        rep.TailVolume = (float)(tailLevel * scale);
                    }
                }
            }

            // Như PlaySample: true khi đã phát hoặc bị cắt có chủ đích (giới hạn voice, tắt tiếng); false khi thiếu mẫu.
            _bank.RepeatKey = 0;
            return hadClip;
        }

        public const double ValleyRadius = 150;
        public const double ValleyDepth = 8;

        /// <summary>
        /// Thung lũng: đứng thấp, ít nhất 5/8 hướng cách 150 m cao hơn từ 8 m (toạ độ web). Chỉ đổi đuôi của bãi trống.
        /// </summary>
        public static bool IsValley(AcousticMap map, double x, double z)
        {
            if (map?.HeightAt == null) return false;
            double floor = map.HeightAt(x, z) + ValleyDepth;
            int walls = 0;
            for (int k = 0; k < 8; k++)
            {
                double a = k * Math.PI / 4;
                if (map.HeightAt(x + Math.Cos(a) * ValleyRadius, z + Math.Sin(a) * ValleyRadius) >= floor) walls++;
            }
            return walls >= 5;
        }

        /// <summary>Phản xạ sớm trong nhà (TS dòng 901–906) và dội vách theo echoTaps (908–913), tương đối so với mức voice chủ.</summary>
        private void AddRoomTaps(in GunShotMix mix, System.Collections.Generic.IReadOnlyList<double> walls, bool isLocal, double hostLevel)
        {
            if (hostLevel <= 1e-6) return;
            if (mix.Boom > 0)
            {
                for (int i = 0; i < GunSound.BoomDelays.Length; i++)
                {
                    _gunSpec.AddTap((float)GunSound.BoomDelays[i], (float)(mix.RoomLevel * GunSound.BoomGains[i] * mix.Boom / hostLevel), 0f, (float)mix.BoomCut);
                }
            }
            if (walls != null && mix.Slap > 0)
            {
                Vector3 f = ListenerForward;
                double yaw = Math.Atan2(f.x, -f.z);
                int n = GunSound.EchoTapsInto(walls, yaw, mix.Slap, mix.SlapMax, _echoDelay, _echoGain, _echoPan);
                for (int i = 0; i < n; i++)
                {
                    _gunSpec.AddTap((float)_echoDelay[i], (float)(mix.RoomLevel * _echoGain[i] * mix.SlapScale / hostLevel),
                        (float)(_echoPan[i] * (isLocal ? 1.0 : 0.5)), (float)mix.SlapCut);
                }
            }
        }

        private void CopyTapsToReport(GunShotReport rep)
        {
            rep.Taps = _gunSpec.TapCount;
            for (int i = 0; i < rep.Taps; i++) rep.TapDelays[i] = _gunSpec.TapDelay[i];
        }

        private void ResolveGunEnvironment(Vector3 unityPos, Acoustic? labEnv, out Acoustic env, out System.Collections.Generic.IReadOnlyList<double> walls)
        {
            if (labEnv.HasValue)
            {
                env = labEnv.Value;
                walls = GunSampleMap.LabWalls(env);
                return;
            }
            if (GunEnvironmentOverride.HasValue)
            {
                env = GunEnvironmentOverride.Value;
                walls = GunWallsOverride;
                return;
            }
            AcousticCell cell = _gunMap != null ? _gunGrid.At(-unityPos.x, unityPos.y, unityPos.z, Clock()) : null;
            if (cell != null)
            {
                env = cell.Kind;
                walls = cell.Walls;
                return;
            }
            // Chưa có bản đồ âm: theo môi trường dò quanh người nghe (3 loại cũ).
            env = _currentEnvironment == AcousticEnvironment.Outdoor ? Acoustic.Open : Acoustic.Indoor;
            walls = null;
        }

        /// <summary>Phát một lớp với thông số _gunSpec đã điền; trả true nếu đã chiếm một voice (bể chung hoặc kênh riêng súng mình), false nếu bị cắt / im lặng.</summary>
        private bool PlayGunLayer(AudioClip clip, Vector3? pos, float volume, float rate, VoicePriority prio, float hearing, float delay, bool distantCutoff)
        {
            _gunLastVoice = null;
            _gunSpecPending = true;
            bool started = false;
            try
            {
                PlayClipInternal(clip, pos, volume, Bus.Weapons, rate, prio, hearing, delay,
                    useGunshotCurve: pos.HasValue, useDistantCutoff: distantCutoff, refDistance: (float)GunSound.RefDistance);
            }
            finally
            {
                _gunSpecPending = false;
                started = FixFinishLayer(); // AUD-FIX: xoá thông số chuỗi đang chờ dù tiếng bị bỏ
            }
            return started;
        }

        // ------------------------------------------------------------------ đạn bay ngang tai

        /// <summary>
        /// Đạn bay ngang tai (B-AUD-7, TS: playBulletWhiz): siêu thanh có tiếng nứt (gắt theo vận tốc), cận âm / giảm thanh chỉ rít
        /// khi dưới 4 m, sát tai dưới 1 m thêm cú "chát". Một voice, lớp rít / chát trộn trong GunLayerFx.
        /// </summary>
        public bool PlayBulletFlyby(Vector3 closestPoint, float missDistance, float delaySeconds, float velocity, bool supersonic)
        {
            EnsureInitialized();
            Vector3 lp = ListenerPosition;
            float d3 = AudioMath.Distance3D(closestPoint, lp);
            double webD = GunSound.SpatialDistance(closestPoint.x - lp.x, closestPoint.y - lp.y, closestPoint.z - lp.z);
            double g = GunSound.SpatialGain(webD, GunSoundFlyby.Range, GunSoundFlyby.Ref);
            if (g <= 0) return false;
            var p = new FlybyPlan();
            if (!GunSoundFlyby.Levels(missDistance, g, supersonic, velocity, ref p)) return false;

            AudioClip main = supersonic ? (_bank.Pick(GunSampleMap.Crack) ?? _bank.Pick(GunSampleMap.Whiz)) : (_bank.Pick(GunSampleMap.Whiz) ?? _bank.Pick(GunSampleMap.Crack));
            if (main == null) return false;

            _gunSpec.Clear();
            float mach = (float)p.Mach;
            if (supersonic && p.Whizzes)
            {
                _gunSpec.AddOverlay(_gunPcm.Get(_bank.Pick(GunSampleMap.Whiz)), 1f, (float)p.WhizzLevel, 0.002f);
            }
            if (p.Snap)
            {
                _gunSpec.AddOverlay(_gunPcm.Get(_bank.Pick(GunSampleMap.Snap)), 1f, 0.9f, 0f);
            }

            float gU = AudioMath.GunshotDistanceGain(d3, (float)GunSoundFlyby.Range, (float)GunSoundFlyby.Ref);
            if (gU < 1e-4f) gU = 1e-4f;
            float level = (float)p.Level * (supersonic ? 0.6f + 0.4f * mach : 1f);
            float rate = supersonic ? 0.95f + 0.1f * mach : 0.92f + 0.16f * (float)_rng.NextDouble();
            float vol = level * 0.8f / gU;
            _ovFlybyPending = true; // AUD-OVERHAUL: nhóm ngân sách Flyby
            try
            {
                PlayGunLayer(main, closestPoint, vol, rate * (0.97f + 0.06f * (float)_rng.NextDouble()), VoicePriority.Vital,
                    (float)GunSoundFlyby.Range, Mathf.Max(0f, delaySeconds), false);
            }
            finally
            {
                _ovFlybyPending = false;
            }
            return true;
        }

        // ------------------------------------------------------------------ thao tác súng (nạp đạn, bolt, bơm)

        /// <summary>Lên lịch một thao tác súng sau `delay` giây. `position` null: tiếng của chính mình (2D, ưu tiên cao).</summary>
        public bool ScheduleGunFoley(int owner, float delay, GunFoleyKind kind, float gain, Vector3? position)
        {
            double at = Clock() + Mathf.Max(0f, delay);
            for (int i = 0; i < _foley.Length; i++)
            {
                if (_foley[i].Active) continue;
                _foley[i].Active = true;
                _foley[i].Owner = owner;
                _foley[i].At = at;
                _foley[i].Kind = kind;
                _foley[i].Gain = gain;
                _foley[i].HasPos = position.HasValue;
                _foley[i].Pos = position ?? Vector3.zero;
                return true;
            }
            return false;
        }

        /// <summary>Bỏ mọi thao tác đang chờ của `owner` (đổi súng, bắn ngắt lần nạp từng viên, nạp xong).</summary>
        public void CancelGunFoley(int owner)
        {
            for (int i = 0; i < _foley.Length; i++)
            {
                if (_foley[i].Active && _foley[i].Owner == owner) _foley[i].Active = false;
            }
        }

        /// <summary>
        /// Lên lịch cả lần thay đạn (GunSoundFoley.Reload, khớp hoạt ảnh WeaponViewModel). Bỏ lịch cũ của `owner` trước.
        /// Trả số tiếng đã xếp.
        /// </summary>
        public int ScheduleGunReload(int owner, string cls, double seconds, int shells, bool flip, double reloadBase, double shellTime, Vector3? position)
        {
            CancelGunFoley(owner);
            if (position.HasValue && AudioMath.Distance3D(position.Value, ListenerPosition) > RemoteFoleyHearing) return 0;
            int n = GunSoundFoley.Reload(cls, seconds, shells, flip, reloadBase, shellTime, _foleyBuf);
            int put = 0;
            for (int i = 0; i < n; i++)
            {
                if (ScheduleGunFoley(owner, (float)_foleyBuf[i].T, _foleyBuf[i].Kind, (float)_foleyBuf[i].Gain, position)) put++;
            }
            return put;
        }

        /// <summary>Kéo khoá nòng (súng bắn tỉa) / bơm (shotgun bơm) sau một phát. Trả false nếu khẩu không cần.</summary>
        public bool ScheduleGunAfterShot(int owner, string cls, bool pump, Vector3? position)
        {
            if (!GunSoundFoley.AfterShot(cls, pump, out GunFoleyEvent ev)) return false;
            if (position.HasValue && AudioMath.Distance3D(position.Value, ListenerPosition) > RemoteFoleyHearing) return false;
            return ScheduleGunFoley(owner, (float)ev.T, ev.Kind, (float)ev.Gain, position);
        }

        /// <summary>Gọi trong Tick: phát các thao tác tới giờ.</summary>
        private void TickGunFoley(double now)
        {
            for (int i = 0; i < _foley.Length; i++)
            {
                if (!_foley[i].Active || _foley[i].At > now) continue;
                _foley[i].Active = false;
                FoleyItem it = _foley[i];
                string group = GunSampleMap.FoleyGroup(it.Kind);
                float rate = GunSampleMap.FoleyPitch(it.Kind) * (0.985f + 0.03f * (float)_rng.NextDouble());
                // AUD-OVERHAUL: một mẫu cố định mỗi thao tác (GunSampleTable.FoleyClip), không xoay vòng đoạn lệch độ to.
                AudioClip clip = _bank.PickNamed(group, GunSampleTable.FoleyClip(it.Kind)) ?? _bank.Pick(group);
                if (clip == null) continue;
                if (it.HasPos)
                {
                    PlayClipInternal(clip, it.Pos, it.Gain * 0.85f, Bus.Weapons, rate, VoicePriority.Combat, RemoteFoleyHearing, 0f,
                        useGunshotCurve: false, useDistantCutoff: false, refDistance: 20f);
                }
                else
                {
                    PlayClipInternal(clip, null, it.Gain * 0.7f, Bus.Weapons, rate, VoicePriority.Self, AudioDefaults.DefaultHearing, 0f,
                        useGunshotCurve: false, useDistantCutoff: false, refDistance: 20f);
                }
            }
        }
    }
}
