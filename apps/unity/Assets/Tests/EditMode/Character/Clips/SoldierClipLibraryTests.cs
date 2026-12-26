using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using TenTides.Character;
using UnityEditor;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace TenTides.Tests.EditMode
{
    public class SoldierClipLibraryTests
    {
        const string Dir = "Assets/Animations/Soldier/";
        static SoldierClipLibrary Lib => AssetDatabase.LoadAssetAtPath<SoldierClipLibrary>(Dir + "SoldierClipLibrary.asset");

        /// <summary>Vị trí xương theo từng thời điểm khi phát clip trên chính khung xương nguồn.</summary>
        static List<Vector3[]> Sample(Animator animator, AnimationClip clip, IList<float> times)
        {
            var graph = PlayableGraph.Create("clipTest");
            try
            {
                var playable = AnimationClipPlayable.Create(graph, clip);
                playable.SetApplyFootIK(false);
                AnimationPlayableOutput.Create(graph, "o", animator).SetSourcePlayable(playable);
                var bones = new[] { HumanBodyBones.LeftToes, HumanBodyBones.RightToes, HumanBodyBones.Hips, HumanBodyBones.Head, HumanBodyBones.LeftHand, HumanBodyBones.RightHand }
                    .Select(animator.GetBoneTransform).ToArray();
                return times.Select(t =>
                {
                    playable.SetTime(t);
                    graph.Evaluate(0f);
                    return bones.Select(b => animator.transform.InverseTransformPoint(b.position)).ToArray();
                }).ToList();
            }
            finally { graph.Destroy(); }
        }

        static void WithRig(System.Action<Animator> run)
        {
            var go = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Dir + "soldier_rest_pose.fbx"));
            try
            {
                var animator = go.GetComponent<Animator>();
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                run(animator);
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void ClipsAreHumanWithLength()
        {
            var lib = Lib;
            Assert.IsNotNull(lib, "chạy menu Ten Tides/Animations/Build Soldier Clip Library");
            Assert.IsTrue(lib.avatar.isValid && lib.avatar.isHuman);
            Assert.GreaterOrEqual(lib.clips.Count, 26);
            foreach (var e in lib.clips)
            {
                Assert.IsNotNull(e.clip, e.name);
                Assert.IsTrue(e.clip.isHumanMotion, e.name);
                Assert.Greater(e.clip.length, 0f, e.name);
                Assert.AreEqual(e.loop, e.clip.isLooping, e.name);
            }
        }

        [Test]
        public void LoopClipsCloseAndSpeedMatches() => WithRig(animator =>
        {
            foreach (var e in Lib.clips.Where(c => c.loop))
            {
                var ends = Sample(animator, e.clip, new[] { 0f, e.clip.length - 1e-4f });
                for (int b = 0; b < ends[0].Length; b++)
                    Assert.Less(Vector3.Distance(ends[0][b], ends[1][b]), 0.06f, e.name + " xương " + b);

                if (e.kind != SoldierClipKind.Move && e.kind != SoldierClipKind.Sprint && e.kind != SoldierClipKind.CrouchMove) continue;
                int n = Mathf.RoundToInt(e.clip.length * 30f);
                var f = Sample(animator, e.clip, Enumerable.Range(0, n + 1).Select(i => Mathf.Min(i / 30f, e.clip.length - 1e-4f)).ToList());
                float speed, sign;
                if (Mathf.Abs(e.velocity.x) > Mathf.Abs(e.velocity.y))
                {
                    speed = Enumerable.Range(0, 2).Sum(k => f.Max(p => p[k].x) - f.Min(p => p[k].x)) / e.clip.length;
                    sign = 1f; // chiều ngang đã đo từ chân trụ lúc dựng; ở đây chỉ kiểm độ lớn
                }
                else
                {
                    float floor = f.Min(p => Mathf.Min(p[0].y, p[1].y));
                    var v = new List<float>();
                    for (int i = 0; i + 1 < f.Count; i++)
                    {
                        int k = f[i][0].y + f[i + 1][0].y <= f[i][1].y + f[i + 1][1].y ? 0 : 1; // chân trụ
                        if (Mathf.Max(f[i][k].y, f[i + 1][k].y) < floor + 0.035f) v.Add(-(f[i + 1][k].z - f[i][k].z) * 30f);
                    }
                    Assert.IsNotEmpty(v, e.name);
                    v.Sort();
                    speed = Mathf.Abs(v[v.Count / 2]);
                    sign = v[v.Count / 2] * e.velocity.y;
                }
                Assert.Greater(sign, 0f, e.name + " ngược chiều");
                Assert.AreEqual(e.Speed, speed, 0.25f * e.Speed + 0.05f, e.name + " tốc độ");
            }
        });

        [Test]
        public void EveryFileIsCredited()
        {
            var credits = File.ReadAllText(Dir + "CREDITS.md");
            foreach (var path in Directory.GetFiles(Dir, "*.fbx"))
                StringAssert.Contains(Path.GetFileName(path), credits);
        }
    }
}
