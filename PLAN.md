# DW2 UI Themes: plano e status

Uso em [README.md](README.md); tudo o que sabemos do jogo em [FINDINGS.md](FINDINGS.md).

Atualizado em 2026-11-25.

## Status

| Fase | Estado |
|---|---|
| 0. Projeto (csproj, carga pelo loader e pelo launcher, `install.ps1`) | feito |
| 1. Diagnóstico (dumps dos 7 esquemas, cores de teste, troca ao vivo) | feito |
| 2. Temas (formato JSON, 5 temas, launcher, atalhos, mensagem na tela) | feito |
| 3. Cores personalizadas | substituída pelo editor (`tools\theme-editor.html`) |
| 4. Troca ao vivo completa, tooltips, janela do objeto selecionado | feito e testado no jogo, com uma limitação aceita (abaixo) |
| Limpeza antes de publicar (0.3.0) | feito |
| 5. Publicação | feito: Workshop (`3845713174`, com galeria) e GitHub (release 0.3.0) |

**Temas:** Amethyst, Basalt (criado no editor pelo usuário), Graphite, Obsidian e Synthwave.

### Confirmado no jogo

- Tema escolhido no launcher, aplicado desde a abertura, com botões, abas e seleção certos.
- Troca por `Ctrl+Alt+±`, com o nome na tela e `Ctrl+Alt+0`.
- Degradê dos painéis removido (`OverlayTintColor`).
- Tooltips de texto com o fundo do tema e opacos (`opaqueTooltips`).
- Tooltips da janela do objeto selecionado com o fundo do tema (`SelectionPanel.HotspotBackColor`).
- Pasta de temas relida a cada troca (JSON editado aparece sem reiniciar).
- Na 0.3.0 (2026-11-25), testado pelo usuário: troca ao vivo pelo atalho (`LiveRefresh`) com aba ativa, item selecionado e botões ligados seguindo o tema; **Off** voltando ao jogo original; hover de lista seguindo o tema. Nenhuma lentidão notada (sem medição numa partida grande).

### Limitações aceitas

- Painel do sistema embaixo ao centro e elementos do mapa (moldura de seleção, ícones, barra de população) não seguem o tema.

## Próximos passos

### Limpeza antes de publicar

- [x] Versão 0.3.0 (`UIThemes.csproj`, `mod.json`) e `UIThemes\changelog.txt`, que vai no pacote. (2026-11-25)
- [x] Tema padrão: Basalt (`settings.schema.json` e `Entry.ApplyOptions`). (2026-11-25)
- [x] Diagnóstico no pacote: flags e `DumpColors` ficam, porque são baratos e úteis para criadores de temas. As sondas continuam fora.
- [x] Log do `SetColorScheme` em uma linha; a pilha de chamadas só sai com `DumpColors` ligado. (2026-11-25)

### Fase 5: publicação

- [x] `dw2modlauncher.json` com `uid` novo, `author` (Leandro) e `releaseRepo` (`xupisco/dw2-uithemes`). (2026-11-25)
- [x] `dw2modlauncher.hooks.json`: **não é necessário**. Ele não lista os patches; registra conflitos revisados com outro mod. Nosso único alvo compartilhado é `DWGame.Update` com o Refreshed Galaxy View, e os dois só observam. Ver FINDINGS. (2026-11-25)
- [x] `description.bbcode` (em inglês, sem imagens ainda). (2026-11-25)
- [x] Imagem de preview: `UIThemes\preview.jpg` (2560×1440), gerada de `tools\thumbnail.html` com `tools\build-thumbnail.ps1`. Mostra os 5 temas em mini painéis com as cores reais. (2026-11-25)
- [x] `mod.json` com `previewImage`, `descriptionFile` e `shortDescription`, como os mods do Refreshed, e `preview.jpg` no pacote. É daí que o launcher tira a imagem e o texto da lista. (2026-11-25)
- [x] Capturas no jogo: Basalt, Graphite e Obsidian na mesma cena, preparadas em `workshop\` (3 JPG e `compare.jpg`) com `tools\build-screenshots.ps1`. Vão para a galeria da Workshop depois de publicar. (2026-11-25)
- [ ] Opcional: capturas de Amethyst e Synthwave, os temas mais coloridos.
- [x] Testado com todos os mods Refreshed ativos (log do launcher de 2026-11-25), sem problemas relatados.
- [x] Editor vai no pacote como `theme-editor.html`. (2026-11-25)
- [x] Editor traduzido para inglês (`tools\theme-editor.template.html`), conferido no navegador. (2026-11-25)
- [x] Repositório `xupisco/dw2-uithemes` (público, branch `master`), primeiro push em 2026-11-25. As capturas originais `ss_*.png` ficam fora (`.gitignore`).
- [x] Publicado na Workshop pelo launcher: id `3845713174` (https://steamcommunity.com/sharedfiles/filedetails/?id=3845713174). O launcher gravou o `workshopId` no `mod.json` e trocou o `author` do `dw2modlauncher.json` para `xupisco` (nome de autor nas configurações dele); os dois foram trazidos para o repositório. (2026-11-25)
- [x] Imagens de `workshop\` na galeria da página, pelo usuário. (2026-11-25)
- [x] Primeira release no GitHub: `DW2UIThemes-v0.3.0`, com zip, sha256, manifesto e preview no formato do Refreshed, gerados por `tools\build-release.ps1`. (2026-11-25)
- [ ] Conferir se o launcher enxerga a release (atualização ou instalação pelo GitHub).
- [x] Licença MIT (`LICENSE`). (2026-11-25)

### Próxima versão (em andamento, 2026-11-25)

- [x] Divisórias de cima e de baixo à direita e contorno das sub-abas com chaves próprias (`Overrides`, `Outlines`), nos temas e no editor.
- [x] `borders.flag` para mapear bordas.
- [x] Degradê lateral da janela do objeto selecionado: textura pintada de branco fixo, agora com o `OverlayTintColor` do tema. Era a última limitação aceita da janela. (2026-11-25)
- [x] Postfix do `SetColorScheme` com `Priority.Last` (conflito com o Settings Keeper).
- [x] Conferido no jogo: divisórias, contorno e troca de temas pelo atalho com o Settings Keeper sem perder cores. (2026-11-25)
- [x] Editor no GitHub Pages (https://xupisco.github.io/dw2-uithemes/, de `docs\` na `master`), formulário de issue "New theme" (rótulo `theme`, pede aceite da licença MIT) e botão "Share on GitHub" no editor. (2026-11-25)
- [x] Descrição da Workshop com o link do editor online (subiu na 0.4.0).
- [x] 0.4.0 publicada na Workshop (pelo launcher) e no GitHub (`DW2UIThemes-v0.4.0`, com `workshopId` no manifesto). (2026-11-25)

### 0.5.0 (publicada, 2026-11-25)

- [x] Linha embaixo do título dos painéis de seção (`SectionHeaderPanel.TitleLineColor`, o jogo usa `ForeColorDark`) e moldura das tabelas em caixa (`TableFrameColor`, cinza fixo do jogo, troca global). Conferido no jogo com o Basalt (recursos e janela de relações). (2026-11-25)
- [x] Chave geral `Borders`: preenche as 9 chaves de borda que o tema não define, com alfa como opacidade. Editor com "auto (= Borders)". Basalt, Obsidian, Graphite e Synthwave passaram a usá-la. Ideia do usuário. (2026-11-25)
- [ ] Conferir o Graphite (linha e moldura em `#8C97A6` opaco podem ficar fortes).
- [x] Versão 0.5.0 e release no GitHub (`DW2UIThemes-v0.5.0`). (2026-11-25)
- [x] 0.5.0 publicada na Workshop pelo launcher (o `mod.json` não mudou). (2026-11-25)

### 0.6.0 (2026-11-29)

- [x] Moldura da janela do objeto selecionado com o tema: `SelectionPanel.FrameColor` (o jogo usa `MidColor`), também preenchida pelo `Borders`. No editor e na documentação. (2026-11-29)
- [x] Window Fit dentro do UI Themes (`Fit.cs`, `WindowTitle.cs`, `MuteOnBlur.cs`): redimensionamento sempre ligado; setting `WindowTitle` (Off, Dark, Theme; padrão Theme, com `HeaderBackColor`/`HeaderForeColor` no Windows 11; com o tema Off fica Dark, escolha do usuário, porque as cores do jogo davam #080808 com texto laranja); setting `MuteWhenUnfocused` (padrão desligado) e `Ctrl+Alt+S` para alternar na sessão. Pedido do usuário: um mod só. (2026-11-29)
- [x] Conferido no jogo: moldura, título (Theme, troca de tema, Off escuro), mute sem foco e `Ctrl+Alt+S`. O mute falhava às vezes (classe `MMDeviceEnumerator` de outro assembly, ver FINDINGS); corrigido no UI Themes e no Overview. Window Fit apagado (pasta do repositório, mod e logs no jogo). (2026-11-29)
- [x] `Ctrl+Alt+M` não chegava ao jogo: outro programa do PC tem esse atalho global (`RegisterHotKey` recusou com erro 1409). Trocado por `Ctrl+Alt+S` (livre). (2026-11-29)
- [x] Pan do mapa sem perder a seleção (`MapPan.cs`, setting `KeepSelectionOnPan`, padrão ligado) e botões 4/5 do mouse no histórico da janela do objeto selecionado (`SelectionHistory.cs`). Mapeado com a sonda `clicks.flag` (`ClickProbe.cs`). Pedido do usuário; conferido no jogo. (2026-11-29)
- [x] Versão 0.6.0 (csproj, mod.json, changelog) e release no GitHub (`DW2UIThemes-v0.6.0`). (2026-11-29)
- [x] 0.6.0 publicada na Workshop pelo launcher (o `mod.json` não mudou). (2026-11-29)

### 0.6.1 (2026-11-29)

- [x] Linha do painel do sistema até o mapa apontava errado na visão da galáxia (bug do jogo, não do resize): `CalloutFix.cs` usa a origem e o divisor da cena Galaxy enquanto a linha desenha, sempre ligado. Mapeado com a sonda `callouts.flag` (`CalloutProbe.cs`); ver FINDINGS. Conferido no jogo pelo usuário. (2026-11-29)
- [x] Changelog, README e texto da Workshop (em inglês, 7604 caracteres) com a correção da linha e o painel do sistema que não troca. (2026-11-29)
- [x] Versão 0.6.1 (csproj, mod.json, changelog) e install (DLL 0.6.1.0). (2026-11-29)
- [x] Push e release no GitHub (`DW2UIThemes-v0.6.1`). (2026-11-29)
- [x] 0.6.1 publicada na Workshop pelo launcher (manifestos instalados iguais aos do repositório). (2026-11-29)
- [-] Naves de um grupo aberto do painel do sistema saindo pela borda: causa achada (regiões montadas para uma posição antiga do painel, ver FINDINGS), correção deixada de lado pelo usuário. (2026-11-29)
- [x] Ideia do usuário: com o mouse em cima do painel aberto de um sistema no mapa, o sistema de baixo não deveria abrir. `HoverHold.cs` mantém o sistema em hover enquanto o mouse está no painel aberto (região do jogo ou painel do Refreshed Galaxy and Overlays), sempre ligado. Mapeado com a sonda `hover.flag` (`HoverProbe.cs`); ver FINDINGS. Conferido no jogo pelo usuário. (2026-11-29)
- [ ] Opcional: ver sem o Refreshed se o jogo puro também troca (decide se vale avisar o autor do Refreshed).

### 0.7.0 (2026-11-30)

- [x] Settings Keeper 1.0.56 tirava botões e bordas do tema (postfix de `SetColorScheme` com prioridade 0, igual à nossa) e repintava o menu principal. Postfix do tema em `Priority.Last - 1000` e `MenuButtons.cs`. Conferido no jogo. (2026-11-30)
- [x] `HoverHold`: com o Refreshed, só segura o sistema enquanto o painel dele é desenhado (o clique ia para um painel já fechado). Conferido no jogo. (2026-11-30)
- [x] Setting **Panel opacity** (0 a 1, mesma regra em todo lugar): preview, painéis com alvo abaixo de 1 (líder em hover), seções do menu, fundos (inclusive `HoverInfoBackColor`), degradê dos painéis grandes, faixas da janela do objeto selecionado. Mapeado com as sondas `opacity.flag`, `paneldraw.flag` e `drawall.flag`. Conferido no jogo. Pedido do usuário. (2026-11-30)
- [x] Setting **Font**: Barlow, Fira Sans, Lato, Rajdhani, Titillium Web (Google Fonts, OFL, em `UIThemes\fonts` com os `OFL.txt`) ou arquivo próprio. Conferido no jogo com Segoe UI e Lato (escolha do usuário). Pedido do usuário. (2026-11-30)
- [x] README, changelog e texto da Workshop (7540 caracteres; saiu o "NEW IN 0.6.1"). Versão 0.7.0 (csproj, mod.json, changelog). (2026-11-30)
- [x] Push e release no GitHub (`DW2UIThemes-v0.7.0`, zip de 1853 KB com as fontes). (2026-11-30)
- [x] Install da 0.7.0 (DLL 0.7.0.0). (2026-11-30)
- [x] 0.7.0 não foi para a Workshop: a 0.7.1 saiu antes.

### 0.7.1 (2026-11-30)

- [x] Linhas da lista de mensagens (All Messages) seguem a Panel opacity (`CollapsiblePanelList`). Conferido no jogo. Achado do usuário. (2026-11-30)
- [x] Sonda de desenho intercepta também os `DrawingHelper.Fill*` (ver FINDINGS, inlining). (2026-11-30)
- [x] Changelog, README e texto da Workshop ("NEW IN 0.7"). Versão 0.7.1 (csproj, mod.json, changelog). (2026-11-30)
- [x] Push e release no GitHub (`DW2UIThemes-v0.7.1`). (2026-11-30)
- [x] Install da 0.7.1 (DLL 0.7.1.0). (2026-11-30)
- [x] 0.7.1 publicada na Workshop pelo launcher (manifestos instalados iguais aos do repositório). (2026-11-30)
- [ ] Opcional: ver com cada fonte se algum texto estoura colunas estreitas.

### 0.7.2 (2026-11-30)

- [x] Rótulos dos Game Settings escondidos com Panel opacity: o reforço das faixas escuras valia para toda `CollapsiblePanelList`; agora só para a lista de mensagens e a janela do objeto selecionado. **confirmado** no jogo. (2026-11-30)
- [x] Sonda `drawall.flag` pula o método que não consegue interceptar (`DrawingHelper.Fill(CommandList, Texture, TColor)`, genérico) em vez de não iniciar. (2026-11-30)
- [x] Versão 0.7.2 (csproj, mod.json, changelog, README). (2026-11-30)
- [x] Install da 0.7.2 (DLL 0.7.2.0). (2026-11-30)
- [x] Push e release no GitHub (`DW2UIThemes-v0.7.2`). (2026-11-30)
- [x] 0.7.2 publicada na Workshop pelo launcher (manifestos instalados iguais aos do repositório). (2026-11-30)

### 0.7.3 (2026-11-30)

- [x] Só para sair assinada (assinatura do launcher, chave `a1431ffd…`); nada mudou no mod. Versão, install (DLL 0.7.3.0), push e **publicada na Workshop**; o launcher não mudou o conteúdo dos manifestos. (2026-11-30)
- [x] Sem release no GitHub: o diálogo de publicar não ofereceu a opção. Decisão (Leandro): publicar só na Workshop. O `releaseRepo` saiu do `dw2modlauncher.json` (vai na próxima versão; a 0.7.3 instalada e publicada ainda o tem, e as releases do GitHub param na 0.7.2, mais velha que a da Workshop). (2026-11-30)

### 0.7.4 (2026-12-01)

- [x] Painel do líder não pisca mais com Panel opacity, e fica sólido também no hover (o alvo é levantado em `SetTargetOpacity` e no `OnUpdate`, uma vez só). Versão, install (DLL 0.7.4.0), push e **publicada na Workshop**, assinada, só na Steam. (2026-12-01)
- [x] O launcher gravou o primeiro `dw2modlauncher.hooks.json` do mod: uma claim com o Refreshed Ground Units v2 em `SpriteBatch.DrawSprite` (os dois prefixos `ref Color4` do Outlines/BorderSurvey e deles), marcada como compatível pelo Leandro ao publicar. Trazido para `UIThemes\`, junto com o `dw2modlauncher.json` (só a quebra de linha no fim). (2026-12-01)
- [x] Tentativa de um tamanho de interface entre Normal e Large (postfixes em `GetScalingSizeFactor`, `GetFontSizesForScaling`, `SetScalingCore`): a barra do menu principal ficou mais estreita que os botões e cortou o "Civil". Desistido a pedido do Leandro e revertido sem commit. (2026-12-01)

### 0.8.0 (2026-12-02)

- [x] Zoom suave na roda (`SmoothZoom`, Ctrl+Alt+W), destravar a vista ao arrastar ou com as teclas de mover (`ViewUnlock`), Ctrl+Alt+H para a sombra do texto (`TextShadow`). Versão, install (DLL 0.8.0.0), push e **publicada na Workshop**, assinada, só na Steam; manifestos instalados iguais aos do repositório. (2026-12-02)
- [x] O launcher não gravou claims novas ao publicar a 0.8.0 (só lista as sobreposições de uma versão que já rodou), embora o `TextShadow` se sobreponha ao Settings Keeper (ListUnderConstruction, ResearchScreenTweaks, DropDownArrowInset) e ao Refreshed Galaxy View nos métodos de texto do `DrawingHelper`. Depois de jogar com a 0.8.0, as 10 com o Settings Keeper 1.0.60 foram marcadas e salvas (2026-12-02) e o `hooks.json` voltou para `UIThemes`; o launcher não republica sem versão nova, então vão na próxima versão.

### 0.8.1 (2026-12-03)

- [x] Versão, install (DLL 0.8.1.0), push e **publicada na Workshop**, assinada, só na Steam, junto com o Overview 0.9.0-beta e o pt-BR 0.1.6; manifestos e `hooks.json` instalados iguais aos do repositório. Levou as claims com o Settings Keeper 1.0.60 salvas depois da 0.8.0. (2026-12-03)
- [ ] Ícones do grupo aberto no painel do sistema dentro do painel (`SummaryIcons.cs`), sempre ligado. Publicado; falta ver no jogo quando o bug aparecer (às vezes) e conferir o log. Ver FINDINGS.
- [ ] Sonda `elevation.flag` (`ElevationProbe.cs`) vai junto; destravar a inclinação da câmera ficou adiado.

### 0.8.2 (2026-12-04)

- [x] Paleta de tema (nove cores e dois ajustes), Basalt feito de paleta, `SelectionPanel.RowsBackColor`, editor refeito em volta da paleta (`tools\theme-editor.html` e `docs\index.html`, os mesmos nomes do antigo), Disable fade animations, fundos de painel que guardavam cópia da cor (o painel de economia) seguindo o tema, temas pessoais em `<jogo>\data\Themes\DW2UIThemes` com UI theme Custom, crash da fonte com Ctrl + arrastar. Versão, install (DLL 0.8.2.0), jogada uma vez, push e **publicada na Workshop**, assinada, só na Steam, junto com o pt-BR 0.1.8; manifestos e `hooks.json` instalados iguais aos do repositório (o launcher não gravou claims novas). (2026-12-04)
- [ ] O tema Minimal do Leandro fica só local (pasta pessoal) por enquanto.
- [ ] Ideias anotadas, não pedidas: `FaintBorderColor` usar o alpha da `border` (hoje `80` fixo); chave para a moldura vermelha fixa `#F00A0A` do grupo de localização no painel do personagem. O degradê dos botões ficou de lado (ver FINDINGS).

### 0.9.0 (2026-12-15)

- [x] Painel ao lado da lista de diplomacia com a cor do dono no topo (`PanelOpacity.OwnerTint`); a 0.8.2 pintava todos de quase preto. Achado do Leandro, aprovado no jogo com os Rafa. Versão 0.9.0 (csproj, mod.json, changelog, README). (2026-12-15)
- [ ] Ver no jogo um segundo império colorido e uma colônia independente.
- [x] Install (DLL 0.9.0.0), jogada uma vez, push e **publicada na Workshop**, assinada, só na Steam. O launcher renovou no `hooks.json` a claim com o Settings Keeper em `DrawStringDropShadow` (ele ganhou um prefixo que muda a posição do texto; o nosso só muda a cor da sombra), trazido para `UIThemes`; os outros manifestos ficaram iguais. (2026-12-15)

### 0.10.0 (2026-12-18)

- [x] Pirata Solitário: os dois contornos em volta dos botões da nave (baixo direito), desenhados pelo próprio `UserInterfaceController.DrawPostScene` em `LightColor`, seguem a borda do tema (`ShipStatusPanel.FrameColor`, vem de `Borders`). A sonda de região guarda até 10 chamadas. Achado do Leandro, aprovado no jogo. Install (DLL 0.10.0.0), push e **publicada na Workshop**, assinada, só na Steam, junto com o pt-BR 0.3.0; manifestos e `hooks.json` instalados iguais aos do repositório. (2026-12-18)
- [ ] Fora do mod, anotado: a tooltip da nave do Pirata Solitário sai sem fundo (retângulo com altura negativa) também sem mods, bug do jogo; o ícone descentralizado na barra de cima é do DW2R Galaxy View (`HotkeySymbolsFeature`).

### 0.11.0 (2026-12-21)

- [x] Janela do Refreshed Comms móvel e redimensionável (`CommsWindow.cs`, opção `MovableCommsWindow`, desligada por padrão): arrastar o botão move, borda de cima ou da direita redimensiona, clique direito devolve; só some atrás de uma lista do menu do império quando sobrepõe; a dica da nave abre para a esquerda quando sairia da tela; sem o Comms nada é patchado. Pedido ao autor do Comms na issue salemonz/DW2-Refreshed#2. Descrição encurtada para caber (7.942 caracteres).
- [x] Dica da linha do Comms fora da tela com o Comms 0.6.3+ (corrigido, confirmado no jogo em 2026-12-22): `DrawTip` passou a
  escolher o lado (`CommsPanel.OnRight ? esquerda : direita`), e um dos caminhos da escolha pulava direto para o `stloc`, por
  fora do `TipLeft`, embora o log dissesse que o ajuste entrou. O rótulo do `stloc` agora vai para o começo do ajuste, e
  `TipSide` troca de lado nos dois sentidos.
- [x] Janela móvel com a posição "Direita" do Comms (0.6.3+; confirmado no jogo em 2026-12-22): lá ele usa `RightAnchor`, com a
  janela crescendo para a esquerda, e `ShareColumn` recalcula a altura a cada quadro para deixar lugar aos avisos. Alça na
  borda esquerda, lugar salvo à parte (`comms-window-right.json`); com tamanho próprio ou fora da coluna, `SharePrefix` assume
  e só limita os avisos quando a janela está embaixo deles.
- [x] Install (DLL 0.11.0.0), jogada uma vez pelo launcher (sessão sem montagem dupla, 26/26 bundles), push e **publicada na Workshop**, assinada, só na Steam, junto com o pt-BR 0.4.1. `mod.json`, `dw2modlauncher.json` e `hooks.json` instalados iguais aos do repositório.

### 0.13.0 (publicada, 2026-12-22)

- [x] Overlay panel size (2026-12-22).
- [x] Ship hover area (2026-12-22): aprovado no jogo, em 75%.
- [x] Zoom to Selected goes back (2026-12-22, opção `ZoomToSelectedReturns`, `ZoomReturn.cs`): a segunda apertada do atalho de aproximar volta a câmera. Regras e volta exata testadas na DLL do jogo; aprovado no jogo. Sem voo suave, de propósito: tentado e desfeito em 2026-12-02 (o voo do jogo não anda dentro de um sistema, e animar à mão viraria gambiarra).
- [x] Shift + roda dá zoom 2x mais rápido (2026-12-22, `SmoothZoom.ShiftFactor`), sem opção: o jogo ignorava o Shift ali. Aprovado no jogo (3x era demais).
- [x] Bordas do Refreshed Comms seguem o tema (2026-12-22): a janela e a linha das abas com `BorderColor`, as dicas com `HoverInfoBorderColor` (o Comms usa `FrameEdge`, #46505C fixo); a alça do canto só aparece com o mouse nela. Tema Off: como o Comms desenha. Testado na DLL 0.6.2, aprovado no jogo.
- [x] `description.bbcode` encurtada de 8348 para 6804 caracteres (limite da Workshop: 8000): sem a seção Settings, que repetia as opções.
- [x] Install (DLL 0.13.0.0), push, jogada uma vez e **publicada na Workshop**, assinada, só na Steam, junto com o pt-BR 0.6.0. `mod.json` e `dw2modlauncher.json` instalados iguais aos do repositório; no `hooks.json` entrou a claim com o Refreshed Galaxy and Overlays 1.0.28 em `GetItemAtScreenPoint` (o nosso roda depois e segue as regras dele de destroços), trazida de volta.

### 0.14.0 (publicada, 2026-12-22)

- [x] Zoom to Selected goes back, regras novas (2026-12-22, pedido do Leandro): ir de um objeto a outro guarda o primeiro, e a volta segue a nave que andou; mesmo objeto fora da tela leva a ele de novo sem trocar a vista guardada; as vistas formam uma pilha, um passo por apertada. Sequências testadas na DLL do jogo; falta conferir no jogo.
- [x] Install (DLL 0.14.0.0), push, jogada uma vez e **publicada na Workshop**, assinada, só na Steam, junto com o pt-BR 0.7.0 e a Cinematic Cam 0.1.0. Manifestos instalados iguais aos do repositório.

### 0.12.0 (2026-12-21)

- [x] Tamanho do texto da janela do Refreshed Comms (opção `CommsTextSize`: igual ao jogo, Medium, Large, Extra large) e a janela atrás dos painéis do jogo (`Layer` 0,2, botão 0,3; medido com a sonda `layers.flag`, ver FINDINGS). Aprovado no jogo.
- [x] Install (DLL 0.12.0.0), push e **publicada na Workshop**, assinada, só na Steam, junto com o pt-BR 0.5.0 e o Overview 0.12.0-beta. `mod.json`, `dw2modlauncher.json` e `hooks.json` instalados iguais aos do repositório.

## Perguntas em aberto

- Como o launcher encontra a classe `Entry`? (Funciona, mas não sabemos a regra.)
- O `enum` do launcher aceita uma lista gerada na hora? Respondido na 0.8.2 de outro jeito: reescrever o schema quebraria a assinatura (o launcher guarda o hash de cada arquivo), então o tema próprio entra por UI theme Custom + Custom theme, lido da pasta pessoal.
- Quanto custa o `LiveRefresh` por quadro numa partida grande?

## Decisões

- **2026-11-24:** sem "esquema base" nos temas. O tema vai por cima do esquema escolhido e define os 24 campos do esquema, para ficar igual com qualquer escolha e preservar o Colorblind.
- **2026-11-24:** atalhos com `Ctrl+Alt` e `+`, `-`, `0`, porque o jogo ignora modificadores nas F-keys.
- **2026-11-24:** cores personalizadas pelo editor HTML, em vez de sliders no launcher (o launcher não tem seletor de cor).
- **2026-11-24:** degradê lateral da janela do objeto selecionado fica como está. (Revisto em 2026-11-25: resolvido com o levantamento de bordas.)
- **2026-11-25:** Basalt é o tema padrão do launcher e do `options.json`.
- **2026-11-25:** `author` do `dw2modlauncher.json` fica `xupisco`, igual ao nome de autor nas configurações do launcher (que reescreve o campo a cada publicação).
