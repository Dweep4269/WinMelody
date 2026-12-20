# Touch/Key Remapping Feasibility

Type: research
Status: resolved

## Question

Does HeyMelody 116.9.0 expose touch/key/gesture remapping over the protocol for 063C14 or any supported model, and can WinMelody build it? Include-or-drop recommendation with evidence (DeviceModels.json currently exposes 0 keyFunction entries).

## Answer

- **Verdict: INCLUDE.** Touch/key remapping is real, protocol-exposed and already defined for OnePlus Buds 3 (`063C14`). Confidence: high that the official app has the protocol and per-device definitions; medium that `063C14` firmware answers the query and accepts writes until a hardware capture confirms it.
- **Protocol (proven):** query `0x0108` (`getKeyFunction`) → response `0x8108` (4-byte record list); set `0x0401` (`setKeyFunction`) → response `0x8401`. The feature is gated by capability bitmap (`0x8100`) bit 3 (`0x0108`, `0x0401`, `0x0416`).
- **`063C14` definitions (proven in catalog; runtime unverified):** music/touch controls for single tap (action 1), double tap (2), triple tap (3), slide/scroll (5) and long-press noise-mode selection (27), plus two call-control entries (answer/end, reject). The same action layout is shared by five other recent models.
- **Why WinMelody reports 0 keyFunction entries:** a local gating/command-ID bug, not missing device support. `DeviceProfileLoader` gates on a `function.keyFunction` flag that exists in 0 of 137 catalog entries, and `OppoProtocol.CmdSetKeyFunction` is `0x0402`, which is a free-music command in 116.9.0, not the remapping set command. The existing query payload/parser already match the official code.
- **Not configuration:** `coui_*_gesture_guidance*.json` and per-model control-package Lottie files are generic presentation assets, not per-device gesture configuration.
- **Storage:** the active mapping lives on the earbuds; the official app caches the `0x8108` result.
- **Drop condition (unverified):** a `063C14` capture showing `0x8100` bit 3 clear and/or `0x0108` returning a non-zero status or count 0, **and** `0x0401` returning a non-zero status or not changing/reporting the mapping, would justify dropping remapping rather than shipping an unverified feature.
- **Next evidence:** read-only capability bitmap and `0x0108`/`0x8108` probe on `063C14` colour 3, followed by a controlled one-record `0x0401` write test if supported (ticket 09). UX and write-safety remain in the map's fog.
- [Full report](../research/03-touch-key-remapping-feasibility.md)
