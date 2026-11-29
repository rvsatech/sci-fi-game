using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Rogue.UI
{
    /// <summary>
    /// Peças da interface montadas por código (uGUI): tela, painéis com borda de luz, textos, botões neon,
    /// barras, linhas de laser. Tudo usa o UiTheme.
    /// </summary>
    public static class UiKit
    {
        public static Canvas CreateCanvas(string name, int order)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = order;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            go.AddComponent<GraphicRaycaster>();
            EnsureEventSystem();
            return canvas;
        }

        /// <summary>Precisa de um EventSystem com o módulo do Input System novo (o projeto só usa ele).</summary>
        public static void EnsureEventSystem()
        {
            EventSystem existing = UnityEngine.Object.FindFirstObjectByType<EventSystem>();
            if (existing != null)
            {
                // Já tem um: garante o módulo do Input System novo com os controles padrão (mouse, teclado).
                var current = existing.GetComponent<InputSystemUIInputModule>();
                if (current == null)
                {
                    foreach (BaseInputModule old in existing.GetComponents<BaseInputModule>()) UnityEngine.Object.Destroy(old);
                    current = existing.gameObject.AddComponent<InputSystemUIInputModule>();
                }
                if (current.actionsAsset == null) current.AssignDefaultActions();
                return;
            }
            var go = new GameObject("EventSystem", typeof(EventSystem));
            // Criado por código, o módulo vem sem os controles: liga os padrão (clique, posição do mouse, rolagem).
            var module = go.AddComponent<InputSystemUIInputModule>();
            module.AssignDefaultActions();
            UnityEngine.Object.DontDestroyOnLoad(go);
        }

        public static RectTransform Rect(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax,
            Vector2 pivot, Vector2 position, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = pivot;
            rt.anchoredPosition = position;
            rt.sizeDelta = size;
            return rt;
        }

        /// <summary>Ocupa o pai inteiro (com margem).</summary>
        public static RectTransform Fill(Transform parent, string name, float margin = 0f)
        {
            RectTransform rt = Rect(parent, name, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            rt.offsetMin = new Vector2(margin, margin);
            rt.offsetMax = new Vector2(-margin, -margin);
            return rt;
        }

        /// <summary>Painel escuro com cantos cortados e borda de luz da cor pedida.</summary>
        public static Image Panel(RectTransform rt, UiTheme theme, Color glow, bool tab = false, Color? fill = null)
        {
            var image = rt.gameObject.AddComponent<Image>();
            image.sprite = tab && theme.panelTab != null ? theme.panelTab : theme.panel;
            image.type = image.sprite != null ? Image.Type.Sliced : Image.Type.Simple;
            image.color = fill ?? theme.panelColor;
            // Borda fina e discreta (não neon): só delimita o painel.
            if (glow.a > 0f) AddGlow(rt.gameObject, new Color(glow.r, glow.g, glow.b, 0.35f), 1f);
            return image;
        }

        /// <summary>Borda de luz: contorno colorido em volta da peça.</summary>
        public static Outline AddGlow(GameObject go, Color color, float size)
        {
            var outline = go.AddComponent<Outline>();
            outline.effectColor = new Color(color.r, color.g, color.b, Mathf.Min(color.a, 0.85f));
            outline.effectDistance = new Vector2(size, -size);
            return outline;
        }

        public static Text Label(Transform parent, string name, string text, int size, Color color,
            TextAnchor align, UiTheme theme, bool narrow = false)
        {
            RectTransform rt = Fill(parent, name);
            var label = rt.gameObject.AddComponent<Text>();
            label.font = (narrow ? theme.fontNarrow : theme.font) ?? theme.font ?? DefaultFont();
            label.fontSize = size;
            label.color = color;
            label.alignment = align;
            label.text = text;
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            label.raycastTarget = false;
            label.supportRichText = true;
            return label;
        }

        /// <summary>Texto de título (fonte Orbitron Black, com brilho).</summary>
        public static Text Title(Transform parent, string name, string text, int size, Color color, TextAnchor align,
            UiTheme theme, Color glow)
        {
            Text t = Label(parent, name, text, size, color, align, theme);
            if (theme.fontTitle != null) t.font = theme.fontTitle;
            TextGlow(t, glow);
            return t;
        }

        /// <summary>Botão quadrado só com ícone (engrenagem, carta, menu...).</summary>
        public static NeonButton IconButton(Transform parent, string name, Sprite icon, float size, UiTheme theme, Color glow,
            Action onClick)
        {
            NeonButton b = Button(parent, name, "", new Vector2(size, size), theme, glow, onClick);
            Image i = Icon(b.transform, "Glifo", icon, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero,
                new Vector2(size * 0.58f, size * 0.58f));
            i.color = theme.textColor;
            return b;
        }

        /// <summary>Coloca um elemento num canto/ponto da tela (âncora e pivô iguais).</summary>
        public static RectTransform Place(Component c, Vector2 anchor, Vector2 position)
        {
            var rt = (RectTransform)c.transform;
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = anchor;
            rt.anchoredPosition = position;
            return rt;
        }

        public static Font DefaultFont() => Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        /// <summary>Sombra de luz atrás do texto (brilho de neon).</summary>
        public static void TextGlow(Text text, Color color)
        {
            // Sombra escura (leitura sobre o fundo claro do espaço), sem brilho colorido.
            var shadow = text.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.75f);
            shadow.effectDistance = new Vector2(2f, -2f);
        }

        /// <summary>Botão neon: painel escuro, borda acesa, cresce e brilha com o mouse em cima, som de clique.</summary>
        public static NeonButton Button(Transform parent, string name, string text, Vector2 size, UiTheme theme,
            Color glow, Action onClick, int fontSize = 30)
        {
            RectTransform rt = Rect(parent, name, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f), Vector2.zero, size);
            var image = rt.gameObject.AddComponent<Image>();
            image.sprite = theme.button != null ? theme.button : theme.panel;
            image.type = image.sprite != null ? Image.Type.Sliced : Image.Type.Simple;
            image.color = theme.panelColor;
            var button = rt.gameObject.AddComponent<Button>();
            button.transition = Selectable.Transition.None;
            Text label = Label(rt, "Texto", text, fontSize, theme.textColor, TextAnchor.MiddleCenter, theme);
            var neon = rt.gameObject.AddComponent<NeonButton>();
            neon.Setup(theme, image, label, glow);
            if (onClick != null) button.onClick.AddListener(() => onClick());
            return neon;
        }

        /// <summary>Barra (fundo + preenchimento que vai de 0 a 1).</summary>
        public static Image Bar(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot,
            Vector2 position, Vector2 size, UiTheme theme, Color color, out Image back)
        {
            RectTransform rt = Rect(parent, name, anchorMin, anchorMax, pivot, position, size);
            back = rt.gameObject.AddComponent<Image>();
            back.sprite = theme.barBack;
            back.type = back.sprite != null ? Image.Type.Sliced : Image.Type.Simple;
            back.color = new Color(0.02f, 0.04f, 0.09f, 0.9f);
            RectTransform fillRt = Fill(rt, "Preenchimento", 3f);
            var fill = fillRt.gameObject.AddComponent<Image>();
            fill.sprite = theme.barFill;
            fill.type = Image.Type.Filled;
            fill.fillMethod = Image.FillMethod.Horizontal;
            fill.fillOrigin = 0;
            fill.fillAmount = 1f;
            fill.color = color;
            return fill;
        }

        /// <summary>Linha fina de luz (laser) que pulsa devagar.</summary>
        public static Image LaserLine(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 position,
            Vector2 size, Color color, float pulseSpeed = 1.5f)
        {
            RectTransform rt = Rect(parent, name, anchorMin, anchorMax, new Vector2(0.5f, 0.5f), position, size);
            var image = rt.gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            var shadow = rt.gameObject.AddComponent<Outline>();
            shadow.effectColor = new Color(color.r, color.g, color.b, 0.35f);
            shadow.effectDistance = new Vector2(0f, 3f);
            var pulse = rt.gameObject.AddComponent<UiPulse>();
            pulse.speed = pulseSpeed;
            return image;
        }

        public static Image Icon(Transform parent, string name, Sprite sprite, Vector2 anchorMin, Vector2 anchorMax,
            Vector2 position, Vector2 size)
        {
            RectTransform rt = Rect(parent, name, anchorMin, anchorMax, new Vector2(0.5f, 0.5f), position, size);
            var image = rt.gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.preserveAspect = true;
            image.raycastTarget = false;
            image.enabled = sprite != null;
            return image;
        }

        /// <summary>Toca um som de interface (2D).</summary>
        public static void Play(AudioClip clip, float volume = 0.6f)
        {
            if (clip == null) return;
            if (uiSource == null)
            {
                var go = new GameObject("SomInterface");
                UnityEngine.Object.DontDestroyOnLoad(go);
                uiSource = go.AddComponent<AudioSource>();
                uiSource.playOnAwake = false;
                uiSource.spatialBlend = 0f;
                uiSource.ignoreListenerPause = true;
            }
            uiSource.PlayOneShot(clip, volume);
        }

        private static AudioSource uiSource;
    }

    /// <summary>Pulsa a transparência devagar (linhas de laser, títulos).</summary>
    public sealed class UiPulse : MonoBehaviour
    {
        public float speed = 1.5f;
        public float min = 0.45f;
        private Graphic graphic;
        private float baseAlpha;
        private float offset;

        private void Awake()
        {
            graphic = GetComponent<Graphic>();
            baseAlpha = graphic != null ? graphic.color.a : 1f;
            offset = UnityEngine.Random.value * 10f;
        }

        private void Update()
        {
            if (graphic == null) return;
            Color c = graphic.color;
            c.a = baseAlpha * Mathf.Lerp(min, 1f, 0.5f + 0.5f * Mathf.Sin((Time.unscaledTime + offset) * speed * Mathf.PI));
            graphic.color = c;
        }
    }

    /// <summary>
    /// Botão neon: com o mouse em cima a borda acende e ele cresce um pouco; selecionado fica aceso de vez.
    /// </summary>
    public sealed class NeonButton : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
    {
        private UiTheme theme;
        private Image image;
        private Outline outline;
        private Color glow;
        private bool hover;
        private bool selected;
        private float scale = 1f;

        public Text Label { get; private set; }
        public Button Button { get; private set; }

        public bool Selected
        {
            get => selected;
            set { selected = value; Refresh(); }
        }

        private bool primary;

        /// <summary>Botão principal (JOGAR, COMPRAR...): sempre preenchido na cor de destaque.</summary>
        public bool Primary
        {
            get => primary;
            set { primary = value; Refresh(); }
        }

        public void Setup(UiTheme t, Image img, Text label, Color glowColor)
        {
            theme = t;
            image = img;
            Label = label;
            glow = glowColor;
            Button = GetComponent<Button>();
            outline = UiKit.AddGlow(gameObject, glow, 2f);
            Refresh();
        }

        public void SetGlow(Color color)
        {
            glow = color;
            Refresh();
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            hover = true;
            Refresh();
            if (theme != null) UiKit.Play(theme.hover, 0.25f);
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            hover = false;
            Refresh();
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (theme != null) UiKit.Play(theme.click, 0.6f);
        }

        private void Refresh()
        {
            if (image == null || theme == null) return;
            // Botão sólido: escuro normal, mais claro com o mouse; selecionado ou "principal" = preenchido na cor
            // de destaque com texto escuro (como os botões grandes do Farlight).
            bool filled = selected || Primary;
            Color fill = filled ? glow : hover ? theme.buttonHover : theme.buttonColor;
            if (filled && hover) fill = Color.Lerp(glow, Color.white, 0.18f);
            fill.a = 1f;
            image.color = fill;
            if (outline != null)
            {
                outline.effectColor = filled ? new Color(0f, 0f, 0f, 0.35f) : new Color(1f, 1f, 1f, hover ? 0.35f : 0.12f);
                outline.effectDistance = new Vector2(1f, -1f);
            }
            if (Label != null) Label.color = filled ? theme.darkText : theme.textColor;
            foreach (Image icon in GetComponentsInChildren<Image>())
                if (icon != image && icon.name == "Glifo") icon.color = filled ? theme.darkText : theme.textColor;
        }

        private void Update()
        {
            float target = hover ? 1.03f : 1f;
            scale = Mathf.MoveTowards(scale, target, Time.unscaledDeltaTime * 0.8f);
            transform.localScale = Vector3.one * scale;
        }
    }
}
