using Rogue.Gameplay;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Rogue.UI
{
    /// <summary>
    /// Boneco 3D do personagem escolhido no menu, em cima da plataforma de holograma: toca a animação parada,
    /// gira devagar sozinho e gira com o mouse (arrastando com o botão esquerdo na metade direita da tela).
    /// Ao trocar, "teleporta": aparece crescendo com um clarão de luz.
    /// </summary>
    public sealed class CharacterPreview : MonoBehaviour
    {
        [SerializeField] private MenuCatalog catalog;
        [SerializeField] private Transform anchor;
        [SerializeField] private Light flashLight;
        [SerializeField] private float autoTurnSpeed = 14f;
        [SerializeField] private float standHeight = 1.8f;

        private GameObject current;
        private Animator currentAnimator;
        private Transform menuSaber;
        private Transform rightHand;
        private Transform leftHand;
        private float shownHeight = 1.8f;
        private bool saberCalibrated;
        private Vector3 saberLocalBlade = Vector3.forward;
        private float targetScale = 1f;
        private float appear = 1f;
        private float yaw;
        private float flashBase = 2f;

        /// <summary>Ponto acima da cabeça (para o nick na tela).</summary>
        public Vector3 HeadPoint => anchor != null ? anchor.position + Vector3.up * 2.15f : Vector3.zero;

        public bool Visible
        {
            get => anchor != null && anchor.gameObject.activeSelf;
            set { if (anchor != null) anchor.gameObject.SetActive(value); }
        }

        private void Awake()
        {
            if (flashLight != null) flashBase = flashLight.intensity;
        }

        public void Show(MenuCatalog.CharacterEntry entry, int skin)
        {
            if (current != null) Destroy(current);
            current = null;
            currentAnimator = null;
            rightHand = leftHand = null;
            if (entry == null || entry.prefab == null || anchor == null) return;

            current = Instantiate(entry.prefab, anchor);
            current.name = entry.prefab.name; // mesmo nome da raiz usada no esqueleto humano
            current.transform.localPosition = Vector3.zero;
            current.transform.localRotation = Quaternion.identity;
            current.transform.localScale = Vector3.one;
            foreach (Collider c in current.GetComponentsInChildren<Collider>()) Destroy(c);

            // Tamanho: agente humano pela altura do corpo; não-humano medindo o modelo.
            float scale = 1f;
            if (entry.rosterIndex >= 0)
            {
                scale = standHeight / Mathf.Max(0.1f, entry.bodyHeight);
            }
            else
            {
                Bounds b = MeasureBounds(current);
                scale = b.size.y > 0.01f ? Mathf.Max(0.3f, entry.bodyHeight) / b.size.y : 1f;
            }
            targetScale = scale;
            shownHeight = entry.rosterIndex >= 0 ? standHeight : Mathf.Max(0.3f, entry.bodyHeight);
            current.transform.localScale = Vector3.one * scale * 0.85f;
            appear = 0f;

            // Pintura: skin do agente ou anime dos robôs/aliens.
            if (entry.rosterIndex >= 0 && catalog != null && catalog.roster != null)
            {
                CharacterDefinition def = catalog.roster.Get(entry.rosterIndex);
                if (def != null && def.SkinCount > 0) PlayerCharacter.ApplySkinTo(current.transform, def.GetSkin(Mathf.Clamp(skin, 0, def.SkinCount - 1)));
            }
            else if (catalog != null)
            {
                RobotBodies.PaintToon(current, catalog.toonTemplate, entry.bodyTint, entry.glowColor);
            }

            // Animação parada (humanoide).
            Animation legacy = current.GetComponentInChildren<Animation>();
            if (legacy != null) legacy.enabled = false;
            if (entry.avatar != null && catalog != null && catalog.idleController != null)
            {
                Animator animator = current.GetComponent<Animator>();
                if (animator == null) animator = current.AddComponent<Animator>();
                animator.avatar = entry.avatar;
                animator.runtimeAnimatorController = catalog.idleController;
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                animator.updateMode = AnimatorUpdateMode.UnscaledTime;
                currentAnimator = animator;
                if (animator.isHuman)
                {
                    rightHand = animator.GetBoneTransform(HumanBodyBones.RightHand);
                    leftHand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
                }
            }

            if (menuSaber == null && catalog != null && catalog.saberPrefab != null)
            {
                menuSaber = Instantiate(catalog.saberPrefab, anchor).transform;
                menuSaber.name = "Sabre_Menu";
            }
            if (menuSaber != null) menuSaber.gameObject.SetActive(false);
            saberCalibrated = false;
        }

        /// <summary>
        /// Sabre na mão só na animação com a tag "Sabre" (fora das transições). Na primeira vez em que as duas
        /// mãos estão juntas no cabo, mede a direção da lâmina em relação à mão direita; depois o sabre fica preso
        /// nela (segue a mão 100%). Até medir, fica escondido.
        /// </summary>
        private void LateUpdate()
        {
            if (menuSaber == null) return;
            bool show = currentAnimator != null && rightHand != null && leftHand != null && appear > 0.6f &&
                        !currentAnimator.IsInTransition(0) && currentAnimator.GetCurrentAnimatorStateInfo(0).IsTag("Sabre");

            if (show && !saberCalibrated)
            {
                Vector3 handle = rightHand.position - leftHand.position;
                float scale = shownHeight / 1.8f;
                float distance = handle.magnitude / Mathf.Max(0.1f, scale);
                if (distance > 0.05f && distance < 0.4f && currentAnimator.GetCurrentAnimatorStateInfo(0).normalizedTime > 0.1f)
                {
                    Vector3 blade = handle.normalized;
                    if (Vector3.Dot(blade, Vector3.up + current.transform.forward) < 0f) blade = -blade; // ponta para cima/frente
                    saberLocalBlade = Quaternion.Inverse(rightHand.rotation) * blade;
                    saberCalibrated = true;
                }
            }
            show &= saberCalibrated;
            if (menuSaber.gameObject.activeSelf != show) menuSaber.gameObject.SetActive(show);
            if (!show) return;

            Vector3 bladeWorld = rightHand.rotation * saberLocalBlade;
            Vector3 side = Vector3.Cross(bladeWorld, current.transform.forward);
            Vector3 edgeUp = side.sqrMagnitude > 0.0001f ? Vector3.Cross(side.normalized, bladeWorld) : current.transform.forward;
            menuSaber.SetPositionAndRotation(rightHand.position, Quaternion.LookRotation(bladeWorld, edgeUp));
            menuSaber.localScale = Vector3.one * (shownHeight / 1.8f) / Mathf.Max(0.01f, anchor.lossyScale.y);
        }

        private static Bounds MeasureBounds(GameObject go)
        {
            var renderers = go.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return new Bounds(go.transform.position, Vector3.one);
            Bounds b = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
            return b;
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;

            // Gira com o mouse (arrastando na metade direita) ou devagar sozinho.
            Mouse mouse = Mouse.current;
            bool dragging = mouse != null && mouse.leftButton.isPressed &&
                            mouse.position.ReadValue().x > Screen.width * 0.4f && mouse.position.ReadValue().x < Screen.width * 0.78f;
            if (dragging) yaw -= mouse.delta.ReadValue().x * 0.35f;
            else yaw += autoTurnSpeed * dt;

            if (current != null)
            {
                current.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
                appear = Mathf.MoveTowards(appear, 1f, dt * 3.5f);
                float s = Mathf.Lerp(0.85f, 1f, 1f - (1f - appear) * (1f - appear));
                current.transform.localScale = Vector3.one * targetScale * s;
            }

            if (flashLight != null)
                flashLight.intensity = flashBase * (1f + 3f * (1f - appear));
        }
    }
}
