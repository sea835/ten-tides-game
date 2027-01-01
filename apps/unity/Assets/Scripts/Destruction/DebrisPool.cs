using System;
using System.Collections.Generic;
using TenTides.Core.Combat;
using TenTides.Core.Destruction;
using TenTides.Core.Gadgets;
using TenTides.Core.MapGen;
using TenTides.Map;
using TenTides.Net;
using TenTides.WreckSmoke;
using UnityEngine;
using UnityEngine.Rendering;

namespace TenTides.DestructionView
{
    /// <summary>
    /// Pool toàn bộ mảnh vỡ bay theo Core DebrisFlight (tối đa 320 cục, vòng đệm không cấp phát mỗi khung),
    /// bụi sập nhà/nổ (160 hạt) và lớp phủ sạm màu cho các khối đang hư (64 khối).
    /// </summary>
    public sealed class DebrisPool : MonoBehaviour
    {
        public const int MaxDebris = 320;
        public const int MaxDust = 160;
        public const int MaxDamagedOverlays = 64;

        private struct DebrisSlot
        {
            public bool Active;
            public GameObject Go;
            public MeshRenderer Renderer;
            public DebrisChunk Chunk;
            public double Age;
        }

        private struct DustSlot
        {
            public bool Active;
            public Vector3 OriginUnity;
            public float Age;
            public float Rot;
            public uint Seed;
            public float Life;
            public float BaseSize;
            public float RiseSpeed;
            public Color BaseColor;
        }

        private struct OverlaySlot
        {
            public bool Active;
            public int BoxIndex;
            public GameObject Go;
            public MeshRenderer Renderer;
        }

        private readonly DebrisSlot[] _debris = new DebrisSlot[MaxDebris];
        private readonly DustSlot[] _dust = new DustSlot[MaxDust];
        private readonly OverlaySlot[] _overlays = new OverlaySlot[MaxDamagedOverlays];

        private int _debrisRing;
        private int _dustRing;
        private bool _prewarmed;

        private Transform _debrisRoot;
        private Transform _dustRoot;
        private Transform _overlaysRoot;

        private Mesh _icoMesh;
        private ParticleSystem _dustPs;
        private ParticleSystem.Particle[] _dustParticles;
        private Mesh _cubeMesh;
        private Material _debrisMat;
        private Material _dustMat;
        private Material _overlayMat;
        private MaterialPropertyBlock _mpb;
        private readonly Dictionary<int, Material> _chunkMats = new Dictionary<int, Material>();

        private readonly System.Random _rng = new System.Random(1337);
        private Func<double> _defaultRand;
        private Func<double, double, double, double> _defaultFloorAt;
        private ITerrain _terrain = new FlatTerrain();
        private BoxIndex _boxIndex;
        private readonly List<UnityEngine.Object> _ownedAssets = new List<UnityEngine.Object>();

        public int TotalPooledCount => MaxDebris + MaxDust + MaxDamagedOverlays;
        public int ActiveDebrisCount => CountActiveDebris();
        public int ActiveDustCount => CountActiveDust();
        /// <summary>Vật liệu khói lit dùng cho bụi (cùng Mat_Fx_SmokeLit với SmokeFx); null khi chưa Prewarm.</summary>
        public Material DustMaterial => _dustMat;
        public ParticleSystem DustParticleSystem => _dustPs;
        public int ActiveOverlayCount => CountActiveOverlays();

        private void Awake()
        {
            _defaultRand = () => _rng.NextDouble();
            _defaultFloorAt = DefaultFloorAt;
        }

        private void OnDestroy()
        {
            for (int i = _ownedAssets.Count - 1; i >= 0; i--)
            {
                UnityEngine.Object obj = _ownedAssets[i];
                if (obj != null)
                {
                    if (Application.isPlaying) Destroy(obj);
                    else DestroyImmediate(obj);
                }
            }
            _ownedAssets.Clear();
        }

        public void SetWorldProbe(ITerrain terrain, BoxIndex boxIndex = null)
        {
            _terrain = terrain ?? new FlatTerrain();
            _boxIndex = boxIndex;
        }

        public void Prewarm()
        {
            if (_prewarmed) return;
            _prewarmed = true;
            _defaultRand ??= () => _rng.NextDouble();
            _defaultFloorAt ??= DefaultFloorAt;
            _mpb ??= new MaterialPropertyBlock();

            EnsureAssets();

            _debrisRoot = CreateGroup("Pool_DebrisChunks");
            _dustRoot = CreateGroup("Pool_DestructionDust");
            BuildDustParticles();
            _overlaysRoot = CreateGroup("Pool_DamagedBoxOverlays");

            for (int i = 0; i < MaxDebris; i++)
            {
                var go = new GameObject($"Debris_{i}");
                go.transform.SetParent(_debrisRoot, false);
                var mf = go.AddComponent<MeshFilter>();
                mf.sharedMesh = _icoMesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = _debrisMat;
                mr.shadowCastingMode = ShadowCastingMode.On;
                mr.receiveShadows = true;
                go.SetActive(false);
                _debris[i].Go = go;
                _debris[i].Renderer = mr;
            }

            for (int i = 0; i < MaxDamagedOverlays; i++)
            {
                var go = new GameObject($"DamageOverlay_{i}");
                go.transform.SetParent(_overlaysRoot, false);
                var mf = go.AddComponent<MeshFilter>();
                mf.sharedMesh = _cubeMesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = _overlayMat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                go.SetActive(false);
                _overlays[i].Go = go;
                _overlays[i].Renderer = mr;
                _overlays[i].BoxIndex = -1;
            }
        }

        /// <summary>
        /// Sinh mảnh vỡ vụ nổ theo đúng Core DebrisFlight.Spawn.
        /// Trả về chỉ số khe đầu tiên và số lượng mảnh vừa ghi vào pool (tiện đối chiếu trong test).
        /// </summary>
        public int SpawnBlast(
            double webX,
            double webY,
            double webZ,
            bool big,
            string quality = "medium",
            Func<double> rand = null,
            Func<double, double, double, double> floorAt = null,
            Color? tint = null)
        {
            Prewarm();
            Func<double> r = rand ?? _defaultRand;
            Func<double, double, double, double> f = floorAt ?? _defaultFloorAt;
            List<DebrisChunk> chunks = DebrisFlight.Spawn(webX, webY, webZ, big, quality, r, f);
            Color baseCol = tint ?? DestructionUtils.DefaultDirtColor;

            for (int i = 0; i < chunks.Count; i++)
            {
                DebrisChunk c = chunks[i];
                float shadeMul = 0.8f + (float)c.Shade * 0.35f;
                Color cCol = new Color(baseCol.r * shadeMul, baseCol.g * shadeMul, baseCol.b * shadeMul, 1f);
                SpawnChunkInternal(in c, cCol);
            }
            return chunks.Count;
        }

        /// <summary>
        /// Sinh mảnh gạch/gỗ/bê tông khi một khối bản đồ vỡ hẳn (level == 255).
        /// </summary>
        public void SpawnBoxBreak(BoxPlacement b, string quality, bool collapse)
        {
            if (b == null) return;
            Prewarm();
            double vol = Math.Max(0.1, (double)b.w * b.h * b.d);
            double qScale = quality == "low" ? 0.5 : (quality == "high" ? 1.2 : 1.0);
            int count = (int)Core.JsMath.Round(Math.Min(collapse ? 10.0 : 18.0, Math.Max(4.0, vol * 12.0)) * qScale);
            Color baseCol = DestructionUtils.DebrisColorOf(b.mat);
            double cr = Math.Cos(b.rot);
            double sr = Math.Sin(b.rot);

            for (int k = 0; k < count; k++)
            {
                double u = (_rng.NextDouble() - 0.5) * b.w;
                double v = (_rng.NextDouble() - 0.5) * b.d;
                double x0 = b.x + u * cr + v * sr;
                double z0 = b.z - u * sr + v * cr;
                double y0 = b.y + (_rng.NextDouble() - 0.5) * b.h;
                double a = _rng.NextDouble() * Math.PI * 2.0;
                double speed = (collapse ? 1.2 : 3.5) * (0.3 + _rng.NextDouble() * 0.7);
                double vx = Math.Cos(a) * speed;
                double vz = Math.Sin(a) * speed;
                double vy = collapse ? -_rng.NextDouble() * 2.0 : 1.5 + _rng.NextDouble() * 3.5;
                double size = (b.mat == "wood" ? 0.09 : 0.12) + _rng.NextDouble() * (collapse ? 0.28 : 0.20);
                double tHit = DebrisFlight.HitTime(vy, y0, _defaultFloorAt(x0, z0, y0), size);
                double ground = _defaultFloorAt(x0 + vx * tHit, z0 + vz * tHit, y0 + 0.4);
                tHit = DebrisFlight.HitTime(vy, y0, ground, size);
                double vHit = DebrisFlight.G * tHit - vy;
                double bounce = vHit > 1.5 ? vHit * 0.28 : 0.0;
                double spin = 3.0 + _rng.NextDouble() * 8.0;
                double shade = _rng.NextDouble();

                var chunk = new DebrisChunk
                {
                    X0 = x0, Y0 = y0, Z0 = z0,
                    Vx = vx, Vy = vy, Vz = vz,
                    Life = 3.5 + _rng.NextDouble() * 1.5,
                    TLand = tHit,
                    GroundTop = ground + size * 0.5,
                    Bounce = bounce,
                    Spin = spin,
                    Size = size,
                    Shade = shade,
                    Rot1 = _rng.NextDouble() * 6.0,
                    Rot2 = _rng.NextDouble() * 6.0,
                };
                float shadeMul = 0.8f + (float)shade * 0.3f;
                SpawnChunkInternal(in chunk, new Color(baseCol.r * shadeMul, baseCol.g * shadeMul, baseCol.b * shadeMul, 1f));
            }

            if (!collapse)
            {
                int dustN = quality == "low" ? 1 : 3;
                for (int k = 0; k < dustN; k++)
                {
                    SpawnDust(
                        b.x + (_rng.NextDouble() - 0.5) * b.w,
                        b.y + (_rng.NextDouble() - 0.3) * b.h,
                        b.z + (_rng.NextDouble() - 0.5) * b.d,
                        (float)(1.2 + Math.Min(4.0, vol * 0.4)),
                        2.2f,
                        0.35f,
                        new Color(0.70f, 0.65f, 0.58f, 0.32f));
                }
            }
        }

        public void SpawnDust(double webX, double webY, double webZ, float size, float life, float riseSpeed, Color color)
        {
            Prewarm();
            int idx = _dustRing++ % MaxDust;
            ref DustSlot slot = ref _dust[idx];
            slot.Active = true;
            slot.OriginUnity = NetClient.WebToUnityPosition(webX, webY, webZ);
            slot.Age = 0f;
            slot.Life = Mathf.Max(0.1f, life);
            slot.BaseSize = Mathf.Max(0.1f, size);
            slot.RiseSpeed = riseSpeed;
            slot.BaseColor = color;
            slot.Rot = (float)_rng.NextDouble() * 360f;
            slot.Seed = (uint)_rng.Next(1, int.MaxValue);
        }

        public void SetDamagedOverlay(int boxIndex, BoxPlacement b, byte level)
        {
            Prewarm();
            if (b == null || level == 0 || level == 255)
            {
                ClearDamagedOverlay(boxIndex);
                return;
            }

            int found = -1;
            int free = -1;
            for (int i = 0; i < MaxDamagedOverlays; i++)
            {
                if (_overlays[i].Active && _overlays[i].BoxIndex == boxIndex)
                {
                    found = i;
                    break;
                }
                if (!_overlays[i].Active && free < 0)
                {
                    free = i;
                }
            }

            int idx = found >= 0 ? found : free;
            if (idx < 0) return; // Pool full

            ref OverlaySlot slot = ref _overlays[idx];
            slot.Active = true;
            slot.BoxIndex = boxIndex;
            slot.Go.transform.SetPositionAndRotation(
                NetClient.WebToUnityPosition(b.x, b.y, b.z),
                MapLoader.BoxRotation(b));
            slot.Go.transform.localScale = new Vector3(b.w + 0.015f, b.h + 0.015f, b.d + 0.015f);
            float alpha = Mathf.Clamp(0.55f * (level / 254f), 0.04f, 0.55f);
            ApplyColor(slot.Renderer, new Color(0.04f, 0.03f, 0.025f, alpha));
            if (!slot.Go.activeSelf) slot.Go.SetActive(true);
        }

        public void ClearDamagedOverlay(int boxIndex)
        {
            for (int i = 0; i < MaxDamagedOverlays; i++)
            {
                if (_overlays[i].Active && _overlays[i].BoxIndex == boxIndex)
                {
                    _overlays[i].Active = false;
                    _overlays[i].BoxIndex = -1;
                    if (_overlays[i].Go != null) _overlays[i].Go.SetActive(false);
                    return;
                }
            }
        }

        public void ClearAll()
        {
            for (int i = 0; i < MaxDebris; i++)
            {
                _debris[i].Active = false;
                if (_debris[i].Go != null) _debris[i].Go.SetActive(false);
            }
            for (int i = 0; i < MaxDust; i++)
            {
                _dust[i].Active = false;
            }
            if (_dustPs != null) _dustPs.SetParticles(_dustParticles, 0);
            for (int i = 0; i < MaxDamagedOverlays; i++)
            {
                _overlays[i].Active = false;
                _overlays[i].BoxIndex = -1;
                if (_overlays[i].Go != null) _overlays[i].Go.SetActive(false);
            }
            _debrisRing = 0;
            _dustRing = 0;
        }

        /// <summary>
        /// Bước mô phỏng mảnh vỡ và bụi trong dt giây (ZERO cấp phát bộ nhớ).
        /// </summary>
        public void Step(float dt)
        {
            if (!_prewarmed) return;
            double stepDt = dt;

            for (int i = 0; i < MaxDebris; i++)
            {
                ref DebrisSlot slot = ref _debris[i];
                if (!slot.Active) continue;

                slot.Age += stepDt;
                if (slot.Age >= slot.Chunk.Life || slot.Chunk.Life <= 0.0)
                {
                    slot.Active = false;
                    slot.Go.SetActive(false);
                    continue;
                }

                ApplyDebrisTransform(ref slot);
            }

            int live = 0;
            for (int i = 0; i < MaxDust; i++)
            {
                ref DustSlot slot = ref _dust[i];
                if (!slot.Active) continue;

                slot.Age += dt;
                float norm = slot.Age / slot.Life;
                if (norm >= 1f)
                {
                    slot.Active = false;
                    continue;
                }

                float grow = slot.BaseSize * (0.5f + Mathf.Sqrt(norm) * 1.3f);
                float fade = norm < 0.15f ? norm / 0.15f : 1f - Mathf.Pow((norm - 0.15f) / 0.85f, 1.5f);
                float scale = grow * (0.35f + 0.65f * fade);
                Color c = slot.BaseColor;
                c.a = slot.BaseColor.a * Mathf.Clamp01(fade);
                // Hạt billboard của khói lit (mép mềm); tự dựng từng khung nên không để hệ hạt tự già đi (tuổi thọ 1000 s).
                ref ParticleSystem.Particle p = ref _dustParticles[live++];
                p.position = new Vector3(slot.OriginUnity.x, slot.OriginUnity.y + slot.RiseSpeed * slot.Age, slot.OriginUnity.z);
                p.velocity = Vector3.zero;
                p.startSize = scale * DustQuadScale;
                p.startColor = SmokeLightFollow.Scale(c);
                p.rotation = slot.Rot + slot.Age * 8f;
                p.randomSeed = slot.Seed;
                p.startLifetime = 1000f;
                p.remainingLifetime = 1000f;
            }
            if (_dustPs != null) _dustPs.SetParticles(_dustParticles, live);
        }

        /// <summary>Đường kính khối cầu cũ → cạnh quad billboard (hình khói chiếm khoảng 0,7 quad).</summary>
        public const float DustQuadScale = 1.5f;

        /// <summary>
        /// Hệ hạt billboard một cái cho toàn bộ bụi: vật liệu Mat_Fx_SmokeLit (flipbook 4×4 mép mềm, soft particles, lit),
        /// thay cho 160 khối cầu trong suốt cũ (đĩa mép cứng). Số hạt tối đa vẫn là <see cref="MaxDust"/>.
        /// </summary>
        private void BuildDustParticles()
        {
            var go = new GameObject("Dust_Billboards");
            go.transform.SetParent(_dustRoot, false);
            _dustPs = go.AddComponent<ParticleSystem>();
            _dustPs.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            _dustParticles = new ParticleSystem.Particle[MaxDust];

            var main = _dustPs.main;
            main.loop = true;
            main.playOnAwake = false;
            main.maxParticles = MaxDust;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startSpeed = 0f;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            var em = _dustPs.emission;
            em.enabled = false;
            var shape = _dustPs.shape;
            shape.enabled = false;

            // Khung flipbook cố định theo randomSeed của hạt (frameOverTime = 0), nên mỗi đám bụi một hình.
            var tsa = _dustPs.textureSheetAnimation;
            tsa.enabled = true;
            tsa.mode = ParticleSystemAnimationMode.Grid;
            tsa.numTilesX = 4;
            tsa.numTilesY = 4;
            tsa.animation = ParticleSystemAnimationType.WholeSheet;
            tsa.frameOverTime = new ParticleSystem.MinMaxCurve(0f);
            tsa.startFrame = new ParticleSystem.MinMaxCurve(0f, 15f);
            tsa.cycleCount = 1;

            var psr = go.GetComponent<ParticleSystemRenderer>();
            psr.renderMode = ParticleSystemRenderMode.Billboard;
            psr.sharedMaterial = _dustMat;
            psr.sortMode = ParticleSystemSortMode.Distance;
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = true;
            psr.maxParticleSize = 1f; // tối đa bằng màn hình (trước 4 = gấp 4 lần màn hình, phủ trắng khi sát camera); phần sát camera mờ dần bằng _CameraFading
            psr.minParticleSize = 0f;
            psr.alignment = ParticleSystemRenderSpace.View;
            psr.SetActiveVertexStreams(new List<ParticleSystemVertexStream>
            {
                ParticleSystemVertexStream.Position,
                ParticleSystemVertexStream.Normal,
                ParticleSystemVertexStream.Tangent,
                ParticleSystemVertexStream.Color,
                ParticleSystemVertexStream.UV,
                ParticleSystemVertexStream.UV2,
                ParticleSystemVertexStream.AnimBlend,
            });
            _dustPs.Play(true);
        }

        public bool TryGetActiveDebris(int poolIndex, out Vector3 unityPos, out DebrisChunk chunk, out double age)
        {
            if (poolIndex >= 0 && poolIndex < MaxDebris && _debris[poolIndex].Active)
            {
                unityPos = _debris[poolIndex].Go.transform.position;
                chunk = _debris[poolIndex].Chunk;
                age = _debris[poolIndex].Age;
                return true;
            }
            unityPos = default;
            chunk = default;
            age = 0.0;
            return false;
        }

        public void CopyActiveDebrisPositions(List<Vector3> output)
        {
            if (output == null) return;
            output.Clear();
            for (int i = 0; i < MaxDebris; i++)
            {
                if (_debris[i].Active && _debris[i].Go != null)
                {
                    output.Add(_debris[i].Go.transform.position);
                }
            }
        }

        private void SpawnChunkInternal(in DebrisChunk chunk, Color color)
        {
            int idx = _debrisRing++ % MaxDebris;
            ref DebrisSlot slot = ref _debris[idx];
            slot.Active = true;
            slot.Chunk = chunk;
            slot.Age = 0.0;
            slot.Renderer.sharedMaterial = ChunkMaterial(color);
            ApplyDebrisTransform(ref slot);
            if (!slot.Go.activeSelf) slot.Go.SetActive(true);
        }

        private static void ApplyDebrisTransform(ref DebrisSlot slot)
        {
            (double X, double Y, double Z) pos = DebrisFlight.PositionAt(slot.Chunk, slot.Age);
            slot.Go.transform.position = NetClient.WebToUnityPosition(pos.X, pos.Y, pos.Z);

            bool flying = slot.Age < slot.Chunk.TLand;
            double s = slot.Age - slot.Chunk.TLand;
            double spun = flying
                ? slot.Chunk.Spin * slot.Age
                : slot.Chunk.Spin * (slot.Chunk.TLand + Math.Min(s, 1.0) * 0.5);

            float rx = (float)(slot.Chunk.Rot1 + spun) * Mathf.Rad2Deg;
            float ry = (float)(slot.Chunk.Rot2) * Mathf.Rad2Deg;
            float rz = (float)(slot.Chunk.Rot1 * 0.7 + spun * 0.7) * Mathf.Rad2Deg;
            slot.Go.transform.rotation = Quaternion.Euler(rx, ry, rz);

            float size = (float)slot.Chunk.Size;
            float shade = (float)slot.Chunk.Shade;
            slot.Go.transform.localScale = new Vector3(
                size * (shade * 0.4f + 1.1f),
                size * (shade * 0.3f + 0.7f),
                size);
        }

        /// <summary>Mặt sàn/đất cao nhất dưới điểm (x, z) tính từ độ cao <paramref name="top"/> (toạ độ web, bỏ khối đã vỡ).</summary>
        public double FloorAt(double x, double z, double top) => DefaultFloorAt(x, z, top);

        private double DefaultFloorAt(double x, double z, double top)
        {
            double ground = _terrain != null ? _terrain.HeightAt(x, z) : 0.0;
            if (_boxIndex != null && top > ground + 0.3)
            {
                return Floor.Below(_boxIndex, _terrain.HeightAt, x, top, z);
            }
            return ground;
        }

        // Vật liệu dùng chung theo màu (bậc 1/64) thay MaterialPropertyBlock: MPB đẩy mảnh vỡ ra khỏi SRP Batcher,
        // vài trăm mảnh là vài trăm lần đổi trạng thái ở mỗi lượt (depth, forward, các tầng bóng).
        private Material ChunkMaterial(Color c)
        {
            int r = Mathf.RoundToInt(c.r * 64f), g = Mathf.RoundToInt(c.g * 64f), b = Mathf.RoundToInt(c.b * 64f);
            int key = (r << 16) | (g << 8) | b;
            if (!_chunkMats.TryGetValue(key, out Material mat))
            {
                mat = new Material(_debrisMat) { name = "DebrisChunkMat" };
                mat.SetColor("_BaseColor", new Color(r / 64f, g / 64f, b / 64f, 1f));
                _chunkMats[key] = mat;
                _ownedAssets.Add(mat);
            }
            return mat;
        }

        private void ApplyColor(MeshRenderer mr, Color color)
        {
            if (mr == null) return;
            _mpb.SetColor("_BaseColor", color);
            mr.SetPropertyBlock(_mpb);
        }

        private Transform CreateGroup(string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            return go.transform;
        }

        private void EnsureAssets()
        {
            if (_icoMesh == null)
            {
                _icoMesh = BuildIcosahedronMesh();
                _ownedAssets.Add(_icoMesh);
            }
            if (_cubeMesh == null)
            {
                var tmp = GameObject.CreatePrimitive(PrimitiveType.Cube);
                _cubeMesh = Instantiate(tmp.GetComponent<MeshFilter>().sharedMesh);
                _cubeMesh.name = "DamageOverlayCube";
                DestroyImmediate(tmp);
                _ownedAssets.Add(_cubeMesh);
            }
            if (_debrisMat == null)
            {
                _debrisMat = DestructionUtils.CreateUrpMaterial(DestructionUtils.DefaultDirtColor, 0.05f, 0f);
                _debrisMat.name = "DebrisChunkMat";
                _ownedAssets.Add(_debrisMat);
            }
            if (_dustMat == null)
            {
                DestructionFxLibrary lib = DestructionFxLibrary.Load();
                _dustMat = lib != null ? lib.SmokeLit : null; // tài sản dùng chung, không thuộc _ownedAssets
                if (_dustMat == null)
                {
                    // Chưa sinh asset khói (Generate Smoke Lit): quay về vật liệu trong suốt đơn giản.
                    _dustMat = DestructionUtils.CreateUrpMaterial(new Color(0.68f, 0.62f, 0.54f, 0.35f), 0f, 0f, transparent: true);
                    _dustMat.name = "DestructionDustMat";
                    _ownedAssets.Add(_dustMat);
                }
            }
            if (_overlayMat == null)
            {
                _overlayMat = DestructionUtils.CreateUrpMaterial(new Color(0.04f, 0.03f, 0.025f, 0.35f), 0f, 0f, transparent: true);
                _overlayMat.name = "DamageOverlayMat";
                _ownedAssets.Add(_overlayMat);
            }
        }

        private static Mesh BuildIcosahedronMesh()
        {
            float t = (1f + Mathf.Sqrt(5f)) * 0.5f;
            Vector3[] baseVerts =
            {
                new Vector3(-1f,  t,  0f).normalized,
                new Vector3( 1f,  t,  0f).normalized,
                new Vector3(-1f, -t,  0f).normalized,
                new Vector3( 1f, -t,  0f).normalized,
                new Vector3( 0f, -1f,  t).normalized,
                new Vector3( 0f,  1f,  t).normalized,
                new Vector3( 0f, -1f, -t).normalized,
                new Vector3( 0f,  1f, -t).normalized,
                new Vector3( t,  0f, -1f).normalized,
                new Vector3( t,  0f,  1f).normalized,
                new Vector3(-t,  0f, -1f).normalized,
                new Vector3(-t,  0f,  1f).normalized,
            };

            int[] faces =
            {
                0, 11, 5,  0, 5, 1,   0, 1, 7,   0, 7, 10,  0, 10, 11,
                1, 5, 9,   5, 11, 4,  11, 10, 2, 10, 7, 6,  7, 1, 8,
                3, 9, 4,   3, 4, 2,   3, 2, 6,   3, 6, 8,   3, 8, 9,
                4, 9, 5,   2, 4, 11,  6, 2, 10,  8, 6, 7,   9, 8, 1,
            };

            var verts = new Vector3[faces.Length];
            var tris = new int[faces.Length];
            for (int i = 0; i < faces.Length; i++)
            {
                verts[i] = baseVerts[faces[i]];
                tris[i] = i;
            }

            var mesh = new Mesh { name = "ProceduralIcosahedronDebris" };
            mesh.vertices = verts;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private int CountActiveDebris()
        {
            int count = 0;
            for (int i = 0; i < MaxDebris; i++)
            {
                if (_debris[i].Active) count++;
            }
            return count;
        }

        private int CountActiveDust()
        {
            int count = 0;
            for (int i = 0; i < MaxDust; i++)
            {
                if (_dust[i].Active) count++;
            }
            return count;
        }

        private int CountActiveOverlays()
        {
            int count = 0;
            for (int i = 0; i < MaxDamagedOverlays; i++)
            {
                if (_overlays[i].Active) count++;
            }
            return count;
        }
    }
}
