using System.Collections.Generic;
using System.IO;
using System.Linq;
using Rogue.Gameplay;
using UnityEditor;
using UnityEngine;

namespace Rogue.EditorTools
{
    /// <summary>
    /// Jogo novo (arena sci-fi): troca o visual do protótipo pelos assets baixados, sem mexer na mecânica.
    /// - Efeitos: Cartoon FX Remaster Free (saída do tiro, acerto, explosão, flash, cura, barreira).
    /// - Armas e gadgets: Sci-Fi Essentials Kit (Quaternius). Os pontos que a animação usa (cano, mão esquerda,
    ///   pente, ferrolho) continuam os mesmos; só o desenho da arma é trocado e encaixado neles.
    /// - Sons: Kenney Sci-Fi Sounds + Impact Sounds (pasta Audio/SFX_SciFi; o que não tem nos packs vem do protótipo).
    /// </summary>
    public static partial class SandboxBuilder
    {
        private const string EssentialsFolder = "Assets/ThirdParty/Quaternius/SciFiEssentials";
        private const string SciFiSoundFolder = "Assets/_Project/Audio/SFX_SciFi";

        // ===================== Efeitos =====================

        private static GameObject Cfx(string exactName)
        {
            foreach (string guid in AssetDatabase.FindAssets(exactName + " t:Prefab"))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (Path.GetFileNameWithoutExtension(path) == exactName)
                    return AssetDatabase.LoadAssetAtPath<GameObject>(path);
            }
            Debug.LogWarning($"[Sci-Fi] Efeito '{exactName}' não encontrado. O Cartoon FX Remaster Free está importado?");
            return null;
        }

        private static void Fx(WeaponConfig cfg, string muzzle, float muzzleScale, string impact, float impactScale,
            string body, float bodyScale)
        {
            if (cfg == null) return;
            cfg.muzzleFxPrefab = muzzle != null ? Cfx(muzzle) : null;
            cfg.muzzleFxScale = muzzleScale;
            cfg.impactFxPrefab = impact != null ? Cfx(impact) : null;
            cfg.impactFxScale = impactScale;
            cfg.bodyImpactFxPrefab = body != null ? Cfx(body) : null;
            cfg.bodyImpactFxScale = bodyScale;
            // Rastro do tiro um pouco mais longo e fino (o brilho ciano vem do material M_Tracer).
            cfg.tracerDuration = Mathf.Max(cfg.tracerDuration, 0.07f);
            EditorUtility.SetDirty(cfg);
        }

        private static void ApplySciFiFx(WeaponConfig ump, WeaponConfig pistol, WeaponConfig knife, WeaponConfig awp,
            WeaponConfig shotgun, WeaponConfig frag, WeaponConfig flash, WeaponConfig smoke, WeaponConfig medkit,
            IceWallConfig ice, Material tracer)
        {
            const string muzzle = "CFXR3 Hit Light B (Air)";
            Fx(ump, muzzle, 0.18f, "CFXR3 Hit Misc A", 0.35f, "CFXR Hit A (Red)", 0.3f);
            Fx(pistol, muzzle, 0.15f, "CFXR3 Hit Misc A", 0.35f, "CFXR Hit A (Red)", 0.3f);
            Fx(awp, muzzle, 0.3f, "CFXR Impact Glowing HDR (Blue)", 0.35f, "CFXR3 Hit Electric C (Air)", 0.5f);
            Fx(shotgun, muzzle, 0.28f, "CFXR Hit D 3D (Yellow)", 0.22f, "CFXR Hit A (Red)", 0.22f);
            Fx(knife, null, 1f, "CFXR4 Sword Hit PLAIN (Cross)", 0.45f, "CFXR4 Sword Hit PLAIN (Cross)", 0.5f);

            // Granadas sci-fi: explosão + descarga de energia por cima; voando, brilham e deixam rastro (cor por item).
            if (frag != null)
            {
                frag.detonationFxPrefab = Cfx("CFXR Explosion 1"); frag.detonationFxScale = 1.1f;
                // Raio maior (6,5 m) e dano em degraus: colado = 120 (80% da vida de 150), cada faixa de ~1,1 m
                // mais longe tira 10% (120, 108, 96, 84, 72, 60 na borda). Parede no meio ainda protege.
                frag.effectRadius = 6.5f;
                frag.maxDamage = 120f;
                frag.damageSteps = 6;
                frag.damageStepLoss = 0.1f;
                frag.detonationFxScale = 1.4f;
                frag.extraDetonationFxPrefab = Cfx("CFXR3 Hit Electric C (Air)"); frag.extraDetonationFxScale = 1.4f;
                frag.thrownGlowColor = new Color(3.2f, 0.3f, 0.2f); // vermelho de perigo
                EditorUtility.SetDirty(frag);
            }
            if (flash != null)
            {
                flash.detonationFxPrefab = Cfx("CFXR Flash"); flash.detonationFxScale = 1f;
                flash.extraDetonationFxPrefab = Cfx("CFXR Impact Glowing HDR (Blue)"); flash.extraDetonationFxScale = 1.2f;
                flash.thrownGlowColor = new Color(1.5f, 2.5f, 3f);
                EditorUtility.SetDirty(flash);
            }
            if (smoke != null)
            {
                smoke.detonationFxPrefab = null; // a nuvem da smoke continua a do jogo (ela bloqueia a visão)
                smoke.extraDetonationFxPrefab = Cfx("CFXR Electrified 3"); smoke.extraDetonationFxScale = 0.8f;
                smoke.thrownGlowColor = new Color(0.4f, 2.5f, 1.2f);
                smoke.smokeDuration = 25f; // dura mais (antes 15 s)
                smoke.smokeHeight = 4.2f;  // mais baixa (antes 5,2 m)
                EditorUtility.SetDirty(smoke);
            }
            if (medkit != null) { medkit.useFxPrefab = Cfx("CFXR4 Bouncing Glows Bubble (Blue Purple)"); medkit.useFxScale = 0.6f;
                medkit.useFxTint = new Color(0.35f, 1f, 0.45f, 1f); /* cura = verde */ EditorUtility.SetDirty(medkit); }
            if (ice != null)
            {
                // Barreira = escudo de energia (shader SciFi/EnergyShield), mesmo tamanho e regras do gelo.
                Material shield = ShieldMaterial("M_Escudo", new Color(0.25f, 0.85f, 1f, 0.4f));
                if (shield != null)
                {
                    ice.wallMaterial = shield;
                    ice.previewMaterial = ShieldMaterial("M_Escudo_Previa", new Color(0.25f, 0.85f, 1f, 0.15f));
                    ice.invalidPreviewMaterial = ShieldMaterial("M_Escudo_Invalido", new Color(1f, 0.25f, 0.2f, 0.2f));
                }
                ice.cooldown = 0f; // sem espera entre uma barreira e outra
                ice.placeFxPrefab = Cfx("CFXR Electrified 3");
                ice.placeFxScale = 1.2f;
                ice.breakFxPrefab = Cfx("CFXR3 Hit Electric C (Air)");
                ice.breakFxScale = 1.8f;
                EditorUtility.SetDirty(ice);
            }
            if (tracer != null)
            {
                // Rastro de energia ciano (passa de 1 para o bloom fazer brilhar).
                tracer.color = new Color(0.5f, 2.2f, 3f, 1f);
                EditorUtility.SetDirty(tracer);
            }
        }

        private static Material ShieldMaterial(string name, Color color)
        {
            Shader shader = Shader.Find("SciFi/EnergyShield");
            if (shader == null)
            {
                Debug.LogWarning("[Sci-Fi] Shader SciFi/EnergyShield não encontrado: a barreira fica a antiga.");
                return null;
            }
            string path = $"{MaterialFolder}/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null) { material = new Material(shader); AssetDatabase.CreateAsset(material, path); }
            material.shader = shader;
            material.SetColor("_BaseColor", color);
            EditorUtility.SetDirty(material);
            return material;
        }

        // ===================== Armas e gadgets =====================

        private static Material EssentialsMaterial(string batch)
        {
            string path = $"{MaterialFolder}/M_Essentials_{batch}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            Shader toon = Shader.Find("SciFi/Toon");
            if (toon == null) return null;
            if (material == null)
            {
                material = new Material(toon);
                AssetDatabase.CreateAsset(material, path);
            }
            material.shader = toon;
            material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>($"{EssentialsFolder}/Textures/T_{batch}_BaseColor.png"));
            material.SetColor("_BaseColor", Color.white);
            material.SetColor("_ShadeColor", new Color(0.62f, 0.64f, 0.78f));
            material.SetFloat("_OutlineWidth", 0.0016f);
            EditorUtility.SetDirty(material);
            return material;
        }

        /// <summary>Pontos da malha no espaço do objeto raiz.</summary>
        private static List<Vector3> MeshPoints(GameObject root)
        {
            var points = new List<Vector3>();
            Matrix4x4 toRoot = root.transform.worldToLocalMatrix;
            foreach (MeshFilter filter in root.GetComponentsInChildren<MeshFilter>())
            {
                if (filter.sharedMesh == null) continue;
                Matrix4x4 toWorld = filter.transform.localToWorldMatrix;
                foreach (Vector3 v in filter.sharedMesh.vertices) points.Add(toRoot.MultiplyPoint3x4(toWorld.MultiplyPoint3x4(v)));
            }
            return points;
        }

        /// <summary>
        /// Troca o desenho de uma arma do protótipo (feita de blocos) por um modelo do Sci-Fi Essentials.
        /// No protótipo a arma tem o cabo na origem e o cano para +Z; o modelo novo é girado e escalado para isso,
        /// e o ponto do cano vai para a ponta do modelo novo. Os blocos ficam (a animação usa), só que invisíveis.
        /// </summary>
        private static void ReskinGun(Transform gun, Transform muzzle, string asset, float length)
        {
            Material material = EssentialsMaterial(asset == "Gun_Revolver" || asset == "Gun_Sniper" ? "Guns_Batch2" : "Guns_Batch1");
            ReskinGun(gun, muzzle, $"{EssentialsFolder}/{asset}.fbx", length, material);
        }

        /// <summary>Blaster da Kenney (a UMP: o Sci-Fi Essentials grátis não tem submetralhadora).</summary>
        private static void ReskinGunKenney(Transform gun, Transform muzzle, string asset, float length)
        {
            string path = $"{MaterialFolder}/M_Kenney_Blaster.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            Shader toon = Shader.Find("SciFi/Toon");
            if (material == null && toon != null) { material = new Material(toon); AssetDatabase.CreateAsset(material, path); }
            if (material != null)
            {
                material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/ThirdParty/Kenney/BlasterKit/Textures/colormap.png"));
                material.SetColor("_BaseColor", Color.white);
                material.SetFloat("_OutlineWidth", 0.0016f);
                EditorUtility.SetDirty(material);
            }
            ReskinGun(gun, muzzle, $"Assets/ThirdParty/Kenney/BlasterKit/{asset}.fbx", length, material);
        }

        private static void ReskinGun(Transform gun, Transform muzzle, string assetPath, float length, Material material)
        {
            if (gun == null) return;
            string asset = Path.GetFileNameWithoutExtension(assetPath);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
            if (prefab == null)
            {
                Debug.LogWarning($"[Sci-Fi] Modelo não encontrado: {assetPath}.");
                return;
            }

            var holder = new GameObject("Visual_" + asset).transform;
            holder.SetParent(gun, false);
            var model = (GameObject)PrefabUtility.InstantiatePrefab(prefab, holder);
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.identity;
            model.transform.localScale = Vector3.one;
            foreach (Collider c in model.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);

            List<Vector3> points = MeshPoints(model);
            if (points.Count == 0) return;
            for (int i = 0; i < points.Count; i++) points[i] = model.transform.localRotation * points[i];
            Vector3 min = points.Aggregate(Vector3.Min), max = points.Aggregate(Vector3.Max);
            Vector3 size = max - min;

            // Cano = eixo mais comprido; a frente é o lado oposto ao cabo (a parte mais baixa fica atrás).
            Vector3 axis = size.x >= size.z ? Vector3.right : Vector3.forward;
            float lowY = min.y + size.y * 0.35f;
            Vector3[] low = points.Where(p => p.y <= lowY).ToArray();
            Vector3 lowCenter = low.Length > 0 ? low.Aggregate(Vector3.zero, (a, p) => a + p) / low.Length : (min + max) * 0.5f;
            float middle = Vector3.Dot((min + max) * 0.5f, axis);
            Vector3 barrel = Vector3.Dot(lowCenter, axis) <= middle ? axis : -axis;

            float longest = Vector3.Dot(size, new Vector3(Mathf.Abs(axis.x), Mathf.Abs(axis.y), Mathf.Abs(axis.z)));
            float scale = longest > 0.0001f ? length / longest : 1f;
            Quaternion turn = Quaternion.FromToRotation(barrel, Vector3.forward);

            // Cabo: pontos baixos na metade de trás.
            float back = points.Min(p => Vector3.Dot(p, barrel));
            Vector3[] handle = low.Where(p => Vector3.Dot(p, barrel) <= back + longest * 0.6f).ToArray();
            Vector3 grip = handle.Length > 0 ? handle.Aggregate(Vector3.zero, (a, p) => a + p) / handle.Length : lowCenter;
            grip.y = Mathf.Lerp(grip.y, max.y, 0.3f);
            float far = points.Max(p => Vector3.Dot(p, barrel));
            Vector3[] tipPoints = points.Where(p => Vector3.Dot(p, barrel) >= far - longest * 0.05f).ToArray();
            Vector3 tip = tipPoints.Aggregate(Vector3.zero, (a, p) => a + p) / tipPoints.Length;

            holder.localRotation = turn;
            holder.localScale = Vector3.one * scale;
            holder.localPosition = -(turn * grip) * scale;
            if (muzzle != null) muzzle.localPosition = holder.localPosition + turn * tip * scale + Vector3.forward * 0.01f;

            HideBlocksAndPaint(gun, holder, material);
        }

        /// <summary>Troca um gadget (granada, kit médico) por um modelo do kit, centrado e do tamanho pedido.</summary>
        private static void ReskinProp(Transform item, string asset, float size, string batch, Color tint)
        {
            if (item == null) return;
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{EssentialsFolder}/{asset}.fbx");
            if (prefab == null) return;
            var holder = new GameObject("Visual_" + asset).transform;
            holder.SetParent(item, false);
            var model = (GameObject)PrefabUtility.InstantiatePrefab(prefab, holder);
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.identity;
            foreach (Collider c in model.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
            List<Vector3> points = MeshPoints(model);
            if (points.Count == 0) return;
            Vector3 min = points.Aggregate(Vector3.Min), max = points.Aggregate(Vector3.Max);
            float longest = Mathf.Max((max - min).x, (max - min).y, (max - min).z);
            float scale = longest > 0.0001f ? size / longest : 1f;
            holder.localScale = Vector3.one * scale;
            holder.localPosition = -(min + max) * 0.5f * scale;

            Material material = EssentialsMaterial(batch);
            if (material != null && tint != Color.white)
            {
                string path = $"{MaterialFolder}/M_Essentials_{batch}_{asset}_{ColorUtility.ToHtmlStringRGB(tint)}.mat";
                var tinted = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (tinted == null) { tinted = new Material(material); AssetDatabase.CreateAsset(tinted, path); }
                tinted.CopyPropertiesFromMaterial(material);
                tinted.SetColor("_BaseColor", tint);
                EditorUtility.SetDirty(tinted);
                material = tinted;
            }
            HideBlocksAndPaint(item, holder, material);
        }

        private static void HideBlocksAndPaint(Transform root, Transform holder, Material material)
        {
            foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
            {
                if (r.transform.IsChildOf(holder))
                {
                    if (material != null)
                    {
                        var mats = new Material[r.sharedMaterials.Length];
                        for (int i = 0; i < mats.Length; i++) mats[i] = material;
                        r.sharedMaterials = mats;
                    }
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                }
                else
                {
                    r.enabled = false; // bloco do protótipo: continua lá para a animação, mas não aparece
                }
            }
        }

        private static void ReskinSciFiWeapons(Transform ump, Transform umpMuzzle, Transform pistol, Transform pistolMuzzle,
            Transform awp, Transform awpMuzzle, Transform shotgun, Transform shotgunMuzzle,
            Transform medkit, Transform frag, Transform flash, Transform smoke)
        {
            ReskinGunKenney(ump, umpMuzzle, "blaster-h", 0.55f);
            ReskinGun(pistol, pistolMuzzle, "Gun_Pistol", 0.24f);
            ReskinGun(awp, awpMuzzle, "Gun_Sniper", 1.15f);
            ReskinGun(shotgun, shotgunMuzzle, "Gun_Rifle", 0.9f);
            ReskinProp(medkit, "Prop_HealthPack", 0.26f, "Props_Batch2", new Color(0.6f, 1f, 0.65f));
            AddMedkitGlow(medkit);
            ReskinProp(frag, "Prop_Grenade", 0.11f, "Props_Batch2", Color.white);
            ReskinProp(flash, "Prop_Grenade", 0.11f, "Props_Batch2", new Color(0.75f, 0.85f, 1f));
            ReskinProp(smoke, "Prop_Grenade", 0.11f, "Props_Batch2", new Color(0.6f, 1f, 0.7f));
        }
    
        /// <summary>Kit médico brilhando verde: luz verde em volta (ilumina a mão e o corpo).</summary>
        private static void AddMedkitGlow(Transform medkit)
        {
            if (medkit == null) return;
            var lightGo = new GameObject("Brilho_Verde");
            lightGo.transform.SetParent(medkit, false);
            lightGo.transform.localPosition = new Vector3(-0.1f, 0.02f, 0.08f);
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(0.3f, 1f, 0.4f);
            light.range = 1.4f;
            light.intensity = 2.2f;
            light.shadows = LightShadows.None;

        }
    }
}
