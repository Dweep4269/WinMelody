# WinMelody

WinMelody is a Windows 11 companion for OPPO, OnePlus and realme Bluetooth earbuds: battery and wear status, noise cancelling, EQ and sound modes, and the Windows desktop integration that the phone-only HeyMelody app does not provide.

> **Status: early prototype.** WinMelody is at the beginning of a staged rebuild. The current source tree is a working WPF/.NET 8 tray prototype whose backend (`Core/`) is a port of [OppoPodsManager](https://github.com/Zhaoyi-ya/OppoPodsManager) and whose device data (`Data/device-catalog.json`) is WinMelody's own normalised catalog derived from the official `com.oplus.melody` 16.9.0 metadata. The UI, backend independence and device verification are all still in progress; see [Status and limitations](#status-and-limitations).

## Roadmap

Delivery is planned in stages across a six-phase vision, with a backend-independence strand running alongside rather than at the end. The authoritative plan is the wayfinder map in [`.scratch/winmelody/map.md`](.scratch/winmelody/map.md), with one decision ticket per open question under [`.scratch/winmelody/issues/`](.scratch/winmelody/issues/).

In summary:

- **Design first.** Settle the capability-driven dashboard, tray flyout and connect/disconnect states with a rough Fluent 2 / WPF-UI prototype reviewed by the user, with optional Figma iterations.
- **Verified 114-model catalog.** Every OPPO (57), OnePlus (31) and realme (26) model in the adopted catalog stays capability-driven with manual model override; only OnePlus Buds 3 (`063C14`, colour `3`) has hardware proof today.
- **Research before replacing.** Open research tickets cover device-catalog reconstruction, protocol coverage, touch/key remapping feasibility, official artwork and colour resolution, and Windows 11 integration mechanisms.
- **Full parity, minus wear auto-pause.** Feature parity with OppoPodsManager is the target, except wear-detection media auto-pause. Touch/key remapping is in scope only if protocol research shows it is feasible.
- **Backend independence.** The device catalog is already WinMelody's own normalised catalog derived from primary-source metadata; replace the remaining ported `Core/` incrementally behind the existing seams with an independently reconstructed backend, then move off GPL-3.0 once no GPL-derived code remains.

What each of those means in practice is still being worked out ticket by ticket in the map and issues; this README is orientation, not the plan itself.

## Status and limitations

This repository was bootstrapped publicly from its first commit; expect rough edges.

- **One test device.** Development and hardware testing assume a single OnePlus Buds 3 (`063C14`, colour `3`). The other 113 models are capability-driven from the adopted catalog but have not been verified on hardware.
- **UI is a prototype.** The current WPF-UI 4.3 windows (dashboard, hover card, connect toast) predate the planned Fluent 2 UX prototype and will be reworked.
- **Ported backend.** `Core/` still derives from OppoPodsManager (GPL-3.0) and is the subject of the replacement plan; the device catalog is already WinMelody's own normalised catalog derived from the official `com.oplus.melody` 16.9.0 metadata.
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
| `Data/` | Embedded WinMelody normalised device catalog (`device-catalog.json`: 114 models, 41 EQ labels, provenance metadata), loaded as a manifest resource. |
| `tools/` | Catalog generator (`build_device_catalog.py`), its local primary-source workflow (`tools/README.md`) and offline catalog checks (`tools/catalog-check/`). |
| `Assets/` | Original WinMelody assets; currently the neutral placeholder image. |
| `heymelody_images/` | Project-authored reverse-engineering notes and downloader utility for HeyMelody assets. Contains no downloaded assets. |
| `.scratch/winmelody/` | Public wayfinder map and decision tickets (local-markdown issue tracker). Sanitised research reports under `.scratch/winmelody/research/` are published alongside their resolved tickets; raw captures stay untracked. |
| `docs/` | Agent skill docs (`docs/agents/`) and architecture decision records (`docs/adr/`). |
| `sampleui.png` | Early UI mockup by the project author. |

Not tracked and never published: `sources/`, `resources/`, `OppoPodsManager-main/`, `*.apk`, build output (`bin/`, `obj/`), logs, Python caches, raw HCI/Bluetooth captures, downloaded asset packages and the old `heymelody_images/melody_ui_img_capsule.*` files. They stay on the local disk for research only and are listed in `.gitignore`. Research reports under `.scratch/winmelody/research/` are different: they are project notes, tracked publicly alongside their tickets once sanitised (no long verbatim decompiled excerpts, proprietary assets, raw captures, personal device identifiers or logs).

## Provenance and credits

WinMelody is a modified, ported derivative of **[OppoPodsManager](https://github.com/Zhaoyi-ya/OppoPodsManager)**, Copyright (C) 2026 Zhaoyi-ya, licensed under GPL-3.0.

- `Core/` is ported and adapted from OppoPodsManager's backend.
- `Data/device-catalog.json` is WinMelody's own normalised catalog derived from the official `com.oplus.melody` 16.9.0 whitelist metadata and EQ label table; it is not copied from OppoPodsManager. The earlier GPL-derived `Data/DeviceModels.json` and `Data/EqModeNames*.json` files were retired by ticket 12.
- WinMelody adds a new WPF/.NET 8 shell, tray experience, placeholder asset, catalog generator and documentation.

See [`NOTICE`](NOTICE) for the full attribution and modification statement. WinMelody is its own application, not a fork of OppoPodsManager, and the project does not contact or seek exceptions from the upstream maintainer.

## Licence and planned transition

WinMelody is licensed under **GPL-3.0** (see [`LICENSE`](LICENSE)) for as long as any ported `Core/` code or other GPL-derived file remains in the tree. The device catalog has already been replaced by WinMelody's own normalised catalog; the ported backend is still GPL-derived.

The planned route off GPL-3.0 is **primary-source reconstruction**: the device catalog is done (114 models + EQ labels, with a reproducible generator); the remaining work is replacing the ported `Core/` backend incrementally behind the existing seams (`IPodManager`, `IPodTransport`, `DeviceProfileLoader`, and so on) with independently reconstructed code and hardware captures. The licence can switch only after every GPL-derived code file is gone; commits and releases that already contain the port remain GPL-3.0 forever. The engineering rationale is recorded in [`docs/adr/0001-backend-provenance-and-licence-transition.md`](docs/adr/0001-backend-provenance-and-licence-transition.md); it is not legal advice.

## Proprietary material

WinMelody does **not** distribute the HeyMelody or `com.oplus.melody` APKs, decompiled sources, extracted resources, raw decrypted whitelists, extracted artwork packages or logs. Those files exist only on the maintainer's local disk for research and are excluded from version control. The committed catalog is a transformed, normalised data file with provenance metadata, produced by `tools/build_device_catalog.py` from local primary-source files. The bundled placeholder image is original procedural artwork created for WinMelody.
