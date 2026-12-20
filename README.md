# WinMelody

WinMelody is a Windows 11 companion for OPPO, OnePlus and realme Bluetooth earbuds: battery and wear status, noise cancelling, EQ and sound modes, and the Windows desktop integration that the phone-only HeyMelody app does not provide.

> **Status: early prototype.** WinMelody is at the beginning of a staged rebuild. The current source tree is a working WPF/.NET 8 tray prototype whose backend (`Core/`) and device data (`Data/`) are a port of [OppoPodsManager](https://github.com/Zhaoyi-ya/OppoPodsManager). The UI, backend independence and device coverage are all still in progress; see [Status and limitations](#status-and-limitations).

## Roadmap

Delivery is planned in stages across a six-phase vision, with a backend-independence strand running alongside rather than at the end. The authoritative plan is the wayfinder map in [`.scratch/winmelody/map.md`](.scratch/winmelody/map.md), with one decision ticket per open question under [`.scratch/winmelody/issues/`](.scratch/winmelody/issues/).

In summary:

- **Design first.** Settle the capability-driven dashboard, tray flyout and connect/disconnect states with a rough Fluent 2 / WPF-UI prototype reviewed by the user, with optional Figma iterations.
- **All 137 models.** Every OPPO, OnePlus and realme model in the device catalog stays capability-driven with manual model override; only OnePlus Buds 3 (`063C14`, colour `3`) has hardware proof today.
- **Research before replacing.** Open research tickets cover device-catalog reconstruction, protocol coverage, touch/key remapping feasibility, official artwork and colour resolution, and Windows 11 integration mechanisms.
- **Full parity, minus wear auto-pause.** Feature parity with OppoPodsManager is the target, except wear-detection media auto-pause. Touch/key remapping is in scope only if protocol research shows it is feasible.
- **Backend independence.** Replace the ported `Core/` and byte-identical `Data/*.json` incrementally behind the existing seams with a backend and device database reconstructed from primary sources, then move off GPL-3.0 once no GPL-derived code or data remains.

What each of those means in practice is still being worked out ticket by ticket in the map and issues; this README is orientation, not the plan itself.

## Status and limitations

This repository was bootstrapped publicly from its first commit; expect rough edges.

- **One test device.** Development and hardware testing assume a single OnePlus Buds 3 (`063C14`, colour `3`). The other 136 models are capability-driven from the ported catalog but have not been verified on hardware.
- **UI is a prototype.** The current WPF-UI 4.3 windows (dashboard, hover card, connect toast) predate the planned Fluent 2 UX prototype and will be reworked.
- **Ported backend.** `Core/` and `Data/*.json` still derive from OppoPodsManager (GPL-3.0) and are the subject of the replacement plan.
- **Official artwork is not bundled.** A newly drawn neutral placeholder (`Assets/placeholder_earbuds.png`) is shown when no cached image exists. The ported `Core/Services/EarbudAssetService.cs` still contains a runtime asset-fetch path; whether and how artwork fetching survives is an open research question.
- **Windows 11 extras are not built yet.** Taskbar/flyout hosting, global hotkeys, game-mode detection, connect popups, notifications and auto-start are planned and under research; today there is only a basic tray icon, hover card and toast.
- **No installer or releases.** Run from source with the .NET 8 SDK.
- **Out of scope:** wear-detection media auto-pause, hardware-verified claims for models other than `063C14`, and any fork of or licence exception from OppoPodsManager.

## Requirements

- Windows 11 (x64)
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- Bluetooth adapter and earbuds paired through Windows Settings (WinMelody does not handle pairing itself)

## Build and run

```powershell
# from the repository root
dotnet build
dotnet run
```

The project targets `net8.0-windows10.0.19041.0` with `win-x64` and produces `BudsTrayApp.exe` (the assembly name is kept from the prototype).

## Architecture overview

| Path | Role |
| --- | --- |
| `Core/` | Ported backend: Bluetooth providers, Windows transport (`Gatt`, `RFCOMM/SPP`), framing and packet dispatch, protocol services, `IPodManager` / `PodManager`, device-profile loading, models and helpers. |
| `UI/` | WPF presentation layer: `MainViewModel` and tray icon manager. Top-level `MainWindow`, `HoverWindow` and `ToastWindow` complete the current shell. |
| `Data/` | Embedded device catalog (`DeviceModels.json`) and EQ mode-name tables (`EqModeNames*.json`), loaded as manifest resources. |
| `Assets/` | Original WinMelody assets; currently the neutral placeholder image. |
| `heymelody_images/` | Project-authored reverse-engineering notes and downloader utility for HeyMelody assets. Contains no downloaded assets. |
| `.scratch/winmelody/` | Public wayfinder map and decision tickets (local-markdown issue tracker). Sanitised research reports under `.scratch/winmelody/research/` are published alongside their resolved tickets; raw captures stay untracked. |
| `docs/` | Agent skill docs (`docs/agents/`) and architecture decision records (`docs/adr/`). |
| `sampleui.png` | Early UI mockup by the project author. |

Not tracked and never published: `sources/`, `resources/`, `OppoPodsManager-main/`, `*.apk`, build output (`bin/`, `obj/`), logs, Python caches, raw HCI/Bluetooth captures, downloaded asset packages and the old `heymelody_images/melody_ui_img_capsule.*` files. They stay on the local disk for research only and are listed in `.gitignore`. Research reports under `.scratch/winmelody/research/` are different: they are project notes, tracked publicly alongside their tickets once sanitised (no long verbatim decompiled excerpts, proprietary assets, raw captures, personal device identifiers or logs).

## Provenance and credits

WinMelody is a modified, ported derivative of **[OppoPodsManager](https://github.com/Zhaoyi-ya/OppoPodsManager)**, Copyright (C) 2026 Zhaoyi-ya, licensed under GPL-3.0.

- `Core/` is ported and adapted from OppoPodsManager's backend.
- `Data/DeviceModels.json` and `Data/EqModeNames*.json` derive from OppoPodsManager's data files.
- WinMelody adds a new WPF/.NET 8 shell, tray experience, placeholder asset and documentation.

See [`NOTICE`](NOTICE) for the full attribution and modification statement. WinMelody is its own application, not a fork of OppoPodsManager, and the project does not contact or seek exceptions from the upstream maintainer.

## Licence and planned transition

WinMelody is licensed under **GPL-3.0** (see [`LICENSE`](LICENSE)) for as long as any GPL-derived `Core/` code or byte-identical `Data/*.json` remains in the tree.

The planned route off GPL-3.0 is **primary-source reconstruction**: regenerate the device catalog and protocol layer independently from primary sources and own hardware captures, then replace the ported modules incrementally behind the existing seams (`IPodManager`, `IPodTransport`, `DeviceProfileLoader`, and so on). The licence can switch only after every GPL-derived code and data file is gone; commits and releases that already contain the port remain GPL-3.0 forever. The engineering rationale is recorded in [`docs/adr/0001-backend-provenance-and-licence-transition.md`](docs/adr/0001-backend-provenance-and-licence-transition.md); it is not legal advice.

## Proprietary material

WinMelody does **not** distribute the HeyMelody APK, decompiled sources, extracted resources or official artwork packages. Those files exist only on the maintainer's local disk for research and are excluded from version control. The bundled placeholder image is original procedural artwork created for WinMelody.
