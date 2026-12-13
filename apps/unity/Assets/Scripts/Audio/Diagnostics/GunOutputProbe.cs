// AUD-P0-FIX: probe đo ĐẦU RA THẬT của súng mình (bug chỉ nghe thấy khi chơi: bắn đơn lúc có lúc không, sấy mất tiếng nổ).
// MonoBehaviour, 0 cấp phát mỗi khung: mỗi khung đọc AudioSource.GetOutputData của nguồn THÂN súng mình vừa phát (sau GunLayerFx, trước mixer)
// và AudioListener.GetOutputData (sau mixer Master + compressor), ghi đỉnh dBFS trong cửa sổ sau mỗi phát (WindowSeconds, mặc định 80 ms vì
// một khối DSP là 10,7 ms và GetOutputData chỉ nhìn lại 1024 mẫu ≈ 21 ms). Snippet live_gun_*.cs gắn probe rồi đọc Report().
// Chế độ: Scripted (bật cò giả PlayerMotor._scriptedFire: đi đúng đường WeaponController → AudioEngine) hoặc Direct (gọi thẳng
// AudioEngine.PlayGunshotLayered, dùng khi chưa có người chơi).
using System;
using System.Reflection;
using System.Text;
using UnityEngine;

namespace TenTides.Audio
{
    /// <summary>Kết quả một phát đã đo.</summary>
    public struct GunShotProbe
    {
        public int Serial;
        public float Time;
        public int Lane;
        /// <summary>Đỉnh tuyến tính trên nguồn thân súng trong cửa sổ.</summary>
        public float LanePeak;
        /// <summary>Đỉnh tuyến tính trên AudioListener trong cửa sổ (gồm cả tiếng khác).</summary>
        public float ListenerPeak;
        public int BlocksBefore;
        public int BlocksSeen;
        public bool Closed;
        public bool WentVirtual;
        public bool StoppedEarly;
        public bool WasCut;
        public bool InactiveGo;
    }

    public sealed class GunOutputProbe : MonoBehaviour
    {
        public enum Mode { Idle = 0, Scripted = 1, Direct = 2 }

        public const float WindowSeconds = 0.08f;
        public const float ThresholdDb = -18f;
        public const int MaxShots = 128;
        private const int Samples = 1024;

        /// <summary>Số phát cần đo trước khi dừng (single: 10, auto: 30).</summary>
        public int TargetShots = 10;
        /// <summary>Giây giữa hai phát đơn (single); 0 = giữ cò liên tục (auto).</summary>
        public float SingleInterval = 0.5f;
        public Mode FireMode = Mode.Scripted;
        public string DirectWeapon = "akm";
        public bool Finished { get; private set; }

        private readonly GunShotProbe[] _shots = new GunShotProbe[MaxShots];
        private int _count;
        private readonly float[] _buf = new float[Samples];
        private int _lastSerial;
        private float _nextFire;
        private bool _firing;
        private int _frames;
        private float _startTime;
        private float _dtMax;
        private AudioEngine _engine;
        private object _motor;
        private FieldInfo _fireField;
        private static readonly object True = true;
        private static readonly object False = false;
        private int _otherVoices, _stolenAudibleNow;
        private readonly int[] _cat = new int[Mix.VoiceBudget.CategoryCount];
        private float _listenerPeakAll;

        /// <summary>Bắt đầu một lượt đo.</summary>
        public void Begin(Mode mode, int shots, float singleInterval)
        {
            FireMode = mode;
            TargetShots = Mathf.Clamp(shots, 1, MaxShots);
            SingleInterval = singleInterval;
            Array.Clear(_shots, 0, _shots.Length);
            _count = 0;
            Finished = false;
            _frames = 0;
            _dtMax = 0f;
            _startTime = Time.realtimeSinceStartup;
            _nextFire = _startTime + 0.3f;
            _firing = false;
            _listenerPeakAll = 0f;
            _engine = AudioEngine.Instance;
            if (_engine != null)
            {
                _lastSerial = _engine.LocalShotSerial;
                _engine.ResetVoiceStats();
                if (_engine.SelfGun != null) _engine.SelfGun.ResetStats();
                AudioEngine.StatsEnabled = true;
            }
            _motor = FindMotor();
            enabled = true;
        }

        private object FindMotor()
        {
            Type t = Type.GetType("TenTides.Player.PlayerMotor, TenTides.Player");
            if (t == null) return null;
            _fireField = t.GetField("_scriptedFire", BindingFlags.Instance | BindingFlags.NonPublic);
            return FindFirstObjectByType(t);
        }

        private void SetFire(bool on)
        {
            if (_motor == null || _fireField == null) return;
            _fireField.SetValue(_motor, on ? True : False);
            _firing = on;
        }

        private void OnDisable()
        {
            SetFire(false);
        }

        private void Update()
        {
            if (Finished || _engine == null) return;
            float now = Time.realtimeSinceStartup;
            float dt = Time.unscaledDeltaTime;
            if (dt > _dtMax) _dtMax = dt;
            _frames++;

            // 1. Bắn.
            if (_count < TargetShots)
            {
                if (FireMode == Mode.Direct)
                {
                    float interval = SingleInterval > 0f ? SingleInterval : 0.1f;
                    if (now >= _nextFire)
                    {
                        _nextFire = now + interval;
                        _engine.PlayGunshotLayered(DirectWeapon, null, true, false, "ar", double.NaN);
                    }
                }
                else if (FireMode == Mode.Scripted)
                {
                    if (SingleInterval > 0f)
                    {
                        // Phát đơn: cò bật đúng một khung rồi tắt.
                        if (_firing) SetFire(false);
                        else if (now >= _nextFire)
                        {
                            _nextFire = now + SingleInterval;
                            SetFire(true);
                        }
                    }
                    else if (!_firing)
                    {
                        SetFire(true); // sấy: giữ cò tới khi đủ số phát
                    }
                }
            }
            else if (_firing)
            {
                SetFire(false);
            }

            // 2. Phát mới của mình (đếm theo serial của engine): mở cửa sổ đo.
            int serial = _engine.LocalShotSerial;
            if (serial != _lastSerial)
            {
                int newShots = serial - _lastSerial;
                _lastSerial = serial;
                for (int k = 0; k < newShots && _count < TargetShots; k++)
                {
                    SelfGunLane lane = _engine.LastSelfBodyLane;
                    ref GunShotProbe s = ref _shots[_count++];
                    s.Serial = serial - newShots + k + 1;
                    s.Time = now;
                    s.Lane = lane != null ? lane.Index : -1;
                    s.BlocksBefore = lane != null ? lane.Fx.OnsetCount : 0;
                    s.BlocksSeen = s.BlocksBefore;
                }
            }

            // 3. Đo các cửa sổ còn mở.
            AudioListener.GetOutputData(_buf, 0);
            float listenerPeak = Peak(_buf);
            if (listenerPeak > _listenerPeakAll) _listenerPeakAll = listenerPeak;
            SelfGunChannel chan = _engine.SelfGun;
            for (int i = 0; i < _count; i++)
            {
                ref GunShotProbe s = ref _shots[i];
                if (s.Closed) continue;
                float age = now - s.Time;
                if (s.Lane >= 0 && chan != null && s.Lane < chan.Count)
                {
                    SelfGunLane lane = chan.Lanes[s.Lane];
                    if (lane.Busy && lane.Serial != 0)
                    {
                        lane.Source.GetOutputData(_buf, 0);
                        float p = Peak(_buf);
                        if (p > s.LanePeak) s.LanePeak = p;
                        s.BlocksSeen = lane.Fx.OnsetCount;
                        if (age > 0.03f && !lane.Source.isPlaying) s.StoppedEarly = true;
                        if (lane.Source.isVirtual) s.WentVirtual = true;
                        if (age < 0.03f && lane.Cutting) s.WasCut = true;
                        if (!lane.Source.gameObject.activeSelf) s.InactiveGo = true;
                    }
                    else if (age < 0.03f)
                    {
                        s.StoppedEarly = true; // nguồn đã trả trong 30 ms đầu
                    }
                }
                if (listenerPeak > s.ListenerPeak) s.ListenerPeak = listenerPeak;
                if (age >= WindowSeconds) s.Closed = true;
            }

            // 4. Xong khi đủ phát và cửa sổ cuối đã đóng.
            if (_count >= TargetShots && _shots[TargetShots - 1].Closed)
            {
                Finished = true;
                SetFire(false);
                Array.Clear(_cat, 0, _cat.Length);
                _engine.CountVoicesByCategory(_cat);
                _otherVoices = _cat[(int)Mix.VoiceCategory.Other];
                _stolenAudibleNow = _engine.VoiceStats.StolenAudible;
            }
        }

        private static float Peak(float[] b)
        {
            float m = 0f;
            for (int i = 0; i < b.Length; i++)
            {
                float a = b[i] < 0f ? -b[i] : b[i];
                if (a > m) m = a;
            }
            return m;
        }

        public static float ToDb(float lin) => lin <= 1e-6f ? -120f : 20f * Mathf.Log10(lin);

        /// <summary>Số phát đã mở cửa sổ.</summary>
        public int ShotCount => _count;

        public GunShotProbe GetShot(int i) => _shots[i];

        /// <summary>Số phát có đỉnh nguồn thân ≥ ngưỡng dBFS.</summary>
        public int CountLoud(float thresholdDb)
        {
            int n = 0;
            for (int i = 0; i < _count; i++) if (ToDb(_shots[i].LanePeak) >= thresholdDb) n++;
            return n;
        }

        /// <summary>Tóm tắt cho log / snippet (cấp phát chuỗi: chỉ gọi khi đọc kết quả).</summary>
        public string Report()
        {
            var sb = new StringBuilder(512);
            int loud = 0, loudL = 0, early = 0, virt = 0, cut = 0, inact = 0, noBlocks = 0;
            float mn = 1f, mx = 0f, lmn = 1f, lmx = 0f;
            for (int i = 0; i < _count; i++)
            {
                GunShotProbe s = _shots[i];
                if (ToDb(s.LanePeak) >= ThresholdDb) loud++;
                if (ToDb(s.ListenerPeak) >= ThresholdDb) loudL++;
                if (s.LanePeak < mn) mn = s.LanePeak;
                if (s.LanePeak > mx) mx = s.LanePeak;
                if (s.ListenerPeak < lmn) lmn = s.ListenerPeak;
                if (s.ListenerPeak > lmx) lmx = s.ListenerPeak;
                if (s.StoppedEarly) early++;
                if (s.WentVirtual) virt++;
                if (s.WasCut) cut++;
                if (s.InactiveGo) inact++;
                if (s.BlocksSeen <= s.BlocksBefore) noBlocks++;
            }
            sb.Append("mode=").Append(FireMode).Append(" done=").Append(Finished);
            sb.Append(" shots=").Append(_count).Append('/').Append(TargetShots);
            sb.Append(" laneLoud(>=").Append(ThresholdDb).Append("dBFS)=").Append(loud).Append('/').Append(_count);
            sb.Append(" lanePeakDb min/max=").Append(ToDb(mn).ToString("F1")).Append('/').Append(ToDb(mx).ToString("F1"));
            sb.Append(" listenerLoud=").Append(loudL).Append('/').Append(_count);
            sb.Append(" listenerPeakDb min/max=").Append(ToDb(lmn).ToString("F1")).Append('/').Append(ToDb(lmx).ToString("F1"));
            sb.Append(" | stoppedEarly=").Append(early).Append(" virtual=").Append(virt).Append(" cutIn30ms=").Append(cut);
            sb.Append(" inactiveGO=").Append(inact).Append(" noOnset=").Append(noBlocks);
            SelfGunChannel g = _engine != null ? _engine.SelfGun : null;
            if (g != null)
            {
                sb.Append(" | hardCuts=").Append(g.HardCuts[0] + g.HardCuts[1] + g.HardCuts[2]);
                sb.Append(" softCuts=").Append(g.SoftCuts[0] + g.SoftCuts[1] + g.SoftCuts[2]);
                sb.Append(" laneEarlyStop=").Append(g.EarlyStops).Append(" laneInactive=").Append(g.InactiveSeen);
                sb.Append(" dropped=").Append(g.Dropped);
            }
            sb.Append(" | otherVoices=").Append(_otherVoices).Append(" stolenAudible=").Append(_stolenAudibleNow);
            sb.Append(" fps~").Append(_frames > 0 ? (_frames / Mathf.Max(0.001f, Time.realtimeSinceStartup - _startTime)).ToString("F0") : "?");
            sb.Append(" dtMax=").Append((_dtMax * 1000f).ToString("F0")).Append("ms");
            sb.Append(" listenerPeakAllDb=").Append(ToDb(_listenerPeakAll).ToString("F1"));
            if (_motor == null && FireMode == Mode.Scripted) sb.Append(" [KHÔNG TÌM THẤY PlayerMotor: chưa vào trận?]");
            sb.Append('\n');
            for (int i = 0; i < _count; i++)
            {
                GunShotProbe s = _shots[i];
                sb.Append("  #").Append(i + 1).Append(" lane").Append(s.Lane).Append(" lanePk=").Append(ToDb(s.LanePeak).ToString("F1"))
                  .Append(" listenerPk=").Append(ToDb(s.ListenerPeak).ToString("F1"))
                  .Append(" onset+").Append(s.BlocksSeen - s.BlocksBefore)
                  .Append(s.StoppedEarly ? " STOP-SỚM" : "").Append(s.WentVirtual ? " ẢO" : "").Append(s.WasCut ? " BỊ-CẮT" : "").Append(s.InactiveGo ? " GO-TẮT" : "")
                  .Append('\n');
            }
            return sb.ToString();
        }
    }
}
