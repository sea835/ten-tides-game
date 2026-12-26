using System;
using System.Collections.Generic;
using UnityEngine;

namespace TenTides.Character
{
    public enum SoldierClipKind { Idle, Move, Sprint, CrouchIdle, CrouchMove, ProneIdle, ProneMove, GetUp, JumpStart, Fall, Land, Hit, Death, Fire, Reload, Throw }

    /// <summary>Kho clip mocap Humanoid của lính; dựng bằng SoldierClipBuild từ Assets/Animations/Soldier. SoldierGaitBake lấy mẫu clip di chuyển từ đây cho SoldierAnimator.</summary>
    public sealed class SoldierClipLibrary : ScriptableObject
    {
        [Serializable]
        public sealed class Entry
        {
            public string name;
            public SoldierClipKind kind;
            public AnimationClip clip;
            public bool loop;
            /// <summary>Vận tốc gốc của mocap (x = sang phải, y = tới), m/s; dùng để khớp tốc độ phát với tốc độ chạy.</summary>
            public Vector2 velocity;
            public float Speed => velocity.magnitude;
        }

        public Avatar avatar;
        public List<Entry> clips = new List<Entry>();
    }
}
