using UnityEditor;
using UnityEngine;

namespace TenTides.EditorTools.Anim
{
    /// <summary>Thiết lập nhập cho FBX clip lính (chỉ thư mục này): Humanoid dùng chung một avatar, mọi chuyển động gốc nướng vào tư thế.</summary>
    public sealed class SoldierClipImport : AssetPostprocessor
    {
        public const string Dir = "Assets/Animations/Soldier/";
        public const string AvatarPath = Dir + "soldier_rest_pose.fbx";

        [System.Serializable] public sealed class Meta { public string file, source, kind; public bool loop; public float vx, vz, length; }
        [System.Serializable] public sealed class Manifest { public Meta[] clips; }

        public static Manifest ReadManifest() => JsonUtility.FromJson<Manifest>(System.IO.File.ReadAllText(Dir + "clips.json"));

        public override uint GetVersion() => 1;

        bool Ours => assetPath.StartsWith(Dir) && assetPath.EndsWith(".fbx");

        void OnPreprocessModel()
        {
            if (!Ours) return;
            var m = (ModelImporter)assetImporter;
            m.animationType = ModelImporterAnimationType.Human;
            m.materialImportMode = ModelImporterMaterialImportMode.None;
            m.importCameras = m.importLights = m.importBlendShapes = false;
            m.animationCompression = ModelImporterAnimationCompression.Optimal;
            m.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            if (assetPath == AvatarPath) { m.importAnimation = false; return; }
            context.DependsOnArtifact(AvatarPath);
            var avatar = AssetDatabase.LoadAssetAtPath<Avatar>(AvatarPath);
            if (avatar == null) return;
            m.avatarSetup = ModelImporterAvatarSetup.CopyFromOther;
            m.sourceAvatar = avatar;
        }

        void OnPreprocessAnimation()
        {
            if (!Ours || assetPath == AvatarPath) return;
            var m = (ModelImporter)assetImporter;
            var file = System.IO.Path.GetFileNameWithoutExtension(assetPath);
            var meta = System.Array.Find(ReadManifest().clips, c => c.file == file);
            var clips = m.defaultClipAnimations;
            if (meta == null || clips.Length == 0) return;
            var c0 = clips[0];
            c0.name = file;
            c0.loopTime = meta.loop;
            // Di chuyển do mạng quyết định: clip không được đẩy transform; giữ nguyên XZ/Y/hướng như mocap.
            c0.lockRootRotation = c0.lockRootHeightY = c0.lockRootPositionXZ = true;
            c0.keepOriginalOrientation = c0.keepOriginalPositionY = c0.keepOriginalPositionXZ = true;
            m.clipAnimations = new[] { c0 };
        }
    }
}
