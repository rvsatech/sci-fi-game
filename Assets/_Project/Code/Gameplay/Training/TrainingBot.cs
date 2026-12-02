using System;
using System.Collections.Generic;
using UnityEngine;

namespace Rogue.Gameplay
{
    /// <summary>
    /// Boneco de treino PARADO, para testar mira, dano e recoil:
    /// - Vida 150 (a mesma que os jogadores vão ter). Cabeça, peito, barriga, braços e pernas são colisores
    ///   com HitZone (o multiplicador de dano vem da arma).
    /// - Ao levar tiro: pisca e faz a reação (Hit_Head na cabeça, Hit_Chest no resto).
    /// - Ficando regenDelay sem levar dano, a vida volta cheia (bom para medir o tempo para matar).
    /// - Ao morrer: animação Death01, para de levar tiro e levanta de novo depois de respawnDelay.
    /// - Guarda o tempo para matar (TTK: do 1º dano até a morte) e avisa no evento Killed.
    /// </summary>
    public sealed class TrainingBot : MonoBehaviour, IDamageable
    {
        /// <summary>O que o bot faz contra o jogador: nada (alvo), atira ou bate com o sabre. Parado no lugar.</summary>
        public enum BotAttack { None = 0, Shooter = 1, Saber = 2 }

        /// <summary>F5 no campo de treino liga/desliga o ataque de todos os bots.</summary>
        public static bool AttacksEnabled = true;

        /// <summary>Desligado (modo Knockout): bot derrubado fica caído até o próximo round.</summary>
        public static bool AutoRespawn = true;

        /// <summary>Ligado pelo modo de jogo entre rounds (contagem / fim de round): ninguém ataca.</summary>
        public static bool Paused;
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        /// <summary>Todos os bots ativos (para o HUD desenhar as barras de vida sem procurar na cena).</summary>
        public static readonly List<TrainingBot> All = new List<TrainingBot>();

        /// <summary>Um bot morreu (bot, tempo para matar em segundos).</summary>
        public static event Action<TrainingBot, float> Killed;

        [Tooltip("Vida do bot (a mesma que os jogadores vão ter).")]
        [SerializeField] private float botHealth = 150f;

        [Tooltip("Segundos sem levar dano para a vida voltar cheia.")]
        [SerializeField] private float regenDelay = 3f;

        [Tooltip("Segundos caído antes de levantar de novo.")]
        [SerializeField] private float respawnDelay = 2.5f;

        [Tooltip("Altura do topo da cabeça (a barra de vida fica um pouco acima).")]
        [SerializeField] private float height = 1.8f;

        [Header("Modelo e animações")]
        [SerializeField] private Animation animationComponent;
        [SerializeField] private string poseClip = "Idle_Loop";
        [SerializeField] private string hitBodyClip = "Hit_Chest";
        [SerializeField] private string hitHeadClip = "Hit_Head";
        [SerializeField] private string deathClip = "Death01";

        [Tooltip("Agachado: não faz a reação de tiro (as reações são em pé).")]
        [SerializeField] private bool crouched;

        [Tooltip("Colisores de cabeça/corpo/pernas (desligam enquanto está caído).")]
        [SerializeField] private Collider[] hitColliders;

        [Header("Ataque (bot que revida, parado no lugar)")]
        [SerializeField] private BotAttack attack = BotAttack.None;
        [Tooltip("Só ataca o jogador até essa distância (m). Sabre: alcance do golpe.")]
        [SerializeField] private float attackRange = 25f;
        [Tooltip("Graus por segundo virando para o jogador.")]
        [SerializeField] private float turnSpeed = 280f;
        [Tooltip("Segundos entre ataques (varia um pouco).")]
        [SerializeField] private float attackInterval = 0.9f;
        [SerializeField] private float attackDamage = 10f;
        [Tooltip("Imprecisão do tiro (graus).")]
        [SerializeField] private float shotSpread = 1.2f;
        [Tooltip("Sabre: momento do corte, em fração da animação de ataque (0-1).")]
        [SerializeField] private float saberHitFraction = 0.42f;
        [SerializeField] private string attackClip = "";
        [Tooltip("Ponta do cano (tiro sai daqui).")]
        [SerializeField] private Transform muzzle;
        [Tooltip("Arma do bot (não pisca junto com o corpo).")]
        [SerializeField] private Transform weaponRoot;
        [SerializeField] private Material tracerMaterial;
        [SerializeField] private Color tracerColor = new Color(4f, 0.5f, 0.35f);
        [SerializeField] private AudioClip[] attackSounds;
        [Tooltip("Sabre: som do corte acertando o jogador.")]
        [SerializeField] private AudioClip[] hitSounds;
        [Tooltip("Sabre: som do choque quando o jogador defende.")]
        [SerializeField] private AudioClip[] clashSounds;

        public BotAttack Attack => attack;

        private static PlayerHealth player;
        private static PlayerWeapons playerWeapons;
        private static float nextPlayerSearch;
        private float nextAttackTime;
        private float pendingSaberHit = -1f;
        private LineRenderer tracer;
        private float tracerUntil;
        private AudioSource audioSource;
        private int shotMask = ~0;

        private Renderer[] renderers;
        private MaterialPropertyBlock propertyBlock;
        private Color baseColor = new Color(0.85f, 0.3f, 0.25f);
        private float flashTimer;
        private Color flashColor = Color.white;
        private float lastDamageTime = -999f;
        private float firstDamageTime = -1f;
        private float deathTime;
        private float lastReactionTime = -999f;

        // Arremesso (mina de impulso): voa e cai onde parar; caiu para fora do mapa = volta para casa.
        private Vector3 homePosition;
        private Vector3 launchVelocity;
        private bool flying;
        private const float LaunchGravity = 25f;

        public float Health { get; private set; }
        public float MaxHealth => botHealth;
        public float Height => height;
        public bool IsAlive => Health > 0f;
        public HitSurface Surface => HitSurface.Target;

        /// <summary>Último tempo para matar (s), ou -1.</summary>
        public float LastTimeToKill { get; private set; } = -1f;

        private void Awake()
        {
            homePosition = transform.position;
            Health = botHealth;
            var bodyRenderers = new List<Renderer>();
            foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
                if (weaponRoot == null || !r.transform.IsChildOf(weaponRoot)) bodyRenderers.Add(r);
            renderers = bodyRenderers.ToArray();
            propertyBlock = new MaterialPropertyBlock();
            if (renderers.Length > 0 && renderers[0].sharedMaterial != null)
                baseColor = renderers[0].sharedMaterial.color;

            if (attack != BotAttack.None)
            {
                audioSource = gameObject.AddComponent<AudioSource>();
                audioSource.playOnAwake = false;
                audioSource.spatialBlend = 1f;
                audioSource.minDistance = 3f;
                audioSource.maxDistance = 60f;
                audioSource.rolloffMode = AudioRolloffMode.Linear;
                // O tiro do bot passa pelos colisores dos outros bots (mesma camada) e pelo dele mesmo.
                if (hitColliders != null && hitColliders.Length > 0 && hitColliders[0] != null)
                    shotMask = ~((1 << hitColliders[0].gameObject.layer) | (1 << 2)); // nem parede invisível
            }
            if (attack == BotAttack.Shooter) tracer = CreateTracer();
        }

        private void OnEnable() => All.Add(this);
        private void OnDisable() => All.Remove(this);

        private void Start()
        {
            PlayPose(0f);
        }

        public void TakeDamage(float amount, HitZoneKind zone)
        {
            if (!IsAlive || amount <= 0f) return;

            if (firstDamageTime < 0f) firstDamageTime = Time.time;
            lastDamageTime = Time.time;
            Health = Mathf.Max(0f, Health - amount);

            flashTimer = 0.07f;
            flashColor = zone == HitZoneKind.Head ? new Color(1f, 0.85f, 0.2f) : Color.white;

            if (Health <= 0f)
            {
                Die();
                return;
            }

            // Reação (não reinicia a cada tiro da rajada, senão treme).
            if (!crouched && Time.time - lastReactionTime > 0.25f)
            {
                lastReactionTime = Time.time;
                PlayOneShot(zone == HitZoneKind.Head ? hitHeadClip : hitBodyClip);
            }
        }

        /// <summary>Vida cheia e em pé na hora (F3 no campo de treino).</summary>
        public void ResetBot()
        {
            Health = botHealth;
            firstDamageTime = -1f;
            LastTimeToKill = -1f;
            transform.localScale = Vector3.one; // desfaz o "achatado" de quem morreu sem animação
            flying = false;
            transform.position = homePosition;   // round novo / F3: volta para o lugar dele
            SetColliders(true);
            PlayPose(0.05f);
        }

        /// <summary>Levanta e enche a vida de todos os bots.</summary>
        public static void ResetAll()
        {
            for (int i = 0; i < All.Count; i++) All[i].ResetBot();
        }

        private void Die()
        {
            LastTimeToKill = firstDamageTime >= 0f ? Time.time - firstDamageTime : 0f;
            firstDamageTime = -1f;
            deathTime = Time.time;
            pendingSaberHit = -1f;
            SetColliders(false);

            if (!PlayOneShot(deathClip, clamp: true))
                transform.localScale = new Vector3(1f, 0.2f, 1f); // sem animação de morte: "achata"

            Killed?.Invoke(this, LastTimeToKill);
        }

        /// <summary>Joga o bot para o ar (mina de impulso). Sem dano.</summary>
        public void Launch(Vector3 velocity)
        {
            launchVelocity = velocity;
            flying = true;
        }

        private void UpdateFlight(float dt)
        {
            launchVelocity.y -= LaunchGravity * dt;
            Vector3 from = transform.position + Vector3.up * 0.3f;
            Vector3 step = launchVelocity * dt;
            int mask = ~((hitColliders != null && hitColliders.Length > 0 && hitColliders[0] != null
                ? 1 << hitColliders[0].gameObject.layer : 0) | (1 << 2));
            if (Physics.Raycast(from, step.normalized, out RaycastHit hit, step.magnitude + 0.05f, mask, QueryTriggerInteraction.Ignore))
            {
                if (hit.normal.y > 0.55f && launchVelocity.y <= 0f)
                {
                    transform.position = hit.point; // pousou
                    flying = false;
                    return;
                }
                // Bateu de lado/na cabeça: perde a velocidade nessa direção e continua caindo.
                launchVelocity = Vector3.ProjectOnPlane(launchVelocity, hit.normal);
                if (launchVelocity.y > 0f && hit.normal.y < -0.5f) launchVelocity.y = 0f;
                step = launchVelocity * dt;
            }
            transform.position += step;
            if (transform.position.y < homePosition.y - 20f) // caiu da nave
            {
                transform.position = homePosition;
                flying = false;
            }
        }

        private void Update()
        {
            if (flying) UpdateFlight(Time.deltaTime);
            if (!IsAlive)
            {
                if (AutoRespawn && Time.time - deathTime >= respawnDelay)
                {
                    transform.localScale = Vector3.one;
                    ResetBot();
                }
            }
            else if (Health < botHealth && Time.time - lastDamageTime >= regenDelay)
            {
                Health = botHealth; // ficou um tempo sem levar dano: vida cheia
                firstDamageTime = -1f;
            }

            UpdateFlash();
            UpdateAttack();
            if (tracer != null && tracer.enabled && Time.time >= tracerUntil) tracer.enabled = false;
        }

        // ===================== Ataque =====================

        private static bool FindPlayer()
        {
            if (player != null) return true;
            if (Time.time < nextPlayerSearch) return false;
            nextPlayerSearch = Time.time + 1f;
            player = FindAnyObjectByType<PlayerHealth>();
            playerWeapons = player != null ? player.GetComponentInParent<PlayerWeapons>() : null;
            if (player != null && playerWeapons == null) playerWeapons = player.GetComponentInChildren<PlayerWeapons>();
            return player != null;
        }

        private void UpdateAttack()
        {
            if (attack == BotAttack.None || !IsAlive || crouched) return;
            if (!AttacksEnabled || Paused) { pendingSaberHit = -1f; return; }
            if (!FindPlayer()) return;

            if (pendingSaberHit > 0f && Time.time >= pendingSaberHit)
            {
                pendingSaberHit = -1f;
                ResolveSaberHit();
            }

            Vector3 flat = player.transform.position - transform.position;
            flat.y = 0f;
            float distance = flat.magnitude;
            if (distance > attackRange + 1.5f || distance < 0.01f) return;

            // Vira para o jogador (o corpo todo gira; os colisores giram junto).
            Quaternion want = Quaternion.LookRotation(flat / distance, Vector3.up);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, want, turnSpeed * Time.deltaTime);

            if (distance > attackRange || Time.time < nextAttackTime || pendingSaberHit > 0f) return;
            if (Vector3.Angle(transform.forward, flat) > 15f) return;
            if (Time.time - lastReactionTime < 0.35f) return; // levando tiro: atrasa um pouco

            if (attack == BotAttack.Shooter)
            {
                if (!Shoot()) return;
            }
            else
            {
                StartSwing();
            }
            nextAttackTime = Time.time + attackInterval * UnityEngine.Random.Range(0.85f, 1.25f);
        }

        private Vector3 PlayerChest => player.transform.position + Vector3.up * 1.15f;

        /// <summary>Atira no peito do jogador (com imprecisão). Retorna false sem linha de visão.</summary>
        private bool Shoot()
        {
            Vector3 from = muzzle != null ? muzzle.position : transform.position + Vector3.up * 1.4f + transform.forward * 0.5f;
            Vector3 aim = PlayerChest - from;
            float maxDistance = aim.magnitude + 20f;

            // Linha de visão: sem acertar o jogador direto, não atira (parede/cobertura na frente).
            if (!Physics.Raycast(from, aim.normalized, out RaycastHit sight, maxDistance, shotMask, QueryTriggerInteraction.Ignore) ||
                sight.collider.GetComponentInParent<PlayerHealth>() == null)
                return false;

            Vector2 offset = UnityEngine.Random.insideUnitCircle * Mathf.Tan(shotSpread * Mathf.Deg2Rad);
            Vector3 direction = (Quaternion.LookRotation(aim.normalized) * new Vector3(offset.x, offset.y, 1f)).normalized;
            Vector3 end = from + direction * maxDistance;

            if (Physics.Raycast(from, direction, out RaycastHit hit, maxDistance, shotMask, QueryTriggerInteraction.Ignore))
            {
                end = hit.point;
                PlayerHealth health = hit.collider.GetComponentInParent<PlayerHealth>();
                if (health != null && health.IsAlive)
                {
                    // Defendendo com o sabre de frente: o tiro bate na lâmina e volta para onde ele mira.
                    Vector3 clash = hit.point;
                    bool blocked = playerWeapons != null &&
                                   playerWeapons.TryBlockAttack(transform.position, hit.point, true, attackDamage, out clash);
                    if (blocked) end = clash;
                    else
                    {
                        health.MarkDamageSource(from);
                        health.TakeDamage(attackDamage, HitZone.KindOf(hit.collider));
                    }
                }
            }

            ShowTracer(from, end);
            PlaySound(attackSounds);
            PlayOneShot(attackClip);
            return true;
        }

        private void StartSwing()
        {
            PlayOneShot(attackClip);
            PlaySound(attackSounds);
            AnimationState state = animationComponent != null && !string.IsNullOrEmpty(attackClip) ? animationComponent[attackClip] : null;
            float length = state != null ? state.length : 0.8f;
            pendingSaberHit = Time.time + Mathf.Max(0.1f, length * saberHitFraction);
        }

        /// <summary>Momento do corte: acerta se o jogador ainda está perto e na frente — ou bate no sabre dele.</summary>
        private void ResolveSaberHit()
        {
            if (player == null || !player.IsAlive) return;
            Vector3 flat = player.transform.position - transform.position;
            flat.y = 0f;
            if (flat.magnitude > attackRange + 0.5f || Vector3.Angle(transform.forward, flat) > 70f) return;

            Vector3 point = Vector3.Lerp(transform.position + Vector3.up * 1.2f, PlayerChest, 0.6f);
            if (playerWeapons != null && playerWeapons.TryBlockAttack(transform.position, point, false, attackDamage, out _))
            {
                // Defendeu: choque de sabres e o bot leva um tranco (atrasa o próximo golpe).
                PlaySound(clashSounds);
                PlayOneShot(hitBodyClip);
                lastReactionTime = Time.time;
                nextAttackTime = Time.time + attackInterval * 1.4f;
                return;
            }

            player.MarkDamageSource(transform.position + Vector3.up * 1.2f);
            player.TakeDamage(attackDamage, HitZoneKind.Chest);
            PlaySound(hitSounds);
        }

        private void PlaySound(AudioClip[] clips)
        {
            if (audioSource == null || clips == null || clips.Length == 0) return;
            AudioClip clip = clips[UnityEngine.Random.Range(0, clips.Length)];
            if (clip == null) return;
            audioSource.pitch = UnityEngine.Random.Range(0.94f, 1.06f);
            audioSource.PlayOneShot(clip, 0.9f);
        }

        private LineRenderer CreateTracer()
        {
            var go = new GameObject("Rastro_Tiro_Bot");
            go.transform.SetParent(transform, false);
            var line = go.AddComponent<LineRenderer>();
            line.positionCount = 2;
            line.useWorldSpace = true;
            line.startWidth = 0.06f;
            line.endWidth = 0.03f;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            if (tracerMaterial != null) line.sharedMaterial = tracerMaterial;
            line.startColor = tracerColor;
            line.endColor = tracerColor;
            line.enabled = false;
            return line;
        }

        private void ShowTracer(Vector3 from, Vector3 to)
        {
            if (tracer == null) return;
            tracer.SetPosition(0, from);
            tracer.SetPosition(1, to);
            tracer.enabled = true;
            tracerUntil = Time.time + 0.07f;
        }

        private void UpdateFlash()
        {
            if (renderers == null) return;
            if (flashTimer <= 0f && flashTimer > -1f)
            {
                flashTimer = -1f; // volta a cor normal uma vez só
                ApplyColor(baseColor);
                return;
            }
            if (flashTimer > 0f)
            {
                flashTimer -= Time.deltaTime;
                ApplyColor(flashColor);
            }
        }

        private void ApplyColor(Color color)
        {
            foreach (Renderer r in renderers)
            {
                if (r == null) continue;
                r.GetPropertyBlock(propertyBlock);
                propertyBlock.SetColor(ColorId, color);
                propertyBlock.SetColor(BaseColorId, color);
                r.SetPropertyBlock(propertyBlock);
            }
        }

        private void SetColliders(bool on)
        {
            if (hitColliders == null) return;
            foreach (Collider c in hitColliders)
                if (c != null) c.enabled = on;
        }

        private void PlayPose(float fade)
        {
            if (animationComponent == null) return;
            AnimationState pose = animationComponent[poseClip];
            if (pose == null) return;
            pose.wrapMode = WrapMode.Loop;
            if (fade > 0f) animationComponent.CrossFade(poseClip, fade);
            else animationComponent.Play(poseClip);
        }

        /// <summary>Toca uma animação uma vez e volta para a pose. Retorna false se ela não existe.</summary>
        private bool PlayOneShot(string clip, bool clamp = false)
        {
            if (animationComponent == null || string.IsNullOrEmpty(clip)) return false;
            AnimationState state = animationComponent[clip];
            if (state == null) return false;

            state.wrapMode = clamp ? WrapMode.ClampForever : WrapMode.Once;
            state.time = 0f;
            animationComponent.CrossFade(clip, 0.05f);
            if (!clamp)
            {
                AnimationState back = animationComponent.CrossFadeQueued(poseClip, 0.15f, QueueMode.CompleteOthers);
                if (back != null) back.wrapMode = WrapMode.Loop;
            }
            return true;
        }
    }
}
