using System;
using System.Collections;
using TenTides.Net;
using UnityEngine;

namespace TenTides.Map
{
    /// <summary>
    /// Lắng nghe NetClient.OnMapInfo để nạp bản đồ đúng với trạng thái phòng (mode, battleMode, warMap, worldSeed)
    /// trước khi LocalPlayerController spawn nhân vật.
    /// </summary>
    public class RoomMapLoader : MonoBehaviour
    {
        /// <summary>Bước nạp bản đồ, để màn tải trận (TenTides.UI.Battle.MapLoadingScreen) vẽ thanh tiến độ.</summary>
        public enum LoadPhase
        {
            Idle = 0,
            /// <summary>Đã biết phải nạp bản đồ nào, chờ vài khung cho màn tải kịp hiện.</summary>
            Pending = 1,
            /// <summary>Đang chạy MapLoader.Load (một lệnh chặn, thanh đứng ở đầu bước này).</summary>
            Building = 2,
            /// <summary>Đang gắn các hệ vào bản đồ (từng người nghe MapLoaded một khung).</summary>
            Attaching = 3,
        }

        [Header("References")]
        [SerializeField] private NetClient netClient;

        [Header("Visual Materials (optional, keeps shaders in builds)")]
        [SerializeField] private Material terrainMaterial;
        [SerializeField] private Material waterMaterial;
        [SerializeField] private Material boxTemplateMaterial;
        [SerializeField] private Material flagPoleMaterial;
        [SerializeField] private Material flagBannerMaterial;
        [Tooltip("Vật liệu bề mặt + prefab đồ vật; bắt buộc cho bản build")]
        [SerializeField] private MapArtLibrary artLibrary;

        [Tooltip("Làm nóng shader/PSO (MapPrewarm) trước khi tắt màn tải")]
        [SerializeField] private bool prewarmOnLoad = true;

        /// <summary>Số khung chờ trước khi dựng, đủ để màn tải vẽ ra ít nhất một lần.</summary>
        private const int FramesBeforeBuild = 2;

        private LoadedMap _currentMap;
        private string _loadedMapId;
        private uint _loadedSeed;
        private Coroutine _loadRoutine;
        private string _pendingMapId;
        private uint _pendingSeed;

        public LoadedMap CurrentMap => _currentMap;

        /// <summary>Bước nạp hiện tại (Idle khi không nạp gì).</summary>
        public LoadPhase Phase { get; private set; }
        public bool IsLoading => Phase != LoadPhase.Idle;
        /// <summary>Tiến độ dựng (MapLoader.Load): 0 khi chưa xong, 1 khi xong.</summary>
        public float BuildProgress01 { get; private set; }
        /// <summary>Tiến độ gắn các hệ vào bản đồ: số người nghe MapLoaded đã chạy / tổng.</summary>
        public float AttachProgress01 { get; private set; }
        /// <summary>Bản đồ đang nạp (rỗng khi Idle).</summary>
        public string LoadingMapId => Phase == LoadPhase.Idle ? string.Empty : _pendingMapId ?? string.Empty;

        /// <summary>Bản đồ vừa nạp xong (đã có Terrain, hộp, thực vật). Module hình ảnh (vân đất, cỏ…) cắm vào đây thay vì sửa MapLoader.</summary>
        public event Action<LoadedMap> MapLoaded;

        // Sự kiện gọi trước khi tắt màn tải để các hệ ngoài assembly Map làm nóng tài nguyên, tránh khung ~19 MB đầu trận.
        public static event Action Prewarming;

        private void Awake()
        {
            if (netClient == null)
            {
                netClient = FindFirstObjectByType<NetClient>();
            }
        }

        private void OnEnable()
        {
            if (netClient == null)
            {
                netClient = FindFirstObjectByType<NetClient>();
            }

            if (netClient != null)
            {
                netClient.OnMapInfo += HandleMapInfo;
                if (netClient.HasMapInfo)
                {
                    HandleMapInfo(netClient.CurrentMapInfo);
                }
            }
        }

        private void OnDisable()
        {
            if (netClient != null)
            {
                netClient.OnMapInfo -= HandleMapInfo;
            }

            CancelLoadRoutine();
        }

        private void OnDestroy()
        {
            UnloadCurrentMap();
        }

        public void UnloadCurrentMap()
        {
            CancelLoadRoutine();
            _loadedMapId = null;
            _loadedSeed = 0;
            if (_currentMap != null)
            {
                _currentMap.Dispose();
                _currentMap = null;
            }
        }

        private void HandleMapInfo(NetClient.MapInfo info)
        {
            if (!MapCatalog.TryResolveFromState(info.Mode, info.BattleMode, info.WarMap, info.WorldSeed, out string mapId, out uint seed, out string reason))
            {
                UnloadCurrentMap();
                Debug.LogWarning($"[Map] {reason}");
                return;
            }

            if (_currentMap != null &&
                string.Equals(_loadedMapId, mapId, StringComparison.Ordinal) &&
                _loadedSeed == seed)
            {
                return;
            }

            // Đang nạp đúng bản đồ này rồi (gói thông tin phòng tới lại): đừng bắt đầu lại từ đầu.
            if (IsLoading &&
                string.Equals(_pendingMapId, mapId, StringComparison.Ordinal) &&
                _pendingSeed == seed)
            {
                return;
            }

            UnloadCurrentMap();
            _pendingMapId = mapId;
            _pendingSeed = seed;
            if (Application.isPlaying && isActiveAndEnabled)
            {
                // Chạy từng bước qua nhiều khung để màn tải có tiến độ và không dồn mọi việc vào một khung.
                Phase = LoadPhase.Pending;
                BuildProgress01 = 0f;
                AttachProgress01 = 0f;
                _loadRoutine = StartCoroutine(LoadRoutine(mapId, seed));
                return;
            }

            // Ngoài Play mode (test, công cụ chụp ảnh): nạp luôn một mạch như trước.
            if (TryBuild(mapId, seed))
            {
                InvokeMapLoaded(_currentMap);
            }

            Phase = LoadPhase.Idle;
        }

        private IEnumerator LoadRoutine(string mapId, uint seed)
        {
            for (int i = 0; i < FramesBeforeBuild; i++)
            {
                yield return null;
            }

            Phase = LoadPhase.Building;
            bool built = TryBuild(mapId, seed);
            BuildProgress01 = 1f;
            if (!built)
            {
                FinishLoad();
                yield break;
            }

            Phase = LoadPhase.Attaching;
            LoadedMap map = _currentMap;
            Action<LoadedMap> handlers = MapLoaded;
            Delegate[] list = handlers != null ? handlers.GetInvocationList() : Array.Empty<Delegate>();
            for (int i = 0; i < list.Length; i++)
            {
                // Bản đồ đã bị thay giữa chừng (vào phòng khác): bỏ phần còn lại.
                if (!ReferenceEquals(_currentMap, map))
                {
                    FinishLoad();
                    yield break;
                }

                yield return null;
                try
                {
                    using var hitch = TenTides.Core.HitchLog.Scope(list[i].Method.DeclaringType?.Name);
                    ((Action<LoadedMap>)list[i])(map);
                }
                catch (Exception e)
                {
                    Debug.LogException(e);
                }

                AttachProgress01 = (i + 1f) / list.Length;
            }

            AttachProgress01 = 1f;
            // Gọi làm nóng tài nguyên xe/máy bay trước MapPrewarm (để GC.Collect dọn luôn) và trước khi tắt màn tải, tránh khung ~19 MB đầu trận.
            InvokePrewarming();
            _ = TenTides.WreckSmoke.CombatFx.Instance; // dựng pool nổ/khói trước MapPrewarm, không đợi vụ nổ đầu
            // Làm nóng shader/PSO và chờ các hệ dựng trễ xong khi màn tải còn che (Phase vẫn Attaching), wave-l perf-gfx.
            if (prewarmOnLoad)
            {
                IEnumerator warm = MapPrewarm.Run(map, Camera.main, artLibrary != null ? artLibrary.prewarm : null);
                try
                {
                    while (ReferenceEquals(_currentMap, map))
                    {
                        bool more;
                        try
                        {
                            more = warm.MoveNext();
                        }
                        catch (Exception e)
                        {
                            Debug.LogException(e);
                            break;
                        }

                        if (!more) break;
                        yield return warm.Current;
                    }
                }
                finally
                {
                    (warm as IDisposable)?.Dispose();
                }
            }

            FinishLoad();
        }

        private void FinishLoad()
        {
            Phase = LoadPhase.Idle;
            _loadRoutine = null;
        }

        private void CancelLoadRoutine()
        {
            if (_loadRoutine != null)
            {
                StopCoroutine(_loadRoutine);
                _loadRoutine = null;
            }

            Phase = LoadPhase.Idle;
        }

        private bool TryBuild(string mapId, uint seed)
        {
            try
            {
                using var hitch = TenTides.Core.HitchLog.Scope("bản-đồ.dựng");
                _currentMap = MapLoader.Load(mapId, seed, BuildVisualOptions());
                _loadedMapId = mapId;
                _loadedSeed = seed;
                return true;
            }
            catch (Exception e)
            {
                Debug.LogError($"[Map] Failed to load '{mapId}' (seed={seed}): {e.Message}");
                return false;
            }
        }

        private void InvokeMapLoaded(LoadedMap map)
        {
            try
            {
                MapLoaded?.Invoke(map);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
        }

        private static void InvokePrewarming()
        {
            Action handlers = Prewarming;
            if (handlers == null) return;
            Delegate[] list = handlers.GetInvocationList();
            for (int i = 0; i < list.Length; i++)
            {
                try
                {
                    using var hitch = TenTides.Core.HitchLog.Scope(list[i].Method.DeclaringType?.Name);
                    ((Action)list[i])();
                }
                catch (Exception e)
                {
                    Debug.LogException(e);
                }
            }
        }

        private MapVisualOptions BuildVisualOptions()
        {
            // Không để boxTemplateMaterial (URP Lit mặc định) chặn đường PuddleLit của MapLoader; chỉ truyền BoxShader khi dùng shader riêng.
            Shader boxShader = boxTemplateMaterial != null && boxTemplateMaterial.shader != null &&
                               boxTemplateMaterial.shader.name != Settings.ShaderLibrary.LitName
                ? boxTemplateMaterial.shader
                : null;
            return new MapVisualOptions
            {
                TerrainMaterial = terrainMaterial,
                WaterMaterial = waterMaterial,
                BoxShader = boxShader,
                FlagPoleMaterial = flagPoleMaterial,
                FlagBannerMaterial = flagBannerMaterial,
                BoxMaterials = artLibrary != null ? artLibrary.SurfaceMap() : null,
                PropPrefabs = artLibrary != null ? artLibrary.PropMap() : null,
            };
        }
    }
}
