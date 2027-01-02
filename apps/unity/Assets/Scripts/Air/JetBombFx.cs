using System;
using TenTides.Audio;
using TenTides.Core;
using TenTides.Core.Combat;
using TenTides.Net;
using TenTides.Settings;
using UnityEngine;

namespace TenTides.AirView
{
    /// <summary>Bom tiêm kích đang rơi (chỉ hình và tiếng rít; nổ do server báo). Vài quả dùng lại.</summary>
    public sealed class JetBombFx : IDisposable
    {
        private const int Max = 6;

        private readonly Transform[] _bombs = new Transform[Max];
        private readonly V3[] _from = new V3[Max], _to = new V3[Max];
        private readonly double[] _total = new double[Max], _age = new double[Max];
        private readonly Mesh _mesh;
        private int _next;

        public JetBombFx(Transform parent)
        {
            _mesh = JetMeshes.BuildBombMesh();
            Material mat = JetTextureAtlas.Shared(ShaderLibrary.ResolveLit(), ShaderLibrary.ResolveUnlit()).BlueBodyMat;
            for (int i = 0; i < Max; i++)
            {
                var go = new GameObject("JetBomb");
                go.transform.SetParent(parent, false);
                go.AddComponent<MeshFilter>().sharedMesh = _mesh;
                go.AddComponent<MeshRenderer>().sharedMaterial = mat;
                go.SetActive(false);
                _bombs[i] = go.transform;
            }
        }

        public void Drop(in V3 from, in V3 to, double vy)
        {
            int i = _next;
            _next = (_next + 1) % Max;
            _from[i] = from;
            _to[i] = to;
            _total[i] = JetFlight.BombFallTime(in from, in to, vy);
            _age[i] = 0;
            _bombs[i].gameObject.SetActive(true);
            Place(i);
            AudioEngine.Instance?.PlayMortarWhistle(NetClient.WebToUnityPosition(to.X, to.Y, to.Z), (float)_total[i]);
        }

        public void Step(float dt)
        {
            for (int i = 0; i < Max; i++)
            {
                if (!_bombs[i].gameObject.activeSelf) continue;
                _age[i] += dt;
                if (_age[i] >= _total[i]) _bombs[i].gameObject.SetActive(false);
                else Place(i);
            }
        }

        private void Place(int i)
        {
            (V3 pos, V3 vel) = JetFlight.BombAt(in _from[i], in _to[i], _total[i], _age[i]);
            _bombs[i].SetPositionAndRotation(NetClient.WebToUnityPosition(pos.X, pos.Y, pos.Z), Quaternion.LookRotation(new Vector3((float)-vel.X, (float)vel.Y, (float)vel.Z)));
        }

        public void Dispose()
        {
            if (Application.isPlaying) UnityEngine.Object.Destroy(_mesh);
            else UnityEngine.Object.DestroyImmediate(_mesh);
        }
    }
}
