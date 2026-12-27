using System;

namespace TenTides.Core.Water
{
    public enum WaterHitKind { Bullet, Blast, Body, Wake }

    /// <summary>Một tác động lên mặt nước, toạ độ thế giới Unity (m). Strength 0–1: đạn ~0,05, lựu đạn ~0,5, bom 1.</summary>
    public readonly struct WaterHit
    {
        public readonly float X, Y, Z, Radius, Strength;
        public readonly WaterHitKind Kind;

        public WaterHit(float x, float y, float z, float radius, float strength, WaterHitKind kind)
        {
            X = x; Y = y; Z = z; Radius = radius; Strength = strength; Kind = kind;
        }
    }

    /// <summary>Cầu nối giữa bên gây tác động (súng, nổ, người, xe) và mặt nước, để hai bên không tham chiếu nhau.</summary>
    public static class WaterEvents
    {
        public static bool HasWater;
        public static float SurfaceY;
        public static event Action<WaterHit> Hit;

        public static void Raise(in WaterHit hit) => Hit?.Invoke(hit);
    }
}
