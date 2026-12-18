using System;
using System.Collections.Generic;
using UnityEngine;

namespace TenTides.UI
{
    /// <summary>
    /// Loại âm thanh có phụ đề / chỉ báo hướng (U4-ACCESS). <see cref="Gunshot"/> là "tiếng súng chưa phân gần xa":
    /// <see cref="SoundCaptions"/> đổi thành <see cref="GunshotNear"/> (dưới 60 m) hoặc <see cref="GunshotFar"/>.
    /// </summary>
    public enum SoundCaptionKind
    {
        Gunshot = 0,
        GunshotNear,
        GunshotFar,
        GunshotSuppressed,
        Explosion,
        Flashbang,
        MortarWhistle,
        BulletWhiz,
        Vehicle,
        Helicopter,
        Footsteps
    }

    /// <summary>Một dòng phụ đề đang hiện.</summary>
    public sealed class CaptionLine
    {
        public SoundCaptionKind Kind;
        /// <summary>Số lần đã gộp (1 = một lần; hiện "×N" khi từ 2).</summary>
        public int Count = 1;
        /// <summary>Vị trí nguồn lần báo gần nhất (toạ độ thế giới Unity).</summary>
        public Vector3 WorldPos;
        /// <summary>Khoảng cách tới người nghe lúc báo gần nhất (m).</summary>
        public float Distance;
        public double FirstTime;
        public double LastTime;
        public double ExpireAt;
    }

    /// <summary>Hướng tương đối với camera: tám cung 45°, 0 = phía trước, tăng theo chiều kim đồng hồ.</summary>
    public static class SoundDirection
    {
        public const int SectorCount = 8;

        /// <summary>Góc của nguồn so với hướng nhìn, độ trong [-180, 180): 0 trước mặt, +90 bên phải, ±180 sau lưng.</summary>
        public static float RelativeDegrees(float dx, float dz, float listenerYawDeg)
        {
            float world = Mathf.Atan2(dx, dz) * Mathf.Rad2Deg; // 0 = +Z, tăng về phía +X (cùng quy ước Transform.eulerAngles.y)
            return Mathf.DeltaAngle(listenerYawDeg, world);
        }

        /// <summary>Cung 0–7: 0 trước, 1 trước-phải, 2 phải, 3 sau-phải, 4 sau, 5 sau-trái, 6 trái, 7 trước-trái.</summary>
        public static int Sector(float dx, float dz, float listenerYawDeg)
        {
            float rel = RelativeDegrees(dx, dz, listenerYawDeg);
            int s = Mathf.RoundToInt(rel / 45f);
            return ((s % SectorCount) + SectorCount) % SectorCount;
        }

        /// <summary>Góc giữa cung (độ, 0 = lên, theo chiều kim đồng hồ) để vẽ mũi tên.</summary>
        public static float SectorCenterDegrees(int sector) => (((sector % SectorCount) + SectorCount) % SectorCount) * 45f;

        /// <summary>Độ đậm theo khoảng cách: gần (≤ 8 m) = 1, xa (≥ 150 m) = 0,25, nội suy tuyến tính.</summary>
        public static float DistanceStrength(float meters)
        {
            const float near = 8f, far = 150f;
            float t = Mathf.Clamp01((meters - near) / (far - near));
            return Mathf.Lerp(1f, 0.25f, t);
        }
    }

    /// <summary>
    /// Hàng đợi phụ đề âm thanh (logic thuần, không đọc đồng hồ: mọi hàm nhận <c>now</c> theo giây).
    /// Tối đa <see cref="MaxLines"/> dòng; cùng loại báo lại trong <see cref="MergeWindow"/> giây thì gộp thành "×N";
    /// mỗi dòng sống <see cref="LineLife"/> giây kể từ lần báo cuối; hàng đầy thì dòng ưu tiên thấp nhất (cũ nhất) bị thay,
    /// nếu dòng mới còn thấp hơn mọi dòng đang có thì bỏ dòng mới. Ưu tiên: nổ &gt; súng gần &gt; bước chân.
    /// </summary>
    public sealed class SoundCaptions
    {
        public const int MaxLines = 4;
        public const double MergeWindow = 1.5;
        public const double LineLife = 2.5;
        /// <summary>Tiếng súng gần hơn mức này (m) tính là "súng gần".</summary>
        public const float NearMeters = 60f;

        private readonly List<CaptionLine> _lines = new List<CaptionLine>(MaxLines);

        /// <summary>Tắt thì <see cref="Report"/> không thêm dòng (và xoá dòng đang có).</summary>
        public bool Enabled
        {
            get => _enabled;
            set
            {
                if (_enabled == value) return;
                _enabled = value;
                if (!value) Clear();
            }
        }

        private bool _enabled = true;

        /// <summary>Tăng mỗi khi danh sách dòng đổi (thêm, gộp, hết hạn); view so để biết có cần dựng lại.</summary>
        public int Version { get; private set; }

        public IReadOnlyList<CaptionLine> Lines => _lines;

        /// <summary>Thứ tự ưu tiên (số lớn quan trọng hơn).</summary>
        public static int Priority(SoundCaptionKind kind)
        {
            switch (kind)
            {
                case SoundCaptionKind.Explosion: return 100;
                case SoundCaptionKind.MortarWhistle: return 95;
                case SoundCaptionKind.Flashbang: return 90;
                case SoundCaptionKind.GunshotNear:
                case SoundCaptionKind.Gunshot: return 80;
                case SoundCaptionKind.BulletWhiz: return 75;
                case SoundCaptionKind.Helicopter: return 60;
                case SoundCaptionKind.Vehicle: return 55;
                case SoundCaptionKind.GunshotSuppressed: return 50;
                case SoundCaptionKind.GunshotFar: return 40;
                case SoundCaptionKind.Footsteps: return 10;
                default: return 0;
            }
        }

        /// <summary>Đổi <see cref="SoundCaptionKind.Gunshot"/> thành gần / xa theo khoảng cách; các loại khác giữ nguyên.</summary>
        public static SoundCaptionKind Resolve(SoundCaptionKind kind, float distance)
        {
            if (kind != SoundCaptionKind.Gunshot) return kind;
            return distance < NearMeters ? SoundCaptionKind.GunshotNear : SoundCaptionKind.GunshotFar;
        }

        /// <summary>
        /// Âm liên tục (bước chân, máy xe, cánh quạt): giữ dòng cùng loại còn sống và cập nhật nguồn, KHÔNG tăng "×N";
        /// chưa có dòng thì thêm như <see cref="Report"/>. Người gọi chọn nguồn gần nhất mỗi lượt quét.
        /// </summary>
        public bool Sustain(SoundCaptionKind kind, Vector3 worldPos, float distance, double now)
        {
            if (!_enabled) return false;
            kind = Resolve(kind, distance);
            for (int i = 0; i < _lines.Count; i++)
            {
                CaptionLine l = _lines[i];
                if (l.Kind != kind || now >= l.ExpireAt) continue;
                l.WorldPos = worldPos;
                l.Distance = distance;
                l.LastTime = now;
                l.ExpireAt = now + LineLife;
                Version++;
                return true;
            }

            return Report(kind, worldPos, distance, now);
        }

        /// <summary>
        /// Báo một âm thanh. Trả true nếu có dòng được thêm hoặc gộp. <paramref name="distance"/> là khoảng cách tới người nghe (m).
        /// </summary>
        public bool Report(SoundCaptionKind kind, Vector3 worldPos, float distance, double now)
        {
            if (!_enabled) return false;
            kind = Resolve(kind, distance);

            for (int i = 0; i < _lines.Count; i++)
            {
                CaptionLine l = _lines[i];
                if (l.Kind != kind || now - l.LastTime > MergeWindow || now >= l.ExpireAt) continue;
                l.Count++;
                l.WorldPos = worldPos;
                l.Distance = distance;
                l.LastTime = now;
                l.ExpireAt = now + LineLife;
                Version++;
                return true;
            }

            if (_lines.Count >= MaxLines)
            {
                int victim = LowestPriorityOldest();
                if (Priority(_lines[victim].Kind) > Priority(kind)) return false;
                _lines.RemoveAt(victim);
            }

            _lines.Add(new CaptionLine
            {
                Kind = kind,
                Count = 1,
                WorldPos = worldPos,
                Distance = distance,
                FirstTime = now,
                LastTime = now,
                ExpireAt = now + LineLife
            });
            Version++;
            return true;
        }

        /// <summary>Bỏ dòng hết hạn; gọi mỗi khung.</summary>
        public void Update(double now)
        {
            for (int i = _lines.Count - 1; i >= 0; i--)
            {
                if (now < _lines[i].ExpireAt) continue;
                _lines.RemoveAt(i);
                Version++;
            }
        }

        public void Clear()
        {
            if (_lines.Count == 0) return;
            _lines.Clear();
            Version++;
        }

        private int LowestPriorityOldest()
        {
            int best = 0;
            for (int i = 1; i < _lines.Count; i++)
            {
                int pi = Priority(_lines[i].Kind), pb = Priority(_lines[best].Kind);
                if (pi < pb || (pi == pb && _lines[i].LastTime < _lines[best].LastTime)) best = i;
            }

            return best;
        }
    }

    /// <summary>
    /// Chỉ báo hướng âm thanh: mỗi âm thanh để lại một "vệt" sống <see cref="PingLife"/> giây ở cung tương ứng; độ đậm của cung
    /// là vệt mạnh nhất (khoảng cách gần = đậm, mờ dần theo tuổi). Logic thuần như <see cref="SoundCaptions"/>.
    /// </summary>
    public sealed class SoundDirectionIndicator
    {
        public const double PingLife = 1.4;
        public const int MaxPings = 16;

        private struct Ping
        {
            public Vector3 Pos;
            public float Strength;
            public double Born;
        }

        private readonly List<Ping> _pings = new List<Ping>(MaxPings);

        public bool Enabled
        {
            get => _enabled;
            set
            {
                if (_enabled == value) return;
                _enabled = value;
                if (!value) _pings.Clear();
            }
        }

        private bool _enabled = true;

        public int ActivePings => _pings.Count;

        public void Report(Vector3 worldPos, float distance, double now)
        {
            if (!_enabled) return;
            if (_pings.Count >= MaxPings) _pings.RemoveAt(0);
            _pings.Add(new Ping { Pos = worldPos, Strength = SoundDirection.DistanceStrength(distance), Born = now });
        }

        /// <summary>Tính độ đậm tám cung (0–1) tại <paramref name="now"/>, bỏ vệt hết hạn. Trả true nếu còn cung nào sáng.</summary>
        public bool Sample(double now, Vector3 listenerPos, float listenerYawDeg, float[] sectors)
        {
            for (int s = 0; s < SoundDirection.SectorCount; s++) sectors[s] = 0f;
            bool any = false;
            for (int i = _pings.Count - 1; i >= 0; i--)
            {
                Ping p = _pings[i];
                double age = now - p.Born;
                if (age >= PingLife)
                {
                    _pings.RemoveAt(i);
                    continue;
                }

                int sec = SoundDirection.Sector(p.Pos.x - listenerPos.x, p.Pos.z - listenerPos.z, listenerYawDeg);
                float v = p.Strength * (1f - (float)(age / PingLife));
                if (v > sectors[sec]) sectors[sec] = v;
                any = true;
            }

            return any;
        }

        public void Clear() => _pings.Clear();
    }

    /// <summary>
    /// Cổng công khai cho hệ khác báo âm thanh: <c>SoundCaptionBus.Report(kind, worldPos)</c>. Giữ một <see cref="SoundCaptions"/> và một
    /// <see cref="SoundDirectionIndicator"/> dùng chung, cùng vị trí / hướng người nghe do HudView cập nhật mỗi khung.
    /// Cả hai mặc định tắt; cầu nối cài đặt bật theo GameSettings.
    /// </summary>
    public static class SoundCaptionBus
    {
        public static readonly SoundCaptions Captions = new SoundCaptions { Enabled = false };
        public static readonly SoundDirectionIndicator Direction = new SoundDirectionIndicator { Enabled = false };

        private static Vector3 _listenerPos;
        private static float _listenerYaw;

        /// <summary>Đồng hồ giây; mặc định thời gian thực không bị Time.timeScale chi phối. Test đặt hàm riêng.</summary>
        public static Func<double> Clock = DefaultClock;

        private static double DefaultClock() => Time.realtimeSinceStartupAsDouble;

        public static bool CaptionsEnabled
        {
            get => Captions.Enabled;
            set => Captions.Enabled = value;
        }

        public static bool DirectionEnabled
        {
            get => Direction.Enabled;
            set => Direction.Enabled = value;
        }

        /// <summary>Có ít nhất một trong hai tính năng đang bật (dùng để HudView thoát sớm khi rảnh).</summary>
        public static bool AnyEnabled => Captions.Enabled || Direction.Enabled;

        public static Vector3 ListenerPosition => _listenerPos;
        public static float ListenerYawDegrees => _listenerYaw;

        /// <summary>Đặt vị trí và hướng nhìn (độ, quy ước Transform.eulerAngles.y) của người nghe.</summary>
        public static void SetListener(Vector3 position, float yawDegrees)
        {
            _listenerPos = position;
            _listenerYaw = yawDegrees;
        }

        /// <summary>Báo âm thanh tại <paramref name="worldPos"/> (toạ độ Unity). Không làm gì khi cả hai tính năng tắt.</summary>
        public static void Report(SoundCaptionKind kind, Vector3 worldPos) => Report(kind, worldPos, Clock());

        public static void Report(SoundCaptionKind kind, Vector3 worldPos, double now)
        {
            if (!AnyEnabled) return;
            float dist = Vector3.Distance(worldPos, _listenerPos);
            Captions.Report(kind, worldPos, dist, now);
            Direction.Report(worldPos, dist, now);
        }

        /// <summary>Âm liên tục: phụ đề giữ một dòng không đếm (xem <see cref="SoundCaptions.Sustain"/>); chỉ hướng báo như thường.</summary>
        public static void Sustain(SoundCaptionKind kind, Vector3 worldPos, bool caption) => Sustain(kind, worldPos, caption, Clock());

        public static void Sustain(SoundCaptionKind kind, Vector3 worldPos, bool caption, double now)
        {
            if (!AnyEnabled) return;
            float dist = Vector3.Distance(worldPos, _listenerPos);
            if (caption) Captions.Sustain(kind, worldPos, dist, now);
            Direction.Report(worldPos, dist, now);
        }

        /// <summary>Xoá hết (đổi phòng, test).</summary>
        public static void Reset()
        {
            Captions.Clear();
            Direction.Clear();
            Clock = DefaultClock;
            _listenerPos = Vector3.zero;
            _listenerYaw = 0f;
        }
    }
}
