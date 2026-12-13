using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;

namespace TenTides.Audio
{
    /// <summary>Loại kênh riêng của súng mình.</summary>
    public enum SelfLaneKind
    {
        /// <summary>Thân súng (kèm cơ khí + thump + dội vách trộn trong GunLayerFx).</summary>
        Body = 0,
        /// <summary>Đuôi vang theo môi trường.</summary>
        Tail = 1,
        /// <summary>Phản xạ sớm / dội vách (bản sao thân súng lọc thấp, trễ).</summary>
        Reflection = 2,
    }

    /// <summary>Một nguồn phát cố định của kênh riêng súng mình.</summary>
    public sealed class SelfGunLane
    {
        public readonly AudioSource Source;
        public readonly GunLayerFx Fx;
        public readonly SelfLaneKind Kind;
        public readonly int Index;

        /// <summary>Đang giữ một tiếng (đã Play, chưa trả).</summary>
        public bool Busy;
        /// <summary>Đã bắt đầu mờ dần 5 ms để nhường chỗ (chờ trả).</summary>
        public bool Cutting;
        public long Serial;
        public double Start;
        public double End;
        public double CutAt;
        /// <summary>Âm lượng đích trước hệ số áp chế (AudioSource.volume = TargetGain × áp chế).</summary>
        public float TargetGain;
        public float HostGain = 1f;
        /// <summary>Khoá chuỗi cũ (ChainLocalBody / Tail / Reflection) để OvFadeChain tìm đúng đuôi cần tắt.</summary>
        public int Chain;
        public int ReflectionSlot = -1;
        public double ReflectionEnd;
        public bool HasDelay;

        public SelfGunLane(AudioSource source, GunLayerFx fx, SelfLaneKind kind, int index)
        {
            Source = source;
            Fx = fx;
            Kind = kind;
            Index = index;
        }
    }

    /// <summary>
    /// AUD-P0-FIX (A): kênh riêng cho súng của MÌNH. Lỗi chủ dự án nghe được (11/12 16:15): súng mình bắn từng viên lúc có tiếng
    /// lúc không, sấy thì mất tiếng nổ chỉ còn tiếng trầm. Voice súng mình khi đó đi chung bể 32 voice: SetActive(false/true) mỗi
    /// phát, AddComponent&lt;GunLayerFx&gt; lúc bắn, VoiceLimiter / VoiceBudget / ClipEnvelope-thu-hồi / LoudnessWindow cùng cướp.
    /// Kênh này gồm các AudioSource CỐ ĐỊNH tạo một lần lúc khởi tạo: luôn activeSelf = true, priority = 0, <see cref="GunLayerFx"/>
    /// gắn sẵn và bật sẵn, KHÔNG SetActive, không đi qua bất kỳ bộ giới hạn nào. Phát mới khi hết chỗ thì cắt voice cũ nhất của
    /// CHÍNH kênh này bằng mờ dần ≤ 5 ms ngay trên luồng âm thanh (GunLayerFx.BeginFadeOut), nên không "tách".
    /// Thuần quản lý nguồn; engine lo tính âm lượng / cao độ / mixer (AudioEngine.SelfGun.cs).
    /// </summary>
    public sealed class SelfGunChannel
    {
        public const int BodyLanes = 6;
        public const int TailLanes = 4;
        public const int ReflectionLanes = 4;
        public const int TotalLanes = BodyLanes + TailLanes + ReflectionLanes;
        /// <summary>Thời gian mờ dần khi cắt voice cũ nhất (giây): ≤ 5 ms.</summary>
        public const float CutFadeSeconds = 0.005f;
        /// <summary>Sau khi bắt đầu mờ dần, chỉ trả nguồn khi qua chừng này giây (≥ mờ dần + 1 khối DSP 512 mẫu ≈ 10,7 ms).</summary>
        public const double RetireSeconds = CutFadeSeconds + 0.02;

        // Cấu hình rỗng giao cho GunLayerFx khi trả nguồn: Unity có thể vẫn gọi bộ lọc với khối im khi nguồn đã Stop, nên dọn lớp
        // thump / cơ khí / dội của phát cũ để chúng không phát nốt một mình.
        private static readonly GunLayerSpec EmptySpec = NewEmpty();

        private static GunLayerSpec NewEmpty()
        {
            var s = new GunLayerSpec();
            s.Clear();
            return s;
        }

        private readonly SelfGunLane[] _lanes = new SelfGunLane[TotalLanes];
        private readonly GameObject _root;

        // Thống kê (cộng dồn).
        public readonly int[] Started = new int[3];
        /// <summary>Lần bắt đầu cắt mềm: voice cũ nhất mờ dần ≤ 5 ms trước khi bị lấy lại.</summary>
        public readonly int[] SoftCuts = new int[3];
        /// <summary>Lần phải lấy lại nguồn khi voice cũ chưa kịp mờ hết (có thể nghe "tách"); mục tiêu: 0 ở 10 phát/s.</summary>
        public readonly int[] HardCuts = new int[3];
        /// <summary>Lần phải bỏ phát mới vì mọi nguồn đều đang phát (không xảy ra: luôn lấy lại được nguồn).</summary>
        public int Dropped;
        /// <summary>Voice dừng sớm không do ta (Unity tắt: hết voice thật, SetActive từ ngoài...).</summary>
        public int EarlyStops;
        /// <summary>Lần thấy GameObject của nguồn không còn activeSelf (ai đó gọi SetActive(false)); mục tiêu: 0.</summary>
        public int InactiveSeen;
        /// <summary>Số nguồn bận lớn nhất mỗi loại.</summary>
        public readonly int[] MaxBusy = new int[3];

        public IReadOnlyList<SelfGunLane> Lanes => _lanes;
        public int Count => _lanes.Length;

        public SelfGunChannel(Transform parent)
        {
            _root = new GameObject("SelfGunChannel");
            _root.transform.SetParent(parent, false);
            int n = 0;
            for (int i = 0; i < BodyLanes; i++) _lanes[n++] = CreateLane(SelfLaneKind.Body, i);
            for (int i = 0; i < TailLanes; i++) _lanes[n++] = CreateLane(SelfLaneKind.Tail, i);
            for (int i = 0; i < ReflectionLanes; i++) _lanes[n++] = CreateLane(SelfLaneKind.Reflection, i);
        }

        private SelfGunLane CreateLane(SelfLaneKind kind, int index)
        {
            var go = new GameObject("SelfGun_" + kind + "_" + index);
            go.transform.SetParent(_root.transform, false);
            AudioSource src = go.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.loop = false;
            src.spatialBlend = 0f;
            src.dopplerLevel = 0f;
            src.priority = 0;
            src.volume = 1f;
            src.bypassEffects = false;
            GunLayerFx fx = go.AddComponent<GunLayerFx>();
            fx.enabled = true;
            return new SelfGunLane(src, fx, kind, index);
        }

        public static int LaneCount(SelfLaneKind kind)
        {
            switch (kind)
            {
                case SelfLaneKind.Body: return BodyLanes;
                case SelfLaneKind.Tail: return TailLanes;
                default: return ReflectionLanes;
            }
        }

        private static int FirstIndex(SelfLaneKind kind)
        {
            switch (kind)
            {
                case SelfLaneKind.Body: return 0;
                case SelfLaneKind.Tail: return BodyLanes;
                default: return BodyLanes + TailLanes;
            }
        }

        /// <summary>Số nguồn đang giữ tiếng (kể cả đang mờ) của loại `kind`.</summary>
        public int BusyCount(SelfLaneKind kind, bool includeCutting = true)
        {
            int first = FirstIndex(kind), n = LaneCount(kind), c = 0;
            for (int i = 0; i < n; i++)
            {
                SelfGunLane l = _lanes[first + i];
                if (l.Busy && (includeCutting || !l.Cutting)) c++;
            }
            return c;
        }

        /// <summary>
        /// Phát một tiếng trên kênh `kind`. Luôn thành công: hết nguồn rảnh thì lấy nguồn đang mờ dần (cắt trước ≥ 1 khung), rồi mới đến
        /// voice cũ nhất (cắt cứng, ghi HardCuts). Sau khi phát, nếu mọi nguồn của loại này đều bận thì voice cũ nhất bắt đầu mờ dần
        /// 5 ms ngay (để phát kế tiếp luôn có nguồn đã im).
        /// </summary>
        public SelfGunLane Start(SelfLaneKind kind, AudioClip clip, float volume, float suppressGain, float pitch, float pan, float delay,
            GunLayerSpec spec, AudioMixerGroup group, double now, long serial, int chain, Action<SelfGunLane> onRetire)
        {
            int k = (int)kind;
            SelfGunLane lane = Acquire(kind, now, onRetire);
            if (lane == null)
            {
                Dropped++;
                return null;
            }

            AudioSource s = lane.Source;
            s.clip = clip;
            s.volume = Mathf.Clamp01(volume * suppressGain);
            s.pitch = pitch;
            s.panStereo = pan;
            s.spread = spec != null ? spec.Spread : 0f;
            if (group != null) s.outputAudioMixerGroup = group;
            if (!s.gameObject.activeSelf) InactiveSeen++; // không tự bật lại: để lỗi lộ ra trong số đo

            lane.Busy = true;
            lane.Cutting = false;
            lane.Serial = serial;
            lane.Chain = chain;
            lane.Start = now + Math.Max(0f, delay);
            lane.End = lane.Start + clip.length / Math.Max(0.1, Math.Abs(pitch));
            lane.TargetGain = volume;
            lane.HostGain = spec != null ? Mathf.Max(0f, spec.HostGain) : 1f;
            lane.HasDelay = delay > 0f;
            lane.ReflectionSlot = -1;
            lane.ReflectionEnd = 0;

            if (spec != null) lane.Fx.Configure(spec);
            if (delay > 0f) s.PlayDelayed(delay);
            else s.Play();
            Started[k]++;

            // Mọi nguồn của loại này đều đang giữ tiếng: voice cũ nhất (không phải voice vừa phát) mờ dần ≤ 5 ms ngay bây giờ.
            int busy = BusyCount(kind, includeCutting: false);
            if (busy > MaxBusy[k]) MaxBusy[k] = busy;
            if (busy >= LaneCount(kind)) CutOldest(kind, lane, now);
            return lane;
        }

        private SelfGunLane Acquire(SelfLaneKind kind, double now, Action<SelfGunLane> onRetire)
        {
            int first = FirstIndex(kind), n = LaneCount(kind), k = (int)kind;
            for (int i = 0; i < n; i++)
            {
                SelfGunLane l = _lanes[first + i];
                if (!l.Busy) return l;
            }

            // Hết nguồn rảnh: lấy nguồn đã bắt đầu mờ dần sớm nhất.
            SelfGunLane retiring = null;
            for (int i = 0; i < n; i++)
            {
                SelfGunLane l = _lanes[first + i];
                if (l.Cutting && (retiring == null || l.CutAt < retiring.CutAt)) retiring = l;
            }
            if (retiring != null)
            {
                if (now - retiring.CutAt < CutFadeSeconds) HardCuts[k]++; // cùng khung: mờ dần chưa kịp chạy
                Release(retiring, onRetire);
                return retiring;
            }

            // Không có gì đang mờ: lấy voice cũ nhất, cắt cứng.
            SelfGunLane oldest = null;
            for (int i = 0; i < n; i++)
            {
                SelfGunLane l = _lanes[first + i];
                if (oldest == null || l.Serial < oldest.Serial) oldest = l;
            }
            if (oldest == null) return null;
            HardCuts[k]++;
            Release(oldest, onRetire);
            return oldest;
        }

        private void CutOldest(SelfLaneKind kind, SelfGunLane except, double now)
        {
            int first = FirstIndex(kind), n = LaneCount(kind);
            SelfGunLane oldest = null;
            for (int i = 0; i < n; i++)
            {
                SelfGunLane l = _lanes[first + i];
                if (l == except || !l.Busy || l.Cutting) continue;
                if (oldest == null || l.Serial < oldest.Serial) oldest = l;
            }
            if (oldest != null) BeginCut(oldest, now);
        }

        private void BeginCut(SelfGunLane lane, double now)
        {
            lane.Cutting = true;
            lane.CutAt = now;
            lane.Fx.BeginFadeOut(CutFadeSeconds);
            SoftCuts[(int)lane.Kind]++;
        }

        /// <summary>Tắt mờ dần mọi voice đang giữ tiếng có khoá chuỗi `chain` (đổi môi trường đuôi vang).</summary>
        public void FadeChain(int chain, double now)
        {
            for (int i = 0; i < _lanes.Length; i++)
            {
                SelfGunLane l = _lanes[i];
                if (l.Busy && !l.Cutting && l.Chain == chain) BeginCut(l, now);
            }
        }

        /// <summary>Mỗi khung: trả nguồn đã mờ xong / đã hết mẫu, đặt lại âm lượng theo hệ số áp chế, đếm voice dừng sớm.</summary>
        public void Tick(double now, float suppressGain, bool suppressChanged, Action<SelfGunLane> onRetire)
        {
            bool playing = Application.isPlaying;
            for (int i = 0; i < _lanes.Length; i++)
            {
                SelfGunLane l = _lanes[i];
                if (!l.Busy) continue;
                if (l.Cutting)
                {
                    if (now >= l.CutAt + RetireSeconds) Release(l, onRetire);
                    continue;
                }
                if (!l.Source.gameObject.activeSelf) InactiveSeen++;
                bool endedByTime = now >= l.End;
                bool endedByPlayback = playing && !l.HasDelay && !l.Source.isPlaying && now > l.Start + 0.05;
                if (endedByTime || endedByPlayback)
                {
                    // Dừng trước hạn không do ta (mẫu còn > 0,1 s): Unity đã tắt voice.
                    if (!endedByTime && now < l.End - 0.1) EarlyStops++;
                    Release(l, onRetire);
                    continue;
                }
                if (suppressChanged) l.Source.volume = Mathf.Clamp01(l.TargetGain * suppressGain);
            }
        }

        /// <summary>Trả nguồn: dừng, bỏ clip, báo engine trả chỗ giữ phản xạ. KHÔNG SetActive.</summary>
        private static void Release(SelfGunLane lane, Action<SelfGunLane> onRetire)
        {
            if (!lane.Busy && lane.Source.clip == null) return;
            onRetire?.Invoke(lane);
            lane.Source.Stop();
            lane.Fx.Configure(EmptySpec);
            lane.Source.clip = null;
            lane.Busy = false;
            lane.Cutting = false;
            lane.ReflectionSlot = -1;
            lane.Chain = 0;
        }

        /// <summary>Dừng mọi voice ngay (đổi cảnh, tắt âm).</summary>
        public void StopAll(Action<SelfGunLane> onRetire)
        {
            for (int i = 0; i < _lanes.Length; i++) Release(_lanes[i], onRetire);
        }

        public void Destroy()
        {
            if (_root == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(_root);
            else UnityEngine.Object.DestroyImmediate(_root);
        }

        public void ResetStats()
        {
            Array.Clear(Started, 0, 3);
            Array.Clear(SoftCuts, 0, 3);
            Array.Clear(HardCuts, 0, 3);
            Array.Clear(MaxBusy, 0, 3);
            Dropped = EarlyStops = InactiveSeen = 0;
        }

        /// <summary>Một dòng cho log / snippet.</summary>
        public string StatsLine()
        {
            return $"selfGun thân {BusyCount(SelfLaneKind.Body)}/{BodyLanes} đuôi {BusyCount(SelfLaneKind.Tail)}/{TailLanes} dội {BusyCount(SelfLaneKind.Reflection)}/{ReflectionLanes} " +
                   $"phát {Started[0]}/{Started[1]}/{Started[2]} cắt mềm {SoftCuts[0]}/{SoftCuts[1]}/{SoftCuts[2]} cắt cứng {HardCuts[0]}/{HardCuts[1]}/{HardCuts[2]} " +
                   $"bỏ {Dropped} dừng sớm {EarlyStops} tắtGO {InactiveSeen}";
        }
    }
}
