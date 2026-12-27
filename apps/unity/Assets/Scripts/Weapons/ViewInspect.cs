using UnityEngine;

namespace TenTides.Weapons
{
    /// <summary>
    /// Ngắm nghía vũ khí (phím F): port từ apps/client/src/game/battle/viewInspect.ts.
    /// </summary>
    public sealed class ViewInspect
    {
        public const float Duration = 2.5f;

        public struct Pose
        {
            public float Px, Py, Pz;
            public float Rx, Ry, Rz;
            public float Hand;
            public float Glint;
            public float Sweep;

            public void Reset()
            {
                Px = Py = Pz = Rx = Ry = Rz = Hand = Glint = Sweep = 0f;
            }
        }

        private static readonly float[][] Keys =
        {
            new[] { 0f,    0f,     0f,    0f,     0f,    0f,     0f },
            new[] { 0.45f, -0.10f, 0.06f, -0.02f, 0.10f, -0.30f, 0.78f },
            new[] { 1.05f, -0.11f, 0.07f, -0.03f, 0.16f, -0.42f, 0.90f },
            new[] { 1.55f, -0.10f, 0.06f, -0.03f, 0.10f, -0.20f, -0.95f },
            new[] { 2.05f, -0.06f, 0.04f, -0.02f, 0.05f, -0.08f, -0.35f },
            new[] { 2.50f, 0f,     0f,    0f,     0f,    0f,     0f },
        };

        public bool Request;
        public double AtMs;
        public float Weight;
        public float HoldSec = -1f;
        public string InspectHeld = "";

        public bool IsActive => AtMs > 0.0;

        public void Start(double nowMs, string heldKey)
        {
            AtMs = nowMs;
            Weight = 1f;
            InspectHeld = heldKey ?? "";
        }

        public void Cancel()
        {
            AtMs = 0.0;
            Weight = 0f; // tư thế quay về do WeaponViewModel.Reload.cs hoà trong 0,15 s
            Request = false;
        }

        public static void Evaluate(float t, ref Pose outPose)
        {
            outPose.Hand = 0f;
            outPose.Glint = 0f;
            outPose.Sweep = 0f;
            if (!(t > 0f && t < Duration))
            {
                outPose.Px = outPose.Py = outPose.Pz = outPose.Rx = outPose.Ry = outPose.Rz = 0f;
                return;
            }

            int i = 0;
            while (i < Keys.Length - 2 && t >= Keys[i + 1][0])
            {
                i++;
            }

            float[] k0 = Keys[i];
            float[] k1 = Keys[i + 1];
            float h = k1[0] - k0[0];
            float s = (t - k0[0]) / h;
            float s2 = s * s;
            float s3 = s2 * s;
            float h00 = 2f * s3 - 3f * s2 + 1f;
            float h10 = s3 - 2f * s2 + s;
            float h01 = -2f * s3 + 3f * s2;
            float h11 = s3 - s2;

            float Ch(int c) => h00 * k0[c] + h10 * h * Tangent(i, c) + h01 * k1[c] + h11 * h * Tangent(i + 1, c);

            outPose.Px = Ch(1);
            outPose.Py = Ch(2);
            outPose.Pz = Ch(3);
            outPose.Rx = Ch(4);
            outPose.Ry = Ch(5);
            outPose.Rz = Ch(6);

            float hk = t > 1.5f && t < 2.15f ? Mathf.Sin(((t - 1.5f) / 0.65f) * Mathf.PI) : 0f;
            outPose.Hand = hk * hk * 0.11f;
            outPose.Glint = Smooth01(t, 0.2f, 0.5f) * (1f - Smooth01(t, 2.0f, 2.35f));
            outPose.Sweep = t < 1.25f
                ? -1.6f + 3.2f * Smooth01(t, 0.3f, 1.2f)
                : 1.6f - 3.2f * Smooth01(t, 1.3f, 2.1f);
        }

        private static float Smooth01(float t, float a, float b)
        {
            float k = Mathf.Clamp01((t - a) / (b - a));
            return k * k * (3f - 2f * k);
        }

        private static float Tangent(int i, int c)
        {
            if (i <= 0 || i >= Keys.Length - 1)
            {
                return 0f;
            }
            float[] a = Keys[i - 1];
            float[] b = Keys[i + 1];
            return (b[c] - a[c]) / (b[0] - a[0]);
        }
    }
}
