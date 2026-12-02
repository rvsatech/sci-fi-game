# sci-fi-game — notas para o Claude

## O jogo
- TPS (3ª pessoa) 3v3 em mapa pequeno, partidas curtas estilo Brawl Stars. Humanos vs IAs (sem vilão claro).
- Visual anime leve (toon + contorno), personagens humanos e androides, NÃO com aparência asiática.
- Modo principal (até o 1º teste jogável confirmar): **Núcleo**.
- Plano completo: https://claude.ai/artifact/C9mysAb2fnSMSTKkfr3xWq

## Regras
- Só ferramentas e assets grátis, com licença que permite vender na Steam; leve.
- O repositório é público: assets da Asset Store (EULA) NÃO vão para o git — ficam no .gitignore (ex.: `Assets/JMO Assets/` do Cartoon FX).
- Assets CC0 (Quaternius, KayKit, Kenney) podem ir para o git, em `Assets/ThirdParty/`.
- Usuário responde/lê em pt-BR; comandos git no formato Git Bash, explicando cada parte.
- Commit/push só quando o usuário pedir.

## Técnico
- Unity 6000.6.10f1, URP 17.6, só Input System novo (`Keyboard.current`, `Mouse.current`).
- Código nosso em `Assets/_Project/` (asmdefs `SciFi.Runtime` e `SciFi.Editor`). Gerados em `Assets/_Project/Generated/`.
- Shader de anime próprio: `SciFi/Toon` (degrau de sombra, rim, emissão, contorno por casca invertida).
- Personagens Quaternius UBC + animações UAL como Humanoid; animação no lugar (root motion desligado), o código move.
- Menus: **Sci-Fi → 1. Configurar assets importados** (materiais, Humanoid, Animator) e **Sci-Fi → 2. Montar cena de teste visual** (`Scenes/TesteVisual.unity`).

## Controles do teste (CP1)
- WASD · Espaço pulo · Shift cambalhota (Shift + Espaço perto da parede = correr na parede) · C (correndo) slide · Ctrl agacha · botão direito mira · esquerdo atira
- 1-4/rodinha troca arma (pistola, submetralhadora, fuzil, escopeta — Kenney Blaster Kit) · E mina de impulso (E de novo explode, sem dano, arremessa) · T troca roupa
- Roupas: texturas geradas em `Assets/_Project/Art/Characters` (traje colado sobre o corpo da Quaternius; cabeça original).

## Mecânica (vinda do protótipo rogue-agents-mecanic)
- Código do protótipo copiado para `Assets/_Project/Code/{Core,Gameplay,GameModes,Platform,UI,DebugTools,EditorTools}`
  (namespaces `Rogue.*`), com Config, Audio e Art/Characters. Mesmas regras/spec do CLAUDE.md do protótipo.
- **Wall run desligado** (`MovementConfig.wallRunEnabled = false`), a pedido do dono.
- Menu **Sci-Fi → 3. Montar arena com a mecânica completa** = jogador/câmera/armas/bots do protótipo na arena sci-fi
  (cena `Scenes/Arena_SciFi.unity`). Materiais do montador antigo adaptados ao URP.
- Personagens do protótipo (Vulto, Brasa...) só como provisório: os humanos virão do VRoid (UniVRM) e os robôs do
  Animated Mech Pack (Quaternius, CC0). Plano: retarget de pose (HumanPoseHandler) do manequim para o modelo novo.
- O código `SciFi.*` antigo (PlayerController, BlasterShooter...) é do teste de visual e vai sair.

## Checkpoints
- CP0 plano ✔ · CP1 teste de visual (em andamento) · CP2 movimento+tiro bom · CP3 modo Núcleo offline com bots · CP4 rede · CP5 Steam.
