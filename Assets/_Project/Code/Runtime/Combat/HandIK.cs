using UnityEngine;

namespace SciFi.Combat
{
    /// <summary>
    /// Puxa as duas mãos até a arma (IK = o braço se ajusta sozinho para a mão chegar num ponto).
    /// Fica no objeto do Animator (o "Modelo"); a camada "Arma" do Animator precisa do "IK Pass" ligado.
    /// </summary>
    [RequireComponent(typeof(Animator))]
    public class HandIK : MonoBehaviour
    {
        [Range(0f, 1f)] [SerializeField] private float rightWeight = 1f;
        [Range(0f, 1f)] [SerializeField] private float leftWeight = 1f;
        [Range(0f, 1f)] [SerializeField] private float rotationWeight = 0f; // girar a mão: ligue aos poucos no Inspector se a pegada ficar estranha
        [Tooltip("Cotovelos um pouco para fora e para baixo (fica mais natural).")]
        [SerializeField] private Vector3 elbowHint = new Vector3(0.35f, -0.35f, -0.1f);

        private Animator animator;
        private Transform rightTarget, leftTarget;

        private void Awake() => animator = GetComponent<Animator>();

        public void SetTargets(Transform right, Transform left)
        {
            rightTarget = right;
            leftTarget = left;
        }

        private void OnAnimatorIK(int layerIndex)
        {
            if (animator == null) return;
            Apply(AvatarIKGoal.RightHand, AvatarIKHint.RightElbow, rightTarget, rightWeight, 1f);
            Apply(AvatarIKGoal.LeftHand, AvatarIKHint.LeftElbow, leftTarget, leftWeight, -1f);
        }

        private void Apply(AvatarIKGoal goal, AvatarIKHint hint, Transform target, float weight, float side)
        {
            if (target == null || weight <= 0f)
            {
                animator.SetIKPositionWeight(goal, 0f);
                animator.SetIKRotationWeight(goal, 0f);
                animator.SetIKHintPositionWeight(hint, 0f);
                return;
            }
            animator.SetIKPositionWeight(goal, weight);
            animator.SetIKPosition(goal, target.position);

            // Palma virada para dentro da arma: frente da mão = frente do cano, girada para o lado.
            Quaternion palm = target.rotation * Quaternion.Euler(0f, 0f, -90f * side);
            animator.SetIKRotationWeight(goal, weight * rotationWeight);
            animator.SetIKRotation(goal, palm);

            Transform root = transform;
            Vector3 elbow = target.position + root.rotation * new Vector3(elbowHint.x * side, elbowHint.y, elbowHint.z);
            animator.SetIKHintPositionWeight(hint, 0.5f * weight);
            animator.SetIKHintPosition(hint, elbow);
        }
    }
}
