using UnityEngine;

namespace TenTides.Audio.Detail
{
    /// <summary>
    /// Cổng một dòng cho các hệ khác (Gadgets, Destruction, Weapons) gọi khi có sự kiện chi tiết. Mỗi hàm tự bỏ qua khi
    /// không ở Play mode hoặc không có AudioEngine trong cảnh (test EditMode, cảnh không âm thanh), nên chỗ gọi không cần
    /// kiểm gì. Toạ độ là toạ độ thế giới Unity.
    /// </summary>
    public static class DetailSfxHooks
    {
        private static readonly CrumbleThrottle Throttle = new CrumbleThrottle();
        private static float _nextLookup;

        /// <summary>Tìm engine; không thấy thì thử lại sau 2 s (khỏi quét cảnh mỗi lần gọi).</summary>
        private static AudioEngine Engine()
        {
            if (!Application.isPlaying) return null;
            if (Time.realtimeSinceStartup < _nextLookup) return null;
            AudioEngine e = AudioEngine.Instance;
            if (e == null)
            {
                _nextLookup = Time.realtimeSinceStartup + 2f;
                return null;
            }

            return e;
        }

        /// <summary>Rút chốt lựu đạn (bắt đầu giữ chuột để nấu). TS: Shooter.tsx dòng 683</summary>
        public static void PinPull()
        {
            Engine()?.PlayDetail(DetailEvent.PinPull);
        }

        /// <summary>
        /// Ném lựu đạn: tiếng vút ngay, cần bẩy bật ra sau 0,12 s tại `handPos`. TS: Shooter.tsx dòng 657–658
        /// </summary>
        public static void GrenadeThrown(Vector3 handPos)
        {
            AudioEngine e = Engine();
            if (e == null) return;
            e.PlayDetail(DetailEvent.Throw);
            e.PlayDetail(DetailEvent.Spoon, handPos, 1f, null, 0.12f);
        }

        /// <summary>Bơm Adrenaline. TS: battle/gadgets.ts dòng 106</summary>
        public static void Inject()
        {
            Engine()?.PlayDetail(DetailEvent.Inject);
        }

        /// <summary>Mỏ lết gõ vỏ xe lúc sửa. TS: battle/gadgets.ts dòng 93</summary>
        public static void Wrench(Vector3 vehiclePos)
        {
            Engine()?.PlayDetail(DetailEvent.Wrench, vehiclePos);
        }

        /// <summary>
        /// Đặt hộp đạn / bao cát / mìn ngay chỗ mình đứng (`gadget`: "ammobox", "sandbag", "atmine", "mine"), phát 2D.
        /// TS: battle/gadgets.ts dòng 156
        /// </summary>
        public static void Placed(string gadget)
        {
            DetailEvent? ev = DetailRules.PlaceEventOf(gadget);
            if (ev.HasValue) Engine()?.PlayDetail(ev.Value);
        }

        /// <summary>Vung dao. TS: Shooter.tsx dòng 471</summary>
        public static void KnifeSwing()
        {
            Engine()?.PlayDetail(DetailEvent.KnifeSwing);
        }

        /// <summary>Dao trúng; `delay` (giây) là độ trễ sau nhát vung (web: 0,14 s). TS: Shooter.tsx dòng 477</summary>
        public static void KnifeHit(Vector3 at, bool flesh, float delay = 0f)
        {
            Engine()?.PlayDetail(flesh ? DetailEvent.KnifeHitFlesh : DetailEvent.KnifeHitHard, at, 1f, null, delay);
        }

        /// <summary>Server báo mìn bíp (mìn gài / sắp nổ). TS: Effects.tsx dòng 650</summary>
        public static void MineClick(Vector3 at)
        {
            Engine()?.PlayDetail(DetailEvent.MineBeep, at);
        }

        /// <summary>
        /// Vỏ đạn chạm đất lần đầu. Bề mặt dò bằng một tia xuống từ vị trí vỏ. TS: Casings.tsx dòng 103
        /// </summary>
        public static void CasingDrop(Vector3 at, bool shotgun)
        {
            AudioEngine e = Engine();
            if (e == null) return;
            // Web chỉ kêu khi vỏ cách camera dưới 14 m; engine còn cắt ở tầm nghe 12 m.
            if ((e.ListenerPosition - at).sqrMagnitude > 14f * 14f) return;
            e.PlayShellDrop(at, shotgun, DetailSurfaceProbe.Classify(at));
        }

        /// <summary>
        /// Một khối của toà nhà vỡ (tường lẻ). Sàn / mái bị bỏ qua (cả nhà sập đã có tiếng riêng).
        /// TS: Wreckage.tsx dòng 258–263
        /// </summary>
        public static void BoxBroken(Vector3 at, string mat, string part)
        {
            if (!DetailRules.IsSingleWallBreak(part)) return;
            AudioEngine e = Engine();
            if (e == null) return;
            if (!Throttle.Allow(Time.frameCount)) return;
            e.PlayCrumble(at, DetailRules.SurfaceOfBoxMat(mat), false);
        }

        /// <summary>Server báo cả nhà sập (tin "collapse"), `at` là tâm nhà nhích lên 2 m. TS: Wreckage.tsx dòng 225</summary>
        public static void BuildingCollapsed(Vector3 at)
        {
            Engine()?.PlayCrumble(at + Vector3.up * 2f, DetailSurface.Concrete, true);
        }

        /// <summary>Thông báo chuỗi hạ hiện ra, `tier` 1–5. TS: killConfirm.ts dòng 87</summary>
        public static void StreakStinger(int tier)
        {
            Engine()?.PlayStreakStinger(tier);
        }

        /// <summary>Mua đồ thành công trong cửa hàng trận. TS: BattleHud.tsx dòng 781</summary>
        public static void Buy()
        {
            Engine()?.PlayDetail(DetailEvent.Buy);
        }
    }

    /// <summary>Dò bề mặt dưới một điểm (Physics) để chọn tiếng rơi/nảy cứng hay mềm.</summary>
    public static class DetailSurfaceProbe
    {
        /// <summary>
        /// Bắn tia xuống 1,5 m từ trên điểm 0,25 m: địa hình → đất; còn lại đoán theo tên vật liệu vật lý rồi tên đối tượng
        /// (<see cref="DetailSurfaces.FromName"/>). Không trúng gì → đất (đa số nền của bản đồ).
        /// TS: apps/client/src/game/battle/Casings.tsx dòng 103 (hard = c.hard || world.surface().ground)
        /// </summary>
        public static DetailSurface Classify(Vector3 at)
        {
            if (!Physics.Raycast(at + Vector3.up * 0.25f, Vector3.down, out RaycastHit hit, 1.5f, ~0, QueryTriggerInteraction.Ignore))
            {
                return DetailSurface.Dirt;
            }

            Collider c = hit.collider;
            if (c is TerrainCollider)
            {
                return DetailSurface.Dirt;
            }

            DetailSurface byMaterial = c.sharedMaterial != null ? DetailSurfaces.FromName(c.sharedMaterial.name) : DetailSurface.Concrete;
            return byMaterial != DetailSurface.Concrete ? byMaterial : DetailSurfaces.FromName(c.name);
        }
    }
}
