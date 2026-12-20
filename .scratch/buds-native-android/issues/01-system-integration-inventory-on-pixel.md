# 01 — System integration inventory on the Pixel

Type: research
Status: open

## Question

On the user's rooted Pixel, which "native" earbuds surfaces can we actually reach, and through which mechanism — normal app APIs vs root-only hooks? Produce a reachable/unreachable matrix with evidence, covering at least:

- **CompanionDeviceManager** association: what it shows in Settings, what it grants (auto-launch, notifications), and whether it yields a device-detail entry point.
- **Quick Settings** TileService (app-side, expected reachable).
- **Settings device-detail page** for the buds: where the companion-app row/link comes from, and whether it can be injected or redirected (app-side vs hook).
- **SystemUI device-card battery**: the data path for earbud battery (AVRCP/HFP stack-level vs Fast Pair on-device extras), where case battery comes from for Pixel Buds, and the hook point to feed OPOv1 `0x0106` L/R/case data.
- **Connect popup / post-pairing companion resolution**: OnePlus Buds 3 are Fast Pair-certified, so pairing is already native; where GMS Nearby resolves the companion app (HeyMelody) and whether that resolution can be redirected to our app.

Method: AOSP sources and Android docs for the documented paths; the Pixel's Settings/SystemUI APKs and Frida probes for the Pixel-specific/obfuscated parts. Distinguish facts from hypotheses; record Android version and build fingerprint for every observation.

This ticket decides how deep "deep system integration" can really go before anything is built, and feeds tickets 04, 05 and 06.

## Answer

_(pending)_
