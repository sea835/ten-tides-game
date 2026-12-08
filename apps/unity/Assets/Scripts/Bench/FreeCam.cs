using UnityEngine;
using UnityEngine.InputSystem;

namespace TenTides.Bench
{
    /// <summary>
    /// Simple free-fly camera controlled via WASD/QE movement and right-mouse drag rotation using the Input System.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class FreeCam : MonoBehaviour
    {
        [SerializeField] private float moveSpeed = 25f;
        [SerializeField] private float sprintMultiplier = 3f;
        [SerializeField] private float lookSensitivity = 0.18f;
        [SerializeField] private float minSpeed = 2f;
        [SerializeField] private float maxSpeed = 200f;

        private float _yaw;
        private float _pitch;

        private void Awake()
        {
            SyncAnglesFromTransform();
        }

        private void OnEnable()
        {
            SyncAnglesFromTransform();
        }

        private void SyncAnglesFromTransform()
        {
            Vector3 euler = transform.eulerAngles;
            _yaw = euler.y;
            _pitch = euler.x > 180f ? euler.x - 360f : euler.x;
            _pitch = Mathf.Clamp(_pitch, -89f, 89f);
        }

        private void Update()
        {
            Keyboard kb = Keyboard.current;
            Mouse mouse = Mouse.current;

            if (mouse != null)
            {
                float scrollY = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scrollY) > 0.01f)
                {
                    float factor = scrollY > 0f ? 1.15f : 1f / 1.15f;
                    moveSpeed = Mathf.Clamp(moveSpeed * factor, minSpeed, maxSpeed);
                }

                if (mouse.rightButton.isPressed)
                {
                    Vector2 delta = mouse.delta.ReadValue();
                    _yaw += delta.x * lookSensitivity;
                    _pitch = Mathf.Clamp(_pitch - delta.y * lookSensitivity, -89f, 89f);
                    transform.rotation = Quaternion.Euler(_pitch, _yaw, 0f);
                }
            }

            if (kb == null)
            {
                return;
            }

            Vector3 dir = Vector3.zero;
            if (kb.wKey.isPressed) dir += transform.forward;
            if (kb.sKey.isPressed) dir -= transform.forward;
            if (kb.dKey.isPressed) dir += transform.right;
            if (kb.aKey.isPressed) dir -= transform.right;
            if (kb.eKey.isPressed || kb.spaceKey.isPressed) dir += Vector3.up;
            if (kb.qKey.isPressed || kb.cKey.isPressed) dir -= Vector3.up;

            if (dir.sqrMagnitude > 0.0001f)
            {
                float speed = moveSpeed;
                if (kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed)
                {
                    speed *= sprintMultiplier;
                }

                transform.position += dir.normalized * (speed * Time.unscaledDeltaTime);
            }
        }
    }
}
