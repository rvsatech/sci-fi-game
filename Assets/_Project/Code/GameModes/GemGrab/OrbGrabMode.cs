using System.Collections.Generic;
using Rogue.Gameplay;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Rogue.GameModes
{
    /// <summary>Estado da partida para o HUD ler (o HUD não precisa conhecer o modo).</summary>
    public static class MatchState
    {
        public static bool Active;
        public static int HumanScore;
        public static int NonHumanScore;
        public static int PlayerCarry;
        public static int Goal = 10;
        /// <summary>Segundos para vencer (-1 = sem contagem).</summary>
        public static float Countdown = -1f;
        public static bool CountdownHumans;
        public static string Banner = "";
        public static float BannerUntil;
        public static int Version; // muda a cada alteração (o HUD só redesenha quando muda)
        /// <summary>Texto de ação perto de um orbe ("[F] SEGURE PARA PEGAR") e o progresso (0..1).</summary>
        public static string Prompt = "";
        public static float PickProgress;
        /// <summary>Orbes que ainda podem sair do reator (limite total da partida).</summary>
        public static int OrbsLeft;
        public static void Touch() => Version++;
    }

    /// <summary>
    /// COLETA DE ORBES (3 contra 3, estilo "pegar gemas"):
    /// - O reator no centro solta um orbe amarelo a cada spawnInterval segundos, até o limite da partida
    ///   (totalOrbCap = 30: uns 5 por jogador; orbes no chão + carregados nunca passam disso).
    /// - Para pegar: chegue perto e SEGURE F por 1 s (o personagem abaixa e pega). O placar do time é a soma dos orbes que os jogadores dele carregam.
    /// - Um time com goal orbes (e mais que o outro) começa uma contagem de holdTime s; se segurar até o fim, vence.
    ///   Se cair abaixo da meta (ou o outro empatar), a contagem para.
    /// - Quem é derrubado solta todos os orbes no chão (o outro time pode pegar) e renasce na base.
    /// Versão inicial: o jogador joga pelos Humanos; os bots dos Não-Humanos ainda não coletam (vem com os bots
    /// de verdade / online), mas o jogador perde os orbes se for derrubado por eles.
    /// </summary>
    public sealed class OrbGrabMode : MonoBehaviour
    {
        [SerializeField] private Transform reactor;
        [SerializeField] private Transform humanSpawn;
        [SerializeField] private float spawnInterval = 7f;
        [SerializeField] private int maxOrbsOnField = 20;
        [SerializeField] private int goal = 10;
        [SerializeField] private float holdTime = 15f;
        [SerializeField] private float pickupRadius = 1.8f;
        [SerializeField] private int totalOrbCap = 30;
        [SerializeField] private float holdToPick = 1f;
        [SerializeField] private Material orbMaterial;
        [SerializeField] private Color orbColor = new Color(1f, 0.82f, 0.25f);
        [SerializeField] private AudioClip spawnSound;
        [SerializeField] private AudioClip pickupSound;
        [SerializeField] private AudioClip winSound;
        [SerializeField] private GameObject pickupFx;

        private sealed class Orb
        {
            public Transform t;
            public Vector3 from, to;
            public float born, flight;
        }

        private readonly List<Orb> orbs = new List<Orb>();
        private PlayerHealth player;
        private float nextSpawn;
        private float countdownLeft = -1f;
        private bool roundOver;
        private float restartAt;
        private AudioSource audioSource;
        private InputAction interact;
        private CharacterModelAnimator bodyAnimator;
        private Orb picking;
        private float pickTimer;
        private float nextCrouch;

        private void Awake()
        {
            audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            audioSource.spatialBlend = 0f;
        }

        private void OnEnable()
        {
            MatchState.Active = true;
            MatchState.Goal = goal;
            ResetRound();
        }

        private void OnDisable()
        {
            MatchState.Active = false;
            MatchState.Prompt = "";
            KeyBindings.Changed -= BindInteract;
            interact?.Disable();
        }

        private void BindInteract()
        {
            interact?.Disable();
            interact?.Dispose();
            interact = new InputAction("Pegar", InputActionType.Button, KeyBindings.Path("Interact"));
            interact.Enable();
        }

        private void Start()
        {
            player = FindAnyObjectByType<PlayerHealth>();
            bodyAnimator = FindAnyObjectByType<CharacterModelAnimator>();
            BindInteract();
            KeyBindings.Changed += BindInteract;
            if (player != null) player.Damaged += OnPlayerDamaged;
        }

        private void OnDestroy()
        {
            if (player != null) player.Damaged -= OnPlayerDamaged;
            interact?.Dispose();
        }

        private void ResetRound()
        {
            foreach (Orb o in orbs) if (o.t != null) Destroy(o.t.gameObject);
            orbs.Clear();
            MatchState.HumanScore = MatchState.NonHumanScore = MatchState.PlayerCarry = 0;
            MatchState.Countdown = -1f;
            countdownLeft = -1f;
            roundOver = false;
            nextSpawn = Time.time + 3f;
            MatchState.Touch();
        }

        private void Update()
        {
            if (roundOver)
            {
                if (Time.time >= restartAt) ResetRound();
                AnimateOrbs();
                return;
            }

            if (reactor != null && Time.time >= nextSpawn)
            {
                nextSpawn = Time.time + spawnInterval;
                if (orbs.Count < maxOrbsOnField && orbs.Count + MatchState.PlayerCarry < totalOrbCap - MatchState.NonHumanScore)
                {
                    // Sai do reator em arco e cai num ponto em volta dele (em cima da plataforma).
                    Vector2 r = Random.insideUnitCircle.normalized * Random.Range(1.6f, 3.2f);
                    Vector3 land = reactor.position + new Vector3(r.x, 0f, r.y);
                    Spawn(reactor.position + Vector3.up * 1.6f, land, 0.7f);
                    Play(spawnSound, 0.5f);
                }
            }

            AnimateOrbs();
            CollectNearPlayer();
            UpdateScoreAndCountdown();
        }

        private void Spawn(Vector3 from, Vector3 to, float flight)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = "Orbe";
            Destroy(go.GetComponent<Collider>());
            go.transform.position = from;
            go.transform.localScale = Vector3.one * 0.42f;
            var renderer = go.GetComponent<MeshRenderer>();
            if (orbMaterial != null) renderer.sharedMaterial = orbMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var light = go.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = orbColor;
            light.range = 2.5f;
            light.intensity = 1.5f;
            light.shadows = LightShadows.None;
            orbs.Add(new Orb { t = go.transform, from = from, to = to, born = Time.time, flight = flight });
        }

        private void AnimateOrbs()
        {
            foreach (Orb o in orbs)
            {
                if (o.t == null) continue;
                float age = Time.time - o.born;
                if (age < o.flight)
                {
                    float k = age / o.flight;
                    o.t.position = Vector3.Lerp(o.from, o.to + Vector3.up * 0.45f, k) + Vector3.up * Mathf.Sin(k * Mathf.PI) * 1.6f;
                }
                else
                {
                    o.t.position = o.to + Vector3.up * (0.45f + 0.12f * Mathf.Sin((Time.time + o.born) * 2.5f));
                }
                o.t.Rotate(0f, 120f * Time.deltaTime, 0f);
            }
        }

        /// <summary>Segurando F perto de um orbe por holdToPick s: o personagem abaixa e pega (soltou/afastou = cancela).</summary>
        private void CollectNearPlayer()
        {
            string prompt = "";
            Orb nearest = null;
            if (player != null && player.IsAlive)
            {
                Vector3 p = player.transform.position + Vector3.up * 0.5f;
                float best = pickupRadius * pickupRadius;
                for (int i = orbs.Count - 1; i >= 0; i--)
                {
                    Orb o = orbs[i];
                    if (o.t == null) { orbs.RemoveAt(i); continue; }
                    if (Time.time - o.born < o.flight) continue; // ainda voando
                    float d = (o.t.position - p).sqrMagnitude;
                    if (d < best) { best = d; nearest = o; }
                }
            }

            bool holding = nearest != null && interact != null && interact.IsPressed() && !PlayerInputReader.MenuOpen;
            if (!holding || nearest != picking)
            {
                pickTimer = 0f;
                picking = holding ? nearest : null;
            }
            if (nearest != null)
                prompt = $"[{KeyBindings.DisplayId("Interact")}] SEGURE PARA PEGAR O ORBE";

            if (holding)
            {
                pickTimer += Time.deltaTime;
                if (Time.time >= nextCrouch && bodyAnimator != null)
                {
                    bodyAnimator.PlayCrouchPickup(0.6f); // abaixa (renova enquanto segura)
                    nextCrouch = Time.time + 0.5f;
                }
                if (pickTimer >= holdToPick)
                {
                    if (pickupFx != null) AssetFx.Spawn(pickupFx, nearest.t.position, Quaternion.identity, 0.5f, 1.5f);
                    Destroy(nearest.t.gameObject);
                    orbs.Remove(nearest);
                    MatchState.PlayerCarry++;
                    Play(pickupSound, 0.8f);
                    pickTimer = 0f;
                    picking = null;
                    MatchState.Touch();
                }
            }

            MatchState.Prompt = prompt;
            MatchState.PickProgress = holding ? Mathf.Clamp01(pickTimer / holdToPick) : 0f;
            MatchState.OrbsLeft = Mathf.Max(0, totalOrbCap - orbs.Count - MatchState.PlayerCarry - MatchState.NonHumanScore);
        }

        /// <summary>Derrubado (a vida chegou no mínimo): solta os orbes e renasce na base com a vida cheia.</summary>
        private void OnPlayerDamaged(float amount)
        {
            if (player == null || player.Current > 1.01f) return;
            int drop = MatchState.PlayerCarry;
            Vector3 at = player.transform.position;
            for (int i = 0; i < drop; i++)
            {
                Vector2 r = Random.insideUnitCircle * 2.2f;
                Spawn(at + Vector3.up, at + new Vector3(r.x, 0f, r.y), 0.5f);
            }
            MatchState.PlayerCarry = 0;
            MatchState.Banner = drop > 0 ? $"VOCÊ FOI DERRUBADO · {drop} ORBES NO CHÃO" : "VOCÊ FOI DERRUBADO";
            MatchState.BannerUntil = Time.time + 2.5f;
            MatchState.Touch();

            player.ResetHealth();
            if (humanSpawn != null)
            {
                var controller = player.GetComponent<CharacterController>();
                if (controller != null) controller.enabled = false;
                player.transform.SetPositionAndRotation(humanSpawn.position, humanSpawn.rotation);
                if (controller != null) controller.enabled = true;
            }
        }

        private void UpdateScoreAndCountdown()
        {
            int humans = MatchState.PlayerCarry; // os outros 2 humanos entram com os bots/online
            int nonHumans = 0;
            if (humans != MatchState.HumanScore || nonHumans != MatchState.NonHumanScore)
            {
                MatchState.HumanScore = humans;
                MatchState.NonHumanScore = nonHumans;
                MatchState.Touch();
            }

            bool humansLead = humans >= goal && humans > nonHumans;
            bool nonHumansLead = nonHumans >= goal && nonHumans > humans;
            if (!humansLead && !nonHumansLead)
            {
                if (countdownLeft >= 0f) { countdownLeft = -1f; MatchState.Countdown = -1f; MatchState.Touch(); }
                return;
            }

            if (countdownLeft < 0f || MatchState.CountdownHumans != humansLead)
            {
                countdownLeft = holdTime;
                MatchState.CountdownHumans = humansLead;
            }
            countdownLeft -= Time.deltaTime;
            MatchState.Countdown = Mathf.Max(0f, countdownLeft);
            if (countdownLeft <= 0f)
            {
                roundOver = true;
                restartAt = Time.time + 6f;
                MatchState.Countdown = -1f;
                MatchState.Banner = humansLead ? "VITÓRIA DOS HUMANOS" : "VITÓRIA DOS NÃO-HUMANOS";
                MatchState.BannerUntil = Time.time + 5.5f;
                Play(winSound, 1f);
            }
            MatchState.Touch();
        }

        private void Play(AudioClip clip, float volume)
        {
            if (clip != null) audioSource.PlayOneShot(clip, volume);
        }
    }
}
