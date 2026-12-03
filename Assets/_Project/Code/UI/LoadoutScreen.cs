using System.Collections.Generic;
using Rogue.GameModes;
using Rogue.Gameplay;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Rogue.UI
{
    /// <summary>
    /// PREPARAÇÃO (estilo FragPunk): abre sozinha antes da partida enquanto MatchState.LoadoutOpen (30 s no Knockout).
    /// Duas abas (TAB troca):
    /// - ARMAS: a escolhida em destaque (nome grande, ícone grande, tabela de balanceamento) e, embaixo, todas as armas
    ///   separadas por classe (submetralhadora, fuzil, feixe, escopeta, precisão · pistola · gadget).
    /// - AGENTE: estilo tela do Axon: nome grande, time/função, kit (sabre, kit médico, mina, gadget), descrição,
    ///   skins e o boneco 3D de verdade do jogador (câmera de retrato), com a lista de agentes embaixo.
    /// PRONTO (ou Enter) encerra a preparação antes do tempo. Depois vem a contagem 3, 2, 1 do modo.
    /// </summary>
    public sealed class LoadoutScreen : MonoBehaviour
    {
        private const float CardW = 170f, CardH = 96f, CardGap = 10f, GroupGap = 28f;

        private UiTheme theme;
        private PlayerWeapons weapons;
        private PlayerCharacter character;
        private RobotBodies robots;
        private Transform visualRoot;
        private float runSpeed = 7f;

        private Canvas canvas;
        private RectTransform weaponsPage, agentPage;
        private NeonButton tabWeapons, tabAgent;
        private Text timerText;
        private bool open;
        private bool agentTab;
        private int lastTick = -1;

        // ---- Armas ----
        private readonly List<(NeonButton button, int slot, LoadoutCategory category, Image keyBadge)> cards =
            new List<(NeonButton, int, LoadoutCategory, Image)>();
        private int focusSlot = -1;
        private Text heroName, heroClass, heroDescription, statNames, statValues;
        private Image heroIcon;
        private readonly List<(Text label, Image fill)> statBars = new List<(Text, Image)>();

        // ---- Agente ----
        private Text agentName, agentTeam, agentRole, agentDescription, kitNames;
        private readonly List<Image> kitIcons = new List<Image>();
        private RectTransform agentList, skinRow;
        private readonly List<NeonButton> agentButtons = new List<NeonButton>();
        private readonly List<NeonButton> skinButtons = new List<NeonButton>();
        private RawImage portrait;
        private Camera portraitCamera;
        private RenderTexture portraitTexture;
        private int portraitLayer = -1;
        private readonly Dictionary<Transform, int> savedLayers = new Dictionary<Transform, int>();
        private float nextLayerRefresh;
        private int savedMainMask;
        private Camera mainCamera;

        private Team Team => GameSession.Team;
        private Color TeamColor => theme.TeamColor(Team);

        public void Init(UiTheme uiTheme, PlayerWeapons playerWeapons)
        {
            theme = uiTheme != null ? uiTheme : ScriptableObject.CreateInstance<UiTheme>();
            weapons = playerWeapons;
        }

        private void Start()
        {
            if (theme == null) theme = ScriptableObject.CreateInstance<UiTheme>();
            if (weapons == null) weapons = FindAnyObjectByType<PlayerWeapons>();
            character = FindAnyObjectByType<PlayerCharacter>();
            robots = FindAnyObjectByType<RobotBodies>();
            var animator = FindAnyObjectByType<CharacterModelAnimator>();
            visualRoot = animator != null ? animator.transform : robots != null ? robots.transform : null;
            var motor = FindAnyObjectByType<PlayerMotor>();
            if (motor != null && motor.Config != null) runSpeed = motor.Config.runSpeed;

            canvas = UiKit.CreateCanvas("Preparacao", 40);
            Build();
            canvas.gameObject.SetActive(false);
        }

        private void OnDestroy()
        {
            SetPortraitActive(false);
            if (portraitTexture != null) portraitTexture.Release();
            if (canvas != null) Destroy(canvas.gameObject);
        }

        // ===================== Abrir, fechar, teclas =====================

        private void Update()
        {
            if (canvas == null || weapons == null) return;
            bool want = MatchState.Active && MatchState.LoadoutOpen;
            if (want != open) SetOpen(want);
            if (!open) return;
            if (!PlayerInputReader.MenuOpen) PlayerInputReader.SetMenuOpen(true); // outro menu fechou: mouse continua solto

            float left = MatchState.LoadoutTimeLeft;
            timerText.text = $"{Mathf.FloorToInt(left / 60f)}:{Mathf.FloorToInt(left % 60f):00}";
            int whole = Mathf.CeilToInt(left);
            if (whole <= 5 && whole != lastTick && left > 0f) { lastTick = whole; UiKit.Play(theme.click, 0.8f); }
            timerText.color = left <= 5f ? Color.Lerp(Color.white, theme.nonHumanColor, 0.5f + 0.5f * Mathf.Sin(Time.time * 8f))
                : Color.white;

            Keyboard keyboard = Keyboard.current;
            if (keyboard != null)
            {
                if (keyboard.tabKey.wasPressedThisFrame) ShowTab(!agentTab);
                if (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame) Ready();
            }
        }

        private void LateUpdate()
        {
            if (!open || !agentTab || portraitCamera == null || visualRoot == null) return;
            // Câmera de retrato: de frente para o boneco, corpo inteiro.
            Vector3 forward = visualRoot.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.01f) forward = Vector3.forward;
            forward.Normalize();
            Vector3 center = visualRoot.position + Vector3.up * 0.95f;
            portraitCamera.transform.position = center + forward * 4.6f + Vector3.up * 0.25f - Vector3.Cross(Vector3.up, forward) * 0.35f;
            portraitCamera.transform.LookAt(center);

            if (Time.unscaledTime >= nextLayerRefresh) ApplyPortraitLayer(); // modelo pode ter trocado (agente/skin)
        }

        private void SetOpen(bool value)
        {
            open = value;
            canvas.gameObject.SetActive(value);
            PlayerInputReader.SetMenuOpen(value);
            lastTick = -1;
            if (value)
            {
                focusSlot = weapons.GetChoice(LoadoutCategory.Primary);
                RefreshWeapons();
                RefreshAgent();
                ShowTab(false);
            }
            else SetPortraitActive(false);
        }

        private void Ready()
        {
            MatchState.LoadoutSkipRequested = true;
            UiKit.Play(theme.confirm, 0.8f);
        }

        private void ShowTab(bool agent)
        {
            agentTab = agent;
            weaponsPage.gameObject.SetActive(!agent);
            agentPage.gameObject.SetActive(agent);
            tabWeapons.Selected = !agent;
            tabAgent.Selected = agent;
            SetPortraitActive(agent);
            if (agent) RefreshAgent();
        }

        // ===================== Montagem =====================

        private Text Txt(Transform parent, string name, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size, string text,
            int fontSize, Color color, TextAnchor align, bool title = false)
        {
            RectTransform rt = UiKit.Rect(parent, name, anchor, anchor, pivot, pos, size);
            return title
                ? UiKit.Title(rt, "Texto", text, fontSize, color, align, theme, TeamColor)
                : UiKit.Label(rt, "Texto", text, fontSize, color, align, theme, true);
        }

        private void Build()
        {
            RectTransform root = UiKit.Fill(canvas.transform, "Fundo");
            var back = root.gameObject.AddComponent<Image>();
            back.color = new Color(theme.panelDark.r, theme.panelDark.g, theme.panelDark.b, 0.95f);

            // Faixa diagonal na cor do time (estilo das telas do FragPunk).
            RectTransform stripe = UiKit.Rect(root, "Faixa", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(260f, 40f), new Vector2(900f, 2600f));
            stripe.localRotation = Quaternion.Euler(0f, 0f, -18f);
            var stripeImage = stripe.gameObject.AddComponent<Image>();
            stripeImage.color = new Color(TeamColor.r, TeamColor.g, TeamColor.b, 0.10f);
            stripeImage.raycastTarget = false;

            // Topo: abas, modo, tempo e PRONTO.
            tabWeapons = UiKit.Button(root, "Aba_Armas", "ARMAS", new Vector2(230f, 58f), theme, TeamColor, () => ShowTab(false), 26);
            UiKit.Place(tabWeapons, new Vector2(0f, 1f), new Vector2(60f, -34f));
            tabAgent = UiKit.Button(root, "Aba_Agente", "AGENTE", new Vector2(230f, 58f), theme, TeamColor, () => ShowTab(true), 26);
            UiKit.Place(tabAgent, new Vector2(0f, 1f), new Vector2(304f, -34f));
            Txt(root, "Dica_Tab", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(552f, -46f), new Vector2(200f, 36f),
                "[TAB] troca", 18, theme.dimText, TextAnchor.MiddleLeft);

            Txt(root, "Modo", new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-560f, -26f), new Vector2(420f, 30f),
                "KNOCKOUT  ·  PREPARAÇÃO", 20, theme.dimText, TextAnchor.MiddleRight);
            timerText = Txt(root, "Tempo", new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-330f, -18f), new Vector2(200f, 70f),
                "0:30", 54, Color.white, TextAnchor.MiddleCenter, true);
            NeonButton ready = UiKit.Button(root, "Pronto", "PRONTO", new Vector2(240f, 62f), theme, theme.accent, Ready, 28);
            ready.Primary = true;
            UiKit.Place(ready, new Vector2(1f, 1f), new Vector2(-60f, -32f));
            Txt(root, "Dica_Pronto", new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-60f, -98f), new Vector2(240f, 24f),
                "[ENTER]", 16, theme.dimText, TextAnchor.MiddleCenter);

            weaponsPage = UiKit.Fill(root, "Pagina_Armas");
            agentPage = UiKit.Fill(root, "Pagina_Agente");
            BuildWeaponsPage();
            BuildAgentPage();
        }

        // ===================== Aba ARMAS =====================

        private static readonly (string name, WeaponSlot[] slots)[] Classes =
        {
            ("SUBMETRALHADORA", new[] { WeaponSlot.Primary }),
            ("FUZIL", new[] { WeaponSlot.PlasmaRifle }),
            ("FEIXE", new[] { WeaponSlot.BeamLaser }),
            ("ESCOPETA", new[] { WeaponSlot.Shotgun, WeaponSlot.PulseShotgun }),
            ("PRECISÃO", new[] { WeaponSlot.Sniper, WeaponSlot.IonCannon }),
            ("PISTOLA", new[] { WeaponSlot.Secondary, WeaponSlot.BlasterPistol }),
            ("GRANADAS", new[] { WeaponSlot.Frag, WeaponSlot.Flashbang, WeaponSlot.Smoke }),
        };

        private static string ClassOf(WeaponConfig cfg)
        {
            foreach (var c in Classes)
                foreach (WeaponSlot s in c.slots)
                    if (cfg.slot == s) return c.name;
            return "OUTRAS";
        }

        private static string CategoryName(LoadoutCategory c) =>
            c == LoadoutCategory.Primary ? "PRIMÁRIA" : c == LoadoutCategory.Secondary ? "SECUNDÁRIA" : "GADGET";

        private static string CategoryKey(LoadoutCategory c) =>
            c == LoadoutCategory.Primary ? "Weapon1" : c == LoadoutCategory.Secondary ? "Weapon2" : "Gadget";

        private void BuildWeaponsPage()
        {
            // Destaque: nome, classe, descrição (esquerda) · ícone grande (meio) · balanceamento (direita).
            heroName = Txt(weaponsPage, "Nome", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(60f, -120f), new Vector2(760f, 90f),
                "", 76, Color.white, TextAnchor.UpperLeft, true);
            heroClass = Txt(weaponsPage, "Classe", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(64f, -214f), new Vector2(760f, 32f),
                "", 22, TeamColor, TextAnchor.UpperLeft);
            heroDescription = Txt(weaponsPage, "Descricao", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(64f, -254f),
                new Vector2(560f, 110f), "", 21, theme.textColor, TextAnchor.UpperLeft);
            Txt(weaponsPage, "Fixos", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(64f, -372f), new Vector2(640f, 60f),
                $"SEMPRE COM VOCÊ:  [3] Sabre  ·  [4] Kit médico  ·  [E] Mina de impulso", 17, theme.dimText, TextAnchor.UpperLeft);

            heroIcon = UiKit.Icon(weaponsPage, "Icone", null, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(40f, -350f),
                new Vector2(600f, 260f));

            RectTransform stats = UiKit.Rect(weaponsPage, "Balanceamento", new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-50f, -130f), new Vector2(470f, 480f));
            UiKit.Panel(stats, theme, TeamColor, true, new Color(0.02f, 0.03f, 0.06f, 0.85f));
            Txt(stats, "Titulo", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(22f, -14f), new Vector2(420f, 30f),
                "BALANCEAMENTO", 20, TeamColor, TextAnchor.MiddleLeft);
            statNames = Txt(stats, "Nomes", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(22f, -54f), new Vector2(220f, 260f),
                "", 18, theme.dimText, TextAnchor.UpperLeft);
            statValues = Txt(stats, "Valores", new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-22f, -54f), new Vector2(240f, 260f),
                "", 18, Color.white, TextAnchor.UpperRight);
            string[] bars = { "DANO", "CADÊNCIA", "ALCANCE", "MOBILIDADE" };
            for (int i = 0; i < bars.Length; i++)
            {
                float y = -330f - i * 36f;
                Text label = Txt(stats, "Barra_Nome_" + i, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(22f, y), new Vector2(150f, 26f),
                    bars[i], 16, theme.dimText, TextAnchor.MiddleLeft);
                Image fill = UiKit.Bar(stats, "Barra_" + i, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f),
                    new Vector2(170f, y - 6f), new Vector2(-192f, 14f), theme, TeamColor, out _);
                statBars.Add((label, fill));
            }

            // Embaixo: todas as armas, separadas por classe (2 linhas por coluna, como no FragPunk).
            if (weapons == null) return;
            var groups = new List<(string name, LoadoutCategory category, List<int> slots)>();
            var options = new List<int>();
            foreach (LoadoutCategory category in new[] { LoadoutCategory.Primary, LoadoutCategory.Secondary, LoadoutCategory.Gadget })
            {
                weapons.GetOptions(category, options);
                var byClass = new List<(string, LoadoutCategory, List<int>)>();
                foreach (int slot in options)
                {
                    WeaponConfig cfg = weapons.GetSlot(slot).config;
                    string cls = ClassOf(cfg);
                    int index = byClass.FindIndex(g => g.Item1 == cls);
                    if (index < 0) { byClass.Add((cls, category, new List<int>())); index = byClass.Count - 1; }
                    byClass[index].Item3.Add(slot);
                }
                // Ordem fixa das classes (a da lista Classes).
                byClass.Sort((a, b) => ClassOrder(a.Item1).CompareTo(ClassOrder(b.Item1)));
                groups.AddRange(byClass);
            }

            const float areaTop = -640f; // a partir do topo da tela (1080)
            float x = 60f;
            LoadoutCategory? section = null;
            float sectionStart = x;
            for (int g = 0; g < groups.Count; g++)
            {
                var group = groups[g];
                if (section != group.category)
                {
                    if (section.HasValue) DrawSection(section.Value, sectionStart, x - GroupGap, areaTop);
                    section = group.category;
                    sectionStart = x;
                }
                int columns = Mathf.Max(1, (group.slots.Count + 1) / 2);
                float width = columns * CardW + (columns - 1) * CardGap;
                Txt(weaponsPage, "Classe_" + group.name, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(x, areaTop - 44f),
                    new Vector2(width, 24f), group.name, 15, theme.dimText, TextAnchor.MiddleLeft);
                for (int i = 0; i < group.slots.Count; i++)
                {
                    int slot = group.slots[i];
                    LoadoutCategory category = group.category;
                    WeaponConfig cfg = weapons.GetSlot(slot).config;
                    NeonButton card = UiKit.Button(weaponsPage, "Arma_" + cfg.name, "", new Vector2(CardW, CardH), theme, TeamColor,
                        () => PickWeapon(category, slot));
                    UiKit.Place(card, new Vector2(0f, 1f), new Vector2(x + (i / 2) * (CardW + CardGap), areaTop - 74f - (i % 2) * (CardH + CardGap)));
                    UiKit.Icon(card.transform, "Icone", cfg.icon, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -36f),
                        new Vector2(150f, 54f));
                    card.Label.text = cfg.displayName.ToUpperInvariant();
                    card.Label.fontSize = 13;
                    card.Label.alignment = TextAnchor.LowerCenter;
                    card.Label.rectTransform.offsetMin = new Vector2(6f, 6f);
                    card.Label.rectTransform.offsetMax = new Vector2(-6f, -6f);
                    Image badge = UiKit.Icon(card.transform, "Tecla", theme.Key(KeyBindings.IconName(KeyBindings.Path(CategoryKey(category)))),
                        new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-16f, -16f), new Vector2(26f, 26f));
                    cards.Add((card, slot, category, badge));
                }
                x += width + GroupGap;
            }
            if (section.HasValue) DrawSection(section.Value, sectionStart, x - GroupGap, areaTop);
        }

        private static int ClassOrder(string name)
        {
            for (int i = 0; i < Classes.Length; i++) if (Classes[i].name == name) return i;
            return Classes.Length;
        }

        /// <summary>Cabeçalho de seção (PRIMÁRIA · 1 ...) com uma linha por cima das classes dela.</summary>
        private void DrawSection(LoadoutCategory category, float from, float to, float top)
        {
            Txt(weaponsPage, "Secao_" + category, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(from, top), new Vector2(to - from, 28f),
                $"{CategoryName(category)}  ·  {KeyBindings.DisplayId(CategoryKey(category))}", 19, Color.white, TextAnchor.MiddleLeft);
            RectTransform line = UiKit.Rect(weaponsPage, "Linha_" + category, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(from, top - 32f), new Vector2(to - from, 2f));
            var image = line.gameObject.AddComponent<Image>();
            image.color = new Color(TeamColor.r, TeamColor.g, TeamColor.b, 0.7f);
            image.raycastTarget = false;
        }

        private void PickWeapon(LoadoutCategory category, int slot)
        {
            weapons.Choose(category, slot);
            focusSlot = slot;
            RefreshWeapons();
        }

        private void RefreshWeapons()
        {
            foreach (var card in cards)
            {
                bool chosen = weapons.GetChoice(card.category) == card.slot;
                card.button.SetGlow(TeamColor);
                card.button.Selected = chosen;
                card.keyBadge.enabled = chosen && card.keyBadge.sprite != null;
            }
            WeaponBinding binding = weapons.GetSlot(focusSlot);
            if (binding == null || !binding.IsValid) return;
            ShowWeapon(binding.config);
        }

        private void ShowWeapon(WeaponConfig cfg)
        {
            heroName.text = cfg.displayName.ToUpperInvariant();
            LoadoutCategory category = cfg.kind == WeaponKind.Throwable ? LoadoutCategory.Gadget
                : cfg.slot == WeaponSlot.Secondary || cfg.slot == WeaponSlot.BlasterPistol ? LoadoutCategory.Secondary : LoadoutCategory.Primary;
            heroClass.text = $"{ClassOf(cfg)}  ·  {CategoryName(category)}  [{KeyBindings.DisplayId(CategoryKey(category))}]";
            heroDescription.text = cfg.description;
            heroIcon.sprite = cfg.icon;
            heroIcon.enabled = cfg.icon != null;

            const float hp = 150f; // vida de todo mundo
            float speed = runSpeed * cfg.moveSpeedMultiplier;
            if (cfg.kind == WeaponKind.Hitscan)
            {
                int pellets = Mathf.Max(1, cfg.pellets);
                float body = cfg.damage * cfg.chestMultiplier * pellets;
                float head = cfg.damage * cfg.headshotMultiplier * pellets;
                float limb = cfg.damage * cfg.legMultiplier * pellets;
                string per = pellets > 1 ? $"  ({pellets} chumbos)" : "";
                statNames.text = "DANO CABEÇA\nDANO CORPO\nDANO MEMBROS\nABATE (CORPO / CABEÇA)\nCADÊNCIA\nPENTE\nRECARGA\nALCANCE\nVELOCIDADE\nMODO";
                statValues.text =
                    $"{head:0}{per}\n{body:0}\n{limb:0}\n{Mathf.CeilToInt(hp / Mathf.Max(1f, body))} / {Mathf.CeilToInt(hp / Mathf.Max(1f, head))} tiros\n" +
                    $"{cfg.fireRate * 60f:0} /min\n{cfg.magazineSize}\n{cfg.reloadTime:0.0} s\n" +
                    (cfg.falloffEnd > 0f ? $"cai de {cfg.falloffStart:0} a {cfg.falloffEnd:0} m" : $"{cfg.range:0} m") +
                    $"\n{speed:0.0} m/s\n{(cfg.automatic ? "Automática" : "Semiautomática")}";
                SetBars(Mathf.Clamp01(body / 100f), Mathf.Clamp01(Mathf.Log(1f + cfg.fireRate) / Mathf.Log(21f)),
                    Mathf.Clamp01((cfg.falloffEnd > 0f ? cfg.falloffEnd : cfg.range) / 250f), Mathf.Clamp01((cfg.moveSpeedMultiplier - 0.8f) / 0.35f));
            }
            else if (cfg.throwableType == ThrowableType.Frag)
            {
                statNames.text = "DANO NO CENTRO\nDANO NA BORDA\nRAIO\nEXPLODE EM\nQUANTIDADE";
                statValues.text = $"{cfg.maxDamage:0}\n{cfg.minDamage:0}\n{cfg.effectRadius:0.0} m\n{cfg.fuseTime:0.0} s\n{Count(cfg)}";
                SetBars(Mathf.Clamp01(cfg.maxDamage / 100f), 0f, Mathf.Clamp01(cfg.effectRadius / 9f), 1f);
            }
            else if (cfg.throwableType == ThrowableType.Flash)
            {
                statNames.text = "CEGUEIRA MÁXIMA\nCEGA TOTAL ATÉ\nALCANCE\nEXPLODE EM\nQUANTIDADE";
                statValues.text = $"{cfg.flashMaxBlindTime:0.0} s\n{cfg.flashFullBlindDistance:0} m\n{cfg.flashMaxDistance:0} m\n{cfg.fuseTime:0.0} s\n{Count(cfg)}";
                SetBars(0f, 0f, Mathf.Clamp01(cfg.flashMaxDistance / 50f), 1f);
            }
            else
            {
                statNames.text = "NUVEM\nDURAÇÃO\nEXPLODE EM\nQUANTIDADE";
                statValues.text = $"{cfg.effectRadius * 2f:0} m\n{cfg.smokeDuration:0} s\n{cfg.fuseTime:0.0} s\n{Count(cfg)}";
                SetBars(0f, 0f, Mathf.Clamp01(cfg.effectRadius / 9f), 1f);
            }
        }

        private string Count(WeaponConfig cfg) => cfg.infiniteItems ? "Infinita" : weapons.GetItemCount((int)cfg.slot).ToString();

        private void SetBars(params float[] values)
        {
            for (int i = 0; i < statBars.Count && i < values.Length; i++)
            {
                statBars[i].fill.fillAmount = values[i];
                statBars[i].fill.color = TeamColor;
            }
        }

        // ===================== Aba AGENTE (estilo tela do Axon) =====================

        private void BuildAgentPage()
        {
            // Boneco 3D (direita).
            RectTransform frame = UiKit.Rect(agentPage, "Retrato", new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-60f, -120f), new Vector2(860f, 760f));
            var frameImage = frame.gameObject.AddComponent<Image>();
            frameImage.color = new Color(TeamColor.r * 0.25f, TeamColor.g * 0.25f, TeamColor.b * 0.25f, 0.9f);
            portrait = UiKit.Fill(frame, "Imagem").gameObject.AddComponent<RawImage>();
            portrait.raycastTarget = false;

            // Nome, time e função (esquerda).
            agentName = Txt(agentPage, "Nome", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(60f, -120f), new Vector2(900f, 110f),
                "", 96, Color.white, TextAnchor.UpperLeft, true);
            agentTeam = Txt(agentPage, "Time", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(64f, -236f), new Vector2(260f, 34f),
                "", 20, TeamColor, TextAnchor.MiddleLeft);
            agentRole = Txt(agentPage, "Funcao", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(330f, -236f), new Vector2(400f, 34f),
                "", 20, theme.textColor, TextAnchor.MiddleLeft);

            // Kit (igual para todos por enquanto): sabre, kit médico, mina e o gadget escolhido.
            Txt(agentPage, "Kit_Titulo", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(64f, -290f), new Vector2(400f, 28f),
                "KIT", 19, theme.dimText, TextAnchor.MiddleLeft);
            string[] keys = { "Weapon3", "Medkit", "IceWall", "Gadget" };
            for (int i = 0; i < keys.Length; i++)
            {
                RectTransform tile = UiKit.Rect(agentPage, "Kit_" + i, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Vector2(64f + i * 130f, -326f), new Vector2(110f, 110f));
                UiKit.Panel(tile, theme, TeamColor, false, new Color(0.02f, 0.03f, 0.06f, 0.85f));
                kitIcons.Add(UiKit.Icon(tile, "Icone", null, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(96f, 70f)));
                UiKit.Icon(tile, "Tecla", theme.Key(KeyBindings.IconName(KeyBindings.Path(keys[i]))), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                    new Vector2(0f, -6f), new Vector2(32f, 32f));
            }
            kitNames = Txt(agentPage, "Kit_Nomes", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(64f, -460f), new Vector2(560f, 30f),
                "", 16, theme.dimText, TextAnchor.MiddleLeft);

            agentDescription = Txt(agentPage, "Descricao", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(64f, -510f),
                new Vector2(800f, 120f), "", 24, theme.textColor, TextAnchor.UpperLeft);

            Txt(agentPage, "Skins_Titulo", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(64f, -650f), new Vector2(400f, 28f),
                "SKINS", 19, theme.dimText, TextAnchor.MiddleLeft);
            skinRow = UiKit.Rect(agentPage, "Skins", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(64f, -686f), new Vector2(800f, 64f));

            // Lista de agentes (embaixo).
            agentList = UiKit.Rect(agentPage, "Agentes", new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 0f),
                new Vector2(60f, 50f), new Vector2(-120f, 120f));
        }

        private int AgentCount => Team == Team.Humanos
            ? (character != null && character.Roster != null ? character.Roster.Count : 0)
            : (robots != null ? robots.Count : 0);

        private int CurrentAgent => Team == Team.Humanos
            ? (robots != null && robots.CurrentIndex >= 0 ? -1 : character != null ? character.CharacterIndex : -1)
            : (robots != null ? robots.CurrentIndex : -1);

        private string AgentName(int i)
        {
            if (Team == Team.Humanos)
            {
                CharacterDefinition d = character != null && character.Roster != null ? character.Roster.Get(i) : null;
                return d != null ? d.displayName : "AGENTE";
            }
            return robots != null ? robots.NameAt(i) : "ROBÔ";
        }

        private void PickAgent(int index)
        {
            if (Team == Team.Humanos)
            {
                if (robots != null) robots.SelectBody(-1);
                if (character != null) character.Select(index, 0);
            }
            else if (robots != null) robots.SelectBody(index);
            nextLayerRefresh = 0f;
            RefreshAgent();
        }

        private void PickSkin(int skin)
        {
            if (character == null) return;
            character.Select(character.CharacterIndex, skin);
            nextLayerRefresh = 0f;
            RefreshAgent();
        }

        private void RefreshAgent()
        {
            if (agentList == null) return;

            // Botões dos agentes (refaz se o número mudou).
            int count = AgentCount;
            if (agentButtons.Count != count)
            {
                foreach (NeonButton b in agentButtons) Destroy(b.gameObject);
                agentButtons.Clear();
                for (int i = 0; i < count; i++)
                {
                    int index = i;
                    NeonButton b = UiKit.Button(agentList, "Agente_" + i, AgentName(i).ToUpperInvariant(), new Vector2(210f, 110f), theme,
                        TeamColor, () => PickAgent(index), 22);
                    UiKit.Place(b, new Vector2(0f, 0f), new Vector2(i * 224f, 0f));
                    agentButtons.Add(b);
                }
            }
            int current = CurrentAgent;
            for (int i = 0; i < agentButtons.Count; i++)
            {
                agentButtons[i].SetGlow(TeamColor);
                agentButtons[i].Selected = i == current;
            }

            // Textos.
            bool human = Team == Team.Humanos;
            CharacterDefinition def = human && character != null ? character.Current : null;
            agentName.text = (current >= 0 ? AgentName(current) : "AGENTE").ToUpperInvariant();
            agentTeam.text = human ? "HUMANOS" : "NÃO-HUMANOS";
            agentRole.text = def != null && !string.IsNullOrEmpty(def.role) ? def.role.ToUpperInvariant() : "";
            agentDescription.text = def != null && !string.IsNullOrEmpty(def.description) ? def.description
                : human ? "" : "Androide de combate do time Não-Humano. Usa o mesmo kit dos humanos.";

            // Kit.
            WeaponConfig saber = Config(PlayerWeapons.KnifeSlot), medkit = Config(PlayerWeapons.MedkitSlot);
            WeaponConfig gadget = Config(weapons.GetChoice(LoadoutCategory.Gadget));
            Sprite mine = ConcussionMine.Local != null ? ConcussionMine.Local.Icon : null;
            Sprite[] icons = { saber != null ? saber.icon : null, medkit != null ? medkit.icon : null, mine, gadget != null ? gadget.icon : null };
            for (int i = 0; i < kitIcons.Count; i++) { kitIcons[i].sprite = icons[i]; kitIcons[i].enabled = icons[i] != null; }
            kitNames.text = $"{Name(saber, "Sabre")}  ·  {Name(medkit, "Kit médico")}  ·  Mina de impulso  ·  {Name(gadget, "Gadget")}";

            // Skins (humanos).
            foreach (NeonButton b in skinButtons) Destroy(b.gameObject);
            skinButtons.Clear();
            if (def != null)
            {
                for (int i = 0; i < def.SkinCount; i++)
                {
                    int skin = i;
                    CharacterSkin s = def.GetSkin(i);
                    NeonButton b = UiKit.Button(skinRow, "Skin_" + i, (s != null ? s.displayName : $"SKIN {i + 1}").ToUpperInvariant(),
                        new Vector2(190f, 56f), theme, TeamColor, () => PickSkin(skin), 20);
                    UiKit.Place(b, new Vector2(0f, 1f), new Vector2(i * 204f, 0f));
                    b.Selected = i == character.SkinIndex;
                    skinButtons.Add(b);
                }
            }
            if (skinButtons.Count == 0)
            {
                NeonButton none = UiKit.Button(skinRow, "Skin_Padrao", "PADRÃO", new Vector2(190f, 56f), theme, TeamColor, null, 20);
                UiKit.Place(none, new Vector2(0f, 1f), Vector2.zero);
                none.Selected = true;
                skinButtons.Add(none);
            }
        }

        private WeaponConfig Config(int slot)
        {
            WeaponBinding b = weapons != null ? weapons.GetSlot(slot) : null;
            return b != null && b.IsValid ? b.config : null;
        }

        private static string Name(WeaponConfig cfg, string fallback) => cfg != null ? cfg.displayName : fallback;

        // ===================== Câmera de retrato (o boneco de verdade) =====================

        private void SetPortraitActive(bool active)
        {
            if (active && visualRoot != null)
            {
                if (portraitLayer < 0) portraitLayer = FindFreeLayer();
                if (portraitLayer < 0) return;
                if (portraitCamera == null)
                {
                    portraitTexture = new RenderTexture(860, 760, 24, RenderTextureFormat.ARGB32) { name = "Retrato" };
                    var go = new GameObject("Camera_Retrato");
                    portraitCamera = go.AddComponent<Camera>();
                    portraitCamera.targetTexture = portraitTexture;
                    portraitCamera.clearFlags = CameraClearFlags.SolidColor;
                    portraitCamera.fieldOfView = 26f;
                    portraitCamera.nearClipPlane = 0.1f;
                    portraitCamera.farClipPlane = 30f;
                    portraitCamera.cullingMask = 1 << portraitLayer;
                    portrait.texture = portraitTexture;
                }
                portraitCamera.backgroundColor = new Color(TeamColor.r * 0.25f, TeamColor.g * 0.25f, TeamColor.b * 0.25f, 1f);
                portraitCamera.gameObject.SetActive(true);
                mainCamera = Camera.main;
                if (mainCamera != null)
                {
                    savedMainMask = mainCamera.cullingMask;
                    mainCamera.cullingMask |= 1 << portraitLayer; // o boneco continua aparecendo no jogo
                }
                ApplyPortraitLayer();
            }
            else
            {
                if (portraitCamera != null) portraitCamera.gameObject.SetActive(false);
                foreach (var pair in savedLayers) if (pair.Key != null) pair.Key.gameObject.layer = pair.Value;
                savedLayers.Clear();
                if (mainCamera != null) mainCamera.cullingMask = savedMainMask;
                mainCamera = null;
            }
        }

        /// <summary>Põe o boneco (e o que trocar nele) numa camada só dele, que só a câmera de retrato vê sozinha.</summary>
        private void ApplyPortraitLayer()
        {
            nextLayerRefresh = Time.unscaledTime + 0.3f;
            if (visualRoot == null || portraitLayer < 0) return;
            foreach (Transform t in visualRoot.GetComponentsInChildren<Transform>(true))
            {
                if (!savedLayers.ContainsKey(t)) savedLayers[t] = t.gameObject.layer;
                t.gameObject.layer = portraitLayer;
            }
        }

        private static int FindFreeLayer()
        {
            for (int i = 31; i >= 8; i--)
                if (string.IsNullOrEmpty(LayerMask.LayerToName(i))) return i;
            return -1;
        }
    }
}
