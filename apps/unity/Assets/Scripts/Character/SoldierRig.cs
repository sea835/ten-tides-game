using UnityEngine;

namespace TenTides.Character
{
    /// <summary>
    /// Tìm và giữ tham chiếu 16 xương chính (cùng xương Humanoid thêm) theo quy ước scripts/assets/soldier_rig.py cùng tư thế nghỉ ban đầu.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SoldierRig : MonoBehaviour
    {
        public static readonly string[] BoneNames =
        {
            "body",
            "hips",
            "torso",
            "head",
            "thigh_L",
            "shin_L",
            "foot_L",
            "thigh_R",
            "shin_R",
            "foot_R",
            "upper_L",
            "fore_L",
            "hand_L",
            "upper_R",
            "fore_R",
            "hand_R",
        };

        public const int BoneCount = 16;

        /// <summary>Xương Humanoid thêm (soldier_rig.py). Tuỳ chọn: prefab cũ thiếu vẫn chạy. Ngón: [tay trái/phải][ngón cái→út][đốt 1–3].</summary>
        public static readonly string[] ExtraBoneNames = BuildExtraNames();
        public const int FirstFinger = 10, FingerBones = 30;

        private static string[] BuildExtraNames()
        {
            var n = new System.Collections.Generic.List<string>
                { "pelvis", "spine1", "spine2", "neck", "clavicle_L", "clavicle_R", "twist_L", "twist_R", "toe_L", "toe_R" };
            foreach (string side in new[] { "L", "R" })
                foreach (string f in new[] { "thumb", "index", "middle", "ring", "pinky" })
                    for (int k = 1; k <= 3; k++) n.Add(f + k + "_" + side);
            return n.ToArray();
        }

        private readonly Transform[] _extra = new Transform[ExtraBoneNames.Length];
        private readonly Vector3[] _extraPos = new Vector3[ExtraBoneNames.Length];
        private readonly Quaternion[] _extraRot = new Quaternion[ExtraBoneNames.Length];

        /// <summary>Xương thêm theo chỉ số ExtraBoneNames; null nếu prefab không có.</summary>
        public Transform Extra(int index)
        {
            EnsureBound();
            return _extra[index];
        }

        public Quaternion ExtraRestRotation(int index) => _extraRot[index];
        /// <summary>Vị trí nghỉ của cha thân (so với body) và cha đầu (so với torso): SoldierAnimator đặt hai xương này theo khung cũ.</summary>
        public Vector3 TorsoParentOffset { get; private set; }
        public Vector3 HeadParentOffset { get; private set; }
        /// <summary>Tăng mỗi lần trả về tư thế nghỉ, để bộ nhớ đệm tư thế ngón tay biết mà ghi lại.</summary>
        public int RestEpoch { get; private set; }

        [SerializeField] private Transform body;
        [SerializeField] private Transform hips;
        [SerializeField] private Transform torso;
        [SerializeField] private Transform head;
        [SerializeField] private Transform thighL;
        [SerializeField] private Transform shinL;
        [SerializeField] private Transform footL;
        [SerializeField] private Transform thighR;
        [SerializeField] private Transform shinR;
        [SerializeField] private Transform footR;
        [SerializeField] private Transform upperL;
        [SerializeField] private Transform foreL;
        [SerializeField] private Transform handL;
        [SerializeField] private Transform upperR;
        [SerializeField] private Transform foreR;
        [SerializeField] private Transform handR;
        [SerializeField] private SkinnedMeshRenderer bodyRenderer;

        private readonly Transform[] _bones = new Transform[BoneCount];
        private readonly Vector3[] _restPositions = new Vector3[BoneCount];
        private readonly Quaternion[] _restRotations = new Quaternion[BoneCount];
        private bool _bound;

        public Transform Body => body;
        public Transform Hips => hips;
        public Transform Torso => torso;
        public Transform Head => head;
        public Transform ThighL => thighL;
        public Transform ShinL => shinL;
        public Transform FootL => footL;
        public Transform ThighR => thighR;
        public Transform ShinR => shinR;
        public Transform FootR => footR;
        public Transform UpperL => upperL;
        public Transform ForeL => foreL;
        public Transform HandL => handL;
        public Transform UpperR => upperR;
        public Transform ForeR => foreR;
        public Transform HandR => handR;
        public SkinnedMeshRenderer BodyRenderer => bodyRenderer;
        public bool IsBound => _bound;

        public bool AllBonesValid
        {
            get
            {
                EnsureBound();
                for (int i = 0; i < BoneCount; i++)
                {
                    if (_bones[i] == null) return false;
                }
                return true;
            }
        }

        private void Awake()
        {
            Bind();
        }

        public void EnsureBound()
        {
            if (!_bound)
            {
                Bind();
            }
        }

        public void Bind()
        {
            Transform[] allTransforms = GetComponentsInChildren<Transform>(true);

            body = ResolveBone(body, "body", allTransforms);
            hips = ResolveBone(hips, "hips", allTransforms);
            torso = ResolveBone(torso, "torso", allTransforms);
            head = ResolveBone(head, "head", allTransforms);
            thighL = ResolveBone(thighL, "thigh_L", allTransforms);
            shinL = ResolveBone(shinL, "shin_L", allTransforms);
            footL = ResolveBone(footL, "foot_L", allTransforms);
            thighR = ResolveBone(thighR, "thigh_R", allTransforms);
            shinR = ResolveBone(shinR, "shin_R", allTransforms);
            footR = ResolveBone(footR, "foot_R", allTransforms);
            upperL = ResolveBone(upperL, "upper_L", allTransforms);
            foreL = ResolveBone(foreL, "fore_L", allTransforms);
            handL = ResolveBone(handL, "hand_L", allTransforms);
            upperR = ResolveBone(upperR, "upper_R", allTransforms);
            foreR = ResolveBone(foreR, "fore_R", allTransforms);
            handR = ResolveBone(handR, "hand_R", allTransforms);

            if (bodyRenderer == null)
            {
                bodyRenderer = GetComponentInChildren<SkinnedMeshRenderer>(true);
            }

            _bones[0] = body;
            _bones[1] = hips;
            _bones[2] = torso;
            _bones[3] = head;
            _bones[4] = thighL;
            _bones[5] = shinL;
            _bones[6] = footL;
            _bones[7] = thighR;
            _bones[8] = shinR;
            _bones[9] = footR;
            _bones[10] = upperL;
            _bones[11] = foreL;
            _bones[12] = handL;
            _bones[13] = upperR;
            _bones[14] = foreR;
            _bones[15] = handR;

            for (int i = 0; i < BoneCount; i++)
            {
                Transform b = _bones[i];
                if (b != null)
                {
                    _restPositions[i] = b.localPosition;
                    _restRotations[i] = b.localRotation;
                }
            }

            for (int i = 0; i < ExtraBoneNames.Length; i++)
            {
                Transform b = ResolveBone(null, ExtraBoneNames[i], allTransforms);
                _extra[i] = b;
                if (b == null) continue;
                _extraPos[i] = b.localPosition;
                _extraRot[i] = b.localRotation;
            }
            if (body != null && torso != null) TorsoParentOffset = body.InverseTransformPoint(torso.parent.position);
            if (torso != null && head != null) HeadParentOffset = torso.InverseTransformPoint(head.parent.position);

            _bound = true;
        }

        public void ResetToRestPose()
        {
            EnsureBound();
            for (int i = 0; i < BoneCount; i++)
            {
                Transform b = _bones[i];
                if (b != null)
                {
                    b.localPosition = _restPositions[i];
                    b.localRotation = _restRotations[i];
                }
            }
            for (int i = 0; i < ExtraBoneNames.Length; i++)
            {
                if (_extra[i] == null) continue;
                _extra[i].localPosition = _extraPos[i];
                _extra[i].localRotation = _extraRot[i];
            }
            RestEpoch++;
        }

        public Transform GetBone(int index)
        {
            EnsureBound();
            return (index >= 0 && index < BoneCount) ? _bones[index] : null;
        }

        public Vector3 GetRestLocalPosition(int index)
        {
            EnsureBound();
            return (index >= 0 && index < BoneCount) ? _restPositions[index] : Vector3.zero;
        }

        public Quaternion GetRestLocalRotation(int index)
        {
            EnsureBound();
            return (index >= 0 && index < BoneCount) ? _restRotations[index] : Quaternion.identity;
        }

        private static Transform ResolveBone(Transform existing, string boneName, Transform[] allTransforms)
        {
            if (existing != null)
            {
                return existing;
            }

            for (int i = 0; i < allTransforms.Length; i++)
            {
                Transform t = allTransforms[i];
                if (t != null && t.name == boneName)
                {
                    return t;
                }
            }

            return null;
        }
    }
}
