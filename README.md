# DW2 UI Themes

A Distant Worlds 2 mod that recolors the game's interface with themes, can make its panels solid and change its font, and lets you pan the map without losing the selection. Themes are plain JSON files, and the visual editor in `tools\` creates them.

Get it on the [Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3845713174). Requires the [DW2 Mod Launcher](https://github.com/lucky-wolf/DW2-Mod-Launcher/releases). Tested with Distant Worlds 2 version 1.3.8.8.

- Findings about the game and the color map: [FINDINGS.md](FINDINGS.md) (development notes, in Portuguese)
- Status and next steps: [PLAN.md](PLAN.md) (in Portuguese)

## Install (development)

Requirements: .NET SDK (8 or newer) and the game installed.

```powershell
.\install.ps1
```

The script:
1. builds `UIThemes\` in Release;
2. copies the DLL, `mod.json`, `settings.schema.json`, `dw2modlauncher.json`, `changelog.txt`, `description.bbcode`, `preview.jpg`, `theme-editor.html` and the `themes\` and `fonts\` folders to `<game>\mods\DW2UIThemes\`;
3. adds `mods/DW2UIThemes` to `mods.json` and to the launcher's `mods.<profile>.json`, keeping a `*.uithemes_backup` copy.

Options:
- `-NoRegister`: copy only, without touching the mod lists.
- `-GameDir "..."`: another game folder.

While the game is running the DLL is locked: close the game to install a new DLL. Theme JSON files can be copied to `<game>\mods\DW2UIThemes\themes\` (the mod's) or `<game>\data\Themes\DW2UIThemes\` (your own) at any time.

## Use

- **Pick the theme:** in the DW2 Mod Launcher, **UI theme** option (Off, Amethyst, Basalt, Graphite, Obsidian, Synthwave, Custom; Basalt by default). The theme applies from the moment the game starts. **Custom** uses the theme named in **Custom theme** (its `"name"` or file name).
- **Your own themes:** `<game>\data\Themes\DW2UIThemes\` (the mod creates it). Outside the mod folder, so a Workshop update does not touch them and the mod's signed files stay as published. A theme there with the name (or file name) of an included one replaces it, in its place in the list.
- **In game:**

  | Shortcut | Action |
  |---|---|
  | `Ctrl+Alt++` | next theme (Off included); the name shows on screen |
  | `Ctrl+Alt+-` | previous theme |
  | `Ctrl+Alt+0` | shows the current theme |
  | `Ctrl+Alt+S` | mute when unfocused on/off; the state shows on screen |
  | `Ctrl+Alt+W` | smooth wheel zoom on/off |
  | `Ctrl+Alt+H` | hides or shows the shadow under the interface text |
  | mouse buttons 4 / 5 | back / forward in the selected object window (its `<` and `>`) |

  What a shortcut switches lasts for the session only. Both themes folders are read again on every switch, so an edited JSON shows up by switching away and back.
- **Window:** these came from Window Fit, the author's personal mod, merged in 0.6.0.
  - **Layout after resize** (always on): when the window is resized or moved to a monitor with another resolution, the game resizes the 3D view but leaves the panels laid out for the old size. Once the window stops changing (0.3 s), the mod lays the UI out again as the options' OK does (`SetScaling`, `SetCockpitUserInterface`, `SetMessageControlPositions`). Only with a game loaded, and not while the game resizes the window itself.
  - **Title bar** (`WindowTitle`: `Off`, `Dark`, `Theme`; `Theme` by default): in windowed mode the game's title bar is white. `Dark` asks Windows for the dark bar; `Theme` also paints it with the theme's `HeaderBackColor` and `HeaderForeColor` (Windows 11; Windows 10 stays dark) and follows theme switches; with the UI theme Off it is the plain dark bar.
  - **Mute when unfocused** (`MuteWhenUnfocused`, off by default): mutes the game's audio sessions in Windows (the volume mixer's switch) 0.5 s after another window takes the focus, and unmutes them when the game comes back. It never changes the game's volume settings, leaves sessions muted by the player alone, and a marker file undoes a mute left by a crash. `Ctrl+Alt+S` toggles it for the session.
- **Map:**
  - **Keep selection when panning** (`KeepSelectionOnPan`, on by default): on a left press on the map the game selects what is under the cursor right away, so starting a pan on empty space cleared the selection. The mod holds that selection until the button is released and applies it only if the mouse moved 6 px or less (a click); after a drag it is dropped. With Shift or Ctrl the game's behavior is kept.
  - **Smooth wheel zoom** (`SmoothWheelZoom`, on by default): the mouse wheel zooms the map smoothly toward the cursor, as Page Up and Page Down do, instead of a jump per notch. `Ctrl+Alt+W` toggles it for the session. With it on or off, holding `Shift` zooms twice as fast.
  - **Unlock view on pan** (`UnlockViewOnPan`, on by default): with the view locked on an item (Lock View on Selected), dragging the map with the left button or the keys that move the view (WASD by default) unlock it; orbiting with the middle button and zooming keep the lock.
  - **Zoom to Selected goes back** (`ZoomToSelectedReturns`, off by default): pressing the game's Zoom to Selected key (Backspace by default) again takes the camera back to where it was, also after adjusting the zoom, or with nothing selected. With another object selected it zooms to that one, and the next press returns to the first, wherever it is now; each step back takes one more. A ship that left the screen is zoomed to again, and the view kept stays. Zooming out more than half of the way, in proportion, starts over.
  - **Ship hover area** (`ShipHoverArea`: `Game`, `75%`, `50%`, `35%`; `Game` by default): the game picks the object under the mouse with a ray against the box around its whole 3D model, so the empty space around a ship or base counts too. With a percentage only the middle of that box counts, and outside it the mouse reaches what is behind. Small and distant ships keep a minimum size (28 px at 1080p). Planets, creatures and the galaxy map's badges are not changed.
  - **Mouse buttons 4 and 5** (always on): back and forward in the selected object window's history, the same as its `<` and `>`.
  - **Hovered system stays put** (always on): the game picks the hovered star system from the small name badges only, so moving the mouse inside a system's open panel closed it or switched to another system whose name badge lay underneath. While the mouse is inside the open panel of the hovered system, the mod keeps that system. With Refreshed Galaxy and Overlays, its bigger panels count too (found by reflection; without that mod, only the game's panel region).
  - **System summary line** (always on): in the galaxy view, the line from an item in the system summary at the bottom to the object on the map used the system scale (the star as origin, divisor 25) with the galaxy camera and pointed far off. The mod hands it the galaxy's origin and divisor while it draws.
  - **System summary icons** (always on): the icons that open above a group in the system summary ("15" ships) stay inside the panel; at times the game left them sticking out to one side.
- **Panels and text:**
  - **Panel opacity** (`PanelOpacity`, 0 to 1, 0 by default): how solid the panels are over the map. 0 is the game's look; 1 is solid. Every see-through part moves that far toward solid (game + (solid − game) × setting): the preview windows (`UserInterfaceController.PreviewWindowOpacity`, game 0.8), panels that settle below full opacity such as a leader's details on hover (target 0.85), the top-left menu sections, the panel background colors (`BackColorLightTransparent*`, `MainViewHeaderBackColor`, `HoverInfoBackColor`), the fading gradient behind big panels such as an empire's details (a solid layer underneath, and the owner's color at the top, at a set brightness), and the dark bands behind the rows of the selected object window and of the message log (the `CollapsiblePanelList` named `MessageLog` only: other collapsible lists, such as the Game Settings sections, draw a dark see-through panel over their labels). Works with the UI theme Off too.
  - **Disable fade animations** (`DisableFades`, off by default): panels, windows and tooltips appear and go at once. Every control steps its opacity toward its target in `DWControl.CalculateUpdatedOpacity`; the mod makes that step reach the target in one update. The delay before a hover panel opens and targets below 1 (Panel opacity) stay as they are. Works with the UI theme Off too.
  - **Overlay panel size** (`OverlayPanelSize`, 0 to 2, 0 by default): with Refreshed Galaxy and Overlays, a fixed size for its system badges and hover panels, whatever the game's interface size. 0 is the mod's own size; 1.25 is its Normal before 1.0.26. Its symbols, rings and pings are not touched.
  - **Font** (`Font`: `Game`, `Barlow`, `Fira Sans`, `Lato`, `Rajdhani`, `Titillium Web`, `Custom file`; `Game` by default): the game draws all its text with one family of pre-built bitmap fonts (42: regular and bold, sizes 4 to 48). The mod puts a Stride dynamic font of the same size in place of each, rasterized from the chosen .ttf. Stride's dynamic fonts read only the game's content database, so a prefix on its private `FontManager.LoadFontInMemory` hands it the file's bytes. With `Custom file`, `FontRegular` and `FontBold` take a path or a file name in the Windows Fonts folder (`segoeui.ttf`, `segoeuib.ttf`). Needs a restart. Wider fonts can crowd narrow columns.
- **Settings Keeper:** its extra color schemes (1.0.56) recolor buttons, borders and the overlay tint in every scheme from a `SetColorScheme` postfix at priority 0, and the main menu buttons after the menu is built. The theme's postfix runs below `Priority.Last`, and the main menu buttons get back their colors while a theme is on.
- **Themes and the game's scheme:** the theme goes on top of the color scheme chosen in the game's options. With Colorblind Assist, its warning and status colors stay in place.
- **Log:** `<game>\data\Logs\DW2UIThemes\DW2UIThemes.log`.
- **Without the launcher** (development): the game's own loader starts the mod through `Mod`, and the options come from `options.json` in the mod's folder, for example `{"Theme": "Basalt", "PanelOpacity": 1, "Font": "Lato"}`. The Workshop version is made and tested with the launcher only.

## Make a theme

The easiest way is the editor, online at **https://xupisco.github.io/dw2-uithemes/** (GitHub Pages, from `docs\index.html`), and also in the mod folder as `theme-editor.html`:

1. Open `tools\theme-editor.html` in a browser (it works offline), or the online page.
2. Pick a starting point, set the nine palette colors, adjust single colors where needed (untick "auto") and click **Copy JSON**. The preview is laid out like the game; **Show** hides or shows each of its panels.
3. To try it, save it in `<game>\data\Themes\DW2UIThemes\` and pick it with the shortcuts, or with UI theme Custom. To ship it with the mod, save it as `UIThemes\themes\<name>.json` and add the name to `options` in `UIThemes\settings.schema.json`.
4. Run `.\tools\build-editor.ps1` so the editor includes the new theme as a preset. It writes `tools\theme-editor.html` and `docs\index.html`; commit both so the online editor follows.

**Themes from players:** the editor's **Share on GitHub** button opens a "New theme" issue (form in `.github\ISSUE_TEMPLATE\theme.yml`, label `theme`) with the name and the JSON filled in. The form asks the player to agree to the MIT license.

### Format

```jsonc
{
  "name": "Basalt",          // name shown in game and used in the launcher
  "opaqueTooltips": true,    // optional: tooltips without the panel's transparency
  "palette": {               // optional: the colors every other color is derived from
    "base": "#0C0C0CFF",
    "panel": "#121212F0",    // its alpha is how see-through the panels are
    "button": "#232323FF",
    "accent": "#5076B4FF",
    "highlight": "#E6B89CFF",
    "text": "#CFCFCFFF",
    "icon": "#D4D4D4C0",
    "toggle": "#545454C5",
    "border": "#3A3A3AFF",
    "stripes": "quiet",      // or "accent": the stripes beside window section titles
    "hover": "text"          // or "highlight": hovered text and icons take the highlight color
  },
  "colors": {                // what the theme wants different from the palette
    "AccentColorLight": "#99ABC2FF",                               // ColorHelper field
    "UserInterfaceController.HoverTipBackColorDefault": "#141414FF", // static field of another class
    "SelectionPanel.HotspotBackColor": "#141414FF"                 // a control's own color
  }
}
```

- **Palette:** nine colors and two switches. The mod derives about 50 colors from them, using the same rules as the editor:
  - `base`: the main background, the rows behind the selected object and the label boxes;
  - `panel`: panels and windows; headers, sections, popups and tooltips are lighter steps of it;
  - `button`: buttons and tabs, with their hover and disabled steps;
  - `accent`: the accent and its shades;
  - `highlight`: the dropdown arrow on hover and badges, plus all hovered text and icons with `"hover": "highlight"`;
  - `text`: text, with title, hover and dimmed steps;
  - `icon`: icons on buttons;
  - `toggle`: buttons turned on;
  - `border`: same as `Borders`.

  Lightness steps are in HSL points, so a tinted panel keeps its hue. Every key in `colors` wins over the palette. A theme without `palette` works as before. The log says how many colors came from the palette.
- **Colors:** `#RRGGBB` keeps the field's original transparency, and `#RRGGBBAA` sets the transparency too. `//` comments and trailing commas are accepted.
- **Accepted keys:**
  - any `Color` field of `DistantWorlds.Types.ColorHelper`, by name (listed in the dumps in `reference\`);
  - `UserInterfaceController.<field>` and `EmpireMessage.<field>` (static colors);
  - `SelectionPanel.<color>`, where the color is `SectionBackColor`, `HotspotBackColor`, `HighlightColor`, `GraphBackColor`, `BackColor`, `ShadowColor`, `DarkColor`, `BorderColor` or `ForeColor`;
  - dividers in the button strips, which the game draws with a color copied when the strip is created: `EmpireSectionList.ForeColor` (top-left section tabs), `AngledButtonStrip.ForeColor` (top-right game buttons), `MapOverlayButtons.DarkColor` (bottom-right map buttons);
  - `SectionHeaderPanel.OutlineColor`: the outline around a section's sub-tabs (Exploration, Military...), which the game draws with `AccentColor`;
  - `SectionHeaderPanel.TitleLineColor`: the line under a section panel's title (RESOURCES...), which the game draws with `ForeColorDark`;
  - `TableFrameColor`: the frame and grid of boxed tables (the summary under a section title, the boxes in the empire relation window), a fixed light gray at 40% in the game;
  - `SelectionPanel.FrameColor`: the frame of the selected object window, which the game draws with `MidColor`;
  - `ShipStatusPanel.FrameColor`: the frames around the bottom-right ship buttons (Lone Pirate only), which the game draws with `LightColor`;
  - `SelectionPanel.RowsBackColor`: the dark background behind the rows of the selected object window, a fixed `#000000F8` in the game;
  - `Borders`: one color for all borders and dividers (see below).
- **Borders:** `Borders` fills in every border key the theme leaves out: `BorderColor`, `PopupListBorderColor`, `HoverInfoBorderColor`, the three dividers, `SectionHeaderPanel.OutlineColor`, `SectionHeaderPanel.TitleLineColor`, `TableFrameColor`, `SelectionPanel.FrameColor` and `ShipStatusPanel.FrameColor`. Its alpha is the opacity of all of them. Set `Borders` once and add only the keys that should differ. In the editor these rows have an "auto (= Borders)" box.
- **Accent shades:** if `AccentColorMid`, `AccentColorDark`, `AccentColorMidDark` and `AccentColorVeryDark` are missing, the mod derives them from `AccentColor` (× 0.7, × 0.5, × 0.25, × 0.125), as the game does.
- **Scheme fields:** set the 24 fields the game's schemes change (the editor always includes them), so the theme looks the same with any scheme. The log lists the missing ones.
- Unknown keys and invalid colors log a warning, once per file.

What each field paints is in the [screen map in FINDINGS.md](FINDINGS.md#mapa-da-tela-elemento--cor).

## Development tools

- **Probes:** `UIThemes\probes\*.json` paint suspect fields with loud colors, to find out what each one paints. To use them, copy them to the game's `themes\` folder. They are not in the package.
- **Flags:** in the log folder, creating `toggle.flag` turns loud test colors on or off, and `dump.flag` writes every current color to `current-*.json`. The mod checks once per second.
- **Border survey:** creating `borders.flag` in the log folder records for 3 seconds which controls draw borders, lines and textures, in which color, and which `ColorHelper` fields hold that color. The summary goes to the log, and the Stride UI elements (if any) to `stride-ui.log`. The drawing patches exist only while it records. This is how the dividers and the sub-tab outline were found.
- **Click probe:** creating `clicks.flag` in the log folder records for 20 seconds the mouse and selection calls of the map and of the selected object window (arguments, the selection before the call, the calling methods). This is how the pan fix was found.
- **Callout probe:** `callouts.flag` records for 20 seconds how the system summary draws the line to the map (its projection fields, the line's ends, where each scene's camera would put the object).
- **Hover probe:** `hover.flag` records for 20 seconds which star system the map picks as hovered and which badge regions are under the mouse.
- **Opacity probes:** `opacity.flag` lists, once, every visible control that draws see-through (opacity, target opacity, background) with its parents and the control under the mouse. `paneldraw.flag` records for 3 seconds the see-through draws made inside the empire panel and the selected object window; `drawall.flag` the same anywhere on screen, with the minimum size read from the file ("150 15"). For a box that only exists while hovered, create the flag with a delay: clicking outside the game closes it.
- **Per-scheme dumps:** the hidden `DumpColors` option writes `scheme-<n>.json` on every scheme change.
- **Reference:** `reference\scheme-<n>-<name>.json` are the game's 7 schemes, recorded in game.
- **Workshop image:** `.\tools\build-thumbnail.ps1` renders `tools\thumbnail.html` with headless Edge and writes `UIThemes\preview.jpg` (2560×1440). The theme colors are copied into the HTML: when a theme changes, update the `THEMES` list there.
- **Workshop screenshots:** save the in-game captures as `ss_<theme>.png` in the root (same scene in all of them) and run `.\tools\build-screenshots.ps1`. It writes a JPG of each capture to `workshop\`, plus `compare.jpg` with the left panel of each theme side by side (area set with `-Crop x,y,width,height`). The `workshop\` folder is not in the package.
- **Publishing (Steam Workshop only, signed):** from the DW2 Mod Launcher's Publish dialog, on the installed folder (`<game>\mods\DW2UIThemes`). With **Sign my mods when I publish** on (Settings, Signing your mods), each upload carries `dw2modlauncher.sig.json`. `install.ps1` deletes the installed folder's old signature after copying new files (it no longer matches, and the launcher refuses to publish an altered one). First bump the version in `UIThemes.csproj` and `mod.json` and write the `changelog.txt` entry.
- **GitHub releases stopped at 0.7.2** (2026-11-30): the mod is published on the Workshop only, so `dw2modlauncher.json` has no `releaseRepo` any more (the launcher would otherwise offer the old GitHub release). `.\tools\build-release.ps1` still builds the release files (`DW2UIThemes-v<version>.zip` with the `DW2UIThemes/` folder inside, `.zip.sha256`, `.manifest.json`, `.preview.jpg`) for `gh release create`, unsigned, if that is ever wanted again.

## Code (`UIThemes\src\`)

| File | Role |
|---|---|
| `Entry.cs` | Mod entry points (`Mod` for the game's loader, `Entry` for the launcher), reading options and installing the patches |
| `Themes.cs` | Loads themes, applies them after each `SetColorScheme`, restores extra fields, shortcuts, on-screen message, tooltip background and `opaqueTooltips` |
| `LiveRefresh.cs` | Keeps the color history and, in the `...Resolved` properties of `DWButton` and `DWControl`, swaps old copies for the current colors, and rewrites the copies controls read straight from their fields (list selection and hover, panel backgrounds) on every theme application and again before each control draws, for controls made after it |
| `Palette.cs` | Derives a theme's colors from its `palette` (same rules as the editor) |
| `Overrides.cs` | Controls' own colors (`SelectionPanel.*`) via postfix on the `...Resolved` properties; logs the game's values |
| `Outlines.cs` | Recolors single drawing calls: while one panel draws itself, the sub-tab outline (`SectionHeaderPanel.OutlineColor`), the line under the title (`SectionHeaderPanel.TitleLineColor`) and the selected object window's side gradient (`OverlayTintColor`) and frame (`SelectionPanel.FrameColor`); everywhere, the boxed tables' frame (`TableFrameColor`) |
| `Diagnostics.cs` | Dumps, test colors and flags |
| `BorderSurvey.cs` | `borders.flag`: records what draws borders and in which color |
| `Fit.cs` | Lays the UI out again after the player resizes the window |
| `WindowTitle.cs` | Title bar: dark mode and theme colors (DWM attributes) |
| `MapPan.cs` | Keeps the selection when the map is panned with the left button |
| `SelectionHistory.cs` | Mouse buttons 4 and 5 for the selected object window's back and forward |
| `HoverHold.cs` | Keeps the hovered star system while the mouse is inside its open panel |
| `HoverArea.cs` | Smaller mouse area for ships and bases (`GraphicsNodeList.GetItemAtScreenPoint`) |
| `OverlayPanelSize.cs` | Fixed size for the badges and panels of Refreshed Galaxy and Overlays (`UiScale.K`) |
| `CalloutFix.cs` | Galaxy origin and divisor for the system summary's line to the map |
| `PanelOpacity.cs` | Panel opacity: preview windows, panel opacity targets, menu sections, background alphas, gradient underlay, selected object window bands |
| `FontSwap.cs` | Font: dynamic fonts from a .ttf in place of the game's bitmap fonts |
| `NoFades.cs` | Disable fade animations: opacity reaches its target in one update |
| `MenuButtons.cs` | Main menu buttons keep the theme's colors over Settings Keeper's recolor |
| `OpacityProbe.cs`, `PanelDrawProbe.cs` | `opacity.flag`, `paneldraw.flag`, `drawall.flag`: what makes a panel see-through |
| `RegionProbe.cs` | `region.flag` (`x y w h`): one frame of draws over a screen region, in order, with blend states and render targets |
| `ControlProbe.cs` | `controls.flag` (type names): every live control of those types with its visibility, opacity and color fields |
| `ClickProbe.cs` | `clicks.flag`: records mouse and selection calls |
| `CalloutProbe.cs` | `callouts.flag`: records the system summary's line |
| `HoverProbe.cs` | `hover.flag`: records how the hovered system is picked |
| `MuteOnBlur.cs` | Mute when unfocused (Windows Core Audio sessions), `Ctrl+Alt+S` |
| `Log.cs` | File log |

Patches are installed per feature, each with its own Harmony id. If one fails, the others keep working, and the failure goes to the log.

## Credits

Made by Leandro with the help of Claude, Anthropic's AI assistant, which wrote much of the code, the tools and the documentation.

The fonts in `UIThemes\fonts` come from [Google Fonts](https://github.com/google/fonts) under the SIL Open Font License 1.1 (each folder has its `OFL.txt`): Barlow (The Barlow Project Authors), Fira Sans (The Mozilla Foundation and Telefonica S.A.), Lato (Łukasz Dziedzic), Rajdhani (Indian Type Foundry) and Titillium Web (Accademia di Belle Arti di Urbino).

## License

MIT, see [LICENSE](LICENSE).
