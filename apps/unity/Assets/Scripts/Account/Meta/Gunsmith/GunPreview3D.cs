// Xem trước súng 3D trong Gunsmith: dựng mô hình súng (GLB), ống ngắm và phụ kiện đầu nòng đã chọn, phủ skin, xoay 360° bằng chuột,
// cuộn để phóng to, vẽ vào RenderTexture bằng camera riêng. Sân khấu đặt xa gốc toạ độ, chỉ camera xem trước thấy (layer riêng),
// đèn điểm tầm ngắn nên không ảnh hưởng cảnh sảnh. Hủy khi đóng màn.
// TS: apps/client/src/gunsmith/GunsmithScreen.tsx dòng 24–93 (Centered, GunStage)
using System;
using System.Collections.Generic;
using TenTides.Core.Meta;
using TenTides.Core.Weapons;
using TenTides.Weapons;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TenTides.Account.Meta.Gunsmith
{
    public sealed class GunPreview3D : IDisposable
    {
        public const int TextureWidth = 768;
        public const int TextureHeight = 1024;

        /// <summary>Layer riêng cho sân khấu xem trước (layer cuối của Unity, dự án chưa dùng).</summary>
        public const int PreviewLayer = 31;

        public const float MinDistance = 1.0f;
        public const float MaxDistance = 3.6f;

        /// <summary>
        /// Cho phép dựng ống ngắm/đầu nòng/thân súng thủ tục (GunSpecs.BuildProcedural*) ngoài Play mode. Các hàm đó gọi Object.Destroy
        /// (lỗi trong Edit mode), nên mặc định tắt: test EditMode không dính lỗi; công cụ chụp ảnh bật lên để thấy phụ kiện.
        /// </summary>
        public static bool AllowProceduralInEditMode { get; set; }

        private static bool CanBuildProcedural => Application.isPlaying || AllowProceduralInEditMode;

        private static readonly Vector3 StagePos = new Vector3(500f, 500f, 500f);

        private readonly WeaponDatabase _db;
        private readonly WeaponTables _tables;
        private readonly GameObject _stage;
        private readonly Camera _camera;
        private readonly Transform _modelHolder;
        private readonly RenderTexture _rt;
        private readonly List<Material> _created = new List<Material>();
        private readonly List<Material> _neon = new List<Material>();
        private readonly List<Color> _neonBase = new List<Color>();
        private readonly Dictionary<string, Texture2D> _tiles = new Dictionary<string, Texture2D>();
        private GameObject _model;
        private float _yaw = 35f;
        private float _pitch = 14f;
        private float _distance = 2.4f;
        private float _clock;
        private bool _disposed;

        public GunPreview3D(WeaponDatabase db, WeaponTables tables)
        {
            _db = db;
            _tables = tables;
            _rt = new RenderTexture(TextureWidth, TextureHeight, 24, RenderTextureFormat.ARGB32) { name = "GunsmithPreviewRT", antiAliasing = 4 };
            _rt.Create();
            _stage = new GameObject("GunsmithPreviewStage") { hideFlags = HideFlags.HideAndDontSave };
            _stage.transform.position = StagePos;
            _modelHolder = new GameObject("Model").transform;
            _modelHolder.SetParent(_stage.transform, false);

            var camGo = new GameObject("GunsmithPreviewCamera");
            camGo.transform.SetParent(_stage.transform, false);
            _camera = camGo.AddComponent<Camera>();
            _camera.enabled = false;
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = new Color(0.031f, 0.051f, 0.071f, 1f);
            _camera.cullingMask = 1 << PreviewLayer;
            _camera.fieldOfView = 35f;
            _camera.nearClipPlane = 0.02f;
            _camera.farClipPlane = 20f;
            _camera.targetTexture = _rt;

            AddLight("Key", new Vector3(1.6f, 2.2f, 1.2f), new Color(1f, 0.96f, 0.9f), 2.6f);
            AddLight("Rim", new Vector3(-1.8f, 0.8f, -1.4f), new Color(0.6f, 0.78f, 1f), 1.4f);
            AddLight("Fill", new Vector3(0.2f, -0.6f, 1.8f), new Color(1f, 0.9f, 0.8f), 0.7f);
        }

        public RenderTexture Texture => _rt;

        /// <summary>Đã dựng được mô hình (kho vũ khí có GLB hoặc mô hình thủ tục cho khẩu này).</summary>
        public bool HasModel => _model != null;

        public float Yaw => _yaw;
        public float Pitch => _pitch;
        public float Distance => _distance;
        public string WeaponId { get; private set; } = "";
        public string SkinId { get; private set; } = "";
        public string Attachments { get; private set; } = "";
        public string Sight { get; private set; } = "";

        /// <summary>Số renderer của súng đã được phủ vật liệu skin (cho test).</summary>
        public int SkinnedRenderers { get; private set; }

        private void AddLight(string name, Vector3 local, Color color, float intensity)
        {
            var go = new GameObject("Light_" + name);
            go.transform.SetParent(_stage.transform, false);
            go.transform.localPosition = local;
            Light l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = color;
            l.intensity = intensity;
            l.range = 7f;
            l.shadows = LightShadows.None;
        }

        /// <summary>Dựng lại súng theo khẩu, ống ngắm, chuỗi phụ kiện "comp,vgrip,..." và skin ("" là mặc định).</summary>
        public void Show(string weaponId, string sightId, string atts, string skinId)
        {
            if (_disposed) return;
            WeaponId = weaponId ?? "";
            Sight = sightId ?? "";
            Attachments = atts ?? "";
            SkinId = skinId ?? "";
            ClearModel();
            if (_tables == null || !_tables.Catalog.Weapons.TryGetValue(WeaponId, out WeaponDef def)) return;

            GunSpecs.Spec spec = GunSpecs.Get(WeaponId);
            // Không có GLB lẫn vật liệu thủ tục (chưa có kho vũ khí): không dựng, màn hiện "chưa có mô hình 3D".
            bool hasPrefab = _db != null && _db.GetGunPrefab(WeaponId) != null;
            if (!hasPrefab && (_db == null || _db.proceduralGunMaterial == null || !CanBuildProcedural)) return;
            _model = new GameObject("Gun_" + WeaponId);
            _model.transform.SetParent(_modelHolder, false);
            Transform root = _model.transform;

            // Thân súng: GLB nếu có, không thì mô hình thủ tục.
            GameObject prefab = _db != null ? _db.GetGunPrefab(WeaponId) : null;
            Transform body = new GameObject("Body").transform;
            body.SetParent(root, false);
            Transform mag = null;
            bool real = prefab != null;
            if (real)
            {
                GameObject inst = Object.Instantiate(prefab, body, false);
                inst.name = "Model";
                mag = FindChild(inst.transform, "mag");
            }
            else
            {
                GunSpecs.BuildProceduralGun(body, WeaponId, def.Class, _db != null ? _db.proceduralGunMaterial : null, out mag, out _);
            }

            bool extMag = HasAtt(Attachments, "extmag") || HasAtt(Attachments, "extquick");
            if (mag != null && extMag) mag.localScale = Vector3.Scale(mag.localScale, new Vector3(1f, 1.35f, 1f));

            // Skin phủ lên thân súng (không phủ ống ngắm, đầu nòng).
            SkinnedRenderers = ApplySkin(body, SkinId);

            GunManifestModel manifest = null;
            _tables.ManifestModels.TryGetValue("gun_" + WeaponId, out manifest);
            Vector3 muzzle = spec.Muzzle;
            if (real && manifest != null && manifest.Anchors.TryGetValue("muzzle", out Vector3 mAnc)) muzzle = new Vector3(-mAnc.x, mAnc.y, mAnc.z);
            Vector3 rail = GunSpecs.RailMount(WeaponId);
            if (real && manifest != null && manifest.Anchors.TryGetValue("rail", out Vector3 rAnc)) rail = new Vector3(-rAnc.x, rAnc.y, rAnc.z);

            // Đầu nòng: bù giật, che lửa, giảm thanh, choke.
            foreach (string id in Attachments.Split(','))
            {
                if (id != "comp" && id != "flashhider" && id != "suppressor" && id != "choke") continue;
                var node = new GameObject("Muzzle_" + id).transform;
                node.SetParent(root, false);
                node.localPosition = muzzle;
                GameObject mp = _db != null ? _db.GetMuzzlePrefab(id) : null;
                if (mp != null) Object.Instantiate(mp, node, false);
                else if (CanBuildProcedural) GunSpecs.BuildProceduralMuzzleAttachment(node, id, def.Class == "pistol", _db != null ? _db.proceduralGunMaterial : null);
                break;
            }

            // Ống ngắm.
            if (!string.IsNullOrEmpty(Sight))
            {
                var node = new GameObject("Sight_" + Sight).transform;
                node.SetParent(root, false);
                node.localPosition = rail;
                GameObject sp = _db != null ? _db.GetSightPrefab(Sight) : null;
                if (sp != null) Object.Instantiate(sp, node, false);
                else if (CanBuildProcedural) GunSpecs.BuildProceduralSight(node, Sight, _db != null ? _db.proceduralGunMaterial : null);
            }

            SetLayerRecursive(_model, PreviewLayer);
            Centre();
        }

        private static bool HasAtt(string atts, string id)
        {
            foreach (string a in (atts ?? "").Split(','))
                if (a == id) return true;
            return false;
        }

        private static Transform FindChild(Transform t, string name)
        {
            if (t.name == name) return t;
            for (int i = 0; i < t.childCount; i++)
            {
                Transform f = FindChild(t.GetChild(i), name);
                if (f != null) return f;
            }

            return null;
        }

        private static void SetLayerRecursive(GameObject go, int layer)
        {
            go.layer = layer;
            for (int i = 0; i < go.transform.childCount; i++) SetLayerRecursive(go.transform.GetChild(i).gameObject, layer);
        }

        /// <summary>Đặt tâm khung bao về gốc (xoay quanh giữa súng) và thu phóng cho súng dài chừng 1 đơn vị.</summary>
        private void Centre()
        {
            _modelHolder.localScale = Vector3.one;
            _modelHolder.localPosition = Vector3.zero;
            var rends = _model.GetComponentsInChildren<Renderer>();
            if (rends.Length == 0) return;
            Bounds b = rends[0].bounds;
            for (int i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);
            float size = Mathf.Max(0.35f, Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z)));
            float k = 1f / size;
            _modelHolder.localScale = Vector3.one * k;
            _modelHolder.position = StagePos - (b.center - _modelHolder.position) * k;
        }

        private int ApplySkin(Transform body, string skinId)
        {
            ReleaseMaterials();
            if (string.IsNullOrEmpty(skinId) || !Skins.ById.TryGetValue(skinId, out SkinDef skin)) return 0;
            int n = 0;
            foreach (Renderer r in body.GetComponentsInChildren<Renderer>())
            {
                Material[] mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    Material m = MakeSkinMaterial(mats[i], skin);
                    if (m != null) mats[i] = m;
                }

                r.sharedMaterials = mats;
                n++;
            }

            return n;
        }

        private Material MakeSkinMaterial(Material source, SkinDef skin)
        {
            if (source == null) return null;
            // Vật liệu của GLB dùng shader glTF (không có _BaseColor...): lấy vật liệu URP Lit của kho vũ khí làm khuôn.
            Material template = URPTemplate() ?? source;
            var m = new Material(template) { name = "skin_" + skin.Id, hideFlags = HideFlags.HideAndDontSave };
            _created.Add(m);
            SkinFinish f = skin.Finish;
            Color baseColor = Color.white;
            float metallic = 0.3f, smooth = 0.45f;
            Texture2D tile = null;
            switch (f.Kind)
            {
                case SkinFinishKind.Solid:
                    baseColor = MetaColor.Hex(f.Color);
                    metallic = (float)f.Metalness;
                    smooth = 1f - (float)f.Roughness;
                    break;
                case SkinFinishKind.Gold:
                    baseColor = new Color(0.96f, 0.76f, 0.26f);
                    metallic = 1f;
                    smooth = 0.82f;
                    break;
                case SkinFinishKind.Chrome:
                    baseColor = new Color(0.9f, 0.92f, 0.95f);
                    metallic = 1f;
                    smooth = 0.95f;
                    break;
                case SkinFinishKind.Neon:
                    baseColor = new Color(0.04f, 0.05f, 0.07f);
                    metallic = 0.5f;
                    smooth = 0.6f;
                    break;
                default:
                    if (!_tiles.TryGetValue(skin.Id, out tile))
                    {
                        tile = SkinArt.BakeTile(f);
                        _tiles[skin.Id] = tile;
                    }

                    break;
            }

            SetColor(m, "_BaseColor", baseColor);
            SetColor(m, "_Color", baseColor);
            if (tile != null)
            {
                if (m.HasProperty("_BaseMap")) { m.SetTexture("_BaseMap", tile); m.SetTextureScale("_BaseMap", new Vector2(3f, 3f)); }
                if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", tile);
            }
            else
            {
                if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", null);
            }

            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
            if (m.HasProperty("_BumpMap")) m.SetTexture("_BumpMap", null);
            if (f.Kind == SkinFinishKind.Neon && m.HasProperty("_EmissionColor"))
            {
                Color glow = MetaColor.Hex(f.Color) * (float)Math.Max(0.3, f.Glow * 0.28);
                // Thân tối pha ít màu skin để còn thấy hình khối dưới ánh sáng.
                Color tint = MetaColor.Hex(f.Color);
                SetColor(m, "_BaseColor", new Color(tint.r * 0.12f + 0.02f, tint.g * 0.12f + 0.02f, tint.b * 0.12f + 0.03f, 1f));
                m.EnableKeyword("_EMISSION");
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                m.SetColor("_EmissionColor", glow);
                if (m.HasProperty("_EmissionMap")) m.SetTexture("_EmissionMap", null);
                _neon.Add(m);
                _neonBase.Add(glow);
            }
            else if (m.HasProperty("_EmissionColor"))
            {
                m.SetColor("_EmissionColor", Color.black);
            }

            return m;
        }

        private Material URPTemplate()
        {
            if (_db == null) return null;
            foreach (Material t in new[] { _db.proceduralGunMaterial, _db.GetGearMaterial("metal"), _db.GetGearMaterial("poly"), _db.GetGearMaterial("steel") })
                if (t != null && t.HasProperty("_BaseColor") && t.HasProperty("_Metallic")) return t;
            return null;
        }

        private static void SetColor(Material m, string prop, Color c)
        {
            if (m.HasProperty(prop)) m.SetColor(prop, c);
        }

        private void ReleaseMaterials()
        {
            foreach (Material m in _created)
                if (m != null) Object.DestroyImmediate(m);
            _created.Clear();
            _neon.Clear();
            _neonBase.Clear();
        }

        private void ClearModel()
        {
            if (_model != null) Object.DestroyImmediate(_model);
            _model = null;
            SkinnedRenderers = 0;
            ReleaseMaterials();
        }

        // ------------------------------------------------------------------ điều khiển

        /// <summary>Kéo chuột: xoay quanh súng (dx, dy điểm ảnh).</summary>
        public void Drag(float dx, float dy)
        {
            _yaw = Mathf.Repeat(_yaw - dx * 0.4f, 360f);
            _pitch = Mathf.Clamp(_pitch + dy * 0.3f, -60f, 80f);
        }

        /// <summary>Cuộn: dương là kéo ra xa (như OrbitControls).</summary>
        public void Zoom(float delta)
        {
            _distance = Mathf.Clamp(_distance * (1f + delta * 0.08f), MinDistance, MaxDistance);
        }

        /// <summary>Bước thời gian: tự xoay chậm khi không kéo, nhịp sáng skin neon, vẽ ra RenderTexture.</summary>
        public void Tick(float dt, bool autoRotate)
        {
            if (_disposed) return;
            _clock += dt;
            if (autoRotate) _yaw = Mathf.Repeat(_yaw + 5.4f * dt, 360f);
            if (_neon.Count > 0)
            {
                // Nhịp sáng skin neon (pulseNeon của bản web): 0,75–1,25 lần.
                float k = 1f + 0.25f * Mathf.Sin(_clock * 3.1f);
                for (int i = 0; i < _neon.Count; i++) if (_neon[i] != null) _neon[i].SetColor("_EmissionColor", _neonBase[i] * k);
            }

            Render();
        }

        /// <summary>Vẽ một khung theo góc và khoảng cách hiện tại.</summary>
        public void Render()
        {
            if (_disposed) return;
            Quaternion rot = Quaternion.Euler(_pitch, _yaw, 0f);
            Transform ct = _camera.transform;
            ct.position = StagePos + rot * new Vector3(0f, 0f, -_distance);
            ct.rotation = rot;
            _camera.Render();
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            ClearModel();
            foreach (Texture2D t in _tiles.Values)
                if (t != null) Object.DestroyImmediate(t);
            _tiles.Clear();
            if (_camera != null) _camera.targetTexture = null;
            if (_stage != null) Object.DestroyImmediate(_stage);
            if (_rt != null)
            {
                _rt.Release();
                Object.DestroyImmediate(_rt);
            }
        }
    }
}
