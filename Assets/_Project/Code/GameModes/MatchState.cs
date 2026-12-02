using UnityEngine;

namespace Rogue.GameModes
{
    /// <summary>Estado da partida para o HUD ler (o HUD não precisa conhecer o modo).</summary>
    public static class MatchState
    {
        public static bool Active;

        /// <summary>Placar do topo (no Knockout: rounds vencidos por cada time).</summary>
        public static int HumanScore;
        public static int NonHumanScore;

        /// <summary>Round atual (1..RoundsTotal; o desempate é RoundsTotal + 1).</summary>
        public static int Round;
        public static int RoundsTotal;
        public static bool Tiebreaker;

        /// <summary>Quantos de cada time ainda estão de pé no round.</summary>
        public static int HumansAlive, HumansTotal;
        public static int NonHumansAlive, NonHumansTotal;

        /// <summary>Segundos que faltam no round (-1 = o HUD usa o relógio dele).</summary>
        public static float TimeLeft = -1f;

        /// <summary>Contagem grande no meio da tela (-1 = sem contagem). Texto = CountdownLabel + segundos.</summary>
        public static float Countdown = -1f;
        public static string CountdownLabel = "";

        public static string Banner = "";
        public static float BannerUntil;
        public static int Version; // muda a cada alteração (o HUD só redesenha quando muda)

        /// <summary>Texto de ação na tela ("[F] ...") e o progresso (0..1). Vazio = nada.</summary>
        public static string Prompt = "";
        public static float PickProgress;

        public static void Touch() => Version++;

        public static void Clear()
        {
            Active = false;
            HumanScore = NonHumanScore = 0;
            Round = RoundsTotal = 0;
            Tiebreaker = false;
            HumansAlive = HumansTotal = NonHumansAlive = NonHumansTotal = 0;
            TimeLeft = -1f;
            Countdown = -1f;
            CountdownLabel = "";
            Banner = "";
            BannerUntil = 0f;
            Prompt = "";
            PickProgress = 0f;
            Touch();
        }
    }
}
