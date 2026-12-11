// Bộ đàm trên máy mình: chữ câu, bảng tin (giữ 4 dòng cũ), vòng khẩu lệnh (chọn ô 8 câu theo chuột).
// TS: apps/client/src/game/battle/comms.ts dòng 157–172 (radioText, pushRadio, pruneRadio), CommsHud.tsx dòng 59–78.
using System;
using System.Collections.Generic;
using TenTides.Core.Protocol;

namespace TenTides.Core.Comms
{
    public sealed class RadioFeedEntry
    {
        public int Key;
        public double At;
        public string Name = "";
        public string Text = "";
        public bool Mine;
    }

    public sealed class RadioFeed
    {
        public readonly List<RadioFeedEntry> Entries = new List<RadioFeedEntry>();
        private int _seq;

        /// <summary>
        /// pushRadio (comms.ts dòng 162–165): giữ 4 dòng cũ nhất còn lại rồi thêm dòng mới (tối đa 5 dòng).
        /// </summary>
        public void Push(RadioBroadcast m, string me, double now)
        {
            int from = Math.Max(0, Entries.Count - CommsRules.RadioFeedKeep);
            var keep = Entries.GetRange(from, Entries.Count - from);
            keep.Add(new RadioFeedEntry { Key = ++_seq, At = now, Name = m.name, Text = RadioRules.Text(m), Mine = m.from == me });
            Entries.Clear();
            Entries.AddRange(keep);
        }

        /// <summary>pruneRadio (comms.ts dòng 167–172): bỏ các dòng cũ hơn `ms`; không đổi gì nếu dòng đầu còn mới.</summary>
        public void Prune(double now, double ms)
        {
            if (Entries.Count == 0 || now - Entries[0].At < ms) return;
            // Vòng for thay RemoveAll(lambda): lambda bắt now/ms nên C# cấp phát closure ngay đầu hàm, kể cả khi thoát sớm ở trên (mỗi khung 1 lần).
            // Gom các dòng còn mới về đầu theo đúng thứ tự cũ rồi cắt đuôi.
            int write = 0;
            for (int read = 0; read < Entries.Count; read++)
            {
                RadioFeedEntry e = Entries[read];
                if (now - e.At < ms)
                {
                    if (write != read) Entries[write] = e;
                    write++;
                }
            }

            if (write < Entries.Count) Entries.RemoveRange(write, Entries.Count - write);
        }
    }

    public static class RadioRules
    {
        /// <summary>radioText (comms.ts dòng 157–160): chữ câu, thêm tên cứ điểm nếu có.</summary>
        public static string Text(RadioBroadcast m)
        {
            string b = CommsRules.RadioText[m.line];
            return string.IsNullOrEmpty(m.flag) ? b : b + " " + m.flag;
        }

        /// <summary>
        /// Vòng khẩu lệnh trên máy mình (CommsHud.tsx dòng 68–73): chuột đi quá WheelDead thì chọn ô theo góc; trong vùng chết
        /// thì giữ ô cũ (khác với vòng dấu, nơi vùng chết trả −1). `pick` là ô đang chọn trước đó.
        /// </summary>
        public static int WheelPick(double dx, double dy, int pick)
        {
            if (JsMath.Hypot(dx, dy) <= CommsRules.WheelDead) return pick;
            int n = CommsRules.RadioWheel.Length;
            double a = Math.Atan2(dx, -dy);
            return (int)(((JsMath.Round(a / ((Math.PI * 2) / n)) % n) + n) % n);
        }

        /// <summary>Kẹp chuột trong vòng chọn trong bán kính LookClamp (CommsHud.tsx dòng 61–66; CommsWorld.tsx dòng 197–203).</summary>
        public static (double Dx, double Dy) ClampLook(double dx, double dy)
        {
            double r = JsMath.Hypot(dx, dy);
            if (r > CommsRules.LookClamp)
            {
                double k = CommsRules.LookClamp / r; // đúng thứ tự phép tính của TS: dx *= 120 / r
                return (dx * k, dy * k);
            }
            return (dx, dy);
        }
    }
}
