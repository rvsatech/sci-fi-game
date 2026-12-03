using UnityEngine;

namespace Rogue.Gameplay
{
    /// <summary>
    /// MINA DE IMPULSO (tecla E, no lugar da barreira de gelo) — estilo Mina de Concussão do Junkrat:
    /// 1º E: joga a mina para onde a mira aponta. Ela NÃO quica: gruda na primeira coisa que tocar (chão, parede, bot).
    /// 2º E: explode. Não dá dano: arremessa para o alto e para longe do centro quem estiver perto,
    ///       inclusive você (pule e exploda embaixo de você para voar).
    /// Depois de explodir, espera cooldown segundos para poder jogar outra.
    /// O efeito e o som da explosão vêm da granada (se não houver nada ligado aqui no Inspector).
    /// </summary>
    [DefaultExecutionOrder(-40)] // depois do PlayerMotor (-50): lê a entrada do mesmo tick
    public sealed class ConcussionMine : MonoBehaviour
    {
        private enum MineState { Ready, Flying, Stuck }

        /// <summary>A mina do jogador local (o HUD lê daqui).</summary>
        public static ConcussionMine Local { get; private set; }

        [SerializeField] private PlayerMotor motor;

        [Header("Arremesso")]
        [Tooltip("Velocidade de saída (m/s).")]
        [SerializeField] private float throwSpeed = 22f;
        [Tooltip("Gravidade da mina em voo (m/s²).")]
        [SerializeField] private float mineGravity = 20f;
        [Tooltip("Alcance da mira usado para achar o alvo do arremesso (m).")]
        [SerializeField] private float aimRange = 60f;

        [Header("Explosão (sem dano)")]
        [SerializeField] private float radius = 7f;
        [Tooltip("Você: velocidade para cima no centro da explosão (22 ≈ 10 m de altura).")]
        [SerializeField] private float selfUpSpeed = 22f;
        [Tooltip("Você: velocidade para longe do centro.")]
        [SerializeField] private float selfPushSpeed = 17f;
        [Tooltip("Adversários: velocidade para cima.")]
        [SerializeField] private float enemyUpSpeed = 18f;
        [Tooltip("Adversários: velocidade para longe do centro.")]
        [SerializeField] private float enemyPushSpeed = 17f;
        [Tooltip("Na borda do raio o empurrão cai para esta fração (1 = igual em todo o raio).")]
        [Range(0.1f, 1f)] [SerializeField] private float edgeStrength = 0.7f;
        [Tooltip("Segundos depois de explodir até poder jogar outra. 0 = sem espera (TESTE; o normal era 6).")]
        [SerializeField] private float cooldown = 0f;

        [Header("Visual e som (vazio = usa os da granada)")]
        [SerializeField] private GameObject explosionFx;
        [SerializeField] private float explosionFxScale = 0.7f;
        [SerializeField] private SoundCue detonateSound;
        [SerializeField] private Sprite icon;
        [SerializeField] private Color mineColor = new Color(1f, 0.55f, 0.15f);

        private MineState mine = MineState.Ready;
        private Transform mineObject;
        private Light mineLight;
        private Vector3 mineVelocity;
        private float cooldownLeft;
        private int ignoreLayers;

        public Sprite Icon => icon;
        public float CooldownLeft => cooldownLeft;
        public float CooldownFraction => cooldown > 0f ? cooldownLeft / cooldown : 0f;
        /// <summary>A mina foi jogada e está esperando o 2º E.</summary>
        public bool Armed => mine != MineState.Ready;

        private void Awake()
        {
            if (motor == null) motor = GetComponent<PlayerMotor>();
            Local = this;
            ignoreLayers = (1 << gameObject.layer) | (1 << 2);
        }

        private void Start()
        {
            // Sem nada ligado no Inspector: pega o efeito, o som e o ícone da granada comum.
            PlayerWeapons weapons = GetComponent<PlayerWeapons>();
            if (weapons == null) weapons = GetComponentInChildren<PlayerWeapons>();
            if (weapons == null) weapons = FindAnyObjectByType<PlayerWeapons>();
            WeaponBinding frag = weapons != null ? weapons.GetSlot(PlayerWeapons.FragSlot) : null;
            if (frag != null && frag.config != null)
            {
                if (explosionFx == null) explosionFx = frag.config.detonationFxPrefab;
                if (detonateSound == null || detonateSound.clips == null || detonateSound.clips.Length == 0)
                    detonateSound = frag.config.detonateSound;
                if (icon == null) icon = frag.config.icon;
            }
        }

        private void OnDestroy()
        {
            if (Local == this) Local = null;
            if (mineObject != null) Destroy(mineObject.gameObject);
        }

        private void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;
            if (cooldownLeft > 0f) cooldownLeft = Mathf.Max(0f, cooldownLeft - dt);

            bool pressed = motor != null && motor.LastInput.IceWallPressed && !PlayerInputReader.MenuOpen;
            if (pressed)
            {
                if (mine == MineState.Ready && cooldownLeft <= 0f) Throw();
                else if (mine != MineState.Ready) Detonate();
            }

            if (mine == MineState.Flying) Fly(dt);
            if (mineLight != null) mineLight.intensity = Mathf.PingPong(Time.time * 6f, 1f) > 0.5f ? 3f : 0.8f; // pisca
        }

        /// <summary>Some com a mina e zera a espera (round novo).</summary>
        public void ResetMine()
        {
            if (mineObject != null) Destroy(mineObject.gameObject);
            mineObject = null;
            mineLight = null;
            mine = MineState.Ready;
            cooldownLeft = 0f;
        }

        // ===================== Arremesso =====================

        private void Throw()
        {
            Camera cam = Camera.main;
            Vector3 origin = transform.position + Vector3.up * 1.4f;
            Vector3 forward = cam != null ? cam.transform.forward : transform.forward;
            Vector3 target = cam != null && Physics.Raycast(cam.transform.position, forward, out RaycastHit aimHit, aimRange,
                ~ignoreLayers, QueryTriggerInteraction.Ignore)
                ? aimHit.point
                : (cam != null ? cam.transform.position : origin) + forward * aimRange;
            Vector3 direction = (target - origin).normalized;
            origin += direction * 0.6f; // sai na frente do corpo

            mineObject = BuildMineObject(origin);
            mineVelocity = direction * throwSpeed + Vector3.up * 2f; // leve arco
            mine = MineState.Flying;
        }

        private void Fly(float dt)
        {
            if (mineObject == null) { mine = MineState.Ready; return; }
            mineVelocity.y -= mineGravity * dt;
            Vector3 from = mineObject.position;
            Vector3 step = mineVelocity * dt;
            if (Physics.Raycast(from, step.normalized, out RaycastHit hit, step.magnitude + 0.1f, ~ignoreLayers,
                    QueryTriggerInteraction.Ignore) && !hit.collider.transform.IsChildOf(transform))
            {
                // Grudou: fica deitada na superfície (e vai junto se for um bot).
                mineObject.position = hit.point + hit.normal * 0.06f;
                mineObject.rotation = Quaternion.FromToRotation(Vector3.up, hit.normal);
                mineObject.SetParent(hit.collider.transform, true);
                mine = MineState.Stuck;
                return;
            }
            mineObject.position = from + step;
            if (mineObject.position.y < transform.position.y - 60f) Detonate(); // caiu no vazio
        }

        private Transform BuildMineObject(Vector3 position)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = "Mina_Impulso";
            Destroy(go.GetComponent<Collider>());
            go.transform.position = position;
            go.transform.localScale = new Vector3(0.32f, 0.05f, 0.32f);
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var block = new MaterialPropertyBlock();
            block.SetColor("_BaseColor", mineColor);
            block.SetColor("_Color", mineColor);
            renderer.SetPropertyBlock(block);

            var lightGo = new GameObject("Luz");
            lightGo.transform.SetParent(go.transform, false);
            lightGo.transform.localPosition = Vector3.up * 4f; // ~20 cm acima (a escala Y é 0,05)
            mineLight = lightGo.AddComponent<Light>();
            mineLight.type = LightType.Point;
            mineLight.color = mineColor;
            mineLight.range = 2.5f;
            mineLight.shadows = LightShadows.None;
            return go.transform;
        }

        // ===================== Explosão =====================

        private void Detonate()
        {
            if (mineObject == null) { mine = MineState.Ready; return; }
            Vector3 center = mineObject.position;
            Destroy(mineObject.gameObject);
            mineObject = null;
            mineLight = null;
            mine = MineState.Ready;
            cooldownLeft = cooldown;

            if (explosionFx != null)
                AssetFx.DisableCameraShake(AssetFx.Spawn(explosionFx, center, Quaternion.identity, explosionFxScale, 4f));
            if (detonateSound != null && AudioService.Instance != null) AudioService.Instance.Play(detonateSound, center, 0.9f);

            // Você.
            if (motor != null)
            {
                Vector3 body = transform.position + Vector3.up * 0.9f;
                if (Push(center, body, selfUpSpeed, selfPushSpeed, out Vector3 velocity))
                {
                    Vector3 keep = motor.State.Velocity;
                    keep.y = 0f;
                    motor.Launch(velocity + keep * 0.8f); // soma quase todo o embalo que já tinha
                    ThirdPersonCameraRig.Impulse(0.1f, 0.25f);
                }
            }

            // Adversários (bots).
            foreach (TrainingBot bot in TrainingBot.All)
            {
                if (bot == null || !bot.IsAlive) continue;
                Vector3 body = bot.transform.position + Vector3.up * (bot.Height * 0.5f);
                if (Push(center, body, enemyUpSpeed, enemyPushSpeed, out Vector3 velocity)) bot.Launch(velocity);
            }
        }

        /// <summary>Velocidade do empurrão para quem está em "body" (false = fora do raio ou atrás de parede).</summary>
        private bool Push(Vector3 center, Vector3 body, float up, float push, out Vector3 velocity)
        {
            velocity = Vector3.zero;
            Vector3 delta = body - center;
            float distance = delta.magnitude;
            if (distance > radius) return false;

            // Parede entre a mina e o alvo protege (o próprio alvo e o jogador não contam).
            Vector3 from = center + Vector3.up * 0.15f;
            Vector3 to = body - from;
            if (to.sqrMagnitude > 0.01f &&
                Physics.Raycast(from, to.normalized, out RaycastHit hit, to.magnitude - 0.3f, ~ignoreLayers, QueryTriggerInteraction.Ignore) &&
                hit.collider.GetComponentInParent<TrainingBot>() == null)
                return false;

            float k = Mathf.Lerp(1f, edgeStrength, distance / radius);
            Vector3 away = new Vector3(delta.x, 0f, delta.z);
            away = away.sqrMagnitude > 0.04f ? away.normalized : Vector3.zero; // bem em cima da mina: só para cima
            velocity = (away * push + Vector3.up * up) * k;
            return true;
        }
    }
}
