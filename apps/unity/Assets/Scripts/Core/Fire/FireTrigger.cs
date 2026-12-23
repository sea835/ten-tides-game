// Cò súng của máy mình: một khung hình của useFrame (Shooter.tsx dòng 548–731, nhánh súng) và thay / nạp / băng bó.
// Phần ném lựu đạn, dao, mìn, khí tài KHÔNG port ở đây: Frame trả NotGun và bên gọi xử lý.
using System;
using TenTides.Core.Weapons;

namespace TenTides.Core.Fire
{
    /// <summary>Loại ô đang cầm: chỉ Gun đi qua Frame; các loại khác bên gọi xử lý.</summary>
    public enum SlotKind { Gun, Knife, Throwable, Mine, Gadget }

    /// <summary>Kết quả một khung cò.</summary>
    public enum FireAction
    {
        /// <summary>Không làm gì (chưa tới nhịp, đang nạp / băng bó, chạy nước rút giữ lệnh...).</summary>
        None,
        /// <summary>Không phải ô súng: bên gọi xử lý dao / ném / mìn / khí tài.</summary>
        NotGun,
        /// <summary>Bấm cò khi hết băng: phát tiếng "tạch" rồi nạp lại.</summary>
        DryFire,
        /// <summary>Có một phát bắn ngay khung này: bên gọi gọi FireRecoil / FireRules để tạo tia và giật.</summary>
        Fired,
    }

    /// <summary>Đầu vào một khung (các trường đọc từ kit, stance, input của máy mình).</summary>
    public sealed class FrameInput
    {
        public double Now;
        public double Dt;
        public SlotKind Kind;
        /// <summary>Ô đang cầm ("" là cất súng), id súng ở ô đó ("" nếu không phải súng), ống ngắm.</summary>
        public string Slot = "";
        public string WeaponId = "";
        public string Sight = "";
        /// <summary>Súng của ô (null nếu không có súng).</summary>
        public WeaponDef Def;
        /// <summary>Băng đạn thật từ server (kit.mag*).</summary>
        public int ServerMag;
        /// <summary>kit.reloading từ server.</summary>
        public bool KitReloading;
        /// <summary>Lệnh ngắm: toggleAim ? aimToggle : aimHeld.</summary>
        public bool AimIntent;
        public FireStance Stance = new FireStance();
        /// <summary>withAttachments(def, atts).spread (1 nếu không phụ kiện).</summary>
        public double AttSpread = 1;
    }

    public static class FireTrigger
    {
        /// <summary>
        /// Nạp băng (Shooter.tsx reload() dòng 487–508). Trả false nếu chưa cho phép: đang nạp, băng đủ, hết đạn dự trữ.
        /// `eff` là withAttachments(def, atts); `mag` băng thật của server; `reserve` đạn dự trữ cùng loại.
        /// </summary>
        public static bool TryReload(FireState s, string slot, WeaponDef def, AttachmentStats eff, int mag, int reserve, double now)
        {
            FireGun g = s.Gun;
            if (def == null || g.ReloadUntil > now) return false;
            if (mag >= eff.Mag || reserve <= 0) return false;
            // Nạp từng viên (S1897): số viên nhét vào ở lần này.
            g.Shells = def.Shell > 0 ? Math.Min(eff.Mag - mag, reserve) : 0;
            // Hộp đạn kép: cứ cách một lần thay là lần lật băng (nhanh). Server giữ lượt thật; máy mình đoán theo lượt đã thay.
            string dualKey = slot + "|" + def.Id;
            bool flip = eff.DualMag && g.DualFlip == dualKey;
            g.DualPending = eff.DualMag ? dualKey : "";
            double dur = def.Shell > 0
                ? def.Reload + g.Shells * def.Shell
                : flip ? eff.Reload * WeaponRules.DualMagReload : eff.Reload;
            g.ReloadDur = dur;
            g.ReloadUntil = now + dur * 1000;
            return true;
        }

        /// <summary>Băng bó (heal, dòng 510–521): bỏ lần nạp dở, bắt đầu hồi máu.</summary>
        public static void StartHeal(FireState s, double seconds, double now)
        {
            s.Gun.ReloadUntil = 0;
            s.Gun.DualPending = "";
            s.Gun.HealUntil = now + seconds * 1000;
        }

        /// <summary>Bị thương thì hết băng bó (dòng 425–428).</summary>
        public static void CancelHealOnHurt(FireState s) => s.Gun.HealUntil = 0;

        /// <summary>Đổi ô (switchTo, dòng 228–235): bỏ nạp và băng bó dở.</summary>
        public static void CancelOnSwitch(FireState s)
        {
            s.Gun.ReloadUntil = 0;
            s.Gun.DualPending = "";
            s.Gun.HealUntil = 0;
        }

        /// <summary>
        /// Một khung cò, nhánh súng. `tryReload` là lệnh nạp (R bấm sớm, hết băng); gọi TryReload với đầu vào thật.
        /// Khi trả Fired: lastShot, băng, mốc phát kế, nhịp Minigun đã cập nhật; bên gọi chạy phần tia / giật (FireShot).
        /// `shellBroke` true khi bấm cò ngắt nạp từng viên để bắn ngay.
        /// </summary>
        public static FireAction Frame(FireState s, FrameInput f, Func<bool> tryReload, out bool shellBroke)
        {
            shellBroke = false;
            double now = f.Now;
            FireGun g = s.Gun;
            TriggerInput inp = s.Input;
            WeaponDef def = f.Def;
            FireStance st = f.Stance;

            // Súng dao, ném, mìn, khí tài: không đi qua nhánh này. Bỏ lệnh bấm (web Shooter.tsx 597–601): không thì ném quả
            // cuối xong server đổi về súng cũ (cùng ô, không nhịp rút súng) và cú bấm rút chốt nổ thành một viên đạn.
            if (f.Kind != SlotKind.Gun)
            {
                inp.Pressed = false;
                inp.PressedAt = 0;
                inp.FireAfterReload = false;
                return FireAction.NotGun;
            }

            // 548–564: đổi súng thì lấy băng thật và đặt lại mốc rút súng; cùng súng thì đồng bộ băng sau 350 ms không bắn.
            if (g.Slot != f.Slot || g.Weapon != f.WeaponId || g.Sight != f.Sight)
            {
                if (g.Slot != f.Slot || g.Weapon != f.WeaponId)
                {
                    g.Mag = f.ServerMag;
                    g.ReadyAt = now + FireConst.SwapDuration(f.Slot, def) * 1000;
                    // Lệnh "bắn ngay khi nạp xong" thuộc về súng cũ.
                    inp.FireAfterReload = false;
                }
                g.Slot = f.Slot;
                g.Weapon = f.WeaponId;
                g.Sight = f.Sight;
            }
            else if (now - g.LastShot > FireConst.MagResyncIdle) g.Mag = f.ServerMag;

            // 566–570: lần thay vừa xong thì đổi lượt hộp đạn kép; hết hạn mốc nạp thì xoá.
            if (g.DualPending != "" && g.ReloadUntil != 0 && now > g.ReloadUntil && !f.KitReloading)
            {
                g.DualFlip = g.DualFlip == g.DualPending ? "" : g.DualPending;
                g.DualPending = "";
            }
            if (!f.KitReloading && g.ReloadUntil != 0 && now > g.ReloadUntil + FireConst.ReloadExpireGrace) g.ReloadUntil = 0;

            // 572: đang nạp (bắn ngắt nạp từng viên thì coi như thôi nạp sau 500 ms, chờ server báo).
            bool reloading = (f.KitReloading && now - g.ReloadBreakAt > FireConst.ShellBreakGrace) || g.ReloadUntil > now;

            // 574–577: R bấm sớm thì nạp ngay khi cho phép; lệnh chỉ dùng một lần.
            if (inp.ReloadAt != 0 && now >= g.ReadyAt && !reloading)
            {
                inp.ReloadAt = 0;
                tryReload();
            }

            // 581: vừa ngừng chạy thì còn một nhịp chưa lên súng hẳn (RAISE_TIME).
            if (st.Sprinting) g.RaiseUntil = Math.Max(g.RaiseUntil, now + FireConst.RaiseTime);

            // 583–588: ngắm và tiến độ ngắm.
            bool wantAim = FireRules.WantAim(f.AimIntent, def != null, reloading, st.Sprinting, now, g.ReadyAt);
            st.Aiming = wantAim;
            st.AdsT = FireRules.AdsStep(def, st.AdsT, wantAim, f.Dt);

            // 610–626: hồi độ toả, rồi độ toả của phát này (chỉ khi có súng).
            s.Bloom = FireRules.BloomDecay(s.Bloom, f.Dt);
            if (def != null) s.Spread = FireRules.SpreadFor(def, st, f.AttSpread, s.Recoil.Shot, s.Bloom);

            // 666–667: bấm trong lúc nạp / vừa đổi súng vẫn được giữ trong BUFFER_INPUT ms.
            bool buffered = inp.PressedAt > 0 && now - inp.PressedAt <= FireConst.BufferInput;
            if (!inp.Held && !inp.Pressed && !buffered && !inp.FireAfterReload) return FireAction.None;
            // 670: đang chạy nước rút thì giữ nguyên lệnh bấm, không tiêu.
            if (st.Sprinting) return FireAction.None;

            // 671–677: lệnh chỉ dùng một lần. Không xoá thì cờ kẹt và súng tự bắn dù đã thả chuột.
            bool pressed = inp.Pressed || buffered || inp.FireAfterReload;
            double pressedAt = inp.PressedAt;
            inp.Pressed = false;
            inp.PressedAt = 0;
            inp.FireAfterReload = false;

            // 678: chưa rút xong súng thì bấm không tính (đã tiêu như TS).
            if (now < g.ReadyAt) return FireAction.None;
            if (def == null) return FireAction.None;
            // 697: súng bán tự chỉ bắn khi có bấm mới.
            if (!def.Auto && !pressed) return FireAction.None;

            // 699–708: nạp từng viên bị bấm cò thì thôi nạp và bắn ngay; đang nạp / hồi máu thì bấm chờ phát đầu.
            if (reloading && pressed && def.Shell > 0 && g.Mag > 0 && g.HealUntil <= now)
            {
                g.ReloadUntil = 0;
                g.ReloadBreakAt = now;
                shellBroke = true;
            }
            else if (reloading || g.HealUntil > now)
            {
                if (reloading && pressed) inp.FireAfterReload = true;
                return FireAction.None;
            }

            // 709–713: hết băng thì tiếng tạch (nếu bấm) và nạp lại.
            if (g.Mag <= 0)
            {
                tryReload();
                return pressed ? FireAction.DryFire : FireAction.None;
            }

            // 718–731: bắn theo lịch để RPM đúng ở mọi tần số khung hình.
            double rpm = FireRules.StreakRpm(def, now, s.Spin);
            if (rpm <= 0) return FireAction.None;
            double interval = FireRules.IntervalMs(rpm);
            if (now < g.NextShotAt)
            {
                // Bấm nhanh hơn nhịp súng: giữ cú bấm (trong BUFFER_INPUT) để bắn ngay khi tới nhịp.
                if (!def.Auto && pressed) inp.PressedAt = pressedAt != 0 ? pressedAt : now;
                return FireAction.None;
            }

            // fire() dòng 817, 823: mốc bắn và băng đạn trừ một viên.
            g.LastShot = now;
            g.Mag -= 1;
            FireRules.NoteStreakShot(def, now, s.Spin);
            // Phát kế cách phát này đúng một chu kỳ (không `max(next+interval, now)` cũ: sau nghỉ sẽ bắn thừa một phát).
            g.NextShotAt = Math.Max(g.NextShotAt, now) + interval;
            return FireAction.Fired;
        }
    }
}
