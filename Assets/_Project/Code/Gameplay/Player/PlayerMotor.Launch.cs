using UnityEngine;

namespace Rogue.Gameplay
{
    /// <summary>Arremesso por fora (mina de impulso): joga o personagem para o ar com a velocidade pedida.</summary>
    public sealed partial class PlayerMotor
    {
        /// <summary>
        /// Lança o personagem: sai de cambalhota/slide/parede/beirada e vai para o ar com essa velocidade.
        /// O controle no ar continua valendo (dá para corrigir a direção), e a velocidade não é cortada no ar.
        /// </summary>
        public void Launch(Vector3 velocity)
        {
            if (!enabled) return;
            state.Mode = MotorMode.Locomotion;
            state.Prone = false;
            state.Velocity = velocity;
            state.Launched = true;
            state.Grounded = false;
            state.JumpedSinceGrounded = true;
            state.JumpBufferTimer = 0f;
            state.SpeedMultiplier = 1f;
            state.LedgeCooldown = Mathf.Max(state.LedgeCooldown, 0.35f); // não gruda na beirada logo na subida
        }
    }
}
