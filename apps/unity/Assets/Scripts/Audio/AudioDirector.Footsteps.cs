using TenTides.Audio.Footsteps;
using UnityEngine;

namespace TenTides.Audio
{
    /// <summary>Gắn bước chân của bản thân (PlayerFootsteps) lúc chạy, không phải sửa cảnh. Hook: <c>AttachFootsteps();</c> cuối Awake.</summary>
    public sealed partial class AudioDirector
    {
        private void AttachFootsteps()
        {
            if (GetComponent<PlayerFootsteps>() == null)
            {
                gameObject.AddComponent<PlayerFootsteps>();
            }
        }
    }
}
