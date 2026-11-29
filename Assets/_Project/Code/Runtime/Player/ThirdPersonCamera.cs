using UnityEngine;
using UnityEngine.InputSystem;

namespace SciFi.Player
{
    /// <summary>
    /// Câmera por cima do ombro. Mouse gira, botão direito aproxima (mira), parede no caminho puxa a câmera.
    /// Clique na tela prende o mouse; Esc solta.
    /// </summary>
    public class ThirdPersonCamera : MonoBehaviour
    {
        [SerializeField] private Transform target;
        [SerializeField] private Camera cam;
        [Tooltip("Para a câmera descer ao agachar e não dar zoom rolando/deslizando.")]
        [SerializeField] private PlayerController player;
        [SerializeField] private float pivotHeight = 1.55f;
        [SerializeField] private float sensitivity = 0.12f;
        [SerializeField] private float minPitch = -60f;
        [SerializeField] private float maxPitch = 70f;

        [Header("Normal")]
        [SerializeField] private float distance = 3.2f;
        [SerializeField] private float shoulder = 0.6f;
        [SerializeField] private float fieldOfView = 60f;

        [Header("Mirando (botão direito)")]
        [SerializeField] private float aimDistance = 1.45f;
        [SerializeField] private float aimShoulder = 0.62f;
        [SerializeField] private float aimFieldOfView = 44f;
        [SerializeField] private float aimBlendSpeed = 10f;

        [Header("Colisão")]
        [SerializeField] private float collisionRadius = 0.2f;
        [SerializeField] private LayerMask collisionMask = ~0;

        private float yaw;
        private float pitch = 10f;
        private float aimBlend;
        private float smoothedPivot;

        public float Yaw => yaw;
        public float Pitch => pitch;
        public Camera Cam => cam;

        /// <summary>Raio que sai do centro da tela (para onde a mira aponta).</summary>
        public Ray AimRay => cam != null ? cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f)) : new Ray(transform.position, transform.forward);

        private void Start()
        {
            if (cam == null) cam = GetComponentInChildren<Camera>();
            if (target != null) yaw = target.eulerAngles.y;
        }

        private void LateUpdate()
        {
            if (target == null || cam == null) return;
            Mouse mouse = Mouse.current;
            Keyboard keyboard = Keyboard.current;

            if (mouse != null && mouse.leftButton.wasPressedThisFrame && Cursor.lockState != CursorLockMode.Locked)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
            if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }

            if (mouse != null && Cursor.lockState == CursorLockMode.Locked)
            {
                Vector2 delta = mouse.delta.ReadValue() * sensitivity;
                yaw += delta.x;
                pitch = Mathf.Clamp(pitch - delta.y, minPitch, maxPitch);
            }

            bool aiming = mouse != null && mouse.rightButton.isPressed && (player == null || !player.AimBlocked);
            aimBlend = Mathf.MoveTowards(aimBlend, aiming ? 1f : 0f, aimBlendSpeed * Time.deltaTime);
            float dist = Mathf.Lerp(distance, aimDistance, aimBlend);
            float side = Mathf.Lerp(shoulder, aimShoulder, aimBlend);
            cam.fieldOfView = Mathf.Lerp(fieldOfView, aimFieldOfView, aimBlend);

            Quaternion rotation = Quaternion.Euler(pitch, yaw, 0f);
            float heightFactor = player != null ? Mathf.Clamp(player.CurrentHeight / player.StandHeight, 0.5f, 1f) : 1f;
            smoothedPivot = Mathf.Lerp(smoothedPivot <= 0f ? pivotHeight : smoothedPivot, pivotHeight * heightFactor,
                1f - Mathf.Exp(-12f * Time.deltaTime));
            Vector3 pivot = target.position + Vector3.up * smoothedPivot;
            Vector3 shoulderPoint = pivot + rotation * Vector3.right * side;
            Vector3 back = rotation * Vector3.back;

            // Parede atrás: a câmera chega mais perto em vez de atravessar.
            if (Physics.SphereCast(shoulderPoint, collisionRadius, back, out RaycastHit hit, dist, collisionMask,
                    QueryTriggerInteraction.Ignore) && !hit.transform.IsChildOf(target))
                dist = Mathf.Max(0.2f, hit.distance);

            transform.SetPositionAndRotation(shoulderPoint + back * dist, rotation);
        }
    }
}
