# buds-native-android — Wayfinder Map

## Destination

OnePlus Buds 3 (`063C14`, colour `3`) controls on the user's rooted Pixel with a Pixel-Buds-like native feel, delivered as a Tier B hybrid: a Kotlin/Compose app that fully works unrooted (OPOv1 client, capability-gated controls UI, live state sync), plus an optional Vector (Xposed) module hooking SystemUI/Settings/Nearby only for the privilege-blocked native surfaces (native device-card battery including case, Settings device-detail entry, companion-app redirect).

## Notes

- **Separate effort from WinMelody.** WinMelody (Windows companion) has its own tracker at `.scratch/winmelody/`; this effort shares protocol knowledge only. Concurrency constraint: one control channel at a time per host (`063C14` is `multiDevicesConnect: 1`), so the phone app and a Windows client compete for the buds' SPP/GATT link.
- **Protocol source:** WinMelody `.scratch/winmelody/research/02-protocol-reconstruction-coverage-from-heymelody.md` — OPOv1 request side proven from `com.oplus.melody` 16.9.0 (an Android app, so its patterns transfer directly): RFCOMM service `00001107-D102-11E1-9B23-00025B00A5A5`, GATT service `0000079A-…` with write char `0100…` (write-no-response) and notify char `0200…`, `0xAA` varint + 5-byte TLV framing, no-auth connect sequence (capability `0x0100` → MTU `0x0101` → PID `0x0103` → colour `0x010B` → version `0x0105` → feature probe `0x010D` → notify registration `0x0200/0x0205`), full command surface (ANC, EQ presets + custom EQ, touch remap, battery, wear, find, spatial, game mode, multi-device, bass engine).
- **Known gaps are this effort's capture targets:** response layouts (`0x8100`-family), event dispatch (`0x0204`/`0x8202`), dispatcher stubs from ticket 02. Bluetooth HCI snoop log on the Pixel (developer options) closes them; results are written back to WinMelody ticket 09 / research 02.
- **Architecture rule:** the Vector module is an *optional enhancement* — every hook degrades gracefully to the app-only experience; nothing essential lives only in hooks. Hooks stay in-memory/systemless; no system-partition modification.
- **Stack:** Kotlin + Jetpack Compose app; Vector module targeting the modern `libxposed` API (101/102); Frida for hook discovery. Vector = JingMatrix's maintained LSPosed fork (renamed March 2026), Android 15–17, needs Magisk + Zygisk (or NeoZygisk/ReZygisk/Zygisk Next on KernelSU/APatch). The Pixel's root manager is not yet identified — confirm before ticket 06 setup.
- **Hardware truth:** OnePlus Buds 3 (`063C14`, colour `3`) is the only assumed device; broader oplus catalog support stays capability-driven later.
- **Inherited repo rules:** facts-only from HeyMelody, OppoPodsManager and Pixel Buds APK material; no decompiled sources, APKs or assets committed; no third-party contact; public repo from commit 1; sanitise research reports before committing; raw captures stay untracked.
- **Distribution:** sideload APK + module repo (root required for the module); no Play Store path for the hooked experience.
- **Tracker conventions:** same as WinMelody — see `docs/agents/issue-tracker.md`; glossary terms in `CONTEXT.md` apply where shared.

## Decisions so far

- Feasibility verdict (2026-12-20): protocol layer high-confidence from WinMelody ticket 02 knowledge (the dissected official app is itself Android); UI layer straightforward; system-integration layer mixed for a normal app — QS tile and CompanionDeviceManager reachable, native device-card battery/case icons and companion redirect not (system privileges). Root + Vector hooks remove that ceiling.
- User decision (2026-12-20): deep system integration is a first-version goal, not an afterthought.
- User decision (2026-12-20): Tier B hybrid — own app for protocol/UI + Vector module only for privilege-blocked surfaces. Tier C (shimming the actual Pixel Buds app, Maestro→OPOv1 translation) rejected as too fragile (obfuscated Google app, native libs, monthly updates).
- User decision (2026-12-20): the Pixel is rooted; hooks are available. Root manager (Magisk vs KernelSU/APatch) still to confirm.
- User decision (2026-12-20): separate effort tracker at `.scratch/buds-native-android/`, distinct from WinMelody.
- Tooling fact (2026-12-20): original LSPosed unmaintained since 2023 (Android ≤14); Vector v2.2 stable (Aug 2026) supports Android 8.1–17; new modules should target the modern `libxposed` API.

## Not yet specified

- Connection lifecycle: foreground-service strategy, Doze/battery-optimisation handling, reconnect behaviour, persistence across restarts.
- Transport choice per scenario: RFCOMM SPP vs GATT on the Pixel, and dual-transport routing mirroring official behaviour.
- Hook version-stability policy across monthly SystemUI/Settings updates (version gating, fallbacks).
- Which "deep integration" items survive ticket 01's evidence (some may be killed).
- OTA / firmware-update scope.
- Support for models other than `063C14`.
- Min SDK and target device/Android version matrix.

## Out of scope

- Windows app work (WinMelody effort).
- Tier C: shimming the actual Pixel Buds app to speak OPOv1.
- Copying code from HeyMelody, OppoPodsManager, the Pixel Buds app, or GalaxyBudsClient — facts only.
- System-partition modification; hooks remain systemless and reversible.
- Redirecting Fast Pair provider identity on the buds themselves (device-side, not app-side).
