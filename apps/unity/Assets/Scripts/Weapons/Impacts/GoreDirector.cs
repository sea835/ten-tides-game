using TenTides.Core.Combat;
using TenTides.Settings;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace TenTides.Weapons.Impacts
{
    /// <summary>
    /// Máu me trên bề mặt (W24 gore). Hai vòng DecalProjector cấp phát một lần, tổng <see cref="GoreMath.MaxDecals"/> = 96, cũ nhất mất trước:
    /// vệt văng (hình giọt kéo dọc hướng đạn, ướt rồi khô sẫm dần, lỗ phụ ở đất dưới chân) và vũng loang dưới xác (nở trong 5 s, mép gợn).
    /// Không cấp phát mỗi khung. Tự dựng khi vào cảnh; phần theo dõi lính / rỉ máu / nổ ở GoreDirector.Bleed.cs.
    /// Bật "Máu: Giảm" (<see cref="GoreBus.Reduced"/>) thì không vẽ gì ở đây.
    /// </summary>
    public sealed partial class GoreDirector : MonoBehaviour
    {
        private const float DecalDepth = 0.25f; // đất gồ ghề
        private const float WallDepth = 0.1f; // nông để vệt sát mép tường không kéo sọc xuống mặt bên
        private const float DrawDistance = 60f;

        /// <summary>Mặt nạ raycast thế giới; WeaponController đặt từ UnityShotWorld.WorldMask.</summary>
        public static int WorldMask = Physics.DefaultRaycastLayers;

        public static GoreDirector Instance { get; private set; }

        private struct Slot
        {
            public bool Active;
            public GoreShape Shape;
            public float DripLength; // > 0: vệt chảy đang dài ra từ Top theo -Up
            public float DripWidth;
            public Vector3 Top;
            public Vector3 Up;
            public bool Dry;
            public float Born;
            public float FinalSize; // vũng: kích thước hộp chiếu khi nở đủ
            public float AspectX;
            public float LastFade;
        }

        private readonly DecalProjector[] _proj = new DecalProjector[GoreMath.MaxDecals];
        private readonly Slot[] _slots = new Slot[GoreMath.MaxDecals];
        private int _nextSplat;
        private int _nextPuddle;
        private int _nextTrail;
        private const int TrailStart = GoreMath.SplatterSlots + GoreMath.PuddleSlots;
        private bool _built;
        private float _tick;

        public int ActiveCount
        {
            get { int n = 0; for (int i = 0; i < _slots.Length; i++) if (_slots[i].Active) n++; return n; }
        }

        public int ActivePuddles
        {
            get { int n = 0; for (int i = GoreMath.SplatterSlots; i < TrailStart; i++) if (_slots[i].Active) n++; return n; }
        }

        public static GoreDirector Ensure()
        {
            if (Instance != null) return Instance;
            if (!Application.isPlaying) return null;
            var go = new GameObject("GoreDirector");
            DontDestroyOnLoad(go);
            return go.AddComponent<GoreDirector>();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot() => Ensure();

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            GoreBus.Reduced = GameSettings.Current.bloodReduced;
            WorldMask = LayerMask.GetMask("Default", "World");
        }

        private void OnEnable()
        {
            GameSettings.Changed += OnSettings;
            SceneManager.activeSceneChanged += OnSceneChanged;
            BleedEnable();
            TenTides.Map.RoomMapLoader.Prewarming += PrewarmGore;
        }

        private void OnDisable()
        {
            GameSettings.Changed -= OnSettings;
            SceneManager.activeSceneChanged -= OnSceneChanged;
            BleedDisable();
            TenTides.Map.RoomMapLoader.Prewarming -= PrewarmGore;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private static void OnSettings(GameSettingsData d) => GoreBus.Reduced = d.bloodReduced;

        // Vào phòng / đổi cảnh: máu của ván trước không được ở lại.
        private void OnSceneChanged(Scene a, Scene b) => ClearAll();

        public void ClearAll()
        {
            for (int i = 0; i < _slots.Length; i++)
            {
                _slots[i].Active = false;
                if (_proj[i] != null) _proj[i].gameObject.SetActive(false);
            }
            BleedClear();
        }

        private bool Build()
        {
            if (_built) return true;
            for (int shape = 0; shape < 4; shape++) // dựng cả 8 vật liệu ngay; không có shader decal thì tắt êm
                if (GoreAssets.Get((GoreShape)shape, false) == null || GoreAssets.Get((GoreShape)shape, true) == null) return false;
            for (int i = 0; i < _proj.Length; i++)
            {
                var go = new GameObject(i < GoreMath.SplatterSlots ? "Splat_" + i : i < TrailStart ? "Puddle_" + (i - GoreMath.SplatterSlots) : "Trail_" + (i - TrailStart));
                go.transform.SetParent(transform, false);
                var p = go.AddComponent<DecalProjector>();
                p.drawDistance = DrawDistance;
                p.startAngleFade = 75f;
                p.endAngleFade = 88f;
                p.renderingLayerMask = ReceiverLayer;
                p.pivot = Vector3.zero; // như DecalPool: pivot mặc định đẩy hộp chiếu vào trong bề mặt
                p.size = new Vector3(0.3f, 0.3f, DecalDepth);
                go.SetActive(false);
                _proj[i] = p;
            }
            _built = true;
            return true;
        }

        private static Vector3 Perp(Vector3 n)
        {
            Vector3 t = Vector3.Cross(n, Mathf.Abs(n.y) < 0.9f ? Vector3.up : Vector3.right);
            return t.normalized;
        }

        private int Claim(bool puddleRing)
        {
            if (puddleRing)
            {
                int s = GoreMath.SplatterSlots + _nextPuddle;
                _nextPuddle = (_nextPuddle + 1) % GoreMath.PuddleSlots;
                return s;
            }
            int k = _nextSplat;
            _nextSplat = (_nextSplat + 1) % GoreMath.SplatterSlots;
            return k;
        }

        private void Put(int slot, GoreShape shape, Vector3 point, Vector3 normal, Vector3 up, float sx, float sy, float shiftAlongUp, float depth = DecalDepth)
        {
            DecalProjector p = _proj[slot];
            p.material = GoreAssets.Get(shape, false);
            int tile = Random.Range(0, GoreAssets.Grid * GoreAssets.Grid);
            p.transform.SetPositionAndRotation(
                point + up * shiftAlongUp + normal * (0.05f - depth * 0.5f),
                Quaternion.LookRotation(-normal, up));
            p.size = new Vector3(sx, sy, depth);
            DecalVariants.TileUv(tile, GoreAssets.Grid, out Vector2 uvScale, out Vector2 uvBias);
            if (Random.value < 0.5f) { uvBias.x += uvScale.x; uvScale.x = -uvScale.x; } // lật ngang: 8 hình thay vì 4
            p.uvScale = uvScale;
            p.uvBias = uvBias;
            p.fadeFactor = 1f;
            _slots[slot] = new Slot { Active = true, Shape = shape, Born = Time.time, LastFade = 1f };
            p.gameObject.SetActive(true);
        }

        /// <summary>
        /// Trúng người: tìm bề mặt phía sau nạn nhân theo hướng đạn (≤ 2,5 m thân; đầu / đạn mạnh xa hơn) và in vệt máu hình giọt kéo dọc hướng
        /// đạn, rồi 1–2 vết nhỏ trên đất dưới chân. Đầu thêm một vệt phụ lệch hướng.
        /// </summary>
        public void Splatter(Vector3 point, Vector3 dir, bool head, int damage)
        {
            if (GoreBus.Reduced || !Build()) return;
            Vector3 d = dir.sqrMagnitude > 1e-6f ? dir.normalized : Vector3.forward;
            float reach = GoreMath.Reach(head, damage);
            float size = GoreMath.SplatterSize(head, damage);
            Wall(point, d, reach, size, head ? Random.Range(2, 4) : damage >= 40 ? 2 : 1);
            if (head) Wall(point, (d + Random.insideUnitSphere * 0.22f).normalized, reach, size * 0.6f, 0);

            int spots = GoreMath.FloorSpots(head, damage);
            for (int i = 0; i < spots; i++)
            {
                Vector3 off = new Vector3(Random.Range(-0.3f, 0.3f), 0f, Random.Range(-0.3f, 0.3f));
                float r = Random.value;
                FloorSpot(point + off, 0.14f + 0.55f * r * r); // phần lớn nhỏ, thỉnh thoảng một đốm to
            }
        }

        private void Wall(Vector3 point, Vector3 d, float reach, float size, int drips)
        {
            if (!Physics.Raycast(point + d * 0.15f, d, out RaycastHit hit, reach, WorldMask, QueryTriggerInteraction.Ignore)) return;
            TagHit(hit.collider);
            Vector3 n = hit.normal;
            Vector3 tail = Vector3.ProjectOnPlane(d, n);
            if (tail.sqrMagnitude < 1e-4f) tail = Perp(n); // đạn đâm thẳng: vệt toả đều, hướng ngẫu nhiên
            tail.Normalize();
            if (Mathf.Abs(Vector3.Dot(d, n)) > 0.95f) tail = Quaternion.AngleAxis(Random.Range(0f, 360f), n) * tail;
            float near = 1f - 0.35f * Mathf.Clamp01(hit.distance / Mathf.Max(0.01f, reach)); // xa thì nhỏ hơn
            float s = size * near;
            float sy = s * GoreMath.Stretch(Mathf.Abs(Vector3.Dot(d, n)));
            int slot = Claim(false);
            // Lõi (−0,225 chiều cao) đặt đúng chỗ đạn trúng, đuôi kéo về phía trước.
            Put(slot, GoreShape.Splatter, hit.point, n, tail, s, sy, 0.225f * sy, WallDepth);

            if (Mathf.Abs(n.y) > 0.35f) return; // chỉ mặt đứng mới có vệt chảy
            Vector3 up = Vector3.ProjectOnPlane(Vector3.up, n).normalized;
            Vector3 side = Vector3.Cross(n, up);
            for (int i = 0; i < drips; i++)
                Drip(hit.point + side * Random.Range(-0.05f, 0.05f) - up * Random.Range(0f, 0.03f), n, up,
                    Random.Range(0.035f, 0.055f), Random.Range(0.12f, 0.38f));
        }

        private void Drip(Vector3 top, Vector3 normal, Vector3 up, float width, float length)
        {
            int slot = Claim(false);
            Put(slot, GoreShape.Drip, top, normal, up, width, 0.02f, -0.01f, WallDepth);
            _slots[slot].DripLength = length;
            _slots[slot].DripWidth = width;
            _slots[slot].Top = top + normal * (0.05f - WallDepth * 0.5f);
            _slots[slot].Up = up;
        }

        /// <summary>Đốm + chấm nhỏ trên đất ngay dưới <paramref name="above"/> (≤ 2,4 m).</summary>
        public void FloorSpot(Vector3 above, float size)
        {
            if (GoreBus.Reduced || !Build()) return;
            if (!Physics.Raycast(above + Vector3.up * 0.3f, Vector3.down, out RaycastHit hit, 2.7f, WorldMask, QueryTriggerInteraction.Ignore)) return;
            if (hit.normal.y < 0.35f) return;
            int slot = Claim(false);
            Vector3 up = Quaternion.AngleAxis(Random.Range(0f, 360f), hit.normal) * Perp(hit.normal);
            Put(slot, GoreShape.Floor, hit.point, hit.normal, up, size, size, 0f);
        }

        /// <summary>Một giọt trên đất của vệt máu người bị thương (vòng riêng, ≤ <see cref="GoreMath.TrailSlots"/>).</summary>
        public void TrailSpot(Vector3 above, float size)
        {
            if (GoreBus.Reduced || !Build()) return;
            if (!Physics.Raycast(above, Vector3.down, out RaycastHit hit, 2.4f, WorldMask, QueryTriggerInteraction.Ignore)) return;
            if (hit.normal.y < 0.35f) return;
            TagHit(hit.collider); // sàn công trình chưa từng dính máu cũng phải nhận decal
            int slot = TrailStart + _nextTrail;
            _nextTrail = (_nextTrail + 1) % GoreMath.TrailSlots;
            Vector3 up = Quaternion.AngleAxis(Random.Range(0f, 360f), hit.normal) * Perp(hit.normal);
            // Nâng hộp chiếu 12 cm: sàn lưới không collider (ghi sắt sân bay) phủ trên địa hình tới 14 cm vẫn nhận giọt.
            Put(slot, GoreShape.Floor, hit.point + hit.normal * 0.12f, hit.normal, up, size, size, 0f, 0.35f);
        }

        /// <summary>Vũng loang dưới xác tại <paramref name="feet"/> (toạ độ Unity).</summary>
        public void Puddle(Vector3 feet)
        {
            if (GoreBus.Reduced || !Build()) return;
            Vector3 jitter = new Vector3(Random.Range(-0.2f, 0.2f), 0f, Random.Range(-0.2f, 0.2f));
            if (!Physics.Raycast(feet + jitter + Vector3.up * 0.6f, Vector3.down, out RaycastHit hit, 2.2f, WorldMask, QueryTriggerInteraction.Ignore)) return;
            if (hit.normal.y < 0.35f) return;
            float final = GoreMath.PuddleFinalRadius(Random.value) * 2f / 0.66f; // 0,66 = bán kính trung bình của vũng trong ô
            float aspect = Random.Range(0.85f, 1.15f);
            int slot = Claim(true);
            Vector3 up = Quaternion.AngleAxis(Random.Range(0f, 360f), hit.normal) * Perp(hit.normal);
            float s0 = GoreMath.PuddleRadius(final, 0f);
            Put(slot, GoreShape.Puddle, hit.point, hit.normal, up, s0 * aspect, s0 / aspect, 0f);
            _slots[slot].FinalSize = final;
            _slots[slot].AspectX = aspect;
        }

        private void Update()
        {
            MapUpdate();
            Step(Time.time);
            BleedUpdate();
        }

        /// <summary>Tiến trạng thái decal tới thời điểm <paramref name="now"/> (giây Time.time). Công cụ chụp ảnh gọi để tua tuổi vũng.</summary>
        public void Step(float now)
        {
            if (!_built) return;

            for (int i = GoreMath.SplatterSlots; i < TrailStart; i++)
            {
                if (!_slots[i].Active) continue;
                float age = now - _slots[i].Born;
                DecalProjector p = _proj[i];
                if (age >= GoreMath.PuddleLifeSeconds) { Kill(i); continue; }
                if (age < GoreMath.PuddleGrowSeconds + 0.05f)
                {
                    float r = GoreMath.PuddleRadius(_slots[i].FinalSize, age);
                    p.size = new Vector3(r * _slots[i].AspectX, r / _slots[i].AspectX, DecalDepth);
                }
                float fade = GoreMath.PuddleOpacity(age);
                if (Mathf.Abs(fade - _slots[i].LastFade) > 0.004f) { p.fadeFactor = fade; _slots[i].LastFade = fade; }
                if (!_slots[i].Dry && age >= GoreMath.PuddleDrySeconds) { p.material = GoreAssets.Get(GoreShape.Puddle, true); _slots[i].Dry = true; }
            }

            for (int i = 0; i < GoreMath.SplatterSlots; i++)
            {
                if (!_slots[i].Active || _slots[i].DripLength <= 0f) continue;
                float u = Mathf.Clamp01((now - _slots[i].Born) / GoreMath.DripSeconds);
                float len = Mathf.Max(0.02f, _slots[i].DripLength * (1f - (1f - u) * (1f - u))); // nhanh rồi chậm, dừng hẳn
                DecalProjector p = _proj[i];
                p.size = new Vector3(_slots[i].DripWidth, len, WallDepth);
                p.transform.position = _slots[i].Top - _slots[i].Up * (len * 0.5f); // đầu trên đứng yên
                if (u >= 1f) _slots[i].DripLength = 0f;
            }

            if (now >= _tick)
            {
                _tick = now + 0.25f;
                for (int i = TrailStart; i < _slots.Length; i++)
                {
                    if (!_slots[i].Active) continue;
                    float age = now - _slots[i].Born;
                    if (age >= GoreMath.TrailLifeSeconds) Kill(i);
                    else if (!_slots[i].Dry && age >= GoreMath.SplatterDrySeconds) { _proj[i].material = GoreAssets.Get(GoreShape.Floor, true); _slots[i].Dry = true; }
                }
                for (int i = 0; i < GoreMath.SplatterSlots; i++)
                {
                    if (!_slots[i].Active) continue;
                    float age = now - _slots[i].Born;
                    if (!_slots[i].Dry && age >= GoreMath.SplatterDrySeconds)
                    {
                        _proj[i].material = GoreAssets.Get(_slots[i].Shape, true);
                        _slots[i].Dry = true;
                    }
                    float fade = GoreMath.StainOpacity(age);
                    if (Mathf.Abs(fade - _slots[i].LastFade) > 0.01f) { _proj[i].fadeFactor = fade; _slots[i].LastFade = fade; }
                }
            }
        }

        private void Kill(int i)
        {
            _slots[i].Active = false;
            _proj[i].gameObject.SetActive(false);
        }
    }
}
