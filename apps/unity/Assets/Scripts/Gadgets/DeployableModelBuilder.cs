using System;
using System.Collections.Generic;
using TenTides.Core.Gadgets;
using UnityEngine;
using UnityEngine.Rendering;

namespace TenTides.GadgetsView
{
    public sealed class DeployableVisualRefs
    {
        public string Kind;
        public GameObject Root;
        public BoxCollider PrimaryCollider;
        public readonly List<Renderer> SandbagRenderers = new List<Renderer>();
        public Renderer FlagRenderer;
        public Renderer MineDotRenderer;
        public int LastWear = -1;
        public string LastTeam = "__unset__";
    }

    /// <summary>
    /// Dựng mô hình thủ tục CC0 cho bờ bao cát (3 lớp bao so le + BoxCollider đúng kích thước trên layer World),
    /// hộp tiếp đạn (thùng gỗ ô liu + đai sắt + cờ màu phe), mìn chống tăng, mìn bộ binh và bóng xem trước đặt vật phẩm.
    /// </summary>
    public sealed class DeployableModelBuilder : IDisposable
    {
        private readonly List<UnityEngine.Object> _ownedAssets = new List<UnityEngine.Object>();
        private readonly Material[] _wearMats = new Material[4];
        private readonly Dictionary<string, Material> _teamMaterials = new Dictionary<string, Material>(StringComparer.Ordinal);
        private readonly int _worldLayer;

        private Shader _litShader;
        private Shader _unlitShader;
        private Material _ammoCrateMat;
        private Material _metalDarkMat;
        private Material _brassMat;
        private Material _polyMat;
        private Material _ammo556Mat;
        private Material _ammo762Mat;
        private Material _mineOliveMat;
        private Material _mineRedMat;
        private Material _ghostValidMat;
        private Material _ghostInvalidMat;
        private Mesh _sandbagMesh;
        private bool _materialsReady;
        private bool _disposed;

        public DeployableModelBuilder()
        {
            _worldLayer = LayerMask.NameToLayer("World");
        }

        public DeployableVisualRefs Build(string id, string kind, string team, byte hp)
        {
            EnsureMaterials();
            var root = new GameObject($"Deploy_{kind}_{id}");
            var refs = new DeployableVisualRefs
            {
                Kind = kind,
                Root = root,
            };

            if (kind == "sandbag")
            {
                if (_worldLayer >= 0)
                {
                    root.layer = _worldLayer;
                }

                BoxCollider col = root.AddComponent<BoxCollider>();
                col.size = new Vector3((float)GadgetConst.SandbagW, (float)GadgetConst.SandbagH, (float)GadgetConst.SandbagD);
                col.center = new Vector3(0f, (float)GadgetConst.SandbagH * 0.5f, 0f);
                refs.PrimaryCollider = col;

                BuildSandbagVisual(refs, hp);
            }
            else if (kind == "ammobox")
            {
                BuildAmmoBoxVisual(refs, team);
            }
            else if (kind == "atmine")
            {
                BuildAtMineVisual(refs, team);
            }
            else
            {
                BuildFootMineVisual(refs);
            }

            return refs;
        }

        public void ApplyUpdates(DeployableVisualRefs refs, string team, byte hp)
        {
            if (refs == null) return;
            if (refs.Kind == "sandbag")
            {
                int wear = GadgetUtils.SandbagWearStage(hp);
                if (refs.LastWear != wear)
                {
                    refs.LastWear = wear;
                    Material mat = GetSandbagWearMat(wear);
                    for (int i = 0; i < refs.SandbagRenderers.Count; i++)
                    {
                        if (refs.SandbagRenderers[i] != null)
                        {
                            refs.SandbagRenderers[i].sharedMaterial = mat;
                        }
                    }
                }
            }
            else if ((refs.Kind == "ammobox" || refs.Kind == "atmine") && !string.Equals(refs.LastTeam, team ?? "", StringComparison.Ordinal))
            {
                refs.LastTeam = team ?? "";
                Material tMat = GetTeamMaterial(refs.LastTeam);
                if (refs.FlagRenderer != null) refs.FlagRenderer.sharedMaterial = tMat;
                if (refs.MineDotRenderer != null) refs.MineDotRenderer.sharedMaterial = tMat;
            }
        }

        public GameObject BuildPreviewRoot(out GameObject sandbagNode, out GameObject ammoNode, out GameObject mineNode)
        {
            EnsureMaterials();
            var root = new GameObject("DeployPreviewGhost");

            sandbagNode = new GameObject("Preview_Sandbag");
            sandbagNode.transform.SetParent(root.transform, false);
            var mf = sandbagNode.AddComponent<MeshFilter>();
            mf.sharedMesh = GetOrCreateSandbagMesh();
            var mr = sandbagNode.AddComponent<MeshRenderer>();
            mr.sharedMaterial = _ghostValidMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            sandbagNode.SetActive(false);

            ammoNode = new GameObject("Preview_AmmoBox");
            ammoNode.transform.SetParent(root.transform, false);
            CreatePart(PrimitiveType.Cube, "Crate", ammoNode.transform, new Vector3(0f, 0.15f, 0f), Quaternion.identity, new Vector3(0.5f, 0.3f, 0.34f), _ghostValidMat, castShadows: false);
            ammoNode.SetActive(false);

            mineNode = new GameObject("Preview_ATMine");
            mineNode.transform.SetParent(root.transform, false);
            CreatePart(PrimitiveType.Cylinder, "Disc", mineNode.transform, new Vector3(0f, 0.04f, 0f), Quaternion.identity, new Vector3(0.33f, 0.04f, 0.33f), _ghostValidMat, castShadows: false);
            mineNode.SetActive(false);

            return root;
        }

        public void SetGhostMaterial(GameObject node, bool valid)
        {
            if (node == null) return;
            EnsureMaterials();
            Material m = valid ? _ghostValidMat : _ghostInvalidMat;
            Renderer[] renderers = node.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                renderers[i].sharedMaterial = m;
            }
        }

        private void BuildSandbagVisual(DeployableVisualRefs refs, byte hp)
        {
            int wear = GadgetUtils.SandbagWearStage(hp);
            refs.LastWear = wear;
            var go = new GameObject("SandbagMesh");
            go.transform.SetParent(refs.Root.transform, false);
            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = GetOrCreateSandbagMesh();
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = GetSandbagWearMat(wear);
            refs.SandbagRenderers.Add(mr);
        }

        private void BuildAmmoBoxVisual(DeployableVisualRefs refs, string team)
        {
            Transform parent = refs.Root.transform;
            CreatePart(PrimitiveType.Cube, "Crate", parent, new Vector3(0f, 0.15f, 0f), Quaternion.identity, new Vector3(0.50f, 0.30f, 0.34f), _ammoCrateMat);
            CreatePart(PrimitiveType.Cube, "RimBottom", parent, new Vector3(0f, 0.03f, 0f), Quaternion.identity, new Vector3(0.51f, 0.025f, 0.35f), _metalDarkMat);
            CreatePart(PrimitiveType.Cube, "RimTop", parent, new Vector3(0f, 0.27f, 0f), Quaternion.identity, new Vector3(0.51f, 0.025f, 0.35f), _metalDarkMat);
            CreatePart(PrimitiveType.Cube, "BrassBand", parent, new Vector3(0f, 0.16f, 0f), Quaternion.identity, new Vector3(0.18f, 0.05f, 0.352f), _brassMat);
            CreatePart(PrimitiveType.Cube, "HandleL", parent, new Vector3(0.26f, 0.20f, 0f), Quaternion.identity, new Vector3(0.02f, 0.03f, 0.12f), _polyMat);
            CreatePart(PrimitiveType.Cube, "HandleR", parent, new Vector3(-0.26f, 0.20f, 0f), Quaternion.identity, new Vector3(0.02f, 0.03f, 0.12f), _polyMat);
            CreatePart(PrimitiveType.Cube, "Ammo556", parent, new Vector3(0.10f, 0.34f, 0.06f), Quaternion.identity, new Vector3(0.16f, 0.08f, 0.10f), _ammo556Mat);
            CreatePart(PrimitiveType.Cube, "Ammo762", parent, new Vector3(-0.10f, 0.34f, -0.05f), Quaternion.Euler(0f, -17.2f, 0f), new Vector3(0.16f, 0.08f, 0.10f), _ammo762Mat);

            // Cột cờ nhỏ màu phe (Deployables.tsx:92-99, Ux = -Wx).
            refs.LastTeam = team ?? "";
            CreatePart(PrimitiveType.Cylinder, "FlagPole", parent, new Vector3(-0.20f, 0.55f, -0.12f), Quaternion.identity, new Vector3(0.016f, 0.25f, 0.016f), _metalDarkMat);
            MeshRenderer flagMr = CreatePart(PrimitiveType.Cube, "FlagCloth", parent, new Vector3(-0.27f, 0.72f, -0.12f), Quaternion.identity, new Vector3(0.14f, 0.09f, 0.008f), GetTeamMaterial(refs.LastTeam), castShadows: false);
            refs.FlagRenderer = flagMr;
        }

        private void BuildAtMineVisual(DeployableVisualRefs refs, string team)
        {
            Transform parent = refs.Root.transform;
            refs.LastTeam = team ?? "";
            CreatePart(PrimitiveType.Cylinder, "Disc", parent, new Vector3(0f, 0.04f, 0f), Quaternion.identity, new Vector3(0.33f, 0.04f, 0.33f), _mineOliveMat);
            CreatePart(PrimitiveType.Cylinder, "BrassStripe", parent, new Vector3(0f, 0.05f, 0f), Quaternion.identity, new Vector3(0.334f, 0.007f, 0.334f), _brassMat);
            CreatePart(PrimitiveType.Cylinder, "PressurePlate", parent, new Vector3(0f, 0.088f, 0f), Quaternion.identity, new Vector3(0.12f, 0.01f, 0.12f), _polyMat);
            CreatePart(PrimitiveType.Cube, "CarryHandle", parent, new Vector3(-0.165f, 0.05f, 0f), Quaternion.identity, new Vector3(0.012f, 0.03f, 0.08f), _polyMat);
            refs.MineDotRenderer = CreatePart(PrimitiveType.Sphere, "TeamBeacon", parent, new Vector3(0f, 0.102f, 0f), Quaternion.identity, new Vector3(0.045f, 0.025f, 0.045f), GetTeamMaterial(refs.LastTeam), castShadows: false);
        }

        private void BuildFootMineVisual(DeployableVisualRefs refs)
        {
            Transform parent = refs.Root.transform;
            CreatePart(PrimitiveType.Cylinder, "Disc", parent, new Vector3(0f, 0.035f, 0f), Quaternion.identity, new Vector3(0.32f, 0.035f, 0.32f), _mineOliveMat);
            CreatePart(PrimitiveType.Sphere, "ArmedLed", parent, new Vector3(0f, 0.075f, 0f), Quaternion.identity, new Vector3(0.05f, 0.05f, 0.05f), _mineRedMat, castShadows: false);
        }

        private MeshRenderer CreatePart(
            PrimitiveType type,
            string partName,
            Transform parent,
            Vector3 localPos,
            Quaternion localRot,
            Vector3 localScale,
            Material mat,
            bool castShadows = true)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = partName;
            DestroyCollider(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot;
            go.transform.localScale = localScale;
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            return mr;
        }

        private Mesh GetOrCreateSandbagMesh()
        {
            if (_sandbagMesh != null) return _sandbagMesh;

            // Dựng bờ bao cát 3 tầng so le (4, 3, 4 bao) từ quả cầu dẹt, khớp Deployables.tsx:30-54.
            GameObject tmp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Mesh unitSphere = tmp.GetComponent<MeshFilter>().sharedMesh;
            DestroyImmediateOrRuntime(tmp);

            const int rows = 3;
            float bagH = (float)GadgetConst.SandbagH / rows;
            float bagW = (float)GadgetConst.SandbagW / 4f;
            float depth = (float)GadgetConst.SandbagD;

            var combines = new List<CombineInstance>(11);
            long seed = 7;
            float NextRand()
            {
                seed = (seed * 16807) % 2147483647;
                return (float)seed / 2147483647f - 0.5f;
            }

            for (int r = 0; r < rows; r++)
            {
                int n = (r % 2 == 0) ? 4 : 3;
                float start = -((n - 1) * bagW) * 0.5f;
                for (int i = 0; i < n; i++)
                {
                    Vector3 scale = new Vector3(bagW * 1.12f, bagH * 1.24f, depth * 1.04f * (1f - r * 0.06f));
                    Quaternion rot = Quaternion.Euler(0f, NextRand() * 0.15f * Mathf.Rad2Deg, 0f);
                    Vector3 pos = new Vector3(start + i * bagW + NextRand() * 0.03f, bagH * (r + 0.5f), NextRand() * 0.04f);
                    combines.Add(new CombineInstance
                    {
                        mesh = unitSphere,
                        transform = Matrix4x4.TRS(pos, rot, scale),
                    });
                }
            }

            _sandbagMesh = new Mesh { name = "ProceduralSandbagWall" };
            _sandbagMesh.CombineMeshes(combines.ToArray(), mergeSubMeshes: true, useMatrices: true);
            _sandbagMesh.RecalculateNormals();
            _sandbagMesh.RecalculateBounds();
            _ownedAssets.Add(_sandbagMesh);
            return _sandbagMesh;
        }

        private Material GetSandbagWearMat(int wear)
        {
            int k = Mathf.Clamp(wear, 0, 3);
            if (_wearMats[k] == null)
            {
                Color baseCol = new Color(0.690f, 0.604f, 0.424f, 1f) * (1f - k * 0.14f); // #b09a6c
                baseCol.a = 1f;
                _wearMats[k] = CreateLitMat($"SandbagWear_{k}", baseCol, 0.08f, 0f);
            }
            return _wearMats[k];
        }

        private Material GetTeamMaterial(string team)
        {
            string key = team ?? "";
            if (_teamMaterials.TryGetValue(key, out Material cached) && cached != null)
            {
                return cached;
            }
            Material mat = CreateUnlitMat($"DeployTeam_{key}", GadgetUtils.TeamColor(key));
            _teamMaterials[key] = mat;
            return mat;
        }

        private void EnsureMaterials()
        {
            if (_materialsReady) return;
            _materialsReady = true;

            _litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            _unlitShader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default") ?? _litShader;

            _ammoCrateMat = CreateLitMat("DeployAmmoCrate", new Color(0.290f, 0.310f, 0.212f, 1f), 0.20f, 0f); // #4a4f36
            _metalDarkMat = CreateLitMat("DeployMetalDark", new Color(0.20f, 0.21f, 0.22f, 1f), 0.45f, 0.7f);
            _brassMat = CreateLitMat("DeployBrass", new Color(0.76f, 0.62f, 0.25f, 1f), 0.5f, 0.65f);
            _polyMat = CreateLitMat("DeployPoly", new Color(0.14f, 0.15f, 0.14f, 1f), 0.35f, 0.1f);
            _ammo556Mat = CreateLitMat("DeployAmmo556", new Color(0.32f, 0.36f, 0.24f, 1f), 0.25f, 0.05f);
            _ammo762Mat = CreateLitMat("DeployAmmo762", new Color(0.38f, 0.33f, 0.22f, 1f), 0.25f, 0.05f);
            _mineOliveMat = CreateLitMat("DeployMineOlive", new Color(0.255f, 0.290f, 0.200f, 1f), 0.32f, 0.2f);
            _mineRedMat = CreateUnlitMat("DeployMineRed", new Color(1f, 0.188f, 0.125f, 1f));

            _ghostValidMat = CreateGhostMat("DeployGhostValid", new Color(0.35f, 0.95f, 0.50f, 0.45f));
            _ghostInvalidMat = CreateGhostMat("DeployGhostInvalid", new Color(0.98f, 0.28f, 0.25f, 0.45f));
        }

        private Material CreateLitMat(string name, Color col, float smoothness, float metallic)
        {
            var mat = new Material(_litShader) { name = name, enableInstancing = true };
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", col);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", col);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
            _ownedAssets.Add(mat);
            return mat;
        }

        private Material CreateUnlitMat(string name, Color col)
        {
            var mat = new Material(_unlitShader) { name = name };
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", col);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", col);
            _ownedAssets.Add(mat);
            return mat;
        }

        private Material CreateGhostMat(string name, Color col)
        {
            var mat = new Material(_unlitShader) { name = name };
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", col);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", col);
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
            if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);
            if (mat.HasProperty("_SrcBlend")) mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend")) mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
            mat.renderQueue = (int)RenderQueue.Transparent;
            _ownedAssets.Add(mat);
            return mat;
        }

        private static void DestroyCollider(Collider col)
        {
            if (col == null) return;
            DestroyImmediateOrRuntime(col);
        }

        private static void DestroyImmediateOrRuntime(UnityEngine.Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(obj);
            else UnityEngine.Object.DestroyImmediate(obj);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            for (int i = _ownedAssets.Count - 1; i >= 0; i--)
            {
                DestroyImmediateOrRuntime(_ownedAssets[i]);
            }
            _ownedAssets.Clear();
            _teamMaterials.Clear();
        }
    }
}
