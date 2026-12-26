using System.Linq;
using TenTides.Character;
using UnityEditor;
using UnityEngine;

namespace TenTides.EditorTools.Anim
{
    public static class SoldierClipBuild
    {
        public const string LibraryPath = SoldierClipImport.Dir + "SoldierClipLibrary.asset";

        [MenuItem("Ten Tides/Animations/Build Soldier Clip Library")]
        public static void Run()
        {
            const ImportAssetOptions force = ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport;
            AssetDatabase.Refresh();
            // Avatar phải có trước để các clip chép theo.
            AssetDatabase.ImportAsset(SoldierClipImport.AvatarPath, force);
            var avatar = AssetDatabase.LoadAssetAtPath<Avatar>(SoldierClipImport.AvatarPath);
            if (avatar == null || !avatar.isValid || !avatar.isHuman)
                throw new System.Exception("Exception: avatar Humanoid không hợp lệ: " + SoldierClipImport.AvatarPath);

            var lib = AssetDatabase.LoadAssetAtPath<SoldierClipLibrary>(LibraryPath);
            if (lib == null)
            {
                lib = ScriptableObject.CreateInstance<SoldierClipLibrary>();
                AssetDatabase.CreateAsset(lib, LibraryPath);
            }
            lib.avatar = avatar;
            lib.clips.Clear();
            foreach (var meta in SoldierClipImport.ReadManifest().clips)
            {
                var path = SoldierClipImport.Dir + meta.file + ".fbx";
                AssetDatabase.ImportAsset(path, force);
                var clip = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().FirstOrDefault(c => !c.name.StartsWith("__preview"));
                if (clip == null) throw new System.Exception("Exception: không có clip trong " + path);
                lib.clips.Add(new SoldierClipLibrary.Entry
                {
                    name = meta.file, clip = clip, loop = meta.loop, velocity = new Vector2(meta.vx, meta.vz),
                    kind = (SoldierClipKind)System.Enum.Parse(typeof(SoldierClipKind), meta.kind),
                });
            }
            EditorUtility.SetDirty(lib);
            AssetDatabase.SaveAssets();
            Debug.Log("SoldierClipLibrary: " + lib.clips.Count + " clip");
        }
    }
}
