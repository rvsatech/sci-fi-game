using UnityEngine;
using UnityEngine.Rendering;

namespace Rogue.Gameplay
{
    /// <summary>
    /// Com granada, flash ou smoke na mão: desenha o caminho do arremesso (linha grossa e pontilhada, cor viva) e,
    /// onde ela bate primeiro, um círculo PREENCHIDO um pouco maior que o personagem (não mostra o alcance do efeito).
    /// Segurando o botão direito mostra o arremesso curto.
    /// Usa a mesma conta do arremesso de verdade (PlayerWeapons.GetThrowStart). Não mostra os quiques.
    /// </summary>
    [DefaultExecutionOrder(200)] // depois da câmera: o caminho usa a mira da tela
    public sealed class ThrowPreview : MonoBehaviour
    {
        [SerializeField] private PlayerWeapons weapons;
        [Tooltip("Não usado mais (a linha cria o próprio material pontilhado). Fica só para cenas antigas.")]
        [SerializeField] private Material lineMaterial;
        [SerializeField] private float stepTime = 0.03f;
        [SerializeField] private int maxSteps = 100;

        [Header("Visual")]
        [Tooltip("Cor da linha do caminho (bem viva).")]
        [ColorUsage(false, true)] [SerializeField] private Color lineColor = new Color(1.6f, 1.25f, 0f);
        [Tooltip("Cor do círculo onde cai.")]
        [ColorUsage(false, true)] [SerializeField] private Color markerColor = new Color(1.8f, 0.12f, 0.05f);
        [Tooltip("Grossura da linha (m).")]
        [SerializeField] private float lineWidth = 0.07f;
        [Tooltip("Tamanho de cada pedaço do pontilhado (traço + espaço), em metros.")]
        [SerializeField] private float dashLength = 0.3f;
        [Tooltip("Raio do círculo onde cai (m): um pouco maior que o personagem.")]
        [SerializeField] private float markerRadius = 0.6f;
        [SerializeField] private int markerSegments = 40;

        private LineRenderer arc;
        private Transform marker;
        private Material lineMat;
        private Material markerMat;

        private void Awake()
        {
            if (weapons == null) weapons = GetComponent<PlayerWeapons>();
            arc = CreateLine();
            marker = CreateMarker();
        }

        private void OnDestroy()
        {
            if (lineMat != null) Destroy(lineMat);
            if (markerMat != null) Destroy(markerMat);
        }

        // ===================== Criação =====================

        private static Material CreateUnlitMaterial(Texture texture, Color color)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            var material = new Material(shader);
            if (material.HasProperty("_BaseMap")) material.SetTexture("_BaseMap", texture);
            material.mainTexture = texture;
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
            material.color = color;
            if (material.HasProperty("_Surface"))
            {
                material.SetFloat("_Surface", 1f); // transparente (alfa normal)
                material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                material.SetFloat("_ZWrite", 0f);
                material.SetFloat("_Cull", 0f);
                material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            }
            material.renderQueue = 3100;
            return material;
        }

        /// <summary>Textura de um traço: metade cheia, metade vazia (repete ao longo da linha = pontilhado).</summary>
        private static Texture2D CreateDashTexture()
        {
            const int width = 32, height = 4;
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear,
                name = "Pontilhado"
            };
            for (int x = 0; x < width; x++)
            {
                float a = x < width * 0.55f ? 1f : 0f;
                for (int y = 0; y < height; y++) texture.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
            texture.Apply();
            return texture;
        }

        private LineRenderer CreateLine()
        {
            var go = new GameObject("Arremesso_Caminho");
            go.transform.SetParent(transform, false);
            var line = go.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.startWidth = lineWidth;
            line.endWidth = lineWidth;
            line.textureMode = LineTextureMode.Tile;
            line.textureScale = new Vector2(lineWidth / Mathf.Max(0.05f, dashLength), 1f); // 1 traço a cada dashLength
            line.alignment = LineAlignment.View;
            lineMat = CreateUnlitMaterial(CreateDashTexture(), Color.white);
            line.sharedMaterial = lineMat;
            line.numCapVertices = 0;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.enabled = false;
            return line;
        }

        /// <summary>Disco preenchido (com uma borda um pouco mais forte), deitado no plano XZ.</summary>
        private Transform CreateMarker()
        {
            var go = new GameObject("Arremesso_Alvo");
            go.transform.SetParent(transform, false);

            int n = Mathf.Max(12, markerSegments);
            var vertices = new Vector3[n + 1];
            var colors = new Color[n + 1];
            var triangles = new int[n * 3];
            vertices[0] = Vector3.zero;
            colors[0] = new Color(1f, 1f, 1f, 0.55f);
            for (int i = 0; i < n; i++)
            {
                float angle = i / (float)n * Mathf.PI * 2f;
                vertices[i + 1] = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                colors[i + 1] = new Color(1f, 1f, 1f, 0.9f); // borda mais forte
                triangles[i * 3] = 0;
                triangles[i * 3 + 1] = i + 1;
                triangles[i * 3 + 2] = i + 1 < n ? i + 2 : 1;
            }
            var mesh = new Mesh { name = "Disco", vertices = vertices, colors = colors, triangles = triangles };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            markerMat = CreateUnlitMaterial(Texture2D.whiteTexture, markerColor);
            renderer.sharedMaterial = markerMat;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            go.SetActive(false);
            return go.transform;
        }

        // ===================== Todo quadro =====================

        private void LateUpdate()
        {
            WeaponConfig cfg = weapons != null ? weapons.CurrentConfig : null;
            if (cfg == null || cfg.kind != WeaponKind.Throwable || !weapons.ThrowPreviewActive ||
                !weapons.GetThrowStart(cfg, weapons.ShortThrowHeld, out Vector3 position, out Vector3 velocity))
            {
                arc.enabled = false;
                marker.gameObject.SetActive(false);
                return;
            }

            // Caminho até o primeiro lugar em que bate.
            Vector3 gravity = Physics.gravity;
            arc.positionCount = maxSteps + 1;
            arc.SetPosition(0, position);
            int count = 1;
            bool landed = false;
            RaycastHit landing = default;
            for (int i = 0; i < maxSteps; i++)
            {
                Vector3 next = position + velocity * stepTime + gravity * (0.5f * stepTime * stepTime);
                velocity += gravity * stepTime;
                Vector3 delta = next - position;
                float length = delta.magnitude;
                if (length > 0.0001f && Physics.Raycast(position, delta / length, out landing, length, cfg.hitMask,
                        QueryTriggerInteraction.Ignore))
                {
                    arc.SetPosition(count++, landing.point);
                    landed = true;
                    break;
                }
                arc.SetPosition(count++, next);
                position = next;
            }
            arc.positionCount = count;

            arc.startWidth = lineWidth;
            arc.endWidth = lineWidth;
            arc.textureScale = new Vector2(lineWidth / Mathf.Max(0.05f, dashLength), 1f);
            arc.startColor = new Color(lineColor.r, lineColor.g, lineColor.b, 0.6f);
            arc.endColor = new Color(lineColor.r, lineColor.g, lineColor.b, 1f);
            arc.enabled = true;

            if (!landed)
            {
                marker.gameObject.SetActive(false);
                return;
            }

            // Círculo preenchido deitado na superfície onde bate.
            Vector3 normal = landing.normal;
            marker.SetPositionAndRotation(landing.point + normal * 0.03f, Quaternion.FromToRotation(Vector3.up, normal));
            marker.localScale = Vector3.one * markerRadius;
            markerMat.color = markerColor;
            if (markerMat.HasProperty("_BaseColor")) markerMat.SetColor("_BaseColor", markerColor);
            marker.gameObject.SetActive(true);
        }
    }
}
