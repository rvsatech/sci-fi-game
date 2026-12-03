using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Rogue.Gameplay
{
    /// <summary>
    /// Deixa jogar com os robôs (Animated Mech Pack). A tecla P troca: humano → George → Mike → Stan → humano.
    ///
    /// Como funciona (cópia de pose osso a osso): o boneco humano continua sendo animado por todo o sistema do jogo
    /// (cambalhota, slide, armas, IK...), só que invisível. Os dois esqueletos são medidos uma vez na mesma pose
    /// de referência (pose "T": braços abertos, pernas retas). A cada quadro, quanto cada osso do humano girou em
    /// relação à pose T é aplicado no osso equivalente do robô; o quadril sobe e desce na proporção da altura.
    /// As armas seguem a mão direita do robô.
    /// </summary>
    [DefaultExecutionOrder(200)] // depois do CharacterModelAnimator (100)
    public sealed class RobotBodies : MonoBehaviour
    {
        [System.Serializable]
        public class RobotOption
        {
            public string name = "Robô";
            public GameObject prefab;
            [Tooltip("Altura do robô em metros.")]
            public float height = 1.8f;
            [Tooltip("Cor do corpo (multiplica a textura; branco = original).")]
            public Color bodyTint = Color.white;
            [Tooltip("Brilho das juntas/linhas (preto = sem brilho). Vale para materiais sem textura de brilho.")]
            public Color glowColor = Color.black;
        }

        [SerializeField] private CharacterModelAnimator modelAnimator;
        [Tooltip("Pasta das armas (filha do visual). Vai junto com a mão do robô.")]
        [SerializeField] private Transform weaponRoot;
        [SerializeField] private RobotOption[] robots;
        [Tooltip("Material de anime (SciFi/Toon) usado de base para pintar os personagens.")]
        [SerializeField] private Material toonTemplate;

        // Partes do corpo usadas na cópia (mesma ordem: pai antes do filho).
        private static readonly string[] Parts =
        {
            "Hips", "Spine", "Chest", "Neck", "Head",
            "LeftShoulder", "LeftUpperArm", "LeftLowerArm", "LeftHand",
            "RightShoulder", "RightUpperArm", "RightLowerArm", "RightHand",
            "LeftUpperLeg", "LeftLowerLeg", "LeftFoot",
            "RightUpperLeg", "RightLowerLeg", "RightFoot",
        };

        private static readonly Dictionary<string, string[]> HumanBones = new Dictionary<string, string[]>
        {
            { "Hips", new[] { "DEF-hips" } }, { "Spine", new[] { "DEF-spine.001" } }, { "Chest", new[] { "DEF-spine.003" } },
            { "Neck", new[] { "DEF-neck" } }, { "Head", new[] { "DEF-head" } },
            { "LeftShoulder", new[] { "DEF-shoulder.L" } }, { "LeftUpperArm", new[] { "DEF-upper_arm.L" } },
            { "LeftLowerArm", new[] { "DEF-forearm.L" } }, { "LeftHand", new[] { "DEF-hand.L" } },
            { "RightShoulder", new[] { "DEF-shoulder.R" } }, { "RightUpperArm", new[] { "DEF-upper_arm.R" } },
            { "RightLowerArm", new[] { "DEF-forearm.R" } }, { "RightHand", new[] { "DEF-hand.R" } },
            { "LeftUpperLeg", new[] { "DEF-thigh.L" } }, { "LeftLowerLeg", new[] { "DEF-shin.L" } }, { "LeftFoot", new[] { "DEF-foot.L" } },
            { "RightUpperLeg", new[] { "DEF-thigh.R" } }, { "RightLowerLeg", new[] { "DEF-shin.R" } }, { "RightFoot", new[] { "DEF-foot.R" } },
        };

        private static readonly Dictionary<string, string[]> RobotBones = new Dictionary<string, string[]>
        {
            { "Hips", new[] { "Body" } }, { "Spine", new[] { "Torso" } }, { "Chest", new[] { "Chest" } },
            { "Neck", new[] { "Neck" } }, { "Head", new[] { "Head" } },
            { "LeftShoulder", new[] { "Shoulder.L" } }, { "LeftUpperArm", new[] { "UpperArm.L" } },
            { "LeftLowerArm", new[] { "LowerArm.L" } },
            { "LeftHand", new[] { "PalmP.L", "PalmR.L", "PalmM.L", "PalmI.L", "Thumb1.L" } },
            { "RightShoulder", new[] { "Shoulder.R" } }, { "RightUpperArm", new[] { "UpperArm.R" } },
            { "RightLowerArm", new[] { "LowerArm.R" } },
            { "RightHand", new[] { "PalmP.R", "PalmR.R", "PalmM.R", "PalmI.R", "Thumb1.R" } },
            { "LeftUpperLeg", new[] { "UpperLeg.L" } }, { "LeftLowerLeg", new[] { "LowerLeg.L" } }, { "LeftFoot", new[] { "Foot.L" } },
            { "RightUpperLeg", new[] { "UpperLeg.R" } }, { "RightLowerLeg", new[] { "LowerLeg.R" } }, { "RightFoot", new[] { "Foot.R" } },
        };

        // Personagens do Mixamo (esqueleto humano padrão; o prefixo "mixamorig:" pode variar, por isso ":" no começo).
        private static readonly Dictionary<string, string[]> MixamoBones = new Dictionary<string, string[]>
        {
            { "Hips", new[] { ":Hips" } }, { "Spine", new[] { ":Spine" } }, { "Chest", new[] { ":Spine2" } },
            { "Neck", new[] { ":Neck" } }, { "Head", new[] { ":Head" } },
            { "LeftShoulder", new[] { ":LeftShoulder" } }, { "LeftUpperArm", new[] { ":LeftArm" } },
            { "LeftLowerArm", new[] { ":LeftForeArm" } }, { "LeftHand", new[] { ":LeftHand" } },
            { "RightShoulder", new[] { ":RightShoulder" } }, { "RightUpperArm", new[] { ":RightArm" } },
            { "RightLowerArm", new[] { ":RightForeArm" } }, { "RightHand", new[] { ":RightHand" } },
            { "LeftUpperLeg", new[] { ":LeftUpLeg" } }, { "LeftLowerLeg", new[] { ":LeftLeg" } }, { "LeftFoot", new[] { ":LeftFoot" } },
            { "RightUpperLeg", new[] { ":RightUpLeg" } }, { "RightLowerLeg", new[] { ":RightLeg" } }, { "RightFoot", new[] { ":RightFoot" } },
        };

        /// <summary>Um esqueleto medido na pose T: os ossos de cada parte e a rotação de cada um (em relação à raiz).</summary>
        private sealed class Skeleton
        {
            public Transform root;
            public readonly Dictionary<string, List<Transform>> bones = new Dictionary<string, List<Transform>>();
            public readonly Dictionary<Transform, Quaternion> tpose = new Dictionary<Transform, Quaternion>();
            public float hipsHeight = 1f;           // altura do quadril na pose T (m)
            public Vector3 forwardLocal = Vector3.forward; // frente do corpo (espaço da raiz)
            public Quaternion facingFix = Quaternion.identity; // gira o robô para olhar para a mesma frente do humano
            public Transform rightHand;
            // Pés soltos (robô): o pé não é filho da canela, então segue um ponto preso na canela.
            public readonly Dictionary<Transform, Transform> footAnchors = new Dictionary<Transform, Transform>();

            public Transform First(string part) => bones.TryGetValue(part, out var list) && list.Count > 0 ? list[0] : null;
        }

        private Skeleton source;
        private Transform sourceModel;
        private Skeleton[] bodies;
        private int current = -1;     // -1 = humano
        private string toast;
        private float toastTimer;
        private readonly List<Renderer> hiddenRenderers = new List<Renderer>();
        private Vector3 weaponRootLocal;

        private bool startupPending = true;

        private void Start()
        {
            bodies = new Skeleton[robots != null ? robots.Length : 0];
            if (weaponRoot != null) weaponRootLocal = weaponRoot.localPosition;
        }

        /// <summary>Quantos corpos não-humanos existem e o nome de cada um (menu).</summary>
        public int Count => robots != null ? robots.Length : 0;

        /// <summary>Nome do corpo não-humano número "index".</summary>
        public string NameAt(int index) => robots != null && index >= 0 && index < robots.Length && robots[index] != null
            ? robots[index].name : "";

        /// <summary>Corpo vestido agora (-1 = humano).</summary>
        public int CurrentIndex => current;

        /// <summary>Veste o corpo "index" (-1 = volta para o humano). Usado pela tela de preparação.</summary>
        public void SelectBody(int index)
        {
            if (bodies == null) return;
            startupPending = false;
            index = Mathf.Clamp(index, -1, bodies.Length - 1);
            if (index == current) return;
            Select(index);
            if (index >= 0) GameSession.NonHumanCharacter = index;
        }

        /// <summary>Nome do corpo não-humano vestido agora (null = humano).</summary>
        public string CurrentName => current >= 0 && robots != null && current < robots.Length ? robots[current].name : null;

        private void Update()
        {
            // As armas voltam ao lugar antes da animação; depois dela (LateUpdate) vão para a mão do robô.
            if (weaponRoot != null) weaponRoot.localPosition = weaponRootLocal;
            // Time Não-Humanos escolhido no menu: veste o corpo escolhido no começo (1º quadro, o humano já está pronto).
            if (startupPending && bodies != null)
            {
                startupPending = false;
                if (GameSession.Team == Team.NaoHumanos && bodies.Length > 0)
                    Select(Mathf.Clamp(GameSession.NonHumanCharacter, 0, bodies.Length - 1));
            }
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null || !keyboard.pKey.wasPressedThisFrame || bodies == null) return;
            int next = current + 1;
            if (next >= bodies.Length) next = -1;
            Select(next);
        }

        private void Select(int index)
        {
            if (current >= 0 && bodies[current] != null) bodies[current].root.gameObject.SetActive(false);
            current = index;
            if (current >= 0)
            {
                if (!EnsureSource() || EnsureRobot(current) == null) current = -1;
                else bodies[current].root.gameObject.SetActive(true);
            }
            SetHumanVisible(current < 0);
            if (current < 0 && weaponRoot != null) weaponRoot.localPosition = weaponRootLocal;
            // A luneta esconde as peças do personagem que estavam na lista dela: o robô é criado depois,
            // então a lista precisa ser refeita (senão o corpo do robô tampa a mira da AWP).
            var playerVisual = GetComponent<PlayerVisual>();
            if (playerVisual == null) playerVisual = GetComponentInParent<PlayerVisual>();
            if (playerVisual != null) playerVisual.RefreshRenderers();
            toast = current < 0 ? "Personagem: Humano" : "Personagem: " + robots[current].name;
            toastTimer = 2f;
        }

        // ===================== Montagem =====================

        private bool EnsureSource()
        {
            Transform model = modelAnimator != null ? modelAnimator.Model : null;
            if (model == null) return false;
            if (source != null && sourceModel == model) return true;
            sourceModel = model;
            source = Measure(model, HumanBones);
            if (source == null) Debug.LogWarning("[Rogue] Não achei os ossos DEF-* do boneco humano.");
            return source != null;
        }

        private Skeleton EnsureRobot(int index)
        {
            if (bodies[index] != null) return bodies[index];
            RobotOption option = robots[index];
            if (option == null || option.prefab == null) return null;

            GameObject instance = Instantiate(option.prefab, sourceModel.parent);
            instance.name = "Robo_" + option.name;
            instance.transform.localPosition = sourceModel.localPosition;
            instance.transform.localRotation = sourceModel.localRotation;
            foreach (Animation a in instance.GetComponentsInChildren<Animation>()) a.enabled = false;
            foreach (Collider c in instance.GetComponentsInChildren<Collider>()) Destroy(c);
            foreach (SkinnedMeshRenderer smr in instance.GetComponentsInChildren<SkinnedMeshRenderer>())
                smr.updateWhenOffscreen = true;

            // Altura pedida (o arquivo do robô vem numa escala enorme).
            Bounds b = RendererBounds(instance);
            if (b.size.y > 0.01f) instance.transform.localScale *= option.height / b.size.y;

            PaintToon(instance, option);
            bool mixamo = FindBone(instance.transform, ":Hips") != null;
            Skeleton body = Measure(instance.transform, mixamo ? MixamoBones : RobotBones);
            if (body == null)
            {
                Debug.LogWarning($"[Rogue] O robô {option.name} não tem os ossos de braço e perna esperados.");
                Destroy(instance);
                return null;
            }
            Vector3 from = Vector3.ProjectOnPlane(body.forwardLocal, Vector3.up);
            Vector3 to = Vector3.ProjectOnPlane(source.forwardLocal, Vector3.up);
            if (from.sqrMagnitude > 1e-6f && to.sqrMagnitude > 1e-6f)
                body.facingFix = Quaternion.FromToRotation(from.normalized, to.normalized);
            instance.SetActive(false);
            bodies[index] = body;
            return body;
        }

        /// <summary>Acha os ossos, põe em pose T, guarda as rotações e volta a pose de antes.</summary>
        private static Skeleton Measure(Transform root, Dictionary<string, string[]> names)
        {
            var s = new Skeleton { root = root };
            foreach (string part in Parts)
            {
                var list = new List<Transform>();
                foreach (string n in names[part])
                {
                    Transform t = FindBone(root, n);
                    if (t != null) list.Add(t);
                }
                if (list.Count > 0) s.bones[part] = list;
            }
            foreach (string required in new[] { "Hips", "Spine", "Head", "LeftUpperArm", "LeftLowerArm", "LeftHand", "RightUpperArm",
                         "RightLowerArm", "RightHand", "LeftUpperLeg", "LeftLowerLeg", "RightUpperLeg", "RightLowerLeg" })
                if (!s.bones.ContainsKey(required)) return null;

            // Pé solto (não é filho da canela): cria um ponto na canela, no lugar do pé.
            foreach (string side in new[] { "Left", "Right" })
            {
                Transform foot = s.First(side + "Foot");
                Transform shin = s.First(side + "LowerLeg");
                if (foot != null && shin != null && !foot.IsChildOf(shin))
                {
                    var anchor = new GameObject("PontoDoPe_" + side).transform;
                    anchor.SetParent(shin, false);
                    anchor.position = foot.position;
                    s.footAnchors[foot] = anchor;
                }
            }

            Transform[] all = root.GetComponentsInChildren<Transform>(true);
            var saved = new Dictionary<Transform, (Vector3, Quaternion)>();
            foreach (Transform t in all) saved[t] = (t.localPosition, t.localRotation);

            ForceTPose(s, root);
            Quaternion inverseRoot = Quaternion.Inverse(root.rotation);
            foreach (var list in s.bones.Values)
                foreach (Transform t in list) s.tpose[t] = inverseRoot * t.rotation;
            // Altura do quadril acima da raiz (pé no chão), em metros; e para onde o corpo olha (frente).
            Transform hips = s.First("Hips");
            s.hipsHeight = Mathf.Max(0.05f, Vector3.Dot(hips.position - root.position, root.up));
            Vector3 legRight = s.First("RightUpperLeg").position - s.First("LeftUpperLeg").position;
            Vector3 forward = Vector3.Cross(Vector3.ProjectOnPlane(legRight, root.up).normalized, root.up);
            s.forwardLocal = Quaternion.Inverse(root.rotation) * forward;

            foreach (var pair in saved)
            {
                pair.Key.localPosition = pair.Value.Item1;
                pair.Key.localRotation = pair.Value.Item2;
            }
            s.rightHand = s.First("RightHand");
            return s;
        }

        /// <summary>Braços abertos para os lados, pernas e coluna retas.</summary>
        private static void ForceTPose(Skeleton s, Transform root)
        {
            Vector3 up = root.up;
            Vector3 right = s.First("RightUpperLeg").position - s.First("LeftUpperLeg").position;
            right = Vector3.ProjectOnPlane(right, up);
            right = right.sqrMagnitude > 1e-8f ? right.normalized : root.right;

            Aim(s, "Hips", "Spine", up);
            Aim(s, "Spine", s.bones.ContainsKey("Chest") ? "Chest" : "Neck", up);
            if (s.bones.ContainsKey("Chest")) Aim(s, "Chest", s.bones.ContainsKey("Neck") ? "Neck" : "Head", up);
            if (s.bones.ContainsKey("Neck")) Aim(s, "Neck", "Head", up);
            foreach (var (side, dir) in new[] { ("Left", -right), ("Right", right) })
            {
                if (s.bones.ContainsKey(side + "Shoulder")) Aim(s, side + "Shoulder", side + "UpperArm", dir);
                Aim(s, side + "UpperArm", side + "LowerArm", dir);
                Aim(s, side + "LowerArm", side + "Hand", dir);
                Aim(s, side + "UpperLeg", side + "LowerLeg", -up);
                Transform foot = s.First(side + "Foot");
                if (foot != null && s.footAnchors.TryGetValue(foot, out Transform anchor))
                    AimAt(s.First(side + "LowerLeg"), anchor.position, -up);
                else Aim(s, side + "LowerLeg", side + "Foot", -up);
            }
        }

        private static void Aim(Skeleton s, string from, string to, Vector3 direction)
        {
            Transform a = s.First(from), c = s.First(to);
            if (a == null || c == null) return;
            AimAt(a, c.position, direction);
        }

        private static void AimAt(Transform bone, Vector3 target, Vector3 direction)
        {
            if (bone == null) return;
            Vector3 current = target - bone.position;
            if (current.sqrMagnitude < 1e-10f) return;
            bone.rotation = Quaternion.FromToRotation(current.normalized, direction.normalized) * bone.rotation;
        }

        // ===================== A cada quadro =====================

        private void LateUpdate()
        {
            if (toastTimer > 0f) toastTimer -= Time.deltaTime;
            if (current < 0) return;
            Skeleton body = bodies[current];
            if (body == null) return;
            Transform before = sourceModel;
            if (!EnsureSource()) return;
            if (before != sourceModel) SetHumanVisible(false); // trocou de agente no inventário: esconde o novo

            Transform robotRoot = body.root;
            robotRoot.localPosition = sourceModel.localPosition;
            robotRoot.localRotation = sourceModel.localRotation * body.facingFix;

            // Quadril: mesma posição relativa, na proporção da altura.
            Transform srcHips = source.First("Hips"), dstHips = body.First("Hips");
            Vector3 offset = Quaternion.Inverse(sourceModel.rotation) * (srcHips.position - sourceModel.position);
            dstHips.position = robotRoot.position + sourceModel.rotation * (offset * (body.hipsHeight / source.hipsHeight));

            // Rotações: quanto cada osso do humano saiu da pose T, aplicado no robô (pai antes do filho).
            Quaternion srcRoot = sourceModel.rotation;
            Quaternion inverseSrcRoot = Quaternion.Inverse(srcRoot);
            foreach (string part in Parts)
            {
                Transform src = source.First(part);
                if (src == null || !body.bones.TryGetValue(part, out var targets)) continue;
                Quaternion delta = inverseSrcRoot * src.rotation * Quaternion.Inverse(source.tpose[src]);
                foreach (Transform dst in targets)
                    dst.rotation = srcRoot * delta * body.facingFix * body.tpose[dst];
            }

            // Pés soltos acompanham a canela.
            foreach (var pair in body.footAnchors) pair.Key.position = pair.Value.position;

            // Armas: vão junto com a mão direita do robô.
            if (weaponRoot != null && body.rightHand != null && source.rightHand != null)
                weaponRoot.position += body.rightHand.position - source.rightHand.position;
        }

        private void SetHumanVisible(bool visible)
        {
            if (!visible)
            {
                if (sourceModel == null) return;
                foreach (Renderer r in sourceModel.GetComponentsInChildren<Renderer>())
                    if (r.enabled) { r.enabled = false; hiddenRenderers.Add(r); }
                foreach (Animation a in sourceModel.GetComponentsInChildren<Animation>())
                    a.cullingType = AnimationCullingType.AlwaysAnimate;
            }
            else
            {
                foreach (Renderer r in hiddenRenderers) if (r != null) r.enabled = true;
                hiddenRenderers.Clear();
            }
        }

        private void OnGUI()
        {
            if (toastTimer <= 0f || string.IsNullOrEmpty(toast)) return;
            var style = new GUIStyle(GUI.skin.label) { fontSize = 26, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            style.normal.textColor = Color.white;
            GUI.Label(new Rect(0f, Screen.height * 0.18f, Screen.width, 40f), toast + "   (P troca)", style);
        }

        /// <summary>Troca os materiais do personagem por cópias do material de anime, com a textura e o brilho dele.</summary>
        private void PaintToon(GameObject instance, RobotOption option) =>
            PaintToon(instance, toonTemplate, option.bodyTint, option.glowColor);

        /// <summary>Pinta um corpo do Mixamo no estilo anime (também usado na prévia do menu).</summary>
        public static void PaintToon(GameObject instance, Material toonTemplate, Color bodyTint, Color glowColor)
        {
            if (toonTemplate == null) return;
            var cache = new Dictionary<Material, Material>();
            foreach (Renderer renderer in instance.GetComponentsInChildren<Renderer>())
            {
                Material[] materials = renderer.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                {
                    Material original = materials[i];
                    if (original == null) continue;
                    if (!cache.TryGetValue(original, out Material toon))
                    {
                        toon = new Material(toonTemplate) { name = "Toon_" + original.name };
                        Texture baseMap = original.mainTexture;
                        Color baseColor = original.HasProperty("_BaseColor") ? original.GetColor("_BaseColor")
                            : original.HasProperty("_Color") ? original.GetColor("_Color") : Color.white;
                        toon.SetTexture("_BaseMap", baseMap);
                        Color tint = baseMap != null ? bodyTint : baseColor * bodyTint;
                        tint.a = 1f;
                        toon.SetColor("_BaseColor", tint);
                        Texture emission = original.HasProperty("_EmissionMap") ? original.GetTexture("_EmissionMap") : null;
                        bool isJoint = original.name.ToLowerInvariant().Contains("joint");
                        if (emission != null)
                        {
                            toon.SetTexture("_EmissionMap", emission);
                            toon.SetColor("_EmissionColor", Color.white * 1.5f);
                        }
                        else if (isJoint && glowColor.maxColorComponent > 0f)
                        {
                            toon.SetTexture("_EmissionMap", Texture2D.whiteTexture); // juntas brilham por inteiro
                            toon.SetColor("_BaseColor", glowColor);
                            toon.SetColor("_EmissionColor", glowColor * 2.5f);
                        }
                        cache[original] = toon;
                    }
                    materials[i] = toon;
                }
                renderer.sharedMaterials = materials;
            }
        }

        /// <summary>Acha um osso pelo nome exato, ou pelo fim do nome quando começa com ":" (ex.: ":Hips").</summary>
        private static Transform FindBone(Transform root, string name)
        {
            if (!name.StartsWith(":")) return FindDeep(root, name);
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                if (t.name.EndsWith(name)) return t;
            return null;
        }

        private static Bounds RendererBounds(GameObject go)
        {
            Renderer[] renderers = go.GetComponentsInChildren<Renderer>();
            Bounds b = renderers.Length > 0 ? renderers[0].bounds : new Bounds(go.transform.position, Vector3.zero);
            foreach (Renderer r in renderers) b.Encapsulate(r.bounds);
            return b;
        }

        private static Transform FindDeep(Transform root, string name)
        {
            if (root.name == name) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                Transform found = FindDeep(root.GetChild(i), name);
                if (found != null) return found;
            }
            return null;
        }
    }
}
