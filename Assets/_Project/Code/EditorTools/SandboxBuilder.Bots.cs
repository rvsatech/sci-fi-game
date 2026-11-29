using System.Collections.Generic;
using Rogue.Gameplay;
using UnityEditor;
using UnityEngine;

namespace Rogue.EditorTools
{
    /// <summary>
    /// Bots de treino que revidam (parados no lugar), para testar a defesa do sabre:
    /// - Atirador: pistola blaster na mão, vira para você e atira (rastro vermelho). Defenda com o sabre
    ///   (botão direito) virado para ele e o tiro volta para onde você mira.
    /// - Espadachim: sabre vermelho, golpeia quando você chega perto. Defendendo, os sabres se chocam e ele
    ///   leva um tranco.
    /// F5 liga/desliga o ataque de todos; F3 levanta os bots.
    /// </summary>
    public static partial class SandboxBuilder
    {
        private static readonly Color BotSaberColor = new Color(4f, 0.35f, 0.25f);

        private static void ArmTrainingBot(Transform root, Transform model, TrainingBot bot, TrainingBot.BotAttack attack)
        {
            AssignInt(bot, "attack", (int)attack);
            Dictionary<string, List<AudioClip>> clips = LoadSoundClips();
            Transform hand = model != null ? FindDeep(model, "DEF-hand.R") : null;
            Transform fore = model != null ? FindDeep(model, "DEF-forearm.R") : null;
            Vector3 forward = root.forward;

            if (attack == TrainingBot.BotAttack.Shooter)
            {
                AssignString(bot, "attackClip", "Pistol_Shoot");
                AssignFloat(bot, "attackRange", 25f);
                AssignFloat(bot, "attackInterval", 0.85f);
                AssignFloat(bot, "attackDamage", 9f);
                AssignFloat(bot, "shotSpread", 1.3f);

                Material tint = KenneyTinted("Bot", new Color(1f, 0.55f, 0.5f));
                Transform gun = CreatePistol(root, tint, tint, out Transform muzzle, out _, out _, out _, out _);
                ReskinGun(gun, muzzle, "Assets/ThirdParty/Kenney/BlasterKit/blaster-c.fbx", 0.27f, tint);
                gun.name = "Arma_Bot";
                AttachToHand(gun, hand, fore, root, forward, Vector3.up, false, 0f);

                Assign(bot, "muzzle", muzzle);
                Assign(bot, "weaponRoot", gun);
                Assign(bot, "tracerMaterial", GetAdditiveMaterial("M_Rastro_Bot", new Color(4f, 0.5f, 0.35f)));
                AssignClips(bot, "attackSounds", clips, "blaster_pistola_tiro");
            }
            else if (attack == TrainingBot.BotAttack.Saber)
            {
                AssignString(bot, "attackClip", "Sword_Attack");
                AssignFloat(bot, "attackRange", 2.6f);
                AssignFloat(bot, "attackInterval", 1.5f);
                AssignFloat(bot, "attackDamage", 30f);

                Material dark = GetUnlitMaterial("M_Sabre_Bot_Escuro", new Color(0.08f, 0.08f, 0.1f));
                // Mesma cor do sabre do jogador aqui (o material da lâmina é compartilhado); troca depois.
                Transform saber = CreateLaserSaber(root, dark, new Color(0.4f, 1.6f, 4f), out _);
                saber.name = "Arma_Bot";
                RecolorSaber(saber, BotSaberColor);
                Vector3 bladeWant = (forward * 0.7f + Vector3.up * 0.7f).normalized;
                AttachToHand(saber, hand, fore, root, bladeWant, forward, true, 0.12f);

                Assign(bot, "weaponRoot", saber);
                AssignClips(bot, "attackSounds", clips, "sabre_golpe");
                AssignClips(bot, "hitSounds", clips, "sabre_acerto");
                AssignClips(bot, "clashSounds", clips, "sabre_acerto");
            }
        }

        /// <summary>Lâmina, núcleo, rastro e luz na cor do bot (materiais próprios, não mexe no sabre do jogador).</summary>
        private static void RecolorSaber(Transform saber, Color color)
        {
            Transform blade = FindDeep(saber, "Lamina");
            if (blade != null && blade.TryGetComponent(out Renderer r))
                r.sharedMaterial = GetUnlitMaterial("M_Sabre_Lamina_Bot", color);

            foreach (TrailRenderer trail in saber.GetComponentsInChildren<TrailRenderer>(true))
            {
                trail.sharedMaterial = GetAdditiveMaterial("M_Sabre_Rastro_Bot", color);
                Color start = color; start.a = 0.7f;
                Color end = color; end.a = 0f;
                trail.startColor = start;
                trail.endColor = end;
            }

            foreach (Light light in saber.GetComponentsInChildren<Light>(true))
                light.color = new Color(1f, 0.25f, 0.2f);
        }

        /// <summary>
        /// Prende a arma no osso da mão, na pose atual (já amostrada). Escolhe, entre os eixos do osso, o que mais
        /// aponta para wantForward (cano / lâmina) e o que mais aponta para wantUp — assim funciona com qualquer
        /// orientação de osso. Sabre: a lâmina fica de través com o antebraço (como se segura uma espada).
        /// </summary>
        private static void AttachToHand(Transform weapon, Transform hand, Transform fore, Transform root,
            Vector3 wantForward, Vector3 wantUp, bool acrossForearm, float gripOffset)
        {
            if (hand == null)
            {
                weapon.SetParent(root, false);
                weapon.localPosition = new Vector3(0.25f, 1.1f, 0.35f);
                weapon.localRotation = Quaternion.identity;
                return;
            }

            Vector3 forearm = fore != null ? (hand.position - fore.position).normalized : root.forward;
            Vector3[] axes = { hand.right, -hand.right, hand.up, -hand.up, hand.forward, -hand.forward };

            int best = 0;
            float bestScore = float.MinValue;
            for (int i = 0; i < axes.Length; i++)
            {
                float score = Vector3.Dot(axes[i], wantForward);
                if (acrossForearm) score -= Mathf.Max(0f, Mathf.Abs(Vector3.Dot(axes[i], forearm)) - 0.5f) * 2f;
                if (score > bestScore) { bestScore = score; best = i; }
            }

            int up = -1;
            float upScore = float.MinValue;
            for (int i = 0; i < axes.Length; i++)
            {
                if (i / 2 == best / 2) continue; // não pode ser o mesmo eixo
                float score = Vector3.Dot(axes[i], wantUp);
                if (score > upScore) { upScore = score; up = i; }
            }

            Vector3 along = axes[best];
            float scale = Mathf.Max(0.01f, root.lossyScale.y);
            Vector3 palm = hand.position + forearm * (0.06f * scale);
            weapon.SetPositionAndRotation(palm + along * gripOffset, Quaternion.LookRotation(along, axes[up]));
            weapon.SetParent(hand, true);
        }

        private static void AssignClips(Object component, string field, Dictionary<string, List<AudioClip>> clips, string key)
        {
            if (clips == null || !clips.TryGetValue(key, out List<AudioClip> list) || list.Count == 0)
            {
                Debug.LogWarning($"[Rogue] Som '{key}' não encontrado para o bot.");
                return;
            }
            AssignArray(component, field, list.ToArray());
        }
    }
}
