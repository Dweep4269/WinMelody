# Dashboard and Flyout UX Prototype

Type: prototype
Status: claimed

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
