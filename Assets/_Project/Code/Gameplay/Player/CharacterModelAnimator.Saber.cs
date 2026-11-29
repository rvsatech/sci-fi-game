using System.Collections.Generic;
using Rogue.Core;
using UnityEngine;

namespace Rogue.Gameplay
{
    /// <summary>
    /// Sabre com animações do Mixamo (parte do CharacterModelAnimator):
    /// - GOLPE: o trecho do clipe que a arma pede (PlayerWeapons.CurrentMeleeMove) toca numa camada de cima.
    ///   Parado = corpo inteiro (as pernas acompanham o golpe); andando = só do tronco para cima.
    /// - TRANCO NA DEFESA: golpe/tiro bateu na lâmina = toca o Impacto (WeaponConfig.blockImpactMove).
    /// - O sabre segue as mãos da animação: o cabo fica entre a mão direita e a esquerda, e a lâmina continua
    ///   nessa direção (as duas mãos seguram, como no Great Sword do Mixamo).
    /// - CORRENDO com o sabre na mão: saberRunClip no lugar da corrida normal.
    /// </summary>
    public sealed partial class CharacterModelAnimator
    {
        [Header("Sabre (animações do Mixamo)")]
        [Tooltip("Correr com o sabre na mão (Mixamo Great Sword Run). Vazio = corrida normal.")]
        [SerializeField] private string saberRunClip = "";
        [SerializeField] private float saberRunAnimationSpeed = 6f;
        [Tooltip("Lâmina sai da mão esquerda para a direita (direita perto da guarda). Ajustado sozinho no 1º golpe.")]
        [SerializeField] private bool saberRightHandOnTop = true;

        private const int SaberLayer = 3;
        private readonly Dictionary<string, AnimationState> saberStates = new Dictionary<string, AnimationState>();
        private AnimationState saberState;
        private float saberWeight;
        private float saberTime;
        private float saberImpactSeen = -999f;
        private float saberImpactStart = -1f;
        private int saberMoveKey = -1;
        private bool saberFullBody;
        private bool saberSignChecked;
        private float saberSign = 1f;
        private Vector3 lastSaberBlade = Vector3.up;
        private bool saberRunLooped;
        // Sabre preso na mão: direção da lâmina no espaço do osso da mão direita (medida uma vez, no corte do golpe).
        private bool saberCalibrated;
        private bool saberCalibrationTried;
        private Vector3 saberLocalBlade = Vector3.forward;

        private bool SaberInHand
        {
            get
            {
                WeaponConfig cfg = weapons != null ? weapons.CurrentConfig : null;
                return cfg != null && cfg.kind == WeaponKind.Melee && cfg.canBlock && !weapons.IsEquipping;
            }
        }

        /// <summary>Animação de corrida com o sabre (ou null para usar a normal).</summary>
        private string SaberRunClip()
        {
            if (!SaberInHand || !HasClip(saberRunClip)) return null;
            if (!saberRunLooped)
            {
                animationComponent[saberRunClip].wrapMode = WrapMode.Loop;
                saberRunLooped = true;
            }
            return saberRunClip;
        }

        private void ResetSaberLayer()
        {
            saberStates.Clear();
            saberState = null;
            saberWeight = 0f;
            saberMoveKey = -1;
            saberImpactStart = -1f;
            saberRunLooped = false;
            saberCalibrated = false;
            saberCalibrationTried = false;
        }

        /// <summary>
        /// Mede como a mão segura o sabre: põe o boneco na pose do corte do golpe (lâmina para a frente, cabo entre
        /// as mãos) e guarda a direção da lâmina em relação ao osso da mão direita. Depois disso o sabre fica preso
        /// na mão (segue 100% e não vira de lado quando as mãos se afastam). A animação do quadro sobrescreve a pose.
        /// </summary>
        private void CalibrateSaberGrip(WeaponConfig cfg)
        {
            saberCalibrationTried = true;
            if (cfg == null || cfg.standMoves == null || cfg.standMoves.Length == 0 || rHand == null || lHand == null) return;
            MeleeMove move = cfg.standMoves[0];
            if (!move.IsValid || !HasClip(move.clip)) return;
            AnimationClip clip = animationComponent[move.clip].clip;
            if (clip == null) return;

            clip.SampleAnimation(animationComponent.gameObject, move.hit);
            Vector3 handle = rHand.position - lHand.position;
            if (handle.sqrMagnitude < 0.0009f) return;
            Vector3 front = model != null ? model.forward : transform.forward;
            Vector3 blade = handle.normalized;
            if (Vector3.Dot(blade, front) < 0f) blade = -blade; // no corte a lâmina vai para a frente
            saberLocalBlade = Quaternion.Inverse(rHand.rotation) * blade;
            saberCalibrated = true;
        }

        private AnimationState SaberState(string clip, bool fullBody)
        {
            string key = (fullBody ? "SabreCorpo_" : "SabreTronco_") + clip;
            if (saberStates.TryGetValue(key, out AnimationState cached) && cached != null) return cached;

            if (animationComponent[key] == null) animationComponent.AddClip(animationComponent[clip].clip, key);
            AnimationState state = animationComponent[key];
            if (state == null) return null;
            state.layer = SaberLayer;
            if (!fullBody && spine != null) state.AddMixingTransform(spine, true);
            state.wrapMode = WrapMode.ClampForever;
            state.weight = 0f;
            state.speed = 0f;
            state.enabled = false;
            saberStates[key] = state;
            return state;
        }

        private void UpdateSaberLayer(in PlayerSimState s, float dt)
        {
            if (animationComponent == null || weapons == null) return;
            WeaponConfig cfg = weapons.CurrentConfig;
            bool saber = SaberInHand;
            if (saber && !saberCalibrationTried) CalibrateSaberGrip(cfg);
            bool allowed = saber && s.Mode == MotorMode.Locomotion && !s.Prone && stowWeight < 0.5f;

            // Golpe/tiro bateu na lâmina: começa o tranco.
            if (saber && weapons.LastBlockTime > saberImpactSeen)
            {
                saberImpactSeen = weapons.LastBlockTime;
                if (cfg.blockImpactMove.IsValid && HasClip(cfg.blockImpactMove.clip) && !weapons.IsMeleeAttacking)
                {
                    saberImpactStart = Time.time;
                    saberMoveKey = -2; // novo movimento
                }
            }

            MeleeMove move = default;
            float elapsed = 0f;
            int key = -1;
            if (allowed && weapons.IsMeleeAttacking && weapons.MeleeHasMove)
            {
                move = weapons.CurrentMeleeMove;
                elapsed = weapons.MeleeElapsed;
                key = weapons.MeleeAttackCount;
            }
            else if (allowed && saberImpactStart >= 0f && Time.time - saberImpactStart < cfg.blockImpactMove.Duration)
            {
                move = cfg.blockImpactMove;
                elapsed = Time.time - saberImpactStart;
                key = -3 - Mathf.RoundToInt(saberImpactStart * 100f);
            }

            float target = 0f;
            if (key != -1 && move.IsValid && HasClip(move.clip))
            {
                if (key != saberMoveKey)
                {
                    // Começo do golpe: corpo todo (o combo do Great Sword já tem os passos; misturar só o tronco
                    // com a corrida entortava o golpe). No ar: só o tronco.
                    saberMoveKey = key;
                    saberFullBody = s.Grounded;
                    saberSignChecked = false;
                }
                AnimationState state = SaberState(move.clip, saberFullBody);
                if (state != saberState && saberState != null)
                {
                    saberState.enabled = false;
                    saberState.weight = 0f;
                }
                if (state != saberState) saberWeight = Mathf.Min(saberWeight, 0.35f); // troca sem estalo
                saberState = state;
                saberTime = Mathf.Min(move.from + elapsed * move.speed, move.to);
                target = 1f;
            }

            saberWeight = Mathf.MoveTowards(saberWeight, target, dt / (target > saberWeight ? 0.06f : 0.16f));
            if (saberState == null) return;
            saberState.enabled = saberWeight > 0.001f;
            saberState.weight = saberWeight;
            saberState.time = saberTime;
            saberState.speed = 0f;
            if (!saberState.enabled) saberState = null;
        }

        /// <summary>
        /// Direção da lâmina na pose da animação (cabo entre as mãos). weight = quanto da animação do sabre está
        /// valendo agora (0 = poses feitas por código).
        /// </summary>
        private float SaberClipBlade(Vector3 up, Vector3 forward, out Vector3 blade)
        {
            blade = lastSaberBlade;
            float w = saberState != null ? saberWeight : 0f;
            if (w <= 0.001f || rHand == null || lHand == null) return 0f;

            if (saberCalibrated)
            {
                blade = rHand.rotation * saberLocalBlade; // preso na mão
                lastSaberBlade = blade;
                return w;
            }

            Vector3 handle = rHand.position - lHand.position;
            if (handle.sqrMagnitude > 0.0016f)
            {
                Vector3 dir = handle.normalized * (saberRightHandOnTop ? 1f : -1f);
                // Confere uma vez por golpe, já com a animação valendo: no começo a lâmina aponta para cima/frente.
                if (!saberSignChecked && w > 0.85f)
                {
                    saberSignChecked = true;
                    saberSign = Vector3.Dot(dir, (up + forward * 0.5f).normalized) >= -0.15f ? 1f : -1f;
                }
                blade = dir * saberSign;
                lastSaberBlade = blade;
            }
            return w;
        }
    }
}
