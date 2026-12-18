using System;
using TenTides.Net;
using TenTides.Net.Schema;

namespace TenTides.Weapons
{
    /// <summary>
    /// Đồng bộ màu tay áo góc 1 (<see cref="WeaponViewModel.SetSleeveKey"/>) theo trang phục của người chơi trên server
    /// (<c>PlayerState.kit.outfit</c> / <c>team</c>). Đọc tối đa mỗi 0,5 s, chỉ cập nhật khi khoá đổi; ngoại tuyến hoặc chưa
    /// có state dùng <c>"blue"</c>. Hook trong WeaponController.cs: <see cref="TickOutfitSleeves"/> trong Update.
    /// </summary>
    public sealed partial class WeaponController
    {
        private const double OutfitPollIntervalSec = 0.5;

        private double _nextOutfitPollSec;
        private string _lastSleeveKey;

        private void TickOutfitSleeves(double nowMs)
        {
            if (viewModel == null) return;

            double nowSec = nowMs / 1000.0;
            if (nowSec < _nextOutfitPollSec) return;
            _nextOutfitPollSec = nowSec + OutfitPollIntervalSec;

            string key = ResolveSleeveKey();
            if (string.Equals(key, _lastSleeveKey, StringComparison.Ordinal)) return;

            _lastSleeveKey = key;
            viewModel.SetSleeveKey(key);
        }

        private string ResolveSleeveKey()
        {
            if (netClient != null && netClient.TryGetMyServerPlayer(out PlayerState me) && me != null)
            {
                return OutfitLook.SuitKey(me.team, me.kit?.outfit);
            }

            return "blue";
        }
    }
}
