using System.Collections.Generic;
using TenTides.Map.Airfield;
using UnityEngine;

namespace TenTides.Map.Lab
{
    /// <summary>Máy phát sát tường ngoài (khối 1,4 × 1,6 × 2,6 ở x = −20,9; z = 4). Một draw call mỗi trạng thái.</summary>
    public static class LabGenerator
    {
        public static GameObject Build(Transform parent, bool broken, LoadedMap loaded,
            IReadOnlyDictionary<string, Material> surfaceMaterials)
        {
            var mats = new AirfieldMaterials(AirfieldMaterials.Wrap(surfaceMaterials), loaded);
            var mb = new AirfieldMeshBuilder();
            Material paint = broken
                ? mats.Surface("rust", "#3a2f29")
                : mats.CreatePaintedSurface("labGen", "metal", LabTextures.Military(loaded), Color.white, 0.3f, 0.2f, edgeWear: 0.05f);
            if (!broken) paint.SetTextureScale("_BaseMap", Vector2.one);
            int s = mb.AddSlot(paint);

            void Part(float x, float y, float z, float w, float h, float d, float tiltZ = 0f, float tiltX = 0f) =>
                mb.AddBox(s, new Vector3(-x, y, z), new Vector3(w, h, d), Quaternion.Euler(tiltX, 0f, tiltZ), 7, Mathf.Repeat(y + z, 1f));

            const float X = -20.9f, Z = 4f;
            void Pipe(Vector3 a, Vector3 c, float r) => mb.AddBeam(s, new Vector3(-a.x, a.y, a.z), new Vector3(-c.x, c.y, c.z), r, r, 7, 0.3f);

            Part(X, 0.1f, Z, 1.4f, 0.2f, 2.6f);                          // khung bệ
            Part(X + 0.05f, 0.72f, Z + 0.2f, 1.1f, 1.04f, 1.6f);         // vỏ máy
            // Két nước ở đầu −z: khung và các thanh tản nhiệt.
            Part(X + 0.05f, 0.75f, Z - 0.86f, 1.1f, 1.1f, 0.4f);
            foreach (float dx in new[] { -0.52f, 0.52f }) Part(X + 0.05f + dx, 0.75f, Z - 1.14f, 0.1f, 1.1f, 0.16f);
            foreach (float y in new[] { 0.25f, 1.25f }) Part(X + 0.05f, y, Z - 1.14f, 1.14f, 0.1f, 0.16f);
            for (int i = 0; i < 9; i++) Part(X - 0.33f + i * 0.095f, 0.75f, Z - 1.1f, 0.028f, 0.92f, 0.07f);
            Part(X + 0.05f, 1.36f, Z - 0.86f, 0.16f, 0.1f, 0.16f);      // nắp két
            // Ống xả: cổ, bầu giảm âm, miệng.
            var pipeBase = new Vector3(-(X + 0.3f), 1.2f, Z + 0.7f);
            mb.AddCylinder(s, pipeBase, 0.07f, 0.07f, 0.3f, 10, 7, 0.4f);
            mb.AddCylinder(s, pipeBase + Vector3.up * 0.3f, 0.16f, 0.16f, 0.5f, 12, 7, 0.6f);
            if (broken)
            {
                Pipe(new Vector3(X + 0.3f, 2f, Z + 0.7f), new Vector3(X - 0.35f, 2.3f, Z + 1.1f), 0.1f);
                Part(X - 0.1f, 1.3f, Z - 0.1f, 1.1f, 0.06f, 1.2f, 16f, -10f);  // nắp bật
                Part(X - 0.9f, 0.05f, Z + 0.5f, 0.8f, 0.05f, 1.1f, 6f);       // tấm che rơi
                Part(X - 0.55f, 0.55f, Z - 0.3f, 0.06f, 0.8f, 0.7f, -34f);
                Part(X - 0.85f, 0.09f, Z - 1f, 0.5f, 0.16f, 0.3f, 0f, 24f);
                Pipe(new Vector3(-20.05f, 1.5f, Z + 0.9f), new Vector3(-20.4f, 0.25f, Z + 0.5f), 0.05f); // cáp đứt
            }
            else
            {
                mb.AddCylinder(s, pipeBase + Vector3.up * 0.8f, 0.06f, 0.06f, 0.35f, 10, 7, 0.4f);
                Part(X + 0.3f, 2.38f, Z + 0.7f, 0.18f, 0.03f, 0.18f, 22f);     // nắp che mưa
                Part(X + 0.05f, 1.27f, Z + 0.2f, 1.18f, 0.06f, 1.68f);         // nắp máy
                for (int i = 0; i < 6; i++) Part(X - 0.51f, 0.8f, Z - 0.35f + i * 0.09f, 0.02f, 0.6f, 0.04f); // khe gió
                // Bảng điều khiển: đồng hồ, kim, công tắc.
                Part(X - 0.56f, 0.86f, Z + 0.62f, 0.12f, 0.6f, 0.62f);
                foreach (float dz in new[] { 0.46f, 0.64f, 0.82f })
                {
                    Part(X - 0.635f, 0.98f, Z + dz, 0.04f, 0.13f, 0.13f);
                    Part(X - 0.66f, 0.98f, Z + dz, 0.02f, 0.015f, 0.1f, 0f, 35f);
                    Part(X - 0.65f, 0.72f, Z + dz, 0.06f, 0.07f, 0.04f);
                }
                Part(X - 0.52f, 0.5f, Z + 0.2f, 0.05f, 0.04f, 1.5f);          // gân dập
            }
            // Dây cáp võng từ máy vào hộp đấu trên tường.
            Pipe(new Vector3(X + 0.5f, 0.9f, Z + 1.05f), new Vector3(-20.28f, 0.45f, Z + 1.2f), 0.06f);
            Pipe(new Vector3(-20.28f, 0.45f, Z + 1.2f), new Vector3(-20.08f, 1.3f, Z + 1.25f), 0.06f);
            Pipe(new Vector3(X + 0.5f, 0.6f, Z + 1.05f), new Vector3(-20.06f, 0.12f, Z + 1.5f), 0.045f);
            Part(-20.08f, 1.55f, Z + 1.2f, 0.16f, 0.6f, 0.44f);
            Part(-20.05f, 2.4f, Z + 1.2f, 0.08f, 1.1f, 0.08f);

            return mb.Emit(parent, broken ? "LabGeneratorBroken" : "LabGenerator", loaded, parent != null ? parent.gameObject.layer : 0);
        }
    }
}
