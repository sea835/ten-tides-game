// Phần thuần của client trực thăng và phòng không (không UnityEngine): ánh xạ phím thành cần lái, vị trí camera đuổi,
// chọn mục tiêu IGLA theo tâm ngắm, tiến độ khoá, chữ cảnh báo. TS: apps/client/src/game/battle/Heli.tsx 231 (wrap),
// 503-516 (cần lái từ phím, tự quay theo camera), 548-553 (camera), AirDefense.tsx 24-96 (chọn mục tiêu, khoá),
// HeliHud.tsx 9 (ALERT_TEXT), 55 (chỉ số cảnh báo). Render, âm thanh, Rapier không port.
using System;
using System.Collections.Generic;
using TenTides.Core.Combat;
using TenTides.Core.MapGen;
using TenTides.Core.Vehicles;

namespace TenTides.Core.Air
{
    /// <summary>Trạng thái phím của phi công (đã lọc: đang gõ chữ thì tất cả false).</summary>
    public readonly struct HeliKeys
    {
        public readonly bool W, A, S, D, Q, E, Space, Shift, Ctrl, Alt;
        public HeliKeys(bool w, bool a, bool s, bool d, bool q, bool e, bool space, bool shift, bool ctrl, bool alt)
        {
            W = w; A = a; S = s; D = d; Q = q; E = e; Space = space; Shift = shift; Ctrl = ctrl; Alt = alt;
        }
    }

    public static class AirClient
    {
        /// <summary>Chữ cảnh báo theo mức alert 0–3 (HeliHud.tsx:9). Mức ngoài khoảng: chuỗi rỗng (TS: ?? "").</summary>
        public static readonly string[] AlertText =
        {
            "",
            "⚠ ĐANG BỊ NGẮM KHOÁ",
            "⚠ ĐÃ BỊ KHOÁ MỤC TIÊU — THẢ PHÁO SÁNG (X)",
            "🚀 TÊN LỬA ĐANG BAY TỚI — THẢ PHÁO SÁNG (X)!",
        };

        public static string AlertLabel(int alert) => alert >= 0 && alert < AlertText.Length ? AlertText[alert] : "";

        private static double Wrap(double d) => Math.Atan2(Math.Sin(d), Math.Cos(d));
        private static double Clamp(double v, double a, double b) => Math.Max(a, Math.Min(b, v));

        /// <summary>
        /// Cần lái từ phím (Heli.tsx 503-516): A/D quay, không bấm thì thân tự quay đầu về hướng camera (trừ khi giữ Alt);
        /// W/S chúc, Q/E nghiêng, Space lên, Shift/Ctrl xuống. `viewYaw` là góc nhìn của camera, `rotY` hướng mũi.
        /// </summary>
        public static HeliInput ControlsFromKeys(HeliKeys k, double viewYaw, double rotY)
        {
            double yaw = (k.D ? 1 : 0) - (k.A ? 1 : 0);
            if (yaw == 0 && !k.Alt)
            {
                double diff = Wrap(viewYaw + Math.PI - rotY);
                if (Math.Abs(diff) > 0.02 && Math.Abs(diff) < 2.4) yaw = Clamp(-diff * 2.2, -1, 1);
            }
            return new HeliInput(
                (k.W ? 1 : 0) - (k.S ? 1 : 0),
                yaw,
                (k.E ? 1 : 0) - (k.Q ? 1 : 0),
                (k.Space ? 1 : 0) - Math.Max(k.Shift ? 1 : 0, k.Ctrl ? 1 : 0));
        }

        /// <summary>
        /// Camera đuổi phía sau trực thăng (Heli.tsx 548-553): tâm là trên thân 2,4 m (phi công) hay vai súng (xạ thủ), lùi
        /// dist theo góc nhìn, không chui xuống đất (mặt đất + 0,5 m). Trả vị trí camera.
        /// </summary>
        public static V3 ChaseCamera(VehicleMap map, V3 target, double viewYaw, double viewPitch, double dist)
        {
            double horizontal = Math.Cos(viewPitch) * dist;
            double x = target.X + Math.Sin(viewYaw) * horizontal;
            double y = target.Y + Math.Sin(viewPitch) * dist;
            double z = target.Z + Math.Cos(viewYaw) * horizontal;
            double floor = Math.Max(map.World.HeightAt(x, z), 0) + 0.5;
            if (y < floor) y = floor;
            return new V3(x, y, z);
        }

        /// <summary>Tiến độ khoá trên HUD 0–1 (AirDefense.tsx:91).</summary>
        public static double LockProgress(LockState lk) => lk == null ? 0 : Math.Min(1, lk.Held / IglaLock.Time);

        /// <summary>Đã khoá chín và đang giữ (AirDefense.tsx:80).</summary>
        public static bool LockedNow(LockState lk, double now) => MissileMath.LockReady(lk, now) && lk.Held >= IglaLock.Time;

        /// <summary>
        /// Chọn mục tiêu IGLA theo tâm ngắm (AirDefense.tsx:44-65): trực thăng / máy bay địch còn sống, bay đủ cao, trong [2, Range] m,
        /// nằm trong nón Cone quanh hướng nhìn, không bị đồi / nhà che (dò tia). Lấy cái gần tâm nhất. Trả id hay rỗng.
        /// </summary>
        public static string PickTarget(VehicleMap map, V3 cam, V3 fwd, IReadOnlyList<AirVehicle> vehicles, bool solo, string myTeam)
        {
            string best = "";
            double bestCos = Math.Cos(IglaLock.Cone);
            foreach (var v in vehicles)
            {
                if ((v.Kind != "heli" && v.Kind != "jet") || v.Hp <= 0) continue;
                if (!solo && myTeam != "" && v.Team == myTeam) continue;
                if (v.Y - HeliFlight.Ground(map, v.X, v.Z) < IglaLock.MinAlt) continue;
                double px = v.X - cam.X, py = v.Y + (v.Kind == "jet" ? 1.0 : 1.2) - cam.Y, pz = v.Z - cam.Z;
                double dist = JsMath.Hypot(px, py, pz);
                if (dist > IglaLock.Range || dist < 2) continue;
                double cos = (px * fwd.X + py * fwd.Y + pz * fwd.Z) / dist;
                if (cos < bestCos) continue;
                var d = new V3(px / dist, py / dist, pz / dist);
                double reach = dist - 3;
                if (VehicleRays.RaycastTerrain(map.World, cam, d, reach) < reach || Boxes.RaycastBoxes(map.Index, cam, d, reach, true) < reach) continue;
                best = v.Id;
                bestCos = cos;
            }
            return best;
        }
    }
}
