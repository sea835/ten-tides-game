using System;
using System.Collections.Generic;
using System.Linq;
using TenTides.Character;
using TenTides.Core.Character;
using UnityEditor;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using Object = UnityEngine.Object;

namespace TenTides.EditorTools.Anim
{
    /// <summary>
    /// Phát clip di chuyển trên chính prefab lính (avatar Humanoid), đo cổ chân/hông/ngực, cắt một chu kỳ từ lúc chân vươn xa nhất về
    /// hướng đi (chạm đất) tới lúc lùi xa nhất (rời đất) rồi ghi SoldierGaitSet. Chạy: -executeMethod TenTides.EditorTools.Anim.SoldierGaitBake.Run
    /// </summary>
    public static class SoldierGaitBake
    {
        public const string AssetPath = SoldierClipImport.Dir + "Resources/" + SoldierGaitSet.ResourceName + ".asset";
        private const string PrefabPath = "Assets/Prefabs/Soldier.prefab";
        private const string AvatarPath = "Assets/Models/Soldier/SoldierAvatar.asset";
        private const int Raw = 120;

        private static readonly (string clip, GaitDir dir, bool crouch)[] Sources =
        {
            ("soldier_rifle_walk", GaitDir.Forward, false),
            ("soldier_rifle_run", GaitDir.Forward, false),
            ("soldier_jog", GaitDir.Forward, false),
            ("soldier_sprint", GaitDir.Forward, false),
            ("soldier_walk_backwards", GaitDir.Back, false),
            ("soldier_strafe_right", GaitDir.Right, false),
            ("soldier_strafe_left", GaitDir.Left, false),
            ("soldier_crouch_walk", GaitDir.Forward, true),
        };

        private struct Pose
        {
            public Vector3 AnkleL, AnkleR, Pelvis;
            public float ToeL, ToeR, PelvisYaw, PelvisRoll, ChestYaw, ChestRoll;
        }

        [MenuItem("Ten Tides/Animations/Bake Soldier Gait")]
        public static void Run()
        {
            var lib = AssetDatabase.LoadAssetAtPath<SoldierClipLibrary>(SoldierClipBuild.LibraryPath);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            var avatar = AssetDatabase.LoadAssetAtPath<Avatar>(AvatarPath);
            if (lib == null || prefab == null || avatar == null) throw new Exception("Thiếu SoldierClipLibrary / Soldier.prefab / SoldierAvatar");

            var clips = new List<GaitClip>();
            GameObject go = Object.Instantiate(prefab);
            try
            {
                if (!go.TryGetComponent(out Animator animator)) animator = go.AddComponent<Animator>();
                animator.avatar = avatar;
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                foreach (var src in Sources)
                {
                    SoldierClipLibrary.Entry e = lib.clips.Find(c => c.name == src.clip) ?? throw new Exception("Thiếu clip " + src.clip);
                    clips.Add(Build(e, src.dir, src.crouch, animator));
                }
            }
            finally { Object.DestroyImmediate(go); }

            if (!AssetDatabase.IsValidFolder(SoldierClipImport.Dir + "Resources"))
                AssetDatabase.CreateFolder(SoldierClipImport.Dir.TrimEnd('/'), "Resources");
            var set = AssetDatabase.LoadAssetAtPath<SoldierGaitSet>(AssetPath);
            if (set == null)
            {
                set = ScriptableObject.CreateInstance<SoldierGaitSet>();
                AssetDatabase.CreateAsset(set, AssetPath);
            }
            set.clips = clips.ToArray();
            EditorUtility.SetDirty(set);
            AssetDatabase.SaveAssets();
            SoldierGaitSet.Reload();
            Debug.Log("[SoldierGaitBake] " + string.Join(", ", clips.Select(c => $"{c.Name} duty={c.Duty:F2} v={c.Speed:F2}")));
        }

        private static List<Pose> Sample(AnimationClip clip, Animator animator)
        {
            Transform root = animator.transform;
            var bones = root.GetComponentsInChildren<Transform>(true).GroupBy(t => t.name).ToDictionary(g => g.Key, g => g.First());
            Vector3 Pos(string n) => root.InverseTransformPoint(bones[n].position);
            Vector3 Ang(string n)
            {
                Vector3 e = (Quaternion.Inverse(root.rotation) * bones[n].rotation).eulerAngles;
                return new Vector3(Mathf.DeltaAngle(0, e.x), Mathf.DeltaAngle(0, e.y), Mathf.DeltaAngle(0, e.z)) * Mathf.Deg2Rad;
            }

            // Góc bàn chân so với tư thế nghỉ (đo trước khi phát clip).
            float RestPitch(string s) { Vector3 v = Pos("toe_" + s) - Pos("foot_" + s); return Mathf.Atan2(-v.y, v.z); }
            float restL = RestPitch("L"), restR = RestPitch("R");

            var graph = PlayableGraph.Create("gaitBake");
            try
            {
                var playable = AnimationClipPlayable.Create(graph, clip);
                playable.SetApplyFootIK(false);
                AnimationPlayableOutput.Create(graph, "o", animator).SetSourcePlayable(playable);
                var list = new List<Pose>(Raw);
                for (int i = 0; i < Raw; i++)
                {
                    playable.SetTime(clip.length * i / Raw);
                    graph.Evaluate(0f);
                    Vector3 pelvis = Ang("pelvis"), chest = Ang("spine2");
                    list.Add(new Pose
                    {
                        AnkleL = Pos("foot_L"), AnkleR = Pos("foot_R"), Pelvis = Pos("pelvis"),
                        ToeL = RestPitch("L") - restL, ToeR = RestPitch("R") - restR,
                        PelvisYaw = pelvis.y, PelvisRoll = pelvis.z,
                        ChestYaw = chest.y - pelvis.y, ChestRoll = chest.z - pelvis.z,
                    });
                }
                return list;
            }
            finally { graph.Destroy(); }
        }

        /// <summary>
        /// Chu kỳ theo vị trí bàn chân dọc hướng đi (không theo độ cao: clip đi ngang quệt đất cả lúc vung).
        /// Trả (mẫu đầu chu kỳ, độ dài chu kỳ, phần chạm đất).
        /// </summary>
        private static (int start, int length, float duty) Cycle(float[] along, string what)
        {
            float min = along.Min(), range = along.Max() - min;
            if (range < 0.05f) throw new Exception("Bàn chân không bước: " + what);
            bool High(int i) => along[i % Raw] > min + range * 0.65f;
            bool Low(int i) => along[i % Raw] < min + range * 0.35f;
            // Đếm số lần chân vươn ra trước (clip có thể chứa nhiều chu kỳ), bắt đầu từ lúc chân đang ở sau.
            int from = Enumerable.Range(0, Raw).First(Low);
            int cycles = 0, first = -1;
            bool armed = true;
            for (int i = from; i < from + Raw; i++)
            {
                if (armed && High(i)) { cycles++; armed = false; if (first < 0) first = i; }
                else if (!armed && Low(i)) armed = true;
            }
            int length = Raw / cycles;
            int start = first;
            for (int i = first; i < first + length && !Low(i); i++)
                if (along[i % Raw] > along[start % Raw]) start = i;
            int back = start;
            for (int i = start; i < start + length; i++)
                if (along[i % Raw] < along[back % Raw]) back = i;
            return (start % Raw, length, Mathf.Clamp((float)(back - start) / length, 0.14f, 0.7f));
        }

        private static float At(List<Pose> p, float index, Func<Pose, float> f)
        {
            int i = Mathf.FloorToInt(index);
            return Mathf.Lerp(f(p[i % Raw]), f(p[(i + 1) % Raw]), index - i);
        }

        private static GaitClip Build(SoldierClipLibrary.Entry e, GaitDir dir, bool crouch, Animator animator)
        {
            List<Pose> p = Sample(e.clip, animator);
            var c = new GaitClip { Name = e.name, Dir = dir, Crouch = crouch, Speed = e.Speed };
            Vector3 d = dir == GaitDir.Forward ? Vector3.forward : dir == GaitDir.Back ? Vector3.back : dir == GaitDir.Right ? Vector3.right : Vector3.left;
            var side = new Vector3(d.z, 0f, -d.x);

            float duty = 0f;
            int leftStart = 0, leftLength = Raw;
            for (int leg = 0; leg < 2; leg++)
            {
                Func<Pose, Vector3> ankle = leg == 0 ? q => q.AnkleL : q => q.AnkleR;
                Func<Pose, float> toe = leg == 0 ? q => q.ToeL : q => q.ToeR;
                Func<Pose, float> along = q => Vector3.Dot(ankle(q), d), across = q => Vector3.Dot(ankle(q), side);
                float floorA = p.Min(q => ankle(q).y);
                (int start, int length, float du) = Cycle(p.Select(along).ToArray(), e.name + (leg == 0 ? " L" : " R"));
                if (leg == 0) { leftStart = start; leftLength = length; }
                duty += du * 0.5f;

                float front = At(p, start, along), back = At(p, start + du * length, along);
                float mid = (front + back) * 0.5f, span = Mathf.Max(0.1f, front - back);
                float meanSide = p.Average(across);
                for (int i = 0; i < GaitClip.Samples; i++)
                {
                    float x = start + (float)i / GaitClip.Samples * length;
                    int o = i * GaitClip.Channels + leg * GaitClip.LegChannels;
                    c.Data[o + GaitClip.Stride] = Mathf.Clamp((At(p, x, along) - mid) / span, -0.8f, 0.8f);
                    c.Data[o + GaitClip.Lateral] = At(p, x, across) - meanSide;
                    c.Data[o + GaitClip.Lift] = At(p, x, q => ankle(q).y) - floorA;
                    c.Data[o + GaitClip.Toe] = Mathf.Clamp(At(p, x, toe), -0.5f, 1.2f);
                }
            }
            c.Duty = duty;

            var body = new (int channel, Func<Pose, float> f)[]
            {
                (GaitClip.Bob, q => q.Pelvis.y), (GaitClip.Sway, q => q.Pelvis.x),
                (GaitClip.PelvisYaw, q => q.PelvisYaw), (GaitClip.PelvisRoll, q => q.PelvisRoll),
                (GaitClip.ChestYaw, q => q.ChestYaw), (GaitClip.ChestRoll, q => q.ChestRoll),
            };
            foreach (var b in body)
            {
                float mean = p.Average(b.f);
                float limit = b.channel <= GaitClip.Sway ? 0.08f : 0.25f;
                for (int i = 0; i < GaitClip.Samples; i++)
                    c.Data[i * GaitClip.Channels + b.channel] =
                        Mathf.Clamp(At(p, leftStart + (float)i / GaitClip.Samples * leftLength, b.f) - mean, -limit, limit);
            }
            return c;
        }
    }
}
