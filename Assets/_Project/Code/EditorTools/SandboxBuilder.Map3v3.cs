using Rogue.GameModes;
using Rogue.Gameplay;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Rogue.EditorTools
{
    /// <summary>
    /// Mapa 3 contra 3 "Porta-Naves Órbita" (Sci-Fi → 6): o campo de batalha é o CONVÉS de uma nave de guerra
    /// (40 x 76 m, espelhado frente/trás). Humanos nascem na CAUDA (sul, motores), Não-Humanos no BICO (norte).
    /// Asas nas laterais, casco por baixo; tudo fora do convés é só visual e fica atrás de um campo de força.
    ///
    /// No convés (tudo sólido, nada oco para se esconder dentro):
    /// - CENTRO: plataforma do REATOR (objetivo: solta os orbes) com rampas norte/sul.
    /// - LESTE: a "ilha" de comando (torre da ponte) com um deck de artilharia a 3,5 m e duas rampas longas
    ///   (boas para descer de slide) — rota alta.
    /// - OESTE: a catapulta de lançamento (plataforma 1,8 m com rampas), caças estacionados e contêineres.
    /// - BASES: deck de nascimento, barricadas blindadas e uma torre de vigia com escadinha.
    /// Rampas são cunhas maciças (não dá para entrar embaixo). Céu: SkyTraffic (naves, combate, estrelas cadentes).
    /// </summary>
    public static partial class SandboxBuilder
    {
        private static bool buildMap3v3;

        private const string MapScenePath = "Assets/_Project/Scenes/Mapa_3v3.unity";
        private const string StationKit = "Assets/ThirdParty/Kenney/SpaceStationKit";
        private const string SpaceKit = "Assets/ThirdParty/Kenney/SpaceKit";
        private const string UskEnv = "Assets/ThirdParty/Quaternius/UltimateSpaceKit/Environment";
        private const string SkyFolder = "Assets/ThirdParty/Kenney/SkyboxesSpace";
        private const string SfxFolder = "Assets/_Project/Audio/SFX_SciFi";

        private const float DeckHalfX = 20f;
        private const float DeckHalfZ = 38f;

        private static readonly Color HumanTeam = new Color(0.44f, 0.76f, 1f);   // Gelo
        private static readonly Color NonHumanTeam = new Color(1f, 0.42f, 0.34f); // Marte

        [MenuItem("Sci-Fi/6. Montar mapa 3 contra 3", priority = 6)]
        public static void BuildMap3v3Menu()
        {
            buildMap3v3 = true;
            try { BuildScene(false, true); }
            finally { buildMap3v3 = false; }
        }

        private static Transform mapRoot;
        private static int mapClimb, mapGround, mapBlock;
        private static Material mDeck, mDeckDark, mHull, mHullDark, mArmor, mStripe, mYellow, mStationToon;

        private static Vector3 BuildMap3v3(int groundLayer, int climbableLayer, int nonClimbableLayer, int targetLayer,
            Material botMaterial, float standHeight)
        {
            mapGround = groundLayer;
            mapClimb = climbableLayer;
            mapBlock = nonClimbableLayer;
            mapRoot = new GameObject("Mapa_PortaNaves").transform;

            // Paleta da nave: cinza naval com faixas azuis (casco) e marcações amarelas no convés.
            mDeck = MapToon("Nave_Conves", new Color(0.3f, 0.33f, 0.4f), 0f);
            mDeckDark = MapToon("Nave_Conves_Escuro", new Color(0.2f, 0.22f, 0.28f), 0f);
            mHull = MapToon("Nave_Casco", new Color(0.52f, 0.55f, 0.62f), 0.0015f);
            mHullDark = MapToon("Nave_Casco_Escuro", new Color(0.28f, 0.3f, 0.37f), 0.0015f);
            mArmor = MapToon("Nave_Blindagem", new Color(0.4f, 0.43f, 0.5f), 0.0015f);
            mStripe = MapToon("Nave_Faixa_Azul", new Color(0.2f, 0.36f, 0.7f), 0.0015f);
            mYellow = MapToon("Nave_Marcacao", new Color(0.95f, 0.75f, 0.25f), 0f);
            mStationToon = KitToon("Mapa_Kenney_Estacao", $"{StationKit}/Textures/colormap.png");

            SetupSpaceLighting();
            BuildDeck();
            BuildHull();
            BuildReactorPlatform(out Transform reactor);
            BuildCommandIsland();
            for (int s = 0; s < 2; s++)
            {
                bool north = s == 1;
                BuildBase(north);
                BuildCatapultHalf(north);
                BuildDeckCover(north);
                BuildParkourWalls(north);
                BuildHealZone(north);
            }
            BuildSky();

            // Ponto de nascimento dos Humanos (o modo usa para renascer).
            Vector3 spawn = new Vector3(0f, 0.65f, -33f);
            var spawnPoint = new GameObject("Nascimento_Humanos").transform;
            spawnPoint.SetParent(mapRoot, false);
            spawnPoint.SetPositionAndRotation(spawn, Quaternion.identity);

            // Modo de jogo: Coleta de Orbes.
            var mode = new GameObject("Modo_ColetaDeOrbes").AddComponent<OrbGrabMode>();
            Assign(mode, "reactor", reactor);
            Assign(mode, "humanSpawn", spawnPoint);
            Assign(mode, "orbMaterial", GetUnlitMaterial("Nave_Orbe", new Color(4f, 2.9f, 0.6f)));
            Assign(mode, "spawnSound", AssetDatabase.LoadAssetAtPath<AudioClip>($"{SfxFolder}/sabre_ligar.ogg"));
            Assign(mode, "pickupSound", AssetDatabase.LoadAssetAtPath<AudioClip>($"{SfxFolder}/ui_confirmar.ogg"));
            Assign(mode, "winSound", AssetDatabase.LoadAssetAtPath<AudioClip>($"{SfxFolder}/anuncio_5.ogg"));
            Assign(mode, "pickupFx", Cfx("CFXR3 Hit Light B (Air)"));

            // Bots dos Não-Humanos para testar (F5 liga/desliga o ataque).
            var bots = new GameObject("Bots_NaoHumanos").transform;
            CreateTrainingBot(bots, "Atirador_Ilha", new Vector3(11.3f, 3.5f, 1.5f), false, spawn, botMaterial, targetLayer,
                standHeight, TrainingBot.BotAttack.Shooter);
            CreateTrainingBot(bots, "Atirador_Torre", new Vector3(-15f, 3.2f, 26f), false, spawn, botMaterial, targetLayer,
                standHeight, TrainingBot.BotAttack.Shooter);
            CreateTrainingBot(bots, "Espadachim_Reator", new Vector3(1.2f, 0f, 16.5f), false, spawn, botMaterial, targetLayer,
                standHeight, TrainingBot.BotAttack.Saber);
            CreateTrainingBot(bots, "Alvo_Catapulta", new Vector3(-13f, 1.8f, 3f), false, spawn, botMaterial, targetLayer, standHeight);
            return spawn;
        }

        // ===================== Espelho (sul = Humanos/cauda, norte = Não-Humanos/bico) =====================

        private static Vector3 M(bool north, float x, float y, float z) => new Vector3(x, y, north ? -z : z);
        private static float MYaw(bool north, float yaw) => north ? 180f - yaw : yaw;
        private static Color TeamColor(bool north) => north ? NonHumanTeam : HumanTeam;
        private static Material TeamGlow(bool north) =>
            GetUnlitMaterial(north ? "Mapa_Time_NaoHumanos" : "Mapa_Time_Humanos", TeamColor(north) * 2.2f);

        // ===================== Convés e borda (campo de força) =====================

        private static void BuildDeck()
        {
            Transform deck = Group("Conves");
            Block("Conves", deck, new Vector3(0f, -0.25f, 0f), new Vector3(DeckHalfX * 2f, 0.5f, DeckHalfZ * 2f), mDeck, mapGround);
            // Marcações de porta-aviões: linha amarela central, tracejados laterais e juntas das placas.
            Block("Linha_Central", deck, new Vector3(0f, 0.006f, 0f), new Vector3(0.35f, 0.01f, DeckHalfZ * 2f - 2f), mYellow,
                mapGround, collider: false);
            foreach (float x in new[] { -7.5f, 7.5f })
                for (int i = -6; i <= 6; i++)
                    Block("Tracejado", deck, new Vector3(x, 0.006f, i * 5.5f), new Vector3(0.18f, 0.01f, 2.6f), mYellow,
                        mapGround, collider: false);
            for (int i = -7; i <= 7; i++)
                Block("Junta_Placa", deck, new Vector3(0f, 0.004f, i * 5f), new Vector3(DeckHalfX * 2f - 0.4f, 0.01f, 0.06f), mDeckDark,
                    mapGround, collider: false);

            // Borda: amurada baixa (1 m) + campo de força azul até 6 m + parede invisível alta.
            Transform edge = Group("Borda");
            Material glow = GetUnlitMaterial("Mapa_Grade_Luz", new Color(0.4f, 1.4f, 2.4f));
            foreach (int sx in new[] { -1, 1 })
            {
                Block("Amurada", edge, new Vector3(sx * (DeckHalfX - 0.2f), 0.5f, 0f), new Vector3(0.4f, 1f, DeckHalfZ * 2f), mArmor, mapBlock);
                Block("Amurada_Luz", edge, new Vector3(sx * (DeckHalfX - 0.2f), 1.02f, 0f), new Vector3(0.42f, 0.04f, DeckHalfZ * 2f),
                    glow, mapBlock, collider: false);
                Block("Amurada", edge, new Vector3(0f, 0.5f, sx * (DeckHalfZ - 0.2f)), new Vector3(DeckHalfX * 2f, 1f, 0.4f), mArmor, mapBlock);
                Block("Amurada_Luz", edge, new Vector3(0f, 1.02f, sx * (DeckHalfZ - 0.2f)), new Vector3(DeckHalfX * 2f, 0.04f, 0.42f),
                    glow, mapBlock, collider: false);
                Invisible(edge, new Vector3(sx * (DeckHalfX + 0.3f), 12f, 0f), new Vector3(1f, 24f, DeckHalfZ * 2f + 2f));
                Invisible(edge, new Vector3(0f, 12f, sx * (DeckHalfZ + 0.3f)), new Vector3(DeckHalfX * 2f + 2f, 24f, 1f));
            }
        }

        // ===================== Casco, asas, bico e cauda (só visual) =====================

        private static void BuildHull()
        {
            Transform h = Group("Casco");
            Block("Casco_Principal", h, new Vector3(0f, -4.2f, 0f), new Vector3(40f, 7.4f, 76f), mHull, mapBlock, collider: false);
            Block("Quilha", h, new Vector3(0f, -9.5f, 0f), new Vector3(26f, 4f, 68f), mHullDark, mapBlock, collider: false);
            Material windows = GetUnlitMaterial("Nave_Janelas", new Color(1.4f, 1.6f, 2.2f));
            foreach (int sx in new[] { -1, 1 })
            {
                // Faixas azuis diagonais e janelas no costado.
                for (int i = 0; i < 3; i++)
                    Block("Faixa_Casco", h, new Vector3(sx * 20.05f, -3.6f, -20f + i * 2.2f), new Vector3(0.1f, 6.8f, 1.1f), mStripe, mapBlock,
                        new Vector3(28f, 0f, 0f), collider: false);
                Block("Janelas", h, new Vector3(sx * 20.06f, -2.2f, 8f), new Vector3(0.08f, 0.35f, 40f), windows, mapBlock, collider: false);
                Block("Janelas", h, new Vector3(sx * 20.06f, -3.4f, 8f), new Vector3(0.08f, 0.35f, 40f), windows, mapBlock, collider: false);

                // Asas: raiz grossa, asa larga e ponta inclinada (abaixo do convés, fora do campo de força).
                Block("Asa_Raiz", h, new Vector3(sx * 26f, -2.6f, -4f), new Vector3(12f, 2.4f, 30f), mHull, mapBlock, collider: false);
                Block("Asa", h, new Vector3(sx * 40f, -2.8f, -8f), new Vector3(20f, 1.2f, 22f), mHull, mapBlock,
                    new Vector3(0f, sx * 12f, sx * -4f), collider: false);
                Block("Asa_Faixa", h, new Vector3(sx * 40f, -2.15f, -8f), new Vector3(18f, 0.1f, 1.4f), mStripe, mapBlock,
                    new Vector3(0f, sx * 12f, sx * -4f), collider: false);
                Block("Asa_Ponta", h, new Vector3(sx * 52f, -3.4f, -15f), new Vector3(8f, 0.8f, 9f), mHullDark, mapBlock,
                    new Vector3(0f, sx * 30f, sx * -8f), collider: false);
                // Motor embaixo da asa com bocal brilhando.
                Block("Motor_Asa", h, new Vector3(sx * 36f, -4.8f, -14f), new Vector3(4.4f, 4f, 16f), mHullDark, mapBlock, collider: false);
                Glow(h, new Vector3(sx * 36f, -4.8f, -22.05f), 3.2f, new Color(0.5f, 1.4f, 3f));
                // Canhões na asa (enfeite, longe do campo).
                Prop($"{SpaceKit}/turret_double.fbx", new Vector3(sx * 44f, -2.2f, -4f), sx > 0 ? -90f : 90f, 3f, true, h, mapBlock, false);
            }

            // Bico (norte): fatias cada vez mais estreitas e baixas, e uma lança na ponta.
            for (int i = 0; i < 6; i++)
            {
                float w = 40f * (1f - i / 6.5f);
                float hh = 7.4f * (1f - i / 9f);
                Block("Bico", h, new Vector3(0f, -4.2f + i * 0.35f, DeckHalfZ + 3f + i * 6f), new Vector3(w, hh, 6.2f),
                    i % 2 == 0 ? mHull : mHullDark, mapBlock, collider: false);
            }
            Block("Bico_Lanca", h, new Vector3(0f, -1.5f, DeckHalfZ + 40f), new Vector3(1.2f, 1.2f, 12f), mHullDark, mapBlock, collider: false);
            Block("Bico_Faixa", h, new Vector3(0f, -0.48f, DeckHalfZ + 14f), new Vector3(1.4f, 0.05f, 24f), mStripe, mapBlock, collider: false);

            // Cauda (sul): bloco dos motores com 3 bocais azuis, aleta e luzes.
            Block("Cauda", h, new Vector3(0f, -4.5f, -DeckHalfZ - 5f), new Vector3(36f, 9f, 10f), mHullDark, mapBlock, collider: false);
            Block("Aleta", h, new Vector3(0f, 2.5f, -DeckHalfZ - 6f), new Vector3(0.8f, 8f, 7f), mHull, mapBlock, collider: false);
            Block("Aleta_Faixa", h, new Vector3(0f, 4.5f, -DeckHalfZ - 6f), new Vector3(0.85f, 1f, 6f), mStripe, mapBlock, collider: false);
            foreach (float x in new[] { -11f, 0f, 11f })
            {
                Glow(h, new Vector3(x, -4.5f, -DeckHalfZ - 10.05f), 6f, new Color(0.5f, 1.3f, 3.2f));
                PointLight(h, new Vector3(x, -4.5f, -DeckHalfZ - 13f), new Color(0.45f, 0.7f, 1f), 4f, 18f);
            }
        }

        // ===================== Centro: reator (objetivo) =====================

        private static void BuildReactorPlatform(out Transform reactor)
        {
            Transform c = Group("Reator");
            Block("Reator_Plataforma", c, new Vector3(0f, 0.6f, 0f), new Vector3(8f, 1.2f, 8f), mArmor, mapClimb);
            Block("Reator_Topo", c, new Vector3(0f, 1.205f, 0f), new Vector3(7.6f, 0.01f, 7.6f), mDeckDark, mapClimb, collider: false);
            Material amber = GetUnlitMaterial("Mapa_Ambar_Luz", new Color(2.2f, 1.5f, 0.5f));
            foreach (int sx in new[] { -1, 1 })
                Block("Reator_Borda", c, new Vector3(sx * 4.02f, 1.05f, 0f), new Vector3(0.04f, 0.1f, 8f), amber, mapClimb, collider: false);
            for (int s = 0; s < 2; s++)
            {
                bool north = s == 1;
                Ramp("Reator_Rampa", c, M(north, 0f, 0f, -7.6f), M(north, 0f, 1.2f, -4f), 4.5f, mDeckDark);
            }
            // O reator: base blindada, anel e núcleo roxo brilhando (os orbes saem dele).
            Material orb = GetUnlitMaterial("Nave_Orbe", new Color(4f, 2.9f, 0.6f));
            Block("Reator_Base", c, new Vector3(0f, 1.9f, 0f), new Vector3(1.6f, 1.4f, 1.6f), mHullDark, mapClimb);
            Disc("Reator_Anel", c, new Vector3(0f, 2.62f, 0f), 2f, orb);
            GameObject core = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            core.name = "Reator_Nucleo";
            Object.DestroyImmediate(core.GetComponent<Collider>());
            core.transform.SetParent(c, false);
            core.transform.position = new Vector3(0f, 3.1f, 0f);
            core.transform.localScale = Vector3.one * 0.9f;
            core.GetComponent<MeshRenderer>().sharedMaterial = orb;
            PointLight(c, new Vector3(0f, 3.4f, 0f), new Color(1f, 0.8f, 0.35f), 3f, 12f);
            reactor = new GameObject("Saida_Orbes").transform;
            reactor.SetParent(c, false);
            reactor.position = new Vector3(0f, 1.2f, 0f);
        }

        // ===================== Leste: ilha de comando (rota alta) =====================

        private static void BuildCommandIsland()
        {
            Transform t = Group("Ilha_Comando");
            // Torre maciça da ponte (não dá para entrar) com janelas e antenas no topo.
            Block("Ilha_Torre", t, new Vector3(16.5f, 5f, 0f), new Vector3(5f, 10f, 14f), mHull, mapClimb);
            Block("Ilha_Ponte", t, new Vector3(16f, 10.8f, 0f), new Vector3(6.5f, 1.6f, 9f), mHullDark, mapBlock, collider: false);
            Material windows = GetUnlitMaterial("Nave_Janelas", new Color(1.4f, 1.6f, 2.2f));
            Block("Ilha_Janelas", t, new Vector3(12.73f, 10.9f, 0f), new Vector3(0.05f, 0.5f, 8.5f), windows, mapBlock, collider: false);
            Block("Ilha_Janelas", t, new Vector3(13.98f, 7.5f, 0f), new Vector3(0.05f, 0.4f, 12f), windows, mapBlock, collider: false);
            Block("Ilha_Faixa", t, new Vector3(13.98f, 5.8f, 0f), new Vector3(0.06f, 1.2f, 14f), mStripe, mapBlock, collider: false);
            Prop($"{SpaceKit}/satelliteDish_detailed.fbx", new Vector3(17f, 11.6f, 2.5f), -60f, 3f, true, t, mapBlock, false);
            Block("Ilha_Antena", t, new Vector3(17.5f, 14f, -2.5f), new Vector3(0.2f, 5f, 0.2f), mHullDark, mapBlock, collider: false);

            // Deck de artilharia (3,5 m) colado na torre: base maciça embaixo (sem vão), mureta e duas rampas longas.
            Block("Deck_Artilharia", t, new Vector3(12f, 3.3f, 0f), new Vector3(4f, 0.4f, 14f), mArmor, mapClimb);
            Block("Deck_Base", t, new Vector3(12f, 1.55f, 0f), new Vector3(4f, 3.1f, 14f), mHullDark, mapClimb);
            Block("Deck_Mureta", t, new Vector3(10.15f, 4f, 0f), new Vector3(0.3f, 1f, 7f), mArmor, mapClimb);
            Block("Deck_Mureta_Luz", t, new Vector3(10.15f, 4.52f, 0f), new Vector3(0.32f, 0.05f, 7f),
                GetUnlitMaterial("Mapa_Grade_Luz", new Color(0.4f, 1.4f, 2.4f)), mapClimb, collider: false);
            for (int s = 0; s < 2; s++)
            {
                bool north = s == 1;
                Ramp("Rampa_Ilha", t, M(north, 12f, 0f, -17.5f), M(north, 12f, 3.5f, -7f), 4f, mDeckDark);
                Block("Rampa_Ilha_Luz", t, M(north, 10.02f, 1.75f, -12.25f), new Vector3(0.04f, 0.06f, 10.5f),
                    GetUnlitMaterial("Mapa_Ambar_Luz", new Color(2.2f, 1.5f, 0.5f)), mapClimb, collider: false);
                Block("Deck_Caixa_Blindada", t, M(north, 12.8f, 4.1f, -4.5f), new Vector3(1.4f, 1.2f, 1.2f), mArmor, mapClimb);
            }
        }

        // ===================== Oeste: catapulta de lançamento =====================

        private static void BuildCatapultHalf(bool north)
        {
            Transform t = Group(north ? "Catapulta_Norte" : "Catapulta_Sul");
            Block("Catapulta", t, M(north, -13f, 0.9f, -3f), new Vector3(6f, 1.8f, 6f), mArmor, mapClimb);
            Block("Catapulta_Trilho", t, M(north, -13f, 1.81f, -3f), new Vector3(0.5f, 0.02f, 6f), TeamGlow(north), mapClimb, collider: false);
            Ramp("Catapulta_Rampa", t, M(north, -13f, 0f, -13f), M(north, -13f, 1.8f, -6f), 6f, mDeckDark);
            Block("Catapulta_Cobertura", t, M(north, -14.3f, 2.3f, -2f), new Vector3(2f, 1f, 0.6f), mArmor, mapClimb);
            // Caça estacionado (cobertura grande e maciça) e contêineres de carga.
            Prop($"{SpaceKit}/craft_speederA.fbx", M(north, -16.5f, 0f, -18.5f), MYaw(north, 0f), 5f, false, t, mapClimb, true);
            Prop($"{StationKit}/container-tall.fbx", M(north, -6.5f, 0f, -14.5f), MYaw(north, 90f), 2.2f, true, t, mapClimb, true, mStationToon);
            Prop($"{StationKit}/container-wide.fbx", M(north, -18.3f, 0f, -9f), MYaw(north, 90f), 1.3f, true, t, mapClimb, true, mStationToon);
        }

        // ===================== Cobertura espalhada no convés =====================

        private static void BuildDeckCover(bool north)
        {
            Transform t = Group(north ? "Cobertura_Norte" : "Cobertura_Sul");
            Material vent = GetUnlitMaterial("Nave_Respiro", new Color(0.4f, 1.1f, 2f));
            // Respiros do convés (baixos: dá para pular por cima / vault).
            Block("Respiro", t, M(north, 5f, 0.35f, -9.5f), new Vector3(2.4f, 0.7f, 1.2f), mHullDark, mapClimb);
            Block("Respiro_Grade", t, M(north, 5f, 0.71f, -9.5f), new Vector3(2f, 0.02f, 0.8f), vent, mapClimb, collider: false);
            Block("Respiro", t, M(north, -4.5f, 0.35f, -11f), new Vector3(1.2f, 0.7f, 2.4f), mHullDark, mapClimb);
            Block("Respiro_Grade", t, M(north, -4.5f, 0.71f, -11f), new Vector3(0.8f, 0.02f, 2f), vent, mapClimb, collider: false);
            // Barricadas blindadas (cobertura em pé), canhão de defesa e caixa de carga.
            Block("Barricada", t, M(north, 3f, 0.65f, -20f), new Vector3(3f, 1.3f, 0.7f), mArmor, mapClimb);
            Block("Barricada", t, M(north, 15.5f, 0.65f, -23f), new Vector3(0.7f, 1.3f, 3f), mArmor, mapClimb);
            Prop($"{SpaceKit}/turret_double.fbx", M(north, 7f, 0f, -16f), MYaw(north, 0f), 2f, true, t, mapClimb, true);
            Prop($"{StationKit}/container.fbx", M(north, -2.5f, 0f, -18f), MYaw(north, 0f), 1.1f, true, t, mapClimb, true, mStationToon);
        }

        // ===================== Parkour: escudos defletores (paredes de correr) =====================

        /// <summary>
        /// Escudos defletores do convés (placas blindadas em pé, 4,5 m): paredes para correr nelas e pular de uma
        /// para outra. Dois pares por lado (corredor entre eles ~4 m) + uma placa perto de cada torre.
        /// Também servem de cobertura alta. A faixa azul em cima mostra que dá para correr nela.
        /// </summary>
        private static void BuildParkourWalls(bool north)
        {
            Transform t = Group(north ? "Parkour_Norte" : "Parkour_Sul");
            Material glow = GetUnlitMaterial("Mapa_Grade_Luz", new Color(0.4f, 1.4f, 2.4f));
            foreach (var (x, z, length) in new[]
                     {
                         (-2.6f, -12.5f, 6f),  // par do meio (oeste)
                         (2.6f, -12.5f, 6f),   // par do meio (leste): correr de um lado para o outro
                         (-8f, -21f, 6.5f),    // perto da torre de vigia
                         (9f, -23f, 6.5f),     // flanco leste, antes da rampa da ilha
                     })
            {
                Block("Defletor", t, M(north, x, 2.25f, z), new Vector3(0.45f, 4.5f, length), mArmor, mapClimb);
                Block("Defletor_Faixa", t, M(north, x, 4.3f, z), new Vector3(0.47f, 0.08f, length), glow, mapClimb, collider: false);
                Block("Defletor_Base", t, M(north, x, 0.15f, z), new Vector3(0.9f, 0.3f, length + 0.4f), mHullDark, mapClimb);
            }
        }

        // ===================== Regeneração (na base) =====================

        private static void BuildHealZone(bool north)
        {
            Transform t = Group(north ? "Regeneracao_Norte" : "Regeneracao_Sul");
            Vector3 at = M(north, 0f, 0.6f, -33f);
            Material green = GetUnlitMaterial("Nave_Cura", new Color(0.35f, 2.4f, 0.8f));
            Disc("Cura_Anel", t, at + Vector3.up * 0.003f, 6.2f, green);
            Disc("Cura_Miolo", t, at + Vector3.up * 0.005f, 5.8f, mDeckDark);
            GameObject pulse = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            pulse.name = "Cura_Onda";
            Object.DestroyImmediate(pulse.GetComponent<Collider>());
            pulse.transform.SetParent(t, false);
            pulse.transform.position = at + Vector3.up * 0.007f;
            pulse.transform.localScale = new Vector3(1f, 0.004f, 1f);
            var r = pulse.GetComponent<MeshRenderer>();
            r.sharedMaterial = GetAdditiveMaterial("Nave_Cura_Onda", new Color(0.3f, 1.6f, 0.6f, 0.5f));
            r.shadowCastingMode = ShadowCastingMode.Off;
            PointLight(t, at + Vector3.up * 2f, new Color(0.4f, 1f, 0.55f), 1.8f, 7f);

            var zone = new GameObject("Area_Regeneracao").AddComponent<HealZone>();
            zone.transform.SetParent(t, false);
            zone.transform.position = at;
            AssignFloat(zone, "radius", 3.1f);
            Assign(zone, "pulse", pulse.transform);
        }

        // ===================== Base de cada time =====================

        private static void BuildBase(bool north)
        {
            Transform b = Group(north ? "Base_NaoHumanos" : "Base_Humanos");
            Material glow = TeamGlow(north);
            Block("Deck_Base", b, M(north, 0f, 0.3f, -33f), new Vector3(18f, 0.6f, 7f), mDeckDark, mapClimb);
            Ramp("Rampa_Base", b, M(north, 0f, 0f, -27.5f), M(north, 0f, 0.6f, -29.5f), 18f, mDeckDark);
            Block("Borda_Base", b, M(north, 0f, 0.605f, -29.55f), new Vector3(18f, 0.02f, 0.12f), glow, mapClimb, collider: false);
            Disc("Anel_Nascimento", b, M(north, 0f, 0.61f, -33f), 5f, glow);
            Disc("Anel_Centro", b, M(north, 0f, 0.615f, -33f), 4.6f, mDeckDark);
            PointLight(b, M(north, 0f, 3f, -33f), TeamColor(north), 3f, 12f);
            foreach (float x in new[] { -6f, 6f })
            {
                Block("Barricada_Base", b, M(north, x, 1.25f, -30.2f), new Vector3(3f, 1.3f, 0.6f), mArmor, mapClimb);
                Block("Barricada_Luz", b, M(north, x, 1.91f, -30.2f), new Vector3(3f, 0.04f, 0.62f), glow, mapClimb, collider: false);
            }
            // Torre de vigia (oeste): base maciça, plataforma a 3,2 m, escada de blocos e mureta.
            Block("Torre_Plataforma", b, M(north, -15f, 3f, -26f), new Vector3(5f, 0.4f, 5f), mArmor, mapClimb);
            Block("Torre_Base", b, M(north, -15f, 1.4f, -26f), new Vector3(4f, 2.8f, 4f), mHullDark, mapClimb);
            Block("Torre_Mureta", b, M(north, -15f, 3.65f, -23.65f), new Vector3(5f, 0.9f, 0.3f), mArmor, mapClimb);
            Block("Torre_Luz", b, M(north, -15f, 4.12f, -23.65f), new Vector3(5f, 0.05f, 0.32f), glow, mapClimb, collider: false);
            for (int i = 0; i < 6; i++)
            {
                float h = 3.2f * (i + 1) / 6f;
                Block("Torre_Degrau", b, M(north, -12.15f + 0.7f * (5 - i), h * 0.5f, -26f), new Vector3(0.7f, h, 2f), mHullDark, mapClimb);
            }
            Prop($"{StationKit}/container-wide.fbx", M(north, 14f, 0f, -33f), MYaw(north, 0f), 1.3f, true, b, mapClimb, true, mStationToon);
            Prop($"{StationKit}/container-tall.fbx", M(north, 17.5f, 0f, -30f), MYaw(north, 0f), 2.2f, true, b, mapClimb, true, mStationToon);
        }

        // ===================== Céu =====================

        private static void BuildSky()
        {
            Transform d = Group("Ceu");
            var planets = new System.Collections.Generic.List<Object>();
            foreach (var (file, pos, size) in new[]
                     {
                         ("Planet_5", new Vector3(170f, 75f, 70f), 80f),
                         ("Planet_2", new Vector3(-150f, 95f, -170f), 50f),
                         ("Planet_8", new Vector3(40f, 150f, 240f), 34f),
                     })
            {
                GameObject p = Prop($"{UskEnv}/{file}.fbx", pos, 0f, size, true, d, mapBlock, false);
                if (p == null) continue;
                foreach (Transform x in p.GetComponentsInChildren<Transform>(true)) x.gameObject.isStatic = false;
                planets.Add(p.transform);
            }

            var traffic = new GameObject("Trafego_Espacial").AddComponent<SkyTraffic>();
            traffic.transform.SetParent(d, false);
            AssignArray(traffic, "fighters", LoadModels(SpaceKit, "craft_speederA", "craft_speederB", "craft_speederD", "craft_racer"));
            AssignArray(traffic, "cargoShips", LoadModels(SpaceKit, "craft_cargoA", "craft_cargoB", "craft_miner"));
            AssignArray(traffic, "planets", planets.ToArray());
            Assign(traffic, "trailMaterial", GetAdditiveMaterial("Nave_Rastro_Ceu", Color.white));
            Assign(traffic, "laserRed", GetUnlitMaterial("Nave_Laser_Vermelho", new Color(4f, 0.4f, 0.3f)));
            Assign(traffic, "laserBlue", GetUnlitMaterial("Nave_Laser_Azul", new Color(0.4f, 1.2f, 4f)));
            Assign(traffic, "explosionFx", Cfx("CFXR Explosion 1"));
        }

        private static Object[] LoadModels(string folder, params string[] names)
        {
            var list = new System.Collections.Generic.List<Object>();
            foreach (string n in names)
            {
                var go = AssetDatabase.LoadAssetAtPath<GameObject>($"{folder}/{n}.fbx");
                if (go != null) list.Add(go);
            }
            return list.ToArray();
        }

        // ===================== Luz e céu =====================

        private static void SetupSpaceLighting()
        {
            var sun = new GameObject("Luz_Estrela").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(0.95f, 0.95f, 1f);
            sun.intensity = 1.3f;
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(50f, -35f, 0f);
            RenderSettings.sun = sun;

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.45f, 0.48f, 0.68f);
            RenderSettings.ambientEquatorColor = new Color(0.34f, 0.32f, 0.46f);
            RenderSettings.ambientGroundColor = new Color(0.16f, 0.14f, 0.2f);

            string skyPath = $"{SkyFolder}/skybox-space-nebula.png";
            if (AssetImporter.GetAtPath(skyPath) is TextureImporter importer && (importer.mipmapEnabled || importer.maxTextureSize < 4096))
            {
                importer.mipmapEnabled = false;
                importer.maxTextureSize = 4096;
                importer.wrapModeU = TextureWrapMode.Repeat;
                importer.wrapModeV = TextureWrapMode.Clamp;
                importer.SaveAndReimport();
            }
            var skyTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(skyPath);
            Shader panoramic = Shader.Find("Skybox/Panoramic");
            if (skyTexture != null && panoramic != null)
            {
                string matPath = $"{MaterialFolder}/Mapa_Ceu_Nebulosa.mat";
                var sky = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                if (sky == null) { sky = new Material(panoramic); AssetDatabase.CreateAsset(sky, matPath); }
                sky.shader = panoramic;
                sky.SetTexture("_MainTex", skyTexture);
                sky.SetFloat("_Exposure", 1.05f);
                sky.SetFloat("_Rotation", 40f);
                EditorUtility.SetDirty(sky);
                RenderSettings.skybox = sky;
            }

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.1f, 0.1f, 0.2f);
            RenderSettings.fogStartDistance = 90f;
            RenderSettings.fogEndDistance = 320f;

            string profilePath = "Assets/_Project/Generated/PosProcessamento_Mapa3v3.asset";
            EnsureFolder("Assets/_Project/Generated");
            AssetDatabase.DeleteAsset(profilePath);
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            Bloom bloom = profile.Add<Bloom>(true);
            bloom.threshold.Override(1.05f);
            bloom.intensity.Override(0.6f);
            bloom.scatter.Override(0.65f);
            Tonemapping tonemapping = profile.Add<Tonemapping>(true);
            tonemapping.mode.Override(TonemappingMode.Neutral);
            ColorAdjustments color = profile.Add<ColorAdjustments>(true);
            color.postExposure.Override(0.2f);
            color.contrast.Override(14f);
            color.saturation.Override(15f);
            Vignette vignette = profile.Add<Vignette>(true);
            vignette.intensity.Override(0.22f);
            AssetDatabase.CreateAsset(profile, profilePath);
            foreach (VolumeComponent component in profile.components) AssetDatabase.AddObjectToAsset(component, profile);

            var volume = new GameObject("PosProcessamento").AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = profile;
        }

        // ===================== Utilidades =====================

        private static Transform Group(string name)
        {
            var t = new GameObject(name).transform;
            t.SetParent(mapRoot, false);
            return t;
        }

        /// <summary>
        /// Rampa MACIÇA (cunha): a face de cima vai de low até high; o resto do bloco fica enterrado no convés,
        /// então não existe espaço embaixo para entrar/se esconder.
        /// </summary>
        private static void Ramp(string name, Transform parent, Vector3 low, Vector3 high, float width, Material material)
        {
            Vector3 dir = high - low;
            const float thickness = 4f;
            Quaternion rotation = Quaternion.LookRotation(dir.normalized, Vector3.up);
            Vector3 normal = rotation * Vector3.up;
            Vector3 center = (low + high) * 0.5f - normal * (thickness * 0.5f);
            GameObject go = Block(name, parent, center, new Vector3(width, thickness, dir.magnitude + 0.3f), material, mapClimb);
            go.transform.rotation = rotation;
        }

        private static void Invisible(Transform parent, Vector3 center, Vector3 size)
        {
            // Camada "Ignore Raycast" (2): segura o corpo, mas tiro/granada/câmera passam (não se vê, não bloqueia tiro).
            GameObject wall = Block("Limite_Invisivel", parent, center, size, mDeck, 2);
            Object.DestroyImmediate(wall.GetComponent<MeshRenderer>());
        }

        /// <summary>Bocal de motor: disco brilhando virado para trás (-Z).</summary>
        private static void Glow(Transform parent, Vector3 position, float diameter, Color color)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = "Bocal_Motor";
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.position = position;
            go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            go.transform.localScale = new Vector3(diameter, 0.05f, diameter);
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = GetUnlitMaterial("Nave_Bocal", color);
            r.shadowCastingMode = ShadowCastingMode.Off;
        }

        private static void Disc(string name, Transform parent, Vector3 position, float diameter, Material material)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.position = position;
            go.transform.localScale = new Vector3(diameter, 0.006f, diameter);
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = ShadowCastingMode.Off;
        }

        private static void PointLight(Transform parent, Vector3 position, Color color, float intensity, float range)
        {
            var go = new GameObject("Luz");
            go.transform.SetParent(parent, false);
            go.transform.position = position;
            var light = go.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = color;
            light.intensity = intensity;
            light.range = range;
            light.shadows = LightShadows.None;
        }

        private static Material MapToon(string name, Color color, float outline)
        {
            Shader toon = Shader.Find("SciFi/Toon");
            if (toon == null) return GetMaterial(name, color);
            string path = $"{MaterialFolder}/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null) { material = new Material(toon); AssetDatabase.CreateAsset(material, path); }
            material.shader = toon;
            material.SetColor("_BaseColor", color);
            material.SetFloat("_OutlineWidth", outline);
            EditorUtility.SetDirty(material);
            return material;
        }

        private static Material KitToon(string name, string colormapPath)
        {
            Material material = MapToon(name, Color.white, 0.0015f);
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(colormapPath);
            if (texture != null && material.HasProperty("_BaseMap")) material.SetTexture("_BaseMap", texture);
            EditorUtility.SetDirty(material);
            return material;
        }

        /// <summary>
        /// Coloca um modelo: tamanho pela altura (byHeight) ou pelo maior lado, pé no y pedido e centro no x/z pedido.
        /// collide: colisão com a malha exata do modelo (sem caixa invisível sobrando).
        /// </summary>
        private static GameObject Prop(string path, Vector3 position, float yaw, float size, bool byHeight, Transform parent,
            int layer, bool collide, Material material = null)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null)
            {
                Debug.LogWarning($"[Mapa] Modelo não encontrado: {path}");
                return null;
            }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            go.transform.SetParent(parent, false);
            go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            go.transform.localScale = Vector3.one;
            foreach (Collider c in go.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);

            if (!TryGetBounds(go, out Bounds bounds) || bounds.size.sqrMagnitude < 1e-8f)
            {
                Object.DestroyImmediate(go);
                return null;
            }
            float current = byHeight ? bounds.size.y : Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, bounds.size.z));
            go.transform.localScale = Vector3.one * (size / Mathf.Max(0.0001f, current));
            TryGetBounds(go, out bounds);
            go.transform.position += new Vector3(position.x - bounds.center.x, position.y - bounds.min.y, position.z - bounds.center.z);
            TryGetBounds(go, out bounds);

            foreach (Renderer r in go.GetComponentsInChildren<Renderer>())
            {
                if (material != null)
                {
                    var mats = new Material[r.sharedMaterials.Length];
                    for (int i = 0; i < mats.Length; i++) mats[i] = material;
                    r.sharedMaterials = mats;
                }
                r.shadowCastingMode = ShadowCastingMode.On;
            }
            foreach (Transform t in go.GetComponentsInChildren<Transform>(true))
            {
                t.gameObject.layer = layer;
                t.gameObject.isStatic = true;
            }

            // Colisão = a malha visível de cada peça (nada de caixa maior que o modelo: tiro só para no que se vê).
            if (collide)
                foreach (MeshFilter filter in go.GetComponentsInChildren<MeshFilter>())
                    if (filter.sharedMesh != null)
                        filter.gameObject.AddComponent<MeshCollider>().sharedMesh = filter.sharedMesh;
            return go;
        }
    }
}
