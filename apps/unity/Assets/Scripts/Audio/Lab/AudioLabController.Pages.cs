using TenTides.Audio.Ambience;
using TenTides.Audio.Detail;
using TenTides.Audio.Footsteps;
using UnityEngine;

namespace TenTides.Audio.Lab
{
    /// <summary>
    /// Các trang con của AudioLab (xem <see cref="AudioLabPages"/>): phát nhóm âm wave B chưa có phím. PageDown/PageUp đổi trang;
    /// trên trang con: phím số (giữ Shift: mục 11–20) chọn mục và phát, V và R đổi trục phụ, Space phát lại. Khoảng cách, hướng,
    /// môi trường, ADS, quét (F1–F4, ↑↓←→, Tab, B, L, K) dùng chung với bảng gốc. Móc trong AudioLabController.cs:
    /// <c>HandlePageKey</c>, <c>PlayExtra</c>, <c>AmbienceStep</c>, <c>StopAmbience</c>, <c>DrawExtraPanel</c>.
    /// </summary>
    public sealed partial class AudioLabController
    {
        private const int LabOwner = 9100;
        private const int LabEmitter = 9200;

        private LabPage _page = LabPage.Main;
        private readonly int[,] _sel = new int[AudioLabPages.PageCount, AudioLabPages.AxisCount];
        private AmbienceController _amb;
        private bool _ambOn;
        private int _footIdx;

        public LabPage Page => _page;

        /// <summary>Mục đang chọn của một trục trên một trang (để test và overlay).</summary>
        public int SelectionOf(LabPage page, int axis) => _sel[(int)page, axis];

        /// <summary>Nền âm đang phát (trang Nền âm).</summary>
        public bool AmbienceRunning => _ambOn;

        /// <summary>Dòng "vừa phát" gần nhất và kết quả (true = có mẫu và đã phát hay bỏ có chủ đích) của lần phát trang con gần nhất.</summary>
        public string LastPlayed => _lastPlayed;
        public bool LastPlayedOk { get; private set; } = true;

        /// <summary>Chọn khoảng cách (0–3 trong <see cref="AudioLabCatalog.Distances"/>) và hướng (0–7) mà không cần bàn phím.</summary>
        public void SetListenPoint(int distanceIndex, int direction)
        {
            _distIdx = AudioLabCatalog.Wrap(distanceIndex, 0, AudioLabCatalog.Distances.Length);
            _dir = AudioLabCatalog.Wrap(direction, 0, AudioLabCatalog.DirectionCount);
        }

        private string PageTitleSuffix()
        {
            return "  —  trang " + ((int)_page + 1) + "/" + AudioLabPages.PageCount + " " + AudioLabPages.NameOf(_page) + " (PgUp/PgDn)";
        }

        /// <summary>Đổi trang và xử lý phím riêng của trang con. Trả true nếu đã dùng phím.</summary>
        private bool HandlePageKey(KeyCode key)
        {
            if (key == KeyCode.PageDown || key == KeyCode.PageUp)
            {
                SetPage((LabPage)AudioLabCatalog.Wrap((int)_page, key == KeyCode.PageDown ? 1 : -1, AudioLabPages.PageCount));
                return true;
            }

            if (_page == LabPage.Main)
            {
                return false;
            }

            bool shift = Event.current != null && Event.current.shift;
            int item = AudioLabPages.ItemFromKey(key, shift);
            if (item >= 0)
            {
                if (item < AudioLabPages.Axis(_page, 0).Length)
                {
                    _sel[(int)_page, 0] = item;
                    PlayCurrent();
                }

                return true;
            }

            if (key == KeyCode.V || key == KeyCode.R)
            {
                int axis = key == KeyCode.V ? 1 : 2;
                string[] values = AudioLabPages.Axis(_page, axis);
                if (values.Length > 1)
                {
                    _sel[(int)_page, axis] = AudioLabCatalog.Wrap(_sel[(int)_page, axis], 1, values.Length);
                    if (_page == LabPage.Ambience) ApplyAmbienceProfile();
                    else PlayCurrent();
                }

                return true;
            }

            if (key == KeyCode.Space && _page == LabPage.Ambience)
            {
                if (_ambOn) StopAmbience();
                else PlayCurrent();
                return true;
            }

            return false;
        }

        /// <summary>Đổi trang. Rời trang Nền âm thì tắt nền âm.</summary>
        public void SetPage(LabPage page)
        {
            if (_page == LabPage.Ambience && page != LabPage.Ambience)
            {
                StopAmbience();
            }

            _page = page;
            _sweep = Sweep.None;
        }

        /// <summary>Chọn mục (trục 0) của một trang rồi phát nó (test và phím số gọi vào đây).</summary>
        public void SelectAndPlay(LabPage page, int item)
        {
            SetPage(page);
            string[] items = AudioLabPages.Axis(page, 0);
            _sel[(int)page, 0] = AudioLabCatalog.Wrap(item, 0, items.Length);
            PlayCurrent();
        }

        /// <summary>Phát mục đang chọn của trang con ở khoảng cách/hướng hiện chọn.</summary>
        private void PlayExtra()
        {
            Transform t = transform;
            float dist = AudioLabCatalog.Distances[_distIdx];
            Vector3 pos = AudioLabCatalog.PositionFor(t.position, t.forward, _dir, dist);
            int p = (int)_page;
            int item = _sel[p, 0];
            int v1 = _sel[p, 1];
            int v2 = _sel[p, 2];
            string detail = "";
            bool ok = true;

            switch (_page)
            {
                case LabPage.Vehicle:
                    ok = audioEngine.PlayLabVehicleSound(AudioLabCatalog.VehicleVariants[item], pos, dist);
                    break;
                case LabPage.Reload:
                    ok = PlayReload(item, v1 == 0, pos);
                    if (!ok) detail = "  (ngoài tầm nghe súng người khác " + AudioEngine.RemoteFoleyHearing + " m hoặc thiếu mẫu)";
                    break;
                case LabPage.Footstep:
                {
                    var kind = AudioLabPages.StepKindOf(item);
                    var rel = AudioLabPages.StepRelationOf(v2);
                    Vector3 feet = pos;
                    feet.y -= 1.6f;
                    float hardness = kind == FootstepKind.Land ? 0.8f : 0f;
                    int layers = audioEngine.PlayFootstep(LabEmitter + v2, feet, kind, AudioLabPages.StepSurfaceOf(v1), rel, _footIdx++, hardness);
                    ok = layers > 0;
                    detail = ok ? "  (" + layers + " lớp)" : "  (ngoài tầm nghe bước chân hoặc thiếu mẫu)";
                    break;
                }
                case LabPage.Ambience:
                    StartAmbience();
                    ok = _amb != null;
                    break;
                case LabPage.Streak:
                    ok = audioEngine.PlayStreakStinger(item + 1);
                    break;
                case LabPage.Crumble:
                    ok = audioEngine.PlayCrumble(pos, AudioLabPages.CrumbleSurfaceOf(v1), item == 1);
                    break;
                case LabPage.Wreck:
                    ok = audioEngine.PlayWreckCreak(pos, item);
                    break;
            }

            _sb.Clear();
            _sb.Append(AudioLabPages.NameOf(_page)).Append(" [").Append(AudioLabPages.Axis(_page, 0)[item]).Append("] ");
            if (_page == LabPage.Reload || _page == LabPage.Footstep || _page == LabPage.Crumble || _page == LabPage.Ambience)
            {
                _sb.Append(AudioLabPages.Axis(_page, 1)[v1]);
                if (_page == LabPage.Footstep) _sb.Append(", ").Append(AudioLabPages.Axis(_page, 2)[v2]);
                _sb.Append(' ');
            }

            if (_page != LabPage.Ambience && _page != LabPage.Streak)
            {
                _sb.Append((int)dist).Append(" m, ").Append(AudioLabCatalog.DirectionName(_dir));
            }

            LastPlayedOk = ok;
            if (!ok && detail.Length == 0) _sb.Append("  (KHÔNG có mẫu)");
            _sb.Append(detail);
            _lastPlayed = _sb.ToString();
            _lastPlayedAt = Time.unscaledTime;
        }

        private bool PlayReload(int item, bool self, Vector3 pos)
        {
            Vector3? at = self ? (Vector3?)null : pos;
            if (item < AudioLabPages.FoleyKinds.Length)
            {
                if (at.HasValue && AudioMath.Distance3D(pos, audioEngine.ListenerPosition) > AudioEngine.RemoteFoleyHearing) return false;
                return audioEngine.ScheduleGunFoley(LabOwner, 0f, AudioLabPages.FoleyKinds[item], 1f, at);
            }

            AudioLabPages.FullReload r = AudioLabPages.FullReloads[item - AudioLabPages.FoleyKinds.Length];
            return audioEngine.ScheduleGunReload(LabOwner, r.Class, r.Seconds, r.Shells, r.Flip, r.ReloadBase, r.ShellTime, at) > 0;
        }

        // ------------------------------------------------------------------ nền âm

        private void StartAmbience()
        {
            if (_amb == null)
            {
                _amb = FindFirstObjectByType<AmbienceController>();
                if (_amb == null)
                {
                    var go = new GameObject("LabAmbience");
                    go.transform.SetParent(transform, false);
                    _amb = go.AddComponent<AmbienceController>();
                }

                if (!_amb.IsInitialized) _amb.Initialize(audioEngine);
            }

            ApplyAmbienceProfile();
            _ambOn = true;
        }

        private void ApplyAmbienceProfile()
        {
            if (_amb == null) return;
            string[] maps = AudioLabCatalog.AmbienceMaps;
            _amb.SetProfile(AmbienceProfiles.For(maps[AudioLabCatalog.Wrap(_sel[(int)LabPage.Ambience, 1], 0, maps.Length)]));
        }

        /// <summary>Mỗi khung (từ Update): đẩy đầu vào nền âm của lúc đang chọn vào AmbienceController.</summary>
        private void AmbienceStep()
        {
            if (!_ambOn || _amb == null) return;
            AmbienceInputs inputs = AudioLabCatalog.AmbienceInputsFor(_sel[(int)LabPage.Ambience, 0], Time.unscaledTime);
            _amb.Tick(Time.unscaledDeltaTime, in inputs, transform.position);
        }

        /// <summary>Tắt nền âm: dừng các lớp nền ngay (AmbienceController không có hàm tắt, chỉ làm mượt về 0).</summary>
        private void StopAmbience()
        {
            _ambOn = false;
            if (_amb == null) return;
            for (int i = 0; i < AmbienceController.LayerCount; i++)
            {
                AudioSource src = _amb.SourceOf((AmbienceLayer)i);
                if (src == null) continue;
                src.Stop();
                src.clip = null;
                src.volume = 0f;
            }
        }

        // ------------------------------------------------------------------ vẽ

        private void DrawExtraPanel(float x, float y, float w)
        {
            GUI.color = new Color(0f, 0f, 0f, 0.78f);
            GUI.DrawTexture(new Rect(x, y, w, 300f), Texture2D.whiteTexture);
            GUI.color = Color.white;
            float ly = y + 6f;
            GUI.Label(new Rect(x + 8f, ly, w - 16f, 22f), "AUDIO LAB" + PageTitleSuffix(), _title);
            ly += 26f;

            string[] items = AudioLabPages.Axis(_page, 0);
            int p = (int)_page;
            float colW = (w - 16f) * 0.5f;
            const int rows = 10;
            for (int i = 0; i < items.Length && i < AudioLabPages.MaxItems; i++)
            {
                bool sel = i == _sel[p, 0];
                string line = (sel ? "<color=#9be85f>> " : "  ") + "[" + AudioLabPages.ItemKeyLabel(i) + "] " + items[i] + (sel ? "</color>" : "");
                GUI.Label(new Rect(x + 8f + (i / rows) * colW, ly + (i % rows) * 17f, colW, 18f), line, _label);
            }

            ly += rows * 17f + 4f;
            string axes = "";
            for (int a = 1; a < AudioLabPages.AxisCount; a++)
            {
                string name = AudioLabPages.AxisName(_page, a);
                if (name.Length == 0) continue;
                axes += name + " <b>" + AudioLabPages.Axis(_page, a)[_sel[p, a]] + "</b> (" + (a == 1 ? "V" : "R") + ")   ";
            }

            GUI.Label(new Rect(x + 8f, ly, w - 16f, 18f), axes + (_page == LabPage.Ambience ? "Bật/tắt (Space)" : "Phát lại (Space)"), _label);
            ly += 17f;
            GUI.Label(new Rect(x + 8f, ly, w - 16f, 18f),
                "Khoảng cách <b>" + (int)CurrentDistance + " m</b> (F1–F4, ↑↓)   Hướng <b>" + AudioLabCatalog.DirectionName(_dir) + "</b> (←→)   Môi trường <b>" + _env + "</b> (Tab)", _label);
            ly += 17f;
            GUI.Label(new Rect(x + 8f, ly, w - 16f, 18f), "Vừa phát: " + _lastPlayed, _label);
        }
    }
}
