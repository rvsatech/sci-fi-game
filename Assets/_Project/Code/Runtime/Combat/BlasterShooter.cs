using System.Collections.Generic;
using SciFi.Player;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SciFi.Combat
{
    /// <summary>Uma arma do teste: modelo, encaixe na mão e jeito de atirar.</summary>
    [System.Serializable]
    public class WeaponSlot
    {
        public string name = "Pistola";
        public Transform model;

        [Header("Encaixe (calculado pelo montador da cena)")]
        public Vector3 barrelLocalDirection = Vector3.forward;
        public Vector3 gripLocalPoint = Vector3.zero;
        public Vector3 muzzleLocalPoint = Vector3.forward * 0.3f;
        [Tooltip("Mão esquerda: quanto à frente do cabo ela segura (pistola ~0, fuzil ~0,25 m).")]
        public float leftHandForward = 0f;

        [Header("Tiro")]
        public float fireRate = 6f;
        [Tooltip("Segurar o botão atira sem parar.")]
        public bool automatic;
        [Tooltip("Espalhamento em graus (parado mirando).")]
        public float spread = 0.6f;
        [Tooltip("Projéteis por tiro (escopeta > 1).")]
        public int pellets = 1;
        public float recoilKick = 0.04f;

        [Header("Efeitos")]
        public GameObject muzzlePrefab;
        public float muzzleScale = 0.12f;
        public GameObject impactPrefab;
        public float impactScale = 0.35f;
    }

    /// <summary>
    /// Armas do teste. A arma fica num ponto à frente do ombro apontando para a mira e as mãos vão até ela (IK).
    /// 1-4 ou rodinha troca de arma · botão esquerdo atira · E explosão onde a mira aponta.
    /// </summary>
    public class BlasterShooter : MonoBehaviour
    {
        [Header("Referências")]
        [SerializeField] private PlayerController player;
        [SerializeField] private ThirdPersonCamera cameraRig;
        [SerializeField] private Animator animator;

        [Header("Armas")]
        [SerializeField] private List<WeaponSlot> weapons = new List<WeaponSlot>();
        [SerializeField] private int current;
        [SerializeField] private float switchTime = 0.25f;

        [Header("Onde a arma fica (metros, a partir do ombro direito; x = lado, y = altura, z = frente)")]
        [SerializeField] private Vector3 aimHold = new Vector3(-0.12f, -0.06f, 0.42f);
        [SerializeField] private Vector3 lowHold = new Vector3(-0.1f, -0.24f, 0.3f);
        [SerializeField] private float lowAngle = 30f;
        [Header("Mãos na arma (metros, a partir do cabo; x = lado, y = cima, z = frente do cano)")]
        [SerializeField] private Vector3 rightWrist = new Vector3(0f, -0.045f, -0.05f);
        [SerializeField] private Vector3 leftWrist = new Vector3(-0.06f, -0.07f, -0.01f);

        [Header("Tiro")]
        [SerializeField] private float range = 150f;
        [SerializeField] private LayerMask hitMask = ~0;
        [Tooltip("Espalhamento extra deslizando (pior, como no protótipo) e sem mirar.")]
        [SerializeField] private float slideSpreadMultiplier = 3f;
        [SerializeField] private float hipSpreadMultiplier = 1.8f;

        [Header("Explosão (tecla E)")]
        [SerializeField] private GameObject explosionPrefab;
        [SerializeField] private float explosionScale = 0.6f;

        private Transform rightShoulder;
        private Transform rightTarget, leftTarget;
        private HandIK handIK;
        private float cooldown;
        private float recoil;
        private float switchTimer;
        private Vector3 smoothedDirection;
        private static readonly int ShootId = Animator.StringToHash("Shoot");

        public WeaponSlot Current => weapons.Count > 0 ? weapons[Mathf.Clamp(current, 0, weapons.Count - 1)] : null;
        public IReadOnlyList<WeaponSlot> Weapons => weapons;
        public int CurrentIndex => current;

        private void Start()
        {
            if (animator != null && animator.isHuman)
                rightShoulder = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);

            rightTarget = new GameObject("Alvo_MaoDireita").transform;
            leftTarget = new GameObject("Alvo_MaoEsquerda").transform;
            rightTarget.SetParent(transform, false);
            leftTarget.SetParent(transform, false);
            handIK = animator != null ? animator.GetComponent<HandIK>() : null;
            if (handIK != null) handIK.SetTargets(rightTarget, leftTarget);
            smoothedDirection = transform.forward;
            Select(current, true);
        }

        private void Update()
        {
            ReadWeaponKeys();
            PlaceWeapon();

            cooldown -= Time.deltaTime;
            switchTimer -= Time.deltaTime;
            Mouse mouse = Mouse.current;
            Keyboard keyboard = Keyboard.current;
            if (mouse == null || Cursor.lockState != CursorLockMode.Locked) return;
            bool busy = player != null && player.IsRolling;
            WeaponSlot weapon = Current;

            if (weapon != null && !busy && switchTimer <= 0f && cooldown <= 0f)
            {
                bool trigger = weapon.automatic ? mouse.leftButton.isPressed : mouse.leftButton.wasPressedThisFrame;
                if (trigger)
                {
                    cooldown = 1f / Mathf.Max(0.5f, weapon.fireRate);
                    Fire(weapon);
                }
            }

            if (keyboard != null && keyboard.eKey.wasPressedThisFrame)
                Spawn(explosionPrefab, AimPoint(AimRay(), out _), Quaternion.identity, 4f, explosionScale);
        }

        // ===================== Troca de arma =====================

        private void ReadWeaponKeys()
        {
            Keyboard keyboard = Keyboard.current;
            Mouse mouse = Mouse.current;
            if (keyboard != null)
            {
                if (keyboard.digit1Key.wasPressedThisFrame) Select(0);
                if (keyboard.digit2Key.wasPressedThisFrame) Select(1);
                if (keyboard.digit3Key.wasPressedThisFrame) Select(2);
                if (keyboard.digit4Key.wasPressedThisFrame) Select(3);
            }
            if (mouse != null && weapons.Count > 1)
            {
                float scroll = mouse.scroll.ReadValue().y;
                if (scroll > 0.1f) Select((current + weapons.Count - 1) % weapons.Count);
                else if (scroll < -0.1f) Select((current + 1) % weapons.Count);
            }
        }

        private void Select(int index, bool force = false)
        {
            if (index < 0 || index >= weapons.Count || (index == current && !force)) return;
            current = index;
            for (int i = 0; i < weapons.Count; i++)
                if (weapons[i].model != null) weapons[i].model.gameObject.SetActive(i == current);
            switchTimer = force ? 0f : switchTime;
        }

        // ===================== Posição da arma e das mãos =====================

        private void PlaceWeapon()
        {
            WeaponSlot weapon = Current;
            if (weapon == null || weapon.model == null || rightShoulder == null) return;

            // Na cambalhota a arma some e as mãos soltam.
            bool rolling = player != null && player.IsRolling;
            weapon.model.gameObject.SetActive(!rolling);
            if (handIK != null) handIK.enabled = !rolling;
            if (rolling) return;

            bool aiming = player != null && player.InCombat && cameraRig != null;
            Vector3 flatForward = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            Vector3 targetDirection = aiming
                ? (AimPoint(AimRay(), out _) - rightShoulder.position).normalized
                : Quaternion.AngleAxis(lowAngle, transform.right) * flatForward;
            smoothedDirection = Vector3.Slerp(smoothedDirection, targetDirection, 1f - Mathf.Exp(-25f * Time.deltaTime));

            Quaternion aim = Quaternion.LookRotation(smoothedDirection, Vector3.up);
            Vector3 hold = aiming ? aimHold : lowHold;
            Quaternion holdFrame = aiming ? aim : Quaternion.LookRotation(flatForward, Vector3.up);
            recoil = Mathf.MoveTowards(recoil, 0f, Time.deltaTime * 0.6f);
            // Troca de arma: ela "sobe" de baixo.
            float drop = Mathf.Clamp01(switchTimer / Mathf.Max(0.01f, switchTime)) * 0.25f;
            Vector3 gripWorld = rightShoulder.position + holdFrame * hold - smoothedDirection * recoil + Vector3.down * drop;

            Quaternion modelToBarrel = Quaternion.LookRotation(weapon.barrelLocalDirection.normalized, Vector3.up);
            Quaternion rotation = aim * Quaternion.Inverse(modelToBarrel);
            Vector3 grip = Vector3.Scale(weapon.gripLocalPoint, weapon.model.lossyScale);
            weapon.model.SetPositionAndRotation(gripWorld - rotation * grip, rotation);

            rightTarget.SetPositionAndRotation(gripWorld + aim * rightWrist, aim);
            Vector3 left = leftWrist + Vector3.forward * weapon.leftHandForward;
            leftTarget.SetPositionAndRotation(gripWorld + aim * left, aim);
        }

        // ===================== Tiro =====================

        private Ray AimRay()
        {
            return cameraRig != null ? cameraRig.AimRay : new Ray(transform.position + Vector3.up * 1.5f, transform.forward);
        }

        private Vector3 AimPoint(Ray ray, out RaycastHit hit)
        {
            // Começa à frente do personagem para não acertar ele mesmo.
            ray.origin += ray.direction * 1.5f;
            if (Physics.Raycast(ray, out hit, range, hitMask, QueryTriggerInteraction.Ignore))
                return hit.point;
            return ray.origin + ray.direction * range;
        }

        private void Fire(WeaponSlot weapon)
        {
            if (player != null) player.NotifyFired();
            if (animator != null) animator.SetTrigger(ShootId);
            recoil = weapon.recoilKick;

            if (weapon.model != null)
            {
                Vector3 muzzle = weapon.model.TransformPoint(weapon.muzzleLocalPoint);
                Quaternion muzzleRotation = weapon.model.rotation * Quaternion.LookRotation(weapon.barrelLocalDirection);
                Spawn(weapon.muzzlePrefab, muzzle, muzzleRotation, 1f, weapon.muzzleScale);
            }

            float spread = weapon.spread;
            if (player != null && player.IsSliding) spread *= slideSpreadMultiplier;
            else if (player != null && !player.IsAiming) spread *= hipSpreadMultiplier;

            Ray baseRay = AimRay();
            for (int i = 0; i < Mathf.Max(1, weapon.pellets); i++)
            {
                Vector2 jitter = Random.insideUnitCircle * spread;
                Quaternion offset = Quaternion.Euler(jitter.y, jitter.x, 0f);
                Ray ray = new Ray(baseRay.origin, Quaternion.LookRotation(baseRay.direction) * offset * Vector3.forward);
                Vector3 point = AimPoint(ray, out RaycastHit hit);
                if (hit.collider != null)
                    Spawn(weapon.impactPrefab, point, Quaternion.LookRotation(hit.normal), 2f, weapon.impactScale);
            }
        }

        private static void Spawn(GameObject prefab, Vector3 position, Quaternion rotation, float lifetime, float scale = 1f)
        {
            if (prefab == null) return;
            GameObject instance = Instantiate(prefab, position, rotation);
            if (!Mathf.Approximately(scale, 1f))
            {
                instance.transform.localScale *= scale;
                foreach (ParticleSystem particles in instance.GetComponentsInChildren<ParticleSystem>())
                {
                    ParticleSystem.MainModule main = particles.main;
                    main.scalingMode = ParticleSystemScalingMode.Hierarchy;
                }
                foreach (Light light in instance.GetComponentsInChildren<Light>()) light.range *= scale;
            }
            Destroy(instance, lifetime);
        }
    }
}
