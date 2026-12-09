using TenTides.Bench;
using TenTides.Map;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TenTides.UI.Battle
{
    /// <summary>
    /// Gắn các bộ điều khiển HUD mới vào cảnh trận lúc chạy (cửa hàng B + băng bó 8/9, màn tải) mà không phải sửa cảnh .unity:
    /// cảnh nào có HudView thì thêm BattleShopController, cảnh nào có RoomMapLoader hay PsoWarmup thì thêm MapLoadingScreen.
    /// Đối tượng tạo ra thuộc cảnh đang nạp nên mất cùng cảnh.
    /// </summary>
    public static class HudRuntimeBootstrap
    {
        public const string RootName = "HudExtras";

        // Phải đặt trước khi PsoWarmup.Awake chạy để nó nhường phần hiển thị cho màn tải.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void ClaimWarmupOverlay()
        {
            PsoWarmup.ExternalOverlay = true;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Init()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            Ensure();
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => Ensure();

        /// <summary>Tạo (một lần) các bộ điều khiển còn thiếu. Trả số thành phần vừa thêm.</summary>
        public static int Ensure()
        {
            int added = 0;
            GameObject root = null;

            if (Object.FindFirstObjectByType<HudView>() != null && Object.FindFirstObjectByType<BattleShopController>() == null)
            {
                root = EnsureRoot();
                root.AddComponent<BattleShopController>();
                added++;
            }

            bool needsLoading = Object.FindFirstObjectByType<RoomMapLoader>() != null || Object.FindFirstObjectByType<PsoWarmup>() != null;
            if (needsLoading && Object.FindFirstObjectByType<MapLoadingScreen>() == null)
            {
                root = root != null ? root : EnsureRoot();
                root.AddComponent<MapLoadingScreen>();
                added++;
            }

            return added;
        }

        private static GameObject EnsureRoot()
        {
            GameObject existing = GameObject.Find(RootName);
            return existing != null ? existing : new GameObject(RootName);
        }
    }
}
