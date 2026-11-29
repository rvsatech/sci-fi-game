using UnityEngine;

namespace Rogue.UI
{
    /// <summary>
    /// Visual da interface (menu e HUD): fontes e peças do Kenney UI Pack Sci-Fi, cores neon e sons.
    /// As peças do pack são cinza-claro: aqui ganham a cor escura do espaço e uma borda de luz (estilo sabre/laser).
    /// O menu Sci-Fi → 3/5 cria e preenche (Art/UI/UiTheme.asset).
    /// </summary>
    [CreateAssetMenu(menuName = "Rogue/UI/Tema", fileName = "UiTheme")]
    public sealed class UiTheme : ScriptableObject
    {
        [Header("Fontes")]
        [Tooltip("Títulos e números grandes (Orbitron Black).")]
        public Font fontTitle;
        public Font font;
        public Font fontNarrow;

        [Header("Peças (Kenney UI Pack Sci-Fi)")]
        [Tooltip("Painel com cantos cortados (sci-fi).")]
        public Sprite panel;
        [Tooltip("Painel com aba no canto (títulos).")]
        public Sprite panelTab;
        public Sprite button;
        public Sprite barBack;
        public Sprite barFill;
        public Sprite crosshair;
        public Sprite crosshairHit;

        [Header("Cores")]
        // Paleta "espaço profundo + sol": azul-ardósia escuro nos painéis, âmbar solar no destaque, texto branco.
        public Color panelColor = new Color(0.07f, 0.1f, 0.17f, 0.92f);
        public Color panelDark = new Color(0.04f, 0.06f, 0.11f, 0.95f);
        public Color buttonColor = new Color(0.12f, 0.16f, 0.25f, 1f);
        public Color buttonHover = new Color(0.19f, 0.25f, 0.37f, 1f);
        public Color accent = new Color(1f, 0.72f, 0.26f);
        public Color secondary = new Color(0.55f, 0.75f, 0.95f);
        public Color humanColor = new Color(0.45f, 0.72f, 1f);
        public Color nonHumanColor = new Color(1f, 0.45f, 0.36f);
        public Color textColor = new Color(0.95f, 0.96f, 1f);
        public Color darkText = new Color(0.08f, 0.09f, 0.13f);
        public Color dimText = new Color(0.62f, 0.68f, 0.78f);
        public Color healthHigh = new Color(0.3f, 1f, 0.55f);
        public Color healthLow = new Color(1f, 0.25f, 0.2f);

        [Header("Sons")]
        public AudioClip hover;
        public AudioClip click;
        public AudioClip confirm;
        public AudioClip ambience;
        [Tooltip("Impacto de cada abate da sequência (1 a 5), cada um mais forte.")]
        public AudioClip[] killImpact = new AudioClip[0];
        [Tooltip("Voz do anúncio (Eliminated, Double, Triple, Quadra, Penta Kill).")]
        public AudioClip[] killVoice = new AudioClip[0];
        [Tooltip("Medalhas do abate (bronze, prata, ouro, platina, diamante), anel da onda de choque e faísca.")]
        public Sprite[] killmarks = new Sprite[0];
        public Sprite killWave;
        public Sprite killSpark;

        [Header("Ícones (Kenney Game Icons) e teclas (Kenney Input Prompts)")]
        public string[] iconNames = new string[0];
        public Sprite[] iconSprites = new Sprite[0];
        public string[] keyNames = new string[0];
        public Sprite[] keySprites = new Sprite[0];

        [Header("Moedas")]
        public Color orbocoinColor = new Color(1f, 0.8f, 0.3f);
        public Color gravicoinColor = new Color(0.72f, 0.55f, 1f);

        [Header("Cursor do mouse")]
        public Texture2D cursor;
        public Vector2 cursorHotspot = Vector2.zero;

        /// <summary>Troca a seta do mouse pela do jogo.</summary>
        public void ApplyCursor()
        {
            if (cursor != null) UnityEngine.Cursor.SetCursor(cursor, cursorHotspot, CursorMode.Auto);
        }

        public Sprite Icon(string name) => Find(iconNames, iconSprites, name);
        public Sprite Key(string name) => Find(keyNames, keySprites, name);

        private static Sprite Find(string[] names, Sprite[] sprites, string name)
        {
            if (names == null || sprites == null || string.IsNullOrEmpty(name)) return null;
            for (int i = 0; i < names.Length && i < sprites.Length; i++)
                if (names[i] == name) return sprites[i];
            return null;
        }

        public Color TeamColor(Rogue.Gameplay.Team team) =>
            team == Rogue.Gameplay.Team.Humanos ? humanColor : nonHumanColor;
    }
}
