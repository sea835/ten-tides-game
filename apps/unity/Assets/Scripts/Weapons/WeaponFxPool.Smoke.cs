using System.Collections.Generic;
using UnityEngine;

namespace TenTides.Weapons
{
    /// <summary>
    /// Phần SMOKE (B-VIS-10) của WeaponFxPool: khói đầu nòng và bụi trúng đạn dùng Mat_Fx_Smoke/Mat_Fx_Dust
    /// (URP Particles/Lit, cùng texture khói mềm + normal map với khói bom/khói nổ), nên cần luồng Tangent.
    /// </summary>
    public sealed partial class WeaponFxPool
    {
        public ParticleSystem MuzzleSmokeParticleSystem => _muzzleSmokePs;

        /// <summary>Vật liệu khói đầu nòng đang dùng (để test/ảnh so sánh nguồn khói).</summary>
        public Material MuzzleSmokeMaterial => _muzzleSmokePs != null ? _muzzleSmokePs.GetComponent<ParticleSystemRenderer>().sharedMaterial : null;

        /// <summary>Số hạt tối đa của các hệ khói/bụi (không đổi so với trước SMOKE).</summary>
        public int SmokeMaxParticles =>
            (_muzzleSmokePs != null ? _muzzleSmokePs.main.maxParticles : 0) + (_dustPs != null ? _dustPs.main.maxParticles : 0);

        private void SmokeSoftSetup()
        {
            AddTangentStream(_muzzleSmokePs);
            AddTangentStream(_dustPs);
        }

        private static void AddTangentStream(ParticleSystem ps)
        {
            if (ps == null) return;
            var psr = ps.GetComponent<ParticleSystemRenderer>();
            if (psr == null) return;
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
        }
    }
}
