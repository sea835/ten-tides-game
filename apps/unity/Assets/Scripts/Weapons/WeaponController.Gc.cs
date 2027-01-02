using System;
using TenTides.Core.Fire;
using TenTides.Core.Protocol;
using TenTides.Core.Weapons;
using UnityEngine;

namespace TenTides.Weapons
{
    /// <summary>
    /// Phần chống cấp phát GC mỗi khung của WeaponController (wave M perf-gc2). Hai nguồn đo được trong GcSweep:
    /// (1) <c>Fitting.WithAttachments</c> dựng List + AttachmentStats mới (4 lần cấp phát) mà Update và LateUpdate gọi mỗi khung;
    /// (2) hàm cục bộ <c>TryDoReload</c> bắt 8 biến nên mỗi khung C# sinh một lớp closure + một delegate (2 lần cấp phát) chỉ để truyền cho FireTrigger.Frame.
    /// Kết quả của (1) chỉ phụ thuộc (súng, danh sách phụ kiện, bảng súng) nên nhớ lại lần gần nhất; (2) dùng một delegate dựng một lần
    /// và các biến đọc từ trường <c>_rl*</c> được gán trước khi gọi.
    /// </summary>
    public sealed partial class WeaponController
    {
        private WeaponDef _fitDef;
        private string _fitAtts;
        private WeaponCatalog _fitCatalog;
        private AttachmentStats _fitStats;

        /// <summary>
        /// Giống <c>Fitting.WithAttachments(def, atts, catalog)</c> nhưng trả lại cùng một đối tượng khi (súng, phụ kiện, bảng) không đổi.
        /// Không đối tượng nào trong Weapons/ ghi vào AttachmentStats nhận được (chỉ đọc), nên dùng chung an toàn.
        /// </summary>
        private AttachmentStats FittedStats(WeaponDef def, string atts)
        {
            if (def == null) return null;
            atts = atts ?? "";
            WeaponCatalog catalog = _tables.Catalog;
            if (_fitStats != null && ReferenceEquals(_fitDef, def) && ReferenceEquals(_fitCatalog, catalog) && string.Equals(_fitAtts, atts, StringComparison.Ordinal))
            {
                return _fitStats;
            }

            _fitDef = def;
            _fitCatalog = catalog;
            _fitAtts = atts;
            _fitStats = Fitting.WithAttachments(def, atts, catalog);
            return _fitStats;
        }

        // Ngữ cảnh nạp đạn của khung hiện tại (thay cho các biến closure của hàm cục bộ cũ).
        private WeaponDef _rlDef;
        private AttachmentStats _rlEff;
        private string _rlSlot;
        private int _rlServerMag;
        private int _rlReserve;
        private double _rlNowMs;
        private bool _rlConnected;
        private Func<bool> _tryReloadFn;

        /// <summary>Delegate nạp đạn dựng một lần, đọc ngữ cảnh từ <c>_rl*</c>.</summary>
        private Func<bool> TryReloadDelegate => _tryReloadFn ?? (_tryReloadFn = TryDoReloadCtx);

        private void SetReloadContext(WeaponDef def, AttachmentStats eff, string slot, int serverMag, int reserve, double nowMs, bool connected)
        {
            _rlDef = def;
            _rlEff = eff;
            _rlSlot = slot;
            _rlServerMag = serverMag;
            _rlReserve = reserve;
            _rlNowMs = nowMs;
            _rlConnected = connected;
        }

        private bool TryDoReloadCtx()
        {
            WeaponDef def = _rlDef;
            AttachmentStats eff = _rlEff;
            if (def == null || eff == null) return false;
            bool ok = FireTrigger.TryReload(_fireState, _rlSlot, def, eff, _rlServerMag, _rlReserve, _rlNowMs);
            if (ok)
            {
                WoundScaleReload(_rlNowMs); // WeaponController.Wounds.cs
                StartReloadAudio(def, eff); // AUD-GUNS: nạp đạn theo pha (WeaponController.Audio.cs)
                if (_rlConnected)
                {
                    netClient.Room?.Send(MessageNames.Reload);
                }
                else
                {
                    int need = eff.Mag - _offlineMag;
                    int take = Mathf.Min(need, _offlineReserve);
                    _offlineMag += take;
                    _offlineReserve -= take;
                }
            }
            return ok;
        }
    }
}
