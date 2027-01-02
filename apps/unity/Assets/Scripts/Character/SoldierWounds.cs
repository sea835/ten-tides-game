using System.Collections.Generic;
using TenTides.Core;
using TenTides.Core.Combat;
using TenTides.Settings;
using UnityEngine;

namespace TenTides.Character
{
    /// <summary>
    /// Vết đạn và chi đã mất của một lính (W30). Gắn khi lính bị thương lần đầu; <see cref="SoldierWoundSystem"/> lái mỗi khung.
    /// Vết lưu theo toạ độ xương nên bám theo mọi tư thế. Mất chi = thu cẳng tay / cẳng chân về 0 + mỏm cụt; không đổi lưới, không LOD.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SoldierWounds : MonoBehaviour
    {
        /// <summary>Loại vết trong shader.</summary>
        public const int Blood = 0, Armor = 1, HoleOnly = 2, Stump = 3;

        private struct Mark
        {
            public Transform Bone;
            public Vector3 Point, Dir, Side;
            public float Born, Radius;
            public bool Armored;
        }

        private readonly Mark[] _marks = new Mark[WoundMarks.MaxPerSoldier];
        private int _count, _next;
        private SoldierRig _rig;
        private readonly Renderer[] _renderers = new Renderer[2];
        private readonly Transform[] _zeroed = new Transform[4];
        private readonly Vector3[] _scale = new Vector3[4];
        private readonly GameObject[] _stumps = new GameObject[4];
        private readonly Renderer[][] _stumpRenderers = new Renderer[4][];
        private readonly float[] _cutAt = new float[4];
        private bool _bloody, _tourniquet;
        private uint _sent = uint.MaxValue; // giá trị đang nằm trên renderer; MaxValue = phải đặt lại

        public int Count => _count;
        public int Lost { get; private set; }
        public bool Alive { get; set; } = true;
        public int Slot { get; set; } = -1;
        public SoldierRig Rig => _rig;

        public static SoldierWounds For(GameObject soldier)
        {
            if (soldier == null) return null;
            SoldierWounds w = soldier.GetComponent<SoldierWounds>();
            if (w != null) return w;
            var rig = soldier.GetComponent<SoldierRig>();
            if (rig == null || !rig.AllBonesValid) return null;
            w = soldier.AddComponent<SoldierWounds>();
            w._rig = rig;
            return w;
        }

        private Vector3 SegmentEnd(WoundMarks.Segment s)
        {
            Vector3 a = _rig.GetBone(s.A).position;
            if (s.B >= 0) return _rig.GetBone(s.B).position;
            return a + (a - _rig.Torso.position).normalized * 0.2f; // đỉnh đầu
        }

        private static V3 V(Vector3 v) => new V3(v.x, v.y, v.z);

        private bool BoneLost(int bone)
        {
            for (int i = 0; i < 4; i++)
                if (WoundMarks.LimbBone[i] == bone && _zeroed[i] != null) return true;
            return false;
        }

        /// <summary>Điểm và hướng đạn theo toạ độ thế giới Unity. Trả về điểm vết trên thân.</summary>
        public Vector3 Add(string zone, int side, Vector3 hit, Vector3 dir, bool armored, float severity, float born)
        {
            WoundMarks.Segment[] segs = WoundMarks.SegmentsFor(zone, side);
            int best = 0;
            double bestD = double.MaxValue;
            for (int i = 0; i < segs.Length; i++)
            {
                if (BoneLost(segs[i].A)) continue; // cẳng đã mất: vết nằm ở bắp tay / đùi
                double d = WoundMarks.DistanceToSegment(V(hit), V(_rig.GetBone(segs[i].A).position), V(SegmentEnd(segs[i])));
                if (d < bestD) { bestD = d; best = i; }
            }

            WoundMarks.Segment s = segs[best];
            dir = dir.sqrMagnitude > 1e-6f ? dir.normalized : -transform.forward;
            V3 e = WoundMarks.Entry(V(hit), V(dir), V(_rig.GetBone(s.A).position), V(SegmentEnd(s)), s.Radius);
            var point = new Vector3((float)e.X, (float)e.Y, (float)e.Z);
            Vector3 across = Vector3.Cross(dir, Mathf.Abs(dir.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            Transform bone = _rig.GetBone(s.Attach);
            _marks[_next] = new Mark
            {
                Bone = bone,
                Point = bone.InverseTransformPoint(point),
                Dir = bone.InverseTransformDirection(dir),
                Side = bone.InverseTransformDirection(across),
                Born = born,
                Radius = WoundMarks.SoakRadius(zone, severity),
                Armored = armored,
            };
            _next = (_next + 1) % _marks.Length; // vết cũ nhất bị thay
            _count = Mathf.Min(_count + 1, _marks.Length);
            return point;
        }

        /// <summary>Ghi vết (toạ độ thế giới của khung này) vào ô của lính và trỏ renderer vào đó.</summary>
        public void Write(Vector4[] buffer, float now, bool reduced)
        {
            int at = Slot * WoundMarks.MaxPerSoldier * WoundMarks.VectorsPerWound;
            int n = 0;
            for (int i = 0; i < 4 && _bloody; i++) // mỏm cụt trước: không bị vết đạn chiếm chỗ
            {
                if (_zeroed[i] == null) continue;
                Vector3 cut = _zeroed[i].position;
                Vector3 axis = (cut - _rig.GetBone(UpperBone(i)).position).normalized;
                Vector3 side = Vector3.Cross(axis, _rig.Torso.right).normalized;
                buffer[at++] = new Vector4(cut.x, cut.y, cut.z, now - _cutAt[i]);
                buffer[at++] = new Vector4(axis.x, axis.y, axis.z, Stump);
                buffer[at++] = new Vector4(side.x, side.y, side.z, i < 2 ? 0.07f : 0.105f); // tầm ngang: tay không vấy sang thân
                n++;
            }
            for (int i = 0; i < _count && n < WoundMarks.MaxPerSoldier; i++, n++)
            {
                Mark m = _marks[i];
                Vector3 p = m.Bone.TransformPoint(m.Point);
                Vector3 d = m.Bone.TransformDirection(m.Dir);
                Vector3 s = m.Bone.TransformDirection(m.Side);
                float kind = m.Armored ? Armor : reduced ? HoleOnly : Blood;
                buffer[at++] = new Vector4(p.x, p.y, p.z, now - m.Born);
                buffer[at++] = new Vector4(d.x, d.y, d.z, kind);
                buffer[at++] = new Vector4(s.x, s.y, s.z, m.Radius);
            }
            SetValue(WoundMarks.UserValue(Slot, n));
        }

        private void SetValue(uint value)
        {
            Renderer[] rs = Renderers(); // trước khi so: renderer mới tìm thấy xoá _sent
            if (value == _sent) return; // giá trị nằm trên renderer qua các khung, đổi vật liệu cũng giữ
            _sent = value;
            for (int i = 0; i < rs.Length; i++) SoldierWoundMaterials.SetValue(rs[i], value);
            for (int i = 0; i < 4; i++)
                if (_stumps[i] != null)
                    foreach (Renderer r in _stumpRenderers[i]) SoldierWoundMaterials.SetValue(r, value);
        }

        public static int UpperBone(int limb) => limb == 0 ? 10 : limb == 1 ? 13 : limb == 2 ? 4 : 7;

        /// <summary>Thân và trang bị (không đụng súng).</summary>
        public Renderer[] Renderers()
        {
            if (_renderers[0] == null) { _renderers[0] = _rig.BodyRenderer; _sent = uint.MaxValue; }
            if (_renderers[1] == null)
            {
                Transform gear = transform.Find(SoldierGear.RendererName);
                if (gear != null) { _renderers[1] = gear.GetComponent<Renderer>(); _sent = uint.MaxValue; } // trang bị dựng muộn
            }
            return _renderers;
        }

        public void ClearMarks()
        {
            _count = _next = 0;
            SetValue(0u);
        }

        public bool Tourniquet => _tourniquet;

        /// <summary>
        /// Gọi mỗi khung (sau hoạt ảnh) với các bit mất chi phải HIỆN; 0 là lành lặn hoặc người chơi tắt phần cụt chi.
        /// </summary>
        public void ApplyLost(int lost, bool bloody, bool tourniquet = false)
        {
            lost &= WoundMarks.LostMask;
            Lost = lost;
            if (bloody != _bloody || tourniquet != _tourniquet) // dựng lại mỏm
            {
                _bloody = bloody;
                _tourniquet = tourniquet;
                for (int i = 0; i < 4; i++)
                {
                    if (_zeroed[i] == null) continue;
                    DestroyObj(_stumps[i]);
                    Stumps(i);
                }
            }
            for (int i = 0; i < 4; i++)
            {
                bool want = (lost & WoundMarks.LimbBit[i]) != 0;
                if (want)
                {
                    Transform bone = _rig.GetBone(WoundMarks.LimbBone[i]);
                    if (_zeroed[i] == null)
                    {
                        _zeroed[i] = bone;
                        _scale[i] = bone.localScale;
                        _cutAt[i] = Time.time;
                        Stumps(i);
                    }
                    bone.localScale = Vector3.zero;
                }
                else if (_zeroed[i] != null)
                {
                    _zeroed[i].localScale = _scale[i];
                    _zeroed[i] = null;
                    DestroyObj(_stumps[i]);
                }
            }
        }

        private void Stumps(int limb)
        {
            _sent = uint.MaxValue; // renderer mới chưa có giá trị
            _stumps[limb] = SoldierStump.Attach(this, limb, _zeroed[limb], _bloody, _tourniquet);
            _stumpRenderers[limb] = _stumps[limb] != null ? _stumps[limb].GetComponentsInChildren<Renderer>() : new Renderer[0];
        }

        private void OnDisable()
        {
            if (!Alive) { ClearMarks(); ApplyLost(0, false); } // xác bị ẩn: lần hồi sinh sau lành lặn
        }

        private static void DestroyObj(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Destroy(o);
            else DestroyImmediate(o);
        }
    }
}
