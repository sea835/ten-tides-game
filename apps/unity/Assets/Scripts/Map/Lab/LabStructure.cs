using System.Collections.Generic;
using TenTides.Net;
using TenTides.Net.Schema;
using UnityEngine;
using UnityEngine.Rendering;

namespace TenTides.Map.Lab
{
    /// <summary>Thứ tự ô trong bảng màu đèn.</summary>
    internal enum LabLamp { White, Cyan, Green, Red, Dark }

    /// <summary>Nguồn điện của khu nghiên cứu: đèn phát sáng, 4 đèn thật không bóng, độ sẫm tầng trệt, máy phát.</summary>
    public sealed class LabStructure : MonoBehaviour
    {
        /// <summary>Tỉ lệ màu vật liệu tầng trệt khi mất điện.</summary>
        public const float DarkScale = 0.25f;

        /// <summary>Nửa bề ngang / sâu / cao của vùng tối (lọt trong mặt ngoài tường) khi dữ liệu chưa có `war.power.dark`.</summary>
        private static readonly Vector3 DarkHalf = new Vector3(19.85f, 7.8f, 11.85f);
        /// <summary>Phần ánh sáng gián tiếp mất đi trong vùng tối (TenTidesSkyVis.shader).</summary>
        private const float DarkStrength = 0.93f;

        private static readonly int DarkCenterId = Shader.PropertyToID("_TT_DarkCenter");
        private static readonly int DarkBoxId = Shader.PropertyToID("_TT_DarkBox");
        private static readonly bool ForcedOff = SmokePowerOff(System.Environment.GetCommandLineArgs());

        /// <summary>Khu nghiên cứu của bản đồ đang chơi.</summary>
        public static LabStructure Current { get; private set; }

        /// <summary>Lượt độ hở trời đang chạy (SkyVisibilityHook đặt): vùng tối làm bằng ánh gián tiếp, vật liệu giữ nguyên.</summary>
        public static bool ScreenDark { get; set; }

        private NetClient _net;
        private float _nextPoll;
        private bool _screenDarkUsed;

        private static readonly Vector3[] LightSpots = // toạ độ Unity cục bộ
        {
            new Vector3(0f, 5.6f, 0f), new Vector3(11.6f, 2.7f, 0f), new Vector3(-11.6f, 2.7f, 0f), new Vector3(0f, 2.7f, -8.6f),
        };

        private readonly Light[] _lights = new Light[4];
        private Material _lamps;
        private MeshRenderer _shell, _inside;
        private Texture2D _on, _off;
        private GameObject _generator, _generatorBroken;

        public bool Powered { get; private set; } = true;

        internal void BindMaterials(Material lamps, MeshRenderer shell, MeshRenderer inside, LoadedMap loaded)
        {
            _lamps = lamps;
            _shell = shell;
            _inside = inside;
            _on = LabTextures.Lamps(loaded, true);
            _off = LabTextures.Lamps(loaded, false);
        }

        /// <summary>
        /// Ghi đè theo renderer, không sửa vật liệu: hệ bề mặt ướt thay renderer sang bản sao vật liệu của nó.
        /// </summary>
        private void Dim(bool on)
        {
            var block = new MaterialPropertyBlock();
            Material[] mats = _inside.sharedMaterials;
            _screenDarkUsed = ScreenDark;
            for (int i = 0; i < mats.Length; i++)
            {
                // Có lượt độ hở trời thì không hạ màu nền: đèn pin phải soi ra đúng màu.
                if (on || ScreenDark) { _inside.SetPropertyBlock(null, i); continue; }
                Color c = mats[i].GetColor("_BaseColor") * DarkScale;
                c.a = 1f;
                block.SetColor("_BaseColor", c);
                block.SetFloat("_Smoothness", 0.05f); // nền sẫm mà bóng thì vẫn phản chiếu trời
                block.SetFloat("_TT_EdgeWear", 0f);   // vệt sờn cạnh không theo màu nền, trong tối thành đốm trắng
                _inside.SetPropertyBlock(block, i);
            }

            // Kính phản chiếu trời sáng rực giữa phòng tối.
            mats = _shell.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
            {
                if (mats[i].renderQueue < (int)RenderQueue.Transparent) continue;
                if (on) { _shell.SetPropertyBlock(null, i); continue; }
                block.Clear();
                block.SetColor("_BaseColor", new Color(0.04f, 0.06f, 0.08f, 0.25f));
                block.SetFloat("_Smoothness", 0.1f);
                block.SetFloat("_Metallic", 0f);
                _shell.SetPropertyBlock(block, i);
            }
        }

        /// <summary>Gọi sau <see cref="BindMaterials"/>: đặt đèn thật, dựng hai mô hình máy phát rồi bật điện.</summary>
        internal void BindScene(LoadedMap loaded, IReadOnlyDictionary<string, Material> surfaceMaterials)
        {
            for (int i = 0; i < _lights.Length; i++)
            {
                var go = new GameObject("LabLight" + i);
                go.transform.SetParent(transform, false);
                go.transform.localPosition = LightSpots[i];
                Light l = _lights[i] = go.AddComponent<Light>();
                l.type = LightType.Point;
                l.shadows = LightShadows.None;
            }
            _generator = LabGenerator.Build(transform, false, loaded, surfaceMaterials);
            _generatorBroken = LabGenerator.Build(transform, true, loaded, surfaceMaterials);
            Current = this;
            SetPower(true);
        }

        public Vector3 GeneratorPosition => transform.TransformPoint(new Vector3(20.9f, 0f, 4f)); // LabGenerator (x nội dung đảo)

        /// <summary>Điểm này có đang nằm trong vùng mất điện không.</summary>
        public static bool IsDark(Vector3 world)
        {
            if (Current == null || Current.Powered) return false;
            Vector3 p = Current.transform.InverseTransformPoint(world);
            return Mathf.Abs(p.x) <= DarkHalf.x && Mathf.Abs(p.z) <= DarkHalf.z && p.y < DarkHalf.y && p.y > -1f;
        }

        /// <summary>Cờ chụp <c>-tt-power off</c>, chỉ trong bản smoke.</summary>
        public static bool SmokePowerOff(string[] args)
        {
            int i = System.Array.IndexOf(args, "-tt-power");
            return i >= 0 && i + 1 < args.Length && args[i + 1] == "off" && System.Array.IndexOf(args, "-tt-smoke") >= 0;
        }

        /// <summary>Cứ 1/4 giây so với `FlagState.power` (người vào sau cũng thấy đúng).</summary>
        private void Update()
        {
            if (ScreenDark != _screenDarkUsed && !Powered) Dim(false);
            if (Time.unscaledTime < _nextPoll) return;
            _nextPoll = Time.unscaledTime + 0.25f;
            if (_net == null) _net = FindFirstObjectByType<NetClient>();
            bool powered = !ForcedOff;
            if (_net != null && _net.IsConnected && _net.Room?.State?.flags != null)
            {
                foreach (var kv in _net.Room.State.flags)
                    if (kv.Value != null && !((FlagState)kv.Value).power) powered = false;
            }
            else if (!ForcedOff) return;
            if (powered != Powered) SetPower(powered);
        }

        private void OnDestroy()
        {
            if (Current != this) return;
            Current = null;
            Shader.SetGlobalVector(DarkCenterId, Vector4.zero);
        }

        public void SetPower(bool on)
        {
            Powered = on;
            _lamps.SetTexture("_BaseMap", on ? _on : _off);
            _lamps.SetColor("_BaseColor", Color.white * (on ? 1.3f : 1.4f));
            Dim(on);
            Vector3 c = transform.position, axis = transform.right;
            Shader.SetGlobalVector(DarkCenterId, new Vector4(c.x, c.y + DarkHalf.y, c.z, on ? 0f : DarkStrength));
            Shader.SetGlobalVector(DarkBoxId, new Vector4(axis.x, axis.z, DarkHalf.x, DarkHalf.z));
            for (int i = 0; i < _lights.Length; i++)
            {
                Light l = _lights[i];
                if (l == null) continue;
                l.color = on ? new Color(0.88f, 0.94f, 1f) : new Color(1f, 0.1f, 0.06f);
                l.intensity = on ? (i == 0 ? 9f : 3f) : (i == 0 ? 0.8f : 0.35f);
                l.range = on ? (i == 0 ? 14f : 12f) : 7f;
            }
            if (_generator != null) _generator.SetActive(on);
            if (_generatorBroken != null) _generatorBroken.SetActive(!on);
        }
    }
}
