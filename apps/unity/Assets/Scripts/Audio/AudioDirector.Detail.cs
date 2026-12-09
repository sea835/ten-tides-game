using TenTides.Audio.Detail;
using UnityEngine;

namespace TenTides.Audio
{
    /// <summary>Phần chi tiết chiến trường của AudioDirector (B-AUD-8): gắn bộ theo dõi state phát tiếng chi tiết.</summary>
    public sealed partial class AudioDirector
    {
        private DetailSfxDriver _detailDriver;

        /// <summary>Gắn (một lần) <see cref="DetailSfxDriver"/> cùng đối tượng, nối với engine và NetClient của director.</summary>
        private void AttachDetailDriver()
        {
            if (audioEngine == null || netClient == null) return;
            if (_detailDriver == null)
            {
                _detailDriver = GetComponent<DetailSfxDriver>();
                if (_detailDriver == null) _detailDriver = gameObject.AddComponent<DetailSfxDriver>();
            }

            _detailDriver.Bind(audioEngine, netClient);
        }
    }
}
