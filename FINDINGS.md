# Achados: cores da interface do Distant Worlds 2

O que sabemos sobre como o DW2 carrega mods e pinta a interface, levantado entre 2026-11-24 e 2026-11-25 com a instalação local, descompilação (ilspy), dumps em jogo e temas de sonda.

**Legenda de confiança:**
- **confirmado**: visto no jogo.
- **medido**: pixel de captura de tela ou valor no log.
- **provável**: deduzido, sem teste direto.

## Ambiente

| O quê | Onde / valor |
|---|---|
| Jogo | `D:\games\steam\steamapps\common\Distant Worlds 2` |
| Mods locais | `<jogo>\mods\<Nome>\`. A ordem de carga fica em `mods\mods.json`; o launcher mantém uma cópia por perfil (`mods.<perfil>.json`, perfil em `currentProfile.txt`) |
| Mods da Workshop | `D:\games\steam\steamapps\workshop\content\1531540\<id>` |
| Textos | `<jogo>\data\GameText.txt` |
| Log do nosso mod | `<jogo>\data\Logs\DW2UIThemes\DW2UIThemes.log` |
| Runtime | Stride, .NET 8 (`DistantWorlds2.Windows.runtimeconfig.json`) |
| Harmony | `0Harmony.dll` 2.3.3 na raiz do jogo |
| Assemblies | `DistantWorlds2.dll` (`DWGame`, `ScaledRenderer`), `DistantWorlds.Types.dll` (`ColorHelper`, `GameSettings`, `HoverTip`, `Galaxy`), `DistantWorlds.UI.dll` (`DWControl`, `DWButton`, `SelectionPanel`, `UserInterfaceController`), `Stride.Core.Mathematics.dll` (`Color`), `Stride.Input.dll`, `Stride.Engine.dll`, `Stride.Games.dll` |

### Código protegido

- O ilspy mostra os métodos do jogo vazios e marcados com `[MethodImpl(NoInlining)]`. O conteúdo real deve vir de `data\dat1..3` em tempo de execução.
- Nomes, campos, propriedades e assinaturas aparecem normalmente. Construtores estáticos aparecem com conteúdo (ex.: os valores padrão de `UserInterfaceController`).
- O Harmony funciona (prefix e postfix testados), e os getters não são inlined. **confirmado**
- Valores internos só dá para ler com o jogo rodando (dumps e log).

## Carregamento de mods

### Loader nativo do jogo

O `mod.json` aponta a DLL e a classe; o jogo cria a classe passando o `DWGame`:

```json
{ "name": "X", "displayName": "X", "mainModule": "X.dll", "mainClass": "X.Mod", "version": "1.0.0", "dependencies": [] }
```

```csharp
public class Mod { public Mod(DistantWorlds2.DWGame game) { } }
```

### DW2 Mod Launcher (lucky-wolf)

- O launcher carrega a DLL e chama `public static void InitWithOptions(string json)` (ou `Init()`) numa classe estática `Entry`.
- Ele chamou a nossa `Entry` mesmo com `mainModule` no `mod.json`, e o loader nativo não iniciou o mod uma segunda vez (temos uma proteção contra isso). **confirmado**
- Como o launcher encontra a `Entry` (convenção ou configuração) ainda não sabemos.
- O JSON de opções traz as chaves do `settings.schema.json` do mod, mais `Language`.
- Arquivos do mod que o launcher lê:
  - `dw2modlauncher.json`: `uid`, `author`, `releaseRepo`, `dependencies`.
  - `settings.schema.json`: grupos → `{key, type, label, description, default, options?, hidden?}`. Tipos: `bool`, `enum` (com `options`), `float`, `folder`. Não há seletor de cor.
  - `dw2modlauncher.hooks.json`: **não** é a lista de patches do mod. É `{"schema":1,"claims":[...]}`, e cada claim registra um alvo compartilhado com um mod parceiro (`target`, `partner`, `self`/`other` com `hash` e `facts`, `reviewed`, `note`): um conflito já revisado. Mods sem alvo em conflito não têm o arquivo. **confirmado** (Workshop `3838171190`, `3840104109`)
  - Na 1.0.52 o arquivo cresceu: `schema`, `modVersion`, `gameVersion`, `hooks` (o manifesto dos patches do próprio mod: `target`, `kind`, `effect`, `why`, `feature`, `setting`), `channels` e `claims`. Quem grava as `claims` é o próprio launcher: no diálogo de publicar, a seção **Compatible with** lista os hooks que se sobrepõem a outro mod, e o autor marca os que investigou. O aviso some enquanto nenhum dos dois patches mudar. **confirmado** (textos do launcher, `Languages\en.json`, e o arquivo do Refreshed Ground Units v2)
  - Para o jogador, o relatório de hooks tem "Acknowledge these overlaps", que só vale na máquina dele.
  - Sobreposição com o Refreshed Ground Units v2 (1.1.7), em `SpriteBatch.DrawSprite`: os dois são prefixos que mudam a cor. Revisada em 2026-11-26 e compatível. O nosso só mexe em texturas 1x1, nas bordas 44 px cinza #C0C0C0 com até 40% e no gradiente 1024x2 da SelectionPanel. O deles só mexe na arte colorida de tropas (`TroopTextures.IsColorArt`, dentro do desenho de tropas), e o outro prefixo deles só liga `FlipHorizontally` nos `effects`. As texturas não se cruzam, então a ordem não importa.
  - O `dw2modlauncher.json` também aceita `hooksCoordinatedWith` (`["Mod@versão"]`) e, nas dependências, `mod`, `uid`, `workshopId`, `required`, `loadAfter`, `steamLink`.
- O launcher grava os patches que observou em `%APPDATA%\DW2ModLauncher\hooks-observed.json` (`hooks[]`: `target` e `patches[]` com `owner`, `assembly`, `harmonyId`, `kind`, `effect` como `observes`/`changes-result`/`changes-args`/`skips-original`/`rewrites`). Serve para ver quem mais mexe num método. **confirmado**
  - Em 2026-11-25, com todos os Refreshed: só `DWGame.Update` é compartilhado (com DW2R-Galaxy-View), e todos os patches nele são `observes`.
- Status opcional por reflexão: `DW2ModLauncher.Loader.ModStatus` (`Register`, `SetLevel`, `Detail`, `Error`, `Installed`, `SetLog`).
- **Release no GitHub (formato do Refreshed):** tag `<id>-v<versão>` com `<tag>.zip` (pasta do mod dentro), `<tag>.zip.sha256`, `<tag>.manifest.json` (`schema`, `id`, `uid`, `name`, `kinds`, `version`, `tag`, `author`, `shortDescription`, `workshopId`, `minLauncherVersion`, `tags`, `dependencies`, `zip`, `size`, `sha256`, `publishedUtc`) e `<tag>.preview.jpg`. O `mod.json` deles tem `descriptionFile`, `shortDescription`, `previewImage` e `workshopId`. **confirmado** (`DW2R-Galaxy-View-v1.0.5`)
- **Publicar na Workshop pelo launcher:** ele usa o Steamworks.NET e precisa da `steam_api64.dll` de um SDK recente (com `SteamInternal_SteamAPI_Init`) na pasta do launcher. A 1.0.52 baixada em `D:\apps\` veio sem ela (`DllNotFoundException`). A do DW2 é antiga demais (SDK com `SteamUGC_v016`). Em 2026-11-25 copiamos a do Factorio (v10.87, `SteamUGC_v021`, assinada pela Valve). Para desfazer, é só apagar o arquivo. **confirmado**: a publicação funcionou sem reabrir o launcher (ele tenta carregar a DLL de novo a cada publicação).
- **Depois de publicar, o launcher grava na pasta instalada do mod:** `workshopId` (e `bundles: []`) no `mod.json`, e o `author` das configurações dele no `dw2modlauncher.json`. Esses arquivos precisam voltar para o repositório, senão o próximo `install.ps1` apaga o id. **confirmado**
- **Assinatura (launcher de 2026-11-30):** opcional e do launcher, não do mod. Settings → Signing your mods → Create
  key (ES256, chave na máquina, ligada à conta Steam) e "Sign my mods when I publish". Cada publicação (Steam e
  GitHub) grava `dw2modlauncher.sig.json` na pasta do mod (uid, author, versão, SHA-256 de cada arquivo, menos
  `changelog.txt`), e a release do GitHub ganha `signedBy` no manifesto. O mod só precisa do `uid` no
  `dw2modlauncher.json`. Publicar com a assinatura desligada e um `.sig.json` velho na pasta é recusado, por isso
  os `install.ps1` apagam o arquivo depois de copiar. Segundo a documentação, o launcher faz a release do GitHub
  sozinho (via `gh`, tag `<pasta>-v<versão>`); na prática, o diálogo de publicar da 0.7.3 não mostrou essa opção e
  só enviou para a Steam. Decisão (Leandro, 2026-11-30): publicar só na Workshop; o `releaseRepo` saiu do
  `dw2modlauncher.json` e as releases do GitHub pararam na 0.7.2. Fonte: README e
  `docs/plans/mod-signing.md` do repositório do launcher; cache local em `%LOCALAPPDATA%\DW2ModLauncher\SignatureChecks.json`.
- Referência de mod bem feito: Refreshed Shipset Colors (`3833408745`, repositório `salemonz/DW2-Refreshed`).

### Teclado

- Os atalhos do jogo ignoram modificadores: `Ctrl+Shift+F9` e `Ctrl+Alt+F9` também abrem o Research (F9). **confirmado**
- `Ctrl+Alt` com `+`, `-` e `0` não conflita com nada que tenhamos visto.

### Mensagem na tela

`ScaledRenderer.SetBriefMessage(string, float duração)` mostra uma mensagem curta do próprio jogo. Para pegar o renderer: `(Galaxy.Game as DWGame).Renderer as ScaledRenderer`. **confirmado**

## Esquemas de cor do jogo

- A opção fica em `GameSettings.ColorScheme` (`int`) e é aplicada por `ColorHelper.SetColorScheme(int)`. Ela é chamada:
  - na inicialização: `ScaledRenderer.Initialize ← DWGame.UpdateGameSettings ← DWGame.BeginRun`;
  - no OK da tela de opções: `ScaledRenderer.GameSettingsDialogOk`.
- Na hora dessa chamada, `DWSettings.ColorScheme` ainda tem o valor anterior. Use o argumento, não a configuração. **confirmado**
- O número é a posição no menu: **confirmado**

| # | Nome no jogo | Chave no GameText | Dump |
|---|---|---|---|
| 0 | Eclipse (padrão) | Color Scheme Gold | `reference\scheme-0-eclipse.json` |
| 1 | Kryptonite | Color Scheme Green | `reference\scheme-1-kryptonite.json` |
| 2 | Molten Lava | Color Scheme Orange | `reference\scheme-2-molten-lava.json` |
| 3 | Crimson Constellation | Color Scheme Red | `reference\scheme-3-crimson-constellation.json` |
| 4 | Aquamarine | Color Scheme Aqua Blue | `reference\scheme-4-aquamarine.json` |
| 5 | Naval Blue | Color Scheme Electric Blue | `reference\scheme-5-naval-blue.json` |
| 6 | Colorblind Assist | Color Scheme Color Blind | `reference\scheme-6-colorblind-assist.json` |

- O `ColorHelper` tem 186 campos `public static Color`. Só 35 mudam entre os esquemas:
  - **24 campos de UI** (esquemas 0 a 5):
    - `DialogBackColor`, `MainViewHeaderBackColor`;
    - `BackColorLightTransparent(/Less/More)`: mesmo RGB, alpha F0/E0/F8;
    - `HeaderBackColor`, `HeaderForeColor`, `HeaderDecorationColor`;
    - `AccentColor`, `AccentColorLight/Mid/Dark/VeryDark`, `AccentColorMainViewBright`;
    - `ButtonColorToggle(/Hover)`, `ButtonColorText(/Hover/Disabled)`, `ButtonColorDropDownSelector(/Hover)`;
    - `PopupListCurrentItemColor`, `PopupListCurrentItemTextColor`, `PopupListHighlightColor`.
  - **11 campos de significado**, só no Colorblind (que usa a UI do Eclipse):
    - `Positive/Negative(Dark)Color`, `WarningColor`, `WarningIntenseColor`;
    - `ComponentStatusNormal/DestroyedColor`, `ComponentBayColorDefense/Sensor/Weapon`.
- **Regra do destaque, em todos os esquemas:** `AccentColorMid` = `AccentColor` × 0,7, `Dark` × 0,5, `MidDark` × 0,25 e `VeryDark` × 0,125, por canal RGB. O resto foi escolhido à mão. **medido**
- O `SetColorScheme` do jogo só redefine os 24 campos do esquema. Quem escreve em outros campos precisa restaurá-los por conta própria. **confirmado** (era um bug nosso)
- Cerca de metade dos 186 campos é cor de UI; o resto tem significado no jogo (energia, recursos, ícones, avisos, gráficos, status) e deve ficar fora dos temas.

## Como a interface lê as cores

Há quatro fontes, e cada uma se comporta de um jeito ao trocar o tema com o jogo aberto:

| Fonte | Exemplos | Na troca ao vivo |
|---|---|---|
| Campos estáticos do `ColorHelper` | `AccentColor`, `BackColorLightTransparent`, `OverlayTintColor` | Lidos a cada desenho: mudam na hora. **confirmado** |
| Campos estáticos de outras classes | `UserInterfaceController.HoverTipBackColorDefault`, `ModalOverlayColor`, `EmpireMessage.MessageColor*` | Lidos no desenho. **confirmado** para o tooltip |
| Cópias por controle | `DWButton.ButtonColorToggle…`, `DWControl.ListSelectionColor…` | Copiados do `ColorHelper` quando o controle é criado; os que já existem **não mudam**. **confirmado**. O mod contorna com `LiveRefresh` (**confirmado** na 0.3.0) |
| Cores próprias de um controle | `SelectionPanel.SectionBackColor`, `HotspotBackColor` | Não vêm do `ColorHelper`. Só mudam com override no getter `...Resolved` |

### Controles que guardam cópia (lidas por propriedades `...Resolved`)

- **`DWButton`:**
  - `ButtonColor`, `ButtonColorHover`, `ButtonColorDisabled`, `ButtonColorToggle`, `ButtonColorToggleHover`;
  - `ForeColorHover`, `DropDownSelectorBackgroundColor(Hover)`, `DropDownSelectorArrowColor(Hover)`;
  - `ImageTintColor(Hover/Disabled)`, `ImageTintColor2(...)`, `ButtonColorGradient`, `OscillateButtonColor`.
- **`DWControl`:** `ForeColor`, `DarkColor`, `ShadowColor`, `BackColor`, `ListSelectionColor`, `BorderColor`.
- Abrir o jogo já com o tema certo resolve tudo isso. **confirmado** O problema é só a troca com o jogo aberto.

### Tooltips

- **`HoverTip`:** nasce com as cores zeradas. Quem decide no desenho são os padrões estáticos `UserInterfaceController.HoverTip{Back,Title,Text,Shadow}ColorDefault`. Valores do jogo: fundo `(32,32,32,248)`, título e texto `(212,212,212)`, sombra preta.
- **Transparência extra:** `DWControl.DrawHoverTip` desenha o tooltip com a opacidade do controle dono. Com fundo `#161616F8` a tela mostrou `#0F0F0F`, com o texto de trás vazando. **medido**
  - A opção `opaqueTooltips` põe `Opacity = 1` durante o desenho; no Basalt ficou certo. **confirmado**
- **Janela do objeto selecionado:** os tooltips dela não passam por `DrawHoverTip`. O fundo é `SelectionPanel.HotspotBackColor` (`#404040E8`). **confirmado**

## Mapa da tela: elemento → cor

| Elemento | Campo(s) | Fonte | Confiança |
|---|---|---|---|
| Fundo dos painéis | `BackColorLightTransparent` | ColorHelper | provável (ficou verde no teste) |
| Degradê nas laterais dos painéis | `OverlayTintColor` (alpha 0 = sem degradê) | ColorHelper | confirmado (Probe C) |
| Título de painel e janela | `HeaderBackColor`, `HeaderForeColor`; listras em `HeaderDecorationColor` | ColorHelper | confirmado (teste) |
| Bordas de painel e botão | `BorderColor` | ColorHelper | confirmado (teste) |
| Barras de seção ("EXPLORATION SHIPS") | família do destaque (provável `AccentColorMid`) | ColorHelper | confirmado família / provável campo |
| Barras de progresso e de skill | família do destaque (provável `AccentColor`) | ColorHelper | confirmado família |
| Barras SKILLS/TRAITS das janelas | fundo da família Back/seção, listras da família Header, texto da família Accent | ColorHelper | confirmado famílias |
| Barra de recursos no topo | família Back (provável `MainViewHeaderBackColor`) | ColorHelper | confirmado família |
| Barra de play / tempo | provável `AccentColorMainViewBright` (`#F89038` no Eclipse) | ColorHelper | provável |
| Botão normal / hover / desativado | `ButtonColor`, `ButtonColorHover`, `ButtonColorDisabled` | cópia em DWButton | confirmado família |
| Texto de botão | `ButtonColorText(/Hover/Disabled)` | ColorHelper / cópia | confirmado família |
| Ícones dos botões | `ButtonImageTintColor*` | cópia em DWButton | confirmado (ícones laranja no teste) |
| Botão ligado, aba ativa do topo | `ButtonColorToggle`, `ButtonColorToggleHover` | cópia em DWButton | confirmado |
| Item selecionado nas listas | `ButtonColorToggle` (via `ListSelectionColor`) | cópia em DWControl | confirmado |
| Botões de "modo ativo" (barra inferior direita) | degradê `AccentColorMid` → `AccentColorDark` | ColorHelper | medido |
| Linha de lista em hover | `ButtonColorBright` (com brilho em cima) | ColorHelper | confirmado (0.3.0) |
| Setinha dos dropdowns | `ButtonColorDropDownSelector(/Hover)` | ColorHelper / cópia | provável |
| Lista de dropdown aberta | `PopupListBackColor/BorderColor/CurrentItemColor/CurrentItemTextColor/HighlightColor` | ColorHelper | provável |
| Caixa de info (planeta, estaleiro) | `HoverInfoBackColor`, `HoverInfoBorderColor` | ColorHelper | confirmado (teste) |
| Tooltips de texto | `UserInterfaceController.HoverTipBackColorDefault` (+ Title/Text/Shadow) | estático | confirmado |
| Rótulo "FILTER" | uma cor da família Back usada como texto | ColorHelper | confirmado família |
| Ícones de automação ao lado dos itens | família Back | ColorHelper | confirmado família |
| Janela do objeto selecionado: faixas alternadas | `SelectionPanel.SectionBackColor` (`#18181880`) | própria | confirmado (Probe E) |
| Janela do objeto selecionado: tooltips | `SelectionPanel.HotspotBackColor` (`#404040E8`) | própria | confirmado |
| Janela do objeto selecionado: texto / sombra do texto | `SelectionPanel.ForeColor` / `ShadowColor` (DWControl) | cópia | confirmado (Probe F) |
| Janela do objeto selecionado: degradê lateral | a mesma textura `1024×2` do degradê dos outros painéis, mas pintada com **branco fixo** (os outros usam `OverlayTintColor`). Por isso nenhuma sonda pegou. O mod pinta essa textura com o `OverlayTintColor` do tema enquanto a `SelectionPanel` desenha (`Render` e `RenderToTexture`) | fixo | confirmado (levantamento + jogo, 2026-11-25) |
| Janela do objeto selecionado: moldura | `MidColor` (`#505050`) lido na hora, contorno de retângulo (`DrawingHelper.DrawRectangle`, 2 por quadro) desenhado pela própria `SelectionPanel`. A janela vai para a tela com opacidade 0,9, por isso sai `#484848` sobre preto. A janela também usa `MidColor` num preenchimento e numa seta (40×78), e o jogo usa o mesmo cinza em `ButtonColorHover` | ColorHelper | confirmado (levantamento + `MidColor` magenta no jogo, 2026-11-29). O mod troca só os contornos de retângulo nessa cor, desenhados pela janela, com `SelectionPanel.FrameColor` |
| Divisórias das abas de seção (topo esquerdo) | `EmpireSectionList.ForeColor`: texturas 16×90 e 2×90 desenhadas pelo contêiner | cópia de `ButtonColorText` (`#CFCFCF` no Basalt) | confirmado (levantamento + tema de teste, 2026-11-25) |
| Divisórias dos botões do jogo (topo direito: Galactopedia, Menu, Vitória, Tela limpa) | `AngledButtonStrip.ForeColor`, mesmas texturas | cópia de `ButtonColorText` | confirmado |
| Divisórias dos botões do mapa (baixo direito) | `MapOverlayButtons.DarkColor`, mesmas texturas | cópia fixa `#606060` | confirmado (levantamento) |
| Moldura do painel de status da nave (baixo direito, só Pirata Solitário) | `ShipStatusPanel.FrameColor`: dois contornos (`DrawRectangle`) em `LightColor` (`#606060`) que o próprio `UserInterfaceController.DrawPostScene` desenha, fora de qualquer controle: um em volta da fileira de botões de cima, outro em volta do botão grande à direita | `LightColor` | sonda de região (`region.flag`, 2026-12-18). O `ShipStatusPanel` não desenha essa moldura: trocar o `BorderColor` dele e os traços em `MidColor` não mudou nada (testado). O mod troca só contornos de retângulo nessa cor desenhados direto pelo `DrawPostScene` |
| Contorno das sub-abas de uma seção (Exploration, Military…) | `AccentColor` lido na hora, linhas e preenchimentos de 1×1 desenhados pela `SectionHeaderPanel`; a borda das próprias abas é `#161616E5` (cópia de `HoverInfoBorderColor`) | ColorHelper | confirmado (`ButtonColorToggleHover` deslocado não mudou o contorno). O mod troca com `SectionHeaderPanel.OutlineColor` |
| Linha embaixo do título de um painel de seção (RESOURCES…) | `ForeColorDark` lido na hora, linhas de 1×1 desenhadas pela `SectionHeaderPanel` (4 `DrawLine` e 1 preenchimento por quadro) | ColorHelper | levantamento (2026-11-25). O mod troca com `SectionHeaderPanel.TitleLineColor` |
| Moldura e grade das tabelas em caixa (resumo embaixo do título de seção, caixas da janela de relação com império) | `#C0C0C0` fixo a 40% (sai `#C0C0C060` com o fade): `DrawBorder` com texturas 2×44, 44×44 e 44×596, mais linhas e preenchimentos de 1×1. Desenhada pela `SectionHeaderPanel` e pelo `ScrollablePanel` da `EmpireRelationPanel`, então é um helper comum | fixo | levantamento (2026-11-25). O mod troca com `TableFrameColor`, em qualquer lugar: só peças nessa cor, com alfa até 40% e nessas texturas |
| Painel do sistema embaixo ao centro | desconhecido | — | não segue os testes |
| Moldura de seleção, ícone "A", barra de 63% no mapa | não são cores da UI | — | não segue os testes |

Lidos pela `SelectionPanel` mas sem efeito visível: `BackColor` (recebe o fundo do tema), `DarkColor` (`#606060`). Nunca lidos: `HighlightColor`, `GraphBackColor`, `BorderColor`.

## Sondas

Temas em `UIThemes\probes\`, que não vão no pacote. Cada uma pinta campos suspeitos com cores fortes.

| Sonda | Campos | Resultado |
|---|---|---|
| A | `LightColor`, `MidColor`, `DarkColor`, `SectionHeaderBackgroundColor`, `BackColorFaded`, `TextBackgroundLegibilityColor`, `ShadowColor`, `BackColorDarkHalfTransparent` | nada relevante relatado |
| B | `TintColorTransparent*`, `TintColorFaded*`, `HalfTransparentTint`, `QuarterTransparentTint` | nada relevante relatado |
| C | `MidDarkTint`, `DarkTint`, `HoverBackTintColor`, `OverlayTintColor`, `BackColorDark*` | `OverlayTintColor` = degradê dos painéis |
| D | fundos de painéis específicos (`SelectionPanelTextLegibilityBackColor`, `RaceSummaryBackColor`…) | nada na janela do objeto selecionado |
| E | `SelectionPanel.SectionBackColor/HotspotBackColor/HighlightColor/GraphBackColor` | faixas alternadas e tooltips da janela |
| F | `SelectionPanel.BackColor/ShadowColor/DarkColor/BorderColor/ForeColor` | texto e sombra do texto |

## Levantamento de bordas (`borders.flag`)

- **O que mostrou (2026-11-25):**
  - Os botões de cima são `DWButton` comuns, mas a moldura clara não é borda deles: são as divisórias que o contêiner desenha com uma cor copiada na criação (ver o mapa).
  - As cores de teste (`toggle.flag`) **não servem** para achar cores copiadas: elas mudam só o `ColorHelper`, e as cópias ficam como estavam. Um tema de teste com um campo deslocado em um passo (`#5076B4` → `#5177B5`) é que separa dois campos de mesmo valor.
  - `UserInterfaceController.StrideControls` está vazio: a interface do jogo não usa elementos de UI do Stride.
  - Os `ToggleButtonGroup` guardam cópias próprias (`ButtonColorToggled`, `ButtonColorHoveredToggled`, `ButtonBorderColor`…), feitas na criação.
- **Detalhes técnicos:** no Stride 4.2 do jogo, todo `SpriteBatch.Draw` termina no interno `DrawSprite`, com a cor em `Color4`. Os controles desenham por `DWControl.OnRender`, e alguns botões por `DWButton.Render` direto.
- **Fade dos painéis:** os painéis aplicam a própria opacidade às cores (o contorno saiu `#5076B4F2`, não `FF`). Por isso o mod compara só o RGB.

## Janela (vindo do Window Fit, 2026-11-25)

- **Redimensionar a janela:** o jogo roda `GraphicsPresenter.Resize` → `DWGame.OnWindowClientSizeChanged` → `DWGame.UpdateViewport` → `ScaledRenderer.ResetScreenSize(w, h)`. `UserInterfaceController.ScreenWidth/Height` acompanham, mas `UpdateLayout` nunca roda. **confirmado** (sonda)
- **OK das opções:** `GameSettingsDialogOk` → `SetDisplay` (volta a janela para a resolução das opções) → `ScaledRenderer.SetScaling(UserInterfaceSize)` → `UpdateLayout`, e depois `SetCockpitUserInterface()` (refaz 74 botões e 144 ícones do canto inferior direito) e `SetMessageControlPositions()`. Só `SetScaling` deixa esses botões sem ícone. **confirmado**
- **Cuidados:** `SetScaling` durante o início do jogo derrubou o jogo (NRE em `ShipStatusPanel.Render`). Por isso o `Fit` ignora mudanças durante `SetDisplay`, antes de `ScaledRenderer.IsInitialized` e sem galáxia carregada, e pula tamanhos já arrumados (postfix em `SetScaling`). Funciona com resize em janela (AltSnap) e com troca de monitor em tela cheia (Ctrl+Win+setas). **confirmado**
- **Barra de título:** o jogo não pede barra escura ao Windows. `DwmSetWindowAttribute` com `DWMWA_USE_IMMERSIVE_DARK_MODE` (20) em `Game.Window.NativeWindow.Handle`, mais `SetWindowPos` com `FRAMECHANGED`, deixa a barra escura na hora. O Windhawk não alcançava a janela do jogo. **confirmado**. As cores do tema usam `DWMWA_CAPTION_COLOR` (35), `BORDER_COLOR` (34) e `TEXT_COLOR` (36), que só existem no Windows 11.
- **Mudo sem foco:** o `DWGame.Update` continua rodando sem foco. O mod muta as sessões de áudio deste processo no Windows (Core Audio: `IMMDeviceEnumerator` → `IAudioSessionManager2` → `ISimpleAudioVolume.SetMute`) em todos os dispositivos ativos. **confirmado**
  - O jogo (NAudio, `DistantWorlds.Types`) e o Overview declaram a própria classe `MMDeviceEnumerator`. Se um deles cria o enumerador antes, o .NET devolve o mesmo invólucro com o tipo dele, e `(IMMDeviceEnumerator)new MMDeviceEnumerator()` falha com "Unable to cast object of type 'MMDeviceEnumerator' to type 'MMDeviceEnumerator'". Depende de quem cria primeiro: numa sessão funcionou, na seguinte não. Solução: `Activator.CreateInstance(Type.GetTypeFromCLSID(...))` e conversão só para a interface. **confirmado** (log, 2026-11-29)

## Mapa e seleção (sonda `clicks.flag`, 2026-11-29)

- **Clique esquerdo no mapa:** `InputSystem.Update` chama `ScaledRenderer.DoMouseDown(ponto, isLeftButtonClicked, empire, shift, ctrl)`, que enfileira no thread pool `SelectItemAtScreenPoint(x, y, addToCurrentShipList)`. No vazio, ele chama `SetSelectedObject(null)` → `SelectionPanel.SetSelectedObject(null, addToHistory: true)`. Isso acontece ao apertar, antes de qualquer arrasto, e por isso o pan desmarcava. Depois vêm `DoMouseHeldDown` a cada quadro e `DoMouseUp` ao soltar. **confirmado**
- **Cliques na interface** (listas, a própria janela) não chegam ao `DoMouseDown` do `ScaledRenderer`: a lista chama `SetSelectedItemFromEmpireSectionList` direto, e a janela trata o clique no próprio `DoMouseDown`. **confirmado**
- **Botões `<` e `>`:** `SelectionPanel.DoMouseDown` → `ScaledRenderer.SelectionBack_Click(sender: SelectionPanel, DWEventArgs(null))` → `SelectionPanel.GoBack()` → `SetSelectedObject(objeto, addToHistory: false)`. Os campos `SelectionBackEnabled`/`SelectionForwardEnabled` dizem se há para onde ir. **confirmado**
- **Solução do mod (`MapPan`):** segura só essa chamada de `SelectItemAtScreenPoint` (mesmo ponto do `DoMouseDown`, sem Shift/Ctrl) até o `DoMouseUp`, e a roda no thread pool só se o mouse andou 6 px ou menos. **confirmado** no jogo.

## Linha do painel do sistema até o mapa (sonda `callouts.flag`, 2026-11-29)

- **Quem desenha:** o painel do sistema embaixo ao centro é o `SystemSummary` (`DistantWorlds.UI`, estático em `DWRendererBase.SystemSummary`). Com o mouse num item (planeta, nave, estação), `SystemSummary.DrawCallout(spriteBatch, item, itemRegion, color, useLocationData)` desenha uma linha (`DrawingHelper.DrawLine`, espessura 2) do item até o objeto e um quadrado de 30×30 na ponta. As listas laterais (ex.: Mining Locations) usam outro caminho, `DWRendererBase.DrawMapCallouts(camera, originOffsetX, originOffsetY, coordinateDivisor)`, e acertam. **confirmado**
- **Bug (do jogo, não do resize):** na visão da galáxia a linha do painel apontava longe, muitas vezes fora da tela, também em tela cheia sem redimensionar e depois do OK das opções. O painel guarda a própria conversão: `OriginOffsetX/Y` = posição da estrela do sistema selecionado e `CoordinateDivisor` = 25 (o divisor da cena System), mas projeta com a câmera da cena Galaxy (`CameraView`/`CameraProjection`/`ViewPosition` iguais aos do `_CameraGalaxy`). A cena Galaxy usa `_GraphicsNodesGalaxy.OriginX/OriginZ` = 600.000.000 e `CoordinateDivisor` = 20000. Girar a câmera muda o lado para onde todas as linhas apontam, porque só a rotação está certa. **confirmado**
- **Conta do jogo**, reproduzida no pixel: ponto = `((origemX − galaxyX) / divisor, 0, (origemY − galaxyY) / divisor) − ViewPosition`, depois `View × Projection` e o `Viewport` (1920×1080). Com os valores do painel deu (1809, 333), igual à ponta desenhada; com os da galáxia, cai no objeto. **confirmado**
- Tamanhos de tela (interface, janela, back buffer, `Viewport` do painel) estavam todos certos; o `Fit` não tem relação com o bug. **confirmado**
- `ScaledRenderer` (privados): `_SceneRenderType` (Location, System, Galaxy, Custom, Menu), `_Camera{Location,System,Galaxy,Custom}` (`CameraInfo`: `View`, `ViewNonCenteredOrigin`, `Projection`, `ViewPosition`, `UsingCameraCenteredOrigin`), `_GraphicsNodes{...}` (`GraphicsNodeList`: `OriginX`, `OriginZ`, `CoordinateDivisor`) e `CoordinateDivisor{Location,System,Galaxy,Custom}` (1, 25, 20000, 1). Posição de um objeto na galáxia: `StellarObject.GalaxyX/GalaxyY`; itens de nave chegam como `ShipVisibility` (campo `Ship`).
- **Solução do mod (`CalloutFix`):** prefixo no `DrawCallout`, só com `useLocationData` falso e a cena em Galaxy, troca `OriginOffsetX/Y` e `CoordinateDivisor` do painel pelos do `_GraphicsNodesGalaxy`, e o finalizer devolve os valores. **confirmado** no jogo pelo usuário.
- **Ícones de um grupo aberto fora do painel** (às vezes): passar o mouse num grupo (ex.: "19" naves) abre fileiras de ícones acima dele, em `SystemSummary.ActiveItem.ItemRegions` (`ActiveItem.Region` é o grupo). As fileiras ocupam a largura útil do painel (`Size.X − 2 × Padding` = 390 px; `SubItemMaximumWidth` = 400), mas na posição em que o painel estava quando foram montadas: ícones em x 703..1093 com o painel em 765..1155. O painel fica centrado na tela e muda de largura com o conteúdo, e as regiões não são refeitas. `DrawCockpitModeItems...` não são chamados nesse painel (tudo fica no `Render`). **confirmado** (log, 2026-11-29)
  - Baixar o `SubItemMaximumWidth` durante o `Render` não muda os ícones (as regiões não são recalculadas ali) e encolhe o próprio painel. Ideia não testada: deslocar `ItemRegions` para dentro do painel num prefixo do `Render`. Deixado de lado pelo usuário ("frescura").
  - **Tentativa (`SummaryIcons`, 2026-12-02):** prefixo em `SystemSummary.Render` (as duas) e `Update`: se a caixa das `ActiveItem.ItemRegions` sai de `Position.X + Padding .. Position.X + Size.X − Padding`, desloca todas no X de volta para dentro (o mouse usa as mesmas regiões). Loga as 10 primeiras correções ("System summary icons: ... moved N px"). Supõe que `Position` é de tela (a medição de 29/11 bateu assim).
    - **1º teste (2026-12-02):** disparou ("15 icons at x 610..1000, panel 688..1233; moved +78 px") e os ícones ficaram dentro, mas encostados à esquerda; sem o bug, o jogo os centraliza no painel (o centro do painel, 960, é o centro da tela). O deslocamento do bug varia (62 px em 29/11, 78 a 155 aqui). Agora, quando saem do painel, vão para o centro dele. Falta ver no jogo.

## Sistema em hover no mapa (sonda `hover.flag`, 2026-11-29)

- **Quem escolhe:** `ScaledRenderer.DoMouseMove` enfileira no thread pool `RefreshHoveredWithDefaultMission(mousePoint, forceRefresh)`, que chama `DetermineHoveredSystem(mousePoint, camera)` e grava `HoveredSystem` (e `HoveredObject`). **confirmado**
- **Regiões:** `ScaledRenderer.CartoucheRegions` (cartucho pequeno de cada sistema, só o nome, ~60–124 × 45–51 px), `CartoucheRegionsHovered` (painel aberto do sistema em hover; 58 px de altura num zoom, 88–118 em outro) e `CartoucheRegionsOther`. `CartoucheRegion.Id` = `SystemId`; `ExtraData` vem nulo. **confirmado**
- **Bug:** `DetermineHoveredSystem` só olha os cartuchos pequenos. Com o mouse dentro do painel aberto, fora do cartucho pequeno, devolve `null`; em cima do cartucho pequeno de outro sistema que fica embaixo do painel, troca para ele (mouse no painel do Horecani escolheu Rhamses Kallu). **confirmado**
- **Com o Refreshed Galaxy and Overlays** (`3840104109`, `DW2R-Galaxy-View.dll`): os painéis sempre visíveis e o painel aberto são desenhados por ele (`DW2R_Galaxy_View.Stars.SystemBadgesFeature`). O aberto sai de `DrawContent(..., RectangleF r, ..., bool hover = true)`, com tamanho medido pelo conteúdo, centrado no `CartoucheRegionsHovered` e mais alto que ele (tipo da estrela, bandeja de recursos). Ele só lê `HoveredSystem`; não escolhe nada. **confirmado** (ilspy do mod + sonda)
  - **Tamanhos (1.0.27, ilspy):** `UiScale.Step` = 1 / 1,25 / 1,5 (Smaller / Normal / Larger). Escala da UI = `GetScalingSizeFactor` / 1,2. Painéis e badges usam `UiScale.K`: até 1200 px de altura, `max(0,67, escala) × Step / 1,25`; de 1440 px para cima, `max(1, escala) × Step`; entre os dois, interpola. Símbolos, anéis e pings usam `MarkerScale` = `max(1, escala) × Step`. O `OverlayPanelSize.cs` responde o `K` no lugar dele.
- **Solução do mod (`HoverHold`):** postfix no `DetermineHoveredSystem`: se o mouse está dentro do painel aberto do `HoveredSystem` atual (`CartoucheRegionsHovered` com o mesmo `Id`, ou o retângulo do último `DrawContent` com `hover` do Refreshed, até 10 quadros), mantém esse sistema. Sem o Refreshed, usa só a região do jogo. **confirmado** no jogo pelo usuário, com o Refreshed.
  - **Bug (2026-11-30):** o painel sumia e o clique continuava indo para o sistema, como se o painel estivesse lá. Hipótese: o jogo mantém a região aberta de quem está em `HoveredSystem` mesmo quando nada é desenhado nela, e segurar o sistema mantém a região viva (laço). Correção: com o Refreshed, vale só o retângulo que ele desenhou nos últimos 10 quadros; a região do jogo só conta sem o Refreshed. **confirmado** no jogo pelo usuário (2026-11-30).
- Não testado sem o Refreshed (se o jogo puro também troca).

## Objeto sob o mouse no mapa (2026-12-22)

- **Quem escolhe:** `GraphicsNodeList.GetItemAtScreenPoint`: raio do mouse contra o `ModelComponent.BoundingBox` (caixa do modelo inteiro); orbes sem modelo, contra a esfera de `CollisionSphereRadius`. Entre vários, o menor `CollisionSphereRadius` passa na frente; senão, o mais perto. Regra lida do `ShipsOverDebrisFeature` do Refreshed Galaxy and Overlays 1.0.27, que a refaz. **medido** fora do jogo, com a DLL real: mesma resposta em 11.994 de 12.000 pontos sorteados (as 6 diferenças envolvem orbes).
- **Os `[ ]`** em volta da nave são do Refreshed (`ShipFramesFeature`), calculados da esfera do modelo com 25% de folga; não têm relação com o teste do mouse.
- **Solução do mod (`HoverArea`, opção `ShipHoverArea`):** postfix, depois do Refreshed: se a resposta é uma nave e o mouse está fora do meio da caixa, escolhe de novo com as caixas das naves encolhidas (mínimo de 28 px em 1080p). Falta confirmar no jogo que o hover e o clique passam por aqui.

## Inclinação da câmera na Forma Livre (sonda `elevation.flag`, 2026-12-02)

- **Quem inclina:** com o mouse arrastando na vertical, `ScaledRenderer.RotateCameraWithElevation(mouseMove, camera, graphicsNodes, minimumElevation)` chama o estático `DWRendererBase.ElevateCamera(movement, movementRate: 0.25, camera, limitElevation: true, minimumElevationRadians: 1.7708, graphicsNodes)`. Cada passo do mouse muda uns 0,15° por pixel. Modo lido em `ScaledRenderer._ViewMode` (`SceneViewMode.FreeForm`). **confirmado** (1.710 chamadas em 30 s, todas em FreeForm com esses argumentos)
- **Limites medidos** (inclinação = ângulo do `Forward` abaixo do plano, Y para cima):
  - Em cima: para em **84,4–84,5°** (`Forward.Y` = −0,995), uns 5,5° antes de olhar reto para baixo. Não vem dos argumentos; deve ser fixo dentro do `ElevateCamera`, para o `Forward` não ficar paralelo ao eixo.
  - Embaixo: para em **10,8–11,3°**. Bate com `minimumElevationRadians` = 1,7708 rad = 101,5° medidos do eixo vertical (90° + ~11°).
  - No limite, o movimento chega com valor e a inclinação não muda; o `Up` não vira.
- **Como destravar (não testado):** prefixo no `ElevateCamera`, só na Forma Livre, baixando `minimumElevationRadians` (π/2 = horizontal; menos que isso olha o plano por baixo) ou passando `limitElevation` falso (efeito desconhecido; pode soltar a trava de cima e virar a câmera).
- **Riscos de olhar por baixo ou rente ao plano:** o jogo é 3D, mas tudo fica num plano. Superfícies chatas (alcance, territórios, rotas, fundo da galáxia) podem ser de uma face só e sumir vistas de baixo. Perto da horizontal, o raio do mouse quase não cruza o plano, então clique, zoom no cursor (`SmoothZoom`) e pan ficam instáveis. Talvez seja o motivo dos ~11°.
- **Adiado pelo usuário (2026-12-02):** nada muda por ora. Se voltar, começar por um teste por flag com os dois jeitos. A sonda é `UIThemes\src\ElevationProbe.cs`.

## Compatibilidade com outros mods

- **Settings Keeper** (`3824847512`): põe 9 postfixes em `ColorHelper.SetColorScheme` (o launcher classifica como `observes`, mas isso não pega escrita em campos estáticos). Carregado depois do UI Themes, ele desfazia parte do tema a cada troca pelo atalho (`ButtonColorToggle` ficou `#434343C5`); os botões de baixo à direita ganharam moldura, e um resize (Window Fit) ou o OK das opções escondia o problema ao recriá-los. Correção: o postfix do UI Themes roda com `Priority.Last`. **confirmado** (troca de temas pelo atalho sem perder cores, 2026-11-25)
  - **1.0.56 (2026-11-30), menu principal:** com `ExtraColorSchemes` ligado, `MenuColorScheme` repinta o `MenuRenderer` num postfix de `SetupUserInterfaceControls` e em cada `UserInterfaceController.ApplyColorChanges`: `_ButtonPanel.BackColor = BackColorLightTransparentLess`; os 8 botões ganham `AccentColorDark` com alpha 96 (hover `AccentColor` com 200). No Basalt os botões ficaram azul-marinho. **confirmado** (ilspy + print do usuário). Correção do UI Themes (`MenuButtons`): foto das cores com `Priority.First`, devolvidas com `Priority.Last`, só com tema ligado. **confirmado** no jogo pelo usuário (botões do menu certos, 2026-11-30).
  - **1.0.56, todos os esquemas:** `ImperialColorScheme.Apply`, postfix de `SetColorScheme` com `priority = 0` (o mesmo valor de `Priority.Last`), escreve em todo esquema menos o Royal (15): `ButtonColor` = mistura de `AccentColorVeryDark`/`Dark`, `ButtonColorHover`, `BorderColor` = mistura de `AccentColorMid`/`Light` (claro e azulado no Basalt), `OverlayTintColor` = `AccentColorMid`, `ButtonImageTintColor(Icon)` branco. Empatado com o nosso, quem carrega depois ganha: bordas e botões do jogo todo saíram do Basalt. **confirmado** (ilspy + prints). Correção: o postfix do UI Themes usa `Priority.Last - 1000`; o Harmony aceita qualquer int, só -1 é "não definido" (vira 400). **confirmado** (ilspy do 0Harmony e no jogo pelo usuário, 2026-11-30).
  - Não guarda nada de outros mods no `game-settings.json`; o `mod-choices.json` só tem o que outro mod pede (hoje só o Music Box).
- **UI Rework - Light** (`3848161713`, com o **DW2 - MCM** `3848156800`), testado e removido em 2026-11-30: tudo em memória (estáticos e patches); deixa só `%APPDATA%\DW2UIReworkLight\user_settings.json` e `%APPDATA%\DW2MCM\configs\`, que ninguém lê sem as DLLs. O que ele mudava e serve para opacidade de painel: `UserInterfaceController.PreviewWindowOpacity` 0,8 → 1 e `PreviewWindowHoverOpacity` 0,9 → 1; `TopLeftMenu` "SetSectionOpacity 0.25 → 1.0" (painéis do menu do canto superior esquerdo); diálogos de evento com fundo preto opaco. **medido** (log dele)
  - No jogo: `PreviewWindowOpacity`/`HoverOpacity` são estáticos públicos de `UserInterfaceController` (iniciados no construtor estático); `SetSectionOpacity(Section, float)` é privado em `DistantWorlds.UI.EmpireSectionList` (o menu do canto superior esquerdo). Quando o jogo chama com 0,25 não se sabe (corpo vazio no ilspy). **confirmado** (ilspy)
  - **Painel do império** (`EmpireRelationPanel`, ao lado da lista de diplomacia): não é a preview window. `Opacity` 1 e `BackColor` `#0A0E10FF` (sondas `opacity.flag`/`paneldraw.flag`, 2026-11-30). O fundo é `DrawingHelper.FillRectangleGradient(spriteBatch, in RectangleF, color1, color2, vertical)`, que desenha uma textura 1×256 cujo alpha cai para baixo: o topo fica opaco e o mapa aparece na metade de baixo. **medido**
  - **A cor de cima desse degradê é a do dono** (2026-12-15): `color1` varia com o império/pirata/colônia, `color2` é a cor escura do pé. Nos piratas `#303030` → `#131313`, uns 40% da `Empire.PrimaryColor` (a proporção só foi conferida nesse caso). O `#333333` das colônias independentes, tratado como defeito na 0.8.2, provavelmente é a cor delas; a 0.8.2 pintava tudo em `color2` e apagava a cor de todos. Agora o topo usa `PanelOpacity.OwnerTint`: o tom do dono com brilho fixo acima de `color2`, e donos cinza ficam no tom do tema. Painel dos Rafa (`#0B1416` → `#1D2F34`) **confirmado** no jogo pelo Leandro (2026-12-15); falta ver um segundo império colorido, que só esse tom apareceu no log até agora.
  - **Janela do objeto selecionado** (`SelectionPanel`): caixas atrás do tipo e da qualidade ("Ice Tundra Moon", "Quality 65%…") = `FillRectangle` preto com alpha 0,88; a faixa dos ícones de status, preto 0,97; linhas alternadas = `DWControl.FillBackgroundAlternateColor` → `FillRectangle` cinza `(0.09)` com alpha 0,5. **medido**
  - **Caixa ao passar o mouse num item de lista ou objeto** (ex.: Goma Spaceport na lista de construção): controle `HoverInfo` em `CustomControls`, `Opacity` 1, fundo `HoverInfoBackColor` (`#161616F2` no Basalt). Nenhum desenho translúcido dela apareceu no `drawall.flag` (a sonda não pega esse caminho), e cheguei a supor que o emblema do império era desenhado por cima: errado. Com `HoverInfoBackColor` nos fundos da Panel opacity, o mapa deixou de aparecer. **confirmado** no jogo pelo usuário (2026-11-30)
  - **Detalhe do líder em hover** (`CharacterPanel`, um `DWPanel`): com o mouse sobre um personagem da lista, `Opacity` 0,85 e `TargetOpacity` 0,85; depois do clique, opaco. **medido** (sonda, 2026-11-30). O jogo usa `DWControl.SetOpacity`/`SetTargetOpacity` e o campo `TargetOpacity`. Correção: postfix no getter de `DWControl.Opacity` para `DWPanel` com alvo entre 0 e 1, escalando a animação para terminar no alvo reforçado. **confirmado** no jogo pelo usuário (2026-11-30): o desenho lê o getter.
  - **Lista de mensagens** (All Messages): `CollapsiblePanelList "MessageLog"`, `Opacity` 1, linhas alternadas escuras e translúcidas. O mesmo reforço das faixas escuras da janela do objeto selecionado, dentro do `Render` da `CollapsiblePanelList`, resolveu. **confirmado** no jogo pelo usuário (2026-11-30, 0.7.1)
  - **Seções dos Game Settings** ("GENERAL ▲"…): também são `CollapsiblePanelList`. Desenham os rótulos e depois um `DWPanel` com fundo `#08080880` por cima da seção inteira (os botões vêm depois, por cima dele). Com o reforço valendo para toda `CollapsiblePanelList` (0.7.1), esse fundo ficou quase sólido e escondeu os rótulos. Correção: o reforço só vale para a `SelectionPanel` e a `CollapsiblePanelList` de nome `MessageLog`. **confirmado** no jogo pelo usuário (2026-11-30, sonda `drawall.flag` + teste)
  - **Por que a sonda de desenho perdia coisas** (linhas da lista, caixa de hover): os `SpriteBatch.Draw` do Stride são pequenos e ficam embutidos (inlining) nos métodos já compilados, como o `DrawingHelper.FillRectangle`; um patch posterior no `Draw` não os alcança. Os métodos do jogo nunca são embutidos (`NoInlining`), então patches neles pegam tudo. A sonda passou a interceptar também os `DrawingHelper.Fill*`. **provável** (explica os dois casos; não medido)
  - Sondas: `drawall.flag` grava desenhos translúcidos em qualquer lugar; o arquivo pode conter "largura altura" mínimas. Caixas que só existem com o mouse em cima: disparar com atraso, porque clicar fora do jogo fecha a caixa.
  - Escala trocada para **0 a 1** (2026-11-30): com 0,8 a 1, o 0,99 parecia "99% opaco" mas era 95% do caminho, e no pé do gradiente o mapa aparecia a 5%. Agora a mesma regra vale em todo lugar: valor final = jogo + (sólido − jogo) × opção.
  - Opção **Panel opacity** do UI Themes (`PanelOpacity`, primeira versão de 0,8 a 1): preview de 0,8/0,9 até 1; prefixo no `SetSectionOpacity` sobe valores entre 0 e a opção; alpha dos fundos (`BackColorLightTransparent*`, `MainViewHeaderBackColor`) puxado para FF depois do tema. Painel da esquerda **confirmado** opaco no jogo; preview e painel do império não mudaram com isso. Depois: camada sólida de `color1` embaixo de todo `FillRectangleGradient` com lados ≥ 200 px, e no `SelectionPanel.Render` o alpha de `FillRectangle` escuro (canais ≤ 0x30) puxado para FF. **confirmado** no jogo pelo usuário com a opção em 1 (2026-11-30): painel do império sólido até embaixo, linhas do objeto selecionado opacas.
- **Music Box** (`3828075248`), **Positronic Matrix** (`3833406787`): sem conflito visto.

## Fontes (protótipo, 2026-11-30)

- O jogo desenha o texto com uma família só, em fontes de bitmap prontas (`SpriteFontType.Static`): `DistantWorlds.Types.FontManager.Initialize(List<SpriteFont> normal, List<SpriteFont> bold)`, tamanhos 4, 6, 8, 10, 12, 14, 15, 16, 18, 20, 22, 24, 26, 28…; `SelectFont(size, bold)` escolhe o mais perto. Cópias em `UserInterfaceHelper.Font{Small,Normal,Large,Header,Huge}{,Bold}` e em cada `DWControl` (`FontNormal`, `FontNormalBold`, `FontLarge`, `FontLargeBold`). Há também um pacote `ChsFonts` para chinês. **medido** (sonda no `Initialize`)
- Fonte dinâmica do Stride (`IFontFactory.NewDynamic`) lê `fonts/<nome>[ Bold].ttf` do banco de conteúdo (`Stride.Graphics.Font.FontHelper.GetFontPath`), não do disco nem das fontes do Windows. O protótipo intercepta o `LoadFontInMemory` privado do `Stride.Graphics.Font.FontManager` e põe o TTF escolhido no `cachedFontFaces` via `freetypeLibrary.NewMemoryFace`. **confirmado** (ilspy)
- No `FontManager.Initialize`, `Galaxy.Game` ainda é nulo; a fábrica vem da propriedade interna `SpriteFont.FontSystem` de uma fonte já carregada. **confirmado** (log: "the game is not running yet" na primeira tentativa)
- Protótipo com `segoeui.ttf`/`segoeuib.ttf`: o texto do jogo passou para Segoe UI. **confirmado** no jogo pelo usuário (2026-11-30).


## Camadas das janelas (2026-12-21)

- `DWControl.Layer` decide quem fica por cima (maior = na frente); trocar o valor de um controle já registrado vale no quadro seguinte. **confirmado** no jogo (Comms de 28990 para 5000, atrás do diálogo de mensagem, mas ainda na frente do relatório de tropas; por isso 0,2).
- **medido** (`layers.flag`): `EmpireMessageDialog` 20000, `GameControlButtons` 13000, `SelectionPanel` 5, `TroopReportDialog` 4; o que fica sempre na tela (`MessageListView`, `EmpireSectionList`, botões do mapa e de velocidade, `MainViewHeader`) em 0; botões do Refreshed Galaxy em 0,1; relógio e player de outros mods em 1000. `UserInterfaceController.PopupListLayer` é 30000. Diplomacia e projeto de nave não foram medidos.

## Outros detalhes

- O `HoverTip` tem cores por instância (`TitleColor`, `TextColor`, `ShadowColor`, `BackColor`), mas elas ficam zeradas. Um postfix no construtor não muda nada.
- `UserInterfaceController` tem outras cores estáticas: `ModalOverlayColor`. Também tem `PreviewWindowOpacity` (0,8) e `PreviewWindowHoverOpacity` (0,9).
- `EmpireMessage` tem `MessageColorDefault/UnderAttack/Military/Construction/Exploration/Research/AdvisorSuggestion/News`.
- Cores do mapa e de efeitos ficam em `LocationEffectGroupDefinition.*Color` e `VictoryCondition.*Color`, fora do escopo dos temas.

## Tema de teste "Probe" (2026-12-04)

Tema `zz-probe.json` (só na pasta instalada), uma cor berrante por campo, trocado no jogo pelo atalho. O que apareceu:

- **Janela do objeto selecionado:** primeira linha (ícones de status) = `DarkColor`; caixas do tipo e da qualidade sobre a imagem = `TextBackgroundLegibilityColor`; listras = `SelectionPanel.SectionBackColor`, começando na segunda linha (POPULAÇÃO, INSTALAÇÕES, OBRAS). O fundo das outras linhas segue o preto fixo. **confirmado**
- **Janelas (personagem):** título = `HeaderBackColor`/`HeaderForeColor`, borda = `BorderColor`. Barras de seção (HABILIDADES…) sem fundo próprio (`SectionHeaderBackgroundColor` não aparece), texto na cor do destaque (provável `AccentColor`), listras `HeaderDecorationColor`. Tabela de habilidades com linhas alternadas em `DarkColor`; barras de nível `AccentColorDark` sobre `AccentColorVeryDark`. Dropdown grande e botões = `ButtonColor`. **confirmado** (menos o texto das seções: provável)
- **Listras do log de mensagens e da lista de eventos:** verde do Probe, mais perto de `BackColorLightTransparentMore` (`#183010`) que de `BackColor` (`#003000`). **provável**
- **Barra de seção do painel** ("PERSONAGENS (5)") e a linha com ponto sob a aba de seção ativa: verde, família `AccentColor` (não `AccentColorMid`, que estava ciano). **provável**
- **Botões do mapa embaixo à direita:** ligados = `ButtonColorToggle` (vermelho do Probe). Modo ativo saiu verde (família `AccentColor`), não `AccentColorMid → AccentColorDark` como medido antes. **confirmado** / provável
- **Lista popup:** fundo, item atual e borda (`Borders`) como esperado; seta do dropdown em hover = `ButtonColorDropDownSelectorHover`. Tooltip sobre a janela do objeto selecionado = `SelectionPanel.HotspotBackColor`. **confirmado**
- **Não mudaram com o Probe:** aba de seção ativa, botão de mensagens ligado e item selecionado da lista ficaram no azul do Basalt; as linhas da lista de personagens ficaram cinza. Hipótese: cópias feitas na criação dos controles e não refeitas pela troca de tema no atalho. Falta repetir depois de recriar a interface (OK nas opções ou resize).
- **Depois de recriar a interface (Apply nas opções), com o Probe:** confirmou a hipótese das cópias. Agora:
  - abas de seção = `ButtonColor`; a **ativa** = família `AccentColor` (verde), não `ButtonColorToggle`; a linha com ponto embaixo também;
  - sub-abas: a ativa = `ButtonColorToggle`, as outras `ButtonColor`, contorno = `Borders` (`SectionHeaderPanel.OutlineColor`);
  - item **selecionado** da lista = azul do `AccentColorDark` (por isso o Basalt mostrava azul-marinho); item sob o mouse = verde, família `AccentColor` (provável);
  - linhas comuns da lista e a faixa FILTRO: o cinza escuro de sempre, nenhum campo do Probe as pintou;
  - botões de mensagens e do jogo no topo direito: `ButtonColor` com moldura `Borders`; o ligado = `AccentColor`. Filtros de mensagem ligados = `ButtonColorToggle`; controles de tempo = `ButtonColor`;
  - botõezinhos de ação nas linhas (⚡ dos Locais Perigosos): desabilitados quase pretos, o habilitado cinza `#404040`, nenhum no `ButtonColor`. Não está claro qual campo os pinta.
  - **Conclusão para os temas:** a troca de tema pelo atalho não refaz essas cópias; o tema só aparece inteiro depois de recriar a interface (ou ao abrir o jogo com ele). **confirmado** (prints do Leandro, 2026-12-04)
  - **Corrigido no UI Themes 0.8.2 (`LiveRefresh`):** os toggles também remapeiam cópias de `AccentColor`/`Mid`/`Dark` (e o hover, `ButtonColorGradient`); as listas (`ScrollableList`) são registradas no construtor e têm `SelectedItemColor`/`HoveredItemColor` reescritos a cada aplicação de tema. A troca pelo atalho repinta tudo, sem Apply. **confirmado** no jogo pelo Leandro (2026-12-04; log: "97 list colors updated" por troca).

## Cores mais escuras na tela que no tema (investigação de 2026-12-04)

Medindo prints do Basalt 0.8.2, várias cores saíam mais escuras que as do tema (`#0C0C0C` → `#050505`, `#181818` → `#111111`, `#121212` → `#0A0A0A`), e um vermelho puro saía lavado (`#FF0000` → `#D84444`).

- **Causa: as opções de cor do próprio jogo**, não o mod nem o jogo em si. Em Opções > Formato de Cor o Leandro tinha Gama 0,95, Contraste 0,90, Brilho 1,0 e Saturação 0,70. Com o tema de teste `zz-levels.json` (cinzas sólidos conhecidos na janela do objeto selecionado) os pontos caem numa reta, tela ≈ 0,98 × cor − 6 (`FF`→`F4`, `C0`→`B5`, `80`→`77`, `40`→`39`, `18`→`11`, `0C`→`05`); a saturação 0,70 explica o vermelho. **medido** O ajuste vale para a imagem inteira, então o tema não deve compensar: com as opções no padrão a cor sai como definida.
- **Ao medir prints, conferir antes essas opções** (ou deixá-las no padrão durante o teste).
- **Linhas da janela do objeto selecionado:** são duas chaves. As listras (POPULAÇÃO, INSTALAÇÕES, OBRAS) = `SelectionPanel.SectionBackColor`; as outras (RECURSOS, TROPAS, Bônus) mostram o fundo de 510×215 que o jogo desenha em `#000000F8` (`SelectionPanel.RenderOrb`), trocado pelo mod por `SelectionPanel.RowsBackColor`. A primeira linha é `DarkColor` sólido. Ordem num quadro (sonda `region.flag`): fundo do painel `#121212FF` (510×295), imagem do planeta 960×552 (esticada no painel todo), fundo das linhas, primeira linha, listras, e por último a textura 1024×2 do degradê lateral. **medido**
- **Degradê lateral da janela:** a textura 1024×2 cobre a janela toda, mas só tem alpha perto das bordas; com `OverlayTintColor` vermelho só as bordas ficaram vermelhas. O mod a repinta, como esperado. **confirmado**
- **Janela de política de população:** o fundo segue `BackColorLightTransparentMore` (verde no Probe). **confirmado**
- **Painel de economia:** por cima do fundo `#121212FE` do `DWPanel`, o `ScrollablePanel` desenha `#080808FE`, que não muda com o tema (o `BackColor` do Basalt é `#0C0C0C`). Cópias de cor feitas na criação dos controles, lidas direto do campo `BackColor` (sem passar pelo `BackColorResolved` do `LiveRefresh`): os controles nascem depois da aplicação do tema com as cores do jogo (o probe de controles mostrou `BackColor #080808` com `BackColorResolved #0C0C0C`, e a reaplicação atualizou 0 controles); depois de trocar para o Amethyst, os dois continuaram com `#121212` e `#080808`. **medido** Corrigido na 0.8.2: o `LiveRefresh` registra todo controle no construtor do `DWControl` e reescreve o `BackColor` a cada aplicação de tema e de novo num prefixo do `OnRender`, antes de cada controle se desenhar.
- **Degradê dos botões** (abas de seção no alto à esquerda, barra de ações embaixo da janela do objeto selecionado, mesma barra nos detalhes da colônia): não vem de cor nenhuma. O fundo de cada botão é uma **textura** com o degradê (mais clara em cima) já pintado, desenhada por `DrawingHelper.DrawTexture` e tingida com a cor do botão. Medido com o probe de região (2026-12-04, Basalt): aba comum = textura 108x90 com tinta `#232323` (o `button` do Basalt); aba selecionada = textura 94x90 com tinta `(80,118,180)`, a cor de destaque; botão da barra de baixo = textura 504x336 com tinta `#232323`, desenhada de novo com `#010101` por cima. A textura muda com o tamanho do botão (`DrawingHelper.SelectButtonImage(RectangleF)`), e o jogo tem `DrawingHelper.ApplyGradientToTexture(..., Span<Color> verticalGradientData)`, provável origem do degradê. Um tema só muda a tinta; tirar o degradê exige trocar a textura ou o degradê aplicado a ela. **medido** Cada botão da barra de baixo é desenhado duas vezes com a mesma textura de 504x336: primeiro na cor do botão (`#232323`), depois na cor do estado (`#484848` normal, `#010101` vazio, azul, verde ou laranja quando ligado). Tentativa descartada (2026-12-04): trocar as `ButtonRectangle_*` pelo pixel branco do jogo num prefixo do `SpriteBatch.DrawSprite` deixou as abas de cima lisas, mas os botões da barra de baixo (janela do objeto selecionado e detalhes da colônia) sumiram.
- **Harmony `__args`:** depois de um prefixo que recebe `__args`, o Harmony grava o array de volta nos argumentos. Uma sonda com `__args` que roda **depois** dos prefixos do mod desfaz o que eles mudaram (a cópia é de antes). A `region.flag` roda com `Priority.First` por isso; ela registra a cor pedida pelo jogo, e o `SpriteBatch.Draw` logo abaixo mostra a que vai para a tela. **confirmado**

## Atalho "Zoom to Selected" e pôr a câmera num ponto (lido no código, 2026-12-22)

- **Tecla:** `InputSystem.Update` chama `HandleKeyPress(galaxy, keyMapping, ...)` uma vez por apertada (`IsKeyPressed`; só as com `AllowContinuous` repetem). `UI_ZoomItem` (Backspace por padrão) usa `SelectionPanel.ItemAsStellarObject`; sem ele, não faz nada. Chama `ScaledRenderer.ZoomToItem`: solta a trava e pula com `SetView`, altura `(100 + 4 x CollisionSphereRadius) x 1,414`.
- **Ler a câmera:** `GetViewData` (cena, posição, direção, ponto da galáxia no centro). A posição é relativa à origem da cena, que muda; guardar o ponto da galáxia, a altura (`ViewPosition.Y x CoordinateDivisor`) e a direção.
- **Pôr a câmera:** `SetZoomView(x, y, câmera, cena, altura)` acerta a origem da cena e mantém a direção da câmera passada. **testado** na DLL: volta ao ponto exato em Location, System e Galaxy. As teclas de nível (Home, End, Insert, Delete por padrão) usam a mesma. Depois, o jogo zera `TargetViewPosition` e liga `AllowScreenPanningZooming`.
- **Roda:** `ScaledRenderer.DoScrollWheel` não olha o Shift; limita o giro a ±240 e multiplica por `ZoomSpeed x 1,5`.

## Crash na troca de cena (2026-12-21 e 22)

- `IndexOutOfRangeException` em `RenderDataHolder.SwapRemoveItem`, vindo de `ScaledRenderer.SetScene` ao esvaziar a cena antiga: um objeto 3D com o índice inválido na lista de desenho do motor. `SetScene` tenta duas vezes e grava um relatório por tentativa; não fecha o processo. O motor do jogo já tem remendos para listas fora de sincronia no mesmo método (`RootRenderFeature.RemoveRenderObject` engole `ArgumentOutOfRangeException`). Visto em 21/12 20:27 e 22/12 19:33, nunca antes nos 1.569 relatórios guardados. Quem deixa o índice inválido: **não confirmado**. O de 21/12 é anterior ao `ZoomReturn`.
