# WinMelody — Wayfinder Map

## Destination

A build-ready route for WinMelody: a public, capability-driven Windows 11 companion covering the verified 114-model OPPO/OnePlus/realme catalog (extendable as new primary sources appear), delivered in stages across the six-phase vision, with an independently reconstructed backend and device database replacing the GPL-3.0 port.

## Notes

- **Stack:** WPF / .NET 8, Windows 11, Fluent 2 / WPF-UI 4.3, MVVM.
- **Product shape:** our own app, not a fork of OppoPodsManager.
- **Licensing and repo:** public GitHub repo from commit 1; GPL-3.0 applies while the ported `Core/` and byte-identical `Data/*.json` remain; planned transition off GPL-3.0 only after every GPL-derived file is replaced.
- **UX:** UI via prototype; optional Figma edits from the user inform later iterations.
- **Hardware truth:** OnePlus Buds 3 (`063C14`, colour `3`) is the only assumed test device; all models in the adopted 114-model catalog (OPPO 57, OnePlus 31, realme 26) are capability-driven; manual model override stays available.
- **Tracker and docs:** tracker in `.scratch/winmelody/` (local markdown); agent docs in `docs/agents/`; glossary in `CONTEXT.md`; ADRs in `docs/adr/`.
- **Research reports** live in `.scratch/winmelody/research/` and are linked from resolved tickets once sanitised; raw captures stay untracked.
- **Never publish:** HeyMelody APK, decompiled sources, extracted resources, `OppoPodsManager-main/` snapshot, official artwork, logs.
- **Do not contact the OppoPodsManager developer.**
- **Settled user decisions:**
  - Q0a — Motivation: licensing + portfolio; usage/distribution first.
  - Q0b — Route: research-first route D; incremental independence rather than a rewrite before launch.
  - Q1A — Scope: staged full six-phase vision plus a backend-independence strand.
  - Q2A — Coverage (original target): all 137 models capability-driven, with `063C14` colour `3` as hardware proof and manual model override. Superseded on 2026-12-20 by the catalog rule below: the verified 114-model catalog is adopted and remains extendable.
  - Q3C — Parity: full parity with OppoPodsManager except wear-detection media auto-pause; touch/key remapping is in scope, research-gated.
  - Q4A — UX: prototype-first, with optional Figma iterations from the user.
  - Q5C — Repo: public GitHub always, from the first commit.
  - Q6A — Tracker: local markdown tracker under `.scratch/winmelody/`.
  - Catalog rule (2026-12-20) — test `com.oplus.melody` 16.7.0; it gave 112 models < 114, so adopt the verified 114-model `com.oplus.melody` 16.9.0 catalog.
- **Consult every session:** `docs/agents/issue-tracker.md`, `docs/agents/domain.md`, `CONTEXT.md`, `docs/adr/`.

## Decisions so far

- [Device Catalog Reconstruction from HeyMelody](issues/01-device-catalog-reconstruction-from-heymelody.md): HeyMelody 116.9.0 bundles an AES-256-GCM+GZIP encrypted 82-model export catalog (OPPO 52, OnePlus 30, no realme) whose key derives from the APK signing cert; 82-model catalog + EQ labels are regenerable; the current 137-model Data/DeviceModels.json is not from 116.9.0, so rebuilding 137 models needs another primary source (likely com.oplus.melody 16.7/16.8). Note sources/resources in the workspace are 116.5.0, not 116.9.0.
- [Protocol Reconstruction Coverage from HeyMelody](issues/02-protocol-reconstruction-coverage-from-heymelody.md): 116.9.0 establishes the request side of OPOv1 and 0xAA varint/TLV link framing for the full parity surface; no HELLO/REGISTER auth exists in the official Java path; response/event routing needs 063C14 captures; the ported backend has wrong GATT/RFCOMM UUIDs, single-frame codec limits and several payload/parse bugs.
- [Touch/Key Remapping Feasibility](issues/03-touch-key-remapping-feasibility.md): INCLUDE — query 0x0108/0x8108, set 0x0401/0x8401 gated by capability bit 3; 063C14 has control/callControl definitions; the port wrongly gates on a nonexistent keyFunction JSON flag and uses 0x0402; runtime still needs a 063C14 probe/write test.
- [Official Artwork and Colour Resolution](issues/04-official-artwork-and-colour-resolution.md): Color ID comes from the earbud via 0x010B/0x810B (063C14 has no catalog defaultColor; never assume colour 3 from catalog); 116.9.0 uses versionCode 16009000/channel 2 and different eu/us keys, SHA-256 mismatch must reject the ZIP, popup goes through personalize/get_default_theme; hardware reply and live server tolerance unverified.
- [Windows 11 Integration Feasibility](issues/05-windows-11-integration-feasibility.md): all six areas are feasible unpackaged (NotifyIcon + separate WPF flyout with PerMonitorV2 manifest and physical-pixel anchoring; RegisterHotKey on a hidden HwndSource; fullscreen/notification-state heuristic for game detection; custom WPF popup; Windows App SDK AppNotificationManager for OS toasts — current raw WinRT ToastHelper is broken; HKCU Run with --tray); prototype must test DPI/multi-monitor/toast/game edge cases.
- [Supplied App Catalog Extraction and Comparison](issues/10-supplied-app-catalog-extraction-and-comparison.md): com.oplus.melody 16.9.0 base.apk bundles an AES-256-GCM+GZIP encrypted 114-model whitelist (OPPO 57, OnePlus 31, realme 26) covering all 82 HeyTap 116.9.0 IDs plus 32; Realme Link 5.8.811 has no whitelist (31 Realme RUS UI configs + cloud endpoints only); exact 137-model Data reconstruction from supplied apps is not possible (112 shared, 2 melody-only, 25 Data-only, only 8/112 exact), but the 114-model realme-inclusive catalog + EQ labels are reconstructable; a com.oplus.melody 16.7/16.8.x APK is still needed to test exact 137 reproduction.
- [com.oplus.melody 16.7.0 Catalog Extraction and Comparison](issues/11-melody-167-catalog-extraction-and-comparison.md): 16.7.0 decrypts to 112 entries (OPPO 56, OnePlus 31, realme 25), a strict subset of 16.9.0's 114; it does NOT reproduce the 137-model Data/DeviceModels.json (112 shared, 0 unique, 25 Data-only, 8/112 exact; global vs China btDelayReport; older capability values); Data likely came from a China/ColorOS 16.8.x build; 16.7.0 adds no models, so 114 remains the max verified coverage.
- [Catalog Parity Target and 137-Model Source](issues/08-catalog-parity-target-and-137-model-source.md): user rule applied — adopt the verified 114-model com.oplus.melody 16.9.0 catalog (OPPO 57, OnePlus 31, realme 26) + 41-case EQ labels as WinMelody's own normalised device database; 25 Data-only models dropped, 2 added; follow-up implementation in ticket 12; GPL-3.0 remains until all GPL-derived files are replaced (ADR-0001).
- [Adopt 114-Model Catalog as Device Database](issues/12-adopt-114-model-catalog-as-device-database.md): `Data/DeviceModels.json` + `Data/EqModeNames*.json` retired and replaced by WinMelody's normalised `Data/device-catalog.json` (114 models, 41 English EQ labels, provenance metadata) generated by `tools/build_device_catalog.py`; `DeviceProfileLoader`/`DeviceCapabilities` adapted (063C14 profile retained, 06E010 modeType 41 + overrides resolved); `dotnet build` clean and `tools/catalog-check` 3691 checks pass; NOTICE/ADR-0001/CONTEXT updated, GPL-3.0 still applies because ported `Core/` remains.

## Not yet specified

- Connection lifecycle and multi-device behaviour: auto-reconnect, polling cadence, concurrent transports, persistence of selection and state across restarts.
- Windows 11 extras behaviour: global hotkey defaults, game-detection rules, connect popup/notification UX and auto-start defaults.
- Artwork caching and failure states in the UI (missing package, failed fetch, unknown colour, offline).
- Verification approach for models other than `063C14` (how to gain confidence across the other 113 models without hardware proof).
- Packaging, installer, code signing, update mechanism, and the final licence and cleanup once GPL-3.0 is exited.
- Touch-remapping UX and write-safety behaviour (research says include; hardware probe pending).
- OS notification mechanism choice (Windows App SDK AppNotificationManager dependency vs custom WPF popup/raw WinRT shortcut).

## Out of scope

- Wear-detection media auto-pause.
- Hardware-verified claims for models other than `063C14`, or hard-wiring the app to `063C14`.
- Forking OppoPodsManager or asking its developer for a licence exception.
- Redistributing the HeyMelody APK, decompiled sources, extracted resources or official artwork packages.
