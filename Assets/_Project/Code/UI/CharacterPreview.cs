using System.Collections.Generic;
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

        // Agentes humanos: animações convertidas (Legacy) tocadas direto nos ossos, em sequência.
        private Animation legacyAnimation;
        private readonly List<(string clip, float loops, bool saber)> sequence = new List<(string, float, bool)>();
        private int step;
        private float stepTime;
        private Transform hipsBone;
        private float hipsScale = 1f;
        private Vector3 scaledHips;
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

        /// <summary>Esconde a plataforma de holograma (o boneco continua). Usado com a imagem fixa de fundo.</summary>
        public void HideStage()
        {
            if (anchor == null || anchor.parent == null) return;
            foreach (Renderer r in anchor.parent.GetComponentsInChildren<Renderer>(true))
                if (!r.transform.IsChildOf(anchor)) r.enabled = false;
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
            legacyAnimation = null;
            sequence.Clear();
            hipsBone = null;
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

            // Animação parada. Agentes humanos: os clipes já convertidos para o esqueleto deles (como no jogo).
            Animation legacy = current.GetComponentInChildren<Animation>();
            if (legacy != null) legacy.enabled = false;
            if (entry.rosterIndex >= 0 && StartLegacyIdle(entry))
            {
                // pronto: animado pelos ossos
            }
            else if (entry.avatar != null && catalog != null && catalog.idleController != null)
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

        /// <summary>Toca as animações do menu (Legacy) no agente humano. false = sem clipes (usa o modo antigo).</summary>
        private bool StartLegacyIdle(MenuCatalog.CharacterEntry entry)
        {
            if (catalog == null || catalog.humanMenuClips == null || catalog.humanMenuClips.Length == 0) return false;
            CharacterDefinition def = catalog.roster != null ? catalog.roster.Get(entry.rosterIndex) : null;

            // Onde fica o componente Animation (o mesmo caminho que o jogo usa).
            Transform host = current.transform;
            if (def != null && !string.IsNullOrEmpty(def.animationHostPath))
            {
                Transform found = current.transform.Find(def.animationHostPath);
                if (found != null) host = found;
            }
            legacyAnimation = host.GetComponent<Animation>();
            if (legacyAnimation == null) legacyAnimation = host.gameObject.AddComponent<Animation>();
            legacyAnimation.playAutomatically = false;
            legacyAnimation.cullingType = AnimationCullingType.AlwaysAnimate;

            AnimationClip saber = null, warrior = null, victory = null;
            foreach (AnimationClip clip in catalog.humanMenuClips)
            {
                if (clip == null) continue;
                if (legacyAnimation.GetClip(clip.name) == null) legacyAnimation.AddClip(clip, clip.name);
                legacyAnimation[clip.name].wrapMode = WrapMode.Loop;
                if (clip.name.Contains("Sabre")) saber = clip;
                else if (clip.name.Contains("Guerreiro")) warrior = clip;
                else if (clip.name.Contains("Vitoria")) victory = clip;
            }
            // Mesma sequência do menu antigo: sabre → guerreiro → sabre → vitória.
            if (saber != null) sequence.Add((saber.name, 2f, true));
            if (warrior != null) sequence.Add((warrior.name, 1.5f, false));
            if (saber != null && (warrior != null || victory != null)) sequence.Add((saber.name, 2f, true));
            if (victory != null) sequence.Add((victory.name, 1f, false));
            if (sequence.Count == 0) { legacyAnimation = null; return false; }

            legacyAnimation.enabled = true;
            step = 0;
            stepTime = 0f;
            legacyAnimation.Play(sequence[0].clip);

            // Quadril na proporção do corpo (perna mais comprida = quadril mais alto), como no jogo.
            hipsScale = def != null && def.hipsScale > 0.01f ? def.hipsScale : 1f;
            hipsBone = FindBone(current.transform, "DEF-hips");
            scaledHips = new Vector3(float.NaN, 0f, 0f);
            Transform r = FindBone(current.transform, "DEF-hand.R"), l = FindBone(current.transform, "DEF-hand.L");
            rightHand = r; leftHand = l;
            return true;
        }

        private static Transform FindBone(Transform root, string name)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
            return null;
        }

        /// <summary>A animação de agora é a do sabre na mão (e não está trocando de uma para outra)?</summary>
        private bool SaberPose()
        {
            if (legacyAnimation != null)
                return sequence.Count > 0 && sequence[step].saber && stepTime > 0.5f;
            return currentAnimator != null && !currentAnimator.IsInTransition(0) &&
                   currentAnimator.GetCurrentAnimatorStateInfo(0).IsTag("Sabre");
        }

        /// <summary>
        /// Sabre na mão só na animação com a tag "Sabre" (fora das transições). Na primeira vez em que as duas
        /// mãos estão juntas no cabo, mede a direção da lâmina em relação à mão direita; depois o sabre fica preso
        /// nela (segue a mão 100%). Até medir, fica escondido.
        /// </summary>
        private void LateUpdate()
        {
            // Quadril do agente na proporção do corpo (só quando a animação mexeu nele).
            if (hipsBone != null && Mathf.Abs(hipsScale - 1f) > 0.0001f && hipsBone.localPosition != scaledHips)
            {
                scaledHips = hipsBone.localPosition * hipsScale;
                hipsBone.localPosition = scaledHips;
            }

            if (menuSaber == null) return;
            bool show = rightHand != null && leftHand != null && appear > 0.6f && SaberPose();

            if (show && !saberCalibrated)
            {
                Vector3 handle = rightHand.position - leftHand.position;
                float scale = shownHeight / 1.8f;
                float distance = handle.magnitude / Mathf.Max(0.1f, scale);
                if (distance > 0.05f && distance < 0.4f)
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

            // Sequência das animações do agente humano (troca suave de uma para a outra).
            if (legacyAnimation != null && sequence.Count > 0)
            {
                stepTime += Time.deltaTime;
                var now = sequence[step];
                AnimationState state = legacyAnimation[now.clip];
                if (state != null && stepTime >= state.length * now.loops)
                {
                    step = (step + 1) % sequence.Count;
                    stepTime = 0f;
                    legacyAnimation.CrossFade(sequence[step].clip, 0.45f);
                }
            }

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
