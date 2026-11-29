using System.Collections.Generic;
using Rogue.Gameplay;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rogue.EditorTools
{
    /// <summary>
    /// Arena sci-fi: armas de energia (modelos do Kenney Blaster Kit) e o sabre de luz no lugar da katana.
    /// Cada arma tem som próprio (Kenney Sci-Fi Sounds tratados: graves e curtos), rastro colorido, efeito de
    /// saída/acerto (Cartoon FX) e números próprios. Escolha no inventário (B); a pistola blaster vai na tecla 2.
    ///
    /// | Arma               | Modelo     | Como joga                                          |
    /// | Rifle de Plasma    | blaster-d  | automático, médio, rastro verde                     |
    /// | Laser de Feixe     | blaster-p  | muito rápido e fraco: vira um feixe vermelho contínuo |
    /// | Canhão de Íons     | blaster-e  | 1 tiro forte por vez, exato, rastro azul grosso      |
    /// | Pistola Blaster    | blaster-c  | secundária, tiro a tiro, rastro laranja              |
    /// | Escopeta de Pulso  | blaster-a  | 7 pulsos roxos de perto                              |
    /// </summary>
    public static partial class SandboxBuilder
    {
        /// <summary>Uma arma pronta para ligar no PlayerWeapons (campo, números e pontos do modelo).</summary>
        private struct EnergyWeapon
        {
            public string field;
            public WeaponConfig config;
            public Transform model, muzzle, support, magazine, action, eject;
        }

        // ===================== Números =====================

        /// <summary>Arquivo da arma; os números só são escritos quando o arquivo é novo (dá para ajustar no Inspector).</summary>
        private static WeaponConfig GetEnergyConfig(string file, string display, WeaponSlot slot, int hitMask,
            System.Action<WeaponConfig> init)
        {
            WeaponConfig c = LoadOrCreate<WeaponConfig>($"{WeaponConfigFolder}/{file}.asset", out bool created);
            c.hitMask = hitMask;
            if (created)
            {
                c.displayName = display;
                c.slot = slot;
                c.kind = WeaponKind.Hitscan;
                c.firingGroundSpeedPenalty = 0.2f;
                c.equipTime = 0.4f;
                c.twoHanded = true;
                c.infiniteMagazine = true;
                c.infiniteReserve = true;
                c.autoReloadWhenEmpty = true;
                c.action = WeaponAction.None;
                c.shellLength = 0f; // energia: não solta cápsula
                c.muzzleFlashScale = 1f;
                init(c);
                c.defaultsVersion = ConfigUpgrades.WeaponVersion; // números já são os de agora
            }
            EditorUtility.SetDirty(c);
            return c;
        }

        private static void PlasmaStats(WeaponConfig c)
        {
            c.automatic = true; c.fireRate = 8f; c.damage = 16f; c.range = 140f;
            c.spreadDegrees = 0.7f; c.airSpreadDegrees = 1.6f; c.moveSpeedMultiplier = 0.97f;
            c.magazineSize = 32; c.reserveAmmo = 128; c.reloadTime = 2f;
            c.recoilVertical = 0.45f; c.recoilHorizontal = 0.25f; c.recoilDistance = 0.05f;
            c.aimHoldOffset = new Vector3(0.07f, -0.08f, 0.3f);
            c.tracerWidth = 0.05f; c.tracerDuration = 0.07f;
        }

        private static void BeamStats(WeaponConfig c)
        {
            c.automatic = true; c.fireRate = 20f; c.damage = 6f; c.range = 60f;
            c.spreadDegrees = 0.25f; c.airSpreadDegrees = 0.8f; c.moveSpeedMultiplier = 0.95f;
            c.magazineSize = 80; c.reserveAmmo = 320; c.reloadTime = 2.4f;
            c.recoilVertical = 0.08f; c.recoilHorizontal = 0.06f; c.recoilDistance = 0.01f;
            c.headshotMultiplier = 1.5f;
            c.aimHoldOffset = new Vector3(0.07f, -0.08f, 0.3f);
            c.tracerWidth = 0.045f; c.tracerDuration = 0.06f; // tiros colados = feixe contínuo
        }

        private static void IonStats(WeaponConfig c)
        {
            c.automatic = false; c.fireRate = 0.9f; c.damage = 80f; c.range = 250f;
            c.spreadDegrees = 0.15f; c.airSpreadDegrees = 5f; c.moveSpeedMultiplier = 0.88f;
            c.magazineSize = 4; c.reserveAmmo = 20; c.reloadTime = 2.8f;
            c.recoilVertical = 3f; c.recoilHorizontal = 0.6f; c.recoilDistance = 0.12f;
            c.headshotMultiplier = 1.6f;
            c.aimHoldOffset = new Vector3(0.07f, -0.07f, 0.25f);
            c.tracerWidth = 0.11f; c.tracerDuration = 0.3f;
        }

        private static void BlasterPistolStats(WeaponConfig c)
        {
            c.secondaryWeapon = true;
            c.automatic = false; c.fireRate = 5f; c.damage = 24f; c.range = 110f;
            c.spreadDegrees = 0.5f; c.airSpreadDegrees = 1.3f; c.moveSpeedMultiplier = 1.1f;
            c.magazineSize = 12; c.reserveAmmo = 60; c.reloadTime = 1.4f; c.equipTime = 0.3f;
            c.recoilVertical = 0.9f; c.recoilHorizontal = 0.3f; c.recoilDistance = 0.04f;
            c.aimHoldOffset = new Vector3(0.04f, -0.02f, 0.38f);
            c.tracerWidth = 0.04f; c.tracerDuration = 0.07f;
        }

        private static void PulseStats(WeaponConfig c)
        {
            c.automatic = false; c.fireRate = 1.3f; c.damage = 13f; c.pellets = 7; c.range = 35f;
            c.spreadDegrees = 4.5f; c.airSpreadDegrees = 6.5f; c.moveSpeedMultiplier = 0.95f;
            c.falloffStart = 5f; c.falloffEnd = 18f; c.falloffMinFactor = 0.25f;
            c.magazineSize = 6; c.reserveAmmo = 36; c.reloadTime = 2.2f;
            c.recoilVertical = 2.5f; c.recoilHorizontal = 0.8f; c.recoilDistance = 0.1f;
            c.aimHoldOffset = new Vector3(0.1f, -0.2f, 0.3f);
            c.tracerWidth = 0.03f; c.tracerDuration = 0.08f;
        }

        // ===================== Modelos =====================

        /// <summary>Material do Kenney com uma cor por arma (o colormap é o mesmo, o tom muda).</summary>
        private static Material KenneyTinted(string suffix, Color tint)
        {
            string path = $"{MaterialFolder}/M_Kenney_Blaster_{suffix}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            Shader toon = Shader.Find("SciFi/Toon");
            if (material == null && toon != null) { material = new Material(toon); AssetDatabase.CreateAsset(material, path); }
            if (material == null) return null;
            material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/ThirdParty/Kenney/BlasterKit/Textures/colormap.png"));
            material.SetColor("_BaseColor", tint);
            material.SetFloat("_OutlineWidth", 0.0016f);
            EditorUtility.SetDirty(material);
            return material;
        }

        /// <summary>Base de blocos (UMP para as de duas mãos, pistola para a blaster) + modelo do Kenney por cima.</summary>
        private static EnergyWeapon BuildEnergyGun(string field, WeaponConfig cfg, Transform root, Material mGun, Material mDark,
            bool pistol, string kenney, float length, Color tint)
        {
            var w = new EnergyWeapon { field = field, config = cfg };
            if (pistol)
                w.model = CreatePistol(root, mGun, mDark, out w.muzzle, out w.support, out w.magazine, out w.action, out w.eject);
            else
                w.model = CreateUmp(root, mGun, mDark, out w.muzzle, out w.support, out w.magazine, out w.action, out w.eject);
            w.model.name = cfg.displayName;
            ReskinGun(w.model, w.muzzle, $"Assets/ThirdParty/Kenney/BlasterKit/{kenney}.fbx", length, KenneyTinted(field, tint));
            // Mão esquerda mais para frente nas compridas.
            if (!pistol && w.support != null)
                w.support.localPosition = new Vector3(0f, -0.025f, Mathf.Clamp(length * 0.42f, 0.22f, 0.45f));
            w.action = null; // energia: nada mexe a cada tiro
            return w;
        }

        /// <summary>Cria as 5 armas de energia (configs, modelos, sons e efeitos).</summary>
        private static List<EnergyWeapon> CreateEnergyWeapons(Transform weaponRoot, Material mGun, Material mDark, int hitMask)
        {
            WeaponConfig plasma = GetEnergyConfig("RifleDePlasma", "Rifle de Plasma", WeaponSlot.PlasmaRifle, hitMask, PlasmaStats);
            WeaponConfig beam = GetEnergyConfig("LaserDeFeixe", "Laser de Feixe", WeaponSlot.BeamLaser, hitMask, BeamStats);
            WeaponConfig ion = GetEnergyConfig("CanhaoDeIons", "Canhão de Íons", WeaponSlot.IonCannon, hitMask, IonStats);
            WeaponConfig blaster = GetEnergyConfig("PistolaBlaster", "Pistola Blaster", WeaponSlot.BlasterPistol, hitMask, BlasterPistolStats);
            WeaponConfig pulse = GetEnergyConfig("EscopetaDePulso", "Escopeta de Pulso", WeaponSlot.PulseShotgun, hitMask, PulseStats);

            // Rastro (cor de energia HDR: brilha com o bloom) e efeitos de saída / acerto na parede / acerto no corpo.
            const string light = "CFXR3 Hit Light B (Air)";
            Energy(plasma, new Color(0.4f, 3.2f, 0.8f), light, 0.2f, "CFXR3 Hit Misc A", 0.35f, "CFXR Hit A (Red)", 0.3f);
            Energy(beam, new Color(3.5f, 0.25f, 0.2f), light, 0.1f, "CFXR3 Hit Fire B (Air)", 0.2f, "CFXR Hit A (Red)", 0.22f);
            Energy(ion, new Color(0.5f, 1.6f, 4f), "CFXR Impact Glowing HDR (Blue)", 0.25f,
                "CFXR Impact Glowing HDR (Blue)", 0.5f, "CFXR3 Hit Electric C (Air)", 0.6f);
            Energy(blaster, new Color(3.2f, 1.3f, 0.2f), light, 0.15f, "CFXR Hit D 3D (Yellow)", 0.22f, "CFXR Hit A (Red)", 0.28f);
            Energy(pulse, new Color(2.2f, 0.5f, 3.4f), "CFXR3 Hit Electric C (Air)", 0.3f, "CFXR3 Hit Ice B (Air)", 0.2f,
                "CFXR Hit A (Red)", 0.22f);

            // Sons: tiro próprio de cada uma; sacar/sem bala/recarga reaproveitam os da pasta.
            Dictionary<string, List<AudioClip>> clips = LoadSoundClips();
            EnergySounds(plasma, clips, "plasma_tiro", 0.75f, 120f, 1f);
            EnergySounds(beam, clips, "feixe_tiro", 0.45f, 80f, 1f);
            EnergySounds(ion, clips, "ion_tiro", 0.95f, 200f, 0.88f);
            EnergySounds(blaster, clips, "blaster_pistola_tiro", 0.7f, 100f, 1.12f);
            EnergySounds(pulse, clips, "pulso_tiro", 0.9f, 120f, 0.95f);

            return new List<EnergyWeapon>
            {
                BuildEnergyGun("plasmaRifle", plasma, weaponRoot, mGun, mDark, false, "blaster-d", 0.72f, new Color(0.75f, 1f, 0.8f)),
                BuildEnergyGun("beamLaser", beam, weaponRoot, mGun, mDark, false, "blaster-p", 0.7f, new Color(1f, 0.78f, 0.78f)),
                BuildEnergyGun("ionCannon", ion, weaponRoot, mGun, mDark, false, "blaster-e", 1.1f, new Color(0.75f, 0.88f, 1f)),
                BuildEnergyGun("blasterPistol", blaster, weaponRoot, mGun, mDark, true, "blaster-c", 0.27f, new Color(1f, 0.9f, 0.75f)),
                BuildEnergyGun("pulseShotgun", pulse, weaponRoot, mGun, mDark, false, "blaster-a", 0.68f, new Color(0.9f, 0.8f, 1f)),
            };
        }

        private static void Energy(WeaponConfig cfg, Color tracer, string muzzle, float muzzleScale, string impact,
            float impactScale, string body, float bodyScale)
        {
            Fx(cfg, muzzle, muzzleScale, impact, impactScale, body, bodyScale);
            cfg.tracerColor = tracer;
            EditorUtility.SetDirty(cfg);
        }

        private static void EnergySounds(WeaponConfig cfg, Dictionary<string, List<AudioClip>> clips, string fire,
            float volume, float range, float pitch)
        {
            Cue(cfg.fireSound, clips, fire, volume, 0.96f, 1.04f, 1f, range);
            Cue(cfg.equipSound, clips, "sacar_arma", 0.45f, 0.95f * pitch, 1.05f * pitch, 1f, 20f);
            Cue(cfg.dryFireSound, clips, "sem_bala", 0.5f, 0.95f * pitch, 1.05f * pitch, 1f, 15f);
            Cue(cfg.reloadOutSound, clips, "recarga_tira", 0.55f, 0.96f * pitch, 1.04f * pitch, 1f, 20f);
            Cue(cfg.reloadInSound, clips, "recarga_poe", 0.55f, 0.96f * pitch, 1.04f * pitch, 1f, 20f);
            Cue(cfg.reloadRackSound, clips, "recarga_engatilha", 0.55f, 0.96f * pitch, 1.04f * pitch, 1f, 20f);
            EditorUtility.SetDirty(cfg);
        }

        // ===================== Sabre de luz (no lugar da katana) =====================

        /// <summary>
        /// Sabre de luz: cabo metálico curto e lâmina de energia (núcleo branco + brilho colorido), luz e rastro
        /// quando corta. Mesmo ponto de giro e mão esquerda da katana (a animação de corte continua a mesma).
        /// </summary>
        private static Transform CreateLaserSaber(Transform parent, Material dark, Color bladeColor, out Transform supportGrip)
        {
            var saber = new GameObject("Sabre_de_Luz").transform;
            saber.SetParent(parent, false);

            Material metal = GetUnlitMaterial("M_Sabre_Cabo", new Color(0.55f, 0.58f, 0.62f));
            Part("Cabo", saber, new Vector3(0f, 0f, -0.1f), new Vector3(0.036f, 0.036f, 0.26f), metal);
            Part("Cabo_Anel_1", saber, new Vector3(0f, 0f, -0.16f), new Vector3(0.042f, 0.042f, 0.02f), dark);
            Part("Cabo_Anel_2", saber, new Vector3(0f, 0f, -0.04f), new Vector3(0.042f, 0.042f, 0.02f), dark);
            Part("Emissor", saber, new Vector3(0f, 0f, 0.035f), new Vector3(0.05f, 0.05f, 0.03f), dark);
            Part("Botao", saber, new Vector3(0f, 0.022f, -0.08f), new Vector3(0.012f, 0.01f, 0.018f),
                GetUnlitMaterial("M_Sabre_Botao", new Color(2f, 0.3f, 0.2f)));

            // Lâmina: cilindro brilhante (cor HDR = bloom) com um núcleo quase branco por dentro.
            const float bladeLength = 0.85f;
            Transform blade = Cylinder("Lamina", saber, new Vector3(0f, 0f, 0.05f + bladeLength * 0.5f),
                new Vector3(0.04f, bladeLength * 0.5f, 0.04f), GetUnlitMaterial("M_Sabre_Lamina", bladeColor));
            Cylinder("Lamina_Nucleo", saber, new Vector3(0f, 0f, 0.05f + bladeLength * 0.5f),
                new Vector3(0.018f, bladeLength * 0.5f + 0.005f, 0.018f), GetUnlitMaterial("M_Sabre_Nucleo", new Color(3f, 3f, 3f)));

            // Luz da lâmina (ilumina o personagem e o chão).
            var lightGo = new GameObject("Luz_Lamina");
            lightGo.transform.SetParent(saber, false);
            lightGo.transform.localPosition = new Vector3(0f, 0f, 0.45f);
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(Mathf.Min(1f, bladeColor.r), Mathf.Min(1f, bladeColor.g), Mathf.Min(1f, bladeColor.b));
            light.range = 2.2f;
            light.intensity = 1.6f;
            light.shadows = LightShadows.None;

            // Rastro: fino, na ponta da lâmina, curtinho; só aparece no corte (SaberTrail liga/desliga pela
            // velocidade da lâmina em relação ao corpo — andando/correndo não deixa rastro).
            var tip = new GameObject("Ponta_Rastro");
            tip.transform.SetParent(saber, false);
            tip.transform.localPosition = new Vector3(0f, 0f, 0.05f + bladeLength * 0.85f);
            var trail = tip.AddComponent<TrailRenderer>();
            trail.time = 0.07f;
            trail.minVertexDistance = 0.02f;
            trail.widthCurve = new AnimationCurve(new Keyframe(0f, 0.06f), new Keyframe(1f, 0f));
            trail.emitting = false;
            tip.AddComponent<SaberTrail>();
            trail.shadowCastingMode = ShadowCastingMode.Off;
            trail.receiveShadows = false;
            trail.sharedMaterial = GetAdditiveMaterial("M_Sabre_Rastro", bladeColor);
            Color end = bladeColor; end.a = 0f;
            Color start = bladeColor; start.a = 0.7f;
            trail.startColor = start;
            trail.endColor = end;
            trail.alignment = LineAlignment.View;

            supportGrip = new GameObject("MaoEsquerda").transform;
            supportGrip.SetParent(saber, false);
            supportGrip.localPosition = new Vector3(0f, 0f, -0.19f);
            _ = blade;
            return saber;
        }

        private static Transform Cylinder(string name, Transform parent, Vector3 localPosition, Vector3 scale, Material material)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f); // eixo do cilindro (Y) vira a frente (Z)
            go.transform.localScale = scale;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = ShadowCastingMode.Off;
            return go.transform;
        }

        /// <summary>Material aditivo (brilho que soma luz), salvo como arquivo.</summary>
        private static Material GetAdditiveMaterial(string name, Color color)
        {
            string path = $"{MaterialFolder}/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
                if (shader == null) shader = Shader.Find("Sprites/Default");
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }
            if (material.HasProperty("_Surface"))
            {
                material.SetFloat("_Surface", 1f);
                material.SetFloat("_Blend", 2f); // aditivo
                material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                material.SetFloat("_DstBlend", (float)BlendMode.One);
                material.SetFloat("_ZWrite", 0f);
                material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                material.renderQueue = 3000;
            }
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
            material.color = color;
            EditorUtility.SetDirty(material);
            return material;
        }

        /// <summary>A katana vira sabre de luz: nome, sons de energia e efeitos de acerto elétricos (mesmos números de corte).</summary>
        private static void MakeSaberConfig(WeaponConfig knife)
        {
            if (knife == null) return;
            knife.displayName = "Sabre de Luz";
            Fx(knife, null, 1f, "CFXR3 Hit Electric C (Air)", 0.45f, "CFXR Impact Glowing HDR (Blue)", 0.4f);
            Dictionary<string, List<AudioClip>> clips = LoadSoundClips();
            // Força os sons novos (o Cue só troca os clipes; volume/tom ficam os do Inspector).
            if (clips.TryGetValue("sabre_ligar", out var on)) knife.equipSound.clips = on.ToArray();
            if (clips.TryGetValue("sabre_golpe", out var swing)) knife.swingSound.clips = swing.ToArray();
            if (clips.TryGetValue("sabre_acerto", out var hit)) knife.meleeHitSound.clips = hit.ToArray();

            // Golpes com animação do Mixamo (Great Sword). Tempos medidos nos arquivos (pico de velocidade do braço):
            // Golpe 1,5 s com o corte em 0,66 s · Combo 3,5 s com 3 cortes (0,8 / 1,83 / 2,6 s) · Impacto 0,87 s.
            // Parado = golpe único; andando = combo (cada clique faz o próximo corte).
            knife.standMoves = new[]
            {
                new MeleeMove { clip = "Sabre_Golpe", from = 0.2f, to = 1.15f, hit = 0.66f, speed = 1.25f },
            };
            knife.movingMoves = new[]
            {
                new MeleeMove { clip = "Sabre_Combo", from = 0.35f, to = 1.2f, hit = 0.8f, speed = 1.3f },
                new MeleeMove { clip = "Sabre_Combo", from = 1.2f, to = 2.15f, hit = 1.83f, speed = 1.3f },
                new MeleeMove { clip = "Sabre_Combo", from = 2.15f, to = 3.1f, hit = 2.6f, speed = 1.3f },
            };
            knife.comboWindow = 0.5f;
            // Impacto: começa já no tranco (o pico do movimento é em ~0,2 s), sem a parte parada do começo.
            knife.blockImpactMove = new MeleeMove { clip = "Sabre_Impacto", from = 0.13f, to = 0.6f, hit = 0.13f, speed = 1.5f };
            EditorUtility.SetDirty(knife);
        }
    }
}
