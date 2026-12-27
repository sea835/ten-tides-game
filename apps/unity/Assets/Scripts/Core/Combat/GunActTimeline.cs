// Bảng mốc thao tác súng góc nhìn thứ nhất: MỘT nguồn cho cả hoạt ảnh (WeaponViewModel.Reload.cs) và âm thanh
// (WeaponController.Audio.cs, GunSoundFoley). Mốc là phần của thời gian nạp THẬT nên hoạt ảnh luôn dài đúng bằng lần nạp.
// Kéo khoá nòng sau phát bắn tỉa có bảng riêng: Core/Fire/BoltCycle.
using System.Collections.Generic;
using TenTides.Core.Audio;
using TenTides.Core.Fire;

namespace TenTides.Core.Combat
{
    public enum GunRack { None, Charge, SlideRelease, Bolt, Cover }

    public struct ReloadMarks
    {
        /// <summary>Tay tới băng; băng bắt đầu rời súng (tiếng MagOut); ra khỏi khung; băng mới vào khung; khớp lẫy (tiếng MagIn).</summary>
        public double Grab, Out, Gone, Fresh, Seat;
        /// <summary>Tay tới khoá; tiếng khoá (bắt đầu kéo / nhả khoá trượt / nâng cần); kéo hết; khoá đóng (súng bắn tỉa).</summary>
        public double RackGrab, Rack, RackEnd, Close;
        public GunRack Style;
    }

    public static class GunActTimeline
    {
        /// <summary>Súng thay cả băng theo bảng này; nạp từng viên, bẻ nòng, kẹp đạn Kar98k giữ lịch cũ của GunSoundFoley.</summary>
        public static bool UsesMagazine(string weaponId, string cls, double shellTime) =>
            shellTime <= 0 && cls != "shotgun" && weaponId != "kar98k";

        /// <summary><paramref name="empty"/>: hết cả đạn trong nòng nên phải kéo khoá; <paramref name="flip"/>: hộp đạn kép chỉ lật băng.</summary>
        public static ReloadMarks Reload(string cls, bool empty, bool flip)
        {
            ReloadMarks m;
            if (flip) m = new ReloadMarks { Grab = 0.08, Out = 0.10, Gone = 0.27, Fresh = 0.27, Seat = 0.45 };
            else if (cls == "launcher") m = new ReloadMarks { Grab = 0.13, Out = 0.15, Gone = 0.34, Fresh = 0.46, Seat = 0.66 };
            else if (empty || cls == "lmg") m = new ReloadMarks { Grab = 0.10, Out = 0.12, Gone = 0.30, Fresh = 0.44, Seat = 0.64 };
            else m = new ReloadMarks { Grab = 0.13, Out = 0.15, Gone = 0.35, Fresh = 0.50, Seat = 0.72 }; // nạp nhanh: còn đạn, thong thả hơn

            GunRack rack = cls == "lmg" ? GunRack.Cover
                : !empty ? GunRack.None
                : cls == "launcher" ? GunRack.None
                : cls == "pistol" ? GunRack.SlideRelease
                : cls == "sniper" ? GunRack.Bolt
                : GunRack.Charge;
            m.Style = rack;
            m.RackGrab = 0.76;
            m.Rack = 0.80;
            m.RackEnd = 0.86;
            m.Close = 0.92;
            return m;
        }

        /// <summary>Lịch tiếng của một lần nạp dài <paramref name="seconds"/> giây, theo thứ tự thời gian.</summary>
        public static int Sounds(in ReloadMarks m, double seconds, GunFoleyEvent[] buf)
        {
            int n = 0;
            if (m.Style == GunRack.Cover) Put(buf, ref n, seconds * 0.06, GunFoleyKind.CoverOpen, 0.6);
            Put(buf, ref n, seconds * m.Out, GunFoleyKind.MagOut, 0.8);
            Put(buf, ref n, seconds * m.Seat, GunFoleyKind.MagIn, 0.8);
            switch (m.Style)
            {
                case GunRack.Cover: Put(buf, ref n, seconds * m.Rack, GunFoleyKind.CoverClose, 1); break;
                case GunRack.Charge: Put(buf, ref n, seconds * m.Rack, GunFoleyKind.Charge, 0.8); break;
                case GunRack.SlideRelease: Put(buf, ref n, seconds * m.Rack, GunFoleyKind.SlideRelease, 0.9); break;
                case GunRack.Bolt:
                    Put(buf, ref n, seconds * m.Rack, GunFoleyKind.BoltOpen, 0.8);
                    Put(buf, ref n, seconds * m.Close, GunFoleyKind.BoltClose, 0.9);
                    break;
            }

            return n;
        }

        private static void Put(GunFoleyEvent[] buf, ref int n, double t, GunFoleyKind k, double gain)
        {
            if (n >= buf.Length) return;
            buf[n].T = t;
            buf[n].Kind = k;
            buf[n].Gain = gain;
            n++;
        }
    }

    /// <summary>
    /// Lượt hộp đạn kép máy mình đoán, nhớ theo từng ô súng như server (kit.ts dualFlip). FireState chỉ giữ một lượt chung nên
    /// hai khẩu băng kép đè nhau: máy đoán "nạp thường" trong khi server lật băng nhanh gấp đôi, hoạt ảnh dài hơn lần nạp thật.
    /// </summary>
    public sealed class DualMagTurns
    {
        private readonly HashSet<string> _fast = new HashSet<string>();
        private string _key;

        /// <summary>Gọi ngay sau TryReload thành công: đặt lại lượt và thời lượng đúng cho ô đang nạp.</summary>
        public void Begin(FireGun g, double reloadSeconds, double now)
        {
            Sync(g, force: true);
            if (string.IsNullOrEmpty(g.DualPending)) return;
            _key = g.DualPending;
            bool fast = _fast.Contains(_key);
            g.DualFlip = fast ? _key : "";
            g.ReloadDur = reloadSeconds * (fast ? Weapons.WeaponRules.DualMagReload : 1.0);
            g.ReloadUntil = now + g.ReloadDur * 1000;
        }

        /// <summary>Lần nạp đang theo dõi đã xong (FireTrigger đổi DualFlip) hoặc bị bỏ (giữ nguyên): ghi lại lượt kế.</summary>
        public void Sync(FireGun g, bool force = false)
        {
            if (_key == null || (!force && g.DualPending == _key)) return;
            if (g.DualFlip == _key) _fast.Add(_key);
            else _fast.Remove(_key);
            _key = null;
        }
    }
}
