using System;
using Rogue.Gameplay;
using UnityEngine;

namespace Rogue.UI
{
    /// <summary>
    /// Tudo que o menu inicial mostra: personagens dos 2 times (com o boneco 3D), armas e gadgets (com ícone),
    /// e as peças do cenário espacial. O menu Sci-Fi → 5 cria e preenche (Art/UI/MenuCatalog.asset).
    /// </summary>
    [CreateAssetMenu(menuName = "Rogue/UI/Catálogo do menu", fileName = "MenuCatalog")]
    public sealed class MenuCatalog : ScriptableObject
    {
        [Serializable]
        public sealed class CharacterEntry
        {
            public string name;
            [TextArea] public string description;
            public GameObject prefab;
            [Tooltip("Esqueleto humano do modelo (para tocar a animação parada na prévia).")]
            public Avatar avatar;
            [Tooltip("Altura do corpo no modelo (m): a prévia escala para 1,8 m.")]
            public float bodyHeight = 1.8f;
            [Tooltip("Agente humano: posição no Personagens.asset (skins). -1 = não-humano.")]
            public int rosterIndex = -1;
            [Header("Não-humanos (pintura anime)")]
            public Color bodyTint = Color.white;
            public Color glowColor = Color.black;
            [Header("Loja")]
            [Tooltip("Preço do agente (0 = já vem liberado).")]
            public int price;
            [Tooltip("Ligado: preço em Gravicoin (premium); desligado: Orbocoin.")]
            public bool premium;
            [Tooltip("Preço de cada skin extra (a 1ª é grátis), em Orbocoin.")]
            public int skinPrice = 300;

            public string ItemId => "agente." + name;
            public string SkinId(int skin) => skin <= 0 ? null : $"skin.{name}.{skin}";
        }

        public UiTheme theme;

        [Header("Times")]
        public CharacterRoster roster;
        public CharacterEntry[] humans = Array.Empty<CharacterEntry>();
        public CharacterEntry[] nonHumans = Array.Empty<CharacterEntry>();
        [Tooltip("Animação parada (humanoide) tocada na prévia.")]
        public RuntimeAnimatorController idleController;
        [Tooltip("Agentes humanos: as mesmas animações do menu já convertidas para o esqueleto do jogo (Legacy), " +
                 "na ordem sabre → guerreiro → sabre → vitória. Tocadas direto nos ossos, como no jogo (não ficam tortas).")]
        public AnimationClip[] humanMenuClips = Array.Empty<AnimationClip>();
        [Tooltip("Sabre de luz que aparece na mão durante a animação parada com o sabre (estado com tag \"Sabre\").")]
        public GameObject saberPrefab;
        public Material toonTemplate;

        [Header("Equipamento (a posição na lista do PlayerWeapons é o 'slot' de cada arma)")]
        public WeaponConfig[] primaries = Array.Empty<WeaponConfig>();
        public WeaponConfig[] secondaries = Array.Empty<WeaponConfig>();
        public WeaponConfig[] gadgets = Array.Empty<WeaponConfig>();
        [Tooltip("Sempre vão junto (só para mostrar): sabre, kit médico, barreira.")]
        public WeaponConfig[] fixedItems = Array.Empty<WeaponConfig>();

        [Header("Fundo do menu")]
        [Tooltip("Imagem fixa de fundo (ex.: feita por IA). Com ela, o espaço 3D (estrelas, planeta, naves) não é montado. " +
                 "O menu Sci-Fi → 5 pega sozinho o arquivo Art/UI/Fundo_Menu.png (ou .jpg).")]
        public Sprite backgroundImage;

        [Header("Cenário espacial")]
        public GameObject[] ships = Array.Empty<GameObject>();
        public Material planetMaterial;
        public Material atmosphereMaterial;
        public Material glowMaterial;
        public Material ringMaterial;
        public Material platformMaterial;

        public CharacterEntry[] ForTeam(Gameplay.Team team) => team == Gameplay.Team.Humanos ? humans : nonHumans;
    }
}
