using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace TenTides.DestructionView
{
    public sealed class AirdropCrateRefs
    {
        public string Id;
        public GameObject Root;
        public Transform CrateGroup;
        public Transform ChuteGroup;
        public GameObject LinesGroup;
        public BoxCollider CrateCollider;
        public float ChuteOpen = 1f;
        public float SmokeAccum;
        public bool? WasLanded;
        public double LastServerY = double.NaN;
        public double LocalY;
        public double LocalFallLeft;
    }

    /// <summary>
    /// Tạo hình thủ tục cho thùng thính (khớp Airdrops.tsx): thùng gỗ bọc thép đai đỏ,
    /// tán dù sọc đỏ trắng, 4 dây dù và BoxCollider kích hoạt khi chạm đất trên layer World.
    /// </summary>
    public sealed class AirdropModelBuilder : IDisposable
    {
        public const float CanopyHeight = 7f;
        public static readonly Vector3 CrateColliderSize = new Vector3(1.2f, 1.0f, 1.2f);
        public static readonly Vector3 CrateColliderCenter = new Vector3(0f, 0.5f, 0f);

        private readonly List<UnityEngine.Object> _ownedAssets = new List<UnityEngine.Object>();
        private Mesh _cubeMesh;
        private Mesh _canopyMesh;
        private Mesh _cylMesh;

        private Material _woodMat;
        private Material _steelMat;
        private Material _redBandMat;
        private Material _canopyRedMat;
        private Material _canopyWhiteMat;
        private Material _lineMat;

        private bool _initialized;
        private bool _disposed;
        private int _worldLayer = -1;

        public AirdropCrateRefs Build(string id, Transform parent)
        {
            EnsureAssets();

            var root = new GameObject($"Destruction_Airdrop_{id}");
            if (_worldLayer >= 0) root.layer = _worldLayer;
            if (parent != null) root.transform.SetParent(parent, false);

            BoxCollider col = root.AddComponent<BoxCollider>();
            col.size = CrateColliderSize;
            col.center = CrateColliderCenter;
            col.enabled = false;

            var crate = new GameObject("CrateGroup").transform;
            crate.SetParent(root.transform, false);
            crate.localPosition = new Vector3(0f, 0.5f, 0f);
            AddPart("CrateBody", crate, Vector3.zero, new Vector3(1.2f, 1.0f, 1.2f), Quaternion.identity, _cubeMesh, _woodMat, castShadow: true);
            AddPart("EdgeTop", crate, new Vector3(0f, 0.46f, 0f), new Vector3(1.26f, 0.12f, 1.26f), Quaternion.identity, _cubeMesh, _steelMat, castShadow: true);
            AddPart("EdgeBot", crate, new Vector3(0f, -0.46f, 0f), new Vector3(1.26f, 0.12f, 1.26f), Quaternion.identity, _cubeMesh, _steelMat, castShadow: true);
            AddPart("RedBand", crate, Vector3.zero, new Vector3(1.22f, 0.22f, 1.22f), Quaternion.identity, _cubeMesh, _redBandMat, castShadow: false);

            float[] cornerCoords = { 0.58f, -0.58f };
            for (int ix = 0; ix < 2; ix++)
            {
                for (int iz = 0; iz < 2; iz++)
                {
                    AddPart($"Post_{ix}_{iz}", crate, new Vector3(cornerCoords[ix], 0f, cornerCoords[iz]),
                        new Vector3(0.12f, 1.02f, 0.12f), Quaternion.identity, _cubeMesh, _steelMat, castShadow: false);
                }
            }

            var chute = new GameObject("ChuteGroup").transform;
            chute.SetParent(root.transform, false);
            chute.localPosition = new Vector3(0f, CanopyHeight, 0f);
            AddPart("CanopyRed", chute, Vector3.zero, new Vector3(1f, 0.6f, 1f), Quaternion.identity, _canopyMesh, _canopyRedMat, castShadow: true);
            AddPart("CanopyWhite", chute, new Vector3(0f, 0.02f, 0f), new Vector3(0.98f, 0.61f, 0.98f), Quaternion.Euler(0f, 22.5f, 0f), _canopyMesh, _canopyWhiteMat, castShadow: false);

            var lines = new GameObject("LinesGroup");
            lines.transform.SetParent(root.transform, false);
            float[,] lineEndpoints =
            {
                {  0.55f,  0.55f,  2.2f,  2.2f },
                { -0.55f,  0.55f, -2.2f,  2.2f },
                {  0.55f, -0.55f,  2.2f, -2.2f },
                { -0.55f, -0.55f, -2.2f, -2.2f },
            };
            for (int i = 0; i < 4; i++)
            {
                Vector3 a = new Vector3(lineEndpoints[i, 0], 1.0f, lineEndpoints[i, 1]);
                Vector3 b = new Vector3(lineEndpoints[i, 2], CanopyHeight + 0.35f, lineEndpoints[i, 3]);
                Vector3 mid = (a + b) * 0.5f;
                Vector3 dir = b - a;
                AddPart($"Line_{i}", lines.transform, mid, new Vector3(0.03f, dir.magnitude * 0.5f, 0.03f),
                    Quaternion.FromToRotation(Vector3.up, dir.normalized), _cylMesh, _lineMat, castShadow: false);
            }

            return new AirdropCrateRefs
            {
                Id = id,
                Root = root,
                CrateGroup = crate,
                ChuteGroup = chute,
                LinesGroup = lines,
                CrateCollider = col,
            };
        }

        private static void AddPart(
            string name,
            Transform parent,
            Vector3 localPos,
            Vector3 localScale,
            Quaternion localRot,
            Mesh mesh,
            Material mat,
            bool castShadow)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot;
            go.transform.localScale = localScale;
            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = castShadow ? ShadowCastingMode.On : ShadowCastingMode.Off;
            mr.receiveShadows = true;
        }

        private void EnsureAssets()
        {
            if (_initialized) return;
            _initialized = true;
            _worldLayer = LayerMask.NameToLayer("World");

            var tmpCube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _cubeMesh = UnityEngine.Object.Instantiate(tmpCube.GetComponent<MeshFilter>().sharedMesh);
            _cubeMesh.name = "AirdropCrateCube";
            UnityEngine.Object.DestroyImmediate(tmpCube);
            _ownedAssets.Add(_cubeMesh);

            var tmpCyl = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            _cylMesh = UnityEngine.Object.Instantiate(tmpCyl.GetComponent<MeshFilter>().sharedMesh);
            _cylMesh.name = "AirdropLineCylinder";
            UnityEngine.Object.DestroyImmediate(tmpCyl);
            _ownedAssets.Add(_cylMesh);

            _canopyMesh = BuildParachuteDomeMesh(3.4f, 16, 6, Mathf.PI * 0.42f);
            _ownedAssets.Add(_canopyMesh);

            _woodMat = DestructionUtils.CreateUrpMaterial(new Color(0.478f, 0.353f, 0.196f, 1f), 0.15f, 0f);
            _steelMat = DestructionUtils.CreateUrpMaterial(new Color(0.231f, 0.251f, 0.275f, 1f), 0.55f, 0.7f);
            _redBandMat = DestructionUtils.CreateUrpMaterial(new Color(0.847f, 0.204f, 0.165f, 1f), 0.4f, 0.1f);
            _redBandMat.EnableKeyword("_EMISSION");
            _redBandMat.SetColor("_EmissionColor", new Color(0.35f, 0.05f, 0.03f, 1f));
            _canopyRedMat = DestructionUtils.CreateUrpMaterial(new Color(0.910f, 0.290f, 0.227f, 1f), 0.2f, 0f, doubleSided: true);
            _canopyWhiteMat = DestructionUtils.CreateUrpMaterial(new Color(0.949f, 0.937f, 0.902f, 1f), 0.2f, 0f, doubleSided: true);
            _lineMat = DestructionUtils.CreateUrpMaterial(new Color(0.13f, 0.13f, 0.13f, 1f), 0f, 0f);

            _ownedAssets.Add(_woodMat);
            _ownedAssets.Add(_steelMat);
            _ownedAssets.Add(_redBandMat);
            _ownedAssets.Add(_canopyRedMat);
            _ownedAssets.Add(_canopyWhiteMat);
            _ownedAssets.Add(_lineMat);
        }

        private static Mesh BuildParachuteDomeMesh(float radius, int slices, int rings, float maxPhi)
        {
            var verts = new List<Vector3>((rings + 1) * (slices + 1));
            var tris = new List<int>(rings * slices * 6);

            for (int r = 0; r <= rings; r++)
            {
                float phi = (float)r / rings * maxPhi;
                float y = Mathf.Cos(phi) * radius;
                float ringR = Mathf.Sin(phi) * radius;
                for (int s = 0; s <= slices; s++)
                {
                    float theta = (float)s / slices * Mathf.PI * 2f;
                    verts.Add(new Vector3(Mathf.Cos(theta) * ringR, y, Mathf.Sin(theta) * ringR));
                }
            }

            int stride = slices + 1;
            for (int r = 0; r < rings; r++)
            {
                for (int s = 0; s < slices; s++)
                {
                    int a = r * stride + s;
                    int b = a + 1;
                    int c = (r + 1) * stride + s;
                    int d = c + 1;
                    tris.Add(a);
                    tris.Add(b);
                    tris.Add(d);
                    tris.Add(a);
                    tris.Add(d);
                    tris.Add(c);
                }
            }

            var mesh = new Mesh { name = "AirdropCanopyDome" };
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            for (int i = _ownedAssets.Count - 1; i >= 0; i--)
            {
                UnityEngine.Object obj = _ownedAssets[i];
                if (obj != null)
                {
                    if (Application.isPlaying) UnityEngine.Object.Destroy(obj);
                    else UnityEngine.Object.DestroyImmediate(obj);
                }
            }
            _ownedAssets.Clear();
        }
    }
}
