using UnityEngine;

namespace Rogue.Gameplay
{
    /// <summary>
    /// Solta um efeito pronto (prefab do Cartoon FX) num ponto, no tamanho pedido, e apaga depois.
    /// Usado pelas armas, granadas, barreira e kit médico quando a config tem um prefab ligado;
    /// sem prefab, cada sistema continua com o efeito antigo feito por código.
    /// </summary>
    public static class AssetFx
    {
        public static GameObject Spawn(GameObject prefab, Vector3 position, Quaternion rotation, float scale,
            float lifetime, Transform parent = null)
        {
            if (prefab == null) return null;
            GameObject instance = Object.Instantiate(prefab, position, rotation);
            if (parent != null) instance.transform.SetParent(parent, true);
            if (!Mathf.Approximately(scale, 1f))
            {
                instance.transform.localScale *= scale;
                foreach (ParticleSystem particles in instance.GetComponentsInChildren<ParticleSystem>())
                {
                    ParticleSystem.MainModule main = particles.main;
                    main.scalingMode = ParticleSystemScalingMode.Hierarchy;
                }
                foreach (Light light in instance.GetComponentsInChildren<Light>()) light.range *= scale;
            }
            if (lifetime > 0f) Object.Destroy(instance, lifetime);
            return instance;
        }

        /// <summary>
        /// Desliga a tremida de câmera que alguns efeitos do Cartoon FX trazem ligada (CFXR_Effect.cameraShake).
        /// Por reflexão: o Cartoon FX é da Asset Store e não vai para o git, então o código não pode depender dele.
        /// </summary>
        public static void DisableCameraShake(GameObject instance)
        {
            if (instance == null) return;
            foreach (MonoBehaviour behaviour in instance.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (behaviour == null || behaviour.GetType().Name != "CFXR_Effect") continue;
                var shakeField = behaviour.GetType().GetField("cameraShake");
                object shake = shakeField?.GetValue(behaviour);
                shake?.GetType().GetField("enabled")?.SetValue(shake, false);
            }
        }

        /// <summary>
        /// Pinta um efeito pronto numa cor só (mantém a transparência de cada partícula): cor inicial = cor pedida
        /// e a cor ao longo da vida vira branca (só a transparência continua valendo). Luzes também.
        /// </summary>
        public static void Tint(GameObject instance, Color color)
        {
            if (instance == null || color.a <= 0f) return;
            foreach (ParticleSystem particles in instance.GetComponentsInChildren<ParticleSystem>(true))
            {
                ParticleSystem.MainModule main = particles.main;
                main.startColor = new ParticleSystem.MinMaxGradient(new Color(color.r, color.g, color.b, 1f));

                ParticleSystem.ColorOverLifetimeModule life = particles.colorOverLifetime;
                if (life.enabled)
                {
                    Gradient source = life.color.mode == ParticleSystemGradientMode.Gradient ? life.color.gradient : null;
                    var white = new Gradient();
                    white.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                        source != null ? source.alphaKeys : new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
                    life.color = new ParticleSystem.MinMaxGradient(white);
                }
            }
            foreach (Light light in instance.GetComponentsInChildren<Light>(true))
                light.color = new Color(Mathf.Min(1f, color.r), Mathf.Min(1f, color.g), Mathf.Min(1f, color.b));
        }
    }
}
