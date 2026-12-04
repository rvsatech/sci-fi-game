using System;
using System.Collections.Generic;
using Rogue.Gameplay;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Rogue.UI
{
    /// <summary>
    /// Lobby do ORBOBOTS (estilo Farlight, tema espacial):
    /// - Fundo: espaço, planeta, naves e lasers (SpaceBackdrop). No centro, o esquadrão: você na plataforma do meio
    ///   com o nick em cima e 2 vagas "+ CONVIDAR".
    /// - Topo: perfil (nick, nível), configurações; moedas Orbocoin (comum) e Gravicoin (premium).
    /// - Esquerda: amigos recomendados, RECRUTAR e AMIGOS (exemplos: o online vem depois).
    /// - Direita: eventos da temporada; modo de jogo e o botão JOGAR (procura partida e entra na arena).
    /// - Abas: TEMPORADA · AGENTES (time, personagem, skin) · ARSENAL (armas) · LOJA (agentes e skins).
    /// </summary>
    public sealed class MainMenu : MonoBehaviour
    {
        [SerializeField] private MenuCatalog catalog;
        [SerializeField] private CharacterPreview preview;
        [SerializeField] private Transform[] invitePoints;
        [SerializeField] private string gameTitle = "ORBOBOTS";

        private enum Page { Lobby, Season, Agents, Arsenal, Shop }

        private UiTheme theme;
        private Canvas canvas;
        private RectTransform root;
        private readonly Dictionary<Page, RectTransform> pages = new Dictionary<Page, RectTransform>();
        private readonly Dictionary<Page, GhostTab> navTabs = new Dictionary<Page, GhostTab>();
        private Page page;
        private SettingsPanel settings;

        // Topo
        private Text nickText, orbocoinText, gravicoinText, toastText;
        private Image teamChip;
        private Text teamChipText;
        private float toastTimer;

        // Centro (nick em cima do personagem, convites)
        private RectTransform nickTag;
        private Text nickTagText;
        private readonly List<RectTransform> inviteTags = new List<RectTransform>();

        // Jogar
        private NeonButton playButton;
        private Text playStatus;
        private bool searching;
        private float searchTime;
        private GameObject loading;

        // Agentes (o que está sendo visto; a escolha de verdade fica no GameSession)
        private Team viewTeam;
        private int viewIndex;
        private int viewSkin;
        private RectTransform agentList;
        private readonly List<NeonButton> agentButtons = new List<NeonButton>();
        private Text agentName, agentDescription, skinText;
        private RectTransform skinRow;
        private NeonButton agentAction;
        private NeonButton teamHumans, teamNonHumans;

        // Arsenal
        private int primary = -1, secondary = -1, gadget = -1;
        private readonly List<(NeonButton button, WeaponConfig config, LoadoutCategory category)> itemButtons =
            new List<(NeonButton, WeaponConfig, LoadoutCategory)>();
        private Image detailIcon;
        private Text detailName, detailDescription, detailNumbers;
        private readonly List<(Text label, Image fill)> statBars = new List<(Text, Image)>();

        // Loja
        private RectTransform shopGrid;
        private readonly List<(NeonButton button, ShopItem item)> shopButtons = new List<(NeonButton, ShopItem)>();
        private Text shopName, shopType, shopPrice;
        private NeonButton shopBuy;
        private ShopItem shopSelected;

        private sealed class ShopItem
        {
            public string id;
            public string name;
            public string type;
            public int price;
            public bool premium;
            public Team team;
            public int entry;
            public int skin;
        }

        private Color TeamColor => theme.TeamColor(GameSession.Team);

        // ===================== Início =====================

        private void Start()
        {
            theme = catalog != null ? catalog.theme : null;
            if (theme == null) theme = ScriptableObject.CreateInstance<UiTheme>();
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            GameSession.ApplySettings();
            PlayerInputReader.SetMenuOpen(false);
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            // Fundo com imagem fixa: some a plataforma e as vagas de convite no chão (fica só a imagem).
            if (StaticBackground)
            {
                if (preview != null) preview.HideStage();
                if (invitePoints != null)
                    foreach (Transform point in invitePoints)
                        if (point != null)
                            foreach (Renderer r in point.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
            }

            primary = GameSession.Primary;
            secondary = GameSession.Secondary;
            gadget = GameSession.Gadget;
            EnsureOwnedSelection();

            if (theme.ambience != null)
            {
                var ambience = gameObject.AddComponent<AudioSource>();
                ambience.clip = theme.ambience;
                ambience.loop = true;
                ambience.volume = 0.35f;
                ambience.Play();
            }

            theme.ApplyCursor();
            canvas = UiKit.CreateCanvas("Lobby_Interface", 10);
            root = UiKit.Fill(canvas.transform, "Raiz");
            BuildCenterTags();
            BuildLobby();
            BuildSeason();
            BuildAgents();
            BuildArsenal();
            BuildShop();
            BuildTopBar();
            BuildNav();
            settings = SettingsPanel.Create(canvas.transform, theme, RefreshTop);
            BuildToast();
            BuildLoading();
            ShowPage(Page.Lobby);
        }

        private void Update()
        {
            if (Cursor.lockState != CursorLockMode.None) Cursor.lockState = CursorLockMode.None;
            if (!Cursor.visible) Cursor.visible = true;

            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame && !settings.IsOpen &&
                Time.frameCount != SettingsPanel.ClosedFrame)
            {
                if (searching) CancelSearch();
                else if (page != Page.Lobby) ShowPage(Page.Lobby);
            }

            UpdateCenterTags();
            UpdateSearch();
            if (toastTimer > 0f)
            {
                toastTimer -= Time.unscaledDeltaTime;
                toastText.transform.parent.gameObject.SetActive(toastTimer > 0f);
            }
        }

        /// <summary>A escolha salva tem que ser de algo que o jogador tem (senão volta para o primeiro liberado).</summary>
        private void EnsureOwnedSelection()
        {
            if (catalog == null) return;
            foreach (Team t in new[] { Team.Humanos, Team.NaoHumanos })
            {
                MenuCatalog.CharacterEntry[] list = catalog.ForTeam(t);
                int index = t == Team.Humanos ? GameSession.HumanCharacter : GameSession.NonHumanCharacter;
                if (list.Length == 0) continue;
                if (index < 0 || index >= list.Length || !GameSession.Owns(list[index].price > 0 ? list[index].ItemId : null))
                {
                    int first = Array.FindIndex(list, e => e.price <= 0 || GameSession.Owns(e.ItemId));
                    if (t == Team.Humanos) GameSession.HumanCharacter = Mathf.Max(0, first);
                    else GameSession.NonHumanCharacter = Mathf.Max(0, first);
                }
            }
            MenuCatalog.CharacterEntry human = SelectedEntry(Team.Humanos);
            if (human != null && !GameSession.Owns(human.SkinId(GameSession.HumanSkin))) GameSession.HumanSkin = 0;
        }

        private MenuCatalog.CharacterEntry SelectedEntry(Team t)
        {
            if (catalog == null) return null;
            MenuCatalog.CharacterEntry[] list = catalog.ForTeam(t);
            int index = t == Team.Humanos ? GameSession.HumanCharacter : GameSession.NonHumanCharacter;
            return list.Length == 0 ? null : list[Mathf.Clamp(index, 0, list.Length - 1)];
        }

        private void ShowSelectedCharacter()
        {
            if (preview == null) return;
            preview.Show(SelectedEntry(GameSession.Team), GameSession.Team == Team.Humanos ? GameSession.HumanSkin : 0);
        }

        /// <summary>Tem imagem fixa de fundo: o início fica só com ela (sem boneco, plataforma e convites).</summary>
        private bool StaticBackground => catalog != null && catalog.backgroundImage != null;

        private void ShowPage(Page next)
        {
            page = next;
            foreach (var pair in pages) pair.Value.gameObject.SetActive(pair.Key == next);
            foreach (var pair in navTabs) pair.Value.Selected = pair.Key == next;
            // Com a imagem de fundo, o boneco só aparece onde se escolhe agente/skin (Agentes e Loja).
            if (preview != null)
                preview.Visible = StaticBackground ? next == Page.Agents || next == Page.Shop : next != Page.Season;
            if (next == Page.Agents)
            {
                viewTeam = GameSession.Team;
                viewIndex = viewTeam == Team.Humanos ? GameSession.HumanCharacter : GameSession.NonHumanCharacter;
                viewSkin = viewTeam == Team.Humanos ? GameSession.HumanSkin : 0;
                RefreshAgents();
            }
            else if (next == Page.Shop)
            {
                RefreshShop();
            }
            else
            {
                ShowSelectedCharacter();
            }
            if (next == Page.Arsenal) RefreshLoadout();
            RefreshTop();
        }

        private void Toast(string message)
        {
            toastText.text = message;
            toastTimer = 2.6f;
            toastText.transform.parent.gameObject.SetActive(true);
        }

        // ===================== Topo =====================

        private void BuildTopBar()
        {
            // Perfil
            RectTransform profile = UiKit.Rect(root, "Perfil", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(36f, -26f), new Vector2(460f, 92f));
            UiKit.Panel(profile, theme, theme.accent, true);
            RectTransform avatar = UiKit.Rect(profile, "Avatar", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                new Vector2(14f, 0f), new Vector2(68f, 68f));
            teamChip = UiKit.Panel(avatar, theme, theme.accent);
            Image robot = UiKit.Icon(avatar, "Icone", theme.Icon("userRobot") ?? theme.Icon("singleplayer"), new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(46f, 46f));
            robot.color = Color.white;
            nickText = UiKit.Title(UiKit.Rect(profile, "Nick", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f),
                new Vector2(98f, -12f), new Vector2(-110f, 40f)), "Texto", "", 28, Color.white, TextAnchor.UpperLeft, theme, theme.accent);
            teamChipText = UiKit.Label(UiKit.Rect(profile, "Nivel", new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 0f),
                new Vector2(100f, 12f), new Vector2(-110f, 30f)), "Texto", "", 18, theme.dimText, TextAnchor.LowerLeft, theme, true);

            NeonButton gear = UiKit.IconButton(root, "Configuracoes", theme.Icon("gear"), 72f, theme, theme.accent, () => settings.Open());
            UiKit.Place(gear, new Vector2(0f, 1f), new Vector2(510f, -36f));
            NeonButton missions = UiKit.IconButton(root, "Missoes", theme.Icon("trophy"), 72f, theme, theme.accent,
                () => Toast("Missões diárias: em breve."));
            UiKit.Place(missions, new Vector2(0f, 1f), new Vector2(596f, -36f));
            NeonButton mail = UiKit.IconButton(root, "Mensagens", theme.Icon("information"), 72f, theme, theme.accent,
                () => Toast("Nenhuma mensagem nova."));
            UiKit.Place(mail, new Vector2(0f, 1f), new Vector2(682f, -36f));

            // Moedas
            gravicoinText = Currency("Gravicoin", "diamond", theme.gravicoinColor, new Vector2(-36f, -36f));
            orbocoinText = Currency("Orbocoin", "coin", theme.orbocoinColor, new Vector2(-306f, -36f));
            RefreshTop();
        }

        private Text Currency(string name, string icon, Color color, Vector2 position)
        {
            RectTransform pill = UiKit.Rect(root, name, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), position,
                new Vector2(250f, 66f));
            UiKit.Panel(pill, theme, color);
            Image i = UiKit.Icon(pill, "Icone", theme.Icon(icon), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(34f, 0f), new Vector2(42f, 42f));
            i.color = color;
            Text t = UiKit.Title(UiKit.Rect(pill, "Valor", new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0f, 0.5f),
                new Vector2(64f, 0f), new Vector2(-124f, 0f)), "Texto", "0", 26, Color.white, TextAnchor.MiddleLeft, theme, color);
            NeonButton plus = UiKit.IconButton(pill, "Mais", theme.Icon("plus"), 48f, theme, color, () => ShowPage(Page.Shop));
            UiKit.Place(plus, new Vector2(1f, 0.5f), new Vector2(-9f, 0f));
            return t;
        }

        private void RefreshTop()
        {
            if (nickText == null) return;
            nickText.text = GameSession.Nickname;
            teamChipText.text = $"NÍVEL 1  ·  {(GameSession.Team == Team.Humanos ? "HUMANOS" : "NÃO-HUMANOS")}";
            teamChip.color = Color.Lerp(theme.panelColor, TeamColor, 0.55f);
            orbocoinText.text = GameSession.Orbocoin.ToString("N0");
            gravicoinText.text = GameSession.Gravicoin.ToString("N0");
            if (nickTagText != null) nickTagText.text = GameSession.Nickname;
        }

        private void BuildNav()
        {
            // Faixa escura embaixo (dá contraste ao texto branco das abas).
            RectTransform bar = UiKit.Rect(root, "Faixa_Abas", new Vector2(0f, 0f), new Vector2(0.64f, 0f), new Vector2(0f, 0f),
                Vector2.zero, new Vector2(0f, 120f));
            var barImage = bar.gameObject.AddComponent<Image>();
            barImage.color = new Color(0.03f, 0.05f, 0.1f, 0.85f);
            barImage.raycastTarget = false;
            var line = UiKit.Rect(bar, "Linha", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, 2f))
                .gameObject.AddComponent<Image>();
            line.color = new Color(theme.accent.r, theme.accent.g, theme.accent.b, 0.5f);
            line.raycastTarget = false;

            var names = new (Page page, string label)[]
            {
                (Page.Lobby, "INÍCIO"), (Page.Season, "TEMPORADA"), (Page.Agents, "AGENTES"), (Page.Arsenal, "ARSENAL"), (Page.Shop, "LOJA")
            };
            float x = 44f;
            for (int i = 0; i < names.Length; i++)
            {
                var (target, label) = names[i];
                GhostTab tab = GhostTab.Create(root, label, theme, () => ShowPage(target));
                var rt = UiKit.Place(tab, new Vector2(0f, 0f), new Vector2(x, 26f));
                x += rt.sizeDelta.x + 36f;
                navTabs[target] = tab;
            }
        }

        // ===================== Lobby =====================

        private RectTransform NewPage(Page p)
        {
            RectTransform rt = UiKit.Fill(root, "Pagina_" + p);
            pages[p] = rt;
            return rt;
        }

        private void BuildLobby()
        {
            RectTransform lobby = NewPage(Page.Lobby);

            // Amigos recomendados (exemplos até existir o online).
            RectTransform friends = UiKit.Rect(lobby, "Amigos", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(36f, -150f), new Vector2(470f, 520f));
            UiKit.Panel(friends, theme, theme.accent, true, theme.panelDark);
            UiKit.Label(UiKit.Rect(friends, "Titulo", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -14f), new Vector2(-40f, 34f)), "Texto", "AMIGOS RECOMENDADOS", 20, theme.dimText, TextAnchor.UpperCenter, theme);
            var sample = new (string name, bool online, string rank, string icon)[]
            {
                ("NOVA-7", true, "PLATINA IV", "userRobot"), ("KR4KEN", true, "DIAMANTE V", "singleplayer"),
                ("ZEROGRAV", true, "OURO I", "userRobot"), ("LYRA_X", false, "OURO III", "singleplayer"),
                ("BASTION", false, "BRONZE III", "userRobot")
            };
            for (int i = 0; i < sample.Length; i++)
            {
                var f = sample[i];
                RectTransform row = UiKit.Rect(friends, "Amigo_" + f.name, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
                    new Vector2(0f, -60f - i * 74f), new Vector2(-30f, 66f));
                UiKit.Panel(row, theme, new Color(0f, 0f, 0f, 0f));
                Color status = f.online ? theme.healthHigh : new Color(1f, 0.65f, 0.2f);
                Image ic = UiKit.Icon(row, "Avatar", theme.Icon(f.icon), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(36f, 0f), new Vector2(46f, 46f));
                ic.color = i % 2 == 0 ? theme.humanColor : theme.nonHumanColor;
                UiKit.Label(UiKit.Rect(row, "Nome", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f),
                    new Vector2(72f, -6f), new Vector2(-140f, 30f)), "Texto", f.name, 22, Color.white, TextAnchor.UpperLeft, theme);
                UiKit.Label(UiKit.Rect(row, "Status", new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 0f),
                    new Vector2(72f, 6f), new Vector2(-140f, 26f)), "Texto",
                    $"<color=#{ColorUtility.ToHtmlStringRGB(status)}>{(f.online ? "ONLINE" : "EM PARTIDA")}</color>   {f.rank}",
                    16, theme.dimText, TextAnchor.LowerLeft, theme, true);
                string friend = f.name;
                NeonButton add = UiKit.IconButton(row, "Convidar", theme.Icon("plus"), 46f, theme, theme.accent,
                    () => Toast($"Convite enviado para {friend}. (O online chega numa próxima versão.)"));
                UiKit.Place(add, new Vector2(1f, 0.5f), new Vector2(-8f, 0f));
            }
            NeonButton recruit = UiKit.Button(friends, "Recrutar", "RECRUTAR", new Vector2(205f, 58f), theme, theme.accent,
                () => Toast("Recrutar: chame amigos para o esquadrão (online em breve)."), 22);
            UiKit.Place(recruit, new Vector2(0f, 0f), new Vector2(15f, 14f));
            NeonButton all = UiKit.Button(friends, "TodosAmigos", "AMIGOS", new Vector2(205f, 58f), theme, theme.accent,
                () => Toast("Lista de amigos: online em breve."), 22);
            UiKit.Place(all, new Vector2(1f, 0f), new Vector2(-15f, 14f));

            // Eventos (direita, em cima).
            Banner(lobby, "Temporada", "TEMPORADA 1", "ÓRBITA ZERO  ·  termina em 12d", theme.accent, new Vector2(-36f, -130f),
                () => ShowPage(Page.Season));
            Banner(lobby, "Passe", "PASSE ORBOBOTS", "Recompensas da temporada", theme.gravicoinColor, new Vector2(-36f, -260f),
                () => ShowPage(Page.Season));

            // Modo + JOGAR (direita, embaixo).
            RectTransform mode = UiKit.Rect(lobby, "Modo", new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(-36f, 190f), new Vector2(560f, 100f));
            UiKit.Panel(mode, theme, theme.accent, true);
            Image modeIcon = UiKit.Icon(mode, "Icone", theme.Icon("multiplayer"), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                new Vector2(50f, 0f), new Vector2(56f, 56f));
            modeIcon.color = theme.accent;
            modeName = UiKit.Title(UiKit.Rect(mode, "Nome", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f),
                new Vector2(96f, -14f), new Vector2(-110f, 40f)), "Texto", "", 26, Color.white, TextAnchor.UpperLeft, theme, theme.accent);
            modeInfo = UiKit.Label(UiKit.Rect(mode, "Info", new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 0f),
                new Vector2(98f, 12f), new Vector2(-110f, 30f)), "Texto", "", 18, theme.dimText, TextAnchor.LowerLeft, theme, true);

            // Escolha do modo (em cima do card): campo de treino ou partida 3 contra 3.
            modeTraining = UiKit.Button(lobby, "Modo_Treino", "TREINO", new Vector2(272f, 54f), theme, theme.accent,
                () => SetMode(GameSession.GameMode.Treino), 24);
            UiKit.Place(modeTraining, new Vector2(1f, 0f), new Vector2(-324f, 302f));
            modeMatch = UiKit.Button(lobby, "Modo_3v3", "3 CONTRA 3", new Vector2(272f, 54f), theme, theme.accent,
                () => SetMode(GameSession.GameMode.Arena3v3), 24);
            UiKit.Place(modeMatch, new Vector2(1f, 0f), new Vector2(-36f, 302f));
            SetMode(GameSession.Mode, false);

            playButton = UiKit.Button(lobby, "Jogar", "JOGAR", new Vector2(560f, 130f), theme, theme.accent, TogglePlay, 56);
            playButton.Primary = true;
            UiKit.Place(playButton, new Vector2(1f, 0f), new Vector2(-36f, 40f));
            if (theme.fontTitle != null) playButton.Label.font = theme.fontTitle;
            playStatus = UiKit.Label(UiKit.Rect(playButton.transform, "Status", new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 8f), new Vector2(-40f, 26f)), "Texto", "", 18, Color.white, TextAnchor.LowerCenter, theme, true);
            playButton.Label.gameObject.AddComponent<UiPulse>().min = 0.75f;

            // Nome do jogo (discreto, embaixo no centro).
            UiKit.Title(UiKit.Rect(lobby, "Logo", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -30f), new Vector2(480f, 70f)), "Texto", gameTitle, 54, Color.white, TextAnchor.UpperCenter, theme, theme.accent);
        }

        private void Banner(RectTransform parent, string name, string title, string sub, Color color, Vector2 position, Action onClick)
        {
            NeonButton b = UiKit.Button(parent, name, "", new Vector2(460f, 112f), theme, color, onClick);
            UiKit.Place(b, new Vector2(1f, 1f), position);
            UiKit.LaserLine(b.transform, "Faixa", new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(10f, 0f), new Vector2(5f, -24f), color, 1.2f);
            UiKit.Title(UiKit.Rect(b.transform, "Titulo", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f),
                new Vector2(30f, -16f), new Vector2(-50f, 44f)), "Texto", title, 30, Color.white, TextAnchor.UpperLeft, theme, color);
            UiKit.Label(UiKit.Rect(b.transform, "Sub", new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 0f),
                new Vector2(32f, 14f), new Vector2(-50f, 30f)), "Texto", sub, 18, theme.dimText, TextAnchor.LowerLeft, theme, true);
        }

        private void BuildCenterTags()
        {
            nickTag = UiKit.Rect(root, "NickPersonagem", Vector2.zero, Vector2.zero, new Vector2(0.5f, 0f), Vector2.zero, new Vector2(360f, 50f));
            UiKit.Panel(nickTag, theme, theme.accent, false, new Color(0.02f, 0.04f, 0.09f, 0.75f));
            nickTagText = UiKit.Title(nickTag, "Texto", GameSession.Nickname, 26, Color.white, TextAnchor.MiddleCenter, theme, theme.accent);

            if (invitePoints == null) return;
            foreach (Transform point in invitePoints)
            {
                if (point == null) continue;
                NeonButton invite = UiKit.Button(root, "Convidar", "", new Vector2(180f, 150f), theme, theme.dimText,
                    () => Toast("Convidar amigos para o esquadrão: online em breve."));
                var rt = (RectTransform)invite.transform;
                rt.anchorMin = rt.anchorMax = Vector2.zero;
                Image plus = UiKit.Icon(rt, "Mais", theme.Icon("plus"), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 16f), new Vector2(64f, 64f));
                plus.color = theme.textColor;
                invite.Label.text = "CONVIDAR";
                invite.Label.fontSize = 20;
                invite.Label.alignment = TextAnchor.LowerCenter;
                invite.Label.rectTransform.offsetMin = new Vector2(0f, 14f);
                invite.GetComponent<Image>().color = new Color(theme.panelColor.r, theme.panelColor.g, theme.panelColor.b, 0.35f);
                inviteTags.Add(rt);
            }
        }

        private void UpdateCenterTags()
        {
            Camera cam = Camera.main;
            bool lobby = page == Page.Lobby && !settings.IsOpen && !StaticBackground;
            nickTag.gameObject.SetActive(lobby && preview != null && cam != null);
            float scale = canvas.scaleFactor > 0f ? canvas.scaleFactor : 1f;
            if (nickTag.gameObject.activeSelf)
            {
                Vector3 p = cam.WorldToScreenPoint(preview.HeadPoint);
                nickTag.anchoredPosition = new Vector2(p.x, p.y) / scale;
            }
            for (int i = 0; i < inviteTags.Count; i++)
            {
                bool show = lobby && cam != null && invitePoints[i] != null;
                inviteTags[i].gameObject.SetActive(show);
                if (!show) continue;
                Vector3 p = cam.WorldToScreenPoint(invitePoints[i].position + Vector3.up * 1.1f);
                inviteTags[i].anchoredPosition = new Vector2(p.x, p.y) / scale;
            }
        }

        // ===================== Jogar =====================

        private Text modeName, modeInfo;
        private NeonButton modeTraining, modeMatch;

        private void SetMode(GameSession.GameMode mode, bool sound = true)
        {
            if (searching) CancelSearch();
            GameSession.Mode = mode;
            bool training = mode == GameSession.GameMode.Treino;
            modeTraining.Selected = training;
            modeMatch.Selected = !training;
            modeName.text = training ? "CAMPO DE TREINO" : "ARENA 3 CONTRA 3";
            modeInfo.text = training
                ? "Bots que atiram e usam sabre  ·  F5 liga/desliga"
                : "Humanos x Não-Humanos  ·  Estação Órbita";
            if (sound) UiKit.Play(theme.click);
        }

        private void TogglePlay()
        {
            // Treino: entra direto (sem procurar partida).
            if (GameSession.Mode == GameSession.GameMode.Treino) { StartGame(); return; }
            if (searching) { CancelSearch(); return; }
            searching = true;
            searchTime = 0f;
            playButton.Label.text = "PROCURANDO...";
            UiKit.Play(theme.confirm);
        }

        private void CancelSearch()
        {
            searching = false;
            playButton.Label.text = "JOGAR";
            playStatus.text = "";
        }

        private void UpdateSearch()
        {
            if (!searching) return;
            searchTime += Time.unscaledDeltaTime;
            int found = Mathf.Min(6, 1 + Mathf.FloorToInt(searchTime * 2.2f));
            playStatus.text = $"{found}/6 jogadores  ·  clique para cancelar";
            if (searchTime >= 2.6f)
            {
                searching = false;
                StartGame();
            }
        }

        private void StartGame()
        {
            GameSession.Primary = primary;
            GameSession.Secondary = secondary;
            GameSession.Gadget = gadget;
            GameSession.FromMenu = true;
            UiKit.Play(theme.confirm, 0.8f);
            loading.SetActive(true);
            string scene = GameSession.ArenaScene;
            if (GameSession.Mode == GameSession.GameMode.Arena3v3)
            {
                if (Application.CanStreamedLevelBeLoaded(GameSession.MapScene)) scene = GameSession.MapScene;
                else Toast("Mapa 3 contra 3 em construção: abrindo o campo de treino.");
            }
            SceneManager.LoadSceneAsync(scene);
        }

        // ===================== Temporada =====================

        private void BuildSeason()
        {
            RectTransform season = NewPage(Page.Season);
            UiKit.Title(UiKit.Rect(season, "Titulo", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(60f, -150f), new Vector2(1200f, 80f)), "Texto", "TEMPORADA 1  ·  ÓRBITA ZERO", 56, Color.white,
                TextAnchor.UpperLeft, theme, theme.accent);
            UiKit.Label(UiKit.Rect(season, "Sub", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(62f, -235f), new Vector2(1200f, 40f)), "Texto",
                "Jogue partidas para subir de nível e liberar recompensas. (As partidas ainda não contam: em breve.)",
                22, theme.dimText, TextAnchor.UpperLeft, theme, true);
            for (int i = 0; i < 10; i++)
            {
                RectTransform tier = UiKit.Rect(season, "Nivel_" + (i + 1), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                    new Vector2(60f + i * 178f, 0f), new Vector2(166f, 220f));
                bool premium = i % 3 == 2;
                Color c = premium ? theme.gravicoinColor : theme.accent;
                UiKit.Panel(tier, theme, c, true);
                UiKit.Title(UiKit.Rect(tier, "Num", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
                    new Vector2(0f, -12f), new Vector2(0f, 40f)), "Texto", $"NV {i + 1}", 26, Color.white, TextAnchor.UpperCenter, theme, c);
                Image icon = UiKit.Icon(tier, "Icone", theme.Icon(premium ? "diamond" : i == 9 ? "star" : "coin"),
                    new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(70f, 70f));
                icon.color = c;
                UiKit.Label(UiKit.Rect(tier, "Premio", new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f),
                    new Vector2(0f, 14f), new Vector2(-10f, 40f)), "Texto", premium ? $"{(i + 1) * 10} GRAVI" : i == 9 ? "SKIN" : $"{(i + 1) * 100} ORBO",
                    18, theme.textColor, TextAnchor.LowerCenter, theme, true);
                if (i > 0) UiKit.Icon(tier, "Cadeado", theme.Icon("locked"), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-20f, -20f), new Vector2(26f, 26f));
            }
        }

        // ===================== Agentes =====================

        private void BuildAgents()
        {
            RectTransform agents = NewPage(Page.Agents);
            UiKit.Title(UiKit.Rect(agents, "Titulo", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(40f, -140f), new Vector2(700f, 70f)), "Texto", "AGENTES", 52, Color.white, TextAnchor.UpperLeft, theme, theme.accent);

            teamHumans = UiKit.Button(agents, "Humanos", "HUMANOS", new Vector2(250f, 60f), theme, theme.humanColor,
                () => { viewTeam = Team.Humanos; viewIndex = GameSession.HumanCharacter; viewSkin = GameSession.HumanSkin; RefreshAgents(); }, 22);
            UiKit.Place(teamHumans, new Vector2(0f, 1f), new Vector2(40f, -215f));
            teamNonHumans = UiKit.Button(agents, "NaoHumanos", "NÃO-HUMANOS", new Vector2(250f, 60f), theme, theme.nonHumanColor,
                () => { viewTeam = Team.NaoHumanos; viewIndex = GameSession.NonHumanCharacter; viewSkin = 0; RefreshAgents(); }, 22);
            UiKit.Place(teamNonHumans, new Vector2(0f, 1f), new Vector2(300f, -215f));

            agentList = UiKit.Rect(agents, "Lista", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(40f, -295f), new Vector2(520f, 400f));

            RectTransform info = UiKit.Rect(agents, "Info", new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-36f, -150f), new Vector2(520f, 520f));
            UiKit.Panel(info, theme, theme.accent, true);
            agentName = UiKit.Title(UiKit.Rect(info, "Nome", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f),
                new Vector2(30f, -24f), new Vector2(-60f, 60f)), "Texto", "", 42, Color.white, TextAnchor.UpperLeft, theme, theme.accent);
            agentDescription = UiKit.Label(UiKit.Rect(info, "Descricao", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f),
                new Vector2(30f, -96f), new Vector2(-60f, 150f)), "Texto", "", 22, theme.textColor, TextAnchor.UpperLeft, theme, true);

            skinRow = UiKit.Rect(info, "Skin", new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 120f), new Vector2(-40f, 56f));
            NeonButton prev = UiKit.Button(skinRow, "Anterior", "◄", new Vector2(64f, 52f), theme, theme.accent, () => ChangeSkin(-1), 24);
            UiKit.Place(prev, new Vector2(0f, 0.5f), new Vector2(0f, 0f));
            NeonButton next = UiKit.Button(skinRow, "Proxima", "►", new Vector2(64f, 52f), theme, theme.accent, () => ChangeSkin(1), 24);
            UiKit.Place(next, new Vector2(1f, 0.5f), new Vector2(0f, 0f));
            skinText = UiKit.Label(UiKit.Rect(skinRow, "Nome", Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero,
                new Vector2(-150f, 0f)), "Texto", "", 22, theme.textColor, TextAnchor.MiddleCenter, theme);

            agentAction = UiKit.Button(info, "Acao", "SELECIONAR", new Vector2(460f, 76f), theme, theme.accent, AgentAction, 28);
            agentAction.Primary = true;
            UiKit.Place(agentAction, new Vector2(0.5f, 0f), new Vector2(0f, 26f));
        }

        private MenuCatalog.CharacterEntry[] ViewList => catalog != null ? catalog.ForTeam(viewTeam) : Array.Empty<MenuCatalog.CharacterEntry>();

        private void RefreshAgents()
        {
            foreach (NeonButton b in agentButtons) if (b != null) Destroy(b.gameObject);
            agentButtons.Clear();
            MenuCatalog.CharacterEntry[] list = ViewList;
            if (list.Length == 0) return;
            viewIndex = Mathf.Clamp(viewIndex, 0, list.Length - 1);
            Color color = theme.TeamColor(viewTeam);
            teamHumans.Selected = viewTeam == Team.Humanos;
            teamNonHumans.Selected = viewTeam == Team.NaoHumanos;

            int selected = viewTeam == Team.Humanos ? GameSession.HumanCharacter : GameSession.NonHumanCharacter;
            for (int i = 0; i < list.Length; i++)
            {
                int index = i;
                MenuCatalog.CharacterEntry e = list[i];
                bool owned = e.price <= 0 || GameSession.Owns(e.ItemId);
                string label = e.name.ToUpperInvariant() + (GameSession.Team == viewTeam && i == selected ? "  ✔" : "");
                NeonButton b = UiKit.Button(agentList, "Agente_" + i, label, new Vector2(250f, 74f), theme, color,
                    () => { viewIndex = index; viewSkin = 0; UiKit.Play(theme.click); RefreshAgents(); }, 20);
                UiKit.Place(b, new Vector2(0f, 1f), new Vector2((i % 2) * 265f, -(i / 2) * 88f));
                b.Selected = i == viewIndex;
                if (!owned)
                {
                    Image lockIcon = UiKit.Icon(b.transform, "Cadeado", theme.Icon("locked"), new Vector2(1f, 1f), new Vector2(1f, 1f),
                        new Vector2(-16f, -16f), new Vector2(22f, 22f));
                    lockIcon.color = theme.dimText;
                }
                agentButtons.Add(b);
            }

            MenuCatalog.CharacterEntry entry = list[viewIndex];
            agentName.text = entry.name.ToUpperInvariant();
            agentDescription.text = entry.description;

            CharacterDefinition def = entry.rosterIndex >= 0 && catalog.roster != null ? catalog.roster.Get(entry.rosterIndex) : null;
            bool skins = def != null && def.SkinCount > 1;
            skinRow.gameObject.SetActive(skins);
            if (skins)
            {
                viewSkin = Mathf.Clamp(viewSkin, 0, def.SkinCount - 1);
                CharacterSkin s = def.GetSkin(viewSkin);
                bool skinOwned = GameSession.Owns(entry.SkinId(viewSkin));
                skinText.text = $"{(s != null ? s.displayName : "Skin " + (viewSkin + 1)).ToUpperInvariant()}  {viewSkin + 1}/{def.SkinCount}" +
                                (skinOwned ? "" : $"\n<size=16>{entry.skinPrice} ORBOCOIN</size>");
            }
            else viewSkin = 0;

            RefreshAgentAction();
            if (preview != null) preview.Show(entry, viewSkin);
        }

        private void RefreshAgentAction()
        {
            MenuCatalog.CharacterEntry[] list = ViewList;
            if (list.Length == 0) return;
            MenuCatalog.CharacterEntry entry = list[viewIndex];
            bool owned = entry.price <= 0 || GameSession.Owns(entry.ItemId);
            bool skinOwned = GameSession.Owns(entry.SkinId(viewSkin));
            Color color = theme.TeamColor(viewTeam);
            if (!owned)
            {
                agentAction.Label.text = $"COMPRAR  {entry.price} {(entry.premium ? "GRAVICOIN" : "ORBOCOIN")}";
                agentAction.SetGlow(entry.premium ? theme.gravicoinColor : theme.orbocoinColor);
            }
            else if (!skinOwned)
            {
                agentAction.Label.text = $"COMPRAR SKIN  {entry.skinPrice} ORBOCOIN";
                agentAction.SetGlow(theme.orbocoinColor);
            }
            else
            {
                bool current = GameSession.Team == viewTeam &&
                               (viewTeam == Team.Humanos ? GameSession.HumanCharacter == viewIndex && GameSession.HumanSkin == viewSkin
                                   : GameSession.NonHumanCharacter == viewIndex);
                agentAction.Label.text = current ? "SELECIONADO ✔" : "SELECIONAR";
                agentAction.SetGlow(color);
            }
        }

        private void AgentAction()
        {
            MenuCatalog.CharacterEntry entry = ViewList[viewIndex];
            bool owned = entry.price <= 0 || GameSession.Owns(entry.ItemId);
            if (!owned)
            {
                if (GameSession.Buy(entry.ItemId, entry.price, entry.premium)) { Toast($"{entry.name} liberado!"); UiKit.Play(theme.confirm); }
                else Toast($"{(entry.premium ? "Gravicoin" : "Orbocoin")} insuficiente.");
            }
            else if (!GameSession.Owns(entry.SkinId(viewSkin)))
            {
                if (GameSession.Buy(entry.SkinId(viewSkin), entry.skinPrice, false)) { Toast("Skin liberada!"); UiKit.Play(theme.confirm); }
                else Toast("Orbocoin insuficiente.");
            }
            else
            {
                GameSession.Team = viewTeam;
                if (viewTeam == Team.Humanos) { GameSession.HumanCharacter = viewIndex; GameSession.HumanSkin = viewSkin; }
                else GameSession.NonHumanCharacter = viewIndex;
                UiKit.Play(theme.confirm);
                Toast($"{entry.name} selecionado.");
            }
            RefreshTop();
            RefreshAgents();
        }

        private void ChangeSkin(int step)
        {
            MenuCatalog.CharacterEntry entry = ViewList[viewIndex];
            CharacterDefinition def = entry.rosterIndex >= 0 ? catalog.roster.Get(entry.rosterIndex) : null;
            if (def == null || def.SkinCount == 0) return;
            viewSkin = ((viewSkin + step) % def.SkinCount + def.SkinCount) % def.SkinCount;
            RefreshAgents();
        }

        // ===================== Arsenal =====================

        private void BuildArsenal()
        {
            RectTransform arsenal = NewPage(Page.Arsenal);
            UiKit.Title(UiKit.Rect(arsenal, "Titulo", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(40f, -140f), new Vector2(700f, 70f)), "Texto", "ARSENAL", 52, Color.white, TextAnchor.UpperLeft, theme, theme.accent);
            RectTransform column = UiKit.Rect(arsenal, "Itens", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(40f, -220f), new Vector2(760f, 700f));
            float y = 0f;
            y = ItemSection(column, "PRIMÁRIA", "Weapon1", LoadoutCategory.Primary, catalog != null ? catalog.primaries : null, y);
            y = ItemSection(column, "SECUNDÁRIA", "Weapon2", LoadoutCategory.Secondary, catalog != null ? catalog.secondaries : null, y);
            y = ItemSection(column, "GADGET", "Gadget", LoadoutCategory.Gadget, catalog != null ? catalog.gadgets : null, y);
            var fixedNames = new List<string>();
            if (catalog != null) foreach (WeaponConfig c in catalog.fixedItems) if (c != null) fixedNames.Add(c.displayName);
            UiKit.Label(UiKit.Rect(column, "Fixos", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f),
                new Vector2(0f, y - 6f), new Vector2(0f, 40f)), "Texto", "SEMPRE COM VOCÊ:  " + string.Join("  ·  ", fixedNames),
                18, theme.dimText, TextAnchor.UpperLeft, theme, true);

            RectTransform detail = UiKit.Rect(arsenal, "Detalhes", new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-36f, -150f), new Vector2(540f, 640f));
            UiKit.Panel(detail, theme, theme.accent, true);
            detailIcon = UiKit.Icon(detail, "Icone", null, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -120f), new Vector2(440f, 190f));
            detailName = UiKit.Title(UiKit.Rect(detail, "Nome", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f),
                new Vector2(30f, -230f), new Vector2(-60f, 56f)), "Texto", "", 36, Color.white, TextAnchor.UpperLeft, theme, theme.accent);
            detailDescription = UiKit.Label(UiKit.Rect(detail, "Descricao", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f),
                new Vector2(30f, -290f), new Vector2(-60f, 80f)), "Texto", "", 20, theme.textColor, TextAnchor.UpperLeft, theme, true);
            string[] stats = { "DANO", "CADÊNCIA", "ALCANCE", "MOBILIDADE" };
            for (int i = 0; i < stats.Length; i++)
            {
                float sy = -390f - i * 46f;
                Text label = UiKit.Label(UiKit.Rect(detail, "Stat_" + i, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Vector2(30f, sy), new Vector2(190f, 34f)), "Texto", stats[i], 18, theme.dimText, TextAnchor.MiddleLeft, theme, true);
                Image fill = UiKit.Bar(detail, "Barra_" + i, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f),
                    new Vector2(220f, sy - 6f), new Vector2(-250f, 22f), theme, theme.accent, out _);
                statBars.Add((label, fill));
            }
            detailNumbers = UiKit.Label(UiKit.Rect(detail, "Numeros", new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 0f),
                new Vector2(30f, 24f), new Vector2(-60f, 40f)), "Texto", "", 18, theme.textColor, TextAnchor.LowerLeft, theme, true);
        }

        private float ItemSection(RectTransform column, string title, string keyId, LoadoutCategory category, WeaponConfig[] items, float y)
        {
            RectTransform header = UiKit.Rect(column, "Secao_" + title, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f),
                new Vector2(0f, y), new Vector2(0f, 36f));
            UiKit.Label(header, "Texto", title, 24, theme.textColor, TextAnchor.MiddleLeft, theme);
            Sprite key = theme.Key(KeyBindings.IconName(KeyBindings.Path(keyId)));
            UiKit.Icon(header, "Tecla", key, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(title.Length * 17f + 40f, 0f), new Vector2(36f, 36f));
            y -= 44f;
            if (items == null) return y;
            const float w = 142f, h = 104f, gap = 10f;
            const int perRow = 5;
            for (int i = 0; i < items.Length; i++)
            {
                WeaponConfig cfg = items[i];
                if (cfg == null) continue;
                NeonButton b = UiKit.Button(column, "Item_" + cfg.name, "", new Vector2(w, h), theme, theme.accent, () => SelectItem(category, cfg));
                UiKit.Place(b, new Vector2(0f, 1f), new Vector2((i % perRow) * (w + gap), y - (i / perRow) * (h + gap)));
                UiKit.Icon(b.transform, "Icone", cfg.icon, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -38f), new Vector2(122f, 58f));
                b.Label.text = cfg.displayName.ToUpperInvariant();
                b.Label.fontSize = 13;
                b.Label.alignment = cfg.icon != null ? TextAnchor.LowerCenter : TextAnchor.MiddleCenter;
                b.Label.rectTransform.offsetMin = new Vector2(6f, 8f);
                b.Label.rectTransform.offsetMax = new Vector2(-6f, -6f);
                itemButtons.Add((b, cfg, category));
            }
            int rows = Mathf.Max(1, (items.Length + perRow - 1) / perRow);
            return y - rows * (h + gap) - 18f;
        }

        private static int Slot(WeaponConfig cfg) => cfg != null ? (int)cfg.slot : -1;

        private int Chosen(LoadoutCategory c) => c == LoadoutCategory.Primary ? primary : c == LoadoutCategory.Secondary ? secondary : gadget;

        private WeaponConfig[] Items(LoadoutCategory c) => catalog == null ? Array.Empty<WeaponConfig>()
            : c == LoadoutCategory.Primary ? catalog.primaries : c == LoadoutCategory.Secondary ? catalog.secondaries : catalog.gadgets;

        private void SelectItem(LoadoutCategory category, WeaponConfig cfg)
        {
            int slot = Slot(cfg);
            if (category == LoadoutCategory.Primary) GameSession.Primary = primary = slot;
            else if (category == LoadoutCategory.Secondary) GameSession.Secondary = secondary = slot;
            else GameSession.Gadget = gadget = slot;
            UiKit.Play(theme.click);
            RefreshLoadout(cfg);
        }

        private void RefreshLoadout(WeaponConfig focus = null)
        {
            foreach (LoadoutCategory category in new[] { LoadoutCategory.Primary, LoadoutCategory.Secondary, LoadoutCategory.Gadget })
            {
                WeaponConfig[] items = Items(category);
                bool ok = false;
                foreach (WeaponConfig c in items) if (c != null && Slot(c) == Chosen(category)) ok = true;
                if (!ok && items.Length > 0)
                {
                    int first = Slot(items[0]);
                    if (category == LoadoutCategory.Primary) primary = first;
                    else if (category == LoadoutCategory.Secondary) secondary = first;
                    else gadget = first;
                }
            }
            foreach (var item in itemButtons)
            {
                item.button.SetGlow(TeamColor);
                item.button.Selected = Slot(item.config) == Chosen(item.category);
            }
            if (focus == null)
                foreach (var item in itemButtons)
                    if (item.category == LoadoutCategory.Primary && item.button.Selected) focus = item.config;
            ShowDetails(focus);
        }

        private void ShowDetails(WeaponConfig cfg)
        {
            if (cfg == null) return;
            detailIcon.sprite = cfg.icon;
            detailIcon.enabled = cfg.icon != null;
            detailName.text = cfg.displayName.ToUpperInvariant();
            detailDescription.text = cfg.description;
            bool gun = cfg.kind == WeaponKind.Hitscan;
            float perShot = cfg.damage * Mathf.Max(1, cfg.pellets);
            float[] values = gun
                ? new[] { Mathf.Clamp01(perShot / 100f), Mathf.Clamp01(Mathf.Log(1f + cfg.fireRate) / Mathf.Log(21f)),
                    Mathf.Clamp01(cfg.range / 250f), Mathf.Clamp01((cfg.moveSpeedMultiplier - 0.8f) / 0.35f) }
                : new[] { Mathf.Clamp01(cfg.maxDamage / 100f), 0f, Mathf.Clamp01(cfg.effectRadius / 9f), 1f };
            for (int i = 0; i < statBars.Count; i++)
            {
                statBars[i].fill.fillAmount = values[i];
                statBars[i].fill.color = TeamColor;
            }
            statBars[1].label.text = gun ? "CADÊNCIA" : "—";
            statBars[2].label.text = gun ? "ALCANCE" : "ÁREA";
            detailNumbers.text = gun
                ? $"Dano {perShot:0}{(cfg.pellets > 1 ? $" ({cfg.pellets}×{cfg.damage:0})" : "")}  ·  {cfg.fireRate:0.#} tiros/s  ·  Pente {cfg.magazineSize}"
                : cfg.throwableType == ThrowableType.Frag ? $"Dano até {cfg.maxDamage:0}  ·  Raio {cfg.effectRadius:0.#} m"
                : cfg.throwableType == ThrowableType.Flash ? $"Cega até {cfg.flashMaxBlindTime:0.#} s"
                : $"Nuvem de {cfg.effectRadius * 2f:0} m  ·  {cfg.smokeDuration:0} s";
        }

        // ===================== Loja =====================

        private void BuildShop()
        {
            RectTransform shop = NewPage(Page.Shop);
            UiKit.Title(UiKit.Rect(shop, "Titulo", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(40f, -140f), new Vector2(700f, 70f)), "Texto", "LOJA", 52, Color.white, TextAnchor.UpperLeft, theme, theme.accent);
            shopGrid = UiKit.Rect(shop, "Itens", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(40f, -220f), new Vector2(760f, 640f));

            RectTransform detail = UiKit.Rect(shop, "Detalhes", new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-36f, -150f), new Vector2(520f, 420f));
            UiKit.Panel(detail, theme, theme.orbocoinColor, true);
            shopType = UiKit.Label(UiKit.Rect(detail, "Tipo", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f),
                new Vector2(30f, -24f), new Vector2(-60f, 30f)), "Texto", "", 20, theme.dimText, TextAnchor.UpperLeft, theme, true);
            shopName = UiKit.Title(UiKit.Rect(detail, "Nome", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f),
                new Vector2(30f, -60f), new Vector2(-60f, 60f)), "Texto", "", 38, Color.white, TextAnchor.UpperLeft, theme, theme.accent);
            shopPrice = UiKit.Label(UiKit.Rect(detail, "Preco", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f),
                new Vector2(30f, -140f), new Vector2(-60f, 50f)), "Texto", "", 30, Color.white, TextAnchor.UpperLeft, theme);
            shopBuy = UiKit.Button(detail, "Comprar", "COMPRAR", new Vector2(460f, 80f), theme, theme.orbocoinColor, BuyShopItem, 30);
            shopBuy.Primary = true;
            UiKit.Place(shopBuy, new Vector2(0.5f, 0f), new Vector2(0f, 30f));

            NeonButton gift = UiKit.Button(shop, "Teste", "+500 ORBOCOIN (TESTE)", new Vector2(520f, 64f), theme, theme.dimText,
                () => { GameSession.Orbocoin += 500; RefreshTop(); RefreshShop(); }, 20);
            UiKit.Place(gift, new Vector2(1f, 1f), new Vector2(-36f, -590f));
        }

        private List<ShopItem> ShopItems()
        {
            var items = new List<ShopItem>();
            if (catalog == null) return items;
            foreach (Team t in new[] { Team.Humanos, Team.NaoHumanos })
            {
                MenuCatalog.CharacterEntry[] list = catalog.ForTeam(t);
                for (int i = 0; i < list.Length; i++)
                {
                    MenuCatalog.CharacterEntry e = list[i];
                    if (e.price > 0)
                        items.Add(new ShopItem { id = e.ItemId, name = e.name, type = "AGENTE  ·  " + (t == Team.Humanos ? "HUMANOS" : "NÃO-HUMANOS"),
                            price = e.price, premium = e.premium, team = t, entry = i, skin = 0 });
                    CharacterDefinition def = e.rosterIndex >= 0 && catalog.roster != null ? catalog.roster.Get(e.rosterIndex) : null;
                    if (def == null) continue;
                    for (int s = 1; s < def.SkinCount; s++)
                    {
                        CharacterSkin skin = def.GetSkin(s);
                        items.Add(new ShopItem { id = e.SkinId(s), name = $"{e.name}: {(skin != null ? skin.displayName : "Skin " + (s + 1))}",
                            type = "SKIN", price = e.skinPrice, premium = false, team = t, entry = i, skin = s });
                    }
                }
            }
            return items;
        }

        private void RefreshShop()
        {
            foreach (var b in shopButtons) if (b.button != null) Destroy(b.button.gameObject);
            shopButtons.Clear();
            List<ShopItem> items = ShopItems();
            const float w = 245f, h = 92f, gap = 12f;
            for (int i = 0; i < items.Count; i++)
            {
                ShopItem item = items[i];
                bool owned = GameSession.Owns(item.id);
                Color c = owned ? theme.dimText : item.premium ? theme.gravicoinColor : theme.orbocoinColor;
                NeonButton b = UiKit.Button(shopGrid, "Item_" + i, "", new Vector2(w, h), theme, c, () => SelectShop(item));
                UiKit.Place(b, new Vector2(0f, 1f), new Vector2((i % 3) * (w + gap), -(i / 3) * (h + gap)));
                b.Label.text = $"{item.name.ToUpperInvariant()}\n<size=15><color=#{ColorUtility.ToHtmlStringRGB(c)}>" +
                               (owned ? "ADQUIRIDO" : $"{item.price} {(item.premium ? "GRAVICOIN" : "ORBOCOIN")}") + "</color></size>";
                b.Label.fontSize = 17;
                b.Selected = shopSelected != null && shopSelected.id == item.id;
                shopButtons.Add((b, item));
            }
            if (shopSelected == null && items.Count > 0) shopSelected = items[0];
            ShowShopItem();
        }

        private void SelectShop(ShopItem item)
        {
            shopSelected = item;
            UiKit.Play(theme.click);
            foreach (var b in shopButtons) b.button.Selected = b.item.id == item.id;
            ShowShopItem();
        }

        private void ShowShopItem()
        {
            if (shopSelected == null)
            {
                shopName.text = "TUDO LIBERADO";
                shopType.text = "";
                shopPrice.text = "";
                shopBuy.gameObject.SetActive(false);
                return;
            }
            bool owned = GameSession.Owns(shopSelected.id);
            shopType.text = shopSelected.type;
            shopName.text = shopSelected.name.ToUpperInvariant();
            Color c = shopSelected.premium ? theme.gravicoinColor : theme.orbocoinColor;
            shopPrice.text = owned ? "ADQUIRIDO ✔" : $"<color=#{ColorUtility.ToHtmlStringRGB(c)}>{shopSelected.price}</color>  {(shopSelected.premium ? "GRAVICOIN" : "ORBOCOIN")}";
            shopBuy.gameObject.SetActive(!owned);
            shopBuy.SetGlow(c);

            MenuCatalog.CharacterEntry[] list = catalog.ForTeam(shopSelected.team);
            if (preview != null && shopSelected.entry < list.Length) preview.Show(list[shopSelected.entry], shopSelected.skin);
        }

        private void BuyShopItem()
        {
            if (shopSelected == null) return;
            if (GameSession.Buy(shopSelected.id, shopSelected.price, shopSelected.premium))
            {
                UiKit.Play(theme.confirm);
                Toast($"{shopSelected.name} adquirido!");
            }
            else Toast($"{(shopSelected.premium ? "Gravicoin" : "Orbocoin")} insuficiente.");
            RefreshTop();
            RefreshShop();
        }

        // ===================== Avisos e carregando =====================

        private void BuildToast()
        {
            RectTransform box = UiKit.Rect(canvas.transform, "Aviso", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -140f), new Vector2(820f, 64f));
            UiKit.Panel(box, theme, theme.accent, false, theme.panelDark);
            toastText = UiKit.Label(box, "Texto", "", 22, Color.white, TextAnchor.MiddleCenter, theme, true);
            box.gameObject.SetActive(false);
        }

        private void BuildLoading()
        {
            RectTransform rt = UiKit.Fill(canvas.transform, "Carregando");
            var image = rt.gameObject.AddComponent<Image>();
            image.color = new Color(0.01f, 0.02f, 0.05f, 0.94f);
            Text t = UiKit.Title(rt, "Texto", "ENTRANDO NA ARENA...", 52, Color.white, TextAnchor.MiddleCenter, theme, theme.accent);
            t.gameObject.AddComponent<UiPulse>().speed = 1.6f;
            loading = rt.gameObject;
            loading.SetActive(false);
        }
    }

    /// <summary>Aba de texto grande sem fundo (TEMPORADA · AGENTES · ...): acende com o mouse e quando está aberta.</summary>
    public sealed class GhostTab : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        private Text label;
        private Image underline;
        private UiTheme theme;
        private bool hover, selected;

        public bool Selected { get => selected; set { selected = value; Refresh(); } }

        public static GhostTab Create(Transform parent, string text, UiTheme theme, Action onClick)
        {
            var rt = UiKit.Rect(parent, "Aba_" + text, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(200f, 70f));
            var hit = rt.gameObject.AddComponent<Image>();
            hit.color = new Color(0f, 0f, 0f, 0f);
            var button = rt.gameObject.AddComponent<Button>();
            button.transition = Selectable.Transition.None;
            button.onClick.AddListener(() => { UiKit.Play(theme.click); onClick(); });
            var tab = rt.gameObject.AddComponent<GhostTab>();
            tab.theme = theme;
            tab.label = UiKit.Label(rt, "Texto", text, 34, theme.textColor, TextAnchor.MiddleCenter, theme);
            if (theme.fontTitle != null) tab.label.font = theme.fontTitle;
            tab.label.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.TextGlow(tab.label, theme.accent);
            rt.sizeDelta = new Vector2(tab.label.preferredWidth + 24f, 70f); // largura do texto (não quebra linha)
            var under = UiKit.Rect(rt, "Linha", new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), Vector2.zero, new Vector2(0f, 5f));
            tab.underline = under.gameObject.AddComponent<Image>();
            tab.underline.color = theme.accent;
            tab.underline.raycastTarget = false;
            tab.Refresh();
            return tab;
        }

        public void OnPointerEnter(PointerEventData e) { hover = true; Refresh(); if (theme != null) UiKit.Play(theme.hover, 0.25f); }
        public void OnPointerExit(PointerEventData e) { hover = false; Refresh(); }

        private void Refresh()
        {
            if (label == null) return;
            label.color = selected ? theme.accent : hover ? Color.white : new Color(0.86f, 0.89f, 0.95f);
            underline.gameObject.SetActive(selected || hover);
        }
    }

    /// <summary>Barra que funciona como slider: clicar/arrastar define o valor (0..1).</summary>
    public sealed class NeonSlider : MonoBehaviour, IPointerDownHandler, IDragHandler
    {
        private Image fill;
        private Action<float> changed;

        public void Setup(Image fillImage, Action<float> onChanged)
        {
            fill = fillImage;
            changed = onChanged;
        }

        public void OnPointerDown(PointerEventData eventData) => Set(eventData);
        public void OnDrag(PointerEventData eventData) => Set(eventData);

        private void Set(PointerEventData eventData)
        {
            var rt = (RectTransform)transform;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, eventData.position, eventData.pressEventCamera, out Vector2 local)) return;
            float v = Mathf.Clamp01(Mathf.InverseLerp(rt.rect.xMin, rt.rect.xMax, local.x));
            if (fill != null) fill.fillAmount = v;
            changed?.Invoke(v);
        }
    }
}
