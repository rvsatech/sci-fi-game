using SciFi.Combat;
using SciFi.Player;
using UnityEngine;

namespace SciFi.UI
{
    /// <summary>Mira no centro, arma atual, estado do movimento e lista de controles (só para o teste).</summary>
    public class LookTestHud : MonoBehaviour
    {
        private GUIStyle crosshair;
        private GUIStyle help;
        private GUIStyle big;
        private BlasterShooter shooter;
        private PlayerController player;

        private void Start()
        {
            shooter = FindAnyObjectByType<BlasterShooter>();
            player = FindAnyObjectByType<PlayerController>();
        }

        private void OnGUI()
        {
            if (crosshair == null)
            {
                crosshair = new GUIStyle(GUI.skin.label) { fontSize = 22, alignment = TextAnchor.MiddleCenter };
                crosshair.normal.textColor = Color.white;
                help = new GUIStyle(GUI.skin.label) { fontSize = 14 };
                help.normal.textColor = new Color(1f, 1f, 1f, 0.85f);
                big = new GUIStyle(GUI.skin.label) { fontSize = 22, fontStyle = FontStyle.Bold, alignment = TextAnchor.LowerRight };
                big.normal.textColor = Color.white;
            }

            GUI.Label(new Rect(Screen.width * 0.5f - 15f, Screen.height * 0.5f - 15f, 30f, 30f), "+", crosshair);

            if (shooter != null && shooter.Current != null)
            {
                string list = "";
                for (int i = 0; i < shooter.Weapons.Count; i++)
                    list += (i == shooter.CurrentIndex ? "▶ " : "   ") + (i + 1) + " " + shooter.Weapons[i].name + "\n";
                GUI.Label(new Rect(Screen.width - 330f, Screen.height - 150f, 310f, 130f), list, big);
            }

            string state = player == null ? "" : player.IsRolling ? "CAMBALHOTA" : player.IsSliding ? "SLIDE"
                : player.IsCrouching ? "AGACHADO" : "";
            GUI.Label(new Rect(16f, 16f, 400f, 30f), state, big);

            GUI.Label(new Rect(16f, Screen.height - 82f, 1200f, 76f),
                "Clique para prender o mouse · Esc solta\n" +
                "WASD anda · Espaço pula · Alt cambalhota · C (correndo) slide · Shift agacha\n" +
                "Botão direito mira · esquerdo atira · 1-4/rodinha troca arma · E explosão · T troca roupa", help);
        }
    }
}
