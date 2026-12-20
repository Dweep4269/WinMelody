# Dashboard and Flyout UX Prototype

Type: prototype
Status: resolved

## Question

What should the capability-driven main dashboard, tray flyout and connect/disconnect states look like and feel like? Resolve with a rough Fluent 2/WPF-UI prototype the user reviews; optional Figma edits from the user inform later iterations.

## Answer

## Comments

### 2026-12-20 — prototype implemented (claimed; awaiting user review)

**What was built**

- **Capability projection (`UI/ViewModels/CapabilityPresentation.cs`)**: pure, WPF-free translation of `DeviceCapabilities` into ANC groups/options (labels from `AncOption.Label`, parent/child state, child-only groups such as `063C14` NC where children are sendable and the parent picks the last-used level), ordered EQ presets by `protocolIndex` from catalog `EqNames` with a safe single `Default` fallback, spatial flags (`HasSpatialAudio` V2 modes vs `HasSpatialSound` legacy switch), bass, game (`HasGameMode`/`HasGameSound`), dual-device v1/v2, touch controls (`HasKeyFunction` or new catalog `HasTouchControls` flag), wear detection, find device and device info. `DeviceCapabilities`/`DeviceProfileLoader` gained only `HasTouchControls` and `HasEqPresets`; `Data/device-catalog.json` and protocol behavior are unchanged.
- **`MainViewModel`**: explicit `ConnectionState` (`Disconnected`/`NoDevice`/`Scanning`/`Connecting`/`Connected`/`Error`), observable `IsConnecting`/`IsBusy`/`CanControlDevice`/`HasError`/`ErrorMessage` (InfoBar auto-dismiss after 8 s, `CommandFailed`/`LastError` surfaced), artwork placeholder/loading flags, em-dash unknown battery text (`—`) and clamped progress, capability-driven `AncGroups`/`ActiveAncChildren`/`EqPresets`/`TouchControlSummaries`, selection by EQ `(Id, Label)` sending `SendEq(label)`, real capability-gated `SendSpatial`/`SendSpatialAudio`/`SendBassEngine`/`SendGameMode`/`SendDualDevice`/`SendWearDetection`/`SendFindDevice`, read-only touch summary, empty-list/no-device state, deferred connect toast until the first battery report (or em dashes), disconnect toast on connected→disconnected transition, polling/tray tooltip/startup toggle preserved.
- **Dashboard (`MainWindow.xaml`)**: WPF-UI `FluentWindow` (Mica), `ui:TitleBar` with device picker + `ArrowSync24` Refresh, `ui:InfoBar`, scanning skeleton, empty-state scan CTA, connecting banner, connection-error retry card, header card (icon/artwork with placeholder badge/status pill/L·C·R battery cards/wear), capability-gated Noise Control (main groups + nested level row), Equalizer pills, Spatial Audio/Spatial Sound, BassWave, Game Mode, Dual Connection (v2 read-only note), Wear Detection, Find Earbuds, Touch Controls, Device & App info and Start with Windows rows using `ui:Card`/`ui:CardControl`/`ui:SymbolIcon`/`ui:ToggleSwitch`/`ui:ProgressRing` and shared Fluent styles.
- **Tray flyout (`HoverWindow.xaml/.cs`)**: compact 340 px Fluent card anchored bottom-right (primary work area + DPI + auto-hide-taskbar offset), reused via Show/Hide, slide+fade in/out (~140–200 ms cubic ease), hides on deactivation (350 ms grace) or Escape, device identity/status, L·C·R battery with em dashes, capability-gated ANC quick pills, Open Dashboard button; FluentFlyout used only as visual/UX inspiration (no code, XAML or assets copied).
- **Tray/popups (`TrayIconManager`, `App.xaml.cs`, `ToastWindow`)**: left-click toggles flyout, right-click menu (Open Dashboard, Start with Windows with non-inverted VM toggle, Exit), cached/disposed tray icons, em-dash tooltip; flyout/toast share `PopupCardStyle` and theme resources; toast has connected/disconnected panels, slide+fade animation, placeholder fallback, unknown battery em dash, `ShowActivated=False` + `WS_EX_NOACTIVATE`/`WS_EX_TOOLWINDOW` to avoid focus stealing, and `ShowDisconnectedAsync` is wired; `--tray` skips opening the dashboard (startup registration unchanged and still opens the dashboard).

**Files changed**

- `.scratch/winmelody/issues/06-dashboard-and-flyout-ux-prototype.md`
- `App.xaml`, `App.xaml.cs`
- `MainWindow.xaml`, `MainWindow.xaml.cs`
- `HoverWindow.xaml`, `HoverWindow.xaml.cs`
- `ToastWindow.xaml`, `ToastWindow.xaml.cs`
- `UI/Tray/TrayIconManager.cs`
- `UI/ViewModels/MainViewModel.cs`, `UI/ViewModels/CapabilityPresentation.cs` (new)
- `UI/WindowPlacement.cs` (new)
- `Core/Models/DeviceCapabilities.cs`, `Core/Models/DeviceProfileLoader.cs` (minimal flags)
- `tools/catalog-check/Program.cs` (52 presentation checks)

**Launch / review**

```powershell
dotnet build
dotnet run --project tools\catalog-check\CatalogCheck.csproj
dotnet run                 # dashboard opens on launch; tray left-click = flyout, right-click = menu
dotnet run -- --tray       # optional: start hidden in the notification area (dashboard via tray)
```

Manual review checklist: connect OnePlus Buds 3 (`063C14`); check header/battery/em dashes, Noise Control main group + child level row, EQ labels/order, Spatial Audio, BassWave, Dual Connection, Wear Detection, Find Earbuds, Touch Controls summary, Device/App info, error InfoBar (toggle/trigger failure), disconnect state/toast, tray flyout quick ANC + Open Dashboard, theme/accent following Windows, and tray Exit. Selecting another catalog model name (or editing the catalog locally for a preview only) should hide unsupported cards.

**Verified**

- `dotnet build`: succeeded, 0 warnings, 0 errors (twice; after latest edits).
- `dotnet run --project tools\catalog-check\CatalogCheck.csproj`: `OK: 3743 catalog checks passed` (3691 existing + 52 presentation checks covering `063C14` ANC/EQ/spatial/bass/dual/touch/game-hidden, `066812` and `060410` minimal/partial models, `067414` game mode, empty/null/unrecognized capabilities and Default EQ fallback).
- Uncommitted temporary WPF harness (not part of the repo) instantiated `MainViewModel` with a fake `IPodManager`/`IEarbudAssetService`, connected a fake `063C14` profile, exercised ANC child/parent, EQ, bass, dual-device, wear, spatial, find-device, error InfoBar and disconnect paths, showed `MainWindow`/`HoverWindow`/`ToastWindow`, exercised flyout show/close animations, and logged **no WPF binding errors**; captured screenshots (dark theme, composited over #202020) confirmed dashboard, flyout and toast layout/icons.
- Brief real `BudsTrayApp.exe` launch smoke test (6 s): process stayed alive and responding, `MainWindow` title `WinMelody`, log showed normal startup only, no startup/XAML exceptions.

**Unverified / rough edges / follow-ups**

- Physical `063C14` hardware interactions (live ANC/EQ/spatial/bass/dual/wear/find commands, battery reports, real disconnect) were not exercised in this session; the app was only launched briefly and hardware behavior is driven by the existing Core/backend.
- Light-theme and mixed-DPI/multi-monitor/auto-hide-taskbar visual checks were not run on hardware; WPF-UI theme resources + `SystemThemeWatcher.Watch` and `Screen.WorkingArea`/`GetDpiForWindow` placement are in place but need visual verification with PerMonitorV2 (manifest is a follow-up).
- Toast stacking (two simultaneous popups) and fullscreen/game/DND suppression are not implemented; low-battery OS notification via Windows App SDK and global hotkeys/game-detection remain follow-ups.
- Touch-controls are read-only (remapping research-gated); dual-device v2 management is read-only; custom EQ editor is not surfaced; official artwork fetch path remains the existing runtime service with placeholder fallback.
- The default `SystemThemeWatcher`/`ThemesDictionary` initial dark theme is applied before any window opens; `--tray` startup without a window relies on the flyout watcher once shown.

### 2026-12-20 — native-look pass (theme, typography, flyout hierarchy, accessibility, encoding)

**Outcome by item**

1. **Theme follows Windows at startup.**
   - Investigated: `App.xaml` had a bootstrap `<ui:ThemesDictionary Theme="Dark" />`; `MainWindow` and `HoverWindow` called `SystemThemeWatcher.Watch(this)` (default backdrop `Mica` in WPF-UI 4.3), `ToastWindow` had no watcher, and the hardcoded dark was only replaced when a watched window applied the system theme (late/possibly wrong for toasts or `--tray`).
   - Fix: `App.OnStartup` now calls `ApplicationThemeManager.ApplySystemTheme(true)` (verified API in WPF-UI 4.3 XML/reflection) before `_host.StartAsync()` and before any window is created; `ThemesDictionary Theme="Dark"` remains only as bootstrap resources (documented in `App.xaml`) and is replaced synchronously so the first show uses Windows light/dark plus accent. `MainWindow` watches with `WindowBackdropType.Mica`, `HoverWindow` and `ToastWindow` watch with `WindowBackdropType.None` (layered popups must not receive DWM backdrops) and unwatch on closing, avoiding Watcher exceptions at handle destruction.
   - Runtime checks: harness forced `ApplicationThemeManager.Apply(ApplicationTheme.Light)` and verified dashboard/flyout/toast resolve light theme resources and readable text; live Light→Dark switch also verified via dynamic theme resources. Real machine is currently in Windows dark mode, so a real light-OS startup was not observed on hardware. Found that WPF-UI 4.3 `ui:TextBlock.Appearance` caches its foreground at creation and does not follow live theme changes (`#FF` stale vs `#E4000000`/`#FFFFFFFF` for dynamic resources); we kept `FontTypography` and bound `Foreground` to `{ui:ThemeResource ...}` so text updates live in both directions.

2. **Typography.**
   - Verified in installed WPF-UI 4.3 (`Wpf.Ui.xml` + assembly reflection): `Wpf.Ui.Controls.TextBlock` exists with `FontTypography` enum `Caption, Body, BodyStrong, Subtitle, Title, TitleLarge, Display` and `Appearance`/`TextColor` (`Primary/Secondary/Tertiary/Disabled`). No fallback was needed; all text in `MainWindow`, `HoverWindow` and `ToastWindow` now uses `ui:TextBlock` with verified `FontTypography` values (no ad-hoc `FontSize`/`FontWeight` text styling remains; only `SymbolIcon` sizes and layout dimensions use sizes).
   - Mapping: device title → `Subtitle` (dashboard) / `BodyStrong` (flyout, toast); status/values/section titles → `BodyStrong`; body/touch summaries/details values → `Body`; descriptions/labels/hints/battery labels → `Caption`; battery numbers → `Subtitle` dashboard/flyout and `BodyStrong` toast. Shared styles in `App.xaml` (`SectionTitleStyle`, `SecondaryTextStyle`, `BodyTextStyle`) now target `ui:TextBlock`; readable hints use Secondary instead of Tertiary.

3. **Flyout hierarchy.**
   - `Dashboard` button is now an icon-only ghost (`Appearance="Transparent"`, `Window24`, tooltip and `AutomationProperties.Name="Open WinMelody dashboard"`); the only `Primary` accent in `HoverWindow` is the selected ANC pill.
   - Flyout width changed 340 → 360 DIP (within the ~320–360 target) with 8,4 ANC pill padding so the 063C14 pills stay on one row; battery values use `Subtitle`; device name uses `BodyStrong` in a star-sized grid column with `TextTrimming=CharacterEllipsis` and tooltip. Harness measured `realme TechLife Buds T500 Pro` at 193.7 DIP fitting its 193.7 DIP column (no clipping) and screenshot-checked both themes.
   - DPI concepts: WPF layout is in DIPs so 100/125/150% scaling preserves the same layout; `WindowPlacement` already uses `Screen.WorkingArea` + `GetDpiForWindow` scaling. Skeleton blocks in the scanning card no longer use fixed 180/240 DIP widths; they stretch with right margins so they cannot clip at the 480 DIP minimum window width. Physical 125/150% multi-monitor placement remains a hardware review item.

4. **Flyout chrome evaluation (decision: keep custom layered card).**
   - Evidence: WPF-UI 4.3 exposes `WindowBackdropType` (`None, Auto, Mica, Acrylic, Tabbed`), `WindowBackdrop.ApplyBackdrop(Window, WindowBackdropType)`/`IsSupported`, `FluentWindow.WindowBackdropType`, and `SystemThemeWatcher.Watch` defaulting to `Mica`. DWM system backdrops require a non-layered top-level window; `HoverWindow`/`ToastWindow` use `AllowsTransparency="True"` for per-pixel rounded `PopupCardStyle` corners, `DropShadowEffect`, and whole-window slide/fade (`Window.Opacity` animations). Switching to a non-transparent Mica/Acrylic window would sacrifice the 140–200 ms fade or require a hard rectangular shadow/background shell, and `FluentWindow` chrome is unnecessary for a titlebar-less popup. Decision: keep the layered custom `PopupCardStyle` card (opaque `SolidBackgroundFillColorSecondaryBrush` works in light/dark), keep `Dashboard` on `Mica`, and pass `WindowBackdropType.None` to the popup theme watchers so theme/accent still follow Windows without DWM backdrop attempts.

5. **Accessibility and state hygiene.**
   - Added `AutomationProperties.Name` to Left/Case/Right battery `ProgressBar`s (dashboard and flyout), connection status dot/pill and flyout dot (bound to status text), title-bar device ComboBox and Refresh button, spatial-audio ComboBox, all setting toggles, flyout icon-only Dashboard button, and decorative-images naming where useful. WPF-UI 4.3 title-bar caption buttons (`PART_MinimizeButton`, `PART_MaximizeButton`, `PART_CloseButton`, `PART_HelpButton`) and the InfoBar dismiss button are icon-only template controls with empty automation names; `MainWindow` code-behind now labels them when loaded/visible (`Minimize WinMelody`, `Maximize or restore WinMelody`, `Hide WinMelody to tray`, `WinMelody help`, `Dismiss error notification`). Harness verified UI Automation peer names for InfoBar and title-bar buttons, flyout Dashboard button, and battery/status names.
   - Replaced the `HoverWindow` disconnected-hint style-trigger hack with `MainViewModel.ShowDisconnectedHint => !IsConnected`, notified with connection state changes; harness verified hidden when connected and visible after disconnect.

6. **Encoding check.**
   - Byte-level check: `MainWindow.xaml` ellipsis is valid UTF-8 `e2 80 a6` (U+2026); `App.xaml`, `MainWindow.xaml`, `HoverWindow.xaml`, `ToastWindow.xaml` decode as UTF-8 without BOM, zero U+FFFD and zero mojibake markers. The earlier replacement glyphs were console-output artifacts only.

**Verification for this pass**

- `dotnet build`: succeeded, 0 warnings, 0 errors.
- `dotnet run --project tools\catalog-check\CatalogCheck.csproj`: `OK: 3743 catalog checks passed`.
- Temporary fake-`IPodManager` WPF harness run twice (forced Light theme and native Dark theme): `UI CHECK OK`, **no binding errors** in either theme; exercised command paths, flyout open/close animations, long model name fit, `ShowDisconnectedHint` visibility, accessibility names, and forced light/dark live theme switching; screenshots reviewed for dashboard, flyout (connected/long-name/disconnected), toast and empty state in both themes.
- Brief real `BudsTrayApp.exe` launch (6 s): responsive, `WinMelody` window alive, normal startup log only (machine in Windows dark mode).

**Remaining review items**

- Physical `063C14` review of live ANC/EQ/spatial/bass/dual/wear/find commands, battery reports, disconnect transitions and tray click/Escape/DPI behaviour remains for the user.
- A real Windows light-mode first launch and live OS theme toggle should be observed on hardware (harness forced light theme because the test machine is dark); mixed-DPI/multi-monitor/auto-hide-taskbar placement still needs visual confirmation with a PerMonitorV2 manifest (follow-up).
- Existing follow-ups unchanged: toast stacking/fullscreen-DND suppression, hotkeys/game detection, low-battery OS notification via Windows App SDK, touch remapping/dual-device v2 management, custom EQ editor, official artwork fallback.

### 2026-12-20 — popup chrome fix: opaque 8px edge, zero transparent band (flyout + toast)

**Scope and user feedback**

- Feedback: the compact dashboard/tray flyout had a washed semi-transparent border and over-rounded corners. A later report about a wide transparent edge was clarified to refer to the compact flyout (`HoverWindow`), not the main Mica window; `MainWindow.xaml/.cs` was left untouched on that correction. `ToastWindow` shared the same `PopupCardStyle`, `Margin="10"` band and `DropShadowEffect`, so the same fix was applied to both popups.

**Opaque stroke chosen (verified from WPF-UI 4.3 theme dictionaries)**

- Inspected actual WPF-UI 4.3 theme brush values in both themes: `ControlStrokeColorDefaultBrush` = `#12FFFFFF` (A=18) dark / `#0F000000` (A=15) light; `DividerStrokeColorDefaultBrush` = `#15FFFFFF` (A=21) / `#0F000000` (A=15); `ControlStrokeColorSecondaryBrush` = `#18FFFFFF` (A=24) / `#29000000` (A=41) — all translucent. `CardStrokeColorDefaultSolidBrush` is opaque (`#FF1C1C1C` / `#FFEBEBEB`) but equals the old dark surface, so it cannot serve as an edge.
- Chosen opaque built-in theme brushes in `App.xaml` `PopupCardStyle`: background `SolidBackgroundFillColorQuarternaryBrush` = **`#FF2C2C2C` dark / `#FFFFFFFF` light (A=255 in both)**; 1px border `SolidBackgroundFillColorBaseAltBrush` = **`#FF0A0A0A` dark / `#FFDADADA` light (A=255 in both)**. Both follow light/dark automatically via WPF-UI dynamic theme resources.
- Outer corner radius changed `12` → `8`, matching verified WPF-UI `PopupCornerRadius` (`8,8,8,8`). `BorderThickness` stays `1`.

**Shadow / transparent band / animation / placement**

- Removed the `DropShadowEffect` (`BlurRadius=18`, `ShadowDepth=4`, `Opacity=0.35`) and the `Margin="10"` transparent band from both `HoverWindow` and `ToastWindow`; `RootCard` now fills the whole popup window (0 DIP transparent margin).
- Slide/fade preserved without clipping by animating the whole opaque window's `Top` (±8 DIP in / +6 DIP out) plus `Opacity` (180–200 ms ease-out in, 140–180 ms ease-in out), instead of translating a card inside margin. No transparent allowance is needed and the window moves as one piece; harness sampled mid-show `Top=41.95` DIP between 48 and 40, confirming the slide animates; `HoverWindow` restores its resting `Top` after closing animation for reuse.
- Placement: `WindowPlacement.PlaceBottomRight` uses `ActualWidth/ActualHeight` and `marginDip=12`; since the window now equals the card bounds, the visual gap is exactly 12 DIP (previously 22 DIP because of the 10 DIP card margin). No formula change needed; measured toast gap to the primary working area in harness was right 18 px / bottom 17 px at 150% DPI (12 DIP target, 1 px rounding).
- Added `DWMWA_BORDER_COLOR = DWMWA_COLOR_NONE` (attribute 34, `0xFFFFFFFE`) in `WindowPlacement.MakeToolWindow` / `MakeToolWindowNoActivate` so Windows 11 stops overlaying a translucent active-window outline on top of the opaque card border; first edge pixels in screen captures are now the chosen opaque border colors.

**Measured band widths (screenshots over a magenta backdrop at 150% DPI)**

- **Before:** `HoverWindow` window 360 DIP / `RootCard` 340 DIP due `Margin=10` → **10 DIP (15 physical px) transparent band on every side**, plus the `DropShadowEffect` halo drawn into the band and a separate translucent DWM window outline outside the card (capture: window edge x=24, card interior began x=41). `ToastWindow` had the same 10 DIP band (window 320 DIP / card 300 DIP).
- **After:** window equals card (`HoverWindow` render capture 360 px wide = 360 DIP; `ToastWindow` 320 px = 320 DIP). Screen-capture background-band scan at left/right/top/bottom = **0/0/0/0 physical px** for flyout and **0/0/0/0–1 px** for toast (1 px is the fractional-DPI/rounded-corner edge antialias), with first opaque pixels `(10,10,10)` = `#0A0A0A` dark and `(218,218,218)` = `#DADADA` light. Corner inset measured ~9–11 physical px, consistent with an 8 DIP radius (~12 px at 150% DPI). Light and dark screenshots reviewed for flyout connected/disconnected and toast connected/disconnected; no see-through border, no halo.

**Radii inventory after fix**

- `PopupCardStyle` (flyout + toast outer card): **8** (verified WPF-UI `PopupCornerRadius=8`).
- `HoverWindow` / `ToastWindow`: no other explicit `CornerRadius`; all inner controls (buttons/pills/inputs) use WPF-UI defaults — verified `ControlCornerRadius = 4,4,4,4` and `OverlayCornerRadius = 4,4,4,4` in both themes.
- `MainWindow` was audited but intentionally left untouched per the scope correction. Noted for a later dashboard-only polish item: status pill `CornerRadius=12` and inner battery/artwork/submenu surfaces at `8` exceed the nested-surface guideline; no changes made in this pass.

**Files changed**

- `App.xaml` (popup surface, opaque border, radius 8)
- `HoverWindow.xaml`, `HoverWindow.xaml.cs` (zero margin, no shadow, window-Top slide/fade)
- `ToastWindow.xaml`, `ToastWindow.xaml.cs` (zero margin, no shadow, window-Top slide/fade)
- `UI/WindowPlacement.cs` (DWM border suppression for tool windows; placement math verified unchanged)
- `.scratch/winmelody/issues/06-dashboard-and-flyout-ux-prototype.md`

**Verification**

- `dotnet build`: succeeded, 0 warnings, 0 errors.
- `dotnet run --project tools\catalog-check\CatalogCheck.csproj`: `OK: 3743 catalog checks passed`.
- Fake-`IPodManager` WPF harness run in Dark and forced Light: `UI CHECK OK`, **no binding errors**; showed flyout and toast over a magenta desktop backdrop, captured connected and disconnected states for both, verified flyout slide/close animation and placement gap, and verified border/background pixels above. Previously passing checks (063C14 sections, commands, accessibility names, `ShowDisconnectedHint`, long name fit) still pass.
- Brief real `BudsTrayApp.exe` launch (5 s): responsive, `WinMelody` window alive, no startup errors.

**Remaining review items**

- Physical 063C14 review of live controls/battery/wear/disconnect and tray interactions remains for the user.
- Real Windows light-mode desktop and mixed-DPI/multi-monitor/auto-hide-taskbar visual check remain; the harness forced Light theme and used a magenta backdrop.
- Dashboard-only radius polish (status pill 12 / inner surfaces 8) and prior follow-ups (toast stacking/DND, hotkeys/game detection, Windows App SDK notifications, PerMonitorV2 manifest, touch remapping, dual-device v2, custom EQ, artwork fallback) remain open.

### 2026-12-20 — approved and resolved

- User reviewed the ticket 06 prototype on 2026-12-20 and chose "Approve and resolve ticket 06". Approval covers commits `7b8ef7f` (capability-driven dashboard, flyout and connect states prototype), `3065aa7` (native Windows theme, WPF-UI typography and flyout polish) and `d43d37e` (opaque Fluent 8 popup chrome for flyout and toast).
- Ticket resolved. Remaining open items are the known follow-ups: toast stacking and DND suppression, global hotkeys/game detection, PerMonitorV2 manifest, touch remapping gated by the backend, and hardware-only checks for `063C14` and multi-monitor DPI.
