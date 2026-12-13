using System;
using System.Collections.Generic;
using System.Text;
using TenTides.Map;
using TenTides.VehiclesView;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TenTides.FxDiagnostics
{
    /// <summary>
    /// Ảnh chụp ngân sách dữ liệu động mỗi khung của hiệu ứng (FX-BLACK-FIX, wave M): hạt sống theo hệ, byte đỉnh hạt ước tính mỗi camera,
    /// byte ma trận cây/cỏ/đồ vặt, số lần đẩy đỉnh vết xích, hạt quá to (&gt; 20 m) hoặc NaN/Inf. Không cấp phát lúc chạy trận:
    /// chỉ gọi từ probe, test hoặc snippet đo (vài mili giây mỗi lần).
    /// </summary>
    public static class FxBudget
    {
        /// <summary>Kích thước hạt tối đa chấp nhận (m, cạnh dài nhất). Hạt to hơn là lỗi (khối trắng/đen phủ màn hình).</summary>
        public const float MaxParticleMeters = 20f;
        /// <summary>Lỗi in ra khi bộ đệm vòng GPU hết chỗ (Metal/DX); probe đếm số lần thấy chuỗi này.</summary>
        public const string RingBufferWarning = "Ran out of Graphics Ring Buffer space";

        /// <summary>Số liệu một hệ hạt (gộp theo tên GameObject).</summary>
        public sealed class SystemStat
        {
            public string Name;
            public int Systems;
            public int Alive;
            public int Max;
            public int BytesPerParticle;
            public float MaxSizeMeters;
            public float MaxScreenSize;
            public long Bytes => (long)Alive * BytesPerParticle;
        }

        /// <summary>Kết quả một lần chụp.</summary>
        public sealed class Report
        {
            public readonly Dictionary<string, SystemStat> Systems = new Dictionary<string, SystemStat>();
            public int TotalAlive;
            public long ParticleBytes;
            public int Oversized;
            public int NonFinite;
            public float MaxSizeMeters;
            public string MaxSizeSystem;
            public int VegetationInstancesThisFrame;
            public int VegetationSubmitCount;
            public int VegetationSkippedCameras;
            public int TrackMarkVertexUploads;
            public int TrackMarkColorUploads;
            public long TrackMarkBytes;
            public int HugeBounds;
            public string HugeBoundsList;

            /// <summary>Byte động ước tính mỗi khung: hạt + ma trận cây (mọi camera đã gửi) — chưa tính vết xích (tăng lẻ theo sự kiện).</summary>
            public long EstimatedBytesPerFrame => ParticleBytes + (long)VegetationInstancesThisFrame * MapVegetation.BytesPerInstance;

            public string Format()
            {
                var sb = new StringBuilder();
                sb.Append("hạt sống=").Append(TotalAlive).Append(" hệ=").Append(Systems.Count);
                sb.Append(" byteHạt≈").Append(ParticleBytes / 1024).Append("KB");
                sb.Append(" maxKíchThước=").Append(MaxSizeMeters.ToString("F1")).Append("m(").Append(MaxSizeSystem).Append(')');
                sb.Append(" >20m=").Append(Oversized).Append(" NaN/Inf=").Append(NonFinite).Append('\n');
                sb.Append("cây: instance/khung=").Append(VegetationInstancesThisFrame).Append(" (").Append(VegetationInstancesThisFrame * MapVegetation.BytesPerInstance / 1024)
                    .Append("KB) lầnVẽ=").Append(VegetationSubmitCount).Append(" camBỏQua=").Append(VegetationSkippedCameras).Append('\n');
                sb.Append("vếtXích: lầnĐẩyĐỉnh=").Append(TrackMarkVertexUploads).Append(" lầnĐẩyMàu=").Append(TrackMarkColorUploads)
                    .Append(" byte=").Append(TrackMarkBytes).Append('\n');
                sb.Append("mesh biên khổng lồ (>500 m)=").Append(HugeBounds);
                if (!string.IsNullOrEmpty(HugeBoundsList)) sb.Append(' ').Append(HugeBoundsList);
                sb.Append('\n');
                var list = new List<SystemStat>(Systems.Values);
                list.Sort((a, b) => b.Alive.CompareTo(a.Alive));
                foreach (SystemStat s in list)
                {
                    if (s.Alive == 0) continue;
                    sb.Append("  ").Append(s.Name).Append(" x").Append(s.Systems).Append(": sống=").Append(s.Alive).Append('/').Append(s.Max)
                        .Append(" B/hạt=").Append(s.BytesPerParticle).Append(" kích=").Append(s.MaxSizeMeters.ToString("F1")).Append("m cỡMànHình≤").Append(s.MaxScreenSize.ToString("F2")).Append('\n');
                }
                return sb.ToString();
            }
        }

        /// <summary>Byte một đỉnh theo luồng đỉnh đang bật (danh sách rỗng = mặc định Position + Color + UV).</summary>
        public static int StrideOf(List<ParticleSystemVertexStream> streams)
        {
            if (streams == null || streams.Count == 0) return 12 + 4 + 8;
            int b = 0;
            foreach (ParticleSystemVertexStream s in streams) b += StreamBytes(s);
            return b;
        }

        private static int StreamBytes(ParticleSystemVertexStream s)
        {
            switch (s)
            {
                case ParticleSystemVertexStream.Position:
                case ParticleSystemVertexStream.Normal:
                case ParticleSystemVertexStream.Center:
                case ParticleSystemVertexStream.Rotation3D:
                case ParticleSystemVertexStream.Velocity:
                case ParticleSystemVertexStream.SizeXYZ:
                    return 12;
                case ParticleSystemVertexStream.Tangent:
                    return 16;
                case ParticleSystemVertexStream.Color:
                case ParticleSystemVertexStream.AnimBlend:
                case ParticleSystemVertexStream.AnimFrame:
                case ParticleSystemVertexStream.VertexID:
                case ParticleSystemVertexStream.Rotation:
                case ParticleSystemVertexStream.Speed:
                case ParticleSystemVertexStream.SizeX:
                case ParticleSystemVertexStream.AgePercent:
                case ParticleSystemVertexStream.InvStartLifetime:
                    return 4;
                case ParticleSystemVertexStream.UV:
                case ParticleSystemVertexStream.UV2:
                case ParticleSystemVertexStream.SizeXY:
                    return 8;
                default:
                    return 16;
            }
        }

        /// <summary>Byte mỗi hạt gửi cho GPU: billboard/stretch = 4 đỉnh; mesh có instancing = ma trận 64 B + màu 16 B; mesh không instancing = đỉnh mesh × stride.</summary>
        public static int BytesPerParticle(ParticleSystemRenderer psr)
        {
            var streams = new List<ParticleSystemVertexStream>();
            psr.GetActiveVertexStreams(streams);
            int stride = StrideOf(streams);
            if (psr.renderMode == ParticleSystemRenderMode.Mesh)
            {
                if (psr.enableGPUInstancing) return 64 + 16;
                int verts = psr.mesh != null ? psr.mesh.vertexCount : 4;
                return verts * stride;
            }

            return 4 * stride;
        }

        /// <summary>Cạnh dài nhất (m) của một hạt: kích thước 3D hiện tại, hạt dạng Stretch cộng độ dài kéo theo vận tốc.</summary>
        public static float ParticleMeters(ParticleSystem ps, ref ParticleSystem.Particle p, ParticleSystemRenderer psr)
        {
            Vector3 s = p.GetCurrentSize3D(ps);
            float m = Mathf.Max(s.x, Mathf.Max(s.y, s.z));
            if (psr != null && psr.renderMode == ParticleSystemRenderMode.Stretch)
            {
                m = Mathf.Max(m * psr.lengthScale, p.velocity.magnitude * psr.velocityScale);
            }

            return m;
        }

        /// <summary>Chụp toàn cảnh. <paramref name="viewLayerMask"/> không dùng để lọc; mọi hệ hạt đang sống được tính một lần (ước tính cho một camera thấy hết).</summary>
        public static Report Snapshot()
        {
            var r = new Report();
            ParticleSystem[] all = Object.FindObjectsByType<ParticleSystem>(FindObjectsSortMode.None);
            var buf = new ParticleSystem.Particle[1024];
            foreach (ParticleSystem ps in all)
            {
                int alive = ps.particleCount;
                var psr = ps.GetComponent<ParticleSystemRenderer>();
                string name = ps.gameObject.name;
                if (!r.Systems.TryGetValue(name, out SystemStat st))
                {
                    st = new SystemStat
                    {
                        Name = name,
                        Max = ps.main.maxParticles,
                        BytesPerParticle = psr != null ? BytesPerParticle(psr) : 0,
                        MaxScreenSize = psr != null ? psr.maxParticleSize : 0f,
                    };
                    r.Systems[name] = st;
                }

                st.Systems++;
                st.Alive += alive;
                r.TotalAlive += alive;
                r.ParticleBytes += (long)alive * st.BytesPerParticle;
                if (alive == 0) continue;

                if (buf.Length < alive) buf = new ParticleSystem.Particle[alive];
                int n = ps.GetParticles(buf, alive);
                for (int i = 0; i < n; i++)
                {
                    Vector3 pos = buf[i].position;
                    Vector3 size = buf[i].GetCurrentSize3D(ps);
                    if (!IsFinite(pos) || !IsFinite(size) || !IsFinite(buf[i].velocity)) { r.NonFinite++; continue; }
                    float m = ParticleMeters(ps, ref buf[i], psr);
                    if (m > st.MaxSizeMeters) st.MaxSizeMeters = m;
                    if (m > r.MaxSizeMeters)
                    {
                        r.MaxSizeMeters = m;
                        r.MaxSizeSystem = name;
                    }

                    if (m > MaxParticleMeters) r.Oversized++;
                }
            }

            r.VegetationSubmitCount = MapVegetation.SubmitCount;
            r.VegetationSkippedCameras = MapVegetation.SkippedCameraCount;
            RoomMapLoader loader = Object.FindFirstObjectByType<RoomMapLoader>();
            MapVegetation veg = loader != null && loader.CurrentMap != null ? loader.CurrentMap.Vegetation : null;
            if (veg != null) r.VegetationInstancesThisFrame = veg.InstancesThisFrame;

            foreach (TrackMarkRenderer tm in Object.FindObjectsByType<TrackMarkRenderer>(FindObjectsSortMode.None))
            {
                r.TrackMarkVertexUploads += tm.VertexUploadCount;
                r.TrackMarkColorUploads += tm.ColorUploadCount;
                r.TrackMarkBytes += tm.UploadedBytes;
            }

            var huge = new StringBuilder();
            foreach (MeshRenderer mr in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                Vector3 e = mr.bounds.extents;
                if (!IsFinite(e) || Mathf.Max(e.x, Mathf.Max(e.y, e.z)) > 250f)
                {
                    r.HugeBounds++;
                    if (huge.Length < 200) huge.Append(mr.name).Append('[').Append(e.x.ToString("F0")).Append('x').Append(e.z.ToString("F0")).Append("] ");
                }
            }

            r.HugeBoundsList = huge.ToString();
            return r;
        }

        private static bool IsFinite(Vector3 v) => IsFinite(v.x) && IsFinite(v.y) && IsFinite(v.z);

        private static bool IsFinite(float f) => !float.IsNaN(f) && !float.IsInfinity(f);
    }
}
