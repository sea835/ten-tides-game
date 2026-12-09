using System;
using UnityEngine;
using TenTides.Localization;

namespace TenTides.UI
{
    /// <summary>Các bước của màn tải trận, theo thứ tự.</summary>
    public enum LoadStage
    {
        Waiting = 0,
        Shaders = 1,
        MapBuild = 2,
        MapAttach = 3,
        Ready = 4,
    }

    /// <summary>
    /// Gộp tiến độ làm nóng shader (PsoWarmup) và dựng bản đồ (RoomMapLoader) thành một thanh 0–1 chạy một chiều.
    /// Các nguồn tiến độ nằm ở asmdef khác nên màn tải (TenTides.UI.Battle) đọc chúng rồi đưa số vào đây.
    /// </summary>
    public static class LoadProgressMath
    {
        /// <summary>Phần của thanh dành cho làm nóng shader.</summary>
        public const float ShaderWeight = 0.30f;
        /// <summary>Phần dành cho dựng địa hình, hộp, thực vật (MapLoader.Load).</summary>
        public const float BuildWeight = 0.45f;
        /// <summary>Phần dành cho gắn các hệ vào bản đồ (cỏ, vân đất, khí quyển… qua MapLoaded).</summary>
        public const float AttachWeight = 0.25f;

        /// <summary>
        /// Tiến độ chung 0–1. Mỗi tham số là tiến độ riêng của bước đó (0–1). Không có bước shader (đã nóng sẵn hay tắt)
        /// thì bỏ phần trọng số của nó, thanh vẫn chạy từ 0 đến 1.
        /// </summary>
        public static float Overall(float shaders01, float build01, float attach01, bool includeShaders = true)
        {
            float shaderW = includeShaders ? ShaderWeight : 0f;
            float total = shaderW + BuildWeight + AttachWeight;
            float sum = Mathf.Clamp01(shaders01) * shaderW
                      + Mathf.Clamp01(build01) * BuildWeight
                      + Mathf.Clamp01(attach01) * AttachWeight;
            return sum / total;
        }

        /// <summary>Pha nạp bản đồ (khớp RoomMapLoader.LoadPhase): 0 rảnh, 1 chờ, 2 đang dựng, 3 đang gắn.</summary>
        public const int MapIdle = 0;
        public const int MapPending = 1;
        public const int MapBuilding = 2;
        public const int MapAttaching = 3;

        /// <summary>
        /// Chọn bước đang hiện và số trên thanh. Làm nóng shader (lúc mới mở game) và nạp bản đồ (lúc vào phòng) là hai phiên
        /// riêng; đang làm nóng thì ưu tiên hiện phần làm nóng.
        /// MapLoader.Load là một lệnh chặn nên không có số giữa chừng: chờ = 2%, đang dựng = 10%, xong thì phần dựng đầy.
        /// </summary>
        public static bool Evaluate(bool shadersActive, float shaders01, int mapPhase, float mapAttach01, out LoadStage stage, out float overall)
        {
            if (shadersActive)
            {
                stage = LoadStage.Shaders;
                overall = Mathf.Clamp01(shaders01);
                return true;
            }

            if (mapPhase == MapIdle)
            {
                stage = LoadStage.Ready;
                overall = 1f;
                return false;
            }

            float build = mapPhase == MapPending ? 0.02f : mapPhase == MapBuilding ? 0.10f : 1f;
            float attach = mapPhase == MapAttaching ? Mathf.Clamp01(mapAttach01) : 0f;
            stage = mapPhase == MapPending ? LoadStage.Waiting : mapPhase == MapBuilding ? LoadStage.MapBuild : LoadStage.MapAttach;
            overall = Overall(0f, build, attach, includeShaders: false);
            return true;
        }

        public static LoadStage StageOf(bool shadersActive, bool mapPending, bool mapBuilding, bool mapAttaching)
        {
            if (shadersActive) return LoadStage.Shaders;
            if (mapBuilding) return LoadStage.MapBuild;
            if (mapAttaching) return LoadStage.MapAttach;
            if (mapPending) return LoadStage.Waiting;
            return LoadStage.Ready;
        }

        public static string StageLabel(LoadStage stage)
        {
            switch (stage)
            {
                case LoadStage.Waiting: return Loc.Tr("Đang chuẩn bị trận…");
                case LoadStage.Shaders: return Loc.Tr("Đang làm nóng shader…");
                case LoadStage.MapBuild: return Loc.Tr("Đang dựng bản đồ…");
                case LoadStage.MapAttach: return Loc.Tr("Đang gắn cây, cỏ, ánh sáng…");
                default: return Loc.Tr("Sẵn sàng");
            }
        }

        /// <summary>
        /// Thanh hiển thị chỉ đi tới: đuổi theo mục tiêu nhưng không bao giờ lùi (tiến độ thật có thể về 0 khi sang bước mới).
        /// </summary>
        public static float SmoothForward(float shown, float target, float dt, float rate = 6f)
        {
            if (target <= shown)
            {
                return shown;
            }

            float k = 1f - Mathf.Exp(-Mathf.Max(0f, rate) * Mathf.Max(0f, dt));
            return Mathf.Min(target, shown + (target - shown) * k + 0.0005f);
        }

        public static string PercentText(float progress01)
        {
            int pct = Mathf.Clamp(Mathf.FloorToInt(Mathf.Clamp01(progress01) * 100f + 0.0001f), 0, 100);
            return pct.ToString(System.Globalization.CultureInfo.InvariantCulture) + "%";
        }
    }
}
