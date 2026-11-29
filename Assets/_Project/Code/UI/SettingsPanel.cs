using System;
using System.Collections.Generic;
using Rogue.Gameplay;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Rogue.UI
{
    /// <summary>
    /// Configurações completas (menu e pausa da partida), em abas:
    /// - PERFIL: nick.
    /// - VÍDEO: tela cheia, qualidade, limite de quadros, sincronia vertical.
    /// - ÁUDIO: volume geral.
    /// - CONTROLES: sensibilidade, inverter mouse e TODAS as teclas (clique na tecla e aperte a nova; Esc cancela).
    /// Tudo salvo (GameSession / KeyBindings) e aplicado na hora.
    /// </summary>
    public sealed class SettingsPanel : MonoBehaviour
    {
        private UiTheme theme;
        private Action onClose;
        private readonly Dictionary<string, RectTransform> tabs = new Dictionary<string, RectTransform>();
        private readonly Dictionary<string, NeonButton> tabButtons = new Dictionary<string, NeonButton>();
        private readonly List<(string id, Image icon, Text label, NeonButton button)> keyRows =
            new List<(string, Image, Text, NeonButton)>();
        private string listening;
        private float listenStart;
        private Text hint;

        public static SettingsPanel Create(Transform parent, UiTheme theme, Action onClose)
        {
            RectTransform root = UiKit.Fill(parent, "Configuracoes");
            var dim = root.gameObject.AddComponent<Image>();
            dim.color = new Color(0.005f, 0.01f, 0.03f, 0.88f);
            var panel = root.gameObject.AddComponent<SettingsPanel>();
            panel.theme = theme;
            panel.onClose = onClose;
            panel.Build(root);
            root.gameObject.SetActive(false);
            return panel;
        }

        public void Open()
        {
            gameObject.SetActive(true);
            ShowTab("CONTROLES");
            RefreshKeys();
        }

        public void Close()
        {
            CancelListen();
            ClosedFrame = Time.frameCount;
            gameObject.SetActive(false);
            onClose?.Invoke();
        }

        public bool IsOpen => gameObject.activeSelf;

        /// <summary>Quadro em que fechou (o Esc que fechou não pode também fechar/abrir a tela de trás).</summary>
        public static int ClosedFrame { get; private set; } = -1;

        // ===================== Montagem =====================

        private void Build(RectTransform root)
        {
            RectTransform window = UiKit.Rect(root, "Janela", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1500f, 860f));
            UiKit.Panel(window, theme, theme.accent, true, theme.panelDark);
            UiKit.Title(UiKit.Rect(window, "Titulo", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f),
                new Vector2(50f, -30f), new Vector2(-100f, 60f)), "Texto", "CONFIGURAÇÕES", 44, Color.white,
                TextAnchor.UpperLeft, theme, theme.accent);
            NeonButton close = UiKit.IconButton(window, "Fechar", theme.Icon("cross"), 64f, theme, theme.dimText, Close);
            UiKit.Place(close, new Vector2(1f, 1f), new Vector2(-30f, -28f));

            string[] names = { "PERFIL", "VÍDEO", "ÁUDIO", "CONTROLES" };
            for (int i = 0; i < names.Length; i++)
            {
                string tab = names[i];
                NeonButton b = UiKit.Button(window, "Aba_" + tab, tab, new Vector2(250f, 62f), theme, theme.accent, () => ShowTab(tab), 22);
                UiKit.Place(b, new Vector2(0f, 1f), new Vector2(50f + i * 265f, -110f));
                tabButtons[tab] = b;
                RectTransform content = UiKit.Rect(window, "Conteudo_" + tab, new Vector2(0f, 0f), new Vector2(1f, 1f),
                    new Vector2(0.5f, 0.5f), new Vector2(0f, -60f), new Vector2(-100f, -260f));
                tabs[tab] = content;
            }
            LaserUnderTabs(window);

            BuildProfile(tabs["PERFIL"]);
            BuildVideo(tabs["VÍDEO"]);
            BuildAudio(tabs["ÁUDIO"]);
            BuildControls(tabs["CONTROLES"]);

            hint = UiKit.Label(UiKit.Rect(window, "Dica", new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 22f), new Vector2(-100f, 30f)), "Texto", "", 18, theme.dimText, TextAnchor.LowerCenter, theme, true);
        }

        private void LaserUnderTabs(RectTransform window)
        {
            UiKit.LaserLine(window, "Laser", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -186f), new Vector2(-100f, 3f), theme.accent, 1f);
        }

        private void ShowTab(string tab)
        {
            CancelListen();
            foreach (var pair in tabs) pair.Value.gameObject.SetActive(pair.Key == tab);
            foreach (var pair in tabButtons) pair.Value.Selected = pair.Key == tab;
        }

        private Text RowLabel(RectTransform parent, string text, float y)
        {
            return UiKit.Label(UiKit.Rect(parent, "Rotulo_" + text, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(20f, y), new Vector2(420f, 50f)), "Texto", text, 24, theme.textColor, TextAnchor.MiddleLeft, theme);
        }

        /// <summary>Linha com botões de opção (◄ valor ►).</summary>
        private void Choice(RectTransform parent, string title, float y, string[] options, Func<int> get, Action<int> set)
        {
            RowLabel(parent, title, y);
            Text value = UiKit.Label(UiKit.Rect(parent, "Valor_" + title, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(560f, y), new Vector2(360f, 50f)), "Texto", "", 24, Color.white, TextAnchor.MiddleCenter, theme);
            void Refresh() => value.text = options[Mathf.Clamp(get(), 0, options.Length - 1)];
            NeonButton left = UiKit.Button(parent, "Menos_" + title, "◄", new Vector2(64f, 50f), theme, theme.accent,
                () => { set((get() - 1 + options.Length) % options.Length); Refresh(); }, 22);
            UiKit.Place(left, new Vector2(0f, 1f), new Vector2(480f, y));
            NeonButton right = UiKit.Button(parent, "Mais_" + title, "►", new Vector2(64f, 50f), theme, theme.accent,
                () => { set((get() + 1) % options.Length); Refresh(); }, 22);
            UiKit.Place(right, new Vector2(0f, 1f), new Vector2(940f, y));
            Refresh();
        }

        private void Slider(RectTransform parent, string title, float y, float value, Action<float> onChange, Func<float, string> format,
            float width = 520f)
        {
            RowLabel(parent, title, y);
            Text number = UiKit.Label(UiKit.Rect(parent, "Numero_" + title, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(480f + width + 24f, y), new Vector2(140f, 50f)), "Texto", format(value), 24, theme.accent, TextAnchor.MiddleLeft, theme);
            Image fill = UiKit.Bar(parent, "Barra_" + title, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(480f, y - 10f), new Vector2(width, 30f), theme, theme.accent, out Image back);
            fill.fillAmount = value;
            back.gameObject.AddComponent<NeonSlider>().Setup(fill, v => { onChange(v); number.text = format(v); });
        }

        private void BuildProfile(RectTransform c)
        {
            RowLabel(c, "NICK", -20f);
            RectTransform box = UiKit.Rect(c, "Nick", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(480f, -20f), new Vector2(520f, 56f));
            UiKit.Panel(box, theme, theme.accent);
            Text text = UiKit.Label(UiKit.Fill(box, "Area", 12f), "Texto", "", 26, Color.white, TextAnchor.MiddleLeft, theme);
            text.supportRichText = false;
            var field = box.gameObject.AddComponent<InputField>();
            field.textComponent = text;
            field.characterLimit = 16;
            field.text = GameSession.Nickname;
            field.onEndEdit.AddListener(v => { GameSession.Nickname = v.ToUpperInvariant(); field.text = GameSession.Nickname; });
            UiKit.Label(UiKit.Rect(c, "Ajuda", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(480f, -86f), new Vector2(700f, 40f)), "Texto", "Clique no campo, escreva e aperte Enter. Aparece em cima do seu personagem.",
                18, theme.dimText, TextAnchor.UpperLeft, theme, true);
        }

        private void BuildVideo(RectTransform c)
        {
            Choice(c, "TELA CHEIA", -20f, new[] { "NÃO", "SIM" }, () => Screen.fullScreen ? 1 : 0, v => Screen.fullScreen = v == 1);
            string[] qualities = QualitySettings.names.Length > 0 ? QualitySettings.names : new[] { "Padrão" };
            Choice(c, "QUALIDADE", -100f, qualities, () => QualitySettings.GetQualityLevel(),
                v => { GameSession.Quality = v; GameSession.ApplySettings(); });
            int[] fps = { 0, 30, 60, 120, 144, 240 };
            string[] fpsNames = { "SEM LIMITE", "30", "60", "120", "144", "240" };
            Choice(c, "LIMITE DE QUADROS", -180f, fpsNames, () => Mathf.Max(0, Array.IndexOf(fps, GameSession.FpsLimit)),
                v => { GameSession.FpsLimit = fps[v]; GameSession.ApplySettings(); });
            Choice(c, "SINCRONIA VERTICAL", -260f, new[] { "DESLIGADA", "LIGADA" }, () => GameSession.VSync ? 1 : 0,
                v => { GameSession.VSync = v == 1; GameSession.ApplySettings(); });
        }

        private void BuildAudio(RectTransform c)
        {
            Slider(c, "VOLUME GERAL", -20f, GameSession.Volume, v => GameSession.Volume = v, v => $"{v * 100f:0}%");
        }

        private void BuildControls(RectTransform c)
        {
            Slider(c, "SENSIBILIDADE", -10f, Mathf.InverseLerp(0.2f, 3f, GameSession.Sensitivity),
                v => GameSession.Sensitivity = Mathf.Lerp(0.2f, 3f, v), v => $"{Mathf.Lerp(0.2f, 3f, v):0.00}×", 380f);
            Choice(c, "INVERTER MOUSE (Y)", -80f, new[] { "NÃO", "SIM" }, () => GameSession.InvertY ? 1 : 0, v => GameSession.InvertY = v == 1);

            // Teclas em 2 colunas.
            KeyBindings.Entry[] all = KeyBindings.All;
            int perColumn = Mathf.CeilToInt(all.Length / 2f);
            for (int i = 0; i < all.Length; i++)
            {
                KeyBindings.Entry e = all[i];
                float x = i < perColumn ? 20f : 690f;
                float y = -160f - (i % perColumn) * 40f; // 11 linhas no mesmo espaço das 10 antigas
                UiKit.Label(UiKit.Rect(c, "Acao_" + e.Id, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Vector2(x, y), new Vector2(380f, 40f)), "Texto", e.Label, 19, theme.textColor, TextAnchor.MiddleLeft, theme, true);
                string id = e.Id;
                NeonButton b = UiKit.Button(c, "Tecla_" + e.Id, "", new Vector2(230f, 40f), theme, theme.accent, () => Listen(id), 17);
                UiKit.Place(b, new Vector2(0f, 1f), new Vector2(x + 390f, y));
                Image icon = UiKit.Icon(b.transform, "Icone", null, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(24f, 0f), new Vector2(38f, 38f));
                b.Label.alignment = TextAnchor.MiddleCenter;
                b.Label.rectTransform.offsetMin = new Vector2(40f, 0f);
                keyRows.Add((id, icon, b.Label, b));
            }

            NeonButton reset = UiKit.Button(c, "Padrao", "TECLAS PADRÃO", new Vector2(300f, 54f), theme, theme.dimText,
                () => { CancelListen(); KeyBindings.ResetAll(); RefreshKeys(); }, 20);
            UiKit.Place(reset, new Vector2(1f, 1f), new Vector2(-20f, -10f));
        }

        // ===================== Trocar tecla =====================

        private void RefreshKeys()
        {
            foreach (var row in keyRows)
            {
                bool waiting = row.id == listening;
                string path = KeyBindings.Path(row.id);
                Sprite key = theme.Key(KeyBindings.IconName(path));
                row.icon.sprite = key;
                row.icon.enabled = key != null && !waiting;
                row.label.text = waiting ? "APERTE UMA TECLA..." : KeyBindings.Display(path);
                row.button.Selected = waiting;
            }
            if (hint != null)
                hint.text = listening != null ? "Aperte a nova tecla (ou botão do mouse).  Esc cancela."
                    : "Clique numa tecla para trocar. Se ela já estiver em uso, as duas ações trocam de tecla.";
        }

        private void Listen(string id)
        {
            CancelListen();
            listening = id;
            listenStart = Time.unscaledTime;
            // Ouve qualquer tecla ou botão do mouse no Update (o clique que abriu não conta: espera 0,2 s).
            RefreshKeys();
        }

        private void CancelListen()
        {
            listening = null;
        }

        private void Update()
        {
            if (listening == null)
            {
                Keyboard kb = Keyboard.current;
                if (kb != null && kb.escapeKey.wasPressedThisFrame) Close();
                return;
            }
            if (Time.unscaledTime - listenStart < 0.2f) return;

            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame)
            {
                CancelListen();
                RefreshKeys();
                return;
            }

            string path = null;
            if (keyboard != null)
            {
                foreach (var key in keyboard.allKeys)
                {
                    if (key != null && key.wasPressedThisFrame && key != keyboard.escapeKey)
                    {
                        path = "<Keyboard>/" + key.name;
                        break;
                    }
                }
            }
            Mouse mouse = Mouse.current;
            if (path == null && mouse != null)
            {
                if (mouse.leftButton.wasPressedThisFrame) path = "<Mouse>/leftButton";
                else if (mouse.rightButton.wasPressedThisFrame) path = "<Mouse>/rightButton";
                else if (mouse.middleButton.wasPressedThisFrame) path = "<Mouse>/middleButton";
                else if (mouse.backButton.wasPressedThisFrame) path = "<Mouse>/backButton";
                else if (mouse.forwardButton.wasPressedThisFrame) path = "<Mouse>/forwardButton";
            }
            if (path == null) return;

            string id = listening;
            CancelListen();
            KeyBindings.Set(id, path);
            UiKit.Play(theme.confirm, 0.5f);
            RefreshKeys();
        }

        private void OnDisable() => CancelListen();
    }
}
