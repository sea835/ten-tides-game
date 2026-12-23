using TenTides.Audio.Detail;
using TenTides.Core.Audio;
using TenTides.Audio.Footsteps;
using UnityEngine;

namespace TenTides.Audio.Lab
{
    /// <summary>
    /// Trang con của AudioLab (PageUp/PageDown). Trang 0 là bảng gốc (11 nhóm, phím 1–9, 0, P); các trang sau nghe nhóm âm của
    /// wave B chưa có phím: phương tiện, nạp đạn từng pha, bước chân theo kiểu + quan hệ, nền âm, chuỗi hạ, nhà sập, xác xe kêu.
    /// Mỗi trang có tối đa ba "trục": trục 0 chọn mục bằng phím 1–9, 0 (giữ Shift: mục 11–20) và phát ngay; trục 1 đổi bằng V;
    /// trục 2 đổi bằng R. Tách khỏi MonoBehaviour để test EditMode.
    /// </summary>
    public enum LabPage
    {
        Main = 0,
        Vehicle = 1,
        Reload = 2,
        Footstep = 3,
        Ambience = 4,
        Streak = 5,
        Crumble = 6,
        Wreck = 7
    }

    public static class AudioLabPages
    {
        /// <summary>Số mục tối đa của trục 0 (phím 1–9, 0, rồi Shift + chúng).</summary>
        public const int MaxItems = 20;

        public const int PageCount = 8;
        public const int AxisCount = 3;

        /// <summary>Số thao tác súng lẻ ở đầu trang Nạp đạn (theo thứ tự GunFoleyKind); sau đó là cả lần nạp theo loại súng.</summary>
        public static readonly GunFoleyKind[] FoleyKinds =
        {
            GunFoleyKind.MagOut, GunFoleyKind.MagIn, GunFoleyKind.Charge, GunFoleyKind.SlideRelease, GunFoleyKind.BoltOpen,
            GunFoleyKind.BoltClose, GunFoleyKind.BoltCycle, GunFoleyKind.Pump, GunFoleyKind.ShellInsert, GunFoleyKind.Clack,
            GunFoleyKind.CoverOpen, GunFoleyKind.CoverClose
        };

        private static readonly string[] FoleyNames =
        {
            "Rút băng", "Đẩy băng vào", "Kéo khoá nòng", "Nhả khoá trượt", "Mở khoá (bắn tỉa)", "Đóng khoá (bắn tỉa)",
            "Chu trình khoá (sau phát)", "Kéo bơm", "Nhét viên đạn", "Lẫy kim loại", "Mở nắp hộp đạn", "Đóng nắp hộp đạn"
        };

        /// <summary>Cả lần nạp (GunSoundFoley.Reload): loại súng và các tham số mẫu của từng mục.</summary>
        public sealed class FullReload
        {
            public string Name;
            public string Class;
            public double Seconds;
            public int Shells;
            public bool Flip;
            public double ReloadBase;
            public double ShellTime;
        }

        public static readonly FullReload[] FullReloads =
        {
            new FullReload { Name = "Cả lần nạp: súng trường", Class = "rifle", Seconds = 2.2 },
            new FullReload { Name = "Cả lần nạp: súng lục", Class = "pistol", Seconds = 1.6 },
            new FullReload { Name = "Cả lần nạp: trung liên", Class = "lmg", Seconds = 5.0 },
            new FullReload { Name = "Cả lần nạp: shotgun bẻ nòng", Class = "shotgun", Seconds = 2.6 },
            new FullReload { Name = "Cả lần nạp: bắn tỉa", Class = "sniper", Seconds = 3.2 },
            new FullReload { Name = "Cả lần nạp: bệ phóng", Class = "launcher", Seconds = 3.4 },
            new FullReload { Name = "Cả lần nạp: lật băng (hộp kép)", Class = "rifle", Seconds = 1.8, Flip = true },
            new FullReload { Name = "Cả lần nạp: nhét từng viên (S1897)", Class = "shotgun", Seconds = 3.0, Shells = 4, ReloadBase = 0.5, ShellTime = 0.45 },
        };

        private static readonly string[] StepKindNames = { "Đi bộ", "Chạy", "Nước rút", "Ngồi xổm", "Trườn", "Đáp đất" };
        private static readonly string[] StepSurfaceNames = { "Cỏ", "Đất", "Cát", "Bê tông", "Gỗ", "Kim loại", "Nước", "Tuyết", "Bùn" };
        private static readonly string[] StepRelationNames = { "Của mình", "Đồng đội", "Địch" };
        private static readonly string[] StreakTiers = { "Bậc 1", "Bậc 2", "Bậc 3", "Bậc 4", "Bậc 5" };
        private static readonly string[] CrumbleKinds = { "Tường / vách vỡ", "Cả nhà sập" };
        private static readonly string[] CrumbleSurfaces = { "Bê tông", "Đất", "Kim loại", "Gỗ", "Nước", "Cát", "Bùn" };
        private static readonly string[] NoAxis = { "-" };
        private static string[] _reloadItems;
        private static string[] _wreckVariants;
        private static readonly string[] ReloadWho = { "Của mình (2D)", "Người khác (định vị)" };

        public static string NameOf(LabPage page)
        {
            switch (page)
            {
                case LabPage.Main: return "Bảng gốc";
                case LabPage.Vehicle: return "Phương tiện / hoả lực nặng";
                case LabPage.Reload: return "Nạp đạn từng pha";
                case LabPage.Footstep: return "Bước chân (kiểu + quan hệ)";
                case LabPage.Ambience: return "Nền âm (map × lúc × thời tiết)";
                case LabPage.Streak: return "Chuỗi hạ (bậc 1–5)";
                case LabPage.Crumble: return "Nhà / tường sập";
                case LabPage.Wreck: return "Xác xe kêu";
                default: return page.ToString();
            }
        }

        /// <summary>Tên một trục của trang (nhãn hiển thị), rỗng nếu trang không dùng trục đó.</summary>
        public static string AxisName(LabPage page, int axis)
        {
            switch (page)
            {
                case LabPage.Reload: return axis == 0 ? "Pha" : axis == 1 ? "Nguồn" : "";
                case LabPage.Footstep: return axis == 0 ? "Kiểu" : axis == 1 ? "Bề mặt" : axis == 2 ? "Quan hệ" : "";
                case LabPage.Ambience: return axis == 0 ? "Lúc" : axis == 1 ? "Bản đồ" : "";
                case LabPage.Crumble: return axis == 0 ? "Loại" : axis == 1 ? "Chất liệu" : "";
                case LabPage.Vehicle: return axis == 0 ? "Âm" : "";
                case LabPage.Streak: return axis == 0 ? "Bậc" : "";
                case LabPage.Wreck: return axis == 0 ? "Biến thể" : "";
                default: return "";
            }
        }

        /// <summary>Các giá trị của một trục (luôn có ít nhất một phần tử). Trục 0 có tối đa <see cref="MaxItems"/> mục.</summary>
        public static string[] Axis(LabPage page, int axis)
        {
            switch (page)
            {
                case LabPage.Vehicle:
                    return axis == 0 ? AudioLabCatalog.VehicleVariants : NoAxis;
                case LabPage.Reload:
                    return axis == 0 ? ReloadItems() : axis == 1 ? ReloadWho : NoAxis;
                case LabPage.Footstep:
                    return axis == 0 ? StepKindNames : axis == 1 ? StepSurfaceNames : axis == 2 ? StepRelationNames : NoAxis;
                case LabPage.Ambience:
                    return axis == 0 ? AudioLabCatalog.AmbienceMoments : axis == 1 ? AudioLabCatalog.AmbienceMaps : NoAxis;
                case LabPage.Streak:
                    return axis == 0 ? StreakTiers : NoAxis;
                case LabPage.Crumble:
                    return axis == 0 ? CrumbleKinds : axis == 1 ? CrumbleSurfaces : NoAxis;
                case LabPage.Wreck:
                    return axis == 0 ? WreckVariants() : NoAxis;
                default:
                    return NoAxis;
            }
        }

        private static string[] ReloadItems()
        {
            if (_reloadItems != null) return _reloadItems;
            var items = new string[FoleyKinds.Length + FullReloads.Length];
            for (int i = 0; i < FoleyKinds.Length; i++) items[i] = FoleyNames[i];
            for (int i = 0; i < FullReloads.Length; i++) items[FoleyKinds.Length + i] = FullReloads[i].Name;
            return _reloadItems = items;
        }

        private static string[] WreckVariants()
        {
            if (_wreckVariants != null) return _wreckVariants;
            var v = new string[DetailSynth.WreckCreakVariants];
            for (int i = 0; i < v.Length; i++) v[i] = "Kiểu " + (i + 1);
            return _wreckVariants = v;
        }

        /// <summary>Chỉ số mục (0–19) của phím số: 1–9 → 0–8, 0 → 9; giữ Shift thì +10. -1 nếu không phải phím số.</summary>
        public static int ItemFromKey(KeyCode key, bool shift)
        {
            int i;
            if (key >= KeyCode.Alpha1 && key <= KeyCode.Alpha9) i = key - KeyCode.Alpha1;
            else if (key == KeyCode.Alpha0) i = 9;
            else return -1;
            return shift ? i + 10 : i;
        }

        /// <summary>Nhãn phím của mục: "1".."9", "0", rồi "⇧1".. cho 11–20.</summary>
        public static string ItemKeyLabel(int index)
        {
            if (index < 0 || index >= MaxItems) return "";
            string d = ((index % 10) + 1 == 10 ? 0 : (index % 10) + 1).ToString();
            return index < 10 ? d : "⇧" + d;
        }

        public static FootstepKind StepKindOf(int index) => (FootstepKind)Mathf.Clamp(index, 0, 5);
        public static FootstepSurface StepSurfaceOf(int index) => (FootstepSurface)Mathf.Clamp(index, 0, 8);
        public static FootstepRelation StepRelationOf(int index) => (FootstepRelation)Mathf.Clamp(index, 0, 2);

        /// <summary>Chất liệu nhà sập theo trục 1 trang Crumble (cùng thứ tự CrumbleSurfaces): Bê tông, Đất, Kim loại, Gỗ, Nước, Cát, Bùn.</summary>
        public static DetailSurface CrumbleSurfaceOf(int index) => (DetailSurface)Mathf.Clamp(index, 0, 6);
    }
}
