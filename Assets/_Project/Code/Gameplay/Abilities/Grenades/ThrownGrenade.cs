using UnityEngine;

namespace Rogue.Gameplay
{
    /// <summary>
    /// Granada, flash ou smoke voando: física de verdade (quica no chão e nas paredes) e estoura depois de fuseTime.
    /// No chão ela NÃO sai rolando: cada batida no chão corta a velocidade de lado (quica curto e para perto de onde
    /// caiu), para o jogador ter precisão com a mira do arremesso.
    /// Sci-fi: brilha e deixa rastro da cor do WeaponConfig (thrownGlowColor); a luz pisca mais rápido perto de estourar.
    /// O que acontece no estouro fica no GrenadeEffects.
    /// Fica na camada do jogador: os tiros e a câmera não batem nela; não colide com quem jogou.
    /// </summary>
    public sealed class ThrownGrenade : MonoBehaviour
    {
        private static PhysicsMaterial bounceMaterial;

        private WeaponConfig config;
        private PlayerWeapons owner;
        private float fuse;
        private float lastBounceSoundTime = -999f;
        private Rigidbody body;
        private int groundHits;
        private Light glow;
        private float fuseTotal;

        // Quanto da velocidade de lado sobra na 1ª batida no chão (0,25 = 25%).
        private const float FirstBounceKeep = 0.3f;
        // Quanto sobra nas batidas seguintes.
        private const float NextBounceKeep = 0.12f;
        // Freio no chão (m/s por segundo) enquanto encosta.
        private const float GroundBrake = 12f;

        public void Launch(WeaponConfig cfg, PlayerWeapons thrower, Vector3 velocity, Collider ignore)
        {
            config = cfg;
            owner = thrower;
            fuse = Mathf.Max(0.05f, cfg.fuseTime);
            fuseTotal = fuse;

            if (bounceMaterial == null)
            {
                bounceMaterial = new PhysicsMaterial("Granada")
                {
                    bounciness = 0.3f,
                    dynamicFriction = 1f,
                    staticFriction = 1f,
                    bounceCombine = PhysicsMaterialCombine.Average,
                    frictionCombine = PhysicsMaterialCombine.Maximum
                };
            }

            var sphere = gameObject.AddComponent<SphereCollider>();
            sphere.radius = 0.06f;
            sphere.sharedMaterial = bounceMaterial;
            if (ignore != null) Physics.IgnoreCollision(sphere, ignore);

            body = gameObject.AddComponent<Rigidbody>();
            body.mass = 0.4f;
            body.linearDamping = 0.05f;
            body.angularDamping = 0.6f;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic; // não atravessa parede fina
            body.linearVelocity = velocity;
            body.angularVelocity = Random.insideUnitSphere * 8f;

            AddSciFiGlow(cfg.thrownGlowColor);
        }

        /// <summary>Luz + rastro de energia da cor do item (só se a cor não for preta).</summary>
        private void AddSciFiGlow(Color color)
        {
            if (color.maxColorComponent <= 0.01f) return;

            glow = gameObject.AddComponent<Light>();
            glow.type = LightType.Point;
            glow.color = color;
            glow.range = 4.5f;   // ilumina em volta em qualquer lugar (antes só aparecia perto de paredes)
            glow.intensity = 3f;
            glow.shadows = LightShadows.None;

            var trail = gameObject.AddComponent<TrailRenderer>();
            trail.time = 0.25f;
            trail.minVertexDistance = 0.05f;
            trail.widthCurve = new AnimationCurve(new Keyframe(0f, 0.07f), new Keyframe(1f, 0f));
            trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            trail.receiveShadows = false;
            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            if (shader != null)
            {
                var material = new Material(shader);
                material.SetColor("_BaseColor", color);
                material.color = color;
                if (material.HasProperty("_Surface"))
                {
                    material.SetFloat("_Surface", 1f); // transparente
                    material.SetFloat("_Blend", 2f);   // aditivo
                    material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                    material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
                    material.SetFloat("_ZWrite", 0f);
                    material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    material.renderQueue = 3000;
                }
                trail.sharedMaterial = material;
            }
            Color end = color; end.a = 0f;
            trail.startColor = color;
            trail.endColor = end;

            // Aviso de perigo até estourar: brilho em volta da granada e uma marca brilhando no chão embaixo dela
            // (dá para ver de longe que tem granada perto). A marca não gira com a granada.
            Material additive = trail.sharedMaterial;
            if (additive != null)
            {
                halo = GameObject.CreatePrimitive(PrimitiveType.Sphere).transform;
                halo.name = "Brilho_Granada";
                Destroy(halo.GetComponent<Collider>());
                halo.SetParent(transform, false);
                halo.localScale = Vector3.one * HaloSize();
                ConfigureFx(halo, additive, new Color(color.r, color.g, color.b, 0.35f));

                groundMark = GameObject.CreatePrimitive(PrimitiveType.Cylinder).transform;
                groundMark.name = "Marca_Granada";
                Destroy(groundMark.GetComponent<Collider>());
                groundMark.localScale = new Vector3(1.4f, 0.004f, 1.4f);
                ConfigureFx(groundMark, additive, new Color(color.r, color.g, color.b, 0.55f));
            }
        }

        private Transform halo, groundMark;

        /// <summary>Brilho com 35 cm de verdade, qualquer que seja a escala da granada.</summary>
        private float HaloSize() => 0.35f / Mathf.Max(0.001f, transform.lossyScale.x);

        private static void ConfigureFx(Transform t, Material material, Color color)
        {
            var renderer = t.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            var block = new MaterialPropertyBlock();
            block.SetColor("_BaseColor", color);
            block.SetColor("_Color", color);
            renderer.SetPropertyBlock(block);
        }

        private void LateUpdate()
        {
            if (groundMark == null) return;
            // Marca no chão logo embaixo (só aparece perto do chão).
            bool near = Physics.Raycast(transform.position + Vector3.up * 0.1f, Vector3.down, out RaycastHit hit, 1.5f, ~0,
                QueryTriggerInteraction.Ignore);
            groundMark.gameObject.SetActive(near);
            if (!near) return;
            float left = Mathf.Clamp01(fuse / Mathf.Max(0.05f, fuseTotal));
            float pulse = 1f + 0.25f * Mathf.Abs(Mathf.Sin(Time.time * Mathf.Lerp(14f, 3f, left)));
            groundMark.SetPositionAndRotation(hit.point + hit.normal * 0.02f, Quaternion.FromToRotation(Vector3.up, hit.normal));
            groundMark.localScale = new Vector3(1.4f * pulse, 0.004f, 1.4f * pulse);
            if (halo != null) halo.localScale = Vector3.one * HaloSize() * pulse;
        }

        private void OnDestroy()
        {
            if (groundMark != null) Destroy(groundMark.gameObject);
        }

        private void Update()
        {
            if (config == null) return;

            fuse -= Time.deltaTime;

            // Luz pisca cada vez mais rápido perto de estourar.
            if (glow != null)
            {
                float left = Mathf.Clamp01(fuse / Mathf.Max(0.05f, fuseTotal));
                float rate = Mathf.Lerp(14f, 3f, left);
                glow.intensity = 1.2f + 2.5f * Mathf.Abs(Mathf.Sin(Time.time * rate));
            }

            if (fuse > 0f) return;

            Vector3 position = transform.position;
            switch (config.throwableType)
            {
                case ThrowableType.Frag: GrenadeEffects.Explode(position, config, owner); break;
                case ThrowableType.Flash: GrenadeEffects.FlashBang(position, config); break;
                case ThrowableType.Smoke: GrenadeEffects.Smoke(position, config); break;
            }
            Destroy(gameObject);
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (config == null) return;

            // Bateu no chão: quica curto e perde quase toda a velocidade de lado (não sai deslizando/rolando).
            if (body != null && IsGround(collision))
            {
                groundHits++;
                float keep = groundHits == 1 ? FirstBounceKeep : NextBounceKeep;
                Vector3 v = body.linearVelocity;
                body.linearVelocity = new Vector3(v.x * keep, v.y, v.z * keep);
                body.angularVelocity *= 0.2f;
                if (groundHits >= 2)
                {
                    body.linearDamping = 3f;
                    body.angularDamping = 10f;
                }
            }

            float speed = collision.relativeVelocity.magnitude;
            if (speed < 1.2f || Time.time - lastBounceSoundTime < 0.08f) return;

            lastBounceSoundTime = Time.time;
            GrenadeEffects.PlaySound(config.bounceSound, transform.position, Mathf.Clamp01(speed / 10f));
        }

        private void OnCollisionStay(Collision collision)
        {
            // Encostada no chão: freia até parar (rampa leve também segura).
            if (body == null || !IsGround(collision)) return;
            Vector3 v = body.linearVelocity;
            Vector3 flat = Vector3.MoveTowards(new Vector3(v.x, 0f, v.z), Vector3.zero, GroundBrake * Time.fixedDeltaTime);
            body.linearVelocity = new Vector3(flat.x, v.y, flat.z);
            body.angularVelocity = Vector3.MoveTowards(body.angularVelocity, Vector3.zero, 40f * Time.fixedDeltaTime);
        }

        private static bool IsGround(Collision collision)
        {
            for (int i = 0; i < collision.contactCount; i++)
                if (collision.GetContact(i).normal.y > 0.6f) return true;
            return false;
        }
    }
}
