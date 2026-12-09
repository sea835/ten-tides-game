using System.Collections.Generic;
using UnityEngine;

namespace TenTides.Voice
{
    /// <summary>
    /// Biểu tượng micro trên đầu người đang nói: một bộ quad cố định (không tạo mới mỗi khung), quay mặt về camera,
    /// to dần theo khoảng cách. Nói thường chỉ hiện trong tầm nghe; bộ đàm thì đồng đội thấy ở mọi khoảng cách (xanh lá).
    /// </summary>
    // TS: apps/client/src/game/voice/VoiceHeads.tsx dòng 46–102
    public sealed class VoiceHeadsView : MonoBehaviour
    {
        private const string ShaderName = "Sprites/Default";

        private readonly List<VoiceHead> _heads = new List<VoiceHead>(VoiceConstants.HeadPool);
        private readonly Transform[] _quads = new Transform[VoiceConstants.HeadPool];
        private readonly MeshRenderer[] _renderers = new MeshRenderer[VoiceConstants.HeadPool];
        private VoiceController _controller;
        private Mesh _mesh;
        private Material _normal, _radio;
        private Transform _root;

        public int ActiveCount { get; private set; }

        public void Bind(VoiceController controller)
        {
            _controller = controller;
        }

        private void Build()
        {
            if (_root != null) return;
            Shader sh = TenTides.Settings.ShaderLibrary.Find(ShaderName);
            if (sh == null) return;
            _root = new GameObject("VoiceHeads").transform;
            _root.SetParent(transform, false);
            _mesh = new Mesh { name = "voice_head_quad", hideFlags = HideFlags.HideAndDontSave };
            _mesh.vertices = new[] { new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f), new Vector3(0.5f, 0.5f, 0f) };
            _mesh.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f) };
            _mesh.triangles = new[] { 0, 2, 1, 2, 3, 1 };
            _mesh.RecalculateBounds();
            _normal = new Material(sh) { name = "voice_head_normal", mainTexture = VoiceIcons.Mic, color = Color.white, hideFlags = HideFlags.HideAndDontSave };
            _radio = new Material(sh) { name = "voice_head_radio", mainTexture = VoiceIcons.Mic, color = new Color(0.553f, 1f, 0.604f, 1f), hideFlags = HideFlags.HideAndDontSave };
            for (int i = 0; i < _quads.Length; i++)
            {
                var go = new GameObject("head" + i);
                go.transform.SetParent(_root, false);
                go.AddComponent<MeshFilter>().sharedMesh = _mesh;
                MeshRenderer mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = _normal;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                go.SetActive(false);
                _quads[i] = go.transform;
                _renderers[i] = mr;
            }
        }

        private void OnDestroy()
        {
            if (_mesh != null) Destroy(_mesh);
            if (_normal != null) Destroy(_normal);
            if (_radio != null) Destroy(_radio);
        }

        private void LateUpdate()
        {
            if (_controller == null || _controller.Session == null) return;
            Camera cam = Camera.main;
            if (!_controller.Port.TryGetBodyPosition(_controller.Port.MyId, out Vector3 listener))
            {
                listener = cam != null ? cam.transform.position : Vector3.zero;
            }
            VoiceHeadsModel.Build(_controller.Port, _controller.Session.Talking, _controller.Settings.Current, listener, VoiceHeadsModel.Pulse(Time.timeAsDouble), _heads);
            Apply(_heads, cam);
        }

        /// <summary>Đặt các quad theo danh sách biểu tượng (quay mặt về <paramref name="cam"/>). Cũng dùng cho ảnh kiểm.</summary>
        public void Apply(IReadOnlyList<VoiceHead> heads, Camera cam)
        {
            Build();
            if (_root == null) return;
            Quaternion face = cam != null ? cam.transform.rotation : Quaternion.identity;
            for (int i = 0; i < _quads.Length; i++)
            {
                bool on = i < heads.Count;
                if (_quads[i].gameObject.activeSelf != on) _quads[i].gameObject.SetActive(on);
                if (!on) continue;
                VoiceHead h = heads[i];
                _quads[i].SetPositionAndRotation(h.Position, face);
                _quads[i].localScale = Vector3.one * h.Scale;
                Material want = h.Radio ? _radio : _normal;
                if (_renderers[i].sharedMaterial != want) _renderers[i].sharedMaterial = want;
            }
            ActiveCount = Mathf.Min(heads.Count, _quads.Length);
        }
    }
}
