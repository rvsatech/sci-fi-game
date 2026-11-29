using UnityEngine;

namespace Rogue.Gameplay
{
    /// <summary>
    /// Área de regeneração (anel verde na base): dentro do círculo, a vida volta healPerSecond por segundo,
    /// depois de alguns instantes sem levar dano. O HUD mostra "REGENERANDO" (PlayerInside).
    /// </summary>
    public sealed class HealZone : MonoBehaviour
    {
        [SerializeField] private float radius = 3f;
        [SerializeField] private float healPerSecond = 25f;
        [Tooltip("Segundos sem levar dano para começar a curar.")]
        [SerializeField] private float delayAfterDamage = 1f;
        [SerializeField] private Transform pulse;

        /// <summary>O jogador está numa área de regeneração sendo curado agora.</summary>
        public static bool PlayerHealing { get; private set; }

        private static PlayerHealth player;
        private static int lastFrame;

        private void Update()
        {
            if (Time.frameCount != lastFrame)
            {
                lastFrame = Time.frameCount;
                PlayerHealing = false; // cada área liga de novo se o jogador estiver nela
            }
            if (pulse != null)
            {
                float k = Mathf.Repeat(Time.time * 0.6f, 1f);
                pulse.localScale = new Vector3(radius * 2f * k, pulse.localScale.y, radius * 2f * k);
            }

            if (player == null) player = FindAnyObjectByType<PlayerHealth>();
            if (player == null || !player.IsAlive || player.IsFull) return;
            Vector3 d = player.transform.position - transform.position;
            if (Mathf.Abs(d.y) > 2.5f || new Vector2(d.x, d.z).sqrMagnitude > radius * radius) return;
            if (Time.time - player.LastDamageTime < delayAfterDamage) return;
            player.Heal(healPerSecond * Time.deltaTime);
            PlayerHealing = true;
        }
    }
}
