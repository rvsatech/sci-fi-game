using UnityEngine;

namespace Rogue.Gameplay
{
    /// <summary>Os dois times. Não-Humanos = robôs, aliens e o que mais vier.</summary>
    public enum Team
    {
        Humanos = 0,
        NaoHumanos = 1
    }

    /// <summary>
    /// Escolhas feitas no menu inicial (time, personagem e equipamento) que a arena lê ao começar.
    /// Ficam salvas (PlayerPrefs): abrir o jogo de novo lembra a última escolha.
    /// </summary>
    public static class GameSession
    {
        public const string MenuScene = "Menu";
        public const string ArenaScene = "Arena_SciFi";
        /// <summary>Mapa do modo 3 contra 3 (em construção).</summary>
        public const string MapScene = "Mapa_3v3";

        /// <summary>O que o JOGAR abre: campo de treino (bots) ou partida 3 contra 3.</summary>
        public enum GameMode { Treino = 0, Arena3v3 = 1 }

        // As 2 primeiras chaves são as mesmas do PlayerCharacter (personagem humano e skin).
        private const string KeyHuman = "rogue.personagem";
        private const string KeySkin = "rogue.skin";
        private const string KeyTeam = "rogue.time";
        private const string KeyNonHuman = "rogue.naohumano";
        private const string KeyPrimary = "rogue.primaria";
        private const string KeySecondary = "rogue.secundaria";
        private const string KeyGadget = "rogue.gadget";
        private const string KeyVolume = "rogue.volume";
        private const string KeySensitivity = "rogue.sensibilidade";

        /// <summary>A interface nova (HUD) está na tela: o HUD antigo de testes esconde vida, munição e mira.</summary>
        public static bool GameHudActive { get; set; }

        /// <summary>Chegou na arena pelo menu (as escolhas abaixo valem).</summary>
        public static bool FromMenu { get; set; }

        public static Team Team
        {
            get => (Team)Mathf.Clamp(PlayerPrefs.GetInt(KeyTeam, 0), 0, 1);
            set => Save(KeyTeam, (int)value);
        }

        public static int HumanCharacter { get => PlayerPrefs.GetInt(KeyHuman, 0); set => Save(KeyHuman, value); }
        public static int HumanSkin { get => PlayerPrefs.GetInt(KeySkin, 0); set => Save(KeySkin, value); }
        public static int NonHumanCharacter { get => PlayerPrefs.GetInt(KeyNonHuman, 0); set => Save(KeyNonHuman, value); }

        /// <summary>Posição da arma na lista do PlayerWeapons (-1 = padrão).</summary>
        public static int Primary { get => PlayerPrefs.GetInt(KeyPrimary, -1); set => Save(KeyPrimary, value); }
        public static int Secondary { get => PlayerPrefs.GetInt(KeySecondary, -1); set => Save(KeySecondary, value); }
        public static int Gadget { get => PlayerPrefs.GetInt(KeyGadget, -1); set => Save(KeyGadget, value); }

        /// <summary>Modo escolhido no menu (fica salvo).</summary>
        public static GameMode Mode
        {
            get => (GameMode)Mathf.Clamp(PlayerPrefs.GetInt("rogue.modo", 0), 0, 1);
            set => Save("rogue.modo", (int)value);
        }

        /// <summary>Volume geral (0..1).</summary>
        public static float Volume
        {
            get => PlayerPrefs.GetFloat(KeyVolume, 1f);
            set { PlayerPrefs.SetFloat(KeyVolume, Mathf.Clamp01(value)); PlayerPrefs.Save(); AudioListener.volume = Mathf.Clamp01(value); }
        }

        /// <summary>Sensibilidade do mouse (multiplicador, 1 = padrão).</summary>
        public static float Sensitivity
        {
            get => PlayerPrefs.GetFloat(KeySensitivity, 1f);
            set { PlayerPrefs.SetFloat(KeySensitivity, Mathf.Clamp(value, 0.2f, 3f)); PlayerPrefs.Save(); }
        }

        // ===================== Perfil e carteira =====================

        public const int StartOrbocoin = 1500;
        public const int StartGravicoin = 200;

        public static string Nickname
        {
            get => PlayerPrefs.GetString("rogue.nick", "PILOTO");
            set { PlayerPrefs.SetString("rogue.nick", string.IsNullOrWhiteSpace(value) ? "PILOTO" : value.Trim()); PlayerPrefs.Save(); }
        }

        /// <summary>Orbocoin: moeda comum (ganha jogando).</summary>
        public static int Orbocoin { get => PlayerPrefs.GetInt("rogue.orbocoin", StartOrbocoin); set => Save("rogue.orbocoin", Mathf.Max(0, value)); }

        /// <summary>Gravicoin: moeda premium.</summary>
        public static int Gravicoin { get => PlayerPrefs.GetInt("rogue.gravicoin", StartGravicoin); set => Save("rogue.gravicoin", Mathf.Max(0, value)); }

        public static bool Owns(string itemId) => string.IsNullOrEmpty(itemId) || PlayerPrefs.GetInt("rogue.dono." + itemId, 0) == 1;

        /// <summary>Compra um item (desconta a moeda). Devolve false se não tiver saldo.</summary>
        public static bool Buy(string itemId, int price, bool premium)
        {
            if (Owns(itemId)) return true;
            int balance = premium ? Gravicoin : Orbocoin;
            if (balance < price) return false;
            if (premium) Gravicoin = balance - price; else Orbocoin = balance - price;
            Save("rogue.dono." + itemId, 1);
            return true;
        }

        // ===================== Vídeo e controles =====================

        public static bool InvertY { get => PlayerPrefs.GetInt("rogue.invertery", 0) == 1; set => Save("rogue.invertery", value ? 1 : 0); }
        public static int Quality { get => PlayerPrefs.GetInt("rogue.qualidade", QualitySettings.GetQualityLevel()); set => Save("rogue.qualidade", value); }
        /// <summary>Limite de quadros (0 = sem limite).</summary>
        public static int FpsLimit { get => PlayerPrefs.GetInt("rogue.fps", 0); set => Save("rogue.fps", value); }
        public static bool VSync { get => PlayerPrefs.GetInt("rogue.vsync", 0) == 1; set => Save("rogue.vsync", value ? 1 : 0); }

        /// <summary>Aplica qualidade, limite de quadros, vsync e volume salvos.</summary>
        public static void ApplySettings()
        {
            int levels = QualitySettings.names.Length;
            if (levels > 0) QualitySettings.SetQualityLevel(Mathf.Clamp(Quality, 0, levels - 1), true);
            QualitySettings.vSyncCount = VSync ? 1 : 0;
            Application.targetFrameRate = FpsLimit > 0 ? FpsLimit : -1;
            AudioListener.volume = Volume;
        }

        private static void Save(string key, int value)
        {
            PlayerPrefs.SetInt(key, value);
            PlayerPrefs.Save();
        }
    }
}
