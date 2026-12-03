using System.Collections.Generic;
using Rogue.GameModes;
using Rogue.Gameplay;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Rogue.UI
{
    /// <summary>
    /// HUD da partida, compacto (estilo Farlight), paleta Nebulosa Solar:
    /// - Topo: placar HUMANOS × NÃO-HUMANOS e tempo, pequenos.
    /// - Embaixo à esquerda: retrato, nick, personagem/time e vida (barra fina).
    /// - Esquerda: dicas de tecla (desenho da tecla + ação), com as teclas atuais das Configurações.
    /// - Embaixo no centro: habilidades (3 sabre · 4 kit · E barreira · G gadget), com a tecla embaixo.
    /// - Embaixo à direita: arma na mão (desenho e munição) e as duas armas (1 e 2).
    /// - Centro: mira pequena e o anúncio de abates em sequência (ELIMINATED, DOUBLE... PENTA KILL), com
    ///   emblema, clarão, tremida, impacto e voz robótica. A sequência soma até 5 e reseta (ou ao morrer / 20 s sem abate).
    /// - Esc: pausa (continuar, controles, configurações, menu, sair). O painel de testes antigo fica no F1.
    /// </summary>
    public sealed class GameHud : MonoBehaviour
    {
        [SerializeField] private UiTheme theme;
        [SerializeField] private PlayerWeapons weapons;
        [SerializeField] private PlayerHealth health;
        [SerializeField] private PlayerCharacter character;
        [SerializeField] private RobotBodies robots;
        [SerializeField] private float matchSeconds = 300f;
        [Tooltip("Segundos sem abate para a sequência voltar a zero.")]
        [SerializeField] private float streakTimeout = 20f;

        private Canvas canvas;
        private Text timer, scoreHumans, scoreNonHumans, characterName, teamName, healthText;
        private Image healthFill, portrait;
        private Image weaponIcon, reloadFill, crosshair, itemFill;
        private Text weaponName, ammoText, reserveText, itemText;
        private GameObject reloadRow, itemRow, pause, controls;
        private Text controlsText;
        private SettingsPanel settings;
        private readonly List<(int slot, Image icon, Image key, Text count, Image frame)> abilities =
            new List<(int, Image, Image, Text, Image)>();
        private readonly List<(int slot, Text name, Image key, Image underline)> weaponTabs = new List<(int, Text, Image, Image)>();
        private readonly List<(string id, Image key, Text keyText)> hints = new List<(string, Image, Text)>();
        private float startTime;

        // Anúncio de abates
        private RectTransform killRoot;
        private CanvasGroup killGroup;
        private AudioSource killAudio;
        private float lastKillSeen = -999f;
        private float killShownAt = -999f;
        private int streak;
        private float lastStreakKill = -999f;

        private static readonly string[] KillNames = { "ELIMINATED", "DOUBLE KILL", "TRIPLE KILL", "QUADRA KILL", "PENTA KILL" };

        private Team Team => GameSession.Team;
        private Color TeamColor => theme.TeamColor(Team);

        private void Awake() => GameSession.GameHudActive = true;

        private void OnDestroy()
        {
            GameSession.GameHudActive = false;
            KeyBindings.Changed -= RefreshKeys;
        }

        private void Start()
        {
            if (theme == null) theme = ScriptableObject.CreateInstance<UiTheme>();
            if (health == null && weapons != null) health = weapons.Health;
            GameSession.ApplySettings();
            theme.ApplyCursor();
            startTime = Time.time;
            if (weapons != null) lastKillSeen = weapons.LastKillTime;
            killAudio = gameObject.AddComponent<AudioSource>();
            killAudio.playOnAwake = false;
            killAudio.spatialBlend = 0f;

            canvas = UiKit.CreateCanvas("HUD", 5);
            BuildTop();
            BuildPlayer();
            BuildHints();
            BuildAbilities();
            BuildWeapon();
            BuildCenter();
            BuildAlerts();
            BuildKillFeed();
            BuildPause();
            RefreshKeys();
            KeyBindings.Changed += RefreshKeys;

            // Tela de preparação (armas e agente) antes da partida: abre sozinha quando o modo pede.
            gameObject.AddComponent<LoadoutScreen>().Init(theme, weapons);
        }

        // ===================== Montagem =====================

        private Text Small(Transform parent, string name, string text, int size, Color color, TextAnchor align, bool title = false)
        {
            Text t = UiKit.Label(parent, name, text, size, color, align, theme, !title);
            if (title && theme.fontTitle != null) t.font = theme.fontTitle;
            UiKit.TextGlow(t, Color.black); // sombra escura: lê em qualquer fundo
            return t;
        }

        private Color DarkPanel(float alpha) => new Color(theme.panelDark.r, theme.panelDark.g, theme.panelDark.b, alpha);

        private void BuildTop()
        {
            RectTransform top = UiKit.Rect(canvas.transform, "Placar", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0.5f, 1f), new Vector2(0f, -14f), new Vector2(500f, 66f));
            UiKit.Panel(top, theme, theme.accent, false, DarkPanel(0.8f));
            timer = Small(UiKit.Rect(top, "Tempo", new Vector2(0.5f, 0f), new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(150f, 0f)), "Texto", "05:00", 34, Color.white, TextAnchor.MiddleCenter, true);
            scoreHumans = Small(UiKit.Rect(top, "Humanos", new Vector2(0f, 0f), new Vector2(0.5f, 1f), new Vector2(0f, 0.5f),
                new Vector2(16f, 0f), new Vector2(-90f, 0f)), "Texto", "", 21, theme.humanColor, TextAnchor.MiddleLeft, true);
            scoreNonHumans = Small(UiKit.Rect(top, "NaoHumanos", new Vector2(0.5f, 0f), new Vector2(1f, 1f), new Vector2(1f, 0.5f),
                new Vector2(-16f, 0f), new Vector2(-90f, 0f)), "Texto", "", 21, theme.nonHumanColor, TextAnchor.MiddleRight, true);
            SetScore(0, 0);

            // Modo de jogo (Knockout): faixa do round/vivos embaixo do placar e aviso grande com fundo escuro.
            RectTransform strip = UiKit.Rect(top, "Objetivo", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 1f),
                new Vector2(0f, -4f), new Vector2(640f, 34f));
            objectiveBack = strip.gameObject.AddComponent<Image>();
            objectiveBack.color = DarkPanel(0.85f);
            objectiveBack.raycastTarget = false;
            objective = Small(UiKit.Rect(strip, "Texto", Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero),
                "Texto", "", 21, theme.accent, TextAnchor.MiddleCenter, true);
            strip.gameObject.SetActive(false);

            RectTransform banner = UiKit.Rect(canvas.transform, "Aviso_Partida", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0.5f, 1f), new Vector2(0f, -140f), new Vector2(760f, 84f));
            bannerBack = banner.gameObject.AddComponent<Image>();
            bannerBack.color = DarkPanel(0.9f);
            bannerBack.raycastTarget = false;
            matchBanner = Small(UiKit.Rect(banner, "Texto", Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero),
                "Texto", "", 44, Color.white, TextAnchor.MiddleCenter, true);
            bannerRoot = banner;
            banner.gameObject.SetActive(false);
        }

        /// <summary>Placar do topo (o modo de jogo atualiza).</summary>
        public void SetScore(int humans, int nonHumans)
        {
            scoreHumans.text = $"HUM  <size=30>{humans}</size>";
            scoreNonHumans.text = $"<size=30>{nonHumans}</size>  N-HUM";
        }

        private Text objective, matchBanner;
        private Image objectiveBack, bannerBack;
        private RectTransform bannerRoot;
        private int seenMatchVersion = -1;
        private int lastTick = -1;
        private int lastTimerTick = -1;

        /// <summary>Placar, meta, contagem (com tique a cada segundo) e avisos do modo de jogo.</summary>
        private void UpdateMatch()
        {
            if (objective == null) return;
            bool active = MatchState.Active;
            if (objective.transform.parent.gameObject.activeSelf != active) objective.transform.parent.gameObject.SetActive(active);
            if (!active)
            {
                if (bannerRoot.gameObject.activeSelf) bannerRoot.gameObject.SetActive(false);
                return;
            }
            if (MatchState.Version != seenMatchVersion)
            {
                seenMatchVersion = MatchState.Version;
                SetScore(MatchState.HumanScore, MatchState.NonHumanScore);
                string round = MatchState.Tiebreaker ? "ROUND 4 · DESEMPATE" : $"ROUND {MatchState.Round}/{MatchState.RoundsTotal}";
                objective.text = $"{round}  ·  DE PÉ  {MatchState.HumansAlive}/{MatchState.HumansTotal}  x  " +
                    $"{MatchState.NonHumansAlive}/{MatchState.NonHumansTotal}";
            }

            string text = "";
            Color color = Color.white;
            float scale = 1f;
            if (MatchState.Countdown >= 0f)
            {
                int seconds = Mathf.CeilToInt(MatchState.Countdown);
                text = $"{MatchState.CountdownLabel}{seconds}";
                color = theme.accent;
                // Tique a cada segundo (mais forte nos últimos 5) e o texto "bate".
                if (seconds != lastTick)
                {
                    lastTick = seconds;
                    UiKit.Play(seconds <= 5 ? theme.confirm : theme.click, seconds <= 5 ? 0.9f : 0.6f);
                }
                float frac = MatchState.Countdown - Mathf.Floor(MatchState.Countdown);
                scale = 1f + 0.12f * Mathf.Clamp01((frac - 0.75f) * 4f);
            }
            else
            {
                lastTick = -1;
                if (Time.time < MatchState.BannerUntil)
                {
                    text = MatchState.Banner;
                    color = MatchState.Banner.Contains("HUMANOS") && !MatchState.Banner.Contains("NÃO") ? theme.humanColor
                        : MatchState.Banner.Contains("NÃO-HUMANOS") ? theme.nonHumanColor : theme.accent;
                }
            }
            bool show = text.Length > 0;
            if (bannerRoot.gameObject.activeSelf != show) bannerRoot.gameObject.SetActive(show);
            if (show)
            {
                matchBanner.text = text;
                matchBanner.color = color;
                bannerBack.color = Color.Lerp(DarkPanel(0.9f), new Color(color.r * 0.3f, color.g * 0.3f, color.b * 0.3f, 0.92f), 0.5f);
                bannerRoot.localScale = Vector3.one * scale;
            }
        }

        // ===================== Alertas: vida baixa, radar de dano, ação e regeneração =====================

        private Image lowHealth;
        private float damageFlash;
        private readonly List<(RectTransform pivot, Image arc, Vector3 source, float time)> damageArcs =
            new List<(RectTransform, Image, Vector3, float)>();
        private Text actionPrompt, healingText;
        private Image actionBar;
        private bool healthHooked;

        private void BuildAlerts()
        {
            // Borda vermelha na tela (vida baixa pulsando + clarão rápido ao levar dano).
            RectTransform vignette = UiKit.Fill(canvas.transform, "Vida_Baixa");
            lowHealth = vignette.gameObject.AddComponent<Image>();
            lowHealth.sprite = MakeVignette();
            lowHealth.color = new Color(1f, 0.1f, 0.08f, 0f);
            lowHealth.raycastTarget = false;
            vignette.SetAsFirstSibling();

            // Radar de dano: arcos em volta da mira apontando de onde veio o tiro/golpe.
            Sprite arcSprite = MakeArc();
            for (int i = 0; i < 6; i++)
            {
                RectTransform pivot = UiKit.Rect(canvas.transform, "Radar_Dano", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                    new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
                Image arc = UiKit.Icon(pivot, "Arco", arcSprite, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 150f),
                    new Vector2(256f, 64f));
                arc.color = new Color(1f, 0.2f, 0.15f, 0f);
                arc.raycastTarget = false;
                damageArcs.Add((pivot, arc, Vector3.zero, -99f));
            }

            // "[F] SEGURE PARA PEGAR" com barra de progresso (embaixo da mira).
            actionPrompt = Small(UiKit.Rect(canvas.transform, "Acao", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 1f),
                new Vector2(0f, -70f), new Vector2(700f, 34f)), "Texto", "", 24, theme.accent, TextAnchor.MiddleCenter, true);
            RectTransform barBack = UiKit.Rect(actionPrompt.transform, "Barra", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 1f),
                new Vector2(0f, -4f), new Vector2(240f, 10f));
            barBack.gameObject.AddComponent<Image>().color = DarkPanel(0.85f);
            actionBar = UiKit.Rect(barBack, "Cheio", Vector2.zero, new Vector2(0f, 1f), new Vector2(0f, 0.5f), Vector2.zero, Vector2.zero)
                .gameObject.AddComponent<Image>();
            actionBar.color = theme.accent;

            healingText = Small(UiKit.Rect(canvas.transform, "Regenerando", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 128f), new Vector2(500f, 30f)), "Texto", "+ REGENERANDO", 22, theme.healthHigh, TextAnchor.MiddleCenter, true);
            healingText.gameObject.SetActive(false);
        }

        private void UpdateAlerts()
        {
            if (lowHealth == null || health == null) return;
            if (!healthHooked)
            {
                healthHooked = true;
                health.Damaged += _ => damageFlash = 1f;
                health.DamagedFrom += ShowDamageFrom;
            }

            // Vida baixa (abaixo de 35%): borda vermelha pulsando, mais forte quanto menos vida.
            float fraction = health.Max > 0f ? health.Current / health.Max : 1f;
            float low = Mathf.Clamp01((0.35f - fraction) / 0.35f);
            float pulse = low > 0f ? 0.55f + 0.45f * Mathf.Sin(Time.time * Mathf.Lerp(4f, 9f, low)) : 0f;
            damageFlash = Mathf.MoveTowards(damageFlash, 0f, Time.deltaTime * 3f);
            lowHealth.color = new Color(1f, 0.1f, 0.08f, Mathf.Clamp01(low * 0.75f * pulse + damageFlash * 0.35f));

            // Radar de dano.
            Camera cam = Camera.main;
            for (int i = 0; i < damageArcs.Count; i++)
            {
                var d = damageArcs[i];
                float age = Time.time - d.time;
                float alpha = age < 1.6f ? 1f - Mathf.Clamp01((age - 0.6f) / 1f) : 0f;
                d.arc.color = new Color(1f, 0.22f, 0.16f, alpha * 0.95f);
                if (alpha <= 0f || cam == null) continue;
                Vector3 to = d.source - health.transform.position; to.y = 0f;
                Vector3 fwd = cam.transform.forward; fwd.y = 0f;
                if (to.sqrMagnitude < 0.01f || fwd.sqrMagnitude < 0.0001f) continue;
                float angle = Vector3.SignedAngle(fwd, to, Vector3.up);
                d.pivot.localRotation = Quaternion.Euler(0f, 0f, -angle);
            }

            // Ação do modo (texto "[tecla] ...", se houver) e regeneração.
            string prompt = MatchState.Active ? MatchState.Prompt : "";
            if (actionPrompt.text != prompt) actionPrompt.text = prompt;
            actionBar.transform.parent.gameObject.SetActive(prompt.Length > 0 && MatchState.PickProgress > 0f);
            actionBar.rectTransform.anchorMax = new Vector2(MatchState.PickProgress, 1f);
            if (healingText.gameObject.activeSelf != HealZone.PlayerHealing) healingText.gameObject.SetActive(HealZone.PlayerHealing);
        }

        private void ShowDamageFrom(Vector3 source)
        {
            // Reaproveita o arco mais antigo (ou o que já aponta quase para o mesmo lugar).
            int pick = 0;
            float oldest = float.MaxValue;
            for (int i = 0; i < damageArcs.Count; i++)
            {
                var d = damageArcs[i];
                if (Time.time - d.time < 1.6f && (d.source - source).sqrMagnitude < 4f) { pick = i; break; }
                if (d.time < oldest) { oldest = d.time; pick = i; }
            }
            var a = damageArcs[pick];
            damageArcs[pick] = (a.pivot, a.arc, source, Time.time);
        }

        /// <summary>Borda vermelha: transparente no meio, forte nos cantos.</summary>
        private static Sprite MakeVignette()
        {
            const int size = 128;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f) / size * 2f - 1f, dy = (y + 0.5f) / size * 2f - 1f;
                    float d = Mathf.Sqrt(dx * dx * 0.8f + dy * dy * 1.1f);
                    float a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.55f, 1.15f, d));
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
        }

        /// <summary>Arco do radar: pedaço de anel (raio 150 px em volta da mira), mais forte no meio.</summary>
        private static Sprite MakeArc()
        {
            const int w = 256, h = 64;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var center = new Vector2(w * 0.5f, h * 0.5f - 150f);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    Vector2 p = new Vector2(x + 0.5f, y + 0.5f) - center;
                    float ring = 1f - Mathf.Clamp01(Mathf.Abs(p.magnitude - 150f) / 9f);
                    float ang = Mathf.Abs(Mathf.Atan2(p.x, p.y) * Mathf.Rad2Deg);
                    float spread = 1f - Mathf.Clamp01((ang - 14f) / 16f);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, ring * spread));
                }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f));
        }

        private void BuildPlayer()
        {
            // Vida e nome no CENTRO, embaixo (o olho vê fácil quando está com pouca vida).
            RectTransform block = UiKit.Rect(canvas.transform, "Jogador", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0.5f, 0f), new Vector2(0f, 24f), new Vector2(520f, 96f));
            RectTransform frame = UiKit.Rect(block, "Retrato", new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f),
                Vector2.zero, new Vector2(90f, 90f));
            UiKit.Panel(frame, theme, TeamColor, false, DarkPanel(0.85f));
            portrait = UiKit.Icon(frame, "Icone", theme.Icon("userRobot") ?? theme.Icon("singleplayer"), new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(64f, 64f));
            portrait.color = TeamColor;
            characterName = Small(UiKit.Rect(block, "Nome", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f),
                new Vector2(104f, 0f), new Vector2(-104f, 32f)), "Texto", "", 26, Color.white, TextAnchor.UpperLeft, true);
            teamName = Small(UiKit.Rect(block, "Time", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f),
                new Vector2(105f, -32f), new Vector2(-104f, 24f)), "Texto", "", 17, TeamColor, TextAnchor.UpperLeft, true);
            healthFill = UiKit.Bar(block, "Vida", new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 0f),
                new Vector2(104f, 6f), new Vector2(-220f, 20f), theme, theme.healthHigh, out _);
            healthText = Small(UiKit.Rect(block, "VidaNumero", new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f),
                Vector2.zero, new Vector2(110f, 34f)), "Texto", "150", 26, Color.white, TextAnchor.LowerRight, true);
        }

        private void BuildHints()
        {
            // Dicas de tecla na esquerda (como no Farlight): desenho da tecla + o que ela faz.
            var list = new (string id, string label)[]
            {
                ("Reload", "RECARREGAR"), ("QuickSwitch", "TROCA RÁPIDA"), ("Slide", "SLIDE"), ("Roll", "CAMBALHOTA"),
                ("Inventory", "INVENTÁRIO")
            };
            const float rowHeight = 46f;
            RectTransform column = UiKit.Rect(canvas.transform, "Dicas", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                new Vector2(0f, 0.5f), new Vector2(28f, -20f), new Vector2(320f, list.Length * rowHeight));
            for (int i = 0; i < list.Length; i++)
            {
                RectTransform row = UiKit.Rect(column, "Dica_" + list[i].id, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f),
                    new Vector2(0f, -i * rowHeight), new Vector2(0f, 42f));
                Image key = UiKit.Icon(row, "Tecla", null, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(21f, 0f), new Vector2(42f, 42f));
                Text keyText = Small(UiKit.Rect(row, "TeclaTexto", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                    Vector2.zero, new Vector2(42f, 42f)), "Texto", "", 15, Color.white, TextAnchor.MiddleCenter, true);
                Small(UiKit.Rect(row, "Acao", new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0f, 0.5f),
                    new Vector2(54f, 0f), new Vector2(-54f, 0f)), "Texto", list[i].label, 20, Color.white, TextAnchor.MiddleLeft, true);
                hints.Add((list[i].id, key, keyText));
            }
        }

        private void BuildAbilities()
        {
            // 3 sabre · 4 kit médico · E mina de impulso · G gadget — embaixo à ESQUERDA.
            const float step = 100f;
            RectTransform bar = UiKit.Rect(canvas.transform, "Habilidades", new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(0f, 0f), new Vector2(28f, 20f), new Vector2(4 * step, 128f));
            for (int i = 0; i < 4; i++)
            {
                RectTransform slot = UiKit.Rect(bar, "Hab_" + i, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Vector2(i * step, 0f), new Vector2(86f, 86f));
                Image frame = UiKit.Panel(slot, theme, theme.accent, false, DarkPanel(0.75f));
                Image icon = UiKit.Icon(slot, "Icone", null, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(78f, 46f));
                Text count = Small(UiKit.Rect(slot, "Qtd", new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f),
                    new Vector2(-5f, -3f), new Vector2(36f, 22f)), "Texto", "", 18, Color.white, TextAnchor.UpperRight, true);
                Image key = UiKit.Icon(bar, "Tecla_" + i, null, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(i * step + 43f, 20f), new Vector2(40f, 40f));
                abilities.Add((-1, icon, key, count, frame));
            }
        }

        private void BuildWeapon()
        {
            RectTransform block = UiKit.Rect(canvas.transform, "Arma", new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(1f, 0f), new Vector2(-28f, 20f), new Vector2(540f, 160f));
            weaponIcon = UiKit.Icon(block, "Icone", null, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(135f, -46f), new Vector2(250f, 92f));
            ammoText = Small(UiKit.Rect(block, "Municao", new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f),
                Vector2.zero, new Vector2(210f, 70f)), "Texto", "", 58, Color.white, TextAnchor.UpperRight, true);
            reserveText = Small(UiKit.Rect(block, "Reserva", new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(0f, -66f), new Vector2(210f, 24f)), "Texto", "", 19, theme.dimText, TextAnchor.UpperRight, true);
            weaponName = Small(UiKit.Rect(block, "Nome", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f),
                new Vector2(10f, -96f), new Vector2(-230f, 24f)), "Texto", "", 18, theme.dimText, TextAnchor.UpperLeft, true);

            RectTransform reload = UiKit.Rect(block, "Recarga", new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(0f, -94f), new Vector2(210f, 10f));
            reloadFill = UiKit.Bar(reload, "Barra", Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, theme, theme.accent, out _);
            reloadRow = reload.gameObject;

            // As duas armas (1 e 2): nome, tecla embaixo, a da mão sublinhada.
            for (int i = 0; i < 2; i++)
            {
                RectTransform tab = UiKit.Rect(block, "Arma_" + (i + 1), new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f),
                    new Vector2(10f + i * 265f, 0f), new Vector2(255f, 58f));
                Text n = Small(UiKit.Rect(tab, "Nome", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
                    Vector2.zero, new Vector2(0f, 24f)), "Texto", "", 18, Color.white, TextAnchor.UpperCenter, true);
                var lineRt = UiKit.Rect(tab, "Linha", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -26f), new Vector2(-20f, 4f));
                Image line = lineRt.gameObject.AddComponent<Image>();
                line.color = theme.accent;
                Image key = UiKit.Icon(tab, "Tecla", null, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 14f), new Vector2(34f, 34f));
                weaponTabs.Add((-1, n, key, line));
            }
        }

        private void BuildCenter()
        {
            RectTransform center = UiKit.Rect(canvas.transform, "Mira", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(30f, 30f));
            crosshair = center.gameObject.AddComponent<Image>();
            crosshair.sprite = theme.crosshair;
            crosshair.raycastTarget = false;
            if (crosshair.sprite == null) crosshair.rectTransform.sizeDelta = new Vector2(5f, 5f);

            RectTransform item = UiKit.Rect(canvas.transform, "UsandoItem", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0.5f, 0f), new Vector2(0f, 230f), new Vector2(380f, 12f));
            itemFill = UiKit.Bar(item, "Barra", Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, theme, theme.healthHigh, out _);
            itemText = Small(UiKit.Rect(item, "Texto", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 0f),
                new Vector2(0f, 4f), new Vector2(0f, 24f)), "Texto", "", 16, Color.white, TextAnchor.LowerCenter, true);
            itemRow = item.gameObject;
        }

        // ===================== Anúncio de abates (killmark) =====================

        // Cores do nível (bronze, prata, ouro, platina, diamante) — mesmas das medalhas.
        private static readonly Color[] TierColors =
        {
            new Color(0.95f, 0.66f, 0.42f), new Color(0.88f, 0.91f, 0.96f), new Color(1f, 0.82f, 0.3f),
            new Color(0.62f, 0.88f, 1f), new Color(0.6f, 0.92f, 1f)
        };

        private Image killFlash, killMedal, killWave, killWave2;
        private Text killTitle;
        private readonly List<(RectTransform rt, Vector2 dir, float speed)> sparks = new List<(RectTransform, Vector2, float)>();

        private Color TierColor(int tier) => TierColors[Mathf.Clamp(tier, 1, 5) - 1];

        private void BuildKillFeed()
        {
            // Clarão rápido na tela inteira.
            RectTransform flash = UiKit.Fill(canvas.transform, "Clarao_Abate");
            killFlash = flash.gameObject.AddComponent<Image>();
            killFlash.color = new Color(1f, 1f, 1f, 0f);
            killFlash.raycastTarget = false;

            // Embaixo, logo acima do nome/vida do jogador (no meio da tela atrapalhava ver o inimigo); menor.
            killRoot = UiKit.Rect(canvas.transform, "Killmark", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0.5f, 0f), new Vector2(0f, 126f), new Vector2(420f, 420f));
            killRoot.localScale = Vector3.one * 0.6f;
            killGroup = killRoot.gameObject.AddComponent<CanvasGroup>();
            killGroup.alpha = 0f;
            killGroup.blocksRaycasts = false;

            // Ondas de choque (anéis que crescem e somem) atrás da medalha.
            killWave = UiKit.Icon(killRoot, "Onda", theme.killWave, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 20f), new Vector2(260f, 260f));
            killWave2 = UiKit.Icon(killRoot, "Onda2", theme.killWave, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 20f), new Vector2(260f, 260f));
            // Faíscas que saem voando do centro.
            for (int i = 0; i < 14; i++)
            {
                Image spark = UiKit.Icon(killRoot, "Faisca_" + i, theme.killSpark, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                    new Vector2(0f, 20f), new Vector2(70f, 18f));
                spark.preserveAspect = false;
                sparks.Add((spark.rectTransform, Vector2.zero, 0f));
            }
            // Medalha (robô no centro, número do abate embaixo).
            killMedal = UiKit.Icon(killRoot, "Medalha", null, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 20f), new Vector2(250f, 250f));

            killTitle = UiKit.Title(UiKit.Rect(killRoot, "Texto", new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 0f), new Vector2(200f, 60f)), "Texto", "", 40, Color.white, TextAnchor.MiddleCenter, theme, Color.black);
            killTitle.horizontalOverflow = HorizontalWrapMode.Overflow;
            var outline = killTitle.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.9f);
            outline.effectDistance = new Vector2(2f, -2f);
        }

        private void OnKill()
        {
            if (Time.time - lastStreakKill > streakTimeout || streak >= 5) streak = 0;
            streak++;
            lastStreakKill = Time.time;
            killShownAt = Time.unscaledTime;

            int tier = Mathf.Clamp(streak, 1, 5);
            Color c = TierColor(tier);
            killTitle.text = KillNames[tier - 1];
            killTitle.color = c;
            killMedal.sprite = theme.killmarks != null && theme.killmarks.Length >= tier ? theme.killmarks[tier - 1] : null;
            killMedal.enabled = killMedal.sprite != null;
            killWave.color = killWave2.color = c;
            for (int i = 0; i < sparks.Count; i++)
            {
                float a = (i / (float)sparks.Count) * Mathf.PI * 2f + Random.Range(-0.2f, 0.2f);
                var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                sparks[i] = (sparks[i].rt, dir, Random.Range(380f, 620f) * (0.8f + 0.1f * tier));
                sparks[i].rt.localRotation = Quaternion.Euler(0f, 0f, a * Mathf.Rad2Deg);
                sparks[i].rt.GetComponent<Image>().color = i % 3 == 0 ? Color.white : c;
            }

            // Tranco na tela (como uma explosão perto), mais forte a cada nível.
            ThirdPersonCameraRig.Impulse(0.12f + 0.05f * tier, 0.35f + 0.05f * tier);

            // Impacto grave + voz robótica.
            int index = tier - 1;
            if (theme.killImpact != null && index < theme.killImpact.Length && theme.killImpact[index] != null)
                killAudio.PlayOneShot(theme.killImpact[index], 0.9f);
            if (theme.killVoice != null && index < theme.killVoice.Length && theme.killVoice[index] != null)
                killAudio.PlayOneShot(theme.killVoice[index], 1f);
        }

        private void UpdateKillFeed()
        {
            if (weapons != null && weapons.LastKillTime > lastKillSeen)
            {
                lastKillSeen = weapons.LastKillTime;
                OnKill();
            }
            if (health != null && !health.IsAlive) streak = 0; // morreu: sequência zera

            float t = Time.unscaledTime - killShownAt;
            const float hold = 1.8f, fade = 0.35f;
            if (t > hold + fade)
            {
                killGroup.alpha = 0f;
                killFlash.color = new Color(1f, 1f, 1f, 0f);
                return;
            }
            int tier = Mathf.Clamp(streak, 1, 5);

            // Medalha "explode" na tela: entra grande e bate no lugar, com um quique; treme no começo.
            float intro = Mathf.Clamp01(t / 0.18f);
            float scale = Mathf.Lerp(2f, 1f, 1f - (1f - intro) * (1f - intro)) * (1f + 0.1f * Mathf.Sin(intro * Mathf.PI));
            float shake = Mathf.Clamp01(1f - t / 0.4f) * (8f + 3f * tier);
            killMedal.rectTransform.localScale = Vector3.one * scale;
            killMedal.rectTransform.anchoredPosition = new Vector2(0f, 20f) + Random.insideUnitCircle * shake;
            killMedal.rectTransform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(-14f, 0f, intro));
            killTitle.rectTransform.localScale = Vector3.one * Mathf.Lerp(1.6f, 1f, Mathf.Clamp01((t - 0.08f) / 0.15f));
            killGroup.alpha = t < hold ? Mathf.Clamp01(t / 0.05f) : 1f - (t - hold) / fade;

            // Ondas de choque.
            float w1 = Mathf.Clamp01(t / 0.45f), w2 = Mathf.Clamp01((t - 0.1f) / 0.55f);
            killWave.rectTransform.localScale = Vector3.one * Mathf.Lerp(0.6f, 2.4f, w1);
            killWave2.rectTransform.localScale = Vector3.one * Mathf.Lerp(0.6f, 3f, w2);
            Color c = TierColor(tier);
            killWave.color = new Color(c.r, c.g, c.b, (1f - w1) * 0.9f);
            killWave2.color = new Color(1f, 1f, 1f, (1f - w2) * 0.5f);

            // Faíscas.
            float sparkLife = Mathf.Clamp01(t / 0.5f);
            foreach (var s in sparks)
            {
                s.rt.anchoredPosition = new Vector2(0f, 20f) + s.dir * s.speed * (1f - (1f - sparkLife) * (1f - sparkLife)) * 0.5f;
                var img = s.rt.GetComponent<Image>();
                Color sc = img.color;
                sc.a = 1f - sparkLife;
                img.color = sc;
                s.rt.localScale = new Vector3(Mathf.Lerp(1.4f, 0.3f, sparkLife), 1f, 1f);
            }

            float flashAlpha = Mathf.Clamp01(1f - t / 0.2f) * (0.1f + 0.04f * tier);
            killFlash.color = new Color(c.r, c.g, c.b, flashAlpha);
        }

        // ===================== Pausa =====================

        private void BuildPause()
        {
            RectTransform root = UiKit.Fill(canvas.transform, "Pausa");
            var dim = root.gameObject.AddComponent<Image>();
            dim.color = DarkPanel(0.82f);
            UiKit.Title(UiKit.Rect(root, "Titulo", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -170f), new Vector2(900f, 90f)), "Texto", "PAUSA", 72, Color.white, TextAnchor.UpperCenter, theme, Color.black);
            string[] labels = { "CONTINUAR", "CONTROLES", "CONFIGURAÇÕES", "MENU PRINCIPAL", "SAIR" };
            System.Action[] actions =
            {
                () => SetPaused(false),
                () => { RefreshControls(); controls.SetActive(!controls.activeSelf); },
                () => { controls.SetActive(false); settings.Open(); },
                BackToMenu, Quit
            };
            for (int i = 0; i < labels.Length; i++)
            {
                NeonButton b = UiKit.Button(root, labels[i], labels[i], new Vector2(420f, 72f), theme, theme.accent, actions[i], 24);
                ((RectTransform)b.transform).anchoredPosition = new Vector2(0f, 140f - i * 86f);
                if (i == 0) b.Primary = true;
            }

            RectTransform box = UiKit.Rect(root, "Controles", new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f),
                new Vector2(-60f, 0f), new Vector2(560f, 900f));
            UiKit.Panel(box, theme, theme.accent, true, theme.panelDark);
            controlsText = UiKit.Label(UiKit.Fill(box, "Texto", 26f), "Texto", "", 19, theme.textColor, TextAnchor.UpperLeft, theme, true);
            controls = box.gameObject;
            controls.SetActive(false);

            pause = root.gameObject;
            pause.SetActive(false);
            settings = SettingsPanel.Create(canvas.transform, theme, null);
        }

        /// <summary>Lista de controles com as teclas atuais (trocáveis nas Configurações).</summary>
        private void RefreshControls()
        {
            var lines = new System.Text.StringBuilder("<b>CONTROLES</b>\n");
            string group = null;
            foreach (KeyBindings.Entry e in KeyBindings.All)
            {
                if (e.Group != group)
                {
                    group = e.Group;
                    lines.Append($"\n<color=#{ColorUtility.ToHtmlStringRGB(theme.accent)}>{group}</color>\n");
                }
                lines.Append($"{KeyBindings.DisplayId(e.Id)}  —  {e.Label}\n");
            }
            lines.Append("\nESC  —  pausa");
            controlsText.text = lines.ToString();
        }

        /// <summary>Põe o desenho da tecla (ou o nome, se não houver desenho).</summary>
        private void SetKey(Image image, Text fallback, string id)
        {
            string path = KeyBindings.Path(id);
            Sprite sprite = theme.Key(KeyBindings.IconName(path));
            image.sprite = sprite;
            image.enabled = sprite != null;
            if (fallback != null) fallback.text = sprite != null ? "" : KeyBindings.Display(path);
        }

        private void RefreshKeys()
        {
            foreach (var h in hints) SetKey(h.key, h.keyText, h.id);
            string[] abilityKeys = { "Weapon3", "Medkit", "IceWall", "Gadget" };
            for (int i = 0; i < abilities.Count; i++) SetKey(abilities[i].key, null, abilityKeys[i]);
            string[] weaponKeys = { "Weapon1", "Weapon2" };
            for (int i = 0; i < weaponTabs.Count; i++) SetKey(weaponTabs[i].key, null, weaponKeys[i]);
        }

        // ===================== Todo quadro =====================

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame && !settings.IsOpen &&
                Time.frameCount != SettingsPanel.ClosedFrame) SetPaused(!pause.activeSelf);

            UpdateTimer();
            UpdateMatch();
            UpdateAlerts();
            UpdatePlayer();
            UpdateWeapon();
            UpdateAbilities();
            UpdateCenter();
            UpdateKillFeed();
        }

        private void UpdateTimer()
        {
            // Com modo de jogo ativo o relógio é o do round (Knockout); sem modo, o relógio da partida.
            float left = MatchState.Active && MatchState.TimeLeft >= 0f ? MatchState.TimeLeft
                : Mathf.Max(0f, matchSeconds - (Time.time - startTime));
            timer.text = $"{Mathf.FloorToInt(left / 60f):00}:{Mathf.FloorToInt(left % 60f):00}";
            int whole = Mathf.CeilToInt(left);
            if (left > 0f && left <= 10f && whole != lastTimerTick) { lastTimerTick = whole; UiKit.Play(theme.click, 0.7f); }
            timer.color = left < 30f ? Color.Lerp(Color.white, theme.nonHumanColor, 0.5f + 0.5f * Mathf.Sin(Time.time * 6f)) : Color.white;
        }

        private void UpdatePlayer()
        {
            string name = robots != null && robots.CurrentName != null ? robots.CurrentName
                : character != null && character.Current != null ? character.Current.displayName : "AGENTE";
            characterName.text = GameSession.Nickname;
            teamName.text = $"{name.ToUpperInvariant()}  ·  {(Team == Team.Humanos ? "HUMANOS" : "NÃO-HUMANOS")}";

            if (health == null) return;
            float fraction = health.Max > 0f ? Mathf.Clamp01(health.Current / health.Max) : 0f;
            healthFill.fillAmount = Mathf.MoveTowards(healthFill.fillAmount, fraction, Time.deltaTime * 2.5f);
            healthFill.color = Color.Lerp(theme.healthLow, theme.healthHigh, Mathf.InverseLerp(0.2f, 0.7f, fraction));
            healthText.text = $"{Mathf.CeilToInt(health.Current)}<size=13>/{health.Max:0}</size>";
            healthText.color = fraction < 0.3f ? theme.healthLow : Color.white;
        }

        private void UpdateWeapon()
        {
            WeaponConfig cfg = weapons != null ? weapons.CurrentConfig : null;
            if (cfg == null) return;
            weaponIcon.sprite = cfg.icon;
            weaponIcon.enabled = cfg.icon != null;
            weaponName.text = cfg.displayName.ToUpperInvariant();

            int slot = weapons.CurrentSlot;
            if (cfg.UsesAmmo)
            {
                int mag = weapons.GetMagazine(slot);
                bool low = mag <= Mathf.Max(1, cfg.magazineSize / 4);
                ammoText.text = mag.ToString("000");
                ammoText.color = low ? theme.healthLow : Color.white;
                reserveText.text = cfg.infiniteReserve ? "∞" : weapons.GetReserve(slot).ToString();
            }
            else if (cfg.kind == WeaponKind.Throwable || cfg.kind == WeaponKind.Consumable)
            {
                ammoText.text = cfg.infiniteItems ? "∞" : weapons.GetItemCount(slot).ToString();
                ammoText.color = Color.white;
                reserveText.text = "";
            }
            else
            {
                ammoText.text = "";
                reserveText.text = "";
            }
            reloadRow.SetActive(weapons.IsReloading);
            if (weapons.IsReloading) reloadFill.fillAmount = weapons.ReloadProgress;

            int[] wanted = { weapons.GetChoice(LoadoutCategory.Primary), weapons.GetChoice(LoadoutCategory.Secondary) };
            for (int i = 0; i < weaponTabs.Count; i++)
            {
                var w = weaponTabs[i];
                WeaponBinding b = weapons.GetSlot(wanted[i]);
                w.name.text = b != null && b.config != null ? b.config.displayName.ToUpperInvariant() : "";
                bool current = wanted[i] == slot;
                w.name.color = current ? Color.white : theme.dimText;
                w.underline.enabled = current;
            }
        }

        private void UpdateAbilities()
        {
            if (weapons == null) return;
            int[] wanted = { PlayerWeapons.KnifeSlot, PlayerWeapons.MedkitSlot, PlayerWeapons.IceWallSlot, weapons.GetChoice(LoadoutCategory.Gadget) };
            for (int i = 0; i < abilities.Count && i < wanted.Length; i++)
            {
                var a = abilities[i];
                if (a.slot != wanted[i])
                {
                    WeaponBinding binding = weapons.GetSlot(wanted[i]);
                    a.icon.sprite = binding != null && binding.config != null ? binding.config.icon : null;
                    a.icon.enabled = a.icon.sprite != null;
                    abilities[i] = (wanted[i], a.icon, a.key, a.count, a.frame);
                    a = abilities[i];
                }
                WeaponBinding b = weapons.GetSlot(a.slot);
                bool items = b != null && b.config != null && (b.config.kind == WeaponKind.Throwable || b.config.kind == WeaponKind.Consumable);
                a.count.text = items && !b.config.infiniteItems ? weapons.GetItemCount(a.slot).ToString() : "";
                bool current = a.slot == weapons.CurrentSlot;

                // Casa do E: mina de impulso (ícone da granada, contagem da espera; acesa = jogada, E explode).
                ConcussionMine mine = ConcussionMine.Local;
                if (i == 2 && mine != null)
                {
                    if (mine.Icon != null && a.icon.sprite != mine.Icon) { a.icon.sprite = mine.Icon; a.icon.enabled = true; }
                    a.count.text = mine.CooldownLeft > 0f ? Mathf.CeilToInt(mine.CooldownLeft).ToString() : mine.Armed ? "E!" : "";
                    a.icon.color = mine.CooldownLeft > 0f ? new Color(1f, 1f, 1f, 0.35f) : Color.white;
                    current = mine.Armed;
                }

                Color fill = current ? theme.accent : theme.panelDark;
                fill.a = current ? 0.9f : 0.7f;
                a.frame.color = fill;
            }
        }

        private void UpdateCenter()
        {
            if (weapons == null) return;
            bool hide = weapons.IsScoped || pause.activeSelf;
            crosshair.enabled = !hide;
            if (!hide)
            {
                bool head = Time.time - weapons.LastHeadshotTime < 0.15f;
                bool hit = Time.time - weapons.LastHitTime < 0.12f;
                crosshair.sprite = (hit || head) && theme.crosshairHit != null ? theme.crosshairHit : theme.crosshair;
                crosshair.color = head ? theme.accent : hit ? theme.nonHumanColor : new Color(1f, 1f, 1f, 0.9f);
                float kick = Time.time - weapons.LastShotTime < 0.08f ? 1.25f : 1f;
                crosshair.rectTransform.localScale = Vector3.one * Mathf.Lerp(crosshair.rectTransform.localScale.x, kick, 0.5f);
            }
            bool usingItem = weapons.IsUsingItem;
            itemRow.SetActive(usingItem);
            if (usingItem)
            {
                itemFill.fillAmount = weapons.ItemUseProgress;
                itemText.text = $"USANDO {weapons.CurrentConfig.displayName.ToUpperInvariant()}  {weapons.ItemUseTimeLeft:0.0}s";
            }
        }

        private void SetPaused(bool paused)
        {
            pause.SetActive(paused);
            if (!paused) controls.SetActive(false);
            PlayerInputReader.SetMenuOpen(paused);
            Cursor.lockState = paused ? CursorLockMode.None : CursorLockMode.Locked;
            Cursor.visible = paused;
            UiKit.Play(theme.click, 0.5f);
        }

        private void BackToMenu()
        {
            PlayerInputReader.SetMenuOpen(false);
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            SceneManager.LoadScene(GameSession.MenuScene);
        }

        private static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
