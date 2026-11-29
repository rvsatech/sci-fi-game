using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace SciFi.EditorTools
{
    /// <summary>
    /// Menu Sci-Fi → 1. Configura os pacotes baixados (pasta Assets/ThirdParty):
    /// personagens e animações como Humanoid, colisão no cenário, materiais de anime (shader SciFi/Toon)
    /// no lugar dos originais, e o Animator do jogador. Pode rodar de novo quando chegar pacote novo.
    /// </summary>
    public static class AssetSetup
    {
        public const string ThirdParty = "Assets/ThirdParty";
        public const string MegaKit = ThirdParty + "/Quaternius/SciFiMegaKit";
        public const string Characters = ThirdParty + "/Quaternius/UniversalBaseCharacters";
        public const string Animations = ThirdParty + "/Quaternius/UniversalAnimationLibrary/UAL1_Standard.fbx";
        public const string KayKit = ThirdParty + "/KayKit/SpaceBaseBits";
        public const string Blasters = ThirdParty + "/Kenney/BlasterKit";

        public const string Generated = "Assets/_Project/Generated";
        public const string MaterialsFolder = Generated + "/Materials";
        public const string ControllerPath = Generated + "/Animation/Jogador.controller";
        public const string UpperBodyMaskPath = Generated + "/Animation/ParteDeCima.mask";

        private enum Kind { Environment, Character, Weapon }

        [MenuItem("Sci-Fi/1. Configurar assets importados", priority = 1)]
        public static void Run()
        {
            Shader toon = Shader.Find("SciFi/Toon");
            if (toon == null)
            {
                Debug.LogError("[SciFi] Shader SciFi/Toon não encontrado. Espere o Unity compilar e tente de novo.");
                return;
            }

            EnsureFolder(MaterialsFolder);
            EnsureFolder(Generated + "/Animation");

            var materialCache = new Dictionary<string, Material>();
            var models = new List<(string path, Kind kind, List<string> materials)>();
            foreach (string path in FindModels(ThirdParty))
            {
                Kind kind = path.StartsWith(Characters) ? Kind.Character
                    : path.StartsWith(Blasters) ? Kind.Weapon
                    : Kind.Environment;
                models.Add((path, kind, SourceMaterialNames(path).ToList()));
            }

            // 1) Materiais de anime (fora do modo "edição em lote", para já existirem como arquivo).
            var remaps = new Dictionary<string, List<(string name, Material material)>>();
            foreach (var model in models)
            {
                var list = new List<(string, Material)>();
                if (model.path != Animations)
                    foreach (string materialName in model.materials)
                    {
                        Material toonMaterial = GetToonMaterial(toon, model.kind, model.path, materialName, materialCache);
                        if (toonMaterial != null) list.Add((materialName, toonMaterial));
                    }
                remaps[model.path] = list;
            }
            AssetDatabase.SaveAssets();

            // 2) Configuração de importação de cada modelo + troca dos materiais.
            int configured = 0;
            try
            {
                AssetDatabase.StartAssetEditing();
                foreach (var model in models)
                {
                    var importer = AssetImporter.GetAtPath(model.path) as ModelImporter;
                    if (importer == null) continue;

                    importer.importCameras = false;
                    importer.importLights = false;

                    if (model.path == Animations)
                    {
                        ConfigureAnimationLibrary(importer);
                    }
                    else if (model.kind == Kind.Character && !model.path.Contains("/Hairstyles/"))
                    {
                        importer.animationType = ModelImporterAnimationType.Human;
                        importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                        importer.importAnimation = false;
                    }
                    else if (model.path.Contains("/Hairstyles/"))
                    {
                        // Cabelos têm o mesmo esqueleto do corpo: importa os ossos para religar no personagem.
                        importer.animationType = ModelImporterAnimationType.Generic;
                        importer.avatarSetup = ModelImporterAvatarSetup.NoAvatar;
                        importer.importAnimation = false;
                    }
                    else
                    {
                        importer.animationType = ModelImporterAnimationType.None;
                        importer.importAnimation = false;
                        importer.addCollider = model.kind == Kind.Environment; // paredes e chão com colisão
                    }

                    foreach (var remap in remaps[model.path])
                        importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), remap.name), remap.material);

                    importer.SaveAndReimport();
                    configured++;
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }

            AssetDatabase.SaveAssets();
            BuildAnimator();
            Debug.Log($"[SciFi] {configured} modelos configurados, {materialCache.Count} materiais de anime criados.");
        }

        // ===================== Modelos =====================

        private static IEnumerable<string> FindModels(string root)
        {
            return AssetDatabase.FindAssets("t:Model", new[] { root })
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => p.EndsWith(".fbx", System.StringComparison.OrdinalIgnoreCase))
                // Personagens com esqueleto (Mixamo, robôs) são configurados pelo menu 3, não aqui.
                .Where(p => !p.Contains("/Mixamo/") && !p.Contains("/AnimatedMechPack/"))
                .Distinct();
        }

        /// <summary>Nomes dos materiais que vêm dentro do FBX (os que serão trocados).</summary>
        private static IEnumerable<string> SourceMaterialNames(string path)
        {
            var importer = AssetImporter.GetAtPath(path) as ModelImporter;
            var names = new HashSet<string>();
            foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(path))
                if (asset is Material material) names.Add(material.name);
            if (importer != null)
                foreach (var pair in importer.GetExternalObjectMap())
                    if (pair.Key.type == typeof(Material)) names.Add(pair.Key.name);
            // Materiais vazios do FBX que o Unity cria com nome padrão não interessam.
            names.Remove("No Name");
            return names;
        }

        private static void ConfigureAnimationLibrary(ModelImporter importer)
        {
            importer.animationType = ModelImporterAnimationType.Human;
            // Mesmo esqueleto do personagem (Quaternius fez um para o outro): usa o "mapa de ossos" dele,
            // assim a animação não chega torta por diferença entre os dois mapas.
            Avatar characterAvatar = AssetDatabase.LoadAllAssetsAtPath(Characters + "/Superhero_Male_FullBody.fbx")
                .OfType<Avatar>().FirstOrDefault(a => a.isHuman);
            if (characterAvatar != null)
            {
                importer.avatarSetup = ModelImporterAvatarSetup.CopyFromOther;
                importer.sourceAvatar = characterAvatar;
            }
            else
            {
                importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            }
            importer.importAnimation = true;

            ModelImporterClipAnimation[] clips = importer.defaultClipAnimations;
            foreach (ModelImporterClipAnimation clip in clips)
            {
                string shortName = ShortClipName(clip.name);
                clip.name = shortName;
                bool loop = shortName.EndsWith("_Loop") || shortName == "Sword_Idle";
                clip.loopTime = loop;
                clip.loopPose = loop;
                // Animação no lugar: quem move o personagem é o código.
                clip.lockRootRotation = true;
                clip.lockRootHeightY = true;
                clip.lockRootPositionXZ = true;
                clip.keepOriginalOrientation = false; // gira pelo corpo: personagem olha para a frente do objeto
                clip.keepOriginalPositionY = true;
                clip.keepOriginalPositionXZ = true;
            }
            importer.clipAnimations = clips;
        }

        public static string ShortClipName(string name)
        {
            int bar = name.LastIndexOf('|');
            return bar >= 0 ? name.Substring(bar + 1) : name;
        }

        // ===================== Materiais de anime =====================

        private static Material GetToonMaterial(Shader toon, Kind kind, string modelPath, string sourceName,
            Dictionary<string, Material> cache)
        {
            string kit = modelPath.StartsWith(MegaKit) ? "MegaKit"
                : modelPath.StartsWith(KayKit) ? "KayKit"
                : modelPath.StartsWith(Blasters) ? "Blaster"
                : modelPath.StartsWith(Characters) ? "Personagem"
                : "Outro";
            string key = kit + "_" + sourceName;
            if (cache.TryGetValue(key, out Material cached)) return cached;

            string assetPath = $"{MaterialsFolder}/{Sanitize(key)}.mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            if (material == null)
            {
                material = new Material(toon);
                AssetDatabase.CreateAsset(material, assetPath);
            }
            material.shader = toon;

            Texture2D baseMap = null;
            Texture2D emission = null;
            Color color = Color.white;
            Color emissionColor = Color.black;
            float outline = kind == Kind.Character ? 0.0022f : kind == Kind.Weapon ? 0.0018f : 0.0012f;
            float cutoff = 0f;
            Color shade = kind == Kind.Character ? new Color(0.86f, 0.66f, 0.7f) : new Color(0.6f, 0.63f, 0.8f);

            switch (kit)
            {
                case "KayKit":
                    baseMap = FindTexture(KayKit, "spacebits_texture");
                    break;
                case "Blaster":
                    baseMap = FindTexture(Blasters, "colormap");
                    break;
                case "Personagem":
                    baseMap = CharacterTexture(sourceName);
                    break;
                case "MegaKit":
                    MegaKitTextures(sourceName, ref baseMap, ref emission, ref color, ref emissionColor, ref outline, ref cutoff);
                    break;
            }

            if (baseMap == null)
            {
                // Sem regra: usa a textura/cor que o Unity já tinha achado no FBX.
                Material original = AssetDatabase.LoadAllAssetsAtPath(modelPath).OfType<Material>()
                    .FirstOrDefault(m => m.name == sourceName);
                if (original != null)
                {
                    if (original.HasProperty("_BaseMap")) baseMap = original.GetTexture("_BaseMap") as Texture2D;
                    if (baseMap == null && original.HasProperty("_MainTex")) baseMap = original.GetTexture("_MainTex") as Texture2D;
                    if (original.HasProperty("_BaseColor")) color = original.GetColor("_BaseColor");
                    else if (original.HasProperty("_Color")) color = original.GetColor("_Color");
                }
            }

            material.SetTexture("_BaseMap", baseMap);
            material.SetColor("_BaseColor", color);
            material.SetColor("_ShadeColor", shade);
            material.SetTexture("_EmissionMap", emission);
            material.SetColor("_EmissionColor", emissionColor);
            material.SetFloat("_OutlineWidth", outline);
            material.SetFloat("_Cutoff", cutoff);
            material.renderQueue = cutoff > 0f ? 2450 : -1;
            EditorUtility.SetDirty(material);

            cache[key] = material;
            return material;
        }

        private static Texture2D CharacterTexture(string sourceName)
        {
            string folder = Characters + "/Textures";
            switch (sourceName)
            {
                case "MI_Superhero_Male": return FindTexture(folder, "T_Superhero_Male_Ligh");
                case "MI_Superhero_Female": return FindTexture(folder, "T_Superhero_Female_Light_BaseColor");
                case "MI_Eyes": return FindTexture(folder, "T_Eye_Brown");
                case "MI_Hair_1": return FindTexture(folder, "T_Hair_1_BaseColor");
                case "MI_Hair_2": return FindTexture(folder, "T_Hair_2_BaseColor");
                default:
                    string guess = sourceName.Replace("MI_", "T_");
                    return FindTexture(folder, guess + "_BaseColor") ?? FindTexture(folder, guess);
            }
        }

        private static void MegaKitTextures(string sourceName, ref Texture2D baseMap, ref Texture2D emission,
            ref Color color, ref Color emissionColor, ref float outline, ref float cutoff)
        {
            string folder = MegaKit + "/Textures";
            string core = sourceName.Replace("MI_", "").Replace("M_", "");

            if (core.Contains("Glass"))
            {
                color = new Color(0.32f, 0.72f, 0.92f);
                emissionColor = new Color(0.08f, 0.25f, 0.35f);
                outline = 0f;
                return;
            }
            if (core.Contains("Decal"))
            {
                baseMap = FindTexture(folder, "T_Decals");
                cutoff = 0.5f;
                outline = 0f;
                return;
            }
            if (core == "PaddedWall")
            {
                baseMap = FindTexture(folder, "T_PaddedWall_BaseColor");
                emission = FindTexture(folder, "T_PaddingWall_Emissive");
            }
            else
            {
                baseMap = FindTexture(folder, "T_" + core + "_BaseColor") ?? FindTexture(folder, "T_" + core);
                emission = FindTexture(folder, "T_" + core + "_Emissive");
            }
            if (emission != null) emissionColor = new Color(0.6f, 1.6f, 2.2f); // faixas de luz ciano (brilham com o bloom)
        }

        private static Texture2D FindTexture(string folder, string exactName)
        {
            foreach (string guid in AssetDatabase.FindAssets(exactName + " t:Texture2D", new[] { folder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (Path.GetFileNameWithoutExtension(path) == exactName)
                    return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            }
            return null;
        }

        // ===================== Animator do jogador =====================

        public static AnimationClip FindClip(string shortName)
        {
            return AssetDatabase.LoadAllAssetsAtPath(Animations).OfType<AnimationClip>()
                .Where(c => !c.name.StartsWith("__preview__"))
                .FirstOrDefault(c => ShortClipName(c.name) == shortName);
        }

        public static void BuildAnimator()
        {
            AnimationClip idle = FindClip("Idle_Loop");
            AnimationClip walk = FindClip("Walk_Loop");
            AnimationClip jog = FindClip("Jog_Fwd_Loop");
            AnimationClip sprint = FindClip("Sprint_Loop");
            AnimationClip air = FindClip("Jump_Loop");
            AnimationClip holdGun = FindClip("Pistol_Idle_Loop");
            AnimationClip aimGun = FindClip("Pistol_Aim_Neutral");
            AnimationClip shoot = FindClip("Pistol_Shoot");
            AnimationClip crouchIdle = FindClip("Crouch_Idle_Loop");
            AnimationClip crouchWalk = FindClip("Crouch_Fwd_Loop");
            AnimationClip roll = FindClip("Roll");
            AnimationClip slide = FindClip("Sitting_Idle_Loop"); // não tem slide na biblioteca: sentado com pernas à frente é o mais parecido
            if (idle == null || jog == null)
            {
                Debug.LogError("[SciFi] Animações da Universal Animation Library não encontradas.");
                return;
            }

            AssetDatabase.DeleteAsset(ControllerPath);
            AnimatorController controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            controller.AddParameter("Speed", AnimatorControllerParameterType.Float);
            controller.AddParameter("Grounded", AnimatorControllerParameterType.Bool);
            controller.AddParameter("Aiming", AnimatorControllerParameterType.Bool);
            controller.AddParameter("Shoot", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("Crouch", AnimatorControllerParameterType.Bool);
            controller.AddParameter("Slide", AnimatorControllerParameterType.Bool);
            controller.AddParameter("Roll", AnimatorControllerParameterType.Trigger);

            // Camada base: andar/correr por velocidade + no ar.
            AnimatorStateMachine baseMachine = controller.layers[0].stateMachine;
            AnimatorState locomotion = controller.CreateBlendTreeInController("Andar", out BlendTree tree, 0);
            tree.blendParameter = "Speed";
            tree.useAutomaticThresholds = false;
            tree.AddChild(idle, 0f);
            if (walk != null) tree.AddChild(walk, 1.8f);
            tree.AddChild(jog, 5.87f);
            if (sprint != null) tree.AddChild(sprint, 8f);
            baseMachine.defaultState = locomotion;

            AnimatorState airState = baseMachine.AddState("NoAr");
            airState.motion = air != null ? air : idle;

            AnimatorStateTransition toAir = locomotion.AddTransition(airState);
            toAir.hasExitTime = false;
            toAir.duration = 0.12f;
            toAir.AddCondition(AnimatorConditionMode.IfNot, 0f, "Grounded");

            AnimatorStateTransition toGround = airState.AddTransition(locomotion);
            toGround.hasExitTime = false;
            toGround.duration = 0.1f;
            toGround.AddCondition(AnimatorConditionMode.If, 0f, "Grounded");

            // Agachado: parado/andando agachado pela velocidade.
            AnimatorState crouchState = controller.CreateBlendTreeInController("Agachado", out BlendTree crouchTree, 0);
            crouchTree.blendParameter = "Speed";
            crouchTree.useAutomaticThresholds = false;
            crouchTree.AddChild(crouchIdle != null ? crouchIdle : idle, 0f);
            crouchTree.AddChild(crouchWalk != null ? crouchWalk : walk != null ? walk : jog, 3f);
            AnimatorStateTransition toCrouch = locomotion.AddTransition(crouchState);
            toCrouch.hasExitTime = false;
            toCrouch.duration = 0.15f;
            toCrouch.AddCondition(AnimatorConditionMode.If, 0f, "Crouch");
            AnimatorStateTransition fromCrouch = crouchState.AddTransition(locomotion);
            fromCrouch.hasExitTime = false;
            fromCrouch.duration = 0.15f;
            fromCrouch.AddCondition(AnimatorConditionMode.IfNot, 0f, "Crouch");
            AnimatorStateTransition crouchToAir = crouchState.AddTransition(airState);
            crouchToAir.hasExitTime = false;
            crouchToAir.duration = 0.12f;
            crouchToAir.AddCondition(AnimatorConditionMode.IfNot, 0f, "Grounded");

            // Slide.
            AnimatorState slideState = baseMachine.AddState("Slide");
            slideState.motion = slide != null ? slide : (crouchIdle != null ? crouchIdle : idle);
            AnimatorStateTransition anyToSlide = baseMachine.AddAnyStateTransition(slideState);
            anyToSlide.hasExitTime = false;
            anyToSlide.duration = 0.08f;
            anyToSlide.canTransitionToSelf = false;
            anyToSlide.AddCondition(AnimatorConditionMode.If, 0f, "Slide");
            AnimatorStateTransition slideToMove = slideState.AddTransition(locomotion);
            slideToMove.hasExitTime = false;
            slideToMove.duration = 0.15f;
            slideToMove.AddCondition(AnimatorConditionMode.IfNot, 0f, "Slide");

            // Cambalhota (dura 0,6 s no código; a animação acelera para caber).
            AnimatorState rollState = baseMachine.AddState("Cambalhota");
            rollState.motion = roll != null ? roll : idle;
            if (roll != null) rollState.speed = Mathf.Max(0.5f, roll.length / 0.6f);
            AnimatorStateTransition anyToRoll = baseMachine.AddAnyStateTransition(rollState);
            anyToRoll.hasExitTime = false;
            anyToRoll.duration = 0.05f;
            anyToRoll.canTransitionToSelf = true;
            anyToRoll.AddCondition(AnimatorConditionMode.If, 0f, "Roll");
            AnimatorStateTransition rollToMove = rollState.AddTransition(locomotion);
            rollToMove.hasExitTime = true;
            rollToMove.exitTime = 0.92f;
            rollToMove.duration = 0.08f;

            // Camada de cima: segura a arma, mira e atira (pernas continuam na camada base).
            controller.AddLayer("Arma");
            AnimatorControllerLayer[] layers = controller.layers;
            layers[1].avatarMask = BuildUpperBodyMask();
            layers[1].defaultWeight = 1f;
            layers[1].iKPass = true; // permite puxar as mãos até a arma (HandIK)
            controller.layers = layers;

            AnimatorStateMachine armMachine = controller.layers[1].stateMachine;
            AnimatorState hold = armMachine.AddState("Segurando");
            hold.motion = holdGun != null ? holdGun : idle;
            armMachine.defaultState = hold;

            AnimatorState aim = armMachine.AddState("Mirando");
            aim.motion = aimGun != null ? aimGun : hold.motion;

            AnimatorState fire = armMachine.AddState("Atirando");
            fire.motion = shoot != null ? shoot : aim.motion;
            fire.speed = 2f;

            AnimatorStateTransition holdToAim = hold.AddTransition(aim);
            holdToAim.hasExitTime = false;
            holdToAim.duration = 0.1f;
            holdToAim.AddCondition(AnimatorConditionMode.If, 0f, "Aiming");

            AnimatorStateTransition aimToHold = aim.AddTransition(hold);
            aimToHold.hasExitTime = false;
            aimToHold.duration = 0.15f;
            aimToHold.AddCondition(AnimatorConditionMode.IfNot, 0f, "Aiming");

            AnimatorStateTransition anyToFire = armMachine.AddAnyStateTransition(fire);
            anyToFire.hasExitTime = false;
            anyToFire.duration = 0.03f;
            anyToFire.canTransitionToSelf = true;
            anyToFire.AddCondition(AnimatorConditionMode.If, 0f, "Shoot");

            AnimatorStateTransition fireToAim = fire.AddTransition(aim);
            fireToAim.hasExitTime = true;
            fireToAim.exitTime = 0.7f;
            fireToAim.duration = 0.08f;

            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();
        }

        private static AvatarMask BuildUpperBodyMask()
        {
            AssetDatabase.DeleteAsset(UpperBodyMaskPath);
            var mask = new AvatarMask();
            for (int i = 0; i < (int)AvatarMaskBodyPart.LastBodyPart; i++)
                mask.SetHumanoidBodyPartActive((AvatarMaskBodyPart)i, false);
            // Tronco/quadril (Body) fica de fora: a pose de pistola gira o quadril de lado e o boneco andava torto.
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.Head, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftArm, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightArm, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftFingers, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightFingers, true);
            AssetDatabase.CreateAsset(mask, UpperBodyMaskPath);
            return mask;
        }

        // ===================== Utilidades =====================

        public static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        private static string Sanitize(string name)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            return name.Replace(' ', '_');
        }
    }
}
