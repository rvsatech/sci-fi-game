using Rogue.Core;
using UnityEngine;

namespace Rogue.Gameplay
{
    /// <summary>
    /// Parkour vertical (agarrar beirada):
    /// - No ar, indo de frente para uma parede, se a beirada estiver ao alcance da mão,
    ///   o personagem agarra. Só alcança o que o pulo permite (blocos muito altos não).
    /// - Obstáculos baixos (até quickMantleMaxHeight): sobe direto, sem ficar pendurado.
    /// - Obstáculos altos: fica PENDURADO com as mãos na beirada.
    ///     Espaço = sobe de vez.   S = solta.
    /// - Nada com a layer NonClimbable (gelo) pode ser agarrado.
    /// </summary>
    public sealed partial class PlayerMotor
    {
        private struct LedgeInfo
        {
            public float TopY;
            public float Height;
            public Vector3 Normal;
            public Vector3 WallPoint;
            public Vector3 StandPoint;
        }

        private bool TryFindLedge(Vector3 wishDir, out LedgeInfo ledge) => TryFindLedge(wishDir, out ledge, -1f);

        private bool TryFindLedge(Vector3 wishDir, out LedgeInfo ledge, float detectDistance)
        {
            ledge = default;

            // Só agarra se estiver segurando uma tecla na direção da parede.
            Vector3 direction = Flat(wishDir);
            if (direction.sqrMagnitude < 0.01f) return false;
            direction.Normalize();

            float radius = controller.radius;
            Vector3 feet = transform.position;
            int mask = config.environmentMask;

            // 1) Tem parede na frente? (raio na altura da cintura)
            Vector3 waist = feet + Vector3.up * Mathf.Max(controller.stepOffset + 0.15f, 0.5f);
            float detect = detectDistance > 0f ? detectDistance : config.ledgeDetectDistance;
            if (!Physics.Raycast(waist, direction, out RaycastHit wall, radius + detect,
                    mask, QueryTriggerInteraction.Ignore))
                return false;

            if (IsNonClimbable(wall.collider)) return false;
            if (Mathf.Abs(wall.normal.y) > 0.3f) return false;

            Vector3 normal = Flat(wall.normal);
            if (normal.sqrMagnitude < 0.0001f) return false;
            normal.Normalize();

            // Precisa estar indo de frente para a parede.
            if (Vector3.Dot(direction, -normal) < 0.5f) return false;

            // 2) Onde fica o topo? Desce um raio do alcance máximo da mão, um pouco "dentro" do bloco.
            float reachY = feet.y + config.ledgeMaxReach;
            Vector3 probe = wall.point - normal * 0.15f;
            probe.y = reachY + 0.05f;

            // Se o ponto de partida já está dentro de algo, a parede continua acima do alcance.
            if (Physics.CheckSphere(probe, 0.05f, mask, QueryTriggerInteraction.Ignore)) return false;

            float minY = feet.y + config.ledgeMinHeight;
            float castDistance = probe.y - minY;
            if (castDistance <= 0f) return false;

            if (!Physics.Raycast(probe, Vector3.down, out RaycastHit top, castDistance, mask, QueryTriggerInteraction.Ignore))
                return false;

            if (top.normal.y < 0.7f) return false;          // topo precisa ser "chão"
            if (IsNonClimbable(top.collider)) return false;

            // 3) Cabe em cima (pelo menos agachado)?
            Vector3 stand = new Vector3(wall.point.x, top.point.y, wall.point.z) - normal * (radius + 0.2f);
            float checkRadius = radius * 0.95f;
            Vector3 capsuleBottom = stand + Vector3.up * (checkRadius + 0.05f);
            Vector3 capsuleTop = stand + Vector3.up * Mathf.Max(checkRadius + 0.05f, config.crouchHeight - checkRadius);
            if (Physics.CheckCapsule(capsuleBottom, capsuleTop, checkRadius, mask, QueryTriggerInteraction.Ignore))
                return false;

            ledge = new LedgeInfo
            {
                TopY = top.point.y,
                Height = top.point.y - feet.y,
                Normal = normal,
                WallPoint = wall.point,
                StandPoint = stand
            };
            return true;
        }

        /// <summary>
        /// Espaço no chão correndo de frente para um bloco baixo:
        /// fino (dá para ver o chão do outro lado) = vault, passa por cima sem parar;
        /// grosso = sobe nele (subida rápida, sem pendurar).
        /// </summary>
        private bool TryStartVault(Vector3 wishDir, Vector3 flat)
        {
            if (flat.magnitude < config.vaultMinSpeed) return false;
            if (!TryFindLedge(wishDir, out LedgeInfo ledge, config.vaultDetectDistance)) return false;
            if (ledge.Height < config.vaultMinHeight || ledge.Height > config.quickMantleMaxHeight) return false;

            Vector3 direction = -ledge.Normal;
            int mask = config.environmentMask;
            float farEdge = -1f;
            for (float d = 0.15f; d <= config.vaultMaxDepth + 0.01f; d += 0.15f)
            {
                Vector3 probe = ledge.WallPoint + direction * d;
                probe.y = ledge.TopY + 0.3f;
                bool solid = Physics.Raycast(probe, Vector3.down, out RaycastHit hit, 0.6f, mask, QueryTriggerInteraction.Ignore);
                if (!solid || hit.point.y < ledge.TopY - 0.3f) { farEdge = d; break; }
            }

            state.JumpBufferTimer = 0f;
            if (farEdge < 0f)
            {
                StartLedge(ledge); // grosso: sobe em cima
                return true;
            }

            // Fino: aterrissa do outro lado, longe o bastante para a cápsula não encostar no bloco.
            Vector3 land = ledge.WallPoint + direction * (farEdge + controller.radius + 0.25f);
            land.y = transform.position.y;
            Vector3 clear = land + Vector3.up * (controller.radius + 0.05f);
            if (Physics.CheckSphere(clear, controller.radius * 0.9f, mask, QueryTriggerInteraction.Ignore))
            {
                StartLedge(ledge); // do outro lado não cabe: sobe em cima
                return true;
            }

            StartLedge(ledge);
            state.Mode = MotorMode.LedgeClimb;
            state.QuickMantle = true;
            state.Vaulting = true;
            state.VaultHeight = ledge.Height;
            state.VaultLandPoint = land;
            state.VaultDirection = direction;
            state.VaultSpeed = Mathf.Max(flat.magnitude, config.runSpeed);
            state.VaultDuration = ledge.Height <= config.vaultOneHandMaxHeight ? config.vaultLowTime : config.vaultHighTime;
            state.VaultStart = transform.position;
            state.ActionLockTimer = config.actionLockTime;
            return true;
        }

        /// <summary>
        /// Vault: dura exatamente o tempo da animação (vaultLowTime/vaultHighTime). Vai do ponto de partida até o
        /// ponto de aterrissar do outro lado em linha reta, subindo num arco que passa por cima do bloco.
        /// </summary>
        private void SimulateVault(float dt)
        {
            float t = Mathf.Clamp01(state.LedgeTimer / Mathf.Max(0.1f, state.VaultDuration));
            Vector3 flatTarget = Vector3.Lerp(Flat(state.VaultStart), Flat(state.VaultLandPoint), t);
            // Arco: sobe rápido até a altura do bloco (primeiro terço), segue por cima e desce no fim.
            float clear = state.LedgeTopY + 0.1f - state.VaultStart.y;
            float lift = t < 0.35f ? Mathf.Sin(t / 0.35f * Mathf.PI * 0.5f) : t < 0.75f ? 1f : Mathf.Cos((t - 0.75f) / 0.25f * Mathf.PI * 0.5f);
            Vector3 target = new Vector3(flatTarget.x, state.VaultStart.y + clear * lift, flatTarget.z);
            controller.Move(target - transform.position);

            if (t >= 1f)
            {
                state.Vaulting = false;
                state.Mode = MotorMode.Locomotion;
                state.LedgeCooldown = 0.3f;
                state.Velocity = state.VaultDirection * state.VaultSpeed;
                state.Crouching = false;
            }
        }

        private void StartLedge(in LedgeInfo ledge)
        {
            state.Vaulting = false;
            state.ActionLockTimer = config.actionLockTime;
            state.LedgeTopY = ledge.TopY;
            state.LedgeNormal = ledge.Normal;
            state.LedgeWallPoint = ledge.WallPoint;
            state.LedgeStandPoint = ledge.StandPoint;
            state.LedgeTimer = 0f;
            state.ClimbPhase = 0;
            state.Velocity = Vector3.zero;
            state.Grounded = false;
            state.Crouching = false;
            state.SpeedMultiplier = 1f;

            state.QuickMantle = ledge.Height <= config.quickMantleMaxHeight;
            state.Mode = state.QuickMantle ? MotorMode.LedgeClimb : MotorMode.LedgeHang;
        }

        /// <summary>Posição dos pés quando pendurado: encostado na parede, mãos na beirada.</summary>
        private Vector3 HangPosition()
        {
            Vector3 wall = Flat(state.LedgeWallPoint) + state.LedgeNormal * (controller.radius + 0.03f);
            return new Vector3(wall.x, state.LedgeTopY - config.hangHandHeight, wall.z);
        }

        private void SimulateLedgeHang(in PlayerInputFrame frame, float dt)
        {
            state.LedgeTimer += dt;
            UpdateHeight(config.standHeight, dt);

            // Encaixa na posição de pendurado.
            Vector3 toTarget = HangPosition() - transform.position;
            controller.Move(Vector3.ClampMagnitude(toTarget, config.hangSnapSpeed * dt));
            state.Velocity = Vector3.zero;
            state.Grounded = false;

            // Soltar: só S (Shift não solta mais).
            if (state.LedgeTimer > 0.1f && frame.Move.y < -0.5f)
            {
                state.Mode = MotorMode.Locomotion;
                state.LedgeCooldown = config.ledgeRegrabCooldown;
                return;
            }

            // Subir: Espaço.
            if (state.JumpBufferTimer > 0f && state.LedgeTimer >= config.hangMinTime)
            {
                state.JumpBufferTimer = 0f;
                state.Mode = MotorMode.LedgeClimb;
                state.ClimbPhase = 0;
                state.LedgeTimer = 0f;
                state.QuickMantle = false;
            }
        }

        private void SimulateLedgeClimb(in PlayerInputFrame frame, float dt)
        {
            state.LedgeTimer += dt;
            state.Grounded = false;
            state.Velocity = Vector3.zero;

            // Passa pela beirada agachado (cabe em lugares baixos).
            state.Crouching = true;
            UpdateHeight(config.crouchHeight, dt);

            if (state.Vaulting)
            {
                SimulateVault(dt);
                return;
            }
            float speedMultiplier = state.QuickMantle ? config.mantleSpeedMultiplier : 1f;
            Vector3 position = transform.position;

            if (state.ClimbPhase == 0)
            {
                // Fase 0: sobe reto (e encosta na parede) até o pé passar da beirada.
                float targetY = state.LedgeTopY + 0.05f;
                float up = Mathf.Min(targetY - position.y, config.climbUpSpeed * speedMultiplier * dt);
                Vector3 toWall = Flat(HangPosition() - position);
                Vector3 side = Vector3.ClampMagnitude(toWall, config.climbUpSpeed * speedMultiplier * dt);
                controller.Move(new Vector3(side.x, Mathf.Max(0f, up), side.z));

                if (transform.position.y >= targetY - 0.01f)
                    state.ClimbPhase = 1;
            }
            else
            {
                // Fase 1: passa por cima da beirada até o ponto de ficar em pé.
                Vector3 toStand = Flat(state.LedgeStandPoint - position);
                controller.Move(Vector3.ClampMagnitude(toStand, config.climbForwardSpeed * speedMultiplier * dt));

                if (Flat(state.LedgeStandPoint - transform.position).sqrMagnitude < 0.0025f)
                    FinishClimb();
            }

            // Segurança: se travou em algo, termina mesmo assim.
            if (state.Mode == MotorMode.LedgeClimb && state.LedgeTimer > 1.5f)
                FinishClimb();
        }

        private void FinishClimb()
        {
            state.Mode = MotorMode.Locomotion;
            state.LedgeCooldown = 0.3f;
            state.Velocity = -state.LedgeNormal * 1f; // pequeno passo para frente
            state.SpeedMultiplier = 1f;
            // Continua agachado: no próximo tick levanta sozinho se houver espaço e não estiver segurando Shift.
        }
    }
}
