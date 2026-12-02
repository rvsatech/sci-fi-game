using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Rogue.EditorTools
{
    /// <summary>
    /// Conversor de animações do Mixamo para o boneco do jogo.
    ///
    /// O sistema de animação do jogo (vindo do protótipo) toca clipes "Legacy" direto nos ossos do manequim
    /// (DEF-hips, DEF-thigh.L...). As animações do Mixamo têm outro esqueleto. Para cada uma:
    /// 1) o Unity lê o FBX como "Humanoid" (sabe o que é quadril, braço, perna...);
    /// 2) o manequim também ganha um mapa humano;
    /// 3) a animação é tocada no manequim quadro a quadro (30 por segundo) e a pose de cada osso é gravada
    ///    num clipe novo, no formato que o jogo usa.
    /// Origem: Assets/ThirdParty/Mixamo/Animacoes · Resultado: Assets/ThirdParty/Mixamo/Convertidas (fora do git).
    /// O movimento para frente/lado é sempre tirado (o código é quem move o personagem); a subida/descida do
    /// corpo fica só nas animações do chão (cambalhota, slide, agachar, pouso) — nos pulos e escaladas o código sobe.
    /// </summary>
    public static partial class SandboxBuilder
    {
        private const string MixamoAnimFolder = "Assets/ThirdParty/Mixamo/Animacoes";
        private const string MixamoClipFolder = "Assets/ThirdParty/Mixamo/Convertidas";
        private const float MixamoFps = 30f;

        /// <summary>Animações que repetem (o resto toca uma vez).</summary>
        private static readonly HashSet<string> MixamoLoops = new HashSet<string>
        {
            "Sprint", "Two_Cycle_Sprint", "Hanging_Idle", "Hanging_Idle_2", "Diagonal_Wall_Run", "Sabre_Corrida", "Fall_B_Loop",
        };

        /// <summary>Pedaços curtos que vão e voltam (pose quase parada) em vez de repetir do começo.</summary>
        private static readonly HashSet<string> MixamoPingPong = new HashSet<string> { "Slide_Hold", "Fall_Loop", "Prone_Idle" };

        /// <summary>Animações em que o corpo sobe sozinho (pulo, escalada): a altura vem do código, não da animação.</summary>
        private static readonly HashSet<string> MixamoNoVertical = new HashSet<string>
        {
            "Jumping_Up", "Jump_From_Wall", "Vault_One_Hand", "Vault_Parkour", "Climbing_Up_Wall", "Climbing_Down_Wall",
            "Diagonal_Wall_Run", "Fall_B_Loop",
        };

        /// <summary>
        /// Pedaços extras tirados de um arquivo (trecho em segundos, repete?, espelhado?).
        /// Ex.: o slide inteiro serve para entrar/sair; o pedaço deitado vira o "slide parado".
        /// </summary>
        private static readonly Dictionary<string, (string name, float from, float to, bool loop, bool mirror)[]> MixamoParts =
            new Dictionary<string, (string, float, float, bool, bool)[]>
            {
                { "Running_Slide", new[] { ("Slide_Hold", 0.35f, 0.62f, true, false) } },
                { "Falling_To_Landing", new[] { ("Fall_Loop", 0.26f, 0.36f, true, false) } },
                { "Diagonal_Wall_Run", new[] { ("Wall_Run_A", 0.12f, 1.0f, true, false), ("Wall_Run_B", 0.12f, 1.0f, true, true) } },
                { "Jump_From_Wall", new[] { ("Jump_From_Wall_B", 0f, 1.27f, false, true) } },
                { "Reload_Prone", new[] { ("Prone_Idle", 0f, 0.15f, true, false) } },
            };

        private static readonly (string human, string bone)[] MannequinHumanMap =
        {
            ("Hips", "DEF-hips"), ("Spine", "DEF-spine.001"), ("Chest", "DEF-spine.002"), ("UpperChest", "DEF-spine.003"),
            ("Neck", "DEF-neck"), ("Head", "DEF-head"),
            ("LeftShoulder", "DEF-shoulder.L"), ("LeftUpperArm", "DEF-upper_arm.L"), ("LeftLowerArm", "DEF-forearm.L"), ("LeftHand", "DEF-hand.L"),
            ("RightShoulder", "DEF-shoulder.R"), ("RightUpperArm", "DEF-upper_arm.R"), ("RightLowerArm", "DEF-forearm.R"), ("RightHand", "DEF-hand.R"),
            ("LeftUpperLeg", "DEF-thigh.L"), ("LeftLowerLeg", "DEF-shin.L"), ("LeftFoot", "DEF-foot.L"), ("LeftToes", "DEF-toe.L"),
            ("RightUpperLeg", "DEF-thigh.R"), ("RightLowerLeg", "DEF-shin.R"), ("RightFoot", "DEF-foot.R"), ("RightToes", "DEF-toe.R"),
            ("Left Thumb Proximal", "DEF-thumb.01.L"), ("Left Thumb Intermediate", "DEF-thumb.02.L"),
            ("Left Index Proximal", "DEF-f_index.01.L"), ("Left Index Intermediate", "DEF-f_index.02.L"),
            ("Left Middle Proximal", "DEF-f_middle.01.L"), ("Left Middle Intermediate", "DEF-f_middle.02.L"),
            ("Left Ring Proximal", "DEF-f_ring.01.L"), ("Left Ring Intermediate", "DEF-f_ring.02.L"),
            ("Left Little Proximal", "DEF-f_pinky.01.L"), ("Left Little Intermediate", "DEF-f_pinky.02.L"),
            ("Right Thumb Proximal", "DEF-thumb.01.R"), ("Right Thumb Intermediate", "DEF-thumb.02.R"),
            ("Right Index Proximal", "DEF-f_index.01.R"), ("Right Index Intermediate", "DEF-f_index.02.R"),
            ("Right Middle Proximal", "DEF-f_middle.01.R"), ("Right Middle Intermediate", "DEF-f_middle.02.R"),
            ("Right Ring Proximal", "DEF-f_ring.01.R"), ("Right Ring Intermediate", "DEF-f_ring.02.R"),
            ("Right Little Proximal", "DEF-f_pinky.01.R"), ("Right Little Intermediate", "DEF-f_pinky.02.R"),
        };

        private static Object[] WithMixamo(Object[] extra, AnimationClip[] mixamo)
        {
            var list = new List<Object>(extra);
            list.AddRange(mixamo);
            return list.ToArray();
        }

        /// <summary>
        /// Liga as animações convertidas nas ações que já existem. Os números (velocidade de cada animação)
        /// ficam no Inspector do CharacterModelAnimator para ajustar no olho.
        /// </summary>
        private static void UseMixamoClips(Object animator, AnimationClip[] clips)
        {
            bool Has(string n) => clips.Any(c => c != null && c.name == n);
            void Str(string field, string clip) { if (Has(clip)) AssignString(animator, field, clip); }
            void Num(string field, float value) => AssignFloat(animator, field, value);

            // Corrida: passada de 2 ciclos (pé sai bem do chão) na corrida normal; Sprint só acima dela (pulo).
            // Corrida normal: fica a do jogo antigo (Jog/Sprint da Quaternius), que tinha passada boa.
            
            // Cambalhota: correndo = Sprinting Forward Roll; parado = Quick Roll To Run (trecho do giro, mais lento)
            if (Has("Sprinting_Forward_Roll")) { Str("rollClip", "Sprinting_Forward_Roll"); Num("rollClipStart", 0.3f); Num("rollClipEnd", 1.15f); }
            if (Has("Quick_Roll_To_Run")) { Str("rollStillClip", "Quick_Roll_To_Run"); Num("rollStillStart", 0.45f); Num("rollStillEnd", 1.3f); }
            // Slide: desce (Running_Slide), fica deitado (Slide_Hold) e levanta (fim do Running_Slide)
            if (Has("Running_Slide") && Has("Slide_Hold"))
            {
                Str("slideStartClip", "Running_Slide"); Num("slideStartFrom", 0.08f); Num("slideStartTo", 0.32f); Num("slideStartSpeed", 1f);
                Str("slideLoopClip", "Slide_Hold");
                Str("slideExitClip", "Running_Slide"); Num("slideExitFrom", 0.75f); Num("slideExitSpeed", 1.3f);
            }
            // No ar caindo / pulo parado / pousos
            Str("airClip", "Fall_Loop");
            Str("launchAirClip", "Fall_B_Loop"); // voando pela mina de impulso
            if (Has("Jumping_Up")) { Str("standJumpClip", "Jumping_Up"); Num("standJumpFrom", 0.3f); Num("standJumpSpeed", 0.9f); Num("standJumpTime", 0.6f); }
            if (Has("Falling_To_Landing")) { Str("landClip", "Falling_To_Landing"); Num("landClipFrom", 0.3f); Num("landClipTo", 0.95f); Num("landClipSpeed", 1.1f); }
            if (Has("Falling_To_Roll")) { Str("landRollClip", "Falling_To_Roll"); Num("landRollFrom", 0.55f); Num("landRollTo", 1.9f); Num("landRollSpeed", 1.25f); }
            // Freada e arrancada
            if (Has("Run_To_Stop")) { Str("runStopClip", "Run_To_Stop"); Num("runStopFrom", 0.1f); Num("runStopTo", 0.75f); Num("runStopSpeed", 1.1f); }
            if (Has("Crouched_To_Sprinting")) { Str("crouchToRunClip", "Crouched_To_Sprinting"); Num("crouchToRunTo", 0.45f); Num("crouchToRunSpeed", 0.9f); }
            // Beirada: pendurado (2 poses que alternam), subindo com as mãos e soltando (escorrega)
            Str("hangClip", "Hanging_Idle"); Str("hangAltClip", "Hanging_Idle_2");
            Str("wallClimbUpClip", "Climbing_Up_Wall"); Str("wallClimbDownClip", "Climbing_Down_Wall");
            // Recargas (tronco): em pé, andando, agachado, deitado
            Str("reloadStandClip", "Reload"); Str("reloadWalkClip", "Reload_Walk");
            Str("reloadCrouchClip", "Reload_Crouch"); Str("reloadProneClip", "Reload_Prone");
            // Deitado: pose de bruços mirando (começo do Reload Prone) no lugar do deitado de costas
            Str("proneClip", "Prone_Idle");
            // Arremesso (granada, flash, smoke): Grenade Throw do Mixamo. Tempos medidos no arquivo (2,77 s):
            // 0,95 começa a armar · 1,6 braço armado atrás · 2,0 solta · 2,55 fim do movimento.
            if (Has("Grenade_Throw"))
            {
                Str("throwClip", "Grenade_Throw");
                Num("throwPrepTime", 0.95f); Num("throwWindUpTime", 1.6f); Num("throwReleaseTime", 2.0f); Num("throwEndTime", 2.55f);
                AssignBool(animator, "throwHandFollowsClip", true);
            }
            // Parede: correr (um lado e o espelhado) e saltar dela
            Str("wallRunLeftClip", "Wall_Run_A"); Str("wallRunRightClip", "Wall_Run_B");
            Str("wallJumpLeftClip", "Jump_From_Wall"); Str("wallJumpRightClip", "Jump_From_Wall_B");
            Num("wallJumpSpeed", 1f); Num("wallJumpTime", 0.9f);
            // Sabre na mão: a corrida do Great Sword arrastava e cruzava as pernas — fica a corrida normal.
            AssignString(animator, "saberRunClip", "");
            // Vault por altura (mais tempo de animação: 0,65 s)
            Num("vaultTime", 0.75f); Num("vaultLowFrom", 0.15f); Num("vaultLowTo", 0.9f); Num("vaultHighFrom", 0.05f); Num("vaultHighTo", 0.9f);
            Str("vaultLowClip", "Vault_One_Hand"); Str("vaultHighClip", "Vault_Parkour");
        }

        [MenuItem("Sci-Fi/4. Converter animações do Mixamo", priority = 4)]
        public static void ConvertMixamoMenu()
        {
            int count = ConvertMixamoAnimations(true).Length;
            EditorUtility.DisplayDialog("Animações do Mixamo", $"{count} animações convertidas para o boneco do jogo.", "OK");
        }

        /// <summary>Converte tudo que estiver em Mixamo/Animacoes e devolve os clipes prontos para o jogo.</summary>
        public static AnimationClip[] ConvertMixamoAnimations(bool force)
        {
            if (!AssetDatabase.IsValidFolder(MixamoAnimFolder)) return new AnimationClip[0];
            if (!AssetDatabase.IsValidFolder(MixamoClipFolder))
                AssetDatabase.CreateFolder("Assets/ThirdParty/Mixamo", "Convertidas");

            string[] sources = AssetDatabase.FindAssets("t:Model", new[] { MixamoAnimFolder })
                .Select(AssetDatabase.GUIDToAssetPath).Where(p => p.EndsWith(".fbx", System.StringComparison.OrdinalIgnoreCase))
                .Distinct().ToArray();
            var results = new List<AnimationClip>();
            if (sources.Length == 0) return results.ToArray();

            // Manequim do jogo com mapa humano (montado uma vez para todas as animações).
            var temp = new GameObject("_ConversorMixamo");
            temp.hideFlags = HideFlags.HideAndDontSave;
            try
            {
                Transform model = CreateCharacterModel(temp.transform, 1.8f);
                if (model == null) { Debug.LogWarning("[Sci-Fi] Manequim não encontrado: conversão cancelada."); return results.ToArray(); }
                Animation legacy = model.GetComponentInChildren<Animation>();
                Transform host = legacy != null ? legacy.transform : model;
                if (legacy != null) legacy.enabled = false;

                Avatar mannequinAvatar = BuildMannequinAvatar(model, out Dictionary<string, Transform> bones);
                if (mannequinAvatar == null) { Debug.LogWarning("[Sci-Fi] Não deu para montar o mapa humano do manequim."); return results.ToArray(); }
                var animator = model.gameObject.AddComponent<Animator>();
                animator.avatar = mannequinAvatar;
                animator.applyRootMotion = false;

                // Ossos gravados: todos do mapa (com o caminho a partir do componente de animação).
                var recorded = bones.Values.Distinct().ToList();
                Transform hips = bones["Hips"];

                foreach (string source in sources)
                {
                    string name = Path.GetFileNameWithoutExtension(source);
                    string target = $"{MixamoClipFolder}/{name}.anim";
                    var existing = AssetDatabase.LoadAssetAtPath<AnimationClip>(target);
                    if (!force && existing != null &&
                        File.GetLastWriteTimeUtc(target) > File.GetLastWriteTimeUtc(source) &&
                        (!MixamoParts.TryGetValue(name, out var parts) ||
                         parts.All(part => AssetDatabase.LoadAssetAtPath<AnimationClip>($"{MixamoClipFolder}/{part.name}.anim") != null)))
                    {
                        results.Add(existing);
                        if (MixamoParts.TryGetValue(name, out var done))
                            foreach (var part in done) results.Add(AssetDatabase.LoadAssetAtPath<AnimationClip>($"{MixamoClipFolder}/{part.name}.anim"));
                        continue;
                    }

                    AnimationClip[] humanClips = ConfigureMixamoImport(source, name);
                    if (humanClips.Length == 0) { Debug.LogWarning($"[Sci-Fi] {name}: sem animação no arquivo."); continue; }
                    foreach (AnimationClip humanClip in humanClips)
                    {
                        string clipTarget = $"{MixamoClipFolder}/{humanClip.name}.anim";
                        AnimationClip baked = Bake(humanClip, animator, host, recorded, hips, humanClip.name);
                        if (AssetDatabase.LoadAssetAtPath<AnimationClip>(clipTarget) != null) AssetDatabase.DeleteAsset(clipTarget);
                        AssetDatabase.CreateAsset(baked, clipTarget);
                        results.Add(baked);
                    }
                }
                AssetDatabase.SaveAssets();
                Debug.Log($"[Sci-Fi] Animações do Mixamo prontas: {string.Join(", ", results.Select(c => c.name))}");
            }
            finally
            {
                Object.DestroyImmediate(temp);
            }
            return results.ToArray();
        }

        /// <summary>Importa o FBX como Humanoid, em pé no lugar (sem andar sozinho), com o nome do arquivo e os pedaços extras.</summary>
        private static AnimationClip[] ConfigureMixamoImport(string path, string name)
        {
            var importer = AssetImporter.GetAtPath(path) as ModelImporter;
            if (importer == null) return new AnimationClip[0];
            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.importAnimation = true;
            importer.materialImportMode = ModelImporterMaterialImportMode.None;

            ModelImporterClipAnimation[] defaults = importer.defaultClipAnimations;
            if (defaults.Length == 0) return new AnimationClip[0];
            ModelImporterClipAnimation template = defaults[0];
            float fps = 30f;
            var list = new List<ModelImporterClipAnimation> { Setup(Copy(template), name, MixamoLoops.Contains(name), false, -1f, -1f) };
            if (MixamoParts.TryGetValue(name, out var parts))
                foreach (var part in parts)
                    list.Add(Setup(Copy(template), part.name, part.loop, part.mirror, part.from * fps, part.to * fps));
            importer.clipAnimations = list.ToArray();
            importer.SaveAndReimport();

            var names = new HashSet<string>(list.Select(c => c.name));
            return AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>()
                .Where(c => !c.name.StartsWith("__preview__") && names.Contains(c.name)).ToArray();

            ModelImporterClipAnimation Setup(ModelImporterClipAnimation clip, string clipName, bool loop, bool mirror,
                float firstFrame, float lastFrame)
            {
                clip.name = clipName;
                if (firstFrame >= 0f)
                {
                    clip.firstFrame = Mathf.Max(template.firstFrame, firstFrame);
                    clip.lastFrame = Mathf.Min(template.lastFrame, lastFrame);
                }
                clip.loopTime = loop;
                clip.loopPose = false;
                clip.mirror = mirror;
                // Giro e movimento para frente/lado saem da animação (o código controla); a altura fica no corpo,
                // menos nos pulos e escaladas.
                bool noVertical = MixamoNoVertical.Contains(name);
                clip.lockRootRotation = false;
                clip.lockRootPositionXZ = false;
                clip.lockRootHeightY = !noVertical;
                clip.keepOriginalOrientation = false;
                clip.keepOriginalPositionY = true;
                clip.keepOriginalPositionXZ = false;
                return clip;
            }
        }

        private static ModelImporterClipAnimation Copy(ModelImporterClipAnimation source)
        {
            return new ModelImporterClipAnimation
            {
                takeName = source.takeName, firstFrame = source.firstFrame, lastFrame = source.lastFrame,
                name = source.name
            };
        }

        private static Avatar BuildMannequinAvatar(Transform model, out Dictionary<string, Transform> bones)
        {
            bones = new Dictionary<string, Transform>();
            foreach (var (humanPart, boneName) in MannequinHumanMap)
            {
                Transform t = FindDeep(model, boneName);
                if (t != null) bones[humanPart] = t;
            }
            if (!bones.ContainsKey("Hips")) return null;

            Transform[] all = model.GetComponentsInChildren<Transform>(true);
            var saved = all.Select(t => (t, t.localPosition, t.localRotation)).ToArray();
            ForceMannequinTPose(bones, model);

            var human = new List<HumanBone>();
            foreach (var pair in bones)
            {
                string unityName = HumanTrait.BoneName.FirstOrDefault(n => n.Replace(" ", "") == pair.Key.Replace(" ", "")) ?? pair.Key;
                var hb = new HumanBone { humanName = unityName, boneName = pair.Value.name };
                hb.limit.useDefaultValues = true;
                human.Add(hb);
            }
            var skeleton = all.Select(t => new SkeletonBone
            {
                name = t.name, position = t.localPosition, rotation = t.localRotation, scale = t.localScale
            }).ToArray();
            skeleton[0].position = Vector3.zero;
            skeleton[0].rotation = Quaternion.identity;
            var description = new HumanDescription
            {
                human = human.ToArray(), skeleton = skeleton,
                upperArmTwist = 0.5f, lowerArmTwist = 0.5f, upperLegTwist = 0.5f, lowerLegTwist = 0.5f,
                armStretch = 0.05f, legStretch = 0.05f, feetSpacing = 0f, hasTranslationDoF = false
            };
            Avatar avatar = AvatarBuilder.BuildHumanAvatar(model.gameObject, description);
            foreach (var (t, p, r) in saved) { t.localPosition = p; t.localRotation = r; }
            if (avatar == null || !avatar.isValid || !avatar.isHuman)
            {
                Debug.LogWarning("[Sci-Fi] Mapa humano do manequim inválido.");
                return null;
            }
            avatar.name = "Manequim_Humano";
            return avatar;
        }

        /// <summary>Pose T (braços abertos, pernas e coluna retas): a referência que o mapa humano precisa.</summary>
        private static void ForceMannequinTPose(Dictionary<string, Transform> b, Transform root)
        {
            Vector3 up = root.up;
            Vector3 right = Vector3.ProjectOnPlane(b["RightUpperLeg"].position - b["LeftUpperLeg"].position, up).normalized;
            void Aim(string from, string to, Vector3 dir)
            {
                if (!b.TryGetValue(from, out Transform a) || !b.TryGetValue(to, out Transform c)) return;
                Vector3 cur = c.position - a.position;
                if (cur.sqrMagnitude < 1e-10f) return;
                a.rotation = Quaternion.FromToRotation(cur.normalized, dir) * a.rotation;
            }
            Aim("Hips", "Spine", up); Aim("Spine", "Chest", up); Aim("Chest", "UpperChest", up); Aim("UpperChest", "Neck", up);
            Aim("Neck", "Head", up);
            foreach (var (side, dir) in new[] { ("Left", -right), ("Right", right) })
            {
                Aim(side + "Shoulder", side + "UpperArm", dir);
                Aim(side + "UpperArm", side + "LowerArm", dir);
                Aim(side + "LowerArm", side + "Hand", dir);
                Aim(side + "UpperLeg", side + "LowerLeg", -up);
                Aim(side + "LowerLeg", side + "Foot", -up);
            }
        }

        /// <summary>Toca a animação humana no manequim e grava cada osso quadro a quadro num clipe Legacy.</summary>
        private static AnimationClip Bake(AnimationClip humanClip, Animator animator, Transform host,
            List<Transform> bones, Transform hips, string name)
        {
            Transform[] all = animator.GetComponentsInChildren<Transform>(true);
            var rest = all.Select(t => (t, t.localPosition, t.localRotation)).ToArray();

            var graph = PlayableGraph.Create("ConversorMixamo");
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            var output = AnimationPlayableOutput.Create(graph, "Saida", animator);
            var playable = AnimationClipPlayable.Create(graph, humanClip);
            playable.SetApplyFootIK(false);
            output.SetSourcePlayable(playable);
            graph.Play();

            int frames = Mathf.Max(2, Mathf.RoundToInt(humanClip.length * MixamoFps) + 1);
            var rotation = new Dictionary<Transform, AnimationCurve[]>();
            foreach (Transform b in bones) rotation[b] = new[] { new AnimationCurve(), new AnimationCurve(), new AnimationCurve(), new AnimationCurve() };
            var hipsPosition = new[] { new AnimationCurve(), new AnimationCurve(), new AnimationCurve() };
            var previous = new Dictionary<Transform, Quaternion>();

            for (int f = 0; f < frames; f++)
            {
                float time = Mathf.Min(humanClip.length, f / MixamoFps);
                playable.SetTime(time);
                graph.Evaluate(0f);
                foreach (Transform b in bones)
                {
                    Quaternion q = b.localRotation;
                    if (previous.TryGetValue(b, out Quaternion last) && Quaternion.Dot(last, q) < 0f)
                        q = new Quaternion(-q.x, -q.y, -q.z, -q.w); // sem "pulo" de sinal entre quadros
                    previous[b] = q;
                    AnimationCurve[] c = rotation[b];
                    c[0].AddKey(time, q.x); c[1].AddKey(time, q.y); c[2].AddKey(time, q.z); c[3].AddKey(time, q.w);
                }
                Vector3 p = hips.localPosition;
                hipsPosition[0].AddKey(time, p.x); hipsPosition[1].AddKey(time, p.y); hipsPosition[2].AddKey(time, p.z);
            }
            graph.Destroy();
            foreach (var (t, p, r) in rest) { t.localPosition = p; t.localRotation = r; }

            var clip = new AnimationClip { name = name, legacy = true, frameRate = MixamoFps };
            bool part = MixamoParts.Values.Any(ps => ps.Any(p => p.name == name && p.loop));
            clip.wrapMode = MixamoPingPong.Contains(name) ? WrapMode.PingPong
                : MixamoLoops.Contains(name) || part ? WrapMode.Loop : WrapMode.Once;
            foreach (Transform b in bones)
            {
                string path = AnimationUtility.CalculateTransformPath(b, host);
                AnimationCurve[] c = rotation[b];
                clip.SetCurve(path, typeof(Transform), "localRotation.x", c[0]);
                clip.SetCurve(path, typeof(Transform), "localRotation.y", c[1]);
                clip.SetCurve(path, typeof(Transform), "localRotation.z", c[2]);
                clip.SetCurve(path, typeof(Transform), "localRotation.w", c[3]);
            }
            string hipsPath = AnimationUtility.CalculateTransformPath(hips, host);
            clip.SetCurve(hipsPath, typeof(Transform), "localPosition.x", hipsPosition[0]);
            clip.SetCurve(hipsPath, typeof(Transform), "localPosition.y", hipsPosition[1]);
            clip.SetCurve(hipsPath, typeof(Transform), "localPosition.z", hipsPosition[2]);
            clip.EnsureQuaternionContinuity();
            return clip;
        }
    }
}
