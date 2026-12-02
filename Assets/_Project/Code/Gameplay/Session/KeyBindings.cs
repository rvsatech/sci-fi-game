using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Rogue.Gameplay
{
    /// <summary>
    /// Teclas do jogo (trocáveis nas Configurações → Controles). Cada ação tem um id, um nome em português e a tecla
    /// padrão; a escolhida fica salva (PlayerPrefs). O PlayerInputReader lê daqui e se atualiza quando muda.
    /// </summary>
    public static class KeyBindings
    {
        public readonly struct Entry
        {
            public readonly string Id;
            public readonly string Label;
            public readonly string Group;
            public readonly string DefaultPath;

            public Entry(string id, string label, string group, string defaultPath)
            {
                Id = id; Label = label; Group = group; DefaultPath = defaultPath;
            }
        }

        public static readonly Entry[] All =
        {
            new Entry("MoveUp", "Andar para frente", "MOVIMENTO", "<Keyboard>/w"),
            new Entry("MoveDown", "Andar para trás", "MOVIMENTO", "<Keyboard>/s"),
            new Entry("MoveLeft", "Andar para a esquerda", "MOVIMENTO", "<Keyboard>/a"),
            new Entry("MoveRight", "Andar para a direita", "MOVIMENTO", "<Keyboard>/d"),
            new Entry("Jump", "Pular / subir beirada", "MOVIMENTO", "<Keyboard>/space"),
            new Entry("Crouch", "Agachar", "MOVIMENTO", "<Keyboard>/leftCtrl"),
            new Entry("Slide", "Slide", "MOVIMENTO", "<Keyboard>/c"),
            new Entry("Roll", "Cambalhota (+ Espaço: parede)", "MOVIMENTO", "<Keyboard>/leftShift"),
            new Entry("QuietWalk", "Andar em silêncio", "MOVIMENTO", "<Keyboard>/x"),
            new Entry("Fire", "Atirar / golpear", "COMBATE", "<Mouse>/leftButton"),
            new Entry("Aim", "Mirar / defender", "COMBATE", "<Mouse>/rightButton"),
            new Entry("Reload", "Recarregar", "COMBATE", "<Keyboard>/r"),
            new Entry("Weapon1", "Arma primária", "COMBATE", "<Keyboard>/1"),
            new Entry("Weapon2", "Arma secundária", "COMBATE", "<Keyboard>/2"),
            new Entry("Weapon3", "Sabre de luz", "COMBATE", "<Keyboard>/3"),
            new Entry("QuickSwitch", "Troca rápida", "COMBATE", "<Keyboard>/q"),
            new Entry("Medkit", "Kit médico", "EQUIPAMENTO", "<Keyboard>/4"),
            new Entry("IceWall", "Mina de impulso (E de novo: explode)", "EQUIPAMENTO", "<Keyboard>/e"),
            new Entry("Gadget", "Gadget (granada...)", "EQUIPAMENTO", "<Keyboard>/g"),
            new Entry("Inventory", "Inventário", "EQUIPAMENTO", "<Keyboard>/b"),
            new Entry("Interact", "Interagir", "EQUIPAMENTO", "<Keyboard>/f"),
        };

        private const string Prefix = "rogue.tecla.";

        /// <summary>Alguma tecla mudou (o PlayerInputReader se atualiza).</summary>
        public static event Action Changed;

        public static string Path(string id)
        {
            string fallback = Default(id);
            return PlayerPrefs.GetString(Prefix + id, fallback);
        }

        public static string Default(string id)
        {
            foreach (Entry e in All) if (e.Id == id) return e.DefaultPath;
            return "";
        }

        public static void Set(string id, string path)
        {
            // A mesma tecla não fica em duas ações: a outra recebe a tecla antiga desta (troca).
            string previous = Path(id);
            foreach (Entry e in All)
            {
                if (e.Id != id && Path(e.Id) == path) PlayerPrefs.SetString(Prefix + e.Id, previous);
            }
            PlayerPrefs.SetString(Prefix + id, path);
            PlayerPrefs.Save();
            Changed?.Invoke();
        }

        public static void ResetAll()
        {
            foreach (Entry e in All) PlayerPrefs.DeleteKey(Prefix + e.Id);
            PlayerPrefs.Save();
            Changed?.Invoke();
        }

        /// <summary>Nome da tecla para mostrar ("E", "Shift Esquerdo", "Botão Esquerdo").</summary>
        public static string Display(string path)
        {
            if (string.IsNullOrEmpty(path)) return "—";
            string text = InputControlPath.ToHumanReadableString(path, InputControlPath.HumanReadableStringOptions.OmitDevice);
            text = text.Replace("Left Button", "Botão Esq.").Replace("Right Button", "Botão Dir.")
                .Replace("Middle Button", "Botão Meio").Replace("Left Shift", "Shift").Replace("Right Shift", "Shift Dir.")
                .Replace("Left Control", "Ctrl").Replace("Right Control", "Ctrl Dir.").Replace("Left Alt", "Alt")
                .Replace("Space", "Espaço").Replace("Escape", "Esc");
            return text.ToUpperInvariant();
        }

        public static string DisplayId(string id) => Display(Path(id));

        /// <summary>Nome do arquivo de ícone da tecla (Kenney Input Prompts), ex.: keyboard_e, mouse_left.</summary>
        public static string IconName(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            int slash = path.LastIndexOf('/');
            string control = (slash >= 0 ? path.Substring(slash + 1) : path).ToLowerInvariant();
            if (path.StartsWith("<Mouse>"))
                return control == "leftbutton" ? "mouse_left" : control == "rightbutton" ? "mouse_right"
                    : control == "middlebutton" ? "mouse_scroll" : control == "backbutton" ? "mouse_side_back"
                    : control == "forwardbutton" ? "mouse_side_forward" : "mouse";
            control = control.Replace("left", "").Replace("right", "");
            switch (control)
            {
                case "control": return "keyboard_ctrl";
                case "escape": return "keyboard_escape";
                case "backquote": return "keyboard_tilde";
                case "enter": return "keyboard_enter";
                case "uparrow": return "keyboard_arrow_up";
                case "downarrow": return "keyboard_arrow_down";
                case "arrow": return "keyboard_arrow_left";
                case "capslock": return "keyboard_capslock";
                default: return "keyboard_" + control;
            }
        }
    }
}
