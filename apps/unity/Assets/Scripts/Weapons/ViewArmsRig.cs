using System;
using System.Collections.Generic;
using TenTides.Core.Movement;
using UnityEngine;
using UnityEngine.Rendering;

namespace TenTides.Weapons
{
    /// <summary>
    /// Dựng và đặt tư thế hai cánh tay soldier_arms.glb (cẳng tay, bàn tay, 15 xương ngón mỗi bên)
    /// bám vào súng và chỗ đỡ tay trái theo apps/client/src/game/battle/viewArms.tsx.
    /// Xương upper_L/R (bắp tay) nối từ khuỷu về vai ở sau camera (<see cref="AimShoulders"/>) nên ống tay áo không bao giờ hở đầu.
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

        // Tên xương ngón dựng một lần (PlaceArm chạy mỗi khung trong chu trình khoá nòng: không nội suy chuỗi mỗi khung).
        private static readonly string[] FingerBonesR = BuildFingerBones("R"), FingerBonesL = BuildFingerBones("L");

        private static string[] BuildFingerBones(string side)
        {
            var names = new string[Fingers.Length * 3];
            for (int f = 0; f < Fingers.Length; f++)
            {
                for (int j = 0; j < 3; j++) names[f * 3 + j] = $"{Fingers[f]}_0{j + 1}_{side}";
            }

            return names;
        }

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
            Thumb = new FingerCurl(-49f, 66f, 50f),
            Index = new FingerCurl(42f, 45f, 22f),
            Middle = new FingerCurl(81f, 72f, 40f),
            Ring = new FingerCurl(64f, 78f, 43f),
            Pinky = new FingerCurl(72f, 60f, 31f),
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
            Thumb = new FingerCurl(-22f, 1f, 4f),
            Index = new FingerCurl(55f, 64f, 35f),
            Middle = new FingerCurl(62f, 63f, 34f),
            Ring = new FingerCurl(63f, 63f, 34f),
            Pinky = new FingerCurl(61f, 61f, 30f),
        };

        private static readonly Vector3 ElbowR = new Vector3(-0.13f, -0.24f, -0.36f);
        private static readonly Vector3 ElbowL = new Vector3(0.20f, -0.22f, -0.36f);

        private static readonly ArmPose PoseRight = new ArmPose(new Vector3(-0.032f, 0.012f, -0.075f), ElbowR, new Vector3(0f, 0.05f, 1f), new Vector3(1f, 0f, 0f));
        private static readonly ArmPose PoseLeft = new ArmPose(new Vector3(0.045f, -0.05f, -0.05f), ElbowL, new Vector3(-0.6f, 0.25f, 1f), new Vector3(0f, 1f, 0f));
        private static readonly ArmPose PoseLeftVgrip = new ArmPose(new Vector3(0.032f, 0.035f, -0.07f), ElbowL, new Vector3(-0.25f, 0.05f, 1f), new Vector3(-1f, 0f, 0f));
        private static readonly ArmPose PoseLeftAgrip = new ArmPose(new Vector3(0.04f, -0.01f, -0.06f), ElbowL, new Vector3(-0.3f, 0.1f, 1f), new Vector3(-0.6f, 0.8f, 0f));
        // Súng ngắn: cổ tay và độ gập giải theo mesh gun_p92 (đầu ngón trỏ trên cò, tay trái ôm ngoài tay phải, không xuyên quá 4 mm).
        private static readonly ArmPose PoseRightPistol = new ArmPose(new Vector3(-0.0184f, 0.0005f, -0.0779f), ElbowR, new Vector3(-0.366f, 0.172f, 1f), new Vector3(1f, 0f, 0f));
        private static readonly ArmPose PoseLeftPistol = new ArmPose(new Vector3(0.0194f, 0.0287f, -0.0804f), new Vector3(0.164f, -0.253f, -0.34f), new Vector3(-0.3f, -0.4f, 1f), new Vector3(-1f, 0.3f, 0f));

        public static readonly ArmSpec SpecRight = new ArmSpec(PoseRight, GripTrigger);
        public static readonly ArmSpec SpecRightPistol = new ArmSpec(PoseRightPistol, GripPistolTrigger);
        public static readonly ArmSpec SpecLeft = new ArmSpec(PoseLeft, GripSupport);
        public static readonly ArmSpec SpecLeftWide = new ArmSpec(PoseLeft, GripSupportWide);
        public static readonly ArmSpec SpecLeftVgrip = new ArmSpec(PoseLeftVgrip, GripVgrip);
        public static readonly ArmSpec SpecLeftAgrip = new ArmSpec(PoseLeftAgrip, GripAgrip);
        public static readonly ArmSpec SpecLeftPistol = new ArmSpec(PoseLeftPistol, GripPistolSupport);

        // 6 khẩu của lát cắt: cổ tay, hướng bàn tay, khuỷu và độ gập giải ngoại tuyến theo mesh từng khẩu (ngón trỏ trên cò,
        // lòng bàn tay áp tay cầm / ốp lót, không xuyên súng quá 4 mm, tay trái thấp hơn đường ngắm). P92 nằm ở spec súng ngắn.
        private static readonly Dictionary<string, (ArmSpec right, ArmSpec left)> ByWeapon = new Dictionary<string, (ArmSpec, ArmSpec)>(StringComparer.Ordinal)
        {
            ["m416"] = (Right(new Vector3(-0.0377f, -0.0071f, -0.0719f), new Vector3(-0.202f, 0.202f, 1f),
                    G(-19f, 27f, 32f, 29f, 33f, 18f, 67f, 80f, 44f, 56f, 77f, 42f, 66f, 53f, 28f)),
                Left(new Vector3(0.036f, -0.0047f, -0.0667f), new Vector3(0.205f, -0.221f, -0.36f),
                    G(-20f, 8f, 10f, 54f, 54f, 29f, 45f, 56f, 30f, 50f, 57f, 30f, 72f, 41f, 22f))),
            ["akm"] = (Right(new Vector3(-0.0286f, -0.0071f, -0.0821f), new Vector3(-0.26f, 0.25f, 1f),
                    G(-39f, 62f, 48f, 40f, 32f, 18f, 80f, 80f, 44f, 53f, 80f, 44f, 66f, 56f, 30f)),
                Left(new Vector3(0.0335f, -0.0283f, -0.1035f), new Vector3(0.2f, -0.216f, -0.36f),
                    G(-14f, 8f, 12f, 22f, 39f, 21f, 49f, 51f, 28f, 57f, 51f, 27f, 86f, 41f, 22f))),
            ["ump45"] = (Right(new Vector3(-0.0406f, -0.0015f, -0.0724f), new Vector3(-0.178f, 0.174f, 1f),
                    G(-28f, 44f, 25f, 44f, 41f, 22f, 78f, 72f, 40f, 62f, 73f, 39f, 67f, 46f, 24f)),
                Left(new Vector3(0.0421f, 0.0052f, -0.0535f), new Vector3(0.196f, -0.224f, -0.36f),
                    G(-37f, 38f, 25f, 51f, 56f, 30f, 40f, 54f, 29f, 52f, 100f, 52f, 64f, 52f, 27f))),
            ["sks"] = (Right(new Vector3(-0.0254f, 0.0334f, -0.1125f), new Vector3(-0.328f, 0.086f, 1f),
                    G(21f, 66f, 19f, 55f, 44f, 25f, 74f, 42f, 23f, 69f, 44f, 24f, 73f, 41f, 21f)),
                Left(new Vector3(0.0306f, -0.0381f, -0.0323f), new Vector3(0.206f, -0.228f, -0.36f),
                    G(-19f, 5f, 6f, 6f, 69f, 36f, 38f, 72f, 39f, 59f, 60f, 30f, 85f, 35f, 18f))),
            ["awm"] = (Right(new Vector3(-0.0302f, -0.0111f, -0.0754f), new Vector3(-0.291f, 0.248f, 1f),
                    G(-39f, 61f, 34f, 39f, 37f, 20f, 91f, 69f, 38f, 58f, 80f, 43f, 66f, 54f, 29f)),
                Left(new Vector3(0.0294f, -0.023f, -0.0752f), new Vector3(0.203f, -0.223f, -0.36f),
                    G(-17f, 1f, 6f, 16f, 56f, 29f, 50f, 54f, 30f, 58f, 56f, 30f, 95f, 44f, 22f))),
        };

        private static ArmSpec Right(Vector3 wrist, Vector3 axis, Grip grip) => new ArmSpec(new ArmPose(wrist, ElbowR, axis, PoseRight.Palm), grip);

        private static ArmSpec Left(Vector3 wrist, Vector3 elbow, Grip grip) => new ArmSpec(new ArmPose(wrist, elbow, PoseLeft.Axis, PoseLeft.Palm), grip);

        private static Grip G(float t0, float t1, float t2, float i0, float i1, float i2, float m0, float m1, float m2, float r0, float r1, float r2, float p0, float p1, float p2)
        {
            return new Grip
            {
                Thumb = new FingerCurl(t0, t1, t2),
                Index = new FingerCurl(i0, i1, i2),
                Middle = new FingerCurl(m0, m1, m2),
                Ring = new FingerCurl(r0, r1, r2),
                Pinky = new FingerCurl(p0, p1, p2),
            };
        }

        // Ngắm: khuỷu dạt ra ngoài và xuống để hai cẳng tay không chụm thành chữ V giữa màn hình.
        private static readonly Vector3 AdsElbowR = new Vector3(-0.14f, -0.08f, 0.04f);
        private static readonly Vector3 AdsElbowL = new Vector3(0.14f, -0.10f, 0.02f);

        // Vai trong toạ độ camera Unity: sau mặt cắt gần nên đầu ống tay áo không bao giờ vào khung.
        public static readonly Vector3 ShoulderRight = new Vector3(0.22f, -0.45f, -0.30f);
        public static readonly Vector3 ShoulderLeft = new Vector3(-0.22f, -0.45f, -0.30f);
        /// <summary>Chiều dài đoạn bắp tay trong lưới (soldier_fp.py UPPER_LEN).</summary>
        public const float UpperLength = 0.36f;

        // Chuyển đổi giữa toạ độ glTF/Three.js (tay phải) và Unity (glTFast đảo dấu X).
        private static readonly Matrix4x4 FlipX = Matrix4x4.Scale(new Vector3(-1f, 1f, 1f));

        private readonly GameObject _root;
        private readonly SkinnedMeshRenderer _smr;
        private readonly Dictionary<string, Transform> _bones = new Dictionary<string, Transform>(StringComparer.Ordinal);
        private readonly Dictionary<string, Matrix4x4> _restGltf = new Dictionary<string, Matrix4x4>(StringComparer.Ordinal);
        private readonly Transform _rightParent;
        private readonly Transform _leftParent;

        public GameObject Root => _root;

        private string _class, _atts, _weapon;
        private float _aim, _safe;
        private bool _leftShown = true;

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

        public static ArmSpec RightArm(string weaponClass, string weaponId = null)
        {
            if (weaponClass == "pistol") return SpecRightPistol;
            return weaponId != null && ByWeapon.TryGetValue(weaponId, out var w) ? w.right : SpecRight;
        }

        public static ArmSpec LeftArm(string weaponClass, string atts, string weaponId = null)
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
            if (weaponId != null && ByWeapon.TryGetValue(weaponId, out var w)) return w.left;
            return weaponClass == "lmg" || weaponClass == "launcher" ? SpecLeftWide : SpecLeft;
        }

        private int _lostArm; // +1 mất tay trái, -1 mất tay phải

        /// <summary>PlayerState.wounds: mất tay trái thì ẩn tay trái; mất tay phải thì tay trái cầm tay cầm.</summary>
        public int Wounds
        {
            set
            {
                int side = WoundActRules.LostArmSide(value);
                if (side == _lostArm) return;
                _lostArm = side;
                if (_smr == null || _class == null) return;
                PlaceRight(RightArm(_class, _weapon));
                PlaceLeft();
            }
        }

        public void ApplyPose(string weaponClass, string atts, bool showLeft = true, string weaponId = null)
        {
            if (_smr == null) return;
            _class = weaponClass;
            _atts = atts;
            _weapon = weaponId;
            _leftShown = showLeft && _leftParent != null;
            PlaceRight(RightArm(_class, _weapon));
            PlaceLeft();
        }

        /// <summary>
        /// Đổi tư thế theo trạng thái cầm: <paramref name="aim"/> 0→1 dạt khuỷu ra khi ngắm, <paramref name="safe"/> 0→1 duỗi ngón trỏ
        /// ra ngoài vòng cò (chạy). Chỉ đặt lại xương khi đổi đủ nhiều.
        /// </summary>
        public void SetStance(float aim, float safe)
        {
            if (_smr == null || _class == null) return;
            if (Mathf.Abs(aim - _aim) < 0.005f && Mathf.Abs(safe - _safe) < 0.005f) return;
            _aim = aim;
            _safe = safe;
            PlaceRight(RightArm(_class, _weapon));
            PlaceLeft();
        }

        private void PlaceRight(ArmSpec spec)
        {
            if (_lostArm == -1)
            {
                PlaceArm("R", null);
                return;
            }

            ArmPose p = spec.Pose;
            if (_class != "pistol") p = new ArmPose(p.Wrist, p.Elbow + AdsElbowR * _aim, p.Axis, p.Palm);
            p = new ArmPose(p.Wrist, Elbow(p, _elbowR), p.Axis, p.Palm);
            Grip g = spec.Grip;
            if (_safe > 0f)
            {
                _safeGrip.Thumb = g.Thumb;
                _safeGrip.Index = LerpCurl(g.Index, default, _safe);
                _safeGrip.Middle = g.Middle;
                _safeGrip.Ring = g.Ring;
                _safeGrip.Pinky = g.Pinky;
                g = _safeGrip;
            }

            PlaceArm("R", new ArmSpec(p, g));
        }

        private void PlaceLeft()
        {
            if (_lostArm == -1 && _leftParent != null)
            {
                // Soi gương tư thế tay cò: cùng chỗ trên tay cầm, khuỷu bên trái.
                ArmSpec grip1 = RightArm(_class, _weapon);
                ArmPose r = grip1.Pose;
                var mirrored = new ArmPose(Mirror(r.Wrist), Elbow(new ArmPose(Mirror(r.Wrist), ElbowL, r.Axis, r.Palm), _elbowL), Mirror(r.Axis), Mirror(r.Palm));
                PlaceArm("L", new ArmSpec(mirrored, grip1.Grip));
                return;
            }

            if (!_leftShown || _lostArm == 1)
            {
                PlaceArm("L", null);
                return;
            }

            ArmSpec spec = LeftArm(_class, _atts, _weapon);
            ArmPose p = spec.Pose;
            if (_class != "pistol") p = new ArmPose(p.Wrist, p.Elbow + AdsElbowL * _aim, p.Axis, p.Palm);
            Grip grip = spec.Grip;
            if (_hold > 0f)
            {
                // Cầm băng / núm khoá: hoà sang thế nắm trụ đứng (tay cầm dọc).
                ArmPose h = SpecLeftVgrip.Pose;
                p = new ArmPose(Vector3.Lerp(p.Wrist, h.Wrist, _hold), p.Elbow, Vector3.Lerp(p.Axis, h.Axis, _hold), Vector3.Lerp(p.Palm, h.Palm, _hold));
                LerpGrip(_holdGrip, grip, SpecLeftVgrip.Grip, _hold);
                grip = _holdGrip;
            }

            p = new ArmPose(p.Wrist, Elbow(p, _elbowL), p.Axis, p.Palm);
            PlaceArm("L", new ArmSpec(p, grip));
        }

        /// <summary>0 = đỡ súng, 1 = bàn tay trái nắm quanh băng đạn / khoá.</summary>
        public void SetLeftHold(float hold)
        {
            if (_smr == null || _class == null) return;
            if (Mathf.Abs(hold - _hold) < 0.005f && !(hold == 0f && _hold != 0f)) return;
            _hold = hold;
            PlaceLeft();
        }

        /// <summary>
        /// Hướng cẳng tay (cổ tay → khuỷu, toạ độ Unity của nhóm súng) thay cho khuỷu mặc định, trọng số 0..1. Cổ tay không đổi.
        /// </summary>
        public void SetElbows(Vector3 left, Vector3 right, float weight)
        {
            if (_smr == null || _class == null || (weight <= 0f && _elbowW <= 0f)) return;
            _elbowL = new Vector3(-left.x, left.y, left.z); // Unity → glTF: đảo X
            _elbowR = new Vector3(-right.x, right.y, right.z);
            _elbowW = weight;
            PlaceRight(RightArm(_class, _weapon));
            PlaceLeft();
        }

        private static Vector3 Mirror(Vector3 v) => new Vector3(-v.x, v.y, v.z);

        private Vector3 Elbow(ArmPose p, Vector3 dir) => Vector3.Lerp(p.Elbow, p.Wrist + dir, _elbowW);

        private Vector3 _elbowL, _elbowR;
        private float _elbowW;
        private float _hold;
        private readonly Grip _holdGrip = new Grip();

        /// <summary>Xoay và kéo đoạn bắp tay từ khuỷu về vai (toạ độ của <paramref name="viewRoot"/> đi theo camera). Gọi sau khi súng đã đặt xong.</summary>
        public void AimShoulders(Transform viewRoot)
        {
            if (viewRoot == null) return;
            if (_lostArm != -1) AimUpper("R", viewRoot.TransformPoint(ShoulderRight));
            if (_lostArm == -1 || (_leftShown && _lostArm == 0)) AimUpper("L", viewRoot.TransformPoint(ShoulderLeft));
        }

        private void AimUpper(string side, Vector3 shoulder)
        {
            if (!_bones.TryGetValue(side == "R" ? "upper_R" : "upper_L", out Transform upper) ||
                !_bones.TryGetValue(side == "R" ? "fore_R" : "fore_L", out Transform fore))
            {
                return;
            }

            Vector3 elbow = fore.position;
            Vector3 dir = shoulder - elbow;
            Quaternion roll = fore.rotation; // lúc nghỉ bắp tay là đoạn nối thẳng của cẳng tay (+Y)
            upper.SetPositionAndRotation(elbow, Quaternion.FromToRotation(roll * Vector3.up, dir) * roll);
            upper.localScale = new Vector3(1f, dir.magnitude / UpperLength, 1f);
        }

        // Nắm núm khoá nòng: ngón cái và trỏ kẹp núm, ba ngón còn lại cuộn.
        private static readonly Grip GripBolt = new Grip
        {
            Thumb = new FingerCurl(-22f, 28f, 22f),
            Index = new FingerCurl(40f, 52f, 30f),
            Middle = new FingerCurl(60f, 70f, 40f),
            Ring = new FingerCurl(66f, 74f, 40f),
            Pinky = new FingerCurl(70f, 72f, 38f),
        };

        private readonly Grip _scratchGrip = new Grip();
        private readonly Grip _safeGrip = new Grip();

        /// <summary>
        /// Chu trình khoá nòng (WeaponViewModel.Bolt): tay phải rời tay cầm (<paramref name="reach"/> 0→1) tới <paramref name="knobWrist"/>
        /// (cổ tay khi nắm núm, toạ độ Unity của nhóm súng) rồi đi theo núm. Khuỷu nhích theo, cẳng tay vẫn dài đúng cỡ.
        /// </summary>
        public void PoseRightBolt(string weaponClass, Vector3 knobWrist, float reach)
        {
            if (_smr == null || _lostArm == -1) return;
            ArmSpec rest = RightArm(weaponClass, _weapon);
            Vector3 gltfKnob = new Vector3(-knobWrist.x, knobWrist.y, knobWrist.z); // Unity → glTF: đảo X
            Vector3 elbow = Vector3.Lerp(ElbowR, ElbowR + new Vector3(0.02f, 0.05f, 0.1f), reach);
            var pose = new ArmPose(
                Vector3.Lerp(rest.Pose.Wrist, gltfKnob, reach),
                elbow,
                Vector3.Lerp(rest.Pose.Axis, new Vector3(0.45f, 0f, 1f), reach),
                Vector3.Lerp(rest.Pose.Palm, new Vector3(1f, 0.35f, 0f), reach));
            LerpGrip(_scratchGrip, rest.Grip, GripBolt, reach);
            PlaceArm("R", new ArmSpec(pose, _scratchGrip));
        }

        private static void LerpGrip(Grip dst, Grip a, Grip b, float t)
        {
            dst.Thumb = LerpCurl(a.Thumb, b.Thumb, t);
            dst.Index = LerpCurl(a.Index, b.Index, t);
            dst.Middle = LerpCurl(a.Middle, b.Middle, t);
            dst.Ring = LerpCurl(a.Ring, b.Ring, t);
            dst.Pinky = LerpCurl(a.Pinky, b.Pinky, t);
        }

        private static FingerCurl LerpCurl(FingerCurl a, FingerCurl b, float t)
        {
            return new FingerCurl(Mathf.Lerp(a.A0, b.A0, t), Mathf.Lerp(a.A1, b.A1, t), Mathf.Lerp(a.A2, b.A2, t));
        }

        /// <summary>Đặt thẳng hai tư thế (công cụ chỉnh tay, ảnh chụp): left = null thì ẩn tay trái.</summary>
        public void ApplySpecs(ArmSpec right, ArmSpec? left)
        {
            if (_smr == null) return;
            _leftShown = left.HasValue;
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
            if (!_bones.TryGetValue(side == "R" ? "fore_R" : "fore_L", out Transform fore) ||
                !_bones.TryGetValue(side == "R" ? "hand_R" : "hand_L", out Transform hand))
            {
                return;
            }

            if (!specOpt.HasValue)
            {
                fore.localScale = Vector3.zero;
                hand.localScale = Vector3.zero;
                if (_bones.TryGetValue(side == "R" ? "upper_R" : "upper_L", out Transform hidden)) hidden.localScale = Vector3.zero;
                SetFingerScales(side, Vector3.zero);
                return;
            }

            fore.localScale = Vector3.one;
            hand.localScale = Vector3.one;
            SetFingerScales(side, Vector3.one);

            ArmSpec spec = specOpt.Value;
            ArmPose pose = spec.Pose;

            Matrix4x4 restHand = _restGltf[side == "R" ? "hand_R" : "hand_L"];
            Matrix4x4 restFore = _restGltf[side == "R" ? "fore_R" : "fore_L"];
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

            // Chưa biết camera (test, công cụ ảnh): bắp tay nối thẳng theo cẳng tay.
            if (_bones.TryGetValue(side == "R" ? "upper_R" : "upper_L", out Transform upper))
            {
                upper.localPosition = fore.localPosition;
                upper.localRotation = fore.localRotation;
                upper.localScale = Vector3.one;
            }

            for (int f = 0; f < Fingers.Length; f++)
            {
                string fingerName = Fingers[f];
                FingerCurl curl = GetCurl(spec.Grip, fingerName);
                Matrix4x4 d = dHand;
                for (int j = 0; j < 3; j++)
                {
                    float angle = j == 0 ? curl.A0 : j == 1 ? curl.A1 : curl.A2;
                    string boneName = (side == "R" ? FingerBonesR : FingerBonesL)[f * 3 + j];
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
                for (int j = 0; j < 3; j++)
                {
                    if (_bones.TryGetValue((side == "R" ? FingerBonesR : FingerBonesL)[f * 3 + j], out Transform b))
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
