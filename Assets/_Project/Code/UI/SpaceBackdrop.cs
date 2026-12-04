using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace Rogue.UI
{
    /// <summary>
    /// Fundo do menu: espaço com estrelas, nebulosa, um planeta com atmosfera brilhando, naves passando
    /// (KayKit) e tiros de laser cruzando ao longe, como uma batalha distante. Tudo montado ao dar Play.
    /// </summary>
    public sealed class SpaceBackdrop : MonoBehaviour
    {
        [SerializeField] private MenuCatalog catalog;
        [SerializeField] private int starCount = 1800;
        [SerializeField] private float laserInterval = 0.7f;

        private Material additive;
        private readonly List<Ship> ships = new List<Ship>();
        private readonly List<(LineRenderer line, Vector3 velocity, float until)> lasers =
            new List<(LineRenderer, Vector3, float)>();
        private float nextLaser;
        private Transform planet;

        private struct Ship
        {
            public Transform transform;
            public Vector3 velocity;
            public Vector3 start;
            public float wrapDistance;
        }

        private void Start()
        {
            // Imagem fixa de fundo: fica atrás de tudo (o boneco e a plataforma aparecem na frente dela).
            if (catalog != null && catalog.backgroundImage != null)
            {
                BuildStaticBackground(catalog.backgroundImage);
                return;
            }

            additive = catalog != null && catalog.glowMaterial != null ? catalog.glowMaterial : CreateAdditive();
            BuildStars();
            BuildNebula();
            BuildPlanet();
            BuildShips();
        }

        // ===================== Montagem =====================

        /// <summary>Imagem cobrindo a tela inteira, desenhada lá no fundo da câmera (atrás do personagem 3D).</summary>
        private void BuildStaticBackground(Sprite sprite)
        {
            Camera cam = Camera.main;
            var go = new GameObject("Fundo_Imagem", typeof(RectTransform));
            var canvas = go.AddComponent<Canvas>();
            if (cam != null)
            {
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = cam;
                canvas.planeDistance = cam.farClipPlane * 0.9f;
            }
            else canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = -100;

            var holder = new GameObject("Imagem", typeof(RectTransform));
            holder.transform.SetParent(go.transform, false);
            var rt = (RectTransform)holder.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            var image = holder.AddComponent<Image>();
            image.sprite = sprite;
            image.raycastTarget = false;
            // Cobre a tela toda sem esticar (corta as sobras, como "cover" no CSS).
            var fitter = holder.AddComponent<AspectRatioFitter>();
            fitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            fitter.aspectRatio = sprite.rect.width / Mathf.Max(1f, sprite.rect.height);
        }

        private static Texture2D softDot;

        /// <summary>Bolinha de luz macia (estrelas, brilho dos motores, nebulosa).</summary>
        public static Texture2D SoftDot()
        {
            if (softDot != null) return softDot;
            const int size = 64;
            softDot = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "Brilho" };
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = Vector2.Distance(new Vector2(x, y), new Vector2(size - 1, size - 1) * 0.5f) / (size * 0.5f);
                float a = Mathf.Clamp01(1f - d);
                softDot.SetPixel(x, y, new Color(1f, 1f, 1f, a * a));
            }
            softDot.Apply();
            return softDot;
        }

        private static Material CreateAdditive()
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            var m = new Material(shader);
            if (m.HasProperty("_Surface"))
            {
                m.SetFloat("_Surface", 1f);
                m.SetFloat("_Blend", 2f);
                m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                m.SetFloat("_DstBlend", (float)BlendMode.One);
                m.SetFloat("_ZWrite", 0f);
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.renderQueue = 3000;
            }
            return m;
        }

        private Material DotMaterial()
        {
            var m = new Material(additive);
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", SoftDot());
            m.mainTexture = SoftDot();
            return m;
        }

        private ParticleSystem StaticParticles(string name, Material material, int max)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = false;
            main.playOnAwake = false;
            main.maxParticles = max;
            main.startLifetime = 1e6f;
            main.startSpeed = 0f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var emission = ps.emission;
            emission.enabled = false;
            var shape = ps.shape;
            shape.enabled = false;
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.maxParticleSize = 5f;
            ps.Play();
            return ps;
        }

        private void BuildStars()
        {
            ParticleSystem ps = StaticParticles("Estrelas", DotMaterial(), starCount);
            var emit = new ParticleSystem.EmitParams();
            for (int i = 0; i < starCount; i++)
            {
                Vector3 dir = Random.onUnitSphere;
                if (dir.z < -0.3f) dir.z = -dir.z; // a maioria na frente da câmera
                emit.position = transform.position + dir * Random.Range(160f, 260f);
                emit.startSize = Random.Range(0.4f, 1.6f) * (Random.value < 0.05f ? 2.5f : 1f);
                float tint = Random.value;
                emit.startColor = tint < 0.15f ? new Color(0.7f, 0.85f, 1f) : tint < 0.22f ? new Color(1f, 0.85f, 0.7f) : Color.white;
                ps.Emit(emit, 1);
            }
        }

        private void BuildNebula()
        {
            ParticleSystem ps = StaticParticles("Nebulosa", DotMaterial(), 40);
            var emit = new ParticleSystem.EmitParams();
            Color[] colors = { new Color(0.35f, 0.15f, 0.7f, 0.12f), new Color(0.1f, 0.35f, 0.8f, 0.1f), new Color(0.8f, 0.2f, 0.45f, 0.07f) };
            for (int i = 0; i < 26; i++)
            {
                emit.position = transform.position + new Vector3(Random.Range(-160f, 160f), Random.Range(-50f, 80f), Random.Range(190f, 240f));
                emit.startSize = Random.Range(60f, 130f);
                emit.startColor = colors[i % colors.Length];
                emit.rotation = Random.Range(0f, 360f);
                ps.Emit(emit, 1);
            }
        }

        private void BuildPlanet()
        {
            if (catalog == null || catalog.planetMaterial == null) return;
            GameObject sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            sphere.name = "Planeta";
            Destroy(sphere.GetComponent<Collider>());
            sphere.transform.SetParent(transform, false);
            sphere.transform.position = transform.position + new Vector3(-75f, -28f, 150f);
            sphere.transform.localScale = Vector3.one * 95f;
            sphere.GetComponent<Renderer>().sharedMaterial = catalog.planetMaterial;
            planet = sphere.transform;

            if (catalog.atmosphereMaterial != null)
            {
                GameObject atmosphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                atmosphere.name = "Atmosfera";
                Destroy(atmosphere.GetComponent<Collider>());
                atmosphere.transform.SetParent(sphere.transform, false);
                atmosphere.transform.localScale = Vector3.one * 1.06f;
                var r = atmosphere.GetComponent<Renderer>();
                r.sharedMaterial = catalog.atmosphereMaterial;
                r.shadowCastingMode = ShadowCastingMode.Off;
            }

            // Lua pequena.
            GameObject moon = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            moon.name = "Lua";
            Destroy(moon.GetComponent<Collider>());
            moon.transform.SetParent(transform, false);
            moon.transform.position = transform.position + new Vector3(70f, 38f, 190f);
            moon.transform.localScale = Vector3.one * 14f;
            moon.GetComponent<Renderer>().sharedMaterial = catalog.planetMaterial;
        }

        private void BuildShips()
        {
            if (catalog == null || catalog.ships == null || catalog.ships.Length == 0) return;
            for (int i = 0; i < 6; i++)
            {
                GameObject prefab = catalog.ships[i % catalog.ships.Length];
                if (prefab == null) continue;
                GameObject ship = Instantiate(prefab, transform);
                ship.name = "Nave_" + i;
                foreach (Collider c in ship.GetComponentsInChildren<Collider>()) Destroy(c);
                bool leftToRight = i % 2 == 0;
                float depth = Random.Range(45f, 110f);
                Vector3 start = transform.position + new Vector3(Random.Range(-90f, 90f), Random.Range(-6f, 30f), depth);
                float speed = Random.Range(2.5f, 6f) * (leftToRight ? 1f : -1f);
                Vector3 velocity = new Vector3(speed, Random.Range(-0.2f, 0.3f), Random.Range(-0.6f, 0.6f));
                ship.transform.position = start;
                ship.transform.rotation = Quaternion.LookRotation(velocity.normalized, Vector3.up);
                ship.transform.localScale *= Random.Range(1.2f, 2.4f);

                // Brilho do motor (atrás) com rastro.
                var engine = new GameObject("Motor");
                engine.transform.SetParent(ship.transform, false);
                engine.transform.localPosition = new Vector3(0f, 0.5f, -1.5f);
                Color engineColor = i % 3 == 0 ? new Color(1f, 0.45f, 0.2f) : new Color(0.3f, 0.8f, 1f);
                var trail = engine.AddComponent<TrailRenderer>();
                trail.sharedMaterial = DotMaterial();
                trail.time = 1.4f;
                trail.widthCurve = new AnimationCurve(new Keyframe(0f, 0.9f), new Keyframe(1f, 0f));
                trail.startColor = engineColor * 2f;
                trail.endColor = new Color(engineColor.r, engineColor.g, engineColor.b, 0f);
                trail.shadowCastingMode = ShadowCastingMode.Off;
                var light = engine.AddComponent<Light>();
                light.type = LightType.Point;
                light.color = engineColor;
                light.range = 6f;
                light.intensity = 2f;

                ships.Add(new Ship { transform = ship.transform, velocity = velocity, start = start, wrapDistance = 200f });
            }
        }

        // ===================== Movimento =====================

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            if (planet != null) planet.Rotate(0f, 1.2f * dt, 0f, Space.Self);

            for (int i = 0; i < ships.Count; i++)
            {
                Ship s = ships[i];
                if (s.transform == null) continue;
                s.transform.position += s.velocity * dt;
                if (Vector3.Distance(s.transform.position, s.start) > s.wrapDistance)
                {
                    // Saiu da tela: volta do outro lado.
                    var trail = s.transform.GetComponentInChildren<TrailRenderer>();
                    s.transform.position = s.start - s.velocity.normalized * 60f;
                    if (trail != null) trail.Clear();
                }
            }

            // Lasers de uma batalha ao longe (azuis x vermelhos).
            if (Time.unscaledTime >= nextLaser)
            {
                nextLaser = Time.unscaledTime + laserInterval * Random.Range(0.4f, 1.6f);
                SpawnLaser();
            }
            for (int i = lasers.Count - 1; i >= 0; i--)
            {
                var l = lasers[i];
                if (l.line == null) { lasers.RemoveAt(i); continue; }
                Vector3 a = l.line.GetPosition(0) + l.velocity * dt;
                Vector3 b = l.line.GetPosition(1) + l.velocity * dt;
                l.line.SetPosition(0, a);
                l.line.SetPosition(1, b);
                if (Time.unscaledTime >= l.until)
                {
                    Destroy(l.line.gameObject);
                    lasers.RemoveAt(i);
                }
            }
        }

        private void SpawnLaser()
        {
            bool blue = Random.value < 0.5f;
            Color color = blue ? new Color(0.4f, 1.6f, 3f) : new Color(3f, 0.5f, 0.35f);
            Vector3 dir = new Vector3(blue ? 1f : -1f, Random.Range(-0.15f, 0.15f), Random.Range(-0.2f, 0.2f)).normalized;
            Vector3 start = transform.position + new Vector3(blue ? -110f : 110f, Random.Range(-10f, 40f), Random.Range(90f, 150f));
            var go = new GameObject("Laser");
            go.transform.SetParent(transform, false);
            var line = go.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.positionCount = 2;
            line.SetPosition(0, start);
            line.SetPosition(1, start + dir * 9f);
            line.widthMultiplier = 0.55f;
            line.sharedMaterial = additive;
            line.startColor = color;
            line.endColor = color;
            line.shadowCastingMode = ShadowCastingMode.Off;
            lasers.Add((line, dir * Random.Range(120f, 170f), Time.unscaledTime + 2f));
        }
    }
}
