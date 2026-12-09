using Colyseus;
using TenTides.Input;
using TenTides.Net.Schema;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TenTides.Net
{
    /// <summary>
    /// Người chơi cục bộ tạm cho P1_Net: capsule di chuyển bằng WASD (Input System),
    /// bám mặt Terrain, đồng bộ vị trí lên server qua NetClient (15 Hz) và xử lý CorrectMessage.
    /// </summary>
    public class LocalPlayerController : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private NetClient netClient;
        [SerializeField] private Terrain terrain;
        [SerializeField] private Transform followCamera;

        [Header("Movement")]
        [SerializeField] private float walkSpeed = 5.6f;
        [SerializeField] private float sprintSpeed = 8.6f;
        [SerializeField] private float turnSpeedDeg = 140f;
        [SerializeField] private float mouseLookSensitivity = 0.2f;

        [Header("Camera Follow")]
        [SerializeField] private Vector3 cameraOffset = new Vector3(0f, 3.2f, -6.5f);
        [SerializeField] private float cameraLookHeight = 1.5f;

        private bool _spawnedFromServer;
        private bool _hasServerFloor;
        private float _serverFloorY;
        private float _yawDeg;
        private float _cameraPitchDeg = 14f;
        private Vector2 _scriptedMoveInput;
        private float _scriptedYawDeltaDeg;
        private TenTidesInput _input;

        private void Awake()
        {
            if (netClient == null)
            {
                netClient = FindFirstObjectByType<NetClient>();
            }

            if (terrain == null)
            {
                terrain = Terrain.activeTerrain != null ? Terrain.activeTerrain : FindFirstObjectByType<Terrain>();
            }

            if (followCamera == null && Camera.main != null)
            {
                followCamera = Camera.main.transform;
            }

            _yawDeg = transform.eulerAngles.y;
        }

        private void OnEnable()
        {
            if (_input == null)
            {
                _input = new TenTidesInput();
                InputRebindStore.ApplySavedOverrides(_input);
            }
            _input.Player.Enable();

            if (netClient != null)
            {
                netClient.OnMapInfo += HandleMapInfo;
                netClient.OnRoomReady += HandleRoomReady;
                netClient.OnCorrectReceived += HandleCorrected;
                netClient.OnStateUpdated += HandleStateUpdated;
            }
        }

        private void OnDisable()
        {
            _input?.Player.Disable();

            if (netClient != null)
            {
                netClient.OnMapInfo -= HandleMapInfo;
                netClient.OnRoomReady -= HandleRoomReady;
                netClient.OnCorrectReceived -= HandleCorrected;
                netClient.OnStateUpdated -= HandleStateUpdated;
            }
        }

        private void OnDestroy()
        {
            if (_input != null)
            {
                if (Application.isPlaying)
                {
                    _input.Dispose();
                }
                else
                {
                    DestroyImmediate(_input.asset);
                }
                _input = null;
            }
        }

        public void SetScriptedInput(Vector2 move, float yawDeltaDeg = 0f)
        {
            _scriptedMoveInput = Vector2.ClampMagnitude(move, 1f);
            _scriptedYawDeltaDeg = yawDeltaDeg;
        }

        private void HandleMapInfo(NetClient.MapInfo info)
        {
            // Terrain cũ (nếu có) sắp bị thay bởi RoomMapLoader; xoá tham chiếu để lần snap/sample tới lấy Terrain mới.
            terrain = null;
            _hasServerFloor = false;
        }

        private void HandleRoomReady(Room<IslandState> room)
        {
            if (!_spawnedFromServer)
            {
                SnapFromServerState();
            }
        }

        private void HandleStateUpdated(IslandState state, bool isFirstState)
        {
            if (!_spawnedFromServer)
            {
                SnapFromServerState();
            }
        }

        private void SnapFromServerState()
        {
            if (netClient == null || !netClient.TryGetMyServerPlayer(out PlayerState me))
            {
                return;
            }

            RefreshTerrain();
            _spawnedFromServer = true;
            Vector3 pos = NetClient.WebToUnityPosition(me.x, me.y, me.z);
            pos.y = ResolveGroundY(pos.x, pos.z, pos.y);
            _yawDeg = (float)(-me.rotY * Mathf.Rad2Deg);
            transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, _yawDeg, 0f));
            UpdateCameraTransform();
            Debug.Log($"[Net] local spawned at unity=({pos.x:F2},{pos.y:F2},{pos.z:F2}) server=({me.x:F2},{me.y:F2},{me.z:F2})");
        }

        private void HandleCorrected(CorrectMessage msg)
        {
            RefreshTerrain();
            Vector3 corrected = NetClient.WebToUnityPosition(msg.x, msg.y, msg.z);
            _spawnedFromServer = true;
            corrected.y = ResolveGroundY(corrected.x, corrected.z, corrected.y);
            transform.position = corrected;
            UpdateCameraTransform();
        }

        private void Update()
        {
            Mouse mouse = Mouse.current;

            if (mouse != null && mouse.rightButton.isPressed)
            {
                Vector2 delta = mouse.delta.ReadValue();
                _yawDeg += delta.x * mouseLookSensitivity;
                _cameraPitchDeg = Mathf.Clamp(_cameraPitchDeg - delta.y * mouseLookSensitivity, -25f, 65f);
            }

            if (_input != null)
            {
                float turn = _input.Player.Lean.ReadValue<float>();
                _yawDeg += turn * turnSpeedDeg * Time.deltaTime;
            }

            _yawDeg += _scriptedYawDeltaDeg * Time.deltaTime;
            transform.rotation = Quaternion.Euler(0f, _yawDeg, 0f);

            Vector2 moveInput = _scriptedMoveInput;
            if (_input != null)
            {
                moveInput += _input.Player.Move.ReadValue<Vector2>();
            }

            if (moveInput.sqrMagnitude > 1f)
            {
                moveInput.Normalize();
            }

            bool moving = moveInput.sqrMagnitude > 0.001f;
            if (moving)
            {
                bool sprinting = _input != null && _input.Player.Sprint.IsPressed();
                float speed = sprinting ? sprintSpeed : walkSpeed;
                Vector3 moveDir = transform.right * moveInput.x + transform.forward * moveInput.y;
                moveDir.y = 0f;
                if (moveDir.sqrMagnitude > 0.0001f)
                {
                    moveDir.Normalize();
                }

                Vector3 nextPos = transform.position + moveDir * (speed * Time.deltaTime);
                float ty = SampleTerrainY(nextPos.x, nextPos.z, nextPos.y);
                if (_hasServerFloor && ty < _serverFloorY - 1f)
                {
                    nextPos.y = _serverFloorY;
                }
                else
                {
                    nextPos.y = ty;
                    _hasServerFloor = false;
                }
                transform.position = nextPos;
            }

            UpdateCameraTransform();

            if (netClient != null && netClient.IsConnected)
            {
                NetClient.UnityToWebPose(transform.position, _yawDeg, out double wx, out double wy, out double wz, out double rotY);
                var sample = new MoveSample
                {
                    x = wx,
                    y = wy,
                    z = wz,
                    rotY = rotY,
                    moving = moving,
                    sitting = false,
                    swimming = false,
                    crouching = false,
                    prone = false,
                    aiming = false,
                    aimPitch = 0.0,
                    lean = 0.0,
                    gait = 0,
                };
                netClient.SubmitLocalMove(in sample);
            }
        }

        private float ResolveGroundY(float ux, float uz, float serverY)
        {
            float ty = SampleTerrainY(ux, uz, serverY);
            // Nếu địa hình cục bộ thấp hơn mặt đất server > 1.5m (map server khác seed), giữ serverY để tránh bị CorrectMessage kéo giật liên tục.
            if (ty < serverY - 1.5f)
            {
                _serverFloorY = serverY;
                _hasServerFloor = true;
                return serverY;
            }

            _hasServerFloor = false;
            return ty;
        }

        private void RefreshTerrain()
        {
            if (terrain == null || !terrain.isActiveAndEnabled)
            {
                terrain = Terrain.activeTerrain != null ? Terrain.activeTerrain : FindFirstObjectByType<Terrain>();
            }
        }

        private float SampleTerrainY(float ux, float uz, float fallbackY)
        {
            RefreshTerrain();
            if (terrain == null || terrain.terrainData == null)
            {
                return fallbackY;
            }

            return terrain.SampleHeight(new Vector3(ux, 0f, uz)) + terrain.transform.position.y;
        }

        private void UpdateCameraTransform()
        {
            if (followCamera == null)
            {
                return;
            }

            Quaternion orbit = Quaternion.Euler(_cameraPitchDeg, _yawDeg, 0f);
            Vector3 target = transform.position + Vector3.up * cameraLookHeight;
            followCamera.position = target + orbit * new Vector3(cameraOffset.x, 0f, cameraOffset.z);
            followCamera.LookAt(target);
        }
    }
}
