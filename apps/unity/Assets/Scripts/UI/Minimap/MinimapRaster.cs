using System;
using System.Collections.Generic;
using UnityEngine;

namespace TenTides.UI
{
    /// <summary>Loại khối vẽ lên nền bản đồ; vẽ theo đúng thứ tự khai báo (sau đè trước).</summary>
    public enum MinimapShape
    {
        Road,
        Bridge,
        Floor,
        Roof,
        Wall,
        Block,
        Sandbag,
    }

    /// <summary>Hình chữ nhật xoay trên mặt bằng, toạ độ web (rot như BoxPlacement.rot).</summary>
    public struct MinimapRect
    {
        public float X, Z, W, D, Rot;
        public MinimapShape Shape;
    }

    /// <summary>Nền bản đồ nhỏ đã vẽ sẵn: texture phủ [−Half, Half]², hàng trên là z = −Half; Height tra độ cao tại (x, z) web.</summary>
    public sealed class MinimapBackground
    {
        public Texture2D Texture;
        public float Half;
        public Func<float, float, float> Height;
    }

    /// <summary>Vẽ nền bản đồ một lần trên CPU: địa hình có bóng đổ, đường đồng mức, hào, sông, đường, nhà, bao cát.</summary>
    public static class MinimapRaster
    {
        public const int MaxSize = 1024;
        private const float ContourStep = 5f;

        private static readonly Color Water = new Color32(46, 98, 128, 255);
        private static readonly Color32[] ShapeColors =
        {
            new Color32(196, 184, 152, 255), // đường
            new Color32(214, 206, 180, 255), // cầu
            new Color32(150, 143, 132, 255), // sàn nhà
            new Color32(156, 126, 112, 255), // mái
            new Color32(232, 226, 212, 255), // tường
            new Color32(170, 168, 162, 255), // khối đặc
            new Color32(196, 168, 112, 255), // bao cát
        };

        /// <param name="height">Độ cao (m) tại (x, z) web.</param>
        /// <returns>size×size điểm ảnh, hàng 0 là z = −half, cột 0 là x = −half.</returns>
        public static Color32[] Bake(int size, float half, Func<float, float, float> height, float seaLevel, Color ground, IReadOnlyList<MinimapRect> rects)
        {
            float texel = half * 2f / size;
            var h = new float[size * size];
            for (int row = 0; row < size; row++)
            {
                float z = -half + (row + 0.5f) * texel;
                for (int col = 0; col < size; col++) h[row * size + col] = height(-half + (col + 0.5f) * texel, z);
            }

            var pixels = new Color32[size * size];
            int reach = Mathf.Max(1, Mathf.RoundToInt(3f / texel)); // ~3 m: cỡ nửa miệng hào
            for (int row = 0; row < size; row++)
            {
                for (int col = 0; col < size; col++)
                {
                    int i = row * size + col;
                    float c = h[i];
                    float w = h[row * size + Mathf.Max(0, col - 1)], e = h[row * size + Mathf.Min(size - 1, col + 1)];
                    float n = h[Mathf.Max(0, row - 1) * size + col], s = h[Mathf.Min(size - 1, row + 1) * size + col];
                    if (c < seaLevel)
                    {
                        pixels[i] = Water * Mathf.Lerp(1f, 0.65f, (seaLevel - c) / 6f);
                        pixels[i].a = 255;
                        continue;
                    }

                    // Nắng từ tây bắc: sườn quay về đó sáng, sườn khuất tối.
                    float shade = Mathf.Clamp(1f + ((e - w) + (s - n)) / (2f * texel) * 0.55f, 0.55f, 1.4f);
                    shade *= Mathf.Lerp(0.9f, 1.18f, (c - seaLevel) / 30f);
                    // Thấp hơn hẳn xung quanh = hào, hố.
                    float around = 0.25f * (h[row * size + Mathf.Max(0, col - reach)] + h[row * size + Mathf.Min(size - 1, col + reach)]
                        + h[Mathf.Max(0, row - reach) * size + col] + h[Mathf.Min(size - 1, row + reach) * size + col]);
                    if (around - c > 0.5f) shade *= 0.62f;
                    int band = Mathf.FloorToInt(c / ContourStep);
                    if (band != Mathf.FloorToInt(e / ContourStep) || band != Mathf.FloorToInt(s / ContourStep)) shade *= 0.82f;

                    Color px = ground * shade;
                    px.a = 1f;
                    pixels[i] = px;
                }
            }

            if (rects != null)
            {
                for (var shape = MinimapShape.Road; shape <= MinimapShape.Sandbag; shape++)
                {
                    for (int k = 0; k < rects.Count; k++)
                    {
                        if (rects[k].Shape == shape) Fill(pixels, size, half, texel, rects[k], ShapeColors[(int)shape]);
                    }
                }
            }

            return pixels;
        }

        private static void Fill(Color32[] pixels, int size, float half, float texel, in MinimapRect r, Color32 color)
        {
            float c = Mathf.Cos(r.Rot), s = Mathf.Sin(r.Rot);
            // Tường mỏng hơn một điểm ảnh vẫn phải thấy.
            float hw = Mathf.Max(r.W * 0.5f, texel * 0.7f), hd = Mathf.Max(r.D * 0.5f, texel * 0.7f);
            float ex = Mathf.Abs(c) * hw + Mathf.Abs(s) * hd, ez = Mathf.Abs(s) * hw + Mathf.Abs(c) * hd;
            int x0 = Mathf.Max(0, Mathf.FloorToInt((r.X - ex + half) / texel)), x1 = Mathf.Min(size - 1, Mathf.CeilToInt((r.X + ex + half) / texel));
            int z0 = Mathf.Max(0, Mathf.FloorToInt((r.Z - ez + half) / texel)), z1 = Mathf.Min(size - 1, Mathf.CeilToInt((r.Z + ez + half) / texel));
            for (int row = z0; row <= z1; row++)
            {
                float dz = -half + (row + 0.5f) * texel - r.Z;
                for (int col = x0; col <= x1; col++)
                {
                    float dx = -half + (col + 0.5f) * texel - r.X;
                    // rot như three.js quanh trục y: trục u = (cos, −sin), trục v = (sin, cos).
                    if (Mathf.Abs(dx * c - dz * s) <= hw && Mathf.Abs(dx * s + dz * c) <= hd) pixels[row * size + col] = color;
                }
            }
        }
    }
}
