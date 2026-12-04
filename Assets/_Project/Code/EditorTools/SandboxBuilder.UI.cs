using System.Collections.Generic;
using System.IO;
using System.Linq;
using Rogue.Gameplay;
using Rogue.UI;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Rogue.EditorTools
{
    /// <summary>
    /// Interface sci-fi: tema (Kenney UI Pack Sci-Fi), ícones das armas (fotografados dos modelos do jogo),
    /// HUD da arena e a cena do menu inicial (espaço, planeta, naves, lasers e o personagem em 3D).
    /// Ordem: Sci-Fi → 3 (arena; gera os ícones) e depois Sci-Fi → 5 (menu).
    /// </summary>
    public static partial class SandboxBuilder
    {
        private const string UiPackFolder = "Assets/ThirdParty/Kenney/UIPackSciFi";
        private const string UiFolder = "Assets/_Project/Art/UI";
        private const string MenuScenePath = "Assets/_Project/Scenes/Menu.unity";
        private const string ArenaScenePath = "Assets/_Project/Scenes/Arena_SciFi.unity";

        // ===================== Tema =====================

        private static Sprite UiSprite(string relative, Vector4 border) => UiSpriteAt($"{UiPackFolder}/{relative}.png", border);

        private static Sprite UiSpriteAt(string path, Vector4 border)
        {
            if (!(AssetImporter.GetAtPath(path) is TextureImporter importer))
            {
                Debug.LogWarning($"[Sci-Fi] Peça do UI Pack não encontrada: {path}");
                return null;
            }
            if (importer.textureType != TextureImporterType.Sprite || importer.spriteBorder != border || importer.mipmapEnabled)
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.spriteBorder = border;
                importer.alphaIsTransparency = true;
                importer.mipmapEnabled = false;
                importer.filterMode = FilterMode.Bilinear;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        /// <summary>Importa todas as imagens de uma pasta como Sprite e devolve nomes + sprites (para o tema).</summary>
        private static void LoadSpriteFolder(string folder, string skipSuffix, out string[] names, out Sprite[] sprites)
        {
            var nameList = new List<string>();
            var spriteList = new List<Sprite>();
            if (AssetDatabase.IsValidFolder(folder))
            {
                AssetDatabase.StartAssetEditing();
                var paths = new List<string>();
                try
                {
                    foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { folder }))
                    {
                        string path = AssetDatabase.GUIDToAssetPath(guid);
                        string n = Path.GetFileNameWithoutExtension(path);
                        if (skipSuffix != null && n.EndsWith(skipSuffix)) continue;
                        paths.Add(path);
                        if (AssetImporter.GetAtPath(path) is TextureImporter importer && importer.textureType != TextureImporterType.Sprite)
                        {
                            importer.textureType = TextureImporterType.Sprite;
                            importer.spriteImportMode = SpriteImportMode.Single;
                            importer.alphaIsTransparency = true;
                            importer.mipmapEnabled = false;
                            importer.textureCompression = TextureImporterCompression.Uncompressed;
                            importer.SaveAndReimport();
                        }
                    }
                }
                finally
                {
                    AssetDatabase.StopAssetEditing();
                }
                foreach (string path in paths)
                {
                    Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                    if (sprite == null) continue;
                    nameList.Add(Path.GetFileNameWithoutExtension(path));
                    spriteList.Add(sprite);
                }
            }
            else Debug.LogWarning($"[Sci-Fi] Pasta de imagens não encontrada: {folder}");
            names = nameList.ToArray();
            sprites = spriteList.ToArray();
        }

        private static UiTheme GetUiTheme()
        {
            EnsureFolder(UiFolder);
            UiTheme theme = LoadOrCreate<UiTheme>($"{UiFolder}/UiTheme.asset", out _);
            // Fontes: Orbitron (Google Fonts, OFL) nos títulos e textos; Kenney Future se a Orbitron faltar.
            theme.fontTitle = AssetDatabase.LoadAssetAtPath<Font>("Assets/ThirdParty/Fonts/Orbitron/Orbitron-Black.ttf");
            theme.font = AssetDatabase.LoadAssetAtPath<Font>("Assets/ThirdParty/Fonts/Orbitron/Orbitron-Bold.ttf")
                         ?? AssetDatabase.LoadAssetAtPath<Font>($"{UiPackFolder}/Font/Kenney Future.ttf");
            theme.fontNarrow = AssetDatabase.LoadAssetAtPath<Font>("Assets/ThirdParty/Fonts/Orbitron/Orbitron-Medium.ttf")
                               ?? AssetDatabase.LoadAssetAtPath<Font>($"{UiPackFolder}/Font/Kenney Future Narrow.ttf");
            if (theme.fontTitle == null) theme.fontTitle = theme.font;
            LoadSpriteFolder("Assets/ThirdParty/Kenney/GameIcons", null, out theme.iconNames, out theme.iconSprites);
            LoadSpriteFolder("Assets/ThirdParty/Kenney/InputPrompts", "_outline", out theme.keyNames, out theme.keySprites);
            theme.panel = UiSprite("Extra/panel_glass_notches", new Vector4(18f, 18f, 18f, 18f));
            theme.panelTab = UiSprite("Extra/panel_glass_notch_tr", new Vector4(18f, 18f, 18f, 18f));
            theme.button = UiSprite("Extra/button_rectangle_depth", new Vector4(16f, 20f, 16f, 16f));
            theme.barBack = UiSprite("Extra/bar_shadow_square_large", new Vector4(6f, 6f, 6f, 6f));
            theme.barFill = UiSprite("Grey/bar_square_gloss_large", new Vector4(6f, 6f, 6f, 6f));
            theme.crosshair = UiSprite("Extra/crosshair_a", Vector4.zero);
            theme.crosshairHit = UiSprite("Extra/crosshair_c", Vector4.zero);
            // Paleta "NEBULOSA SOLAR" (cores que conversam: base fria do espaço + luz quente de estrela + acentos de planetas).
            Color H(string hex) { ColorUtility.TryParseHtmlString(hex, out Color c); return c; }
            Color vacuo = H("#0B1020");      // fundo mais escuro
            Color ardosia = H("#16213A");    // painéis
            Color aco = H("#24304D");        // botões
            Color acoClaro = H("#33436A");   // botão com o mouse em cima
            Color poeira = H("#9AA8C2");     // texto secundário
            Color lunar = H("#F2F4FA");      // texto principal
            Color ambar = H("#FFB547");      // destaque / ação (JOGAR, abas, selecionado)
            Color gelo = H("#6FC3FF");       // humanos / informação
            Color marte = H("#FF6B57");      // não-humanos / perigo / vida baixa
            Color nebulosa = H("#A98BFF");   // premium (Gravicoin) / raro
            Color aurora = H("#5EE6A0");     // vida cheia / sucesso
            theme.panelColor = new Color(ardosia.r, ardosia.g, ardosia.b, 0.92f);
            theme.panelDark = new Color(vacuo.r, vacuo.g, vacuo.b, 0.95f);
            theme.buttonColor = aco;
            theme.buttonHover = acoClaro;
            theme.accent = ambar;
            theme.secondary = gelo;
            theme.humanColor = gelo;
            theme.nonHumanColor = marte;
            theme.textColor = lunar;
            theme.darkText = vacuo;
            theme.dimText = poeira;
            theme.healthHigh = aurora;
            theme.healthLow = marte;
            theme.orbocoinColor = ambar;
            theme.gravicoinColor = nebulosa;

            // Cursor do mouse (Kenney UI Pack): tipo Cursor, ponta no canto de cima.
            string cursorPath = $"{UiPackFolder}/Extra/cursor_b.png";
            if (AssetImporter.GetAtPath(cursorPath) is TextureImporter cursorImporter && cursorImporter.textureType != TextureImporterType.Cursor)
            {
                cursorImporter.textureType = TextureImporterType.Cursor;
                cursorImporter.isReadable = true;
                cursorImporter.mipmapEnabled = false;
                cursorImporter.textureCompression = TextureImporterCompression.Uncompressed;
                cursorImporter.SaveAndReimport();
            }
            theme.cursor = AssetDatabase.LoadAssetAtPath<Texture2D>(cursorPath);
            theme.cursorHotspot = new Vector2(2f, 2f);

            theme.hover = AssetDatabase.LoadAssetAtPath<AudioClip>($"{SciFiSoundFolder}/ui_passar.ogg");
            theme.click = AssetDatabase.LoadAssetAtPath<AudioClip>($"{SciFiSoundFolder}/ui_clique.ogg");
            theme.confirm = AssetDatabase.LoadAssetAtPath<AudioClip>($"{SciFiSoundFolder}/ui_confirmar.ogg");
            theme.ambience = AssetDatabase.LoadAssetAtPath<AudioClip>($"{SciFiSoundFolder}/menu_ambiente.ogg");
            theme.killmarks = new Sprite[5];
            for (int i = 0; i < 5; i++) theme.killmarks[i] = UiSpriteAt($"{UiFolder}/Killmarks/killmark_{i + 1}.png", Vector4.zero);
            theme.killWave = UiSpriteAt($"{UiFolder}/Killmarks/killmark_onda.png", Vector4.zero);
            theme.killSpark = UiSpriteAt($"{UiFolder}/Killmarks/killmark_faisca.png", Vector4.zero);
            theme.killImpact = new AudioClip[5];
            theme.killVoice = new AudioClip[5];
            for (int i = 0; i < 5; i++)
            {
                theme.killImpact[i] = AssetDatabase.LoadAssetAtPath<AudioClip>($"{SciFiSoundFolder}/abate_impacto_{i + 1}.ogg");
                theme.killVoice[i] = AssetDatabase.LoadAssetAtPath<AudioClip>($"{SciFiSoundFolder}/anuncio_{i + 1}.ogg");
            }
            EditorUtility.SetDirty(theme);
            return theme;
        }

        // ===================== Ícones das armas =====================

        /// <summary>Fotografa o modelo da arma (de lado, fundo transparente) e salva como imagem em Art/UI/Icones.</summary>
        private static Sprite RenderIcon(Transform source, string fileName)
        {
            if (source == null) return null;
            const int layer = 31;
            const int width = 512, height = 256;
            string folder = $"{UiFolder}/Icones";
            EnsureFolder(folder);

            GameObject clone = Object.Instantiate(source.gameObject);
            clone.SetActive(true);
            clone.transform.SetPositionAndRotation(new Vector3(0f, -1000f, 0f), Quaternion.identity);
            clone.transform.localScale = source.lossyScale;
            foreach (Transform t in clone.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
            foreach (TrailRenderer trail in clone.GetComponentsInChildren<TrailRenderer>(true)) trail.enabled = false;
            foreach (Light l in clone.GetComponentsInChildren<Light>(true)) l.enabled = false;

            Renderer[] renderers = clone.GetComponentsInChildren<Renderer>()
                .Where(r => r.enabled && r.gameObject.activeInHierarchy && !(r is TrailRenderer) && !(r is ParticleSystemRenderer) && !(r is LineRenderer))
                .ToArray();
            if (renderers.Length == 0)
            {
                Object.DestroyImmediate(clone);
                return null;
            }
            Bounds b = renderers[0].bounds;
            foreach (Renderer r in renderers) b.Encapsulate(r.bounds);

            // Câmera de lado (olhando para -X: o cano, que aponta para +Z, fica para a direita da imagem).
            var camGo = new GameObject("Camera_Icone");
            var cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(1f, 0f, 1f, 0f); // magenta: vira transparente depois
            cam.cullingMask = 1 << layer;
            cam.allowHDR = false;
            cam.allowMSAA = false;
            cam.transform.position = b.center + Vector3.right * 6f + Vector3.up * 0.0f;
            cam.transform.rotation = Quaternion.LookRotation(Vector3.left, Vector3.up);
            cam.nearClipPlane = 0.01f;
            cam.farClipPlane = 20f;
            float aspect = width / (float)height;
            cam.orthographicSize = Mathf.Max(b.size.y * 0.5f, b.size.z * 0.5f / aspect) * 1.12f;

            var lightGo = new GameObject("Luz_Icone");
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.6f;
            light.transform.rotation = Quaternion.Euler(30f, -60f, 0f);

            var rt = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = rt;
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            texture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            texture.Apply();
            RenderTexture.active = previous;
            cam.targetTexture = null;
            RenderTexture.ReleaseTemporary(rt);

            // Fundo magenta (ou já transparente) vira transparente.
            Color32[] pixels = texture.GetPixels32();
            for (int i = 0; i < pixels.Length; i++)
            {
                Color32 p = pixels[i];
                bool magenta = p.r > 200 && p.b > 200 && p.g < 70;
                if (magenta || p.a == 0) pixels[i] = new Color32(0, 0, 0, 0);
                else if (p.r > 150 && p.b > 150 && p.g < 110) pixels[i] = new Color32((byte)(p.g + 20), p.g, (byte)(p.g + 20), 160); // borda
            }
            texture.SetPixels32(pixels);
            texture.Apply();

            string path = $"{folder}/{fileName}.png";
            File.WriteAllBytes(path, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            Object.DestroyImmediate(camGo);
            Object.DestroyImmediate(lightGo);
            Object.DestroyImmediate(clone);

            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            if (AssetImporter.GetAtPath(path) is TextureImporter importer)
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.alphaIsTransparency = true;
                importer.mipmapEnabled = false;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        /// <summary>Ícone + texto de cada arma/item (usados no menu e no HUD).</summary>
        private static void MakeWeaponIcons(IEnumerable<(WeaponConfig config, Transform model)> items)
        {
            var texts = new Dictionary<string, string>
            {
                { "UMP", "Submetralhadora automática. Boa em tudo, sem ser a melhor em nada." },
                { "AWP", "Rifle de precisão com luneta (botão direito). Um tiro, uma queda." },
                { "Doze", "Escopeta de bomba: 8 chumbos, arrasa de perto, fraca de longe." },
                { "Pistola", "Pistola semiautomática. Leve: você corre mais rápido com ela." },
                { "RifleDePlasma", "Rifle automático de plasma verde. Cadência alta e coice baixo." },
                { "LaserDeFeixe", "Dispara um feixe vermelho contínuo. Fraco por tiro, mortal se não soltar." },
                { "CanhaoDeIons", "Canhão de íons: tiro azul pesado e exato. Recarrega devagar." },
                { "EscopetaDePulso", "7 pulsos de energia roxa. Feita para combate a curta distância." },
                { "PistolaBlaster", "Pistola de energia rápida, tiro a tiro. Rastro laranja." },
                { "Granada", "Explode depois de 2,5 s. Dano em área; quica nas paredes." },
                { "Flash", "Cega quem olhar para ela. De costas, quase não afeta." },
                { "Smoke", "Nuvem densa que bloqueia a visão por 25 s." },
                { "Karambit", "Sabre de luz. Corta forte e defende no botão direito." },
                { "KitMedico", "Cura parte da vida. Você anda devagar enquanto usa." },
                { "Gelo", "Barreira de energia: um escudo que bloqueia tiros." },
            };
            foreach (var (config, model) in items)
            {
                if (config == null) continue;
                string file = Path.GetFileNameWithoutExtension(AssetDatabase.GetAssetPath(config));
                Sprite icon = RenderIcon(model, "Icone_" + file);
                if (icon != null) config.icon = icon;
                if (texts.TryGetValue(file, out string text)) config.description = text;
                EditorUtility.SetDirty(config);
            }
        }

        /// <summary>HUD novo na arena (o antigo fica no F1).</summary>
        private static void AddGameHud(UiTheme theme, PlayerWeapons weapons, PlayerHealth health, PlayerCharacter character,
            RobotBodies robots)
        {
            var hud = new GameObject("HUD_SciFi").AddComponent<GameHud>();
            Assign(hud, "theme", theme);
            Assign(hud, "weapons", weapons);
            Assign(hud, "health", health);
            Assign(hud, "character", character);
            Assign(hud, "robots", robots);
        }

        // ===================== Menu inicial =====================

        [MenuItem("Sci-Fi/5. Montar menu inicial", priority = 5)]
        public static void BuildMenuScene()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ArenaScenePath) == null)
                Debug.LogWarning("[Sci-Fi] Monte a arena antes (Sci-Fi → 3): ela gera os ícones das armas.");

            UiTheme theme = GetUiTheme();
            MenuCatalog catalog = BuildCatalog(theme);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Luz: pouca, azulada (espaço), com luz de recorte no personagem.
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.16f, 0.2f, 0.34f);
            RenderSettings.ambientEquatorColor = new Color(0.08f, 0.1f, 0.18f);
            RenderSettings.ambientGroundColor = new Color(0.03f, 0.03f, 0.06f);
            RenderSettings.skybox = null;
            RenderSettings.fog = false;

            var sun = new GameObject("Luz_Estrela").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(0.85f, 0.9f, 1f);
            sun.intensity = 1.1f;
            sun.transform.rotation = Quaternion.Euler(25f, 60f, 0f);
            RenderSettings.sun = sun;

            // Câmera.
            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = camGo.AddComponent<Camera>();
            camGo.AddComponent<AudioListener>();
            cam.transform.position = new Vector3(0f, 1.4f, -3.9f); // perto: personagem grande na tela
            cam.transform.rotation = Quaternion.LookRotation(new Vector3(0f, 1.05f, 0f) - cam.transform.position);
            cam.fieldOfView = 42f;
            SciFi.EditorTools.LookTestSceneBuilder.SetupRogueCamera(cam);
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.004f, 0.008f, 0.025f);
            cam.farClipPlane = 600f;

            // Pós-processamento forte no brilho (lasers, sabre, bordas da interface).
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            Bloom bloom = profile.Add<Bloom>(true);
            bloom.threshold.Override(0.85f);
            bloom.intensity.Override(1.2f);
            bloom.scatter.Override(0.72f);
            Tonemapping tone = profile.Add<Tonemapping>(true);
            tone.mode.Override(TonemappingMode.ACES);
            ColorAdjustments color = profile.Add<ColorAdjustments>(true);
            color.saturation.Override(15f);
            color.postExposure.Override(0.2f);
            Vignette vignette = profile.Add<Vignette>(true);
            vignette.intensity.Override(0.38f);
            string profilePath = $"{UiFolder}/Menu_PosProcessamento.asset";
            AssetDatabase.DeleteAsset(profilePath);
            AssetDatabase.CreateAsset(profile, profilePath);
            var volume = new GameObject("PosProcessamento").AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = profile;

            // Fundo espacial.
            var backdrop = new GameObject("Espaco").AddComponent<SpaceBackdrop>();
            backdrop.transform.position = cam.transform.position;
            Assign(backdrop, "catalog", catalog);

            // Plataforma de holograma com o personagem.
            Transform stage = new GameObject("Plataforma").transform;
            stage.position = Vector3.zero;
            Cylinder("Base", stage, new Vector3(0f, 0.07f, 0f), new Vector3(2.3f, 0.07f, 2.3f), catalog.platformMaterial);
            // Anel de luz: disco um pouco maior e logo abaixo do topo da base — só a borda aparece.
            Cylinder("Anel", stage, new Vector3(0f, 0.125f, 0f), new Vector3(2.42f, 0.012f, 2.42f), catalog.ringMaterial);
            foreach (Transform t in stage.GetComponentsInChildren<Transform>()) t.localRotation = Quaternion.identity;

            // Vagas do esquadrão (as 2 dos lados: "+ CONVIDAR").
            var invites = new List<Transform>();
            foreach (float side in new[] { -1.65f, 1.65f })
            {
                Transform pad = new GameObject(side < 0f ? "Vaga_Esquerda" : "Vaga_Direita").transform;
                pad.position = new Vector3(side, 0f, 0.8f);
                Cylinder("Base", pad, new Vector3(0f, 0.07f, 0f), new Vector3(1.8f, 0.07f, 1.8f), catalog.platformMaterial);
                Cylinder("Anel", pad, new Vector3(0f, 0.125f, 0f), new Vector3(1.9f, 0.012f, 1.9f), catalog.ringMaterial);
                foreach (Transform t in pad.GetComponentsInChildren<Transform>()) t.localRotation = Quaternion.identity;
                invites.Add(pad);
            }

            var anchor = new GameObject("Personagem").transform;
            anchor.SetParent(stage, false);
            anchor.localPosition = new Vector3(0f, 0.15f, 0f);
            Vector3 toCamera = cam.transform.position - anchor.position;
            toCamera.y = 0f;
            anchor.rotation = Quaternion.LookRotation(toCamera.normalized, Vector3.up);

            var key = new GameObject("Luz_Frente").AddComponent<Light>();
            key.type = LightType.Spot;
            key.color = new Color(1f, 0.97f, 0.92f);
            key.intensity = 6f;
            key.range = 12f;
            key.spotAngle = 32f; // só no personagem (não estoura a plataforma)
            key.transform.position = new Vector3(-1.6f, 3.2f, -3.2f);
            key.transform.rotation = Quaternion.LookRotation(stage.position + Vector3.up - key.transform.position);
            var rim = new GameObject("Luz_Recorte").AddComponent<Light>();
            rim.type = LightType.Point;
            rim.color = new Color(0.3f, 0.75f, 1f);
            rim.intensity = 6f;
            rim.range = 6f;
            rim.transform.position = stage.position + new Vector3(0.4f, 2.2f, 1.4f);
            var flash = new GameObject("Luz_Teleporte").AddComponent<Light>();
            flash.type = LightType.Point;
            flash.color = new Color(0.35f, 0.8f, 1f);
            flash.intensity = 1.5f;
            flash.range = 4f;
            flash.transform.SetParent(stage, false);
            flash.transform.localPosition = new Vector3(0f, 0.6f, -0.6f);

            var preview = new GameObject("Previa_Personagem").AddComponent<CharacterPreview>();
            Assign(preview, "catalog", catalog);
            Assign(preview, "anchor", anchor);
            Assign(preview, "flashLight", flash);

            // EventSystem salvo na cena, com o módulo do Input System novo e os controles padrão (mouse e teclado).
            var eventSystem = new GameObject("EventSystem", typeof(UnityEngine.EventSystems.EventSystem));
            var uiModule = eventSystem.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
            uiModule.AssignDefaultActions();

            var menu = new GameObject("Menu").AddComponent<MainMenu>();
            Assign(menu, "catalog", catalog);
            Assign(menu, "preview", preview);
            AssignArray(menu, "invitePoints", invites.ToArray());

            EditorSceneManager.SaveScene(scene, MenuScenePath);
            PutMenuFirstInBuild();
            AssetDatabase.SaveAssets();
            Debug.Log("[Sci-Fi] Menu inicial criado (Scenes/Menu). Aperte Play nele: JOGAR → time → personagem → equipamento → PRONTO.");
        }

        private static void PutMenuFirstInBuild()
        {
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            scenes.RemoveAll(s => s.path == MenuScenePath);
            scenes.Insert(0, new EditorBuildSettingsScene(MenuScenePath, true));
            if (!scenes.Exists(s => s.path == ArenaScenePath) && AssetDatabase.LoadAssetAtPath<SceneAsset>(ArenaScenePath) != null)
                scenes.Insert(1, new EditorBuildSettingsScene(ArenaScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        /// <summary>Catálogo do menu: personagens (com esqueleto humano para a prévia), armas e cenário.</summary>
        private static MenuCatalog BuildCatalog(UiTheme theme)
        {
            MenuCatalog catalog = LoadOrCreate<MenuCatalog>($"{UiFolder}/MenuCatalog.asset", out _);
            catalog.theme = theme;
            string avatars = $"{UiFolder}/Avatares";
            EnsureFolder(avatars);

            // Humanos: os agentes do Personagens.asset.
            var roster = AssetDatabase.LoadAssetAtPath<CharacterRoster>("Assets/_Project/Config/Personagens/Personagens.asset");
            catalog.roster = roster;
            var humans = new List<MenuCatalog.CharacterEntry>();
            if (roster != null)
            {
                for (int i = 0; i < roster.Count; i++)
                {
                    CharacterDefinition def = roster.Get(i);
                    if (def == null || def.model == null) continue;
                    humans.Add(new MenuCatalog.CharacterEntry
                    {
                        name = def.displayName,
                        description = string.IsNullOrEmpty(def.description) ? "Agente da frota humana." : def.description,
                        prefab = def.model,
                        bodyHeight = def.bodyHeight,
                        rosterIndex = i,
                        // Loja: os 4 primeiros vêm liberados; os outros custam Orbocoin. Skins extras: 300 cada.
                        price = i < 4 ? 0 : 800 + (i - 4) * 400,
                        skinPrice = 300,
                        avatar = SaveAvatar(BuildHumanPreviewAvatar(def.model), $"{avatars}/Avatar_{def.id}.asset")
                    });
                }
            }
            catalog.humans = humans.ToArray();

            // Não-humanos: os mesmos corpos do Mixamo da arena (P / time Não-Humanos), na mesma ordem.
            int[] prices = { 0, 800, 1000, 150 };
            bool[] premium = { false, false, false, true };
            int robotIndex = 0;
            var list = new[]
            {
                ("Robô Y", "Y_Bot", 1.8f, new Color(0.22f, 0.24f, 0.29f), new Color(1f, 0.45f, 0.1f), "Unidade de assalto. Blindagem escura e juntas de energia laranja."),
                ("Robô X", "X_Bot", 1.75f, new Color(0.85f, 0.87f, 0.9f), new Color(1f, 0.18f, 0.25f), "Modelo de infiltração. Leve, branco e de olhos vermelhos."),
                ("Alien 1", "Alien_Ch44", 1.85f, Color.white, Color.black, "Visitante de outro sistema. Ninguém sabe o que ele quer."),
                ("Alien 2", "Alien_Ch50", 1.9f, Color.white, Color.black, "Caçador alienígena. Alto, silencioso e paciente."),
            };
            var nonHumans = new List<MenuCatalog.CharacterEntry>();
            foreach (var (name, file, height, tint, glow, description) in list)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/ThirdParty/Mixamo/{file}.fbx");
                if (prefab == null) continue;
                nonHumans.Add(new MenuCatalog.CharacterEntry
                {
                    name = name, description = description, prefab = prefab, bodyHeight = height, rosterIndex = -1,
                    bodyTint = tint, glowColor = glow, price = prices[Mathf.Min(robotIndex, prices.Length - 1)],
                    premium = premium[Mathf.Min(robotIndex++, premium.Length - 1)],
                    avatar = SaveAvatar(BuildMixamoAvatar(prefab), $"{avatars}/Avatar_{file}.asset")
                });
            }
            catalog.nonHumans = nonHumans.ToArray();
            catalog.toonTemplate = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialFolder}/M_Toon_Base.mat");
            catalog.idleController = BuildIdleController();
            catalog.humanMenuClips = MenuLegacyClips();
            catalog.backgroundImage = MenuBackgroundImage();
            catalog.saberPrefab = BuildMenuSaber();

            // Armas (mesmos arquivos da arena; a posição na lista do PlayerWeapons vem do 'slot' de cada uma).
            WeaponConfig W(string file) => AssetDatabase.LoadAssetAtPath<WeaponConfig>($"{WeaponConfigFolder}/{file}.asset");
            WeaponConfig[] Some(params string[] files) => files.Select(W).Where(c => c != null).ToArray();
            catalog.primaries = Some("UMP", "RifleDePlasma", "LaserDeFeixe", "EscopetaDePulso", "Doze", "AWP", "CanhaoDeIons");
            catalog.secondaries = Some("Pistola", "PistolaBlaster");
            catalog.gadgets = Some("Granada", "Flash", "Smoke");
            catalog.fixedItems = Some("Karambit", "KitMedico", "Gelo");

            // Cenário.
            string kay = "Assets/ThirdParty/KayKit/SpaceBaseBits";
            catalog.ships = new[] { "spacetruck", "lander_A", "spacetruck_large", "lander_B" }
                .Select(n => AssetDatabase.LoadAssetAtPath<GameObject>($"{kay}/{n}.fbx")).Where(g => g != null).ToArray();
            catalog.planetMaterial = ToonColor("M_Menu_Planeta", new Color(0.32f, 0.3f, 0.62f), new Color(0.4f, 0.7f, 1f), 0.6f);
            catalog.atmosphereMaterial = ShieldMaterial("M_Menu_Atmosfera", new Color(0.3f, 0.65f, 1f, 0.5f));
            if (catalog.atmosphereMaterial != null)
            {
                catalog.atmosphereMaterial.SetFloat("_HexStrength", 0f);
                catalog.atmosphereMaterial.SetFloat("_LineStrength", 0f);
                catalog.atmosphereMaterial.SetFloat("_RimPower", 3.5f);
                EditorUtility.SetDirty(catalog.atmosphereMaterial);
            }
            catalog.glowMaterial = GetAdditiveMaterial("M_Menu_Brilho", Color.white);
            catalog.ringMaterial = GetUnlitMaterial("M_Menu_Anel", new Color(0.3f, 1.2f, 2.6f));
            catalog.platformMaterial = ToonColor("M_Menu_Plataforma", new Color(0.09f, 0.1f, 0.14f), new Color(0.3f, 0.8f, 1f), 0.5f);

            EditorUtility.SetDirty(catalog);
            return catalog;
        }

        private static Material ToonColor(string name, Color color, Color rim, float rimStrength)
        {
            string path = $"{MaterialFolder}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            Shader toon = Shader.Find("SciFi/Toon");
            if (m == null && toon != null) { m = new Material(toon); AssetDatabase.CreateAsset(m, path); }
            if (m == null) return null;
            m.SetColor("_BaseColor", color);
            m.SetColor("_RimColor", rim);
            m.SetFloat("_RimStrength", rimStrength);
            m.SetFloat("_OutlineWidth", 0f);
            EditorUtility.SetDirty(m);
            return m;
        }

        private static Avatar SaveAvatar(Avatar avatar, string path)
        {
            if (avatar == null) return null;
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(avatar, path);
            return avatar;
        }

        /// <summary>Esqueleto humano de um agente (mesmos ossos do manequim).</summary>
        private static Avatar BuildHumanPreviewAvatar(GameObject prefab)
        {
            GameObject instance = Object.Instantiate(prefab);
            instance.name = prefab.name;
            Avatar avatar = BuildMannequinAvatar(instance.transform, out _);
            Object.DestroyImmediate(instance);
            if (avatar != null) avatar.name = "Avatar_" + prefab.name;
            return avatar;
        }

        private static readonly (string human, string mixamo)[] MixamoHumanMap =
        {
            ("Hips", "Hips"), ("Spine", "Spine"), ("Chest", "Spine1"), ("UpperChest", "Spine2"), ("Neck", "Neck"), ("Head", "Head"),
            ("LeftShoulder", "LeftShoulder"), ("LeftUpperArm", "LeftArm"), ("LeftLowerArm", "LeftForeArm"), ("LeftHand", "LeftHand"),
            ("RightShoulder", "RightShoulder"), ("RightUpperArm", "RightArm"), ("RightLowerArm", "RightForeArm"), ("RightHand", "RightHand"),
            ("LeftUpperLeg", "LeftUpLeg"), ("LeftLowerLeg", "LeftLeg"), ("LeftFoot", "LeftFoot"), ("LeftToes", "LeftToeBase"),
            ("RightUpperLeg", "RightUpLeg"), ("RightLowerLeg", "RightLeg"), ("RightFoot", "RightFoot"), ("RightToes", "RightToeBase"),
        };

        /// <summary>Esqueleto humano de um personagem do Mixamo (nomes "mixamorig:Hips"...; está em pose T).</summary>
        private static Avatar BuildMixamoAvatar(GameObject prefab)
        {
            GameObject instance = Object.Instantiate(prefab);
            instance.name = prefab.name;
            Transform[] all = instance.GetComponentsInChildren<Transform>(true);
            Transform Find(string suffix) => all.FirstOrDefault(t => t.name == suffix || t.name.EndsWith(":" + suffix));

            var map = new List<(string, string)>(MixamoHumanMap);
            foreach (string side in new[] { "Left", "Right" })
            {
                foreach (var (finger, mix) in new[] { ("Thumb", "Thumb"), ("Index", "Index"), ("Middle", "Middle"), ("Ring", "Ring"), ("Little", "Pinky") })
                {
                    map.Add(($"{side} {finger} Proximal", $"{side}Hand{mix}1"));
                    map.Add(($"{side} {finger} Intermediate", $"{side}Hand{mix}2"));
                    map.Add(($"{side} {finger} Distal", $"{side}Hand{mix}3"));
                }
            }

            var human = new List<HumanBone>();
            foreach (var (humanName, mixamo) in map)
            {
                Transform t = Find(mixamo);
                if (t == null) continue;
                var hb = new HumanBone { humanName = humanName, boneName = t.name };
                hb.limit.useDefaultValues = true;
                human.Add(hb);
            }
            Avatar avatar = null;
            if (human.Any(h => h.humanName == "Hips"))
            {
                SkeletonBone[] skeleton = all.Select(t => new SkeletonBone
                {
                    name = t.name, position = t.localPosition, rotation = t.localRotation, scale = t.localScale
                }).ToArray();
                var description = new HumanDescription
                {
                    human = human.ToArray(), skeleton = skeleton,
                    upperArmTwist = 0.5f, lowerArmTwist = 0.5f, upperLegTwist = 0.5f, lowerLegTwist = 0.5f,
                    armStretch = 0.05f, legStretch = 0.05f, feetSpacing = 0f, hasTranslationDoF = false
                };
                avatar = AvatarBuilder.BuildHumanAvatar(instance, description);
                if (avatar == null || !avatar.isValid || !avatar.isHuman)
                {
                    Debug.LogWarning($"[Sci-Fi] Esqueleto humano inválido para {prefab.name} (a prévia fica parada).");
                    avatar = null;
                }
                else avatar.name = "Avatar_" + prefab.name;
            }
            Object.DestroyImmediate(instance);
            return avatar;
        }

        /// <summary>
        /// Animações do menu (Mixamo, humanoides): o boneco alterna entre elas sozinho, com transição suave.
        /// Ordem: parado com o sabre → guerreiro → parado com o sabre → vitória. Sem os arquivos, usa o
        /// Idle_Loop da Universal Animation Library. O estado do sabre tem a tag "Sabre" (mostra o sabre na mão).
        /// </summary>
        private static RuntimeAnimatorController BuildIdleController()
        {
            AnimationClip saber = MenuClip("Menu_Idle_Sabre");
            AnimationClip warrior = MenuClip("Menu_Guerreiro");
            AnimationClip victory = MenuClip("Menu_Vitoria");

            AnimationClip idle = null;
            foreach (string guid in AssetDatabase.FindAssets("UAL1_Standard"))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!path.EndsWith(".fbx")) continue;
                idle = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>()
                    .FirstOrDefault(c => c.name == "Idle_Loop" && c.isHumanMotion);
                if (idle != null) break;
            }

            // Sequência (clipe, quantas voltas, tag).
            var steps = new List<(AnimationClip clip, float loops, string tag)>();
            if (saber != null) steps.Add((saber, 2f, "Sabre"));
            if (warrior != null) steps.Add((warrior, 1.5f, ""));
            if (saber != null && (warrior != null || victory != null)) steps.Add((saber, 2f, "Sabre"));
            if (victory != null) steps.Add((victory, 1f, ""));
            if (steps.Count == 0 && idle != null) steps.Add((idle, 1f, ""));
            if (steps.Count == 0)
            {
                Debug.LogWarning("[Sci-Fi] Nenhuma animação parada para o menu: a prévia fica parada.");
                return null;
            }

            string controllerPath = $"{UiFolder}/Previa_Parado.controller";
            AssetDatabase.DeleteAsset(controllerPath);
            AnimatorController controller = AnimatorController.CreateAnimatorControllerAtPath(controllerPath);
            AnimatorStateMachine machine = controller.layers[0].stateMachine;

            var states = new List<AnimatorState>();
            for (int i = 0; i < steps.Count; i++)
            {
                AnimatorState state = machine.AddState($"{i + 1}_{steps[i].clip.name}", new Vector3(260f, 60f * i, 0f));
                state.motion = steps[i].clip;
                state.tag = steps[i].tag;
                states.Add(state);
            }
            machine.defaultState = states[0];

            if (states.Count > 1)
                for (int i = 0; i < states.Count; i++)
                {
                    AnimatorStateTransition go = states[i].AddTransition(states[(i + 1) % states.Count]);
                    go.hasExitTime = true;
                    go.exitTime = steps[i].loops;
                    go.hasFixedDuration = true;
                    go.duration = 0.45f;
                }
            return controller;
        }

        /// <summary>
        /// Animações do menu já convertidas para o esqueleto dos agentes (as mesmas que o jogo usa): no menu elas
        /// tocam direto nos ossos. O mapa humano montado por agente deixava o boneco torto (pés, quadril, tronco).
        /// </summary>
        private static AnimationClip[] MenuLegacyClips()
        {
            ConvertMixamoAnimations(false); // garante os .anim convertidos (só converte o que mudou)
            var clips = new List<AnimationClip>();
            foreach (string name in new[] { "Menu_Idle_Sabre", "Menu_Guerreiro", "Menu_Vitoria" })
            {
                var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>($"{MixamoClipFolder}/{name}.anim");
                if (clip != null) clips.Add(clip);
            }
            return clips.ToArray();
        }

        /// <summary>Imagem fixa de fundo do menu: Art/UI/Fundo_Menu.png ou .jpg (vira Sprite sozinha). Sem ela, null.</summary>
        private static Sprite MenuBackgroundImage()
        {
            foreach (string ext in new[] { "png", "jpg", "jpeg" })
            {
                string path = $"{UiFolder}/Fundo_Menu.{ext}";
                if (AssetImporter.GetAtPath(path) is not TextureImporter importer) continue;
                if (importer.textureType != TextureImporterType.Sprite || importer.maxTextureSize < 4096 ||
                    importer.textureCompression != TextureImporterCompression.CompressedHQ)
                {
                    importer.textureType = TextureImporterType.Sprite;
                    importer.spriteImportMode = SpriteImportMode.Single;
                    importer.mipmapEnabled = false;
                    importer.maxTextureSize = 4096;
                    importer.textureCompression = TextureImporterCompression.CompressedHQ;
                    importer.SaveAndReimport();
                }
                return AssetDatabase.LoadAssetAtPath<Sprite>(path);
            }
            return null;
        }

        /// <summary>Clipe humanoide de um arquivo do Mixamo (repetindo sozinho), ou null.</summary>
        private static AnimationClip MenuClip(string file)
        {
            string path = $"{MixamoAnimFolder}/{file}.fbx";
            if (AssetImporter.GetAtPath(path) is not ModelImporter importer) return null;

            if (importer.animationType != ModelImporterAnimationType.Human)
            {
                importer.animationType = ModelImporterAnimationType.Human;
                importer.SaveAndReimport();
            }
            ModelImporterClipAnimation[] clips = importer.clipAnimations.Length > 0 ? importer.clipAnimations : importer.defaultClipAnimations;
            bool changed = false;
            foreach (ModelImporterClipAnimation c in clips)
            {
                if (c.loopTime && c.lockRootRotation && c.lockRootHeightY && c.lockRootPositionXZ &&
                    !c.keepOriginalOrientation && !c.keepOriginalPositionXZ && c.heightFromFeet) continue;
                c.loopTime = true;
                c.lockRootRotation = true;    // não gira o corpo (a plataforma é que gira)
                c.lockRootHeightY = true;
                c.lockRootPositionXZ = true;  // não sai do lugar
                // Mixamo: girar pela orientação do corpo (não fica torto), altura pelos pés, centro pela massa.
                c.keepOriginalOrientation = false;
                c.keepOriginalPositionY = false;
                c.heightFromFeet = true;
                c.keepOriginalPositionXZ = false;
                changed = true;
            }
            if (changed)
            {
                importer.clipAnimations = clips;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>()
                .FirstOrDefault(c => c.isHumanMotion && !c.name.StartsWith("__preview__"));
        }

        /// <summary>Sabre de luz para a mão do boneco do menu (mesmo modelo do jogo), salvo como prefab.</summary>
        private static GameObject BuildMenuSaber()
        {
            var holder = new GameObject("Temp_Sabre_Menu").transform;
            Material dark = GetUnlitMaterial("M_Sabre_Bot_Escuro", new Color(0.08f, 0.08f, 0.1f));
            Transform saber = CreateLaserSaber(holder, dark, new Color(0.4f, 1.6f, 4f), out _);
            saber.SetParent(null, false);
            saber.name = "Menu_Sabre";
            string prefabPath = $"{UiFolder}/Menu_Sabre.prefab";
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(saber.gameObject, prefabPath);
            Object.DestroyImmediate(saber.gameObject);
            Object.DestroyImmediate(holder.gameObject);
            return prefab;
        }
    }
}
