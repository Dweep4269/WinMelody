# Windows 11 Integration Feasibility

Type: research
Status: resolved

## Question

Which mechanisms work for an unpackaged .NET 8 WPF app for taskbar flyout/tray host, global hotkeys, game-mode detection, connect popup/notifications and auto-start, with what pitfalls?

## Answer

- **Verdict:** all six integration areas are feasible for an unpackaged .NET 8 WPF app on Windows 11 without MSIX. One area is materially broken today: `Core/Helpers/ToastHelper.cs` calls raw WinRT toasts without the AUMID shortcut + COM activator registration Microsoft requires for desktop apps, so battery-warning toasts are documented not to display.
- **Tray host / flyout:** WinForms `NotifyIcon` host plus a separate WPF flyout window; add a `PerMonitorV2` app manifest; anchor from `Shell_NotifyIconGetRect` (or `Screen.PrimaryScreen.WorkingArea` + `GetDpiForWindow`); click-summoned flyouts use `ShowActivated=true` and hide on `Deactivated`. WPF-UI 4.3 has no tray/flyout API; the prototype is currently System-DPI-aware with no manifest.
- **Global hotkeys:** `RegisterHotKey` + `WM_HOTKEY` on a dedicated hidden `HwndSource`, `MOD_NOREPEAT`, capture UI via `KeyInterop.VirtualKeyFromKey`; conflict surfaces as Win32 error 1409. Fallback is thread hotkeys with `ComponentDispatcher.ThreadPreprocessMessage`; no low-level hooks needed.
- **Game-mode detection:** no documented public "game running / Game Mode on" API exists. Use a layered heuristic: fullscreen foreground-window geometry (`GetForegroundWindow` / `MonitorFromWindow` / `GetMonitorInfo` / `DwmGetWindowAttribute`) plus polled `SHQueryUserNotificationState`, with an optional user process allowlist. `Windows.Gaming.UI.GameList` requires package capability; the registry Game Mode key is undocumented.
- **Connect/disconnect popup:** keep the custom WPF `ToastWindow`, hardened: non-activating, per-monitor placement, stacking, suppressed during fullscreen, full-screen D3D and Do Not Disturb. It is the only option that matches the device-art design and needs zero registration unpackaged.
- **OS toasts/notifications:** use Windows App SDK `Microsoft.Windows.AppNotifications.AppNotificationManager` (its `Register()` handles AUMID/COM for unpackaged apps); fallback is raw WinRT `ToastNotificationManager` with a Start-menu shortcut carrying the AUMID + COM activator, or a custom WPF popup. `ToastNotificationManager` is UWP/maintenance-only.
- **Run at startup:** keep `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` with a `--tray` argument (no admin, visible in Settings → Apps → Startup) and verify effective state; no packaging needed. Task Scheduler `RunLevel=HIGHEST` needs elevated registration, not a package.
- **Packaged vs unpackaged:** no area requires MSIX; only `GameList`, `StartupTask` and OS identity-dependent features genuinely require a package.
- **Prototype must test:** DPI and multi-monitor anchoring, hidden-`HwndSource` hotkey lifetime/conflicts, fullscreen/elevated-game/Game Bar edge cases, notification-state transitions, unpackaged toast behaviour, and `--tray` argument handling. The OS notification mechanism choice is recorded in the map's fog.
- [Full report](../research/05-windows-11-integration-feasibility.md)
