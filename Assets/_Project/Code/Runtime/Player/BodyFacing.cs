using UnityEngine;

namespace SciFi.Player
{
    /// <summary>
    /// Mantém o corpo do modelo olhando para a frente do objeto pai (o Jogador).
    /// Mede para onde o quadril aponta depois da animação e gira o modelo para compensar,
    /// assim nenhuma animação deixa o personagem andando de lado ou de costas.
    /// Fica no mesmo objeto do Animator (o "Modelo").
    /// </summary>
    [RequireComponent(typeof(Animator))]
    public class BodyFacing : MonoBehaviour
    {
        [Tooltip("Rapidez da correção. Baixo = suave (o quadril balança um pouco ao correr).")]
        [SerializeField] private float sharpness = 6f;
        [Tooltip("Mostra no Console quanto a animação estava girada (para diagnóstico).")]
        [SerializeField] private bool logOffset = true;

        private Transform leftLeg, rightLeg, leftFoot, rightFoot, leftToes, rightToes;
        private float yawFix;
        private float logTimer;

        private void Awake()
        {
            Animator animator = GetComponent<Animator>();
            if (animator != null && animator.isHuman)
            {
                leftLeg = animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
                rightLeg = animator.GetBoneTransform(HumanBodyBones.RightUpperLeg);
                leftFoot = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
                rightFoot = animator.GetBoneTransform(HumanBodyBones.RightFoot);
                leftToes = animator.GetBoneTransform(HumanBodyBones.LeftToes);
                rightToes = animator.GetBoneTransform(HumanBodyBones.RightToes);
            }
        }

        private void LateUpdate()
        {
            if (!TryBodyForward(out Vector3 bodyForward)) return;
            Transform root = transform.parent != null ? transform.parent : transform;
            Vector3 rootForward = Vector3.ProjectOnPlane(root.forward, Vector3.up);
            float offset = Vector3.SignedAngle(rootForward, bodyForward, Vector3.up);

            float target = yawFix - offset;
            yawFix = Mathf.LerpAngle(yawFix, target, 1f - Mathf.Exp(-sharpness * Time.deltaTime));
            transform.localRotation = Quaternion.Euler(0f, yawFix, 0f);

            if (logOffset && (logTimer -= Time.deltaTime) <= 0f)
            {
                logTimer = 3f;
                Debug.Log($"[SciFi] {root.name}: correção do corpo = {Mathf.DeltaAngle(0f, yawFix):0}°");
            }
        }

        /// <summary>
        /// Frente do corpo = para onde os pés apontam (calcanhar → ponta do pé). Não depende de qual
        /// perna o Unity chamou de esquerda/direita. Sem ossos dos dedos, usa a linha do quadril.
        /// </summary>
        private bool TryBodyForward(out Vector3 forward)
        {
            forward = Vector3.zero;
            if (leftFoot != null && rightFoot != null && leftToes != null && rightToes != null)
                forward = (leftToes.position - leftFoot.position) + (rightToes.position - rightFoot.position);
            else if (leftLeg != null && rightLeg != null)
                forward = Vector3.Cross((rightLeg.position - leftLeg.position).normalized, Vector3.up);
            forward.y = 0f;
            if (forward.sqrMagnitude < 1e-6f) return false;
            forward.Normalize();
            return true;
        }
    }
}
