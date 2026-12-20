# Supplied App Catalog Extraction and Comparison

Type: research
Status: resolved

## Question

Extract and compare the device catalogs (and EQ/colour/feature metadata) from the supplied com.oplus.melody 16.9.0, com.realme.link 5.8.811 and com.heytap.headset 116.9.0 app bundles in D:\WinMelody against Data/DeviceModels.json (137 entries, versionCode 16007000). Can an authoritative 137-model catalog including realme be reconstructed from these primary sources, and what remains missing?

## Answer

- **Verdict:** `com.oplus.melody` 16.9.0 yields an authoritative **114-model** catalog including realme, but an exact reproduction of the 137-model `Data/DeviceModels.json` is **not possible** from the three supplied apps (high confidence).
- **`com.oplus.melody` 16.9.0 (proven):** `base.apk` bundles an AES-256-GCM + GZIP encrypted whitelist at `res/raw/melody_app_whitelist.json`, keyed by the SHA-256 of the APK signing cert (same scheme as report 01). Decrypted it has `//from: melody_app_export`, `whiteList` **114** entries (OPPO 57, OnePlus 31, realme 26), `leAllFilterFunctions` (16) and `diagnosisList` (67); it covers **all 82** HeyTap 116.9.0 export IDs plus 32 more. Cloud refresh is disabled in this build (`refreshWhitelist: IGNORE export`).
- **Realme Link 5.8.811 carries no whitelist:** no OPPO-schema catalog and no embedded product list; its offline earbud data is 34 plaintext `assets/headsetRusConfig/` UI-config JSONs covering 31 distinct realme modelIds (29 also in Data, 26 in melody 16.9.0) in a different schema with no names, brand, `defaultColor`, ANC or EQ protocol tables. Realme Link's device list is cloud-side (`api/v3|v4/device/whitelist`); RUS is at best a secondary cross-check for 5–7 feature/key-action facts.
- **Baseline re-check:** HeyTap 116.9.0 still yields its 82-model export catalog (OPPO 52, OnePlus 30, realme 0), unchanged from ticket 01.
- **Melody 16.9.0 vs `Data/DeviceModels.json` (137 entries, `versionCode 16007000`):** 112 shared IDs, 2 melody-only (`067852` realme TechLife Buds T500 Pro, `06F450` OPPO Enco Buds3s), 25 Data-only; only **8 of 112** shared entries are exactly identical. ANC mode and EQ-compat lists match for all 112 shared IDs; the deltas are mainly capability flags (`customDress` on 78 more Data IDs, `fastDiscovery` differs on 63 IDs, etc.) plus 4 realme models renamed to TechLife branding.
- **What Data has that the supplied apps do not:** 21 Data IDs appear in none of the three apps — 15 odd-format legacy realme/DIZO entries (e.g. `3D59CF`, `F85450`), 5 older realme TWS models and OnePlus Open Buds `065C14`; 4 more (`062812`, `064412`, `065052`, `065852`) appear only as Realme Link RUS configs, not whitelist entries.
- **Hypothesis (medium-high confidence):** `Data/DeviceModels.json` is an older sibling of melody 16.9.0's whitelist — a `com.oplus.melody` 16.7/16.8-era build (`versionCode 16007000`, 137 entries) later edited down to 114 entries (25 removed, 2 added); `Data/EqModeNames.json` cites `com.oplus.melody 16.8.1`.
- **Reconstructable now:** the 114-model realme-inclusive catalog and EQ labels from melody 16.9.0. Licence caveat from ticket 01 still applies: extracted whitelists are proprietary data, raw decrypted dumps stay untracked and unpublished, and a WinMelody-authored normalised catalog needs an explicit provenance/licence decision (ticket 08).
- **Remaining unknowns:** exact 137-model reproduction needs a `com.oplus.melody` 16.7.x/16.8.x APK carrying `versionCode 16007000` (probably 16.8.1 given `EqModeNames.json`) or another authoritative source for the 15 legacy odd-ID entries, the 5 older realme TWS models and `065C14`. Catalog scope choice is moved to ticket 08.
- [Full report](../research/10-supplied-app-catalog-extraction-and-comparison.md)
