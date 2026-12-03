using Rogue.Gameplay;
using UnityEngine;

namespace Rogue.GameModes
{
    /// <summary>
    /// KNOCKOUT (3 contra 3, por rounds):
    /// - Cada round: derrube todo o time adversário. Quem cai NÃO renasce até o próximo round.
    /// - 3 rounds dividindo 5 minutos (matchSeconds / rounds = 100 s cada). Quem vence mais rounds ganha a partida.
    ///   Se um time já não pode mais ser alcançado (ex.: 2 x 0), a partida acaba antes (endWhenDecided).
    /// - Tempo do round acabou: vence quem tem mais gente de pé; empatou nisso, quem tem mais vida somada (%);
    ///   empatou de novo, o round fica empatado (ninguém pontua).
    /// - Empate em rounds depois dos 3: ROUND 4 de desempate (tiebreakerSeconds).
    /// Versão inicial: o jogador joga sozinho pelos Humanos (os outros 2 vêm com os bots de verdade / online);
    /// os Não-Humanos são os TrainingBot da cena (parados no lugar).
    /// </summary>
    public sealed class KnockoutMode : MonoBehaviour
    {
        private enum Phase { Loadout, PreRound, Playing, RoundOver, MatchOver }

        [SerializeField] private Transform humanSpawn;

        [Header("Tempo")]
        [Tooltip("Preparação antes da partida: tela de armas e agente (s). 0 = sem preparação.")]
        [SerializeField] private float loadoutSeconds = 30f;
        [Tooltip("Duração total dos rounds normais (s). Dividida igualmente entre eles.")]
        [SerializeField] private float matchSeconds = 300f;
        [SerializeField] private int rounds = 3;
        [Tooltip("Duração do round 4 (desempate), em segundos.")]
        [SerializeField] private float tiebreakerSeconds = 60f;
        [Tooltip("Contagem antes de cada round começar.")]
        [SerializeField] private float preRoundSeconds = 3f;
        [Tooltip("Pausa mostrando quem venceu o round.")]
        [SerializeField] private float roundOverSeconds = 4f;
        [Tooltip("Pausa mostrando o vencedor da partida antes de começar outra.")]
        [SerializeField] private float matchOverSeconds = 8f;
        [Tooltip("Encerra a partida assim que um time não pode mais ser alcançado (ex.: 2 x 0 em 3 rounds).")]
        [SerializeField] private bool endWhenDecided = true;

        [Header("Sons")]
        [SerializeField] private AudioClip roundStartSound;
        [SerializeField] private AudioClip roundEndSound;
        [SerializeField] private AudioClip winSound;

        private PlayerHealth player;
        private AudioSource audioSource;
        private Phase phase;
        private float phaseLeft;
        private float roundLeft;
        private int roundsPlayed;
        private bool tiebreaker;
        private bool playerOut;
        private int humanWins, nonHumanWins;

        private float RegularRoundSeconds => Mathf.Max(10f, matchSeconds / Mathf.Max(1, rounds));

        private void Awake()
        {
            audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            audioSource.spatialBlend = 0f;
        }

        private void OnEnable()
        {
            TrainingBot.AutoRespawn = false;
            MatchState.Clear();
            MatchState.Active = true;
            MatchState.RoundsTotal = rounds;
        }

        private void OnDisable()
        {
            TrainingBot.AutoRespawn = true;
            TrainingBot.Paused = false;
            MatchState.Clear();
        }

        private void Start()
        {
            player = FindAnyObjectByType<PlayerHealth>();
            StartMatch();
        }

        // ===================== Fluxo da partida =====================

        private void StartMatch()
        {
            humanWins = nonHumanWins = 0;
            roundsPlayed = 0;
            tiebreaker = false;
            if (loadoutSeconds > 0f) StartLoadout();
            else StartPreRound();
        }

        /// <summary>Preparação: todo mundo na base, ninguém ataca, a tela de armas/agente abre por loadoutSeconds.</summary>
        private void StartLoadout()
        {
            phase = Phase.Loadout;
            phaseLeft = loadoutSeconds;
            ResetEveryone();
            TrainingBot.Paused = true;
            MatchState.Round = 1;
            MatchState.Tiebreaker = false;
            MatchState.Countdown = -1f;
            MatchState.Banner = "";
            MatchState.LoadoutSkipRequested = false;
            MatchState.LoadoutOpen = true;
            MatchState.LoadoutTimeLeft = phaseLeft;
            MatchState.TimeLeft = phaseLeft;
            PushScore();
        }

        private void EndLoadout()
        {
            MatchState.LoadoutOpen = false;
            MatchState.LoadoutSkipRequested = false;
            MatchState.Touch();
            StartPreRound(); // contagem 3, 2, 1 e o round 1 começa
        }

        /// <summary>Todo mundo de volta na base com vida cheia; contagem e o round começa.</summary>
        private void StartPreRound()
        {
            phase = Phase.PreRound;
            phaseLeft = preRoundSeconds;
            roundLeft = tiebreaker ? tiebreakerSeconds : RegularRoundSeconds;
            ResetEveryone();
            TrainingBot.Paused = true;

            MatchState.Round = roundsPlayed + 1;
            MatchState.Tiebreaker = tiebreaker;
            MatchState.CountdownLabel = tiebreaker ? "DESEMPATE · ROUND 4 EM  " : $"ROUND {roundsPlayed + 1} COMEÇA EM  ";
            MatchState.Countdown = phaseLeft;
            MatchState.TimeLeft = roundLeft;
            MatchState.Banner = "";
            PushScore();
        }

        private void StartRound()
        {
            phase = Phase.Playing;
            ResetEveryone(); // quem levou dano durante a contagem começa cheio
            TrainingBot.Paused = false;
            MatchState.Countdown = -1f;
            MatchState.Banner = tiebreaker ? "ROUND DE DESEMPATE · VALENDO!" : $"ROUND {roundsPlayed + 1} · LUTEM!";
            MatchState.BannerUntil = Time.time + 1.5f;
            Play(roundStartSound, 0.9f);
            MatchState.Touch();
        }

        private void ResetEveryone()
        {
            playerOut = false;
            TrainingBot.ResetAll();
            if (ConcussionMine.Local != null) ConcussionMine.Local.ResetMine();
            if (player == null) return;
            player.ResetHealth();
            if (humanSpawn != null)
            {
                var controller = player.GetComponent<CharacterController>();
                if (controller != null) controller.enabled = false;
                player.transform.SetPositionAndRotation(humanSpawn.position, humanSpawn.rotation);
                if (controller != null) controller.enabled = true;
            }
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            switch (phase)
            {
                case Phase.Loadout:
                    phaseLeft -= dt;
                    MatchState.LoadoutTimeLeft = Mathf.Max(0f, phaseLeft);
                    MatchState.TimeLeft = MatchState.LoadoutTimeLeft;
                    if (phaseLeft <= 0f || MatchState.LoadoutSkipRequested) EndLoadout();
                    break;

                case Phase.PreRound:
                    phaseLeft -= dt;
                    // Acima de preRoundSeconds (aviso do desempate): sem contagem, o aviso aparece.
                    MatchState.Countdown = phaseLeft <= preRoundSeconds ? Mathf.Max(0f, phaseLeft) : -1f;
                    if (phaseLeft <= 0f) StartRound();
                    break;

                case Phase.Playing:
                    UpdatePlaying(dt);
                    break;

                case Phase.RoundOver:
                    phaseLeft -= dt;
                    if (phaseLeft <= 0f) AfterRound();
                    break;

                case Phase.MatchOver:
                    phaseLeft -= dt;
                    if (phaseLeft <= 0f) StartMatch();
                    break;
            }
            CountAlive();
        }

        private void UpdatePlaying(float dt)
        {
            // O jogador ainda não morre de verdade (PlayerHealth.cannotDie para a vida em 1): vida no mínimo = eliminado.
            if (!playerOut && player != null && (!player.IsAlive || player.Current <= 1.01f))
            {
                playerOut = true;
                MatchState.Banner = "VOCÊ FOI ELIMINADO";
                MatchState.BannerUntil = Time.time + 2f;
            }

            roundLeft -= dt;
            MatchState.TimeLeft = Mathf.Max(0f, roundLeft);

            CountAlive();
            int humans = MatchState.HumansAlive;
            int nonHumans = MatchState.NonHumansAlive;
            if (humans == 0 && nonHumans == 0) EndRound(0);
            else if (humans == 0) EndRound(-1);
            else if (nonHumans == 0) EndRound(1);
            else if (roundLeft <= 0f) EndRound(DecideByTime());
        }

        /// <summary>Tempo acabou: mais gente de pé; depois mais vida somada (%); senão empate (0).</summary>
        private int DecideByTime()
        {
            if (MatchState.HumansAlive != MatchState.NonHumansAlive)
                return MatchState.HumansAlive > MatchState.NonHumansAlive ? 1 : -1;

            float humanHealth = player != null && !playerOut ? player.Fraction : 0f;
            float botHealth = 0f;
            foreach (TrainingBot bot in TrainingBot.All)
                if (bot.IsAlive && bot.MaxHealth > 0f) botHealth += bot.Health / bot.MaxHealth;
            if (Mathf.Abs(humanHealth - botHealth) > 0.001f) return humanHealth > botHealth ? 1 : -1;
            return 0;
        }

        /// <summary>result: 1 = Humanos, -1 = Não-Humanos, 0 = empate.</summary>
        private void EndRound(int result)
        {
            phase = Phase.RoundOver;
            phaseLeft = roundOverSeconds;
            TrainingBot.Paused = true;
            roundsPlayed++;
            if (result > 0) humanWins++;
            else if (result < 0) nonHumanWins++;

            string label = tiebreaker ? "DESEMPATE" : $"ROUND {roundsPlayed}";
            MatchState.Banner = result > 0 ? $"{label} · HUMANOS VENCEM"
                : result < 0 ? $"{label} · NÃO-HUMANOS VENCEM"
                : $"{label} · EMPATE";
            MatchState.BannerUntil = Time.time + roundOverSeconds;
            Play(roundEndSound, 0.8f);
            PushScore();
        }

        private void AfterRound()
        {
            int regularLeft = Mathf.Max(0, rounds - roundsPlayed);
            bool decided = humanWins != nonHumanWins &&
                (tiebreaker || regularLeft == 0 || (endWhenDecided && Mathf.Abs(humanWins - nonHumanWins) > regularLeft));

            if (decided || tiebreaker)
            {
                EndMatch();
                return;
            }
            if (regularLeft == 0)
            {
                // Empate depois dos rounds normais: round 4 de desempate (aviso por 2 s, depois a contagem).
                tiebreaker = true;
                StartPreRound();
                phaseLeft += 2f;
                MatchState.Countdown = -1f;
                MatchState.Banner = $"EMPATE {humanWins} x {nonHumanWins} · ROUND DE DESEMPATE!";
                MatchState.BannerUntil = Time.time + 2f;
                return;
            }
            StartPreRound();
        }

        private void EndMatch()
        {
            phase = Phase.MatchOver;
            phaseLeft = matchOverSeconds;
            TrainingBot.Paused = true;
            MatchState.Countdown = -1f;
            MatchState.TimeLeft = 0f;
            MatchState.Banner = humanWins > nonHumanWins ? $"VITÓRIA DOS HUMANOS  {humanWins} x {nonHumanWins}"
                : nonHumanWins > humanWins ? $"VITÓRIA DOS NÃO-HUMANOS  {nonHumanWins} x {humanWins}"
                : $"PARTIDA EMPATADA  {humanWins} x {nonHumanWins}";
            MatchState.BannerUntil = Time.time + matchOverSeconds;
            Play(winSound, 1f);
            PushScore();
        }

        // ===================== Placar =====================

        private void CountAlive()
        {
            int humansTotal = player != null ? 1 : 0; // os outros 2 humanos entram com os bots/online
            int humansAlive = player != null && !playerOut ? 1 : 0;
            int botsTotal = TrainingBot.All.Count;
            int botsAlive = 0;
            foreach (TrainingBot bot in TrainingBot.All) if (bot.IsAlive) botsAlive++;

            if (humansAlive != MatchState.HumansAlive || humansTotal != MatchState.HumansTotal ||
                botsAlive != MatchState.NonHumansAlive || botsTotal != MatchState.NonHumansTotal)
            {
                MatchState.HumansAlive = humansAlive;
                MatchState.HumansTotal = humansTotal;
                MatchState.NonHumansAlive = botsAlive;
                MatchState.NonHumansTotal = botsTotal;
                MatchState.Touch();
            }
        }

        private void PushScore()
        {
            MatchState.HumanScore = humanWins;
            MatchState.NonHumanScore = nonHumanWins;
            MatchState.Touch();
        }

        private void Play(AudioClip clip, float volume)
        {
            if (clip != null) audioSource.PlayOneShot(clip, volume);
        }
    }
}
