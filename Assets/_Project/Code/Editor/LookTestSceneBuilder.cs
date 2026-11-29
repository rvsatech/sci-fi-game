using System.Collections.Generic;
using System.Linq;
using SciFi.Combat;
using SciFi.Player;
using SciFi.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace SciFi.EditorTools
{
    /// <summary>
    /// Menu Sci-Fi → 2. Monta a cena do Checkpoint 1 (teste de visual): uma arena pequena com o MegaKit e o
    /// Space Base Bits, um personagem andando em 3ª pessoa com blaster, alvos, luz e pós-processamento de anime.
    /// Tamanhos e encaixes são medidos dos próprios modelos (cada pacote tem uma escala).
    /// </summary>
    public static class LookTestSceneBuilder
    {
        private const string ScenePath = "Assets/_Project/Scenes/TesteVisual.unity";
        private const float HalfWidth = 14f;   // arena 28 x 36 m
        private const float HalfLength = 18f;

        private static Transform environment;
        private static readonly Dictionary<string, Bounds> boundsCache = new Dictionary<string, Bounds>();

        [MenuItem("Sci-Fi/2. Montar cena de teste visual", priority = 2)]
        public static void Build()
        {
            if (AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(AssetSetup.ControllerPath) == null)
                AssetSetup.Run();
            else
                AssetSetup.BuildAnimator(); // rápido: refaz só o Animator com as regras atuais

            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            boundsCache.Clear();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            SetupLighting();
            environment = new GameObject("Cenario").transform;
            float floorTop = BuildFloor();
            BuildWalls(floorTop);
            BuildBases(floorTop);
            BuildCover(floorTop);
            BuildSkyline(floorTop);

            ThirdPersonCamera cameraRig = BuildCamera();
            GameObject player = BuildPlayer(floorTop, cameraRig);
            BuildDummies(floorTop);
            new GameObject("HUD").AddComponent<LookTestHud>();

            AssetSetup.EnsureFolder("Assets/_Project/Scenes");
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene(), ScenePath);
            AddToBuildSettings(ScenePath);
            Selection.activeGameObject = player;
            Debug.Log("[SciFi] Cena de teste visual pronta: aperte Play, clique na tela e ande com WASD.");
        }

        // ===================== Arena para a mecânica completa (menu Sci-Fi → 3) =====================

        /// <summary>
        /// Monta só o cenário (luz, pós-processamento, arena, prédios) na cena já aberta, para o montador do
        /// sistema do protótipo (Rogue) colocar o jogador, a câmera e os bots. Devolve o ponto de nascimento.
        /// Chão = layer Ground; o resto = layer de cobertura (dá para agarrar beirada).
        /// </summary>
        public static Vector3 BuildArenaForRogue(int groundLayer, int coverLayer)
        {
            boundsCache.Clear();
            SetupLighting();
            environment = new GameObject("Cenario").transform;
            float floorTop = BuildFloor();
            BuildWalls(floorTop);
            BuildBases(floorTop);
            BuildCover(floorTop);
            BuildSkyline(floorTop);
            BuildParkourCourse(floorTop);

            foreach (Transform t in environment.GetComponentsInChildren<Transform>(true))
                t.gameObject.layer = coverLayer;
            foreach (string floorName in new[] { "Piso_Arena", "Chao_Externo" })
            {
                Transform floor = environment.Find(floorName);
                if (floor == null) continue;
                foreach (Transform t in floor.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = groundLayer;
            }
            return new Vector3(0f, floorTop + 0.05f, -HalfLength + 6f);
        }

        /// <summary>
        /// Circuito de parkour fora da arena, saindo pela passagem de trás (atrás de onde o jogador nasce):
        /// blocos baixos (pular com uma mão), médios (salto parkour), altos (agarrar e subir), paredes compridas
        /// para correr nelas e uma torre com beirada. Cores: verde = baixo, amarelo = médio, laranja = alto,
        /// azul = parede de correr.
        /// </summary>
        private static void BuildParkourCourse(float floorTop)
        {
            var course = new GameObject("Circuito_Parkour").transform;
            course.SetParent(environment, false);
            Material low = SolidToon("Parkour_Baixo", new Color(0.35f, 0.85f, 0.45f), 0.0015f);
            Material mid = SolidToon("Parkour_Medio", new Color(1f, 0.82f, 0.25f), 0.0015f);
            Material high = SolidToon("Parkour_Alto", new Color(1f, 0.5f, 0.2f), 0.0015f);
            Material wall = SolidToon("Parkour_Parede", new Color(0.3f, 0.55f, 1f), 0.0015f);
            Material floor = SolidToon("Parkour_Piso", new Color(0.42f, 0.44f, 0.5f), 0f);

            float z0 = -HalfLength - 2f; // logo depois da passagem
            Box(course, "Piso_Circuito", new Vector3(0f, floorTop - 0.05f, z0 - 30f), new Vector3(14f, 0.1f, 62f), floor);

            // Pista 1 (centro): baixo → médio → alto → torre.
            Box(course, "Baixo_0.6m", new Vector3(0f, floorTop + 0.3f, z0 - 6f), new Vector3(3f, 0.6f, 0.6f), low);
            Box(course, "Baixo_0.9m", new Vector3(0f, floorTop + 0.45f, z0 - 11f), new Vector3(3f, 0.9f, 0.8f), low);
            Box(course, "Medio_1.2m", new Vector3(0f, floorTop + 0.6f, z0 - 16f), new Vector3(3f, 1.2f, 1f), mid);
            Box(course, "Medio_1.5m", new Vector3(0f, floorTop + 0.75f, z0 - 21f), new Vector3(3f, 1.5f, 1.2f), mid);
            Box(course, "Alto_2.2m", new Vector3(0f, floorTop + 1.1f, z0 - 27f), new Vector3(3f, 2.2f, 2f), high);
            Box(course, "Alto_3m", new Vector3(0f, floorTop + 1.5f, z0 - 34f), new Vector3(3f, 3f, 3f), high);
            Box(course, "Torre_4m", new Vector3(0f, floorTop + 2f, z0 - 44f), new Vector3(5f, 4f, 5f), high);

            // Pista 2 (lados): paredes compridas para correr nelas, com vão no meio para pular de uma para a outra.
            Box(course, "Parede_Esquerda_A", new Vector3(-5.5f, floorTop + 1.75f, z0 - 10f), new Vector3(0.5f, 3.5f, 10f), wall);
            Box(course, "Parede_Esquerda_B", new Vector3(-5.5f, floorTop + 1.75f, z0 - 26f), new Vector3(0.5f, 3.5f, 10f), wall);
            Box(course, "Parede_Direita_A", new Vector3(5.5f, floorTop + 1.75f, z0 - 18f), new Vector3(0.5f, 3.5f, 10f), wall);
            Box(course, "Parede_Direita_B", new Vector3(5.5f, floorTop + 1.75f, z0 - 36f), new Vector3(0.5f, 3.5f, 12f), wall);

            // Degraus para subir na torre pelo lado.
            Box(course, "Degrau_1m", new Vector3(3.5f, floorTop + 0.5f, z0 - 44f), new Vector3(2f, 1f, 2f), mid);
            Box(course, "Degrau_2m", new Vector3(3.5f, floorTop + 1f, z0 - 47f), new Vector3(2f, 2f, 2f), high);
        }

        private static void Box(Transform parent, string name, Vector3 center, Vector3 size, Material material)
        {
            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.transform.SetParent(parent, false);
            box.transform.position = center;
            box.transform.localScale = size;
            box.GetComponent<Renderer>().sharedMaterial = material;
        }

        /// <summary>Liga o pós-processamento (brilho, cor) e o anti-serrilhado na câmera do protótipo.</summary>
        public static void SetupRogueCamera(Camera cam)
        {
            if (cam == null) return;
            cam.farClipPlane = 400f;
            UniversalAdditionalCameraData data = cam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
        }

        // ===================== Luz e pós-processamento =====================

        private static void SetupLighting()
        {
            var sun = new GameObject("Sol").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.95f, 0.88f);
            sun.intensity = 1.35f;
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(48f, -35f, 0f);
            RenderSettings.sun = sun;

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.62f, 0.72f, 0.92f);
            RenderSettings.ambientEquatorColor = new Color(0.5f, 0.52f, 0.62f);
            RenderSettings.ambientGroundColor = new Color(0.3f, 0.27f, 0.3f);

            var sky = new Material(Shader.Find("Skybox/Procedural"));
            sky.SetColor("_SkyTint", new Color(0.45f, 0.62f, 0.95f));
            sky.SetColor("_GroundColor", new Color(0.38f, 0.35f, 0.4f));
            sky.SetFloat("_AtmosphereThickness", 0.75f);
            sky.SetFloat("_Exposure", 1.15f);
            AssetSetup.EnsureFolder(AssetSetup.MaterialsFolder);
            ReplaceAsset(sky, AssetSetup.MaterialsFolder + "/Ceu.mat");
            RenderSettings.skybox = sky;

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.66f, 0.74f, 0.9f);
            RenderSettings.fogStartDistance = 45f;
            RenderSettings.fogEndDistance = 160f;

            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            Bloom bloom = profile.Add<Bloom>(true);
            bloom.threshold.Override(1.1f);
            bloom.intensity.Override(0.45f);
            bloom.scatter.Override(0.6f);
            Tonemapping tonemapping = profile.Add<Tonemapping>(true);
            tonemapping.mode.Override(TonemappingMode.Neutral);
            ColorAdjustments color = profile.Add<ColorAdjustments>(true);
            color.postExposure.Override(0.15f);
            color.contrast.Override(12f);
            color.saturation.Override(18f);
            Vignette vignette = profile.Add<Vignette>(true);
            vignette.intensity.Override(0.18f);
            ReplaceAsset(profile, "Assets/_Project/Generated/PosProcessamento.asset");

            var volumeObject = new GameObject("PosProcessamento");
            var volume = volumeObject.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = profile;
        }

        // ===================== Arena =====================

        private static float BuildFloor()
        {
            // Chão de fora (areia escura) bem grande.
            GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Chao_Externo";
            ground.transform.SetParent(environment, false);
            ground.transform.localScale = new Vector3(30f, 1f, 30f);
            ground.GetComponent<Renderer>().sharedMaterial = SolidToon("Chao_Areia", new Color(0.56f, 0.5f, 0.5f), 0f);

            // Piso da arena com placas do MegaKit (tamanho medido do modelo).
            GameObject tile = Load(AssetSetup.MegaKit + "/Platforms/Platform_Metal.fbx");
            GameObject stripe = Load(AssetSetup.MegaKit + "/Platforms/Platform_DarkPlates.fbx") ?? tile;
            if (tile == null) return 0f;

            Bounds b = PrefabBounds(tile);
            float sx = Mathf.Max(0.5f, b.size.x), sz = Mathf.Max(0.5f, b.size.z);
            float top = 0.05f;
            int nx = Mathf.CeilToInt(HalfWidth * 2f / sx), nz = Mathf.CeilToInt(HalfLength * 2f / sz);
            var floor = new GameObject("Piso_Arena").transform;
            floor.SetParent(environment, false);
            for (int ix = 0; ix < nx; ix++)
            for (int iz = 0; iz < nz; iz++)
            {
                float x = -HalfWidth + sx * (ix + 0.5f);
                float z = -HalfLength + sz * (iz + 0.5f);
                bool middleLine = Mathf.Abs(z) < sz * 0.6f || Mathf.Abs(x) < sx * 0.6f;
                GameObject prefab = middleLine ? stripe : tile;
                Bounds pb = PrefabBounds(prefab);
                Place(prefab, new Vector3(x - pb.center.x, top - pb.max.y, z - pb.center.z), 0f, 1f, floor);
            }
            return top;
        }

        private static void BuildWalls(float floorTop)
        {
            var walls = new GameObject("Paredes").transform;
            walls.SetParent(environment, false);
            GameObject side = Load(AssetSetup.MegaKit + "/Walls/WallAstra_Straight.fbx");
            GameObject end = Load(AssetSetup.MegaKit + "/Walls/WallWindow_Straight.fbx") ?? side;
            if (side == null) return;

            // Laterais (ao longo do Z), inteiras.
            WallLine(side, walls, floorTop, new Vector3(-HalfWidth, 0f, 0f), HalfLength * 2f, true, 0);
            WallLine(side, walls, floorTop, new Vector3(HalfWidth, 0f, 0f), HalfLength * 2f, true, 0);
            // Fundos (ao longo do X), com uma passagem no meio.
            WallLine(end, walls, floorTop, new Vector3(0f, 0f, -HalfLength), HalfWidth * 2f, false, 2);
            WallLine(end, walls, floorTop, new Vector3(0f, 0f, HalfLength), HalfWidth * 2f, false, 2);

            GameObject column = Load(AssetSetup.MegaKit + "/Columns/Column_Astra.fbx");
            if (column != null)
                foreach (Vector3 corner in new[] { new Vector3(-HalfWidth, 0, -HalfLength), new Vector3(HalfWidth, 0, -HalfLength),
                             new Vector3(-HalfWidth, 0, HalfLength), new Vector3(HalfWidth, 0, HalfLength) })
                    PlaceOnFloor(column, corner, 0f, 1f, walls, floorTop);
        }

        /// <summary>Uma fileira de paredes centrada em <paramref name="center"/>; <paramref name="gap"/> peças tiradas do meio.</summary>
        private static void WallLine(GameObject prefab, Transform parent, float floorTop, Vector3 center, float length,
            bool alongZ, int gap)
        {
            Bounds b = PrefabBounds(prefab);
            bool modelAlongX = b.size.x >= b.size.z;
            float pieceLength = Mathf.Max(0.5f, modelAlongX ? b.size.x : b.size.z);
            float yaw = (alongZ == modelAlongX) ? 90f : 0f;
            int count = Mathf.Max(1, Mathf.RoundToInt(length / pieceLength));
            float start = -pieceLength * count * 0.5f + pieceLength * 0.5f;
            int middle = count / 2;
            for (int i = 0; i < count; i++)
            {
                if (gap > 0 && i >= middle - gap / 2 && i < middle - gap / 2 + gap) continue;
                float along = start + pieceLength * i;
                Vector3 position = alongZ ? center + new Vector3(0f, 0f, along) : center + new Vector3(along, 0f, 0f);
                PlaceOnFloor(prefab, position, yaw, 1f, parent, floorTop);
            }
        }

        private static float KayKitScale()
        {
            GameObject module = Load(AssetSetup.KayKit + "/basemodule_A.fbx");
            if (module == null) return 1f;
            float height = PrefabBounds(module).size.y;
            return height > 0.01f ? 4.2f / height : 1f; // prédio de base com ~4,2 m de altura
        }

        private static void BuildBases(float floorTop)
        {
            var bases = new GameObject("Bases").transform;
            bases.SetParent(environment, false);
            float k = KayKitScale();

            // Um prédio de base atrás de cada time, fora da arena (aparece pela passagem).
            GameObject module = Load(AssetSetup.KayKit + "/basemodule_B.fbx") ?? Load(AssetSetup.KayKit + "/basemodule_A.fbx");
            if (module != null)
            {
                PlaceOnFloor(module, new Vector3(13f, 0f, -HalfLength - 6f), 0f, k, bases, 0f); // ao lado do circuito de parkour
                PlaceOnFloor(module, new Vector3(6f, 0f, HalfLength + 6f), 180f, k, bases, 0f);
            }

            // Os dois núcleos (o objetivo do modo): azul do jogador, laranja do rival.
            BuildCore(bases, new Vector3(0f, floorTop, -HalfLength + 3.5f), new Color(0.25f, 0.8f, 1f), "Nucleo_Azul");
            BuildCore(bases, new Vector3(0f, floorTop, HalfLength - 3.5f), new Color(1f, 0.55f, 0.2f), "Nucleo_Laranja");

            GameObject pad = Load(AssetSetup.KayKit + "/landingpad_small.fbx");
            if (pad != null) PlaceOnFloor(pad, new Vector3(0f, 0f, 0f), 0f, k, bases, floorTop - 0.02f);
        }

        private static void BuildCore(Transform parent, Vector3 position, Color glow, string name)
        {
            var root = new GameObject(name).transform;
            root.SetParent(parent, false);
            root.position = position;

            GameObject pedestal = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            pedestal.name = "Base";
            pedestal.transform.SetParent(root, false);
            pedestal.transform.localPosition = new Vector3(0f, 0.25f, 0f);
            pedestal.transform.localScale = new Vector3(1.6f, 0.25f, 1.6f);
            pedestal.GetComponent<Renderer>().sharedMaterial = SolidToon("Nucleo_Base", new Color(0.2f, 0.22f, 0.28f), 0.0015f);

            GameObject crystal = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            crystal.name = "Cristal";
            crystal.transform.SetParent(root, false);
            crystal.transform.localPosition = new Vector3(0f, 1.5f, 0f);
            crystal.transform.localScale = new Vector3(0.7f, 0.9f, 0.7f);
            Material glowMaterial = SolidToon(name + "_Brilho", glow, 0.002f);
            glowMaterial.SetColor("_EmissionColor", glow * 2.2f);
            crystal.GetComponent<Renderer>().sharedMaterial = glowMaterial;

            var light = new GameObject("Luz").AddComponent<Light>();
            light.transform.SetParent(root, false);
            light.transform.localPosition = new Vector3(0f, 1.6f, 0f);
            light.type = LightType.Point;
            light.color = glow;
            light.range = 7f;
            light.intensity = 3f;
        }

        private static void BuildCover(float floorTop)
        {
            var cover = new GameObject("Coberturas").transform;
            cover.SetParent(environment, false);
            float k = KayKitScale();

            GameObject crates = Load(AssetSetup.KayKit + "/cargo_A_stacked.fbx");
            GameObject crate = Load(AssetSetup.KayKit + "/cargo_B.fbx");
            GameObject containers = Load(AssetSetup.KayKit + "/containers_A.fbx");
            GameObject lowWall = Load(AssetSetup.MegaKit + "/Walls/ShortWall_AccentStrip_Straight.fbx");
            GameObject floorLight = Load(AssetSetup.MegaKit + "/Props/Prop_Light_Floor.fbx");
            GameObject barrel = Load(AssetSetup.MegaKit + "/Props/Prop_Barrel_Large.fbx");

            // Espelhado nos dois lados (justo para os dois times).
            foreach (float side in new[] { -1f, 1f })
            {
                if (crates != null) PlaceOnFloor(crates, new Vector3(-7f * side, 0f, 6f * side), 15f, k, cover, floorTop);
                if (crate != null) PlaceOnFloor(crate, new Vector3(8f * side, 0f, -2f * side), 0f, k, cover, floorTop);
                if (containers != null) PlaceOnFloor(containers, new Vector3(4f * side, 0f, 10f * side), 90f, k, cover, floorTop);
                if (lowWall != null)
                {
                    PlaceOnFloor(lowWall, new Vector3(-3.5f * side, 0f, -4f * side), 0f, 1f, cover, floorTop);
                    PlaceOnFloor(lowWall, new Vector3(9f * side, 0f, 9f * side), 90f, 1f, cover, floorTop);
                }
                if (barrel != null) PlaceOnFloor(barrel, new Vector3(-10.5f * side, 0f, -9f * side), 0f, 1f, cover, floorTop);
                if (floorLight != null)
                {
                    PlaceOnFloor(floorLight, new Vector3(-12.5f * side, 0f, 0f), 0f, 1f, cover, floorTop);
                    PlaceOnFloor(floorLight, new Vector3(2.5f * side, 0f, -14f * side), 0f, 1f, cover, floorTop);
                }
            }
        }

        private static void BuildSkyline(float floorTop)
        {
            var outside = new GameObject("Fora_da_Arena").transform;
            outside.SetParent(environment, false);
            float k = KayKitScale();
            (string model, Vector3 position, float yaw)[] items =
            {
                ("structure_tall", new Vector3(-24f, 0f, 10f), 30f),
                ("structure_tall", new Vector3(26f, 0f, -14f), 200f),
                ("windturbine_tall", new Vector3(-30f, 0f, -20f), 0f),
                ("windturbine_tall", new Vector3(32f, 0f, 22f), 0f),
                ("solarpanel", new Vector3(-22f, 0f, -6f), 20f),
                ("solarpanel", new Vector3(22f, 0f, 4f), -20f),
                ("landingpad_large", new Vector3(24f, 0f, 30f), 0f),
                ("spacetruck_large", new Vector3(-12f, 0f, -30f), 75f),
                ("drill_structure", new Vector3(-28f, 0f, 32f), 0f),
                ("rocks_A", new Vector3(30f, 0f, -34f), 0f),
                ("rocks_B", new Vector3(-34f, 0f, -2f), 0f),
                ("lights", new Vector3(17f, 0f, -20f), 0f),
            };
            foreach (var item in items)
            {
                GameObject prefab = Load(AssetSetup.KayKit + "/" + item.model + ".fbx");
                if (prefab != null) PlaceOnFloor(prefab, item.position, item.yaw, k, outside, 0f);
            }
        }

        // ===================== Câmera e jogador =====================

        private static ThirdPersonCamera BuildCamera()
        {
            var cameraObject = new GameObject("Camera");
            cameraObject.tag = "MainCamera";
            Camera cam = cameraObject.AddComponent<Camera>();
            cam.nearClipPlane = 0.08f;
            cam.farClipPlane = 400f;
            cameraObject.AddComponent<AudioListener>();
            UniversalAdditionalCameraData data = cam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            return cameraObject.AddComponent<ThirdPersonCamera>();
        }

        // ===================== Personagens =====================

        private const string ArtCharacters = "Assets/_Project/Art/Characters";

        /// <summary>Roupa (traje colado estilo anime) feita a partir das texturas geradas em Art/Characters.</summary>
        private static Material Outfit(string name)
        {
            string folder = ArtCharacters;
            var baseMap = AssetDatabase.LoadAssetAtPath<Texture2D>($"{folder}/T_{name}_BaseColor.png");
            var emission = AssetDatabase.LoadAssetAtPath<Texture2D>($"{folder}/T_{name}_Emissive.png");
            if (baseMap == null) return null;
            string path = $"{AssetSetup.MaterialsFolder}/{name}.mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("SciFi/Toon"));
                AssetDatabase.CreateAsset(material, path);
            }
            material.SetTexture("_BaseMap", baseMap);
            material.SetColor("_BaseColor", Color.white);
            material.SetColor("_ShadeColor", new Color(0.78f, 0.68f, 0.78f));
            material.SetTexture("_EmissionMap", emission);
            material.SetColor("_EmissionColor", emission != null ? Color.white * 2.2f : Color.black);
            material.SetFloat("_OutlineWidth", 0.0022f);
            EditorUtility.SetDirty(material);
            return material;
        }

        private static GameObject BuildPlayer(float floorTop, ThirdPersonCamera cameraRig)
        {
            var root = new GameObject("Jogador");
            root.transform.position = new Vector3(0f, floorTop + 0.05f, -HalfLength + 6f);

            Material blue = Outfit("Traje_Masculino_Azul");
            Material white = Outfit("Traje_Masculino_Branco");
            GameObject model = SpawnCharacter(AssetSetup.Characters + "/Superhero_Male_FullBody.fbx", root.transform, blue,
                "Hair_Buzzed");
            Animator animator = model != null ? model.GetComponent<Animator>() : null;
            if (model != null)
            {
                CharacterLook look = model.AddComponent<CharacterLook>();
                Renderer body = model.GetComponentsInChildren<SkinnedMeshRenderer>()
                    .FirstOrDefault(r => r.sharedMaterials.Any(m => m == blue));
                if (body != null)
                {
                    SetField(look, "body", body);
                    var serialized = new SerializedObject(look);
                    serialized.FindProperty("materialIndex").intValue = System.Array.IndexOf(body.sharedMaterials, blue);
                    SerializedProperty outfits = serialized.FindProperty("outfits");
                    Material[] options = new[] { blue, white }.Where(m => m != null).ToArray();
                    outfits.arraySize = options.Length;
                    for (int i = 0; i < options.Length; i++) outfits.GetArrayElementAtIndex(i).objectReferenceValue = options[i];
                    serialized.ApplyModifiedPropertiesWithoutUndo();
                }
            }

            var controller = root.AddComponent<CharacterController>();
            controller.height = 1.8f;
            controller.radius = 0.35f;
            controller.center = new Vector3(0f, 0.92f, 0f);
            controller.stepOffset = 0.4f;
            controller.slopeLimit = 50f;

            PlayerController player = root.AddComponent<PlayerController>();
            SetField(player, "cameraRig", cameraRig);
            SetField(player, "animator", animator);
            SetField(player, "dustPrefab", FindEffect("CFXR3 Hit Misc F Smoke", "Smoke"));

            SetField(cameraRig, "target", root.transform);
            SetField(cameraRig, "cam", cameraRig.GetComponent<Camera>());
            SetField(cameraRig, "player", player);
            cameraRig.transform.position = root.transform.position + new Vector3(0.6f, 1.6f, -3.2f);

            BlasterShooter shooter = root.AddComponent<BlasterShooter>();
            SetField(shooter, "player", player);
            SetField(shooter, "cameraRig", cameraRig);
            SetField(shooter, "animator", animator);
            SetField(shooter, "explosionPrefab", FindEffect("CFXR Explosion 1", "Explosion"));
            if (model != null && model.GetComponent<HandIK>() == null) model.AddComponent<HandIK>();
            BuildWeapons(root.transform, shooter);
            return root;
        }

        private static GameObject SpawnCharacter(string path, Transform parent, Material outfit, string hairstyle)
        {
            GameObject prefab = Load(path);
            if (prefab == null) return null;
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            instance.name = "Modelo";
            instance.transform.localPosition = Vector3.zero;
            instance.transform.localRotation = Quaternion.identity;

            // Normaliza a altura para ~1,8 m (cada exportação tem uma escala).
            float height = PrefabBounds(prefab).size.y;
            if (height > 0.01f && (height < 1.5f || height > 2.2f))
                instance.transform.localScale = Vector3.one * (1.8f / height);

            Animator animator = instance.GetComponent<Animator>();
            if (animator == null) animator = instance.AddComponent<Animator>();
            animator.runtimeAnimatorController = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(AssetSetup.ControllerPath);
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            if (instance.GetComponent<BodyFacing>() == null) instance.AddComponent<BodyFacing>();

            if (outfit != null)
                foreach (Renderer renderer in instance.GetComponentsInChildren<Renderer>())
                {
                    Material[] materials = renderer.sharedMaterials;
                    for (int i = 0; i < materials.Length; i++)
                        if (materials[i] != null && materials[i].name.Contains("Superhero")) materials[i] = outfit;
                    renderer.sharedMaterials = materials;
                }

            if (!string.IsNullOrEmpty(hairstyle)) AttachHair(instance, hairstyle);
            return instance;
        }

        /// <summary>
        /// Cabelo da Quaternius: vem com o mesmo esqueleto do corpo. Religa os ossos do cabelo nos ossos do
        /// personagem (pelo nome) e joga fora o esqueleto extra.
        /// </summary>
        private static void AttachHair(GameObject character, string hairstyle)
        {
            GameObject prefab = Load(AssetSetup.Characters + "/Hairstyles/" + hairstyle + ".fbx");
            if (prefab == null) return;
            var bones = new Dictionary<string, Transform>();
            foreach (Transform t in character.GetComponentsInChildren<Transform>())
                if (!bones.ContainsKey(t.name)) bones[t.name] = t;

            var hair = (GameObject)Object.Instantiate(prefab);
            foreach (SkinnedMeshRenderer source in hair.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                var target = new GameObject(hairstyle).AddComponent<SkinnedMeshRenderer>();
                target.transform.SetParent(character.transform, false);
                target.sharedMesh = source.sharedMesh;
                target.sharedMaterials = source.sharedMaterials;
                target.bones = source.bones.Select(b => b != null && bones.TryGetValue(b.name, out Transform t) ? t : null).ToArray();
                if (source.rootBone != null && bones.TryGetValue(source.rootBone.name, out Transform root)) target.rootBone = root;
                target.localBounds = source.localBounds;
                target.updateWhenOffscreen = true;
            }
            Object.DestroyImmediate(hair);
        }

        // ===================== Armas =====================

        private struct WeaponSpec
        {
            public string name, model, impact;
            public float length, fireRate, spread, leftForward, recoil, impactScale;
            public bool automatic;
            public int pellets;
        }

        private static void BuildWeapons(Transform player, BlasterShooter shooter)
        {
            WeaponSpec[] specs =
            {
                new WeaponSpec { name = "Pistola", model = "blaster-b", length = 0.27f, fireRate = 6f, spread = 0.5f,
                    pellets = 1, leftForward = 0f, recoil = 0.04f, impact = "CFXR Hit A (Red)", impactScale = 0.35f },
                new WeaponSpec { name = "Submetralhadora", model = "blaster-h", length = 0.45f, fireRate = 12f, spread = 1.6f,
                    automatic = true, pellets = 1, leftForward = 0.12f, recoil = 0.02f, impact = "CFXR3 Hit Light B (Air)", impactScale = 0.3f },
                new WeaponSpec { name = "Fuzil de plasma", model = "blaster-d", length = 0.72f, fireRate = 8f, spread = 0.35f,
                    automatic = true, pellets = 1, leftForward = 0.24f, recoil = 0.03f, impact = "CFXR3 Hit Electric C (Air)", impactScale = 0.4f },
                new WeaponSpec { name = "Escopeta", model = "blaster-o", length = 0.55f, fireRate = 1.4f, spread = 5f,
                    pellets = 8, leftForward = 0.2f, recoil = 0.09f, impact = "CFXR Hit D 3D (Yellow)", impactScale = 0.25f },
            };

            GameObject muzzle = FindEffect("CFXR3 Hit Light B (Air)", "Hit");
            var serialized = new SerializedObject(shooter);
            SerializedProperty list = serialized.FindProperty("weapons");
            list.arraySize = 0;
            foreach (WeaponSpec spec in specs)
            {
                if (!MeasureWeapon(player, spec.model, spec.length, out Transform model, out Vector3 barrel,
                        out Vector3 grip, out Vector3 tip)) continue;
                model.name = "Arma_" + spec.name;
                list.arraySize++;
                SerializedProperty slot = list.GetArrayElementAtIndex(list.arraySize - 1);
                slot.FindPropertyRelative("name").stringValue = spec.name;
                slot.FindPropertyRelative("model").objectReferenceValue = model;
                slot.FindPropertyRelative("barrelLocalDirection").vector3Value = barrel;
                slot.FindPropertyRelative("gripLocalPoint").vector3Value = grip;
                slot.FindPropertyRelative("muzzleLocalPoint").vector3Value = tip;
                slot.FindPropertyRelative("leftHandForward").floatValue = spec.leftForward;
                slot.FindPropertyRelative("fireRate").floatValue = spec.fireRate;
                slot.FindPropertyRelative("automatic").boolValue = spec.automatic;
                slot.FindPropertyRelative("spread").floatValue = spec.spread;
                slot.FindPropertyRelative("pellets").intValue = spec.pellets;
                slot.FindPropertyRelative("recoilKick").floatValue = spec.recoil;
                slot.FindPropertyRelative("muzzlePrefab").objectReferenceValue = muzzle;
                slot.FindPropertyRelative("muzzleScale").floatValue = 0.12f;
                slot.FindPropertyRelative("impactPrefab").objectReferenceValue = FindEffect(spec.impact, "Hit");
                slot.FindPropertyRelative("impactScale").floatValue = spec.impactScale;
            }
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>
        /// Põe um blaster da Kenney e mede no próprio modelo onde fica o cabo (parte de baixo) e para onde
        /// aponta o cano (para o lado oposto ao cabo, no eixo mais comprido).
        /// </summary>
        private static bool MeasureWeapon(Transform player, string modelName, float length, out Transform weaponTransform,
            out Vector3 barrel, out Vector3 grip, out Vector3 muzzle)
        {
            weaponTransform = null;
            barrel = Vector3.forward;
            grip = muzzle = Vector3.zero;
            GameObject prefab = Load(AssetSetup.Blasters + "/" + modelName + ".fbx");
            if (prefab == null) return false;
            var weapon = (GameObject)PrefabUtility.InstantiatePrefab(prefab, player);
            weapon.transform.localPosition = new Vector3(0.3f, 1.2f, 0.4f);
            weapon.transform.localRotation = Quaternion.identity;
            weapon.transform.localScale = Vector3.one;
            foreach (Collider c in weapon.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);

            var points = new List<Vector3>();
            Matrix4x4 toRoot = weapon.transform.worldToLocalMatrix;
            foreach (MeshFilter filter in weapon.GetComponentsInChildren<MeshFilter>())
            {
                if (filter.sharedMesh == null) continue;
                Matrix4x4 toWorld = filter.transform.localToWorldMatrix;
                foreach (Vector3 v in filter.sharedMesh.vertices) points.Add(toRoot.MultiplyPoint3x4(toWorld.MultiplyPoint3x4(v)));
            }
            weaponTransform = weapon.transform;
            if (points.Count == 0) return true;

            Vector3 min = points.Aggregate(Vector3.Min), max = points.Aggregate(Vector3.Max);
            Vector3 size = max - min;
            float longest = Mathf.Max(size.x, size.y, size.z);
            weapon.transform.localScale = Vector3.one * (longest > 0.001f ? length / longest : 1f);

            Vector3 axis = size.x >= size.z ? Vector3.right : Vector3.forward;
            // Cabo = parte mais baixa da metade de trás; descobre "trás" pelo lado que tem mais coisa embaixo.
            float lowY = min.y + size.y * 0.35f;
            Vector3[] low = points.Where(p => p.y <= lowY).ToArray();
            Vector3 lowCenter = low.Length > 0 ? low.Aggregate(Vector3.zero, (a, p) => a + p) / low.Length : (min + max) * 0.5f;
            float middle = Vector3.Dot((min + max) * 0.5f, axis);
            barrel = Vector3.Dot(lowCenter, axis) <= middle ? axis : -axis;
            Vector3 barrelDir = barrel;
            float back = points.Min(p => Vector3.Dot(p, barrelDir));
            // Cabo: pontos baixos na metade de trás (evita pegar o carregador/coronha da frente).
            Vector3[] handle = low.Where(p => Vector3.Dot(p, barrelDir) <= back + Vector3.Dot(size, Abs(barrelDir)) * 0.6f).ToArray();
            grip = handle.Length > 0 ? handle.Aggregate(Vector3.zero, (a, p) => a + p) / handle.Length : lowCenter;
            grip.y = Mathf.Lerp(grip.y, max.y, 0.35f); // mão fica no alto do cabo, não na ponta de baixo
            float far = points.Max(p => Vector3.Dot(p, barrelDir));
            Vector3[] tip = points.Where(p => Vector3.Dot(p, barrelDir) >= far - longest * 0.06f).ToArray();
            muzzle = tip.Aggregate(Vector3.zero, (a, p) => a + p) / tip.Length;
            return true;
        }

        private static Vector3 Abs(Vector3 v) => new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));

        /// <summary>Procura um efeito do Cartoon FX pelo nome exato; se não achar, pelo primeiro que contém a palavra.</summary>
        private static GameObject FindEffect(string exactName, string fallbackKeyword)
        {
            string[] prefabs = AssetDatabase.FindAssets("CFXR t:Prefab").Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => !System.IO.Path.GetFileNameWithoutExtension(p).Contains("Flash")).ToArray();
            string exact = prefabs.FirstOrDefault(p => System.IO.Path.GetFileNameWithoutExtension(p) == exactName);
            if (exact != null) return AssetDatabase.LoadAssetAtPath<GameObject>(exact);
            string any = prefabs.Where(p => System.IO.Path.GetFileNameWithoutExtension(p).Contains(fallbackKeyword))
                .OrderBy(p => p.Length).FirstOrDefault();
            if (any == null)
                Debug.LogWarning($"[SciFi] Efeito '{exactName}' não encontrado (Cartoon FX importado?).");
            return any != null ? AssetDatabase.LoadAssetAtPath<GameObject>(any) : null;
        }

        private static void BuildDummies(float floorTop)
        {
            var dummies = new GameObject("Alvos").transform;
            (float x, string model, string outfit, string hair)[] list =
            {
                (-4f, "Superhero_Female_FullBody", "Traje_Feminino_Laranja", "Hair_Long"),
                (0f, "Superhero_Male_FullBody", "Traje_Masculino_Branco", "Hair_SimpleParted"),
                (4f, "Superhero_Female_FullBody", "Traje_Feminino_Roxo", "Hair_Buns"),
            };
            foreach (var item in list)
            {
                var root = new GameObject("Alvo");
                root.transform.SetParent(dummies, false);
                root.transform.position = new Vector3(item.x, floorTop, HalfLength - 7f);
                root.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
                SpawnCharacter(AssetSetup.Characters + "/" + item.model + ".fbx", root.transform, Outfit(item.outfit), item.hair);
                var capsule = root.AddComponent<CapsuleCollider>();
                capsule.center = new Vector3(0f, 0.9f, 0f);
                capsule.height = 1.8f;
                capsule.radius = 0.35f;
            }
        }

        // ===================== Utilidades =====================

        private static GameObject Load(string path) => AssetDatabase.LoadAssetAtPath<GameObject>(path);

        private static Bounds PrefabBounds(GameObject prefab)
        {
            string key = AssetDatabase.GetAssetPath(prefab);
            if (boundsCache.TryGetValue(key, out Bounds cached)) return cached;
            var temp = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            temp.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            temp.transform.localScale = Vector3.one;
            Renderer[] renderers = temp.GetComponentsInChildren<Renderer>();
            Bounds bounds = renderers.Length > 0 ? renderers[0].bounds : new Bounds(Vector3.zero, Vector3.one);
            foreach (Renderer renderer in renderers) bounds.Encapsulate(renderer.bounds);
            Object.DestroyImmediate(temp);
            boundsCache[key] = bounds;
            return bounds;
        }

        private static GameObject Place(GameObject prefab, Vector3 position, float yaw, float scale, Transform parent)
        {
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            instance.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            instance.transform.localScale = Vector3.one * scale;
            return instance;
        }

        /// <summary>Põe o modelo com a base encostada no chão e centrado no ponto (medindo o próprio modelo).</summary>
        private static GameObject PlaceOnFloor(GameObject prefab, Vector3 position, float yaw, float scale, Transform parent,
            float floorTop)
        {
            Bounds b = PrefabBounds(prefab);
            Vector3 center = Quaternion.Euler(0f, yaw, 0f) * new Vector3(b.center.x, 0f, b.center.z) * scale;
            var at = new Vector3(position.x - center.x, floorTop - b.min.y * scale, position.z - center.z);
            return Place(prefab, at, yaw, scale, parent);
        }

        private static Material SolidToon(string name, Color color, float outline)
        {
            string path = AssetSetup.MaterialsFolder + "/" + name + ".mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("SciFi/Toon"));
                AssetDatabase.CreateAsset(material, path);
            }
            material.SetColor("_BaseColor", color);
            material.SetFloat("_OutlineWidth", outline);
            EditorUtility.SetDirty(material);
            return material;
        }

        private static void ReplaceAsset(Object asset, string path)
        {
            AssetSetup.EnsureFolder(System.IO.Path.GetDirectoryName(path).Replace('\\', '/'));
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(asset, path);
        }

        private static void SetField(Object target, string field, object value)
        {
            var serialized = new SerializedObject(target);
            SerializedProperty property = serialized.FindProperty(field);
            if (property == null)
            {
                Debug.LogWarning($"[SciFi] Campo '{field}' não existe em {target.GetType().Name}.");
                return;
            }
            switch (value)
            {
                case Object reference: property.objectReferenceValue = reference; break;
                case Vector3 vector: property.vector3Value = vector; break;
                case null: property.objectReferenceValue = null; break;
            }
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void AddToBuildSettings(string path)
        {
            List<EditorBuildSettingsScene> scenes = EditorBuildSettings.scenes.ToList();
            if (scenes.Any(s => s.path == path)) return;
            scenes.Insert(0, new EditorBuildSettingsScene(path, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}
