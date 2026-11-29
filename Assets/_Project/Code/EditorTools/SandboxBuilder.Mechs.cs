using System.Collections.Generic;
using System.Linq;
using Rogue.Gameplay;
using UnityEditor;
using UnityEngine;

namespace Rogue.EditorTools
{
    /// <summary>
    /// Robôs do time das IAs (Animated Mech Pack, Quaternius, CC0) como bots de treino da arena sci-fi.
    /// Cada robô usa as animações dele (Idle, HitRecieve, Death) no sistema Legacy, igual aos bots antigos,
    /// e as zonas de acerto (cabeça, peito, barriga, braços, pernas) saem dos ossos do próprio robô.
    /// </summary>
    public static partial class SandboxBuilder
    {
        private const string MechFolder = "Assets/ThirdParty/Quaternius/AnimatedMechPack";

        /// <summary>Altura de cada robô em metros (humano = 1,8 m).</summary>
        private static readonly Dictionary<string, float> MechHeights = new Dictionary<string, float>
        {
            { "George", 2.1f }, { "Mike", 2.0f }, { "Stan", 2.3f }, { "Leela", 1.9f },
        };

        /// <summary>Importa os robôs (Legacy + material de anime). Roda ANTES de criar a cena nova.</summary>
        private static void PrepareMechs()
        {
            foreach (string mech in MechHeights.Keys) ConfigureMechImport($"{MechFolder}/{mech}.fbx");
            AssetDatabase.SaveAssets();
        }

        private static void ConfigureMechImport(string path)
        {
            var importer = AssetImporter.GetAtPath(path) as ModelImporter;
            if (importer == null) return;
            bool changed = importer.animationType != ModelImporterAnimationType.Legacy;
            importer.animationType = ModelImporterAnimationType.Legacy;
            importer.importAnimation = true;
            importer.importCameras = false;
            importer.importLights = false;

            ModelImporterClipAnimation[] clips = importer.defaultClipAnimations;
            foreach (ModelImporterClipAnimation clip in clips)
            {
                string shortName = clip.name.Contains("|") ? clip.name.Substring(clip.name.LastIndexOf('|') + 1) : clip.name;
                bool loop = shortName == "Idle" || shortName.StartsWith("Walk") || shortName.StartsWith("Run") || shortName == "Dance";
                clip.wrapMode = loop ? WrapMode.Loop : WrapMode.Once;
                clip.loopTime = loop;
            }
            importer.clipAnimations = clips;

            // Material de anime (shader SciFi/Toon) com a textura do robô.
            string name = System.IO.Path.GetFileNameWithoutExtension(path);
            Material toon = GetMechMaterial(name);
            if (toon != null)
                importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), name + "_Texture"), toon);

            importer.SaveAndReimport();
            if (changed) Debug.Log($"[Rogue] Robô {name} importado com animações Legacy.");
        }

        private static Material GetMechMaterial(string mechName)
        {
            string path = $"{MaterialFolder}/M_Robo_{mechName}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            Shader toon = Shader.Find("SciFi/Toon");
            if (toon == null) return null;
            if (material == null)
            {
                material = new Material(toon);
                AssetDatabase.CreateAsset(material, path);
            }
            material.shader = toon;
            material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>($"{MechFolder}/Textures/{mechName}_Texture.png"));
            material.SetColor("_BaseColor", Color.white);
            material.SetColor("_ShadeColor", new Color(0.6f, 0.62f, 0.8f));
            material.SetFloat("_OutlineWidth", 0.0018f);
            EditorUtility.SetDirty(material);
            return material;
        }

        /// <summary>Personagens jogáveis (tecla P): o componente copia a pose do boneco humano para eles.</summary>
        private static void AddPlayableRobots(GameObject visual, CharacterModelAnimator animator, Transform weaponRoot)
        {
            var robots = visual.AddComponent<RobotBodies>();
            var so = new SerializedObject(robots);
            so.FindProperty("modelAnimator").objectReferenceValue = animator;
            so.FindProperty("weaponRoot").objectReferenceValue = weaponRoot;
            // Personagens jogáveis com esqueleto humano (Mixamo): robôs Y/X Bot pintados nas cores das IAs e 2 aliens.
            (string name, string file, float height, Color tint, Color glow)[] list =
            {
                ("Robô Y", "Y_Bot", 1.8f, new Color(0.22f, 0.24f, 0.29f), new Color(1f, 0.45f, 0.1f)),
                ("Robô X", "X_Bot", 1.75f, new Color(0.85f, 0.87f, 0.9f), new Color(1f, 0.18f, 0.25f)),
                ("Alien 1", "Alien_Ch44", 1.85f, Color.white, Color.black),
                ("Alien 2", "Alien_Ch50", 1.9f, Color.white, Color.black),
            };
            SerializedProperty array = so.FindProperty("robots");
            array.arraySize = list.Length;
            for (int i = 0; i < list.Length; i++)
            {
                SerializedProperty item = array.GetArrayElementAtIndex(i);
                item.FindPropertyRelative("name").stringValue = list[i].name;
                item.FindPropertyRelative("prefab").objectReferenceValue =
                    AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/ThirdParty/Mixamo/{list[i].file}.fbx");
                item.FindPropertyRelative("height").floatValue = list[i].height;
                item.FindPropertyRelative("bodyTint").colorValue = list[i].tint;
                item.FindPropertyRelative("glowColor").colorValue = list[i].glow;
                if (item.FindPropertyRelative("prefab").objectReferenceValue == null)
                    Debug.LogWarning($"[Sci-Fi] Personagem {list[i].file}.fbx não encontrado em Assets/ThirdParty/Mixamo.");
            }

            // Material de anime de base (cada personagem ganha uma cópia com a textura dele).
            string templatePath = $"{MaterialFolder}/M_Toon_Base.mat";
            var template = AssetDatabase.LoadAssetAtPath<Material>(templatePath);
            Shader toon = Shader.Find("SciFi/Toon");
            if (template == null && toon != null) { template = new Material(toon); AssetDatabase.CreateAsset(template, templatePath); }
            if (template != null)
            {
                template.SetFloat("_OutlineWidth", 0.0022f);
                template.SetColor("_ShadeColor", new Color(0.62f, 0.64f, 0.8f));
                EditorUtility.SetDirty(template);
            }
            so.FindProperty("toonTemplate").objectReferenceValue = template;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>Nome real do clipe que termina com o nome curto (o FBX traz "RobotArmature|Idle" e "Idle").</summary>
        private static string FindLegacyClip(Animation animation, string shortName)
        {
            if (animation == null) return shortName;
            string best = null;
            foreach (AnimationState state in animation)
            {
                string n = state.name;
                if (n == shortName) return n;
                if (n.EndsWith("|" + shortName)) best = n;
            }
            return best ?? shortName;
        }

        private static void CreateMechBot(Transform parent, string mechName, Vector3 position, Vector3 lookAt, int layer)
        {
            string path = $"{MechFolder}/{mechName}.fbx";
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null)
            {
                Debug.LogWarning($"[Rogue] Robô {mechName} não encontrado em {MechFolder}.");
                return;
            }

            Transform root = new GameObject("Robo_" + mechName).transform;
            root.SetParent(parent, false);
            root.position = position;
            Vector3 toward = lookAt - position;
            toward.y = 0f;
            if (toward.sqrMagnitude > 0.01f) root.rotation = Quaternion.LookRotation(toward.normalized, Vector3.up);

            var model = (GameObject)PrefabUtility.InstantiatePrefab(prefab, root);
            model.name = "Modelo";
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.identity;
            foreach (Collider c in model.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);

            Animation animation = model.GetComponentInChildren<Animation>();
            if (animation == null) animation = model.AddComponent<Animation>();
            string idle = FindLegacyClip(animation, "Idle");
            AnimationClip pose = animation.GetClip(idle);
            if (pose != null) pose.SampleAnimation(animation.gameObject, 0f);

            // Escala pela altura medida na pose parada; pé no chão.
            if (TryGetBounds(model, out Bounds bounds) && bounds.size.y > 0.01f)
            {
                float target = MechHeights.TryGetValue(mechName, out float h) ? h : 2f;
                float scale = target / bounds.size.y;
                model.transform.localScale = Vector3.one * scale;
                TryGetBounds(model, out bounds);
                model.transform.position += Vector3.up * (position.y - bounds.min.y);
            }
            TryGetBounds(model, out Bounds b);

            // Zonas de acerto pelos ossos do robô (com plano B por proporção da altura).
            var colliders = new List<Collider>();
            Transform head = FindDeep(model.transform, "Head");
            Transform chest = FindDeep(model.transform, "Chest");
            Transform torso = FindDeep(model.transform, "Torso") ?? FindDeep(model.transform, "Body");
            float height = b.size.y;
            float r = Mathf.Max(0.12f, Mathf.Min(b.size.x, b.size.z) * 0.22f);
            Vector3 feet = new Vector3(position.x, b.min.y, position.z);
            Vector3 headCenter = head != null ? head.position + Vector3.up * height * 0.04f : feet + Vector3.up * height * 0.9f;
            Vector3 chestPos = chest != null ? chest.position : feet + Vector3.up * height * 0.7f;
            Vector3 waist = torso != null ? torso.position : feet + Vector3.up * height * 0.55f;
            Vector3 hips = feet + Vector3.up * Mathf.Min(waist.y - feet.y, height * 0.5f) * 0.85f;

            colliders.Add(SphereZone(root, "Zona_Cabeca", headCenter, Mathf.Max(0.15f, height * 0.08f), HitZoneKind.Head, layer));
            colliders.Add(CapsuleZone(root, "Zona_Peito", waist, chestPos + Vector3.up * height * 0.05f, r * 1.3f, HitZoneKind.Chest, layer));
            colliders.Add(CapsuleZone(root, "Zona_Barriga", hips, waist, r * 1.1f, HitZoneKind.Stomach, layer));
            colliders.Add(CapsuleZone(root, "Zona_Pernas", feet + Vector3.up * 0.1f, hips, r, HitZoneKind.Legs, layer));
            foreach (string side in new[] { "L", "R" })
            {
                Transform upper = FindDeep(model.transform, "UpperArm." + side);
                Transform lower = FindDeep(model.transform, "LowerArm." + side);
                Transform palm = FindDeep(model.transform, "PalmP." + side) ?? FindDeep(model.transform, "Palm." + side);
                if (upper != null && lower != null)
                    colliders.Add(CapsuleZone(root, "Zona_Braco_" + side, upper.position, lower.position, r * 0.6f, HitZoneKind.Arms, layer));
                if (lower != null && palm != null)
                    colliders.Add(CapsuleZone(root, "Zona_Antebraco_" + side, lower.position, palm.position, r * 0.55f, HitZoneKind.Arms, layer));
            }

            var bot = root.gameObject.AddComponent<TrainingBot>();
            AssignFloat(bot, "height", headCenter.y + height * 0.08f - position.y);
            AssignBool(bot, "crouched", false);
            AssignString(bot, "poseClip", idle);
            AssignString(bot, "hitBodyClip", FindLegacyClip(animation, "HitRecieve_1"));
            AssignString(bot, "hitHeadClip", FindLegacyClip(animation, "HitRecieve_2"));
            AssignString(bot, "deathClip", FindLegacyClip(animation, "Death"));
            Assign(bot, "animationComponent", animation);
            AssignArray(bot, "hitColliders", colliders.ToArray());
            animation.clip = animation.GetClip(idle);
            animation.playAutomatically = true;
        }
    }
}
