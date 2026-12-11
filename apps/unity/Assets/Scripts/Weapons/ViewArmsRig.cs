using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace TenTides.Weapons
{
    /// <summary>
    /// Dựng và đặt tư thế hai cánh tay soldier_arms.glb (cẳng tay, bàn tay, 15 xương ngón mỗi bên)
    /// bám vào súng và chỗ đỡ tay trái theo apps/client/src/game/battle/viewArms.tsx.
    /// </summary>
    public sealed class ViewArmsRig
    {
        public readonly struct ArmPose
        {
            public readonly Vector3 Wrist;
            public readonly Vector3 Elbow;
            public readonly Vector3 Axis;
            public readonly Vector3 Palm;

            public ArmPose(Vector3 wrist, Vector3 elbow, Vector3 axis, Vector3 palm)
            {
                Wrist = wrist;
                Elbow = elbow;
                Axis = axis;
                Palm = palm;
            }
        }

        public readonly struct FingerCurl
        {
            public readonly float A0, A1, A2;
            public FingerCurl(float a0, float a1, float a2) { A0 = a0; A1 = a1; A2 = a2; }
        }

        public sealed class Grip
        {
            public FingerCurl Thumb;
            public FingerCurl Index;
            public FingerCurl Middle;
            public FingerCurl Ring;
            public FingerCurl Pinky;
        }

        public readonly struct ArmSpec
        {
            public readonly ArmPose Pose;
            public readonly Grip Grip;
            public ArmSpec(ArmPose pose, Grip grip) { Pose = pose; Grip = grip; }
        }

        private static readonly string[] Fingers = { "thumb", "index", "middle", "ring", "pinky" };

        public static readonly Grip GripTrigger = new Grip
        {
            Thumb = new FingerCurl(-35f, 25f, 25f),
            Index = new FingerCurl(12f, 22f, 12f),
            Middle = new FingerCurl(62f, 72f, 40f),
            Ring = new FingerCurl(66f, 74f, 40f),
            Pinky = new FingerCurl(70f, 72f, 38f),
        };

        public static readonly Grip GripPistolTrigger = new Grip
        {
            Thumb = new FingerCurl(-38f, 28f, 25f),
            Index = new FingerCurl(14f, 24f, 12f),
            Middle = new FingerCurl(68f, 78f, 44f),
            Ring = new FingerCurl(72f, 80f, 44f),
            Pinky = new FingerCurl(75f, 78f, 40f),
        };

        public static readonly Grip GripSupport = new Grip
        {
            Thumb = new FingerCurl(-20f, 10f, 10f),
            Index = new FingerCurl(38f, 42f, 22f),
            Middle = new FingerCurl(44f, 48f, 26f),
            Ring = new FingerCurl(48f, 50f, 26f),
            Pinky = new FingerCurl(52f, 50f, 26f),
        };

        public static readonly Grip GripSupportWide = new Grip
        {
            Thumb = new FingerCurl(-12f, 6f, 6f),
            Index = new FingerCurl(28f, 32f, 16f),
            Middle = new FingerCurl(34f, 38f, 18f),
            Ring = new FingerCurl(38f, 40f, 18f),
            Pinky = new FingerCurl(42f, 40f, 18f),
        };

        public static readonly Grip GripVgrip = new Grip
        {
            Thumb = new FingerCurl(-40f, 25f, 20f),
            Index = new FingerCurl(58f, 68f, 40f),
            Middle = new FingerCurl(62f, 72f, 40f),
            Ring = new FingerCurl(66f, 74f, 40f),
            Pinky = new FingerCurl(70f, 72f, 38f),
        };

        public static readonly Grip GripAgrip = new Grip
        {
            Thumb = new FingerCurl(-25f, 15f, 10f),
            Index = new FingerCurl(30f, 35f, 20f),
            Middle = new FingerCurl(35f, 40f, 22f),
            Ring = new FingerCurl(38f, 42f, 22f),
            Pinky = new FingerCurl(42f, 42f, 22f),
        };

        public static readonly Grip GripPistolSupport = new Grip
        {
            Thumb = new FingerCurl(-10f, 5f, 5f),
            Index = new FingerCurl(50f, 55f, 30f),
            Middle = new FingerCurl(55f, 60f, 32f),
            Ring = new FingerCurl(58f, 60f, 32f),
            Pinky = new FingerCurl(60f, 60f, 30f),
        };

        private static readonly Vector3 ElbowR = new Vector3(-0.13f, -0.24f, -0.36f);
        private static readonly Vector3 ElbowL = new Vector3(0.20f, -0.22f, -0.36f);

        private static readonly ArmPose PoseRight = new ArmPose(new Vector3(-0.032f, 0.012f, -0.075f), ElbowR, new Vector3(0f, 0.05f, 1f), new Vector3(1f, 0f, 0f));
        private static readonly ArmPose PoseLeft = new ArmPose(new Vector3(0.045f, -0.05f, -0.05f), ElbowL, new Vector3(-0.6f, 0.25f, 1f), new Vector3(0f, 1f, 0f));
        private static readonly ArmPose PoseLeftVgrip = new ArmPose(new Vector3(0.032f, 0.035f, -0.07f), ElbowL, new Vector3(-0.25f, 0.05f, 1f), new Vector3(-1f, 0f, 0f));
        private static readonly ArmPose PoseLeftAgrip = new ArmPose(new Vector3(0.04f, -0.01f, -0.06f), ElbowL, new Vector3(-0.3f, 0.1f, 1f), new Vector3(-0.6f, 0.8f, 0f));
        // B-MOV-6 (khác web: viewArms.tsx LEFT_PISTOL wrist [0.03, -0.01, -0.05]): với P92 GLB cổ tay đó nằm cách thân súng ~2 cm nên lòng
        // bàn tay hở khỏi báng. Đặt cổ tay đối xứng cổ tay phải qua mặt phẳng giữa súng (cùng độ cao và độ sâu): x = −support.x + 0,034,
        // y = 0,012 + 0,012 (support.y = −0,012), z = −0,075 − 0,005 (support.z = 0,005). Ảnh: MovShots.P92Try.
        private static readonly ArmPose PoseLeftPistol = new ArmPose(new Vector3(0.01f, 0.024f, -0.08f), new Vector3(0.16f, -0.25f, -0.34f), new Vector3(-0.3f, -0.4f, 1f), new Vector3(-1f, 0.3f, 0f));

        public static readonly ArmSpec SpecRight = new ArmSpec(PoseRight, GripTrigger);
        public static readonly ArmSpec SpecRightPistol = new ArmSpec(PoseRight, GripPistolTrigger);
        public static readonly ArmSpec SpecLeft = new ArmSpec(PoseLeft, GripSupport);
        public static readonly ArmSpec SpecLeftWide = new ArmSpec(PoseLeft, GripSupportWide);
        public static readonly ArmSpec SpecLeftVgrip = new ArmSpec(PoseLeftVgrip, GripVgrip);
        public static readonly ArmSpec SpecLeftAgrip = new ArmSpec(PoseLeftAgrip, GripAgrip);
        public static readonly ArmSpec SpecLeftPistol = new ArmSpec(PoseLeftPistol, GripPistolSupport);

        // Chuyển đổi giữa toạ độ glTF/Three.js (tay phải) và Unity (glTFast đảo dấu X).
        private static readonly Matrix4x4 FlipX = Matrix4x4.Scale(new Vector3(-1f, 1f, 1f));

        private readonly GameObject _root;
        private readonly SkinnedMeshRenderer _smr;
        private readonly Dictionary<string, Transform> _bones = new Dictionary<string, Transform>(StringComparer.Ordinal);
        private readonly Dictionary<string, Matrix4x4> _restGltf = new Dictionary<string, Matrix4x4>(StringComparer.Ordinal);
        private readonly Transform _rightParent;
        private readonly Transform _leftParent;

        public GameObject Root => _root;

        public ViewArmsRig(GameObject soldierArmsPrefab, Transform rightParent, Transform leftParent, int layer)
        {
            _rightParent = rightParent;
            _leftParent = leftParent;

            _root = UnityEngine.Object.Instantiate(soldierArmsPrefab, rightParent, false);
            _root.name = "SoldierArms";
            _root.transform.localPosition = Vector3.zero;
            _root.transform.localRotation = Quaternion.identity;
            _root.transform.localScale = Vector3.one;

            _smr = _root.GetComponentInChildren<SkinnedMeshRenderer>(true);
            if (_smr != null && _smr.sharedMesh != null)
            {
                _smr.updateWhenOffscreen = true;
                _smr.shadowCastingMode = ShadowCastingMode.Off;
                _smr.receiveShadows = true;

                Transform[] smrBones = _smr.bones;
                Matrix4x4[] bindposes = _smr.sharedMesh.bindposes;
                for (int i = 0; i < smrBones.Length; i++)
                {
                    Transform b = smrBones[i];
                    if (b == null) continue;
                    _bones[b.name] = b;
                    if (i < bindposes.Length)
                    {
                        Matrix4x4 restUnity = bindposes[i].inverse;
                        _restGltf[b.name] = FlipX * restUnity * FlipX;
                    }

                    // Đưa từng xương thành con trực tiếp của rightParent (tay phải) hoặc leftParent (tay trái).
                    bool isLeft = b.name.EndsWith("_L", StringComparison.Ordinal);
                    Transform targetParent = isLeft && leftParent != null ? leftParent : rightParent;
                    b.SetParent(targetParent, false);
                }
            }

            SetLayerRecursive(_root, layer);
            foreach (Transform b in _bones.Values)
            {
                b.gameObject.layer = layer;
            }
        }

        /// <summary>Xương theo tên ("hand_L", "fore_R"...), null nếu không có (test: tay trái bám súng khi giật).</summary>
        public Transform Bone(string boneName)
        {
            return boneName != null && _bones.TryGetValue(boneName, out Transform b) ? b : null;
        }

        public static ArmSpec RightArm(string weaponClass)
        {
            return weaponClass == "pistol" ? SpecRightPistol : SpecRight;
        }

        public static ArmSpec LeftArm(string weaponClass, string atts)
        {
            if (weaponClass == "pistol") return SpecLeftPistol;
            if (!string.IsNullOrEmpty(atts))
            {
                string[] list = atts.Split(',');
                for (int i = 0; i < list.Length; i++)
                {
                    if (list[i] == "vgrip") return SpecLeftVgrip;
                    if (list[i] == "agrip") return SpecLeftAgrip;
                }
            }
            return weaponClass == "lmg" || weaponClass == "launcher" ? SpecLeftWide : SpecLeft;
        }

        public void ApplyPose(string weaponClass, string atts, bool showLeft = true)
        {
            if (_smr == null) return;
            PlaceArm("R", RightArm(weaponClass));
            if (showLeft && _leftParent != null)
            {
                PlaceArm("L", LeftArm(weaponClass, atts));
            }
            else
            {
                PlaceArm("L", null);
            }
        }

        /// <summary>Đặt thẳng hai tư thế (công cụ chỉnh tay, ảnh chụp): left = null thì ẩn tay trái.</summary>
        public void ApplySpecs(ArmSpec right, ArmSpec? left)
        {
            if (_smr == null) return;
            PlaceArm("R", right);
            PlaceArm("L", left);
        }

        public void Destroy()
        {
            foreach (Transform b in _bones.Values)
            {
                if (b != null)
                {
                    DestroyObj(b.gameObject);
                }
            }
            _bones.Clear();
            if (_root != null)
            {
                DestroyObj(_root);
            }
        }

        private void PlaceArm(string side, ArmSpec? specOpt)
        {
            if (!_bones.TryGetValue($"fore_{side}", out Transform fore) ||
                !_bones.TryGetValue($"hand_{side}", out Transform hand))
            {
                return;
            }

            if (!specOpt.HasValue)
            {
                fore.localScale = Vector3.zero;
                hand.localScale = Vector3.zero;
                SetFingerScales(side, Vector3.zero);
                return;
            }

            fore.localScale = Vector3.one;
            hand.localScale = Vector3.one;
            SetFingerScales(side, Vector3.one);

            ArmSpec spec = specOpt.Value;
            ArmPose pose = spec.Pose;

            Matrix4x4 restHand = _restGltf[hand.name];
            Matrix4x4 restFore = _restGltf[fore.name];
            Vector3 restW = restHand.GetColumn(3);
            Vector3 restE = restFore.GetColumn(3);

            Matrix4x4 r0 = ArmBasis(new Vector3(0f, -1f, 0f), new Vector3(side == "L" ? -1f : 1f, 0f, 0f)).transpose;
            Vector3 w = pose.Wrist;
            Vector3 palm = pose.Palm.normalized;

            Matrix4x4 dHand = Matrix4x4.Translate(w)
                * ArmBasis(pose.Axis.normalized, palm)
                * r0
                * Matrix4x4.Translate(-restW);
            Matrix4x4 handGltf = dHand * restHand;
            ApplyBoneMatrix(hand, handGltf);

            Vector3 af = (w - pose.Elbow).normalized;
            Vector3 e = w - af * Vector3.Distance(restW, restE);
            Matrix4x4 foreGltf = Matrix4x4.Translate(e)
                * ArmBasis(af, palm)
                * r0
                * Matrix4x4.Translate(-restE)
                * restFore;
            ApplyBoneMatrix(fore, foreGltf);

            for (int f = 0; f < Fingers.Length; f++)
            {
                string fingerName = Fingers[f];
                FingerCurl curl = GetCurl(spec.Grip, fingerName);
                Matrix4x4 d = dHand;
                for (int j = 0; j < 3; j++)
                {
                    float angle = j == 0 ? curl.A0 : j == 1 ? curl.A1 : curl.A2;
                    string boneName = $"{fingerName}_0{j + 1}_{side}";
                    if (!_bones.TryGetValue(boneName, out Transform fb) || !_restGltf.TryGetValue(boneName, out Matrix4x4 r))
                    {
                        continue;
                    }

                    Vector3 p = r.GetColumn(3);
                    Vector3 axis = ((Vector3)r.GetColumn(1)).normalized;
                    d = d * Matrix4x4.Translate(p) * Matrix4x4.Rotate(Quaternion.AngleAxis(angle, axis)) * Matrix4x4.Translate(-p);
                    ApplyBoneMatrix(fb, d * r);
                }
            }
        }

        private void SetFingerScales(string side, Vector3 scale)
        {
            for (int f = 0; f < Fingers.Length; f++)
            {
                for (int j = 1; j <= 3; j++)
                {
                    if (_bones.TryGetValue($"{Fingers[f]}_0{j}_{side}", out Transform b))
                    {
                        b.localScale = scale;
                    }
                }
            }
        }

        private static FingerCurl GetCurl(Grip g, string finger)
        {
            switch (finger)
            {
                case "thumb": return g.Thumb;
                case "index": return g.Index;
                case "middle": return g.Middle;
                case "ring": return g.Ring;
                default: return g.Pinky;
            }
        }

        private static Matrix4x4 ArmBasis(Vector3 axis, Vector3 palm)
        {
            Vector3 pm = (palm - axis * Vector3.Dot(palm, axis)).normalized;
            Vector3 z = Vector3.Cross(axis, pm);
            var m = Matrix4x4.identity;
            m.SetColumn(0, new Vector4(axis.x, axis.y, axis.z, 0f));
            m.SetColumn(1, new Vector4(pm.x, pm.y, pm.z, 0f));
            m.SetColumn(2, new Vector4(z.x, z.y, z.z, 0f));
            return m;
        }

        private static void ApplyBoneMatrix(Transform bone, Matrix4x4 matGltf)
        {
            Matrix4x4 matUnity = FlipX * matGltf * FlipX;
            bone.localPosition = matUnity.GetColumn(3);
            bone.localRotation = matUnity.rotation;
        }

        private static void SetLayerRecursive(GameObject go, int layer)
        {
            go.layer = layer;
            Transform t = go.transform;
            for (int i = 0; i < t.childCount; i++)
            {
                SetLayerRecursive(t.GetChild(i).gameObject, layer);
            }
        }

        private static void DestroyObj(UnityEngine.Object obj)
        {
            if (Application.isPlaying) UnityEngine.Object.Destroy(obj);
            else UnityEngine.Object.DestroyImmediate(obj);
        }
    }
}
