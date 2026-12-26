using System.Collections.Generic;
using System.Linq;
using TenTides.Character;
using UnityEditor;
using UnityEngine;

namespace TenTides.EditorTools.Shots
{
    /// <summary>
    /// Đưa bộ xương của soldier.glb vào Soldier.prefab (giữ guid, vật liệu, đồ mang: chỉ thêm/đổi cha xương, gán lại lưới) rồi
    /// dựng Avatar Humanoid: <c>unity_exec.sh $PWD TenTides.EditorTools.Shots.SoldierRigBake.Bake</c>. Chạy lại được.
    /// </summary>
    public static class SoldierRigBake
    {
        private const string PrefabPath = "Assets/Prefabs/Soldier.prefab";
        private const string GlbPath = "Assets/Models/Soldier/soldier.glb";
        public const string AvatarPath = "Assets/Models/Soldier/SoldierAvatar.asset";

        public static void Bake()
        {
            AssetDatabase.ImportAsset(GlbPath, ImportAssetOptions.ForceUpdate);
            var glb = AssetDatabase.LoadAssetAtPath<GameObject>(GlbPath);
            var source = glb.GetComponentInChildren<SkinnedMeshRenderer>(true);
            var gBody = glb.GetComponentsInChildren<Transform>(true).First(t => t.name == "body");

            GameObject root = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                var map = new Dictionary<string, Transform>();
                foreach (Transform t in root.GetComponentsInChildren<Transform>(true)) map[t.name] = t;
                Sync(gBody, root.transform, map);
                SkinnedMeshRenderer smr = root.GetComponent<SoldierRig>().BodyRenderer;
                smr.sharedMesh = source.sharedMesh;
                smr.bones = source.bones.Select(b => map[b.name]).ToArray();
                smr.rootBone = map["body"];
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                BuildAvatar(root, map); // đổi tư thế sang chữ T sau khi đã lưu prefab
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
            AssetDatabase.SaveAssets();
        }

        private static void Sync(Transform source, Transform parent, Dictionary<string, Transform> map)
        {
            if (!map.TryGetValue(source.name, out Transform t))
            {
                t = new GameObject(source.name) { layer = parent.gameObject.layer }.transform;
                map[source.name] = t;
            }
            t.SetParent(parent, false);
            t.localPosition = source.localPosition;
            t.localRotation = source.localRotation;
            t.localScale = source.localScale;
            foreach (Transform child in source) Sync(child, t, map);
        }

        private static void BuildAvatar(GameObject root, Dictionary<string, Transform> map)
        {
            var human = new List<HumanBone>();
            void Map(string humanName, string bone)
            {
                var h = new HumanBone { humanName = humanName, boneName = bone };
                h.limit.useDefaultValues = true;
                human.Add(h);
            }
            Map("Hips", "pelvis"); Map("Spine", "torso"); Map("Chest", "spine1"); Map("UpperChest", "spine2");
            Map("Neck", "neck"); Map("Head", "head");
            string[] fingers = { "Thumb", "Index", "Middle", "Ring", "Little" }, bones = { "thumb", "index", "middle", "ring", "pinky" };
            string[] joints = { "Proximal", "Intermediate", "Distal" };
            foreach ((string side, string s) in new[] { ("Left", "L"), ("Right", "R") })
            {
                Map(side + "Shoulder", "clavicle_" + s);
                Map(side + "UpperArm", "upper_" + s);
                Map(side + "LowerArm", "fore_" + s);
                Map(side + "Hand", "hand_" + s);
                Map(side + "UpperLeg", "thigh_" + s);
                Map(side + "LowerLeg", "shin_" + s);
                Map(side + "Foot", "foot_" + s);
                Map(side + "Toes", "toe_" + s);
                for (int f = 0; f < 5; f++)
                    for (int k = 0; k < 3; k++)
                        Map($"{side} {fingers[f]} {joints[k]}", $"{bones[f]}{k + 1}_{s}");
            }

            // Unity cần tư thế chữ T làm mốc: chỉ xoay trong mô tả avatar, prefab vẫn giữ tư thế tay xuôi.
            foreach (string s in new[] { "L", "R" })
            {
                Transform upper = map["upper_" + s], fore = map["fore_" + s], hand = map["hand_" + s];
                Vector3 side = root.transform.right * Mathf.Sign(root.transform.InverseTransformPoint(upper.position).x);
                upper.rotation = Quaternion.FromToRotation(fore.position - upper.position, side) * upper.rotation;
                fore.rotation = Quaternion.FromToRotation(hand.position - fore.position, side) * fore.rotation;
                hand.rotation = Quaternion.FromToRotation(map["middle1_" + s].position - hand.position, side) * hand.rotation;
            }

            var description = new HumanDescription
            {
                human = human.ToArray(),
                skeleton = root.GetComponentsInChildren<Transform>(true)
                    .Select(t => new SkeletonBone { name = t.name, position = t.localPosition, rotation = t.localRotation, scale = t.localScale })
                    .ToArray(),
                upperArmTwist = 0.5f, lowerArmTwist = 0.5f, upperLegTwist = 0.5f, lowerLegTwist = 0.5f,
                armStretch = 0.05f, legStretch = 0.05f,
            };
            Avatar avatar = AvatarBuilder.BuildHumanAvatar(root, description);
            avatar.name = "SoldierAvatar";
            if (!avatar.isValid || !avatar.isHuman) throw new System.InvalidOperationException("Avatar lính không hợp lệ");
            var existing = AssetDatabase.LoadAssetAtPath<Avatar>(AvatarPath);
            if (existing != null) EditorUtility.CopySerialized(avatar, existing);
            else AssetDatabase.CreateAsset(avatar, AvatarPath);
            Debug.Log($"[SoldierRigBake] avatar valid={avatar.isValid} human={avatar.isHuman}");
        }
    }
}
