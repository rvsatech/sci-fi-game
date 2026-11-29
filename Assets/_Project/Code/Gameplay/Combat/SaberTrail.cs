using UnityEngine;

namespace Rogue.Gameplay
{
    /// <summary>
    /// Rastro do sabre de luz: só aparece quando a lâmina corta (se move rápido EM RELAÇÃO AO CORPO).
    /// Andando, correndo ou pulando com o sabre parado na mão/nas costas, não deixa rastro.
    /// </summary>
    [RequireComponent(typeof(TrailRenderer))]
    public sealed class SaberTrail : MonoBehaviour
    {
        [Tooltip("Velocidade da ponta (m/s, em relação ao corpo) a partir da qual o rastro aparece.")]
        [SerializeField] private float minSpeed = 4f;

        private TrailRenderer trail;
        private Transform body;
        private Vector3 lastLocal;
        private bool hasLast;

        private void Awake()
        {
            trail = GetComponent<TrailRenderer>();
            body = transform.root; // o visual do jogador (o sabre fica dentro dele)
            trail.emitting = false;
        }

        private void OnEnable()
        {
            hasLast = false;
            if (trail != null)
            {
                trail.emitting = false;
                trail.Clear();
            }
        }

        private void LateUpdate()
        {
            Vector3 local = body != null ? body.InverseTransformPoint(transform.position) : transform.position;
            float dt = Time.deltaTime;
            bool cutting = false;
            if (hasLast && dt > 0f) cutting = (local - lastLocal).magnitude / dt >= minSpeed;
            lastLocal = local;
            hasLast = true;
            trail.emitting = cutting;
        }
    }
}
