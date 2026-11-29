using UnityEngine;
using UnityEngine.InputSystem;

namespace SciFi.Player
{
    /// <summary>
    /// Movimento em 3ª pessoa. Números do protótipo (rogue-agents-mecanic):
    /// corrida 5,87 m/s · pulo +35% só no ar · cambalhota (Alt) 4,2 m em 0,6 s ·
    /// slide (segurar C) até 5 m, +35% · agachar (segurar Shift) 3 m/s.
    /// Lê teclado direto (Input System).
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class PlayerController : MonoBehaviour
    {
        public enum MoveState { Normal, Roll, Slide }

        [Header("Chão")]
        [SerializeField] private float runSpeed = 5.87f;
        [SerializeField] private float aimSpeedMultiplier = 0.85f;
        [SerializeField] private float acceleration = 80f;

        [Header("Pulo")]
        [SerializeField] private float gravity = 25f;
        [SerializeField] private float jumpHeight = 1.25f;
        [Tooltip("Pular para frente vai a corrida x isso, só no ar.")]
        [SerializeField] private float forwardJumpBoost = 1.35f;
        [SerializeField] private float airAcceleration = 45f;

        [Header("Agachar (segurar Shift)")]
        [SerializeField] private float standHeight = 1.8f;
        [SerializeField] private float crouchHeight = 1.1f;
        [SerializeField] private float crouchSpeed = 3f;
        [SerializeField] private float heightChangeSpeed = 8f;

        [Header("Slide (segurar C correndo)")]
        [SerializeField] private float slideDistance = 5f;
        [SerializeField] private float slideMinSpeed = 3f;
        [SerializeField] private float slideSpeedBoost = 1.35f;
        [SerializeField] private float slideCooldown = 0.35f;
        [SerializeField] private float slideHeight = 1f;
        [SerializeField] private float slideSteer = 2.5f;

        [Header("Cambalhota (Alt)")]
        [SerializeField] private float rollDistance = 4.2f;
        [SerializeField] private float rollDuration = 0.6f;
        [SerializeField] private float rollCooldown = 0.15f;
        [Tooltip("A partir daqui da cambalhota, Espaço já cancela em pulo e C emenda um slide.")]
        [SerializeField] private float rollCancelTime = 0.3f;
        [SerializeField] private float rollHeight = 1f;

        [Header("Giro do corpo")]
        [Tooltip("Maior = vira mais rápido (giro suave, como analógico).")]
        [SerializeField] private float turnSharpness = 14f;

        [Header("Efeitos")]
        [Tooltip("Poeira no chão ao rolar e deslizar (Cartoon FX).")]
        [SerializeField] private GameObject dustPrefab;
        [SerializeField] private float dustScale = 0.5f;

        [Header("Referências")]
        [SerializeField] private ThirdPersonCamera cameraRig;
        [SerializeField] private Animator animator;

        private CharacterController controller;
        private Vector3 velocity;
        private bool grounded;
        private float combatTimer;
        private bool crouching;

        private MoveState state;
        private float stateTime;
        private Vector3 moveDirection;   // direção da cambalhota/slide
        private float stateSpeed;
        private float slideTravelled;
        private float rollCooldownTimer, slideCooldownTimer;

        private static readonly int SpeedId = Animator.StringToHash("Speed");
        private static readonly int GroundedId = Animator.StringToHash("Grounded");
        private static readonly int AimingId = Animator.StringToHash("Aiming");
        private static readonly int CrouchId = Animator.StringToHash("Crouch");
        private static readonly int SlideId = Animator.StringToHash("Slide");
        private static readonly int RollId = Animator.StringToHash("Roll");

        /// <summary>Mirando (botão direito) ou atirou há pouco: o corpo olha para a mira.</summary>
        public bool InCombat => (IsAiming || combatTimer > 0f) && state != MoveState.Roll;
        public bool IsAiming { get; private set; }
        public bool Grounded => grounded;
        public bool IsRolling => state == MoveState.Roll;
        public bool IsSliding => state == MoveState.Slide;
        public bool IsCrouching => crouching && state == MoveState.Normal;
        /// <summary>Rolando ou deslizando: a câmera não dá zoom de mira.</summary>
        public bool AimBlocked => state != MoveState.Normal;
        /// <summary>Altura atual da cápsula (a câmera desce junto ao agachar).</summary>
        public float CurrentHeight => controller != null ? controller.height : standHeight;
        public float StandHeight => standHeight;

        public void NotifyFired() => combatTimer = 0.6f;

        private void Awake()
        {
            controller = GetComponent<CharacterController>();
            if (animator == null) animator = GetComponentInChildren<Animator>();
        }

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            Mouse mouse = Mouse.current;
            if (keyboard == null) return;

            float dt = Time.deltaTime;
            combatTimer -= dt;
            rollCooldownTimer -= dt;
            slideCooldownTimer -= dt;
            stateTime += dt;
            IsAiming = mouse != null && mouse.rightButton.isPressed && !AimBlocked;

            Vector2 input = Vector2.zero;
            if (keyboard.wKey.isPressed) input.y += 1f;
            if (keyboard.sKey.isPressed) input.y -= 1f;
            if (keyboard.dKey.isPressed) input.x += 1f;
            if (keyboard.aKey.isPressed) input.x -= 1f;
            input = Vector2.ClampMagnitude(input, 1f);

            float yaw = cameraRig != null ? cameraRig.Yaw : transform.eulerAngles.y;
            Vector3 wish = Quaternion.Euler(0f, yaw, 0f) * new Vector3(input.x, 0f, input.y);

            bool rollPressed = keyboard.leftAltKey.wasPressedThisFrame || keyboard.rightAltKey.wasPressedThisFrame;
            bool slideHeld = keyboard.cKey.isPressed;
            bool slidePressed = keyboard.cKey.wasPressedThisFrame;
            bool jumpPressed = keyboard.spaceKey.wasPressedThisFrame;
            crouching = keyboard.leftShiftKey.isPressed || (slideHeld && state == MoveState.Normal);

            grounded = controller.isGrounded;
            Vector3 flat = new Vector3(velocity.x, 0f, velocity.z);

            switch (state)
            {
                case MoveState.Roll:
                    flat = moveDirection * stateSpeed;
                    velocity.y = grounded ? -2f : velocity.y - gravity * dt;
                    if (stateTime >= rollCancelTime && grounded && jumpPressed)
                    {
                        EndState();
                        Jump(ref flat, input, runSpeed);
                    }
                    else if (stateTime >= rollCancelTime && slidePressed)
                    {
                        StartSlide(flat, wish);
                    }
                    else if (stateTime >= rollDuration)
                    {
                        EndState();
                        rollCooldownTimer = rollCooldown;
                    }
                    break;

                case MoveState.Slide:
                    // Desacelera para percorrer ~slideDistance e pode virar um pouco.
                    float decel = stateSpeed * stateSpeed / (2f * Mathf.Max(0.5f, slideDistance));
                    float speed = Mathf.Max(0f, flat.magnitude - decel * dt);
                    if (wish.sqrMagnitude > 0.01f)
                        moveDirection = Vector3.RotateTowards(moveDirection, wish.normalized, slideSteer * dt, 0f);
                    flat = moveDirection * speed;
                    slideTravelled += speed * dt;
                    velocity.y = grounded ? -2f : velocity.y - gravity * dt;

                    if (grounded && jumpPressed)
                    {
                        EndState();
                        Jump(ref flat, input, runSpeed);
                    }
                    else if (rollPressed && rollCooldownTimer <= 0f)
                    {
                        StartRoll(wish);
                        flat = moveDirection * stateSpeed;
                    }
                    else if (!slideHeld || speed <= crouchSpeed || slideTravelled >= slideDistance || !grounded)
                    {
                        EndState();
                        slideCooldownTimer = slideCooldown;
                    }
                    break;

                default:
                    float targetSpeed = runSpeed * (IsAiming ? aimSpeedMultiplier : 1f);
                    if (crouching) targetSpeed = Mathf.Min(targetSpeed, crouchSpeed);

                    if (grounded)
                    {
                        if (rollPressed && rollCooldownTimer <= 0f)
                        {
                            StartRoll(wish);
                            flat = moveDirection * stateSpeed;
                            break;
                        }
                        if (slidePressed && slideCooldownTimer <= 0f && flat.magnitude >= slideMinSpeed)
                        {
                            StartSlide(flat, wish);
                            flat = moveDirection * stateSpeed;
                            break;
                        }

                        flat = Vector3.MoveTowards(flat, wish * targetSpeed, acceleration * dt);
                        velocity.y = -2f; // gruda no chão (rampas)
                        if (jumpPressed && CanStandUp()) Jump(ref flat, input, targetSpeed);
                    }
                    else
                    {
                        // Controle no ar leve: muda de direção rápido sem passar da velocidade do pulo.
                        float limit = Mathf.Max(flat.magnitude, targetSpeed);
                        flat = Vector3.MoveTowards(flat, wish * limit, airAcceleration * dt);
                        velocity.y -= gravity * dt;
                    }
                    break;
            }

            velocity.x = flat.x;
            velocity.z = flat.z;
            UpdateHeight(dt);
            controller.Move(velocity * dt);

            UpdateFacing(wish, yaw, dt);
            UpdateAnimator(flat.magnitude);
        }

        // ===================== Ações =====================

        private void Jump(ref Vector3 flat, Vector2 input, float targetSpeed)
        {
            velocity.y = Mathf.Sqrt(2f * gravity * jumpHeight);
            if (input.y > 0.5f && flat.sqrMagnitude > 0.25f)
                flat = flat.normalized * Mathf.Max(flat.magnitude, targetSpeed * forwardJumpBoost);
        }

        private void StartRoll(Vector3 wish)
        {
            Vector3 forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            moveDirection = wish.sqrMagnitude > 0.01f ? wish.normalized : forward;
            stateSpeed = rollDistance / Mathf.Max(0.1f, rollDuration);
            state = MoveState.Roll;
            stateTime = 0f;
            transform.rotation = Quaternion.LookRotation(moveDirection, Vector3.up);
            if (animator != null) animator.SetTrigger(RollId);
            SpawnDust();
        }

        private void StartSlide(Vector3 flat, Vector3 wish)
        {
            Vector3 direction = flat.sqrMagnitude > 0.25f ? flat.normalized
                : wish.sqrMagnitude > 0.01f ? wish.normalized
                : Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            moveDirection = direction;
            stateSpeed = Mathf.Max(flat.magnitude, runSpeed) * slideSpeedBoost;
            velocity.x = moveDirection.x * stateSpeed;
            velocity.z = moveDirection.z * stateSpeed;
            slideTravelled = 0f;
            state = MoveState.Slide;
            stateTime = 0f;
            SpawnDust();
        }

        private void EndState()
        {
            state = MoveState.Normal;
            stateTime = 0f;
        }

        private void SpawnDust()
        {
            if (dustPrefab == null) return;
            GameObject dust = Instantiate(dustPrefab, transform.position + Vector3.up * 0.05f, Quaternion.identity);
            dust.transform.localScale *= dustScale;
            Destroy(dust, 2f);
        }

        // ===================== Cápsula =====================

        private float TargetHeight()
        {
            switch (state)
            {
                case MoveState.Roll: return rollHeight;
                case MoveState.Slide: return slideHeight;
                default: return crouching || !CanStandUp() ? crouchHeight : standHeight;
            }
        }

        /// <summary>Tem espaço em cima para ficar em pé?</summary>
        private bool CanStandUp()
        {
            if (controller.height >= standHeight - 0.01f) return true;
            float radius = controller.radius * 0.95f;
            Vector3 bottom = transform.position + Vector3.up * (controller.height - radius);
            float distance = standHeight - controller.height;
            return !Physics.SphereCast(bottom, radius, Vector3.up, out _, distance, ~0, QueryTriggerInteraction.Ignore);
        }

        private void UpdateHeight(float dt)
        {
            float height = Mathf.MoveTowards(controller.height, TargetHeight(), heightChangeSpeed * dt);
            controller.height = height;
            controller.center = new Vector3(0f, height * 0.5f + 0.02f, 0f);
        }

        // ===================== Corpo e animação =====================

        private void UpdateFacing(Vector3 wish, float cameraYaw, float dt)
        {
            float targetYaw;
            if (state == MoveState.Roll) return; // já olha para a direção da cambalhota
            if (state == MoveState.Slide && !InCombat) targetYaw = Mathf.Atan2(moveDirection.x, moveDirection.z) * Mathf.Rad2Deg;
            else if (InCombat) targetYaw = cameraYaw;
            else if (wish.sqrMagnitude > 0.01f) targetYaw = Mathf.Atan2(wish.x, wish.z) * Mathf.Rad2Deg;
            else return;

            float current = transform.eulerAngles.y;
            float step = Mathf.DeltaAngle(current, targetYaw) * (1f - Mathf.Exp(-turnSharpness * dt));
            transform.rotation = Quaternion.Euler(0f, current + step, 0f);
        }

        private void UpdateAnimator(float horizontalSpeed)
        {
            if (animator == null) return;
            animator.SetFloat(SpeedId, horizontalSpeed, 0.08f, Time.deltaTime);
            animator.SetBool(GroundedId, grounded || state != MoveState.Normal);
            animator.SetBool(AimingId, InCombat);
            animator.SetBool(CrouchId, IsCrouching);
            animator.SetBool(SlideId, IsSliding);
            // Camada da arma desliga na cambalhota (o corpo gira inteiro).
            if (animator.layerCount > 1)
            {
                float target = IsRolling ? 0f : 1f;
                float weight = Mathf.MoveTowards(animator.GetLayerWeight(1), target, Time.deltaTime * 8f);
                animator.SetLayerWeight(1, weight);
            }
        }
    }
}
