// Cổng dùng khí tài chung (apps/server/src/battle/gadgets.ts: trigger, consume, ready, hasCharge; dòng 136–195) và các
// số của máy mình (gadgetFrame, client gadgets.ts). Hàm thuần: lớp gọi giữ readyAt và số lượt.
using System;
using TenTides.Core.Protocol;

namespace TenTides.Core.Gadgets
{
    public static class GadgetGate
    {
        /// <summary>Chế độ có lớp lính (chiến trường hay Đồng đội): sinh tồn solo thì không (gadgets.ts enabled, dòng 97).</summary>
        public static bool Enabled(string battleMode) => battleMode == "war" || battleMode == "squad";

        /// <summary>Còn lượt không; khí tài không tính lượt (charges 0) thì luôn còn (hasCharge, dòng 136–138).</summary>
        public static bool HasCharge(int charges, int left) => charges == 0 || left > 0;

        /// <summary>Lượt sau một lần dùng: không tính lượt thì giữ nguyên (consume, dòng 148–156).</summary>
        public static int Consume(int charges, int left) => charges == 0 ? left : Math.Max(0, left - 1);

        /// <summary>
        /// Cho phép kích hoạt (trigger, dòng 185–195): còn sống, đi bộ, đang trận, đúng khí tài đang cầm, còn lượt, hết
        /// thời gian chờ (now ≥ readyAt, ms).
        /// </summary>
        public static bool CanTrigger(bool alive, bool inVehicle, bool fighting, bool holdsThisGadget, bool hasCharge, double nowMs, double readyAtMs) =>
            alive && !inVehicle && fighting && holdsThisGadget && hasCharge && !(nowMs < readyAtMs);

        /// <summary>Server đặt thời gian chờ còn 90% (gadgets.ts dòng 193): ms khi dùng lại được.</summary>
        public static double ServerReadyAt(double nowMs, double cooldownSeconds) => nowMs + cooldownSeconds * 1000 * GadgetConst.ServerCooldownFactor;

        /// <summary>Máy mình đặt thời gian chờ đủ 100% (client gadgets.ts dòng 160: gadgetFx.readyAt = now + cooldown·1000).</summary>
        public static double ClientReadyAt(double nowMs, double cooldownSeconds) => nowMs + cooldownSeconds * 1000;

        /// <summary>Khí tài chuột trái cần cầm bấm; ô nào khớp (gadgetOf). Trả về ô 1, ô 2 hoặc 0 nếu không khớp.</summary>
        public static int SlotOf(string cls, string use)
        {
            if (ClassCatalog.GadgetIn(cls, "gadget1") == use) return 1;
            if (ClassCatalog.GadgetIn(cls, "gadget2") == use) return 2;
            return 0;
        }

        /// <summary>Thông điệp gửi server khi dùng khí tài (gadgetFrame → GadgetMessage).</summary>
        public static GadgetMessage Message(string use, double[] o = null, double[] d = null, string target = null) =>
            new GadgetMessage { use = use, o = o, d = d, target = target };
    }
}
