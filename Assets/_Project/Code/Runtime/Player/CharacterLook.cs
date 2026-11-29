using UnityEngine;

namespace SciFi.Player
{
    /// <summary>Troca a roupa (material do corpo) com a tecla T. Só para o teste de visual.</summary>
    public class CharacterLook : MonoBehaviour
    {
        [SerializeField] private Renderer body;
        [Tooltip("Índice do material do corpo dentro do Renderer.")]
        [SerializeField] private int materialIndex;
        [SerializeField] private Material[] outfits;
        [SerializeField] private bool listenToKey = true;
        private int current;

        private void Update()
        {
            var keyboard = UnityEngine.InputSystem.Keyboard.current;
            if (!listenToKey || keyboard == null || !keyboard.tKey.wasPressedThisFrame) return;
            if (body == null || outfits == null || outfits.Length == 0) return;
            current = (current + 1) % outfits.Length;
            Material[] materials = body.sharedMaterials;
            if (materialIndex < materials.Length) materials[materialIndex] = outfits[current];
            body.sharedMaterials = materials;
        }
    }
}
