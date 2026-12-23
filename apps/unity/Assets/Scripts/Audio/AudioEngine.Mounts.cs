using UnityEngine;

namespace TenTides.Audio
{
    /// <summary>
    /// Tiếng đại liên hạng nặng gắn trên xe trinh sát / thuyền / súng cửa trực thăng / ụ súng ("hmg", .50 / 12,7 mm). Trước đây phát bắn
    /// của mình không phát tiếng nào (server không gửi lại tin shot cho người bắn) còn người khác nghe như m249. Giờ: một khẩu riêng
    /// (mẫu thân 7,62 trầm đầy nhất + lớp thump nặng + lớp ùng hạ cao độ cứ hai phát một lần), theo đúng đường tầng gần / xa / vọng
    /// của <see cref="PlayGunshotLayered"/> nên khoảng cách và môi trường vẫn đúng. Gọi từ VehicleController, HeliController (mình bắn)
    /// và WeaponController.HandleRemoteShot (người khác bắn, w == "hmg").
    /// </summary>
    public sealed partial class AudioEngine
    {
        public const string MountWeaponId = "hmg";
        /// <summary>Sát thương giả cho bảng âm: kéo mức nặng lên tối đa (thump đầy, cao độ thấp hơn LMG).</summary>
        public const double MountSoundDamage = 110;
        public const float MountBoomHearing = 260f;

        private static readonly GunSampleChoice MountHmgChoice =
            new GunSampleChoice(MountWeaponId, "gun_762", "gun_762_156073", GunSampleTable.FarRifle, GunSampleTable.SupRifle);

        private int _mountShotCount;

        /// <summary>Bảng mẫu súng có xét súng gắn: "hmg" dùng mẫu riêng, còn lại như <see cref="GunSampleTable.For"/>.</summary>
        public static GunSampleChoice SampleChoiceFor(string weaponId, string cls)
            => weaponId == MountWeaponId ? MountHmgChoice : GunSampleTable.For(weaponId, cls);

        /// <summary>Một phát đại liên gắn. `isLocal`: mình bắn (không vị trí, kênh súng mình); không thì `position` là đầu nòng (Unity).</summary>
        public bool PlayMountGunshot(Vector3? position, bool isLocal)
        {
            EnsureInitialized();
            if (!isLocal && !position.HasValue) return false;
            bool ok = PlayGunshotLayered(MountWeaponId, isLocal ? null : position, isLocal, false, "lmg", MountSoundDamage);
            if (_bank == null || (++_mountShotCount & 1) != 0) return ok;

            AudioClip boom = _bank.PickNamed(MountHmgChoice.BodyGroup, MountHmgChoice.BodyClip);
            if (boom == null) return ok;
            float d = position.HasValue ? AudioMath.Distance3D(position.Value, ListenerPosition) : 0f;
            if (d >= MountBoomHearing) return ok;
            PlayClipInternal(boom, isLocal ? null : position, 0.4f, Bus.Weapons, 0.68f * VehRand(0.98f, 1.02f),
                isLocal ? VoicePriority.Self : VoicePriority.Combat, MountBoomHearing, VehSoundDelay(d, position.HasValue),
                useGunshotCurve: position.HasValue, useDistantCutoff: false, refDistance: 25f);
            return ok;
        }

        /// <summary>Nòng quá nhiệt kẹt: xì hơi + tiếng kim loại giãn.</summary>
        public bool PlayMountOverheat(Vector3? position)
        {
            bool a = PlaySample("smoke_hiss", position, 0.9f, Bus.Sfx, 0.9f, null, position.HasValue ? VoicePriority.Combat : VoicePriority.Self, 90f);
            PlaySample("impact_metal", position, 0.5f, Bus.Sfx, 0.6f, null, position.HasValue ? VoicePriority.Combat : VoicePriority.Self, 60f);
            return a;
        }

        /// <summary>Bóp cò lúc đang kẹt nhiệt: cạch khô (chỉ mình nghe).</summary>
        public bool PlayMountDryClick() => PlaySample("mech_dryfire", null, 0.5f, Bus.Weapons, 0.85f, null, VoicePriority.Self);
    }
}
